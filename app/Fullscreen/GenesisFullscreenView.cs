using System.Diagnostics;
using GHelper.UI;
using W = System.Windows;
using WC = System.Windows.Controls;
using WCP = System.Windows.Controls.Primitives;
using WM = System.Windows.Media;
using WMI = System.Windows.Media.Imaging;
using WIn = System.Windows.Input;
using WTh = System.Windows.Threading;
using BitmapSource = System.Windows.Media.Imaging.BitmapSource;

namespace GHelper.Library;

// Genesis fullscreen presentation transplanted onto original WinXotic's library,
// artwork cache, launch actions, controller router and trailer pipeline.
internal partial class GenesisFullscreenView : WC.UserControl
{
    private readonly GameLibrary library;
    private readonly LibraryMediaQueue media;
    private readonly Form host;
    private readonly Func<int, IDisposable?> applyProfile;
    private readonly CancellationTokenSource lifetime = new();
    private readonly WTh.DispatcherTimer toastTimer = new() { Interval = TimeSpan.FromSeconds(4) };
    private readonly WTh.DispatcherTimer searchTimer = new() { Interval = TimeSpan.FromMilliseconds(220) };
    private readonly object gameArtGate = new();
    private readonly Dictionary<string, BitmapSource> gameArt = new(StringComparer.OrdinalIgnoreCase);
    private static readonly SemaphoreSlim DecodeSlots = new(2);

    private IReadOnlyList<LibraryGame> filtered = [];
    private int selectedIndex = -1;
    private int viewMode;             // 0 all, 1 recent, 2 favorites
    private string? collectionFilter;
    private string? platformFilter;
    private string categorySignature = "";
    private string search = "";
    private int shelfOrder;           // 0 A-Z, 1 recent, 2 playtime, 3 favorites, 4 clips
    private int shelfStyle;           // 0 side scroll, 1 wheel, 2 compact
    private bool shelfLoops, trailerAuto, trailerMuted, trailerLoop, trailerStopInactive;
    private int trailerVolume;
    private bool started, active, closed, launching, trailersPaused;

    // Static stage elements created in code.
    private WC.Grid? heroStage;
    private WC.Image? scenic;
    private WC.Grid? videoHost;
    private WC.Border? infoPanel;
    private WC.Border? controlsHost;
    private WC.TextBlock? titleText, metaText, descText, stateText, timeText, collectionsLabel;
    private WC.Button? playButton, favoriteButton, previewButton, fullButton, stopButton, pauseButton;
    private WC.Button? muteButton, autoButton, trailersButton, queueButton, artworkButton, optionsButton;
    private WC.Button? exitButton, tabAll, tabRecent, tabFavorites, tabSort, tabLayout;
    private WC.Button? mediaToggleButton, detailsButton, detailsCloseButton;
    private WC.Slider? seekSlider;
    private WC.TextBox? searchBox;
    private WC.DockPanel? shelfHost;
    private WC.ScrollViewer? categoryHost;
    private WC.StackPanel? categoryStack;
    private readonly List<(WC.Button Button, string? Platform, string? Collection)> categoryChips = [];
    private WC.Border? detailsOverlay;
    private WC.TextBlock? detailsText;
    private bool controlsRevealed;
    private int heroGeneration;

    internal GenesisFullscreenView(GameLibrary library, LibraryMediaQueue media, Form host,
        Func<int, IDisposable?> applyProfile)
    {
        this.library = library;
        this.media = media;
        this.host = host;
        this.applyProfile = applyProfile;
        InitializeComponent();
        LoadPrefs();
        BindBrandArt();
        BuildChrome();
        HookTrailerAudioRecovery();
        toastTimer.Tick += (_, _) => { toastTimer.Stop(); Toast.Visibility = W.Visibility.Collapsed; };
        searchTimer.Tick += (_, _) => { searchTimer.Stop(); if (!closed && started) RefreshList(Current?.Path); };
        PreviewKeyDown += OnPreviewKeyDown;
        AddHandler(WIn.Keyboard.GotKeyboardFocusEvent, new WIn.KeyboardFocusChangedEventHandler(OnViewFocusChanged), true);
        Loaded += (_, _) => MotionState();
    }

    internal LibraryGame? Current => selectedIndex >= 0 && selectedIndex < filtered.Count ? filtered[selectedIndex] : null;
    internal bool WantsCosmicLive => false;
    internal bool ReturnToHudOnClose { get; private set; } = true;

    private static WM.Brush ColorOf(string hex) =>
        new WM.SolidColorBrush((WM.Color)WM.ColorConverter.ConvertFromString(hex)!);

    private static WM.Brush CropArt(BitmapSource art, int x, int y, int w, int h)
    {
        var brush = new WM.ImageBrush(art)
        {
            ViewboxUnits = WM.BrushMappingMode.Absolute,
            Viewbox = new W.Rect(x * art.Width / 1672d, y * art.Height / 941d, w * art.Width / 1672d, h * art.Height / 941d),
            Stretch = WM.Stretch.Fill
        };
        brush.Freeze();
        return brush;
    }

    private static readonly Lazy<Task<BitmapSource?>> BrandSource = new(() => Task.Run<BitmapSource?>(() =>
    {
        try
        {
            var art = new WMI.BitmapImage();
            art.BeginInit();
            art.CacheOption = WMI.BitmapCacheOption.OnLoad;
            art.UriSource = new Uri("pack://application:,,,/WinXoticGenesis;component/Fullscreen/Assets/Command.png", UriKind.Absolute);
            art.SourceRect = new W.Int32Rect(0, 0, 294, 941);
            art.EndInit();
            art.Freeze();
            return art;
        }
        catch (Exception ex)
        {
            Logger.WriteLine("Genesis fullscreen artwork: " + ex.GetType().Name);
            return null;
        }
    }));

    internal static void PrepareBrandArt() => _ = BrandSource.Value;

    private async void BindBrandArt()
    {
        try
        {
            var art = await BrandSource.Value;
            if (art == null || closed) return;
            BrandArt.Background = CropArt(art, 0, 0, 294, 204);
            BrandScene.Background = CropArt(art, 0, 722, 294, 219);
        }
        catch (Exception ex) { Logger.WriteLine("Genesis artwork binding: " + ex.GetType().Name); }
    }
    private void LoadPrefs()
    {
        shelfStyle = Math.Clamp(AppConfig.Get("genesis_shelf_style", 0), 0, 2);
        shelfOrder = Math.Clamp(AppConfig.Get("genesis_shelf_order", 0), 0, 4);
        shelfLoops = AppConfig.IsNotFalse("genesis_shelf_loops");
        trailerAuto = AppConfig.IsNotFalse("genesis_trailer_autoplay");
        trailerMuted = AppConfig.Is("cosmic_trailer_mute");
        trailerVolume = Math.Clamp(AppConfig.Get("cosmic_trailer_volume", 20), 0, 100);
        trailerLoop = AppConfig.IsNotFalse("cosmic_trailer_loop");
        trailerStopInactive = AppConfig.IsNotFalse("cosmic_trailer_stop_inactive");
    }

