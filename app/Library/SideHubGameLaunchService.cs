using System.Diagnostics;

namespace GHelper.Library;

// Host callbacks used by the decoupled Side Hub launcher. The service itself only knows the
// library, save sync and process tracking; it never constructs fullscreen WinXotic.
internal sealed record SideHubLaunchHost(
    Func<bool> IsDisposed,
    Func<string, string, bool> Confirm,
    Action<string, string> Notify,
    Action<LibraryGame, LibraryAction, Process?> OnStarted,
    Func<LibraryGame, IDisposable?> BorrowProfile);

// Direct game launch pipeline for every Side Hub launch surface: Recent Games, Quick Launch,
// Favorites, shortcuts, Steam/storefront URIs, ROMs and emulators. It keeps playtime tracking,
// profiles, save sync and launch arguments, and dismisses the Side Hub only after a successful start.
internal sealed class SideHubGameLaunchService
{
    private sealed record LaunchSession(LibraryGame Game, LibraryAction Action, Process? Process,
        HashSet<int> Previous, ExoticSaveSync.Mapping? SaveMapping, IDisposable? ProfileLease, string ClaimKey);

    private readonly SideHubLaunchHost host;
    private readonly object gate = new();
    private readonly HashSet<string> pending = new(StringComparer.OrdinalIgnoreCase);

    internal SideHubGameLaunchService(SideHubLaunchHost host) => this.host = host;

    internal async Task<bool> LaunchAsync(LibraryGame game)
    {
        if (game == null || host.IsDisposed()) return false;
        string key = "game:" + (game.Path ?? "");
        lock (gate)
        {
            if (pending.Contains(key) || LibraryLauncher.IsLaunching(key)) return false;
            pending.Add(key);
        }
        if (!LibraryLauncher.TryClaimLaunch(key))
        {
            lock (gate) pending.Remove(key);
            return false;
        }
        string? ownedClaim = key;
        try
        {
            var actions = LibraryLauncher.Actions(game);
            LibraryAction action;
            if (actions.Count == 0)
            {
                if (TryOpenDirectTarget(game.Path))
                {
                    await Task.Run(() => { try { new GameLibrary().MarkPlayed(game.Path, TimeSpan.Zero); } catch { } }).ConfigureAwait(true);
                    host.OnStarted(game, new LibraryAction(game.Name, LibraryActionKind.Storefront, game.Path ?? ""), null);
                    LibraryLauncher.ReleaseLaunch(key);
                    ownedClaim = null;
                    return true;
                }
                if (!host.IsDisposed())
                    host.Notify("Launch", "No launch action is available for " + game.Name + ". Edit Launch actions in the library.");
                return false;
            }

            // The first action is the default play action and keeps its configured arguments, ROM and emulator.
            action = actions[0];
            if (action.Kind == LibraryActionKind.TrustedScript &&
                !host.Confirm("Launch script", $"Run this trusted script?\n\n{action.Target}"))
                return false;
            if (action.Kind == LibraryActionKind.PlayStation && BackgroundActivity.Streaming)
            {
                host.Notify("Launch", "Disconnect the current stream before opening another.");
                return false;
            }
            if (host.IsDisposed()) return false;

            var saveMapping = ExoticSaveSync.Get(game.Path);
            if (saveMapping != null && ExoticSaveSync.Available && AppConfig.IsNotFalse(ExoticSaveSync.Before))
            {
                try { await ExoticSaveSync.SyncAsync(game.Path, CancellationToken.None).ConfigureAwait(true); }
                catch (Exception ex) when (ex is IOException or InvalidDataException or OperationCanceledException or HttpRequestException or InvalidOperationException or
                    UnauthorizedAccessException or ArgumentException or System.Text.Json.JsonException or System.Xml.XmlException or KeyNotFoundException)
                {
                    WinXoticHealth.Failure("Save Sync", ex);
                    if (host.IsDisposed() || !host.Confirm("Save Sync",
                            ex.Message + Environment.NewLine + "Play with the local save and skip synchronization for this session?"))
                        return false;
                    saveMapping = null;
                }
            }
            if (!ExoticSaveSync.TryEnterGame())
            {
                host.Notify("Save Sync", "Wait for the current save transfer to finish and launch again.");
                return false;
            }

            HashSet<int> previous;
            Process? process;
            try
            {
                previous = await Task.Run(() => LibraryLauncher.ExistingProcessIds(action.TrackingExecutable)).ConfigureAwait(true);
                process = await Task.Run(() => LibraryLauncher.Start(action)).ConfigureAwait(true);
            }
            catch (Exception ex)
            {
                ExoticSaveSync.LeaveGame();
                Logger.WriteLine("Side Hub launch failed for " + game.Name + ": " + ex.Message);
                if (!host.IsDisposed())
                {
                    string message = ex is System.ComponentModel.Win32Exception ? ex.Message + " Check Launch actions for this game." : ex.Message;
                    host.Notify("Launch", "Could not launch " + game.Name + ": " + message);
                }
                return false;
            }

            // The launch request succeeded. Record it, dismiss the Side Hub, then track playtime off the UI thread.
            try
            {
                await Task.Run(() => { try { new GameLibrary().MarkPlayed(game.Path, TimeSpan.Zero); } catch { } }).ConfigureAwait(true);
            }
            catch { }

            IDisposable? profileLease = null;
            try { profileLease = host.BorrowProfile(game); }
            catch (Exception ex) { Logger.WriteLine("Launch profile failed for " + game.Name + ": " + ex.Message); }

            if (action.Kind == LibraryActionKind.PlayStation && process != null)
                try { BackgroundActivity.BeginStream(process, playStation: true, profile: action.Console?.Profile); }
                catch (Exception ex) { Logger.WriteLine("Stream tracking failed: " + ex.Message); }

            host.OnStarted(game, action, process);
            ownedClaim = null;
            var session = new LaunchSession(game, action, process, previous, saveMapping, profileLease, key);
            _ = Task.Run(() => TrackAsync(session));
            return true;
        }
        catch (Exception ex)
        {
            Logger.Capture("Side Hub launch failed", ex);
            if (!host.IsDisposed())
                try { host.Notify("Launch", "Could not launch " + game.Name + ": " + ex.Message); } catch { }
            return false;
        }
        finally
        {
            if (ownedClaim != null) LibraryLauncher.ReleaseLaunch(ownedClaim);
            lock (gate) pending.Remove(key);
        }
    }

