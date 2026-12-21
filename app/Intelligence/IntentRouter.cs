using System.Globalization;
using System.Text.RegularExpressions;

namespace GHelper.Intelligence;

public enum IntentKind
{
    None, Navigate, LaunchGame, SetTdp, SetProfile, SetBrightness, SetControllerMode,
    SetRefreshRate, Telemetry, ImportTrailer, Diagnostics, Optimize, Undo, Remember, Atmosphere, Help, Greeting, LocalTime, Clarify
}

public sealed record Intent(IntentKind Kind, string Text, string? Game = null, string? Destination = null,
    int? Number = null, int? Fps = null, double? Hours = null, string? Mode = null, string? Source = null,
    string? Graphics = null, string? Topic = null);

// Deterministic first-pass router for common WinXotic commands. The local model handles open-ended
// language and explanations; this router keeps hardware and navigation actions predictable.
public static class IntentRouter
{
    private static readonly Regex NumberRegex = new(@"(\d+(?:\.\d+)?)", RegexOptions.Compiled);

    public static Intent Parse(string raw, string? selectedGame, string hub)
    {
        var intent = ParseCore(raw, selectedGame, hub);
        string normalized = GameMatcher.StripFiller(raw ?? "").Trim().Replace('’', '\'').ToLowerInvariant();
        if (IsNegated(normalized))
            return new Intent(IntentKind.Clarify, raw ?? "");
        if (intent.Kind is IntentKind.LaunchGame or IntentKind.SetTdp or IntentKind.SetProfile
            or IntentKind.SetBrightness or IntentKind.SetControllerMode or IntentKind.SetRefreshRate
            or IntentKind.ImportTrailer or IntentKind.Undo or IntentKind.Remember)
        {
            if (Regex.IsMatch(normalized, @"^(what|what's|why|how|when|where|who|which|should|would i|can i|could i|is|are|does|do i|explain|tell me about|show me how)\b"))
                return new Intent(IntentKind.Help, raw!, Destination: GuessDestination(normalized), Topic: normalized);
            if (Regex.IsMatch(normalized, @"\b(or|and then|instead of)\b.*\b(launch|start|play|run|set|switch|change|import|download)\b"))
                return new Intent(IntentKind.Clarify, raw!);
        }
        return intent;
    }

    internal static bool IsNegated(string text) =>
        Regex.IsMatch(text, @"\b(do not|don['’]?t|never|not going to|stop trying to|without)\s+(?:please\s+)?(?:launch|play|open|start|run|switch|enable|disable|change|set|turn|import|download|delete|undo|save|apply|lower|raise|limit|load)\w*\b",
            RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);

