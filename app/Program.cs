using GHelper.Ally;
using GHelper.Battery;
using GHelper.Display;
using GHelper.Gpu;
using GHelper.Helpers;
using GHelper.Input;
using GHelper.Mode;
using GHelper.Overlay;
using GHelper.Peripherals;
using GHelper.USB;
using Microsoft.Win32;
using System.Diagnostics;
using System.Globalization;
using System.Reflection;
using System.Text;
using static NativeMethods;

namespace GHelper
{

    static class Program
    {
        public static NotifyIcon trayIcon;
        public static AsusACPI acpi;

        public static SettingsForm settingsForm;

        public static ModeControl modeControl;
        public static GPUModeControl gpuControl;
        public static AllyControl allyControl;
        public static ClamshellModeControl clamshellControl;

        public static ToastForm toast;

        public static HardwareOverlay? hardwareOverlay;

        public static IntPtr unRegPowerNotify, unRegPowerNotifyLid, unRegPowerNotifyEnergy, unRegSuspendResume;
        public static int WM_TASKBARCREATED = 0;

        private static long lastAuto;
        private static readonly object autoLock = new();

        public static InputDispatcher? inputDispatcher;

        // The main entry point for the application
        [STAThread]
        public static void Main(string[] args)
        {
            if (SettingsForm.RunMixerDefaultsGuard(args)) return;
            if (SettingsForm.RunAudioSetupWizard(args)) return;
            AppDomain.CurrentDomain.UnhandledException += (_, e) =>
            {
                if (e.ExceptionObject is Exception exception) Logger.Capture("Unhandled background exception", exception);
            };
            TaskScheduler.UnobservedTaskException += (_, e) =>
            {
                Logger.Capture("Unobserved task exception", e.Exception);
                e.SetObserved();
            };
            try
            {
                if (args.FirstOrDefault() == "--watch-tray")
                {
                    TrayRecovery.Watch(args, message => Logger.WriteLine(message));
                    return;
                }
                if (args is ["--pad-lease"]) { Library.PadBridge.Guard(); return; }
                Run(args);
            }
            catch (Exception ex)
            {
                Logger.Capture("Fatal application exception", ex);
                Environment.ExitCode = 1;
            }
        }

        private static int handlingUiFailure;
        private static int uiFailureCount;
        private static long uiFailureWindowStart;

        // One authoritative, thread-safe controller owns Side Hub visibility and lifecycle.
        internal static SideHubVisibilityController? SideHubVisibility;

