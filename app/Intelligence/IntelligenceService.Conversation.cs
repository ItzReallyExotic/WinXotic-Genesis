using System.Diagnostics;

namespace GHelper.Intelligence;

public enum ConversationState
{
    Disabled, Initializing, Standby, Listening, SpeechDetected, Transcribing, Thinking, Speaking, Interrupted, Error
}

// Hands-free wake-word conversation state machine. One microphone pipeline feeds one
// segmenter. In Standby only capture, VAD and short wake-word checks run; Whisper and the
// LLM are never run continuously. Saying "Axiom" / "Hey Axiom" starts an active session
// for one request. Local chat can allow bounded, chat-only follow-ups. Stop, mute,
// expiry and lifecycle interruptions invalidate the session.
public sealed partial class IntelligenceService
{
    private readonly object conversationGate = new();
    private CancellationTokenSource? listenCts;
    private CancellationTokenSource? inactivityCts;
    private SpeechSegmenter? segmenter;
    private int attachedPanels;
    private int panelGeneration;
    private int processing;
    private int stopGeneration;
    private ConversationState conversation = ConversationState.Disabled;
    private string conversationStatus = "Microphone off";
    private volatile bool microphoneSessionActive;
    private volatile bool conversationActive;
    private volatile bool backgroundHostSuppressed;
    private volatile bool gamePaused;
    private long lastGameSignal;
    private readonly object gamingGate = new();

    internal void GamePriority(bool on)
    {
        lock (gamingGate)
        {
            on &= IntelligenceSettings.SuspendDuringGame;
            lastGameSignal = Environment.TickCount64;
            if (gamePaused == on) return;
            gamePaused = on;
            if (on)
            {
                _ = ReleaseGamePauseAsync();
                StopConversation("Paused during gameplay");
                UnloadModel();
                Logger.WriteLine("Gaming priority: Axiom standby paused");
            }
            else
            {
                if (BackgroundHostActive) StartConversation();
                Logger.WriteLine("Gaming priority: Axiom game pause cleared");
            }
        }
    }

    // An unexpected tray exit must not leave the independent agent paused.
    private async Task ReleaseGamePauseAsync()
    {
        while (gamePaused)
        {
            await Task.Delay(8000).ConfigureAwait(false);
            lock (gamingGate)
            {
                if (gamePaused && Environment.TickCount64 - lastGameSignal > 22000)
                    GamePriority(false);
            }
        }
    }
    private volatile bool bargeInCalibrating;
    private long activeUtteranceStartTick;
    private sealed record GamePrompt(string Title, long Deadline, Func<CancellationToken,Task<ChatMessage>>? Approved = null);
    private ChatMessage RequestApproval(string label, Func<CancellationToken,Task<ChatMessage>> approved)
    {
        Volatile.Write(ref launchPrompt, new GamePrompt(label, Environment.TickCount64 + 30000, approved));
        return Add("assistant", $"Confirm within 30 seconds. {label}?", "confirm", false);
    }
    private GamePrompt? launchPrompt;
    private string? pendingGameConfirmation
    {
        get => Volatile.Read(ref launchPrompt) is { } p && p.Deadline > Environment.TickCount64 ? p.Title : null;
        set => Volatile.Write(ref launchPrompt, value == null ? null : new GamePrompt(value, Environment.TickCount64 + 30000));
    }
    private string? lastSpokenText;
    private long lastSpokenAt;
    private long lastSpeakingTick;
    private double lastPlaybackLevel;

    // Dedicated local keyword engines (sherpa-onnx). In STANDBY only the small wake engine
    // runs; Whisper and the LLM stay idle. During speech, processing or an awaiting-command
    // window only the priority-control engine runs, so "Axiom stop", "Axiom stop listening"
    // and "Axiom go to sleep" act immediately without Whisper or the LLM. A rolling pre-roll
    // buffer keeps the audio around the wake phrase so "Hey Axiom, launch Dark Souls 3"
    // works in one breath.
    private readonly WakeWordEngine wakeEngine = new(priorityMode: false);
    private readonly WakeWordEngine priorityEngine = new(priorityMode: true);
    private readonly object wakeBufferGate = new();
    private readonly List<float[]> wakePreRoll = new();
    private const int WakePreRollFrames = 80; // 2 s of 25 ms frames
    private int wakeWindowMs = 5000;
    private static int ListeningWindowMs => IntelligenceSettings.ConversationTimeoutSeconds * 1000;
    private const int ActivationProcessTtlMs = 30000;
    private CancellationTokenSource? wakeFollowupCts;
    private readonly object turnGate = new();
    private CancellationTokenSource? activeTurnCts;
    // A spoken opt-in or a successful chat reply can open bounded follow-ups.
    // A stop, mute, game launch or idle expiry closes the session.
    private int continuousGeneration = -1;
    private int chatOnlyGeneration = -1;
    internal bool ChatOnly => Continuous && Volatile.Read(ref chatOnlyGeneration) == Volatile.Read(ref stopGeneration);
    internal bool Continuous => Volatile.Read(ref continuousGeneration) == Volatile.Read(ref stopGeneration);
    internal static bool RequestsConversation(string text) =>
        System.Text.RegularExpressions.Regex.IsMatch(text.Trim(),
            @"^(?:yes[.?!,]?\s+)?(?:please\s+)?start a conversation(?:,? please)?[.!]?$",
            System.Text.RegularExpressions.RegexOptions.IgnoreCase);
    internal void EndForGame(bool fromAxiom = false)
    {
        Speech.Recognizer.ReleaseHandsFree();
        if (IntelligenceSettings.SuspendDuringGame && (Llm.IsLoaded || Llm.IsLoading || Llm.Preparing))
            _ = Task.Run(Llm.Unload);
        // The agent still needs its current authorization to verify the launch it
        // just made. End follow-ups without cancelling that in-flight verification.
        if (fromAxiom && Volatile.Read(ref processing) != 0)
        {
            Volatile.Write(ref continuousGeneration, -1);
            conversationActive = false;
            return;
        }
        if (Continuous || conversationActive || wakeLatched || Volatile.Read(ref processing) != 0)
            ApplyPriorityInterruption("game launch");
    }
    private long lastWakeDetectionTick;
    private volatile bool wakeLatched;
    private volatile bool wakeEngineAvailable;
    private volatile bool priorityEngineAvailable;
    private bool lastFramePriorityMode;
    private volatile RuntimeState runtime = RuntimeState.MUTED;
    private VoiceActivation? activeActivation;
    internal const string SilentInput = "No microphone signal. Check mute or input device.";
    private readonly StandbySignal signal = new();
    public bool WakeEngineAvailable => wakeEngineAvailable;
    public bool PriorityEngineAvailable => priorityEngineAvailable;
    public RuntimeState Runtime => runtime;
    public bool HasValidActivation => CommandExecutionGuard.HasValidActivation;
    public string WakeEngineStatus => wakeEngineAvailable ? "sherpa-onnx keyword spotter (local)" : (wakeEngine.Error ?? "Wake-word engine not loaded");

    // Listening supervisor: a lightweight 5 s timer restarts capture after device loss, sleep,
    // driver errors, or stalled workers with bounded exponential backoff.
    private readonly object supervisorGate = new();
    private System.Threading.Timer? conversationWatchdog;
    private bool conversationEventsHooked;
    private long lastMicFrameTick;
    private long sessionStartedTick;
    private long healthySinceTick;
    private long recoveryWindowStart;
    private long processingStartedTick;
    private int recoveryAttempts;
    private int recoveryScheduled;
    private int startingSession;
    private const int WatchdogPeriodMs = 5000;
    private const int FrameStallMs = 6000;
    private const int StartGraceMs = 10000;
    private const int TurnTimeoutSeconds = 120;
    private const int TranscriptionTimeoutSeconds = 30;
    private const int ProcessingStallMs = 150000;

    public ConversationState Conversation { get { lock (conversationGate) return conversation; } }
    public string ConversationStatus
    {
        get
        {
            lock (conversationGate)
                return conversation == ConversationState.Standby && microphoneSessionActive && signal.Silent
                    ? SilentInput : conversationStatus;
        }
    }

    private void SetRuntime(RuntimeState value) => runtime = value;

