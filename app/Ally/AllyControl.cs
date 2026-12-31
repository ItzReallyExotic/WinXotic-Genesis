using GHelper.Gpu.AMD;
using GHelper.Helpers;
using GHelper.Input;
using GHelper.Mode;
using GHelper.USB;
using HidSharp;



namespace GHelper.Ally
{

    public enum ControllerMode : int
    {
        Auto = 0,
        Gamepad = 1,
        WASD = 2,
        Mouse = 3,
        Skip = -1,
    }

    public enum BindingZone : byte
    {
        DPadUpDown = 1,
        DPadLeftRight = 2,
        StickClick = 3,
        Bumper = 4,
        AB = 5,
        XY = 6,
        ViewMenu = 7,
        M1M2 = 8,
        Trigger = 9
    }

    public class AllyControl
    {
        static System.Timers.Timer timer = default!;
        static AmdGpuControl amdControl = new AmdGpuControl();

        SettingsForm settings;

        static volatile ControllerMode _mode = ControllerMode.Auto;
        static volatile ControllerMode _applyMode = ControllerMode.Mouse;

        static int _autoCount = 0;

        private readonly PulsePolicy pulse = new();
        private readonly BatteryBudget budget = new();
        private int pulseAllowance = PulsePolicy.StartWatts;
        private Overlay.EtwFpsMonitor? pulseFrames;
        private int pulsePid;
        private string? memoryKey;
        private (bool ac, int goal, int refresh, int width, int height) context;
        private int priorProven;
        private string? legacyKey;
        internal string ForgetPulseMinimum()
        {
            lock (PowerGate)
            {
                if (!autoTDP || memoryKey == null) return "Start Pulse with a game in focus first.";
                if (!PulseMemory.Save(PulseMemory.Folder, memoryKey, 0)) return "Could not reset Pulse memory.";
                PulseMemory.Save(PulseMemory.Folder, memoryKey + "-start", 0);
                if (legacyKey != null) PulseMemory.Save(PulseMemory.Folder, legacyKey, 0);
                priorProven = 0;
                pulse.LoadMinimum(0);
                budget.Reset();
                pulseStatus = "Learning";
                return "Pulse will relearn the current game.";
            }
        }
        private bool reportedMissing;
        private volatile string pulseStatus = "Learning";
        internal string PulseStatus => pulseStatus;
        [System.Runtime.InteropServices.DllImport("user32.dll")]
        private static extern IntPtr GetForegroundWindow();
        [System.Runtime.InteropServices.DllImport("user32.dll")]
        private static extern uint GetWindowThreadProcessId(IntPtr window, out int process);
        private int screenFps;
        private long nextScreenCheck;
        private int BudgetFps(int target)
        {
            if (target is >= 30 and <= 120) return target;
            if (Environment.TickCount64 >= nextScreenCheck)
            {
                nextScreenCheck = Environment.TickCount64 + 15000;
                try { screenFps = Display.ScreenNative.GetRefreshRate(Display.ScreenNative.FindLaptopScreen()); }
                catch (Exception) { screenFps = 0; }
            }
            return screenFps;
        }
        private bool measuring;
        internal const string BudgetKey = "pulse_battery_watts";
        internal static int BudgetWatts => AppConfig.Get(BudgetKey, 0) is int watts && watts is >= 12 and <= 35 ? watts : 0;
        private volatile int runtimeBudget;
        internal int ActiveBudget => SystemInformation.PowerStatus.PowerLineStatus != PowerLineStatus.Offline || !autoTDP ? 0 :
            BudgetWatts > 0 ? BudgetWatts : runtimeBudget;
        private long nextEnergy, endEnergy;
        private int plannedHours;
        private void UpdateEnergy()
        {
            if (Environment.TickCount64 < nextEnergy) return;
            nextEnergy = Environment.TickCount64 + 10000;
            runtimeBudget = 0;
            if (!AppConfig.Is("pulse_runtime_enabled") || SystemInformation.PowerStatus.PowerLineStatus != PowerLineStatus.Offline)
            { plannedHours = 0; return; }
            int hours = AppConfig.Get("cosmic_battery_target_hours",0);
            if (hours is < 1 or > 6) { plannedHours = 0; return; }
            if (plannedHours != hours)
            {
                plannedHours = hours;
                endEnergy = Environment.TickCount64 + hours * 3600000L;
            }
            double remainingHours = (endEnergy - Environment.TickCount64) / 3600000d;
            if (remainingHours <= 0) return;
            var pack = HardwareControl.EnergyNow();
            var usable = Battery.BatteryIntelligence.Usable(pack.remaining, pack.full, AppConfig.Get("runtime_reserve",10));
            if (usable.HasValue) runtimeBudget = Math.Clamp((int)Math.Min(100,usable.Value / remainingHours), 1, 100);
        }
        private void RefreshMonitoring()
        {
            bool enabled = _mode == ControllerMode.Auto || autoTDP;
            if (enabled != measuring)
            {
                if (enabled) amdControl.StartFPS(); else amdControl.StopFPS();
                measuring = enabled;
            }
            timer.Enabled = enabled;
        }

        internal static readonly object PowerGate = new();
        private int generation;
        private long nextSample;
        static volatile int tdpCurrent = -1;

        static volatile bool autoTDP = false;
        private static int timerRunning;

        static int fpsLimit = -1;


