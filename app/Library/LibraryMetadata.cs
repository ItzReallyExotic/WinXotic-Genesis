using GHelper.UI;
using System.Globalization;
using System.Net;
using System.Net.Http.Headers;
using System.Text.Json;
using System.Text.RegularExpressions;

namespace GHelper.Library;

internal static class LibraryMetadataProviders
{
    internal sealed record SteamTrailer(string Name, Uri Source, int AppId)
    {
        public override string ToString() => Name;
    }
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
        int? id = await CosmicArtwork.IdentifySteamAppAsync(game.MetadataIdentity, title, token).ConfigureAwait(false);
        if (id == null) return (0, default);
        using var response = await Client.GetAsync($"https://store.steampowered.com/api/appdetails?appids={id}&l=english", token).ConfigureAwait(false);
        response.EnsureSuccessStatusCode();
        using var body = JsonDocument.Parse(await response.Content.ReadAsByteArrayAsync(token).ConfigureAwait(false));
        if (!body.RootElement.TryGetProperty(id.Value.ToString(CultureInfo.InvariantCulture), out var app) ||
            !app.TryGetProperty("data", out var data)) return (0, default);
        return (id.Value, data.Clone());
    }

    internal static async Task<SteamTrailer[]> FindSteamTrailersAsync(LibraryGame game, CancellationToken token)
    {
        var (id, data) = await SteamDetailsAsync(game, game.Name, token).ConfigureAwait(false);
        return SteamTrailers(data, id).ToArray();
    }

    private static IEnumerable<SteamTrailer> SteamTrailers(JsonElement data, int appId)
    {
        if (data.ValueKind != JsonValueKind.Object || !data.TryGetProperty("movies", out var movies) ||
            movies.ValueKind != JsonValueKind.Array) yield break;
        int number = 0;
        foreach (var movie in movies.EnumerateArray())
        {
            number++;
            string direct = "";
            if (movie.TryGetProperty("mp4", out var mp4))
            {
                direct = Text(mp4, AppConfig.Get("cosmic_trailer_quality", 720) == 1080 ? "max" : "480");
                if (string.IsNullOrWhiteSpace(direct)) direct = Text(mp4, "max");
            }
            // Prefer modern adaptive delivery first; fall back to direct MP4 for older app records.
            foreach (string candidate in new[] { Text(movie, "hls_h264"), Text(movie, "dash_h264"), direct, Text(movie, "hls") })
            {
                if (!Uri.TryCreate(candidate, UriKind.Absolute, out var source) || !TrailerDownload.IsSteamVideo(source)) continue;
                string name = Text(movie, "name");
                yield return new SteamTrailer(string.IsNullOrWhiteSpace(name) ? $"Steam trailer {number}" : name, source, appId);
                break;
            }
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
