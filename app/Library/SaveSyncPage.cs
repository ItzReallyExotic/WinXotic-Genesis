using GHelper.UI;
using System.Text.Json;
using System.Xml;

namespace GHelper.Library;

internal sealed class SaveSyncPage : RForm
{
    internal SaveSyncPage(string game, string title)
    {
        Text = "Save Sync · " + title;
        ClientSize = new Size(480, 590);
        var body = new FlowLayoutPanel { Dock = DockStyle.Fill, FlowDirection = FlowDirection.TopDown,
            WrapContents = false, AutoScroll = true, Padding = new Padding(12) };
        HiddenScrollbars.Attach(body);
        Controls.Add(body);
        var saved = ExoticSaveSync.Get(game);
        var local = Field("Local game save file", saved?.Local);
        var folder = Field("Existing Syncthing folder ID", saved?.FolderId);
        var shared = Field("Shared filename (same on each device)", saved?.SharedName);
        ExoticSaveSync.Mapping Fields() => new(local.Text.Trim(), folder.Text.Trim(), shared.Text.Trim());
        var status = new GHelper.UI.CosmicLabel { Width = 410, Height = 85, AutoEllipsis = true };
        body.Controls.Add(status);
        var lifetime = new CancellationTokenSource();
        Disposed += (_, _) => { lifetime.Cancel(); lifetime.Dispose(); };
        bool busy = false;
        Button("Choose local save file", () =>
        {
            using var chooser = new OpenFileDialog { Title = "Choose this game’s save file", CheckFileExists = true, RestoreDirectory = true };
            if (busy) return;
            if (ScreenNavigation.Pick(this, chooser) == DialogResult.OK)
            {
                local.Text = chooser.FileName;
                if (shared.TextLength == 0) shared.Text = Path.GetFileName(chooser.FileName);
            }
        });
        Button("Enable or update this game", async () => await Run(async token =>
        {
            var mapping = Fields();
            await ExoticSaveSync.ResolveAsync(mapping, token);
            if (IsDisposed || token.IsCancellationRequested) return "Canceled.";
            ExoticSaveSync.Set(game, mapping);
            return "Save location verified and enabled. Use the same shared filename on each device.";
        }, requireSaved: false));
        Button("Disable this game", async () => await Run(_ =>
        {
            ExoticSaveSync.Set(game, null);
            return Task.FromResult("Disabled. Existing saves and backups are kept.");
        }, requireSaved: false));
        Button("Sync now", async () => await Run(token => ExoticSaveSync.SyncAsync(game, token)));
        Button("Keep local version", async () => await ResolveConflict(true));
        Button("Use shared version", async () => await ResolveConflict(false));
        Button("Restore local backup", async () => await Run(async token =>
        {
            var files = ExoticSaveSync.Backups(game);
            if (files.Length == 0) return "No local backup is available.";
            using var picker = new OpenFileDialog { Title = "Restore a WinXotic backup", InitialDirectory = Path.GetDirectoryName(files[0]),
                Filter = "WinXotic save snapshots (*.save)|*.save", CheckFileExists = true, RestoreDirectory = true };
            if (ScreenNavigation.Pick(this, picker) != DialogResult.OK) return "Restore canceled.";
            bool restored = await ExoticSaveSync.RestoreAsync(game, Fields(), picker.FileName, versions =>
                ScreenNavigation.Message(this,
                    $"Current save: {versions.Local?.ToString() ?? "missing"}\nBackup: {versions.Shared}\n\n" +
                    "Restore this backup locally? WinXotic will keep a snapshot of the current save.",
                    "Compare save and backup", MessageBoxButtons.YesNo) == DialogResult.Yes, token);
            if (!restored) return "Restore canceled. No save was changed.";
            return "Backup restored locally. Use Sync now when you want to reconcile it.";
        }));
        Button("Preserve interrupted local save", async () => await Recover(false));
        Button("Preserve interrupted shared save", async () => await Recover(true));

        async Task Recover(bool useShare)
        {
            await Run(token =>
            {
                if (ScreenNavigation.Message(this,
                    "Keep verified snapshots of the current save and any interrupted replacements? " +
                    "Original recovery files on the same volume will move to the backup archive. The active save stays in place.",
                    useShare ? "Review shared recovery files" : "Review local recovery files", MessageBoxButtons.YesNo) != DialogResult.Yes)
                    return Task.FromResult("Recovery canceled.");
                return ExoticSaveSync.RecoverAsync(game, Fields(), useShare, token);
            });
        }
        var help = new GHelper.UI.CosmicLabel { Width = 410, Height = 58,
            Text = "Use a Syncthing folder you already share with an authorized device. Keep the game’s live save outside that folder. Use a distinct save from Steam Cloud." };
        body.Controls.Add(help);
        Note(saved == null ? "This game has no save mapping." : "This game is configured.");

        TextBox Field(string name, string? value)
        {
            var field = new TextBox { PlaceholderText = name, AccessibleName = name, Width = 410, Text = value ?? "" };
            body.Controls.Add(field);
            return field;
        }
        void Button(string text, Action action)
        {
            var button = new RButton { Width = 410, Height = 34, Text = text, Font = CosmicTypography.Command };
            button.Click += (_, _) => action();
            body.Controls.Add(button);
        }
        void Note(string text)
        {
            if (IsDisposed) return;
            string last = ExoticSaveSync.Last(game);
            status.Text = text + (DateTimeOffset.TryParse(last, out var time)
                ? Environment.NewLine + "Last local reconciliation · " + time.ToLocalTime().ToString("g") : "");
        }
        async Task Run(Func<CancellationToken, Task<string>> operation, bool requireSaved = true)
        {
            if (busy) return;
            busy = true;
            try
            {
                local.ReadOnly = folder.ReadOnly = shared.ReadOnly = true;
                if (requireSaved) ExoticSaveSync.RequireMapping(game, Fields());
                Note(await operation(lifetime.Token));
            }
            catch (OperationCanceledException) when (lifetime.IsCancellationRequested) { }
            catch (Exception ex) when (ex is IOException or InvalidDataException or OperationCanceledException or HttpRequestException or JsonException or XmlException or
                UnauthorizedAccessException or InvalidOperationException or ArgumentException or KeyNotFoundException)
            {
                WinXoticHealth.Failure("Save Sync", ex);
                Note(ex is OperationCanceledException ? "Syncthing timed out. Check the local service before retrying." : ex.Message);
            }
            finally
            {
                busy = false;
                if (!IsDisposed) local.ReadOnly = folder.ReadOnly = shared.ReadOnly = false;
            }
        }
        async Task ResolveConflict(bool useLocal)
        {
            await Run(token => ExoticSaveSync.SyncAsync(game, token, preferLocal: useLocal, preferRemote: !useLocal,
                confirm: versions => ScreenNavigation.Message(this,
                    $"Local: {versions.Local?.ToString() ?? "missing"}\nShared: {versions.Shared?.ToString() ?? "missing"}\n\n" +
                    (useLocal ? "Copy the local save to the share?" : "Replace the local save with the shared version?") +
                    " WinXotic keeps backups of both existing versions.",
                    "Compare save versions", MessageBoxButtons.YesNo) == DialogResult.Yes));
        }
    }
}
