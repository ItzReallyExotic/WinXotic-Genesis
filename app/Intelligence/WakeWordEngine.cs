using SherpaOnnx;

namespace GHelper.Intelligence;

// Offline open-vocabulary keyword spotter built on sherpa-onnx (streaming zipformer
// transducer, 3.3M parameters, CPU only). Two modes share the same small model:
//   Wake     - standby only: "Axiom" and "Hey Axiom". Whisper and the LLM stay idle.
//   Priority - active/speaking/processing only: "Axiom stop", "Axiom stop listening" and
//              "Axiom go to sleep". This path never touches Whisper, the LLM or the network.
// The active mode processes every microphone frame in at most a few milliseconds.
public sealed class WakeWordEngine : IDisposable
{
    private readonly object gate = new();
    private readonly bool priorityMode;
    private KeywordSpotter? spotter;
    private OnlineStream? stream;
    private int loadedSensitivity = -1;
    private string? loadError;
    private long detections;
    private double lastProcessMs;
    private bool disposed;

    public bool IsAvailable { get { lock (gate) return spotter != null; } }
    public bool IsPriorityMode => priorityMode;
    public string? Error { get { lock (gate) return loadError; } }
    public long Detections => Interlocked.Read(ref detections);
    public double LastProcessMs => lastProcessMs;
    public const string KeywordLabel = "AXIOM_WAKE";
    public const string PriorityStop = "PRIORITY_STOP";
    public const string PriorityStopListening = "PRIORITY_STOP_LISTENING";
    public const string PrioritySleep = "PRIORITY_SLEEP";

