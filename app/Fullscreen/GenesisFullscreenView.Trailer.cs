using GHelper.UI;
using W = System.Windows;
using WC = System.Windows.Controls;
using WCP = System.Windows.Controls.Primitives;
using WM = System.Windows.Media;
using WMA = System.Windows.Media.Animation;
using WIn = System.Windows.Input;
using WTh = System.Windows.Threading;
using WShapes = System.Windows.Shapes;

namespace GHelper.Library;

internal partial class GenesisFullscreenView
{
    private sealed class ShelfSource
    {
        public WC.Button Card { get; }
        public WC.Grid Art { get; }
        public WC.Image Cover { get; }
        public WC.TextBlock Caption { get; }
        public LibraryGame Game { get; set; }
        public int Offset { get; }

        public ShelfSource(WC.Button card, WC.Grid art, WC.Image cover, WC.TextBlock caption, LibraryGame game, int offset)
        {
            Card = card;
            Art = art;
            Cover = cover;
            Caption = caption;
            Game = game;
            Offset = offset;
        }
    }
    private sealed record CarouselItem(WC.Button Card, int Offset);

    // Miniature players are keyed by game path, not by card, so a trailer follows its cover when
    // the carousel selection shifts and never restarts just because another game was selected.
    private readonly Dictionary<string, WC.MediaElement> shelfPlayers = new(StringComparer.OrdinalIgnoreCase);
    private readonly List<ShelfSource> shelfSources = new();
    private readonly List<CarouselItem> shelfCards = [];
    private WC.Button? shelfCenter;
    private Action<int>? shelfStep;
    private WTh.DispatcherTimer? shelfSyncTimer;
    private WC.Grid? shelfViewport;
    private WC.Canvas? shelfTrack;
    private WM.TranslateTransform? shelfTransform;
    private double shelfSlotWidth;
    private double shelfTranslation;
    private double shelfVelocity;
    private long shelfLastTime;
    private bool shelfPointerDown, shelfDragging;
    private double shelfDownX, shelfDownY;
    private WTh.DispatcherTimer? momentumTimer;
    private int momentumTarget = -1;
    private int shelfVisibleCount = 5;

    private WC.MediaElement? movie;
    private WC.Grid? movieFrame;
    private WC.Border? movieGlow;
    private Action? releaseFrame;
    private LibraryGame? movieGame;
    private OfflineTrailer currentClip;
    private (LibraryGame Game, OfflineTrailer Clip, TimeSpan Position)? inactiveClip;
    private LibraryMetadata? currentMeta;
    private bool trailerPaused, fallbackTried;
    private WTh.DispatcherTimer? seekTimer, dwellTimer;
    private Helpers.AudioEndpointWatcher? trailerAudioWatcher;
    private Microsoft.Win32.PowerModeChangedEventHandler? trailerPowerHandler;
    private TimeSpan pendingTrailerSeek;

    private Form? boundTop;
    private EventHandler? ownerActivated, ownerDeactivated;

    internal void BindOwnerEvents()
    {
        if (closed || host.IsDisposed) return;
        var next = !host.Visible ? null : host.TopLevel ? host : host.Parent?.FindForm();
        if (boundTop == next) return;
        UnbindOwnerEvents();
        boundTop = next;
        if (boundTop == null) return;
        ownerActivated = (_, _) => SetActive(true);
        ownerDeactivated = (_, _) =>
        {
            if (boundTop == null || !AtmosphereHub.Owns(boundTop)) SetActive(false);
        };
        boundTop.Activated += ownerActivated;
        boundTop.Deactivate += ownerDeactivated;
        if (boundTop.ContainsFocus) SetActive(true);
    }

    internal void UnbindOwnerEvents()
    {
        if (boundTop != null && ownerActivated != null) boundTop.Activated -= ownerActivated;
        if (boundTop != null && ownerDeactivated != null) boundTop.Deactivate -= ownerDeactivated;
        boundTop = null;
        ownerActivated = ownerDeactivated = null;
    }

    // ---------- Scene, poster and hero trailer playback ----------

    private void ShowSceneArt(LibraryGame game, int generation)
    {
        Backdrop.Source = null;
        if (scenic != null) scenic.Source = null;
        LoadGameArt(Backdrop, game, 1280, CosmicArtwork.Kind.Banner, generation);
        if (scenic != null) LoadGameArt(scenic, game, 1280, CosmicArtwork.Kind.Banner, generation);
    }

    private void ShowPoster(LibraryGame game, int generation)
    {
        ClearHero();
        var poster = new WC.Image
        {
            Stretch = WM.Stretch.Uniform, HorizontalAlignment = W.HorizontalAlignment.Center,
            VerticalAlignment = W.VerticalAlignment.Center, IsHitTestVisible = false
        };
        videoHost!.Children.Add(poster);
        LoadGameArt(poster, game, 800, CosmicArtwork.Kind.Cover, generation);
    }

    private OfflineTrailer PreferredClip(LibraryMetadata? meta)
    {
        int pref = Math.Clamp(AppConfig.Get("cosmic_trailer_presentation", 0), 0, 3);
        if (pref == 3) return default;
        if (pref == 2) return OfflineTrailer.Resolve(meta, 2);
        if (pref == 1) return OfflineTrailer.Resolve(meta, 1);
        return OfflineTrailer.Resolve(meta, 0);
    }

    private void ScheduleAutoTrailer()
    {
        int ticket = ++autoTicket;
        if (closed || !started || !trailerAuto || trailersPaused || !active || launching) return;
        var game = Current;
        if (game == null) return;
        _ = Dispatcher.InvokeAsync(async () =>
        {
            await Task.Delay(165);
            if (ticket != autoTicket || closed || !active || movie != null || Current?.Path != game.Path) return;
            var meta = library.Get(game.Path).Metadata;
            var clip = PreferredClip(meta);
            if (clip.Path == null) { UpdateMovieButtons(); return; }
            fallbackTried = false;
            PlayClip(game, clip, true);
        });
    }

