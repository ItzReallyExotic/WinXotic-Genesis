using GHelper.UI;
using System.Diagnostics;

namespace GHelper.Library;

internal sealed partial class CosmicLibraryForm : RForm
{
    private const int PageSize = 24;
    private readonly GameLibrary library;
    private readonly Func<int, IDisposable?> applyProfile;
    private readonly Action returnToHud;
    private readonly TextBox search = new() { PlaceholderText = "Find a game", AccessibleName = "Search games" };
    private readonly ComboBox platform = new RComboBox { DropDownStyle = ComboBoxStyle.DropDownList, AccessibleName = "Platform" };
    private readonly ComboBox view = new RComboBox { DropDownStyle = ComboBoxStyle.DropDownList, AccessibleName = "Library view" };
    private readonly ComboBox sort = new RComboBox { DropDownStyle = ComboBoxStyle.DropDownList, AccessibleName = "Sort games" };
    private readonly ComboBox installation = new RComboBox { DropDownStyle = ComboBoxStyle.DropDownList, AccessibleName = "Installation status", Width = 142 };
    private readonly ComboBox source = new RComboBox { DropDownStyle = ComboBoxStyle.DropDownList, AccessibleName = "Game source", Width = 125 };
    private HashSet<int> installedSteamGames = [];
    private bool refreshingSteamInstallation;
    private bool steamInstallationDirty;
    private readonly CheckBox favorites = new() { Text = "Favorites", AutoSize = true };
    private readonly LibraryScrollSurfaces.Carousel cards = new() { AutoScroll = true, Padding = new Padding(8) };
    private readonly LibraryScrollSurfaces.Description details = new()
    {
        Dock = DockStyle.Fill, Multiline = true, ReadOnly = true, WordWrap = true, BorderStyle = BorderStyle.None,
        ScrollBars = ScrollBars.Vertical, Font = CosmicTypography.Description, AccessibleName = "Selected game metadata"
    };
    private readonly Label status = new GHelper.UI.CosmicLabel() { Dock = DockStyle.Bottom, Height = 30, Padding = new Padding(8) };
    private readonly Button play;
    private readonly Button favorite;
    private readonly Button artwork;
    private readonly Button previous;
    private readonly Button next;
    private readonly Button mediaButton;
    private readonly Button trailerAction;
    private readonly Button browsingMode;
    private readonly Button addGame;
    private readonly Label gameHeading = new CosmicHeading() { UseMnemonic = false, Dock = DockStyle.Top, AutoEllipsis = true, TextAlign = ContentAlignment.MiddleLeft };
    private bool fullscreenBrowsing = AppConfig.IsNotFalse("cosmic_library_cinematic");
    private Action? updateBrowsingLayout;
    private readonly System.Windows.Forms.Timer gamepad = new() { Interval = 65 };
    private readonly List<(LibraryGame Game, RButton Button, PictureBox Cover)> visibleGames = [];
    private readonly LibraryBackdrop heroArt = new() { Dock = DockStyle.Fill, BackColor = Color.FromArgb(3, 7, 19) };
    private readonly LibraryBackdrop heroLogo = new() { Dock = DockStyle.Top, Height = 88, SizeMode = PictureBoxSizeMode.Zoom,
        Visible = false, FillFrame = false };
    private CancellationTokenSource? heroLoad;
    private readonly LibraryTrailer trailer;
    private readonly LibraryMediaQueue media;
    private readonly bool ownsMedia;
    private readonly HashSet<string> markedGames = new(StringComparer.OrdinalIgnoreCase);
    private readonly ContextMenuStrip libraryMenu;
    private IReadOnlyList<LibraryGame> matching = [];
    private CancellationTokenSource? artworkLoad;
    private int page;
    private int selected = -1;
    private ushort previousInput;
    private int heldDirection;
    private long nextRepeat;
    private bool building;
    private bool launching;
    private bool closing;
    private bool presentationReady;
    private bool returnOnClose = true;
    internal void SuppressHudReturn() => returnOnClose = false;
    private readonly CancellationTokenSource libraryLifetime = new();

    internal CosmicLibraryForm(GameLibrary library, Rectangle bounds, Func<int, IDisposable?> applyProfile, Action returnToHud, bool showStartup = false)
        : this(library, bounds, applyProfile, returnToHud, showStartup, null)
    {
    }