    private RuntimeState MapRuntime(ConversationState state)
    {
        if (!IntelligenceSettings.MicrophoneEnabled) return RuntimeState.MUTED;
        return state switch
        {
            ConversationState.Standby => RuntimeState.STANDBY,
            ConversationState.Initializing or ConversationState.Listening or ConversationState.SpeechDetected => RuntimeState.LISTENING,
            ConversationState.Transcribing or ConversationState.Thinking => RuntimeState.PROCESSING,
            ConversationState.Speaking => RuntimeState.RESPONDING,
            ConversationState.Interrupted => RuntimeState.INTERRUPTED,
            ConversationState.Disabled => IntelligenceSettings.MicrophoneEnabled ? RuntimeState.STANDBY : RuntimeState.MUTED,
            _ => RuntimeState.STANDBY
        };
    }
    private volatile bool remoteListening;
    private volatile bool remoteConversationActive;
    public bool IsConversationActive => microphoneSessionActive || remoteListening;
    public bool IsListeningSession => microphoneSessionActive || remoteListening;
    public bool ActiveConversation => conversationActive || remoteConversationActive;
    public bool HasPendingConfirmation => pendingGameConfirmation != null;
    public bool IsAwaitingWakeWord => (microphoneSessionActive && !conversationActive) || (remoteListening && !remoteConversationActive);
    public bool MicrophoneEnabled => IntelligenceSettings.MicrophoneEnabled;
    public bool BackgroundHostSuppressed => backgroundHostSuppressed;
    public bool BackgroundHostActive => IntelligenceSettings.HandsFree && IntelligenceSettings.WakeWord && IntelligenceSettings.BackgroundHost && !gamePaused && !backgroundHostSuppressed && IntelligenceSettings.Enabled && IntelligenceSettings.VoiceCommands && IntelligenceSettings.MicrophoneEnabled;
    public string? LastTranscript { get; private set; }
    public string? LastInterpretedText { get; private set; }
    public long LastTranscriptionMs { get; private set; }
    public string? PendingConfirmation => pendingGameConfirmation;

    public event Action? ConversationChanged;

    private void SetConversation(ConversationState state, string status)
    {
        lock (conversationGate)
        {
            conversation = state;
            conversationStatus = status;
        }
        runtime = MapRuntime(state);
        ConversationChanged?.Invoke();
    }

    public void AttachPanel()
    {
        Interlocked.Increment(ref panelGeneration);
        Interlocked.Increment(ref attachedPanels);
        if (AxiomBridge.RemoteActive)
        {
            // The independent background agent owns the single microphone pipeline.
            ConversationChanged?.Invoke();
            return;
        }
        if (!backgroundHostSuppressed && IntelligenceSettings.Enabled && IntelligenceSettings.VoiceCommands && IntelligenceSettings.MicrophoneEnabled)
            StartConversation();
        ConversationChanged?.Invoke();
    }

    public void DetachPanel()
    {
        int count = Interlocked.Decrement(ref attachedPanels);
        if (count > 0) return;
        CancelPushToTalk();
        if (AxiomBridge.RemoteActive) return;
        // The system-wide background host keeps the single microphone pipeline alive when all
        // WinXotic interfaces close. Without the background host, stop after a short grace period.
        if (BackgroundHostActive) return;
        // A rapid reopen cancels only this delayed close. Bumping stopGeneration
        // here used to orphan an in-flight turn and its wake timeout for up to 150 s.
        int generation = Interlocked.Increment(ref panelGeneration);
        int session = Volatile.Read(ref stopGeneration);
        _ = Task.Delay(450).ContinueWith(_ =>
        {
            if (Volatile.Read(ref panelGeneration) != generation || Volatile.Read(ref stopGeneration) != session ||
                Volatile.Read(ref attachedPanels) > 0) return;
            if (BackgroundHostActive) return;
            StopConversation("Panel closed");
        });
    }

    public void SetMicrophoneEnabled(bool enabled)
    {
        IntelligenceSettings.MicrophoneEnabled = enabled;
        // Push-to-talk belongs to the panel even when the wake agent is remote.
        if (!enabled) CancelPushToTalk();
        if (AxiomBridge.RemoteActive)
        {
            // Mute/unmute must reach the agent that actually owns the microphone.
            AppConfig.Flush();
            AxiomBridge.Send("set_mic", flag: enabled);
            ConversationChanged?.Invoke();
            return;
        }
        if (!enabled)
        {
            // Complete privacy mute: stop capture, release the device, unload keyword models
            // and invalidate any open activation. Capture stays off until manually re-enabled.
            StopConversation("Microphone disabled");
            IntelligenceSettings.MicrophoneEnabled = false;
            AppConfig.Flush();
            SetConversation(ConversationState.Disabled, "Microphone off");
            IntelligenceState.Shared.SetState(IntelligenceVisualState.Muted, "Microphone off");
        }
        else
        {
            StartConversation();
        }
        ConversationChanged?.Invoke();
    }

    public void ToggleMicrophone() => SetMicrophoneEnabled(!MicrophoneEnabled);

    // Starts continuous listening without blocking the caller (for example the UI thread).
    public void StartConversation()
    {
        if (AxiomBridge.RemoteActive || gamePaused) return;
        Initialize();
        EnsureConversationSupervisor();
        if (backgroundHostSuppressed)
        {
            SetConversation(ConversationState.Disabled, "Axiom exited");
            return;
        }
        if (!IntelligenceSettings.Enabled || !IntelligenceSettings.VoiceCommands)
        {
            SetConversation(ConversationState.Disabled, "Voice commands are off");
            return;
        }
        if (!IntelligenceSettings.MicrophoneEnabled)
        {
            SetConversation(ConversationState.Disabled, "Microphone off");
            IntelligenceState.Shared.SetState(IntelligenceVisualState.Muted, "Microphone off");
            return;
        }
        if (!IntelligenceSettings.HandsFree)
        {
            SetConversation(ConversationState.Disabled, "Push-to-talk");
            return;
        }
        if (!IntelligenceSettings.WakeWord)
        {
            // Strict wake-word architecture: no continuous transcription without a local wake engine.
            SetConversation(ConversationState.Disabled, "Wake word required");
            IntelligenceState.Shared.SetState(IntelligenceVisualState.Muted, "Wake word required");
            return;
        }
        if (microphoneSessionActive) return;
        if (Interlocked.CompareExchange(ref startingSession, 1, 0) != 0) return;
        int generation = Interlocked.Increment(ref stopGeneration);
        lock (conversationGate)
        {
            listenCts?.Cancel();
            listenCts?.Dispose();
            listenCts = new CancellationTokenSource();
        }
        var token = listenCts!.Token;
        _ = Task.Run(() => StartConversationCoreAsync(token, generation));
    }

    private async Task StartConversationCoreAsync(CancellationToken token, int generation)
    {
        SetConversation(ConversationState.Initializing, "Starting microphone");
        Volatile.Write(ref sessionStartedTick, Environment.TickCount64);
        Volatile.Write(ref lastMicFrameTick, 0);
        try
        {
            Speech.Stop();
            var seg = new SpeechSegmenter(IntelligenceSettings.MicSensitivity, IntelligenceSettings.EndOfSpeechSilenceMs)
            {
                NoiseSuppression = IntelligenceSettings.NoiseSuppression
            };
            seg.SpeechStarted += OnSpeechStarted;
            seg.SpeechCaptured += OnUtteranceCaptured;
            CancelWakeFollowup();
            wakeLatched = false;
            lock (wakeBufferGate) wakePreRoll.Clear();
            signal.Reset();
            Interlocked.Exchange(ref lastWakeDetectionTick, 0);
            bool wakeReady = false, priorityReady = false;
            if (IntelligenceSettings.WakeWord)
            {
                wakeReady = await Task.Run(() => wakeEngine.EnsureLoaded(IntelligenceSettings.MicSensitivity), token).ConfigureAwait(false);
                if (wakeReady)
                    priorityReady = await Task.Run(() => priorityEngine.EnsureLoaded(IntelligenceSettings.MicSensitivity), token).ConfigureAwait(false);
            }
            wakeEngineAvailable = wakeReady;
            priorityEngineAvailable = priorityReady;
            if (!wakeReady)
            {
                // Fail closed: without the local wake engine the microphone is not opened and
                // no audio is captured, transcribed or sent anywhere.
                Logger.WriteLine("Conversation: wake-word engine unavailable; microphone stays closed");
                SetConversation(ConversationState.Error, "Wake-word engine unavailable");
                IntelligenceState.Shared.SetState(IntelligenceVisualState.Attention, "Wake-word engine unavailable");
                return;
            }
            token.ThrowIfCancellationRequested();
            if(Volatile.Read(ref stopGeneration)!=generation)return;
            Microphone.Samples += OnMicSamples;
            try
            {
                await Task.Run(() => Microphone.Start(recordToFile: false), token).ConfigureAwait(false);
            }
            catch
            {
                Microphone.Samples -= OnMicSamples;
                throw;
            }
            if (token.IsCancellationRequested || Volatile.Read(ref stopGeneration) != generation)
            {
                Microphone.Samples -= OnMicSamples;
                try { Microphone.Stop(false); } catch { }
                return;
            }
            lock (conversationGate) segmenter = seg;
            microphoneSessionActive = true;
            conversationActive = false;
            wakeLatched = false;
            lastFramePriorityMode = false;
            Microphone.VisualAudioEnabled = false;
            SetConversation(ConversationState.Standby, "Say Hey Axiom");
            IntelligenceState.Shared.SetState(IntelligenceVisualState.Idle, "Standby");
            StatusChanged?.Invoke("Standby");
            if (IntelligenceSettings.ChatFollowups && string.IsNullOrEmpty(Environment.GetEnvironmentVariable("WINXOTIC_AXIOM_TEST_WAV")))
                _ = Task.Run(() => Llm.PrepareStandbyAsync(token),token);
            Logger.WriteLine($"Conversation: standby wake-word listening started (priority control {(priorityReady ? "ready" : "unavailable")})");
            _ = Task.Run(() => { try { Speech.PrepareWakeAck(); } catch { } });
            _ = PrepareLocalRecognitionAsync(token);
        }
        catch (OperationCanceledException) { SetConversation(ConversationState.Disabled, "Microphone off"); }
        catch (Exception ex)
        {
            Logger.WriteLine("Conversation microphone start failed: " + ex.GetType().Name);
            SetConversation(ConversationState.Error, "Microphone unavailable: " + ex.Message);
            IntelligenceState.Shared.SetState(IntelligenceVisualState.Attention, "Microphone unavailable");
        }
        finally
        {
            Interlocked.Exchange(ref startingSession, 0);
        }
    }