        private static void Run(string[] args)
        {
            if (args is ["--genesis-adlx", var command])
            {
                Environment.ExitCode = AmdDriverSession.RunWorker(command);
                return;
            }
            bool restarting = args.Length > 0 && args[^1] == "--wait-for-tray-exit";
            if (restarting) args = args[..^1];
            if (Library.QuickResumeSession.RunGuard(args)) return;
            if (args.Length == 1 && args[0] == "provision-playstation")
            {
                try
                {
                    if (Streaming.PlayStationBackend.Find() == null)
                        Streaming.PlayStationBackend.InstallAsync(CancellationToken.None).GetAwaiter().GetResult();
                }
                catch (Exception ex) when (ex is IOException or HttpRequestException or UnauthorizedAccessException or OperationCanceledException or InvalidOperationException)
                {
                    Logger.WriteLine("PlayStation backend setup did not complete: " + ex.GetType().Name);
                    Environment.ExitCode = 1;
                }
                return;
            }
            if (args.Length == 1 && args[0] == "schedule-startup")
            {
                Environment.ExitCode = Startup.Schedule(false) && Startup.VerifyInstalledStartup() ? 0 : 1;
                return;
            }
            if (args.Length == 1 && args[0] == "remove-startup")
            {
                Environment.ExitCode = Startup.UnSchedule(false) ? 0 : 1;
                return;
            }
            if (args.Length >= 1 && args[0] == "axiom-agent")
            {
                // Independent, headless Axiom background engine: own process, own lifetime.
                Environment.ExitCode = GHelper.Intelligence.AxiomAgentRuntime.Run(args);
                return;
            }
            if (args.Length >= 1 && args[0] == "wake-ack-cache")
            {
                // Short-lived helper: synthesizes the cached wake acknowledgement with the
                // selected voice outside the long-lived microphone/wake-word agent process.
                Environment.ExitCode = GHelper.Intelligence.SpeechService.GenerateWakeAckCache(args);
                return;
            }
            var startupClock = Stopwatch.StartNew();
            Application.SetHighDpiMode(HighDpiMode.SystemAware);
            Application.SetUnhandledExceptionMode(UnhandledExceptionMode.CatchException);
            Application.ThreadException += (_, e) =>
            {
                if (Interlocked.Exchange(ref handlingUiFailure, 1) != 0) return;
                try
                {
                    Logger.Capture("UI exception contained", e.Exception);
                    WinXoticHealth.Report("UI thread", "Degraded", WinXoticHealth.Cause(e.Exception));
                    try { settingsForm?.ResetHudAfterFailure(); }
                    catch (Exception resetError) { Logger.WriteLine("HUD recovery failed: " + resetError.GetType().Name); }
                    long now = Environment.TickCount64;
                    if (now - uiFailureWindowStart > 60_000) { uiFailureWindowStart = now; uiFailureCount = 0; }
                    uiFailureCount++;
                    if (uiFailureCount >= 5)
                    {
                        // Repeated failures in one minute: stop with the original exception captured.
                        Logger.WriteLine("UI exception circuit breaker reached; exiting");
                        Environment.ExitCode = 1;
                        try { Application.Exit(); }
                        finally { Application.ExitThread(); }
                    }
                }
                finally
                {
                    Interlocked.Exchange(ref handlingUiFailure, 0);
                }
            };
            Application.EnableVisualStyles();
            Application.SetDefaultFont(GHelper.UI.CosmicTypography.Body);

            string action = "";
            if (args.Length > 0) action = args[0];

            if (action == "charge")
            {
                Charge();
                return;
            }
            using var instance = new TrayInstance(MixerLaunchGuard.TrayName);
            if (!instance.Acquire(action, restarting))
            {
                if (restarting) Logger.WriteLine("Tray restart timed out waiting for shutdown.");
                return;
            }

            bool recovering = action == "--recovered";
            int retries = recovering && args.Length == 2 && int.TryParse(args[1], out int n) ? Math.Clamp(n, 0, 2) : 0;
            if (AppConfig.IsNotFalse("tray_crash_recovery"))
            {
                try { TrayRecovery.Arm(retries); }
                catch (Exception ex) { Logger.WriteLine("Tray recovery unavailable: " + ex.GetType().Name); }
            }
            if (recovering) Logger.WriteLine($"Tray recovered in background, attempt {retries}");
            bool backgroundStartup = action == "startup";
            StartupMouseControlRequested = backgroundStartup && AppConfig.Get("startup_mouse_control", 0) == 1;
            if (backgroundStartup)
            {
                // Start each sign-in with the overlay off, including after a display wake.
                if (AppConfig.IsOverlay()) AppConfig.Set("overlay", 0);
            }
            if (StartupMouseControlRequested) Logger.WriteLine("Startup mouse control: requested before interface initialization");

            string language = AppConfig.GetString("language");
            try
            {
                if (language != null && language.Length > 0)
                    Thread.CurrentThread.CurrentUICulture = CultureInfo.GetCultureInfo(language);
                else
                {
                    var culture = CultureInfo.CurrentUICulture;
                    if (culture.ToString() == "kr") culture = CultureInfo.GetCultureInfo("ko");
                    Thread.CurrentThread.CurrentUICulture = culture;
                }
            } catch
            {
                Logger.WriteLine("Unknown Language: " + language);
            }

            Logger.WriteLine("----------------------");
            Logger.WriteLine("App launched: " + AppConfig.GetModel() + " :" + Assembly.GetExecutingAssembly().GetName().Version.ToString() + CultureInfo.CurrentUICulture + (ProcessHelper.IsUserAdministrator() ? "." : ""));

            var restoreGame = recovering ? SettingsForm.CaptureStartupFocus() : null;
            settingsForm = new SettingsForm();
            SideHubVisibility = new SideHubVisibilityController(settingsForm);
            modeControl = new ModeControl();
            gpuControl = new GPUModeControl(settingsForm);
            allyControl = new AllyControl(settingsForm);
            clamshellControl = new ClamshellModeControl();
            toast = new ToastForm();

            hardwareOverlay = new HardwareOverlay();

            CleanupLegacyFiles();

            var startCount = AppConfig.Get("start_count") + 1;
            AppConfig.Set("start_count", startCount);
            Logger.WriteLine("Start Count: " + startCount);

            acpi = new AsusACPI();

            if (!acpi.IsConnected() && AppConfig.IsASUS() && !AppConfig.IsDesktop())
            {
                DialogResult dialogResult = GHelper.UI.ScreenNavigation.Message(Program.settingsForm, Properties.Strings.ACPIError, Properties.Strings.StartupError, MessageBoxButtons.YesNo);
                if (dialogResult == DialogResult.Yes)
                {
                    Process.Start(new ProcessStartInfo("https://www.asus.com/support/FAQ/1047338/") { UseShellExecute = true });
                }

                Application.Exit();
                return;
            }

            ProcessHelper.KillSmartDisplayControl();
            AsusService.StopOnStartup();

            HardwareControl.RecreateGpuControl();

            trayIcon = new NotifyIcon
            {
                Text = "WinXotic Genesis",
                Icon = UI.WinXoticBrand.CreateTrayIcon(UI.RForm.CosmicAccents[0]),
                Visible = true
            };

            var trayRetry = new System.Windows.Forms.Timer { Interval = 5000 };
            trayRetry.Tick += (_, _) => { trayRetry.Dispose(); trayIcon.Visible = false; trayIcon.Visible = true; };
            trayRetry.Start();

            WM_TASKBARCREATED = RegisterWindowMessage("TaskbarCreated");
            Logger.WriteLine($"Tray Icon: {trayIcon.Visible} | {WM_TASKBARCREATED}");

            Modes.InitFullSpeed();
            settingsForm.SetContextMenu();
            trayIcon.MouseClick += TrayIcon_MouseClick;
            trayIcon.MouseMove += TrayIcon_MouseMove;


            inputDispatcher = new InputDispatcher();
            Logger.WriteLine($"Startup timing: input hotkeys ready in {startupClock.ElapsedMilliseconds} ms");
            if (AppConfig.IsAlly())
            {
                // Controller mode and paddle/stick bindings start before heavyweight UI setup.
                allyControl.Init();
                controllerInitialized = true;
                Logger.WriteLine($"Startup timing: controller mode requested in {startupClock.ElapsedMilliseconds} ms");
            }

            settingsForm.InitAura();
            settingsForm.InitMatrix();

            ScreenControl.InitScreen();

            var recovery = PowerNative.RecoverTemporaryBoost();
            if (recovery != BoostRecoveryResult.None)
            {
                bool restored = recovery == BoostRecoveryResult.Restored;
                WinXoticHealth.Report("Temporary boost recovery", restored ? "Healthy" : "Action required",
                    restored ? "Interrupted session reconciled against the active plan." :
                    recovery == BoostRecoveryResult.Review
                        ? "Verify AC and battery values. Preserve and move boost.review.json from the local WinXotic Recovery folder after review."
                        : "Check for a running WinXotic session or unavailable local recovery storage. Verify AC and battery settings.");
            }
            SettingsForm.RestoreDownloadPowerProfile(initialize: true);
            // Preserve recovered AC/DC values and leave ambiguous plans alone during startup.
            modeControl.PreserveStartupBoost = recovery != BoostRecoveryResult.None;
            try { SetAutoModes(init: true); }
            finally { modeControl.PreserveStartupBoost = false; }

            powerSettleTimer.Elapsed += OnPowerSettled;

            // Subscribing for system power change events
            SystemEvents.PowerModeChanged += SystemEvents_PowerModeChanged;
            SystemEvents.UserPreferenceChanged += SystemEvents_UserPreferenceChanged;

            SystemEvents.SessionSwitch += SystemEvents_SessionSwitch;
            SystemEvents.SessionEnding += SystemEvents_SessionEnding;

            clamshellControl.RegisterDisplayEvents();
            clamshellControl.ToggleLidAction();

            // Subscribing for monitor power on events
            unRegPowerNotify = NativeMethods.RegisterPowerSettingNotification(settingsForm.Handle, PowerSettingGuid.ConsoleDisplayState, NativeMethods.DEVICE_NOTIFY_WINDOW_HANDLE);
            unRegPowerNotifyLid = NativeMethods.RegisterPowerSettingNotification(settingsForm.Handle, PowerSettingGuid.LIDSWITCH_STATE_CHANGE, NativeMethods.DEVICE_NOTIFY_WINDOW_HANDLE);
            unRegPowerNotifyEnergy = NativeMethods.RegisterPowerSettingNotification(settingsForm.Handle, PowerSettingGuid.EnergySaverStatus, NativeMethods.DEVICE_NOTIFY_WINDOW_HANDLE);
            unRegSuspendResume = NativeMethods.RegisterSuspendResumeNotification(settingsForm.Handle, NativeMethods.DEVICE_NOTIFY_WINDOW_HANDLE);


            Task task = Task.Run(() =>
            {
                PeripheralsProvider.DetectAllAsusMice();
                PeripheralsProvider.DetectAllAsusKeyboards();
                PeripheralsProvider.DetectAllAsusHeadsets();
                Peripherals.Mouse.Models.StrixArion.Detect();
            });
            PeripheralsProvider.RegisterForDeviceEvents();

            if (action is not ("console" or "hud") && !backgroundStartup && !recovering && (Environment.CurrentDirectory.Trim('\\') == Application.StartupPath.Trim('\\') || action.Length > 0))
            {
                SettingsToggle(false);
            }

            switch (action)
            {
                case "cpu":
                    Startup.ReScheduleAdmin();
                    settingsForm.FansToggle();
                    break;
                case "gpu":
                    Startup.ReScheduleAdmin();
                    settingsForm.FansToggle(1);
                    break;
                case "services":
                    settingsForm.ExtraToggle();
                    settingsForm.extraForm?.ServiesToggle();
                    break;
                case "uv":
                    Startup.ReScheduleAdmin();
                    settingsForm.FansToggle(2);
                    modeControl.SetRyzen();
                    break;
                case "colors":
                    Task.Run(async () =>
                    {
                        await ColorProfileHelper.InstallProfile();
                        settingsForm.Invoke(delegate
                        {
                            settingsForm.InitVisual();
                        });
                    });
                    break;
                default:
                    if (action != "preview" && WinXoticVersion.Channel == "Stable") Task.Run(Startup.StartupCheck);
                    break;
            }

            Task.Run(() =>
            {
                settingsForm.VisualiseArmoury(AsusService.IsArmouryRunning());
            });

            if (AppConfig.IsOverlay())
                hardwareOverlay?.StartOverlay();

            Logger.WriteLine($"Startup timing: interfaces ready in {startupClock.ElapsedMilliseconds} ms");
            WinXoticHealth.Report("Application lifecycle", "Healthy", "Startup initialization completed");
            Application.ApplicationExit += OnExit;
            settingsForm.InitializeSetups();
            if (AppConfig.IsAlly() && AppConfig.Is("verified_pad_bridge")) Library.PadBridge.Start();
            settingsForm.StartBackgroundAxiom();
            Library.MediaDependencies.StartMaintenance();
            if (action == "console")
            {
                Application.Idle += OpenConsoleAtStartup;
            }
            if (action == "hud")
            {
                Application.Idle += OpenHudAtStartup;
            }
            var ui = SynchronizationContext.Current as WindowsFormsSynchronizationContext ?? new WindowsFormsSynchronizationContext();
            using var heartbeat = new System.Windows.Forms.Timer { Interval = 2000 };
            heartbeat.Tick += (_, _) => TrayRecovery.Heartbeat();
            TrayRecovery.Heartbeat();
            heartbeat.Start();
            if (recovering && Environment.GetEnvironmentVariable("WINXOTIC_RECOVER_PULSE") == "1")
            {
                Environment.SetEnvironmentVariable("WINXOTIC_RECOVER_PULSE", null);
                if (AppConfig.IsAlly() && allyControl is { IsAutoTdpActive: false } && !AppConfig.Is(AppConfig.AntiCheatMode))
                    allyControl.ToggleAutoTDP();
            }
            using var gamingPriority = new GamingPriority();
            instance.Listen(ui, () => SideHubVisibility?.Open("activation"),
                () => settingsForm.OpenFullscreenLibrary(), settingsForm.ActivateIntegratedMixer);
            if (restoreGame != null)
            {
                restoreGame();
                var timer = new System.Windows.Forms.Timer { Interval = 1000 };
                int remaining = 4;
                timer.Tick += (_, _) =>
                {
                    if (!settingsForm.Visible) restoreGame();
                    if (settingsForm.Visible || --remaining == 0) timer.Dispose();
                };
                timer.Start();
            }
            Application.Run();
        }


