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
        var seg = segmenter;
        if (seg == null) return;
        var visual = IntelligenceState.Shared.State;
        bool speaking = visual == IntelligenceVisualState.Speaking;
        bool busy = Volatile.Read(ref processing) != 0 && !speaking;
        if (busy) return;
        // Playback-reference echo protection: gate rises with Axiom's own playback level so
        // its voice is not captured as user speech, while louder user barge-in still passes.
        seg.SetPlaybackReference(speaking ? Speech.PlaybackLevel : 0);
        seg.SetBargeIn(speaking && IntelligenceSettings.InterruptWhileSpeaking && conversationActive, bargeInCalibrating);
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
        }
        _ = Task.Run(() => ProcessUtteranceAsync(samples, standbyMode));
    }

    private async Task ProcessUtteranceAsync(float[] samples, bool standbyMode)
    {
        string? temp = null;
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
            var result = await Speech.Recognizer.TranscribeAsync(temp, CancellationToken.None, prompt).ConfigureAwait(false);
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
                    && GameMatcher.TranscriptOverlap(text, lastSpokenText) >= 0.8)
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
                    var second = await Speech.Recognizer.TranscribeAsync(temp, CancellationToken.None, prompt, accurate: true).ConfigureAwait(false);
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
            var reply = await AskAsync(text, speak: true).ConfigureAwait(false);
            Logger.WriteLine($"Voice reply: {reply.Text}");
        }
        catch (OperationCanceledException)
        {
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
            if (next != null && continueListening) processing = 1;
            else processing = 0;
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
        pendingGameConfirmation = null;
    }
}
