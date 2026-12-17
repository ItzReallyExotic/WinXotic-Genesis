using GHelper.UI;
using System.Diagnostics;

namespace GHelper.Library;

internal sealed class LibraryMetadataForm : LibraryDialog
{
    private static readonly string[] Labels =
        ["Metadata search title", "Description", "Genres", "Platforms", "Developers", "Publishers", "Release date", "Trailer URL", "Local trailer"];
    private readonly TextBox[] fields;
    private readonly Label status = new GHelper.UI.CosmicLabel() { AutoSize = true, MaximumSize = new Size(620, 0) };
    private readonly ComboBox priority = new RComboBox { DropDownStyle = ComboBoxStyle.DropDownList, AccessibleName = "Metadata provider priority" };
    private readonly LibraryGame game;
    private readonly GameLibrary library;
    private readonly CancellationTokenSource lifetime = new();
    private bool busy;
    private string source;
    private string? approvedTrailer;
    private TrailerPermission? permission;
    private LibraryMetadata extra;

    internal LibraryMetadataForm(GameLibrary library, LibraryGame game, LibraryMetadata metadata)
    {
        this.library = library; this.game = game; extra = metadata;
        source = metadata.Source;
        approvedTrailer = metadata.AuthorizedTrailer ? metadata.Trailer : null;
        permission = metadata.Permission;
        Text = "Game metadata";
        Icon = WinXoticBrand.AppIcon;
        Size = new Size(700, 555);
        StartPosition = FormStartPosition.CenterParent;
        string[] values = [game.Name, metadata.Description, metadata.Genres, metadata.Platforms,
            metadata.Developers, metadata.Publishers, metadata.Released, metadata.Trailer, metadata.LocalVideo];
        fields = values.Select((value, row) => new TextBox
        {
            Text = value, AccessibleName = Labels[row], Dock = DockStyle.Fill, Multiline = row == 1,
            ScrollBars = row == 1 ? ScrollBars.Vertical : ScrollBars.None, ReadOnly = row == 8
        }).ToArray();
        var grid = new TableLayoutPanel { Dock = DockStyle.Fill, Padding = new Padding(12), ColumnCount = 2, AutoScroll = true };
        HiddenScrollbars.Attach(grid);
        grid.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 146));
        grid.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        for (int index = 0; index < fields.Length; index++)
        {
            grid.RowStyles.Add(new RowStyle(SizeType.Absolute, index == 1 ? 91 : 29));
            grid.Controls.Add(new GHelper.UI.CosmicLabel { Text = Labels[index], Dock = DockStyle.Fill, TextAlign = ContentAlignment.MiddleLeft }, 0, index);
            grid.Controls.Add(fields[index], 1, index);
        }

        priority.Items.AddRange(["Steam first", "IGDB first"]);
        priority.SelectedIndex = AppConfig.Is("cosmic_igdb_first") ? 1 : 0;
        priority.SelectedIndexChanged += (_, _) => AppConfig.Set("cosmic_igdb_first", priority.SelectedIndex);
        grid.RowStyles.Add(new RowStyle(SizeType.Absolute, 30));
        grid.Controls.Add(new GHelper.UI.CosmicLabel { Text = "Provider priority", Dock = DockStyle.Fill, TextAlign = ContentAlignment.MiddleLeft }, 0, fields.Length);
        grid.Controls.Add(priority, 1, fields.Length);

        var actions = new FlowLayoutPanel { Dock = DockStyle.Bottom, Height = 104, Padding = new Padding(7), WrapContents = true };
        actions.Controls.AddRange([Button("Fetch missing metadata", FetchAsync), Button("Import local trailer", ImportAsync),
            Button("Search trailers", SearchTrailersAsync), Button("Open trailer URL", OpenTrailerAsync),
            Button("Download and Assign", CacheTrailerAsync), Button("Download tools", ConfigureToolsAsync)]);
        var save = new RButton { Text = "Save", DialogResult = DialogResult.OK, AutoSize = true };
        actions.Controls.Add(save);
        actions.Controls.Add(status);
        status.Text = LibraryMetadataProviders.IgdbAvailable ? "IGDB available." : "IGDB needs a client ID and a client secret or access token.";
        Controls.Add(grid);
        Controls.Add(actions);
        AcceptButton = save;
        FormClosed += (_, _) =>
        {
            lifetime.Cancel();
            lifetime.Dispose();
        };
    }

    internal string GameTitle => fields[0].Text.Trim();

    internal LibraryMetadata Metadata => new(fields[1].Text.Trim(), fields[2].Text.Trim(), fields[3].Text.Trim(),
        fields[4].Text.Trim(), fields[5].Text.Trim(), fields[6].Text.Trim(), source, fields[7].Text.Trim(), fields[8].Text,
        approvedTrailer == fields[7].Text.Trim(), extra.LocalMicroVideo, extra.CoverUrl, extra.BackgroundUrl, extra.IgdbId,
        extra.Trailer == fields[7].Text.Trim() ? extra.TrailerKind : "",
        extra.FullSourceHash, extra.MicroSourceHash, extra.PreviousFull, extra.PreviousMicro,
        extra.PreviousFullHash, extra.PreviousMicroHash, approvedTrailer == fields[7].Text.Trim() ? permission : null);

    private static RButton Button(string title, Func<Task> action)
    {
        var button = new RButton { Text = title, AutoSize = true };
        button.Click += async (_, _) => await action();
        return button;
    }

    private async Task FetchAsync()
    {
        if (busy) return;
        busy = true;
        status.Text = "Checking metadata providers…";
        var token = lifetime.Token;
        try
        {
            var data = await LibraryMetadataProviders.FindAsync(game, GameTitle, priority.SelectedIndex == 1, token);
            if (IsDisposed || token.IsCancellationRequested) return;
            if (data == null) { status.Text = "No exact match. Try a different title or edit the fields."; return; }
            var merged = Metadata.FillFrom(data); extra = merged;
            fields[1].Text = merged.Description;
            fields[2].Text = merged.Genres;
            fields[3].Text = merged.Platforms;
            fields[4].Text = merged.Developers;
            fields[5].Text = merged.Publishers;
            fields[6].Text = merged.Released;
            fields[7].Text = merged.Trailer;
            source = merged.Source;
            status.Text = "Missing fields filled from " + data.Source + ".";
        }
        catch (OperationCanceledException) when (token.IsCancellationRequested) { }
        catch (Exception ex) { if (!IsDisposed) status.Text = ex.Message; }
        finally { busy = false; }
    }

    private async Task ImportAsync()
    {
        if (busy) return;
        using var picker = new OpenFileDialog
        {
            Filter = "Video files (*.mp4;*.wmv;*.m4v)|*.mp4;*.wmv;*.m4v", CheckFileExists = true, RestoreDirectory = true
        };
        if (LibraryDialog.ShowPicker(this, picker) != DialogResult.OK) return;

        busy = true;
        var token = lifetime.Token;
        status.Text = "Caching local trailer…";
        try
        {
            string sourceFile = picker.FileName;
            string target = await Task.Run(() => TrailerDownload.ImportLocalAsync(game.Path, sourceFile, token), token);
            if (!IsDisposed && !token.IsCancellationRequested)
            {
                library.AssignTrailer(game.Path, extra, target, false);
                extra = extra with { LocalVideo = target, FullSourceHash = "" };
                fields[8].Text = target;
                status.Text = "Offline full trailer assigned. Other changes still need Save.";
            }
        }
        catch (OperationCanceledException) when (token.IsCancellationRequested) { }
        catch (Exception ex) { if (!IsDisposed) status.Text = ex.Message; }
        finally { busy = false; }
    }

    private Task SearchTrailersAsync() => OpenAsync("https://www.youtube.com/results?search_query=" +
        Uri.EscapeDataString(GameTitle + " official game trailer"));

    private Task OpenTrailerAsync() => OpenAsync(fields[7].Text.Trim());

    private async Task CacheTrailerAsync()
    {
        if (busy) return;
        if (!Uri.TryCreate(fields[7].Text.Trim(), UriKind.Absolute, out var uri) || uri.Scheme != Uri.UriSchemeHttps)
        {
            status.Text = "Enter an HTTPS trailer URL.";
            return;
        }
        if (TrailerPermissionDialog.ConfirmDownload(this,uri,false,true) is not { } consent) return;
        busy = true;
        var token = lifetime.Token;
        using var download = CancellationTokenSource.CreateLinkedTokenSource(token);
        download.CancelAfter(TimeSpan.FromMinutes(4));
        status.Text = "Caching trailer…";
        try
        {
            string video = await TrailerDownload.CacheAsync(game.Path, uri, download.Token, permission: consent);
            if (!IsDisposed && !token.IsCancellationRequested)
            {
                library.AssignTrailer(game.Path, extra, video, false, uri);
                extra = extra with { LocalVideo = video, FullSourceHash = OfflineTrailer.Fingerprint(uri) };
                fields[8].Text = video;
                approvedTrailer = uri.AbsoluteUri;
                permission = consent;
                status.Text = "Offline full trailer assigned. Other changes still need Save.";
            }
        }
        catch (OperationCanceledException) when (token.IsCancellationRequested) { }
        catch (OperationCanceledException) { if (!IsDisposed) status.Text = "Trailer download timed out."; }
        catch (Exception ex) { if (!IsDisposed) status.Text = ex.Message; }
        finally { busy = false; }
    }

    private Task ConfigureToolsAsync()
    {
        using var dialog = new LibraryDialog
        {
            Text = "Trailer download tools", Icon = WinXoticBrand.AppIcon, ClientSize = new Size(460, 153),
            StartPosition = FormStartPosition.CenterParent
        };
        var yt = new TextBox { Dock = DockStyle.Top, AccessibleName = "yt-dlp executable path",
            PlaceholderText = "yt-dlp.exe path (leave empty for PATH detection)", Text = AppConfig.GetString("cosmic_ytdlp", "") };
        var ff = new TextBox { Dock = DockStyle.Top, AccessibleName = "FFmpeg executable path",
            PlaceholderText = "ffmpeg.exe path (leave empty for PATH detection)", Text = AppConfig.GetString("cosmic_ffmpeg", "") };
        var quality = new RComboBox { Dock = DockStyle.Top, DropDownStyle = ComboBoxStyle.DropDownList, AccessibleName = "YouTube trailer quality" };
        int[] heights = [480, 720, 1080];
        quality.Items.AddRange(["480p", "720p", "1080p"]);
        int index = Array.IndexOf(heights, AppConfig.Get("cosmic_trailer_quality", 720));
        quality.SelectedIndex = index < 0 ? 1 : index;
        var save = new RButton { Text = "Save", Dock = DockStyle.Bottom, Height = 35, DialogResult = DialogResult.OK };
        dialog.Controls.Add(quality);
        dialog.Controls.Add(ff);
        dialog.Controls.Add(yt);
        dialog.Controls.Add(save);
        dialog.AcceptButton = save;
        if (GHelper.UI.ScreenNavigation.Show(this, dialog) == DialogResult.OK)
        {
            AppConfig.Set("cosmic_ytdlp", yt.Text.Trim());
            AppConfig.Set("cosmic_ffmpeg", ff.Text.Trim());
            AppConfig.Set("cosmic_trailer_quality", heights[quality.SelectedIndex]);
            status.Text = $"yt-dlp: {(TrailerDownload.FindTool("cosmic_ytdlp", "yt-dlp.exe") != null ? "found" : "missing")} · FFmpeg: {(TrailerDownload.FindTool("cosmic_ffmpeg", "ffmpeg.exe") != null ? "found" : "missing")}";
        }
        return Task.CompletedTask;
    }

    private async Task OpenAsync(string target)
    {
        if (!Uri.TryCreate(target, UriKind.Absolute, out var uri) || uri.Scheme != Uri.UriSchemeHttps)
        {
            status.Text = "Enter an HTTPS trailer URL.";
            return;
        }
        try
        {
            await Task.Run(() => Process.Start(new ProcessStartInfo(uri.AbsoluteUri) { UseShellExecute = true })?.Dispose());
        }
        catch (Exception ex) { if (!IsDisposed) status.Text = ex.Message; }
    }
}
