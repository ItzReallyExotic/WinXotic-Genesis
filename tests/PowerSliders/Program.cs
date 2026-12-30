using GHelper.UI;

namespace GHelper.UI;

internal interface IDirectionalControl { bool Adjust(int direction); }
internal static class RForm
{
    public static Color CosmicAccent=>Color.Cyan;
    public static Color foreMain=>Color.White;
    public static Color chartGrid=>Color.Gray;
}
internal sealed class Probe : RTrackBar
{
    internal void Send(int message,int x,int y=10)
    {
        var m=Message.Create(Handle,message,IntPtr.Zero,(IntPtr)((y<<16)|(ushort)x));
        WndProc(ref m);
    }
    internal void Wheel(int delta)=>OnMouseWheel(new HandledMouseEventArgs(MouseButtons.None,0,0,0,delta));
}
internal static class Program
{
    [STAThread]
    static void Main()
    {
        int count=0;
        void Check(bool ok,string label)
        {
            if(!ok)throw new Exception(label);
            count++;
        }
        foreach(var (width,height) in new[]{(192,24),(260,38),(508,74),(768,84)})
        {
            var t=new RTrackBar.PowerTrack(width,height,5,35);
            for(int n=5;n<=35;n++)Check(t.ValueAt(t.Thumb(n))==n,"position round trip");
            Check(t.ValueAt(-40)==5 && t.ValueAt(width+40)==35,"off-track clamp");
        }
        using var slider=new Probe{Minimum=5,Maximum=35,Value=17,AutoSize=false,Size=new Size(360,42)};
        slider.EnablePowerInput();
        int previews=0,commits=0;
        slider.Scroll+=(_,_)=>previews++;
        slider.CommitAdjustment=()=>commits++;
        var track=new RTrackBar.PowerTrack(slider.Width,slider.Height,5,35);
        using(var preview=new Bitmap(slider.Width,slider.Height))
        {
            slider.DrawToBitmap(preview,slider.ClientRectangle);
            Check(preview.GetPixel(track.Button/2,slider.Height/2).G>200 &&
                preview.GetPixel(track.Button/2,slider.Height/2).R<80,"minus visible");
            Check(preview.GetPixel(track.Thumb(17),slider.Height/2).R>200,"thumb visible");
        }
        slider.Send(0x201,track.Thumb(25));
        Check(slider.Value==25 && commits==0 && previews==1,"tap previews the exact position");
        slider.Send(0x200,track.Thumb(29));
        Check(slider.Value==29 && commits==0,"drag preview");
        slider.Send(0x202,track.Thumb(26));
        Check(slider.Value==26 && commits==1 && !slider.AdjustingPower,"release commits once");
        slider.Send(0x201,track.Thumb(26)+5);
        Check(slider.Value==26,"off-center grab preserves value");
        slider.Send(0x202,track.Thumb(20)+5);
        Check(slider.Value==20,"off-center drag preserves offset");
        slider.Send(0x201,1);slider.Send(0x202,1);
        Check(slider.Value==19,"minus one watt");
        slider.Send(0x201,359);slider.Send(0x202,359);
        Check(slider.Value==20,"plus one watt");
        slider.Send(0x201,1);slider.Send(0x202,250);
        Check(slider.Value==20,"drag off minus cancels tap");
        slider.Wheel(60);Check(slider.Value==20,"fractional wheel");
        slider.Wheel(60);Check(slider.Value==21,"one watt per detent");
        var pad=(IDirectionalControl)slider;
        Check(pad.Adjust(4) && slider.Value==20 && pad.Adjust(8) && slider.Value==21,"gamepad fine steps");
        Check(!pad.Adjust(1) && !pad.Adjust(2),"vertical navigation free");
        slider.Send(0x201,track.Thumb(28));
        slider.CancelPowerInput();
        Check(!slider.AdjustingPower,"profile switch cancels pointer capture");
        slider.Enabled=false;
        pad.Adjust(4);slider.Wheel(120);
        Check(slider.Value==28,"locked controls stay locked");
        Console.WriteLine($"PASS {count} power slider checks without hardware writes");
    }
}