    private void PlayClip(LibraryGame game, OfflineTrailer clip, bool manual)
    {
        if (closed) return;
        if (clip.Path == null || !OfflineTrailer.Available(clip.Path))
        {
            Notify((clip.Micro ? "No micro preview" : "No full trailer") +
                " is available for " + game.Name + " yet. Use Trailers to " + (clip.Micro ? "generate one" : "fetch one") + ".");
            return;
        }
        StopMovie(false);
        trailersPaused = false;
        var meta = library.Get(game.Path).Metadata;
        int generation = ++heroGeneration;
        ShowSceneArt(game, generation);
        currentClip = clip;
        currentMeta = meta;
        movieGame = game;
        trailerPaused = false;
        pendingTrailerSeek = TimeSpan.Zero;

        var video = new WC.MediaElement
        {
            LoadedBehavior = WC.MediaState.Manual, UnloadedBehavior = WC.MediaState.Manual,
            Volume = TrailerAudioPolicy.MainVolume(trailerVolume),
            IsMuted = TrailerAudioPolicy.MainMuted(trailerMuted),
            Stretch = WM.Stretch.Uniform, Opacity = 0
        };
        movie = video;
        var frame = new WC.Grid
        {
            HorizontalAlignment = W.HorizontalAlignment.Center, VerticalAlignment = W.VerticalAlignment.Center
        };
        var glow = new WC.Border
        {
            Background = new WM.VisualBrush(video) { Stretch = WM.Stretch.UniformToFill },
            Opacity = .19, IsHitTestVisible = false, RenderTransformOrigin = new W.Point(.5, .5),
            RenderTransform = new WM.ScaleTransform(1.08, 1.08)
        };
        movieFrame = frame;
        movieGlow = glow;
        videoHost!.Children.Clear();
        videoHost.Children.Add(glow);
        videoHost.Children.Add(frame);
        frame.Children.Add(video);

        video.MediaOpened += (_, _) =>
        {
            if (movie != video) return;
            if (pendingTrailerSeek > TimeSpan.Zero)
            {
                try { video.Position = pendingTrailerSeek; } catch (InvalidOperationException) { }
                pendingTrailerSeek = TimeSpan.Zero;
            }
            FitActiveVideo();
            var fade = new WMA.DoubleAnimation(0, 1, TimeSpan.FromMilliseconds(200))
            {
                EasingFunction = new WMA.QuadraticEase { EasingMode = WMA.EasingMode.EaseOut }
            };
            video.BeginAnimation(W.UIElement.OpacityProperty, fade);
            StartMicroDwell(game, clip, video);
        };
        video.MediaFailed += (_, _) =>
        {
            if (movie != video) return;
            var fallback = clip.Alternate(meta);
            if (fallback.Path != null && !fallback.Path.Equals(clip.Path, StringComparison.OrdinalIgnoreCase) &&
                !fallbackTried && clip.Next == null)
            {
                fallbackTried = true;
                PlayClip(game, fallback, manual);
            }
            else
            {
                StopMovie(false);
                ShowPoster(game, ++heroGeneration);
                if (stateText != null) stateText.Text = "Playback failed — showing static cover";
                Notify("Trailer playback failed for " + game.Name + ". Check the decoder or choose another local MP4.");
            }
        };
        video.MediaEnded += (_, _) =>
        {
            if (movie != video) return;
            if (clip.Micro)
            {
                // Micro previews loop in place unless a full trailer follow-up takes over.
                video.Position = TimeSpan.Zero;
                video.Play();
            }
            else if (trailerLoop)
            {
                video.Position = TimeSpan.Zero;
                video.Play();
            }
            else
            {
                StopMovie(false);
                ShowPoster(game, ++heroGeneration);
                Notify("Trailer finished: " + game.Name);
            }
        };
        releaseFrame = () =>
        {
            videoHost!.Children.Remove(glow);
            videoHost.Children.Remove(frame);
            frame.Children.Remove(video);
        };
        if (seekSlider != null) { seekSlider.Tag = true; seekSlider.Maximum = 1; seekSlider.Value = 0; seekSlider.Tag = null; }
        TrackPosition(video, seekSlider!, timeText!);
        video.Source = new Uri(clip.Path);
        video.Play();
        Logger.WriteLine($"Trailer playback started for {game.Name} ({(clip.Micro ? "micro" : "full")}): {clip.Path}");
        UpdateMovieButtons();
        MotionState();
    }

    private void StartMicroDwell(LibraryGame game, OfflineTrailer clip, WC.MediaElement video)
    {
        if (!clip.Micro || clip.Next == null || !OfflineTrailer.Available(clip.Next)) return;
        dwellTimer?.Stop();
        int dwell = Math.Clamp(AppConfig.Get("cosmic_micro_dwell", 7), 2, 30);
        var timer = dwellTimer = new WTh.DispatcherTimer { Interval = TimeSpan.FromSeconds(dwell) };
        timer.Tick += (_, _) =>
        {
            timer.Stop();
            if (dwellTimer == timer) dwellTimer = null;
            if (movie != video || movieGame != game || closed) return;
            if (OfflineTrailer.Available(clip.Next))
            {
                fallbackTried = false;
                PlayClip(game, new OfflineTrailer(clip.Next), false);
            }
        };
        timer.Start();
    }

    internal void FitActiveVideo()
    {
        if (movie == null || movieFrame == null || movieGlow == null || videoHost == null) return;
        int width = movie.NaturalVideoWidth, height = movie.NaturalVideoHeight;
        if (width <= 0 || height <= 0) return;
        double scale = Math.Min(videoHost.ActualWidth / width, videoHost.ActualHeight / height);
        if (double.IsNaN(scale) || scale <= 0) return;
        movieFrame.Width = scale * width;
        movieFrame.Height = scale * height;
        bool wide = videoHost.ActualWidth - movieFrame.Width > 4;
        bool tall = videoHost.ActualHeight - movieFrame.Height > 4;
        movie.OpacityMask = Fade(wide ? .11 : .018, false);
        movieFrame.OpacityMask = Fade(tall ? .11 : .022, true);
        movieGlow.Visibility = (wide || tall) && WM.RenderCapability.Tier >= 0x20000 ? W.Visibility.Visible : W.Visibility.Collapsed;
    }

    private static WM.Brush Fade(double edge, bool vertical)
    {
        var brush = new WM.LinearGradientBrush
        {
            StartPoint = new W.Point(0, 0), EndPoint = vertical ? new W.Point(0, 1) : new W.Point(1, 0)
        };
        brush.GradientStops.Add(new WM.GradientStop(WM.Colors.Transparent, 0));
        brush.GradientStops.Add(new WM.GradientStop(WM.Colors.White, edge));
        brush.GradientStops.Add(new WM.GradientStop(WM.Colors.White, 1 - edge));
        brush.GradientStops.Add(new WM.GradientStop(WM.Colors.Transparent, 1));
        brush.Freeze();
        return brush;
    }

