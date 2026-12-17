using GHelper.UI;
using System.Drawing.Drawing2D;
using System.Runtime.InteropServices;

namespace GHelper.Library;

internal class LibraryDialog : RForm
{
    private readonly System.Windows.Forms.Timer controller = new() { Interval = 35 };
    private ushort lastInput;
    private int heldDirection;
    private long nextDirection;

    internal LibraryDialog()
    {
        ShowInTaskbar = false;
        TopMost = false;
        StartPosition = FormStartPosition.CenterParent;
        AutoScaleMode = AutoScaleMode.Dpi;
        AutoScaleDimensions = new SizeF(96, 96);
        MinimizeBox = MaximizeBox = false;
        controller.Tick += (_, _) =>
        {
            ushort input = LibraryGamepad.Read();
            int pressed = input & ~lastInput;
            lastInput = input;
            if (!ScreenNavigation.CanHandleBack(this))
            {
                heldDirection = 0;
                return;
            }
            var focused = ScreenNavigation.FocusedWithin(this);
            if ((pressed & LibraryGamepad.Back) != 0 && LibraryGamepad.TryBack(input)) Back();
            else if ((pressed & 0x1000) != 0) ControllerNavigation.Activate(focused, this);
            else
            {
                int direction = ControllerNavigation.RepeatDirection(input, pressed, ref heldDirection, ref nextDirection);
                if (direction != 0 && !ControllerNavigation.Adjust(focused, direction))
                    ControllerNavigation.Move(this, focused, direction);
            }
        };
    }

    protected override void OnShown(EventArgs e)
    {
        if (!TopLevel) { base.OnShown(e); return; }
        var area = Screen.FromControl(Owner ?? this).WorkingArea;
        Size = new Size(Math.Min(Width, area.Width), Math.Min(Height, area.Height));
        Location = new Point(area.Left + (area.Width - Width) / 2, area.Top + (area.Height - Height) / 2);
        BringToFront();
        Activate();
        lastInput = LibraryGamepad.Read();
        controller.Start();
        base.OnShown(e);
    }

    internal void ApplyTrailerChrome()
    {
        FormBorderStyle = FormBorderStyle.None;
        BackColor = Color.FromArgb(17, 19, 28);
        var header = new Panel { Dock = DockStyle.Top, Height = 51, BackColor = Color.FromArgb(23, 26, 40), Padding = new Padding(14, 8, 9, 8) };
        var title = new CosmicHeading
        {
            Text = Text, Dock = DockStyle.Fill, TextAlign = ContentAlignment.MiddleLeft, AutoEllipsis = true,
            Font = CosmicTypography.Primary, ForeColor = CosmicAccents[0]
        };
        var close = new RButton
        {
            Text = "×", AccessibleName = "Close dialog", Width = 42, Dock = DockStyle.Right, DialogResult = DialogResult.Cancel
        };
        header.Controls.Add(title);
        header.Controls.Add(close);
        header.Paint += (_, args) =>
        {
            if (header.ClientSize.Width <= 0) return;
            var stripe = new Rectangle(0, header.ClientSize.Height - 2, header.ClientSize.Width, 2);
            using var gradient = new LinearGradientBrush(stripe, CosmicAccents[0], CosmicAccents[3], 0f);
            gradient.InterpolationColors = new ColorBlend
            {
                Colors = [CosmicAccents[0], CosmicAccents[1], CosmicAccents[2], CosmicAccents[3]],
                Positions = [0f, .33f, .66f, 1f]
            };
            args.Graphics.FillRectangle(gradient, stripe);
        };
        Controls.Add(header);
        ClientSize = new Size(ClientSize.Width, ClientSize.Height + header.Height);
    }

    internal static DialogResult ShowPicker(Form owner, CommonDialog picker) =>
        ScreenNavigation.Pick(owner, picker);

    internal static DialogResult ShowMessage(Form owner, string message, string title,
        MessageBoxButtons buttons = MessageBoxButtons.OK, MessageBoxIcon icon = MessageBoxIcon.None,
        MessageBoxDefaultButton defaultButton = MessageBoxDefaultButton.Button1) =>
        ScreenNavigation.Message(owner, message, title, buttons);

    private void Back()
    {
        if (!ScreenNavigation.CloseDropdown(this)) DialogResult = DialogResult.Cancel;
    }

    protected override bool ProcessCmdKey(ref Message msg, Keys keyData)
    {
        if (keyData != Keys.Escape) return base.ProcessCmdKey(ref msg, keyData);
        Back();
        return true;
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing) controller.Dispose();
        base.Dispose(disposing);
    }
}
