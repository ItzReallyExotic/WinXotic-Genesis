using GHelper.UI;
using System.Runtime.InteropServices;

namespace GHelper
{
    public partial class SettingsForm
    {
        private readonly RButton buttonPulse = new() { Text = "Pulse", AccessibleName = "Pulse", Dock = DockStyle.Fill };
        private Color HudAccent => Color.FromArgb(79,255,255);
        private static readonly Color HudBackground = Color.FromArgb(3, 7, 19);
        private static readonly Color HudRail = Color.FromArgb(6, 16, 40);
        private static readonly Color HudSurface = Color.FromArgb(11, 23, 48);
        private Color HudSelected => RButton.Shift(HudSurface, HudAccent, .19f);
        private static readonly Color HudBorder = Color.FromArgb(38, 83, 129);
        private static readonly Color HudText = Color.FromArgb(248, 251, 255);
        private static readonly Color HudMuted = Color.FromArgb(169, 204, 234);

        private sealed record HudCard(Control Surface, Control Content, HudPage Page, HudFilter Filter,
            string Id, RButton? Overview, bool FullWidth);

        private readonly List<HudCard> hudCards = [];
        private Panel? hudViewport;
        private CaptureStudio? captureStudio;
        private readonly SettingsBrowser settingsBrowser=new(){Dock=DockStyle.Fill,Visible=false};
        private Panel? hudMainPanel;
        private Panel? hudBrandRow;
        private Label? hudEmpty;
        private Font? hudTileFont;
        private Label? hudTelemetryBattery;
        private Label? hudTelemetryPower;
        private bool layingOutHud;
        private bool hudLayoutPending;
        private HudPage hudPage = HudPage.Home;
        internal bool OpeningMixerDock { get; set; }
        private Action<HudPage>? navigateHudPage;
        private Func<bool>? backHudPage;
        private HudFilter hudFilter;
        private bool editingHud;
        private int hudPageIndex;
        private Panel? hudPager;
        private RButton? hudPrevious;
        private RButton? hudNext;
        private Label? hudPageNumber;
        private Action<HudFilter>? selectHudFilter;
        private readonly Dictionary<RButton, Color> hudRailColors = [];
        private readonly Dictionary<RButton, Action<string>> hudDropTargets = [];
        private RButton? hudDropHighlight;

        private int HudPixels(int units) => (int)Math.Round(units * DeviceDpi / 96.0);

        private int mixerColumns=5;
        private bool refitAfterRestore;
        private bool displayRefitQueued;

        private void QueueHudDisplayRefit()
        {
            if (displayRefitQueued || !Visible || !IsHandleCreated || Disposing || IsDisposed) return;
            displayRefitQueued = true;
            BeginInvoke(() =>
            {
                displayRefitQueued = false;
                if (Visible && !Disposing && !IsDisposed) DockHud(Screen.FromControl(this));
            });
        }

        internal void DockHud(Screen screen)
        {
            // A display event must not unminimize the Hub and steal game input.
            if (Visible && WindowState == FormWindowState.Minimized)
            {
                refitAfterRestore = true;
                return;
            }
            refitAfterRestore = false;
            var area = screen.WorkingArea;
            if (area.Width <= 0 || area.Height <= 0) return;
            int inset = HudPixels(5);
            inset = Math.Min(inset, Math.Min(area.Width - 1, (area.Height - 1) / 2));
            int width = HudPixels(RouteLayout.PanelWidth(dockWidth, mixerColumns));
            var size = new Size(Math.Min(width, area.Width - inset), area.Height - 2 * inset);
            var target = new Rectangle(new Point(area.Left, area.Top + inset), size);
            if (ScreenNavigation.RefitHudRoutes(this, screen.Bounds, area, target)) return;
            WindowState = FormWindowState.Normal;
            MaximumSize = size;
            Bounds = target;
        }

        internal void PositionHudDialog(Form dialog)
        {
            if (!dialog.TopLevel) return;
            Rectangle area = Screen.FromControl(this).WorkingArea;
            if (dialog.AutoScroll && dialog.Height > area.Height)
                dialog.MaximumSize = new Size(dialog.MaximumSize.Width, area.Height);

            dialog.StartPosition = FormStartPosition.Manual;
            dialog.Location = GetHudDialogLocation(Bounds, area, dialog.Size, HudPixels(6));
        }

        internal static Point GetHudDialogLocation(Rectangle hud, Rectangle area, Size dialog, int gap)
        {
            int maxLeft = Math.Max(area.Left, area.Right - dialog.Width);
            int maxTop = Math.Max(area.Top, area.Bottom - dialog.Height);
            int rightOfHud = hud.Right + gap;
            int leftOfHud = hud.Left - gap - dialog.Width;
            int left = rightOfHud <= maxLeft || leftOfHud < area.Left ? rightOfHud : leftOfHud;
            return new Point(Math.Clamp(left, area.Left, maxLeft), Math.Clamp(hud.Top, area.Top, maxTop));
        }

        public new bool InitTheme(bool setDPI = false)
        {
            bool changed = base.InitTheme(setDPI);
            if (changed && hudViewport != null)
                ApplyHudTheme();
            return changed;
        }

        private const string HudAlwaysOnTopKey = "cosmic_hud_always_on_top";

        internal void RefreshHudTopMost()
        {
            if (IsDisposed || Disposing || !IsHandleCreated) return;
            bool enabled = Visible && !ScreenNavigation.HasChildRoute(this) && (PassiveOverlay || AppConfig.IsNotFalse(HudAlwaysOnTopKey));
            const int extendedStyle = -20, topmostStyle = 0x0008;
            if (((GetWindowLong(Handle, extendedStyle) & topmostStyle) != 0) == enabled) return;
            const uint noMove = 0x0002, noSize = 0x0001, noActivate = 0x0010;
            SetWindowPos(Handle, enabled ? -1 : -2, 0, 0, 0, 0, noMove | noSize | noActivate);
        }

        [DllImport("user32.dll", EntryPoint = "GetWindowLongW")]
        private static extern int GetWindowLong(nint window, int index);

        [DllImport("user32.dll")]
        [return: MarshalAs(UnmanagedType.Bool)]
        private static extern bool SetWindowPos(nint window, nint insertAfter, int x, int y, int width, int height, uint flags);

