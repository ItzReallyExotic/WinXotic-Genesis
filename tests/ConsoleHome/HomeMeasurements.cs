using System.Diagnostics;
using System.Runtime.InteropServices;
using GHelper.UI;

// Keep the route, controller timer and message loop live through the idle sample.
// Compare the production form's paint path on one reusable offscreen surface.
internal sealed class HomeMeasurements : Control
{
    [DllImport("user32.dll")] private static extern uint GetGuiResources(nint process, uint flags);

    internal static bool MatchesDirect(ConsoleHome home,bool allHeader=false)
    {
        using var probe=new HomeMeasurements();
        int height=allHeader ? (int)Math.Ceiling(76*home.Height/941f) : home.Height;
        var area=new Rectangle(0,0,home.Width,height);
        // Use the opaque WinForms cache format for exact header comparisons.
        // ARGB blends the outer half-pixel of the antialiased gradient against transparency.
        using var direct=allHeader ? new Bitmap(home.Width,height,System.Drawing.Imaging.PixelFormat.Format32bppRgb)
            : new Bitmap(home.Width,height);
        using var cached=new Bitmap(home.Width,height);
        using (var g=Graphics.FromImage(direct)) home.PaintContent(g,area);
        using (var g=Graphics.FromImage(cached))
        using (var e=new PaintEventArgs(g,area)) probe.InvokePaint(home,e);
        int changed=0, sampled=0;
        int start=allHeader ? 0 : 1, step=allHeader ? 1 : 3;
        for(int y=start; y<height; y+=step)
        for(int x=start; x<home.Width; x+=step)
        {
            var a=direct.GetPixel(x,y);
            var b=cached.GetPixel(x,y);
            sampled++;
            if(Math.Abs(a.R-b.R)+Math.Abs(a.G-b.G)+Math.Abs(a.B-b.B)>(allHeader ? 0 : 12))
            {
                if(changed==0) Console.WriteLine($"first difference at {x},{y}");
                changed++;
            }
        }
        Console.WriteLine($"sampled={sampled} differences={changed}");
        return changed==0;
    }

    internal static int Run(ConsoleHome home)
    {
        using var process=Process.GetCurrentProcess();
        using var probe=new HomeMeasurements();
        using var delay=new System.Windows.Forms.Timer { Interval=1000 };
        double MiB(long bytes)=>bytes/1048576d;
        int result=1;
        int invalidations=0;
        home.Invalidated+=(_,_)=>invalidations++;
        process.Refresh();
        var cpu=process.TotalProcessorTime;
        var elapsed=Stopwatch.StartNew();
        delay.Tick+=(_,_)=>
        {
            delay.Stop();
            if(delay.Interval==1000)
            {
                process.Refresh();
                cpu=process.TotalProcessorTime;
                invalidations=0;
                elapsed.Restart();
                delay.Interval=3000;
                delay.Start();
                return;
            }
            try
            {
                process.Refresh();
                double idleMs=elapsed.Elapsed.TotalMilliseconds;
                double idleCpu=(process.TotalProcessorTime-cpu).TotalMilliseconds;
                Console.WriteLine(FormattableString.Invariant($"idleMs={idleMs:F1} cpuMs={idleCpu:F2} workingMiB={MiB(process.WorkingSet64):F2} privateMiB={MiB(process.PrivateMemorySize64):F2} invalidations={invalidations}"));
                using var bitmap=new Bitmap(home.Width,home.Height);
                using var g=Graphics.FromImage(bitmap);
                void Paint(bool header,int n)
                {
                    home.Publish(["CPU 55 C",$"BAT -{11+n%5} W","TDP 13 W","APU 10 W","FAN 2100"]);
                    var clip=header ? new Rectangle(0,0,home.Width,76) : home.ClientRectangle;
                    g.SetClip(clip);
                    using var e = new PaintEventArgs(g,clip);
                    probe.InvokePaint(home,e);
                }
                foreach(bool header in new[]{false,true})
                {
                    for(int i=0;i<12;i++) Paint(header,i);
                    var samples=new double[100];
                    var initial=GetGuiResources(process.Handle,0);
                    cpu=process.TotalProcessorTime;
                    long before=GC.GetAllocatedBytesForCurrentThread();
                    for(int i=0;i<samples.Length;i++)
                    {
                        var start=Stopwatch.GetTimestamp();
                        Paint(header,i);
                        samples[i]=Stopwatch.GetElapsedTime(start).TotalMilliseconds;
                        if(elapsed.Elapsed.TotalSeconds>18) throw new TimeoutException("measurement deadline");
                    }
                    long allocations=(GC.GetAllocatedBytesForCurrentThread()-before)/samples.Length;
                    process.Refresh();
                    double cpuMs=(process.TotalProcessorTime-cpu).TotalMilliseconds;
                    var final=GetGuiResources(process.Handle,0);
                    Array.Sort(samples);
                    Console.WriteLine(FormattableString.Invariant($"header={header} paints={samples.Length} p50Ms={samples[49]:F3} p95Ms={samples[94]:F3} cpuMs={cpuMs:F2} bytesPerPaint={allocations} workingMiB={MiB(process.WorkingSet64):F2} privateMiB={MiB(process.PrivateMemorySize64):F2} gdiBefore={initial} gdiAfter={final}"));
                    if(initial==0 || final>initial+2) throw new Exception("GDI growth");
                }
                result=0;
            }
            catch(Exception ex){ Console.Error.WriteLine(ex.Message); }
            finally { Application.ExitThread(); }
        };
        delay.Start();
        Application.Run();
        return result;
    }
}