    private void TrackPosition(WC.MediaElement video, WC.Slider seek, WC.TextBlock time)
    {
        seekTimer?.Stop();
        var timer = seekTimer = new WTh.DispatcherTimer { Interval = TimeSpan.FromMilliseconds(200) };
        long? stalledSince = null;
        bool retried = false, reported = false;
        timer.Tick += (_, _) =>
        {
            if (movie != video || movie == null) { timer.Stop(); return; }
            // A decoder can stall at zero without raising MediaFailed. Only retry
            // the current visible player, once. Respect pause, seek, launch and focus.
            if (reported || closed || !active || launching || trailersPaused || trailerPaused ||
                !host.Visible || host.WindowState == FormWindowState.Minimized || seek.IsMouseCaptureWithin ||
                video.Position > TimeSpan.Zero || video.Source == null)
                stalledSince = null;
            else
            {
                long now = Environment.TickCount64;
                stalledSince ??= now;
                if (now - stalledSince.Value >= 4000)
                {
                    stalledSince = null;
                    if (!retried)
                    {
                        retried = true;
                        RecoverMainTrailerAudio("decoder stalled at zero");
                        if (shelfPlayers.Count > 0 && shelfPlayers.Values.All(p => p.Position == TimeSpan.Zero))
                        {
                            StopShelf();
                            StartShelf();
                        }
                    }
                    else
                    {
                        reported = true;
                        Logger.WriteLine("Trailer decoder still at zero after rebind");
                        Notify("Trailer did not start. Check the media file or choose another trailer.");
                    }
                    return;
                }
            }
            if (!video.NaturalDuration.HasTimeSpan) return;
            var duration = video.NaturalDuration.TimeSpan;
            if (!seek.IsMouseCaptureWithin)
            {
                seek.Tag = true;
                seek.Maximum = Math.Max(1, duration.TotalSeconds);
                seek.Value = video.Position.TotalSeconds;
                seek.Tag = null;
            }
            time.Text = video.Position.ToString(@"mm\:ss") + " / " + duration.ToString(@"mm\:ss");
        };
        timer.Start();
    }

    internal void StopMovie(bool showPoster)
    {
        inactiveClip = null;
        if (dwellTimer != null) { dwellTimer.Stop(); dwellTimer = null; }
        if (seekTimer != null) { seekTimer.Stop(); seekTimer = null; }
        var old = movie;
        if (old != null) Logger.WriteLine("Trailer playback stopped" + (movieGame != null ? " for " + movieGame.Name : ""));
        movie = null;
        movieGame = null;
        movieFrame = null;
        movieGlow = null;
        currentClip = default;
        currentMeta = null;
        pendingTrailerSeek = TimeSpan.Zero;
        trailerPaused = false;
        fallbackTried = false;
        try { releaseFrame?.Invoke(); } catch { }
        releaseFrame = null;
        if (old != null)
        {
            try { old.Stop(); old.Close(); old.Source = null; } catch { }
        }
        if (videoHost != null) videoHost.Children.Clear();
        if (seekSlider != null) { seekSlider.Tag = true; seekSlider.Maximum = 1; seekSlider.Value = 0; seekSlider.Tag = null; }
        if (timeText != null) timeText.Text = "00:00";
        if (showPoster && Current is { } game) ShowPoster(game, ++heroGeneration);
        UpdateMovieButtons();
        MotionState();
    }

    private void UpdateMovieButtons()
    {
        if (pauseButton != null) pauseButton.IsEnabled = movie != null;
        if (stopButton != null) stopButton.IsEnabled = movie != null;
    }

    private void StopManual()
    {
        trailersPaused = true;
        StopMovie(false);
        if (Current is { } game) ShowPoster(game, ++heroGeneration);
        Notify("Trailer stopped");
    }

    private void PlayPreview()
    {
        if (Current is not { } game) return;
        var meta = library.Get(game.Path).Metadata;
        var clip = OfflineTrailer.Resolve(meta, 1, manual: true);
        if (clip.Path == null)
        {
            Notify("No local trailer is available for " + game.Name + " yet. Use Trailers to fetch or generate one.");
            return;
        }
        trailersPaused = false;
        fallbackTried = false;
        PlayClip(game, clip, true);
    }

    private void PlayFull()
    {
        if (Current is not { } game) return;
        var meta = library.Get(game.Path).Metadata;
        if (!OfflineTrailer.Available(meta?.LocalVideo))
        {
            Notify("No full trailer is available for " + game.Name + " yet. Use Trailers to fetch one.");
            return;
        }
        trailersPaused = false;
        fallbackTried = false;
        PlayClip(game, OfflineTrailer.Resolve(meta, 0, manual: true), true);
    }

    private void TogglePausePlay()
    {
        if (movie == null)
        {
            if (Current is not { } game) return;
            var clip = PreferredClip(library.Get(game.Path).Metadata);
            if (clip.Path == null)
            {
                Notify("No local trailer is available for " + game.Name + " yet. Use Trailers to fetch one.");
                return;
            }
            trailersPaused = false;
            fallbackTried = false;
            PlayClip(game, clip, true);
            return;
        }
        if (trailerPaused) { movie.Play(); trailerPaused = false; }
        else { movie.Pause(); trailerPaused = true; }
    }

    private void ToggleTrailerPlayback()
    {
        if (movie != null) { TogglePausePlay(); return; }
        TogglePausePlay();
    }

    private void ToggleMute()
    {
        trailerMuted = !trailerMuted;
        AppConfig.Set("cosmic_trailer_mute", trailerMuted ? 1 : 0);
        if (movie != null)
            movie.IsMuted = TrailerAudioPolicy.MainMuted(trailerMuted);
        UpdateTabs();
        Notify(trailerMuted ? "Trailer muted" : "Trailer sound on");
    }

    // ---------- Animated cover shelf (Genesis GameShelf / ShelfPlayback) ----------

    private string TrailerTip(LibraryGame item)
    {
        var meta = library.Get(item.Path).Metadata;
        if (OfflineTrailer.Available(meta?.LocalMicroVideo)) return "  /  Trailer preview";
        if (OfflineTrailer.Available(meta?.LocalVideo)) return "  /  Full trailer ready";
        return "  /  Artwork";
    }

