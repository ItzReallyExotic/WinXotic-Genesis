using System.Globalization;
using System.Text.Json;
using System.Text.RegularExpressions;

namespace GHelper.Library;

internal enum TrailerImportOutcome
{
    Imported,
    Found,
    AlreadyPresent,
    NoMatch,
    Ambiguous,
    NoSteamRelease,
    NoPermission,
    Failed,
    Canceled
}

internal sealed record TrailerMediaEvidence(string Path, long Bytes, double Duration, string VideoCodec, string AudioCodec,
    int Width, int Height)
{
    internal bool HasAudio => AudioCodec.Length > 0;
}

internal sealed record TrailerImportResult(TrailerImportOutcome Outcome, string Message, string Source = "",
    TrailerMediaEvidence? Full = null, TrailerMediaEvidence? Micro = null,
    IReadOnlyList<YouTubeTrailerSearch.Candidate>? Candidates = null)
{
    internal bool Success => Outcome is TrailerImportOutcome.Imported or TrailerImportOutcome.AlreadyPresent;
}

internal sealed record LibraryCoverageEntry(string Name, string Path, string Platform, string Category, string Reason);

internal sealed record LibraryCoverageReport(int Total, int Existing, int Recovered, int Steam, int YouTube,
    int Missing, int Ambiguous, int Failed, int NoSource, IReadOnlyList<LibraryCoverageEntry> Unresolved);

internal sealed record TrailerBatchProgress(int Total, int Processed, int Imported, int Failed, int Skipped,
    string GameName, string Message);

internal sealed record YouTubeDiscovery(TrailerImportOutcome Outcome, string Message,
    YouTubeTrailerSearch.Ranked? Best, IReadOnlyList<YouTubeTrailerSearch.Candidate>? Candidates);

internal static class TrailerImporter
{
    private const string AttemptsKey = "cosmic_trailer_last_attempts";
    private const long MinimumFreeBytes = 512L * 1024 * 1024;
    internal static readonly object AssignmentGate = new();
    private static readonly object AttemptsGate = new();

    internal static async Task EnsureToolsAsync(CancellationToken token)
    {
        bool missing = MediaDependencies.Find("ffmpeg.exe") == null || MediaDependencies.Find("ffprobe.exe") == null ||
            MediaDependencies.Find("yt-dlp.exe") == null || MediaDependencies.Find("deno.exe") == null;
        if (missing)
            await Task.Run(() => MediaDependencies.UpdateAsync(false, false, token), token).ConfigureAwait(false);
        await MediaDependencies.RequireAsync("FFmpeg", token).ConfigureAwait(false);
        await MediaDependencies.RequireAsync("yt-dlp", token).ConfigureAwait(false);
        await MediaDependencies.RequireAsync("Deno", token).ConfigureAwait(false);
    }

    private static Dictionary<string, string> ReadAttempts()
    {
        try
        {
            return JsonSerializer.Deserialize<Dictionary<string, string>>(AppConfig.GetString(AttemptsKey, "{}")) ?? [];
        }
        catch (JsonException) { return []; }
    }

