using System.Diagnostics;
using System.Runtime.InteropServices;
using GHelper.UI;

namespace GHelper;

// Capture the scaling target before activating the interactive Side Hub.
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
    [DllImport("user32.dll", EntryPoint = "SetForegroundWindow")] private static extern bool HudSetForegroundWindow(IntPtr hwnd);
    [DllImport("user32.dll", EntryPoint = "BringWindowToTop")] private static extern bool HudBringWindowToTop(IntPtr hwnd);
    [DllImport("user32.dll", EntryPoint = "AttachThreadInput")] private static extern bool HudAttachThreadInput(uint attach, uint attachTo, bool enable);
    [DllImport("kernel32.dll", EntryPoint = "GetCurrentThreadId")] private static extern uint HudGetCurrentThreadId();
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

    [DllImport("ExoticAdlxBridge.dll", CallingConvention = CallingConvention.Cdecl)]
    private static extern int WinXoticGamepadFocus([MarshalAs(UnmanagedType.I1)] bool enable);

    private IntPtr returnWindow;
    private uint returnOwner;
    internal static Action CaptureStartupFocus()
    {
        var window = HudGetForegroundWindow();
        HudGetWindowThreadProcessId(window, out uint pid);
        return () =>
        {
            if (window == IntPtr.Zero || !HudIsWindowVisible(window)) return;
            HudGetWindowThreadProcessId(window, out uint owner);
            var current = HudGetForegroundWindow();
            HudGetWindowThreadProcessId(current, out uint active);
            if (owner == pid && active == Environment.ProcessId && !HudIsWindowVisible(current))
                HudSetForegroundWindow(window);
        };
    }

    private void ReturnHudFocus()
    {
        if (returnWindow == IntPtr.Zero || !HudIsWindowVisible(returnWindow)) return;
        HudGetWindowThreadProcessId(returnWindow, out uint owner);
        if (owner == 0 || owner != returnOwner) return;
        IntPtr current = HudGetForegroundWindow();
        HudGetWindowThreadProcessId(current, out uint active);
        if (current != IntPtr.Zero && active != Environment.ProcessId) return;
        HudSetForegroundWindow(returnWindow);
    }

    private Library.QuickResumeSession? menuPause;
    private int releaseGeneration;
    private async void UpdateOfflinePause(bool opening)
    {
        int ticket = ++releaseGeneration;
        try
        {
            if (opening && !AppConfig.Is(AppConfig.AntiCheatMode) &&
                Library.QuickResumeSession.Current is { PauseOnHub:true } game &&
                game.GameId == returnOwner && !game.Suspended)
            {
                menuPause = game;
                await game.SuspendAsync();
                return;
            }
            if (menuPause is not { } paused || opening && paused.PauseOnHub) return;
            // Give the closing button a chance to return to neutral. Never wait indefinitely.
            for (int i = 0; i < 20 && Library.LibraryGamepad.Read() != 0; i++) await Task.Delay(25);
            if (releaseGeneration == ticket && menuPause == paused)
            {
                menuPause = null;
                paused.Resume();
            }
        }
        catch (Exception ex)
        {
            try { menuPause?.Resume(); } catch { }
            menuPause = null;
            Logger.WriteLine("Offline menu pause unavailable: " + ex.GetType().Name);
        }
    }

    private void ToggleMenuPause()
    {
        var game = Library.QuickResumeSession.Current;
        if (game == null || game.GameId != returnOwner || AppConfig.Is(AppConfig.AntiCheatMode))
        {
            Program.toast.RunToast("Requires a tracked offline game and compatibility mode off");
            return;
        }
        game.PauseOnHub = !game.PauseOnHub;
        UpdateOfflinePause(game.PauseOnHub);
        Program.toast.RunToast(game.PauseOnHub ? "Pause on menu for this session" : "Pause on menu off");
    }

    private bool gameInputReady;
    private void SetHudInput(bool enabled)
    {
        try
        {
            Library.PadBridge.Menu = enabled;
            int result = WinXoticGamepadFocus(enabled);
            gameInputReady = enabled && result >= 0;
            Logger.WriteLine($"GameInput foreground policy enabled={enabled} 0x{result:X8}");
        }
        catch (Exception ex) when (ex is DllNotFoundException or EntryPointNotFoundException or BadImageFormatException)
        {
            Logger.WriteLine("Foreground gamepad policy unavailable: " + ex.GetType().Name);
        }
    }

    private void InitializeHudOverlayGuard()
    {
        // WinForms keeps Visible true on minimize. Release both input paths
        // and the optional pause without rearming them on ordinary resizes.
        bool interactive = false;
        void SyncInput(object? sender, EventArgs args)
        {
            bool next = Library.PadTopology.InteractiveHub(Visible && !Disposing && !IsDisposed,
                WindowState == FormWindowState.Minimized);
            if (next == interactive) return;
            interactive = next;
            SetHudInput(next);
            UpdateOfflinePause(next);
        }
        VisibleChanged += SyncInput;
        Resize += SyncInput;
        Deactivate += (_, _) =>
        {
            if ((menuPause != null || menuCap > 0) && !IsDisposed && IsHandleCreated)
                BeginInvoke(() => { if (!ContainsFocus && Form.ActiveForm == null) { ReleaseMenuCap(); UpdateOfflinePause(false); } });
        };
        Disposed += (_, _) => SetHudInput(false);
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

    // Scaling captures its target before Show. Interactive menus must take focus.
    internal bool ShouldOpenHudPassive() => false;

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
        if (!Visible)
        {
            IntPtr previous = HudGetForegroundWindow();
            HudGetWindowThreadProcessId(previous, out uint pid);
            if (pid != Environment.ProcessId)
            {
                returnWindow = previous;
                returnOwner = pid;
            }
        }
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

    // Restores reliable OS foreground focus without leaving another window active over the HUD.
    internal void RestoreHudForeground()
    {
        if (passiveOverlay || IsDisposed || Disposing || !IsHandleCreated || !Visible) return;
        if (WindowState == FormWindowState.Minimized) WindowState = FormWindowState.Normal;
        Activate();
        BringToFront();
        try
        {
            IntPtr foreground = HudGetForegroundWindow();
            if (foreground == Handle) return;
            uint ignored;
            uint foregroundThread = foreground == IntPtr.Zero ? 0 : HudGetWindowThreadProcessId(foreground, out ignored);
            uint currentThread = HudGetCurrentThreadId();
            bool attached = false;
            try
            {
                if (foregroundThread != 0 && foregroundThread != currentThread)
                    attached = HudAttachThreadInput(currentThread, foregroundThread, true);
                HudBringWindowToTop(Handle);
                HudSetForegroundWindow(Handle);
                Focus();
            }
            finally
            {
                if (attached) HudAttachThreadInput(currentThread, foregroundThread, false);
            }
        }
        catch (Exception ex) { Logger.WriteLine("HUD foreground restore failed: " + ex.GetType().Name + ": " + ex.Message); }
    }

    internal void ResetHudAfterFailure()
    {
        try { Program.hardwareOverlay?.StopOverlay(); }
        catch (Exception ex) { Logger.WriteLine("Overlay reset failed: " + ex.GetType().Name); }
        try
        {
            Interlocked.Increment(ref consoleHomeGeneration);
            Interlocked.Exchange(ref consoleHomeOpeningGeneration, 0);
            try { consoleHomeOpenCancel?.Cancel(); } catch { }
        }
        catch { }
        try { ScreenNavigation.DismissOwnedRoutes(this); }
        catch (Exception ex) { Logger.WriteLine("Route reset failed: " + ex.GetType().Name); }
        consoleHome = null;
        try { hudControllerTimer?.Stop(); } catch { }
        try { ExitPassiveOverlay(); }
        catch { }
        try { if (Visible) Hide(); }
        catch (Exception ex) { Logger.WriteLine("HUD hide failed: " + ex.GetType().Name); }
        try { Program.SideHubVisibility?.SyncState("ui-failure"); }
        catch { }
    }
}
