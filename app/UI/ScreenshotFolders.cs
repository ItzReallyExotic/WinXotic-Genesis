using Microsoft.Win32;
using System.Runtime.InteropServices;
using System.Text.Json;
using System.Text.RegularExpressions;

namespace GHelper.UI;

internal static class ScreenshotFolders
{
    [DllImport("shell32.dll")]
    private static extern int SHGetKnownFolderPath(in Guid id, uint flags, nint token, out nint path);

    // FOLDERID_Screenshots and FOLDERID_AppCaptures follow shell redirection.
    private static readonly Guid[] KnownFolders =
        [new("b7bede81-df94-4682-a7d8-57a52620b86f"), new("edc0fe71-98d8-4f4a-b920-c8dc133cb165")];

    internal static IEnumerable<string> Discover()
    {
        var known = new List<string>();
        foreach (var id in KnownFolders)
        {
            if (SHGetKnownFolderPath(id, 0, 0, out var path) != 0) continue;
            try { if (Marshal.PtrToStringUni(path) is { Length: > 0 } folder) known.Add(folder); }
            finally { Marshal.FreeCoTaskMem(path); }
        }

        var clouds = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var variable in new[] { "OneDrive", "OneDriveConsumer", "OneDriveCommercial" })
            if (Environment.GetEnvironmentVariable(variable) is { Length: > 0 } root) clouds.Add(root);
        try
        {
            using var accounts = Registry.CurrentUser.OpenSubKey(@"Software\Microsoft\OneDrive\Accounts");
            foreach (var name in accounts?.GetSubKeyNames() ?? [])
            {
                using var account = accounts!.OpenSubKey(name);
                if (account?.GetValue("UserFolder") is string root) clouds.Add(root);
            }
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or System.Security.SecurityException) { }

