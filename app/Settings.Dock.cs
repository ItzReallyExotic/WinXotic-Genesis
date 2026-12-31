using GHelper.Ally;
using GHelper.Display;
using GHelper.Library;
using GHelper.Mode;
using NAudio.CoreAudioApi;

namespace GHelper;

public partial class SettingsForm
{
    private int dockWidth = 575;
    private int preferredPad { get => LibraryGamepad.Preferred; set => LibraryGamepad.Preferred = value; }
    private Changes? dockChanges;
    private string dockId = "";
    private long dockDue = 1;
    private bool closingSetup;
    private string wakeResult = "No wake recorded yet.";
    private (DateTime At, double? Wh, bool Pulse, int Mode, int Cap, string? Audio)? suspendedState;

    private static class DockAudio
    {
        internal static string? Current()
        {
            try
            {
                using var devices = new MMDeviceEnumerator();
                using var output = devices.GetDefaultAudioEndpoint(DataFlow.Render, Role.Multimedia);
                return output.FriendlyName;
            }
            catch { return null; }
        }
    }
    private static string DockKey()
    {
        if (!ScreenNative.IsExternalDisplayConnected()) return "";
        var paths = ScreenNative.GetAllDevices().Select(d => d.monitorDevicePath).Where(p => !string.IsNullOrEmpty(p)).Order();
        string monitors = string.Join("|",paths);
        return monitors.Length == 0 ? "" : PulseMemory.Key("dock|" + monitors,false,0,0);
    }
    private void QueueDockCheck(object? sender, EventArgs args) => Interlocked.Exchange(ref dockDue,Environment.TickCount64 + 1500);
    private void InspectDock()
    {
        long due = Interlocked.Read(ref dockDue);
        if (due <= 0 || Environment.TickCount64 < due || applying || closingSetup) return;
        if (Interlocked.CompareExchange(ref dockDue,0,due) != due) return;
        try
        {
            if (dockId == "" && !Directory.Exists(Folder)) return;
            string id = DockKey();
            if (id == dockId) return;
            dockChanges?.Restore();
            dockChanges = null;
            dockId = id;
            if (LoadSetup(id) is { } state)
            {
                var changes = dockChanges = new Changes();
                int oldWidth = dockWidth, oldPad = preferredPad;
                dockWidth = Math.Clamp(state.DockWidth,480,740);
                preferredPad = Math.Clamp(state.Pad,-1,3);
                changes.Add(() => {
                    if (dockWidth == state.DockWidth) dockWidth = oldWidth;
                    if (preferredPad == state.Pad) preferredPad = oldPad;
                });
                if (borrowed == null) ApplyScreen(state,changes);
                if (state.Audio != null && DockAudio.Current() != state.Audio)
                    Program.toast.RunToast("Check sound output · " + state.Audio);
            }
            if (Visible && Screen.PrimaryScreen is { } s) DockHud(s);
        }
        catch (Exception e) { SessionReport.Note("Dock check · " + e.GetType().Name); }
    }
    private int sleepGeneration;
    private readonly WakeWork wakeDiagnostics=new();
    internal void SleepSnapshot()
    {
        Interlocked.Increment(ref sleepGeneration);
        wakeDiagnostics.CancelPending();
        if (!AppConfig.IsAlly()) return;
        try
        {
            suspendedState = (DateTime.UtcNow, HardwareControl.EnergyNow().remaining, allyControl.IsAutoTdpActive,
                Modes.GetCurrent(),menuCap > 0 ? menuCap : Limit(allyControl.ReadFrameLimit()),DockAudio.Current());
        }
        catch { suspendedState = null; }
    }
    internal async void WakeCheck()
    {
        if (IsDisposed || closingSetup || !AppConfig.IsAlly()) return;
        try
        {
            if (InvokeRequired) { BeginInvoke(WakeCheck); return; }
            RecoverControllerAfterWake();
            var now = DateTime.UtcNow;
            int generation=Volatile.Read(ref sleepGeneration);
            var prior = suspendedState;
            suspendedState = null;
            QueueDockCheck(null,EventArgs.Empty);
            await Task.Delay(5000);
            if (closingSetup || IsDisposed || generation!=Volatile.Read(ref sleepGeneration) || suspendedState != null || prior is not { } s) return;
            if (s.Pulse && !AppConfig.Is(AppConfig.AntiCheatMode) && !allyControl.IsAutoTdpActive && Modes.GetCurrent() == s.Mode && !BackgroundActivity.Streaming)
                allyControl.ToggleAutoTDP();
            // Drivers can still be re-enumerating long after Windows resumes.
            // Diagnostic reads must never stall input or be required for recovery.
            string? delta=null,audio=null;
            int pads=0,cap=0;
            await wakeDiagnostics.Submit(()=>{
                if(generation!=Volatile.Read(ref sleepGeneration) || closingSetup)return;
                pads=Enumerable.Range(0,4).Count(i=>LibraryGamepad.Live(i)!=null);
                audio=DockAudio.Current();
                cap=Limit(allyControl.ReadFrameLimit());
                delta=s.Wh-HardwareControl.EnergyNow().remaining is double used?$"{used:F2} Wh used":"energy unavailable";
            });
            if(delta==null || closingSetup || IsDisposed || generation!=Volatile.Read(ref sleepGeneration))return;
            wakeResult = $"Sleep {now-s.At:hh\\:mm\\:ss} · {delta}\r\n{pads} XInput devices · Audio {audio ?? "unavailable"} " +
                $"{(s.Audio == audio ? "" : "(changed)")}\r\nFPS setting {s.Cap} → {cap} (240 = off)\r\n" +
                $"Pulse {s.Pulse} → {allyControl.IsAutoTdpActive}";
            SessionReport.Note("Resume · " + pads + " controllers");
        }
        catch (Exception ex) { wakeResult = "Wake check incomplete · " + ex.GetType().Name; }
    }
    internal void EndSetups()
    {
        closingSetup = true;
        AllyControl.CancelModeRecovery();
        pendingDisplayWake?.Cancel();
        powerWake.CancelPending();
        wakeDiagnostics.CancelPending();
        Microsoft.Win32.SystemEvents.DisplaySettingsChanged -= QueueDockCheck;
        setupTimer.Stop();
        SetGyro(false);
        ReleaseMenuCap();
        ReleaseSetup();
        dockChanges?.Restore();
    }
}
