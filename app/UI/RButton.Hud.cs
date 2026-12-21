namespace GHelper.UI
{
    internal sealed class HudTileButton : RButton
    {
        internal Action<MouseEventArgs>? BeforeMouseRelease { get; set; }

        protected override void OnMouseUp(MouseEventArgs e)
        {
            BeforeMouseRelease?.Invoke(e);
            base.OnMouseUp(e);
        }

        protected override void WndProc(ref Message message)
        {
            const int leftButtonUp = 0x0202;
            if (message.Msg == leftButtonUp)
            {
                long packed = message.LParam.ToInt64();
                BeforeMouseRelease?.Invoke(new MouseEventArgs(MouseButtons.Left, 1, (short)packed, (short)(packed >> 16), 0));
            }
            base.WndProc(ref message);
        }
    }

    public partial class RButton
    {
        internal HudButtonAppearance? HudAppearance { get; set; }
        internal bool HudDropHighlighted { get; set; }

        private void PaintHud(Graphics graphics, HudButtonAppearance hud)
        {
            int Px(int value) => Math.Max(1, (int)Math.Round(value * DeviceDpi / 96f));
            float light = Enabled ? Math.Max(Activated ? .45f : 0f, depth) : 0f;
            var bounds = ClientRectangle;
            bounds.Inflate(-Px(1), -Px(2));
            if (bounds.Width < 2 || bounds.Height < 2) return;
            graphics.Clear(Parent?.BackColor ?? hud.Surface);
            Color fill = HudDropHighlighted || (Activated && !hud.Toggle) ? hud.Selected :
                Shift(hud.Surface, hud.Accent, .17f * light * Library.CosmicAppearance.Value("tile_glow") / 100f);
            Color edge = HudDropHighlighted || Focused || (Activated && !hud.Toggle) ? hud.Accent : hud.Border;
            HudDrawing.Surface(graphics, bounds, Px(11), fill, edge);

            var center = new Point(bounds.Left + bounds.Width / 2, bounds.Top + bounds.Height / 2);
            if (hud.Icon != HudGlyph.None)
            {
                var iconCenter = hud.Centered ? center : new Point(bounds.Left + Px(25), center.Y);
                HudDrawing.Icon(graphics, hud.Icon, iconCenter, Math.Min(bounds.Height, Px(hud.Centered ? 23 : 26)),
                    hud.Centered && !Activated && !hud.ColorizeIcon ? hud.Muted : hud.Accent);
            }

            int textLeft = bounds.Left + Px(hud.Centered ? 3 : hud.Icon != HudGlyph.None ? 49 : 5);
            int textRight = Math.Max(textLeft, bounds.Right - Px(hud.Toggle ? 61 : hud.Centered ? 3 : 8));

            var textColor = !Enabled ? hud.Muted : Activated && hud.Centered ? hud.Accent : hud.Text;
            var text = Text.Split('·', 2, StringSplitOptions.TrimEntries);
            if (text.Length == 1 || hud.Centered || bounds.Height < Px(35))
            {
                var textBounds = Rectangle.FromLTRB(textLeft, bounds.Top, textRight, bounds.Bottom);
                var caption = Text.TrimStart('&');
                CosmicTypography.Draw(graphics, caption, IsHudReading(caption) ? CosmicTypography.Instrument : Font,
                    textBounds, textColor, hud.Accent, ContentAlignment.MiddleCenter, light,
                    sculpt: Enabled);
            }
            else
            {
                var textBounds = Rectangle.FromLTRB(textLeft, center.Y - Px(19), textRight, center.Y + Px(1));
                CosmicTypography.Draw(graphics, text[0], CosmicTypography.Command, textBounds, textColor,
                    hud.Accent, ContentAlignment.MiddleCenter, light, sculpt: Enabled);
                textBounds.Offset(0, Px(18));
                bool reading = IsHudReading(text[1]);
                CosmicTypography.Draw(graphics, text[1], reading ? CosmicTypography.Instrument : Font,
                    textBounds, reading ? hud.Text : hud.Muted, hud.Accent, ContentAlignment.MiddleCenter, light,
                    sculpt: Enabled);
            }

            if (!hud.Toggle) return;
            int switchWidth = Px(38), switchHeight = Px(22);
            var track = new Rectangle(bounds.Right - Px(12) - switchWidth, center.Y - switchHeight / 2, switchWidth, switchHeight);
            var trackColor = Enabled && Activated ? hud.Accent : Enabled ? Color.FromArgb(66, 85, 105) : hud.Border;
            HudDrawing.Surface(graphics, track, switchHeight / 2, trackColor, Color.Transparent);
            int thumb = switchHeight - Px(6);
            int thumbX = Activated && Enabled ? track.Right - thumb - Px(3) : track.Left + Px(3);
            using var brush = new SolidBrush(Enabled ? hud.Text : hud.Muted);
            graphics.FillEllipse(brush, thumbX, track.Top + Px(3), thumb, thumb);
        }
    }
}
