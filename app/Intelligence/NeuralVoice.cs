using KokoroSharp;
using KokoroSharp.Core;
using KokoroSharp.Processing;
using NAudio.Wave;

namespace GHelper.Intelligence;

public sealed record VoiceDescriptor(string Id, string Name, string Description, string Gender, string Accent, bool IsDefault = false);

// Curated Kokoro voices bundled with the app. All voices are local, offline and Apache-2.0.
public static class NeuralVoiceCatalog
{
    public const string DefaultId = "am_michael";

    public static IReadOnlyList<VoiceDescriptor> Voices { get; } =
    [
        new("am_michael", "Michael", "Warm, confident and natural. The default Axiom voice.", "Male", "American", true),
        new("am_fenrir", "Fenrir", "Energetic and expressive with a bright, upbeat delivery.", "Male", "American"),
        new("am_onyx", "Onyx", "Deep, calm and authoritative. Good for serious explanations.", "Male", "American"),
        new("am_puck", "Puck", "Playful and lively with a conversational, friendly tone.", "Male", "American"),
        new("af_heart", "Heart", "Warm, expressive and engaging. A natural conversational female voice.", "Female", "American"),
        new("af_bella", "Bella", "Bright, confident and animated with clear emotional range.", "Female", "American"),
        new("af_nova", "Nova", "Crisp, modern and energetic. Good for quick technical answers.", "Female", "American"),
        new("bm_george", "George", "Polished British male voice with a calm, confident delivery.", "Male", "British"),
        new("bf_emma", "Emma", "Clear British female voice with a warm, measured tone.", "Female", "British")
    ];

    public static VoiceDescriptor Get(string? id)
    {
        if (!string.IsNullOrWhiteSpace(id))
        {
            var match = Voices.FirstOrDefault(v => string.Equals(v.Id, id, StringComparison.OrdinalIgnoreCase));
            if (match != null) return match;
        }
        return Voices[0];
    }

    public static bool Contains(string? id) =>
        !string.IsNullOrWhiteSpace(id) && Voices.Any(v => string.Equals(v.Id, id, StringComparison.OrdinalIgnoreCase));
}

// Local neural speech through KokoroSharp (ONNX Runtime, CPU). The model downloads on first use
// and is cached under %LOCALAPPDATA%\WinXotic\Intelligence\Voices.
// Loading, downloading and synthesis always run off the caller's thread so the WinXotic UI stays responsive.
public static class NeuralVoiceService
{
    private static readonly object gate = new();
    private static readonly SemaphoreSlim loadGate = new(1, 1);
    private static readonly object synthLock = new();
    // Stored as IDisposable so Unload() can run even in processes that never load KokoroSharp.
    private static IDisposable? synthesizer;
    private static bool voicesLoaded;
    private static string status = "Neural voice not loaded";
    private static string? lastError;

