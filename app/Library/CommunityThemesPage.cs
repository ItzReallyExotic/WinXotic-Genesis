using System.Net;
using System.Text.Json;
using System.Text.RegularExpressions;
using GHelper.UI;

namespace GHelper.Library;

internal sealed class CommunityThemesPage : RForm
{
    private sealed record Theme(string Id, string Name, string Author, string License,
        int Revision = 1, string? Category = null, string? Description = null, bool Featured = false,
        DateOnly? Added = null, string? MinimumVersion = null)
    {
        internal bool Compatible => MinimumVersion == null ||
            (Version.TryParse(MinimumVersion, out var minimum) &&
             Version.TryParse(WinXoticVersion.Number.Split('-', '+')[0], out var current) && current >= minimum);
    }
    private static readonly Uri Origin = new("https://raw.githubusercontent.com/ItzReallyExotic/WinXotic-Release/main/community-themes/");
    private static readonly string Cache = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
        "WinXotic", "Themes", "catalog-v1.json");
    private static readonly HttpClient Client = new(new HttpClientHandler { AllowAutoRedirect = false }) { Timeout = TimeSpan.FromSeconds(8) };
    private readonly ListBox list = new() { Dock = DockStyle.Top, Height = 130, IntegralHeight = false, AccessibleName = "Theme catalog" };
    private readonly TextBox search = new() { Dock = DockStyle.Top, PlaceholderText = "Search community themes", AccessibleName = "Search themes" };
    private readonly Label info = new GHelper.UI.CosmicLabel() { Dock = DockStyle.Top, Height = 66, AutoEllipsis = true };
    private readonly ComboBox category = new() { Dock = DockStyle.Top, DropDownStyle = ComboBoxStyle.DropDownList, AccessibleName = "Theme category" };
    private readonly CancellationTokenSource lifetime = new();
    private readonly Dictionary<string, Dictionary<string, int>> packages = new();
    private readonly Dictionary<string, int> original = CosmicAppearance.Snapshot();
    private Theme[] themes = [];
    private bool previewing, busy;

    internal CommunityThemesPage(Action<Dictionary<string, int>> apply, Action<Dictionary<string, int>?> preview, Action<string, Dictionary<string, int>> install)
    {
        Text = "Cosmic Community";
        ClientSize = new Size(520, 480);
        var footer = new FlowLayoutPanel { Dock = DockStyle.Top, AutoSize = true, Padding = new Padding(6) };
        void Button(string title, Action command)
        {
            var button = new RButton { Text = title, AutoSize = true, MinimumSize = new Size(105, 35), Font = CosmicTypography.Command };
            button.Click += (_, _) => command();
            footer.Controls.Add(button);
        }
        void Selection(string title, Action<Theme, Dictionary<string, int>> command) =>
            Button(title, async () => await Run(async token =>
            {
                if (list.SelectedItem is not Theme theme) throw new IOException("Select a theme first.");
                var settings = await ReadTheme(theme, token);
                if (!IsDisposed && !token.IsCancellationRequested) command(theme, settings);
            }));
        Selection("Preview", (theme, values) => { previewing = true; preview(values); info.Text = $"Previewing {theme.Name}"; });
        Selection("Apply", (theme, values) => { previewing = false; preview(null); apply(values); info.Text = $"{theme.Name} applied."; });
        Selection("Install to My themes", (theme, values) => { install(theme.Name, values); info.Text = $"{theme.Name} saved to local presets."; });
        Button("Restore previous", () => { if (!busy) { previewing = false; preview(null); apply(original); info.Text = "Previous appearance restored."; } });
        Button("Refresh catalog", async () => await Run(token => LoadCatalog(true, token)));
        Controls.Add(footer);
        Controls.Add(info);
        Controls.Add(list);
        Controls.Add(category);
        Controls.Add(search);
        list.DisplayMember = nameof(Theme.Name);
        list.SelectedIndexChanged += (_, _) =>
        {
            if (list.SelectedItem is Theme theme)
                info.Text = $"{theme.Name} by {theme.Author} · {theme.License} · Revision {theme.Revision}" +
                    (theme.Compatible ? "" : $" · Requires WinXotic {theme.MinimumVersion}") +
                    (string.IsNullOrWhiteSpace(theme.Description) ? "" : Environment.NewLine + theme.Description);
        };
        search.TextChanged += (_, _) => Filter();
        category.SelectedIndexChanged += (_, _) => Filter();
        Shown += async (_, _) => await Run(token => LoadCatalog(false, token));
        Disposed += (_, _) =>
        {
            lifetime.Cancel();
            lifetime.Dispose();
            if (previewing) preview(null);
        };
    }

    private async Task Run(Func<CancellationToken, Task> operation)
    {
        if (busy) return;
        busy = true;
        try { await operation(lifetime.Token); }
        catch (Exception ex) when (ex is HttpRequestException or IOException or JsonException or OperationCanceledException or UnauthorizedAccessException)
        {
            if (!IsDisposed) info.Text = ex is OperationCanceledException ? "Theme server timed out." : ex.Message;
        }
        finally { busy = false; }
    }

    private void Filter()
    {
        string query = search.Text.Trim();
        int view = category.SelectedIndex;
        string? selectedCategory = category.SelectedItem as string;
        list.Items.Clear();
        var matching = themes.Where(theme =>
            (theme.Name.Contains(query, StringComparison.OrdinalIgnoreCase) ||
             theme.Author.Contains(query, StringComparison.OrdinalIgnoreCase) ||
             theme.Description?.Contains(query, StringComparison.OrdinalIgnoreCase) == true) &&
            (view != 1 || theme.Featured) && (view != 2 || theme.Added.HasValue) &&
            (view < 3 || theme.Category == selectedCategory));
        list.Items.AddRange((view == 2 ? matching.OrderByDescending(theme => theme.Added) :
            matching.OrderBy(theme => theme.Name, StringComparer.OrdinalIgnoreCase)).Cast<object>().ToArray());
        if (list.Items.Count > 0) list.SelectedIndex = 0;
    }

    private async Task LoadCatalog(bool refresh, CancellationToken token)
    {
        bool fresh = File.Exists(Cache) && File.GetLastWriteTimeUtc(Cache) > DateTime.UtcNow.AddDays(-1);
        bool online = false;
        if ((refresh || !fresh) && !BackgroundActivity.DownloadsDeferred)
        {
            string? pending = null;
            try
            {
                byte[] bytes = await Download("catalog.json", 48 * 1024, token);
                themes = ParseCatalog(bytes);
                Directory.CreateDirectory(Path.GetDirectoryName(Cache)!);
                pending = Cache + "." + Guid.NewGuid().ToString("N");
                await File.WriteAllBytesAsync(pending, bytes, token);
                File.Move(pending, Cache, overwrite: true);
                online = true;
            }
            catch (Exception ex) when (!token.IsCancellationRequested && ex is HttpRequestException or IOException or JsonException or OperationCanceledException or UnauthorizedAccessException)
            { Logger.WriteLine("Theme catalog unavailable: " + ex.GetType().Name); }
            finally { if (pending != null && File.Exists(pending)) File.Delete(pending); }
        }
        if (!online)
        {
            try
            {
                if (!File.Exists(Cache) || new FileInfo(Cache).Length > 48 * 1024) throw new IOException();
                themes = ParseCatalog(await File.ReadAllBytesAsync(Cache, token));
            }
            catch (Exception ex) when (ex is IOException or JsonException or UnauthorizedAccessException)
            { themes = ParseCatalog(Bundled("catalog.json")); }
        }
        if (IsDisposed || token.IsCancellationRequested) return;
        packages.Clear();
        var formerCategory = category.SelectedItem as string;
        category.Items.Clear();
        category.Items.AddRange(["All themes", "Featured", "Recently added"]);
        category.Items.AddRange(themes.Select(theme => theme.Category).OfType<string>()
            .Distinct(StringComparer.OrdinalIgnoreCase).Order(StringComparer.OrdinalIgnoreCase).Cast<object>().ToArray());
        category.SelectedIndex = Math.Max(0, formerCategory == null ? 0 : category.Items.IndexOf(formerCategory));
        if (list.Items.Count == 0) info.Text = "No community themes are available.";
    }

    private static Theme[] ParseCatalog(byte[] bytes)
    {
        using var document = JsonDocument.Parse(bytes);
        var root = document.RootElement;
        if (root.ValueKind != JsonValueKind.Object || !root.TryGetProperty("version", out var version) ||
            version.ValueKind != JsonValueKind.Number || !version.TryGetInt32(out int schema) || schema != 1 ||
            !root.TryGetProperty("themes", out var rows) || rows.ValueKind != JsonValueKind.Array || rows.GetArrayLength() > 100)
            throw new InvalidDataException("Unsupported theme catalog.");
        var themes = JsonSerializer.Deserialize<Theme[]>(rows.GetRawText(), new JsonSerializerOptions { PropertyNameCaseInsensitive = true }) ?? [];
        if (themes.Any(theme => theme == null || theme.Id == null || !Regex.IsMatch(theme.Id, "^[a-z0-9][a-z0-9-]{0,39}$") ||
            theme.Name == null || !CosmicAppearance.ValidName(theme.Name) || string.IsNullOrWhiteSpace(theme.Author) || theme.Author.Length > 64 ||
            theme.Revision < 1 || theme.Category is { Length: > 32 or 0 } || theme.Description is { Length: > 240 } ||
            (theme.MinimumVersion != null && !Version.TryParse(theme.MinimumVersion, out _)) || theme.License is not ("CC0-1.0" or "CC-BY-4.0" or "MIT")) || themes.DistinctBy(theme => theme.Id).Count() != themes.Length)
            throw new InvalidDataException("Invalid theme metadata.");
        return themes;
    }

    internal static Dictionary<string, int> Validate(byte[] bytes)
    {
        if (bytes.Length > 32768) throw new InvalidDataException("Theme settings exceed 32 KB.");
        using var json = JsonDocument.Parse(bytes);
        if (json.RootElement.ValueKind != JsonValueKind.Object) throw new InvalidDataException("Expected an appearance settings object.");
        var allowed = CosmicAppearance.Settings.ToDictionary(setting => setting.Key);
        var values = new Dictionary<string, int>();
        foreach (var entry in json.RootElement.EnumerateObject())
        {
            if (!allowed.TryGetValue(entry.Name, out var option) || entry.Value.ValueKind != JsonValueKind.Number ||
                !entry.Value.TryGetInt32(out int number) || number < option.Min || number > option.Max || !values.TryAdd(entry.Name, number))
                throw new InvalidDataException("The package contains an invalid or unsupported appearance field.");
        }
        if (values.Count == 0) throw new InvalidDataException("The package has no appearance settings.");
        return CosmicAppearance.Normalize(values);
    }

    private async Task<Dictionary<string, int>> ReadTheme(Theme theme, CancellationToken token)
    {
        if (!theme.Compatible) throw new IOException($"This theme requires WinXotic {theme.MinimumVersion}.");
        if (packages.TryGetValue(theme.Id, out var existing)) return existing;
        string name = theme.Id + ".json";
        byte[] bytes;
        try { bytes = theme.Revision == 1 ? Bundled(name) : throw new FileNotFoundException(); }
        catch (FileNotFoundException)
        {
            if (BackgroundActivity.DownloadsDeferred) throw new IOException("Theme downloads are deferred.");
            bytes = await Download(name, 32768, token);
        }
        return packages[theme.Id] = Validate(bytes);
    }

    private static byte[] Bundled(string name)
    {
        using var stream = typeof(CommunityThemesPage).Assembly.GetManifestResourceStream("WinXotic.Community." + name)
            ?? throw new FileNotFoundException("This theme is not available offline.");
        using var bytes = new MemoryStream();
        stream.CopyTo(bytes);
        return bytes.ToArray();
    }

    private static async Task<byte[]> Download(string name, int limit, CancellationToken token)
    {
        using var response = await Client.GetAsync(new Uri(Origin, name), HttpCompletionOption.ResponseHeadersRead, token);
        if (response.StatusCode != HttpStatusCode.OK) throw new IOException("Community theme data is unavailable.");
        using var input = await response.Content.ReadAsStreamAsync(token);
        using var bytes = new MemoryStream();
        var buffer = new byte[4096];
        for (int count; (count = await input.ReadAsync(buffer, token)) > 0;)
        {
            if (bytes.Length + count > limit) throw new InvalidDataException("Community theme data exceeds its size limit.");
            bytes.Write(buffer, 0, count);
        }
        return bytes.ToArray();
    }
}