        private static void OpenHudAtStartup(object? sender, EventArgs e)
        {
            Application.Idle -= OpenHudAtStartup;
            try
            {
                if (SideHubVisibility is { } visibility) visibility.Open("hud-startup");
                else
                {
                    var screen = Screen.PrimaryScreen ?? Screen.FromControl(settingsForm);
                    settingsForm.DockHud(screen);
                    settingsForm.PrepareHudShow(false);
                    settingsForm.Show();
                    settingsForm.ShowAll();
                }
                Logger.WriteLine("HUD startup: side hub shown");
            }
            catch (Exception ex) { Logger.WriteLine("HUD startup: " + ex.Message); }
        }

        private static void OpenConsoleAtStartup(object? sender, EventArgs e)
        {
            Application.Idle -= OpenConsoleAtStartup;
            try { settingsForm.OpenFullscreenLibrary(showStartup: true); }
            catch (Exception ex) { Logger.WriteLine("Console startup: " + ex.Message); }
        }

        private static void SystemEvents_SessionEnding(object sender, SessionEndingEventArgs e)
        {
            gpuControl.StandardModeFix();
            modeControl.ShutdownReset();
            BatteryControl.AutoBattery();
            InputDispatcher.ShutdownStatusLed();
            XGM.NotifyShutdown();
        }

