using System.Diagnostics;
using System.Text;
using GHelper.Mode;
using GHelper.UI;
using W = System.Windows;
using WC = System.Windows.Controls;
using WCP = System.Windows.Controls.Primitives;
using WM = System.Windows.Media;
using WIn = System.Windows.Input;
using WTh = System.Windows.Threading;

namespace GHelper.Library;

// Native Genesis overlay panels. Every action started inside Genesis stays inside the futuristic
// interface; no WinForms dialog or legacy side HUD is opened from here.
internal partial class GenesisFullscreenView
{
    private WC.Border? panelOverlay;
    private WC.Border? intelligenceOverlay;
    private WC.Border? panelFrame;
    private WC.StackPanel? panelHeader;
    private WC.StackPanel? panelBody;
    private WC.TextBlock? panelTitle;
    private WC.TextBlock? panelSubtitle;
    private WC.TextBlock? panelStatus;
    private WC.Button? panelBack;
    private Action? panelEscape;
    private bool panelOpen;
    private string? pendingTrailerPlay;
    private bool savingMicroTrailer;
    private CancellationTokenSource? migration;
    private WC.ContextMenu? trailerContextMenu;
    private bool contextMenuOpen;
    private bool bulkTrailerImportRunning;
    internal bool ContextMenuOpen => contextMenuOpen;

    private bool PanelOpen => panelOpen;
    private sealed record PanelItem(string Label, string Hint, Action Run);

    private void EnsurePanel()
    {
        if (panelOverlay != null || Stage == null) return;
        var overlay = new WC.Border
        {
            Width = 1672, Height = 941, Background = ColorOf("#D2030713"), Visibility = W.Visibility.Collapsed
        };
        WC.Canvas.SetLeft(overlay, 0);
        WC.Canvas.SetTop(overlay, 0);
        var frame = new WC.Border
        {
            Width = 1280, Height = 762, HorizontalAlignment = W.HorizontalAlignment.Center,
            VerticalAlignment = W.VerticalAlignment.Center, Background = ColorOf("#F70A1428"),
            BorderBrush = ColorOf("#7CC8F7"), BorderThickness = new W.Thickness(1.6),
            CornerRadius = new W.CornerRadius(20), Padding = new W.Thickness(28, 22, 28, 18)
        };
        frame.Effect = new System.Windows.Media.Effects.DropShadowEffect
        {
            BlurRadius = 44, ShadowDepth = 0, Opacity = .5, Color = WM.Color.FromRgb(56, 214, 255)
        };
        var dock = new WC.DockPanel { LastChildFill = true };
        var title = new WC.TextBlock
        {
            FontSize = 34, FontWeight = W.FontWeights.SemiBold, Foreground = ColorOf("#F3FAFF"),
            TextWrapping = W.TextWrapping.Wrap
        };
        var subtitle = new WC.TextBlock
        {
            FontSize = 17, Foreground = ColorOf("#A9CCEA"), TextWrapping = W.TextWrapping.Wrap,
            Margin = new W.Thickness(0, 4, 0, 0)
        };
        var header = new WC.StackPanel { Margin = new W.Thickness(0, 0, 0, 14) };
        header.Children.Add(title);
        header.Children.Add(subtitle);
        WC.DockPanel.SetDock(header, WC.Dock.Top);
        dock.Children.Add(header);
        var footer = new WC.DockPanel { Margin = new W.Thickness(0, 14, 0, 0) };
        var back = SmallButton("Back", () =>
        {
            var action = panelEscape;
            if (action != null) action();
            else CloseAndResume();
        });
        back.MinWidth = 118;
        back.Margin = new W.Thickness(0, 0, 14, 0);
        WC.DockPanel.SetDock(back, WC.Dock.Left);
        footer.Children.Add(back);
        var status = new WC.TextBlock
        {
            FontSize = 16, Foreground = ColorOf("#86D9FF"), VerticalAlignment = W.VerticalAlignment.Center,
            TextTrimming = W.TextTrimming.CharacterEllipsis
        };
        footer.Children.Add(status);
        WC.DockPanel.SetDock(footer, WC.Dock.Bottom);
        dock.Children.Add(footer);
        var body = new WC.StackPanel { Margin = new W.Thickness(0, 2, 0, 0) };
        var scroll = new WC.ScrollViewer
        {
            VerticalScrollBarVisibility = WC.ScrollBarVisibility.Auto,
            HorizontalScrollBarVisibility = WC.ScrollBarVisibility.Disabled,
            Content = body, Focusable = false
        };
        dock.Children.Add(scroll);
        frame.Child = dock;
        overlay.Child = frame;
        Stage.Children.Add(overlay);
        WC.Panel.SetZIndex(overlay, 120);
        panelOverlay = overlay;
        panelFrame = frame;
        panelHeader = header;
        panelBody = body;
        panelTitle = title;
        panelSubtitle = subtitle;
        panelStatus = status;
        panelBack = back;
    }

    private void OpenNativePanel(string title, string subtitle, Action<WC.StackPanel> build, string status = "",
        Action? onBack = null)
    {
        if (closed || Stage == null) return;
        EnsurePanel();
        if (panelOverlay == null || panelBody == null) return;
        panelTitle!.Text = title;
        panelSubtitle!.Text = subtitle;
        panelStatus!.Text = status;
        panelBody.Children.Clear();
        panelEscape = onBack;
        build(panelBody);
        panelOverlay.Visibility = W.Visibility.Visible;
        panelOpen = true;
        _ = Dispatcher.InvokeAsync(() =>
        {
            if (closed || !panelOpen) return;
            var first = FirstFocusable(panelBody);
            if (first != null) first.Focus();
            else panelBack?.Focus();
        }, WTh.DispatcherPriority.Input);
    }

    private static W.UIElement? FirstFocusable(W.DependencyObject root)
    {
        if (root is WC.Button { IsEnabled: true, Visibility: W.Visibility.Visible, IsTabStop: true } button) return button;
        if (root is WC.TextBox { IsEnabled: true, Visibility: W.Visibility.Visible } box) return box;
        int count = WM.VisualTreeHelper.GetChildrenCount(root);
        for (int i = 0; i < count; i++)
            if (FirstFocusable(WM.VisualTreeHelper.GetChild(root, i)) is { } found) return found;
        return null;
    }

    internal void OpenIntelligencePanel()
    {
        if (closed || Stage == null) return;
        if (intelligenceOverlay != null) { intelligenceOverlay.Visibility = W.Visibility.Visible; return; }
        try
        {
            var panel = new GHelper.Intelligence.IntelligencePanel(false);
            var overlay = new WC.Border { Width = 1672, Height = 941, Background = ColorOf("#F7080D19"), Child = panel };
            WC.Canvas.SetLeft(overlay, 0); WC.Canvas.SetTop(overlay, 0);
            Stage.Children.Add(overlay); WC.Panel.SetZIndex(overlay, 130);
            intelligenceOverlay = overlay;
            panel.CloseRequested += () =>
            {
                if (intelligenceOverlay == overlay) { Stage.Children.Remove(overlay); intelligenceOverlay = null; }
                _ = Dispatcher.InvokeAsync(() => { if (!closed) FocusFirst(); }, WTh.DispatcherPriority.Input);
            };
            _ = Dispatcher.InvokeAsync(() => panel.Focus(), WTh.DispatcherPriority.Input);
        }
        catch (Exception ex)
        {
            Logger.Capture("Axiom Intelligence overlay failed", ex);
            ShowInfoPanel("Axiom Intelligence", "Axiom Intelligence could not open. WinXotic controls are still available. Details were written to diagnostics.");
        }
    }

    internal void CloseIntelligencePanel()
    {
        if (intelligenceOverlay == null) return;
        var overlay = intelligenceOverlay;
        intelligenceOverlay = null;
        Stage?.Children.Remove(overlay);
        _ = Dispatcher.InvokeAsync(() => { if (!closed) FocusFirst(); }, WTh.DispatcherPriority.Input);
    }

    internal void OpenTrailerActionsFromHost() => OpenTrailerActionsPanel();

    private void CloseNativePanel()
    {
        if (panelOverlay != null) panelOverlay.Visibility = W.Visibility.Collapsed;
        panelOpen = false;
        panelEscape = null;
        if (panelStatus != null) panelStatus.Text = "";
        panelBody?.Children.Clear();
    }

    private void CloseAndResume()
    {
        var play = pendingTrailerPlay;
        pendingTrailerPlay = null;
        CloseNativePanel();
        if (closed) return;
        if (play != null && Current?.Path == play)
        {
            _ = Dispatcher.InvokeAsync(() =>
            {
                if (!closed && !panelOpen && Current?.Path == play) PlayFull();
            }, WTh.DispatcherPriority.Background);
            return;
        }
        _ = Dispatcher.InvokeAsync(() =>
        {
            if (closed || panelOpen) return;
            if (shelfCenter != null)
            {
                focusRegion = FocusRegion.Carousel;
                shelfCenter.Focus();
                shelfCenter.BringIntoView();
            }
            else playButton?.Focus();
        }, WTh.DispatcherPriority.Input);
    }

    private void DismissPanel()
    {
        if (!panelOpen) return;
        if (panelEscape != null) panelEscape();
        else CloseAndResume();
    }

    private void UpdatePanelStatus(string message)
    {
        if (panelOpen && panelStatus != null) panelStatus.Text = message ?? "";
    }

    private WC.TextBlock PanelText(string text, double size = 18, string color = "#E3F2FF", bool wrap = true) =>
        new()
        {
            Text = text, FontSize = size, Foreground = ColorOf(color), TextWrapping = wrap ? W.TextWrapping.Wrap : W.TextWrapping.NoWrap,
            Margin = new W.Thickness(0, 4, 0, 6), LineHeight = size * 1.35
        };

    private WC.Button PanelButton(string label, string hint, Action run, bool enabled = true)
    {
        var text = new WC.TextBlock
        {
            Text = label, FontSize = 19, FontWeight = W.FontWeights.SemiBold, Foreground = ColorOf("#F3FAFF"),
            TextWrapping = W.TextWrapping.Wrap
        };
        W.UIElement content = text;
        if (!string.IsNullOrWhiteSpace(hint))
        {
            var stack = new WC.StackPanel();
            stack.Children.Add(text);
            stack.Children.Add(new WC.TextBlock
            {
                Text = hint, FontSize = 14, Foreground = ColorOf("#A9CCEA"), TextWrapping = W.TextWrapping.Wrap,
                Margin = new W.Thickness(0, 2, 0, 0)
            });
            content = stack;
        }
        var button = new WC.Button
        {
            Content = content, HorizontalAlignment = W.HorizontalAlignment.Stretch,
            HorizontalContentAlignment = W.HorizontalAlignment.Left, VerticalContentAlignment = W.VerticalAlignment.Center,
            Background = ColorOf("#12233F"), Foreground = ColorOf("#F3FAFF"), BorderBrush = ColorOf("#3E77A8"),
            BorderThickness = new W.Thickness(1), Padding = new W.Thickness(16, 9, 16, 9),
            Margin = new W.Thickness(0, 4, 0, 4), MinHeight = 48, FontSize = 19, Cursor = WIn.Cursors.Hand,
            IsEnabled = enabled, Focusable = true, IsTabStop = true
        };
        System.Windows.Automation.AutomationProperties.SetName(button, label);
        if (!string.IsNullOrWhiteSpace(hint))
            System.Windows.Automation.AutomationProperties.SetHelpText(button, hint);
        button.Click += (_, _) => run();
        LiveButton(button);
        return button;
    }

    private WC.TextBox PanelTextBox(string initial = "", bool multiline = false, double height = 0)
    {
        var box = new WC.TextBox
        {
            Text = initial ?? "", FontSize = 18, Foreground = ColorOf("#F3FAFF"), Background = ColorOf("#0B1830"),
            BorderBrush = ColorOf("#3E77A8"), BorderThickness = new W.Thickness(1), CaretBrush = ColorOf("#86D9FF"),
            Padding = new W.Thickness(8, 5, 8, 5), MinHeight = 38, AcceptsReturn = multiline,
            TextWrapping = multiline ? W.TextWrapping.Wrap : W.TextWrapping.NoWrap
        };
        if (multiline) { box.MinHeight = height > 0 ? height : 120; box.VerticalScrollBarVisibility = WC.ScrollBarVisibility.Auto; }
        return box;
    }

    private void AddPanelRow(WC.StackPanel body, string label, W.UIElement control)
    {
        body.Children.Add(new WC.TextBlock
        {
            Text = label, FontSize = 15, Foreground = ColorOf("#A9CCEA"), Margin = new W.Thickness(0, 8, 0, 3)
        });
        body.Children.Add(control);
    }

    private void AddPanelGroup(WC.StackPanel body, string label)
    {
        body.Children.Add(new WC.TextBlock
        {
            Text = label, FontSize = 15, FontWeight = W.FontWeights.SemiBold, Foreground = ColorOf("#86D9FF"),
            Margin = new W.Thickness(0, 14, 0, 4)
        });
    }

    private void NativeMenu(string title, string subtitle, IEnumerable<PanelItem> items, string status = "",
        Action? onBack = null)
    {
        OpenNativePanel(title, subtitle, body =>
        {
            foreach (var item in items)
            {
                var entry = item;
                body.Children.Add(PanelButton(entry.Label, entry.Hint, () =>
                {
                    CloseNativePanel();
                    entry.Run();
                }));
            }
        }, status, onBack);
    }

    private Task<string?> ChooseAsync(string title, string subtitle, string message, params string[] options)
    {
        var completion = new TaskCompletionSource<string?>(TaskCreationOptions.RunContinuationsAsynchronously);
        void Finish(string? value)
        {
            if (completion.Task.IsCompleted) return;
            completion.TrySetResult(value);
            CloseNativePanel();
        }
        OpenNativePanel(title, subtitle, body =>
        {
            body.Children.Add(PanelText(message));
            var row = new WC.WrapPanel { Margin = new W.Thickness(0, 14, 0, 0) };
            foreach (string option in options)
            {
                string choice = option;
                var button = SmallButton(choice, () => Finish(choice));
                button.MinWidth = 160;
                button.Margin = new W.Thickness(0, 0, 10, 8);
                row.Children.Add(button);
            }
            body.Children.Add(row);
        }, "", () => Finish(null));
        return completion.Task;
    }

