using System.Text;
using System.Text.Json;

namespace GHelper.Intelligence;

public sealed partial class IntelligenceService : IDisposable
{
    public static IntelligenceService Shared { get; } = new();
    public LocalLlm Llm { get; } = new();
    public SpeechService Speech { get; } = new();
    public MicrophoneCapture Microphone { get; } = new();
    public AxiomMemoryStore Memory { get; }
    public AxiomRoutineStore Routines { get; }
    private readonly string? storageDirectory;
    public IntelligenceService() : this(null) { }
    internal IntelligenceService(string? directory)
    {
        storageDirectory = directory;
        Memory = new(directory);
        Routines = new(directory);
    }
    public IIntelligenceHost? Host { get; set; }
    internal bool ConversationOnly { get; init; }
    public List<ChatMessage> History { get; } = [];
    public List<LearnedProfile> Profiles { get; } = [];
    public OptimizationPlan? PendingPlan { get; private set; }
    public bool IsBusy { get; private set; }
    public bool IsListening => Microphone.IsCapturing;
    public event Action? Changed;
    public event Action<ChatMessage>? MessageAdded;
    public event Action<string>? StatusChanged;

    private readonly object gate = new();
    private CancellationTokenSource? currentCts;
    private long lastActivity = Environment.TickCount64;
    private bool initialized;
    private static readonly JsonSerializerOptions JsonOptions = new() { WriteIndented = true };

