using GHelper.UI;

namespace GHelper.Library;

internal sealed partial class CosmicLibraryForm
{
    private readonly CosmicLive live;
    private readonly bool ownsLive;

    private void PaintLiveFrame()
    {
        if (!Visible || closing) return;
        if (previewingAppearance) Invalidate();
        else if (consolePrompt.Visible) consolePrompt.Invalidate();
        else if (heroArt.Visible && (heroArt.Image == null || heroArt.ShowAmbientOnly)) heroArt.Invalidate();
    }

    private void ConfigureLive()
    {
        heroArt.Ambient = live;
        consolePrompt.Ambient = live;
        heroArt.VisibleChanged += (_, _) => UpdateLiveActivity();
        consolePrompt.VisibleChanged += (_, _) => UpdateLiveActivity();
        Resize += (_, _) => UpdateLiveActivity();
        VisibleChanged += (_, _) => UpdateLiveActivity();
        Activated += (_, _) => UpdateLiveActivity();
    }

    private void UpdateLiveActivity()
    {
        if (closing || IsDisposed) return;
        if (ownsLive) live.SetActive(WantsCosmicLive && WindowState != FormWindowState.Minimized, AppConfig.Is("cosmic_console_reduce_motion"));
        else if (TopLevelControl is SettingsForm owner) owner.UpdateCosmicLiveActivity();
        PaintLiveFrame();
    }

    internal bool WantsCosmicLive => Visible && !closing && !launching &&
        (previewingAppearance || (consolePrompt.Visible ? consolePrompt.BackgroundImage == null :
            heroArt.Visible && (heroArt.Image == null || heroArt.ShowAmbientOnly)));

    private void UpdateLiveGameAccent(Image? artwork)
    {
        live.GameAccent = Color.Empty;
        if (artwork == null || !AppConfig.Is("cosmic_live_game_accent")) return;
        using var sample = new Bitmap(artwork, new Size(8, 8));
        Color accent = Color.Empty;
        float best = 0;
        for (int y = 0; y < sample.Height; y++)
        for (int x = 0; x < sample.Width; x++)
        {
            var color = sample.GetPixel(x, y);
            float score = color.GetSaturation() * (1 - Math.Abs(.5f - color.GetBrightness()));
            if (score <= best) continue;
            best = score;
            accent = color;
        }
        live.GameAccent = accent;
    }

    private bool previewingAppearance;

    private void OpenLiveBackgrounds()
    {
        previewingAppearance = true;
        UpdateLiveActivity();
        try
        {
            using var page = new CosmicAppearancePage(() =>
            {
                if (TopLevelControl is SettingsForm owner) owner.RefreshCosmicAppearance();
                else { live.ReadSettings(); ApplyLiveAppearance(); ScreenNavigation.RefreshAppearance(); }
            });
            ScreenNavigation.Show(this, page);
        }
        finally
        {
            previewingAppearance = false;
            UpdateLiveActivity();
        }
    }

    internal void ApplyLiveAppearance()
    {
        if (IsDisposed || closing) return;
        ApplyTrailerLayerOpacity();
        UpdateLiveGameAccent(heroArt.Image);
        trailer.RefreshPreferences();
        UpdateLiveActivity();
        Invalidate(true);
    }

    protected override void OnPaintBackground(PaintEventArgs e)
    {
        if (previewingAppearance) live.Paint(e.Graphics, ClientRectangle, subdued: false);
        else base.OnPaintBackground(e);
    }

    private sealed class AmbientPanel : Panel
    {
        internal CosmicLive? Ambient { get; set; }

        internal AmbientPanel() => DoubleBuffered = true;

        protected override void OnPaintBackground(PaintEventArgs e)
        {
            if (BackgroundImage != null || Ambient == null) base.OnPaintBackground(e);
            else Ambient.Paint(e.Graphics, ClientRectangle, subdued: true);
        }
    }
}