    private async Task<bool> ConfirmAsync(string title, string message, string yesLabel = "Continue", string noLabel = "Cancel") =>
        await ChooseAsync(title, "Confirm this action", message, yesLabel, noLabel) != null;

    private void ShowInfoPanel(string title, string message) =>
        OpenNativePanel(title, "WinXotic Genesis", body =>
        {
            body.Children.Add(PanelText(message));
            body.Children.Add(PanelButton("Close", "", CloseAndResume));
        });

    private void ShowProgressPanel(string title, string subtitle, string initial, CancellationTokenSource cts, params W.UIElement[] extra)
    {
        OpenNativePanel(title, subtitle, body =>
        {
            foreach (var element in extra) body.Children.Add(element);
            body.Children.Add(PanelButton("Cancel", "Stop this operation without closing the library", () =>
            {
                cts.Cancel();
                CloseNativePanel();
            }));
        }, initial, () => { cts.Cancel(); CloseNativePanel(); });
    }

    // ---------- Context menu ----------

    internal WC.ContextMenu CreateTrailerContextMenu()
    {
        var menu = new WC.ContextMenu
        {
            Background = ColorOf("#0B1730"), BorderBrush = ColorOf("#66C8F7"), BorderThickness = new W.Thickness(1),
            Foreground = ColorOf("#F3FAFF"), Padding = new W.Thickness(4)
        };
        WC.MenuItem Item(string header, Action run, bool needsGame = true)
        {
            var item = new WC.MenuItem
            {
                Header = header, Foreground = ColorOf("#F3FAFF"), Background = ColorOf("#0B1730"), FontSize = 16,
                Padding = new W.Thickness(10, 7, 10, 7)
            };
            item.Click += (_, _) =>
            {
                if (needsGame && Current is not { }) return;
                CloseNativePanel();
                run();
            };
            menu.Items.Add(item);
            return item;
        }
        Item("Import YouTube Trailer", () => { if (Current is { } g) _ = RunYouTubeTrailerAsync(g, false); });
        Item("Import Steam Trailer", () => { if (Current is { } g) _ = RunTrailerImportAsync(g, "steam", false); });
        Item("Import Local Trailer", () => { if (Current is { } g) _ = RunLocalTrailerAsync(g, false); });
        Item("Find Trailer Automatically", () => { if (Current is { } g) _ = RunTrailerImportAsync(g, "auto", false); });
        menu.Items.Add(new WC.Separator { Background = ColorOf("#3E77A8") });
        Item("Bulk Import Missing YouTube Trailers", () => _ = RunBulkMissingTrailersAsync("youtube"), needsGame: false);
        Item("Bulk Import Missing Steam Trailers", () => _ = RunBulkMissingTrailersAsync("steam"), needsGame: false);
        menu.Items.Add(new WC.Separator { Background = ColorOf("#3E77A8") });
        Item("Preview Trailer", PlayPreview);
        Item("Replace Trailer…", () => { if (Current is { } g) OpenReplacePanel(g); });
        Item("Remove Trailer…", () => { if (Current is { } g) _ = RemoveTrailerAsync(g); });
        menu.Items.Add(new WC.Separator { Background = ColorOf("#3E77A8") });
        Item("Trailer Settings…", OpenTrailerSettings);
        Item("Game Options…", OpenGameOptions);
        menu.Opened += (_, _) =>
        {
            contextMenuOpen = true;
            Logger.WriteLine("Fullscreen context menu opened");
        };
        menu.Closed += (_, _) =>
        {
            contextMenuOpen = false;
            Logger.WriteLine("Fullscreen context menu closed");
            RestoreFocusAfterContextMenu();
        };
        return menu;
    }

    private WC.ContextMenu EnsureTrailerContextMenu() => trailerContextMenu ??= CreateTrailerContextMenu();

    private void AttachTrailerContextMenu()
    {
        if (heroStage != null) heroStage.ContextMenu = EnsureTrailerContextMenu();
    }

    private void RestoreFocusAfterContextMenu()
    {
        _ = Dispatcher.InvokeAsync(() =>
        {
            if (closed || panelOpen || contextMenuOpen || IsKeyboardFocusWithin) return;
            FocusFirst();
        }, WTh.DispatcherPriority.Input);
    }

    internal void CloseContextMenu()
    {
        if (trailerContextMenu?.IsOpen == true) trailerContextMenu.IsOpen = false;
    }

    // Controller input while the context menu is open belongs to the menu: directions move
    // between items, A activates and B closes. It must never reach the carousel behind it.
    internal void HandleContextMenuGamepad(int pressed)
    {
        if (!contextMenuOpen || trailerContextMenu == null || pressed == 0) return;
        var items = trailerContextMenu.Items.OfType<WC.MenuItem>()
            .Where(item => item.IsEnabled && item.Visibility == W.Visibility.Visible).ToList();
        if (items.Count == 0) return;
        if ((pressed & 0x1000) != 0)
        {
            var target = WIn.Keyboard.FocusedElement as WC.MenuItem;
            if (target == null || !items.Contains(target)) target = items[0];
            ActivateContextMenuItem(target);
            return;
        }
        int step = (pressed & 1) != 0 ? -1 : (pressed & 2) != 0 ? 1 : 0;
        if (step == 0) return;
        int current = items.IndexOf(WIn.Keyboard.FocusedElement as WC.MenuItem ?? items[0]);
        if (current < 0) current = 0;
        int next = (current + step + items.Count) % items.Count;
        items[next].Focus();
        WIn.Keyboard.Focus(items[next]);
    }

    private void ActivateContextMenuItem(WC.MenuItem item)
    {
        if (trailerContextMenu?.IsOpen == true) trailerContextMenu.IsOpen = false;
        item.RaiseEvent(new W.RoutedEventArgs(WC.MenuItem.ClickEvent));
    }

    // ---------- Trailer management ----------

    private void OpenTrailerActionsPanel(LibraryGame? game = null)
    {
        if (closed || launching) return;
        game ??= Current;
        if (game == null) return;
        var target = game;
        var entries = new PanelItem[]
        {
            new("Import YouTube Trailer", "Find the best official trailer, download it and attach it automatically", () => _ = RunYouTubeTrailerAsync(target, false)),
            new("Import Steam Trailer", "Resolve the Steam App ID and download the official trailer", () => _ = RunTrailerImportAsync(target, "steam", false)),
            new("Import Local Trailer", "Choose a video file you already own and attach it", () => _ = RunLocalTrailerAsync(target, false)),
            new("Find Trailer Automatically", "Try Steam first, then YouTube; no URLs or IDs needed", () => _ = RunTrailerImportAsync(target, "auto", false)),
            new("Preview Trailer", "Play the stored micro or full trailer now", PlayPreview),
            new("Replace Trailer", "Replace the current trailer from YouTube, Steam, a local file or automatically", () => OpenReplacePanel(target)),
            new("Remove Trailer", "Remove local trailer and link associations; cached files are kept", () => _ = RemoveTrailerAsync(target))
        };
        NativeMenu("Trailer actions · " + game.Name, "One click: select a source, WinXotic does the rest.", entries);
    }

    private void OpenReplacePanel(LibraryGame game)
    {
        var entries = new PanelItem[]
        {
            new("Replace with YouTube trailer", "Search, download and attach automatically", () => _ = RunYouTubeTrailerAsync(game, true)),
            new("Replace with Steam trailer", "Resolve and download the official Steam trailer", () => _ = RunTrailerImportAsync(game, "steam", true)),
            new("Replace with local video", "Choose a local video file", () => _ = RunLocalTrailerAsync(game, true)),
            new("Replace automatically", "Try Steam, then YouTube", () => _ = RunTrailerImportAsync(game, "auto", true)),
            new("Back", "", () => OpenTrailerActionsPanel(game))
        };
        NativeMenu("Replace trailer · " + game.Name, "The previous trailer is kept for undo when possible.", entries,
            onBack: () => OpenTrailerActionsPanel(game));
    }

    private async Task<bool> ConfirmReplaceIfNeededAsync(LibraryGame game, bool replace, string sourceName)
    {
        if (replace) return true;
        var meta = library.Get(game.Path).Metadata;
        if (!OfflineTrailer.Available(meta?.LocalVideo)) return true;
        return await ConfirmAsync("Replace existing trailer?",
            game.Name + " already has a local trailer. Replace it with the " + sourceName + " result? The previous trailer is kept for undo.",
            "Replace trailer", "Keep existing");
    }

    private async Task RunTrailerImportAsync(LibraryGame game, string mode, bool replace)
    {
        if (closed || launching) return;
        if (mode == "youtube") { await RunYouTubeTrailerAsync(game, replace); return; }
        if (mode == "auto") { await RunAutoTrailerAsync(game, replace); return; }
        if (!await ConfirmReplaceIfNeededAsync(game, replace, "Steam")) return;
        using var cts = CancellationTokenSource.CreateLinkedTokenSource(lifetime.Token);
        var progress = new Progress<string>(UpdatePanelStatus);
        ShowProgressPanel("Import Steam trailer", "Finding and downloading the official Steam trailer for " + game.Name,
            "Preparing trailer tools…", cts,
            PanelText("WinXotic resolves the Steam App ID, tries modern HLS/DASH/MP4 delivery, validates the video and builds a micro trailer. You can keep watching the library."));
        TrailerImportResult result;
        try
        {
            result = await TrailerImporter.ImportSteamAsync(library, game, replace, progress, cts.Token);
        }
        catch (OperationCanceledException) { result = new(TrailerImportOutcome.Canceled, "Steam trailer import canceled."); }
        catch (Exception ex) { result = new(TrailerImportOutcome.Failed, "Steam trailer import failed: " + ex.Message); }
        if (closed) return;
        if (result.Outcome == TrailerImportOutcome.NoSteamRelease || result.Outcome == TrailerImportOutcome.NoMatch)
        {
            bool tryYoutube = await ConfirmAsync("No Steam trailer found",
                result.Message + "\n\nTry importing a YouTube trailer automatically instead?", "Import YouTube trailer", "Close");
            if (closed) return;
            if (tryYoutube) { await RunYouTubeTrailerAsync(game, replace); return; }
        }
        AfterImportResult(game, result);
    }

    private async Task RunAutoTrailerAsync(LibraryGame game, bool replace)
    {
        if (closed || launching) return;
        using var cts = CancellationTokenSource.CreateLinkedTokenSource(lifetime.Token);
        var progress = new Progress<string>(UpdatePanelStatus);
        ShowProgressPanel("Find trailer automatically", "Trying Steam first, then YouTube, for " + game.Name,
            "Preparing trailer tools…", cts,
            PanelText("No URLs or IDs are needed. WinXotic prefers an official Steam trailer and falls back to a ranked YouTube match."));
        TrailerImportResult steam;
        try
        {
            steam = await TrailerImporter.ImportSteamAsync(library, game, replace, progress, cts.Token);
        }
        catch (OperationCanceledException) { AfterImportResult(game, new(TrailerImportOutcome.Canceled, "Trailer search canceled.")); return; }
        catch (Exception ex) { steam = new(TrailerImportOutcome.Failed, "Steam lookup failed: " + ex.Message); }
        if (closed) return;
        if (steam.Success)
        {
            AfterImportResult(game, steam);
            return;
        }
        CloseNativePanel();
        await RunYouTubeTrailerAsync(game, replace);
    }

    private async Task RunYouTubeTrailerAsync(LibraryGame game, bool replace, YouTubeTrailerSearch.Candidate? preselected = null)
    {
        if (closed || launching) return;
        if (preselected != null)
        {
            await DownloadYouTubeCandidateAsync(game, preselected, replace);
            return;
        }
        if (!await ConfirmReplaceIfNeededAsync(game, replace, "YouTube")) return;
        using var cts = CancellationTokenSource.CreateLinkedTokenSource(lifetime.Token);
        var progress = new Progress<string>(UpdatePanelStatus);
        ShowProgressPanel("Import YouTube trailer", "Searching YouTube for the best trailer for " + game.Name,
            "Searching YouTube…", cts,
            PanelText("WinXotic builds the search, ranks candidates by title, platform and publisher, and rejects unrelated or misleading results. No URL or search terms are needed."));
        YouTubeDiscovery discovery;
        try
        {
            discovery = await TrailerImporter.DiscoverYouTubeAsync(library, game, replace, progress, cts.Token);
        }
        catch (OperationCanceledException) { discovery = new(TrailerImportOutcome.Canceled, "YouTube trailer import canceled.", null, null); }
        catch (Exception ex) { discovery = new(TrailerImportOutcome.Failed, "YouTube trailer import failed: " + ex.Message, null, null); }
        if (closed) return;
        CloseNativePanel();
        if (discovery.Outcome == TrailerImportOutcome.Ambiguous && discovery.Candidates is { Count: > 0 })
        {
            ShowYouTubeChoices(game, discovery.Candidates, replace);
            return;
        }
        if (discovery.Outcome == TrailerImportOutcome.Found && discovery.Best != null)
        {
            var candidate = discovery.Best.Candidate;
            bool authorized = await ConfirmAsync("Download YouTube trailer",
                $"Attach this trailer to {game.Name}?\n\n{candidate.Title}\n{candidate.Channel}\n\nOnly continue if you have permission from the platform and rights holder. WinXotic downloads the media with yt-dlp and keeps it local for offline playback.",
                "Download trailer", "Cancel");
            if (closed || !authorized) { if (!closed) Notify("YouTube trailer import canceled."); return; }
            await DownloadYouTubeCandidateAsync(game, candidate, replace);
            return;
        }
        var result = new TrailerImportResult(discovery.Outcome == TrailerImportOutcome.AlreadyPresent ? TrailerImportOutcome.AlreadyPresent : discovery.Outcome, discovery.Message);
        AfterImportResult(game, result);
    }

