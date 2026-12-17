using System.Text.Json;

namespace GHelper.Library;

internal sealed record LibraryGame(string Path, int? Profile, string? Title, LibraryAction[]? Actions = null, int? SteamAppId = null, string? RecompVersion = null, string? StoreIdentity = null)
{
    public string Name
    {
        get
        {
            if (!string.IsNullOrWhiteSpace(Title)) return Title;
            if (SteamIdentity is int id) return $"Steam App {id}";
            string value = Path ?? "";
            if (Uri.TryCreate(value, UriKind.Absolute, out var uri) && !uri.IsFile)
                value = uri.AbsolutePath.TrimEnd('/');
            var name = System.IO.Path.GetFileNameWithoutExtension(System.IO.Path.TrimEndingDirectorySeparator(value));
            return string.IsNullOrWhiteSpace(name) ? "Untitled game" : name;
        }
    }
    internal string MetadataIdentity => SteamIdentity is int id ? $"steam://rungameid/{id}" : Path;
    internal int? SteamIdentity
    {
        get
        {
            if (SteamAppId is > 0) return SteamAppId;
            if (!Uri.TryCreate(Path, UriKind.Absolute, out var uri) || uri.Scheme != "steam" ||
                uri.Host is not ("run" or "rungameid")) return null;
            return int.TryParse(uri.AbsolutePath.Trim('/'), out int id) && id > 0 ? id : null;
        }
    }

    internal string ImportIdentity
    {
        get
        {
            if (SteamIdentity is int id) return $"steam://rungameid/{id}";
            if (!string.IsNullOrWhiteSpace(StoreIdentity)) return StoreIdentity;
            if (System.IO.Path.IsPathFullyQualified(Path))
            {
                try { return System.IO.Path.TrimEndingDirectorySeparator(System.IO.Path.GetFullPath(Path)); }
                catch (Exception ex) when (ex is ArgumentException or NotSupportedException or PathTooLongException) { }
            }
            return Path;
        }
    }
}

internal sealed record LibraryGameState(bool Favorite = false, string Platform = "Windows",
    DateTimeOffset? LastPlayed = null, long PlayedSeconds = 0, LibraryMetadata? Metadata = null)
{
    public string[] Collections { get; init; } = [];
    public DateTimeOffset? LastEnrichmentCheck { get; init; }
    public string? EnrichmentResult { get; init; }
}

internal sealed class GameLibrary
{
    private const string LegacyKey = "cosmic_games";
    private const string StateKey = "phase4_library_state";
    private const string CatalogKey = "phase4_library_catalog";
    internal static readonly object CatalogGate = new();
    private static readonly object CacheGate = new();
    private static readonly object StateGate = new();
    private static Dictionary<string, LibraryGameState> state = new(StringComparer.OrdinalIgnoreCase);
    private static string? cachedState;
    private static string? cachedCatalog;
    private static string? cachedLegacy;
    private static LibraryGame[] games = [];
    private static LibraryGame[] catalogGames = [];

    private static void RefreshState()
    {
        string current = AppConfig.GetString(StateKey, "{}");
        if (current == cachedState) return;
        var loaded = JsonSerializer.Deserialize<Dictionary<string, LibraryGameState>>(current);
        state.Clear();
        foreach (var (path, item) in loaded ?? []) state[path] = item;
        cachedState = current;
    }
    private static List<LibraryGame> Deserialize(string value) =>
        JsonSerializer.Deserialize<List<LibraryGame>>(value) ?? [];

    private static List<LibraryGame> Read(string key) => Deserialize(AppConfig.GetString(key, "[]"));

