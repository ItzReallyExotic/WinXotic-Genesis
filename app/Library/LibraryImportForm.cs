using GHelper.UI;

namespace GHelper.Library;

internal sealed class LibraryImportForm : LibraryDialog
{
    private readonly CheckedListBox results = new() { Dock = DockStyle.Fill, CheckOnClick = true, AccessibleName = "Select games to import" };
    private readonly Label status = new GHelper.UI.CosmicLabel() { Dock = DockStyle.Bottom, Height = 75, TextAlign = ContentAlignment.MiddleLeft };
    private readonly CancellationTokenSource lifetime = new();
    private bool busy;
    private readonly FlowLayoutPanel tools = new() { Dock = DockStyle.Top, AutoSize = true, Padding = new Padding(8) };
    private readonly ListBox recentRoms = new() { Dock = DockStyle.Fill, Visible = false, TabStop = false, AccessibleName = "Recently saved ROMs" };
    private readonly List<LibraryGame> committedRoms = [];
    private readonly RButton confirmRom, cancelRom, doneRom;
    private CancellationTokenSource? romOperation;
    private (string Source, string Emulator, bool Folder, EmulatorScan? Custom)? pendingRom;

    internal LibraryImportForm(bool recompiledOnly = false, bool romOnly = false)
    {
        Text = "Smart Library";
        Icon = WinXoticBrand.AppIcon;
        ClientSize = new Size(680, 465);
        StartPosition = FormStartPosition.CenterParent;
        if (recompiledOnly)
        {
            Text = "Recompiled Games";
            tools.Controls.AddRange([Button("Scan default Recomp Library", ScanRecompiledAsync),
                Button("Scan an existing installation folder", PickRecompiledAsync)]);
            Shown += async (_, _) => await ScanRecompiledAsync();
        }
        else if (romOnly)
        {
            Text = "Add ROM";
            status.Text = "Choose one ROM or import a folder and its subfolders.";
            tools.Controls.AddRange([Button("Add one ROM", AddRomAsync), Button("Bulk import ROM folder", ScanEmulatorAsync)]);
        }
        else
        {
            tools.Controls.AddRange([Button("Scan PC folder", ScanFolderAsync), Button("Scan installed Steam games", ScanSteamAsync), Button("Scan installed Epic games", () => ScanAsync(EpicLibraryDiscovery.ScanInstalled)),
                Button("Add ROM file", AddRomAsync), Button("Scan ROM folder", ScanEmulatorAsync), Button("Open Playnite JSON export", OpenPlayniteAsync),
                Button("Find recompiled games", ScanRecompiledAsync), Button("Scan recompilation folder", PickRecompiledAsync)]);
        }
        var footer = new FlowLayoutPanel { Dock = DockStyle.Bottom, AutoSize = true, Padding = new Padding(8) };
        var rescan = new CheckBox { Text = "Rescan saved ROM profiles on library open", AutoSize = true,
            Checked = AppConfig.IsNotFalse("cosmic_rescan_roms") };
        rescan.CheckedChanged += (_, _) => AppConfig.Set("cosmic_rescan_roms", rescan.Checked ? 1 : 0);
        if (!romOnly)
        {
            footer.Controls.Add(Button("Select all", () => { SetChecked(true); return Task.CompletedTask; }));
            footer.Controls.Add(Button("Select none", () => { SetChecked(false); return Task.CompletedTask; }));
            footer.Controls.Add(Button("Import selected", () =>
            {
                if (!busy) DialogResult = DialogResult.OK;
                return Task.CompletedTask;
            }));
        }
        confirmRom = Button("Confirm import", ConfirmRomAsync);
        cancelRom = Button("Cancel import", () =>
        {
            romOperation?.Cancel();
            status.Text = "Canceling after the current disk operation…";
            return Task.CompletedTask;
        });
        doneRom = Button("Done", () => { if (!busy) DialogResult = DialogResult.Cancel; return Task.CompletedTask; });
        foreach (var button in new[] { confirmRom, cancelRom, doneRom }) { button.Visible = false; footer.Controls.Add(button); }
        if (!recompiledOnly) footer.Controls.Add(Button("Advanced emulator setup", AdvancedEmulatorAsync));
        if (!recompiledOnly) footer.Controls.Add(rescan); else rescan.Dispose();
        Controls.Add(results);
        Controls.Add(recentRoms);
        Controls.Add(status);
        Controls.Add(footer);
        Controls.Add(tools);
        FormClosing += (_, e) =>
        {
            if (romOperation == null || e.CloseReason != CloseReason.UserClosing) return;
            e.Cancel = true;
            romOperation.Cancel();
            status.Text = "Canceling after the current disk operation…";
        };
        Disposed += (_, _) => { lifetime.Cancel(); lifetime.Dispose(); };
    }

