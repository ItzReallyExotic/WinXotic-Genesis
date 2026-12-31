using System.Runtime.InteropServices.WindowsRuntime;
using Windows.Graphics.Imaging;
using GHelper;

namespace GHelper { internal static class LosslessScalingHotkey {internal record struct Chord(Keys Key);} }
// The probe uses only the executable classifier, never the live profile.
namespace GHelper { internal class MixerProfileStore { internal static readonly MixerProfileStore User=new(); internal long Stamp(string key)=>0; } }
namespace GHelper.UI { internal static class CosmicTypography { internal static Font Command => SystemFonts.DefaultFont; } }
namespace GHelper { internal static class Logger { internal static void WriteLine(string line) => Console.WriteLine(line); } }

internal static class Program
{
    private sealed class PatternWindow : Form
    {
        internal int Step=-1;
        protected override bool ShowWithoutActivation => true;
        protected override CreateParams CreateParams
        {
            get
            {
                var p = base.CreateParams;
                p.ExStyle |= 0x08000000 | 0x80; // WS_EX_NOACTIVATE | WS_EX_TOOLWINDOW
                return p;
            }
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            e.Graphics.Clear(Color.FromArgb(15, 38, 108));
            e.Graphics.FillRectangle(Brushes.Gold, 60, 30, 80, 50);
            if(Step>=0)e.Graphics.FillRectangle(Step==0?Brushes.Magenta:Brushes.White,Step,88,15,15);
        }
    }

    private static void CapturePattern()
    {
        Application.SetHighDpiMode(HighDpiMode.DpiUnaware);
        using var form = new PatternWindow { ShowInTaskbar=false, FormBorderStyle=FormBorderStyle.None,
            StartPosition=FormStartPosition.Manual, Location=new(4,4), ClientSize=new(200,110) };
        var root = Directory.CreateTempSubdirectory("WinXotic-WindowPng-");
        try
        {
            form.Show();
            form.Refresh();
            if (form.ContainsFocus) throw new Exception("Test window unexpectedly focused");
            nint source = form.Handle;
            bool Valid() => !form.IsDisposed && form.IsHandleCreated && form.Visible;
            var job = Task.Run(() => GameScreenshot.SaveAsync(source, Valid, root.FullName));
            long deadline = Environment.TickCount64 + 12000;
            while (!job.IsCompleted && Environment.TickCount64 < deadline)
            {
                form.Invalidate();
                Application.DoEvents();
                Thread.Sleep(16);
            }
            if (!job.IsCompleted) throw new TimeoutException("Synthetic window capture");
            var path = job.GetAwaiter().GetResult();
            if (form.ContainsFocus) throw new Exception("Test window stole focus");
            form.Hide();
            using var image = new Bitmap(path);
            var center = image.GetPixel(image.Width/2, image.Height/2);
            var corner = image.GetPixel(20,20);
            Console.WriteLine($"PNG {image.Width} x {image.Height}, center {center}, corner {corner}");
            if (image.Width!=200 || image.Height!=110 || image.RawFormat.Guid!=System.Drawing.Imaging.ImageFormat.Png.Guid ||
                center.R<235 || center.G<185 || center.B>30 || corner.R>40 || corner.G>70 || corner.B<80)
                throw new Exception("Synthetic pattern mismatch");
            Console.WriteLine("PASS no-activate WGC source, dimensions, center, corner and PNG");
        }
        finally { root.Delete(true); }
    }

    [STAThread]
    private static void Main(string[] args)
    {
        if(args is ["--state-fixture"]){
            using var fixture=new PatternWindow {StartPosition=FormStartPosition.Manual,Location=new(-15000,-15000),
                FormBorderStyle=FormBorderStyle.None,ClientSize=new(240,130)};
            fixture.Show();
            Console.WriteLine(fixture.Handle.ToInt64());
            Console.Out.Flush();
            var stop=Task.Run(Console.ReadLine);
            long until=Environment.TickCount64+20000;
            while(!stop.IsCompleted && Environment.TickCount64<until){Application.DoEvents();Thread.Sleep(10);}
            return;
        }
        var sample=new LosslessScalingTarget(10,100,123,"Sample.exe");
        var other=sample with {Window=11,Pid=101};
        LosslessScalingTarget? Inspect(nint hwnd)=>hwnd==10?sample:hwnd==11?other:null;
        if(GameScreenshot.SelectAtPress(11,false,sample,Inspect)!=other ||
            GameScreenshot.SelectAtPress(10,false,other,Inspect)!=sample ||
            GameScreenshot.SelectAtPress(12,false,sample,Inspect)!=null ||
            GameScreenshot.SelectAtPress(0,true,sample,Inspect)!=null ||
            GameScreenshot.SelectAtPress(13,true,sample,Inspect)!=sample)
            throw new Exception("Screenshot switched or used an unrelated target");
        Console.WriteLine("PASS foreground game wins over stale preview, other app and null refused");
        var minimized=GameWindowDiscovery.Choose([(sample,true)]);
        if(GameWindowDiscovery.Choose([]).Game!=null ||
            minimized.Game!=sample || minimized.Label!="Sample · Minimized" ||
            GameWindowDiscovery.Choose([(sample,true),(sample with {Pid=101},false)]).Game!=null ||
            GameWindowDiscovery.Choose([(sample,false)]).Game!=sample ||
            GameWindowDiscovery.Choose([(sample,false),(sample with {Pid=101},false)]).Game!=null)
            throw new Exception("Ambiguous or minimized source");
        Console.WriteLine("PASS no game, minimized, one game and multiple games");
        if(args is ["--preview-window"]){
            Application.SetHighDpiMode(HighDpiMode.DpiUnaware);
            using var pattern=new PatternWindow{ShowInTaskbar=false,FormBorderStyle=FormBorderStyle.None,
                StartPosition=FormStartPosition.Manual,Location=new(4,4),ClientSize=new(200,110)};
            PreviewProbe.ChangingWindow(pattern,step=>pattern.Step=step);
            return;
        }
        if(args is ["--window-state"]){PreviewProbe.WindowState();return;}
        if(args is ["--preview-probe",var id] && int.TryParse(id,out int previewPid) && previewPid>0){
            PreviewProbe.Measure(previewPid);
            return;
        }
        if(args is ["--probe",var value] && int.TryParse(value,out int pid)){
            var detected=GameWindowDiscovery.Find(target=>target.Pid==pid &&
                GameCaptureRouting.Recognized(target.Executable,false,false,File.Exists));
            Console.WriteLine($"Read-only detection: {detected.Label} preview={detected.Game?.IsPreviewCurrent==true} capture={detected.Game?.IsCurrent==true}");
            return;
        }
        if (args is ["--window"]) CapturePattern();
        else if(args.Length==0)CheckFrames().GetAwaiter().GetResult();
        else throw new ArgumentException("Unknown probe or invalid process ID");
    }

