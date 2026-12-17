using System.Diagnostics;
using GHelper.UI;

namespace GHelper;

public partial class SettingsForm
{
    private async Task OpenDiagnosticsAsync()
    {
        using var page = new RForm { Text = "Health & Diagnostics", ClientSize = new Size(700, 470), Padding = new Padding(12) };
        var output = new TextBox { Dock = DockStyle.Fill, Multiline = true, ReadOnly = true,
            ScrollBars = ScrollBars.Both, WordWrap = false, AccessibleName = "Diagnostic details" };
        var actions = new FlowLayoutPanel { Dock = DockStyle.Top, AutoSize = true, Padding = new Padding(0, 0, 0, 8) };
        var status = new CosmicLabel { Dock = DockStyle.Bottom, Height = 33 };
        int request = 0;
        async Task ShowLog(bool crash)
        {
            int revision = ++request;
            string value = await Task.Run(() => Logger.ReadLatest(crash));
            if (!page.IsDisposed && revision == request) output.Text = value;
        }
        void Action(string title, Func<Task> work)
        {
            var button = new RButton { Text = title, AutoSize = true, MinimumSize = new Size(85, 32) };
            button.Click += async (_, _) =>
            {
                try { await work(); }
                catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or
                    System.ComponentModel.Win32Exception or System.Runtime.InteropServices.ExternalException)
                { if (!page.IsDisposed) status.Text = ex.Message; }
            };
            actions.Controls.Add(button);
        }
        Action("Subsystem health", () =>
        {
            ++request;
            output.Text = WinXoticHealth.Summary();
            if (output.Text.Length == 0) output.Text = "No subsystem has reported health in this session yet.";
            return Task.CompletedTask;
        });
        Action("Run health checks", async () =>
        {
            int revision = ++request;
            await Task.Run(WinXoticHealth.CheckLibrary);
            await Task.Run(() => Library.MediaDependencies.CheckInstalledAsync(CancellationToken.None));
            if (!page.IsDisposed && revision == request) output.Text = WinXoticHealth.Summary();
        });
        Action("Latest error", () => ShowLog(true));
        Action("Application log", () => ShowLog(false));
        Action("Copy details", async () => { if (output.Text.Length > 0) Clipboard.SetText(output.Text); await Task.CompletedTask; });
        Action("Export text", async () =>
        {
            using var picker = new SaveFileDialog { FileName = "WinXotic-diagnostics.txt", DefaultExt = "txt", Filter = "Text file|*.txt" };
            if (await ScreenNavigation.PickAsync(page, picker) != DialogResult.OK || page.IsDisposed) return;
            string display = $"{Screen.FromControl(page).Bounds.Size}, {page.DeviceDpi} DPI";
            await Task.Run(() => Logger.ExportText(picker.FileName, display));
            if (!page.IsDisposed) status.Text = "Diagnostic text saved.";
        });
        Action("Export ZIP", async () =>
        {
            using var picker = new SaveFileDialog { FileName = "WinXotic-diagnostics.zip", DefaultExt = "zip", Filter = "ZIP archive|*.zip" };
            if (await ScreenNavigation.PickAsync(page, picker) != DialogResult.OK || page.IsDisposed) return;
            string display = $"{Screen.FromControl(page).Bounds.Size}, {page.DeviceDpi} DPI";
            await Task.Run(() => Logger.Export(picker.FileName, display));
            if (!page.IsDisposed) status.Text = "Diagnostic ZIP saved.";
        });
        Action("Open logs folder", () => OpenDiagnosticFolder(Logger.LogDirectory));
        Action("Open crash reports", () => OpenDiagnosticFolder(Logger.CrashDirectory));
        Action("Clear old logs", async () =>
        {
            if (ScreenNavigation.Message(page, "Keep the latest error and the current application log. Clear older files?",
                "Clear old diagnostics", MessageBoxButtons.YesNo) != DialogResult.Yes) return;
            await Task.Run(Logger.ClearOld);
            if (!page.IsDisposed) status.Text = "Older diagnostic files cleared.";
        });
        actions.Controls.Add(ActivityToggle("Verbose diagnostics", "cosmic_diagnostics_verbose"));
        page.Controls.Add(output);
        page.Controls.Add(status);
        page.Controls.Add(actions);
        await ScreenNavigation.ShowAsync(this, page);
    }

    private static Task OpenDiagnosticFolder(string path)
    {
        Directory.CreateDirectory(path);
        Process.Start(new ProcessStartInfo(path) { UseShellExecute = true })?.Dispose();
        return Task.CompletedTask;
    }
}