    private void BuildShelf()
    {
        StopShelf();
        if (shelfHost == null) return;
        shelfHost.Children.Clear();
        shelfSources.Clear();
        shelfCards.Clear();
        shelfCenter = null;
        shelfStep = null;
        shelfViewport = null;
        shelfTrack = null;
        shelfTransform = null;
        shelfSlotWidth = 0;
        var games = filtered;
        if (games.Count == 0)
        {
            var empty = Label("No game covers in this view", 18, "#A9CCEA");
            empty.Margin = new W.Thickness(20, 40, 0, 0);
            shelfHost.Children.Add(empty);
            return;
        }
        int index = selectedIndex >= 0 && selectedIndex < games.Count ? selectedIndex : 0;
        int slots = shelfStyle == 2 ? 9 : 5;
        shelfVisibleCount = slots;
        void Select(int step)
        {
            if (closed || filtered.Count == 0) return;
            int chosen = ((selectedIndex + step) % filtered.Count + filtered.Count) % filtered.Count;
            if (chosen == selectedIndex) return;
            SelectIndex(chosen);
        }
        shelfStep = Select;

        var row = new WC.DockPanel { Height = 146, LastChildFill = true };
        foreach (int dir in new[] { -1, 1 })
        {
            var arrow = ActionButton(dir < 0 ? "‹" : "›", () => Select(dir));
            arrow.FontSize = 30;
            arrow.Width = 46;
            arrow.Padding = new W.Thickness(4);
            arrow.Margin = new W.Thickness(4, 26, 4, 26);
            arrow.VerticalAlignment = W.VerticalAlignment.Center;
            WC.DockPanel.SetDock(arrow, dir < 0 ? WC.Dock.Left : WC.Dock.Right);
            row.Children.Add(arrow);
            LiveButton(arrow);
        }
        var viewport = new WC.Grid { ClipToBounds = true, Background = WM.Brushes.Transparent };
        shelfViewport = viewport;
        row.Children.Add(viewport);
        var track = new WC.Canvas { ClipToBounds = false, Background = WM.Brushes.Transparent };
        shelfTrack = track;
        var translate = new WM.TranslateTransform();
        shelfTransform = translate;
        track.RenderTransform = translate;
        viewport.Children.Add(track);

        int count = Math.Min(slots, games.Count);
        int buffer = games.Count > 1 ? 4 : 0;
        int minBase = -count / 2;
        int maxBase = count - 1 - count / 2;
        var offsets = new List<int>();
        for (int offset = minBase; offset <= maxBase; offset++) offsets.Add(offset);
        for (int extra = 1; extra <= buffer; extra++)
        {
            offsets.Add(maxBase + extra);
            offsets.Add(minBase - extra);
        }
        foreach (int offset in offsets)
        {
            int gameIndex = CarouselPhysics.WrapIndex(index, games.Count, offset);
            var item = games[gameIndex];
            int cardOffset = offset;
            var card = ActionButton("Browse " + item.Name, () => { if (cardOffset == 0) _ = LaunchSelectedAsync(); else Select(cardOffset); });
            card.HorizontalContentAlignment = W.HorizontalAlignment.Stretch;
            card.VerticalContentAlignment = W.VerticalAlignment.Stretch;
            card.Padding = new W.Thickness(2);
            card.Margin = new W.Thickness(0);
            System.Windows.Automation.AutomationProperties.SetHelpText(card, item.Name + TrailerTip(item));
            card.Tag = "ShelfItem";
            card.IsTabStop = offset >= minBase && offset <= maxBase;
            track.Children.Add(card);

            var art = new WC.Grid { ClipToBounds = true, Background = ColorOf("#091422") };
            card.Content = art;
            var cover = new WC.Image { Stretch = WM.Stretch.UniformToFill, IsHitTestVisible = false };
            art.Children.Add(cover);
            LoadGameArt(cover, item, 480, CosmicArtwork.Kind.Cover);
            var caption = Label(item.Name, 16, "#EFF7FF");
            caption.TextTrimming = W.TextTrimming.CharacterEllipsis;
            caption.Margin = new W.Thickness(6, 3, 6, 4);
            art.Children.Add(new WC.Border
            {
                VerticalAlignment = W.VerticalAlignment.Bottom, Background = ColorOf("#D009122A"), Child = caption
            });
            var source = new ShelfSource(card, art, cover, caption, item, offset);
            shelfSources.Add(source);
            BindShelfCard(source);
            shelfCards.Add(new CarouselItem(card, offset));
            if (offset == 0) shelfCenter = card;
        }
        viewport.Loaded += (_, _) => { if (ReferenceEquals(shelfViewport, viewport)) ArrangeShelfCards(); };
        viewport.SizeChanged += (_, _) => { if (ReferenceEquals(shelfViewport, viewport)) ArrangeShelfCards(); };
        viewport.AddHandler(WIn.Mouse.PreviewMouseDownEvent, new WIn.MouseButtonEventHandler(ShelfPointerDown), true);
        viewport.AddHandler(WIn.Mouse.PreviewMouseMoveEvent, new WIn.MouseEventHandler(ShelfPointerMove), true);
        viewport.AddHandler(WIn.Mouse.PreviewMouseUpEvent, new WIn.MouseButtonEventHandler(ShelfPointerUp), true);
        viewport.PreviewMouseWheel += (_, e) =>
        {
            e.Handled = true;
            if (shelfDragging || momentumTimer != null) return;
            Select(-Math.Sign(e.Delta));
        };
        viewport.LostMouseCapture += (_, e) =>
        {
            if (ReferenceEquals(e.OriginalSource, viewport) && shelfDragging) FinishShelfDrag(true);
        };
        shelfHost.Children.Add(row);
        ArrangeShelfCards();
    }

    private void ArrangeShelfCards()
    {
        if (shelfViewport == null || shelfTrack == null) return;
        double width = shelfViewport.ActualWidth;
        if (double.IsNaN(width) || width <= 0) return;
        shelfSlotWidth = width / Math.Max(1, shelfVisibleCount);
        shelfTrack.Width = width;
        shelfTrack.Height = 146;
        foreach (var entry in shelfCards)
        {
            entry.Card.Width = Math.Max(40, shelfSlotWidth - 8);
            entry.Card.Height = 138;
            WC.Canvas.SetLeft(entry.Card, (shelfVisibleCount / 2 + entry.Offset) * shelfSlotWidth + 4);
            WC.Canvas.SetTop(entry.Card, 4);
        }
        UpdateCardTransforms();
    }

    private void UpdateCardTransforms()
    {
        if (shelfSlotWidth <= 0) return;
        double shift = shelfTranslation / shelfSlotWidth;
        foreach (var entry in shelfCards)
        {
            var card = entry.Card;
            double effective = entry.Offset + shift;
            bool center = Math.Abs(effective) < .5;
            card.Opacity = center ? 1 : .77;
            card.RenderTransformOrigin = new W.Point(.5, .5);
            if (center)
            {
                card.RenderTransform = null;
                card.BorderBrush = WM.Brushes.Cyan;
                card.BorderThickness = new W.Thickness(2);
            }
            else
            {
                var transform = new WM.TransformGroup();
                double scale = shelfStyle == 1 ? Math.Max(.72, .96 - .081 * Math.Abs(effective)) : .93;
                transform.Children.Add(new WM.ScaleTransform(scale, scale));
                if (shelfStyle == 1)
                {
                    transform.Children.Add(new WM.RotateTransform(Math.Clamp(effective, -4, 4) * 2.2));
                    double depth = Math.Min(Math.Abs(effective), 4);
                    transform.Children.Add(new WM.TranslateTransform(0, depth * depth * 1.4));
                }
                card.RenderTransform = transform;
                card.BorderBrush = (WM.Brush)FindResource("Edge");
                card.BorderThickness = new W.Thickness(1);
            }
        }
        // Visibility changes during drag, momentum and layout settle. Throttled sync starts newly
        // visible edge trailers and suspends only completely offscreen ones.
        ScheduleShelfSync(110);
    }

