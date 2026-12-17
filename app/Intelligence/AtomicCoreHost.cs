using System.Drawing;
using System.Windows.Forms;
using System.Windows.Forms.Integration;

namespace GHelper.Intelligence;

// WinForms host for the native WPF Atomic Core used by the side hub and fullscreen Home.
public sealed class AtomicCoreHost : UserControl
{
    private readonly ElementHost host;
    public AtomicCoreControl Core { get; }
    public event Action? Activated;

    public AtomicCoreHost()
    {
        SetStyle(ControlStyles.SupportsTransparentBackColor | ControlStyles.OptimizedDoubleBuffer | ControlStyles.AllPaintingInWmPaint | ControlStyles.UserPaint, true);
        BackColor = Color.Transparent;
        TabStop = true;
        AccessibleName = "WinXotic Intelligence";
        AccessibleDescription = "Open WinXotic Intelligence";
        Core = new AtomicCoreControl();
        host = new ElementHost { Dock = DockStyle.Fill, BackColor = Color.Transparent, TabStop = false, Child = Core };
        Controls.Add(host);
        Core.Activated += () => Activated?.Invoke();
        Click += (_, _) => Activated?.Invoke();
        KeyDown += OnKeyDown;
        var tip = new ToolTip();
        tip.SetToolTip(this, "WinXotic Intelligence");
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
