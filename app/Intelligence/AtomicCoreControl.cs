using System.Diagnostics;
using System.Windows.Automation;
using GHelper.Intelligence;
using W = System.Windows;
using WC = System.Windows.Controls;
using WM = System.Windows.Media;
using WS = System.Windows.Shapes;

namespace GHelper.Intelligence;

// Native WPF Atomic Core. Geometry matches app/Intelligence/Assets/atomic-core.svg.
// Every animated value is time-based and driven by the shared IntelligenceState.
public sealed class AtomicCoreControl : WC.UserControl
{
    private readonly WC.Canvas root = new() { Width = 100, Height = 100, Background = WM.Brushes.Transparent };
    private readonly WS.Ellipse halo, foundation, perimeter, focusGlow, amberRing, glow, nucleus, disabledOverlay;
    private readonly WC.Canvas micOffBadge = new() { Width = 100, Height = 100, Opacity = 0, IsHitTestVisible = false };
    private readonly WC.Canvas orbitAssembly = new() { Width = 100, Height = 100 };
    private readonly WM.RotateTransform orbitRotation = new(0, 50, 50);
    private readonly WM.ScaleTransform glowScale = new(1, 1, 50, 50);
    private readonly WM.ScaleTransform nucleusScale = new(1, 1, 50, 50);
    private readonly WS.Ellipse[] waves = new WS.Ellipse[3];
    private readonly double[] waveStart = [-10, -10, -10];
    private readonly Stopwatch clock = Stopwatch.StartNew();
    private double lastTime, visualLevel, hoverGlow, successPulse, lastWaveAt = -10;
    private bool hovered, focused, attached, stateSubscribed;
    private bool? lastStaticDisabled;
    private long frames, lastRenderTicks;
    private double frameTimeSum, lastFrameMs, maxFrameMs;
    private long perfLastLog, perfFrames;
    // A DispatcherTimer avoids the WPF CompositionTarget.Rendering callback running at display
    // rate while idle. Only property changes trigger a WPF render, which keeps an open Axiom
    // window in low-power standby instead of software-rendering the window at 60 Hz.
    private readonly System.Windows.Threading.DispatcherTimer timer = new() { Interval = TimeSpan.FromMilliseconds(40) };
    private const double IdleRenderInterval = 0.25;      // ~4 fps subtle breathing in standby
    private const double ListeningRenderInterval = 0.12; // ~8 fps while listening in a conversation
    private const double ReducedRenderInterval = 0.3;    // reduced motion
    private const double ActiveRenderInterval = 0.016;   // ~60 fps during conversation

    public event Action? Activated;
    public double LastAudioLevel { get; private set; }
    public double LastRenderedLevel { get; private set; }
    public long FrameCount => frames;
    public double AverageFrameMs => frames == 0 ? 0 : frameTimeSum / frames;
    public double LastFrameMs => lastFrameMs;
    public double MaxFrameMs => maxFrameMs;
    public bool IsAnimating => attached;

