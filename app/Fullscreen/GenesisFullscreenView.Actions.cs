using System.Diagnostics;
using GHelper.Mode;
using GHelper.UI;
using W = System.Windows;
using WC = System.Windows.Controls;
using WCP = System.Windows.Controls.Primitives;
using WIn = System.Windows.Input;

namespace GHelper.Library;

internal partial class GenesisFullscreenView
{
    // ---------- Game actions bound to the original WinXotic services ----------

    private void ToggleFavorite()
    {
        if (closed || launching || Current is not { } game) return;
        var state = library.Get(game.Path);
        library.Save(game.Path, state with { Favorite = !state.Favorite });
        RefreshList(game.Path);
        Notify(state.Favorite ? "Removed favorite: " + game.Name : "Favorite: " + game.Name);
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
        if (imported.Count == 0)
        {
            Notify("That game is already in your library.");
            return;
        }
        media.Enqueue(imported, AppConfig.IsNotFalse("cosmic_metadata_auto"),
            AppConfig.IsNotFalse("cosmic_trailer_auto_download"));
        RefreshList(imported[0].Path);
        Notify("Added " + imported[0].Name);
    }

    private void EditArtwork()
    {
        if (closed || launching || Current is not { } game) return;
        using var dialog = new CosmicArtworkDialog(game.Path, game.Name);
        if (ScreenNavigation.Show(host, dialog) == DialogResult.OK && dialog.GameTitle.Length > 0)
            library.UpdateTitle(game.Path, dialog.GameTitle);
        if (!closed) RefreshList(game.Path);
    }

    private void EditMetadata()
    {
        if (closed || launching || Current is not { } game) return;
        using var dialog = new LibraryMetadataForm(library, game, library.Get(game.Path).Metadata ?? new());
        if (ScreenNavigation.Show(host, dialog) != DialogResult.OK) { RefreshMedia(game.Path); return; }
        if (!string.IsNullOrWhiteSpace(dialog.GameTitle)) library.UpdateTitle(game.Path, dialog.GameTitle);
        var state = library.Get(game.Path);
        var slots = state.Metadata ?? new();
        library.Save(game.Path, state with
        {
            Metadata = dialog.Metadata with
            {
                LocalVideo = slots.LocalVideo, LocalMicroVideo = slots.LocalMicroVideo,
                FullSourceHash = slots.FullSourceHash, MicroSourceHash = slots.MicroSourceHash,
                PreviousFull = slots.PreviousFull, PreviousMicro = slots.PreviousMicro,
                PreviousFullHash = slots.PreviousFullHash, PreviousMicroHash = slots.PreviousMicroHash
            }
        });
        if (!closed) RefreshList(game.Path);
    }

    private void EditActions()
    {
        if (closed || launching || Current is not { } game) return;
        if (game.Actions?.Any(action => action.Kind == LibraryActionKind.PlayStation) == true)
        {
            var text = "Manage the console address and profile in Exotic PlayStation.";
            LibraryDialog.ShowMessage(host, text, "PlayStation console");
            return;
        }
        using var editor = new LibraryActionsForm(game);
        if (ScreenNavigation.Show(host, editor) != DialogResult.OK) return;
        library.Update(game with { Actions = editor.Actions });
        if (!closed) RefreshList(game.Path);
    }

    private void EditCollections()
    {
        if (closed || launching || Current is not { } game) return;
        var current = library.Get(game.Path);
        using var dialog = new LibraryDialog
        {
            Text = "Collections · " + game.Name, Icon = WinXoticBrand.AppIcon,
            ClientSize = new Size(420, 140), StartPosition = FormStartPosition.CenterParent
        };
        var name = new RComboBox
        {
            Dock = DockStyle.Top, DropDownStyle = ComboBoxStyle.DropDown, MaxLength = 48,
            AccessibleName = "Collection name"
        };
        name.Items.AddRange(CollectionNames().Cast<object>().ToArray());
        var actions = new FlowLayoutPanel { Dock = DockStyle.Bottom, AutoSize = true };
        var add = new RButton { Text = "Add to collection", AutoSize = true };
        var remove = new RButton { Text = "Remove from collection", AutoSize = true };
        var cancel = new RButton { Text = "Cancel", AutoSize = true, DialogResult = DialogResult.Cancel };
        add.Click += (_, _) => dialog.DialogResult = DialogResult.OK;
        remove.Click += (_, _) => dialog.DialogResult = DialogResult.No;
        actions.Controls.AddRange([add, remove, cancel]);
        dialog.Controls.Add(name);
        dialog.Controls.Add(actions);
        dialog.AcceptButton = add;
        var result = ScreenNavigation.Show(host, dialog);
        string value = name.Text.Trim();
        if (value.Length == 0 || result is not (DialogResult.OK or DialogResult.No)) return;
        var membership = (current.Collections ?? []).ToHashSet(StringComparer.OrdinalIgnoreCase);
        bool changed = result == DialogResult.OK ? membership.Add(value) : membership.Remove(value);
        if (!changed) return;
        library.Save(game.Path, current with { Collections = membership.ToArray() });
        if (!closed) RefreshList(game.Path);
    }