    private static async Task CheckFrames()
    {
        byte[] sample=[0,10,230,255,180,50,70,255];
        if(!GamePreviewFrames.ChangedContent(sample,[]) ||
           GamePreviewFrames.ChangedContent(sample,sample) ||
           GamePreviewFrames.ChangedContent([0,10,230,0,180,50,70,127],sample) ||
           GamePreviewFrames.ChangedContent([16,16,16,0,16,16,16,255],sample) ||
           GamePreviewFrames.ChangedContent([0,0,0,255,1,1,2,255],sample) ||
           !GamePreviewFrames.ChangedContent([0,10,230,255,180,51,70,255],sample))
            throw new Exception("Stale preview filter");
        Console.WriteLine("PASS fresh RGB, duplicate, alpha-only, uniform and near-black preview filters");
        var root = Directory.CreateTempSubdirectory("WinXotic-Png-");
        try
        {
            string folder = root.FullName;
            async Task Reject<T>(Task<string> attempt, string name) where T : Exception
            {
                try { await attempt; throw new Exception("Accepted " + name); }
                catch (T)
                {
                    if (Directory.EnumerateFiles(folder).Any()) throw new Exception("Leaked file after " + name);
                    Console.WriteLine("PASS " + name);
                }
            }
            // No live HWND or desktop frame is read. Invalid candidates must fail before initialization.
            await Reject<InvalidOperationException>(GameScreenshot.SaveAsync(0, () => true, folder), "missing source");
            await Reject<InvalidOperationException>(GameScreenshot.SaveAsync(1, () => false, folder), "invalid route");
            using var frame = new SoftwareBitmap(BitmapPixelFormat.Bgra8, 320, 180, BitmapAlphaMode.Ignore);
            byte[] pixels = new byte[320*180*4];
            for (int i=0; i<pixels.Length; i+=4)
            {
                pixels[i]=73; pixels[i+1]=142; pixels[i+2]=19; pixels[i+3]=255;
            }
            frame.CopyFromBuffer(pixels.AsBuffer());
            await Reject<OperationCanceledException>(GameScreenshot.SaveFrameAsync(frame, () => true, folder,
                new CancellationToken(true)), "cancellation");
            bool sawPending=false;
            bool LoseRoute()
            {
                sawPending = Directory.EnumerateFiles(folder,"*.partial").Any();
                return !sawPending;
            }
            await Reject<InvalidOperationException>(GameScreenshot.SaveFrameAsync(frame, LoseRoute, folder,
                default), "lost route before atomic rename");
            if (!sawPending) throw new Exception("Final source check missing");
            string path = await GameScreenshot.SaveFrameAsync(frame, () => true, folder, default);
            using var image = new Bitmap(path);
            if (image.Width!=320 || image.Height!=180 || image.GetPixel(160,90)!=Color.FromArgb(255,19,142,73) ||
                image.RawFormat.Guid!=System.Drawing.Imaging.ImageFormat.Png.Guid)
                throw new Exception("PNG round trip failed");
            Console.WriteLine("PASS decoded PNG pixel, size and format");
            string second=await GameScreenshot.SaveFrameAsync(frame, () => true, folder, default);
            if (second==path || Directory.EnumerateFiles(folder).Count()!=2 || !File.Exists(second))
                throw new Exception("Existing file overwritten or partial leaked");
            Console.WriteLine("PASS independent names, no partial files");
        }
        finally { root.Delete(true); }
    }
}