    private string DataDir
    {
        get
        {
            string dir = storageDirectory ?? Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "WinXotic", "Intelligence");
            Directory.CreateDirectory(dir);
            return dir;
        }
    }
    private readonly object historyIo = new();
    private bool historyUnreadable;
    private string LegacyHistory => Path.Combine(DataDir, "history.json");
    private string HistoryPath => Path.Combine(DataDir, "history.dat");
    private string ProfilesPath => Path.Combine(DataDir, "profiles.json");

    public void Initialize()
    {
        if (initialized) return;
        initialized = true;
        IntelligenceSettings.ApplyToState();
        LoadHistory();
        LoadProfiles();
        IntelligenceState.Shared.Changed += OnVisualStateChanged;
        Speech.SpeakingStarted += OnPlaybackStarted;
        Speech.SpeakingEnded += () =>
        {
            if (IntelligenceState.Shared.State == IntelligenceVisualState.Speaking)
                IntelligenceState.Shared.SetState(IntelligenceVisualState.Idle, "Ready");
        };
    }

    public void AttachHost(IIntelligenceHost host)
    {
        Host = host;
        Initialize();
        Changed?.Invoke();
    }

    public void NotifyChanged() => Changed?.Invoke();

    public async Task<ChatMessage> AskAsync(string text, bool speak = true, CancellationToken token = default, VoiceActivation? activation = null)
    {
        Initialize();
        text = (text ?? "").Trim();
        if (text.Length == 0) return new ChatMessage("assistant", "Ask me anything about WinXotic or your games.", DateTimeOffset.Now);
        // Voice-originated commands must hold a valid, unexpired activation minted by a fresh
        // wake word. Expired, cancelled or interrupted activations are rejected before any
        // command interpretation or side effect.
        if (activation != null && !CommandExecutionGuard.IsValid(activation))
            return Add("assistant", "That wake activation expired. Say Hey Axiom to try again.", "activation", false);
        if (AxiomBridge.RemoteActive)
        {
            // The independent Axiom background agent owns conversation, speech and models.
            var forwarded = await AxiomBridge.AskAsync(text, speak, token).ConfigureAwait(false);
            if (forwarded != null && AcceptRemoteMessage(forwarded)) Changed?.Invoke();
            return forwarded ?? Add("assistant", "The Axiom background agent did not answer. Try again.", "error", false);
        }
        if (!IntelligenceSettings.Enabled)
        {
            IntelligenceState.Shared.SetState(IntelligenceVisualState.Disabled, "Intelligence is disabled");
            return Add("assistant", "Intelligence is disabled. Enable it in Intelligence settings. Normal WinXotic controls still work.", verified: false);
        }
        if (Host == null) return Add("assistant", "No WinXotic host is attached yet. Open Intelligence from a WinXotic hub.", verified: false);
        using var guardScope = activation != null ? CommandExecutionGuard.Enter(activation) : null;
        CancelCurrent();
        var cts = CancellationTokenSource.CreateLinkedTokenSource(token);
        lock (gate) currentCts = cts;
        IsBusy = true; lastActivity = Environment.TickCount64;
        if (AxiomMemoryStore.Sensitive(text))
        {
            lock (gate) { if (ReferenceEquals(currentCts, cts)) currentCts = null; }
            cts.Dispose();
            IsBusy = false;
            return Add("assistant", "Please leave private credentials out of chat. I skipped that message.", "privacy", false);
        }
        Add("user", text);
        IntelligenceState.Shared.SetState(IntelligenceVisualState.Thinking, "Thinking");
        StatusChanged?.Invoke("Thinking");
        try
        {
            ChatMessage reply;
            // An automatic conversational follow-up is not authority for any
            // command, alias, pending confirmation, memory write or hardware change.
            if (ConversationOnly || (activation != null && ChatOnly))
            {
                pendingGameConfirmation = null;
                var intent = IntentRouter.Parse(text, Host.SelectedGame, Host.HubName);
                reply = intent.Kind is IntentKind.None or IntentKind.Greeting
                    ? await AskLlmAsync(text, cts.Token, speak)
                    : Add("assistant", ConversationOnly ? "Controls are off during this conversation check." : "For controls, say Axiom stop, then wake me with the command.", "wake required", false);
                if (speak && IntelligenceSettings.SpokenResponses && CommandExecutionGuard.EnsureAuthorized())
                    await SpeakReplyAsync(reply.Text, cts.Token);
                return reply;
            }
            string routedText = ApplyAliases(GameMatcher.StripFiller(text));
            string? cancelledReply = null;
            var pending = Interlocked.Exchange(ref launchPrompt, null);
            Intent? confirmedLaunch = null;
            if (pending != null)
            {
                if (GameMatcher.IsConfirmation(text))
                {
                    if (Environment.TickCount64 < pending.Deadline && pending.Approved != null)
                    {
                        cts.Token.ThrowIfCancellationRequested();
                        if (!CommandExecutionGuard.EnsureAuthorized()) return Add("assistant","Confirmation expired.","cancelled",false);
                        var approved = await pending.Approved(cts.Token);
                        if (speak && IntelligenceSettings.SpokenResponses) await SpeakReplyAsync(approved.Text, cts.Token);
                        return approved;
                    }
                    if (Environment.TickCount64 < pending.Deadline)
                        confirmedLaunch = new Intent(IntentKind.LaunchGame, text, Game: pending.Title);
                    else cancelledReply = "That request expired. Please ask again.";
                }
                else if (GameMatcher.IsCancellation(text)) cancelledReply = "Okay, cancelled.";
            }
            if (cancelledReply != null) reply = Add("assistant", cancelledReply, "cancelled", false);
            else if (cts.IsCancellationRequested || !CommandExecutionGuard.EnsureAuthorized())
            {
                IntelligenceState.Shared.SetState(IntelligenceVisualState.Interrupted, "Stopped");
                return Add("assistant", "Stopped.", "cancelled", false);
            }
            else if (confirmedLaunch != null) reply = await ExecuteIntentAsync(confirmedLaunch, cts.Token);
            else
            {
                var direct = IntentRouter.IsNegated(routedText) ? null : TryHandleAxiomCommand(routedText);
                if (direct != null) reply = direct;
                else
                {
                    var intent = IntentRouter.Parse(routedText, Host.SelectedGame, Host.HubName);
                    if (intent.Kind == IntentKind.None)
                    {
                        // Fuzzy title matching is reserved for explicit launch requests.
                        reply = await AskLlmAsync(routedText, cts.Token, speak);
                    }
                    else if (intent.Kind is IntentKind.SetTdp or IntentKind.SetProfile)
                    {
                        string label = intent.Kind == IntentKind.SetTdp ? $"Set power to {intent.Number ?? 15} W" : $"Set performance profile to {intent.Mode ?? "balanced"}";
                        reply = RequestApproval(label, t => ExecuteIntentAsync(intent, t));
                    }
                    else reply = await ExecuteIntentAsync(intent, cts.Token);
                }
            }
            if (cts.IsCancellationRequested || !CommandExecutionGuard.EnsureAuthorized())
            {
                IntelligenceState.Shared.SetState(IntelligenceVisualState.Interrupted, "Stopped");
                return reply;
            }
            if (speak && IntelligenceSettings.SpokenResponses && reply.Text.Length > 0)
                await SpeakReplyAsync(reply.Text, cts.Token);
            else
                IntelligenceState.Shared.SetState(reply.Verified ? IntelligenceVisualState.Success : IntelligenceVisualState.Idle, reply.Verified ? "Done" : "Ready");
            return reply;
        }
        catch (OperationCanceledException)
        {
            IntelligenceState.Shared.SetState(IntelligenceVisualState.Interrupted, "Stopped");
            return Add("assistant", "Stopped.", verified: false);
        }
        catch (Exception ex)
        {
            IntelligenceState.Shared.SetState(IntelligenceVisualState.Attention, "Action failed");
            return Add("assistant", "I could not complete that request: " + ex.Message, verified: false);
        }
        finally
        {
            IsBusy = false;
            lock (gate) { if (ReferenceEquals(currentCts, cts)) currentCts = null; }
            cts.Dispose();
            Changed?.Invoke();
        }
    }

    private async Task<ChatMessage> ExecuteIntentAsync(Intent intent, CancellationToken token)
    {
        token.ThrowIfCancellationRequested();
        if (!CommandExecutionGuard.EnsureAuthorized())
            return Add("assistant", "That command was cancelled because its wake activation ended.", "cancelled", false);
        var host = Host!;
        IntelligenceState.Shared.SetState(IntelligenceVisualState.Executing, "Executing");
        StatusChanged?.Invoke("Executing");
        ActionResult result;
        switch (intent.Kind)
        {
            case IntentKind.Optimize:
            {
                var plan = OptimizationPlanner.Plan(intent.Game ?? host.SelectedGame ?? "this game", intent.Fps, intent.Hours, intent.Graphics ?? "balanced");
                PendingPlan = plan;
                IntelligenceState.Shared.SetState(IntelligenceVisualState.Attention, "Approval required");
                var text = plan.Summary + (plan.Conflicts.Length > 0 ? " Conflicts: " + string.Join(" ", plan.Conflicts) : "") + " Approve this plan to apply it.";
                return Add("assistant", text, "optimize_game", false);
            }
            case IntentKind.Atmosphere:
                result = await host.NavigateAsync("atmosphere/" + intent.Topic, token);
                break;
            case IntentKind.Navigate:
                result = await host.NavigateAsync(intent.Destination ?? "library", token);
                break;
            case IntentKind.LaunchGame:
                result = await host.LaunchGameAsync(intent.Game ?? host.SelectedGame ?? "", token);
                if (!string.IsNullOrWhiteSpace(result.Detail) && result.Detail!.StartsWith("confirm:", StringComparison.OrdinalIgnoreCase))
                {
                    pendingGameConfirmation = result.Detail["confirm:".Length..];
                    IntelligenceState.Shared.SetState(IntelligenceVisualState.Attention, "Confirm game");
                    return Add("assistant", result.Message, "launch_game", false);
                }
                break;
            case IntentKind.SetTdp:
                result = await host.SetTdpAsync(intent.Number ?? 15, token);
                break;
            case IntentKind.SetProfile:
                result = await host.SetProfileAsync(intent.Mode ?? "balanced", token);
                break;
            case IntentKind.SetBrightness:
                result = await host.SetBrightnessAsync(intent.Number ?? 50, token);
                break;
            case IntentKind.SetControllerMode:
                result = await host.SetControllerModeAsync(intent.Mode ?? "auto", token);
                break;
            case IntentKind.SetRefreshRate:
                result = await host.SetRefreshRateAsync(intent.Number ?? 60, token);
                break;
            case IntentKind.Clarify:
                return Add("assistant", "I haven't changed anything. What would you like me to do?", "clarify", false);
            case IntentKind.LocalTime:
                result = new ActionResult(true, $"It's {DateTime.Now:t}.", true, "local_time");
                break;
            case IntentKind.Telemetry:
                result = new ActionResult(true, host.TelemetrySummary(), true, "telemetry");
                break;
            case IntentKind.ImportTrailer:
                result = await host.ImportTrailerAsync(intent.Game ?? host.SelectedGame ?? "", intent.Source ?? "auto", token);
                break;
            case IntentKind.Diagnostics:
                result = await host.RunDiagnosticsAsync(intent.Topic ?? intent.Text, token);
                break;
            case IntentKind.Undo:
                result = await host.UndoAsync(token);
                break;
            case IntentKind.Remember:
                result = SaveCurrentProfile();
                break;
            case IntentKind.Greeting:
                return Add("assistant", "Hey! Axiom Intelligence here. What are we playing or tweaking?", verified: false);
            default:
                return AnswerHelp(intent);
        }
        if (result.Success && result.Verified) IntelligenceState.Shared.PulseSuccess("Done");
        else IntelligenceState.Shared.SetState(result.Success ? IntelligenceVisualState.Idle : IntelligenceVisualState.Attention, result.Success ? "Done" : "Needs attention");
        return Add("assistant", result.Message, intent.Kind.ToString(), result.Verified);
    }

    private ChatMessage AnswerHelp(Intent intent)
    {
        string query = intent.Topic ?? intent.Text;
        if (intent.Destination == "current" || query.Contains("this screen") || query.Contains("this interface") || query.Contains("this button"))
        {
            string hub = Host?.HubName ?? "WinXotic";
            return Add("assistant", $"You are in {hub}. Use the navigation rail or tabs to change pages. Ask me to open a page, or say 'take me to' and a feature name. For a specific button, focus it and ask again, or tell me its label.", verified: false);
        }
        var entries = ApplicationKnowledge.Search(query, 2);
        if (entries.Count == 0)
            return Add("assistant", "I can help with TDP, performance profiles, display, controller modes, streaming, the game library, trailers, diagnostics and startup. Tell me what you want to do, or ask me to take you to a page.", verified: false);
        var entry = entries[0];
        string steps = entry.Steps.Length > 0 ? " Steps: " + string.Join(" ", entry.Steps) : "";
        return Add("assistant", $"{entry.Title}: {entry.Description}{steps}", "help", false);
    }

    private async Task<ChatMessage> AskLlmAsync(string text, CancellationToken token, bool speak)
    {
        var host = Host!;
        ChatMessage[] recent;
        lock (History) recent = ConversationOnly || IntelligenceSettings.MemoryEnabled ? History.TakeLast(6).ToArray() : [];
        var context = new StringBuilder(AxiomPersonalities.Compose(text, IntelligenceSettings.Personality, recent)).AppendLine();
        foreach (var entry in ApplicationKnowledge.Search(text, 2))
            context.AppendLine($"{entry.Title}: {entry.Description}");
        if (IntelligenceSettings.MemoryEnabled)
        {
            var terms = string.Join(" ", System.Text.RegularExpressions.Regex.Matches(text.ToLowerInvariant(), @"[\p{L}\d]{4,}")
                .Select(m => m.Value).Where(w => w is not ("what" or "which" or "tell" or "about" or "that" or "have" or "with")));
            var saved = Memory.All().Where(e => e.Enabled && e.Category != "alias").OrderByDescending(e => e.Updated).ToArray();
            var relevant = terms.Length == 0 ? Array.Empty<MemoryEntry>() : Memory.Search(terms, 4).ToArray();
            foreach (var fact in saved.Where(e => e.Scope is "profile:name" or "profile:project" or "profile:joke" or "profile:role" || e.Category == "name").Take(4)
                .Concat(relevant).Where(e => e.Category != "alias" && !AxiomMemoryStore.Sensitive(e.Text)).DistinctBy(e => e.Id).Take(6))
                context.AppendLine($"{(fact.Confidence >= 0.9 ? "Saved fact" : "Unconfirmed, ask before relying")} [{fact.Category}]: {fact.Text[..Math.Min(220, fact.Text.Length)]}");
        }
        if (IntelligenceSettings.MemoryEnabled && text.Contains("routine", StringComparison.OrdinalIgnoreCase)) context.AppendLine(Routines.Describe());
        context.AppendLine($"Local time {DateTime.Now:t}.");
        if (System.Text.RegularExpressions.Regex.IsMatch(text, @"(?i)\b(weather|atmosphere|rain|sunny|snow)\b"))
        {
            var scene = Atmosphere.Read();
            context.AppendLine($"Dashboard mode {(scene.Enabled ? scene.Name : "off")}. Manual visuals do not establish real conditions.");
        }
        context.Append(ConversationContext()).AppendLine($"Hub: {host.HubName}.");
        if (IntelligenceSettings.GamingContext)
            context.AppendLine($"Selected game: {host.SelectedGame ?? "none"}.");
        if (System.Text.RegularExpressions.Regex.IsMatch(text, @"(?i)\b(fps|tdp|power|temperature|battery|watts|telemetry|profile|charging)\b"))
            context.AppendLine(host.TelemetrySummary());
        if (recent.Any(m => m.Role == "assistant" && m.Text.TrimEnd().EndsWith('?')) &&
            !System.Text.RegularExpressions.Regex.IsMatch(text, @"(?i)\b(ask me|quiz me|interview me|question for me)\b"))
            context.AppendLine("For this turn, answer directly in one declarative sentence. Omit any follow-up question, invitation or sign-off.");
        string system = context.ToString();
        var inference = System.Diagnostics.Stopwatch.StartNew();
        string? reply = null;
        if (speak && !Llm.Suspend) _ = NeuralVoiceService.PrepareLocalAsync(token);
        try { reply = await Llm.AskAsync(system, text, token); }
        catch (OperationCanceledException) { throw; }
        catch (Exception ex) { Logger.WriteLine("Local model request failed: " + ex.GetType().Name); }
        Logger.WriteLine($"Local response completed in {inference.ElapsedMilliseconds} ms, context length {system.Length}");
        if (!string.IsNullOrWhiteSpace(reply))
        {
            reply = reply.Replace("<|im_end|>", "").Trim();
            return Add("assistant", reply, "local model", false);
        }
        token.ThrowIfCancellationRequested();
        var entries = ApplicationKnowledge.Search(text, 1);
        if (entries.Count > 0)
        {
            var e = entries[0];
            return Add("assistant", $"From WinXotic help: {e.Description} {(e.Steps.Length > 0 ? "Steps: " + string.Join(" ", e.Steps) : "")}", "knowledge", false);
        }
        return Add("assistant", "The local model did not answer. I can still help with WinXotic commands.", verified: false);
    }

    private string ConversationContext()
    {
        List<ChatMessage> copy;
        if (!ConversationOnly && !IntelligenceSettings.MemoryEnabled) return "";
        lock (History) copy = History.TakeLast(9).ToList();
        int boundary = copy.FindLastIndex(m => m.Action == "memory");
        if (boundary >= 0) copy.RemoveRange(0, boundary + 1);
        // Drop the current user message at the end; it is passed separately.
        if (copy.Count > 0 && string.Equals(copy[^1].Role, "user", StringComparison.OrdinalIgnoreCase)) copy.RemoveAt(copy.Count - 1);
        if (copy.Count == 0) return "";
        var sb = new StringBuilder("Recent conversation (oldest first):\n");
        foreach (var message in copy.TakeLast(6))
        {
            string who = string.Equals(message.Role, "user", StringComparison.OrdinalIgnoreCase) ? "User" : "Axiom";
            string line = message.Text.Replace("\n", " ");
            if (line.Length > 180) line = line[..180];
            sb.Append(who).Append(": ").Append(line).Append('\n');
        }
        return sb.ToString();
    }

    private async Task<bool> SpeakReplyAsync(string text, CancellationToken token)
    {
        if (!IntelligenceSettings.SpokenResponses) return false;
        string spoken = SpeechTextPreparer.Prepare(text);
        if (string.IsNullOrWhiteSpace(spoken)) return false;
        lastSpokenText = spoken;
        lastSpokenAt = Environment.TickCount64;
        // Acoustic echo control: drop any partial keyword decode before playback and reset
        // both local decoders afterwards so Axiom's own voice can never finish a wake phrase.
        try { wakeEngine.Reset(); priorityEngine.Reset(); } catch { }
        if (microphoneSessionActive) SetConversation(ConversationState.Thinking, "Preparing voice");

        // User speech during playback can interrupt Axiom. The segmenter uses a higher
        // threshold and a short guard after playback starts so echo is less likely to trigger.
        bargeInCalibrating = microphoneSessionActive;
        var result = await Speech.SpeakAsync(spoken, token);
        try { wakeEngine.Reset(); priorityEngine.Reset(); } catch { }
        if (!result.Played && result.Error != null && !token.IsCancellationRequested)
        {
            Logger.WriteLine("Speech reply failed: " + result.Error);
            IntelligenceState.Shared.SetState(IntelligenceVisualState.Idle, "Speech unavailable");
        }
        // A typed Ask (or a wake acknowledgement) does not go through ProcessUtterance's
        // finally block. Clear the Speaking conversation label as soon as playback ends so
        // the panel returns to Listening/Standby instead of showing a stale Speaking state.
        // Never override an interruption or a new wake word that happened during playback.
        if (microphoneSessionActive && Volatile.Read(ref processing) == 0 && !token.IsCancellationRequested && !wakeLatched)
        {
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
        return result.Played;
    }

    public async Task<ChatMessage?> ApprovePendingAsync(bool speak = true, CancellationToken token = default)
    {
        if (AxiomBridge.RemoteActive)
        {
            await Task.Run(() => AxiomBridge.Send("approve", timeoutMs: 120000), token).ConfigureAwait(false);
            return null;
        }
        var plan = PendingPlan;
        if (plan == null || Host == null) return null;
        PendingPlan = null;
        IntelligenceState.Shared.SetState(IntelligenceVisualState.Executing, "Applying plan");
        var result = await Host.ApplyOptimizationAsync(plan, token);
        if (result.Success)
        {
            SaveLearnedProfile(plan, result.Message);
            IntelligenceState.Shared.PulseSuccess("Plan applied");
        }
        else IntelligenceState.Shared.SetState(IntelligenceVisualState.Attention, "Plan not applied");
        var reply = Add("assistant", result.Message, "apply_optimization", result.Verified);
        if (speak && IntelligenceSettings.SpokenResponses) await SpeakReplyAsync(reply.Text, token);
        return reply;
    }

    public ChatMessage CancelPending()
    {
        if (AxiomBridge.RemoteActive)
        {
            AxiomBridge.Send("cancel_pending");
            return new ChatMessage("assistant", "Plan cancelled. No settings were changed.", DateTimeOffset.Now);
        }
        PendingPlan = null;
        IntelligenceState.Shared.SetState(IntelligenceVisualState.Idle, "Cancelled");
        return Add("assistant", "Plan cancelled. No settings were changed.", verified: false);
    }

    public void PriorityInterrupt(string reason) => ApplyPriorityInterruption(reason);

    public void Stop()
    {
        Interlocked.Increment(ref pushGeneration);
        if (AxiomBridge.RemoteActive)
        {
            CancelPushToTalk();
            AxiomBridge.Send("priority_stop");
            return;
        }
        pendingGameConfirmation = null;
        CommandExecutionGuard.Invalidate();
        CancelActiveTurn();
        activeActivation = null;
        CancelCurrent();
        Speech.Stop();
        if (!microphoneSessionActive && Microphone.IsCapturing)
        {
            // Never block closing the Axiom window on audio driver shutdown.
            _ = Task.Run(() =>
            {
                try
                {
                    string? path = Microphone.Stop(false);
                    if (path != null) try { File.Delete(path); } catch { }
                }
                catch { }
            });
        }
        IntelligenceState.Shared.ResetAudio();
        IntelligenceState.Shared.SetState(IntelligenceVisualState.Interrupted, "Stopped");
        if (microphoneSessionActive)
        {
            conversationActive = false;
            wakeLatched = false;
            segmenter?.Reset();
            SetConversation(ConversationState.Interrupted, "Stopped");
            runtime = RuntimeState.INTERRUPTED;
            _ = Task.Delay(250).ContinueWith(_ =>
            {
                if (!microphoneSessionActive || wakeLatched) return;
                if (IntelligenceState.Shared.State == IntelligenceVisualState.Interrupted)
                {
                    SetConversation(ConversationState.Standby, "Say Hey Axiom");
                    IntelligenceState.Shared.SetState(IntelligenceVisualState.Idle, "Standby");
                }
            });
        }
    }

    private void CancelCurrent()
    {
        lock (gate) { try { currentCts?.Cancel(); } catch { } }
    }

    private int pushGeneration;

    private void CancelPushToTalk()
    {
        Interlocked.Increment(ref pushGeneration);
        if (!microphoneSessionActive && Microphone.IsCapturing) Microphone.Stop(false);
    }

    internal static bool PushToTalkAllowed => IntelligenceSettings.Enabled &&
        IntelligenceSettings.VoiceCommands && IntelligenceSettings.MicrophoneEnabled &&
        !IntelligenceSettings.HandsFree;

    public bool StartPushToTalk()
    {
        return StartPushToTalkAsync().GetAwaiter().GetResult();
    }

    // Microphone initialization can touch audio drivers; keep it off the UI thread.
    public async Task<bool> StartPushToTalkAsync(CancellationToken token = default)
    {
        Initialize();
        int generation = Volatile.Read(ref pushGeneration);
        bool Current() => generation == Volatile.Read(ref pushGeneration) && PushToTalkAllowed &&
            !microphoneSessionActive && !remoteListening;
        if (!Current()) return false;
        Speech.Stop();
        try
        {
            await Task.Run(() =>
            {
                if (Current()) Microphone.Start(recordToFile: true);
            }, token).ConfigureAwait(false);
            if (!Current() || !Microphone.IsCapturing)
            {
                if (!microphoneSessionActive) Microphone.Stop(false);
                return false;
            }
            IntelligenceState.Shared.SetState(IntelligenceVisualState.Listening, "Listening");
            StatusChanged?.Invoke("Listening");
            return true;
        }
        catch (Exception ex)
        {
            IntelligenceState.Shared.SetState(IntelligenceVisualState.Attention, "Microphone unavailable");
            StatusChanged?.Invoke("Microphone unavailable: " + ex.Message);
            return false;
        }
    }

    public async Task<ChatMessage?> StopPushToTalkAsync(bool speak = true, CancellationToken token = default)
    {
        int generation = Volatile.Read(ref pushGeneration);
        if (!PushToTalkAllowed || microphoneSessionActive || !Microphone.IsCapturing) return null;
        string? path = Microphone.Stop(keepRecording: true);
        IntelligenceState.Shared.ResetAudio();
        IntelligenceState.Shared.SetState(IntelligenceVisualState.Thinking, "Recognizing speech");
        if (path == null) return null;
        RecognitionResult recognition;
        try { recognition = await Task.Run(() => SpeechService.RecognizeFile(path), token); }
        finally { try { File.Delete(path); } catch { } }
        if (!recognition.Success || string.IsNullOrWhiteSpace(recognition.Text))
        {
            IntelligenceState.Shared.SetState(IntelligenceVisualState.Attention, "Speech not recognized");
            return Add("assistant", recognition.Error ?? "I did not catch that. Try again, or type your request.", "voice", false);
        }
        if (!PushToTalkAllowed || generation != Volatile.Read(ref pushGeneration)) return null;
        return await AskAsync(recognition.Text, speak, token);
    }

    public async Task<bool> LoadModelAsync(CancellationToken token = default)
    {
        if (AxiomBridge.RemoteActive)
        {
            return await Task.Run(() => AxiomBridge.Send("load_model", timeoutMs: 120000), token).ConfigureAwait(false);
        }
        Initialize();
        IntelligenceState.Shared.SetState(IntelligenceVisualState.Thinking, "Loading local model");
        bool ok = await Llm.LoadAsync(token).ConfigureAwait(false);
        IntelligenceState.Shared.SetState(ok ? IntelligenceVisualState.Idle : IntelligenceVisualState.Attention, ok ? "Model ready" : "Model unavailable");
        Changed?.Invoke();
        return ok;
    }

    public void UnloadModel()
    {
        if (AxiomBridge.RemoteActive) { AxiomBridge.Send("unload_model"); return; }
        Llm.Unload();
        Changed?.Invoke();
    }

    // Direct responses and the agent heartbeat can deliver the same record
    // in either order. The original timestamp distinguishes repeated replies.
    private bool AcceptRemoteMessage(ChatMessage message)
    {
        lock (History)
        {
            if (History.Contains(message)) return false;
            History.Add(message);
            if (History.Count > 200) History.RemoveRange(0, History.Count - 200);
            MessageSeq++;
            LastMessage = message;
        }
        MessageAdded?.Invoke(message);
        return true;
    }

    internal static string DescribeChat(string status, bool available)
        => status == "Not loaded" ? (available ? "Standby (loads on demand)" : "Model file missing") : status;

    internal string ChatStatus
    {
        get
        {
            if (!AxiomBridge.RemoteActive) return DescribeChat(Llm.Status, File.Exists(Llm.ModelPath));
            var agent = AxiomBridge.LatestSnapshot;
            if (agent == null) return "Checking agent…";
            return DescribeChat(agent.LlmStatus, agent.LlmAvailable ?? File.Exists(Llm.ModelPath));
        }
    }

    public string StatusSummary()
    {
        var s = IntelligenceState.Shared;
        return $"State: {s.State}. Chat: {ChatStatus}. Voice: {(IntelligenceSettings.VoiceCommands ? "on" : "off")}. Speech: {(IntelligenceSettings.SpokenResponses ? "on" : "off")}. Hub: {Host?.HubName ?? "none"}.";
    }

    public long MessageSeq { get; private set; }
    public ChatMessage? LastMessage { get; private set; }
    // Exposed for the remote snapshot mirror (agent process state -> WinXotic interface).

    public ChatMessage Add(string role, string text, string? action = null, bool verified = false)
    {
        var message = new ChatMessage(role, text, DateTimeOffset.Now, action, verified);
        lock (History)
        {
            if (IntelligenceSettings.HistoryDays > 0) History.RemoveAll(m => !Retained(m));
            History.Add(message);
            if (History.Count > 200) History.RemoveRange(0, History.Count - 200);
            MessageSeq++;
            LastMessage = message;
        }
        SaveHistory();
        MessageAdded?.Invoke(message);
        Changed?.Invoke();
        return message;
    }

    private ActionResult SaveCurrentProfile()
    {
        var host = Host;
        if (host == null) return new ActionResult(false, "No host is attached.", false);
        var plan = new OptimizationPlan(host.SelectedGame ?? "current game", null, null, "current", 0, null, null, "", [], false);
        SaveLearnedProfile(plan, "Saved by user request. " + host.TelemetrySummary());
        return new ActionResult(true, "Saved the current configuration as a learned profile for " + (host.SelectedGame ?? "this game") + ".", true);
    }

    private void SaveLearnedProfile(OptimizationPlan plan, string result)
    {
        var profile = new LearnedProfile(plan.Game, Environment.MachineName, OptimizationPlanner.Battery().Source,
            plan.RecommendedTdpWatts, plan.ProfileMode, plan.Graphics, plan.TargetFps, plan.BatteryHours, result, DateTimeOffset.Now);
        lock (Profiles)
        {
            Profiles.RemoveAll(p => string.Equals(p.Game, profile.Game, StringComparison.OrdinalIgnoreCase) && p.Device == profile.Device);
            Profiles.Add(profile);
            if (Profiles.Count > 100) Profiles.RemoveRange(0, Profiles.Count - 100);
        }
        SaveProfiles();
    }

    public void DeleteProfile(string game)
    {
        lock (Profiles) Profiles.RemoveAll(p => string.Equals(p.Game, game, StringComparison.OrdinalIgnoreCase));
        SaveProfiles();
        Changed?.Invoke();
    }

    public void ClearProfiles()
    {
        lock (Profiles) Profiles.Clear();
        SaveProfiles();
        Changed?.Invoke();
    }

    public void ClearHistory()
    {
        lock (History) History.Clear();
        SaveHistory();
        Changed?.Invoke();
    }

    private static bool Retained(ChatMessage message) => IntelligenceSettings.HistoryDays == 0 ||
        message.Time >= DateTimeOffset.UtcNow.AddDays(-IntelligenceSettings.HistoryDays);

    private void LoadHistory()
    {
        try
        {
            bool legacy = !File.Exists(HistoryPath);
            if (legacy && !File.Exists(LegacyHistory)) return;
            var items = JsonSerializer.Deserialize<List<ChatMessage>>(legacy ? File.ReadAllBytes(LegacyHistory) : AxiomDpapi.Unprotect(File.ReadAllBytes(HistoryPath)), JsonOptions);
            if (items == null) return;
            lock (History) { History.Clear(); History.AddRange(items.Where(Retained).TakeLast(200)); }
            if (legacy || items.Count > History.Count) SaveHistory();
        }
        catch (Exception ex) { historyUnreadable = true; Logger.WriteLine("History read failed " + ex.GetType().Name); }
    }

    private void SaveHistory()
    {
        if (ConversationOnly || historyUnreadable) return;
        lock (historyIo)
        try
        {
            List<ChatMessage> copy;
            lock (History) copy = History.Where(m => Retained(m) && !AxiomMemoryStore.Sensitive(m.Text)).TakeLast(200).ToList();
            string temp = HistoryPath + "." + Guid.NewGuid().ToString("N");
            File.WriteAllBytes(temp, AxiomDpapi.Protect(JsonSerializer.SerializeToUtf8Bytes(copy, JsonOptions)));
            File.Move(temp, HistoryPath, true);
            if (File.Exists(LegacyHistory)) File.Delete(LegacyHistory);
        }
        catch (Exception ex) { Logger.WriteLine("History save failed " + ex.GetType().Name); }
    }

    private void LoadProfiles()
    {
        try
        {
            if (!File.Exists(ProfilesPath)) return;
            var items = JsonSerializer.Deserialize<List<LearnedProfile>>(File.ReadAllText(ProfilesPath), JsonOptions);
            if (items == null) return;
            lock (Profiles) { Profiles.Clear(); Profiles.AddRange(items.TakeLast(100)); }
        }
        catch { }
    }

    private void SaveProfiles()
    {
        try
        {
            List<LearnedProfile> copy;
            lock (Profiles) copy = Profiles.TakeLast(100).ToList();
            File.WriteAllText(ProfilesPath, JsonSerializer.Serialize(copy, JsonOptions));
        }
        catch { }
    }

    private void OnPlaybackStarted()
    {
        // Active voice turns already receive the visual state event. Typed replies also need the microphone guard.
        if (microphoneSessionActive && Volatile.Read(ref processing) == 0) SetConversation(ConversationState.Speaking, "Speaking");
    }

    public void Dispose()
    {
        IntelligenceState.Shared.Changed -= OnVisualStateChanged;
        Speech.SpeakingStarted -= OnPlaybackStarted;
        ShutdownConversation();
        Stop();
        Microphone.Dispose();
        Speech.Dispose();
        Llm.Dispose();
    }
}
