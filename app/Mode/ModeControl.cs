using GHelper.Gpu.NVidia;
using GHelper.Helpers;
using GHelper.USB;
using PawnIO;

namespace GHelper.Mode
{
    public class ModeControl
    {

        static SettingsForm settings = Program.settingsForm;

        private static bool customFans = false;
        private static int customPower = 0;
        internal static int AppliedPowerTarget => Volatile.Read(ref customPower);

        private int _cpuUV = 0;
        private int _igpuUV = 0;
        private int _cpuTemp = CpuInfo.DefaultTemp;
        private bool _ryzenPower = false;

        private static RyzenSmuService? _smu;
        private static readonly object _smuLock = new();

        private static RyzenSmuService? GetSmu()
        {
            lock (_smuLock)
            {
                if (_smu != null && _smu.IsInitialized) return _smu;
                _smu?.Dispose();
                _smu = new RyzenSmuService();
                if (!_smu.Initialize(System.Reflection.Assembly.GetExecutingAssembly()))
                {
                    _smu.Dispose();
                    _smu = null;
                }
                else
                {
                    Logger.WriteLine($"SMU Init: {_smu.CpuCodeName} ({_smu.Family}), SMU v{_smu.SmuVersion >> 16}.{(_smu.SmuVersion >> 8) & 0xFF}.{_smu.SmuVersion & 0xFF}");
                }
                return _smu;
            }
        }

        public static bool IsPawnAvailable()  => GetSmu() != null;
        public static bool IsPawnInstalled()   => RyzenSmuService.IsPawnInstalled();

        static System.Timers.Timer? reapplyTimer;
        static System.Timers.Timer modeToggleTimer = default!;
        static CancellationTokenSource _modeCts = new();
        static Task _modeTask = Task.CompletedTask;

        public ModeControl()
        {
            int reapplyTime = AppConfig.Get("reapply_time", IsReapplyTempRequired() ? 30 : 0);
            if (reapplyTime > 0)
            {
                reapplyTimer = new System.Timers.Timer(reapplyTime * 1000);
                reapplyTimer.Elapsed += ReapplyTimer_Elapsed;
            }
        }

        // Cezanne/Rembrandt (Renoir) + Phoenix/HawkPoint (Mobile) silently reset temp limit under load.
        private static bool IsReapplyTempRequired()
        {
            var smu = GetSmu();
            return smu != null && smu.Family is CpuFamily.Renoir or CpuFamily.Mobile;
        }

        private static bool IsReapplyRyzenRequired()
        {
            var smu = GetSmu();
            return smu != null && smu.Family is CpuFamily.Raphael;
        }

        private static void SetReapplyEnabled(bool enabled)
        {
            if (reapplyTimer != null) reapplyTimer.Enabled = enabled;
        }


        private void ReapplyTimer_Elapsed(object? sender, System.Timers.ElapsedEventArgs e)
        {
            SetCPUTemp(AppConfig.GetMode("cpu_temp"));
            SetRyzenPower();
        }

        public void WaitForApply()
        {
            try { _modeTask.Wait(5000); } catch { }
        }

        public void AutoPerformance(bool powerChanged = false)
        {
            // Pulse reads the live power source on each sample. Keep it through AC transitions.
            if (powerChanged && Program.allyControl?.IsAutoTdpActive == true) return;
            int mode = AppConfig.Get("performance_" + Program.PerformanceKey());
            Logger.WriteLine($"{Program.currentSource} Performance Mode: {Modes.GetName(mode == -1 ? Modes.SavedMode() : mode)}");

            if (mode != -1)
                SetPerformanceMode(mode, powerChanged);
            else
                SetPerformanceMode(Modes.SavedMode());
        }


        public void ResetPerformanceMode()
        {
            ResetRyzen();

            Program.acpi.SetPerformanceMode(Modes.GetCurrentBase());

            // Default power mode
            AppConfig.RemoveMode("powermode");
            PowerNative.SetPowerMode(Modes.GetCurrentBase());
        }

        public void Toast()
        {
            Program.toast.RunToast(Modes.GetCurrentName(), SystemInformation.PowerStatus.PowerLineStatus == PowerLineStatus.Online ? ToastIcon.Charger : ToastIcon.Battery);
        }

        internal bool PreserveStartupBoost { get; set; }
        private bool temporaryBoost;

