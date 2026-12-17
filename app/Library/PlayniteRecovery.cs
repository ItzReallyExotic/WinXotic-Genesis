using System.Reflection;
using System.Text.RegularExpressions;

namespace GHelper.Library;

internal sealed record PlayniteRecoveryProgress(int Total, int Processed, int Matched, int Recovered, int Reused,
    int Failed, string GameName, string Message);

internal sealed record PlayniteRecoveryReport(IReadOnlyList<string> Roots, IReadOnlyList<string> UnavailableDrives,
    IReadOnlyList<string> Notes, int PlayniteGames, int PlayniteMediaGames, int MatchedGames, int Recovered,
    int Reused, int SkippedExisting, int Failed, IReadOnlyList<string> Failures, int RemainingMissing);

internal static class PlayniteRecovery
{
    internal sealed record Entry(Guid Id, string Name, string GameId, string PluginId, string[] Roms, string Root,
        string FullTrailer, string MicroTrailer);

    internal sealed record ScanResult(IReadOnlyList<string> Roots, IReadOnlyList<string> UnavailableDrives,
        IReadOnlyList<string> Notes, IReadOnlyList<Entry> Entries);

    internal static ScanResult Scan(CancellationToken token)
    {
        var roots = DiscoverRoots(out var unavailable);
        var notes = new List<string>();
        var entries = new Dictionary<Guid, Entry>();
        foreach (string root in roots)
        {
            token.ThrowIfCancellationRequested();
            string dbPath = Path.Combine(root, "library", "games.db");
            string mediaRoot = Path.Combine(root, "ExtraMetadata", "games");
            if (!File.Exists(dbPath)) continue;
            try
            {
                foreach (var entry in ReadGames(root, dbPath, mediaRoot, token))
                {
                    if (!entries.TryGetValue(entry.Id, out var existing))
                    {
                        entries[entry.Id] = entry;
                        continue;
                    }
                    bool existingFull = OfflineTrailer.Available(existing.FullTrailer);
                    bool newFull = OfflineTrailer.Available(entry.FullTrailer);
                    bool existingMicro = OfflineTrailer.Available(existing.MicroTrailer);
                    bool newMicro = OfflineTrailer.Available(entry.MicroTrailer);
                    entries[entry.Id] = existing with
                    {
                        FullTrailer = existingFull ? existing.FullTrailer : newFull ? entry.FullTrailer : existing.FullTrailer,
                        MicroTrailer = existingMicro ? existing.MicroTrailer : newMicro ? entry.MicroTrailer : existing.MicroTrailer,
                        Roms = existing.Roms.Length > 0 ? existing.Roms : entry.Roms
                    };
                }
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or BadImageFormatException or
                FileLoadException or InvalidOperationException or MissingMethodException or TypeLoadException or TargetInvocationException)
            {
                notes.Add($"{root}: {ex.Message}");
            }
        }
        var list = entries.Values.ToList();
        token.ThrowIfCancellationRequested();
        return new ScanResult(roots, unavailable, notes, list);
    }

