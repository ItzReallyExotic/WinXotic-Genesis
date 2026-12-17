using System.Diagnostics;
using System.ComponentModel;
using System.Runtime.InteropServices;
using GHelper.UI;

namespace GHelper.Library;

internal static class LibraryScrollSurfaces
{
    // Return an absolute index. Rows end at page boundaries even when the column
    // count does not divide the page size.
    internal static int Navigate(int page, int selected, int total, int pageSize, int columns, bool grid, int direction)
    {
        int start = page * pageSize;
        int count = Math.Min(total - start, pageSize);
        if (selected < 0 || selected >= count) return -1;
        int index = start + selected;
        if (direction is 4 or 8)
        {
            int delta = direction == 4 ? -1 : 1;
            if (grid && (selected + delta < 0 || selected + delta >= count ||
                (selected + delta) / columns != selected / columns)) return index;
            return Math.Clamp(index + delta, 0, total - 1);
        }
        if (!grid || direction is not (1 or 2)) return index;
        int column = selected % columns;
        int row = selected - column;
        if (direction == 1)
        {
            if (row > 0) return index - columns;
            if (page == 0) return index;
            int previousRow = (pageSize - 1) / columns * columns;
            return start - pageSize + Math.Min(previousRow + column, pageSize - 1);
        }
        if (row + columns < count) return start + Math.Min(selected + columns, count - 1);
        return start + count < total ? Math.Min(start + count + column, total - 1) : index;
    }

    internal static void Caption(Button button, string name, bool hideForCover, bool hasCover)
    {
        button.UseMnemonic = false;
        button.AccessibleName = name;
        button.Text = hideForCover && hasCover ? "" : name;
    }

    internal sealed class Carousel : FlowLayoutPanel
    {
        private readonly System.Windows.Forms.Timer animation = new() { Interval = 15 };
        private Point start, target;
        private long started;
        private int duration;
        private bool focusing;

        [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
        internal Action? Scrolled { get; set; }
        [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
        internal Action? ScrollInput { get; set; }

        internal Carousel()
        {
            DoubleBuffered = true;
            HiddenScrollbars.Attach(this);
            animation.Tick += (_, _) => Animate();
        }

        private Point Offset => new(-AutoScrollPosition.X, -AutoScrollPosition.Y);

        protected override void OnMouseWheel(MouseEventArgs e)
        {
            if (e is HandledMouseEventArgs handled) handled.Handled = true;
            int lines = SystemInformation.MouseWheelScrollLines;
            if (lines == 0 || e.Delta == 0) return;
            Point next = animation.Enabled ? target : Offset;
            int step = lines < 0 ? (WrapContents ? ClientSize.Height : ClientSize.Width) :
                Math.Max(1, 36 * DeviceDpi / 96) * lines;
            int distance = (int)Math.Round(step * (e.Delta / 120d));
            ScrollInput?.Invoke();
            MoveTo(WrapContents ? new Point(next.X, next.Y - distance) : new Point(next.X - distance, next.Y));
        }

        internal void ResetViewport()
        {
            animation.Stop();
            target = start = Point.Empty;
            ApplyPosition(Point.Empty);
            AutoScrollMinSize = Size.Empty;
        }

        internal void FocusTile(Control button)
        {
            focusing = true;
            try { button.Focus(); }
            finally { focusing = false; }
            if (button.Parent is not { } tile || tile.Parent != this) return;
            var offset = Offset;
            var viewport = Parent?.ClientSize ?? ClientSize;
            int inset = Padding.Left;
            int x = tile.Left < inset ? tile.Left - inset :
                tile.Right > viewport.Width - Padding.Right ? tile.Right - viewport.Width + Padding.Right : 0;
            int y = 0;
            if (WrapContents)
                y = tile.Top < Padding.Top ? tile.Top - Padding.Top :
                    tile.Bottom > viewport.Height - Padding.Bottom ? tile.Bottom - viewport.Height + Padding.Bottom : 0;
            // The carousel extends beyond the clipped shelf to conceal native scrollbars.
            // WinForms omits that inset from the default range at the last tile.
            var destination = new Point(offset.X + x, offset.Y + y);
            if (destination.X > Limit(HorizontalScroll) || destination.Y > Limit(VerticalScroll))
            {
                var min = AutoScrollMinSize;
                AutoScrollMinSize = new Size(
                    destination.X > Limit(HorizontalScroll) ? Math.Max(min.Width, destination.X + ClientSize.Width) : min.Width,
                    destination.Y > Limit(VerticalScroll) ? Math.Max(min.Height, destination.Y + ClientSize.Height) : min.Height);
            }
            MoveTo(destination);
        }

        protected override Point ScrollToControl(Control activeControl) =>
            focusing ? AutoScrollPosition : base.ScrollToControl(activeControl);

        private void MoveTo(Point destination)
        {
            target = new Point(Math.Clamp(destination.X, 0, Limit(HorizontalScroll)),
                Math.Clamp(destination.Y, 0, Limit(VerticalScroll)));
            start = Offset;
            animation.Stop();
            if (start == target) return;
            if (CosmicLibraryForm.ReduceMotion)
            {
                ApplyPosition(target);
                return;
            }
            started = Stopwatch.GetTimestamp();
            duration = Math.Clamp(100 + Math.Max(Math.Abs(target.X - start.X), Math.Abs(target.Y - start.Y)) / 3, 130, 250);
            animation.Start();
        }

        private static int Limit(ScrollProperties bar) => bar.Visible ? Math.Max(0, bar.Maximum - bar.LargeChange + 1) : 0;

        private void Animate()
        {
            double progress = Math.Min(1, Stopwatch.GetElapsedTime(started).TotalMilliseconds / (double)duration);
            double eased = 1 - Math.Pow(1 - progress, 3);
            ApplyPosition(new Point(start.X + (int)Math.Round((target.X - start.X) * eased),
                start.Y + (int)Math.Round((target.Y - start.Y) * eased)));
            if (progress >= 1) animation.Stop();
        }

        private void ApplyPosition(Point position)
        {
            if (position == Offset) return;
            AutoScrollPosition = position;
            Scrolled?.Invoke();
        }

        protected override void OnScroll(ScrollEventArgs se)
        {
            animation.Stop();
            base.OnScroll(se);
        }

        protected override void OnVisibleChanged(EventArgs e)
        {
            if (!Visible) animation.Stop();
            base.OnVisibleChanged(e);
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing) animation.Dispose();
            base.Dispose(disposing);
        }
    }
    internal sealed class Description : TextBox
    {
        internal bool CanPage => IsHandleCreated && Visible &&
            (int)SendMessage(Handle,0x00BA,0,0) > LinesPerPage; // EM_GETLINECOUNT includes wrapping.

        private int LinesPerPage => Math.Max(1,ClientSize.Height / Math.Max(1,Font.Height));

        internal void Page(bool forward)
        {
            if(!CanPage) return;
            int step=Math.Max(1,LinesPerPage-1);
            SendMessage(Handle,0x00B6,0,forward ? step : -step);
        }

        protected override void OnMouseWheel(MouseEventArgs e)
        {
            SendMessage(Handle, 0x00B6, 0, -e.Delta * 3 / 120);
            if (e is HandledMouseEventArgs handled) handled.Handled = true;
        }
    }

    [DllImport("user32.dll", EntryPoint = "SendMessageW")]
    private static extern nint SendMessage(nint window, uint message, nint wParam, nint lParam);
}
