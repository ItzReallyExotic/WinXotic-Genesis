using GHelper.UI;
using System.Windows.Forms.Integration;
using Movie = System.Windows.Controls.MediaElement;
using Behavior = System.Windows.Controls.MediaState;

namespace GHelper;

public partial class SettingsForm
{
    private sealed class CinemaWindow : Form
    {
        [System.Runtime.InteropServices.DllImport("user32.dll")] private static extern bool ReleaseCapture();
        [System.Runtime.InteropServices.DllImport("user32.dll")] private static extern IntPtr SendMessage(IntPtr handle, int message, IntPtr w, IntPtr l);

        internal CinemaWindow()
        {
            nint registered = 0;
            HandleCreated += (_,_) => Library.PadBridge.RegisterCinema(registered = Handle);
            HandleDestroyed += (_,_) => Library.PadBridge.UnregisterCinema(registered);
            FormBorderStyle = FormBorderStyle.None;
            Padding = new Padding(6);
            BackColor = Color.Black;
            KeyPreview = true;
            KeyDown += (_, e) => { if (e.KeyCode == Keys.Escape) { e.Handled = true; Close(); } };
        }

        internal void DragVideo()
        {
            if (!IsHandleCreated || IsDisposed) return;
            ReleaseCapture();
            SendMessage(Handle, 0x0112, 0xF012, 0); // SC_MOVE | HTCAPTION
        }

        protected override void WndProc(ref Message message)
        {
            if (message.Msg == 0x84) // WM_NCHITTEST
            {
                long packed = message.LParam.ToInt64();
                var p = PointToClient(new Point((short)packed, (short)(packed >> 16)));
                if (ClientRectangle.Contains(p))
                {
                    int grip = Padding.Left;
                    bool left = p.X < grip, right = p.X >= ClientSize.Width - grip;
                    bool top = p.Y < grip, bottom = p.Y >= ClientSize.Height - grip;
                    int hit = top ? (left ? 13 : right ? 14 : 12) :
                        bottom ? (left ? 16 : right ? 17 : 15) : left ? 10 : right ? 11 : 1;
                    message.Result = hit;
                    return;
                }
            }
            if (message.Msg == 0xA1 && message.WParam.ToInt32() is >= 10 and <= 17)
            {
                // A borderless form needs an explicit SC_SIZE for each edge and corner.
                ReleaseCapture();
                SendMessage(Handle, 0x0112, 0xF001 + message.WParam.ToInt32() - 10, message.LParam);
                return;
            }
            base.WndProc(ref message);
        }
    }