    private static List<string> DiscoverRoots(out List<string> unavailable)
    {
        unavailable = [];
        var roots = new List<string>();
        void Add(string? path)
        {
            if (string.IsNullOrWhiteSpace(path)) return;
            string full;
            try { full = Path.GetFullPath(path); } catch { return; }
            if (!Directory.Exists(full)) return;
            if (!File.Exists(Path.Combine(full, "library", "games.db")) &&
                !Directory.Exists(Path.Combine(full, "ExtraMetadata", "games"))) return;
            if (!roots.Contains(full, StringComparer.OrdinalIgnoreCase)) roots.Add(full);
        }
        string local = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
        string roaming = Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData);
        string programFiles = Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles);
        Add(Path.Combine(local, "Playnite"));
        Add(Path.Combine(roaming, "Playnite"));
        Add(Path.Combine(programFiles, "Playnite"));
        Add(Path.Combine(local, "Programs", "Playnite"));
        foreach (var drive in DriveInfo.GetDrives())
        {
            try
            {
                if (!drive.IsReady)
                {
                    unavailable.Add(drive.Name.TrimEnd('\\'));
                    continue;
                }
                if (drive.DriveType is not (DriveType.Fixed or DriveType.Removable)) continue;
                Add(Path.Combine(drive.RootDirectory.FullName, "Playnite"));
                Add(Path.Combine(drive.RootDirectory.FullName, "Games", "Playnite"));
                Add(Path.Combine(drive.RootDirectory.FullName, "Portable", "Playnite"));
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { }
        }
        return roots;
    }

    private static string? FindLiteDb(string root)
    {
        var candidates = new List<string>
        {
            Path.Combine(root, "LiteDB.dll"),
            Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Playnite", "LiteDB.dll")
        };
        foreach (var drive in DriveInfo.GetDrives())
        {
            try { if (drive.IsReady) candidates.Add(Path.Combine(drive.RootDirectory.FullName, "Playnite", "LiteDB.dll")); }
            catch (IOException) { }
        }
        return candidates.FirstOrDefault(File.Exists);
    }

    private static List<Entry> ReadGames(string root, string dbPath, string mediaRoot, CancellationToken token)
    {
        string? lite = FindLiteDb(root);
        if (lite == null) throw new IOException("Playnite library found, but LiteDB.dll is not available to read its game database.");
        var assembly = Assembly.LoadFrom(lite);
        var dbType = assembly.GetType("LiteDB.LiteDatabase") ?? throw new IOException("LiteDB assembly could not be loaded.");
        var mapperType = assembly.GetType("LiteDB.BsonMapper");
        var loggerType = assembly.GetType("LiteDB.Logger");
        var ctor = mapperType != null && loggerType != null
            ? dbType.GetConstructor([typeof(string), mapperType, loggerType])
            : null;
        if (ctor == null) throw new IOException("Unsupported Playnite LiteDB version.");
        object? db = null;
        var result = new List<Entry>();
        try
        {
            db = ctor.Invoke([dbPath, null, null]);
            dynamic database = db;
            dynamic collection = database.GetCollection("Game");
            foreach (dynamic doc in collection.FindAll())
            {
                token.ThrowIfCancellationRequested();
                Guid id = Guid.Empty;
                string name = "";
                string gameId = "";
                string pluginId = "";
                var roms = new List<string>();
                try
                {
                    id = doc["_id"].AsGuid;
                    name = doc["Name"].AsString ?? "";
                    if (doc.ContainsKey("GameId")) gameId = doc["GameId"].AsString ?? "";
                    if (doc.ContainsKey("PluginId")) pluginId = doc["PluginId"].AsGuid.ToString();
                    if (doc.ContainsKey("Roms") && doc["Roms"].IsArray)
                    {
                        foreach (dynamic rom in doc["Roms"].AsArray)
                        {
                            if (!rom.IsDocument) continue;
                            dynamic document = rom.AsDocument;
                            if (document.ContainsKey("Path"))
                            {
                                string path = document["Path"].AsString ?? "";
                                if (path.Length > 0) roms.Add(path);
                            }
                        }
                    }
                }
                catch (Exception ex) when (ex is Microsoft.CSharp.RuntimeBinder.RuntimeBinderException or KeyNotFoundException or
                    InvalidCastException) { continue; }
                if (id == Guid.Empty || name.Length == 0) continue;
                string folder = Path.Combine(mediaRoot, id.ToString());
                string full = Path.Combine(folder, "VideoTrailer.mp4");
                string micro = Path.Combine(folder, "VideoMicrotrailer.mp4");
                result.Add(new Entry(id, name, gameId, pluginId, roms.ToArray(), root,
                    OfflineTrailer.Available(full) ? full : "", OfflineTrailer.Available(micro) ? micro : ""));
            }
        }
        finally
        {
            if (db is IDisposable disposable) disposable.Dispose();
        }
        return result;
    }

    private static readonly Regex TagPattern = new(@"\((?:[^()]*)\)|\[(?:[^\[\]]*)\]|\{[^{}]*\}", RegexOptions.Compiled);
    private static readonly Regex ExtensionPattern = new(@"\.(?:zip|7z|iso|cue|bin|chd|nes|sfc|gba|gbc|gb|z64|n64|nsp|xci|nkit|nkit\.iso|rvz|wbfs|wad|cia|3ds|nds|gcm|ciso|m3u|lnk|exe)$",
        RegexOptions.IgnoreCase | RegexOptions.Compiled);
    private static readonly Regex BracketsPattern = new(@"[^a-z0-9]+", RegexOptions.Compiled);

    internal static string NormalizeTitle(string name)
    {
        string value = name ?? "";
        value = ExtensionPattern.Replace(value.Trim(), "");
        value = TagPattern.Replace(value, " ");
        value = value.ToLowerInvariant().Replace("&", " and ").Replace("™", " ").Replace("®", " ").Replace("©", " ");
        value = BracketsPattern.Replace(value, " ").Trim();
        return Regex.Replace(value, @"\s+", " ");
    }

    private static string[] TitleKeys(string name)
    {
        string normalized = NormalizeTitle(name);
        var keys = new HashSet<string>(StringComparer.Ordinal) { normalized };
        if (normalized.Length >= 3)
        {
            string[] tokens = normalized.Split(' ', StringSplitOptions.RemoveEmptyEntries)
                .Where(token => token is not ("the" or "a" or "an" or "of" or "and")).ToArray();
            string core = string.Join(" ", tokens);
            if (core.Length > 0) keys.Add(core);
            string strippedT = Regex.Replace(core, @"([a-z])t\b", "$1");
            if (strippedT.Length > 0) keys.Add(strippedT);
            string strippedTFull = Regex.Replace(normalized, @"([a-z])t\b", "$1");
            if (strippedTFull.Length > 0) keys.Add(strippedTFull);
        }
        return keys.Where(key => key.Length > 0).ToArray();
    }

    private static string RomKey(string path)
    {
        string baseName = path.Replace('\\', '/').Split('/').Last();
        int brace = baseName.LastIndexOf('}');
        if (brace >= 0) baseName = baseName[(brace + 1)..];
        return NormalizeTitle(baseName);
    }

    private static Dictionary<string, PlayniteRecovery.Entry?> BuildTitleIndex(IEnumerable<Entry> entries)
    {
        var map = new Dictionary<string, List<Entry>>(StringComparer.Ordinal);
        var index = new Dictionary<string, Entry?>(StringComparer.Ordinal);
        foreach (var entry in entries)
        {
            if (entry.FullTrailer.Length == 0 && entry.MicroTrailer.Length == 0) continue;
            foreach (string key in TitleKeys(entry.Name))
            {
                if (!map.TryGetValue(key, out var list)) map[key] = list = [];
                if (!list.Any(item => item.Id == entry.Id)) list.Add(entry);
            }
            foreach (string rom in entry.Roms)
            {
                string key = RomKey(rom);
                if (key.Length < 2) continue;
                if (!map.TryGetValue(key, out var list)) map[key] = list = [];
                if (!list.Any(item => item.Id == entry.Id)) list.Add(entry);
            }
        }
        foreach (var pair in map) index[pair.Key] = pair.Value.Count == 1 ? pair.Value[0] : null;
        return index;
    }

    private static Entry? Match(LibraryGame game, Dictionary<string, Entry?> titleIndex, Dictionary<int, Entry> steamIndex)
    {
        if (game.SteamIdentity is int appId && steamIndex.TryGetValue(appId, out var steamEntry)) return steamEntry;
        // Exact ROM file name match first.
        string romKey = RomKey(game.Path);
        if (romKey.Length >= 2 && titleIndex.TryGetValue(romKey, out var romEntry) && romEntry != null) return romEntry;
        foreach (string key in TitleKeys(YouTubeTrailerSearch.GameTitle(game)))
            if (titleIndex.TryGetValue(key, out var entry) && entry != null) return entry;
        foreach (string key in TitleKeys(Path.GetFileNameWithoutExtension(game.Path)))
            if (titleIndex.TryGetValue(key, out var entry) && entry != null) return entry;
        return null;
    }

    internal static async Task<PlayniteRecoveryReport> RecoverAsync(GameLibrary library, IProgress<PlayniteRecoveryProgress>? progress,
        CancellationToken token)
    {
        progress?.Report(new PlayniteRecoveryProgress(0, 0, 0, 0, 0, 0, "", "Scanning Playnite libraries and media folders…"));
        var scan = await Task.Run(() => Scan(token), token).ConfigureAwait(false);
        var mediaEntries = scan.Entries.Where(entry => entry.FullTrailer.Length > 0 || entry.MicroTrailer.Length > 0).ToArray();
        var titleIndex = BuildTitleIndex(mediaEntries);
        var steamIndex = new Dictionary<int, Entry>();
        foreach (var entry in mediaEntries)
            if (int.TryParse(entry.GameId, out int id) && id > 0 && !steamIndex.ContainsKey(id)) steamIndex[id] = entry;
        var games = library.Games().ToArray();
        var matches = new Dictionary<string, Entry>(StringComparer.OrdinalIgnoreCase);
        foreach (var game in games)
            if (Match(game, titleIndex, steamIndex) is { } entry) matches[game.Path] = entry;
        int total = games.Length, processed = 0, recovered = 0, reused = 0, skipped = 0, failed = 0;
        var failures = new List<string>();
        var fullCache = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        var microCache = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        progress?.Report(new PlayniteRecoveryProgress(total, 0, matches.Count, 0, 0, 0, "", 
            $"Found {scan.Entries.Count} Playnite games, {mediaEntries.Length} with media, {matches.Count} matched to WinXotic games."));
        foreach (var game in games)
        {
            token.ThrowIfCancellationRequested();
            processed++;
            var state = library.Get(game.Path);
            var meta = state.Metadata ?? new();
            bool fullValid = OfflineTrailer.Available(meta.LocalVideo);
            bool microValid = OfflineTrailer.Available(meta.LocalMicroVideo);
            if (fullValid && microValid)
            {
                skipped++;
                if (processed % 25 == 0)
                    progress?.Report(new PlayniteRecoveryProgress(total, processed, matches.Count, recovered, reused, failed,
                        game.Name, "Skipping games that already have trailers…"));
                continue;
            }
            if (!matches.TryGetValue(game.Path, out var entry))
            {
                if (processed % 50 == 0)
                    progress?.Report(new PlayniteRecoveryProgress(total, processed, matches.Count, recovered, reused, failed,
                        game.Name, "No confident Playnite match."));
                continue;
            }
            bool changed = false;
            string newKind = string.IsNullOrWhiteSpace(meta.TrailerKind) ? "Playnite recovery" : meta.TrailerKind;
            try
            {
                string fullPath = meta.LocalVideo;
                if (!fullValid && entry.FullTrailer.Length > 0)
                {
                    progress?.Report(new PlayniteRecoveryProgress(total, processed, matches.Count, recovered, reused, failed,
                        game.Name, "Copying Playnite full trailer…"));
                    if (!fullCache.TryGetValue(entry.FullTrailer, out fullPath!))
                    {
                        fullPath = await Task.Run(() => TrailerDownload.ImportLocalAsync(game.Path, entry.FullTrailer, token), token)
                            .ConfigureAwait(false);
                        fullCache[entry.FullTrailer] = fullPath;
                    }
                    else reused++;
                    token.ThrowIfCancellationRequested();
                    lock (TrailerImporter.AssignmentGate)
                    {
                        var latest = library.Get(game.Path);
                        var latestMeta = latest.Metadata ?? new();
                        if (latestMeta.LocalVideo == meta.LocalVideo)
                        {
                            library.AssignTrailer(game.Path, latestMeta, fullPath, false, null);
                            changed = true;
                        }
                    }
                    newKind = "Playnite recovery";
                    meta = library.Get(game.Path).Metadata ?? meta;
                }
                string microPath = meta.LocalMicroVideo;
                if (!OfflineTrailer.Available(microPath))
                {
                    if (entry.MicroTrailer.Length > 0)
                    {
                        progress?.Report(new PlayniteRecoveryProgress(total, processed, matches.Count, recovered, reused, failed,
                            game.Name, "Copying Playnite micro trailer…"));
                        if (!microCache.TryGetValue(entry.MicroTrailer, out microPath!))
                        {
                            microPath = await Task.Run(() => TrailerDownload.CreateMicroTrailerAsync(game.Path,
                                entry.MicroTrailer, false, token), token).ConfigureAwait(false);
                            microCache[entry.MicroTrailer] = microPath;
                        }
                        else reused++;
                    }
                    else if (OfflineTrailer.Available(meta.LocalVideo))
                    {
                        progress?.Report(new PlayniteRecoveryProgress(total, processed, matches.Count, recovered, reused, failed,
                            game.Name, "Generating micro trailer from recovered full trailer…"));
                        if (!microCache.TryGetValue(meta.LocalVideo, out microPath!))
                        {
                            microPath = await Task.Run(() => TrailerDownload.CreateMicroTrailerAsync(game.Path,
                                meta.LocalVideo, true, token), token).ConfigureAwait(false);
                            microCache[meta.LocalVideo] = microPath;
                        }
                        else reused++;
                    }
                    token.ThrowIfCancellationRequested();
                    if (OfflineTrailer.Available(microPath))
                    {
                        lock (TrailerImporter.AssignmentGate)
                        {
                            var latest = library.Get(game.Path);
                            var latestMeta = latest.Metadata ?? new();
                            if (latestMeta.LocalMicroVideo == meta.LocalMicroVideo && latestMeta.LocalVideo == meta.LocalVideo)
                            {
                                library.AssignTrailer(game.Path, latestMeta, microPath, true, null, derivedFromFull: true);
                                changed = true;
                            }
                        }
                    }
                }
                if (changed)
                {
                    var latest = library.Get(game.Path);
                    library.Save(game.Path, latest with
                    {
                        Metadata = (latest.Metadata ?? new()) with { TrailerKind = newKind }
                    });
                    TrailerImporter.ClearAttempt(game.Path);
                    recovered++;
                }
            }
            catch (OperationCanceledException) when (token.IsCancellationRequested) { throw; }
            catch (Exception ex) when (ex is IOException or InvalidDataException or InvalidOperationException or
                UnauthorizedAccessException or System.ComponentModel.Win32Exception)
            {
                failed++;
                failures.Add($"{game.Name}: {ex.Message}");
            }
            if (processed % 5 == 0 || changed)
                progress?.Report(new PlayniteRecoveryProgress(total, processed, matches.Count, recovered, reused, failed,
                    game.Name, changed ? "Recovered " + game.Name : "Recovering trailers…"));
        }
        int remaining = games.Count(game =>
        {
            bool full = OfflineTrailer.Available(library.Get(game.Path).Metadata?.LocalVideo);
            bool micro = OfflineTrailer.Available(library.Get(game.Path).Metadata?.LocalMicroVideo);
            return !(full && micro);
        });
        progress?.Report(new PlayniteRecoveryProgress(total, processed, matches.Count, recovered, reused, failed, "",
            $"Playnite recovery complete: {recovered} recovered, {reused} reused, {failed} failed, {remaining} games still without full trailers."));
        return new PlayniteRecoveryReport(scan.Roots, scan.UnavailableDrives, scan.Notes, scan.Entries.Count, mediaEntries.Length,
            matches.Count, recovered, reused, skipped, failed, failures, remaining);
    }
}