    private static void RecordAttempt(string path, string outcome, string reason)
    {
        lock (AttemptsGate)
        {
            var map = ReadAttempts();
            map[path] = outcome + ": " + reason;
            try { AppConfig.Set(AttemptsKey, JsonSerializer.Serialize(map)); }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or InvalidDataException) { }
        }
    }

    internal static void ClearAttempt(string path)
    {
        lock (AttemptsGate)
        {
            var map = ReadAttempts();
            if (!map.Remove(path)) return;
            try { AppConfig.Set(AttemptsKey, JsonSerializer.Serialize(map)); }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or InvalidDataException) { }
        }
    }

    internal static TrailerMediaEvidence? Probe(string path)
    {
        if (!OfflineTrailer.Available(path)) return null;
        try
        {
            var tools = MediaDependencies.RequireAsync("FFmpeg", CancellationToken.None).GetAwaiter().GetResult();
            string json = TrailerDownload.RunToolAsync(tools[1], ["-v", "error", "-protocol_whitelist", "file",
                "-show_entries", "stream=codec_type,codec_name,width,height:format=duration,size", "-of", "json", path],
                CancellationToken.None).GetAwaiter().GetResult();
            using var doc = JsonDocument.Parse(json);
            var root = doc.RootElement;
            var streams = root.GetProperty("streams").EnumerateArray().ToArray();
            var video = streams.FirstOrDefault(s => s.TryGetProperty("codec_type", out var t) && t.GetString() == "video");
            if (video.ValueKind == JsonValueKind.Undefined) return null;
            var audio = streams.FirstOrDefault(s => s.TryGetProperty("codec_type", out var t) && t.GetString() == "audio");
            string videoCodec = video.TryGetProperty("codec_name", out var vc) ? vc.GetString() ?? "" : "";
            string audioCodec = audio.ValueKind != JsonValueKind.Undefined && audio.TryGetProperty("codec_name", out var ac)
                ? ac.GetString() ?? "" : "";
            int width = video.TryGetProperty("width", out var w) && w.TryGetInt32(out int wi) ? wi : 0;
            int height = video.TryGetProperty("height", out var h) && h.TryGetInt32(out int hi) ? hi : 0;
            double duration = 0;
            if (root.TryGetProperty("format", out var format) && format.TryGetProperty("duration", out var d) &&
                double.TryParse(d.GetString(), NumberStyles.Float, CultureInfo.InvariantCulture, out double parsed))
                duration = parsed;
            long bytes = new FileInfo(path).Length;
            if (videoCodec.Length == 0) return null;
            return new TrailerMediaEvidence(path, bytes, duration, videoCodec, audioCodec, width, height);
        }
        catch (Exception ex) when (ex is IOException or InvalidDataException or JsonException or KeyNotFoundException or
            System.ComponentModel.Win32Exception or InvalidOperationException)
        {
            Logger.WriteLine("Trailer probe failed: " + ex.GetType().Name);
            return null;
        }
    }

    internal static async Task<TrailerImportResult> ImportLocalAsync(GameLibrary library, LibraryGame game, string localPath,
        bool replace, IProgress<string>? progress, CancellationToken token)
    {
        try
        {
            var existing = library.Get(game.Path).Metadata;
            if (!replace && OfflineTrailer.Available(existing?.LocalVideo))
                return new(TrailerImportOutcome.AlreadyPresent, "A local full trailer already exists. Use Replace Trailer to change it.");
            progress?.Report("Validating local video…");
            string target = await Task.Run(() => TrailerDownload.ImportLocalAsync(game.Path, localPath, token), token);
            token.ThrowIfCancellationRequested();
            return await CommitAsync(library, game, target, "", null, "Local trailer", replace, progress, token,
                microSource: null, generateMicro: true).ConfigureAwait(false);
        }
        catch (OperationCanceledException) when (token.IsCancellationRequested)
        {
            return new(TrailerImportOutcome.Canceled, "Trailer import canceled.");
        }
        catch (Exception ex) when (ex is IOException or InvalidDataException or HttpRequestException or InvalidOperationException or
            UnauthorizedAccessException or System.ComponentModel.Win32Exception or JsonException)
        {
            RecordAttempt(game.Path, "Failed", ex.Message);
            return new(TrailerImportOutcome.Failed, ex.Message);
        }
    }

    internal static async Task<TrailerImportResult> ImportSteamAsync(GameLibrary library, LibraryGame game, bool replace,
        IProgress<string>? progress, CancellationToken token)
    {
        try
        {
            var metadata = library.Get(game.Path).Metadata;
            if (!replace && OfflineTrailer.Available(metadata?.LocalVideo) && OfflineTrailer.Available(metadata?.LocalMicroVideo))
                return new(TrailerImportOutcome.AlreadyPresent, "A local trailer already exists. Use Replace Trailer to change it.");
            progress?.Report("Checking Steam for an official trailer…");
            var choices = await LibraryMetadataProviders.FindSteamTrailersAsync(game, token).ConfigureAwait(false);
            var usable = choices.Where(item => TrailerDownload.IsSteamVideo(item.Source)).ToArray();
            if (usable.Length == 0)
            {
                const string message = "No Steam release or official Steam trailer was found for this game. Try Import YouTube Trailer.";
                RecordAttempt(game.Path, "No suitable source", message);
                return new(TrailerImportOutcome.NoSteamRelease, message);
            }
            var chosen = ChooseSteam(usable);
            progress?.Report("Downloading Steam trailer…");
            var reporter = new Progress<int>(percent => progress?.Report($"Downloading Steam trailer… {percent}%"));
            string full = await Task.Run(() => TrailerDownload.CacheAsync(game.Path, chosen.Source, token, reporter, null, false), token)
                .ConfigureAwait(false);
            token.ThrowIfCancellationRequested();
            var result = await CommitAsync(library, game, full, "", chosen.Source, "Steam trailer", replace, progress, token,
                microSource: null, generateMicro: true).ConfigureAwait(false);
            if (result.Success) ClearAttempt(game.Path);
            return result;
        }
        catch (OperationCanceledException) when (token.IsCancellationRequested)
        {
            return new(TrailerImportOutcome.Canceled, "Steam trailer import canceled.");
        }
        catch (Exception ex) when (ex is IOException or InvalidDataException or HttpRequestException or InvalidOperationException or
            UnauthorizedAccessException or System.ComponentModel.Win32Exception or JsonException or TaskCanceledException)
        {
            string message = "Steam trailer import failed: " + ex.Message;
            RecordAttempt(game.Path, "Failed", message);
            return new(TrailerImportOutcome.Failed, message);
        }
    }

    private static LibraryMetadataProviders.SteamTrailer ChooseSteam(LibraryMetadataProviders.SteamTrailer[] choices)
    {
        static int Rank(LibraryMetadataProviders.SteamTrailer item)
        {
            string name = item.Name.ToLowerInvariant();
            int score = 0;
            if (name.Contains("official") && name.Contains("trailer")) score += 5;
            else if (name.Contains("launch trailer") || name.Contains("announcement trailer") || name.Contains("reveal trailer")) score += 4;
            else if (name.Contains("trailer")) score += 3;
            if (name.Contains("gameplay")) score -= 1;
            if (name.Contains("accolades") || name.Contains("dev diary") || name.Contains("behind")) score -= 2;
            return score;
        }
        return choices.OrderByDescending(Rank).First();
    }

    internal static async Task<YouTubeDiscovery> DiscoverYouTubeAsync(GameLibrary library, LibraryGame game, bool replace,
        IProgress<string>? progress, CancellationToken token)
    {
        var state = library.Get(game.Path);
        var metadata = state.Metadata;
        if (!replace && OfflineTrailer.Available(metadata?.LocalVideo) && OfflineTrailer.Available(metadata?.LocalMicroVideo))
            return new(TrailerImportOutcome.AlreadyPresent,
                "A local trailer already exists. Use Replace Trailer to change it.", null, null);
        try
        {
            progress?.Report("Preparing trailer tools…");
            await EnsureToolsAsync(token).ConfigureAwait(false);
            progress?.Report("Searching YouTube for an official trailer…");
            var queries = new[] { YouTubeTrailerSearch.Query(game, state), YouTubeTrailerSearch.SimpleQuery(game) };
            var seen = new HashSet<string>(StringComparer.Ordinal);
            var merged = new List<YouTubeTrailerSearch.Candidate>();
            YouTubeTrailerSearch.Decision? decision = null;
            Exception? lastError = null;
            foreach (string query in queries)
            {
                if (string.IsNullOrWhiteSpace(query)) continue;
                try
                {
                    var candidates = await YouTubeTrailerSearch.FindAsync(query, token).ConfigureAwait(false);
                    foreach (var candidate in candidates)
                        if (seen.Add(candidate.VideoId)) merged.Add(candidate);
                    decision = YouTubeTrailerSearch.Decide(game, state, merged, false);
                    if (decision.Best != null) break;
                }
                catch (OperationCanceledException) when (token.IsCancellationRequested) { throw; }
                catch (Exception ex) when (ex is IOException or InvalidDataException or HttpRequestException or JsonException or
                    System.ComponentModel.Win32Exception or TaskCanceledException)
                {
                    lastError = ex;
                }
            }
            if (decision == null)
            {
                string reason = "YouTube search could not complete" + (lastError != null ? ": " + lastError.Message : ".");
                RecordAttempt(game.Path, "Failed", reason);
                return new(TrailerImportOutcome.Failed, reason, null, null);
            }
            if (decision.Best == null)
            {
                if (decision.Ranked.Length == 0)
                {
                    string reason = "No suitable YouTube trailer matched this game's title. Use Search YouTube trailers to choose manually, or import a local video.";
                    RecordAttempt(game.Path, "No suitable source", reason);
                    return new(TrailerImportOutcome.NoMatch, reason, null, null);
                }
                var ranked = decision.Ranked.Take(8).Select(item => item.Candidate).ToArray();
                string reason2 = "Several YouTube results were ambiguous. Choose the correct trailer.";
                RecordAttempt(game.Path, "Ambiguous", reason2);
                return new(TrailerImportOutcome.Ambiguous, reason2, null, ranked);
            }
            return new(TrailerImportOutcome.Found, $"Matched: {decision.Best.Candidate.Title} · {decision.Best.Candidate.Channel}",
                decision.Best, null);
        }
        catch (OperationCanceledException) when (token.IsCancellationRequested)
        {
            return new(TrailerImportOutcome.Canceled, "YouTube trailer import canceled.", null, null);
        }
        catch (Exception ex) when (ex is IOException or InvalidDataException or HttpRequestException or InvalidOperationException or
            UnauthorizedAccessException or System.ComponentModel.Win32Exception or JsonException or TaskCanceledException)
        {
            string message = "YouTube trailer import failed: " + ex.Message;
            RecordAttempt(game.Path, "Failed", message);
            return new(TrailerImportOutcome.Failed, message, null, null);
        }
    }

    internal static async Task<TrailerImportResult> ImportYouTubeAsync(GameLibrary library, LibraryGame game, bool replace,
        Func<Uri, Task<bool>>? authorizeDownload, IProgress<string>? progress, CancellationToken token)
    {
        var discovery = await DiscoverYouTubeAsync(library, game, replace, progress, token).ConfigureAwait(false);
        if (discovery.Outcome == TrailerImportOutcome.Canceled) return new(TrailerImportOutcome.Canceled, discovery.Message);
        if (discovery.Outcome == TrailerImportOutcome.AlreadyPresent) return new(TrailerImportOutcome.AlreadyPresent, discovery.Message);
        if (discovery.Outcome == TrailerImportOutcome.Failed || discovery.Outcome == TrailerImportOutcome.NoMatch)
            return new(discovery.Outcome, discovery.Message);
        if (discovery.Outcome == TrailerImportOutcome.Ambiguous)
            return new(TrailerImportOutcome.Ambiguous, discovery.Message, Candidates: discovery.Candidates);
        try
        {
            return await ImportYouTubeCandidateCoreAsync(library, game, discovery.Best!, replace, authorizeDownload, progress, token)
                .ConfigureAwait(false);
        }
        catch (OperationCanceledException) when (token.IsCancellationRequested)
        {
            return new(TrailerImportOutcome.Canceled, "YouTube trailer import canceled.");
        }
        catch (Exception ex) when (ex is IOException or InvalidDataException or HttpRequestException or InvalidOperationException or
            UnauthorizedAccessException or System.ComponentModel.Win32Exception or JsonException or TaskCanceledException)
        {
            string message = "YouTube trailer import failed: " + ex.Message;
            RecordAttempt(game.Path, "Failed", message);
            return new(TrailerImportOutcome.Failed, message);
        }
    }

    internal static async Task<TrailerImportResult> ImportYouTubeCandidateAsync(GameLibrary library, LibraryGame game,
        YouTubeTrailerSearch.Candidate candidate, bool replace, Func<Uri, Task<bool>>? authorizeDownload,
        IProgress<string>? progress, CancellationToken token)
    {
        try
        {
            await EnsureToolsAsync(token).ConfigureAwait(false);
            return await ImportYouTubeCandidateCoreAsync(library, game, new YouTubeTrailerSearch.Ranked(candidate, 0, "selected"),
                replace, authorizeDownload, progress, token).ConfigureAwait(false);
        }
        catch (OperationCanceledException) when (token.IsCancellationRequested)
        {
            return new(TrailerImportOutcome.Canceled, "YouTube trailer import canceled.");
        }
        catch (Exception ex) when (ex is IOException or InvalidDataException or HttpRequestException or InvalidOperationException or
            UnauthorizedAccessException or System.ComponentModel.Win32Exception or JsonException or TaskCanceledException)
        {
            string message = "YouTube trailer import failed: " + ex.Message;
            RecordAttempt(game.Path, "Failed", message);
            return new(TrailerImportOutcome.Failed, message);
        }
    }

    private static async Task<TrailerImportResult> ImportYouTubeCandidateCoreAsync(GameLibrary library, LibraryGame game,
        YouTubeTrailerSearch.Ranked ranked, bool replace, Func<Uri, Task<bool>>? authorizeDownload,
        IProgress<string>? progress, CancellationToken token)
    {
        var uri = ranked.Candidate.WatchUri;
        progress?.Report($"Matched: {ranked.Candidate.Title} · {ranked.Candidate.Channel}");
        if (authorizeDownload == null || !await authorizeDownload(uri).ConfigureAwait(false))
        {
            const string message = "YouTube download was not authorized. Confirm permission to download this video, or choose another source.";
            RecordAttempt(game.Path, "No permission", message);
            return new(TrailerImportOutcome.NoPermission, message);
        }
        token.ThrowIfCancellationRequested();
        if (!await YouTubeTrailerSearch.IsPublicVideoAsync(uri, token).ConfigureAwait(false))
        {
            const string message = "YouTube did not report an available public video for the selected trailer.";
            RecordAttempt(game.Path, "Failed", message);
            return new(TrailerImportOutcome.Failed, message);
        }
        progress?.Report("Downloading YouTube trailer…");
        var permission = new TrailerPermission(OfflineTrailer.Fingerprint(uri), false, true, true);
        var reporter = new Progress<int>(percent => progress?.Report($"Downloading YouTube trailer… {percent}%"));
        string full = await Task.Run(() => TrailerDownload.CacheAsync(game.Path, uri, token, reporter, permission, false), token)
            .ConfigureAwait(false);
        token.ThrowIfCancellationRequested();
        var result = await CommitAsync(library, game, full, "", uri, "YouTube trailer", replace, progress, token,
            microSource: null, generateMicro: true).ConfigureAwait(false);
        if (result.Success) ClearAttempt(game.Path);
        return result;
    }

    internal static async Task<TrailerImportResult> ImportAutoAsync(GameLibrary library, LibraryGame game,
        Func<Uri, Task<bool>>? authorizeYoutube, bool replace, IProgress<string>? progress, CancellationToken token)
    {
        var metadata = library.Get(game.Path).Metadata;
        if (!replace && OfflineTrailer.Available(metadata?.LocalVideo) && OfflineTrailer.Available(metadata?.LocalMicroVideo))
            return new(TrailerImportOutcome.AlreadyPresent, "A local trailer already exists. Use Replace Trailer to change it.");
        TrailerImportResult? steam = null;
        try { steam = await ImportSteamAsync(library, game, replace, progress, token).ConfigureAwait(false); }
        catch (OperationCanceledException) when (token.IsCancellationRequested) { throw; }
        catch (Exception ex) when (ex is IOException or InvalidDataException or HttpRequestException or InvalidOperationException or
            System.ComponentModel.Win32Exception or JsonException or TaskCanceledException)
        {
            Logger.WriteLine("Steam auto import: " + ex.GetType().Name);
        }
        if (steam is { Success: true }) return steam;
        if (steam != null && steam.Outcome == TrailerImportOutcome.Canceled) return steam;
        var youtube = await ImportYouTubeAsync(library, game, replace, authorizeYoutube, progress, token).ConfigureAwait(false);
        if (youtube.Success) return youtube;
        if (youtube.Outcome == TrailerImportOutcome.NoMatch && steam is { Outcome: TrailerImportOutcome.NoSteamRelease })
            return youtube with { Message = "No Steam or YouTube trailer matched this game. " + youtube.Message };
        if (youtube.Outcome == TrailerImportOutcome.Failed && steam is { Outcome: not TrailerImportOutcome.NoSteamRelease } &&
            steam.Message.Length > 0)
            return youtube with { Message = steam.Message + " " + youtube.Message };
        return youtube;
    }

    private static async Task<TrailerImportResult> CommitAsync(GameLibrary library, LibraryGame game, string fullPath,
        string _, Uri? source, string kind, bool replace, IProgress<string>? progress, CancellationToken token,
        string? microSource, bool generateMicro)
    {
        token.ThrowIfCancellationRequested();
        if (!OfflineTrailer.Available(fullPath)) return new(TrailerImportOutcome.Failed, "The downloaded trailer file is missing.");
        var fullEvidence = await Task.Run(() => Probe(fullPath), token).ConfigureAwait(false);
        if (fullEvidence == null)
            return new(TrailerImportOutcome.Failed, "FFprobe could not validate the downloaded trailer.");
        if (fullEvidence.Duration <= 0)
            return new(TrailerImportOutcome.Failed, "The downloaded trailer has no valid duration.");
        lock (AssignmentGate)
        {
            var state = library.Get(game.Path);
            var meta = state.Metadata ?? new();
            if (!replace && OfflineTrailer.Available(meta.LocalVideo))
                return new(TrailerImportOutcome.AlreadyPresent, "A local trailer already exists. Use Replace Trailer to change it.");
            library.AssignTrailer(game.Path, meta, fullPath, false, source);
            state = library.Get(game.Path);
            library.Save(game.Path, state with
            {
                Metadata = (state.Metadata ?? new()) with
                {
                    Trailer = source?.AbsoluteUri ?? "",
                    TrailerKind = kind
                }
            });
        }
        string? microPath = null;
        TrailerMediaEvidence? microEvidence = null;
        try
        {
            if (!string.IsNullOrWhiteSpace(microSource) && OfflineTrailer.Available(microSource))
            {
                progress?.Report("Validating Playnite micro trailer…");
                microPath = await Task.Run(() => TrailerDownload.CreateMicroTrailerAsync(game.Path, microSource, false, token), token)
                    .ConfigureAwait(false);
            }
            else if (generateMicro)
            {
                progress?.Report("Generating micro trailer…");
                microPath = await Task.Run(() => TrailerDownload.CreateMicroTrailerAsync(game.Path, fullPath, true, token), token)
                    .ConfigureAwait(false);
            }
            if (microPath != null)
            {
                token.ThrowIfCancellationRequested();
                microEvidence = await Task.Run(() => Probe(microPath), token).ConfigureAwait(false);
                lock (AssignmentGate)
                {
                    var latest = library.Get(game.Path).Metadata ?? new();
                    if (latest.LocalVideo == fullPath)
                        library.AssignTrailer(game.Path, latest, microPath, true, null, derivedFromFull: true);
                }
            }
        }
        catch (Exception ex) when (!token.IsCancellationRequested && ex is IOException or InvalidDataException or
            InvalidOperationException or System.ComponentModel.Win32Exception)
        {
            Logger.WriteLine("Micro trailer after import: " + ex.GetType().Name);
            RecordAttempt(game.Path, "Imported partial", "Full trailer saved, but micro trailer failed: " + ex.Message);
            var state = library.Get(game.Path);
            if (state.Metadata?.LocalVideo == fullPath)
                return new(TrailerImportOutcome.Imported, "Full trailer saved. Micro trailer generation failed: " + ex.Message,
                    source?.AbsoluteUri ?? "", fullEvidence, null);
            throw;
        }
        return new(TrailerImportOutcome.Imported, $"Imported {kind} for {game.Name}.", source?.AbsoluteUri ?? "",
            fullEvidence, microEvidence);
    }

    internal static bool RemoveTrailer(GameLibrary library, LibraryGame game)
    {
        lock (AssignmentGate)
        {
            var state = library.Get(game.Path);
            var meta = state.Metadata;
            if (meta == null) return false;
            bool any = !string.IsNullOrWhiteSpace(meta.LocalVideo) || !string.IsNullOrWhiteSpace(meta.LocalMicroVideo) ||
                !string.IsNullOrWhiteSpace(meta.Trailer);
            if (!any) return false;
            var updated = meta with
            {
                Trailer = "",
                TrailerKind = "",
                AuthorizedTrailer = false,
                Permission = null,
                LocalVideo = "",
                LocalMicroVideo = "",
                PreviousFull = meta.LocalVideo.Length > 0 ? meta.LocalVideo : meta.PreviousFull,
                PreviousMicro = meta.LocalMicroVideo.Length > 0 ? meta.LocalMicroVideo : meta.PreviousMicro,
                PreviousFullHash = meta.LocalVideo.Length > 0 ? meta.FullSourceHash : meta.PreviousFullHash,
                PreviousMicroHash = meta.LocalMicroVideo.Length > 0 ? meta.MicroSourceHash : meta.PreviousMicroHash
            };
            library.Save(game.Path, state with { Metadata = updated });
            ClearAttempt(game.Path);
            return true;
        }
    }

    internal static LibraryCoverageReport Coverage(GameLibrary library)
    {
        var states = library.States();
        Dictionary<string, string> attempts;
        lock (AttemptsGate) attempts = ReadAttempts();
        int existing = 0, recovered = 0, steam = 0, youtube = 0, missing = 0, ambiguous = 0, failed = 0, noSource = 0;
        var unresolved = new List<LibraryCoverageEntry>();
        var games = library.Games();
        foreach (var game in games)
        {
            states.TryGetValue(game.Path, out var state);
            var meta = state?.Metadata;
            string platform = string.IsNullOrWhiteSpace(state?.Platform) ? "Windows" : state!.Platform;
            bool full = OfflineTrailer.Available(meta?.LocalVideo);
            bool micro = OfflineTrailer.Available(meta?.LocalMicroVideo);
            if (full)
            {
                string kind = meta?.TrailerKind ?? "";
                if (kind.Contains("Playnite", StringComparison.OrdinalIgnoreCase)) recovered++;
                else if (kind.Contains("Steam", StringComparison.OrdinalIgnoreCase)) steam++;
                else if (kind.Contains("YouTube", StringComparison.OrdinalIgnoreCase)) youtube++;
                else existing++;
                if (!micro)
                {
                    string note = "Full trailer exists, but no local micro trailer is available.";
                    unresolved.Add(new LibraryCoverageEntry(game.Name, game.Path, platform, "Missing micro", note));
                    missing++;
                }
                continue;
            }
            string attempt = attempts.GetValueOrDefault(game.Path, "");
            string category = "Missing trailer";
            string reason = attempt.Length > 0 ? attempt : "No trailer imported yet." +
                (string.IsNullOrWhiteSpace(meta?.Trailer) ? "" : " Only an online trailer link is saved.");
            if (attempt.StartsWith("Ambiguous", StringComparison.OrdinalIgnoreCase)) { category = "Ambiguous match"; ambiguous++; }
            else if (attempt.StartsWith("No suitable", StringComparison.OrdinalIgnoreCase)) { category = "No suitable permitted source"; noSource++; }
            else if (attempt.StartsWith("Failed", StringComparison.OrdinalIgnoreCase) ||
                attempt.StartsWith("Imported partial", StringComparison.OrdinalIgnoreCase)) { category = "Download failed"; failed++; }
            else { missing++; }
            unresolved.Add(new LibraryCoverageEntry(game.Name, game.Path, platform, category, reason));
        }
        return new LibraryCoverageReport(games.Count, existing, recovered, steam, youtube, missing, ambiguous, failed,
            noSource, unresolved);
    }

    internal static async Task<LibraryCoverageReport> CompleteLibraryAsync(GameLibrary library,
        Func<LibraryGame, Task<bool>> authorizeYoutube, IProgress<TrailerBatchProgress>? progress, CancellationToken token,
        int maxParallel = 2)
    {
        var all = library.Games().ToArray();
        var pending = all.Where(game =>
        {
            bool full = OfflineTrailer.Available(library.Get(game.Path).Metadata?.LocalVideo);
            bool micro = OfflineTrailer.Available(library.Get(game.Path).Metadata?.LocalMicroVideo);
            return !(full && micro);
        }).ToArray();
        int total = pending.Length, processed = 0, imported = 0, failedCount = 0, skipped = 0;
        progress?.Report(new TrailerBatchProgress(total, 0, 0, 0, 0, "", "Starting automatic trailer completion…"));
        using var gate = new SemaphoreSlim(Math.Clamp(maxParallel, 1, 3));
        var tasks = pending.Select(async game =>
        {
            await gate.WaitAsync(token).ConfigureAwait(false);
            try
            {
                token.ThrowIfCancellationRequested();
                var meta = library.Get(game.Path).Metadata;
                bool full = OfflineTrailer.Available(meta?.LocalVideo);
                bool micro = OfflineTrailer.Available(meta?.LocalMicroVideo);
                if (full && micro)
                {
                    Interlocked.Increment(ref skipped);
                    Interlocked.Increment(ref processed);
                    return;
                }
                try
                {
                    var root = Path.GetPathRoot(TrailerDownload.Root);
                    if (!string.IsNullOrWhiteSpace(root) && new DriveInfo(root).AvailableFreeSpace < MinimumFreeBytes)
                    {
                        RecordAttempt(game.Path, "Failed", "Disk space is below 512 MB. Free space and retry.");
                        Interlocked.Increment(ref failedCount);
                        return;
                    }
                    TrailerImportResult? result = null;
                    if (full && !micro)
                    {
                        var latest = library.Get(game.Path).Metadata ?? new();
                        progress?.Report(new TrailerBatchProgress(total, Volatile.Read(ref processed), Volatile.Read(ref imported),
                            Volatile.Read(ref failedCount), Volatile.Read(ref skipped), game.Name, "Generating missing micro trailer…"));
                        string microPath = await Task.Run(() => TrailerDownload.CreateMicroTrailerAsync(game.Path,
                            latest.LocalVideo, true, token), token).ConfigureAwait(false);
                        token.ThrowIfCancellationRequested();
                        lock (AssignmentGate)
                        {
                            var check = library.Get(game.Path).Metadata ?? new();
                            if (check.LocalVideo == latest.LocalVideo)
                                library.AssignTrailer(game.Path, check, microPath, true, null, derivedFromFull: true);
                        }
                        result = new(TrailerImportOutcome.Imported, "Generated missing micro trailer.");
                    }
                    else
                    {
                        var reporter = new Progress<string>(message =>
                        {
                            if (!string.IsNullOrWhiteSpace(message))
                                progress?.Report(new TrailerBatchProgress(total, Volatile.Read(ref processed),
                                    Volatile.Read(ref imported), Volatile.Read(ref failedCount), Volatile.Read(ref skipped),
                                    game.Name, message));
                        });
                        result = await ImportAutoAsync(library, game, _ => authorizeYoutube(game), false, reporter, token)
                            .ConfigureAwait(false);
                        if (result.Outcome == TrailerImportOutcome.NoMatch)
                        {
                            // Automatic discovery can also fall back to an online link or report no source.
                            RecordAttempt(game.Path, "No suitable source", result.Message);
                        }
                    }
                    if (result.Success) Interlocked.Increment(ref imported);
                    else if (result.Outcome != TrailerImportOutcome.Canceled)
                    {
                        Interlocked.Increment(ref failedCount);
                        string prefix = result.Outcome switch
                        {
                            TrailerImportOutcome.Ambiguous => "Ambiguous",
                            TrailerImportOutcome.NoSteamRelease or TrailerImportOutcome.NoMatch => "No suitable source",
                            TrailerImportOutcome.NoPermission => "No permission",
                            _ => "Failed"
                        };
                        RecordAttempt(game.Path, prefix, result.Message);
                    }
                }
                catch (OperationCanceledException) when (token.IsCancellationRequested) { throw; }
                catch (Exception ex) when (ex is IOException or InvalidDataException or HttpRequestException or InvalidOperationException or
                    UnauthorizedAccessException or System.ComponentModel.Win32Exception or JsonException or TaskCanceledException)
                {
                    Interlocked.Increment(ref failedCount);
                    RecordAttempt(game.Path, "Failed", ex.Message);
                    progress?.Report(new TrailerBatchProgress(total, Volatile.Read(ref processed),
                        Volatile.Read(ref imported), Volatile.Read(ref failedCount), Volatile.Read(ref skipped),
                        game.Name, ex.Message));
                }
                finally
                {
                    int done = Interlocked.Increment(ref processed);
                    progress?.Report(new TrailerBatchProgress(total, done, Volatile.Read(ref imported),
                        Volatile.Read(ref failedCount), Volatile.Read(ref skipped), game.Name,
                        $"Processed {done} of {total}"));
                }
            }
            finally { gate.Release(); }
        }).ToArray();
        await Task.WhenAll(tasks).ConfigureAwait(false);
        return Coverage(library);
    }
}
