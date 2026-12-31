using GHelper.Library;
using GHelper.UI;

namespace GHelper;

public partial class SettingsForm
{
    private readonly CosmicLive cosmicLive = new();
    private Control[] cosmicHudLayers = [];
    private bool libraryShowsCosmic => fullscreenLibrary is { IsDisposed: false, Visible: true };

    private void InitializeCosmicLive(params Control[] layers)
    {
        cosmicHudLayers = layers;
        foreach (var layer in layers)
            layer.HandleCreated += (_, _) => ApplyCosmicHudLayers();
        cosmicLive.FrameChanged += () =>
        {
            if (Visible && !libraryShowsCosmic) Invalidate();
        };
        VisibleChanged += (_, _) =>
        {
            UpdateCosmicLiveActivity();
            if (!Visible || !IsHandleCreated) return;
            // Layered child windows can miss their initial paint during Show.
            // Refresh once after layout and handle creation, without changing focus.
            BeginInvoke(new Action(() =>
            {
                if (IsDisposed || Disposing || !Visible || libraryShowsCosmic) return;
                foreach (var layer in cosmicHudLayers)
                    if (layer.IsHandleCreated && layer.Visible) layer.Refresh();
            }));
        };
        Resize += (_, _) => UpdateCosmicLiveActivity();
        Disposed += (_, _) => cosmicLive.Dispose();
        ApplyCosmicHudLayers();
    }

    private void ApplyCosmicHudLayers()
    {
        int configured = Math.Clamp(AppConfig.Get("cosmic_opacity", 94), 85, 100);
        Opacity = cosmicLive.Enabled ? 1d : configured / 100d;
        if (cosmicHudLayers.Length < 2) return;
        int panel = CosmicAppearance.Value(hudPage == HudPage.Settings ? "settings" : "main");
        if (hudPage == HudPage.Quick) panel = panel * CosmicAppearance.Value("command") / 100;
        ScreenNavigation.SetSurfaceOpacity(cosmicHudLayers[0], cosmicLive.Enabled ? CosmicAppearance.LayerAlpha(Math.Max(43, panel * configured / 94d)) : (byte)255);
        ScreenNavigation.SetSurfaceOpacity(cosmicHudLayers[1], cosmicLive.Enabled ? CosmicAppearance.Alpha("navigation") : (byte)255);
    }

    internal void UpdateCosmicLiveActivity()
    {
        if (IsDisposed || Disposing) return;
        cosmicLive.SetActive(Visible && WindowState != FormWindowState.Minimized &&
            (!libraryShowsCosmic || fullscreenLibrary!.WantsCosmicLive), AppConfig.Is("cosmic_console_reduce_motion"));
    }

    protected override void OnPaintBackground(PaintEventArgs e)
    {
        if (cosmicLive is { Enabled: true } && !libraryShowsCosmic)
            cosmicLive.Paint(e.Graphics, ClientRectangle, subdued: false);
        else
            base.OnPaintBackground(e);
    }

    private void OpenCosmicAppearance()
    {
        using var page = new CosmicAppearancePage(RefreshCosmicAppearance);
        ScreenNavigation.Show(this, page);
    }

    internal void RefreshCosmicAppearance()
    {
        cosmicLive.ReadSettings();
        ApplyCosmicHudLayers();
        ScreenNavigation.RefreshAppearance();
        fullscreenLibrary?.ApplyLiveAppearance();
        UpdateCosmicLiveActivity();
        Invalidate(true);
    }
}
