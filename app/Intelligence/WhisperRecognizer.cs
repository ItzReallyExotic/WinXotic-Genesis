using System.Diagnostics;
using System.Security.Cryptography;
using System.Text;
using NAudio.Wave;
using Whisper.net;

namespace GHelper.Intelligence;

public sealed record TranscriptionResult(bool Success, string Text, double Confidence, string? Error = null, long LatencyMs = 0, string Engine = "whisper.cpp");

// Provisions the local whisper.cpp English model. The model ships in the installer payload;
// if it is missing, it can be downloaded once from the public whisper.cpp model repository.
public static class WhisperModelProvisioner
{
    // Primary fast English model for every utterance; small.en q5_1 is the accurate model used
    // only for a selective second pass when a transcript or game match is uncertain.
    public const string PrimaryFileName = "ggml-base.en.bin";
    public const string PrimarySha256 = "a03779c86df3323075f5e796cb2ce5029f00ec8869eee3fdfb897afe36c6d002";
    public const long PrimaryBytes = 147964211;
    public const string ModelFileName = "ggml-small.en-q5_1.bin";
    public const string ModelSha256 = "bfdff4894dcb76bbf647d56263ea2a96645423f1669176f4844a1bf8e478ad30";
    public const long ModelBytes = 190098681;
    private const string PrimaryUrl = "https://huggingface.co/ggerganov/whisper.cpp/resolve/main/" + PrimaryFileName;
    private const string ModelUrl = "https://huggingface.co/ggerganov/whisper.cpp/resolve/main/" + ModelFileName;

    public static string LocalDir => Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "WinXotic", "Intelligence", "Models", "whisper");
    public static string LocalPath => Path.Combine(LocalDir, ModelFileName);
    public static string LocalPrimaryPath => Path.Combine(LocalDir, PrimaryFileName);
    public static string BundledPath => Path.Combine(AppContext.BaseDirectory, "Intelligence", "Assets", ModelFileName);
    public static string BundledPrimaryPath => Path.Combine(AppContext.BaseDirectory, "Intelligence", "Assets", PrimaryFileName);

    public static string? ResolvePath(bool accurate = false)
    {
        string? env = Environment.GetEnvironmentVariable(accurate ? "WINXOTIC_WHISPER_ACCURATE_MODEL" : "WINXOTIC_WHISPER_MODEL");
        if (!string.IsNullOrWhiteSpace(env) && File.Exists(env)) return env;
        if (accurate)
        {
            if (File.Exists(BundledPath)) return BundledPath;
            if (File.Exists(LocalPath)) return LocalPath;
        }
        // Fall back to whichever English model is available; never fail just because the
        // faster primary model is absent while the accurate one is present.
        if (File.Exists(BundledPrimaryPath) || File.Exists(LocalPrimaryPath)) return File.Exists(BundledPrimaryPath) ? BundledPrimaryPath : LocalPrimaryPath;
        if (!accurate)
        {
            if (File.Exists(BundledPath)) return BundledPath;
            if (File.Exists(LocalPath)) return LocalPath;
        }
        return null;
    }

    public static async Task<string?> EnsureAsync(Action<double>? progress, CancellationToken token, bool accurate = false)
    {
        string? existing = ResolvePath(accurate);
        if (existing != null) return existing;
        if (!IntelligenceSettings.AllowModelDownload) return null;
        Directory.CreateDirectory(LocalDir);
        string targetPath = accurate ? LocalPath : LocalPrimaryPath;
        string temp = targetPath + ".download";
        string downloadUrl = accurate ? ModelUrl : PrimaryUrl;
        string expectedSha = accurate ? ModelSha256 : PrimarySha256;
        long fallbackBytes = accurate ? ModelBytes : PrimaryBytes;
        try
        {
            using var http = new HttpClient { Timeout = TimeSpan.FromMinutes(15) };
            using var response = await http.GetAsync(downloadUrl, HttpCompletionOption.ResponseHeadersRead, token).ConfigureAwait(false);
            response.EnsureSuccessStatusCode();
            long total = response.Content.Headers.ContentLength ?? fallbackBytes;
            await using (var source = await response.Content.ReadAsStreamAsync(token).ConfigureAwait(false))
            await using (var target = File.Create(temp))
            {
                var buffer = new byte[1 << 16];
                long copied = 0;
                int read;
                while ((read = await source.ReadAsync(buffer, token).ConfigureAwait(false)) > 0)
                {
                    await target.WriteAsync(buffer.AsMemory(0, read), token).ConfigureAwait(false);
                    copied += read;
                    progress?.Invoke(total > 0 ? (double)copied / total : 0);
                }
            }
            string hash = await Task.Run(() => Sha256(temp), token).ConfigureAwait(false);
            if (!hash.Equals(expectedSha, StringComparison.OrdinalIgnoreCase))
            {
                try { File.Delete(temp); } catch { }
                Logger.WriteLine("Speech model checksum mismatch: " + hash);
                return null;
            }
            File.Move(temp, targetPath, true);
            return targetPath;
        }
        catch (OperationCanceledException) { throw; }
        catch (Exception ex)
        {
            Logger.WriteLine("Speech model download failed: " + ex.GetType().Name);
            try { if (File.Exists(temp)) File.Delete(temp); } catch { }
            return null;
        }
    }

    private static string Sha256(string path)
    {
        using var stream = File.OpenRead(path);
        return Convert.ToHexString(SHA256.HashData(stream)).ToLowerInvariant();
    }
}

