using Microsoft.Win32;
using System.IO.Enumeration;
using System.Text.Json;
using System.Text.RegularExpressions;
using GHelper.UI;

namespace GHelper.Library;

internal sealed record ImportedGame(LibraryGame Game, string Platform = "Windows", LibraryMetadata? Metadata = null,
    IReadOnlyDictionary<CosmicArtwork.Kind, string>? Artwork = null, string? TrailerFile = null, DateTimeOffset? LastPlayed = null,
    string? MicroTrailerFile = null)
{
    public override string ToString() => $"{Game.Name} · {Platform}" + (Game.RecompVersion is { Length: > 0 } version ? $" · {version}" : "");
}

internal sealed record EmulatorScan(string Name, string Emulator, string WorkingDirectory, string Arguments,
    string Extensions, string Platform, string RomDirectory)
{
    public string? CorePath { get; init; }
    public bool InspectZip { get; init; }
    public override string ToString() => Name;
}

internal static class LibraryImport
{
    internal const string ScanKey = "phase4_emulator_scans";
    private static readonly Regex DiscNumber = new(
        @"^(?<title>.+?)\s*[\(\[]\s*(?:disc|disk)\s*(?<number>[1-9]\d?)\s*[\)\]]$",
        RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);

    internal static EmulatorScan[] SavedScans() =>
        JsonSerializer.Deserialize<EmulatorScan[]>(AppConfig.GetString(ScanKey, "[]")) ?? [];

    internal static string MergeScan(EmulatorScan scan) => JsonSerializer.Serialize(
        SavedScans().Where(item => !item.Emulator.Equals(scan.Emulator, StringComparison.OrdinalIgnoreCase) ||
            !item.RomDirectory.Equals(scan.RomDirectory, StringComparison.OrdinalIgnoreCase) ||
            !string.Equals(item.CorePath, scan.CorePath, StringComparison.OrdinalIgnoreCase)).Append(scan));

    private static readonly EnumerationOptions Options = new()
    { RecurseSubdirectories = true, IgnoreInaccessible = true, AttributesToSkip = FileAttributes.ReparsePoint };

    internal static IEnumerable<ImportedGame> ScanExecutables(string root, CancellationToken ct)
    {
        foreach (var path in Directory.EnumerateFiles(root, "*", Options))
        {
            ct.ThrowIfCancellationRequested();
            string ext = Path.GetExtension(path).ToLowerInvariant();
            if (ext is ".exe" or ".lnk")
                yield return new(new LibraryGame(path, null, Path.GetFileNameWithoutExtension(path),
                    [new("Play", ext == ".lnk" ? LibraryActionKind.Shortcut : LibraryActionKind.Executable, path)]));
        }
    }

    internal static ImportedGame ImportRom(string rom, string emulator, EmulatorScan? chosen = null, CancellationToken token = default)
    {
        if (!File.Exists(rom)) throw new FileNotFoundException("Choose an existing ROM file.", rom);
        if (new FileInfo(rom).Length == 0) throw new InvalidDataException("The selected ROM is empty.");
        if (!File.Exists(emulator) || !Path.GetExtension(emulator).Equals(".exe", StringComparison.OrdinalIgnoreCase))
            throw new FileNotFoundException("Choose an existing emulator executable.", emulator);
        string directory = Path.GetDirectoryName(rom)!;
        var profile = chosen ?? PreferredScan(emulator, directory);
        if (profile == null)
        {
            if (EmulatorProfiles.IsRetroArch(emulator)) throw new InvalidOperationException("Choose an installed RetroArch core before importing.");
            var action = new LibraryAction(Path.GetFileNameWithoutExtension(emulator), LibraryActionKind.Emulator,
                emulator, "{rom}", WorkingDirectory: Path.GetDirectoryName(emulator)!, Rom: rom);
            string fallbackTitle = Path.GetFileNameWithoutExtension(rom);
            if (fallbackTitle.Equals("default", StringComparison.OrdinalIgnoreCase) ||
                fallbackTitle.Equals("EBOOT", StringComparison.OrdinalIgnoreCase))
                fallbackTitle = Path.GetFileName(directory);
            return new(new LibraryGame(rom, null, fallbackTitle, [action]), "Emulated");
        }

        var extensions = EmulatorProfiles.Extensions(profile);
        bool zip = profile.InspectZip && Path.GetExtension(rom).Equals(".zip", StringComparison.OrdinalIgnoreCase);
        bool explicitlySelectedXex = profile.Name == "Xenia" && Path.GetExtension(rom).Equals(".xex", StringComparison.OrdinalIgnoreCase);
        if ((!extensions.Contains(Path.GetExtension(rom)) && !zip) ||
            (!explicitlySelectedXex && !EmulatorProfiles.IsGameFile(profile, rom)))
            throw new InvalidDataException($"This file does not match the {profile.Name} profile. Choose a compatible emulator or use Advanced emulator setup.");
        if (zip && !EmulatorProfiles.ArchiveMatches(rom, extensions, token))
            throw new InvalidDataException("This ZIP does not contain exactly one compatible standalone game.");
        if (IsDescriptor(rom))
        {
            bool invalid = false;
            var game = GroupRomFiles(profile, new(StringComparer.OrdinalIgnoreCase) { rom }, token, () => invalid = true).SingleOrDefault();
            if (invalid || game == null) throw new InvalidDataException("The disc descriptor has missing or unsupported references.");
            return game;
        }
        return CreateRomGame(profile, rom);
    }

