using GHelper.Display;
using GHelper.Mode;
using GHelper.UI;

namespace GHelper;

public partial class SettingsForm
{
    private RButton? cosmicCpuBoost, streamCpuBoost;
    private RComboBox? cosmicResolution;
    private string? resolutionDevice;
    private bool changingResolution;

    private void InitializeCosmicPerformance()
    {
        var resolution = new ControllerComboBox { AccessibleName = "Display resolution", DropDownStyle = ComboBoxStyle.DropDownList };
        cosmicResolution = resolution;
        resolution.DropDown += (_, _) => RefreshCosmicResolutions();
        resolution.SelectionChangeCommitted += (_, _) =>
        {
            if (resolution.SelectedItem is CosmicDisplayModes.Resolution mode && resolutionDevice is { } device)
                PreviewCosmicResolution(device, mode);
        };
        resolution.VisibleChanged += (_, _) =>
        {
            if (resolution.Visible) RefreshCosmicResolutions();
        };
        Shown += (_, _) =>
        {
            long started = Environment.TickCount64;
            RefreshCosmicResolutions();
            QueueHudLayout();
            long took = Environment.TickCount64 - started;
            if (took >= 200) Logger.WriteLine("HUD shown refresh slow: " + took + " ms");
        };
        AddHudSection(CosmicStack(resolution), HudPage.Quick, HudGlyph.Display, "Display", HudFilter.Display);

        if (!AppConfig.IsOLED())
            InitializeCosmicLcdBrightness();
        void FitColorControls()
        {
            bool showGamut = tableVisual.ColumnCount >= 3 && comboGamut.Visible;
            tableVisual.ColumnStyles[0].Width = showGamut ? 30 : 45;
            tableVisual.ColumnStyles[1].Width = showGamut ? 42 : 55;
            tableVisual.ColumnStyles[2].Width = showGamut ? 28 : 0;
        }
        comboGamut.VisibleChanged += (_, _) => FitColorControls();
        tableVisual.VisibleChanged += (_, _) => FitColorControls();
        FitColorControls();
        AddHudSection(panelGamma, HudPage.Quick, HudGlyph.Sun, "Brightness & Color", HudFilter.Display);
        AddHudSection(panelScreen, HudPage.Quick, HudGlyph.Display, "Refresh Rate", HudFilter.Display);
        if (AppConfig.IsAlly())
        {
            InitializeCosmicFrameControls();
            buttonFPS.Visible = false; // The integrated selector owns the same driver setting.
        }

        var boost = new RButton { Name = "buttonCosmicBoost", Text = "CPU Boost", AccessibleName = "CPU Boost" };
        cosmicCpuBoost = boost;
        boost.Click += (_, _) => ToggleCosmicBoost();
        AddHudAction(boost, HudFilter.System, HudGlyph.Chip, true);
        AddHudAction(buttonFans, HudFilter.System, HudGlyph.Tools);
        AddHudAction(buttonLosslessScaling, HudFilter.Frames | HudFilter.Scaling, HudGlyph.Scale);
        AddHudAction(buttonAFMF, HudFilter.Frames | HudFilter.Gpu, HudGlyph.Power, true);
        AddHudAction(buttonRSR, HudFilter.Gpu | HudFilter.Scaling, HudGlyph.Scale, true);
        var ris = new RButton { Name = "buttonRIS", Text = "RIS", Enabled = false };
        cosmicRis = ris;
        ris.Click += (_, _) => ToggleAmdGraphicsFeature(AmdGraphicsFeatures.Ris, ris, "RIS");
        AddHudAction(ris, HudFilter.Gpu | HudFilter.Scaling, HudGlyph.Scale, true);
        if (AppConfig.IsAlly())
        {
            AddHudSection(CreateCosmicTdpControls(), HudPage.Quick, HudGlyph.Frames, "Dynamic TDP", HudFilter.Frames | HudFilter.System);
            buttonOverlayAlly.Text = "Performance Overlay";
            AddHudAction(buttonOverlayAlly, HudFilter.Frames, HudGlyph.Frames);
        }
        else
        {
            AddCosmicAction(HudPage.Quick, HudGlyph.Frames, "Performance Overlay",
                () => ButtonOverlay_Click(this, EventArgs.Empty), HudFilter.Frames);
        }
        AddHudAction(buttonKeyboard, HudFilter.System, HudGlyph.Settings);
        AddHudSection(panelGPU, HudPage.Quick, HudGlyph.Chip, "GPU Mode", HudFilter.Gpu);
        AddCosmicAction(HudPage.Quick, HudGlyph.Sun, "HDR / Auto HDR settings",
            () => OpenCosmicTarget("ms-settings:display-advancedgraphics-default"), HudFilter.Display);

        Activated += (_, _) => RefreshCosmicBoost();
        RefreshCosmicBoost();
    }

