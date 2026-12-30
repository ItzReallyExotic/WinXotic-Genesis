using System.Drawing.Drawing2D;
using System.Runtime.InteropServices;

namespace GHelper.UI;

internal interface IHomeNavigation
{
    bool NavigateHome(int pressed);
    bool NavigateDirection(int direction) => false;
    bool HandleBack() => false;
    Control? WorkspaceNavigationScope => null;
}

internal interface IFullscreenHandoff
{
    bool KeepFullscreenOnHandoff { get; }
    Action? FullscreenHandoffAction => null;
}

internal static partial class ScreenNavigation
{
    private static readonly List<Route> routes = [];
    // A fullscreen route can hand off to a new fullscreen route while the old surface still
    // covers the screen. The new route must restore the owner state from before the first
    // route, not the intermediate disabled/fullscreen state captured while handing off.
    private static HandoffOwnerState? pendingHandoff;

    private sealed record HandoffOwnerState(Form Owner,
        (Control Control, bool Enabled, bool Visible)[] Prior,
        Rectangle Bounds, Size Maximum, FormBorderStyle Border, FormWindowState WindowState,
        int ClipStyleBefore, bool ClipChanged);

    private static HandoffOwnerState? TakeHandoffState(Form owner)
    {
        var state = pendingHandoff;
        pendingHandoff = null;
        return state != null && ReferenceEquals(state.Owner, owner) ? state : null;
    }

    internal static void RefreshAppearance()
    {
        foreach (var route in routes) route.RefreshAppearanceSurface();
    }

    internal static bool HasChildRoute(Form owner) => routes.Any(route => route.Owner == owner);
    // A routed screen borrows the actual Hub window. Rebase the return
    // rectangles as well as the visible surface when a monitor disappears.
    internal static bool RefitHudRoutes(Form owner, Rectangle display, Rectangle area, Rectangle dock)
    {
        var active = routes.Where(route => route.Owner == owner).ToArray();
        if (active.Length == 0) return false;
        var target = dock;
        var maximum = dock.Size;
        foreach (var route in active)
        {
            target = route.RefitHost(display, area, target, maximum);
            maximum = Size.Empty;
        }
        owner.MaximumSize = Size.Empty;
        owner.Bounds = target;
        return true;
    }
    internal static bool HasBlockingChildRoute(Form owner) => routes.Any(route => route.Owner == owner && route.ScreenForm is not IHomeNavigation);

    internal static void DismissOwnedRoutes(Form owner)
    {
        foreach (var route in routes.Where(route => route.Owner == owner || route.Owner.TopLevelControl == owner).Reverse().ToArray())
        {
            try { route.Dispose(); }
            catch (Exception ex) { Logger.WriteLine("Route dismiss failed: " + ex.GetType().Name); }
        }
    }

    internal static Control? FocusedWithin(Control container)
    {
        if (container.Focused) return container;
        foreach (Control child in container.Controls)
            if (child.ContainsFocus) return FocusedWithin(child);
        return null;
    }

    // Passive HUD windows hold WinForms focus without owning the system foreground
    // (so a game stays the Lossless Scaling target).
    internal static bool PassiveHudAcceptsInput(Form surface) =>
        surface is SettingsForm { PassiveOverlay: true, Visible: true, Enabled: true };

    internal static bool CanHandleBack(Form surface) =>
        surface.Visible && surface.Enabled && !HasChildRoute(surface) &&
        (surface.ContainsFocus || OwnsForeground(surface) || PassiveHudAcceptsInput(surface));

    private static bool OwnsForeground(Control surface) =>
        surface.TopLevelControl is Form { IsHandleCreated: true } host && GetForegroundWindow() == host.Handle;

    internal static bool CloseDropdown(Control surface)
    {
        if (FocusedWithin(surface) is not ComboBox { DroppedDown: true } combo) return false;
        if (combo is IControllerChoice choice) choice.Finish(false);
        else combo.DroppedDown = false;
        return true;
    }

    [DllImport("user32.dll")]
    private static extern nint GetForegroundWindow();
    internal static DialogResult Show(Form owner, Form screen)
    {
        using var route = new Route(owner, screen, true);
        while (!route.Completed && !owner.IsDisposed)
        {
            Application.DoEvents();
            if (!route.Completed) MsgWaitForMultipleObjectsEx(0, 0, 16, 0x04FF, 4);
        }
        return route.Result;
    }