    internal ImportedGame[] Selected => results.CheckedItems.Cast<ImportedGame>().ToArray();
    internal IReadOnlyList<LibraryGame> CommittedRoms => committedRoms;

    private static RButton Button(string title, Func<Task> action)
    {
        var button = new RButton { Text = title, AutoSize = true, MinimumSize = new Size(80, 30) };
        button.Click += async (_, _) => await action();
        return button;
    }

    private void SetChecked(bool value)
    {
        for (int index = 0; index < results.Items.Count; index++) results.SetItemChecked(index, value);
    }

    private async Task ScanFolderAsync()
    {
        if (busy) return;
        using var folder = new FolderBrowserDialog { Description = "Select a game folder to scan recursively" };
        if (await ScreenNavigation.PickAsync(this, folder) == DialogResult.OK)
            await ScanAsync(token => LibraryImport.ScanExecutables(folder.SelectedPath, token));
    }

    private Task ScanRecompiledAsync() => ScanAsync(RecompiledGameDiscovery.ScanDefault);

    private async Task PickRecompiledAsync()
    {
        if (busy) return;
        using var folder = new FolderBrowserDialog { Description = "Choose an existing Longshot or Hookshot installation folder" };
        if (await ScreenNavigation.PickAsync(this, folder) == DialogResult.OK)
            await ScanAsync(token => RecompiledGameDiscovery.Scan(folder.SelectedPath, token));
    }
    private Task ScanSteamAsync() => ScanAsync(LibraryImport.ScanSteam);

    private async Task OpenPlayniteAsync()
    {
        if (busy) return;
        using var file = new OpenFileDialog { Filter = "Playnite JSON export (*.json)|*.json", CheckFileExists = true };
        if (await ScreenNavigation.PickAsync(this, file) == DialogResult.OK)
            await ScanAsync(token => LibraryImport.ReadPlayniteExport(file.FileName, token));
    }

    private Task AddRomAsync() => ChooseRomAsync(false);
    private Task ScanEmulatorAsync() => ChooseRomAsync(true);