    private async Task PrepareLocalRecognitionAsync(CancellationToken token)
    {
        try
        {
            if (!await Speech.Recognizer.PrepareHandsFreeAsync(token).ConfigureAwait(false))
                Logger.WriteLine("Local speech factory not available");
        }
        catch (OperationCanceledException) when (token.IsCancellationRequested) { }
        catch (Exception ex) { Logger.WriteLine("Local speech preparation failed: " + ex.GetType().Name); }
    }

    public void StopConversation(string? status = null)
    {
        CancelPushToTalk();
        if (AxiomBridge.RemoteActive)
        {
            // Settings changed in the WinXotic interface: let the agent reload and re-evaluate.
            AppConfig.Flush();
            AxiomBridge.Send("apply_settings");
            return;
        }
        Interlocked.Increment(ref stopGeneration);
        CommandExecutionGuard.Invalidate();
        CancelActiveTurn();
        activeActivation = null;
        microphoneSessionActive = false;
        conversationActive = false;
        wakeLatched = false;
        pendingGameConfirmation = null;
        CancelInactivityTimer();
        CancelWakeFollowup();
        lock (wakeBufferGate) wakePreRoll.Clear();
        lock (conversationGate)
        {
            try { listenCts?.Cancel(); } catch { }
            listenCts?.Dispose();
            listenCts = null;
            segmenter = null;
        }
        Interlocked.Exchange(ref processing, 0);
        Volatile.Write(ref processingStartedTick, 0);
        try { wakeEngine.Reset(); } catch { }
        try { priorityEngine.Reset(); } catch { }
        Microphone.Samples -= OnMicSamples;
        Speech.Recognizer.ReleaseHandsFree();
        Microphone.VisualAudioEnabled = false;
        Speech.Stop();
        CancelCurrent();
        SetConversation(ConversationState.Disabled, status ?? "Microphone off");
        // Stop capture immediately so muting or exiting never leaves the microphone open.
        try { Microphone.Stop(false); } catch { }
        // Release the local keyword models while muted/stopped; they reload on demand.
        try { wakeEngine.Unload(); } catch { }
        try { priorityEngine.Unload(); } catch { }
        wakeEngineAvailable = false;
        priorityEngineAvailable = false;
        IntelligenceState.Shared.ResetAudio();
        if (!IntelligenceSettings.MicrophoneEnabled)
            IntelligenceState.Shared.SetState(IntelligenceVisualState.Muted, "Microphone off");
        else if (!IntelligenceSettings.Enabled || backgroundHostSuppressed)
            IntelligenceState.Shared.SetState(IntelligenceVisualState.Disabled, status ?? "Axiom off");
        else
            IntelligenceState.Shared.SetState(IntelligenceVisualState.Idle, "Standby");
    }

    private void SwitchKeywordMode(bool priority)
    {
        if (priority == lastFramePriorityMode) return;
        lastFramePriorityMode = priority;
        // Discard any partial decode from the other engine so no stale audio can complete a phrase.
        try { if (priority) wakeEngine.Reset(); else priorityEngine.Reset(); } catch { }
    }

    private void OnMicSamples(float[] samples)
    {
        Volatile.Write(ref lastMicFrameTick, Environment.TickCount64);
        var seg = segmenter;
        if (seg == null) return;
        var visual = IntelligenceState.Shared.State;
        if (Continuous)
        {
            signal.Observe(samples);
            if (signal.Silent) { ApplyPriorityInterruption("microphone silent"); return; }
        }
        bool speaking = visual == IntelligenceVisualState.Speaking;
        bool busy = Volatile.Read(ref processing) != 0;
        long now = Environment.TickCount64;
        if (speaking)
        {
            lastSpeakingTick = now;
            lastPlaybackLevel = Speech.PlaybackLevel;
        }
        bool ackPlaying = Speech.IsWakeAckPlaying;
        long ackEndTick = Speech.LastWakeAckEndTick;
        bool ackTail = ackEndTick > 0 && now - ackEndTick < 900;
        bool speakingEchoTail = lastSpeakingTick > 0 && now - lastSpeakingTick < 600;
        bool echoTail = speakingEchoTail || ackPlaying || ackTail;
        // Priority control runs while speaking, processing or awaiting a command. The wake
        // engine runs only in STANDBY, so full recognition is never active on ambient talk.
        bool priorityMode = speaking || busy || conversationActive || wakeLatched;
        SwitchKeywordMode(priorityMode);
        if (priorityMode)
        {
            if (priorityEngineAvailable && priorityEngine.ProcessDetailed(samples, out string? label)
                && WakeWordEngine.IsPriorityLabel(label))
            {
                ApplyPriorityInterruption(label ?? WakeWordEngine.PriorityStop);
                return;
            }
            // During a reply use the measured playback level for an interruption detector.
            // Never submit the playback mix to transcription or execute it as a command.
            if (speaking && busy && IntelligenceSettings.InterruptWhileSpeaking)
            {
                seg.SetPlaybackReference(Speech.PlaybackLevel);
                seg.SetBargeIn(true, bargeInCalibrating);
                bargeInCalibrating = false;
                seg.Process(samples);
                return;
            }
            // During other processing, only the local priority-control keywords
            // are accepted. Free-form audio is not segmented or transcribed, so background
            // talk and Axiom's own voice can never become a command or a reply.
            if (busy || speaking) return;
            // Playback-reference echo gate: the barge-in threshold rises with Axiom's own
            // playback level so its synthesized voice is not taken as a user command, while a
            // clearly louder user voice can still interrupt. The short cached wake
            // acknowledgement uses a high gate so it is never transcribed as a command; its
            // frames stay in the pre-roll so a command spoken immediately is not clipped.
            // The cached "Yes?" acknowledgement has a known level (about 0.06 RMS). Use that
            // measured level for the gate instead of an inflated value so a user command
            // spoken immediately during the acknowledgement is still captured. The gate
            // stays above the acknowledgement so its own audio is not treated as speech.
            double ackLevel = Math.Max(Speech.WakeAckLevel, Speech.LastWakeAckLevel);
            double reference = speaking ? Speech.PlaybackLevel
                : ackPlaying ? ackLevel * 0.75
                : ackTail ? ackLevel * 0.35
                : echoTail ? lastPlaybackLevel : 0;
            reference = Math.Clamp(reference, 0, 1);
            seg.SetPlaybackReference(reference);
            // Use the stronger gate only during playback and its acoustic tail. The
            // authorized follow-up then uses the configured room noise threshold.
            bool guardBargeIn = speaking ? (conversationActive && IntelligenceSettings.InterruptWhileSpeaking)
                : echoTail;
            seg.SetBargeIn(guardBargeIn, bargeInCalibrating);
            // Do not reset the segmenter when the acknowledgement ends: a user command that
            // started during the acknowledgement is still in progress and must be kept.
            if (speakingEchoTail && Volatile.Read(ref processing) == 0 && seg.InSpeech) seg.Reset();
            bargeInCalibrating = false;
            seg.Process(samples);
            return;
        }
        // STANDBY: keep the last 2 s of audio as pre-roll and run only the small local wake
        // engine. Whisper and the LLM never run on ambient sound. Unactivated audio is dropped.
        lock (wakeBufferGate)
        {
            wakePreRoll.Add(samples);
            if (wakePreRoll.Count > WakePreRollFrames) wakePreRoll.RemoveAt(0);
        }
        signal.Observe(samples);
        if (speakingEchoTail && seg.InSpeech) seg.Reset();
        if (!wakeEngineAvailable || !IntelligenceSettings.WakeWord || speaking || echoTail) return;
        if (wakeEngine.ProcessDetailed(samples, out string? wakeLabel) && !WakeWordEngine.IsPriorityLabel(wakeLabel))
            OnWakeWordDetected();
    }

