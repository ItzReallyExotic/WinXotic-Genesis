using System.Diagnostics;
namespace GHelper.Library;

internal sealed partial class CosmicLibraryForm
{
    private readonly System.Windows.Forms.Timer cinematicIdle = new();
    private readonly System.Windows.Forms.Timer cinematicAnimation = new() { Interval = 33 };
    private long cinematicStarted;
    private double cinematicProgress;
    private double cinematicFrom;
    private double cinematicTarget;
    private Action? layoutForeground;
    private Action? clipForeground;
    private bool trailerLoversTheme = AppConfig.GetString("cosmic_library_theme", "") == "trailer-lovers";
    private bool UseTrailerLoversLayout => fullscreenBrowsing && trailerLoversTheme;
    private bool resizeCoverTiles = AppConfig.Is("cosmic_library_resize_covers");

    internal void SetRouteActive(bool active)
    {
        if (closing || IsDisposed) return;
        heroArt.ShowAmbientOnly = active;
        UpdateLiveActivity();
        if (active)
        {
            RestoreBrowsing(false);
            trailer.Suspend();
        }
        else if (Visible && !launching && !editingTrailerSettings)
        {
            if (fullscreenBrowsing) RestoreBrowsing(true);
            if (romRefreshPending) _ = RefreshRomLibraryAsync();
            else RefreshSelectedTrailer();
        }
    }

    private void ChooseAppearance()
    {
        using var dialog = new LibraryDialog
        {
            Text = "Library appearance", ClientSize = new Size(400, 195), Padding = new Padding(12)
        };
        var themes = new GHelper.UI.RComboBox
        {
            AccessibleName = "Fullscreen library theme", DropDownStyle = ComboBoxStyle.DropDownList, Dock = DockStyle.Top
        };
        themes.Items.AddRange(["WinXotic Default", "TrailerLovers"]);
        themes.SelectedIndex = trailerLoversTheme ? 1 : 0;
        var apply = LibraryButton("Apply", 0, primary: true);
        apply.DialogResult = DialogResult.OK;
        apply.Dock = DockStyle.Bottom;
        var resize = new CheckBox { Text = "Resize covers when selection or idle state changes",
            AccessibleName = "Resize game covers", Dock = DockStyle.Top, Height = LibraryPixels(36), Checked = resizeCoverTiles };
        dialog.Controls.Add(resize);
        dialog.Controls.Add(themes);
        dialog.Controls.Add(apply);
        var backgrounds = LibraryButton("Live Backgrounds", 2);
        backgrounds.Dock = DockStyle.Bottom;
        backgrounds.DialogResult = DialogResult.Retry;
        dialog.Controls.Add(backgrounds);
        dialog.AcceptButton = apply;
        var result = GHelper.UI.ScreenNavigation.Show(this, dialog);
        if (result == DialogResult.Retry) OpenLiveBackgrounds();
        if (result != DialogResult.OK) return;
        resizeCoverTiles = resize.Checked;
        AppConfig.Set("cosmic_library_resize_covers", resizeCoverTiles ? 1 : 0);
        ApplyAppearance(themes.SelectedIndex == 1);
    }

    private void ApplyAppearance(bool trailerLovers)
    {
        RestoreBrowsing(false);
        trailerLoversTheme = trailerLovers;
        AppConfig.Set("cosmic_library_theme", trailerLovers ? "trailer-lovers" : "default");
        fullscreenBrowsing = true;
        AppConfig.Set("cosmic_library_cinematic", 1);
        updateBrowsingLayout?.Invoke();
        Select(selected, true);
    }

    private void ConfigureCinematic()
    {
        cinematicIdle.Tick += (_, _) =>
        {
            cinematicIdle.Stop();
            if (!fullscreenBrowsing || !Visible || !ContainsFocus || launching || editingTrailerSettings || consolePrompt.Visible || Current is not { } game) return;
            AnimateCinematic(1, true);
        };
        cinematicAnimation.Tick += (_, _) =>
        {
            double position = Math.Clamp(Stopwatch.GetElapsedTime(cinematicStarted).TotalMilliseconds / 280d, 0d, 1d);
            double eased = position * position * (3 - 2 * position);
            cinematicProgress = cinematicFrom + (cinematicTarget - cinematicFrom) * eased;
            ApplyCinematicLayout();
            if (position == 1d) cinematicAnimation.Stop();
        };
    }

