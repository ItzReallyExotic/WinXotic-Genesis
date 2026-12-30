using System.Diagnostics;
using System.Management;
using System.Runtime.InteropServices;
using Nefarius.Drivers.HidHide;
using Nefarius.ViGEm.Client;
using Nefarius.ViGEm.Client.Targets;

namespace GHelper.Library;

// The tray owns the virtual devices. A separate process owns only the temporary
// filter settings and rolls them back on pipe closure, timeout or process exit.
internal static class PadBridge
{
    internal static volatile bool Menu;
    // The single ejected player is pointer-only. Keep modal gamepad dialogs
    // protected without looking up WinForms controls on the input thread.
    private static nint cinema;
    internal static void RegisterCinema(nint window) => Interlocked.Exchange(ref cinema,window);
    internal static void UnregisterCinema(nint window) => Interlocked.CompareExchange(ref cinema,0,window);
    internal static volatile string Status = "Direct controller input";
    internal static volatile string LastForwarding = "No game input verified yet";
    internal const string Setting="verified_pad_bridge";
    private static CancellationTokenSource? stop;
    private static Task? running;
    [DllImport("user32.dll")] private static extern IntPtr GetForegroundWindow();
    [DllImport("user32.dll")] private static extern bool IsWindowVisible(IntPtr window);
    [DllImport("user32.dll")] private static extern bool IsIconic(IntPtr window);
    [DllImport("user32.dll")] private static extern uint GetWindowThreadProcessId(IntPtr window, out uint pid);
    [DllImport("xinput1_4.dll",EntryPoint="#108")] private static extern uint Capabilities(uint reserved,uint index,uint flags,[Out]byte[] data);
    [DllImport("xinput1_4.dll")] private static extern uint XInputSetState(uint slot,ref uint motors);

    private static string? Model(int index)
    {
        byte[] data = new byte[48];
        if (Capabilities(1,(uint)index,0,data) != 0) return null;
        return $"VID_{BitConverter.ToUInt16(data,20):X4}&PID_{BitConverter.ToUInt16(data,22):X4}";
    }
    private static string?[] Slots()=>[Model(0),Model(1),Model(2),Model(3)];

    // The installed Nefarius packages use Microsoft catalog signatures, not
    // embedded EXE certificates. Require signed PnP packages and running drivers.
    private static bool DriversReady()
    {
        using var query=new ManagementObjectSearcher("SELECT DeviceName,IsSigned FROM Win32_PnPSignedDriver WHERE DriverProviderName='Nefarius Software Solutions e.U.'");
        using var packages=query.Get();
        var required=new HashSet<string>(StringComparer.OrdinalIgnoreCase){"Nefarius HidHide Device","Nefarius Virtual Gamepad Emulation Bus"};
        foreach(ManagementObject package in packages)
        using(package)
            if(package["IsSigned"] is true && package["DeviceName"] is string name)required.Remove(name);
        if(required.Count!=0)return false;
        using var serviceQuery=new ManagementObjectSearcher("SELECT Name FROM Win32_SystemDriver WHERE State='Running' AND (Name='HidHide' OR Name='ViGEmBus')");
        using var services=serviceQuery.Get();
        return services.Count==2;
    }
    private static bool Available(HidHideControlService filter,string app)=>filter.IsOperational &&
        PadTopology.MayLease(filter.IsActive,filter.IsAppListInverted,filter.BlockedInstanceIds.Any(),
            filter.ApplicationPaths.Any(path=>path.EndsWith(Path.GetFileName(app),StringComparison.OrdinalIgnoreCase)));