// Local speech-to-text using whisper.cpp through Whisper.net. CPU only: the Ally has AMD
// hardware, so no CUDA runtime is used. Work is serialized so only one inference runs at a time.
public sealed class WhisperRecognizer : IDisposable
{
    private readonly object idleGate = new();
    private readonly SemaphoreSlim factoryGate = new(1, 1);
    private readonly SemaphoreSlim processGate = new(1, 1);
    private CancellationTokenSource? unloadCts;
    private int activeTranscriptions;
    private const int IdleUnloadSeconds = 20;
    private volatile bool handsFree;

    // Only load an existing local factory. No inference, recording or provisioning.
    internal async Task<bool> PrepareHandsFreeAsync(CancellationToken token)
    {
        string? path = WhisperModelProvisioner.ResolvePath();
        if (path == null || disposed) return false;
        var timer = Stopwatch.StartNew();
        await processGate.WaitAsync(token).ConfigureAwait(false);
        try
        {
            if (disposed) return false;
            CancelIdleUnload();
            var loaded = await GetFactoryAsync(path, token).ConfigureAwait(false);
            token.ThrowIfCancellationRequested();
            if (loaded == null) return false;
            handsFree = true;
            Logger.WriteLine($"Local speech factory prepared in {timer.ElapsedMilliseconds} ms");
            return true;
        }
        finally
        {
            processGate.Release();
            if (!disposed && Volatile.Read(ref activeTranscriptions) == 0) ScheduleIdleUnload();
        }
    }

    internal void ReleaseHandsFree()
    {
        handsFree = false;
        if (!disposed && Volatile.Read(ref activeTranscriptions) == 0) ScheduleIdleUnload();
    }
    private WhisperFactory? factory;
    private string? factoryPath;
    private string status = "Not loaded";
    private bool disposed;

    public string Status { get { lock (factoryGate) return status; } }
    public bool IsLoaded => factory != null;
    public string EngineName => "whisper.cpp (base.en + small.en q5_1, CPU)";
    public int Threads
    {
        get
        {
            string? env = Environment.GetEnvironmentVariable("WINXOTIC_WHISPER_THREADS");
            if (int.TryParse(env, out int requested)) return Math.Clamp(requested, 1, 8);
            return Math.Clamp(Environment.ProcessorCount / 2, 2, 4);
        }
    }

    public Task<TranscriptionResult> TranscribeAsync(string wavPath, CancellationToken token = default, string? prompt = null, Action<double>? downloadProgress = null, bool accurate = false)
    {
        return RecognizeAsync(wavPath, null, token, prompt, downloadProgress, accurate);
    }

    // SpeechSegmenter already supplies 16 kHz mono PCM. Keep live speech off disk.
    internal Task<TranscriptionResult> TranscribeSamplesAsync(float[] samples, CancellationToken token,
        string? prompt, bool accurate = false) =>
        RecognizeAsync(null, samples, token, prompt, null, accurate);