        private static void SystemEvents_SessionSwitch(object sender, SessionSwitchEventArgs e)
        {
            if (e.Reason == SessionSwitchReason.SessionLogon || e.Reason == SessionSwitchReason.SessionUnlock || e.Reason == SessionSwitchReason.ConsoleConnect)
            {
                Logger.WriteLine("Session:" + e.Reason.ToString());
                ProcessHelper.KillSmartDisplayControl();
                bool wasLocked = Aura.sessionLock;
                Aura.sessionLock = false;
                if (!AppConfig.Is("skip_aura")) Aura.ApplyAura();
                Task.Delay(2000).ContinueWith(_ =>
                {
                    ScreenControl.AutoScreen();
                    if (!wasLocked) return;
                    if (Math.Abs(DateTimeOffset.Now.ToUnixTimeMilliseconds() - lastAuto) < 10000) return;
                    modeControl.AutoCPUTemp();
                });
            }
            if (e.Reason == SessionSwitchReason.SessionLock)
            {
                Logger.WriteLine("Session:" + e.Reason.ToString());
                Aura.sessionLock = true;
            }
        }

        static void SystemEvents_UserPreferenceChanged(object sender, UserPreferenceChangedEventArgs e)
        {

            switch (e.Category)
            {
                case UserPreferenceCategory.General:
                    if (!settingsForm.InitTheme()) return;

                    Debug.WriteLine("Theme Changed");
                    settingsForm.InitContextMenuTheme();
                    settingsForm.VisualiseIcon(true);
                    settingsForm.VisualiseFnLock();
                    settingsForm.VisualiseBatteryFull();

                    if (settingsForm.fansForm is not null && settingsForm.fansForm.Text != "")
                        settingsForm.fansForm.InitTheme();

                    if (settingsForm.extraForm is not null && settingsForm.extraForm.Text != "")
                        settingsForm.extraForm.InitTheme();

                    if (settingsForm.updatesForm is not null && settingsForm.updatesForm.Text != "")
                        settingsForm.updatesForm.InitTheme();

                    if (settingsForm.matrixForm is not null && settingsForm.matrixForm.Text != "")
                        settingsForm.matrixForm.InitTheme();

                    if (settingsForm.handheldForm is not null && settingsForm.handheldForm.Text != "")
                        settingsForm.handheldForm.InitTheme();

                    break;
            }
        }