    private async Task DownloadYouTubeCandidateAsync(LibraryGame game, YouTubeTrailerSearch.Candidate candidate, bool replace)
    {
        if (closed || launching) return;
        using var cts = CancellationTokenSource.CreateLinkedTokenSource(lifetime.Token);
        var progress = new Progress<string>(UpdatePanelStatus);
        ShowProgressPanel("Importing YouTube trailer", "Downloading and validating the trailer for " + game.Name,
            "Preparing download…", cts,
            PanelText(candidate.Title + "\n" + candidate.Channel),
            PanelText("YouTube links are never treated as a finished import. A real local video file is downloaded, merged, validated with FFprobe and given a microtrailer.", 15, "#A9CCEA"));
        TrailerImportResult result;
        try
        {
            result = await TrailerImporter.ImportYouTubeCandidateAsync(library, game, candidate, replace,
                _ => Task.FromResult(true), progress, cts.Token);
        }
        catch (OperationCanceledException) { result = new(TrailerImportOutcome.Canceled, "YouTube trailer import canceled."); }
        catch (Exception ex) { result = new(TrailerImportOutcome.Failed, "YouTube trailer import failed: " + ex.Message); }
        if (closed) return;
        AfterImportResult(game, result);
    }

    private void ShowYouTubeChoices(LibraryGame game, IReadOnlyList<YouTubeTrailerSearch.Candidate> candidates, bool replace)
    {
        var entries = new List<PanelItem>();
        foreach (var candidate in candidates.Take(8))
        {
            var choice = candidate;
            string hint = candidate.Channel + (candidate.Duration is double seconds ? $" · {TimeSpan.FromSeconds(seconds):m\\:ss}" : "");
            entries.Add(new PanelItem(candidate.Title, hint, () => OpenYouTubeCandidatePanel(game, choice, replace)));
        }
        entries.Add(new PanelItem("Search online instead", "Open a YouTube search in the browser as a fallback", () => OpenTrailerSearch(game)));
        entries.Add(new PanelItem("Cancel", "", () => { }));
        NativeMenu("Choose the trailer · " + game.Name,
            "Automatic matching was ambiguous. Preview a result and confirm it matches this game.", entries);
    }

    private void OpenYouTubeCandidatePanel(LibraryGame game, YouTubeTrailerSearch.Candidate candidate, bool replace)
    {
        var entries = new PanelItem[]
        {
            new("Download and attach this trailer", "Download locally, validate with FFprobe and generate a microtrailer", () => _ = DownloadYouTubeCandidateAsync(game, candidate, replace)),
            new("Preview on YouTube", "Open the candidate in your browser for review", () => OpenTrailerLink(candidate.WatchUri)),
            new("Save link only", "Store the online link without downloading (fallback)", () => _ = SaveYouTubeLinkAsync(game, candidate.WatchUri)),
            new("Back to results", "", () => _ = SearchYouTubeAsync(game))
        };
        NativeMenu(candidate.Title, candidate.Channel, entries);
    }

    private async Task RunLocalTrailerAsync(LibraryGame game, bool replace)
    {
        if (closed || launching) return;
        if (!await ConfirmReplaceIfNeededAsync(game, replace, "local")) return;
        using var picker = new OpenFileDialog
        {
            Filter = "Video files|*.mp4;*.m4v;*.wmv;*.mov;*.mkv;*.webm", CheckFileExists = true, Title = "Choose a local trailer video"
        };
        if (LibraryDialog.ShowPicker(host, picker) != DialogResult.OK) return;
        using var cts = CancellationTokenSource.CreateLinkedTokenSource(lifetime.Token);
        var progress = new Progress<string>(UpdatePanelStatus);
        ShowProgressPanel("Import local trailer", "Validating and attaching your video for " + game.Name,
            "Validating local video…", cts,
            PanelText(Path.GetFileName(picker.FileName), 16, "#A9CCEA"));
        TrailerImportResult result;
        try
        {
            result = await TrailerImporter.ImportLocalAsync(library, game, picker.FileName, replace, progress, cts.Token);
        }
        catch (OperationCanceledException) { result = new(TrailerImportOutcome.Canceled, "Local trailer import canceled."); }
        catch (Exception ex) { result = new(TrailerImportOutcome.Failed, "Local trailer import failed: " + ex.Message); }
        if (closed) return;
        AfterImportResult(game, result);
    }

    private async Task RemoveTrailerAsync(LibraryGame game)
    {
        if (closed || launching) return;
        var meta = library.Get(game.Path).Metadata;
        bool hasAnything = OfflineTrailer.Available(meta?.LocalVideo) || OfflineTrailer.Available(meta?.LocalMicroVideo) ||
            !string.IsNullOrWhiteSpace(meta?.Trailer);
        if (!hasAnything) { ShowInfoPanel("Remove trailer", "No trailer is attached to " + game.Name + "."); return; }
        bool confirmed = await ConfirmAsync("Remove trailer · " + game.Name,
            "Remove the local trailer and online link associations for this game? Cached files are kept, so the trailer can be restored later from Game Options.",
            "Remove trailer", "Cancel");
        if (!confirmed || closed) return;
        try
        {
            media.Cancel(game.Path);
            TrailerImporter.RemoveTrailer(library, game);
            RefreshMedia(game.Path);
            if (!closed) { RefreshList(game.Path); Notify("Trailer removed for " + game.Name + ". Cached files are kept."); }
        }
        catch (Exception ex) { if (!closed) ShowInfoPanel("Remove trailer", ex.Message); }
    }

    private void AfterImportResult(LibraryGame game, TrailerImportResult result)
    {
        if (closed) return;
        if (result.Outcome == TrailerImportOutcome.Ambiguous && result.Candidates is { Count: > 0 })
        {
            CloseNativePanel();
            ShowYouTubeChoices(game, result.Candidates, true);
            return;
        }
        if (result.Success)
        {
            pendingTrailerPlay = game.Path;
            RefreshMedia(game.Path);
            RefreshList(game.Path);
            StartShelf();
            Notify("Trailer ready: " + game.Name);
        }
        ShowTrailerResult(game, result);
    }

    private void ShowTrailerResult(LibraryGame game, TrailerImportResult result)
    {
        if (closed) return;
        var meta = library.Get(game.Path).Metadata;
        var text = new StringBuilder();
        text.AppendLine(result.Message);
        if (!string.IsNullOrWhiteSpace(result.Source)) text.AppendLine("Source: " + result.Source);
        if (result.Full != null)
        {
            text.AppendLine("File: " + result.Full.Path);
            text.AppendLine($"Size: {result.Full.Bytes / 1048576d:N1} MB   Duration: {result.Full.Duration:N1} s");
            text.AppendLine($"Video: {result.Full.VideoCodec} {result.Full.Width}x{result.Full.Height}   Audio: {(result.Full.HasAudio ? result.Full.AudioCodec : "none")}");
        }
        if (result.Micro != null) text.AppendLine("Microtrailer: " + result.Micro.Path);
        if (result.Outcome == TrailerImportOutcome.Imported)
            text.AppendLine("Offline playback is available. Use Preview or Replace Trailer any time; the previous trailer was kept for undo when possible.");
        if (!result.Success && OfflineTrailer.Available(meta?.LocalVideo))
            text.AppendLine("The existing trailer was kept.");
        var play = result.Success;
        OpenNativePanel(play ? "Trailer ready · " + game.Name : "Trailer import · " + game.Name,
            play ? "Saved locally in your WinXotic media library." : "No new trailer was attached.",
            body =>
            {
                body.Children.Add(PanelText(text.ToString().Trim()));
                if (play) body.Children.Add(PanelButton("Play trailer now", "Start the full trailer in Genesis", CloseAndResume));
                if (result.Outcome is TrailerImportOutcome.NoSteamRelease or TrailerImportOutcome.NoMatch && game != null)
                    body.Children.Add(PanelButton("Import YouTube trailer", "Try an automatic YouTube trailer", () =>
                    {
                        CloseNativePanel();
                        _ = RunYouTubeTrailerAsync(game, false);
                    }));
                body.Children.Add(PanelButton("Back to library", "", CloseNativePanel));
            }, play ? "Association saved and interface refreshed" : "", () => { if (play) CloseAndResume(); else CloseNativePanel(); });
    }

    // ---------- Trailer settings, queue, recovery and completion ----------

    private void OpenTrailerSettings()
    {
        if (closed || launching) return;
        ShowTrailerSettingsPanel();
    }

    private void ShowTrailerSettingsPanel()
    {
        if (closed || launching) return;
        OpenNativePanel("Trailer settings", "Playback, downloads, tools and library maintenance. Changes save immediately.", body =>
        {
            AddPanelGroup(body, "Playback");
            AddToggle(body, "Play trailers automatically in the library", "genesis_trailer_autoplay", true,
                "When off, only artwork is shown until you press Preview.");
            AddToggle(body, "Trailer sound", "cosmic_trailer_mute", false, "Mute or unmute the selected spotlight trailer.", invert: true);
            AddNumber(body, "Trailer volume (0 to 100)", "cosmic_trailer_volume", 20, 0, 100);
            AddCycle(body, "Background media",
                new[] { "Full trailers", "Micro trailers", "Micro then full", "Static artwork" },
                "cosmic_trailer_presentation", 0, "Presentation used behind the carousel shelf.");
            AddNumber(body, "Microtrailer length in seconds (5 to 10)", "cosmic_micro_seconds", 6, 5, 10, clampMin: 5);
            AddToggle(body, "Mute miniature trailers", "cosmic_micro_mute", true, "Cover trailers stay silent; only the selected trailer has audio.");
            AddToggle(body, "Loop selected trailer", "cosmic_trailer_loop", true, "");
            AddToggle(body, "Stop trailers when the window loses focus", "cosmic_trailer_stop_inactive", true, "");
            AddNumber(body, "Selection delay in milliseconds (0 to 5000)", "cosmic_trailer_delay_ms", 0, 0, 5000);

            AddPanelGroup(body, "Automatic downloads");
            AddToggle(body, "Automatically cache matched trailers", "cosmic_trailer_auto_download", true, "Find trailer runs in the background for new games.");
            AddToggle(body, "Complete Recomp trailers automatically", "recomp_auto_import", false, "Reuse matching library videos, then try Steam and permitted YouTube downloads for installed Recomp games.");
            AddToggle(body, "Find public YouTube links", "cosmic_youtube_auto_discover", true, "Online links are only saved; downloads are started only when you import.");
            AddCycle(body, "YouTube download quality", new[] { "480p (smaller)", "720p", "1080p" },
                "cosmic_youtube_height", 1, "A compatible H.264/AAC MP4 is produced for every source.");
            AddNumber(body, "Trailer storage limit in MB (512 to 102400)", "cosmic_trailer_storage_mb", 65536, 512, 102400);

            AddPanelGroup(body, "Media tools and maintenance");
            body.Children.Add(PanelText("Tools: " + MediaDependencies.Status(), 15, "#A9CCEA"));
            AddToggle(body, "Automatically install missing media tools", "cosmic_media_auto_install", true, "FFmpeg, yt-dlp and Deno are verified from official sources with rollback.");
            AddToggle(body, "Automatically update media tools", "cosmic_media_auto_update", false, "");
            body.Children.Add(PanelButton("Update or repair media tools", "Verify FFmpeg, FFprobe, yt-dlp and Deno from official sources", () => _ = UpdateToolsAsync()));
            body.Children.Add(PanelButton("Recover Playnite trailers", "Find Playnite on internal, portable or SD storage, copy and reuse existing trailers without redownloading", () => _ = RunPlayniteRecoveryAsync()));
            body.Children.Add(PanelButton("Complete missing trailers automatically", "Audit every game and try the best source with bounded workers", () => _ = RunCompleteLibraryAsync()));
            body.Children.Add(PanelButton("Show library coverage report", "Show exact counts and a reason for every unresolved game", () => _ = ShowCoverageAsync()));
            body.Children.Add(PanelButton("Generate all missing microtrailers", "Create previews from existing full trailers", () =>
            {
                CloseNativePanel();
                var games = library.Games().Where(game =>
                {
                    var meta = library.Get(game.Path).Metadata;
                    return OfflineTrailer.Available(meta?.LocalVideo) && !OfflineTrailer.Available(meta?.LocalMicroVideo);
                }).ToArray();
                if (games.Length == 0) { ShowInfoPanel("Microtrailers", "Every game with a full trailer already has a microtrailer."); return; }
                media.Enqueue(games, false, false, micro: true);
                Notify($"Queued microtrailer generation for {games.Length} games.");
            }));
            body.Children.Add(PanelButton("Verify existing media files", "Re-check stored trailers with FFprobe and FFmpeg", () =>
            {
                CloseNativePanel();
                media.Enqueue([.. library.Games()], false, false, verify: true);
                Notify("Queued verification for the library media.");
            }));
            body.Children.Add(PanelButton("Copy assigned trailers to current storage", "Migrate media to WinXotic storage and keep originals", () =>
            {
                CloseNativePanel();
                _ = MigrateTrailersAsync(false);
            }));
            body.Children.Add(PanelButton("Undo last trailer path migration", "Restore previous paths; copies are kept", () =>
            {
                CloseNativePanel();
                _ = MigrateTrailersAsync(true);
            }));
            body.Children.Add(PanelButton("Manage media storage", "Review used space and clear unused cached files", () =>
            {
                CloseNativePanel();
                _ = ManageStorageAsync();
            }));
            body.Children.Add(PanelButton("Done", "", CloseNativePanel));
        }, "Settings are saved as you change them.");
    }