    private static Intent ParseCore(string raw, string? selectedGame, string hub)
    {
        // Conversational filler such as "All right," or "hey" must not stop a clear command.
        string text = Regex.Replace(GameMatcher.StripFiller((raw ?? "").Trim()).ToLowerInvariant(), @"\s+", " ");
        if (text.Length == 0) return new Intent(IntentKind.None, raw ?? "");
        // A time question must never enter fuzzy library matching or a second ASR pass.
        if (Regex.IsMatch(text.TrimEnd('.', '?', '!'), @"^(?:(?:can|could) you (?:tell me )?)?(?:what time (?:is it|it is)|what is the time|what's the time)(?: again| right now| please)?$"))
            return new Intent(IntentKind.LocalTime, raw!);
        string game = string.IsNullOrWhiteSpace(selectedGame) ? "this game" : selectedGame!.Trim();

        if (HasAny(text, "undo", "revert", "roll back", "rollback", "restore previous", "restore my previous", "cancel the last change", "undo everything"))
            return new Intent(IntentKind.Undo, raw!);

        if (HasAny(text, "remember these settings", "remember this", "remember the settings", "remember my settings", "save this profile", "save these settings", "save this configuration", "save configuration", "save current settings", "keep these settings for next time"))
            return new Intent(IntentKind.Remember, raw!);

        if (HasAny(text, "give me a thunderstorm", "make the rain heavier", "turn down the thunder", "make it nighttime", "switch to rainy night", "switch back to live weather", "weather outside", "atmosphere", "make it rain", "make it snow", "weather effects", "environmental audio", "turn off atmosphere", "enable snow", "reduce visual effects"))
            return new Intent(IntentKind.Atmosphere, raw!, Topic: text);

        if (IsOptimize(text))
            return ParseOptimize(raw!, text, game);

        if (text.Contains("trailer") || text.Contains("trailers"))
        {
            if (HasAny(text, "how do i", "how to", "where do i", "where is", "show me how"))
                return new Intent(IntentKind.Navigate, raw!, Destination: "trailer_actions", Topic: text);
            if (HasAny(text, "import", "find", "download", "get ", "fix", "missing", "recover", "official", "steam", "youtube", "playnite", "add "))
                return ParseTrailer(raw!, text, game);
        }

        if (IsControllerMode(text, out string? controllerMode))
            return new Intent(IntentKind.SetControllerMode, raw!, Mode: controllerMode);

        if ((text.Contains("brightness") || text.Contains("dim ")) && TryPercent(text, out int brightness))
            return new Intent(IntentKind.SetBrightness, raw!, Number: brightness);

        if (TryTdp(text, out int watts))
            return new Intent(IntentKind.SetTdp, raw!, Number: watts);

        if (TryProfile(text, out string? profile))
            return new Intent(IntentKind.SetProfile, raw!, Mode: profile);

        if (TryRefreshRate(text, out int hz))
            return new Intent(IntentKind.SetRefreshRate, raw!, Number: hz);

        if (IsTelemetryQuery(text))
            return new Intent(IntentKind.Telemetry, raw!, Topic: text);

        if (TryNavigate(text, out string? destination, out bool explainOnly))
        {
            if (explainOnly) return new Intent(IntentKind.Help, raw!, Destination: destination, Topic: text);
            return new Intent(IntentKind.Navigate, raw!, Destination: destination, Topic: text);
        }

        if (IsDiagnostics(text))
            return new Intent(IntentKind.Diagnostics, raw!, Topic: text);

        if (TryLaunch(text, out string? launchGame))
            return new Intent(IntentKind.LaunchGame, raw!, Game: launchGame);

        if (HasAny(text, "hello", "hi ", "hey ", "good morning", "good evening") || text.TrimEnd('.', '!', '?') is "hi" or "hey" or "hello")
            return new Intent(IntentKind.Greeting, raw!);

        if (HasAny(text, "help", "what can you do", "what does", "explain", "how does", "how do i", "how to", "show me how", "understand this", "what is this", "what is that"))
            return new Intent(IntentKind.Help, raw!, Topic: text, Destination: GuessDestination(text));

        return new Intent(IntentKind.None, raw!);
    }

    private static bool IsOptimize(string text)
    {
        if (HasAny(text, "optimize", "optimise", "best graphics", "best performance", "balance between graphics", "battery last", "battery to last", "battery life while", "battery while playing", "hours of battery", "hours while playing", "graphics and battery", "fps with", "fps and battery"))
            return true;
        if (text.Contains("fps") && HasAny(text, "play", "want", "give me", "best", "graphics", "battery", "target", "run ")) return true;
        return false;
    }