    internal CosmicLibraryForm(GameLibrary library, Rectangle bounds, Func<int, IDisposable?> applyProfile, Action returnToHud, bool showStartup,
        CosmicLive? ambient, LibraryMediaQueue? backgroundMedia = null)
    {
        live = ambient ?? new CosmicLive();
        ownsLive = ambient == null;
        live.FrameChanged += PaintLiveFrame;
        this.library = library;
        this.applyProfile = applyProfile;
        this.returnToHud = returnToHud;
        ownsMedia = backgroundMedia == null;
        media = backgroundMedia ?? new LibraryMediaQueue(library, ShowMediaStatus, RefreshMedia);
        Text = "WinXotic Genesis";
        BackColor = heroArt.BackColor;
        Icon = WinXoticBrand.AppIcon;
        StartPosition = FormStartPosition.Manual;
        Bounds = bounds;
        FormBorderStyle = FormBorderStyle.None;
        AutoScaleMode = AutoScaleMode.Dpi;
        AutoScaleDimensions = new SizeF(96, 96);
        ShowInTaskbar = false;
        KeyPreview = true;

        var toolbar = new FlowLayoutPanel { Dock = DockStyle.Top, AutoSize = true, Padding = new Padding(12), WrapContents = true };
        var title = new CosmicHeading { Text = "WinXotic Genesis", AutoSize = true, Font = CosmicTypography.Heading(18),
            ForeColor = CosmicAccent, Margin = new Padding(3, 4, 18, 4) };
        view.Items.AddRange(["Cover row", "Grid"]);
        sort.Items.AddRange(["Title", "Recently played"]);
        installation.Items.AddRange(["All games", "Installed", "Uninstalled", "Unknown status"]);
        source.Items.AddRange(["All sources", "Steam", "PC files", "ROMs", "Other"]);
        installation.SelectedIndex = source.SelectedIndex = 0;
        view.SelectedIndex = sort.SelectedIndex = 0;
        search.Width = 210;
        platform.Width = 130;
        mediaButton = LibraryButton("Media and metadata", 3);
        libraryMenu = MediaMenu();
        mediaButton.Click += (_, _) => ScreenNavigation.Menu(this, "Media and metadata", libraryMenu.Items);
        toolbar.Controls.AddRange([search, platform, source, installation, view, sort, favorites,
            Button("Bulk import", async () => await ImportGamesAsync(), 4), Button("Appearance", ChooseAppearance, 2), mediaButton,
            Button("Trailer settings", () => OpenMediaSettings(true), 6)]);
        var header = new Panel { Dock = DockStyle.Top, Height = 68, Padding = new Padding(16, 9, 16, 9) };
        var back = Button("Return to WinXotic Genesis", Close, 7);
        back.Dock = DockStyle.Right;
        header.Controls.Add(back);
        var settings = Button("Console settings", OpenConsoleSettings, 1);
        settings.Dock = DockStyle.Right;
        header.Controls.Add(settings);
        browsingMode = Button("Fullscreen browsing", ToggleBrowsingMode, 1);
        browsingMode.Dock = DockStyle.Right;
        header.Controls.Add(browsingMode);
        addGame = Button("Add game", AddGame, 4);
        addGame.Dock = DockStyle.Right;
        header.Controls.Add(addGame);
        var addRom = Button("Add ROM", async () => await ImportGamesAsync(romOnly: true), 4);
        addRom.Dock = DockStyle.Right;
        header.Controls.Add(addRom);
        var trailerSettings = Button("Trailer settings", () => OpenMediaSettings(true), 6);
        trailerSettings.Dock = DockStyle.Right;
        header.Controls.Add(trailerSettings);
        title.Dock = DockStyle.Left;
        var consoleTabsPanel = BuildConsoleTabs();
        header.Controls.Add(consoleTabsPanel);
        header.Controls.Add(title);

        play = Button("Play", async () => await LaunchSelectedAsync(), 0, primary: true);
        gameHub = Button("Game details", OpenGameHub, 1);
        favorite = Button("Favorite", ToggleFavorite, 3);
        artwork = Button("Game artwork", EditArtwork, 5);
        previous = Button("Previous", () => ChangePage(-1), 7);
        next = Button("Next", () => ChangePage(1), 4);
        var footer = new FlowLayoutPanel { Dock = DockStyle.Top, AutoSize = true, AutoSizeMode = AutoSizeMode.GrowAndShrink,
            Padding = new Padding(8, 5, 8, 0), WrapContents = true };
        actionBar = new Panel { Dock = DockStyle.Bottom, AutoSize = true, AutoSizeMode = AutoSizeMode.GrowAndShrink };
        actionBar.Paint += (_, e) =>
        {
            if (actionBar.Width == 0) return;
            var strip = new Rectangle(0, 0, actionBar.Width, 1);
            using var gradient = new System.Drawing.Drawing2D.LinearGradientBrush(strip,
                Color.FromArgb(130, CosmicAccent), Color.FromArgb(18, CosmicAccent), 0f);
            using var edge = new Pen(gradient);
            e.Graphics.DrawLine(edge, 0, 0, actionBar.Width, 0);
        };
        status.Dock = DockStyle.Top;
        status.Height = LibraryPixels(21);
        status.Padding = new Padding(12, 1, 8, 2);
        actionBar.Controls.Add(status);
        actionBar.Controls.Add(footer);
        var options = LibraryButton("Game options", 2);
        options.Click += (_, _) =>
        {
            if (Current is { } game) ShowGameMenu(game, options, new Point(0, options.Height));
        };
        trailerAction = Button("Play trailer", ToggleTrailerPlayback, 6);
        footer.Controls.AddRange([play, gameHub, favorite, artwork, options, trailerAction, previous, next, inputHint]);
        foreach (Control target in footer.Controls.Cast<Control>().Append(actionBar))
        {
            target.MouseEnter += (_, _) => { if (fullscreenBrowsing && actionBar.Enabled) RestoreBrowsing(true); };
            target.Enter += (_, _) => { if (fullscreenBrowsing && actionBar.Enabled) RestoreBrowsing(true); };
        }
        var content = new Panel { Dock = DockStyle.Fill };
        var info = new Panel { BackColor = Color.FromArgb(6, 16, 40), Padding = new Padding(6, 12, 6, 6) };
        var shelf = new Panel { BackColor = Color.FromArgb(3, 7, 19) };
        var backdrop = new Panel
        {
            Name = "LibraryTrailerBackground", Bounds = ClientRectangle, BackColor = heroArt.BackColor,
            Enabled = false,
            Anchor = AnchorStyles.Top | AnchorStyles.Bottom | AnchorStyles.Left | AnchorStyles.Right
        };
        backdrop.Controls.Add(heroArt);
        trailer = new LibraryTrailer(backdrop, heroArt);
        trailer.StateChanged += UpdateTrailerAction;
        ConfigureCinematic();
        ConfigureLive();
        gameHeading.Height = 44;
        gameHeading.Font = CosmicTypography.Heading(22);
        gameHeading.ForeColor = RForm.foreMain;
        gameHeading.Padding = new Padding(10, 0, 5, 0);
        var metadataPanel = new Panel { Dock = DockStyle.Fill, Padding = new Padding(10, 6, 8, 6) };
        metadataPanel.Controls.Add(details);
        info.Controls.Add(metadataPanel);
        info.Controls.Add(heroLogo);
        info.Controls.Add(gameHeading);
        shelf.Controls.Add(cards);
        content.Controls.Add(info);
        content.Controls.Add(shelf);
        bool arrangingForeground = false;
        (Size Client, int ActionRight)? lastViewport = null;
        (Size Client, int ActionRight) CurrentViewport() => (content.ClientSize,
            UseConsoleLayout ? actionBar.Left + footer.Left + trailerAction.Right - content.Left : 0);
        void LayoutForeground()
        {
            if (arrangingForeground || content.IsDisposed || content.Disposing) return;
            arrangingForeground = true;
            try
            {
                var client = content.ClientSize;
                int inset = Math.Min(LibraryPixels(fullscreenBrowsing ? 22 : 12), Math.Min(client.Width / 4, client.Height / 4));
                int width = Math.Max(0, client.Width - inset * 2);
                int height = Math.Max(0, client.Height - inset * 2);
                if (fullscreenBrowsing)
                {
                    int shelfHeight = Math.Max(0, Math.Min(LibraryPixels((int)((UseTrailerLoversLayout ? 210 : 238) -
                        (resizeCoverTiles ? cinematicProgress : 0) * 112)), height * 34 / 100));
                    int shelfTop = client.Height - inset - shelfHeight;
                    int infoWidth = width * (UseTrailerLoversLayout ? 44 : 34) / 100;
                    int infoHeight = Math.Min(LibraryPixels((int)(245 - cinematicProgress * 144)), height);
                    if (UseConsoleLayout)
                    {
                        shelfHeight = Math.Min(LibraryPixels((int)(192 - (resizeCoverTiles ? cinematicProgress : 0) * 82)), height / 3);
                        shelf.Bounds = new Rectangle(inset, inset, width, shelfHeight);
                        int available = Math.Max(0, client.Height - shelf.Bottom - inset);
                        infoHeight = Math.Min(LibraryPixels((int)(315 - cinematicProgress * 115)), available);
                        int trailerRight = actionBar.Left + footer.Left + trailerAction.Right - content.Left;
                        int metadataWidth = trailerRight - inset;
                        if (metadataWidth < LibraryPixels(250)) metadataWidth = Math.Min(width, LibraryPixels(410));
                        info.Bounds = new Rectangle(inset, client.Height - infoHeight, Math.Clamp(metadataWidth, 0, width), infoHeight);
                    }
                    else if (UseTrailerLoversLayout || width < LibraryPixels(620))
                    {
                        int infoBottom = Math.Max(inset, shelfTop - inset);
                        infoHeight = Math.Min(infoHeight, infoBottom - inset);
                        info.Bounds = new Rectangle(inset, infoBottom - infoHeight,
                            width < LibraryPixels(620) ? width : infoWidth, infoHeight);
                        shelf.Bounds = new Rectangle(inset, shelfTop, width, shelfHeight);
                    }
                    else
                    {
                        info.Bounds = new Rectangle(inset, client.Height - inset - infoHeight, infoWidth, infoHeight);
                        shelf.Bounds = new Rectangle(info.Right + inset, shelfTop, Math.Max(0, width - infoWidth - inset), shelfHeight);
                    }
                    int logo = LibraryPixels((int)(66 - cinematicProgress * 32));
                    heroLogo.Height = Math.Clamp(logo, 0, Math.Max(0, info.ClientSize.Height - gameHeading.Height - LibraryPixels(30)));
                    metadataPanel.Visible = !UseTrailerLoversLayout || cinematicProgress < .65;
                }
                else
                {
                    int infoHeight = Math.Max(0, height - inset) * (view.SelectedIndex == 0 ? 57 : 36) / 100;
                    info.Bounds = new Rectangle(inset, inset, width / 3, infoHeight);
                    shelf.Bounds = new Rectangle(inset, info.Bottom + inset, width, Math.Max(0, height - infoHeight - inset));
                }
                LayoutCarousel();
                SizeLibraryTiles();
            }
            finally
            {
                lastViewport = CurrentViewport();
                arrangingForeground = false;
            }
        }
        void ClipForeground()
        {
            if (content.IsDisposed || content.Disposing) return;
            var priorRegion = content.Region;
            var clipped = new Region(info.Bounds);
            if (!fullscreenBrowsing)
                clipped.Union(shelf.Bounds);
            else
            {
                foreach (Control tile in cards.Controls)
                {
                    if (tile.Width <= 0 || tile.Height <= 0) continue;
                    int x = shelf.Left + cards.Left + tile.Left;
                    int y = shelf.Top + cards.Top + tile.Top;
                    if (!shelf.Bounds.IntersectsWith(new Rectangle(x, y, tile.Width, tile.Height))) continue;
                    using var cover = tile.Region?.Clone() ?? new Region(tile.ClientRectangle);
                    cover.Translate(x, y);
                    cover.Intersect(shelf.Bounds);
                    clipped.Union(cover);
                }
            }
            content.Region = clipped;
            priorRegion?.Dispose();
        }
        clipForeground = ClipForeground;
        void LayoutCarousel()
        {
            Size viewport = shelf.ClientSize;
            cards.Bounds = new Rectangle(0, 0, viewport.Width, viewport.Height);
        }
        updateBrowsingLayout = () =>
        {
            toolbar.Visible = !fullscreenBrowsing;
            consoleTabsPanel.Visible = fullscreenBrowsing;
            categoryRail.Visible = fullscreenBrowsing && categories.Controls.Count > 0;
            trailerSettings.Visible = fullscreenBrowsing;
            gameHeading.Visible = fullscreenBrowsing;
            metadataPanel.Visible = true;
            info.BackColor = UseTrailerLoversLayout ? Color.FromArgb(15, 18, 25) : Color.FromArgb(6, 16, 40);
            details.BackColor = info.BackColor;
            details.ForeColor = Color.FromArgb(235, 240, 250);
            shelf.BackColor = UseTrailerLoversLayout ? Color.FromArgb(12, 15, 22) : Color.FromArgb(3, 7, 19);
            favorite.Visible = artwork.Visible = !fullscreenBrowsing;
            browsingMode.Text = browsingMode.AccessibleName = fullscreenBrowsing ? "Library tools" : "Fullscreen browsing";
            heroLogo.Height = LibraryPixels(fullscreenBrowsing ? 66 : 88);
            cards.WrapContents = !fullscreenBrowsing && view.SelectedIndex == 1;

            heroLogo.AlignLeft = UseConsoleLayout;
            heroLogo.Invalidate();
            LayoutForeground();
        };
        bool layoutQueued = false;
        void QueueForegroundLayout()
        {
            if (layoutQueued || arrangingForeground || closing || !content.IsHandleCreated || lastViewport == CurrentViewport()) return;
            layoutQueued = true;
            content.BeginInvoke(() =>
            {
                layoutQueued = false;
                if (!closing && !content.IsDisposed && lastViewport != CurrentViewport()) LayoutForeground();
            });
        }
        layoutForeground = LayoutForeground;
        footer.Layout += (_, _) => { if (UseConsoleLayout) QueueForegroundLayout(); };
        content.SizeChanged += (_, _) => QueueForegroundLayout();
        shelf.SizeChanged += (_, _) => QueueForegroundLayout();
        cards.SizeChanged += (_, _) => QueueForegroundLayout();
        cards.Scroll += (_, _) => ClipForeground();
        cards.Scrolled = ClipForeground;
        cards.ScrollInput = () => { if (fullscreenBrowsing) RestoreBrowsing(true); };
        view.SelectedIndexChanged += (_, _) =>
        {
            cards.WrapContents = !fullscreenBrowsing && view.SelectedIndex == 1;
            LayoutCarousel();
            LayoutForeground();
        };
        Controls.Add(backdrop);
        Controls.Add(content);
        Controls.Add(actionBar);
        Controls.Add(toolbar);
        categoryRail.Controls.Add(categories);
        categoryRail.SizeChanged += (_, _) => categories.Bounds = new Rectangle(0, 0, categoryRail.ClientSize.Width,
            categoryRail.ClientSize.Height);
        categories.Bounds = new Rectangle(0, 0, categoryRail.ClientSize.Width, categoryRail.ClientSize.Height);
        Controls.Add(categoryRail);
        Controls.Add(header);
        Controls.Add(consolePrompt);
        Controls.SetChildIndex(consolePrompt, 0);
        backdrop.SendToBack();
        foreach (var surface in new Control[] { content, header, toolbar, actionBar })
            surface.BackColor = Color.FromArgb(3, 7, 19);
        foreach (var layer in new Control[] { content, actionBar })
            layer.HandleCreated += (_, _) => ApplyTrailerLayerOpacity();
        // Navigation labels and buttons stay on ordinary WinForms windows.
        trailerLayers = [content];
        updateBrowsingLayout();

        search.TextChanged += (_, _) => ResetPage();
        platform.SelectedIndexChanged += (_, _) => ResetPage();
        view.SelectedIndexChanged += (_, _) => ResetPage();
        sort.SelectedIndexChanged += (_, _) => ResetPage();
        source.SelectedIndexChanged += (_, _) => ResetPage();
        installation.DropDown += (_, _) => _ = RefreshSteamInstallationAsync();
        installation.SelectedIndexChanged += (_, _) =>
        {
            _ = RefreshSteamInstallationAsync();
            ResetPage();
        };
        favorites.CheckedChanged += (_, _) => ResetPage();
        bool initialMatched = false;
        Load += (_, _) =>
        {
            if (TopLevel) Bounds = bounds;
            if (showStartup) fullscreenBrowsing = true;
            updateBrowsingLayout();
            ApplyTrailerLayerOpacity();
            RefreshPlatforms(InitialGamePath);
            if (Current != null && string.Equals(Current.Path, InitialGamePath, StringComparison.OrdinalIgnoreCase))
                initialMatched = true;
        };
        Shown += async (_, _) =>
        {
            if (closing) return;
            Select(selected, true);
            if (initialMatched && LaunchInitialGame && Current != null &&
                string.Equals(Current.Path, InitialGamePath, StringComparison.OrdinalIgnoreCase))
            {
                await LaunchSelectedAsync();
                if (closing || IsDisposed) return;
            }
            bool enrichMetadata = AppConfig.IsNotFalse("cosmic_metadata_auto");
            bool enrichTrailers = AppConfig.IsNotFalse("cosmic_trailer_auto_download");
            if ((enrichMetadata || enrichTrailers) && !AppConfig.Is("cosmic_enrichment_backfill_v2"))
            {
                if (media.Enqueue(library.Games(), enrichMetadata, enrichTrailers, start: false))
                    AppConfig.Set("cosmic_enrichment_backfill_v2", 1);
            }
            if (showStartup && !ReduceMotion && AppConfig.IsNotFalse("cosmic_console_intro"))
                await ShowConsoleIntroAsync();
            if (closing) return;
            presentationReady = true;
            if (fullscreenBrowsing) RestoreBrowsing(true);
            if (!ShowRequestedDetails(initialMatched)) RefreshSelectedTrailer();
            if (ownsMedia) media.Suspend(!Visible || launching);
            _ = RefreshSteamInstallationAsync();
            if (AppConfig.IsNotFalse("cosmic_rescan_roms")) await RescanSavedRomsAsync();
        };
        VisibleChanged += (_, _) =>
        {
            previousInput = LibraryGamepad.Read();
            heldDirection = 0;
            gamepad.Enabled = Visible;
            UpdateLiveActivity();
            if (ownsMedia) media.Suspend(!Visible || !presentationReady || launching);
            if (!Visible)
            {
                RestoreBrowsing(false);
                artworkLoad?.Cancel();
                heroLoad?.Cancel();
                trailer.Suspend();
            }
        };
        gamepad.Tick += (_, _) => ReadController();
        TrackPlaybackWindow(RestoreBrowsing);
        FormClosed += (_, args) =>
        {
            if (closing) return;
            closing = true;
            artworkLoad?.Cancel();
            artworkLoad?.Dispose();
            artworkLoad = null;
            ClearConsoleBackdrop();
            if (ownsMedia) media.Dispose();
            libraryMenu.Dispose();
            gameMenu?.Dispose();
            libraryLifetime.Cancel();
            libraryLifetime.Dispose();
            gamepad.Dispose();
            cinematicIdle.Dispose();
            cinematicAnimation.Dispose();
            live.FrameChanged -= PaintLiveFrame;
            if (ownsLive) live.Dispose();
            trailer.Dispose();
            heroLoad?.Cancel();
            heroLoad?.Dispose();
            heroLoad = null;
            heroArt.SetArtwork(null, false);
            ReplaceImage(heroLogo, null);
            foreach (var item in visibleGames) ReplaceImage(item.Cover, null);
            categories.SuspendLayout();
            try
            {
                foreach (var badge in categories.Controls.OfType<Button>())
                {
                    var image = badge.Image;
                    badge.Image = null;
                    image?.Dispose();
                }
            }
            finally { categories.ResumeLayout(false); }
            if (returnOnClose && args.CloseReason == CloseReason.UserClosing) returnToHud();
        };
    }