    private void ShelfPointerDown(object sender, WIn.MouseButtonEventArgs e)
    {
        if (e.ChangedButton != WIn.MouseButton.Left) return;
        if (closed || launching) return;
        if (momentumTimer != null)
        {
            InterruptMomentum();
            e.Handled = true;
            return;
        }
        shelfPointerDown = true;
        shelfDragging = false;
        var point = e.GetPosition(shelfViewport);
        shelfDownX = point.X;
        shelfDownY = point.Y;
        shelfTranslation = 0;
        shelfVelocity = 0;
        shelfLastTime = Environment.TickCount64;
    }

    private void ShelfPointerMove(object sender, WIn.MouseEventArgs e)
    {
        if (!shelfPointerDown || shelfViewport == null) return;
        if (e.LeftButton != WIn.MouseButtonState.Pressed) { if (shelfDragging) FinishShelfDrag(false); return; }
        var point = e.GetPosition(shelfViewport);
        double dx = point.X - shelfDownX;
        double dy = point.Y - shelfDownY;
        if (!shelfDragging)
        {
            if (!CarouselPhysics.IsDrag(dx, dy)) return;
            shelfDragging = true;
            shelfVelocity = 0;
            shelfLastTime = Environment.TickCount64;
            shelfViewport.CaptureMouse();
        }
        e.Handled = true;
        int buffer = filtered.Count > 1 ? Math.Min(4, filtered.Count - 1) : 0;
        double limit = CarouselPhysics.MaxDrag(shelfSlotWidth, buffer);
        double next = Math.Clamp(dx, -limit, limit);
        long now = Environment.TickCount64;
        long dt = now - shelfLastTime;
        if (dt > 90) shelfVelocity = 0;
        else if (dt > 0)
        {
            double instantaneous = Math.Clamp((next - shelfTranslation) / dt, -CarouselPhysics.MaxVelocity, CarouselPhysics.MaxVelocity);
            shelfVelocity = shelfVelocity * .65 + instantaneous * .35;
        }
        shelfLastTime = now;
        shelfTranslation = next;
        if (shelfTransform != null) shelfTransform.X = shelfTranslation;
        UpdateCardTransforms();
    }

    private void ShelfPointerUp(object sender, WIn.MouseButtonEventArgs e)
    {
        if (e.ChangedButton != WIn.MouseButton.Left) return;
        if (!shelfPointerDown) return;
        if (shelfDragging)
        {
            e.Handled = true;
            FinishShelfDrag(true);
            return;
        }
        shelfPointerDown = false;
    }

    private void FinishShelfDrag(bool release)
    {
        shelfPointerDown = false;
        shelfDragging = false;
        try { if (shelfViewport?.IsMouseCaptured == true) shelfViewport.ReleaseMouseCapture(); } catch { }
        if (!release || shelfSlotWidth <= 0 || filtered.Count == 0) { SnapShelfBack(); return; }
        long age = Environment.TickCount64 - shelfLastTime;
        double velocity = age > 90 ? 0 : shelfVelocity;
        int maxSteps = Math.Min(4, Math.Max(0, filtered.Count - 1));
        int steps = CarouselPhysics.Steps(shelfTranslation, velocity, shelfSlotWidth, maxSteps);
        int target = steps == 0 ? selectedIndex : CarouselPhysics.WrapIndex(selectedIndex, filtered.Count, steps);
        AnimateShelfSnap(steps, target);
    }

    private void SnapShelfBack()
    {
        StopMomentum();
        shelfTranslation = 0;
        if (shelfTransform != null) shelfTransform.X = 0;
        UpdateCardTransforms();
    }

    private void AnimateShelfSnap(int steps, int target)
    {
        StopMomentum();
        double from = shelfTranslation;
        double to = -steps * shelfSlotWidth;
        double duration = Math.Clamp(150 + Math.Abs(to - from) / Math.Max(1, shelfSlotWidth) * 55, 150, 260);
        long started = Environment.TickCount64;
        momentumTarget = steps == 0 ? -1 : target;
        var timer = new WTh.DispatcherTimer { Interval = TimeSpan.FromMilliseconds(15) };
        momentumTimer = timer;
        timer.Tick += (_, _) =>
        {
            double progress = Math.Clamp((Environment.TickCount64 - started) / duration, 0, 1);
            double eased = CarouselPhysics.EaseOut(progress);
            shelfTranslation = from + (to - from) * eased;
            if (shelfTransform != null) shelfTransform.X = shelfTranslation;
            UpdateCardTransforms();
            if (progress < 1) return;
            timer.Stop();
            if (ReferenceEquals(momentumTimer, timer)) momentumTimer = null;
            int destination = momentumTarget;
            momentumTarget = -1;
            shelfTranslation = 0;
            if (destination >= 0 && destination != selectedIndex && !closed) SelectIndex(destination);
            else
            {
                if (shelfTransform != null) shelfTransform.X = 0;
                UpdateCardTransforms();
            }
        };
        timer.Start();
    }

    private void InterruptMomentum()
    {
        int destination = momentumTarget;
        StopMomentum();
        shelfTranslation = 0;
        if (destination >= 0 && destination != selectedIndex && filtered.Count > 0 && !closed)
            SelectIndex(destination);
        else
        {
            if (shelfTransform != null) shelfTransform.X = 0;
            UpdateCardTransforms();
        }
    }

    private void StopMomentum()
    {
        if (momentumTimer != null) { momentumTimer.Stop(); momentumTimer = null; }
        momentumTarget = -1;
        try { if (shelfViewport?.IsMouseCaptured == true) shelfViewport.ReleaseMouseCapture(); } catch { }
        shelfDragging = false;
        shelfPointerDown = false;
        shelfVelocity = 0;
        ScheduleShelfSync(90);
    }

    private void BindShelfCard(ShelfSource source)
    {
        source.Card.ContextMenu = EnsureTrailerContextMenu();
        source.Card.ContextMenuOpening += (_, _) =>
        {
            if (source.Offset != 0) shelfStep?.Invoke(source.Offset);
        };
        source.Card.Unloaded += (_, _) =>
        {
            if (shelfPlayers.TryGetValue(source.Game.Path, out var player) && ReferenceEquals(player.Parent, source.Art))
                DropShelfPlayer(source.Game.Path);
        };
    }

    private void DropShelfPlayer(string path)
    {
        if (!shelfPlayers.Remove(path, out var player)) return;
        try
        {
            player.IsMuted = true;
            player.Volume = 0;
            player.Stop();
            player.Close();
            player.Source = null;
        }
        catch { }
        if (player.Parent is WC.Grid grid) grid.Children.Remove(player);
        MotionState();
    }