    internal static async Task<DialogResult> ShowAsync(Form owner, Form screen)
    {
        if (owner.IsDisposed || owner.Disposing || HasBlockingChildRoute(owner)) return DialogResult.Cancel;
        using var route = new Route(owner, screen, true);
        return await route.Completion;
    }

    internal static void Open(Form owner, Form screen) => _ = new Route(owner, screen);
    internal static async Task<DialogResult> ShowFullscreenAsync(Form owner, Form screen)
    {
        if (owner.IsDisposed || owner.Disposing || HasChildRoute(owner)) return DialogResult.Cancel;
        using var route = new Route(owner, screen, keepScreen:true, fullscreen:true);
        return await route.Completion;
    }

    internal static void OpenFullscreen(Form owner, Form screen) => _ = new Route(owner, screen, fullscreen: true);

    internal static void SetSurfaceOpacity(Control surface, byte opacity)
    {
        if (!surface.IsHandleCreated || surface.IsDisposed) return;
        const int extendedStyle = -20;
        const int layered = 0x80000;
        nint handle = surface.Handle;
        nint style = GetWindowLongPtr(handle, extendedStyle);
        // Removing WS_EX_LAYERED from a live child surface can leave its foreground unpainted.
        if (opacity == 255 && (style & layered) == 0) return;
        if ((style & layered) == 0) SetWindowLongPtr(handle, extendedStyle, style | layered);
        SetLayeredWindowAttributes(handle, 0, opacity, 2);
    }

    internal static void Menu(Form owner, string title, ToolStripItemCollection items)
    {
        using var screen = new RForm { Text = title, ClientSize = new Size(470, 410) };
        var list = new FlowLayoutPanel { Dock = DockStyle.Fill, AutoScroll = true, WrapContents = false,
            FlowDirection = FlowDirection.TopDown, Padding = new Padding(12) };
        HiddenScrollbars.Attach(list);
        ToolStripItem? selected = null;
        foreach (ToolStripItem item in items)
        {
            if (item is ToolStripSeparator || !item.Available) continue;
            var button = new RButton { Text = item.Text, Enabled = item.Enabled, Width = 290, Height = 36 };
            button.Click += (_, _) => { selected = item; screen.DialogResult = DialogResult.OK; };
            list.Controls.Add(button);
        }
        screen.Controls.Add(list);
        if (Show(owner, screen) == DialogResult.OK) selected?.PerformClick();
    }

    internal static DialogResult Message(Form? owner, string text, string title, MessageBoxButtons buttons = MessageBoxButtons.OK)
    {
        if (owner == null || owner.IsDisposed) { Logger.WriteLine(text); return DialogResult.Cancel; }
        if (owner.InvokeRequired) return (DialogResult)owner.Invoke(() => Message(owner, text, title, buttons));
        using var screen = new RForm { Text = title, ClientSize = new Size(470, 210) };
        var message = new TextBox { Multiline = true, ReadOnly = true, ScrollBars = ScrollBars.Vertical,
            Text = text, Dock = DockStyle.Fill, BorderStyle = BorderStyle.None };
        var footer = new FlowLayoutPanel { Dock = DockStyle.Bottom, Height = 48 };
        var choices = buttons switch
        {
            MessageBoxButtons.YesNo => new[] { DialogResult.No, DialogResult.Yes },
            MessageBoxButtons.YesNoCancel => [DialogResult.Cancel, DialogResult.No, DialogResult.Yes],
            MessageBoxButtons.OKCancel => [DialogResult.Cancel, DialogResult.OK],
            MessageBoxButtons.RetryCancel => [DialogResult.Cancel, DialogResult.Retry],
            _ => [DialogResult.OK]
        };
        foreach (var choice in choices)
            footer.Controls.Add(new RButton { Text = choice.ToString(), DialogResult = choice, AutoSize = true, Height = 34 });
        screen.Controls.Add(message);
        screen.Controls.Add(footer);
        return Show(owner, screen);
    }