    private void SetGamePowerProfile()
    {
        if (closed || launching || Current is not { } game) return;
        using var dialog = new LibraryDialog
        {
            Text = "Game power profile", ClientSize = new Size(405, 116), Padding = new Padding(12),
            StartPosition = FormStartPosition.CenterParent
        };
        var choices = new RComboBox
        {
            Dock = DockStyle.Top, DropDownStyle = ComboBoxStyle.DropDownList,
            AccessibleName = "Game power profile"
        };
        choices.DisplayMember = "Value";
        choices.ValueMember = "Key";
        choices.DataSource = Modes.GetDictonary()
            .Prepend(new KeyValuePair<int, string>(-1, "Use current profile")).ToArray();
        choices.SelectedValue = game.Profile ?? -1;
        if (choices.SelectedIndex < 0) choices.SelectedIndex = 0;
        var save = new RButton { Text = "Save game profile", DialogResult = DialogResult.OK };
        save.Dock = DockStyle.Bottom;
        dialog.Controls.Add(choices);
        dialog.Controls.Add(save);
        dialog.AcceptButton = save;
        if (ScreenNavigation.Show(host, dialog) != DialogResult.OK || choices.SelectedValue is not int mode) return;
        library.Update(game with { Profile = mode >= 0 ? mode : null });
        if (!closed) RefreshList(game.Path);
    }

