using System.IO;
using GHelper.Intelligence;

internal sealed class FakeHost : IIntelligenceHost
{
    public string HubName => "Genesis Fullscreen";
    public string? SelectedGame => "Cyberpunk 2077";
    public int Tdp; public string? Profile; public int Brightness; public string? ControllerMode;
    public string? Navigated; public string? Launched; public string? TrailerGame; public string? TrailerSource;
    public string? DiagnosticsTopic; public bool UndoCalled; public bool Applied; public OptimizationPlan? AppliedPlan;
    public int Calls;

    public Task<ActionResult> NavigateAsync(string destination, CancellationToken token) { Calls++; Navigated = destination; return Task.FromResult(new ActionResult(true, $"Opened {destination}.", true)); }
    public Task<ActionResult> LaunchGameAsync(string game, CancellationToken token) { Calls++; Launched = game; return Task.FromResult(new ActionResult(true, $"Launched {game}.", true)); }
    public Task<ActionResult> SetTdpAsync(int watts, CancellationToken token) { Calls++; Tdp = watts; return Task.FromResult(new ActionResult(true, $"TDP set to {watts}W and read back.", true)); }
    public Task<ActionResult> SetProfileAsync(string profile, CancellationToken token) { Calls++; Profile = profile; return Task.FromResult(new ActionResult(true, $"Profile set to {profile}.", true)); }
    public Task<ActionResult> SetBrightnessAsync(int percent, CancellationToken token) { Calls++; Brightness = percent; return Task.FromResult(new ActionResult(true, $"Brightness set to {percent}%.", true)); }
    public Task<ActionResult> SetControllerModeAsync(string mode, CancellationToken token) { Calls++; ControllerMode = mode; return Task.FromResult(new ActionResult(true, $"Controller mode set to {mode}.", true)); }
    public Task<ActionResult> ImportTrailerAsync(string game, string source, CancellationToken token) { Calls++; TrailerGame = game; TrailerSource = source; return Task.FromResult(new ActionResult(true, $"Imported {source} trailer for {game}.", true)); }
    public Task<ActionResult> RunDiagnosticsAsync(string topic, CancellationToken token) { Calls++; DiagnosticsTopic = topic; return Task.FromResult(new ActionResult(true, "Measured telemetry: CPU 18W, GPU 22W, battery 84%. No stutter source confirmed in logs.", true)); }
    public Task<ActionResult> ApplyOptimizationAsync(OptimizationPlan plan, CancellationToken token) { Calls++; Applied = true; AppliedPlan = plan; return Task.FromResult(new ActionResult(true, $"Applied {plan.RecommendedTdpWatts}W plan for {plan.Game}.", true)); }
    public Task<ActionResult> UndoAsync(CancellationToken token) { Calls++; UndoCalled = true; return Task.FromResult(new ActionResult(true, "Restored previous configuration.", true)); }
    public string TelemetrySummary() => "CPU 18W, GPU 22W, battery 84%, AC connected.";
}