    public AtomicCoreControl()
    {
        Focusable = true;
        IsTabStop = true;
        Cursor = System.Windows.Input.Cursors.Hand;
        AutomationProperties.SetName(this, "Axiom Intelligence");
        AutomationProperties.SetHelpText(this, "Open Axiom Intelligence");
        ToolTip = "Axiom Intelligence";
        SnapsToDevicePixels = true;
        UseLayoutRounding = true;
        Content = new WC.Viewbox { Stretch = WM.Stretch.Uniform, Child = root };

        var coreBrush = Radial(new (double Offset, string Color, double Alpha)[]
        {
            (0, "#E8FFFF", 1), (0.25, "#5BEAFF", 1), (0.60, "#6960FF", 0.8), (1, "#6960FF", 0)
        });
        var orbitBrush = new WM.LinearGradientBrush { StartPoint = new W.Point(0, 0), EndPoint = new W.Point(1, 1) };
        orbitBrush.GradientStops.Add(new WM.GradientStop(Color("#5BEAFF"), 0));
        orbitBrush.GradientStops.Add(new WM.GradientStop(Color("#B36BFF"), 1));

        halo = Circle(90, 5, coreBrush); halo.Opacity = 0.45;
        root.Children.Add(halo);
        foundation = Circle(72, 14, ColorBrush("#101B35"));
        foundation.Stroke = ColorBrush("#354B78"); foundation.StrokeThickness = 1.0;
        root.Children.Add(foundation);
        perimeter = Circle(72, 14, null);
        perimeter.Stroke = ColorBrush("#5BEAFF"); perimeter.StrokeThickness = 0.7; perimeter.Opacity = 0.35;
        root.Children.Add(perimeter);

        orbitAssembly.RenderTransform = orbitRotation;
        for (int i = 0; i < 3; i++)
        {
            var ring = new WS.Ellipse
            {
                Width = 68, Height = 30, Stroke = orbitBrush, StrokeThickness = 1.7,
                RenderTransform = new WM.RotateTransform(i * 60, 34, 15)
            };
            WC.Canvas.SetLeft(ring, 16); WC.Canvas.SetTop(ring, 35);
            orbitAssembly.Children.Add(ring);
        }
        (double X, double Y)[] nodes = [(84, 50), (67, 79.445), (33, 79.445), (16, 50), (33, 20.555), (67, 20.555)];
        foreach (var (x, y) in nodes) orbitAssembly.Children.Add(Circle(5, x - 2.5, y - 2.5, ColorBrush("#A6EFFF")));
        root.Children.Add(orbitAssembly);

        glow = Circle(36, 32, coreBrush);
        glow.RenderTransform = glowScale;
        root.Children.Add(glow);
        nucleus = Circle(10, 45, ColorBrush("#E8FFFF"));
        nucleus.RenderTransform = nucleusScale;
        root.Children.Add(nucleus);

        for (int i = 0; i < waves.Length; i++)
        {
            var wave = Circle(72, 14, null);
            wave.Stroke = ColorBrush("#80E9FF"); wave.StrokeThickness = 1.2; wave.Opacity = 0;
            wave.RenderTransform = new WM.ScaleTransform(1, 1, 50, 50);
            waves[i] = wave; root.Children.Add(wave);
        }
        amberRing = Circle(72, 14, null);
        amberRing.Stroke = ColorBrush("#FFB84D"); amberRing.StrokeThickness = 1.6; amberRing.Opacity = 0;
        root.Children.Add(amberRing);
        focusGlow = Circle(80, 10, null);
        focusGlow.Stroke = ColorBrush("#80E9FF"); focusGlow.StrokeThickness = 1.2; focusGlow.Opacity = 0;
        root.Children.Add(focusGlow);
        disabledOverlay = Circle(72, 14, ColorBrush("#6B7280")); disabledOverlay.Opacity = 0;
        root.Children.Add(disabledOverlay);
        // Microphone-disabled indicator for the MUTED state: dim badge with a slashed capsule.
        var badge = Circle(26, 68, 68, ColorBrush("#0B1426")); badge.Stroke = ColorBrush("#6B7280"); badge.StrokeThickness = 1;
        micOffBadge.Children.Add(badge);
        var micBody = new WS.Rectangle { Width = 6, Height = 10, RadiusX = 3, RadiusY = 3, Fill = ColorBrush("#94A3B8") };
        WC.Canvas.SetLeft(micBody, 78); WC.Canvas.SetTop(micBody, 73); micOffBadge.Children.Add(micBody);
        var micArc = new WS.Ellipse { Width = 12, Height = 10, Stroke = ColorBrush("#94A3B8"), StrokeThickness = 1.8, Clip = new WM.RectangleGeometry(new W.Rect(0, 5, 12, 5)) };
        WC.Canvas.SetLeft(micArc, 75); WC.Canvas.SetTop(micArc, 77); micOffBadge.Children.Add(micArc);
        var micStem = new WS.Rectangle { Width = 1.6, Height = 4, Fill = ColorBrush("#94A3B8") };
        WC.Canvas.SetLeft(micStem, 80.2); WC.Canvas.SetTop(micStem, 85); micOffBadge.Children.Add(micStem);
        var micBase = new WS.Rectangle { Width = 8, Height = 1.6, Fill = ColorBrush("#94A3B8") };
        WC.Canvas.SetLeft(micBase, 77); WC.Canvas.SetTop(micBase, 88.5); micOffBadge.Children.Add(micBase);
        var micSlash = new WS.Line
        {
            X1 = 73, Y1 = 72, X2 = 90, Y2 = 91,
            Stroke = ColorBrush("#FF6060"), StrokeThickness = 2.2,
            StrokeStartLineCap = WM.PenLineCap.Round, StrokeEndLineCap = WM.PenLineCap.Round
        };
        micOffBadge.Children.Add(micSlash);
        root.Children.Add(micOffBadge);

        Loaded += (_, _) => Attach();
        Unloaded += (_, _) => Detach();
        IsVisibleChanged += (_, _) => { if (IsVisible) Attach(); else Detach(); };
        MouseEnter += (_, _) => hovered = true;
        MouseLeave += (_, _) => hovered = false;
        GotFocus += (_, _) => focused = true;
        LostFocus += (_, _) => focused = false;
        MouseLeftButtonUp += (_, e) => { Activated?.Invoke(); e.Handled = true; };
        KeyDown += (_, e) =>
        {
            if (e.Key is System.Windows.Input.Key.Enter or System.Windows.Input.Key.Space) { Activated?.Invoke(); e.Handled = true; }
        };
        ApplyStatic();
        timer.Tick += (_, _) => OnRendering(this, EventArgs.Empty);
    }