    // The local wake engine matched. Seed the command segmenter with the rolling pre-roll so
    // the command that follows "Axiom" (even in the same breath) is captured, mint a fresh
    // listening window, give visual feedback, and return to STANDBY if
    // no command follows.
    private void OnWakeWordDetected()
    {
        long now = Environment.TickCount64;
        if (!microphoneSessionActive || wakeLatched || conversationActive || HasPendingWork()) return;
        var seg = segmenter;
        if (seg == null || !WakeTurn.TryAcceptWake(ref lastWakeDetectionTick, now)) return;
        wakeLatched = true;
        wakeWindowMs = ListeningWindowMs;
        activeActivation = CommandExecutionGuard.Arm(wakeWindowMs);
        CancelInactivityTimer();
        lock (wakeBufferGate)
        {
            seg.SeedPreRoll(wakePreRoll);
            wakePreRoll.Clear();
        }
        try { wakeEngine.Reset(); priorityEngine.Reset(); } catch { }
        lastFramePriorityMode = true;
        Microphone.VisualAudioEnabled = true;
        Logger.WriteLine($"Wake word matched by local keyword spotter ({wakeEngine.LastProcessMs:0.0} ms frame, detections {wakeEngine.Detections})");
        SetConversation(ConversationState.Listening, "Listening");
        IntelligenceState.Shared.SetState(IntelligenceVisualState.Listening, "Listening");
        // Use only the short non-speech cue. A spoken acknowledgement would
        // raise the echo gate while the caller is already saying the command.
        if (IntelligenceSettings.SpokenResponses && IntelligenceSettings.SpeechVolume > 0 &&
            microphoneSessionActive && CommandExecutionGuard.IsValid(activeActivation))
            Speech.PlayWakeChime();
        StartWakeFollowupTimer(Volatile.Read(ref stopGeneration));
        if (IntelligenceSettings.ChatFollowups) Llm.PrepareLocalWeights();
    }

    private void StartWakeFollowupTimer(int generation)
    {
        CancelWakeFollowup();
        var cts = new CancellationTokenSource();
        lock (conversationGate) wakeFollowupCts = cts;
        var cancellation = cts.Token;
        _ = Task.Delay(wakeWindowMs, cancellation).ContinueWith(async t =>
        {
            if (t.IsCanceled) return;
            // Allow only an utterance already underway to finish past the onset deadline.
            for (int i = 0; i < 160 && segmenter?.InSpeech == true; i++)
            {
                if (cancellation.IsCancellationRequested) return;
                await Task.Delay(100).ConfigureAwait(false);
            }
            if (cancellation.IsCancellationRequested || !microphoneSessionActive || conversationActive || !wakeLatched) return;
            if (Volatile.Read(ref stopGeneration) != generation) return;
            if (Volatile.Read(ref processing) != 0) return;
            // Bare wake expires silently without submitting a turn.
            wakeLatched = false;
            conversationActive = false;
            activeActivation = null;
            CommandExecutionGuard.Invalidate();
            CancelInactivityTimer();
            try { Speech.StopWakeAcknowledgement(); } catch { }
            var seg = segmenter;
            if (seg != null) seg.Reset();
            try { wakeEngine.Reset(); priorityEngine.Reset(); } catch { }
            lastFramePriorityMode = false;
            Microphone.VisualAudioEnabled = false;
            Logger.WriteLine("Wake word: no completed command, returning to standby");
            SetConversation(ConversationState.Standby, "Say Hey Axiom");
            IntelligenceState.Shared.SetState(IntelligenceVisualState.Idle, "Standby");
            StatusChanged?.Invoke("Standby");
        }, TaskScheduler.Default);
    }

    private void CancelWakeFollowup()
    {
        lock (conversationGate)
        {
            try { wakeFollowupCts?.Cancel(); } catch { }
            wakeFollowupCts?.Dispose();
            wakeFollowupCts = null;
        }
    }

    // Cancels any in-flight Whisper transcription or turn immediately.
    private void CancelActiveTurn()
    {
        CancellationTokenSource? cts;
        lock (turnGate) cts = activeTurnCts;
        try { cts?.Cancel(); } catch { }
    }

    internal static bool IsWakeFollowup(long wake, long onset, int windowMs = 5000) =>
        wake > 0 && onset >= wake && onset - wake <= windowMs;

    private void OnSpeechStarted()
    {
        if (Volatile.Read(ref processing) == 0)
        {
            if (Continuous && conversationActive)
            {
                var turn = CommandExecutionGuard.Arm(16000);
                if (!Continuous || !conversationActive) { CommandExecutionGuard.Invalidate(); return; }
                activeActivation = turn;
            }
            long onset = Environment.TickCount64;
            Interlocked.Exchange(ref activeUtteranceStartTick, onset);
            if (!Continuous && activeActivation is { } prior &&
                (conversationActive || (wakeLatched && IsWakeFollowup(Interlocked.Read(ref lastWakeDetectionTick), onset, wakeWindowMs))))
            {
                var capture = WakeTurn.CaptureActivation(prior, onset);
                if (capture != null) activeActivation = capture;
            }
        }
        // Keep the idle deadline armed for clicks that never become utterances.
        if (Speech.IsWakeAckPlaying)
        {
            Speech.StopWakeAcknowledgement();
            Logger.WriteLine("Wake acknowledgement stopped: user speech started");
        }
        if (Volatile.Read(ref processing) == 0)
        {
            if (conversationActive) SetConversation(ConversationState.SpeechDetected, "Speech detected");
            return;
        }
        if (IntelligenceState.Shared.State == IntelligenceVisualState.Speaking &&
            IntelligenceSettings.InterruptWhileSpeaking)
        {
            // The interruption stops playback. Follow-up capture begins after echo drains.
            Speech.Stop();
            CancelCurrent();
            SetConversation(ConversationState.Interrupted, "Interrupted");
        }
    }

    private void OnUtteranceCaptured(float[] samples)
    {
        if (Volatile.Read(ref processing) != 0) return;
        if (wakeLatched && !conversationActive && !IsWakeFollowup(
            Interlocked.Read(ref lastWakeDetectionTick), Interlocked.Read(ref activeUtteranceStartTick), wakeWindowMs)) return;
        bool standbyMode = !conversationActive;
        if (standbyMode && !wakeLatched) return;
        var activation = activeActivation;
        int generation = Volatile.Read(ref stopGeneration);
        if (activation == null || !CommandExecutionGuard.IsValid(activation))
        {
            // No valid, unexpired activation: discard the audio immediately.
            Logger.WriteLine("Utterance ignored: no valid wake activation");
            segmenter?.Reset();
            return;
        }
        // Only one turn can run. Overlapping or queued commands are discarded, never executed.
        if (Interlocked.CompareExchange(ref processing, 1, 0) != 0) return;
        // Keep the timeout armed if validation failed. Otherwise a stale onset
        // can leave the UI listening with no activation and no path to standby.
        CancelWakeFollowup();
        wakeLatched = false;
        CancelInactivityTimer();
        Volatile.Write(ref processingStartedTick, Environment.TickCount64);
        _ = Task.Run(() => ProcessUtteranceAsync(samples, standbyMode, generation, activation));
    }