    private static Intent ParseOptimize(string raw, string text, string selected)
    {
        int? fps = null;
        var fm = Regex.Match(text, @"(\d+)\s*(?:fps|frames per second|frames)");
        if (fm.Success && int.TryParse(fm.Groups[1].Value, out int f)) fps = f;
        double? hours = null;
        var hm = Regex.Match(text, @"(?:battery|last|runtime|for)\D{0,24}?(\d+(?:\.\d+)?|one|two|three|four|five|six|seven|eight|nine|ten|an?|half an?)\s*(?:hours?|hrs?|h)\b");
        if (!hm.Success) hm = Regex.Match(text, @"(\d+(?:\.\d+)?)\s*(?:hours?|hrs?)\b");
        if (hm.Success) hours = ParseNumberWord(hm.Groups[1].Value);
        string graphics = "balanced";
        if (HasAny(text, "best graphics", "max graphics", "maximum graphics", "highest graphics", "best quality", "ultra")) graphics = "best";
        else if (HasAny(text, "low graphics", "performance graphics", "lowest graphics", "fastest")) graphics = "low";
        string game = selected;
        var gm = Regex.Match(text, @"(?:optimize|optimise|playing|play|launch)\s+(?:the\s+game\s+|game\s+)?([a-z0-9][a-z0-9 :'\-\.]+?)(?=\s+(?:at|for|with|to|but|and|while|so|on)\b|$)");
        if (gm.Success)
        {
            string candidate = CleanGame(gm.Groups[1].Value);
            if (!IsGeneric(candidate)) game = candidate;
        }
        if (game == "this game" && selected != "this game") game = selected;
        return new Intent(IntentKind.Optimize, raw, Game: game, Fps: fps, Hours: hours, Graphics: graphics);
    }

    private static Intent ParseTrailer(string raw, string text, string selected)
    {
        string source = text.Contains("steam") ? "steam" : text.Contains("youtube") || text.Contains("you tube") ? "youtube" : "auto";
        bool batch = HasAny(text, "all my games", "entire library", "whole library", "every game", "all games", "my library", "all trailers", "entire collection", "steam trailers", "youtube trailers", "missing trailers", "recover missing");
        string game = selected;
        if (batch) game = "*";
        else
        {
            var m = Regex.Match(text, @"(?:official\s+)?(?:steam\s+|youtube\s+)?trailers?\s+(?:for|of)\s+(?:the\s+game\s+)?(.+)$");
            if (m.Success) game = CleanGame(m.Groups[1].Value);
            else
            {
                m = Regex.Match(text, @"(?:import|find|download|get|add|recover)\s+(?:the\s+)?(?:official\s+)?(?:steam\s+|youtube\s+)?trailer\s+(?:for\s+)?(.+)$");
                if (m.Success) game = CleanGame(m.Groups[1].Value);
            }
            if (string.IsNullOrWhiteSpace(game) || game is "this" or "it" or "the game" or "my game" or "this game") game = selected;
            if (game.Contains("this game") || game.Contains("my game")) game = selected;
        }
        return new Intent(IntentKind.ImportTrailer, raw, Game: game, Source: source);
    }

    private static bool IsDiagnostics(string text) =>
        text.StartsWith("why ") || HasAny(text, "diagnose", "diagnostic", "troubleshoot", "what is wrong", "what's wrong",
            "stuttering", "stutter", "fps low", "low fps", "battery draining", "draining quickly", "controller not responding",
            "trailers not playing", "trailers are not playing", "trailer not playing", "trailer is not playing", "streaming lagging", "stream lag", "taking too long to load",
            "tdp displaying incorrectly", "menu lagging", "game lagging", "lagging", "not working properly");

    private static bool IsControllerMode(string text, out string? mode)
    {
        mode = null;
        if (HasAny(text, "mouse mode", "desktop mode", "controller to mouse", "switch to mouse", "switch me to mouse", "use mouse mode", "controller as mouse"))
        { mode = "mouse"; return true; }
        
        if (HasAny(text, "wasd mode", "keyboard mode", "switch to wasd", "use wasd", "controller to wasd", "set controller to wasd"))
        { mode = "wasd"; return true; }
        if (HasAny(text, "gamepad mode", "controller mode to gamepad", "switch to gamepad", "use gamepad", "controller to gamepad", "set controller to gamepad"))
        { mode = "gamepad"; return true; }
        if (HasAny(text, "auto controller", "controller mode to auto", "switch controller to auto", "controller to auto", "set controller to auto"))
        { mode = "auto"; return true; }
        return false;
    }

    private static bool TryPercent(string text, out int percent)
    {
        percent = 0;
        var m = Regex.Match(text, @"(\d{1,3})\s*(?:%|percent|per cent)");
        if (!m.Success) m = Regex.Match(text, @"brightness\s*(?:to|at)?\s*(\d{1,3})");
        return m.Success && int.TryParse(m.Groups[1].Value, out percent) && percent is >= 0 and <= 100;
    }

