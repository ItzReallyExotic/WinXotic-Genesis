using GHelper.UI;
using System.Windows.Forms.Integration;
using Movie = System.Windows.Controls.MediaElement;
using Behavior = System.Windows.Controls.MediaState;

namespace GHelper;

internal static class CinemaDrop
{
    internal const string Videos="*.mp4;*.m4v;*.wmv;*.mov;*.avi;*.mkv;*.webm;*.mpg;*.mpeg;*.m2ts;*.ts;*.3gp;*.asf";
    private static readonly HashSet<string> extensions=new(Videos.Split(';').Select(x=>x[1..]),StringComparer.OrdinalIgnoreCase);
    // Validate the shell's file list without opening videos or probing drives
    // during drag-over. Never request a move or accept executable shortcuts.
    internal static string? SingleVideo(object? data)
    {
        if(data is not string[] {Length:1} files || string.IsNullOrWhiteSpace(files[0]))return null;
        string path=files[0];
        return Path.IsPathFullyQualified(path) && extensions.Contains(Path.GetExtension(path))?path:null;
    }
    internal static string Prompt(bool elevated)=>elevated
        ? "Select Open to choose a video.\nWindows blocks drops from Explorer while Genesis runs as administrator."
        : "Select Open or drop one video here.";
}

public partial class SettingsForm
{
    private CinemaAudio? cinemaAudio;
    private Action? refreshCinema;
    private static FeedGain MovieGains(MixSnapshot mix,float level)
    {
        string group=mix.Groups.GetValueOrDefault("cinema","Music");
        if(group=="Solo")return new(0,0,Personal:mix.Preview?0:level);
        if(group=="Mic")return default;
        var gain=GainFor(mix,group,true);
        return new(gain.Live*level,gain.Vod*level,gain.Chat*level,
            gain.Vod2*level,gain.Vod3*level,gain.Personal*level);
    }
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
        string prompt=CinemaDrop.Prompt(GHelper.Helpers.ProcessHelper.IsUserAdministrator());
        var title = CreateHudLabel(prompt, 10, HudText);
        title.Cursor = Cursors.Hand;
        title.AccessibleName = "Choose a video";
        title.TextAlign = ContentAlignment.MiddleCenter;
        title.Dock = DockStyle.Fill;
        title.AutoEllipsis = true;
        title.BackColor = Color.Black;
        surface.Controls.Add(title);
        var actions = new TableLayoutPanel { Dock = DockStyle.Bottom, ColumnCount = 3, RowCount = 1, Height = HudPixels(39) };
        var open = CreateHudLink("Open", "Open video");
        var controls = new MediaBar((text,name)=>CreateHudLink(text,name),CreateHudLabel("",9,HudMuted),
            HudPixels(66),new WindowsPlaybackTarget());
        var pop = CreateHudLink("Pop out", "Pop out video");
        var stop = CreateHudLink("Close", "Close video");
        foreach (var button in new[] { open, pop, stop })
        {
            actions.ColumnStyles.Add(new ColumnStyle(SizeType.Percent,100f/3));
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
        var grip = new Panel { Dock = DockStyle.Bottom, Height = HudPixels(22), Cursor = Cursors.SizeNS,
            AccessibleName = "Resize video vertically. Double-click to reset.", AccessibleRole = AccessibleRole.Grip };
        const string sizeKey = "cinema_bottom_permille";
        int edge = Math.Clamp(AppConfig.Get(sizeKey, 650), 0, 1000);
        void SizePlayer(int value)
        {
            edge=value;
            AppConfig.Set(sizeKey,edge);
            navigateHudPage?.Invoke(HudPage.Media);
            QueueHudLayout();
        }
        AddHudSection(CosmicStack(
            CosmicControl("Compact",()=>SizePlayer(400)),
            CosmicControl("Standard",()=>SizePlayer(650)),
            CosmicControl("Large",()=>SizePlayer(950))),
            HudPage.Settings,HudGlyph.Media,"Cinema player size",area:SettingsArea.Media);
        int? grab = null;
        grip.Paint += (_, e) =>
        {
            TextRenderer.DrawText(e.Graphics,"↕  Drag to resize  ·  Double-click to reset",grip.Font,
                grip.ClientRectangle,grip.Capture ? HudAccent : HudText,
                TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis);
        };
        grip.MouseDown += (_, e) =>
        {
            if (e.Button != MouseButtons.Left) return;
            if (e.Clicks > 1)
            {
                edge = 650;
                AppConfig.Set(sizeKey, edge);
                QueueHudLayout();
                return;
            }
            grab = e.Y;
            grip.Capture = true;
            grip.Invalidate();
        };
        grip.MouseMove += (_, e) =>
        {
            if (grab is not int offset || !grip.Capture) return;
            int bottom = PointToClient(grip.PointToScreen(e.Location)).Y - offset;
            edge = Math.Clamp((int)Math.Round(1000d * bottom / Math.Max(1, ClientSize.Height)), 0, 1000);
            LayoutHudCards();
        };
        grip.MouseUp += (_, e) => { if (e.Button == MouseButtons.Left) grip.Capture = false; };
        grip.MouseCaptureChanged += (_, _) =>
        {
            if (grip.Capture || grab == null) return;
            grab = null;
            if (!grip.IsDisposed && grip.Visible)
            {
                edge = (int)Math.Round(1000d * PointToClient(grip.PointToScreen(Point.Empty)).Y / Math.Max(1, ClientSize.Height));
                AppConfig.Set(sizeKey, edge);
                grip.Invalidate();
            }
        };
        player.Controls.AddRange([surface,grip,strip,controls,actions]);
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
        var clock = new System.Windows.Forms.Timer { Interval = 32 };
        MixSnapshot? localMix=null;
        bool? lastPreview=null;
        MixSnapshot ReadCinemaMix()
        {
            try{
                var json=MixerProfileStore.User.Read("wx_mix_0",AppConfig.GetString("wx_mix_0","null"));
                if(ValidMixerProfile(json))return System.Text.Json.JsonSerializer.Deserialize<MixSnapshot>(json)!;
            }catch(Exception ex){Logger.WriteLine("Cinema profile: "+ex.GetType().Name);}
            return new();
        }
        void SyncMovie(bool seeked=false)
        {
            if(!ready || video==null || cinemaAudio==null)return;
            var mix=broadcast??systemProfile??(localMix??=ReadCinemaMix());
            if(mix==localMix)mix.Preview=MonitorChoice();
            if(lastPreview!=mix.Preview){
                cinemaAudio.ClearListener();
                lastPreview=mix.Preview;
            }
            string? Physical(){
                using var devices=new NAudio.CoreAudioApi.MMDeviceEnumerator();
                return ListeningId(devices,mix);
            }
            string group=mix.Groups.GetValueOrDefault("cinema","Music");
            float volumeScale=volume.Value/100f;
            var gains=MovieGains(mix,volumeScale);
            bool systemTap=group=="System" && SystemMonitored();
            // When System loopback owns the mix, it applies the group fader.
            // Otherwise mirror the personal fader to the chosen app input.
            float personalSend=MixerMute.Silent(mix.MutedBuses.GetValueOrDefault(group),0,
                mix.Routes.GetValueOrDefault(group+".0",true))?0:
                volumeScale*Math.Clamp(mix.Draft.GetValueOrDefault(group,.5f),0,1);
            float send=systemTap?(gains==default && personalSend==0?0:volumeScale):personalSend;
            cinemaAudio.Assign(group,CinemaPort.Open);
            cinemaAudio.Update(feeds??systemOnly,Physical,gains,video.Position,playing,seeked,send,systemTap);
            if(cinemaAudio.Failed){
                sound.Text="Audio off";
                sound.Width=HudPixels(70);
                sound.AccessibleDescription="Cinema audio unavailable. Check the audio codec and listening device.";
            }
        }
        refreshCinema=()=>SyncMovie();
        void SetPlaying(bool value)
        {
            playing = value;
            if (value) video?.Play(); else video?.Pause();
            SyncMovie();
            controls.RefreshTarget();
            clock.Enabled = value && ready;
        }
        void Clear(string message)
        {
            clock.Stop();
            playing = ready = false;
            if (cinemaGain == volume) cinemaGain = null;
            cinemaAudio?.Dispose();cinemaAudio=null;
            sound.Text="Vol";sound.Width=HudPixels(29);sound.AccessibleDescription=null;
            var old = video;
            video = null;
            old?.Close();
            if (host != null) { host.Child = null; host.Dispose(); host = null; }
            title.Text = message;
            title.Visible = true;
            time.Text = "0:00";
            volume.Enabled=seek.Enabled=false;
            controls.RefreshTarget();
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
        clock.Tick += (_,_) => {SyncMovie();ReadTime();};
        seek.ValueChanged += (_,_) =>
        {
            if (syncingSeek) return;
            if (ready && video?.NaturalDuration.HasTimeSpan == true)
                video.Position = TimeSpan.FromSeconds(video.NaturalDuration.TimeSpan.TotalSeconds * seek.Value / seek.Maximum);
            SyncMovie(true);
            ReadTime();
        };
        volume.ValueChanged += (_,_) => { SyncMovie();controls.RefreshTarget(); };
        void QueueDrop(string? file)
        {
            if(file==null || player.IsDisposed || !player.IsHandleCreated)return;
            // Finish the OLE operation before tearing down the current WPF host.
            player.BeginInvoke(() => { if(!player.IsDisposed)LoadFile(file); });
        }
        void AcceptDrop(Control target)
        {
            target.AllowDrop=true;
            bool accepted=false;
            void Over(object? sender,DragEventArgs e) =>
                e.Effect=accepted ? e.AllowedEffect & DragDropEffects.Copy : DragDropEffects.None;
            target.DragEnter+=(_,e)=>{
                accepted=CinemaDrop.SingleVideo(e.Data?.GetData(DataFormats.FileDrop,false))!=null;
                Over(target,e);
            };
            target.DragOver+=Over;
            target.DragLeave+=(_,_)=>accepted=false;
            target.DragDrop+=(_,e)=>{
                Over(target,e);
                accepted=false;
                if(e.Effect==DragDropEffects.Copy)QueueDrop(CinemaDrop.SingleVideo(e.Data?.GetData(DataFormats.FileDrop,false)));
            };
        }
        void LoadFile(string file)
        {
            if (!File.Exists(file))
            {
                MessageBox.Show(floating is { } owner ? owner : this,"This file is unavailable. Select Open and choose an accessible video.","WinXotic Cinema");
                return;
            }
            Clear("Opening video…");
            try
            {
                var media = new Movie { LoadedBehavior = Behavior.Manual, UnloadedBehavior = Behavior.Manual,
                    Stretch = System.Windows.Media.Stretch.Uniform, IsMuted=true, Volume=0, AllowDrop = true };
                video = media;
                media.MediaOpened += (_,_) =>
                {
                    if (video != media) return;
                    ready = true;
                    if(media.HasAudio){
                        cinemaGain=volume;
                        cinemaAudio=new CinemaAudio(file);
                        SyncMovie();
                    }
                    title.Visible = false;
                    volume.Enabled=media.HasAudio && cinemaAudio?.Failed==false;
                    controls.RefreshTarget();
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
                bool accepted=false;
                void OverMovie(object sender,System.Windows.DragEventArgs e)
                {
                    e.Effects=accepted ? e.AllowedEffects & System.Windows.DragDropEffects.Copy : System.Windows.DragDropEffects.None;
                    e.Handled=true;
                }
                media.PreviewDragEnter+=(_,e)=>{
                    accepted=CinemaDrop.SingleVideo(e.Data.GetData(System.Windows.DataFormats.FileDrop,false))!=null;
                    OverMovie(media,e);
                };
                media.PreviewDragOver+=OverMovie;
                media.PreviewDragLeave+=(_,_)=>accepted=false;
                media.PreviewDrop+=(_,e)=>{
                    OverMovie(media,e);
                    accepted=false;
                    if(e.Effects==System.Windows.DragDropEffects.Copy)
                        QueueDrop(CinemaDrop.SingleVideo(e.Data.GetData(System.Windows.DataFormats.FileDrop,false)));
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
        foreach(var target in new Control[]{slot,player,surface,title,strip,controls,actions,open,pop,stop,seek,volume,time,sound})
            AcceptDrop(target);
        foreach(Control target in controls.Controls)AcceptDrop(target);
        void ChooseMovie()
        {
            using var pick = new OpenFileDialog { Title="Open a video", Filter = "Videos|"+CinemaDrop.Videos+"|All files|*.*", CheckFileExists = true, RestoreDirectory = true };
            var result = floating is { } window ? pick.ShowDialog(window) : ScreenNavigation.Pick(this,pick);
            if (result == DialogResult.OK && !player.IsDisposed) LoadFile(pick.FileName);
        }
        open.Click += (_,_) => ChooseMovie();
        title.MouseClick+=(_,e)=>{if(floating==null && video==null && e.Button==MouseButtons.Left)ChooseMovie();};
        stop.Click += (_,_) => { Clear(prompt); DockMovie(); };
        void DockMovie()
        {
            if (floating == null) return;
            moving = true;
            var window = floating;
            floating = null;
            player.Parent = slot;
            grip.Visible = true;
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
                    window.BeginInvoke(() => { if (floating == window) { Clear(prompt); DockMovie(); } });
                }
            };
            grip.Visible = false;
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
            refreshCinema=null;
            cinemaGain=null;
            cinemaAudio?.Dispose();cinemaAudio=null;
            video?.Close();
            video = null;
            floating?.Dispose();
        };
        Clear(prompt);
        AddHudSection(slot,HudPage.Media,HudGlyph.Media,"WinXotic Cinema",fullWidth:true);
        var card = slot.Parent!;
        shelfLayouts[HudPage.Media] = (card, available =>
        {
            int top = PointToClient(hudViewport!.PointToScreen(Point.Empty)).Y + HudPixels(5) + card.Padding.Top;
            int chrome = strip.Height + controls.Height + actions.Height + grip.Height;
            int height = RouteLayout.CinemaHeight(ClientSize.Height, top, edge, chrome,
                available - card.Padding.Vertical, HudPixels(90));
            if (slot.Height != height) slot.Height = height;
            return height + card.Padding.Vertical;
        });
        controls.Bind(()=>video==null?default:new MediaTarget(video,ready?"Cinema · Single video":"Cinema · Opening…",
            new MediaControls(playing,ready,ready,false,false,false),
            ready && video.HasAudio && cinemaAudio?.Failed==false?volume.Value==0:null),
            mute=>{
                if(mute)volume.Value=volume.Value==0?cinemaRestore:0;
                else SetPlaying(!playing);
            });
    }
}