        internal IDisposable? BorrowProfile(int profile) =>
            Modes.Temporary.Borrow(profile, Modes.SavedMode, Modes.Exists,
                (before, requested) =>
                {
                    if (Modes.Temporary.Current.HasValue)
                        temporaryBoost = PowerNative.BeginTemporaryBoost();
                    ApplyMode(before, requested, false, false);
                }, ReleaseTemporaryBoost);

        private void ReleaseTemporaryBoost()
        {
            if (!temporaryBoost) return;
            temporaryBoost = false;
            if (!PowerNative.EndTemporaryBoost())
                WinXoticHealth.Report("CPU Boost", "Action required", "Verify the active plan and AC and battery values after ending the temporary profile.");
        }

        public void SetPerformanceMode(int mode = -1, bool notify = false)
        {
            int oldMode = Modes.GetCurrent();
            bool persist = mode >= 0 || Modes.Temporary.Current == null;
            ApplyMode(oldMode, mode < 0 ? oldMode : mode, notify, persist);
        }

        private void ApplyMode(int oldMode, int mode, bool notify, bool persist)
        {
            GHelper.Ally.SessionReport.Note($"Profile {oldMode} → {mode}");

            if (!Modes.Exists(mode)) mode = 0;

            Program.allyControl?.StopPulse();
            settings.ShowMode(mode);

            if (persist) Modes.SetCurrent(mode);

            _modeCts.Cancel();
            _modeCts = new CancellationTokenSource();
            var ct = _modeCts.Token;

            _modeTask = Task.Run(async () =>
            {
                try
                {
                    bool reset = AppConfig.IsResetRequired() && (Modes.GetBase(oldMode) == Modes.GetBase(mode)) && customPower > 0 && !AppConfig.IsApplyPower();

                    customFans = false;
                    customPower = 0;

                    SetModeLabel();

                    // Workaround for not properly resetting limits on G14 2024
                    if (reset)
                    {
                        Program.acpi.DeviceSet(AsusACPI.PerformanceMode, (Modes.GetBase(oldMode) != 1) ? AsusACPI.PerformanceTurbo : AsusACPI.PerformanceBalanced, "ModeReset");
                        await Task.Delay(TimeSpan.FromMilliseconds(1500), ct);
                    }

                    ct.ThrowIfCancellationRequested();

                    if (AppConfig.Is("status_mode")) Program.acpi.DeviceSet(AsusACPI.StatusMode, [0x00, Modes.GetBase(mode) == AsusACPI.PerformanceSilent ? (byte)0x02 : (byte)0x03], "StatusMode");
                    Program.acpi.SetPerformanceMode(AppConfig.IsManualModeRequired() ? AsusACPI.PerformanceManual : Modes.GetBase(mode));

                    SetGPUClocks();

                    await Task.Delay(TimeSpan.FromMilliseconds(100), ct);
                    ct.ThrowIfCancellationRequested();
                    AutoFans();
                    await Task.Delay(TimeSpan.FromMilliseconds(1000), ct);
                    ct.ThrowIfCancellationRequested();
                    AutoPower();
                    ct.ThrowIfCancellationRequested();
                    TdpTelemetry.Invalidate();
                    if (!settings.IsDisposed && settings.IsHandleCreated)
                        settings.BeginInvoke(() => settings.RefreshSensors(true));
                    
                    var command = AppConfig.GetModeString("mode_command");
                    if (command is not null)
                    {   Logger.WriteLine("Running mode command: " + command);
                        RestrictedProcessHelper.RunAsRestrictedUser(command);
                    }
                }
                catch (OperationCanceledException)
                {
                    Logger.WriteLine($"SetPerformanceMode cancelled (mode {mode})");
                }
                catch (Exception ex)
                {
                    Logger.WriteLine($"SetPerformanceMode failed (mode {mode}): {ex.Message}");
                }
            }, ct);

            if (notify) Toast();

            if (!AppConfig.Is("skip_powermode"))
            {
                // Windows power mode
                if (AppConfig.GetModeString("powermode") is not null)
                    PowerNative.SetPowerMode(AppConfig.GetModeString("powermode"));
                else
                    PowerNative.SetPowerMode(Modes.GetBase(mode));

                if (AppConfig.IsAutoASPM()) PowerNative.SetBalancedASPM();
                if (AppConfig.IsAutoStandbyNetworking()) PowerNative.SetConnectivityInStandby();
            }

            // CPU Boost setting override
            int boost = AppConfig.GetMode("auto_boost");
            if (!PreserveStartupBoost && boost != -1 && (persist || temporaryBoost))
                PowerNative.SetCPUBoost(boost);
            else if (boost != -1 && Modes.Temporary.Current.HasValue)
                WinXoticHealth.Report("Temporary boost recovery", "Action required",
                    "Temporary boost skipped. Verify the active plan, both boost values and local WinXotic recovery storage.");

            settings.FansInit();
        }


