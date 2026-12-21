using System.Diagnostics;
using System.Text.RegularExpressions;
using GHelper.Library;

namespace GHelper.Intelligence;

// Confirms that a requested game actually started. Steam storefront launches return no
// process handle, so the Steam app manifest supplies the install directory and the verifier
// watches for a new process running from that directory.
internal static class GameLaunchVerifier
{
    public static async Task<(bool Started, bool Verified, string? ProcessName)> VerifyAsync(LibraryGame game, LibraryAction action, Process? started, CancellationToken token)
    {
        if (started != null)
        {
            try
            {
                if (!started.HasExited)
                {
                    // Allow launchers that hand off to another process a moment to settle.
                    await Task.Delay(450, token).ConfigureAwait(false);
                    bool stillRunning = !started.HasExited;
                    string name = "";
                    try { name = started.ProcessName; } catch { }
                    return (true, stillRunning, name);
                }
                return (true, false, null);
            }
            catch (Exception ex) when (ex is InvalidOperationException or System.ComponentModel.Win32Exception)
            {
                return (true, false, null);
            }
        }

        // Shell launch (Steam URI). Watch for a new process inside the installed game folder.
        if (game.SteamIdentity is int appId)
        {
            string? installDir = await Task.Run(() => FindSteamInstallDir(appId), token).ConfigureAwait(false);
            if (!string.IsNullOrWhiteSpace(installDir))
            {
                var existing = ExistingIdsInDirectory(installDir);
                var deadline = Stopwatch.StartNew();
                while (deadline.Elapsed < TimeSpan.FromSeconds(12))
                {
                    token.ThrowIfCancellationRequested();
                    foreach (var candidate in Process.GetProcesses())
                    {
                        using (candidate)
                        {
                            try
                            {
                                if (existing.Contains(candidate.Id) || candidate.HasExited) continue;
                                string? exe = candidate.MainModule?.FileName;
                                if (!string.IsNullOrWhiteSpace(exe) && exe.StartsWith(installDir, StringComparison.OrdinalIgnoreCase))
                                    return (true, true, Path.GetFileNameWithoutExtension(exe));
                            }
                            catch (Exception ex) when (ex is InvalidOperationException or System.ComponentModel.Win32Exception or UnauthorizedAccessException) { }
                        }
                    }
                    await Task.Delay(400, token).ConfigureAwait(false);
                }
            }
        }
        return (true, false, null);
    }

    private static HashSet<int> ExistingIdsInDirectory(string directory)
    {
        var ids = new HashSet<int>();
        foreach (var process in Process.GetProcesses())
        {
            using (process)
            {
                try
                {
                    string? exe = process.MainModule?.FileName;
                    if (!string.IsNullOrWhiteSpace(exe) && exe.StartsWith(directory, StringComparison.OrdinalIgnoreCase)) ids.Add(process.Id);
                }
                catch (Exception ex) when (ex is InvalidOperationException or System.ComponentModel.Win32Exception or UnauthorizedAccessException) { }
            }
        }
        return ids;
    }

    internal static string? FindSteamInstallDir(int appId)
    {
        try
        {
            string? root = LibraryImport.FindSteamRoot();
            if (string.IsNullOrWhiteSpace(root)) return null;
            var roots = new List<string> { root };
            string folders = Path.Combine(root, "steamapps", "libraryfolders.vdf");
            if (File.Exists(folders))
            {
                foreach (Match match in Regex.Matches(File.ReadAllText(folders), @"""path""\s+""([^""]+)"""))
                {
                    string path = match.Groups[1].Value.Replace("\\\\", "\\");
                    if (Directory.Exists(path) && !roots.Contains(path, StringComparer.OrdinalIgnoreCase)) roots.Add(path);
                }
            }
            foreach (string libraryRoot in roots)
            {
                string manifest = Path.Combine(libraryRoot, "steamapps", "appmanifest_" + appId + ".acf");
                if (!File.Exists(manifest)) continue;
                var match = Regex.Match(File.ReadAllText(manifest), @"""installdir""\s+""([^""]+)""");
                if (!match.Success) continue;
                string install = Path.Combine(libraryRoot, "steamapps", "common", match.Groups[1].Value);
                if (Directory.Exists(install)) return install;
            }
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or RegexMatchTimeoutException) { }
        return null;
    }
}
