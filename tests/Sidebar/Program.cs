using GHelper.UI;
using System.Diagnostics;
using System.Runtime.InteropServices;
using Microsoft.Win32.SafeHandles;

namespace GHelper;

public partial class SettingsForm : RForm
{
    private int HudPixels(int units) => (int)Math.Round(units * DeviceDpi / 96.0);
    private readonly Panel rail=new() {Dock=DockStyle.Fill,AutoScroll=true};
    private SettingsForm()
    {
        StartPosition=FormStartPosition.Manual;
        Bounds=new Rectangle(-20000,-20000,250,410);
        ShowInTaskbar=false;
        Opacity=0;
        Controls.Add(rail);
        LoadHudLayout();
        foreach(var page in new[]{HudPage.Home,HudPage.Recompiled,HudPage.Quick,HudPage.Capture,HudPage.Media,
            HudPage.Mixer,HudPage.Remote,HudPage.Shortcuts,HudPage.Tools,HudPage.Settings,HudPage.LibraryShortcut,HudPage.PowerMenu})
        {
            var button=new HudSidebarButton{Height=40,Text=page.ToString()};
            rail.Controls.Add(button);
            sidebarEntries.Add(new(page,button.Text,HudGlyph.Home,button));
        }
        EnableSidebarReordering(rail);
        Show();
        Application.DoEvents();
    }
    [STAThread]
    private static void Main(string[] args)
    {
        using var host = new SettingsForm();
        if(args.Contains("--clock"))
        {
            host.Sample(120,30,false);
            using var timer=new DeadlineTimer();
            foreach(int hz in new[]{60,120})
            {
                host.Sample(hz,120,true);
                host.Sample(hz,120,true,timer);
            }
            return;
        }
        if(!args.Contains("--bench")) { host.Test(); return; }
        host.Sample(60,30,false);
        foreach(int hz in new[]{60,120,60,120}) host.Sample(hz,120,true);
    }

    private void Test()
    {
        int passed=0;
        void Check(bool condition,string name)
        {
            if(!condition)throw new Exception(name);
            Console.WriteLine($"PASS {++passed} {name}");
        }
        var original=LoadSidebarLayout();
        Check(original.Count==12 && original.All(x=>!x.Hidden),"default rail");
        var malformed="""[{"Page":3,"Icon":2},{"Page":9,"Icon":2},{"Page":"bad"},{"Icon":3},{"Page":6,"Icon":3},{"Page":5,"Hidden":true},{"Page":0,"Hidden":true},{"Page":2,"Hidden":true},null]""";
        AppConfig.Set(SidebarLayoutKey,malformed);
        var recovered=LoadSidebarLayout();
        Check(recovered[0].Page==HudPage.Tools && recovered[0].Icon==HudGlyph.Cloud,"retain valid order and custom glyph");
        Check(recovered[1].Page==HudPage.Remote && recovered[1].Icon==HudGlyph.Gear && recovered.Count==12,"one legacy streaming tile");
        Check(!recovered[2].Hidden && recovered[3].Hidden,"required page visible and optional choice retained");
        Check(AppConfig.GetString(SidebarLayoutKey,"")==malformed,"read leaves malformed settings intact");
        SaveSidebarLayout(recovered);
        using(var again=new SettingsForm())
            Check(again.LoadSidebarLayout().SequenceEqual(recovered),"preferences survive form recreation");
        RestoreDefaultSidebarLayout();
        Check(firstSidebarPage==HudPage.Home,"default landing");
        MoveSidebar(HudPage.Mixer,HudPage.Home,false);
        Check(firstSidebarPage==HudPage.Mixer,"new top page applies immediately");
        using(var again=new SettingsForm()) Check(again.firstSidebarPage==HudPage.Mixer,"landing survives restart");
        MoveSidebar(HudPage.PowerMenu,HudPage.Mixer,false);
        MoveSidebar(HudPage.LibraryShortcut,HudPage.Mixer,false);
        Check(firstSidebarPage==HudPage.Mixer,"skip action shortcuts");
        SaveSidebarLayout(LoadSidebarLayout().Select(x=>x.Page==HudPage.Mixer?x with {Hidden=true}:x).ToList());
        Check(firstSidebarPage==HudPage.Home,"skip hidden pages");
        RestoreDefaultSidebarLayout();
        var tile=sidebarEntries.Single(entry=>entry.Page==HudPage.Capture).Button;
        tile.Focus();
        MoveSidebar(HudPage.Capture,HudPage.LibraryShortcut,true);
        Application.DoEvents();
        Check(LoadSidebarLayout()[^2].Page==HudPage.Capture,"move persisted");
        Check(tile.Focused && tile.Top>=0 && tile.Bottom<=rail.ClientSize.Height,"moved focused tile kept visible");
        var before=LoadSidebarLayout();
        AppConfig.Fail=true;
        MoveSidebar(HudPage.Capture,HudPage.Home,false);
        Check(LoadSidebarLayout().SequenceEqual(before) && ScreenNavigation.Messages==1,"write fault keeps layout and raises notice");
        Check(!ToggleSidebarDragLock() && !sidebarDraggingLocked,"write fault preserves lock state");
        AppConfig.Fail=false;
        Check(ToggleSidebarDragLock() && !tile.CanReorder!(),"locked rail rejects reorder");
        using(var again=new SettingsForm()) Check(again.sidebarDraggingLocked,"drag lock persisted");
        ToggleSidebarDragLock();
        RestoreDefaultSidebarLayout();
        rail.AutoScrollPosition=Point.Empty;
        arrangeSidebar!();
        var start=rail.PointToScreen(new Point(20,tile.Top+10));
        tile.BeginReorder!(start);
        tile.PreviewReorder!(start+new Size(0,3*tile.Height));
        Check(tile.HudDropHighlighted && !tile.CanReorder!(),"second drag blocked");
        rail.Hide();
        Check(!tile.HudDropHighlighted && tile.CanReorder!() && sidebarEntries.All(e=>e.Button.HudInsertionAfter==null),
            "hiding rail cancels gesture and marker");
        rail.Show();
        Application.DoEvents();
        Check(LoadSidebarLayout().SequenceEqual(original),"hidden gesture never committed");
        tile.BeginReorder!(start);
        tile.PreviewReorder!(start+new Size(0,3*tile.Height));
        tile.EndReorder!(start+new Size(0,3*tile.Height));
        Check(LoadSidebarLayout()[6].Page==HudPage.Capture && tile.TabIndex==6,"gesture updates saved order and controller tabs");
        Check(sidebarEntries.Select(x=>x.Button.Top).Distinct().Count()==12,"no overlap after commit");
        var back=tile.PointToScreen(new Point(20,10));
        tile.BeginReorder!(back);
        tile.PreviewReorder!(back-new Size(0,3*tile.Height));
        tile.EndReorder!(back-new Size(0,3*tile.Height));
        Check(LoadSidebarLayout().SequenceEqual(original),"reverse center drop restores original order");
        var edge=rail.PointToScreen(new Point(20,rail.ClientSize.Height-2));
        tile.BeginReorder!(start);
        tile.PreviewReorder!(edge);
        Application.DoEvents();
        Check(sidebarEntries.All(e=>e.Button.Top>=0 && e.Button.Bottom<=rail.ClientSize.Height),"all tiles fit without scrolling");
        tile.EndReorder!(null);
        var offset=rail.AutoScrollPosition;
        var until=Environment.TickCount64+350;
        while(Environment.TickCount64<until) { Application.DoEvents();Thread.Sleep(10); }
        Check(rail.AutoScrollPosition==offset && LoadSidebarLayout().SequenceEqual(original),"cancel stops edge scrolling without saving");
    }

