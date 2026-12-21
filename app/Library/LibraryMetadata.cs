using GHelper.UI;
using System.Globalization;
using System.Net;
using System.Net.Http.Headers;
using System.Text.Json;
using System.Text.RegularExpressions;

namespace GHelper.Library;

internal static class LibraryMetadataProviders
{
    internal enum SteamTrailerProblem { None, NoAppId, AppDetailsUnavailable, NoTrailers, NoSupportedUrl }

    internal sealed record SteamTrailerLookup(SteamTrailer[] Trailers, int? AppId, SteamTrailerProblem Problem, string Message);

    internal sealed record SteamTrailer(string Name, Uri Source, int AppId, Uri[]? Alternatives = null)
    {
        public override string ToString() => Name;
        internal Uri[] Sources => Alternatives is { Length: > 0 } ? [Source, .. Alternatives] : [Source];
    }
    private static readonly System.Collections.Concurrent.ConcurrentDictionary<string, string> SteamSearchCache = new(StringComparer.Ordinal);
    private static readonly HttpClient Client = new(new HttpClientHandler { AllowAutoRedirect = false }) { Timeout = TimeSpan.FromSeconds(14) };
    private static readonly SemaphoreSlim IgdbAuthGate = new(1, 1);
    private static readonly System.Collections.Concurrent.ConcurrentDictionary<string, (DateTimeOffset Until, string Reason)> ProviderCooldown = new();
    private static (string ClientId, string Token, DateTimeOffset RefreshAt) igdbAuth;
    internal static bool IgdbAvailable => !string.IsNullOrWhiteSpace(Environment.GetEnvironmentVariable("IGDB_CLIENT_ID"))
        && (Environment.GetEnvironmentVariable("IGDB_ACCESS_TOKEN")?.Trim().Length > 0 ||
            Environment.GetEnvironmentVariable("IGDB_CLIENT_SECRET")?.Trim().Length > 0);

    private static async Task<string> IgdbTokenAsync(string clientId, string? rejected, CancellationToken token)
    {
        string? secret = Environment.GetEnvironmentVariable("IGDB_CLIENT_SECRET");
        if (string.IsNullOrWhiteSpace(secret)) return Environment.GetEnvironmentVariable("IGDB_ACCESS_TOKEN")!.Trim();
        await IgdbAuthGate.WaitAsync(token).ConfigureAwait(false);
        try
        {
            if (igdbAuth.ClientId == clientId && igdbAuth.Token != rejected && igdbAuth.RefreshAt > DateTimeOffset.UtcNow)
                return igdbAuth.Token;
            using var body = new FormUrlEncodedContent(new Dictionary<string, string>
            {
                ["client_id"] = clientId, ["client_secret"] = secret,
                ["grant_type"] = "client_credentials"
            });
            using var response = await Client.PostAsync(new Uri("https://id.twitch.tv/oauth2/token"), body, token).ConfigureAwait(false);
            response.EnsureSuccessStatusCode();
            using var data = JsonDocument.Parse(await response.Content.ReadAsByteArrayAsync(token).ConfigureAwait(false));
            string access = data.RootElement.GetProperty("access_token").GetString() ?? throw new IOException("IGDB token missing.");
            int lifetime = Math.Clamp(data.RootElement.GetProperty("expires_in").GetInt32(), 1, 60 * 86400);
            igdbAuth = (clientId, access, DateTimeOffset.UtcNow.AddSeconds(Math.Max(1, lifetime - 60)));
            return access;
        }
        finally { IgdbAuthGate.Release(); }
    }

    internal static Task<LibraryMetadata?> FindAsync(LibraryGame game, string title, bool igdbFirst, CancellationToken token) =>
        FindAsync(game, title, igdbFirst, token, false);