        public const string BindA = "01-01";
        public const string BindB = "01-02";
        public const string BindX = "01-03";
        public const string BindY = "01-04";
        public const string BindLB = "01-05";
        public const string BindRB = "01-06";
        public const string BindLS = "01-07";
        public const string BindRS = "01-08";
        public const string BindDU = "01-09";
        public const string BindDD = "01-0A";
        public const string BindDL = "01-0B";
        public const string BindDR = "01-0C";
        public const string BindVB = "01-11";
        public const string BindMB = "01-12";
        public const string BindM1 = "02-8F";
        public const string BindM2 = "02-8E";
        public const string BindLT = "01-0D";
        public const string BindRT = "01-0E";
        public const string BindXB = "01-13";

        public const string BindMouseL = "03-01";
        public const string BindMouseR = "03-02";

        public const string BindKBU = "02-98";
        public const string BindKBD = "02-99";
        public const string BindKBL = "02-9A";
        public const string BindKBR = "02-9B";

        public const string BindTab = "02-0D";
        public const string BindEnter = "02-5A";
        public const string BindBack = "02-66";
        public const string BindEsc = "02-76";

        public const string BindPgU = "02-96";
        public const string BindPgD = "02-97";

        public const string BindShift = "02-88";
        public const string BindCtrl = "02-8C";
        public const string BindAlt = "02-8A";
        public const string BindWin = "02-82";

        public const string BindTaskManager = "04-03-8C-88-76";
        public const string BindCloseWindow = "04-02-8A-0C";

        public const string BindBrightnessDown = "04-04-8C-88-8A-05";
        public const string BindBrightnessUp = "04-04-8C-88-8A-06";
        public const string BindXGM = "04-04-8C-88-8A-04";
        public const string BindToggleMode = "04-04-8C-88-8A-0C";
        public const string BindToggleFPSLimit = "04-04-8C-88-8A-01";
        public const string BindToggleTouchScreen = "04-04-8C-88-8A-0B";

        public const string BindAmdOverlay = "04-03-8C-88-44";
        public const string BindOverlay = "04-04-8C-88-8A-44";

        public const string BindShiftTab = "04-02-88-0D";
        public const string BindAltTab = "04-02-8A-0D";
        public const string BindWinTab = "04-02-82-0D";

        public const string BindVolUp = "05-03";
        public const string BindVolDown = "05-02";

        public const string BindPrintScrn = "02-C3";
        public const string BindPause = "02-91";         // Pause/Break key
        public const string BindWinP = "04-02-82-4D";   // Win+P  (display/project mode)
        public const string BindWinH = "04-02-82-33";   // Win+H  (dictation)

        public const string BindScreenshot = "04-03-82-88-1B";
        public const string BindShowDesktop = "04-02-82-23";

        public const string BindShowKeyboard = "05-19";

        static byte[] CommandReady = new byte[] { AsusHid.INPUT_ID, 0xD1, 0x0A, 0x01 };