    private void ToggleCosmicBoost()
    {
        int current = PowerNative.GetEffectiveCPUBoost();
        if (current >= 0)
        {
            int wanted = current > 0 ? 0 : Math.Clamp(AppConfig.GetMode("cosmic_previous_boost", 1), 1, 6);
            if (WinXoticHealth.BoostResult(PowerNative.TrySetCPUBoost(wanted)))
            {
                if (current > 0) AppConfig.SetMode("cosmic_previous_boost", current);
                AppConfig.SetMode("auto_boost", wanted);
            }
            else ShowMessage("Windows could not confirm the requested CPU Boost mode. Check both power settings.", "CPU Boost");
        }
        RefreshCosmicBoost();
    }

    private void RefreshCosmicBoost()
    {
        int state = PowerNative.GetEffectiveCPUBoost();
        void Update(RButton? button)
        {
            if (button == null || button.IsDisposed) return;
            button.Enabled = state >= 0;
            button.Activated = state > 0;
            button.Text = state < 0 ? "CPU Boost - unavailable" : state == 0 ? "CPU Boost - Off" : "CPU Boost - On";
        }
        Update(cosmicCpuBoost);
        Update(streamCpuBoost);
    }

    private void RefreshCosmicResolutions()
    {
        if (cosmicResolution is not { } list || changingResolution || list.IsDisposed) return;
        resolutionDevice = ScreenNative.FindLaptopScreen() ?? Screen.FromControl(this).DeviceName;
        var choices = CosmicDisplayModes.GetResolutions(resolutionDevice, out var current);
        list.BeginUpdate();
        try
        {
            list.Items.Clear();
            list.Items.AddRange(choices.Cast<object>().ToArray());
            list.SelectedItem = current;
            list.Enabled = list.SelectedIndex >= 0 && choices.Count > 1;
        }
        finally { list.EndUpdate(); }
    }

    private void PreviewCosmicResolution(string device, CosmicDisplayModes.Resolution resolution)
    {
        changingResolution = true;
        try
        {
            if (!CosmicDisplayModes.TryPreviewResolution(device, resolution, out var previous, out var chosen, out int error))
            {
                if (error != 0) ShowMessage($"Windows could not apply this resolution ({error}).", "Display");
                return;
            }

            bool keep = false;
            bool committed = false;
            try
            {
                keep = ConfirmCosmicResolution(resolution);
                if (keep) committed = CosmicDisplayModes.CommitResolution(device, chosen);
            }
            finally
            {
                if (!committed) CosmicDisplayModes.RestoreResolution(device, previous, persist: keep);
            }

            if (keep && !committed)
                ShowMessage("Windows could not save the new resolution and attempted to restore the previous mode.", "Display");
        }
        finally
        {
            changingResolution = false;
            DockHud(Screen.FromControl(this));
            RefreshCosmicResolutions();
            SyncCosmicDisplayRefresh();
        }
    }

