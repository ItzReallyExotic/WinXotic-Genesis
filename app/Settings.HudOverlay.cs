using System.Diagnostics;
using System.Runtime.InteropServices;
using GHelper.UI;

namespace GHelper;

// HUD foreground tracking and passive (non-activating) overlay behavior.
// Keeps a game in the foreground so Lossless Scaling continues to target the game,
// while the HUD stays usable with controller, touch and mouse input.
public partial class SettingsForm
{
    private const int GwlExStyle = -20;
    private const int WsExNoActivate = 0x08000000;
    private const int WsExToolWindow = 0x00000080;
    private const int SwShowNoActivate = 4;
    private const int WmMouseActivate = 0x0021;
    private const int MaNoActivate = 3;
    private const uint EventSystemForeground = 0x0003;
    private const uint WinEventOutOfContext = 0x0000;
    private const uint WinEventSkipOwnProcess = 0x0002;

    private delegate void HudWinEventDelegate(IntPtr hook, uint eventType, IntPtr hwnd, int idObject,
        int idChild, uint thread, uint time);

    [DllImport("user32.dll", EntryPoint = "GetForegroundWindow")] private static extern IntPtr HudGetForegroundWindow();
    [DllImport("user32.dll", EntryPoint = "GetWindowThreadProcessId")] private static extern uint HudGetWindowThreadProcessId(IntPtr hwnd, out uint processId);
    [DllImport("user32.dll", EntryPoint = "IsWindow")] private static extern bool HudIsWindow(IntPtr hwnd);
    [DllImport("user32.dll", EntryPoint = "IsWindowVisible")] private static extern bool HudIsWindowVisible(IntPtr hwnd);
    [DllImport("user32.dll", EntryPoint = "ShowWindow")] private static extern bool HudShowWindow(IntPtr hwnd, int command);
    [DllImport("user32.dll", EntryPoint = "SetWindowLongW")] private static extern int SetHudWindowLong(IntPtr hwnd, int index, int value);
    [DllImport("user32.dll", EntryPoint = "SetWinEventHook")] private static extern IntPtr HudSetWinEventHook(uint eventMin, uint eventMax, IntPtr module,
        HudWinEventDelegate callback, uint processId, uint threadId, uint flags);
    [DllImport("user32.dll", EntryPoint = "UnhookWinEvent")] private static extern bool HudUnhookWinEvent(IntPtr hook);

    // Shell and desktop processes that must never be treated as a game target.
    private static readonly HashSet<string> ShellProcesses = new(StringComparer.OrdinalIgnoreCase)
    {
        "explorer", "ShellExperienceHost", "StartMenuExperienceHost", "SearchHost", "SearchApp",
        "SearchUxHost", "LockApp", "TextInputHost", "ScreenClippingHost", "Widgets", "WidgetService",
        "LosslessScaling"
    };

    private bool passiveOverlay;
    private int? hudBaseExStyle;
    private IntPtr foregroundHook;
    private HudWinEventDelegate? foregroundHookProc;
    private IntPtr trackedGameWindow;
    private long trackedGameTick;
    private long losslessCheckTick;
    private bool losslessRunning;

    internal bool PassiveOverlay => passiveOverlay;

    protected override bool ShowWithoutActivation => passiveOverlay;

    private void InitializeHudOverlayGuard()
    {
        try
        {
            if (foregroundHook == IntPtr.Zero)
            {
                foregroundHookProc = OnForegroundWinEvent;
                foregroundHook = HudSetWinEventHook(EventSystemForeground, EventSystemForeground, IntPtr.Zero,
                    foregroundHookProc, 0, 0, WinEventOutOfContext | WinEventSkipOwnProcess);
            }
            IntPtr current = HudGetForegroundWindow();
            if (IsExternalGameWindow(current)) RememberExternalForeground(current);
        }
        catch (Exception ex)
        {
            Logger.WriteLine("Foreground tracker unavailable: " + ex.Message);
        }
        Disposed += (_, _) => ReleaseHudOverlayGuard();
    }

