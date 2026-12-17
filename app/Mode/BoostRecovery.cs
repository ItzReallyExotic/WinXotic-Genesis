using System.Security.Cryptography;
using System.Text.Json;
using GHelper.Helpers;

namespace GHelper.Mode;

internal enum BoostRecoveryResult { None, Restored, Review, Unavailable }

// Scope the journal to this Windows account. An exclusive handle spans the whole session,
// including the interval between committing an intent and touching the power plan.
internal sealed class BoostRecovery(string directory) : IDisposable
{
    private readonly string pending = Path.Combine(directory, "boost.json");
    private readonly string review = Path.Combine(directory, "boost.review.json");
    private FileStream? owner;

    internal sealed record Intent(Guid Plan, int Ac, int Dc, int FromAc, int FromDc, int Requested)
    {
        internal bool Valid => Plan != Guid.Empty && new[]{Ac, Dc, FromAc, FromDc, Requested}.All(CpuBoostPolicy.Valid)
            && ((FromAc, FromDc) == (Ac, Dc) || FromAc == FromDc);

        // AC is written first both when applying and when restoring a pair.
        internal bool Matches(int ac, int dc) =>
            (ac, dc) == (Ac, Dc) || (ac, dc) == (FromAc, FromDc) ||
            (ac, dc) == (Requested, FromDc) || (ac, dc) == (Requested, Requested) ||
            (ac, dc) == (Ac, Requested);

        internal string Digest => Convert.ToHexString(SHA256.HashData(JsonSerializer.SerializeToUtf8Bytes(
            new { Plan, Ac, Dc, FromAc, FromDc, Requested })));
    }

    private sealed record Envelope(int Version, Intent Change, string Checksum);

    private void Acquire()
    {
        if (owner != null || !Path.IsPathFullyQualified(directory)) throw new IOException();
        Directory.CreateDirectory(directory);
        owner = new FileStream(Path.Combine(directory, "boost.lock"), FileMode.OpenOrCreate,
            FileAccess.ReadWrite, FileShare.None);
    }

    private static bool StorageError(Exception error) =>
        error is IOException or UnauthorizedAccessException or InvalidDataException or JsonException;

    internal bool Begin()
    {
        if (owner != null) return false;
        try
        {
            Acquire();
            if (!File.Exists(pending) && !File.Exists(review)) return true;
        }
        catch (Exception e) when (StorageError(e)) { }
        Dispose();
        return false;
    }

    internal bool Prepare(Intent change)
    {
        if (owner == null || !change.Valid) return false;
        try
        {
            SettingsStore.Commit(pending, file => JsonSerializer.Serialize(file,
                new Envelope(1, change, change.Digest)), JsonSerializerOptions.Default);
            return true;
        }
        catch (Exception e) when (StorageError(e)) { return false; }
    }

    internal bool Finish(bool restored)
    {
        if (owner == null) return false;
        try
        {
            if (restored) File.Delete(pending);
            else if (File.Exists(pending)) File.Move(pending, review);
            File.Delete(pending + ".bak");
            return restored;
        }
        catch (Exception e) when (StorageError(e)) { return false; }
        finally { Dispose(); }
    }

    internal BoostRecoveryResult Recover(Func<Intent, bool> restore)
    {
        if (owner != null) return BoostRecoveryResult.Unavailable;
        try
        {
            Acquire();
            if (File.Exists(review)) return BoostRecoveryResult.Review;
            if (!File.Exists(pending)) return BoostRecoveryResult.None;
            // Consume once before touching hardware. A second interruption requires review.
            File.Move(pending, review);
            if (new FileInfo(review).Length is <= 0 or > 2048) return BoostRecoveryResult.Review;
            Envelope? envelope;
            try { envelope = JsonSerializer.Deserialize<Envelope>(File.ReadAllBytes(review)); }
            catch (JsonException) { return BoostRecoveryResult.Review; }
            if (envelope is not { Version: 1, Change.Valid: true } ||
                envelope.Change.Digest != envelope.Checksum || !restore(envelope.Change))
                return BoostRecoveryResult.Review;
            File.Delete(pending + ".bak");
            File.Delete(review);
            return BoostRecoveryResult.Restored;
        }
        catch (Exception e) when (StorageError(e)) { return BoostRecoveryResult.Unavailable; }
        finally { Dispose(); }
    }

    public void Dispose() => Interlocked.Exchange(ref owner, null)?.Dispose();
}