        public static IReadOnlyList<(string GroupLabel, IReadOnlyList<(string Code, string Name)> Items)> BindingGroups { get; } =
        [
            ("", new (string, string)[]
            {
                ("",      "----------"),
                ("00-00", "[ Disabled ]"),
            }),
            ("Controller", new (string, string)[]
            {
                (BindA,  "A"),
                (BindB,  "B"),
                (BindX,  "X"),
                (BindY,  "Y"),
                (BindLT, "L-Trigger"),
                (BindRT, "R-Trigger"),
                (BindLB, "L-Bumper"),
                (BindRB, "R-Bumper"),
                (BindLS, "L-Stick Click"),
                (BindRS, "R-Stick Click"),
                (BindDU, "D-Pad Up"),
                (BindDD, "D-Pad Down"),
                (BindDL, "D-Pad Left"),
                (BindDR, "D-Pad Right"),
                (BindVB, "View Button"),
                (BindMB, "Menu Button"),
                (BindXB, "XBox/Steam"),
                (BindM1, "M1"),
                (BindM2, "M2"),
            }),
            ("Mouse", new (string, string)[]
            {
                (BindMouseL,  "Left Click"),
                (BindMouseR,  "Right Click"),
                ("03-03",     "Middle Click"),
                ("03-04",     "Scroll Up"),
                ("03-05",     "Scroll Down"),
            }),
            ("System", new (string, string)[]
            {
                (BindToggleMode,        "ControllerMode"),
                (BindToggleFPSLimit,    "FPS Limit"),
                (BindToggleTouchScreen, "TouchScr.Toggle"),
                (BindVolUp,             "Vol Up"),
                (BindVolDown,           "Vol Down"),
                (BindBrightnessUp,      "Bright Up"),
                (BindBrightnessDown,    "Bright Down"),
                (BindShowKeyboard,      "Show Keyboard"),
                (BindShowDesktop,       "Show Desktop"),
                (BindScreenshot,        "Screenshot"),
                (BindOverlay,           "Overlay"),
                (BindAmdOverlay,        "AMD Overlay"),
                (BindTaskManager,       "Task Manager"),
                (BindCloseWindow,       "Close Window"),
                (BindShiftTab,          "Shift-Tab"),
                (BindAltTab,            "Alt-Tab"),
                (BindWinTab,            "Win-Tab"),
                (BindXGM,               "XGM Toggle"),
                (BindWinP,              "Project Mode"),
                ("05-1E",               "Start Recording"),
                ("05-01",               "Mic off"),
            }),
            ("Modifiers", new (string, string)[]
            {
                (BindEsc,   "Esc"),
                (BindBack,  "Backspace"),
                (BindTab,   "Tab"),
                (BindEnter, "Enter"),
                (BindShift, "L-Shift"),
                (BindAlt,   "L-Alt"),
                (BindCtrl,  "L-Ctl"),
                (BindWin,   "Win"),
                ("02-89",   "R-Shift"),
                ("02-8B",   "R-Alt"),
                ("02-8D",   "R-Ctl"),
                ("02-84",   "App menu"),
                ("02-58",   "Caps"),
                ("02-29",   "Space"),
                (BindPrintScrn, "PrntScn"),
                (BindPause,     "Pause"),
                ("02-7E",   "ScrLk"),
            }),
            ("Navigation", new (string, string)[]
            {
                (BindPgU, "Pg-Up"),
                (BindPgD, "Pg-Dwn"),
                (BindKBU, "Up-Arrow"),
                (BindKBD, "Down-Arrow"),
                (BindKBL, "Left-Arrow"),
                (BindKBR, "Right-Arrow"),
                ("02-C2", "Insert"),
                ("02-C0", "Delete"),
                ("02-94", "Home"),
                ("02-95", "End"),
            }),
            ("Function Keys", new (string, string)[]
            {
                ("02-05", "F1"),
                ("02-06", "F2"),
                ("02-04", "F3"),
                ("02-0C", "F4"),
                ("02-03", "F5"),
                ("02-0B", "F6"),
                ("02-80", "F7"),
                ("02-0A", "F8"),
                ("02-01", "F9"),
                ("02-09", "F10"),
                ("02-78", "F11"),
                ("02-07", "F12"),
            }),
            ("Keyboard", new (string, string)[]
            {
                ("02-0E", "`"),
                ("02-16", "1"),
                ("02-1E", "2"),
                ("02-26", "3"),
                ("02-25", "4"),
                ("02-2E", "5"),
                ("02-36", "6"),
                ("02-3D", "7"),
                ("02-3E", "8"),
                ("02-46", "9"),
                ("02-45", "0"),
                ("02-4E", "-"),
                ("02-55", "="),
                ("02-15", "Q"),
                ("02-1D", "W"),
                ("02-24", "E"),
                ("02-2D", "R"),
                ("02-2C", "T"),
                ("02-35", "Y"),
                ("02-3C", "U"),
                ("02-44", "O"),
                ("02-4D", "P"),
                ("02-54", "["),
                ("02-5B", "]"),
                ("02-5D", "|"),
                ("02-1C", "A"),
                ("02-1B", "S"),
                ("02-23", "D"),
                ("02-2B", "F"),
                ("02-34", "G"),
                ("02-33", "H"),
                ("02-3B", "J"),
                ("02-42", "k"),
                ("02-4B", "l"),
                ("02-4C", ";"),
                ("02-52", "'"),
                ("02-22", "X"),
                ("02-1A", "Z"),
                ("02-21", "C"),
                ("02-2A", "V"),
                ("02-32", "B"),
                ("02-31", "N"),
                ("02-3A", "M"),
                ("02-41", ","),
                ("02-49", "."),
            }),
            ("Numpad", new (string, string)[]
            {
                ("02-77", "NumLock"),
                ("02-90", "NumSlash"),
                ("02-7C", "NumStar"),
                ("02-7B", "NumHyphen"),
                ("02-79", "NumPlus"),
                ("02-81", "NumEnter"),
                ("02-71", "NumPeriod"),
                ("02-70", "Num0"),
                ("02-69", "Num1"),
                ("02-72", "Num2"),
                ("02-7A", "Num3"),
                ("02-6B", "Num4"),
                ("02-73", "Num5"),
                ("02-74", "Num6"),
                ("02-6C", "Num7"),
                ("02-75", "Num8"),
                ("02-7D", "Num9"),
            }),
        ];

        public AllyControl(SettingsForm settingsForm)
        {
            if (!AppConfig.IsAlly()) return;
            settings = settingsForm;

            if (timer is null)
            {
                timer = new System.Timers.Timer(500);
                timer.Elapsed += Timer_Elapsed;
                Logger.WriteLine("Ally timer");
            }
        }

        private static int PulseCeiling() => Math.Min(AsusACPI.MaxTotal,
            SystemInformation.PowerStatus.PowerLineStatus == PowerLineStatus.Online ? 30 : 25);

        private void Timer_Elapsed(object? sender, System.Timers.ElapsedEventArgs e)
        {
            if (Interlocked.Exchange(ref timerRunning, 1) != 0) return;
            try { SampleControllerAndPower(); }
            catch (Exception ex) { Logger.WriteLine("Ally monitoring: " + ex.GetType().Name); }
            finally { Volatile.Write(ref timerRunning, 0); }
        }

        private bool MayAdjustTdp() => autoTDP && !BackgroundActivity.Streaming &&
            AppConfig.Get("cosmic_screen_off_applied_mode", -1) < 0;

