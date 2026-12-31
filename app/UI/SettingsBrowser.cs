using System.Drawing.Drawing2D;

namespace GHelper.UI;

internal enum SettingsArea { Sound, Media, Look, Play, System, Utilities, Advanced }

// The index owns no preferences. Each existing section stays in one parent
// throughout its lifetime so opening a category never rebinds a control.
internal sealed class SettingsBrowser : Panel
{
    private sealed record Topic(SettingsArea Area, string Title, string Hint, string Icon, Color Accent);
    private static readonly Topic[] Topics =
    [
        new(SettingsArea.Sound,"Sound & voice","Mixer, microphone and Axiom","\uE995",Color.FromArgb(76,234,226)),
        new(SettingsArea.Media,"Cinema & library","Player size, trailers and media","\uE8B2",Color.FromArgb(119,186,255)),
        new(SettingsArea.Look,"Appearance","Theme, sidebar and HUD","\uE790",Color.FromArgb(186,158,255)),
        new(SettingsArea.Play,"Game controls","Game tools, keyboard and lights","\uE7FC",Color.FromArgb(248,182,115)),
        new(SettingsArea.System,"Startup & updates","Launch options, app and drivers","\uE777",Color.FromArgb(116,214,176)),
        new(SettingsArea.Utilities,"Utilities","Lighting, hardware and app tools","\uE90F",Color.FromArgb(244,165,190)),
        new(SettingsArea.Advanced,"Advanced","Overlay, scaling and diagnostics","\uE9E9",Color.FromArgb(139,189,243))
    ];
    private static readonly Color Canvas=Color.FromArgb(5,12,27), Ink=Color.FromArgb(245,249,255),
        Muted=Color.FromArgb(164,187,213), Aqua=Color.FromArgb(82,236,230);
    private readonly Panel index=new(){AutoScroll=true,TabStop=false};
    private readonly Panel detail=new(){AutoScroll=true,TabStop=false,Visible=false};
    private readonly List<(SettingsArea Area, Control Surface, Control Content)> cards=[];
    private readonly List<TopicButton> choices=[];
    private readonly Button back=new(){Text="‹  Settings",AccessibleName="All settings",Visible=false,
        FlatStyle=FlatStyle.Flat,Cursor=Cursors.Hand,ForeColor=Aqua,BackColor=Color.FromArgb(15,36,55)};
    private readonly Font titleFont=new("Segoe UI Semibold",16);
    private readonly Font bodyFont=new("Segoe UI",10);
    private readonly Font rowFont=new("Segoe UI Semibold",12);
    private readonly Font iconFont=new("Segoe MDL2 Assets",15);
    private readonly Font groupFont=new("Segoe UI Semibold",9);
    private readonly Label[] labels=[new(){Text="EVERYDAY"},new(){Text="SYSTEM"}];
    private bool arranging;
    internal SettingsArea? Current {get;private set;}
    private int P(int v)=>(int)Math.Round(v*DeviceDpi/96d);

    internal SettingsBrowser()
    {
        DoubleBuffered=true;
        ResizeRedraw=true;
        TabStop=false;
        BackColor=Canvas;
        AccessibleName="Settings";
        back.FlatAppearance.BorderColor=Color.FromArgb(43,96,116);
        back.Font=bodyFont;
        back.Click+=(_,_)=>Back();
        Controls.AddRange([index,detail,back]);
        foreach(var label in labels){
            label.ForeColor=Muted;
            label.Font=groupFont;
            label.TextAlign=ContentAlignment.MiddleLeft;
            index.Controls.Add(label);
        }
        foreach(var topic in Topics){
            var row=new TopicButton(this,topic){TabIndex=choices.Count};
            row.Click+=(_,_)=>Open(topic.Area);
            index.Controls.Add(row);
            choices.Add(row);
        }
        VisibleChanged+=(_,_)=>Arrange();
        Resize+=(_,_)=>Arrange();
        DpiChangedAfterParent+=(_,_)=>Arrange();
    }

    internal void Register(SettingsArea area,Control surface,Control content)
    {
        surface.Visible=false;
        surface.TabIndex=cards.Count;
        surface.Dock=DockStyle.None;
        cards.Add((area,surface,content));
        detail.Controls.Add(surface);
        if(surface!=content){
            content.SizeChanged+=(_,_)=>Arrange();
            content.VisibleChanged+=(_,_)=>Arrange();
        }
    }

    internal Func<bool>? AllowFocus;
    internal void Open(SettingsArea? area,bool focus=true)
    {
        var previous=Current;
        Current=area;
        index.Visible=area==null;
        detail.Visible=back.Visible=area!=null;
        detail.AutoScrollPosition=Point.Empty;
        foreach(var card in cards)card.Surface.Visible=card.Area==area;
        Arrange();
        Invalidate();
        if(!focus || !Visible || AllowFocus?.Invoke()==false)return;
        if(area==null)choices.First(b=>b.Area==(previous??SettingsArea.Sound)).Focus();
        else if(!detail.SelectNextControl(null,true,true,true,false))back.Focus();
    }

    internal bool Back()
    {
        if(Current==null)return false;
        Open(null);
        return true;
    }

