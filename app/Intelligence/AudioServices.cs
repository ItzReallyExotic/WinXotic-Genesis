using System.Diagnostics;
using System.Speech.Recognition;
using System.Speech.Synthesis;
using GHelper.Intelligence;
using NAudio.Wave;

namespace GHelper.Intelligence;

public sealed record SpeechPlaybackResult(bool Played, double DurationSeconds, int FramesAnalyzed, string? Error = null);
public sealed record RecognitionResult(bool Success, string Text, double Confidence, string? Error = null);

// Real microphone capture. PCM frames go to the analyzer and then to the shared Atomic Core state.
public sealed class MicrophoneCapture : IDisposable
{
    private readonly AudioReactiveAnalyzer analyzer = new();
    private WaveInEvent? input;
    private WaveFileWriter? writer;
    private string? recordPath;
    private long frames;
    private double lastRms, lastPeak;

    public bool IsCapturing { get; private set; }
    public double LastRms => lastRms;
    public double LastPeak => lastPeak;
    public long FramesAnalyzed => frames;
    public double NoiseFloor => analyzer.NoiseFloor;
    public event Action<AudioFrame>? Frame;
    // Raw 16 kHz mono PCM frames for the conversation speech segmenter.
    public event Action<float[]>? Samples;

    public static string[] Devices()
    {
        try
        {
            int count = WaveInEvent.DeviceCount;
            var names = new string[count];
            for (int i = 0; i < count; i++) names[i] = WaveInEvent.GetCapabilities(i).ProductName;
            return names;
        }
        catch { return []; }
    }

    public void Start(bool recordToFile = false)
    {
        if (IsCapturing) return;
        int device = IntelligenceSettings.MicrophoneDevice;
        if (device < 0 || device >= WaveInEvent.DeviceCount) device = 0;
        analyzer.Reset();
        frames = 0;
        recordPath = null;
        input = new WaveInEvent
        {
            DeviceNumber = device,
            WaveFormat = new WaveFormat(16000, 16, 1),
            BufferMilliseconds = 25,
            NumberOfBuffers = 3
        };
        if (recordToFile)
        {
            recordPath = Path.Combine(Path.GetTempPath(), "winxotic-voice-" + Guid.NewGuid().ToString("N") + ".wav");
            writer = new WaveFileWriter(recordPath, input.WaveFormat);
        }
        input.DataAvailable += OnData;
        input.RecordingStopped += (_, _) => { IsCapturing = false; };
        input.StartRecording();
        IsCapturing = true;
    }

    public string? Stop(bool keepRecording = false)
    {
        if (!IsCapturing && input == null) return null;
        try { input?.StopRecording(); } catch { }
        try { input?.Dispose(); } catch { }
        input = null;
        IsCapturing = false;
        string? path = recordPath;
        try { writer?.Flush(); writer?.Dispose(); } catch { }
        writer = null;
        if (!keepRecording && path != null)
        {
            try { File.Delete(path); } catch { }
            path = null;
        }
        recordPath = null;
        return path;
    }

    private void OnData(object? sender, WaveInEventArgs e)
    {
        if (e.BytesRecorded <= 0) return;
        writer?.Write(e.Buffer, 0, e.BytesRecorded);
        int count = e.BytesRecorded / 2;
        var samples = new float[count];
        for (int i = 0; i < count; i++)
        {
            short s = (short)(e.Buffer[i * 2] | (e.Buffer[i * 2 + 1] << 8));
            samples[i] = s / 32768f;
        }
        double dt = count / 16000.0;
        var frame = analyzer.Process(samples, 16000, dt);
        lastRms = frame.Rms; lastPeak = frame.Peak; frames++;
        // Publish audio to the shared visual state only when it changed meaningfully. During
        // digital silence this avoids 40 Hz WPF/UI wakeups while keeping attacks responsive.
        long now = Environment.TickCount64;
        bool changed = VisualAudioEnabled && (frame.VoiceActivity || Math.Abs(frame.Level - publishedLevel) > 0.006
            || Math.Abs(frame.Rms - publishedRms) > 0.0015 || now - lastPublish >= 150);
        if (changed)
        {
            publishedLevel = frame.Level; publishedRms = frame.Rms; lastPublish = now;
            IntelligenceState.Shared.SetAudio(frame);
        }
        Frame?.Invoke(frame);
        Samples?.Invoke(samples);
    }

