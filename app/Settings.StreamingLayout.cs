using GHelper.UI;

namespace GHelper;

public partial class SettingsForm
{
    internal enum HudPage { Home, Quick, Capture, Social, Media, Remote, PlayStation, Shortcuts, Browser, Tools, Settings, SmartLibrary, Recompiled, SyncSave, LibraryShortcut, PowerMenu, Mixer }
    internal sealed record SidebarItem(HudPage Page, HudGlyph Icon, bool Hidden = false);

    internal static IEnumerable<SidebarItem> MergeStreamingEntries(IEnumerable<SidebarItem> saved)
    {
        // The first visible provider keeps its position and icon. If both were hidden, retain that choice.
        static bool Provider(SidebarItem row) => row.Page is HudPage.Remote or HudPage.PlayStation;
        var entries = saved.OfType<SidebarItem>().ToArray();
        var primary = entries.FirstOrDefault(item => Provider(item) && !item.Hidden) ?? entries.FirstOrDefault(Provider);
        foreach (var original in entries)
        {
            if (!Provider(original)) yield return original;
            else if (ReferenceEquals(original, primary)) yield return original with { Page = HudPage.Remote };
        }
    }
}