    private void RestoreBrowsing(bool arm)
    {
        cinematicIdle.Stop();
        AnimateCinematic(0, arm);
        if (arm && presentationReady && fullscreenBrowsing && Visible && !launching && !editingTrailerSettings && !consolePrompt.Visible && Current != null)
        {
            cinematicIdle.Interval = Math.Clamp(AppConfig.Get("cosmic_cinematic_idle_ms", 4000), 3000, 15000);
            cinematicIdle.Start();
        }
    }

    private void AnimateCinematic(double target, bool animate)
    {
        if (cinematicAnimation.Enabled && animate && cinematicTarget == target) return;
        cinematicAnimation.Stop();
        if (cinematicProgress == target) return;
        if (!animate || ReduceMotion)
        {
            cinematicProgress = target;
            ApplyCinematicLayout();
            return;
        }
        cinematicFrom = cinematicProgress;
        cinematicTarget = target;
        cinematicStarted = Stopwatch.GetTimestamp();
        cinematicAnimation.Start();
    }

    private void ApplyCinematicLayout()
    {
        layoutForeground?.Invoke();
        ApplyTrailerLayerOpacity();
    }

    private int LibraryPixels(int value) => (int)Math.Round(value * DeviceDpi / 96d);

    private bool returnToFullscreenBrowsing;

    private void ToggleBrowsingMode()
    {
        returnToFullscreenBrowsing = fullscreenBrowsing;
        RestoreBrowsing(false);
        fullscreenBrowsing = !fullscreenBrowsing;
        AppConfig.Set("cosmic_library_cinematic", fullscreenBrowsing ? 1 : 0);
        updateBrowsingLayout?.Invoke();
        Select(selected, true);
        if (fullscreenBrowsing) RestoreBrowsing(true);
    }

    private void UpdateTileCaption(LibraryGame game, Button button, PictureBox cover)
    {
        bool compact = UseConsoleLayout || (fullscreenBrowsing && resizeCoverTiles && cinematicProgress >= .65);
        LibraryScrollSurfaces.Caption(button, game.Name, compact, cover.Image != null);
        button.Height = Math.Min(Math.Max(0, (button.Parent?.Height ?? 0) / 4),
            LibraryPixels(compact && cover.Image != null ? 8 : fullscreenBrowsing ? 29 : 34));
    }

    private void SizeLibraryTiles()
    {
        if (visibleGames.Count == 0) { clipForeground?.Invoke(); return; }
        int usable = Math.Max(0, (cards.Parent?.ClientSize.Height ?? cards.ClientSize.Height) - cards.Padding.Vertical - LibraryPixels(10));
        if (usable == 0) return;
        int height = Math.Min(usable, LibraryPixels(fullscreenBrowsing ? 194 : 285));
        cards.SuspendLayout();
        for (int index = 0; index < visibleGames.Count; index++)
        {
            var item = visibleGames[index];
            if (item.Button.Parent is not { } tile) continue;
            int size = fullscreenBrowsing && resizeCoverTiles && index != selected
                ? height * (UseTrailerLoversLayout ? 88 : 84) / 100 : height;
            tile.Size = new Size(Math.Max(1, size * 2 / 3), Math.Max(1, size));
            tile.Margin = new Padding(LibraryPixels(6), LibraryPixels(5) + height - size, LibraryPixels(6), LibraryPixels(5));
            UpdateTileCaption(item.Game, item.Button, item.Cover);
        }
        cards.ResumeLayout();
        clipForeground?.Invoke();
    }

    private sealed class LibraryBackdrop : PictureBox
    {
        internal CosmicLive? Ambient { get; set; }
        internal bool ShowAmbientOnly { get; set; }
        private System.Windows.Forms.Timer? fade;
        private Image? priorArtwork;
        private long fadeStarted;