    private sealed class Route : IDisposable, IMessageFilter
    {
        private readonly Form owner;
        private readonly Form screen;
        private readonly Panel shell = new() { Visible = false, BackColor = RForm.FirstFrameColor };
        private readonly Panel body = new() { BackColor = RForm.FirstFrameColor };
        private readonly System.Windows.Forms.Timer timer = new() { Interval = 35 };
        private readonly (Control Control, bool Enabled, bool Visible)[] prior;
        private readonly bool concealHud;
        private readonly Control? focus;
        private Rectangle originalBounds;
        private Size originalMaximum;
        private readonly FormBorderStyle originalBorder;
        private readonly FormWindowState originalWindowState;
        private readonly bool keepScreen;
        private readonly bool fullscreen;
        private readonly int ownerStyleBeforeClip;
        private readonly bool ownerClipChanged;
        private readonly IButtonControl? originalCancelButton;
        private int headerHeight;
        private readonly Size initialContent;
        private readonly int initialDpi;
        private bool positioning;
        private readonly bool fitSettings;
        private float appliedScale = 1;
        private bool expanded;
        private DialogResult? leaving;
        private ushort previousInput;
        private int heldDirection;
        private long nextDirection;
        private readonly TaskCompletionSource<DialogResult> completion = new(TaskCreationOptions.RunContinuationsAsynchronously);
        internal Task<DialogResult> Completion => completion.Task;
        internal bool Completed { get; private set; }
        internal DialogResult Result { get; private set; } = DialogResult.Cancel;
        internal Form Owner => owner;
        internal Form ScreenForm => screen;

        internal Rectangle RefitHost(Rectangle display, Rectangle area, Rectangle previous, Size maximum)
        {
            originalBounds = previous;
            originalMaximum = maximum;
            expanded = true;
            if (fullscreen || previous == display) return display;
            return RouteLayout.Fit(area, previous, owner.Size - owner.ClientSize,
                new Size(Math.Max(initialContent.Width, screen.MinimumSize.Width),
                         Math.Max(initialContent.Height, screen.MinimumSize.Height)), headerHeight);
        }

