using GHelper;
using System.Diagnostics;
class Test {
    [STAThread] static int Main(){
        using var loop=new ApplicationContext();
        using var pump=new Control();
        pump.CreateControl();
        int code=1;
        pump.BeginInvoke(async ()=>{
            try{
                await Run(pump);
                code=0;
            }catch(Exception e){Console.Error.WriteLine(e);}
            finally{loop.ExitThread();}
        });
        Application.Run(loop);return code;
    }
    static async Task Run(Control pump){
        var queue=new WakeWork();
        long worst=0;
        var clock=Stopwatch.StartNew();
        pump.BeginInvoke(()=>worst=clock.ElapsedMilliseconds);
        Thread.Sleep(350);
        await Task.Delay(80);
        Console.WriteLine($"Synchronous baseline posted callback {worst} ms for a simulated 350 ms delay");
        if(worst<300)throw new Exception("Invalid baseline");
        worst=0;
        for(int n=0;n<5;n++){
            using var release=new ManualResetEventSlim();
            var started=new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
            int writes=0;
            var blocked=queue.Submit(()=>{
                started.SetResult();
                if(!release.Wait(3000))throw new TimeoutException("UI stalled");
            });
            await started.Task.WaitAsync(TimeSpan.FromSeconds(2));
            for(int i=0;i<200;i++)
                if(queue.Submit(()=>writes++)!=blocked)throw new Exception("Overlapping workers");
            queue.CancelPending();
            var latest=queue.Submit(()=>writes+=10);
            var ack=new TaskCompletionSource<long>(TaskCreationOptions.RunContinuationsAsynchronously);
            clock.Restart();
            pump.BeginInvoke(()=>ack.SetResult(clock.ElapsedMilliseconds));
            long latency=await ack.Task.WaitAsync(TimeSpan.FromMilliseconds(300));
            worst=Math.Max(worst,latency);
            await Task.Delay(350);
            if(blocked.IsCompleted || writes!=0)throw new Exception("Stale work ran");
            release.Set();
            await latest.WaitAsync(TimeSpan.FromSeconds(1));
            if(writes!=10)throw new Exception("Lost latest wake");
        }
        Console.WriteLine($"PASS worst posted UI callback {worst} ms across 5 blocked workers, 1000 superseded refreshes");
        try{await queue.Submit(()=>throw new IOException());throw new Exception("Lost error");}catch(InvalidOperationException){}
        int recovered=0;await queue.Submit(()=>recovered++);
        if(recovered!=1)throw new Exception("Stuck after failure");
        Console.WriteLine("PASS worker restarts after simulated driver failure");
    }
}