        internal void SetArtwork(Image? image, bool animate)
        {
            if (ReferenceEquals(Image, image)) return;
            FinishFade();
            var old = Image;
            Image = image;
            if (!animate || (old == null && image == null))
            {
                old?.Dispose();
                return;
            }
            priorArtwork = old;
            fadeStarted = Stopwatch.GetTimestamp();
            if (fade == null)
            {
                fade = new System.Windows.Forms.Timer { Interval = 33 };
                fade.Tick += (_, _) =>
                {
                    if (!Visible || Stopwatch.GetElapsedTime(fadeStarted).TotalMilliseconds >= 180) FinishFade();
                    Invalidate();
                };
            }
            fade.Start();
        }

        private void FinishFade()
        {
            fade?.Stop();
            priorArtwork?.Dispose();
            priorArtwork = null;
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing)
            {
                FinishFade();
                fade?.Dispose();
                var image = Image;
                Image = null;
                image?.Dispose();
            }
            base.Dispose(disposing);
        }

        internal bool FillFrame { get; set; } = true;
        internal bool AlignLeft { get; set; }

        protected override void OnPaintBackground(PaintEventArgs e)
        {
            if (Ambient == null) base.OnPaintBackground(e);
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            if (ShowAmbientOnly && Ambient is { } ambient)
            {
                ambient.Paint(e.Graphics, ClientRectangle, subdued: false);
                return;
            }
            if (!FillFrame && !AlignLeft)
            {
                base.OnPaint(e);
                return;
            }
            if (ClientSize.Width == 0 || ClientSize.Height == 0) return;
            bool transitioning = fade?.Enabled == true;
            if (Image == null || (transitioning && priorArtwork == null))
                Ambient?.Paint(e.Graphics, ClientRectangle, subdued: false);
            float alpha = transitioning ? (float)Math.Clamp(Stopwatch.GetElapsedTime(fadeStarted).TotalMilliseconds / 180d, 0, 1) : 1;
            if (priorArtwork is { } prior) DrawArt(e.Graphics, prior, Image == null ? 1 - alpha : 1);
            if (Image is { } art)
            {
                DrawArt(e.Graphics, art, alpha);
                if (Ambient != null && CosmicAppearance.Value("dimming") is > 0 and var dimming)
                {
                    using var shade = new SolidBrush(Color.FromArgb(dimming * 255 / 100, Color.Black));
                    e.Graphics.FillRectangle(shade, ClientRectangle);
                }
            }
        }

        private void DrawArt(Graphics graphics, Image image, float alpha)
        {
            var bounds = ArtworkBounds(image);
            if (alpha == 1)
            {
                graphics.DrawImage(image, bounds);
                return;
            }
            using var attributes = new System.Drawing.Imaging.ImageAttributes();
            attributes.SetColorMatrix(new System.Drawing.Imaging.ColorMatrix { Matrix33 = alpha });
            graphics.DrawImage(image, bounds, 0, 0, image.Width, image.Height, GraphicsUnit.Pixel, attributes);
        }

        private Rectangle ArtworkBounds(Image art)
        {
            double scale = FillFrame ? Math.Max((double)Width / art.Width, (double)Height / art.Height)
                : Math.Min((double)Width / art.Width, (double)Height / art.Height);
            int width = (int)Math.Ceiling(art.Width * scale);
            int height = (int)Math.Ceiling(art.Height * scale);
            return new Rectangle(AlignLeft ? 8 : (Width - width) / 2, (Height - height) / 2, width, height);
        }
    }

    private sealed class LibraryCoverTile : Panel
    {
        protected override void OnSizeChanged(EventArgs e)
        {
            base.OnSizeChanged(e);
            int diameter = Math.Min(Math.Min(Width, Height), Math.Max(8, 22 * DeviceDpi / 96));
            if (diameter <= 0) return;
            using var outline = new System.Drawing.Drawing2D.GraphicsPath();
            outline.AddArc(0, 0, diameter, diameter, 180, 90);
            outline.AddArc(Width - diameter, 0, diameter, diameter, 270, 90);
            outline.AddArc(Width - diameter, Height - diameter, diameter, diameter, 0, 90);
            outline.AddArc(0, Height - diameter, diameter, diameter, 90, 90);
            outline.CloseFigure();
            Region = new Region(outline);
        }
    }
}
