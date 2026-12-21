using System.Drawing;
using System.Windows.Forms;

namespace GHelper.Intelligence;

// WinForms host for the Atomic Core used by the side hub and fullscreen Home. Rendering uses
// the lightweight GDI+ AtomicCoreLite to avoid expensive per-frame WPF/ElementHost work in
// the side hub; the full WPF control remains in Axiom panels and Genesis fullscreen.
public sealed class AtomicCoreHost : UserControl
{
    internal AtomicCoreLite? Core { get; }
    public event Action? Activated;

    public AtomicCoreHost()
    {
        SetStyle(ControlStyles.SupportsTransparentBackColor | ControlStyles.OptimizedDoubleBuffer | ControlStyles.AllPaintingInWmPaint | ControlStyles.UserPaint, true);
        BackColor = Color.Transparent;
        TabStop = true;
        AccessibleRole = AccessibleRole.PushButton;
        AccessibleName = "Axiom Intelligence";
        AccessibleDescription = "Open Axiom Intelligence";
        Text = "Axiom Intelligence";
        try
        {
            Core = new AtomicCoreLite { Dock = DockStyle.Fill };
            Controls.Add(Core);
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
        VisibleChanged += (_, _) => UpdateAnimation();
        Load += (_, _) => HookParent();
        ParentChanged += (_, _) => HookParent();
        HandleCreated += (_, _) => HookParent();
        HandleDestroyed += (_, _) => Core?.Detach();
        var tip = new ToolTip();
        tip.SetToolTip(this, "Axiom Intelligence");
        Disposed += (_, _) =>
        {
            if (hookedParent != null) hookedParent.VisibleChanged -= OnChainChanged;
            if (hookedForm != null)
            {
                hookedForm.VisibleChanged -= OnChainChanged;
                hookedForm.Resize -= OnChainChanged;
                hookedForm.FormClosed -= OnChainChanged;
            }
        };
    }

    private Form? hookedForm;
    private Control? hookedParent;

    // WPF IsVisible does not reliably follow a hidden WinForms host. Drive the WPF render
    // loop from the real WinForms visibility chain so hidden HUDs do no animation work.
    internal bool IsEffectivelyVisible
    {
        get
        {
            if (IsDisposed || !Visible) return false;
            var form = FindForm();
            if (form != null && (!form.Visible || form.WindowState == FormWindowState.Minimized)) return false;
            for (Control? c = this; c != null; c = c.Parent)
                if (!c.Visible) return false;
            return true;
        }
    }

    internal void UpdateAnimation()
    {
        if (Core == null) return;
        if (IsEffectivelyVisible) Core.Attach(); else Core.Detach();
    }

    private void HookParent()
    {
        if (!ReferenceEquals(hookedParent, Parent))
        {
            if (hookedParent != null) hookedParent.VisibleChanged -= OnChainChanged;
            hookedParent = Parent;
            if (hookedParent != null) hookedParent.VisibleChanged += OnChainChanged;
        }
        var form = FindForm();
        if (!ReferenceEquals(hookedForm, form))
        {
            if (hookedForm != null)
            {
                hookedForm.VisibleChanged -= OnChainChanged;
                hookedForm.Resize -= OnChainChanged;
                hookedForm.FormClosed -= OnChainChanged;
            }
            hookedForm = form;
            if (hookedForm != null)
            {
                hookedForm.VisibleChanged += OnChainChanged;
                hookedForm.Resize += OnChainChanged;
                hookedForm.FormClosed += OnChainChanged;
            }
        }
        UpdateAnimation();
    }

    private void OnChainChanged(object? sender, EventArgs e) => UpdateAnimation();

    private void OnKeyDown(object? sender, KeyEventArgs e)
    {
        if (e.KeyCode == Keys.Enter || e.KeyCode == Keys.Space)
        {
            Activated?.Invoke();
            e.Handled = true;
        }
    }

    protected override AccessibleObject CreateAccessibilityInstance() => new CoreAccessibleObject(this);

    private sealed class CoreAccessibleObject : ControlAccessibleObject
    {
        private readonly AtomicCoreHost owner;
        public CoreAccessibleObject(AtomicCoreHost owner) : base(owner) { this.owner = owner; }
        public override string? Name { get => "Axiom Intelligence"; set { } }
        public override string? Description => "Open Axiom Intelligence";
        public override AccessibleRole Role => AccessibleRole.PushButton;
        public override string? DefaultAction => "Open";
        public override void DoDefaultAction() => owner.Activated?.Invoke();
    }
}