    private static WC.Button ActionButton(string label, Action onClick)
    {
        var button = new WC.Button { Content = label };
        System.Windows.Automation.AutomationProperties.SetName(button, label);
        button.Click += (_, _) => onClick();
        return button;
    }

    private WC.Button NavButton(string label, string icon, Action onClick, Action<WC.TextBlock>? capture = null)
    {
        var button = new WC.Button
        {
            Height = 46, HorizontalContentAlignment = W.HorizontalAlignment.Left,
            HorizontalAlignment = W.HorizontalAlignment.Stretch, Padding = new W.Thickness(4)
        };
        System.Windows.Automation.AutomationProperties.SetName(button, label);
        var panel = new WC.StackPanel { Orientation = WC.Orientation.Horizontal };
        var glyph = new WC.TextBlock
        {
            Text = icon, FontSize = 30, Foreground = ColorOf("#92F3FF"),
            FontFamily = new WM.FontFamily("Segoe MDL2 Assets"),
            Margin = new W.Thickness(12, 0, 16, 0), VerticalAlignment = W.VerticalAlignment.Center
        };
        var text = new WC.TextBlock
        {
            Text = label, FontSize = 21, Foreground = ColorOf("#F5F9FF"),
            VerticalAlignment = W.VerticalAlignment.Center, TextTrimming = W.TextTrimming.CharacterEllipsis
        };
        panel.Children.Add(glyph);
        panel.Children.Add(text);
        button.Content = panel;
        capture?.Invoke(text);
        button.Click += (_, _) => onClick();
        LiveButton(button);
        return button;
    }

    private WC.Button IntelligenceNavButton()
    {
        var button = new WC.Button
        {
            Height = 62, HorizontalContentAlignment = W.HorizontalAlignment.Left,
            HorizontalAlignment = W.HorizontalAlignment.Stretch, Padding = new W.Thickness(4),
        };
        System.Windows.Automation.AutomationProperties.SetName(button, "Axiom Intelligence");
        var panel = new WC.StackPanel { Orientation = WC.Orientation.Horizontal };
        var core = new GHelper.Intelligence.AtomicCoreControl
        {
            Width = 46, Height = 46, IsHitTestVisible = false, Focusable = false,
            Margin = new W.Thickness(8, 0, 10, 0), VerticalAlignment = W.VerticalAlignment.Center
        };
        var text = new WC.TextBlock
        {
            Text = "Axiom", FontSize = 21, Foreground = ColorOf("#F5F9FF"),
            VerticalAlignment = W.VerticalAlignment.Center, TextTrimming = W.TextTrimming.CharacterEllipsis
        };
        panel.Children.Add(core);
        panel.Children.Add(text);
        button.Content = panel;
        button.Click += (_, _) => OpenIntelligencePanel();
        LiveButton(button);
        return button;
    }

    private static WC.TextBlock Label(string text, double size = 22, string color = "#F5F9FF") =>
        new()
        {
            Text = text, FontSize = size, Foreground = ColorOf(color),
            VerticalAlignment = W.VerticalAlignment.Center, TextTrimming = W.TextTrimming.CharacterEllipsis
        };

    private ClimateLayer? dashboardClimate;
    private void BuildChrome()
    {
        var climate = new ClimateLayer { Width = 1672, Height = 941 };
        dashboardClimate = climate;
        Stage.Children.Add(climate);
        WC.Panel.SetZIndex(climate, 2);
        WC.Panel.SetZIndex(Rail, 4);
        BuildRail();
        BuildTabs();
        BuildBody();
        AttachTrailerContextMenu();
        UpdateHints();
        UpdateReadings();
    }

    private void BuildRail()
    {
        Rail.Children.Clear();
        Rail.Children.Add(IntelligenceNavButton());
        Rail.Children.Add(NavButton("Atmosphere Hub", "\uE753", () => AtmosphereHub.Open(host)));
        Rail.Children.Add(NavButton("Library", "\uE8F1", () => SetView(0)));
        Rail.Children.Add(NavButton("Recent", "\uE81C", () => SetView(1)));
        Rail.Children.Add(NavButton("Favorites", "\uE734", () => SetView(2)));
        collectionsButton = NavButton("Collections", "\uE8B7", CycleCollection, t => collectionsLabel = t);
        Rail.Children.Add(collectionsButton);
        Rail.Children.Add(NavButton("Trailer actions", "\uE768", () => OpenTrailerActionsPanel()));
        Rail.Children.Add(NavButton("Trailer queue", "\uE8FD", ShowQueue));
        Rail.Children.Add(NavButton("Trailer settings", "\uE713", OpenTrailerSettings));
        Rail.Children.Add(NavButton("Import games", "\uE710", OpenImportDialog));
        Rail.Children.Add(NavButton("Return to HUD", "\uE72B", RequestExit));
        var searchLabel = Label("Search library", 15, "#A9CCEA");
        searchLabel.Margin = new W.Thickness(10, 10, 0, 4);
        Rail.Children.Add(searchLabel);
        searchBox = new WC.TextBox
        {
            Height = 38, FontSize = 17, Margin = new W.Thickness(8, 0, 8, 0), MaxLength = 80
        };
        System.Windows.Automation.AutomationProperties.SetName(searchBox, "Search library");
        System.Windows.Automation.AutomationProperties.SetHelpText(searchBox, "Search title, description, genre or developer");
        searchBox.TextChanged += (_, _) =>
        {
            search = searchBox.Text ?? "";
            if (!started || closed) return;
            searchTimer.Stop();
            searchTimer.Start();
        };
        Rail.Children.Add(searchBox);
    }

    private void BuildTabs()
    {
        Tabs.Children.Clear();
        tabAll = TabButton("Library", () => SetView(0));
        tabRecent = TabButton("Recent", () => SetView(1));
        tabFavorites = TabButton("Favorites", () => SetView(2));
        tabSort = TabButton("Sort", CycleSort);
        tabLayout = TabButton("Layout", () => CycleShelfStyle(1));
        Tabs.Children.Add(tabAll);
        Tabs.Children.Add(tabRecent);
        Tabs.Children.Add(tabFavorites);
        Tabs.Children.Add(tabSort);
        Tabs.Children.Add(tabLayout);
    }

    private WC.Button TabButton(string label, Action click)
    {
        var button = ActionButton(label, click);
        button.FontSize = 19;
        button.Height = 46;
        button.MinHeight = 40;
        button.Margin = new W.Thickness(4, 5, 4, 5);
        button.Padding = new W.Thickness(8, 3, 8, 3);
        button.HorizontalAlignment = W.HorizontalAlignment.Stretch;
        LiveButton(button);
        return button;
    }