    internal static async Task<LibraryMetadata?> FindAsync(LibraryGame game, string title, bool igdbFirst, CancellationToken token,
        bool reportNetworkFailure)
    {
        string platform = new GameLibrary().Get(game.Path).Platform;
        (string Name, Func<Task<LibraryMetadata?>> Fetch) steam = ("Steam", () => ReadSteamAsync(game, title, token));
        (string Name, Func<Task<LibraryMetadata?>> Fetch) igdb = ("IGDB", () => ReadIgdbAsync(title, platform, token));
        var providers = igdbFirst ? new[] { igdb, steam } : new[] { steam, igdb };
        LibraryMetadata? result = null;
        Exception? failure = null;
        foreach (var provider in providers)
        {
            token.ThrowIfCancellationRequested();
            if (ProviderCooldown.TryGetValue(provider.Name, out var cooldown) && cooldown.Until > DateTimeOffset.UtcNow)
            {
                failure ??= new IOException(cooldown.Reason);
                continue;
            }
            try
            {
                if (await provider.Fetch().ConfigureAwait(false) is { } match)
                {
                    result = result == null ? match : result.FillFrom(match);
                    WinXoticHealth.Report(provider.Name + " metadata", "Healthy", "Matched game data returned");
                }
            }
            catch (Exception ex) when (!token.IsCancellationRequested && ex is HttpRequestException or IOException or JsonException or TaskCanceledException)
            {
                string cause = WinXoticHealth.Cause(ex);
                if (ex is HttpRequestException { StatusCode: HttpStatusCode.TooManyRequests })
                    ProviderCooldown[provider.Name] = (DateTimeOffset.UtcNow.AddMinutes(2), cause);
                WinXoticHealth.Report(provider.Name + " metadata", "Degraded", cause);
                failure = ex;
            }
        }
        if (result == null && failure != null && reportNetworkFailure)
            throw new IOException("Metadata provider unavailable.", failure);
        return result;
    }

    internal static async Task<LibraryMetadata?> ReadSteamAsync(LibraryGame game, string title, CancellationToken token)
    {
        var (appId, data) = await SteamDetailsAsync(game, title, token).ConfigureAwait(false);
        if (data.ValueKind != JsonValueKind.Object) return null;

        string release = data.TryGetProperty("release_date", out var releaseDate) ? Text(releaseDate, "date") : "";
        var platformNames = new List<string>();
        if (data.TryGetProperty("platforms", out var platforms))
        {
            if (IsTrue(platforms, "windows")) platformNames.Add("Windows");
            if (IsTrue(platforms, "mac")) platformNames.Add("macOS");
            if (IsTrue(platforms, "linux")) platformNames.Add("Linux");
        }
        string trailer = SteamTrailers(data, appId).FirstOrDefault()?.Source.AbsoluteUri ?? "";
        return new(WebUtility.HtmlDecode(Regex.Replace(Text(data, "short_description"), "<[^>]*>", "")),
            Names(data, "genres", "description"), string.Join(", ", platformNames),
            Names(data, "developers"), Names(data, "publishers"), release, "Steam", trailer);
    }

    private static async Task<(int AppId, JsonElement Data)> SteamDetailsAsync(LibraryGame game, string title, CancellationToken token)
    {
        if (game.SteamIdentity == null && LibraryLauncher.Actions(game).Any(action => action.Kind == LibraryActionKind.Emulator))
            return (0, default);
        int? id = await ResolveSteamAppIdAsync(game, title, token).ConfigureAwait(false);
        if (id == null) return (0, default);
        var (found, data) = await FetchSteamDetailsAsync(id.Value, token).ConfigureAwait(false);
        return found ? (id.Value, data) : (0, default);
    }

    // Prefer a known Steam AppID (Playnite/metadata or a steam:// path), then an exact match
    // against installed Steam manifests, then an exact normalized title match on the Steam store.
    private static async Task<int?> ResolveSteamAppIdAsync(LibraryGame game, string title, CancellationToken token)
    {
        if (game.SteamIdentity is int known) return known;
        if (await CosmicArtwork.IdentifySteamAppAsync(game.MetadataIdentity, title, token).ConfigureAwait(false) is int installed)
            return installed;
        return await SearchSteamStoreAppIdAsync(title, token).ConfigureAwait(false);
    }

