using System.Diagnostics;
using GHelper.Helpers;

if (args.Length == 2)
{
    using var other = new TrayInstance(args[0]);
    bool restart = args[1] == "restart";
    return other.Acquire(args[1], restart) == restart ? 0 : 1;
}

if (TrayRecovery.Next(0,0,1000,false) != 0 || TrayRecovery.Next(1,0,1000,true) != 0 ||
    TrayRecovery.Next(-1,0,1000,false) != 1 || TrayRecovery.Next(1,1,1000,false) != 2 ||
    TrayRecovery.Next(1,2,119999,false) != 0 || TrayRecovery.Next(1,2,120000,false) != 1)
    throw new Exception("Recovery backoff, maintenance or normal exit failed");
Console.WriteLine("PASS normal exit, shutdown, retry cap and stable reset");
string name = @"Local\WinXotic.TrayTest." + Guid.NewGuid().ToString("N");
Process Start(string action) => Process.Start(new ProcessStartInfo(Environment.ProcessPath!)
    { UseShellExecute = false, ArgumentList = { name, action } })!;
void Check(Process child)
{
    using (child)
        if (!child.WaitForExit(15000) || child.ExitCode != 0) throw new Exception("Unexpected ownership");
}
using var received = new AutoResetEvent(false);
int hud = 0, console = 0;
Process restartChild;
using (var primary = new TrayInstance(name))
{
    if (!primary.Acquire("startup", false)) throw new Exception("Missing owner");
    Check(Start("hud"));
    primary.Listen(new SynchronizationContext(),
        () => { Interlocked.Increment(ref hud); received.Set(); },
        () => { Interlocked.Increment(ref console); received.Set(); });
    if (!received.WaitOne(3000)) throw new Exception("Early request lost");
    for (int i = 0; i < 10; i++)
    {
        Check(Start("startup"));
        if (received.WaitOne(50)) throw new Exception("Background startup opened UI");
        Check(Start("console"));
        if (!received.WaitOne(3000)) throw new Exception("No console");
        Check(Start("hud"));
        if (!received.WaitOne(3000)) throw new Exception("No HUD");
    }
    if (hud != 11 || console != 10) throw new Exception("Duplicate activation");
    restartChild = Start("restart");
    if (restartChild.WaitForExit(300)) throw new Exception("Restart bypassed owner");
}
Check(restartChild);
Console.WriteLine("PASS 32 child launches, 11 HUD and 10 console requests, background duplicates and restart");
return 0;