    private double publishedLevel, publishedRms;
    private long lastPublish;
    // Standby wake-word listening keeps the microphone pipeline alive but does not publish
    // audio frames to the shared visual state, so the UI makes no per-frame wakeups.
    public volatile bool VisualAudioEnabled = true;

    public void Dispose() => Stop(false);
}

// Offline speech synthesis. Kokoro neural voices are primary; Windows SAPI is the fallback.
// Synthesis and playback run on background threads. Stop() only signals cancellation so it
// never blocks the WinXotic UI thread.
public sealed class SpeechService : IDisposable
{
    private readonly object gate = new();
    private CancellationTokenSource? speakCts;
    private WaveOutEvent? output;
    private Task? activePlayback;
    private long playbackFrames;
    private double lastSyncMs;
    private double lastPositionMs;

    public bool IsSpeaking => IntelligenceState.Shared.State == IntelligenceVisualState.Speaking;
    public double PlaybackLevel { get; private set; }
    public long PlaybackFrames => Interlocked.Read(ref playbackFrames);
    public double LastSyncMs => lastSyncMs;
    public double LastPositionMs => lastPositionMs;
    public event Action? SpeakingStarted;
    public event Action? SpeakingEnded;

    public static WhisperRecognizer SharedRecognizer { get; } = new();
    public WhisperRecognizer Recognizer => SharedRecognizer;
    public static IReadOnlyList<VoiceDescriptor> VoiceCatalog => NeuralVoiceCatalog.Voices;
    public static string EngineStatus => IntelligenceSettings.UseNeuralVoice ? NeuralVoiceService.Status : "Windows SAPI fallback";

    public static string[] Voices()
    {
        try { using var synth = new SpeechSynthesizer(); return synth.GetInstalledVoices().Where(v => v.Enabled).Select(v => v.VoiceInfo.Name).ToArray(); }
        catch { return []; }
    }

    // Synchronous helper for non-UI callers and tests. The app uses SpeakAsync.
    public SpeechPlaybackResult Speak(string text, CancellationToken token = default, string? voiceOverride = null) =>
        Task.Run(() => SpeakCoreAsync(text, token, voiceOverride), token).GetAwaiter().GetResult();

    public Task<SpeechPlaybackResult> SpeakAsync(string text, CancellationToken token = default, string? voiceOverride = null)
    {
        Stop();
        var task = Task.Run(() => SpeakCoreAsync(text, token, voiceOverride), token);
        lock (gate) activePlayback = task;
        return task;
    }

    public Task<SpeechPlaybackResult> PreviewVoiceAsync(string voiceId, string sample, CancellationToken token = default) =>
        SpeakAsync(sample, token, voiceId);