        private void SampleControllerAndPower()
        {
            if (!autoTDP && _mode != ControllerMode.Auto) return;
            if (_mode != ControllerMode.Auto && Environment.TickCount64 < nextSample) return;
            int epoch = Volatile.Read(ref generation);
            float fps = amdControl.GetFPS();
            int? usage = fps > 0 || autoTDP ? amdControl.GetiGpuUse() : null;
            if (MayAdjustTdp() && Environment.TickCount64 >= nextSample)
            {
                nextSample = Environment.TickCount64 + 850;
                int goal = autoTDP ? AppConfig.Get("cosmic_target_fps", 0) : 0;
                if (goal is < 30 or > 120) goal = fpsLimit;
                GetWindowThreadProcessId(GetForegroundWindow(), out int front);
                float tail = 0, p99 = 0, low = 0;
                bool ownMenu = front == Environment.ProcessId || front == 0;
                var monitor = pulseFrames;
                if (!ownMenu && monitor != null && !AppConfig.Is(AppConfig.AntiCheatMode))
                {
                    monitor.TargetPid = front;
                    var pacing = monitor.ReadPacing();
                    if (pacing.Fps > 0) { fps = pacing.Fps; tail = pacing.P95; p99 = pacing.P99; low = pacing.Low; }
                }
                int refresh = BudgetFps(0);
                UpdateEnergy();
                int watts = ActiveBudget;
                int protectFps = watts > 0 && fps > 0 ? BudgetFps(goal) : 0;
                decimal? draw = null;
                if (!ownMenu && SystemInformation.PowerStatus.PowerLineStatus == PowerLineStatus.Offline)
                {
                    try { draw = -Program.acpi.GetBatteryDischarge(); }
                    catch (Exception) { draw = null; }
                }
                var apu = autoTDP || draw > 0 ? HardwareControl.SampleApuPower() : null;
                var cpu = autoTDP || draw > 0 ? HardwareControl.GetCPUUsage() : null;
                bool failed = false;
                lock (PowerGate)
                {
                    if (epoch != generation || !MayAdjustTdp() || watts != ActiveBudget) return;
                    // The menu is never a game. Wait for the actual game before applying
                    // a startup limit so a saved floor isn't briefly undercut.
                    if (ownMenu) return;
                    int ceiling = PulseCeiling();
                    var size = Screen.PrimaryScreen?.Bounds.Size ?? Size.Empty;
                    var current = (SystemInformation.PowerStatus.PowerLineStatus == PowerLineStatus.Online,
                        goal is >= 30 and <= 120 ? goal : 0, refresh, size.Width, size.Height);
                    if (pulsePid != front || current != context)
                    {
                        pulsePid = front;
                        context = current;
                        var pulseGame = Library.QuickResumeSession.Identity(front, PulseMemory.Identify(front));
                        legacyKey = pulseGame == null ? null : PulseMemory.Key(pulseGame, context.ac, goal, refresh);
                        memoryKey = legacyKey == null ? null : PulseMemory.ContextKey(legacyKey, size.Width, size.Height);
                        SessionReport.Begin(memoryKey);
                        int saved = memoryKey == null ? 0 : PulseMemory.Read(PulseMemory.Folder, memoryKey, ceiling);
                        if (saved == 0 && legacyKey != null && memoryKey != null)
                        {
                            saved = PulseMemory.Read(PulseMemory.Folder, legacyKey, ceiling);
                            if (saved > 0 && PulseMemory.Save(PulseMemory.Folder, memoryKey, saved))
                                PulseMemory.Save(PulseMemory.Folder, legacyKey, 0);
                        }
                        priorProven = memoryKey == null ? 0 : PulseMemory.Read(PulseMemory.Folder, memoryKey + "-start", ceiling);
                        pulse.LoadMinimum(saved);
                        budget.Reset();
                        pulseAllowance = Math.Min(ceiling, saved > 0 || priorProven == 0 ? pulse.Initial : priorProven);
                        if (saved > 0) Logger.WriteLine($"Pulse restored {saved} W minimum");
                    }
                    int priorMinimum = pulse.Minimum;
                    pulseAllowance = pulse.Next(pulseAllowance, ceiling, apu, cpu, usage, fps, goal, tail, refresh);
                    if (pulse.Minimum > priorMinimum && memoryKey != null)
                    {
                        bool stored = PulseMemory.Save(PulseMemory.Folder, memoryKey, pulse.Minimum);
                        Logger.WriteLine($"Pulse minimum {pulse.Minimum} W, saved={stored}");
                    }
                    if (memoryKey != null && pulse.Proven > 0 && pulse.Proven != priorProven)
                    {
                        priorProven = pulse.Proven;
                        PulseMemory.Save(PulseMemory.Folder, memoryKey + "-start", priorProven);
                    }
                    if (pulse.Goal > 0) protectFps = pulse.Goal;
                    int target = budget.Apply(pulseAllowance, pulse.Settling || pulse.Decision == "Waiting for gameplay" ? 0 : watts, draw, tail > 1350f / Math.Max(1, protectFps) ? 0 : fps,
                        protectFps, usage, cpu, apu);
                    target = pulse.Protect(target, ceiling);
                    SessionReport.Add(new(Environment.TickCount64, float.IsFinite(fps) ? fps : 0, p99, low,
                        apu is > 0 and < 100 ? apu.Value : 0, draw is > 0 and < 200 ? (float)draw : 0,
                        target, usage ?? -1, target < pulseAllowance ? "Battery target" : pulse.Decision));
                    pulseStatus = pulse.Status + (pulse.Minimum > 0 ? $" · Min {pulse.Minimum} W" :
                        tail > 0 ? $" · p95 {tail:F1} ms" : "");
                    if (target != tdpCurrent || pulse.Status.StartsWith("No FPS") && pulsePid != 0 && !reportedMissing)
                    {
                        Logger.WriteLine($"Pulse {pulseStatus}, GPU {usage}%, APU {apu:F1} W, limit {target} W");
                        reportedMissing = pulse.Status.StartsWith("No FPS");
                    }
                    if (target != tdpCurrent)
                    {
                        try
                        {
                            bool ok = Program.acpi.DeviceSet(AsusACPI.PPT_APUA3, target, "Pulse SPL") == 1;
                            ok &= Program.acpi.DeviceSet(AsusACPI.PPT_APUA0, target, null) == 1;
                            ok &= Program.acpi.DeviceSet(AsusACPI.PPT_APUC1, target, null) == 1;
                            failed = !ok;
                            if (ok) tdpCurrent = target;
                            TdpTelemetry.Invalidate();
                        }
                        catch (Exception ex) { failed = true; Logger.Capture("Pulse limits", ex); }
                    }
                }
                if (failed && settings.IsHandleCreated)
                    settings.BeginInvoke(() =>
                    {
                        if (generation != epoch || !autoTDP) return;
                        ToggleAutoTDP();
                        Program.toast.RunToast("Power adjustment failed · restoring profile");
                    });
            }

            if (_mode == ControllerMode.Auto)
            {
                ControllerMode newMode = (fps > 0 && usage > 15) ? ControllerMode.Gamepad : ControllerMode.Mouse;

                if (_applyMode != newMode) _autoCount++;
                else _autoCount = 0;

                if (_autoCount == 3)
                {
                    _autoCount = 0;
                    ApplyMode(newMode);
                    Logger.WriteLine($"Controller Mode (FPS={fps}, USAGE={usage}%): {newMode}");
                }
            }

        }

