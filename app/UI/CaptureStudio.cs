using System.Diagnostics;
using System.Runtime.InteropServices;

namespace GHelper.UI;

// Mirror the same pinned HWND as WindowRecorder, never the desktop
// or whichever window happens to be foreground while the user browses the Hub.
internal sealed class CaptureStudio : Panel
{
    private static readonly Color Ink=Color.FromArgb(239,246,255), Aqua=Color.FromArgb(86,239,227),
        Tile=Color.FromArgb(16,32,54), Muted=Color.FromArgb(169,194,222);
    private readonly Label screen=new(){BackColor=Color.FromArgb(3,8,17),ForeColor=Muted,TextAlign=ContentAlignment.MiddleCenter};
    private readonly Label status=new(){ForeColor=Aqua,AutoEllipsis=true,TextAlign=ContentAlignment.MiddleLeft,UseMnemonic=false};
    private readonly Label grip=new(){ForeColor=Muted,Text="↕  Drag to resize  ·  Double-click to reset",Cursor=Cursors.SizeNS,
        AccessibleRole=AccessibleRole.Grip,TextAlign=ContentAlignment.MiddleCenter};
    private readonly Label heading=new(){ForeColor=Ink,TextAlign=ContentAlignment.MiddleLeft};
    private readonly Label empty=new(){ForeColor=Muted,TextAlign=ContentAlignment.MiddleCenter,Text="No screenshots yet"};
    private readonly Button pop,preview,previous,next;
    private readonly Label disclosure=new(){ForeColor=Muted,TextAlign=ContentAlignment.MiddleLeft,UseMnemonic=false};
    private readonly CaptureButton sound=new(){Cursor=Cursors.Hand,FlatStyle=FlatStyle.Flat,UseMnemonic=false};
    private bool requested;
    internal bool IncludeAudio=>requested;
    [System.ComponentModel.DesignerSerializationVisibility(System.ComponentModel.DesignerSerializationVisibility.Hidden)]
    internal Func<(nint Window,string Label)>? DetectGame {get; set;}
    [System.ComponentModel.DesignerSerializationVisibility(System.ComponentModel.DesignerSerializationVisibility.Hidden)]
    internal Func<nint,(IDisposable Lifetime,Func<Bitmap?> Next)>? OpenPreview {get;set;}
    private (IDisposable Lifetime,Func<Bitmap?> Next)? feed;
    private Bitmap? lastFrame;
    private long updated;
    private bool changing;
    private bool Fresh => changing && Environment.TickCount64-updated<1200;
    internal Bitmap? CopyFrame(nint window,out bool live)
    {
        live=false;
        if(window==0 || window!=source || lastFrame==null)return null;
        try{if(CanPreview?.Invoke()!=true)return null;}catch(Exception){return null;}
        live=Fresh;
        return (Bitmap)lastFrame.Clone();
    }

    private void DetachFrames(bool clear)
    {
        screen.BackgroundImage=null;
        if(floating is {IsDisposed:false})floating.BackgroundImage=null;
        if(!clear)return;
        feed?.Lifetime.Dispose();
        feed=null;
        lastFrame?.Dispose();
        lastFrame=null;
        changing=false;
        tick.Interval=400;
    }

    private void RenderFrames(Form host)
    {
        if(feed==null){
            try{feed=OpenPreview!(source);}
            catch(Exception){status.Text="Unavailable";screen.Text="Waiting for the game window";return;}
            tick.Interval=125;
        }
        var nextFrame=feed.Value.Next();
        if(nextFrame!=null){
            var old=lastFrame;
            changing=old!=null;
            updated=Environment.TickCount64;
            lastFrame=nextFrame;
            DetachFrames(false);
            old?.Dispose();
        }
        string state=lastFrame==null?"Waiting":Fresh?"Live":"Last frame";
        string title=state+" · "+gameLabel;
        status.Text=recording==null?title:recording()?(audioActive?.Invoke()==true?"REC + audio":"REC · Silent"):"Starting…";
        if(floating!=null)host.Text="WinXotic · "+title;
        var surface=(Control?)floating??screen;
        surface.BackgroundImageLayout=ImageLayout.Zoom;
        surface.BackgroundImage=lastFrame;
        screen.Text=floating!=null?"Preview in separate window":lastFrame==null?
            (IsIconic(source)?"Game minimized · Waiting for a frame":"Waiting for a game frame"):"";
        pop.Enabled=true;
    }