        internal Route(Form owner, Form screen, bool keepScreen = false, bool fullscreen = false)
        {
            HiddenScrollbars.Attach(body);
            this.owner = owner;
            this.screen = screen;
            long routeStarted = Environment.TickCount64;
            Logger.Navigation(screen.GetType().Name + (fullscreen ? " fullscreen" : ""));
            this.keepScreen = keepScreen;
            this.fullscreen = fullscreen;
            var inherited = TakeHandoffState(owner);
            if (fullscreen)
            {
                // RForm clears WS_CLIPCHILDREN, so an animated RForm background can paint
                // over non-layered fullscreen child windows. Clip children while the route is active.
                const int clipChildren = 0x02000000;
                int currentStyle = (int)GetWindowLongPtr(owner.Handle, -16);
                if (inherited != null)
                {
                    // The handing-off route already changed the style. Keep its original
                    // snapshot so this route restores the real pre-fullscreen style on exit.
                    ownerStyleBeforeClip = inherited.ClipStyleBefore;
                    ownerClipChanged = inherited.ClipChanged;
                    int clippedStyle = currentStyle | clipChildren;
                    if (clippedStyle != currentStyle) SetWindowLongPtr(owner.Handle, -16, (nint)clippedStyle);
                }
                else
                {
                    ownerStyleBeforeClip = currentStyle;
                    int clippedStyle = ownerStyleBeforeClip | clipChildren;
                    if (clippedStyle != ownerStyleBeforeClip)
                    {
                        SetWindowLongPtr(owner.Handle, -16, (nint)clippedStyle);
                        ownerClipChanged = true;
                    }
                }
            }
            originalCancelButton = screen.CancelButton;
            // Console startup must not present the small HUD before the fullscreen surface.
            bool revealFullscreen = fullscreen && owner.TopLevel && !owner.Visible;
            if (!fullscreen && owner.TopLevel && !owner.Visible) owner.Show();
            focus = FocusedWithin(owner) ?? owner.ActiveControl;
            if (inherited != null)
            {
                originalBounds = inherited.Bounds;
                originalMaximum = inherited.Maximum;
                originalBorder = inherited.Border;
                originalWindowState = inherited.WindowState;
            }
            else
            {
                originalBounds = owner.Bounds;
                originalMaximum = owner.MaximumSize;
                originalBorder = owner.FormBorderStyle;
                originalWindowState = owner.WindowState;
            }
            concealHud = !fullscreen && owner is SettingsForm or Library.CosmicLibraryForm or Library.LibraryDialog or Library.CosmicAppearancePage or Streaming.ExoticPlayStationPage;
            if (screen.TopLevel && screen.Owner != null) screen.Owner = null;
            screen.TopMost = false;
            fitSettings = !fullscreen && owner is SettingsForm && screen is
                (Fans or Handheld or Matrix or Slash or Extra or AsusMouseSettings or AsusHeadsetSettings or AsusKeyboardSettings);
            initialContent = screen.ClientSize;
            if (fitSettings)
            {
                initialContent = new Size(Math.Max(screen.MinimumSize.Width, screen.ClientSize.Width),
                    Math.Max(screen.MinimumSize.Height, screen is Fans fans
                        ? Math.Max(fans.SliderHeight, screen.ClientSize.Height) : screen.ClientSize.Height));
                // Font-based autoscaling would apply the fit factor twice.
                if (screen.AutoScaleMode == AutoScaleMode.Font) screen.AutoScaleMode = AutoScaleMode.None;
                screen.AutoSize = false;
                screen.AutoScroll = false;
            }
            initialDpi = screen.DeviceDpi;
            screen.TopLevel = false;
            screen.FormBorderStyle = FormBorderStyle.None;
            screen.DialogResult = DialogResult.None;
            prior = owner.Controls.Cast<Control>().Select(control =>
            {
                if (inherited != null)
                    foreach (var saved in inherited.Prior)
                        if (ReferenceEquals(saved.Control, control)) return saved;
                return (control, control.Enabled, control.Visible);
            }).ToArray();
            var header = new Panel { Dock = DockStyle.Top, Height = 52, BackColor = Color.FromArgb(6, 16, 40), Padding = new Padding(10, 8, 10, 8) };
            var back = new RButton { Text = "Back", AccessibleName = "Back to previous screen", Dock = DockStyle.Left, Width = 78 };
            back.Click += (_, _) => Back();
            if (!fullscreen)
            {
                screen.CancelButton = back;
                back.DialogResult = DialogResult.None;
            }
            header.Controls.Add(new CosmicHeading { Text = screen.Text, Dock = DockStyle.Fill, TextAlign = ContentAlignment.MiddleCenter,
                Font = CosmicTypography.Primary,
                AutoEllipsis = true, ForeColor = RForm.foreMain });
            header.Controls.Add(back);
            header.Paint += (_, e) =>
            {
                if (header.Width < 2) return;
                var stripe = new Rectangle(0, header.Height - 2, header.Width, 2);
                using var brush = new LinearGradientBrush(stripe, RForm.CosmicAccent, RForm.CosmicAccents[3], 0f);
                e.Graphics.FillRectangle(brush, stripe);
            };
            shell.Controls.Add(body);
            if (fullscreen) header.Dispose();
            else
            {
                shell.Controls.Add(header);
                headerHeight = header.Height;
            }
            owner.Controls.Add(shell);
            shell.BringToFront();
            if (!fullscreen && (screen is Library.CosmicAppearancePage || owner is not (Library.CosmicLibraryForm or Library.LibraryDialog)))
            {
                shell.HandleCreated += (_, _) => RefreshAppearanceSurface();
                RefreshAppearanceSurface();
            }
            body.Controls.Add(screen);
            screen.FormClosed += ScreenClosed;
            owner.Disposed += OwnerDisposed;
            owner.ClientSizeChanged += ViewportChanged;
            previousInput = GHelper.Library.LibraryGamepad.Read();
            routes.Add(this);
            if (owner is SettingsForm hud) hud.RefreshHudTopMost();
            Application.AddMessageFilter(this);
            if (owner is GHelper.Library.CosmicLibraryForm library) library.SetRouteActive(true);
            try
            {
                if (fullscreen)
                {
                    var destination = Screen.FromControl(owner).Bounds;
                    expanded = true;
                    owner.MaximumSize = Size.Empty;
                    owner.WindowState = FormWindowState.Normal;
                    if (owner.FormBorderStyle != FormBorderStyle.None)
                        owner.FormBorderStyle = FormBorderStyle.None;
                    owner.Bounds = destination;
                }
                else
                {
                    var area = Screen.FromControl(owner).WorkingArea;
                    if (owner.TopLevel)
                    {
                        var target = RouteLayout.Fit(area, owner.Bounds, owner.Size - owner.ClientSize,
                            new Size(Math.Max(initialContent.Width, screen.MinimumSize.Width), Math.Max(initialContent.Height, screen.MinimumSize.Height)), headerHeight);
                        if (target != owner.Bounds)
                        {
                            expanded = true;
                            owner.MaximumSize = Size.Empty;
                            owner.Bounds = target;
                        }
                    }
                }
                Position();
                if (screen is RForm themed) themed.InitTheme();
                screen.Show();
                shell.Show();
                if (!fullscreen && !Completed)
                {
                    screen.Shown += ViewportChanged;
                    if (fitSettings) screen.Layout += SettingsLayoutChanged;
                    screen.DpiChangedAfterParent += ViewportChanged;
                    Position();
                }
                if (Completed) return;
                foreach (var (control, _, _) in prior)
                {
                    control.Enabled = false;
                    if (concealHud) control.Hide();
                }
                if (revealFullscreen) owner.Show();
                Logger.WriteLine($"Transition route {screen.GetType().Name} visible in {Environment.TickCount64 - routeStarted} ms");
            }
            catch { Complete(DialogResult.Cancel, false); throw; }
            if (Completed) return;
            if (!fullscreen) screen.Focus();
            if (!screen.SelectNextControl(null, true, true, true, true) && !fullscreen) back.Focus();
            timer.Tick += (_, _) =>
            {
                if (screen.IsDisposed) { Complete(DialogResult.Cancel); return; }
                ushort input = Library.LibraryGamepad.Read();
                int pressed = input & ~previousInput;
                previousInput = input;
                if (leaving != null) return;
                if (screen.DialogResult != DialogResult.None) { Return(screen.DialogResult); return; }
                if ((fullscreen && !keepScreen) || !CanNavigate) { heldDirection = 0; return; }
                Control scope = shell;
                if (screen is IHomeNavigation { WorkspaceNavigationScope: { IsDisposed: false, Visible: true } workspace })
                    scope = workspace;
                var focused = scope == shell ? FocusedWithin(shell) ?? FocusedControl()
                    : FocusedWithin(scope) ?? scope;
                if ((pressed & Library.LibraryGamepad.Back) != 0 && Library.LibraryGamepad.TryBack(input))
                    Back();
                else if ((pressed & 0x1000) != 0) ControllerNavigation.Activate(focused, screen);
                else if (pressed != 0 && screen is IHomeNavigation home && home.NavigateHome(pressed))
                    heldDirection = 0;
                else
                {
                    int direction = ControllerNavigation.RepeatDirection(input, pressed, ref heldDirection, ref nextDirection);
                    if (direction == 0 || ControllerNavigation.Adjust(focused, direction)) return;
                    if (screen is IHomeNavigation directionHome && directionHome.NavigateDirection(direction)) return;
                    ControllerNavigation.Move(scope, focused, direction, scope == shell ? null : scope);
                }
            };
            timer.Start();
        }