    private static RButton Button(string text, Action action, int color = 0, bool primary = false)
    {
        var button = LibraryButton(text, color, primary);
        button.Click += (_, _) => action();
        return button;
    }

    private static RButton LibraryButton(string text, int color, bool primary = false)
    {
        Color accent = LibraryButtonColors[color];
        return new CosmicLibraryButton(accent, primary)
        {
            Text = text, AccessibleName = text, AutoSize = true, BorderRadius = 14,
            MinimumSize = new Size(primary ? 145 : 108, primary ? 54 : 47),
            Margin = new Padding(5, 2, 5, 2), Padding = new Padding(10, 0, 10, 0),
            BorderColor = accent, Font = primary ? LibraryPrimaryFont : LibraryCommandFont
        };
    }

    private static readonly Font LibraryCommandFont = CosmicTypography.Command;
    private static readonly Font LibraryPrimaryFont = CosmicTypography.Primary;

    private sealed class CosmicLibraryButton : RButton
    {
        internal CosmicLibraryButton(Color accent, bool primary)
        {
            var surface = primary ? Color.FromArgb(14, 57, 64) : Color.FromArgb(9, 21, 42);
            HudAppearance = new HudButtonAppearance(HudGlyph.None, surface, Shift(surface, accent, .16f),
                primary ? accent : Shift(accent, Color.FromArgb(45, 48, 65), .35f),
                Color.White, Color.FromArgb(155, 162, 184), accent, false, true);
            Activated = primary;
        }
    }

