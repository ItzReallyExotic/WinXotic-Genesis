using System.Diagnostics;
using System.Runtime.InteropServices;

namespace GHelper.Library;

// Keep scope to a process WinXotic is already tracking. The short-lived guard
// owns the suspension and resumes on pipe closure, even if WinXotic crashes.
internal sealed class QuickResumeSession : IDisposable
{
    private const string GuardArgument = "--winxotic-quick-resume-guard";
    private static QuickResumeSession? current;
    private readonly Process game;
    private Process? guard;
    internal const string SleepSetting = "scarlett_quick_resume_on_sleep";
    private bool disposed, suspendedForSleep;
    internal int GameId => game.Id;
    internal string? RomIdentity { get; private init; }
    internal static string? Identity(int pid, string? executable) =>
        current is { } active && active.GameId == pid && active.RomIdentity != null ? active.RomIdentity : executable;
    internal bool PauseOnHub { get; set; }
    internal string Title { get; }
    internal bool Suspended => guard is { HasExited: false };
    internal static QuickResumeSession? Current => current;

    private QuickResumeSession(string title, Process game)
    {
        Title = title;
        this.game = game;
    }

    internal static QuickResumeSession Track(string title, Process game, string? rom = null)
    {
        var session = new QuickResumeSession(title, game) { RomIdentity = rom };
        current = session;
        return session;
    }

    internal async Task SuspendAsync(bool forSleep = false)
    {
        if (AppConfig.Is(AppConfig.AntiCheatMode))
            throw new InvalidOperationException("Anti-Cheat Compatibility Mode pauses Quick Resume.");
        if (disposed || game.HasExited) throw new IOException("The tracked game has closed.");
        if (guard != null) return;
        string app = Environment.ProcessPath ?? throw new IOException("WinXotic could not start its game session guard.");
        var start = new ProcessStartInfo(app)
        {
            UseShellExecute = false, CreateNoWindow = true,
            RedirectStandardInput = true, RedirectStandardOutput = true
        };
        start.ArgumentList.Add(GuardArgument);
        start.ArgumentList.Add(game.Id.ToString(System.Globalization.CultureInfo.InvariantCulture));
        start.ArgumentList.Add(game.StartTime.ToUniversalTime().Ticks.ToString(System.Globalization.CultureInfo.InvariantCulture));
        var worker = Process.Start(start) ?? throw new IOException("WinXotic could not start its game session guard.");
        guard = worker;
        suspendedForSleep = forSleep;
        using var deadline = new CancellationTokenSource(forSleep ? TimeSpan.FromMilliseconds(900) : TimeSpan.FromSeconds(5));
        try
        {
            if (await worker.StandardOutput.ReadLineAsync(deadline.Token).ConfigureAwait(false) != "suspended")
                throw new IOException("Windows could not suspend the tracked game.");
        }
        catch (Exception ex)
        {
            if (guard == worker) Resume();
            if (ex is OperationCanceledException) throw new IOException("The game suspension request timed out.", ex);
            if (disposed) return;
            throw;
        }
    }

    internal void Resume()
    {
        var worker = guard;
        guard = null;
        suspendedForSleep = false;
        if (worker == null) return;
        try { worker.StandardInput.Close(); }
        finally { worker.Dispose(); }
    }

    internal static async Task PrepareSleepAsync()
    {
        if (AppConfig.Is(AppConfig.AntiCheatMode) || !AppConfig.Is(SleepSetting) || current is not { } game || game.guard != null) return;
        try { await game.SuspendAsync(forSleep: true).ConfigureAwait(false); }
        catch (Exception ex) when (ex is IOException or InvalidOperationException or System.ComponentModel.Win32Exception)
        {
            Logger.WriteLine("Quick Resume sleep preparation unavailable: " + ex.Message);
        }
    }

    internal static void ResumeAfterSleep()
    {
        if (current is { suspendedForSleep: true } session) session.Resume();
    }
    public void Dispose()
    {
        if (disposed) return;
        disposed = true;
        if (current == this) current = null;
        Resume();
    }

    internal static bool RunGuard(string[] args)
    {
        if (args.Length != 3 || args[0] != GuardArgument) return false;
        if (!int.TryParse(args[1], out int pid) || !long.TryParse(args[2], out long started)) return true;
        try
        {
            using var self = Process.GetCurrentProcess();
            using var target = Process.GetProcessById(pid);
            if (target.SessionId != self.SessionId || target.Id == self.Id ||
                target.StartTime.ToUniversalTime().Ticks != started || target.HasExited) return true;
            // Keep a handle alive while opening the suspend handle so a reused PID cannot be targeted.
            _ = target.SafeHandle;
            const uint SuspendResume = 0x0800, QueryLimitedInformation = 0x1000;
            using var handle = OpenProcess(SuspendResume | QueryLimitedInformation, false, pid);
            if (handle.IsInvalid || target.HasExited || NtSuspendProcess(handle) != 0) return true;
            try
            {
                Console.WriteLine("suspended");
                Console.Out.Flush();
                // EOF is the resume signal. The parent also closes the pipe on normal exit.
                while (Console.In.Read() != -1) { }
            }
            finally { NtResumeProcess(handle); }
        }
        catch (Exception ex) when (ex is ArgumentException or InvalidOperationException or IOException or System.ComponentModel.Win32Exception) { }
        return true;
    }

    [DllImport("kernel32.dll", SetLastError = true)]
    private static extern Microsoft.Win32.SafeHandles.SafeProcessHandle OpenProcess(uint access, bool inherit, int pid);
    [DllImport("ntdll.dll")]
    private static extern int NtSuspendProcess(Microsoft.Win32.SafeHandles.SafeProcessHandle process);
    [DllImport("ntdll.dll")]
    private static extern int NtResumeProcess(Microsoft.Win32.SafeHandles.SafeProcessHandle process);
}
