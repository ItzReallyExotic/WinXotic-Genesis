using GHelper.UI;

namespace GHelper;

public partial class SettingsForm
{
    private sealed partial class MixDesk
    {
        // The device watcher and session scan own all device enumeration.
        private void DrawSources(Graphics g,Rectangle area,float scale,Font normal,Font small)
        {
            int P(int n)=>Math.Max(1,(int)Math.Round(n*scale));
            int gap=P(5),pad=P(7),header=Math.Min(P(28),area.Height/5);
            if(area.Height<70 || area.Width<260)return;
            bool compact=area.Width<700;
            int appWidth=Math.Min(area.Height,area.Width*2/5);
            int standard=(area.Width-appWidth-(compact?2:3)*gap)/(compact?2:3);
            var apps=Inputs.Where(c=>c.Key.StartsWith("app:") || c.Key=="cinema")
                .OrderBy(c=>Group(c)!="Solo").ThenBy(Alias,StringComparer.CurrentCultureIgnoreCase).ToArray();
            void TextIn(string text,Rectangle r,Color color,Font font,bool center=false)
            {
                if(r.Width<=0 || r.Height<=0)return;
                TextRenderer.DrawText(g,text,font,r,color,TextFormatFlags.SingleLine|TextFormatFlags.NoPrefix|
                    TextFormatFlags.EndEllipsis|TextFormatFlags.VerticalCenter|TextFormatFlags.NoPadding|
                    (center?TextFormatFlags.HorizontalCenter:TextFormatFlags.Left));
            }
            Rectangle Section(int x,int width,string title,Color accent,int reserve=0)
            {
                var frame=new Rectangle(x,area.Y,width,area.Height);
                HudDrawing.Surface(g,frame,P(7),C(0x081329),Edge);
                using var stripe=new SolidBrush(accent);
                g.FillRectangle(stripe,x+pad,area.Y+header/4,P(3),header/2);
                TextIn(title,new(x+2*pad,area.Y,width-3*pad-reserve,header),Ink,normal);
                return new(x+pad,area.Y+header,width-2*pad,area.Height-header-gap);
            }
            void Selector(Rectangle body,int row,string title,string caption,string zone,Color accent,Action open)
            {
                int height=body.Height/2,y=body.Y+row*height;
                int cap=Math.Min(P(20),height*2/5);
                TextIn(title,new(body.X+2,y,body.Width-4,cap),accent,small);
                var button=new Rectangle(body.X,y+cap,body.Width,height-cap-1);
                HudDrawing.Surface(g,button,P(5),Face,Edge,focus==zone);
                TextIn(caption,new(button.X+pad,button.Y,button.Width-pad-P(24),button.Height),Ink,small);
                TextIn("⌄",new(button.Right-P(24),button.Y,P(21),button.Height),Aqua,normal,true);
                Add(button,zone,open);
            }
            var recording=Section(area.X,standard,"Recording Devices",Highlights[0]);
            var playback=Section(area.X+standard+gap,standard,"Playback Devices",Aqua);
            for(int i=0;i<4;i++)
            {
                int slot=i;
                string title=i%2==0?"Default":"Default Communications";
                bool pending=endpoints[i]=="Select…";
                Selector(i<2?recording:playback,i%2,(pending?"":deviceOk[i]?"✓  ":"!  ")+title,
                    endpoints[i],(i<2?"Recording · ":"Playback · ")+title,
                    pending?Dim:deviceOk[i]?Aqua:Red,()=>DeviceMenu(slot));
            }

            int appX=area.X+2*(standard+gap);
            var list=Section(appX,appWidth,"Applications",Highlights[5],P(48));
            int cols=1;
            int rows=Math.Max(4,(list.Height+gap)/P(21));
            drops.Add((list,"Solo"));
            int size=rows*cols,pages=Math.Max(1,(apps.Length+size-1)/size);
            assignedPage=Math.Clamp(assignedPage,0,pages-1);
            if(pages>1)
            {
                int arrow=Math.Min(P(22),list.Width/6);
                void PageButton(int x,int delta)
                {
                    var r=new Rectangle(x,area.Y+1,arrow,header-2);
                    HudDrawing.Surface(g,r,P(4),Face,Edge);
                    TextIn(delta<0?"‹":"›",r,Aqua,normal,true);
                    Add(r,delta<0?"Prior assignments":"More assignments",()=>{
                        assignedPage=(assignedPage+pages+delta)%pages;
                        Redraw();
                    });
                }
                PageButton(list.Right-2*arrow,-1);
                PageButton(list.Right-arrow,1);
            }
            if(apps.Length==0)
                TextIn("Play audio to assign an app.",list,Dim,small,true);
            int cellWidth=(list.Width+gap)/cols,cellHeight=(list.Height+gap)/rows;
            for(int n=0;n<size && n+assignedPage*size<apps.Length;n++)
            {
                var app=apps[n+assignedPage*size];
                string group=Group(app),label=Alias(app);
                int split=label.IndexOf(" · ",StringComparison.Ordinal);
                if(split>0 && label==app.Name)label=label[..split];
                Color tint=group=="Solo"?Dim:Tint(group);
                var r=new Rectangle(list.X+n%cols*cellWidth,list.Y+n/cols*cellHeight,cellWidth-gap,cellHeight-gap);
                if(picked==app.Key)HudDrawing.Surface(g,r,P(4),Face,Aqua,true);
                using var tick=new SolidBrush(group=="Solo"?Aqua:tint);
                g.FillRectangle(tick,r.Left,r.Top+2,P(2),Math.Max(1,r.Height-4));
                TextIn(label,new(r.X+pad,r.Y,r.Width-pad-2,r.Height),Ink,small);
                Add(r,"Assign "+app.Key,()=>Popup(Strips.Where(s=>s!="Mic").Append("Solo")
                    .Select(s=>(s=="Solo"?"Unassign":Label(s),(Action)(()=>Assign(app.Key,s))))),app:app.Key);
            }

            if(compact)return;
            var other=Section(area.Right-standard,standard,"Other Sources",Highlights[2]);
            Selector(other,0,"Personal listening device",ListenerChoice(Data.UseB).Label,"Listening device",Aqua,()=>ListenerMenu(Data.UseB));
            Selector(other,1,"Microphone",Inputs.FirstOrDefault(c=>c.Key.StartsWith("mic:"))?.Name??"Choose microphone","Mic source",Highlights[0],()=>DeviceMenu(-1));
        }
    }
}