    private static readonly Color[] LibraryButtonColors =
    [
        CosmicAccents[0], CosmicAccents[1], CosmicAccents[2], CosmicAccents[3], CosmicAccents[4],
        Color.FromArgb(101, 198, 255), Color.FromArgb(255, 183, 112), Color.FromArgb(245, 125, 153)
    ];

    private void RefreshPlatforms(string? requestedPath = null)
    {
        building = true;
        var before = platform.SelectedItem;
        platform.Items.Clear();
        platform.Items.Add("All platforms");
        var states = library.States();
        platform.Items.AddRange(library.Games()
            .Select(game => states.TryGetValue(game.Path, out var state) ? state.Platform : "Windows")
            .Distinct(StringComparer.OrdinalIgnoreCase).Order().Cast<object>().ToArray());
        platform.SelectedItem = before;
        if (platform.SelectedIndex < 0) platform.SelectedIndex = 0;
        building = false;
        RefreshCategoryRail();
        ResetPage(requestedPath: requestedPath);
    }

    private void ResetPage(IReadOnlyDictionary<string, int>? installationSnapshot = null, string? requestedPath = null)
    {
        if (building) return;
        bool restoreFocus = cards.ContainsFocus;
        int previousPosition = page * PageSize + Math.Max(0, selected);
        string? focusedPath = requestedPath ?? (restoreFocus ? Current?.Path : null);
        page = 0;
        var states = library.States();
        string searchText = search.Text.Trim();
        LibraryGameState State(LibraryGame game) => states.TryGetValue(game.Path, out var state) ? state : new LibraryGameState();
        var games = library.Games().Where(game =>
        {
            var state = State(game);
            return game.Name.Contains(searchText, StringComparison.OrdinalIgnoreCase) &&
                (platform.SelectedIndex <= 0 || state.Platform == (string?)platform.SelectedItem) &&
                (!(favorites.Checked || consoleView == ConsoleView.Favorites) || state.Favorite) &&
                (consoleView != ConsoleView.Recent || state.LastPlayed.HasValue) &&
                (collection.Length == 0 || (state.Collections ?? []).Contains(collection, StringComparer.OrdinalIgnoreCase)) &&
                (source.SelectedIndex == 0 || source.SelectedIndex == GameSource(game)) &&
                (installation.SelectedIndex == 0 || installation.SelectedIndex == (installationSnapshot?.GetValueOrDefault(game.Path) ?? InstallationStatus(game)));
        });
        var sortedGames = sort.SelectedIndex == 1 || consoleView == ConsoleView.Recent
            ? games.OrderByDescending(game => State(game).LastPlayed).ThenBy(game => game.Name).ToArray()
            : games.OrderBy(game => game.Name).ToArray();
        matching = sortedGames;
        int focusedIndex = focusedPath == null ? -1 : Array.FindIndex(sortedGames,
            game => game.Path.Equals(focusedPath, StringComparison.OrdinalIgnoreCase));
        if (focusedIndex < 0 && restoreFocus) focusedIndex = Math.Min(previousPosition, sortedGames.Length - 1);
        if (focusedIndex >= 0) page = focusedIndex / PageSize;
        Render(Math.Max(0, focusedIndex) % PageSize, restoreFocus);
    }

    private async Task RefreshSteamInstallationAsync()
    {
        if (closing || IsDisposed) return;
        if (refreshingSteamInstallation)
        {
            steamInstallationDirty = true;
            return;
        }
        refreshingSteamInstallation = true;
        try
        {
            var current = await Task.Run(() =>
            {
                try { return LibraryImport.ScanSteam(CancellationToken.None).Select(game => game.Game.SteamAppId!.Value).ToHashSet(); }
                catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
                {
                    Logger.WriteLine("Steam installation scan failed: " + ex.Message);
                    return null;
                }
            });
            if (current == null || closing || IsDisposed) return;
            if (installedSteamGames.SetEquals(current)) return;
            installedSteamGames = current;
            if (installation.SelectedIndex != 0) ResetPage();
        }
        finally
        {
            refreshingSteamInstallation = false;
            if (steamInstallationDirty && !closing && !IsDisposed)
            {
                steamInstallationDirty = false;
                _ = RefreshSteamInstallationAsync();
            }
        }
    }

    private static int GameSource(LibraryGame game)
    {
        if (game.SteamIdentity.HasValue) return 1;
        if (game.Actions?.Any(action => action.Kind == LibraryActionKind.Emulator) == true) return 3;
        if (Path.IsPathFullyQualified(game.Path) ||
            game.Actions?.Any(action => action.Kind is LibraryActionKind.Executable or LibraryActionKind.Shortcut) == true) return 2;
        return 4;
    }

    private int InstallationStatus(LibraryGame game) => InstallationStatus(game, installedSteamGames);

    private static int InstallationStatus(LibraryGame game, HashSet<int> knownSteam)
    {
        if (game.SteamIdentity is int id) return knownSteam.Contains(id) ? 1 : 2;
        var files = LibraryLauncher.Actions(game).Select(action => action.Kind switch
        {
            LibraryActionKind.Emulator => action.Rom,
            LibraryActionKind.Executable or LibraryActionKind.Shortcut => action.Target,
            _ => null
        }).Where(path => !string.IsNullOrEmpty(path)).ToArray();
        if (files.Length != 0) return files.Any(File.Exists) ? 1 : 2;
        if (Path.IsPathFullyQualified(game.Path)) return File.Exists(game.Path) ? 1 : 2;
        return 3;
    }

    private void ChangePage(int direction)
    {
        int target = page + direction;
        if (target < 0 || target * PageSize >= matching.Count) return;
        bool restoreTileFocus = cards.ContainsFocus;
        page = target;
        Render(0, restoreTileFocus);
    }

    private void Render(int requested, bool focus)
    {
        cards.ResetViewport();
        artworkLoad?.Cancel();
        artworkLoad?.Dispose();
        artworkLoad = new();
        var token = artworkLoad.Token;
        cards.SuspendLayout();
        var previousTiles = visibleGames.ToArray();
        visibleGames.Clear();
        selected = -1;
        foreach (var item in previousTiles)
        {
            ReplaceImage(item.Cover, null);
            item.Button.Parent?.Dispose();
        }
        cards.WrapContents = !fullscreenBrowsing && view.SelectedIndex == 1;
        cards.FlowDirection = FlowDirection.LeftToRight;
        foreach (var game in matching.Skip(page * PageSize).Take(PageSize))
        {
            int index = visibleGames.Count;
            var tile = new LibraryCoverTile { Margin = new Padding(LibraryPixels(6)), Padding = new Padding(LibraryPixels(5)),
                BackColor = Color.FromArgb(18, 34, 66) };
            var image = new PictureBox { Dock = DockStyle.Fill, SizeMode = PictureBoxSizeMode.Zoom };
            var button = new RButton { Dock = DockStyle.Bottom, Text = game.Name, AccessibleName = game.Name,
                AutoEllipsis = true, Height = LibraryPixels(34) };
            button.Click += (_, _) => Select(index, true);
            button.Enter += (_, _) => { if (selected != index && index < visibleGames.Count) Select(index, false); };
            image.Click += (_, _) => Select(index, true);
            void OpenTileMenu(object? sender, MouseEventArgs eventArgs)
            {
                if (eventArgs.Button != MouseButtons.Right || sender is not Control target) return;
                Select(index, false);
                ShowGameMenu(game, target, eventArgs.Location);
            }
            image.MouseUp += OpenTileMenu;
            button.MouseUp += OpenTileMenu;
            tile.Controls.Add(image);
            tile.Controls.Add(button);
            cards.Controls.Add(tile);
            visibleGames.Add((game, button, image));
        }
        cards.ResumeLayout();
        SizeLibraryTiles();
        previous.Enabled = page > 0;
        next.Enabled = (page + 1) * PageSize < matching.Count;
        Select(requested, focus);
        if (focus && visibleGames.Count == 0) (fullscreenBrowsing ? (Control)browsingMode : search).Focus();
        _ = LoadCoversAsync(visibleGames.ToArray(), token);
    }