    [System.ComponentModel.DesignerSerializationVisibility(System.ComponentModel.DesignerSerializationVisibility.Hidden)]
    internal Func<Action>? PrepareScreenshot {get;set;}
    private bool previewPaused;
    private string gameLabel="";
    private long nextDetection;
    private void Detect()
    {
        if(!Visible || recording!=null || source!=0 || previewPaused || DetectGame==null ||
            Environment.TickCount64<nextDetection)return;
        nextDetection=Environment.TickCount64+800;
        try{
            var match=DetectGame();
            gameLabel=match.Label;
            if(match.Window!=0)Pin(match.Window);
            else screen.Text=gameLabel;
        }catch(Exception){screen.Text="Game unavailable · Check the Game route";}
    }
    private Func<bool>? audioActive;
    private readonly Button[] shortcuts;
    private readonly PictureTile[] covers;
    private readonly System.Windows.Forms.Timer tick=new(){Interval=400};
    private readonly Func<nint> target;
    private readonly Func<IEnumerable<string>> folders;
    private readonly Action<string> open;
    private Form? floating;
    private nint source,thumbnail,destination;
    private uint owner;
    private int? drag;
    private float fraction=.62f;
    private volatile bool scanning;
    private long refreshAt;
    private int offset,count;
    private volatile int generation;
    private readonly Font bodyFont=new("Segoe UI",10),headingFont=new("Segoe UI Semibold",11),screenFont=new("Segoe UI",11);
    private string[] paths=[];
    private readonly Dictionary<string,(long Stamp,long Length,string Hash)> fingerprints=new(StringComparer.OrdinalIgnoreCase);
    private record Shot(string File,long Stamp,Bitmap Image);
    private int P(int value)=>(int)Math.Round(value*DeviceDpi/96d);