        string? steam = null;
        try { steam = Registry.GetValue(@"HKEY_CURRENT_USER\Software\Valve\Steam", "SteamPath", null) as string; }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or System.Security.SecurityException) { }
        steam ??= Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFilesX86), "Steam");
        return Resolve(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile),
            Environment.GetFolderPath(Environment.SpecialFolder.MyPictures),
            Environment.GetFolderPath(Environment.SpecialFolder.MyVideos),
            Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments),
            Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData),
            steam, known, clouds);
    }

    private static string? Normalize(string? path)
    {
        if (string.IsNullOrWhiteSpace(path)) return null;
        try
        {
            path = Environment.ExpandEnvironmentVariables(path.Trim().Trim('"'));
            if (!Path.IsPathFullyQualified(path) || path.StartsWith(@"\\", StringComparison.Ordinal))
                return null;
            path = Path.TrimEndingDirectorySeparator(Path.GetFullPath(path));
            return Path.GetDirectoryName(path) == null ? null : path;
        }
        catch (Exception ex) when (ex is ArgumentException or IOException or NotSupportedException) { return null; }
    }

    internal static IEnumerable<string> Resolve(string home, string pictures, string videos, string docs,
        string roaming, string steam, IEnumerable<string> known, IEnumerable<string> clouds)
    {
        var found = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var excluded = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        void Exclude(string path)
        {
            if (Normalize(path) is { } folder) excluded.Add(folder);
        }
        void Add(string path)
        {
            if (Normalize(path) is { } folder && !excluded.Contains(folder) && Directory.Exists(folder))
                found.Add(folder);
        }

        // An export preference pointing straight at Pictures or Desktop must not expose personal images.
        foreach (string path in new[] { home, pictures, videos, docs, roaming, steam }) Exclude(path);
        foreach (string name in new[] { "Desktop", "Documents", "Pictures", "Videos", "Downloads" })
            Exclude(Path.Combine(home, name));
        foreach (string root in clouds)
        {
            if (Normalize(root) is not { } cloud) continue;
            Exclude(cloud);
            foreach (string name in new[] { "Pictures", "Videos", "Desktop", "Documents" })
                Exclude(Path.Combine(cloud, name));
            Add(Path.Combine(cloud, "Pictures", "Screenshots"));
            Add(Path.Combine(cloud, "Videos", "Captures"));
        }
        foreach (var folder in known) Add(folder);
        // Include direct game shots as well as legacy and redirected screenshots.
        Add(Path.Combine(pictures, "Screenshots"));
        Add(Path.Combine(pictures, "WinXotic", "Screenshots"));
        Add(Path.Combine(videos, "Captures"));
        Add(Path.Combine(home, "Pictures", "Screenshots"));
        Add(Path.Combine(home, "Videos", "Captures"));
        Add(Path.Combine(videos, "Radeon ReLive"));
        foreach (var folder in ToolFolders(steam, docs, roaming, excluded)) Add(folder);
        return found;
    }

    internal static IEnumerable<string> ToolFolders(string steam, string docs, string roaming) =>
        ToolFolders(steam, docs, roaming, new HashSet<string>(StringComparer.OrdinalIgnoreCase));

    // Probe only tool-owned paths. Never recurse through Pictures or a game library.
    private static IEnumerable<string> ToolFolders(string steam, string docs, string roaming, HashSet<string> excluded)
    {
        static string[] Children(string root)
        {
            if (Normalize(root) is not { } folder) return [];
            try { return Directory.GetDirectories(folder); }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { return []; }
        }
        static string Config(string file)
        {
            if (Normalize(file) is not { } path) return "";
            try { return new FileInfo(path).Length <= 4_000_000 ? File.ReadAllText(path) : ""; }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { return ""; }
        }
        static string? SteamExport(string vdf)
        {
            var match = Regex.Match(vdf, "\"ScreenshotPath\"\\s+\"([^\"]+)\"", RegexOptions.IgnoreCase);
            return match.Success ? match.Groups[1].Value.Replace(@"\\", @"\") : null;
        }
        if (SteamExport(Config(Path.Combine(steam, "config", "config.vdf"))) is { } export) yield return export;
        foreach (var account in Children(Path.Combine(steam, "userdata")))
        {
            if (!uint.TryParse(Path.GetFileName(account), out _)) continue;
            foreach (var app in Children(Path.Combine(account, "760", "remote")))
                if (ulong.TryParse(Path.GetFileName(app), out _)) yield return Path.Combine(app, "screenshots");
            if (SteamExport(Config(Path.Combine(account, "config", "localconfig.vdf"))) is { } custom)
                yield return custom;
        }

        string share = Path.Combine(docs, "ShareX");
        string shots = Path.Combine(share, "Screenshots");
        string config = Config(Path.Combine(share, "ApplicationConfig.json"));
        if (config.Length > 0)
        {
            try
            {
                using var json = JsonDocument.Parse(config);
                var root = json.RootElement;
                if (root.ValueKind == JsonValueKind.Object &&
                    root.TryGetProperty("UseCustomScreenshotsPath", out var enabled) && enabled.ValueKind == JsonValueKind.True &&
                    root.TryGetProperty("CustomScreenshotsPath", out var custom) && custom.ValueKind == JsonValueKind.String &&
                    Normalize(custom.GetString()) is { } path) shots = path;
            }
            catch (JsonException) { }
        }
        if (Normalize(shots) is { } baseFolder && !excluded.Contains(baseFolder))
        {
            yield return baseFolder;
            foreach (var month in Children(baseFolder))
                if (Regex.IsMatch(Path.GetFileName(month), @"^\d{4}[-_](0[1-9]|1[0-2])$")) yield return month;
        }
        var ini = Config(Path.Combine(roaming, "Greenshot", "Greenshot.ini"));
        var output = Regex.Match(ini, @"(?im)^[ \t]*OutputFilePath[ \t]*=[ \t]*([^\r\n]+)\r?$");
        if (output.Success) yield return output.Groups[1].Value.Trim().Trim('"');
    }
}