    private async Task LoadCoversAsync((LibraryGame Game, RButton Button, PictureBox Cover)[] games, CancellationToken token)
    {
        try
        {
            foreach (var game in games)
            {
                token.ThrowIfCancellationRequested();
                var cover = await CosmicArtwork.ReadThumbnailAsync(game.Game.Path, CosmicArtwork.Kind.Cover, 384, token);
                if (token.IsCancellationRequested || game.Cover.IsDisposed) cover?.Dispose();
                else
                {
                    ReplaceImage(game.Cover, cover);
                    if (cover != null && !game.Button.IsDisposed) UpdateTileCaption(game.Game, game.Button, game.Cover);
                }
            }
        }
        catch (OperationCanceledException) when (token.IsCancellationRequested) { }
        catch (Exception ex) { Logger.WriteLine("Library cover preview: " + ex.GetType().Name); }
    }

    private LibraryGame? Current => selected >= 0 && selected < visibleGames.Count ? visibleGames[selected].Game : null;

    private void Select(int index, bool focus)
    {
        if (closing || IsDisposed || Disposing) return;
        int prior = selected;
        if (selected >= 0 && selected < visibleGames.Count)
        {
            var old = visibleGames[selected].Button;
            old.Activated = false;
            old.Parent.BackColor = Color.FromArgb(18, 34, 66);
        }
        selected = index >= 0 && index < visibleGames.Count ? index : -1;
        var game = Current;
        gameHub.Enabled = favorite.Enabled = artwork.Enabled = game != null && !launching;
        play.Enabled = game != null && !launching && LibraryLauncher.Actions(game).Count > 0;
        if (game == null)
        {
            heroLoad?.Cancel();
            trailer.Stop();
            UpdateHeroArt(null);
            ReplaceImage(heroLogo, null);
            heroLogo.Hide();
            gameHeading.Text = "";
            details.Text = "No games match this view.";
            return;
        }
        var item = visibleGames[selected];
        if (fullscreenBrowsing && prior != selected) SizeLibraryTiles();
        item.Button.BorderColor = CosmicAccent;
        item.Button.Activated = true;
        item.Button.Parent.BackColor = CosmicAccent;
        if (focus)
        {
            cards.FocusTile(item.Button);
            clipForeground?.Invoke();
        }
        var state = library.Get(game.Path);

        if (fullscreenBrowsing && (focus || prior != selected)) RestoreBrowsing(true);
        if (prior != selected) trailer.Stop();
        if (prior != selected || !focus)
        {
            heroLoad?.Cancel();
            heroLoad?.Dispose();
            heroLoad = new CancellationTokenSource();
            ReplaceImage(heroLogo, null);
            heroLogo.Hide();
            if (item.Cover.Image == null) heroArt.SetArtwork(null, false);
            else UpdateHeroArt(item.Cover.Image);
            _ = LoadHeroAsync(game.Path, heroLoad.Token);
        }
        RefreshSelectedTrailer();
        UpdateTrailerAction();
        favorite.Text = state.Favorite ? "Remove favorite" : "Favorite";
        gameHeading.Text = game.Name;
        string metadataText = DescribeGame(game, state, includeTitle: !fullscreenBrowsing);
        if (details.Text != metadataText)
        {
            details.Text = metadataText;
            details.Select(0, 0);
            details.ScrollToCaret();
        }
        status.Text = fullscreenBrowsing
            ? $"{(collection.Length == 0 ? "" : collection + " · ")}{matching.Count} games · LB/RB Switch view · A Game details · B Return · X Media · Y Options"
            : $"{matching.Count} games · A Play · B Return · X Media · Y Options · F11 View";
    }

    private static string DescribeGame(LibraryGame game, LibraryGameState state, bool includeTitle = false)
    {
        var lines = new List<string>();
        if (includeTitle) lines.Add(game.Name);
        void Field(string name, string? value)
        {
            if (!string.IsNullOrWhiteSpace(value)) lines.Add($"{name}  ·  {value.Trim()}");
        }

        var metadata = state.Metadata;
        Field("Platform", state.Platform);
        if (!string.Equals(state.Platform, metadata?.Platforms, StringComparison.OrdinalIgnoreCase))
            Field("Released on", metadata?.Platforms);
        Field("Release date", metadata?.Released);
        Field("Genres", metadata?.Genres);
        Field("Developer", metadata?.Developers);
        Field("Publisher", metadata?.Publishers);
        if (!string.IsNullOrWhiteSpace(metadata?.Description))
        {
            lines.Add("");
            lines.Add(metadata.Description.Trim());
            lines.Add("");
        }
        Field("Playtime", TimeSpan.FromSeconds(Math.Max(0, state.PlayedSeconds)).ToString("g"));
        Field("Last played", state.LastPlayed?.ToLocalTime().ToString("g") ?? "Never");
        if (state.Favorite) lines.Add("Favorite");
        if (state.Collections is { Length: > 0 }) Field("Collections", string.Join(", ", state.Collections));
        Field("Metadata source", metadata?.Source);
        Field("Steam App ID", game.SteamIdentity?.ToString());
        Field("IGDB ID", metadata?.IgdbId?.ToString());
        Field("Online trailer", YouTubeTrailerSearch.WatchUri(metadata?.Trailer) == null ? null : metadata?.TrailerKind);
        Field("Micro trailer", OfflineTrailer.Available(metadata?.LocalMicroVideo) ? "Available offline" : null);
        if (state.LastEnrichmentCheck is { } checkedAt)
            Field("Media check", $"{state.EnrichmentResult} · {checkedAt.ToLocalTime():g}");
        if (metadata != null && (!string.IsNullOrWhiteSpace(metadata.Trailer) || OfflineTrailer.Available(metadata.LocalVideo)))
            Field("Trailer", OfflineTrailer.Available(metadata.LocalVideo) ? "Available offline" : "Online source available");
        return string.Join(Environment.NewLine, lines).ReplaceLineEndings(Environment.NewLine);
    }

    private void UpdateHeroArt(Image? cover)
    {
        if (cover == null && Current != null) return;
        if (Current == null) live.GameAccent = Color.Empty;
        heroArt.SetArtwork(cover == null ? null : (Image)cover.Clone(), fullscreenBrowsing && !ReduceMotion);
        UpdateLiveActivity();
    }

    private static void ReplaceImage(PictureBox target, Image? image)
    {
        var previous = target.Image;
        if (ReferenceEquals(previous, image)) return;
        target.Image = image;
        previous?.Dispose();
    }

    private async Task LoadHeroAsync(string path, CancellationToken token)
    {
        try
        {
            var background = await CosmicArtwork.ReadThumbnailAsync(path, CosmicArtwork.Kind.Banner, 1280, token)
                ?? await CosmicArtwork.ReadThumbnailAsync(path, CosmicArtwork.Kind.Cover, 480, token);
            if (token.IsCancellationRequested || closing || IsDisposed || Current?.Path != path) { background?.Dispose(); return; }
            UpdateLiveGameAccent(background);
            heroArt.SetArtwork(background, fullscreenBrowsing && Visible && !ReduceMotion && !launching);
            UpdateLiveActivity();
            var logo = await CosmicArtwork.ReadThumbnailAsync(path, CosmicArtwork.Kind.Logo, 480, token);
            if (token.IsCancellationRequested || closing || IsDisposed || Current?.Path != path) logo?.Dispose();
            else
            {
                ReplaceImage(heroLogo, logo);
                heroLogo.Visible = logo != null;
            }
        }
        catch (OperationCanceledException) when (token.IsCancellationRequested) { }
        catch (Exception ex) { Logger.WriteLine("Library showcase: " + ex.GetType().Name); }
    }

