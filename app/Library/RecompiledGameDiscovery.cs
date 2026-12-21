using System.Reflection.PortableExecutable;
using System.Text.Json;

namespace GHelper.Library;

internal static class RecompiledGameDiscovery
{
    internal sealed record Media(string Title, string? Cover);
    private static readonly System.Collections.Concurrent.ConcurrentDictionary<string, Media> MediaByPath =
        new(StringComparer.OrdinalIgnoreCase);
    private const string LongshotArt = "https://longshot.magicbean.dev/social/longshot.png";
    internal static Media? Lookup(string path) => MediaByPath.GetValueOrDefault(path) ??
        (Path.GetFileName(path).Equals("Longshot.exe", StringComparison.OrdinalIgnoreCase)
            ? new Media("Longshot", LongshotArt) : null);

    // Use the launcher project id, not the binary name, to find the original game.
    private static Dictionary<string, Media> ReadCatalog(string recordFile, HashSet<string> installed, CancellationToken token)
    {
        var result = new Dictionary<string, Media>(StringComparer.OrdinalIgnoreCase);
        string path = Path.Combine(Path.GetDirectoryName(recordFile)!, "cache", "pc-catalog.json");
        if (!File.Exists(path)) return result;
        try
        {
            using var file = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
            if (file.Length > 64 * 1024 * 1024) return result;
            using var data = JsonDocument.Parse(file);
            if (!data.RootElement.TryGetProperty("apps", out var apps) || apps.ValueKind != JsonValueKind.Array) return result;
            foreach (var app in apps.EnumerateArray())
            {
                token.ThrowIfCancellationRequested();
                if (app.ValueKind != JsonValueKind.Object || ReadString(app, "id") is not { } id || !installed.Contains(id)) continue;
                string? title = ReadString(app, "game");
                if (string.IsNullOrWhiteSpace(title) || title.Length > 160) continue;
                string? url = ReadString(app, "cover");
                result[id] = new(title.Trim(), IsStoreCover(url) ? url : null);
            }
        }
        catch (Exception ex) when (ex is IOException or JsonException or UnauthorizedAccessException or InvalidOperationException)
        { Logger.WriteLine("Recomp catalog skipped: " + ex.GetType().Name); }
        return result;
    }

    internal static bool IsStoreCover(string? source) =>
        source == LongshotArt || Uri.TryCreate(source, UriKind.Absolute, out var url) && url.Scheme == "https" && url.IsDefaultPort &&
        url.UserInfo.Length == 0 && url.Host == "recompstore.com" && url.AbsolutePath.StartsWith("/media/pc-", StringComparison.Ordinal);