    private async Task<SpeechPlaybackResult> SpeakCoreAsync(string text, CancellationToken token, string? voiceOverride)
    {
        if (string.IsNullOrWhiteSpace(text)) return new SpeechPlaybackResult(false, 0, 0, "No text to speak.");
        var cts = CancellationTokenSource.CreateLinkedTokenSource(token);
        lock (gate) speakCts = cts;
        try
        {
            byte[] wav = await SynthesizeAsync(text, voiceOverride, cts.Token).ConfigureAwait(false);
            cts.Token.ThrowIfCancellationRequested();
            if (wav.Length < 44) return new SpeechPlaybackResult(false, 0, 0, "Speech synthesis returned no audio.");
            using var ms = new MemoryStream(wav);
            using var reader = new WaveFileReader(ms);
            var provider = reader.ToSampleProvider();
            var all = new List<float>();
            var buffer = new float[reader.WaveFormat.SampleRate * reader.WaveFormat.Channels];
            int read;
            while ((read = provider.Read(buffer, 0, buffer.Length)) > 0) for (int i = 0; i < read; i++) all.Add(buffer[i]);
            if (all.Count == 0) return new SpeechPlaybackResult(false, 0, 0, "Speech audio contained no samples.");
            cts.Token.ThrowIfCancellationRequested();
            double duration = all.Count / (double)(reader.WaveFormat.SampleRate * reader.WaveFormat.Channels);
            var analyzer = new AudioReactiveAnalyzer();
            reader.Position = 0;
            var waveOut = new WaveOutEvent { DeviceNumber = IntelligenceSettings.OutputDevice, DesiredLatency = 80, Volume = Math.Clamp(IntelligenceSettings.SpeechVolume / 100f, 0f, 1f) };
            lock (gate) output = waveOut;
            waveOut.Init(reader);
            PlaybackLevel = 0;
            IntelligenceState.Shared.SetState(IntelligenceVisualState.Speaking, "Speaking");
            SpeakingStarted?.Invoke();
            waveOut.Play();
            var sw = Stopwatch.StartNew();
            int frames = 0;
            int channels = reader.WaveFormat.Channels;
            int sampleRate = reader.WaveFormat.SampleRate;
            int window = Math.Max(1, (int)(sampleRate * 0.025));
            while (waveOut.PlaybackState == PlaybackState.Playing && !cts.IsCancellationRequested)
            {
                long posBytes = waveOut.GetPosition();
                int sampleIndex = (int)Math.Clamp(posBytes / 2 / channels, 0, Math.Max(0, all.Count - 1));
                int start = Math.Max(0, sampleIndex - window / 2);
                int len = Math.Min(window, all.Count - start);
                var slice = new float[len];
                all.CopyTo(start, slice, 0, len);
                var frame = analyzer.Process(slice, sampleRate, 0.025);
                PlaybackLevel = frame.Level;
                IntelligenceState.Shared.SetAudio(frame);
                playbackFrames++;
                frames++;
                lastSyncMs = sw.Elapsed.TotalMilliseconds;
                lastPositionMs = posBytes / (double)reader.WaveFormat.AverageBytesPerSecond * 1000.0;
                await Task.Delay(20).ConfigureAwait(false);
            }
            bool cancelled = cts.IsCancellationRequested;
            PlaybackLevel = 0;
            try { waveOut.Stop(); } catch { }
            try { waveOut.Dispose(); } catch { }
            lock (gate) { if (ReferenceEquals(output, waveOut)) output = null; }
            IntelligenceState.Shared.ResetAudio();
            if (cancelled) IntelligenceState.Shared.SetState(IntelligenceVisualState.Interrupted, "Stopped");
            else IntelligenceState.Shared.SetState(IntelligenceVisualState.Idle, "Ready");
            SpeakingEnded?.Invoke();
            return new SpeechPlaybackResult(!cancelled, duration, frames, cancelled ? "Stopped" : null);
        }
        catch (OperationCanceledException)
        {
            IntelligenceState.Shared.ResetAudio();
            IntelligenceState.Shared.SetState(IntelligenceVisualState.Interrupted, "Stopped");
            SpeakingEnded?.Invoke();
            return new SpeechPlaybackResult(false, 0, 0, "Stopped");
        }
        catch (Exception ex)
        {
            Logger.WriteLine("Speech playback failed: " + ex.Message);
            IntelligenceState.Shared.ResetAudio();
            IntelligenceState.Shared.SetState(IntelligenceVisualState.Idle, "Speech unavailable");
            SpeakingEnded?.Invoke();
            return new SpeechPlaybackResult(false, 0, 0, ex.Message);
        }
        finally
        {
            lock (gate) { if (ReferenceEquals(speakCts, cts)) speakCts = null; }
            cts.Dispose();
        }
    }

