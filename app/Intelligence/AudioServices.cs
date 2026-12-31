using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Speech.Recognition;
using System.Speech.Synthesis;
using GHelper.Intelligence;
using NAudio.Wave;
using NAudio.CoreAudioApi;
using System.Security.Cryptography;
using System.Text;

namespace GHelper.Intelligence;

public sealed record SpeechPlaybackResult(bool Played, double DurationSeconds, int FramesAnalyzed, string? Error = null);
public sealed record RecognitionResult(bool Success, string Text, double Confidence, string? Error = null);

// Real microphone capture. PCM frames go to the analyzer and then to the shared Atomic Core state.
public sealed class MicrophoneCapture : IDisposable
{
    private readonly AudioReactiveAnalyzer analyzer = new();
    private readonly object captureGate = new();
    private WaveInEvent? input;
    private WaveFileWriter? writer;
    private string? recordPath;
    private long frames;
    private double lastRms, lastPeak;
    private bool stopping;
    private int generation;
    private CancellationTokenSource? virtualMicCts;
    private Thread? virtualMicThread;
    [DllImport("winmm.dll", EntryPoint = "timeBeginPeriod")] private static extern uint TimeBeginPeriod(uint uPeriod);
    [DllImport("winmm.dll", EntryPoint = "timeEndPeriod")] private static extern uint TimeEndPeriod(uint uPeriod);

    public bool IsCapturing { get; private set; }
    internal volatile string? ActiveInput;
    private string? failedInput;
    private long retryInput;
    private static bool MixerMuted()
    {
        // A stale backup can predate a privacy mute. A missing profile is normal
        // on first run, but an unreadable current profile must not reopen the mic.
        if(!MixerProfileStore.User.TryReadCurrentRoutes(out var json))return true;
        using var doc=System.Text.Json.JsonDocument.Parse(json);
        if(doc.RootElement.ValueKind==System.Text.Json.JsonValueKind.Null)return false;
        return doc.RootElement.TryGetProperty("MutedBuses",out var masks) &&
            masks.ValueKind==System.Text.Json.JsonValueKind.Object && masks.TryGetProperty("Mic",out var mic) &&
            mic.ValueKind==System.Text.Json.JsonValueKind.Number && mic.TryGetInt32(out int mask) && (mask&63)==63;
    }
    internal static string? DesiredInput(string? excluded=null)
    {
        if(MixerMuted())return null;
        string preferred=MixerInput();
        using var system=new MMDeviceEnumerator();
        string? Default(Role role){
            try{using var d=system.GetDefaultAudioEndpoint(DataFlow.Capture,role);return d.ID;}
            catch(COMException){return null;}
        }
        var candidates=Inputs(preferred).Select(d=>(d.Id,Name:d.Label)).ToArray();
        bool Muted(string id){
            using var mic=system.GetDevice(id);
            return mic.AudioEndpointVolume.Mute;
        }
        return AxiomAudioRoute.Input(preferred,IntelligenceSettings.MicrophoneEndpoint,
            Default(Role.Multimedia),Default(Role.Communications),candidates,excluded,Muted);
    }
    internal string? NextInput()=>DesiredInput(Environment.TickCount64<retryInput?failedInput:null);
    public double LastRms => lastRms;
    public double LastPeak => lastPeak;
    public long FramesAnalyzed => frames;
    public double NoiseFloor => analyzer.NoiseFloor;
    public event Action<AudioFrame>? Frame;
    // Raw 16 kHz mono PCM frames for the conversation speech segmenter.
    public event Action<float[]>? Samples;
    // Raised when Windows ends capture unexpectedly (device removed, driver reset, sleep, error).
    public event Action<string?>? CaptureStopped;

    internal sealed record MicChoice(string Id, string Label, int Index)
    {
        public override string ToString() => Label;
    }

    [DllImport("winmm.dll")]
    private static extern uint waveInMessage(nint device, uint message, nint first, nint second);

    // mmddk.h DRV_QUERYFUNCTIONINSTANCEIDSIZE and DRV_QUERYFUNCTIONINSTANCEID.
    // An index can change on every unplug. Query the endpoint ID without opening the mic.
    private static string EndpointId(int index)
    {
        if (index < 0) return "";
        var buffer = Marshal.AllocHGlobal(4096);
        try
        {
            if (waveInMessage(index, 0x812, buffer, 0) != 0) return "";
            int bytes = Marshal.ReadInt32(buffer);
            if (bytes < 4 || bytes > 4096 || bytes % 2 != 0) return "";
            if (waveInMessage(index, 0x811, buffer, bytes) != 0) return "";
            return Marshal.PtrToStringUni(buffer, bytes / 2).TrimEnd('\0');
        }
        finally { Marshal.FreeHGlobal(buffer); }
    }

    private static string MixerInput()=>MixerProfileStore.User.Read("wx_mic_device",AppConfig.GetString("wx_mic_device",""));
    internal static List<MicChoice> Inputs()=>Inputs(MixerInput());
    private static List<MicChoice> Inputs(string preferred)
    {
        using var system = new MMDeviceEnumerator();
        var choices = new List<MicChoice>();
        int count = WaveInEvent.DeviceCount;
        for (int i = 0; i < count; i++)
        {
            try
            {
                var id = EndpointId(i);
                if (id.Length == 0) continue;
                using var device = system.GetDevice(id);
                // Match ResolveMic: hands-free mode requires an explicit mixer choice.
                if (device.State != DeviceState.Active || !SettingsForm.IsMic(device) ||
                    (!string.Equals(preferred,id,StringComparison.OrdinalIgnoreCase) && SettingsForm.CallAudio(device))) continue;
                choices.Add(new(id, device.FriendlyName, i));
            }
            catch (COMException) { } // Removed during enumeration.
        }
        return choices;
    }

