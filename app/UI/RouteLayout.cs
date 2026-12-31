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

    // Save a fraction of the full panel so a display change cannot strand the transport.
    internal static int CinemaHeight(int panel, int top, int edge, int chrome, int available, int minimum)
    {
        int room = Math.Max(1, available - chrome);
        int target = (int)Math.Round(panel * edge / 1000d) - top;
        return chrome + Math.Clamp(target, Math.Min(minimum, room), room);
    }

    internal static double PreviewZoom(int width, int height) =>
        height > 0 && (double)width / height is >= 1.30 and <= 1.38 ? 1.125 : 1;

    internal const int HomeColumns = 3;

    // All Side Hub pages share the mixer footprint. Video sizing never resizes the window.
    internal static int PanelWidth(int saved, int strips) => Math.Max(saved, 146 + 92 * strips);

    internal static (int Capacity, int Height) HomeGrid(int available, int chrome, int width, int dpi)
    {
        int height = Math.Max(1, available - chrome);
        int mediaWidth = Math.Max(1, (width - 110 * dpi / 96) / HomeColumns);
        int preferred = Math.Max(1, mediaWidth * 9 / 16 + 32 * dpi / 96);
        int rows = Math.Max(1, height / preferred);
        return (HomeColumns * rows, height);
    }
    // Shift one row even across the end. No duplicate games in a visible window.
    internal static int ScrollHome(int start, int count, int direction) =>
        count <= HomeColumns ? 0 : (start + Math.Sign(direction) * HomeColumns + count) % count;

    internal static int[] HomeWindow(int start, int count, int capacity) =>
        Enumerable.Range(0, Math.Min(count, capacity)).Select(i => (start + i) % count).ToArray();
    internal static float ScaleToFit(Size viewport, Size content) =>
        Math.Min(1f, Math.Min((float)Math.Max(1, viewport.Width) / Math.Max(1, content.Width),
            (float)Math.Max(1, viewport.Height) / Math.Max(1, content.Height)));
}