    internal IReadOnlyList<LibraryGame> Games()
    {
        lock (CacheGate)
        {
            string catalog = AppConfig.GetString(CatalogKey, "[]");
            string legacy = AppConfig.GetString(LegacyKey, "[]");
            if (catalog == cachedCatalog && legacy == cachedLegacy) return games;
            if (catalog != cachedCatalog) catalogGames = Deserialize(catalog).ToArray();
            games = catalogGames.Concat(Deserialize(legacy)).Where(game => !string.IsNullOrWhiteSpace(game?.Path))
                .GroupBy(game => game.ImportIdentity, StringComparer.OrdinalIgnoreCase)
                .Select(group =>
                {
                    var primary = group.First();
                    if (!string.IsNullOrWhiteSpace(primary.Title)) return primary;
                    // Reuse a known label without changing the canonical launch action, profile or identity.
                    var titled = group.FirstOrDefault(entry => !string.IsNullOrWhiteSpace(entry.Title));
                    return titled == null ? primary : primary with { Title = titled.Title };
                }).ToArray();
            cachedCatalog = catalog;
            cachedLegacy = legacy;
            return games;
        }
    }

    internal LibraryGameState Get(string path)
    {
        lock (StateGate)
        {
            RefreshState();
            return state.GetValueOrDefault(path) ?? new();
        }
    }

    // One locked snapshot for callers that read state for every game in the library.
    internal IReadOnlyDictionary<string, LibraryGameState> States()
    {
        lock (StateGate)
        {
            RefreshState();
            return new Dictionary<string, LibraryGameState>(state, StringComparer.OrdinalIgnoreCase);
        }
    }

    internal sealed record TrailerPaths(string Full, string Micro, string PriorFull, string PriorMicro)
    {
        internal string[] Files => [Full, Micro, PriorFull, PriorMicro];
        internal static TrailerPaths From(LibraryMetadata m) => new(m.LocalVideo, m.LocalMicroVideo, m.PreviousFull, m.PreviousMicro);
    }

    internal sealed record Relocation(string Game, TrailerPaths Before, TrailerPaths After);
    private const string RelocationKey = "phase4_trailer_relocation";

    internal Dictionary<string, TrailerPaths> AssignedPaths()
    {
        lock (StateGate)
        {
            RefreshState();
            return state.Where(p => p.Value?.Metadata != null).ToDictionary(p => p.Key,
                p => TrailerPaths.From(p.Value.Metadata!), StringComparer.OrdinalIgnoreCase);
        }
    }

    internal Relocation[] LastRelocation()
    {
        try
        {
            var moves = JsonSerializer.Deserialize<Relocation[]>(AppConfig.GetString(RelocationKey, "[]") ?? "null");
            if (moves == null || moves.Any(m => m?.Before == null || m.After == null || string.IsNullOrWhiteSpace(m.Game)))
                throw new JsonException();
            return moves;
        }
        catch (JsonException ex)
        {
            throw new IOException("The trailer migration record is damaged. Restore settings before cleanup or undo.", ex);
        }
    }

    internal void SwitchPaths(Relocation[] changes, bool undo, CancellationToken token)
    {
        if (changes.Length == 0) return;
        lock (CatalogGate)
        lock (StateGate)
        {
            RefreshState();
            var previous = LastRelocation();
            if (undo && !previous.SequenceEqual(changes))
                throw new IOException("The migration record changed. Review storage again.");
            var updated = new Dictionary<string, LibraryGameState>(state, StringComparer.OrdinalIgnoreCase);
            foreach (var move in changes)
            {
                var expected = undo ? move.After : move.Before;
                var next = undo ? move.Before : move.After;
                if (!updated.TryGetValue(move.Game, out var item) || item.Metadata is not { } metadata ||
                    TrailerPaths.From(metadata) != expected)
                    throw new IOException("An assignment changed during migration. Review storage again.");
                updated[move.Game] = item with { Metadata = metadata with
                {
                    LocalVideo = next.Full, LocalMicroVideo = next.Micro, PreviousFull = next.PriorFull,
                    PreviousMicro = next.PriorMicro
                }};
            }
            token.ThrowIfCancellationRequested();
            var json = JsonSerializer.Serialize(updated);
            AppConfig.CommitStrings(new Dictionary<string,string>
            {
                [StateKey] = json, [RelocationKey] = undo ? "[]" : JsonSerializer.Serialize(changes)
            });
            state = updated;
            cachedState = json;
        }
    }