    private void BuildBody()
    {
        var root = new WC.Grid();
        root.RowDefinitions.Add(new WC.RowDefinition { Height = new W.GridLength(1, W.GridUnitType.Star) });
        root.RowDefinitions.Add(new WC.RowDefinition { Height = new W.GridLength(1, W.GridUnitType.Auto) });

        // Cinema stage with the video/artwork, glass details and playback controls.
        heroStage = new WC.Grid { ClipToBounds = true, Background = WM.Brushes.Transparent, Margin = new W.Thickness(0, 0, 0, 6) };
        heroStage.SizeChanged += (_, _) => FitActiveVideo();
        WC.Grid.SetRow(heroStage, 0);
        root.Children.Add(heroStage);

        scenic = new WC.Image
        {
            Stretch = WM.Stretch.UniformToFill, Opacity = .34,
            IsHitTestVisible = false
        };
        heroStage.Children.Add(scenic);

        var wash = new WC.Border
        {
            IsHitTestVisible = false,
            Background = new WM.LinearGradientBrush
            {
                StartPoint = new W.Point(0, 0), EndPoint = new W.Point(1, 1),
                GradientStops =
                {
                    new WM.GradientStop((WM.Color)WM.ColorConverter.ConvertFromString("#870081AC")!, 0),
                    new WM.GradientStop((WM.Color)WM.ColorConverter.ConvertFromString("#C1030C25")!, .41),
                    new WM.GradientStop((WM.Color)WM.ColorConverter.ConvertFromString("#B40C123C")!, .68),
                    new WM.GradientStop((WM.Color)WM.ColorConverter.ConvertFromString("#935434BF")!, 1)
                }
            }
        };
        heroStage.Children.Add(wash);

        videoHost = new WC.Grid { ClipToBounds = true, IsHitTestVisible = false };
        heroStage.Children.Add(videoHost);

        heroStage.Children.Add(new WC.Border
        {
            BorderThickness = new W.Thickness(1.5), BorderBrush = (WM.Brush)FindResource("Edge"),
            CornerRadius = new W.CornerRadius(12), IsHitTestVisible = false
        });

        infoPanel = new WC.Border
        {
            Background = ColorOf("#B0061028"), BorderBrush = (WM.Brush)FindResource("Edge"),
            BorderThickness = new W.Thickness(1), CornerRadius = new W.CornerRadius(14),
            Padding = new W.Thickness(12, 8, 12, 10), Margin = new W.Thickness(18),
            HorizontalAlignment = W.HorizontalAlignment.Left, VerticalAlignment = W.VerticalAlignment.Bottom,
            Width = 400, MaxHeight = 164
        };
        var info = new WC.StackPanel();
        titleText = Label("", 24, "#F8FBFF");
        titleText.FontWeight = W.FontWeights.SemiBold;
        titleText.TextTrimming = W.TextTrimming.CharacterEllipsis;
        metaText = Label("", 13, "#A9CCEA");
        descText = new WC.TextBlock
        {
            FontSize = 13, Foreground = ColorOf("#E3F2FF"), TextWrapping = W.TextWrapping.Wrap,
            TextTrimming = W.TextTrimming.CharacterEllipsis, MaxHeight = 34, Margin = new W.Thickness(0, 3, 0, 3)
        };
        stateText = Label("", 12, "#7DF7FF");
        detailsButton = ActionButton("Details", ShowDetails);
        detailsButton.FontSize = 13;
        detailsButton.MinHeight = 24;
        detailsButton.Padding = new W.Thickness(8, 1, 8, 1);
        detailsButton.Margin = new W.Thickness(0, 3, 0, 0);
        detailsButton.HorizontalAlignment = W.HorizontalAlignment.Left;
        System.Windows.Automation.AutomationProperties.SetHelpText(detailsButton, "Show complete game information");
        LiveButton(detailsButton);
        info.Children.Add(titleText);
        info.Children.Add(metaText);
        info.Children.Add(descText);
        info.Children.Add(stateText);
        info.Children.Add(detailsButton);
        infoPanel.Child = info;
        heroStage.Children.Add(infoPanel);

        controlsHost = new WC.Border
        {
            Background = ColorOf("#C4061028"), BorderBrush = (WM.Brush)FindResource("Edge"),
            BorderThickness = new W.Thickness(1), CornerRadius = new W.CornerRadius(16),
            Padding = new W.Thickness(10, 8, 10, 10), Margin = new W.Thickness(20),
            VerticalAlignment = W.VerticalAlignment.Bottom, HorizontalAlignment = W.HorizontalAlignment.Stretch,
            Visibility = W.Visibility.Collapsed
        };
        var controls = new WC.StackPanel();
        var seekRow = new WC.DockPanel { Margin = new W.Thickness(2, 0, 2, 4) };
        seekSlider = new WC.Slider
        {
            Width = 520, Minimum = 0, Maximum = 1, IsMoveToPointEnabled = true,
            VerticalAlignment = W.VerticalAlignment.Center
        };
        System.Windows.Automation.AutomationProperties.SetName(seekSlider, "Seek trailer");
        seekSlider.ValueChanged += (_, _) =>
        {
            if (seekSlider.Tag == null && movie?.NaturalDuration.HasTimeSpan == true)
                movie.Position = TimeSpan.FromSeconds(seekSlider.Value);
        };
        WC.DockPanel.SetDock(seekSlider, WC.Dock.Left);
        seekRow.Children.Add(seekSlider);
        timeText = Label("00:00", 16, "#CEEEFF");
        timeText.Margin = new W.Thickness(12, 0, 12, 0);
        WC.DockPanel.SetDock(timeText, WC.Dock.Left);
        seekRow.Children.Add(timeText);
        var seekHint = Label("Seek", 14, "#8FB4D9");
        WC.DockPanel.SetDock(seekHint, WC.Dock.Right);
        seekRow.Children.Add(seekHint);
        controls.Children.Add(seekRow);

        var buttons = new WC.WrapPanel();
        playButton = SmallButton("Play", () => _ = LaunchSelectedAsync());
        favoriteButton = SmallButton("☆ Favorite", ToggleFavorite);
        previewButton = SmallButton("Preview", PlayPreview);
        fullButton = SmallButton("Full trailer", PlayFull);
        stopButton = SmallButton("Stop", StopManual);
        pauseButton = SmallButton("Pause / play", TogglePausePlay);
        muteButton = SmallButton("Mute", ToggleMute);
        autoButton = SmallButton("Autoplay on", ToggleAutoplay);
        trailersButton = SmallButton("Trailers", OpenTrailerSettings);
        queueButton = SmallButton("Queue", ShowQueue);
        artworkButton = SmallButton("Artwork", EditArtwork);
        optionsButton = SmallButton("Options", OpenGameOptions);
        buttons.Children.Add(playButton);
        buttons.Children.Add(favoriteButton);
        buttons.Children.Add(previewButton);
        buttons.Children.Add(fullButton);
        buttons.Children.Add(stopButton);
        buttons.Children.Add(pauseButton);
        buttons.Children.Add(muteButton);
        buttons.Children.Add(autoButton);
        buttons.Children.Add(trailersButton);
        buttons.Children.Add(queueButton);
        buttons.Children.Add(artworkButton);
        buttons.Children.Add(optionsButton);
        buttons.Children.Add(SmallButton("Hide controls", () => SetMediaControls(false)));
        controls.Children.Add(buttons);
        controlsHost.Child = controls;
        heroStage.Children.Add(controlsHost);

        exitButton = ActionButton("\uE73F", RequestExit);
        exitButton.FontFamily = new WM.FontFamily("Segoe MDL2 Assets");
        exitButton.FontSize = 20;
        exitButton.Width = 48;
        exitButton.Height = 44;
        exitButton.MinHeight = 40;
        exitButton.Padding = new W.Thickness(0);
        exitButton.HorizontalAlignment = W.HorizontalAlignment.Right;
        exitButton.VerticalAlignment = W.VerticalAlignment.Top;
        exitButton.Margin = new W.Thickness(16);
        exitButton.Opacity = .85;
        System.Windows.Automation.AutomationProperties.SetHelpText(exitButton, "Return to HUD (Esc / B)");
        System.Windows.Automation.AutomationProperties.SetName(exitButton, "Return to HUD");
        LiveButton(exitButton);
        heroStage.Children.Add(exitButton);

        mediaToggleButton = ActionButton("\uE8B2", ToggleMediaControls);
        mediaToggleButton.FontFamily = new WM.FontFamily("Segoe MDL2 Assets");
        mediaToggleButton.FontSize = 20;
        mediaToggleButton.Width = 48;
        mediaToggleButton.Height = 44;
        mediaToggleButton.MinHeight = 40;
        mediaToggleButton.Padding = new W.Thickness(0);
        mediaToggleButton.HorizontalAlignment = W.HorizontalAlignment.Right;
        mediaToggleButton.VerticalAlignment = W.VerticalAlignment.Top;
        mediaToggleButton.Margin = new W.Thickness(16, 68, 16, 0);
        mediaToggleButton.Opacity = .85;
        System.Windows.Automation.AutomationProperties.SetHelpText(mediaToggleButton, "Show media controls");
        System.Windows.Automation.AutomationProperties.SetName(mediaToggleButton, "Media controls");
        LiveButton(mediaToggleButton);
        heroStage.Children.Add(mediaToggleButton);

        detailsOverlay = new WC.Border
        {
            Visibility = W.Visibility.Collapsed,
            Background = ColorOf("#F0061028"), BorderBrush = (WM.Brush)FindResource("Edge"),
            BorderThickness = new W.Thickness(1), CornerRadius = new W.CornerRadius(16),
            Margin = new W.Thickness(28), Padding = new W.Thickness(20), IsHitTestVisible = true
        };
        var detailsLayout = new WC.DockPanel { LastChildFill = true };
        var detailsHeader = new WC.DockPanel { Margin = new W.Thickness(0, 0, 0, 8) };
        var detailsTitle = Label("Game information", 24, "#F8FBFF");
        detailsTitle.FontWeight = W.FontWeights.SemiBold;
        detailsCloseButton = SmallButton("Close", HideDetails);
        detailsCloseButton.HorizontalAlignment = W.HorizontalAlignment.Right;
        detailsCloseButton.Padding = new W.Thickness(14, 3, 14, 3);
        WC.DockPanel.SetDock(detailsCloseButton, WC.Dock.Right);
        detailsHeader.Children.Add(detailsCloseButton);
        detailsHeader.Children.Add(detailsTitle);
        WC.DockPanel.SetDock(detailsHeader, WC.Dock.Top);
        detailsText = new WC.TextBlock
        {
            FontSize = 16, Foreground = ColorOf("#E3F2FF"), TextWrapping = W.TextWrapping.Wrap
        };
        var detailsScroll = new WC.ScrollViewer
        {
            VerticalScrollBarVisibility = WC.ScrollBarVisibility.Hidden,
            HorizontalScrollBarVisibility = WC.ScrollBarVisibility.Disabled,
            PanningMode = WC.PanningMode.VerticalOnly, Content = detailsText
        };
        detailsLayout.Children.Add(detailsHeader);
        detailsLayout.Children.Add(detailsScroll);
        detailsOverlay.Child = detailsLayout;
        WC.Panel.SetZIndex(detailsOverlay, 25);
        heroStage.Children.Add(detailsOverlay);

        // Genesis shelf strip with locally decoded preview covers.
        var shelfBorder = new WC.Border
        {
            Height = 222, CornerRadius = new W.CornerRadius(14),
            BorderBrush = (WM.Brush)FindResource("Edge"), BorderThickness = new W.Thickness(1),
            Padding = new W.Thickness(8, 6, 8, 10),
            Background = new WM.LinearGradientBrush
            {
                StartPoint = new W.Point(0, 0), EndPoint = new W.Point(1, 0),
                GradientStops =
                {
                    new WM.GradientStop((WM.Color)WM.ColorConverter.ConvertFromString("#0C2544")!, 0),
                    new WM.GradientStop((WM.Color)WM.ColorConverter.ConvertFromString("#150E33")!, 1)
                }
            }
        };
        var shelfLayout = new WC.DockPanel { LastChildFill = true };
        categoryHost = new WC.ScrollViewer
        {
            Height = 42, HorizontalScrollBarVisibility = WC.ScrollBarVisibility.Hidden,
            VerticalScrollBarVisibility = WC.ScrollBarVisibility.Disabled,
            PanningMode = WC.PanningMode.HorizontalOnly, PanningDeceleration = .001,
            Focusable = false, Margin = new W.Thickness(2, 0, 2, 2)
        };
        categoryStack = new WC.StackPanel
        {
            Orientation = WC.Orientation.Horizontal, VerticalAlignment = W.VerticalAlignment.Center
        };
        categoryHost.Content = categoryStack;
        categoryHost.PreviewMouseWheel += (_, e) =>
        {
            categoryHost.ScrollToHorizontalOffset(Math.Clamp(categoryHost.HorizontalOffset - Math.Sign(e.Delta) * 170, 0,
                Math.Max(0, categoryHost.ScrollableWidth)));
            e.Handled = true;
        };
        WC.DockPanel.SetDock(categoryHost, WC.Dock.Top);
        shelfLayout.Children.Add(categoryHost);
        shelfHost = new WC.DockPanel { LastChildFill = true };
        shelfLayout.Children.Add(shelfHost);
        shelfBorder.Child = shelfLayout;
        WC.Grid.SetRow(shelfBorder, 1);
        root.Children.Add(shelfBorder);

        Body.Content = root;
    }

