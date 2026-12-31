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
    private bool observingSystem,routingPaused;
    private long retryRouting,retryBackground;
    private long startupProfileStamp=long.MinValue;

    // The Windows endpoint policy outlives the HUD. Recover the actual app taps
    // at tray startup, even if no mixer control has ever created its handle.
    private void ResumeSavedMix()
    {
        long now=Environment.TickCount64;
        if(feeds!=null || sleeping || routingPaused || playbackRetry.Pending || recoverMix!=null ||
           IsDisposed || Disposing || now<retryBackground || voiceFilter!=null && filterOutput!=null)return;
        retryBackground=now+6000;
        try{
            var store=MixerProfileStore.User;
            long stamp=store.Stamp("wx_mix_0");
            if(stamp!=startupProfileStamp){
                var json=store.Read("wx_mix_0",AppConfig.GetString("wx_mix_0","null"));
                if(ValidMixerProfile(json)){
                    systemProfile=JsonSerializer.Deserialize<MixSnapshot>(json);
                    if(systemProfile!=null)systemProfile.Preview=MonitorChoice();
                }
                startupProfileStamp=stamp;
            }
            if(systemProfile is not {} saved)return;
            string resume=store.Read("wx_resume_outputs","");
            if(resume=="0" || resume!="1" && !NeedsAppRouting(saved))return;
            if(systemOnly==null && EventWaitHandle.TryOpenExisting(@"Local\WinXoticMixer.DedicatedOutputs",out var busy)){
                busy.Dispose();return;
            }
            // ToggleFeeds checks separate, endpoint-bound consent. Never resume speaker monitoring.
            saved.MicSends=0;
            saved.Preview=false;
            ToggleFeeds(saved);
            if(feeds!=null)Logger.WriteLine("Mixer resumed saved application routes in background");
            else retryBackground=now+30000;
        }catch(Exception ex){Logger.WriteLine("Mixer background recovery: "+ex.GetType().Name);}
    }
    private static bool NeedsAppRouting(MixSnapshot saved) =>
        saved.Rules.Values.Any(v=>v is not ("Solo" or "Mic")) ||
        saved.Groups.Any(p=>(p.Key.StartsWith("exe:") || p.Key.StartsWith("app:")) && p.Value is not ("Solo" or "Mic"));
    private const string SystemDefaultKey="wx_system_default";
    private long systemDefaultRetry;
    private static bool KeepSystemDefault()=>MixerProfileStore.User.Read(SystemDefaultKey,"")=="1";
    private static void RememberSystemDefault(bool keep)=>MixerProfileStore.User.Write(SystemDefaultKey,keep?"1":"0");
    private bool SystemActive=>systemPort!=null && (systemOnly!=null || feeds!=null);
    // Cinema can be playing in Genesis while the desktop mixer monitors System.
    // Advertise only an attached loopback, never a saved endpoint preference.
    private const string SystemTapSignal=@"Local\WinXoticMixer.SystemLoopback";
    private EventWaitHandle? systemTapSignal;
    private bool SystemMonitored()
    {
        if(SystemActive)return true;
        try{
            if(EventWaitHandle.TryOpenExisting(SystemTapSignal,out var signal))
                using(signal)return signal.WaitOne(0);
        }catch(UnauthorizedAccessException){return true;}
        return false;
    }
    // Windows owns the media keys and flyout. Use endpoint notifications for
    // live edits and the system timer to reconcile missed changes.
    private sealed class MasterLink : IDisposable
    {
        private readonly PersonalVolume levels=new();
        private readonly Guid origin=Guid.NewGuid();
        private readonly MMDevice windows,personal;
        private readonly AudioEndpointVolume master,listener;
        private readonly Action changed;
        internal readonly string WindowsId,ListenerId;
        internal float Level=>master.MasterVolumeLevelScalar;

        internal MasterLink(string source,string target,Action changed)
        {
            WindowsId=source;
            ListenerId=target;
            this.changed=changed;
            using var devices=new MMDeviceEnumerator();
            windows=devices.GetDevice(source);
            try{
                personal=devices.GetDevice(target);
                try{
                    if(personal.State!=DeviceState.Active || personal.DataFlow!=DataFlow.Render ||
                       !MixerMicrophone.Output(personal.FriendlyName,EndpointKind(personal)))
                        throw new InvalidOperationException("Listener unavailable");
                    master=windows.AudioEndpointVolume;
                    listener=personal.AudioEndpointVolume;
                    master.NotificationGuid=listener.NotificationGuid=origin;
                    master.OnVolumeNotification+=Changed;
                    listener.OnVolumeNotification+=Changed;
                }catch{personal.Dispose();throw;}
            }catch{windows.Dispose();throw;}
        }
        private void Changed(AudioVolumeNotificationData data)
        {
            if(data.EventContext!=origin)changed();
        }
        internal void Sync()=>levels.Sync(()=>Level,()=>listener.MasterVolumeLevelScalar,
            v=>master.MasterVolumeLevelScalar=v,v=>listener.MasterVolumeLevelScalar=v);
        internal void Set(float value)
        {
            master.MasterVolumeLevelScalar=Math.Clamp(value,0,1);
            Sync();
        }
        public void Dispose()
        {
            master.OnVolumeNotification-=Changed;
            listener.OnVolumeNotification-=Changed;
            try{personal.Dispose();}finally{windows.Dispose();}
        }
    }
    private MasterLink? masterLink;
    private void StopMasterWatch()
    {
        var old=masterLink;
        masterLink=null;
        try{old?.Dispose();}catch(Exception){Logger.WriteLine("Master disconnected");}
    }
    private void SyncMasterWatch(string? windowsOutput)
    {
        var router=feeds??systemOnly;
        if(sleeping || windowsOutput==null || router is not {HasPersonal:true,ListenerId:{} id} ||
           router.Fault || id==windowsOutput || MixerProfileStore.User.Read("wx_follow_master","1")!="1")
        {StopMasterWatch();return;}
        if(masterLink?.WindowsId==windowsOutput && masterLink.ListenerId==id){masterLink.Sync();return;}
        StopMasterWatch();
        if(SynchronizationContext.Current is not {} ui)return;
        MasterLink? link=null;
        void Changed()=>ui.Post(_=>{
            if(link==null || link!=masterLink || sleeping || Disposing || IsDisposed)return;
            try{
                if((feeds??systemOnly) is not {HasPersonal:true,Fault:false} active || active.ListenerId!=id)return;
                using var system=new MMDeviceEnumerator();
                if(CurrentDevice(system,DataFlow.Render,Role.Multimedia)!=windowsOutput)return;
                link.Sync();
            }catch(Exception ex){
                StopMasterWatch();
                Logger.WriteLine("Listening volume unavailable "+ex.GetType().Name);
            }
        },null);
        masterLink=link=new MasterLink(windowsOutput,id,Changed);
        link.Sync();
    }
    private long checkMissingRoles;
    private bool checkingRoles;
    private async void CheckMissingRoles()
    {
        if(sleeping || checkingRoles || IsDisposed || Disposing || Environment.TickCount64<checkMissingRoles)return;
        checkingRoles=true;
        checkMissingRoles=Environment.TickCount64+30000;
        try{
            string? mic=preferredMic??MixerProfileStore.User.Read("wx_mic_device","");
            string? playback=(feeds??systemOnly)?.ListenerId;
            await MixerWorker.Run(()=>{
                using var system=new MMDeviceEnumerator();
                foreach(var flow in new[]{DataFlow.Render,DataFlow.Capture})
                foreach(var role in new[]{Role.Multimedia,Role.Console,Role.Communications}){
                    if(!MissingDefault(system,flow,role))continue;
                    var id=flow==DataFlow.Capture?ResolveMic(system,mic):BestListener(system,playback,null,null);
                    if(id==null || !MissingDefault(system,flow,role))continue;
                    // There is no prior endpoint for this role. Leave every valid role intact.
                    var policy=(IEndpointPolicy)Activator.CreateInstance(Type.GetTypeFromCLSID(new Guid("870AF99C-171D-4F9E-AF0D-E63DF40C2BC9"),true)!)!;
                    try{
                        Marshal.ThrowExceptionForHR(policy.SetDefaultEndpoint(id,role));
                        if(CurrentDevice(system,flow,role)!=id)throw new InvalidOperationException();
                    }finally{Marshal.ReleaseComObject(policy);}
                }
            });
        }catch(Exception ex){Logger.WriteLine("Missing audio role recovery: "+ex.GetType().Name);}
        finally{checkingRoles=false;}
    }
    private static bool MissingDefault(MMDeviceEnumerator system,DataFlow flow,Role role)
    {
        try{using var d=system.GetDefaultAudioEndpoint(flow,role);return d==null || d.State!=DeviceState.Active;}
        catch(COMException ex) when(ex.HResult==unchecked((int)0x80070490)){return true;}
    }
    private void StartSystemWatch()
    {
        if(systemWatch!=null)return;
        StartDefaultsBackup();
        systemWatch=new(){Interval=900};
        systemWatch.Tick+=(_,_)=>{SyncPrivacy();SyncSuppression();CheckMissingRoles();ResumeSavedMix();CheckSystemPort();CheckListenerHealth();SyncMonitorChoice();};
        systemWatch.Start();
        StartMuteWatch();
        StartMonitorWatch();
        StartMixerRecovery();
        Application.ApplicationExit+=EndSystemWatch;
        Disposed+=EndSystemWatch;
    }
    private void EndSystemWatch(object? sender,EventArgs e)
    {
        Application.ApplicationExit-=EndSystemWatch;
        Disposed-=EndSystemWatch;
        systemWatch?.Dispose();systemWatch=null;
        privacy.Dispose();
        EndMuteWatch();
        EndMonitorWatch();
        EndMixerRecovery();
        EndDefaultsBackup();
        ReleaseSystem();
    }
    private void ReleaseSystem()
    {
        systemTapSignal?.Reset();
        systemTapSignal?.Dispose();systemTapSignal=null;
        StopMasterWatch();
        sharedSystem=null;
        if(systemPort!=null)try{feeds?.DetachSystem();}catch(Exception){Logger.WriteLine("System device already detached");}
        systemOnly?.Dispose();systemOnly=null;systemPort=null;systemListener=null;
    }
    private string? ListeningId(MMDeviceEnumerator devices,MixSnapshot state)=>
        BestListener(devices,state.UseB?state.ListenerB:state.ListenerA,state.UseB?state.ListenerA:state.ListenerB,lastPhysical);
    private static string? BestListener(MMDeviceEnumerator devices,string? preferred,string? alternate,string? last)
    {
        var physical=new List<(string Id,string Name)>();
        foreach(var d in devices.EnumerateAudioEndPoints(DataFlow.Render,DeviceState.Active))
        using(d)if(MixerMicrophone.Output(d.FriendlyName,EndpointKind(d)))physical.Add((d.ID,d.FriendlyName));
        string? normal=null;
        try{normal=CurrentDevice(devices,DataFlow.Render,Role.Multimedia);}catch(COMException){}
        return MixerMicrophone.PickListener(preferred,alternate,last,normal,physical);
    }
    // Notifications can be missed during USB/Bluetooth reconnects. Recheck
    // the live owner independently of the agent, using the existing retry clock.
    private long nextListenerCheck;
    private void CheckListenerHealth()
    {
        var owner=feeds??systemOnly;
        long now=Environment.TickCount64;
        if(sleeping || routingPaused || owner==null || now<nextListenerCheck ||
           playbackRetry.Pending || systemRetry.Pending || retryClock==null)return;
        nextListenerCheck=now+6000;
        try{
            using var devices=new MMDeviceEnumerator();
            bool Available(string? id){
                if(string.IsNullOrEmpty(id))return false;
                try{
                    using var d=devices.GetDevice(id);
                    return d.State==DeviceState.Active && d.DataFlow==DataFlow.Render &&
                        MixerMicrophone.Output(d.FriendlyName,EndpointKind(d));
                }catch(COMException){return false;}
            }
            if(owner.Fault || owner.HasPersonal && !Available(owner.ListenerId)){
                if(feeds!=null && broadcast!=null)RestartOutputs(broadcast,null);
                else if(systemOnly!=null)RetrySystem(null);
                return;
            }
            var profile=broadcast??systemProfile;
            string? saved=profile?.UseB==true?profile.ListenerB:profile?.ListenerA;
            if(owner.HasPersonal && !listenerRetry.Pending && saved!=null &&
               !owner.OwnsEndpoint(saved) && Available(saved))CheckReconnectedPort(saved);
        }catch(Exception ex){Logger.WriteLine("Listener health check: "+ex.GetType().Name);}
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
            bool selected=current.FriendlyName.StartsWith("WinXotic System Sounds",StringComparison.OrdinalIgnoreCase);
            long now=Environment.TickCount64;
            bool restore=!selected && !routingPaused && now>=systemDefaultRetry && KeepSystemDefault();
            if(!selected && !restore){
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
            if(selected && systemPort==current.ID && SystemActive)return;
            if(restore)systemDefaultRetry=now+5000;
            var target=MixerSystemEndpoint.Find();
            if(target==null || (selected && target!=current.ID)){
                if(systemPort!=null)ReleaseSystem();
                return;
            }
            if(feeds==null && EventWaitHandle.TryOpenExisting(@"Local\WinXoticMixer.DedicatedOutputs",out var busy)){
                busy.Dispose();return;
            }
            var state=broadcast??systemProfile;
            if(state==null){
                try{state=JsonSerializer.Deserialize<MixSnapshot>(MixerProfileStore.User.Read("wx_mix_0",AppConfig.GetString("wx_mix_0","null")));}catch(Exception){}
                systemProfile=state??=new();
            }
            var listen=feeds?.ListenerId??ListeningId(devices,state);
            if(listen==null){RetrySystem(null);return;}
            if(feeds==null && systemOnly==null){
                systemOnly=new CreatorFeeds();
                systemOnly.Open(listen,personalOnly:true);
            }
            var router=(feeds??systemOnly)!;
            if(!router.HasPersonal || router.Fault)throw new InvalidOperationException("Listener unavailable");
            sharedSystem=null;
            // Open the loopback and the physical listener before moving Windows.
            router.AttachSystem(target,SharedSystemGain(state,null));
            if(restore){
                SetWindowsDevice(DataFlow.Render,false,target);
                windowsOutput=target;
            }
            systemPort=target;
            systemTapSignal??=new EventWaitHandle(false,EventResetMode.ManualReset,SystemTapSignal);
            systemTapSignal.Set();
            systemListener=router.ListenerId;
            systemDefaultRetry=0;
            systemRetry.Cancel();
            if(selected){
                try{if(MixerProfileStore.User.Read(SystemDefaultKey,"")=="")RememberSystemDefault(true);}
                catch(Exception){Logger.WriteLine("Could not remember System Sounds preference");}
            }
        }
        catch(Exception ex){
            if(systemPort==null)feeds?.DetachSystem();
            if(ex.Message!="Another mixer is using the outputs")RetrySystem(ex);
            else ReleaseSystem();
            Logger.WriteLine("Windows System route unavailable "+ex.GetType().Name);
        }
        finally{
            observingSystem=false;
            try{SyncMasterWatch(windowsOutput);}catch(Exception){StopMasterWatch();}
        }
    }
    private bool ChangeListener(string id)
    {
        if((feeds??systemOnly)?.SwitchListener(id)!=true)return false;
        if(systemPort!=null)systemListener=id;
        StopMasterWatch();
        CheckSystemPort();
        return true;
    }
    private string RenamePorts(bool enable)
    {
        if(feeds!=null || SystemActive)return "Pause routing in Settings and choose a physical Windows output first.";
        try{
            if(!MixerSystemEndpoint.RenameAll(enable))return "Could not verify the Windows names. Check Audio setup.";
            GuidedAudio.Remember(enable);
            return enable?"WinXotic output names enabled":"Original output names restored";
        }catch(Exception){return "Windows could not change the device names.";}
    }
}
