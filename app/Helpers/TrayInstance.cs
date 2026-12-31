namespace GHelper.Helpers;

// One tray per interactive user session. Agents and short-lived helpers bypass
// this gate. Auto-reset events retain launch intent while the UI initializes.
internal sealed class TrayInstance : IDisposable
{
    private readonly EventWaitHandle hud;
    private readonly EventWaitHandle console, mixer;
    private readonly Mutex owner;
    private RegisteredWaitHandle? hudWait, consoleWait, mixerWait;
    private bool acquired;
    private volatile bool disposed;

    internal TrayInstance(string name)
    {
        hud = new EventWaitHandle(false, EventResetMode.AutoReset, name + ".Hud");
        console = new EventWaitHandle(false, EventResetMode.AutoReset, name + ".Console");
        mixer = new EventWaitHandle(false, EventResetMode.AutoReset, name + ".Mixer");
        owner = new Mutex(false, name);
    }

    internal bool Acquire(string action, bool restarting)
    {
        try { acquired = owner.WaitOne(restarting ? 10000 : 0); }
        catch (AbandonedMutexException) { acquired = true; }
        if (acquired) return true;
        if (action == "console") console.Set();
        else if (action is "" or "hud") hud.Set();
        return false;
    }

    internal void Listen(SynchronizationContext ui, Action openHud, Action openConsole, Action? openMixer = null)
    {
        RegisteredWaitHandle Register(EventWaitHandle signal, Action open) =>
            ThreadPool.RegisterWaitForSingleObject(signal, (_, _) =>
            {
                if (disposed) return;
                try { ui.Post(_ => { if (!disposed) open(); }, null); }
                catch (InvalidOperationException ex)
                {
                    // WinForms can tear down its dispatch handle before Run returns.
                    System.Diagnostics.Debug.WriteLine($"Tray dispatch stopped: {ex.GetType().Name}");
                }
            }, null, Timeout.Infinite, false);
        hudWait = Register(hud, openHud);
        consoleWait = Register(console, openConsole);
        mixerWait = Register(mixer, openMixer ?? openHud);
    }

    public void Dispose()
    {
        disposed = true;
        hudWait?.Unregister(null);
        consoleWait?.Unregister(null);
        mixerWait?.Unregister(null);
        if (acquired) owner.ReleaseMutex();
        owner.Dispose();
        hud.Dispose();
        console.Dispose();
        mixer.Dispose();
    }
}
