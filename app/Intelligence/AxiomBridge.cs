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

    public static bool RemoteActive => remoteActive;
    public static int AgentProcessId => agentProcessId;

    public static AxiomAgentSnapshot? QueryStatus(int timeoutMs = 500) =>
        AxiomIpc.Request<AxiomAgentRequest, AxiomAgentResponse>(AxiomIpc.AgentPipe, new AxiomAgentRequest("status"), timeoutMs)?.Snapshot;

    public static bool Send(string op, string? text = null, bool? flag = null, int timeoutMs = 3000)
    {
        var response = AxiomIpc.Request<AxiomAgentRequest, AxiomAgentResponse>(AxiomIpc.AgentPipe, new AxiomAgentRequest(op, text, flag), timeoutMs);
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
            while (!token.IsCancellationRequested)
            {
                var snapshot = QueryStatus(600);
                bool fast = false;
                if (snapshot != null)
                {
                    failures = 0;
                    Apply(snapshot);
                    fast = snapshot.Conversation is "Listening" or "SpeechDetected" or "Transcribing" or "Thinking" or "Speaking" or "Initializing"
                        || snapshot.VisualState is "Speaking" or "Listening";
                }
                else if (remoteActive)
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
            restartFailures++;
            allow = restartFailures <= 5 && now - lastRestartTick > 3000;
            if (allow) lastRestartTick = now;
        }
        if (!allow)
        {
            Logger.WriteLine("Axiom agent heartbeat lost; restart paused after bounded retries");
            remoteActive = false;
            return;
        }
        Logger.WriteLine("Axiom agent heartbeat lost; restarting independent background agent");
        var snapshot = TryStartAgent();
        if (snapshot != null)
        {
            remoteActive = true;
            agentProcessId = snapshot.ProcessId;
            Apply(snapshot);
        }
        else
        {
            remoteActive = false;
        }
    }

    private static void Apply(AxiomAgentSnapshot snapshot)
    {
        ChatMessage? newMessage = null;
        if (snapshot.MessageSeq > lastMessageSeq && snapshot.LastMessage != null)
        {
            lastMessageSeq = snapshot.MessageSeq;
            newMessage = snapshot.LastMessage;
        }
        IntelligenceService.Shared.ApplyRemoteSnapshot(snapshot, newMessage);
    }
}
