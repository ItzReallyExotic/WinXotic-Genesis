using System.Diagnostics;

namespace GHelper.Intelligence;

// Host used inside the independent Axiom agent process. Game launching runs directly from the
// installed library; controls that need the live WinXotic hardware/UI services are forwarded
// to the WinXotic background host over the local named pipe. If WinXotic is not running, the
// agent starts the hidden background host on demand so voice actions still work.
public sealed class AxiomAgentHost : IIntelligenceHost
{
    private readonly object hostGate = new();
    private long lastHostStartTick;
    private volatile bool hostAvailable;

    public string HubName => "Background";
    public string? SelectedGame => null;
    public bool HostAvailable => hostAvailable;

    private AxiomHostResponse Forward(AxiomHostRequest request, int timeoutMs = 5000)
    {
        var response = AxiomIpc.Request<AxiomHostRequest, AxiomHostResponse>(AxiomIpc.HostPipe, request, timeoutMs, out bool attempted);
        if (response != null)
        {
            hostAvailable = true;
            return response;
        }
        // An unanswered command might already have run. Never replay it on a timeout.
        if (attempted) return new AxiomHostResponse(false, Message: "Check the control before trying again. The host did not confirm the action.", Error: "unconfirmed");
        if (EnsureBackgroundHost())
        {
            response = AxiomIpc.Request<AxiomHostRequest, AxiomHostResponse>(AxiomIpc.HostPipe, request, timeoutMs + 4000);
            if (response != null)
            {
                hostAvailable = true;
                return response;
            }
        }
        hostAvailable = false;
        return new AxiomHostResponse(false, Message: "WinXotic is not running, so that control is not available right now.", Success: false, Error: "WinXotic background host unavailable");
    }

    // Starts WinXoticGenesis.exe in its hidden startup mode. Bounded to one attempt every 15 s
    // so a missing host can never cause a spawn loop.
    public bool EnsureBackgroundHost()
    {
        long now = Environment.TickCount64;
        lock (hostGate)
        {
            if (hostAvailable) return true;
            if (now - lastHostStartTick < 15000) return false;
            lastHostStartTick = now;
            try
            {
                string? exe = Environment.ProcessPath;
                if (string.IsNullOrEmpty(exe) || !File.Exists(exe)) return false;
                Logger.WriteLine("Axiom agent: starting hidden WinXotic background host for hardware controls");
                Process.Start(new ProcessStartInfo(exe, "startup")
                {
                    UseShellExecute = false,
                    CreateNoWindow = true,
                    WorkingDirectory = AppContext.BaseDirectory
                });
            }
            catch (Exception ex)
            {
                Logger.WriteLine("Axiom agent: WinXotic background host start failed: " + ex.GetType().Name);
                return false;
            }
        }
        for (int i = 0; i < 60; i++)
        {
            Thread.Sleep(250);
            var probe = AxiomIpc.Request<AxiomHostRequest, AxiomHostResponse>(AxiomIpc.HostPipe, new AxiomHostRequest("telemetry"), 500);
            if (probe != null)
            {
                hostAvailable = true;
                Logger.WriteLine("Axiom agent: WinXotic background host is ready");
                return true;
            }
        }
        return false;
    }

    private Task<ActionResult> Act(AxiomHostRequest request, CancellationToken token) => Task.Run(() =>
    {
        token.ThrowIfCancellationRequested();
        // Execution layer check: a voice-originated action needs a live, unexpired activation.
        if (!CommandExecutionGuard.EnsureAuthorized())
            return new ActionResult(false, "That command was cancelled because its wake activation ended.", false, "cancelled");
        var response = Forward(request);
        return new ActionResult(response.Success, response.Message, response.Verified, response.Detail);
    }, token);

    public Task<ActionResult> NavigateAsync(string destination, CancellationToken token) =>
        Act(new AxiomHostRequest("navigate", A: destination), token);

    public Task<ActionResult> LaunchGameAsync(string game, CancellationToken token) =>
        AxiomGameLauncher.LaunchAsync(game, token);

    public Task<ActionResult> SetTdpAsync(int watts, CancellationToken token) =>
        Act(new AxiomHostRequest("set_tdp", N: watts), token);

    public Task<ActionResult> SetProfileAsync(string profile, CancellationToken token) =>
        Act(new AxiomHostRequest("set_profile", A: profile), token);

    public Task<ActionResult> SetBrightnessAsync(int percent, CancellationToken token) =>
        Act(new AxiomHostRequest("set_brightness", N: percent), token);

    public Task<ActionResult> SetControllerModeAsync(string mode, CancellationToken token) =>
        Act(new AxiomHostRequest("set_controller_mode", A: mode), token);

    public Task<ActionResult> SetRefreshRateAsync(int hz, CancellationToken token) =>
        Act(new AxiomHostRequest("set_refresh_rate", N: hz), token);

    public Task<ActionResult> ImportTrailerAsync(string game, string source, CancellationToken token) =>
        Act(new AxiomHostRequest("import_trailer", A: game, B: source), token);

    public Task<ActionResult> RunDiagnosticsAsync(string topic, CancellationToken token) =>
        Act(new AxiomHostRequest("diagnostics", A: topic), token);

    public Task<ActionResult> ApplyOptimizationAsync(OptimizationPlan plan, CancellationToken token) =>
        Act(new AxiomHostRequest("apply_optimization", Plan: plan), token);

    public Task<ActionResult> UndoAsync(CancellationToken token) =>
        Act(new AxiomHostRequest("undo"), token);

    public Task<GameSuggestion?> SuggestGameAsync(string text, CancellationToken token) =>
        AxiomGameLauncher.SuggestAsync(text, token);

    public string TelemetrySummary()
    {
        var response = Forward(new AxiomHostRequest("telemetry"), 1200);
        return response.Success && !string.IsNullOrWhiteSpace(response.Text)
            ? response.Text
            : "WinXotic is not running; live TDP, battery, profile and controller telemetry are unavailable right now.";
    }
}
