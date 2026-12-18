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
    private Form? ownerForm;

    private IntelligenceWindow(bool compact)
    {
        Text = "Axiom Intelligence";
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
        FormClosed += (_, _) =>
        {
            UnhookOwner();
            if (ReferenceEquals(current, this)) current = null;
            try { IntelligenceService.Shared.ShutdownConversation(); } catch { }
        };
    }

    internal static void CloseCurrent()
    {
        if (current is { IsDisposed: false } window) window.Close();
    }

    internal static void ShowFor(Form? owner, bool compact)
    {
        if (current is { IsDisposed: false } existing)
        {
            if (owner == null || ReferenceEquals(existing.ownerForm, owner))
            {
                existing.Activate();
                existing.panel.Focus();
                return;
            }
            existing.Close();
        }
        var window = new IntelligenceWindow(compact);
        current = window;
        window.AttachOwner(owner);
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

    private void AttachOwner(Form? owner)
    {
        ownerForm = owner;
        if (owner == null) return;
        owner.FormClosed += OnOwnerFormClosed;
        owner.VisibleChanged += OnOwnerVisibleChanged;
        owner.HandleDestroyed += OnOwnerHandleDestroyed;
    }

    private void UnhookOwner()
    {
        if (ownerForm == null) return;
        try { ownerForm.FormClosed -= OnOwnerFormClosed; } catch { }
        try { ownerForm.VisibleChanged -= OnOwnerVisibleChanged; } catch { }
        try { ownerForm.HandleDestroyed -= OnOwnerHandleDestroyed; } catch { }
        ownerForm = null;
    }

    private void OnOwnerFormClosed(object? sender, FormClosedEventArgs e) => CloseForOwner();
    private void OnOwnerHandleDestroyed(object? sender, EventArgs e) => CloseForOwner();
    private void OnOwnerVisibleChanged(object? sender, EventArgs e)
    {
        if (ownerForm != null && !ownerForm.Visible) CloseForOwner();
    }

    private void CloseForOwner()
    {
        if (IsDisposed) return;
        if (InvokeRequired)
        {
            try { BeginInvoke(new Action(CloseForOwner)); } catch { }
            return;
        }
        Close();
    }
}