    private async Task ProcessUtteranceAsync(float[] samples, bool standbyMode, int generation, VoiceActivation activation)
    {
        bool openedAwaiting = false;
        using var turnCts = new CancellationTokenSource(TimeSpan.FromSeconds(TurnTimeoutSeconds));
        lock (turnGate)
        {
            if (generation != Volatile.Read(ref stopGeneration)) return;
            activeTurnCts = turnCts;
        }
        var turnToken = turnCts.Token;
        try
        {
            // Only a captured utterance can move into processing. Do not spend
            // the microphone window waiting for cold CPU inference.
            var processingToken = CommandExecutionGuard.Advance(activation, ActivationProcessTtlMs);
            if (processingToken == null) return;
            activation = processingToken;
            SetConversation(ConversationState.Transcribing, "Transcribing");
            IntelligenceState.Shared.ResetAudio();
            IntelligenceState.Shared.SetState(IntelligenceVisualState.Thinking, "Recognizing speech");
            string prompt = BuildSpeechPrompt();
            TranscriptionResult result;
            using (var sttCts = CancellationTokenSource.CreateLinkedTokenSource(turnToken))
            {
                sttCts.CancelAfter(TimeSpan.FromSeconds(TranscriptionTimeoutSeconds));
                // Native startup can block before returning a Task. Bound the caller as well
                // as the decoder. Late results cannot get to the execution path.
                var ct = sttCts.Token;
                result = await Task.Run(() => Speech.Recognizer.TranscribeSamplesAsync(samples, ct, prompt), ct)
                    .WaitAsync(ct).ConfigureAwait(false);
            }
            if (Volatile.Read(ref stopGeneration) != generation) return;
            LastTranscriptionMs = result.LatencyMs;
            if (!result.Success || string.IsNullOrWhiteSpace(result.Text))
            {
                Logger.WriteLine($"No recognition result in {result.LatencyMs} ms");
                return;
            }
            string text = result.Text;
            if (standbyMode)
            {
                // Strict wake-word gate: a STANDBY utterance is accepted only with a valid
                // activation minted by the local keyword spotter. Whisper usually includes the
                // wake word, but it can omit it when a command follows immediately; in that
                // case accept the command only when speech began right after the fresh wake
                // detection and is not an echo of the short "Yes?" acknowledgement. Anything
                // late, ordinary talk, television or a false hit is discarded with no action.
                bool hasWake = GameMatcher.TryExtractWakeWord(text, out string wakeCommand);
                if (!hasWake)
                {
                    long wakeTick = Interlocked.Read(ref lastWakeDetectionTick);
                    long utteranceTick = Interlocked.Read(ref activeUtteranceStartTick);
                    bool immediate = IsWakeFollowup(wakeTick, utteranceTick, wakeWindowMs);
                    string low = text.Trim().Trim('.', '!', '?').ToLowerInvariant();
                    bool ackEcho = Speech.LastWakeAckEndTick >= wakeTick && low is ("yes" or "yeah" or "yep" or "right" or "okay");
                    if (!immediate || ackEcho)
                    {
                        Logger.WriteLine("Standby utterance discarded without wake confirmation");
                        CommandExecutionGuard.Invalidate();
                        activeActivation = null;
                        return;
                    }
                    wakeCommand = text;
                    LastTranscript = text;
                    Logger.WriteLine($"Wake confirmed with immediate command ({result.LatencyMs} ms)");
                }
                else
                {
                    LastTranscript = text;
                    Logger.WriteLine($"Wake confirmed ({result.LatencyMs} ms)");
                }
                if (wakeCommand.Length == 0)
                {
                    // The keyword alone is not a message or a command.
                    var nextWindow = CommandExecutionGuard.Advance(activation, ListeningWindowMs);
                    if (nextWindow == null) return;
                    openedAwaiting = true;
                    conversationActive = true;
                    Microphone.VisualAudioEnabled = true;
                    activeActivation = nextWindow;
                    SetConversation(ConversationState.Listening, "Listening");
                    IntelligenceState.Shared.SetState(IntelligenceVisualState.Listening, "Listening");
                    Logger.WriteLine("Wake phrase only. Listening for speech");
                    ResetInactivityTimeout();
                    return;
                }
                // "Axiom stop" / "Axiom stop listening" / "Axiom go to sleep" act at once and
                // never reach the LLM or speak a reply.
                var wakeInterrupt = GameMatcher.ParseInterruption(wakeCommand);
                if (wakeInterrupt != GameMatcher.InterruptionKind.None)
                {
                    ApplyPriorityInterruption(wakeInterrupt.ToString());
                    return;
                }
                text = wakeCommand;
                Logger.WriteLine("Wake command received");
            }
            else
            {
                // Awaiting-command window after a wake acknowledgement. The activation minted
                // at the wake word must still be valid and unexpired.
                if (!CommandExecutionGuard.IsValid(activation))
                {
                    Logger.WriteLine("Awaiting command ignored: activation expired");
                    return;
                }
                if (lastSpokenText != null && Environment.TickCount64 - lastSpokenAt < 12000
                    && GameMatcher.TranscriptOverlap(text, lastSpokenText) >= 0.55)
                {
                    Logger.WriteLine("Voice playback echo ignored");
                    return;
                }
                string dismissalText = text;
                if (GameMatcher.TryExtractWakeWord(text, out string dismissalWake) && dismissalWake.Length > 0) dismissalText = dismissalWake;
                var interruption = GameMatcher.ParseInterruption(dismissalText);
                if (interruption != GameMatcher.InterruptionKind.None)
                {
                    ApplyPriorityInterruption(interruption.ToString());
                    return;
                }
            }

            if (RequestsConversation(text) && !Continuous)
            {
                // Never start open-ended capture silently if output fails or is disabled.
                if (await SpeakReplyAsync(SpeechService.ConversationNotice, turnToken).ConfigureAwait(false)
                    && generation == Volatile.Read(ref stopGeneration) && CommandExecutionGuard.IsValid(activation))
                {
                    Volatile.Write(ref continuousGeneration, generation);
                    Volatile.Write(ref chatOnlyGeneration, -1);
                    Logger.WriteLine("Axiom conversation explicitly started");
                }
                return;
            }
            if (Continuous && text.Trim().TrimEnd('.', '!', '?').ToLowerInvariant() is "end conversation" or "end the conversation")
            {
                ApplyPriorityInterruption("end conversation");
                return;
            }
            // From here the turn executes. Extend the activation for the processing window;
            // an interruption still invalidates it immediately.
            var execution = CommandExecutionGuard.Advance(activation, ActivationProcessTtlMs);
            if (execution == null) return;
            activeActivation = execution;
            activation = execution;

            // Only retry an explicit launch with an uncertain title. Never use a
            // second recognition pass to turn a question into an action.

            if (result.Success && !ChatOnly)
            {
                bool uncertain = false;
                var probeIntent = IntentRouter.Parse(GameMatcher.StripFiller(text), Host?.SelectedGame, Host?.HubName ?? "");
                if (probeIntent.Kind == IntentKind.LaunchGame && Host != null)
                {
                    var suggestion = await Host.SuggestGameAsync(probeIntent.Game ?? text, turnToken).ConfigureAwait(false);
                    uncertain = suggestion != null && !suggestion.Confident;
                }
                if (uncertain)
                {
                    if (Volatile.Read(ref stopGeneration) != generation) return;
                    var second = await Speech.Recognizer.TranscribeSamplesAsync(samples, turnToken, prompt, accurate: true).ConfigureAwait(false);
                    if (Volatile.Read(ref stopGeneration) != generation) return;
                    if (second.Success && !string.IsNullOrWhiteSpace(second.Text) && !string.Equals(second.Text, result.Text, StringComparison.Ordinal))
                    {
                        Logger.WriteLine($"Voice recognition retry ({second.LatencyMs} ms)");
                        string reinterpreted = second.Text;
                        if (GameMatcher.TryExtractWakeWord(reinterpreted, out string wakeAgain)) reinterpreted = wakeAgain;
                        // A second pass must not introduce a dismissal or a different intent after
                        // the activation was cancelled.
                        if (GameMatcher.ParseInterruption(reinterpreted) == GameMatcher.InterruptionKind.None &&
                            IntentRouter.Parse(reinterpreted, Host?.SelectedGame, Host?.HubName ?? "").Kind == IntentKind.LaunchGame)
                            text = reinterpreted;
                    }
                }
            }

            if (Volatile.Read(ref stopGeneration) != generation || !CommandExecutionGuard.IsValid(activation))
            {
                Logger.WriteLine("Conversation turn cancelled before execution");
                return;
            }
            LastTranscript = text;
            LastInterpretedText = text;
            Logger.WriteLine($"Voice recognition completed in {result.LatencyMs} ms");
            SetConversation(ConversationState.Thinking, "Thinking");
            IntelligenceState.Shared.SetState(IntelligenceVisualState.Thinking, "Thinking");
            var reply = await AskAsync(text, speak: true, turnToken, activation).ConfigureAwait(false);
            if (!Continuous && reply.Action == "local model" && IntelligenceSettings.ChatFollowups &&
                !turnToken.IsCancellationRequested && generation == Volatile.Read(ref stopGeneration) &&
                CommandExecutionGuard.IsValid(activation) && microphoneSessionActive)
            {
                Volatile.Write(ref chatOnlyGeneration, generation);
                Volatile.Write(ref continuousGeneration, generation);
            }
            Logger.WriteLine("Voice reply generated");
        }
        catch (OperationCanceledException)
        {
            Logger.WriteLine("Conversation turn cancelled or timed out");
            if (Volatile.Read(ref stopGeneration) == generation)
            {
                SetConversation(ConversationState.Interrupted, "Interrupted");
                runtime = RuntimeState.INTERRUPTED;
            }
        }
        catch (Exception ex)
        {
            Logger.WriteLine("Conversation turn failed: " + ex.GetType().Name);
            if (Volatile.Read(ref stopGeneration) == generation)
            {
                SetConversation(ConversationState.Error, "Conversation error");
                runtime = RuntimeState.STANDBY;
            }
        }
        finally
        {
            // Until the old segmenter and wake state have been cleared, keep
            // rejecting microphone frames that could otherwise start a new turn.
            try
            {
                bool sameSession = Volatile.Read(ref stopGeneration) == generation;
                if (sameSession && Continuous && microphoneSessionActive && IntelligenceSettings.MicrophoneEnabled)
                {
                    activeActivation = null;
                    CommandExecutionGuard.Invalidate();
                    wakeLatched = false;
                    conversationActive = true;
                    CancelInactivityTimer();
                    segmenter?.Reset();
                    Microphone.VisualAudioEnabled = true;
                    SetConversation(ConversationState.Listening, "Conversation active. Say Axiom stop to finish.");
                    IntelligenceState.Shared.SetState(IntelligenceVisualState.Listening, "Conversation active");
                    ResetInactivityTimeout();
                }
                else if (sameSession && !openedAwaiting)
                {
                    // A single-command interaction returns to wake-word-only STANDBY. A new wake
                    // word is required for the next command.
                    conversationActive = false;
                    wakeLatched = false;
                    activeActivation = null;
                    CommandExecutionGuard.Invalidate();
                    CancelInactivityTimer();
                    segmenter?.Reset();
                    try { wakeEngine.Reset(); } catch { }
                    try { priorityEngine.Reset(); } catch { }
                    lastFramePriorityMode = false;
                    Interlocked.Exchange(ref lastWakeDetectionTick, 0);
                    Microphone.VisualAudioEnabled = false;
                    if (microphoneSessionActive && IntelligenceSettings.MicrophoneEnabled)
                    {
                        SetConversation(ConversationState.Standby, "Say Hey Axiom");
                        IntelligenceState.Shared.SetState(IntelligenceVisualState.Idle, "Standby");
                        StatusChanged?.Invoke("Standby");
                    }
                    else if (!IntelligenceSettings.MicrophoneEnabled)
                    {
                        SetConversation(ConversationState.Disabled, "Microphone off");
                        IntelligenceState.Shared.SetState(IntelligenceVisualState.Muted, "Microphone off");
                    }
                }
            }
            finally
            {
                lock (turnGate)
                {
                    if (ReferenceEquals(activeTurnCts, turnCts))
                    {
                        activeTurnCts = null;
                        if (Volatile.Read(ref stopGeneration) == generation)
                        {
                            Volatile.Write(ref processingStartedTick, 0);
                            Interlocked.Exchange(ref processing, 0);
                        }
                    }
                }
            }
        }
    }

