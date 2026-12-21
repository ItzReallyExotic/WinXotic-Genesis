using GHelper.Intelligence;

internal static class RouterTests
{
    private sealed record Case(string Text, IntentKind Kind, string? Expect = null, int? Number = null, int? Fps = null, double? Hours = null, string? Game = null);

    public static (int Total, int Passed, List<string> Failures) Run()
    {
        var cases = BuildCases();
        int passed = 0; var failures = new List<string>();
        foreach (var c in cases)
        {
            var i = IntentRouter.Parse(c.Text, "Cyberpunk 2077", "Genesis Fullscreen");
            bool ok = i.Kind == c.Kind;
            if (ok && c.Expect != null) ok = (i.Destination ?? i.Mode ?? i.Source) == c.Expect;
            if (ok && c.Number != null) ok = i.Number == c.Number;
            if (ok && c.Fps != null) ok = i.Fps == c.Fps;
            if (ok && c.Hours != null) ok = i.Hours == c.Hours;
            if (ok && c.Game != null) ok = (i.Game ?? "").Contains(c.Game, StringComparison.OrdinalIgnoreCase);
            if (ok) passed++; else failures.Add($"{c.Text} => {i.Kind}/{i.Destination ?? i.Mode ?? i.Source}/{i.Number}/{i.Fps}/{i.Hours}/{i.Game} expected {c.Kind}/{c.Expect}/{c.Number}/{c.Fps}/{c.Hours}/{c.Game}");
        }
        return (cases.Count, passed, failures);
    }