    private WC.Button SmallButton(string label, Action click)
    {
        var button = ActionButton(label, click);
        button.FontSize = 17;
        button.Padding = new W.Thickness(10, 6, 10, 6);
        button.MinHeight = 36;
        button.Margin = new W.Thickness(4);
        LiveButton(button);
        return button;
    }

    internal void Start(string? initialPath, bool launchInitial)
    {
        if (started || closed) return;
        started = true;
        // Show the Genesis stage first; build the game list and first cover row on the
        // next dispatcher turn so opening fullscreen never blocks the first frame.
        _ = Dispatcher.InvokeAsync(() => InitializeContent(initialPath, launchInitial), WTh.DispatcherPriority.Loaded);
    }

    private void InitializeContent(string? initialPath, bool launchInitial)
    {
        if (closed) return;
        long contentStarted = Environment.TickCount64;
        try
        {
            RefreshList(initialPath);
            Logger.WriteLine($"Transition Library content ready in {Environment.TickCount64 - contentStarted} ms ({filtered.Count} games)");
            FocusFirst();
            if (launchInitial && initialPath != null && Current?.Path.Equals(initialPath, StringComparison.OrdinalIgnoreCase) == true)
            {
                _ = Dispatcher.InvokeAsync(async () =>
                {
                    await Task.Delay(240);
                    if (!closed) await LaunchSelectedAsync();
                });
            }
        }
        catch (Exception ex)
        {
            Logger.Capture("Genesis fullscreen initialization", ex);
            if (stateText != null) stateText.Text = "The game library could not be fully loaded.";
        }
    }

