namespace GHelper.UI;

public partial class RButton
{
    private static readonly System.Windows.Forms.Timer depthTimer = new() { Interval = 25 };
    private float depth;
    private bool depthTarget;
    private bool valuePulse;
    private bool animatingDepth;
    private long depthStamp;

    protected override void OnMouseEnter(EventArgs e) { base.OnMouseEnter(e); UpdateDepth(); }
    protected override void OnMouseLeave(EventArgs e) { base.OnMouseLeave(e); UpdateDepth(); }
    protected override void OnGotFocus(EventArgs e) { base.OnGotFocus(e); UpdateDepth(); }
    protected override void OnLostFocus(EventArgs e) { base.OnLostFocus(e); UpdateDepth(); }
    protected override void OnTextChanged(EventArgs e)
    {
        base.OnTextChanged(e);
        if (HudAppearance != null && IsHudReading(Text.Split('·', 2)[^1].Trim()))
            UpdateDepth(pulse: true);
    }

    private static readonly string[] readingUnits = ["W", "%", "°C", "Hz", "FPS", "RPM", "MHz", "GHz"];

    private static bool IsHudReading(string text)
    {
        return text.Any(char.IsDigit) && readingUnits.Any(unit => text.EndsWith(unit, StringComparison.OrdinalIgnoreCase) ||
            text.Contains(unit + " ", StringComparison.OrdinalIgnoreCase));
    }

    private void UpdateDepth(bool pulse = false)
    {
        if (!Visible || !Enabled || !IsHandleCreated) return;
        depthTarget = Focused || ClientRectangle.Contains(PointToClient(MousePosition));
        if (!SystemInformation.IsMenuAnimationEnabled || AppConfig.Is("cosmic_console_reduce_motion") || SystemInformation.HighContrast)
        {
            depth = depthTarget ? 1 : 0;
            Invalidate();
            return;
        }
        if (pulse && !depthTarget)
        {
            depth = Math.Max(depth, .48f);
            valuePulse = true;
        }
        if (animatingDepth) return;
        animatingDepth = true;
        depthStamp = Environment.TickCount64;
        depthTimer.Tick += AnimateDepth;
        if (++activeDepthCallbacks == 1) depthTimer.Start();
    }

    private static int activeDepthCallbacks;

    private void AnimateDepth(object? sender, EventArgs e)
    {
        long now = Environment.TickCount64;
        float step = Math.Clamp((now - depthStamp) / (valuePulse ? 230f : 125f), .01f, 1f);
        depthStamp = now;
        depth = depthTarget ? Math.Min(1, depth + step) : Math.Max(0, depth - step);
        if (IsDisposed || !Visible || !Enabled || depth == (depthTarget ? 1 : 0))
        {
            depthTimer.Tick -= AnimateDepth;
            if (--activeDepthCallbacks == 0) depthTimer.Stop();
            animatingDepth = valuePulse = false;
        }
        if (!IsDisposed && Visible) Invalidate();
    }
}
