using System.Windows.Forms.Integration;
using System.Windows.Media;
using Video = System.Windows.Controls.MediaElement;
using Behavior = System.Windows.Controls.MediaState;

namespace GHelper.Library;

// One visible shelf owns its players. Artwork and buttons stay in place when
// the viewport scrolls, the HUD hides, or a decoder fails.
internal sealed class RecentTrailerShelf : IDisposable
{
    private sealed class Tile(PictureBox cover, string path, Action launch, Action? edit, string? full = null)
    {
        internal readonly PictureBox Cover = cover;
        internal readonly string Path = path;
        internal readonly Action Launch = launch;
        internal readonly Action? Edit = edit;
        internal ElementHost? Surface;
        internal Video? Player;
        internal readonly string? Full = full;
        internal Video? FocusPlayer;
        internal EventHandler? Align;
        internal EventHandler? PresentPreview;
        internal EventHandler? PresentFocus;
        internal bool Opened;
        internal bool Failed;
    }

    internal Action<int>? ScrollRows { get; set; }
    private readonly Control viewport;
    private readonly Func<bool> enabled;
    private readonly List<Tile> tiles = [];
    private readonly System.Windows.Forms.Timer settle = new() { Interval = 85 };
    private readonly System.Windows.Forms.Timer retire = new() { Interval = 350 };
    private bool disposed;
    private Tile? audible;
    // WPF can synthesize move/leave when a video source or host changes.
    // Only physical movement may take audio focus from a controller.
    private readonly System.Windows.Forms.Timer pointer = new() { Interval = 65 };
    private Point previousPoint;
    private bool pointerOwnsFocus;

    private void TrackPointer()
    {
        var point = Cursor.Position;
        if (point == previousPoint || disposed) return;
        previousPoint = point;
        PictureBox? cover = null;
        if (viewport.Visible && viewport.ClientRectangle.Contains(viewport.PointToClient(point)))
        {
            foreach (var tile in tiles)
            {
                var c = tile.Cover;
                if (c.IsDisposed || !c.Visible || !c.Enabled || c.Parent == null) continue;
                var title = c.Parent.Controls.OfType<Button>().FirstOrDefault();
                if (c.ClientRectangle.Contains(c.PointToClient(point)) ||
                    (title is { Visible: true } && title.ClientRectangle.Contains(title.PointToClient(point))))
                {
                    cover = c;
                    break;
                }
            }
        }
        // A stationary cursor must not steal focus back after a gamepad move.
        if (cover != null || pointerOwnsFocus) SelectForAudio(cover, "pointer");
    }

    internal RecentTrailerShelf(Control viewport, Func<bool> enabled)
    {
        this.viewport = viewport;
        pointer.Tick += (_, _) => TrackPointer();
        this.enabled = enabled;
        settle.Tick += (_, _) => { settle.Stop(); Sync(); };
        // Retain muted players briefly across a quick tab bounce. Release one at a
        // time on the owning dispatcher so closing the shelf cannot block the next tap.
        retire.Tick += (_, _) =>
        {
            if (disposed || enabled()) { retire.Stop(); return; }
            var tile = tiles.FirstOrDefault(t => t.Player != null);
            if (tile == null) { retire.Stop(); return; }
            try { Close(tile); }
            catch (Exception ex) { Logger.WriteLine("Shelf cleanup: " + ex.GetType().Name); }
            retire.Interval = 16;
        };
        viewport.Layout += LayoutChanged;
        viewport.VisibleChanged += VisibilityChanged;
        viewport.EnabledChanged += VisibilityChanged;
        viewport.Disposed += End;
    }

    internal void Add(PictureBox cover, string path, Action launch, Action? edit, string? full = null)
    {
        tiles.Add(new Tile(cover, path, launch, edit, full));
        cover.VisibleChanged += VisibilityChanged;
        cover.EnabledChanged += VisibilityChanged;
        cover.Disposed += Remove;
        Queue();
    }

    private void Remove(object? sender, EventArgs e)
    {
        var tile = tiles.Find(t => ReferenceEquals(t.Cover, sender));
        if (tile == null) return;
        tiles.Remove(tile);
        Close(tile);
    }

    private void LayoutChanged(object? sender, LayoutEventArgs e) { if (!disposed && !settle.Enabled) settle.Start(); }
    private void VisibilityChanged(object? sender, EventArgs e)
    {
        if (disposed) return;
        if (sender is PictureBox) { if (!settle.Enabled && !retire.Enabled) Queue(); return; }
        if (!viewport.Visible || !viewport.Enabled) Stop();
        else if (!enabled()) LeavePage();
        else Queue();
    }

    internal void Queue()
    {
        if (disposed || settle.Enabled) return;
        settle.Interval = 45;
        settle.Start();
    }

