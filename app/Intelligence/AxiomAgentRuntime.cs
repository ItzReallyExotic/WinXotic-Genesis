using System.Text.Json;
using System.Windows.Forms;

namespace GHelper.Intelligence;

// Independent per-user Axiom background engine. Runs headless as
// `WinXoticGenesis.exe axiom-agent` in its own process with its own single-instance mutex, so
// wake-word listening, speech, local models and game launching remain active when every
// WinXotic interface - and even the tray process - is closed. The WinXotic interface mirrors
// its state and sends typed requests over the local named pipe.
public static class AxiomAgentRuntime
{
    private const string MutexName = @"Local\WinXotic.AxiomAgent.v1";
    // Static field keeps the single-instance mutex alive for the whole process lifetime. A
    // local variable can be finalized by the GC during the long message loop, which would
    // let a second agent start and open a duplicate microphone listener.
    private static Mutex? agentMutex;
    private static readonly long StartedTick = Environment.TickCount64;
    private static readonly object LifetimeGate = new();
    private static CancellationTokenSource? lifetime;

    public static bool IsRunning()
    {
        try
        {
            using var mutex = Mutex.OpenExisting(MutexName);
            return true;
        }
        catch { return false; }
    }

    public static int Run(string[] args)
    {
        Mutex mutex;
        bool created;
        try
        {
            mutex = new Mutex(true, MutexName, out created);
        }
        catch (AbandonedMutexException)
        {
            // The previous agent process died; this process now owns the mutex and recovers.
            created = true;
            mutex = new Mutex(true, MutexName);
        }
        agentMutex = mutex;
        if (!created)
        {
            Logger.WriteLine("Axiom agent: another background agent is already running; exiting");
            agentMutex = null;
            mutex.Dispose();
            return 0;
        }
        try
        {
            Logger.WriteLine($"Axiom agent: starting independent background engine (pid {Environment.ProcessId})");
            var service = IntelligenceService.Shared;
            service.AttachHost(new AxiomAgentHost());
            var cts = new CancellationTokenSource();
            lock (LifetimeGate) lifetime = cts;
            AxiomIpc.StartServer<AxiomAgentRequest, AxiomAgentResponse>(AxiomIpc.AgentPipe, request => Handle(request, service, cts), cts.Token);
            service.StartBackgroundHost();
            AppDomain.CurrentDomain.ProcessExit += (_, _) =>
            {
                try { Logger.WriteLine("Axiom agent: process exit"); } catch { }
            };
            Microsoft.Win32.SystemEvents.SessionEnding += (_, _) =>
            {
                try { Logger.WriteLine("Axiom agent: Windows session ending"); } catch { }
            };
            // Headless message loop: keeps SystemEvents (sleep/resume) and timers alive with
            // no window, no tray icon and no UI thread work.
            Application.Run(new ApplicationContext());
            try { service.ShutdownConversation(); } catch { }
            Logger.WriteLine("Axiom agent: stopped");
            return 0;
        }
        catch (Exception ex)
        {
            Logger.Capture("Axiom agent failed", ex);
            return 1;
        }
        finally
        {
            try { mutex.ReleaseMutex(); } catch { }
            try { mutex.Dispose(); } catch { }
            agentMutex = null;
        }
    }

    private static AxiomAgentSnapshot Snapshot(IntelligenceService service)
    {
        var visual = IntelligenceState.Shared;
        long seq;
        ChatMessage? last;
        lock (service.History)
        {
            seq = service.MessageSeq;
            last = service.LastMessage;
        }
        // Pending plan summary is read without disturbing the agent turn.
        string? planSummary = service.PendingPlan?.Summary;
        return new AxiomAgentSnapshot(
            Alive: true,
            ProcessId: Environment.ProcessId,
            Conversation: service.Conversation.ToString(),
            ConversationStatus: service.ConversationStatus,
            VisualState: visual.State.ToString(),
            VisualStatus: visual.Status,
            Level: visual.Level,
            Peak: visual.Peak,
            Low: visual.Low,
            Mid: visual.Mid,
            High: visual.High,
            Listening: service.IsListeningSession,
            ConversationActive: service.ActiveConversation,
            MicrophoneEnabled: service.MicrophoneEnabled,
            WakeWord: IntelligenceSettings.WakeWord,
            Suppressed: service.BackgroundHostSuppressed,
            WakeEngine: service.WakeEngineStatus,
            WakeEngineAvailable: service.WakeEngineAvailable,
            LastTranscript: service.LastTranscript,
            HasPendingPlan: planSummary != null,
            PendingPlanSummary: planSummary,
            HasPendingConfirmation: service.HasPendingConfirmation,
            MessageSeq: seq,
            LastMessage: last,
            LlmStatus: service.Llm.Status,
            UptimeMs: Environment.TickCount64 - StartedTick,
            Mode: "agent",
            Runtime: service.Runtime.ToString());
    }