        internal void RefreshAppearanceSurface()
        {
            if (screen is Library.CosmicAppearancePage || (!fullscreen && owner is SettingsForm))
                SetSurfaceOpacity(shell, Library.CosmicAppearance.Alpha("settings"));
            else if (!fullscreen && owner is not (Library.CosmicLibraryForm or Library.LibraryDialog))
                SetSurfaceOpacity(shell, 183);
        }

        private Control? FocusedControl()
        {
            Control? control = screen.ActiveControl;
            while (control is ContainerControl container && container.ActiveControl is { } nested) control = nested;
            return control;
        }

        private bool CanNavigate => routes.LastOrDefault() == this &&
            (shell.ContainsFocus || OwnsForeground(owner) || PassiveHudAcceptsInput(owner));

        public bool PreFilterMessage(ref Message message)
        {
            if ((fullscreen && !keepScreen) || message.Msg != 0x0100 || !CanNavigate) return false;
            if ((Keys)message.WParam != Keys.Escape) return false;
            Back();
            return true;
        }

        private void Back()
        {
            if (screen is IHomeNavigation navigation && navigation.HandleBack()) return;
            if (!CloseDropdown(shell)) Return(DialogResult.Cancel);
        }

        private void Return(DialogResult result)
        {
            if (leaving != null) return;
            leaving = result;
            // Commit after the current input handler unwinds.
            owner.BeginInvoke(() => Complete(result));
        }

        private void ViewportChanged(object? sender, EventArgs e) => Position();