    // RecompLauncher documents its Windows library default and the actual game
    // binaries separately from the upstream setup and builder executables.
    internal static IEnumerable<ImportedGame> ScanDefault(CancellationToken token)
    {
        string root = Path.GetPathRoot(Environment.SystemDirectory) ?? @"C:\";
        string library = Path.Combine(root, "Recomp Library");
        string records = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "com.recomplauncher.app", "library.json");
        return ReadInstalled(records, token).Concat(Directory.Exists(library) ? Scan(library, token) : [])
            .DistinctBy(item => item.Game.ImportIdentity, StringComparer.OrdinalIgnoreCase);
    }

    internal static IEnumerable<ImportedGame> Scan(string root, CancellationToken token)
    {
        var options = new EnumerationOptions
        {
            RecurseSubdirectories = true,
            MaxRecursionDepth = 6,
            IgnoreInaccessible = true,
            AttributesToSkip = FileAttributes.ReparsePoint
        };
        var found = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        int examined = 0;
        foreach (string path in Directory.EnumerateFiles(root, "*.exe", options))
        {
            token.ThrowIfCancellationRequested();
            if (++examined > 20_000) yield break;
            string? title = Path.GetFileNameWithoutExtension(path).ToLowerInvariant() switch
            {
                "longshot" => "Longshot",
                "hookshot" => "Hookshot",
                _ => null
            };
            if (title == null || !IsWindowsExecutable(path) || !found.Add(path)) continue;
            string folder = Path.GetDirectoryName(path)!;
            yield return new(new LibraryGame(path, null, title,
                [new("Play", LibraryActionKind.Executable, path, WorkingDirectory: folder)]), "Recompiled");
        }
    }

    internal static IReadOnlyList<ImportedGame> ReadInstalled(string recordFile, CancellationToken token)
    {
        var result = new List<ImportedGame>();
        try
        {
            using var stream = File.Open(recordFile, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
            if (stream.Length > 16 * 1024 * 1024) return result;
            using var document = JsonDocument.Parse(stream);
            if (document.RootElement.ValueKind != JsonValueKind.Object ||
                !document.RootElement.TryGetProperty("installed", out var installed) || installed.ValueKind != JsonValueKind.Object)
                return result;
            var entries = installed.EnumerateObject().Take(3000).ToArray();
            var catalog = ReadCatalog(recordFile, entries.Select(e => e.Name).ToHashSet(StringComparer.OrdinalIgnoreCase), token);
            foreach (var property in entries)
            {
                token.ThrowIfCancellationRequested();
                var entry = property.Value;
                if (entry.ValueKind != JsonValueKind.Object ||
                    (entry.TryGetProperty("build_cut", out var interrupted) && interrupted.ValueKind == JsonValueKind.True)) continue;
                string? folder = ReadString(entry, "path"), relative = ReadString(entry, "exe");
                if (string.IsNullOrWhiteSpace(folder) || string.IsNullOrWhiteSpace(relative) ||
                    !Path.IsPathFullyQualified(folder)) continue;
                string root = Path.TrimEndingDirectorySeparator(Path.GetFullPath(folder)) + Path.DirectorySeparatorChar;
                if (Path.IsPathRooted(relative))
                {
                    // Relocated installs can have an absolute path inside the managed library.
                    if (!Path.IsPathFullyQualified(relative)) continue;
                    string managed = Path.Combine(Path.GetPathRoot(Environment.SystemDirectory)!, "Recomp Library") + Path.DirectorySeparatorChar;
                    if (!root.StartsWith(managed, StringComparison.OrdinalIgnoreCase)) continue;
                    root = managed;
                }
                string path = Path.GetFullPath(Path.Combine(root, relative));
                if (!path.StartsWith(root, StringComparison.OrdinalIgnoreCase) ||
                    !Path.GetExtension(path).Equals(".exe", StringComparison.OrdinalIgnoreCase) || !IsWindowsExecutable(path)) continue;
                var name = ReadString(entry, "name") ?? Path.GetFileNameWithoutExtension(path);
                if (name.Length > 160) continue;
                string? tag = ReadString(entry, "tag");
                if (tag?.Length > 80) tag = null;
                if (catalog.TryGetValue(property.Name, out var media)) MediaByPath[path] = media;
                else MediaByPath.TryRemove(path, out _);
                result.Add(new(new LibraryGame(path, null, name,
                    [new("Play", LibraryActionKind.Executable, path, WorkingDirectory: Path.GetDirectoryName(path)!)],
                    RecompVersion: tag), "Recompiled", Artwork: ReadArtwork(recordFile, entry)));
            }
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or JsonException or ArgumentException)
        {
            Logger.WriteLine("RecompLauncher library read skipped: " + ex.GetType().Name);
        }
        return result;
    }

    private static IReadOnlyDictionary<UI.CosmicArtwork.Kind, string>? ReadArtwork(string recordFile, JsonElement entry)
    {
        string root = Path.Combine(Path.GetDirectoryName(Path.GetFullPath(recordFile))!, "covers") + Path.DirectorySeparatorChar;
        var artwork = new Dictionary<UI.CosmicArtwork.Kind, string>();
        foreach (var (field, kind) in new[] { ("cover_file", UI.CosmicArtwork.Kind.Cover),
            ("hero_file", UI.CosmicArtwork.Kind.Banner), ("logo_file", UI.CosmicArtwork.Kind.Logo) })
        {
            string? value = ReadString(entry, field);
            if (string.IsNullOrWhiteSpace(value) || !Path.IsPathFullyQualified(value)) continue;
            string path = Path.GetFullPath(value);
            if (path.StartsWith(root, StringComparison.OrdinalIgnoreCase) && File.Exists(path))
                artwork[kind] = path;
        }
        return artwork.Count > 0 ? artwork : null;
    }
    private static string? ReadString(JsonElement row, string key) =>
        row.TryGetProperty(key, out var field) && field.ValueKind == JsonValueKind.String ? field.GetString() : null;
    private static bool IsWindowsExecutable(string path)
    {
        try
        {
            using var input = File.OpenRead(path);
            using var image = new PEReader(input);
            return image.PEHeaders.PEHeader != null &&
                image.PEHeaders.CoffHeader.Machine is Machine.Amd64 or Machine.I386 &&
                !image.PEHeaders.IsDll;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or BadImageFormatException)
        {
            return false;
        }
    }
}