    // Catalog visibility can change independently of persisted assignments.
    internal HashSet<string> RetainedTrailers()
    {
        lock (StateGate)
        {
            RefreshState();
            var files = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            foreach (var item in state.Values)
            {
                if (item?.Metadata is not { } data) continue;
                foreach (string? path in new[] { data.LocalVideo, data.LocalMicroVideo, data.PreviousFull, data.PreviousMicro })
                    if (!string.IsNullOrWhiteSpace(path)) files.Add(Path.GetFullPath(path));
            }
            foreach (var move in LastRelocation())
                foreach (var path in move.Before.Files)
                    if (!string.IsNullOrWhiteSpace(path)) files.Add(Path.GetFullPath(path));
            return files;
        }
    }

    internal void Save(string path, LibraryGameState item)
    {
        lock (CatalogGate)
        {
            lock (StateGate)
            {
                RefreshState();
                state[path] = item;
                cachedState = JsonSerializer.Serialize(state);
                AppConfig.Set(StateKey, cachedState);
            }
        }
    }

    // Compare only the slot being changed. A concurrent edit to the other slot must survive.
    internal void AssignTrailer(string game, LibraryMetadata? expected, string file, bool micro,
        Uri? source = null, bool derivedFromFull = false, bool restore = false,
        Dictionary<string,string>? queueCheckpoint = null, TrailerPermission? savedPermission = null)
    {
        lock (CatalogGate)
        lock (StateGate)
        {
            if (file.Length != 0 && !OfflineTrailer.Available(file))
                throw new IOException("The validated local trailer is no longer available.");
            if (!Games().Any(g => g.Path.Equals(game, StringComparison.OrdinalIgnoreCase)))
                throw new InvalidOperationException("Game removed before trailer assignment.");
            var current = Get(game);
            var data = current.Metadata ?? new();
            expected ??= new();
            if ((micro && data.LocalMicroVideo != expected.LocalMicroVideo) ||
                ((!micro || derivedFromFull) && data.LocalVideo != expected.LocalVideo))
                throw new InvalidOperationException("Trailer changed while processing. Newer assignment kept.");
            if (savedPermission != null && (data.Permission != savedPermission || !data.AuthorizedTrailer ||
                data.Trailer != expected.Trailer || source == null || !TrailerPermission.Allows(savedPermission,source,micro)))
                throw new UnauthorizedAccessException("Saved trailer permission changed. Review the source before retrying.");
            var hash = source == null ? "" : OfflineTrailer.Fingerprint(source);
            if (restore)
            {
                if (file.Length == 0 || file != (micro ? data.PreviousMicro : data.PreviousFull))
                    throw new InvalidOperationException("The previous trailer is no longer available.");
                hash = micro ? data.PreviousMicroHash : data.PreviousFullHash;
            }
            if (file == (micro ? data.LocalMicroVideo : data.LocalVideo))
            {
                if (queueCheckpoint != null) AppConfig.CommitStrings(queueCheckpoint);
                return;
            }
            var updated = micro ? data with { LocalMicroVideo = file, MicroSourceHash = hash,
                PreviousMicro = data.LocalMicroVideo, PreviousMicroHash = data.MicroSourceHash }
                : data with { LocalVideo = file, FullSourceHash = hash,
                    PreviousFull = data.LocalVideo, PreviousFullHash = data.FullSourceHash };
            var changes = new Dictionary<string, LibraryGameState>(state, StringComparer.OrdinalIgnoreCase)
            {
                [game] = current with { Metadata = updated }
            };
            var json = JsonSerializer.Serialize(changes);
            // A restarted queue must never see a committed manual assignment as still pending.
            var checkpoint = queueCheckpoint ?? new Dictionary<string,string>();
            checkpoint[StateKey] = json;
            AppConfig.CommitStrings(checkpoint);
            state = changes;
            cachedState = json;
        }
    }

    internal void MarkPlayed(string path, TimeSpan elapsed)
    {
        lock (CatalogGate)
        {
            var previous = Get(path);
            Save(path, previous with { LastPlayed = DateTimeOffset.Now,
                PlayedSeconds = previous.PlayedSeconds + Math.Max(0, (long)elapsed.TotalSeconds) });
        }
    }
    internal void Add(string path)
    {
        Import([new LibraryGame(path, null, null)]);
    }