    private void AddMoviePlayer()
    {
        var slot = new Panel { Height = HudPixels(340), Dock = DockStyle.Top };
        var player = new Panel { Dock = DockStyle.Fill, BackColor = Color.FromArgb(9,14,35) };
        var surface = new Panel { Dock = DockStyle.Fill, BackColor = Color.Black, AllowDrop = true };
        var title = CreateHudLabel("Open or drop a video here", 10, HudText);
        title.TextAlign = ContentAlignment.MiddleCenter;
        title.Dock = DockStyle.Fill;
        title.AutoEllipsis = true;
        title.BackColor = Color.Black;
        surface.Controls.Add(title);
        var actions = new TableLayoutPanel { Dock = DockStyle.Bottom, ColumnCount = 4, RowCount = 1, Height = HudPixels(39) };
        var open = CreateHudLink("Open", "Open video");
        var play = CreateHudLink("Play", "Play or pause video");
        var pop = CreateHudLink("Pop out", "Pop out video");
        var stop = CreateHudLink("Close", "Close video");
        foreach (var button in new[] { open, play, pop, stop })
        {
            actions.ColumnStyles.Add(new ColumnStyle(SizeType.Percent,25));
            actions.Controls.Add(button, actions.Controls.Count, 0);
        }
        var strip = new Panel { Dock = DockStyle.Bottom, Height = HudPixels(32) };
        TrackBar Bar(string name, int max) => new() { AccessibleName = name, Minimum = 0, Maximum = max,
            AutoSize = false, TickStyle = TickStyle.None, BackColor = player.BackColor, LargeChange = max/10 };
        var seek = Bar("Video position",1000);
        seek.Dock = DockStyle.Fill;
        var volume = Bar("Movie volume",100);
        volume.Dock = DockStyle.Right;
        volume.Width = HudPixels(82);
        volume.Value = 60;
        // Cinema follows playback, including pause and end of file.
        volume.ValueChanged += (_,_) => { if (volume.Value > 0) cinemaRestore = volume.Value; };
        var time = CreateHudLabel("0:00",9,HudText);
        time.Dock = DockStyle.Left;
        time.Width = HudPixels(94);
        var sound = CreateHudLabel("Vol",9,HudText);
        sound.Dock = DockStyle.Right;
        sound.Width = HudPixels(29);
        strip.Controls.AddRange([seek,time,sound,volume]);
        player.Controls.AddRange([surface,strip,actions]);
        var bringBack = CreateHudLink("Dock floating player", "Dock floating player");
        bringBack.Visible = false;
        slot.Controls.AddRange([player,bringBack]);
        CinemaWindow? floating = null;
        void DragEmpty(object? sender, MouseEventArgs e)
        {
            if (e.Button == MouseButtons.Left) floating?.DragVideo();
        }
        title.MouseDown += DragEmpty;
        surface.MouseDown += DragEmpty;
        Movie? video = null;
        ElementHost? host = null;
        bool playing = false, moving = false, ready = false;
        var clock = new System.Windows.Forms.Timer { Interval = 500 };
        void SetPlaying(bool value)
        {
            playing = value;
            if (ready && value) cinemaGain = volume;
            else if (cinemaGain == volume) cinemaGain = null;
            if (value) video?.Play(); else video?.Pause();
            play.Text = value ? "Pause" : "Play";
            clock.Enabled = value && ready;
        }
        void Clear(string message)
        {
            clock.Stop();
            playing = ready = false;
            if (cinemaGain == volume) cinemaGain = null;
            var old = video;
            video = null;
            old?.Close();
            if (host != null) { host.Child = null; host.Dispose(); host = null; }
            title.Text = message;
            title.Visible = true;
            time.Text = "0:00";
            play.Text = "Play";
            play.Enabled = seek.Enabled = false;
            stop.Enabled = floating != null;
            seek.Value = 0;
            if (floating != null) floating.Text = "WinXotic Cinema";
        }
        static string Stamp(TimeSpan t) => t.TotalHours >= 1 ? t.ToString(@"h\:mm\:ss") : t.ToString(@"m\:ss");
        bool syncingSeek = false;
        void ReadTime()
        {
            if (!ready || video == null) return;
            var pos = video.Position;
            if (video.NaturalDuration.HasTimeSpan && video.NaturalDuration.TimeSpan.TotalSeconds > 0)
            {
                var length = video.NaturalDuration.TimeSpan;
                syncingSeek = true;
                if (!seek.Capture) seek.Value = (int)Math.Clamp(pos.TotalSeconds / length.TotalSeconds * seek.Maximum,0,seek.Maximum);
                syncingSeek = false;
                time.Text = Stamp(pos)+" / "+Stamp(length);
            }
            else time.Text = Stamp(pos);
        }
        clock.Tick += (_,_) => ReadTime();
        seek.ValueChanged += (_,_) =>
        {
            if (syncingSeek) return;
            if (ready && video?.NaturalDuration.HasTimeSpan == true)
                video.Position = TimeSpan.FromSeconds(video.NaturalDuration.TimeSpan.TotalSeconds * seek.Value / seek.Maximum);
            ReadTime();
        };
        volume.ValueChanged += (_,_) => { if (video != null) video.Volume = volume.Value / 100d; };
        void LoadFile(string file)
        {
            if (!File.Exists(file)) return;
            Clear("Opening video…");
            try
            {
                var media = new Movie { LoadedBehavior = Behavior.Manual, UnloadedBehavior = Behavior.Manual,
                    Stretch = System.Windows.Media.Stretch.Uniform, Volume = volume.Value / 100d, AllowDrop = true };
                video = media;
                media.MediaOpened += (_,_) =>
                {
                    if (video != media) return;
                    ready = true;
                    if (playing) cinemaGain = volume;
                    title.Visible = false;
                    play.Enabled = true;
                    seek.Enabled = media.NaturalDuration.HasTimeSpan;
                    clock.Enabled = playing;
                    ReadTime();
                };
                media.MediaEnded += (_,_) =>
                {
                    if (video != media) return;
                    SetPlaying(false);
                    media.Position = TimeSpan.Zero;
                    ReadTime();
                };
                media.MediaFailed += (_,_) =>
                {
                    if (video == media) Clear("Cannot play this file. Check the Windows video codec.");
                };
                media.Drop += (_,e) =>
                {
                    if (e.Data.GetData(System.Windows.DataFormats.FileDrop) is string[] { Length: 1 } files)
                    { e.Handled = true; BeginInvoke(() => LoadFile(files[0])); }
                };
                media.MouseLeftButtonDown += (_,e) =>
                {
                    if (video != media) return;
                    if (floating != null) { e.Handled = true; floating.DragVideo(); }
                    else if (ready) SetPlaying(!playing);
                };
                host = new ElementHost { Child = media, Dock = DockStyle.Fill, BackColor = Color.Black };
                surface.Controls.Add(host);
                host.BringToFront();
                stop.Enabled = true;
                media.Source = new Uri(Path.GetFullPath(file));
                SetPlaying(true);
            }
            catch (Exception ex) when (ex is IOException or ArgumentException or InvalidOperationException or NotSupportedException or System.Runtime.InteropServices.COMException)
            { Clear("Could not open this video."); }
        }
        foreach (var target in new Control[] { surface, title, player })
        {
            target.AllowDrop = true;
            target.DragEnter += (_,e) => e.Effect = e.Data?.GetDataPresent(DataFormats.FileDrop) == true ? DragDropEffects.Copy : DragDropEffects.None;
            target.DragDrop += (_,e) => { if (e.Data?.GetData(DataFormats.FileDrop) is string[] { Length: 1 } files) LoadFile(files[0]); };
        }
        open.Click += (_,_) =>
        {
            using var pick = new OpenFileDialog { Filter = "Videos|*.mp4;*.m4v;*.wmv;*.mov;*.avi;*.mkv;*.webm;*.mpg;*.mpeg", CheckFileExists = true, RestoreDirectory = true };
            var result = floating is { } window ? pick.ShowDialog(window) : ScreenNavigation.Pick(this,pick);
            if (result == DialogResult.OK && !player.IsDisposed) LoadFile(pick.FileName);
        };
        play.Click += (_,_) => SetPlaying(!playing);
        stop.Click += (_,_) => { Clear("Open or drop a video here"); DockMovie(); };
        void DockMovie()
        {
            if (floating == null) return;
            moving = true;
            var window = floating;
            floating = null;
            player.Parent = slot;
            bringBack.Visible = false;
            pop.Text = "Pop out";
            pop.AccessibleName = "Pop out video";
            stop.Enabled = video != null;
            window.Dispose();
            moving = false;
            if (!player.Visible && playing) SetPlaying(false);
            if (player.Visible) pop.Focus();
        }
        bringBack.Click += (_,_) => DockMovie();
        pop.Click += (_,_) =>
        {
            if (floating != null) { DockMovie(); return; }
            moving = true;
            var area = Screen.FromControl(this).WorkingArea;
            var window = new CinemaWindow { Text = "WinXotic Cinema", TopMost = true, ShowInTaskbar = true,
                StartPosition = FormStartPosition.Manual,
                MinimumSize = new Size(330,200), Size = new Size(Math.Min(600,area.Width),Math.Min(410,area.Height)),
                BackColor = Color.Black, Icon = Icon };
            floating = window;
            window.Location = new Point(area.Right-window.Width-8, area.Bottom-window.Height-8);
            window.FormClosing += (_,e) =>
            {
                if (e.CloseReason == CloseReason.UserClosing && floating == window)
                {
                    e.Cancel = true;
                    window.BeginInvoke(() => { if (floating == window) { Clear("Open or drop a video here"); DockMovie(); } });
                }
            };
            player.Parent = window;
            pop.Text = "Dock";
            pop.AccessibleName = "Dock video";
            bringBack.Visible = true;
            var initial = window.Bounds;
            window.Show();
            if (window.WindowState == FormWindowState.Maximized)
            {
                window.WindowState = FormWindowState.Normal;
                window.Bounds = initial;
            }
            stop.Enabled = true;
            moving = false;
        };
        player.VisibleChanged += (_,_) => { if (!moving && !player.Visible && playing && floating == null) SetPlaying(false); };
        slot.Disposed += (_,_) =>
        {
            clock.Dispose();
            video?.Close();
            video = null;
            floating?.Dispose();
        };
        Clear("Open or drop a video here");
        AddHudSection(slot,HudPage.Media,HudGlyph.Media,"WinXotic Cinema",fullWidth:true);
    }
}
