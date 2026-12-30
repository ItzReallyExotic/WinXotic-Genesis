using GHelper.Intelligence;

namespace GHelper;

// WinXotic-side named-pipe server for the independent Axiom agent. Hardware and interface
// actions that need the live WinXotic services are executed here, in the only process that
// owns those controls, and the verified result is returned to the agent.
public partial class SettingsForm
{
    private CancellationTokenSource? axiomHostCts;

    internal void StartAxiomHostPipe()
    {
        lock (this)
        {
            if (axiomHostCts != null) return;
            axiomHostCts = new CancellationTokenSource();
            AxiomIpc.StartServer<AxiomHostRequest, AxiomHostResponse>(AxiomIpc.HostPipe, HandleAxiomHostRequest, axiomHostCts.Token);
        }
        Logger.WriteLine("Axiom host pipe ready");
    }

    private AxiomHostResponse HandleAxiomHostRequest(AxiomHostRequest request)
    {
        if (request.Op is "set_tdp" or "set_brightness" or "set_refresh_rate" && request.N == null ||
            request.Op is "set_profile" or "set_controller_mode" && string.IsNullOrWhiteSpace(request.A))
            return new AxiomHostResponse(false, Message: "Missing control value.", Error: "missing_value");
        try
        {
            var token = CancellationToken.None;
            switch (request.Op)
            {
                case "telemetry":
                {
                    string summary = "";
                    RunOnUi(() => summary = TelemetrySummary());
                    return new AxiomHostResponse(true, Text: summary, Success: true, Verified: true);
                }
                case "navigate":
                    return FromResult(NavigateAsync(request.A ?? "home", token).GetAwaiter().GetResult());
                case "launch_game":
                    return FromResult(LaunchGameAsync(request.A ?? "", token).GetAwaiter().GetResult());
                case "suggest_game":
                {
                    var suggestion = SuggestGameAsync(request.A ?? "", token).GetAwaiter().GetResult();
                    return suggestion == null
                        ? new AxiomHostResponse(true, Success: false)
                        : new AxiomHostResponse(true, Message: suggestion.Message, Success: true, Confident: suggestion.Confident, ConfirmGame: suggestion.ConfirmGame);
                }
                case "set_tdp":
                    return FromResult(SetTdpAsync(request.N ?? 15, token).GetAwaiter().GetResult());
                case "set_profile":
                    return FromResult(SetProfileAsync(request.A ?? "balanced", token).GetAwaiter().GetResult());
                case "set_brightness":
                    return FromResult(SetBrightnessAsync(request.N ?? 50, token).GetAwaiter().GetResult());
                case "set_controller_mode":
                    return FromResult(SetControllerModeAsync(request.A ?? "auto", token).GetAwaiter().GetResult());
                case "set_refresh_rate":
                    return FromResult(SetRefreshRateAsync(request.N ?? 60, token).GetAwaiter().GetResult());
                case "import_trailer":
                    return FromResult(ImportTrailerAsync(request.A ?? "", request.B ?? "auto", token).GetAwaiter().GetResult());
                case "diagnostics":
                    return FromResult(RunDiagnosticsAsync(request.A ?? "", token).GetAwaiter().GetResult());
                case "apply_optimization":
                    if (request.Plan == null) return new AxiomHostResponse(false, Message: "No optimization plan was supplied.", Success: false);
                    return FromResult(ApplyOptimizationAsync(request.Plan, token).GetAwaiter().GetResult());
                case "undo":
                    return FromResult(UndoAsync(token).GetAwaiter().GetResult());
                default:
                    return new AxiomHostResponse(false, Message: "Unknown WinXotic control: " + request.Op, Success: false, Error: "unknown_control");
            }
        }
        catch (Exception ex)
        {
            Logger.WriteLine($"Axiom host control '{request.Op}' failed: {ex.Message}");
            return new AxiomHostResponse(false, Message: "WinXotic could not complete that control: " + ex.Message, Success: false, Error: ex.Message);
        }
    }

    private static AxiomHostResponse FromResult(ActionResult result) =>
        new(true, result.Message, result.Success, result.Verified, result.Detail);
}
