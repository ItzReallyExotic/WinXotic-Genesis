using System.Diagnostics;
using GHelper.UI;

namespace GHelper;

internal enum SideHubLifecycleState { Closed, Opening, Open, Closing }

// Central, thread-safe visibility controller for the single Side Hub window.
// All open, close and toggle requests pass through one serialized UI-thread state machine.
internal sealed class SideHubVisibilityController : IDisposable
{
    private const int DuplicateInputWindowMs = 40;
    private readonly SettingsForm form;
    private readonly object gate = new();
    private SideHubLifecycleState state = SideHubLifecycleState.Closed;
    private long lastInputTimestamp;
    private bool executing;
    private bool disposed;

    internal SideHubVisibilityController(SettingsForm form)
    {
        this.form = form;
        form.VisibleChanged += OnFormVisibleChanged;
        form.Disposed += OnFormDisposed;
    }

    internal bool Executing { get { lock (gate) return executing; } }
    internal SideHubLifecycleState State { get { lock (gate) return state; } }

    private void SetState(SideHubLifecycleState next, string reason)
    {
        lock (gate) state = next;
    }

    private void OnFormDisposed(object? sender, EventArgs e) => Dispose();

    private void OnFormVisibleChanged(object? sender, EventArgs e)
    {
        if (disposed) return;
        lock (gate) { if (executing) return; }
        if (form.InvokeRequired)
        {
            try { form.BeginInvoke(new Action(() => OnFormVisibleChanged(sender, e))); } catch (InvalidOperationException) { }
            return;
        }
        if (disposed || form.IsDisposed || form.Disposing) return;
        bool visible = form.Visible;
        var current = State;
        if (visible && current == SideHubLifecycleState.Closed)
        {
            SetState(SideHubLifecycleState.Open, "external-show");
            Logger.WriteLine("Side Hub lifecycle: Closed -> Open (external-show)");
        }
        else if (!visible && current is SideHubLifecycleState.Open or SideHubLifecycleState.Opening)
        {
            SetState(SideHubLifecycleState.Closed, "external-hide");
            Logger.WriteLine("Side Hub lifecycle: Open -> Closed (external-hide)");
        }
    }

    internal void Toggle(string source = "", bool checkForFocus = true, bool trayClick = false)
    {
        if (disposed) return;
        long now = Stopwatch.GetTimestamp();
        lock (gate)
        {
            double sinceMs = lastInputTimestamp == 0 ? double.MaxValue
                : (now - lastInputTimestamp) * 1000.0 / Stopwatch.Frequency;
            if (sinceMs < DuplicateInputWindowMs) return;
            lastInputTimestamp = now;
        }
        if (form.IsDisposed || form.Disposing) return;
        if (form.InvokeRequired)
        {
            try { form.BeginInvoke(new Action(() => ToggleOnUi(source, checkForFocus, trayClick))); }
            catch (InvalidOperationException) { }
            return;
        }
        ToggleOnUi(source, checkForFocus, trayClick);
    }

    internal void Open(string source = "open")
    {
        if (disposed || form.IsDisposed || form.Disposing) return;
        if (form.InvokeRequired)
        {
            try { form.BeginInvoke(new Action(() => OpenOnUi(source))); } catch (InvalidOperationException) { }
            return;
        }
        OpenOnUi(source);
    }

    internal void Close(string source = "close")
    {
        if (disposed || form.IsDisposed || form.Disposing) return;
        if (form.InvokeRequired)
        {
            try { form.BeginInvoke(new Action(() => CloseOnUi(source))); } catch (InvalidOperationException) { }
            return;
        }
        CloseOnUi(source);
    }

    // Reconcile the recorded state with the real window after an external show/hide or error reset.
    internal void SyncState(string reason = "sync")
    {
        if (disposed || form.IsDisposed || form.Disposing) return;
        if (form.InvokeRequired)
        {
            try { form.BeginInvoke(new Action(() => SyncState(reason))); } catch (InvalidOperationException) { }
            return;
        }
        var current = State;
        if (!form.Visible && current != SideHubLifecycleState.Closed)
        {
            SetState(SideHubLifecycleState.Closed, reason);
            Logger.WriteLine($"Side Hub lifecycle: {current} -> Closed ({reason})");
        }
        else if (form.Visible && current == SideHubLifecycleState.Closed)
        {
            SetState(SideHubLifecycleState.Open, reason);
            Logger.WriteLine($"Side Hub lifecycle: Closed -> Open ({reason})");
        }
    }

    private void ToggleOnUi(string source, bool checkForFocus, bool trayClick)
    {
        if (disposed || form.IsDisposed || form.Disposing) return;
        var current = State;
        if (current is SideHubLifecycleState.Open or SideHubLifecycleState.Opening)
        {
            // A visible, focused HUD closes. A visible HUD behind another window is brought forward.
            if (current == SideHubLifecycleState.Open && !form.PassiveOverlay && checkForFocus && !form.HasAnyFocus(trayClick))
            {
                Logger.WriteLine($"Side Hub lifecycle: Open -> Open (refocus:{source})");
                RestoreFocus();
                return;
            }
            // Opening is cancelled and reversed by the next press.
            CloseOnUi(source);
        }
        else
        {
            // Closed opens; Closing is reversed by the next press.
            OpenOnUi(source);
        }
    }

    private void RestoreFocus()
    {
        try
        {
            if (form.PassiveOverlay || form.ShouldOpenHudPassive())
            {
                form.PrepareHudShow(true);
                form.RefreshHudTopMost();
                return;
            }
            form.CaptureScalingTarget();
            form.ShowAll();
            form.RestoreHudForeground();
        }
        catch (Exception ex)
        {
            Logger.WriteLine("Side Hub focus restore failed: " + ex.GetType().Name);
        }
    }

