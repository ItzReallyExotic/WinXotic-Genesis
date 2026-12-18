using System.Diagnostics;

namespace GHelper.Intelligence;

public enum ConversationState
{
    Disabled, Initializing, Standby, Listening, SpeechDetected, Transcribing, Thinking, Speaking, Interrupted, Error
}

// Hands-free wake-word conversation state machine. One microphone pipeline feeds one
// segmenter. In Standby only capture, VAD and short wake-word checks run; Whisper and the
// LLM are never run continuously. Saying "Axiom" / "Hey Axiom" starts an active session
// that keeps listening for follow-up turns without repeating the wake word, and returns to
// low-power standby after the adjustable inactivity timeout or a spoken goodbye.
public sealed partial class IntelligenceService
{
    private readonly object conversationGate = new();
    private CancellationTokenSource? listenCts;
    private CancellationTokenSource? inactivityCts;
    private SpeechSegmenter? segmenter;
    private int attachedPanels;
    private int processing;
    private int stopGeneration;
    private ConversationState conversation = ConversationState.Disabled;
    private string conversationStatus = "Microphone off";
    private float[]? pendingUtterance;
    private volatile bool microphoneSessionActive;
    private volatile bool conversationActive;
    private volatile bool backgroundHostSuppressed;
    private volatile bool bargeInCalibrating;
    private string? pendingGameConfirmation;
    private string? lastSpokenText;
    private long lastSpokenAt;
    private long lastSpeakingTick;
    private double lastPlaybackLevel;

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
    public string ConversationStatus { get { lock (conversationGate) return conversationStatus; } }
    public bool IsConversationActive => microphoneSessionActive;
    public bool IsAwaitingWakeWord => microphoneSessionActive && !conversationActive;
    public bool MicrophoneEnabled => IntelligenceSettings.MicrophoneEnabled;
    public bool BackgroundHostSuppressed => backgroundHostSuppressed;
    public bool BackgroundHostActive => IntelligenceSettings.BackgroundHost && !backgroundHostSuppressed && IntelligenceSettings.Enabled && IntelligenceSettings.VoiceCommands && IntelligenceSettings.MicrophoneEnabled;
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
        ConversationChanged?.Invoke();
    }

    public void AttachPanel()
    {
        Interlocked.Increment(ref attachedPanels);
        if (!backgroundHostSuppressed && IntelligenceSettings.Enabled && IntelligenceSettings.VoiceCommands && IntelligenceSettings.MicrophoneEnabled)
            StartConversation();
        ConversationChanged?.Invoke();
    }

    public void DetachPanel()
    {
        int count = Interlocked.Decrement(ref attachedPanels);
        if (count > 0) return;
        // The system-wide background host keeps the single microphone pipeline alive when all
        // WinXotic interfaces close. Without the background host, stop after a short grace period.
        if (BackgroundHostActive) return;
        int generation = Interlocked.Increment(ref stopGeneration);
        _ = Task.Delay(450).ContinueWith(_ =>
        {
            if (Volatile.Read(ref stopGeneration) != generation || Volatile.Read(ref attachedPanels) > 0) return;
            if (BackgroundHostActive) return;
            StopConversation("Panel closed");
        });
    }

    public void SetMicrophoneEnabled(bool enabled)
    {
        IntelligenceSettings.MicrophoneEnabled = enabled;
        if (enabled) StartConversation();
        else StopConversation("Microphone disabled");
        ConversationChanged?.Invoke();
    }

    public void ToggleMicrophone() => SetMicrophoneEnabled(!MicrophoneEnabled);

    // Starts continuous listening without blocking the caller (for example the UI thread).
    public void StartConversation()
    {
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
            conversationActive = !IntelligenceSettings.WakeWord;
            Microphone.VisualAudioEnabled = conversationActive;
            if (conversationActive)
            {
                SetConversation(ConversationState.Listening, "Listening");
                IntelligenceState.Shared.SetState(IntelligenceVisualState.Listening, "Listening");
                ResetInactivityTimeout();
            }
            else
            {
            SetConversation(ConversationState.Standby, "say Axiom");
                IntelligenceState.Shared.SetState(IntelligenceVisualState.Idle, "Standby");
            }
            StatusChanged?.Invoke(conversationActive ? "Listening" : "Standby");
            Logger.WriteLine(conversationActive ? "Conversation: active listening started" : "Conversation: standby listening for wake word started");
        }
        catch (OperationCanceledException) { SetConversation(ConversationState.Disabled, "Microphone off"); }
        catch (Exception ex)
        {
            Logger.WriteLine("Conversation microphone start failed: " + ex.Message);
            SetConversation(ConversationState.Error, "Microphone unavailable: " + ex.Message);
            IntelligenceState.Shared.SetState(IntelligenceVisualState.Attention, "Microphone unavailable");
        }
        finally
        {
            Interlocked.Exchange(ref startingSession, 0);
        }
    }

    public void StopConversation(string? status = null)
    {
        Interlocked.Increment(ref stopGeneration);
        microphoneSessionActive = false;
        conversationActive = false;
        CancelInactivityTimer();
        lock (conversationGate)
        {
            try { listenCts?.Cancel(); } catch { }
            listenCts?.Dispose();
            listenCts = null;
            segmenter = null;
        }
        Microphone.Samples -= OnMicSamples;
        Microphone.VisualAudioEnabled = true;
        Speech.Stop();
        CancelCurrent();
        SetConversation(ConversationState.Disabled, status ?? "Microphone off");
        // Stop capture immediately so muting or exiting never leaves the microphone open.
        try { Microphone.Stop(false); } catch { }
        IntelligenceState.Shared.ResetAudio();
    }

    private void OnMicSamples(float[] samples)
    {
        Volatile.Write(ref lastMicFrameTick, Environment.TickCount64);
        var seg = segmenter;
        if (seg == null) return;
        var visual = IntelligenceState.Shared.State;
        bool speaking = visual == IntelligenceVisualState.Speaking;
        bool busy = Volatile.Read(ref processing) != 0 && !speaking;
        if (busy) return;
        // Playback-reference echo protection: gate rises with Axiom's own playback level so
        // its voice is not captured as user speech, while louder user barge-in still passes.
        // Keep the guard for 500 ms after playback ends so room echo does not become a command.
        long now = Environment.TickCount64;
        if (speaking)
        {
            lastSpeakingTick = now;
            lastPlaybackLevel = Speech.PlaybackLevel;
        }
        bool echoTail = !speaking && conversationActive && lastSpeakingTick > 0 && now - lastSpeakingTick < 500;
        double reference = speaking ? Speech.PlaybackLevel : echoTail ? lastPlaybackLevel : 0;
        seg.SetPlaybackReference(reference);
        bool guardBargeIn = conversationActive && (speaking ? IntelligenceSettings.InterruptWhileSpeaking : echoTail);
        seg.SetBargeIn(guardBargeIn, bargeInCalibrating);
        if (echoTail && Volatile.Read(ref processing) == 0 && seg.InSpeech) seg.Reset();
        bargeInCalibrating = false;
        seg.Process(samples);
    }

    private void OnSpeechStarted()
    {
        CancelInactivityTimer();
        if (Volatile.Read(ref processing) == 0)
        {
            if (conversationActive) SetConversation(ConversationState.SpeechDetected, "Speech detected");
            return;
        }
        if (IntelligenceState.Shared.State == IntelligenceVisualState.Speaking)
        {
            // Confirmed user speech while Axiom is talking: stop playback immediately and drop
            // the rest of the spoken response. The utterance is still being captured.
            Speech.Stop();
            CancelCurrent();
            SetConversation(ConversationState.Interrupted, "Interrupted");
        }
    }

    private void OnUtteranceCaptured(float[] samples)
    {
        bool standbyMode = !conversationActive;
        lock (conversationGate)
        {
            pendingUtterance = samples;
            if (Volatile.Read(ref processing) != 0) return;
            processing = 1;
            Volatile.Write(ref processingStartedTick, Environment.TickCount64);
        }
        _ = Task.Run(() => ProcessUtteranceAsync(samples, standbyMode));
    }

    private async Task ProcessUtteranceAsync(float[] samples, bool standbyMode)
    {
        string? temp = null;
        using var turnCts = new CancellationTokenSource(TimeSpan.FromSeconds(TurnTimeoutSeconds));
        var turnToken = turnCts.Token;
        try
        {
            if (standbyMode)
            {
            SetConversation(ConversationState.Standby, "say Axiom");
            }
            else
            {
                SetConversation(ConversationState.Transcribing, "Transcribing");
                IntelligenceState.Shared.ResetAudio();
                IntelligenceState.Shared.SetState(IntelligenceVisualState.Thinking, "Recognizing speech");
            }
            temp = Path.Combine(Path.GetTempPath(), "winxotic-utterance-" + Guid.NewGuid().ToString("N") + ".wav");
            WhisperRecognizer.WriteWav(temp, samples);
            string prompt = BuildSpeechPrompt();
            TranscriptionResult result;
            using (var sttCts = CancellationTokenSource.CreateLinkedTokenSource(turnToken))
            {
                sttCts.CancelAfter(TimeSpan.FromSeconds(TranscriptionTimeoutSeconds));
                result = await Speech.Recognizer.TranscribeAsync(temp, sttCts.Token, prompt).ConfigureAwait(false);
            }
            LastTranscriptionMs = result.LatencyMs;
            if (!result.Success || string.IsNullOrWhiteSpace(result.Text))
            {
                Logger.WriteLine($"Voice: no transcript ({result.Error}) in {result.LatencyMs} ms");
                return;
            }
            string text = result.Text;
            if (standbyMode)
            {
                if (!GameMatcher.TryExtractWakeWord(text, out string wakeCommand))
                {
                    Logger.WriteLine($"Standby ignored '{text}' (no wake word, {result.LatencyMs} ms)");
                    return;
                }
                conversationActive = true;
                Microphone.VisualAudioEnabled = true;
                LastTranscript = text;
                Logger.WriteLine($"Wake word matched: '{text}' ({result.LatencyMs} ms)");
                if (wakeCommand.Length == 0)
                {
                    var ack = Add("assistant", "I'm here. What do you need?", "wake", false);
                    await SpeakReplyAsync(ack.Text, CancellationToken.None).ConfigureAwait(false);
                    return;
                }
                text = wakeCommand;
                Logger.WriteLine($"Wake command: '{text}'");
            }
            else
            {
                if (lastSpokenText != null && Environment.TickCount64 - lastSpokenAt < 12000
                    && GameMatcher.TranscriptOverlap(text, lastSpokenText) >= 0.55)
                {
                    Logger.WriteLine($"Voice: ignored own playback echo '{text}'");
                    return;
                }
                if (GameMatcher.IsConversationEnd(text))
                {
                    conversationActive = false;
                    Microphone.VisualAudioEnabled = false;
                    var bye = Add("assistant", "Okay. Say Axiom when you need me.", "voice", false);
                    await SpeakReplyAsync(bye.Text, CancellationToken.None).ConfigureAwait(false);
                    return;
                }
            }

            // Selective second pass: only when the fast model's transcript is either not a
            // clear command or does not confidently identify a game, re-run the same audio
            // with the more accurate small.en model before acting on it.
            if (!standbyMode && result.Success)
            {
                bool uncertain = false;
                var probeIntent = IntentRouter.Parse(GameMatcher.StripFiller(text), Host?.SelectedGame, Host?.HubName ?? "");
                if (probeIntent.Kind is IntentKind.LaunchGame or IntentKind.None && Host != null)
                {
                    try
                    {
                        string query = probeIntent.Kind == IntentKind.LaunchGame ? (probeIntent.Game ?? text) : text;
                        var suggestion = await Host.SuggestGameAsync(query, CancellationToken.None).ConfigureAwait(false);
                        if (probeIntent.Kind == IntentKind.None)
                        {
                            string first = text.Trim().Split(' ', StringSplitOptions.RemoveEmptyEntries).FirstOrDefault()?.ToLowerInvariant() ?? "";
                            bool launchLike = first.StartsWith("play", StringComparison.Ordinal) || first.StartsWith("launch", StringComparison.Ordinal)
                                || first.StartsWith("start", StringComparison.Ordinal) || first.StartsWith("open", StringComparison.Ordinal)
                                || first.StartsWith("boot", StringComparison.Ordinal) || first.StartsWith("let", StringComparison.Ordinal);
                            uncertain = suggestion != null || launchLike;
                        }
                        else uncertain = suggestion != null && !suggestion.Confident;
                    }
                    catch { }
                }
                if (uncertain)
                {
                    var second = await Speech.Recognizer.TranscribeAsync(temp, turnToken, prompt, accurate: true).ConfigureAwait(false);
                    if (second.Success && !string.IsNullOrWhiteSpace(second.Text) && !string.Equals(second.Text, result.Text, StringComparison.Ordinal))
                    {
                        Logger.WriteLine($"Voice second pass ({second.LatencyMs} ms): {second.Text}");
                        string reinterpreted = second.Text;
                        if (GameMatcher.TryExtractWakeWord(reinterpreted, out string wakeAgain)) reinterpreted = wakeAgain;
                        text = reinterpreted;
                    }
                }
            }

            LastTranscript = text;
            LastInterpretedText = text;
            Logger.WriteLine($"Voice transcript in {result.LatencyMs} ms: {text}");
            SetConversation(ConversationState.Thinking, "Thinking");
            IntelligenceState.Shared.SetState(IntelligenceVisualState.Thinking, "Thinking");
            var reply = await AskAsync(text, speak: true, turnToken).ConfigureAwait(false);
            Logger.WriteLine($"Voice reply: {reply.Text}");
        }
        catch (OperationCanceledException)
        {
            Logger.WriteLine("Conversation turn cancelled or timed out");
            SetConversation(ConversationState.Interrupted, "Interrupted");
        }
        catch (Exception ex)
        {
            Logger.WriteLine("Conversation turn failed: " + ex.Message);
            SetConversation(ConversationState.Error, "Conversation error");
        }
        finally
        {
            if (temp != null) try { File.Delete(temp); } catch { }
        }
        float[]? next = null;
        bool continueListening;
        lock (conversationGate)
        {
            next = pendingUtterance;
            if (next != null && ReferenceEquals(next, samples)) next = null;
            pendingUtterance = null;
            continueListening = microphoneSessionActive && IntelligenceSettings.MicrophoneEnabled;
            if (next != null && continueListening)
            {
                processing = 1;
                Volatile.Write(ref processingStartedTick, Environment.TickCount64);
            }
            else
            {
                processing = 0;
                Volatile.Write(ref processingStartedTick, 0);
            }
        }
        if (next != null && continueListening)
        {
            _ = Task.Run(() => ProcessUtteranceAsync(next, !conversationActive));
            return;
        }
        if (continueListening)
        {
            bool capturingBargeIn = segmenter?.InSpeech == true;
            if (!capturingBargeIn) segmenter?.Reset();
            if (conversationActive)
            {
                if (capturingBargeIn)
                {
                    SetConversation(ConversationState.Interrupted, "Listening");
                    IntelligenceState.Shared.SetState(IntelligenceVisualState.Listening, "Listening");
                }
                else
                {
                    SetConversation(ConversationState.Listening, "Listening");
                    IntelligenceState.Shared.SetState(IntelligenceVisualState.Listening, "Listening");
                }
                ResetInactivityTimeout();
            }
            else
            {
                CancelInactivityTimer();
            SetConversation(ConversationState.Standby, "say Axiom");
                IntelligenceState.Shared.SetState(IntelligenceVisualState.Idle, "Standby");
            }
        }
        else if (!microphoneSessionActive)
        {
            SetConversation(ConversationState.Disabled, "Microphone off");
        }
    }

    private void ResetInactivityTimeout()
    {
        CancelInactivityTimer();
        if (!conversationActive || !microphoneSessionActive) return;
        int seconds = IntelligenceSettings.ConversationTimeoutSeconds;
        var cts = new CancellationTokenSource();
        inactivityCts = cts;
        _ = Task.Delay(TimeSpan.FromSeconds(seconds), cts.Token).ContinueWith(t =>
        {
            if (t.IsCanceled) return;
            if (!conversationActive || !microphoneSessionActive) return;
            if (Volatile.Read(ref processing) != 0) { ResetInactivityTimeout(); return; }
            conversationActive = false;
            Microphone.VisualAudioEnabled = false;
            Logger.WriteLine($"Conversation: idle for {seconds} s, returning to standby");
            SetConversation(ConversationState.Standby, "say Axiom");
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

    private string BuildSpeechPrompt()
    {
        string selected = Host?.SelectedGame ?? "";
        string context = string.IsNullOrWhiteSpace(selected) ? "" : " Currently selected game: " + selected + ".";
        return "WinXotic Genesis gaming assistant. Common game titles: Dark Souls III, Dark Souls II, Dark Souls Remastered, DS3, Cyberpunk 2077, Halo Infinite, Forza Horizon 5, Stardew Valley, Hollow Knight. Wake word: Axiom." + context;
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
        Initialize();
        EnsureConversationSupervisor();
        if (!BackgroundHostActive)
        {
            if (!IntelligenceSettings.Enabled) SetConversation(ConversationState.Disabled, "Axiom disabled");
            else if (!IntelligenceSettings.MicrophoneEnabled) SetConversation(ConversationState.Disabled, "Microphone muted");
            else if (!IntelligenceSettings.VoiceCommands) SetConversation(ConversationState.Disabled, "Voice commands off");
            return;
        }
        StartConversation();
    }

    // Called when a WinXotic Axiom interface opens after an explicit Exit Axiom.
    public void ResumeBackgroundHost()
    {
        backgroundHostSuppressed = false;
        if (BackgroundHostActive) StartConversation();
        ConversationChanged?.Invoke();
    }

    // Explicit Exit Axiom: terminate listening, release microphone and unload the local model.
    public void ExitBackgroundHost()
    {
        backgroundHostSuppressed = true;
        Interlocked.Increment(ref stopGeneration);
        StopConversation("Axiom exited");
        try { Speech.Stop(); } catch { }
        try { Speech.Recognizer.Unload(); } catch { }
        try { Llm.Unload(); } catch { }
        IntelligenceState.Shared.ResetAudio();
        IntelligenceState.Shared.SetState(IntelligenceVisualState.Disabled, "Axiom exited");
        ConversationChanged?.Invoke();
        Changed?.Invoke();
    }

    public void ApplyBackgroundSetting()
    {
        if (BackgroundHostSuppressed) return;
        if (BackgroundHostActive) StartConversation();
        else if (Volatile.Read(ref attachedPanels) <= 0) StopConversation(IntelligenceSettings.MicrophoneEnabled ? "Background host off" : "Microphone muted");
    }

    public void RestartConversation()
    {
        if (backgroundHostSuppressed) return;
        StopConversation(IntelligenceSettings.MicrophoneEnabled ? "Microphone off" : "Microphone muted");
        if (BackgroundHostActive || Volatile.Read(ref attachedPanels) > 0 && IntelligenceSettings.Enabled && IntelligenceSettings.VoiceCommands && IntelligenceSettings.MicrophoneEnabled)
            StartConversation();
        ConversationChanged?.Invoke();
    }

    // Closing an interface must not stop the system-wide host when it is enabled.
    public void OnInterfaceClosed()
    {
        if (BackgroundHostActive) return;
        ShutdownConversation();
    }

    // Stops microphone capture and workers for an explicit app/window shutdown path.
    public void ShutdownConversation()
    {
        StopConversation("Closed");
        StopConversationSupervisor();
        pendingGameConfirmation = null;
    }

    private bool ShouldKeepListening =>
        !backgroundHostSuppressed &&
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
                        SetConversation(ConversationState.Standby, "say Axiom");
                        IntelligenceState.Shared.SetState(IntelligenceVisualState.Idle, "Standby");
                    }
                }
                // A worker that never finishes would make the microphone permanently ignore
                // frames. Time it out and return to listening instead of staying deaf.
                long started = Volatile.Read(ref processingStartedTick);
                if (Volatile.Read(ref processing) != 0 && started > 0 && now - started > ProcessingStallMs)
                {
                    Logger.WriteLine("Conversation watchdog: processing worker stalled; resetting turn");
                    Interlocked.Exchange(ref processing, 0);
                    Volatile.Write(ref processingStartedTick, 0);
                    CancelCurrent();
                    Speech.Stop();
                }
                return;
            }
            healthySinceTick = 0;
            if (conversationState == ConversationState.Initializing && !active) return;
            string reason = !active ? "conversation not active"
                : !capturing ? "microphone capture stopped"
                : lastFrame == 0 ? "no microphone frames received"
                : "microphone frames stalled";
            ScheduleConversationRecovery(reason);
        }
        catch (Exception ex)
        {
            Logger.WriteLine("Conversation watchdog error: " + ex.Message);
        }
    }

    private void ScheduleConversationRecovery(string reason)
    {
        if (!ShouldKeepListening) return;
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
                Logger.WriteLine($"Conversation recovery paused after {attempt} attempts: {reason}");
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
        Logger.WriteLine($"Conversation recovery: {reason}; attempt {attempt} in {delayMs} ms");
        _ = Task.Run(async () =>
        {
            try
            {
                await Task.Delay(delayMs).ConfigureAwait(false);
                if (!ShouldKeepListening) return;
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
