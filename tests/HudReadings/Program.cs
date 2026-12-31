using GHelper.Helpers;
using System.IO;
using GHelper.Ally;
using GHelper.Battery;
using System.Diagnostics;
using GHelper.UI;

internal sealed class Harness : Form
{
    protected override bool ShowWithoutActivation => true;

    [STAThread]
    static int Main(string[] args)
    {
        if (args.Contains("--home-tiles"))
        {
            int cases = 0;
            foreach (int dpi in new[] { 96, 120, 144, 168, 192 })
            foreach (int panel in new[] { 600, 720, 800, 900, 1046, 1080, 1200, 1440, 2160 })
            foreach (int edge in new[] { -500, 0, 120, 400, 650, 730, 1000, 1500 })
            {
                int top = 137 * dpi / 96, controls = 159 * dpi / 96;
                int available = panel - top - 100 * dpi / 96;
                int height = RouteLayout.CinemaHeight(panel, top, edge, controls, available, 90 * dpi / 96);
                if (height <= controls || height > Math.Max(controls+1,available))
                    throw new Exception("Cinema escaped its allocated space");
                if (panel == 1046 && dpi == 96 && edge == 650 && top + height - controls != 680)
                    throw new Exception("Cinema default edge");
                cases++;
            }
            Console.WriteLine($"PASS {cases} Cinema dock bounds");
            if (RouteLayout.PreviewZoom(320,240) * 294 < 320 || RouteLayout.PreviewZoom(480,356) * 460 < 480 ||
                RouteLayout.PreviewZoom(1920,1080) != 1 || RouteLayout.PreviewZoom(0,0) != 1)
                throw new Exception("Legacy video border coverage");
            foreach (int dpi in new[] { 96, 120, 144, 168, 192 })
            foreach (int screen in new[] { 720, 800, 900, 1080, 1200, 1440 })
            for (int count = 1; count <= 101; count++)
            {
                int chrome = 40 * dpi / 96;
                int available = screen - 260 * dpi / 96;
                int width = RouteLayout.PanelWidth(575, 6) * dpi / 96;
                if (width != 698 * dpi / 96) throw new Exception("Panel changed width");
                var (capacity, height) = RouteLayout.HomeGrid(available, chrome, width, dpi);
                const int columns = RouteLayout.HomeColumns;
                int rows = capacity / columns;
                if (height + chrome != available || rows < 1 || columns != 3)
                    throw new Exception("Shelf gap, overflow or reordered top row");
                if (height * 96 >= 760 * dpi && rows < 4) throw new Exception("Fixed row limit");
                int mediaHeight = height / rows - (32 * dpi + 48) / 96;
                int mediaWidth = (width - 110 * dpi / 96) / columns;
                if (rows > 1 && mediaHeight + 2 < mediaWidth * 9 / 16) throw new Exception("Preview compressed");
                if (screen == 1080 && dpi == 96 && (mediaWidth < 195 || mediaHeight < 120))
                    throw new Exception("Small Ally preview");
                int start = 0;
                var seen = new HashSet<int>();
                for (int step = 0; step < count; step++)
                {
                    var window = RouteLayout.HomeWindow(start, count, capacity);
                    if (window.Distinct().Count() != Math.Min(count, capacity)) throw new Exception("Duplicate");
                    seen.UnionWith(window);
                    int next = RouteLayout.ScrollHome(start, count, 1);
                    var after = RouteLayout.HomeWindow(next, count, capacity);
                    if (!window.Skip(columns).SequenceEqual(after.Take(Math.Max(0, window.Length - columns))))
                        throw new Exception("Jump at wrap");
                    if (RouteLayout.ScrollHome(next,count,-1) != start) throw new Exception("Reverse");
                    start = next;
                }
                if (seen.Count != count || start != 0) throw new Exception("Incomplete loop");
            }
            Console.WriteLine("PASS Home grid, 3030 combinations of DPI, height and history, continuous wrap and reverse");
            return 0;
        }
        if (args.Contains("--pulse"))
        {
            var soft = new GHelper.Ally.BatteryBudget();
            int Limit(float fps=60, int gpu=60, decimal? draw=25, int budget=17) =>
                soft.Apply(17, budget, draw, fps, 60, gpu, 50, 17);
            for (int i=0;i<4;i++) if (Limit()!=17) throw new Exception("Premature reduction");
            if (Limit()!=16 || Limit(55)!=17) throw new Exception("FPS recovery");
            for (int i=0;i<45;i++) if (Limit()!=17) throw new Exception("Cooldown");
            for (int i=0;i<60;i++)
                if (Limit(0)!=17 || Limit(gpu:97)!=17 || Limit(draw:null)!=17 || Limit(budget:0)!=17)
                    throw new Exception("Gameplay guard");
            for (int i=0;i<100;i++) Limit();
            if (Limit()!=6 || Limit(budget:0)!=17) throw new Exception("Minimum and AC recovery");
            Console.WriteLine("PASS budget pressure, FPS recovery, missing data, cooldown, floor and disabled state");
            var policy = new GHelper.Ally.PulsePolicy();
            int w = GHelper.Ally.PulsePolicy.StartWatts;
            void Check(int n, int fps, int expected, int goal = 60, int gpu = 98, float p95 = 0)
            {
                for (int i=0;i<n;i++) w = policy.Next(w,25,w,30,gpu,fps,goal,p95);
                if(w != expected) throw new Exception($"Pulse expected {expected}, got {w}");
            }
            Check(8,60,12);
            Check(1,9,13);
            if (policy.Minimum != 0) throw new Exception("Loading screen learned as a floor");
            policy.LoadMinimum(0);
            Check(100,0,13);
            Check(7,60,13);
            Check(1,60,12);
            Check(1,59,13,p95:32);
            Check(150,60,13);
            if (policy.Minimum != 13 || policy.Protect(6,25) != 13) throw new Exception("Failed cut not protected");
            string game = @"C:\Games\Title\versions\0123456789abcdef\game.exe";
            var key = PulseMemory.Key(game,false,60,60);
            if (PulseMemory.ContextKey(key,1600,900) == PulseMemory.ContextKey(key,1920,1080))
                throw new Exception("Display contexts collided");
            SessionReport.Begin(null);
            var time = Environment.TickCount64;
            for (int n=0;n<181;n++) SessionReport.Add(new(time+1000*n,60,18,55,13,20,13,70,"Stable"));
            SessionReport.Add(new(time+300000,60,18,55,13,20,13,70,"After gap"));
            string report = SessionReport.Summary().Replace(',', '.');
            if (SessionReport.Overhead != 7 || !report.Contains("1.00 Wh over 180s") ||
                !report.Contains("Median FPS 60") || !report.Contains("3.0 FPS/W")) throw new Exception(report);
            SessionReport.Finish();
            Console.WriteLine("PASS display isolation, integrated Wh, telemetry gap, overhead, median FPS and efficiency");
            string folder = Directory.CreateTempSubdirectory("wx-pulse-").FullName;
            try
            {
                if (!PulseMemory.Save(folder,key,policy.Minimum)) throw new Exception("Save failed");
                if (PulseMemory.Key(game.Replace("0123456789abcdef","abcdef9876543210").ToLowerInvariant(),false,60,60) != key)
                    throw new Exception("Game update lost memory");
                foreach(string other in new[]{PulseMemory.Key(game,true,60,60), PulseMemory.Key(game,false,40,60),
                    PulseMemory.Key(game,false,60,120), PulseMemory.Key(game.Replace("Title","Other"),false,60,60)})
                    if (PulseMemory.Read(folder,other,25)!=0) throw new Exception("Profile isolation");
                policy = new PulsePolicy();
                policy.LoadMinimum(PulseMemory.Read(folder,key,25));
                w = policy.Initial;
                Check(200,60,13);
                Check(20,0,13);
                if(!PulseMemory.Save(folder,key,0) || PulseMemory.Read(folder,key,25)!=0) throw new Exception("Forget");
                File.WriteAllText(Path.Combine(folder,key+".watts"), "999");
                if(PulseMemory.Read(folder,key,25)!=0) throw new Exception("Out of bounds");
                Console.WriteLine("PASS persistent minimum, 350 stable samples, budget floor, game and mode isolation, reset");
            }
            finally { Directory.Delete(folder,true); }
            Check(3,42,14);
            Check(3,42,13);
            Check(12,42,13);
            policy.LoadMinimum(0); Check(3,40,14); Check(3,58,14);
            Check(7,0,13);
            policy.LoadMinimum(0); Check(13,43,13,goal:0); Check(2,43,12,goal:0);
            Check(1,35,13,goal:0);
            policy.LoadMinimum(0); Check(100,60,8);
            Check(3,0,13);
            policy.LoadMinimum(0); Check(50,60,13,p95:35);
            policy.LoadMinimum(13);
            Check(80,9,13,goal:0);
            if(policy.Goal!=0) throw new Exception("Loading frames learned");
            Check(45,45,13,goal:0);
            if(policy.Goal!=45 || policy.Proven!=13) throw new Exception("Stable sample not learned");
            Check(90,38,13,goal:60,gpu:20);
            if(policy.Suggested!=30) throw new Exception("Unattainable goal");
            Console.WriteLine("PASS low start, learned target, saturated GPU, no FPS, pacing, trial cuts and no-gain rollback");
            Console.WriteLine("Pulse demand, target, missing data, hysteresis and source bounds passed");
            return 0;
        }
        if (args.Contains("--ally-limits"))
        {
            var stale = GHelper.Mode.AllyLimits.Load(25, 8, 8, 5, 50);
            if (stale != new GHelper.Mode.AllyLimits(25, 25, 25)) throw new Exception("Inverted boosts");
            for (int profile = 0; profile <= 2; profile++)
            for (int watts = 5; watts <= 50; watts++)
            {
                var limits = stale.ChangeTotal(watts,true);
                var patch = limits.ForProfile(profile,true);
                if (limits.Sustained != limits.Slow || limits.Slow != limits.Fast ||
                    patch.Count != 5 || patch[$"auto_apply_power_{profile}"] != 1 ||
                    patch[$"power_limits_linked_{profile}"]!=1 ||
                    patch[$"limit_total_{profile}"] != watts || patch[$"limit_fast_{profile}"] != limits.Fast ||
                    patch[$"limit_slow_{profile}"] != limits.Slow)
                    throw new Exception("Profile mismatch");
            }
            var separate=new GHelper.Mode.AllyLimits(13,17,25);
            if(separate.ChangeTotal(12,false)!=new GHelper.Mode.AllyLimits(12,17,25) ||
               separate.ChangeSlow(19,false)!=new GHelper.Mode.AllyLimits(13,19,25) ||
               separate.ChangeFast(30,false)!=new GHelper.Mode.AllyLimits(13,17,30) ||
               separate.ChangeSlow(10,false)!=new GHelper.Mode.AllyLimits(10,10,25) ||
               separate.ChangeFast(16,false)!=new GHelper.Mode.AllyLimits(13,16,16))
                throw new Exception("Independent edits affected an unrelated rail");
            int cases=0;
            foreach(int profile in new[]{0,1,2,3,12})
            foreach(bool linked in new[]{false,true})
            for(int w=5;w<=50;w++)
            foreach(var edit in new[]{separate.ChangeTotal(w,linked),separate.ChangeSlow(w,linked),separate.ChangeFast(w,linked)})
            {
                if(edit.Sustained>edit.Slow || edit.Slow>edit.Fast || edit.Sustained<5 || edit.Fast>50 ||
                   linked && edit!=new GHelper.Mode.AllyLimits(w,w,w))throw new Exception("Invalid rail ordering");
                var values=edit.ForProfile(profile,linked);
                var read=GHelper.Mode.AllyLimits.FromProfile(profile,values[$"power_limits_linked_{profile}"],
                    values[$"limit_total_{profile}"],values[$"limit_slow_{profile}"],values[$"limit_fast_{profile}"],5,50);
                if(read!=edit)throw new Exception("Stored limits or lock lost");
                cases++;
            }
            if(GHelper.Mode.AllyLimits.FromProfile(0,-1,13,17,25,5,50)!=new GHelper.Mode.AllyLimits(13,13,13) ||
               GHelper.Mode.AllyLimits.FromProfile(3,-1,13,17,25,5,50)!=separate)
                throw new Exception("Legacy profiles changed before editing");
            Console.WriteLine($"138 locked profile edits and {cases} independent/linked rail round trips passed");
            return 0;
        }
        if (args.Contains("--display-fit"))
        {
            var client = new Rectangle(0, 0, 718, 864);
            var view = new Rectangle(76, 120, 630, 730);
            var edge = new Rectangle(315, 680, 315, 50);
            if (!RouteLayout.FitsViewport(client, view, [edge]) ||
                RouteLayout.FitsViewport(client, view, []) ||
                RouteLayout.FitsViewport(client, Rectangle.Empty, [edge]) ||
                RouteLayout.FitsViewport(client, new Rectangle(76, 120, 650, 730), [edge]) ||
                RouteLayout.FitsViewport(client, view, [edge, new Rectangle(0, 0, 631, 1)]) ||
                RouteLayout.FitsViewport(client, view, [new Rectangle(0, 730, 10, 1)]) ||
                RouteLayout.FitsViewport(client, view, [new Rectangle(-1, 0, 100, 100)]))
                throw new Exception("Resolution verification failed");
            Console.WriteLine("7 display layout acceptance and rejection checks passed");
            return 0;
        }
        if (args.Contains("--route-fit"))
        {
            int count = 0;
            foreach (var area in new[] { new Rectangle(0,0,1280,680), new Rectangle(0,0,1600,876),
                new Rectangle(-1920,20,1920,1032), new Rectangle(120,40,1024,600) })
            foreach (var dpi in new[] { 96, 120, 144, 168, 192 })
            {
                int rail = area.Height - 140 * dpi / 96;
                foreach (int links in new[] { 3, 9, 15 })
                {
                    int slot = RouteLayout.RailHeight(rail, links, 37 * dpi / 96);
                    if (slot < 1 || slot * links > rail) throw new Exception("Rail overflow");
                }
                foreach (var design in new Size[] { new(1350,1318), new(1400,912), new(1310,690), new(900,1340),
                    new(800,523), new(1033,1759), new(1412,1712), new(900,1423), new(900,548) })
                {
                    var content = new Size(design.Width * dpi / 192, design.Height * dpi / 192);
                    var owner = new Rectangle(area.Right - 575, area.Top + 5, 575, area.Height - 10);
                    var chrome = new Size(12,28);
                    var bounds = RouteLayout.Fit(area, owner, chrome, content, 52);
                    var viewport = bounds.Size - chrome - new Size(0,52);
                    float factor = RouteLayout.ScaleToFit(viewport, content);
                    if (!area.Contains(bounds) || factor <= 0 || factor > 1 ||
                        Math.Round(content.Width * factor) > viewport.Width ||
                        Math.Round(content.Height * factor) > viewport.Height)
                        throw new Exception($"Page overflow {design} {dpi} {area}");
                    count++;
                }
            }
            for (int rows = 1; rows <= 3; rows++)
                foreach (int chrome in new[] { 46, 76 })
                    for (int height = chrome + rows * 65; height <= 1200; height++)
                    {
                        int row = RouteLayout.ShelfRow(height, chrome, rows, 65, 156);
                        if (row < 65 || row > 156 || rows * row + chrome > height)
                            throw new Exception("Game shelf overflow");
                    }
            Console.WriteLine($"{count} route geometries, 60 rail layouts and shelf row sizing passed");
            return 0;
        }
        if (args.Contains("--gpu")) { TestGpu(); return 0; }
        if (args.Contains("--battery"))
        {
            if (BatteryIntelligence.Usable(40,80,10)!=32 || BatteryIntelligence.Usable(4,80,10)!=0 ||
                BatteryIntelligence.Usable(null,80,10)!=null) throw new Exception("Reserve calculation");
            TestBattery(); return 0;
        }
        if (args.Contains("--media")) { TestMedia(); return 0; }
        if (args.Contains("--layout")) { GHelper.SettingsForm.TestLayout(); return 0; }
        using var host = new Harness { ShowInTaskbar=false, StartPosition=FormStartPosition.Manual,
            Bounds=new Rectangle(-18000,-18000,520,130), FormBorderStyle=FormBorderStyle.None,
            BackColor=Color.FromArgb(12,16,28), ForeColor=Color.White };
        using var surface=new Panel { Size=new Size(480,28) };
        host.Controls.Add(surface);
        var baseline=args.Contains("--baseline");
        Action<int> update;
        if (baseline)
        {
            var value=new CosmicLabel { TextAlign=ContentAlignment.TopRight,Bounds=new Rectangle(80,0,400,28),
                Font=CosmicTypography.Instrument };
            surface.Controls.Add(value);
            update=i=>value.Text=$"CPU: {52+i%10} C  Fan: {2200+i%90} RPM";
        }
        else
        {
            var row=new HudReadings(null) {Dock=DockStyle.Fill, Font=CosmicTypography.Body};
            surface.Controls.Add(row);
            update=i=>row.Publish(new HudSample($"{52+i%10} C",null,$"{2200+i%90}RPM",-13.5m,20,14.7f,65,"Performance"));
            if (args.Contains("--compact")) { TestCompact(row); return 0; }
            if (args.Contains("--check")) { Test(row); return 0; }
        }

        int result=1;
        host.Shown+=async (_,_) =>
        {
            try
            {
                using var frame=new Bitmap(surface.Width,surface.Height);
                void PaintFrame(int i)
                {
                    update(i);
                    surface.DrawToBitmap(frame,surface.ClientRectangle);
                }
                for (int i=0;i<40;i++) PaintFrame(i);
                await Task.Delay(200);
                using var process=Process.GetCurrentProcess();
                process.Refresh();
                double working=process.WorkingSet64/1048576d;
                double reserved=process.PrivateMemorySize64/1048576d;
                var before=process.TotalProcessorTime;
                var sw=Stopwatch.StartNew();
                await Task.Delay(3000);
                double idle=sw.Elapsed.TotalMilliseconds;
                process.Refresh();
                double idleCpu=(process.TotalProcessorTime-before).TotalMilliseconds;
                var samples=new double[300];
                before=process.TotalProcessorTime;
                long bytes=GC.GetAllocatedBytesForCurrentThread();
                for (int i=0;i<samples.Length;i++)
                {
                    var start=Stopwatch.GetTimestamp();
                    PaintFrame(i);
                    samples[i]=Stopwatch.GetElapsedTime(start).TotalMilliseconds;
                }
                long allocated=(GC.GetAllocatedBytesForCurrentThread()-bytes)/samples.Length;
                process.Refresh();
                double paintCpu=(process.TotalProcessorTime-before).TotalMilliseconds;
                Array.Sort(samples);
                Console.WriteLine(FormattableString.Invariant($"baseline={baseline} dpi={surface.DeviceDpi} idleMs={idle:F1} idleCpuMs={idleCpu:F2} workingMiB={working:F2} privateMiB={reserved:F2} medianMs={samples[149]:F4} p95Ms={samples[284]:F4} activeCpuMs={paintCpu:F2} bytesPerPaint={allocated}"));
                result=0;
            }
            catch(Exception ex){Console.Error.WriteLine(ex.Message);}
            finally {host.Close();}
        };
        Application.Run(host);
        return result;
    }

