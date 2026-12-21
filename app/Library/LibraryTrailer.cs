using System.Diagnostics;
using System.Runtime.InteropServices;
using GHelper.UI;

namespace GHelper.Library;

internal sealed partial class LibraryTrailer : IDisposable
{
    private readonly Panel surface;
    private readonly PictureBox fallback;
    private readonly System.Windows.Forms.Timer delay = new();
    private readonly System.Windows.Forms.Timer health = new() { Interval = 200 };
    private readonly System.Windows.Forms.Timer transition = new() { Interval = 16 };
    private long transitionStart;
    private PlayerHost? host;
    private Form? window;
    private bool disposed;
    private int requestGeneration;
    private string? pending;
    private string? playingPath;
    private string? followup;
    private string? sequenceStart;
    private OfflineTrailer alternate;
    private OfflineTrailer recoveredFrom;
    private bool microPreview;
    private bool manualRequest;
    private OfflineTrailer? completed;
    private long playStarted;
    private int startupTicks;
    private bool playbackConfigured;
    // Queue completions can arrive while a prompt, pause or focus gate suppresses
    // normal selection refresh. Retire stale media before another decoder tick.
    internal void RefreshAssignment(LibraryMetadata? slots)
    {
        if (disposed || (pending ?? playingPath) is not { } path) return;
        if (!path.Equals(microPreview ? slots?.LocalMicroVideo : slots?.LocalVideo, StringComparison.OrdinalIgnoreCase) ||
            followup != null && !followup.Equals(slots?.LocalVideo, StringComparison.OrdinalIgnoreCase))
        {
            Stop();
            return;
        }
        // A late alternate may replace the fallback without disrupting the active clip.
        // Never grant a second retry after recovery or the micro-to-full handoff.
        if (recoveredFrom.Path == null && sequenceStart == null)
            alternate = new OfflineTrailer(path, microPreview).Alternate(slots);
    }

    internal bool ManualFor(LibraryMetadata? slots)
    {
        if (!manualRequest || (pending ?? playingPath) is not { } path) return false;
        return path.Equals(microPreview ? slots?.LocalMicroVideo : slots?.LocalVideo, StringComparison.OrdinalIgnoreCase)
            && (followup == null || followup.Equals(slots?.LocalVideo, StringComparison.OrdinalIgnoreCase))
            && (alternate.Path == null || alternate.Path.Equals(alternate.Micro ? slots?.LocalMicroVideo : slots?.LocalVideo,
                StringComparison.OrdinalIgnoreCase));
    }

    internal bool HasRequest => pending != null || playingPath != null || host != null;
    internal event Action? StateChanged;