    private void Arrange()
    {
        if(arranging || IsDisposed || Disposing || !Visible || Width<2 || Height<2)return;
        arranging=true;
        try{
            int head=P(54),gap=P(7),inset=P(8);
            if(Current==null && Height<P(370))head=P(36);
            back.Bounds=new(inset,P(6),P(104),P(41));
            var body=new Rectangle(inset,head,Math.Max(1,ClientSize.Width-2*inset),Math.Max(1,ClientSize.Height-head));
            if(Current==null){
                index.Bounds=body;
                bool compact=body.Height<P(410);
                int section=compact?0:P(30);
                if(compact)gap=Height<P(370)?P(2):P(4);
                foreach(var label in labels)label.Visible=!compact;
                int height=Math.Clamp((body.Height-2*section)/choices.Count-gap,P(40),P(86));
                int needed=2*section+choices.Count*(height+gap);
                int width=Math.Max(1,body.Width-(needed>body.Height?SystemInformation.VerticalScrollBarWidth:0));
                int y=index.AutoScrollPosition.Y;
                for(int i=0;i<choices.Count;i++){
                    if(i is 0 or 4){
                        labels[i==0?0:1].Bounds=new(P(4),y,width-P(4),section);
                        y+=section;
                    }
                    choices[i].Bounds=new(0,y,width,height);
                    y+=height+gap;
                }
                index.AutoScrollMinSize=new(0,needed);
            }else{
                detail.Bounds=body;
                detail.SuspendLayout();
                try{
                    int width=Math.Max(1,body.Width-SystemInformation.VerticalScrollBarWidth);
                    int y=0;
                    foreach(var (area,surface,content) in cards){
                        if(area!=Current)continue;
                        surface.Width=width;
                        surface.PerformLayout();
                        if(!content.Visible){surface.Height=0;continue;}
                        int height=surface==content?P(52):Math.Max(P(52),surface.Padding.Vertical+content.Height);
                        surface.Bounds=new(0,y+detail.AutoScrollPosition.Y,width,height);
                        y+=height+P(10);
                    }
                    detail.AutoScrollMinSize=new(0,y);
                }finally{detail.ResumeLayout(true);}
            }
        }finally{arranging=false;}
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        base.OnPaint(e);
        string title=Current is {} area?Topics.First(t=>t.Area==area).Title:"Settings";
        int left=P(Current==null?12:126);
        TextRenderer.DrawText(e.Graphics,title,Current!=null && Width<P(335)?rowFont:titleFont,new Rectangle(left,0,Math.Max(1,Width-left),Current==null?index.Top:P(51)),Ink,TextFlags);
    }
    private const TextFormatFlags TextFlags=TextFormatFlags.NoPrefix|TextFormatFlags.SingleLine|
        TextFormatFlags.VerticalCenter|TextFormatFlags.EndEllipsis|TextFormatFlags.NoPadding;

    private sealed class TopicButton : Button
    {
        private readonly SettingsBrowser host;
        private readonly Topic topic;
        private bool hover;
        internal SettingsArea Area=>topic.Area;
        internal TopicButton(SettingsBrowser host,Topic topic)
        {
            this.host=host;
            this.topic=topic;
            Text=AccessibleName=topic.Title;
            AccessibleDescription=topic.Hint;
            Cursor=Cursors.Hand;
            FlatStyle=FlatStyle.Flat;
            DoubleBuffered=true;
            ResizeRedraw=true;
            BackColor=Canvas;
        }
        protected override void OnMouseEnter(EventArgs e){base.OnMouseEnter(e);hover=true;Invalidate();}
        protected override void OnMouseLeave(EventArgs e){base.OnMouseLeave(e);hover=false;Invalidate();}
        protected override void OnPaint(PaintEventArgs e)
        {
            if(Width<10 || Height<10)return;
            var g=e.Graphics;
            int P(int v)=>host.P(v);
            g.Clear(Canvas);
            g.SmoothingMode=SmoothingMode.AntiAlias;
            void Box(Rectangle r,int radius,Color fill,Color stroke){
                using var path=new GraphicsPath();
                int d=radius*2;
                path.AddArc(r.X,r.Y,d,d,180,90);
                path.AddArc(r.Right-d,r.Y,d,d,270,90);
                path.AddArc(r.Right-d,r.Bottom-d,d,d,0,90);
                path.AddArc(r.X,r.Bottom-d,d,d,90,90);
                path.CloseFigure();
                using var brush=new SolidBrush(fill);
                using var pen=new Pen(stroke,Focused?P(2):1);
                g.FillPath(brush,path);
                g.DrawPath(pen,path);
            }
            var tint=topic.Accent;
            int pad=P(2),mid=Height/2;
            Box(new(pad,pad,Width-2*pad,Height-2*pad),P(11),
                Focused?Color.FromArgb(16,43,61):hover?Color.FromArgb(22,40,63):Color.FromArgb(14,27,47),
                Focused?Aqua:Color.FromArgb(33,53,77));
            int side=Math.Min(P(40),Height-P(12));
            var icon=new Rectangle(P(14),mid-side/2,side,side);
            Box(icon,P(9),Color.FromArgb(28,tint),Color.Transparent);
            TextRenderer.DrawText(g,topic.Icon,host.iconFont,icon,tint,TextFlags|TextFormatFlags.HorizontalCenter);
            int left=icon.Right+P(14),width=Math.Max(1,Width-left-P(36));
            bool hint=Height>=P(55) && width>=P(230);
            TextRenderer.DrawText(g,topic.Title,host.rowFont,
                new Rectangle(left,mid-P(hint?23:13),width,P(26)),Ink,TextFlags);
            if(hint)TextRenderer.DrawText(g,topic.Hint,host.bodyFont,
                new Rectangle(left,mid+P(2),width,P(22)),Muted,TextFlags);
            using var arrow=new Pen(Focused?Aqua:Muted,P(2)){LineJoin=LineJoin.Round};
            int x=Width-P(23);
            g.DrawLines(arrow,new Point[]{new(x-P(3),mid-P(5)),new(x+P(2),mid),new(x-P(3),mid+P(5))});
        }
    }
    protected override void Dispose(bool disposing)
    {
        if(disposing){titleFont.Dispose();bodyFont.Dispose();rowFont.Dispose();iconFont.Dispose();groupFont.Dispose();}
        base.Dispose(disposing);
    }
}
