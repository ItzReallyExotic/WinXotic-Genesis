using System.Diagnostics;
using GHelper.Display;
using System.Globalization;
using System.IO.Compression;
using System.Net;
using System.Net.Sockets;
using System.Security.Cryptography;
using System.Text.Json;
using Microsoft.Win32;

namespace GHelper.Streaming;

internal sealed record RemoteHost(string Name, string Address, Guid? MoonlightId = null, string? WakeMac = null, bool AutoWake = false, int WakeSeconds = 65, int WakeAttempts = 3,
    StreamOptions? Profile = null, bool UseProfile = false)
{
    internal StreamOptions Effective(StreamOptions shared) => (UseProfile ? Profile ?? shared : shared).Sanitized();
}

internal sealed record StreamOptions(int Width = 1920, int Height = 1080, int Fps = 60, int Mbps = 20,
    string Display = "borderless", string Audio = "stereo", bool HostAudio = false, bool MultiController = true,
    bool AbsoluteMouse = false, bool Trackpad = true, bool FramePacing = true, bool Statistics = false,
    string Codec = "auto", string Decoder = "auto", bool MatchRefresh = false, bool RequestHostDisplay = false)
{
    internal static readonly (string Name, int Width, int Height, int Fps, int Mbps)[] Presets =
    [
        ("Exotic Battery", 1920, 1080, 60, 18), ("Exotic Balanced", 1920, 1080, 60, 28),
        ("Exotic Performance", 1920, 1080, 120, 45), ("Exotic Maximum Quality", 1920, 1080, 120, 70),
        ("Exotic Remote Internet", 1920, 1080, 60, 15)
    ];

    internal StreamOptions Sanitized() => this with
    {
        Width = Math.Clamp(Width, 640, 3840), Height = Math.Clamp(Height, 360, 2160),
        Fps = Math.Clamp(Fps, 30, 120), Mbps = Math.Clamp(Mbps, 5, 100),
        Display = Display is "windowed" or "fullscreen" ? Display : "borderless",
        Audio = Audio is "5.1-surround" or "7.1-surround" ? Audio : "stereo",
        Codec = Codec == "HEVC" ? "HEVC" : "auto",
        Decoder = Decoder == "hardware" ? "hardware" : "auto"
    };
}

internal static class RemoteSettings
{
    private static readonly object ProfileLock = new();
    internal const string SaveNotice = "Changes were not saved. Reopen the selected PC and check settings storage.";
    internal sealed record ProfileEdit(string Address, RemoteHost? Host, StreamOptions Settings);
    internal const string RepairNotice = "Some PC entries are unreadable or exceed the 40 PC limit. Settings are read-only. Restore the PC list from backup.";
    internal static RemoteHost[] Hosts() => Hosts(out _);

    // A malformed record must neither hide the other PCs nor be dropped by the next edit.
    internal static RemoteHost[] Hosts(out bool editable)
    {
        editable = true;
        var hosts = new List<RemoteHost>();
        try
        {
            using var doc = JsonDocument.Parse(AppConfig.GetString("exotic_remote_hosts", "[]") ?? "null");
            if (doc.RootElement.ValueKind != JsonValueKind.Array) editable = false;
            else foreach (var item in doc.RootElement.EnumerateArray())
            {
                if (hosts.Count == 40) { editable = false; break; }
                try
                {
                    var pc = item.Deserialize<RemoteHost>();
                    if (pc != null && TryAddress(pc.Address, out _)) hosts.Add(pc);
                    else editable = false;
                }
                catch (JsonException) { editable = false; }
            }
        }
        catch (JsonException) { editable = false; }
        return hosts.ToArray();
    }

    private static bool Commit(Dictionary<string,string> changes)
    {
        try { AppConfig.CommitStrings(changes); return true; }
        catch (Exception ex) when (ex is IOException or InvalidDataException or UnauthorizedAccessException) { return false; }
    }

