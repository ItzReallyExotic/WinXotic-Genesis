using System.Net;
using System.Text.Json;
using System.Text.RegularExpressions;

namespace GHelper.Library;

internal static class YouTubeTrailerSearch
{
    internal sealed class SearchDeferredException(string message, DateTimeOffset retryAt, bool attempted) : IOException(message)
    {
        internal DateTimeOffset RetryAt { get; } = retryAt;
        internal bool Attempted { get; } = attempted;
    }

    internal sealed record Candidate(string Title, string Channel, string VideoId, string ChannelId = "", double? Duration = null)
    {
        internal Uri WatchUri => new($"https://www.youtube.com/watch?v={VideoId}");
        public override string ToString() => $"{Title} · {Channel}";
    }

    internal sealed record Ranked(Candidate Candidate, int Score, string Reason);

    internal sealed record Decision(Ranked? Best, Ranked[] Ranked, bool Ambiguous);

    private static readonly HttpClient Client = new(new HttpClientHandler { AllowAutoRedirect = false })
    {
        Timeout = TimeSpan.FromSeconds(12)
    };
    private static readonly SemaphoreSlim SearchGate = new(1);
    private static DateTimeOffset searchAfter;
    private static string? providerFailure;

    internal static string GameTitle(LibraryGame game)
    {
        if (!LibraryLauncher.Actions(game).Any(action => action.Kind == LibraryActionKind.Emulator)) return game.Name;
        var title = Regex.Replace(game.Name, @"(?i)\.(?:nkit\.iso|zip|7z|iso|cue|bin|chd|nes|sfc|gba|gbc|gb|z64|n64|nsp|xci|nkit|rvz|wbfs|wad|cia|3ds|nds|gcm|ciso|m3u)$", "");
        title = Regex.Replace(title, @"^\d{4,5}\s*-\s*", "");
        // Strip region/serial/revision tags such as [RSPE01], (USA, Europe), (En,Fr,De), (Rev 1), (Disc 1).
        title = Regex.Replace(title, @"\s*\[[^\]]{1,16}\]", "");
        title = Regex.Replace(title,
            @"\s*\((?:[^()]*\b(?:USA|Europe|Japan|World|Australia|Canada|Korea|China|Brazil|NTSC|PAL|En|Fr|De|Es|It|Ja|Rev|Disc|Disk|Beta|Proto|Unl|Kor|Chn)\b[^()]*)\)",
            "", RegexOptions.IgnoreCase);
        return Regex.Replace(title, @"\s+", " ").Trim();
    }

    private static string Platform(LibraryGame game, string original)
    {
        if (!original.Contains('/', StringComparison.Ordinal)) return original;
        foreach (string folder in game.Path.Split(['/', '\\'], StringSplitOptions.RemoveEmptyEntries).Reverse().Skip(1))
        {
            string? platform = folder.ToUpperInvariant() switch
            {
                "GBA" or "GAME BOY ADVANCE" => "Game Boy Advance",
                "GBC" or "GAME BOY COLOR" => "Game Boy Color",
                "GB" or "GAME BOY" => "Game Boy",
                "GC" or "GAMECUBE" => "GameCube",
                "WII" => "Wii",
                _ => null
            };
            if (platform != null) return platform;
        }
        return original;
    }