    private static AxiomAgentResponse Handle(AxiomAgentRequest request, IntelligenceService service, CancellationTokenSource cts)
    {
        try
        {
            switch (request.Op)
            {
                case "status":
                    return new AxiomAgentResponse(true, Snapshot: Snapshot(service));
                case "ask":
                {
                    var reply = service.AskAsync(request.Text ?? "", request.Speak, CancellationToken.None).GetAwaiter().GetResult();
                    return new AxiomAgentResponse(true, Snapshot: Snapshot(service), Reply: reply);
                }
                case "set_mic":
                {
                    bool enable = request.Flag ?? !IntelligenceSettings.MicrophoneEnabled;
                    IntelligenceSettings.MicrophoneEnabled = enable;
                    service.SetMicrophoneEnabled(enable);
                    return new AxiomAgentResponse(true, Snapshot: Snapshot(service));
                }
                case "apply_settings":
                {
                    // The WinXotic interface writes settings to the shared config file. Reload
                    // before restarting so mute, wake-word, sensitivity and voice changes apply.
                    var backend = IntelligenceSettings.Backend;
                    var model = IntelligenceSettings.ModelChoice;
                    AppConfig.Reload();
                    if(backend != IntelligenceSettings.Backend || model != IntelligenceSettings.ModelChoice)
                        service.UnloadModel();
                    IntelligenceSettings.ApplyToState();
                    service.RestartConversation();
                    return new AxiomAgentResponse(true, Snapshot: Snapshot(service));
                }
                case "exit":
                    service.ExitBackgroundHost();
                    return new AxiomAgentResponse(true, Snapshot: Snapshot(service));
                case "resume":
                    service.ResumeBackgroundHost();
                    return new AxiomAgentResponse(true, Snapshot: Snapshot(service));
                case "restart":
                    service.RestartConversation();
                    return new AxiomAgentResponse(true, Snapshot: Snapshot(service));
                case "apply_background":
                    service.ApplyBackgroundSetting();
                    return new AxiomAgentResponse(true, Snapshot: Snapshot(service));
                case "stop":
                    service.Stop();
                    return new AxiomAgentResponse(true, Snapshot: Snapshot(service));
                case "gaming_priority":
                    service.GamePriority(request.Flag == true);
                    return new AxiomAgentResponse(true);
                case "game_start":
                    service.EndForGame();
                    return new AxiomAgentResponse(true);
                case "priority_stop":
                    service.PriorityInterrupt("remote stop");
                    return new AxiomAgentResponse(true, Snapshot: Snapshot(service));
                case "approve":
                    service.ApprovePendingAsync().GetAwaiter().GetResult();
                    return new AxiomAgentResponse(true, Snapshot: Snapshot(service));
                case "cancel_pending":
                    service.CancelPending();
                    return new AxiomAgentResponse(true, Snapshot: Snapshot(service));
                case "unload_model":
                    service.UnloadModel();
                    return new AxiomAgentResponse(true, Snapshot: Snapshot(service));
                case "load_model":
                    service.LoadModelAsync(CancellationToken.None).GetAwaiter().GetResult();
                    return new AxiomAgentResponse(true, Snapshot: Snapshot(service));
                case "shutdown":
                    Logger.WriteLine("Axiom agent: shutdown requested");
                    lock (LifetimeGate) cts.Cancel();
                    Application.Exit();
                    return new AxiomAgentResponse(true, Snapshot: Snapshot(service));
                default:
                    return new AxiomAgentResponse(false, "Unknown command: " + request.Op, Snapshot(service));
            }
        }
        catch (Exception ex)
        {
            Logger.WriteLine($"Axiom agent command '{request.Op}' failed: {ex.GetType().Name}");
            return new AxiomAgentResponse(false, ex.Message, Snapshot(service));
        }
    }
}