        internal void StopPulse()
        {
            lock (PowerGate)
            {
                if (!autoTDP) return;
                autoTDP = false;
                plannedHours = runtimeBudget = 0;
                nextEnergy = 0;
                TrayRecovery.PulseActive(false);
                SessionReport.Finish();
                var old = pulseFrames;
                pulseFrames = null;
                if (old != null) _ = Task.Run(old.Dispose);
                generation++;
                tdpCurrent = -1;
                TdpTelemetry.Invalidate();
            }
            RefreshMonitoring();
            if (!settings.IsDisposed && !settings.Disposing && settings.IsHandleCreated)
            {
                try { settings.BeginInvoke(() => { if (!settings.IsDisposed) settings.VisualiseAutoTDP(autoTDP); }); }
                catch (InvalidOperationException) when (settings.IsDisposed || !settings.IsHandleCreated) { }
            }
        }

        public void ToggleAutoTDP()
        {
            if (autoTDP)
            {
                StopPulse();
                Program.modeControl.SetPerformanceMode();
            }
            else
            {
                if (!AppConfig.IsAlly() || BackgroundActivity.Streaming ||
                    AppConfig.Get("cosmic_screen_off_applied_mode", -1) >= 0)
                {
                    Program.toast.RunToast("Pulse unavailable during streaming or screen-off mode");
                    return;
                }
                lock (PowerGate)
                {
                    generation++;
                    pulse.LoadMinimum(0);
                    memoryKey = null;
                    pulseAllowance = PulsePolicy.StartWatts;
                    budget.Reset();
                    runtimeBudget = 0;
                    nextEnergy = nextSample = 0;
                    tdpCurrent = -1;
                    pulsePid = 0;
                    reportedMissing = false;
                    pulseStatus = "Learning";
                    autoTDP = true;
                    TrayRecovery.PulseActive(true);
                    UpdateFrameMonitoring();
                    TdpTelemetry.Invalidate();
                }
                RefreshMonitoring();
            }
            settings.VisualiseAutoTDP(autoTDP);
        }

        internal void UpdateFrameMonitoring()
        {
            lock (PowerGate)
            {
                if (!autoTDP || AppConfig.Is(AppConfig.AntiCheatMode))
                {
                    var old = pulseFrames;
                    pulseFrames = null;
                    if (old != null) _ = Task.Run(old.Dispose);
                    return;
                }
                if (pulseFrames == null)
                {
                    var monitor = new Overlay.EtwFpsMonitor();
                    pulseFrames = monitor;
                    _ = Task.Run(() =>
                    {
                        try { monitor.Start(); }
                        catch (Exception ex) { Logger.WriteLine("Pulse using AMD FPS fallback: " + ex.Message); }
                    });
                }
            }
        }

        public void Init()
        {
            if (AppConfig.IsAlly()) settings.VisualiseAlly(true);
            else return;

            var startupMode = (ControllerMode)AppConfig.Get("controller_mode", (int)ControllerMode.Auto);
            if (GHelper.Program.StartupMouseControlRequested && AppConfig.Get("startup_mouse_control", 0) == 1)
            {
                startupMode = ControllerMode.Mouse;
                Logger.WriteLine("Startup mouse control: controller mode set to Mouse");
            }
            SetMode(startupMode, true);

            settings.VisualiseBacklight(InputDispatcher.GetBacklight());

            fpsLimit = amdControl.GetFPSLimit();
            settings.VisualiseFPSLimit(fpsLimit);
        }

        public void ToggleFPSLimit(bool toast = false)
        {
            int next = fpsLimit switch
            {
                30 => 40, 40 => 45, 45 => 50, 50 => 60, 60 => 75, 75 => 90, 90 => 120, 120 => 240,
                _ => 30
            };
            if (!TrySetFrameLimit(next)) return;
            AppConfig.Set("cosmic_sync_refresh", 0);
            settings.RefreshCosmicFrameSync();
            if (toast) Program.toast.RunToast("FPS Limit " + (fpsLimit <= 120 ? fpsLimit : "OFF"));
        }

        internal int ReadFrameLimit() => amdControl.GetFPSLimit(true);

        internal bool TrySetFrameLimit(int limit)
        {
            int result = amdControl.SetFPSLimit(limit);
            Logger.WriteLine($"FPS Limit {limit}: {result}");
            if (result != 1) return false;
            fpsLimit = limit;
            settings.VisualiseFPSLimit(fpsLimit);
            return true;
        }

        internal bool SyncFrameLimit(int refresh) => refresh is >= 30 and <= 120 &&
            (refresh == fpsLimit || TrySetFrameLimit(refresh));

        internal void UseDesktopMouseMode() => SetMode(ControllerMode.Mouse);

        internal ControllerMode Mode => _mode;

        internal bool IsAutoTdpActive => autoTDP;

        internal int CurrentTdpLimit => tdpCurrent;

        internal void SetControllerMode(ControllerMode mode)
        {
            if (_mode != mode) SetMode(mode);
        }


