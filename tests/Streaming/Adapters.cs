// Never access the actual settings, controller, network or installed clients.
using System.Text.Json;
namespace GHelper.UI { internal enum HudGlyph { Home, Streaming, Controller } }
namespace GHelper.Display { }
namespace GHelper
{
    static partial class AppConfig
    {
        private static Dictionary<string,string> data = [];
        internal static string? FixturePath;
        internal static void ReloadFixture() =>
            data = JsonSerializer.Deserialize<Dictionary<string,string>>(File.ReadAllText(FixturePath!))!;
        internal static void CommitStrings(IReadOnlyDictionary<string,string> changes)
        {
            var copy = new Dictionary<string,string>(data);
            foreach (var pair in changes) copy[pair.Key] = pair.Value;
            if (FixturePath != null)
                Helpers.SettingsStore.Commit(FixturePath, stream => JsonSerializer.Serialize(stream, copy), new());
            data = copy;
        }
        public static string GetString(string key, string fallback) => data.GetValueOrDefault(key, fallback);
        public static void Set(string key, string value) => data[key] = value;
    }
}
