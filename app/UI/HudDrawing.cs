using System.Drawing.Drawing2D;

namespace GHelper.UI
{
    internal enum HudGlyph
    {
        None, Crown, Home, Power, Controller, Tools, Settings, Display, Frames, Chip, Scale, Sun, Battery, Keyboard,
        Capture, Social, Media, Shortcuts, Browser, Shutdown, Streaming, Layers, Mixer
    }

    internal sealed record HudButtonAppearance(HudGlyph Icon, Color Surface, Color Selected, Color Border,
        Color Text, Color Muted, Color Accent, bool Toggle, bool Centered, bool ColorizeIcon = false);

    internal static class HudDrawing
    {
        // Match GenesisFullscreenView.xaml Glass, Lit and Edge stops without a second animation loop.
        private static readonly ColorBlend Glass = new(4) {
            Colors = [Color.FromArgb(26,48,84), Color.FromArgb(9,21,42), Color.FromArgb(5,10,25), Color.FromArgb(18,34,66)],
            Positions = [0f,.17f,.75f,1f] };
        private static readonly ColorBlend Lit = new(4) {
            Colors = [Color.FromArgb(113,70,255), Color.FromArgb(9,87,128), Color.FromArgb(6,25,56), Color.FromArgb(0,185,204)],
            Positions = [0f,.25f,.67f,1f] };
        private static readonly ColorBlend Edge = new(3) {
            Colors = [Color.FromArgb(119,235,255), Color.FromArgb(38,83,129), Color.FromArgb(120,73,204)],
            Positions = [0f,.56f,1f] };
        internal static void Surface(Graphics graphics, Rectangle bounds, int radius, Color fill, Color edge,
            bool lit = false, bool hover = false)
        {
            if (bounds.Width < 2 || bounds.Height < 2) return;
            var rect = new RectangleF(bounds.X + .5f, bounds.Y + .5f, bounds.Width - 1f, bounds.Height - 1f);
            float diameter = Math.Min(2f * radius, Math.Min(rect.Width, rect.Height));
            using var path = new GraphicsPath();
            path.AddArc(rect.X, rect.Y, diameter, diameter, 180, 90);
            path.AddArc(rect.Right - diameter, rect.Y, diameter, diameter, 270, 90);
            path.AddArc(rect.Right - diameter, rect.Bottom - diameter, diameter, diameter, 0, 90);
            path.AddArc(rect.X, rect.Bottom - diameter, diameter, diameter, 90, 90);
            path.CloseFigure();
            graphics.SmoothingMode = SmoothingMode.AntiAlias;
            if (!SystemInformation.HighContrast && edge.A != 0 && fill.GetBrightness() < .55f && bounds.Height >= 22)
            {
                using var panel = new LinearGradientBrush(rect,Color.Black,Color.White,lit ? 44f : 80f);
                panel.InterpolationColors = lit ? Lit : Glass;
                graphics.FillPath(panel,path);
                if (hover && !lit)
                {
                    using var tint = new SolidBrush(Color.FromArgb(172,29,66,101));
                    graphics.FillPath(tint,path);
                }
                using var border = new LinearGradientBrush(rect,Color.Black,Color.White,50f) { InterpolationColors = Edge };
                using var outline = lit || hover ? new Pen(lit ? Color.FromArgb(79,255,255) : Color.FromArgb(125,247,255),lit ? 2f : 1f)
                    : new Pen(border);
                outline.Alignment = PenAlignment.Inset;
                graphics.DrawPath(outline,path);
                return;
            }
            using var brush = new LinearGradientBrush(rect, RButton.Shift(fill, Color.White, .035f), fill, LinearGradientMode.Vertical);
            graphics.FillPath(brush, path);
            if (edge.A == 0) return;
            using var pen = new Pen(edge);
            graphics.DrawPath(pen, path);
        }

