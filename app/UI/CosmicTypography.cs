using System.Drawing.Drawing2D;

namespace GHelper.UI;

internal static class CosmicTypography
{
    internal static readonly Font Body = new("Segoe UI", 9f);
    internal static readonly Font Description = new("Segoe UI", 11f);
    internal static readonly Font Command = new("Segoe UI Semibold", 10f);
    internal static readonly Font Primary = new("Bahnschrift", 12f, FontStyle.Bold);
    internal static readonly Font Instrument = new("Consolas", 11f, FontStyle.Bold);

    internal static Font Heading(float points) => new("Bahnschrift", points, FontStyle.Bold);

    private const TextFormatFlags MeasureFlags = TextFormatFlags.NoPadding | TextFormatFlags.NoPrefix |
        TextFormatFlags.SingleLine;

    internal static void Draw(Graphics graphics, string text, Font font, Rectangle bounds, Color color,
        Color accent, ContentAlignment alignment, float depth = 0, bool sculpt = false)
    {
        if (bounds.Width < 3 || bounds.Height < 3 || string.IsNullOrWhiteSpace(text)) return;

        var flags = MeasureFlags | TextFormatFlags.EndEllipsis | TextFormatFlags.VerticalCenter;
        flags |= alignment is ContentAlignment.MiddleCenter or ContentAlignment.TopCenter or ContentAlignment.BottomCenter
            ? TextFormatFlags.HorizontalCenter : alignment is ContentAlignment.MiddleRight or ContentAlignment.TopRight
                or ContentAlignment.BottomRight ? TextFormatFlags.Right : TextFormatFlags.Left;

        Size measured = TextRenderer.MeasureText(graphics, text, font, Size.Empty, MeasureFlags);
        float fit = Math.Min((bounds.Width - 3f) / measured.Width, (bounds.Height - 2f) / measured.Height);
        using var fitted = fit < 1 && font.SizeInPoints > 8.75f
            ? new Font(font.FontFamily, Math.Max(8.75f, font.SizeInPoints * Math.Max(.82f, fit)), font.Style)
            : null;
        font = fitted ?? font;
        if (sculpt && !SystemInformation.HighContrast &&
            TextRenderer.MeasureText(graphics, text, font, Size.Empty, MeasureFlags).Width <= bounds.Width - 3)
        {
            using var path = new GraphicsPath(FillMode.Winding);
            using var format = new StringFormat(StringFormat.GenericTypographic)
            {
                FormatFlags = StringFormatFlags.NoWrap
            };
            path.AddString(text, font.FontFamily, (int)font.Style, font.SizeInPoints * graphics.DpiY / 72f, PointF.Empty, format);
            var ink = path.GetBounds();
            if (ink.Width > 0 && ink.Height > 0 && ink.Width <= bounds.Width - 2 && ink.Height <= bounds.Height - 2)
            {
                float x = flags.HasFlag(TextFormatFlags.HorizontalCenter) ? (bounds.Width - ink.Width) / 2 :
                    flags.HasFlag(TextFormatFlags.Right) ? bounds.Width - ink.Width - 2 : 1;
                float y = (bounds.Height - ink.Height) / 2;
                var state = graphics.Save();
                graphics.SetClip(bounds, CombineMode.Intersect);
                graphics.SmoothingMode = SmoothingMode.AntiAlias;
                graphics.TranslateTransform(bounds.X + x - ink.X, bounds.Y + y - ink.Y);
                using var shade = new SolidBrush(Color.FromArgb(Library.CosmicAppearance.Value("tile_shadow") * 255 / 100, 2, 5, 15));
                graphics.TranslateTransform(1, 2.4f + depth);
                graphics.FillPath(shade, path);
                graphics.TranslateTransform(-1, -1.5f - depth);
                using var edge = new SolidBrush(RButton.Shift(accent, Color.Black, .54f));
                graphics.FillPath(edge, path);
                graphics.TranslateTransform(0, -.9f);
                using var face = new LinearGradientBrush(ink, RButton.Shift(color, Color.White, .38f),
                    RButton.Shift(color, accent, .32f + depth * .16f), 90);
                graphics.FillPath(face, path);
                graphics.Restore(state);
                return;
            }
        }

        if (depth > 0 && Library.CosmicAppearance.Value("tile_shadow") > 0 && !SystemInformation.HighContrast)
        {
            var shadow = bounds;
            shadow.Offset(0, depth > .55f ? 2 : 1);
            TextRenderer.DrawText(graphics, text, font, shadow, RButton.Shift(color, Color.FromArgb(8, 12, 24), Library.CosmicAppearance.Value("tile_shadow") / 100f), flags);
            color = RButton.Shift(color, accent, .20f * depth);
        }
        TextRenderer.DrawText(graphics, text, font, bounds, color, flags);
    }
}

internal class CosmicLabel : Label
{
    protected override void OnPaint(PaintEventArgs e)
    {
        var bounds = Rectangle.FromLTRB(Padding.Left, Padding.Top, Width - Padding.Right, Height - Padding.Bottom);
        if (SystemInformation.HighContrast || UseMnemonic && Text.Contains('&') ||
            Text.Contains('\n') || ((!AutoEllipsis || bounds.Height >= Font.Height * 2) && TextRenderer.MeasureText(Text, Font).Width > bounds.Width + 5))
        {
            base.OnPaint(e);
            return;
        }
        int height = TextRenderer.MeasureText("Ag", Font).Height;
        if (TextAlign is ContentAlignment.TopLeft or ContentAlignment.TopCenter or ContentAlignment.TopRight)
            bounds.Height = Math.Min(bounds.Height, height);
        else if (TextAlign is ContentAlignment.BottomLeft or ContentAlignment.BottomCenter or ContentAlignment.BottomRight)
            bounds = Rectangle.FromLTRB(bounds.Left, Math.Max(bounds.Top, bounds.Bottom - height), bounds.Right, bounds.Bottom);
        CosmicTypography.Draw(e.Graphics, Text, Font, bounds, Enabled ? ForeColor : SystemColors.GrayText,
            RForm.CosmicAccent, TextAlign, .3f, sculpt: Enabled);
    }
}

internal sealed class CosmicHeading : CosmicLabel { }
