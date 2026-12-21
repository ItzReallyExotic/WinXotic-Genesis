using System.Runtime.InteropServices;
using System.Text;
using System.Security.Cryptography;
using System.Text.Json;

namespace GHelper.Intelligence;

public sealed record MemoryRevision(string Text, string Source, DateTimeOffset Time);
public sealed record MemoryEntry(
    string Id, string Category, string Text, string Scope, double Confidence, string Source,
    DateTimeOffset Created, DateTimeOffset Updated, bool Enabled, List<MemoryRevision> Revisions);

// Local persistent memory. The store is encrypted with Windows DPAPI for the current user.
// Legacy backups use DPAPI. Portable archives use a separate user passphrase.
public sealed class AxiomMemoryStore
{
    private readonly object gate = new();
    private readonly List<MemoryEntry> entries = [];
    private readonly string filePath;
    private static readonly JsonSerializerOptions Json = new() { WriteIndented = true };

    public AxiomMemoryStore(string? directory = null)
    {
        string dir = directory ?? Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "WinXotic", "Intelligence");
        Directory.CreateDirectory(dir);
        filePath = Path.Combine(dir, "memory.dat");
        Load();
    }

    public IReadOnlyList<MemoryEntry> All() { lock (gate) { Refresh(); return entries.Select(e => e with { Revisions = e.Revisions.ToList() }).ToList(); } }
    public int Count { get { lock (gate) { Refresh(); return entries.Count; } } }

    public MemoryEntry Remember(string category, string text, string scope = "global", double confidence = 1.0, string source = "user")
    {
        text = (text ?? "").Trim();
        if (text.Length == 0) throw new ArgumentException("Memory text is empty.");
        lock (gate)
        {
            Refresh();
            var existing = entries.FirstOrDefault(e => e.Category == category &&
                (scope.StartsWith("profile:", StringComparison.Ordinal) && scope is not ("profile:prefer" or "profile:like" or "profile:love") ? e.Scope == scope :
                 string.Equals(e.Text, text, StringComparison.OrdinalIgnoreCase)));
            if (existing != null)
            {
                if (existing.Enabled && existing.Text == text && existing.Source == source && existing.Confidence == confidence) return existing;
                var revs = existing.Revisions.TakeLast(9).ToList();
                revs.Add(new MemoryRevision(text, source, DateTimeOffset.Now));
                var updated = existing with { Text = text, Source = source, Updated = DateTimeOffset.Now, Confidence = Math.Clamp(confidence, 0, 1), Enabled = true, Revisions = revs };
                entries[entries.IndexOf(existing)] = updated;
                Save();
                return updated;
            }
            var entry = new MemoryEntry(Guid.NewGuid().ToString("N"), category, text, scope, Math.Clamp(confidence, 0, 1), source,
                DateTimeOffset.Now, DateTimeOffset.Now, true, [new MemoryRevision(text, source, DateTimeOffset.Now)]);
            entries.Add(entry);
            Save();
            return entry;
        }
    }

    internal static bool Sensitive(string text) => System.Text.RegularExpressions.Regex.IsMatch(text,
        @"\b(password|passcode|private key|api[-_ ]?key|access token|secret key|credit card|social security|recovery phrase|pin code)\b|\b(?:sk-|ghp_)[\w-]{16,}",
        System.Text.RegularExpressions.RegexOptions.IgnoreCase | System.Text.RegularExpressions.RegexOptions.CultureInvariant);

    public bool Correct(string id, string text)
    {
        text = text.Trim();
        if (text.Length is 0 or > 500 || Sensitive(text)) return false;
        lock (gate)
        {
            Refresh();
            int index = entries.FindIndex(e => e.Id == id && e.Category != "alias");
            if (index < 0) return false;
            var current = entries[index];
            var now = DateTimeOffset.Now;
            entries[index] = current with { Text = text, Confidence = 1, Source = "user correction", Updated = now,
                Revisions = [..current.Revisions.TakeLast(9), new(text, "user correction", now)] };
            Save();
            return true;
        }
    }

    public bool Forget(string query)
    {
        query = (query ?? "").Trim();
        lock (gate)
        {
            Refresh();
            if (query.Length == 0) return false;
            var matches = entries.Where(e => e.Text.Contains(query, StringComparison.OrdinalIgnoreCase) || e.Category.Contains(query, StringComparison.OrdinalIgnoreCase)).ToList();
            if (matches.Count == 0) return false;
            foreach (var m in matches) entries.Remove(m);
            Save();
            return true;
        }
    }

    internal bool DeleteIfUnchanged(string id, DateTimeOffset updated)
    {
        lock(gate)
        {
            Refresh();
            if(entries.RemoveAll(e=>e.Id==id && e.Updated==updated)==0)return false;
            Save();
            return true;
        }
    }

    public bool Delete(string id)
    {
        lock (gate)
        {
            Refresh();
            int removed = entries.RemoveAll(e => e.Id == id);
            if (removed > 0) Save();
            return removed > 0;
        }
    }

    public bool SetEnabled(string id, bool enabled)
    {
        lock (gate)
        {
            Refresh();
            int i = entries.FindIndex(e => e.Id == id);
            if (i < 0) return false;
            entries[i] = entries[i] with { Enabled = enabled, Updated = DateTimeOffset.Now };
            Save();
            return true;
        }
    }

    public void Clear() { lock (gate) { Refresh(); entries.Clear(); Save(); } }

    private static HashSet<string> Concepts(string text) =>
        System.Text.RegularExpressions.Regex.Matches(text.ToLowerInvariant(), @"[\p{L}\d]+")
        .Select(m => m.Value switch
        {
            "favourite" or "favorite" or "prefer" or "preferred" or "preferences" => "preference",
            "humour" or "humor" or "jokes" or "funny" => "joke",
            "gaming" or "games" or "playing" or "played" => "game",
            "projects" or "building" or "working" => "project",
            "finish" or "completed" or "beat" or "finished" => "milestone",
            "brief" or "short" or "concise" => "concise",
            _ => m.Value
        }).Where(s => s.Length > 2 && s is not ("the" or "and" or "that" or "what" or "was" or "how"))
        .ToHashSet(StringComparer.Ordinal);

    public List<MemoryEntry> Search(string query, int max = 8)
    {
        query = (query ?? "").Trim();
        lock (gate)
        {
            Refresh();
            if (query.Length == 0) return entries.Where(e => e.Enabled).Take(max).ToList();
            var words = Concepts(query);
            return entries.Where(e => e.Enabled && !Sensitive(e.Text))
                .Select(e =>
                {
                    var concepts = Concepts(e.Text + " " + e.Category + " " + e.Scope);
                    int hits = words.Count(concepts.Contains);
                    double score = hits * (0.6 + 0.4 * e.Confidence) + (e.Text.Contains(query,StringComparison.OrdinalIgnoreCase) ? 2 : 0);
                    return (e,score);
                })
                .Where(x => x.score > 0).OrderByDescending(x => x.score).ThenByDescending(x => x.e.Updated).Take(max).Select(x => x.e).ToList();
        }
    }

    public string PromptSummary(int max = 12)
    {
        var list = All().Where(e => e.Enabled).OrderByDescending(e => e.Updated).Take(max).ToList();
        return list.Count == 0 ? "No saved user memories." : string.Join("\n", list.Select(e => $"- [{e.Category}] {e.Text} (confidence {e.Confidence:0.0}, scope {e.Scope})"));
    }

    public void ExportEncrypted(string path)
    {
        lock (gate)
        {
            Refresh();
            if (unreadable) throw new IOException("Cannot replace unreadable memory.");
        string json = JsonSerializer.Serialize(entries, Json);
            File.WriteAllBytes(path, AxiomDpapi.Protect(Encoding.UTF8.GetBytes(json)));
        }
    }

    public int ImportEncrypted(string path)
    {
        byte[] data = AxiomDpapi.Unprotect(File.ReadAllBytes(path));
        var imported = JsonSerializer.Deserialize<List<MemoryEntry>>(Encoding.UTF8.GetString(data)) ?? [];
        lock (gate)
        {
            Refresh();
            int added = 0;
            foreach (var e in imported)
            {
                if (entries.Any(x => x.Id == e.Id || (x.Text.Equals(e.Text, StringComparison.OrdinalIgnoreCase) && x.Category == e.Category))) continue;
                entries.Add(e); added++;
            }
            Save();
            return added;
        }
    }

    private static void WriteAtomic(string path, byte[] bytes)
    {
        string temp = path + "." + Guid.NewGuid().ToString("N") + ".tmp";
        try { File.WriteAllBytes(temp, bytes); File.Move(temp, path, true); }
        finally { if (File.Exists(temp)) File.Delete(temp); }
    }

    // Version 1 fixes the KDF cost. Never accept arbitrary work factors from files.
    private static ReadOnlySpan<byte> Magic => "AXMEM01!"u8;
    private const int Header = 8 + 16 + 12, Tag = 16, Limit = 8 * 1024 * 1024;
    private static byte[] Key(string phrase, byte[] archive)
    {
        if (phrase.Length < 12 || string.IsNullOrWhiteSpace(phrase))
            throw new ArgumentException("Use at least 12 characters.");
        return Rfc2898DeriveBytes.Pbkdf2(phrase.AsSpan(), archive.AsSpan(8, 16), 600000, HashAlgorithmName.SHA256, 32);
    }

    public void ExportPortable(string path, string phrase)
    {
        byte[] payload;
        lock (gate)
        {
            Refresh();
            if (unreadable) throw new IOException("Unreadable memory");
            // Do not transfer commands, revision history or disabled entries.
            payload = JsonSerializer.SerializeToUtf8Bytes(entries.Where(e => e.Enabled && e.Category != "alias" && !Sensitive(e.Text))
                .Select(e => e with { Revisions = [] }));
        }
        try
        {
            if (payload.Length > Limit) throw new InvalidDataException();
            byte[] archive = new byte[Header + Tag + payload.Length];
            Magic.CopyTo(archive);
            RandomNumberGenerator.Fill(archive.AsSpan(8, Header - 8));
            byte[] key = Key(phrase, archive);
            try
            {
                using var aes = new AesGcm(key, Tag);
                aes.Encrypt(archive.AsSpan(24, 12), payload, archive.AsSpan(Header + Tag),
                    archive.AsSpan(Header, Tag), archive.AsSpan(0, Header));
                WriteAtomic(path, archive);
            }
            finally { CryptographicOperations.ZeroMemory(key); }
        }
        finally { CryptographicOperations.ZeroMemory(payload); }
    }

    public int ImportPortable(string path, string phrase)
    {
        using var stream = File.OpenRead(path);
        if (stream.Length is < Header + Tag or > Header + Tag + Limit) throw new InvalidDataException();
        var archive = new byte[(int)stream.Length];
        stream.ReadExactly(archive);
        if (!archive.AsSpan(0, 8).SequenceEqual(Magic)) throw new InvalidDataException();
        byte[] key = Key(phrase, archive), payload = new byte[archive.Length - Header - Tag];
        List<MemoryEntry> incoming;
        try
        {
            using var aes = new AesGcm(key, Tag);
            aes.Decrypt(archive.AsSpan(24, 12), archive.AsSpan(Header + Tag),
                archive.AsSpan(Header, Tag), payload, archive.AsSpan(0, Header));
            incoming = JsonSerializer.Deserialize<List<MemoryEntry>>(payload) ?? throw new InvalidDataException();
            if (incoming.Count > 10000 || incoming.Any(e => e is null || !Guid.TryParseExact(e.Id, "N", out _)
                || string.IsNullOrWhiteSpace(e.Text) || e.Text.Length > 4096 || string.IsNullOrWhiteSpace(e.Category)
                || string.IsNullOrWhiteSpace(e.Scope) || e.Category.Equals("alias", StringComparison.OrdinalIgnoreCase)
                || Sensitive(e.Text) || !e.Enabled || e.Confidence is < 0 or > 1)) throw new InvalidDataException();
        }
        finally { CryptographicOperations.ZeroMemory(key); CryptographicOperations.ZeroMemory(payload); }
        lock (gate)
        {
            Refresh();
            if (unreadable) throw new IOException("Unreadable memory");
            var ids = entries.Select(e => e.Id).ToHashSet(StringComparer.OrdinalIgnoreCase);
            var texts = entries.Select(e => e.Text).ToHashSet(StringComparer.OrdinalIgnoreCase);
            var scopes = entries.Select(e => e.Scope).ToHashSet(StringComparer.OrdinalIgnoreCase);
            int added = 0;
            foreach (var e in incoming)
            {
                if (ids.Contains(e.Id) || texts.Contains(e.Text)) continue;
                if (e.Scope.StartsWith("profile:") && e.Scope is not ("profile:like" or "profile:love" or "profile:prefer")
                    && scopes.Contains(e.Scope)) continue;
                entries.Add(e with { Source = "portable import", Revisions = [] });
                ids.Add(e.Id); texts.Add(e.Text); scopes.Add(e.Scope);
                added++;
            }
            if (added > 0) Save();
            return added;
        }
    }

    private bool unreadable;
    private long revision = -1;
    private long Version() => File.Exists(filePath) ? File.GetLastWriteTimeUtc(filePath).Ticks : 0;
    private void Refresh()
    {
        if (revision != Version()) Load();
    }
    private void Load()
    {
        try
        {
            long before = Version();
            entries.Clear();
            unreadable = false;
            revision = before;
            if (before == 0) return;
            byte[] data = AxiomDpapi.Unprotect(File.ReadAllBytes(filePath));
            var loaded = JsonSerializer.Deserialize<List<MemoryEntry>>(Encoding.UTF8.GetString(data));
            if (loaded != null) entries.AddRange(loaded);
        }
        catch { unreadable = true; }
    }

    private void Save()
    {
        if (unreadable) throw new IOException("Cannot replace unreadable memory.");
        string json = JsonSerializer.Serialize(entries, Json);
        // The agent and UI can own independent stores. Never overwrite a newer snapshot.
        try
        {
            using var writer = File.Open(filePath + ".lock", FileMode.OpenOrCreate, FileAccess.Write, FileShare.None);
            if (revision != Version()) throw new IOException("Memory changed. Review the latest version and retry.");
            WriteAtomic(filePath, AxiomDpapi.Protect(Encoding.UTF8.GetBytes(json)));
            revision = Version();
        }
        catch { revision = -1; throw; }
    }
}

