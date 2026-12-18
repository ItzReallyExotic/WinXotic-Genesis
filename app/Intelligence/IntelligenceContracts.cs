namespace GHelper.Intelligence;

// Suggestion returned when speech does not look like a clear command but matches a library title.
public sealed record GameSuggestion(string? ConfirmGame, string Message, bool Confident);

public sealed record ActionResult(bool Success, string Message, bool Verified = false, string? Detail = null);
public sealed record ChatMessage(string Role, string Text, DateTimeOffset Time, string? Action = null, bool Verified = false);
public sealed record OptimizationPlan(string Game, int? TargetFps, double? BatteryHours, string Graphics, int RecommendedTdpWatts, int? ProfileMode, double? BatteryBudgetWatts, string Summary, string[] Conflicts, bool NeedsApproval = true);
public sealed record LearnedProfile(string Game, string Device, string PowerSource, int TdpWatts, int? ProfileMode, string Graphics, double? TargetFps, double? BatteryHours, string Result, DateTimeOffset Time);
public sealed record ActionDefinition(string Name, string Description, string[] Parameters, string Permission, string Verification);

public interface IIntelligenceHost
{
    string HubName { get; }
    string? SelectedGame { get; }
    Task<ActionResult> NavigateAsync(string destination, CancellationToken token);
    Task<ActionResult> LaunchGameAsync(string game, CancellationToken token);
    Task<ActionResult> SetTdpAsync(int watts, CancellationToken token);
    Task<ActionResult> SetProfileAsync(string profile, CancellationToken token);
    Task<ActionResult> SetBrightnessAsync(int percent, CancellationToken token);
    Task<ActionResult> SetControllerModeAsync(string mode, CancellationToken token);
    Task<ActionResult> SetRefreshRateAsync(int hz, CancellationToken token) => Task.FromResult(new ActionResult(false, "Refresh rate control is not available in this host.", false));
    Task<ActionResult> ImportTrailerAsync(string game, string source, CancellationToken token);
    Task<ActionResult> RunDiagnosticsAsync(string topic, CancellationToken token);
    Task<ActionResult> ApplyOptimizationAsync(OptimizationPlan plan, CancellationToken token);
    Task<ActionResult> UndoAsync(CancellationToken token);
    string TelemetrySummary();
    // Optional fuzzy game suggestion for unclear speech. Hosts may keep the default null.
    Task<GameSuggestion?> SuggestGameAsync(string text, CancellationToken token) => Task.FromResult<GameSuggestion?>(null);
}

public static class IntelligenceActions
{
    public static readonly ActionDefinition[] Definitions =
    [
        new("navigate", "Open a WinXotic destination.", ["destination"], "navigation", "Host confirms the destination is visible."),
        new("launch_game", "Launch an installed game from the library.", ["game"], "user-requested launch", "Host confirms a process started."),
        new("set_tdp", "Set the processor power limit in watts.", ["watts"], "hardware change", "Host reads back the configured limit."),
        new("set_profile", "Apply a performance profile.", ["profile"], "hardware change", "Host reads back the active profile."),
        new("set_brightness", "Set display brightness percent.", ["percent"], "hardware change", "Host reads back the brightness value."),
        new("set_controller_mode", "Switch controller mode.", ["mode"], "input change", "Host reads back the controller mode."),
        new("set_refresh_rate", "Set a supported display refresh rate in Hz.", ["hz"], "hardware change", "Host reads back the active refresh rate."),
        new("report_telemetry", "Report measured battery, TDP, profile and controller telemetry.", [], "read-only", "Host returns live measured readings."),
        new("import_trailer", "Import a Steam, YouTube or automatic trailer.", ["game", "source"], "library change", "Host validates the stored media file."),
        new("diagnostics", "Inspect telemetry, logs and application state.", ["topic"], "read-only", "Host returns measured readings and log findings."),
        new("optimize_game", "Plan a game optimization for FPS, graphics and battery targets.", ["game", "fps", "battery_hours", "graphics"], "approval required", "Plan is shown before any change."),
        new("undo", "Restore the previous configuration snapshot.", [], "rollback", "Host confirms restored values."),
        new("remember_settings", "Save the current verified configuration as a learned profile.", [], "local storage", "Profile is written to the local database."),
        new("atmosphere", "Control the optional Atmosphere Engine.", ["command"], "unsupported until installed", "Returns unavailable when the engine is absent.")
    ];
}