        private void ModeToggleTimer_Elapsed(object? sender, System.Timers.ElapsedEventArgs e)
        {
            modeToggleTimer.Stop();
            Logger.WriteLine($"Hotkey mode: {Modes.GetCurrent()}");
            SetPerformanceMode();

        }

        public void CyclePerformanceMode(bool back = false)
        {
            int delay = AppConfig.Get("mode_delay", 1000);

            if (modeToggleTimer is null)
            {
                modeToggleTimer = new System.Timers.Timer(delay);
                modeToggleTimer.Elapsed += ModeToggleTimer_Elapsed;
            }

            modeToggleTimer.Stop();
            modeToggleTimer.Start();
            Modes.SetCurrent(Modes.GetNext(back));
            Toast();
        }

        public void AutoFans(bool force = false)
        {
            customFans = false;

            if (AppConfig.IsApplyFans() || force)
            {

                bool xgmFan = false;
                if (AppConfig.Is("xgm_fan"))
                {
                    XGM.SetFan(AppConfig.GetFanConfig(AsusFan.XGM));
                    xgmFan = Program.acpi.IsXGConnected();
                }

                int cpuResult = Program.acpi.SetFanCurve(AsusFan.CPU, AppConfig.GetFanConfig(AsusFan.CPU));
                int gpuResult = Program.acpi.SetFanCurve(AsusFan.GPU, AppConfig.GetFanConfig(AsusFan.GPU));

                if (AppConfig.Is("mid_fan"))
                    Program.acpi.SetFanCurve(AsusFan.Mid, AppConfig.GetFanConfig(AsusFan.Mid));


                // Alternative way to set fan curve
                if (cpuResult != 1 || gpuResult != 1)
                {
                    cpuResult = Program.acpi.SetFanRange(AsusFan.CPU, AppConfig.GetFanConfig(AsusFan.CPU));
                    gpuResult = Program.acpi.SetFanRange(AsusFan.GPU, AppConfig.GetFanConfig(AsusFan.GPU));

                    // Something went wrong, resetting to default profile
                    if (cpuResult != 1 || gpuResult != 1)
                    {
                        Program.acpi.DeviceSet(AsusACPI.PerformanceMode, Modes.GetCurrentBase(), "Reset Mode");
                        settings.LabelFansResult("Model doesn't support custom fan curves");
                    }
                }
                else
                {
                    settings.LabelFansResult("");
                    customFans = true;
                }

                int hystUp = AppConfig.GetMode("hysteresis_up");
                int hystDown = AppConfig.GetMode("hysteresis_down");
                if (hystUp > 0 && hystDown > 0)
                    Program.acpi.SetFanHysteresis(hystUp, hystDown);

                // force set PPTs for missbehaving bios on FX507/517 series
                if ((AppConfig.IsPowerRequired() || xgmFan) && !AppConfig.IsApplyPower())
                {
                    Task.Run(async () =>
                    {
                        await Task.Delay(TimeSpan.FromSeconds(1));
                        Program.acpi.DeviceSet(AsusACPI.PPT_APUA0, 80, "PowerLimit Fix A0");
                        Program.acpi.DeviceSet(AsusACPI.PPT_APUA3, 80, "PowerLimit Fix A3");
                    });
                }

            } else
            {
                XGM.Reset();
            }

            SetModeLabel();

        }