    internal static EmulatorScan? PreferredScan(string emulator, string directory)
    {
        // A saved collection includes its descendants. A child-specific profile takes precedence.
        // Always scan the requested folder, never the entire inherited collection.
        var root = Path.TrimEndingDirectorySeparator(Path.GetFullPath(directory));
        var preferred = SavedScans()
            .Where(scan => string.Equals(scan.Emulator, emulator, StringComparison.OrdinalIgnoreCase) &&
                !string.IsNullOrWhiteSpace(scan.RomDirectory) && Path.IsPathFullyQualified(scan.RomDirectory) &&
                EmulatorProfiles.Extensions(scan).Any(ext => ext.Length > 1 && char.IsAsciiLetterOrDigit(ext[1])))
            .Where(scan => Within(scan.RomDirectory, root))
            .OrderByDescending(scan => Path.TrimEndingDirectorySeparator(scan.RomDirectory).Length)
            .FirstOrDefault();
        return preferred == null ? EmulatorProfiles.TryDetect(emulator, directory) : preferred with { RomDirectory = root };
    }

    private static bool Within(string root, string path)
    {
        string relative = Path.GetRelativePath(root, path);
        return !Path.IsPathRooted(relative) && relative != ".." &&
            !relative.StartsWith(".." + Path.DirectorySeparatorChar, StringComparison.Ordinal);
    }

    private static bool SafeReference(string root, string path)
    {
        if (!Within(root, path)) return false;
        var relative = Path.GetRelativePath(root, path);
        var cursor = root;
        foreach (var component in relative.Split(Path.DirectorySeparatorChar))
        {
            cursor = Path.Combine(cursor, component);
            if ((File.GetAttributes(cursor) & FileAttributes.ReparsePoint) != 0) return false;
        }
        return true;
    }

    internal static EmulatorScan ResolveScan(string emulator, string directory) =>
        PreferredScan(emulator, directory) ??
        throw new InvalidOperationException("WinXotic could not identify this emulator. Use Advanced emulator setup to enter its supported formats and launch arguments.");

    internal static IEnumerable<ImportedGame> ScanRoms(EmulatorScan scan, CancellationToken ct) => ScanRoms(scan, ct, null);

