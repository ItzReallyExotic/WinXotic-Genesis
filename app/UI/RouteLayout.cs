namespace GHelper.UI;

internal static class RouteLayout
{
    internal static Rectangle Fit(Rectangle area, Rectangle owner, Size chrome, Size content, int header)
    {
        int width = Math.Min(area.Width, Math.Max(owner.Width, content.Width + chrome.Width));
        int height = Math.Min(area.Height, Math.Max(owner.Height, content.Height + header + chrome.Height));
        return new Rectangle(Math.Clamp(owner.Left, area.Left, area.Right - width),
            Math.Clamp(owner.Top, area.Top, area.Bottom - height), width, height);
    }

    internal static bool FitsViewport(Rectangle client, Rectangle viewport, IEnumerable<Rectangle> visibleCards)
    {
        if (viewport.Width <= 0 || viewport.Height <= 0 || !client.Contains(viewport)) return false;
        var area = new Rectangle(Point.Empty, viewport.Size);
        bool any = false;
        foreach (var card in visibleCards)
        {
            if (card.Width <= 0 || card.Height <= 0 || !area.Contains(card)) return false;
            any = true;
        }
        return any;
    }

    internal static int RailHeight(int available, int count, int preferred) =>
        Math.Max(1, Math.Min(preferred, available / Math.Max(1, count)));

    internal static int ShelfRow(int available, int chrome, int rows, int minimum, int preferred) =>
        Math.Clamp((available - chrome) / Math.Max(1, rows), minimum, preferred);

    internal static float ScaleToFit(Size viewport, Size content) =>
        Math.Min(1f, Math.Min((float)Math.Max(1, viewport.Width) / Math.Max(1, content.Width),
            (float)Math.Max(1, viewport.Height) / Math.Max(1, content.Height)));
}