        internal static void Icon(Graphics graphics, HudGlyph icon, Point center, int size, Color color)
        {
            var state = graphics.Save();
            graphics.SmoothingMode = SmoothingMode.AntiAlias;
            graphics.TranslateTransform(center.X - size / 2f, center.Y - size / 2f);
            graphics.ScaleTransform(size / 24f, size / 24f);
            using var pen = new Pen(color, 1.8f) { LineJoin = LineJoin.Round, StartCap = LineCap.Round, EndCap = LineCap.Round };
            void Line(params Point[] points) => graphics.DrawLines(pen, points);
            switch (icon)
            {
                case HudGlyph.Crown:
                    Line(new(2, 6), new(7, 10), new(12, 3), new(17, 10), new(22, 6), new(19, 17), new(5, 17), new(2, 6));
                    graphics.DrawLine(pen, 6, 21, 18, 21);
                    break;
                case HudGlyph.Home:
                    Line(new(3, 11), new(12, 3), new(21, 11), new(19, 11), new(19, 21), new(5, 21), new(5, 11), new(3, 11));
                    break;
                case HudGlyph.Power:
                    Line(new(14, 2), new(5, 13), new(11, 13), new(10, 22), new(20, 10), new(13, 10), new(14, 2));
                    break;
                case HudGlyph.Shutdown:
                    graphics.DrawArc(pen, 3, 4, 18, 17, -48, 276);
                    graphics.DrawLine(pen, 12, 2, 12, 11);
                    break;
                case HudGlyph.Controller:
                    Line(new(8, 6), new(16, 6), new(20, 8), new(22, 16), new(20, 19), new(16, 15), new(8, 15), new(4, 19), new(2, 16), new(4, 8), new(8, 6));
                    graphics.DrawLine(pen, 6, 11, 10, 11);
                    graphics.DrawLine(pen, 8, 9, 8, 13);
                    graphics.DrawEllipse(pen, 15, 10, 2, 2);
                    break;
                case HudGlyph.Tools:
                    Line(new(4, 21), new(15, 10), new(16, 5), new(20, 3), new(19, 7), new(22, 8), new(19, 12), new(15, 12));
                    Line(new(3, 5), new(6, 3), new(11, 8), new(8, 11), new(3, 5));
                    graphics.DrawLine(pen, 14, 15, 20, 21);
                    break;
                case HudGlyph.Settings:
                case HudGlyph.Sun:
                    graphics.DrawEllipse(pen, 7, 7, 10, 10);
                    for (int angle = 0; angle < 360; angle += 45)
                    {
                        float radians = angle * MathF.PI / 180;
                        float x = MathF.Cos(radians), y = MathF.Sin(radians);
                        graphics.DrawLine(pen, 12 + 8 * x, 12 + 8 * y, 12 + 10 * x, 12 + 10 * y);
                    }
                    if (icon == HudGlyph.Settings) graphics.DrawEllipse(pen, 10, 10, 4, 4);
                    break;
                case HudGlyph.Streaming:
                    graphics.DrawRectangle(pen, 2, 4, 20, 13);
                    graphics.DrawLine(pen, 12, 17, 12, 21);
                    graphics.DrawLine(pen, 7, 21, 17, 21);
                    graphics.DrawArc(pen, 6, 7, 12, 9, 213, 114);
                    graphics.DrawArc(pen, 9, 10, 6, 5, 215, 110);
                    break;
                case HudGlyph.Display:
                    graphics.DrawRectangle(pen, 2, 4, 20, 13);
                    graphics.DrawLine(pen, 12, 17, 12, 21);
                    graphics.DrawLine(pen, 7, 21, 17, 21);
                    break;
                case HudGlyph.Frames:
                    graphics.DrawRectangle(pen, 3, 7, 15, 14);
                    Line(new(7, 4), new(21, 4), new(21, 17));
                    Line(new(6, 15), new(9, 12), new(12, 16), new(15, 12));
                    break;
                case HudGlyph.Chip:
                    graphics.DrawRectangle(pen, 6, 6, 12, 12);
                    graphics.DrawRectangle(pen, 9, 9, 6, 6);
                    foreach (int pin in new[] { 9, 12, 15 })
                    {
                        graphics.DrawLine(pen, pin, 3, pin, 6);
                        graphics.DrawLine(pen, pin, 18, pin, 21);
                        graphics.DrawLine(pen, 3, pin, 6, pin);
                        graphics.DrawLine(pen, 18, pin, 21, pin);
                    }
                    break;
                case HudGlyph.Scale:
                    Line(new(14, 3), new(21, 3), new(21, 10));
                    Line(new(3, 14), new(3, 21), new(10, 21));
                    graphics.DrawLine(pen, 13, 11, 21, 3);
                    graphics.DrawLine(pen, 3, 21, 11, 13);
                    break;
                case HudGlyph.Battery:
                    graphics.DrawRectangle(pen, 2, 6, 18, 12);
                    graphics.DrawLine(pen, 22, 10, 22, 14);
                    graphics.DrawLine(pen, 6, 10, 6, 14);
                    graphics.DrawLine(pen, 10, 10, 10, 14);
                    break;
                case HudGlyph.Keyboard:
                    graphics.DrawRectangle(pen, 2, 5, 20, 14);
                    graphics.DrawLine(pen, 7, 15, 17, 15);
                    foreach (int key in new[] { 6, 10, 14, 18 })
                        graphics.DrawLine(pen, key, 9, key + 1, 9);
                    break;
                case HudGlyph.Capture:
                    graphics.DrawRectangle(pen, 2, 6, 14, 12);
                    Line(new(16, 10), new(22, 7), new(22, 17), new(16, 14));
                    break;
                case HudGlyph.Social:
                    graphics.DrawEllipse(pen, 4, 3, 7, 7);
                    graphics.DrawEllipse(pen, 14, 5, 6, 6);
                    graphics.DrawArc(pen, 2, 12, 12, 11, 180, 180);
                    graphics.DrawArc(pen, 13, 13, 9, 9, 180, 180);
                    break;
                case HudGlyph.Mixer:
                    foreach (var (x, y) in new[] { (5, 8), (12, 16), (19, 6) })
                    {
                        graphics.DrawLine(pen, x, 3, x, y-2);
                        graphics.DrawLine(pen, x, y+2, x, 21);
                        graphics.DrawEllipse(pen, x-2, y-2, 4, 4);
                    }
                    break;
                case HudGlyph.Media:
                    Line(new(8, 18), new(8, 5), new(20, 2), new(20, 15));
                    graphics.DrawEllipse(pen, 3, 16, 5, 5);
                    graphics.DrawEllipse(pen, 15, 13, 5, 5);
                    break;
                case HudGlyph.Shortcuts:
                    graphics.DrawRectangle(pen, 3, 4, 18, 16);
                    graphics.DrawLine(pen, 3, 9, 21, 9);
                    Line(new(9, 16), new(15, 12), new(15, 16));
                    break;
                case HudGlyph.Layers:
                    Line(new(3, 8), new(12, 3), new(21, 8), new(12, 13), new(3, 8));
                    Line(new(3, 12), new(12, 17), new(21, 12));
                    Line(new(3, 16), new(12, 21), new(21, 16));
                    break;
                case HudGlyph.Browser:
                    graphics.DrawEllipse(pen, 2, 2, 20, 20);
                    graphics.DrawEllipse(pen, 8, 2, 8, 20);
                    graphics.DrawLine(pen, 3, 12, 21, 12);
                    break;
            }
            graphics.Restore(state);
        }
    }
}
