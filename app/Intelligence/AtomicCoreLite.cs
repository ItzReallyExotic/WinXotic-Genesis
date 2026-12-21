using System.Diagnostics;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Windows.Forms;

namespace GHelper.Intelligence;

// Lightweight GDI+ renderer for the Atomic Core inside WinForms hosts (side hub and
// fullscreen Home). It reproduces the same SVG geometry and conversational states as the
// WPF AtomicCoreControl, but avoids the per-frame WPF/ElementHost composition cost that
// made the visible side HUD expensive. The WPF control remains in use inside Axiom panels
// and the Genesis fullscreen view.
internal sealed class AtomicCoreLite : Control
{
    private readonly System.Windows.Forms.Timer timer = new() { Interval = 33 };
    private readonly Stopwatch clock = Stopwatch.StartNew();
    private readonly Bitmap halo, glow, nucleus;
    private readonly Pen perimeterPen = new(Color.FromArgb(90, 91, 234, 255), 0.7f);
    private readonly Pen foundationPen = new(Color.FromArgb(255, 53, 75, 120), 1.0f);
    private readonly SolidBrush foundationBrush = new(Color.FromArgb(255, 16, 27, 53));
    private readonly SolidBrush nodeBrush = new(Color.FromArgb(255, 166, 239, 255));
    private readonly SolidBrush nucleusBrush = new(Color.FromArgb(255, 232, 255, 255));
    private readonly Pen orbitA = new(Color.FromArgb(220, 91, 234, 255), 1.7f);
    private readonly Pen orbitB = new(Color.FromArgb(190, 179, 107, 255), 1.7f);
    private readonly Pen wavePen = new(Color.FromArgb(120, 128, 233, 255), 1.2f);
    private readonly Pen amberPen = new(Color.FromArgb(255, 255, 184, 77), 1.6f);
    private readonly Pen focusPen = new(Color.FromArgb(140, 128, 233, 255), 1.2f);
    private readonly SolidBrush disabledBrush = new(Color.FromArgb(255, 107, 114, 128));
    private readonly ImageAttributes haloAttr = new();
    private readonly ImageAttributes glowAttr = new();
    private readonly ImageAttributes nucleusAttr = new();
    private readonly double[] waveStart = [-10, -10, -10];

    private bool attached, hovered, focused;
    private double lastTime, visualLevel, hoverGlow, successPulse, orbitAngle, lastWaveAt = -10;
    private double haloOpacity = 0.45, nucleusScale = 1, glowScale = 1, amber, disabledOpacity, rootOpacity = 1;
    private long frames;

    internal long FrameCount => frames;

    public AtomicCoreLite()
    {
        SetStyle(ControlStyles.OptimizedDoubleBuffer | ControlStyles.AllPaintingInWmPaint | ControlStyles.UserPaint | ControlStyles.ResizeRedraw, true);
        // An opaque dark backing avoids WinForms repainting the parent's animated background
        // (a transparent child repaints its parent on every animation frame).
        BackColor = Color.FromArgb(7, 12, 24);
        TabStop = true;
        AccessibleRole = AccessibleRole.PushButton;
        AccessibleName = "Axiom Intelligence";
        AccessibleDescription = "Open Axiom Intelligence";
        Text = "Axiom Intelligence";
        Cursor = Cursors.Hand;
        halo = MakeRadial(180);
        glow = MakeRadial(72);
        nucleus = MakeRadial(24);
        timer.Tick += (_, _) => Tick();
        MouseEnter += (_, _) => hovered = true;
        MouseLeave += (_, _) => hovered = false;
        GotFocus += (_, _) => focused = true;
        LostFocus += (_, _) => focused = false;
        MouseUp += (_, e) => { if (e.Button == MouseButtons.Left) Activated?.Invoke(); };
        KeyDown += (_, e) => { if (e.KeyCode is Keys.Enter or Keys.Space) { Activated?.Invoke(); e.Handled = true; } };
        Disposed += (_, _) => { timer.Dispose(); halo.Dispose(); glow.Dispose(); nucleus.Dispose(); haloAttr.Dispose(); glowAttr.Dispose(); nucleusAttr.Dispose(); };
    }

    public event Action? Activated;