        public void AutoPower(bool launchAsAdmin = false)
        {

            customPower = 0;

            bool applyPower = AppConfig.IsApplyPower();
            bool applyFans = AppConfig.IsApplyFans();

            if (applyPower && !applyFans && AppConfig.IsFanRequired())
            {
                AutoFans(true);
                Thread.Sleep(500);
            }

            if (applyPower || (AppConfig.ContainsModel("RC72LA") && Modes.GetCurrent() is >= 0 and <= 2))
                SetPower(launchAsAdmin);

            Thread.Sleep(500);
            SetGPUPower();
            if (applyPower) SetCrossPower();
            AutoRyzen();

            if (IsReapplyRyzenRequired())
                Task.Delay(5000).ContinueWith(_ => { AutoRyzen(); ReadRyzenLimits(); });

        }

        public void SetModeLabel()
        {
            if (Program.allyControl?.IsAutoTdpActive == true)
            {
                settings.SetModeLabel(Properties.Strings.PerformanceMode + ": Pulse · Adaptive");
                return;
            }
            settings.SetModeLabel(Properties.Strings.PerformanceMode + ": " + Modes.GetCurrentName() + (customFans ? "+" : "") + ((customPower > 0) ? " " + customPower + "W" : ""));
        }

        public bool SetRyzenPower(bool init = false)
        {
            lock (Ally.AllyControl.PowerGate)
                return Program.allyControl?.IsAutoTdpActive != true && WriteRyzenPower(init);
        }

        private bool WriteRyzenPower(bool init)
        {
            if (init) _ryzenPower = true;

            if (!_ryzenPower) return false;
            if (!AppConfig.IsApplyPower()) return false;

            var smu = GetSmu();
            if (smu == null) return false;

            int limit_total = AppConfig.GetMode("limit_total");
            int limit_slow = AppConfig.GetMode("limit_slow", limit_total);
            int limit_fast = AppConfig.GetMode("limit_fast", limit_slow);

            if (limit_total > AsusACPI.MaxTotal) return false;
            if (limit_total < AsusACPI.MinTotal) return false;

            if (AppConfig.IsAlly())
                (limit_total,limit_slow,limit_fast)=ReadAllyLimits();
            smu.SetAllLimits(limit_total, limit_fast, limit_slow,
                out SmuStatus stapm, out SmuStatus fast, out SmuStatus slow);
            if (init) Logger.WriteLine($"STAPM: {limit_total}W {stapm} | SLOW: {limit_slow}W {slow} | FAST: {limit_fast}W {fast}");
            return stapm == SmuStatus.OK && fast == SmuStatus.OK && slow == SmuStatus.OK;
        }

        private readonly SemaphoreSlim profilePowerGate = new(1, 1);
        private int editRevision;

        internal static bool AllyLimitsLinked=>AppConfig.IsMode(AllyLimits.LockKey);

        internal static AllyLimits ReadAllyLimits()
        {
            int total = AppConfig.GetMode("limit_total", AsusACPI.DefaultTotal);
            if (!AppConfig.IsApplyPower() && AppConfig.ContainsModel("RC72LA") &&
                UI.TdpReading.AllyXProfileTarget(Modes.GetCurrentBase(), SystemInformation.PowerStatus.PowerLineStatus) is int nominal)
                return new(nominal, nominal, nominal);
            int slow = AppConfig.GetMode("limit_slow", total);
            return AllyLimits.FromProfile(Modes.GetCurrent(),AppConfig.GetMode(AllyLimits.LockKey),
                total, slow, AppConfig.GetMode("limit_fast", slow), AsusACPI.MinTotal, AsusACPI.MaxTotal);
        }