    private static async Task<int?> SearchSteamStoreAppIdAsync(string title, CancellationToken token)
    {
        string key = CosmicArtwork.Normalize(title);
        if (key.Length < 2) return null;
        if (SteamSearchCache.TryGetValue(key, out string? cached))
            return int.TryParse(cached, NumberStyles.None, CultureInfo.InvariantCulture, out int known) ? known : null;
        using var response = await Client.GetAsync("https://store.steampowered.com/api/storesearch/?term=" +
            Uri.EscapeDataString(title) + "&l=english&cc=US", token).ConfigureAwait(false);
        response.EnsureSuccessStatusCode();
        using var body = JsonDocument.Parse(await response.Content.ReadAsByteArrayAsync(token).ConfigureAwait(false));
        var matches = new List<int>();
        if (body.RootElement.TryGetProperty("items", out var items) && items.ValueKind == JsonValueKind.Array)
        {
            foreach (var item in items.EnumerateArray())
            {
                if (Text(item, "type") != "app") continue;
                if (CosmicArtwork.Normalize(Text(item, "name")) != key) continue;
                if (item.TryGetProperty("id", out var idElement) && idElement.TryGetInt32(out int id) && id > 0 && !matches.Contains(id))
                    matches.Add(id);
            }
        }
        // Only a single exact title match is accepted; ambiguous or partial matches are rejected.
        int? resolved = matches.Count == 1 ? matches[0] : null;
        SteamSearchCache[key] = resolved?.ToString(CultureInfo.InvariantCulture) ?? "";
        return resolved;
    }

    private static async Task<(bool Found, JsonElement Data)> FetchSteamDetailsAsync(int id, CancellationToken token)
    {
        using var response = await Client.GetAsync($"https://store.steampowered.com/api/appdetails?appids={id}&l=english&cc=US", token).ConfigureAwait(false);
        response.EnsureSuccessStatusCode();
        using var body = JsonDocument.Parse(await response.Content.ReadAsByteArrayAsync(token).ConfigureAwait(false));
        if (!body.RootElement.TryGetProperty(id.ToString(CultureInfo.InvariantCulture), out var app)) return (false, default);
        if (app.TryGetProperty("success", out var success) && success.ValueKind == JsonValueKind.False) return (false, default);
        if (!app.TryGetProperty("data", out var data) || data.ValueKind != JsonValueKind.Object) return (false, default);
        return (true, data.Clone());
    }

    internal static async Task<SteamTrailer[]> FindSteamTrailersAsync(LibraryGame game, CancellationToken token)
    {
        var lookup = await FindSteamTrailersDetailedAsync(game, token).ConfigureAwait(false);
        return lookup.Trailers;
    }

    internal static async Task<SteamTrailerLookup> FindSteamTrailersDetailedAsync(LibraryGame game, CancellationToken token)
    {
        if (game.SteamIdentity == null && LibraryLauncher.Actions(game).Any(action => action.Kind == LibraryActionKind.Emulator))
            return new([], null, SteamTrailerProblem.NoAppId,
                "This game is launched through an emulator, so it has no Steam App ID.");
        int? id = await ResolveSteamAppIdAsync(game, game.Name, token).ConfigureAwait(false);
        if (id == null)
            return new([], null, SteamTrailerProblem.NoAppId,
                "No Steam App ID was found for this game. It is not installed through Steam and no exact Steam store match exists.");
        var (found, data) = await FetchSteamDetailsAsync(id.Value, token).ConfigureAwait(false);
        if (!found)
            return new([], id, SteamTrailerProblem.AppDetailsUnavailable,
                $"Steam has no store details for AppID {id} (the app may be delisted, region blocked or a non-game tool).");
        bool listed = data.TryGetProperty("movies", out var movies) && movies.ValueKind == JsonValueKind.Array &&
            movies.GetArrayLength() > 0;
        var trailers = SteamTrailers(data, id.Value).ToArray();
        if (trailers.Length == 0)
            return new([], id, listed ? SteamTrailerProblem.NoSupportedUrl : SteamTrailerProblem.NoTrailers,
                listed ? $"Steam listed trailers for AppID {id}, but none had a supported video URL."
                    : $"Steam has no official trailers listed for this game (AppID {id}).");
        return new(trailers, id, SteamTrailerProblem.None, "");
    }