    public void Stop()
    {
        lock (gate)
        {
            try { speakCts?.Cancel(); } catch { }
        }
        if (IntelligenceState.Shared.State == IntelligenceVisualState.Speaking)
        {
            IntelligenceState.Shared.ResetAudio();
            IntelligenceState.Shared.SetState(IntelligenceVisualState.Interrupted, "Stopped");
        }
    }

    private static async Task<byte[]> SynthesizeAsync(string text, string? voiceOverride, CancellationToken token)
    {
        if (IntelligenceSettings.UseNeuralVoice)
        {
            try
            {
                string voiceId = voiceOverride ?? IntelligenceSettings.VoiceName;
                if (!NeuralVoiceCatalog.Contains(voiceId)) voiceId = NeuralVoiceCatalog.DefaultId;
                float speed = 1.0f + IntelligenceSettings.SpeechRate * 0.06f;
                return await NeuralVoiceService.SynthesizeAsync(text, voiceId, speed, token).ConfigureAwait(false);
            }
            catch (OperationCanceledException) { throw; }
            catch (Exception ex)
            {
                Logger.WriteLine("Neural voice failed, using SAPI fallback: " + ex.Message);
                NeuralVoiceService.SetError(ex.Message);
            }
        }
        return await Task.Run(() => SynthesizeSapi(text, voiceOverride), token).ConfigureAwait(false);
    }

    private static byte[] SynthesizeSapi(string text, string? voiceOverride)
    {
        using var synth = new SpeechSynthesizer();
        string wanted = voiceOverride ?? IntelligenceSettings.VoiceName;
        if (!string.IsNullOrWhiteSpace(wanted))
        {
            try { synth.SelectVoice(wanted); } catch { }
        }
        synth.Volume = IntelligenceSettings.SpeechVolume;
        synth.Rate = IntelligenceSettings.SpeechRate;
        using var ms = new MemoryStream();
        synth.SetOutputToWaveStream(ms);
        synth.Speak(text);
        return ms.ToArray();
    }

    public static RecognitionResult RecognizeFile(string wavPath)
    {
        // Primary engine: local whisper.cpp (small.en). Windows SAPI dictation is kept only
        // as a fallback when the whisper model is absent and cannot be downloaded.
        try
        {
            var result = SharedRecognizer.TranscribeAsync(wavPath, CancellationToken.None).GetAwaiter().GetResult();
            if (result.Success) return new RecognitionResult(true, result.Text, result.Confidence, null);
            bool modelMissing = result.Error != null && (result.Error.Contains("not installed", StringComparison.OrdinalIgnoreCase) || result.Error.Contains("could not load", StringComparison.OrdinalIgnoreCase));
            if (!modelMissing) return new RecognitionResult(false, "", 0, result.Error);
        }
        catch (Exception ex) { Logger.WriteLine("Whisper recognition failed, trying SAPI fallback: " + ex.Message); }
        try
        {
            var info = SpeechRecognitionEngine.InstalledRecognizers().FirstOrDefault();
            if (info == null) return new RecognitionResult(false, "", 0, "No offline speech recognizer is installed.");
            using var engine = new SpeechRecognitionEngine(info);
            engine.LoadGrammar(new DictationGrammar());
            engine.SetInputToWaveFile(wavPath);
            var result = engine.Recognize();
            return result == null
                ? new RecognitionResult(false, "", 0, "Speech was not recognized.")
                : new RecognitionResult(true, result.Text, result.Confidence, null);
        }
        catch (Exception ex) { return new RecognitionResult(false, "", 0, ex.Message); }
    }


    public void Dispose()
    {
        Stop();
        NeuralVoiceService.Unload();
    }
}
