using System.Text.Json;
using System.Text.RegularExpressions;

namespace GHelper.Library;

internal static class EpicLibraryDiscovery
{
    internal static IEnumerable<ImportedGame> ScanInstalled(CancellationToken token) =>
        Scan(Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.CommonApplicationData),
            "Epic", "EpicGamesLauncher", "Data", "Manifests"), token);

    internal static IEnumerable<ImportedGame> Scan(string directory, CancellationToken token)
    {
        if (!Directory.Exists(directory)) yield break;
        var found = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (string file in Directory.EnumerateFiles(directory, "*.item").Take(5000))
        {
            token.ThrowIfCancellationRequested();
            var match = Read(file);
            if (match != null && found.Add(match.Game.StoreIdentity!)) yield return match;
        }
    }

    private static ImportedGame? Read(string manifest)
    {
        try
        {
            using var stream = File.Open(manifest, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
            if (stream.Length > 1024 * 1024) return null;
            using var doc = JsonDocument.Parse(stream);
            var row = doc.RootElement;
            if (row.ValueKind != JsonValueKind.Object || Flag("bIsIncompleteInstall") || Flag("bIsApplication") == false &&
                row.TryGetProperty("bIsApplication", out _)) return null;
            if (row.TryGetProperty("AppCategories", out var categories) && categories.ValueKind == JsonValueKind.Array)
            {
                var names = categories.EnumerateArray().Where(item => item.ValueKind == JsonValueKind.String)
                    .Select(item => item.GetString()).ToHashSet(StringComparer.OrdinalIgnoreCase);
                if (names.Contains("plugins") || names.Contains("plugins/engine") ||
                    (names.Contains("addons") && !names.Contains("addons/launchable"))) return null;
            }

            var name = String("DisplayName");
            var app = String("AppName");
            var install = String("InstallLocation");
            var relative = String("LaunchExecutable");
            if (string.IsNullOrWhiteSpace(name) || name.Length > 200 || app == null ||
                !Regex.IsMatch(app, @"\A[A-Za-z0-9_.-]{1,128}\z") || install == null ||
                !Path.IsPathFullyQualified(install) || string.IsNullOrWhiteSpace(relative) || Path.IsPathRooted(relative))
                return null;
            string root = Path.TrimEndingDirectorySeparator(Path.GetFullPath(install)) + Path.DirectorySeparatorChar;
            string executable = Path.GetFullPath(Path.Combine(root, relative));
            if (!executable.StartsWith(root, StringComparison.OrdinalIgnoreCase) ||
                !Path.GetExtension(executable).Equals(".exe", StringComparison.OrdinalIgnoreCase) || !File.Exists(executable))
                return null;
            string uri = $"com.epicgames.launcher://apps/{Uri.EscapeDataString(app)}?action=launch&silent=true";
            return new(new LibraryGame(executable, null, name,
                [new("Play through Epic", LibraryActionKind.Storefront, uri, TrackingExecutable: executable)],
                StoreIdentity: "epic:" + app), "Windows");

            string? String(string key) => row.TryGetProperty(key, out var field) && field.ValueKind == JsonValueKind.String
                ? field.GetString() : null;
            bool Flag(string key) => row.TryGetProperty(key, out var field) && field.ValueKind == JsonValueKind.True;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or JsonException or ArgumentException)
        {
            return null;
        }
    }
}