        private void InitializeHud()
        {
            SuspendLayout();
            AutoSize = false;
            MinimumSize = Size.Empty;
            FormBorderStyle = FormBorderStyle.None;
            StartPosition = FormStartPosition.Manual;
            Padding = new Padding(HudPixels(6));
            Text = "WinXotic";
            Icon = WinXoticBrand.AppIcon;
            ShowIcon = true;
            TopMost = false;
            VisibleChanged += (_, _) => RefreshHudTopMost();
            DpiChanged += (_, _) => QueueHudDisplayRefit();
            Resize += (_, _) =>
            {
                if (refitAfterRestore && WindowState != FormWindowState.Minimized) QueueHudDisplayRefit();
            };
            HandleCreated += (_, _) => RefreshHudTopMost();
            Opacity = Math.Clamp(AppConfig.Get("cosmic_opacity", 94), 85, 100) / 100d;
            DockHud(Screen.PrimaryScreen ?? Screen.FromControl(this));
            InitializeHudOverlayGuard();
            InitializeHudController();
            hudTileFont = new Font(CosmicTypography.Command.FontFamily, 9.5f);
            Disposed += (_, _) => hudTileFont.Dispose();

            var rail = new Panel
            {
                Dock = DockStyle.Left,
                Width = HudPixels(48),
                Padding = new Padding(HudPixels(4)),
                BackColor = HudBackground
            };
            rail.Paint += (_, e) => HudDrawing.Surface(e.Graphics, rail.ClientRectangle, HudPixels(15), HudRail, HudBorder);
            var crown = new Panel { Dock = DockStyle.Top, Height = HudPixels(37), AccessibleName = "WinXotic crown" };
            crown.Paint += (_, e) => HudDrawing.Icon(e.Graphics, HudGlyph.Crown,
                new Point(crown.Width / 2, crown.Height / 2), HudPixels(25), HudAccent);
            var railLinks = new HudPaintPanel { Dock = DockStyle.Fill, BackColor = HudRail };

            var power = ConfigureHudLink(new HudSidebarButton(), "", "Power menu", HudGlyph.Shutdown);
            hudRailColors[power] = Color.Coral;
            power.AccessibleDescription = "Power menu";
            power.Height = HudPixels(37);
            var powerMenu = CreateCosmicPowerMenu();
            power.ContextMenuStrip = powerMenu;
            power.Click += (_, _) => GHelper.UI.ScreenNavigation.Menu(this, "Power", powerMenu.Items);
            var libraryLink = ConfigureHudLink(new HudSidebarButton(), "", "Return to library", HudGlyph.Controller);
            libraryLink.Height = HudPixels(37);
            libraryLink.Click += (_, _) => OpenFullscreenLibrary();
            libraryLink.AccessibleDescription = "Return to library";
            var atomicCore = new GHelper.Intelligence.AtomicCoreHost { Dock = DockStyle.Top, Height = HudPixels(46), AccessibleName = "Axiom Intelligence" };
            atomicCore.Activated += () => OpenIntelligence();
            atomicCore.AccessibleDescription = "Axiom Intelligence";
            rail.Controls.Add(railLinks);
            rail.Controls.Add(crown);
            rail.Controls.Add(atomicCore);
            var weather = ConfigureHudLink(new HudSidebarButton(), "", "Atmosphere Hub", HudGlyph.Sun);
            weather.Dock = DockStyle.Top;
            weather.Height = HudPixels(40);
            weather.Click += (_, _) => AtmosphereHub.Open(this);
            weather.AccessibleDescription = "Atmosphere Hub";
            rail.Controls.Add(weather);

            var main = new Panel
            {
                Dock = DockStyle.Fill,
                Padding = new Padding(HudPixels(10), 0, 0, 0)
            };
            hudMainPanel = main;
            var brand = CreateHudLabel("WinXotic Genesis", 13, HudText);
            brand.Name = "cosmicBrand";
            brand.Dock = DockStyle.Fill;
            void UpdateInputLabel()
            {
                brand.Text = PassiveOverlay ? "Tap to focus Hub" : "WinXotic Genesis";
                brand.Cursor = PassiveOverlay ? Cursors.Hand : Cursors.Default;
            }
            VisibleChanged += (_, _) => UpdateInputLabel();
            brand.Click += (_, _) => { TakeHudControl(); UpdateInputLabel(); };
            settingsBrowser.AllowFocus = () => !PassiveOverlay;
            hudTelemetryBattery = new GHelper.UI.CosmicLabel
            {
                Name = "hudTelemetryBattery", AccessibleName = "Battery telemetry", Text = "Battery --",
                AutoSize = true, ForeColor = HudMuted, Font = CosmicTypography.Body,
                Margin = new Padding(HudPixels(8), HudPixels(2), 0, 0)
            };
            hudTelemetryPower = new GHelper.UI.CosmicLabel
            {
                Name = "hudTelemetryPower", AccessibleName = "Power telemetry", Text = "Power --",
                AutoSize = true, ForeColor = HudMuted, Font = CosmicTypography.Body,
                Margin = new Padding(HudPixels(8), HudPixels(2), 0, 0)
            };
            var telemetry = new FlowLayoutPanel
            {
                Name = "hudTelemetry", Dock = DockStyle.Right, AutoSize = true, AutoSizeMode = AutoSizeMode.GrowAndShrink,
                FlowDirection = FlowDirection.LeftToRight, WrapContents = false, BackColor = Color.Transparent,
                Margin = Padding.Empty, Padding = Padding.Empty, AccessibleName = "Battery and power telemetry"
            };
            telemetry.Controls.Add(hudTelemetryBattery);
            telemetry.Controls.Add(hudTelemetryPower);
            var brandRow = new Panel { Dock = DockStyle.Top, Height = HudPixels(28) };
            hudBrandRow = brandRow;
            brandRow.Controls.Add(brand);
            brandRow.Controls.Add(telemetry);
            var heading = CreateHudLabel("Performance", 14, HudText);
            heading.Dock = DockStyle.Fill;
            var headingRow = new Panel { Dock = DockStyle.Top, Height = HudPixels(31) };
            var edit = CreateHudLink("Edit layout", "Edit Performance layout");
            edit.Dock = DockStyle.Right;
            edit.Width = HudPixels(85);
            var reset = CreateHudLink("Reset", "Reset Performance layout");
            reset.Dock = DockStyle.Right;
            reset.Width = HudPixels(48);
            reset.Visible = false;
            headingRow.Controls.Add(heading);
            headingRow.Controls.Add(reset);
            headingRow.Controls.Add(edit);
            var settingsTab = CreateHudLink("Settings", "Open Settings");
            settingsTab.Dock = DockStyle.Right;
            settingsTab.Width = HudPixels(84);
            settingsTab.Click += (_, _) => navigateHudPage?.Invoke(HudPage.Settings);
            headingRow.Controls.Add(settingsTab);

            var profiles = new Panel { Dock = DockStyle.Top, AutoSize = true, AutoSizeMode = AutoSizeMode.GrowAndShrink };
            profiles.Controls.Add(panelPerformance);
            panelPerformance.Padding = new Padding(0, 0, 0, HudPixels(8));
            tablePerf.Height = HudPixels(44);
            tablePerf.RowStyles[0].Height = HudPixels(44);
            panelCPUTitle.Height = HudPixels(23);
            picturePerf.Visible = false;
            labelPerf.Dock = DockStyle.Fill;
            labelCPUFan.Font = CosmicTypography.Instrument;
            labelPerf.Font = new Font(Font.FontFamily, 9, FontStyle.Bold);
            tablePerf.Controls.Remove(buttonFans);
            int profileCount = AppConfig.IsAlly() ? 4 : 3;
            tablePerf.ColumnCount = profileCount;
            if (profileCount == 4)
            {
                tablePerf.Controls.Add(buttonPulse, 3, 0);
                buttonPulse.Margin = buttonTurbo.Margin;
                buttonPulse.BorderColor = HudAccent;
                buttonPulse.Click += (_, _) => { if (!allyControl.IsAutoTdpActive) allyControl.ToggleAutoTDP(); };
                buttonPulse.AccessibleDescription = "Adapt APU power to game and desktop demand";
                StyleHudButton(buttonPulse, HudGlyph.None, false, true);
            }
            tablePerf.ColumnStyles.Clear();
            for (int i = 0; i < profileCount; i++)
                tablePerf.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100f / profileCount));
            foreach (RButton button in new[] { buttonSilent, buttonBalanced, buttonTurbo })
                StyleHudButton(button, HudGlyph.None, false, true);

