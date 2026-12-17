using System.Diagnostics;
using System.IO.Compression;
using System.Security.Cryptography;
using System.Text.RegularExpressions;
using System.Text.Json;
using Microsoft.Win32;

namespace GHelper.Streaming;

internal static class PlayStationBackend
{
    internal const string Version = "1.10.1";
    internal const string Release = "https://github.com/chiaki-ng/chiaki-ng/releases/tag/v" + Version;
    private const string Package = "https://github.com/chiaki-ng/chiaki-ng/releases/download/v" + Version +
        "/chiaki-ng-win_x64-MSYS2-portable-" + Version + ".zip";
    private const string Digest = "6ca3f5e6780608104d79345ab7755cfa77fefc33a41ae10651a874c43f54ea57";
    private const long PackageBytes = 118676648;
    private static readonly string Root = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
        "WinXotic", "ExoticPlayStation");
    private static string Installed => Path.Combine(Root, Version);
    private static readonly HttpClient Downloads = new(new HttpClientHandler { AllowAutoRedirect = false }) { Timeout = TimeSpan.FromMinutes(5) };
    private static readonly SemaphoreSlim InstallGate = new(1);

    internal static bool IsClient(string? file) => !string.IsNullOrEmpty(file) &&
        (Path.GetFileName(file).Equals("chiaki.exe", StringComparison.OrdinalIgnoreCase) ||
         Path.GetFileName(file).Equals("chiaki-ng.exe", StringComparison.OrdinalIgnoreCase)) && File.Exists(file);

    internal static bool IsManaged(string path) => Path.GetFullPath(path).StartsWith(
        Path.TrimEndingDirectorySeparator(Installed) + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase);

    internal static string? Find()
    {
        string configured = AppConfig.GetString("exotic_ps_client", "");
        if (IsClient(configured)) return configured;
        if (Directory.Exists(Installed) && FindIn(Installed) is { } managed) return managed;
        foreach (string root in new[] { Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles),
            Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Programs") })
        {
            var folder = Path.Combine(root, "chiaki-ng");
            if (Directory.Exists(folder) && FindIn(folder) is { } existing) return existing;
        }
        return null;
    }

    private static string? FindIn(string directory)
    {
        var direct = Path.Combine(directory, "chiaki.exe");
        if (IsClient(direct)) return direct;
        return Directory.EnumerateDirectories(directory).Take(40)
            .Select(path => Path.Combine(path, "chiaki.exe")).FirstOrDefault(IsClient);
    }

    internal static async Task<string> InstallAsync(CancellationToken token)
    {
        await InstallGate.WaitAsync(token);
        string? stage = null;
        try
        {
            if (Directory.Exists(Installed)) return FindIn(Installed) ?? throw new IOException("The managed Chiaki-ng folder is incomplete. Choose a working installation.");
            if (BackgroundActivity.DownloadsDeferred) throw new IOException("Downloads are deferred by Background Activity.");
            Directory.CreateDirectory(Root);
            stage = Path.Combine(Root, Guid.NewGuid().ToString("N") + ".stage");
            Directory.CreateDirectory(stage);
            string archive = Path.Combine(stage, "backend.zip");
            string payload = Path.Combine(stage, "payload");
            using (var response = await OpenPackageAsync(token))
            {
                response.EnsureSuccessStatusCode();
                await using var source = await response.Content.ReadAsStreamAsync(token);
                await using var output = new FileStream(archive, FileMode.CreateNew, FileAccess.Write, FileShare.None, 65536, true);
                var buffer = new byte[65536];
                long length = 0;
                for (int count; (count = await source.ReadAsync(buffer, token)) > 0;)
                {
                    length += count;
                    if (length > PackageBytes || BackgroundActivity.DownloadsDeferred)
                        throw new IOException("Chiaki-ng download exceeded its expected length or was deferred.");
                    await output.WriteAsync(buffer.AsMemory(0, count), token);
                }
                if (length != PackageBytes) throw new IOException("Chiaki-ng download is incomplete.");
            }
            await using (var input = File.OpenRead(archive))
                if (!Convert.ToHexString(await SHA256.HashDataAsync(input, token)).Equals(Digest, StringComparison.OrdinalIgnoreCase))
                    throw new IOException("Chiaki-ng ZIP did not match the pinned official SHA-256.");
            token.ThrowIfCancellationRequested();
            await Task.Run(() => ZipFile.ExtractToDirectory(archive, payload), token);
            token.ThrowIfCancellationRequested();
            if (FindIn(payload) == null) throw new IOException("The official archive did not contain the expected Windows GUI.");
            Directory.Move(payload, Installed);
            return FindIn(Installed)!;
        }
        finally
        {
            try { if (stage != null && Directory.Exists(stage)) Directory.Delete(stage, recursive: true); }
            catch (IOException) { Logger.WriteLine("Could not remove the Chiaki-ng staging directory."); }
            finally { InstallGate.Release(); }
        }
    }

    private static async Task<HttpResponseMessage> OpenPackageAsync(CancellationToken token)
    {
        Uri url = new(Package);
        for (int hop = 0; hop < 4; hop++)
        {
            if (url.Scheme != Uri.UriSchemeHttps || !url.IsDefaultPort || url.UserInfo.Length != 0 ||
                url.Host is not ("github.com" or "release-assets.githubusercontent.com" or "objects.githubusercontent.com"))
                throw new IOException("The official download redirected to an unexpected origin.");
            var response = await Downloads.GetAsync(url, HttpCompletionOption.ResponseHeadersRead, token);
            if ((int)response.StatusCode is not (301 or 302 or 303 or 307 or 308)) return response;
            var location = response.Headers.Location;
            response.Dispose();
            if (location == null) break;
            url = new Uri(url, location);
        }
        throw new IOException("Chiaki-ng download redirect failed.");
    }

    internal static Process Start(string client, string[] arguments, bool capture = false)
    {
        return Process.Start(BuildStart(client, arguments, capture)) ?? throw new IOException("Chiaki-ng did not start.");
    }

    internal static ProcessStartInfo BuildStart(string client, string[] arguments, bool capture = false)
    {
        if (!IsClient(client)) throw new IOException("Choose a compatible Chiaki-ng Windows executable first.");
        var info = new ProcessStartInfo(client)
        {
            UseShellExecute = false, WorkingDirectory = Path.GetDirectoryName(client)!,
            RedirectStandardOutput = capture, RedirectStandardError = capture, CreateNoWindow = capture
        };
        foreach (var argument in arguments) info.ArgumentList.Add(argument);
        return info;
    }

    private static async Task<(int Exit, string Output)> Query(string client, string[] arguments, CancellationToken token)
    {
        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(token);
        timeout.CancelAfter(TimeSpan.FromSeconds(10));
        using var child = Start(client, arguments, capture: true);
        try
        {
            var standard = child.StandardOutput.ReadToEndAsync(timeout.Token);
            var error = child.StandardError.ReadToEndAsync(timeout.Token);
            await child.WaitForExitAsync(timeout.Token);
            return (child.ExitCode, (await standard) + Environment.NewLine + (await error));
        }
        catch (OperationCanceledException)
        {
            if (!child.HasExited) child.Kill(entireProcessTree: true);
            if (token.IsCancellationRequested) throw;
            throw new TimeoutException("Chiaki-ng did not finish the request.");
        }
    }

    internal static async Task<string[]> RegisteredAsync(string client, string profile, CancellationToken token)
    {
        if (profile.Length != 0 && !ValidLabel(profile)) throw new ArgumentException("The profile name is invalid.");
        string[] args = profile.Length == 0 ? ["list"] : ["--profile", profile, "list"];
        var result = await Query(client, args, token);
        if (result.Exit != 0) throw new IOException("Chiaki-ng could not list the registered consoles for this profile.");
        return Regex.Matches(result.Output, @"(?m)^Host:[ \t]*(.+?)[ \t\r]*$")
            .Select(match => match.Groups[1].Value).Where(name => ValidLabel(name))
            .Distinct(StringComparer.Ordinal).Take(40).ToArray();
    }

    internal static async Task<string> CheckStableReleaseAsync(CancellationToken token)
    {
        if (BackgroundActivity.DownloadsDeferred) throw new IOException("Release checks are deferred during Background Activity.");
        using var request = new HttpRequestMessage(HttpMethod.Get, "https://api.github.com/repos/chiaki-ng/chiaki-ng/releases/latest");
        request.Headers.UserAgent.ParseAdd("WinXotic-ExoticPlayStation/1");
        request.Headers.Accept.ParseAdd("application/vnd.github+json");
        using var limit = CancellationTokenSource.CreateLinkedTokenSource(token);
        limit.CancelAfter(TimeSpan.FromSeconds(12));
        using var response = await Downloads.SendAsync(request, HttpCompletionOption.ResponseHeadersRead, limit.Token);
        response.EnsureSuccessStatusCode();
        await using var stream = await response.Content.ReadAsStreamAsync(limit.Token);
        using var json = await JsonDocument.ParseAsync(stream, cancellationToken: limit.Token);
        var root = json.RootElement;
        if (!root.TryGetProperty("tag_name", out var tag) || tag.ValueKind != JsonValueKind.String ||
            tag.GetString() is not { } value || !Regex.IsMatch(value, @"^v\d+\.\d+\.\d+$") ||
            !System.Version.TryParse(value[1..], out var latest))
            throw new IOException("The official backend release did not provide a recognized stable version.");
        return latest > System.Version.Parse(Version)
            ? $"Chiaki-ng {value} is available upstream. This build continues to use the verified {Version} package."
            : $"The pinned Chiaki-ng {Version} matches the latest official stable release.";
    }
    internal static bool ValidLabel(string value) => value.Length is > 0 and <= 120 && !value.Any(char.IsControl);

    internal static string[] StreamArguments(string nickname, string address, string profile, int presentation)
    {
        if (!ValidLabel(nickname) || !RemoteSettings.TryAddress(address, out address) ||
            (profile.Length != 0 && !ValidLabel(profile)))
            throw new ArgumentException("Choose a registered console nickname and a valid IP address or hostname.");
        var args = new List<string>();
        if (profile.Length > 0) args.AddRange(["--profile", profile]);
        if (presentation is >= 1 and <= 3) args.Add(presentation switch { 1 => "--fullscreen", 2 => "--zoom", _ => "--stretch" });
        args.AddRange(["--", "stream", nickname, address]);
        return args.ToArray();
    }
}
