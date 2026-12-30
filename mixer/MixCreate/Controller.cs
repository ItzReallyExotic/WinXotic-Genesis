using System.Drawing.Imaging;
namespace WinXotic.Beacn;
internal record Slot(string Name,int Personal,int Audience,bool Linked,bool Muted,int Rgb,int Mode=0,int MutedRgb=0xff123c,string Apps="");
internal record View(Slot[] Slots,int Page,int Pages,bool Audience);
internal record Input(string Key,int Index=0,int Value=0);
// All coordinates remain inside the panel's eight-pixel safe margin.
internal readonly record struct PanelStyle(int X,int Y,bool Dim,bool Rest)
{
    internal static PanelStyle At(long elapsed,long idle)
    {
        if(idle>=600_000)return new(0,0,false,true);
        var (x,y)=((elapsed/60_000)%8) switch {
            1=>(2,0),2=>(2,2),3=>(0,2),4=>(-2,2),
            5=>(-2,0),6=>(-2,-2),7=>(0,-2),_=>(0,0)
        };
        return new(x,y,idle>=180_000,false);
    }
}

internal sealed class Controller : IDisposable
{
    volatile View? latest;
    volatile bool quit;
    int gates;
    internal Action? Wake;
    internal volatile bool Online;
    long lastTurn;
    long lastInteraction;
    internal void RestDisplay()=>Interlocked.Exchange(ref lastInteraction,Environment.TickCount64-600_000);
    void Touch()=>Interlocked.Exchange(ref lastInteraction,Environment.TickCount64);
    internal static bool Edited(View before,View after){
        if(before.Page!=after.Page||before.Audience!=after.Audience)return true;
        for(int i=0;i<Math.Min(before.Slots.Length,after.Slots.Length);i++){
            var a=before.Slots[i];var b=after.Slots[i];
            if(a.Name==b.Name && (a.Personal!=b.Personal||a.Audience!=b.Audience||
                a.Muted!=b.Muted||a.Linked!=b.Linked||a.Mode!=b.Mode))return true;
        }
        return false;
    }
    int reportCount;
    internal void Mark(string operation,long start){
        if(start==0||reportCount>=40)return;
        var ms=System.Diagnostics.Stopwatch.GetElapsedTime(start).TotalMilliseconds;
        if(ms<0||ms>1000)return;
        Interlocked.Increment(ref reportCount);
        ThreadPool.QueueUserWorkItem(_=>Report($"{operation} {ms:F1} ms"));
    }
    readonly Queue<Input> pending=new();
    readonly HashSet<string> held=new();
    readonly Thread worker;
    readonly bool raw=Environment.GetCommandLineArgs().Contains("--trace-controller");
    int traces;
    readonly object logSync=new();
    readonly long[] previous=new long[4];
    readonly int[] direction=new int[4];
    bool overflow;
    internal Controller(){worker=new Thread(Run){Name="WinXotic • Mix Create",IsBackground=true};}
    internal void Start()=>worker.Start();
    internal void Gate(int bit,bool closed){if(closed){Interlocked.Or(ref gates,bit);lock(pending)pending.Clear();}else Interlocked.And(ref gates,~bit);}
    bool Paused=>Volatile.Read(ref gates)!=0;
    internal void Report(string what){
        try{var dir=Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),"WinXotic Mixer");
            Directory.CreateDirectory(dir);
            var path=Path.Combine(dir,"controller.log");lock(logSync){
            if(!File.Exists(path)||new FileInfo(path).Length<1024*1024)File.AppendAllText(path,DateTime.UtcNow.ToString("O")+" "+what+Environment.NewLine);
        }}catch(IOException){}catch(UnauthorizedAccessException){}
    }
    void Trace(string dir,byte[] bytes){if(raw&&bytes.Length>0&&traces++<250)Report(dir+Convert.ToHexString(bytes));}
    internal void Publish(View state)=>latest=state;
    internal void Turn(int index,int ticks){
        if(index<0||index>3||ticks==0||Paused)return;
        long now=Environment.TickCount64;
        int scale=direction[index]==Math.Sign(ticks)&&now-previous[index]<65?2:1;
        previous[index]=now;direction[index]=Math.Sign(ticks);
        Push(new("turn",index,Math.Clamp(ticks,-20,20)*scale));
    }
    internal void Button(string id,bool pressed){
        if(!pressed){held.Remove(id);return;}
        if(!held.Add(id)||Paused)return;
        Array.Clear(direction);
        if(id is "mix" or "left" or "right")Push(new(id));
        else if(id.Length==5&&id[4] is >= '0' and <= '3'&&id[..4] is "mute" or "dial")Push(new(id[..4],id[4]-'0'));
    }
    void Push(Input action){
        Touch();
        lock(pending){
            if(overflow||Paused)return;
            if(pending.Count>=256){pending.Clear();overflow=true;}
            else{
                if(pending.Count==0)lastTurn=System.Diagnostics.Stopwatch.GetTimestamp();
                pending.Enqueue(action);
            }
        }
        Wake?.Invoke();
    }
    internal void Drain(Action<Input> apply){
        for(int n=0;n<24;n++){
            Input? cmd;
            lock(pending){
                if(overflow)cmd=new("overflow");
                else if(!pending.TryDequeue(out cmd))return;
            }
            if(cmd.Key=="overflow"){
                // No new events until the safety action completes. Gate changes and
                // disconnects may clear queued inputs, never the safety latch.
                apply(cmd);
                lock(pending)overflow=false;
                return;
            }
            if(!Paused){apply(cmd);if(n==0)Mark("USB event to applied",lastTurn);}
        }
    }
    internal static IEnumerable<Rectangle> Changed(View? from,View to){
        if(from==null||from.Page!=to.Page||from.Pages!=to.Pages||from.Audience!=to.Audience||from.Slots.Length!=to.Slots.Length){yield return new(0,0,800,480);yield break;}
        for(int i=0;i<to.Slots.Length;i++){
            var a=from.Slots[i];var b=to.Slots[i];
            if(a==b)continue;
            int x=12+i*196;
            if(a with {Personal=b.Personal,Audience=b.Audience}==b){
                int left=a.Personal!=b.Personal?6:94;
                int right=a.Audience!=b.Audience?182:94;
                yield return new(x+left,104,right-left,204);
            }else if(a with {Apps=b.Apps}==b)yield return new(x+4,324,180,54);
            else yield return new(x-4,56,196,416);
        }
    }
    internal static void Draw(View? from,View to,Action<int,int,byte[]> send,
        PanelStyle previous=default,PanelStyle style=default){
        if(from!=null && previous==style && style.Rest)return;
        Rectangle[] rects=from==null||previous!=style ? [new(0,0,800,480)] : Changed(from,to).ToArray();
        if(from!=null && previous==style)
            for(int i=0;i<rects.Length;i++)
                if(rects[i].Width!=800)rects[i].Offset(style.X,style.Y);
        if(rects.Length==0)return;
        using var full=Display.Render(to,style);
        foreach(var rect in rects){
            using var bitmap=full.Clone(rect,PixelFormat.Format24bppRgb);
            using var bytes=new MemoryStream();
            bitmap.Save(bytes,ImageFormat.Jpeg);
            send(rect.X,rect.Y,bytes.ToArray());
        }
    }
    void Run(){
        int retry=300;
        while(!quit){
            if(Paused||latest==null){Thread.Sleep(100);continue;}
            try{
                using var usb=Usb.Open();
                bool identified=false;
                var protocol=new Protocol(bytes=>{Trace("out ",bytes);usb.Write(bytes);},()=>{
                    var b=usb.Read();
                    if(identified)Trace("in ",b);
                    return b;
                },Turn,Button);
                held.Clear();Array.Clear(direction);
                try{
                    protocol.Start();identified=true;Online=true;
                    Report("Connected "+usb.Description);
                    View? shown=null;
                    PanelStyle prior=default;
                    long connected=Environment.TickCount64;
                    Touch();
                    while(!quit&&!Paused){
                        protocol.Tick();
                        if(quit||Paused)break;
                        var next=latest!;
                        long started=System.Diagnostics.Stopwatch.GetTimestamp();
                        if(shown!=null && Edited(shown,next))Touch();
                        long now=Environment.TickCount64;
                        var style=PanelStyle.At(now-connected,now-Interlocked.Read(ref lastInteraction));
                        if(shown==null || !ReferenceEquals(shown,next) || prior!=style)
                            Draw(shown,next,(x,y,bytes)=>{if(!quit&&!Paused)protocol.Draw(x,y,bytes);},prior,style);
                        prior=style;
                        if(!quit&&!Paused)protocol.Lights(shown,next);
                        if(shown!=null && !shown.Slots.SequenceEqual(next.Slots))Mark("LCD render and write",started);
                        shown=next;retry=300;
                        Thread.Sleep(2);
                    }
                }finally{Online=false;protocol.Stop();}
            }catch(FileNotFoundException){}catch(Exception ex){Report(ex.GetType().Name+" "+ex.Message);}
            lock(pending)pending.Clear();
            for(int n=0;!quit&&n<retry;n+=50)Thread.Sleep(50);
            retry=Math.Min(5000,retry*2);
        }
    }
    public void Dispose(){quit=true;if(worker.IsAlive)worker.Join(13000);}
}