    internal void SetActive(bool value)
    {
        if (closed) return;
        active = value;
        dashboardClimate?.Suspend(!value);
        if (!value)
        {
            if (trailerStopInactive && movie != null)
            {
                var game = movieGame;
                var clip = currentClip;
                bool resume = !trailerPaused && !trailersPaused && !launching && game != null && clip.Path != null;
                TimeSpan position = movie.Position;
                StopMovie(false);
                if (resume) inactiveClip = (game!, clip, position);
            }
            StopShelf();
        }
        else
        {
            MotionState();
            StartShelf();
            var saved = inactiveClip;
            inactiveClip = null;
            if (movie == null && !trailersPaused && !launching)
            {
                if (saved is { } prior && Current?.Path == prior.Game.Path &&
                    prior.Clip.Path != null && OfflineTrailer.Available(prior.Clip.Path))
                {
                    PlayClip(prior.Game, prior.Clip, true);
                    pendingTrailerSeek = prior.Position;
                }
                else ScheduleAutoTrailer();
            }
        }
    }

    internal void SuppressHudReturn() => ReturnToHudOnClose = false;

    private void SetView(int mode)
    {
        viewMode = mode;
        if (mode == 0) { collectionFilter = null; platformFilter = null; }
        RefreshList(Current?.Path);
    }

    private void RefreshList(string? preferPath)
    {
        if (closed) return;
        string? keep = preferPath ?? Current?.Path;
        var games = library.Games();
        var states = library.States();
        var list = new List<LibraryGame>();
        string query = search.Trim();
        foreach (var game in games)
        {
            var state = states.TryGetValue(game.Path, out var item) ? item : new LibraryGameState();
            if (viewMode == 1 && state.LastPlayed == null) continue;
            if (viewMode == 2 && !state.Favorite) continue;
            if (platformFilter != null && !string.Equals(string.IsNullOrWhiteSpace(state.Platform) ? "Windows" : state.Platform,
                platformFilter, StringComparison.OrdinalIgnoreCase)) continue;
            if (collectionFilter != null && !(state.Collections?.Contains(collectionFilter, StringComparer.OrdinalIgnoreCase) ?? false)) continue;
            if (query.Length > 0 && !Matches(game, state, query)) continue;
            list.Add(game);
        }
        filtered = SortGames(list, states);
        int index = keep == null ? -1 : IndexOfPath(keep);
        if (index < 0 && keep != null && selectedIndex >= 0 && filtered.Count > 0)
        {
            // Keep the same relative position when the current title is filtered out.
            index = Math.Min(selectedIndex, filtered.Count - 1);
        }
        if (index < 0 && filtered.Count > 0) index = 0;
        if (filtered.Count == 0) index = -1;
        selectedIndex = index;
        bool restoreCarouselFocus = !panelOpen && focusRegion == FocusRegion.Carousel &&
            (WIn.Keyboard.FocusedElement is null || WIn.Keyboard.FocusedElement is WC.Button { Tag: "ShelfItem" });
        UpdateTabs();
        UpdateCategoryRow();
        UpdateCollectionsLabel();
        BuildShelf();
        ShowSelection(true);
        if (restoreCarouselFocus) FocusCarouselCenter();
    }

    private int IndexOfPath(string path)
    {
        for (int i = 0; i < filtered.Count; i++)
            if (filtered[i].Path.Equals(path, StringComparison.OrdinalIgnoreCase)) return i;
        return -1;
    }

    private IReadOnlyList<LibraryGame> SortGames(List<LibraryGame> games, IReadOnlyDictionary<string, LibraryGameState> states)
    {
        LibraryGameState State(LibraryGame game) => states.TryGetValue(game.Path, out var state) ? state : new LibraryGameState();
        IEnumerable<LibraryGame> ordered = shelfOrder switch
        {
            1 => games.OrderByDescending(g => State(g).LastPlayed ?? DateTimeOffset.MinValue)
                      .ThenBy(g => g.Name, StringComparer.CurrentCultureIgnoreCase),
            2 => games.OrderByDescending(g => State(g).PlayedSeconds)
                      .ThenBy(g => g.Name, StringComparer.CurrentCultureIgnoreCase),
            3 => games.OrderByDescending(g => State(g).Favorite)
                      .ThenBy(g => g.Name, StringComparer.CurrentCultureIgnoreCase),
            4 => games.OrderByDescending(g => OfflineTrailer.Available(State(g).Metadata?.LocalMicroVideo))
                      .ThenBy(g => g.Name, StringComparer.CurrentCultureIgnoreCase),
            _ => games.OrderBy(g => g.Name, StringComparer.CurrentCultureIgnoreCase)
        };
        return ordered.ToArray();
    }

    private static bool Matches(LibraryGame game, LibraryGameState state, string query)
    {
        bool Hit(string? value) => !string.IsNullOrWhiteSpace(value) && value.Contains(query, StringComparison.OrdinalIgnoreCase);
        return Hit(game.Name) || Hit(state.Metadata?.Description) || Hit(state.Metadata?.Genres) ||
            Hit(state.Metadata?.Developers) || Hit(state.Metadata?.Publishers) || Hit(state.Metadata?.Platforms) ||
            (state.Collections?.Any(c => c.Contains(query, StringComparison.OrdinalIgnoreCase)) ?? false);
    }

    private void MoveSelection(int delta)
    {
        if (filtered.Count == 0) return;
        int next = (selectedIndex + delta + filtered.Count) % filtered.Count;
        SelectIndex(next);
    }

    private void SelectIndex(int index)
    {
        if (filtered.Count == 0) return;
        int next = Math.Clamp(index, 0, filtered.Count - 1);
        if (next == selectedIndex) return;
        selectedIndex = next;
        UpdateShelfSelection();
        ShowSelection(true);
        if (focusRegion == FocusRegion.Carousel || WIn.Keyboard.FocusedElement is null ||
            WIn.Keyboard.FocusedElement is WC.Button { Tag: "ShelfItem" })
            FocusCarouselCenter();
    }

