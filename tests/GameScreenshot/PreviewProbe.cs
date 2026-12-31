using GHelper;
using System.Diagnostics;
using System.Drawing.Imaging;
using System.Runtime.InteropServices;
using System.Security.Cryptography;

internal static class PreviewProbe
{
    [DllImport("user32.dll")] private static extern bool ShowWindowAsync(nint hwnd,int mode);
    [DllImport("user32.dll")] private static extern bool IsIconic(nint hwnd);

    internal static void WindowState()
    {
        using var fixture=Process.Start(new ProcessStartInfo(Environment.ProcessPath!,"--state-fixture"){
            RedirectStandardInput=true,RedirectStandardOutput=true,UseShellExecute=false,CreateNoWindow=true})!;
        var hwnd=(nint)long.Parse(fixture.StandardOutput.ReadLine()!);
        var match=GameWindowDiscovery.Find(t=>t.Pid==fixture.Id && t.Window==hwnd);
        if(match.Game is not {} target || !target.IsCurrent || !target.IsPreviewCurrent)
            throw new Exception("Background fixture not discoverable");
        try{
            if((target with {Started=target.Started+1}).IsPreviewCurrent ||
               (target with {Pid=target.Pid+1}).IsPreviewCurrent ||
               (target with {Executable=target.Executable+".old"}).IsPreviewCurrent)
                throw new Exception("Stale identity accepted");
            Console.WriteLine("PASS background discovery and identity guards");
            // Only the synthetic child is minimized or restored. Never alter the live target.
            ShowWindowAsync(hwnd,7); // SW_SHOWMINNOACTIVE
            if(!SpinWait.SpinUntil(()=>IsIconic(hwnd),2000))throw new Exception("Fixture failed to minimize");
            var minimized=GameWindowDiscovery.Find(t=>t.Pid==fixture.Id && t.Window==hwnd);
            if(minimized.Game!=target || !minimized.Label.Contains("Minimized") || !target.IsPreviewCurrent || target.IsCurrent)
                throw new Exception("Incorrect minimized preview or screenshot eligibility");
            ShowWindowAsync(hwnd,4); // SW_SHOWNOACTIVATE
            if(!SpinWait.SpinUntil(()=>target.IsCurrent,2000) || !target.IsPreviewCurrent)
                throw new Exception("Restore failed");
            Console.WriteLine("PASS minimized source preview only, restore re-enables capture");
        }finally{
            fixture.StandardInput.Close();
            if(!fixture.WaitForExit(3000))throw new TimeoutException("Synthetic child did not close");
        }
        if(target.IsCurrent || target.IsPreviewCurrent)throw new Exception("Closed source accepted");
        Console.WriteLine("PASS closed source no longer eligible");
    }

