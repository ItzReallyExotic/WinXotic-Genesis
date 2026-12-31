using Microsoft.Win32;
using NAudio.CoreAudioApi;
using System.Diagnostics;
using System.Text.Json;
using System.IO.Compression;
using System.Security.Cryptography;
using System.Net.Http;

namespace GHelper;

internal static class GuidedAudio
{
    const string Key=@"Software\WinXotic\MixerSetup";
    const string Once=@"Software\Microsoft\Windows\CurrentVersion\RunOnce";
    const string Resume="WinXoticAudioVerify";
    const string Lock=@"Local\WinXotic.GuidedAudio";
    const string Cable="VB-Audio Virtual Cable";

    internal static void Remember(bool enabled,bool vod=false)
    {
        using var key=Registry.CurrentUser.CreateSubKey(Key);
        key.SetValue("Labels",enabled?(vod?2:1):0);
        if(enabled)key.SetValue("Feature",vod?2:1);
    }

    // Install and logon share a read-after-write check. Never start a vendor
    // process from maintenance. Respect an explicit restore of original names.
    static int checking;
    static void Report(string message)
    {
        try{
            using var key=Registry.CurrentUser.CreateSubKey(Key);
            key.SetValue("LastVerification",DateTime.UtcNow.ToString("O")+" "+message);
        }catch(Exception ex){Trace.WriteLine(ex.Message);}
    }
    internal static bool VerifyInstalled(bool install)
    {
        using var guard=new Mutex(true,Lock,out var first);
        if(!first)return false;
        using var key=Registry.CurrentUser.CreateSubKey(Key);
        if(key.GetValue("Labels") is 0 || key.GetValue("Plan")!=null)return true;
        var scan=new Inventory();
        if(!scan.Mix && key.GetValue("Labels")==null)return install;
        if(!scan.Live || scan.Running || scan.Problem)return false;
        bool vod=key.GetValue("Labels") is 2 || scan.Potato;
        if(vod && !scan.Tracks)return false;
        if(!MixerSystemEndpoint.AllAvailableNamed(vod) && !Apply(vod))return false;
        if(key.GetValue("Labels")==null)Remember(true,vod);
        Report("Verified playback labels");
        return true;
    }
    internal static void MaintainLabels()
    {
        if(Interlocked.Exchange(ref checking,1)!=0)return;
        _=Task.Run(async ()=>{
            try{
                foreach(int delay in new[]{2000,5000,15000,30000,60000})
                {
                    await Task.Delay(delay);
                    try{if(VerifyInstalled(false))return;}
                    catch(Exception ex){Report(ex.Message);}
                }
                using var key=Registry.CurrentUser.OpenSubKey(Key);
                if(key?.GetValue("Labels") is 1 or 2)
                    Report("Could not verify playback names. Check Mixer audio setup.");
            }finally{Interlocked.Exchange(ref checking,0);}
        });
    }

    static bool Apply(bool vod)=>MixerSystemEndpoint.RenameAll(true) && MixerSystemEndpoint.AllAvailableNamed(vod);

    sealed class Inventory
    {
        internal string Boot="";
        internal bool Mix,Potato,HasCable,Problem,Running;
        internal int Failed,Devices,Input,Output;
        readonly HashSet<int> ports=new();
        internal bool Live=>ports.Contains(0)&&ports.Contains(6);
        internal bool Tracks=>ports.Contains(7)&&ports.Contains(4)&&ports.Contains(5);
        internal bool Pair=>Input==1&&Output==1;