    internal static bool SaveHosts(IEnumerable<RemoteHost> hosts, RemoteHost[]? expected = null, string? select = null)
    {
        lock (ProfileLock)
        {
            var current = Hosts(out bool editable);
            if (!editable || expected != null && !current.SequenceEqual(expected)) return false;
            var proposed = hosts.Take(41).ToArray();
            var names = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            var clients = new HashSet<Guid>();
            if (proposed.Length > 40) return false;
            foreach (var pc in proposed)
            {
                bool retained = current.Any(old => old.Address == pc.Address && old.MoonlightId == pc.MoonlightId);
                if (!PrivateEndpoint.TryHost(pc.Address, out var address))
                {
                    if (!retained) return false;
                    address = pc.Address;
                }
                else if (!retained && IPAddress.TryParse(address, out _))
                {
                    try { PrivateEndpoint.Require(address); }
                    catch (InvalidOperationException) { return false; }
                }
                if (!names.Add(address) || pc.MoonlightId is Guid id && !clients.Add(id)) return false;
            }
            var changes = new Dictionary<string,string> { ["exotic_remote_hosts"] = JsonSerializer.Serialize(proposed) };
            if (select != null)
            {
                if (select.Length == 0 ? proposed.Length != 0 : !proposed.Any(pc =>
                    pc.Address.Equals(select,StringComparison.OrdinalIgnoreCase))) return false;
                changes["exotic_remote_last_host"] = select;
            }
            return Commit(changes);
        }
    }

    internal static StreamOptions Shared() => (Read<StreamOptions>("exotic_remote_stream") ?? new()).Sanitized();
    internal static ProfileEdit Edit()
    {
        lock (ProfileLock)
        {
            var key = AppConfig.GetString("exotic_remote_last_host", "") ?? "";
            var known = Hosts();
            if (key.Length == 0 && known.Length > 0) key = known[0].Address;
            var matches = known.Where(pc => pc.Address.Equals(key, StringComparison.OrdinalIgnoreCase)).Take(2).ToArray();
            var pc = matches.Length == 1 ? matches[0] : null;
            var shared = Shared();
            return new(key,pc,pc?.Effective(shared) ?? shared);
        }
    }

    internal static RemoteHost? ActiveProfile() => Edit().Host is { UseProfile:true } selected ? selected : null;
    internal static StreamOptions Options() => Edit().Settings;

    internal static bool SaveOptions(StreamOptions options, ProfileEdit? expected = null)
    {
        lock (ProfileLock)
        {
            var original = Hosts(out bool editable);
            if (!editable) return false;
            var edit = Edit();
            if (expected != null && expected != edit || edit.Address.Length != 0 && edit.Host == null) return false;
            if (edit.Host is not { UseProfile: true } selected)
            {
                var stored = AppConfig.GetString("exotic_remote_stream", "{}");
                try { if (stored == null || JsonSerializer.Deserialize<StreamOptions>(stored) == null) return false; }
                catch (JsonException) { return false; }
                return Commit(new() { ["exotic_remote_stream"] = JsonSerializer.Serialize(options.Sanitized()) });
            }
            int index = Array.IndexOf(original, selected);
            if (index < 0) return false;
            var changed = original.ToArray();
            changed[index] = selected with { Profile = options.Sanitized() };
            return SaveHosts(changed, original);
        }
    }

    internal static bool TryAddress(string? value, out string address)
    {
        address = (value ?? "").Trim();
        if (address.Length is 0 or > 253 || address.StartsWith('-')) return false;
        if (address.StartsWith('[') && address.EndsWith(']')) address = address[1..^1];
        if (IPAddress.TryParse(address, out var ip))
        {
            address = ip.ToString();
            return !ip.IsIPv6Multicast && !ip.Equals(IPAddress.Any) && !ip.Equals(IPAddress.IPv6Any) &&
                (ip.AddressFamily != AddressFamily.InterNetwork || ip.GetAddressBytes()[0] < 224);
        }
        return Uri.CheckHostName(address) == UriHostNameType.Dns &&
            address.All(character => char.IsAsciiLetterOrDigit(character) || character is '.' or '-');
    }

    internal static StreamReport? Report() => ReportFor(Edit().Host);
    internal static StreamReport? ReportFor(RemoteHost? host)
    {
        var report = Read<StreamReport>("exotic_remote_last_report");
        return host != null && report != null && host.Address.Equals(report.Address,StringComparison.OrdinalIgnoreCase)
            && host.MoonlightId == report.PairedId ? report : null;
    }
    internal static void SaveReport(StreamReport report) => AppConfig.Set("exotic_remote_last_report", JsonSerializer.Serialize(report));