    internal void Sync()
    {
        if (disposed) return;
        if (!viewport.Visible || !viewport.Enabled) { Stop(); return; }
        if (!enabled()) { LeavePage(); return; }
        retire.Stop();
        if (!pointer.Enabled)
        {
            previousPoint = Cursor.Position;
            pointer.Start();
        }
        int started = 0;
        Rectangle visible = viewport.RectangleToScreen(viewport.ClientRectangle);
        foreach (var tile in tiles.ToArray())
        {
            var c = tile.Cover;
            if (c.IsDisposed || !c.Visible || !c.Enabled || !c.IsHandleCreated ||
                !visible.IntersectsWith(c.RectangleToScreen(c.ClientRectangle)))
            {
                Close(tile);
                continue;
            }
            if (tile.Player != null || tile.Failed) continue;
            if (++started > 3) { settle.Interval = 16; settle.Start(); return; }
            try { Open(tile); }
            catch (Exception ex) when (ex is InvalidOperationException or ArgumentException or UriFormatException
                or System.Runtime.InteropServices.COMException or IOException)
            {
                Fail(tile, ex);
            }
        }
    }

    private void Open(Tile tile)
    {
        var video = new Video
        {
            LoadedBehavior = Behavior.Manual, UnloadedBehavior = Behavior.Close,
            Stretch = Stretch.UniformToFill, HorizontalAlignment = System.Windows.HorizontalAlignment.Center,
            VerticalAlignment = System.Windows.VerticalAlignment.Center, IsMuted = true, Volume = 0, Focusable = false
        };
        tile.Player = video;
        // The same host owns the preview and the optional audio-bearing focus clip.
        var frame = new System.Windows.Controls.Grid { ClipToBounds = true, Background = System.Windows.Media.Brushes.Black };
        frame.Children.Add(video);
        var host = new ElementHost
        {
            AutoSize = false, Bounds = tile.Cover.Bounds, TabStop = false,
            BackColor = System.Drawing.Color.Black, Child = frame, Cursor = Cursors.Hand
        };
        tile.Surface = host;
        bool Current() => !disposed && ReferenceEquals(tile.Player, video);
        video.MediaEnded += (_, _) =>
        {
            if (!Current()) return;
            try { video.Position = TimeSpan.Zero; video.Play(); }
            catch (Exception ex) { Fail(tile, ex); }
        };
        video.MediaFailed += (_, args) => { if (Current()) Fail(tile, args.ErrorException); };
        video.MediaOpened += (_, _) =>
        {
            if (!Current()) return;
            if (!video.HasVideo) { Fail(tile, new InvalidDataException("Missing video stream")); return; }
            CropLegacyFrame(video);
            tile.Opened = true;
            tile.PresentPreview = PresentWhenPlaying(video, () =>
            {
                if (!Current() || host.IsDisposed) return;
                tile.PresentPreview = null;
                host.BringToFront();
                if (ReferenceEquals(audible, tile)) PlayAudio(tile);
            });
        };
        frame.MouseMove += (_, args) =>
        {
            if (Current() && args.StylusDevice == null) TrackPointer();
        };
        frame.MouseLeave += (_, _) => TrackPointer();
        double? pressY = null;
        frame.MouseWheel += (_, args) =>
        {
            if (!Current() || args.Delta == 0 || ScrollRows == null) return;
            args.Handled = true;
            int direction = -Math.Sign(args.Delta);
            if (!viewport.IsDisposed && viewport.IsHandleCreated)
                viewport.BeginInvoke(() => { if (!disposed && enabled()) ScrollRows?.Invoke(direction); });
        };
        frame.MouseLeftButtonDown += (_, args) =>
        {
            if (!Current()) return;
            pressY = args.GetPosition(frame).Y;
            frame.CaptureMouse();
            args.Handled = true;
        };
        frame.MouseLeftButtonUp += (_, args) =>
        {
            if (!Current()) return;
            args.Handled = true;
            var end = args.GetPosition(frame);
            frame.ReleaseMouseCapture();
            if (pressY is not double start) return;
            pressY = null;
            double distance = start - end.Y;
            if (Math.Abs(distance) >= 22 && ScrollRows != null)
            {
                if (!viewport.IsDisposed && viewport.IsHandleCreated)
                    viewport.BeginInvoke(() => { if (!disposed && enabled()) ScrollRows?.Invoke(Math.Sign(distance)); });
                return;
            }
            if (end.X < 0 || end.X > frame.ActualWidth || end.Y < 0 || end.Y > frame.ActualHeight) return;
            Silence();
            tile.Launch();
        };
        frame.MouseRightButtonUp += (_, args) =>
        {
            if (!Current()) return;
            args.Handled = true;
            Silence();
            tile.Edit?.Invoke();
        };
        tile.Align = (_, _) => { if (Current() && !host.IsDisposed) host.Bounds = tile.Cover.Bounds; };
        tile.Cover.LocationChanged += tile.Align;
        tile.Cover.SizeChanged += tile.Align;
        tile.Cover.Parent!.Controls.Add(host);
        host.SendToBack();
        video.Source = new Uri(tile.Path, UriKind.Absolute);
        video.Play();
    }

