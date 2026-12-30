using System.Diagnostics;
using System.Reflection;
using NAudio.CoreAudioApi;
using GHelper;

internal static class Program
{
    // Separate process so the actual mixer scanner does not ignore its own PID.
    static void SilentClient()
    {
        using var devices=new MMDeviceEnumerator();
        using var d=devices.GetDefaultAudioEndpoint(DataFlow.Render,Role.Multimedia);
        using var c=d.AudioClient;
        c.Initialize(AudioClientShareMode.Shared,AudioClientStreamFlags.NoPersist,1000000,0,c.MixFormat,Guid.NewGuid());
        var render=c.AudioRenderClient;
        int frames=c.BufferSize;
        render.GetBuffer(frames);
        render.ReleaseBuffer(frames,AudioClientBufferFlags.Silent);
        c.Start();
        try{Thread.Sleep(100);}finally{c.Stop();}
    }

    [STAThread]
    static int Main(string[] args)
    {
        if(args is ["--silent"]){
            Task.WhenAll(Enumerable.Range(0,4).Select(_=>MixerWorker.Run(()=>{
                for(int n=0;n<25;n++)SilentClient();
            }))).GetAwaiter().GetResult();
            return 0;
        }
        var asm=Assembly.LoadFrom(Path.GetFullPath(args[0]));
        var method=asm.GetType("GHelper.SettingsForm",true)!.GetMethod("ActiveMixSessions",BindingFlags.NonPublic|BindingFlags.Static)!;
        Task<HashSet<string>> Scan()=>MixerWorker.Run(()=>(HashSet<string>)method.Invoke(null,[null])!);
        int result=1;
        using var timer=new System.Windows.Forms.Timer{Interval=20};
        long last=0,gap=0;
        timer.Tick+=(_,_)=>{long now=Environment.TickCount64;gap=Math.Max(gap,now-last);last=now;};
        using var form=new Form{Opacity=0,ShowInTaskbar=false};
        form.Shown+=async (_,_)=>{
            try{
                await Scan();
                long before=GC.GetTotalMemory(true);
                using var child=Process.Start(new ProcessStartInfo(Environment.ProcessPath!,"--silent"){UseShellExecute=false,CreateNoWindow=true})!;
                last=Environment.TickCount64;timer.Start();
                int scans=0,seen=0;
                bool Own(string key)=>key.Contains("MixerSessions",StringComparison.OrdinalIgnoreCase);
                while(!child.HasExited){
                    var ids=await Scan();
                    scans++;seen=Math.Max(seen,ids.Count(Own));
                    await Task.Delay(20);
                }
                timer.Stop();
                await Task.Delay(500);
                var after=await Scan();
                long delta=GC.GetTotalMemory(true)-before;
                Console.WriteLine($"exit={child.ExitCode} scans={scans} peak active={seen} remaining={after.Count(Own)} max UI heartbeat gap={gap}ms retained delta={delta}B");
                if(child.ExitCode!=0 || seen<1 || after.Any(Own) || gap>500 || gap==0 || delta>4*1024*1024)
                    throw new Exception("Session lifecycle check failed");
                Console.WriteLine("PASS 100 silent Windows sessions, four concurrent workers and STA heartbeat");
                result=0;
            }catch(Exception ex){Console.Error.WriteLine(ex);}
            finally{form.Close();}
        };
        Application.Run(form);
        return result;
    }
}