        internal async Task<string> ApplyAllyLimits(int profile, AllyLimits limits,bool? linkChoice=null)
        {
            if (profile != Modes.GetCurrent() || !AppConfig.IsAlly()) return "Profile changed";
            if (limits != AllyLimits.Load(limits.Sustained, limits.Slow, limits.Fast, AsusACPI.MinTotal, AsusACPI.MaxTotal))
                return "Invalid power limits";
            Program.allyControl?.StopPulse();
            bool linked=linkChoice??AppConfig.Is(AllyLimits.LockKey+"_"+profile);
            if (linked) limits = new(limits.Sustained, limits.Sustained, limits.Sustained);
            int edit = Interlocked.Increment(ref editRevision);
            bool enable = !AppConfig.IsApplyPower();
            AppConfig.SetIntegers(limits.ForProfile(profile,linked));
            TdpTelemetry.Invalidate();
            if (enable && AppConfig.IsManualModeRequired())
            {
                SetPerformanceMode();
                return "Saved · applying profile";
            }
            await profilePowerGate.WaitAsync();
            try
            {
                bool Current() => edit == Volatile.Read(ref editRevision) && profile == Modes.GetCurrent() && AppConfig.IsApplyPower();
                if (!Current()) return "";
                bool accepted = await Task.Run(() => Current() && WritePower(true, limits, profile));
                if (!Current()) return "";
                TdpTelemetry.Invalidate();
                if (!settings.IsDisposed && settings.IsHandleCreated) settings.RefreshSensors(true);
                if (!accepted) return "Saved · apply unconfirmed";
                return Program.allyControl is { IsAutoTdpActive: true }
                    ? $"Auto TDP cap {limits.Sustained} W" : $"Profile target {limits.Sustained} W";
            }
            catch (Exception ex)
            {
                Logger.WriteLine("Ally power change failed: " + ex.GetType().Name);
                return "Saved · apply failed";
            }
            finally { profilePowerGate.Release(); }
        }

        public void SetPower(bool launchAsAdmin = false) => WritePower(launchAsAdmin);

        private bool WritePower(bool launchAsAdmin, AllyLimits? edit = null, int profile = -1)
        {

            bool allAMD = Program.acpi.IsAllAmdPPT();
            bool isAMD = CpuInfo.IsAMD;

            int limit_total = edit?.Sustained ?? AppConfig.GetMode("limit_total");
            int limit_cpu = AppConfig.GetMode("limit_cpu");
            int limit_slow = edit?.Slow ?? AppConfig.GetMode("limit_slow");
            int limit_fast = edit?.Fast ?? AppConfig.GetMode("limit_fast");

            if (limit_slow < 0 || allAMD) limit_slow = limit_total;
            if (AppConfig.IsAlly())
            {
                if (edit==null && !AppConfig.IsApplyPower() && AppConfig.ContainsModel("RC72LA") &&
                    Modes.GetCurrent() is >= 0 and <= 2)
                {
                    if (UI.TdpReading.AllyXProfileTarget(Modes.GetCurrentBase(), SystemInformation.PowerStatus.PowerLineStatus) is not int nominal) return false;
                    limit_total=limit_slow=limit_fast=nominal;
                }
                else if(edit==null && AppConfig.IsApplyPower())
                {
                    if(limit_total<AsusACPI.MinTotal || limit_total>AsusACPI.MaxTotal)return false;
                    (limit_total,limit_slow,limit_fast)=ReadAllyLimits();
                }
                else if(edit==null && Modes.GetCurrent() is >=0 and <=2)
                    limit_slow=limit_fast=limit_total;
                if(allAMD)limit_slow=limit_total;
            }

            if (limit_total > AsusACPI.MaxTotal) return false;
            if (limit_total < AsusACPI.MinTotal) return false;

            if (!AppConfig.IsAlly() && limit_cpu > AsusACPI.MaxCPU) return false;
            if (!AppConfig.IsAlly() && limit_cpu < AsusACPI.MinCPU) return false;

            if (limit_fast > AsusACPI.MaxTotal) return false;
            if (limit_fast < AsusACPI.MinTotal) return false;

            if (limit_slow > AsusACPI.MaxTotal) return false;
            if (limit_slow < AsusACPI.MinTotal) return false;

            if (edit.HasValue && (profile != Modes.GetCurrent() || !AppConfig.IsApplyPower())) return false;
            bool applied = false;
            lock (Ally.AllyControl.PowerGate)
            {
            if (edit.HasValue && (profile!=Modes.GetCurrent() || !AppConfig.IsApplyPower()))return false;
            if (Program.allyControl?.IsAutoTdpActive == true) return false;
            // SPL and SPPT
            if (Program.acpi.IsSupported(AsusACPI.PPT_APUA0))
            {
                applied = Program.acpi.DeviceSet(AsusACPI.PPT_APUA3, limit_total, "PowerLimit A3") == 1;
                applied &= Program.acpi.DeviceSet(AsusACPI.PPT_APUA0, limit_slow, "PowerLimit A0") == 1;
                customPower = applied ? limit_total : 0;
                TdpTelemetry.Invalidate();
            }
            else if (isAMD)
            {
                if (ProcessHelper.IsUserAdministrator())
                {
                    applied = SetRyzenPower(true);
                }
                else if (launchAsAdmin)
                {
                    ProcessHelper.RunAsAdmin("cpu");
                    return false;
                }
            }

            if (allAMD) // CPU limit all amd models
            {
                Program.acpi.DeviceSet(AsusACPI.PPT_CPUB0, limit_cpu, "PowerLimit B0");
                customPower = limit_cpu;
            }
            else if (isAMD && Program.acpi.IsSupported(AsusACPI.PPT_APUC1)) // FPPT boost for non all-amd models
            {
                applied &= Program.acpi.DeviceSet(AsusACPI.PPT_APUC1, limit_fast, "PowerLimit C1") == 1;
            }

            if (!applied) customPower = 0;
            }
            SetModeLabel();
            return applied;

        }

