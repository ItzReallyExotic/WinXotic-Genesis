using GHelper.Library;
using GHelper.UI;

namespace GHelper;

public partial class SettingsForm
{
    private Func<Control?, int, bool>? moveRecentGameFocus;
    private System.Windows.Forms.Timer? hudControllerTimer;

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
        var current = ScreenNavigation.FocusedWithin(this);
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

        // Re-arm on activation so a held button cannot activate a menu item.
        void StartPolling()
        {
            if (IsDisposed || Disposing || !Visible) return;
            previous = LibraryGamepad.Read();
            neutral = previous == 0;
            heldDirection = 0;
            if (!input.Enabled) input.Start();
        }

        Activated += (_, _) => StartPolling();
        Deactivate += (_, _) => { input.Stop(); heldDirection = 0; recentShelf?.ClearAudioFocus(); };
        VisibleChanged += (_, _) =>
        {
            if (!Visible)
            {
                input.Stop();
                heldDirection = 0;
            }
            else StartPolling();
        };
        Disposed += (_, _) =>
        {
            if (hudControllerTimer == input) hudControllerTimer = null;
            input.Dispose();
        };
        input.Tick += (_, _) =>
        {
            if (IsDisposed || Disposing || !Visible || !ContainsFocus)
            {
                input.Stop();
                return;
            }
            ushort now = LibraryGamepad.Read();
            if (!neutral) { previous = now; neutral = now == 0; return; }
            int pressed = now & ~previous;
            previous = now;
            if (!ScreenNavigation.CanHandleBack(this)) { heldDirection = 0; return; }
            var focused = ScreenNavigation.FocusedWithin(this);
            if ((pressed & LibraryGamepad.Back) != 0 && LibraryGamepad.TryBack(now)) { BackFromHud(); return; }
            if ((pressed & 0x4000) != 0) { OpenGameTools(); return; }
            if ((pressed & 0x1000) != 0) { ControllerNavigation.Activate(focused); return; }
            int direction = ControllerNavigation.RepeatDirection(now, pressed, ref heldDirection, ref nextDirection);
            if (direction == 0 || ControllerNavigation.Adjust(focused, direction)) return;
            if (!(direction is 1 or 2 && moveRecentGameFocus?.Invoke(focused, direction == 1 ? -1 : 1) == true))
                ControllerNavigation.Move(this, focused, direction, hudViewport);
            UpdateRecentAudioFocus();
        };
    }
}