    private async Task<TranscriptionResult> RecognizeAsync(string? wavPath, float[]? samples,
        CancellationToken token, string? prompt, Action<double>? downloadProgress, bool accurate)
    {
        Interlocked.Increment(ref activeTranscriptions);
        CancelIdleUnload();
        var sw = Stopwatch.StartNew();
        string? normalized = null;
        try
        {
            if (disposed) return new(false, "", 0, "Speech recognizer is disposed.", 0, EngineName);
            string? modelPath = WhisperModelProvisioner.ResolvePath(accurate);
            if (modelPath == null)
            {
                modelPath = await WhisperModelProvisioner.EnsureAsync(downloadProgress, token, accurate).ConfigureAwait(false);
                if (modelPath == null)
                    return new(false, "", 0, "The local speech recognition model is not installed.", sw.ElapsedMilliseconds, EngineName);
            }
            if (wavPath != null) normalized = await Task.Run(() => NormalizeWav(wavPath, token), token).ConfigureAwait(false);
            await processGate.WaitAsync(token).ConfigureAwait(false);
            try
            {
                var activeFactory = await GetFactoryAsync(modelPath, token).ConfigureAwait(false);
                if (activeFactory == null) return new(false, "", 0, "The local speech engine could not load the model.", sw.ElapsedMilliseconds, EngineName);
                token.ThrowIfCancellationRequested();
                using var processor = activeFactory.CreateBuilder()
                    .WithLanguage("en")
                    .WithThreads(Threads)
                    .WithTemperature(0f)
                    .WithNoSpeechThreshold(0.6f)
                    .WithPrompt(Environment.GetEnvironmentVariable("WINXOTIC_WHISPER_PROMPT") == "0" ? null : (string.IsNullOrWhiteSpace(prompt) ? DefaultPrompt : prompt))
                    .Build();
                var sb = new StringBuilder();
                await using var stream = normalized == null ? null : File.OpenRead(normalized);
                var segments = samples == null ? processor.ProcessAsync(stream!, token) : processor.ProcessAsync(samples, token);
                await foreach (var segment in segments.ConfigureAwait(false))
                {
                    token.ThrowIfCancellationRequested();
                    string part = segment.Text ?? "";
                    if (part.Length > 0) sb.Append(part);
                }
                string text = CleanTranscript(sb.ToString());
                if (text.Length == 0)
                    return new(false, "", 0, "Speech was not recognized. Try again a little closer to the microphone.", sw.ElapsedMilliseconds, EngineName);
                return new(true, text, ConfidenceFor(text), null, sw.ElapsedMilliseconds, EngineName);
            }
            finally { processGate.Release(); }
        }
        catch (OperationCanceledException) { throw; }
        catch (Exception ex)
        {
            Logger.WriteLine("Local speech recognition failed: " + ex.GetType().Name);
            return new(false, "", 0, "Speech recognition failed: " + ex.Message, sw.ElapsedMilliseconds, EngineName);
        }
        finally
        {
            if (normalized != null && !string.Equals(normalized, wavPath, StringComparison.OrdinalIgnoreCase))
                try { File.Delete(normalized); } catch { }
            if (Interlocked.Decrement(ref activeTranscriptions) == 0) ScheduleIdleUnload();
        }
    }

    private void CancelIdleUnload()
    {
        lock (idleGate)
        {
            try { unloadCts?.Cancel(); } catch { }
            unloadCts?.Dispose();
            unloadCts = null;
        }
    }

    // Keep the model resident for a short conversation burst, then release its memory during
    // wake-word standby so idle overhead returns to the lightweight microphone/VAD pipeline.
    private void ScheduleIdleUnload()
    {
        var cts = new CancellationTokenSource();
        lock (idleGate)
        {
            try { unloadCts?.Cancel(); } catch { }
            unloadCts?.Dispose();
            unloadCts = cts;
        }
        _ = Task.Delay(TimeSpan.FromSeconds(handsFree ? 300 : IdleUnloadSeconds), cts.Token).ContinueWith(t =>
        {
            if (t.IsCanceled) return;
            lock (idleGate)
            {
                if (!ReferenceEquals(unloadCts, cts)) return;
                unloadCts = null;
            }
            if (Volatile.Read(ref activeTranscriptions) == 0)
            {
                try { Unload(); Logger.WriteLine("Speech model unloaded after idle"); } catch { }
            }
            cts.Dispose();
        }, TaskScheduler.Default);
    }

    // Decodes any WAV into 16 kHz mono 16-bit PCM, which whisper.cpp expects.
    private static string NormalizeWav(string path, CancellationToken token)
    {
        using var reader = new WaveFileReader(path);
        var format = reader.WaveFormat;
        bool already = format.SampleRate == 16000 && format.Channels == 1 && format.BitsPerSample == 16 && format.Encoding == WaveFormatEncoding.Pcm;
        if (already) return path;
        var provider = reader.ToSampleProvider();
        var samples = new List<float>();
        var buffer = new float[4096];
        int read;
        while ((read = provider.Read(buffer, 0, buffer.Length)) > 0)
        {
            token.ThrowIfCancellationRequested();
            for (int i = 0; i < read; i++) samples.Add(buffer[i]);
        }
        int channels = format.Channels;
        int sourceRate = format.SampleRate;
        int sourceFrames = channels > 0 ? samples.Count / channels : 0;
        var mono = new float[sourceFrames];
        for (int i = 0; i < sourceFrames; i++)
        {
            double sum = 0;
            for (int c = 0; c < channels; c++) sum += samples[i * channels + c];
            mono[i] = (float)(sum / channels);
        }
        var resampled = Resample(mono, sourceRate, 16000);
        string target = Path.Combine(Path.GetTempPath(), "winxotic-stt-" + Guid.NewGuid().ToString("N") + ".wav");
        WriteWav(target, resampled, 16000);
        return target;
    }