    private void ShowSelection(bool autoplay)
    {
        if (closed) return;
        HideDetails();
        autoTicket++;
        var game = Current;
        if (game == null)
        {
            StopMovie(false);
            ClearHero();
            bool empty = library.Games().Count == 0;
            titleText!.Text = empty ? "Your library is empty" : "No games match this view";
            metaText!.Text = "";
            descText!.Text = empty
                ? "Use Add game on the left to import a trusted local executable. The existing importer and media queue stay unchanged."
                : "Change the filter, collection or search text to see games.";
            stateText!.Text = "";
            playButton!.IsEnabled = favoriteButton!.IsEnabled = previewButton!.IsEnabled = fullButton!.IsEnabled = artworkButton!.IsEnabled = optionsButton!.IsEnabled = false;
            UpdateMovieButtons();
            UpdateReadings();
            UpdateHints();
            return;
        }
        var state = library.Get(game.Path);
        int generation = ++heroGeneration;
        StopMovie(false);
        ClearHero();
        titleText!.Text = game.Name;
        metaText!.Text = DescribeMeta(game, state);
        descText!.Text = DescribeDescription(state);
        stateText!.Text = TrailerStateText(game, state);
        playButton!.IsEnabled = !launching && LibraryLauncher.Actions(game).Count > 0;
        favoriteButton!.IsEnabled = !launching;
        favoriteButton.Content = state.Favorite ? "★ Unfavorite" : "☆ Favorite";
        previewButton!.IsEnabled = fullButton!.IsEnabled = artworkButton!.IsEnabled = optionsButton!.IsEnabled = !launching;
        ShowSceneArt(game, generation);
        ShowPoster(game, generation);
        UpdateMovieButtons();
        UpdateReadings();
        UpdateHints();
        if (autoplay) ScheduleAutoTrailer();
        StartShelf();
    }

    private void ClearHero()
    {
        videoHost!.Children.Clear();
    }

    private static string DescribeMeta(LibraryGame game, LibraryGameState state)
    {
        var meta = state.Metadata;
        var parts = new List<string>();
        if (!string.IsNullOrWhiteSpace(state.Platform)) parts.Add(state.Platform);
        if (!string.IsNullOrWhiteSpace(meta?.Genres)) parts.Add(meta!.Genres);
        if (!string.IsNullOrWhiteSpace(meta?.Released)) parts.Add(meta!.Released);
        if (!string.IsNullOrWhiteSpace(meta?.Developers)) parts.Add(meta!.Developers);
        if (!string.IsNullOrWhiteSpace(meta?.Publishers)) parts.Add(meta!.Publishers);
        if (state.LastPlayed != null) parts.Add("Last played " + state.LastPlayed.Value.ToLocalTime().ToString("g"));
        if (state.PlayedSeconds > 0) parts.Add("Playtime " + TimeSpan.FromSeconds(state.PlayedSeconds).ToString(@"d\.hh\:mm\:ss"));
        if (parts.Count == 0) parts.Add(game.SteamIdentity is int id ? "Steam App " + id : "Local library");
        return string.Join("  •  ", parts);
    }

    private static string DescribeDescription(LibraryGameState state)
    {
        var meta = state.Metadata;
        if (!string.IsNullOrWhiteSpace(meta?.Description)) return meta!.Description.Trim();
        if (state.Collections is { Length: > 0 }) return "Collections: " + string.Join(", ", state.Collections);
        return "No cached description yet. Use Options or the existing media queue to fill metadata.";
    }

    private string TrailerStateText(LibraryGame game, LibraryGameState state)
    {
        var meta = state.Metadata;
        bool full = OfflineTrailer.Available(meta?.LocalVideo);
        bool micro = OfflineTrailer.Available(meta?.LocalMicroVideo);
        string source = full && micro ? "Full trailer and micro preview ready" :
            full ? "Full trailer ready" : micro ? "Micro preview ready" : "No local trailer yet";
        if (!full && !micro && !string.IsNullOrWhiteSpace(meta?.Trailer)) source += " (online link saved)";
        if (!full && !micro) source += " — use Trailers to fetch one";
        return source;
    }

    private void Notify(string message)
    {
        if (closed) return;
        mediaStatus = message;
        ToastText.Text = message;
        Toast.Visibility = W.Visibility.Visible;
        WC.Panel.SetZIndex(Toast, 60);
        toastTimer.Stop();
        toastTimer.Start();
        UpdateReadings();
    }

    private string mediaStatus = "Ready";
    private int autoTicket;

    internal void ShowMediaStatus(string message) => Notify(message);

    private void UpdateReadings()
    {
        var game = Current;
        string filter = viewMode switch { 1 => "Recent", 2 => "Favorites", _ => "Library" };
        if (collectionFilter != null) filter += " / " + collectionFilter;
        string title = game != null ? "   •   " + game.Name : "";
        Readings.Text = $"{filter}   •   {filtered.Count} / {library.Games().Count} games{title}   •   {mediaStatus}";
    }

    private void UpdateHints()
    {
        Hints.Text = "A  Select      B  Return to HUD      Left / Right  Browse games      X  Mute      Y  Favorite      LB / RB  Shelf layout      Menu  Play / Pause      Esc  Exit fullscreen";
    }

    private string SortLabel => shelfOrder switch { 1 => "Recent", 2 => "Playtime", 3 => "Favorites first", 4 => "Clips first", _ => "A–Z" };
    private string LayoutLabel => shelfStyle switch { 1 => "Wheel", 2 => "Compact", _ => "Side" };

    private void UpdateTabs()
    {
        void Mark(WC.Button? button, bool on)
        {
            if (button == null) return;
            button.Background = on ? (WM.Brush)FindResource("Lit") : WM.Brushes.Transparent;
            button.BorderBrush = on ? WM.Brushes.Cyan : WM.Brushes.Transparent;
            button.BorderThickness = new W.Thickness(on ? 2 : 1);
        }
        Mark(tabAll, viewMode == 0 && collectionFilter == null);
        Mark(tabRecent, viewMode == 1);
        Mark(tabFavorites, viewMode == 2);
        if (tabSort != null) tabSort.Content = "Sort: " + SortLabel;
        if (tabLayout != null) tabLayout.Content = "Layout: " + LayoutLabel;
        if (autoButton != null) autoButton.Content = trailerAuto ? "Autoplay on" : "Autoplay off";
        if (muteButton != null) muteButton.Content = trailerMuted ? "Muted" : "Mute";
    }

    private void UpdateCollectionsLabel()
    {
        if (collectionsLabel != null) collectionsLabel.Text = collectionFilter == null ? "Collections" : "Collection: " + collectionFilter;
    }

    private IEnumerable<string> CollectionNames()
    {
        var states = library.States();
        return library.Games().Select(g => states.TryGetValue(g.Path, out var state) ? state.Collections ?? [] : [])
            .SelectMany(x => x).Where(x => !string.IsNullOrWhiteSpace(x))
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .OrderBy(x => x, StringComparer.CurrentCultureIgnoreCase);
    }

    private void CycleCollection()
    {
        var names = CollectionNames().ToList();
        if (names.Count == 0)
        {
            Notify("No collections yet. Use Options on a game to assign collections.");
            return;
        }
        platformFilter = null;
        if (collectionFilter == null) collectionFilter = names[0];
        else
        {
            int index = names.FindIndex(x => x.Equals(collectionFilter, StringComparison.OrdinalIgnoreCase));
            collectionFilter = index >= 0 && index + 1 < names.Count ? names[index + 1] : null;
        }
        viewMode = 0;
        RefreshList(Current?.Path);
        Notify(collectionFilter == null ? "Showing all collections" : "Collection: " + collectionFilter);
    }