    static void TestMedia()
    {
        void Check(bool value, string label)
        {
            if(!value) throw new Exception(label);
            Console.WriteLine("PASS "+label);
        }
        var transport=new MediaTransport();
        int first=transport.Begin()!.Value;
        Check(transport.Begin()==null,"double click rejected");
        transport.Hide();
        Check(!transport.Current(first),"hidden result discarded");
        transport.End();
        Check(transport.Begin() is int next && transport.Current(next),"new page can refresh");
        string? Choose(params string[] ids)=>MediaTransport.Unique(ids,id=>id,"Spotify");
        Check(Choose("UnrelatedSpotifyPlayer","Spotify")=="Spotify","unrelated substring ignored");
        Check(Choose(@"C:\Synthetic\Spotify.exe")!=null,"desktop source");
        Check(Choose("SpotifyAB.SpotifyMusic_zpdnekdrzrea0!Spotify")!=null,"packaged source");
        Check(Choose("SpotifyMusicPlayer","SpotifyAB.SpotifyMusic_unknown!Player")==null,"unrecognized source ignored");
        Check(Choose("Spotify","Spotify.exe")==null,"ambiguous session disabled");
        Check(Choose()==null,"no session disabled");
        var playing=new MediaControls(true,true,true,true,false,true);
        var paused=playing with {Playing=false};
        Check(playing.Primary==MediaOperation.Pause && paused.Primary==MediaOperation.Play,"directional actions take priority");
        Check(!paused.Allows(MediaOperation.Pause,playing),"stale direction refused");
        var toggle=playing with {Pause=false,Play=false};
        Check(toggle.Primary==MediaOperation.Toggle && toggle.Allows(MediaOperation.Toggle,toggle),"toggle-only player");
        Check(!(toggle with {Playing=false}).Allows(MediaOperation.Toggle,toggle),"late toggle state change");
        Check((playing with {Pause=false,Toggle=false}).Primary==MediaOperation.None,"play-only disabled while playing");
        Check((paused with {Play=false,Toggle=false}).Primary==MediaOperation.None,"pause-only disabled while paused");
        Check(playing.Allows(MediaOperation.Next,playing) && !playing.Allows(MediaOperation.Previous,playing),"skip availability");
        Check(!(playing with {Next=false}).Allows(MediaOperation.Next,playing),"withdrawn command refused");
        Check(!default(MediaControls).Allows(MediaOperation.None,default),"empty operation refused");
    }

