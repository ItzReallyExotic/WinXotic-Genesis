namespace GHelper.Library;

internal sealed partial class CosmicLibraryForm
{
    private bool trailersPaused;
    private event Action? TrailerActionUpdated;

    private void TrackPlaybackWindow(Action<bool> restoreBrowsing)
    {
        // ScreenNavigation embeds the library inside the HUD. Windows activation
        // follows the outer form, not the child returned by FindForm().
        Form? owner = null;
        void Bind(Form? next)
        {
            if (owner == next) return;
            if (owner != null)
            {
                owner.Deactivate -= LeaveWindow;
                owner.Activated -= EnterWindow;
            }
            owner = next;
            if (owner == null) return;
            owner.Deactivate += LeaveWindow;
            owner.Activated += EnterWindow;
        }

        void LeaveWindow(object? sender, EventArgs args)
        {
            if (sender != owner || closing || IsDisposed || Disposing) return;
            restoreBrowsing(false);
            if (AppConfig.IsNotFalse("cosmic_trailer_stop_inactive")) trailer.Suspend();
        }

        void EnterWindow(object? sender, EventArgs args)
        {
            if (sender != owner || closing || IsDisposed || Disposing || !presentationReady ||
                !Visible || heroArt.ShowAmbientOnly) return;
            if (fullscreenBrowsing) restoreBrowsing(true);
            RefreshSelectedTrailer();
        }

        void RefreshOwner(object? sender, EventArgs args) =>
            Bind(!closing && Visible && !Disposing && !IsDisposed ? TopLevelControl as Form : null);
        VisibleChanged += RefreshOwner;
        ParentChanged += RefreshOwner;
        FormClosed += (_, _) => Bind(null);
        Disposed += (_, _) => Bind(null);
        RefreshOwner(null, EventArgs.Empty);
    }

    private void RefreshSelectedTrailer()
    {
        if (!presentationReady || closing || IsDisposed || !Visible || launching || editingTrailerSettings || trailersPaused ||
            consolePrompt.Visible || heroArt.ShowAmbientOnly || Current is not { } game ||
            (fullscreenBrowsing && AppConfig.Is("cosmic_console_low_power"))) return;
        if (!ContainsFocus && AppConfig.IsNotFalse("cosmic_trailer_stop_inactive")) return;
        if (trailer.ManualFor(library.Get(game.Path).Metadata)) return;
        var plan = TrailerFor(game, false);
        trailer.Select(plan.Path, plan.Micro, plan.Next, library.Get(game.Path).Metadata);
    }

    private OfflineTrailer TrailerFor(LibraryGame game, bool manual = true) =>
        OfflineTrailer.Resolve(library.Get(game.Path).Metadata, AppConfig.Get("cosmic_trailer_presentation", 0), manual);

    private void ToggleTrailerPlayback()
    {
        if (trailer.HasRequest)
        {
            trailersPaused = true;
            trailer.Stop();
        }
        else if (Current is { } current)
        {
            trailersPaused = false;
            trailer.PlaySelected(TrailerFor(current), library.Get(current.Path).Metadata);
        }
        UpdateTrailerAction();
    }

    internal bool RefreshTrailerAssignment(string path)
    {
        if (closing || IsDisposed || Current?.Path.Equals(path, StringComparison.OrdinalIgnoreCase) != true) return false;
        // A queue can finish while the library is hidden or autoplay is disabled.
        trailer.RefreshAssignment(library.Get(path).Metadata);
        UpdateTrailerAction();
        return true;
    }

    private void UpdateTrailerAction()
    {
        if (closing || trailerAction.IsDisposed) return;
        trailerAction.Enabled = trailer.HasRequest || Current is { } current && TrailerFor(current).Path != null;
        string label = trailer.HasRequest ? "Stop trailer" : trailersPaused ? "Resume trailers" : "Play trailer";
        trailerAction.Text = trailerAction.AccessibleName = label;
        TrailerActionUpdated?.Invoke();
    }
}
