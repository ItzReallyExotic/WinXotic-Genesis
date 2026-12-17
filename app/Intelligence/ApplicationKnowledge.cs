namespace GHelper.Intelligence;

public sealed record KnowledgeEntry(string Id, string Title, string[] Keywords, string Description, string Destination, string[] Steps);

// Versioned local knowledge built from the actual WinXotic Genesis feature set.
public static class ApplicationKnowledge
{
    public const string Version = "1.0.1";

    public static readonly KnowledgeEntry[] Entries =
    [
        new("tdp", "TDP and power limits", ["tdp", "watts", "power limit", "watt", "spl", "sppt", "fppt", "power"],
            "TDP controls the processor power limit. Open Performance or the TDP card to choose a preset or a manual limit.",
            "performance", ["Open Performance from the side hub or the fullscreen Home.", "Select the TDP card.", "Choose a preset or set the manual watt value."]),
        new("profiles", "Performance profiles", ["profile", "performance mode", "silent", "balanced", "turbo", "battery saver", "mode"],
            "WinXotic has Silent, Balanced, Turbo and Manual performance profiles. Profiles set fan, power and platform behavior together.",
            "performance", ["Open Performance.", "Choose Silent for quiet or battery use, Balanced for daily play, or Turbo for maximum power."]),
        new("brightness", "Display brightness", ["brightness", "screen dim", "dim", "bright", "display"],
            "Brightness is controlled by the display brightness card and the brightness slider.",
            "display", ["Open Display or the Brightness card.", "Move the brightness slider to the required percent."]),
        new("refresh", "Refresh rate and display", ["refresh", "hz", "120", "60", "vrr", "freesync", "display mode", "resolution"],
            "Refresh rate, VRR, HDR and panel options are in the Display page.",
            "display", ["Open Display.", "Select the refresh rate or display option."]),
        new("controller", "Controller modes", ["controller", "gamepad", "mouse mode", "wasd", "desktop mode", "stick", "gamepad mode"],
            "The controller mode switches between Auto, Gamepad, WASD and Mouse. Mouse mode maps the controller to desktop input.",
            "controller", ["Open Controller.", "Select Auto, Gamepad, WASD or Mouse."]),
        new("streaming", "Streaming and PlayStation", ["stream", "streaming", "playstation", "ps5", "ps4", "remote play", "chiaki", "console"],
            "Streaming settings and PlayStation console connections are in the Streaming page.",
            "streaming", ["Open Streaming.", "Choose the streaming target or add a PlayStation console."]),
        new("library", "Game library", ["library", "games", "game", "launch", "play", "rom", "import game", "add game"],
            "The library stores installed games, ROMs, storefront entries and launch actions. Genesis opens the fullscreen library.",
            "library", ["Open Library from Genesis or the side hub.", "Select a game to play, view details or change its options."]),
        new("trailers", "Trailers and imports", ["trailer", "trailers", "youtube", "steam trailer", "import trailer", "video", "playnite", "recover trailer"],
            "Genesis imports trailers from YouTube, Steam or local files, recovers Playnite media, validates files and creates microtrailers.",
            "trailer_actions", ["Open Genesis and select a game.", "Choose Trailer actions.", "Choose Find Trailer Automatically, Import Steam Trailer, Import YouTube Trailer or Import Local Trailer."]),
        new("diagnostics", "Diagnostics and logs", ["diagnose", "diagnostic", "logs", "error", "problem", "stutter", "lag", "slow", "not working", "fps low", "battery drain"],
            "WinXotic diagnostics collect logs, hardware readings and application state. Intelligence can inspect them and suggest verified actions.",
            "diagnostics", ["Open Diagnostics to view logs and health checks.", "Ask Intelligence to diagnose a specific symptom."]),
        new("startup", "Startup and priority", ["startup", "boot", "launch at startup", "priority", "task scheduler", "hotkey"],
            "Startup and priority settings are in Settings. WinXotic uses one startup task and one installed copy.",
            "settings", ["Open Settings.", "Open Startup to change launch behavior."]),
        new("scaling", "Lossless Scaling", ["lossless", "scaling", "fsr", "rsr", "afmf", "frame generation", "upscaling"],
            "Scaling controls include Lossless Scaling, FSR, RSR and AFMF where the hardware supports them.",
            "performance", ["Open Performance or Scaling.", "Select the supported scaling option."]),
        new("atmosphere", "Atmosphere Engine", ["atmosphere", "rain", "snow", "weather", "environmental audio", "visual effects"],
            "The Atmosphere Engine is a separate planned WinXotic feature. The Intelligence action interface is ready, but the engine is not installed in this build.",
            "atmosphere", ["No action is available until the Atmosphere Engine is installed."]),
        new("intelligence", "WinXotic Intelligence", ["intelligence", "atomic core", "assistant", "voice", "microphone", "speak", "talk"],
            "WinXotic Intelligence is the local assistant. Atomic Core is its icon and shows idle, listening, thinking, speaking, executing, success and attention states.",
            "intelligence", ["Click Atomic Core in any hub.", "Type a request or use push-to-talk.", "Use Stop to cancel speech or inference."])
    ];

    public static IReadOnlyList<KnowledgeEntry> Search(string query, int max = 4)
    {
        string q = (query ?? "").ToLowerInvariant();
        return Entries.Select(e => (Entry: e, Score: e.Keywords.Count(k => q.Contains(k, StringComparison.OrdinalIgnoreCase)) * 10 +
                (q.Contains(e.Title, StringComparison.OrdinalIgnoreCase) ? 6 : 0)))
            .Where(x => x.Score > 0).OrderByDescending(x => x.Score).Take(max).Select(x => x.Entry).ToArray();
    }

    public static string PromptSummary() => string.Join("\n", Entries.Select(e => $"- {e.Title}: {e.Description} Destination: {e.Destination}."));
}
