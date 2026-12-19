using System.Diagnostics;
using GHelper.Library;
using GHelper.Mode;

namespace GHelper;

// UI adapter for the decoupled Side Hub game launcher. All launch surfaces use this path so
// fullscreen WinXotic (GenesisFullscreenForm) is never created, shown or activated to start a game.
public partial class SettingsForm
{
    private SideHubGameLaunchService? sideHubLauncher;

    private SideHubGameLaunchService SideHubLauncher => sideHubLauncher ??= new SideHubGameLaunchService(new SideHubLaunchHost(
        IsDisposed: () => IsDisposed || Disposing,
        Confirm: (title, text) => !IsDisposed && !Disposing && ShowMessage(text, title, MessageBoxButtons.YesNo) == DialogResult.Yes,
        Notify: (title, text) => { if (!IsDisposed && !Disposing) ShowMessage(text, title); },
        OnStarted: OnSideHubLaunchStarted,
        BorrowProfile: BorrowSideHubProfile));

    private IDisposable? BorrowSideHubProfile(LibraryGame game)
    {
        if (game.Profile is not int profile || !Modes.GetDictonary().ContainsKey(profile)) return null;
        return Program.modeControl?.BorrowProfile(profile);
    }

    private void OnSideHubLaunchStarted(LibraryGame game, LibraryAction action, Process? process)
    {
        if (IsDisposed || Disposing) return;
        Logger.WriteLine($"Side Hub launch: {game.Name} action={action.Kind} target={action.Name}");
        DismissSideHubAfterLaunch();
        try { refreshHomeGames?.Invoke(); } catch (Exception ex) { Logger.WriteLine("Home refresh after launch failed: " + ex.GetType().Name); }
    }

    private void DismissSideHubAfterLaunch()
    {
        if (IsDisposed || Disposing) return;
        if (Program.SideHubVisibility is { } visibility) visibility.Close("game-launch");
        else HideAllCore();
    }

    internal Task<bool> LaunchLibraryGameFromSideHubAsync(LibraryGame game) => SideHubLauncher.LaunchAsync(game);

    // Direct executable shortcut launch (Side Hub App Shortcuts) with duplicate protection and
    // clean Side Hub dismissal. Keeps playtime/profile behavior for game shortcuts.
    internal async Task<bool> LaunchSideHubShortcutAsync(string path, int? profile, string title, bool games)
    {
        if (IsDisposed || Disposing || string.IsNullOrWhiteSpace(path)) return false;
        string key = "shortcut:" + path;
        if (!LibraryLauncher.TryClaimLaunch(key)) return false;
        try
        {
            if (!File.Exists(path))
            {
                ShowMessage("The selected executable is missing.", title);
                return false;
            }
            using var process = await Task.Run(() => Process.Start(new ProcessStartInfo(path)
            {
                UseShellExecute = true,
                WorkingDirectory = Path.GetDirectoryName(path) ?? ""
            })).ConfigureAwait(true);
            if (IsDisposed || Disposing) return process != null;
            if (games)
            {
                try { await Task.Run(() => new GameLibrary().MarkPlayed(path, TimeSpan.Zero)).ConfigureAwait(true); } catch { }
                if (profile is int mode && Modes.GetDictonary().ContainsKey(mode))
                    Program.modeControl.SetPerformanceMode(mode);
                refreshHomeGames?.Invoke();
            }
            DismissSideHubAfterLaunch();
            return process != null;
        }
        catch (Exception ex)
        {
            Logger.WriteLine("Side Hub shortcut launch failed: " + ex.Message);
            if (!IsDisposed && !Disposing) ShowMessage(ex.Message, title);
            return false;
        }
        finally
        {
            // Short duplicate guard for fire-and-forget executable shortcuts.
            _ = Task.Delay(2000).ContinueWith(_ => LibraryLauncher.ReleaseLaunch(key), TaskScheduler.Default);
        }
    }
}