    private void OpenOnUi(string source)
    {
        if (disposed || form.IsDisposed || form.Disposing) return;
        var prior = State;
        if (prior == SideHubLifecycleState.Open && form.Visible && !ScreenNavigation.HasChildRoute(form))
        {
            RestoreFocus();
            return;
        }
        lock (gate) executing = true;
        SetState(SideHubLifecycleState.Opening, source);
        Logger.WriteLine($"Side Hub lifecycle: {prior} -> Opening ({source})");
        var timing = Stopwatch.StartNew();
        long timingMark = 0;
        void Step(string name)
        {
            long elapsed = timing.ElapsedMilliseconds;
            if (elapsed - timingMark >= 100) Logger.WriteLine($"Side Hub open timing: {name} at {elapsed} ms (+{elapsed - timingMark} ms)");
            timingMark = elapsed;
        }
        try
        {
            // Clear any stale route or surface left by an interrupted previous transition.
            if (ScreenNavigation.HasChildRoute(form))
            {
                try { ScreenNavigation.DismissOwnedRoutes(form); }
                catch (Exception ex) { Logger.WriteLine("Stale route cleanup failed: " + ex.GetType().Name); }
            }
            Step("routes");
            var screen = Screen.PrimaryScreen ?? Screen.FromControl(form);
            // Snapshot the game window before the HUD changes focus or window style.
            form.CaptureScalingTarget();
            Step("capture-scaling");
            form.DockHud(screen);
            Step("dock");
            bool passive = form.ShouldOpenHudPassive();
            Step("passive-check");
            form.PrepareHudShow(passive);
            Step("prepare");
            form.OpeningMixerDock = source == "mixer-dock";
            try { form.Show(); }
            finally { form.OpeningMixerDock = false; }
            Step("show");
            if (passive) { form.RefreshHudTopMost(); Step("topmost"); }
            else
            {
                form.ShowAll();
                Step("showall");
                try { form.RestoreHudForeground(); }
                catch (Exception ex)
                {
                    // The Side Hub is already visible; a focus failure must not close it.
                    Logger.WriteLine("Side Hub focus restore failed: " + ex.GetType().Name + ": " + ex.Message);
                    WinXoticHealth.Report("HUD lifecycle", "Degraded", "The Side Hub opened, but it could not take foreground focus.");
                }
                Step("foreground");
            }
            form.VisualiseGPUMode();
            Step("visualise");
            if (!form.Visible) throw new InvalidOperationException("Side Hub did not become visible.");
            SetState(SideHubLifecycleState.Open, source);
            Logger.WriteLine($"Side Hub lifecycle: Opening -> Open ({source})");
        }
        catch (Exception ex)
        {
            Logger.Capture("Side Hub open failed", ex);
            WinXoticHealth.Report("HUD lifecycle", "Degraded", WinXoticHealth.Cause(ex));
            try { form.HideAllCore(); } catch { }
            SetState(SideHubLifecycleState.Closed, source + ":error");
            Logger.WriteLine($"Side Hub lifecycle: Opening -> Closed ({source}:error)");
        }
        finally
        {
            lock (gate) executing = false;
        }
    }

    private void CloseOnUi(string source)
    {
        if (disposed || form.IsDisposed || form.Disposing)
        {
            SetState(SideHubLifecycleState.Closed, source);
            return;
        }
        var prior = State;
        bool hasRoutes = ScreenNavigation.HasChildRoute(form);
        if (prior == SideHubLifecycleState.Closed && !form.Visible && !hasRoutes) return;
        bool wasExecuting;
        lock (gate)
        {
            wasExecuting = executing;
            executing = true;
        }
        SetState(SideHubLifecycleState.Closing, source);
        Logger.WriteLine($"Side Hub lifecycle: {prior} -> Closing ({source})");
        try
        {
            form.HideAllCore();
            // Resolve any surface that was created or kept visible while closing.
            if (ScreenNavigation.HasChildRoute(form))
            {
                try { ScreenNavigation.DismissOwnedRoutes(form); }
                catch (Exception ex) { Logger.WriteLine("Closing route cleanup failed: " + ex.GetType().Name); }
            }
            if (form.Visible)
            {
                try { form.Hide(); } catch { }
            }
        }
        catch (Exception ex)
        {
            Logger.Capture("Side Hub close failed", ex);
            WinXoticHealth.Report("HUD lifecycle", "Degraded", WinXoticHealth.Cause(ex));
            try { if (form.Visible) form.Hide(); } catch { }
        }
        finally
        {
            lock (gate) executing = wasExecuting;
        }
        bool stillVisible = !form.IsDisposed && form.Visible;
        SetState(stillVisible ? SideHubLifecycleState.Open : SideHubLifecycleState.Closed, source);
        if (stillVisible)
        {
            Logger.WriteLine($"Side Hub lifecycle: Closing -> Open ({source}:still-visible)");
            WinXoticHealth.Report("HUD lifecycle", "Action required", "The Side Hub stayed visible after closing. See diagnostics.");
        }
        else Logger.WriteLine($"Side Hub lifecycle: Closing -> Closed ({source})");
    }

    public void Dispose()
    {
        if (disposed) return;
        disposed = true;
        try { form.VisibleChanged -= OnFormVisibleChanged; } catch { }
        try { form.Disposed -= OnFormDisposed; } catch { }
    }
}
