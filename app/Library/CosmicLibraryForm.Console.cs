using GHelper.UI;

namespace GHelper.Library;

internal sealed partial class CosmicLibraryForm
{
    private enum ConsoleView { Games, Recent, Favorites }
    private ConsoleView consoleView;
    private readonly List<RButton> consoleTabs = [];
    private Button gameHub = null!;
    private string collection = "";
    private bool usingCategoryPlatform;
    private readonly Panel categoryRail = new() { Dock = DockStyle.Top, Height = 52, Visible = false };
    private readonly LibraryScrollSurfaces.Carousel categories = new() { AutoScroll = true, WrapContents = false, Padding = new Padding(16, 0, 12, 0) };
    private bool UseConsoleLayout => fullscreenBrowsing && !trailerLoversTheme;

    private FlowLayoutPanel BuildConsoleTabs()
    {
        var tabs = new FlowLayoutPanel { Dock = DockStyle.Left, AutoSize = true, WrapContents = false };
        foreach (var view in Enum.GetValues<ConsoleView>())
        {
            var tab = Button(view.ToString(), () => SetConsoleView(view), (int)view);
            consoleTabs.Add(tab);
            tabs.Controls.Add(tab);
        }
        consoleTabs[0].Activated = true;
        tabs.Controls.Add(Button("Collections", BrowseCollections, 3));
        return tabs;
    }

    private void SetConsoleView(ConsoleView view)
    {
        if (consoleView == view && collection.Length == 0 && !usingCategoryPlatform) return;
        ApplyConsoleView(view, "", "");
    }

    private void ApplyConsoleView(ConsoleView view, string selectedPlatform, string selectedCollection)
    {
        building = true;
        try
        {
            usingCategoryPlatform = selectedPlatform.Length > 0;
            if (usingCategoryPlatform) platform.SelectedItem = selectedPlatform;
            else platform.SelectedIndex = 0;
            collection = selectedCollection;
            consoleView = view;
            foreach (var tab in consoleTabs)
                tab.Activated = tab.AccessibleName == view.ToString();
        }
        finally { building = false; }
        ResetPage();
        if (Current != null && fullscreenBrowsing) Select(selected, true);
    }

    private string[] CollectionNames()
    {
        // One state snapshot instead of one config read per game (large libraries made this slow).
        var states = library.States();
        return library.Games().SelectMany(game => states.TryGetValue(game.Path, out var state) ? state.Collections ?? [] : [])
            .Distinct(StringComparer.OrdinalIgnoreCase).Order(StringComparer.CurrentCultureIgnoreCase).ToArray();
    }

    private void RefreshCategoryRail()
    {
        string? focus = categories.ContainsFocus ? ScreenNavigation.FocusedWithin(categories)?.AccessibleName : null;
        foreach (var button in categories.Controls.OfType<Button>().ToArray())
        {
            categories.Controls.Remove(button);
            var image = button.Image;
            button.Image = null;
            button.Dispose();
            image?.Dispose();
        }
        var platformLogos = new List<(RButton Button, string Label)>();
        var platforms = platform.Items.Cast<string>().Skip(1).ToArray();
        var collections = CollectionNames();
        for (int index = 0; index < platforms.Length + collections.Length; index++)
        {
            bool isPlatform = index < platforms.Length;
            string label = isPlatform ? platforms[index] : collections[index - platforms.Length];
            var badge = Button(label, () => ApplyConsoleView(ConsoleView.Games,
                isPlatform ? label : "", isPlatform ? "" : label), index % LibraryButtonColors.Length);
            badge.AccessibleName = $"{(isPlatform ? "Platform" : "Collection")}: {label}";
            if (isPlatform)
            {
                badge.Padding = new Padding(badge.Padding.Left, 0, badge.Padding.Right + 58, 0);
                platformLogos.Add((badge, label));
            }
            categories.Controls.Add(badge);
        }
        categoryRail.Visible = fullscreenBrowsing && categories.Controls.Count > 0;
        if (focus != null && categories.Controls.OfType<Button>().FirstOrDefault(button => button.AccessibleName == focus) is { } restored)
            restored.Focus();
        _ = LoadCategoryLogosAsync(platformLogos, libraryLifetime.Token);
    }

