using System.Net.Http;
using System.Security.Cryptography;

namespace GHelper.Intelligence;

// Integrity-checked acquisition for the bundled Qwen model when a slim installer is used.
public static class ModelProvisioner
{
    public const string GemmaName = "gemma-4-E4B-it-Q4_K_M.gguf";
    public const string GemmaHash = "85a896a047553e842f25297ee5b031d64ff30147d9c4af17b1e4b394cd1fab87";
    public const long GemmaBytes = 4977171584;
    public const string GemmaUrl = "https://huggingface.co/unsloth/gemma-4-E4B-it-GGUF/resolve/bfc15c382204943c3a8fff0c750b94ae2364d7a3/" + GemmaName;
    public static bool IsGemma(string path) => string.Equals(Path.GetFileName(path), GemmaName, StringComparison.OrdinalIgnoreCase);
    public const string ModelUrl = "https://huggingface.co/unsloth/Qwen3-4B-Instruct-2507-GGUF/resolve/a06e946bb6b655725eafa393f4a9745d460374c9/Qwen3-4B-Instruct-2507-Q4_K_M.gguf?download=true";
    public const string ModelSha256 = "3605803b982cb64aead44f6c1b2ae36e3acdb41d8e46c8a94c6533bc4c67e597";
    public const long ModelBytes = 2497281120L;

    public static string DefaultModelPath
    {
        get
        {
            string dir = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "WinXotic", "Intelligence", "Models");
            Directory.CreateDirectory(dir);
            return Path.Combine(dir, LocalLlm.ModelFileName);
        }
    }

    public static string ComputeSha256(string path)
    {
        using var stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read, 1 << 20, FileOptions.SequentialScan);
        using var hash = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
        byte[] chunk = new byte[1 << 20];
        int count;
        while ((count = stream.Read(chunk)) != 0) hash.AppendData(chunk, 0, count);
        return Convert.ToHexString(hash.GetHashAndReset()).ToLowerInvariant();
    }

    public static bool Verify(string path, out string actual)
    {
        actual = "";
        if (!File.Exists(path)) return false;
        actual = ComputeSha256(path);
        return actual.Equals(IsGemma(path) ? GemmaHash : ModelSha256, StringComparison.OrdinalIgnoreCase);
    }

    public static async Task<bool> EnsureAsync(string targetPath, IProgress<double>? progress = null, CancellationToken token = default)
    {
        bool gemma = IsGemma(targetPath);
        var expected = gemma ? GemmaHash : ModelSha256;
        long bytes = gemma ? GemmaBytes : ModelBytes;
        if (await Task.Run(() => Verify(targetPath, out _), token).ConfigureAwait(false)) return true;
        Directory.CreateDirectory(Path.GetDirectoryName(targetPath)!);
        string part = targetPath + "." + Guid.NewGuid().ToString("N") + ".part";
        using var deadline = CancellationTokenSource.CreateLinkedTokenSource(token);
        deadline.CancelAfter(TimeSpan.FromMinutes(40));
        token = deadline.Token;
        try
        {
            using var http = new HttpClient { Timeout = Timeout.InfiniteTimeSpan };
            http.DefaultRequestHeaders.UserAgent.ParseAdd("WinXotic-Genesis-Axiom/2.0");
            using var response = await http.GetAsync(gemma ? GemmaUrl : ModelUrl, HttpCompletionOption.ResponseHeadersRead, token).ConfigureAwait(false);
            response.EnsureSuccessStatusCode();
            long total = response.Content.Headers.ContentLength ?? bytes;
            await using (var input = await response.Content.ReadAsStreamAsync(token).ConfigureAwait(false))
            await using (var output = new FileStream(part, FileMode.Create, FileAccess.Write, FileShare.None, 1 << 20, true))
            {
                byte[] buffer = new byte[1 << 20];
                long done = 0;
                int read;
                while ((read = await input.ReadAsync(buffer, token).ConfigureAwait(false)) > 0)
                {
                    if (done + read > bytes) throw new InvalidDataException("Unexpected model size.");
                    await output.WriteAsync(buffer.AsMemory(0, read), token).ConfigureAwait(false);
                    done += read;
                    progress?.Report(total > 0 ? Math.Clamp((double)done / total, 0, 1) : 0);
                }
            }
            string actual = ComputeSha256(part);
            if (!actual.Equals(expected, StringComparison.OrdinalIgnoreCase))
            {
                try { File.Delete(part); } catch { }
                throw new InvalidOperationException($"Model checksum mismatch. Expected {expected}, got {actual}.");
            }
            File.Move(part, targetPath, true);
            return true;
        }
        catch
        {
            try { if (File.Exists(part)) File.Delete(part); } catch { }
            throw;
        }
    }
}