    private bool ConfirmCosmicResolution(CosmicDisplayModes.Resolution resolution)
    {
        using var confirmation = new RForm
        {
            Text = "Confirm resolution",
            ClientSize = new Size(HudPixels(315), HudPixels(101)),
            FormBorderStyle = FormBorderStyle.FixedDialog,
            ShowInTaskbar = false,
            MinimizeBox = false,
            MaximizeBox = false,
            StartPosition = FormStartPosition.CenterScreen
        };
        var message = CreateHudLabel("", 10, HudText);
        message.Dock = DockStyle.Fill;
        message.TextAlign = ContentAlignment.MiddleCenter;
        var keep = new RButton { Text = "Keep", Dock = DockStyle.Right, Width = HudPixels(95) };
        var revert = new RButton { Text = "Revert", DialogResult = DialogResult.Cancel, Dock = DockStyle.Left, Width = HudPixels(95) };
        var actions = new Panel { Dock = DockStyle.Bottom, Height = HudPixels(36), Padding = new Padding(HudPixels(5)) };
        actions.Controls.Add(keep);
        actions.Controls.Add(revert);
        confirmation.Controls.Add(message);
        confirmation.Controls.Add(actions);
        confirmation.AcceptButton = revert;
        confirmation.CancelButton = revert;
        confirmation.ActiveControl = revert;

        var deadline = Environment.TickCount64 + 15000;
        bool explicitlyKept = false;
        keep.Click += (_, _) =>
        {
            explicitlyKept = Environment.TickCount64 < deadline;
            confirmation.DialogResult = explicitlyKept ? DialogResult.OK : DialogResult.Cancel;
        };
        using var timer = new System.Windows.Forms.Timer { Interval = 200 };
        void UpdateCountdown()
        {
            int seconds = (int)Math.Ceiling((deadline - Environment.TickCount64) / 1000d);
            message.Text = $"Keep {resolution}? Reverting in {Math.Max(0, seconds)} s.";
            if (seconds <= 0) confirmation.DialogResult = DialogResult.Cancel;
        }
        timer.Tick += (_, _) => UpdateCountdown();
        UpdateCountdown();
        timer.Start();
        return GHelper.UI.ScreenNavigation.Show(this, confirmation) == DialogResult.OK && explicitlyKept;
    }

    private void InitializeCosmicLcdBrightness()
    {
        var level = new Slider { Name = "cosmicBrightness", Height = HudPixels(22), AccessibleName = "Brightness", Enabled = false };
        var status = CreateHudLabel("Brightness unavailable", 9, HudMuted);
        status.Height = HudPixels(21);
        var group = CosmicStack(status, level);
        panelGamma.Controls.Add(group);
        group.SendToBack();
        panelGamma.Visible = true;

        bool syncing = false;
        bool writing = false;
        int? pending = null;
        string? panel = null;
        int revision = 0;
        var debounce = new System.Windows.Forms.Timer(components) { Interval = 110 };
        var lifetime = new CancellationTokenSource();
        var token = lifetime.Token;
        level.Disposed += (_, _) => { lifetime.Cancel(); lifetime.Dispose(); };

        void ShowReading(LcdReading? reading, bool rejected = false)
        {
            syncing = true;
            try
            {
                panel = reading?.Instance;
                level.Enabled = reading != null;
                if (reading != null) level.Value = reading.Percent;
                status.Text = reading == null ? "Brightness unavailable" :
                    $"Brightness {reading.Percent}%" + (rejected ? " - change not confirmed" : "");
            }
            finally { syncing = false; }
        }

        level.VisibleChanged += async (_, _) =>
        {
            int requested = ++revision;
            if (!level.Visible || writing || pending != null) return;
            var reading = await Task.Run(LcdBrightness.Read);
            if (!token.IsCancellationRequested && !IsDisposed && requested == revision) ShowReading(reading);
        };
        level.ValueChanged += (_, _) =>
        {
            if (syncing || !level.Enabled || panel == null) return;
            revision++;
            status.Text = $"Requesting {level.Value}% brightness";
            pending = level.Value;
            debounce.Stop();
            debounce.Start();
        };
        debounce.Tick += async (_, _) =>
        {
            debounce.Stop();
            if (writing) return;
            writing = true;
            try
            {
                while (pending is int value && panel is { } instance && !IsDisposed)
                {
                    pending = null;
                    var result = await Task.Run(() => LcdBrightness.ChangeAsync(instance, value,
                        LcdBrightness.Read, LcdBrightness.Set, token), token);
                    if (token.IsCancellationRequested || IsDisposed) return;
                    if (result.Current?.Instance != instance) pending = null;
                    if (pending == null) ShowReading(result.Current, !result.Confirmed);
                }
            }
            catch (OperationCanceledException) when (token.IsCancellationRequested) { }
            finally { writing = false; }
        };
    }
}
