using System.Drawing;
using System.Windows.Forms;
using System.Windows.Forms.Integration;

namespace GHelper.Intelligence;

// Native window host for the side hub (compact) and the WinXotic fullscreen Home.
// Genesis uses its own native overlay panel instead of this window.
internal sealed class IntelligenceWindow : Form
{
    private readonly IntelligencePanel panel;
    private static IntelligenceWindow? current;

    private IntelligenceWindow(bool compact)
    {
        Text = "WinXotic Intelligence";
        BackColor = Color.FromArgb(8, 13, 25);
        FormBorderStyle = FormBorderStyle.None;
        StartPosition = FormStartPosition.Manual;
        ShowInTaskbar = false;
        KeyPreview = true;
        AutoScaleMode = AutoScaleMode.Dpi;
        panel = new IntelligencePanel(compact);
        var host = new ElementHost { Dock = DockStyle.Fill, BackColor = BackColor, Child = panel };
        Controls.Add(host);
        panel.CloseRequested += Close;
        KeyDown += (_, e) => { if (e.KeyCode == Keys.Escape) Close(); };
        FormClosed += (_, _) => { if (ReferenceEquals(current, this)) current = null; };
    }

    internal static void CloseCurrent()
    {
        if (current is { IsDisposed: false }) current.Close();
    }

    internal static void ShowFor(Form? owner, bool compact)
    {
        if (current is { IsDisposed: false })
        {
            current.Activate();
            current.panel.Focus();
            return;
        }
        var window = new IntelligenceWindow(compact);
        current = window;
        Rectangle area = owner != null && !owner.IsDisposed ? Screen.FromControl(owner).WorkingArea : Screen.PrimaryScreen!.WorkingArea;
        if (compact)
        {
            int width = Math.Min(470, area.Width - 20);
            int height = Math.Min(760, area.Height - 20);
            int left = owner != null && !owner.IsDisposed ? owner.Right + 8 : area.Left + 20;
            if (left + width > area.Right) left = owner != null && !owner.IsDisposed ? owner.Left - width - 8 : area.Right - width - 20;
            left = Math.Clamp(left, area.Left + 8, Math.Max(area.Left + 8, area.Right - width - 8));
            int top = owner != null && !owner.IsDisposed ? Math.Clamp(owner.Top, area.Top + 8, Math.Max(area.Top + 8, area.Bottom - height - 8)) : area.Top + 20;
            window.Bounds = new Rectangle(left, top, width, height);
            window.TopMost = true;
        }
        else
        {
            window.Bounds = owner != null && !owner.IsDisposed ? owner.Bounds : area;
            window.TopMost = true;
        }
        if (owner != null && !owner.IsDisposed) window.Show(owner); else window.Show();
        window.Activate();
        window.panel.Focus();
    }
}
