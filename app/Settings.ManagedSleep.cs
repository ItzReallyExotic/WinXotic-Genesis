using System.Runtime.InteropServices;
using GHelper.Library;
using GHelper.Mode;
using GHelper.UI;

namespace GHelper;

public partial class SettingsForm
{
    private const string DownloadProfile = "cosmic_screen_off_download_mode";
    private const string HibernateAfterDownload = "cosmic_screen_off_download_hibernate";
    private const string DownloadRestoreMode = "cosmic_screen_off_restore_mode";
    private const string DownloadAppliedMode = "cosmic_screen_off_applied_mode";
    private const uint Continuous = 0x80000000, SystemRequired = 1;
    private ScreenOffSession? screenOffDownloads;

    [DllImport("kernel32.dll")]
    private static extern uint SetThreadExecutionState(uint flags);

    [DllImport("user32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool PostMessage(nint window, uint message, nint wParam, nint lParam);

    private void OpenManagedSleepSettings()
    {
        using var page = new RForm { Text = "Power and Quick Resume", ClientSize = new Size(435, 390) };
        var body = new FlowLayoutPanel { Dock = DockStyle.Fill, FlowDirection = FlowDirection.TopDown, WrapContents = false, Padding = new Padding(10) };
        page.Controls.Add(body);
        var list = Modes.GetDictonary().Select(pair => (Id: pair.Key, Name: pair.Value)).Prepend((Id: -1, Name: "Keep current profile")).ToArray();
        var profile = new ControllerComboBox { Width = 390, DropDownStyle = ComboBoxStyle.DropDownList, AccessibleName = "Screen-off download power profile" };
        foreach (var item in list)
        {
            int watts = AppConfig.Get("limit_total_" + item.Id);
            bool applies = AppConfig.Get("auto_apply_power_" + item.Id) == 1;
            profile.Items.Add(watts > 0 && applies ? $"{item.Name} · {watts} W configured" : item.Name);
        }
        profile.SelectedIndex = Math.Max(0, Array.FindIndex(list, item => item.Id == AppConfig.Get(DownloadProfile)));
        profile.SelectionChangeCommitted += (_, _) => AppConfig.Set(DownloadProfile, list[profile.SelectedIndex].Id);
        var session = new GHelper.UI.CosmicLabel { Width = 390, Height = 40, Text = QuickResumeSession.Current?.Title ?? "No tracked local game" };
        var suspend = CosmicControl(QuickResumeSession.Current?.Suspended == true ? "Resume game" : "Suspend game", async () =>
        {
            if (QuickResumeSession.Current is not { } game) return;
            try
            {
                if (game.Suspended) game.Resume();
                else if (ScreenNavigation.Message(page, "Save first. Suspend the tracked game?", "Quick Resume",
                    MessageBoxButtons.YesNo) == DialogResult.Yes) await game.SuspendAsync();
                page.DialogResult = DialogResult.OK;
            }
            catch (Exception ex) when (ex is IOException or InvalidOperationException or System.ComponentModel.Win32Exception)
            { session.Text = ex.Message; }
        });
        suspend.Enabled = QuickResumeSession.Current != null;
        suspend.Width = 390;
        body.Controls.AddRange([session, suspend, profile,
            ActivityToggle("Suspend offline game with Windows sleep", QuickResumeSession.SleepSetting, defaultOn: false),
            ActivityToggle("Hibernate after downloads finish", HibernateAfterDownload)]);
        ScreenNavigation.Show(this, page);
    }

    private async Task FinishDownloadsWithScreenOffAsync()
    {
        if (screenOffDownloads != null) return;
        if (BackgroundActivity.Gameplay || ExoticSaveSync.TransferActive)
        {
            ShowMessage("Finish the active game, stream or save transfer first.", "Screen-off downloads");
            return;
        }
        if (BackgroundActivity.ActiveDownloadCompletion is not { } completion)
        {
            ShowMessage("No WinXotic download is active.", "Screen-off downloads");
            return;
        }

        using var stop = new ScreenOffSession();
        screenOffDownloads = stop;
        try { await CompleteScreenOffDownloadsAsync(stop, completion); }
        finally { screenOffDownloads = null; }
    }

    private async Task CompleteScreenOffDownloadsAsync(ScreenOffSession stop, Task<bool> completion)
    {
        uint previousExecution = SetThreadExecutionState(Continuous | SystemRequired);
        if (previousExecution == 0)
        {
            ShowMessage("Windows could not keep this download session awake.", "Screen-off downloads");
            return;
        }

        bool finished = false;
        try
        {
            int before = Modes.GetCurrent();
            int requested = AppConfig.Get(DownloadProfile);
            if (requested >= 0 && requested != before && Modes.Exists(requested))
            {
                AppConfig.SetIntegers(new Dictionary<string, int> { [DownloadRestoreMode] = before, [DownloadAppliedMode] = requested });
                Program.modeControl.SetPerformanceMode(requested);
                AppConfig.Flush();
            }
            if (!PostMessage(Handle, 0x0112, 0xF170, 2))
                throw new System.ComponentModel.Win32Exception(Marshal.GetLastWin32Error());
            finished = await completion.WaitAsync(stop.Token);
        }
        catch (OperationCanceledException) when (stop.Token.IsCancellationRequested) { }
        catch (System.ComponentModel.Win32Exception ex) { ShowMessage(ex.Message, "Screen-off downloads"); }
        finally
        {
            SetThreadExecutionState(previousExecution | Continuous);
            RestoreDownloadPowerProfile();
        }

        await stop.FinishAsync(finished,
            () => !IsDisposed && !Disposing && !BackgroundActivity.Gameplay && !ExoticSaveSync.TransferActive
                && BackgroundActivity.ActiveDownloadCompletion == null,
            QuickResumeSession.PrepareSleepAsync,
            () => Application.SetSuspendState(AppConfig.Is(HibernateAfterDownload) ? PowerState.Hibernate : PowerState.Suspend, false, false),
            QuickResumeSession.ResumeAfterSleep);
    }

    internal static void RestoreDownloadPowerProfile(bool initialize = false)
    {
        int before = AppConfig.Get(DownloadRestoreMode);
        int applied = AppConfig.Get(DownloadAppliedMode);
        if (applied < 0) return;
        if (before >= 0 && Modes.GetCurrent() == applied && Modes.Exists(before))
        {
            if (initialize) Modes.SetCurrent(before);
            else Program.modeControl.SetPerformanceMode(before);
        }
        AppConfig.SetIntegers(new Dictionary<string, int> { [DownloadRestoreMode] = -1, [DownloadAppliedMode] = -1 });
        AppConfig.Flush();
    }

}