    private void StopShelf()
    {
        if (shelfSyncTimer != null) { shelfSyncTimer.Stop(); shelfSyncTimer = null; }
        StopMomentum();
        shelfTranslation = 0;
        if (shelfTransform != null) shelfTransform.X = 0;
        foreach (var path in shelfPlayers.Keys.ToArray()) DropShelfPlayer(path);
        SetShelfSound(null);
    }

    // Rebind fixed offset cards to the new selection without rebuilding cards or stopping any
    // visible miniature trailer. Existing players are detached briefly and reattached in SyncShelfPlayback.
    private void UpdateShelfSelection()
    {
        if (shelfSources.Count == 0 || filtered.Count == 0) { BuildShelf(); return; }
        foreach (var player in shelfPlayers.Values)
            if (player.Parent is WC.Grid grid) grid.Children.Remove(player);
        foreach (var source in shelfSources)
        {
            int gameIndex = CarouselPhysics.WrapIndex(selectedIndex, filtered.Count, source.Offset);
            var item = filtered[gameIndex];
            if (string.Equals(source.Game.Path, item.Path, StringComparison.OrdinalIgnoreCase)) continue;
            source.Game = item;
            source.Caption.Text = item.Name;
            System.Windows.Automation.AutomationProperties.SetHelpText(source.Card, item.Name + TrailerTip(item));
            System.Windows.Automation.AutomationProperties.SetName(source.Card, "Browse " + item.Name);
            LoadGameArt(source.Cover, item, 480, CosmicArtwork.Kind.Cover);
        }
        SyncShelfPlayback();
        ScheduleShelfSync(60);
    }

    private void SetShelfSound(WC.Button? hover) => RouteShelfAudio(hover?.IsMouseOver == true ? hover : null, active);

    private void RouteShelfAudio(WC.Button? hover, bool foreground)
    {
        // Only the selected game's main trailer may produce audio. Miniature previews stay muted.
        foreach (var player in shelfPlayers.Values) { player.IsMuted = true; player.Volume = 0; }
        if (movie != null) movie.IsMuted = TrailerAudioPolicy.MainMuted(trailerMuted);
    }

    // Windows can route a playing MediaElement to a stale audio session after the default
    // output device changes or after sleep. Rebind only the selected main trailer; the muted
    // background shelf players continue to run without audio.
    private void HookTrailerAudioRecovery()
    {
        try
        {
            trailerAudioWatcher = new Helpers.AudioEndpointWatcher(_ =>
                Dispatcher.BeginInvoke(new Action(() => RecoverMainTrailerAudio("output-device-changed"))));
        }
        catch (Exception ex) { Logger.WriteLine("Trailer audio watcher unavailable: " + ex.GetType().Name); }
        try
        {
            trailerPowerHandler = (_, e) =>
            {
                if (e.Mode == Microsoft.Win32.PowerModes.Resume)
                    Dispatcher.BeginInvoke(new Action(() => RecoverMainTrailerAudio("resume")));
            };
            Microsoft.Win32.SystemEvents.PowerModeChanged += trailerPowerHandler;
        }
        catch (Exception ex) { Logger.WriteLine("Trailer power watcher unavailable: " + ex.GetType().Name); }
    }

    private void UnhookTrailerAudioRecovery()
    {
        try { trailerAudioWatcher?.Dispose(); } catch { }
        trailerAudioWatcher = null;
        if (trailerPowerHandler != null)
        {
            try { Microsoft.Win32.SystemEvents.PowerModeChanged -= trailerPowerHandler; } catch { }
            trailerPowerHandler = null;
        }
    }

    private void RecoverMainTrailerAudio(string reason)
    {
        if (closed || movie == null || movieGame == null || trailerPaused || host.IsDisposed || !host.Visible) return;
        try
        {
            var source = movie.Source;
            if (source == null) return;
            var position = movie.Position;
            movie.Volume = TrailerAudioPolicy.MainVolume(trailerVolume);
            movie.IsMuted = TrailerAudioPolicy.MainMuted(trailerMuted);
            if (position > TimeSpan.Zero) pendingTrailerSeek = position;
            movie.Stop();
            movie.Source = null;
            movie.Source = source;
            movie.Play();
            Logger.WriteLine($"Trailer audio rebind ({reason}) for {movieGame.Name}: muted={movie.IsMuted} volume={trailerVolume}");
        }
        catch (Exception ex) when (ex is InvalidOperationException or System.Runtime.InteropServices.COMException or NotSupportedException)
        {
            Logger.WriteLine("Trailer audio rebind failed: " + ex.GetType().Name);
        }
    }

    private bool CanLoop() => !closed && shelfLoops && active && !launching &&
        shelfSources.Count > 0 && host.Visible && host.WindowState != FormWindowState.Minimized;

    private void ScheduleShelfSync(int delay, bool restart = false)
    {
        if (closed || !CanLoop()) return;
        if (shelfSyncTimer != null)
        {
            if (!restart) return;
            shelfSyncTimer.Stop();
            shelfSyncTimer = null;
        }
        var timer = new WTh.DispatcherTimer { Interval = TimeSpan.FromMilliseconds(Math.Max(0, delay)) };
        shelfSyncTimer = timer;
        timer.Tick += (_, _) =>
        {
            timer.Stop();
            if (ReferenceEquals(shelfSyncTimer, timer)) shelfSyncTimer = null;
            if (!closed) SyncShelfPlayback();
        };
        timer.Start();
    }

    private void StartShelf()
    {
        if (!CanLoop()) return;
        ScheduleShelfSync(70, true);
    }