    internal CaptureStudio(Func<nint> target,Action screenshot,Action toggle,Action gameBar,
        Func<IEnumerable<string>>? folders=null,Action<string>? open=null,bool savedAudio=false,Action<bool>? saveAudio=null)
    {
        this.target=target;
        this.folders=folders??ScreenshotFolders.Discover;
        this.open=open??(path=>Process.Start(new ProcessStartInfo(path){UseShellExecute=true})?.Dispose());
        BackColor=Color.FromArgb(6,14,29);
        Font=bodyFont;
        status.Font=heading.Font=headingFont;
        screen.Font=screenFont;
        DoubleBuffered=true;
        Button Command(string title,string description,Action run){
            var b=new CaptureButton{Text=title,AccessibleName=description,Cursor=Cursors.Hand,FlatStyle=FlatStyle.Flat,
                ForeColor=Ink,BackColor=Tile,UseMnemonic=false};
            b.FlatAppearance.BorderColor=Color.FromArgb(46,78,107);
            b.FlatAppearance.MouseOverBackColor=Color.FromArgb(25,56,78);
            b.Click+=(_,_)=>run();
            Controls.Add(b);
            return b;
        }
        Controls.AddRange([screen,status,grip,heading,empty,sound,disclosure]);
        sound.Click+=(_,_)=>{
            if(recording!=null)return;
            bool choice=!requested;
            try{saveAudio?.Invoke(choice);SetAudio(choice);}
            catch(Exception){ScreenshotNotice("Could not save Game audio settings",false);}
        };
        preview=Command("Preview","Show or clear the source window",()=>{
            bool starting=source==0;
            previewPaused=!starting;
            if(starting && DetectGame!=null){nextDetection=0;Detect();return;}
            Pin(starting?target():0);
            if(!starting)screen.Text="Preview paused · Select Preview to resume";
            if(starting && source==0)screen.Text="Open the Hub over a game routed to Game";
        });
        pop=Command("Pop out","Pop out or dock the preview",ToggleWindow);
        previous=Command("‹","Newer screenshots",()=>Page(-1));
        next=Command("›","Older screenshots",()=>Page(1));
        previous.Enabled=next.Enabled=false;
        preview.TabIndex=0;pop.TabIndex=1;sound.TabIndex=2;previous.TabIndex=3;next.TabIndex=4;
        covers=Enumerable.Range(0,4).Select(i=>{
            var tile=new PictureTile{Visible=false,TabIndex=5+i};
            tile.Click+=(_,_)=>{
                if(tile.Item is not {} shot)return;
                try{this.open(shot.File);}
                catch(Exception){heading.Text="Could not open image";refreshAt=0;}
            };
            Controls.Add(tile);
            return tile;
        }).ToArray();
        shortcuts=[Command("Screenshot","Take a screenshot",screenshot),
            Command("Record game","Record the game window or stop",toggle),
            Command("Game Bar","Open external Xbox Game Bar",gameBar)];
        ((CaptureButton)shortcuts[0]).PressAction=()=>PrepareScreenshot?.Invoke()??screenshot;
        for(int i=0;i<shortcuts.Length;i++)shortcuts[i].TabIndex=9+i;
        shortcuts[1].BackColor=Color.FromArgb(20,77,87);
        shortcuts[1].FlatAppearance.BorderColor=Aqua;
        grip.MouseDown+=(_,e)=>{
            if(e.Button!=MouseButtons.Left)return;
            if(e.Clicks>1){fraction=.62f;drag=null;Arrange();return;}
            drag=e.Y; grip.Capture=true;
        };
        grip.MouseMove+=(_,e)=>{
            if(drag is not int start || !grip.Capture)return;
            fraction=Math.Clamp((float)(screen.Height+e.Y-start)/Math.Max(1,Height-P(165)-DisclosureHeight),.22f,.78f);
            Arrange();
        };
        grip.MouseCaptureChanged+=(_,_)=>drag=null;
        tick.Tick+=(_,_)=>{
            if(noticeUntil!=0 && Environment.TickCount64>=noticeUntil){noticeUntil=0;heading.Font=headingFont;heading.ForeColor=Ink;heading.Text=ShelfTitle;}
            UpdateSource();Detect();if(Visible && Environment.TickCount64>=refreshAt)RefreshShots();};
        Resize+=(_,_)=>Arrange();
        VisibleChanged+=(_,_)=>{
            generation++;
            if(Visible){Arrange();nextDetection=0;Detect();refreshAt=0;tick.Start();RefreshShots();}
            else{
                if(floating==null){tick.Stop();Release();}
                foreach(var cover in covers)cover.Set(null);
                paths=[];offset=0;
                previous.Enabled=next.Enabled=false;
                empty.Text="Loading screenshots…";empty.Visible=true;
            }
        };
        HandleDestroyed+=(_,_)=>{generation++;Release();};
        SetAudio(savedAudio);
        Pin(0);
    }

    private Func<bool>? recording;
    internal Func<bool>? CanPreview;
    internal nint Pinned=>source;
    internal void Message(string text)=>screen.Text=text;
    private string Prompt=>"Open the Hub over a game\nGame window only  ·  "+(requested?"Game audio requested":"No audio");
    internal void Recording(Func<bool>? active,Func<bool>? audio=null)
    {
        recording=active;
        audioActive=audio;
        sound.Enabled=active==null;
        SetAudio(requested);
        preview.Enabled=active==null;
        shortcuts[1].Text=active==null?"Record game":"Stop";
        UpdateSource();
    }

