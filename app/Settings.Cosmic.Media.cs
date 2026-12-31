using GHelper.Library;
using GHelper.UI;
using System.Diagnostics;
using Windows.Media.Control;

namespace GHelper;

public partial class SettingsForm
{
    private LibraryMediaQueue? backgroundMedia;

    private Action<string>? refreshRecompArtwork;
    private readonly HashSet<string> queuedRecomp = new(StringComparer.OrdinalIgnoreCase);

    private void QueueRecompMedia(IEnumerable<LibraryGame> games, GameLibrary library)
    {
        bool covers = AppConfig.IsNotFalse("cosmic_metadata_auto");
        bool trailers = AppConfig.IsNotFalse("cosmic_trailer_auto_download");
        if (backgroundMedia == null || (!covers && !trailers)) return;
        var states = library.States();
        var pending = games.Where(game =>
        {
            var metadata = states.GetValueOrDefault(game.Path)?.Metadata;
            return (covers && !File.Exists(CosmicArtwork.Slots(game.Path, CosmicArtwork.Kind.Cover)) ||
                trailers && (!OfflineTrailer.Available(metadata?.LocalVideo) || !OfflineTrailer.Available(metadata?.LocalMicroVideo)))
                && queuedRecomp.Add(game.Path);
        }).ToArray();
        if (pending.Length == 0) return;
        Logger.WriteLine($"Recomp media queue: {pending.Length} installed titles with missing artwork or trailers");
        backgroundMedia.Enqueue(pending, covers, trailers);
    }

    private async Task QueueInstalledRecompAsync(GameLibrary catalog)
    {
        if (!AppConfig.IsNotFalse("cosmic_metadata_auto") && !AppConfig.IsNotFalse("cosmic_trailer_auto_download")) return;
        try
        {
            var games = await Task.Run(() =>
            {
                var entries = RecompiledGameDiscovery.ScanDefault(CancellationToken.None).ToArray();
                var paths = entries.Select(e => e.Game.Path).ToHashSet(StringComparer.OrdinalIgnoreCase);
                foreach (var game in catalog.Import(entries.Select(e => e.Game)))
                    catalog.Save(game.Path, catalog.Get(game.Path) with { Platform = "Recompiled" });
                var states = catalog.States();
                return catalog.Games().Where(g => (paths.Contains(g.Path) ||
                    states.GetValueOrDefault(g.Path)?.Platform == "Recompiled") && File.Exists(g.Path)).ToArray();
            });
            if (!IsDisposed && !Disposing) QueueRecompMedia(games, catalog);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or ArgumentException or InvalidOperationException)
        { Logger.Capture("Installed Recomp media discovery", ex); }
    }

