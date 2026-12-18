using GHelper.Ally;
using GHelper.Display;
using GHelper.Intelligence;
using GHelper.Library;
using GHelper.Mode;
using GHelper.UI;

namespace GHelper;

public partial class SettingsForm : IIntelligenceHost
{
    private sealed record IntelligenceSnapshot(int? Tdp, int? Profile, int? Brightness, ControllerMode? Controller, int? Refresh = null);

    private IntelligenceSnapshot? intelligenceSnapshot;
    private bool intelligenceAttached;

    public string HubName => fullscreenLibrary is { IsDisposed: false } ? "Genesis Fullscreen" : consoleHome is { IsDisposed: false } ? "WinXotic Fullscreen" : "Side Hub";
    public string? SelectedGame => fullscreenLibrary is { IsDisposed: false } ? fullscreenLibrary.SelectedGameName : null;

    internal void OpenIntelligence()
    {
        try
        {
            IntelligenceService.Shared.ResumeBackgroundHost();
            AttachIntelligence();
            if (fullscreenLibrary is { IsDisposed: false } library)
            {
                IntelligenceWindow.CloseCurrent();
                library.OpenIntelligence();
                return;
            }
            if (consoleHome is { IsDisposed: false } home)
            {
                IntelligenceWindow.CloseCurrent();
                IntelligenceWindow.ShowFor(home, compact: false);
                return;
            }
            IntelligenceWindow.ShowFor(this, compact: true);
        }
        catch (Exception ex)
        {
            Logger.Capture("Axiom Intelligence open failed", ex);
            WinXoticHealth.Report("Axiom Intelligence", "Degraded", WinXoticHealth.Cause(ex));
            try { IntelligenceWindow.CloseCurrent(); } catch { }
            // Never show a modal dialog on failure: the side hub must stay usable even when Axiom cannot open.
            try { Program.toast?.RunToast("Axiom Intelligence could not open. WinXotic controls remain available."); } catch { }
        }
    }

    private void RunOnUi(Action action)
    {
        if (IsDisposed || Disposing) return;
        if (InvokeRequired)
        {
            try { Invoke(action); } catch { }
        }
        else action();
    }

    private async Task RunOnUiAsync(Func<Task> action)
    {
        if (IsDisposed || Disposing) return;
        if (!InvokeRequired) { await action(); return; }
        var completion = new TaskCompletionSource<bool>();
        try
        {
            BeginInvoke(new Action(async () =>
            {
                try { await action(); completion.TrySetResult(true); }
                catch (Exception ex) { completion.TrySetException(ex); }
            }));
        }
        catch (Exception ex) { completion.TrySetException(ex); }
        await completion.Task;
    }

    private Task<T> RunOnUiAsync<T>(Func<Task<T>> action)
    {
        if (IsDisposed || Disposing) return Task.FromResult(default(T)!);
        if (!InvokeRequired) return action();
        var completion = new TaskCompletionSource<T>();
        try
        {
            BeginInvoke(new Action(async () =>
            {
                try { completion.TrySetResult(await action()); }
                catch (Exception ex) { completion.TrySetException(ex); }
            }));
        }
        catch (Exception ex) { completion.TrySetException(ex); }
        return completion.Task;
    }

    private void AttachIntelligence()
    {
        if (intelligenceAttached) return;
        try
        {
            IntelligenceService.Shared.AttachHost(this);
            intelligenceAttached = true;
        }
        catch (Exception ex)
        {
            Logger.Capture("Axiom Intelligence initialization failed", ex);
            WinXoticHealth.Report("Axiom Intelligence", "Degraded", WinXoticHealth.Cause(ex));
        }
    }

    internal void StartBackgroundAxiom()
    {
        AttachIntelligence();
        try
        {
            IntelligenceService.Shared.StartBackgroundHost();
            Logger.WriteLine("Axiom background host: " + AxiomTrayStatus());
        }
        catch (Exception ex)
        {
            Logger.Capture("Axiom background host start failed", ex);
        }
        SetContextMenu();
    }