    public static string BundledDir => Path.Combine(AppContext.BaseDirectory, "Intelligence", "Assets", "kws");
    public static string LocalDir => Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "WinXotic", "Intelligence", "Models", "kws");

    public static bool IsPriorityLabel(string? label) =>
        !string.IsNullOrEmpty(label) && label.StartsWith("PRIORITY_", StringComparison.OrdinalIgnoreCase);

    public static string? ResolveModelDir()
    {
        foreach (string dir in new[] { BundledDir, LocalDir })
        {
            if (File.Exists(Path.Combine(dir, "encoder-epoch-12-avg-2-chunk-16-left-64.int8.onnx"))
                && File.Exists(Path.Combine(dir, "decoder-epoch-12-avg-2-chunk-16-left-64.int8.onnx"))
                && File.Exists(Path.Combine(dir, "joiner-epoch-12-avg-2-chunk-16-left-64.int8.onnx"))
                && File.Exists(Path.Combine(dir, "tokens.txt")))
                return dir;
        }
        return null;
    }

    // Sensitivity 0..100 maps to a trigger threshold of 0.35..0.05 (default 50 -> 0.20).
    // A lower threshold gives better recall for natural speech. The application only acts
    // after a single local wake detection, so the default is balanced for false triggers.
    public static float ThresholdForSensitivity(int sensitivity) =>
        (float)Math.Round(0.35 - 0.30 * Math.Clamp(sensitivity, 0, 100) / 100.0, 3);

    public static float BoostForSensitivity(int sensitivity) =>
        (float)Math.Round(1.8 + 0.4 * Math.Clamp(sensitivity, 0, 100) / 100.0, 2);

    public WakeWordEngine(bool priorityMode = false)
    {
        this.priorityMode = priorityMode;
    }

    private static string KeywordsPath(bool priorityMode)
    {
        string dir = LocalDir;
        Directory.CreateDirectory(dir);
        string path = Path.Combine(dir, priorityMode ? "keywords_priority.txt" : "keywords_wake.txt");
        // Tokens come from the model's SentencePiece vocabulary (bpe.model). Space separates
        // tokens; the leading ▁ marks a word start. The second line of each phrase accepts
        // the common "ax-ee-um" pronunciation of Axiom.
        string content = priorityMode
            ? "▁A X I OM ▁ST O P @" + PriorityStop + "\n"
              + "▁A X I UM ▁ST O P @" + PriorityStop + "_ALT\n"
              + "▁A X I OM ▁ST O P ▁LI S T EN ING @" + PriorityStopListening + "\n"
              + "▁A X I UM ▁ST O P ▁LI S T EN ING @" + PriorityStopListening + "_ALT\n"
              + "▁A X I OM ▁GO ▁TO ▁S LE E P @" + PrioritySleep + "\n"
              + "▁A X I UM ▁GO ▁TO ▁S LE E P @" + PrioritySleep + "_ALT\n"
            : "▁HE Y ▁A X I OM @" + KeywordLabel + "\n"
              + "▁HE Y ▁A X I UM @" + KeywordLabel + "_ALT\n"
              + "▁A X I OM @AXIOM_ONLY\n"
              + "▁A X I UM @AXIOM_ONLY_ALT\n";
        try
        {
            if (!File.Exists(path) || File.ReadAllText(path) != content) File.WriteAllText(path, content);
        }
        catch { }
        return path;
    }

    // Loads the spotter and (re)configures the trigger threshold when sensitivity changes.
    public bool EnsureLoaded(int sensitivity)
    {
        lock (gate)
        {
            if (disposed) return false;
            sensitivity = Math.Clamp(sensitivity, 0, 100);
            if (spotter != null && loadedSensitivity == sensitivity) return true;
            try
            {
                string? dir = ResolveModelDir();
                if (dir == null)
                {
                    loadError = "Wake-word model is not installed.";
                    return false;
                }
                UnloadCore();
                var config = new KeywordSpotterConfig();
                config.FeatConfig.SampleRate = 16000;
                config.FeatConfig.FeatureDim = 80;
                config.ModelConfig.Transducer.Encoder = Path.Combine(dir, "encoder-epoch-12-avg-2-chunk-16-left-64.int8.onnx");
                config.ModelConfig.Transducer.Decoder = Path.Combine(dir, "decoder-epoch-12-avg-2-chunk-16-left-64.int8.onnx");
                config.ModelConfig.Transducer.Joiner = Path.Combine(dir, "joiner-epoch-12-avg-2-chunk-16-left-64.int8.onnx");
                config.ModelConfig.Tokens = Path.Combine(dir, "tokens.txt");
                config.ModelConfig.Provider = "cpu";
                config.ModelConfig.NumThreads = 1;
                config.ModelConfig.Debug = 0;
                config.KeywordsFile = KeywordsPath(priorityMode);
                config.KeywordsScore = BoostForSensitivity(sensitivity);
                config.KeywordsThreshold = ThresholdForSensitivity(sensitivity);
                config.MaxActivePaths = 8;
                config.NumTrailingBlanks = 2;
                spotter = new KeywordSpotter(config);
                stream = spotter.CreateStream();
                loadedSensitivity = sensitivity;
                loadError = null;
                Logger.WriteLine($"{(priorityMode ? "Priority control" : "Wake-word")} engine loaded (threshold {config.KeywordsThreshold:0.00}, boost {config.KeywordsScore:0.00})");
                return true;
            }
            catch (Exception ex)
            {
                UnloadCore();
                loadError = ex.Message;
                Logger.WriteLine($"{(priorityMode ? "Priority control" : "Wake-word")} engine load failed: " + ex.GetType().Name);
                return false;
            }
        }
    }

    // Feeds one 16 kHz mono frame. Returns true when any keyword was detected.
    public bool Process(float[] samples) => ProcessDetailed(samples, out _);

    // Feeds one 16 kHz mono frame and returns the detected keyword label (or null).
    public bool ProcessDetailed(float[] samples, out string? keyword)
    {
        keyword = null;
        if (samples.Length == 0) return false;
        var sw = System.Diagnostics.Stopwatch.StartNew();
        try
        {
            lock (gate)
            {
                if (spotter == null || stream == null) return false;
                stream.AcceptWaveform(16000, samples);
                bool hit = false;
                string? found = null;
                while (spotter.IsReady(stream))
                {
                    spotter.Decode(stream);
                    var result = spotter.GetResult(stream);
                    if (!string.IsNullOrEmpty(result.Keyword))
                    {
                        hit = true;
                        found ??= result.Keyword;
                        spotter.Reset(stream);
                    }
                }
                if (hit)
                {
                    keyword = found;
                    Interlocked.Increment(ref detections);
                }
                return hit;
            }
        }
        catch (Exception ex)
        {
            Logger.WriteLine("Keyword engine error: " + ex.GetType().Name);
            lock (gate) UnloadCore();
            return false;
        }
        finally { lastProcessMs = sw.Elapsed.TotalMilliseconds; }
    }

    // Drops buffered decoder state (for example after Axiom spoke, so its own voice can
    // never complete the wake phrase).
    public void Reset()
    {
        lock (gate)
        {
            try { if (spotter != null && stream != null) spotter.Reset(stream); } catch { }
        }
    }

    public void Unload()
    {
        lock (gate) UnloadCore();
    }

    private void UnloadCore()
    {
        try { stream?.Dispose(); } catch { }
        stream = null;
        try { spotter?.Dispose(); } catch { }
        spotter = null;
        loadedSensitivity = -1;
    }

    public void Dispose()
    {
        lock (gate)
        {
            if (disposed) return;
            disposed = true;
            UnloadCore();
        }
    }
}