        public void ToggleBacklight()
        {
            InputDispatcher.SetBacklight(4, true);
            settings.VisualiseBacklight(InputDispatcher.GetBacklight());
        }

        static private byte[] DecodeBinding(string binding = "")
        {
            byte[] bytes;

            if (binding == "" || binding is null) return new byte[2];

            try
            {
                bytes = AppConfig.StringToBytes(binding);
            }
            catch
            {
                return new byte[2];
            }

            byte[] code = new byte[10];
            code[0] = bytes[0];

            switch (bytes[0])
            {
                case 0x02:
                    code[2] = bytes[1];
                    break;
                case 0x03:
                    code[4] = bytes[1];
                    break;
                case 0x04:
                    bytes.Skip(1).ToArray().CopyTo(code, 5);
                    break;
                case 0x05:
                    code[3] = bytes[1];
                    break;
                default:
                    code[1] = bytes[1];
                    break;
            }

            return code;
        }

        static private void BindZone(BindingZone zone)
        {
            if(BindingReport(zone) is {} report)AsusHid.WriteInput(report, null);
        }

        private static byte[]? BindingReport(BindingZone zone)
        {
            string KeyL1, KeyR1;
            string KeyL2, KeyR2;

            bool desktop = (_applyMode == ControllerMode.Mouse);

            switch (zone)
            {
                case BindingZone.DPadUpDown:
                    KeyL1 = AppConfig.GetString("bind_du", desktop ? BindKBU : BindDU);
                    KeyR1 = AppConfig.GetString("bind_dd", desktop ? BindKBD : BindDD);
                    KeyL2 = AppConfig.GetString("bind2_du", BindShowKeyboard);
                    KeyR2 = AppConfig.GetString("bind2_dd", BindShowDesktop);
                    break;
                case BindingZone.DPadLeftRight:
                    KeyL1 = AppConfig.GetString("bind_dl", desktop ? BindKBL : BindDL);
                    KeyR1 = AppConfig.GetString("bind_dr", desktop ? BindKBR : BindDR);
                    KeyL2 = AppConfig.GetString("bind2_dl", BindBrightnessDown);
                    KeyR2 = AppConfig.GetString("bind2_dr", BindBrightnessUp);
                    break;
                case BindingZone.StickClick:
                    KeyL1 = AppConfig.GetString("bind_ls", desktop ? BindShift : BindLS);
                    KeyR1 = AppConfig.GetString("bind_rs", desktop ? BindMouseL : BindRS);
                    KeyL2 = AppConfig.GetString("bind2_ls");
                    KeyR2 = AppConfig.GetString("bind2_rs", BindToggleMode);
                    break;
                case BindingZone.Bumper:
                    KeyL1 = AppConfig.GetString("bind_lb", desktop ? BindTab : BindLB);
                    KeyR1 = AppConfig.GetString("bind_rb", desktop ? BindMouseL : BindRB);
                    KeyL2 = AppConfig.GetString("bind2_lb");
                    KeyR2 = AppConfig.GetString("bind2_rb");
                    break;
                case BindingZone.AB:
                    KeyL1 = AppConfig.GetString("bind_a", desktop ? BindEnter : BindA);
                    KeyR1 = AppConfig.GetString("bind_b", desktop ? BindEsc : BindB);
                    KeyL2 = AppConfig.GetString("bind2_a");
                    KeyR2 = AppConfig.GetString("bind2_b");
                    break;
                case BindingZone.XY:
                    KeyL1 = AppConfig.GetString("bind_x", desktop ? BindPgD : BindX);
                    KeyR1 = AppConfig.GetString("bind_y", desktop ? BindPgU : BindY);
                    KeyL2 = AppConfig.GetString("bind2_x", BindScreenshot);
                    KeyR2 = AppConfig.GetString("bind2_y", BindOverlay);
                    break;
                case BindingZone.ViewMenu:
                    KeyL1 = AppConfig.GetString("bind_vb", BindVB);
                    KeyR1 = AppConfig.GetString("bind_mb", BindMB);
                    KeyL2 = AppConfig.GetString("bind2_vb");
                    KeyR2 = AppConfig.GetString("bind2_mb");
                    break;
                case BindingZone.M1M2:
                    KeyL1 = AppConfig.GetString("bind_m2", BindM2);
                    KeyR1 = AppConfig.GetString("bind_m1", BindM1);
                    KeyL2 = AppConfig.GetString("bind2_m2", BindM2);
                    KeyR2 = AppConfig.GetString("bind2_m1", BindM1);
                    break;
                default:
                    KeyL1 = AppConfig.GetString("bind_lt", desktop ? BindShiftTab : BindLT);
                    KeyR1 = AppConfig.GetString("bind_rt", desktop ? BindMouseR : BindRT);
                    KeyL2 = AppConfig.GetString("bind2_lt");
                    KeyR2 = AppConfig.GetString("bind2_rt");
                    break;
            }

            if (KeyL1 == "" && KeyR1 == "") return null;

            return ModeRecovery.Report(AsusHid.INPUT_ID,(byte)zone,DecodeBinding(KeyL1),DecodeBinding(KeyL2),
                DecodeBinding(KeyR1),DecodeBinding(KeyR2));

        }