    private static string AxiomTrayStatus()
    {
        var service = IntelligenceService.Shared;
        if (!IntelligenceSettings.Enabled) return "Disabled";
        if (service.BackgroundHostSuppressed) return "Exited";
        if (!IntelligenceSettings.MicrophoneEnabled) return "Microphone muted";
        if (!IntelligenceSettings.VoiceCommands) return "Voice commands off";
        if (!service.IsConversationActive)
            return IntelligenceSettings.BackgroundHost ? "Starting" : (service.IsListening ? "Listening" : "On demand");
        return service.Conversation switch
        {
            ConversationState.Standby => "Listening for wake word",
            ConversationState.Listening => "Listening",
            ConversationState.SpeechDetected => "Hearing speech",
            ConversationState.Transcribing => "Transcribing",
            ConversationState.Thinking => "Thinking",
            ConversationState.Speaking => "Speaking",
            ConversationState.Initializing => "Starting",
            ConversationState.Error => "Microphone error",
            ConversationState.Disabled => "Disabled",
            _ => service.ConversationStatus
        };
    }

    private void AddAxiomTrayItems(ToolStripItemCollection items)
    {
        var service = IntelligenceService.Shared;
        items.Add("-");
        var status = new ToolStripMenuItem("Axiom: " + AxiomTrayStatus()) { Enabled = false };
        items.Add(status);

        var mic = new ToolStripMenuItem(IntelligenceSettings.MicrophoneEnabled ? "Microphone: On (mute)" : "Microphone: Muted (unmute)");
        mic.Click += (_, _) =>
        {
            bool enable = !IntelligenceSettings.MicrophoneEnabled;
            if (enable && service.BackgroundHostSuppressed) service.ResumeBackgroundHost();
            service.SetMicrophoneEnabled(enable);
            SetContextMenu();
        };
        items.Add(mic);

        var wake = new ToolStripMenuItem("Wake word listening: " + (IntelligenceSettings.WakeWord ? "On (disable)" : "Off (enable)"));
        wake.Click += (_, _) =>
        {
            bool enable = !IntelligenceSettings.WakeWord;
            IntelligenceSettings.WakeWord = enable;
            IntelligenceSettings.ApplyToState();
            if (enable && service.BackgroundHostSuppressed) service.ResumeBackgroundHost();
            service.RestartConversation();
            SetContextMenu();
        };
        items.Add(wake);

        var background = new ToolStripMenuItem("Background host: " + (IntelligenceSettings.BackgroundHost ? "On (disable)" : "Off (enable)"));
        background.Click += (_, _) =>
        {
            IntelligenceSettings.BackgroundHost = !IntelligenceSettings.BackgroundHost;
            if (IntelligenceSettings.BackgroundHost && service.BackgroundHostSuppressed) service.ResumeBackgroundHost();
            service.ApplyBackgroundSetting();
            SetContextMenu();
        };
        items.Add(background);

        bool scheduled = Startup.IsScheduled();
        var startup = new ToolStripMenuItem("Start with Windows: " + (scheduled ? "On (disable)" : "Off (enable)"));
        startup.Click += (_, _) =>
        {
            bool enable = !Startup.IsScheduled();
            if (enable) { Startup.Schedule(); AppConfig.Set("startup_mouse_control", 1); }
            else { Startup.UnSchedule(); AppConfig.Set("startup_mouse_control", 0); }
            AppConfig.Flush();
            SetContextMenu();
        };
        items.Add(startup);

        var open = new ToolStripMenuItem("Open Axiom");
        open.Click += (_, _) =>
        {
            if (!Visible) { Show(); ShowAll(); }
            OpenIntelligence();
        };
        items.Add(open);

        var exit = new ToolStripMenuItem(service.BackgroundHostSuppressed ? "Start Axiom" : "Exit Axiom");
        exit.Click += (_, _) =>
        {
            if (service.BackgroundHostSuppressed)
            {
                service.ResumeBackgroundHost();
            }
            else
            {
                service.ExitBackgroundHost();
                try { IntelligenceWindow.CloseCurrent(); } catch { }
                try { fullscreenLibrary?.CloseIntelligence(); } catch { }
            }
            SetContextMenu();
        };
        items.Add(exit);
    }

    public string TelemetrySummary()
    {
        var tdp = TdpTelemetry.Read();
        var battery = OptimizationPlanner.Battery();
        string tdpText = tdp.Available ? $"{tdp.Watts} W ({tdp.Source})" : "unavailable";
        string controller = Program.allyControl?.Mode.ToString() ?? "unavailable";
        return $"Hub {HubName}; selected game {SelectedGame ?? "none"}; TDP {tdpText}; battery {battery.Percent}% ({battery.Source}, {battery.CapacityWh:0.#} Wh); profile {Modes.GetCurrent()}; controller {controller}.";
    }