    public void Attach()
    {
        if (!stateSubscribed)
        {
            stateSubscribed = true;
            IntelligenceState.Shared.Changed += OnStateChanged;
            ApplyStatic();
        }
        if (attached) return;
        if (Environment.GetEnvironmentVariable("WINXOTIC_PROFILE_NO_ATOMIC") == "1") return;
        attached = true; lastTime = clock.Elapsed.TotalSeconds; lastRenderTicks = 0;
        timer.Start();
    }

    public void Detach()
    {
        if (stateSubscribed)
        {
            stateSubscribed = false;
            IntelligenceState.Shared.Changed -= OnStateChanged;
        }
        if (!attached) return;
        attached = false;
        timer.Stop();
    }

    private void OnStateChanged()
    {
        // Audio frames update the shared state at up to 40 Hz. The render loop already reads
        // state directly, so only an enable/disable change needs to marshal to the UI thread.
        var s = IntelligenceState.Shared;
        bool isDisabled = !s.Enabled;
        if (lastStaticDisabled == isDisabled) return;
        if (!Dispatcher.CheckAccess()) { Dispatcher.BeginInvoke(new Action(ApplyStatic)); return; }
        ApplyStatic();
    }

    private void ApplyStatic()
    {
        var s = IntelligenceState.Shared;
        bool isDisabled = !s.Enabled;
        if (lastStaticDisabled == isDisabled) return;
        lastStaticDisabled = isDisabled;
        if (isDisabled) { disabledOverlay.Opacity = 0.35; root.Opacity = 0.55; }
        else { disabledOverlay.Opacity = 0; root.Opacity = 1; }
    }

    private static void SetOpacity(W.UIElement element, double value)
    {
        if (Math.Abs(element.Opacity - Math.Clamp(value, 0, 1)) > 0.0005) element.Opacity = Math.Clamp(value, 0, 1);
    }

    private static void SetScale(WM.ScaleTransform scale, double value)
    {
        if (Math.Abs(scale.ScaleX - value) > 0.0005) scale.ScaleX = scale.ScaleY = value;
    }