    // Playback eligibility is actual viewport visibility (including partially visible edge cards),
    // never distance from the selected game. Every eligible cover starts its own muted loop at once.
    private void SyncShelfPlayback()
    {
        if (!CanLoop() || shelfViewport == null || shelfTrack == null || shelfSlotWidth <= 0) return;
        double width = shelfViewport.ActualWidth;
        if (double.IsNaN(width) || width <= 0) return;

        var eligible = new Dictionary<string, ShelfSource>(StringComparer.OrdinalIgnoreCase);
        foreach (var source in shelfSources)
        {
            if (source.Offset == 0) continue;
            if (!source.Card.IsVisible) continue;
            if (source.Card.Width <= 0) continue;
            double left = WC.Canvas.GetLeft(source.Card) + shelfTranslation;
            if (!CarouselPhysics.IsCardVisible(left, source.Card.Width, width)) continue;
            eligible.TryAdd(source.Game.Path, source);
        }

        foreach (var path in shelfPlayers.Keys.ToArray())
            if (!eligible.ContainsKey(path)) DropShelfPlayer(path);

        foreach (var (path, source) in eligible)
        {
            if (!shelfPlayers.TryGetValue(path, out var player))
            {
                var meta = library.Get(path).Metadata;
                var clip = OfflineTrailer.Resolve(meta, 1);
                string? clipPath = clip.Path;
                if (clipPath == null || !clip.Micro || !OfflineTrailer.Available(clipPath)) continue;
                try
                {
                    var created = new WC.MediaElement
                    {
                        LoadedBehavior = WC.MediaState.Manual, UnloadedBehavior = WC.MediaState.Manual,
                        Stretch = WM.Stretch.UniformToFill, Opacity = 0,
                        Volume = 0, IsMuted = true, IsHitTestVisible = false
                    };
                    bool CurrentPlayer() => shelfPlayers.TryGetValue(path, out var current) && ReferenceEquals(current, created);
                    created.MediaOpened += (_, _) =>
                    {
                        if (!CurrentPlayer()) return;
                        created.BeginAnimation(W.UIElement.OpacityProperty,
                            new WMA.DoubleAnimation(0, 1, TimeSpan.FromMilliseconds(320))
                            {
                                EasingFunction = new WMA.QuadraticEase { EasingMode = WMA.EasingMode.EaseInOut }
                            });
                    };
                    created.MediaEnded += (_, _) =>
                    {
                        if (!CurrentPlayer()) return;
                        created.Position = TimeSpan.Zero;
                        created.Play();
                    };
                    created.MediaFailed += (_, _) =>
                    {
                        if (!CurrentPlayer()) return;
                        DropShelfPlayer(path);
                    };
                    shelfPlayers[path] = created;
                    player = created;
                    if (shelfPlayers.Count == 1) MotionState();
                    source.Art.Children.Insert(1, created);
                    created.Source = new Uri(clipPath);
                    created.Play();
                    continue;
                }
                catch (Exception ex) when (ex is InvalidOperationException or ArgumentException or UriFormatException)
                {
                    if (shelfPlayers.TryGetValue(path, out var broken)) DropShelfPlayer(path);
                    continue;
                }
            }
            // Reattach a still-playing player to this game's current card without restarting it.
            if (player.Parent is WC.Grid old && !ReferenceEquals(old, source.Art)) old.Children.Remove(player);
            if (!ReferenceEquals(player.Parent, source.Art)) source.Art.Children.Insert(1, player);
            player.IsMuted = true;
            player.Volume = 0;
        }
        RouteShelfAudio(null, active);
    }

    // ---------- Genesis motion, aurora and live button feedback ----------

    private bool Animate => AppConfig.IsNotFalse("genesis_animations") && W.SystemParameters.ClientAreaAnimation;

    private void MotionState()
    {
        if (closed || Sky == null) return;
        bool should = Animate && active && host.Visible && host.WindowState != FormWindowState.Minimized &&
            movie == null && shelfPlayers.Count == 0;
        if (!should)
        {
            if (Sky.Children.Count > 0) Sky.Children.Clear();
            return;
        }
        if (Sky.Children.Count > 0) return;

        int limit = WM.RenderCapability.Tier >= 0x20000 ? 10 : 8;
        Aurora(Sky, limit, false);
        var rng = new Random(523);
        for (int i = 0; i < 3; i++)
        {
            var fog = new WShapes.Ellipse
            {
                Width = 1030, Height = 480,
                Fill = new WM.RadialGradientBrush(
                    (WM.Color)WM.ColorConverter.ConvertFromString(i == 1 ? "#32732CFC" : "#2602CBFE")!,
                    (WM.Color)WM.ColorConverter.ConvertFromString("#0002CBFE")!),
                IsHitTestVisible = false
            };
            WC.Canvas.SetLeft(fog, 100 + i * 470);
            WC.Canvas.SetTop(fog, i == 1 ? 365 : -177);
            Sky.Children.Add(fog);
            fog.CacheMode = new WM.BitmapCache(.375);
            var move = new WM.TranslateTransform();
            fog.RenderTransform = move;
            void Drift(W.DependencyProperty property, double from, double to, int seconds)
            {
                var timeline = new WMA.DoubleAnimation(from, to, TimeSpan.FromSeconds(seconds))
                {
                    AutoReverse = true, RepeatBehavior = WMA.RepeatBehavior.Forever,
                    EasingFunction = new WMA.SineEase { EasingMode = WMA.EasingMode.EaseInOut }
                };
                WMA.Timeline.SetDesiredFrameRate(timeline, limit);
                move.BeginAnimation(property, timeline);
            }
            Drift(WM.TranslateTransform.XProperty, -220, 185, 8 + i * 3);
            Drift(WM.TranslateTransform.YProperty, -60, 90, 6 + i);
            var stars = new WM.DrawingGroup();
            using (var dc = stars.Open())
            {
                for (int star = 0; star < (limit >= 18 ? 90 : 34); star++)
                {
                    double r = .65 + i * .38;
                    dc.DrawEllipse(star % 5 == 0 ? WM.Brushes.Aqua : WM.Brushes.White, null,
                        new W.Point(rng.Next(-80, 1760), rng.Next(-90, 1050)), r, r);
                }
            }
            stars.Freeze();
            var layer = new WC.Image
            {
                Source = new WM.DrawingImage(stars), Opacity = .19 + .10 * i,
                RenderTransform = move, Stretch = WM.Stretch.None, IsHitTestVisible = false
            };
            layer.CacheMode = new WM.BitmapCache(.375);
            Sky.Children.Add(layer);
        }
    }

