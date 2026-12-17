using GHelper.UI;

namespace GHelper.Library;

internal sealed partial class LibraryTrailer
{
    internal static void Configure(Form owner, bool trailerTab = false, LibraryMediaQueue? queue = null,
        LibraryGame? selected = null, Func<LibraryGame, Task>? steam = null, Func<LibraryGame, Task>? youtube = null)
    {
        using var dialog = new LibraryDialog
        {
            Text = "Media and metadata settings", Icon = WinXoticBrand.AppIcon, ClientSize = new Size(615, 550),
            FormBorderStyle = FormBorderStyle.Sizable
        };
        var tabs = new TabControl { Dock = DockStyle.Fill, DrawMode = TabDrawMode.OwnerDrawFixed, Padding = new Point(16, 9), HotTrack = true };
        tabs.DrawItem += (_, args) =>
        {
            if (args.Index < 0 || args.Index >= tabs.TabPages.Count) return;
            var accent = RForm.CosmicAccents[args.Index % RForm.CosmicAccents.Length];
            bool active = args.Index == tabs.SelectedIndex;
            var bounds = Rectangle.Inflate(tabs.GetTabRect(args.Index), -1, -1);
            using var surface = new SolidBrush(active ? Color.FromArgb(34, 38, 58) : Color.FromArgb(20, 23, 35));
            args.Graphics.FillRectangle(surface, bounds);
            if (active)
            {
                using var highlight = new SolidBrush(accent);
                args.Graphics.FillRectangle(highlight, bounds.Left, bounds.Bottom - 3, bounds.Width, 3);
            }
            TextRenderer.DrawText(args.Graphics, tabs.TabPages[args.Index].Text, tabs.Font, bounds,
                active ? Color.White : accent, TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter |
                TextFormatFlags.EndEllipsis | TextFormatFlags.NoPrefix);
        };
        TableLayoutPanel AddTab(string title)
        {
            var page = new TabPage(title) { BackColor = RForm.formBack, ForeColor = RForm.foreMain };
            var grid = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 2, AutoScroll = true, Padding = new Padding(12) };
            HiddenScrollbars.Attach(grid);
            grid.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 55));
            grid.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 45));
            page.Controls.Add(grid);
            tabs.TabPages.Add(page);
            return grid;
        }
        var fields = AddTab("Trailer Settings");
        var apply = new List<Action>();
        void Row(string label, Control control)
        {
            int row = fields.RowCount++;
            fields.RowStyles.Add(new RowStyle(SizeType.AutoSize));
            fields.Controls.Add(new GHelper.UI.CosmicLabel { Text = label, AutoSize = true, Margin = new Padding(3, 8, 3, 8) }, 0, row);
            fields.Controls.Add(control, 1, row);
            control.Dock = DockStyle.Top;
            control.AccessibleName = label;
        }
        void Toggle(string label, string key, bool defaultValue = false)
        {
            var input = new CheckBox { Checked = AppConfig.Get(key, defaultValue ? 1 : 0) == 1, AutoSize = true };
            Row(label, input);
            apply.Add(() => AppConfig.Set(key, input.Checked ? 1 : 0));
        }
        void Number(string label, string key, int min, int max, int fallback)
        {
            var input = new NumericUpDown { Minimum = min, Maximum = max, Value = Math.Clamp(AppConfig.Get(key, fallback), min, max) };
            Row(label, input);
            apply.Add(() => AppConfig.Set(key, (int)input.Value));
        }

        Toggle("Play trailers in the library background", "cosmic_trailer_enabled", true);
        var sound = new CheckBox { AutoSize = true, Checked = !AppConfig.Is("cosmic_trailer_mute") };
        Row("Trailer sound", sound);
        apply.Add(() => AppConfig.Set("cosmic_trailer_mute", sound.Checked ? 0 : 1));
        var volume = new TrackBar { Minimum = 0, Maximum = 100, TickFrequency = 10, Value = Math.Clamp(AppConfig.Get("cosmic_trailer_volume", 20), 0, 100) };
        Row("Trailer volume", volume);
        var volumeReadout = new GHelper.UI.CosmicLabel { Text = $"{volume.Value}%", AutoSize = true, TextAlign = ContentAlignment.MiddleLeft };
        Row("Volume level", volumeReadout);
        volume.ValueChanged += (_, _) => volumeReadout.Text = $"{volume.Value}%";
        volume.Enabled = sound.Checked;
        sound.CheckedChanged += (_, _) => volume.Enabled = sound.Checked;
        apply.Add(() => AppConfig.Set("cosmic_trailer_volume", volume.Value));
        var presentation = new RComboBox { DropDownStyle = ComboBoxStyle.DropDownList };
        presentation.Items.AddRange(["Full trailers", "Micro trailers", "Micro then full", "Static artwork"]);
        presentation.SelectedIndex = Math.Clamp(AppConfig.Get("cosmic_trailer_presentation", 0), 0, 3);
        Row("Background media", presentation);
        apply.Add(() => AppConfig.Set("cosmic_trailer_presentation", presentation.SelectedIndex));
        Toggle("Mute micro trailers", "cosmic_micro_mute", true);
        Number("Generated micro duration (seconds)", "cosmic_micro_seconds", 5, 10, 6);
        Number("Generated micro height (pixels)", "cosmic_micro_height", 240, 720, 360);
        Number("Scenes in generated micro trailers", "cosmic_micro_clips", 1, 4, 3);
        Number("Switch to full after (seconds)", "cosmic_micro_dwell", 2, 30, 7);
        Toggle("Loop the selected trailer", "cosmic_trailer_loop", true);
        Toggle("Stop trailers when the library loses focus", "cosmic_trailer_stop_inactive", true);
        Number("Selection delay (0 = instant)", "cosmic_trailer_delay_ms", 0, 5000, 0);
        Number("Fullscreen cinematic idle (milliseconds)", "cosmic_cinematic_idle_ms", 3000, 15000, 4000);
        Number("Video dimming (%)", "cosmic_trailer_dim", 0, 70, 20);
        Number("Library panel opacity (%)", "cosmic_trailer_panels", 75, 100, 90);
        Toggle("Pause downloads and autoplay on battery", "cosmic_media_save_battery");
        fields = AddTab("Downloads and Storage");
        Toggle("Automatically cache matched trailers", "cosmic_trailer_auto_download", true);
        Toggle("Find public YouTube links for missing trailers", "cosmic_youtube_auto_discover", true);
        var channels = new TextBox { Text = AppConfig.GetString("cosmic_youtube_channels", ""),
            PlaceholderText = "Comma-separated YouTube channel IDs", MaxLength = 4096 };
        Row("Optional channel allowlist", channels);
        apply.Add(() => AppConfig.Set("cosmic_youtube_channels", channels.Text.Trim()));
        var quality = new RComboBox { DropDownStyle = ComboBoxStyle.DropDownList };
        int[] heights = [480, 720, 1080];
        quality.Items.AddRange(heights.Select(height => (object)(height + "p preferred")).ToArray());
        quality.SelectedIndex = Math.Max(0, Array.IndexOf(heights, AppConfig.Get("cosmic_trailer_quality", 720)));
        Row("Download quality", quality);
        apply.Add(() => AppConfig.Set("cosmic_trailer_quality", heights[quality.SelectedIndex]));
        var source = new RComboBox { DropDownStyle = ComboBoxStyle.DropDownList };
        source.Items.AddRange(["Steam first", "Approved trailer links first"]);
        source.SelectedIndex = AppConfig.Is("cosmic_trailer_authorized_first") ? 1 : 0;
        Row("Trailer source priority", source);
        apply.Add(() => AppConfig.Set("cosmic_trailer_authorized_first", source.SelectedIndex));
        Number("Trailer storage limit (MB)", "cosmic_trailer_storage_mb", 512, 102400, 65536);
        var folder = new RButton { AutoSize = true, Text = "Choose folder" };
        string location = AppConfig.GetString("cosmic_trailer_storage", "");
        folder.Click += (_, _) =>
        {
            using var picker = new FolderBrowserDialog { Description = "Select a directory for new WinXotic trailer downloads" };
            if (LibraryDialog.ShowPicker(dialog, picker) == DialogResult.OK)
            {
                location = picker.SelectedPath;
                folder.Text = Path.GetFileName(location.TrimEnd(Path.DirectorySeparatorChar));
            }
        };
        Row("Storage location for new trailers", folder);
        apply.Add(() => AppConfig.Set("cosmic_trailer_storage", location));
        fields = AddTab("Metadata and Providers");
        Toggle("Automatically fill missing metadata", "cosmic_metadata_auto", true);
        var provider = new RComboBox { DropDownStyle = ComboBoxStyle.DropDownList };
        provider.Items.AddRange(["Steam first", "IGDB first"]);
        provider.SelectedIndex = AppConfig.Is("cosmic_igdb_first") ? 1 : 0;
        Row("Metadata provider priority", provider);
        apply.Add(() => AppConfig.Set("cosmic_igdb_first", provider.SelectedIndex));
        foreach (var (label, name, secret) in new[]
        {
            ("SteamGridDB key (this session)", "STEAMGRIDDB_API_KEY", true),
            ("IGDB client ID (this session)", "IGDB_CLIENT_ID", false),
            ("IGDB access token (this session)", "IGDB_ACCESS_TOKEN", true),
            ("IGDB client secret (this session)", "IGDB_CLIENT_SECRET", true)
        })
        {
            var credential = new TextBox { UseSystemPasswordChar = secret, PlaceholderText = "Leave blank to keep current value" };
            Row(label, credential);
            apply.Add(() =>
            {
                if (!string.IsNullOrWhiteSpace(credential.Text))
                    Environment.SetEnvironmentVariable(name, credential.Text.Trim(), EnvironmentVariableTarget.Process);
                credential.Clear();
            });
        }

        fields = AddTab("Media Tools");
        Toggle("Automatically install missing media tools", "cosmic_media_auto_install");
        Toggle("Automatically update media tools", "cosmic_media_auto_update");
        var health = new GHelper.UI.CosmicLabel { Height = 52, Text = MediaDependencies.Status() };
        Row("Installed versions", health);
        var tools = new FlowLayoutPanel { Dock = DockStyle.Bottom, AutoSize = true, Padding = new Padding(8) };
        var save = new RButton { Text = "Save", DialogResult = DialogResult.OK, AutoSize = true };
        using var lifetime = new CancellationTokenSource();
        dialog.FormClosed += (_, _) => lifetime.Cancel();
        var update = new RButton { Text = "Check for Updates", AutoSize = true };
        var repair = new RButton { Text = "Repair Missing or Invalid Tools", AutoSize = true };
        async Task UpdateAsync(bool force)
        {
            update.Enabled = repair.Enabled = false;
            health.Text = "Checking verified media tool releases…";
            var token = lifetime.Token;
            try
            {
                await Task.Run(() => MediaDependencies.UpdateAsync(force, false, token), token);
                if (!dialog.IsDisposed && !token.IsCancellationRequested) health.Text = MediaDependencies.Status();
            }
            catch (OperationCanceledException) when (token.IsCancellationRequested) { }
            catch (Exception ex)
            {
                if (!dialog.IsDisposed && !token.IsCancellationRequested)
                    LibraryDialog.ShowMessage(dialog, ex.Message, "Media dependencies", MessageBoxButtons.OK, MessageBoxIcon.Warning);
            }
            finally
            {
                if (!dialog.IsDisposed && !token.IsCancellationRequested)
                {
                    health.Text = MediaDependencies.Status();
                    update.Enabled = repair.Enabled = true;
                }
            }
        }
        update.Click += async (_, _) => await UpdateAsync(false);
        repair.Click += async (_, _) => await UpdateAsync(true);
        tools.Controls.AddRange([save, new RButton { Text = "Cancel", DialogResult = DialogResult.Cancel, AutoSize = true }]);
        Row("Check for stable media updates", update);
        Row("Repair media dependencies", repair);
        if (queue != null)
        {
            fields = AddTab("Trailer Management");
            var catalog = new GameLibrary();
            var scope = new RComboBox { DropDownStyle = ComboBoxStyle.DropDownList };
            scope.Items.Add("Entire WinXotic catalog");
            if (selected != null) scope.Items.Add(selected.Name);
            scope.SelectedIndex = 0;
            Row("Apply to", scope);
            IEnumerable<LibraryGame> Games() => scope.SelectedIndex == 1 && selected != null ? [selected] : catalog.Games();
            void Command(string label, Action action)
            {
                var button = new RButton { Text = label, Height = 36, AutoSize = true };
                button.Click += (_, _) => action();
                int row = fields.RowCount++;
                fields.RowStyles.Add(new RowStyle(SizeType.AutoSize));
                fields.Controls.Add(button, 0, row);
                fields.SetColumnSpan(button, 2);
            }
            Command("Import All Missing Trailers", () => queue.Enqueue(Games(), false, true, micro: false));
            Command("Generate All Missing Micro Trailers", () => queue.Enqueue(Games(), false, false, micro: true));
            Command("Import All Missing Media", () => queue.Enqueue(Games(), true, true));
            Command("Verify Existing Media", () => queue.Enqueue(Games(), false, false, verify: true));
            Command("Retry Failed Imports", () => queue.Retry(scope.SelectedIndex == 1 ? selected?.Path : null));
            Command("Repair Media Dependencies", async () => await UpdateAsync(true));
            Command("Update Media Dependencies", async () => await UpdateAsync(false));
            Command("View Import Queue", () => queue.ShowQueue(dialog));
            Command("Export Media Diagnostics", () => queue.Export(dialog));
            if (selected != null && steam != null) Command("Search Steam Trailers", async () => await steam(selected));
            if (selected != null && youtube != null) Command("Search YouTube Trailers", async () => await youtube(selected));
        }
        var credentials = new GHelper.UI.CosmicLabel
        {
            Dock = DockStyle.Bottom, Height = 41, Padding = new Padding(8),
            Text = $"SteamGridDB API key: {(CosmicArtwork.HasProviderKey ? "available" : "missing")} · IGDB credentials: {(LibraryMetadataProviders.IgdbAvailable ? "available" : "missing")}"
        };
        dialog.Controls.Add(tabs);
        dialog.Controls.Add(credentials);
        dialog.Controls.Add(tools);
        dialog.AcceptButton = save;
        tabs.SelectedIndex = trailerTab ? 0 : queue != null ? tabs.TabPages.Count - 1 : 2;
        dialog.ApplyTrailerChrome();
        if (GHelper.UI.ScreenNavigation.Show(owner, dialog) != DialogResult.OK) return;
        foreach (var write in apply) write();
        MediaDependencies.RequestMaintenance();
    }
}
