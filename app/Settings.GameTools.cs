using GHelper.Ally;
using GHelper.Library;
using GHelper.Mode;
using GHelper.UI;
using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Text.Json;
using Windows.Devices.Sensors;

namespace GHelper;

public partial class SettingsForm
{
    private Gyrometer? motion;
    private System.Windows.Forms.Timer? gyroTimer;
    private bool gyroEnabled => gyroTimer?.Enabled == true;
    private int gyroOwner;
    [DllImport("user32.dll", EntryPoint="mouse_event")]
    private static extern void MoveAim(uint flags, int x, int y, uint data, UIntPtr extra);

    private void SetGyro(bool enable)
    {
        gyroTimer?.Dispose();
        gyroTimer = null;
        motion = null;
        if (!enable || closingSetup || AppConfig.Is(AppConfig.AntiCheatMode)) return;
        try
        {
            gyroOwner = setupOwner?.Id ?? (int)returnOwner;
            if ((setupOwner == null && !IsExternalGameWindow(returnWindow)) || gyroOwner <= 0 || (motion = Gyrometer.GetDefault()) == null)
            { Program.toast.RunToast("Requires an active game and Windows gyroscope"); return; }
            gyroTimer = new() { Interval = 16 };
            gyroTimer.Tick += (_,_) =>
            {
                try
                {
                    if (Visible || motion == null || BackgroundActivity.Streaming || AppConfig.Is(AppConfig.AntiCheatMode)) return;
                    HudGetWindowThreadProcessId(HudGetForegroundWindow(),out uint pid);
                    if (pid != gyroOwner || LibraryGamepad.Live(Math.Max(0,preferredPad)) is not { LeftTrigger: > 100 }) return;
                    if (motion.GetCurrentReading() is not { } r || DateTimeOffset.UtcNow - r.Timestamp > TimeSpan.FromMilliseconds(150)) return;
                    int x = Math.Clamp((int)(-r.AngularVelocityY * .32),-32,32);
                    int y = Math.Clamp((int)(r.AngularVelocityX * .32),-32,32);
                    if (x != 0 || y != 0) MoveAim(1,x,y,0,UIntPtr.Zero);
                }
                catch { SetGyro(false); }
            };
            gyroTimer.Start();
        }
        catch { SetGyro(false); Program.toast.RunToast("Gyroscope unavailable"); }
    }

    private void ShowPads()
    {
        using var screen = new RForm { Text = "Controller monitor", ClientSize = new Size(500,445) };
        var view = new Label { Dock = DockStyle.Fill, Padding = new Padding(14), TextAlign = ContentAlignment.MiddleLeft };
        screen.Controls.Add(view);
        using var ticks = new System.Windows.Forms.Timer { Interval = 80 };
        ticks.Tick += (_,_) =>
        {
            string Read(int i) => LibraryGamepad.Live(i) is { } p ?
                $"Pad {i+1}    LT {p.LeftTrigger/2.55:F0}%    RT {p.RightTrigger/2.55:F0}%    Buttons {p.Buttons:X4}\r\n" +
                $"L ({p.LeftX/327.68:F0}, {p.LeftY/327.68:F0})%    R ({p.RightX/327.68:F0}, {p.RightY/327.68:F0})%" : $"Pad {i+1}    Disconnected";
            view.Text = "Built-in mode · "+allyControl.Mode+
                (allyControl.Mode==ControllerMode.Mouse?" · Switch to Gamepad to test XInput":"")+
                "\r\n\r\n"+string.Join("\r\n\r\n",Enumerable.Range(0,4).Select(Read)) +
                "\r\n\r\n" + (gameInputReady ? "GameInput focus requested" : "GameInput focus unavailable") +
                "\r\n" + PadBridge.Status + " · B to exit."+
                (AppConfig.Is(PadBridge.Setting)?"\r\n"+PadBridge.LastForwarding:"");
        };
        ticks.Start();
        ScreenNavigation.Show(this,screen);
    }

    private bool checkingPadBridge;
    private async void TogglePadBridge()
    {
        if(checkingPadBridge)return;
        checkingPadBridge=true;
        try
        {
            if(AppConfig.Is(PadBridge.Setting))
            {
                AppConfig.Set(PadBridge.Setting,0);
                PadBridge.Disable();
                Program.toast.RunToast("Controller isolation off · Restoring direct input");
                return;
            }
            Program.toast.RunToast("Checking controller drivers…");
            var issue=await Task.Run(PadBridge.SetupProblem);
            if(IsDisposed || Disposing)return;
            if(issue!=null){Program.toast.RunToast(issue);return;}
            AppConfig.Set(PadBridge.Setting,1);
            PadBridge.Start();
            Program.toast.RunToast("Isolation requested · Check Controller monitor before launching a game");
        }
        catch(Exception ex){Logger.WriteLine("Controller setup unavailable: "+ex.GetType().Name);}
        finally{checkingPadBridge=false;}
    }