    public async Task<ActionResult> NavigateAsync(string destination, CancellationToken token)
    {
        string dest = (destination ?? "").ToLowerInvariant();
        if (dest == "atmosphere")
            return new ActionResult(false, "The Atmosphere Engine is not installed in this build.", false);
        if (dest == "intelligence")
        {
            RunOnUi(OpenIntelligence);
            return new ActionResult(true, "Opened Axiom Intelligence.", true);
        }
        if (dest == "current")
            return new ActionResult(true, $"You are already in {HubName}.", true);
        if (dest == "library" || dest == "trailer_actions")
        {
            bool already = fullscreenLibrary is { IsDisposed: false };
            RunOnUi(() => OpenFullscreenLibrary());
            if (dest == "trailer_actions")
            {
                if (!already) await Task.Delay(350, token);
                return await RunOnUiAsync(() =>
                {
                    if (fullscreenLibrary is { IsDisposed: false } library)
                    {
                        library.OpenTrailerActions();
                        return Task.FromResult(new ActionResult(true, "Opened Genesis trailer actions.", true));
                    }
                    return Task.FromResult(new ActionResult(false, "Genesis opened, but trailer actions could not be shown yet.", false));
                });
            }
            bool opened = false;
            RunOnUi(() => opened = fullscreenLibrary is { IsDisposed: false });
            return new ActionResult(opened, "Opened the Genesis game library.", opened);
        }
        if (dest == "home")
        {
            RunOnUi(() => { if (fullscreenLibrary is { IsDisposed: false } library) library.Close(); });
            await RunOnUiAsync(OpenConsoleHomeAsync);
            bool opened = false;
            RunOnUi(() => opened = consoleHome is { IsDisposed: false });
            return new ActionResult(opened, "Opened the WinXotic fullscreen Home.", opened);
        }
        HudPage? page = dest switch
        {
            "performance" => HudPage.Quick,
            "display" => HudPage.Quick,
            "controller" => HudPage.Quick,
            "streaming" => HudPage.Remote,
            "diagnostics" => HudPage.Tools,
            "settings" => HudPage.Settings,
            "side_hub" => HudPage.Home,
            _ => null
        };
        if (page == null) return new ActionResult(false, "I do not know that WinXotic destination.", false);
        bool verified = false;
        RunOnUi(() =>
        {
            if (fullscreenLibrary is { IsDisposed: false } open) open.Close();
            Show();
            ShowAll();
            navigateHudPage?.Invoke(page.Value);
            verified = Visible && hudPage == page.Value;
        });
        string label = dest switch
        {
            "performance" => "Performance",
            "display" => "Display and brightness",
            "controller" => "Controller",
            "streaming" => "Streaming",
            "diagnostics" => "Tools and diagnostics",
            "settings" => "Settings",
            _ => "Side Hub"
        };
        return new ActionResult(verified, $"Opened {label} in the side hub.", verified);
    }

