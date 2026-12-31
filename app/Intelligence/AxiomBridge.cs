using System.Diagnostics;

namespace GHelper.Intelligence;

// WinXotic-side client for the independent Axiom background agent. The agent owns the single
// microphone/wake-word pipeline. This bridge starts the agent if needed, mirrors its state
// into the local IntelligenceService so the panel/tray/icon match reality, forwards typed
// requests and controls, and restarts the agent with bounded retries if its heartbeat stops.
public static class AxiomBridge
{
    private static readonly object gate = new();
    private static volatile bool remoteActive;
    private static volatile bool started;
    private static CancellationTokenSource? pollCts;
    private static long lastMessageSeq;
    private static long lastRestartTick;
    private static long restartWindowStart;
    private static int restartFailures;
    private static int agentProcessId;
    private static AxiomAgentSnapshot? latestSnapshot;
    public static AxiomAgentSnapshot? LatestSnapshot => Volatile.Read(ref latestSnapshot);

    public static bool RemoteActive => remoteActive;
    public static int AgentProcessId => Volatile.Read(ref agentProcessId);

    internal static AxiomVoiceConsent ReadConsent() => new(
        IntelligenceSettings.Enabled, IntelligenceSettings.VoiceCommands,
        IntelligenceSettings.MicrophoneEnabled, IntelligenceSettings.WakeWord,
        IntelligenceSettings.HandsFree, IntelligenceSettings.BackgroundHost,
        IntelligenceSettings.SpokenResponses, IntelligenceSettings.SpeechVolume,
        IntelligenceSettings.SuspendDuringGame);

    public static AxiomAgentSnapshot? QueryStatus(int timeoutMs = 500) =>
        AxiomIpc.Request<AxiomAgentRequest, AxiomAgentResponse>(AxiomIpc.AgentPipe, new AxiomAgentRequest("status"), timeoutMs)?.Snapshot;

    public static bool Send(string op, string? text = null, bool? flag = null, int timeoutMs = 3000)
    {
        // The tray has already saved the mic choice. Older agents implement
        // set_mic by rewriting the complete config from their stale cache.
        if (op=="set_mic") op="apply_settings";
        var expected=op is "apply_settings" or "apply_background" or "sync_settings" ? ReadConsent() : null;
        var response = AxiomIpc.Request<AxiomAgentRequest, AxiomAgentResponse>(AxiomIpc.AgentPipe,
            new AxiomAgentRequest(op, text, flag, Expected:expected), timeoutMs);
        if ((op is "load_model" or "unload_model") && response?.Snapshot is { } status)
            Volatile.Write(ref latestSnapshot, status);
        return response?.Ok == true;
    }

    public static async Task<ChatMessage?> AskAsync(string text, bool speak, CancellationToken token)
    {
        var response = await Task.Run(() => AxiomIpc.Request<AxiomAgentRequest, AxiomAgentResponse>(
            AxiomIpc.AgentPipe, new AxiomAgentRequest("ask", text, null, speak), 180000)).WaitAsync(token).ConfigureAwait(false);
        return response?.Reply;
    }

    // Called once from StartBackgroundAxiom. Starts the host pipe server in this process,
    // then connects to the agent (starting it when needed). Falls back to the in-process host
    // only when the agent process cannot be started at all.
    public static void Start(SettingsForm host)
    {
        lock (gate)
        {
            if (started) return;
            started = true;
        }
        host.StartAxiomHostPipe();
        // Reserve the single microphone owner while startup is in flight.
        remoteActive=true;
        _ = Task.Run(ActivateOrFallback);
    }

    private static void ActivateOrFallback()
    {
        var snapshot = TryStartAgent();
        if (snapshot != null)
        {
            remoteActive = true;
            agentProcessId = snapshot.ProcessId;
            lastMessageSeq = snapshot.MessageSeq;
            Logger.WriteLine($"Axiom background agent connected (pid {snapshot.ProcessId}, utterance engine '{snapshot.WakeEngine}')");
            Apply(snapshot);
            StartPolling();
            return;
        }
        if (AxiomAgentRuntime.IsRunning())
        {
            Logger.WriteLine("Waiting for the existing Axiom agent to respond");
            StartPolling();
            return;
        }
        remoteActive=false;
        Logger.WriteLine("Axiom background agent unavailable; using the in-process background host");
        IntelligenceService.Shared.StartBackgroundHost();
    }

    // Starts the agent through its own scheduled task when it is registered. That gives the
    // agent its own Task Scheduler job so it does not die with the WinXotic tray process.
    private static bool RunAgentTask()
    {
        try
        {
            string sid = System.Security.Principal.WindowsIdentity.GetCurrent().User.Value;
            string task = "GHelperAgent_" + sid;
            var psi = new ProcessStartInfo("schtasks.exe", "/Run /TN \"" + task + "\"")
            {
                UseShellExecute = false,
                CreateNoWindow = true,
                RedirectStandardOutput = true,
                RedirectStandardError = true,
                WorkingDirectory = AppContext.BaseDirectory
            };
            using var process = Process.Start(psi);
            if (process == null) return false;
            if (!process.WaitForExit(5000)) return false;
            return process.HasExited && process.ExitCode == 0;
        }
        catch
        {
            return false;
        }
    }