    private void AddCosmicSettings()
    {
        var catalog = new GameLibrary();
        backgroundMedia = new LibraryMediaQueue(catalog,
            message => fullscreenLibrary?.ShowMediaStatus(message),
            path =>
            {
                fullscreenLibrary?.RefreshMedia(path);
                refreshRecompArtwork?.Invoke(path);
            });
        Disposed += (_, _) => backgroundMedia.Dispose();
        // Defer the first catalog snapshot until the startup message loop is running.
        var start = new System.Windows.Forms.Timer { Interval = 1000 };
        start.Tick += async (_, _) =>
        {
            start.Dispose();
            if (AppConfig.IsNotFalse("cosmic_trailer_auto_download") && !AppConfig.Is("cosmic_trailer_backfill_v4"))
            {
                backgroundMedia.Enqueue(catalog.Games().OrderByDescending(game => File.Exists(catalog.Get(game.Path).Metadata?.LocalVideo)),
                    false, true, start: false, micro: true);
                AppConfig.Set("cosmic_trailer_backfill_v4", 1);
            }
            await QueueInstalledRecompAsync(catalog);
            backgroundMedia.ResumeWork();
        };
        start.Start();
        AddCosmicAction(HudPage.Settings, HudGlyph.Settings, "Customize sidebar", EditSidebarLayout,area:SettingsArea.Look);
        AddCosmicAction(HudPage.Settings, HudGlyph.Settings, "Restore default sidebar layout", RestoreDefaultSidebarLayout,area:SettingsArea.Look);
        var overlayInGames = new CheckBox { Text = "Limit hardware overlay to games", AutoSize = true, Checked = AppConfig.IsOverlayGameOnly() };
        overlayInGames.CheckedChanged += (_, _) =>
        {
            if (overlayInGames.Checked != AppConfig.IsOverlayGameOnly()) ToggleOverlayGameOnly();
        };
        var alwaysOnTop = new CheckBox { Text = "Always on Top", AutoSize = true, Checked = AppConfig.IsNotFalse(HudAlwaysOnTopKey) };
        alwaysOnTop.CheckedChanged += (_, _) =>
        {
            AppConfig.Set(HudAlwaysOnTopKey, alwaysOnTop.Checked ? 1 : 0);
            RefreshHudTopMost();
        };
        var compatibility = new CheckBox
        {
            Text = "Anti-Cheat Compatibility Mode", AutoSize = true, Checked = AppConfig.Is(AppConfig.AntiCheatMode)
        };
        compatibility.CheckedChanged += (_, _) =>
        {
            AppConfig.Set(AppConfig.AntiCheatMode, compatibility.Checked ? 1 : 0);
            Program.allyControl?.UpdateFrameMonitoring();
            if (compatibility.Checked)
            {
                Program.hardwareOverlay?.StopOverlay();
                QuickResumeSession.Current?.Resume();
            }
            else if (AppConfig.IsOverlay()) Program.hardwareOverlay?.StartOverlay();
            VisualiseOverlay();
            SetContextMenu();
        };
        AddHudSection(CosmicStack(alwaysOnTop, overlayInGames, compatibility), HudPage.Settings, HudGlyph.Settings, "HUD and overlay",area:SettingsArea.Advanced);

        var spotify = new CheckBox { Text = "Show Spotify widget", AutoSize = true, Checked = AppConfig.IsNotFalse("cosmic_spotify_widget") };
        spotify.CheckedChanged += (_, _) =>
        {
            AppConfig.Set("cosmic_spotify_widget", spotify.Checked ? 1 : 0);
            QueueHudLayout();
        };
        var rescan = new CheckBox { Text = "Rescan saved ROM folders on open", AutoSize = true, Checked = AppConfig.Is("cosmic_rescan_roms") };
        rescan.CheckedChanged += (_, _) => AppConfig.Set("cosmic_rescan_roms", rescan.Checked ? 1 : 0);
        var media = CosmicControl("Media and metadata", () => LibraryTrailer.Configure(this, queue: backgroundMedia));
        var trailers = CosmicControl("Trailer Settings", () => LibraryTrailer.Configure(this, true, backgroundMedia));
        AddHudSection(CosmicStack(trailers, media, rescan, spotify), HudPage.Settings, HudGlyph.Media, "Library and media",area:SettingsArea.Media);
    }

