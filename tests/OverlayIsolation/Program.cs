using GHelper.Helpers;
using GHelper.Overlay;
using System.Diagnostics;
using System.Runtime.InteropServices;

sealed class OverlayFixture : OSDNativeForm
{
    [DllImport("user32.dll")] static extern nint GetForegroundWindow();
    [DllImport("user32.dll")] static extern int GetWindowLong(nint handle,int index);
    [DllImport("user32.dll")] static extern bool IsWindowVisible(nint handle);
    [DllImport("user32.dll")] static extern uint GetGuiResources(nint handle,uint flags);
    int paints;
    bool fail;

    protected override void PerformPaint(PaintEventArgs e)
    {
        if (fail) throw new InvalidOperationException("fixture");
        e.Graphics.FillRectangle(Brushes.Cyan,0,0,8,8);
        paints++;
    }
    static void Check(bool value,string label)
    {
        if(!value) throw new Exception("FAIL "+label);
        Console.WriteLine("PASS "+label);
    }
    [STAThread]
    static void Main()
    {
        foreach (var reason in new[] {"before","during","running","open failure","pump failure","return"})
        {
            int starts=0,pumps=0,stops=0;
            var session = new FpsMonitorLifetime(()=>stops++);
            Action Open()
            {
                starts++;
                if (reason=="during") session.Stop();
                if (reason=="open failure") throw new IOException();
                return () =>
                {
                    pumps++;
                    if (reason=="running") session.Stop();
                    if (reason=="pump failure") throw new IOException();
                };
            }
            if (reason=="before") session.Stop();
            try { session.Run(Open); } catch (IOException) when(reason.EndsWith("failure")) {}
            session.Stop();
            session.Run(Open);
            Check(starts==(reason=="before"?0:1) && stops==starts &&
                pumps==(reason is "running" or "pump failure" or "return"?1:0),"isolated FPS pump "+reason);
        }
        var size=new Size(350,50);
        var right=new Rectangle(1920,-140,1280,720);
        var left=new Rectangle(-1600,-400,1600,900);
        Check(FitToDisplay(new Point(2200,140),size,right)==new Point(2200,140),"positive secondary origin preserved");
        Check(FitToDisplay(new Point(-1500,-300),size,left)==new Point(-1500,-300),"negative secondary origin preserved");
        Check(FitToDisplay(new Point(4900,1500),size,right,5)==new Point(2845,525),"right and bottom clamp with inset");
        Check(FitToDisplay(new Point(-2400,-800),size,left,5)==new Point(-1595,-395),"negative edge clamp");
        Check(FitToDisplay(new Point(50,50),new Size(8000,9999),left,5)==left.Location,"oversized overlay stays reachable");
        Check(FitToDisplay(new Point(-99,33),new Size(1279,719),right,5)==new Point(1920,-139),"insufficient margin shrinks safely");
        using var app = Process.GetCurrentProcess();
        using var overlay = new OverlayFixture { Size=new Size(128,36), Alpha=0 };
        Check(overlay.paints==0,"no native draw before creation");
        overlay.CreateWindowOnly();
        var hwnd=overlay.Handle;
        Check(hwnd!=0 && !IsWindowVisible(hwnd) && GetForegroundWindow()!=hwnd,"hidden native window created without activation");
        Check((GetWindowLong(hwnd,-20)&(User32.WS_EX_NOACTIVATE|User32.WS_EX_TRANSPARENT)) ==
            (User32.WS_EX_NOACTIVATE|User32.WS_EX_TRANSPARENT),"no-activate and click-through styles");
        Message m=Message.Create(hwnd,0x21,0,0);
        overlay.WndProc(ref m);
        Check(m.Result==3,"mouse activation rejected");
        int initial=overlay.paints;
        overlay.fail=true;
        try { overlay.Invalidate(); throw new Exception("missing injected failure"); }
        catch(InvalidOperationException ex) when(ex.Message=="fixture") {}
        overlay.fail=false;
        overlay.Invalidate();
        Check(overlay.paints==initial+1,"draw gate released on paint exception");
        for(int i=0;i<20;i++) overlay.Invalidate();
        uint before=GetGuiResources(app.Handle,0);
        for(int i=0;i<300;i++) overlay.Invalidate();
        uint after=GetGuiResources(app.Handle,0);
        Console.WriteLine($"GDI handles before={before} after={after}");
        Check(before>0 && after<=before+2,"bounded GDI handles after 300 paints");
        overlay.Location=new Point(70,100);
        Check(overlay.Size==new Size(128,36) && !IsWindowVisible(hwnd) && GetForegroundWindow()!=hwnd,
            "move preserves size and does not show or activate");
        overlay.Hide();
        Check(overlay.Handle==0,"hidden handle released");
        overlay.CreateWindowOnly();
        Check(overlay.Handle!=0 && !IsWindowVisible(overlay.Handle),"recreated game-only surface stays hidden");
        overlay.Dispose();
        Check(overlay.Handle==0,"dispose destroys native handle");
        try { overlay.CreateWindowOnly(); throw new Exception("recreated disposed window"); }
        catch(ObjectDisposedException) { Check(overlay.Handle==0,"dispose prevents stale recreation"); }
    }
}

namespace GHelper { static class Logger { internal static void WriteLine(string message) {} } }