    public void Attach()
    {
        if (attached || Environment.GetEnvironmentVariable("WINXOTIC_PROFILE_NO_ATOMIC") == "1") return;
        attached = true;
        lastTime = clock.Elapsed.TotalSeconds;
        timer.Start();
    }

    public void Detach()
    {
        if (!attached) return;
        attached = false;
        timer.Stop();
    }

    private void Tick()
    {
        if (!attached) { timer.Stop(); return; }
        var s = IntelligenceState.Shared;
        var state = s.State;
        bool active = state is IntelligenceVisualState.Speaking or IntelligenceVisualState.Thinking
            or IntelligenceVisualState.Executing or IntelligenceVisualState.Success or IntelligenceVisualState.Interrupted
            || (state == IntelligenceVisualState.Listening && s.Level > 0.02) || hovered || focused;
        int interval = s.ReducedMotion ? 50 : active ? 16 : 40;
        if (timer.Interval != interval) timer.Interval = interval;

        double now = clock.Elapsed.TotalSeconds;
        double dt = Math.Clamp(now - lastTime, 0.0005, 0.1);
        lastTime = now;
        double intensity = s.Intensity;
        bool reduced = s.ReducedMotion;
        double level = state is IntelligenceVisualState.Speaking or IntelligenceVisualState.Listening ? s.Level : 0;
        double target = Math.Clamp(level * intensity, 0, 1.2);
        double tau = target > visualLevel ? 0.045 : 0.16;
        visualLevel += (target - visualLevel) * (1 - Math.Exp(-dt / tau));
        if (state == IntelligenceVisualState.Interrupted) visualLevel *= Math.Exp(-dt / 0.04);

        double hoverTarget = (hovered || focused) && state != IntelligenceVisualState.Disabled ? 1 : 0;
        hoverGlow += (hoverTarget - hoverGlow) * (1 - Math.Exp(-dt / 0.12));

        double t = now;
        double haloValue = 0.45 + 0.45 * (0.5 + 0.5 * Math.Sin(2 * Math.PI * t / 4.0));
        double nucleusValue = 1, glowValue = 1, rotationSpeed = 0;
        amber = 0;
        double waveInterval = 0.42;
        bool emitWave = false;
        switch (state)
        {
            case IntelligenceVisualState.Disabled:
            case IntelligenceVisualState.Muted:
                haloValue = 0.18; break;
            case IntelligenceVisualState.Listening:
                haloValue = 0.50 + 0.40 * visualLevel;
                nucleusValue = 1 + 0.45 * visualLevel;
                glowValue = 1 + 0.30 * visualLevel;
                emitWave = visualLevel > 0.38;
                break;
            case IntelligenceVisualState.Thinking:
                haloValue = 0.55 + 0.12 * Math.Sin(2 * Math.PI * t / 1.6);
                nucleusValue = 1 + 0.07 * Math.Sin(2 * Math.PI * t / 1.4);
                glowValue = 1 + 0.10 * Math.Sin(2 * Math.PI * t / 1.4);
                rotationSpeed = 2 * Math.PI / 7.0;
                break;
            case IntelligenceVisualState.Speaking:
                haloValue = 0.45 + 0.45 * visualLevel;
                nucleusValue = 1 + 0.55 * visualLevel;
                glowValue = 1 + 0.35 * visualLevel;
                rotationSpeed = 2 * Math.PI / 18.0;
                emitWave = visualLevel > 0.42 || s.Peak > 0.55;
                waveInterval = 0.32;
                break;
            case IntelligenceVisualState.Executing:
                haloValue = 0.55 + 0.25 * (0.5 + 0.5 * Math.Sin(2 * Math.PI * t / 0.7));
                nucleusValue = 1 + 0.12 * (0.5 + 0.5 * Math.Sin(2 * Math.PI * t / 0.7));
                glowValue = 1 + 0.14 * (0.5 + 0.5 * Math.Sin(2 * Math.PI * t / 0.7));
                rotationSpeed = 2 * Math.PI / 2.5;
                emitWave = true; waveInterval = 0.7;
                break;
            case IntelligenceVisualState.Success:
                successPulse = Math.Min(1, successPulse + dt / 0.22);
                haloValue = 0.65 + 0.35 * successPulse;
                nucleusValue = 1 + 0.75 * successPulse;
                glowValue = 1 + 0.55 * successPulse;
                break;
            case IntelligenceVisualState.Attention:
                haloValue = 0.50 + 0.12 * Math.Sin(2 * Math.PI * t / 2.2);
                amber = 0.55 + 0.35 * (0.5 + 0.5 * Math.Sin(2 * Math.PI * t / 2.2));
                nucleusValue = 1 + 0.05 * Math.Sin(2 * Math.PI * t / 2.2);
                break;
            case IntelligenceVisualState.Interrupted:
                haloValue = 0.45; break;
        }
        if (state != IntelligenceVisualState.Success) successPulse = Math.Max(0, successPulse - dt * 2.5);
        if (reduced)
        {
            rotationSpeed = 0;
            haloValue = state is IntelligenceVisualState.Disabled or IntelligenceVisualState.Muted ? 0.18 : 0.55;
            nucleusValue = 1 + (nucleusValue - 1) * 0.35;
            glowValue = 1 + (glowValue - 1) * 0.35;
            emitWave = false;
        }
        haloOpacity = Math.Clamp(haloValue + hoverGlow * 0.08, 0, 1);
        orbitAngle = (orbitAngle + rotationSpeed * dt * 180 / Math.PI) % 360;
        nucleusScale = nucleusValue;
        glowScale = glowValue;
        bool dimmed = state is IntelligenceVisualState.Disabled or IntelligenceVisualState.Muted;
        disabledOpacity = dimmed ? 0.35 : 0;
        rootOpacity = dimmed ? 0.55 : 1;
        if (emitWave && now - lastWaveAt >= waveInterval)
        {
            lastWaveAt = now;
            int slot = 0;
            for (int i = 1; i < waveStart.Length; i++) if (waveStart[i] < waveStart[slot]) slot = i;
            waveStart[slot] = now;
        }
        frames++;
        Invalidate();
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        var g = e.Graphics;
        g.SmoothingMode = SmoothingMode.AntiAlias;
        g.PixelOffsetMode = PixelOffsetMode.HighQuality;
        float scale = Math.Min(Width, Height) / 100f;
        g.TranslateTransform((Width - 100f * scale) / 2f, (Height - 100f * scale) / 2f);
        g.ScaleTransform(scale, scale);

        var s = IntelligenceState.Shared;
        var state = s.State;
        double now = clock.Elapsed.TotalSeconds;
        // halo
        DrawTinted(g, halo, 90, 5, 5, haloAttr, Math.Clamp(haloOpacity * rootOpacity, 0, 1));
        // foundation, perimeter
        using (var path = new GraphicsPath()) { path.AddEllipse(14, 14, 72, 72); g.FillPath(foundationBrush, path); g.DrawPath(foundationPen, path); g.DrawPath(perimeterPen, path); }
        // orbit rings and nodes
        for (int i = 0; i < 3; i++)
        {
            var st = g.Save();
            g.TranslateTransform(50, 50);
            g.RotateTransform((float)orbitAngle + i * 60);
            g.TranslateTransform(-50, -50);
            g.DrawEllipse(i == 1 ? orbitB : orbitA, 16, 35, 68, 30);
            g.Restore(st);
        }
        (float X, float Y)[] nodes = [(84, 50), (67, 79.445f), (33, 79.445f), (16, 50), (33, 20.555f), (67, 20.555f)];
        for (int i = 0; i < nodes.Length; i++)
        {
            var st = g.Save();
            g.TranslateTransform(50, 50);
            g.RotateTransform((float)orbitAngle);
            g.TranslateTransform(-50, -50);
            g.FillEllipse(nodeBrush, nodes[i].X - 2.5f, nodes[i].Y - 2.5f, 5, 5);
            g.Restore(st);
        }
        // glow and nucleus (radial sprites tinted by scale)
        double glowSize = 36 * glowScale;
        DrawTinted(g, glow, glowSize, 50 - glowSize / 2, 50 - glowSize / 2, glowAttr, Math.Clamp(rootOpacity, 0, 1));
        double nucSize = 10 * nucleusScale;
        DrawTinted(g, nucleus, nucSize, 50 - nucSize / 2, 50 - nucSize / 2, nucleusAttr, rootOpacity);
        // waves
        float alphaScale = state == IntelligenceVisualState.Success ? 1.55f : 1f;
        for (int i = 0; i < waveStart.Length; i++)
        {
            double age = now - waveStart[i];
            double duration = state == IntelligenceVisualState.Executing ? 0.7 : 0.85;
            if (age < 0 || age > duration) continue;
            double p = age / duration;
            float size = (float)(72 * (1 + p * 0.85));
            wavePen.Color = Color.FromArgb((int)(Math.Clamp((1 - p) * 0.48 * alphaScale, 0, 1) * 255), 128, 233, 255);
            g.DrawEllipse(wavePen, 50 - size / 2, 50 - size / 2, size, size);
        }
        if (amber > 0.01)
        {
            amberPen.Color = Color.FromArgb((int)(amber * 255), 255, 184, 77);
            g.DrawEllipse(amberPen, 14, 14, 72, 72);
        }
        if (hoverGlow > 0.01)
        {
            focusPen.Color = Color.FromArgb((int)(Math.Clamp(hoverGlow * 0.55, 0, 1) * 255), 128, 233, 255);
            g.DrawEllipse(focusPen, 10, 10, 80, 80);
        }
        if (disabledOpacity > 0.01)
        {
            using var brush = new SolidBrush(Color.FromArgb((int)(disabledOpacity * 255), 107, 114, 128));
            g.FillEllipse(brush, 14, 14, 72, 72);
        }
        if (state == IntelligenceVisualState.Muted)
        {
            // Microphone-disabled indicator: small capsule with a red slash on a dim badge.
            using var badgeBrush = new SolidBrush(Color.FromArgb(235, 11, 20, 38));
            using var badgePen = new Pen(Color.FromArgb(220, 107, 114, 128), 1f);
            using var glyph = new SolidBrush(Color.FromArgb(230, 148, 163, 184));
            using var slashPen = new Pen(Color.FromArgb(255, 255, 96, 96), 2.2f) { StartCap = LineCap.Round, EndCap = LineCap.Round };
            g.FillEllipse(badgeBrush, 68, 68, 26, 26);
            g.DrawEllipse(badgePen, 68, 68, 26, 26);
            g.FillEllipse(glyph, 78, 73, 6, 10);
            using var arcPen = new Pen(Color.FromArgb(230, 148, 163, 184), 1.8f);
            g.DrawArc(arcPen, 75, 77, 12, 10, 0, 180);
            g.FillRectangle(glyph, 80.2f, 85, 1.6f, 4);
            g.FillRectangle(glyph, 77, 88.5f, 8, 1.6f);
            g.DrawLine(slashPen, 73, 72, 90, 91);
        }
    }