    internal static IEnumerable<ImportedGame> ScanRoms(EmulatorScan scan, CancellationToken ct, IProgress<int>? progress,
        Action<int, int, int>? counts = null)
    {
        var extensions = EmulatorProfiles.Extensions(scan);
        int examined = 0, unsupported = 0, failed = 0;
        bool descriptors = extensions.Any(IsDescriptorExtension);
        var indexed = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var directories = new Stack<string>();
        directories.Push(scan.RomDirectory);
        var options = new EnumerationOptions { AttributesToSkip = FileAttributes.ReparsePoint, IgnoreInaccessible = false };
        while (directories.TryPop(out var directory))
        {
            ct.ThrowIfCancellationRequested();
            var grouped = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            foreach (var entry in Enumerate(directory))
            {
                ct.ThrowIfCancellationRequested();
                if (entry.Directory) { directories.Push(entry.Path); continue; }
                examined++;
                string extension = Path.GetExtension(entry.Path);
                bool zip = scan.InspectZip && extension.Equals(".zip", StringComparison.OrdinalIgnoreCase);
                bool supported = (extensions.Contains(extension) || zip) && EmulatorProfiles.IsGameFile(scan, entry.Path);
                if (!supported) unsupported++;
                else if (entry.Length == 0) failed++;
                else if (zip)
                {
                    try
                    {
                        if (!EmulatorProfiles.ArchiveMatches(entry.Path, extensions, ct)) { unsupported++; supported = false; }
                    }
                    catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or InvalidDataException)
                    {
                        failed++;
                        supported = false;
                    }
                }
                if (examined % 64 == 0) Report();
                if (!supported || entry.Length == 0) continue;

                // Descriptor references may cross folders. Index these profiles before publishing tracks.
                if (descriptors) indexed.Add(entry.Path);
                else if (DiscNumber.IsMatch(Path.GetFileNameWithoutExtension(entry.Path))) grouped.Add(entry.Path);
                else yield return CreateRomGame(scan, entry.Path);
            }
            foreach (var game in GroupRomFiles(scan, grouped, ct, ReportUnreadable)) yield return game;
        }
        if (descriptors)
            foreach (var game in GroupRomFiles(scan, indexed, ct, ReportUnreadable)) yield return game;
        Report();

        IEnumerable<(string Path, bool Directory, long Length)> Enumerate(string directory)
        {
            IEnumerator<(string Path, bool Directory, long Length)> entries;
            try
            {
                entries = new FileSystemEnumerable<(string, bool, long)>(directory, static (ref FileSystemEntry entry) =>
                    (entry.ToFullPath(), entry.IsDirectory, entry.Length), options).GetEnumerator();
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                ReportUnreadable();
                yield break;
            }
            using (entries)
            {
                while (true)
                {
                    try { if (!entries.MoveNext()) break; }
                    catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
                    {
                        ReportUnreadable();
                        break;
                    }
                    yield return entries.Current;
                }
            }
        }

        void Report()
        {
            progress?.Report(examined);
            counts?.Invoke(examined, unsupported, failed);
        }