    private static async Task TrackAsync(LaunchSession session)
    {
        var library = new GameLibrary();
        var watch = Stopwatch.StartNew();
        bool saveActive = true;
        try
        {
            bool hasTracking = !string.IsNullOrWhiteSpace(session.Action.TrackingExecutable);
            Process? tracked = null;
            using (var waited = hasTracking
                ? await LibraryLauncher.WaitForTrackedProcessAsync(session.Action.TrackingExecutable, session.Previous, CancellationToken.None).ConfigureAwait(false)
                : null)
            {
                tracked = waited ?? (!hasTracking && session.Action.Kind is LibraryActionKind.Executable or LibraryActionKind.Emulator or LibraryActionKind.PlayStation
                    ? session.Process : null);
                if (tracked != null)
                {
                    using var quickResume = session.Action.Kind is LibraryActionKind.Executable or LibraryActionKind.Emulator or LibraryActionKind.Storefront
                        ? QuickResumeSession.Track(session.Game.Name, tracked, session.Action.Kind == LibraryActionKind.Emulator ? session.Game.Path : null) : null;
                    await tracked.WaitForExitAsync().ConfigureAwait(false);
                    if (session.Action.Kind is LibraryActionKind.Emulator or LibraryActionKind.PlayStation && tracked.ExitCode != 0)
                        Logger.WriteLine($"{session.Action.Name} exited with code {tracked.ExitCode} for {session.Game.Name}.");
                    library.MarkPlayed(session.Game.Path, watch.Elapsed);
                }
                else
                {
                    // Shell/protocol launches return no direct process; keep a short duplicate guard.
                    await Task.Delay(2000).ConfigureAwait(false);
                }
            }
        }
        catch (Exception ex)
        {
            Logger.WriteLine("Side Hub launch tracking failed: " + ex.GetType().Name + " " + ex.Message);
        }
        finally
        {
            try
            {
                bool syncAfter = session.SaveMapping != null && ExoticSaveSync.Available && AppConfig.IsNotFalse(ExoticSaveSync.After);
                if (syncAfter)
                    await ExoticSaveSync.WaitForSaveWritesAsync(session.SaveMapping!.Local, CancellationToken.None).ConfigureAwait(false);
                if (saveActive)
                {
                    ExoticSaveSync.LeaveGame();
                    saveActive = false;
                }
                if (syncAfter)
                    await ExoticSaveSync.SyncAsync(session.Game.Path, CancellationToken.None, snapshotLocal: true).ConfigureAwait(false);
            }
            catch (Exception ex) when (ex is IOException or InvalidDataException or OperationCanceledException or HttpRequestException or InvalidOperationException or
                UnauthorizedAccessException or ArgumentException or System.Text.Json.JsonException or System.Xml.XmlException or KeyNotFoundException)
            {
                if (saveActive)
                {
                    ExoticSaveSync.LeaveGame();
                    saveActive = false;
                }
                WinXoticHealth.Failure("Save Sync", ex);
                Logger.WriteLine("Side Hub save sync failed: " + ex.Message);
            }
            catch (Exception ex)
            {
                if (saveActive)
                {
                    ExoticSaveSync.LeaveGame();
                    saveActive = false;
                }
                Logger.WriteLine("Side Hub launch cleanup failed: " + ex.GetType().Name);
            }
            if (session.Action.Kind == LibraryActionKind.PlayStation && session.Process != null)
                try { BackgroundActivity.EndStream(session.Process); } catch { }
            try { session.ProfileLease?.Dispose(); } catch (Exception ex) { Logger.WriteLine("Launch profile release failed: " + ex.Message); }
            try { session.Process?.Dispose(); } catch { }
            LibraryLauncher.ReleaseLaunch(session.ClaimKey);
        }
    }

    private static bool TryOpenDirectTarget(string? target)
    {
        if (string.IsNullOrWhiteSpace(target)) return false;
        try
        {
            if (Uri.TryCreate(target, UriKind.Absolute, out var uri) && !uri.IsFile)
            {
                if (uri.Scheme is not ("steam" or "com.epicgames.launcher" or "goggalaxy" or "ms-xbox")) return false;
                using var process = Process.Start(new ProcessStartInfo(uri.AbsoluteUri) { UseShellExecute = true });
                return true;
            }
            if (File.Exists(target))
            {
                using var process = Process.Start(new ProcessStartInfo(target)
                {
                    UseShellExecute = true,
                    WorkingDirectory = Path.GetDirectoryName(target) ?? ""
                });
                return true;
            }
        }
        catch (Exception ex)
        {
            Logger.WriteLine("Direct launch failed: " + ex.Message);
        }
        return false;
    }
}
