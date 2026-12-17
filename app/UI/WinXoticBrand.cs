using System.Drawing.Drawing2D;
using System.Runtime.InteropServices;

namespace GHelper.UI;

internal static class WinXoticBrand
{
    private static readonly Lazy<Icon> Crown = new(() =>
    {
        using var stream = typeof(WinXoticBrand).Assembly.GetManifestResourceStream("WinXotic.Crown.ico")!;
        using var icon = new Icon(stream);
        return (Icon)icon.Clone();
    });

    internal static Icon AppIcon => Crown.Value;

    internal static Icon CreateTrayIcon(Color accent)
    {
        const int size = 32;
        using var bitmap = new Bitmap(size, size);
        using var graphics = Graphics.FromImage(bitmap);
        graphics.SmoothingMode = SmoothingMode.AntiAlias;
        using var plate = new SolidBrush(accent == Color.Black ? Color.WhiteSmoke : Color.FromArgb(17, 19, 28));
        graphics.FillEllipse(plate, 0, 0, size - 1, size - 1);
        HudDrawing.Icon(graphics, HudGlyph.Crown, new Point(size / 2, size / 2), 26, accent);
        nint handle = bitmap.GetHicon();
        try
        {
            using var icon = Icon.FromHandle(handle);
            return (Icon)icon.Clone();
        }
        finally { DestroyIcon(handle); }
    }

    [DllImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool DestroyIcon(nint icon);
}
