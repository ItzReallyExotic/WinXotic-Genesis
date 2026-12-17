using System.Text.Json;

namespace GHelper.Library;

internal static class CosmicAppearance
{
    internal sealed record Setting(string Key, string Name, int Default, int Min = 0, int Max = 100);
    internal static readonly Setting[] Effects =
    [
        new("speed", "Animation speed", 50), new("brightness", "Background brightness", 82),
        new("background", "Background opacity", 100, 20), new("particles", "Particle density", 58),
        new("particle_speed", "Particle movement speed", 50), new("ribbons", "Energy ribbon intensity", 70),
        new("glow", "Background glow", 72), new("ambient", "Ambient lighting intensity", 85),
        new("parallax", "Particle parallax", 80)
    ];
    internal static readonly Setting[] Surfaces =
    [
        new("main", "Main interface opacity", 72, 45), new("library", "Library tile opacity", 92, 60),
        new("navigation", "Navigation bar opacity", 92, 55), new("actions", "Bottom action bar opacity", 94, 55),
        new("settings", "Settings panel opacity", 72, 50), new("command", "Command Center opacity", 100, 65),
        new("dimming", "Background dimming", 0, 0, 65), new("tile_glow", "Tile highlight intensity", 60),
        new("tile_shadow", "Tile shadow intensity", 60)
    ];
    internal static readonly Setting[] Choices =
    [
        new("enabled", "Live background", 1, 0, 1), new("preset", "Built-in theme", 0, 0, CosmicLive.Presets.Length - 1),
        new("quality", "Frame rate", 1, 0, 3), new("motion", "Reduced motion", 0, 0, 1),
        new("game_accent", "Use game artwork colors", 0, 0, 1),
        new("primary", "Primary color", 0, 0, CosmicLive.Accents.Length - 1),
        new("secondary", "Secondary color", 0, 0, CosmicLive.Accents.Length - 1),
        new("primary_rgb", "Custom primary RGB", -1, -1, 0xffffff),
        new("secondary_rgb", "Custom secondary RGB", -1, -1, 0xffffff)
    ];
    internal static IEnumerable<Setting> Settings => Effects.Concat(Surfaces).Concat(Choices);
    private static readonly Dictionary<string, Setting> Defaults = Settings.ToDictionary(setting => setting.Key);
    private static string ConfigKey(string key) => key == "motion" ? "cosmic_console_reduce_motion" : "cosmic_live_" + key;
    private static IReadOnlyDictionary<string, int>? preview;
    internal static void SetPreview(IReadOnlyDictionary<string, int>? values) => preview = values;
    internal static int Value(string key)
    {
        var spec = Defaults[key];
        if (preview?.TryGetValue(key, out int temporary) == true) return Math.Clamp(temporary, spec.Min, spec.Max);
        return Math.Clamp(AppConfig.Get(ConfigKey(key), spec.Default), spec.Min, spec.Max);
    }

    internal static byte Alpha(string key) => LayerAlpha(Value(key));

    // Child composition needs a translucent alpha even at the UI maximum.
    internal static byte LayerAlpha(double percent) => (byte)Math.Min(248, Math.Round(percent * 255 / 100));
    internal static Dictionary<string, int> Snapshot() => Defaults.Keys.ToDictionary(key => key, Value);
    internal static void Apply(IReadOnlyDictionary<string, int> values) =>
        AppConfig.SetIntegers(values.Where(pair => Defaults.ContainsKey(pair.Key)).ToDictionary(
            pair => ConfigKey(pair.Key), pair =>
            {
                var setting = Defaults[pair.Key];
                return Math.Clamp(pair.Value, setting.Min, setting.Max);
            }));

    internal static Dictionary<string, int> Normalize(Dictionary<string, int> values) =>
        Settings.ToDictionary(spec => spec.Key,
            spec => values.TryGetValue(spec.Key, out int value) ? Math.Clamp(value, spec.Min, spec.Max) : spec.Default);

    internal static Dictionary<string, Dictionary<string, int>> LoadPresets()
    {
        try
        {
            var items = JsonSerializer.Deserialize<Dictionary<string, Dictionary<string, int>>>(
                AppConfig.GetString("cosmic_appearance_presets", "{}"));
            return items?.Where(entry => ValidName(entry.Key) && entry.Value != null)
                .ToDictionary(entry => entry.Key, entry => Normalize(entry.Value), StringComparer.OrdinalIgnoreCase)
                ?? new(StringComparer.OrdinalIgnoreCase);
        }
        catch (Exception ex) when (ex is JsonException or ArgumentException)
        {
            Logger.WriteLine("Could not read appearance presets: " + ex.Message);
            return new(StringComparer.OrdinalIgnoreCase);
        }
    }

    internal static bool ValidName(string name) => !string.IsNullOrWhiteSpace(name) && name.Trim().Length <= 48 &&
        !CosmicLive.Presets.Contains(name.Trim(), StringComparer.OrdinalIgnoreCase);
    internal static void SavePresets(Dictionary<string, Dictionary<string, int>> presets) =>
        AppConfig.Set("cosmic_appearance_presets", JsonSerializer.Serialize(presets));
}