    // MediaOpened describes the stream, not a presented frame. Observe the
    // running media clock across a WPF composition pass before transferring
    // ownership of the visible surface. A close cancels the subscription.
    private static EventHandler PresentWhenPlaying(Video video, Action present)
    {
        TimeSpan? submitted = null;
        void Rendering(object? sender, EventArgs args)
        {
            if (video.IsBuffering || !video.HasVideo || video.NaturalVideoWidth == 0 ||
                video.Position <= TimeSpan.Zero || !video.IsArrangeValid) return;
            var frame = ((RenderingEventArgs)args).RenderingTime;
            if (submitted == null) { submitted = frame; return; }
            if (submitted == frame) return;
            CompositionTarget.Rendering -= Rendering;
            video.Dispatcher.InvokeAsync(present, System.Windows.Threading.DispatcherPriority.Loaded);
        }
        CompositionTarget.Rendering += Rendering;
        return Rendering;
    }

    private void Fail(Tile tile, Exception error)
    {
        tile.Failed = true;
        Logger.WriteLine("Recent trailer unavailable: " + error.GetType().Name);
        Close(tile);
    }

    internal void SelectForAudio(PictureBox? cover, string input = "cover")
    {
        var selected = tiles.Find(t => t.Cover == cover);
        if (disposed || !enabled() || viewport.FindForm() is { ContainsFocus: false }) selected = null;
        previousPoint = Cursor.Position;
        pointerOwnsFocus = input == "pointer" && selected != null;
        if (ReferenceEquals(selected, audible)) return;
        Silence();
        if (selected != null && selected.Player == null && !disposed) Sync();
        if (selected?.Player == null || !selected.Cover.Visible || !selected.Cover.Enabled) return;
        Logger.WriteLine($"Shelf focus {input} tile={tiles.IndexOf(selected)} paired={selected.Full != null}");
        audible = selected;
        PlayAudio(selected);
    }

    internal void Leave(PictureBox cover)
    {
        if (!pointerOwnsFocus && audible?.Cover == cover) Silence();
    }

    private void PlayAudio(Tile tile)
    {
        if (tile.Player is not { } video || !tile.Opened) return;
        if (tile.Full != null && tile.Surface?.Child is System.Windows.Controls.Grid frame)
        {
            if (tile.FocusPlayer != null) return;
            video.IsMuted = true;
            // Audio-bearing previews also need the full trailer on focus. Keep the preview
            // running silently until the focused full clip is ready in the same visual.
            var full = new Video
            {
                LoadedBehavior = Behavior.Manual, UnloadedBehavior = Behavior.Close,
                Stretch = Stretch.UniformToFill, HorizontalAlignment = System.Windows.HorizontalAlignment.Center,
                VerticalAlignment = System.Windows.VerticalAlignment.Center, IsMuted = true, Volume = 0,
                Focusable = false, IsHitTestVisible = false, Opacity = 0
            };
            tile.FocusPlayer = full;
            bool Current() => ReferenceEquals(tile.FocusPlayer, full) && ReferenceEquals(audible, tile);
            void ResumePreview()
            {
                if (!Current()) return;
                ReleaseFocus(tile);
                EnableSound(video);
            }
            full.MediaOpened += (_, _) =>
            {
                if (!Current()) return;
                if (!full.HasVideo) { ResumePreview(); return; }
                CropLegacyFrame(full);
                tile.PresentFocus = PresentWhenPlaying(full, () =>
                {
                    if (!Current()) return;
                    tile.PresentFocus = null;
                    full.Opacity = 1;
                    video.Opacity = 0;
                    Logger.WriteLine($"Shelf full trailer playing tile={tiles.IndexOf(tile)} duration={full.NaturalDuration}");
                    EnableSound(full);
                });
            };
            full.MediaEnded += (_, _) =>
            {
                if (!Current()) return;
                try { full.Position = TimeSpan.Zero; full.Play(); }
                catch (InvalidOperationException) { ResumePreview(); }
            };
            full.MediaFailed += (_, _) => ResumePreview();
            frame.Children.Add(full);
            full.Source = new Uri(tile.Full, UriKind.Absolute);
            full.Play();
            return;
        }
        EnableSound(video);
    }

