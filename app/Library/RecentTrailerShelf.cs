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
        internal bool FullPlaying;
        internal bool Opened;
        internal bool Failed;
    }

    private readonly Control viewport;
    private readonly Func<bool> enabled;
    private readonly List<Tile> tiles = [];
    private readonly System.Windows.Forms.Timer settle = new() { Interval = 85 };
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
        if (cover != null || pointerOwnsFocus) SelectForAudio(cover, "pointer");
    }

    internal RecentTrailerShelf(Control viewport, Func<bool> enabled)
    {
        this.viewport = viewport;
        pointer.Tick += (_, _) => TrackPointer();
        this.enabled = enabled;
        settle.Tick += (_, _) => { settle.Stop(); Sync(); };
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
        if (!viewport.Visible || !viewport.Enabled || !enabled()) Stop();
        else Queue();
    }

    internal void Queue()
    {
        if (disposed) return;
        Silence();
        if (!settle.Enabled) settle.Start();
    }

    internal void Sync()
    {
        if (disposed) return;
        if (!viewport.Visible || !viewport.Enabled || !enabled()) { Stop(); return; }
        if (!pointer.Enabled)
        {
            previousPoint = Cursor.Position;
            pointer.Start();
        }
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
            Stretch = Stretch.UniformToFill, IsMuted = true, Volume = 0, Focusable = false
        };
        tile.Player = video;
        var host = new ElementHost { Dock = DockStyle.Fill, TabStop = false, Child = video, Cursor = Cursors.Hand };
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
            tile.Opened = true;
            if (ReferenceEquals(audible, tile)) PlayAudio(tile);
        };
        video.MouseMove += (_, args) =>
        {
            if (Current() && args.StylusDevice == null) TrackPointer();
        };
        video.MouseLeave += (_, _) => TrackPointer();
        video.MouseLeftButtonUp += (_, args) =>
        {
            if (!Current()) return;
            args.Handled = true;
            Silence();
            tile.Launch();
        };
        video.MouseRightButtonUp += (_, args) =>
        {
            if (!Current()) return;
            args.Handled = true;
            Silence();
            tile.Edit?.Invoke();
        };
        tile.Cover.Controls.Add(host);
        video.Source = new Uri(tile.Path, UriKind.Absolute);
        video.Play();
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
        if (!enabled() || AppConfig.Is("cosmic_trailer_mute")) selected = null;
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
        if (!video.HasAudio && !tile.FullPlaying && tile.Full != null)
        {
            // Legacy micro trailers were encoded without an audio track. Switch only
            // this tile to the paired local full video so picture and sound stay in sync.
            tile.FullPlaying = true;
            tile.Opened = false;
            video.Source = new Uri(tile.Full, UriKind.Absolute);
            video.Play();
            return;
        }
        video.Volume = TrailerAudioPolicy.MainVolume(AppConfig.Get("cosmic_trailer_volume", 20));
        video.IsMuted = AppConfig.Is("cosmic_trailer_mute");
        Logger.WriteLine($"Shelf audio track={video.HasAudio} full={tile.FullPlaying} volume={video.Volume:F2} muted={video.IsMuted}");
    }

    private void Silence()
    {
        if (audible is { Player: { } player } tile)
        {
            Logger.WriteLine("Shelf audio released");
            player.IsMuted = true;
            if (tile.FullPlaying && tile.Cover.Visible && !tile.Cover.IsDisposed)
            {
                tile.FullPlaying = false;
                tile.Opened = false;
                player.Source = new Uri(tile.Path, UriKind.Absolute);
                player.Play();
            }
        }
        audible = null;
    }

    private void Close(Tile tile)
    {
        if (ReferenceEquals(audible, tile)) audible = null;
        tile.Opened = tile.FullPlaying = false;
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
            if (tile.Surface is { IsDisposed: false } host) { host.Child = null; host.Dispose(); }
            tile.Surface = null;
        }
    }

    internal void Stop()
    {
        if (disposed) return;
        settle.Stop();
        pointer.Stop();
        pointerOwnsFocus = false;
        int count = tiles.Count(t => t.Player != null);
        foreach (var tile in tiles.ToArray()) Close(tile);
        if (count != 0) Logger.WriteLine($"Recent shelf closed {count} players");
    }

    private void End(object? sender, EventArgs e) => Dispose();
    public void Dispose()
    {
        if (disposed) return;
        Stop();
        disposed = true;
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