    internal static string? SetupProblem()
    {
        try
        {
            if(AppConfig.Is(AppConfig.AntiCheatMode))return "Controller isolation is unavailable in compatibility mode.";
            if(!DriversReady())return "Signed HidHide and ViGEmBus drivers must be installed and running.";
            if(!Available(new HidHideControlService(),Environment.ProcessPath!))
                return "HidHide unavailable or already configured · Kept direct input.";
            return null;
        }
        catch(Exception){return "Cannot verify controller drivers or settings · Kept direct input.";}
    }
    private static string[] Interfaces(string model)
    {
        // Never filter a composite parent, keyboard, mouse, or virtual Xbox pad.
        if (model.Length!=17 || !System.Text.RegularExpressions.Regex.IsMatch(model,@"^VID_[0-9A-F]{4}&PID_[0-9A-F]{4}$") ||
            model==PadTopology.Mirror) throw new InvalidOperationException("Ambiguous controller model");
        using var query = new ManagementObjectSearcher("SELECT PNPDeviceID FROM Win32_PnPEntity WHERE Present=TRUE AND PNPClass='HIDClass'");
        using var devices = query.Get();
        var list = new List<string>();
        foreach (ManagementObject device in devices)
        using (device)
        {
            string id = ((string?)device["PNPDeviceID"] ?? "").ToUpperInvariant();
            if (id.StartsWith(@"HID\"+model+"&") && id.Contains(@"&IG_00\")) list.Add(id);
            if (model=="VID_0B05&PID_1B4C" && id.StartsWith(@"USB\"+model+@"&MI_05\")) list.Add(id);
        }
        if (list.Count(x=>x.StartsWith(@"HID\")) != 1) throw new InvalidOperationException("No unique XInput device");
        return list.ToArray();
    }
    internal static void Guard()
    {
        if (!Console.IsInputRedirected || !Console.IsOutputRedirected) return;
        using var control = new StreamReader(Console.OpenStandardInput());
        string? request = control.ReadLine();
        if (request == null) return;
        var models=request.Split(',');
        if (models.Length is <1 or >2 || models.Distinct().Count()!=models.Length) return;
        string[] ids;
        try{ids=models.SelectMany(Interfaces).ToArray();}
        catch(InvalidOperationException){Console.WriteLine("unsupported");Console.Out.Flush();return;}
        var filter = new HidHideControlService();
        var app = Environment.ProcessPath!;
        if (!Available(filter,app))return;
        Console.WriteLine("prepared");
        Console.Out.Flush();
        var activate=control.ReadLineAsync();
        if(!activate.Wait(5000) || activate.Result!="activate" || !Available(filter,app))return;
        try
        {
            filter.AddApplicationPath(app,true);
            foreach (var id in ids) filter.AddBlockedInstanceId(id);
            filter.IsActive=true;
            Console.WriteLine("ready");
            Console.Out.Flush();
            while (true)
            {
                var ping=control.ReadLineAsync();
                if (!ping.Wait(5000) || ping.Result!="alive" || !filter.IsActive || filter.IsAppListInverted) break;
            }
        }
        finally
        {
            for (int attempt=0;attempt<8;attempt++)
            {
                try
                {
                    // Keep independently added devices and their filter active.
                    if(!filter.BlockedInstanceIds.Except(ids,StringComparer.OrdinalIgnoreCase).Any())
                        filter.IsActive=false;
                    foreach(var id in ids)
                        if(filter.BlockedInstanceIds.Contains(id,StringComparer.OrdinalIgnoreCase)) filter.RemoveBlockedInstanceId(id);
                    filter.RemoveApplicationPath(app);
                    break;
                }
                catch { Thread.Sleep(200); }
            }
        }
    }
    internal static void Start()
    {
        if (running is { IsCompleted:false } && stop?.IsCancellationRequested!=true) return;
        var prior=running;
        var priorStop=stop;
        stop=new();
        var token=stop.Token;
        running=Task.Factory.StartNew(()=>{
            try{prior?.Wait();}catch(AggregateException){}
            priorStop?.Dispose();
            if(!token.IsCancellationRequested)Run(token);
        },CancellationToken.None,TaskCreationOptions.LongRunning,TaskScheduler.Default);
    }
    internal static void Stop()
    {
        stop?.Cancel();
        try { running?.Wait(1200); } catch { }
    }
    internal static void Disable()=>stop?.Cancel();
    private sealed class Link(int index,IXbox360Controller output)
    {
        private readonly PadGate gate = new();
        private LibraryGamepad.State sent;
        private bool initialized;
        private bool submitted;
        private long waitingSince;
        internal void Rumble(byte large,byte small)
        {
            uint motors = (uint)(large*257) | ((uint)small*257<<16);
            XInputSetState((uint)index,ref motors);
        }
        internal void Update(bool menu)
        {
            var state=menu?default(LibraryGamepad.State):
                LibraryGamepad.Live(index) ?? throw new IOException("Controller disconnected");
            var next=gate.Route(state,menu);
            if(menu)
            {
                submitted=false;
                waitingSince=0;
            }
            else if(gate.WaitingForNeutral && !submitted)
            {
                if(waitingSince==0)waitingSince=Environment.TickCount64;
                else if(waitingSince>0 && Environment.TickCount64-waitingSince>=2000)
                {
                    waitingSince=-1;
                    LastForwarding=$"Pad {index+1} · Release buttons, triggers and sticks";
                    Logger.WriteLine("Controller bridge waiting for neutral · Pad "+(index+1));
                }
            }
            else if(!submitted && waitingSince!=long.MinValue)
            {
                waitingSince=long.MinValue;
                LastForwarding=$"Pad {index+1} · Neutral reached, waiting for game input";
                Logger.WriteLine("Controller bridge neutral reached · Pad "+(index+1));
            }
            if (initialized && next.Packet==sent.Packet && next.Buttons==sent.Buttons && next.LeftTrigger==sent.LeftTrigger &&
                next.RightTrigger==sent.RightTrigger && next.LeftX==sent.LeftX && next.LeftY==sent.LeftY &&
                next.RightX==sent.RightX && next.RightY==sent.RightY) return;
            output.ButtonState=next.Buttons;
            output.LeftTrigger=next.LeftTrigger;
            output.RightTrigger=next.RightTrigger;
            output.LeftThumbX=next.LeftX;
            output.LeftThumbY=next.LeftY;
            output.RightThumbX=next.RightX;
            output.RightThumbY=next.RightY;
            output.SubmitReport();
            if(!submitted && !menu && !PadGate.Neutral(next))
            {
                submitted=true;
                LastForwarding=$"Pad {index+1} · Input sent to virtual pad at {DateTime.Now:T}";
                Logger.WriteLine("Controller bridge submitted active report · Pad "+(index+1));
            }
            initialized=true;
            sent=next;
        }
    }

    private static void Run(CancellationToken token)
    {
        int delay=500;
        try
        {
            if(!DriversReady()){Status="Direct input · Check signed controller drivers";return;}
            while(!token.IsCancellationRequested)
            {
                if(AppConfig.Is(AppConfig.AntiCheatMode))
                {
                    Status="Direct input · Compatibility mode";
                    token.WaitHandle.WaitOne(1500);continue;
                }
                var physical=Slots();
                if(!PadTopology.Supported(physical))
                {
                    Status=physical.All(s=>s==null)?"Direct input · Waiting for Gamepad mode":"Direct input · Unsupported controller set";
                    token.WaitHandle.WaitOne(1000);continue;
                }
                if(token.WaitHandle.WaitOne(350))break;
                if(!Slots().SequenceEqual(physical))continue;
                try
                {
                    if(!Available(new HidHideControlService(),Environment.ProcessPath!))
                    {
                        Status="Direct input · HidHide already in use";return;
                    }
                    if(!Route(token,physical))
                    {
                        Status="Direct input · No unique controller interface";
                        for(int n=0;n<30 && !token.WaitHandle.WaitOne(1000) && Slots().SequenceEqual(physical);n++){}
                    }
                    delay=500;
                }
                catch(OperationCanceledException)when(token.IsCancellationRequested){break;}
                catch(Exception ex)
                {
                    Status="Direct input · Retrying controller connection";
                    Logger.WriteLine("Controller routing: "+ex.GetType().Name+" "+ex.Message);
                    token.WaitHandle.WaitOne(delay);
                    delay=Math.Min(30000,delay*2);
                }
            }
        }
        catch(Exception e)
        {
            Status="Direct input · bridge unavailable";
            Logger.WriteLine("Controller bridge stopped · "+e.GetType().Name+" "+e.Message);
        }
        finally{if(token.IsCancellationRequested)Status="Direct controller input";}
    }

    private static bool Route(CancellationToken token,string?[] physical)
    {
            var pads = new List<IXbox360Controller>();
            var links = new List<Link>();
            var sources=physical.Select((model,index)=>(index,model)).Where(p=>p.model!=null).ToArray();
            using var client = new ViGEmClient();
            using var guard = new Process { StartInfo = new ProcessStartInfo(Environment.ProcessPath!,"--pad-lease"){
                UseShellExecute=false, CreateNoWindow=true, RedirectStandardInput=true, RedirectStandardOutput=true,
                WorkingDirectory=AppContext.BaseDirectory }};
            if (!guard.Start()) throw new IOException("Cannot start controller guard");
            try
            {
                guard.StandardInput.WriteLine(string.Join(",",sources.Select(p=>p.model)));
                var prepared=guard.StandardOutput.ReadLineAsync();
                if(!prepared.Wait(7000,token))throw new IOException("Controller scan timed out");
                if(prepared.Result=="unsupported")return false;
                if(prepared.Result!="prepared")throw new IOException("Filter unavailable or already configured");
                if(!Slots().SequenceEqual(physical) || AppConfig.Is(AppConfig.AntiCheatMode))return true;
                foreach(var source in sources)
                {
                    var pad=client.CreateXbox360Controller();
                    pad.AutoSubmitReport=false;
                    pad.Connect();
                    pads.Add(pad);
                    var link=new Link(source.index,pad);
                    links.Add(link);
                    pad.FeedbackReceived+=(_,e)=>link.Rumble(e.LargeMotor,e.SmallMotor);
                    link.Update(true);
                }
                // Do not hide a physical device until every replacement has a slot.
                for(int i=0;!PadTopology.Intact(physical,Slots());i++)
                {
                    if(i>=20)throw new IOException("Virtual slots unavailable");
                    if(token.WaitHandle.WaitOne(50))return true;
                }
                token.ThrowIfCancellationRequested();
                guard.StandardInput.WriteLine("activate");
                var ready=guard.StandardOutput.ReadLineAsync();
                if (!ready.Wait(7000,token) || ready.Result!="ready") throw new IOException("Filter unavailable or already configured");
                Status="Virtual controller routing · "+links.Count;
                LastForwarding="Waiting for first neutral release";
                long nextCheck=0;
                while (!token.IsCancellationRequested)
                {
                    if (Environment.TickCount64>=nextCheck)
                    {
                        if (guard.HasExited || AppConfig.Is(AppConfig.AntiCheatMode) ||
                            !PadTopology.Intact(physical,Slots())) break;
                        guard.StandardInput.WriteLine("alive");
                        nextCheck=Environment.TickCount64+500;
                    }
                    var window = GetForegroundWindow();
                    GetWindowThreadProcessId(window,out uint owner);
                    // Windows may keep the hidden Hub foreground after a short-lived launch.
                    bool capture = PadTopology.Capturing(Menu,owner==Environment.ProcessId,
                        IsWindowVisible(window),IsIconic(window),window==Volatile.Read(ref cinema));
                    foreach (var link in links) link.Update(capture);
                    token.WaitHandle.WaitOne(4);
                }
                return true;
            }
            finally
            {
                foreach (var link in links) try { link.Update(true); } catch { }
                foreach (var link in links) try { link.Rumble(0,0); } catch { }
                try { guard.StandardInput.Close(); guard.WaitForExit(2500); } catch { }
                foreach (var pad in pads) try { pad.Disconnect(); } catch { }
                Status="Direct controller input";
            }
    }
}