    internal LibraryTrailer(Panel surface, PictureBox fallback)
    {
        this.surface = surface;
        surface.VisibleChanged += SurfaceVisibilityChanged;
        surface.Disposed += SurfaceDisposed;
        this.fallback = fallback;
        transition.Tick += (_, _) =>
        {
            double progress = Math.Clamp(Stopwatch.GetElapsedTime(transitionStart).TotalMilliseconds / 170d, 0, 1);
            if (progress >= 1)
            {
                transition.Stop();
                fallback.Hide();
                ScreenNavigation.SetSurfaceOpacity(fallback, 255);
            }
            else ScreenNavigation.SetSurfaceOpacity(fallback, (byte)(255 * (1 - progress)));
        };
        delay.Tick += (_, _) =>
        {
            delay.Stop();
            if (pending is { } file) Play(file);
        };
        health.Tick += (_, _) =>
        {
            if (host == null) { health.Stop(); return; }
            if (!surface.Visible || window?.WindowState == FormWindowState.Minimized)
            {
                Stop();
                return;
            }
            try
            {
                // WMP can pass through MediaEnded between health ticks and settle at Stopped.
                // Stopped is also normal during startup, before the first Playing observation.
                var player = host;
                int state = player.PlaybackState;
                bool error = player.HasError;
                if (host != player) return;
                bool ended = (followup != null || !AppConfig.IsNotFalse("cosmic_trailer_loop")) &&
                    (state == 8 || state == 1 && playbackConfigured);
                if (error || (state != 3 && !ended && ++startupTicks >= 40))
                {
                    WinXoticHealth.Report("Trailer playback", "Degraded", error ? "Decoder reported an error" : "Decoder startup timed out");
                    if (RecoverPlayback()) return;
                    WinXoticHealth.Report("Trailer playback", "Action required", "Playback recovery exhausted. Check the decoder and select a verified local clip.");
                    Stop();
                }
                else if (ended || (followup != null && playbackConfigured &&
                    Stopwatch.GetElapsedTime(playStarted).TotalMilliseconds >= Math.Clamp(AppConfig.Get("cosmic_micro_dwell", 7), 2, 30) * 1000L))
                {
                    if (!PlayFollowup())
                    {
                        // Focus and metadata refreshes must respect a completed non-looping selection.
                        completed = sequenceStart is { } start ? new(start, true, playingPath)
                            : recoveredFrom.Path != null ? recoveredFrom : new(playingPath, microPreview);
                        Reset(true);
                    }
                }
                else if (state == 3)
                {
                    if (!playbackConfigured)
                    {
                        player.ApplyPreferences();
                        if (host != player) return;
                        playbackConfigured = true;
                        playStarted = Stopwatch.GetTimestamp();
                        WinXoticHealth.Report("Trailer playback", "Healthy", "Decoder confirmed active playback");
                        if (AppConfig.Is("cosmic_console_reduce_motion") || AppConfig.Is("cosmic_console_low_power"))
                            fallback.Hide();
                        else
                        {
                            transitionStart = Stopwatch.GetTimestamp();
                            transition.Start();
                        }
                    }
                    startupTicks = 0;
                }
            }
            catch (Exception ex) when (DecoderError(ex))
            {
                WinXoticHealth.Report("Trailer playback", "Degraded", WinXoticHealth.Cause(ex));
                Logger.Capture("Trailer playback", ex);
                if (!RecoverPlayback())
                {
                    WinXoticHealth.Report("Trailer playback", "Action required", "Recovery exhausted. Verify the clip and local decoder before retrying.");
                    Stop();
                }
            }
        };
    }

    private void SurfaceDisposed(object? sender, EventArgs args) => Dispose();

    private void WindowResized(object? sender, EventArgs args)
    {
        if (window?.WindowState == FormWindowState.Minimized) Stop();
    }

    private void SurfaceVisibilityChanged(object? sender, EventArgs args)
    {
        if (!surface.Visible && HasRequest) Stop();
    }

    // Recover only on failure, once, without changing assignments or the user's preferred mode.
    private bool RecoverPlayback()
    {
        if (followup != null) return PlayFollowup();
        if (alternate.Path is not { } path) return false;
        var failed = new OfflineTrailer(playingPath, microPreview);
        var retry = alternate;
        if (!Reset(false, path, retry.Micro)) return true;
        recoveredFrom = failed;
        Play(path);
        return true;
    }

    internal void Select(string? file, bool micro = false, string? next = null, LibraryMetadata? slots = null) =>
        SelectCore(file, false, micro, next, slots);
    internal void PlayMicro(string? file) => SelectCore(file, true, true);

    private bool PlayFollowup()
    {
        if (followup is not { } next) return false;
        var start = sequenceStart;
        if (!Reset(false, next)) return true;
        sequenceStart = start;
        Play(next);
        return true;
    }

    internal void PlaySelected(OfflineTrailer plan, LibraryMetadata? slots = null) => SelectCore(plan.Path, true, plan.Micro, plan.Next, slots);
    internal void PlaySelected(string? file) => SelectCore(file, true);



