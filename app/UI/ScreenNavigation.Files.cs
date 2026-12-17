using System.Drawing.Drawing2D;
using System.IO.Enumeration;

namespace GHelper.UI;

internal static partial class ScreenNavigation
{
    internal static DialogResult Pick(Form owner, CommonDialog picker) =>
        PickCoreAsync(owner, picker, asynchronous: false).GetAwaiter().GetResult();

    internal static Task<DialogResult> PickAsync(Form owner, CommonDialog picker) =>
        PickCoreAsync(owner, picker, asynchronous: true);

    private static async Task<DialogResult> PickCoreAsync(Form owner, CommonDialog picker, bool asynchronous)
    {
        var folder = picker as FolderBrowserDialog;
        var file = picker as FileDialog;
        bool folderOnly = folder != null;
        bool saving = picker is SaveFileDialog;
        if (file == null && folder == null) return DialogResult.Cancel;

        string caption = file?.Title ?? folder?.Description ?? "";
        if (string.IsNullOrWhiteSpace(caption))
            caption = folderOnly ? "Choose folder" : saving ? "Save file" : "Choose file";
        using var screen = new RForm { Text = caption, AutoScaleMode = AutoScaleMode.Dpi, ClientSize = new Size(660, 490) };
        var surface = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 1, Padding = new Padding(12), RowCount = 6 };
        var locationRow = new FlowLayoutPanel { Dock = DockStyle.Fill, WrapContents = true, AutoSize = true, Margin = Padding.Empty };
        var footer = new FlowLayoutPanel { Dock = DockStyle.Fill, WrapContents = true, AutoSize = true, Margin = Padding.Empty };
        var path = new TextBox { Width = 280, BorderStyle = BorderStyle.FixedSingle, PlaceholderText = @"Drive, folder or \\server\share", AccessibleName = "Location path", Font = CosmicTypography.Body };
        var name = new TextBox { Dock = DockStyle.Fill, BorderStyle = BorderStyle.FixedSingle, PlaceholderText = "File name or full path", AccessibleName = "File name", Text = file?.FileName ?? "", Font = CosmicTypography.Body };
        var status = new CosmicHeading { Dock = DockStyle.Fill, Font = CosmicTypography.Body, AutoEllipsis = true, TextAlign = ContentAlignment.MiddleLeft };
        var list = new ListBox { Dock = DockStyle.Fill, IntegralHeight = false, BorderStyle = BorderStyle.None,
            DrawMode = DrawMode.OwnerDrawFixed, Font = CosmicTypography.Command, AccessibleName = "Locations, folders and files" };
        var filter = new RComboBox { DropDownStyle = ComboBoxStyle.DropDownList, Width = 165, Font = CosmicTypography.Body,
            BackColor = Color.FromArgb(26, 27, 42), ForeColor = Color.White, AccessibleName = "File type" };
        var parts = (file?.Filter ?? "").Split('|');
        for (int i = 0; i + 1 < parts.Length; i += 2) filter.Items.Add(parts[i]);
        if (filter.Items.Count > 0) filter.SelectedIndex = Math.Clamp((file?.FilterIndex ?? 1) - 1, 0, filter.Items.Count - 1);

        string? current = null;
        string? result = null;
        int revision = 0;
        bool committing = false;
        bool loading = false;
        var enumeration = new SemaphoreSlim(1, 1);
        using var pickerLifetime = new CancellationTokenSource();
        var pickerToken = pickerLifetime.Token;
        var context = new CosmicHeading { Dock = DockStyle.Fill, Font = CosmicTypography.Primary, TextAlign = ContentAlignment.MiddleLeft };
        RButton Command(string text, Color accent) => new()
        {
            Text = text, AutoSize = true, MinimumSize = new Size(55, 34), Font = CosmicTypography.Command,
            HudAppearance = new HudButtonAppearance(HudGlyph.None, Color.FromArgb(27, 25, 46),
                Color.FromArgb(39, 32, 63), Color.FromArgb(70, 60, 112), Color.White,
                Color.FromArgb(152, 156, 181), accent, false, false)
        };
        var locations = Command("Locations", RForm.CosmicAccent);
        var up = Command("Up", RForm.CosmicAccents[1]);
        var go = Command("Go", RForm.CosmicAccents[2]);
        var select = Command(folderOnly ? "Use folder" : saving ? "Save" : "Open", RForm.CosmicAccent);
        var back = Command("Back", RForm.CosmicAccents[3]);
        screen.AcceptButton = select;
        screen.CancelButton = back;

        void Present(Entry[] entries, string? directory)
        {
            if (current != directory && current != null) name.Clear();
            current = directory;
            path.Text = directory ?? "";
            context.Text = directory == null ? "Drives and folders" : "Browse location";
            list.BeginUpdate();
            list.Items.Clear();
            list.Items.AddRange(entries);
            list.EndUpdate();
            status.Text = entries.Length == 0 ? "No matching files or folders." :
                directory == null ? "Choose a drive or enter a path above." : "";

            list.Focus();
        }