        static private void SetTurbo()
        {
            byte[] turbo = new byte[64];
            turbo[0] = AsusHid.INPUT_ID;
            turbo[1] = 0xD1;
            turbo[2] = 0x0F;
            turbo[3] = 0x20;

            // offset = 4 + (zone - 1) * 4,  layout: [L1, L2, R1, R2]
            // value = ms / 50  (0 = off, 1 = 50ms, 2 = 100ms ... 10 = 500ms)
            void Z(int zone, string l1, string l2, string r1, string r2)
            {
                int o = 4 + (zone - 1) * 4;
                turbo[o] = (byte)(AppConfig.Get(l1, 0) / 50);
                turbo[o + 1] = (byte)(AppConfig.Get(l2, 0) / 50);
                turbo[o + 2] = (byte)(AppConfig.Get(r1, 0) / 50);
                turbo[o + 3] = (byte)(AppConfig.Get(r2, 0) / 50);
            }

            Z(1, "turbo_du", "turbo2_du", "turbo_dd", "turbo2_dd");
            Z(2, "turbo_dl", "turbo2_dl", "turbo_dr", "turbo2_dr");
            Z(3, "turbo_ls", "turbo2_ls", "turbo_rs", "turbo2_rs");
            Z(4, "turbo_lb", "turbo2_lb", "turbo_rb", "turbo2_rb");
            Z(5, "turbo_a", "turbo2_a", "turbo_b", "turbo2_b");
            Z(6, "turbo_x", "turbo2_x", "turbo_y", "turbo2_y");
            Z(7, "turbo_vb", "turbo2_vb", "turbo_mb", "turbo2_mb");
            Z(8, "turbo_m2", "turbo2_m2", "turbo_m1", "turbo2_m1");
            Z(9, "turbo_lt", "turbo2_lt", "turbo_rt", "turbo2_rt");

            AsusHid.WriteInput(turbo, null);
        }

        static void WakeUp()
        {
            AsusHid.InitInput();
        }

        static public void SetDeadzones()
        {
            AsusHid.WriteInput(new byte[] { AsusHid.INPUT_ID, 0xd1, 4, 4,
                (byte)AppConfig.Get("ls_min", 0),
                (byte)AppConfig.Get("ls_max", 100),
                (byte)AppConfig.Get("rs_min", 0),
                (byte)AppConfig.Get("rs_max", 100)
            }, null);

            AsusHid.WriteInput(new byte[] { AsusHid.INPUT_ID, 0xd1, 5, 4,
                (byte)AppConfig.Get("lt_min", 0),
                (byte)AppConfig.Get("lt_max", 100),
                (byte)AppConfig.Get("rt_min", 0),
                (byte)AppConfig.Get("rt_max", 100)
            }, null);

            AsusHid.WriteInput(new byte[] { AsusHid.INPUT_ID, 0xd1, 6, 2,
                (byte)AppConfig.Get("vibra", 100),
                (byte)AppConfig.Get("vibra", 100)
            }, null);

            if (AppConfig.IsXboxAlly()) AsusHid.WriteInput(new byte[] { AsusHid.INPUT_ID, 0xd1, 0x1c, 2,
                (byte)AppConfig.Get("vibra", 100),
                (byte)AppConfig.Get("vibra", 100)
            }, null);

        }

        public static void DisableXBoxController(bool disabled)
        {
            AsusHid.WriteInput([AsusHid.INPUT_ID, 0xD1, 0x0B, 0x01, disabled ? (byte)0x02 : (byte)0x01], $"ControllerDisabled: {disabled}");
        }

        public static void SetVibrationMode()
        {
            byte enhanced = (byte)(AppConfig.Is("vibra_enhanced") ? 1 : 0);
            AsusHid.WriteInput([AsusHid.INPUT_ID, 0xD1, 0x1F, 0x01, enhanced], $"VibrationEnhanced: {enhanced}");
        }

        private static readonly ModeRecovery modeRecovery=new();
        private static readonly object bindingGate=new();
        internal static void CancelModeRecovery()=>modeRecovery.Cancel();

        internal void RecoverModeShortcut()
        {
            if(!AppConfig.IsAlly() || settings.IsDisposed || settings.Disposing)return;
            if(settings.InvokeRequired){
                try{settings.BeginInvoke(RecoverModeShortcut);}catch(InvalidOperationException){ }
                return;
            }
            bool Allowed()=>!settings.IsDisposed && !settings.Disposing && _mode!=ControllerMode.Skip &&
                !AppConfig.Is("controller_disabled") && !AppConfig.Is(AppConfig.AntiCheatMode);
            if(!Allowed())return;
            int ticket=modeRecovery.Begin(Environment.TickCount64);
            if(ticket==0)return;
            _=RenewShortcutAsync();
            async Task RenewShortcutAsync(){
                try{
                    foreach(int delay in new[]{0,500,2000,5000}){
                        if(delay>0)await Task.Delay(delay);
                        if(!modeRecovery.Current(ticket)||!Allowed())return;
                        if(Program.inputDispatcher?.RenewModeShortcut()==true)return;
                    }
                    Logger.WriteLine("Controller shortcut unavailable after resume");
                }catch(Exception ex){Logger.Capture("Renew controller shortcut",ex);}
            }
            _=Task.Run(async ()=>{
                try{
                    bool ok=await modeRecovery.Restore(ticket,Allowed,()=>RestoreBindings(ticket),Task.Delay);
                    if(modeRecovery.Current(ticket) && Allowed())
                        Logger.WriteLine(ok?"Controller bindings restored after wake":"Controller unavailable after wake retries");
                }catch(Exception ex){Logger.Capture("Restore controller bindings",ex);}
            });
        }