    private void SelectCore(string? file, bool manual, bool micro = false, string? next = null, LibraryMetadata? slots = null)
    {
        if (disposed) return;
        var selection = new OfflineTrailer(file, micro, next);
        if (!manual && completed == selection && !AppConfig.IsNotFalse("cosmic_trailer_loop")) return;
        if (!surface.Visible || !OfflineTrailer.Available(file) ||
            (!manual && (AppConfig.Get("cosmic_trailer_enabled", 1) == 0 ||
                (AppConfig.Is("cosmic_media_save_battery") && SystemInformation.PowerStatus.PowerLineStatus == PowerLineStatus.Offline))))
        {
            Stop();
            return;
        }
        if (!manual && recoveredFrom == selection && selection.Alternate(slots).Path == playingPath) return;
        if (!manual && string.Equals(file, sequenceStart, StringComparison.OrdinalIgnoreCase) &&
            string.Equals(next, followup ?? playingPath, StringComparison.OrdinalIgnoreCase)) return;
        if (!manual && micro == microPreview && string.Equals(next, followup, StringComparison.OrdinalIgnoreCase) &&
            string.Equals(file, pending ?? playingPath, StringComparison.OrdinalIgnoreCase))
        {
            alternate = selection.Alternate(slots);
            return;
        }
        Stop();
        window = surface.TopLevelControl as Form ?? surface.FindForm();
        if (window?.WindowState == FormWindowState.Minimized) { window = null; return; }
        if (window != null) window.Resize += WindowResized;
        manualRequest = manual;
        pending = file;
        alternate = selection.Alternate(slots);
        microPreview = micro;
        followup = next;
        sequenceStart = next == null ? null : file;
        // Zero still yields one UI tick to coalesce duplicate selection and focus events.
        delay.Interval = manual ? 1 : Math.Max(1, Math.Clamp(AppConfig.Get("cosmic_trailer_delay_ms", 0), 0, 5000));
        delay.Start();
        StateChanged?.Invoke();
    }

    private void Play(string path)
    {
        if (disposed) return;
        if (window == null)
        {
            window = surface.TopLevelControl as Form ?? surface.FindForm();
            if (window != null) window.Resize += WindowResized;
        }
        pending = null;
        playingPath = path;
        if (!surface.Visible || window?.WindowState == FormWindowState.Minimized || !OfflineTrailer.Available(path))
        {
            if (!surface.Visible || window?.WindowState == FormWindowState.Minimized || !RecoverPlayback()) Stop();
            return;
        }
        int generation = requestGeneration;
        var candidate = new PlayerHost(followup != null) { Dock = DockStyle.Fill, TabStop = false, Enabled = false };
        try
        {
            surface.Controls.Add(candidate);
            // The new decoder stays behind the existing artwork until playback is confirmed.
            fallback.BringToFront();
            candidate.Open(path);
            // Opening the ActiveX control can dispatch a hide or replacement synchronously.
            if (generation != requestGeneration || disposed || !surface.Visible || playingPath != path || window?.WindowState == FormWindowState.Minimized)
            {
                candidate.StopPlayback();
                candidate.Dispose();
                return;
            }
            host = candidate;
            startupTicks = 0;
            playbackConfigured = false;
            health.Start();
        }
        catch (Exception ex)
        {
            Logger.WriteLine("Library trailer player unavailable: " + ex.GetType().Name);
            candidate.StopPlayback();
            candidate.Dispose();
            if (generation == requestGeneration && !disposed && playingPath == path && !RecoverPlayback()) Stop();
        }
    }

    internal void RefreshPreferences()
    {
        try { host?.ApplyPreferences(); }
        catch (Exception ex) when (DecoderError(ex))
        {
            Stop();
            WinXoticHealth.Report("Trailer playback", "Action required", "Audio preferences could not be applied. Playback stopped.");
        }
    }