    private static bool TryTdp(string text, out int watts)
    {
        watts = 0;
        if (!HasAny(text, "tdp", "power limit", "watt", "watts", "power to", "limit to", "spl", "sppt", "fppt")) return false;
        var m = Regex.Match(text, @"(\d{1,3})\s*(?:w|watts?|watt)\b");
        if (!m.Success) m = Regex.Match(text, @"(?:tdp|power limit|limit|set power|power)\s*(?:to|at|=)?\s*(\d{1,3})\b");
        if (!m.Success || !int.TryParse(m.Groups[1].Value, out watts)) return false;
        return watts is >= 5 and <= 50;
    }

    private static bool TryProfile(string text, out string? profile)
    {
        profile = null;
        if (!HasAny(text, "profile", "performance mode", "power mode", "mode to", "switch to", "set mode", "set it to", "put it in", "maximum performance", "max performance", "max out", "full power", "turbo mode", "silent mode", "balanced mode", "quiet mode", "low power mode", "battery saver")) return false;
        if (HasAny(text, "battery saver", "silent", "quiet", "low power", "eco")) { profile = "silent"; return true; }
        if (HasAny(text, "balanced", "normal", "default", "standard")) { profile = "balanced"; return true; }
        if (HasAny(text, "turbo", "max performance", "maximum performance", "max out", "performance mode", "full power")) { profile = "turbo"; return true; }
        if (text.Contains("manual")) { profile = "manual"; return true; }
        return false;
    }

    private static bool TryRefreshRate(string text, out int hz)
    {
        hz = 0;
        if (!HasAny(text, "refresh rate", "refresh", "hz", "hertz")) return false;
        if (HasAny(text, "where do i", "where is", "how do i", "how to", "what is the refresh rate")) return false;
        var m = Regex.Match(text, @"(\d{2,3})\s*(?:hz|hertz)\b");
        if (!m.Success) m = Regex.Match(text, @"refresh(?:\s+rate)?\s*(?:to|at|=)\s*(\d{2,3})\b");
        return m.Success && int.TryParse(m.Groups[1].Value, out hz) && hz is >= 30 and <= 360;
    }

    private static bool IsTelemetryQuery(string text)
    {
        if (HasAny(text, "how does the battery work", "where do i", "where is", "set my tdp", "set tdp", "change tdp", "change my tdp", "limit power")) return false;
        if (HasAny(text, "battery percentage", "battery percent", "battery level", "battery status", "current battery", "battery reading", "check battery", "check the battery", "report battery", "what is my battery", "what's my battery", "how much battery", "battery left", "show battery", "show my battery")) return true;
        if (HasAny(text, "performance telemetry", "power telemetry", "current telemetry", "report telemetry", "show telemetry", "system telemetry", "telemetry")) return true;
        if (HasAny(text, "current tdp", "current power limit", "what is my tdp", "what's my tdp", "what is the tdp", "what's the tdp", "check tdp", "check the tdp", "report tdp", "show tdp", "show my tdp", "tdp status", "how many watts am i using", "what wattage", "power usage")) return true;
        return false;
    }

    private static bool TryNavigate(string text, out string? destination, out bool explainOnly)
    {
        destination = null; explainOnly = false;
        bool nav = HasAny(text, "where do i", "where is", "where can i", "where are my", "take me to", "go to", "open ", "show me my", "show me the", "show me ", "show me where", "navigate to", "bring me to", "switch to the", "help me connect", "connect to my playstation", "connect to playstation", "connect to my ps5", "connect to ps5", "i want to change", "i want to open", "i want to go to", "i need the", "can you open", "can you take me");
        bool how = HasAny(text, "how do i", "how to", "show me how", "help me understand", "what does", "explain", "what is this", "what is that");
        if (!nav && !how) return false;
        destination = GuessDestination(text);
        if (destination == null) return false;
        if (how && !HasAny(text, "take me", "go to", "open ", "navigate to", "bring me", "connect to my playstation", "connect to playstation", "connect to my ps5", "connect to ps5")) explainOnly = true;
        if (HasAny(text, "how do i", "how to", "show me how") && destination is "trailer_actions" or "performance" or "display" or "controller" or "streaming" or "library") explainOnly = !HasAny(text, "connect to my playstation", "connect to playstation", "connect to my ps5", "connect to ps5");
        return true;
    }

