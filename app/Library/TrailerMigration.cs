using System.Security.Cryptography;
using static GHelper.Library.GameLibrary;

namespace GHelper.Library;

internal static class TrailerMigration
{
    internal sealed record Result(int Titles, int Copied, int Reused, int Skipped, long Bytes);

    private static void RequireLocal(string path)
    {
        if (!Path.IsPathFullyQualified(path) || path.StartsWith(@"\\") || path.StartsWith("//") ||
            new DriveInfo(Path.GetPathRoot(path)!).DriveType == DriveType.Network)
            throw new IOException("Choose a local trailer folder and local source files.");
        for (string? item = Path.GetFullPath(path); item != null; item = Path.GetDirectoryName(item))
            if (Path.Exists(item) && (File.GetAttributes(item) & (FileAttributes.ReparsePoint | FileAttributes.Offline)) != 0)
                throw new IOException("Migration cannot follow links or offline placeholders.");
    }

    private static async Task<string> DigestAsync(string file, CancellationToken token)
    {
        RequireLocal(file);
        await using var input = File.OpenRead(file);
        if (input.Length is <= 0 or > 512L * 1024 * 1024) throw new IOException("Unsupported trailer size.");
        return Convert.ToHexString(await SHA256.HashDataAsync(input, token).ConfigureAwait(false));
    }

    internal static async Task<Result> CopyAsync(GameLibrary library, string root, CancellationToken token,
        IProgress<int>? progress = null)
    {
        RequireLocal(root);
        string prefix = Path.TrimEndingDirectorySeparator(Path.GetFullPath(root)) + Path.DirectorySeparatorChar;
        var destinations = new Dictionary<string,string>(StringComparer.OrdinalIgnoreCase);
        var changes = new List<Relocation>();
        var verified = new HashSet<(string Path, bool Micro)>();
        int copies = 0, reused = 0, skipped = 0;
        long bytes = 0;
        foreach (var pair in library.AssignedPaths())
        {
            token.ThrowIfCancellationRequested();
            var slots = pair.Value.Files;
            for (int index = 0; index < slots.Length; index++)
            {
                string source = slots[index];
                if (string.IsNullOrWhiteSpace(source)) continue;
                if (!Path.IsPathFullyQualified(source)) { skipped++; continue; }
                RequireLocal(source);
                if (!OfflineTrailer.Available(source)) { skipped++; continue; }
                if (Path.GetFullPath(source).StartsWith(prefix, StringComparison.OrdinalIgnoreCase)) continue;
                var extension = Path.GetExtension(source).ToLowerInvariant();
                if (extension is not (".mp4" or ".wmv" or ".m4v")) { skipped++; continue; }
                if (!destinations.TryGetValue(source, out var target))
                {
                    string digest = await DigestAsync(source, token).ConfigureAwait(false);
                    var directory = Path.Combine(root, digest);
                    target = Path.Combine(directory, "trailer-copy" + extension);
                    RequireLocal(target);
                    if (!File.Exists(target))
                    {
                        if (!string.Equals(root, TrailerDownload.Root, StringComparison.OrdinalIgnoreCase))
                            throw new IOException("Trailer storage changed. Review the destination again.");
                        TrailerDownload.CheckQuota(new FileInfo(source).Length);
                        Directory.CreateDirectory(directory);
                        string stage = target + "." + Guid.NewGuid().ToString("N") + ".tmp";
                        try
                        {
                            await using (var input = File.OpenRead(source))
                            await using (var output = new FileStream(stage, FileMode.CreateNew, FileAccess.Write, FileShare.None))
                            {
                                await input.CopyToAsync(output, token).ConfigureAwait(false);
                                output.Flush(true);
                            }
                            if (await DigestAsync(stage, token).ConfigureAwait(false) != digest)
                                throw new IOException("A source changed during migration. Review the originals.");
                            token.ThrowIfCancellationRequested();
                            File.Move(stage, target);
                            copies++;
                            bytes += new FileInfo(target).Length;
                        }
                        finally { if (File.Exists(stage)) File.Delete(stage); }
                    }
                    else
                    {
                        if (await DigestAsync(target, token).ConfigureAwait(false) != digest)
                            throw new IOException("An existing destination differs from its fingerprint. No assignments were changed.");
                        reused++;
                    }
                    destinations[source] = target;
                }
                else reused++;
                bool micro = index is 1 or 3;
                if (verified.Add((target, micro)) &&
                    !await TrailerDownload.IsPlayableAsync(target, micro, token).ConfigureAwait(false))
                    throw new IOException("A copied trailer could not be decoded. Original paths remain active.");
                slots[index] = target;
            }
            var next = new TrailerPaths(slots[0], slots[1], slots[2], slots[3]);
            if (next != pair.Value) changes.Add(new(pair.Key, pair.Value, next));
            progress?.Report(changes.Count);
        }
        if (!string.Equals(root, TrailerDownload.Root, StringComparison.OrdinalIgnoreCase))
            throw new IOException("Trailer storage changed. Review the destination again.");
        token.ThrowIfCancellationRequested();
        foreach (var file in destinations.Values.Distinct(StringComparer.OrdinalIgnoreCase))
            if (!OfflineTrailer.Available(file)) throw new IOException("A copy disappeared. Review storage before retrying.");
        library.SwitchPaths(changes.ToArray(), false, token);
        return new(changes.Count, copies, reused, skipped, bytes);
    }

    internal static async Task<int> UndoAsync(GameLibrary library, CancellationToken token)
    {
        var changes = library.LastRelocation();
        foreach (var change in changes)
        {
            var before = change.Before.Files;
            var after = change.After.Files;
            for (int i = 0; i < before.Length; i++)
            {
                if (before[i] == after[i]) continue;
                string expected = Path.GetFileName(Path.GetDirectoryName(after[i]))!;
                if (await DigestAsync(before[i], token).ConfigureAwait(false) != expected ||
                    !await TrailerDownload.IsPlayableAsync(before[i], i is 1 or 3, token).ConfigureAwait(false))
                    throw new IOException("An original trailer changed. Restore the original files before retrying.");
            }
        }
        library.SwitchPaths(changes, true, token);
        return changes.Length;
    }
}
