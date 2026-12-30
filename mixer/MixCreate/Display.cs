using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Text;

namespace WinXotic.Beacn;

internal static class Display
{
    private static Color Ink(int rgb) => Color.FromArgb(unchecked((int)0xff000000) | rgb);
    private static readonly Color Cyan = Ink(0x42f6ff), Lavender = Ink(0xeda1ff), Dim = Ink(0xa3afc6);

    // Native panel coordinates, independent of the desktop's DPI. Caller owns the frame.
    public static Bitmap Render(View state, PanelStyle style=default)
    {
        var image = new Bitmap(800, 480);
        try
        {
            using var g = Graphics.FromImage(image);
            if(style.Rest){g.Clear(Color.Black);return image;}
            g.SmoothingMode = SmoothingMode.AntiAlias;
            g.TextRenderingHint = TextRenderingHint.AntiAliasGridFit;
            using var backdrop = new LinearGradientBrush(new Point(0,0), new Point(800,480),
                Ink(0x0c224f), Ink(0x28124d));
            backdrop.InterpolationColors = new ColorBlend
            {
                Colors = [Ink(0x0c224f), Ink(0x070e29), Ink(0x28124d)],
                Positions = [0, .55f, 1]
            };
            g.FillRectangle(backdrop, 0, 0, 800, 480);
            g.TranslateTransform(style.X,style.Y);
            using var center = new StringFormat(StringFormat.GenericTypographic)
            {
                Alignment = StringAlignment.Center, LineAlignment = StringAlignment.Center,
                FormatFlags = StringFormatFlags.NoWrap, Trimming = StringTrimming.EllipsisCharacter
            };
            void Label(string value, float x, float y, float width, int px, Color color)
            {
                using var font = new Font("Segoe UI", px, FontStyle.Bold, GraphicsUnit.Pixel);
                using var brush = new SolidBrush(color);
                g.DrawString(value, font, brush, new RectangleF(x-width/2, y-px, width, 2*px), center);
            }
            void Box(float x, float y, float w, float h, float r, Color fill, Color stroke = default)
            {
                using var path = new GraphicsPath();
                path.AddRoundedRectangle(new RectangleF(x,y,w,h), new SizeF(2*r,2*r));
                using var brush = new SolidBrush(fill);
                g.FillPath(brush, path);
                if (stroke.A == 0) return;
                using var pen = new Pen(stroke);
                g.DrawPath(pen, path);
            }
            Label("W",34,25,40,32,Cyan);
            Label("WinXotic",116,28,112,24,Color.White);
            Label("MIXER",205,30,56,15,Ink(0x91acd5));
            Color edit = state.Audience ? Lavender : Cyan;
            Box(309,10,182,38,19,Ink(0x101b3c),edit);
            Label(state.Audience ? "EDIT  AUDIENCE" : "EDIT  PERSONAL",400,29,178,16,edit);
            int pages = Math.Max(1,state.Pages);
            int page = Math.Clamp(state.Page,0,pages-1)+1;
            Label($"‹    {page}   /   {pages}    ›",715,28,160,20,Ink(0xc5d6f6));

            void Fader(int x, int level, Color accent, bool audience, bool muted)
            {
                bool selected = state.Audience == audience;
                level = Math.Clamp(level,0,100);
                Label($"{level}%",x,123,84,21,selected ? Color.White : Dim);
                Box(x-13,148,26,152,9,Ink(0x03091b),selected ? accent : Ink(0x303d57));
                float y = 296 - 144 * level/100f;
                if (y < 296)
                {
                    using var fill = new GraphicsPath();
                    fill.AddRoundedRectangle(new RectangleF(x-8,152,16,144),new SizeF(12,12));
                    using var gradient = new LinearGradientBrush(new PointF(x,y),new PointF(x,296),
                        muted ? Ink(0x37465e) : accent, muted ? Ink(0x37465e) : Color.FromArgb(48,accent));
                    var clip = g.Save();
                    g.SetClip(new RectangleF(x-9,y,18,296-y));
                    g.FillPath(gradient,fill);
                    g.Restore(clip);
                }
                Box(x-19,y-4,38,8,4,muted ? Ink(0x8192aa) : accent);
                Label(audience ? "AUD" : "YOU",x,317,76,14,selected ? accent : Dim);
            }
            for (int i=0; i<Math.Min(4,state.Slots.Length); i++)
            {
                var slot = state.Slots[i];
                int x = 12 + i*196;
                var color = Ink(slot.Rgb);
                using var card = new GraphicsPath();
                card.AddRoundedRectangle(new RectangleF(x,60,188,406),new SizeF(28,28));
                using var baseFill = new LinearGradientBrush(new Point(0,60),new Point(0,466),
                    Ink(0x0e2049), Ink(0x090d23));
                g.FillPath(baseFill,card);
                using var glow = new LinearGradientBrush(new Point(0,60),new Point(0,466),color,color);
                glow.InterpolationColors = new ColorBlend
                {
                    Colors = [Color.FromArgb(42,color),Color.FromArgb(76,color),Color.FromArgb(67,color),
                        Color.FromArgb(0,color),Color.FromArgb(0,color)],
                    Positions = [0,.16f,.26f,.42f,1]
                };
                g.FillPath(glow,card);
                using var edge = new Pen(Color.FromArgb(118,color));
                g.DrawPath(edge,card);
                Box(x+14,59.5f,160,3.5f,1,color);
                Label(slot.Name,x+94,85,176,25,Color.White);
                Fader(x+50,slot.Personal,color,false,slot.Muted);
                Fader(x+138,slot.Audience,Lavender,true,slot.Muted);
                var apps=slot.Apps.Split('\n',StringSplitOptions.RemoveEmptyEntries);
                for(int j=0;j<Math.Min(3,apps.Length);j++)
                    Label(apps[j],x+94,351+(j-(Math.Min(3,apps.Length)-1)*.5f)*16,174,apps.Length>1?14:16,Color.White);
                if (slot.Linked)
                {
                    using var link = new Pen(Cyan,3.5f);
                    g.DrawEllipse(link,x+84,378.5f,9,9);
                    g.DrawEllipse(link,x+95,378.5f,9,9);
                }
                else
                {
                    using var ring = new Pen(Dim);
                    g.DrawEllipse(ring,x+78,382.5f,10,10);
                    g.DrawEllipse(ring,x+101,382.5f,10,10);
                }
                Box(x+11,405,166,47,10,slot.Muted ? Ink(0x48122d) : Ink(0x132342),
                    slot.Muted ? Ink(0xff4b78) : Ink(0x2b426c));
                string scope=slot.Mode switch{1=>"Self",2=>"Audience",3=>"Chat",4=>"VOD",_=>"all"};
                Label(slot.Muted ? slot.Mode==0?"MUTED":scope+" muted" : "Mute "+scope,x+94,427,158,20,
                    slot.Muted ? Ink(0xff94a8) : Ink(0xe2ebff));
            }
            if(style.Dim){
                g.ResetTransform();
                using var shade=new SolidBrush(Color.FromArgb(158,0,0,0));
                g.FillRectangle(shade,0,0,800,480);
            }
            return image;
        }
        catch { image.Dispose(); throw; }
    }
}
