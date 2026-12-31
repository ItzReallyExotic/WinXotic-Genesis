using System.Diagnostics;
using GHelper.Helpers;

if (args is ["--watch-tray", ..]) {
    try { TrayRecovery.Watch(args, Console.WriteLine); return 0; }
    catch (Exception ex) { File.WriteAllText(Path.Combine(AppContext.BaseDirectory, "test-watch-error.txt"), ex.ToString()); return 1; }
}
if (args is ["--recovered", "1"])
{
    using var ready = EventWaitHandle.OpenExisting(Environment.GetEnvironmentVariable("WX_TEST_SIGNAL")!);
    if (Environment.GetEnvironmentVariable("WINXOTIC_RECOVER_PULSE") != "1") return 3;
    ready.Set();
    return 0;
}
if (args is ["--test-crash"])
{
    TrayRecovery.Arm(0);
    TrayRecovery.PulseActive(true);
    TrayRecovery.Heartbeat();
    Thread.Sleep(2500);
    return 17;
}
if (args.Length == 2)
{
    using var other = new TrayInstance(args[0]);
    bool restart = args[1] == "restart";
    return other.Acquire(args[1], restart) == restart ? 0 : 1;
}

if (TrayRecovery.Stalled(5) || !TrayRecovery.Stalled(6)) throw new Exception("Stall threshold");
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
using (var signal = new EventWaitHandle(false, EventResetMode.ManualReset, name + ".Recovered"))
{
    var crash = new ProcessStartInfo(Environment.ProcessPath!) { UseShellExecute = false, ArgumentList = { "--test-crash" } };
    crash.Environment["WX_TEST_SIGNAL"] = name + ".Recovered";
    using var victim = Process.Start(crash)!;
    if (!victim.WaitForExit(12000) || victim.ExitCode != 17 || !signal.WaitOne(12000))
        throw new Exception("Real tray process recovery failed");
    Console.WriteLine("PASS real helper relaunch with Pulse flag on nonzero process exit");
}
if(MixerLaunchGuard.Forward(name,true))throw new Exception("Missing owner blocked standalone");
using(var legacy=new Mutex(true,name))
using(var hudSignal=new EventWaitHandle(false,EventResetMode.AutoReset,name+".Hud")){
    if(!MixerLaunchGuard.Forward(name,true) || hudSignal.WaitOne(0))throw new Exception("Sign-in opened legacy HUD");
    if(!MixerLaunchGuard.Forward(name,false) || !hudSignal.WaitOne(100))throw new Exception("Legacy activation lost");
}
using var received = new AutoResetEvent(false);
int hud = 0, console = 0, mixer=0;
Process restartChild;
using (var primary = new TrayInstance(name))
{
    if (!primary.Acquire("startup", false)) throw new Exception("Missing owner");
    Check(Start("hud"));
    primary.Listen(new SynchronizationContext(),
        () => { Interlocked.Increment(ref hud); received.Set(); },
        () => { Interlocked.Increment(ref console); received.Set(); },
        () => { Interlocked.Increment(ref mixer); received.Set(); });
    if (!received.WaitOne(3000)) throw new Exception("Early request lost");
    if(!MixerLaunchGuard.Forward(name,true) || received.WaitOne(150))throw new Exception("Hidden duplicate opened UI");
    if(!MixerLaunchGuard.Forward(name,false) || !received.WaitOne(3000) || mixer!=1)throw new Exception("Mixer activation lost");
    Console.WriteLine("PASS standalone when absent, hidden suppression, legacy fallback, dedicated integrated mixer activation");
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
