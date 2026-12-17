using GHelper.Mode;
using GHelper.UI;
using System.Diagnostics;

namespace GHelper.Library;

internal sealed partial class CosmicLibraryForm
{
    private ContextMenuStrip? gameMenu;

    private static ContextMenuStrip NewMenu() => new()
    {
        BackColor = Color.FromArgb(27, 29, 42), ForeColor = Color.FromArgb(239, 246, 249),
        ShowImageMargin = false
    };

    private void AddOption(ContextMenuStrip menu, string label, Action command) =>
        menu.Items.Add(label, null, (_, _) =>
        {
            menu.Close();
            BeginInvoke(() =>
            {
                if (!closing && !IsDisposed) command();
            });
        });

    private ContextMenuStrip MediaMenu()
    {
        var menu = NewMenu();
        AddOption(menu, "Library settings", () => OpenMediaSettings(false));
        AddOption(menu, "Fill missing library metadata and trailers", () => media.Enqueue(library.Games(), true, true));
        AddOption(menu, "Import All Missing Trailers", () => media.Enqueue(library.Games(), false, true, micro: false));
        AddOption(menu, "Import All Missing Micro Trailers", () => media.Enqueue(library.Games(), false, false, micro: true));
        AddOption(menu, "Verify Existing Media", () => media.Enqueue(library.Games(), false, false, verify: true));
        AddOption(menu, "View Import Queue", () => media.ShowQueue(this));
        AddOption(menu, "Download trailers for selected games", () => media.Enqueue(
            markedGames.Count > 0 ? library.Games().Where(game => markedGames.Contains(game.Path)) :
            Current is { } game ? [game] : [], false, true));
        AddOption(menu, "Refresh all game metadata", () => media.Enqueue(library.Games(), true, false));
        AddOption(menu, "Pause or resume media downloads", media.TogglePause);
        AddOption(menu, "Retry media downloads", media.Retry);
        AddOption(menu, "Check for media updates", async () => await UpdateMediaToolsAsync(false));
        AddOption(menu, "Repair media dependencies", async () => await UpdateMediaToolsAsync(true));
        AddOption(menu, "Manage media storage", async () => await ManageStorageAsync());
        AddOption(menu, "Copy assigned trailers to current storage", async () => await MigrateTrailersAsync(false));
        AddOption(menu, "Undo last trailer path migration", async () => await MigrateTrailersAsync(true));
        AddOption(menu, "Cancel trailer migration", () => migration?.Cancel());
        return menu;
    }