        void ShowLocations()
        {
            ++revision;
            loading = false;
            var entries = new List<Entry>();
            foreach (var (label, special) in new[] { ("Home", Environment.SpecialFolder.UserProfile),
                ("Desktop", Environment.SpecialFolder.DesktopDirectory), ("Documents", Environment.SpecialFolder.MyDocuments) })
            {
                string value = Environment.GetFolderPath(special, Environment.SpecialFolderOption.DoNotVerify);
                if (value.Length > 0) entries.Add(new Entry(value, true, label));
            }
            try
            {
                entries.AddRange(Environment.GetLogicalDrives().Select(drive => new Entry(drive, true, drive)));
                Present(entries.ToArray(), null);
            }
            catch (IOException ex)
            {
                Present(entries.ToArray(), null);
                status.Text = ex.Message;
            }
        }

        async Task LoadAsync(string directory)
        {
            int version = ++revision;
            try
            {
                string input = Environment.ExpandEnvironmentVariables(directory.Trim().Trim('"'));
                if (input.Length == 0) { ShowLocations(); return; }
                string absolute = current == null ? Path.GetFullPath(input) : Path.GetFullPath(input, current);
                string pattern = filter.SelectedIndex < 0 ? "*" : parts[filter.SelectedIndex * 2 + 1];
                status.Text = "Reading folder…";
                loading = true;
                await enumeration.WaitAsync(pickerToken);
                Entry[] entries;
                try
                {
                    if (version != revision) return;
                    entries = await Task.Run(() =>
                    {
                        var globs = pattern.Split(';').Select(FileSystemName.TranslateWin32Expression).ToArray();
                        var names = new FileSystemEnumerable<Entry>(absolute, static (ref FileSystemEntry entry) =>
                            new Entry(entry.ToFullPath(), entry.IsDirectory), new EnumerationOptions { AttributesToSkip = 0, IgnoreInaccessible = false });
                        names.ShouldIncludePredicate = (ref FileSystemEntry entry) =>
                        {
                            pickerToken.ThrowIfCancellationRequested();
                            if (entry.IsDirectory) return true;
                            if (folderOnly) return false;
                            foreach (string glob in globs)
                                if (FileSystemName.MatchesWin32Expression(glob, entry.FileName)) return true;
                            return false;
                        };
                        return names.OrderByDescending(entry => entry.Directory)
                            .ThenBy(entry => entry.Path, StringComparer.CurrentCultureIgnoreCase).ToArray();
                    }, pickerToken);
                }
                finally { enumeration.Release(); }
                if (screen.IsDisposed || !screen.Visible || version != revision) return;
                Present(entries, absolute);
            }
            catch (OperationCanceledException) when (pickerToken.IsCancellationRequested) { }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or ArgumentException or NotSupportedException)
            {
                if (!screen.IsDisposed && version == revision) status.Text = ex.Message;
            }
            finally { if (version == revision) loading = false; }
        }

        async Task ActivateEntry()
        {
            if (list.SelectedItem is Entry { Directory: true } entry) await LoadAsync(entry.Path);
            else await CommitSelectionAsync();
        }

        list.ItemHeight = (int)Math.Ceiling(list.Font.GetHeight() * 1.75);
        list.DrawItem += (_, e) =>
        {
            if (e.Index < 0 || list.Items[e.Index] is not Entry entry) return;
            bool selected = e.State.HasFlag(DrawItemState.Selected);
            var accent = entry.Directory ? RForm.CosmicAccent : RForm.CosmicAccents[2];
            using var fill = new LinearGradientBrush(e.Bounds,
                selected ? RButton.Shift(Color.FromArgb(29, 26, 52), accent, .18f) : Color.FromArgb(21, 19, 35),
                selected ? Color.FromArgb(35, 27, 58) : Color.FromArgb(16, 17, 29), 0f);
            e.Graphics.FillRectangle(fill, e.Bounds);
            if (selected)
            {
                using var marker = new SolidBrush(accent);
                e.Graphics.FillRectangle(marker, e.Bounds.X, e.Bounds.Y, 3, e.Bounds.Height);
            }
            var bounds = Rectangle.Inflate(e.Bounds, -10, 0);
            CosmicTypography.Draw(e.Graphics, entry.Caption, e.Font ?? list.Font, bounds, Color.White, accent,
                ContentAlignment.MiddleLeft, selected ? .65f : .35f, sculpt: selected);
            e.DrawFocusRectangle();
        };
        locations.Click += (_, _) => ShowLocations();
        up.Click += async (_, _) =>
        {
            if (current != null && Directory.GetParent(current) is { } parent) await LoadAsync(parent.FullName);
            else ShowLocations();
        };
        go.Click += async (_, _) => await LoadAsync(path.Text);
        path.KeyDown += async (_, e) => { if (e.KeyCode == Keys.Enter) { e.SuppressKeyPress = true; await LoadAsync(path.Text); } };
        filter.SelectedIndexChanged += async (_, _) => { if (current != null) await LoadAsync(current); };
        list.SelectedIndexChanged += (_, _) =>
        {
            if (list.SelectedItem is Entry { Directory: false } selected) name.Text = Path.GetFileName(selected.Path);
        };
        list.DoubleClick += async (_, _) => await ActivateEntry();
        list.KeyDown += async (_, e) => { if (e.KeyCode == Keys.Enter) { e.SuppressKeyPress = true; await ActivateEntry(); } };
        back.Click += (_, _) => screen.DialogResult = DialogResult.Cancel;
        select.Click += async (_, _) => { if (list.Focused) await ActivateEntry(); else await CommitSelectionAsync(); };
        async Task CommitSelectionAsync()
        {
            if (committing || loading) return;
            committing = true;
            int version = revision;
            try
            {
                string input = folderOnly ? (path.Text.Length > 0 && path.Text != current ? path.Text : (list.SelectedItem as Entry)?.Path ?? path.Text) : name.Text;
                input = Environment.ExpandEnvironmentVariables(input.Trim().Trim('"'));
                if (input.Length == 0 || (!Path.IsPathFullyQualified(input) && current == null))
                {
                    status.Text = folderOnly ? "Choose a folder." : "Choose a location and file, or enter the full file path.";
                    return;
                }
                string selected = current == null ? Path.GetFullPath(input) : Path.GetFullPath(input, current);
                if (saving && !Path.HasExtension(selected) && !string.IsNullOrEmpty(file?.DefaultExt))
                    selected += "." + file.DefaultExt.TrimStart('.');
                bool exists = await Task.Run(() => folderOnly ? Directory.Exists(selected) :
                    saving ? Directory.Exists(Path.GetDirectoryName(selected)) : File.Exists(selected));
                if (screen.IsDisposed || !screen.Visible || version != revision) return;
                if (!exists)
                {
                    status.Text = "That location is missing or inaccessible.";
                    return;
                }
                bool replacing = saving && await Task.Run(() => File.Exists(selected));
                if (screen.IsDisposed || !screen.Visible || version != revision) return;
                if (replacing && Message(screen, "Replace the existing file?", "Confirm replacement", MessageBoxButtons.YesNo) != DialogResult.Yes) return;
                result = selected;
                screen.DialogResult = DialogResult.OK;
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or ArgumentException or NotSupportedException) { if (!screen.IsDisposed && screen.Visible) status.Text = ex.Message; }
            finally { committing = false; }
        }

        locationRow.Controls.AddRange([locations, up, path, go]);
        footer.Controls.AddRange([select, back]);
        if (filter.Items.Count > 0) footer.Controls.Add(filter);
        surface.RowStyles.Add(new RowStyle(SizeType.Absolute, 32));
        surface.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        surface.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
        surface.RowStyles.Add(new RowStyle(SizeType.Absolute, 25));
        surface.RowStyles.Add(new RowStyle(SizeType.Absolute, folderOnly ? 0 : 27));
        surface.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        surface.Controls.Add(context, 0, 0);
        surface.Controls.Add(locationRow, 0, 1);
        surface.Controls.Add(list, 0, 2);
        surface.Controls.Add(status, 0, 3);
        if (!folderOnly) surface.Controls.Add(name, 0, 4);
        surface.Controls.Add(footer, 0, 5);
        screen.Resize += (_, _) =>
        {
            int inset = Math.Max(12, (screen.ClientSize.Width - 1000 * screen.DeviceDpi / 96) / 2);
            var padding = new Padding(inset, 12, inset, 12);
            if (surface.Padding != padding) surface.Padding = padding;
        };
        screen.Controls.Add(surface);
        string initial = folder?.SelectedPath ?? file?.InitialDirectory ?? "";
        screen.Shown += async (_, _) =>
        {
            ShowLocations();
            if (!string.IsNullOrWhiteSpace(initial)) await LoadAsync(initial);
        };

        var routeResult = asynchronous ? await ShowAsync(owner, screen) : Show(owner, screen);
        pickerLifetime.Cancel();
        if (routeResult != DialogResult.OK || result == null) return DialogResult.Cancel;
        if (folder != null) folder.SelectedPath = result;
        if (file != null)
        {
            file.FileName = result;
            if (filter.SelectedIndex >= 0) file.FilterIndex = filter.SelectedIndex + 1;
        }
        return DialogResult.OK;
    }

    private sealed record Entry(string Path, bool Directory, string? Label = null)
    {
        internal string Caption => (Directory ? "›   " : "") + (Label ?? System.IO.Path.GetFileName(Path));
        public override string ToString() => Caption;
    }
}