    private void AddToggle(WC.StackPanel body, string label, string key, bool defaultValue, string hint, bool invert = false)
    {
        var check = new WC.CheckBox
        {
            Content = label, IsChecked = invert ? TrailerAudioPolicy.SoundEnabled(AppConfig.Exists(key) ? AppConfig.Get(key) : null) : AppConfig.IsNotFalse(key),
            Foreground = ColorOf("#F3FAFF"), FontSize = 18,
            Margin = new W.Thickness(0, 6, 0, 0), VerticalContentAlignment = W.VerticalAlignment.Center
        };
        System.Windows.Automation.AutomationProperties.SetHelpText(check, hint);
        check.Click += (_, _) =>
        {
            bool on = check.IsChecked == true;
            AppConfig.Set(key, invert ? TrailerAudioPolicy.MuteValue(on) : on ? 1 : 0);
            ApplySettingsLive();
        };
        body.Children.Add(check);
        if (!string.IsNullOrWhiteSpace(hint))
            body.Children.Add(new WC.TextBlock
            {
                Text = hint, FontSize = 13, Foreground = ColorOf("#7FA6C6"), Margin = new W.Thickness(24, 0, 0, 6),
                TextWrapping = W.TextWrapping.Wrap
            });
    }

    private void AddNumber(WC.StackPanel body, string label, string key, int defaultValue, int min, int max,
        int clampMin = int.MinValue)
    {
        var row = new WC.DockPanel { Margin = new W.Thickness(0, 6, 0, 6) };
        var text = new WC.TextBlock
        {
            Text = label, FontSize = 18, Foreground = ColorOf("#F3FAFF"), VerticalAlignment = W.VerticalAlignment.Center
        };
        WC.DockPanel.SetDock(text, WC.Dock.Left);
        row.Children.Add(text);
        var box = PanelTextBox(AppConfig.Get(key, defaultValue).ToString(), false);
        box.Width = 110;
        box.HorizontalAlignment = W.HorizontalAlignment.Right;
        WC.DockPanel.SetDock(box, WC.Dock.Right);
        void Commit()
        {
            if (int.TryParse(box.Text.Trim(), out int value))
            {
                value = Math.Clamp(value, Math.Max(min, clampMin), max);
                AppConfig.Set(key, value);
                box.Text = value.ToString();
                ApplySettingsLive();
            }
            else box.Text = AppConfig.Get(key, defaultValue).ToString();
        }
        box.LostFocus += (_, _) => Commit();
        box.KeyDown += (_, e) => { if (e.Key == WIn.Key.Enter) { Commit(); e.Handled = true; } };
        row.Children.Add(box);
        body.Children.Add(row);
    }

    private void AddCycle(WC.StackPanel body, string label, string[] options, string key, int defaultValue, string hint)
    {
        int current = Math.Clamp(AppConfig.Get(key, defaultValue), 0, options.Length - 1);
        var button = SmallButton(options[current], () =>
        {
            current = (current + 1) % options.Length;
            AppConfig.Set(key, current);
            ApplySettingsLive();
            ShowTrailerSettingsPanel();
        });
        button.HorizontalAlignment = W.HorizontalAlignment.Stretch;
        button.HorizontalContentAlignment = W.HorizontalAlignment.Left;
        AddPanelRow(body, label + " (click to change)", button);
        if (!string.IsNullOrWhiteSpace(hint))
            body.Children.Add(new WC.TextBlock
            {
                Text = hint, FontSize = 13, Foreground = ColorOf("#7FA6C6"), Margin = new W.Thickness(0, 0, 0, 4),
                TextWrapping = W.TextWrapping.Wrap
            });
    }

    private void ApplySettingsLive()
    {
        if (closed) return;
        LoadPrefs();
        trailerMuted = AppConfig.Is("cosmic_trailer_mute");
        if (movie != null)
        {
            movie.Volume = TrailerAudioPolicy.MainVolume(trailerVolume);
            movie.IsMuted = TrailerAudioPolicy.MainMuted(trailerMuted);
        }
        UpdateTabs();
    }

    private async Task UpdateToolsAsync()
    {
        if (closed) return;
        using var cts = CancellationTokenSource.CreateLinkedTokenSource(lifetime.Token);
        var status = new WC.TextBlock { FontSize = 16, Foreground = ColorOf("#A9CCEA"), TextWrapping = W.TextWrapping.Wrap };
        ShowProgressPanel("Media tools", "Checking and repairing FFmpeg, FFprobe, yt-dlp and Deno", "Checking installed tools…", cts, status);
        var progress = new Progress<string>(message => { status.Text = message; UpdatePanelStatus(message); });
        try
        {
            await Task.Run(() => MediaDependencies.UpdateAsync(true, false, cts.Token), cts.Token);
            if (closed) return;
            CloseNativePanel();
            ShowInfoPanel("Media tools", "Tools are verified and ready.\n\n" + MediaDependencies.Status());
        }
        catch (OperationCanceledException) { if (!closed) CloseNativePanel(); }
        catch (Exception ex) { if (!closed) ShowInfoPanel("Media tools", "Tool update failed: " + ex.Message + "\n\n" + MediaDependencies.Status()); }
    }

    private async Task RunPlayniteRecoveryAsync()
    {
        if (closed || launching) return;
        using var cts = CancellationTokenSource.CreateLinkedTokenSource(lifetime.Token);
        var detail = new WC.TextBlock { FontSize = 16, Foreground = ColorOf("#A9CCEA"), TextWrapping = W.TextWrapping.Wrap };
        ShowProgressPanel("Recover Playnite trailers", "Scanning local, portable and removable Playnite collections",
            "Discovering Playnite installations…", cts,
            PanelText("WinXotic copies verified trailers into its own storage, never moves or deletes the originals, and avoids duplicates by checksum."),
            detail);
        var progress = new Progress<PlayniteRecoveryProgress>(p =>
        {
            string text = $"{p.Processed}/{p.Total} · {p.GameName} · matched {p.Matched} · recovered {p.Recovered} · reused {p.Reused} · failed {p.Failed}";
            detail.Text = text;
            UpdatePanelStatus(p.Message);
        });
        PlayniteRecoveryReport? report = null;
        string? error = null;
        try
        {
            report = await Task.Run(() => PlayniteRecovery.RecoverAsync(library, progress, cts.Token), cts.Token);
        }
        catch (OperationCanceledException) { if (!closed) CloseNativePanel(); return; }
        catch (Exception ex) { error = ex.Message; }
        if (closed) return;
        RefreshList(Current?.Path);
        if (error != null) { ShowInfoPanel("Recover Playnite trailers", "Recovery failed: " + error); return; }
        if (report == null) return;
        var text = new StringBuilder();
        text.AppendLine($"Roots scanned: {(report.Roots.Count == 0 ? "none" : string.Join(", ", report.Roots))}");
        if (report.UnavailableDrives.Count > 0)
            text.AppendLine("Unavailable drives (collection may exist there): " + string.Join(", ", report.UnavailableDrives));
        text.AppendLine($"Playnite games: {report.PlayniteGames} · with media: {report.PlayniteMediaGames}");
        text.AppendLine($"Matched WinXotic games: {report.MatchedGames} · recovered: {report.Recovered} · reused existing: {report.Reused} · skipped (already present): {report.SkippedExisting} · failed: {report.Failed}");
        text.AppendLine($"WinXotic games still missing a trailer: {report.RemainingMissing}");
        foreach (string note in report.Notes.Take(6)) text.AppendLine("Note: " + note);
        foreach (string failure in report.Failures.Take(8)) text.AppendLine("Failure: " + failure);
        OpenNativePanel("Playnite recovery complete", "Existing Playnite media was reused instead of redownloading.", body =>
        {
            body.Children.Add(PanelText(text.ToString().Trim()));
            body.Children.Add(PanelButton("Show library coverage", "", () => _ = ShowCoverageAsync()));
            body.Children.Add(PanelButton("Complete missing trailers", "Try remaining games automatically", () => _ = RunCompleteLibraryAsync()));
            body.Children.Add(PanelButton("Close", "", CloseNativePanel));
        }, $"{report.Recovered} recovered · {report.Reused} reused");
    }

    private async Task RunCompleteLibraryAsync()
    {
        if (closed || launching) return;
        if (media.Busy) { ShowInfoPanel("Complete library", "Wait for the current media queue to finish, then try again."); return; }
        var coverage = TrailerImporter.Coverage(library);
        int missing = coverage.Missing + coverage.NoSource + coverage.Failed + coverage.Ambiguous;
        bool allowYoutube = await ConfirmAsync("Complete missing trailers",
            $"{coverage.Total} games in the library. {coverage.Existing + coverage.Recovered} already have a local trailer. Up to {missing} games will be attempted with bounded background workers.\n\nWinXotic tries local recovery first, then Steam, then YouTube. For YouTube downloads, confirm you have permission from the platform and holders of the media rights.",
            "Start automatic completion", "Cancel");
        if (!allowYoutube || closed) return;
        using var cts = CancellationTokenSource.CreateLinkedTokenSource(lifetime.Token);
        var detail = new WC.TextBlock { FontSize = 16, Foreground = ColorOf("#A9CCEA"), TextWrapping = W.TextWrapping.Wrap };
        ShowProgressPanel("Completing trailer library", "Attempting every game that still lacks a trailer",
            "Starting automatic completion…", cts,
            PanelText("Bounded workers run in the background. The library stays responsive. Press Back or Cancel to stop after the current downloads."),
            detail);
        var progress = new Progress<TrailerBatchProgress>(p =>
        {
            detail.Text = $"{p.Processed}/{p.Total} · {p.GameName} · imported {p.Imported} · failed {p.Failed} · skipped {p.Skipped}\n{p.Message}";
            UpdatePanelStatus(p.Message);
        });
        LibraryCoverageReport? report = null;
        string? error = null;
        try
        {
            report = await Task.Run(() => TrailerImporter.CompleteLibraryAsync(library, _ => Task.FromResult(true), progress, cts.Token, 2), cts.Token);
        }
        catch (OperationCanceledException) { if (!closed) { RefreshList(Current?.Path); Notify("Automatic trailer completion canceled."); CloseNativePanel(); } return; }
        catch (Exception ex) { error = ex.Message; }
        if (closed) return;
        RefreshList(Current?.Path);
        if (error != null) { ShowInfoPanel("Complete library", "Automatic completion failed: " + error); return; }
        if (report != null) ShowCoveragePanel(report, "Automatic completion finished");
    }

    private async Task RunBulkMissingTrailersAsync(string source)
    {
        if (closed || launching) return;
        string label = source == "steam" ? "Steam" : "YouTube";
        if (bulkTrailerImportRunning)
        {
            ShowInfoPanel("Bulk import " + label, "A bulk trailer import is already running.");
            return;
        }
        if (media.Busy)
        {
            ShowInfoPanel("Bulk import " + label, "Wait for the current media queue to finish, then try again.");
            return;
        }
        var games = library.Games();
        int missingCount = games.Count(game => !OfflineTrailer.Available(library.Get(game.Path).Metadata?.LocalVideo));
        if (missingCount == 0)
        {
            ShowInfoPanel("Bulk import " + label, "Every game in the library already has a valid local trailer.");
            return;
        }
        string message = $"{missingCount} of {games.Count} games have no valid local trailer. WinXotic will try to import a {label} trailer for each one that is missing a trailer. Existing trailers and media files are kept. Games that gain a trailer before their turn are skipped.\n\n" +
            (source == "steam"
                ? "Games without a Steam release or official trailer are counted as unavailable. Download errors are counted as failed. Up to 3 downloads run at once, with automatic retry for transient network errors."
                : "For YouTube downloads, confirm you have permission from the platform and the holders of the media rights.");
        if (!await ConfirmAsync("Bulk import missing " + label + " trailers", message, "Start bulk import", "Cancel")) return;
        if (closed) return;
        bulkTrailerImportRunning = true;
        using var cts = CancellationTokenSource.CreateLinkedTokenSource(lifetime.Token);
        var detail = new WC.TextBlock { FontSize = 16, Foreground = ColorOf("#A9CCEA"), TextWrapping = W.TextWrapping.Wrap };
        ShowProgressPanel("Bulk import " + label + " trailers", "Processing games that are missing a valid trailer",
            "Starting bulk import…", cts,
            PanelText("Only games without a valid local trailer are processed. Up to 3 downloads run at once, with automatic retry for transient failures. Press Cancel or Back to stop after the current downloads."),
            detail);
        var progress = new Progress<TrailerBatchProgress>(p =>
        {
            detail.Text = $"{p.Processed}/{p.Total} · {p.GameName} · imported {p.Imported} · unavailable {p.Unavailable} · failed {p.Failed} · skipped {p.Skipped}\n{p.Message}";
            UpdatePanelStatus(p.Message);
        });
        TrailerBulkReport? report = null;
        string? error = null;
        try
        {
            report = await Task.Run(() => TrailerImporter.BulkImportMissingAsync(library, source,
                _ => Task.FromResult(true), progress, cts.Token), cts.Token);
        }
        catch (OperationCanceledException) { }
        catch (Exception ex) { error = ex.Message; }
        finally { bulkTrailerImportRunning = false; }
        if (closed) return;
        RefreshList(Current?.Path);
        if (error != null)
        {
            ShowInfoPanel("Bulk import " + label, "Bulk " + label + " import failed: " + error);
            return;
        }
        if (report == null) { CloseNativePanel(); Notify("Bulk " + label + " import canceled."); return; }
        ShowBulkTrailerReport(report);
    }

    private void ShowBulkTrailerReport(TrailerBulkReport report)
    {
        var text = new StringBuilder();
        text.AppendLine(report.Canceled ? "Bulk import was canceled." : "Bulk import finished.");
        text.AppendLine($"Source: {report.Source} · Games missing a valid trailer at start: {report.Total}");
        text.AppendLine($"Imported: {report.Imported} · Unavailable: {report.Unavailable} · Failed: {report.Failed} · Skipped: {report.Skipped}");
        if (report.Unavailable > 0)
            text.AppendLine("Unavailable means the game has no Steam release or official Steam trailer. Failed means a real download or validation error.");
        if (report.Failures.Count > 0)
        {
            text.AppendLine();
            text.AppendLine($"Unsuccessful imports ({report.Failures.Count}):");
            foreach (var failure in report.Failures.Take(120))
                text.AppendLine($"• [{(failure.Unavailable ? "Unavailable" : "Failed")}] {failure.Name} — {failure.Reason}");
            if (report.Failures.Count > 120) text.AppendLine($"… and {report.Failures.Count - 120} more.");
        }
        int remaining = library.Games().Count(game => !OfflineTrailer.Available(library.Get(game.Path).Metadata?.LocalVideo));
        text.AppendLine();
        text.AppendLine($"Games still without a valid local trailer: {remaining}");
        Notify($"Bulk {report.Source} import {(report.Canceled ? "canceled" : "finished")}: {report.Imported} imported, {report.Unavailable} unavailable, {report.Failed} failed.");
        OpenNativePanel("Bulk " + report.Source + " import results",
            report.Failed > 0 || report.Canceled ? "Review the successful and unsuccessful imports." : "All processed games now have a trailer or a confirmed unavailable result.",
            body =>
            {
                body.Children.Add(PanelText(text.ToString().Trim(), 15));
                body.Children.Add(PanelButton("Close", "", CloseAndResume));
            }, $"{report.Imported} imported · {report.Unavailable} unavailable · {report.Failed} failed · {report.Skipped} skipped", CloseAndResume);
    }

