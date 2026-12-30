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
        internal bool ShortcutTile { get; set; }
        internal Bitmap? ShortcutImage { get; set; }
        internal HudGlyph TabGlyph { get; set; }
        internal HudGlyph ProfileGlyph { get; set; }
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
            HudDrawing.Surface(graphics, bounds, Px(TabGlyph == HudGlyph.None ? 8 : 6), fill, edge, Enabled && (HudDropHighlighted || Focused || Activated && !hud.Toggle), depth > .3f);

            var center = new Point(bounds.Left + bounds.Width / 2, bounds.Top + bounds.Height / 2);
            if (ShortcutTile)
            {
                int caption = Px(26);
                int side = Math.Max(1, Math.Min(Px(52), Math.Min(bounds.Width-Px(10),bounds.Height-caption-Px(10))));
                var mid = new Point(center.X, center.Y-caption/2+Px(2));
                if (ShortcutImage is { } image)
                    graphics.DrawImage(image, mid.X-side/2, mid.Y-side/2, side, side);
                else HudDrawing.Icon(graphics,HudGlyph.Shortcuts,mid,side*2/3,hud.Accent);
                TextRenderer.DrawText(graphics,Text,Font,new Rectangle(bounds.Left+Px(4),bounds.Bottom-caption,
                    Math.Max(1,bounds.Width-Px(8)),caption),hud.Text,TextFormatFlags.EndEllipsis | TextFormatFlags.NoPrefix |
                    TextFormatFlags.HorizontalCenter | TextFormatFlags.SingleLine | TextFormatFlags.VerticalCenter);
                return;
            }
            if (TabGlyph != HudGlyph.None || ProfileGlyph != HudGlyph.None)
            {
                bool compact = TabGlyph != HudGlyph.None;
                bool on = Focused || Activated;
                var icon = compact ? TabGlyph : ProfileGlyph;
                var ink = !Enabled ? hud.Muted : on ? Color.White :
                    icon == HudGlyph.Crown ? Color.FromArgb(255,140,220) : Color.FromArgb(119,235,255);
                int offset = compact ? Math.Min(Px(19),bounds.Height / 2) : Px(27);
                var point = compact ? new Point(center.X,bounds.Top + offset/2 + Px(3)) :
                    new Point(bounds.Left + Px(16),center.Y);
                HudDrawing.Icon(graphics,icon,point,compact ? offset : Px(21),ink);
                var label = compact ? Rectangle.FromLTRB(bounds.Left+1,bounds.Top+offset+Px(2),bounds.Right-1,bounds.Bottom-Px(1)) :
                    Rectangle.FromLTRB(bounds.Left+offset,bounds.Top,bounds.Right-Px(4),bounds.Bottom);
                CosmicTypography.Draw(graphics,Text.TrimStart('&'),compact ? Font : CosmicTypography.Command,
                    label,Enabled ? Color.FromArgb(248,251,255) : hud.Muted,ink,ContentAlignment.MiddleCenter,0);
                return;
            }
            if (hud.Icon != HudGlyph.None)
            {
                var iconCenter = hud.Centered ? center : new Point(bounds.Left + Px(25), center.Y);
                HudDrawing.Icon(graphics, hud.Icon, iconCenter, Math.Min(bounds.Height, Px(hud.Centered ? 23 : 26)),
                    hud.Centered && !Activated && !hud.ColorizeIcon ? hud.Muted : hud.Accent);
            }

            int textLeft = bounds.Left + Px(hud.Centered ? 3 : hud.Icon != HudGlyph.None ? 49 : 5);
            bool action = !hud.Centered && !hud.Toggle && hud.Icon != HudGlyph.None && bounds.Width >= Px(192);
            int textRight = Math.Max(textLeft, bounds.Right - Px(hud.Toggle ? 61 : action ? 22 : hud.Centered ? 3 : 8));
            if (action)
            {
                int x=bounds.Right-Px(14);
                using var arrow=new Pen(Enabled ? Color.FromArgb(119,235,255) : hud.Muted,Px(1));
                graphics.DrawLines(arrow,new Point[]{new(x-Px(2),center.Y-Px(4)),new(x+Px(2),center.Y),new(x-Px(2),center.Y+Px(4))});
            }
            var alignment = hud.Centered || hud.Icon==HudGlyph.None ? ContentAlignment.MiddleCenter : ContentAlignment.MiddleLeft;

            var textColor = !Enabled ? hud.Muted : hud.Text;
            var text = Text.Split('·', 2, StringSplitOptions.TrimEntries);
            if (text.Length == 1 || hud.Centered || bounds.Height < Px(35))
            {
                var textBounds = Rectangle.FromLTRB(textLeft, bounds.Top, textRight, bounds.Bottom);
                var caption = Text.TrimStart('&');
                CosmicTypography.Draw(graphics, caption, IsHudReading(caption) ? CosmicTypography.Instrument : Font,
                    textBounds, textColor, hud.Accent, alignment, light,
                    sculpt: false);
            }
            else
            {
                var textBounds = Rectangle.FromLTRB(textLeft, center.Y - Px(19), textRight, center.Y + Px(1));
                CosmicTypography.Draw(graphics, text[0], CosmicTypography.Command, textBounds, textColor,
                    hud.Accent, alignment, light, sculpt: false);
                textBounds.Offset(0, Px(18));
                bool reading = IsHudReading(text[1]);
                CosmicTypography.Draw(graphics, text[1], reading ? CosmicTypography.Instrument : Font,
                    textBounds, reading ? Color.FromArgb(119,235,255) : hud.Muted, hud.Accent, alignment, light,
                    sculpt: false);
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
