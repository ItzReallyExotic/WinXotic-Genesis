using System.Diagnostics;
using System.IO.Compression;
using System.Security.Cryptography;

namespace GHelper.AutoUpdate;

internal sealed class AsusPackage : IDisposable
{
    private const long Limit = 3L * 1024 * 1024 * 1024;
    private static readonly HttpClient Client = new(new HttpClientHandler { AllowAutoRedirect = false })
        { Timeout = TimeSpan.FromMinutes(30) };
    private readonly string directory;
    private readonly string setup;
    private byte[] digest = [];

    private AsusPackage()
    {
        directory = Directory.CreateTempSubdirectory("WinXotic-ASUS-").FullName;
        setup = Path.Combine(directory, "Setup.exe");
    }

    internal static bool Supported(UpdatesController.DriverUpdate item) =>
        item.sha256 is { Length: 64 } && item.sha256.All(Uri.IsHexDigit) &&
        Uri.TryCreate(item.downloadUrl, UriKind.Absolute, out var url) &&
        url.Scheme == Uri.UriSchemeHttps && url.IsDefaultPort && url.UserInfo.Length == 0 &&
        url.IdnHost is "dlcdnets.asus.com" or "dlcdnwebimgs.asus.com" &&
        url.AbsolutePath.StartsWith("/pub/ASUS/", StringComparison.OrdinalIgnoreCase) &&
        Path.GetExtension(url.AbsolutePath).ToLowerInvariant() is ".exe" or ".zip";

    internal static async Task<AsusPackage> DownloadAsync(UpdatesController.DriverUpdate item,
        IProgress<string> progress, CancellationToken token)
    {
        if (!Supported(item)) throw new InvalidDataException("No verified ASUS Windows package.");
        var package = new AsusPackage();
        try
        {
            bool zip = new Uri(item.downloadUrl).AbsolutePath.EndsWith(".zip", StringComparison.OrdinalIgnoreCase);
            string path = zip ? Path.Combine(package.directory, "bundle.zip") : package.setup;
            using var response = await Client.GetAsync(item.downloadUrl, HttpCompletionOption.ResponseHeadersRead, token).ConfigureAwait(false);
            response.EnsureSuccessStatusCode();
            long? length = response.Content.Headers.ContentLength;
            if (length is <= 0 or > Limit) throw new InvalidDataException("Unexpected package size.");
            await using var source = await response.Content.ReadAsStreamAsync(token).ConfigureAwait(false);
            using var hash = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
            using var timeout = CancellationTokenSource.CreateLinkedTokenSource(token);
            await using (var file = new FileStream(path, FileMode.CreateNew, FileAccess.Write, FileShare.None, 131072, true))
            {
                byte[] buffer = new byte[131072];
                long next = 0;
                while (true)
                {
                    timeout.CancelAfter(TimeSpan.FromSeconds(60));
                    int n = await source.ReadAsync(buffer, timeout.Token).ConfigureAwait(false);
                    if (n == 0) break;
                    if (file.Position + n > Limit) throw new InvalidDataException("Package exceeded size limit.");
                    hash.AppendData(buffer, 0, n);
                    await file.WriteAsync(buffer.AsMemory(0, n), token).ConfigureAwait(false);
                    if (file.Position < next) continue;
                    next = file.Position + 1048576;
                    progress.Report(length > 0 ? $"Downloading   {100 * file.Position / length.Value}%" :
                        $"Downloading   {file.Position / 1048576} MB");
                }
                if (length.HasValue && file.Length != length) throw new InvalidDataException("Incomplete download.");
            }
            progress.Report("Verifying ASUS checksum and publisher…");
            if (!Convert.ToHexString(hash.GetHashAndReset()).Equals(item.sha256, StringComparison.OrdinalIgnoreCase))
                throw new InvalidDataException("ASUS checksum mismatch.");
            if (zip)
            {
                using var archive = ZipFile.OpenRead(path);
                var files = archive.Entries.Where(e => e.Name.Length > 0).ToArray();
                if (files.Length != 1 || !files[0].Name.EndsWith(".exe", StringComparison.OrdinalIgnoreCase) ||
                    files[0].Length is <= 0 or > Limit)
                    throw new InvalidDataException("This archive is not a standalone Windows installer.");
                await using var input = files[0].Open();
                await using var output = new FileStream(package.setup, FileMode.CreateNew, FileAccess.Write, FileShare.None);
                await input.CopyToAsync(output, token).ConfigureAwait(false);
            }
            using var locked = File.OpenRead(package.setup);
            UpdatePublisher.VerifyAsusPackage(package.setup);
            package.digest = zip ? await SHA256.HashDataAsync(locked, token).ConfigureAwait(false) : Convert.FromHexString(item.sha256);
            token.ThrowIfCancellationRequested();
            return package;
        }
        catch { package.Dispose(); throw; }
    }

    internal async Task<int> RunSetupAsync(CancellationToken token, bool firmware)
    {
        using var locked = File.OpenRead(setup);
        var actual = await SHA256.HashDataAsync(locked, token);
        if (!CryptographicOperations.FixedTimeEquals(digest, actual))
            throw new InvalidDataException("The downloaded setup file changed.");
        token.ThrowIfCancellationRequested();
        if (firmware && System.Windows.Forms.SystemInformation.PowerStatus.PowerLineStatus != System.Windows.Forms.PowerLineStatus.Online)
            throw new InvalidOperationException("Connect AC power before starting firmware setup.");
        using var process = Process.Start(new ProcessStartInfo(setup)
        {
            WorkingDirectory = directory, UseShellExecute = true
        }) ?? throw new IOException("Windows did not start ASUS Setup.");
        // Closing the hub must never terminate a running firmware update.
        await process.WaitForExitAsync();
        return process.ExitCode;
    }

    public void Dispose()
    {
        try
        {
            File.Delete(setup);
            File.Delete(Path.Combine(directory, "bundle.zip"));
            Directory.Delete(directory);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { }
    }
}