    private async Task ShowCoverageAsync()
    {
        if (closed) return;
        LibraryCoverageReport report;
        try { report = await Task.Run(() => TrailerImporter.Coverage(library)); }
        catch (Exception ex) { ShowInfoPanel("Library coverage", ex.Message); return; }
        if (closed) return;
        ShowCoveragePanel(report, "Library coverage");
    }

    private void ShowCoveragePanel(LibraryCoverageReport report, string title)
    {
        var text = new StringBuilder();
        text.AppendLine($"Total games: {report.Total}");
        text.AppendLine($"Existing valid: {report.Existing} · Recovered Playnite: {report.Recovered} · New Steam: {report.Steam} · New YouTube: {report.YouTube}");
        text.AppendLine($"Missing: {report.Missing} · Ambiguous: {report.Ambiguous} · Failed: {report.Failed} · No suitable source: {report.NoSource}");
        if (report.Unresolved.Count > 0)
        {
            text.AppendLine();
            text.AppendLine($"Unresolved games ({report.Unresolved.Count}) with reasons:");
            foreach (var item in report.Unresolved.Take(120))
                text.AppendLine($"• {item.Name} ({item.Platform}) — {item.Category}: {item.Reason}");
            if (report.Unresolved.Count > 120) text.AppendLine($"… and {report.Unresolved.Count - 120} more; the full per-game list is stored in the report/attempt log.");
        }
        OpenNativePanel(title, "Exact per-game classification of the trailer library.", body =>
        {
            body.Children.Add(PanelText(text.ToString().Trim(), 15));
            body.Children.Add(PanelButton("Recover Playnite trailers", "", () => _ = RunPlayniteRecoveryAsync()));
            body.Children.Add(PanelButton("Complete missing trailers", "", () => _ = RunCompleteLibraryAsync()));
            body.Children.Add(PanelButton("Close", "", CloseNativePanel));
        }, $"{report.Unresolved.Count} unresolved");
    }

    private void ShowQueue()
    {
        if (closed || launching) return;
        ShowQueuePanel();
    }

    private void ShowQueuePanel()
    {
        if (closed) return;
        var details = media.QueueDetails();
        var lines = details.Length == 0 ? "The trailer queue is empty." : string.Join("\n", details.Take(40)) +
            (details.Length > 40 ? $"\n… and {details.Length - 40} more jobs" : "");
        OpenNativePanel("Trailer queue", "Background media downloads, microtrailers and verification.", body =>
        {
            body.Children.Add(PanelText(lines, 16));
            body.Children.Add(PanelButton("Pause or resume queue", media.Busy ? "Pause automatic processing" : "Resume processing", () =>
            {
                media.TogglePause();
                ShowQueuePanel();
            }));
            body.Children.Add(PanelButton("Retry failed jobs", "Retry jobs that failed with retry limits", () =>
            {
                media.Retry();
                ShowQueuePanel();
            }));
            body.Children.Add(PanelButton("Cancel all queued work", "Stop and clear the pending queue", async () =>
            {
                if (await ConfirmAsync("Cancel queue", "Cancel all queued media work? Downloads in progress stop; finished trailers are kept.", "Cancel queue", "Keep working"))
                {
                    media.CancelAll();
                    ShowQueuePanel();
                }
            }));
            body.Children.Add(PanelButton("Refresh", "", ShowQueuePanel));
            body.Children.Add(PanelButton("Close", "", CloseAndResume));
        }, $"{(media.Busy ? "Working" : "Idle")} · {details.Length} jobs");
    }

    // ---------- Game options and native editors ----------

    private void OpenGameOptions()
    {
        if (closed || launching || Current is not { } game) return;
        var state = library.Get(game.Path);
        var meta = state.Metadata;
        OpenNativePanel("Game options · " + game.Name, "Every action stays inside the futuristic Genesis interface.", body =>
        {
            void Item(string label, string hint, Action run) => body.Children.Add(PanelButton(label, hint, () =>
            {
                CloseNativePanel();
                run();
            }));
            Item(state.Favorite ? "Remove favorite" : "Mark favorite", "", ToggleFavorite);
            Item("Trailer actions…", "Import YouTube, Steam or local trailers, find automatically, preview, replace or remove", () => OpenTrailerActionsPanel(game));
            AddPanelGroup(body, "Artwork and metadata");
            Item("Artwork and title", "Rename, search artwork, import an image, repair invalid cache", EditArtwork);
            Item("Repair invalid cached artwork", "Replace only unreadable cached images with verified matches", () => RepairArtworkAsync(game));
            Item("Edit metadata", "Edit description, genres, platforms, developers, publishers and released date", EditMetadata);
            Item("Change platform", "", EditPlatform);
            Item("Collections", "Add or remove this game from collections", EditCollections);
            Item("Launch actions", "Edit how this game starts", EditActions);
            Item("Game power profile", "Choose the performance profile applied at launch", SetGamePowerProfile);
            AddPanelGroup(body, "Trailer fallbacks and advanced controls");
            Item("Find trailer automatically", "Try Steam then YouTube with one click", () => _ = RunAutoTrailerAsync(game, false));
            Item("Find or generate micro trailer", "Use the full trailer or existing player to create a preview", () => _ = SaveMicroTrailerAsync(game, false));
            Item("Search Steam trailers…", "Optional manual choice from official Steam trailers", () => _ = SearchSteamTrailersAsync(game));
            Item("Search YouTube trailers…", "Optional manual search and choice of YouTube results", () => _ = SearchYouTubeAsync(game));
            Item("Save YouTube link without downloading…", "Fallback: store an online link without local media", () => _ = EnterYouTubeLinkAsync(game));
            if (YouTubeTrailerSearch.WatchUri(meta?.Trailer) is { } savedLink)
            {
                Item("Open saved YouTube trailer online", "", () => OpenTrailerLink(savedLink));
                Item("Download and assign saved YouTube link", "", () => QueueAssignment(game, savedLink));
                Item("Remove saved online link", "", () =>
                {
                    var current = library.Get(game.Path);
                    library.Save(game.Path, current with { Metadata = (current.Metadata ?? new()).WithTrailer("", false) });
                    RefreshMedia(game.Path);
                    Notify("Saved online trailer link removed");
                });
            }
            Item("Add trailer URL…", "Fallback for a permitted HTTPS video link", () => EnterTrailerUrl(game, false));
            Item("Import local video…", "Attach a local video you own", () => _ = RunLocalTrailerAsync(game, false));
            Item("Replace trailer…", "Replace current trailer from any source", () => OpenReplacePanel(game));
            Item("Import or replace local micro trailer…", "", () => _ = SaveMicroTrailerAsync(game, false));
            if (OfflineTrailer.Available(meta?.LocalVideo))
            {
                Item("Generate micro trailer from full trailer", "", () => _ = SaveMicroTrailerAsync(game, true));
                Item("Clip a specific segment for micro trailer…", "", () => _ = SaveMicroTrailerAsync(game, true, manual: true));
                Item("Remove offline full trailer association", "Cached files are kept", () => _ = RemoveOfflineTrailerAsync(game, false));
            }
            if (OfflineTrailer.Available(meta?.LocalMicroVideo))
                Item("Remove offline micro trailer association", "Cached files are kept", () => _ = RemoveOfflineTrailerAsync(game, true));
            if (OfflineTrailer.Available(meta?.PreviousFull))
                Item("Restore previous full trailer", "", () => _ = RestoreTrailerAsync(game, false));
            if (OfflineTrailer.Available(meta?.PreviousMicro))
                Item("Restore previous micro trailer", "", () => _ = RestoreTrailerAsync(game, true));
            AddPanelGroup(body, "Metadata, media queue and storage");
            Item("Refresh metadata", "", () => { media.Enqueue([game], true, false); Notify("Queued metadata refresh for " + game.Name); });
            Item("Retry failed retrieval", "", () => { media.Retry(game.Path); Notify("Retrying media retrieval for " + game.Name); });
            Item("Cancel queued media for this game", "", () => { media.Cancel(game.Path); Notify("Canceled queued media for " + game.Name); });
            Item("Manage media storage…", "", () => _ = ManageStorageAsync());
            Item("Copy assigned trailers to current storage…", "", () => _ = MigrateTrailersAsync(false));
            Item("Undo last trailer path migration…", "", () => _ = MigrateTrailersAsync(true));
            if (migration != null) Item("Cancel trailer migration", "", () => migration?.Cancel());
            Item("Remove from WinXotic library", "Game files and saves are kept", () => _ = RemoveGameAsync(game));
        }, "Select an option");
    }

    private async Task RemoveOfflineTrailerAsync(LibraryGame game, bool micro)
    {
        bool confirmed = await ConfirmAsync(micro ? "Remove micro trailer" : "Remove full trailer",
            "Remove the offline " + (micro ? "micro trailer" : "full trailer") + " association for " + game.Name + "? Cached files are kept.", "Remove", "Cancel");
        if (confirmed && !closed) RemoveOfflineTrailer(game, micro);
    }

    private void EditArtwork()
    {
        if (closed || launching || Current is not { } game) return;
        ShowArtworkPanel(game);
    }

    private void ShowArtworkPanel(LibraryGame game)
    {
        var titleBox = PanelTextBox(game.Name);
        OpenNativePanel("Artwork and title · " + game.Name, "Rename the game or manage its cover, banner and logo.", body =>
        {
            AddPanelRow(body, "Game title", titleBox);
            body.Children.Add(PanelButton("Save title", "", () =>
            {
                string value = titleBox.Text.Trim();
                if (value.Length == 0) { Notify("Enter a game title."); return; }
                library.UpdateTitle(game.Path, value);
                RefreshList(game.Path);
                Notify("Title updated.");
                ShowArtworkPanel(library.Games().FirstOrDefault(g => g.Path.Equals(game.Path, StringComparison.OrdinalIgnoreCase)) ?? game);
            }));
            AddPanelGroup(body, "Artwork");
            foreach (var kind in new[] { CosmicArtwork.Kind.Cover, CosmicArtwork.Kind.Banner, CosmicArtwork.Kind.Logo })
            {
                var currentKind = kind;
                body.Children.Add(PanelButton("Search " + kind + " online", "Find a matching image from Steam / SteamGridDB when configured", () => _ = SearchArtworkAsync(game, currentKind)));
                body.Children.Add(PanelButton("Import " + kind + " image…", "Choose a local PNG or JPEG image", () => _ = ImportArtworkAsync(game, currentKind)));
            }
            body.Children.Add(PanelButton("Repair invalid cached artwork", "Replace only unreadable cached images with a verified match", () => RepairArtworkAsync(game)));
            if (!CosmicArtwork.HasProviderKey)
                body.Children.Add(PanelText("SteamGridDB search is optional and needs STEAMGRIDDB_API_KEY. Steam artwork and local image import work without a key.", 14, "#7FA6C6"));
            body.Children.Add(PanelButton("Back to game options", "", OpenGameOptions));
            body.Children.Add(PanelButton("Close", "", CloseNativePanel));
        });
    }

    private async Task SearchArtworkAsync(LibraryGame game, CosmicArtwork.Kind kind)
    {
        if (closed || launching) return;
        string? query = await InputAsync("Search " + kind, "Search artwork for " + game.Name, "Search text", game.Name);
        if (string.IsNullOrWhiteSpace(query) || closed) return;
        using var cts = CancellationTokenSource.CreateLinkedTokenSource(lifetime.Token);
        var progress = new Progress<string>(UpdatePanelStatus);
        ShowProgressPanel("Searching artwork", "Looking for a " + kind + " image", "Searching…", cts);
        IReadOnlyList<CosmicArtwork.Choice> choices;
        try { choices = await CosmicArtwork.SearchAsync(game.Path, query.Trim(), kind, false, cts.Token); }
        catch (OperationCanceledException) { if (!closed) CloseNativePanel(); return; }
        catch (Exception ex) { if (!closed) ShowInfoPanel("Search artwork", "Artwork search failed: " + ex.Message); return; }
        if (closed) return;
        CloseNativePanel();
        if (choices.Count == 0) { ShowInfoPanel("Search artwork", "No " + kind + " artwork was found. Try different search text or import a local image."); return; }
        var entries = choices.Take(12).Select(choice =>
        {
            var selected = choice;
            return new PanelItem(selected.Title, selected.Source, () => _ = SaveArtworkChoiceAsync(game, kind, selected));
        }).ToList();
        entries.Add(new PanelItem("Cancel", "", () => ShowArtworkPanel(game)));
        NativeMenu("Choose " + kind + " · " + game.Name, "Select an image to use.", entries, onBack: () => ShowArtworkPanel(game));
    }

    private async Task SaveArtworkChoiceAsync(LibraryGame game, CosmicArtwork.Kind kind, CosmicArtwork.Choice choice)
    {
        if (closed) return;
        using var cts = CancellationTokenSource.CreateLinkedTokenSource(lifetime.Token);
        ShowProgressPanel("Saving artwork", choice.Title, "Downloading and validating image…", cts);
        try
        {
            await CosmicArtwork.SaveAsync(game.Path, kind, choice.Source, cts.Token, true);
            if (closed) return;
            InvalidateArt(game.Path);
            RefreshList(game.Path);
            Notify(kind + " updated.");
            CloseNativePanel();
        }
        catch (OperationCanceledException) { if (!closed) CloseNativePanel(); }
        catch (Exception ex) { if (!closed) ShowInfoPanel("Artwork", "Artwork could not be saved: " + ex.Message); }
    }