        public void SetCrossPower()
        {
            int gpucpu = AppConfig.GetMode("limit_gpucpu");
            int crossload = AppConfig.GetMode("limit_crossload");
            int cputemp = AppConfig.GetMode("limit_cputemp");

            if (gpucpu >= AsusACPI.MinGPUtoCPU && gpucpu <= AsusACPI.MaxGPUtoCPU && Program.acpi.IsSupported(AsusACPI.PPT_GPUCPU9C))
                Program.acpi.DeviceSet(AsusACPI.PPT_GPUCPU9C, gpucpu, "PowerLimit 9C (GPU to CPU)");

            if (crossload >= AsusACPI.MinCrossLoad && crossload <= AsusACPI.MaxCrossLoad && Program.acpi.IsSupported(AsusACPI.PPT_CROSS9F))
                Program.acpi.DeviceSet(AsusACPI.PPT_CROSS9F, crossload, "PowerLimit 9F (Cross Loading)");

            if (cputemp >= AsusACPI.MinCPUTemp && cputemp <= AsusACPI.MaxCPUTemp && Program.acpi.IsSupported(AsusACPI.PPT_TEMP9E))
                Program.acpi.DeviceSet(AsusACPI.PPT_TEMP9E, cputemp, "PowerLimit 9E (CPU Temp)");
        }

        public void SetGPUClocks(bool launchAsAdmin = true, bool reset = false)
        {
            Task.Run(() =>
            {

                int core = AppConfig.GetMode("gpu_core");
                int memory = AppConfig.GetMode("gpu_memory");
                int clock_limit = AppConfig.GetMode("gpu_clock_limit");

                if (reset) core = memory = clock_limit = 0;

                if (core == -1 && memory == -1 && clock_limit == -1) return;
                //if ((gpu_core > -5 && gpu_core < 5) && (gpu_memory > -5 && gpu_memory < 5)) launchAsAdmin = false;

                if (Program.acpi.DeviceGet(AsusACPI.GPUEco) == 1) { Logger.WriteLine("Clocks: Eco"); return; }
                if (HardwareControl.GpuControl is null) { Logger.WriteLine("Clocks: NoGPUControl"); return; }
                if (!HardwareControl.GpuControl!.IsNvidia) { Logger.WriteLine("Clocks: NotNvidia"); return; }

                NvidiaGpuControl nvControl = (NvidiaGpuControl)HardwareControl.GpuControl;
                try
                {
                    int statusClocks = nvControl.SetClocks(core, memory);
                    int statusLimit = nvControl.SetMaxGPUClock(clock_limit);
                    if ((statusLimit != 0 || statusClocks != 0) && launchAsAdmin) ProcessHelper.RunAsAdmin("gpu");
                }
                catch (Exception ex)
                {
                    Logger.WriteLine("Clocks Error:" + ex.ToString());
                }

                settings.GPUInit();
            });
        }

