using GHelper.Library;
using GHelper.UI;

namespace GHelper;

public partial class SettingsForm
{
    private Func<Control?, int, bool>? moveRecentGameFocus;
    private System.Windows.Forms.Timer? hudControllerTimer;

    private Action? startHudPolling;
    private Func<Control?>? padRailTarget = null;
    private Control? padSelection;
    private readonly PadOutline padOutline = new();

    // A passive window cannot use WinForms Focus(). Paint the selected
    // control after its normal renderer without adding an input surface.
    private sealed class PadOutline : NativeWindow
    {
        protected override void WndProc(ref Message m)
        {
            base.WndProc(ref m);
            if (m.Msg != 0x000f || Handle == 0 || Control.FromHandle(Handle) is not { Visible:true } item) return;
            var rect = item.ClientRectangle;
            int width = Math.Max(2, item.DeviceDpi / 40);
            rect.Inflate(-width, -width);
            if (rect.Width <= 0 || rect.Height <= 0) return;
            using var g = Graphics.FromHwnd(Handle);
            using var pen = new Pen(Color.FromArgb(255,211,76),width);
            g.DrawRectangle(pen,rect);
        }
    }

    private bool CanSelectPad(Control? item) => item is { Visible:true, Enabled:true, IsDisposed:false, CanSelect:true } && Contains(item);

    private void SelectHudPad(Control? item)
    {
        if (!PassiveOverlay || !CanSelectPad(item)) item = null;
        if (padSelection == item && (item == null || padOutline.Handle != 0)) return;
        if (padOutline.Handle != 0) padOutline.ReleaseHandle();
        if (padSelection is { IsDisposed:false }) padSelection.Invalidate();
        padSelection = item;
        if (item == null) return;
        for (var parent = item.Parent; parent != null; parent = parent.Parent)
            if (parent is ScrollableControl { AutoScroll:true } scroll) scroll.ScrollControlIntoView(item);
        if (item.IsHandleCreated) padOutline.AssignHandle(item.Handle);
        item.Invalidate();
    }

    private Control? PadLanding() => (hudViewport is {Visible:true} panel
        ? ControllerNavigation.FirstCandidate(panel) : null) ?? ControllerNavigation.FirstCandidate(this);

    private void BackFromHud()
    {
        if (ScreenNavigation.CloseDropdown(this)) return;
        if (backHudPage?.Invoke() != true) HideAll();
    }

    protected override bool ProcessCmdKey(ref Message message, Keys keys)
    {
        if (keys == Keys.Escape && ScreenNavigation.CanHandleBack(this))
        {
            BackFromHud();
            return true;
        }
        if (keys is Keys.Up or Keys.Down or Keys.Left or Keys.Right && ScreenNavigation.CanHandleBack(this))
        {
            var focus = ScreenNavigation.FocusedWithin(this);
            if (focus is Slider && keys is Keys.Left or Keys.Right)
                return ControllerNavigation.Adjust(focus, keys == Keys.Left ? 4 : 8);
            // Leave native keyboard editing in text fields and selection controls.
            if (focus is not (TextBoxBase or ComboBox or ListBox or TrackBar or NumericUpDown) && focus?.Parent is not NumericUpDown)
            {
                int direction = keys switch { Keys.Up => 1, Keys.Down => 2, Keys.Left => 4, _ => 8 };
                if (direction is 1 or 2 && moveRecentGameFocus?.Invoke(focus, direction == 1 ? -1 : 1) == true ||
                    ControllerNavigation.Move(this, focus, direction, hudViewport))
                {
                    UpdateRecentAudioFocus();
                    return true;
                }
            }
        }
        return base.ProcessCmdKey(ref message, keys);
    }

    private void UpdateRecentAudioFocus()
    {
        var current = PassiveOverlay ? padSelection : ScreenNavigation.FocusedWithin(this);
        recentShelf?.SelectForAudio(current?.Parent?.Controls.OfType<PictureBox>().FirstOrDefault(), "direction");
    }

    private void InitializeHudController()
    {
        var input = new System.Windows.Forms.Timer { Interval = 50 };
        hudControllerTimer = input;
        ushort previous = 0;
        int heldDirection = 0;
        long nextDirection = 0;
        bool neutral = false;
        bool reported = false;

        // Re-arm on activation so a held button cannot activate a menu item.
        void StartPolling()
        {
            if (IsDisposed || Disposing || !Visible) return;
            reported = false;
            previous = LibraryGamepad.Read();
            neutral = previous == 0;
            heldDirection = 0;
            if (!input.Enabled) input.Start();
        }

        startHudPolling = StartPolling;
        Activated += (_, _) => { SelectHudPad(null); StartPolling(); };
        Deactivate += (_, _) => { if (!PassiveOverlay) input.Stop(); heldDirection = 0; recentShelf?.ClearAudioFocus(); };
        VisibleChanged += (_, _) =>
        {
            if (!Visible)
            {
                SelectHudPad(null);
                input.Stop();
                heldDirection = 0;
            }
            else StartPolling();
        };
        Disposed += (_, _) =>
        {
            startHudPolling = null;
            SelectHudPad(null);
            if (hudControllerTimer == input) hudControllerTimer = null;
            input.Dispose();
        };
        input.Tick += (_, _) =>
        {
            if (IsDisposed || Disposing || !Visible || (!PassiveOverlay && !ContainsFocus))
            {
                input.Stop();
                return;
            }
            if (WindowState == FormWindowState.Minimized || !ScreenNavigation.CanHandleBack(this))
            {
                neutral = false;
                heldDirection = 0;
                SelectHudPad(null);
                return;
            }
            if (PassiveOverlay && (!CanSelectPad(padSelection) || padOutline.Handle == 0))
                SelectHudPad(PadLanding());
            ushort now = LibraryGamepad.Read();
            if (!reported && PassiveOverlay && now!=0 && neutral)
            {
                reported=true;
                Logger.WriteLine("Passive Hub received controller input, bridge isolated=" + PadBridge.MenuReady);
            }
            if (!neutral) { previous = now; neutral = now == 0; return; }
            int pressed = now & ~previous;
            previous = now;
            var focused = PassiveOverlay ? padSelection : ScreenNavigation.FocusedWithin(this);
            if (PassiveOverlay && (pressed & 0x300) != 0)
            {
                SelectHudPad((pressed & 0x100) != 0 ? padRailTarget?.Invoke() ?? PadLanding() : PadLanding());
                return;
            }
            if ((pressed & LibraryGamepad.Back) != 0 && LibraryGamepad.TryBack(now)) { BackFromHud(); return; }
            if ((pressed & 0x4000) != 0) { OpenGameTools(); return; }
            if ((pressed & 0x1000) != 0) { ControllerNavigation.Activate(focused); return; }
            int direction = ControllerNavigation.RepeatDirection(now, pressed, ref heldDirection, ref nextDirection);
            if (direction == 0 || ControllerNavigation.Adjust(focused, direction)) return;
            if (PassiveOverlay)
            {
                var destination = ControllerNavigation.Destination(this, focused, direction, hudViewport);
                if (destination != null) SelectHudPad(destination);
                UpdateRecentAudioFocus();
                return;
            }
            if (!(direction is 1 or 2 && moveRecentGameFocus?.Invoke(focused, direction == 1 ? -1 : 1) == true))
                ControllerNavigation.Move(this, focused, direction, hudViewport);
            UpdateRecentAudioFocus();
        };
    }
}