    private static List<Case> BuildCases()
    {
        var c = new List<Case>();
        // Navigation
        foreach (var p in new[] { "Where do I change my TDP?", "Where is the TDP control?", "Take me to my TDP controls.", "Open performance settings.", "Go to performance.", "Show me the power limit page.", "Where can I change fan settings?", "Open the scaling page." })
            c.Add(new(p, IntentKind.Navigate, "performance"));
        foreach (var p in new[] { "Where do I change my refresh rate?", "Open display settings.", "Take me to brightness controls.", "Show me my display options.", "Go to the screen settings.", "Where is HDR?", "Open resolution settings." })
            c.Add(new(p, IntentKind.Navigate, "display"));
        foreach (var p in new[] { "Open controller settings.", "Take me to controller mode.", "Show me my gamepad settings.", "Where do I change the controller?", "Go to controller." })
            c.Add(new(p, IntentKind.Navigate, "controller"));
        foreach (var p in new[] { "Show me my streaming settings.", "Take me to my streaming settings.", "Open streaming.", "Help me connect to my PlayStation.", "Open PlayStation streaming.", "Go to remote play." })
            c.Add(new(p, IntentKind.Navigate, "streaming"));
        foreach (var p in new[] { "Open my game library.", "Take me to the library.", "Show me my games.", "Go to the game library.", "Open library." })
            c.Add(new(p, IntentKind.Navigate, "library"));
        foreach (var p in new[] { "Open diagnostics.", "Take me to diagnostics.", "Show me the logs.", "Go to health and diagnostics." })
            c.Add(new(p, IntentKind.Navigate, "diagnostics"));
        foreach (var p in new[] { "Open settings.", "Take me to startup settings.", "Show me settings.", "Go to startup." })
            c.Add(new(p, IntentKind.Navigate, "settings"));
        foreach (var p in new[] { "Open the fullscreen home.", "Take me to the home screen.", "Go to fullscreen home." })
            c.Add(new(p, IntentKind.Navigate, "home"));
        foreach (var p in new[] { "Open trailer actions.", "Take me to trailer settings.", "Show me trailer tools." })
            c.Add(new(p, IntentKind.Navigate, "trailer_actions"));
        // TDP
        foreach (var p in new[] { "Set TDP to 15W.", "Set my TDP to 15 watts.", "Change TDP to 15 W.", "Limit power to 15 watts.", "Set the power limit to 15W.", "Make TDP 15.", "Set TDP 15.", "I want 15 watts TDP.", "Set my power limit at 15 watts.", "Can you set TDP to 15W?" })
            c.Add(new(p, IntentKind.SetTdp, Number: 15));
        foreach (var p in new[] { "Set TDP to 10W.", "Limit to 10 watts.", "Set TDP to 25W.", "Set power limit to 25 watts.", "Change TDP to 8W." })
            c.Add(new(p, IntentKind.SetTdp, Number: p.Contains("10") ? 10 : p.Contains("25") ? 25 : 8));
        // Profiles
        foreach (var p in new[] { "Set my performance profile to battery saver.", "Switch to silent mode.", "Use quiet profile.", "Set profile to silent.", "Switch to low power mode.", "Use battery saver profile." })
            c.Add(new(p, IntentKind.SetProfile, "silent"));
        foreach (var p in new[] { "Set profile to balanced.", "Switch to balanced mode.", "Use normal profile.", "Set performance mode to balanced.", "Use default profile." })
            c.Add(new(p, IntentKind.SetProfile, "balanced"));
        foreach (var p in new[] { "Switch to turbo mode.", "Set profile to turbo.", "Use maximum performance.", "Set performance mode to turbo.", "Give me full power." })
            c.Add(new(p, IntentKind.SetProfile, "turbo"));
        // Brightness
        foreach (var p in new[] { "Set my brightness to 50 percent.", "Set brightness to 50%.", "Brightness 50.", "Change brightness to 50 percent.", "Dim the screen to 50 percent.", "Set brightness at 50%." })
            c.Add(new(p, IntentKind.SetBrightness, Number: 50));
        foreach (var p in new[] { "Set brightness to 30 percent.", "Brightness 80%.", "Set brightness to 100 percent." })
            c.Add(new(p, IntentKind.SetBrightness, Number: p.Contains("30") ? 30 : p.Contains("80") ? 80 : 100));
        // Controller
        foreach (var p in new[] { "Switch me to mouse mode.", "Switch to mouse mode.", "Use desktop mode.", "Set controller to mouse.", "Use mouse mode.", "Controller as mouse." })
            c.Add(new(p, IntentKind.SetControllerMode, "mouse"));
        foreach (var p in new[] { "Switch to gamepad mode.", "Use gamepad mode.", "Set controller mode to gamepad." })
            c.Add(new(p, IntentKind.SetControllerMode, "gamepad"));
        foreach (var p in new[] { "Switch to WASD mode.", "Use keyboard mode.", "Set controller to WASD." })
            c.Add(new(p, IntentKind.SetControllerMode, "wasd"));
        // Launch
        foreach (var g in new[] { "Cyberpunk 2077", "Terraria", "Hades", "Hollow Knight", "Stardew Valley", "Celeste", "Halo Infinite", "Forza Horizon 5", "Mega Man Zero 4", "Sonic Adventure 2" })
            c.Add(new($"Launch {g}.", IntentKind.LaunchGame, Game: g));
        foreach (var p in new[] { "Start Cyberpunk.", "Play Terraria.", "Run Hades.", "Open Hollow Knight.", "Launch the game Celeste." })
            c.Add(new(p, IntentKind.LaunchGame, Game: p.Contains("Cyberpunk") ? "Cyberpunk" : p.Contains("Terraria") ? "Terraria" : p.Contains("Hades") ? "Hades" : p.Contains("Hollow") ? "Hollow Knight" : "Celeste"));
        // Trailers
        c.Add(new("Import the official Cyberpunk trailer.", IntentKind.ImportTrailer, "auto", Game: "Cyberpunk"));
        c.Add(new("Find the Steam trailer for this game.", IntentKind.ImportTrailer, "steam", Game: "Cyberpunk"));
        c.Add(new("Import Steam trailers.", IntentKind.ImportTrailer, "steam", Game: "*"));
        c.Add(new("Find trailers for all my games.", IntentKind.ImportTrailer, "auto", Game: "*"));
        c.Add(new("Download the YouTube trailer for Terraria.", IntentKind.ImportTrailer, "youtube", Game: "Terraria"));
        c.Add(new("Import a trailer for Hades.", IntentKind.ImportTrailer, "auto", Game: "Hades"));
        c.Add(new("Find the Steam trailer for Terraria.", IntentKind.ImportTrailer, "steam", Game: "Terraria"));
        c.Add(new("Get the official trailer for Celeste.", IntentKind.ImportTrailer, "auto", Game: "Celeste"));
        c.Add(new("Recover missing trailers.", IntentKind.ImportTrailer, "auto", Game: "*"));
        // Diagnostics
        foreach (var p in new[] { "Why is my game stuttering?", "Why is my FPS low?", "Why is my battery draining quickly?", "Why is my controller not responding?", "Why are my trailers not playing?", "Why is streaming lagging?", "Why is WinXotic taking too long to load?", "Why is my TDP displaying incorrectly?", "Why is this menu lagging?", "Diagnose a problem.", "Troubleshoot my stutter.", "My game is lagging.", "Low FPS in Cyberpunk.", "My controller is not working properly.", "Trailers not playing." })
            c.Add(new(p, IntentKind.Diagnostics));
        // System-wide telemetry, refresh rate and fullscreen/HUD navigation
        foreach (var p in new[] { "Report my battery percentage.", "What is my battery level?", "Check battery status.", "What is my current TDP?", "Report current TDP and performance telemetry.", "Show me performance telemetry." })
            c.Add(new(p, IntentKind.Telemetry));
        foreach (var p in new[] { "Set refresh rate to 60 Hz.", "Switch to 120 Hz.", "Set the refresh rate to 90." })
            c.Add(new(p, IntentKind.SetRefreshRate, Number: p.Contains("120") ? 120 : p.Contains("90") ? 90 : 60));
        c.Add(new("Open WinXotic fullscreen.", IntentKind.Navigate, "library"));
        c.Add(new("Open the side HUD.", IntentKind.Navigate, "side_hub"));
        // Optimize
        c.Add(new("Optimize my game.", IntentKind.Optimize, Game: "Cyberpunk"));
        c.Add(new("Optimize Cyberpunk for 40 FPS.", IntentKind.Optimize, Fps: 40, Game: "Cyberpunk"));
        c.Add(new("Optimize Cyberpunk 2077 for 40 FPS.", IntentKind.Optimize, Fps: 40, Game: "Cyberpunk"));
        c.Add(new("Give me the best graphics possible at 40 FPS.", IntentKind.Optimize, Fps: 40));
        c.Add(new("Make my battery last two hours while playing.", IntentKind.Optimize, Hours: 2));
        c.Add(new("Find a balance between graphics and battery life.", IntentKind.Optimize));
        c.Add(new("I want to play Cyberpunk at 40 FPS with the best graphics possible, but I want my battery to last at least two hours.", IntentKind.Optimize, Fps: 40, Hours: 2, Game: "Cyberpunk"));
        c.Add(new("Optimize Terraria for 60 FPS.", IntentKind.Optimize, Fps: 60, Game: "Terraria"));
        c.Add(new("I want to play Hades at 60 FPS.", IntentKind.Optimize, Fps: 60, Game: "Hades"));
        c.Add(new("Optimize for battery life for 3 hours.", IntentKind.Optimize, Hours: 3));
        c.Add(new("Best graphics at 30 FPS.", IntentKind.Optimize, Fps: 30));
        c.Add(new("Give me the best performance and battery balance.", IntentKind.Optimize));
        c.Add(new("How do I connect to my PlayStation?", IntentKind.Navigate, "streaming"));
        c.Add(new("How do I import a Steam trailer?", IntentKind.Navigate, "trailer_actions"));
        c.Add(new("How do I switch to mouse mode?", IntentKind.Help, "controller"));
        c.Add(new("Where do I change my refresh rate?", IntentKind.Navigate, "display"));
        // Undo / remember / atmosphere
        foreach (var p in new[] { "Undo the last change.", "Undo everything you just changed.", "Revert my settings.", "Roll back the last change.", "Restore previous settings." })
            c.Add(new(p, IntentKind.Undo));
        foreach (var p in new[] { "Remember these settings for next time.", "Remember this.", "Save this profile.", "Save these settings." })
            c.Add(new(p, IntentKind.Remember));
        foreach (var p in new[] { "Make it rain in my library.", "Enable snow effects.", "Turn off Atmosphere while gaming.", "Reduce visual effects.", "Disable environmental audio." })
            c.Add(new(p, IntentKind.Atmosphere));
        // Help / greeting
        foreach (var p in new[] { "Help me navigate WinXotic.", "What can you do?", "Help me understand this screen.", "What does this button do?", "Explain what this feature does.", "Show me how to navigate this interface.", "How does the battery work?", "Can you help me with my setup?" })
            c.Add(new(p, IntentKind.Help));
        foreach (var p in new[] { "Hello.", "Hi.", "Hey.", "Good morning.", "Good evening." })
            c.Add(new(p, IntentKind.Greeting));
        // Open-ended -> local model
        foreach (var p in new[] { "Tell me a joke.", "What is the weather?", "Who are you?", "What can WinXotic do for me?", "I am bored, suggest something.", "What is the best game on this device?", "Describe the Atomic Core.", "What is new in this version?" })
            c.Add(new(p, IntentKind.None));
        // Additional paraphrases (200+ total)
        foreach (var p in new[] { "I want to change my TDP.", "Show me where the performance settings are.", "Can you open display settings?", "Bring me to the controller page.", "I need the streaming settings.", "Take me to diagnostics please.", "Open startup settings.", "Where are my games?", "Show me trailer actions.", "Take me to the home screen." })
            c.Add(new(p, IntentKind.Navigate, p.Contains("TDP") || p.Contains("performance") ? "performance" : p.Contains("display") ? "display" : p.Contains("controller") ? "controller" : p.Contains("streaming") ? "streaming" : p.Contains("diagnostics") ? "diagnostics" : p.Contains("startup") ? "settings" : p.Contains("games") ? "library" : p.Contains("trailer") ? "trailer_actions" : "home"));
        foreach (var p in new[] { "Set the TDP to 12 watts.", "Can you limit my TDP to 18W?", "Power limit 20 watts.", "I want TDP at 9W.", "Change my power limit to 22W." })
            c.Add(new(p, IntentKind.SetTdp, Number: p.Contains("12") ? 12 : p.Contains("18") ? 18 : p.Contains("20") ? 20 : p.Contains("9") ? 9 : 22));
        foreach (var p in new[] { "Put it in silent mode.", "I want battery saver.", "Switch to performance mode.", "Set it to balanced.", "Max out performance." })
            c.Add(new(p, IntentKind.SetProfile, p.Contains("silent") || p.Contains("battery") ? "silent" : p.Contains("balanced") ? "balanced" : "turbo"));
        foreach (var p in new[] { "Set screen brightness to 40%.", "Make brightness 70 percent.", "Brightness at 25%." })
            c.Add(new(p, IntentKind.SetBrightness, Number: p.Contains("40") ? 40 : p.Contains("70") ? 70 : 25));
        foreach (var p in new[] { "Change controller to mouse mode.", "I want mouse mode.", "Switch controller to gamepad.", "Use WASD controls." })
            c.Add(new(p, IntentKind.SetControllerMode, p.Contains("mouse") ? "mouse" : p.Contains("gamepad") ? "gamepad" : "wasd"));
        foreach (var g in new[] { "Forza Horizon 5", "Stardew Valley", "Celeste", "Halo Infinite" })
            c.Add(new($"Launch {g}.", IntentKind.LaunchGame, Game: g));
        c.Add(new("Import trailers for all my games.", IntentKind.ImportTrailer, "auto", Game: "*"));
        c.Add(new("Find the official trailer for Hades.", IntentKind.ImportTrailer, "auto", Game: "Hades"));
        c.Add(new("Download Steam trailer for Celeste.", IntentKind.ImportTrailer, "steam", Game: "Celeste"));
        c.Add(new("My trailers are not playing.", IntentKind.Diagnostics));
        c.Add(new("Why is streaming lagging?", IntentKind.Diagnostics));
        c.Add(new("Why is my controller not responding?", IntentKind.Diagnostics));
        c.Add(new("Optimize Hades for 60 FPS.", IntentKind.Optimize, Fps: 60, Game: "Hades"));
        c.Add(new("I want 2 hours of battery while playing Cyberpunk.", IntentKind.Optimize, Hours: 2, Game: "Cyberpunk"));
        c.Add(new("Best graphics at 45 FPS.", IntentKind.Optimize, Fps: 45));
        c.Add(new("Undo that.", IntentKind.Undo));
        c.Add(new("Save this configuration.", IntentKind.Remember));
        c.Add(new("Turn off Atmosphere.", IntentKind.Atmosphere));
        c.Add(new("What can you do?", IntentKind.Help));
        c.Add(new("What time is it?", IntentKind.LocalTime));
        c.Add(new("What is the time?", IntentKind.LocalTime));
        c.Add(new("What's the time?", IntentKind.LocalTime));
        c.Add(new("Good morning.", IntentKind.Greeting));
        c.Add(new("Switch to mouse mode.", IntentKind.SetControllerMode, "mouse"));
        c.Add(new("What happens if I set TDP to 18 watts?", IntentKind.Help));
        c.Add(new("Should I set brightness to 75 percent?", IntentKind.Help));
        c.Add(new("Do not launch Portal 2.", IntentKind.Clarify));
        c.Add(new("Please don't change my TDP to 12 watts.", IntentKind.Clarify));
        c.Add(new("Launch Portal 2 or play Terraria.", IntentKind.Clarify));
        c.Add(new("How do I launch Portal 2?", IntentKind.Help));
        c.Add(new("Why is the Steam trailer missing?", IntentKind.Help));
        c.Add(new("Tell me a story about Portal 2.", IntentKind.None));
        return c;
    }
}
