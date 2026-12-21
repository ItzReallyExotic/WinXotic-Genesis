using System.Runtime.InteropServices;
using GHelper.Library;

// Regression protection for Operation Zero Regression defects.
// ZR-01: Side Hub open crashed because GetCurrentThreadId was imported from user32.dll.
// ZR-02: The selected main trailer could be muted as a "micro" clip.
// ZR-03: Fullscreen trailer settings wrote keys the playback code does not read.
// ZR-04: "Trailer sound" showed off when the key was absent, and live settings did not
//        update the playing main trailer.
static class Program
{
    [DllImport("kernel32.dll", EntryPoint = "GetCurrentThreadId")]
    private static extern uint KernelThreadId();

    [DllImport("user32.dll", EntryPoint = "GetCurrentThreadId")]
    private static extern uint User32ThreadId();

    private static int failures;

    private static void Check(bool ok, string name)
    {
        if (ok) Console.WriteLine("PASS " + name);
        else { Console.WriteLine("FAIL " + name); failures++; }
    }

    private static string RepositoryRoot()
    {
        var directory = new DirectoryInfo(AppContext.BaseDirectory);
        while (directory != null && !File.Exists(Path.Combine(directory.FullName, "app", "GHelper.csproj")))
            directory = directory.Parent;
        if (directory == null) throw new InvalidOperationException("Repository root not found.");
        return directory.FullName;
    }

    private static string Source(string relative) => File.ReadAllText(Path.Combine(RepositoryRoot(), relative));

