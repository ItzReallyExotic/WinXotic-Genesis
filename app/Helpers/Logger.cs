using System.Diagnostics;
using System.IO.Compression;
using System.Text.RegularExpressions;
using System.Threading.Channels;
using GHelper.Helpers;

public static partial class Logger
{
    public static string appPath = Path.Combine(Environment.GetFolderPath(ProcessHelper.IsRunningAsSystem()
        ? Environment.SpecialFolder.CommonApplicationData : Environment.SpecialFolder.ApplicationData), "GHelper");
    public static string logFile = Path.Combine(appPath, "log.txt");

    internal static string LogDirectory => Path.GetDirectoryName(logFile)!;
    internal static string CrashDirectory => Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
        "WinXotic", "CrashReports");
    private static readonly Channel<string> pending = Channel.CreateBounded<string>(new BoundedChannelOptions(512)
    {
        SingleReader = true,
        FullMode = BoundedChannelFullMode.DropOldest
    });
    private static readonly object files = new();
    private static readonly Lazy<Task> pump = new(() => Task.Run(WriteAsync));
    private static string module = "Startup";

    [GeneratedRegex(@"(?i)(Authorization\s*[:=]\s*Bearer\s+|Bearer\s+|[""']?(?:api[_-]?key|access[_-]?token|refresh[_-]?token|password|client[_-]?secret)[""']?\s*[:=]\s*[""']?)[^\s&;,""']+")]
    private static partial Regex Secrets();
    [GeneratedRegex(@"(?i)\bhttps?://[^\s""']+")]
    private static partial Regex Urls();

    internal static string Redact(string value)
    {
        value = Secrets().Replace(value, "$1[redacted]");
        value = Urls().Replace(value, match => Uri.TryCreate(match.Value, UriKind.Absolute, out var uri)
            ? uri.Scheme + "://" + uri.IdnHost + "/[redacted]" : "[url redacted]");
        string profile = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
        return profile.Length == 0 ? value : value.Replace(profile, "%USERPROFILE%", StringComparison.OrdinalIgnoreCase);
    }

    public static void WriteLine(string logMessage)
    {
        var limit = logMessage.Length > 32768 ? logMessage[..32768] : logMessage;
        pending.Writer.TryWrite($"{DateTimeOffset.Now:O} {Redact(limit)}");
        _ = pump.Value;
    }

    internal static void Navigation(string screen)
    {
        Volatile.Write(ref module, screen);
        if (AppConfig.Is("cosmic_diagnostics_verbose")) WriteLine("Navigation: " + screen);
    }

    [System.Runtime.InteropServices.DllImport("user32.dll")]
    private static extern int GetGuiResources(nint process, uint flags);

    [System.Runtime.InteropServices.DllImport("user32.dll")]
    private static extern uint GetDpiForSystem();

    internal static void Capture(string origin, Exception exception)
    {
        try
        {
            using var process = Process.GetCurrentProcess();
            string details = Redact($"{DateTimeOffset.Now:O}\nWinXotic {GHelper.WinXoticVersion.Display}\n" +
                $"{origin} · {Volatile.Read(ref module)}\nOS {Environment.OSVersion} · {process.WorkingSet64} working-set bytes · GDI {GetGuiResources(process.Handle, 0)} · display {System.Windows.Forms.Screen.PrimaryScreen?.Bounds.Size} · {GetDpiForSystem()} system DPI\n" +
                $"{exception}");
            lock (files)
            {
                Directory.CreateDirectory(CrashDirectory);
                string report = Path.Combine(CrashDirectory, $"{DateTime.UtcNow:yyyyMMdd-HHmmss-fff}-{Guid.NewGuid():N}.txt");
                File.WriteAllText(report, details);
                PruneReports();
            }
            WriteLine($"{origin}: {exception.GetType().Name}. A full report was saved.");
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or InvalidOperationException)
        {
            Debug.WriteLine($"Diagnostic report could not be written: {ex.GetType().Name}");
        }
    }

    private static async Task WriteAsync()
    {
        while (await pending.Reader.WaitToReadAsync().ConfigureAwait(false))
        {
            lock (files)
            {
                try
                {
                    Directory.CreateDirectory(LogDirectory);
                    if (File.Exists(logFile) && new FileInfo(logFile).Length >= 1024 * 1024)
                        File.Move(logFile, logFile + ".1", overwrite: true);
                    using var writer = File.AppendText(logFile);
                    for (int i = 0; i < 32 && pending.Reader.TryRead(out var line); i++) writer.WriteLine(line);
                }
                catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
                {
                    pending.Reader.TryRead(out _);
                    Debug.WriteLine($"Log write failed: {ex.GetType().Name}");
                }
            }
        }
    }

    public static void Cleanup()
    {
        lock (files)
        {
            try { PruneReports(); }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { Debug.WriteLine(ex.Message); }
        }
    }

    private static void PruneReports()
    {
        if (!Directory.Exists(CrashDirectory)) return;
        foreach (var file in new DirectoryInfo(CrashDirectory).EnumerateFiles("*.txt").OrderByDescending(f => f.LastWriteTimeUtc).Skip(12))
            file.Delete();
    }

    internal static string ReadLatest(bool crash)
    {
        lock (files)
        {
            string? path = crash && Directory.Exists(CrashDirectory)
                ? new DirectoryInfo(CrashDirectory).EnumerateFiles("*.txt").MaxBy(f => f.LastWriteTimeUtc)?.FullName : crash ? null : logFile;
            if (path == null || !File.Exists(path)) return "No report is available yet.";
            return Redact(File.ReadAllText(path));
        }
    }

    internal static void ExportText(string destination, string display)
    {
        lock (files)
        {
            using var writer = File.CreateText(destination);
            writer.WriteLine($"{GHelper.WinXoticVersion.Display} · {display}");
            writer.WriteLine(Redact(GHelper.WinXoticHealth.Summary()));
            foreach (string path in new[] { logFile + ".1", logFile }.Concat(Directory.Exists(CrashDirectory)
                         ? Directory.EnumerateFiles(CrashDirectory, "*.txt").Order() : []))
            {
                if (!File.Exists(path)) continue;
                writer.WriteLine();
                writer.WriteLine(Path.GetFileName(path));
                writer.WriteLine(Redact(File.ReadAllText(path)));
            }
        }
    }

    internal static void Export(string destination, string display)
    {
        using var stream = File.Create(destination);
        using var archive = new ZipArchive(stream, ZipArchiveMode.Create);
        Add("environment.txt", $"{GHelper.WinXoticVersion.Display}\n{Environment.OSVersion}\n{display}");
        Add("subsystem-health.txt", GHelper.WinXoticHealth.Summary());
        Add("managed-media-dependencies.txt", GHelper.Library.MediaDependencies.Status());
        lock (files)
        {
            Add("application.txt", ReadLatest(false));
            if (File.Exists(logFile + ".1")) Add("application-previous.txt", File.ReadAllText(logFile + ".1"));
            if (Directory.Exists(CrashDirectory))
                foreach (var report in Directory.EnumerateFiles(CrashDirectory, "*.txt"))
                    Add("reports/" + Path.GetFileName(report), File.ReadAllText(report));
        }
        Add("latest-error.txt", ReadLatest(true));
        void Add(string name, string content)
        {
            using var writer = new StreamWriter(archive.CreateEntry(name).Open());
            writer.Write(Redact(content));
        }
    }

    internal static void ClearOld()
    {
        lock (files)
        {
            File.Delete(logFile + ".1");
            if (!Directory.Exists(CrashDirectory)) return;
            foreach (var file in new DirectoryInfo(CrashDirectory).EnumerateFiles("*.txt").OrderByDescending(f => f.LastWriteTimeUtc).Skip(1))
                file.Delete();
        }
    }
}
