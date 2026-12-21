using GHelper.UI;
using System.Windows.Forms.Integration;

namespace GHelper.Library;

// WinForms route host for the transplanted Genesis WPF fullscreen presentation.
// It keeps the original fullscreen entry contract while the visual surface is Genesis.
internal sealed class GenesisFullscreenForm : Form
{
    private readonly GenesisFullscreenView? view;
    private readonly LibraryMediaQueue media;
    private readonly LibraryMediaQueue? ownedMedia;
    private readonly Action returnToHud;
    private readonly ElementHost elementHost;
    private readonly System.Windows.Forms.Timer gamepad = new() { Interval = 65 };
    internal Func<ushort> ReadPad { get; init; } = LibraryGamepad.Read;
    private ushort previousInput;
    private int heldDirection;
    private long nextRepeat;
    private bool closing;
    private bool returnOnClose = true;

    internal string? InitialGamePath { get; set; }
    internal bool LaunchInitialGame { get; set; }
    internal bool WantsCosmicLive => false;
    internal void ClimateFocus(bool active) { if (!closing && Visible) view?.SetActive(active); }
    internal string? SelectedGameName => view?.Current?.Name;
    internal void OpenIntelligence() => view?.OpenIntelligencePanel();
    internal void CloseIntelligence() => view?.CloseIntelligencePanel();
    internal void OpenTrailerActions() => view?.OpenTrailerActionsFromHost();

    internal GenesisFullscreenForm(GameLibrary library, Rectangle bounds, Func<int, IDisposable?> applyProfile,
        Action returnToHud, bool showStartup = false, CosmicLive? ambient = null, LibraryMediaQueue? backgroundMedia = null)
    {
        this.returnToHud = returnToHud;
        ownedMedia = backgroundMedia == null
            ? new LibraryMediaQueue(library, ShowMediaStatus, RefreshMedia) : null;
        media = backgroundMedia ?? ownedMedia!;

        Text = "WinXotic Genesis";
        BackColor = Color.FromArgb(3, 7, 19);
        Icon = WinXoticBrand.AppIcon;
        StartPosition = FormStartPosition.Manual;
        Bounds = bounds;
        FormBorderStyle = FormBorderStyle.None;
        AutoScaleMode = AutoScaleMode.Dpi;
        AutoScaleDimensions = new SizeF(96, 96);
        ShowInTaskbar = false;
        KeyPreview = true;

        var started = Environment.TickCount64;
        elementHost = new ElementHost
        {
            Dock = DockStyle.Fill, BackColor = Color.FromArgb(3, 7, 19)
        };
        Controls.Add(elementHost);
        view = new GenesisFullscreenView(library, media, this, applyProfile);
        long constructed = Environment.TickCount64;
        elementHost.Child = view;
        Logger.WriteLine($"Genesis host and view {constructed - started} ms, attach {Environment.TickCount64 - constructed} ms");

        Load += (_, _) =>
        {
            if (closing || view == null) return;
            view.BindOwnerEvents();
            view.Start(InitialGamePath, LaunchInitialGame);
            elementHost.Focus();
        };
        Shown += (_, _) => { if (!closing) view?.SetActive(true); };
        Activated += (_, _) =>
        {
            if (closing) return;
            previousInput = ReadPad();
            heldDirection = 0;
            view?.SetActive(true);
        };
        Deactivate += (_, _) =>
        {
            if (!closing && !AtmosphereHub.Owns(this)) view?.SetActive(false);
        };
        VisibleChanged += (_, _) =>
        {
            if (closing) return;
            previousInput = ReadPad();
            heldDirection = 0;
            gamepad.Enabled = Visible;
            if (view == null) return;
            view.BindOwnerEvents();
            if (Visible)
            {
                view.SetActive(true);
                elementHost.Focus();
                view.FocusFirst();
            }
            else view.SetActive(false);
        };
        ParentChanged += (_, _) => { if (!closing) view?.BindOwnerEvents(); };
        gamepad.Tick += (_, _) => ReadController();
        FormClosed += (_, args) =>
        {
            if (closing) return;
            closing = true;
            gamepad.Stop();
            gamepad.Dispose();
            try { GHelper.Intelligence.IntelligenceService.Shared.OnInterfaceClosed(); } catch { }
            view?.Shutdown();
            try { elementHost.Dispose(); } catch { }
            ownedMedia?.Dispose();
            if (returnOnClose && args.CloseReason == CloseReason.UserClosing) returnToHud();
        };
    }