    private static void DrawTinted(Graphics g, Bitmap sprite, double size, double x, double y, ImageAttributes attributes, double alpha)
    {
        if (alpha <= 0.004) return;
        var matrix = new ColorMatrix { Matrix33 = (float)Math.Clamp(alpha, 0, 1) };
        attributes.SetColorMatrix(matrix);
        var dest = new Rectangle((int)Math.Round(x), (int)Math.Round(y), Math.Max(1, (int)Math.Round(size)), Math.Max(1, (int)Math.Round(size)));
        g.DrawImage(sprite, dest, 0, 0, sprite.Width, sprite.Height, GraphicsUnit.Pixel, attributes);
    }

    private static Bitmap MakeRadial(int size)
    {
        var bmp = new Bitmap(size, size, PixelFormat.Format32bppPArgb);
        using var g = Graphics.FromImage(bmp);
        g.SmoothingMode = SmoothingMode.AntiAlias;
        using var path = new GraphicsPath();
        path.AddEllipse(0, 0, size - 1, size - 1);
        using var brush = new PathGradientBrush(path)
        {
            CenterPoint = new PointF(size / 2f, size / 2f),
            CenterColor = Color.FromArgb(255, 232, 255, 255),
            SurroundColors = [Color.FromArgb(0, 105, 96, 255)]
        };
        brush.InterpolationColors = new ColorBlend
        {
            Positions = [0f, 0.25f, 0.60f, 1f],
            Colors = [Color.FromArgb(255, 232, 255, 255), Color.FromArgb(255, 91, 234, 255), Color.FromArgb(200, 105, 96, 255), Color.FromArgb(0, 105, 96, 255)]
        };
        g.FillPath(brush, path);
        return bmp;
    }
}