        private static bool RestoreBindings(int ticket)
        {
            lock(bindingGate)
            lock(AsusHid.hidLock)
            {
                if(!modeRecovery.Current(ticket) || _mode==ControllerMode.Skip)return false;
                try{
                    // Reconnect to a fresh interface. A successful open does not guarantee
                    // that the firmware can already accept a binding after Modern Standby.
                    // Use the same Ally X product identity as PadBridge. Never use
                    // a plugged-in keyboard as proof the built-in controller is ready.
                    int[]? models=AppConfig.ContainsModel("RC72LA") ? [0x1b4c] : null;
                    var devices=AsusHid.FindDevices(AsusHid.INPUT_ID,models)
                        ?.Where(d=>d.GetMaxFeatureReportLength()>=50).Take(2).ToArray();
                    if(devices is not {Length:1})return false;
                    using var input=devices[0].Open();
                    int length=input.Device.GetMaxFeatureReportLength();
                    if(length<50)return false;
                    bool Write(byte[] report){
                        if(!modeRecovery.Current(ticket) || _mode==ControllerMode.Skip)return false;
                        var payload=new byte[length];
                        report.CopyTo(payload,0);
                        input.SetFeature(payload);
                        return true;
                    }
                    var selected=_mode==ControllerMode.Auto?_applyMode:_mode;
                    if(!Write([AsusHid.INPUT_ID,0xD1,0x01,0x01,(byte)selected]))return false;
                    _applyMode=selected;
                    foreach(var zone in Enum.GetValues<BindingZone>())
                        if(BindingReport(zone) is {} report && !Write(report))return false;
                    return true;
                }catch(Exception ex) when(ex is IOException or InvalidOperationException or UnauthorizedAccessException or TimeoutException){
                    return false;
                }
            }
        }

        public static void ApplyMode(ControllerMode applyMode = ControllerMode.Auto, bool init = false)
        {
            Task.Run(() =>
            {
                var applyClock = System.Diagnostics.Stopwatch.StartNew();

                if (applyMode == ControllerMode.Skip) return;

                HidStream? input = AsusHid.FindHidStream(AsusHid.INPUT_ID);
                int count = 0;

                while (input == null && count++ < 10)
                {
                    input = AsusHid.FindHidStream(AsusHid.INPUT_ID);
                    Thread.Sleep(500);
                }

                if (input == null)
                {
                    Logger.WriteLine($"Controller not found");
                    return;
                }

                input.Dispose();

                lock(bindingGate){
                if(!init && (_mode==ControllerMode.Skip ||
                    _mode!=ControllerMode.Auto && applyMode!=ControllerMode.Auto && applyMode!=_mode))return;
                if (applyMode != ControllerMode.Auto) _applyMode = applyMode;

                if (init)
                {
                    WakeUp();
                    DisableXBoxController(false);
                    InputDispatcher.SetBacklightAuto();
                }

                AsusHid.WriteInput([AsusHid.INPUT_ID, 0xD1, 0x01, 0x01, (byte)_applyMode], "Controller");

                BindZone(BindingZone.M1M2);
                BindZone(BindingZone.DPadUpDown);
                BindZone(BindingZone.DPadLeftRight);
                BindZone(BindingZone.StickClick);
                BindZone(BindingZone.Bumper);
                BindZone(BindingZone.AB);
                BindZone(BindingZone.XY);
                BindZone(BindingZone.ViewMenu);
                BindZone(BindingZone.Trigger);

                SetTurbo();
                SetDeadzones();
                if (AppConfig.IsXboxAlly()) SetVibrationMode();
                Logger.WriteLine($"Controller bindings applied in {applyClock.ElapsedMilliseconds} ms");

                if (init && AppConfig.Is("controller_disabled"))
                {
                    Thread.Sleep(500);
                    DisableXBoxController(true);
                }
                }

            });
        }

        public static void EmitStick(int stick, float x, float y)
        {
            byte[] r = new byte[64];
            r[0] = AsusHid.INPUT_ID;
            r[1] = 0xD1;
            r[2] = 0x15;
            r[3] = (byte)stick;   // 0 = left, 1 = right
            r[4] = 0x04;
            r[5] = 0x00;

            short sx = ToInt16(x);
            short sy = ToInt16(y);

            r[6] = (byte)((sx >> 8) & 0xFF);
            r[7] = (byte)(sx & 0xFF);
            r[8] = (byte)((sy >> 8) & 0xFF);
            r[9] = (byte)(sy & 0xFF);

            AsusHid.WriteInput(r, null);
        }

        static short ToInt16(float v)
        {
            if (v > 1f) v = 1f;
            if (v < -1f) v = -1f;
            return v <= -1f ? short.MinValue : (short)(v * 32767f);
        }

        private void SetMode(ControllerMode mode, bool init = false)
        {

            bool showMode = !init && _mode != mode;
            _mode = mode;
            AppConfig.Set("controller_mode", (int)mode);

            ApplyMode(mode, init);

            RefreshMonitoring();

            settings.VisualiseController(mode);
            if (showMode) Program.toast?.RunToast(mode.ToString(), ToastIcon.Controller);
        }


        public void ToggleModeHotkey()
        {
            if (!ModeRecovery.NextGamepad(_mode==ControllerMode.Gamepad,_mode==ControllerMode.Auto,_applyMode==ControllerMode.Gamepad))
            {
                SetMode(ControllerMode.Mouse);

            }
            else
            {
                SetMode(ControllerMode.Gamepad);

            }
        }

        public void ToggleMode()
        {
            switch (_mode)
            {
                case ControllerMode.Auto:
                    SetMode(ControllerMode.Gamepad);
                    break;
                case ControllerMode.Gamepad:
                    SetMode(ControllerMode.Mouse);
                    break;
                case ControllerMode.Mouse:
                    SetMode(ControllerMode.Skip);
                    break;
                case ControllerMode.Skip:
                    SetMode(ControllerMode.Auto);
                    break;
            }
        }

    }
}