    static void TestCompact(HudReadings row)
    {
        static void Check(bool ok,string label)
        {
            if(!ok) throw new Exception(label);
            Console.WriteLine("PASS "+label);
        }
        row.Dock=DockStyle.None;
        row.Configure("Profile,BatteryFlow,ConfiguredTdp,ApuPower,Fan");
        row.Publish(new HudSample(null,null,"3200RPM",-118.7m,30,17.9f,null,"A very long experimental power profile"));
        foreach(int width in new[]{480,420,360,640})
        {
            row.Size=new Size(width,32);
            using var image=new Bitmap(width,row.Height);
            row.DrawToBitmap(image,row.ClientRectangle);
            var captions=row.Captions.ToArray();
            Check(Enumerable.Range(0,5).Sum(row.CellWidth)==width,"single row fits "+width);
            for(int i=1;i<5;i++)
                Check(row.CellWidth(i)-4>=TextRenderer.MeasureText(captions[i],row.Font,Size.Empty,
                    TextFormatFlags.SingleLine|TextFormatFlags.NoPadding|TextFormatFlags.NoPrefix).Width,
                    "numeric reading "+i+" with units fits "+width);
        }
        Check(row.AccessibleName!.Contains("experimental power profile"),"complete profile accessible");
        row.Configure("BatteryFlow,ApuPower");
        using var resized=new Bitmap(row.Width,row.Height);
        row.DrawToBitmap(resized,row.ClientRectangle);
        Check(row.CellWidth(0)+row.CellWidth(1)==row.Width,"reconfigure recomputes widths");
    }

