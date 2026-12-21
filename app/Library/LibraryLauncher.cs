using System.Collections.Concurrent;
using System.Diagnostics;
using System.Runtime.InteropServices;

namespace GHelper.Library;

internal enum LibraryActionKind { Executable, Shortcut, Storefront, Emulator, TrustedScript, PlayStation }

internal sealed record LibraryAction(string Name, LibraryActionKind Kind, string Target, string Arguments = "",
    string WorkingDirectory = "", string Rom = "", string TrackingExecutable = "",
    GHelper.Streaming.PlayStationConsole? Console = null)
{
    public override string ToString() => Name;
}

internal static class LibraryLauncher
{
    // Shared, thread-safe launch claims prevent duplicate requests from the Side Hub and fullscreen UI.
    private static readonly ConcurrentDictionary<string, byte> launchClaims = new(StringComparer.OrdinalIgnoreCase);

    internal static bool TryClaimLaunch(string key) => launchClaims.TryAdd(key, 0);
    internal static void ReleaseLaunch(string key) => launchClaims.TryRemove(key, out _);
    internal static bool IsLaunching(string key) => launchClaims.ContainsKey(key);

    internal static IReadOnlyList<LibraryAction> Actions(LibraryGame game)
    {
        if (game.Actions is { Length: > 0 } configured) return configured;
        string path = game.Path ?? "";
        if (IsStorefrontUri(path))
            return [new LibraryAction(StorefrontName(path), LibraryActionKind.Storefront, path)];
        if (!string.IsNullOrWhiteSpace(game.StoreIdentity) && IsStorefrontUri(game.StoreIdentity))
            return [new LibraryAction(StorefrontName(game.StoreIdentity), LibraryActionKind.Storefront, game.StoreIdentity)];
        string extension = Path.GetExtension(path);
        if (extension.Equals(".exe", StringComparison.OrdinalIgnoreCase))
            return [new LibraryAction("Play", LibraryActionKind.Executable, path)];
        if (extension.Equals(".lnk", StringComparison.OrdinalIgnoreCase))
            return [new LibraryAction("Play", LibraryActionKind.Shortcut, path)];
        return [];
    }

    private static bool IsStorefrontUri(string value) =>
        Uri.TryCreate(value, UriKind.Absolute, out var uri) && !uri.IsFile &&
        uri.Scheme is "steam" or "com.epicgames.launcher" or "goggalaxy" or "ms-xbox";

    private static string StorefrontName(string value) =>
        Uri.TryCreate(value, UriKind.Absolute, out var uri) && uri.Scheme == "steam" ? "Steam" : "Storefront";

    internal static Process? Start(LibraryAction action, bool fromAxiom = false)
    {
        var info = Build(action);
        var process = Process.Start(info);
        if (Intelligence.AxiomBridge.RemoteActive)
            _ = Task.Run(() => Intelligence.AxiomBridge.Send("game_start", timeoutMs: 900));
        else Intelligence.IntelligenceService.Shared.EndForGame(fromAxiom);
        return process;
    }

    internal static HashSet<int> ExistingProcessIds(string executable)
    {
        if (string.IsNullOrWhiteSpace(executable)) return [];
        var name = Path.GetFileNameWithoutExtension(executable);
        if (string.IsNullOrWhiteSpace(name)) return [];
        var ids = new HashSet<int>();
        foreach (var process in Process.GetProcessesByName(name))
        {
            using (process) ids.Add(process.Id);
        }
        return ids;
    }

    internal static async Task<Process?> WaitForTrackedProcessAsync(string executable, HashSet<int> existing, CancellationToken token)
    {
        if (string.IsNullOrWhiteSpace(executable)) return null;
        string full = Path.GetFullPath(executable);
        string name = Path.GetFileNameWithoutExtension(full);
        var deadline = Stopwatch.StartNew();
        while (deadline.Elapsed < TimeSpan.FromSeconds(45))
        {
            token.ThrowIfCancellationRequested();
            Process? match = null;
            foreach (var candidate in Process.GetProcessesByName(name))
            {
                try
                {
                    if (match == null && !existing.Contains(candidate.Id) && !candidate.HasExited &&
                        string.Equals(candidate.MainModule?.FileName, full, StringComparison.OrdinalIgnoreCase))
                    {
                        match = candidate;
                        continue;
                    }
                }
                catch (Exception ex) when (ex is InvalidOperationException or System.ComponentModel.Win32Exception) { }
                candidate.Dispose();
            }
            if (match != null) return match;
            await Task.Delay(1000, token).ConfigureAwait(false);
        }
        return null;
    }

