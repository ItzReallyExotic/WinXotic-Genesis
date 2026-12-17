using System.Drawing.Drawing2D;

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
        frames.Interval = quality == 0 || AppConfig.Is("cosmic_console_low_power") ? 67 : quality == 1 ? 33 : 16;
        if (!frames.Enabled)
        {
            lastTick = Environment.TickCount64;
            frames.Start();
        }
    }

    internal void Paint(Graphics graphics, Rectangle bounds, bool subdued)
    {
        if (bounds.Width < 2 || bounds.Height < 2) return;
        if (!Enabled)
        {
            using var flat = new SolidBrush(Color.FromArgb(13, 18, 30));
            graphics.FillRectangle(flat, bounds);
            return;
        }
        int width = Math.Min(bounds.Width, quality == 0 ? 540 : quality == 1 ? 800 : 1120);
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
        var state = graphics.Save();
        graphics.CompositingMode = CompositingMode.SourceCopy;
        graphics.InterpolationMode = InterpolationMode.Bilinear;
        graphics.PixelOffsetMode = PixelOffsetMode.Half;
        graphics.DrawImage(buffer, bounds, 0, 0, width, height, GraphicsUnit.Pixel);
        graphics.Restore(state);
    }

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

        var state = graphics.Save();
        graphics.TranslateTransform(bounds.Left, bounds.Top);
        graphics.ScaleTransform(bounds.Width / 1000f, bounds.Height / 560f);
        graphics.SmoothingMode = SmoothingMode.AntiAlias;
        float strength = palette.Strength * light;
        using (var hazeShape = new GraphicsPath())
        {
            hazeShape.AddEllipse(-360, -415, 1450, 920);
            using var haze = new PathGradientBrush(hazeShape)
            {
                CenterPoint = new PointF(100 + 95 * (float)Math.Sin(Phase * .32), 38 + 50 * (float)Math.Cos(Phase * .29)),
                CenterColor = Color.FromArgb((int)(210 * strength * ambient / 100f), first),
                SurroundColors = [Color.FromArgb(0, first)]
            };
            graphics.FillPath(haze, hazeShape);
        }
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
    }

    private static Color Mix(Color first, Color second, float amount) => Color.FromArgb(
        (int)(first.R + (second.R - first.R) * amount),
        (int)(first.G + (second.G - first.G) * amount),
        (int)(first.B + (second.B - first.B) * amount));

    public void Dispose()
    {
        frames.Dispose();
        buffer?.Dispose();
    }
}