    private static bool DecoderError(Exception ex) => ex is COMException or InvalidOperationException or
        InvalidComObjectException or AxHost.InvalidActiveXStateException or Microsoft.CSharp.RuntimeBinder.RuntimeBinderException;

    // A completed, non-looping selection must remain completed across focus changes.
    internal void Suspend()
    {
        if (HasRequest) Stop();
    }

    internal void Stop()
    {
        completed = null;
        if (!disposed) Reset(true);
    }

    private bool Reset(bool notify, string? replacement = null, bool replacementMicro = false)
    {
        // ActiveX shutdown pumps messages. Expose the next request throughout
        // teardown, and yield to any newer stop, disposal or selection.
        int generation = ++requestGeneration;
        if (window != null) window.Resize -= WindowResized;
        window = null;
        delay.Stop();
        health.Stop();
        transition.Stop();
        pending = replacement;
        playingPath = null;
        alternate = recoveredFrom = default;
        sequenceStart = null;
        followup = null;
        microPreview = replacementMicro;
        var retired = host;
        host = null;
        if (retired != null)
        {
            try { retired.StopPlayback(); }
            finally { retired.Dispose(); }
        }
        if (generation != requestGeneration) return false;
        if (!fallback.IsDisposed && !surface.IsDisposed)
        {
            ScreenNavigation.SetSurfaceOpacity(fallback, 255);
            fallback.Visible = true;
        }
        if (notify) { manualRequest = false; StateChanged?.Invoke(); }
        return generation == requestGeneration && !disposed;
    }

    public void Dispose()
    {
        if (disposed) return;
        disposed = true;
        surface.VisibleChanged -= SurfaceVisibilityChanged;
        surface.Disposed -= SurfaceDisposed;
        StateChanged = null;
        Reset(false);
        delay.Dispose();
        health.Dispose();
        transition.Dispose();
    }

    private sealed class PlayerHost(bool hasFollowup) : AxHost("6BF52A52-394A-11D3-B153-00C04F79FAA6")
    {
        internal int PlaybackState => (int)((dynamic)GetOcx()!).playState;
        internal bool HasError => (int)((dynamic)GetOcx()!).Error.errorCount > 0;

        internal void Open(string file)
        {
            _ = Handle;
            dynamic player = GetOcx() ?? throw new InvalidOperationException("Windows Media Player is unavailable.");
            player.uiMode = "none";
            player.stretchToFit = true;
            player.settings.autoStart = true;
            ApplyPreferences();
            player.URL = Path.GetFullPath(file);
        }

        internal void ApplyPreferences()
        {
            dynamic player = GetOcx() ?? throw new InvalidOperationException("Windows Media Player is unavailable.");
            // This player only shows the selected main trailer. A micro clip shown as the
            // selected trailer must stay audible; "Mute micro trailers" is for miniature covers.
            player.settings.mute = TrailerAudioPolicy.MainMuted(AppConfig.Is("cosmic_trailer_mute"));
            player.settings.volume = Math.Clamp(AppConfig.Get("cosmic_trailer_volume", 20), 0, 100);
            player.settings.setMode("loop", !hasFollowup && AppConfig.IsNotFalse("cosmic_trailer_loop"));
            try { player.videoSettings.brightness = -Math.Clamp(AppConfig.Get("cosmic_trailer_dim", 20) + CosmicAppearance.Value("dimming"), 0, 70); }
            catch (Exception ex) when (ex is COMException or Microsoft.CSharp.RuntimeBinder.RuntimeBinderException) { }
        }

        internal void StopPlayback()
        {
            try
            {
                dynamic? player = GetOcx();
                if (player == null) return;
                // A failed stop must not skip close, and cleanup must never unmute the decoder.
                try { player.settings.mute = true; } catch (Exception ex) when (DecoderError(ex)) { }
                try { player.controls.stop(); } catch (Exception ex) when (DecoderError(ex)) { }
                player.close();
            }
            catch (Exception ex) when (DecoderError(ex)) { }
        }
    }
}