    internal void Pin(nint window)
    {
        Release();
        if(window==0)gameLabel="";
        source=window;
        if(window==0)floating?.Close();
        screen.Text="";
        owner=0;
        if(window!=0)GetWindowThreadProcessId(window,out owner);
        preview.Text=window==0?"Preview":"Clear";
        UpdateSource();
    }

    private const string Consent="Saved for future recordings. Game and child processes only. Brief helper audio may precede muting. No mic or system mix.";
    private int DisclosureHeight=>TextRenderer.MeasureText(Consent,Font,new Size(Math.Max(1,Width-P(10)),int.MaxValue),
        TextFormatFlags.WordBreak|TextFormatFlags.NoPrefix).Height+P(4);
    private void SetAudio(bool value)
    {
        requested=value;
        sound.Text=value?"Game audio · On":"Game audio · Off";
        sound.AccessibleName=sound.Text;
        sound.AccessibleDescription=disclosure.Text=Consent;
        sound.BackColor=value?Aqua:Tile;
        sound.ForeColor=value?Tile:Ink;
        sound.FlatAppearance.BorderColor=value?Aqua:Muted;
        if(source==0 && DetectGame==null)screen.Text=Prompt;
    }

    // A touch release invokes one action without focusing the overlay. Consume
    // the pointer sequence so Windows does not also synthesize a mouse click.
    private sealed class CaptureButton : Button
    {
        private int pointer;
        internal Func<Action>? PressAction;
        private Action? pressed;
        // Freeze the target before WinForms processes a press. Mouse down
        // intentionally skips ButtonBase.Focus so the current tile stays put.
        private void ReleasePress(bool inside)
        {
            var invoke=pressed;
            pressed=null;
            if(Capture)Capture=false;
            if(inside && Enabled && Visible){
                if(invoke!=null)invoke();
                else PerformClick();
            }
        }
        protected override void WndProc(ref Message m)
        {
            if(PressAction!=null && m.Msg==0x201 && Enabled){
                if(pointer==0){pressed=PressAction();Capture=true;}
                m.Result=0;return;
            }
            if(PressAction!=null && m.Msg==0x202){
                long point=m.LParam.ToInt64();
                if(pressed!=null && pointer==0)
                    ReleasePress(ClientRectangle.Contains((short)point,(short)(point>>16)));
                m.Result=0;return;
            }
            if(m.Msg==0x215 && pointer==0)pressed=null;
            int id=(int)(m.WParam.ToInt64()&0xffff);
            if(m.Msg==0x246 && id!=0){
                if(pointer==0 && Enabled){pointer=id;pressed=PressAction?.Invoke();}
                m.Result=0;return;
            }
            if(pointer!=0 && pointer==id && m.Msg is 0x245 or 0x247 or 0x24c){
                bool canceled=(m.WParam.ToInt64()&0x80000000L)!=0;
                if(m.Msg!=0x245 || canceled)pointer=0;
                long xy=m.LParam.ToInt64();
                if(pointer==0)ReleasePress(m.Msg==0x247 && !canceled &&
                    ClientRectangle.Contains(PointToClient(new Point((short)xy,(short)(xy>>16)))));
                m.Result=0;return;
            }
            base.WndProc(ref m);
        }
        protected override void OnVisibleChanged(EventArgs e){pressed=null;pointer=0;base.OnVisibleChanged(e);}
        protected override void OnEnabledChanged(EventArgs e){pressed=null;pointer=0;base.OnEnabledChanged(e);}
    }