    private void ToggleFavorite()
    {
        if (Current is not { } game) return;
        var state = library.Get(game.Path);
        library.Save(game.Path, state with { Favorite = !state.Favorite });
        if (favorites.Checked || consoleView == ConsoleView.Favorites) ResetPage();
        else Select(selected, false);
    }

    private void AddGame()
    {
        using var picker = new OpenFileDialog { Filter = "Windows executables (*.exe)|*.exe", CheckFileExists = true, RestoreDirectory = true };
        if (LibraryDialog.ShowPicker(this, picker) != DialogResult.OK) return;
        var imported = library.Import([new LibraryGame(picker.FileName, null, null)]);
        if (imported.Count == 0)
        {
            status.Text = "That game is already in your library.";
            return;
        }
        QueueImported(imported);
        RefreshPlatforms();
    }

    private void QueueImported(IReadOnlyList<LibraryGame> imported, bool start = true) =>
        media.Enqueue(imported, AppConfig.IsNotFalse("cosmic_metadata_auto"),
            AppConfig.IsNotFalse("cosmic_trailer_auto_download"), start: start);

    internal void QueueHudGame(string path) => QueueImported(library.Games()
        .Where(game => game.Path.Equals(path, StringComparison.OrdinalIgnoreCase)).ToArray());

    private void EditArtwork()
    {
        if (Current is not { } game) return;
        using var dialog = new CosmicArtworkDialog(game.Path, game.Name);
        if (GHelper.UI.ScreenNavigation.Show(this, dialog) == DialogResult.OK && dialog.GameTitle.Length > 0)
            library.UpdateTitle(game.Path, dialog.GameTitle);
        ResetPage();
    }

    private void EditActions()
    {
        if (Current is not { } game) return;
        if (game.Actions?.Any(action => action.Kind == LibraryActionKind.PlayStation) == true)
        {
            ShowConsolePanel("PlayStation console", "Manage the console address and profile in Exotic PlayStation.", Button("Back", CloseConsolePanel, 7));
            return;
        }
        using var editor = new LibraryActionsForm(game);
        if (GHelper.UI.ScreenNavigation.Show(this, editor) != DialogResult.OK) return;
        library.Update(game with { Actions = editor.Actions });
        ResetPage();
    }

    private async Task ImportGamesAsync(bool romOnly = false)
    {
        using var importer = new LibraryImportForm(romOnly: romOnly);
        var outcome = await ScreenNavigation.ShowAsync(this, importer);
        if (IsDisposed || Disposing) return;
        if (importer.CommittedRoms.Count > 0)
        {
            QueueImported(importer.CommittedRoms, start: false);
            await RefreshRomLibraryAsync();
        }
        if (outcome == DialogResult.OK) await ImportGamesAsync(importer.Selected);
    }

    private bool romRefreshPending;

    private async Task RefreshRomLibraryAsync()
    {
        if (IsDisposed || closing) return;
        if (ScreenNavigation.HasChildRoute(this)) { romRefreshPending = true; return; }
        romRefreshPending = false;
        Dictionary<string, int>? installations = null;
        if (installation.SelectedIndex > 0)
        {
            var token = libraryLifetime.Token;
            var knownSteam = installedSteamGames;
            try
            {
                installations = await Task.Run(() =>
                {
                    var result = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
                    foreach (var game in library.Games())
                    {
                        token.ThrowIfCancellationRequested();
                        result[game.Path] = InstallationStatus(game, knownSteam);
                    }
                    return result;
                }, token);
            }
            catch (OperationCanceledException) when (token.IsCancellationRequested) { return; }
        }
        if (IsDisposed || closing) return;
        if (ScreenNavigation.HasChildRoute(this)) { romRefreshPending = true; return; }
        ResetPage(installations);
        media.ResumeWork();
    }

    private async Task RescanSavedRomsAsync()
    {
        var token = libraryLifetime.Token;
        try
        {
            var profiles = await Task.Run(LibraryImport.SavedScans, token);
            int problemScans = 0;
            var added = new List<LibraryGame>();
            foreach (var scan in profiles)
            {
                var result = await RomImport.RunAsync(scan.RomDirectory, scan.Emulator, true, scan, null, token, automatic: true);
                added.AddRange(result.Games);
                if (result.Error != null || result.Progress.Failed > 0) problemScans++;
                if (token.IsCancellationRequested || IsDisposed) return;
            }
            if (!IsDisposed && added.Count > 0)
            {
                QueueImported(added, start: false);
                await RefreshRomLibraryAsync();
            }
            if (!IsDisposed && !token.IsCancellationRequested && problemScans > 0)
                status.Text = $"Imported {added.Count} games. Check emulator paths and files for {problemScans} saved scans.";
        }
        catch (OperationCanceledException) when (token.IsCancellationRequested) { }
        catch (Exception ex) { if (!IsDisposed) status.Text = "Saved scan could not complete. " + ex.Message; }
    }

    private async Task ImportGamesAsync(IEnumerable<ImportedGame> candidates)
    {
        var token = libraryLifetime.Token;
        var requested = candidates.ToArray();
        var existing = library.Games().ToArray();
        ImportedGame[] selected;
        try
        {
            status.Text = "Checking for duplicate games…";
            selected = await Task.Run(() => RomDuplicates.SkipCopies(requested, existing, token), token);
        }
        catch (OperationCanceledException) when (token.IsCancellationRequested) { return; }
        if (IsDisposed || token.IsCancellationRequested) return;
        var formats = selected.ToDictionary(item => item.Game.Path, StringComparer.OrdinalIgnoreCase);
        var imported = library.Import(selected.Select(item => item.Game));
        foreach (var game in imported)
        {
            var state = library.Get(game.Path);
            var item = formats[game.Path];
            library.Save(game.Path, state with { Platform = item.Platform, Metadata = item.Metadata ?? state.Metadata });
        }
        QueueImported(imported, start: false);
        RefreshPlatforms();
        status.Text = imported.Count > 0 ? $"Imported {imported.Count} games." : "No new games to import.";
        foreach (var game in imported)
        {
            var item = formats[game.Path];
            try
            {
                if (item.Artwork != null)
                    foreach (var (kind, file) in item.Artwork)
                        await CosmicArtwork.SaveAsync(game.Path, kind, file, token, replace: false);
                if (item.Platform.Equals("Recompiled", StringComparison.OrdinalIgnoreCase))
                    await RecompArtwork.PopulateLocalAsync(game, item.Artwork, token);
            }
            catch (OperationCanceledException) when (token.IsCancellationRequested) { return; }
            catch (Exception ex) { Logger.WriteLine("Read-only import artwork: " + ex.GetType().Name); }
            foreach (var (file, micro) in new[] { (item.TrailerFile, false), (item.MicroTrailerFile, true) })
            {
                if (file == null) continue;
                try
                {
                    var before = library.Get(game.Path).Metadata;
                    if (OfflineTrailer.Available(micro ? before?.LocalMicroVideo : before?.LocalVideo)) continue;
                    string target = await Task.Run(() => micro
                        ? TrailerDownload.CreateMicroTrailerAsync(game.Path, file, false, token)
                        : TrailerDownload.ImportLocalAsync(game.Path, file, token), token);
                    if (IsDisposed || token.IsCancellationRequested) return;
                    library.AssignTrailer(game.Path, before, target, micro);
                }
                catch (OperationCanceledException) when (token.IsCancellationRequested) { return; }
                catch (Exception ex) { Logger.WriteLine("Read-only import trailer: " + ex.GetType().Name); }
            }
        }
        media.ResumeWork();
    }