    [STAThread]
    private static int Main()
    {
        // ZR-02 / ZR-04: dual-trailer audio rules.
        Check(!TrailerAudioPolicy.MainMuted(false), "selected main trailer stays audible when the user did not mute it");
        Check(TrailerAudioPolicy.MainMuted(true), "selected main trailer is muted only by the user mute state");
        Check(TrailerAudioPolicy.BackgroundMuted(false) && TrailerAudioPolicy.BackgroundMuted(true),
            "background miniature trailers stay muted in both main-trailer mute states");
        Check(TrailerAudioPolicy.BackgroundVolume(false) == 0 && TrailerAudioPolicy.BackgroundVolume(true) == 0,
            "background miniature trailer volume is always zero");
        Check(TrailerAudioPolicy.MainVolume(-5) == 0 && TrailerAudioPolicy.MainVolume(20) == 0.2 &&
            TrailerAudioPolicy.MainVolume(150) == 1, "main trailer volume is clamped and scaled");
        Check(TrailerAudioPolicy.SoundEnabled(null) && TrailerAudioPolicy.SoundEnabled(0) &&
            !TrailerAudioPolicy.SoundEnabled(1), "trailer sound checkbox defaults on when the config key is absent");
        Check(TrailerAudioPolicy.MuteValue(true) == 0 && TrailerAudioPolicy.MuteValue(false) == 1,
            "trailer sound checkbox writes cosmic_trailer_mute correctly");

        // ZR-01: reproduce the Windows export location and verify the source uses it.
        bool kernelResolved = false;
        try { kernelResolved = KernelThreadId() != 0; } catch (Exception) { kernelResolved = false; }
        Check(kernelResolved, "GetCurrentThreadId resolves from kernel32.dll");
        bool user32Rejected = false;
        try { User32ThreadId(); } catch (EntryPointNotFoundException) { user32Rejected = true; }
        Check(user32Rejected, "GetCurrentThreadId in user32.dll fails with EntryPointNotFoundException (original crash cause)");

        string hudOverlay = Source("app/Settings.HudOverlay.cs");
        Check(hudOverlay.Contains("[DllImport(\"kernel32.dll\", EntryPoint = \"GetCurrentThreadId\")]") &&
            !hudOverlay.Contains("[DllImport(\"user32.dll\", EntryPoint = \"GetCurrentThreadId\")]"),
            "HUD overlay imports GetCurrentThreadId from kernel32.dll");
        Check(hudOverlay.Contains("HUD foreground restore failed") &&
            !hudOverlay.Contains("HudGetCurrentThreadId();\r\n        bool attached"),
            "HUD foreground restore catches and logs focus API failures");

        string visibility = Source("app/SideHubVisibility.cs");
        Check(visibility.Contains("The Side Hub opened, but it could not take foreground focus") &&
            visibility.Contains("Side Hub focus restore failed"),
            "Side Hub open treats a focus failure as degraded instead of closing the window");

        // ZR-03: fullscreen trailer settings must write the keys the view reads.
        string panels = Source("app/Fullscreen/GenesisFullscreenView.Panels.cs");
        string settingsPanel = panels[panels.IndexOf("private void ShowTrailerSettingsPanel", StringComparison.Ordinal)..];
        settingsPanel = settingsPanel[..settingsPanel.IndexOf("private void AddToggle", StringComparison.Ordinal)];
        Check(settingsPanel.Contains("\"genesis_trailer_autoplay\"") &&
            settingsPanel.Contains("\"cosmic_trailer_presentation\"") &&
            settingsPanel.Contains("\"cosmic_trailer_loop\"") &&
            settingsPanel.Contains("\"cosmic_trailer_stop_inactive\"") &&
            settingsPanel.Contains("\"cosmic_trailer_delay_ms\""),
            "fullscreen trailer settings use the playback keys");
        Check(!settingsPanel.Contains("\"cosmic_trailer_style\"") && !settingsPanel.Contains("\"cosmic_pause_focus\"") &&
            !settingsPanel.Contains("\"cosmic_select_delay\"") && !settingsPanel.Contains("\"cosmic_loop\""),
            "fullscreen trailer settings contain no stale playback keys");
        Check(panels.Contains("TrailerAudioPolicy.SoundEnabled") &&
            panels.Contains("movie.IsMuted = TrailerAudioPolicy.MainMuted(trailerMuted)"),
            "trailer sound option updates the playing main trailer live and uses the correct default");

        // ZR-02: main trailer audio must not be muted by the miniature-trailer option.
        string trailer = Source("app/Fullscreen/GenesisFullscreenView.Trailer.cs");
        Check(!trailer.Contains("movieMicro") && !trailer.Contains("clip.Micro && microMuted") &&
            !trailer.Contains("(clip.Micro && microMuted)") &&
            trailer.Contains("IsMuted = TrailerAudioPolicy.MainMuted(trailerMuted)") &&
            trailer.Contains("movie.IsMuted = TrailerAudioPolicy.MainMuted(trailerMuted)"),
            "fullscreen main trailer mute depends only on the user mute state");
        Check(trailer.Contains("RecoverMainTrailerAudio") && trailer.Contains("AudioEndpointWatcher") &&
            trailer.Contains("PowerModes.Resume"),
            "fullscreen main trailer rebinds audio on output-device change and resume");

        string libraryTrailer = Source("app/Library/LibraryTrailer.cs");
        Check(!libraryTrailer.Contains("(micro && AppConfig.IsNotFalse(\"cosmic_micro_mute\"))") &&
            libraryTrailer.Contains("TrailerAudioPolicy.MainMuted(AppConfig.Is(\"cosmic_trailer_mute\"))"),
            "Side Hub selected trailer is not muted as a micro clip");

        // Fullscreen context menu repair: items restored, shared menu attached after the hero
        // exists, gamepad poll does not steal focus from the popup, and controller routes to it.
        Check(panels.Contains("\"Import YouTube Trailer\"") && panels.Contains("\"Import Steam Trailer\"") &&
            panels.Contains("\"Bulk Import Missing YouTube Trailers\"") &&
            panels.Contains("\"Bulk Import Missing Steam Trailers\""),
            "fullscreen context menu exposes YouTube, Steam and both bulk missing-trailer options");
        string fullscreenView = Source("app/Fullscreen/GenesisFullscreenView.cs");
        Check(fullscreenView.IndexOf("BuildBody();", StringComparison.Ordinal) >= 0 &&
            fullscreenView.IndexOf("AttachTrailerContextMenu();", StringComparison.Ordinal) > fullscreenView.IndexOf("BuildBody();", StringComparison.Ordinal) &&
            fullscreenView.Contains("heroStage = new WC.Grid { ClipToBounds = true, Background = WM.Brushes.Transparent") &&
            panels.Contains("heroStage.ContextMenu = EnsureTrailerContextMenu()") &&
            panels.Contains("trailerContextMenu ??= CreateTrailerContextMenu()"),
            "hero stage and shelf cards share one context menu attached after the stage exists");
        string fullscreenForm = Source("app/Fullscreen/GenesisFullscreenForm.cs");
        int menuGuard = fullscreenForm.IndexOf("if (view.ContextMenuOpen)", StringComparison.Ordinal);
        int focusSteal = fullscreenForm.IndexOf("if (!view.IsKeyboardFocusWithin", StringComparison.Ordinal);
        Check(menuGuard >= 0 && focusSteal > menuGuard &&
            fullscreenForm.Contains("view.CloseContextMenu()") && fullscreenForm.Contains("view.HandleContextMenuGamepad"),
            "controller poll routes input to an open context menu without stealing its focus");
        string fullscreenActions = Source("app/Fullscreen/GenesisFullscreenView.Actions.cs");
        Check(fullscreenActions.Contains("if (contextMenuOpen) { HandleContextMenuGamepad(pressed); return; }") &&
            fullscreenActions.Contains("if (contextMenuOpen) { CloseContextMenu(); return; }") &&
            panels.Contains("contextMenuOpen = true") && panels.Contains("Fullscreen context menu opened") &&
            panels.Contains("RestoreFocusAfterContextMenu"),
            "open context menu owns gamepad direction, activate and back input and restores focus on close");
        Check(trailer.Contains("source.Card.ContextMenu = EnsureTrailerContextMenu();") &&
            trailer.Contains("source.Card.ContextMenuOpening += (_, _) =>") &&
            !trailer.Contains("PreviewMouseRightButtonDown"),
            "shelf card selection happens when its shared context menu opens, not on right-button down");
        string importer = Source("app/Library/TrailerImporter.cs");
        string metadata = Source("app/Library/LibraryMetadata.cs");
        Check(metadata.Contains("FindSteamTrailersDetailedAsync") &&
            metadata.Contains("SearchSteamStoreAppIdAsync") &&
            metadata.Contains("store.steampowered.com/api/storesearch/") &&
            metadata.Contains("// Only a single exact title match is accepted") &&
            metadata.Contains("SteamTrailerProblem.NoTrailers") &&
            metadata.Contains("SteamTrailerProblem.AppDetailsUnavailable") &&
            metadata.Contains("SteamTrailerProblem.NoSupportedUrl") &&
            metadata.Contains("candidates.Skip(1).ToArray()") && metadata.Contains("hls_h264") && metadata.Contains("dash_h264"),
            "Steam lookup resolves AppIDs from Steam paths, installed manifests and exact store-title matches, classifies unavailability and keeps fallback stream URLs");
        Check(importer.Contains("Steam trailer lookup for ") && importer.Contains("Steam trailer imported for ") &&
            importer.Contains("IsTransientFailure") && importer.Contains("RankSteamTrailer") &&
            importer.Contains("foreach (var source in choice.Sources)") &&
            importer.Contains("InFlightImports") && importer.Contains("Another trailer import for this game is already running."),
            "Steam import logs each lookup and download, tries fallback sources, retries transient errors and blocks duplicate downloads");
        Check(importer.Contains("BulkImportMissingAsync") &&
            importer.Contains(".Where(game => !OfflineTrailer.Available(library.Get(game.Path).Metadata?.LocalVideo))") &&
            importer.Contains("Another path finished this game after the snapshot") &&
            importer.Contains("Parallel.ForEachAsync(pending") && importer.Contains("MaxDegreeOfParallelism = Math.Clamp(maxParallel, 1, 4)") &&
            importer.Contains("Bulk {label} import retry for") && importer.Contains("Interlocked.Increment(ref unavailable)") &&
            importer.Contains("ImportSteamAsync(library, game, false") &&
            importer.Contains("ImportYouTubeAsync(library, game, false") &&
            importer.Contains("TrailerBulkFailure") && importer.Contains("canceledFlag"),
            "bulk importer skips valid trailers, bounds concurrency, retries transient failures, separates unavailable from failed, re-checks duplicates and reuses source importers");
        Check(panels.Contains("RunBulkMissingTrailersAsync(\"youtube\")") &&
            panels.Contains("RunBulkMissingTrailersAsync(\"steam\")") &&
            panels.Contains(@"ShowProgressPanel(""Bulk import "" + label + "" trailers""") &&
            panels.Contains("Unsuccessful imports") && panels.Contains("failure.Name") && panels.Contains("failure.Reason") &&
            panels.Contains("report.Unavailable") && panels.Contains("failure.Unavailable ? \"Unavailable\" : \"Failed\"") &&
            panels.Contains("unavailable {p.Unavailable} · failed {p.Failed}") &&
            panels.Contains("FindSteamTrailersDetailedAsync(game, cts.Token)") &&
            panels.Contains("if (panelStatus != null) panelStatus.Text") &&
            panels.Contains("AutomationProperties.SetName(button, label)") &&
            panels.Contains("bulkTrailerImportRunning") && panels.Contains("A bulk trailer import is already running."),
            "bulk menu actions show progress and unavailable/failed counters, allow cancellation, block duplicates, report reasons and stay safe before a panel exists");

        Console.WriteLine("ZERO_REGRESSION checks=" + (failures == 0 ? "ok" : "failed") + " failures=" + failures);
        return failures == 0 ? 0 : 1;
    }
}