    private void ReleaseHudOverlayGuard()
    {
        if (foregroundHook != IntPtr.Zero)
        {
            try { HudUnhookWinEvent(foregroundHook); }
            catch { }
            foregroundHook = IntPtr.Zero;
        }
        foregroundHookProc = null;
    }

    private void OnForegroundWinEvent(IntPtr hook, uint eventType, IntPtr hwnd, int idObject, int idChild,
        uint thread, uint time) => RememberExternalForeground(hwnd);

    private void RememberExternalForeground(IntPtr hwnd)
    {
        if (!IsExternalGameWindow(hwnd)) return;
        trackedGameWindow = hwnd;
        trackedGameTick = Environment.TickCount64;
    }

    private static string ProcessNameOf(uint pid)
    {
        try
        {
            using var process = Process.GetProcessById((int)pid);
            return process.ProcessName;
        }
        catch
        {
            return "";
        }
    }

    private static bool IsExternalGameWindow(IntPtr hwnd)
    {
        if (hwnd == IntPtr.Zero || !HudIsWindow(hwnd) || !HudIsWindowVisible(hwnd)) return false;
        HudGetWindowThreadProcessId(hwnd, out uint pid);
        if (pid == 0 || pid == (uint)Environment.ProcessId) return false;
        string name = ProcessNameOf(pid);
        return name.Length > 0 && !ShellProcesses.Contains(name);
    }

    internal bool ShouldOpenHudPassive()
    {
        if (IsExternalGameWindow(HudGetForegroundWindow())) return true;
        return IsLosslessScalingRunning() && IsExternalGameWindow(trackedGameWindow);
    }

    internal bool IsLosslessScalingRunning()
    {
        long now = Environment.TickCount64;
        if (now - losslessCheckTick < 1500) return losslessRunning;
        losslessCheckTick = now;
        try
        {
            var processes = Process.GetProcessesByName("LosslessScaling");
            losslessRunning = processes.Length > 0;
            foreach (var process in processes) process.Dispose();
        }
        catch
        {
            losslessRunning = false;
        }
        return losslessRunning;
    }

    internal void PrepareHudShow(bool passive)
    {
        if (passive) EnterPassiveOverlay();
        else ExitPassiveOverlay();
    }

    private void EnterPassiveOverlay()
    {
        bool changed = !passiveOverlay;
        passiveOverlay = true;
        ApplyPassiveWindowStyle();
        if (changed)
        {
            Logger.WriteLine("HUD overlay mode: keeps the active game in the foreground");
            WinXoticHealth.Report("HUD overlay", "Healthy", "Non-activating HUD shown over the foreground game");
        }
        if (Visible && hudControllerTimer is { Enabled: false }) hudControllerTimer.Start();
    }

    private void ExitPassiveOverlay()
    {
        if (!passiveOverlay) return;
        passiveOverlay = false;
        ApplyPassiveWindowStyle();
    }

    private void ApplyPassiveWindowStyle()
    {
        if (!IsHandleCreated || IsDisposed) return;
        int current = GetWindowLong(Handle, GwlExStyle);
        hudBaseExStyle ??= current & ~(WsExNoActivate | WsExToolWindow);
        int wanted = passiveOverlay ? hudBaseExStyle.Value | WsExNoActivate | WsExToolWindow : hudBaseExStyle.Value;
        if (current == wanted) return;
        SetHudWindowLong(Handle, GwlExStyle, wanted);
        if (Visible) HudShowWindow(Handle, SwShowNoActivate);
    }

    internal void ResetHudAfterFailure()
    {
        try { Program.hardwareOverlay?.StopOverlay(); }
        catch (Exception ex) { Logger.WriteLine("Overlay reset failed: " + ex.GetType().Name); }
        try { ScreenNavigation.DismissOwnedRoutes(this); }
        catch (Exception ex) { Logger.WriteLine("Route reset failed: " + ex.GetType().Name); }
        try { ExitPassiveOverlay(); }
        catch { }
        try { if (Visible) Hide(); }
        catch (Exception ex) { Logger.WriteLine("HUD hide failed: " + ex.GetType().Name); }
    }
}
