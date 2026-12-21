using System.Diagnostics;
using System.Drawing.Drawing2D;
using System.Runtime.InteropServices;

namespace GHelper.Library;

internal sealed class CosmicLive : IDisposable
{
    internal static readonly string[] Presets = ["Cosmic Origin", "Nebula", "Event Horizon", "Aurora", "Liquid Chrome", "Pure OLED"];
    internal static readonly string[] Quality = ["Eco", "Balanced", "Immersive", "Static"];
    internal static readonly (string Name, Color Color)[] Accents =
    [
        ("Preset", Color.Empty), ("Electric aqua", Color.FromArgb(35, 253, 227)),
        ("Violet", Color.FromArgb(138, 97, 245)), ("Azure", Color.FromArgb(85, 161, 255)),
        ("Pink", Color.FromArgb(241, 116, 199)), ("Silver", Color.FromArgb(184, 205, 215))
    ];
    private static readonly (Color Base, Color Primary, Color Secondary, float Strength)[] Palettes =
    [
        (Color.FromArgb(4, 9, 20), Color.FromArgb(33, 239, 221), Color.FromArgb(119, 68, 210), 1f),
        (Color.FromArgb(8, 6, 24), Color.FromArgb(148, 75, 227), Color.FromArgb(45, 121, 222), .93f),
        (Color.FromArgb(3, 5, 11), Color.FromArgb(49, 99, 151), Color.FromArgb(108, 74, 144), .49f),
        (Color.FromArgb(3, 12, 19), Color.FromArgb(75, 240, 153), Color.FromArgb(125, 105, 248), 1f),
        (Color.FromArgb(8, 12, 19), Color.FromArgb(164, 194, 215), Color.FromArgb(81, 120, 170), .72f),
        (Color.Black, Color.FromArgb(49, 86, 100), Color.FromArgb(63, 42, 79), .33f)
    ];

    private readonly System.Windows.Forms.Timer frames = new();
    private readonly Random random = new(6049);
    private readonly (float X, float Y, float Phase)[] stars = new (float, float, float)[344];
    private long lastTick;
    private Bitmap? buffer;
    private Bitmap? hazeCache;
    private string hazeKey = "";
    private bool dirty = true;
    private bool cachedSubdued;
    internal double Phase { get; private set; }
    internal bool Running => frames.Enabled;
    internal bool Enabled { get; private set; }
    internal event Action? FrameChanged;
    private Color gameAccent;
    internal Color GameAccent
    {
        get => gameAccent;
        set
        {
            if (gameAccent == value) return;
            gameAccent = value;
            dirty = true;
        }
    }
    private int preset, quality, primary, secondary, particles, glow, brightness, speed;
    private bool dynamicAccent;
    private int primaryRgb, secondaryRgb, background, particleSpeed, ribbons, ambient, parallax, dimming;
    private double particlePhase;
    private long perfPaints, perfLastLog, perfLastTicks;
    private double perfPaintMs, perfHazeMs, perfRibbonMs, perfStarMs;

    internal CosmicLive()
    {
        for (int i = 0; i < stars.Length; i++) stars[i] = (random.NextSingle(), random.NextSingle(), random.NextSingle() * 6.28f);
        frames.Tick += (_, _) =>
        {
            long now = Environment.TickCount64;
            double elapsed = Math.Min(now - lastTick, 100) * speed / 63000d;
            Phase += elapsed;
            particlePhase += elapsed * particleSpeed / 50d;
            lastTick = now;
            dirty = true;
            FrameChanged?.Invoke();
        };
        ReadSettings();
    }

    internal void ReadSettings()
    {
        dirty = true;
        preset = CosmicAppearance.Value("preset");
        quality = CosmicAppearance.Value("quality");
        primary = CosmicAppearance.Value("primary");
        secondary = CosmicAppearance.Value("secondary");
        particles = CosmicAppearance.Value("particles");
        glow = CosmicAppearance.Value("glow");
        brightness = CosmicAppearance.Value("brightness");
        speed = CosmicAppearance.Value("speed");
        primaryRgb = CosmicAppearance.Value("primary_rgb");
        secondaryRgb = CosmicAppearance.Value("secondary_rgb");
        background = CosmicAppearance.Value("background");
        particleSpeed = CosmicAppearance.Value("particle_speed");
        ribbons = CosmicAppearance.Value("ribbons");
        ambient = CosmicAppearance.Value("ambient");
        parallax = CosmicAppearance.Value("parallax");
        dimming = CosmicAppearance.Value("dimming");
        dynamicAccent = CosmicAppearance.Value("game_accent") != 0;
        Enabled = CosmicAppearance.Value("enabled") != 0;
        FrameChanged?.Invoke();
    }