    static void TestGpu()
    {
        void Check(bool ok,string note)
        {
            if (!ok) throw new InvalidOperationException(note);
            Console.WriteLine("PASS "+note);
        }
        foreach (var invalid in new float?[]{null,0,-1,125,float.NaN,float.PositiveInfinity})
            Check(GpuReading.From(invalid,70,68,4096)==default,"invalid temperature allows fallback and masks stale readings");
        Check(GpuReading.From(50,null,null,null)==new GpuReading(true,null,null,null),"absent metrics remain unavailable");
        Check(GpuReading.From(50,0,0,0)==new GpuReading(true,0,0,0),"idle zeroes preserved");
        Check(GpuReading.From(50,101,55,-1)==new GpuReading(true,null,55,null),"invalid usage does not mask valid memory");
        Check(GpuReading.From(50,30,-1,1024)==new GpuReading(true,30,null,1024),"invalid memory percent independent of storage");
    }

    static void TestBattery()
    {
        void Check(bool ok,string note)
        {
            if (!ok) throw new InvalidOperationException(note);
            Console.WriteLine("PASS "+note);
        }
        var sample = new BatteryMeasurement(1000,-12m,20000,80000);
        BatteryDisplay Read(byte flags=255, byte percent=255, long now=1500) =>
            BatteryDisplay.Resolve(flags,percent,255,-1,sample,now);
        Check(BatteryChargeStatus.Unknown.HasFlag(BatteryChargeStatus.NoSystemBattery),"unknown flags reproduce false absence");
        Check(Read() is {Absent:false, Charging:false, Percent:25, Rate:-12m, Seconds:null, Line:PowerLineStatus.Unknown},
            "unknown status uses recent measured energy only");
        Check(Read(128,95) is {Absent:true, Percent:null, Rate:null, Remaining:null},"confirmed absence overrides cached sample");
        Check(Read(8,0) is {Charging:true, Percent:0},"zero percent survives presentation");
        Check(Read(0,100).Percent==100,"native percent preferred over capacity");
        Check(Read(now:8001) is {Percent:null, Remaining:null, Rate:null},"expired measurement unavailable");
        Check(Read(now:999).Percent==null,"negative sample age refused");
        Check(Read(percent:200).Percent==25,"invalid native percent uses fresh fallback");
        sample=sample with {Remaining=uint.MaxValue,Rate=decimal.MaxValue};
        Check(Read() is {Percent:null,Rate:null,Remaining:null},"sentinels stay unavailable");
        sample=sample with {Remaining=90000};
        Check(Read().Percent==null,"inconsistent capacities stay unavailable");
        sample=sample with {Remaining=0};
        Check(Read().Percent==0,"zero measured remaining energy distinct from unavailable");
        Check(BatteryDisplay.Resolve(255,255,0,900,null,1) is {Percent:null,Line:PowerLineStatus.Offline,Seconds:900},
            "Windows runtime independent of missing wattage");
    }