    private static IEnumerable<SteamTrailer> SteamTrailers(JsonElement data, int appId)
    {
        if (data.ValueKind != JsonValueKind.Object || !data.TryGetProperty("movies", out var movies) ||
            movies.ValueKind != JsonValueKind.Array) yield break;
        int number = 0;
        foreach (var movie in movies.EnumerateArray())
        {
            number++;
            var candidates = new List<Uri>();
            void Add(string candidate)
            {
                if (Uri.TryCreate(candidate, UriKind.Absolute, out var source) && TrailerDownload.IsSteamVideo(source) &&
                    !candidates.Contains(source)) candidates.Add(source);
            }
            if (movie.TryGetProperty("mp4", out var mp4))
            {
                Add(Text(mp4, AppConfig.Get("cosmic_trailer_quality", 720) == 1080 ? "max" : "480"));
                Add(Text(mp4, "max"));
                Add(Text(mp4, "480"));
            }
            // Modern app records publish HLS/DASH only; older records also publish direct MP4.
            Add(Text(movie, "hls_h264"));
            Add(Text(movie, "dash_h264"));
            Add(Text(movie, "hls"));
            Add(Text(movie, "dash"));
            if (candidates.Count == 0) continue;
            string name = Text(movie, "name");
            yield return new SteamTrailer(string.IsNullOrWhiteSpace(name) ? $"Steam trailer {number}" : name,
                candidates[0], appId, candidates.Skip(1).ToArray());
        }
    }

