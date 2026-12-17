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
        var title = Regex.Replace(game.Name, @"(?i)\.(?:zip|7z|iso|cue|bin|chd|nes|sfc|gba|gbc|z64|n64|nsp|xci)$", "");
        title = Regex.Replace(title, @"^\d{4,5}\s*-\s*", "");
        return Regex.Replace(title,
            @"\s*(?:\((?:USA|Europe|Japan|World|Australia|Canada|Korea|China|Brazil|U|E|J|En|Fr|De|Es|It|Ja|Rev\b[^)]*|Dis[ck]\s*\d+[^)]*|Beta[^)]*|Proto[^)]*|[A-Za-z]{2}(?:,[A-Za-z]{2})+)\)|\[(?:!|[bohtf]\d*|[a-f0-9]{8})\])",
            "", RegexOptions.IgnoreCase).Trim();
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
                deadline.CancelAfter(TimeSpan.FromSeconds(35));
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
                throw Cooldown("YouTube search timed out. Check the connection or try browser search.");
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

    internal static Candidate? Choose(LibraryGame game, LibraryGameState state, IEnumerable<Candidate> candidates, bool preview)
    {
        static string Normalize(string text) => GHelper.UI.CosmicArtwork.Normalize(text);
        string title = Normalize(GameTitle(game));
        string platform = Normalize(Platform(game, state.Platform));
        string[] aliases = platform switch
        {
            "gameboyadvance" => ["gameboyadvance", "gba"],
            "gameboycolor" => ["gameboycolor", "gbc"],
            "gameboy" => ["gameboy", "gb"],
            "nintendo64" => ["nintendo64", "n64"],
            "nintendods" => ["nintendods", "nds", "ds"],
            "nintendo3ds" => ["nintendo3ds", "3ds"],
            "nintendoswitch" => ["nintendoswitch", "switch"],
            "playstation" => ["playstation", "ps1", "psx"],
            "playstation2" => ["playstation2", "ps2"],
            "playstation3" => ["playstation3", "ps3"],
            "gamecube" => ["gamecube", "ngc", "nintendogamecube"],
            "windows" => ["windows", "pc"],
            "" => [],
            _ => [platform]
        };
        var approved = AppConfig.GetString("cosmic_youtube_channels", "").Split([',', ' '],
            StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries).ToHashSet(StringComparer.Ordinal);
        var known = string.Join(",", state.Metadata?.Publishers ?? "", state.Metadata?.Developers ?? "")
            .Split(',', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries)
            .Select(Normalize).ToHashSet(StringComparer.Ordinal);
        bool rom = LibraryLauncher.Actions(game).Any(action => action.Kind == LibraryActionKind.Emulator);
        if (title.Length < 3 || (preview && !rom)) return null;
        string separator = @"\s*[-–—:|]\s*|\s+";
        string role = preview ? @"(?:gameplay preview|gameplay|promotional video|commercial)" :
            @"(?:official\s+)?(?:(?:launch|announcement|reveal|gameplay)\s+)?trailer";
        string suffix = $"^(?<title>.+?)(?:{separator})(?<role>{role})(?:{separator}(?<platform>.+))?$";
        var matching = candidates.Where(candidate =>
        {
            if (candidate.Duration is < 15 or > 600 || (approved.Count > 0 && !approved.Contains(candidate.ChannelId))) return false;
            string text = Regex.Replace(candidate.Title, @"\s*(?:\[(?:4K|HD|1080p|60fps|no commentary)\]|\((?:4K|HD|1080p|60fps|no commentary)\))$", "",
                RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);
            var match = Regex.Match(text, suffix, RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);
            if (!match.Success) return false;
            string actual = Normalize(match.Groups["title"].Value);
            string qualifier = Normalize(match.Groups["platform"].Value);
            bool platformMatch = aliases.Any(alias => actual == title + alias || (actual == title && qualifier == alias));
            if (rom || preview) return platformMatch;
            return platformMatch || (actual == title && (approved.Contains(candidate.ChannelId) || known.Contains(Normalize(candidate.Channel))));
        }).OrderByDescending(candidate => candidate.Title.Contains("official", StringComparison.OrdinalIgnoreCase)).Take(2).ToArray();
        if (matching.Length <= 1) return matching.FirstOrDefault();
        return matching[0].Title.Contains("official", StringComparison.OrdinalIgnoreCase) &&
            !matching[1].Title.Contains("official", StringComparison.OrdinalIgnoreCase) ? matching[0] : null;
    }
}