        private void Position()
        {
            if (Completed || screen.IsDisposed || positioning) return;
            positioning = true;
            try
            {
                shell.Bounds = owner.ClientRectangle;
                int header = Math.Min(headerHeight, shell.ClientSize.Height);
                body.Bounds = new Rectangle(0, header, shell.ClientSize.Width, shell.ClientSize.Height - header);
                if (fullscreen)
                {
                    screen.Bounds = body.ClientRectangle;
                    return;
                }
                if (fitSettings)
                {
                    FitSettings();
                    return;
                }
                body.AutoScroll = screen.MinimumSize.Width > body.ClientSize.Width ||
                    screen.MinimumSize.Height > body.ClientSize.Height;
                screen.Bounds = new Rectangle(body.AutoScrollPosition,
                    new Size(Math.Max(body.ClientSize.Width, screen.MinimumSize.Width),
                        Math.Max(body.ClientSize.Height, screen.MinimumSize.Height)));
            }
            finally { positioning = false; }
        }

        private bool fitPending;
        private void SettingsLayoutChanged(object? sender, LayoutEventArgs e)
        {
            if (positioning || fitPending || Completed || !screen.IsHandleCreated) return;
            fitPending = true;
            screen.BeginInvoke(() => { fitPending = false; Position(); });
        }

        private void FitSettings()
        {
            var viewport = body.ClientSize;
            if (viewport.Width <= 0 || viewport.Height <= 0) return;
            double dpi = (double)screen.DeviceDpi / Math.Max(1, initialDpi);
            int width = (int)Math.Round(initialContent.Width * dpi);
            int height = (int)Math.Round(initialContent.Height * dpi);
            // Docked stacks can grow after hardware discovery or a tab change.
            int stack = screen is Fans fans ? fans.SliderHeight :
                screen.Controls.Cast<Control>().Where(c => c.Visible && c.Dock is DockStyle.Top or DockStyle.Bottom)
                    .Sum(c => c.Height) + screen.Padding.Vertical;
            if (stack > viewport.Height)
                height = Math.Max(height, (int)Math.Ceiling((stack + 4) / appliedScale));
            float target = RouteLayout.ScaleToFit(viewport, new Size(width, height));
            if (stack > viewport.Height || target < appliedScale - 0.001f ||
                (target > appliedScale + 0.001f && stack * target / appliedScale <= viewport.Height))
            {
                float factor = target / appliedScale;
                if (Math.Abs(factor - 1) > 0.001f)
                {
                    screen.SuspendLayout();
                    try
                    {
                        screen.Scale(new SizeF(factor, factor));
                        ScaleFonts(screen, factor);
                        appliedScale = target;
                    }
                    finally { screen.ResumeLayout(true); }
                }
            }
            screen.Bounds = body.ClientRectangle;
        }

        private readonly Dictionary<Control, Font> scaledFonts = new();
        private void ScaleFonts(Control root, float factor)
        {
            // Process explicit fonts before the inherited parent font changes.
            foreach (Control child in root.Controls) ScaleFonts(child, factor);
            if (root is not Form && !System.ComponentModel.TypeDescriptor.GetProperties(root)[nameof(Control.Font)]!.ShouldSerializeValue(root)) return;
            var old = root.Font;
            var scaled = new Font(old.FontFamily, Math.Max(1, old.Size * factor), old.Style, old.Unit);
            root.Font = scaled;
            if (scaledFonts.Remove(root, out var previous)) previous.Dispose();
            else root.Disposed += (_, _) =>
            {
                if (scaledFonts.Remove(root, out var last)) last.Dispose();
            };
            scaledFonts[root] = scaled;
        }

        private void ScreenClosed(object? sender, FormClosedEventArgs args) => Complete(screen.DialogResult, false);
        private void OwnerDisposed(object? sender, EventArgs args) => Complete(DialogResult.Cancel, false);