    public static string? GuessDestination(string text)
    {
        if (HasAny(text, "this screen", "current screen", "this interface", "this page", "this button", "this feature", "this menu")) return "current";
        if (HasAny(text, "trailer", "trailers", "youtube", "playnite")) return "trailer_actions";
        if (HasAny(text, "tdp", "performance", "power limit", "fan", "profile", "scaling", "lossless", "fsr", "afmf", "rsr", "frame generation")) return "performance";
        if (HasAny(text, "fullscreen home", "full-screen home", "console home", "home screen", "home")) return "home";
        if (HasAny(text, "fullscreen", "full-screen", "library", "my games", "game list", "browse games")) return "library";
        if (HasAny(text, "brightness", "refresh", "display", "resolution", "hdr", "vrr", "screen")) return "display";
        if (HasAny(text, "controller", "gamepad", "mouse mode", "wasd", "stick")) return "controller";
        if (HasAny(text, "streaming", "stream", "playstation", "ps5", "ps4", "remote play", "chiaki", "console")) return "streaming";
        if (HasAny(text, "diagnostic", "diagnostics", "logs", "health")) return "diagnostics";
        if (HasAny(text, "startup", "hotkey", "priority", "settings")) return "settings";
        if (HasAny(text, "games", "my games")) return "library";
        if (HasAny(text, "side hub", "side hud", "hud", "sidebar")) return "side_hub";
        if (HasAny(text, "intelligence", "atomic core", "assistant")) return "intelligence";
        if (HasAny(text, "atmosphere", "rain", "snow", "weather")) return "atmosphere";
        return null;
    }

    private static bool TryLaunch(string text, out string? game)
    {
        game = null;
        var m = Regex.Match(text, @"^(?:please\s+)?(?:launch|start|play|run|open|boot up|boot|fire up|load up|put on|let'?s play|let'?s launch|i want to play|i wanna play|i'd like to play|can you launch|can you start|can you open)\s+(?:the\s+game\s+|game\s+|app\s+)?(.+)$");
        if (!m.Success) return false;
        string candidate = CleanGame(m.Groups[1].Value);
        if (candidate.Length == 0 || IsGeneric(candidate)) return false;
        if (HasAny(candidate, "settings", "library", "trailer", "streaming", "performance", "display", "controller", "diagnostic", "intelligence", "atmosphere", "profile", "mode", "tdp", "brightness", "voice", "microphone")) return false;
        game = candidate;
        return true;
    }

    private static string CleanGame(string value)
    {
        string s = value.Trim().TrimEnd('.', '!', '?', ',', ';', ':');
        s = Regex.Replace(s, @"^(?:the\s+)?(?:game|app)\s+", "");
        s = Regex.Replace(s, @"\s+(?:please|now|for me|right now)$", "");
        return s.Trim();
    }

    private static bool IsGeneric(string value) => value is "" or "game" or "my game" or "this game" or "it" or "the game" or "something" or "a game" or "my library" or "library";

    private static double ParseNumberWord(string value)
    {
        if (double.TryParse(value, NumberStyles.Float, CultureInfo.InvariantCulture, out double n)) return n;
        return value switch
        {
            "one" or "an" or "a" => 1, "two" => 2, "three" => 3, "four" => 4, "five" => 5,
            "six" => 6, "seven" => 7, "eight" => 8, "nine" => 9, "ten" => 10,
            "half an" or "half a" => 0.5, _ => 1
        };
    }

    private static bool HasAny(string text, params string[] values) => values.Any(v => text.Contains(v, StringComparison.OrdinalIgnoreCase));
}
