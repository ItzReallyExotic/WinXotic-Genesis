using System.Runtime.InteropServices;
using System.Text;
using System.Text.Json;

namespace GHelper.Intelligence;

public sealed record MemoryRevision(string Text, string Source, DateTimeOffset Time);
public sealed record MemoryEntry(
    string Id, string Category, string Text, string Scope, double Confidence, string Source,
    DateTimeOffset Created, DateTimeOffset Updated, bool Enabled, List<MemoryRevision> Revisions);

// Local persistent memory. The store is encrypted with Windows DPAPI for the current user.
// Export files use the same protection and can only be imported by the same Windows account.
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

    public IReadOnlyList<MemoryEntry> All() { lock (gate) return entries.ToList(); }
    public int Count { get { lock (gate) return entries.Count; } }

    public MemoryEntry Remember(string category, string text, string scope = "global", double confidence = 1.0, string source = "user")
    {
        text = (text ?? "").Trim();
        if (text.Length == 0) throw new ArgumentException("Memory text is empty.");
        lock (gate)
        {
            var existing = entries.FirstOrDefault(e => string.Equals(e.Text, text, StringComparison.OrdinalIgnoreCase) && string.Equals(e.Category, category, StringComparison.OrdinalIgnoreCase));
            if (existing != null)
            {
                var revs = existing.Revisions.ToList();
                revs.Add(new MemoryRevision(text, source, DateTimeOffset.Now));
                var updated = existing with { Updated = DateTimeOffset.Now, Confidence = Math.Clamp(confidence, 0, 1), Enabled = true, Revisions = revs };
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

    public bool Forget(string query)
    {
        query = (query ?? "").Trim();
        lock (gate)
        {
            if (query.Length == 0) return false;
            var matches = entries.Where(e => e.Text.Contains(query, StringComparison.OrdinalIgnoreCase) || e.Category.Contains(query, StringComparison.OrdinalIgnoreCase)).ToList();
            if (matches.Count == 0) return false;
            foreach (var m in matches) entries.Remove(m);
            Save();
            return true;
        }
    }

    public bool Delete(string id)
    {
        lock (gate)
        {
            int removed = entries.RemoveAll(e => e.Id == id);
            if (removed > 0) Save();
            return removed > 0;
        }
    }

    public bool SetEnabled(string id, bool enabled)
    {
        lock (gate)
        {
            int i = entries.FindIndex(e => e.Id == id);
            if (i < 0) return false;
            entries[i] = entries[i] with { Enabled = enabled, Updated = DateTimeOffset.Now };
            Save();
            return true;
        }
    }

    public void Clear() { lock (gate) { entries.Clear(); Save(); } }

    public List<MemoryEntry> Search(string query, int max = 8)
    {
        query = (query ?? "").Trim();
        lock (gate)
        {
            if (query.Length == 0) return entries.Where(e => e.Enabled).Take(max).ToList();
            var words = query.ToLowerInvariant().Split(' ', StringSplitOptions.RemoveEmptyEntries);
            return entries.Where(e => e.Enabled)
                .Select(e => (e, score: words.Count(w => e.Text.Contains(w, StringComparison.OrdinalIgnoreCase) || e.Category.Contains(w, StringComparison.OrdinalIgnoreCase))))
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

    private void Load()
    {
        try
        {
            if (!File.Exists(filePath)) return;
            byte[] data = AxiomDpapi.Unprotect(File.ReadAllBytes(filePath));
            var loaded = JsonSerializer.Deserialize<List<MemoryEntry>>(Encoding.UTF8.GetString(data));
            if (loaded != null) entries.AddRange(loaded);
        }
        catch { /* Corrupt or foreign store: start empty, keep the file for inspection. */ }
    }

    private void Save()
    {
        string json = JsonSerializer.Serialize(entries, Json);
        string tmp = filePath + ".tmp";
        File.WriteAllBytes(tmp, AxiomDpapi.Protect(Encoding.UTF8.GetBytes(json)));
        File.Move(tmp, filePath, true);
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