        private static bool controllerInitialized;
        public static bool StartupMouseControlRequested { get; private set; }

        public static bool SetAutoModes(bool powerChanged = false, bool init = false, bool wakeup = false)
        {
            int skipDelay = wakeup ? 10000 : 3000;

            if (init) gpuControl.CaptureNvBootState();

            lock (autoLock)
            {
                if (Math.Abs(DateTimeOffset.Now.ToUnixTimeMilliseconds() - lastAuto) < skipDelay) return false;
                lastAuto = DateTimeOffset.Now.ToUnixTimeMilliseconds();
            }

            currentSource = ReadPowerSource();
            Logger.WriteLine("AutoSetting for " + SystemInformation.PowerStatus.PowerLineStatus.ToString());

            BatteryControl.AutoBattery(init);
            if (init) InputDispatcher.InitScreenpad();
            DynamicLightingHelper.Init();
            ScreenControl.InitOptimalBrightness();

            inputDispatcher.Init();
            //HardwareControl.ReadSensors(true);

            modeControl.AutoPerformance(powerChanged);

            if (powerChanged) settingsForm.matrixControl.SetMatrix(true);
            else settingsForm.matrixControl.SetDevice(true);
            InputDispatcher.InitStatusLed();
            if (init) NumberPad.Init();
            XGM.Init();

            if (AppConfig.IsAlly())
            {
                if (!controllerInitialized) allyControl.Init();
                controllerInitialized = true;
            }
            else
            {
                InputDispatcher.AutoKeyboard();
            }

            bool switched = gpuControl.AutoGPUMode(delay: 1000);
            if (!switched)
            {
                gpuControl.InitGPUMode();
                if (init) gpuControl.CheckStandardHalfState();
                ScreenControl.AutoScreen();
            }

            ScreenControl.InitMiniled();
            VisualControl.InitBrightness();

            return true;
        }