    private static void Aurora(WC.Canvas parent, int fps, bool compact)
    {
        double width = compact ? 806 : 1672;
        var layer = new WC.Canvas { Width = width, Height = 941, ClipToBounds = true, IsHitTestVisible = false };
        parent.Children.Add(layer);
        for (int i = 0; i < (compact ? 2 : 4); i++)
        {
            double y = compact ? i == 0 ? 70 : 837 : i switch { 0 => 128, 1 => 436, 2 => 593, _ => 826 };
            var brush = new WM.LinearGradientBrush { StartPoint = new W.Point(0, 0), EndPoint = new W.Point(1, 0) };
            brush.GradientStops.Add(new WM.GradientStop(WM.Colors.Transparent, 0));
            brush.GradientStops.Add(new WM.GradientStop(WM.Colors.BlueViolet, .24));
            brush.GradientStops.Add(new WM.GradientStop(WM.Colors.Cyan, .49));
            brush.GradientStops.Add(new WM.GradientStop(WM.Colors.DeepSkyBlue, .66));
            brush.GradientStops.Add(new WM.GradientStop(WM.Colors.Transparent, 1));
            brush.Freeze();
            var band = new WC.Canvas { Width = 1100, Height = 144, CacheMode = new WM.BitmapCache(.85) };
            for (int n = 0; n < 8; n++)
            {
                var curve = new WM.PathGeometry();
                var path = new WM.PathFigure { StartPoint = new W.Point(0, 60 + n * 3) };
                path.Segments.Add(new WM.BezierSegment(
                    new W.Point(360, -50 + n * 12), new W.Point(510, 168 - n * 9),
                    new W.Point(1100, 35 + n * 3), true));
                curve.Figures.Add(path);
                curve.Freeze();
                band.Children.Add(new WShapes.Path
                {
                    Data = curve, Stroke = brush, StrokeThickness = n == 0 ? 3 : 1.35, Opacity = n == 0 ? .84 : .34
                });
            }
            var move = new WM.TranslateTransform();
            band.RenderTransform = move;
            WC.Canvas.SetLeft(band, compact ? -120 : i % 2 == 0 ? 360 : 110);
            WC.Canvas.SetTop(band, y - 68);
            band.Opacity = compact ? .48 : .49;
            layer.Children.Add(band);
            void Run(W.DependencyProperty axis, double a, double b, double secs)
            {
                var clock = new WMA.DoubleAnimation(a, b, TimeSpan.FromSeconds(secs))
                {
                    RepeatBehavior = WMA.RepeatBehavior.Forever, AutoReverse = true,
                    EasingFunction = new WMA.SineEase { EasingMode = WMA.EasingMode.EaseInOut }
                };
                WMA.Timeline.SetDesiredFrameRate(clock, fps);
                move.BeginAnimation(axis, clock);
            }
            Run(WM.TranslateTransform.XProperty, i % 2 == 0 ? -235 : 284, i % 2 == 0 ? 318 : -217, 4 + i * .72);
            Run(WM.TranslateTransform.YProperty, compact ? -3 : -19, compact ? 4 : 21, 2 + i * .75);
        }
        if (compact) return;
        for (int i = 0; i < 6; i++)
        {
            var streak = new WC.Border
            {
                Width = 98, Height = 2, CornerRadius = new W.CornerRadius(1),
                Background = new WM.LinearGradientBrush(
                    WM.Colors.Transparent, i % 2 == 0 ? WM.Colors.Aqua : WM.Colors.Violet, 0)
            };
            var shift = new WM.TranslateTransform();
            streak.RenderTransform = new WM.TransformGroup
            {
                Children = { shift, new WM.RotateTransform(-14) }
            };
            WC.Canvas.SetLeft(streak, 245 + i * 161);
            WC.Canvas.SetTop(streak, 254 + i * 47);
            layer.Children.Add(streak);
            var duration = TimeSpan.FromSeconds(3.6 + .41 * i);
            var travel = new WMA.DoubleAnimation(-60, 605, duration) { RepeatBehavior = WMA.RepeatBehavior.Forever };
            var fade = new WMA.DoubleAnimation(0, .85, duration / 2)
            {
                AutoReverse = true, RepeatBehavior = WMA.RepeatBehavior.Forever
            };
            WMA.Timeline.SetDesiredFrameRate(travel, fps);
            WMA.Timeline.SetDesiredFrameRate(fade, fps);
            shift.BeginAnimation(WM.TranslateTransform.XProperty, travel);
            streak.BeginAnimation(W.UIElement.OpacityProperty, fade);
        }
    }

    private void LiveButton(WC.Button button)
    {
        if (button.Tag is string tag && tag == "ShelfItem") return;
        button.RenderTransformOrigin = new W.Point(.5, .5);
        void Adjust()
        {
            if (!Animate || !button.IsLoaded) return;
            if (button.RenderTransform is WM.TransformGroup) return;
            var scale = button.RenderTransform as WM.ScaleTransform ?? new WM.ScaleTransform();
            button.RenderTransform = scale;
            double value = button.IsPressed ? .96 : button.IsKeyboardFocused ? 1.034 : button.IsMouseOver ? 1.019 : 1;
            var pulse = new WMA.DoubleAnimation(value, TimeSpan.FromMilliseconds(125))
            {
                EasingFunction = new WMA.QuadraticEase()
            };
            scale.BeginAnimation(WM.ScaleTransform.ScaleXProperty, pulse);
            scale.BeginAnimation(WM.ScaleTransform.ScaleYProperty, pulse);
        }
        button.IsKeyboardFocusedChanged += (_, _) =>
        {
            Adjust();
            if (button.IsKeyboardFocused && Animate)
                button.BeginAnimation(W.UIElement.OpacityProperty,
                    new WMA.DoubleAnimation(.63, 1, TimeSpan.FromMilliseconds(210))
                    {
                        FillBehavior = WMA.FillBehavior.Stop
                    });
        };
        button.MouseEnter += (_, _) => Adjust();
        button.MouseLeave += (_, _) => Adjust();
        button.PreviewMouseDown += (_, _) => Adjust();
        button.PreviewMouseUp += (_, _) => Adjust();
    }

    private void OnPreviewKeyDown(object sender, WIn.KeyEventArgs e)
    {
        if (closed) return;
        if (contextMenuOpen) return;
        if (panelOpen && e.Key == WIn.Key.Escape)
        {
            DismissPanel();
            e.Handled = true;
            return;
        }
        if (panelOpen && WIn.Keyboard.FocusedElement is WC.TextBox or WC.Slider)
            return;
        if (e.Key == WIn.Key.Escape)
        {
            if (WIn.Keyboard.FocusedElement == searchBox && !string.IsNullOrEmpty(searchBox?.Text))
            {
                searchBox!.Text = "";
                e.Handled = true;
                return;
            }
            e.Handled = true;
            RequestExit();
            return;
        }
        if (WIn.Keyboard.FocusedElement is WC.TextBox or WC.Slider) return;
        if (panelOpen) return;
        if (e.Key is WIn.Key.Left or WIn.Key.Right or WIn.Key.Up or WIn.Key.Down)
        {
            int direction = e.Key switch { WIn.Key.Up => 1, WIn.Key.Down => 2, WIn.Key.Left => 4, _ => 8 };
            RouteDirection(direction);
            e.Handled = true;
            return;
        }
        if (e.Key == WIn.Key.Space && WIn.Keyboard.FocusedElement is not WC.Button)
        {
            TogglePausePlay();
            e.Handled = true;
        }
    }

    internal void FocusFirst()
    {
        focusRegion = FocusRegion.Carousel;
        _ = Dispatcher.InvokeAsync(() =>
        {
            if (closed || panelOpen || contextMenuOpen || focusRegion != FocusRegion.Carousel) return;
            if (shelfCenter != null)
            {
                focusRegion = FocusRegion.Carousel;
                shelfCenter.Focus();
                shelfCenter.BringIntoView();
            }
            else playButton?.Focus();
        }, WTh.DispatcherPriority.Input);
    }
}
