using System.Security.Cryptography;

namespace GHelper.Library;

internal static class RomDuplicates
{
    private static readonly HashSet<string> Images = new(StringComparer.OrdinalIgnoreCase)
    {
        ".iso", ".gcm", ".rvz", ".wia", ".wbfs", ".gcz", ".ciso", ".chd",
        ".cso", ".zso", ".pbp", ".zip", ".7z", ".nsp", ".xci", ".cci", ".nes", ".sfc", ".smc", ".gb", ".gbc", ".gba", ".n64", ".z64"
    };

    internal static ImportedGame[] SkipCopies(ImportedGame[] incoming, LibraryGame[] existing, CancellationToken token)
    {
        var index = new Index(existing, token);
        return incoming.Where(item => index.Add(item.Game, token)).ToArray();
    }

    internal sealed class Index
    {
        private readonly HashSet<string> identities;
        private readonly Dictionary<long, Bucket> buckets = [];

        internal Index(IEnumerable<LibraryGame> existing, CancellationToken token)
        {
            identities = new(StringComparer.OrdinalIgnoreCase);
            foreach (var game in existing)
            {
                token.ThrowIfCancellationRequested();
                identities.Add(game.ImportIdentity);
                if (Length(game) is long length) GetBucket(length).Pending.Add(game.Path);
            }
        }

        internal bool Add(LibraryGame game, CancellationToken token)
        {
            token.ThrowIfCancellationRequested();
            if (!identities.Add(game.ImportIdentity)) return false;
            if (Length(game) is not long length) return true;
            var bucket = GetBucket(length);
            foreach (var path in bucket.Pending)
            {
                token.ThrowIfCancellationRequested();
                IndexFile(bucket, path, length, token);
            }
            bucket.Pending.Clear();
            return IndexFile(bucket, game.Path, length, token);
        }

        private Bucket GetBucket(long length)
        {
            if (!buckets.TryGetValue(length, out var bucket)) buckets.Add(length, bucket = new());
            return bucket;
        }

        private static bool IndexFile(Bucket bucket, string path, long length, CancellationToken token)
        {
            try
            {
                var sample = Sample(path, length);
                var key = Convert.ToHexString(SHA256.HashData(sample));
                if (!bucket.Samples.TryGetValue(key, out var group))
                {
                    group = new SampleGroup();
                    bucket.Samples.Add(key, group);
                }
                // For small images the sample covers the entire file.
                if (length <= 4096)
                {
                    if (group.First != null) return false;
                    group.First = path;
                    return true;
                }
                if (group.First == null) { group.First = path; return true; }

                group.Digests ??= new(StringComparer.Ordinal);
                if (group.Digests.Count == 0)
                {
                    try { group.Digests.Add(Hash(group.First, token)); }
                    catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { }
                }
                return group.Digests.Add(Hash(path, token));
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { return true; }
        }

        private sealed class Bucket
        {
            internal readonly List<string> Pending = [];
            internal readonly Dictionary<string, SampleGroup> Samples = new(StringComparer.Ordinal);
        }
        private sealed class SampleGroup
        {
            internal string? First;
            internal HashSet<string>? Digests;
        }
    }

    private static long? Length(LibraryGame game)
    {
        if (game.Actions is not [{ Kind: LibraryActionKind.Emulator }] ||
            !Images.Contains(Path.GetExtension(game.Path))) return null;
        try { return new FileInfo(game.Path).Length; }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { return null; }
    }

    private static byte[] Sample(string path, long length)
    {
        int size = (int)Math.Min(length, 4096);
        var bytes = new byte[length <= 4096 ? size : size * 3];
        using var stream = File.OpenRead(path);
        for (int i = 0; i < bytes.Length / Math.Max(1, size); i++)
        {
            stream.Position = (length - size) / 2 * i;
            stream.ReadExactly(bytes.AsSpan(i * size, size));
        }
        return bytes;
    }

    private static string Hash(string path, CancellationToken token)
    {
        using var stream = File.OpenRead(path);
        using var hash = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
        var bytes = new byte[128 * 1024];
        int count;
        while ((count = stream.Read(bytes)) > 0)
        {
            token.ThrowIfCancellationRequested();
            hash.AppendData(bytes.AsSpan(0, count));
        }
        return Convert.ToHexString(hash.GetHashAndReset());
    }
}