    // Priority interruption path: independent of Whisper, the LLM, the network and any
    // pending task. Stops speech, cancels pending processing, clears stale audio and queued
    // commands, invalidates the activation, and returns to wake-word-only STANDBY.
    private void ApplyPriorityInterruption(string reason)
    {
        Logger.WriteLine("Priority interruption");
        Interlocked.Increment(ref stopGeneration);
        CommandExecutionGuard.Invalidate();
        CancelActiveTurn();
        activeActivation = null;
        Interlocked.Exchange(ref lastWakeDetectionTick, 0);
        CancelInactivityTimer();
        CancelWakeFollowup();
        wakeLatched = false;
        conversationActive = false;
        pendingGameConfirmation = null;
        PendingPlan = null;
        Interlocked.Exchange(ref processing, 0);
        Volatile.Write(ref processingStartedTick, 0);
        lock (wakeBufferGate) wakePreRoll.Clear();
        segmenter?.Reset();
        try { wakeEngine.Reset(); } catch { }
        try { priorityEngine.Reset(); } catch { }
        // Cancel speech and any running model/action immediately.
        Speech.Stop();
        CancelCurrent();
        lastFramePriorityMode = false;
        Microphone.VisualAudioEnabled = false;
        var shared = IntelligenceState.Shared;
        shared.ResetAudio();
        if (!IntelligenceSettings.MicrophoneEnabled)
        {
            SetConversation(ConversationState.Disabled, "Microphone off");
            shared.SetState(IntelligenceVisualState.Muted, "Microphone off");
            return;
        }
        SetConversation(ConversationState.Interrupted, "Interrupted");
        runtime = RuntimeState.INTERRUPTED;
        shared.SetState(IntelligenceVisualState.Interrupted, "Interrupted");
        int generation = Volatile.Read(ref stopGeneration);
        _ = Task.Delay(220).ContinueWith(_ =>
        {
            if (Volatile.Read(ref stopGeneration) != generation || !microphoneSessionActive) return;
            if (wakeLatched || HasPendingWork()) return;
            SetConversation(ConversationState.Standby, "Say Hey Axiom");
            shared.SetState(IntelligenceVisualState.Idle, "Standby");
            StatusChanged?.Invoke("Standby");
        }, TaskScheduler.Default);
    }

    private bool HasPendingWork() => Volatile.Read(ref processing) != 0;

    private void ResetInactivityTimeout()
    {
        CancelInactivityTimer();
        if (!conversationActive || !microphoneSessionActive) return;
        int generation = Volatile.Read(ref stopGeneration);
        var cts = new CancellationTokenSource();
        var token = cts.Token;
        lock (conversationGate) inactivityCts = cts;
        _ = Task.Delay(ListeningWindowMs, token).ContinueWith(async t =>
        {
            if (t.IsCanceled) return;
            while (segmenter?.InSpeech == true && !token.IsCancellationRequested)
                await Task.Delay(50).ConfigureAwait(false);
            if (token.IsCancellationRequested) return;
            if (Volatile.Read(ref stopGeneration) != generation) return;
            if (!conversationActive || !microphoneSessionActive) return;
            if (Volatile.Read(ref processing) != 0) return;
            Volatile.Write(ref continuousGeneration, -1);
            conversationActive = false;
            pendingGameConfirmation = null;
            Microphone.VisualAudioEnabled = false;
            wakeLatched = false;
            activeActivation = null;
            CommandExecutionGuard.Invalidate();
            segmenter?.Reset();
            try { wakeEngine.Reset(); } catch { }
            try { priorityEngine.Reset(); } catch { }
            lastFramePriorityMode = false;
            Logger.WriteLine("Conversation: idle timeout, returning to standby");
            SetConversation(ConversationState.Standby, "Say Hey Axiom");
            IntelligenceState.Shared.SetState(IntelligenceVisualState.Idle, "Standby");
            StatusChanged?.Invoke("Standby");
        }, TaskScheduler.Default);
    }

    private void CancelInactivityTimer()
    {
        lock (conversationGate)
        {
            try { inactivityCts?.Cancel(); } catch { }
            inactivityCts?.Dispose();
            inactivityCts = null;
        }
    }

    private static bool IsDismissalCommand(string text, out string lowEnd, out bool hardStop)
    {
        lowEnd = text.Trim().Trim('.', '!', '?').ToLowerInvariant();
        hardStop = lowEnd is "stop" or "be quiet" or "shut up" or "quiet";
        bool stopCommand = hardStop || lowEnd is "cancel" or "never mind" or "nevermind" or "go to sleep" or "sleep" or "nothing" or "nothing else" or "no" or "nope" or "no thanks";
        return GameMatcher.IsConversationEnd(text) || stopCommand;
    }

    // Dismissals use the same priority interruption path: no LLM, no extra speech, immediate
    // return to wake-word-only standby.
    private Task EndConversationTurnAsync(string reason, string lowEnd, bool hardStop)
    {
        ApplyPriorityInterruption(reason);
        return Task.CompletedTask;
    }

    private string BuildSpeechPrompt()
    {
        string selected = Host?.SelectedGame ?? "";
        string context = string.IsNullOrWhiteSpace(selected) ? "" : " Currently selected game: " + selected + ".";
        return "Axiom. WinXotic Genesis. Questions, conversation, game titles, settings and commands." + context;
    }

    // Keep the conversation state in sync with the visual/audio state through a turn.
    private void OnVisualStateChanged()
    {
        if (!microphoneSessionActive || Volatile.Read(ref processing) == 0) return;
        var visual = IntelligenceState.Shared.State;
        if (visual == IntelligenceVisualState.Speaking)
            SetConversation(ConversationState.Speaking, "Speaking");
        else if (visual == IntelligenceVisualState.Thinking)
            SetConversation(ConversationState.Thinking, "Thinking");
        else if (visual == IntelligenceVisualState.Executing)
            SetConversation(ConversationState.Thinking, "Executing");
    }

    // Starts the user-session background assistant once at application startup. It reuses the
    // existing single service, microphone capture and Whisper pipeline; no second runtime is created.
    public void StartBackgroundHost()
    {
        if (AxiomBridge.RemoteActive || gamePaused) return;
        Initialize();
        EnsureConversationSupervisor();
        if (!BackgroundHostActive)
        {
            if (!IntelligenceSettings.Enabled)
            {
                SetConversation(ConversationState.Disabled, "Axiom disabled");
                IntelligenceState.Shared.SetState(IntelligenceVisualState.Disabled, "Axiom disabled");
            }
            else if (!IntelligenceSettings.MicrophoneEnabled)
            {
                SetConversation(ConversationState.Disabled, "Microphone off");
                IntelligenceState.Shared.SetState(IntelligenceVisualState.Muted, "Microphone off");
            }
            else if (!IntelligenceSettings.VoiceCommands) SetConversation(ConversationState.Disabled, "Voice commands off");
            return;
        }
        StartConversation();
    }

