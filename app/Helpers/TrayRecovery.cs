using System.Diagnostics;
using System.Runtime.InteropServices;

namespace GHelper.Helpers;

// Only the tray owner arms recovery. The helper waits on its process and UI heartbeat.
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

    [DllImport("user32.dll")] private static extern short GetAsyncKeyState(int key);
    [DllImport("user32.dll", CharSet = CharSet.Unicode)] private static extern int MessageBox(IntPtr hwnd, string text, string title, uint flags);
    private static EventWaitHandle? beat, pulse;
    private static string Signal(int id, long started) => $@"Local\WinXotic.UI.{id}.{started}";
    internal static void Heartbeat() => beat?.Set();
    internal static void PulseActive(bool enabled)
    {
        if (enabled) pulse?.Set(); else pulse?.Reset();
    }
    internal static bool Stalled(int missed) => missed >= 6;
    private static bool RescueHeld() => GetAsyncKeyState(0x11) < 0 && GetAsyncKeyState(0x12) < 0 &&
        GetAsyncKeyState(0x10) < 0 && GetAsyncKeyState(0x7B) < 0;

    internal static void Arm(int attempts)
    {
        using var current = Process.GetCurrentProcess();
        string name = Signal(current.Id, current.StartTime.ToFileTimeUtc());
        beat = new EventWaitHandle(false, EventResetMode.AutoReset, name);
        pulse = new EventWaitHandle(false, EventResetMode.ManualReset, name + ".Pulse");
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
        string name = Signal(id, started);
        using var heartbeat = EventWaitHandle.OpenExisting(name);
        using var adaptive = EventWaitHandle.OpenExisting(name + ".Pulse");
        int missed = 0;
        bool armed = false;
        while (!tray.WaitForExit(Stalled(missed) ? 500 : 5000))
        {
            if (heartbeat.WaitOne(0)) { missed = 0; armed = false; continue; }
            if (++missed == 6)
            {
                try { log("UI heartbeat overdue. Hold Ctrl+Alt+Shift+F12 to request tray recovery."); } catch { }
            }
            if (!Stalled(missed) || Stopping()) continue;
            if (!RescueHeld()) { armed = true; continue; }
            if (!armed) continue;
            armed = false;
            if (MessageBox(IntPtr.Zero, "WinXotic has stopped responding. Restart only its tray and controls? Unsaved edits may be lost.",
                "WinXotic recovery", 0x00040134) == 6 && !heartbeat.WaitOne(0) && !tray.HasExited && !Stopping())
                tray.Kill();
        }
        if (tray.ExitCode == 0) return;
        int next = Next(tray.ExitCode, attempts, timer.ElapsedMilliseconds, Stopping());
        try { log($"Tray exited 0x{tray.ExitCode:X8}. Recovery attempt {next} (0 means stopped)."); } catch { }
        if (next == 0) return;
        Thread.Sleep(next * 1500);
        if (Stopping() || !File.Exists(Environment.ProcessPath)) return;
        var info = Launch("--recovered");
        info.ArgumentList.Add(next.ToString());
        if (adaptive.WaitOne(0)) info.Environment["WINXOTIC_RECOVER_PULSE"] = "1";
        using var replacement = Process.Start(info);
    }
}