    private void SelectCategory(string? platform, string? collection)
    {
        if (closed) return;
        platformFilter = platform;
        collectionFilter = collection;
        viewMode = 0;
        HideDetails();
        RefreshList(Current?.Path);
        string label = platform ?? collection;
        UpdateCollectionsLabel();
        if (label != null) Notify("Showing " + label);
    }

    private void UpdateCategoryRow()
    {
        if (categoryStack == null) return;
        var states = library.States();
        var platforms = library.Games()
            .Select(game => states.TryGetValue(game.Path, out var state) && !string.IsNullOrWhiteSpace(state.Platform)
                ? state.Platform : "Windows")
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .OrderBy(name => name, StringComparer.CurrentCultureIgnoreCase).ToArray();
        var collections = CollectionNames().ToArray();
        string signature = string.Join("\u001e", platforms) + "\u001f" + string.Join("\u001e", collections);
        if (signature != categorySignature)
        {
            categorySignature = signature;
            categoryStack.Children.Clear();
            categoryChips.Clear();
            AddCategoryChip("All", null, null, "All categories");
            foreach (string platform in platforms)
                AddCategoryChip(platform, platform, null, "Platform: " + platform);
            foreach (string collection in collections)
                AddCategoryChip(collection, null, collection, "Collection: " + collection);
        }
        UpdateCategoryChipState();
    }

    private void AddCategoryChip(string label, string? platform, string? collection, string accessible)
    {
        if (categoryStack == null) return;
        var chip = ActionButton(label, () => SelectCategory(platform, collection));
        chip.Tag = "CategoryChip";
        chip.FontSize = 14;
        chip.Height = 32;
        chip.MinHeight = 30;
        chip.Padding = new W.Thickness(12, 3, 12, 3);
        chip.Margin = new W.Thickness(3, 2, 3, 2);
        chip.VerticalAlignment = W.VerticalAlignment.Center;
        System.Windows.Automation.AutomationProperties.SetHelpText(chip, accessible);
        System.Windows.Automation.AutomationProperties.SetName(chip, accessible);
        LiveButton(chip);
        categoryChips.Add((chip, platform, collection));
        categoryStack.Children.Add(chip);
    }

    private void UpdateCategoryChipState()
    {
        foreach (var (button, platform, collection) in categoryChips)
        {
            bool active = platform == null && collection == null
                ? platformFilter == null && collectionFilter == null
                : platform != null
                    ? platformFilter != null && platformFilter.Equals(platform, StringComparison.OrdinalIgnoreCase)
                    : collectionFilter != null && collectionFilter.Equals(collection, StringComparison.OrdinalIgnoreCase);
            button.Background = active ? (WM.Brush)FindResource("Lit") : (WM.Brush)FindResource("Glass");
            button.BorderBrush = active ? WM.Brushes.Cyan : (WM.Brush)FindResource("Edge");
            button.BorderThickness = new W.Thickness(active ? 2 : 1);
        }
    }

    private void FocusActiveCategoryChip()
    {
        var active = categoryChips.FirstOrDefault(item =>
            item.Platform != null && platformFilter != null && platformFilter.Equals(item.Platform, StringComparison.OrdinalIgnoreCase) ||
            item.Collection != null && collectionFilter != null && collectionFilter.Equals(item.Collection, StringComparison.OrdinalIgnoreCase));
        WC.Button? target = active.Button ?? categoryChips.FirstOrDefault().Button;
        if (target == null) return;
        target.Focus();
        EnsureCategoryChipVisible(target);
    }

    private void MoveCategoryFocus(int delta)
    {
        if (categoryChips.Count == 0) return;
        int index = categoryChips.FindIndex(item => item.Button == WIn.Keyboard.FocusedElement);
        if (index < 0) index = 0;
        int next = (index + delta + categoryChips.Count) % categoryChips.Count;
        var target = categoryChips[next].Button;
        target.Focus();
        EnsureCategoryChipVisible(target);
    }

    private void EnsureCategoryChipVisible(WC.Button target)
    {
        if (categoryHost == null || categoryStack == null) return;
        try
        {
            categoryHost.UpdateLayout();
            double width = target.ActualWidth;
            if (width <= 0) width = target.DesiredSize.Width;
            var origin = target.TransformToAncestor(categoryStack).Transform(new W.Point(0, 0));
            double left = origin.X, right = left + width;
            double viewLeft = categoryHost.HorizontalOffset;
            double viewWidth = categoryHost.ViewportWidth > 0 ? categoryHost.ViewportWidth : categoryHost.ActualWidth;
            if (viewWidth <= 0) return;
            double offset = viewLeft;
            if (left < viewLeft) offset = left;
            else if (right > viewLeft + viewWidth) offset = right - viewWidth;
            categoryHost.ScrollToHorizontalOffset(Math.Clamp(offset, 0, Math.Max(0, categoryHost.ScrollableWidth)));
        }
        catch (InvalidOperationException) { }
    }

    private void ShowDetails()
    {
        if (closed || Current is not { } game || detailsOverlay == null || detailsText == null) return;
        var state = library.Get(game.Path);
        var meta = state.Metadata;
        var lines = new List<string>
        {
            game.Name,
            DescribeMeta(game, state),
            "Platform: " + (string.IsNullOrWhiteSpace(state.Platform) ? "Windows" : state.Platform)
        };
        if (state.Collections is { Length: > 0 }) lines.Add("Collections: " + string.Join(", ", state.Collections));
        if (!string.IsNullOrWhiteSpace(meta?.Description)) { lines.Add(""); lines.Add(meta!.Description.Trim()); }
        lines.Add("");
        lines.Add(TrailerStateText(game, state));
        detailsText.Text = string.Join(Environment.NewLine, lines);
        detailsOverlay.Visibility = W.Visibility.Visible;
        detailsCloseButton?.Focus();
    }

    private void HideDetails()
    {
        if (detailsOverlay != null) detailsOverlay.Visibility = W.Visibility.Collapsed;
    }

    private void ToggleMediaControls() => SetMediaControls(!controlsRevealed);

    private void SetMediaControls(bool show)
    {
        controlsRevealed = show;
        if (controlsHost != null) controlsHost.Visibility = show ? W.Visibility.Visible : W.Visibility.Collapsed;
        if (mediaToggleButton != null)
        {
            mediaToggleButton.Opacity = show ? 1 : .85;
            System.Windows.Automation.AutomationProperties.SetHelpText(mediaToggleButton, show ? "Hide media controls" : "Show media controls");
        }
    }

    private void CycleSort()
    {
        shelfOrder = (shelfOrder + 1) % 5;
        AppConfig.Set("genesis_shelf_order", shelfOrder);
        RefreshList(Current?.Path);
        Notify("Shelf sort: " + SortLabel);
    }