    // Called when a WinXotic Axiom interface opens after an explicit Exit Axiom.
    public void ResumeBackgroundHost()
    {
        if (AxiomBridge.RemoteActive)
        {
            AxiomBridge.Send("resume");
            ConversationChanged?.Invoke();
            return;
        }
        backgroundHostSuppressed = false;
        if (BackgroundHostActive) StartConversation();
        ConversationChanged?.Invoke();
    }

    // Explicit Exit Axiom: terminate listening, release microphone and unload the local model.
    public void ExitBackgroundHost()
    {
        if (AxiomBridge.RemoteActive)
        {
            // Explicit Exit Axiom: sent only from the tray/menu action, never from app quit.
            AxiomBridge.Send("exit");
            ConversationChanged?.Invoke();
            return;
        }
        backgroundHostSuppressed = true;
        Interlocked.Increment(ref stopGeneration);
        CommandExecutionGuard.Invalidate();
        activeActivation = null;
        StopConversation("Axiom exited");
        try { Speech.Stop(); } catch { }
        try { Speech.Recognizer.Unload(); } catch { }
        try { NeuralVoiceService.Unload(); } catch { }
        try { wakeEngine.Unload(); } catch { }
        try { priorityEngine.Unload(); } catch { }
        try { Llm.Unload(); } catch { }
        IntelligenceState.Shared.ResetAudio();
        IntelligenceState.Shared.SetState(IntelligenceVisualState.Disabled, "Axiom exited");
        ConversationChanged?.Invoke();
        Changed?.Invoke();
    }

    public void ApplyBackgroundSetting()
    {
        if (AxiomBridge.RemoteActive) { AppConfig.Flush(); AxiomBridge.Send("apply_background"); return; }
        if (BackgroundHostSuppressed) return;
        if (BackgroundHostActive) StartConversation();
        else if (Volatile.Read(ref attachedPanels) <= 0) StopConversation(IntelligenceSettings.MicrophoneEnabled ? "Background host off" : "Microphone muted");
    }

    public void RestartConversation()
    {
        CancelPushToTalk();
        if (AxiomBridge.RemoteActive) { AppConfig.Flush(); AxiomBridge.Send("apply_settings"); return; }
        if (backgroundHostSuppressed) return;
        StopConversation(IntelligenceSettings.MicrophoneEnabled ? "Microphone off" : "Microphone muted");
        if (BackgroundHostActive || Volatile.Read(ref attachedPanels) > 0 && IntelligenceSettings.Enabled && IntelligenceSettings.VoiceCommands && IntelligenceSettings.MicrophoneEnabled)
            StartConversation();
        ConversationChanged?.Invoke();
    }

    // Closing an interface must not stop the system-wide host when it is enabled.
    public void OnInterfaceClosed()
    {
        CancelPushToTalk();
        if (AxiomBridge.RemoteActive)
        {
            if (remoteConversationActive) _ = Task.Run(() => AxiomBridge.Send("priority_stop"));
            return;
        }
        if (Continuous) ApplyPriorityInterruption("interface closed");
        if (BackgroundHostActive) return;
        ShutdownConversation();
    }

    // Stops microphone capture and workers for an explicit app/window shutdown path.
    public void ShutdownConversation()
    {
        if (AxiomBridge.RemoteActive)
        {
            // Closing or quitting WinXotic must not stop the independent Axiom agent.
            StopConversationSupervisor();
            return;
        }
        StopConversation("Closed");
        StopConversationSupervisor();
        pendingGameConfirmation = null;
    }

    private bool ShouldKeepListening =>
        IntelligenceSettings.HandsFree && IntelligenceSettings.WakeWord &&
        !gamePaused && !backgroundHostSuppressed &&
        IntelligenceSettings.Enabled &&
        IntelligenceSettings.VoiceCommands &&
        IntelligenceSettings.MicrophoneEnabled &&
        (IntelligenceSettings.BackgroundHost || Volatile.Read(ref attachedPanels) > 0);

    // Installs the capture-stop hook, power-resume hook and 5 s watchdog once per process.
    private void EnsureConversationSupervisor()
    {
        lock (supervisorGate)
        {
            if (!conversationEventsHooked)
            {
                conversationEventsHooked = true;
                Microphone.CaptureStopped += OnCaptureStoppedUnexpectedly;
                try { Microsoft.Win32.SystemEvents.PowerModeChanged += OnSystemPowerModeChanged; } catch { }
            }
            if (conversationWatchdog == null)
                conversationWatchdog = new System.Threading.Timer(OnConversationWatchdog, null, WatchdogPeriodMs, WatchdogPeriodMs);
        }
    }

    private void StopConversationSupervisor()
    {
        lock (supervisorGate)
        {
            conversationWatchdog?.Dispose();
            conversationWatchdog = null;
            if (conversationEventsHooked)
            {
                conversationEventsHooked = false;
                Microphone.CaptureStopped -= OnCaptureStoppedUnexpectedly;
                try { Microsoft.Win32.SystemEvents.PowerModeChanged -= OnSystemPowerModeChanged; } catch { }
            }
        }
    }

    private void OnCaptureStoppedUnexpectedly(string? error)
    {
        Volatile.Write(ref lastMicFrameTick, 0);
        ScheduleConversationRecovery("microphone stopped unexpectedly" + (string.IsNullOrEmpty(error) ? "" : ": " + error));
    }

    private void OnSystemPowerModeChanged(object? sender, Microsoft.Win32.PowerModeChangedEventArgs e)
    {
        if (e.Mode == Microsoft.Win32.PowerModes.Suspend)
        {
            if (microphoneSessionActive) ApplyPriorityInterruption("sleep");
            return;
        }
        if (e.Mode != Microsoft.Win32.PowerModes.Resume) return;
        // Give the audio endpoint a moment to come back after resume, then verify frame flow.
        _ = Task.Run(async () =>
        {
            await Task.Delay(2500).ConfigureAwait(false);
            if (!ShouldKeepListening) return;
            long last = Volatile.Read(ref lastMicFrameTick);
            if (!microphoneSessionActive || last == 0 || Environment.TickCount64 - last > 3000)
                ScheduleConversationRecovery("system resumed from sleep");
        });
    }

    // Watchdog: verifies frame delivery, worker progress and state. Permission to listen is
    // derived from settings each tick, so mute, Exit Axiom and app shutdown never restart it.
    private int checkingInput;
    internal void CheckListeningRoute()
    {
        if(AxiomBridge.RemoteActive || !ShouldKeepListening || Volatile.Read(ref startingSession)!=0 ||
           !string.IsNullOrEmpty(Environment.GetEnvironmentVariable("WINXOTIC_AXIOM_TEST_WAV")) ||
           Interlocked.Exchange(ref checkingInput,1)!=0)return;
        try{
            var generation=Volatile.Read(ref stopGeneration);
            var expected=Microphone.NextInput();
            if(!ShouldKeepListening || generation!=Volatile.Read(ref stopGeneration))return;
            var action=AxiomAudioRoute.Compare(ShouldKeepListening,Volatile.Read(ref startingSession)!=0,
                microphoneSessionActive,Microphone.ActiveInput,expected);
            if(action is AxiomAudioRoute.Action.Stop or AxiomAudioRoute.Action.Switch)
            {
                StopConversation(expected==null?"Mixer mic muted or unavailable":"Mixer microphone changed");
                if(expected!=null && ShouldKeepListening)StartConversation();
            }
            else if(action==AxiomAudioRoute.Action.Recover && Volatile.Read(ref recoveryScheduled)==0)
                ScheduleConversationRecovery("input available");
        }catch(Exception ex){Logger.WriteLine("Microphone route check: "+ex.GetType().Name);}
        finally{Volatile.Write(ref checkingInput,0);}
    }