    private async Task ChooseRomAsync(bool folder)
    {
        if (busy) return;
        busy = true;
        try
        {
            string source;
            if (folder)
            {
                using var picker = new FolderBrowserDialog { Description = "Choose the folder containing your ROMs" };
                if (await ScreenNavigation.PickAsync(this, picker) != DialogResult.OK) return;
                source = picker.SelectedPath;
            }
            else
            {
                using var picker = new OpenFileDialog { Title = "Choose the game ROM", Filter = "Game files (*.*)|*.*" };
                if (await ScreenNavigation.PickAsync(this, picker) != DialogResult.OK) return;
                source = picker.FileName;
            }
            using var emulator = new OpenFileDialog { Title = "Choose the emulator executable", Filter = "Emulator executables (*.exe)|*.exe" };
            if (await ScreenNavigation.PickAsync(this, emulator) != DialogResult.OK || IsDisposed) return;
            string executable = emulator.FileName;
            string directory = folder ? source : Path.GetDirectoryName(source)!;
            status.Text = "Reading emulator capabilities…";
            EmulatorScan? profile;
            if (EmulatorProfiles.IsRetroArch(executable))
            {
                var token = lifetime.Token;
                var profiles = await Task.Run(() => EmulatorProfiles.DiscoverRetroArchCores(executable, directory, token), token);
                if (IsDisposed) return;
                if (profiles.Length == 0)
                {
                    status.Text = "No installed RetroArch core definitions were found. Install the core and its info file in RetroArch, then try again.";
                    return;
                }
                profile = await ChooseRetroArchCoreAsync(profiles);
                if (profile == null || IsDisposed)
                {
                    if (!IsDisposed) status.Text = "Core selection canceled.";
                    return;
                }
            }
            else
            {
                profile = await Task.Run(() => folder ? LibraryImport.ResolveScan(executable, directory) :
                    LibraryImport.PreferredScan(executable, directory), lifetime.Token);
            }
            if (!IsDisposed) PrepareRomImport(source, executable, folder, profile);
        }
        catch (OperationCanceledException) { }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or ArgumentException or InvalidOperationException
            or System.Text.Json.JsonException)
        {
            if (!IsDisposed) status.Text = ex.Message;
        }
        finally { busy = false; }
    }

    private async Task<EmulatorScan?> ChooseRetroArchCoreAsync(EmulatorScan[] profiles)
    {
        using var page = new LibraryDialog { Text = "Choose a RetroArch core", ClientSize = new Size(560, 305), Padding = new Padding(14) };
        var panel = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 1, RowCount = 5 };
        panel.RowStyles.Add(new RowStyle(SizeType.Absolute, 36));
        panel.RowStyles.Add(new RowStyle(SizeType.Absolute, 30));
        panel.RowStyles.Add(new RowStyle(SizeType.Absolute, 45));
        panel.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
        panel.RowStyles.Add(new RowStyle(SizeType.Absolute, 42));
        var heading = new CosmicHeading { Text = "Installed RetroArch cores", Font = CosmicTypography.Primary, Dock = DockStyle.Fill };
        var search = new TextBox { PlaceholderText = "Filter by core or platform", AccessibleName = "Search RetroArch cores", Dock = DockStyle.Fill };
        var cores = new RComboBox { Dock = DockStyle.Fill, DropDownStyle = ComboBoxStyle.DropDownList,
            AccessibleName = "RetroArch core and platform", MaxDropDownItems = 10 };
        var details = new CosmicLabel { Dock = DockStyle.Fill, TextAlign = ContentAlignment.TopLeft };
        var accept = new RButton { Text = "Use selected core", DialogResult = DialogResult.OK, MinimumSize = new Size(152, 34), AutoSize = true };
        var back = new RButton { Text = "Back", DialogResult = DialogResult.Cancel, AutoSize = true };
        var controls = new FlowLayoutPanel { Dock = DockStyle.Fill };
        controls.Controls.AddRange([accept, back]);
        page.AcceptButton = accept;
        page.CancelButton = back;
        EmulatorScan? Selection() => (cores.SelectedItem as CoreChoice)?.Profile;
        void Filter()
        {
            string query = search.Text.Trim();
            var old = Selection();
            var filtered = profiles.Where(profile => profile.Name.Contains(query, StringComparison.OrdinalIgnoreCase) ||
                profile.Platform.Contains(query, StringComparison.OrdinalIgnoreCase)).Select(profile => new CoreChoice(profile)).ToArray();
            cores.BeginUpdate();
            try
            {
                cores.Items.Clear();
                cores.Items.AddRange(filtered);
                if (filtered.Length > 0) cores.SelectedIndex = Math.Max(0, Array.FindIndex(filtered, choice => choice.Profile == old));
            }
            finally { cores.EndUpdate(); }
            accept.Enabled = cores.SelectedIndex >= 0;
        }
        cores.SelectedIndexChanged += (_, _) =>
        {
            var selected = Selection();
            details.Text = selected == null ? "No installed core matches your search." :
                $"Formats: {selected.Extensions}" + (selected.InspectZip ? "\r\nZIP supported when it contains one compatible game." : "");
            accept.Enabled = selected != null;
        };
        search.TextChanged += (_, _) => Filter();
        Filter();
        panel.Controls.Add(heading, 0, 0);
        panel.Controls.Add(search, 0, 1);
        panel.Controls.Add(cores, 0, 2);
        panel.Controls.Add(details, 0, 3);
        panel.Controls.Add(controls, 0, 4);
        page.Controls.Add(panel);
        return await ScreenNavigation.ShowAsync(this, page) == DialogResult.OK ? Selection() : null;
    }

    private sealed record CoreChoice(EmulatorScan Profile)
    {
        public override string ToString() => $"{Profile.Platform} · {Profile.Name}";
    }

    private void PrepareRomImport(string source, string emulator, bool folder, EmulatorScan? custom)
    {
        pendingRom = (source, emulator, folder, custom);
        status.Text = $"{Path.GetFileName(Path.TrimEndingDirectorySeparator(source))} · {custom?.Name ?? Path.GetFileName(emulator)}" +
            (folder ? "\r\nSubfolders are included. Confirm to begin importing." : "\r\nConfirm to import this ROM.");
        confirmRom.Visible = true;
        confirmRom.Focus();
    }

    private async Task ConfirmRomAsync()
    {
        if (busy || pendingRom is not { } request) return;
        pendingRom = null;
        busy = true;
        confirmRom.Hide();
        doneRom.Hide();
        cancelRom.Show();
        cancelRom.Focus();
        tools.Enabled = false;
        results.Hide();
        recentRoms.Items.Clear();
        recentRoms.Show();
        status.Text = "Starting ROM import…";
        using var operation = CancellationTokenSource.CreateLinkedTokenSource(lifetime.Token);
        romOperation = operation;
        var progress = new Progress<RomImportProgress>(snapshot =>
        {
            if (!IsDisposed && romOperation == operation && !operation.IsCancellationRequested) DisplayRomProgress(snapshot);
        });
        try
        {
            var result = await RomImport.RunAsync(request.Source, request.Emulator, request.Folder, request.Custom, progress, operation.Token);
            committedRoms.AddRange(result.Games);
            if (IsDisposed) return;
            DisplayRomProgress(result.Progress);
            if (result.Error != null) status.Text += "\r\n" + result.Error;
        }
        finally
        {
            romOperation = null;
            busy = false;
            if (!IsDisposed)
            {
                cancelRom.Hide();
                tools.Enabled = true;
                doneRom.Show();
                doneRom.Focus();
            }
        }
    }

    private void DisplayRomProgress(RomImportProgress progress)
    {
        status.Text = $"{progress.Operation} · {progress.Examined:N0} files checked · {progress.Discovered:N0} ROMs found\r\n" +
            $"{progress.Imported:N0} imported · {progress.Duplicates:N0} duplicates · {progress.Unsupported:N0} other files skipped · {progress.Failed:N0} failed";
        if (recentRoms.Items.Cast<string>().SequenceEqual(progress.Recent)) return;
        recentRoms.BeginUpdate();
        try
        {
            recentRoms.Items.Clear();
            recentRoms.Items.AddRange(progress.Recent);
            if (recentRoms.Items.Count > 0) recentRoms.TopIndex = recentRoms.Items.Count - 1;
        }
        finally { recentRoms.EndUpdate(); }
    }

    private async Task AdvancedEmulatorAsync()
    {
        if (busy) return;
        busy = true;
        try
        {
            using var config = new EmulatorScanForm();
            if (await ScreenNavigation.ShowAsync(this, config) == DialogResult.OK && config.Result is { } scan && !IsDisposed)
                PrepareRomImport(scan.RomDirectory, scan.Emulator, folder: true, scan);
        }
        finally { busy = false; }
    }

    private async Task ScanAsync(Func<CancellationToken, IEnumerable<ImportedGame>> scan)
    {
        if (busy) return;
        busy = true;
        var token = lifetime.Token;
        status.Text = "Scanning…";
        try
        {
            var items = await Task.Run(() => scan(token).DistinctBy(row => row.Game.Path, StringComparer.OrdinalIgnoreCase)
                .Take(3001).OrderBy(row => row.Game.Name, StringComparer.CurrentCultureIgnoreCase).ToArray(), token);
            if (IsDisposed || token.IsCancellationRequested) return;
            recentRoms.Hide();
            results.Show();
            results.BeginUpdate();
            try
            {
                results.Items.Clear();
                foreach (var row in items.Take(3000)) results.Items.Add(row);
            }
            finally { results.EndUpdate(); }
            status.Text = items.Length > 3000 ? "Showing 3,000 matches. Scan a smaller folder for the rest." :
                $"{items.Length} matches. Check the games you want to import.";
        }
        catch (OperationCanceledException) when (token.IsCancellationRequested) { }
        catch (Exception ex) { if (!IsDisposed) status.Text = ex.Message; }
        finally { busy = false; }
    }

    private sealed class EmulatorScanForm : LibraryDialog
    {
        private static readonly string[] Labels =
            ["Scan name", "Emulator executable", "Working directory", "Arguments ({rom} inserts ROM)", "ROM extensions", "Platform", "ROM directory"];
        private readonly TextBox[] fields = Labels.Select((name, index) => index switch
        {
            1 => (TextBox)new BrowsePathField(name, "Emulator executable (*.exe)|*.exe"),
            2 or 6 => new BrowsePathField(name),
            _ => new TextBox { AccessibleName = name, Dock = DockStyle.Fill }
        }).ToArray();

        private readonly Label validation = new CosmicLabel { Dock = DockStyle.Bottom, Height = 34, Visible = false };
        private bool validating;
        private EmulatorScan? selectedProfile;
        internal EmulatorScan? Result { get; private set; }

        internal EmulatorScanForm()
        {
            Text = "Emulator scan profile";
            Icon = WinXoticBrand.AppIcon;
            ClientSize = new Size(665, 332);
            StartPosition = FormStartPosition.CenterParent;
            var grid = new TableLayoutPanel { Dock = DockStyle.Fill, Padding = new Padding(8), ColumnCount = 2,
                RowCount = fields.Length + 2, AutoScroll = true };
            HiddenScrollbars.Attach(grid);
            grid.RowStyles.Add(new RowStyle(SizeType.Absolute, 29));
            grid.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 215));
            grid.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
            var saved = new RComboBox { Dock = DockStyle.Fill, DropDownStyle = ComboBoxStyle.DropDownList, AccessibleName = "Saved emulator profiles" };
            Shown += async (_, _) =>
            {
                try
                {
                    var profiles = await Task.Run(LibraryImport.SavedScans);
                    if (!IsDisposed && Visible) saved.Items.AddRange(profiles);
                }
                catch (System.Text.Json.JsonException ex)
                {
                    if (!IsDisposed) ShowValidation(ex.Message);
                }
            };
            grid.Controls.Add(new GHelper.UI.CosmicLabel { Text = "Saved configurations", Dock = DockStyle.Fill }, 0, 0);
            grid.Controls.Add(saved, 1, 0);
            saved.SelectedIndexChanged += (_, _) =>
            {
                if (saved.SelectedItem is not EmulatorScan item) return;
                selectedProfile = item;
                string[] values = [item.Name, item.Emulator, item.WorkingDirectory, item.Arguments, item.Extensions, item.Platform, item.RomDirectory];
                for (int index = 0; index < fields.Length; index++) fields[index].Text = values[index];
            };
            for (int index = 0; index < fields.Length; index++)
            {
                grid.RowStyles.Add(new RowStyle(SizeType.Absolute, 29));
                grid.Controls.Add(new GHelper.UI.CosmicLabel { Text = Labels[index], Dock = DockStyle.Fill, TextAlign = ContentAlignment.MiddleLeft }, 0, index + 1);
                if (fields[index] is BrowsePathField path)
                {
                    var row = new Panel { Dock = DockStyle.Fill };
                    var edit = new RButton { Text = "Edit", Dock = DockStyle.Right, Width = 62,
                        AccessibleName = "Edit " + Labels[index] };
                    edit.Click += (_, _) => path.EditPath();
                    row.Controls.Add(path);
                    row.Controls.Add(edit);
                    grid.Controls.Add(row, 1, index + 1);
                }
                else grid.Controls.Add(fields[index], 1, index + 1);
            }
            grid.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
            var buttons = new FlowLayoutPanel { Dock = DockStyle.Bottom, Height = 46, Padding = new Padding(5) };
            ((BrowsePathField)fields[1]).SelectedPathChanged += async () => await DetectSelectedEmulatorAsync();
            buttons.Controls.Add(Button("Save and scan", AcceptAsync));
            Controls.Add(grid);
            Controls.Add(validation);
            Controls.Add(buttons);
        }

        private async Task DetectSelectedEmulatorAsync()
        {
            string executable = fields[1].Text;
            fields[2].Text = Path.GetDirectoryName(executable)!;
            string directory = fields[6].Text;
            try
            {
                var preset = await Task.Run(() => EmulatorProfiles.TryDetect(executable, directory));
                if (!IsDisposed && fields[1].Text == executable && fields[6].Text == directory && preset != null)
                    SetPreset(preset.Name, preset.Arguments, preset.Extensions, preset.Platform);
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                if (!IsDisposed) ShowValidation(ex.Message);
            }
        }

        private void SetPreset(string name, string args, string extensions, string platform)
        {
            if (fields[0].TextLength == 0) fields[0].Text = name;
            if (fields[3].TextLength == 0) fields[3].Text = args;
            if (fields[4].TextLength == 0) fields[4].Text = extensions;
            if (fields[5].TextLength == 0) fields[5].Text = platform;
        }

        private void ShowValidation(string message)
        {
            validation.Text = message;
            validation.Show();
        }

        private async Task AcceptAsync()
        {
            if (validating) return;
            validating = true;
            string[] values = fields.Select(field => field.Text.Trim()).ToArray();
            bool exists;
            try { exists = await Task.Run(() => File.Exists(values[1]) && Directory.Exists(values[6])); }
            finally { validating = false; }
            if (IsDisposed || !Visible) return;
            if (values[0].Length == 0 || !exists ||
                !Path.GetExtension(values[1]).Equals(".exe", StringComparison.OrdinalIgnoreCase) ||
                values[4].Length == 0 || values[5].Length == 0)
            {
                ShowValidation("Choose a named profile, emulator executable, ROM extensions, platform and existing ROM folder.");
                return;
            }
            bool sameCore = selectedProfile?.CorePath != null &&
                string.Equals(selectedProfile.Emulator, values[1], StringComparison.OrdinalIgnoreCase) &&
                selectedProfile.Arguments == values[3];
            Result = new EmulatorScan(values[0], values[1], values[2], values[3], values[4], values[5], values[6])
            {
                CorePath = sameCore ? selectedProfile!.CorePath : null,
                InspectZip = sameCore && selectedProfile!.InspectZip
            };
            DialogResult = DialogResult.OK;
        }
    }
}
