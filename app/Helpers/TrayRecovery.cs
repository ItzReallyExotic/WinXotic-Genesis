using System.Diagnostics;
using System.Runtime.InteropServices;

namespace GHelper.Helpers;

// The helper waits on a single OS process handle. No polling, startup task or service.
internal static class TrayRecovery
{
    [DllImport("user32.dll")] private static extern int GetSystemMetrics(int index);
    private const string Setup = @"Local\WinXotic.Genesis.Maintenance";
    private const int MaxRetries = 2;

    internal static int Next(int code, int attempts, long elapsedMs, bool stopping)
    {
        if (code == 0 || stopping || attempts < 0 || attempts > MaxRetries) return 0;
        if (elapsedMs >= 120_000) attempts = 0;
        return attempts < MaxRetries ? attempts + 1 : 0;
    }

    private static ProcessStartInfo Launch(string action) => new(Environment.ProcessPath!)
    {
        UseShellExecute = false, CreateNoWindow = true,
        WorkingDirectory = AppContext.BaseDirectory, ArgumentList = { action }
    };

    internal static void Arm(int attempts)
    {
        using var current = Process.GetCurrentProcess();
        var info = Launch("--watch-tray");
        info.ArgumentList.Add(current.Id.ToString());
        info.ArgumentList.Add(current.StartTime.ToFileTimeUtc().ToString());
        info.ArgumentList.Add(attempts.ToString());
        using var helper = Process.Start(info);
    }

    private static bool Stopping()
    {
        if (GetSystemMetrics(0x2000) != 0) return true;
        if (!Mutex.TryOpenExisting(Setup, out var mutex)) return false;
        mutex.Dispose();
        return true;
    }

    internal static void Watch(string[] args, Action<string> log)
    {
        if (args.Length != 4 || !int.TryParse(args[1], out int id) ||
            !long.TryParse(args[2], out long started) || !int.TryParse(args[3], out int attempts)) return;
        using var self = Process.GetCurrentProcess();
        using var tray = Process.GetProcessById(id);
        if (id == self.Id || tray.SessionId != self.SessionId || tray.StartTime.ToFileTimeUtc() != started ||
            !string.Equals(tray.MainModule?.FileName, Environment.ProcessPath, StringComparison.OrdinalIgnoreCase)) return;
        // GetProcessById has no persistent handle. Retain it across the wait so
        // ExitCode stays readable after Windows removes the process from its PID table.
        _ = tray.SafeHandle;
        var timer = Stopwatch.StartNew();
        tray.WaitForExit();
        if (tray.ExitCode == 0) return;
        int next = Next(tray.ExitCode, attempts, timer.ElapsedMilliseconds, Stopping());
        try { log($"Tray exited 0x{tray.ExitCode:X8}. Recovery attempt {next} (0 means stopped)."); } catch { }
        if (next == 0) return;
        Thread.Sleep(next * 1500);
        if (Stopping() || !File.Exists(Environment.ProcessPath)) return;
        var info = Launch("--recovered");
        info.ArgumentList.Add(next.ToString());
        using var replacement = Process.Start(info);
    }
}