            buttonSilent.ProfileGlyph = HudGlyph.Power;
            buttonBalanced.ProfileGlyph = HudGlyph.Layers;
            buttonTurbo.ProfileGlyph = HudGlyph.Crown;
            buttonPulse.ProfileGlyph = HudGlyph.Frames;

            var filters = new TableLayoutPanel
            {
                Dock = DockStyle.Top,
                Height = HudPixels(57),
                ColumnCount = 8,
                RowCount = 1,
                Padding = new Padding(0, 0, 0, HudPixels(6))
            };

            var viewport = new HudViewport { Dock = DockStyle.Fill, TabStop = false };
            hudViewport = viewport;
            Atmosphere.Attach(viewport, true);
            Atmosphere.Attach(railLinks, true);
            viewport.Resize += (_, _) => QueueHudLayout();
            viewport.VisibleChanged += (_, _) => QueueHudLayout();
            InitializeHudPager(viewport);
            viewport.Controls.Add(settingsBrowser);

            main.Controls.Add(viewport);
            static HudPage RailPage(HudPage page) => page is HudPage.Social or HudPage.Browser or HudPage.SyncSave ? HudPage.Tools : page;
            var toolTabs = new TableLayoutPanel { Dock = DockStyle.Top, ColumnCount = 3, RowCount = 1,
                Height = HudPixels(54), AccessibleName = "Tools categories", Visible = false };
            var categories = new[] { (HudPage.Tools, "Browser", HudGlyph.Browser), (HudPage.Social, "Social", HudGlyph.Social),
                (HudPage.SyncSave, "Sync Save", HudGlyph.Streaming) };
            foreach (var (page, label, glyph) in categories)
            {
                var tab = CreateHudLink(label, label);
                tab.TabGlyph = glyph;
                tab.Tag = page;
                tab.Click += (_, _) => navigateHudPage?.Invoke(page);
                toolTabs.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100f / categories.Length));
                toolTabs.Controls.Add(tab, toolTabs.Controls.Count, 0);
            }
            main.Controls.Add(toolTabs);
            main.Controls.Add(filters);
            main.Controls.Add(profiles);
            InitializeHudReadings(main);
            main.Controls.Add(headingRow);
            main.Controls.Add(brandRow);

            InitializeCosmicPerformance();
            InitializePerformanceGroups();
            AddHudSection(panelMatrix, HudPage.Settings, HudGlyph.Frames, "AniMe Matrix",area:SettingsArea.Utilities);
            AddHudSection(panelRearLight, HudPage.Settings, HudGlyph.Sun, "Rear Lighting",area:SettingsArea.Utilities);
            AddHudSection(panelFooter, HudPage.Settings, HudGlyph.Tools, "Utilities",area:SettingsArea.Utilities);
            tableLayoutKeyboard.ColumnStyles[0].Width = 31;
            tableLayoutKeyboard.ColumnStyles[1].Width = 31;
            tableLayoutKeyboard.ColumnStyles[2].Width = 38;
            tableLayoutKeyboard.SetColumn(comboKeyboard, 2);
            labelCharge.Width = HudPixels(92);
            labelCharge.Font = CosmicTypography.Body;
            AddHudSection(panelKeyboard, HudPage.Settings, HudGlyph.Keyboard, "Keyboard & Lighting",area:SettingsArea.Play);
            AddHudSection(panelStartup, HudPage.Settings, HudGlyph.Power, "Startup",area:SettingsArea.System);
            AddHudSection(panelVersion, HudPage.Settings, HudGlyph.Settings, "App & System",area:SettingsArea.System);
            InitializeCosmicPages();

            // Device discovery still updates the original controls. Keep them owned but
            // outside both the active layout and the cards shared with fullscreen Home.
            var inactivePanels = new Panel { Visible = false, TabStop = false, Size = Size.Empty };
            inactivePanels.Controls.AddRange([panelGPU, panelPeripherals]);
            Controls.Add(inactivePanels);

            // The scaling actions are independent of display detection.
            tableGraphics.Dispose();
            CompactHudTable(tableScreen, 43);
            CompactHudTable(tableGPU, 49);
            CompactHudTable(tableAMD, 36);
            foreach (var button in new[] { buttonFPS, buttonOverlayAlly, buttonAutoTDP })
            {
                button.Margin = new Padding(HudPixels(2));
                button.Image = null;
            }
            AlignHudSensorLabel(panelScreenTitle, labelMidFan);
            AlignHudSensorLabel(panelGPUTitle, labelGPUFan, 70);
            CompactHudTable(tableLayoutAlly, 52);
            CompactHudTable(tableLayoutPeripherals, 52);
            CompactHudTable(tableLayoutMatrix, 40);
            CompactHudTable(tableButtons, 37);
            sliderGamma.Height = HudPixels(20);
            sliderBattery.Height = HudPixels(20);

            hudEmpty = CreateHudLabel("No controls available for this device.", 10, HudMuted);
            hudEmpty.Bounds = new Rectangle(0, HudPixels(16), HudPixels(290), HudPixels(30));
            hudEmpty.Visible = false;
            viewport.Controls.Add(hudEmpty);

            var pageLinks = new List<(HudPage Page, RButton Button)>();
            var filterLinks = new List<(HudFilter Filter, RButton Button)>();
            LoadHudLayout();

            void Navigate()
            {
                SelectHudPad(null);
                HighlightHudDrop(null);
                viewport.SuspendLayout();

                headingRow.Visible=hudPage!=HudPage.Settings;
                heading.Text = pageLinks.First(link => link.Page == RailPage(hudPage)).Button.AccessibleName;
                bool quick = hudPage == HudPage.Quick;
                ApplyCosmicHudLayers();

                toolTabs.Visible = RailPage(hudPage) == HudPage.Tools;
                foreach (RButton tab in toolTabs.Controls) tab.Activated = tab.Tag is HudPage target && target == hudPage;
                filters.Visible = quick;
                profiles.Visible = quick && !editingHud && hudFilter is HudFilter.All or HudFilter.System;
                settingsTab.Activated = hudPage == HudPage.Settings;
                edit.Visible = quick;
                reset.Visible = quick && editingHud;
                edit.Text = editingHud ? "Done" : "Edit layout";
                hudPageIndex = 0;
                foreach (var link in pageLinks)
                    link.Button.Activated = link.Page == RailPage(hudPage);
                foreach (var link in filterLinks)
                    link.Button.Activated = link.Filter == hudFilter;
                viewport.ResumeLayout(false);
                LayoutHudCards();
            }
            padRailTarget = () => pageLinks.FirstOrDefault(link => link.Page == RailPage(hudPage)).Button;
            var history = new Stack<(HudPage Page, HudFilter Filter, SettingsArea? Area, Control? Focus)>();
            void RememberLocation() => history.Push((hudPage, hudFilter, settingsBrowser.Current,
                PassiveOverlay ? padSelection : hudPage == HudPage.Remote ? lastStreamingTile : ScreenNavigation.FocusedWithin(this)));
            void ResetHudLanding()
            {
                history.Clear();
                settingsBrowser.Open(null,false);
                editingHud = false;
                hudPage = OpeningMixerDock ? HudPage.Mixer : firstSidebarPage;
                hudFilter = HudFilter.All;
                Navigate();
                if (!PassiveOverlay) ControllerNavigation.FocusFirst(viewport);
            }
            VisibleChanged += (_, _) =>
            {
                if (Visible && !ScreenNavigation.HasChildRoute(this)) ResetHudLanding();
            };
            backHudPage = () =>
            {
                if(hudPage==HudPage.Settings && settingsBrowser.Back())return true;
                if (editingHud)
                {
                    editingHud = false;
                    Navigate();
                    return true;
                }
                if (!history.TryPop(out var previous))
                {
                    if (hudPage == firstSidebarPage) return false;
                    hudPage = firstSidebarPage;
                    hudFilter = HudFilter.All;
                    Navigate();
                    return true;
                }
                (hudPage, hudFilter) = (previous.Page, previous.Filter);
                if(hudPage==HudPage.Settings)settingsBrowser.Open(previous.Area,false);
                Navigate();
                if (PassiveOverlay) SelectHudPad(previous.Focus);
                if (!PassiveOverlay && !ControllerNavigation.RestoreFocus(viewport, previous.Focus))
                    pageLinks.First(link => link.Page == RailPage(hudPage)).Button.Focus();
                return true;
            };
            returnToPerformance = () =>
            {
                hudPage = HudPage.Quick;
                Navigate();
            };
            selectHudFilter = filter =>
            {
                if (hudFilter == filter) return;
                if (!editingHud) RememberLocation();
                hudFilter = filter;
                Navigate();
            };
            navigateHudPage = page =>
            {
                if(page==HudPage.Browser)page=HudPage.Tools;
                var from = hudPage;
                long began = System.Diagnostics.Stopwatch.GetTimestamp();
                if(hudPage==page && page==HudPage.Settings){settingsBrowser.Back();return;}
                if (hudPage == page && !editingHud && hudPageIndex == 0) return;
                if (hudPage != page) RememberLocation();
                if(page==HudPage.Settings)settingsBrowser.Open(null,false);
                hudPage = page;
                editingHud = false;
                Navigate();
                double layoutMs = System.Diagnostics.Stopwatch.GetElapsedTime(began).TotalMilliseconds;
                if (!PassiveOverlay) ControllerNavigation.RestoreFocus(viewport, page == HudPage.Remote ? lastStreamingTile : null);
                double totalMs = System.Diagnostics.Stopwatch.GetElapsedTime(began).TotalMilliseconds;
                Logger.WriteLine($"Sidebar {from}->{page} layout={layoutMs:F1}ms total={totalMs:F1}ms");
            };
            edit.Click += (_, _) =>
            {
                editingHud = !editingHud;
                hudFilter = HudFilter.All;
                Navigate();
            };
            reset.Click += (_, _) =>
            {
                hudOrder.Clear();
                hudCategoryOverrides.Clear();
                if (CommitPerformanceLayout()) Navigate();
            };

            (HudPage Page, string Name, HudGlyph Icon)[] pages =
            [
                (HudPage.Home, "Home & Game Library", HudGlyph.Home),
                (HudPage.Recompiled, "Recomp Launcher", HudGlyph.Controller),
                (HudPage.Quick, "Performance", HudGlyph.Frames),
                (HudPage.Capture, "Screenshots & Recording", HudGlyph.Capture),
                (HudPage.Media, "Media", HudGlyph.Media),
                (HudPage.Mixer, "Audio Mixer", HudGlyph.Mixer),
                (HudPage.Remote, "Streaming", HudGlyph.Streaming),
                (HudPage.Shortcuts, "App Shortcuts", HudGlyph.Shortcuts),
                (HudPage.Tools, "Tools", HudGlyph.Tools),
                (HudPage.Settings, "Settings", HudGlyph.Settings)
            ];
            Color[] railColors = [CosmicAccents[0], CosmicAccents[1], CosmicAccents[2], CosmicAccents[3],
                CosmicAccents[4], Color.SkyBlue, Color.CornflowerBlue, Color.MediumTurquoise, Color.Plum, Color.PeachPuff, Color.LightSalmon];
            foreach (var (page, name, icon) in pages)
            {
                var button = ConfigureHudLink(new HudSidebarButton(), "", name, icon);
                hudRailColors[button] = railColors[pageLinks.Count % railColors.Length];
                button.Height = HudPixels(37);
                button.Click += (_, _) =>
                {
                    navigateHudPage?.Invoke(page);
                };
                button.AccessibleDescription = name;
                railLinks.Controls.Add(button);
                button.BringToFront();
                pageLinks.Add((page, button));
                sidebarEntries.Add(new(page, name, icon, button));
            }

            railLinks.Controls.Add(libraryLink);
            railLinks.Controls.Add(power);
            sidebarEntries.Add(new(HudPage.LibraryShortcut, "Return to library", HudGlyph.Controller, libraryLink));
            sidebarEntries.Add(new(HudPage.PowerMenu, "Power menu", HudGlyph.Shutdown, power));
            EnableSidebarReordering(railLinks);

            (HudFilter Filter, string Name)[] filterItems =
            [
                (HudFilter.All, "All"), (HudFilter.Display, "Display"), (HudFilter.Frames, "Frames"),
                (HudFilter.Gpu, "GPU"), (HudFilter.System, "System"), (HudFilter.Scaling, "Scaling"),
                (HudFilter.Battery, "Battery"), (HudFilter.Controller, "Controller")
            ];
            foreach (var (filter, name) in filterItems)
            {
                var button = CreateHudLink(name, name);
                button.TabGlyph = filter switch
                {
                    HudFilter.Display => HudGlyph.Display, HudFilter.Frames => HudGlyph.Frames,
                    HudFilter.Gpu => HudGlyph.Chip, HudFilter.System => HudGlyph.Settings,
                    HudFilter.Scaling => HudGlyph.Scale, HudFilter.Battery => HudGlyph.Battery,
                    HudFilter.Controller => HudGlyph.Controller, _ => HudGlyph.Layers
                };
                button.Font = new Font("Segoe UI Semibold", 8.5f);
                button.Disposed += (_, _) => button.Font.Dispose();
                button.Click += (_, _) => selectHudFilter(filter);
                hudDropTargets.Add(button, source =>
                {
                    if (filter == HudFilter.All) hudCategoryOverrides.Remove(source);
                    else hudCategoryOverrides[source] = filter;
                    if (CommitPerformanceLayout()) selectHudFilter(filter);
                });
                float width = filter switch
                {
                    HudFilter.Controller => 17,
                    HudFilter.All or HudFilter.Gpu => 9,
                    _ => 13
                };
                filters.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, width));
                filters.Controls.Add(button, filterLinks.Count, 0);
                filterLinks.Add((filter, button));
            }

            Controls.Add(main);
            Controls.Add(rail);
            InitializeCosmicLive(main, rail);
            hudPage = firstSidebarPage;
            Navigate();
            ApplyHudTheme();
            ResumeLayout(true);
        }

        private Label CreateHudLabel(string text, int size, Color color) => size >= 13 ? new CosmicHeading
        {
            UseMnemonic = false,
            Text = text,
            TextAlign = ContentAlignment.MiddleLeft,
            ForeColor = color,
            Font = CosmicTypography.Heading(size)
        } : new GHelper.UI.CosmicLabel()
        {
            Text = text,
            TextAlign = ContentAlignment.MiddleLeft,
            ForeColor = color,
            Font = new Font(Font.FontFamily, size, FontStyle.Bold)
        };

        private void CompactHudTable(TableLayoutPanel table, int rowHeight)
        {
            foreach (RowStyle row in table.RowStyles)
            {
                if (row.SizeType == SizeType.Absolute && row.Height > 25)
                    row.Height = HudPixels(rowHeight);
            }
            table.Height = (int)table.RowStyles.Cast<RowStyle>().Sum(row =>
                row.SizeType == SizeType.Absolute ? row.Height : HudPixels(rowHeight));
        }

        private void AlignHudSensorLabel(Panel header, Label sensor, int widthPercent = 50)
        {
            void Align()
            {
                sensor.Width = header.ClientSize.Width * widthPercent / 100;
                sensor.Left = header.ClientSize.Width - sensor.Width;
            }
            header.SizeChanged += (_, _) => Align();
            Align();
        }

        private void AddHudAction(RButton button, HudFilter filter, HudGlyph icon, bool toggle = false,
            HudPage page = HudPage.Quick, bool fullWidth = false, SettingsArea area=SettingsArea.Advanced)
        {
            StyleHudButton(button, icon, toggle);
            button.Dock = DockStyle.None;
            if(page==HudPage.Settings){settingsBrowser.Register(area,button,button);return;}
            hudViewport!.Controls.Add(button);
            AddHudCard(button, button, page, filter, icon,
                string.IsNullOrEmpty(button.Name) ? button.AccessibleName ?? button.Text : button.Name, fullWidth);
        }

        private Color HudTileAccent(HudGlyph icon, HudFilter filter)
        {
            if (AppConfig.Get("cosmic_accent", 0) != 0) return CosmicAccent;
            if (icon is HudGlyph.Controller or HudGlyph.Settings) return CosmicAccents[3];
            if (filter.HasFlag(HudFilter.Scaling)) return CosmicAccents[2];
            if (filter.HasFlag(HudFilter.System) || filter == HudFilter.Frames) return CosmicAccents[1];
            return HudAccent;
        }

        private void AddHudSection(Panel section, HudPage page, HudGlyph icon, string heading,
            HudFilter filter = HudFilter.All, bool fullWidth = false, SettingsArea area=SettingsArea.Advanced)
        {
            var surface = new HudPaintPanel { BackColor = Color.Transparent };
            surface.Paint += (_, e) =>
            {
                HudDrawing.Surface(e.Graphics, surface.ClientRectangle, HudPixels(12), HudSurface, HudBorder);
                HudDrawing.Icon(e.Graphics, icon, new Point(HudPixels(24), HudPixels(22)), HudPixels(24), HudTileAccent(icon, filter));
                CosmicTypography.Draw(e.Graphics, heading, CosmicTypography.Command, new Rectangle(HudPixels(44), 0,
                    Math.Max(0, surface.Width - HudPixels(53)), HudPixels(43)), HudText, HudTileAccent(icon, filter),
                    ContentAlignment.MiddleLeft, .38f);
            };
            surface.Padding = new Padding(HudPixels(10), HudPixels(39), HudPixels(10), HudPixels(7));
            section.Padding = Padding.Empty;
            surface.Controls.Add(section);
            section.BackColor = HudSurface;
            if(page==HudPage.Settings){
                if(section.AutoSize && section!=panelKeyboard && section!=panelVersion && section!=panelStartup && area!=SettingsArea.Utilities){
                    // CosmicStack adds top-docked controls in reverse z-order.
                    int tabIndex=0;
                    foreach(Control row in section.Controls.Cast<Control>().Reverse()){
                        row.TabIndex=tabIndex++;
                        if(row is CheckBox check)check.AutoSize=false;
                        if(row is Button or CheckBox)row.Height=HudPixels(43);
                    }
                }
                settingsBrowser.Register(area,surface,section);
                return;
            }
            hudViewport!.Controls.Add(surface);
            AddHudCard(surface, section, page, filter, icon, heading, fullWidth);
            section.VisibleChanged += (_, _) => QueueHudLayout();
            section.SizeChanged += (_, _) => QueueHudLayout();
        }

        private void AddHudCard(Control surface, Control content, HudPage page, HudFilter filter, HudGlyph icon, string title, bool fullWidth = false)
        {
            string id = $"{(surface == content ? "action" : "section")}:{title}";
            RButton? overview = null;
            if (page == HudPage.Quick)
            {
                string caption = surface == content ? surface.Text.Split('·')[0].Trim() : title;
                var tile = new HudTileButton { Text = caption, AccessibleName = caption + " overview" };
                overview = tile;
                StyleHudButton(overview, icon, false);
                overview.Dock = DockStyle.None;
                overview.Visible = false;
                hudViewport!.Controls.Add(overview);
                overview.Click += (_, _) =>
                {
                    if (editingHud) return;
                    var category = EffectiveHudFilter(id, filter);
                    foreach (var option in Enum.GetValues<HudFilter>())
                    {
                        if (option == HudFilter.All || (category & option) == 0) continue;
                        selectHudFilter?.Invoke(option);
                        return;
                    }
                };
                Point? dragStart = null;
                bool dragging = false;
                overview.MouseDown += (_, e) =>
                {
                    if (!editingHud || e.Button != MouseButtons.Left) return;
                    dragStart = e.Location;
                    tile.Capture = true;
                };
                overview.MouseMove += (_, e) =>
                {
                    if (!editingHud || e.Button != MouseButtons.Left || dragStart is not { } start) return;
                    var threshold = SystemInformation.DragSize;
                    dragging |= Math.Abs(e.X - start.X) > threshold.Width / 2 || Math.Abs(e.Y - start.Y) > threshold.Height / 2;
                    if (dragging) HighlightHudDrop(HudDropTargetAt(tile.PointToScreen(e.Location), tile));
                };
                tile.BeforeMouseRelease = e =>
                {
                    if (e.Button != MouseButtons.Left) return;
                    var target = editingHud && dragging ? HudDropTargetAt(tile.PointToScreen(e.Location), tile) : null;
                    dragStart = null;
                    dragging = false;
                    HighlightHudDrop(null);
                    if (target != null) hudDropTargets[target](id);
                };
                tile.MouseCaptureChanged += (_, _) =>
                {
                    if (tile.Capture) return;
                    dragStart = null;
                    dragging = false;
                    HighlightHudDrop(null);
                };
                hudDropTargets.Add(tile, source => MoveHudCard(source, id));
            }
            hudCards.Add(new(surface, content, page, filter, id, overview, fullWidth));
        }

        private void InitializeHudPager(Panel viewport)
        {
            hudPager = new Panel { Visible = false, BackColor = HudBackground };
            hudPrevious = CreateHudLink("‹", "Previous page");
            hudNext = CreateHudLink("›", "Next page");
            hudPrevious.Dock = DockStyle.Left;
            hudNext.Dock = DockStyle.Right;
            hudPrevious.Width = hudNext.Width = HudPixels(40);
            hudPageNumber = CreateHudLabel("", 9, HudMuted);
            hudPageNumber.Dock = DockStyle.Fill;
            hudPageNumber.TextAlign = ContentAlignment.MiddleCenter;
            hudPager.Controls.Add(hudPageNumber);
            hudPager.Controls.Add(hudPrevious);
            hudPager.Controls.Add(hudNext);
            hudPrevious.Click += (_, _) => { hudPageIndex--; LayoutHudCards(); };
            hudNext.Click += (_, _) => { hudPageIndex++; LayoutHudCards(); };
            viewport.Controls.Add(hudPager);
        }

        private HudFilter EffectiveHudFilter(string id, HudFilter filter) => hudCategoryOverrides.GetValueOrDefault(id, filter);

        private static bool HudCardAvailable(HudCard card) => card.Id switch
        {
            "section:Spotify" => AppConfig.IsNotFalse("cosmic_spotify_widget"),
            "section:PlayStation Streaming" => BackgroundActivity.PlayStation,
            "section:Streaming" => !BackgroundActivity.PlayStation &&
                (BackgroundActivity.Streaming || GHelper.Streaming.RemoteSettings.Hosts().Length > 0),
            _ => true
        };

        private IEnumerable<HudCard> OrderedPerformanceCards()
        {
            var cards = hudCards.Where(card => card.Page == HudPage.Quick).ToDictionary(card => card.Id);
            foreach (string id in hudOrder)
                if (cards.Remove(id, out var card)) yield return card;
            foreach (var card in cards.Values) yield return card;
        }

        private RButton? HudDropTargetAt(Point screen, RButton source) => hudDropTargets.Keys.FirstOrDefault(target =>
            target != source && target.Visible && target.IsHandleCreated &&
            target.RectangleToScreen(target.ClientRectangle).Contains(screen) &&
            target.Parent!.RectangleToScreen(target.Parent.ClientRectangle).Contains(screen));

        private void HighlightHudDrop(RButton? target)
        {
            if (hudDropHighlight == target) return;
            if (hudDropHighlight != null)
            {
                hudDropHighlight.HudDropHighlighted = false;
                hudDropHighlight.Invalidate();
            }
            hudDropHighlight = target;
            if (target != null)
            {
                target.HudDropHighlighted = true;
                target.Invalidate();
            }
        }

        private bool CommitPerformanceLayout()
        {
            if (SaveHudLayout()) return true;
            LayoutHudCards();
            ScreenNavigation.Message(this, "The previous tile layout was restored. Check settings storage before retrying.", "Performance");
            return false;
        }

        private void MoveHudCard(string source, string target)
        {
            if (source == target) return;
            var order = OrderedPerformanceCards().Select(card => card.Id).ToList();
            int position = order.IndexOf(target);
            if (position < 0 || !order.Remove(source)) return;
            order.Insert(position, source);
            hudOrder = order;
            if (CommitPerformanceLayout()) LayoutHudCards();
        }

        // A transparent child asks its parent to paint the animated backdrop.
        // Present the backdrop, surface and heading in the same paint transaction.
        private sealed class HudPaintPanel : Panel
        {
            internal HudPaintPanel()
            {
                DoubleBuffered = true;
                ResizeRedraw = true;
            }
        }

        private sealed class HudViewport : Panel
        {
            internal HudViewport()
            {
                DoubleBuffered = true;
                ResizeRedraw = true;
                HiddenScrollbars.Attach(this);
            }
        }

        private void QueueHudLayout()
        {
            if (layingOutHud || hudLayoutPending || !IsHandleCreated || IsDisposed) return;
            hudLayoutPending = true;
            BeginInvoke(() =>
            {
                hudLayoutPending = false;
                LayoutHudCards();
            });
        }

        private void LayoutHudCards()
        {
            var viewport = hudViewport!;
            if (layingOutHud || !viewport.Visible) return;
            layingOutHud = true;
            viewport.SuspendLayout();
            try
            {
                bool settings=hudPage==HudPage.Settings;
                settingsBrowser.Visible=settings;
                if(captureStudio!=null)captureStudio.Visible=hudPage==HudPage.Capture;
                if(settings || hudPage==HudPage.Capture){
                    foreach(var card in hudCards){
                        card.Surface.Visible=false;
                        if(card.Overview!=null)card.Overview.Visible=false;
                    }
                    hudPager!.Visible=hudEmpty!.Visible=false;
                    if(settings)settingsBrowser.BringToFront();
                    else captureStudio?.BringToFront();
                    return;
                }
                bool performance = hudPage == HudPage.Quick;
                bool overview = performance && (editingHud || hudFilter == HudFilter.All);
                int gap = HudPixels(overview ? 3 : 5);
                int total = Math.Max(1, viewport.Width);
                int half = Math.Max(1, (total - gap) / 2);

                var visibleCards = new List<(Control Surface, int Height, bool FullWidth)>();
                var ordered = performance ? OrderedPerformanceCards() : hudCards.Where(card => card.Page == hudPage);
                var eligible = ordered.Where(HudCardAvailable)
                    .Where(card => !performance || hudFilter == HudFilter.All ||
                        (EffectiveHudFilter(card.Id, card.Filter) & hudFilter) != 0).ToArray();
                int overviewRows = Math.Max(1, (eligible.Length + 1) / 2);
                int compactHeight = Math.Clamp((viewport.ClientSize.Height - gap) / overviewRows - gap,
                    HudPixels(29), HudPixels(42));
                var allowed = eligible.ToHashSet();
                foreach (var card in hudCards)
                {
                    bool canShow = allowed.Contains(card);
                    bool summary = canShow && overview && (editingHud || card.Surface != card.Content);
                    card.Surface.Visible = canShow && !summary;
                    if (card.Overview != null)
                        card.Overview.Visible = summary;
                }
                foreach (var card in eligible)
                {
                    bool summary = overview && (editingHud || card.Surface != card.Content);
                    Control surface = summary ? card.Overview! : card.Surface;
                    if (!summary && !card.Content.Visible)
                    {
                        surface.Bounds = Rectangle.Empty;
                        continue;
                    }
                    if (summary)
                        UpdateHudOverview(card);
                    surface.Width = card.FullWidth ? total : half;
                    surface.PerformLayout();
                    int height = overview ? compactHeight : HudPixels(54);
                    if (card.Page == HudPage.Mixer)
                    {
                        // The single mixer card owns the entire usable Side Hub viewport.
                        height = Math.Max(surface.Padding.Vertical + 1, viewport.ClientSize.Height - gap * 2);
                        card.Content.Dock = DockStyle.Fill;
                    }
                    else if (!summary && surface != card.Content)
                        height = Math.Max(height, surface.Padding.Vertical + card.Content.Height);
                    visibleCards.Add((surface, height, card.FullWidth));
                }

                var rows = new List<(int First, int Count, int Height)>();
                for (int i = 0; i < visibleCards.Count;)
                {
                    bool pair = !visibleCards[i].FullWidth && i + 1 < visibleCards.Count && !visibleCards[i + 1].FullWidth;
                    rows.Add((i, pair ? 2 : 1, pair ? Math.Max(visibleCards[i].Height, visibleCards[i + 1].Height) : visibleCards[i].Height));
                    i += pair ? 2 : 1;
                }

                // Allocate the remaining height to the live grid after measuring the action rows.
                if (shelfLayouts.TryGetValue(hudPage, out var shelf))
                {
                    int index = rows.FindIndex(r => visibleCards[r.First].Surface == shelf.Surface);
                    if (index >= 0)
                    {
                        var row = rows[index];
                        int free = viewport.ClientSize.Height - gap - rows.Sum(r => r.Height + gap) + row.Height;
                        int height = shelf.Fit(free);
                        if (height > 0) rows[index] = (row.First, row.Count, height);
                    }
                }

                int pagerHeight = HudPixels(31);
                List<List<(int First, int Count, int Height)>> pages = [[]];
                bool needsPager = rows.Sum(row => row.Height + gap) + gap > viewport.ClientSize.Height;
                int reserved = needsPager ? pagerHeight + gap : 0;
                int remaining = viewport.ClientSize.Height - reserved - gap;
                foreach (var row in rows)
                {
                    if (needsPager && pages[^1].Count > 0 && row.Height > remaining)
                    {
                        pages.Add([]);
                        remaining = viewport.ClientSize.Height - reserved - gap;
                    }
                    pages[^1].Add(row);
                    remaining -= row.Height + gap;
                }
                hudPageIndex = Math.Clamp(hudPageIndex, 0, pages.Count - 1);
                var shownRows = pages[hudPageIndex];
                var shownIndices = shownRows.SelectMany(row => Enumerable.Range(row.First, row.Count)).ToHashSet();
                for (int i = 0; i < visibleCards.Count; i++)
                    visibleCards[i].Surface.Visible = shownIndices.Contains(i);

                int y = gap;
                foreach (var row in shownRows)
                {
                    visibleCards[row.First].Surface.Bounds = new Rectangle(0, y, visibleCards[row.First].FullWidth ? total : half, row.Height);
                    if (row.Count == 2)
                        visibleCards[row.First + 1].Surface.Bounds = new Rectangle(half + gap, y, half, row.Height);
                    y += row.Height + gap;
                }

                hudPager!.Visible = pages.Count > 1;
                if (hudPager.Visible)
                {
                    hudPager.Bounds = new Rectangle(0, viewport.ClientSize.Height - pagerHeight, total, pagerHeight);
                    hudPager.BringToFront();
                    hudPrevious!.Enabled = hudPageIndex > 0;
                    hudNext!.Enabled = hudPageIndex + 1 < pages.Count;
                    hudPageNumber!.Text = $"{hudPageIndex + 1} / {pages.Count}";
                }
                hudEmpty!.Visible = visibleCards.Count == 0;
            }
            finally
            {
                viewport.ResumeLayout();
                layingOutHud = false;
            }
        }

        private void UpdateHudOverview(HudCard card)
        {
            var button = card.Overview!;
            if (card.Surface == card.Content)
            {
                button.Text = card.Surface.Text.Split('·')[0].Trim();
                return;
            }
            string caption = button.AccessibleName!.Replace(" overview", "");
            string? value = caption switch
            {
                "Display" => cosmicResolution?.SelectedItem?.ToString(),
                "Refresh Rate" => labelSreen.Text,
                "Battery" => cosmicBattery?.Text,
                "FPS Limit" => buttonFPS.Text,
                _ => null,
            };
            button.Text = string.IsNullOrWhiteSpace(value) ? caption : $"{caption} · {value}";
        }

        private RButton CreateHudLink(string text, string name, HudGlyph icon = HudGlyph.None) =>
            ConfigureHudLink(new RButton(), text, name, icon);

        private T ConfigureHudLink<T>(T button, string text, string name, HudGlyph icon) where T : RButton
        {
            button.Text = text;
            button.AccessibleName = name;
            button.Dock = DockStyle.Fill;
            button.Margin = new Padding(HudPixels(2));
            button.UseVisualStyleBackColor = false;
            StyleHudButton(button, icon, false, true);
            return button;
        }

        private void StyleHudButton(RButton button, HudGlyph icon, bool toggle, bool centered = false)
        {
            button.HudAppearance = new HudButtonAppearance(icon, HudSurface, HudSelected, HudBorder,
                HudText, HudMuted, HudAccent, toggle, centered);
            button.Font = hudTileFont;
            button.Cursor = Cursors.Hand;
        }

        private void ApplyHudTheme()
        {
            BackColor = HudBackground;
            ForeColor = HudText;
            StyleHudControls(Controls);
            if (hudReadings != null)
            {
                hudReadings.Accent = HudAccent;
                hudReadings.ForeColor = HudText;
                hudReadings.BackColor = HudSurface;
                hudReadings.Invalidate();
            }
        }

        private void StyleHudControls(Control.ControlCollection controls)
        {
            foreach (Control control in controls)
            {
                switch (control)
                {
                    case RButton button:
                        button.BackColor = HudRail;
                        button.ForeColor = HudText;
                        button.BorderRadius = 13;
                        button.FlatAppearance.BorderColor = HudBorder;
                        button.TextAlign = ContentAlignment.MiddleCenter;
                        button.ImageAlign = ContentAlignment.MiddleCenter;
                        if (button.HudAppearance is { } appearance)
                        {
                            var card = hudCards.Find(item => item.Surface == button || item.Overview == button);
                            bool rail = hudRailColors.TryGetValue(button, out var railColor);
                            button.HudAppearance = appearance with
                            {
                                Accent = rail ? railColor : card == null ? HudAccent : HudTileAccent(appearance.Icon, card.Filter),
                                Selected = rail ? RButton.Shift(HudSurface, railColor, .19f) : HudSelected,
                                ColorizeIcon = rail
                            };
                        }
                        break;
                    case RComboBox combo:
                        combo.BackColor = combo.ButtonColor = HudRail;
                        combo.ForeColor = HudText;
                        combo.ArrowColor = HudAccent;
                        combo.BorderColor = HudBorder;
                        combo.DropDownWidth = Math.Max(combo.Width, 160);
                        break;
                    case Slider slider:
                        slider.accentColor = HudAccent;
                        slider.borderColor = HudText;
                        break;
                    case CheckBox checkbox:
                        checkbox.BackColor = HudSurface;
                        checkbox.ForeColor = HudText;
                        break;
                    case TextBoxBase textBox:
                        textBox.BackColor = HudRail;
                        textBox.ForeColor = HudText;
                        break;
                    case NumericUpDown numeric:
                        numeric.BackColor = HudRail;
                        numeric.ForeColor = HudText;
                        break;
                    case Label label when label.Name == "cosmicBrand":
                        label.ForeColor = HudAccent;
                        break;
                }
                control.Invalidate();
                StyleHudControls(control.Controls);
            }
        }
    }
}
