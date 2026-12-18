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
public static class NeuralVoiceService
{
    private static readonly object gate = new();
    private static KokoroWavSynthesizer? synthesizer;
    private static bool voicesLoaded;
    private static string status = "Neural voice not loaded";
    private static string? lastError;

    public static string ModelPath => Path.Combine(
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

    public static async Task<bool> EnsureLoadedAsync(CancellationToken token = default)
    {
        if (IsReady) return true;
        try
        {
            EnsureVoices();
            if (!File.Exists(ModelPath))
            {
                if (!IntelligenceSettings.AllowModelDownload)
                {
                    SetError("Neural voice model is missing. Enable model download or choose a fallback voice.");
                    return false;
                }
                SetStatus("Downloading neural voice model 0%");
                var progress = new Progress<float>(p => SetStatus($"Downloading neural voice model {p * 100:0}%"));
                string downloaded = await KokoroLoader.DownloadModelAsync(KModel.float16, p =>
                {
                    if (p >= 0 && p <= 1) SetStatus($"Downloading neural voice model {p * 100:0}%");
                }).ConfigureAwait(false);
                token.ThrowIfCancellationRequested();
                Directory.CreateDirectory(Path.GetDirectoryName(ModelPath)!);
                if (!string.Equals(Path.GetFullPath(downloaded), Path.GetFullPath(ModelPath), StringComparison.OrdinalIgnoreCase))
                {
                    if (File.Exists(ModelPath)) File.Delete(ModelPath);
                    File.Move(downloaded, ModelPath, overwrite: true);
                }
            }
            SetStatus("Loading neural voice model");
            var loaded = await Task.Run(() => KokoroWavSynthesizer.LoadModel(ModelPath), token).ConfigureAwait(false);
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

    public static byte[] Synthesize(string text, string? voiceId, float speed, CancellationToken token = default)
    {
        if (!EnsureLoadedAsync(token).GetAwaiter().GetResult())
            throw new InvalidOperationException(LastError ?? "Neural voice is not ready.");
        EnsureVoices();
        var descriptor = NeuralVoiceCatalog.Get(voiceId);
        var voice = KokoroVoiceManager.GetVoice(descriptor.Id)
            ?? KokoroVoiceManager.GetVoice(NeuralVoiceCatalog.DefaultId)
            ?? KokoroVoiceManager.Voices.First();
        var config = new KokoroTTSPipelineConfig
        {
            Speed = Math.Clamp(speed, 0.6f, 1.6f),
            PreprocessText = true
        };
        KokoroWavSynthesizer synth;
        lock (gate) synth = synthesizer ?? throw new InvalidOperationException("Neural voice is not loaded.");
        byte[] pcm = synth.Synthesize(text, voice, config);
        using var wav = new MemoryStream();
        using (var writer = new WaveFileWriter(wav, KokoroPlayback.waveFormat))
            writer.Write(pcm, 0, pcm.Length);
        return wav.ToArray();
    }

    public static void Unload()
    {
        lock (gate)
        {
            try { synthesizer?.Dispose(); } catch { }
            synthesizer = null;
            status = "Neural voice not loaded";
        }
    }
}
