using System.Diagnostics;
using GHelper.UI;
using W = System.Windows;
using WC = System.Windows.Controls;
using WCP = System.Windows.Controls.Primitives;
using WIn = System.Windows.Input;

namespace GHelper.Library;

// Remaining original WinXotic services bound to the Genesis interface: favorites, import commit,
// launch pipeline, fallback links and controller routing. Dialogs are native Genesis panels.
internal partial class GenesisFullscreenView
{
    private void ToggleFavorite()
    {
        if (closed || launching || Current is not { } game) return;
        var state = library.Get(game.Path);
        library.Save(game.Path, state with { Favorite = !state.Favorite });
        RefreshList(game.Path);
        Notify(state.Favorite ? "Removed favorite: " + game.Name : "Favorite: " + game.Name);
    }

    private async Task ImportCandidatesAsync(IEnumerable<ImportedGame> candidates)
    {
        if (closed || launching) return;
        var token = lifetime.Token;
        var requested = candidates.ToArray();
        if (requested.Length == 0) return;
        var existing = library.Games().ToArray();
        ImportedGame[] selected;
        try
        {
            Notify("Checking for duplicate games…");
            selected = await Task.Run(() => RomDuplicates.SkipCopies(requested, existing, token), token);
        }
        catch (OperationCanceledException) when (token.IsCancellationRequested) { return; }
        if (closed || token.IsCancellationRequested) return;
        var formats = selected.GroupBy(item => item.Game.Path, StringComparer.OrdinalIgnoreCase)
            .ToDictionary(group => group.Key, group => group.First(), StringComparer.OrdinalIgnoreCase);
        var imported = library.Import(formats.Values.Select(item => item.Game));
        foreach (var game in imported)
        {
            var state = library.Get(game.Path);
            var item = formats[game.Path];
            library.Save(game.Path, state with
            {
                Platform = item.Platform,
                Metadata = item.Metadata ?? state.Metadata,
                LastPlayed = item.LastPlayed ?? state.LastPlayed
            });
        }
        media.Enqueue(imported, AppConfig.IsNotFalse("cosmic_metadata_auto"),
            AppConfig.IsNotFalse("cosmic_trailer_auto_download"), start: false);
        if (!closed) { RefreshList(imported.Count > 0 ? imported[0].Path : Current?.Path); media.ResumeWork(); }
        Notify(imported.Count > 0 ? $"Imported {imported.Count} games." : "No new games to import.");
        foreach (var game in imported)
        {
            if (closed || token.IsCancellationRequested) return;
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
            catch (Exception ex) { Logger.WriteLine("Import artwork: " + ex.GetType().Name); }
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
                    if (closed || token.IsCancellationRequested) return;
                    library.AssignTrailer(game.Path, before, target, micro);
                }
                catch (OperationCanceledException) when (token.IsCancellationRequested) { return; }
                catch (Exception ex) { Logger.WriteLine("Import trailer: " + ex.GetType().Name); }
            }
            if (!closed) RefreshMedia(game.Path);
        }
    }

    private string TrailerQuery(LibraryGame game) =>
        YouTubeTrailerSearch.Query(game, library.Get(game.Path));

    private void OpenTrailerLink(Uri uri)
    {
        try
        {
            if (media == null || closed) return;
            StopMovie(false);
            Process.Start(new ProcessStartInfo(uri.AbsoluteUri) { UseShellExecute = true })?.Dispose();
        }
        catch (System.ComponentModel.Win32Exception ex) { Notify(ex.Message); }
    }

    private void OpenTrailerSearch(LibraryGame game)
    {
        try
        {
            string query = Uri.EscapeDataString(TrailerQuery(game));
            OpenTrailerLink(new Uri("https://www.youtube.com/results?search_query=" + query));
        }
        catch (Exception ex) { Notify(ex.Message); }
    }

    private void RemoveOfflineTrailer(LibraryGame game, bool micro)
    {
        try
        {
            media.Cancel(game.Path);
            library.AssignTrailer(game.Path, library.Get(game.Path).Metadata, "", micro);
            if (!closed) { RefreshMedia(game.Path); Notify("Offline association removed. Cached files kept."); }
        }
        catch (Exception ex) { if (!closed) Notify(ex.Message); }
    }

    private async Task RestoreTrailerAsync(LibraryGame game, bool micro)
    {
        if (savingMicroTrailer || closed || launching) return;
        savingMicroTrailer = true;
        try
        {
            var before = library.Get(game.Path).Metadata;
            string? file = micro ? before?.PreviousMicro : before?.PreviousFull;
            using var timeout = CancellationTokenSource.CreateLinkedTokenSource(lifetime.Token);
            timeout.CancelAfter(TimeSpan.FromMinutes(1));
            if (!OfflineTrailer.Available(file) || !await TrailerDownload.IsPlayableAsync(file!, micro, timeout.Token))
                throw new IOException("Previous trailer is missing or could not be decoded.");
            timeout.Token.ThrowIfCancellationRequested();
            if (closed) return;
            library.AssignTrailer(game.Path, before, file!, micro, restore: true);
            RefreshMedia(game.Path);
            RefreshList(game.Path);
            Notify("Previous trailer restored.");
        }
        catch (OperationCanceledException) when (lifetime.IsCancellationRequested) { }
        catch (Exception ex) { if (!closed) Notify(ex.Message); }
        finally { savingMicroTrailer = false; }
    }

    private void HideForGameplay()
    {
        var top = host.TopLevel ? null : host.Parent?.FindForm();
        host.Hide();
        if (top != null && top != host) top.Hide();
    }

    private void ShowAfterGameplay()
    {
        var top = host.TopLevel ? null : host.Parent?.FindForm();
        if (top != null && top != host && !top.IsDisposed)
        {
            top.Show();
            top.Activate();
        }
        if (!host.IsDisposed)
        {
            host.Show();
            host.Activate();
        }
    }

    private async Task LaunchSelectedAsync()
    {
        if (closed || launching || launchPending || Current is not { } game) return;
        string claim = "game:" + game.Path;
        if (!LibraryLauncher.TryClaimLaunch(claim)) return;
        launchPending = true;
        try { await LaunchSelectedCoreAsync(game); }
        finally
        {
            launchPending = false;
            LibraryLauncher.ReleaseLaunch(claim);
        }
    }

    private async Task LaunchSelectedCoreAsync(LibraryGame game)
    {
        if (closed || launching) return;
        var actions = LibraryLauncher.Actions(game);
        if (actions.Count == 0)
        {
            Notify("No launch action is available for " + game.Name + ". Use Options > Launch actions.");
            return;
        }
        LibraryAction? action;
        if (actions.Count == 1) action = actions[0];
        else
        {
            var labels = actions.Select((item, index) => $"{index + 1}. {item.Name} ({item.Kind})").ToArray();
            string? selected = await ChooseAsync("Launch " + game.Name, "Choose a launch action", "Select how to start this game.", labels);
            if (selected == null || closed) return;
            int index = Array.IndexOf(labels, selected);
            if (index < 0) return;
            action = actions[index];
        }
        if (action.Kind == LibraryActionKind.TrustedScript && !await ConfirmAsync("Launch script",
                $"Run this trusted script?\n\n{action.Target}", "Run script", "Cancel")) return;
        bool playStation = action.Kind == LibraryActionKind.PlayStation;
        if (playStation && BackgroundActivity.Streaming)
        {
            Notify("Disconnect the current stream before opening another.");
            return;
        }
        if (closed || launching) return;
        var saveMapping = ExoticSaveSync.Get(game.Path);
        if (saveMapping != null && ExoticSaveSync.Available && AppConfig.IsNotFalse(ExoticSaveSync.Before))
        {
            launching = true;
            try { await ExoticSaveSync.SyncAsync(game.Path, lifetime.Token); }
            catch (OperationCanceledException) when (lifetime.IsCancellationRequested) { return; }
            catch (Exception ex) when (ex is IOException or InvalidDataException or OperationCanceledException or HttpRequestException or InvalidOperationException or
                UnauthorizedAccessException or ArgumentException or System.Text.Json.JsonException or System.Xml.XmlException or KeyNotFoundException)
            {
                if (closed) { launching = false; return; }
                WinXoticHealth.Failure("Save Sync", ex);
                launching = false;
                if (!await ConfirmAsync("Save Sync",
                        ex.Message + Environment.NewLine + "Play with the local save and skip synchronization for this session?", "Play offline", "Cancel"))
                { if (!closed) { launching = false; media.Suspend(false); } return; }
                saveMapping = null;
            }
            finally { launching = false; }
            if (closed) return;
        }
        if (!ExoticSaveSync.TryEnterGame())
        {
            ShowInfoPanel("Save Sync", "Wait for the current save transfer to finish and launch again.");
            return;
        }
        launching = true;
        MediaDependencies.Gameplay = true;
        bool saveGameActive = true;
        media.Suspend(true);
        StopShelf();
        StopMovie(false);
        playButton!.IsEnabled = false;
        var watch = Stopwatch.StartNew();
        var token = lifetime.Token;
        try
        {
            Notify("Launching " + game.Name + "…");
            var previous = await Task.Run(() => LibraryLauncher.ExistingProcessIds(action.TrackingExecutable), token);
            using var display = new GHelper.Streaming.PlayStationDeviceLease(playStation, useProfile: !game.Profile.HasValue);
            using var process = await Task.Run(() => LibraryLauncher.Start(action), token);
            if (playStation && process != null)
                BackgroundActivity.BeginStream(process, playStation: true, profile: action.Console?.Profile);
            try
            {
                if (closed) return;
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
                    SuppressHudReturn();
                    host.Close();
                    return;
                }
                HideForGameplay();
                using var quickResume = action.Kind is LibraryActionKind.Executable or LibraryActionKind.Emulator or LibraryActionKind.Storefront
                    ? QuickResumeSession.Track(game.Name, observed, action.Kind == LibraryActionKind.Emulator ? game.Path : null) : null;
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
                    Notify("Save Sync · " + ex.Message);
                }
                if (!closed)
                {
                    ShowAfterGameplay();
                    RefreshList(game.Path);
                }
            }
            finally { if (playStation && process != null) BackgroundActivity.EndStream(process); }
        }
        catch (OperationCanceledException) when (token.IsCancellationRequested) { }
        catch (Exception ex)
        {
            if (!closed)
            {
                if (!host.Visible) ShowAfterGameplay();
                string message = ex is System.ComponentModel.Win32Exception
                    ? ex.Message + " Check Launch actions for this game."
                    : ex.Message;
                Notify("Could not launch " + game.Name + ": " + message);
            }
        }
        finally
        {
            launching = false;
            MediaDependencies.Gameplay = false;
            if (saveGameActive) ExoticSaveSync.LeaveGame();
            if (!closed && host.Visible)
            {
                media.Suspend(false);
                RefreshList(game.Path);
                FocusFirst();
            }
        }
    }

    // ---------- Explicit focus regions and controller routing ----------

    private enum FocusRegion { None, Sidebar, Filters, Carousel }
    private FocusRegion focusRegion = FocusRegion.Carousel;
    private WC.Button? collectionsButton;
    private W.UIElement? lastSidebarFocus;
    private W.UIElement? lastFilterFocus;
    private bool launchPending;

    private void OnViewFocusChanged(object sender, WIn.KeyboardFocusChangedEventArgs e)
    {
        if (closed) return;
        var region = RegionOf(e.NewFocus as W.DependencyObject);
        if (region == FocusRegion.None) return;
        focusRegion = region;
        if (region == FocusRegion.Sidebar && e.NewFocus is W.UIElement sidebar) lastSidebarFocus = sidebar;
        else if (region == FocusRegion.Filters && e.NewFocus is W.UIElement filter) lastFilterFocus = filter;
    }

    private FocusRegion RegionOf(W.DependencyObject? node)
    {
        if (node == null) return FocusRegion.None;
        if (IsWithin(node, Rail)) return FocusRegion.Sidebar;
        if (IsWithin(node, categoryStack)) return FocusRegion.Filters;
        if (IsWithin(node, shelfHost) || IsWithin(node, shelfTrack)) return FocusRegion.Carousel;
        return FocusRegion.None;
    }

    private static bool IsWithin(W.DependencyObject? node, W.DependencyObject? ancestor)
    {
        if (node == null || ancestor == null) return false;
        while (node != null)
        {
            if (ReferenceEquals(node, ancestor)) return true;
            node = node is W.Media.Visual or W.Media.Media3D.Visual3D
                ? W.Media.VisualTreeHelper.GetParent(node)
                : W.LogicalTreeHelper.GetParent(node);
        }
        return false;
    }

    private void FocusCarouselCenter()
    {
        focusRegion = FocusRegion.Carousel;
        if (shelfCenter == null) return;
        if (!shelfCenter.Focus())
            _ = Dispatcher.InvokeAsync(() =>
            {
                if (!closed && focusRegion == FocusRegion.Carousel && shelfCenter != null) shelfCenter.Focus();
            }, System.Windows.Threading.DispatcherPriority.Input);
        if (shelfCenter.IsLoaded) shelfCenter.BringIntoView();
    }

    private void FocusFilterBar()
    {
        if (categoryChips.Count == 0) return;
        WC.Button? target = lastFilterFocus as WC.Button;
        if (target == null || !categoryChips.Any(item => ReferenceEquals(item.Button, target)))
        {
            var active = categoryChips.FirstOrDefault(item =>
                item.Platform != null && platformFilter != null && platformFilter.Equals(item.Platform, StringComparison.OrdinalIgnoreCase) ||
                item.Collection != null && collectionFilter != null && collectionFilter.Equals(item.Collection, StringComparison.OrdinalIgnoreCase));
            target = active.Button ?? categoryChips[0].Button;
        }
        if (target == null) return;
        focusRegion = FocusRegion.Filters;
        target.Focus();
        EnsureCategoryChipVisible(target);
    }

    private void FocusCollectionsSidebar()
    {
        W.UIElement? target = lastSidebarFocus;
        if (target == null || !IsWithin(target, Rail) || !target.IsEnabled || target.Visibility != W.Visibility.Visible)
            target = collectionsButton;
        if (target == null) return;
        focusRegion = FocusRegion.Sidebar;
        target.Focus();
    }

    private int FocusedFilterIndex()
    {
        var focused = WIn.Keyboard.FocusedElement;
        int index = categoryChips.FindIndex(item => ReferenceEquals(item.Button, focused));
        if (index >= 0) return index;
        if (lastFilterFocus != null) index = categoryChips.FindIndex(item => ReferenceEquals(item.Button, lastFilterFocus));
        if (index >= 0) return index;
        index = categoryChips.FindIndex(item =>
            item.Platform != null && platformFilter != null && platformFilter.Equals(item.Platform, StringComparison.OrdinalIgnoreCase) ||
            item.Collection != null && collectionFilter != null && collectionFilter.Equals(item.Collection, StringComparison.OrdinalIgnoreCase));
        return index >= 0 ? index : 0;
    }

    private void MoveFilterFocus(int delta)
    {
        if (categoryChips.Count == 0) return;
        int index = FocusedFilterIndex();
        if (delta < 0 && index <= 0)
        {
            FocusCollectionsSidebar();
            return;
        }
        int next = Math.Clamp(index + delta, 0, categoryChips.Count - 1);
        if (next == index && delta > 0) { FocusCarouselCenter(); return; }
        var target = categoryChips[next].Button;
        focusRegion = FocusRegion.Filters;
        target.Focus();
        EnsureCategoryChipVisible(target);
    }

    private void MoveSidebarFocus(int delta)
    {
        var items = Rail.Children.OfType<W.UIElement>()
            .Where(item => item.Focusable && item.IsEnabled && item.Visibility == W.Visibility.Visible)
            .ToArray();
        if (items.Length == 0) return;
        var focused = WIn.Keyboard.FocusedElement as W.UIElement;
        int index = Array.IndexOf(items, focused);
        if (index < 0 && lastSidebarFocus != null) index = Array.IndexOf(items, lastSidebarFocus);
        if (index < 0 && collectionsButton != null) index = Array.IndexOf(items, collectionsButton);
        if (index < 0) index = 0;
        int next = Math.Clamp(index + delta, 0, items.Length - 1);
        focusRegion = FocusRegion.Sidebar;
        items[next].Focus();
    }

    private bool RouteDirection(int direction, bool controller = false)
    {
        if (closed) return false;
        var focused = WIn.Keyboard.FocusedElement;
        if (focused is WC.Slider slider)
        {
            if (!controller) return false;
            if (direction is 4 or 8) slider.Value += direction == 4 ? -slider.SmallChange : slider.SmallChange;
            else if (direction == 1) FocusFilterBar();
            else FocusCarouselCenter();
            return true;
        }
        if (focused is WC.TextBox)
        {
            if (controller && direction == 8) { FocusFilterBar(); return true; }
            if (controller && direction == 4) { FocusCollectionsSidebar(); return true; }
            if (RegionOf(focused as W.DependencyObject) == FocusRegion.Sidebar && direction is 1 or 2)
            {
                MoveSidebarFocus(direction == 1 ? -1 : 1);
                return true;
            }
            return false;
        }
        var region = RegionOf(focused as W.DependencyObject);
        if (region == FocusRegion.None)
        {
            if (focused == null)
            {
                region = focusRegion == FocusRegion.None ? FocusRegion.Carousel : focusRegion;
            }
            else if (focused is W.UIElement element)
            {
                if (direction is 1 or 2)
                {
                    var request = new WIn.TraversalRequest(direction == 1
                        ? WIn.FocusNavigationDirection.Up : WIn.FocusNavigationDirection.Down);
                    if (!element.MoveFocus(request)) FocusCarouselCenter();
                    return true;
                }
                region = FocusRegion.Carousel;
            }
            else return false;
        }
        switch (region)
        {
            case FocusRegion.Sidebar:
                if (direction == 4) { FocusCarouselCenter(); return true; }
                if (direction == 8) { FocusFilterBar(); return true; }
                if (direction is 1 or 2) { MoveSidebarFocus(direction == 1 ? -1 : 1); return true; }
                return true;
            case FocusRegion.Filters:
                if (direction == 1) { FocusCollectionsSidebar(); return true; }
                if (direction == 2) { FocusCarouselCenter(); return true; }
                if (direction == 4) { MoveFilterFocus(-1); return true; }
                if (direction == 8) { MoveFilterFocus(1); return true; }
                return true;
            case FocusRegion.Carousel:
                if (direction == 1) { FocusFilterBar(); return true; }
                if (direction == 2) { FocusCollectionsSidebar(); return true; }
                focusRegion = FocusRegion.Carousel;
                if (direction == 4) MoveSelection(-1);
                else if (direction == 8) MoveSelection(1);
                FocusCarouselCenter();
                return true;
        }
        return false;
    }

    internal void HandleGamepad(int pressed)
    {
        if (closed) return;
        if (contextMenuOpen) { HandleContextMenuGamepad(pressed); return; }
        if (PanelOpen)
        {
            if ((pressed & 0x1000) != 0) { GamepadActivate(); return; }
            int nav = (pressed & 1) != 0 ? 1 : (pressed & 2) != 0 ? 2 : (pressed & 4) != 0 ? 4 : (pressed & 8) != 0 ? 8 : 0;
            if (nav != 0) GamepadDirection(nav);
            return;
        }
        if (launching) return;
        if ((pressed & 0x1000) != 0) { GamepadActivate(); return; }
        if ((pressed & 0x4000) != 0) { ToggleMute(); return; }
        if ((pressed & 0x8000) != 0) { ToggleFavorite(); return; }
        if ((pressed & 0x100) != 0) { CycleShelfStyle(-1); return; }
        if ((pressed & 0x200) != 0) { CycleShelfStyle(1); return; }
        if ((pressed & 0x10) != 0) { TogglePausePlay(); return; }
        int direction = (pressed & 1) != 0 ? 1 : (pressed & 2) != 0 ? 2 : (pressed & 4) != 0 ? 4 : (pressed & 8) != 0 ? 8 : 0;
        if (direction != 0) GamepadDirection(direction);
    }

    internal void GamepadDirection(int direction)
    {
        if (closed || direction == 0) return;
        if (contextMenuOpen) { HandleContextMenuGamepad(direction); return; }
        if (PanelOpen)
        {
            var focused = WIn.Keyboard.FocusedElement as W.UIElement;
            var request = new WIn.TraversalRequest(direction switch
            {
                1 => WIn.FocusNavigationDirection.Up,
                2 => WIn.FocusNavigationDirection.Down,
                4 => WIn.FocusNavigationDirection.Left,
                _ => WIn.FocusNavigationDirection.Right
            });
            if (focused == null || !focused.MoveFocus(request))
                (panelBack ?? focused)?.MoveFocus(new WIn.TraversalRequest(WIn.FocusNavigationDirection.Next));
            return;
        }
        RouteDirection(direction, controller: true);
    }

    private static void ActivateButton(WCP.ButtonBase button)
    {
        if (!button.IsEnabled || !button.IsVisible) return;
        button.RaiseEvent(new W.RoutedEventArgs(WCP.ButtonBase.ClickEvent));
    }

    internal void GamepadActivate()
    {
        if (closed) return;
        if (contextMenuOpen) { HandleContextMenuGamepad(0x1000); return; }
        if (PanelOpen)
        {
            if (WIn.Keyboard.FocusedElement is WCP.ButtonBase panelButton) { ActivateButton(panelButton); return; }
            if (panelBack != null) ActivateButton(panelBack);
            return;
        }
        if (launching) return;
        var focused = WIn.Keyboard.FocusedElement;
        var region = RegionOf(focused as W.DependencyObject);
        if (region == FocusRegion.None && focused == null)
            region = focusRegion == FocusRegion.None ? FocusRegion.Carousel : focusRegion;
        if (region == FocusRegion.Filters)
        {
            if (focused is WCP.ButtonBase chip && IsWithin(chip, categoryStack)) { ActivateButton(chip); return; }
            if (lastFilterFocus is WCP.ButtonBase last && IsWithin(last, categoryStack)) { ActivateButton(last); return; }
            FocusFilterBar();
            return;
        }
        if (region == FocusRegion.Sidebar)
        {
            if (focused is WCP.ButtonBase side) { ActivateButton(side); return; }
            if (lastSidebarFocus is WCP.ButtonBase lastSide) { ActivateButton(lastSide); return; }
            if (collectionsButton != null) ActivateButton(collectionsButton);
            return;
        }
        if (region == FocusRegion.Carousel)
        {
            if (focused is WC.Button { Tag: "ShelfItem" } card && !ReferenceEquals(card, shelfCenter))
            {
                var source = shelfSources.FirstOrDefault(item => ReferenceEquals(item.Card, card));
                if (source != null)
                {
                    int target = IndexOfPath(source.Game.Path);
                    if (target >= 0 && target != selectedIndex)
                    {
                        selectedIndex = target;
                        UpdateShelfSelection();
                        ShowSelection(true);
                    }
                }
            }
            FocusCarouselCenter();
            _ = LaunchSelectedAsync();
            return;
        }
        if (focused is WCP.ButtonBase button) { ActivateButton(button); return; }
        if (Current != null) { _ = LaunchSelectedAsync(); return; }
        TogglePausePlay();
    }

    internal void GamepadBack()
    {
        if (closed || launching) return;
        if (contextMenuOpen) { CloseContextMenu(); return; }
        if (PanelOpen) { DismissPanel(); return; }
        RequestExit();
    }

    internal void GamepadMute() => ToggleMute();
    internal void GamepadFavorite() => ToggleFavorite();
}
