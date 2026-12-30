using System.Diagnostics;

namespace GHelper;

internal enum PowerChoice { Sleep, Hibernate, Restart, Shutdown }

internal static class DirectPower
{
    private static int pending;
    private static long last;
    internal static async Task Run(PowerChoice choice)
    {
        if (Interlocked.Exchange(ref pending,1) != 0) return;
        try
        {
            if (last != 0 && Environment.TickCount64 - last < 1500) return;
            await Dispatch(choice,Library.QuickResumeSession.PrepareSleepAsync,
                state=>Application.SetSuspendState(state,false,false), Library.QuickResumeSession.ResumeAfterSleep,
                args=>{
                    using var child=Process.Start(new ProcessStartInfo(Path.Combine(Environment.SystemDirectory,"shutdown.exe"),args)
                        { UseShellExecute=false, CreateNoWindow=true }) ?? throw new IOException("Power command unavailable");
                });
        }
        finally { last=Environment.TickCount64; Volatile.Write(ref pending,0); }
    }

    internal static async Task Dispatch(PowerChoice choice, Func<Task> prepare, Func<PowerState,bool> suspend,
        Action resume, Action<string> shutdown)
    {
        if (choice is PowerChoice.Restart or PowerChoice.Shutdown)
        {
            shutdown(choice == PowerChoice.Restart ? "/r /t 0" : "/s /t 0");
            return;
        }
        if (choice is not (PowerChoice.Sleep or PowerChoice.Hibernate)) throw new ArgumentOutOfRangeException(nameof(choice));
        await prepare();
        bool accepted=false;
        try { accepted=suspend(choice==PowerChoice.Sleep ? PowerState.Suspend : PowerState.Hibernate); }
        finally { if(!accepted) resume(); }
        if (!accepted) throw new IOException("Windows declined the power request.");
    }
}