    private const string Digest = "027a25b14aef7d3ae57fd09301ebefbec868e79d55213d07e4f3af442f5ba352";
    private static string Bundled => Path.Combine(AppContext.BaseDirectory, "Intelligence", "Assets", "kokoro-fp16.onnx");
    public static string ModelPath => File.Exists(Bundled) ? Bundled : Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
        "WinXotic", "Intelligence", "Voices", "kokoro-fp16.onnx");

    public static string VoicesPath => Path.Combine(AppContext.BaseDirectory, "voices");

    public static bool ModelAvailable => File.Exists(ModelPath);
    public static bool VoicesAvailable => Directory.Exists(VoicesPath) && File.Exists(Path.Combine(VoicesPath, "af_heart.npy"));
    public static bool IsReady { get { lock (gate) return synthesizer != null; } }
    public static string Status { get { lock (gate) return status; } }
    public static string? LastError { get { lock (gate) return lastError; } }

    public static void SetStatus(string value) { lock (gate) status = value; }
    public static void SetError(string value) { lock (gate) { lastError = value; status = "Neural voice unavailable"; } }

    private static void EnsureVoices()
    {
        lock (gate)
        {
            if (voicesLoaded) return;
            if (!VoicesAvailable)
                throw new FileNotFoundException("Kokoro voice files are missing from the installed voices folder.", VoicesPath);
            KokoroVoiceManager.LoadVoicesFromPath(VoicesPath);
            if (KokoroVoiceManager.Voices.Count == 0)
                throw new InvalidOperationException("Kokoro voice files could not be loaded.");
            voicesLoaded = true;
        }
    }

    internal static async Task PrepareLocalAsync(CancellationToken token)
    {
        if (IsReady || !IntelligenceSettings.FastVoice || !IntelligenceSettings.SpokenResponses ||
            !IntelligenceSettings.UseNeuralVoice || !ModelAvailable || !VoicesAvailable) return;
        try { await EnsureLoadedAsync(token,localOnly:true).ConfigureAwait(false); }
        catch (OperationCanceledException) when(token.IsCancellationRequested) { }
        catch (Exception ex) { Logger.WriteLine("Axiom voice preparation: " + ex.GetType().Name); }
    }

    public static async Task<bool> EnsureLoadedAsync(CancellationToken token = default, bool localOnly = false)
    {
        if (IsReady) return true;
        await loadGate.WaitAsync(token).ConfigureAwait(false);
        try
        {
            if (IsReady) return true;
            try
            {
                await Task.Run(EnsureVoices, token).ConfigureAwait(false);
                if (!File.Exists(ModelPath))
                {
                    if (localOnly || !IntelligenceSettings.AllowModelDownload)
                    {
                        SetError("Neural voice model is missing. Enable model download or choose a fallback voice.");
                        return false;
                    }
                    SetStatus("Downloading neural voice model 0%");
                    string downloaded = await KokoroLoader.DownloadModelAsync(KModel.float16, p =>
                    {
                        if (p >= 0 && p <= 1) SetStatus($"Downloading neural voice model {p * 100:0}%");
                    }).ConfigureAwait(false);
                    token.ThrowIfCancellationRequested();
                    if (ModelProvisioner.ComputeSha256(downloaded) != Digest)
                        throw new InvalidDataException("Unexpected Kokoro model checksum. Retry voice setup.");
                    Directory.CreateDirectory(Path.GetDirectoryName(ModelPath)!);
                    if (!string.Equals(Path.GetFullPath(downloaded), Path.GetFullPath(ModelPath), StringComparison.OrdinalIgnoreCase))
                    {
                        // Promote only the verified model.
                        File.Move(downloaded, ModelPath, overwrite: true);
                    }
                }
                if (await Task.Run(() => ModelProvisioner.ComputeSha256(ModelPath), token).ConfigureAwait(false) != Digest)
                    throw new InvalidDataException("Kokoro model verification failed.");
                SetStatus("Loading neural voice model");
                var loaded = await Task.Run(() =>
                {
                    if (!IntelligenceSettings.AdaptivePerformance) return KokoroWavSynthesizer.LoadModel(ModelPath);
                    // Keep CPU capacity available for decoder, input and composition threads.
                    using var options = new Microsoft.ML.OnnxRuntime.SessionOptions
                    {
                        IntraOpNumThreads = Math.Clamp(Environment.ProcessorCount / 4, 1, 4),
                        InterOpNumThreads = 1
                    };
                    options.AddSessionConfigEntry("session.intra_op.allow_spinning","0");
                    options.AddSessionConfigEntry("session.inter_op.allow_spinning","0");
                    return KokoroWavSynthesizer.LoadModel(ModelPath, options);
                }, token).ConfigureAwait(false);
                if (token.IsCancellationRequested) { loaded.Dispose(); token.ThrowIfCancellationRequested(); }
                lock (gate) { synthesizer = loaded; lastError = null; status = "Neural voice ready"; }
                return true;
            }
            catch (OperationCanceledException) { SetStatus("Neural voice load cancelled"); throw; }
            catch (Exception ex)
            {
                SetError(ex.Message);
                return false;
            }
        }
        finally { loadGate.Release(); }
    }

    // Runs model loading and synthesis entirely on background threads. Never blocks the UI thread.
    public static async Task<byte[]> SynthesizeAsync(string text, string? voiceId, float speed, CancellationToken token = default)
    {
        if (!await EnsureLoadedAsync(token).ConfigureAwait(false))
            throw new InvalidOperationException(LastError ?? "Neural voice is not ready.");
        await Task.Run(EnsureVoices, token).ConfigureAwait(false);
        var descriptor = NeuralVoiceCatalog.Get(voiceId);
        var voice = KokoroVoiceManager.GetVoice(descriptor.Id)
            ?? KokoroVoiceManager.GetVoice(NeuralVoiceCatalog.DefaultId)
            ?? KokoroVoiceManager.Voices.First();
        var config = new KokoroTTSPipelineConfig
        {
            Speed = Math.Clamp(speed, 0.6f, 1.6f),
            PreprocessText = true
        };
        byte[] pcm;
        lock (synthLock)
        {
            KokoroWavSynthesizer synth;
            lock (gate) synth = (KokoroWavSynthesizer)(synthesizer ?? throw new InvalidOperationException("Neural voice is not loaded."));
            token.ThrowIfCancellationRequested();
            pcm = synth.Synthesize(text, voice, config);
        }
        using var wav = new MemoryStream();
        using (var writer = new WaveFileWriter(wav, KokoroPlayback.waveFormat))
            writer.Write(pcm, 0, pcm.Length);
        return wav.ToArray();
    }

    public static void Unload()
    {
        lock (synthLock)
        {
            lock (gate)
            {
                try { synthesizer?.Dispose(); } catch { }
                synthesizer = null;
                status = "Neural voice not loaded";
            }
        }
    }
}