    internal void SuppressHudReturn() => returnOnClose = false;

    internal void QueueHudGame(string path)
    {
        if (!closing && !IsDisposed) view?.QueueHudGame(path);
    }

    internal void ShowMediaStatus(string message)
    {
        if (closing || IsDisposed || view == null) return;
        if (InvokeRequired) { try { BeginInvoke(() => ShowMediaStatus(message)); } catch (InvalidOperationException) { } return; }
        view.ShowMediaStatus(message);
    }

    internal void RefreshMedia(string path)
    {
        if (closing || IsDisposed || view == null) return;
        if (InvokeRequired) { try { BeginInvoke(() => RefreshMedia(path)); } catch (InvalidOperationException) { } return; }
        view.RefreshMedia(path);
    }

    internal void ApplyLiveAppearance() => view?.ApplyLiveAppearance();

    private void ReadController()
    {
        if (closing || IsDisposed || !Visible || view == null) return;
        if (AtmosphereHub.Showing || ScreenNavigation.HasChildRoute(this)) return;
        if (ActiveForm != this && !ContainsFocus && !view.IsKeyboardFocusWithin && !view.ContextMenuOpen)
        {
            heldDirection = 0;
            return;
        }
        // A WPF context menu lives in its own popup window, so keyboard focus is outside the
        // view while it is open. Refocusing the view here dismissed the menu on every tick.
        // Route the controller to the menu instead of stealing focus back to the shelf.
        if (view.ContextMenuOpen)
        {
            ushort menuNow = ReadPad();
            int menuPressed = menuNow & ~previousInput;
            previousInput = menuNow;
            heldDirection = 0;
            if (menuPressed == 0) return;
            if ((menuPressed & LibraryGamepad.Back) != 0 && LibraryGamepad.TryBack(menuNow))
            {
                view.CloseContextMenu();
                return;
            }
            view.HandleContextMenuGamepad(menuPressed & ~LibraryGamepad.Back);
            return;
        }
        if (!view.IsKeyboardFocusWithin && !closing)
        {
            // Controller input must work without a mouse or touch click first.
            elementHost.Focus();
            view.FocusFirst();
        }
        ushort now = ReadPad();
        int pressed = now & ~previousInput;
        previousInput = now;

        if ((pressed & LibraryGamepad.Back) != 0 && LibraryGamepad.TryBack(now))
        {
            heldDirection = 0;
            view.GamepadBack();
            return;
        }
        if (pressed != 0 && (pressed & ~15) != 0)
        {
            heldDirection = 0;
            view.HandleGamepad(pressed & ~15);
            return;
        }
        int direction = now & 15;
        if (direction == 0)
        {
            heldDirection = 0;
            return;
        }
        long clock = Environment.TickCount64;
        if ((pressed & direction) != 0)
        {
            heldDirection = direction;
            nextRepeat = clock + 320;
            view.GamepadDirection(direction);
        }
        else if (direction == heldDirection && clock >= nextRepeat)
        {
            nextRepeat = clock + 165;
            view.GamepadDirection(direction);
        }
    }

    protected override bool ProcessCmdKey(ref Message msg, Keys keyData)
    {
        if (keyData == Keys.Escape && !closing && !IsDisposed)
        {
            view?.GamepadBack();
            return true;
        }
        return base.ProcessCmdKey(ref msg, keyData);
    }
}