internal static class ServiceTests
{
    public static void Run()
    {
        string dataDir = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "WinXotic", "Intelligence");
        string backup = Path.Combine(Path.GetTempPath(), "winxotic-intel-backup-" + Guid.NewGuid().ToString("N"));
        if (Directory.Exists(dataDir)) CopyDir(dataDir, backup);
        try
        {
            var svc = IntelligenceService.Shared;
            var host = new FakeHost();
            svc.AttachHost(host);
            svc.ClearHistory(); svc.ClearProfiles();
            int pass = 0, total = 0;
            void Check(string name, bool ok, string detail = "")
            {
                total++; if (ok) pass++;
                Console.WriteLine($"SERVICE {(ok ? "PASS" : "FAIL")} {name} {detail}");
            }
            async Task<ChatMessage> Ask(string text) => await svc.AskAsync(text, speak: false);

            var r = Ask("Set TDP to 15W").GetAwaiter().GetResult();
            Check("tdp", host.Tdp == 15 && r.Verified, $"tdp={host.Tdp} verified={r.Verified} msg={r.Text}");
            r = Ask("Switch me to mouse mode.").GetAwaiter().GetResult();
            Check("controller", host.ControllerMode == "mouse" && r.Verified, $"mode={host.ControllerMode}");
            r = Ask("Set my brightness to 50 percent.").GetAwaiter().GetResult();
            Check("brightness", host.Brightness == 50 && r.Verified, $"brightness={host.Brightness}");
            r = Ask("Open my game library.").GetAwaiter().GetResult();
            Check("navigate", host.Navigated == "library" && r.Verified, $"nav={host.Navigated}");
            r = Ask("Launch Cyberpunk.").GetAwaiter().GetResult();
            Check("launch", string.Equals(host.Launched, "Cyberpunk", StringComparison.OrdinalIgnoreCase) && r.Verified, $"launched={host.Launched}");
            r = Ask("Import the Steam trailer for this game.").GetAwaiter().GetResult();
            Check("trailer", host.TrailerGame == "Cyberpunk 2077" && host.TrailerSource == "steam" && r.Verified, $"game={host.TrailerGame} src={host.TrailerSource}");
            r = Ask("Why is my game stuttering?").GetAwaiter().GetResult();
            Check("diagnostics", host.DiagnosticsTopic != null && r.Verified, $"topic={host.DiagnosticsTopic}");
            r = Ask("Optimize Cyberpunk for 40 FPS.").GetAwaiter().GetResult();
            Check("optimize-plan", svc.PendingPlan != null && !host.Applied && svc.PendingPlan.TargetFps == 40, $"plan={svc.PendingPlan?.Summary}");
            var approved = svc.ApprovePendingAsync(speak: false).GetAwaiter().GetResult();
            Check("optimize-approve", host.Applied && approved != null && approved.Verified, $"applied={host.Applied} msg={approved?.Text}");
            r = Ask("Undo the last change.").GetAwaiter().GetResult();
            Check("undo", host.UndoCalled && r.Verified, $"undo={host.UndoCalled}");
            int before = svc.Profiles.Count;
            r = Ask("Remember these settings for next time.").GetAwaiter().GetResult();
            Check("remember", svc.Profiles.Count > before && r.Verified, $"profiles={svc.Profiles.Count}");
            int callsBefore = host.Calls;
            r = Ask("Make it rain in my library.").GetAwaiter().GetResult();
            Check("atmosphere-unsupported", host.Calls == callsBefore && r.Text.Contains("not installed", StringComparison.OrdinalIgnoreCase), $"msg={r.Text}");
            r = Ask("Help me understand this screen.").GetAwaiter().GetResult();
            Check("help-current", r.Text.Contains("Genesis Fullscreen", StringComparison.OrdinalIgnoreCase), $"msg={r.Text}");
            r = Ask("Hello.").GetAwaiter().GetResult();
            Check("greeting", r.Text.Contains("WinXotic Intelligence", StringComparison.OrdinalIgnoreCase), $"msg={r.Text}");
            r = Ask("Where do I change my TDP?").GetAwaiter().GetResult();
            Check("navigate-tdp", host.Navigated == "performance" && r.Verified, $"nav={host.Navigated}");

            // Disabled mode must not call host
            IntelligenceSettings.Enabled = false;
            int c2 = host.Calls;
            r = Ask("Set TDP to 20W").GetAwaiter().GetResult();
            Check("disabled", host.Calls == c2 && r.Text.Contains("disabled", StringComparison.OrdinalIgnoreCase), $"msg={r.Text}");
            IntelligenceSettings.Enabled = true;

            // History persistence
            string hist = Path.Combine(dataDir, "history.json");
            bool histExists = File.Exists(hist) && File.ReadAllText(hist).Contains("Set TDP to 15W");
            Check("history-persisted", histExists, hist);

            Console.WriteLine($"SERVICE TOTAL {pass}/{total}");
        }
        finally
        {
            try { if (Directory.Exists(dataDir)) Directory.Delete(dataDir, true); } catch { }
            try { if (Directory.Exists(backup)) { CopyDir(backup, dataDir); Directory.Delete(backup, true); } } catch { }
        }
    }

    private static void CopyDir(string src, string dst)
    {
        Directory.CreateDirectory(dst);
        foreach (var f in Directory.GetFiles(src)) File.Copy(f, Path.Combine(dst, Path.GetFileName(f)), true);
        foreach (var f in Directory.GetFiles(src)) File.Copy(f, Path.Combine(dst, Path.GetFileName(f)), true);
        foreach (var d in Directory.GetDirectories(src)) CopyDir(d, Path.Combine(dst, Path.GetFileName(d)));
    }
}
