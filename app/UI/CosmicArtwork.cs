using Microsoft.Win32;
using System.Net.Http.Headers;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;

namespace GHelper.UI;

internal static class CosmicArtwork
{
    internal enum Kind { Cover, Banner, Logo }
    internal sealed record Choice(string Title, string Source, string? Preview = null)
    {
        public override string ToString() => Title;
    }

    private sealed record Game(int Id, string Title);
    private static readonly object CacheWrite = new();
    private const int MaxImageBytes = 15 * 1024 * 1024;
    private static readonly HttpClient Client = new(new HttpClientHandler { AllowAutoRedirect = false })
    {
        Timeout = TimeSpan.FromSeconds(10)
    };
    private static string Cache => Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
        "WinXotic", "Artwork");

    internal static bool HasProviderKey => !string.IsNullOrWhiteSpace(Environment.GetEnvironmentVariable("STEAMGRIDDB_API_KEY"));

    internal static Task<int?> IdentifySteamAppAsync(string executable, string title, CancellationToken ct) => Task.Run(() =>
    {
        if (SteamId(executable) is int id) return id;
        var root = Registry.GetValue(@"HKEY_CURRENT_USER\Software\Valve\Steam", "SteamPath", null) as string;
        return string.IsNullOrWhiteSpace(root)
            ? (int?)null
            : FindSteamGames(root, executable, title, true, ct).FirstOrDefault()?.Id;
    }, ct);

    private static int? SteamId(string game) =>
        Uri.TryCreate(game, UriKind.Absolute, out var uri) && uri.Scheme == "steam" &&
        uri.Host is "rungameid" or "run" && int.TryParse(uri.AbsolutePath.TrimStart('/'), out int id) && id > 0
            ? id : null;

    internal static string Slots(string executable, Kind kind)
    {
        string hash = Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(executable.ToUpperInvariant())));
        return Path.Combine(Cache, hash, kind + ".png");
    }

    internal static Task<Image?> ReadCachedAsync(string executable, Kind kind, CancellationToken ct) => Task.Run(() =>
    {
        string path = Slots(executable, kind);
        if (!File.Exists(path) && kind == Kind.Cover) path = GeneratedRecompCover(executable);
        if (!File.Exists(path)) return null;
        try
        {
            if (new FileInfo(path).Length > MaxImageBytes)
                throw new InvalidDataException("Cached image exceeds the size limit.");
            return Decode(File.ReadAllBytes(path));
        }
        catch (Exception ex) when (ex is IOException or ArgumentException or UnauthorizedAccessException or InvalidDataException)
        { Logger.WriteLine($"Cached {kind} image could not be decoded: {ex.GetType().Name}"); return null; }
    }, ct);

    internal static async Task<Image?> ReadThumbnailAsync(string executable, Kind kind, int maxSize, CancellationToken ct)
    {
        using var image = await ReadCachedAsync(executable, kind, ct).ConfigureAwait(false);
        if (image == null) return null;
        ct.ThrowIfCancellationRequested();
        double scale = Math.Min(1, maxSize / (double)Math.Max(image.Width, image.Height));
        return new Bitmap(image, Math.Max(1, (int)Math.Round(image.Width * scale)),
            Math.Max(1, (int)Math.Round(image.Height * scale)));
    }

    internal static async Task<IReadOnlyList<Choice>> SearchAsync(string executable, string query, Kind kind,
        bool exact, CancellationToken ct)
    {
        query = query.Trim();
        if (query.Length == 0) return [];
        var choices = await Task.Run(() =>
        {
            var root = Registry.GetValue(@"HKEY_CURRENT_USER\Software\Valve\Steam", "SteamPath", null) as string;
            if (SteamId(executable) is int id) return new List<Choice> { SteamChoice(root, new Game(id, query), kind) };
            if (string.IsNullOrWhiteSpace(root)) return new List<Choice>();
            return FindSteamGames(root, executable, query, exact, ct).Select(game => SteamChoice(root, game, kind)).ToList();
        }, ct).ConfigureAwait(false);
        if (SteamId(executable) is int steamId && choices.All(choice => !Path.IsPathFullyQualified(choice.Source)))
        {
            try
            {
                if (await ReadSteamArtworkAsync(steamId, query, kind, ct).ConfigureAwait(false) is { } current)
                    choices.Insert(0, current);
            }
            catch (Exception ex) when (!ct.IsCancellationRequested && ex is HttpRequestException or IOException or JsonException or TaskCanceledException)
            {
                Logger.WriteLine("Steam artwork lookup: " + ex.GetType().Name);
            }
        }
        if (!HasProviderKey) return choices;

        string key = Environment.GetEnvironmentVariable("STEAMGRIDDB_API_KEY")!.Trim();
        JsonDocument gamesJson;
        try { gamesJson = await RequestJson($"search/autocomplete/{Uri.EscapeDataString(query)}", key, ct); }
        catch (Exception ex) when (choices.Count > 0 && !ct.IsCancellationRequested && ex is HttpRequestException or IOException)
        { return choices; }
        using var search = gamesJson;
        var games = gamesJson.RootElement.GetProperty("data").EnumerateArray()
            .Select(item => new Game(item.GetProperty("id").GetInt32(), item.GetProperty("name").GetString() ?? "Unknown game"))
            .Where(game => !exact || Normalize(game.Title) == Normalize(query)).Take(5).ToArray();
        if (exact && games.Length != 1) return choices;
        string endpoint = kind switch { Kind.Cover => "grids", Kind.Banner => "heroes", _ => "logos" };
        string filters = kind == Kind.Cover ? "&dimensions=600x900,660x930,342x482" : "";
        string mimes = kind == Kind.Logo ? "" : "&mimes=image/jpeg,image/png";
        foreach (var game in games)
        {
            using var artJson = await RequestJson($"{endpoint}/game/{game.Id}?types=static&nsfw=false&humor=false{mimes}{filters}",
                key, ct);
            int number = 0;
            foreach (var item in artJson.RootElement.GetProperty("data").EnumerateArray().Take(exact ? 1 : 5))
            {
                string? url = item.GetProperty("url").GetString();
                if (url == null) continue;
                string? thumb = item.TryGetProperty("thumb", out var preview) ? preview.GetString() : null;
                choices.Add(new Choice($"{game.Title} · SteamGridDB {++number}", url, thumb));
            }
        }
        return choices;
    }

    private static async Task<Choice?> ReadSteamArtworkAsync(int id, string title, Kind kind, CancellationToken token)
    {
        string request = JsonSerializer.Serialize(new
        {
            ids = new[] { new { appid = id } },
            data_request = new { include_assets = true },
            context = new { language = "english", country_code = "US" }
        });
        string endpoint = "https://api.steampowered.com/IStoreBrowseService/GetItems/v1/?input_json=" + Uri.EscapeDataString(request);
        using var response = await Client.GetAsync(endpoint, token).ConfigureAwait(false);
        response.EnsureSuccessStatusCode();
        using var body = JsonDocument.Parse(await response.Content.ReadAsByteArrayAsync(token).ConfigureAwait(false));
        if (!body.RootElement.TryGetProperty("response", out var result) ||
            !result.TryGetProperty("store_items", out var games) ||
            games.GetArrayLength() == 0 || !games[0].TryGetProperty("assets", out var assets)) return null;
        string field = kind switch { Kind.Cover => "library_capsule", Kind.Banner => "library_hero", _ => "library_logo" };
        if (!assets.TryGetProperty(field, out var image) || !assets.TryGetProperty("asset_url_format", out var format)) return null;
        string? filename = image.GetString();
        string? template = format.GetString();
        if (string.IsNullOrWhiteSpace(filename) || template?.StartsWith($"steam/apps/{id}/", StringComparison.Ordinal) != true) return null;
        string url = "https://shared.akamai.steamstatic.com/store_item_assets/" + template.Replace("${FILENAME}", filename);
        return new Choice($"{title} · Steam", url);
    }

    internal static async Task<Image> PreviewAsync(Choice choice, CancellationToken ct)
    {
        byte[] bytes = await ReadSourceAsync(choice.Preview ?? choice.Source, ct).ConfigureAwait(false);
        return await Task.Run(() => Decode(bytes), ct);
    }

    internal static async Task SaveAsync(string executable, Kind kind, string source, CancellationToken ct, bool replace = true)
    {
        byte[] bytes = await ReadSourceAsync(source, ct).ConfigureAwait(false);
        await Task.Run(() =>
        {
            using var image = Decode(bytes);
            string path = Slots(executable, kind);
            Directory.CreateDirectory(Path.GetDirectoryName(path)!);
            string temporary = path + "." + Guid.NewGuid().ToString("N") + ".tmp";
            try
            {
                image.Save(temporary, System.Drawing.Imaging.ImageFormat.Png);
                ct.ThrowIfCancellationRequested();
                try { lock (CacheWrite) File.Move(temporary, path, replace); }
                catch (IOException) when (!replace && File.Exists(path)) { }
            }
            finally { File.Delete(temporary); }
        }, ct);
    }

    internal static async Task<bool> RepairInvalidAsync(string path, string source, CancellationToken token)
    {
        byte[] replacement = await ReadSourceAsync(source, token).ConfigureAwait(false);
        return await Task.Run(() =>
        {
            using var image = Decode(replacement);
            string stage = path + "." + Guid.NewGuid().ToString("N") + ".tmp";
            string original = path + "." + Guid.NewGuid().ToString("N") + ".invalid";
            try
            {
                image.Save(stage, System.Drawing.Imaging.ImageFormat.Png);
                lock (CacheWrite)
                {
                    token.ThrowIfCancellationRequested();
                    if (!File.Exists(path)) return false;
                    try
                    {
                        var info = new FileInfo(path);
                        if (info.Length <= MaxImageBytes)
                        {
                            using var current = Decode(File.ReadAllBytes(path));
                            return false;
                        }
                    }
                    catch (ArgumentException) { }
                    catch (InvalidDataException) { }
                    WinXoticHealth.Report("Artwork cache", "Recovering", "Replacing an invalid cached image");
                    File.Replace(stage, path, original);
                    try
                    {
                        using var verified = Decode(File.ReadAllBytes(path));
                        if (verified.Size != image.Size) throw new InvalidDataException("Reopened artwork dimensions changed.");
                    }
                    catch
                    {
                        File.Replace(original, path, null);
                        throw;
                    }
                    WinXoticHealth.Report("Artwork cache", "Recovered", "Replacement decoded from committed cache; original retained");
                    return true;
                }
            }
            finally { File.Delete(stage); }
        }, token).ConfigureAwait(false);
    }

    private static string GeneratedRecompCover(string executable) => Path.Combine(
        Path.GetDirectoryName(Slots(executable, Kind.Cover))!, "Recomp-generated.png");

    internal static Task GenerateRecompCoverAsync(string executable, string title, CancellationToken token) => Task.Run(() =>
    {
        token.ThrowIfCancellationRequested();
        string path = GeneratedRecompCover(executable);
        if (File.Exists(path) || File.Exists(Slots(executable, Kind.Cover))) return;
        using var cover = new Bitmap(360, 540);
        using var graphics = Graphics.FromImage(cover);
        using var background = new System.Drawing.Drawing2D.LinearGradientBrush(new Rectangle(0, 0, 360, 540),
            Color.FromArgb(15, 66, 81), Color.FromArgb(17, 10, 40), 58f);
        graphics.FillRectangle(background, 0, 0, 360, 540);
        graphics.SmoothingMode = System.Drawing.Drawing2D.SmoothingMode.AntiAlias;
        using var accent = new Pen(Color.FromArgb(123, 72, 236, 222), 2);
        graphics.DrawEllipse(accent, 81, 100, 198, 198);
        graphics.DrawEllipse(accent, 100, 119, 160, 160);
        using var icon = Icon.ExtractAssociatedIcon(executable);
        if (icon != null) graphics.DrawIcon(icon, new Rectangle(141, 160, 78, 78));
        using var face = new Font("Segoe UI", 22, FontStyle.Bold);
        using var caption = new Font("Segoe UI", 10, FontStyle.Bold);
        TextRenderer.DrawText(graphics, title, face, new Rectangle(26, 321, 308, 145), Color.White,
            TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.WordBreak |
            TextFormatFlags.EndEllipsis | TextFormatFlags.NoPrefix);
        TextRenderer.DrawText(graphics, "RECOMPILED", caption, new Rectangle(20, 475, 320, 30),
            Color.FromArgb(133, 247, 234), TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter);
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        string temporary = path + "." + Guid.NewGuid().ToString("N") + ".tmp";
        try
        {
            cover.Save(temporary, System.Drawing.Imaging.ImageFormat.Png);
            token.ThrowIfCancellationRequested();
            try { File.Move(temporary, path, overwrite: false); }
            catch (IOException) when (File.Exists(path)) { }
        }
        finally { File.Delete(temporary); }
    }, token);
    private static async Task<byte[]> ReadSourceAsync(string source, CancellationToken ct)
    {
        if (Path.IsPathFullyQualified(source))
        {
            return await Task.Run(() =>
            {
                ct.ThrowIfCancellationRequested();
                if (new FileInfo(source).Length > MaxImageBytes) throw new IOException("Choose an image under 15 MB.");
                return File.ReadAllBytes(source);
            }, ct).ConfigureAwait(false);
        }
        if (!Uri.TryCreate(source, UriKind.Absolute, out var uri) || uri.Scheme != Uri.UriSchemeHttps ||
            !(uri.Host.EndsWith(".steamgriddb.com", StringComparison.OrdinalIgnoreCase) ||
              uri.Host.EndsWith(".steamstatic.com", StringComparison.OrdinalIgnoreCase) || uri.Host == "images.igdb.com" ||
              Library.RecompiledGameDiscovery.IsStoreCover(source)))
            throw new IOException("The artwork provider returned an unsupported image URL.");

        using var response = await Client.GetAsync(uri, HttpCompletionOption.ResponseHeadersRead, ct);
        response.EnsureSuccessStatusCode();
        await using var stream = await response.Content.ReadAsStreamAsync(ct);
        using var bytes = new MemoryStream();
        byte[] buffer = new byte[32 * 1024];
        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(ct);
        timeout.CancelAfter(TimeSpan.FromSeconds(12));
        int read;
        while ((read = await stream.ReadAsync(buffer.AsMemory(), timeout.Token)) > 0)
        {
            if (bytes.Length + read > MaxImageBytes) throw new IOException("Choose an image under 15 MB.");
            bytes.Write(buffer, 0, read);
        }
        return bytes.ToArray();
    }

    private static Image Decode(byte[] bytes)
    {
        if (bytes.Length > MaxImageBytes) throw new ArgumentException("Choose an image under 15 MB.");
        using var stream = new MemoryStream(bytes);
        using var original = Image.FromStream(stream, useEmbeddedColorManagement: false, validateImageData: true);
        if (original.Width > 4096 || original.Height > 4096) throw new ArgumentException("Choose an image up to 4096 pixels per side.");
        return new Bitmap(original);
    }

    private static async Task<JsonDocument> RequestJson(string route, string key, CancellationToken ct)
    {
        using var request = new HttpRequestMessage(HttpMethod.Get, "https://www.steamgriddb.com/api/v2/" + route);
        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", key);
        using var response = await Client.SendAsync(request, ct);
        if (response.StatusCode is System.Net.HttpStatusCode.Unauthorized or System.Net.HttpStatusCode.Forbidden)
            throw new IOException("SteamGridDB did not accept the configured API key.");
        response.EnsureSuccessStatusCode();
        await using var content = await response.Content.ReadAsStreamAsync(ct);
        return await JsonDocument.ParseAsync(content, cancellationToken: ct);
    }

    private static Choice SteamChoice(string? root, Game game, Kind kind)
    {
        string name = kind switch { Kind.Cover => "library_600x900.jpg", Kind.Banner => "library_hero.jpg", _ => "logo.png" };
        if (!string.IsNullOrWhiteSpace(root))
        {
            string cache = Path.Combine(root, "appcache", "librarycache");
            string legacy = Path.Combine(cache, $"{game.Id}_{name}");
            if (File.Exists(legacy)) return new Choice($"{game.Title} · Steam cache", legacy);
            string modern = Path.Combine(cache, game.Id.ToString());
            if (Directory.Exists(modern) && Directory.EnumerateFiles(modern, name, SearchOption.AllDirectories).FirstOrDefault() is { } local)
                return new Choice($"{game.Title} · Steam cache", local);
        }
        return new Choice($"{game.Title} · Steam", $"https://cdn.cloudflare.steamstatic.com/steam/apps/{game.Id}/{name}");
    }

    private static List<Game> FindSteamGames(string root, string executable, string query, bool exact, CancellationToken ct)
    {
        string path = Path.GetFullPath(root);
        var libraries = new HashSet<string>(StringComparer.OrdinalIgnoreCase) { path };
        string libraryFile = Path.Combine(path, "steamapps", "libraryfolders.vdf");
        if (File.Exists(libraryFile))
        {
            foreach (Match match in Regex.Matches(File.ReadAllText(libraryFile), """" "path"\s*"([^"]+)" """".Trim()))
                libraries.Add(match.Groups[1].Value.Replace(@"\\", @"\"));
        }

        string term = Normalize(query);
        List<Game> matches = [];
        foreach (string directory in libraries.Select(library => Path.Combine(library, "steamapps")).Where(Directory.Exists))
        foreach (string file in Directory.EnumerateFiles(directory, "appmanifest_*.acf"))
        {
            ct.ThrowIfCancellationRequested();
            string manifest = File.ReadAllText(file);
            string Field(string key) => Regex.Match(manifest, $"\"{key}\"\\s*\"([^\"]+)\"").Groups[1].Value;
            string title = Field("name");
            string install = Field("installdir");
            if (title.Length == 0 || !int.TryParse(Field("appid"), out int id)) continue;
            var game = new Game(id, title);
            if (exact && install.Length > 0 && executable.StartsWith(Path.Combine(directory, "common", install) + Path.DirectorySeparatorChar,
                StringComparison.OrdinalIgnoreCase))
                return [game];
            string normalized = Normalize(title);
            if (exact ? normalized == term : normalized.Contains(term, StringComparison.Ordinal)) matches.Add(game);
        }
        var distinct = matches.DistinctBy(game => game.Id).Take(8).ToList();
        return exact && distinct.Count != 1 ? [] : distinct;
    }

    internal static string Normalize(string name) => new(name.Where(char.IsLetterOrDigit).Select(char.ToLowerInvariant).ToArray());
}