    private void TransferSetup(bool import)
    {
        string id = GameKey((int)returnOwner);
        if (!IsExternalGameWindow(returnWindow) || id == "") { Program.toast.RunToast("Open the menu over a game"); return; }
        using FileDialog dialog = import ? new OpenFileDialog() : new SaveFileDialog { FileName = "WinXotic-setup.json" };
        dialog.Filter = "WinXotic JSON|*.json";
        if (dialog.ShowDialog(this) != DialogResult.OK) return;
        if (!import)
        {
            var saved = LoadSetup(id) ?? throw new InvalidOperationException("Save a game setup first");
            File.WriteAllText(dialog.FileName,JsonSerializer.Serialize(new { Version=1, Game=saved with { Audio=null } }));
            return;
        }
        if (new FileInfo(dialog.FileName).Length > 8192) throw new InvalidDataException();
        using var data = JsonDocument.Parse(File.ReadAllBytes(dialog.FileName));
        var state = data.RootElement.GetProperty("Game").Deserialize<Setup>();
        if (data.RootElement.GetProperty("Version").GetInt32()!=1 || state == null || !Modes.Exists(state.Mode) ||
            state.Pad is < -1 or > 3 || state.Fps is < 30 or > 240 || state.Goal is not (0 or >= 30 and <= 120) ||
            state.Budget is not (0 or >= 12 and <= 35) || !Enum.IsDefined(state.Input) ||
            state.Width is < 800 or > 8192 || state.Height is < 600 or > 8192 || state.Hz is < 24 or > 360)
            throw new InvalidDataException();
        if (ScreenNavigation.Message(this,$"Replace this game's setup with {state.Width} × {state.Height} at {state.Hz} Hz, " +
            $"{(state.Adaptive ? "Pulse" : "profile "+state.Mode)}, FPS setting {state.Fps}, input {state.Input}, gyro {state.Gyro}, RSR {state.Scaling}?",
            "Apply on next launch",MessageBoxButtons.YesNo)!=DialogResult.Yes) return;
        Directory.CreateDirectory(Folder);
        string file = SetupFile(id);
        File.WriteAllText(file+".tmp",JsonSerializer.Serialize(state with { Audio=null }));
        File.Move(file+".tmp",file,true);
        inspected = (int)returnOwner;
    }

    private void OpenGameTools()
    {
        using var items = new ContextMenuStrip();
        void Add(string label,Action action) => items.Items.Add(label,null,(_,_) =>
        {
            try { action(); }
            catch (Exception ex) { Program.toast.RunToast("Action unavailable · " + ex.GetType().Name); }
        });
        Add("Pulse session report",()=>ScreenNavigation.Message(this,SessionReport.Summary(),"Presented frames · generated frames may be included"));
        Add("Power and capture timeline",()=>ScreenNavigation.Message(this,SessionReport.Timeline(),"Recent events"));
        Add("Open saved reports",()=>Process.Start(new ProcessStartInfo(Directory.CreateDirectory(SessionReport.DirectoryPath).FullName){ UseShellExecute=true }));
        Add("Save this game's setup",()=>SaveSetup(false));
        Add("Forget this game's setup",()=>ForgetSetup(false));
        Add("Controller monitor",ShowPads);
        if(AppConfig.IsAlly())Add("Controller isolation · "+(AppConfig.Is(PadBridge.Setting)?"On":"Off"),TogglePadBridge);
        Add("Gamepad / Mouse · "+allyControl.Mode,allyControl.ToggleModeHotkey);
        Add("Preferred pad · "+(preferredPad < 0 ? "Auto" : (preferredPad+1).ToString()),()=>{
            preferredPad = preferredPad == 3 ? -1 : preferredPad+1;
            Program.toast.RunToast(preferredPad < 0 ? "Automatic pad selection" : "Pad "+(preferredPad+1));
        });
        Add("LT gyro aim · "+(gyroEnabled ? "On" : "Off"),()=>SetGyro(!gyroEnabled));
        Add("Offline only · 30 FPS in menu",ToggleMenuCap);
        Add("Last wake check",()=>ScreenNavigation.Message(this,wakeResult,"Wake diagnostics"));
        Add("HUD width · "+dockWidth,()=>{ dockWidth = dockWidth switch {575=>660,660=>720,_=>575}; DockHud(Screen.FromControl(this)); });
        Add("Save this dock",()=>SaveSetup(true));
        Add("Forget this dock",()=>ForgetSetup(true));
        Add("Choose sound output",()=>OpenCosmicTarget("ms-settings:sound"));
        Add("Save recent clip · Game Bar",()=>{
            SessionReport.Note("Recent clip requested");
            HideAll();
            KeyboardHook.KeyKeyKeyPress(Keys.LWin,Keys.LMenu,Keys.G);
        });
        Add("Capture history settings",()=>OpenCosmicTarget("ms-settings:gaming-gamedvr"));
        Add("Export saved setup",()=>TransferSetup(false));
        Add("Import game setup",()=>TransferSetup(true));
        ScreenNavigation.Menu(this,"Game tools",items.Items);
    }
}