    private async Task ImportArtworkAsync(LibraryGame game, CosmicArtwork.Kind kind)
    {
        if (closed || launching) return;
        using var picker = new OpenFileDialog
        {
            Filter = "Images|*.png;*.jpg;*.jpeg;*.webp;*.bmp", CheckFileExists = true, Title = "Choose " + kind + " image"
        };
        if (LibraryDialog.ShowPicker(host, picker) != DialogResult.OK) return;
        using var cts = CancellationTokenSource.CreateLinkedTokenSource(lifetime.Token);
        ShowProgressPanel("Importing artwork", Path.GetFileName(picker.FileName), "Validating image…", cts);
        try
        {
            await CosmicArtwork.SaveAsync(game.Path, kind, picker.FileName, cts.Token, true);
            if (closed) return;
            InvalidateArt(game.Path);
            RefreshList(game.Path);
            CloseNativePanel();
            Notify(kind + " image imported.");
        }
        catch (OperationCanceledException) { if (!closed) CloseNativePanel(); }
        catch (Exception ex) { if (!closed) ShowInfoPanel("Artwork", "Image could not be imported: " + ex.Message); }
    }

    private void EditMetadata()
    {
        if (closed || launching || Current is not { } game) return;
        ShowMetadataPanel(game);
    }

    private void ShowMetadataPanel(LibraryGame game)
    {
        var state = library.Get(game.Path);
        var slots = state.Metadata ?? new();
        var title = PanelTextBox(game.Name);
        var description = PanelTextBox(slots.Description, true, 110);
        var genres = PanelTextBox(slots.Genres);
        var platforms = PanelTextBox(slots.Platforms);
        var developers = PanelTextBox(slots.Developers);
        var publishers = PanelTextBox(slots.Publishers);
        var released = PanelTextBox(slots.Released);
        var trailer = PanelTextBox(slots.Trailer);
        OpenNativePanel("Edit metadata · " + game.Name, "Fields stay local in your WinXotic library. Local media associations are preserved.", body =>
        {
            AddPanelRow(body, "Title", title);
            AddPanelRow(body, "Description", description);
            AddPanelRow(body, "Genres", genres);
            AddPanelRow(body, "Platforms", platforms);
            AddPanelRow(body, "Developers", developers);
            AddPanelRow(body, "Publishers", publishers);
            AddPanelRow(body, "Released", released);
            AddPanelRow(body, "Online trailer link (optional fallback)", trailer);
            body.Children.Add(PanelButton("Save metadata", "Apply these fields to the library entry", () =>
            {
                if (string.IsNullOrWhiteSpace(title.Text)) { Notify("Enter a game title."); return; }
                string trailerText = trailer.Text.Trim();
                if (trailerText.Length > 0 && (!Uri.TryCreate(trailerText, UriKind.Absolute, out var parsed) || parsed.Scheme != Uri.UriSchemeHttps))
                {
                    Notify("Enter a valid HTTPS trailer address or leave the field empty.");
                    return;
                }
                var updated = slots with
                {
                    Description = description.Text.Trim(), Genres = genres.Text.Trim(), Platforms = platforms.Text.Trim(),
                    Developers = developers.Text.Trim(), Publishers = publishers.Text.Trim(), Released = released.Text.Trim(),
                    Trailer = trailerText
                };
                if (!string.Equals(slots.Trailer, trailerText, StringComparison.Ordinal))
                {
                    updated = updated with { AuthorizedTrailer = false, Permission = null, TrailerKind = "" };
                }
                library.UpdateTitle(game.Path, title.Text.Trim());
                library.Save(game.Path, state with { Metadata = updated });
                RefreshMedia(game.Path);
                RefreshList(game.Path);
                Notify("Metadata saved.");
                CloseNativePanel();
            }));
            body.Children.Add(PanelButton("Back to game options", "", OpenGameOptions));
            body.Children.Add(PanelButton("Close", "", CloseNativePanel));
        });
    }

    private void EditCollections()
    {
        if (closed || launching || Current is not { } game) return;
        ShowCollectionsPanel(game);
    }

    private void ShowCollectionsPanel(LibraryGame game)
    {
        var current = library.Get(game.Path);
        var membership = (current.Collections ?? []).ToList();
        var input = PanelTextBox("");
        OpenNativePanel("Collections · " + game.Name, "Collections are simple local labels shared with the rest of WinXotic.", body =>
        {
            AddPanelRow(body, "Collection name", input);
            body.Children.Add(PanelButton("Add to collection", "Type a name above, then add it", () =>
            {
                string value = input.Text.Trim();
                if (value.Length == 0) { Notify("Enter a collection name."); return; }
                if (membership.Contains(value, StringComparer.OrdinalIgnoreCase)) { Notify("Already in that collection."); return; }
                membership.Add(value);
                library.Save(game.Path, current with { Collections = membership.ToArray() });
                RefreshList(game.Path);
                ShowCollectionsPanel(game);
            }));
            AddPanelGroup(body, "Current collections");
            if (membership.Count == 0) body.Children.Add(PanelText("This game is not in any collection yet.", 16, "#A9CCEA"));
            foreach (string value in membership.ToArray())
            {
                string name = value;
                body.Children.Add(PanelButton("Remove from " + name, "", () =>
                {
                    membership.RemoveAll(item => item.Equals(name, StringComparison.OrdinalIgnoreCase));
                    library.Save(game.Path, current with { Collections = membership.ToArray() });
                    RefreshList(game.Path);
                    ShowCollectionsPanel(game);
                }));
            }
            body.Children.Add(PanelButton("Back to game options", "", OpenGameOptions));
            body.Children.Add(PanelButton("Close", "", CloseNativePanel));
        });
    }

    private void SetGamePowerProfile()
    {
        if (closed || launching || Current is not { } game) return;
        var entries = new List<PanelItem>
        {
            new("Use current profile", "Do not switch profiles when launching this game", () =>
            {
                library.Update(game with { Profile = null });
                RefreshList(game.Path);
                Notify("Power profile cleared.");
            })
        };
        foreach (var pair in Modes.GetDictonary())
        {
            int mode = pair.Key;
            string name = pair.Value;
            entries.Add(new PanelItem(name, "Apply this profile when launching " + game.Name, () =>
            {
                library.Update(game with { Profile = mode });
                RefreshList(game.Path);
                Notify("Power profile saved: " + name);
            }));
        }
        NativeMenu("Game power profile · " + game.Name, "Choose the profile applied when this game starts.", entries);
    }

    private void EditPlatform()
    {
        if (closed || launching || Current is not { } game) return;
        _ = EditPlatformAsync(game);
    }

    private async Task EditPlatformAsync(LibraryGame game)
    {
        var current = library.Get(game.Path);
        string? value = await InputAsync("Game platform", "Platform name for " + game.Name, "Platform", current.Platform);
        if (string.IsNullOrWhiteSpace(value) || closed) return;
        library.Save(game.Path, current with { Platform = value.Trim() });
        RefreshList(game.Path);
        Notify("Platform saved.");
    }

    private void EditActions()
    {
        if (closed || launching || Current is not { } game) return;
        if (game.Actions?.Any(action => action.Kind == LibraryActionKind.PlayStation) == true)
        {
            ShowInfoPanel("PlayStation console", "Manage the console address and profile in Exotic PlayStation.");
            return;
        }
        ShowActionsEditor(game, LibraryLauncher.Actions(game).ToList(), -1);
    }

    private void ShowActionsEditor(LibraryGame game, List<LibraryAction> actions, int selected)
    {
        LibraryAction? current = selected >= 0 && selected < actions.Count ? actions[selected] : null;
        var kind = current?.Kind ?? LibraryActionKind.Executable;
        if (kind == LibraryActionKind.PlayStation) kind = LibraryActionKind.Executable;
        var name = PanelTextBox(current?.Name ?? "");
        var target = PanelTextBox(current?.Target ?? "");
        var arguments = PanelTextBox(current?.Arguments ?? "");
        var working = PanelTextBox(current?.WorkingDirectory ?? "");
        var rom = PanelTextBox(current?.Rom ?? "");
        var tracked = PanelTextBox(current?.TrackingExecutable ?? "");
        OpenNativePanel("Launch actions · " + game.Name,
            "Define how this game starts. Editing writes to the library immediately.", body =>
        {
            AddPanelGroup(body, "Saved actions");
            if (actions.Count == 0) body.Children.Add(PanelText("No actions yet. Fill the fields and save one.", 16, "#A9CCEA"));
            for (int i = 0; i < actions.Count; i++)
            {
                int index = i;
                body.Children.Add(PanelButton("Edit: " + actions[i].Name, actions[i].Kind + " · " + actions[i].Target, () =>
                    ShowActionsEditor(game, actions, index)));
            }
            body.Children.Add(PanelButton("New action", "Clear the form for a new action", () => ShowActionsEditor(game, actions, -1)));
            body.Children.Add(PanelButton("Remove selected action", current == null ? "No saved action selected" : "Remove " + current.Name, () =>
            {
                if (current == null) return;
                actions.RemoveAt(selected);
                library.Update(game with { Actions = actions.ToArray() });
                RefreshList(game.Path);
                ShowActionsEditor(game, actions, -1);
            }, enabled: current != null));

            AddPanelGroup(body, "Action fields");
            AddPanelRow(body, "Name", name);
            WC.Button? kindButton = null;
            kindButton = PanelButton("Type: " + kind + " (click to change)", "Executable, Shortcut, Storefront, Emulator or TrustedScript", () =>
            {
                kind = (LibraryActionKind)(((int)kind + 1) % 5);
                if (kindButton != null)
                {
                    kindButton.Content = new WC.TextBlock
                    {
                        Text = "Type: " + kind + " (click to change)", FontSize = 19, Foreground = ColorOf("#F3FAFF"),
                        FontWeight = W.FontWeights.SemiBold
                    };
                }
            });
            body.Children.Add(kindButton);
            AddPanelRow(body, "Target executable or URL", target);
            body.Children.Add(PanelButton("Browse target executable…", "", () =>
            {
                using var picker = new OpenFileDialog { Filter = "Programs (*.exe)|*.exe|All files (*.*)|*.*", CheckFileExists = true };
                if (LibraryDialog.ShowPicker(host, picker) == DialogResult.OK) target.Text = picker.FileName;
            }));
            AddPanelRow(body, "Arguments", arguments);
            AddPanelRow(body, "Working directory", working);
            AddPanelRow(body, "ROM path (emulators)", rom);
            AddPanelRow(body, "Tracking executable (optional)", tracked);
            body.Children.Add(PanelButton("Save action", "Validate and save this launch action", () =>
            {
                var candidate = new LibraryAction(
                    string.IsNullOrWhiteSpace(name.Text) ? "Play" : name.Text.Trim(), kind, target.Text.Trim(),
                    arguments.Text, working.Text.Trim(), rom.Text.Trim(), tracked.Text.Trim());
                try
                {
                    if (string.IsNullOrWhiteSpace(candidate.Target)) throw new InvalidOperationException("Enter a target executable, shortcut or URL.");
                    LibraryLauncher.Build(candidate);
                }
                catch (Exception ex)
                {
                    Notify("Action is not valid: " + ex.Message);
                    return;
                }
                if (current != null) actions[selected] = candidate;
                else actions.Add(candidate);
                library.Update(game with { Actions = actions.ToArray() });
                RefreshList(game.Path);
                Notify("Launch action saved.");
                ShowActionsEditor(game, actions, current != null ? selected : actions.Count - 1);
            }));
            body.Children.Add(PanelButton("Done", "Return to game options", () =>
            {
                if (actions.Count > 0) library.Update(game with { Actions = actions.ToArray() });
                OpenGameOptions();
            }));
        });
    }

    private void RepairArtworkAsync(LibraryGame game) => _ = RepairArtworkInternalAsync(game);

    private async Task RepairArtworkInternalAsync(LibraryGame game)
    {
        if (closed || launching) return;
        if (!await ConfirmAsync("Repair artwork",
            "Check cached artwork and replace only unreadable images with a verified match? The old cache file will be retained.", "Repair artwork", "Cancel")) return;
        using var operation = CancellationTokenSource.CreateLinkedTokenSource(lifetime.Token);
        operation.CancelAfter(TimeSpan.FromSeconds(45));
        var token = operation.Token;
        int repaired = 0, invalid = 0;
        try
        {
            foreach (var kind in Enum.GetValues<CosmicArtwork.Kind>())
            {
                string path = CosmicArtwork.Slots(game.Path, kind);
                if (!File.Exists(path)) continue;
                using var decoded = await CosmicArtwork.ReadCachedAsync(game.Path, kind, token);
                if (decoded != null) continue;
                invalid++;
                var choices = await CosmicArtwork.SearchAsync(game.MetadataIdentity, game.Name, kind, true, token);
                foreach (var choice in choices)
                {
                    try
                    {
                        if (await CosmicArtwork.RepairInvalidAsync(path, choice.Source, token)) repaired++;
                        break;
                    }
                    catch (Exception ex) when (!token.IsCancellationRequested && ex is HttpRequestException or IOException or ArgumentException)
                    {
                        Logger.WriteLine("Artwork repair candidate failed: " + WinXoticHealth.Cause(ex));
                    }
                }
            }
            if (invalid > repaired)
                WinXoticHealth.Report("Artwork cache", "Action required", "Some unreadable artwork had no verified replacement");
            if (!closed)
            {
                RefreshMedia(game.Path);
                Notify(invalid == 0 ? "No unreadable artwork found." : $"Repaired {repaired} of {invalid} unreadable images.");
            }
        }
        catch (OperationCanceledException) when (closed || lifetime.IsCancellationRequested) { }
        catch (Exception ex)
        {
            WinXoticHealth.Report("Artwork cache", "Action required", WinXoticHealth.Cause(ex));
            Logger.Capture("Artwork cache repair", ex);
            if (!closed) Notify("Artwork repair stopped. See Health & Diagnostics.");
        }
    }

