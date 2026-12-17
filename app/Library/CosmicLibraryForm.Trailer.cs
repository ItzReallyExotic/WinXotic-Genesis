using System.Runtime.InteropServices;

namespace GHelper.Library;

internal sealed partial class CosmicLibraryForm
{
    private Control[] trailerLayers = [];
    private bool editingTrailerSettings;
    private void OpenMediaSettings(bool trailerTab)
    {
        editingTrailerSettings = true;
        RestoreBrowsing(false);
        trailer.Stop();
        try { LibraryTrailer.Configure(this, trailerTab, media, Current, SearchTrailersAsync, SearchYouTubeAsync); }
        finally
        {
            editingTrailerSettings = false;
            if (!closing && !IsDisposed)
            {
                trailer.Stop();
                ApplyTrailerLayerOpacity();
                Select(selected, false);
                RestoreBrowsing(true);
            }
        }
    }

    private Panel actionBar = null!;
    private void ApplyTrailerLayerOpacity()
    {
        const int extendedStyle = -20;
        const int layered = 0x80000;
        double opacity = CosmicAppearance.Value("library") * Math.Clamp(AppConfig.Get("cosmic_trailer_panels", 90), 75, 100) / 100d -
            (UseConsoleLayout ? 8 + 14 * cinematicProgress : 27 * cinematicProgress);
        byte alpha = CosmicAppearance.LayerAlpha(Math.Clamp(opacity, 40, 100));
        if (actionBar != null)
            GHelper.UI.ScreenNavigation.SetSurfaceOpacity(actionBar, CosmicAppearance.LayerAlpha(
                Math.Clamp(CosmicAppearance.Value("actions") - 22 * cinematicProgress, 48, 100)));
        foreach (var layer in trailerLayers)
        {
            if (!layer.IsHandleCreated || layer.IsDisposed) continue;
            nint hwnd = layer.Handle;
            nint style = GetWindowLongPtr(hwnd, extendedStyle);
            if ((style & layered) == 0) SetWindowLongPtr(hwnd, extendedStyle, style | layered);
            SetLayeredWindowAttributes(hwnd, 0, alpha, 2);
        }
    }

    [DllImport("user32.dll", EntryPoint = "GetWindowLongPtrW")]
    private static extern nint GetWindowLongPtr(nint window, int index);

    [DllImport("user32.dll", EntryPoint = "SetWindowLongPtrW")]
    private static extern nint SetWindowLongPtr(nint window, int index, nint value);

    [DllImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool SetLayeredWindowAttributes(nint window, uint colorKey, byte alpha, uint flags);
}