    private void CycleShelfStyle(int delta)
    {
        shelfStyle = (shelfStyle + delta + 3) % 3;
        AppConfig.Set("genesis_shelf_style", shelfStyle);
        UpdateTabs();
        BuildShelf();
        StartShelf();
        Notify("Shelf layout: " + LayoutLabel);
    }

    private void ToggleAutoplay()
    {
        trailerAuto = !trailerAuto;
        AppConfig.Set("genesis_trailer_autoplay", trailerAuto ? 1 : 0);
        UpdateTabs();
        if (trailerAuto && !trailersPaused) ScheduleAutoTrailer();
        else if (!trailerAuto) StopMovie(false);
        Notify(trailerAuto ? "Trailer autoplay on" : "Trailer autoplay off");
    }

    private void RequestExit()
    {
        if (closed || launching) return;
        if (host.IsDisposed) { return; }
        host.Close();
    }

    internal void Shutdown()
    {
        if (closed) return;
        closed = true;
        autoTicket++;
        lifetime.Cancel();
        try { toastTimer.Stop(); searchTimer.Stop(); } catch { }
        UnhookTrailerAudioRecovery();
        StopShelf();
        StopMomentum();
        StopMovie(false);
        lock (gameArtGate) gameArt.Clear();
        try { videoHost?.Children.Clear(); Sky.Children.Clear(); } catch { }
        UnbindOwnerEvents();
    }

    // ---------- Artwork (original WinXotic artwork cache) ----------

    private async void LoadGameArt(WC.Image view, LibraryGame game, int width, CosmicArtwork.Kind kind, int generation = -1)
    {
        if (closed) return;
        string key = game.Path + "|" + kind + "|" + width;
        BitmapSource? cached;
        lock (gameArtGate) gameArt.TryGetValue(key, out cached);
        if (cached != null)
        {
            if (generation < 0 || generation == heroGeneration) view.Source = cached;
            return;
        }
        var source = await DecodeArtAsync(game, kind, width).ConfigureAwait(false);
        if (source == null || closed) return;
        if (generation >= 0 && generation != heroGeneration) return;
        if (width <= 512 && source.PixelWidth * (long)source.PixelHeight < 3_000_000)
        {
            lock (gameArtGate)
            {
                while (gameArt.Count >= 40) gameArt.Remove(gameArt.Keys.First());
                while (gameArt.Count > 0 &&
                    gameArt.Values.Sum(i => i.PixelWidth * (long)i.PixelHeight) + source.PixelWidth * (long)source.PixelHeight > 3_000_000)
                    gameArt.Remove(gameArt.Keys.First());
                gameArt[key] = source;
            }
        }
        await Dispatcher.InvokeAsync(() =>
        {
            if (!closed && (generation < 0 || generation == heroGeneration)) view.Source = source;
        });
    }

    private void InvalidateArt(string path)
    {
        lock (gameArtGate)
        {
            foreach (var key in gameArt.Keys.Where(k => k.StartsWith(path + "|", StringComparison.OrdinalIgnoreCase)).ToArray())
                gameArt.Remove(key);
        }
    }

    private static async Task<BitmapSource?> DecodeArtAsync(LibraryGame game, CosmicArtwork.Kind kind, int width)
    {
        await DecodeSlots.WaitAsync().ConfigureAwait(false);
        try
        {
            string? path = null;
            string candidate = CosmicArtwork.Slots(game.Path, kind);
            if (File.Exists(candidate)) path = candidate;
            else if (kind == CosmicArtwork.Kind.Banner)
            {
                candidate = CosmicArtwork.Slots(game.Path, CosmicArtwork.Kind.Cover);
                if (File.Exists(candidate)) path = candidate;
            }
            else if (kind == CosmicArtwork.Kind.Cover)
            {
                candidate = CosmicArtwork.Slots(game.Path, CosmicArtwork.Kind.Banner);
                if (File.Exists(candidate)) path = candidate;
            }
            if (path != null)
            {
                return await Task.Run(() =>
                {
                    using var fs = File.OpenRead(path);
                    var bmp = new WMI.BitmapImage();
                    bmp.BeginInit();
                    bmp.CacheOption = WMI.BitmapCacheOption.OnLoad;
                    bmp.DecodePixelWidth = width;
                    bmp.StreamSource = fs;
                    bmp.EndInit();
                    bmp.Freeze();
                    return (BitmapSource?)bmp;
                }).ConfigureAwait(false);
            }
            if (kind == CosmicArtwork.Kind.Cover)
            {
                using var image = await CosmicArtwork.ReadCachedAsync(game.Path, kind, CancellationToken.None).ConfigureAwait(false);
                if (image == null) return null;
                using var ms = new MemoryStream();
                image.Save(ms, System.Drawing.Imaging.ImageFormat.Png);
                ms.Position = 0;
                return await Task.Run(() =>
                {
                    var bmp = new WMI.BitmapImage();
                    bmp.BeginInit();
                    bmp.CacheOption = WMI.BitmapCacheOption.OnLoad;
                    bmp.DecodePixelWidth = width;
                    bmp.StreamSource = ms;
                    bmp.EndInit();
                    bmp.Freeze();
                    return (BitmapSource?)bmp;
                }).ConfigureAwait(false);
            }
            return null;
        }
        catch (Exception ex) when (ex is IOException or ArgumentException or UnauthorizedAccessException or NotSupportedException or System.Runtime.InteropServices.ExternalException)
        {
            return null;
        }
        finally { DecodeSlots.Release(); }
    }

    internal void RefreshMedia(string path)
    {
        if (closed || !started) return;
        InvalidateArt(path);
        var current = Current;
        if (current != null && current.Path.Equals(path, StringComparison.OrdinalIgnoreCase))
        {
            StopMovie(false);
            int generation = ++heroGeneration;
            var state = library.Get(path);
            stateText!.Text = TrailerStateText(current, state);
            metaText!.Text = DescribeMeta(current, state);
            descText!.Text = DescribeDescription(state);
            favoriteButton!.Content = state.Favorite ? "★ Unfavorite" : "☆ Favorite";
            ShowSceneArt(current, generation);
            ShowPoster(current, generation);
            ScheduleAutoTrailer();
            StartShelf();
            UpdateReadings();
            return;
        }
        // Refresh cover art on the visible shelf cards for that title.
        foreach (var source in shelfSources.ToArray())
        {
            if (source.Game.Path.Equals(path, StringComparison.OrdinalIgnoreCase))
                LoadGameArt(source.Cover, source.Game, 480, CosmicArtwork.Kind.Cover);
        }
        ScheduleShelfSync(120);
    }

    internal void QueueHudGame(string path)
    {
        if (closed) return;
        var game = library.Games().FirstOrDefault(g => g.Path.Equals(path, StringComparison.OrdinalIgnoreCase));
        if (game == null) return;
        media.Enqueue([game], AppConfig.IsNotFalse("cosmic_metadata_auto"), AppConfig.IsNotFalse("cosmic_trailer_auto_download"));
        RefreshList(game.Path);
    }

    internal void ApplyLiveAppearance()
    {
        // The Genesis stage owns its motion and glass layers. No WinForms live surface is needed.
    }
}