    internal static async Task<LibraryMetadata?> ReadIgdbAsync(string title, string platform, CancellationToken token)
    {
        if (!IgdbAvailable || string.IsNullOrWhiteSpace(title))
        {
            WinXoticHealth.Report("IGDB metadata", "Unavailable", "IGDB credentials or search title missing");
            return null;
        }
        string clientId = Environment.GetEnvironmentVariable("IGDB_CLIENT_ID")!.Trim();
        string access = await IgdbTokenAsync(clientId, null, token).ConfigureAwait(false);
        string safeTitle = new(title.Where(character => !char.IsControl(character)).Take(120).ToArray());
        safeTitle = safeTitle.Replace("\\", "\\\\").Replace("\"", "\\\"");
        async Task<byte[]> Query(string bearer, bool allowRenewal)
        {
            using var request = new HttpRequestMessage(HttpMethod.Post, "https://api.igdb.com/v4/games");
            request.Headers.Add("Client-ID", clientId);
            request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", bearer);
            request.Content = new StringContent($"search \"{safeTitle}\"; fields name,summary,first_release_date,genres.name,platforms.name,platforms.abbreviation,involved_companies.company.name,involved_companies.developer,involved_companies.publisher,videos.video_id,cover.image_id,artworks.image_id; limit 20;");
            using var response = await Client.SendAsync(request, token).ConfigureAwait(false);
            if (allowRenewal && response.StatusCode == HttpStatusCode.Unauthorized &&
                !string.IsNullOrWhiteSpace(Environment.GetEnvironmentVariable("IGDB_CLIENT_SECRET")))
                return await Query(await IgdbTokenAsync(clientId, bearer, token).ConfigureAwait(false), false).ConfigureAwait(false);
            response.EnsureSuccessStatusCode();
            return await response.Content.ReadAsByteArrayAsync(token).ConfigureAwait(false);
        }
        using var json = JsonDocument.Parse(await Query(access, true).ConfigureAwait(false));
        var exact = json.RootElement.EnumerateArray().Where(item =>
            CosmicArtwork.Normalize(Text(item, "name")) == CosmicArtwork.Normalize(title) && PlatformMatches(item, platform)).Take(2).ToArray();
        if (exact.Length != 1) return null;
        var game = exact[0];
        string released = game.TryGetProperty("first_release_date", out var date) && date.TryGetInt64(out long epoch)
            && epoch is >= -62135596800 and <= 253402300799
            ? DateTimeOffset.FromUnixTimeSeconds(epoch).ToString("yyyy-MM-dd", CultureInfo.InvariantCulture) : "";
        var developers = new List<string>();
        var publishers = new List<string>();
        if (game.TryGetProperty("involved_companies", out var companies))
        foreach (var item in companies.EnumerateArray())
        {
            if (!item.TryGetProperty("company", out var company)) continue;
            if (IsTrue(item, "developer")) developers.Add(Text(company, "name"));
            if (IsTrue(item, "publisher")) publishers.Add(Text(company, "name"));
        }
        string trailer = "";
        if (game.TryGetProperty("videos", out var videos) && videos.GetArrayLength() > 0)
        {
            string video = Text(videos[0], "video_id");
            if (video.Length > 0) trailer = "https://www.youtube.com/watch?v=" + Uri.EscapeDataString(video);
        }
        return new(Text(game, "summary"), Names(game, "genres", "name"), Names(game, "platforms", "name"),
            string.Join(", ", developers.Distinct()), string.Join(", ", publishers.Distinct()), released, "IGDB", trailer,
            CoverUrl: game.TryGetProperty("cover", out var cover) ? ImageUrl(cover, "cover_big") : "",
            BackgroundUrl: game.TryGetProperty("artworks", out var art) && art.GetArrayLength() > 0 ? ImageUrl(art[0], "1080p") : "",
            IgdbId: game.TryGetProperty("id", out var id) && id.TryGetInt32(out int igdbId) ? igdbId : null);
    }

    private static bool PlatformMatches(JsonElement item, string platform)
    {
        if (!item.TryGetProperty("platforms", out var platforms) || platforms.ValueKind != JsonValueKind.Array) return false;
        var expected = CosmicArtwork.Normalize(platform);
        if (expected.Length == 0) return false;
        return platforms.EnumerateArray().Any(candidate =>
        {
            var name = CosmicArtwork.Normalize(Text(candidate, "name"));
            return expected == name || expected == CosmicArtwork.Normalize(Text(candidate, "abbreviation")) ||
                (expected == "windows" && name == "pcmicrosoftwindows") ||
                (expected == "switch" && name == "nintendoswitch");
        });
    }

    private static string ImageUrl(JsonElement image, string size)
    {
        string imageId = Text(image, "image_id");
        return imageId.Length > 0 && imageId.All(char.IsAsciiLetterOrDigit)
            ? $"https://images.igdb.com/igdb/image/upload/t_{size}/{imageId}.jpg" : "";
    }

    private static string Text(JsonElement element, string key) =>
        element.ValueKind == JsonValueKind.Object && element.TryGetProperty(key, out var value) && value.ValueKind == JsonValueKind.String
            ? value.GetString() ?? "" : "";

    private static bool IsTrue(JsonElement element, string key) =>
        element.TryGetProperty(key, out var value) && value.ValueKind == JsonValueKind.True;

    private static string Names(JsonElement element, string key, string? property = null)
    {
        if (!element.TryGetProperty(key, out var names) || names.ValueKind != JsonValueKind.Array) return "";
        return string.Join(", ", names.EnumerateArray().Select(item => property == null && item.ValueKind == JsonValueKind.String
            ? item.GetString() ?? "" : property != null ? Text(item, property) : "").Where(name => name.Length > 0));
    }
}