    private static T? Read<T>(string key)
    {
        try { return JsonSerializer.Deserialize<T>(AppConfig.GetString(key, "null")); }
        catch (JsonException) { return default; }
    }
}

internal static class StreamingBackend
{
    private const string MoonlightRelease = "https://github.com/moonlight-stream/moonlight-qt/releases/download/v6.2.0/MoonlightPortable-x64-6.2.0.zip";
    private const string MoonlightSha = "6f91d268b41ed5ca8066d9d7578dc403b8db190991ff48f00b1700465f8f7ebf";
    private const string SunshineRelease = "https://github.com/SunshineStream/Sunshine/releases/download/v2026.914.233613/Sunshine-Windows-AMD64-installer.msi";
    private const string SunshineSha = "1d7fed8beecd5889dc7ff14cf9f42d6d38f37c3066c13c6c2a5f4e91847e0ccf";
    private static readonly string AppFolder = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "WinXotic", "ExoticRemote");
    private static readonly string ManagedClient = Path.Combine(AppFolder, "Moonlight-6.2.0");
    private static readonly HttpClient Downloads = new() { Timeout = TimeSpan.FromMinutes(4) };

    internal static string? FindMoonlight()
    {
        var candidate = AppConfig.GetString("exotic_remote_moonlight", "");
        if (IsMoonlight(candidate)) return candidate;
        var registered = FindRegistered("Moonlight.exe", "Moonlight Game Streaming", "Moonlight");
        return registered ?? (Directory.Exists(ManagedClient)
            ? Directory.EnumerateFiles(ManagedClient, "Moonlight.exe", SearchOption.AllDirectories).FirstOrDefault() : null);
    }

    internal static string? FindSunshine() => FindRegistered("sunshine.exe", "Sunshine");

    internal static RemoteHost[] ExistingMoonlightHosts(string executable)
    {
        // This registry location is for the installed Windows client, not separate portable profiles.
        var directory = Path.GetDirectoryName(executable);
        if (directory == null || File.Exists(Path.Combine(directory, "portable.txt")) ||
            AppConfig.GetString("exotic_remote_moonlight", "").Equals(executable, StringComparison.OrdinalIgnoreCase))
            return [];
        try
        {
            using var hosts = Registry.CurrentUser.OpenSubKey(string.Join((char)92, "Software", "Moonlight Game Streaming Project", "Moonlight", "hosts"));
            if (hosts == null) return [];
            var results = new List<RemoteHost>();
            foreach (string name in hosts.GetSubKeyNames().Take(40))
            {
                using var pc = hosts.OpenSubKey(name);
                if (pc?.GetValue("hostname") is not string title || string.IsNullOrWhiteSpace(title) ||
                    !Guid.TryParse(pc.GetValue("uuid") as string, out var id)) continue;
                string? lan = pc.GetValue("localaddress") as string;
                string? manual = pc.GetValue("manualaddress") as string;
                if (!PrivateEndpoint.TryHost(lan, out var endpoint) && !PrivateEndpoint.TryHost(manual, out endpoint))
                    continue;
                results.Add(new RemoteHost(title, endpoint, id));
            }
            return results.ToArray();
        }
        catch (Exception ex) when (ex is System.Security.SecurityException or UnauthorizedAccessException or IOException)
        {
            return [];
        }
    }

    private static string? FindRegistered(string exe, params string[] names)
    {
        foreach (var hive in new[] { Registry.CurrentUser, Registry.LocalMachine })
        {
            using var key = hive.OpenSubKey(string.Join((char)92, "Software", "Microsoft", "Windows", "CurrentVersion", "App Paths", exe));
            if (key?.GetValue(null) is string path && File.Exists(path)) return path;
        }
        foreach (var folder in new[] { Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles),
                 Environment.GetFolderPath(Environment.SpecialFolder.ProgramFilesX86) })
        foreach (var name in names)
        {
            string path = Path.Combine(folder, name, exe);
            if (File.Exists(path)) return path;
        }
        return null;
    }

    internal static bool IsMoonlight(string? path) => !string.IsNullOrEmpty(path) && Path.IsPathFullyQualified(path) &&
        Path.GetFileName(path).Equals("Moonlight.exe", StringComparison.OrdinalIgnoreCase) && File.Exists(path);

    internal static string VersionOf(string path)
    {
        var version = FileVersionInfo.GetVersionInfo(path);
        return string.IsNullOrWhiteSpace(version.ProductVersion) ? "Version unavailable" : version.ProductVersion;
    }

    internal static async Task<string> InstallMoonlightAsync(CancellationToken token)
    {
        if (FindMoonlight() is { } existing) return existing;
        Directory.CreateDirectory(AppFolder);
        string staging = Path.Combine(AppFolder, "moonlight-download-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(staging);
        try
        {
            string package = Path.Combine(staging, "upstream.zip");
            await DownloadVerifiedAsync(MoonlightRelease, MoonlightSha, 37242232, package, token).ConfigureAwait(false);
            string extract = Path.Combine(staging, "app");
            await Task.Run(() => ZipFile.ExtractToDirectory(package, extract), token).ConfigureAwait(false);
            token.ThrowIfCancellationRequested();
            if (!Directory.EnumerateFiles(extract, "Moonlight.exe", SearchOption.AllDirectories).Any())
                throw new InvalidDataException("The verified client archive has no Moonlight executable.");
            if (!Directory.Exists(ManagedClient)) Directory.Move(extract, ManagedClient);
            return FindMoonlight() ?? throw new IOException("The verified Moonlight package did not install.");
        }
        finally { Directory.Delete(staging, true); }
    }

    internal static async Task<int> InstallSunshineAsync(CancellationToken token)
    {
        Directory.CreateDirectory(AppFolder);
        string installer = Path.Combine(AppFolder, $"Sunshine-{Guid.NewGuid():N}.msi");
        try
        {
            await DownloadVerifiedAsync(SunshineRelease, SunshineSha, 33710080, installer, token).ConfigureAwait(false);
            token.ThrowIfCancellationRequested();
            var info = new ProcessStartInfo
            {
                FileName = Path.Combine(Environment.SystemDirectory, "msiexec.exe"),
                UseShellExecute = true, Verb = "runas"
            };
            info.ArgumentList.Add("/i");
            info.ArgumentList.Add(installer);
            using var process = Process.Start(info) ?? throw new IOException("Windows did not start its installer.");
            await process.WaitForExitAsync().ConfigureAwait(false);
            return process.ExitCode;
        }
        finally { File.Delete(installer); }
    }

    private static async Task DownloadVerifiedAsync(string url, string expectedHash, long expectedBytes, string path, CancellationToken token)
    {
        using var response = await Downloads.GetAsync(url, HttpCompletionOption.ResponseHeadersRead, token).ConfigureAwait(false);
        response.EnsureSuccessStatusCode();
        if (response.Content.Headers.ContentLength is long length && length != expectedBytes)
            throw new InvalidDataException("The official package size did not match.");
        await using var input = await response.Content.ReadAsStreamAsync(token).ConfigureAwait(false);
        await using var output = File.Create(path);
        using var hash = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
        var buffer = new byte[81920];
        long read = 0;
        int count;
        while ((count = await input.ReadAsync(buffer, token).ConfigureAwait(false)) > 0)
        {
            read += count;
            if (read > expectedBytes) throw new InvalidDataException("The download exceeded the verified package size.");
            hash.AppendData(buffer, 0, count);
            await output.WriteAsync(buffer.AsMemory(0, count), token).ConfigureAwait(false);
        }
        if (read != expectedBytes || !Convert.ToHexString(hash.GetHashAndReset()).Equals(expectedHash, StringComparison.OrdinalIgnoreCase))
            throw new InvalidDataException("SHA-256 verification failed. The package was discarded.");
    }

    internal static Process StartPairing(string client, string address) => Start(client, ["pair", "--", PrivateEndpoint.Require(address)]);

    internal static Process StartStream(string client, MoonlightTarget target, string app, StreamOptions requested, StreamMeasurements measurements)
    {
        var process = Start(client, StreamArguments(target.Argument, app, requested), redirect: true);
        process.OutputDataReceived += (_, line) => measurements.Accept(line.Data);
        process.ErrorDataReceived += (_, line) => measurements.Accept(line.Data);
        process.BeginOutputReadLine();
        process.BeginErrorReadLine();
        return process;
    }

    internal static string[] StreamArguments(string address, string app, StreamOptions requested)
    {
        var p = requested.Sanitized();
        static string Toggle(string flag, bool enabled) => enabled ? "--" + flag : "--no-" + flag;
        return ["stream", "--resolution", $"{p.Width}x{p.Height}", "--fps", p.Fps.ToString(CultureInfo.InvariantCulture),
            "--bitrate", (p.Mbps * 1000).ToString(CultureInfo.InvariantCulture),
            "--display-mode", p.Display, "--audio-config", p.Audio, "--video-codec", p.Codec, "--video-decoder", p.Decoder, "--no-hdr",
            "--no-quit-after", "--no-background-gamepad", Toggle("audio-on-host", p.HostAudio),
            Toggle("multi-controller", p.MultiController), Toggle("absolute-mouse", p.AbsoluteMouse),
            Toggle("touchscreen-trackpad", p.Trackpad), Toggle("frame-pacing", p.FramePacing),
            Toggle("performance-overlay", p.Statistics), .. p.RequestHostDisplay ? new[] { "--game-optimization" } : Array.Empty<string>(), "--", address, app];
    }

    internal static async Task<string[]> ListAppsAsync(string client, MoonlightTarget target, CancellationToken cancellation)
    {
        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(cancellation);
        timeout.CancelAfter(TimeSpan.FromSeconds(38));
        using var process = Start(client, ["list", "--", target.Argument], redirect: true);
        var stdout = process.StandardOutput.ReadToEndAsync(timeout.Token);
        var stderr = process.StandardError.ReadToEndAsync(timeout.Token);
        try
        {
            await process.WaitForExitAsync(timeout.Token).ConfigureAwait(false);
            string result = await stdout.ConfigureAwait(false);
            string error = await stderr.ConfigureAwait(false);
            if (process.ExitCode != 0)
                throw new InvalidOperationException(error.Contains("not been paired", StringComparison.OrdinalIgnoreCase)
                    ? "The host has not authorized Moonlight. Pair it and refresh the game list."
                    : $"Moonlight could not read the host catalog (exit {process.ExitCode}). Check pairing and network access.");
            return result.Split((char)10, StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
                .Where(title => title.Length <= 240).Distinct(StringComparer.Ordinal).Take(1000).ToArray();
        }
        catch (OperationCanceledException)
        {
            if (!process.HasExited) process.Kill();
            if (!cancellation.IsCancellationRequested) throw new TimeoutException("Moonlight did not return the host catalog in time.");
            throw;
        }
    }

    private static Process Start(string client, IEnumerable<string> args, bool redirect = false)
    {
        if (!IsMoonlight(client)) throw new FileNotFoundException("Moonlight is missing. Open Setup to detect or install it.");
        var info = new ProcessStartInfo(client)
        {
            UseShellExecute = false, WorkingDirectory = Path.GetDirectoryName(client)!,
            RedirectStandardOutput = redirect, RedirectStandardError = redirect, CreateNoWindow = redirect
        };
        foreach (var argument in args) info.ArgumentList.Add(argument);
        return Process.Start(info) ?? throw new InvalidOperationException("Moonlight did not start.");
    }

    internal static async Task<long?> ProbeAsync(string address, CancellationToken cancellation)
    {
        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(cancellation);
        timeout.CancelAfter(2500);
        using var connection = new TcpClient();
        var timer = Stopwatch.StartNew();
        try
        {
            await connection.ConnectAsync(PrivateEndpoint.Require(address), 47984, timeout.Token).ConfigureAwait(false);
            return timer.ElapsedMilliseconds;
        }
        catch (Exception ex) when (ex is SocketException || ex is OperationCanceledException && !cancellation.IsCancellationRequested)
        {
            return null;
        }
    }
}