    private void ShowGameMenu(LibraryGame game, Control anchor, Point position)
    {
        gameMenu?.Dispose();
        var menu = NewMenu();
        gameMenu = menu;
        AddOption(menu, "Game artwork", EditArtwork);
        AddOption(menu, "Repair invalid cached artwork", async () => await RepairArtworkAsync(game));
        AddOption(menu, "Toggle favorite", ToggleFavorite);
        AddOption(menu, "Manage collections", EditCollections);
        AddOption(menu, "Launch actions", EditActions);
        AddOption(menu, "Game power profile", () => SetGamePowerProfile(game));
        AddOption(menu, "Remove from WinXotic library", () =>
        {
            if (ScreenNavigation.Message(this, $"Remove {game.Name} from the library? Game files and saves are kept.",
                "Remove game", MessageBoxButtons.YesNo) != DialogResult.Yes) return;
            try { library.RemoveFromCatalog(game.Path); media.Cancel(game.Path); RefreshPlatforms(); }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                Logger.Capture("Remove library entry", ex);
                status.Text = "The library entry could not be removed. See Health & Diagnostics.";
            }
        });
        AddOption(menu, "Edit metadata", EditMetadata);
        AddOption(menu, "Change platform", EditPlatform);
        AddOption(menu, markedGames.Contains(game.Path) ? "Unmark for bulk download" : "Mark for bulk download", () =>
        {
            if (!markedGames.Add(game.Path)) markedGames.Remove(game.Path);
            status.Text = $"{markedGames.Count} games marked for bulk download";
        });
        menu.Items.Add(new ToolStripSeparator());
        AddOption(menu, "Automatically find trailer", () => media.Enqueue([game], false, true));
        AddOption(menu, "Find or generate micro trailer", () => media.Enqueue([game], false, false, micro: true));
        AddOption(menu, "Retry failed retrieval", () => media.Retry(game.Path));
        if (OfflineTrailer.Available(library.Get(game.Path).Metadata?.LocalVideo))
            AddOption(menu, "Preview full trailer", () =>
            {
                trailersPaused = false;
                trailer.PlaySelected(library.Get(game.Path).Metadata?.LocalVideo);
            });
        AddOption(menu, "Search Steam trailers", async () => await SearchTrailersAsync(game));
        AddOption(menu, "Search YouTube trailers", async () => await SearchYouTubeAsync(game));
        AddOption(menu, "Save YouTube link without downloading", async () => await EnterYouTubeLinkAsync(game));
        if (YouTubeTrailerSearch.WatchUri(library.Get(game.Path).Metadata?.Trailer) is { } videoLink)
        {
            AddOption(menu, "Open YouTube trailer online", () => OpenTrailerLink(videoLink));
            AddOption(menu, "Download and Assign saved link", () => QueueAssignment(game, videoLink));
        }
        AddOption(menu, "Add trailer URL", () => EnterTrailerUrl(game, false));
        AddOption(menu, "Import local video", async () => await ImportVideoAsync(game));
        AddOption(menu, "Replace trailer", () => EnterTrailerUrl(game, true));
        AddOption(menu, "Import or replace local micro trailer", async () => await SaveMicroTrailerAsync(game, false));
        if (OfflineTrailer.Available(library.Get(game.Path).Metadata?.LocalVideo))
        {
            AddOption(menu, "Generate micro trailer", async () => await SaveMicroTrailerAsync(game, true));
            AddOption(menu, "Clip a specific segment", async () => await SaveMicroTrailerAsync(game, true, manual: true));
        }
        var previous = library.Get(game.Path).Metadata;
        if (OfflineTrailer.Available(previous?.PreviousFull))
            AddOption(menu, "Restore previous full trailer", async () => await RestoreTrailerAsync(game, false));
        if (OfflineTrailer.Available(previous?.PreviousMicro))
            AddOption(menu, "Restore previous micro trailer", async () => await RestoreTrailerAsync(game, true));
        if (OfflineTrailer.Available(library.Get(game.Path).Metadata?.LocalMicroVideo))
        {
            AddOption(menu, "Preview micro trailer", () =>
            {
                trailersPaused = false;
                trailer.PlayMicro(library.Get(game.Path).Metadata?.LocalMicroVideo);
            });
            AddOption(menu, "Remove micro trailer", () =>
            {
                if (ScreenNavigation.Message(this, "Remove the micro trailer association?", "Remove micro trailer",
                    MessageBoxButtons.YesNo) != DialogResult.Yes) return;
                RemoveOfflineTrailer(game, true);
            });
        }
        if (!string.IsNullOrWhiteSpace(library.Get(game.Path).Metadata?.Trailer))
            AddOption(menu, "Remove saved online link", () =>
            {
                var state = library.Get(game.Path);
                library.Save(game.Path, state with { Metadata = (state.Metadata ?? new()).WithTrailer("", false) });
                RefreshMedia(game.Path);
            });
        AddOption(menu, "Remove offline full trailer", () =>
        {
            RemoveOfflineTrailer(game, false);
        });
        AddOption(menu, "Refresh metadata", () => media.Enqueue([game], true, false));
        AddOption(menu, "Cancel queued media for this game", () => media.Cancel(game.Path));
        ScreenNavigation.Menu(this, game.Name, menu.Items);
    }

    private void SetGamePowerProfile(LibraryGame game)
    {
        using var dialog = new LibraryDialog { Text = "Game power profile", ClientSize = new Size(405, 116), Padding = new Padding(12) };
        var choices = new RComboBox { Dock = DockStyle.Top, DropDownStyle = ComboBoxStyle.DropDownList, AccessibleName = "Game power profile" };
        choices.DisplayMember = "Value";
        choices.ValueMember = "Key";
        choices.DataSource = Modes.GetDictonary().Prepend(new KeyValuePair<int, string>(-1, "Use current profile")).ToArray();
        choices.SelectedValue = game.Profile ?? -1;
        if (choices.SelectedIndex < 0) choices.SelectedIndex = 0;
        var save = Button("Save game profile", () => dialog.DialogResult = DialogResult.OK);
        save.Dock = DockStyle.Bottom;
        dialog.Controls.Add(choices);
        dialog.Controls.Add(save);
        dialog.AcceptButton = save;
        if (ScreenNavigation.Show(this, dialog) != DialogResult.OK || choices.SelectedValue is not int mode) return;
        library.Update(game with { Profile = mode >= 0 ? mode : null });
        RefreshPlatforms();
    }

    private async Task RepairArtworkAsync(LibraryGame game)
    {
        if (ScreenNavigation.Message(this, "Check cached artwork and replace only unreadable images with a verified match? The old cache file will be retained.",
            "Repair artwork", MessageBoxButtons.YesNo) != DialogResult.Yes) return;
        using var operation = CancellationTokenSource.CreateLinkedTokenSource(libraryLifetime.Token);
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
            if (!IsDisposed)
            {
                RefreshMedia(game.Path);
                status.Text = invalid == 0 ? "No unreadable artwork found." : $"Repaired {repaired} of {invalid} unreadable images.";
            }
        }
        catch (OperationCanceledException) when (closing) { }
        catch (Exception ex)
        {
            WinXoticHealth.Report("Artwork cache", "Action required", WinXoticHealth.Cause(ex));
            Logger.Capture("Artwork cache repair", ex);
            if (!IsDisposed) status.Text = "Artwork repair stopped. See Health & Diagnostics.";
        }
    }

    internal void ShowMediaStatus(string message)
    {
        if (!closing && !IsDisposed) status.Text = message;
    }

    internal void RefreshMedia(string path)
    {
        if (closing || IsDisposed) return;
        if (RefreshTrailerAssignment(path) && Visible) Select(selected, false);
        var item = visibleGames.FirstOrDefault(item => item.Game.Path.Equals(path, StringComparison.OrdinalIgnoreCase));
        if (item.Cover != null && artworkLoad is { IsCancellationRequested: false })
            _ = LoadCoversAsync([item], artworkLoad.Token);
    }

    private string TrailerQuery(LibraryGame game)
    {
        return YouTubeTrailerSearch.Query(game, library.Get(game.Path));
    }

    private void OpenTrailerLink(Uri uri)
    {
        try
        {
            trailer.Stop();
            Process.Start(new ProcessStartInfo(uri.AbsoluteUri) { UseShellExecute = true })?.Dispose();
        }
        catch (System.ComponentModel.Win32Exception ex) { status.Text = ex.Message; }
    }

    private async Task SearchYouTubeAsync(LibraryGame game)
    {
        using var screen = new LibraryDialog { Text = "Find a YouTube trailer", ClientSize = new Size(625, 360) };
        using var operation = CancellationTokenSource.CreateLinkedTokenSource(libraryLifetime.Token);
        screen.FormClosed += (_, _) => operation.Cancel();
        var results = new ListBox { Dock = DockStyle.Fill, AccessibleName = "Trailer candidates with channel names" };
        var message = new CosmicLabel { Text = "Searching YouTube…", Dock = DockStyle.Top, Height = 30 };
        var actions = new FlowLayoutPanel { Dock = DockStyle.Bottom, AutoSize = true };
        var preview = Button("Preview on YouTube", () =>
        {
            if (results.SelectedItem is YouTubeTrailerSearch.Candidate item) OpenTrailerLink(item.WatchUri);
        }, 6);
        var apply = Button("Save link", () => screen.DialogResult = DialogResult.OK);
        var assign = Button("Download and Assign", () => screen.DialogResult = DialogResult.Yes);
        assign.Enabled = apply.Enabled = preview.Enabled = false;
        results.SelectedIndexChanged += (_, _) => assign.Enabled = apply.Enabled = preview.Enabled = results.SelectedIndex >= 0;
        actions.Controls.AddRange([assign, apply, preview, Button("Search online", () => OpenTrailerSearch(game), 5)]);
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
        var action = await ScreenNavigation.ShowAsync(this, screen);
        if (results.SelectedItem is not YouTubeTrailerSearch.Candidate selectedVideo) return;
        if (action == DialogResult.Yes) { QueueAssignment(game, selectedVideo.WatchUri); return; }
        if (action != DialogResult.OK) return;
        var state = library.Get(game.Path);
        var metadata = state.Metadata ?? new();
        if (!string.IsNullOrWhiteSpace(metadata.Trailer) && metadata.Trailer != selectedVideo.WatchUri.AbsoluteUri &&
            ScreenNavigation.Message(this, "Replace the saved online trailer link?", "Save YouTube trailer",
                MessageBoxButtons.YesNo) != DialogResult.Yes) return;
        library.Save(game.Path, state with { Metadata = metadata.WithTrailer(selectedVideo.WatchUri.AbsoluteUri,
            metadata.Trailer == selectedVideo.WatchUri.AbsoluteUri && metadata.AuthorizedTrailer) });
        RefreshMedia(game.Path);
        status.Text = "YouTube trailer link saved.";
    }

    private void OpenTrailerSearch(LibraryGame game)
    {
        try
        {
            string query = Uri.EscapeDataString(TrailerQuery(game));
            OpenTrailerLink(new Uri("https://www.youtube.com/results?search_query=" + query));
        }
        catch (Exception ex) { status.Text = ex.Message; }
    }

    private async Task SearchTrailersAsync(LibraryGame game)
    {
        using var dialog = new LibraryDialog
        {
            Text = $"Find a trailer for {game.Name}", Icon = WinXoticBrand.AppIcon,
            ClientSize = new Size(575, 285), Padding = new Padding(12)
        };
        using var operation = CancellationTokenSource.CreateLinkedTokenSource(libraryLifetime.Token);
        dialog.FormClosed += (_, _) => operation.Cancel();
        var message = new GHelper.UI.CosmicLabel { Text = "Checking for an official Steam match…", Dock = DockStyle.Top, Height = 30 };
        var results = new ListBox { Dock = DockStyle.Fill, AccessibleName = "Official Steam trailers", IntegralHeight = false };
        var buttons = new FlowLayoutPanel { Dock = DockStyle.Bottom, AutoSize = true, Padding = new Padding(0, 7, 0, 0) };
        var use = LibraryButton("Use selected trailer", 0, primary: true);
        use.DialogResult = DialogResult.OK;
        use.Enabled = false;
        var preview = Button("Preview on Steam", () =>
        {
            if (results.SelectedItem is not LibraryMetadataProviders.SteamTrailer item) return;
            try
            {
                Process.Start(new ProcessStartInfo($"https://store.steampowered.com/app/{item.AppId}/") { UseShellExecute = true });
            }
            catch (Exception ex) { message.Text = ex.Message; }
        });
        preview.Enabled = false;
        results.SelectedIndexChanged += (_, _) => preview.Enabled = use.Enabled = results.SelectedIndex >= 0;
        buttons.Controls.AddRange([use, preview, Button("Search web", () => OpenTrailerSearch(game), 5),
            Button("Cancel", () => dialog.DialogResult = DialogResult.Cancel, 7)]);
        dialog.Controls.Add(results);
        dialog.Controls.Add(message);
        dialog.Controls.Add(buttons);
        dialog.AcceptButton = use;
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
        if (GHelper.UI.ScreenNavigation.Show(this, dialog) == DialogResult.OK && results.SelectedItem is LibraryMetadataProviders.SteamTrailer chosen)
            QueueAssignment(game, chosen.Source);
    }

    private async Task EnterYouTubeLinkAsync(LibraryGame game)
    {
        using var dialog = new LibraryDialog { Text = "Associate YouTube trailer", ClientSize = new Size(510, 125), Padding = new Padding(10) };
        var input = new TextBox { Text = YouTubeTrailerSearch.WatchUri(library.Get(game.Path).Metadata?.Trailer)?.AbsoluteUri ?? "",
            Dock = DockStyle.Top, PlaceholderText = "YouTube watch URL", AccessibleName = "YouTube watch URL" };
        var confirm = Button("Save link", () => dialog.DialogResult = DialogResult.OK);
        confirm.Dock = DockStyle.Bottom;
        dialog.Controls.Add(input);
        dialog.Controls.Add(confirm);
        dialog.AcceptButton = confirm;
        if (ScreenNavigation.Show(this, dialog) != DialogResult.OK) return;
        var link = YouTubeTrailerSearch.WatchUri(input.Text.Trim());
        if (link == null) { status.Text = "Enter a valid YouTube watch or share link."; return; }
        var state = library.Get(game.Path);
        var metadata = state.Metadata ?? new();
        if (!string.IsNullOrWhiteSpace(metadata.Trailer) && metadata.Trailer != link.AbsoluteUri &&
            ScreenNavigation.Message(this, "Replace the saved trailer link? Local media will be kept.",
                "Replace trailer link", MessageBoxButtons.YesNo) != DialogResult.Yes) return;
        var token = libraryLifetime.Token;
        try
        {
            if (!await YouTubeTrailerSearch.IsPublicVideoAsync(link, token))
            {
                status.Text = "YouTube did not report an available public or unlisted video.";
                return;
            }
            token.ThrowIfCancellationRequested();
            state = library.Get(game.Path);
            library.Save(game.Path, state with { Metadata = (state.Metadata ?? new()).WithTrailer(link.AbsoluteUri, false) });
            RefreshMedia(game.Path);
            status.Text = "YouTube link verified and saved.";
        }
        catch (OperationCanceledException) when (token.IsCancellationRequested) { }
        catch (Exception ex) when (ex is HttpRequestException or IOException or OperationCanceledException or System.Text.Json.JsonException)
        {
            Logger.Capture("Verify YouTube trailer link", ex);
            if (!IsDisposed) status.Text = "YouTube verification failed. Existing media was kept. Retry from Game Options.";
        }
    }

    private void EnterTrailerUrl(LibraryGame game, bool replace)
    {
        using var dialog = new LibraryDialog
        {
            Text = replace ? "Replace trailer" : "Add trailer URL", ClientSize = new Size(580, 142),
            Padding = new Padding(12), FormBorderStyle = FormBorderStyle.FixedDialog
        };
        var url = new TextBox { Dock = DockStyle.Top, AccessibleName = "Authorized HTTPS trailer URL" };
        var note = new GHelper.UI.CosmicLabel { Text = "Enter an HTTPS link for a video you have permission to download.", Dock = DockStyle.Top, Height = 24 };
        var buttons = new FlowLayoutPanel { Dock = DockStyle.Bottom, AutoSize = true };
        var download = Button("Download and Assign", () => dialog.DialogResult = DialogResult.OK, 0, primary: true);
        buttons.Controls.Add(download);
        if (replace) buttons.Controls.Add(Button("Choose a local video", () => dialog.DialogResult = DialogResult.Retry));
        var cancel = Button("Cancel", () => dialog.DialogResult = DialogResult.Cancel, 7);
        buttons.Controls.Add(cancel);
        dialog.Controls.Add(url);
        dialog.Controls.Add(note);
        dialog.Controls.Add(buttons);
        dialog.AcceptButton = download;
        dialog.CancelButton = cancel;
        dialog.ApplyTrailerChrome();
        var result = GHelper.UI.ScreenNavigation.Show(this, dialog);
        if (result == DialogResult.Retry) { _ = ImportVideoAsync(game); return; }
        if (result != DialogResult.OK) return;
        if (!Uri.TryCreate(url.Text.Trim(), UriKind.Absolute, out var parsed) || parsed.Scheme != Uri.UriSchemeHttps)
        {
            status.Text = "Enter a valid HTTPS trailer address.";
            return;
        }
        QueueAssignment(game, parsed);
    }

    private void QueueAssignment(LibraryGame game, Uri source)
    {
        if (source.Scheme != Uri.UriSchemeHttps || source.UserInfo.Length != 0)
        {
            status.Text = "Use an HTTPS video link without credentials.";
            return;
        }
        using var dialog = new LibraryDialog { Text = "Download and Assign", ClientSize = new Size(540, 170), Padding = new Padding(12) };
        var note = new CosmicLabel { Dock = DockStyle.Top, Height = 75, Text =
            $"Download from {source.Host} only with permission. Micro creates an edited clip. " +
            "Choose a slot to replace. The other slot, saved link and original files are kept." };
        var actions = new FlowLayoutPanel { Dock = DockStyle.Bottom, AutoSize = true };
        var cancel = Button("Cancel", () => dialog.DialogResult = DialogResult.Cancel);
        actions.Controls.AddRange([Button("Full trailer", () => dialog.DialogResult = DialogResult.OK),
            Button("Micro clip", () => dialog.DialogResult = DialogResult.Yes), cancel]);
        dialog.Controls.AddRange([note, actions]);
        dialog.CancelButton = cancel;
        dialog.ApplyTrailerChrome();
        var choice = ScreenNavigation.Show(this, dialog);
        if (choice is not (DialogResult.OK or DialogResult.Yes)) return;
        bool full = choice == DialogResult.OK;
        if (TrailerPermissionDialog.ConfirmDownload(this,source,!full) is not { } consent) return;
        if (media.Enqueue([game], false, full, true, source.AbsoluteUri, micro: !full, permission: consent))
            status.Text = full ? "Offline full trailer queued." : "Offline micro clip queued.";
    }

    private void RemoveOfflineTrailer(LibraryGame game, bool micro)
    {
        try
        {
            media.Cancel(game.Path);
            library.AssignTrailer(game.Path, library.Get(game.Path).Metadata, "", micro);
            RefreshMedia(game.Path);
            status.Text = "Offline association removed. Cached files kept.";
        }
        catch (Exception ex) { status.Text = ex.Message; }
    }

    private async Task ImportVideoAsync(LibraryGame game)
    {
        using var picker = new OpenFileDialog
        {
            Filter = "Video files|*.mp4;*.m4v;*.wmv;*.mov;*.mkv;*.webm",
            CheckFileExists = true
        };
        if (LibraryDialog.ShowPicker(this, picker) != DialogResult.OK) return;
        media.Cancel(game.Path);
        var token = libraryLifetime.Token;
        try
        {
            var before = library.Get(game.Path).Metadata;
            string path = picker.FileName;
            string target = await Task.Run(() => TrailerDownload.ImportLocalAsync(game.Path, path, token), token);
            token.ThrowIfCancellationRequested();
            library.AssignTrailer(game.Path, before, target, false);
            RefreshMedia(game.Path);
            status.Text = $"Local trailer imported for {game.Name}";
        }
        catch (OperationCanceledException) when (token.IsCancellationRequested) { }
        catch (Exception ex) { if (!IsDisposed) status.Text = ex.Message; }
    }

    private bool savingMicroTrailer;

    private async Task RestoreTrailerAsync(LibraryGame game, bool micro)
    {
        if (savingMicroTrailer) return;
        savingMicroTrailer = true;
        try
        {
            var before = library.Get(game.Path).Metadata;
            string? file = micro ? before?.PreviousMicro : before?.PreviousFull;
            using var timeout = CancellationTokenSource.CreateLinkedTokenSource(libraryLifetime.Token);
            timeout.CancelAfter(TimeSpan.FromMinutes(1));
            if (!OfflineTrailer.Available(file) || !await TrailerDownload.IsPlayableAsync(file, micro, timeout.Token))
                throw new IOException("Previous trailer is missing or could not be decoded.");
            timeout.Token.ThrowIfCancellationRequested();
            library.AssignTrailer(game.Path, before, file!, micro, restore: true);
            RefreshMedia(game.Path);
            status.Text = "Previous trailer restored.";
        }
        catch (Exception ex) { if (!IsDisposed) status.Text = ex.Message; }
        finally { savingMicroTrailer = false; }
    }

    private TrailerDownload.Segment? PickSegment()
    {
        using var dialog = new LibraryDialog { Text = "Clip micro trailer", ClientSize = new Size(418, 162), Padding = new Padding(12) };
        var fields = new TableLayoutPanel { Dock = DockStyle.Top, ColumnCount = 2, AutoSize = true };
        NumericUpDown Field(string title, decimal min, decimal max, decimal initial)
        {
            var input = new NumericUpDown { Minimum = min, Maximum = max, DecimalPlaces = 1, Increment = 0.1m,
                Value = initial, Width = 125, AccessibleName = title };
            fields.Controls.Add(new CosmicLabel { Text = title, AutoSize = true });
            fields.Controls.Add(input);
            return input;
        }
        var start = Field("Start in seconds", 0, 86400, 0);
        var length = Field("Duration (1 to 30 seconds)", 1, 30, Math.Clamp(AppConfig.Get("cosmic_micro_seconds", 6), 5, 10));
        var actions = new FlowLayoutPanel { Dock = DockStyle.Bottom, AutoSize = true };
        var cancel = Button("Cancel", () => dialog.DialogResult = DialogResult.Cancel);
        actions.Controls.AddRange([Button("Save clip", () => dialog.DialogResult = DialogResult.OK), cancel]);
        dialog.Controls.AddRange([fields, actions]);
        dialog.CancelButton = cancel;
        dialog.ApplyTrailerChrome();
        return ScreenNavigation.Show(this, dialog) == DialogResult.OK
            ? new TrailerDownload.Segment((double)start.Value, (double)length.Value) : null;
    }

    private async Task SaveMicroTrailerAsync(LibraryGame game, bool generate, bool manual = false)
    {
        if (savingMicroTrailer) return;
        savingMicroTrailer = true;
        var token = libraryLifetime.Token;
        try
        {
            var existing = library.Get(game.Path).Metadata;
            string? input = existing?.LocalVideo;
            if (generate)
            {
                if (!File.Exists(input)) return;
                if (ScreenNavigation.Message(this, "Generate a preview only if the platform and rights holder authorize editing this video. Continue?",
                    "Generate micro trailer", MessageBoxButtons.YesNo) != DialogResult.Yes) return;
            }
            else
            {
                using var picker = new OpenFileDialog { Filter = "Video files|*.mp4;*.m4v;*.wmv;*.mov;*.mkv;*.webm", CheckFileExists = true };
                if (await ScreenNavigation.PickAsync(this, picker) != DialogResult.OK) return;
                input = picker.FileName;
            }
            var selection = manual ? PickSegment() : null;
            if (manual && selection == null) return;
            status.Text = generate ? "Generating micro trailer…" : "Checking micro trailer…";
            using var timeout = CancellationTokenSource.CreateLinkedTokenSource(token);
            timeout.CancelAfter(TimeSpan.FromMinutes(2));
            string target = await Task.Run(() => TrailerDownload.CreateMicroTrailerAsync(game.Path, input!, generate, timeout.Token, selection), timeout.Token);
            token.ThrowIfCancellationRequested();
            library.AssignTrailer(game.Path, existing, target, true, derivedFromFull: generate);
            WinXoticHealth.Report("Micro trailers", "Healthy", "Video decoded and association committed");
            RefreshMedia(game.Path);
            status.Text = "Micro trailer saved.";
        }
        catch (OperationCanceledException) when (token.IsCancellationRequested) { }
        catch (Exception ex)
        {
            WinXoticHealth.Report("Micro trailers", "Action required", WinXoticHealth.Cause(ex));
            Logger.Capture("Micro trailer import or generation", ex);
            if (!IsDisposed) status.Text = ex is OperationCanceledException ? "Micro trailer operation timed out." : ex.Message;
        }
        finally { savingMicroTrailer = false; }
    }

    private async Task UpdateMediaToolsAsync(bool repair)
    {
        status.Text = repair ? "Reinstalling media dependencies…" : "Checking for stable media tool updates…";
        var token = libraryLifetime.Token;
        try
        {
            await Task.Run(() => MediaDependencies.UpdateAsync(repair, false, token), token);
            if (!IsDisposed) status.Text = MediaDependencies.Status();
        }
        catch (OperationCanceledException) when (token.IsCancellationRequested) { }
        catch (Exception ex) { if (!IsDisposed) status.Text = ex.Message; }
    }

    private CancellationTokenSource? migration;

    private async Task MigrateTrailersAsync(bool undo)
    {
        if (migration != null || media.Busy || savingMicroTrailer)
        { status.Text = "Wait for current media work to finish."; return; }
        string root = TrailerDownload.Root;
        string prompt = undo ? "Restore paths from the last migration? Copies will be retained." :
            $"Copy assigned local MP4, M4V and WMV files, including previous versions, to {root}?\nOriginal files stay in place. A successful migration replaces the previous undo record.";
        if (LibraryDialog.ShowMessage(this, prompt, "Trailer paths", MessageBoxButtons.YesNo,
                MessageBoxIcon.Question, MessageBoxDefaultButton.Button2) != DialogResult.Yes) return;
        if (migration != null || media.Busy || savingMicroTrailer || closing) return;
        using var operation = CancellationTokenSource.CreateLinkedTokenSource(libraryLifetime.Token);
        migration = operation;
        var progress = new Progress<int>(count =>
        {
            if (!IsDisposed && migration == operation) status.Text = $"Trailer migration: {count} titles prepared";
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
            if (!IsDisposed && !closing) { UpdateTrailerAction(); RefreshSelectedTrailer(); status.Text = result; }
        }
        catch (OperationCanceledException) when (operation.IsCancellationRequested)
        { if (!IsDisposed) status.Text = "Migration canceled. Completed copies were retained."; }
        catch (Exception ex) when (ex is IOException or InvalidDataException or UnauthorizedAccessException or
            System.Text.Json.JsonException or ArgumentException or InvalidOperationException or NotSupportedException)
        { if (!IsDisposed) status.Text = ex.Message; }
        finally { migration = null; }
    }

    private async Task ManageStorageAsync()
    {
        if (migration != null || media.Busy || savingMicroTrailer) { status.Text = "Wait for media work before clearing unused cache."; return; }
        var token = libraryLifetime.Token;
        try
        {
            var files = await Task.Run(TrailerDownload.StorageSnapshot, token);
            if (IsDisposed) return;
            var retained = library.RetainedTrailers();
            var unused = files.Where(entry => entry.Managed && !retained.Contains(entry.File)).ToArray();
            string summary = $"{files.Sum(entry => entry.Bytes) / 1048576d:N1} MiB used in {TrailerDownload.Root}. " +
                $"{unused.Sum(entry => entry.Bytes) / 1048576d:N1} MiB reclaimable.";
            if (unused.Length == 0) { status.Text = summary; return; }
            if (LibraryDialog.ShowMessage(this, summary + $"\n\nClear {unused.Length} unused trailer files?", "Media storage",
                    MessageBoxButtons.YesNo, MessageBoxIcon.Question, MessageBoxDefaultButton.Button2) != DialogResult.Yes) return;
            if (migration != null || media.Busy || savingMicroTrailer) { status.Text = "Wait for media work before clearing unused cache."; return; }
            int cleared = await Task.Run(() => TrailerDownload.ClearApproved(library, unused, token), token);
            if (!IsDisposed) status.Text = $"Cleared {cleared} unused trailer files. Preserved {unused.Length-cleared} since review.";
        }
        catch (OperationCanceledException) when (token.IsCancellationRequested) { }
        catch (Exception ex) { if (!IsDisposed) status.Text = ex.Message; }
    }
}