    private void Arrange()
    {
        if(Width<2 || Height<2 || IsDisposed)return;
        int w=ClientSize.Width, h=ClientSize.Height, gap=P(5), top=P(40), footer=P(43);
        int available=Math.Max(P(98),h-P(165)-DisclosureHeight);
        int video=Math.Clamp((int)(fraction*available),P(50),available-P(48));
        int command=Math.Min(P(88),w/4);
        status.Bounds=new(gap,0,w-2*command-3*gap,top);
        preview.Bounds=new(w-command*2-gap,0,command,top-gap);
        pop.Bounds=new(w-command,0,command,top-gap);
        screen.Bounds=new(0,top,w,video);
        int soundWidth=Math.Min(w/2,P(156));
        grip.Bounds=new(0,screen.Bottom,w-soundWidth,P(40));
        grip.Text=w<P(440)?"↕ Drag · Double-tap to reset":"↕  Drag to resize  ·  Double-click to reset";
        sound.Bounds=new(w-soundWidth,screen.Bottom,soundWidth,P(40));
        disclosure.Bounds=new(gap,grip.Bottom,w-2*gap,DisclosureHeight);
        int y=disclosure.Bottom;
        heading.Bounds=new(gap,y,w-2*top-gap,top);
        heading.Text=ShelfTitle;
        previous.Bounds=new(w-2*top,y,top-gap,top-gap);
        next.Bounds=new(w-top,y,top,top-gap);
        y+=top;
        int bottom=h-footer-gap;
        empty.Bounds=new(0,y,w,Math.Max(1,bottom-y));
        int n=Math.Clamp(w/P(145),2,4);
        if(count!=n){
            // Retain the current image when portrait/landscape changes page size.
            offset=offset/n*n;
            count=n;generation++;refreshAt=0;
            heading.Text=ShelfTitle;
            UpdatePaging();
        }
        for(int i=0;i<covers.Length;i++){
            if(i>=count){covers[i].Set(null);continue;}
            covers[i].Bounds=new(i*(w+gap)/n,y,(i+1)*(w+gap)/n-i*(w+gap)/n-gap,empty.Height);
        }
        for(int i=0;i<3;i++)shortcuts[i].Bounds=new(i*(w+gap)/3,h-footer,(i+1)*(w+gap)/3-i*(w+gap)/3-gap,footer);
        UpdateSource();
    }

    private void ToggleWindow()
    {
        if(floating!=null){floating.Close();return;}
        Release(false);
        var form=new Form{Text="WinXotic  •  Source preview",ClientSize=new(640,360),MinimumSize=new(280,180),
            BackColor=Color.Black,KeyPreview=true,TopMost=true,StartPosition=FormStartPosition.CenterScreen};
        // Keep an offscreen host offscreen during rendering and layout checks.
        if(FindForm() is {} parent && !Screen.AllScreens.Any(s=>s.Bounds.IntersectsWith(parent.Bounds))){
            form.StartPosition=FormStartPosition.Manual;
            form.Location=parent.Location;
            form.ShowInTaskbar=false;
        }
        floating=form;
        pop.Text="Dock";
        form.MouseDown+=(_,e)=>{
            if(e.Button!=MouseButtons.Left)return;
            ReleaseCapture();
            SendMessage(form.Handle,0x0112,0xF012,0);
        };
        form.Resize+=(_,_)=>UpdateSource();
        form.KeyDown+=(_,e)=>{if(e.KeyCode==Keys.Escape)form.Close();};
        form.VisibleChanged+=(_,_)=>{if(!form.Visible)Release(false);};
        form.FormClosed+=(_,_)=>{
            Release(!Visible);floating=null;
            if(IsDisposed || Disposing)return;
            pop.Text="Pop out";
            if(!Visible)tick.Stop();
            UpdateSource();
        };
        form.Show();
        UpdateSource();
    }

    private void Release(bool clear=true)
    {
        DetachFrames(clear);
        if(thumbnail!=0)DwmUnregisterThumbnail(thumbnail);
        thumbnail=destination=0;
    }