    public async Task<ActionResult> LaunchGameAsync(string game, CancellationToken token)
    {
        string wanted = (game ?? "").Trim();
        if (wanted.Length == 0) return new ActionResult(false, "Tell me which game to launch.", false);
        var library = new GameLibrary();
        var games = await Task.Run(() => library.Games().ToArray(), token).ConfigureAwait(false);
        var ranked = GameMatcher.Rank(wanted, games, 4);
        if (ranked.Count == 0 || ranked[0].Score < 0.42)
            return new ActionResult(false, $"I could not find '{wanted}' in your WinXotic library. Check the name, or open the library to see your games.", false);
        var top = ranked[0];
        int exactCount = ranked.Count(c => c.Reason == "exact" && c.Score >= 0.999);
        bool exactUnique = top.Reason == "exact" && top.Score >= 0.999 && exactCount == 1;
        bool secondClose = !exactUnique && ranked.Count > 1 && ranked[1].Score >= 0.62 && top.Score - ranked[1].Score < 0.15;
        bool confident = exactUnique || (top.Score >= 0.82 && !secondClose);
        if (!confident)
        {
            // Never execute an uncertain match. Offer the best title and wait for a yes.
            string options = ranked.Count > 1 && ranked[1].Score >= 0.62
                ? $" Or maybe {ranked[1].Game.Name}?"
                : "";
            string message = $"Did you mean {top.Game.Name}?{options}";
            Logger.WriteLine($"Launch match uncertain for '{wanted}': top='{top.Game.Name}' score={top.Score:0.00} reason={top.Reason} exactCount={exactCount} secondClose={secondClose}");
            return new ActionResult(false, message, false, "confirm:" + top.Game.Name);
        }
        Logger.WriteLine($"Launch match resolved for '{wanted}': '{top.Game.Name}' score={top.Score:0.00} reason={top.Reason} exactUnique={exactUnique}");
        var target = top.Game;
        var actions = LibraryLauncher.Actions(target);
        if (actions.Count == 0) return new ActionResult(false, $"{target.Name} has no launch action.", false);
        try
        {
            var action = actions[0];
            var process = LibraryLauncher.Start(action);
            var (started, verified, processName) = await GameLaunchVerifier.VerifyAsync(target, action, process, token).ConfigureAwait(false);
            Logger.WriteLine($"Launch '{target.Name}' requested: started={started} verified={verified} process={processName ?? "none"} action={action.Kind}");
            if (!started)
                return new ActionResult(false, $"I could not start {target.Name}.", false);
            if (verified)
                return new ActionResult(true, $"You got it. Launching {target.Name}.", true);
            return new ActionResult(true, $"I sent the launch request for {target.Name}. I could not confirm the game process yet, so check the screen.", false);
        }
        catch (Exception ex)
        {
            Logger.WriteLine("Launch failed: " + ex.Message);
            return new ActionResult(false, $"I could not launch {target.Name}: {ex.Message}", false);
        }
    }

    public async Task<GameSuggestion?> SuggestGameAsync(string text, CancellationToken token)
    {
        string wanted = (text ?? "").Trim();
        if (wanted.Length < 3) return null;
        var library = new GameLibrary();
        var games = await Task.Run(() => library.Games().ToArray(), token).ConfigureAwait(false);
        var ranked = GameMatcher.Rank(wanted, games, 3);
        if (ranked.Count == 0 || ranked[0].Score < 0.42) return null;
        var top = ranked[0];
        int exactCount = ranked.Count(c => c.Reason == "exact" && c.Score >= 0.999);
        bool exactUnique = top.Reason == "exact" && top.Score >= 0.999 && exactCount == 1;
        bool secondClose = ranked.Count > 1 && ranked[1].Score >= 0.62 && top.Score - ranked[1].Score < 0.15;
        bool confident = exactUnique || (top.Score >= 0.95 && !secondClose);
        string message = $"Did you mean {top.Game.Name}?";
        Logger.WriteLine($"Game suggestion for '{wanted}': '{top.Game.Name}' score={top.Score:0.00} reason={top.Reason}");
        return new GameSuggestion(top.Game.Name, message, confident);
    }

    public async Task<ActionResult> SetTdpAsync(int watts, CancellationToken token)
    {
        if (watts < AsusACPI.MinTotal || watts > AsusACPI.MaxTotal)
            return new ActionResult(false, $"TDP must be between {AsusACPI.MinTotal} and {AsusACPI.MaxTotal} W on this device.", false);
        intelligenceSnapshot = new IntelligenceSnapshot(AppConfig.GetMode("limit_total"), Modes.GetCurrent(), null, null, null);
        AppConfig.SetMode("limit_total", watts);
        Program.modeControl.SetPower();
        await Task.Delay(300, token).ConfigureAwait(false);
        var reading = TdpTelemetry.Read();
        bool ok = reading.Watts == watts;
        string source = reading.Source == TdpSource.HardwareVerified ? "hardware readback" : "configured target";
        return new ActionResult(ok, ok ? $"TDP set to {watts} W ({source})." : $"TDP target is {watts} W, but the readback shows {reading.Watts?.ToString() ?? "unavailable"}.", reading.Source == TdpSource.HardwareVerified);
    }