    internal static void ChangingWindow(Form form,Action<int> draw)
    {
        form.Show();
        form.Refresh();
        nint hwnd=form.Handle;
        int valid=1;
        bool Valid()=>Volatile.Read(ref valid)!=0;
        using var preview=new GamePreviewFrames(hwnd,Valid);
        void RoundTrip(Bitmap frame){
            var folder=Directory.CreateTempSubdirectory("WinXotic-PreviewTest-");
            try{
                string path=GameScreenshot.SavePreview(frame,Valid,folder.FullName);
                using var decoded=new Bitmap(path);
                if(decoded.Size!=frame.Size || decoded.RawFormat.Guid!=ImageFormat.Png.Guid)
                    throw new Exception("Incorrect preview PNG dimensions or format");
                for(int y=0;y<frame.Height;y++)
                    for(int x=0;x<frame.Width;x++)
                        if(decoded.GetPixel(x,y)!=frame.GetPixel(x,y))throw new Exception("Preview PNG differed from source");
                bool pending=false;
                bool Lose(){
                    pending=Directory.EnumerateFiles(folder.FullName,"*.partial").Any();
                    return !pending;
                }
                try{
                    GameScreenshot.SavePreview(frame,Lose,folder.FullName);
                    throw new Exception("Published revoked screenshot");
                }catch(InvalidOperationException) when(pending){}
                if(Directory.GetFiles(folder.FullName).Length!=1 || !File.Exists(path))
                    throw new Exception("Invalid screenshot cleanup");
                Console.WriteLine("PASS saved preview PNG matched all pixels and route loss discarded partial");
            }finally{folder.Delete(true);}
        }
        void Pump(){
            Application.DoEvents();
            if(form.ContainsFocus)throw new Exception("Synthetic preview took focus");
            Thread.Sleep(20);
        }
        void Motion(string phase){
            var distinct=new HashSet<string>();
            var time=Stopwatch.StartNew();
            while(distinct.Count<4 && time.ElapsedMilliseconds<8000){
                draw(25+(int)(time.ElapsedMilliseconds/16)%140);
                form.Refresh();
                Pump();
                using var image=preview.TakeFrame();
                if(image==null)continue;
                if(image.Size!=new Size(200,110))throw new Exception("Wrong source dimensions");
                if(image.GetPixel(100,55).R<230 || image.GetPixel(20,20).B<80)
                    throw new Exception($"Unexpected transition or missing test pattern during {phase}");
                if(phase=="moving" && distinct.Count==0)RoundTrip(image);
                distinct.Add(Fingerprint(image));
            }
            if(distinct.Count<4)throw new Exception($"Insufficient distinct frames {phase}: {distinct.Count}");
            Console.WriteLine($"PASS {phase} {distinct.Count} distinct synthetic frames, no transition frames");
        }
        Motion("moving");
        // Drain in-flight frames until we see the static marker. Force repaints
        // of identical content and then let the worker sit through a pool retry.
        draw(0);
        long deadline=Environment.TickCount64+5000;
        while(true){
            if(Environment.TickCount64>=deadline)throw new Exception("Static marker not received");
            form.Refresh();
            Pump();
            using var bitmap=preview.TakeFrame();
            if(bitmap!=null && bitmap.GetPixel(7,94) is {R:>220,G:<40,B:>220})break;
        }
        var quiet=Stopwatch.StartNew();
        while(quiet.ElapsedMilliseconds<4400){
            if(quiet.ElapsedMilliseconds<500)form.Refresh();
            Pump();
            using var unexpected=preview.TakeFrame();
            if(unexpected!=null)throw new Exception("Duplicate frame during static phase");
        }
        Console.WriteLine("PASS zero new frames in 4.4 seconds of unchanged pixels");
        ShowWindowAsync(hwnd,7);
        Pump();
        if(!IsIconic(hwnd))throw new Exception("Synthetic minimize failed");
        var minimized=Stopwatch.StartNew();
        int changed=0;
        while(minimized.ElapsedMilliseconds<700){
            Pump();
            using var image=preview.TakeFrame();
            if(image!=null)changed++;
        }
        if(changed!=0)throw new Exception("Changed pixels from static minimized fixture");
        Console.WriteLine("PASS zero spurious minimized frames");
        ShowWindowAsync(hwnd,4);
        Pump();
        if(IsIconic(hwnd))throw new Exception("Synthetic restore failed");
        Motion("restored");
        Volatile.Write(ref valid,0);
        preview.Dispose();
        if(preview.TakeFrame()!=null)throw new Exception("Pending frame leaked after disposal");
        form.Hide();
        Console.WriteLine("PASS synthetic source disposal");
    }

    internal static void Measure(int pid)
    {
        var candidate=GameWindowDiscovery.Find(t=>t.Pid==pid &&
            GameCaptureRouting.Recognized(t.Executable,false,false,File.Exists));
        if(candidate.Game is not {} target || !target.IsPreviewCurrent)
            throw new InvalidOperationException("No unique recognized game for requested PID");
        bool Valid()=>target.Pid==pid && target.IsPreviewCurrent;
        using var preview=new GamePreviewFrames(target.Window,Valid);
        int frames=0;
        var distinct=new HashSet<string>();
        var elapsed=Stopwatch.StartNew();
        while(elapsed.ElapsedMilliseconds<5000 && Valid()){
            using var bitmap=preview.TakeFrame();
            if(bitmap!=null && Valid()){
                frames++;
                distinct.Add(Fingerprint(bitmap));
            }
            Thread.Sleep(30);
        }
        Console.WriteLine($"Preview probe pid={pid} elapsedMs={elapsed.ElapsedMilliseconds} frames={frames} distinct={distinct.Count} current={Valid()} minimized={IsIconic(target.Window)}");
    }

    private static unsafe string Fingerprint(Bitmap bitmap)
    {
        var bits=bitmap.LockBits(new Rectangle(Point.Empty,bitmap.Size),ImageLockMode.ReadOnly,PixelFormat.Format32bppRgb);
        try{
            using var hash=IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
            for(int row=0;row<bitmap.Height;row++)
                hash.AppendData(new ReadOnlySpan<byte>((byte*)bits.Scan0+row*bits.Stride,bitmap.Width*4));
            return Convert.ToHexString(hash.GetHashAndReset());
        }finally{bitmap.UnlockBits(bits);}
    }
}