    // Process-local, one-shot pacing for the harness only. No change to system timer resolution.
    private sealed class DeadlineTimer : WaitHandle
    {
        [DllImport("kernel32.dll", EntryPoint="CreateWaitableTimerExW",SetLastError=true)]
        private static extern SafeWaitHandle CreateTimer(nint security,nint name,uint flags,uint access);
        [DllImport("kernel32.dll",SetLastError=true)]
        private static extern bool SetWaitableTimer(SafeWaitHandle timer,in long due,int period,nint callback,nint state,bool resume);

        internal DeadlineTimer()
        {
            SafeWaitHandle=CreateTimer(0,0,2,0x100002);
            if(SafeWaitHandle.IsInvalid) throw new System.ComponentModel.Win32Exception();
        }
        internal void Delay(double milliseconds)
        {
            long due=-Math.Max(1,(long)(milliseconds*10000));
            if(!SetWaitableTimer(SafeWaitHandle,in due,0,0,0,false))throw new System.ComponentModel.Win32Exception();
            if(!WaitOne(1000)) throw new TimeoutException();
        }
    }

    private void Sample(int hz,int frames,bool report,DeadlineTimer? timer=null)
    {
        var tile=sidebarEntries.Single(entry=>entry.Page==HudPage.Capture).Button;
        var times=new double[frames];
        var memory=new long[frames];
        var start=rail.PointToScreen(new Point(30,90));
        tile.BeginReorder!(start);
        var clock=Stopwatch.StartNew();
        int missed=0,lateBefore=0,overBudget=0;
        var late=new double[frames];
        for(int i=0;i<frames;i++)
        {
            double target=i*1000.0/hz;
            while(clock.Elapsed.TotalMilliseconds<target)
            {
                Application.DoEvents();
                if(timer==null) Thread.Sleep(1);
                else if(target>clock.Elapsed.TotalMilliseconds)timer.Delay(target-clock.Elapsed.TotalMilliseconds);
            }
            var point=new Point(start.X,start.Y+Math.Abs(i%40-20)*11);
            long allocated=GC.GetAllocatedBytesForCurrentThread();
            late[i]=clock.Elapsed.TotalMilliseconds-target;
            if(late[i]>=1000.0/hz)lateBefore++;
            long before=Stopwatch.GetTimestamp();
            tile.PreviewReorder!(point);
            times[i]=Stopwatch.GetElapsedTime(before).TotalMicroseconds;
            memory[i]=GC.GetAllocatedBytesForCurrentThread()-allocated;
            if(times[i]>=1_000_000.0/hz)overBudget++;
            if(clock.Elapsed.TotalMilliseconds>=target+1000.0/hz)missed++;
        }
        tile.EndReorder!(null);
        if(report) Console.WriteLine($"clock={(timer==null?"sleep":"local")} targetHz={hz} frames={frames} p95_us={times.Order().ElementAt(113):F1} callback_bytes={memory.Average():F0} missed={missed} lateBefore={lateBefore} callbackOver={overBudget} p95StartDelayMs={late.Order().ElementAt(113):F2} elapsed_ms={clock.ElapsedMilliseconds}");
    }
}
