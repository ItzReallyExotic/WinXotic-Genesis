using System.Diagnostics;
using System.Runtime.InteropServices.WindowsRuntime;
using GHelper;
using GHelper.UI;

internal static class SyntheticIsolation
{
    private static void Check(bool ok,string name)
    {
        if(!ok)throw new InvalidOperationException(name);
        Console.WriteLine("PASS "+name);
    }

    internal static async Task Run()
    {
        // No HWND, capture session, real audio or app assembly is created.
        static async Task Rejected(WindowRecorder recorder,string name)
        {
            try{await recorder.RecordAsync("");}
            catch(InvalidOperationException ex) when(ex.Message=="Game capture unavailable"){
                Check(true,name);
                return;
            }
            throw new InvalidOperationException(name);
        }
        var stopped=new WindowRecorder(1,()=>true);
        stopped.Stop();
        await Rejected(stopped,"stop before launch blocks all sources");
        await Rejected(new WindowRecorder(1,()=>true,100001){OwnsWindow=(_,_)=>false},"mismatched audio owner rejected");
        bool game=false;
        var changed=new WindowRecorder(1,()=>game);
        await Rejected(changed,"lost Game assignment rejected");
        game=true;
        await Rejected(changed,"cannot revive an invalidated recording");
        await Rejected(new WindowRecorder(1,()=>throw new IOException()),"validation exception fails closed");
        using var tap=await GameRecorderAudio.TryOpenAsync(100001,()=>Volatile.Read(ref game))
            ?? throw new InvalidOperationException("synthetic tap unavailable");
        var clock=new Stopwatch();
        var silent=await tap.NextAsync(clock,()=>false);
        Check(silent!.Buffer.ToArray().All(b=>b==0),"silent before video starts");
        clock.Start();
        var samples=await tap.NextAsync(clock,()=>false);
        for(int i=0;i<50 && samples!.Buffer.ToArray().All(b=>b==0);i++)
            samples=await tap.NextAsync(clock,()=>false);
        Check(samples!.Buffer.ToArray().Any(b=>b!=0),"generated stereo PCM");
        Volatile.Write(ref game,false);
        var blocked=await tap.NextAsync(clock,()=>false);
        Check(blocked!.Buffer.ToArray().All(b=>b==0) && !tap.Active,"route loss flushes next audio block");
        Check(await tap.NextAsync(clock,()=>true)==null,"stopped request signals end of stream");
        using var second=await GameRecorderAudio.TryOpenAsync(100001,()=>true)
            ?? throw new InvalidOperationException("second synthetic tap unavailable");
        MixerTrees.Child=true;
        Check(SpinWait.SpinUntil(()=>!second.Active,2000),"new process child disables tap");
        Parallel.For(0,50,_=>{tap.Dispose();second.Dispose();});
        Check(AppTap.Disposals==2,"each synthetic client disposed once under concurrent shutdown");
    }
}