        internal Inventory()
        {
            dynamic locator=Activator.CreateInstance(Type.GetTypeFromProgID("WbemScripting.SWbemLocator",true)!)!;
            dynamic service=locator.ConnectServer(".",@"root\cimv2");
            // SWbemObject's dynamic property dispatch may fail on the next scan.
            // Read through the property collection on each new instance.
            foreach(dynamic os in service.ExecQuery("SELECT LastBootUpTime FROM Win32_OperatingSystem"))
                Boot=(string?)os.Properties_.Item("LastBootUpTime").Value??"";
            if(string.IsNullOrWhiteSpace(Boot))throw new InvalidOperationException("Windows did not return its last startup time. Check Windows Management Instrumentation and retry.");
            foreach(dynamic item in service.ExecQuery("SELECT * FROM Win32_PnPEntity WHERE PNPClass='MEDIA' AND Present=TRUE"))
            {
                string name=(string?)item.Properties_.Item("Name").Value??"";
                bool cable=name.Contains(Cable,StringComparison.OrdinalIgnoreCase);
                if(!cable && !name.Contains("Voicemeeter",StringComparison.OrdinalIgnoreCase))continue;
                if(cable){HasCable=true;Devices++;}else Mix=true;
                object? code=item.Properties_.Item("ConfigManagerErrorCode").Value;
                if(code==null || Convert.ToInt32(code)!=0)Failed++;
            }
            foreach(string process in new[]{"VBCABLE_Setup_x64","VBCABLE_Setup","voicemeeterprosetup","Voicemeeter8Setup","voicemeetersetup"})
                foreach(var p in Process.GetProcessesByName(process))using(p)Running=true;

            foreach(var view in new[]{RegistryView.Registry32,RegistryView.Registry64})
            {
                using var machine=RegistryKey.OpenBaseKey(RegistryHive.LocalMachine,view);
                using var uninstall=machine.OpenSubKey(@"SOFTWARE\Microsoft\Windows\CurrentVersion\Uninstall");
                foreach(string name in uninstall?.GetSubKeyNames()??[])
                {
                    Mix|=name.StartsWith("VB:Voicemeeter",StringComparison.OrdinalIgnoreCase);
                    HasCable|=name.StartsWith("VB:VBCABLE ",StringComparison.OrdinalIgnoreCase);
                }
            }
            foreach(var root in new[]{Environment.SpecialFolder.ProgramFilesX86,Environment.SpecialFolder.ProgramFiles})
            {
                string dir=Path.Combine(Environment.GetFolderPath(root),"VB","Voicemeeter");
                Potato|=File.Exists(Path.Combine(dir,"voicemeeter8.exe"))||File.Exists(Path.Combine(dir,"voicemeeter8x64.exe"));
                Mix|=Potato||File.Exists(Path.Combine(dir,"voicemeeterpro.exe"));
            }
            using var system=new MMDeviceEnumerator();
            foreach(var d in system.EnumerateAudioEndPoints(DataFlow.All,DeviceState.Active|DeviceState.Disabled|DeviceState.Unplugged))
            using(d)
            {
                string adapter=d.DeviceFriendlyName;
                Mix|=adapter.Contains("Voicemeeter",StringComparison.OrdinalIgnoreCase);
                bool cable=adapter.Contains(Cable,StringComparison.OrdinalIgnoreCase);
                HasCable|=cable;
                if(d.State!=DeviceState.Active)continue;
                if(cable)
                {
                    if(d.DataFlow==DataFlow.Render && AudioPlan.ChatPort(d.FriendlyName,true))Input++;
                    if(d.DataFlow==DataFlow.Capture && AudioPlan.ChatPort(d.FriendlyName,false))Output++;
                }
                if(d.DataFlow!=DataFlow.Render)continue;
                int index=MixerSystemEndpoint.Identify(adapter,d.FriendlyName);
                if(index>=0 && !ports.Add(index))Problem=true;
            }
            Potato|=ports.Contains(7);
            Problem|=AudioPlan.Conflict(Failed,Devices,Input,Output);
        }

        internal AudioStep Next(AudioPlan plan,bool busy)=>plan.Next(Boot,busy||Running,Problem,Mix,Live,Potato,
            Tracks,HasCable,Pair,Live&&!Problem&&MixerSystemEndpoint.AllAvailableNamed(plan.Vod));
    }

    static void Save(AudioPlan? plan)
    {
        using var key=Registry.CurrentUser.CreateSubKey(Key);
        using var once=Registry.CurrentUser.CreateSubKey(Once);
        if(plan==null){key.DeleteValue("Plan",false);once.DeleteValue(Resume,false);return;}
        string command="\""+Environment.ProcessPath+"\" --mixer-resume";
        if(command.Length>259)throw new IOException("Path too long for resume");
        key.SetValue("Feature",plan.Vod?2:1);
        key.SetValue("Plan",JsonSerializer.Serialize(plan));
        once.SetValue(Resume,command);
    }

    static async Task<string> Prepare(AudioStep step)
    {
        var (archive,exe,hash)=step switch {
            AudioStep.Cable=>("VBCABLE_Driver_Pack46.zip","VBCABLE_Setup_x64.exe","BC44E8974191A5A2427D6C979E2DAB08DBB09925F3F435DFA2F0BA3E45B6EB90"),
            AudioStep.Potato=>("Voicemeeter8Setup_v3134.zip","Voicemeeter8Setup.exe","8384A02D8D91AC53A3DCAEE9A1B508E43EEA8BE31247EA8F53BE86A59F081B19"),
            _=>throw new InvalidOperationException()
        };
        using var http=new HttpClient{MaxResponseContentBufferSize=150_000_000};
        using Stream file=step==AudioStep.Potato
            ? new MemoryStream(await http.GetByteArrayAsync("https://download.vb-audio.com/Download_CABLE/"+archive))
            : File.OpenRead(Path.Combine(AppContext.BaseDirectory,"AudioSetup",archive));
        if(Convert.ToHexString(await SHA256.HashDataAsync(file))!=hash)throw new InvalidDataException();
        file.Position=0;
        string folder=Directory.CreateTempSubdirectory("WinXotic-Audio-").FullName;
        ZipFile.ExtractToDirectory(file,folder);
        return Path.Combine(folder,exe);
    }