    public async Task<ActionResult> SetProfileAsync(string profile, CancellationToken token)
    {
        int id = (profile ?? "").ToLowerInvariant() switch
        {
            "silent" or "battery" or "battery saver" or "quiet" => 2,
            "balanced" or "normal" or "default" => 0,
            "turbo" or "performance" or "max" => 1,
            _ => -1
        };
        if (id < 0) return new ActionResult(false, "Use Silent, Balanced or Turbo.", false);
        intelligenceSnapshot = new IntelligenceSnapshot(AppConfig.GetMode("limit_total"), Modes.GetCurrent(), null, null, null);
        Program.modeControl.SetPerformanceMode(id);
        await Task.Delay(1300, token).ConfigureAwait(false);
        bool verified = Modes.GetCurrent() == id;
        string name = id == 2 ? "Silent" : id == 1 ? "Turbo" : "Balanced";
        return new ActionResult(verified, verified ? $"Performance profile set to {name}." : $"Requested {name}, but the active profile is {Modes.GetCurrent()}.", verified);
    }

    public async Task<ActionResult> SetBrightnessAsync(int percent, CancellationToken token)
    {
        if (percent is < 0 or > 100) return new ActionResult(false, "Brightness must be between 0 and 100 percent.", false);
        var reading = LcdBrightness.Read();
        if (reading != null)
        {
            intelligenceSnapshot = new IntelligenceSnapshot(null, null, reading.Percent, null, null);
            var (confirmed, current) = await LcdBrightness.ChangeAsync(reading.Instance, percent, LcdBrightness.Read, LcdBrightness.Set, token).ConfigureAwait(false);
            return new ActionResult(confirmed, confirmed ? $"Brightness set to {percent}%." : $"Brightness change was not confirmed. Current reading: {current?.Percent.ToString() ?? "unavailable"}%.", confirmed);
        }
        try
        {
            int before = ScreenBrightness.Get();
            intelligenceSnapshot = new IntelligenceSnapshot(null, null, before, null, null);
            ScreenBrightness.Set(percent);
            await Task.Delay(250, token).ConfigureAwait(false);
            int after = ScreenBrightness.Get();
            bool ok = after == percent;
            return new ActionResult(ok, ok ? $"Brightness set to {percent}%." : $"Brightness readback is {after}%.", ok);
        }
        catch (Exception ex) { return new ActionResult(false, "Brightness control is unavailable: " + ex.Message, false); }
    }

    public async Task<ActionResult> SetControllerModeAsync(string mode, CancellationToken token)
    {
        if (Program.allyControl == null) return new ActionResult(false, "Controller mode control is not available on this device.", false);
        ControllerMode target = (mode ?? "").ToLowerInvariant() switch
        {
            "mouse" or "desktop" => ControllerMode.Mouse,
            "wasd" or "keyboard" => ControllerMode.WASD,
            "gamepad" or "controller" => ControllerMode.Gamepad,
            "auto" => ControllerMode.Auto,
            _ => ControllerMode.Skip
        };
        if (target == ControllerMode.Skip) return new ActionResult(false, "Use Auto, Gamepad, WASD or Mouse.", false);
        intelligenceSnapshot = new IntelligenceSnapshot(null, null, null, Program.allyControl.Mode, null);
        Program.allyControl.SetControllerMode(target);
        await Task.Delay(200, token).ConfigureAwait(false);
        bool verified = Program.allyControl.Mode == target;
        return new ActionResult(verified, verified ? $"Controller mode set to {target}." : $"Requested {target}, but the controller reports {Program.allyControl.Mode}.", verified);
    }

    public async Task<ActionResult> SetRefreshRateAsync(int hz, CancellationToken token)
    {
        var screen = ScreenNative.FindLaptopScreen(true);
        if (screen == null) return new ActionResult(false, "No supported laptop display was found.", false);
        int max = ScreenNative.GetMaxRefreshRate(screen);
        if (hz < 30 || (max > 0 && hz > max)) return new ActionResult(false, $"Refresh rate must be between 30 and {max} Hz on this display.", false);
        int before = ScreenNative.GetRefreshRate(screen);
        intelligenceSnapshot = new IntelligenceSnapshot(null, null, null, null, before > 0 ? before : null);
        ScreenNative.SetRefreshRate(screen, hz);
        await Task.Delay(350, token).ConfigureAwait(false);
        int after = ScreenNative.GetRefreshRate(screen);
        bool ok = after == hz;
        return new ActionResult(ok, ok ? $"Refresh rate set to {hz} Hz." : $"Requested {hz} Hz, but the display reports {after} Hz.", ok);
    }