    private void RemoveGame()
    {
        if (closed || launching || Current is not { } game) return;
        if (LibraryDialog.ShowMessage(host,
                $"Remove {game.Name} from the library? Game files and saves are kept.",
                "Remove game", MessageBoxButtons.YesNo) != DialogResult.Yes) return;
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

    private void OpenGameOptions()
    {
        if (closed || launching || Current is not { } game) return;
        Action? picked = null;
        using (var dialog = new LibraryDialog
        {
            Text = "Game options · " + game.Name, Icon = WinXoticBrand.AppIcon,
            ClientSize = new Size(420, 590), StartPosition = FormStartPosition.CenterParent
        })
        {
            var list = new FlowLayoutPanel
            {
                Dock = DockStyle.Fill, FlowDirection = System.Windows.Forms.FlowDirection.TopDown, WrapContents = false,
                AutoScroll = true, Padding = new Padding(10)
            };
            HiddenScrollbars.Attach(list);
            void Add(string label, Action run)
            {
                var button = new RButton { Text = label, Width = 370, Height = 36, Margin = new Padding(4) };
                button.Click += (_, _) => { picked = run; dialog.DialogResult = DialogResult.OK; };
                list.Controls.Add(button);
            }
            void Note(string text)
            {
                var label = new CosmicLabel { Text = text, AutoSize = true, Margin = new Padding(6, 8, 4, 2) };
                list.Controls.Add(label);
            }
            var state = library.Get(game.Path);
            var meta = state.Metadata;
            Add(state.Favorite ? "Remove favorite" : "Mark favorite", ToggleFavorite);
            Add("Artwork and title", EditArtwork);
            Add("Repair invalid cached artwork", () => _ = RepairArtworkAsync(game));
            Add("Edit metadata", EditMetadata);
            Add("Change platform", EditPlatform);
            Add("Collections", EditCollections);
            Add("Launch actions", EditActions);
            Add("Game power profile", SetGamePowerProfile);
            Note("Trailer discovery and local media");
            Add("Find trailer automatically", () => { media.Enqueue([game], false, true); Notify("Queued trailer search for " + game.Name); });
            Add("Find or generate micro trailer", () => { media.Enqueue([game], false, false, micro: true); Notify("Queued micro preview for " + game.Name); });
            Add("Search Steam trailers…", () => _ = SearchSteamTrailersAsync(game));
            Add("Search YouTube trailers…", () => _ = SearchYouTubeAsync(game));
            Add("Save YouTube link without downloading…", () => _ = EnterYouTubeLinkAsync(game));
            if (YouTubeTrailerSearch.WatchUri(meta?.Trailer) is { } savedLink)
            {
                Add("Open saved YouTube trailer online", () => OpenTrailerLink(savedLink));
                Add("Download and assign saved YouTube link", () => QueueAssignment(game, savedLink));
                Add("Remove saved online link", () =>
                {
                    var current = library.Get(game.Path);
                    library.Save(game.Path, current with { Metadata = (current.Metadata ?? new()).WithTrailer("", false) });
                    RefreshMedia(game.Path);
                    Notify("Saved online trailer link removed");
                });
            }
            Add("Add trailer URL…", () => EnterTrailerUrl(game, false));
            Add("Import local video…", () => _ = ImportVideoAsync(game));
            Add("Replace trailer…", () => EnterTrailerUrl(game, true));
            Add("Import or replace local micro trailer…", () => _ = SaveMicroTrailerAsync(game, false));
            if (OfflineTrailer.Available(meta?.LocalVideo))
            {
                Add("Generate micro trailer from full trailer", () => _ = SaveMicroTrailerAsync(game, true));
                Add("Clip a specific segment for micro trailer…", () => _ = SaveMicroTrailerAsync(game, true, manual: true));
                Add("Remove offline full trailer association", () =>
                {
                    if (LibraryDialog.ShowMessage(host, "Remove the offline full trailer association? Cached files are kept.",
                            "Remove full trailer", MessageBoxButtons.YesNo) == DialogResult.Yes)
                        RemoveOfflineTrailer(game, false);
                });
            }
            if (OfflineTrailer.Available(meta?.LocalMicroVideo))
            {
                Add("Remove offline micro trailer association", () =>
                {
                    if (LibraryDialog.ShowMessage(host, "Remove the micro trailer association? Cached files are kept.",
                            "Remove micro trailer", MessageBoxButtons.YesNo) == DialogResult.Yes)
                        RemoveOfflineTrailer(game, true);
                });
            }
            if (OfflineTrailer.Available(meta?.PreviousFull))
                Add("Restore previous full trailer", () => _ = RestoreTrailerAsync(game, false));
            if (OfflineTrailer.Available(meta?.PreviousMicro))
                Add("Restore previous micro trailer", () => _ = RestoreTrailerAsync(game, true));
            Note("Metadata and media queue");
            Add("Refresh metadata", () => { media.Enqueue([game], true, false); Notify("Queued metadata refresh for " + game.Name); });
            Add("Retry failed retrieval", () => { media.Retry(game.Path); Notify("Retrying media retrieval for " + game.Name); });
            Add("Cancel queued media for this game", () => { media.Cancel(game.Path); Notify("Canceled queued media for " + game.Name); });
            Note("Media storage");
            Add("Manage media storage…", () => _ = ManageStorageAsync());
            Add("Copy assigned trailers to current storage…", () => _ = MigrateTrailersAsync(false));
            Add("Undo last trailer path migration…", () => _ = MigrateTrailersAsync(true));
            if (migration != null) Add("Cancel trailer migration", () => migration?.Cancel());
            Add("Remove from WinXotic library", RemoveGame);
            var cancel = new RButton { Text = "Cancel", Width = 370, Height = 36, Margin = new Padding(4), DialogResult = DialogResult.Cancel };
            list.Controls.Add(cancel);
            dialog.Controls.Add(list);
            dialog.CancelButton = cancel;
            if (ScreenNavigation.Show(host, dialog) != DialogResult.OK) return;
        }
        if (closed || picked == null) return;
        picked();
        if (!closed) { RefreshList(Current?.Path ?? game.Path); StartShelf(); }
    }

    private void OpenTrailerSettings()
    {
        if (closed || launching) return;
        StopMovie(false);
        StopShelf();
        try
        {
            LibraryTrailer.Configure(host, trailerTab: true, media, Current, SearchSteamTrailersAsync, SearchYouTubeAsync);
        }
        finally
        {
            if (!closed)
            {
                LoadPrefs();
                UpdateTabs();
                RefreshList(Current?.Path);
            }
        }
    }

    private void ShowQueue()
    {
        if (closed || launching) return;
        StopMovie(false);
        StopShelf();
        try
        {
            media.ShowQueue(host);
        }
        finally
        {
            if (!closed) { RefreshList(Current?.Path); StartShelf(); }
        }
    }

    // ---------- Library import and trailer discovery adapters ----------

    private void OpenImportDialog()
    {
        if (closed || launching) return;
        Action? picked = null;
        using (var dialog = new LibraryDialog
        {
            Text = "Import games", Icon = WinXoticBrand.AppIcon,
            ClientSize = new Size(460, 255), StartPosition = FormStartPosition.CenterParent, Padding = new Padding(12)
        })
        {
            var list = new FlowLayoutPanel
            {
                Dock = DockStyle.Fill, FlowDirection = System.Windows.Forms.FlowDirection.TopDown, WrapContents = false,
                AutoScroll = true, Padding = new Padding(4)
            };
            HiddenScrollbars.Attach(list);
            var note = new CosmicLabel
            {
                Text = "Use the original WinXotic importers. Existing library entries and saves are kept.",
                AutoSize = true, MaximumSize = new Size(410, 0), Margin = new Padding(4, 2, 4, 8)
            };
            list.Controls.Add(note);
            void Add(string label, Action run)
            {
                var button = new RButton { Text = label, Width = 410, Height = 38, Margin = new Padding(4) };
                button.Click += (_, _) => { picked = run; dialog.DialogResult = DialogResult.OK; };
                list.Controls.Add(button);
            }
            Add("Add a Windows executable…", AddGame);
            Add("Smart Library import (PC, Steam, Epic, ROMs, recompiled)…", () => _ = ImportLibraryAsync(false));
            Add("Add ROM file or scan ROM folder…", () => _ = ImportLibraryAsync(true));
            var cancel = new RButton { Text = "Cancel", Width = 410, Height = 38, Margin = new Padding(4), DialogResult = DialogResult.Cancel };
            list.Controls.Add(cancel);
            dialog.Controls.Add(list);
            dialog.CancelButton = cancel;
            if (ScreenNavigation.Show(host, dialog) != DialogResult.OK) return;
        }
        if (closed || picked == null) return;
        picked();
    }

    private async Task ImportLibraryAsync(bool romOnly)
    {
        if (closed || launching) return;
        using var importer = new LibraryImportForm(romOnly: romOnly);
        DialogResult outcome;
        try { outcome = await ScreenNavigation.ShowAsync(host, importer); }
        catch (OperationCanceledException) { return; }
        if (closed || host.IsDisposed) return;
        if (importer.CommittedRoms.Count > 0)
        {
            media.Enqueue(importer.CommittedRoms, AppConfig.IsNotFalse("cosmic_metadata_auto"),
                AppConfig.IsNotFalse("cosmic_trailer_auto_download"), start: false);
            if (!closed) { RefreshList(importer.CommittedRoms[0].Path); media.ResumeWork(); }
        }
        if (outcome != DialogResult.OK) return;
        await ImportCandidatesAsync(importer.Selected);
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

    private async Task SearchSteamTrailersAsync(LibraryGame game)
    {
        if (closed || launching) return;
        using var dialog = new LibraryDialog
        {
            Text = $"Find a trailer for {game.Name}", Icon = WinXoticBrand.AppIcon,
            ClientSize = new Size(575, 285), Padding = new Padding(12)
        };
        using var operation = CancellationTokenSource.CreateLinkedTokenSource(lifetime.Token);
        dialog.FormClosed += (_, _) => operation.Cancel();
        var message = new CosmicLabel { Text = "Checking for an official Steam match…", Dock = DockStyle.Top, Height = 30 };
        var results = new ListBox { Dock = DockStyle.Fill, AccessibleName = "Official Steam trailers", IntegralHeight = false };
        var buttons = new FlowLayoutPanel { Dock = DockStyle.Bottom, AutoSize = true, Padding = new Padding(0, 7, 0, 0) };
        var use = new RButton { Text = "Use selected trailer", AutoSize = true, DialogResult = DialogResult.OK, Enabled = false };
        var preview = new RButton { Text = "Preview on Steam", AutoSize = true, Enabled = false };
        preview.Click += (_, _) =>
        {
            if (results.SelectedItem is not LibraryMetadataProviders.SteamTrailer item) return;
            try { Process.Start(new ProcessStartInfo($"https://store.steampowered.com/app/{item.AppId}/") { UseShellExecute = true })?.Dispose(); }
            catch (Exception ex) { message.Text = ex.Message; }
        };
        results.SelectedIndexChanged += (_, _) => preview.Enabled = use.Enabled = results.SelectedIndex >= 0;
        var web = new RButton { Text = "Search web", AutoSize = true };
        web.Click += (_, _) => OpenTrailerSearch(game);
        var cancel = new RButton { Text = "Cancel", AutoSize = true, DialogResult = DialogResult.Cancel };
        buttons.Controls.AddRange([use, preview, web, cancel]);
        dialog.Controls.Add(results);
        dialog.Controls.Add(message);
        dialog.Controls.Add(buttons);
        dialog.AcceptButton = use;
        dialog.CancelButton = cancel;
        dialog.ApplyTrailerChrome();
        dialog.Shown += async (_, _) =>
        {
            var token = operation.Token;
            try
            {
                var choices = await LibraryMetadataProviders.FindSteamTrailersAsync(game, token);
                if (dialog.IsDisposed || token.IsCancellationRequested) return;
                results.Items.AddRange(choices);
                if (choices.Length > 0) results.SelectedIndex = 0;
                message.Text = choices.Length > 0 ? "Choose an official Steam trailer." : "No exact Steam match with trailers.";
            }
            catch (OperationCanceledException) when (token.IsCancellationRequested) { }
            catch (Exception ex) { if (!dialog.IsDisposed) message.Text = ex.Message; }
        };
        if (ScreenNavigation.Show(host, dialog) == DialogResult.OK && results.SelectedItem is LibraryMetadataProviders.SteamTrailer chosen)
            QueueAssignment(game, chosen.Source);
    }

    private async Task SearchYouTubeAsync(LibraryGame game)
    {
        if (closed || launching) return;
        using var screen = new LibraryDialog { Text = "Find a YouTube trailer", ClientSize = new Size(625, 360) };
        using var operation = CancellationTokenSource.CreateLinkedTokenSource(lifetime.Token);
        screen.FormClosed += (_, _) => operation.Cancel();
        var results = new ListBox { Dock = DockStyle.Fill, AccessibleName = "Trailer candidates with channel names" };
        var message = new CosmicLabel { Text = "Searching YouTube…", Dock = DockStyle.Top, Height = 30 };
        var actions = new FlowLayoutPanel { Dock = DockStyle.Bottom, AutoSize = true };
        var preview = new RButton { Text = "Preview on YouTube", AutoSize = true, Enabled = false };
        preview.Click += (_, _) =>
        {
            if (results.SelectedItem is YouTubeTrailerSearch.Candidate item) OpenTrailerLink(item.WatchUri);
        };
        var apply = new RButton { Text = "Save link", AutoSize = true, Enabled = false };
        var assign = new RButton { Text = "Download and Assign", AutoSize = true, Enabled = false };
        apply.Click += (_, _) => screen.DialogResult = DialogResult.OK;
        assign.Click += (_, _) => screen.DialogResult = DialogResult.Yes;
        results.SelectedIndexChanged += (_, _) => assign.Enabled = apply.Enabled = preview.Enabled = results.SelectedIndex >= 0;
        var online = new RButton { Text = "Search online", AutoSize = true };
        online.Click += (_, _) => OpenTrailerSearch(game);
        actions.Controls.AddRange([assign, apply, preview, online]);
        screen.Controls.Add(results);
        screen.Controls.Add(message);
        screen.Controls.Add(actions);
        screen.Shown += async (_, _) =>
        {
            try
            {
                var candidates = await YouTubeTrailerSearch.FindAsync(TrailerQuery(game), operation.Token);
                if (operation.IsCancellationRequested || screen.IsDisposed) return;
                results.Items.AddRange(candidates);
                message.Text = candidates.Length == 0 ? "No results. Try the browser search." : "Preview a result and confirm it matches this game.";
            }
            catch (OperationCanceledException) when (operation.IsCancellationRequested) { }
            catch (Exception ex) when (ex is HttpRequestException or IOException or InvalidDataException or OperationCanceledException or System.Text.Json.JsonException)
            {
                string cause = WinXoticHealth.Cause(ex);
                WinXoticHealth.Report("YouTube search", "Degraded", cause);
                Logger.Capture("YouTube candidate search", ex);
                if (!screen.IsDisposed) message.Text = ex.Message + " Browser search is also available.";
            }
        };
        var action = await ScreenNavigation.ShowAsync(host, screen);
        if (results.SelectedItem is not YouTubeTrailerSearch.Candidate selectedVideo) return;
        if (action == DialogResult.Yes) { QueueAssignment(game, selectedVideo.WatchUri); return; }
        if (action != DialogResult.OK) return;
        var state = library.Get(game.Path);
        var metadata = state.Metadata ?? new();
        if (!string.IsNullOrWhiteSpace(metadata.Trailer) && metadata.Trailer != selectedVideo.WatchUri.AbsoluteUri &&
            ScreenNavigation.Message(host, "Replace the saved online trailer link?", "Save YouTube trailer",
                MessageBoxButtons.YesNo) != DialogResult.Yes) return;
        library.Save(game.Path, state with { Metadata = metadata.WithTrailer(selectedVideo.WatchUri.AbsoluteUri,
            metadata.Trailer == selectedVideo.WatchUri.AbsoluteUri && metadata.AuthorizedTrailer) });
        if (!closed) { RefreshMedia(game.Path); Notify("YouTube trailer link saved."); }
    }

    private async Task EnterYouTubeLinkAsync(LibraryGame game)
    {
        if (closed || launching) return;
        using var dialog = new LibraryDialog { Text = "Associate YouTube trailer", ClientSize = new Size(510, 125), Padding = new Padding(10) };
        var input = new TextBox
        {
            Text = YouTubeTrailerSearch.WatchUri(library.Get(game.Path).Metadata?.Trailer)?.AbsoluteUri ?? "",
            Dock = DockStyle.Top, PlaceholderText = "YouTube watch URL", AccessibleName = "YouTube watch URL"
        };
        var confirm = new RButton { Text = "Save link", Dock = DockStyle.Bottom };
        confirm.Click += (_, _) => dialog.DialogResult = DialogResult.OK;
        dialog.Controls.Add(input);
        dialog.Controls.Add(confirm);
        dialog.AcceptButton = confirm;
        if (ScreenNavigation.Show(host, dialog) != DialogResult.OK) return;
        var link = YouTubeTrailerSearch.WatchUri(input.Text.Trim());
        if (link == null) { Notify("Enter a valid YouTube watch or share link."); return; }
        var state = library.Get(game.Path);
        var metadata = state.Metadata ?? new();
        if (!string.IsNullOrWhiteSpace(metadata.Trailer) && metadata.Trailer != link.AbsoluteUri &&
            ScreenNavigation.Message(host, "Replace the saved trailer link? Local media will be kept.",
                "Replace trailer link", MessageBoxButtons.YesNo) != DialogResult.Yes) return;
        var token = lifetime.Token;
        try
        {
            if (!await YouTubeTrailerSearch.IsPublicVideoAsync(link, token))
            {
                Notify("YouTube did not report an available public or unlisted video.");
                return;
            }
            token.ThrowIfCancellationRequested();
            if (closed) return;
            state = library.Get(game.Path);
            library.Save(game.Path, state with { Metadata = (state.Metadata ?? new()).WithTrailer(link.AbsoluteUri, false) });
            RefreshMedia(game.Path);
            Notify("YouTube link verified and saved.");
        }
        catch (OperationCanceledException) when (token.IsCancellationRequested) { }
        catch (Exception ex) when (ex is HttpRequestException or IOException or OperationCanceledException or System.Text.Json.JsonException)
        {
            Logger.Capture("Verify YouTube trailer link", ex);
            if (!closed) Notify("YouTube verification failed. Existing media was kept. Retry from Game Options.");
        }
    }

    private void EnterTrailerUrl(LibraryGame game, bool replace)
    {
        if (closed || launching) return;
        using var dialog = new LibraryDialog
        {
            Text = replace ? "Replace trailer" : "Add trailer URL", ClientSize = new Size(580, 142),
            Padding = new Padding(12), FormBorderStyle = FormBorderStyle.FixedDialog
        };
        var url = new TextBox { Dock = DockStyle.Top, AccessibleName = "Authorized HTTPS trailer URL" };
        var note = new CosmicLabel { Text = "Enter an HTTPS link for a video you have permission to download.", Dock = DockStyle.Top, Height = 24 };
        var buttons = new FlowLayoutPanel { Dock = DockStyle.Bottom, AutoSize = true };
        var download = new RButton { Text = "Download and Assign", AutoSize = true };
        download.Click += (_, _) => dialog.DialogResult = DialogResult.OK;
        buttons.Controls.Add(download);
        if (replace)
        {
            var choose = new RButton { Text = "Choose a local video", AutoSize = true };
            choose.Click += (_, _) => dialog.DialogResult = DialogResult.Retry;
            buttons.Controls.Add(choose);
        }
        var cancel = new RButton { Text = "Cancel", AutoSize = true, DialogResult = DialogResult.Cancel };
        buttons.Controls.Add(cancel);
        dialog.Controls.Add(url);
        dialog.Controls.Add(note);
        dialog.Controls.Add(buttons);
        dialog.AcceptButton = download;
        dialog.CancelButton = cancel;
        dialog.ApplyTrailerChrome();
        var result = ScreenNavigation.Show(host, dialog);
        if (result == DialogResult.Retry) { _ = ImportVideoAsync(game); return; }
        if (result != DialogResult.OK) return;
        if (!Uri.TryCreate(url.Text.Trim(), UriKind.Absolute, out var parsed) || parsed.Scheme != Uri.UriSchemeHttps)
        {
            Notify("Enter a valid HTTPS trailer address.");
            return;
        }
        QueueAssignment(game, parsed);
    }

    private void QueueAssignment(LibraryGame game, Uri source)
    {
        if (source.Scheme != Uri.UriSchemeHttps || source.UserInfo.Length != 0)
        {
            Notify("Use an HTTPS video link without credentials.");
            return;
        }
        using var dialog = new LibraryDialog { Text = "Download and Assign", ClientSize = new Size(540, 170), Padding = new Padding(12) };
        var note = new CosmicLabel
        {
            Dock = DockStyle.Top, Height = 75, Text =
            $"Download from {source.Host} only with permission. Micro creates an edited clip. " +
            "Choose a slot to replace. The other slot, saved link and original files are kept."
        };
        var actions = new FlowLayoutPanel { Dock = DockStyle.Bottom, AutoSize = true };
        var full = new RButton { Text = "Full trailer", AutoSize = true };
        var micro = new RButton { Text = "Micro clip", AutoSize = true };
        var cancel = new RButton { Text = "Cancel", AutoSize = true, DialogResult = DialogResult.Cancel };
        full.Click += (_, _) => dialog.DialogResult = DialogResult.OK;
        micro.Click += (_, _) => dialog.DialogResult = DialogResult.Yes;
        actions.Controls.AddRange([full, micro, cancel]);
        dialog.Controls.AddRange([note, actions]);
        dialog.CancelButton = cancel;
        dialog.ApplyTrailerChrome();
        var choice = ScreenNavigation.Show(host, dialog);
        if (choice is not (DialogResult.OK or DialogResult.Yes)) return;
        bool isFull = choice == DialogResult.OK;
        if (TrailerPermissionDialog.ConfirmDownload(host, source, !isFull) is not { } consent) return;
        if (media.Enqueue([game], false, isFull, true, source.AbsoluteUri, micro: !isFull, permission: consent))
            Notify(isFull ? "Offline full trailer queued." : "Offline micro clip queued.");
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

    private async Task ImportVideoAsync(LibraryGame game)
    {
        if (closed || launching) return;
        using var picker = new OpenFileDialog
        {
            Filter = "Video files|*.mp4;*.m4v;*.wmv;*.mov;*.mkv;*.webm", CheckFileExists = true
        };
        if (LibraryDialog.ShowPicker(host, picker) != DialogResult.OK) return;
        media.Cancel(game.Path);
        var token = lifetime.Token;
        try
        {
            var before = library.Get(game.Path).Metadata;
            string path = picker.FileName;
            string target = await Task.Run(() => TrailerDownload.ImportLocalAsync(game.Path, path, token), token);
            token.ThrowIfCancellationRequested();
            if (closed) return;
            library.AssignTrailer(game.Path, before, target, false);
            RefreshMedia(game.Path);
            Notify($"Local trailer imported for {game.Name}");
        }
        catch (OperationCanceledException) when (token.IsCancellationRequested) { }
        catch (Exception ex) { if (!closed) Notify(ex.Message); }
    }

    private bool savingMicroTrailer;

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
            Notify("Previous trailer restored.");
        }
        catch (OperationCanceledException) when (lifetime.IsCancellationRequested) { }
        catch (Exception ex) { if (!closed) Notify(ex.Message); }
        finally { savingMicroTrailer = false; }
    }

    private TrailerDownload.Segment? PickSegment()
    {
        using var dialog = new LibraryDialog { Text = "Clip micro trailer", ClientSize = new Size(418, 162), Padding = new Padding(12) };
        var fields = new TableLayoutPanel { Dock = DockStyle.Top, ColumnCount = 2, AutoSize = true };
        NumericUpDown Field(string title, decimal min, decimal max, decimal initial)
        {
            var input = new NumericUpDown
            {
                Minimum = min, Maximum = max, DecimalPlaces = 1, Increment = 0.1m,
                Value = initial, Width = 125, AccessibleName = title
            };
            fields.Controls.Add(new CosmicLabel { Text = title, AutoSize = true });
            fields.Controls.Add(input);
            return input;
        }
        var start = Field("Start in seconds", 0, 86400, 0);
        var length = Field("Duration (1 to 30 seconds)", 1, 30, Math.Clamp(AppConfig.Get("cosmic_micro_seconds", 6), 5, 10));
        var actions = new FlowLayoutPanel { Dock = DockStyle.Bottom, AutoSize = true };
        var save = new RButton { Text = "Save clip", AutoSize = true };
        save.Click += (_, _) => dialog.DialogResult = DialogResult.OK;
        var cancel = new RButton { Text = "Cancel", AutoSize = true, DialogResult = DialogResult.Cancel };
        actions.Controls.AddRange([save, cancel]);
        dialog.Controls.AddRange([fields, actions]);
        dialog.CancelButton = cancel;
        dialog.ApplyTrailerChrome();
        return ScreenNavigation.Show(host, dialog) == DialogResult.OK
            ? new TrailerDownload.Segment((double)start.Value, (double)length.Value) : null;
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
                if (!File.Exists(input)) return;
                if (ScreenNavigation.Message(host, "Generate a preview only if the platform and rights holder authorize editing this video. Continue?",
                    "Generate micro trailer", MessageBoxButtons.YesNo) != DialogResult.Yes) return;
            }
            else
            {
                using var picker = new OpenFileDialog { Filter = "Video files|*.mp4;*.m4v;*.wmv;*.mov;*.mkv;*.webm", CheckFileExists = true };
                if (await ScreenNavigation.PickAsync(host, picker) != DialogResult.OK) return;
                input = picker.FileName;
            }
            var selection = manual ? PickSegment() : null;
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

    private void EditPlatform()
    {
        if (closed || launching || Current is not { } game) return;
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
        if (ScreenNavigation.Show(host, dialog) != DialogResult.OK || string.IsNullOrWhiteSpace(platformName.Text)) return;
        library.Save(game.Path, current with { Platform = platformName.Text.Trim() });
        if (!closed) RefreshList(game.Path);
    }

    private async Task RepairArtworkAsync(LibraryGame game)
    {
        if (closed || launching) return;
        if (ScreenNavigation.Message(host, "Check cached artwork and replace only unreadable images with a verified match? The old cache file will be retained.",
            "Repair artwork", MessageBoxButtons.YesNo) != DialogResult.Yes) return;
        using var operation = CancellationTokenSource.CreateLinkedTokenSource(lifetime.Token);
        operation.CancelAfter(TimeSpan.FromSeconds(45));
        var token = operation.Token;
        int repaired = 0;
        int invalid = 0;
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

    private CancellationTokenSource? migration;

    private async Task MigrateTrailersAsync(bool undo)
    {
        if (closed || launching) return;
        if (migration != null || media.Busy || savingMicroTrailer)
        { Notify("Wait for current media work to finish."); return; }
        string root = TrailerDownload.Root;
        string prompt = undo ? "Restore paths from the last migration? Copies will be retained." :
            $"Copy assigned local MP4, M4V and WMV files, including previous versions, to {root}?\nOriginal files stay in place. A successful migration replaces the previous undo record.";
        if (LibraryDialog.ShowMessage(host, prompt, "Trailer paths", MessageBoxButtons.YesNo,
                MessageBoxIcon.Question, MessageBoxDefaultButton.Button2) != DialogResult.Yes) return;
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
        if (migration != null || media.Busy || savingMicroTrailer)
        { Notify("Wait for media work before clearing unused cache."); return; }
        var token = lifetime.Token;
        try
        {
            var files = await Task.Run(TrailerDownload.StorageSnapshot, token);
            if (closed) return;
            var retained = library.RetainedTrailers();
            var unused = files.Where(entry => entry.Managed && !retained.Contains(entry.File)).ToArray();
            string summary = $"{files.Sum(entry => entry.Bytes) / 1048576d:N1} MiB used in {TrailerDownload.Root}. " +
                $"{unused.Sum(entry => entry.Bytes) / 1048576d:N1} MiB reclaimable.";
            if (unused.Length == 0) { Notify(summary); return; }
            if (LibraryDialog.ShowMessage(host, summary + $"\n\nClear {unused.Length} unused trailer files?", "Media storage",
                    MessageBoxButtons.YesNo, MessageBoxIcon.Question, MessageBoxDefaultButton.Button2) != DialogResult.Yes) return;
            if (migration != null || media.Busy || savingMicroTrailer) { Notify("Wait for media work before clearing unused cache."); return; }
            int cleared = await Task.Run(() => TrailerDownload.ClearApproved(library, unused, token), token);
            if (!closed) Notify($"Cleared {cleared} unused trailer files. Preserved {unused.Length - cleared} since review.");
        }
        catch (OperationCanceledException) when (token.IsCancellationRequested) { }
        catch (Exception ex) { if (!closed) Notify(ex.Message); }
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
        if (closed || launching || Current is not { } game) return;
        var actions = LibraryLauncher.Actions(game);
        if (actions.Count == 0)
        {
            Notify("No launch action is available for " + game.Name + ". Use Options > Launch actions.");
            return;
        }
        var action = LibraryActionsForm.Choose(host, actions);
        if (action == null) return;
        if (action.Kind == LibraryActionKind.TrustedScript && LibraryDialog.ShowMessage(host,
                $"Run this trusted script?\n\n{action.Target}", "Launch script", MessageBoxButtons.YesNo,
                MessageBoxIcon.Question, MessageBoxDefaultButton.Button2) != DialogResult.Yes) return;
        bool playStation = action.Kind == LibraryActionKind.PlayStation;
        if (playStation && BackgroundActivity.Streaming)
        {
            Notify("Disconnect the current stream before opening another.");
            return;
        }
        var saveMapping = ExoticSaveSync.Get(game.Path);
        if (saveMapping != null && ExoticSaveSync.Available && AppConfig.IsNotFalse(ExoticSaveSync.Before))
        {
            launching = true;
            try { await ExoticSaveSync.SyncAsync(game.Path, lifetime.Token); }
            catch (OperationCanceledException) when (lifetime.IsCancellationRequested) { return; }
            catch (Exception ex) when (ex is IOException or InvalidDataException or OperationCanceledException or HttpRequestException or InvalidOperationException or
                UnauthorizedAccessException or ArgumentException or System.Text.Json.JsonException or System.Xml.XmlException or KeyNotFoundException)
            {
                if (closed) return;
                WinXoticHealth.Failure("Save Sync", ex);
                if (ScreenNavigation.Message(host,
                    ex.Message + Environment.NewLine + "Play with the local save and skip synchronization for this session?",
                    "Save Sync", MessageBoxButtons.YesNo) != DialogResult.Yes) return;
                saveMapping = null;
            }
            finally { launching = false; }
            if (closed) return;
        }
        if (!ExoticSaveSync.TryEnterGame())
        {
            LibraryDialog.ShowMessage(host, "Wait for the current save transfer to finish and launch again.", "Save Sync");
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
                    ? QuickResumeSession.Track(game.Name, observed) : null;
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
                Notify("Could not launch " + game.Name + ": " + ex.Message);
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
            }
        }
    }

    // ---------- Original controller router (LibraryGamepad) bindings ----------

    internal void HandleGamepad(int pressed)
    {
        if (closed || launching) return;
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
        if (closed) return;
        if (WIn.Keyboard.FocusedElement is WC.Button { Tag: "CategoryChip" })
        {
            if (direction is 4 or 8) MoveCategoryFocus(direction == 4 ? -1 : 1);
            else if (direction == 2) shelfCenter?.Focus();
            else FocusActiveCategoryChip();
            return;
        }
        if (direction == 1 && WIn.Keyboard.FocusedElement is WC.Button { Tag: "ShelfItem" })
        {
            FocusActiveCategoryChip();
            return;
        }
        if (direction == 4) { MoveSelection(-1); return; }
        if (direction == 8) { MoveSelection(1); return; }
        if (WIn.Keyboard.FocusedElement is W.UIElement element)
        {
            var request = new WIn.TraversalRequest(direction == 1
                ? WIn.FocusNavigationDirection.Up : WIn.FocusNavigationDirection.Down);
            if (!element.MoveFocus(request)) shelfCenter?.Focus();
        }
    }

    internal void GamepadActivate()
    {
        if (closed || launching) return;
        if (WIn.Keyboard.FocusedElement is WCP.ButtonBase button)
        {
            button.RaiseEvent(new W.RoutedEventArgs(WCP.ButtonBase.ClickEvent));
            return;
        }
        TogglePausePlay();
    }

    internal void GamepadBack()
    {
        if (closed || launching) return;
        RequestExit();
    }

    internal void GamepadMute() => ToggleMute();
    internal void GamepadFavorite() => ToggleFavorite();
}