    private static void SpawnAgentDirect()
    {
        string? exe = Environment.ProcessPath;
        if (string.IsNullOrEmpty(exe) || !File.Exists(exe)) return;
        Process.Start(new ProcessStartInfo(exe, "axiom-agent")
        {
            UseShellExecute = false,
            CreateNoWindow = true,
            WorkingDirectory = AppContext.BaseDirectory
        });
    }

    private static AxiomAgentSnapshot? TryStartAgent()
    {
        var snapshot = QueryStatus(300);
        if (snapshot != null) return snapshot;
        for (int attempt = 0; attempt < 2; attempt++)
        {
            // A busy existing process still owns the microphone. Keep polling
            // instead of launching duplicate agents or delaying recovery.
            if (AxiomAgentRuntime.IsRunning()) return null;
            try
            {
                bool startedByTask = attempt == 0 && RunAgentTask();
                if (!startedByTask)
                {
                    Logger.WriteLine("Starting independent Axiom background agent");
                    SpawnAgentDirect();
                }
            }
            catch (Exception ex)
            {
                Logger.WriteLine("Axiom agent start failed: " + ex.GetType().Name);
                return null;
            }
            for (int i = 0; i < 40; i++)
            {
                Thread.Sleep(200);
                snapshot = QueryStatus(300);
                if (snapshot != null) return snapshot;
            }
        }
        return null;
    }

    private static void StartPolling()
    {
        lock (gate)
        {
            try { pollCts?.Cancel(); } catch { }
            pollCts = new CancellationTokenSource();
        }
        var token = pollCts!.Token;
        _ = Task.Run(async () =>
        {
            int failures = 0;
            long nextAudioCheck=0, nextSettingsCheck=0;
            while (!token.IsCancellationRequested)
            {
                var snapshot = QueryStatus(600);
                bool fast = false;
                if (snapshot != null)
                {
                    failures = 0;
                    if(agentProcessId!=snapshot.ProcessId)nextAudioCheck=nextSettingsCheck=0;
                    Apply(snapshot);
                    // Compare permissions even when either side is muted. A
                    // previous tray may have exited between save and delivery.
                    if(Environment.TickCount64>=nextSettingsCheck)
                    {
                        nextSettingsCheck=Environment.TickCount64+5000;
                        var saved=ReadConsent();
                        if(snapshot.VoiceConsent is {} remote ? remote!=saved || snapshot.ConsentBlocked :
                            snapshot.MicrophoneEnabled!=saved.Microphone || snapshot.WakeWord!=saved.WakeWord)
                        {
                            AppConfig.Flush();
                            Send(snapshot.VoiceConsent==null?"apply_settings":"sync_settings",timeoutMs:1500);
                        }
                    }
                    // Independent reconciliation if the agent missed a device or profile change.
                    if(Environment.TickCount64>=nextAudioCheck && snapshot.MicrophoneEnabled &&
                       snapshot.WakeWord && !snapshot.Suppressed && ReadConsent().AllowsWake)
                    {
                        nextAudioCheck=Environment.TickCount64+12000;
                        try{
                            if(MicrophoneCapture.DesiredInput()!=snapshot.ActiveInput || !snapshot.Listening)
                                Send("check_audio",timeoutMs:1500);
                        }catch(Exception ex){Logger.WriteLine("Axiom route check: "+ex.GetType().Name);}
                    }
                    fast = snapshot.Conversation is "Listening" or "SpeechDetected" or "Transcribing" or "Thinking" or "Speaking" or "Initializing"
                        || snapshot.VisualState is "Speaking" or "Listening";
                }
                else
                {
                    failures++;
                    if (failures >= 4)
                    {
                        failures = 0;
                        HandleAgentLost();
                    }
                }
                try { await Task.Delay(fast ? 100 : 500, token).ConfigureAwait(false); }
                catch { break; }
            }
        });
    }

    private static void HandleAgentLost()
    {
        bool allow;
        lock (gate)
        {
            long now = Environment.TickCount64;
            if (now - restartWindowStart > 300000)
            {
                restartWindowStart = now;
                restartFailures = 0;
            }
            allow = restartFailures < 5 && (lastRestartTick==0 || now-lastRestartTick>=15000);
            if (allow) { lastRestartTick = now; restartFailures++; }
        }
        // An unresponsive agent may still own a live microphone. Never
        // transfer ownership to the tray merely because a pipe timed out.
        Volatile.Write(ref latestSnapshot,null);
        Volatile.Write(ref agentProcessId,0);
        if (!allow) return;
        Logger.WriteLine("Axiom agent heartbeat lost; restarting independent background agent");
        var snapshot = TryStartAgent();
        if (snapshot != null)
        {
            remoteActive = true;
            agentProcessId = snapshot.ProcessId;
            Apply(snapshot);
        }
    }

    private static void Apply(AxiomAgentSnapshot snapshot)
    {
        remoteActive=true;
        Volatile.Write(ref agentProcessId,snapshot.ProcessId);
        Volatile.Write(ref latestSnapshot,snapshot);
        ChatMessage? newMessage = null;
        // A restarted agent numbers its replies from zero again.
        if(snapshot.MessageSeq<lastMessageSeq)lastMessageSeq=0;
        if (snapshot.MessageSeq > lastMessageSeq && snapshot.LastMessage != null)
        {
            lastMessageSeq = snapshot.MessageSeq;
            newMessage = snapshot.LastMessage;
        }
        IntelligenceService.Shared.ApplyRemoteSnapshot(snapshot, newMessage);
    }
}