    internal static string Query(LibraryGame game, LibraryGameState state, string footage = "official trailer")
    {
        string year = Regex.Match(state.Metadata?.Released ?? "", @"\b(?:19|20)\d{2}\b").Value;
        string publisher = (state.Metadata?.Publishers ?? "").Split(',')[0].Trim();
        return $"\"{GameTitle(game).Replace("\"", "")}\" {Platform(game, state.Platform)} {year} {publisher} {footage}".Trim();
    }

    internal static string SimpleQuery(LibraryGame game, string footage = "official trailer") =>
        $"\"{GameTitle(game).Replace("\"", "")}\" {footage}".Trim();

    internal static async Task<Candidate[]> FindAsync(string query, CancellationToken token)
    {
        await SearchGate.WaitAsync(token).ConfigureAwait(false);
        try
        {
            var delay = searchAfter - DateTimeOffset.UtcNow;
            if (delay > TimeSpan.Zero && providerFailure != null)
                throw new SearchDeferredException(providerFailure, searchAfter, attempted: false);
            if (delay > TimeSpan.Zero) await Task.Delay(delay, token).ConfigureAwait(false);
            try
            {
                string tool = (await MediaDependencies.RequireAsync("yt-dlp", token).ConfigureAwait(false))[0];
                using var deadline = CancellationTokenSource.CreateLinkedTokenSource(token);
                deadline.CancelAfter(TimeSpan.FromSeconds(40));
                string json = await TrailerDownload.RunToolAsync(tool,
                    ["--ignore-config", "--no-cache-dir", "--flat-playlist", "--dump-single-json", "--skip-download",
                        "--socket-timeout", "10", "--retries", "0", "--", "ytsearch12:" + query], deadline.Token).ConfigureAwait(false);
                using var data = JsonDocument.Parse(json);
                if (!data.RootElement.TryGetProperty("entries", out var entries) || entries.ValueKind != JsonValueKind.Array) return [];
                static string Field(JsonElement item, string name) => item.TryGetProperty(name, out var value) &&
                    value.ValueKind == JsonValueKind.String ? value.GetString() ?? "" : "";
                return entries.EnumerateArray().Where(item => item.ValueKind == JsonValueKind.Object)
                    .Select(item => new Candidate(WebUtility.HtmlDecode(Field(item, "title")),
                        WebUtility.HtmlDecode(Field(item, "channel") is { Length: > 0 } name ? name : Field(item, "uploader")),
                        Field(item, "id"), Field(item, "channel_id"),
                        item.TryGetProperty("duration", out var runtime) && runtime.ValueKind == JsonValueKind.Number &&
                        runtime.TryGetDouble(out double seconds) ? seconds : null))
                    .Where(item => ValidId(item.VideoId) && item.Title.Length > 0)
                    .DistinctBy(item => item.VideoId, StringComparer.Ordinal).ToArray();
            }
            catch (OperationCanceledException) when (!token.IsCancellationRequested)
            {
                throw Cooldown("YouTube search timed out. Check the connection or try again.");
            }
            catch (Exception ex) when (!token.IsCancellationRequested &&
                ex is IOException or InvalidDataException or HttpRequestException or System.ComponentModel.Win32Exception or JsonException)
            {
                throw Cooldown("YouTube search could not complete. " + ex.Message);
            }
        }
        finally
        {
            if (searchAfter <= DateTimeOffset.UtcNow)
            {
                searchAfter = DateTimeOffset.UtcNow.AddSeconds(3);
                providerFailure = null;
            }
            SearchGate.Release();
        }
    }

    private static IOException Cooldown(string reason)
    {
        searchAfter = DateTimeOffset.UtcNow.AddMinutes(5);
        providerFailure = reason;
        return new SearchDeferredException(reason, searchAfter, attempted: true);
    }

    private static bool ValidId(string id) => id.Length == 11 && id.All(c => char.IsAsciiLetterOrDigit(c) || c is '-' or '_');

    internal static Uri? WatchUri(string? input)
    {
        if (!Uri.TryCreate(input, UriKind.Absolute, out var url) || url.Scheme != "https" ||
            !url.IsDefaultPort || url.UserInfo.Length != 0) return null;
        string id = url.Host switch
        {
            "youtu.be" => url.AbsolutePath.Trim('/'),
            "www.youtube.com" or "youtube.com" or "m.youtube.com" when url.AbsolutePath == "/watch" =>
                url.Query.TrimStart('?').Split('&').FirstOrDefault(part => part.StartsWith("v=", StringComparison.Ordinal))?[2..] ?? "",
            "www.youtube.com" or "youtube.com" or "m.youtube.com" when url.AbsolutePath.StartsWith("/embed/", StringComparison.Ordinal)
                => url.AbsolutePath[7..],
            _ => ""
        };
        return ValidId(id) ? new Uri($"https://www.youtube.com/watch?v={id}") : null;
    }

    internal static async Task<bool> IsPublicVideoAsync(Uri video, CancellationToken token)
    {
        if (WatchUri(video.AbsoluteUri) is not { } watch) return false;
        var endpoint = new Uri("https://www.youtube.com/oembed?format=json&url=" + Uri.EscapeDataString(watch.AbsoluteUri));
        using var response = await Client.GetAsync(endpoint, HttpCompletionOption.ResponseHeadersRead, token).ConfigureAwait(false);
        if (response.StatusCode is HttpStatusCode.NotFound or HttpStatusCode.Unauthorized or HttpStatusCode.Forbidden)
            return false;
        response.EnsureSuccessStatusCode();
        return response.Content.Headers.ContentType?.MediaType == "application/json";
    }

    private static readonly string[] RoleWords =
    [
        "official", "trailer", "trailers", "teaser", "launch", "announcement", "announce", "reveal", "gameplay",
        "premiere", "preview", "promotional", "promo", "commercial", "video", "new", "final", "extended",
        "hd", "4k", "1080p", "720p", "60fps", "30fps", "tv", "spot", "story", "world", "exclusive", "first",
        "debut", "ost", "music", "theme", "soundtrack"
    ];
    private static readonly string[] NegativeWords =
    [
        "walkthrough", "review", "reaction", "playthrough", "longplay", "speedrun", "hack", "glitch",
        "comparison", "cutscenes", "movie", "soundtrack", "ost", "parody", "fanmade", "meme", "shorts",
        "tierlist", "howto", "fix", "error", "retrospective", "analysis", "unboxing", "explained", "breakdown",
        "interview", "behindthescenes", "secrets", "ending", "finalboss", "bossfight", "evolution", "ranking",
        "ranked", "versus", "mod", "emulator", "romhack", "apk", "download", "free", "cracked", "leaked"
    ];
    private static readonly (string Family, string[] Phrases)[] PlatformPhrases =
    new (string Family, string[] Phrases)[]
    {
        ("gameboy", new[] { "game boy advance", "game boy color", "game boy", "gameboy", "gba", "gbc" }),
        ("n64", new[] { "nintendo 64", "n64" }),
        ("nds", new[] { "nintendo ds", "nds" }),
        ("3ds", new[] { "nintendo 3ds", "3ds" }),
        ("switch", new[] { "nintendo switch", "switch" }),
        ("gc", new[] { "nintendo gamecube", "gamecube", "ngc" }),
        ("wii", new[] { "nintendo wii", "wii" }),
        ("wiiu", new[] { "wii u", "wiiu" }),
        ("ps1", new[] { "playstation", "ps1", "psx" }),
        ("ps2", new[] { "playstation 2", "ps2" }),
        ("ps3", new[] { "playstation 3", "ps3" }),
        ("xbox", new[] { "xbox series", "xbox one", "xbox 360", "xbox" }),
        ("pc", new[] { "windows", "pc", "steam" })
    }.OrderByDescending(item => item.Phrases.Max(phrase => phrase.Length)).ToArray();

    private static string FamilyOf(string platform)
    {
        string p = platform.ToLowerInvariant();
        return p switch
        {
            _ when p.Contains("game boy") || p.Contains("gameboy") || p.Contains("gba") || p.Contains("gbc") => "gameboy",
            _ when p.Contains("64") => "n64",
            _ when p.Contains("3ds") => "3ds",
            _ when p.Contains("ds") => "nds",
            _ when p.Contains("switch") => "switch",
            _ when p.Contains("gamecube") => "gc",
            _ when p.Contains("wii u") || p.Contains("wiiu") => "wiiu",
            _ when p.Contains("wii") => "wii",
            _ when p.Contains("playstation 3") || p.Contains("ps3") => "ps3",
            _ when p.Contains("playstation 2") || p.Contains("ps2") => "ps2",
            _ when p.Contains("playstation") || p.Contains("ps1") || p.Contains("psx") => "ps1",
            _ when p.Contains("xbox") => "xbox",
            _ when p.Contains("windows") || p.Contains("pc") || p.Contains("recomp") => "pc",
            _ => ""
        };
    }

    private static string FamilyOfPhrase(string text)
    {
        string padded = " " + text + " ";
        foreach (var (family, phrases) in PlatformPhrases)
            if (phrases.Any(phrase => padded.Contains(" " + phrase + " ", StringComparison.Ordinal))) return family;
        return "";
    }

    private static string NormalizeWords(string text)
    {
        string value = WebUtility.HtmlDecode(text).ToLowerInvariant();
        value = value.Replace("™", " ").Replace("®", " ").Replace("©", " ").Replace("’", "'").Replace("&", " and ");
        value = Regex.Replace(value, @"[\u2013\u2014\u2012\u2212:\-/|,_.!?'" + "\"" + @"()\[\]{}]+", " ");
        return Regex.Replace(value, @"\s+", " ").Trim();
    }

    private static List<string> CoreTokens(string text)
    {
        var tokens = NormalizeWords(text).Split(' ', StringSplitOptions.RemoveEmptyEntries)
            .Where(token => token is not ("the" or "a" or "an" or "and" or "of"))
            .ToList();
        return tokens;
    }

    private static string CoreKey(IEnumerable<string> tokens, bool stripPlatform, bool stripPublisher, HashSet<string> publisherTokens)
    {
        var kept = new List<string>();
        foreach (string token in tokens)
        {
            if (Regex.IsMatch(token, @"^(19|20)\d{2}$")) continue;
            if (RoleWords.Contains(token) || NegativeWords.Contains(token)) continue;
            if (stripPublisher && (publisherTokens.Contains(token) || token is "official" or "games" or "game")) continue;
            if (stripPlatform && PlatformWords.Contains(token)) continue;
            kept.Add(token);
        }
        return string.Join(" ", kept);
    }

    private static readonly HashSet<string> PlatformWords =
    [
        "nintendo", "switch", "gameboy", "advance", "color", "gba", "gbc", "gb", "n64", "ds", "nds", "3ds",
        "gamecube", "ngc", "wii", "wiiu", "playstation", "ps1", "ps2", "ps3", "ps4", "ps5", "psx", "xbox",
        "windows", "pc", "steam"
    ];

    internal static Ranked[] Rank(LibraryGame game, LibraryGameState state, IEnumerable<Candidate> candidates, bool preview)
    {
        string gameTitle = GameTitle(game);
        string platform = Platform(game, state.Platform);
        string family = FamilyOf(platform);
        bool rom = LibraryLauncher.Actions(game).Any(action => action.Kind == LibraryActionKind.Emulator);
        var gameTokens = CoreTokens(gameTitle);
        if (gameTokens.Count == 0) return [];
        string gamePlain = string.Join(" ", gameTokens);
        string gameNoPlatform = CoreKey(gameTokens, true, false, []);
        var approved = AppConfig.GetString("cosmic_youtube_channels", "").Split([',', ' '],
            StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries).ToHashSet(StringComparer.Ordinal);
        var knownNames = string.Join(" ", state.Metadata?.Publishers ?? "", state.Metadata?.Developers ?? "")
            .Split([',', ';', '/'], StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries).ToArray();
        var knownTokens = knownNames.SelectMany(CoreTokens).Where(token => token.Length > 2).ToHashSet();
        string year = Regex.Match(state.Metadata?.Released ?? "", @"\b(?:19|20)\d{2}\b").Value;
        string role = preview ? @"(?:gameplay\s+)?(?:preview|trailer|promotion|commercial)" : @"(?:official\s+)?(?:launch\s+|announcement\s+|reveal\s+|gameplay\s+|teaser\s+|final\s+|extended\s+)?trailer";
        var ranked = new List<Ranked>();
        foreach (var candidate in candidates)
        {
            if (candidate.Duration is < 12 or > 900) continue;
            string titleLower = NormalizeWords(candidate.Title);
            if (NegativeWords.Any(word => (" " + titleLower + " ").Contains(" " + word + " ", StringComparison.Ordinal) &&
                !(preview && word == "gameplay"))) continue;
            if (!preview && Regex.IsMatch(titleLower, @"\b(gameplay|walkthrough|playthrough|let s play|all cutscenes)\b") &&
                !Regex.IsMatch(titleLower, @"\b(gameplay trailer|gameplay reveal|gameplay overview)\b")) continue;
            bool hasRole = Regex.IsMatch(titleLower, @"\b" + role + @"\b");
            bool genericTrailer = titleLower.Contains("trailer", StringComparison.Ordinal);
            if (!hasRole && !genericTrailer && !titleLower.Contains("preview", StringComparison.Ordinal)) continue;
            var tokens = CoreTokens(candidate.Title);
            string plain = string.Join(" ", tokens);
            string keyNoPlatform = CoreKey(tokens, true, true, knownTokens);
            string keyFull = CoreKey(tokens, false, true, knownTokens);
            bool titleMatch = plain == gamePlain || keyFull == gamePlain ||
                keyNoPlatform == gameNoPlatform || keyFull == gameNoPlatform || keyNoPlatform == gamePlain;
            if (!titleMatch) continue;
            // Reject a title that names a different platform family (e.g. a Switch trailer for an N64 game).
            string candidateFamily = FamilyOfPhrase(titleLower);
            if (candidateFamily.Length > 0 && family.Length > 0 && candidateFamily != family)
            {
                // "pc" is a weak phrase (common word "pc"); ignore only when the game is not PC and no real console phrase matched.
                if (candidateFamily != "pc") continue;
            }
            int score = 0;
            var reasons = new List<string>();
            if (hasRole) { score += 2; reasons.Add("trailer title"); }
            if (titleLower.Contains("official trailer") || titleLower.Contains("official launch trailer") ||
                titleLower.Contains("official announce")) { score += 3; reasons.Add("official trailer"); }
            if (approved.Contains(candidate.ChannelId)) { score += 4; reasons.Add("approved channel"); }
            else if (knownTokens.Count > 0 && knownTokens.Any(token => NormalizeWords(candidate.Channel).Contains(token, StringComparison.Ordinal)))
            { score += 3; reasons.Add("publisher channel"); }
            if (candidateFamily.Length > 0 && candidateFamily == family) { score += 2; reasons.Add("platform match"); }
            if (year.Length > 0 && titleLower.Contains(year, StringComparison.Ordinal)) { score += 1; reasons.Add("year match"); }
            if (candidate.Duration is >= 25 and <= 420) { score += 1; reasons.Add("trailer length"); }
            if (titleLower.Contains("official", StringComparison.Ordinal)) { score += 1; }
            if (!rom && !hasRole) { score -= 2; }
            if (score <= 0) continue;
            ranked.Add(new Ranked(candidate, score, string.Join(", ", reasons)));
        }
        return ranked.OrderByDescending(item => item.Score)
            .ThenByDescending(item => item.Candidate.Title.Contains("official", StringComparison.OrdinalIgnoreCase))
            .ThenByDescending(item => item.Candidate.Duration is >= 30 and <= 300)
            .Take(12).ToArray();
    }

    internal static Decision Decide(LibraryGame game, LibraryGameState state, IEnumerable<Candidate> candidates, bool preview)
    {
        var ranked = Rank(game, state, candidates, preview);
        if (ranked.Length == 0) return new Decision(null, [], false);
        var top = ranked[0];
        var next = ranked.Length > 1 ? ranked[1] : null;
        bool clear = (ranked.Length == 1 && top.Score >= 3) ||
            (top.Score >= 5 && (next == null || top.Score - next.Score >= 2 ||
            (top.Candidate.Title.Contains("official", StringComparison.OrdinalIgnoreCase) &&
             !next.Candidate.Title.Contains("official", StringComparison.OrdinalIgnoreCase) && top.Score >= next.Score + 1)));
        return clear ? new Decision(top, ranked, false) : new Decision(null, ranked, true);
    }

    internal static Candidate? Choose(LibraryGame game, LibraryGameState state, IEnumerable<Candidate> candidates, bool preview)
    {
        var decision = Decide(game, state, candidates, preview);
        return decision.Best?.Candidate;
    }
}
