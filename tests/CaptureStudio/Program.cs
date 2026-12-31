using GHelper.UI;
using System.Drawing.Drawing2D;
using System.Reflection;

internal static class Program
{
    static void Check(bool ok,string name)
    {
        if(!ok)throw new Exception(name);
        Console.WriteLine("PASS "+name);
    }
    static void Until(Func<bool> ready,string name)
    {
        long start=Environment.TickCount64;
        while(!ready() && Environment.TickCount64-start<6000){Application.DoEvents();Thread.Sleep(20);}
        Check(ready(),name);
    }
    static Form Demo()=>new(){ShowInTaskbar=false,StartPosition=FormStartPosition.Manual,
        Location=new(-15000,-15000),AutoScaleMode=AutoScaleMode.None,ClientSize=new(520,650)};
    private sealed class FeedLifetime : IDisposable
    {
        internal int Disposals;
        public void Dispose()=>Disposals++;
    }

    [STAThread]
    static void Main(string[] args)
    {
        Application.SetHighDpiMode(HighDpiMode.DpiUnaware);
        Application.EnableVisualStyles();
        System.Diagnostics.Trace.Listeners.Add(new System.Diagnostics.TextWriterTraceListener(Console.Out));
        System.Diagnostics.Trace.AutoFlush=true;
        Control.CheckForIllegalCrossThreadCalls=true;
        string root=Directory.CreateTempSubdirectory("WinXoticCapture").FullName;
        string Folder(string name)=>Directory.CreateDirectory(Path.Combine(root,name)).FullName;
        var steam=Folder("userdata/123/760/remote/456/screenshots");
        var config=Folder("userdata/123/config");
        var custom=Folder("SteamExport");
        File.WriteAllText(Path.Combine(config,"localconfig.vdf"),"\"ScreenshotPath\" \""+custom+"\"");
        var share=Folder("ShareX");
        var month=Folder("Shots/2026-12");
        File.WriteAllText(Path.Combine(share,"ApplicationConfig.json"),System.Text.Json.JsonSerializer.Serialize(
            new{UseCustomScreenshotsPath=true,CustomScreenshotsPath=Folder("Shots")}));
        var green=Folder("Greenshot");
        File.WriteAllText(Path.Combine(green,"Greenshot.ini"),"OutputFilePath="+Folder("GreenExport"));
        string[] folders=ScreenshotFolders.ToolFolders(root,root,root).ToArray();
        Check(new[]{steam,custom,month,Folder("GreenExport")}.All(folders.Contains),"Steam, ShareX and Greenshot paths");
        string Shot(string folder,int i){
            string path=Path.Combine(folder,$"Game-{i}.png");
            using var bmp=new Bitmap(640,360);
            using var g=Graphics.FromImage(bmp);
            g.SmoothingMode=SmoothingMode.AntiAlias;
            Color[] colors=[Color.OrangeRed,Color.Turquoise,Color.CornflowerBlue,Color.Coral,Color.Violet,Color.Gold];
            using var brush=new LinearGradientBrush(new Rectangle(0,0,640,360),Color.MidnightBlue,colors[i],90f);
            g.FillRectangle(brush,0,0,640,360);
            g.FillEllipse(Brushes.LemonChiffon,90+i*86,65,98,98);
            for(int j=0;j<3;j++){
                using var mountain=new SolidBrush(Color.FromArgb(105+j*74,9,18,46));
                int y=100+60*j;
                g.FillPolygon(mountain,[new Point(0,y),new Point(168,y+76),new Point(270,y-12),new Point(390,y+62),new Point(520,y-14),new Point(640,y+30),new Point(640,360),new Point(0,360)]);
            }
            bmp.Save(path);
            File.SetLastWriteTime(path,new DateTime(2026,12,30,15,10+i*8,0));
            return path;
        }
        Shot(steam,0);Shot(month,1);Shot(custom,2);string newest=Shot(steam,3);
        Shot(Folder("Unrelated"),5);
        File.Copy(newest,Path.Combine(custom,"Z-duplicated.png"));
        SynchronizationContext.SetSynchronizationContext(new WindowsFormsSynchronizationContext());
        using var form=Demo();
        using var game=Demo();
        game.BackgroundImage=new Bitmap(newest);
        game.Show();
        int calls=0;
        string? opened=null;
        var studio=new CaptureStudio(()=>game.Handle,()=>calls++,()=>calls++,()=>calls++,()=>folders.Append(steam),path=>opened=path)
            {Dock=DockStyle.Fill,Visible=false};
        form.Controls.Add(studio);
        form.Show();studio.Visible=true;
        Button Button(string text)=>studio.Controls.OfType<Button>().Single(b=>b.Text==text);
        Button[] Tiles()=>studio.Controls.OfType<Button>().Where(b=>b.Visible && b.AccessibleName?.EndsWith(".png")==true).ToArray();
        T Field<T>(string name)=>(T)typeof(CaptureStudio).GetField(name,BindingFlags.Instance|BindingFlags.NonPublic)!.GetValue(studio)!;
        var sound=Field<Button>("sound");
        sound.PerformClick();
        Check(studio.IncludeAudio && studio.Pinned==0 && sound.Text=="Game audio · On","Enable audio preference without pinning a window");
        sound.PerformClick();
        Check(!studio.IncludeAudio && sound.Text=="Game audio · Off","Explicit off");
        sound.PerformClick();
        studio.Pin(0);
        Check(studio.IncludeAudio,"Source reset retains saved On preference");
        sound.PerformClick();
        Check(!studio.IncludeAudio,"Return to Off before layout tests");
        Until(()=>Tiles().Length==3,"Loaded thumbnails");
        Check(Field<string[]>("paths").Length==4 && Tiles()[0].AccessibleName=="Game-3.png","Deduplication, scope and order");
        Tiles()[0].PerformClick();
        Check(opened==newest,"Open selected file");
        Button("›").PerformClick();
        Until(()=>Tiles().Length==1 && !Field<bool>("scanning"),"Older screenshots");
        Button("‹").PerformClick();
        Until(()=>Tiles().Length==3,"Newer screenshots");
        Shot(month,4);
        Until(()=>Tiles()[0].AccessibleName=="Game-4.png","New arrival");
        foreach(var size in new Size[]{new(520,650),new(320,330),new(400,420),new(700,880)}){
            form.ClientSize=size;
            Until(()=>Tiles().Length==Math.Clamp(size.Width/145,2,4),"Responsive shelf "+size);
            Check(studio.Controls.Cast<Control>().Where(c=>c.Visible).All(c=>studio.ClientRectangle.Contains(c.Bounds)),"Bounds "+size);
            var note=Field<Label>("disclosure");
            Check(note.Top>=sound.Bottom && note.Bottom<=Field<Label>("heading").Top &&
                note.Text.Contains("No mic") && note.Text.Contains("helper"),"Inline disclosure "+size);
            Tiles()[0].Focus();
            using var bitmap=new Bitmap(studio.Width,studio.Height);
            studio.DrawToBitmap(bitmap,studio.ClientRectangle);
            bitmap.Save(Path.Combine(args[0],"Capture-"+size.Width+".png"));
        }
        Button("›").PerformClick();
        Until(()=>Tiles().Length==1 && !Field<bool>("scanning"),"Partial final page");
        form.ClientSize=new(520,650);
        Until(()=>Tiles().Length==2 && !Field<bool>("scanning"),"Resize on final page");
        Check(Field<int>("offset")==3 && Tiles()[1].AccessibleName=="Game-0.png","Resize keeps final image reachable");
        Button("‹").PerformClick();
        Until(()=>Tiles().Length==3 && !Field<bool>("scanning"),"Back to latest after resize");
        Check(Tiles()[0].AccessibleName=="Game-4.png" && !Button("‹").Enabled,"First page aligned");
        foreach(string button in new[]{"Screenshot","Record game","Game Bar"})Button(button).PerformClick();
        Check(calls==3,"All shortcut callbacks without sending keys");
        Button("›").PerformClick();
        Shot(steam,5);
        studio.ScreenshotNotice("Saved to Pictures / WinXotic / Screenshots",true);
        Until(()=>Tiles().FirstOrDefault()?.AccessibleName=="Game-5.png","Screenshot save refreshes newest page");
        Check(Field<Label>("heading").Text.StartsWith("Saved") && Field<int>("offset")==0,"Save feedback survives gallery update");
        Button("Preview").PerformClick();
        Check(Field<nint>("source")==game.Handle,"Pinned demo window");
        Check(Field<nint>("thumbnail")!=0,"DWM preview active");
        var grip=Field<Label>("grip");
        var screen=Field<Label>("screen");
        int height=screen.Height;
        void Mouse(string name,int clicks,int y)=>typeof(Control).GetMethod(name,BindingFlags.NonPublic|BindingFlags.Instance)!
            .Invoke(grip,[new MouseEventArgs(MouseButtons.Left,clicks,5,y,0)]);
        Mouse("OnMouseDown",1,5);Mouse("OnMouseMove",1,45);
        Check(screen.Height>height,"Resize docked player");
        Mouse("OnMouseDown",2,5);
        Check(screen.Height==height,"Reset docked player");
        grip.Capture=false;
        Button("Pop out").PerformClick();
        var floating=Field<Form>("floating");
        floating.ClientSize=new(460,310);
        floating.Location=new(-14000,-14000);
        Application.DoEvents();
        Check(Field<nint>("destination")==floating.Handle && floating.ClientSize.Width==460,"Resize floating player");
        Button("Dock").PerformClick();
        Check(Field<nint>("destination")==form.Handle,"Redock to original player");
        Button("Pop out").PerformClick();
        floating=Field<Form>("floating");
        studio.Visible=false;
        Check(Field<nint>("destination")==floating.Handle && Tiles().Length==0,"Hidden Hub keeps detached player only");
        floating.Close();
        Check(Field<nint>("thumbnail")==0 && !Field<System.Windows.Forms.Timer>("tick").Enabled,"Close detached player while hidden");
        studio.Visible=true;
        Until(()=>Field<nint>("destination")==form.Handle,"Reopen docked preview");
        Button("Pop out").PerformClick();
        floating=Field<Form>("floating");
        sound.PerformClick();
        Check(studio.IncludeAudio,"Audio before route loss");
        studio.CanPreview=()=>false;
        Until(()=>Field<nint>("thumbnail")==0 && studio.Pinned==0,"Route lost clears preview");
        Check(studio.IncludeAudio,"Route loss preserves saved On preference");
        sound.PerformClick();
        Check(!studio.IncludeAudio,"Can switch Off without an available game");
        Check(floating.IsDisposed && !Button("Pop out").Enabled,"Popup closes on route loss");
        studio.CanPreview=()=>true;
        Button("Preview").PerformClick();
        studio.Visible=false;
        Check(Field<nint>("thumbnail")==0 && Tiles().Length==0,"Release on hide");
        studio.Visible=true;
        Until(()=>Tiles().Length>0,"Refresh after reopen");
        studio.Recording(()=>true,()=>false);
        Check(Button("Stop").Enabled && !Button("Clear").Enabled,"Recording locks preview source");
        studio.Recording(null);
        game.Close();
        Until(()=>Field<nint>("source")==0,"Disconnect clears preview");

        // A fresh pane should discover only the fake game supplied by DetectGame.
        // All commands are counters. No endpoint, keyboard or recorder is used.
        studio.Dispose();
        using var candidate=Demo();
        candidate.BackColor=Color.Teal;
        candidate.Show();
        nint hwnd=candidate.Handle;
        var writes=new List<bool>();
        int requests=0, detections=0;
        bool routed=true;
        const string gameName="Demo Arena",missing="No demo game routed";
        studio=new CaptureStudio(()=>{requests++;return routed?hwnd:0;},
            ()=>calls++,()=>calls++,()=>calls++,()=>folders,_=>calls++,savedAudio:false,saveAudio:writes.Add){
            Dock=DockStyle.Fill,Visible=false,
            DetectGame=()=>{
                detections++;
                return routed?(hwnd, gameName):((nint)0, missing);
            },
            CanPreview=()=>routed
        };
        form.Controls.Add(studio);
        var status=Field<Label>("status");
        var prompt=Field<Label>("screen");
        var toggle=Field<Button>("preview");
        studio.Visible=true;
        Until(()=>studio.Pinned==hwnd && Field<nint>("thumbnail")!=0 && status.Text.Contains(gameName),
            "Auto preview pins the detected game and displays its label");
        Check(detections>0 && requests==0 && calls==3 && !studio.IncludeAudio && toggle.Text=="Clear",
            "Opening Capture requires no clicks and enables no audio or commands");
        toggle.PerformClick();
        Check(studio.Pinned==0 && Field<nint>("thumbnail")==0 && toggle.Text=="Preview","Clear releases auto preview");
        long hold=Environment.TickCount64+2200;
        while(Environment.TickCount64<hold){
            Application.DoEvents();
            if(studio.Pinned!=0 || Field<nint>("thumbnail")!=0)throw new Exception("Auto preview ignored Clear");
            Thread.Sleep(20);
        }
        Check(toggle.Text=="Preview" && !studio.IncludeAudio,"Clear persists through automatic refreshes");
        toggle.PerformClick();
        Until(()=>studio.Pinned==hwnd && toggle.Text=="Clear","Preview resumes after manual Clear");
        Field<Button>("sound").PerformClick();
        Check(studio.IncludeAudio,"Synthetic audio preference armed explicitly");
        routed=false;
        Until(()=>studio.Pinned==0 && Field<nint>("thumbnail")==0,
            "Lost Game route releases preview");
        Check(studio.IncludeAudio && writes.SequenceEqual([true]),"Losing a route never overwrites the saved preference");
        Until(()=>prompt.Text.Contains(missing),"Unavailable detector label visible");
        int polls=detections;
        routed=true;
        Until(()=>detections>polls && studio.Pinned==hwnd && status.Text.Contains(gameName),
            "Periodic detection restores game preview without another click");
        Check(calls==3 && studio.IncludeAudio && toggle.Text=="Clear","Recovery retains On without starting capture");
        studio.Recording(()=>true,()=>false);
        Check(studio.IncludeAudio && !Field<Button>("sound").Enabled,"Silent fallback leaves saved choice untouched");
        studio.Recording(null);
        Check(studio.IncludeAudio && writes.SequenceEqual([true]),"Recording completion preserves On");
        studio.Visible=false;
        Check(Field<nint>("thumbnail")==0,"Hidden auto preview releases DWM handle");
        studio.Dispose();
        CaptureStudio Reopen()=>new(()=>0,()=>calls++,()=>calls++,()=>calls++,()=>folders,_=>calls++,
            savedAudio:writes.Last(),saveAudio:writes.Add){Dock=DockStyle.Fill,Visible=false};
        studio=Reopen();
        form.Controls.Add(studio);
        studio.Visible=true;
        Check(studio.IncludeAudio && studio.Pinned==0 && calls==3 && writes.Count==1,
            "Fresh pane restores On without a game or recording");
        Field<Button>("sound").PerformClick();
        Check(!studio.IncludeAudio && writes.SequenceEqual([true,false]),"Explicit Off saved even with no game");
        studio.Dispose();
        studio=Reopen();
        form.Controls.Add(studio);
        studio.Visible=true;
        Check(!studio.IncludeAudio && writes.Count==2 && calls==3,"Fresh pane restores Off without writes or recording");
        studio.Dispose();
        studio=new CaptureStudio(()=>0,()=>calls++,()=>calls++,()=>calls++,()=>folders,_=>calls++,
            savedAudio:false,saveAudio:_=>throw new IOException("Synthetic save failure")){Dock=DockStyle.Fill};
        form.Controls.Add(studio);
        Field<Button>("sound").PerformClick();
        Check(!studio.IncludeAudio && calls==3,"Failed save cannot enable game audio or recording");
        studio.Dispose();

        // The injected feed supplies only generated pixels. It must stay bound
        // to the same window while docking, and release all frames on Clear.
        var feeds=new List<FeedLifetime>();
        var frames=new Queue<Bitmap>();
        bool wrongWindow=false;
        void Push(Color color){
            var frame=new Bitmap(160,90);
            using(var graphics=Graphics.FromImage(frame)){
                graphics.Clear(color);
                graphics.FillEllipse(Brushes.Gold,2,2,12,12);
            }
            frames.Enqueue(frame);
        }
        routed=true;
        studio=new CaptureStudio(()=>hwnd,()=>calls++,()=>calls++,()=>calls++,()=>folders,_=>calls++){
            Dock=DockStyle.Fill,Visible=false,
            DetectGame=()=>routed?(hwnd,gameName):((nint)0,missing),
            CanPreview=()=>routed,
            OpenPreview=window=>{
                if(window!=hwnd)wrongWindow=true;
                var lifetime=new FeedLifetime();
                feeds.Add(lifetime);
                return (lifetime,()=>frames.TryDequeue(out var frame)?frame:null);
            }
        };
        form.Controls.Add(studio);
        status=Field<Label>("status");
        prompt=Field<Label>("screen");
        studio.Visible=true;
        void VerifyCopy(nint window,Color? color,bool expectedLive,string name){
            using var copy=studio.CopyFrame(window,out bool live);
            bool correct=color==null?copy==null:copy!=null && copy.GetPixel(80,45).ToArgb()==color.Value.ToArgb();
            Check(correct && live==expectedLive,name);
            copy?.SetPixel(80,45,Color.White);
        }
        Until(()=>status.Text.StartsWith("Waiting") && feeds.Count==1,"No frames shows Waiting");
        VerifyCopy(hwnd,null,false,"Waiting cannot provide a screenshot");
        Push(Color.Teal);
        Until(()=>status.Text.StartsWith("Last frame"),"First valid sample is Last frame");
        VerifyCopy(hwnd,Color.Teal,false,"First sample available as a still");
        VerifyCopy(hwnd,Color.Teal,false,"Caller owns an independent bitmap");
        Push(Color.Coral);
        Until(()=>status.Text.StartsWith("Live"),"Second changed sample is Live");
        VerifyCopy(hwnd,Color.Coral,true,"Live screenshot uses the latest pixels");
        VerifyCopy(form.Handle,null,false,"Other window cannot read frame or Live status");
        VerifyCopy(0,null,false,"Null window cannot read frame or Live status");
        long liveAt=Environment.TickCount64;
        Until(()=>status.Text.StartsWith("Last frame"),"Paused source returns to Last frame");
        Check(Environment.TickCount64-liveAt>=1100,"Freshness expires after 1200 ms allowing for polling jitter");
        VerifyCopy(hwnd,Color.Coral,false,"Paused source keeps only the last still");
        Push(Color.Orchid);
        Until(()=>status.Text.StartsWith("Live"),"Changed frame after pause resumes Live");
        Button("Pop out").PerformClick();
        floating=Field<Form>("floating");
        Check(floating.BackgroundImage!=null && prompt.BackgroundImage==null && feeds.Count==1 &&
            feeds[0].Disposals==0,"Pop-out transfers the image without reopening capture");
        Push(Color.CornflowerBlue);
        Until(()=>floating.BackgroundImage is Bitmap b && b.GetPixel(80,45).ToArgb()==Color.CornflowerBlue.ToArgb(),
            "Detached window displays incoming frames");
        Button("Dock").PerformClick();
        Check(floating.IsDisposed && prompt.BackgroundImage!=null && feeds.Count==1 &&
            feeds[0].Disposals==0,"Redock transfers the same feed");
        VerifyCopy(hwnd,Color.CornflowerBlue,true,"Dock retains latest frame");
        Button("Clear").PerformClick();
        Check(feeds[0].Disposals==1 && studio.Pinned==0 && prompt.BackgroundImage==null,
            "Clear disposes the feed and removes the image");
        VerifyCopy(hwnd,null,false,"Clear forgets the prior frame");
        Button("Preview").PerformClick();
        Until(()=>feeds.Count==2 && status.Text.StartsWith("Waiting"),"Reopening starts a fresh feed");
        Push(Color.Teal);
        Push(Color.Coral);
        Until(()=>status.Text.StartsWith("Live"),"Replacement feed becomes Live");
        routed=false;
        VerifyCopy(hwnd,null,false,"Route loss blocks screenshots before the next timer tick");
        Until(()=>feeds[1].Disposals==1 && studio.Pinned==0 && prompt.BackgroundImage==null,
            "Invalid route clears and disposes the preview");
        VerifyCopy(hwnd,null,false,"Released route never exposes the previous image");
        Check(!wrongWindow && calls==3 && feeds.Count==2 && feeds.All(f=>f.Disposals==1),
            "No alternate HWND, duplicate release or capture command");
        form.Close();
        game.BackgroundImage?.Dispose();
        Directory.Delete(root,true);
    }
}
