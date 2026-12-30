using NAudio.CoreAudioApi;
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
        try{
            using var devices=new MMDeviceEnumerator();
            using var current=devices.GetDefaultAudioEndpoint(DataFlow.Render,Role.Multimedia);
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
        finally{observingSystem=false;}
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
