using System.Net;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Xml;
using System.Xml.Linq;

namespace GHelper.Library;

internal static class ExoticSaveSync
{
    internal const string Enabled = "exotic_sync_enabled";
    internal const string Paused = "exotic_sync_paused";
    internal const string Before = "exotic_sync_before";
    internal const string After = "exotic_sync_after";
    internal sealed record Mapping(string Local, string FolderId, string SharedName);
    internal sealed record Paths(string Local, string Exchange);
    private static readonly string UserData = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
    private static readonly HttpClient Client = new(new HttpClientHandler { AllowAutoRedirect = false, UseProxy = false })
    { Timeout = TimeSpan.FromSeconds(5) };
    private static readonly SemaphoreSlim transfer = new(1);
    private static int activeGames;
    internal static bool TransferActive => transfer.CurrentCount == 0;
    internal static bool DuringGame => Volatile.Read(ref activeGames) != 0;
    internal static bool Available => AppConfig.Is(Enabled) && !AppConfig.Is(Paused);
    internal static bool TryEnterGame()
    {
        if (!transfer.Wait(0)) return false;
        try { Interlocked.Increment(ref activeGames); return true; }
        finally { transfer.Release(); }
    }
    internal static void LeaveGame() => Interlocked.Decrement(ref activeGames);
    private static string Key(string path) => Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(path.ToUpperInvariant())));
    private static string ConfigKey(string game) => "exotic_sync_map_" + Key(game);
    internal static Mapping? Get(string game)
    {
        try { return JsonSerializer.Deserialize<Mapping>(AppConfig.GetString(ConfigKey(game), "null")); }
        catch (JsonException) { return null; }
    }

    internal static void Set(string game, Mapping? value)
    {
        if (!transfer.Wait(0)) throw new InvalidOperationException("Wait for the current save transfer to finish.");
        try
        {
            if (DuringGame) throw new InvalidOperationException("Close the game before editing save locations.");
            if (Get(game) == value) return;
            if (value != null) CheckMapping(value);
            AppConfig.CommitStrings(new Dictionary<string, string>
            {
                [ConfigKey(game)] = JsonSerializer.Serialize(value),
                ["exotic_sync_hash_" + Key(game)] = "",
                ["exotic_sync_last_" + Key(game)] = ""
            });
        }
        finally { transfer.Release(); }
    }

    internal static void RequireMapping(string game, Mapping expected)
    {
        if (Get(game) != expected)
            throw new InvalidOperationException("Save fields differ from the active mapping. Enable or update this game first.");
        CheckMapping(expected);
    }

    internal static string Last(string game) => AppConfig.GetString("exotic_sync_last_" + Key(game), "");
    private static string BackupFolder(string game) => Path.Combine(UserData, "WinXotic", "SaveBackups", Key(game));

    private static (Uri Endpoint, string Key) Connection()
    {
        var configured = Environment.GetEnvironmentVariable("STCONFDIR") ?? Environment.GetEnvironmentVariable("STHOMEDIR");
        if (configured != null && !Path.IsPathFullyQualified(configured))
            throw new IOException("Use an absolute path for the Syncthing configuration directory.");
        string config = Path.Combine(configured ?? Path.Combine(UserData, "Syncthing"), "config.xml");
        if (!File.Exists(config)) throw new IOException("Syncthing configuration was not found on this device.");
        using var xml = XmlReader.Create(config, new XmlReaderSettings { DtdProcessing = DtdProcessing.Prohibit, MaxCharactersInDocument = 4_000_000 });
        var gui = XDocument.Load(xml).Root?.Element("gui");
        string? address = gui?.Element("address")?.Value;
        string? apiKey = gui?.Element("apikey")?.Value;
        if (gui?.Attribute("enabled")?.Value == "false" || string.IsNullOrWhiteSpace(apiKey) ||
            !Uri.TryCreate("http://" + address, UriKind.Absolute, out var endpoint) ||
            !IPAddress.TryParse(endpoint.Host.Trim('[', ']'), out var ip) || !IPAddress.IsLoopback(ip) ||
            endpoint.UserInfo.Length != 0 || endpoint.AbsolutePath != "/" || endpoint.Query.Length != 0 ||
            gui?.Attribute("tls")?.Value == "true")
            throw new IOException("Save Sync requires an existing Syncthing GUI bound to loopback HTTP. The API key stays in Syncthing’s config.");
        return (endpoint, apiKey);
    }

    internal static async Task<(int Connected, int Configured)> DeviceStatusAsync(CancellationToken token)
    {
        var (endpoint, key) = Connection();
        using var request = new HttpRequestMessage(HttpMethod.Get, new Uri(endpoint, "rest/system/connections"));
        request.Headers.Add("X-API-Key", key);
        using var response = await Client.SendAsync(request, token);
        response.EnsureSuccessStatusCode();
        await using var body = await response.Content.ReadAsStreamAsync(token);
        using var json = await JsonDocument.ParseAsync(body, cancellationToken: token);
        return CountDevices(json.RootElement);
    }

    internal static (int Connected, int Configured) CountDevices(JsonElement root)
    {
        if (root.ValueKind != JsonValueKind.Object || !root.TryGetProperty("connections", out var devices) ||
            devices.ValueKind != JsonValueKind.Object) throw new InvalidDataException("Syncthing returned invalid connection status.");
        int online = 0, total = 0;
        foreach (var device in devices.EnumerateObject())
        {
            if (device.Value.ValueKind != JsonValueKind.Object ||
                !device.Value.TryGetProperty("connected", out var status) ||
                status.ValueKind is not (JsonValueKind.True or JsonValueKind.False)) continue;
            total++;
            if (status.ValueKind == JsonValueKind.True) online++;
        }
        return (online, total);
    }
    internal static void CheckMapping(Mapping mapping)
    {
        if (string.IsNullOrWhiteSpace(mapping.FolderId) || mapping.FolderId.Length > 64 ||
            mapping.FolderId is "." or ".." || mapping.FolderId.IndexOfAny(Path.GetInvalidFileNameChars()) >= 0 ||
            string.IsNullOrWhiteSpace(mapping.Local) ||
            string.IsNullOrWhiteSpace(mapping.SharedName) || mapping.SharedName.Length > 120 ||
            Path.GetFileName(mapping.SharedName) != mapping.SharedName || mapping.SharedName is "." or ".." ||
            mapping.SharedName.EndsWith('.') || mapping.SharedName.EndsWith(' ') ||
            ReservedSaveName(mapping.SharedName) || ReservedSaveName(Path.GetFileName(mapping.Local)) ||
            mapping.SharedName.IndexOfAny(Path.GetInvalidFileNameChars()) >= 0 || !Path.IsPathFullyQualified(mapping.Local))
            throw new InvalidDataException("Choose a local save file, a Syncthing folder ID, and a simple shared filename.");
    }

    private static bool ReservedSaveName(string name)
    {
        if (string.IsNullOrWhiteSpace(name) || name.IndexOfAny(Path.GetInvalidFileNameChars()) >= 0 ||
            name.EndsWith('.') || name.EndsWith(' ')) return true;
        var upper = name.ToUpperInvariant();
        if (upper is ".STIGNORE" or ".STFOLDER" or ".STVERSIONS" ||
            upper.StartsWith(".SYNCTHING.", StringComparison.Ordinal) ||
            upper.Contains(".SYNC-CONFLICT-", StringComparison.Ordinal)) return true;
        string stem = upper.Split('.')[0].TrimEnd();
        return stem is "CON" or "PRN" or "AUX" or "NUL" or "CONIN$" or "CONOUT$" ||
            stem.Length == 4 && (stem[..3] is "COM" or "LPT") && stem[3] is >= '1' and <= '9';
    }

    internal static async Task<Paths> ResolveAsync(Mapping mapping, CancellationToken token)
    {
        CheckMapping(mapping);
        var (endpoint, key) = Connection();
        using var request = new HttpRequestMessage(HttpMethod.Get, new Uri(endpoint, "rest/config/folders/" + Uri.EscapeDataString(mapping.FolderId)));
        request.Headers.Add("X-API-Key", key);
        using var response = await Client.SendAsync(request, token);
        if (!response.IsSuccessStatusCode) throw new IOException("Syncthing could not verify the selected folder. Check the running service and folder ID.");
        await using var body = await response.Content.ReadAsStreamAsync(token);
        using var json = await JsonDocument.ParseAsync(body, cancellationToken: token);
        return SelectPaths(mapping, json.RootElement);
    }

    internal static Paths SelectPaths(Mapping mapping, JsonElement folder)
    {
        if (!folder.TryGetProperty("id", out var id) || id.GetString() != mapping.FolderId ||
            folder.GetProperty("type").GetString() != "sendreceive" || folder.GetProperty("paused").GetBoolean() ||
            !folder.TryGetProperty("devices", out var devices) || devices.GetArrayLength() < 2)
            throw new IOException("Use an active send-and-receive folder already shared with a device you authorized in Syncthing.");
        var shared = folder.GetProperty("path").GetString();
        if (shared == null || !Path.IsPathFullyQualified(shared) || !Directory.Exists(shared))
            throw new IOException("The Syncthing folder is unavailable.");
        shared = Path.GetFullPath(shared);
        string local = Path.GetFullPath(mapping.Local);
        string relative = Path.GetRelativePath(shared, local);
        if (!Path.IsPathFullyQualified(relative) && relative != ".." &&
            !relative.StartsWith(".." + Path.DirectorySeparatorChar, StringComparison.Ordinal))
            throw new InvalidDataException("Select a save outside the Syncthing folder so the game never sees a live remote file change.");
        return new Paths(local, Path.Combine(shared, "WinXoticSaves", mapping.SharedName));
    }

    private static async Task VerifyIndexedSaveAsync(Mapping mapping, CancellationToken token)
    {
        var (endpoint, key) = Connection();
        string query = "rest/db/file?folder=" + Uri.EscapeDataString(mapping.FolderId) +
            "&file=" + Uri.EscapeDataString("WinXoticSaves/" + mapping.SharedName);
        using var request = new HttpRequestMessage(HttpMethod.Get, new Uri(endpoint, query));
        request.Headers.Add("X-API-Key", key);
        using var response = await Client.SendAsync(request, token);
        if (response.StatusCode == HttpStatusCode.NotFound) return;
        if (!response.IsSuccessStatusCode) throw new IOException("Syncthing could not verify the shared save version.");
        await using var body = await response.Content.ReadAsStreamAsync(token);
        using var json = await JsonDocument.ParseAsync(body, cancellationToken: token);
        VerifyIndex(json.RootElement);
    }

    internal static void VerifyIndex(JsonElement data)
    {
        static bool Unusable(JsonElement record) =>
            record.ValueKind != JsonValueKind.Object ||
            new[] { "deleted", "invalid", "ignored" }.Any(flag =>
                record.TryGetProperty(flag, out var value) && value.ValueKind != JsonValueKind.False);
        if (data.ValueKind != JsonValueKind.Object ||
            !data.TryGetProperty("global", out var global) || Unusable(global) ||
            !data.TryGetProperty("local", out var local) || Unusable(local) ||
            !local.TryGetProperty("version", out var localVersion) || !global.TryGetProperty("version", out var globalVersion) ||
            localVersion.ValueKind is JsonValueKind.Null or JsonValueKind.Undefined ||
            !JsonElement.DeepEquals(localVersion, globalVersion))
            throw new IOException("Syncthing reports a pending, deleted or unavailable save. Check the share before syncing.");
    }
    internal static async Task WaitForSaveWritesAsync(string path, CancellationToken token)
    {
        var previous = ReadStamp(path);
        int stable = 0;
        for (int attempt = 0; attempt < 12; attempt++)
        {
            await Task.Delay(250, token);
            var current = ReadStamp(path);
            stable = current == previous ? stable + 1 : 0;
            if (stable >= 4)
            {
                try
                {
                    using var file = File.Open(path, FileMode.Open, FileAccess.Read, FileShare.Read);
                    if (ReadStamp(path) == current) return;
                }
                catch (FileNotFoundException) when (current == null) { return; }
                catch (DirectoryNotFoundException) when (current == null) { return; }
                catch (IOException) { stable = 0; }
            }
            previous = current;
        }
        throw new IOException("The local save is still changing or locked. Use Sync Now after writes finish.");

        static (long Length, DateTime LastWrite)? ReadStamp(string file)
        {
            var info = new FileInfo(file);
            return info.Exists ? (info.Length, info.LastWriteTimeUtc) : null;
        }
    }

    internal sealed record Revision(string Digest, long Bytes, DateTime ModifiedUtc)
    {
        public override string ToString() => $"{ModifiedUtc.ToLocalTime():g} | {Bytes:N0} bytes | SHA-256 {Digest[..12]}";
    }
    internal sealed record Versions(Revision? Local, Revision? Shared);
    internal static Versions Inspect(Paths paths)
    {
        static Revision? Read(string path)
        {
            ValidatePath(path);
            CheckRecovery(path);
            if (Hash(path) is not { } digest) return null;
            var file = new FileInfo(path);
            return new(digest, file.Length, file.LastWriteTimeUtc);
        }
        return new(Read(paths.Local), Read(paths.Exchange));
    }

    internal static async Task<string> SyncAsync(string game, CancellationToken token, bool preferLocal = false, bool preferRemote = false,
        bool snapshotLocal = false, Func<Versions, bool>? confirm = null)
    {
        if (!Available || Get(game) is not { } mapping) return "Save Sync is disabled, paused, or unconfigured.";
        if (DuringGame) throw new InvalidOperationException("Close the game before changing save files.");
        await transfer.WaitAsync(token);
        try
        {
            if (Get(game) != mapping) throw new InvalidOperationException("Save location changed. Retry the transfer.");
            if (DuringGame || !Available) throw new InvalidOperationException("Save transfers are paused or a game is running.");
            var paths = await ResolveAsync(mapping, token);
            await VerifyIndexedSaveAsync(mapping, token);
            Versions? approved = null;
            if (preferLocal || preferRemote)
            {
                approved = await Task.Run(() => Inspect(paths), token);
                token.ThrowIfCancellationRequested();
                if ((preferLocal ? approved.Local : approved.Shared) == null)
                    throw new IOException("The requested source save does not exist.");
                if (confirm == null || !confirm(approved)) return "Save selection canceled. Both files were left unchanged.";
                if (await ResolveAsync(mapping, token) != paths) throw new IOException("The share moved. Compare both files again.");
                await VerifyIndexedSaveAsync(mapping, token);
            }
            string hashKey = "exotic_sync_hash_" + Key(game);
            var hash = await Task.Run(() =>
            {
                if (DuringGame || !Available) throw new InvalidOperationException("Save transfers were paused or a game started.");
                var backup = BackupFolder(game);
                if (snapshotLocal)
                {
                    ValidatePath(paths.Local);
                    if (Hash(paths.Local) is { } local) Backup(paths.Local, backup, local, token);
                }
                return Reconcile(paths, backup, AppConfig.GetString(hashKey, ""), preferLocal, preferRemote, token, approved);
            }, token);
            RecordMatch(game, hash);
            return "Save matched with the local Syncthing folder. Syncthing handles delivery to the paired device.";
        }
        finally { transfer.Release(); }
    }

    internal static void RecordMatch(string game, string hash)
    {
        try
        {
            AppConfig.CommitStrings(new Dictionary<string, string>
            {
                ["exotic_sync_hash_" + Key(game)] = hash,
                ["exotic_sync_last_" + Key(game)] = DateTimeOffset.UtcNow.ToString("O")
            });
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or InvalidDataException)
        {
            throw new IOException("Saves matched locally but history was not recorded. Check settings storage and retry Sync now.", ex);
        }
    }

    internal static string Reconcile(Paths paths, string backup, string baseline, bool preferLocal, bool preferRemote, CancellationToken token, Versions? approved = null)
    {
        token.ThrowIfCancellationRequested();
        if (preferLocal && preferRemote) throw new InvalidOperationException("Choose one source save.");
        ValidatePath(paths.Exchange);
        string exchangeFolder = Path.GetDirectoryName(paths.Exchange)!;
        if (Directory.Exists(exchangeFolder) && Directory.EnumerateFiles(exchangeFolder,
                Path.GetFileNameWithoutExtension(paths.Exchange) + ".sync-conflict-*").Any())
            throw new IOException("Syncthing has a conflict copy for this save. Resolve it in Syncthing before continuing.");
        var current = Inspect(paths);
        if (approved != null && approved != current)
            throw new IOException("A save changed after review. Compare both versions again.");
        string? local = current.Local?.Digest, remote = current.Shared?.Digest;
        if (local == null && remote == null) throw new IOException("No save file exists yet. Play once and make a save.");
        if (local == remote) return local!;
        if (local == null && preferLocal || remote == null && preferRemote)
            throw new IOException("The requested source save does not exist.");
        if (!preferLocal && !preferRemote && !string.IsNullOrEmpty(baseline) && (local == null || remote == null))
            throw new IOException("A previously matched save is missing. Check for deletion and choose which version to keep.");
        bool localChanged = local != null && local != baseline;
        bool remoteChanged = remote != null && remote != baseline;
        if (localChanged && remoteChanged && !preferLocal && !preferRemote)
            throw new IOException("Both saves changed. Choose which version to keep. Both files remain available.");
        bool send = preferLocal || (!preferRemote && (remote == null || localChanged));
        var source = send ? current.Local! : current.Shared!;
        var destination = send ? current.Shared : current.Local;
        if (!preferLocal && !preferRemote && (source.Bytes == 0 || destination != null && source.ModifiedUtc < destination.ModifiedUtc))
            throw new IOException("The proposed save is empty or older than the destination. Compare both versions and choose explicitly.");
        string from = send ? paths.Local : paths.Exchange;
        string to = send ? paths.Exchange : paths.Local;
        string digest = (send ? local : remote)!;
        string? previous = send ? remote : local;
        if (previous != null) Backup(to, backup, previous, token);
        if (preferLocal || preferRemote) Backup(from, backup, digest, token);
        Replace(from, to, digest, previous, backup, token);
        var verified = Inspect(paths);
        if (verified.Local?.Digest != digest || verified.Shared?.Digest != digest)
            throw new IOException("Saves changed before the match could be recorded. Compare both versions again.");
        return digest;
    }

    private static void ValidatePath(string path)
    {
        for (string? current = path; current != null; current = Path.GetDirectoryName(current))
        {
            if (!Path.Exists(current)) continue;
            if ((File.GetAttributes(current) & FileAttributes.ReparsePoint) != 0)
                throw new IOException("Save Sync does not follow junctions or symbolic links.");
        }
    }

    private static string? Hash(string path)
    {
        if (!File.Exists(path)) return null;
        using var input = File.OpenRead(path);
        if (input.Length > 128L * 1024 * 1024) throw new IOException("Save files must be 128 MiB or smaller.");
        return Convert.ToHexString(SHA256.HashData(input));
    }

    private static void Backup(string file, string folder, string digest, CancellationToken token)
    {
        string snapshot = Path.Combine(folder, digest + ".save");
        ValidatePath(snapshot);
        string? existing = Hash(snapshot);
        if (existing == digest) return;
        if (existing != null) throw new IOException("A rollback snapshot is damaged. Preserve it separately before retrying.");
        Replace(file, snapshot, digest, null, folder, token);
    }

    // Keep the atomic replacement backup beside its target (same volume).
    // Never reuse an outstanding recovery file after an interruption.
    internal static string RecoveryFile(string target, bool undo = false) =>
        Path.Combine(Path.GetDirectoryName(target)!, ".syncthing.winxotic-" +
            Key(Path.GetFileName(target)) + (undo ? "-undo" : "") + ".tmp");

    private static void CheckRecovery(string target)
    {
        if (Path.Exists(RecoveryFile(target)) || Path.Exists(RecoveryFile(target, true)))
            throw new IOException("Unfinished replacement. Use Save Sync to preserve the interrupted local or shared save before retrying.");
    }

    internal static void Replace(string source, string target, string digest, string? previous, string backup,
        CancellationToken token, Action? beforeCommit = null)
    {
        token.ThrowIfCancellationRequested();
        CheckRecovery(target);
        string directory = Path.GetDirectoryName(target)!;
        Directory.CreateDirectory(directory);
        string temporary = Path.Combine(directory, ".syncthing." + Guid.NewGuid().ToString("N") + ".tmp");
        try
        {
            using var sourceGuard = File.Open(source, FileMode.Open, FileAccess.Read, FileShare.Read);
            File.Copy(source, temporary);
            if (Hash(temporary) != digest || Hash(target) != previous || Hash(source) != digest)
                throw new IOException("A save changed during the transfer. The current files were preserved. Try again.");
            token.ThrowIfCancellationRequested();
            beforeCommit?.Invoke();
            token.ThrowIfCancellationRequested();
            if (previous == null) File.Move(temporary, target);
            else
            {
                string displaced = RecoveryFile(target);
                string undo = RecoveryFile(target, true);
                CheckRecovery(target);
                File.Replace(temporary, target, displaced);
                // Complete recovery even when cancellation arrives after the commit.
                string actual = Hash(displaced) ?? throw new IOException("Replacement backup is missing. Check both saves before retrying.");
                if (actual != previous)
                {
                    Backup(displaced, backup, actual, CancellationToken.None);
                    if (Hash(target) == digest)
                    {
                        File.Replace(displaced, target, undo);
                        string undone = Hash(undo) ?? throw new IOException("Undo backup is missing. Check both saves.");
                        if (undone != digest) Backup(undo, backup, undone, CancellationToken.None);
                        File.Delete(undo);
                    }
                    else File.Delete(displaced);
                    throw new IOException("Another writer changed this save. A rollback snapshot was kept. Compare both versions again.");
                }
                if (Hash(target) != digest)
                    throw new IOException("The replacement changed immediately. Preserve the .syncthing.winxotic recovery file before retrying.");
                File.Delete(displaced);
            }
        }
        finally { if (File.Exists(temporary)) File.Delete(temporary); }
    }

    internal static async Task<string> RecoverAsync(string game, Mapping mapping, bool shared, CancellationToken token)
    {
        await transfer.WaitAsync(token);
        try
        {
            RequireMapping(game, mapping);
            if (DuringGame) throw new InvalidOperationException("Close the game before reviewing recovery files.");
            string target = shared ? (await ResolveAsync(mapping, token)).Exchange : mapping.Local;
            return await Task.Run(() => PreserveInterrupted(target, BackupFolder(game), token), token);
        }
        finally { transfer.Release(); }
    }

    // Only the two deterministic recovery files for this exact save may be archived.
    // Make verified restore points first. Never replace the current save or delete evidence.
    internal static string PreserveInterrupted(string target, string folder, CancellationToken token)
    {
        token.ThrowIfCancellationRequested();
        if (DuringGame) throw new InvalidOperationException("Close the game before reviewing recovery files.");
        ValidatePath(target);
        var parts = new[] { RecoveryFile(target), RecoveryFile(target, true) };
        var revisions = new Dictionary<string, string>();
        foreach (string path in parts)
        {
            ValidatePath(path);
            if (Hash(path) is { } digest) revisions.Add(path, digest);
        }
        if (revisions.Count == 0) return "No interrupted replacement found for this save.";
        ValidatePath(folder);
        if (Hash(target) is { } current) Backup(target, folder, current, token);
        foreach (var (path, digest) in revisions)
        {
            token.ThrowIfCancellationRequested();
            Backup(path, folder, digest, token);
            if (Hash(Path.Combine(folder, digest + ".save")) != digest)
                throw new IOException("Recovery snapshot could not be verified. Keep the temporary files.");
        }
        if (!string.Equals(Path.GetPathRoot(target), Path.GetPathRoot(folder), StringComparison.OrdinalIgnoreCase))
            return "Snapshots verified. The save is on another volume. Preserve the recovery files separately before retrying.";
        var archive = Path.Combine(folder, "Recovery");
        ValidatePath(archive);
        Directory.CreateDirectory(archive);
        foreach (var (path, digest) in revisions)
        {
            token.ThrowIfCancellationRequested();
            ValidatePath(path);
            ValidatePath(archive);
            if (Hash(path) != digest) throw new IOException("Recovery files changed. Review the current versions again.");
            // Same-volume rename keeps the exact displaced file even if another writer wins the race.
            string retained = Path.Combine(archive, $"{Guid.NewGuid():N}-{digest}.review");
            File.Move(path, retained);
            if (Hash(retained) != digest)
            {
                if (!Path.Exists(path)) File.Move(retained, path);
                throw new IOException("Recovery changed during archival. Preserve both the save and the Recovery folder.");
            }
        }
        CheckRecovery(target);
        return "Recovery snapshots verified. Originals archived. Compare versions using Restore local backup before syncing.";
    }

    internal static string[] Backups(string game)
    {
        string folder = BackupFolder(game);
        ValidatePath(folder);
        return Directory.Exists(folder) ? Directory.GetFiles(folder, "*.save").OrderByDescending(File.GetLastWriteTimeUtc).ToArray() : [];
    }

    internal static async Task<bool> RestoreAsync(string game, Mapping mapping, string snapshot,
        Func<Versions, bool> confirm, CancellationToken token)
    {
        if (DuringGame || !Backups(game).Contains(snapshot, StringComparer.OrdinalIgnoreCase))
            throw new IOException("Close the game and choose one of its WinXotic backups.");
        await transfer.WaitAsync(token);
        try
        {
            RequireMapping(game, mapping);
            if (DuringGame) throw new IOException("Close the game before restoring a backup.");
            var reviewed = await Task.Run(() => Inspect(new(mapping.Local, snapshot)), token);
            token.ThrowIfCancellationRequested();
            if (reviewed.Shared == null || reviewed.Shared.Digest != Path.GetFileNameWithoutExtension(snapshot))
                throw new IOException("Backup integrity check failed. Select another snapshot.");
            if (!confirm(reviewed)) return false;
            await Task.Run(() => RestoreSnapshot(mapping.Local, snapshot, BackupFolder(game), token, reviewed), token);
            return true;
        }
        finally { transfer.Release(); }
    }

    internal static void RestoreSnapshot(string local, string snapshot, string folder, CancellationToken token, Versions? approved = null)
    {
        token.ThrowIfCancellationRequested();
        if (DuringGame) throw new IOException("Close the game before restoring a backup.");
        if (!string.Equals(Path.GetDirectoryName(Path.GetFullPath(snapshot)), Path.GetFullPath(folder), StringComparison.OrdinalIgnoreCase)
            || !string.Equals(Path.GetExtension(snapshot), ".save", StringComparison.OrdinalIgnoreCase))
            throw new IOException("Choose a snapshot from this game's backup folder.");
        var current = Inspect(new(local, snapshot));
        if (approved != null && approved != current)
            throw new IOException("A save changed after review. Compare the current save and backup again.");
        string digest = Path.GetFileNameWithoutExtension(snapshot);
        if (current.Shared?.Digest != digest) throw new IOException("Backup integrity check failed. Select another snapshot.");
        string? previous = current.Local?.Digest;
        if (previous == digest) return;
        if (previous != null) Backup(local, folder, previous, token);
        Replace(snapshot, local, digest, previous, folder, token);
    }
}
