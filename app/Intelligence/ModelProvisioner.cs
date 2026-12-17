using System.Net.Http;
using System.Security.Cryptography;

namespace GHelper.Intelligence;

// Integrity-checked acquisition for the bundled Qwen model when a slim installer is used.
public static class ModelProvisioner
{
    public const string ModelUrl = "https://huggingface.co/unsloth/Qwen3-4B-Instruct-2507-GGUF/resolve/main/Qwen3-4B-Instruct-2507-Q4_K_M.gguf?download=true";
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
        using var stream = File.OpenRead(path);
        return Convert.ToHexString(SHA256.HashData(stream)).ToLowerInvariant();
    }

    public static bool Verify(string path, out string actual)
    {
        actual = "";
        if (!File.Exists(path)) return false;
        actual = ComputeSha256(path);
        return actual.Equals(ModelSha256, StringComparison.OrdinalIgnoreCase);
    }

    public static async Task<bool> EnsureAsync(string targetPath, IProgress<double>? progress = null, CancellationToken token = default)
    {
        if (Verify(targetPath, out _)) return true;
        Directory.CreateDirectory(Path.GetDirectoryName(targetPath)!);
        string part = targetPath + ".part";
        try
        {
            using var http = new HttpClient { Timeout = Timeout.InfiniteTimeSpan };
            http.DefaultRequestHeaders.UserAgent.ParseAdd("WinXotic-Genesis-Axiom/2.0");
            using var response = await http.GetAsync(ModelUrl, HttpCompletionOption.ResponseHeadersRead, token).ConfigureAwait(false);
            response.EnsureSuccessStatusCode();
            long total = response.Content.Headers.ContentLength ?? ModelBytes;
            await using (var input = await response.Content.ReadAsStreamAsync(token).ConfigureAwait(false))
            await using (var output = new FileStream(part, FileMode.Create, FileAccess.Write, FileShare.None, 1 << 20, true))
            {
                byte[] buffer = new byte[1 << 20];
                long done = 0;
                int read;
                while ((read = await input.ReadAsync(buffer, token).ConfigureAwait(false)) > 0)
                {
                    await output.WriteAsync(buffer.AsMemory(0, read), token).ConfigureAwait(false);
                    done += read;
                    progress?.Report(total > 0 ? Math.Clamp((double)done / total, 0, 1) : 0);
                }
            }
            if (!Verify(part, out string actual))
            {
                try { File.Delete(part); } catch { }
                throw new InvalidOperationException($"Model checksum mismatch. Expected {ModelSha256}, got {actual}.");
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