        public void SetGPUPower()
        {

            int gpu_boost = AppConfig.GetMode("gpu_boost");
            int gpu_temp = AppConfig.GetMode("gpu_temp");
            int gpu_power = AppConfig.GetMode("gpu_power");

            int boostResult = -1;

            if (gpu_power >= AsusACPI.MinGPUPower && gpu_power <= AsusACPI.MaxGPUPower && Program.acpi.IsSupported(AsusACPI.GPU_POWER))
                Program.acpi.DeviceSet(AsusACPI.GPU_POWER, gpu_power, "PowerLimit TGP (GPU VAR)");

            if (gpu_boost >= AsusACPI.MinGPUBoost && gpu_boost <= AsusACPI.MaxGPUBoost && Program.acpi.IsSupported(AsusACPI.PPT_GPUC0))
                boostResult = Program.acpi.DeviceSet(AsusACPI.PPT_GPUC0, gpu_boost, "PowerLimit C0 (GPU BOOST)");

            if (gpu_temp >= AsusACPI.MinGPUTemp && gpu_temp <= AsusACPI.MaxGPUTemp && Program.acpi.IsSupported(AsusACPI.PPT_GPUC2))
                Program.acpi.DeviceSet(AsusACPI.PPT_GPUC2, gpu_temp, "PowerLimit C2 (GPU TEMP)");

            // Fallback
            if (boostResult == 0)
                Program.acpi.DeviceSet(AsusACPI.PPT_GPUC0, gpu_boost, "PowerLimit C0");

        }

        public SmuStatus? SetCPUTemp(int cpuTemp, bool log = false)
        {
            if (cpuTemp < CpuInfo.MinTemp || cpuTemp > CpuInfo.DefaultTemp) return null;
            if (cpuTemp == CpuInfo.DefaultTemp && _cpuTemp == CpuInfo.DefaultTemp) return null;

            var smu = GetSmu();
            if (smu == null) return null;
            SmuStatus status = smu.SetThm(cpuTemp);
            if (log) Logger.WriteLine($"CPU Temp: {cpuTemp}°C {status}");
            if (status == SmuStatus.OK) _cpuTemp = cpuTemp;
            return status;
        }

        public void SetUV(int cpuUV)
        {
            if (!CpuInfo.IsSupportedUV()) return;

            if (cpuUV >= CpuInfo.MinCPUUV && cpuUV <= CpuInfo.MaxCPUUV)
            {
                var smu = GetSmu();
                if (smu == null) return;
                SmuStatus status = smu.SetCoAll(cpuUV);
                Logger.WriteLine($"UV: {cpuUV} {status}");
                if (status == SmuStatus.OK) _cpuUV = cpuUV;
            }
        }

        public void SetUViGPU(int igpuUV)
        {
            if (!CpuInfo.IsSupportedUViGPU()) return;

            if (igpuUV >= CpuInfo.MinIGPUUV && igpuUV <= CpuInfo.MaxIGPUUV)
            {
                var smu = GetSmu();
                if (smu == null) return;
                SmuStatus status = smu.SetCoGfx(igpuUV);
                Logger.WriteLine($"iGPU UV: {igpuUV} {status}");
                if (status == SmuStatus.OK) _igpuUV = igpuUV;
            }
        }

        public string SetRyzen(bool launchAsAdmin = false)
        {
            if (!ProcessHelper.IsUserAdministrator())
            {
                if (launchAsAdmin) ProcessHelper.RunAsAdmin("uv");
                return string.Empty;
            }

            var smu = GetSmu();
            if (smu == null) return string.Empty;

            var lines = new System.Text.StringBuilder();
            try
            {
                int cpuUV   = AppConfig.GetMode("cpu_uv",   0);
                int igpuUV  = AppConfig.GetMode("igpu_uv",  0);
                int cpuTemp = AppConfig.GetMode("cpu_temp");
                string? cpuUVCores = AppConfig.GetModeString("cpu_uv_cores");

                if (CpuInfo.IsSupportedUV() && cpuUVCores is not null)
                {
                    int core = 0;
                    foreach (var token in cpuUVCores.Split('-', StringSplitOptions.RemoveEmptyEntries))
                    {
                        if (int.TryParse(token, out int uv) && -uv >= CpuInfo.MinCPUUV && -uv <= CpuInfo.MaxCPUUV)
                        {
                            SmuStatus s = smu.SetCoPer(core, -uv);
                            Logger.WriteLine($"UV core {core}: {-uv} {s}");
                            if (s == SmuStatus.OK && uv != 0) _cpuUV = -uv;
                        }
                        core++;
                    }
                    lines.AppendLine($"CPU UV cores {cpuUVCores}");
                }
                else if (CpuInfo.IsSupportedUV() && cpuUV >= CpuInfo.MinCPUUV && cpuUV <= CpuInfo.MaxCPUUV)
                {
                    SmuStatus s = smu.SetCoAll(cpuUV);
                    Logger.WriteLine($"UV: {cpuUV} {s}");
                    if (s == SmuStatus.OK) _cpuUV = cpuUV;
                    lines.AppendLine($"CPU UV {cpuUV}: {s}");
                }

                if (CpuInfo.IsSupportedUViGPU() && igpuUV >= CpuInfo.MinIGPUUV && igpuUV <= CpuInfo.MaxIGPUUV)
                {
                    SmuStatus s = smu.SetCoGfx(igpuUV);
                    Logger.WriteLine($"iGPU UV: {igpuUV} {s}");
                    if (s == SmuStatus.OK) _igpuUV = igpuUV;
                    lines.AppendLine($"iGPU UV {igpuUV}: {s}");
                }

                SmuStatus? tempStatus = SetCPUTemp(cpuTemp, true);
                if (tempStatus.HasValue) lines.AppendLine($"CPU Temp {cpuTemp}°C: {tempStatus}");
            }
            catch (Exception ex)
            {
                Logger.WriteLine("UV Error: " + ex.ToString());
            }

            SetReapplyEnabled(AppConfig.IsApplyUV());
            return lines.ToString().TrimEnd();
        }

