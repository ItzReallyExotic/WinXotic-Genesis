using Microsoft.Win32;
using NAudio.CoreAudioApi;

namespace GHelper;

public partial class SettingsForm
{
    private readonly MixerRetry playbackRetry=new(),systemRetry=new(),listenerRetry=new();
    private MixSnapshot? recoverMix;
    private MMDeviceEnumerator? notificationDevices;
    private MixerNotifications? notifications;
    private System.Windows.Forms.Timer? retryClock;
    private readonly WakeCycle mixerWake=new();
    private bool sleeping=>mixerWake.Sleeping;
    private long exclusiveUntil;
    private string MixerRecoveryStatus()=>
        Environment.TickCount64<exclusiveUntil || feeds?.ExclusiveBusy==true || systemOnly?.ExclusiveBusy==true
            ?"Device in exclusive use · Close the other audio app or disable exclusive mode"
            :(SystemActive?"System live · ":"")+feedNote;
    private void ExclusiveWarning()=>exclusiveUntil=Environment.TickCount64+10000;

    private void StartMixerRecovery()
    {
        if(retryClock!=null)return;
        retryClock=new(){Interval=200};
        retryClock.Tick+=(_,_)=>RetryMixer();
        try{SystemEvents.PowerModeChanged+=MixerPowerChanged;}
        catch(Exception){Logger.WriteLine("Mixer power notifications unavailable");}
        // Registration and unregister both run on the form's existing COM apartment.
        try
        {
            notifications=new MixerNotifications(QueueMixerChange);
            notificationDevices=new MMDeviceEnumerator();
            System.Runtime.InteropServices.Marshal.ThrowExceptionForHR(
                notificationDevices.RegisterEndpointNotificationCallback(notifications));
        }
        catch(Exception){Logger.WriteLine("Mixer device notifications unavailable · Using device scan");}
    }
    private void EndMixerRecovery()
    {
        retryClock?.Dispose();retryClock=null;
        try{SystemEvents.PowerModeChanged-=MixerPowerChanged;}catch(Exception){}
        try
        {
            if(notifications!=null)notificationDevices?.UnregisterEndpointNotificationCallback(notifications);
        }
        catch(Exception){Logger.WriteLine("Audio service already closed");}
        notificationDevices?.Dispose();notificationDevices=null;notifications=null;
        recoverMix=null;playbackRetry.Cancel();systemRetry.Cancel();listenerRetry.Cancel();
    }
    private void MixerPowerChanged(object sender,PowerModeChangedEventArgs e)
    {
        if(e.Mode==PowerModes.Suspend)QueueMixerChange(MixerChange.Suspend,null);
        if(e.Mode==PowerModes.Resume)QueueMixerChange(MixerChange.Resume,null);
    }
    private void QueueMixerChange(MixerChange change,string? id)
    {
        if(!IsHandleCreated || IsDisposed || Disposing)return;
        try
        {
            BeginInvoke(new Action(()=>{
                if(retryClock==null || IsDisposed || Disposing)return;
                try{MixerChanged(change,id);}
                catch(Exception ex){Logger.WriteLine("Mixer notification: "+ex.GetType().Name);}
            }));
        }
        catch(InvalidOperationException){ /* Closing or recreating the form handle. */ }
    }
    private void MixerChanged(MixerChange change,string? id)
    {
        checkMissingRoles=0;
        bool power=change is MixerChange.Suspend or MixerChange.Resume;
        if(change==MixerChange.Suspend && !mixerWake.Suspend())return;
        if(change==MixerChange.Resume && !mixerWake.Resume(Environment.TickCount64)){
            SyncPrivacy();
            return;
        }
        if(!power && sleeping)return;
        if(!sleeping)SyncPrivacy();
        if(power || change==MixerChange.Removed && id!=null && (id==filterInput || id==filterOutput))
        {
            // Never resume a microphone send or a temporary listening session.
            if(broadcast!=null)broadcast.MicSends=0;
            if(power){
                listenerRetry.Cancel();
                if(systemProfile!=null){systemProfile.MicSends=0;systemProfile.Preview=false;}
                if(recoverMix!=null){recoverMix.MicSends=0;recoverMix.Preview=false;}
            }
            feeds?.MicLevel(default);
            creatorMic?.Dispose();creatorMic=null;
            StopMicMonitor();StopVoice();
        }
        if(power || change==MixerChange.Removed)
        {
            if(feeds!=null && broadcast!=null && (power || feeds.OwnsEndpoint(id)))
                RestartOutputs(broadcast,null);
            if(systemOnly!=null && (power || systemOnly.OwnsEndpoint(id) || systemPort==id))
                RetrySystem(null);
            if(sleeping){retryClock?.Stop();return;}
        }
        if(change is MixerChange.Available or MixerChange.RenderDefault or MixerChange.Resume)
        {
            long now=Environment.TickCount64;
            playbackRetry.Reconnected(now);
            systemRetry.Reconnected(now);
            if(playbackRetry.Pending || systemRetry.Pending)retryClock?.Start();
            if(change==MixerChange.RenderDefault)CheckSystemPort();
            if(change is MixerChange.Available or MixerChange.Resume)GuidedAudio.MaintainLabels();
            if(id!=null && change==MixerChange.Available)CheckReconnectedPort(id);
        }
    }
    private void CheckReconnectedPort(string id)
    {
        var current=feeds??systemOnly;
        var profile=broadcast??systemProfile;
        if(current==null || profile==null || current.OwnsEndpoint(id))return;
        if(id==(profile.UseB?profile.ListenerB:profile.ListenerA))
        {
            // Give Bluetooth endpoints time to finish negotiation before switching.
            listenerRetry.Cancel();
            listenerRetry.Failure(Environment.TickCount64);
            retryClock?.Start();
            return;
        }
        if(feeds==null || broadcast==null || notificationDevices==null)return;
        using var endpoint=notificationDevices.GetDevice(id);
        if(endpoint.State!=DeviceState.Active || endpoint.DataFlow!=DataFlow.Render)return;
        string name=endpoint.FriendlyName;
        if(!feeds.HasChat && CreatorFeeds.IsPort(name,CreatorFeeds.ChatDevice) ||
           !feeds.HasVod2 && CreatorFeeds.IsPort(name,CreatorFeeds.Vod2Device) ||
           !feeds.HasVod3 && CreatorFeeds.IsPort(name,CreatorFeeds.Vod3Device) ||
           !feeds.HasVod && CreatorFeeds.IsPort(name,CreatorFeeds.VodDevice))
            RestartOutputs(broadcast,null);
    }
    private void RestartOutputs(MixSnapshot mix,Exception? error)
    {
        if(feeds?.ExclusiveBusy==true || MixerRetry.Exclusive(error))ExclusiveWarning();
        mix.MicSends=0;
        StopMicMonitor();
        ReleaseFeedResources();
        if(retryClock==null)return;
        recoverMix=mix;
        playbackRetry.Failure(Environment.TickCount64);
        feedNote="Reconnecting audio outputs…";
        if(!sleeping)retryClock.Start();
    }
    private void RetrySystem(Exception? error)
    {
        if(systemOnly?.ExclusiveBusy==true || MixerRetry.Exclusive(error))ExclusiveWarning();
        ReleaseSystem();
        systemRetry.Failure(Environment.TickCount64);
        if(!sleeping)retryClock?.Start();
    }
    private void RetryMixer()
    {
        if(sleeping || IsDisposed || Disposing)return;
        long now=Environment.TickCount64;
        if(playbackRetry.Ready(now) && recoverMix is {} mix){
            ToggleFeeds(mix);
            if(feeds!=null && recoverMix==null)playbackRetry.Cancel();
        }
        if(systemRetry.Ready(now) && !playbackRetry.Pending)
        {
            // The regular system watch can observe a changed default or a different owner.
            CheckSystemPort();
            if(systemRetry.Ready(now))systemRetry.Cancel();
        }
        if(listenerRetry.Ready(now))
        {
            var profile=broadcast??systemProfile;
            var id=profile?.UseB==true?profile.ListenerB:profile?.ListenerA;
            var owner=feeds??systemOnly;
            try
            {
                if(owner==null || id==null || owner.OwnsEndpoint(id))listenerRetry.Cancel();
                else if(ChangeListener(id)){StopMicMonitor();listenerRetry.Cancel();}
                else listenerRetry.Failure(now);
            }
            catch(Exception ex)
            {
                if(MixerRetry.Exclusive(ex))ExclusiveWarning();
                listenerRetry.Failure(now);
            }
        }
        if(!playbackRetry.Pending && !systemRetry.Pending && !listenerRetry.Pending)retryClock?.Stop();
    }
}
