using GHelper.Intelligence;
using System.Reflection;

// Exercise only stateless wake decisions and in-memory activations from the
// built assembly. Never construct IntelligenceService or access an endpoint.
internal static class Program
{
    delegate bool Detect(ref long tick,long now);
    private static void Check(bool ok,string name)
    {
        if(!ok)throw new InvalidOperationException(name);
    }

    static void Main(string[] args)
    {
        var app=Assembly.LoadFrom(Path.GetFullPath(args.Single()));
        var wake=app.GetType("GHelper.Intelligence.WakeTurn",true)!;
        var guard=app.GetType("GHelper.Intelligence.CommandExecutionGuard",true)!;
        const BindingFlags flags=BindingFlags.Static|BindingFlags.Public|BindingFlags.NonPublic;
        var accept=wake.GetMethod("TryAcceptWake",flags)!.CreateDelegate<Detect>();
        var onset=wake.GetMethod("CaptureActivation",flags)!;
        object Arm(int milliseconds)=>guard.GetMethod("Arm",flags)!.Invoke(null,[milliseconds])!;
        void Cancel()=>guard.GetMethod("Invalidate",flags)!.Invoke(null,null);
        bool Valid(object token)=>(bool)guard.GetMethod("IsValid",flags)!.Invoke(null,[token])!;
        long At(object token)=>(long)token.GetType().GetProperty("IssuedTick")!.GetValue(token)!;
        object? Capture(object token,long when)=>onset.Invoke(null,[token,when]);

        long tick=0;
        int cues=0;
        Parallel.For(0,100,_=>{
            if(accept(ref tick,8000))Interlocked.Increment(ref cues);
        });
        Check(cues==1 && !accept(ref tick,9199) && accept(ref tick,9200),"duplicate detection");
        Console.WriteLine("PASS simultaneous detections permit one cue; debounce boundary 1200 ms");

        var seg=new SpeechSegmenter(endSilenceMs:400);
        float[] voice=Enumerable.Range(0,400).Select(i=>(float)(.12*Math.Sin(2*Math.PI*i/40))).ToArray();
        float[] quiet=new float[400];
        int captured=0,started=0;
        object active=Arm(30000);
        seg.SpeechStarted+=()=>{
            started++;
            active=Capture(active,Environment.TickCount64)??throw new Exception("onset unexpectedly rejected");
        };
        seg.SpeechCaptured+=samples=>{
            Check(Valid(active) && samples.Length>=400*24,"invalid follow-up");
            captured++;
        };
        void Push(float[] frame,int n){for(int j=0;j<n;j++)seg.Process(frame);}
        for(int i=0;i<64;i++){
            tick=0;
            long now=10000+i*800;
            Check(accept(ref tick,now) && !accept(ref tick,now+25),"fresh wake after a quick reply");
            active=Arm(i%2==0?30000:120000);
            object original=active;
            seg.Reset();
            seg.SeedPreRoll([voice]);
            Push(voice,3);
            Push(quiet,36);
            Check(ReferenceEquals(active,original) && captured==i,"noise shortened the listening window");
            Push(voice,28);
            Push(quiet,30);
            Check(captured==i+1 && started==(i+1)*2,"false start swallowed follow-up");
            Cancel();
            Check(Capture(active,At(active)+100)==null,"interrupted activation revived");
        }
        Console.WriteLine("PASS 64 repeated wake, short false start, valid follow-up and cancellation cycles");
        var shortWindow=Arm(5000);
        var extended=Capture(shortWindow,At(shortWindow)+20);
        Check(extended!=null && Valid(extended) && !Valid(shortWindow),"short activation not advanced atomically");
        var superseded=Arm(30000);
        var next=Arm(30000);
        Check(Capture(superseded,At(superseded)+100)==null && Valid(next),"newer wake lost");
        var expired=Arm(1);
        Thread.Sleep(15);
        Check(Capture(expired,At(expired)+20)==null,"expired activation revived");
        Cancel();
        Console.WriteLine("PASS short window extension, supersession and expired activation rejection");
    }
}