    internal static ProcessStartInfo Build(LibraryAction action)
    {
        if (action.Kind == LibraryActionKind.PlayStation)
        {
            var console = action.Console ?? throw new InvalidOperationException("Re-add this console from Exotic PlayStation.");
            string client = GHelper.Streaming.PlayStationBackend.Find() ??
                throw new IOException("Install Chiaki-ng from Exotic PlayStation before connecting.");
            return GHelper.Streaming.PlayStationBackend.BuildStart(client,
                GHelper.Streaming.PlayStationBackend.StreamArguments(console.Nickname, console.Address, console.Profile, console.Presentation));
        }
        if (action.Kind == LibraryActionKind.Storefront)
        {
            if (!Uri.TryCreate(action.Target, UriKind.Absolute, out var uri) ||
                uri.Scheme is not ("steam" or "com.epicgames.launcher" or "goggalaxy" or "ms-xbox"))
                throw new InvalidOperationException($"The storefront link is not supported: {action.Target}. Use a Steam, Epic, GOG or Xbox link in Launch actions.");
            return new ProcessStartInfo(uri.AbsoluteUri) { UseShellExecute = true };
        }

        if (string.IsNullOrWhiteSpace(action.Target))
            throw new InvalidOperationException("This launch action has no target file. Edit Launch actions for this game.");
        string target = Path.GetFullPath(action.Target);
        string extension = Path.GetExtension(target);
        string expected = action.Kind switch
        {
            LibraryActionKind.Shortcut => ".lnk",
            LibraryActionKind.TrustedScript => ".ps1",
            _ => ".exe"
        };
        if (!extension.Equals(expected, StringComparison.OrdinalIgnoreCase) || !File.Exists(target))
        {
            string label = action.Kind switch
            {
                LibraryActionKind.Shortcut => "shortcut (.lnk)",
                LibraryActionKind.TrustedScript => "script (.ps1)",
                LibraryActionKind.Emulator => "emulator (.exe)",
                _ => "executable (.exe)"
            };
            throw new FileNotFoundException($"The launch {label} could not be found: {target}. Edit Launch actions for this game.", target);
        }

        string working = string.IsNullOrWhiteSpace(action.WorkingDirectory) ? Path.GetDirectoryName(target)! : Path.GetFullPath(action.WorkingDirectory);
        if (!Directory.Exists(working))
            throw new DirectoryNotFoundException($"The working directory does not exist: {working}. Edit Launch actions for this game.");
        string executable = action.Kind == LibraryActionKind.TrustedScript
            ? Path.Combine(Environment.SystemDirectory, "WindowsPowerShell", "v1.0", "powershell.exe") : target;
        var info = new ProcessStartInfo(executable)
        {
            WorkingDirectory = working,
            UseShellExecute = action.Kind != LibraryActionKind.TrustedScript
        };
        if (action.Kind == LibraryActionKind.TrustedScript)
        {
            info.ArgumentList.Add("-NoProfile");
            info.ArgumentList.Add("-File");
            info.ArgumentList.Add(target);
        }
        if (action.Kind == LibraryActionKind.Emulator)
        {
            if (string.IsNullOrWhiteSpace(action.Rom) || !File.Exists(action.Rom))
                throw new FileNotFoundException($"The ROM file could not be found: {action.Rom}. Edit Launch actions for this game.", action.Rom);
            string rom = Path.GetFullPath(action.Rom);
            var args = SplitArguments(action.Arguments);
            foreach (var value in args)
                info.ArgumentList.Add(value.Replace("{rom}", rom, StringComparison.OrdinalIgnoreCase));
            if (!args.Any(value => value.Contains("{rom}", StringComparison.OrdinalIgnoreCase))) info.ArgumentList.Add(rom);
        }
        else
        {
            foreach (var value in SplitArguments(action.Arguments)) info.ArgumentList.Add(value);
        }
        return info;
    }

    private static string[] SplitArguments(string arguments)
    {
        if (string.IsNullOrWhiteSpace(arguments)) return [];
        nint result = CommandLineToArgvW("winxotic " + arguments, out int count);
        if (result == 0) throw new InvalidOperationException("Windows could not parse the launch arguments.");
        try
        {
            return Enumerable.Range(1, count - 1).Select(i =>
                Marshal.PtrToStringUni(Marshal.ReadIntPtr(result, i * IntPtr.Size)) ?? "").ToArray();
        }
        finally { LocalFree(result); }
    }

    [DllImport("shell32.dll", CharSet = CharSet.Unicode)]
    private static extern nint CommandLineToArgvW(string command, out int count);

    [DllImport("kernel32.dll")]
    private static extern nint LocalFree(nint memory);
}