    private void EditMetadata()
    {
        if (Current is not { } game) return;
        using var dialog = new LibraryMetadataForm(library, game, library.Get(game.Path).Metadata ?? new());
        if (GHelper.UI.ScreenNavigation.Show(this, dialog) != DialogResult.OK) { RefreshMedia(game.Path); return; }
        if (!string.IsNullOrWhiteSpace(dialog.GameTitle)) library.UpdateTitle(game.Path, dialog.GameTitle);
        var state = library.Get(game.Path);
        var slots = state.Metadata ?? new();
        library.Save(game.Path, state with { Metadata = dialog.Metadata with
        {
            LocalVideo = slots.LocalVideo, LocalMicroVideo = slots.LocalMicroVideo,
            FullSourceHash = slots.FullSourceHash, MicroSourceHash = slots.MicroSourceHash,
            PreviousFull = slots.PreviousFull, PreviousMicro = slots.PreviousMicro,
            PreviousFullHash = slots.PreviousFullHash, PreviousMicroHash = slots.PreviousMicroHash
        } });
        ResetPage();
    }

    internal static Task FillArtworkAsync(LibraryGame game, CancellationToken token) =>
        FillArtworkAsync(game, token, Enum.GetValues<CosmicArtwork.Kind>());

    internal static async Task FillArtworkAsync(LibraryGame game, CancellationToken token, params CosmicArtwork.Kind[] kinds)
    {
        foreach (var kind in kinds)
        {
            token.ThrowIfCancellationRequested();
            if (File.Exists(CosmicArtwork.Slots(game.Path, kind))) continue;
            try
            {
                var metadata = new GameLibrary().Get(game.Path).Metadata;
                string? igdb = kind switch { CosmicArtwork.Kind.Cover => metadata?.CoverUrl, CosmicArtwork.Kind.Banner => metadata?.BackgroundUrl, _ => null };
                if (Uri.TryCreate(igdb, UriKind.Absolute, out var image) && image.Scheme == "https" && image.Host == "images.igdb.com")
                {
                    try
                    {
                        await CosmicArtwork.SaveAsync(game.Path, kind, image.AbsoluteUri, token, replace: false);
                        continue;
                    }
                    catch (Exception ex) when (!token.IsCancellationRequested && ex is HttpRequestException or IOException or ArgumentException)
                    { WinXoticHealth.Report("IGDB artwork", "Degraded", WinXoticHealth.Cause(ex)); }
                }
                foreach (var choice in await CosmicArtwork.SearchAsync(game.MetadataIdentity, game.Name, kind, true, token))
                {
                    try
                    {
                        await CosmicArtwork.SaveAsync(game.Path, kind, choice.Source, token, replace: false);
                        break;
                    }
                    catch (Exception ex) when (!token.IsCancellationRequested && ex is HttpRequestException or IOException or ArgumentException) { }
                }
            }
            catch (Exception ex) when (!token.IsCancellationRequested && ex is HttpRequestException or IOException or ArgumentException) { }
        }
    }
    private void EditPlatform()
    {
        if (Current is not { } game) return;
        var current = library.Get(game.Path);
        using var dialog = new LibraryDialog
        {
            Text = "Game platform", StartPosition = FormStartPosition.CenterParent,
            ClientSize = new Size(320, 88), FormBorderStyle = FormBorderStyle.FixedDialog
        };
        var platformName = new TextBox { Text = current.Platform, Dock = DockStyle.Top, MaxLength = 70, AccessibleName = "Game platform" };
        var save = new RButton { Text = "Save", DialogResult = DialogResult.OK, Dock = DockStyle.Bottom, Height = 33 };
        dialog.Controls.Add(platformName);
        dialog.Controls.Add(save);
        dialog.AcceptButton = save;
        if (GHelper.UI.ScreenNavigation.Show(this, dialog) != DialogResult.OK || string.IsNullOrWhiteSpace(platformName.Text)) return;
        library.Save(game.Path, current with { Platform = platformName.Text.Trim() });
        RefreshPlatforms();
    }

    private async Task LaunchSelectedAsync()
    {
        if (launching || Current is not { } game) return;
        var actions = LibraryLauncher.Actions(game);
        if (actions.Count == 0) return;
        var action = LibraryActionsForm.Choose(this, actions);
        if (action == null) return;
        if (action.Kind == LibraryActionKind.TrustedScript && LibraryDialog.ShowMessage(this,
                $"Run this trusted script?\n\n{action.Target}", "Launch script", MessageBoxButtons.YesNo,
                MessageBoxIcon.Question, MessageBoxDefaultButton.Button2) != DialogResult.Yes) return;
        bool playStation = action.Kind == LibraryActionKind.PlayStation;
        if (playStation && BackgroundActivity.Streaming)
        {
            ShowConsolePanel("PlayStation stream", "Disconnect the current stream before opening another.", Button("Back", CloseConsolePanel, 7));
            return;
        }
        var saveMapping = ExoticSaveSync.Get(game.Path);
        if (saveMapping != null && ExoticSaveSync.Available && AppConfig.IsNotFalse(ExoticSaveSync.Before))
        {
            launching = true;
            try { await ExoticSaveSync.SyncAsync(game.Path, libraryLifetime.Token); }
            catch (OperationCanceledException) when (libraryLifetime.IsCancellationRequested) { return; }
            catch (Exception ex) when (ex is IOException or InvalidDataException or OperationCanceledException or HttpRequestException or InvalidOperationException or
                UnauthorizedAccessException or ArgumentException or System.Text.Json.JsonException or System.Xml.XmlException or KeyNotFoundException)
            {
                WinXoticHealth.Failure("Save Sync", ex);
                if (closing || IsDisposed || ScreenNavigation.Message(this,
                    ex.Message + Environment.NewLine + "Play with the local save and skip synchronization for this session?",
                    "Save Sync", MessageBoxButtons.YesNo) != DialogResult.Yes) return;
                saveMapping = null;
            }
            finally { launching = false; }
            if (closing || IsDisposed) return;
        }
        if (!ExoticSaveSync.TryEnterGame())
        {
            LibraryDialog.ShowMessage(this, "Wait for the current save transfer to finish and launch again.", "Save Sync");
            return;
        }
        launching = true;
        MediaDependencies.Gameplay = true;
        bool saveGameActive = true;
        media.Suspend(true);
        play.Enabled = false;
        var watch = Stopwatch.StartNew();
        var token = libraryLifetime.Token;
        try
        {
            ShowConsolePanel(game.Name, "Launching game…");
            consolePrompt.BackgroundImage = heroArt.Image is { } background ? (Image)background.Clone() : null;
            consolePrompt.BackgroundImageLayout = ImageLayout.Zoom;
            var previous = await Task.Run(() => LibraryLauncher.ExistingProcessIds(action.TrackingExecutable), token);
            using var display = new GHelper.Streaming.PlayStationDeviceLease(playStation, useProfile: !game.Profile.HasValue);
            using var process = await Task.Run(() => LibraryLauncher.Start(action), token);
            if (playStation && process != null) BackgroundActivity.BeginStream(process, playStation: true, profile: action.Console?.Profile);
            try
            {
                if (closing || IsDisposed) return;
                if (string.IsNullOrWhiteSpace(action.TrackingExecutable)) HideForGameplay();
                using var tracked = !string.IsNullOrWhiteSpace(action.TrackingExecutable)
                    ? await Task.Run(() => LibraryLauncher.WaitForTrackedProcessAsync(action.TrackingExecutable, previous, token), token)
                    : null;
                var observed = tracked ?? (string.IsNullOrWhiteSpace(action.TrackingExecutable) &&
                    action.Kind is LibraryActionKind.Executable or LibraryActionKind.Emulator or LibraryActionKind.PlayStation ? process : null);
                if (observed == null)
                {
                    if (!string.IsNullOrWhiteSpace(action.TrackingExecutable))
                        throw new InvalidOperationException("The tracked game process did not appear. Check the tracking executable in Launch actions.");
                    library.MarkPlayed(game.Path, TimeSpan.Zero);
                    returnOnClose = false;
                    Close();
                    return;
                }
                HideForGameplay();
                using var quickResume = action.Kind is LibraryActionKind.Executable or LibraryActionKind.Emulator or LibraryActionKind.Storefront
                    ? QuickResumeSession.Track(game.Name, observed, action.Kind == LibraryActionKind.Emulator ? game.Path : null) : null;
                // Scope a profile to a verified process, never to a fire-and-forget launcher or save sync.
                using (game.Profile is int profile && !observed.HasExited ? applyProfile(profile) : null)
                    await observed.WaitForExitAsync(token);
                if (action.Kind is (LibraryActionKind.Emulator or LibraryActionKind.PlayStation) && observed.ExitCode != 0)
                    throw new InvalidOperationException($"{action.Name} exited with code {observed.ExitCode}. " +
                        (playStation ? "Check Chiaki-ng setup and the console connection." : "Check the emulator's setup and support for this game."));
                library.MarkPlayed(game.Path, watch.Elapsed);
                try
                {
                    bool syncAfter = saveMapping != null && ExoticSaveSync.Available && AppConfig.IsNotFalse(ExoticSaveSync.After);
                    if (syncAfter) await ExoticSaveSync.WaitForSaveWritesAsync(saveMapping!.Local, token);
                    ExoticSaveSync.LeaveGame();
                    saveGameActive = false;
                    if (syncAfter) await ExoticSaveSync.SyncAsync(game.Path, token, snapshotLocal: true);
                }
                catch (Exception ex) when (ex is IOException or InvalidDataException or OperationCanceledException or HttpRequestException or InvalidOperationException or
                    UnauthorizedAccessException or ArgumentException or System.Text.Json.JsonException or System.Xml.XmlException or KeyNotFoundException)
                {
                    if (ex is OperationCanceledException && token.IsCancellationRequested) throw;
                    WinXoticHealth.Failure("Save Sync", ex);
                    if (saveGameActive)
                    {
                        ExoticSaveSync.LeaveGame();
                        saveGameActive = false;
                    }
                    status.Text = "Save Sync · " + ex.Message;
                }
                if (!closing && !IsDisposed)
                {
                    ShowAfterGameplay();
                    Activate();
                    CloseConsolePanel();
                }
            }
            finally { if (playStation && process != null) BackgroundActivity.EndStream(process); }
        }
        catch (OperationCanceledException) when (token.IsCancellationRequested) { }
        catch (Exception ex)
        {
            if (!closing && !IsDisposed)
            {
                if (!Visible) ShowAfterGameplay();
                launching = false;
                ShowConsolePanel("Could not launch the game", ex.Message, Button("Back", CloseConsolePanel, 7));
            }
        }
        finally
        {
            launching = false;
            MediaDependencies.Gameplay = false;
            if (saveGameActive) ExoticSaveSync.LeaveGame();
            if (!closing && !IsDisposed && Visible)
            {
                media.Suspend(false);
                Select(selected, false);
            }
        }
    }

