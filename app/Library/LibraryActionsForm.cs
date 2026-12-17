using GHelper.UI;

namespace GHelper.Library;

internal sealed class LibraryActionsForm : LibraryDialog
{
    private readonly ListBox actions = new() { Dock = DockStyle.Left, Width = 170, AccessibleName = "Game actions" };
    private readonly ComboBox type = new RComboBox { Dock = DockStyle.Fill, DropDownStyle = ComboBoxStyle.DropDownList, AccessibleName = "Action type" };
    private readonly TextBox[] fields;
    private readonly string suggestedRom;

    internal LibraryActionsForm(LibraryGame game)
    {
        suggestedRom = LibraryLauncher.Actions(game).FirstOrDefault(action => action.Kind == LibraryActionKind.Emulator)?.Rom ?? "";
        Text = "Launch actions";
        Icon = WinXoticBrand.AppIcon;
        ClientSize = new Size(755, 355);
        StartPosition = FormStartPosition.CenterParent;
        var labels = new[] { "Name", "Executable, shortcut or URI", "Arguments", "Working directory", "ROM path", "Tracking executable" };
        fields = labels.Select(text => new TextBox { AccessibleName = text, Dock = DockStyle.Fill }).ToArray();
        type.Items.AddRange(Enum.GetValues<LibraryActionKind>().Where(kind => kind != LibraryActionKind.PlayStation).Cast<object>().ToArray());
        type.SelectedIndex = 0;
        var editor = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 2, Padding = new Padding(8) };
        editor.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 172));
        editor.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        for (int i = 0; i < fields.Length; i++)
        {
            editor.Controls.Add(new GHelper.UI.CosmicLabel { Text = labels[i], Dock = DockStyle.Fill }, 0, i);
            editor.Controls.Add(fields[i], 1, i);
            editor.RowStyles.Add(new RowStyle(SizeType.Absolute, 31));
        }
        editor.Controls.Add(new GHelper.UI.CosmicLabel { Text = "Action type", Dock = DockStyle.Fill }, 0, fields.Length);
        editor.Controls.Add(type, 1, fields.Length);
        editor.RowStyles.Add(new RowStyle(SizeType.Absolute, 31));
        var buttons = new FlowLayoutPanel { Dock = DockStyle.Bottom, Height = 43, Padding = new Padding(7) };
        buttons.Controls.AddRange([Button("New", () => Edit(null)), Button("Browse target", Browse), Button("Save action", Save),
            Button("Remove", Remove), new RButton { Text = "Done", AutoSize = true, DialogResult = DialogResult.OK }]);
        Controls.Add(editor);
        Controls.Add(actions);
        Controls.Add(buttons);
        actions.Items.AddRange(LibraryLauncher.Actions(game).Cast<object>().ToArray());
        actions.SelectedIndexChanged += (_, _) => Edit(actions.SelectedItem as LibraryAction);
        if (actions.Items.Count > 0) actions.SelectedIndex = 0;
        else Edit(null);
    }

    internal LibraryAction[] Actions => actions.Items.Cast<LibraryAction>().ToArray();

    private static RButton Button(string name, Action action)
    {
        var button = new RButton { Text = name, AutoSize = true };
        button.Click += (_, _) => action();
        return button;
    }

    private void Edit(LibraryAction? action)
    {
        if (action == null) actions.ClearSelected();
        string[] values = action == null ? ["", "", "", "", suggestedRom, ""] :
            [action.Name, action.Target, action.Arguments, action.WorkingDirectory, action.Rom, action.TrackingExecutable];
        for (int i = 0; i < fields.Length; i++) fields[i].Text = values[i];
        type.SelectedItem = action?.Kind ?? LibraryActionKind.Executable;
    }

    private void Browse()
    {
        using var picker = new OpenFileDialog { Filter = "Launch targets (*.exe;*.lnk;*.ps1)|*.exe;*.lnk;*.ps1", CheckFileExists = true };
        if (LibraryDialog.ShowPicker(this, picker) != DialogResult.OK) return;
        fields[1].Text = picker.FileName;
        if (string.IsNullOrWhiteSpace(fields[3].Text)) fields[3].Text = Path.GetDirectoryName(picker.FileName)!;
    }

    private void Save()
    {
        if (type.SelectedItem is not LibraryActionKind kind || string.IsNullOrWhiteSpace(fields[1].Text)) return;
        var name = fields[0].Text.Trim();
        var action = new LibraryAction(name.Length == 0 ? kind.ToString() : name, kind, fields[1].Text.Trim(),
            fields[2].Text.Trim(), fields[3].Text.Trim(), fields[4].Text.Trim(), fields[5].Text.Trim());
        try { LibraryLauncher.Build(action); }
        catch (Exception ex) { LibraryDialog.ShowMessage(this, ex.Message, Text); return; }
        int index = actions.SelectedIndex;
        if (index < 0) index = actions.Items.Add(action);
        else actions.Items[index] = action;
        actions.SelectedIndex = index;
    }

    private void Remove()
    {
        int index = actions.SelectedIndex;
        if (index < 0) return;
        actions.Items.RemoveAt(index);
        if (actions.Items.Count > 0) actions.SelectedIndex = Math.Min(index, actions.Items.Count - 1);
        else Edit(null);
    }

    internal static LibraryAction? Choose(Form owner, IReadOnlyList<LibraryAction> options)
    {
        if (options.Count == 0) return null;
        if (options.Count == 1) return options[0];
        using var chooser = new LibraryDialog
        {
            Text = "Choose how to play", Icon = WinXoticBrand.AppIcon, ClientSize = new Size(330, 220),
            StartPosition = FormStartPosition.CenterParent
        };
        var list = new ListBox { Dock = DockStyle.Fill, AccessibleName = "Launch action" };
        list.Items.AddRange(options.Cast<object>().ToArray());
        list.SelectedIndex = 0;
        var play = new RButton { Text = "Launch", Dock = DockStyle.Bottom, Height = 35, DialogResult = DialogResult.OK };
        chooser.Controls.Add(list);
        chooser.Controls.Add(play);
        chooser.AcceptButton = play;
        list.DoubleClick += (_, _) => { if (list.SelectedItem != null) chooser.DialogResult = DialogResult.OK; };
        return GHelper.UI.ScreenNavigation.Show(owner, chooser) == DialogResult.OK ? list.SelectedItem as LibraryAction : null;
    }
}