    internal void SetActive(bool visible, bool reducedMotion)
    {
        if (!Enabled || !visible || reducedMotion || CosmicAppearance.Value("motion") != 0 || quality == 3 || speed == 0)
        {
            frames.Stop();
            return;
        }
        frames.Interval = quality == 0 || AppConfig.Is("cosmic_console_low_power") ? 150 : quality == 1 ? 100 : 50;
        if (!frames.Enabled)
        {
            lastTick = Environment.TickCount64;
            frames.Start();
        }
    }

    internal void Paint(Graphics graphics, Rectangle bounds, bool subdued)
    {
        long perfStart = Stopwatch.GetTimestamp();
        try { PaintCore(graphics, bounds, subdued); }
        finally
        {
            if (Environment.GetEnvironmentVariable("WINXOTIC_PERF_LOG") == "1")
            {
                perfPaintMs += Stopwatch.GetElapsedTime(perfStart).TotalMilliseconds;
                perfPaints++;
                long now = Environment.TickCount64;
                if (perfLastLog == 0) { perfLastLog = now; perfLastTicks = now; }
                else if (now - perfLastLog >= 5000)
                {
                    double secs = (now - perfLastLog) / 1000.0;
                    Logger.WriteLine($"Perf cosmic: fps={perfPaints / secs:0.0} avgPaintMs={perfPaintMs / Math.Max(1, perfPaints):0.00} haze={perfHazeMs / Math.Max(1, perfPaints):0.00} ribbons={perfRibbonMs / Math.Max(1, perfPaints):0.00} stars={perfStarMs / Math.Max(1, perfPaints):0.00} quality={quality} buffer={buffer?.Width}x{buffer?.Height}");
                    perfPaints = 0; perfPaintMs = perfHazeMs = perfRibbonMs = perfStarMs = 0; perfLastLog = now; perfLastTicks = now;
                }
            }
        }
    }

    private void PaintCore(Graphics graphics, Rectangle bounds, bool subdued)
    {
        if (bounds.Width < 2 || bounds.Height < 2) return;
        if (!Enabled)
        {
            using var flat = new SolidBrush(Color.FromArgb(13, 18, 30));
            graphics.FillRectangle(flat, bounds);
            return;
        }
        // The animated scene is blurred glows and gradients, so it is rendered at a lower
        // internal resolution and bilinearly upscaled. Eco/Balanced update at 10/20 fps;
        // Immersive updates at 30 fps.
        double renderScale = quality == 0 ? 0.24 : quality == 1 ? 0.32 : 0.6;
        int maxWidth = quality == 0 ? 380 : quality == 1 ? 520 : 960;
        int width = Math.Max(160, Math.Min((int)Math.Round(bounds.Width * renderScale), maxWidth));
        int height = Math.Max(2, (int)Math.Round(bounds.Height * (double)width / bounds.Width));
        if (buffer == null || buffer.Width != width || buffer.Height != height)
        {
            buffer?.Dispose();
            buffer = new Bitmap(width, height, System.Drawing.Imaging.PixelFormat.Format32bppPArgb);
            dirty = true;
        }
        if (dirty || cachedSubdued != subdued)
        {
            using var canvas = Graphics.FromImage(buffer);
            PaintScene(canvas, new Rectangle(0, 0, width, height), subdued);
            cachedSubdued = subdued;
            dirty = false;
        }
        // GDI StretchBlt is several times faster than GDI+ DrawImage scaling on CPU and the
        // source is already a low-resolution blurred scene, so HALFTONE looks equivalent.
        try
        {
            IntPtr dstHdc = graphics.GetHdc();
            try
            {
                using var src = Graphics.FromImage(buffer);
                IntPtr srcHdc = src.GetHdc();
                try
                {
                    SetStretchBltMode(dstHdc, 4); // HALFTONE
                    StretchBlt(dstHdc, bounds.Left, bounds.Top, bounds.Width, bounds.Height, srcHdc, 0, 0, width, height, 0x00CC0020);
                }
                finally { src.ReleaseHdc(srcHdc); }
            }
            finally { graphics.ReleaseHdc(dstHdc); }
        }
        catch
        {
            var state = graphics.Save();
            graphics.CompositingMode = CompositingMode.SourceCopy;
            graphics.InterpolationMode = InterpolationMode.Bilinear;
            graphics.PixelOffsetMode = PixelOffsetMode.Half;
            graphics.DrawImage(buffer, bounds, 0, 0, width, height, GraphicsUnit.Pixel);
            graphics.Restore(state);
        }
    }