    public static string[] Devices()
    {
        try
        {
            return Inputs().Select(d => d.Label).ToArray();
        }
        catch { return []; }
    }

    public void Start(bool recordToFile = false)
    {
        lock (captureGate)
        {
            if (IsCapturing) return;
            // Opt-in synthetic microphone source for repeatable runtime validation. It is
            // active only when the test environment variable is set and otherwise has no effect.
            string? testWav = Environment.GetEnvironmentVariable("WINXOTIC_AXIOM_TEST_WAV");
            if (!string.IsNullOrWhiteSpace(testWav))
            {
                if (!File.Exists(testWav)) throw new FileNotFoundException("Synthetic audio source unavailable.");
                StartVirtualMic(testWav);
                return;
            }
            for(int attempt=0;attempt<2;attempt++)
            {
                var id=NextInput();
                if(id==null)break;
                var selected=Inputs().FirstOrDefault(d=>d.Id==id);
                if(selected==null || EndpointId(selected.Index)!=id)continue;
                try
                {
                    StartCore(selected.Index,recordToFile);
                    ActiveInput=id;
                    return;
                }
                catch(Exception ex) when(ex is NAudio.MmException or COMException)
                {
                    CleanupFailedStart();
                    if(ex.HResult==unchecked((int)0x80070005))throw;
                    failedInput=id;
                    retryInput=Environment.TickCount64+30000;
                }
            }
            throw new InvalidOperationException("Check mixer microphone, mute and Windows access.");
        }
    }

    private void StartCore(int device, bool recordToFile)
    {
        analyzer.Reset();
        frames = 0;
        recordPath = null;
        int myGeneration = ++generation;
        var source = new WaveInEvent
        {
            DeviceNumber = device,
            WaveFormat = new WaveFormat(16000, 16, 1),
            BufferMilliseconds = 25,
            NumberOfBuffers = 3
        };
        input = source;
        if (recordToFile)
        {
            recordPath = Path.Combine(Path.GetTempPath(), "winxotic-voice-" + Guid.NewGuid().ToString("N") + ".wav");
            writer = new WaveFileWriter(recordPath, source.WaveFormat);
        }
        source.DataAvailable += OnData;
        source.RecordingStopped += (_, e) => OnRecordingStopped(myGeneration, e.Exception);
        try
        {
            source.StartRecording();
        }
        catch
        {
            input = null;
            try { source.Dispose(); } catch { }
            try { writer?.Dispose(); } catch { }
            writer = null;
            if (recordPath != null) { try { File.Delete(recordPath); } catch { } recordPath = null; }
            throw;
        }
        IsCapturing = true;
    }

    private void StartVirtualMic(string wavPath)
    {
        analyzer.Reset();
        frames = 0;
        recordPath = null;
        int myGeneration = ++generation;
        var cts = new CancellationTokenSource();
        virtualMicCts = cts;
        IsCapturing = true;
        Logger.WriteLine("Microphone test source active");
        var token = cts.Token;
        virtualMicThread = new Thread(() => RunVirtualMic(wavPath, myGeneration, token))
        {
            IsBackground = true,
            Name = "AxiomTestMic",
            Priority = ThreadPriority.AboveNormal
        };
        virtualMicThread.Start();
    }

    private void RunVirtualMic(string wavPath, int myGeneration, CancellationToken token)
    {
        TimeBeginPeriod(1);
        try
        {
            float[] clip;
            using (var reader = new WaveFileReader(wavPath))
            {
                var provider = reader.ToSampleProvider();
                var all = new List<float>();
                var buffer = new float[4096];
                int read;
                while ((read = provider.Read(buffer, 0, buffer.Length)) > 0)
                    for (int i = 0; i < read; i++) all.Add(buffer[i]);
                int channels = Math.Max(1, reader.WaveFormat.Channels);
                int sourceFrames = all.Count / channels;
                var mono = new float[sourceFrames];
                for (int i = 0; i < sourceFrames; i++)
                {
                    double sum = 0;
                    for (int c = 0; c < channels; c++) sum += all[i * channels + c];
                    mono[i] = (float)(sum / channels);
                }
                int sourceRate = reader.WaveFormat.SampleRate;
                if (sourceRate == 16000) clip = mono;
                else
                {
                    int length = Math.Max(1, (int)Math.Round(mono.Length * 16000.0 / sourceRate));
                    var output = new float[length];
                    double step = (double)sourceRate / 16000.0;
                    for (int i = 0; i < length; i++)
                    {
                        double position = i * step;
                        int index = (int)position;
                        double fraction = position - index;
                        float a = mono[Math.Min(index, mono.Length - 1)];
                        float b = mono[Math.Min(index + 1, mono.Length - 1)];
                        output[i] = (float)(a + (b - a) * fraction);
                    }
                    clip = output;
                }
            }
            int repeats = int.TryParse(Environment.GetEnvironmentVariable("WINXOTIC_AXIOM_TEST_REPEAT"), out int r) ? Math.Clamp(r, 1, 100) : 1;
            int gapMs = int.TryParse(Environment.GetEnvironmentVariable("WINXOTIC_AXIOM_TEST_GAP_MS"), out int g) ? Math.Clamp(g, 1000, 30000) : 7000;
            int leadMs = int.TryParse(Environment.GetEnvironmentVariable("WINXOTIC_AXIOM_TEST_LEAD_MS"), out int l) ? Math.Clamp(l, 0, 15000) : 3000;
            Thread.Sleep(leadMs);
            // Feed exactly one 25 ms frame per 25 ms of wall-clock time from a dedicated thread
            // so the synthetic microphone matches real 16 kHz capture timing without bursts.
            var sw = Stopwatch.StartNew();
            long frameIndex = 0;
            long offsetMs = 0;
            void Feed(float[] data)
            {
                int off = 0;
                while (off < data.Length && !token.IsCancellationRequested)
                {
                    long targetMs = offsetMs + frameIndex * 25L;
                    long now = sw.ElapsedMilliseconds;
                    if (now - targetMs > 200) { offsetMs = now - frameIndex * 25L; targetMs = now; }
                    while (sw.ElapsedMilliseconds < targetMs && !token.IsCancellationRequested) Thread.Sleep(1);
                    if (token.IsCancellationRequested) break;
                    int len = Math.Min(400, data.Length - off);
                    var frame = new float[len];
                    Array.Copy(data, off, frame, 0, len);
                    PublishSamples(frame);
                    off += len;
                    frameIndex++;
                }
            }
            var sil = new float[400];
            for (int i = 0; i < repeats && !token.IsCancellationRequested; i++)
            {
                Feed(clip);
                int gapFrames = gapMs / 25;
                for (int j = 0; j < gapFrames && !token.IsCancellationRequested; j++) Feed(sil);
            }
            while (!token.IsCancellationRequested) Feed(sil);
        }
        catch (Exception ex) { Logger.WriteLine("Test microphone source failed: " + ex.GetType().Name); }
        finally { TimeEndPeriod(1); }
    }