    // Older 4:3 captures can include analog blanking inside the encoded picture.
    // Keep the transform inside the clipped tile and leave widescreen footage alone.
    private static void CropLegacyFrame(Video player)
    {
        double zoom = GHelper.UI.RouteLayout.PreviewZoom(player.NaturalVideoWidth, player.NaturalVideoHeight);
        if (zoom == 1) return;
        player.RenderTransformOrigin = new System.Windows.Point(.5, .5);
        player.RenderTransform = new ScaleTransform(zoom, zoom);
    }

    private void EnableSound(Video video)
    {
        if (audible is not { } owner || !ReferenceEquals(owner.FocusPlayer ?? owner.Player, video) ||
            !enabled() || viewport.FindForm() is { ContainsFocus: false }) return;
        video.Volume = TrailerAudioPolicy.MainVolume(AppConfig.Get("cosmic_trailer_volume", 20));
        video.IsMuted = AppConfig.Is("cosmic_trailer_mute");
        Logger.WriteLine($"Shelf audio track={video.HasAudio} volume={video.Volume:F2} muted={video.IsMuted}");
    }

    private void ReleaseFocus(Tile tile)
    {
        if (tile.FocusPlayer is not { } full) return;
        if (tile.PresentFocus != null) CompositionTarget.Rendering -= tile.PresentFocus;
        tile.PresentFocus = null;
        tile.FocusPlayer = null;
        if (tile.Player is { } preview) preview.Opacity = 1;
        try { full.IsMuted = true; full.Close(); }
        catch (InvalidOperationException ex) { Logger.WriteLine("Focus trailer close: " + ex.GetType().Name); }
        finally { if (full.Parent is System.Windows.Controls.Grid frame) frame.Children.Remove(full); }
    }

    internal void ClearAudioFocus()
    {
        pointerOwnsFocus = false;
        Silence();
    }

    private void Silence()
    {
        if (audible is { } tile)
        {
            audible = null;
            if (tile.Player is { } player) { player.IsMuted = true; player.Volume = 0; }
            if (tile.FocusPlayer is { } full) { full.IsMuted = true; full.Volume = 0; }
            ReleaseFocus(tile);
            Logger.WriteLine("Shelf audio released");
        }
    }

    private void Close(Tile tile)
    {
        if (ReferenceEquals(audible, tile)) audible = null;
        try { ReleaseFocus(tile); }
        catch (Exception ex) { Logger.WriteLine("Focus cleanup: " + ex.GetType().Name); }
        if (tile.PresentPreview != null) CompositionTarget.Rendering -= tile.PresentPreview;
        tile.PresentPreview = null;
        tile.Cover.LocationChanged -= tile.Align;
        tile.Cover.SizeChanged -= tile.Align;
        tile.Align = null;
        tile.Opened = false;
        var video = tile.Player;
        tile.Player = null;
        if (video == null) return;
        try
        {
            video.IsMuted = true;
            video.Stop();
            video.Source = null;
            video.Close();
        }
        catch (Exception ex) { Logger.WriteLine("Recent trailer close: " + ex.GetType().Name); }
        finally
        {
            var host = tile.Surface;
            tile.Surface = null;
            if (host is { IsDisposed: false })
            {
                try { host.Child = null; }
                finally { host.Dispose(); }
            }
        }
    }

    internal void LeavePage()
    {
        if (disposed || retire.Enabled) return;
        pointer.Stop();
        settle.Stop();
        ClearAudioFocus();
        if (tiles.Any(t => t.Player != null))
        {
            retire.Interval = 350;
            retire.Start();
        }
    }

    internal void Stop()
    {
        if (disposed) return;
        settle.Stop();
        pointer.Stop();
        pointerOwnsFocus = false;
        retire.Stop();
        int count = tiles.Count(t => t.Player != null);
        foreach (var tile in tiles.ToArray())
        {
            try { Close(tile); }
            catch (Exception ex) { Logger.WriteLine("Shelf cleanup: " + ex.GetType().Name); }
        }
        if (count != 0) Logger.WriteLine($"Recent shelf closed {count} players");
    }

    private void End(object? sender, EventArgs e) => Dispose();
    public void Dispose()
    {
        if (disposed) return;
        Stop();
        disposed = true;
        retire.Dispose();
        pointer.Dispose();
        settle.Dispose();
        viewport.Layout -= LayoutChanged;
        viewport.VisibleChanged -= VisibilityChanged;
        viewport.EnabledChanged -= VisibilityChanged;
        viewport.Disposed -= End;
        foreach (var tile in tiles)
        {
            tile.Cover.VisibleChanged -= VisibilityChanged;
            tile.Cover.EnabledChanged -= VisibilityChanged;
            tile.Cover.Disposed -= Remove;
        }
        tiles.Clear();
    }
}