    private void OnConversationWatchdog(object? state)
    {
        try
        {
            if (!ShouldKeepListening)
            {
                healthySinceTick = 0;
                return;
            }
            long now = Environment.TickCount64;
            CheckListeningRoute();
            if(!microphoneSessionActive && !Microphone.IsCapturing)return;
            long lastFrame = Volatile.Read(ref lastMicFrameTick);
            long sessionStart = Volatile.Read(ref sessionStartedTick);
            bool active = microphoneSessionActive;
            var conversationState = Conversation;
            bool capturing = Microphone.IsCapturing;
            bool framesOk = active && capturing && lastFrame > 0 && now - lastFrame <= FrameStallMs;
            bool startingFresh = active && capturing && lastFrame == 0 && now - sessionStart < StartGraceMs;
            if (framesOk || startingFresh)
            {
                if (healthySinceTick == 0) healthySinceTick = now;
                else if (now - healthySinceTick > 30000) Interlocked.Exchange(ref recoveryAttempts, 0);
                if (conversationState == ConversationState.Error || conversationState == ConversationState.Disabled)
                {
                    // Audio is flowing again: repair the label so the UI and tray match reality.
                    if (conversationActive)
                    {
                        SetConversation(ConversationState.Listening, "Listening");
                        IntelligenceState.Shared.SetState(IntelligenceVisualState.Listening, "Listening");
                    }
                    else
                    {
                        SetConversation(ConversationState.Standby, "Say Hey Axiom");
                        IntelligenceState.Shared.SetState(IntelligenceVisualState.Idle, "Standby");
                    }
                }
                // Keep the selected-voice acknowledgment cache warm, including after a voice,
                // speed or engine change, without keeping the neural model loaded.
                if (microphoneSessionActive && IntelligenceSettings.MicrophoneEnabled && IntelligenceSettings.WakeWord
                    && !Speech.IsWakeAckCacheReady)
                {
                    try { Speech.PrepareWakeAck(); } catch { }
                }
                // Release the neural TTS model during long standby so idle memory stays low.
                // It reloads on demand the next time Axiom speaks; the cached wake
                // acknowledgement stays in memory and on disk.
                long spokenAt = Math.Max(Volatile.Read(ref lastSpokenAt), SpeechService.LastVoiceSynthesisTick);
                if (spokenAt > 0 && now - spokenAt > 120000 && NeuralVoiceService.IsReady
                    && Volatile.Read(ref processing) == 0 && conversationState != ConversationState.Speaking
                    && !Speech.IsWakeAckPlaying)
                {
                    Volatile.Write(ref lastSpokenAt, 0);
                    _ = Task.Run(() =>
                    {
                        try
                        {
                            NeuralVoiceService.Unload();
                            GC.Collect();
                            GC.WaitForPendingFinalizers();
                            GC.Collect();
                            using var self = Process.GetCurrentProcess();
                            Logger.WriteLine($"Neural voice unloaded after idle (private {self.PrivateMemorySize64 / 1048576} MB)");
                        }
                        catch (Exception ex) { Logger.WriteLine("Neural voice idle unload failed: " + ex.GetType().Name); }
                    });
                }
                // A worker that never finishes would make the microphone permanently ignore
                // frames. Time it out and return to listening instead of staying deaf.
                long started = Volatile.Read(ref processingStartedTick);
                if (Volatile.Read(ref processing) != 0 && started > 0 && now - started > ProcessingStallMs)
                {
                    Logger.WriteLine("Conversation watchdog: processing worker stalled; resetting turn");
                    ApplyPriorityInterruption("processing stalled");
                }
                return;
            }
            healthySinceTick = 0;
            if (Volatile.Read(ref startingSession)!=0) return;
            string reason = !active ? "conversation not active"
                : !capturing ? "microphone capture stopped"
                : lastFrame == 0 ? "no microphone frames received"
                : "microphone frames stalled";
            ScheduleConversationRecovery(reason);
        }
        catch (Exception ex)
        {
            Logger.WriteLine("Conversation watchdog error: " + ex.GetType().Name);
        }
    }

    // Mirrors a snapshot from the independent Axiom background agent into the local service,
    // so the panel, tray status and atomic icon display the real listening state.
    public void ApplyRemoteSnapshot(AxiomAgentSnapshot snapshot, ChatMessage? newMessage)
    {
        bool conversationChanged = false;
        lock (conversationGate)
        {
            if (Enum.TryParse<ConversationState>(snapshot.Conversation, true, out var state))
            {
                if (state != conversation)
                {
                    conversation = state;
                    conversationChanged = true;
                }
                runtime = MapRuntime(state);
                if (Enum.TryParse<RuntimeState>(snapshot.Runtime, true, out var remoteRuntime)) runtime = remoteRuntime;
            }
            if (!string.Equals(conversationStatus, snapshot.ConversationStatus, StringComparison.Ordinal))
            {
                conversationStatus = snapshot.ConversationStatus ?? "";
                conversationChanged = true;
            }
        }
        remoteListening = snapshot.Listening;
        remoteConversationActive = snapshot.ConversationActive;
        backgroundHostSuppressed = snapshot.Suppressed;
        wakeEngineAvailable = snapshot.WakeEngineAvailable;
        LastTranscript = snapshot.LastTranscript;
        if (Enum.TryParse<IntelligenceVisualState>(snapshot.VisualState, true, out var visualState))
        {
            var shared = IntelligenceState.Shared;
            if (shared.State != visualState || !string.Equals(shared.Status, snapshot.VisualStatus, StringComparison.Ordinal))
                shared.SetState(visualState, snapshot.VisualStatus);
            bool audioActive = visualState is IntelligenceVisualState.Listening or IntelligenceVisualState.Speaking;
            if (audioActive || shared.Level > 0.001 || shared.Peak > 0.001)
            {
                bool levelChanged = Math.Abs(shared.Level - snapshot.Level) > 0.004 || Math.Abs(shared.Peak - snapshot.Peak) > 0.02
                    || Math.Abs(shared.Low - snapshot.Low) > 0.01 || Math.Abs(shared.Mid - snapshot.Mid) > 0.01 || Math.Abs(shared.High - snapshot.High) > 0.01;
                if (levelChanged)
                    shared.SetAudio(new AudioFrame(snapshot.Level, snapshot.Peak, snapshot.Low, snapshot.Mid, snapshot.High, snapshot.Level, visualState == IntelligenceVisualState.Listening));
            }
        }
        if (newMessage != null && !AcceptRemoteMessage(newMessage)) newMessage = null;
        if (conversationChanged) ConversationChanged?.Invoke();
        if (newMessage != null || conversationChanged) Changed?.Invoke();
    }

    private void ScheduleConversationRecovery(string reason)
    {
        if (!ShouldKeepListening) return;
        int generation=Volatile.Read(ref stopGeneration);
        if (Interlocked.Exchange(ref recoveryScheduled, 1) != 0) return;
        int attempt;
        lock (conversationGate)
        {
            long now = Environment.TickCount64;
            if (now - recoveryWindowStart > 120000)
            {
                recoveryWindowStart = now;
                recoveryAttempts = 0;
            }
            recoveryAttempts++;
            attempt = recoveryAttempts;
            if (attempt > 8)
            {
                // Bounded retries: wait for the next window instead of hammering the audio driver.
                Logger.WriteLine($"Conversation recovery paused after {attempt} attempts");
                Interlocked.Exchange(ref recoveryScheduled, 0);
                return;
            }
            if (conversation != ConversationState.Speaking && Volatile.Read(ref processing) == 0)
            {
                conversation = ConversationState.Error;
                conversationStatus = "Recovering microphone";
            }
        }
        int delayMs = Math.Min(15000, 1000 << Math.Min(attempt - 1, 4));
        Logger.WriteLine($"Conversation recovery attempt {attempt} in {delayMs} ms");
        _ = Task.Run(async () =>
        {
            try
            {
                await Task.Delay(delayMs).ConfigureAwait(false);
                if (!ShouldKeepListening || generation!=Volatile.Read(ref stopGeneration) ||
                    Volatile.Read(ref startingSession)!=0) return;
                // A transient stall can clear during backoff. Do not tear down
                // a newly healthy wake session or cut off its spoken reply.
                long last=Volatile.Read(ref lastMicFrameTick);
                if(microphoneSessionActive && Microphone.IsCapturing && last>0 &&
                   Environment.TickCount64-last<=FrameStallMs)return;
                if (microphoneSessionActive || Microphone.IsCapturing) StopConversation("Recovering microphone");
            }
            finally
            {
                Interlocked.Exchange(ref recoveryScheduled, 0);
            }
            if (ShouldKeepListening) StartConversation();
        });
        ConversationChanged?.Invoke();
    }
}

// Count exact digital silence, not low speech volume. No recording or endpoint changes.
internal sealed class StandbySignal
{
    private const int Threshold = 5 * SpeechSegmenter.SampleRate;
    private int silence;
    internal bool Silent => Volatile.Read(ref silence) >= Threshold;
    internal void Reset() => Volatile.Write(ref silence, 0);

    internal void Observe(ReadOnlySpan<float> frame)
    {
        foreach (float sample in frame)
            if (sample != 0) { Reset(); return; }
        if (!Silent) Interlocked.Add(ref silence, frame.Length);
    }
}

internal static class WakeTurn
{
    internal static bool TryAcceptWake(ref long last, long now)
    {
        long previous = Interlocked.Read(ref last);
        if (previous > 0 && now - previous < 1200) return false;
        return Interlocked.CompareExchange(ref last, now, previous) == previous;
    }

    // VAD reports an onset even for a click too short to emit an utterance.
    // Allow a full utterance near the deadline, but never shorten the initial
    // listening window or replace an expired or interrupted activation.
    internal static VoiceActivation? CaptureActivation(VoiceActivation prior, long onset)
    {
        const int maxCaptureMs = 16000;
        if (prior.TtlMs - (onset - prior.IssuedTick) > maxCaptureMs)
            return CommandExecutionGuard.IsValid(prior) ? prior : null;
        return CommandExecutionGuard.Advance(prior, maxCaptureMs);
    }
}