    private void CleanupFailedStart()
    {
        try { input?.Dispose(); } catch { }
        input = null;
        try { writer?.Dispose(); } catch { }
        writer = null;
        if (recordPath != null) { try { File.Delete(recordPath); } catch { } recordPath = null; }
        IsCapturing = false;
    }

    private void OnRecordingStopped(int myGeneration, Exception? error)
    {
        // Ignore callbacks from an old device after an explicit stop or a new session start.
        bool unexpected;
        lock (captureGate)
        {
            if (myGeneration != generation) return;
            unexpected = !stopping;
            if (unexpected) IsCapturing = false;
        }
        if (!unexpected) return;
        Logger.WriteLine("Microphone capture stopped unexpectedly" + (error != null ? ": " + error.GetType().Name : ""));
        try { CaptureStopped?.Invoke(error?.Message); } catch { }
    }

    public string? Stop(bool keepRecording = false)
    {
        lock (captureGate)
        {
            stopping = true;
            ActiveInput=null;
            generation++;
            var testCts = virtualMicCts;
            virtualMicCts = null;
            if (testCts != null) { try { testCts.Cancel(); } catch { } try { testCts.Dispose(); } catch { } }
            if (!IsCapturing && input == null)
            {
                stopping = false;
                return null;
            }
            var source = input;
            input = null;
            IsCapturing = false;
            try { source?.StopRecording(); } catch { }
            try { source?.Dispose(); } catch { }
            string? path = recordPath;
            try { writer?.Flush(); writer?.Dispose(); } catch { }
            writer = null;
            if (!keepRecording && path != null)
            {
                try { File.Delete(path); } catch { }
                path = null;
            }
            recordPath = null;
            stopping = false;
            return path;
        }
    }

    private void OnData(object? sender, WaveInEventArgs e)
    {
        if (e.BytesRecorded <= 0) return;
        if (sender is WaveInEvent source && !ReferenceEquals(source, input)) return;
        writer?.Write(e.Buffer, 0, e.BytesRecorded);
        int count = e.BytesRecorded / 2;
        var samples = new float[count];
        for (int i = 0; i < count; i++)
        {
            short s = (short)(e.Buffer[i * 2] | (e.Buffer[i * 2 + 1] << 8));
            samples[i] = s / 32768f;
        }
        PublishSamples(samples);
    }