internal static class AxiomDpapi
{
    [StructLayout(LayoutKind.Sequential)]
    private struct DataBlob { public int cbData; public IntPtr pbData; }
    [DllImport("crypt32.dll", SetLastError = true, CharSet = CharSet.Unicode)]
    private static extern bool CryptProtectData(ref DataBlob pIn, string? szDataDescr, IntPtr pOptionalEntropy, IntPtr pvReserved, IntPtr pPromptStruct, int dwFlags, out DataBlob pOut);
    [DllImport("crypt32.dll", SetLastError = true, CharSet = CharSet.Unicode)]
    private static extern bool CryptUnprotectData(ref DataBlob pIn, IntPtr ppszDataDescr, IntPtr pOptionalEntropy, IntPtr pvReserved, IntPtr pPromptStruct, int dwFlags, out DataBlob pOut);
    [DllImport("kernel32.dll")] private static extern IntPtr LocalFree(IntPtr hMem);

    public static byte[] Protect(byte[] data) => Transform(data, true);
    public static byte[] Unprotect(byte[] data) => Transform(data, false);

    private static byte[] Transform(byte[] data, bool protect)
    {
        IntPtr input = Marshal.AllocHGlobal(data.Length);
        try
        {
            Marshal.Copy(data, 0, input, data.Length);
            var inBlob = new DataBlob { cbData = data.Length, pbData = input };
            DataBlob outBlob;
            bool ok = protect
                ? CryptProtectData(ref inBlob, "WinXotic Axiom memory", IntPtr.Zero, IntPtr.Zero, IntPtr.Zero, 0, out outBlob)
                : CryptUnprotectData(ref inBlob, IntPtr.Zero, IntPtr.Zero, IntPtr.Zero, IntPtr.Zero, 0, out outBlob);
            if (!ok) throw new InvalidOperationException("Windows DPAPI operation failed: " + Marshal.GetLastWin32Error());
            try
            {
                byte[] result = new byte[outBlob.cbData];
                Marshal.Copy(outBlob.pbData, result, 0, outBlob.cbData);
                return result;
            }
            finally { LocalFree(outBlob.pbData); }
        }
        finally { Marshal.FreeHGlobal(input); }
    }
}