    private void UpdateSource()
    {
        if(IsDisposed || Disposing)return;
        var host=floating??FindForm();
        if(source!=0 && (recording==null || OpenPreview!=null) && CanPreview!=null){
            bool allowed=false;
            try{allowed=CanPreview();}catch(Exception){}
            if(!allowed){Pin(0);Message("Game source no longer available");return;}
        }
        if(source==0 || host==null || host.IsDisposed || !host.Visible || host.WindowState==FormWindowState.Minimized ||
            (floating==null && !Visible)){
            Release();
            if(source==0 && screen.Text.Length>0 && status.Text=="Game preview")return;
            status.Text="Game preview";
            screen.Text=previewPaused?"Preview paused · Select Preview to resume":Prompt;
            pop.Enabled=source!=0;
            return;
        }
        GetWindowThreadProcessId(source,out uint pid);
        if(pid==owner && pid!=0 && IsWindowVisible(source) && OpenPreview!=null){
            RenderFrames(host);
            return;
        }
        if(pid!=owner || pid==0 || !IsWindowVisible(source) || IsIconic(source)){
            Release();
            if(pid!=owner || pid==0){source=0;preview.Text="Preview";floating?.Close();}
            status.Text="Unavailable";
            screen.Text="Restore the source window";
            pop.Enabled=floating!=null;
            return;
        }
        if(destination!=host.Handle){
            Release();
            if(DwmRegisterThumbnail(host.Handle,source,out thumbnail)==0)destination=host.Handle;
        }
        if(thumbnail!=0 && DwmQueryThumbnailSourceSize(thumbnail,out Size size)==0 && size.Width>0 && size.Height>0){
            Rectangle box=floating!=null?host.ClientRectangle:host.RectangleToClient(screen.RectangleToScreen(screen.ClientRectangle));
            double ratio=Math.Min((double)box.Width/size.Width,(double)box.Height/size.Height);
            int w=(int)(size.Width*ratio),h=(int)(size.Height*ratio);
            int x=box.X+(box.Width-w)/2,y=box.Y+(box.Height-h)/2;
            var props=new Properties{Flags=1|8,Left=x,Top=y,Right=x+w,Bottom=y+h,Visible=1};
            if(DwmUpdateThumbnailProperties(thumbnail,ref props)==0){
                status.Text=recording==null?(gameLabel.Length>0?"●  "+gameLabel:"●  Live preview"):recording()?(audioActive?.Invoke()==true?"●  REC + audio":"●  REC  ·  Silent"):"Starting…";
                screen.Text=floating==null?"":"Preview in separate window";
                pop.Enabled=true;
                return;
            }
        }
        Release();
        status.Text="Unavailable";
        screen.Text="Cannot preview this window";
        pop.Enabled=floating!=null;
    }

    private long noticeUntil;
    private string notice="";
    internal void ScreenshotNotice(string text,bool saved)
    {
        notice=text;
        noticeUntil=Environment.TickCount64+6000;
        heading.Font=bodyFont;
        heading.ForeColor=Aqua;
        heading.Text=text;
        if(!saved)return;
        offset=0;
        generation++;
        refreshAt=0;
        RefreshShots();
    }
    private string ShelfTitle=>noticeUntil>Environment.TickCount64?notice:offset==0?(Width<P(390)?"Screenshots":"Latest screenshots"):$"{offset+1} – {Math.Min(offset+count,paths.Length)} of {paths.Length}";

    private void UpdatePaging()
    {
        previous.Enabled=offset>0;
        next.Enabled=offset+count<paths.Length;
    }

    private void Page(int direction)
    {
        if(count==0 || paths.Length==0)return;
        offset=Math.Clamp(offset+count*direction,0,((paths.Length-1)/count)*count);
        UpdatePaging();
        generation++;refreshAt=0;RefreshShots();
    }