        public bool TryReadHardwareTdp(out int watts)
        {
            watts = 0;
            try
            {
                var smu = GetSmu();
                if (smu == null) return false;
                PowerLimits? lim = smu.GetPowerLimits();
                if (lim == null) return false;
                double value = lim.Stapm > 0 ? lim.Stapm : lim.Slow;
                if (value is > 0 and <= 500)
                {
                    watts = (int)Math.Round(value);
                    return true;
                }
            }
            catch (Exception ex)
            {
                Logger.WriteLine("TDP readback failed: " + ex.GetType().Name);
            }
            return false;
        }

        public string ReadRyzenLimits()
        {
            var smu = GetSmu();
            if (smu == null) return string.Empty;

            try
            {
                PowerLimits? lim = smu.GetPowerLimits();
                if (lim == null) return string.Empty;

                string line = $"SPL: {lim.Stapm:F1}W | sPPT {lim.Slow:F1}W | fPPT {lim.Fast:F1}W";
                if (lim.ApuSlow.HasValue) line += $" | APU {lim.ApuSlow.Value:F1}W";
                line += $", Temp: {lim.TctlTemp:F0}°C";
                Logger.WriteLine("Ryzen Limits: " + line);
                return line;
            }
            catch (Exception ex)
            {
                Logger.WriteLine("ReadRyzenLimits Error: " + ex.ToString());
                return string.Empty;
            }
        }

        public void ResetRyzen()
        {
            if (_cpuUV != 0) SetUV(0);
            if (_igpuUV != 0) SetUViGPU(0);
            if (_cpuTemp != CpuInfo.DefaultTemp) SetCPUTemp(CpuInfo.DefaultTemp, true);
            SetReapplyEnabled(false);
        }

        public void AutoRyzen()
        {
            if (!CpuInfo.IsAMD) return;

            if (AppConfig.IsApplyUV()) SetRyzen();
            else ResetRyzen();
        }

        public void AutoCPUTemp()
        {
            if (!CpuInfo.IsAMD) return;
            if (!AppConfig.IsApplyUV()) return;
            if (!ProcessHelper.IsUserAdministrator()) return;

            try
            {
                SetCPUTemp(AppConfig.GetMode("cpu_temp"), true);
            }
            catch (Exception ex)
            {
                Logger.WriteLine("AutoCPUTemp Error: " + ex.Message);
            }
        }

        public void ShutdownReset()
        {
            if (Program.allyControl?.IsAutoTdpActive == true)
            {
                Program.allyControl.StopPulse();
                Program.acpi.SetPerformanceMode(Modes.GetCurrentBase());
            }
            if (!AppConfig.IsShutdownReset()) return;
            Program.acpi.DeviceSet(AsusACPI.PerformanceMode,AsusACPI.PerformanceBalanced, "Mode Reset");
        }

        public void SleepReset()
        {
            if (!AppConfig.IsSleepReset()) return;
            Program.acpi.DeviceSet(AsusACPI.PerformanceMode, Modes.GetCurrentBase(), "Sleep Reset");
        }

    }
}
