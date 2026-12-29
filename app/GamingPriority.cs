using GHelper.Intelligence;
using GHelper.Library;
using System.Diagnostics;
using System.Runtime.InteropServices;

namespace GHelper;

internal sealed class GamingPriority : IDisposable
{
    [DllImport("shell32.dll")] private static extern int SHQueryUserNotificationState(out int state);
    [DllImport("user32.dll")] private static extern IntPtr GetForegroundWindow();
    [DllImport("user32.dll")] private static extern uint GetWindowThreadProcessId(IntPtr window, out int process);
    internal static readonly (string Name,string Label)[] Optional = [
        ("PhoneExperienceHost","Phone Link"), ("Spotify","Spotify"), ("ms-teams","Teams"), ("Discord","Discord")];

    private readonly CancellationTokenSource stop = new();
    private Process? external;
    private long lastFullscreen;
    private bool active, sent;
    internal GamingPriority() => _ = Task.Run(Run);

    private bool Detect()
    {
        if (external != null)
        {
            if (!external.HasExited) return true;
            external.Dispose();
            external = null;
        }
        if (ExoticSaveSync.DuringGame || QuickResumeSession.Current != null || MediaDependencies.Gameplay) return true;
        GetWindowThreadProcessId(GetForegroundWindow(), out int pid);
        long now = Environment.TickCount64;
        if (pid > 0 && pid != Environment.ProcessId)
        {
            using var process = Process.GetProcessById(pid);
            string name = process.ProcessName;
            if (name.EndsWith("-game", StringComparison.OrdinalIgnoreCase) ||
                name.EndsWith("-Win64-Shipping", StringComparison.OrdinalIgnoreCase))
            {
                external = Process.GetProcessById(pid);
                return true;
            }
            if (SHQueryUserNotificationState(out int state) == 0 && state == 3)
                lastFullscreen = now;
        }
        return lastFullscreen != 0 && now - lastFullscreen < 20000;
    }

    // Never force termination, close the foreground app or dismiss a prompt.
    private static void CloseOptionalApps()
    {
        using var self = Process.GetCurrentProcess();
        foreach (var (name, _) in Optional)
        {
            if (!AppConfig.Is("game_close_" + name)) continue;
            foreach (var app in Process.GetProcessesByName(name))
            {
                using (app)
                try
                {
                    GetWindowThreadProcessId(GetForegroundWindow(), out int front);
                    if (app.Id != front && app.SessionId == self.SessionId && app.MainWindowHandle != IntPtr.Zero)
                        app.CloseMainWindow();
                }
                catch (Exception ex) { Logger.WriteLine("Companion close skipped: " + ex.GetType().Name); }
            }
        }
    }

    private async Task Run()
    {
        var token = stop.Token;
        try
        {
            while (!token.IsCancellationRequested)
            {
                try
                {
                    BackgroundActivity.DetectedGame = Detect();
                    bool enabled = AppConfig.IsNotFalse("exotic_gaming_priority") && BackgroundActivity.Gameplay;
                    if (enabled != active)
                    {
                        active = enabled;
                        Logger.WriteLine($"Gaming priority active={active}");
                        if (active) CloseOptionalApps();
                    }
                    bool pause = enabled && IntelligenceSettings.SuspendDuringGame;
                    if (AxiomBridge.RemoteActive && (pause || sent))
                    {
                        if (AxiomBridge.Send("gaming_priority", flag: pause, timeoutMs: 1500)) sent = pause;
                    }
                }
                catch (Exception ex) { Logger.WriteLine("Gaming priority: " + ex.GetType().Name); }
                await Task.Delay(5000, token).ConfigureAwait(false);
            }
        }
        catch (OperationCanceledException) when (token.IsCancellationRequested) { }
        finally { external?.Dispose(); stop.Dispose(); }
    }

    public void Dispose() => stop.Cancel();
}