    private async void RefreshShots()
    {
        if(scanning || !Visible || count==0 || IsDisposed)return;
        scanning=true;
        int ticket=generation,n=count,start=offset;
        var loaded=new List<Shot>();
        var created=new List<Shot>();
        try{
            var known=covers.Select(c=>c.Item).ToArray();
            var files=await Task.Run(()=>{
                var list=new Dictionary<string,FileInfo>(StringComparer.OrdinalIgnoreCase);
                foreach(var folder in folders().Distinct(StringComparer.OrdinalIgnoreCase)){
                    if(ticket!=generation)return Array.Empty<string>();
                    try{
                        foreach(var f in new DirectoryInfo(folder).EnumerateFiles())
                            if(f.Extension.ToLowerInvariant() is ".png" or ".jpg" or ".jpeg" or ".bmp")
                                list.TryAdd(f.FullName,f);
                    }catch(Exception ex) when(ex is IOException or UnauthorizedAccessException){}
                }
                // Only read file content for size collisions among recent local captures.
                var recent=list.Values.Where(f=>(f.Attributes&FileAttributes.Offline)==0 && ((f.Attributes&FileAttributes.ReparsePoint)==0 || f.LinkTarget==null))
                    .OrderByDescending(f=>f.LastWriteTimeUtc).ThenBy(f=>f.Name).Take(96).ToArray();
                var repeated=recent.GroupBy(f=>f.Length).Where(g=>g.Count()>1).Select(g=>g.Key).ToHashSet();
                if(fingerprints.Count>192)fingerprints.Clear();
                string Key(FileInfo file){
                    if(!repeated.Contains(file.Length) || file.Length>32_000_000)return file.FullName;
                    if(fingerprints.TryGetValue(file.FullName,out var hit) && hit.Stamp==file.LastWriteTimeUtc.Ticks &&
                        hit.Length==file.Length)return hit.Hash;
                    try{
                        using var data=file.Open(FileMode.Open,FileAccess.Read,FileShare.Read|FileShare.Delete);
                        string hash=Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(data));
                        fingerprints[file.FullName]=(file.LastWriteTimeUtc.Ticks,file.Length,hash);
                        return hash;
                    }catch(Exception ex) when(ex is IOException or UnauthorizedAccessException){return file.FullName;}
                }
                var latest=recent.DistinctBy(Key).Take(48).ToArray();
                if(start>=latest.Length)start=Math.Max(0,(latest.Length-1)/n*n);
                foreach(var f in latest.Skip(start).Take(n)){
                    if(ticket!=generation)break;
                    if(known.FirstOrDefault(s=>s?.File==f.FullName && s.Stamp==f.LastWriteTimeUtc.Ticks) is {} cached){
                        loaded.Add(cached);continue;
                    }
                    try{
                        using var stream=f.Open(FileMode.Open,FileAccess.Read,FileShare.ReadWrite|FileShare.Delete);
                        using var img=Image.FromStream(stream);
                        double scale=Math.Min(480d/img.Width,300d/img.Height);
                        var shot=new Shot(f.FullName,f.LastWriteTimeUtc.Ticks,new Bitmap(img,Math.Max(1,(int)(scale*img.Width)),Math.Max(1,(int)(scale*img.Height))));
                        created.Add(shot);
                        loaded.Add(shot);
                    }catch(Exception ex) when(ex is IOException or UnauthorizedAccessException or ArgumentException or OutOfMemoryException or ExternalException){}
                }
                return latest.Select(f=>f.FullName).ToArray();
            });
            if(IsDisposed || !IsHandleCreated)return;
            await InvokeAsync(()=>{
            if(IsDisposed || ticket!=generation || !Visible)return;
            paths=files;offset=start;
            // Transfer ownership before releasing tiles that changed position.
            foreach(var tile in covers)if(tile.Item!=null && loaded.Contains(tile.Item))tile.Item=null;
            for(int i=0;i<n;i++)covers[i].Set(loaded.ElementAtOrDefault(i));
            created.Clear();
            empty.Text=files.Length==0?"No screenshots yet":"Screenshots unavailable";
            empty.Visible=loaded.Count==0;
            heading.Text=ShelfTitle;
            UpdatePaging();
            refreshAt=Environment.TickCount64+2400;
            });
        }catch(Exception ex){
            System.Diagnostics.Trace.WriteLine(ex.GetType().Name);
            refreshAt=Environment.TickCount64+5000;
        }
        finally{
            // A stale worker owns only its newly decoded images, never cached UI bitmaps.
            foreach(var shot in created)shot.Image.Dispose();
            scanning=false;
        }

    }

    private sealed class PictureTile : Button
    {
        internal Shot? Item;
        internal PictureTile(){DoubleBuffered=true;FlatStyle=FlatStyle.Flat;Cursor=Cursors.Hand;ResizeRedraw=true;}
        internal void Set(Shot? shot)
        {
            if(Item!=shot)Item?.Image.Dispose();
            Item=shot;
            AccessibleName=shot==null?"Screenshot":Path.GetFileName(shot.File);
            Visible=shot!=null;
            Invalidate();
        }
        protected override void OnPaint(PaintEventArgs e)
        {
            var g=e.Graphics;
            g.Clear(Tile);
            if(Item==null)return;
            var image=Item.Image;
            int caption=Height>Font.Height*3?Font.Height+6:0;
            g.SetClip(new Rectangle(2,2,Math.Max(1,Width-4),Math.Max(1,Height-caption-4)));
            double scale=Math.Max((Width-4d)/image.Width,(Height-caption-4d)/image.Height);
            int w=(int)(image.Width*scale),h=(int)(image.Height*scale);
            g.DrawImage(image,(Width-w)/2,(Height-caption-h)/2,w,h);
            g.ResetClip();
            if(caption>0)TextRenderer.DrawText(g,new DateTime(Item.Stamp,DateTimeKind.Utc).ToLocalTime().ToString("MMM d   HH:mm"),
                Font,new Rectangle(4,Height-caption,Width-8,caption),Ink,TextFormatFlags.HorizontalCenter|TextFormatFlags.VerticalCenter|TextFormatFlags.SingleLine);
            using var pen=new Pen(Focused?Aqua:Color.FromArgb(44,75,102),Focused?4:1);
            g.DrawRectangle(pen,1,1,Width-3,Height-3);
        }
        protected override void Dispose(bool disposing){if(disposing)Item?.Image.Dispose();base.Dispose(disposing);}
    }

    protected override void Dispose(bool disposing)
    {
        if(disposing){generation++;Release();tick.Dispose();floating?.Dispose();floating=null;}
        base.Dispose(disposing);
        if(disposing){bodyFont.Dispose();headingFont.Dispose();screenFont.Dispose();}
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct Properties{internal uint Flags;internal int Left,Top,Right,Bottom,SLeft,STop,SRight,SBottom;internal byte Opacity;internal int Visible,ClientOnly;}
    [DllImport("user32.dll")]private static extern bool ReleaseCapture();
    [DllImport("user32.dll")]private static extern nint SendMessage(nint hwnd,int message,nint w,nint l);
    [DllImport("user32.dll")]private static extern uint GetWindowThreadProcessId(nint hwnd,out uint pid);
    [DllImport("user32.dll")]private static extern bool IsWindowVisible(nint hwnd);
    [DllImport("user32.dll")]private static extern bool IsIconic(nint hwnd);
    [DllImport("dwmapi.dll")]private static extern int DwmRegisterThumbnail(nint dest,nint src,out nint handle);
    [DllImport("dwmapi.dll")]private static extern int DwmUnregisterThumbnail(nint handle);
    [DllImport("dwmapi.dll")]private static extern int DwmQueryThumbnailSourceSize(nint handle,out Size size);
    [DllImport("dwmapi.dll")]private static extern int DwmUpdateThumbnailProperties(nint handle,ref Properties properties);
}