    static void Test(HudReadings row)
    {
        void Check(bool ok, string note)
        {
            if (!ok) throw new Exception("FAIL "+note);
            Console.WriteLine("PASS "+note);
        }
        var snapshot=new HudSample("58 C","44 C","2250RPM",-12m,18,11.5f,79,"Balanced");
        Check(row.WantsApu && row.LayoutKey.Split(',').Length==5,"default single row, five readings");
        Check(row.Publish(snapshot) && !row.Publish(snapshot),"skip unchanged redraws");
        Check(snapshot.Format(HudMetric.BatteryFlow)=="-12W","battery discharge direction");
        Check((snapshot with {BatteryWatts=25m}).Format(HudMetric.BatteryFlow)=="+25W","battery charge direction");
        Check(snapshot.Format(HudMetric.ConfiguredTdp)=="18W" && snapshot.Format(HudMetric.ApuPower)==$"{11.5f:0.#}W",
            "configured limit is separate from sensor reading");
        Check((snapshot with { TdpSource=TdpSource.Configured }).Format(HudMetric.ConfiguredTdp)=="18W target",
            "unverified limit is marked as a target");
        Check((snapshot with { TdpSource=TdpSource.HardwareVerified }).Format(HudMetric.ConfiguredTdp)=="18W",
            "verified hardware limit has no target suffix");
        Check(TdpReading.AllyXProfileTarget(2, PowerLineStatus.Online)==13,"Silent ignores inactive slider");
        Check(TdpReading.AllyXProfileTarget(0, PowerLineStatus.Offline)==17,"Performance profile");
        Check(TdpReading.AllyXProfileTarget(1, PowerLineStatus.Online)==30,"Turbo plugged in");
        Check(TdpReading.AllyXProfileTarget(1, PowerLineStatus.Offline)==25,"Turbo battery");
        Check(TdpReading.AllyXProfileTarget(1, PowerLineStatus.Unknown)==null,"no invented charger state");
        Check(TdpReading.Resolve(17,null)==new TdpReading(17,TdpSource.Configured),"missing readback uses configured target");
        Check(TdpReading.Resolve(17,24)==new TdpReading(24,TdpSource.HardwareVerified),"verified readback wins over configured target");
        Check(TdpReading.Resolve(-1,null)==TdpReading.Unavailable && TdpReading.Resolve(0,0)==TdpReading.Unavailable,
            "no fabricated TDP when both sources are unavailable");
        Check(TdpReading.Resolve(null, -12)==TdpReading.Unavailable,
            "negative value is not accepted as TDP");
        Check((snapshot with {ApuWatts=float.NaN}).Format(HudMetric.ApuPower)=="\u2014","invalid power omitted");
        Check((snapshot with {ApuWatts=null}).Format(HudMetric.ApuPower)=="\u2014","no fallback to TDP or battery rate");
        Check((snapshot with {TdpWatts=-1}).Format(HudMetric.ConfiguredTdp)=="\u2014","unconfigured TDP omitted");
        Check(default(HudSample).Format(HudMetric.BatteryFlow)=="\u2014","no battery value unavailable");
        Check(snapshot.Format(HudMetric.Fan)=="2250","CPU fan formatting");
        row.Configure("Profile,Cpu,Charge,Invalid,Charge");
        Check(row.LayoutKey=="Profile,Cpu,Charge" && !row.WantsApu,"persistent order and disabled APU sampling");
        Check(!row.Publish(snapshot with {ApuWatts=20}),"hidden changes do not redraw");
        Check(HudReadings.Parse(row.LayoutKey).SequenceEqual(new[]{HudMetric.Profile,HudMetric.Cpu,HudMetric.Charge}),
            "preference roundtrip");
        Check(HudReadings.Parse("Cpu,Gpu,Fan,Profile,Charge,BatteryFlow").Length==5,"field count bounded");
        row.Configure("BAD_NAME");
        Check(row.WantsApu && row.AccessibleName!.Contains("Configured TDP limit"),"invalid config recovers safe defaults");
    }
}