        public enum PowerSource { Battery, Barrel, USBC }

        public static PowerSource currentSource = PowerSource.Battery;
        private static PowerLineStatus lastLineStatus = SystemInformation.PowerStatus.PowerLineStatus;
        private static readonly System.Timers.Timer powerSettleTimer = new() { AutoReset = false };

        public static PowerSource ReadPowerSource()
        {
            if (SystemInformation.PowerStatus.PowerLineStatus != PowerLineStatus.Online)
                return PowerSource.Battery;

            int chargerMode = acpi?.DeviceGet(AsusACPI.ChargerMode) ?? 0;
            if (chargerMode > 0 && (chargerMode & AsusACPI.ChargerBarrel) == 0)
                return PowerSource.USBC;

            return PowerSource.Barrel;
        }

        public static bool usbcProfile = AppConfig.Is("usbc_profile");

        public static int PerformanceKey() =>
            usbcProfile ? (int)ReadPowerSource() : (int)SystemInformation.PowerStatus.PowerLineStatus;

        public static void SchedulePowerCheck()
        {
            if (AppConfig.Is("disable_power_event")) return;
            powerSettleTimer.Interval = Math.Max(AppConfig.Get("charger_delay"), 2000);
            powerSettleTimer.Stop();
            powerSettleTimer.Start();
        }

        private static void OnPowerSettled(object? sender, System.Timers.ElapsedEventArgs e)
        {
            PowerSource source = ReadPowerSource();
            if (source == currentSource) return;

            Logger.WriteLine($"Power source: {currentSource} -> {source}");
            currentSource = source;
            SetAutoModes(powerChanged: true);
        }

        public static void OnChargerEvent() => SchedulePowerCheck();

        private static void SystemEvents_PowerModeChanged(object sender, PowerModeChangedEventArgs e)
        {
            if (e.Mode == PowerModes.Suspend)
            {
                settingsForm?.SleepSnapshot();
                Logger.WriteLine("Power Mode Changed:" + e.Mode.ToString());
                gpuControl.StandardModeFix();
                modeControl.ShutdownReset();
                InputDispatcher.ShutdownStatusLed();
                XGM.NotifyShutdown();
                return;
            }

            PowerLineStatus status = SystemInformation.PowerStatus.PowerLineStatus;
            if (status != lastLineStatus)
            {
                lastLineStatus = status;
                Logger.WriteLine($"Power Mode {e.Mode}: {status}");
            }

            SchedulePowerCheck();
            if (e.Mode == PowerModes.Resume) settingsForm?.WakeCheck();
        }