    private void AddSessionWidget(string name, string applicationId, Action open)
    {
        var track = CreateHudLabel($"Open {name} to see what's playing", 9, HudMuted);
        track.Height = HudPixels(32);
        track.AutoEllipsis = true;
        GlobalSystemMediaTransportControlsSessionManager? manager = null;
        GlobalSystemMediaTransportControlsSession? session = null;
        var transport = new MediaTransport();
        MediaControls displayed = default;

        static MediaControls ControlsFor(GlobalSystemMediaTransportControlsSession? player)
        {
            var info = player?.GetPlaybackInfo();
            if (info?.Controls is not { } controls) return default;
            return new(info.PlaybackStatus == GlobalSystemMediaTransportControlsSessionPlaybackStatus.Playing,
                controls.IsPlayEnabled, controls.IsPauseEnabled, controls.IsPlayPauseToggleEnabled,
                controls.IsPreviousEnabled, controls.IsNextEnabled);
        }
        GlobalSystemMediaTransportControlsSession? Selected() => manager == null ? null :
            MediaTransport.Unique(manager.GetSessions(), item => item.SourceAppUserModelId, applicationId);

        var play = CreateHudLink("Play / Pause", $"{name} play or pause");
        var previous = CreateHudLink("Previous", $"{name} previous track");
        var next = CreateHudLink("Next", $"{name} next track");
        var buttonRow = new TableLayoutPanel { ColumnCount = 3, RowCount = 1, Height = HudPixels(35), Margin = Padding.Empty };
        foreach (var button in new[] { previous, play, next })
        {
            button.Enabled = false;
            button.Dock = DockStyle.Fill;
            buttonRow.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100f / 3));
            buttonRow.Controls.Add(button);
        }
        var panel = CosmicStack(track, buttonRow, CosmicControl($"Open {name}", open));

        void Clear(string message)
        {
            session = null;
            displayed = default;
            track.Text = message;
            play.Enabled = previous.Enabled = next.Enabled = false;
        }

        async Task RefreshAsync()
        {
            if (panel.IsDisposed || !panel.Visible || transport.Begin() is not int ticket) return;
            try
            {
                using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(5));
                manager ??= await GlobalSystemMediaTransportControlsSessionManager.RequestAsync()
                    .AsTask(timeout.Token).WaitAsync(timeout.Token);
                if (panel.IsDisposed || !transport.Current(ticket)) return;
                var player = Selected();
                if (player == null)
                {
                    Clear($"Open one {name} session and play a track");
                    return;
                }
                var song = await player.TryGetMediaPropertiesAsync().AsTask(timeout.Token).WaitAsync(timeout.Token);
                if (panel.IsDisposed || !panel.Visible || !transport.Current(ticket)) return;
                if (Selected() != player)
                {
                    Clear($"{name} session changed. Refreshing...");
                    return;
                }
                session = player;
                displayed = ControlsFor(player);
                track.Text = song == null || string.IsNullOrWhiteSpace(song.Title)
                    ? $"{name} track title unavailable"
                    : string.IsNullOrWhiteSpace(song.Artist) ? song.Title : $"{song.Title} \u00b7 {song.Artist}";
                play.Text = displayed.Playing ? "Pause" : "Play";
                play.Enabled = displayed.Primary != MediaOperation.None;
                previous.Enabled = displayed.Previous;
                next.Enabled = displayed.Next;
            }
            catch (Exception ex)
            {
                manager = null;
                if (panel.IsDisposed || !transport.Current(ticket)) return;
                Logger.WriteLine("Media widget: " + ex.GetType().Name);
                Clear($"{name} playback status is unavailable");
            }
            finally { transport.End(); }
        }

        async Task CommandAsync(MediaOperation action)
        {
            if (panel.IsDisposed || !panel.Visible || session is not { } player ||
                transport.Begin() is not int ticket) return;
            try
            {
                if (Selected() != player || !ControlsFor(player).Allows(action, displayed))
                {
                    Clear($"{name} playback changed. Refreshing...");
                    return;
                }
                using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(5));
                var request = action switch
                {
                    MediaOperation.Play => player.TryPlayAsync(),
                    MediaOperation.Pause => player.TryPauseAsync(),
                    MediaOperation.Toggle => player.TryTogglePlayPauseAsync(),
                    MediaOperation.Previous => player.TrySkipPreviousAsync(),
                    MediaOperation.Next => player.TrySkipNextAsync(),
                    _ => throw new InvalidOperationException("Unsupported media command.")
                };
                bool accepted = await request.AsTask(timeout.Token).WaitAsync(timeout.Token);
                if (panel.IsDisposed || !transport.Current(ticket)) return;
                if (!accepted)
                {
                    Clear($"{name} did not accept that control.");
                    return;
                }
            }
            catch (Exception ex)
            {
                manager = null;
                Logger.WriteLine("Media widget control: " + ex.GetType().Name);
                if (!panel.IsDisposed && transport.Current(ticket)) Clear(ex is OperationCanceledException
                    ? $"{name} control timed out. Check playback before retrying." : $"{name} playback control is unavailable.");
                return;
            }
            finally { transport.End(); }
            await RefreshAsync();
        }

        play.Click += async (_, _) => await CommandAsync(displayed.Primary);
        previous.Click += async (_, _) => await CommandAsync(MediaOperation.Previous);
        next.Click += async (_, _) => await CommandAsync(MediaOperation.Next);
        var timer = new System.Windows.Forms.Timer { Interval = 2500 };
        timer.Tick += async (_, _) => await RefreshAsync();
        panel.VisibleChanged += async (_, _) =>
        {
            timer.Enabled = panel.Visible;
            if (panel.Visible) await RefreshAsync();
            else
            {
                transport.Hide();
                if (!panel.IsDisposed && !panel.Disposing) Clear($"Open {name} to see what's playing");
            }
        };
        panel.Disposed += (_, _) => timer.Dispose();
        AddHudSection(panel, HudPage.Media, HudGlyph.Media, name);
    }

    private void OpenSpotify()
    {
        try
        {
            Process.Start(new ProcessStartInfo("spotify:") { UseShellExecute = true });
        }
        catch (System.ComponentModel.Win32Exception)
        {
            OpenCosmicTarget("https://open.spotify.com/");
        }
    }
}
