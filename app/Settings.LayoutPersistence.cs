using System.Text.Json;

namespace GHelper
{
    public partial class SettingsForm
    {
        [Flags]
        private enum HudFilter { All = 0, Display = 1, Frames = 2, Gpu = 4, Scaling = 8, System = 16, Battery = 32, Controller = 64 }

        private readonly Dictionary<string, HudFilter> hudCategoryOverrides = new(StringComparer.Ordinal);
        private List<string> hudOrder = [];
        private bool sidebarDraggingLocked;

        private static bool CommitSidebarPreference(string key, string value)
        {
            try { AppConfig.CommitStrings(new Dictionary<string, string> { [key] = value }); return true; }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or InvalidDataException)
            {
                Logger.WriteLine("Sidebar preference commit failed. Check storage and permissions.");
                return false;
            }
        }

        private bool ToggleSidebarDragLock()
        {
            if (!CommitSidebarPreference("cosmic_sidebar_drag_locked", sidebarDraggingLocked ? "0" : "1")) return false;
            sidebarDraggingLocked = !sidebarDraggingLocked;
            return true;
        }

        private void LoadHudLayout()
        {
            sidebarDraggingLocked = AppConfig.Is("cosmic_sidebar_drag_locked");
            hudOrder.Clear();
            hudCategoryOverrides.Clear();
            // A malformed record must not discard unrelated preferences or reach Dictionary.Remove(null).
            try
            {
                using var order = JsonDocument.Parse(AppConfig.GetString("cosmic_hud_order", "[]"));
                var seen = new HashSet<string>(StringComparer.Ordinal);
                if (order.RootElement.ValueKind == JsonValueKind.Array)
                    foreach (var entry in order.RootElement.EnumerateArray())
                        if (entry.ValueKind == JsonValueKind.String && entry.GetString() is { } id
                            && !string.IsNullOrWhiteSpace(id) && seen.Add(id)) hudOrder.Add(id);
            }
            catch (JsonException) { Logger.WriteLine("Invalid Performance tile order. Showing default order."); }
            try
            {
                using var categories = JsonDocument.Parse(AppConfig.GetString("cosmic_hud_categories", "{}"));
                if (categories.RootElement.ValueKind != JsonValueKind.Object) return;
                foreach (var entry in categories.RootElement.EnumerateObject())
                    if (!string.IsNullOrWhiteSpace(entry.Name) && entry.Value.ValueKind == JsonValueKind.Number
                        && entry.Value.TryGetInt32(out int category) && category != 0 && Enum.IsDefined((HudFilter)category))
                        hudCategoryOverrides[entry.Name] = (HudFilter)category;
            }
            catch (JsonException) { Logger.WriteLine("Invalid Performance categories. Showing default categories."); }
        }

        private bool SaveHudLayout()
        {
            try
            {
                AppConfig.CommitStrings(new Dictionary<string,string>
                {
                    ["cosmic_hud_order"] = JsonSerializer.Serialize(hudOrder),
                    ["cosmic_hud_categories"] = JsonSerializer.Serialize(hudCategoryOverrides)
                });
                return true;
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or InvalidDataException)
            {
                LoadHudLayout();
                Logger.WriteLine("Could not save Performance layout. Restored previous order and categories.");
                return false;
            }
        }
    }
}
