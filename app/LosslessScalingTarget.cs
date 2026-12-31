using System.Diagnostics;
using System.Runtime.InteropServices;

namespace GHelper;

// Snapshot only the window that was foreground immediately before opening the HUD.
// Revalidate the handle, process and creation time after focus changes.
internal readonly record struct LosslessScalingTarget(nint Window, int Pid, long Started, string Executable)
{
    [DllImport("user32.dll")] private static extern nint GetForegroundWindow();
    [DllImport("user32.dll")] private static extern uint GetWindowThreadProcessId(nint handle, out uint pid);
    [DllImport("user32.dll")] private static extern bool IsWindowVisible(nint handle);
    [DllImport("user32.dll")] private static extern bool IsIconic(nint handle);
    [DllImport("user32.dll")] private static extern bool SetForegroundWindow(nint handle);
    [DllImport("user32.dll")] private static extern short GetAsyncKeyState(int key);

    internal static LosslessScalingTarget? Capture() => Capture(GetForegroundWindow, Inspect);

    internal static LosslessScalingTarget? Capture(Func<nint> foreground, Func<nint,LosslessScalingTarget?> inspect)
    {
        // Reading process identity may take long enough for another window to take focus.
        var window = foreground();
        return window != 0 && inspect(window) is { } target && target.Window == window && foreground() == window
            ? target : null;
    }

    // Owned by the HUD UI thread. A fresh ticket distinguishes reopening over the
    // same game from the original activation, even when the HWND and PID match.
    internal sealed class HudSession
    {
        internal sealed record Ticket(LosslessScalingTarget Target);
        internal Ticket? Pending { get; private set; }
        private Ticket? active;

        internal void Open(LosslessScalingTarget? target)
        {
            active = null;
            Pending = target is { } game ? new Ticket(game) : null;
        }

        internal void LostFocus() => Pending = null;

        internal bool Begin(Ticket ticket)
        {
            if (!ReferenceEquals(Pending, ticket)) return false;
            // Hide() raises Deactivate. Only an already accepted request may survive it.
            Pending = null;
            active = ticket;
            return true;
        }

        internal bool Sending(Ticket ticket) => ReferenceEquals(active, ticket);
        internal void Finish() => active = null;
    }


    internal static LosslessScalingTarget? Inspect(nint handle) => Inspect(handle,false);
    private static LosslessScalingTarget? Inspect(nint handle,bool preview)
    {
        if (handle == 0 || !IsWindowVisible(handle) || (!preview && IsIconic(handle)) ||
            GetWindowThreadProcessId(handle, out uint pid) == 0 || pid == Environment.ProcessId) return null;
        try
        {
            using var process = Process.GetProcessById((int)pid);
            if (process.HasExited || process.MainModule?.FileName is not { } exe ||
                process.ProcessName.ToUpperInvariant() is "EXPLORER" or "SHELLEXPERIENCEHOST" or "SEARCHHOST"
                    or "STARTMENUEXPERIENCEHOST" or "LOSSLESSSCALING" or "SEARCHAPP" or "SEARCHUXHOST"
                    or "LOCKAPP" or "TEXTINPUTHOST" or "SCREENCLIPPINGHOST" or "WIDGETS" or "WIDGETSERVICE") return null;
            return new(handle, (int)pid, process.StartTime.ToFileTimeUtc(), exe);
        }
        catch (Exception ex) when (ex is ArgumentException or InvalidOperationException or System.ComponentModel.Win32Exception)
        { return null; }
    }

    internal bool IsCurrent => Inspect(Window) == this;
    internal bool IsPreviewCurrent => Inspect(Window,true) == this;
    internal bool RestoreFocus(nint hud, Func<bool> allowed) =>
        RestoreFocus(hud, allowed, Inspect, GetForegroundWindow, SetForegroundWindow);

    internal bool RestoreFocus(nint hud, Func<bool> allowed, Func<nint,LosslessScalingTarget?> inspect,
        Func<nint> foreground, Func<nint,bool> focus)
    {
        if (!allowed() || inspect(Window) != this || !allowed()) return false;
        var front = foreground();
        if (front == Window) return true;
        // Never pull the game over another app selected during the handoff.
        return (front == 0 || front == hud) && focus(Window);
    }

    internal bool Eligible(bool tracked, bool listed, Func<string,bool> exists)
    {
        if (Pid <= 0 || Pid == Environment.ProcessId || Window == 0 || !Path.IsPathFullyQualified(Executable)) return false;
        string stem = Path.GetFileNameWithoutExtension(Executable);
        string name = stem.ToLowerInvariant();
        if (name.StartsWith("winxotic") || name.Contains("launcher") || name.Contains("crashreport") ||
            name is "g-helper" or "losslessscaling" or "explorer" or "steam" or "steamwebhelper" or "discord"
                or "chrome" or "msedge" or "firefox" or "applicationframehost" or "gamebar" or "cmd" or "powershell" or "pwsh") return false;
        if (tracked || listed) return true;
        string dir = Path.GetDirectoryName(Executable)!;
        // Require a game-specific layout. Fullscreen video or GPU usage alone is insufficient.
        return (name.EndsWith("-win64-shipping") && dir.EndsWith(@"\Binaries\Win64",StringComparison.OrdinalIgnoreCase)) ||
            (name.EndsWith("-game") && (exists(Path.Combine(dir,"steam_api64.dll")) ||
                dir.Contains(@"\steamapps\common\",StringComparison.OrdinalIgnoreCase) ||
                dir.Contains(@"\XboxGames\",StringComparison.OrdinalIgnoreCase))) ||
            (exists(Path.Combine(dir,"UnityPlayer.dll")) && exists(Path.Combine(dir,stem+"_Data","globalgamemanagers")));
    }

    internal bool MatchesGame(string? tracking, string? direct) =>
        string.Equals(Executable, string.IsNullOrWhiteSpace(tracking) ? direct : tracking, StringComparison.OrdinalIgnoreCase);

    internal readonly record struct Tool(int Pid, long Started, int Session);

    internal static Tool? UniqueTool(IEnumerable<Tool> tools, int session)
    {
        Tool? selected = null;
        foreach (var tool in tools)
        {
            if (tool.Session != session) continue;
            if (selected.HasValue) return null;
            selected = tool;
        }
        return selected;
    }

    internal static bool ToolRunning() => CaptureTool() != null;

    internal static Tool? CaptureTool()
    {
        using var self = Process.GetCurrentProcess();
        var instances = Process.GetProcessesByName("LosslessScaling");
        try
        {
            int session = self.SessionId;
            return UniqueTool(instances.Where(p => p.SessionId == session && !p.HasExited)
                .Select(p => new Tool(p.Id, p.StartTime.ToFileTimeUtc(), session)), session);
        }
        catch (Exception ex) when (ex is InvalidOperationException or System.ComponentModel.Win32Exception)
        { return null; }
        finally { foreach (var p in instances) p.Dispose(); }
    }

    internal static bool KeysReleased(LosslessScalingHotkey.Chord chord)
    {
        foreach (var key in new[] { Keys.ControlKey, Keys.Menu, Keys.ShiftKey, Keys.LWin, Keys.RWin, chord.Key })
            if ((GetAsyncKeyState((int)key) & 0x8000) != 0) return false;
        return true;
    }

    internal static async Task<bool> WaitForTargetAsync(LosslessScalingTarget target,
        Func<LosslessScalingTarget?> foreground, Func<bool> allowed, Action send, Func<bool>? released = null)
    {
        // Two successive observations avoid dispatching into the HUD hide animation.
        bool ready = false;
        for (int attempt = 0; attempt < 12; attempt++)
        {
            await Task.Delay(30);
            if (!allowed()) return false;
            var observed = foreground();
            if (observed != null && observed != target) return false;
            if (released != null && !released()) { ready = false; continue; }
            if (ready && observed == target)
            {
                if (!allowed() || foreground() != target || released?.Invoke() == false) return false;
                send();
                return true;
            }
            ready = observed == target;
        }
        return false;
    }
}