        private void Complete(DialogResult result, bool close = true)
        {
            if (Completed) return;
            if (close && keepScreen && screen is RForm kept)
            {
                screen.FormClosed -= ScreenClosed;
                bool left;
                try { left = kept.LeaveScreen(); }
                catch (Exception ex) { Logger.WriteLine("Route leave failed: " + ex.GetType().Name); left = false; }
                if (!left)
                {
                    screen.FormClosed += ScreenClosed;
                    screen.DialogResult = DialogResult.None;
                    leaving = null;
                    return;
                }
                close = false;
            }
            Completed = true;
            routes.Remove(this);
            Application.RemoveMessageFilter(this);
            if (!fullscreen && !screen.IsDisposed) screen.CancelButton = originalCancelButton;
            Result = result == DialogResult.None ? DialogResult.Cancel : result;
            try { timer.Stop(); } catch { }
            timer.Dispose();
            screen.FormClosed -= ScreenClosed;
            owner.Disposed -= OwnerDisposed;
            owner.ClientSizeChanged -= ViewportChanged;
            screen.Shown -= ViewportChanged;
            screen.Layout -= SettingsLayoutChanged;
            screen.DpiChangedAfterParent -= ViewportChanged;
            bool handedOff = false;
            try
            {
                bool keepHost = fullscreen && Result == DialogResult.OK && screen is IFullscreenHandoff { KeepFullscreenOnHandoff: true };
                if (keepHost && screen is IFullscreenHandoff { FullscreenHandoffAction: { } handoff } &&
                    !owner.IsDisposed && !owner.Disposing)
                {
                    // Open the destination route while this screen still covers the display.
                    // The current interface stays visible until the next surface is ready.
                    // Pass the original owner state so the replacing route restores the Side Hub
                    // instead of the intermediate disabled/fullscreen state.
                    var previousHandoff = pendingHandoff;
                    pendingHandoff = new HandoffOwnerState(owner, prior, originalBounds, originalMaximum,
                        originalBorder, originalWindowState, ownerStyleBeforeClip, ownerClipChanged);
                    try { handoff(); }
                    catch (Exception ex) { Logger.WriteLine("Fullscreen handoff failed: " + ex.GetType().Name + " " + ex.Message); }
                    finally { pendingHandoff = previousHandoff; }
                    handedOff = HasChildRoute(owner);
                    keepHost = handedOff;
                }
                if (close && !screen.IsDisposed)
                {
                    try { screen.DialogResult = Result; screen.Close(); }
                    catch (Exception ex) { Logger.WriteLine("Screen close failed: " + ex.GetType().Name); }
                }
                if (!owner.IsDisposed && !owner.Disposing)
                {
                    if (expanded && !keepHost)
                    {
                        owner.FormBorderStyle = originalBorder;
                        owner.MaximumSize = originalMaximum;
                        owner.Bounds = originalBounds;
                        owner.WindowState = originalWindowState;
                    }
                    owner.Controls.Remove(shell);
                    if (!handedOff)
                    {
                        if (ownerClipChanged && owner.IsHandleCreated)
                            // The owner may have hidden or changed state during this route.
                            SetWindowLongPtr(owner.Handle, -16, GetWindowLongPtr(owner.Handle, -16) & ~(nint)0x02000000);
                        foreach (var (control, enabled, visible) in prior)
                        {
                            if (control.IsDisposed) continue;
                            control.Enabled = enabled;
                            if (concealHud) control.Visible = visible;
                        }
                        if (!ControllerNavigation.RestoreFocus(owner, focus))
                            owner.SelectNextControl(null, true, true, true, true);
                        if (owner is GHelper.Library.CosmicLibraryForm library && !HasChildRoute(owner)) library.SetRouteActive(false);
                        if (owner is SettingsForm hud) hud.RefreshHudTopMost();
                    }
                }
            }
            finally
            {
                // Always remove the obsolete visual surface, event links and shell even after errors.
                if (!screen.IsDisposed)
                {
                    try { screen.Hide(); } catch { }
                    try { body.Controls.Remove(screen); } catch { }
                }
                try
                {
                    if (shell.Parent != null) shell.Parent.Controls.Remove(shell);
                }
                catch { }
                try { shell.Dispose(); } catch { }
                completion.TrySetResult(Result);
            }
        }

        public void Dispose() => Complete(DialogResult.Cancel);
    }

    [DllImport("user32.dll")]
    private static extern uint MsgWaitForMultipleObjectsEx(uint count, nint handles, uint milliseconds, uint wakeMask, uint flags);

    [DllImport("user32.dll", EntryPoint = "GetWindowLongPtrW")]
    private static extern nint GetWindowLongPtr(nint window, int index);

    [DllImport("user32.dll", EntryPoint = "SetWindowLongPtrW")]
    private static extern nint SetWindowLongPtr(nint window, int index, nint value);

    [DllImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool SetLayeredWindowAttributes(nint window, uint key, byte alpha, uint flags);

}
