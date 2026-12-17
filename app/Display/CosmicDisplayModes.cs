using System.Runtime.InteropServices;

namespace GHelper.Display;

internal static class CosmicDisplayModes
{
    internal readonly record struct Resolution(int Width, int Height)
    {
        public override string ToString() => $"{Width} × {Height}";
    }

    private static Resolution SizeOf(DisplayNative.DEVMODE mode) => new(mode.dmPelsWidth, mode.dmPelsHeight);

    private static bool TryGetCurrentMode(string device, out DisplayNative.DEVMODE current)
    {
        current = ScreenNative.CreateDevmode();
        return DisplayNative.EnumDisplaySettingsEx(device, ScreenNative.ENUM_CURRENT_SETTINGS, ref current) != 0;
    }

    private static IEnumerable<DisplayNative.DEVMODE> EnumerateModes(string device, DisplayNative.DEVMODE current)
    {
        var entry = ScreenNative.CreateDevmode();
        for (int index = 0; DisplayNative.EnumDisplaySettingsEx(device, index, ref entry) != 0; index++)
        {
            if (entry.dmBitsPerPel == current.dmBitsPerPel &&
                entry.dmDisplayOrientation == current.dmDisplayOrientation &&
                entry.dmPelsWidth > 0 && entry.dmPelsHeight > 0)
                yield return entry;
        }
    }

    internal static IReadOnlyList<Resolution> GetResolutions(string device, out Resolution current)
    {
        current = default;
        if (!TryGetCurrentMode(device, out var mode)) return [];
        current = SizeOf(mode);
        return EnumerateModes(device, mode).Select(SizeOf).Append(current).Distinct()
            .OrderByDescending(size => size.Width).ThenByDescending(size => size.Height).ToArray();
    }

    internal static bool TryPreviewResolution(string device, Resolution size, out DisplayNative.DEVMODE previous,
        out DisplayNative.DEVMODE chosen, out int error)
    {
        chosen = default;
        error = 0;
        if (!TryGetCurrentMode(device, out previous)) { error = -1; return false; }
        if (SizeOf(previous) == size) return false;
        int refresh = previous.dmDisplayFrequency;
        foreach (var candidate in EnumerateModes(device, previous).Where(mode => SizeOf(mode) == size)
            .OrderBy(mode => Math.Abs((long)mode.dmDisplayFrequency - refresh)))
        {
            chosen = candidate;
            error = ApplyDisplayMode(device, ref chosen, DisplayNative.DisplaySettingsFlags.CDS_TEST);
            if (error != 0) continue;
            error = ApplyDisplayMode(device, ref chosen, 0);
            if (error == 0 && TryGetCurrentMode(device, out var actual) && SizeOf(actual) == size) return true;

            RestoreResolution(device, previous);
            if (error == 0) error = -1;
            return false;
        }

        if (error == 0) error = -2;
        return false;
    }

    internal static bool TryPreviewRefresh(string device, int refresh, out DisplayNative.DEVMODE previous)
    {
        if (!TryGetCurrentMode(device, out previous) || previous.dmDisplayFrequency == refresh) return false;
        var size = SizeOf(previous);
        foreach (var candidate in EnumerateModes(device, previous).Where(mode =>
                     SizeOf(mode) == size && mode.dmDisplayFrequency == refresh))
        {
            var mode = candidate;
            if (ApplyDisplayMode(device, ref mode, DisplayNative.DisplaySettingsFlags.CDS_TEST) != 0) continue;
            if (ApplyDisplayMode(device, ref mode, 0) != 0) continue;
            if (ScreenNative.GetRefreshRate(device) == refresh) return true;
            RestoreResolution(device, previous);
            return false;
        }
        return false;
    }

    internal static bool IsCurrentMode(string device, DisplayNative.DEVMODE previous, int requested) =>
        TryGetCurrentMode(device, out var current) && current.dmDisplayFrequency == requested &&
        SizeOf(current) == SizeOf(previous) && current.dmDisplayOrientation == previous.dmDisplayOrientation;

    internal static bool CommitResolution(string device, DisplayNative.DEVMODE mode) =>
        ApplyDisplayMode(device, ref mode, DisplayNative.DisplaySettingsFlags.CDS_UPDATEREGISTRY) == 0;

    internal static void RestoreResolution(string device, DisplayNative.DEVMODE mode, bool persist = false)
    {
        int result = ApplyDisplayMode(device, ref mode, persist ? DisplayNative.DisplaySettingsFlags.CDS_UPDATEREGISTRY : 0);
        if (result != 0)
        {
            Logger.WriteLine($"Restoring display resolution failed ({result}). Trying the saved Windows mode.");
            ResetDisplayMode(device, IntPtr.Zero, IntPtr.Zero, 0, IntPtr.Zero);
        }
    }

    private static int ApplyDisplayMode(string device, ref DisplayNative.DEVMODE mode, DisplayNative.DisplaySettingsFlags flags)
    {
        const int bitsPerPixel = 0x00040000;
        const int width = 0x00080000;
        const int height = 0x00100000;
        const int frequency = 0x00400000;
        mode.dmFields = bitsPerPixel | width | height | frequency;
        return DisplayNative.ChangeDisplaySettingsEx(device, ref mode, IntPtr.Zero, flags, IntPtr.Zero);
    }

    [DllImport("user32.dll", CharSet = CharSet.Unicode, EntryPoint = "ChangeDisplaySettingsExW", ExactSpelling = true)]
    private static extern int ResetDisplayMode(string device, IntPtr mode, IntPtr window, int flags, IntPtr parameter);
}
