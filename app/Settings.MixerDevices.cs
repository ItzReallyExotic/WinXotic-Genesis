using NAudio.CoreAudioApi;
using GHelper.UI;
using System.Runtime.InteropServices;
using System.Diagnostics;

namespace GHelper;

public partial class SettingsForm
{
    private static bool HasMixerRuntime()
    {
        try
        {
            foreach(var name in new[]{"vcruntime140.dll","vcruntime140_1.dll","msvcp140.dll"})
            {
                var info=FileVersionInfo.GetVersionInfo(Path.Combine(Environment.SystemDirectory,name));
                if(new Version(info.FileMajorPart,info.FileMinorPart,info.FileBuildPart)<new Version(14,52,37029))return false;
            }
            return true;
        }
        catch(Exception){return false;}
    }
    internal static bool RunAudioSetupWizard(string[] args)
    {
        bool setup=args is ["--mixer-audio-setup"];
        // No prompts or installer processes for tray startup, maintenance or watchdogs.
        if(!setup && args.Length!=0)return false;
        if(!HasMixerRuntime() && MessageBox.Show(
            "Microsoft Visual C++ x64 14.52.37029 or newer is required for native audio processing. Open the included Microsoft installer, then relaunch WinXotic?",
            "WinXotic · Audio prerequisite",MessageBoxButtons.YesNo,MessageBoxIcon.Warning)==DialogResult.Yes)
        {
            try
            {
                var path=Path.Combine(AppContext.BaseDirectory,"AudioSetup","vc_redist.x64.exe");
                using var file=File.OpenRead(path);
                if(Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(file))!="9C02C9ED120F671B900E6B9471D890E3B2414117A7E53F4AE2E855466FA2B7C9")
                    throw new InvalidDataException();
                using var process=Process.Start(new ProcessStartInfo(path,"/install /norestart"){
                    UseShellExecute=true,Verb="runas",WorkingDirectory=Path.GetDirectoryName(path)!});
            }
            catch(Exception){MessageBox.Show("The verified runtime installer could not start. Check administrator approval or reinstall from the complete package.","WinXotic");}
            return true;
        }
        if(!setup)return false;
        Application.EnableVisualStyles();
        StartDefaultsBackup();
        MixDesk.ShowAudioSetup(null,()=>false);
        return true;
    }

    // Windows PolicyConfig is optional. Keep the native Sound panels as fallback.
    [ComImport, Guid("F8679F50-850A-41CF-9C72-430F290290C8"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    private interface IEndpointPolicy
    {
        void Reserved0(); void Reserved1(); void Reserved2(); void Reserved3(); void Reserved4();
        void Reserved5(); void Reserved6(); void Reserved7(); void Reserved8(); void Reserved9();
        [PreserveSig] int SetDefaultEndpoint([MarshalAs(UnmanagedType.LPWStr)] string id,Role role);
    }
    private static string CurrentDevice(MMDeviceEnumerator system,DataFlow flow,Role role,bool label=false)
    {
        using var d=system.GetDefaultAudioEndpoint(flow,role);
        return label?d.FriendlyName:d.ID;
    }
    private static string RoleKey(DataFlow flow,Role role)=>flow+"."+role;
    private static readonly Lazy<string> AudioOwner=new(()=>{
        using var process=Process.GetCurrentProcess();
        return process.Id+"-"+process.StartTime.ToUniversalTime().Ticks;
    });
    private static bool GuardRunning;
    private static bool OwnerGone(string owner)
    {
        var parts=owner.Split('-');
        if(parts.Length!=2 || !int.TryParse(parts[0],out int pid) || !long.TryParse(parts[1],out long stamp))return false;
        try
        {
            using var process=Process.GetProcessById(pid);
            return process.HasExited || process.StartTime.ToUniversalTime().Ticks!=stamp;
        }
        catch(ArgumentException){return true;}
        catch(Exception){return false;}
    }
    private static void WatchDefaults()
    {
        if(GuardRunning)return;
        var path=Environment.ProcessPath??throw new InvalidOperationException();
        using var watcher=Process.Start(new ProcessStartInfo(path){
            UseShellExecute=false,CreateNoWindow=true,WindowStyle=ProcessWindowStyle.Hidden,
            ArgumentList={"--watch-mixer-defaults",AudioOwner.Value}
        })??throw new InvalidOperationException();
        GuardRunning=true;
    }
    internal static bool RunMixerDefaultsGuard(string[] args)
    {
        if(args is not ["--watch-mixer-defaults",var owner])return false;
        try
        {
            var parts=owner.Split('-');
            if(parts.Length!=2 || !int.TryParse(parts[0],out int pid) || !long.TryParse(parts[1],out long stamp))return true;
            using var process=Process.GetProcessById(pid);
            if(pid==Environment.ProcessId || process.StartTime.ToUniversalTime().Ticks!=stamp ||
               !string.Equals(process.MainModule?.FileName,Environment.ProcessPath,StringComparison.OrdinalIgnoreCase))return true;
            process.WaitForExit();
            RestoreDefaults(false,token=>token==owner);
        }
        catch(Exception){ /* Retry orphaned changes on the next normal launch. */ }
        return true;
    }
    private static int RestoreDefaults(bool manual,Func<string,bool> eligible)
    {
        return MixerDefaultsBackup.Edit((backup,flush)=>{
            using var system=new MMDeviceEnumerator();
            var roles=(from flow in new[]{DataFlow.Render,DataFlow.Capture}
                from role in new[]{Role.Console,Role.Multimedia,Role.Communications}
                select (flow,role)).ToDictionary(p=>RoleKey(p.flow,p.role));
            string Read(string key)=>CurrentDevice(system,roles[key].flow,roles[key].role);
            bool Replace(string key,string before,string target)
            {
                var (flow,role)=roles[key];
                using var endpoint=system.GetDevice(target);
                if(endpoint.DataFlow!=flow || endpoint.State!=DeviceState.Active)return false;
                var policy=(IEndpointPolicy)Activator.CreateInstance(Type.GetTypeFromCLSID(
                    new Guid("870AF99C-171D-4F9E-AF0D-E63DF40C2BC9"),true)!)!;
                try{return Read(key)==before && policy.SetDefaultEndpoint(target,role)>=0;}
                finally{Marshal.ReleaseComObject(policy);}
            }
            if(manual && backup.Original.Count==0)throw new InvalidOperationException();
            return backup.Restore(manual,eligible,Read,Replace);
        });
    }
    private static void StartDefaultsBackup()
    {
        try
        {
            RestoreDefaults(false,OwnerGone);
            MixerDefaultsBackup.Edit((backup,_)=>{
                using var system=new MMDeviceEnumerator();
                foreach(var flow in new[]{DataFlow.Render,DataFlow.Capture})
                foreach(var role in new[]{Role.Console,Role.Multimedia,Role.Communications})
                    try{backup.Capture(RoleKey(flow,role),CurrentDevice(system,flow,role));}
                    catch(Exception){ /* Retry when the device returns. */ }
                return true;
            });
        }
        catch(Exception){Logger.WriteLine("Windows audio backup unavailable");}
    }
    private static void EndDefaultsBackup()
    {
        try{RestoreDefaults(false,token=>token==AudioOwner.Value);}
        catch(Exception){Logger.WriteLine("Windows audio restore pending");}
    }
    private static void SetWindowsDevice(DataFlow flow,bool chat,string id,string? pairedComms=null)
    {
        MixerDefaultsBackup.Edit((backup,flush)=>{
            WriteDevice(flow,chat,id,pairedComms,backup,flush);
            return true;
        });
    }
    private static void WriteDevice(DataFlow flow,bool chat,string id,string? pairedComms,
        MixerDefaultsBackup backup,Action flush)
    {
        using var system=new MMDeviceEnumerator();
        Role[] roles=pairedComms!=null?[Role.Console,Role.Multimedia,Role.Communications]:
            chat?[Role.Communications]:[Role.Console,Role.Multimedia];
        string Target(Role role)=>role==Role.Communications?pairedComms??id:id;
        foreach(var endpoint in roles.Select(Target).Distinct())
        {
            using var target=system.GetDevice(endpoint);
            if(target.DataFlow!=flow || target.State!=DeviceState.Active)throw new InvalidOperationException();
        }
        var old=roles.ToDictionary(r=>r,r=>CurrentDevice(system,flow,r));
        if(roles.All(r=>old[r]==Target(r)))return;
        var policy=(IEndpointPolicy)Activator.CreateInstance(Type.GetTypeFromCLSID(new Guid("870AF99C-171D-4F9E-AF0D-E63DF40C2BC9"),true)!)!;
        var previous=new Dictionary<string,MixerDefaultsBackup.Change>(backup.Pending);
        var attempted=new HashSet<Role>();
        try
        {
            foreach(var role in roles)backup.Stage(RoleKey(flow,role),old[role],Target(role),AudioOwner.Value);
            flush(); // Persist ownership before the first Windows policy write.
            if(backup.Automatic)WatchDefaults();
            foreach(var role in roles)
                if(old[role]!=Target(role))
                {
                    bool write=MixerDefaultsBackup.NeedsWrite(old[role],CurrentDevice(system,flow,role),Target(role));
                    if(!write && !attempted.Any(r=>Target(r)==Target(role)))continue;
                    attempted.Add(role);
                    if(!write)continue;
                    Marshal.ThrowExceptionForHR(policy.SetDefaultEndpoint(Target(role),role));
                }
            if(roles.Any(r=>CurrentDevice(system,flow,r)!=Target(r)))throw new InvalidOperationException();
        }
        catch
        {
            foreach(var role in roles)
            {
                var key=RoleKey(flow,role);
                try
                {
                    if(attempted.Contains(role) && CurrentDevice(system,flow,role)==Target(role))
                    {
                        if(policy.SetDefaultEndpoint(old[role],role)<0 || CurrentDevice(system,flow,role)!=old[role])continue;
                    }
                    if(previous.TryGetValue(key,out var original))backup.Pending[key]=original;
                    else backup.Pending.Remove(key);
                }catch(Exception){ /* Keep the pending record if Windows disappeared. */ }
            }
            flush();
            throw;
        }
        finally{Marshal.ReleaseComObject(policy);}
    }

    // Monitoring is an explicit, temporary action. Never restore it from a profile.
    private MicStream? micMonitor;
    private System.Windows.Forms.Timer? monitorWatch;
    private void StopMicMonitor()
    {
        monitorWatch?.Dispose();monitorWatch=null;
        micMonitor?.Dispose();micMonitor=null;
    }
    private string ToggleMicMonitor()
    {
        if(micMonitor!=null){StopMicMonitor();return "Microphone monitoring off";}
        string Destination(MMDeviceEnumerator devices)
        {
            if(systemListener!=null)return systemListener;
            if(feeds?.HasPersonal==true && broadcast is {} active &&
               (active.UseB?active.ListenerB:active.ListenerA) is string selected)return selected;
            return CurrentDevice(devices,DataFlow.Render,Role.Multimedia);
        }
        try
        {
            using var system=new MMDeviceEnumerator();
            using var output=system.GetDevice(Destination(system));
            var label=output.FriendlyName;
            if(!CreatorFeeds.CanMonitorMic(output))
                return "Connect headphones and select them under Listening to monitor your mic.";
            if(filterInput==null)return "Select a microphone first.";
            using var input=system.GetDevice(filterInput);
            if(input.FriendlyName.Contains("VB-Audio",StringComparison.OrdinalIgnoreCase))return "Select a physical mic to prevent feedback.";
            var outputId=output.ID;
            var inputId=input.ID;
            micMonitor=new MicStream();
            micMonitor.Cleaner.Heavy=HeavyFilter();
            micMonitor.Start(input,output);
            monitorWatch=new(){Interval=450};
            monitorWatch.Tick+=(_,_)=>{
                try
                {
                    using var devices=new MMDeviceEnumerator();
                    if(micMonitor?.Failed!=false || Destination(devices)!=outputId ||
                       (filterInput??CurrentDevice(devices,DataFlow.Capture,Role.Multimedia))!=inputId)StopMicMonitor();
                }
                catch(Exception){StopMicMonitor();}
            };
            monitorWatch.Start();
            return "Monitoring mic on "+label;
        }
        catch(Exception){StopMicMonitor();return "Could not open headphone monitoring.";}
    }

    private sealed partial class MixDesk
    {
        internal required Action<string?> ChooseMic;
        internal required Func<string?> SelectedMic;
        internal required Func<bool> MicBusy;
        private readonly string[] endpoints=["Select…","Select…","Select…","Select…"];
        private long nextCheck;
        private readonly bool[] deviceOk=new bool[4];
        private string health="Checking Windows defaults…";
        private static bool IsBus(string value,string bus)=>CreatorFeeds.IsPort(value,bus);
        private bool checking;
        private async void ReadDefaults()
        {
            UpdateDefaultsWatch();
            if(checking)return;
            checking=true;
            nextCheck=Environment.TickCount64+2500;
            try
            {
                var result=await MixerWorker.Run(ReadDeviceStatus);
                if(IsDisposed || Disposing || (health==result.health && endpoints.SequenceEqual(result.endpoints)))return;
                result.endpoints.CopyTo(endpoints,0);
                result.deviceOk.CopyTo(deviceOk,0);
                health=result.health;
                Redraw();
            }
            catch(Exception){if(!IsDisposed)Notice("Cannot read Windows devices.");}
            finally{checking=false;}
        }
        private static (string[] endpoints,bool[] deviceOk,string health) ReadDeviceStatus()
        {
                string[] endpoints=new string[4];
                bool[] deviceOk=new bool[4];
                using var system=new MMDeviceEnumerator();
                for(int i=0;i<4;i++)
                {
                    string value;
                    try{value=CurrentDevice(system,i<2?DataFlow.Capture:DataFlow.Render,i%2==0?Role.Multimedia:Role.Communications,true);}
                    catch(Exception){value="Unavailable";}
                    deviceOk[i]=value!="Unavailable" && (i<2?!value.Contains("VB-Audio",StringComparison.OrdinalIgnoreCase):
                        !IsBus(value,CreatorFeeds.LiveDevice)&&!IsBus(value,CreatorFeeds.VodDevice)&&!IsBus(value,CreatorFeeds.ChatDevice));
                    endpoints[i]=value;
                }
                bool live=false,vod=false,cable=false,banana=false;
                foreach(var device in system.EnumerateAudioEndPoints(DataFlow.Render,DeviceState.Active))
                using(device)
                {
                    live|=IsBus(device.FriendlyName,CreatorFeeds.LiveDevice);
                    vod|=IsBus(device.FriendlyName,CreatorFeeds.VodDevice);
                    banana|=IsBus(device.FriendlyName,CreatorFeeds.BananaVod);
                    cable|=IsBus(device.FriendlyName,CreatorFeeds.ChatDevice);
                }
                for(int n=2;n<4;n++)deviceOk[n]&=!IsBus(endpoints[n],CreatorFeeds.Vod2Device)&&!IsBus(endpoints[n],CreatorFeeds.Vod3Device);
                string health=Array.IndexOf(endpoints,"Unavailable")>=0?"A Windows default is unavailable. Choose an active device.":
                    !deviceOk[2] || !deviceOk[3]?"Use speakers or headphones for playback. Keep broadcast outputs separate.":
                    !deviceOk[0] || !deviceOk[1]?"Virtual recording default · Check for feedback before sending mic audio.":
                    !live || !(vod||banana)?"Windows defaults OK · Open Audio setup for missing outputs":
                    "Windows defaults OK · AUX and "+(vod?"VAIO3":"VAIO")+" detected"+(cable?" · Chat cable detected":" · Chat needs VB-CABLE");
                return (endpoints,deviceOk,health);
        }
        private void AudioSetup()
        {
            ShowAudioSetup(FindForm(),()=>OutputOn()||MicBusy()||SystemOn());
            nextCheck=0;Rescan();
        }
        internal static void ShowAudioSetup(Form? owner,Func<bool> busy)
        {
            using var window=new RForm {Text="WinXotic • Audio setup",ClientSize=new Size(570,500),BackColor=Face,StartPosition=owner==null?FormStartPosition.CenterScreen:FormStartPosition.CenterParent};
            var status=new Label {Bounds=new Rectangle(22,14,526,105),ForeColor=Ink,Font=new Font("Segoe UI",10)};
            var note=new Label {Bounds=new Rectangle(22,288,526,151),ForeColor=Dim,Font=new Font("Segoe UI",10),
                Text="Included • Banana and VB-CABLE. Apply labels after restart. Browser and Music share the Apps line when available.\nStreamers and editors • VOD tracks require the separate Potato download from VB-Audio. Choose Potato instead of Banana.\n\nBanana and VB-CABLE are donationware. Contributions welcome at www.voicemeeter.com and www.vb-cable.com. Restart Windows after driver changes, then reopen Audio setup to check devices and apply labels."};
            Button Command(string text,int x,int y,int width)
            {
                var button=new Button {Text=text,Bounds=new Rectangle(x,y,width,43),BackColor=Edge,ForeColor=Ink,FlatStyle=FlatStyle.Flat};
                window.Controls.Add(button);
                return button;
            }
            var mix=Command("Install Voicemeeter Banana",22,130,257);
            var cable=Command("Install VB-CABLE",289,130,257);
            var potato=Command("Download VOD tracks ↗",22,182,257);
            var aliases=Command("Apply WinXotic labels",289,182,257);
            var refresh=Command("Check devices",22,234,524);
            var close=Command(owner==null?"Finish":"Back to mixer",22,445,524);
            bool partialMix=false,partialCable=false,cablePlayback=false;
            window.Controls.AddRange([status,note]);
            close.Click+=(_,_)=>window.Close();
            void Check()
            {
                mix.Enabled=cable.Enabled=aliases.Enabled=potato.Enabled=false;
                try
                {
                    using var system=new MMDeviceEnumerator();
                    var names=new List<string>();
                    bool receive=false,hasMix=false,hasCable=false;
                    foreach(var d in system.EnumerateAudioEndPoints(DataFlow.All,DeviceState.Active|DeviceState.Disabled))
                    using(d){
                        hasMix|=d.DeviceFriendlyName.Contains("Voicemeeter",StringComparison.OrdinalIgnoreCase);
                        hasCable|=d.DeviceFriendlyName.Equals("VB-Audio Virtual Cable",StringComparison.OrdinalIgnoreCase);
                        if(d.State!=DeviceState.Active)continue;
                        if(d.DataFlow==DataFlow.Render)names.Add(d.FriendlyName);
                        else if(d.DataFlow==DataFlow.Capture && IsBus(d.FriendlyName,"CABLE Output"))receive=true;
                    }
                    foreach(var view in new[]{Microsoft.Win32.RegistryView.Registry32,Microsoft.Win32.RegistryView.Registry64})
                    {
                        using var machine=Microsoft.Win32.RegistryKey.OpenBaseKey(Microsoft.Win32.RegistryHive.LocalMachine,view);
                        using var uninstall=machine.OpenSubKey(@"SOFTWARE\Microsoft\Windows\CurrentVersion\Uninstall");
                        foreach(var key in uninstall?.GetSubKeyNames()??Array.Empty<string>())
                        {
                            hasMix|=key.StartsWith("VB:Voicemeeter ",StringComparison.OrdinalIgnoreCase);
                            hasCable|=key.StartsWith("VB:VBCABLE ",StringComparison.OrdinalIgnoreCase);
                        }
                    }
                    bool Has(string name)=>names.Any(n=>IsBus(n,name));
                    string Display(string name)=>names.FirstOrDefault(n=>IsBus(n,name))?.Split(" (VB-Audio")[0]??name;
                    bool aux=Has(CreatorFeeds.LiveDevice),third=Has(CreatorFeeds.VodDevice),first=Has(CreatorFeeds.BananaVod);
                    bool send=cablePlayback=Has(CreatorFeeds.ChatDevice);
                    bool idle=!busy();
                    if(EventWaitHandle.TryOpenExisting(@"Local\WinXoticMixer.DedicatedOutputs",out var engine))
                    {engine.Dispose();idle=false;}
                    bool complete=aux&&first;
                    hasMix|=aux || first || third || Has(CreatorFeeds.Vod2Device) || Has(CreatorFeeds.Vod3Device) ||
                        File.Exists(Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFilesX86),"VB","Voicemeeter","voicemeeter8.exe"));
                    partialMix=!complete && hasMix;
                    partialCable=!(send&&receive) && (hasCable||send||receive);
                    mix.Text=complete?"Voicemeeter detected":partialMix?"Check Voicemeeter devices":"Install Voicemeeter Banana";
                    cable.Text=send&&receive?"VB-CABLE detected":partialCable?"Check VB-CABLE devices":"Install VB-CABLE";
                    mix.Enabled=idle&&!complete;
                    cable.Enabled=idle&&!(send&&receive);
                    potato.Enabled=!third || !Has(CreatorFeeds.Vod2Device) || !Has(CreatorFeeds.Vod3Device);
                    bool allPorts=first&&third&&aux&&Enumerable.Range(1,5).All(i=>Has("Voicemeeter In "+i));
                    bool named=complete && MixerSystemEndpoint.AllAvailableNamed();
                    aliases.Text=named?"WinXotic labels active":"Apply WinXotic labels";
                    aliases.Enabled=idle&&complete&&!named;
                    status.Text="Audience   ·   "+(aux?Display(CreatorFeeds.LiveDevice):"Missing AUX")+
                        "\nVOD   ·   "+(third?Display(CreatorFeeds.VodDevice):"Optional download for streamers and editors")+
                        "\nVoice chat   ·   "+(send&&receive?"CABLE Output":"Missing VB-CABLE pair")+
                        "\n"+(!idle?"Pause routing and stop mic processing in both mixers before installing.":partialMix||partialCable?"Check disabled devices, then restart or repair with the original vendor installer.":allPorts?"Full playback set detected. Check your defaults in Assignments.":complete?"Apply labels for available ports. Some app lines require Potato.":"Install Banana or download Potato, then install VB-CABLE.");
                }
                catch(Exception){status.Text="Unable to read Windows audio devices.";}
            }
            refresh.Click+=(_,_)=>Check();
            potato.Click+=(_,_)=>{
                Check();
                if(!potato.Enabled)return;
                try{
                    using var browser=Process.Start(new ProcessStartInfo("https://download.vb-audio.com/Download_CABLE/Voicemeeter8Setup_v3134.zip"){UseShellExecute=true});
                    status.Text="Download requested. If replacing Banana, uninstall it and reboot first. Extract the ZIP, run Potato setup, restart and apply labels.";
                }catch(Exception){status.Text="Open https://vb-audio.com/Voicemeeter/potato.htm in your browser.";}
            };
            aliases.Click+=(_,_)=>{
                Check();
                if(!aliases.Enabled)return;
                if(MixerSystemEndpoint.RenameAll(true))Check();
                else status.Text="Windows could not verify the available labels. Check for custom or duplicate names.";
            };
            void Install(bool chat)
            {
                Check();
                var button=chat?cable:mix;
                if(!button.Enabled)return;
                try
                {
                    if(chat?partialCable:partialMix)
                    {
                        using var panel=Process.Start(new ProcessStartInfo(Path.Combine(Environment.SystemDirectory,"control.exe"),
                            chat?"mmsys.cpl,,"+(cablePlayback?"1":"0"):"mmsys.cpl,,0"){UseShellExecute=true});
                        return;
                    }
                    string archive=chat?"VBCABLE_Driver_Pack46.zip":"VoicemeeterSetup_v2134.zip";
                    string hash=chat?"BC44E8974191A5A2427D6C979E2DAB08DBB09925F3F435DFA2F0BA3E45B6EB90":"AE31D7A9B3CF49E6AE6D5D745D216653A91B1C0DEE022274436205BF180FDC24";
                    using var file=System.IO.File.OpenRead(System.IO.Path.Combine(AppContext.BaseDirectory,"AudioSetup",archive));
                    if(Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(file))!=hash)throw new InvalidOperationException();
                    file.Position=0;
                    string folder=System.IO.Path.Combine(System.IO.Path.GetTempPath(),"WinXotic-Audio-"+Guid.NewGuid().ToString("N"));
                    System.IO.Compression.ZipFile.ExtractToDirectory(file,folder);
                    string installer=System.IO.Path.Combine(folder,chat?"VBCABLE_Setup_x64.exe":"voicemeeterprosetup.exe");
                    using var launch=Process.Start(new ProcessStartInfo(installer){UseShellExecute=true,WorkingDirectory=folder,Verb="runas"});
                    button.Enabled=false;
                    status.Text="Finish setup in the VB-Audio window. Restart Windows manually, then check devices.";
                }
                catch(System.ComponentModel.Win32Exception){status.Text="Windows did not start the driver installer. Check administrator approval.";}
                catch(Exception){status.Text="Audio package missing or verification failed. Reinstall from the complete WinXotic setup.";}
            }
            mix.Click+=(_,_)=>Install(false);
            cable.Click+=(_,_)=>Install(true);
            Check();
            window.ShowDialog(owner);
        }
        private void OpenSystemAudio(int page=-1)
        {
            var owner=FindForm();
            bool restore=owner?.TopMost==true;
            void Restore(object? sender,EventArgs e)
            {
                if(owner==null || owner.IsDisposed)return;
                owner.Activated-=Restore;
                owner.TopMost=true;
            }
            try
            {
                if(restore){owner!.TopMost=false;owner.Activated+=Restore;}
                string file=page<0?"SndVol.exe":"control.exe";
                using var app=Process.Start(new ProcessStartInfo(System.IO.Path.Combine(Environment.SystemDirectory,file),
                    page<0?"":"mmsys.cpl,,"+page){UseShellExecute=true});
                Notice(page<0?"Opened Windows Volume Mixer":"Opened Windows Sound");
            }
            catch(Exception){if(restore)Restore(null,EventArgs.Empty);Notice("Windows audio controls unavailable.");}
        }
        private static bool IsListeningDevice(MMDevice d)=>d.DataFlow==DataFlow.Render &&
            MixerMicrophone.Output(d.FriendlyName,EndpointKind(d));
        private static string PhysicalLabel(MMDeviceEnumerator system,string id)
        {
            using var endpoint=system.GetDevice(id);
            if(endpoint.State!=DeviceState.Active || endpoint.DataFlow!=DataFlow.Render ||
               !IsListeningDevice(endpoint))throw new InvalidOperationException();
            return endpoint.FriendlyName;
        }
        private void SelectListener(bool b,string id)
        {
            try
            {
                using var system=new MMDeviceEnumerator();
                string label=PhysicalLabel(system,id);
                var previous=Data.UseB?Data.ListenerB:Data.ListenerA;
                if(previous==null && b!=Data.UseB)
                {
                    using var current=system.GetDefaultAudioEndpoint(DataFlow.Render,Role.Multimedia);
                    if(IsListeningDevice(current))previous=current.ID;
                }
                if(OutputOn()||SystemOn())
                {
                    if(!Rebind(id)){Notice("Could not open "+label+". Check the output device.");return;}
                }
                else
                {
                    SetWindowsDevice(DataFlow.Render,false,id);
                    RememberSystemDefault(false);
                    if(Data.LockDefaults)Data.PreferredPlayback=id;
                }
                // Never leave a mic monitor playing on the old headset when the
                // listener changes, or start it automatically on speakers.
                if(Monitoring())ToggleMonitor();
                if(b!=Data.UseB)
                {
                    if(b)Data.ListenerA=previous;else Data.ListenerB=previous;
                }
                if(b)Data.ListenerB=id;else Data.ListenerA=id;
                Data.UseB=b;
                Commit();Rescan();ReadDefaults();
                Notice("Listening · "+label);
            }
            catch(Exception){Notice("Listening device unavailable. Check its connection.");}
        }
        private readonly Dictionary<string,string> listenerNames=new();
        private string activeListener="";
        internal void UpdateListeners(MMDeviceEnumerator system,MMDevice active)
        {
            activeListener=active.ID;
            listenerNames.Clear();
            foreach(var device in system.EnumerateAudioEndPoints(DataFlow.Render,DeviceState.Active))
            using(device)if(IsListeningDevice(device))listenerNames[device.ID]=device.FriendlyName;
        }
        private (string? Id,string Label) ListenerChoice(bool alternate)
        {
            string? id=alternate?Data.ListenerB:Data.ListenerA;
            if(alternate==Data.UseB && listenerNames.ContainsKey(activeListener))id=activeListener;
            if(id==null || !listenerNames.ContainsKey(id) || id==activeListener && alternate!=Data.UseB)
                id=listenerNames.Where(k=>k.Key!=activeListener)
                    .OrderByDescending(k=>k.Value.Contains("Realtek",StringComparison.OrdinalIgnoreCase))
                    .Select(k=>k.Key).FirstOrDefault()??activeListener;
            return id!=null && listenerNames.TryGetValue(id,out var label)?(id,label):(null,"No physical output");
        }
        private void ActivateListener(bool alternate)
        {
            if(alternate!=Data.UseB && ListenerChoice(alternate).Id is string device)SelectListener(alternate,device);
            else ListenerMenu(alternate);
        }
        private void ListenerMenu(bool b)
        {
            var entries=new List<(string Text,Action Run)>();
            try
            {
                using var system=new MMDeviceEnumerator();
                string? selected=b?Data.ListenerB:Data.ListenerA;
                if(selected==null && Data.UseB==b)
                    try{selected=CurrentDevice(system,DataFlow.Render,Role.Multimedia);}catch(COMException){}
                foreach(var device in system.EnumerateAudioEndPoints(DataFlow.Render,DeviceState.Active))
                using(device)
                {
                    if(!IsListeningDevice(device))continue;
                    var id=device.ID;
                    entries.Add(((id==selected?"✓  ":"")+device.FriendlyName,()=>SelectListener(b,id)));
                }
            }
            catch(Exception){Notice("Check the listening device connection.");return;}
            if(entries.Count==0){Notice("Connect headphones or speakers, then open Listening again.");return;}
            entries.Add(("Configure other device …",()=>BeginInvoke((Action)(()=>ListenerMenu(!b)))));
            Popup(entries);
        }

        // The lock owns physical playback roles only. Driver outputs remain dedicated
        // to their buses. Never force microphone selection or send a default to a sink.
        private System.Windows.Forms.Timer? defaultsWatch;
        private EventWaitHandle? defaultsLease;
        private bool checkingLock;
        protected override void OnHandleCreated(EventArgs e)
        {
            base.OnHandleCreated(e);
            if(defaultsWatch!=null)return;
            defaultsWatch=new(){Interval=4000};
            defaultsWatch.Tick+=(_,_)=>EnsureDefaults();
            Disposed+=(_,_)=>{defaultsWatch.Dispose();defaultsLease?.Dispose();};
            UpdateDefaultsWatch();
        }
        private void UpdateDefaultsWatch()
        {
            if(defaultsWatch==null || IsDisposed || Disposing || Snapshot==null)return;
            defaultsWatch.Enabled=Data.LockDefaults;
            if(!Data.LockDefaults){defaultsLease?.Dispose();defaultsLease=null;}
        }
        private async void EnsureDefaults()
        {
            UpdateDefaultsWatch();
            if(SystemOn() || checkingLock || !Data.LockDefaults || KeepSystemDefault() || Data.PreferredPlayback is not string main ||
               Data.PreferredComms is not string chat)return;
            checkingLock=true;
            try
            {
                if(defaultsLease==null)
                {
                    var lease=new EventWaitHandle(false,EventResetMode.ManualReset,@"Local\WinXoticMixer.PlaybackLock",out bool first);
                    if(!first){lease.Dispose();return;}
                    defaultsLease=lease;
                }
                bool changed=await MixerWorker.Run(()=>{
                    using var system=new MMDeviceEnumerator();
                    if(CurrentDevice(system,DataFlow.Render,Role.Multimedia)==main &&
                       CurrentDevice(system,DataFlow.Render,Role.Console)==main &&
                       CurrentDevice(system,DataFlow.Render,Role.Communications)==chat)return false;
                    PhysicalLabel(system,main);PhysicalLabel(system,chat);
                    return true;
                });
                if(!changed || IsDisposed || Disposing || SystemOn() || !Data.LockDefaults || defaultsLease==null ||
                   main!=Data.PreferredPlayback || chat!=Data.PreferredComms)return;
                SetWindowsDevice(DataFlow.Render,false,main,chat);
                ReadDefaults();
            }
            catch(Exception){if(!IsDisposed && Visible)Notice("Playback lock waiting for your selected devices.");}
            finally{checkingLock=false;}
        }
        private void PlaybackDefaults(bool reset)
        {
            try
            {
                if(reset || !Data.LockDefaults)
                {
                    using var system=new MMDeviceEnumerator();
                    string main=reset?(Data.UseB?Data.ListenerB:Data.ListenerA)??CurrentDevice(system,DataFlow.Render,Role.Multimedia):
                        CurrentDevice(system,DataFlow.Render,Role.Multimedia);
                    string chat=reset?main:CurrentDevice(system,DataFlow.Render,Role.Communications);
                    PhysicalLabel(system,main);PhysicalLabel(system,chat);
                    RememberSystemDefault(false);
                    if(reset)SetWindowsDevice(DataFlow.Render,false,main,chat);
                    Data.PreferredPlayback=main;Data.PreferredComms=chat;
                }
                if(!reset)Data.LockDefaults=!Data.LockDefaults;
                UpdateDefaultsWatch();
                Commit();ReadDefaults();Rescan();
                Notice(reset?"Playback and communications set to the listening device":
                    Data.LockDefaults?"Playback and communications defaults locked":"Playback lock off");
            }
            catch(Exception){Notice("Verify physical playback and communications devices in Assignments.");}
        }
        private void RestoreOriginalAudio()
        {
            try
            {
                if(Data.LockDefaults){Data.LockDefaults=false;UpdateDefaultsWatch();Commit();}
                RememberSystemDefault(false);
                int skipped=RestoreDefaults(true,_=>true);
                ReadDefaults();Rescan();
                Notice(skipped==0?"Original Windows audio restored":
                    $"Reconnect unavailable devices and retry · {skipped} roles pending");
            }
            catch(Exception){Notice("Original audio unavailable · Check Windows Sound settings.");}
        }
        private void ToggleDefaultsRecovery()
        {
            try
            {
                bool enabled=MixerDefaultsBackup.Edit((backup,_)=>{
                    backup.Automatic=!backup.Automatic;
                    if(backup.Automatic && backup.Pending.Values.Any(c=>c.Owner==AudioOwner.Value))WatchDefaults();
                    return backup.Automatic;
                });
                Notice(enabled?"Exit and crash recovery enabled for mixer changes":"Exit and crash recovery off");
            }
            catch(Exception){Notice("Cannot save Windows audio recovery settings.");}
        }
        private void DefaultsMenu()
        {
            bool automatic;
            try{automatic=MixerDefaultsBackup.Edit((backup,_)=>backup.Automatic);}
            catch(Exception){Notice("Windows audio backup unavailable.");return;}
            Popup([
                ((automatic?"✓ ":"")+"Restore mixer changes on exit or crash",ToggleDefaultsRecovery),
                ((KeepSystemDefault()?"✓ ":"")+"Keep WinXotic System Sounds as default",()=>{
                    try{
                        bool keep=!KeepSystemDefault();
                        if(keep && MixerSystemEndpoint.Find()==null){Notice("Apply WinXotic labels in Audio setup first.");return;}
                        RememberSystemDefault(keep);
                        if(keep && Data.LockDefaults){Data.LockDefaults=false;UpdateDefaultsWatch();Commit();}
                        Notice(keep?"System Sounds will follow the active mixer":"Windows playback unlocked");
                    }catch(Exception){Notice("Could not save Windows playback preference");}
                }),
                ("Restore Original Windows Audio",RestoreOriginalAudio),
                ("Use WinXotic names in Windows",()=>Notice(RenameAudio(true))),
                ("Restore Voicemeeter names",()=>Notice(RenameAudio(false))),
                ("Primary listening device …",()=>BeginInvoke((Action)(()=>ListenerMenu(false)))),
                ("Alternate listening device …",()=>BeginInvoke((Action)(()=>ListenerMenu(true)))),
                ("Reset playback + communications to listener",()=>PlaybackDefaults(true)),
                (Data.LockDefaults?"✓ Unlock Windows playback defaults":"Lock current Windows playback defaults",()=>PlaybackDefaults(false))
            ]);
        }
        private void DeviceMenu(int slot,bool listening=false)
        {
            if(listening){ListenerMenu(Data.UseB);return;}
            bool mic=slot<0,chat=slot%2==1;
            var flow=slot<2?DataFlow.Capture:DataFlow.Render;
            var entries=new List<(string Text,Action Run)>();
            void Select(string? id)
            {
                if(mic && MicBusy()){Notice("Stop mic processing or the live mic before switching inputs.");return;}
                if(!mic && flow==DataFlow.Capture && MicBusy()){Notice("Mute the active mic before changing recording devices.");return;}
                try
                {
                    if(mic){ChooseMic(id);micMeter.Reset();}
                    else
                    {
                        SetWindowsDevice(flow,chat,id!);
                        if(flow==DataFlow.Render && !chat)RememberSystemDefault(false);
                        if(flow==DataFlow.Render && Data.LockDefaults)
                        {
                            if(chat)Data.PreferredComms=id;else Data.PreferredPlayback=id;
                            Commit();
                        }
                    }
                    ReadDefaults();Rescan();
                    Notice(mic?"Mixer microphone selected":"Windows "+(chat?"communications":"default")+" device selected");
                }
                catch(Exception){ReadDefaults();Notice("Check Windows Sound settings. The selection could not be verified.");}
            }
            try
            {
                using var system=new MMDeviceEnumerator();
                string? selected=SelectedMic();
                if(!mic)
                {
                    try{selected=CurrentDevice(system,flow,chat?Role.Communications:Role.Multimedia);}
                    catch(COMException){selected=null;}
                }
                if(mic)
                {
                    string current=Inputs.FirstOrDefault(c=>c.Key.StartsWith("mic:"))?.Name??"Waiting for microphone";
                    bool fallback=selected!=null && !Inputs.Any(c=>string.Equals(c.Key,"mic:"+selected,StringComparison.OrdinalIgnoreCase));
                    entries.Add((selected==null?"✓  Auto · "+current:fallback?"Use automatic input · "+current:"Auto · Preserve stereo",()=>Select(null)));
                }
                foreach(var device in system.EnumerateAudioEndPoints(flow,DeviceState.Active))
                using(device)
                {
                    if(flow==DataFlow.Render ? !IsListeningDevice(device) : !IsMic(device))continue;
                    string id=device.ID;
                    string warning=flow==DataFlow.Capture && CallAudio(device)?"Call audio · ":"";
                    entries.Add(((selected==id?"✓  ":"")+warning+device.FriendlyName,()=>Select(id)));
                }
            }
            catch(Exception){Notice("Audio devices changed. Reopen the list.");}
            if(!mic)entries.Add((flow==DataFlow.Capture?"Windows recording devices…":"Windows playback devices…",()=>OpenSystemAudio(flow==DataFlow.Capture?1:0)));
            Popup(entries);
        }
    }
}
