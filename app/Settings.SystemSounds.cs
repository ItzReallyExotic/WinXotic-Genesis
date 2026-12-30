using NAudio.CoreAudioApi;
using System.Runtime.InteropServices;
using System.Text.Json;

namespace GHelper;

public partial class SettingsForm
{
    // Observe the multimedia default. Selecting the endpoint never starts a
    // broadcast, microphone capture or chat session by itself.
    private CreatorFeeds? systemOnly;
    private MixSnapshot? systemProfile;
    private string? systemPort,lastPhysical,systemListener;
    private System.Windows.Forms.Timer? systemWatch;
    private bool observingSystem;
    private bool SystemActive=>systemPort!=null && (systemOnly!=null || feeds!=null);
    // The Windows volume keys normally target the default endpoint. While
    // listening elsewhere, redirect only those keys to the physical master.
    private sealed class ListeningKeys(Action<int> step) : NativeWindow, IDisposable
    {
        [DllImport("user32.dll")] private static extern bool RegisterHotKey(IntPtr hwnd,int id,uint modifiers,uint key);
        [DllImport("user32.dll")] private static extern bool UnregisterHotKey(IntPtr hwnd,int id);
        internal bool Start()
        {
            CreateHandle(new CreateParams {Parent=new IntPtr(-3)});
            if(RegisterHotKey(Handle,1,0,(uint)Keys.VolumeDown) &&
               RegisterHotKey(Handle,2,0,(uint)Keys.VolumeUp))return true;
            Dispose();
            return false;
        }
        protected override void WndProc(ref Message m)
        {
            if(m.Msg==0x0312 && (m.WParam==1 || m.WParam==2)){
                step(m.WParam==1?-1:1);
                return;
            }
            base.WndProc(ref m);
        }
        public void Dispose()
        {
            if(Handle==IntPtr.Zero)return;
            UnregisterHotKey(Handle,1);
            UnregisterHotKey(Handle,2);
            DestroyHandle();
        }
    }
    private ListeningKeys? listeningKeys;
    private void StopListeningKeys()
    {
        listeningKeys?.Dispose();
        listeningKeys=null;
    }
    private void SyncListeningKeys(string? windowsOutput)
    {
        var router=feeds??systemOnly;
        if(sleeping || windowsOutput==null || router is not {HasPersonal:true,ListenerId:{} id} ||
           router.Fault || id==windowsOutput){StopListeningKeys();return;}
        if(listeningKeys!=null)return;
        var keys=new ListeningKeys(StepListener);
        if(keys.Start())listeningKeys=keys;
    }
    private void StepListener(int direction)
    {
        try{
            using var system=new MMDeviceEnumerator();
            var id=(feeds??systemOnly)?.ListenerId;
            using var device=id==null?system.GetDefaultAudioEndpoint(DataFlow.Render,Role.Multimedia):system.GetDevice(id);
            if(device.State!=DeviceState.Active || !MixerMicrophone.Output(device.FriendlyName,EndpointKind(device)))return;
            var master=device.AudioEndpointVolume;
            master.MasterVolumeLevelScalar=Math.Clamp(master.MasterVolumeLevelScalar+direction*.02f,0,1);
            if(direction>0 && master.Mute)master.Mute=false;
        }catch(Exception ex){Logger.WriteLine("Listening volume unavailable "+ex.GetType().Name);}
    }
    private void StartSystemWatch()
    {
        if(systemWatch!=null)return;
        StartDefaultsBackup();
        systemWatch=new(){Interval=900};
        systemWatch.Tick+=(_,_)=>{SyncSuppression();CheckSystemPort();};
        systemWatch.Start();
        StartMixerRecovery();
        Application.ApplicationExit+=EndSystemWatch;
        Disposed+=EndSystemWatch;
    }
    private void EndSystemWatch(object? sender,EventArgs e)
    {
        Application.ApplicationExit-=EndSystemWatch;
        Disposed-=EndSystemWatch;
        systemWatch?.Dispose();systemWatch=null;
        EndMixerRecovery();
        EndDefaultsBackup();
        ReleaseSystem();
    }
    private void ReleaseSystem()
    {
        StopListeningKeys();
        sharedSystem=null;
        if(systemPort!=null)try{feeds?.DetachSystem();}catch(Exception){Logger.WriteLine("System device already detached");}
        systemOnly?.Dispose();systemOnly=null;systemPort=null;systemListener=null;
    }
    private string? ListeningId(MMDeviceEnumerator devices,MixSnapshot state)
    {
        var physical=new List<(string Id,string Name)>();
        foreach(var d in devices.EnumerateAudioEndPoints(DataFlow.Render,DeviceState.Active))
        using(d)if(MixerMicrophone.Output(d.FriendlyName,EndpointKind(d)))physical.Add((d.ID,d.FriendlyName));
        foreach(var id in new[]{state.UseB?state.ListenerB:state.ListenerA,lastPhysical,CurrentDevice(devices,DataFlow.Render,Role.Multimedia)})
            if(id!=null && physical.Any(d=>d.Id==id))return id;
        return physical.OrderByDescending(d=>d.Name.Contains("Realtek",StringComparison.OrdinalIgnoreCase)).FirstOrDefault().Id;
    }
    private void CheckSystemPort()
    {
        if(observingSystem || IsDisposed || Disposing || sleeping ||
           (systemRetry.Pending && !systemRetry.Ready(Environment.TickCount64)))return;
        observingSystem=true;
        string? windowsOutput=null;
        try{
            using var devices=new MMDeviceEnumerator();
            using var current=devices.GetDefaultAudioEndpoint(DataFlow.Render,Role.Multimedia);
            windowsOutput=current.ID;
            if(!current.FriendlyName.StartsWith("WinXotic System Sounds",StringComparison.OrdinalIgnoreCase)){
                systemRetry.Cancel();
                if(systemPort!=null)ReleaseSystem();
                if(MixerMicrophone.Hardware(current.FriendlyName))lastPhysical=current.ID;
                return;
            }
#if !MIXER_DESKTOP
            // The desktop app takes precedence for personal listening only.
            // Never interrupt an active broadcast when it opens.
            if(feeds==null && Mutex.TryOpenExisting(@"Local\WinXotic.Mixer.Desktop",out var desktop)){
                desktop.Dispose();
                if(systemOnly!=null)ReleaseSystem();
                return;
            }
#endif
            if(systemOnly?.Fault==true){RetrySystem(null);return;}
            if(systemPort==current.ID && SystemActive)return;
            if(MixerSystemEndpoint.Find()!=current.ID)return;
            if(feeds==null && EventWaitHandle.TryOpenExisting(@"Local\WinXoticMixer.DedicatedOutputs",out var busy)){
                busy.Dispose();return;
            }
            var state=broadcast??systemProfile;
            if(state==null){
                try{state=JsonSerializer.Deserialize<MixSnapshot>(MixerProfileStore.User.Read("wx_mix_0",AppConfig.GetString("wx_mix_0","null")));}catch(Exception){}
                systemProfile=state??=new();
            }
            var listen=ListeningId(devices,state);
            if(listen==null){RetrySystem(null);return;}
            systemPort=current.ID;
            systemListener=listen;
            if(feeds==null){
                systemOnly=new CreatorFeeds();
                systemOnly.Open(listen,personalOnly:true);
            }
            sharedSystem=null;
            (feeds??systemOnly)!.AttachSystem(current.ID,SharedSystemGain(state,null));
            systemRetry.Cancel();
        }
        catch(Exception ex){
            if(ex.Message!="Another mixer is using the outputs")RetrySystem(ex);
            else ReleaseSystem();
            Logger.WriteLine("Windows System route unavailable "+ex.GetType().Name);
        }
        finally{
            observingSystem=false;
            try{SyncListeningKeys(windowsOutput);}catch(Exception){StopListeningKeys();}
        }
    }
    private bool ChangeListener(string id)
    {
        if((feeds??systemOnly)?.SwitchListener(id)!=true)return false;
        if(systemPort!=null)systemListener=id;
        return true;
    }
    private string RenamePorts(bool enable)
    {
        if(feeds!=null || SystemActive)return "Pause routing in Settings and choose a physical Windows output first.";
        try{
            if(!MixerSystemEndpoint.RenameAll(enable))return "Could not verify the Windows names. Check Audio setup.";
            return enable?"WinXotic output names enabled":"Original output names restored";
        }catch(Exception){return "Windows could not change the device names.";}
    }
}