        void ReportUnreadable()
        {
            failed++;
            Report();
        }
    }

    private static bool IsDescriptor(string path) => IsDescriptorExtension(Path.GetExtension(path));

    private static bool IsDescriptorExtension(string extension) =>
        extension.ToLowerInvariant() is ".cue" or ".m3u" or ".gdi" or ".ccd";

    private static IEnumerable<ImportedGame> GroupRomFiles(EmulatorScan scan, HashSet<string> files, CancellationToken ct,
        Action reportUnreadable)
    {
        var invalidDescriptors = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        // A custom playlist-only profile does not enumerate its individual discs.
        bool scansDiscs = EmulatorProfiles.Extensions(scan).Any(ext => !ext.Equals(".m3u", StringComparison.OrdinalIgnoreCase));
        string[] ReadDescriptor(string path)
        {
            try
            {
                if (new FileInfo(path).Length > 1024 * 1024)
                    throw new InvalidDataException("ROM descriptor is too large.");
                return File.ReadAllLines(path);
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or InvalidDataException)
            {
                invalidDescriptors.Add(path);
                reportUnreadable();
                return [];
            }
        }
        var discs = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var cue in files.Where(path => Path.GetExtension(path).Equals(".cue", StringComparison.OrdinalIgnoreCase)))
        {
            var references = new List<string>();
            foreach (var line in ReadDescriptor(cue))
            {
                ct.ThrowIfCancellationRequested();
                if (!Regex.IsMatch(line, @"^\s*FILE\b", RegexOptions.IgnoreCase)) continue;
                var match = Regex.Match(line, @"^\s*FILE\s+(?:""([^""]+)""|([^\s""]+))\s+\S+", RegexOptions.IgnoreCase);
                references.Add(match.Groups[1].Success ? match.Groups[1].Value : match.Groups[2].Value);
            }
            AddReferences(cue, references);
        }
        foreach (var gdi in files.Where(path => Path.GetExtension(path).Equals(".gdi", StringComparison.OrdinalIgnoreCase)))
        {
            ct.ThrowIfCancellationRequested();
            var rows = ReadDescriptor(gdi);
            var references = rows.Skip(1).Select(line => Regex.Match(line, @"^\s*\d+\s+\d+\s+\d+\s+\d+\s+(.+?)\s+\d+\s*$"))
                .Select(match => match.Success ? match.Groups[1].Value.Trim('"') : "").ToArray();
            if (rows.Length == 0 || !int.TryParse(rows[0].Trim(), out int tracks) || tracks != references.Length)
                AddReferences(gdi, []);
            else
                AddReferences(gdi, references);
        }
        foreach (var ccd in files.Where(path => Path.GetExtension(path).Equals(".ccd", StringComparison.OrdinalIgnoreCase)))
        {
            ct.ThrowIfCancellationRequested();
            AddReferences(ccd, [Path.ChangeExtension(ccd, ".img")]);
        }
        foreach (var playlist in files.Where(path => Path.GetExtension(path).Equals(".m3u", StringComparison.OrdinalIgnoreCase)))
        {
            ct.ThrowIfCancellationRequested();
            AddReferences(playlist, ReadDescriptor(playlist).Select(line => line.Trim())
                .Where(line => line.Length > 0 && !line.StartsWith('#')));
        }
        var bootFiles = files.Where(path => !discs.Contains(path) && !invalidDescriptors.Contains(path)).ToArray();
        var numbered = bootFiles.Select(path => (Path: path, Match: DiscNumber.Match(Path.GetFileNameWithoutExtension(path))))
            .Where(item => item.Match.Success)
            .GroupBy(item => Path.Combine(Path.GetDirectoryName(item.Path)!, item.Match.Groups["title"].Value),
                StringComparer.OrdinalIgnoreCase);
        foreach (var group in numbered)
        {
            ct.ThrowIfCancellationRequested();
            var set = group.Select(item => (item.Path, Number: int.Parse(item.Match.Groups["number"].Value)))
                .OrderBy(item => item.Number).ToArray();
            if (set.Length < 2 || set.Where((item, index) => item.Number != index + 1).Any()) continue;
            var platform = EmulatorProfiles.Platform(scan, set[0].Path);
            if (set.Any(item => EmulatorProfiles.Platform(scan, item.Path) != platform)) continue;
            foreach (var item in set) discs.Add(item.Path);
            yield return new(new LibraryGame(set[0].Path, null, Path.GetFileName(group.Key),
                set.Select(item => Launch($"Disc {item.Number}", item.Path)).ToArray()), platform);
        }
        foreach (var path in bootFiles.Where(path => !discs.Contains(path)))
        {
            ct.ThrowIfCancellationRequested();
            yield return CreateRomGame(scan, path);
        }

        LibraryAction Launch(string name, string path) =>
            new(name, LibraryActionKind.Emulator, scan.Emulator, scan.Arguments, scan.WorkingDirectory, path);

        void AddReferences(string descriptor, IEnumerable<string> references)
        {
            if (invalidDescriptors.Contains(descriptor)) return;
            bool playlist = Path.GetExtension(descriptor).Equals(".m3u", StringComparison.OrdinalIgnoreCase);
            var valid = new List<string>();
            bool missing = false;
            bool hasReference = false;
            foreach (string reference in references)
            {
                ct.ThrowIfCancellationRequested();
                try
                {
                    if (string.IsNullOrWhiteSpace(reference)) { missing = true; continue; }
                    string path = Path.GetFullPath(reference, Path.GetDirectoryName(descriptor)!);
                    // Playlists contain boot targets. Track sheets can name raw files
                    // outside the emulator's extension list, but cannot nest descriptors.
                    if ((playlist ? scansDiscs && !files.Contains(path) : IsDescriptor(path)) ||
                        !SafeReference(scan.RomDirectory, path) ||
                        path.Equals(descriptor, StringComparison.OrdinalIgnoreCase) || invalidDescriptors.Contains(path) ||
                        Path.GetExtension(path).Equals(".m3u", StringComparison.OrdinalIgnoreCase) ||
                        !File.Exists(path) || new FileInfo(path).Length == 0)
                        missing = true;
                    else
                    {
                        hasReference = true;
                        if (files.Contains(path)) valid.Add(path);
                    }
                }
                catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or ArgumentException or NotSupportedException)
                {
                    missing = true;
                }
            }
            if (missing || !hasReference)
            {
                invalidDescriptors.Add(descriptor);
                reportUnreadable();
                return;
            }
            discs.UnionWith(valid);
        }
    }

    private static ImportedGame CreateRomGame(EmulatorScan scan, string path)
    {
        string title = Path.GetFileNameWithoutExtension(path);
        if (title.Equals("default", StringComparison.OrdinalIgnoreCase) || title.Equals("EBOOT", StringComparison.OrdinalIgnoreCase))
        {
            string directory = Path.GetDirectoryName(path)!;
            if (scan.Name == "RPCS3")
            {
                directory = Path.GetDirectoryName(directory) ?? directory;
                if (Path.GetFileName(directory).Equals("PS3_GAME", StringComparison.OrdinalIgnoreCase))
                    directory = Path.GetDirectoryName(directory) ?? directory;
            }
            title = Path.GetFileName(directory);
        }
        else if (scan.Name == "Cemu" && Path.GetExtension(path).Equals(".rpx", StringComparison.OrdinalIgnoreCase))
        {
            string codeDirectory = Path.GetDirectoryName(path)!;
            title = Path.GetFileName(Path.GetDirectoryName(codeDirectory) ?? codeDirectory);
        }
        return new(new LibraryGame(path, null, title,
            [new(scan.Name, LibraryActionKind.Emulator, scan.Emulator, scan.Arguments, scan.WorkingDirectory, path)]),
            EmulatorProfiles.Platform(scan, path));
    }

    internal static string? FindSteamRoot() =>
        new[]
        {
            Registry.GetValue(@"HKEY_CURRENT_USER\Software\Valve\Steam", "SteamPath", null) as string,
            Registry.GetValue(@"HKEY_LOCAL_MACHINE\SOFTWARE\WOW6432Node\Valve\Steam", "InstallPath", null) as string,
            Registry.GetValue(@"HKEY_LOCAL_MACHINE\SOFTWARE\Valve\Steam", "InstallPath", null) as string
        }.FirstOrDefault(path => !string.IsNullOrWhiteSpace(path) && Directory.Exists(Path.Combine(path, "steamapps")));

    internal static IEnumerable<ImportedGame> ScanSteam(CancellationToken ct)
    {
        var root = FindSteamRoot();
        if (root is null) yield break;
        var libraries = new HashSet<string>(StringComparer.OrdinalIgnoreCase) { root };
        var appIds = new HashSet<int>();
        string list = Path.Combine(root, "steamapps", "libraryfolders.vdf");
        if (File.Exists(list))
            foreach (Match match in Regex.Matches(File.ReadAllText(list), """" "path"\s*"([^"]+)" """".Trim()))
                libraries.Add(match.Groups[1].Value.Replace(@"\\", @"\"));
        foreach (var directory in libraries.Select(path => Path.Combine(path, "steamapps")).Where(Directory.Exists))
        foreach (var entry in Directory.EnumerateFiles(directory, "appmanifest_*.acf"))
        {
            ct.ThrowIfCancellationRequested();
            string manifest = File.ReadAllText(entry);
            string Field(string key) => Regex.Match(manifest, $"\"{key}\"\\s*\"([^\"]+)\"").Groups[1].Value;
            string name = Field("name");
            if (!int.TryParse(Field("appid"), out int id) || id <= 0 || id == 228980 || name.Length == 0 || !appIds.Add(id)) continue;
            string uri = "steam://rungameid/" + id;
            DateTimeOffset? played = long.TryParse(Field("LastPlayed"), out long timestamp) && timestamp is > 0 and <= 253402300799
                ? DateTimeOffset.FromUnixTimeSeconds(timestamp) : null;
            yield return new(new LibraryGame(uri, null, name, [new("Steam", LibraryActionKind.Storefront, uri)], id), LastPlayed: played);
        }
    }

    internal static IEnumerable<ImportedGame> ReadPlayniteExport(string path, CancellationToken ct)
    {
        using var stream = File.OpenRead(path);
        using var json = JsonDocument.Parse(stream);
        var root = json.RootElement;
        var games = root.ValueKind == JsonValueKind.Array ? root : root.GetProperty("Games");
        foreach (var game in games.EnumerateArray())
        {
            ct.ThrowIfCancellationRequested();
            string name = Value(game, "Name");
            var actions = new List<LibraryAction>();
            if (game.TryGetProperty("GameActions", out var list) && list.ValueKind == JsonValueKind.Array)
            foreach (var item in list.EnumerateArray())
            {
                if (item.TryGetProperty("IsPlayAction", out var play) && play.ValueKind == JsonValueKind.False) continue;
                string target = Value(item, "Path");
                string install = Value(game, "InstallDirectory");
                if (install.Length > 0)
                    target = target.Replace("{InstallDir}", install, StringComparison.OrdinalIgnoreCase);
                string rom = Value(item, "Rom");
                var kind = Path.IsPathFullyQualified(rom) && !string.IsNullOrWhiteSpace(rom) ? LibraryActionKind.Emulator :
                    Uri.TryCreate(target, UriKind.Absolute, out var url) &&
                    url.Scheme is "steam" or "com.epicgames.launcher" or "goggalaxy" or "ms-xbox" ? LibraryActionKind.Storefront :
                    Path.IsPathFullyQualified(target) && Path.GetExtension(target).Equals(".lnk", StringComparison.OrdinalIgnoreCase)
                        ? LibraryActionKind.Shortcut : LibraryActionKind.Executable;
                if (kind is LibraryActionKind.Executable or LibraryActionKind.Emulator && (!Path.IsPathFullyQualified(target) ||
                    !Path.GetExtension(target).Equals(".exe", StringComparison.OrdinalIgnoreCase))) continue;
                string actionName = Value(item, "Name");
                string working = Value(item, "WorkingDir");
                if (install.Length > 0)
                    working = working.Replace("{InstallDir}", install, StringComparison.OrdinalIgnoreCase);
                actions.Add(new(actionName.Length == 0 ? "Play" : actionName, kind, target, Value(item, "Arguments"), working, rom));
            }
            if (actions.Count == 0) continue;
            string platform = Value(game, "Platform");
            var metadata = new LibraryMetadata(Description: Value(game, "Description"), Genres: Value(game, "Genres"),
                Platforms: platform, Developers: Value(game, "Developers"), Publishers: Value(game, "Publishers"),
                Released: Value(game, "ReleaseDate"), Source: "Playnite export");
            string identity = Guid.TryParse(Value(game, "Id"), out var guid) ? $"playnite:{guid:D}" :
                actions[0].Kind == LibraryActionKind.Emulator ? actions[0].Rom : actions[0].Target;
            var artwork = new Dictionary<CosmicArtwork.Kind, string>();
            AddArtwork(CosmicArtwork.Kind.Cover, "CoverImage");
            AddArtwork(CosmicArtwork.Kind.Banner, "BackgroundImage");
            AddArtwork(CosmicArtwork.Kind.Logo, "Logo");
            // Import only within the explicitly selected export tree, never a live Playnite profile.
            string? Video(string field, string filename)
            {
                string value = Value(game, field);
                if (!string.IsNullOrWhiteSpace(value)) return ResolveSidecar(value);
                return guid == Guid.Empty ? null :
                    ResolveSidecar(Path.Combine("ExtraMetadata", "games", guid.ToString("D"), filename));
            }
            yield return new(new LibraryGame(identity, null, name, actions.ToArray()),
                platform.Length == 0 ? "Windows" : platform, metadata, artwork, Video("TrailerFile", "VideoTrailer.mp4"),
                MicroTrailerFile: Video("MicroTrailerFile", "VideoMicrotrailer.mp4"));

            void AddArtwork(CosmicArtwork.Kind kind, string field)
            {
                if (ResolveSidecar(Value(game, field)) is { } file) artwork[kind] = file;
            }
        }

        static string Value(JsonElement item, string key) => item.TryGetProperty(key, out var value) && value.ValueKind == JsonValueKind.String
            ? value.GetString() ?? "" : "";

        string? ResolveSidecar(string value)
        {
            if (string.IsNullOrWhiteSpace(value) || Path.IsPathRooted(value) || value.Contains(':')) return null;
            try
            {
                string directory = Path.GetDirectoryName(Path.GetFullPath(path))!;
                string resolved = Path.GetFullPath(value, directory);
                string relative = Path.GetRelativePath(directory, resolved);
                if (relative == ".." || relative.StartsWith(".." + Path.DirectorySeparatorChar, StringComparison.Ordinal) ||
                    Path.IsPathRooted(relative)) return null;
                string current = directory;
                foreach (string part in relative.Split(Path.DirectorySeparatorChar))
                {
                    current = Path.Combine(current, part);
                    if ((File.GetAttributes(current) & FileAttributes.ReparsePoint) != 0) return null;
                }
                return File.Exists(resolved) ? resolved : null;
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or ArgumentException or NotSupportedException)
            { return null; }
        }
    }
}
