using System.Diagnostics;
using System.IO.Compression;
using System.Net.NetworkInformation;
using System.Security.Cryptography;
using System.Text.Json;
using System.Text.RegularExpressions;

namespace GHelper.Library;

internal static class MediaDependencies
{
    private sealed record Package(string Name, string[] Executables, Func<CancellationToken, Task<Release>> Discover);
    private sealed record Release(string Version, string Url, string Sha256);
    private static readonly HttpClient Http = new() { Timeout = TimeSpan.FromSeconds(40) };
    private static readonly SemaphoreSlim Gate = new(1);
    private static readonly System.Collections.Concurrent.ConcurrentDictionary<string, string> ValidatedVersions = new();
    private static readonly string Root = Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "WinXotic", "MediaTools");
    private static readonly Package[] Packages =
    [
        new("yt-dlp", ["yt-dlp.exe"], token => GitHubReleaseAsync("yt-dlp/yt-dlp", _ => "yt-dlp.exe", token)),
        new("FFmpeg", ["ffmpeg.exe", "ffprobe.exe"], FfmpegReleaseAsync),
        new("Deno", ["deno.exe"], token => GitHubReleaseAsync("denoland/deno", _ => "deno-x86_64-pc-windows-msvc.zip", token))
    ];
    private static bool started;
    private static int idleCheckQueued;
    internal sealed class ProvisioningException(string message, Exception? cause = null) : IOException(message, cause);
    private static int generation;
    internal static int Generation => Volatile.Read(ref generation);
    internal static volatile bool Gameplay;

    static MediaDependencies() => Http.DefaultRequestHeaders.UserAgent.ParseAdd("WinXotic-MediaTools/1.0");

    internal static string? Find(string name)
    {
        var package = Packages.FirstOrDefault(item => item.Executables.Contains(name));
        if (package == null) return null;
        foreach (string suffix in new[] { "", ".previous" })
        {
            string directory = Path.Combine(Root, package.Name + suffix);
            if (!package.Executables.All(executable => File.Exists(Path.Combine(directory, executable)))) continue;
            return Path.Combine(directory, name);
        }
        return null;
    }

    internal static string Status() => string.Join("   ·   ", Packages.Select(package =>
    {
        if (ValidatedVersions.TryGetValue(package.Name, out string? validated)) return $"{package.Name}: {validated} (validated)";
        string? path = Find(package.Executables[0]);
        return package.Name + ": " + (path != null
            ? Version(Path.GetDirectoryName(path)!) ?? "found, awaiting validation" : "checked on demand");
    }));

    internal static async Task CheckInstalledAsync(CancellationToken token)
    {
        await Gate.WaitAsync(token).ConfigureAwait(false);
        try
        {
            foreach (var package in Packages)
            {
                var tools = await ResolveExistingAsync(package, token).ConfigureAwait(false);
                WinXoticHealth.Report(package.Name, tools == null ? "Unavailable" : "Healthy",
                    tools == null ? "No validated executable set found" : "Executable version checks passed");
            }
        }
        finally { Gate.Release(); }
    }

    private static string? Version(string directory)
    {
        try { return File.ReadAllText(Path.Combine(directory, "version.txt")).Trim(); }
        catch (IOException) { return null; }
    }

    internal static void StartMaintenance()
    {
        if (started) return;
        started = true;
        _ = Task.Run(async () =>
        {
            while (true)
            {
                RequestMaintenance();
                await Task.Delay(TimeSpan.FromHours(12)).ConfigureAwait(false);
            }
        });
    }

    internal static void RequestMaintenance()
    {
        if (BackgroundActivity.DownloadsDeferred || (!AppConfig.Is("cosmic_media_auto_install") && !AppConfig.Is("cosmic_media_auto_update"))
            || Interlocked.Exchange(ref idleCheckQueued, 1) != 0) return;
        _ = Task.Run(async () =>
        {
            try
            {
                if (NetworkInterface.GetIsNetworkAvailable() &&
                    !(AppConfig.Is("cosmic_media_save_battery") &&
                      SystemInformation.PowerStatus.PowerLineStatus == PowerLineStatus.Offline))
                    await UpdateAsync(false, true, CancellationToken.None).ConfigureAwait(false);
            }
            catch (Exception ex) { Logger.WriteLine("Media tool maintenance: " + ex.GetType().Name); }
            finally { Interlocked.Exchange(ref idleCheckQueued, 0); }
        });
    }

    internal static async Task RunMediaAsync(Func<Task> process, CancellationToken token)
    {
        await Gate.WaitAsync(token).ConfigureAwait(false);
        try { await process().ConfigureAwait(false); }
        finally { Gate.Release(); }
    }

    private static readonly Dictionary<string, (DateTime Updated, long Length, string Version)> Verified = new(StringComparer.OrdinalIgnoreCase);
    private static readonly Dictionary<string, (long Time, string Error)> ProvisioningFailures = new();

    private static async Task<string[]?> ResolveExistingAsync(Package package, CancellationToken token)
    {
        string active = Path.Combine(Root, package.Name);
        string key = package.Name switch { "FFmpeg" => "cosmic_ffmpeg", "Deno" => "cosmic_deno", _ => "cosmic_ytdlp" };
        string configured = AppConfig.GetString(key) ?? "";
        var directories = new List<string>();
        if (Path.IsPathFullyQualified(configured)) directories.Add(Path.GetDirectoryName(configured)!);
        directories.AddRange([active, active + ".previous", Path.Combine(AppContext.BaseDirectory, "Tools"),
            Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Microsoft", "WinGet", "Links")]);
        if (package.Name == "FFmpeg")
        {
            directories.Add(Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles), "ffmpeg", "bin"));
            directories.Add(Path.Combine(Path.GetPathRoot(Environment.SystemDirectory)!, "ffmpeg", "bin"));
        }
        directories.AddRange((Environment.GetEnvironmentVariable("PATH") ?? "").Split(Path.PathSeparator)
            .Select(path => path.Trim().Trim('"')).Where(Path.IsPathFullyQualified));
        foreach (string directory in directories.Distinct(StringComparer.OrdinalIgnoreCase))
        {
            var tools = package.Executables.Select(file => Path.Combine(directory, file)).ToArray();
            if (Path.IsPathFullyQualified(configured) && directory == Path.GetDirectoryName(configured))
                tools[0] = configured;
            if (!tools.All(File.Exists)) continue;
            try
            {
                ValidatedVersions[package.Name] = await VerifySetAsync(package.Name, tools, token, true).ConfigureAwait(false);
                return tools;
            }
            catch (Exception ex) when (ex is IOException or System.ComponentModel.Win32Exception or UnauthorizedAccessException)
            {
                Logger.WriteLine($"{package.Name} failed executable validation ({ex.GetType().Name}).");
            }
        }

        ValidatedVersions.TryRemove(package.Name, out _);
        return null;
    }

    internal static void RequireAutomaticSetup(string name)
    {
        if (!AppConfig.Is("cosmic_media_auto_install"))
            throw new ProvisioningException($"{name} is missing or invalid. Use Repair Missing or Invalid Tools in Media Tools.");
        if (Gameplay) throw new IOException($"{name} setup will resume after gameplay.");
    }

    internal static async Task<string[]> RequireAsync(string name, CancellationToken token)
    {
        var package = Packages.Single(item => item.Name == name);
        await Gate.WaitAsync(token).ConfigureAwait(false);
        try
        {
            string active = Path.Combine(Root, package.Name);
            if (await ResolveExistingAsync(package, token).ConfigureAwait(false) is { } existing) return existing;

            RequireAutomaticSetup(name);
            if (ProvisioningFailures.TryGetValue(name, out var failure) && Environment.TickCount64 - failure.Time < 45_000)
                throw new ProvisioningException(failure.Error);
            try
            {
                var release = await package.Discover(token).ConfigureAwait(false);
                RequireAutomaticSetup(name);
                await InstallAsync(package, release, active, active + ".previous", false, token).ConfigureAwait(false);
                ProvisioningFailures.Remove(name);
                return package.Executables.Select(file => Path.Combine(active, file)).ToArray();
            }
            catch (Exception ex) when (!token.IsCancellationRequested &&
                ex is IOException or HttpRequestException or TaskCanceledException or System.ComponentModel.Win32Exception)
            {
                string error = $"{name} automatic setup failed: {ex.Message}";
                ProvisioningFailures[name] = (Environment.TickCount64, error);
                throw new ProvisioningException(error, ex);
            }
        }
        finally { Gate.Release(); }
    }

    internal static string ValidateVersion(string name, string[] lines)
    {
        // Validate the executable role before treating a successful process exit as health.
        static string Tool(string line,string role)
        {
            var parts = line.Split(' ', StringSplitOptions.RemoveEmptyEntries);
            if (parts.Length < 3 || parts[0] != role || parts[1] != "version" || !parts[2].Any(char.IsAsciiDigit))
                throw new IOException($"Expected a {role} version banner.");
            return parts[2];
        }
        if (name == "FFmpeg" && lines.Length == 2)
        {
            string version = Tool(lines[0], "ffmpeg");
            if (version != Tool(lines[1], "ffprobe"))
                throw new IOException("FFmpeg and FFprobe are from different builds. Choose a matching pair.");
            return version;
        }
        if (lines.Length == 1)
        {
            if (name == "Deno" && Regex.IsMatch(lines[0], @"^deno \d+\.\d+\.\d+(?:[-+ ].*)?$"))
                return lines[0].Split(' ')[1];
            if (name == "yt-dlp" && Regex.IsMatch(lines[0], @"^\d{4}\.\d{2}\.\d{2}(?:[.\-+][A-Za-z0-9.-]+)?$"))
                return lines[0];
        }
        throw new IOException($"{name} did not return the expected version format.");
    }

    internal static async Task<string> VerifySetAsync(string name,string[] tools,CancellationToken token,bool cached = false)
    {
        var lines = new string[tools.Length];
        for(int i=0;i<tools.Length;i++)
        {
            token.ThrowIfCancellationRequested();
            string path = tools[i];
            var file = new FileInfo(path);
            if (!file.Exists || file.Length == 0) throw new IOException($"{name} is missing or empty.");
            if (cached && Verified.TryGetValue(path, out var previous) &&
                file.LastWriteTimeUtc == previous.Updated && file.Length == previous.Length)
            {
                lines[i] = previous.Version;
                continue;
            }
            lines[i] = await ProbeAsync(path, name == "FFmpeg", token).ConfigureAwait(false);
            if (cached) Verified[path] = (file.LastWriteTimeUtc,file.Length,lines[i]);
        }
        return ValidateVersion(name,lines);
    }

    private static async Task<Release> FfmpegReleaseAsync(CancellationToken token)
    {
        const string origin = "https://www.gyan.dev/ffmpeg/builds/";
        string version = (await Http.GetStringAsync(origin + "ffmpeg-release-essentials.zip.ver", token).ConfigureAwait(false)).Trim();
        if (!Regex.IsMatch(version, @"^\d+\.\d+(\.\d+)?$")) throw new IOException("The FFmpeg distributor returned an invalid version.");
        string url = origin + $"packages/ffmpeg-{version}-essentials_build.zip";
        string manifest = await Http.GetStringAsync(origin + "ffmpeg-release-essentials.zip.sha256", token).ConfigureAwait(false);
        string hash = Regex.Match(manifest, @"^\s*([a-fA-F0-9]{64})(?:\s|$)").Groups[1].Value;
        if (hash.Length != 64) throw new IOException("The FFmpeg distributor returned an invalid checksum.");
        return new(version, url, hash);
    }

    internal static async Task UpdateAsync(bool repair, bool automatic, CancellationToken token)
    {
        await Gate.WaitAsync(token).ConfigureAwait(false);
        try
        {
            var errors = new List<string>();
            foreach (var package in Packages)
            {
                if (automatic && BackgroundActivity.DownloadsDeferred) break;
                token.ThrowIfCancellationRequested();
                try
                {
                    string active = Path.Combine(Root, package.Name);
                    string previous = active + ".previous";
                    if (repair && await ResolveExistingAsync(package, token).ConfigureAwait(false) != null) continue;
                    if (!Directory.Exists(active) && Directory.Exists(previous)) Directory.Move(previous, active);
                    bool present = package.Executables.All(name => File.Exists(Path.Combine(active, name)));
                    if (automatic && !AppConfig.Is(present ? "cosmic_media_auto_update" : "cosmic_media_auto_install")) continue;
                    if (automatic && !present && await ResolveExistingAsync(package,token).ConfigureAwait(false) != null)
                        continue;
                    var release = await package.Discover(token).ConfigureAwait(false);
                    if (!repair && present && Version(active) == release.Version)
                    {
                        try
                        {
                            ValidatedVersions[package.Name] = await VerifySetAsync(package.Name,
                                package.Executables.Select(file => Path.Combine(active,file)).ToArray(),token).ConfigureAwait(false);
                            continue;
                        }
                        catch (Exception ex) when (ex is IOException or System.ComponentModel.Win32Exception)
                        {
                            Logger.WriteLine("Reinstalling " + package.Name + " after failed version check.");
                        }
                    }
                    await InstallAsync(package, release, active, previous, automatic, token).ConfigureAwait(false);
                }
                catch (Exception ex) when (!token.IsCancellationRequested && ex is IOException or HttpRequestException
                    or TaskCanceledException or JsonException or System.ComponentModel.Win32Exception or InvalidOperationException)
                {
                    errors.Add(package.Name + ": " + ex.Message);
                }
            }
            if (errors.Count > 0) throw new IOException(string.Join(Environment.NewLine, errors));
        }
        finally { Gate.Release(); }
    }

    private static async Task<Release> GitHubReleaseAsync(string repository, Func<string, string> assetName, CancellationToken token)
    {
        using var document = JsonDocument.Parse(await Http.GetStringAsync($"https://api.github.com/repos/{repository}/releases/latest", token)
            .ConfigureAwait(false));
        var root = document.RootElement;
        string tag = root.GetProperty("tag_name").GetString() ?? throw new IOException("The release has no version.");
        string filename = assetName(tag);
        var asset = root.GetProperty("assets").EnumerateArray()
            .FirstOrDefault(item => item.GetProperty("name").GetString() == filename);
        if (asset.ValueKind == JsonValueKind.Undefined) throw new IOException("The Windows x64 asset is missing.");
        string digest = asset.TryGetProperty("digest", out var hash) ? hash.GetString() ?? "" : "";
        string url = $"https://github.com/{repository}/releases/download/{Uri.EscapeDataString(tag)}/{filename}";
        if (!Regex.IsMatch(digest, "^sha256:[a-fA-F0-9]{64}$"))
        {
            if (filename != "yt-dlp.exe") throw new IOException("The release does not publish a SHA-256 digest.");
            string manifest = await Http.GetStringAsync(new Uri(new Uri(url), "SHA2-256SUMS"), token).ConfigureAwait(false);
            digest = "sha256:" + Regex.Match(manifest, @"(?m)^([a-fA-F0-9]{64})\s+\*?yt-dlp\.exe\s*$").Groups[1].Value;
        }
        return new(tag, url, digest["sha256:".Length..]);
    }

    private static async Task InstallAsync(Package package, Release release, string active, string previous, bool automatic,
        CancellationToken token)
    {
        using var downloadActivity = BackgroundActivity.TrackDownload();
        if (!Regex.IsMatch(release.Sha256, "^[a-fA-F0-9]{64}$")) throw new IOException("The release checksum is missing.");
        string stage = active + ".stage";
        if (Directory.Exists(stage)) Directory.Delete(stage, true);
        Directory.CreateDirectory(stage);
        try
        {
            string file = Path.Combine(stage, "package.download");
            using (var response = await Http.GetAsync(release.Url, HttpCompletionOption.ResponseHeadersRead, token).ConfigureAwait(false))
            {
                response.EnsureSuccessStatusCode();
                if (response.RequestMessage?.RequestUri?.Scheme != Uri.UriSchemeHttps)
                    throw new IOException("The download must use HTTPS.");
                await using var source = await response.Content.ReadAsStreamAsync(token).ConfigureAwait(false);
                await using var output = File.Create(file);
                byte[] buffer = new byte[128 * 1024];
                long bytes = 0;
                int read;
                using var timeout = CancellationTokenSource.CreateLinkedTokenSource(token);
                timeout.CancelAfter(TimeSpan.FromMinutes(8));
                while ((read = await source.ReadAsync(buffer, timeout.Token).ConfigureAwait(false)) > 0)
                {
                    if (automatic && BackgroundActivity.DownloadsDeferred) return;
                    bytes += read;
                    if (bytes > 300L * 1024 * 1024) throw new IOException("The dependency exceeds 300 MB.");
                    await output.WriteAsync(buffer.AsMemory(0, read), timeout.Token).ConfigureAwait(false);
                }
            }
            await using (var stream = File.OpenRead(file))
            {
                string actual = Convert.ToHexString(await SHA256.HashDataAsync(stream, token).ConfigureAwait(false));
                if (!actual.Equals(release.Sha256, StringComparison.OrdinalIgnoreCase))
                    throw new IOException("The release checksum did not match. The existing version was kept.");
            }
            if (release.Url.EndsWith(".zip", StringComparison.OrdinalIgnoreCase))
            {
                using var archive = ZipFile.OpenRead(file);
                foreach (string executable in package.Executables)
                {
                    var entry = archive.Entries.SingleOrDefault(item => item.Name == executable)
                        ?? throw new IOException($"The archive lacks {executable}.");
                    entry.ExtractToFile(Path.Combine(stage, executable));
                }
                var license = archive.Entries.FirstOrDefault(item =>
                    item.Name.Equals("LICENSE", StringComparison.OrdinalIgnoreCase) ||
                    item.Name.Equals("LICENSE.txt", StringComparison.OrdinalIgnoreCase));
                license?.ExtractToFile(Path.Combine(stage, "LICENSE.txt"));
            }
            else File.Move(file, Path.Combine(stage, package.Executables.Single()));
            File.Delete(file);
            string verified = await VerifySetAsync(package.Name,
                package.Executables.Select(exe => Path.Combine(stage,exe)).ToArray(),token).ConfigureAwait(false);

            await File.WriteAllTextAsync(Path.Combine(stage, "version.txt"), release.Version, token).ConfigureAwait(false);
            token.ThrowIfCancellationRequested();
            if (automatic && BackgroundActivity.DownloadsDeferred) return;
            if (Directory.Exists(active))
            {
                if (Directory.Exists(previous)) Directory.Delete(previous, true);
                Directory.Move(active, previous);
            }
            try
            {
                Directory.Move(stage, active);
                foreach (string exe in package.Executables) Verified.Remove(Path.Combine(active,exe));
                ValidatedVersions[package.Name] = verified;
                downloadActivity.Complete();
                Interlocked.Increment(ref generation);
            }
            catch
            {
                if (!Directory.Exists(active) && Directory.Exists(previous)) Directory.Move(previous, active);
                throw;
            }
        }
        finally { if (Directory.Exists(stage)) Directory.Delete(stage, true); }
    }

    private static async Task<string> ProbeAsync(string path, bool ffmpeg, CancellationToken token)
    {
        var info = new ProcessStartInfo(path, ffmpeg ? "-version" : "--version")
        {
            UseShellExecute = false, CreateNoWindow = true,
            RedirectStandardOutput = true, RedirectStandardError = true
        };
        using var process = Process.Start(info) ?? throw new IOException("Could not start the version check.");
        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(token);
        timeout.CancelAfter(TimeSpan.FromSeconds(15));
        var stdout = process.StandardOutput.ReadToEndAsync(timeout.Token);
        var stderr = process.StandardError.ReadToEndAsync(timeout.Token);
        try
        {
            await process.WaitForExitAsync(timeout.Token).ConfigureAwait(false);
            await Task.WhenAll(stdout,stderr).ConfigureAwait(false);
        }
        catch (OperationCanceledException)
        {
            if (!process.HasExited) process.Kill(true);
            token.ThrowIfCancellationRequested();
            throw new IOException("The dependency did not respond to its version check.");
        }
        string versionLine = (await stdout.ConfigureAwait(false)).Split('\n')[0].Trim();
        if (process.ExitCode != 0 || string.IsNullOrWhiteSpace(versionLine))
            throw new IOException($"{Path.GetFileName(path)} failed its version check.");
        if (versionLine.Length > 1024) throw new IOException("The tool version banner is unexpectedly long.");
        return versionLine;
    }
}
