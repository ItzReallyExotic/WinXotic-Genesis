using GHelper.UI;

namespace GHelper.Library;

internal static class TrailerPermissionDialog
{
    internal static TrailerPermission? ConfirmDownload(Form owner, Uri source, bool micro, bool bulk = false)
    {
        if (!TrailerPermission.Supported(source))
        {
            LibraryDialog.ShowMessage(owner, "Use an HTTPS video file or a supported video watch link. API and streaming endpoints cannot be copied.", "Trailer permission");
            return null;
        }
        bool youtube = TrailerPermission.YouTube(source);
        using var dialog = new LibraryDialog { Text = "Offline trailer permission", ClientSize = new Size(650,330), Padding = new Padding(12) };
        string slot = micro ? "micro clip" : "full trailer";
        var address = new TextBox { Dock = DockStyle.Top, ReadOnly = true,
            AccessibleName = "Offline source", Text = youtube ? YouTubeTrailerSearch.WatchUri(source.AbsoluteUri)?.AbsoluteUri
                ?? source.GetLeftPart(UriPartial.Path) : source.GetLeftPart(UriPartial.Path) };
        var summary = new CosmicLabel { Dock = DockStyle.Top, Height = 68, Text =
            $"Source {source.Host} / {slot}. Includes retries and local preview edits. " +
            (bulk ? "Saving this link also allows future bulk imports of this trailer. Clear the saved link to revoke." :
                "Applies to this queued request only. Cancel it in the import queue to revoke.") };
        var rights = new CheckBox { Dock = DockStyle.Top, Height = 42,
            Text = "I have the rights holder's permission to download and edit this video." };
        var platform = new CheckBox { Dock = DockStyle.Top, Height = 52, Visible = youtube,
            Text = "I have YouTube's separate permission to download this video with an external tool." };
        var actions = new FlowLayoutPanel { Dock = DockStyle.Bottom, AutoSize = true };
        var cancel = new RButton { Text = "Cancel", AutoSize = true, DialogResult = DialogResult.Cancel };
        var confirm = new RButton { Text = "Authorize this source", AutoSize = true, Enabled = false, DialogResult = DialogResult.OK };
        void Refresh(object? sender,EventArgs e) => confirm.Enabled = rights.Checked && (!youtube || platform.Checked);
        rights.CheckedChanged += Refresh;
        platform.CheckedChanged += Refresh;
        actions.Controls.AddRange([cancel,confirm]);
        dialog.Controls.AddRange([platform,rights,address,summary,actions]);
        dialog.CancelButton = cancel;
        dialog.ApplyTrailerChrome();
        if (ScreenNavigation.Show(owner,dialog) != DialogResult.OK || !confirm.Enabled) return null;
        return new(OfflineTrailer.Fingerprint(source),micro,rights.Checked,platform.Checked);
    }
}
