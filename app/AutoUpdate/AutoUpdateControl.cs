using System.Diagnostics;
using System.Net;
using System.Net.Http.Headers;
using System.Security.Cryptography;
using System.Text.Json;
using System.Text.RegularExpressions;
using GHelper.UI;
using Microsoft.Win32;

namespace GHelper.AutoUpdate;

public sealed class AutoUpdateControl
{
    private const string Repository = "ItzReallyExotic/WinXotic-Genesis";
    private const string AutoCheck = "exotic_update_check";
    private const string SkippedVersion = "exotic_update_skipped_version";
    private const string AutoDownload = "exotic_update_download";
    private const string PreviewChannel = "exotic_update_preview";
    private static readonly Uri ReleaseApi = new($"https://api.github.com/repos/{Repository}/releases?per_page=10");
    private static readonly string StageRoot = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "WinXotic", "Updates");
    private readonly SettingsForm owner;
    private readonly HttpClient client = new(new HttpClientHandler { AllowAutoRedirect = false }) { Timeout = TimeSpan.FromMinutes(4) };
    private readonly System.Windows.Forms.Timer scheduler = new() { Interval = 30_000 };
    private readonly CancellationTokenSource lifetime = new();
    private DateTimeOffset nextCheck;
    private DateTimeOffset nextDownload;
    private EntityTagHeaderValue? etag;
    private Candidate[] catalog = [];
    private bool hasChecked, busy;
    private string message = "Check the official WinXotic Genesis release channel.";
    private string? staged;
    private event Action? Changed;

    internal sealed record Candidate(string Tag, Version Version, bool Preview, Uri Notes, Uri Download, string Digest, long Bytes, string File);

    public AutoUpdateControl(SettingsForm settings)
    {
        owner = settings;
        client.DefaultRequestHeaders.UserAgent.ParseAdd("WinXoticGenesis-Update/1");
        client.DefaultRequestHeaders.Accept.ParseAdd("application/vnd.github+json");
        owner.SetVersionLabel(WinXoticVersion.Display);
        scheduler.Tick += async (_, _) =>
        {
            if (busy || BackgroundActivity.DownloadsDeferred) return;
            if (AppConfig.IsNotFalse(AutoCheck) && DateTimeOffset.UtcNow >= nextCheck)
                await RunAsync(CheckAsync);
            else if (AppConfig.Is(AutoDownload) && Selected != null && staged == null && DateTimeOffset.UtcNow >= nextDownload)
                await RunAsync(DownloadAsync);
        };
        owner.HandleCreated += (_, _) => scheduler.Start();
        if (owner.IsHandleCreated) scheduler.Start();
        owner.Disposed += (_, _) =>
        {
            scheduler.Dispose();
            lifetime.Cancel();
            client.Dispose();
        };
    }

    public void Update()
    {
        using var page = new RForm { Text = "Exotic Update", ClientSize = new Size(460, 510) };
        var panel = new FlowLayoutPanel { Dock = DockStyle.Fill, FlowDirection = FlowDirection.TopDown,
            WrapContents = false, AutoScroll = true, Padding = new Padding(12) };
        HiddenScrollbars.Attach(panel);
        page.Controls.Add(panel);
        RButton Button(string title, Action action)
        {
            var button = new RButton { Text = title, Height = 36, Width = 395, Font = CosmicTypography.Command };
            button.Click += (_, _) => action();
            panel.Controls.Add(button);
            return button;
        }
        void Setting(string key, string title, bool defaultOn = false)
        {
            var button = Button("", () =>
            {
                bool value = defaultOn ? AppConfig.IsNotFalse(key) : AppConfig.Is(key);
                AppConfig.Set(key, value ? 0 : 1);
                Changed?.Invoke();
            });
            Changed += SetCaption;
            page.Disposed += (_, _) => Changed -= SetCaption;
            SetCaption();
            void SetCaption() => button.Text = title + ( (defaultOn ? AppConfig.IsNotFalse(key) : AppConfig.Is(key)) ? " · On" : " · Off");
        }

        var summary = new GHelper.UI.CosmicLabel { Width = 395, Height = 78, AutoEllipsis = true, Font = CosmicTypography.Command };
        panel.Controls.Add(summary);
        var check = Button("Check for updates", async () => await RunAsync(CheckAsync));
        Setting(AutoCheck, "Automatic checks", defaultOn: true);
        Setting(AutoDownload, "Automatic downloads");
        var channel = Button("", () =>
        {
            AppConfig.Set(PreviewChannel, AppConfig.Is(PreviewChannel) ? 0 : 1);
            staged = null;
            ResetStatus();
        });
        var notes = Button("View release notes", () => Open(Selected?.Notes.AbsoluteUri ?? $"https://github.com/{Repository}/releases/latest"));
        var skip = Button("", () =>
        {
            AppConfig.Set(SkippedVersion, Skipped.Length != 0 ? "" : Selected?.Tag ?? "");
            staged = null;
            ResetStatus();
        });
        var download = Button("Download update", async () => await RunAsync(DownloadAsync));
        var folder = Button("Open verified download folder", () => { if (staged != null) Open(Path.GetDirectoryName(staged)!); });
        var install = Button("Run verified installer", async () => await RunAsync(StartInstallerAsync));
        Button("Upstream components", () =>
        {
            using var components = new UpstreamComponentsPage(client);
            ScreenNavigation.Show(page, components);
        });
        var details = new GHelper.UI.CosmicLabel { Width = 395, Height = 60, Text =
            "Installer downloads require a trusted WinXotic Genesis publisher signature. Portable ZIPs are checksum-verified and staged for manual use." };
        panel.Controls.Add(details);
        void Refresh()
        {
            if (page.IsDisposed) return;
            summary.Text = WinXoticVersion.Display + Environment.NewLine +
                (Selected is { } item ? $"Available {item.Tag} · {(Installed() ? "Windows setup" : "Portable ZIP")}" : "Available version checked against this build") +
                Environment.NewLine + message;
            channel.Text = AppConfig.Is(PreviewChannel) ? "Channel · Stable and previews" : "Channel · Stable";
            check.Enabled = !busy;
            skip.Text = Skipped.Length != 0 ? $"Show {Skipped} again" : Selected is { } candidate ? $"Skip {candidate.Tag}" : "Skip version";
            skip.Enabled = !busy && (Selected != null || Skipped.Length != 0);
            download.Enabled = !busy && Selected != null;
            folder.Enabled = !busy && staged != null;
            install.Enabled = !busy && staged?.EndsWith(".exe", StringComparison.OrdinalIgnoreCase) == true;
        }
        Changed += Refresh;
        try
        {
            Refresh();
            ScreenNavigation.Show(owner, page);
        }
        finally { Changed -= Refresh; }
    }

    private static string Skipped => AppConfig.GetString(SkippedVersion, "");
    private Candidate? Selected => catalog.FirstOrDefault(item =>
        item.Tag != Skipped && (!item.Preview || AppConfig.Is(PreviewChannel)) && IsNewer(item, WinXoticVersion.Number));

    private static bool Installed()
    {
        const string directory = @"Software\Microsoft\Windows\CurrentVersion\Uninstall\";
        foreach (string id in new[] { "WinXotic.Genesis_is1", "WinXotic.Desktop_is1", "WinXotic.Desktop.Preview_is1" })
        {
            using var key = Registry.CurrentUser.OpenSubKey(directory + id);
            if (key?.GetValue("InstallLocation") is string path && !string.IsNullOrWhiteSpace(path) &&
                Path.TrimEndingDirectorySeparator(path).Equals(Path.TrimEndingDirectorySeparator(Application.StartupPath), StringComparison.OrdinalIgnoreCase))
                return true;
        }
        return false;
    }

    private void ResetStatus()
    {
        message = Selected is { } candidate ? $"Official release {candidate.Tag} is available."
            : hasChecked ? "No newer release on this channel." : "Check the official WinXotic Genesis release channel.";
        if (!owner.IsDisposed) owner.SetVersionLabel(Selected == null ? WinXoticVersion.Display : WinXoticVersion.Display + " · Update available");
        Changed?.Invoke();
    }

    private async Task RunAsync(Func<CancellationToken, Task> operation)
    {
        if (busy || lifetime.IsCancellationRequested) return;
        busy = true;
        Changed?.Invoke();
        try { await operation(lifetime.Token); }
        catch (OperationCanceledException) when (lifetime.IsCancellationRequested) { }
        catch (Exception ex) when (ex is HttpRequestException or IOException or JsonException or OperationCanceledException or UnauthorizedAccessException)
        {
            message = ex is OperationCanceledException ? "The release server timed out. Try again later." : ex.Message;
        }
        finally
        {
            busy = false;
            if (!owner.IsDisposed) Changed?.Invoke();
        }
    }

    private async Task CheckAsync(CancellationToken token)
    {
        nextCheck = DateTimeOffset.UtcNow.AddHours(8);
        using var request = new HttpRequestMessage(HttpMethod.Get, ReleaseApi);
        if (etag != null) request.Headers.IfNoneMatch.Add(etag);
        using var response = await client.SendAsync(request, HttpCompletionOption.ResponseHeadersRead, token);
        if (response.StatusCode == HttpStatusCode.NotModified) { ResetStatus(); return; }
        if (response.StatusCode is HttpStatusCode.Forbidden or HttpStatusCode.TooManyRequests)
            throw new IOException("GitHub paused release checks. Try again later.");
        response.EnsureSuccessStatusCode();
        using var content = await response.Content.ReadAsStreamAsync(token);
        using var json = await JsonDocument.ParseAsync(content, cancellationToken: token);
        string? previous = Selected?.Tag;
        catalog = ReadCatalog(json.RootElement, Installed());
        etag = response.Headers.ETag;
        hasChecked = true;
        if (previous != Selected?.Tag) staged = null;
        ResetStatus();
        if (Selected != null && AppConfig.Is(AutoDownload) && staged == null && !BackgroundActivity.DownloadsDeferred)
            await DownloadAsync(token);
    }

    internal static Candidate[] ReadCatalog(JsonElement list, bool installed)
    {
        var candidates = new List<Candidate>();
        foreach (var release in list.EnumerateArray())
        {
            string tag = release.GetProperty("tag_name").GetString() ?? "";
            if (!TryVersion(tag, out var version, out bool preview) || release.GetProperty("draft").GetBoolean()) continue;
            preview |= release.GetProperty("prerelease").GetBoolean();
            string file = installed ? $"WinXotic-Genesis-Setup-{tag}.exe" : $"WinXotic-Genesis-Portable-{tag}.zip";
            var assetUrl = new Uri($"https://github.com/{Repository}/releases/download/{tag}/{file}");
            foreach (var asset in release.GetProperty("assets").EnumerateArray())
            {
                if (asset.GetProperty("name").GetString() != file ||
                    asset.GetProperty("browser_download_url").GetString() != assetUrl.AbsoluteUri ||
                    !asset.TryGetProperty("digest", out var value)) continue;
                string digest = value.GetString() ?? "";
                long size = asset.GetProperty("size").GetInt64();
                if (size is <= 0 or > 1_500_000_000 || !Regex.IsMatch(digest, "^sha256:[0-9a-fA-F]{64}$")) continue;
                candidates.Add(new(tag, version, preview, new Uri($"https://github.com/{Repository}/releases/tag/{tag}"),
                    assetUrl, digest[7..], size, file));
                break;
            }
        }
        candidates.Sort((left, right) => Compare(right.Tag, left.Tag));
        return candidates.ToArray();
    }

    private static bool IsNewer(Candidate candidate, string current)
    {
        string tag = "v" + current.Split('+')[0];
        return TryVersion(tag, out _, out _) && Compare(candidate.Tag, tag) > 0;
    }

    private static int Compare(string left, string right)
    {
        TryVersion(left, out var a, out bool leftPreview);
        TryVersion(right, out var b, out bool rightPreview);
        int result = a.CompareTo(b);
        if (result != 0) return result;
        if (leftPreview != rightPreview) return leftPreview ? -1 : 1;
        if (!leftPreview) return 0;
        var lp = left[(left.IndexOf('-') + 1)..].Split('.');
        var rp = right[(right.IndexOf('-') + 1)..].Split('.');
        for (int index = 0; index < Math.Min(lp.Length, rp.Length); index++)
        {
            bool ln = lp[index].All(char.IsAsciiDigit);
            bool rn = rp[index].All(char.IsAsciiDigit);
            if (ln != rn) return ln ? -1 : 1;
            result = ln ? lp[index].Length.CompareTo(rp[index].Length) : 0;
            if (result == 0) result = string.CompareOrdinal(lp[index], rp[index]);
            if (result != 0) return result;
        }
        return lp.Length.CompareTo(rp.Length);
    }
    private static bool TryVersion(string value, out Version version, out bool preview)
    {
        var match = Regex.Match(value, @"^v(0|[1-9]\d*)\.(0|[1-9]\d*)\.(0|[1-9]\d*)(-[0-9A-Za-z]+(?:[.-][0-9A-Za-z]+)*)?$");
        preview = match.Success && match.Groups[4].Success;
        version = new Version(0, 0, 0);
        return match.Success && Version.TryParse(string.Join(".", match.Groups[1].Value, match.Groups[2].Value,
            match.Groups[3].Value), out version!);
    }

    private async Task DownloadAsync(CancellationToken token)
    {
        if (Selected is not { } update) return;
        nextDownload = DateTimeOffset.UtcNow.AddMinutes(30);
        if (BackgroundActivity.DownloadsDeferred) { message = "Downloads are deferred by Background Activity."; return; }
        string directory = Path.Combine(StageRoot, update.Tag);
        Directory.CreateDirectory(directory);
        string destination = Path.Combine(directory, update.File);
        string partial = Path.Combine(directory, Guid.NewGuid() + (update.File.EndsWith(".exe", StringComparison.OrdinalIgnoreCase) ? ".part.exe" : ".part"));
        message = "Downloading the official release asset…";
        Changed?.Invoke();
        try
        {
            if (File.Exists(destination) && await CheckFile(destination, update, token))
            {
                await VerifyPublisherAsync(destination, update, token);
                staged = destination;
                message = "Verified download available.";
                return;
            }
            using var downloadActivity = BackgroundActivity.TrackDownload();
            using (var response = await OpenAsset(update.Download, token))
            {
                response.EnsureSuccessStatusCode();
                using var source = await response.Content.ReadAsStreamAsync(token);
                await using var target = new FileStream(partial, FileMode.CreateNew, FileAccess.Write, FileShare.None, 64 * 1024, true);
                var buffer = new byte[64 * 1024];
                long bytes = 0;
                long lastProgress = Environment.TickCount64;
                for (int count; (count = await source.ReadAsync(buffer, token)) != 0;)
                {
                    bytes += count;
                    if (bytes > update.Bytes || BackgroundActivity.DownloadsDeferred)
                        throw new IOException(bytes > update.Bytes ? "The download exceeded its published size." : "Download deferred by Background Activity.");
                    await target.WriteAsync(buffer.AsMemory(0, count), token);
                    long now = Environment.TickCount64;
                    if (now - lastProgress >= 250)
                    {
                        lastProgress = now;
                        message = $"Downloading {update.Tag} · {(double)bytes / update.Bytes:P0}";
                        if (!owner.IsDisposed) Changed?.Invoke();
                    }
                }
            }
            if (!await CheckFile(partial, update, token)) throw new IOException("The download did not match GitHub’s published SHA-256 and size.");
            await VerifyPublisherAsync(partial, update, token);
            File.Move(partial, destination, overwrite: true);
            downloadActivity.Complete();
            staged = destination;
            message = "Download verified. Open the folder to continue.";
        }
        finally { if (File.Exists(partial)) File.Delete(partial); }
    }

    private async Task StartInstallerAsync(CancellationToken token)
    {
        if (Selected is not { } candidate || staged is not { } path ||
            !candidate.File.EndsWith(".exe", StringComparison.OrdinalIgnoreCase)) return;
        if (BackgroundActivity.Gameplay || Library.ExoticSaveSync.DuringGame || Library.ExoticSaveSync.TransferActive)
            throw new IOException("Close the current game or stream and wait for any save transfer before running the installer.");
        // Hold the file open without write or delete sharing until Windows opens the installer.
        using var locked = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read);
        if (!await CheckFile(path, candidate, token))
            throw new IOException("The staged installer no longer matches the official release.");
        await VerifyPublisherAsync(path, candidate, token);
        token.ThrowIfCancellationRequested();
        if (BackgroundActivity.Gameplay || Library.ExoticSaveSync.DuringGame || Library.ExoticSaveSync.TransferActive)
            throw new IOException("Close the current game or stream and wait for any save transfer before running the installer.");
        try { Process.Start(new ProcessStartInfo(path) { UseShellExecute = true })?.Dispose(); }
        catch (System.ComponentModel.Win32Exception ex) { throw new IOException("Windows could not start the verified installer.", ex); }
    }
    private static async Task VerifyPublisherAsync(string path, Candidate candidate, CancellationToken token)
    {
        if (candidate.File.EndsWith(".exe", StringComparison.OrdinalIgnoreCase))
            await Task.Run(() => UpdatePublisher.VerifyInstaller(path), token);
    }
    private async Task<HttpResponseMessage> OpenAsset(Uri uri, CancellationToken token)
    {
        for (int hop = 0; hop < 4; hop++)
        {
            if (uri.Scheme != "https" || !uri.IsDefaultPort || uri.UserInfo.Length != 0 ||
                uri.Host is not ("github.com" or "release-assets.githubusercontent.com" or "objects.githubusercontent.com"))
                throw new IOException("GitHub redirected to an unapproved download location.");
            var response = await client.GetAsync(uri, HttpCompletionOption.ResponseHeadersRead, token);
            if ((int)response.StatusCode is not (301 or 302 or 303 or 307 or 308)) return response;
            var location = response.Headers.Location;
            response.Dispose();
            if (location == null) break;
            uri = new Uri(uri, location);
        }
        throw new IOException("GitHub asset redirect failed.");
    }

    private static async Task<bool> CheckFile(string path, Candidate candidate, CancellationToken token)
    {
        await using var file = File.OpenRead(path);
        return file.Length == candidate.Bytes && Convert.ToHexString(await SHA256.HashDataAsync(file, token))
            .Equals(candidate.Digest, StringComparison.OrdinalIgnoreCase);
    }

    private static void Open(string target)
    {
        try { Process.Start(new ProcessStartInfo(target) { UseShellExecute = true })?.Dispose(); }
        catch (Exception ex) when (ex is InvalidOperationException or System.ComponentModel.Win32Exception)
        { Logger.WriteLine("Unable to open update location: " + ex.Message); }
    }
}
