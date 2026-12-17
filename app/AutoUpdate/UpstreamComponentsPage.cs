using System.Net;
using System.Text.Json;
using System.Text.RegularExpressions;
using GHelper.UI;

namespace GHelper.AutoUpdate;

internal sealed class UpstreamComponentsPage : RForm
{
    private sealed record Component(string Name, string? Repository, string? Policy, string? ReviewedCommit, string? ReleaseUrl, string? ForgeApi, bool Nightly);
    private sealed record Row(Component Component, string Status)
    {
        public override string ToString() => $"{Component.Name} · {Status}";
    }

    private static readonly Lazy<Component[]> Inventory = new(ReadInventory);
    private static Dictionary<string, string> cached = new();
    private static DateTimeOffset nextCheck;
    private readonly CancellationTokenSource lifetime = new();
    private readonly ListBox rows = new() { Dock = DockStyle.Fill, AccessibleName = "Upstream components", IntegralHeight = false };
    private readonly Label info = new GHelper.UI.CosmicLabel() { Dock = DockStyle.Bottom, Height = 64, AutoEllipsis = true };

    internal UpstreamComponentsPage(HttpClient client)
    {
        Text = "Upstream components";
        ClientSize = new Size(490, 420);
        var check = new RButton { Text = "Check official releases", Dock = DockStyle.Bottom, Height = 38, Font = CosmicTypography.Command };
        Controls.Add(rows);
        Controls.Add(info);
        Controls.Add(check);
        rows.SelectedIndexChanged += (_, _) => Describe();
        FillRows();
        var token = lifetime.Token;
        check.Click += async (_, _) =>
        {
            if (BackgroundActivity.DownloadsDeferred)
            {
                info.Text = "Release checks are deferred by Background Activity.";
                return;
            }
            if (DateTimeOffset.UtcNow < nextCheck)
            {
                info.Text = "Release results are cached for 15 minutes.";
                return;
            }
            check.Enabled = false;
            nextCheck = DateTimeOffset.UtcNow.AddMinutes(15);
            try
            {
                var results = new Dictionary<string, string>();
                foreach (var item in Inventory.Value)
                {
                    token.ThrowIfCancellationRequested();
                    if (BackgroundActivity.DownloadsDeferred) break;
                    if (item.Repository == null && item.ForgeApi == null) continue;
                    info.Text = $"Checking {item.Name}…";
                    results[item.Name] = await ReadReleaseAsync(client, item, token);
                }
                if (token.IsCancellationRequested || IsDisposed) return;
                cached = results;
                FillRows();
            }
            catch (OperationCanceledException) when (token.IsCancellationRequested) { }
            finally
            {
                if (!IsDisposed && !token.IsCancellationRequested) check.Enabled = true;
            }
        };
        Disposed += (_, _) => { lifetime.Cancel(); lifetime.Dispose(); };
    }

    private void FillRows()
    {
        int selected = Math.Max(0, rows.SelectedIndex);
        rows.Items.Clear();
        foreach (var item in Inventory.Value)
            rows.Items.Add(new Row(item, cached.GetValueOrDefault(item.Name) ??
                (item.Repository != null || item.ForgeApi != null ? "Release unchecked" : "Separate release source")));
        if (rows.Items.Count > 0) rows.SelectedIndex = Math.Min(selected, rows.Items.Count - 1);
    }

    private void Describe()
    {
        if (rows.SelectedItem is not Row row) return;
        var item = row.Component;
        info.Text = item.Policy + Environment.NewLine + (item.ReleaseUrl ?? item.Repository) +
            (item.ReviewedCommit != null ? " · Reviewed " + item.ReviewedCommit[..8] : "");
    }

    private static Component[] ReadInventory()
    {
        using var resource = typeof(UpstreamComponentsPage).Assembly.GetManifestResourceStream("WinXotic.UpstreamComponents.json")!;
        return JsonSerializer.Deserialize<Component[]>(resource, new JsonSerializerOptions { PropertyNameCaseInsensitive = true }) ?? [];
    }

    private static async Task<string> ReadReleaseAsync(HttpClient client, Component item, CancellationToken token)
    {
        string endpoint;
        if (item.ForgeApi is { } forge)
        {
            endpoint = forge + "/latest";
        }
        else if (item.Repository is { } repo && Regex.IsMatch(repo, @"\A[A-Za-z0-9_.-]+/[A-Za-z0-9_.-]+\z"))
        {
            endpoint = $"https://api.github.com/repos/{repo}/releases/latest";
        }
        else return "Review repository";
        using var deadline = CancellationTokenSource.CreateLinkedTokenSource(token);
        deadline.CancelAfter(TimeSpan.FromSeconds(5));
        try
        {
            using var response = await client.GetAsync(endpoint,
                HttpCompletionOption.ResponseHeadersRead, deadline.Token);
            if (response.StatusCode == HttpStatusCode.NotFound)
                return item.Nightly ? await ReadNightlyAsync(client, item.ForgeApi!, deadline.Token) : "No stable release";
            if (response.StatusCode != HttpStatusCode.OK) return "Release information unavailable";
            await using var body = await response.Content.ReadAsStreamAsync(deadline.Token);
            using var json = await JsonDocument.ParseAsync(body, cancellationToken: deadline.Token);
            if (json.RootElement.TryGetProperty("tag_name", out var field) &&
                field.ValueKind == JsonValueKind.String && field.GetString() is { Length: > 0 and < 80 } tag)
                return "Latest stable " + tag + (item.Nightly ? " · " + await ReadNightlyAsync(client, item.ForgeApi!, deadline.Token) : "");
        }
        catch (Exception ex) when (!token.IsCancellationRequested && ex is HttpRequestException or IOException or JsonException or OperationCanceledException) { }
        return "Release information unavailable";
    }
    private static async Task<string> ReadNightlyAsync(HttpClient client, string endpoint, CancellationToken token)
    {
        using var response = await client.GetAsync(endpoint + "?limit=12", HttpCompletionOption.ResponseHeadersRead, token);
        if (response.StatusCode != HttpStatusCode.OK) return "Nightly unavailable";
        await using var body = await response.Content.ReadAsStreamAsync(token);
        using var document = await JsonDocument.ParseAsync(body, cancellationToken: token);
        if (document.RootElement.ValueKind != JsonValueKind.Array) return "Nightly unavailable";
        foreach (var release in document.RootElement.EnumerateArray())
        {
            if (release.TryGetProperty("draft", out var draft) && draft.ValueKind == JsonValueKind.True) continue;
            if (release.TryGetProperty("tag_name", out var field) && field.ValueKind == JsonValueKind.String &&
                field.GetString() is { Length: < 80 } tag && tag.StartsWith("nightly-", StringComparison.Ordinal))
                return "Nightly " + tag;
        }
        return "Nightly unavailable";
    }
}
