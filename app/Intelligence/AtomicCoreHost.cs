using System.Drawing;
using System.Windows.Forms;
using System.Windows.Forms.Integration;

namespace GHelper.Intelligence;

// WinForms host for the native WPF Atomic Core used by the side hub and fullscreen Home.
public sealed class AtomicCoreHost : UserControl
{
    public AtomicCoreControl? Core { get; }
    public event Action? Activated;

    public AtomicCoreHost()
    {
        SetStyle(ControlStyles.SupportsTransparentBackColor | ControlStyles.OptimizedDoubleBuffer | ControlStyles.AllPaintingInWmPaint | ControlStyles.UserPaint, true);
        BackColor = Color.Transparent;
        TabStop = true;
        AccessibleName = "Axiom Intelligence";
        AccessibleDescription = "Open Axiom Intelligence";
        try
        {
            Core = new AtomicCoreControl();
            var host = new ElementHost { Dock = DockStyle.Fill, BackColor = Color.Transparent, TabStop = false, Child = Core };
            Controls.Add(host);
            Core.Activated += () => Activated?.Invoke();
        }
        catch (Exception ex)
        {
            Logger.Capture("Atomic Core host failed", ex);
            var fallback = new Label
            {
                Dock = DockStyle.Fill,
                Text = "Axiom",
                TextAlign = ContentAlignment.MiddleCenter,
                BackColor = Color.Transparent,
                ForeColor = Color.FromArgb(128, 233, 255),
                Font = new Font("Segoe UI", 9f, FontStyle.Bold),
                Cursor = Cursors.Hand
            };
            fallback.Click += (_, _) => Activated?.Invoke();
            Controls.Add(fallback);
        }
        Click += (_, _) => Activated?.Invoke();
        KeyDown += OnKeyDown;
        var tip = new ToolTip();
        tip.SetToolTip(this, "Axiom Intelligence");
    }

    private void OnKeyDown(object? sender, KeyEventArgs e)
    {
        if (e.KeyCode == Keys.Enter || e.KeyCode == Keys.Space)
        {
            Activated?.Invoke();
            e.Handled = true;
        }
    }
}