    private async Task MigrateTrailersAsync(bool undo)
    {
        if (closed || launching) return;
        if (migration != null || media.Busy || savingMicroTrailer) { Notify("Wait for current media work to finish."); return; }
        string root = TrailerDownload.Root;
        string prompt = undo ? "Restore paths from the last migration? Copies will be retained." :
            $"Copy assigned local MP4, M4V and WMV files, including previous versions, to {root}?\nOriginal files stay in place. A successful migration replaces the previous undo record.";
        if (!await ConfirmAsync("Trailer paths", prompt, undo ? "Restore paths" : "Copy trailers", "Cancel")) return;
        if (migration != null || media.Busy || savingMicroTrailer || closed) return;
        using var operation = CancellationTokenSource.CreateLinkedTokenSource(lifetime.Token);
        migration = operation;
        var progress = new Progress<int>(count =>
        {
            if (!closed && migration == operation) Notify($"Trailer migration: {count} titles prepared");
        });
        try
        {
            string result;
            if (undo)
            {
                int restored = await Task.Run(() => TrailerMigration.UndoAsync(library, operation.Token), operation.Token);
                result = restored == 0 ? "No migration to undo." : $"Restored paths for {restored} titles.";
            }
            else
            {
                var report = await Task.Run(() => TrailerMigration.CopyAsync(library, root, operation.Token, progress), operation.Token);
                result = $"{report.Titles} titles updated. {report.Copied} files copied ({report.Bytes / 1048576d:N1} MiB), {report.Reused} reused, {report.Skipped} unavailable or unsupported.";
            }
            if (!closed) { RefreshList(Current?.Path); Notify(result); }
        }
        catch (OperationCanceledException) when (operation.IsCancellationRequested)
        { if (!closed) Notify("Migration canceled. Completed copies were retained."); }
        catch (Exception ex) when (ex is IOException or InvalidDataException or UnauthorizedAccessException or
            System.Text.Json.JsonException or ArgumentException or InvalidOperationException or NotSupportedException)
        { if (!closed) Notify(ex.Message); }
        finally { migration = null; }
    }

    private async Task ManageStorageAsync()
    {
        if (closed || launching) return;
        if (migration != null || media.Busy || savingMicroTrailer) { Notify("Wait for media work before clearing unused cache."); return; }
        var token = lifetime.Token;
        try
        {
            var files = await Task.Run(TrailerDownload.StorageSnapshot, token);
            if (closed) return;
            var retained = library.RetainedTrailers();
            var unused = files.Where(entry => entry.Managed && !retained.Contains(entry.File)).ToArray();
            string summary = $"{files.Sum(entry => entry.Bytes) / 1048576d:N1} MiB used in {TrailerDownload.Root}. " +
                $"{unused.Sum(entry => entry.Bytes) / 1048576d:N1} MiB reclaimable.";
            if (unused.Length == 0) { ShowInfoPanel("Media storage", summary); return; }
            if (!await ConfirmAsync("Media storage", summary + $"\n\nClear {unused.Length} unused trailer files?", "Clear unused files", "Cancel")) return;
            if (migration != null || media.Busy || savingMicroTrailer) { Notify("Wait for media work before clearing unused cache."); return; }
            int cleared = await Task.Run(() => TrailerDownload.ClearApproved(library, unused, token), token);
            if (!closed) Notify($"Cleared {cleared} unused trailer files. Preserved {unused.Length - cleared} since review.");
        }
        catch (OperationCanceledException) when (token.IsCancellationRequested) { }
        catch (Exception ex) { if (!closed) Notify(ex.Message); }
    }

    // ---------- Import games ----------

    private void OpenImportDialog()
    {
        if (closed || launching) return;
        OpenNativePanel("Import games", "Use the original WinXotic importers. Existing library entries and saves are kept.", body =>
        {
            void Item(string label, string hint, Action run) => body.Children.Add(PanelButton(label, hint, () =>
            {
                CloseNativePanel();
                run();
            }));
            Item("Add a Windows executable…", "Choose one .exe and add it to the library", AddGame);
            Item("Scan PC, Steam and recompiled games", "Find installed Steam games and executables automatically", () => _ = ScanAndImportAsync(token => LibraryImport.ScanSteam(token), "Steam library"));
            Item("Scan a folder for Windows games…", "Choose a folder and import executables found inside", () => _ = ScanFolderAsync());
            Item("Add ROM file…", "Choose a ROM and its emulator", () => _ = AddRomAsync(false));
            Item("Scan ROM folder…", "Choose a ROM folder and its emulator", () => _ = AddRomAsync(true));
            Item("Rescan saved ROM folders", "Repeat your previously saved emulator scans", () => _ = RescanSavedAsync());
            Item("Import Playnite JSON export…", "Optional: import games listed in a Playnite JSON export", () => _ = ImportPlayniteJsonAsync());
            Item("Close", "", CloseNativePanel);
        });
    }

    private void AddGame()
    {
        if (closed || launching) return;
        using var picker = new OpenFileDialog
        {
            Filter = "Windows executables (*.exe)|*.exe", CheckFileExists = true, RestoreDirectory = true
        };
        if (LibraryDialog.ShowPicker(host, picker) != DialogResult.OK) return;
        var imported = library.Import([new LibraryGame(picker.FileName, null, null)]);
        if (imported.Count == 0) { Notify("That game is already in your library."); return; }
        media.Enqueue(imported, AppConfig.IsNotFalse("cosmic_metadata_auto"), AppConfig.IsNotFalse("cosmic_trailer_auto_download"));
        RefreshList(imported[0].Path);
        Notify("Added " + imported[0].Name);
    }

    private async Task ScanFolderAsync()
    {
        if (closed || launching) return;
        using var picker = new FolderBrowserDialog { Description = "Choose the folder containing your Windows games" };
        if (LibraryDialog.ShowPicker(host, picker) != DialogResult.OK) return;
        string folder = picker.SelectedPath;
        await ScanAndImportAsync(token => LibraryImport.ScanExecutables(folder, token), "Folder scan");
    }

    private async Task ScanAndImportAsync(Func<CancellationToken, IEnumerable<ImportedGame>> scan, string label)
    {
        if (closed || launching) return;
        using var cts = CancellationTokenSource.CreateLinkedTokenSource(lifetime.Token);
        ShowProgressPanel("Import games", label + " · scanning for new games", "Scanning…", cts);
        ImportedGame[] items;
        try
        {
            items = await Task.Run(() => scan(cts.Token).DistinctBy(row => row.Game.Path, StringComparer.OrdinalIgnoreCase)
                .Take(3001).OrderBy(row => row.Game.Name, StringComparer.CurrentCultureIgnoreCase).ToArray(), cts.Token);
        }
        catch (OperationCanceledException) { if (!closed) CloseNativePanel(); return; }
        catch (Exception ex) { if (!closed) ShowInfoPanel("Import games", "Scan failed: " + ex.Message); return; }
        if (closed) return;
        if (items.Length == 0) { ShowInfoPanel("Import games", label + " found no games."); return; }
        UpdatePanelStatus($"Found {items.Length} matches. Checking for duplicates and importing…");
        int before = library.Games().Count;
        await ImportCandidatesAsync(items);
        if (closed) return;
        int added = Math.Max(0, library.Games().Count - before);
        CloseNativePanel();
        ShowInfoPanel("Import games", $"{label} found {items.Length} matches. Imported {added} new games" + (items.Length > 3000 ? " (limited to the first 3,000 matches)." : "."));
    }

    private async Task RescanSavedAsync()
    {
        if (closed || launching) return;
        var scans = LibraryImport.SavedScans();
        if (scans.Length == 0) { ShowInfoPanel("Rescan ROM folders", "No saved ROM scans were found. Use Scan ROM folder to create one."); return; }
        await ScanAndImportAsync(token => scans.SelectMany(scan => LibraryImport.ScanRoms(scan, token)), "Saved ROM scans");
    }

    private async Task ImportPlayniteJsonAsync()
    {
        if (closed || launching) return;
        using var picker = new OpenFileDialog { Filter = "Playnite JSON export (*.json)|*.json", CheckFileExists = true };
        if (LibraryDialog.ShowPicker(host, picker) != DialogResult.OK) return;
        string path = picker.FileName;
        await ScanAndImportAsync(token => LibraryImport.ReadPlayniteExport(path, token), "Playnite JSON export");
    }