    private void OnRendering(object? sender, EventArgs e)
    {
        if (!attached || !IsVisible) return;
        // Adaptive frame scheduling: active conversation states run at display rate, idle
        // breathing at ~30 fps and reduced motion at ~20 fps. The control is attached only
        // while visible, so hidden windows do no rendering at all.
        var stateInfo = IntelligenceState.Shared;
        bool activeNow = stateInfo.State is IntelligenceVisualState.Speaking or IntelligenceVisualState.Thinking
            or IntelligenceVisualState.Executing or IntelligenceVisualState.Success or IntelligenceVisualState.Interrupted
            || (stateInfo.State == IntelligenceVisualState.Listening && stateInfo.Level > 0.02)
            || hovered || focused;
        double interval = stateInfo.ReducedMotion ? ReducedRenderInterval : activeNow ? ActiveRenderInterval
            : stateInfo.State == IntelligenceVisualState.Listening ? ListeningRenderInterval : IdleRenderInterval;
        var wanted = TimeSpan.FromMilliseconds(interval * 1000);
        if (Math.Abs((timer.Interval - wanted).TotalMilliseconds) > 1) timer.Interval = wanted;
        long nowTicks = Stopwatch.GetTimestamp();
        lastRenderTicks = nowTicks;
        double now = clock.Elapsed.TotalSeconds;
        double dt = Math.Clamp(now - lastTime, 0.0005, 0.1);
        lastTime = now;
        long frameStart = Stopwatch.GetTimestamp();
        var s = IntelligenceState.Shared;
        var state = s.State;
        double intensity = s.Intensity;
        bool reduced = s.ReducedMotion;
        double level = state is IntelligenceVisualState.Speaking or IntelligenceVisualState.Listening ? s.Level : 0;
        LastAudioLevel = level;
        double target = Math.Clamp(level * intensity, 0, 1.2);
        double tau = target > visualLevel ? 0.045 : 0.16;
        visualLevel += (target - visualLevel) * (1 - Math.Exp(-dt / tau));
        if (state == IntelligenceVisualState.Interrupted) visualLevel *= Math.Exp(-dt / 0.04);
        LastRenderedLevel = visualLevel;

        double hoverTarget = (hovered || focused) && state is not (IntelligenceVisualState.Disabled or IntelligenceVisualState.Muted) ? 1 : 0;
        hoverGlow += (hoverTarget - hoverGlow) * (1 - Math.Exp(-dt / 0.12));

        double t = now;
        double haloOpacity = 0.45 + 0.45 * (0.5 + 0.5 * Math.Sin(2 * Math.PI * t / 4.0));
        double nucleusScaleValue = 1, glowScaleValue = 1, rotationSpeed = 0, amber = 0;
        double waveInterval = 0.42;
        bool emitWave = false;

        switch (state)
        {
            case IntelligenceVisualState.Disabled:
            case IntelligenceVisualState.Muted:
                haloOpacity = 0.18; break;
            case IntelligenceVisualState.Listening:
                haloOpacity = 0.50 + 0.40 * visualLevel;
                nucleusScaleValue = 1 + 0.45 * visualLevel;
                glowScaleValue = 1 + 0.30 * visualLevel;
                emitWave = visualLevel > 0.38;
                break;
            case IntelligenceVisualState.Thinking:
                haloOpacity = 0.55 + 0.12 * Math.Sin(2 * Math.PI * t / 1.6);
                nucleusScaleValue = 1 + 0.07 * Math.Sin(2 * Math.PI * t / 1.4);
                glowScaleValue = 1 + 0.10 * Math.Sin(2 * Math.PI * t / 1.4);
                rotationSpeed = 2 * Math.PI / 7.0;
                break;
            case IntelligenceVisualState.Speaking:
                haloOpacity = 0.45 + 0.45 * visualLevel;
                nucleusScaleValue = 1 + 0.55 * visualLevel;
                glowScaleValue = 1 + 0.35 * visualLevel;
                rotationSpeed = 2 * Math.PI / 18.0;
                emitWave = visualLevel > 0.42 || s.Peak > 0.55;
                waveInterval = 0.32;
                break;
            case IntelligenceVisualState.Executing:
                haloOpacity = 0.55 + 0.25 * (0.5 + 0.5 * Math.Sin(2 * Math.PI * t / 0.7));
                nucleusScaleValue = 1 + 0.12 * (0.5 + 0.5 * Math.Sin(2 * Math.PI * t / 0.7));
                glowScaleValue = 1 + 0.14 * (0.5 + 0.5 * Math.Sin(2 * Math.PI * t / 0.7));
                rotationSpeed = 2 * Math.PI / 2.5;
                emitWave = true; waveInterval = 0.7;
                break;
            case IntelligenceVisualState.Success:
                successPulse = Math.Min(1, successPulse + dt / 0.22);
                haloOpacity = 0.65 + 0.35 * successPulse;
                nucleusScaleValue = 1 + 0.75 * successPulse;
                glowScaleValue = 1 + 0.55 * successPulse;
                break;
            case IntelligenceVisualState.Attention:
                haloOpacity = 0.50 + 0.12 * Math.Sin(2 * Math.PI * t / 2.2);
                amber = 0.55 + 0.35 * (0.5 + 0.5 * Math.Sin(2 * Math.PI * t / 2.2));
                nucleusScaleValue = 1 + 0.05 * Math.Sin(2 * Math.PI * t / 2.2);
                break;
            case IntelligenceVisualState.Interrupted:
                haloOpacity = 0.45; break;
        }
        if (state != IntelligenceVisualState.Success) successPulse = Math.Max(0, successPulse - dt * 2.5);

        if (reduced)
        {
            rotationSpeed = 0;
            haloOpacity = state is IntelligenceVisualState.Disabled or IntelligenceVisualState.Muted ? 0.18 : 0.55;
            nucleusScaleValue = 1 + (nucleusScaleValue - 1) * 0.35;
            glowScaleValue = 1 + (glowScaleValue - 1) * 0.35;
            emitWave = false;
        }

        SetOpacity(halo, Math.Clamp(haloOpacity + hoverGlow * 0.08, 0, 1));
        if (rotationSpeed != 0)
        {
            double angle = (orbitRotation.Angle + rotationSpeed * dt * 180 / Math.PI) % 360;
            if (Math.Abs(orbitRotation.Angle - angle) > 0.01) orbitRotation.Angle = angle;
        }
        SetScale(nucleusScale, nucleusScaleValue);
        SetScale(glowScale, glowScaleValue);
        SetOpacity(amberRing, amber);
        SetOpacity(micOffBadge, state == IntelligenceVisualState.Muted ? 1 : 0);
        SetOpacity(focusGlow, hoverGlow * 0.55);
        SetOpacity(perimeter, 0.35 + hoverGlow * 0.35 + (state == IntelligenceVisualState.Listening ? 0.25 : 0));

        if (emitWave && now - lastWaveAt >= waveInterval)
        {
            lastWaveAt = now;
            int slot = 0;
            for (int i = 1; i < waves.Length; i++) if (waveStart[i] < waveStart[slot]) slot = i;
            waveStart[slot] = now;
        }
        for (int i = 0; i < waves.Length; i++)
        {
            double age = now - waveStart[i];
            double duration = state == IntelligenceVisualState.Executing ? 0.7 : 0.85;
            if (age < 0 || age > duration) { SetOpacity(waves[i], 0); continue; }
            double p = age / duration;
            double scale = 1 + p * 0.85;
            if (waves[i].RenderTransform is WM.ScaleTransform st) SetScale(st, scale);
            SetOpacity(waves[i], (1 - p) * (state == IntelligenceVisualState.Success ? 0.75 : 0.48));
        }

        long elapsed = Stopwatch.GetTimestamp() - frameStart;
        lastFrameMs = elapsed * 1000.0 / Stopwatch.Frequency;
        frameTimeSum += lastFrameMs;
        if (lastFrameMs > maxFrameMs) maxFrameMs = lastFrameMs;
        frames++;
        if (Environment.GetEnvironmentVariable("WINXOTIC_PERF_LOG") == "1")
        {
            perfFrames++;
            long nowLog = Environment.TickCount64;
            if (perfLastLog == 0) perfLastLog = nowLog;
            else if (nowLog - perfLastLog >= 5000)
            {
                double secs = (nowLog - perfLastLog) / 1000.0;
                Logger.WriteLine($"Perf atomic: fps={perfFrames / secs:0.0} state={state} interval={interval:0.000}");
                perfFrames = 0; perfLastLog = nowLog;
            }
        }
    }

    private static WS.Ellipse Circle(double size, double left, WM.Brush? fill) => Circle(size, left, left, fill);

    private static WS.Ellipse Circle(double size, double left, double top, WM.Brush? fill)
    {
        var ellipse = new WS.Ellipse { Width = size, Height = size, Fill = fill };
        WC.Canvas.SetLeft(ellipse, left);
        WC.Canvas.SetTop(ellipse, top);
        return ellipse;
    }

    private static WM.Brush ColorBrush(string hex) => new WM.SolidColorBrush(Color(hex));
    private static WM.Color Color(string hex) => (WM.Color)WM.ColorConverter.ConvertFromString(hex);

    private static WM.Brush Radial((double Offset, string Color, double Alpha)[] stops)
    {
        var brush = new WM.RadialGradientBrush { Center = new W.Point(0.5, 0.5), GradientOrigin = new W.Point(0.5, 0.5), RadiusX = 0.5, RadiusY = 0.5 };
        foreach (var (offset, hex, alpha) in stops)
        {
            var c = Color(hex);
            brush.GradientStops.Add(new WM.GradientStop(WM.Color.FromArgb((byte)Math.Round(alpha * 255), c.R, c.G, c.B), offset));
        }
        return brush;
    }
}