    private static float[] Resample(float[] source, int sourceRate, int targetRate)
    {
        if (sourceRate == targetRate || source.Length == 0) return source;
        int length = Math.Max(1, (int)Math.Round(source.Length * (double)targetRate / sourceRate));
        var output = new float[length];
        double step = (double)sourceRate / targetRate;
        for (int i = 0; i < length; i++)
        {
            double position = i * step;
            int index = (int)position;
            double fraction = position - index;
            float a = source[Math.Min(index, source.Length - 1)];
            float b = source[Math.Min(index + 1, source.Length - 1)];
            output[i] = (float)(a + (b - a) * fraction);
        }
        return output;
    }

    public static void WriteWav(string path, float[] samples, int sampleRate = 16000)
    {
        var format = new WaveFormat(sampleRate, 16, 1);
        using var writer = new WaveFileWriter(path, format);
        var bytes = new byte[samples.Length * 2];
        for (int i = 0; i < samples.Length; i++)
        {
            short value = (short)Math.Clamp(Math.Round(samples[i] * 32767f), short.MinValue, short.MaxValue);
            bytes[i * 2] = (byte)(value & 0xFF);
            bytes[i * 2 + 1] = (byte)((value >> 8) & 0xFF);
        }
        writer.Write(bytes, 0, bytes.Length);
    }

    private async Task<WhisperFactory?> GetFactoryAsync(string path, CancellationToken token)
    {
        await factoryGate.WaitAsync(token).ConfigureAwait(false);
        try
        {
            if (factory != null && string.Equals(factoryPath, path, StringComparison.OrdinalIgnoreCase)) return factory;
            factory?.Dispose();
            factory = null;
            factoryPath = null;
            status = "Loading speech model";
            var loadClock = Stopwatch.StartNew();
            var loaded = await Task.Run(() => WhisperFactory.FromPath(path), token).ConfigureAwait(false);
            Logger.WriteLine($"Local speech factory loaded in {loadClock.ElapsedMilliseconds} ms");
            factory = loaded;
            factoryPath = path;
            status = "Ready (" + EngineName + ")";
            return factory;
        }
        catch (OperationCanceledException)
        {
            status = "Speech model load cancelled";
            return null;
        }
        catch (Exception ex)
        {
            status = "Speech model unavailable";
            Logger.WriteLine("Speech model load failed: " + ex.GetType().Name);
            return null;
        }
        finally { factoryGate.Release(); }
    }

    private const string DefaultPrompt = "WinXotic Genesis local gaming assistant. Common game titles: Dark Souls III, Dark Souls II, Dark Souls Remastered, Cyberpunk 2077, Halo Infinite, Forza Horizon 5, Stardew Valley, Hollow Knight.";

    // Drops known non-speech markers and repeated one-word hallucinations that whisper emits on silence.
    public static string CleanTranscript(string raw)
    {
        if (string.IsNullOrWhiteSpace(raw)) return "";
        string text = raw.Replace("[BLANK_AUDIO]", " ").Replace("(silence)", " ").Replace("(music)", " ").Replace("(applause)", " ");
        text = System.Text.RegularExpressions.Regex.Replace(text, @"\s+", " ").Trim();
        string lower = text.Trim('.', '!', '?', ' ').ToLowerInvariant();
        if (lower is "" or "you" or "thank you." or "thanks for watching" or "thank you for watching" or "bye" or "okay" or "hmm" or "uh" or "um") return "";
        if (text.Length > 1 && text.All(c => !char.IsLetterOrDigit(c))) return "";
        return text;
    }

    private static double ConfidenceFor(string text)
    {
        int words = text.Split(' ', StringSplitOptions.RemoveEmptyEntries).Length;
        if (words == 0) return 0;
        return words <= 24 ? 0.85 : 0.8;
    }

    public void Unload()
    {
        CancelIdleUnload();
        processGate.Wait();
        try
        {
            factoryGate.Wait();
            try
            {
                if (factory == null) return;
                factory.Dispose();
                factory = null;
                factoryPath = null;
                status = "Not loaded";
            }
            finally { factoryGate.Release(); }
        }
        finally { processGate.Release(); }
    }

    public void Dispose()
    {
        if (disposed) return;
        disposed = true;
        try { Unload(); } catch { }
        factoryGate.Dispose();
        processGate.Dispose();
    }
}