    private async Task AddRomAsync(bool folder)
    {
        if (closed || launching) return;
        string source;
        if (folder)
        {
            using var picker = new FolderBrowserDialog { Description = "Choose the folder containing your ROMs" };
            if (LibraryDialog.ShowPicker(host, picker) != DialogResult.OK) return;
            source = picker.SelectedPath;
        }
        else
        {
            using var picker = new OpenFileDialog { Title = "Choose the game ROM", Filter = "Game files (*.*)|*.*", CheckFileExists = true };
            if (LibraryDialog.ShowPicker(host, picker) != DialogResult.OK) return;
            source = picker.FileName;
        }
        string directory = folder ? source : Path.GetDirectoryName(source)!;
        using var emulatorPicker = new OpenFileDialog { Title = "Choose the emulator executable", Filter = "Emulator executables (*.exe)|*.exe", CheckFileExists = true };
        if (LibraryDialog.ShowPicker(host, emulatorPicker) != DialogResult.OK) return;
        string executable = emulatorPicker.FileName;
        using var cts = CancellationTokenSource.CreateLinkedTokenSource(lifetime.Token);
        ShowProgressPanel("Add ROM", "Reading emulator capabilities…", "Inspecting emulator…", cts);
        EmulatorScan profile;
        try
        {
            if (EmulatorProfiles.IsRetroArch(executable))
            {
                var profiles = await Task.Run(() => EmulatorProfiles.DiscoverRetroArchCores(executable, directory, cts.Token), cts.Token);
                if (closed) return;
                if (profiles.Length == 0)
                {
                    CloseNativePanel();
                    ShowInfoPanel("Add ROM", "No installed RetroArch core definitions were found. Install the core and its info file in RetroArch, then try again.");
                    return;
                }
                CloseNativePanel();
                string? chosenLabel = await ChooseAsync("Choose a RetroArch core", "Installed RetroArch cores",
                    "Select the core and platform for these ROMs.", profiles.Select(p => p.Platform + " · " + p.Name).ToArray());
                if (chosenLabel == null || closed) return;
                profile = profiles.First(item => item.Platform + " · " + item.Name == chosenLabel);
            }
            else
            {
                var resolved = await Task.Run(() => folder ? LibraryImport.ResolveScan(executable, directory) : LibraryImport.PreferredScan(executable, directory), cts.Token);
                if (resolved == null) { CloseNativePanel(); ShowInfoPanel("Add ROM", "The selected emulator could not be configured automatically."); return; }
                profile = resolved;
            }
        }
        catch (OperationCanceledException) { if (!closed) CloseNativePanel(); return; }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or ArgumentException or InvalidOperationException or System.Text.Json.JsonException)
        {
            if (!closed) { CloseNativePanel(); ShowInfoPanel("Add ROM", ex.Message); }
            return;
        }
        if (closed) return;
        bool confirmed = await ConfirmAsync("Import ROMs", $"Import from {Path.GetFileName(Path.TrimEndingDirectorySeparator(source))} with {profile.Name}?\n\nPlatform: {profile.Platform}\n{(folder ? "Subfolders are included." : "This ROM will be added.")}", "Import", "Cancel");
        if (!confirmed || closed) return;
        using var runCts = CancellationTokenSource.CreateLinkedTokenSource(lifetime.Token);
        var status = new WC.TextBlock { FontSize = 16, Foreground = ColorOf("#A9CCEA"), TextWrapping = W.TextWrapping.Wrap };
        ShowProgressPanel("Importing ROMs", profile.Name + " · " + Path.GetFileName(Path.TrimEndingDirectorySeparator(source)), "Starting ROM import…", runCts, status);
        var progress = new Progress<RomImportProgress>(p =>
        {
            string text = $"{p.Operation} · {p.Examined:N0} files checked · {p.Discovered:N0} ROMs found\n{p.Imported:N0} imported · {p.Duplicates:N0} duplicates · {p.Unsupported:N0} other files skipped · {p.Failed:N0} failed";
            status.Text = text;
            UpdatePanelStatus(p.Operation);
        });
        try
        {
            var result = await Task.Run(() => RomImport.RunAsync(source, executable, folder, profile, progress, runCts.Token), runCts.Token);
            if (closed) return;
            if (result.Games.Length > 0)
            {
                media.Enqueue(result.Games, AppConfig.IsNotFalse("cosmic_metadata_auto"), AppConfig.IsNotFalse("cosmic_trailer_auto_download"), start: false);
                RefreshList(result.Games[0].Path);
                media.ResumeWork();
            }
            CloseNativePanel();
            var text = $"{result.Progress.Operation} · {result.Progress.Discovered:N0} ROMs found · {result.Progress.Imported:N0} imported · {result.Progress.Duplicates:N0} duplicates · {result.Progress.Unsupported:N0} skipped · {result.Progress.Failed:N0} failed";
            if (!string.IsNullOrWhiteSpace(result.Error)) text += "\n" + result.Error;
            ShowInfoPanel("ROM import", text.Trim());
        }
        catch (OperationCanceledException) { if (!closed) CloseNativePanel(); }
        catch (Exception ex) { if (!closed) ShowInfoPanel("ROM import", "ROM import failed: " + ex.Message); }
    }

    // ---------- Manual trailer fallbacks ----------

    private async Task SearchSteamTrailersAsync(LibraryGame game)
    {
        if (closed || launching) return;
        using var cts = CancellationTokenSource.CreateLinkedTokenSource(lifetime.Token);
        ShowProgressPanel("Search Steam trailers", "Checking for an official Steam match for " + game.Name, "Searching Steam…", cts);
        LibraryMetadataProviders.SteamTrailerLookup lookup;
        try { lookup = await LibraryMetadataProviders.FindSteamTrailersDetailedAsync(game, cts.Token); }
        catch (OperationCanceledException) { if (!closed) CloseNativePanel(); return; }
        catch (Exception ex) { if (!closed) ShowInfoPanel("Search Steam trailers", ex.Message); return; }
        if (closed) return;
        CloseNativePanel();
        var choices = lookup.Trailers;
        if (choices.Length == 0)
        {
            bool askYt = await ConfirmAsync("Steam trailer search", lookup.Message + " Try automatic YouTube import instead?", "Import YouTube trailer", "Close");
            if (askYt && !closed) _ = RunYouTubeTrailerAsync(game, false);
            return;
        }
        var entries = choices.Select(item =>
        {
            var choice = item;
            return new PanelItem(choice.Name, "Steam App " + choice.AppId + " · " + choice.Source.Host, () => QueueAssignment(game, choice.Source));
        }).ToList();
        entries.Add(new PanelItem("Import best Steam trailer automatically", "No manual selection needed", () => _ = RunTrailerImportAsync(game, "steam", false)));
        entries.Add(new PanelItem("Search web instead", "", () => OpenTrailerSearch(game)));
        entries.Add(new PanelItem("Cancel", "", () => { }));
        NativeMenu("Steam trailers · " + game.Name, "Choose an official Steam trailer to download locally.", entries);
    }

    private async Task SearchYouTubeAsync(LibraryGame game)
    {
        if (closed || launching) return;
        using var cts = CancellationTokenSource.CreateLinkedTokenSource(lifetime.Token);
        ShowProgressPanel("Search YouTube trailers", "Searching for " + game.Name, "Searching YouTube…", cts);
        YouTubeTrailerSearch.Candidate[] candidates;
        try { candidates = await YouTubeTrailerSearch.FindAsync(TrailerQuery(game), cts.Token); }
        catch (OperationCanceledException) { if (!closed) CloseNativePanel(); return; }
        catch (Exception ex)
        {
            string cause = WinXoticHealth.Cause(ex);
            WinXoticHealth.Report("YouTube search", "Degraded", cause);
            Logger.Capture("YouTube candidate search", ex);
            if (!closed) ShowInfoPanel("Search YouTube trailers", ex.Message + " Browser search is also available.");
            return;
        }
        if (closed) return;
        CloseNativePanel();
        if (candidates.Length == 0)
        {
            bool web = await ConfirmAsync("Search YouTube trailers", "No YouTube results were found. Search online in the browser instead?", "Search online", "Close");
            if (web && !closed) OpenTrailerSearch(game);
            return;
        }
        var meta = library.Get(game.Path).Metadata;
        bool replace = OfflineTrailer.Available(meta?.LocalVideo);
        var entries = candidates.Take(10).Select(candidate =>
        {
            var choice = candidate;
            string hint = choice.Channel + (choice.Duration is double seconds ? $" · {TimeSpan.FromSeconds(seconds):m\\:ss}" : "");
            return new PanelItem(choice.Title, hint, () => OpenYouTubeCandidatePanel(game, choice, replace));
        }).ToList();
        entries.Add(new PanelItem("Search online", "", () => OpenTrailerSearch(game)));
        entries.Add(new PanelItem("Cancel", "", () => { }));
        NativeMenu("YouTube trailers · " + game.Name, "Manual fallback: preview a result and confirm it matches this game.", entries);
    }

    private async Task EnterYouTubeLinkAsync(LibraryGame game)
    {
        if (closed || launching) return;
        string initial = YouTubeTrailerSearch.WatchUri(library.Get(game.Path).Metadata?.Trailer)?.AbsoluteUri ?? "";
        string? value = await InputAsync("Associate YouTube trailer", "Save an online link without downloading (optional fallback).", "YouTube watch URL", initial);
        if (string.IsNullOrWhiteSpace(value) || closed) return;
        var link = YouTubeTrailerSearch.WatchUri(value.Trim());
        if (link == null) { ShowInfoPanel("YouTube link", "Enter a valid YouTube watch or share link."); return; }
        await SaveYouTubeLinkAsync(game, link);
    }

    private async Task SaveYouTubeLinkAsync(LibraryGame game, Uri link)
    {
        if (closed || launching) return;
        var state = library.Get(game.Path);
        var metadata = state.Metadata ?? new();
        if (!string.IsNullOrWhiteSpace(metadata.Trailer) && metadata.Trailer != link.AbsoluteUri)
        {
            if (!await ConfirmAsync("Replace trailer link", "Replace the saved trailer link? Local media will be kept.", "Replace link", "Cancel")) return;
        }
        var token = lifetime.Token;
        try
        {
            if (!await YouTubeTrailerSearch.IsPublicVideoAsync(link, token))
            {
                ShowInfoPanel("YouTube link", "YouTube did not report an available public or unlisted video.");
                return;
            }
            token.ThrowIfCancellationRequested();
            if (closed) return;
            state = library.Get(game.Path);
            library.Save(game.Path, state with { Metadata = (state.Metadata ?? new()).WithTrailer(link.AbsoluteUri, false) });
            RefreshMedia(game.Path);
            Notify("YouTube link verified and saved. Use Download and assign from Game Options to download it.");
        }
        catch (OperationCanceledException) when (token.IsCancellationRequested) { }
        catch (Exception ex) when (ex is HttpRequestException or IOException or OperationCanceledException or System.Text.Json.JsonException)
        {
            Logger.Capture("Verify YouTube trailer link", ex);
            if (!closed) ShowInfoPanel("YouTube link", "YouTube verification failed. Existing media was kept.");
        }
    }

    private void EnterTrailerUrl(LibraryGame game, bool replace)
    {
        if (closed || launching) return;
        if (replace)
        {
            var entries = new PanelItem[]
            {
                new("Choose a local video…", "Attach a video file you own", () => _ = RunLocalTrailerAsync(game, true)),
                new("Download from HTTPS URL…", "Fallback for a permitted trailer address", () => _ = EnterTrailerUrlInputAsync(game, true)),
                new("Back", "", () => OpenGameOptions())
            };
            NativeMenu("Replace trailer · " + game.Name, "Replace the current trailer with a local video or a permitted HTTPS link.", entries,
                onBack: () => OpenGameOptions());
            return;
        }
        _ = EnterTrailerUrlInputAsync(game, false);
    }

    private async Task EnterTrailerUrlInputAsync(LibraryGame game, bool replace)
    {
        string? value = await InputAsync(replace ? "Replace trailer" : "Add trailer URL",
            "Enter an HTTPS link for a video you have permission to download.", "Authorized HTTPS trailer URL", "");
        if (string.IsNullOrWhiteSpace(value) || closed) return;
        if (!Uri.TryCreate(value.Trim(), UriKind.Absolute, out var parsed) || parsed.Scheme != Uri.UriSchemeHttps)
        {
            ShowInfoPanel("Trailer URL", "Enter a valid HTTPS trailer address.");
            return;
        }
        QueueAssignment(game, parsed);
    }

    private async void QueueAssignment(LibraryGame game, Uri source)
    {
        if (source.Scheme != Uri.UriSchemeHttps || source.UserInfo.Length != 0)
        {
            ShowInfoPanel("Download and Assign", "Use an HTTPS video link without credentials.");
            return;
        }
        string? choice = await ChooseAsync("Download and Assign",
            "Download from " + source.Host,
            $"Download from {source.Host} only with permission. Micro creates an edited clip. Choose a slot to replace; the other slot, saved link and original files are kept.",
            "Full trailer", "Micro clip", "Cancel");
        if (choice == null || choice == "Cancel" || closed) return;
        bool isFull = choice == "Full trailer";
        bool allowed = await ConfirmAsync("Permission required",
            $"Only continue if you have permission from {source.Host} and the rights holder. Download this video locally for offline playback and create {(isFull ? "a full trailer" : "a micro clip")}?",
            "Confirm and download", "Cancel");
        if (!allowed || closed) return;
        var consent = new TrailerPermission(OfflineTrailer.Fingerprint(source), !isFull, Rights: true, Platform: true);
        if (media.Enqueue([game], false, isFull, true, source.AbsoluteUri, micro: !isFull, permission: consent))
            Notify(isFull ? "Offline full trailer queued." : "Offline micro clip queued.");
    }

    private async Task<string?> InputAsync(string title, string subtitle, string label, string initial)
    {
        var completion = new TaskCompletionSource<string?>(TaskCreationOptions.RunContinuationsAsynchronously);
        var box = PanelTextBox(initial);
        void Finish(string? value)
        {
            if (completion.Task.IsCompleted) return;
            completion.TrySetResult(value);
            CloseNativePanel();
        }
        OpenNativePanel(title, subtitle, body =>
        {
            body.Children.Add(PanelText(label, 15, "#A9CCEA"));
            body.Children.Add(box);
            box.KeyDown += (_, e) => { if (e.Key == WIn.Key.Enter) { Finish(box.Text); e.Handled = true; } };
            var row = new WC.WrapPanel { Margin = new W.Thickness(0, 12, 0, 0) };
            var save = SmallButton("Save", () => Finish(box.Text));
            save.MinWidth = 150;
            save.Margin = new W.Thickness(0, 0, 10, 0);
            var cancel = SmallButton("Cancel", () => Finish(null));
            cancel.MinWidth = 150;
            row.Children.Add(save);
            row.Children.Add(cancel);
            body.Children.Add(row);
        }, "", () => Finish(null));
        _ = Dispatcher.InvokeAsync(() => { box.Focus(); box.SelectAll(); }, WTh.DispatcherPriority.Input);
        return await completion.Task;
    }

    // ---------- Microtrailer helpers ----------

    private async Task<TrailerDownload.Segment?> PickSegmentAsync()
    {
        var start = PanelTextBox("0");
        var length = PanelTextBox(Math.Clamp(AppConfig.Get("cosmic_micro_seconds", 6), 5, 10).ToString());
        var completion = new TaskCompletionSource<TrailerDownload.Segment?>(TaskCreationOptions.RunContinuationsAsynchronously);
        void Finish(TrailerDownload.Segment? value)
        {
            if (completion.Task.IsCompleted) return;
            completion.TrySetResult(value);
            CloseNativePanel();
        }
        OpenNativePanel("Clip micro trailer", "Choose the segment used for the preview.", body =>
        {
            AddPanelRow(body, "Start in seconds (0 to 86400)", start);
            AddPanelRow(body, "Duration in seconds (1 to 30)", length);
            var save = SmallButton("Save clip", () =>
            {
                if (!double.TryParse(start.Text.Trim(), System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out double s) ||
                    !double.TryParse(length.Text.Trim(), System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out double l) ||
                    s < 0 || s > 86400 || l < 1 || l > 30)
                {
                    Notify("Enter a start between 0 and 86400 and a duration between 1 and 30 seconds.");
                    return;
                }
                Finish(new TrailerDownload.Segment(s, l));
            });
            save.HorizontalAlignment = W.HorizontalAlignment.Left;
            save.MinWidth = 160;
            body.Children.Add(save);
        }, "", () => Finish(null));
        return await completion.Task;
    }

    private async Task SaveMicroTrailerAsync(LibraryGame game, bool generate, bool manual = false)
    {
        if (savingMicroTrailer || closed || launching) return;
        savingMicroTrailer = true;
        var token = lifetime.Token;
        try
        {
            var existing = library.Get(game.Path).Metadata;
            string? input = existing?.LocalVideo;
            if (generate)
            {
                if (!File.Exists(input)) { ShowInfoPanel("Micro trailer", "No full trailer file is available for " + game.Name + "."); return; }
                if (!await ConfirmAsync("Generate micro trailer",
                    "Generate a preview only if the platform and rights holder authorize editing this video. Continue?", "Generate microtrailer", "Cancel")) return;
            }
            else
            {
                using var picker = new OpenFileDialog { Filter = "Video files|*.mp4;*.m4v;*.wmv;*.mov;*.mkv;*.webm", CheckFileExists = true };
                if (LibraryDialog.ShowPicker(host, picker) != DialogResult.OK) return;
                input = picker.FileName;
            }
            var selection = manual ? await PickSegmentAsync() : null;
            if (manual && selection == null) return;
            Notify(generate ? "Generating micro trailer…" : "Checking micro trailer…");
            using var timeout = CancellationTokenSource.CreateLinkedTokenSource(token);
            timeout.CancelAfter(TimeSpan.FromMinutes(2));
            string target = await Task.Run(() => TrailerDownload.CreateMicroTrailerAsync(game.Path, input!, generate, timeout.Token, selection), timeout.Token);
            token.ThrowIfCancellationRequested();
            if (closed) return;
            library.AssignTrailer(game.Path, existing, target, true, derivedFromFull: generate);
            WinXoticHealth.Report("Micro trailers", "Healthy", "Video decoded and association committed");
            RefreshMedia(game.Path);
            RefreshList(game.Path);
            Notify("Micro trailer saved.");
        }
        catch (OperationCanceledException) when (token.IsCancellationRequested) { }
        catch (Exception ex)
        {
            WinXoticHealth.Report("Micro trailers", "Action required", WinXoticHealth.Cause(ex));
            Logger.Capture("Micro trailer import or generation", ex);
            if (!closed) Notify(ex is OperationCanceledException ? "Micro trailer operation timed out." : ex.Message);
        }
        finally { savingMicroTrailer = false; }
    }

    private async Task RemoveGameAsync(LibraryGame game)
    {
        if (closed || launching) return;
        bool confirmed = await ConfirmAsync("Remove game",
            $"Remove {game.Name} from the library? Game files and saves are kept.", "Remove from library", "Cancel");
        if (!confirmed || closed) return;
        try
        {
            library.RemoveFromCatalog(game.Path);
            media.Cancel(game.Path);
            Notify("Removed " + game.Name + " from the library. Files and saves are kept.");
            if (!closed) RefreshList(null);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            Logger.Capture("Remove library entry", ex);
            Notify("The library entry could not be removed. See Health & Diagnostics.");
        }
    }
}
