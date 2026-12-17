using System.Globalization;
using System.Text.Json;
using GHelper.UI;

namespace GHelper.Library;

internal sealed class CosmicAppearancePage : RForm
{
    private readonly Dictionary<string, Dictionary<string, int>> presets = CosmicAppearance.LoadPresets();
    private readonly Dictionary<string, Action<int>> refresh = [];
    private readonly Action apply;
    private readonly RComboBox saved = new() { DropDownStyle = ComboBoxStyle.DropDownList };
    private readonly TextBox name = new() { PlaceholderText = "Preset name", MaxLength = 48 };
    private readonly Label status = new GHelper.UI.CosmicLabel() { AutoEllipsis = true, Dock = DockStyle.Bottom, Height = 25 };
    private readonly TableLayoutPanel rows = new()
    {
        ColumnCount = 2, AutoScroll = true, Dock = DockStyle.Fill, Padding = new Padding(10, 6, 10, 6)
    };
    private bool loading;

    internal CosmicAppearancePage(Action apply)
    {
        this.apply = apply;
        Text = "Cosmic Live & Appearance";
        ClientSize = new Size(535, 665);
        var category = new RComboBox { Dock = DockStyle.Top, DropDownStyle = ComboBoxStyle.DropDownList, AccessibleName = "Appearance category" };
        category.Items.AddRange(["Live background", "Interface transparency", "Theme presets"]);
        rows.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 47));
        rows.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 53));
        HiddenScrollbars.Attach(rows);
        Controls.Add(rows);
        Controls.Add(status);
        Controls.Add(category);
        category.SelectedIndexChanged += (_, _) => Populate(category.SelectedIndex);
        category.SelectedIndex = 0;
    }

    private void Populate(int category)
    {
        loading = true;
        rows.SuspendLayout();
        rows.Controls.Remove(saved);
        rows.Controls.Remove(name);
        foreach (var control in rows.Controls.Cast<Control>().ToArray()) control.Dispose();
        rows.RowCount = 0;
        rows.RowStyles.Clear();
        refresh.Clear();
        status.Text = "";
        if (category == 0)
        {
            Choice("enabled", ["Off", "On"]);
            Choice("preset", CosmicLive.Presets, builtIn: true);
            Choice("quality", ["15 FPS", "30 FPS", "60 FPS", "Static"]);
            Choice("motion", ["Off", "On"]);
            Choice("game_accent", ["Off", "On"]);
            foreach (var color in new[] { "primary", "secondary" })
            {
                Choice(color, CosmicLive.Accents.Select(accent => accent.Name).ToArray());
                AddColor(color + "_rgb");
            }
            foreach (var effect in CosmicAppearance.Effects) Slider(effect);
        }
        else if (category == 1)
        {
            foreach (var surface in CosmicAppearance.Surfaces) Slider(surface);
        }
        else
        {
            Row("Saved theme", saved);
            Row("Custom theme name", name);
            UpdatePresetList();
            Pair("Load", () => SelectedPreset(values => Change(values)), "Save current", () => SaveNamed(CosmicAppearance.Snapshot()));
            Pair("Duplicate", () => SelectedPreset(SaveNamed), "Rename", Rename);
            Pair("Delete", Delete, "Reset appearance", Reset);
            Pair("Community themes", OpenCommunity, "Submission guide", () =>
                ScreenNavigation.Message(this, "Export your appearance JSON and submit it with a theme name, author credit, and a redistributable license.", "Community theme submission"));
            Pair("Import JSON", Import, "Export current", Export);
        }
        rows.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
        rows.RowCount++;
        rows.ResumeLayout(true);
        loading = false;
    }

    private void Row(string label, Control control)
    {
        int row = rows.RowCount++;
        rows.RowStyles.Add(new RowStyle(SizeType.Absolute, 35 * DeviceDpi / 96f));
        rows.Controls.Add(new GHelper.UI.CosmicLabel { Text = label, Dock = DockStyle.Fill, TextAlign = ContentAlignment.MiddleLeft }, 0, row);
        control.Dock = DockStyle.Fill;
        control.AccessibleName = label;
        if (control is TextBox or ComboBox)
        {
            control.BackColor = Color.FromArgb(30, 33, 47);
            control.ForeColor = Color.White;
        }
        rows.Controls.Add(control, 1, row);
    }

    private static RButton Button(string text, Action action)
    {
        var button = new RButton { Text = text, Font = CosmicTypography.Command, Dock = DockStyle.Fill,
            HudAppearance = new HudButtonAppearance(HudGlyph.None, Color.FromArgb(26, 29, 42), Color.FromArgb(32, 43, 58),
                Color.FromArgb(56, 62, 84), Color.White, Color.Silver, CosmicAccent, false, true) };
        button.Click += (_, _) => action();
        return button;
    }

    private void Pair(string left, Action action, string right, Action other)
    {
        int row = rows.RowCount++;
        rows.RowStyles.Add(new RowStyle(SizeType.Absolute, 39 * DeviceDpi / 96f));
        rows.Controls.Add(Button(left, action), 0, row);
        rows.Controls.Add(Button(right, other), 1, row);
    }

    private void Choice(string key, string[] options, bool builtIn = false)
    {
        var spec = CosmicAppearance.Choices.Single(item => item.Key == key);
        int initial = CosmicAppearance.Value(key);
        var button = Button(Caption(initial), () => Adjust(1));
        button.KeyDown += (_, input) =>
        {
            if (input.KeyCode is not (Keys.Left or Keys.Right)) return;
            Adjust(input.KeyCode == Keys.Left ? -1 : 1);
            input.Handled = input.SuppressKeyPress = true;
        };
        button.PreviewKeyDown += (_, input) => input.IsInputKey = input.KeyCode is Keys.Left or Keys.Right;
        string Caption(int index) => options[index];
        void Adjust(int delta)
        {
            int next = (CosmicAppearance.Value(key) + delta + options.Length) % options.Length;
            var values = new Dictionary<string, int> { [key] = next };
            if (builtIn)
            {
                values["primary"] = values["secondary"] = 0;
                values["primary_rgb"] = values["secondary_rgb"] = -1;
            }
            else if (key is "primary" or "secondary") values[key + "_rgb"] = -1;
            Change(values);
        }
        refresh[key] = value => { button.Text = Caption(value); button.AccessibleDescription = button.Text; };
        refresh[key](initial);
        Row(spec.Name, button);
    }

    private void AddColor(string key)
    {
        var spec = CosmicAppearance.Choices.Single(item => item.Key == key);
        var input = new TextBox { PlaceholderText = "#RRGGBB or blank for theme", MaxLength = 7 };
        refresh[key] = value => input.Text = value < 0 ? "" : $"#{value:X6}";
        refresh[key](CosmicAppearance.Value(key));
        input.TextChanged += (_, _) =>
        {
            if (loading) return;
            string hex = input.Text.TrimStart('#');
            if (hex.Length == 0) Set(key, -1);
            else if (hex.Length == 6 && int.TryParse(hex, NumberStyles.HexNumber, CultureInfo.InvariantCulture, out int rgb)) Set(key, rgb);
        };
        Row(spec.Name, input);
    }

    private void Slider(CosmicAppearance.Setting spec)
    {
        int initial = CosmicAppearance.Value(spec.Key);
        var slider = new TrackBar { Minimum = spec.Min, Maximum = spec.Max, TickStyle = TickStyle.None,
            Value = initial, SmallChange = 5, LargeChange = 10, AutoSize = false };
        Row($"{spec.Name} · {initial}%", slider);
        slider.AccessibleName = spec.Name;
        int row = rows.GetRow(slider);
        void Caption(int value)
        {
            if (rows.GetControlFromPosition(0, row) is Label label) label.Text = $"{spec.Name} · {value}%";
        }
        slider.ValueChanged += (_, _) => { Caption(slider.Value); if (!loading) Set(spec.Key, slider.Value); };
        slider.KeyDown += (_, e) =>
        {
            if (e.KeyCode != Keys.Delete) return;
            slider.Value = spec.Default;
            e.Handled = e.SuppressKeyPress = true;
        };
        slider.AccessibleDescription = "Use left and right to adjust. Delete restores the default.";
        var defaultButton = Button("Default", () => slider.Value = spec.Default);
        defaultButton.Dock = DockStyle.Right;
        defaultButton.Width = 62 * DeviceDpi / 96;
        defaultButton.AccessibleName = $"Restore default for {spec.Name}";
        var holder = new Panel { Dock = DockStyle.Fill };
        rows.Controls.Remove(slider);
        holder.Controls.Add(slider);
        holder.Controls.Add(defaultButton);
        rows.Controls.Add(holder, 1, row);
        refresh[spec.Key] = value => slider.Value = value;
    }

    private void Set(string key, int value)
    {
        if (CosmicAppearance.Value(key) == value) return;
        CosmicAppearance.Apply(new Dictionary<string, int> { [key] = value });
        apply();
    }

    private void Change(Dictionary<string, int> values)
    {
        CosmicAppearance.Apply(values);
        RefreshAppearance();
    }

    private void RefreshAppearance()
    {
        if (IsDisposed || Disposing) return;
        loading = true;
        foreach (var entry in refresh) entry.Value(CosmicAppearance.Value(entry.Key));
        loading = false;
        apply();
    }

    private void UpdatePresetList(string? selection = null)
    {
        saved.Items.Clear();
        saved.Items.AddRange(presets.Keys.OrderBy(key => key, StringComparer.CurrentCultureIgnoreCase).Cast<object>().ToArray());
        saved.SelectedIndex = selection == null ? (saved.Items.Count > 0 ? 0 : -1) : saved.Items.IndexOf(selection);
    }

    private void SelectedPreset(Action<Dictionary<string, int>> action)
    {
        if (saved.SelectedItem is string selected) { action(presets[selected]); status.Text = "Theme selected."; }
        else status.Text = "Select a saved theme first.";
    }

    private bool ReadName(out string key)
    {
        key = name.Text.Trim();
        if (CosmicAppearance.ValidName(key) && !presets.ContainsKey(key)) return true;
        status.Text = "Enter a new name with 1 to 48 characters.";
        return false;
    }

    private void OpenCommunity()
    {
        using var page = new CommunityThemesPage(Change, values =>
        {
            CosmicAppearance.SetPreview(values);
            RefreshAppearance();
        }, (theme, values) =>
        {
            string key = theme;
            for (int index = 2; presets.ContainsKey(key); index++)
                key = theme[..Math.Min(theme.Length, 40)] + " (" + index + ")";
            presets[key] = new(values);
            SaveList(key, $"Installed {key}.");
        });
        ScreenNavigation.Show(this, page);
    }
    private void SaveNamed(Dictionary<string, int> values)
    {
        if (!ReadName(out var key)) return;
        presets.Add(key, new(values));
        SaveList(key, $"Saved {key}.");
    }

    private void Rename()
    {
        if (saved.SelectedItem is not string old) { status.Text = "Select a saved theme first."; return; }
        if (!ReadName(out var key)) return;
        presets[key] = presets[old];
        presets.Remove(old);
        SaveList(key, $"Renamed to {key}.");
    }

    private void Delete()
    {
        if (saved.SelectedItem is not string selected) { status.Text = "Select a saved theme first."; return; }
        if (ScreenNavigation.Message(this, $"Delete “{selected}”?", "Delete custom theme", MessageBoxButtons.YesNo) != DialogResult.Yes) return;
        presets.Remove(selected);
        SaveList(null, $"Deleted {selected}.");
    }

    private void SaveList(string? selected, string message)
    {
        CosmicAppearance.SavePresets(presets);
        UpdatePresetList(selected);
        status.Text = message;
    }

    private void Reset()
    {
        if (ScreenNavigation.Message(this, "Restore the default appearance settings?", "Reset appearance", MessageBoxButtons.YesNo) != DialogResult.Yes) return;
        Change(CosmicAppearance.Normalize([]));
        status.Text = "Default appearance restored.";
    }

    private async void Import()
    {
        using var picker = new OpenFileDialog { Filter = "WinXotic theme (*.json)|*.json" };
        if (ScreenNavigation.Pick(this, picker) != DialogResult.OK) return;
        try
        {
            await using var input = File.OpenRead(picker.FileName);
            if (input.Length > 32768) throw new InvalidDataException("Theme files must be smaller than 32 KB.");
            var values = await JsonSerializer.DeserializeAsync<Dictionary<string, int>>(input);
            if (IsDisposed) return;
            if (values == null || !CosmicAppearance.Settings.Any(spec => values.ContainsKey(spec.Key)))
                throw new InvalidDataException("This file has no WinXotic appearance settings.");
            Change(CosmicAppearance.Normalize(values));
            name.Text = Path.GetFileNameWithoutExtension(picker.FileName)[..Math.Min(48, Path.GetFileNameWithoutExtension(picker.FileName).Length)];
            status.Text = "Theme applied. Use Save current to add it to your presets.";
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or JsonException)
        { if (!IsDisposed) status.Text = ex.Message; }
    }

    private async void Export()
    {
        using var picker = new SaveFileDialog { Filter = "WinXotic theme (*.json)|*.json", FileName = "WinXotic-theme.json" };
        if (ScreenNavigation.Pick(this, picker) != DialogResult.OK) return;
        try
        {
            await File.WriteAllTextAsync(picker.FileName,
                JsonSerializer.Serialize(CosmicAppearance.Snapshot(), new JsonSerializerOptions { WriteIndented = true }));
            if (!IsDisposed) status.Text = "Theme exported.";
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        { if (!IsDisposed) status.Text = ex.Message; }
    }
}
