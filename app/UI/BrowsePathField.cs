namespace GHelper.UI;

internal sealed class BrowsePathField : TextBox
{
    private static string? lastDirectory;
    private readonly string? filter;
    private bool browsing;

    internal BrowsePathField(string label, string? filter = null)
    {
        this.filter = filter;
        ReadOnly = true;
        Dock = DockStyle.Fill;
        AccessibleName = label;
        AccessibleDescription = "Enter to browse. F2 or Edit path to type or paste.";
        PlaceholderText = "Select a path";
    }

    protected override void OnMouseClick(MouseEventArgs e)
    {
        base.OnMouseClick(e);
        if (ReadOnly && e.Button == MouseButtons.Left) Browse();
    }

    protected override bool ProcessCmdKey(ref Message msg, Keys keyData)
    {
        if (keyData == Keys.F2) { EditPath(); return true; }
        if (ReadOnly && keyData is Keys.Enter or Keys.Space) { Browse(); return true; }
        return base.ProcessCmdKey(ref msg, keyData);
    }

    internal void EditPath()
    {
        ReadOnly = false;
        Focus();
        SelectAll();
    }

    protected override void OnLeave(EventArgs e)
    {
        ReadOnly = true;
        base.OnLeave(e);
    }

    internal event Action? SelectedPathChanged;

    internal void Browse()
    {
        if (browsing || FindForm() is not { } owner) return;
        browsing = true;
        try
        {
            string initial = "";
            if (Path.IsPathFullyQualified(Text))
                initial = Directory.Exists(Text) ? Text : Path.GetDirectoryName(Text) ?? "";
            while (initial.Length > 0 && !Directory.Exists(initial))
                initial = Path.GetDirectoryName(initial) ?? "";
            if (initial.Length == 0) initial = lastDirectory ?? "";
            if (filter != null)
            {
                using var picker = new OpenFileDialog { Title = AccessibleName, InitialDirectory = initial,
                    Filter = filter, CheckFileExists = true };
                if (picker.ShowDialog(owner.TopLevelControl as Form ?? owner) != DialogResult.OK) return;
                Text = picker.FileName;
                lastDirectory = Path.GetDirectoryName(Text);
            }
            else
            {
                using var picker = new FolderBrowserDialog { Description = AccessibleName ?? "Choose folder", SelectedPath = initial };
                if (picker.ShowDialog(owner.TopLevelControl as Form ?? owner) != DialogResult.OK) return;
                lastDirectory = Text = picker.SelectedPath;
            }
            SelectedPathChanged?.Invoke();
        }
        finally
        {
            browsing = false;
            if (!IsDisposed) Focus();
        }
    }
}