    internal static void Show(Form? owner,Func<bool> busy,string arg)
    {
        try{Run(owner,busy,arg);}
        catch(Exception ex){MessageBox.Show(owner,"Cannot open audio setup. Check your account permissions.\n"+ex.Message);}
    }

    static void Run(Form? owner,Func<bool> busy,string arg)
    {
        using var guard=new Mutex(true,Lock,out var first);
        if(!first){MessageBox.Show(owner,"Return to the open Mixer setup window.");return;}
        using var key=Registry.CurrentUser.CreateSubKey(Key);
        var saved=key.GetValue("Plan") as string;
        if(saved==null && arg=="--mixer-resume")return;
        AudioPlan plan=saved==null?new(arg=="--mixer-vod" || (arg=="--mixer-audio-setup" && (key.GetValue("Feature")??key.GetValue("Labels")) is 2))
            :JsonSerializer.Deserialize<AudioPlan>(saved)!;
        using var form=new Form{Text="WinXotic  /  Mixer setup",ClientSize=new(600,415),
            Font=new("Segoe UI",10),StartPosition=FormStartPosition.CenterScreen,AutoScaleMode=AutoScaleMode.Font,
            FormBorderStyle=FormBorderStyle.FixedDialog,MaximizeBox=false};
        var vod=new CheckBox{Text="Separate VOD tracks for recordings  ·  New setups use Potato",
            Bounds=new(20,14,560,35),Checked=plan.Vod,Enabled=saved==null};
        var status=new Label{Bounds=new(20,57,560,143)};
        var note=new Label{Bounds=new(20,208,560,95),Text="In the vendor window click Install only ONCE, wait and close it. If asked to restart, save your work and restart manually. Setup resumes at sign-in.\nVB-Audio donationware  ·  Contributions welcome at www.voicemeeter.com and www.vb-cable.com."};
        var next=new Button{Bounds=new(20,307,560,44)};
        var check=new Button{Bounds=new(20,360,270,42),Text="Check devices again"};
        var close=new Button{Bounds=new(310,360,270,42),Text="Close"};
        form.Controls.AddRange([vod,status,note,next,check,close]);
        bool working=false;
        AudioStep step=AudioStep.Busy;
        Inventory? scan=null;
        bool Busy()
        {
            if(busy())return true;
            if(!EventWaitHandle.TryOpenExisting(@"Local\WinXoticMixer.DedicatedOutputs",out var signal))return false;
            signal.Dispose();
            return true;
        }
        void Refresh()
        {
            next.Enabled=false;
            step=AudioStep.Busy;
            try
            {
                scan=new Inventory();
                plan=plan with {Vod=vod.Checked};
                step=scan.Next(plan,Busy());
                if(saved!=null && plan.Boot==scan.Boot)Save(plan);
                string verification="";
                if(saved!=null && plan.Boot!=scan.Boot)
                {
                    if(step==plan.Pending)verification="Previous step not verified. Check the vendor result before retrying. ";
                    Save(null);
                    saved=null;
                    vod.Enabled=true;
                    plan=new(plan.Vod);
                }
                bool opted=key.GetValue("Labels") is not 0;
                if(opted && scan.Live && (!plan.Vod || scan.Tracks) && step is (AudioStep.Cable or AudioStep.Labels or AudioStep.Ready))
                {
                    if(MixerSystemEndpoint.AllAvailableNamed(plan.Vod) || Apply(plan.Vod))
                    {
                        Remember(true,plan.Vod);
                        if(step==AudioStep.Labels)step=AudioStep.Ready;
                    }
                    else verification="Names not verified. Check custom or duplicate ports. ";
                }
                (next.Text,string detail)=step switch {
                    AudioStep.Busy=>("Waiting","Close any vendor installer and pause mixer routing and mic processing before continuing."),
                    AudioStep.Restart=>("Restart pending","Restart Windows manually. We will check the devices at sign-in. Do not run setup again."),
                    AudioStep.Inspect=>("Open Device Manager","Incomplete or conflicting devices. Check Sound, video and game controllers. Keep the working cable. For Code 10, restart and ask VB-Audio support to identify failed copies. Do not reinstall over them."),
                    AudioStep.Migrate=>("Open Installed apps","Save your settings. Remove only Voicemeeter Banana with its vendor uninstaller, keep VB-CABLE and restart. We will check before offering Potato."),
                    AudioStep.Potato=>("Download and open Potato","Potato provides the live mix and separate VOD tracks. No separate Banana installation is needed."),
                    AudioStep.Cable=>("Open included VB-CABLE setup","Voice chat needs one VB-CABLE pair. If the previous installer requested a restart, restart first."),
                    AudioStep.Labels=>("Apply and maintain WinXotic names","Rename supported virtual playback ports and check them after startup and device changes. Physical outputs and microphones are left alone."),
                    _=>("Keep WinXotic names and finish","Verified live audio, voice chat"+(plan.Vod?" and VOD 1–3":"")+". WinXotic names are active. Check your physical defaults in Assignments.")
                };
                status.Text=$"Live mix {(scan.Live?"OK":"missing")}   ·   VOD {(scan.Tracks?"OK":plan.Vod?"missing":"optional")}   ·   Chat {(scan.Pair?"OK":"missing")}\nVB-CABLE devices: {scan.Devices}   ·   Failed VB-Audio devices: {scan.Failed}\n\n"+verification+detail;
                next.Enabled=step is not (AudioStep.Busy or AudioStep.Restart);
            }
            catch(Exception ex){status.Text="Cannot verify Windows devices or save progress. No installer will open. Check permissions and retry.\n"+ex.Message;}
        }
        form.FormClosing+=(_,e)=>{if(working && e.CloseReason==CloseReason.UserClosing)e.Cancel=true;};
        close.Click+=(_,_)=>form.Close();
        check.Click+=(_,_)=>Refresh();
        vod.CheckedChanged+=(_,_)=>Refresh();
        next.Click+=async (_,_)=>{
            if(working)return;
            var expected=step;
            Refresh();
            if(!next.Enabled || step!=expected || scan==null)return;
            working=true;
            next.Enabled=check.Enabled=vod.Enabled=close.Enabled=false;
            try
            {
                if(step==AudioStep.Inspect)
                {
                    Process.Start(new ProcessStartInfo(Path.Combine(Environment.SystemDirectory,"devmgmt.msc")){UseShellExecute=true})?.Dispose();
                    return;
                }
                if(step is AudioStep.Ready or AudioStep.Labels)
                {
                    if(step==AudioStep.Labels && !Apply(plan.Vod))
                    {MessageBox.Show(form,"Windows could not verify every name. Check custom names, disabled or duplicate playback ports.");return;}
                    Remember(true,plan.Vod);
                    if(step==AudioStep.Ready){working=false;form.Close();}
                    return;
                }
                if(MessageBox.Show(form,next.Text+"?\n\nApprove only the expected vendor prompt. Click Install once, then wait. Verification will resume at sign-in. Windows will not restart automatically.",
                    "Confirm audio setup",MessageBoxButtons.YesNo,MessageBoxIcon.Information,MessageBoxDefaultButton.Button2)!=DialogResult.Yes)return;
                bool migrate=step==AudioStep.Migrate;
                status.Text="Checking the package. Please wait…";
                string path=migrate?"ms-settings:appsfeatures":await Prepare(step);
                scan=new Inventory();
                if(scan.Next(plan,Busy())!=step)return;
                var previous=plan;
                plan=new(plan.Vod,scan.Boot,step);
                Save(plan);
                saved="pending";
                Process? process;
                try{
                    process=Process.Start(migrate?new ProcessStartInfo(path){UseShellExecute=true}:
                        new ProcessStartInfo(path){WorkingDirectory=Path.GetDirectoryName(path)!,UseShellExecute=true,Verb="runas"});
                }catch{
                    plan=previous;
                    saved=plan.Boot==""?null:"pending";
                    Save(saved==null?null:plan);
                    throw;
                }
                using(process)
                {
                    if(migrate || process==null)return;
                    status.Text="Install once in the VB-Audio window. Wait for it to finish and close it.";
                    await process.WaitForExitAsync();
                    if(process.ExitCode==0 && step==AudioStep.Potato)
                    {
                        plan=plan with {Batch=true};
                        Save(plan);
                    }
                }
            }
            catch(Exception ex){MessageBox.Show(form,"Could not complete the action. Check approval, internet and the verified package.\n"+ex.Message);}
            finally{
                working=false;
                if(form.Visible){check.Enabled=close.Enabled=true;vod.Enabled=saved==null;Refresh();}
            }
        };
        Refresh();
        form.ShowDialog(owner);
    }
}