    private void ReadController()
    {
        ushort now = LibraryGamepad.Read();
        int pressed = now & ~previousInput;
        previousInput = now;
        if (ScreenNavigation.HasChildRoute(this)) { heldDirection = 0; return; }
        if (pressed != 0 && ContainsFocus) SetInputHint(true);
        var menu = gameMenu is { Visible: true } ? gameMenu : libraryMenu.Visible ? libraryMenu : null;
        if ((pressed & LibraryGamepad.Back) != 0)
        {
            if (!launching && Enabled && (menu != null || ScreenNavigation.CanHandleBack(this)) && LibraryGamepad.TryBack(now))
            {
                if (menu != null) menu.Close();
                else BackFromLibrary();
            }
            return;
        }
        if (NavigateConsolePanel(now, pressed)) return;
        if (menu != null && Enabled)
        {
            if ((pressed & 0x1000) != 0 && menu.Items.Cast<ToolStripItem>().FirstOrDefault(item => item.Selected) is { } selectedItem)
            {
                menu.Close();
                selectedItem.PerformClick();
            }
            else if ((pressed & 0x0003) != 0)
                menu.GetNextItem(menu.Items.Cast<ToolStripItem>().FirstOrDefault(item => item.Selected),
                    (pressed & 1) != 0 ? ArrowDirection.Up : ArrowDirection.Down)?.Select();
            return;
        }
        if (!ScreenNavigation.CanHandleBack(this)) { heldDirection = 0; return; }
        if ((pressed & 0x0300) != 0 && BrowseConsoleTab((pressed & 0x0100) != 0 ? -1 : 1)) return;
        else if ((pressed & 0x4000) != 0)
        {
            var anchor = fullscreenBrowsing ? browsingMode : mediaButton;
            ScreenNavigation.Menu(this, "Media and metadata", libraryMenu.Items);
        }
        else if ((pressed & 0x0010) != 0)
        {
            if (fullscreenBrowsing) { ToggleBrowsingMode(); platform.Focus(); }
            else if (cards.ContainsFocus) platform.Focus();
            else Select(selected, true);
        }
        else if ((pressed & 0x8000) != 0 && Current is { } game)
            ShowGameMenu(game, visibleGames[selected].Button, Point.Empty);
        else if ((pressed & 0x1000) != 0)
        {
            if (cards.ContainsFocus)
            {
                if (fullscreenBrowsing) OpenGameHub();
                else _ = LaunchSelectedAsync();
            }
            else ControllerNavigation.Activate(ScreenNavigation.FocusedWithin(this));
        }
        else
        {
            int direction = ControllerNavigation.RepeatDirection(now, pressed, ref heldDirection, ref nextRepeat);
            if (direction == 0) return;
            if (fullscreenBrowsing && cinematicProgress != 0)
            {
                RestoreBrowsing(true);
            }
            var focused = ScreenNavigation.FocusedWithin(this);
            if (ControllerNavigation.Adjust(focused, direction)) return;
            if (cards.ContainsFocus && MoveSelection(direction)) return;
            ControllerNavigation.Move(this, focused, direction);
        }
    }

    private int Columns => cards.WrapContents && cards.Controls.Count > 0
        ? Math.Max(1, (cards.ClientSize.Width - cards.Padding.Horizontal) /
            (cards.Controls[0].Width + cards.Controls[0].Margin.Horizontal)) : 1;

    private bool MoveSelection(int direction)
    {
        if (!cards.WrapContents && direction is 1 or 2) return false;
        int target = LibraryScrollSurfaces.Navigate(page, selected, matching.Count, PageSize, Columns, cards.WrapContents, direction);
        if (target < 0) return false;
        if (target == page * PageSize + selected) return direction is 4 or 8;
        if (page == target / PageSize) Select(target % PageSize, true);
        else
        {
            page = target / PageSize;
            Render(target % PageSize, true);
        }
        return true;
    }

    private void BackFromLibrary()
    {
        if (launching || ScreenNavigation.CloseDropdown(this)) return;
        if (consolePrompt.Visible) (consoleBack ?? CloseConsolePanel).Invoke();
        else if (returnToFullscreenBrowsing && !fullscreenBrowsing) ToggleBrowsingMode();
        else Close();
    }

    protected override bool ProcessCmdKey(ref Message msg, Keys keys)
    {
        if (ScreenNavigation.HasChildRoute(this)) return false;
        SetInputHint(false);
        if (keys == Keys.Escape) { BackFromLibrary(); return true; }
        if (consolePrompt.Visible)
        {
            if (launching) return true;

            if (HandleConsoleKey(keys)) return true;
            return base.ProcessCmdKey(ref msg, keys);
        }
        if (keys == Keys.F11) { ToggleBrowsingMode(); return true; }

        if (fullscreenBrowsing && cinematicProgress != 0 && keys is Keys.Tab or Keys.Up or Keys.Down or Keys.Left or Keys.Right)
        {
            RestoreBrowsing(true);
        }
        if (cards.ContainsFocus)
        {
            int direction = keys switch { Keys.Left => 4, Keys.Right => 8, Keys.Up => 1, Keys.Down => 2, _ => 0 };
            if (direction != 0)
            {
                if (!MoveSelection(direction)) ControllerNavigation.Move(this, ScreenNavigation.FocusedWithin(this), direction);
                return true;
            }
            if (keys == Keys.Enter && Current != null)
            {
                if (fullscreenBrowsing) OpenGameHub();
                else _ = LaunchSelectedAsync();
                return true;
            }
        }
        return base.ProcessCmdKey(ref msg, keys);
    }

    private void HideForGameplay()
    {
        var host = !TopLevel ? Parent?.FindForm() : null;
        Hide();
        host?.Hide();
    }

    private void ShowAfterGameplay()
    {
        if (TopLevel) Show(Owner);
        else
        {
            Parent?.FindForm()?.Show();
            Show();
        }
    }
}