    public async Task<ActionResult> ImportTrailerAsync(string game, string source, CancellationToken token)
    {
        if (!IntelligenceSettings.LibraryManagement)
            return new ActionResult(false, "Intelligent library management is disabled in Intelligence settings.", false);
        var library = new GameLibrary();
        var progress = new Progress<string>(message => IntelligenceState.Shared.SetStatus(message));
        string src = (source ?? "auto").ToLowerInvariant();
        if (game == "*")
        {
            var report = await TrailerImporter.CompleteLibraryAsync(library, _ => Task.FromResult(true),
                new Progress<TrailerBatchProgress>(p => IntelligenceState.Shared.SetStatus($"Trailers: {p.Processed}/{p.Total} · {p.GameName}")), token).ConfigureAwait(false);
            return new ActionResult(report.Failed == 0, $"Trailer library pass finished. Total {report.Total}; existing {report.Existing}; recovered {report.Recovered}; Steam {report.Steam}; YouTube {report.YouTube}; missing {report.Missing}; ambiguous {report.Ambiguous}; failed {report.Failed}; no source {report.NoSource}.", report.Failed == 0);
        }
        string wanted = (game ?? "").Trim();
        var matches = library.Games().Where(g => g.Name.Contains(wanted, StringComparison.OrdinalIgnoreCase) || wanted.Contains(g.Name, StringComparison.OrdinalIgnoreCase)).ToArray();
        if (matches.Length == 0) return new ActionResult(false, $"I could not find '{wanted}' in the WinXotic library.", false);
        if (matches.Length > 1) return new ActionResult(false, $"More than one game matches '{wanted}': {string.Join(", ", matches.Take(4).Select(g => g.Name))}. Say the full title.", false);
        var target = matches[0];
        TrailerImportResult result = src switch
        {
            "steam" => await TrailerImporter.ImportSteamAsync(library, target, false, progress, token).ConfigureAwait(false),
            "youtube" => await TrailerImporter.ImportYouTubeAsync(library, target, false, _ => Task.FromResult(true), progress, token).ConfigureAwait(false),
            _ => await TrailerImporter.ImportAutoAsync(library, target, _ => Task.FromResult(true), false, progress, token).ConfigureAwait(false)
        };
        bool verified = result.Success;
        return new ActionResult(verified, result.Message, verified, result.Outcome.ToString());
    }

    public async Task<ActionResult> RunDiagnosticsAsync(string topic, CancellationToken token)
    {
        await Task.Yield();
        var tdp = TdpTelemetry.Read();
        var battery = OptimizationPlanner.Battery();
        string tdpText = tdp.Available ? $"{tdp.Watts} W ({tdp.Source})" : "unavailable";
        var findings = new List<string>
        {
            $"Measured TDP: {tdpText}. Battery: {battery.Percent}% ({battery.Source}, {battery.CapacityWh:0.#} Wh). Profile: {Modes.GetCurrent()}. Controller: {Program.allyControl?.Mode.ToString() ?? "unavailable"}."
        };
        try
        {
            if (File.Exists(Logger.logFile))
            {
                var lines = File.ReadAllLines(Logger.logFile).TakeLast(400).ToArray();
                var errors = lines.Where(l => l.Contains("error", StringComparison.OrdinalIgnoreCase) || l.Contains("failed", StringComparison.OrdinalIgnoreCase) || l.Contains("exception", StringComparison.OrdinalIgnoreCase) || l.Contains("unavailable", StringComparison.OrdinalIgnoreCase)).TakeLast(5).ToArray();
                findings.Add(errors.Length == 0 ? "Recent WinXotic log has no error or failure lines." : "Recent log findings: " + string.Join(" | ", errors.Select(l => l.Length > 160 ? l[..160] : l)));
            }
            else findings.Add("WinXotic log file is not present yet.");
        }
        catch (Exception ex) { findings.Add("Log read failed: " + ex.GetType().Name); }
        string lower = (topic ?? "").ToLowerInvariant();
        string advice = lower.Contains("stutter") || lower.Contains("fps") || lower.Contains("lag")
            ? "Possible causes: power limit too low, refresh rate or frame limit mismatch, thermal throttling, or a heavy graphics preset. Try a higher TDP profile, a lower graphics preset, or a 40/60 FPS limit. I did not change anything."
            : lower.Contains("battery") ? "Battery drain depends on total system power, not TDP alone. Lower brightness, use Silent, and cap FPS. I did not change anything."
            : lower.Contains("controller") ? "Check the controller mode in Controller. If it is Mouse or WASD, switch to Gamepad or Auto. I did not change anything."
            : lower.Contains("trailer") ? "Check Trailer settings and the trailer queue. A missing FFmpeg or yt-dlp tool or no network can stop an import. I did not change anything."
            : lower.Contains("stream") ? "Check the Streaming page, network quality and the console connection. I did not change anything."
            : "Tell me the exact symptom for a narrower check. I did not change anything.";
        return new ActionResult(true, string.Join(" ", findings) + " " + advice, false, "diagnostics");
    }

