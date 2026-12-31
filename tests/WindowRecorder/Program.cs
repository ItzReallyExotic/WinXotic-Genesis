using System.Reflection;
using Windows.Media.Editing;
using Windows.Media.MediaProperties;
using Windows.Storage;
using Windows.Storage.Streams;

internal static class Program
{
    [STAThread]
    static void Main(string[] args)
    {
        if(args is ["--isolation"]){SyntheticIsolation.Run().GetAwaiter().GetResult();return;}
        Application.SetHighDpiMode(HighDpiMode.DpiUnaware);
        using var source=new Form{ShowInTaskbar=false,FormBorderStyle=FormBorderStyle.None,
            StartPosition=FormStartPosition.Manual,Location=new(4,4),ClientSize=new(320,180),BackColor=Color.Teal};
        bool mux=args.Contains("--synthetic-audio");
        var app=Assembly.LoadFrom(args[0]);
        GHelper.Streaming.StreamBackdrop.Native=app.GetType("GHelper.Streaming.StreamBackdrop",true)!;
        var type=mux?typeof(GHelper.UI.WindowRecorder):app.GetType("GHelper.UI.WindowRecorder",true)!;
        string route="Game";
        bool close=args.Contains("--close");
        bool Valid()=>Volatile.Read(ref route)=="Game";
        object Recorder(nint hwnd)=>mux
            ? new GHelper.UI.WindowRecorder(hwnd,Valid,100001){OwnsWindow=(_,pid)=>pid==100001}
            : Activator.CreateInstance(type,BindingFlags.Instance|BindingFlags.Public|BindingFlags.NonPublic,
                null,[hwnd,(Func<bool>)Valid,0],null)!;
        Task<string> Run(object obj)=>Task.Run(()=>(Task<string>)type.GetMethod("RecordAsync",BindingFlags.NonPublic|BindingFlags.Instance)!
            .Invoke(obj,[args[1]])!);
        try{Run(Recorder(0)).GetAwaiter().GetResult();throw new Exception("Accepted null window");}
        catch(InvalidOperationException){Console.WriteLine("PASS missing source refused");}
        source.Show();
        int x=0;
        source.Paint+=(_,e)=>e.Graphics.FillRectangle(Brushes.Gold,x,10,40,40);
        var recorder=Recorder(source.Handle);
        var task=Run(recorder);
        using var distractor=new Form{ShowInTaskbar=false,FormBorderStyle=FormBorderStyle.None,StartPosition=FormStartPosition.Manual,
            Location=new(165,4),ClientSize=source.ClientSize,BackColor=Color.Red};
        long start=Environment.TickCount64,first=0;
        var started=type.GetProperty("Started",BindingFlags.NonPublic|BindingFlags.Instance)!;
        while(!task.IsCompleted && Environment.TickCount64-start<15000){
            if(first==0 && (bool)started.GetValue(recorder)!)first=Environment.TickCount64;
            long elapsed=first==0?0:Environment.TickCount64-first;
            x=(int)(elapsed/7%590);
            if(elapsed>1500 && !distractor.Visible)distractor.Show();
            if(elapsed>3200 && source.Visible){
                if(close)source.Close();
                else Volatile.Write(ref route,"Chat");
            }
            if(!source.IsDisposed){source.Invalidate();source.Update();}
            Application.DoEvents();Thread.Sleep(22);
        }
        if(!task.IsCompleted)throw new TimeoutException("Recorder did not finish");
        if(!close && (!source.Visible || route!="Chat"))throw new Exception("Reassignment failed");
        var path=task.GetAwaiter().GetResult();
        Console.WriteLine("Synthetic MP4 bytes "+new FileInfo(path).Length);
        Task.Run(async ()=>{
            var clip=await MediaClip.CreateFromFileAsync(await StorageFile.GetFileFromPathAsync(path));
            Console.WriteLine($"Seconds {clip.OriginalDuration.TotalSeconds} audio {clip.EmbeddedAudioTracks.Count}");
            if(clip.OriginalDuration.TotalSeconds<1 || clip.EmbeddedAudioTracks.Count!=(mux?1:0))throw new Exception("Bad duration or audio");
            var composition=new MediaComposition();
            composition.Clips.Add(clip);
            foreach(double fraction in new[]{.15,.8}){
                using var image=await composition.GetThumbnailAsync(TimeSpan.FromSeconds(clip.OriginalDuration.TotalSeconds*fraction),320,180,VideoFramePrecision.NearestFrame);
                using var stream=image.AsStreamForRead();
                using var bitmap=new Bitmap(stream);
                var pixel=bitmap.GetPixel(225,90);
                if(pixel.G<75 || pixel.B<75 || pixel.R>55)throw new Exception("Wrong source "+pixel);
            }
            Console.WriteLine($"PASS {clip.OriginalDuration.TotalSeconds:F2}s {(mux?"synthetic AAC":"no audio")}, decoded teal before and after red distractor, stops at {(close?"window close":"manual reassignment while game remains open")}");
        }).GetAwaiter().GetResult();
    }
}