    internal IReadOnlyList<LibraryGame> Import(IEnumerable<LibraryGame> incoming)
    {
        lock (CatalogGate)
        {
            var existing = Games();
            var known = existing.Select(game => game.ImportIdentity).ToHashSet(StringComparer.OrdinalIgnoreCase);
            var paths = existing.Select(game => game.Path).ToHashSet(StringComparer.OrdinalIgnoreCase);
            var imported = incoming.Where(game => !string.IsNullOrWhiteSpace(game.Path) && !known.Contains(game.ImportIdentity) && paths.Add(game.Path) && known.Add(game.ImportIdentity)).ToArray();
            if (imported.Length > 0)
                AppConfig.Set(CatalogKey, JsonSerializer.Serialize(Read(CatalogKey).Concat(imported)));
            return imported;
        }
    }

    internal IReadOnlyList<LibraryGame> CommitRomBatch(IReadOnlyList<ImportedGame> incoming, EmulatorScan? scan)
    {
        lock (CatalogGate)
        {
            string legacyAtStart = AppConfig.GetString(LegacyKey, "[]");
            var existing = Games();
            var known = existing.Select(game => game.ImportIdentity).ToHashSet(StringComparer.OrdinalIgnoreCase);
            var paths = existing.Select(game => game.Path).ToHashSet(StringComparer.OrdinalIgnoreCase);
            var added = incoming.Where(item => paths.Add(item.Game.Path) && known.Add(item.Game.ImportIdentity)).ToArray();
            if (added.Length == 0 && scan == null) return [];

            Dictionary<string, LibraryGameState> nextState;
            lock (StateGate)
            {
                RefreshState();
                nextState = new(state, StringComparer.OrdinalIgnoreCase);
            }
            foreach (var item in added)
            {
                var previous = nextState.GetValueOrDefault(item.Game.Path) ?? new();
                nextState[item.Game.Path] = previous with { Platform = item.Platform, Metadata = item.Metadata ?? previous.Metadata };
            }
            var changes = new Dictionary<string, string>();
            var nextCatalog = catalogGames;
            if (added.Length > 0)
            {
                nextCatalog = [.. catalogGames, .. added.Select(item => item.Game)];
                changes[CatalogKey] = JsonSerializer.Serialize(nextCatalog);
                changes[StateKey] = JsonSerializer.Serialize(nextState);
            }
            if (scan != null) changes[LibraryImport.ScanKey] = LibraryImport.MergeScan(scan);
            AppConfig.CommitStrings(changes);
            if (added.Length > 0)
            {
                lock (StateGate)
                {
                    state = nextState;
                    cachedState = changes[StateKey];
                }
                lock (CacheGate)
                {
                    catalogGames = nextCatalog;
                    games = [.. existing, .. added.Select(item => item.Game)];
                    cachedCatalog = changes[CatalogKey];
                    cachedLegacy = legacyAtStart;
                }
            }
            return added.Select(item => item.Game).ToArray();
        }
    }

    internal void UpdateTitle(string path, string title)
    {
        lock (CatalogGate)
        {
            if (Games().FirstOrDefault(game => game.Path.Equals(path, StringComparison.OrdinalIgnoreCase)) is { } game)
                Update(game with { Title = title });
        }
    }

    internal void RemoveFromCatalog(string path)
    {
        lock (CatalogGate)
        {
            AppConfig.CommitStrings(new Dictionary<string, string>
            {
                [CatalogKey] = JsonSerializer.Serialize(Read(CatalogKey).Where(Keep)),
                [LegacyKey] = JsonSerializer.Serialize(Read(LegacyKey).Where(Keep))
            });
        }
        bool Keep(LibraryGame game) => !string.Equals(game.Path, path, StringComparison.OrdinalIgnoreCase);
    }

    internal void Update(LibraryGame game)
    {
        lock (CatalogGate)
        {
            var list = Read(CatalogKey).Where(item => !item.Path.Equals(game.Path, StringComparison.OrdinalIgnoreCase)).Append(game);
            AppConfig.Set(CatalogKey, JsonSerializer.Serialize(list));
        }
    }
}