        public static void SettingsToggle(bool checkForFocus = true, bool trayClick = false)
        {
            if (settingsForm == null || settingsForm.IsDisposed || settingsForm.Disposing) return;
            if (SideHubVisibility is { } visibility)
            {
                visibility.Toggle(trayClick ? "tray" : "hud-button", checkForFocus, trayClick);
                return;
            }
            // Defensive fallback if visibility was never initialized.
            settingsForm.HideAll();
        }

        static void TrayIcon_MouseClick(object? sender, MouseEventArgs e)
        {
            if (e.Button == MouseButtons.Left)
                SettingsToggle(trayClick: true);
            else if (e.Button == MouseButtons.Right && !UI.ScreenNavigation.HasChildRoute(settingsForm))
                settingsForm.OpenTrayActions();

        }

        static void TrayIcon_MouseMove(object? sender, MouseEventArgs e)
        {
            settingsForm.RefreshSensors();
        }

        static void OnExit(object sender, EventArgs e)
        {
            WinXoticHealth.Report("Application lifecycle", "Healthy", "Shutdown started");
            Library.PadBridge.Stop();
            settingsForm?.EndSetups();
            if (allyControl?.IsAutoTdpActive == true) modeControl.ShutdownReset();
            try { SideHubVisibility?.Dispose(); } catch { }
            SideHubVisibility = null;
            // Closing or quitting WinXotic never stops the independent Axiom background agent.
            if (!GHelper.Intelligence.AxiomBridge.RemoteActive)
                try { GHelper.Intelligence.IntelligenceService.Shared.ExitBackgroundHost(); } catch { }
            AppConfig.Flush();
            if (trayIcon is not null)
            {
                trayIcon.Visible = false;
                trayIcon.Dispose();
            }

            PeripheralsProvider.UnregisterForDeviceEvents();
            clamshellControl.UnregisterDisplayEvents();
            NativeMethods.UnregisterPowerSettingNotification(unRegPowerNotify);
            NativeMethods.UnregisterPowerSettingNotification(unRegPowerNotifyLid);
            NativeMethods.UnregisterPowerSettingNotification(unRegPowerNotifyEnergy);
            NativeMethods.UnregisterSuspendResumeNotification(unRegSuspendResume);
        }

        static void Charge()
        {
            if (AppConfig.IsZ13())
            {
                AsusHid.Write([
                    Encoding.ASCII.GetBytes("]ASUS Tech.Inc."),
                    [AsusHid.AURA_ID, 0xC0, 0x03, 0x01]
                ], "Init");
            }

            try
            {
                int limit = AppConfig.Get("charge_limit");
                acpi = new AsusACPI();
                if (limit > 0 && limit < 100)
                {
                    Logger.WriteLine($"------- Startup Battery Limit {limit} -------");
                    if (acpi.IsConnected()) acpi.DeviceSet(AsusACPI.BatteryLimit, limit, "Limit");
                    else AsusACPI.DeviceSetWmi(AsusACPI.BatteryLimit, limit);
                }
            }
            catch (Exception ex)
            {
                Logger.WriteLine("Startup Battery Limit Error: " + ex.Message);
            }

            try
            {
                InputDispatcher.StartupBacklight();
            }
            catch (Exception ex)
            {
                Logger.WriteLine($"Startup Backlight: {ex.Message}");
            }

            Application.Exit();
        }

        static void CleanupLegacyFiles()
        {
            string appDir = Path.GetDirectoryName(Application.ExecutablePath) ?? "";
            string[] legacyFiles = ["WinRing0x64.sys", "WinRing0x64.dll"];

            foreach (string fileName in legacyFiles)
            {
                string filePath = Path.Combine(appDir, fileName);
                if (File.Exists(filePath))
                {
                    try
                    {
                        File.Delete(filePath);
                        Logger.WriteLine($"Deleted legacy file: {fileName}");
                    }
                    catch (Exception ex)
                    {
                        Logger.WriteLine($"Failed to delete legacy file {fileName}: {ex.Message}");
                    }
                }
            }
        }

    }
}