    [DllImport("gdi32.dll")]
    private static extern bool StretchBlt(IntPtr hdcDest, int xDest, int yDest, int wDest, int hDest, IntPtr hdcSrc, int xSrc, int ySrc, int wSrc, int hSrc, uint rop);
    [DllImport("gdi32.dll")]
    private static extern int SetStretchBltMode(IntPtr hdc, int mode);

    private void PaintScene(Graphics graphics, Rectangle bounds, bool subdued)
    {
        var palette = Palettes[preset];
        Color first = primary == 0 ? palette.Primary : Accents[primary].Color;
        Color second = secondary == 0 ? palette.Secondary : Accents[secondary].Color;
        if (primaryRgb >= 0) first = Color.FromArgb(255, Color.FromArgb(primaryRgb));
        if (secondaryRgb >= 0) second = Color.FromArgb(255, Color.FromArgb(secondaryRgb));
        if (dynamicAccent && !GameAccent.IsEmpty) first = Mix(first, GameAccent, .55f);
        float light = brightness / 100f * background / 100f * (1 - dimming / 100f) * (subdued ? .93f : 1f);
        using (var backdrop = new LinearGradientBrush(bounds, Color.FromArgb(2, 4, 11),
            Mix(palette.Base, Color.FromArgb(17, 27, 63), .53f + (float)Math.Sin(Phase * .42) * .11f), 68f))
            graphics.FillRectangle(backdrop, bounds);

        float strength = palette.Strength * light;
        long sect = Stopwatch.GetTimestamp();
        // The soft haze is cached as a small bitmap and re-rendered only when its color or
        // slowly drifting center moves by ~2 px, instead of rebuilding a path gradient per frame.
        int hazeAlpha = (int)(210 * strength * ambient / 100f);
        int hazeCx = (int)((100 + 95 * Math.Sin(Phase * .32) + 360) / 1450f * bounds.Width);
        int hazeCy = (int)((38 + 50 * Math.Cos(Phase * .29) + 415) / 920f * bounds.Height);
        string key = $"{first.ToArgb()}|{hazeAlpha}|{bounds.Width}x{bounds.Height}|{hazeCx / 2}|{hazeCy / 2}";
        if (hazeCache == null || hazeKey != key)
        {
            hazeCache?.Dispose();
            hazeCache = new Bitmap(bounds.Width, bounds.Height, System.Drawing.Imaging.PixelFormat.Format32bppPArgb);
            using var hg = Graphics.FromImage(hazeCache);
            hg.SmoothingMode = SmoothingMode.AntiAlias;
            using var hazeShape = new GraphicsPath();
            hazeShape.AddEllipse(-bounds.Width * .36f, -bounds.Height * .74f, bounds.Width * 1.45f, bounds.Height * 1.64f);
            using var haze = new PathGradientBrush(hazeShape)
            {
                CenterPoint = new PointF(hazeCx, hazeCy),
                CenterColor = Color.FromArgb(Math.Clamp(hazeAlpha, 0, 255), first),
                SurroundColors = [Color.FromArgb(0, first)]
            };
            hg.FillPath(haze, hazeShape);
            hazeKey = key;
        }
        graphics.DrawImageUnscaled(hazeCache, bounds.Left, bounds.Top);
        long nowSect = Stopwatch.GetTimestamp();
        perfHazeMs += Stopwatch.GetElapsedTime(sect, nowSect).TotalMilliseconds;
        sect = nowSect;
        var state = graphics.Save();
        graphics.TranslateTransform(bounds.Left, bounds.Top);
        graphics.ScaleTransform(bounds.Width / 1000f, bounds.Height / 560f);
        graphics.SmoothingMode = SmoothingMode.AntiAlias;
        int layers = quality == 0 ? 2 : 3;
        for (int layer = 0; ribbons > 0 && layer < layers; layer++)
        {
            float sway = (float)Math.Sin(Phase * (.73 + layer * .19) + layer * 1.9) * (50 + layer * 11);
            float sweep = (float)Math.Sin(Phase * .52 + layer * 2.2) * 112;
            float position = 218 + layer * 79 + sway;
            var flow = new PointF(-115, position + 115);
            var crest = new PointF(1160, position - 132);
            using var path = new GraphicsPath();
            path.AddBezier(flow, new PointF(241 + sweep, position - 186), new PointF(702 - sweep, position + 89), crest);
            path.AddBezier(crest, new PointF(710 - sweep, position + 137), new PointF(255 + sweep, position - 132), flow);
            path.CloseFigure();
            Color accent = layer == 1 ? second : first;
            using var fill = new LinearGradientBrush(new RectangleF(-115, 0, 1280, 560),
                Color.Transparent, Color.Transparent, 74f);
            int power = Math.Min(215, (int)((73 + glow * 1.13f) * strength * ribbons / 70f / (layer == 2 ? 1.9f : 1)));
            float crestOffset = .51f + .15f * (float)Math.Sin(Phase * .54 + layer * 1.2);
            fill.InterpolationColors = new ColorBlend
            {
                Positions = [0f, .19f, crestOffset, .84f, 1f],
                Colors = [Color.FromArgb(0, accent), Color.FromArgb(power / 8, accent),
                    Color.FromArgb(power, accent), Color.FromArgb(power / 5, accent), Color.FromArgb(0, accent)]
            };
            graphics.FillPath(fill, path);
            var control1 = new PointF(241 + sweep, position - 186);
            var control2 = new PointF(702 - sweep, position + 89);
            using var halo = new Pen(Color.FromArgb(power * glow / 648, accent), 22f);
            using var soft = new Pen(Color.FromArgb(power * glow / 432, accent), 8f);
            using var edge = new Pen(Color.FromArgb(power / 2, Mix(accent, Color.White, .24f)), 1.6f);
            graphics.DrawBezier(halo, flow, control1, control2, crest);
            graphics.DrawBezier(soft, flow, control1, control2, crest);
            graphics.DrawBezier(edge, flow, control1, control2, crest);
        }

        graphics.Restore(state);
        nowSect = Stopwatch.GetTimestamp();
        perfRibbonMs += Stopwatch.GetElapsedTime(sect, nowSect).TotalMilliseconds;
        sect = nowSect;
        graphics.SmoothingMode = SmoothingMode.AntiAlias;
        using var dust = new SolidBrush(Color.White);
        int count = particles * stars.Length / 100;
        if (quality == 0) count /= 2;
        float particleScale = Math.Max(.62f, Math.Min(bounds.Width / 1000f, bounds.Height / 560f));
        for (int i = 0; i < count; i++)
        {
            var star = stars[i];
            float depth = .5f + (i % 5) * .29f;
            float motionDepth = 1 + (depth - 1) * parallax / 80f;
            float x = ((star.X * 1000 + (float)particlePhase * 9 * motionDepth) % 1000 + 19 * (float)Math.Sin(particlePhase * .27 + star.Phase)) * bounds.Width / 1000f;
            float plane = i % 3 == 0 ? star.Y : .57f + (star.Y - .5f) * Math.Abs(star.Y - .5f) * 1.34f;
            float y = (plane * 560 + 18 * motionDepth * (float)Math.Cos(particlePhase * .41 + star.Phase)) * bounds.Height / 560f;
            Color tint = i % 7 == 0 ? second : first;
            int intensity = (int)((174 + 62 * Math.Sin(Phase + star.Phase)) * strength);
            float radius = (.82f + depth * (i % 13 == 0 ? 4.2f : 1.23f)) * particleScale;
            if (i % 13 == 0 && quality != 0)
            {
                dust.Color = Color.FromArgb(intensity * glow / 216, tint);
                graphics.FillEllipse(dust, x - radius * .35f, y - radius * .35f, radius * 1.7f, radius * 1.7f);
            }
            dust.Color = Color.FromArgb(intensity, Mix(tint, Color.White, i % 13 == 0 ? .37f : .1f));
            graphics.FillEllipse(dust, x, y, radius, radius);
        }
        perfStarMs += Stopwatch.GetElapsedTime(sect).TotalMilliseconds;
    }

    private static Color Mix(Color first, Color second, float amount) => Color.FromArgb(
        (int)(first.R + (second.R - first.R) * amount),
        (int)(first.G + (second.G - first.G) * amount),
        (int)(first.B + (second.B - first.B) * amount));

    public void Dispose()
    {
        frames.Dispose();
        buffer?.Dispose();
        hazeCache?.Dispose();
    }
}
