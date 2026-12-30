using GHelper.Ally;
using GHelper.Display;
using GHelper.Library;
using GHelper.Mode;
using GHelper.UI;
using System.Diagnostics;
using System.Text.Json;

namespace GHelper;

public partial class SettingsForm
{
    private sealed record Setup(int Mode, bool Adaptive, int Fps, int Goal, int Budget, ControllerMode Input,
        int Width, int Height, int Hz, bool? Scaling, bool Gyro, int Pad, int DockWidth = 575, string? Audio = null);
    private sealed class Changes
    {
        private readonly Stack<Action> undo = new();
        internal void Add(Action action) => undo.Push(action);
        internal void Restore()
        {
            while (undo.TryPop(out var action))
                try { action(); } catch (Exception e) { SessionReport.Note("Restore: " + e.GetType().Name); }
        }
    }
    private readonly System.Windows.Forms.Timer setupTimer = new() { Interval = 3000 };
    private Process? setupOwner;
    private int inspected;
    private Changes? borrowed;
    private string? activeSetup;
    private bool applying;
    private int menuCap = -1;
    private QuickResumeSession? capForSession;
    private static string Folder => Path.Combine(PulseMemory.Folder, "Setups");
    private static string GameKey(int pid)
    {
        var path = QuickResumeSession.Identity(pid, PulseMemory.Identify(pid));
        return path == null ? "" : PulseMemory.Key(path,false,0,0);
    }
    private static string SetupFile(string id) => Path.Combine(Folder,id+".json");
    private static Setup? LoadSetup(string id)
    {
        if (id == "" || !File.Exists(SetupFile(id))) return null;
        try { return JsonSerializer.Deserialize<Setup>(File.ReadAllText(SetupFile(id))); }
        catch (Exception e) { SessionReport.Note("Unreadable setup: " + e.GetType().Name); return null; }
    }
    internal void InitializeSetups()
    {
        if (!AppConfig.IsAlly()) return;
        menuCap = AppConfig.Get("hub_restore_limit",0);
        ReleaseMenuCap();
        Microsoft.Win32.SystemEvents.DisplaySettingsChanged += QueueDockCheck;
        setupTimer.Tick += (_,_) => {
            if (gyroEnabled && (AppConfig.Is(AppConfig.AntiCheatMode) || PulseMemory.Identify(gyroOwner) == null)) SetGyro(false);
            if (menuCap > 0 && (!Visible || AppConfig.Is(AppConfig.AntiCheatMode) || QuickResumeSession.Current != capForSession)) ReleaseMenuCap();
            InspectDock();
            InspectGame();
        };
        setupTimer.Start();
        Disposed += (_,_) => { setupTimer.Dispose(); setupOwner?.Dispose(); };
        VisibleChanged += (_,_) => { if (!Visible) ReleaseMenuCap(); else ApplyMenuCap(); };
    }
    private static int Limit(int value) => value == 0 ? 240 : value;
    private Setup Snapshot()
    {
        var screen = Screen.PrimaryScreen ?? Screen.FromControl(this);
        return new(Modes.GetCurrent(),allyControl.IsAutoTdpActive,menuCap > 0 ? menuCap : Limit(allyControl.ReadFrameLimit()),
            AppConfig.Get("cosmic_target_fps",0),AllyControl.BudgetWatts,allyControl.Mode,
            screen.Bounds.Width, screen.Bounds.Height,ScreenNative.GetRefreshRate(screen.DeviceName),null,
            gyroEnabled, preferredPad, dockWidth);
    }
    private async void SaveSetup(bool dock)
    {
        try
        {
            if (!AppConfig.IsAlly()) return;
            if (!dock && !IsExternalGameWindow(returnWindow)) { Program.toast.RunToast("Open over a running game"); return; }
            int pid = (int)returnOwner;
            string id = dock ? DockKey() : GameKey(pid);
            if (id.Length == 0) { Program.toast.RunToast(dock ? "Connect an external display first" : "Open the menu over a game"); return; }
            string title = dock ? "this display setup" : PulseMemory.Identify(pid) is string path ? Path.GetFileNameWithoutExtension(path) : "this game";
            string prompt = dock ? "Remember display mode, HUD width, audio output and controller for " :
                "Automatically apply current power and linked fan profile, Pulse settings, FPS cap, display, RSR and controls to ";
            if (ScreenNavigation.Message(this, prompt + title + "? Changing display modes can interrupt a game.",
                "Save setup", MessageBoxButtons.YesNo) != DialogResult.Yes) return;
            var state = Snapshot();
            if (dock) state = state with { Audio = DockAudio.Current() };
            else if (!AppConfig.Is(AppConfig.AntiCheatMode))
            {
                var rsr = await Task.Run(() => AmdDriverSession.Query().Read(AmdGraphicsFeatures.Rsr));
                if (rsr.Available && rsr.Supported) state = state with { Scaling = rsr.Enabled };
            }
            Directory.CreateDirectory(Folder);
            string file = SetupFile(id);
            File.WriteAllText(file+".tmp",JsonSerializer.Serialize(state));
            File.Move(file+".tmp",file,true);
            if (!dock) inspected = pid; else dockId = id;
            Program.toast.RunToast("Saved for next connection or launch");
        }
        catch (Exception e) { Program.toast.RunToast("Setup not saved · " + e.GetType().Name); }
    }
    private void ForgetSetup(bool dock)
    {
        string id = dock ? DockKey() : GameKey((int)returnOwner);
        if (id == "" || !File.Exists(SetupFile(id))) { Program.toast.RunToast("No saved setup"); return; }
        try { File.Delete(SetupFile(id)); Program.toast.RunToast("Removed automatic setup"); }
        catch (IOException) { Program.toast.RunToast("Cannot remove setup"); }
    }
    private void ApplyScreen(Setup state, Changes changes)
    {
        var screen = Screen.PrimaryScreen;
        if (screen == null || state.Width < 800 || state.Height < 600 || state.Hz is < 24 or > 360) return;
        string device = screen.DeviceName;
        bool Same() => Screen.PrimaryScreen?.DeviceName == device;
        if (CosmicDisplayModes.TryPreviewResolution(device,new(state.Width,state.Height),out var old,out var applied,out _))
            changes.Add(() => { if (Same() && CosmicDisplayModes.IsCurrentMode(device,applied,applied.dmDisplayFrequency))
                CosmicDisplayModes.RestoreResolution(device,old); });
        if (CosmicDisplayModes.TryPreviewRefresh(device,state.Hz,out var before))
            changes.Add(() => { if (Same() && CosmicDisplayModes.IsCurrentMode(device,before,state.Hz))
                CosmicDisplayModes.RestoreResolution(device,before); });
    }
    private void ApplyInput(Setup state, Changes changes)
    {
        var mode = allyControl.Mode;
        if (state.Input != mode && Enum.IsDefined(state.Input) && state.Input != ControllerMode.Skip)
        {
            allyControl.SetControllerMode(state.Input);
            changes.Add(() => { if (allyControl.Mode == state.Input) allyControl.SetControllerMode(mode); });
        }
        int priorPad = preferredPad;
        bool gyro = gyroEnabled;
        preferredPad = Math.Clamp(state.Pad,-1,3);
        SetGyro(state.Gyro);
        changes.Add(() => { if (preferredPad == state.Pad) preferredPad = priorPad; if (gyroEnabled == state.Gyro) SetGyro(gyro); });
    }
    private static void TemporarySetting(Changes changes,string name,int value)
    {
        int old = AppConfig.Get(name,0);
        if (old == value) return;
        AppConfig.Set(name,value);
        changes.Add(() => { if (AppConfig.Get(name,0)==value) AppConfig.Set(name,old); });
    }
    private async void InspectGame()
    {
        if (applying || IsDisposed || !AppConfig.IsAlly()) return;
        applying = true;
        try
        {
            if (setupOwner != null)
            {
                if (!setupOwner.HasExited) return;
                ReleaseSetup();
            }
            if (closingSetup || !Directory.Exists(Folder) || Visible || BackgroundActivity.Streaming) return;
            var window = HudGetForegroundWindow();
            HudGetWindowThreadProcessId(window,out uint pid);
            if (pid == 0 || pid == Environment.ProcessId || pid == inspected || !IsExternalGameWindow(window)) return;
            inspected = (int)pid;
            string id = GameKey(inspected);
            var state = LoadSetup(id);
            if (state == null || !Modes.Exists(state.Mode) || closingSetup) return;
            setupOwner = Process.GetProcessById(inspected);
            if (GameKey(inspected) != id || setupOwner.HasExited) { ReleaseSetup(); return; }
            var lease = borrowed = new Changes();
            activeSetup = id;
            int priorMode = Modes.GetCurrent();
            bool priorPulse = allyControl.IsAutoTdpActive;
            if (priorPulse != state.Adaptive)
            {
                allyControl.ToggleAutoTDP();
                lease.Add(() => { if (allyControl.IsAutoTdpActive == state.Adaptive && Modes.GetCurrent() == priorMode && !closingSetup)
                    allyControl.ToggleAutoTDP(); });
            }
            if (!state.Adaptive && Modes.Temporary.Current == null && Program.modeControl.BorrowProfile(state.Mode) is { } profile)
                lease.Add(profile.Dispose);
            TemporarySetting(lease,"cosmic_target_fps",state.Goal);
            TemporarySetting(lease,AllyControl.BudgetKey,state.Budget);
            int before = Limit(allyControl.ReadFrameLimit());
            if (!AppConfig.Is(AppConfig.AntiCheatMode) && state.Fps is >= 30 and <= 240 && before is >= 30 and <= 240 && before != state.Fps && allyControl.TrySetFrameLimit(state.Fps))
                lease.Add(() => { if (Limit(allyControl.ReadFrameLimit())==state.Fps) allyControl.TrySetFrameLimit(before); });
            if (dockChanges == null) ApplyScreen(state,lease);
            ApplyInput(state,lease);
            if (state.Scaling is bool requested && !AppConfig.Is(AppConfig.AntiCheatMode))
            {
                var old = await Task.Run(() => AmdDriverSession.Query().Read(AmdGraphicsFeatures.Rsr));
                if (activeSetup == id && setupOwner?.HasExited == false && old.Supported && old.Enabled != requested)
                {
                    await Task.Run(() => AmdDriverSession.Change(AmdGraphicsFeatures.Rsr,requested));
                    lease.Add(() => _ = Task.Run(() =>
                    {
                        var actual = AmdDriverSession.Query().Read(AmdGraphicsFeatures.Rsr);
                        if (actual.Supported && actual.Enabled == requested) AmdDriverSession.Change(AmdGraphicsFeatures.Rsr,old.Enabled);
                    }));
                }
            }
            SessionReport.Note("Saved game setup applied");
        }
        catch (Exception e) { SessionReport.Note("Game setup: "+e.GetType().Name); ReleaseSetup(); }
        finally { applying = false; }
    }
    internal void ReleaseSetup()
    {
        borrowed?.Restore();
        borrowed = null;
        activeSetup = null;
        setupOwner?.Dispose();
        setupOwner = null;
        inspected = 0;
    }
    private void ToggleMenuCap()
    {
        if (QuickResumeSession.Current is not { } game || game.GameId != returnOwner || AppConfig.Is(AppConfig.AntiCheatMode))
        { Program.toast.RunToast("Requires a tracked offline session"); return; }
        capForSession = capForSession == game ? null : game;
        if (capForSession != null) ApplyMenuCap(); else ReleaseMenuCap();
        Program.toast.RunToast(capForSession != null ? "Offline menu cap requested" : "Menu cap off");
    }
    private void ApplyMenuCap()
    {
        if (capForSession == null || menuCap > 0 || AppConfig.Is(AppConfig.AntiCheatMode)) return;
        if (QuickResumeSession.Current != capForSession || capForSession.GameId != returnOwner) { capForSession = null; return; }
        int limit = Limit(allyControl.ReadFrameLimit());
        if (limit is > 30 and <= 240)
        {
            AppConfig.Set("hub_restore_limit",limit);
            AppConfig.Flush();
            if (allyControl.TrySetFrameLimit(30)) menuCap = limit;
            else AppConfig.Set("hub_restore_limit",0);
        }
    }
    private void ReleaseMenuCap()
    {
        int restore = menuCap;
        menuCap = -1;
        if (restore <= 30 || restore > 240) return;
        if (Limit(allyControl.ReadFrameLimit()) == 30 && !allyControl.TrySetFrameLimit(restore))
        { menuCap = restore; return; }
        AppConfig.Set("hub_restore_limit",0);
    }
}