    public async Task<ActionResult> ApplyOptimizationAsync(OptimizationPlan plan, CancellationToken token)
    {
        intelligenceSnapshot = new IntelligenceSnapshot(AppConfig.GetMode("limit_total"), Modes.GetCurrent(), null, null, null);
        var steps = new List<string>();
        if (plan.ProfileMode is int profile)
        {
            Program.modeControl.SetPerformanceMode(profile);
            await Task.Delay(1200, token).ConfigureAwait(false);
            steps.Add($"profile {(profile == 2 ? "Silent" : profile == 1 ? "Turbo" : "Balanced")} active={Modes.GetCurrent() == profile}");
        }
        if (plan.RecommendedTdpWatts > 0)
        {
            AppConfig.SetMode("limit_total", plan.RecommendedTdpWatts);
            Program.modeControl.SetPower();
            await Task.Delay(300, token).ConfigureAwait(false);
            var reading = TdpTelemetry.Read();
            steps.Add($"TDP target {plan.RecommendedTdpWatts} W, readback {reading.Watts?.ToString() ?? "unavailable"} W ({reading.Source})");
        }
        ActionResult launch = new(true, "No game launch was requested.", false);
        if (!string.IsNullOrWhiteSpace(plan.Game) && plan.Game != "this game")
            launch = await LaunchGameAsync(plan.Game, token).ConfigureAwait(false);
        steps.Add(launch.Message);
        string measured = TelemetrySummary();
        string message = $"Applied plan for {plan.Game}: {string.Join("; ", steps)}. {measured} FPS and frame time were not measured because PresentMon and a running benchmark are not available in this build. Use Undo to restore the previous settings.";
        return new ActionResult(launch.Success, message, launch.Verified, "optimization");
    }

    public async Task<ActionResult> UndoAsync(CancellationToken token)
    {
        var snapshot = intelligenceSnapshot;
        if (snapshot == null) return new ActionResult(false, "There is no saved configuration to restore.", false);
        intelligenceSnapshot = null;
        var steps = new List<string>();
        if (snapshot.Profile is int profile)
        {
            Program.modeControl.SetPerformanceMode(profile);
            await Task.Delay(1200, token).ConfigureAwait(false);
            steps.Add($"profile {Modes.GetCurrent()}");
        }
        if (snapshot.Tdp is int tdp)
        {
            AppConfig.SetMode("limit_total", tdp);
            Program.modeControl.SetPower();
            await Task.Delay(250, token).ConfigureAwait(false);
            steps.Add($"TDP target {tdp} W");
        }
        if (snapshot.Brightness is int brightness)
        {
            var result = await SetBrightnessAsync(brightness, token).ConfigureAwait(false);
            steps.Add(result.Message);
        }
        if (snapshot.Refresh is int refresh)
        {
            var rr = await SetRefreshRateAsync(refresh, token).ConfigureAwait(false);
            steps.Add(rr.Message);
        }
        if (snapshot.Controller is ControllerMode controller && Program.allyControl != null)
        {
            Program.allyControl.SetControllerMode(controller);
            await Task.Delay(150, token).ConfigureAwait(false);
            steps.Add($"controller {Program.allyControl.Mode}");
        }
        return new ActionResult(steps.Count > 0, steps.Count > 0 ? "Restored previous settings: " + string.Join("; ", steps) + "." : "The saved snapshot had no settings to restore.", steps.Count > 0);
    }
}