    private async Task LoadCategoryLogosAsync(List<(RButton Button, string Label)> pending, CancellationToken token)
    {
        foreach (var (badge, label) in pending)
        {
            if (token.IsCancellationRequested || badge.IsDisposed) continue;
            Image? logo;
            try { logo = await Task.Run(() => ReadConsoleLogo(label), token); }
            catch (OperationCanceledException) when (token.IsCancellationRequested) { return; }
            if (logo == null) continue;
            if (closing || token.IsCancellationRequested || badge.IsDisposed) { logo.Dispose(); continue; }
            badge.Paint += (_, args) =>
            {
                var position = new Point(badge.Width - logo.Width - 8, (badge.Height - logo.Height) / 2);
                args.Graphics.DrawImageUnscaled(logo, position);
            };
            badge.Disposed += (_, _) => logo.Dispose();
            badge.Invalidate();
        }
    }

    private static Image? ReadConsoleLogo(string category)
    {
        string key = category.Trim().ToLowerInvariant();
        string? file = key switch
        {
            "gba" or "game boy advance" => "Nintendo Game Boy Advance",
            "gbc" or "game boy color" => "Nintendo Game Boy Color",
            "n64" => "Nintendo 64",
            "gamecube" or "ngc" => "Nintendo GameCube",
            "wii" => "Nintendo Wii",
            "switch" => "Nintendo Switch",
            "ps2" or "playstation 2" => "Playstation 2",
            "psp" or "playstation portable" => "Sony PlayStation Portable",
            "360" or "x360" => "Xbox 360",
            _ => null
        };
        if (file == null && (category.IndexOfAny(Path.GetInvalidFileNameChars()) >= 0 || category.Contains(".."))) return null;
        var path = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
            "Playnite", "Themes", "Fullscreen", "TrailerLovers", "Images", (file ?? category.Trim()) + ".png");
        if (!File.Exists(path)) return null;
        try
        {
            if (new FileInfo(path).Length > 4 * 1024 * 1024) return null;
            using var image = Image.FromFile(path);
            double scale = Math.Min(48d / image.Width, 27d / image.Height);
            return new Bitmap(image, new Size(Math.Max(1, (int)(image.Width * scale)), Math.Max(1, (int)(image.Height * scale))));
        }
        catch (Exception ex) when (ex is IOException or ArgumentException or UnauthorizedAccessException) { return null; }
    }

    private void BrowseCollections()
    {
        var choices = new[] { "All games" }.Concat(CollectionNames()).Select((name, index) =>
            (Button)Button(name, () =>
            {
                CloseConsolePanel();
                SetConsoleView(ConsoleView.Games);
                collection = index == 0 ? "" : name;
                ResetPage();
                if (Current != null) Select(selected, true);
            }, index % LibraryButtonColors.Length)).ToArray();
        ShowConsolePanel("Collections", "Choose a collection to browse.",
            [Button("Back", CloseConsolePanel, 7), .. choices]);
    }

    private void EditCollections()
    {
        if (Current is not { } game) return;
        var state = library.Get(game.Path);
        using var dialog = new LibraryDialog { Text = $"Collections · {game.Name}", ClientSize = new Size(380, 135), Padding = new Padding(12) };
        var name = new RComboBox { Dock = DockStyle.Top, DropDownStyle = ComboBoxStyle.DropDown, MaxLength = 48,
            AccessibleName = "Collection name" };
        name.Items.AddRange(CollectionNames());
        var actions = new FlowLayoutPanel { Dock = DockStyle.Bottom, AutoSize = true };
        var add = Button("Add to collection", () => dialog.DialogResult = DialogResult.OK);
        actions.Controls.AddRange([add, Button("Remove from collection", () => dialog.DialogResult = DialogResult.No, 7)]);
        dialog.Controls.AddRange([name, actions]);
        dialog.AcceptButton = add;
        var result = GHelper.UI.ScreenNavigation.Show(this, dialog);
        string value = name.Text.Trim();
        if (value.Length == 0 || result is not (DialogResult.OK or DialogResult.No)) return;
        var membership = (state.Collections ?? []).ToHashSet(StringComparer.OrdinalIgnoreCase);
        if (result == DialogResult.OK ? membership.Add(value) : membership.Remove(value))
        {
            library.Save(game.Path, state with { Collections = membership.ToArray() });
            RefreshCategoryRail();
            ResetPage();
        }
    }

    private bool BrowseConsoleTab(int direction)
    {
        if (!fullscreenBrowsing) return false;
        SetConsoleView((ConsoleView)(((int)consoleView + direction + 3) % 3));
        return true;
    }
}