    private void PublishSamples(float[] samples)
    {
        int count = samples.Length;
        if (count == 0) return;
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

    // Pre-cached spoken wake acknowledgement. "Yes?" is synthesized once with the currently
    // selected voice, stored in memory and on local disk, and played immediately when the
    // keyword spotter fires. Wake latency therefore does not depend on the LLM, Whisper,
    // network access or loading the neural voice model.
    public const string WakeAckPhrase = "Yes?";
    internal const string ConversationNotice = "Conversation started. I'm listening.";
    private static string NoticePath(string selectedPath) => selectedPath + ".conversation-v1.dat";

    // Cache only the fixed spoken consent indication, never a user utterance or a model reply.
    private static byte[]? ReadNotice(string selectedPath)
    {
        string path = NoticePath(selectedPath);
        try
        {
            if (!File.Exists(path) || new FileInfo(path).Length is < 44 or > 2_000_000) return null;
            byte[] bytes = AxiomDpapi.Unprotect(File.ReadAllBytes(path));
            using var wav = new WaveFileReader(new MemoryStream(bytes));
            if (wav.TotalTime.TotalSeconds is >= 0.5 and <= 10) return bytes;
        }
        catch (Exception ex) { Logger.WriteLine("Conversation notice unavailable " + ex.GetType().Name); }
        return null;
    }
    private readonly object ackGate = new();
    private CancellationTokenSource? ackCts;
    private WasapiOut? ackOutput;

    // Never follow WAVE_MAPPER to System, a broadcast bus or a stale device index.
    // Resolve a physical destination for each clip and keep it until the clip ends.
    internal static MMDevice PersonalOutput()=>ResolveOutput(null);
    private static MMDevice ResolveOutput(string? excluded)
    {
        using var system = new MMDeviceEnumerator();
        string? preferred=null, alternate=null, normal=null;
        try
        {
            if(!MixerProfileStore.User.TryReadCurrentRoutes(out var json))
                throw new InvalidOperationException("Mixer listening preferences are unavailable.");
            using var profile = System.Text.Json.JsonDocument.Parse(json);
            var root = profile.RootElement;
            if(root.ValueKind==System.Text.Json.JsonValueKind.Object)
            {
                bool useB=root.TryGetProperty("UseB",out var b) && b.ValueKind==System.Text.Json.JsonValueKind.True;
                string? Id(string key)=>root.TryGetProperty(key,out var v) && v.ValueKind==System.Text.Json.JsonValueKind.String ? v.GetString() : null;
                preferred=Id(useB?"ListenerB":"ListenerA");
                alternate=Id(useB?"ListenerA":"ListenerB");
            }
        }
        catch(System.Text.Json.JsonException ex){throw new InvalidOperationException("Invalid mixer listening preferences.",ex);}
        try { using var d = system.GetDefaultAudioEndpoint(DataFlow.Render, Role.Multimedia); normal = d.ID; }
        catch (COMException) { }
        // A virtual System Sounds default cannot play speech directly. Resolve
        // the same physical fallback as the mixer without changing Windows.
        var outputs=new List<(string Id,string Name)>();
        foreach(var device in system.EnumerateAudioEndPoints(DataFlow.Render,DeviceState.Active))
        using(device)
        try
        {
            if(device.ID!=excluded && MixerMicrophone.Output(device.FriendlyName,SettingsForm.EndpointKind(device)) &&
               MixerMicrophone.Hardware(device.DeviceFriendlyName) &&
               (device.ID==preferred || device.ID==alternate || !MixerMicrophone.CallAudio(null,device.FriendlyName)))
                outputs.Add((device.ID,device.FriendlyName));
        }
        catch(COMException){ /* disconnected during enumeration */ }
        var selected=MixerMicrophone.PickListener(preferred,alternate,null,normal,outputs);
        if(selected!=null)
        {
            var listener=system.GetDevice(selected);
            try
            {
                // A mute is intentional. Never retry a muted clip on another endpoint.
                if(listener.AudioEndpointVolume.Mute)throw new ListenerMutedException();
                return listener;
            }
            catch{listener.Dispose();throw;}
        }
        throw new InvalidOperationException("Choose physical headphones or speakers in Saved listening devices for Axiom.");
    }
    private sealed class ListenerMutedException() : InvalidOperationException("Personal listening device is muted.") { }
    private volatile bool wakeAckPlaying;
    private double wakeAckLevel;
    private long lastWakeAckEndTick;
    private double lastWakeAckLevel;
    private static readonly object ackCacheGate = new();
    private static string? cachedAckKey;
    private static byte[]? cachedAckWav;
    private static byte[]? fallbackAckWav;
    private static int ackPrepBusy;
    private static string? ackPrepFailedKey;
    private static long ackPrepFailedTick;
    private static long lastVoiceSynthesisTick;
    public static long LastVoiceSynthesisTick => Interlocked.Read(ref lastVoiceSynthesisTick);
    public bool IsWakeAckPlaying => wakeAckPlaying;
    public double WakeAckLevel => wakeAckLevel;
    public long LastWakeAckEndTick => Interlocked.Read(ref lastWakeAckEndTick);
    public double LastWakeAckLevel => lastWakeAckLevel;
    public string WakeAckVoiceKey => (IntelligenceSettings.UseNeuralVoice ? "neural:" : "sapi:")
        + (IntelligenceSettings.VoiceName ?? "default") + ":r" + IntelligenceSettings.SpeechRate;
    public bool IsWakeAckCacheReady => TryGetCurrentAck(WakeAckVoiceKey, out _);
    private static string WakeAckCacheDir => Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
        "WinXotic", "Intelligence", "VoiceCache");
    private static string WakeAckPath(string key)
    {
        string hash = Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(key)))[..16].ToLowerInvariant();
        return Path.Combine(WakeAckCacheDir, "wake-ack-" + hash + ".wav");
    }
    private static string FallbackAckPath => Path.Combine(WakeAckCacheDir, "wake-ack-fallback.wav");

    private static bool TryGetCurrentAck(string key, out byte[] wav)
    {
        wav = [];
        lock (ackCacheGate)
        {
            if (cachedAckKey == key && cachedAckWav != null) { wav = cachedAckWav; return true; }
        }
        try
        {
            string path = WakeAckPath(key);
            if (!File.Exists(path)) return false;
            byte[] bytes = File.ReadAllBytes(path);
            if (bytes.Length < 44) return false;
            lock (ackCacheGate) { cachedAckKey = key; cachedAckWav = bytes; }
            wav = bytes;
            return true;
        }
        catch { return false; }
    }

    private static bool TryGetFallbackAck(out byte[] wav)
    {
        lock (ackCacheGate)
        {
            if (fallbackAckWav != null) { wav = fallbackAckWav; return true; }
        }
        try
        {
            if (!File.Exists(FallbackAckPath)) { wav = []; return false; }
            byte[] bytes = File.ReadAllBytes(FallbackAckPath);
            if (bytes.Length < 44) { wav = []; return false; }
            lock (ackCacheGate) { fallbackAckWav = bytes; }
            wav = bytes;
            return true;
        }
        catch { wav = []; return false; }
    }

    private static void SaveAckCache(string key, byte[] wav, bool fallback)
    {
        try
        {
            Directory.CreateDirectory(WakeAckCacheDir);
            string path = fallback ? FallbackAckPath : WakeAckPath(key);
            File.WriteAllBytes(path, wav);
        }
        catch { }
        lock (ackCacheGate)
        {
            if (fallback) fallbackAckWav = wav;
            else { cachedAckKey = key; cachedAckWav = wav; }
        }
    }

    // Builds the selected-voice acknowledgment cache in a short-lived helper process while
    // Axiom is idle. Keeping model loading out of the long-lived agent protects the local
    // keyword spotter and keeps standby RAM low. A fast SAPI fallback is written first so
    // even the very first wake is immediate.
    public void PrepareWakeAck()
    {
        string key = WakeAckVoiceKey;
        if (TryGetCurrentAck(key, out _) && (!IntelligenceSettings.SpokenResponses ||
            File.Exists(NoticePath(WakeAckPath(key))))) return;
        long now = Environment.TickCount64;
        lock (ackCacheGate)
        {
            if (ackPrepFailedKey == key && now - ackPrepFailedTick < 30000) return;
        }
        if (Interlocked.CompareExchange(ref ackPrepBusy, 1, 0) != 0) return;
        _ = Task.Run(() =>
        {
            try
            {
                lock (ackCacheGate) ackPrepFailedKey = null;
                string current = WakeAckVoiceKey;
                bool neural = IntelligenceSettings.UseNeuralVoice;
                string voice = IntelligenceSettings.VoiceName ?? "default";
                int rate = IntelligenceSettings.SpeechRate;
                string exe = Environment.ProcessPath ?? Path.Combine(AppContext.BaseDirectory, "WinXoticGenesis.exe");
                var psi = new ProcessStartInfo(exe)
                {
                    UseShellExecute = false,
                    CreateNoWindow = true,
                    WindowStyle = ProcessWindowStyle.Hidden,
                    RedirectStandardOutput = true,
                    RedirectStandardError = true,
                };
                psi.ArgumentList.Add("wake-ack-cache");
                psi.ArgumentList.Add(neural ? "1" : "0");
                psi.ArgumentList.Add(voice);
                psi.ArgumentList.Add(rate.ToString());
                psi.ArgumentList.Add(FallbackAckPath);
                psi.ArgumentList.Add(WakeAckPath(current));
                bool notice = IntelligenceSettings.SpokenResponses;
                if (notice) psi.ArgumentList.Add("conversation");
                var sw = Stopwatch.StartNew();
                using var proc = Process.Start(psi);
                if (proc == null) throw new InvalidOperationException("Wake acknowledgment helper did not start.");
                // Drain helper output so native ONNX warnings can never fill a pipe and block it.
                proc.OutputDataReceived += (_, _) => { };
                proc.ErrorDataReceived += (_, _) => { };
                proc.BeginOutputReadLine();
                proc.BeginErrorReadLine();
                while (!proc.HasExited && sw.ElapsedMilliseconds < 30000)
                {
                    if (TryGetCurrentAck(current, out _) && (!notice || File.Exists(NoticePath(WakeAckPath(current))))) break;
                    Thread.Sleep(100);
                }
                if (TryGetCurrentAck(current, out _) && (!notice || File.Exists(NoticePath(WakeAckPath(current)))))
                    Logger.WriteLine($"Wake acknowledgement cache ready in {sw.ElapsedMilliseconds} ms via helper (voice {voice})");
                else
                {
                    lock (ackCacheGate) { ackPrepFailedKey = key; ackPrepFailedTick = Environment.TickCount64; }
                    Logger.WriteLine($"Wake acknowledgement helper did not finish in time (exit {proc.HasExited} code {(proc.HasExited ? proc.ExitCode : -1)})");
                }
            }
            catch (Exception ex)
            {
                lock (ackCacheGate) { ackPrepFailedKey = key; ackPrepFailedTick = Environment.TickCount64; }
                Logger.WriteLine("Wake acknowledgement pre-cache failed: " + ex.GetType().Name);
            }
            finally { Interlocked.Exchange(ref ackPrepBusy, 0); }
        });
    }

    // Runs in a separate short-lived process (launched with "wake-ack-cache") so loading the
    // Kokoro neural model never happens inside the long-lived microphone/wake-word agent.
    public static int GenerateWakeAckCache(string[] args)
    {
        try
        {
            if (args.Length < 6) return 2;
            bool neural = args[1] == "1";
            string voice = args[2];
            int rate = int.TryParse(args[3], out int r) ? Math.Clamp(r, -5, 5) : 0;
            string fallbackPath = args[4];
            string selectedPath = args[5];
            string dir = Path.GetDirectoryName(fallbackPath) ?? WakeAckCacheDir;
            Directory.CreateDirectory(dir);
            var sw = Stopwatch.StartNew();
            if (!File.Exists(fallbackPath) || new FileInfo(fallbackPath).Length < 44)
            {
                try
                {
                    byte[] fb = SynthesizeSapi(WakeAckPhrase, null);
                    if (fb.Length > 44) { File.WriteAllBytes(fallbackPath, fb); Logger.WriteLine($"Wake acknowledgement fallback cached ({fb.Length} bytes)"); }
                }
                catch (Exception ex) { Logger.WriteLine("Wake acknowledgement fallback cache failed: " + ex.GetType().Name); }
            }
            if (!File.Exists(selectedPath) || new FileInfo(selectedPath).Length < 44)
            {
                byte[] wav;
                try
                {
                    if (neural)
                    {
                        var descriptor = NeuralVoiceCatalog.Get(voice);
                        float speed = 1.0f + rate * 0.06f;
                        wav = NeuralVoiceService.SynthesizeAsync(WakeAckPhrase, descriptor.Id, speed, CancellationToken.None).GetAwaiter().GetResult();
                    }
                    else wav = SynthesizeSapi(WakeAckPhrase, voice);
                }
                catch (Exception ex)
                {
                    Logger.WriteLine("Neural wake acknowledgement cache failed, using SAPI fallback: " + ex.GetType().Name);
                    wav = SynthesizeSapi(WakeAckPhrase, null);
                }
                if (wav.Length > 44)
                {
                    File.WriteAllBytes(selectedPath, wav);
                    Logger.WriteLine($"Wake acknowledgement cached in {sw.ElapsedMilliseconds} ms (voice {voice}, {wav.Length} bytes)");
                }
            }
            if (args.Length > 6 && args[6] == "conversation" && ReadNotice(selectedPath) == null)
            {
                var text = SpeechTextPreparer.Prepare(ConversationNotice);
                var notice = neural
                    ? NeuralVoiceService.SynthesizeAsync(text, NeuralVoiceCatalog.Get(voice).Id,
                        1.0f + rate * 0.06f, CancellationToken.None).GetAwaiter().GetResult()
                    : SynthesizeSapi(text, voice);
                if (notice.Length <= 44) return 3;
                string path = NoticePath(selectedPath);
                string tmp = path + "." + Guid.NewGuid().ToString("N");
                File.WriteAllBytes(tmp, AxiomDpapi.Protect(notice));
                File.Move(tmp, path, true);
                Logger.WriteLine($"Conversation notice prepared in {sw.ElapsedMilliseconds} ms");
            }
            return 0;
        }
        catch (Exception ex)
        {
            Logger.WriteLine("Wake acknowledgement cache helper failed: " + ex.GetType().Name);
            return 1;
        }
    }

    // Plays the cached acknowledgment immediately after the wake beep. The measurement is
    // logged from the keyword-detection tick to the actual audio start tick.
    public void PlayWakeAcknowledgement(long wakeDetectedTick)
    {
        StopWakeAcknowledgement();
        var cts = new CancellationTokenSource();
        lock (ackGate) ackCts = cts;
        _ = Task.Run(() => RunWakeAcknowledgementAsync(wakeDetectedTick, cts));
    }

    private void RunWakeAcknowledgementAsync(long wakeDetectedTick, CancellationTokenSource cts)
    {
        var token = cts.Token;
        try
        {
            string key = WakeAckVoiceKey;
            byte[] wav;
            string source;
            if (TryGetCurrentAck(key, out wav)) source = "cached-selected-voice";
            else if (TryGetFallbackAck(out wav)) source = "cached-sapi-fallback";
            else
            {
                wav = SynthesizeSapi(WakeAckPhrase, null);
                source = "live-sapi-fallback";
                SaveAckCache("fallback", wav, true);
            }
            if (wav.Length < 44) { Logger.WriteLine("Wake acknowledgement skipped: no audio"); return; }
            // Let the short wake beep finish before starting the spoken acknowledgment.
            if (token.WaitHandle.WaitOne(150)) return;
            if (token.IsCancellationRequested) return;
            using var ms = new MemoryStream(wav);
            using var reader = new WaveFileReader(ms);
            double durationMs = reader.TotalTime.TotalMilliseconds;
            double rms = EstimateRms(reader);
            reader.Position = 0;
            using var listener = PersonalOutput();
            using var waveOut = new WasapiOut(listener, AudioClientShareMode.Shared, true, 70);
            waveOut.Init(VoiceOutput(reader,0.8f));
            long startTick;
            lock (ackGate)
            {
                // Cancellation can win while the driver is initializing.
                if (!ReferenceEquals(ackCts, cts) || token.IsCancellationRequested) return;
                ackOutput = waveOut;
                waveOut.Play();
                startTick = Environment.TickCount64;
                wakeAckLevel = Math.Clamp(rms, 0.02, 0.8);
                lastWakeAckLevel = wakeAckLevel;
                wakeAckPlaying = true;
            }
            Logger.WriteLine($"Wake acknowledgement audio started: latency={Math.Max(0, startTick - wakeDetectedTick)} ms source={source} voice={(IntelligenceSettings.UseNeuralVoice ? IntelligenceSettings.VoiceName : "sapi")} bytes={wav.Length}");
            var sw = Stopwatch.StartNew();
            double deadline = durationMs + 2500;
            while (waveOut.PlaybackState == PlaybackState.Playing && !token.IsCancellationRequested && sw.Elapsed.TotalMilliseconds < deadline)
                Thread.Sleep(15);
            bool cancelled = token.IsCancellationRequested;
            waveOut.Stop();
            Logger.WriteLine(cancelled
                ? "Wake acknowledgement stopped by interruption"
                : $"Wake acknowledgement finished (duration {durationMs:0} ms)");
        }
        catch (Exception ex)
        {
            Logger.WriteLine("Wake acknowledgement failed: " + ex.GetType().Name);
        }
        finally
        {
            lock (ackGate)
            {
                if (ReferenceEquals(ackCts, cts))
                {
                    ackCts = null;
                    if (ackOutput != null) Interlocked.Exchange(ref lastWakeAckEndTick, Environment.TickCount64);
                    ackOutput = null;
                    wakeAckPlaying = false;
                    wakeAckLevel = 0;
                }
            }
            try { cts.Dispose(); } catch { }
        }
    }

    private static double EstimateRms(WaveFileReader reader)
    {
        try
        {
            var provider = reader.ToSampleProvider();
            var buffer = new float[Math.Max(1024, reader.WaveFormat.SampleRate * reader.WaveFormat.Channels)];
            double sum = 0;
            int total = 0, read;
            while ((read = provider.Read(buffer, 0, buffer.Length)) > 0)
            {
                for (int i = 0; i < read; i++) sum += buffer[i] * buffer[i];
                total += read;
            }
            return total > 0 ? Math.Sqrt(sum / total) : 0.1;
        }
        catch { return 0.1; }
    }

    public void StopWakeAcknowledgement()
    {
        WasapiOut? device;
        lock (ackGate)
        {
            ackCts?.Cancel();
            ackCts = null;
            device = ackOutput;
            ackOutput = null;
            wakeAckPlaying = false;
            wakeAckLevel = 0;
            if (device != null) Interlocked.Exchange(ref lastWakeAckEndTick, Environment.TickCount64);
        }
        try { device?.Stop(); }
        catch (ObjectDisposedException) { /* Playback owner completed first. */ }
        catch (Exception ex) { Logger.WriteLine("Acknowledgement stop failed: " + ex.GetType().Name); }
    }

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
        SpeakAsync(text,token,voiceOverride).GetAwaiter().GetResult();

    public Task<SpeechPlaybackResult> SpeakAsync(string text, CancellationToken token = default, string? voiceOverride = null)
    {
        StopWakeAcknowledgement();
        lock (gate)
        {
            speakCts?.Cancel();
            var previous=activePlayback;
            var cts=CancellationTokenSource.CreateLinkedTokenSource(token);
            speakCts=cts;
            var task=Task.Run(async () =>
            {
                if (previous!=null) await previous.ConfigureAwait(false);
                return await SpeakCoreAsync(text,cts,voiceOverride).ConfigureAwait(false);
            });
            activePlayback=task;
            return task;
        }
    }

    public Task<SpeechPlaybackResult> PreviewVoiceAsync(string voiceId, string sample, CancellationToken token = default) =>
        SpeakAsync(sample, token, voiceId);

    // Short non-speech acknowledgement played the moment the wake word is detected. It is
    // not synthesized speech, so it cannot be transcribed as a command or wake-word echo.
    public void PlayWakeChime()
    {
        if(IntelligenceSettings.SpeechVolume==0)return;
        _ = Task.Run(() =>
        {
            try
            {
                using var stream = new MemoryStream(BuildChimeWav());
                using var reader = new WaveFileReader(stream);
                using var listener = PersonalOutput();
                using var player = new WasapiOut(listener, AudioClientShareMode.Shared, true, 70);
                player.Init(VoiceOutput(reader,1));
                player.Play();
                long until = Environment.TickCount64 + 2000;
                while (player.PlaybackState == PlaybackState.Playing && Environment.TickCount64 < until)
                    Thread.Sleep(15);
            }
            catch(ListenerMutedException) { }
            catch(Exception ex){Logger.WriteLine("Wake chime unavailable: " + ex.GetType().Name);}
        });
    }

    private static byte[] BuildChimeWav()
    {
        const int rate = 16000;
        int[] freqs = { 784, 1047 }; // G5 then C6
        int toneSamples = (int)(rate * 0.07);
        int gapSamples = (int)(rate * 0.015);
        int total = toneSamples * 2 + gapSamples;
        const double gain = 0.11; // VoiceOutput applies speech volume once, including zero.
        var pcm = new short[total];
        int pos = 0;
        for (int t = 0; t < freqs.Length; t++)
        {
            for (int i = 0; i < toneSamples; i++)
            {
                double env = Math.Sin(Math.PI * i / toneSamples); // soft fade in and out
                double value = Math.Sin(2 * Math.PI * freqs[t] * i / rate) * gain * env;
                pcm[pos++] = (short)Math.Clamp(value * 32767, -32768, 32767);
            }
            if (t == 0) pos += gapSamples;
        }
        using var memory = new MemoryStream();
        using var writer = new BinaryWriter(memory, System.Text.Encoding.ASCII, leaveOpen: true);
        int dataBytes = total * 2;
        writer.Write(System.Text.Encoding.ASCII.GetBytes("RIFF"));
        writer.Write(36 + dataBytes);
        writer.Write(System.Text.Encoding.ASCII.GetBytes("WAVEfmt "));
        writer.Write(16);
        writer.Write((short)1);
        writer.Write((short)1);
        writer.Write(rate);
        writer.Write(rate * 2);
        writer.Write((short)2);
        writer.Write((short)16);
        writer.Write(System.Text.Encoding.ASCII.GetBytes("data"));
        writer.Write(dataBytes);
        foreach (short s in pcm) writer.Write(s);
        writer.Flush();
        return memory.ToArray();
    }

    internal static string[] SpeechParts(string text)
    {
        // Prefer a full sentence. A long opening clause can also end at a natural pause.
        if(text.Length < 70) return [text];
        var match = System.Text.RegularExpressions.Regex.Match(text,
            @"^.{15,100}?(?:[!?]|[a-z]{4,}\.)(?=\s+[A-Z])", System.Text.RegularExpressions.RegexOptions.CultureInvariant,
            TimeSpan.FromMilliseconds(50));
        if (!match.Success && text.Length >= 150)
            match = System.Text.RegularExpressions.Regex.Match(text,
                @"^.{48,130}?[;:,](?=\s+[A-Za-z])", System.Text.RegularExpressions.RegexOptions.CultureInvariant,
                TimeSpan.FromMilliseconds(50));
        return match.Success ? [match.Value,text[match.Length..].TrimStart()] : [text];
    }

    // Apply gain to this stream only. WaveOut volume can affect other streams on the endpoint.
    private static IWaveProvider VoiceOutput(WaveFileReader reader, float scale) =>
        new NAudio.Wave.SampleProviders.VolumeSampleProvider(reader.ToSampleProvider())
        { Volume = scale * IntelligenceSettings.SpeechVolume / 100f }.ToWaveProvider16();

    private static async Task<WasapiOut> OpenReplyAsync(WaveFileReader reader,CancellationToken token)
    {
        string? failed=null;
        for(int attempt=0;;attempt++)
        {
            token.ThrowIfCancellationRequested();
            WasapiOut? player=null;
            try{
                using var device=ResolveOutput(failed);
                failed=device.ID;
                reader.Position=0;
                player=new WasapiOut(device,AudioClientShareMode.Shared,true,80);
                player.Init(VoiceOutput(reader,1));
                token.ThrowIfCancellationRequested();
                player.Play();
                return player;
            }catch(Exception ex){
                player?.Dispose();
                if(attempt>=4 || ex is OperationCanceledException or UnauthorizedAccessException or ListenerMutedException ||
                    ex.HResult==unchecked((int)0x80070005))throw;
                if(attempt%2==1)failed=null;
                await Task.Delay(250<<attempt,token).ConfigureAwait(false);
            }
        }
    }

    private async Task<SpeechPlaybackResult> SpeakCoreAsync(string text, CancellationTokenSource cts, string? voiceOverride)
    {
        try
        {
            cts.Token.ThrowIfCancellationRequested();
            if (string.IsNullOrWhiteSpace(text)) return new SpeechPlaybackResult(false, 0, 0, "No text to speak.");
            var preparation = Stopwatch.StartNew();
            bool notice = voiceOverride == null && text == SpeechTextPreparer.Prepare(ConversationNotice);
            byte[]? cached = notice ? ReadNotice(WakeAckPath(WakeAckVoiceKey)) : null;
            var parts = notice || voiceOverride != null || !IntelligenceSettings.UseNeuralVoice ? new[]{text} : SpeechParts(text);
            byte[] wav = cached ?? await SynthesizeAsync(parts[0], voiceOverride, cts.Token).ConfigureAwait(false);
            Logger.WriteLine($"Voice preparation {preparation.ElapsedMilliseconds} ms cached={cached != null}");
            cts.Token.ThrowIfCancellationRequested();
            double totalDuration=0;
            int totalFrames=0;
            for (int part=0;part<parts.Length;part++)
            {
                cts.Token.ThrowIfCancellationRequested();
                if (wav.Length < 44) throw new InvalidDataException("Speech synthesis returned no audio.");
                using var ms = new MemoryStream(wav);
                using var reader = new WaveFileReader(ms);
                var provider = reader.ToSampleProvider();
                var all = new List<float>();
                var buffer = new float[reader.WaveFormat.SampleRate * reader.WaveFormat.Channels];
                int read;
                while ((read = provider.Read(buffer, 0, buffer.Length)) > 0) for (int i = 0; i < read; i++) all.Add(buffer[i]);
                if (all.Count == 0) throw new InvalidDataException("Speech audio contained no samples.");
                cts.Token.ThrowIfCancellationRequested();
                double duration = all.Count / (double)(reader.WaveFormat.SampleRate * reader.WaveFormat.Channels);
                var analyzer = new AudioReactiveAnalyzer();
                reader.Position = 0;
                using var waveOut=await OpenReplyAsync(reader,cts.Token).ConfigureAwait(false);
                PlaybackLevel = 0;
                IntelligenceState.Shared.SetState(IntelligenceVisualState.Speaking, "Speaking");
                if (part==0) SpeakingStarted?.Invoke();
                var next = part+1 < parts.Length
                    ? Task.Run(() => SynthesizeAsync(parts[1],voiceOverride,cts.Token),cts.Token) : null;
                if (next != null) _ = next.ContinueWith(t => { _ = t.Exception; },
                    CancellationToken.None, TaskContinuationOptions.OnlyOnFaulted, TaskScheduler.Default);
                var sw = Stopwatch.StartNew();
                int frames = 0;
                int channels = reader.WaveFormat.Channels;
                int sampleRate = reader.WaveFormat.SampleRate;
                int window = Math.Max(1, (int)(sampleRate * 0.025));
                // Bound the playback loop by the clip length. If the audio endpoint stalls
                // (device removed, driver error, sleep/resume) PlaybackState can stay Playing
                // forever; without this guard the reply would never finish and the conversation
                // would remain stuck in Speaking.
                double playbackDeadlineMs = duration * 1000.0 + 5000.0;
                while (waveOut.PlaybackState == PlaybackState.Playing && !cts.IsCancellationRequested && sw.Elapsed.TotalMilliseconds < playbackDeadlineMs)
                {
                    long posBytes = (long)(waveOut.GetPosition() * (double)reader.WaveFormat.AverageBytesPerSecond / waveOut.OutputWaveFormat.AverageBytesPerSecond);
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

                totalDuration+=duration;
                totalFrames+=frames;
                PlaybackLevel = 0;
                try { waveOut.Stop(); } catch { }
                IntelligenceState.Shared.ResetAudio();
                cts.Token.ThrowIfCancellationRequested();
                if (next != null) wav=await next.ConfigureAwait(false);
            }
            IntelligenceState.Shared.SetState(IntelligenceVisualState.Idle, "Ready");
            SpeakingEnded?.Invoke();
            return new SpeechPlaybackResult(true,totalDuration,totalFrames);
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
            Logger.WriteLine("Speech playback failed: " + ex.GetType().Name);
            IntelligenceState.Shared.ResetAudio();
            IntelligenceState.Shared.SetState(IntelligenceVisualState.Idle, "Speech unavailable");
            SpeakingEnded?.Invoke();
            return new SpeechPlaybackResult(false, 0, 0, ex.Message);
        }
        finally
        {
            lock (gate) { if (ReferenceEquals(speakCts, cts)) { speakCts = null; activePlayback=null; } }
            cts.Dispose();
        }
    }

    public void Stop()
    {
        StopWakeAcknowledgement();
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
                speed = AxiomPersonalities.Pace(text, speed);
                byte[] neuralWav = await NeuralVoiceService.SynthesizeAsync(text, voiceId, speed, token).ConfigureAwait(false);
                Interlocked.Exchange(ref lastVoiceSynthesisTick, Environment.TickCount64);
                return neuralWav;
            }
            catch (OperationCanceledException) { throw; }
            catch (Exception ex)
            {
                Logger.WriteLine("Neural voice failed, using SAPI fallback: " + ex.GetType().Name);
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
        synth.Volume = 100;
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
        catch (Exception ex) { Logger.WriteLine("Whisper recognition failed, trying SAPI fallback: " + ex.GetType().Name); }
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
