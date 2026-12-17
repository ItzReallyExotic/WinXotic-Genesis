using GHelper.Library;

namespace GHelper.UI;

internal sealed class CosmicArtworkDialog : LibraryDialog
{
    private readonly string executable;
    private readonly TextBox title;
    private readonly TextBox query;
    private readonly ComboBox kinds;
    private readonly ListBox results;
    private readonly PictureBox picture;
    private readonly Label status;
    private readonly Button use;
    private CancellationTokenSource? operation;

    internal string GameTitle => title.Text.Trim();

    internal CosmicArtworkDialog(string executable, string gameTitle)
    {
        this.executable = executable;
        Text = "Game artwork";
        Size = new Size(650, 520);
        MinimumSize = new Size(435, 400);
        StartPosition = FormStartPosition.CenterParent;

        title = new TextBox { Text = gameTitle, Dock = DockStyle.Fill, AccessibleName = "Game title", MaxLength = 120 };
        query = new TextBox { Text = gameTitle, Dock = DockStyle.Fill, AccessibleName = "Artwork search", MaxLength = 120 };
        kinds = new RComboBox { Dock = DockStyle.Fill, DropDownStyle = ComboBoxStyle.DropDownList, AccessibleName = "Artwork type" };
        kinds.Items.AddRange(["Cover", "Banner", "Logo"]);
        kinds.SelectedIndex = 0;
        results = new ListBox { Dock = DockStyle.Fill, AccessibleName = "Artwork choices" };
        picture = new PictureBox { Dock = DockStyle.Fill, SizeMode = PictureBoxSizeMode.Zoom, AccessibleName = "Artwork preview" };
        status = new GHelper.UI.CosmicLabel { Dock = DockStyle.Fill, TextAlign = ContentAlignment.MiddleLeft, AutoEllipsis = true };

        var grid = new TableLayoutPanel { Dock = DockStyle.Fill, Padding = new Padding(10), ColumnCount = 2, RowCount = 6 };
        grid.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 47));
        grid.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 53));
        for (int row = 0; row < grid.RowCount; row++)
            grid.RowStyles.Add(row == 3 ? new RowStyle(SizeType.Percent, 100) : new RowStyle(SizeType.Absolute, 32));
        grid.Controls.Add(new GHelper.UI.CosmicLabel { Text = "Game title", Dock = DockStyle.Fill, TextAlign = ContentAlignment.MiddleLeft }, 0, 0);
        grid.Controls.Add(title, 1, 0);
        grid.Controls.Add(query, 0, 1);
        grid.Controls.Add(ButtonFor("Search artwork", SearchAsync), 1, 1);
        grid.Controls.Add(kinds, 0, 2);
        grid.Controls.Add(ButtonFor("Import image", ImportAsync), 1, 2);
        grid.Controls.Add(results, 0, 3);
        grid.Controls.Add(picture, 1, 3);
        use = ButtonFor("Use selected artwork", SaveSelectionAsync);
        use.Enabled = false;
        grid.Controls.Add(use, 0, 4);
        var done = new RButton { Text = "Done", DialogResult = DialogResult.OK, Dock = DockStyle.Fill };
        grid.Controls.Add(done, 1, 4);
        grid.Controls.Add(status, 0, 5);
        grid.SetColumnSpan(status, 2);
        Controls.Add(grid);
        AcceptButton = done;

        results.SelectedIndexChanged += async (_, _) =>
        {
            use.Enabled = results.SelectedItem is CosmicArtwork.Choice;
            if (results.SelectedItem is not CosmicArtwork.Choice choice) return;
            var token = BeginOperation();
            await RunAsync(async () => SetPreview(await CosmicArtwork.PreviewAsync(choice, token), token), token);
        };
        kinds.SelectedIndexChanged += async (_, _) =>
        {
            results.Items.Clear();
            await LoadCachedAsync();
        };
        Shown += async (_, _) => await LoadCachedAsync();
        FormClosed += (_, _) =>
        {
            operation?.Cancel();
            operation?.Dispose();
            var image = picture.Image;
            picture.Image = null;
            image?.Dispose();
        };
    }

    private CosmicArtwork.Kind SelectedKind => (CosmicArtwork.Kind)kinds.SelectedIndex;

    private static RButton ButtonFor(string text, Func<Task> action)
    {
        var button = new RButton { Text = text, Dock = DockStyle.Fill };
        button.Click += async (_, _) => await action();
        return button;
    }

    private CancellationToken BeginOperation()
    {
        operation?.Cancel();
        operation?.Dispose();
        operation = new CancellationTokenSource();
        return operation.Token;
    }

    private void SetPreview(Image? image, CancellationToken token)
    {
        if (IsDisposed || token.IsCancellationRequested)
        {
            image?.Dispose();
            return;
        }
        var previous = picture.Image;
        picture.Image = image;
        previous?.Dispose();
    }

    private async Task RunAsync(Func<Task> action, CancellationToken token)
    {
        try { await action(); }
        catch (OperationCanceledException) when (token.IsCancellationRequested) { }
        catch (Exception ex)
        {
            if (!IsDisposed && !token.IsCancellationRequested)
                status.Text = ex is HttpRequestException ? "Artwork unavailable from the provider. Try another result or import an image." : ex.Message;
        }
    }

    private async Task SearchAsync()
    {
        var token = BeginOperation();
        var kind = SelectedKind;
        results.Items.Clear();
        use.Enabled = false;
        status.Text = "Searching artwork…";
        await RunAsync(async () =>
        {
            var choices = await CosmicArtwork.SearchAsync(executable, query.Text, kind, false, token);
            if (IsDisposed || token.IsCancellationRequested) return;
            results.Items.AddRange(choices.Cast<object>().ToArray());
            status.Text = choices.Count > 0 ? "Choose a result to preview it." :
                CosmicArtwork.HasProviderKey ? "No artwork found. Try a different title or import an image." :
                "No local Steam match. Set STEAMGRIDDB_API_KEY for online search, or import an image.";
        }, token);
    }

    private async Task LoadCachedAsync()
    {
        var token = BeginOperation();
        var kind = SelectedKind;
        await RunAsync(async () =>
        {
            var image = await CosmicArtwork.ReadCachedAsync(executable, kind, token);
            SetPreview(image, token);
            if (!IsDisposed && !token.IsCancellationRequested)
                status.Text = image == null ? "Search or import artwork." : "Showing saved artwork.";
        }, token);
    }

    private async Task ImportAsync()
    {
        using var picker = new OpenFileDialog { Filter = "Image files (*.png;*.jpg;*.jpeg;*.bmp)|*.png;*.jpg;*.jpeg;*.bmp" };
        if (LibraryDialog.ShowPicker(this, picker) == DialogResult.OK) await SaveArtworkAsync(picker.FileName);
    }

    private Task SaveSelectionAsync() => results.SelectedItem is CosmicArtwork.Choice choice
        ? SaveArtworkAsync(choice.Source) : Task.CompletedTask;

    private async Task SaveArtworkAsync(string source)
    {
        var token = BeginOperation();
        var kind = SelectedKind;
        status.Text = "Saving artwork…";
        await RunAsync(async () =>
        {
            await CosmicArtwork.SaveAsync(executable, kind, source, token);
            SetPreview(await CosmicArtwork.ReadCachedAsync(executable, kind, token), token);
            if (!IsDisposed && !token.IsCancellationRequested) status.Text = $"{kind} saved.";
        }, token);
    }
}
