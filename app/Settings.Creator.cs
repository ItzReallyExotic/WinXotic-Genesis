using NAudio.CoreAudioApi;
using System.Threading.Tasks;
using GHelper.UI;

namespace GHelper;

public partial class SettingsForm
{
    private CreatorFeeds? feeds;
    // Only the active audio owner holds this session switch open. Never store
    // a temporary monitor choice in a profile or change any broadcast routes.
    private const string ListenSignal=@"Local\WinXoticMixer.ListenAudience";
    private EventWaitHandle? listenSignal;
#if MIXER_DESKTOP
    private const string ListenInbox=@"Local\WinXotic.Listen.Desktop",ListenPeer=@"Local\WinXotic.Listen.Genesis";
#else
    private const string ListenInbox=@"Local\WinXotic.Listen.Genesis",ListenPeer=@"Local\WinXotic.Listen.Desktop";
#endif
    private EventWaitHandle? listenWake;
    private RegisteredWaitHandle? listenWait;
    private void StartMonitorWatch()
    {
        try{
            listenWake=new(false,EventResetMode.AutoReset,ListenInbox);
            listenWait=ThreadPool.RegisterWaitForSingleObject(listenWake,(_,_)=>{
                try{BeginInvoke((Action)SyncMonitorChoice);}
                catch(InvalidOperationException){ }
            },null,Timeout.Infinite,false);
        }catch(Exception){Logger.WriteLine("Monitor notifications unavailable · using timer");}
    }
    private void EndMonitorWatch()
    {
        listenWait?.Unregister(null);listenWait=null;
        listenWake?.Dispose();listenWake=null;
    }
    private void NotifyMonitorPeer()
    {
        try{if(EventWaitHandle.TryOpenExisting(ListenPeer,out var peer))using(peer)peer.Set();}
        catch(Exception){Logger.WriteLine("Monitor switch pending · waiting for peer");}
    }
    private void SyncMonitorChoice()
    {
        if(IsDisposed || Disposing || listenWake==null)return;
        if((broadcast??systemProfile) is {} mix)ApplyMonitorChoice(mix,MonitorChoice());
#if !MIXER_DESKTOP
        else refreshCinema?.Invoke();
#endif
    }
    private bool MonitorChoice(bool? requested=null)
    {
        try{return ReadMonitorChoice(requested);}
        catch(Exception ex) when(ex is UnauthorizedAccessException or IOException or WaitHandleCannotBeOpenedException)
        { return false; }
    }
    private bool ReadMonitorChoice(bool? requested)
    {
        using var remote=listenSignal==null && EventWaitHandle.TryOpenExisting(ListenSignal,out var handle)?handle:null;
        var signal=listenSignal??remote;
        if(signal==null)return false;
        if(requested==true)signal.Set();
        if(requested==false)signal.Reset();
        return signal.WaitOne(0);
    }
    private bool speakerRequested;
    private void ApplyMonitorChoice(MixSnapshot mix,bool audience)
    {
        var current=broadcast??systemProfile??mix;
        if(current.Preview==audience && mix.Preview==audience)return;
        micMonitor?.ListenLevel(0);
        mix.Preview=current.Preview=audience;
        if(systemProfile!=null)systemProfile.Preview=audience;
        if((feeds??systemOnly) is {} router)router.SwitchListenerMix(audience,()=>{
            // Open the authorized listener in the same transition as the other
            // sources. No disk access, device scan or capture startup here.
            if(audience && speakerRequested)router.AllowSpeakerMic(true);
            UpdateFeedLevels(current,false);
        });
#if !MIXER_DESKTOP
        else{
            cinemaAudio?.ClearListener();
            refreshCinema?.Invoke();
        }
#endif
        if(!audience && (current.MutedBuses.GetValueOrDefault("Mic")&1)==0)
            micMonitor?.ListenLevel(current.Draft.GetValueOrDefault("Mic",.5f));
    }
    private MicStream? creatorMic;
    private System.Windows.Forms.Timer? feedTimer;
    private string feedNote="Waiting for routing";
    private long feedRevision;
    private bool changingFeeds;
    private Dictionary<int,string> feedKeys=new();
    private Dictionary<int,string> verifiedGroups=new();
    private Dictionary<int,int> feedParents=new();
    private Dictionary<int,MixerRouting.Pending> requestedRoutes=new();
    private MixSnapshot? broadcast;
    private static string? Identity(int pid)
    {
        try{using var p=System.Diagnostics.Process.GetProcessById(pid);return p.MainModule?.FileName?.ToUpperInvariant();}
        catch(Exception){return null;}
    }
    // Redirect assigned apps and recognized games. Journal before the Windows write,
    // restore on Stop, and retry on next attachment if the process exited.
    private readonly Dictionary<string,int> redirected=new();
    private const string PolicyJournal="wx_mix_originals";
    private sealed record Original(string? Device,string Target);
    private Dictionary<string,Original>? savedPolicy;
    private Dictionary<string,Original> Originals=>savedPolicy??=ReadOriginals();
    private static Dictionary<string,Original> ReadOriginals()
    {
        try{return System.Text.Json.JsonSerializer.Deserialize<Dictionary<string,Original>>(AppConfig.GetString(PolicyJournal,"{}"))??new();}
        catch(Exception){return new();}
    }
    private void Journal()=>AppConfig.Set(PolicyJournal,System.Text.Json.JsonSerializer.Serialize(Originals));
    private bool RestorePolicy(string path,int pid)
    {
        if(!Originals.TryGetValue(path,out var old))return true;
        if(Identity(pid)!=path || !MixerAppPolicy.TryGet(pid,out var actual))return false;
        if(actual==old.Target && !MixerAppPolicy.Set(pid,old.Device))return false;
        Originals.Remove(path);redirected.Remove(path);Journal();return true;
    }
    private bool ApplyPolicy(MixChannel c,string source)
    {
        if(c.Image==null || c.Pids is not { Length:>0 })return false;
#if !MIXER_DESKTOP
        // Revocation must not wait for the Windows endpoint transfer or profile flush.
        if(source!="Game" && recordingImage==c.Image)recording?.Stop();
#endif
        foreach(int pid in c.Pids)requestedRoutes.Remove(pid);
        // Do not continue sending samples from the old assignment while
        // Windows moves the app. The next scan owns all new policy requests.
        if(feeds!=null && broadcast!=null){
            var revoke=new HashSet<int>(c.Pids);
            foreach(var (pid,key) in feedKeys)
                if(key=="exe:"+c.Image)revoke.Add(pid);
            foreach(int pid in revoke.ToArray()){
                int ancestor=pid;
                while(feedParents.TryGetValue(ancestor,out ancestor) && ancestor>0 && revoke.Add(ancestor)){}
            }
            foreach(int pid in revoke)verifiedGroups.Remove(pid);
            feeds.HoldTrees(revoke);
        }
        // Hold aggregate sends before Windows starts moving the session.
        // A persisted preference does not prove a running app has moved.
        if(feeds!=null && systemPort!=null && c.Key.StartsWith("app:"+systemPort+":",StringComparison.Ordinal))
        {
            sharedSystem=null;
            feeds.SystemLevel(SharedSystemGain(broadcast??new MixSnapshot(),null));
        }
        if(source!="Solo" && feeds!=null)return true;
        foreach(int pid in c.Pids)
            if(Identity(pid)==c.Image && RestorePolicy(c.Image,pid))return true;
        return false;
    }
    private bool ApplyPolicyForProcess(string path,int pid,string target)
    {
        if(feeds==null || Identity(pid)!=path || !MixerAppPolicy.TryGet(pid,out var before))return false;
        if(Originals.TryGetValue(path,out var saved)){
            if(before!=saved.Target)return false;
            redirected[path]=pid;
            if(before==target)return true;
            if(!RestorePolicy(path,pid))return false;
            before=saved.Device;
        }
        if(before==target)return true;
        Originals[path]=new(before,target);Journal();
        if(Identity(pid)!=path || !MixerAppPolicy.Set(pid,target)){RestorePolicy(path,pid);return false;}
        redirected[path]=pid;return true;
    }
    private void StopFeeds()
    {
        playbackRetry.Cancel();recoverMix=null;
        ReleaseFeedResources();
    }
    private void ReleaseFeedResources()
    {
        pendingMicResume=null;
        feedRevision++;
        feeds?.SystemLevel(default);
        feeds?.InvalidateRoutes(_=>default,default);
        foreach(var pair in redirected.ToArray())try{RestorePolicy(pair.Key,pair.Value);}catch(Exception){Logger.WriteLine("Mixer policy restore pending");}
        redirected.Clear();
        listenSignal?.Dispose();
        listenSignal=null;
        feedTimer?.Dispose();
        feedTimer=null;
        creatorMic?.Dispose();
        creatorMic=null;
        if(feeds!=null)ReleaseSystem();
        feeds?.Dispose();
        feeds=null;
        if(broadcast!=null){if(broadcast.Preview)StopMicMonitor();broadcast.Preview=false;broadcast.MicSends=0;}
        personalPids.Clear();broadcast=null;
        feedKeys.Clear();verifiedGroups.Clear();feedParents.Clear();requestedRoutes.Clear();
#if !MIXER_DESKTOP
        captureConflicts=[];
#endif
        Disposed-=CloseFeeds;
        feedNote="Waiting for routing";
    }
    private void CloseFeeds(object? sender,EventArgs e)=>StopFeeds();

    private static readonly string[] StudioPorts=["Voicemeeter Input","Voicemeeter In 1","Voicemeeter In 2","Voicemeeter In 3"];
    private static bool StudioSource(string label)=>StudioPorts.Any(p=>CreatorFeeds.IsPort(label,p));
    private readonly HashSet<int> personalPids=new();
    private static FeedGain GainFor(MixSnapshot data,string name,bool personal=false)
    {
        int mask=data.MutedBuses.GetValueOrDefault(name);
        bool Enabled(int row)=>(name!="Mic" || (data.MicSends&(1<<row))!=0) &&
            !MixerMute.Silent(mask,row,data.Routes.GetValueOrDefault(name+"."+row,row==0 && name!="Mic"));
        float gain=Math.Clamp(data.Draft.GetValueOrDefault(name+".aud",.5f),0,1);
        float live=Enabled(1)?gain*Math.Clamp(data.Draft.GetValueOrDefault("Audience",1),0,1):0;
        float self=personal && Enabled(0)?Math.Clamp(data.Draft.GetValueOrDefault(name,name=="Cinema"?1f:.5f),0,1):0;
        return new(live,Enabled(3)?gain:0,Enabled(2)?gain:0,Enabled(4)?gain:0,Enabled(5)?gain:0,
            (personal || name=="Mic") && data.Preview?live:self);
    }
    // Loopback sums all streams before session notifications are delivered.
    // Even asleep or redirected apps may send a first packet to the default.
    private sealed class SystemSessions
    {
        internal readonly MixerRouting.Scan Routes=new();
        internal Dictionary<int,int> Parents=new();
        internal readonly Dictionary<int,(string Key,string? Path)> Active=new();
        internal readonly HashSet<int> Blocked=new();
        internal readonly HashSet<int> Duplicates=new();
        internal readonly HashSet<string> Automatic=new();
        internal bool Incomplete;
    }
    private SystemSessions? sharedSystem;
    private static FeedGain SharedSystemGain(MixSnapshot state,SystemSessions? sessions)
    {
        var requested=GainFor(state,"System",true);
        if(sessions==null || sessions.Incomplete)
            return new(0,0,Personal:state.Preview?0:requested.Personal);
        var allowed=requested;
        var possible=new HashSet<string>(state.Rules.Values);
        foreach(var (key,group) in state.Groups)
            if(key.StartsWith("app:") || key.StartsWith("exe:"))possible.Add(group);
        foreach(var (key,path) in sessions.Active.Values)
        {
            string name=path!=null && state.Rules.TryGetValue(path,out var rule)?rule:
                state.Groups.GetValueOrDefault(key,path!=null && sessions.Automatic.Contains(path)?"Game":"Solo");
            // While the app remains on this aggregate endpoint, permission
            // to send System is not permission to send the pending app.
            if(name is not ("System" or "Solo"))
                return default;
            possible.Add(name);
        }
        foreach(var name in possible)
        {
            if(name is "Solo" or "System")continue;
            var app=GainFor(state,name);
            allowed=new(app.Live>0?allowed.Live:0,app.Vod>0?allowed.Vod:0,app.Chat>0?allowed.Chat:0,
                app.Vod2>0?allowed.Vod2:0,app.Vod3>0?allowed.Vod3:0,allowed.Personal);
        }
        return state.Preview?allowed with {Personal=allowed.Live}:allowed;
    }
    [System.Runtime.InteropServices.DllImport("kernel32.dll",CharSet=System.Runtime.InteropServices.CharSet.Unicode)]
    private static extern uint QueryDosDevice(string drive,System.Text.StringBuilder target,int size);
    private static readonly Lazy<string?> enginePath=new(()=>{
        string directory=Environment.SystemDirectory;
        var buffer=new System.Text.StringBuilder(32768);
        return directory.Length>2 && QueryDosDevice(directory[..2],buffer,buffer.Capacity)>0
            ?buffer.ToString()+directory[2..]+@"\audiodg.exe":null;
    });
    // Windows hosts loopback in a protected audio engine. Its MainModule may
    // be inaccessible. Require the exact OS-provided endpoint and image path.
    private static bool IsEngineSession(string endpoint,string process,string session)
    {
        if(!process.Equals("audiodg",StringComparison.OrdinalIgnoreCase) || enginePath.Value is not {} path)return false;
        string prefix=endpoint+"|"+path+"%b";
        return session.StartsWith(prefix,StringComparison.OrdinalIgnoreCase) &&
            Guid.TryParseExact(session.AsSpan(prefix.Length),"B",out _);
    }
    private static void ReadSystemSessions(MMDeviceEnumerator system,string id,SystemSessions result)
    {
        using var device=system.GetDevice(id);
        var sessions=device.AudioSessionManager.Sessions;
        for(int i=0;i<sessions.Count;i++)
        try
        {
            using var session=sessions[i];
            if(session.IsSystemSoundsSession || session.State!=NAudio.CoreAudioApi.Interfaces.AudioSessionState.AudioSessionStateActive)continue;
            int pid=(int)session.GetProcessID;
            if(pid==Environment.ProcessId)continue;
            using var process=System.Diagnostics.Process.GetProcessById(pid);
            if(IsEngineSession(id,process.ProcessName,session.GetSessionIdentifier))continue;
            var path=Identity(pid);
            if(path==null){result.Incomplete=true;continue;}
            result.Active[pid]=("app:"+id+":"+process.ProcessName,path);
        }
        catch(Exception){result.Incomplete=true;}
    }
    private static Dictionary<int,FeedGain> DiscoverFeeds(MixSnapshot snapshot,bool chat,string vod,Dictionary<int,string> keys,HashSet<int> local,string? systemId,SystemSessions shared)
    {
        var result=new Dictionary<int,FeedGain>();
        var observed=new HashSet<int>();
        using var system=new MMDeviceEnumerator();
        if(systemId!=null)ReadSystemSessions(system,systemId,shared);
        var devices=system.EnumerateAudioEndPoints(DataFlow.Render,DeviceState.Active);
        foreach(var device in devices)
        using(device)shared.Routes.AddPort(MixerSystemEndpoint.Identify(device.DeviceFriendlyName,device.FriendlyName),device.ID);
        foreach(var device in devices)
        using(device)
        {
            bool reserved=device.ID==systemId || new[]{CreatorFeeds.Vod2Device,CreatorFeeds.Vod3Device,CreatorFeeds.ChatDevice,CreatorFeeds.LiveDevice,vod}
                .Any(p=>CreatorFeeds.IsPort(device.FriendlyName,p));
            var sessions=device.AudioSessionManager.Sessions;
            for(int i=0;i<sessions.Count;i++)
            try
            {
                using var session=sessions[i];
                int pid=(int)session.GetProcessID;
                if(pid>0)observed.Add(pid);
                if(session.State!=NAudio.CoreAudioApi.Interfaces.AudioSessionState.AudioSessionStateActive)continue;
                if(pid==Environment.ProcessId)continue;
                // The independent watchdog checks for occupied outputs.
                // Never recapture a destination.
                if(pid>0)shared.Routes.Observe(pid,device.ID);
                string? label;
                try{label=MixerSessionName(session);}catch(ArgumentException){continue;}
                if(label==null || label.StartsWith("Streamlabs",StringComparison.OrdinalIgnoreCase) || label=="obs64")continue;
                string? exe=Identity(pid);
                // Only the worker copy receives a default. Never serialize auto assignments.
                if(exe!=null && !snapshot.Rules.ContainsKey(exe)){
                    string? assigned=GameCaptureRouting.Override(snapshot.Rules,snapshot.Groups,exe) ??
                        snapshot.Groups.GetValueOrDefault(MixerRouting.SessionKey(device.ID,label,exe));
                    if(assigned!=null)snapshot.Rules[exe]=assigned;
                    else if(RecognizedGame(exe,pid)){
                        snapshot.Rules[exe]="Game";
                        shared.Automatic.Add(exe);
                    }
                }
                if(exe==null || !snapshot.Rules.TryGetValue(exe,out var name)){
                    if(snapshot.Groups.ContainsKey("app:"+device.ID+":"+label) ||
                        exe==null && snapshot.Rules.Any(rule=>string.Equals(Path.GetFileNameWithoutExtension(rule.Key),label,StringComparison.OrdinalIgnoreCase)))
                        shared.Routes.Unidentified=true;
                    continue;
                }
                if(name=="Solo")continue;
                if(reserved && device.ID!=systemId){shared.Routes.Reject(pid);continue;}
                if(!shared.Routes.Confirm(pid,exe,name,session.GetSessionInstanceIdentifier,device.ID))continue;
                if(reserved || shared.Active.ContainsKey(pid))continue;
                string key="exe:"+exe;
                snapshot.Groups[key]=name;
                // Process loopback cannot distinguish two endpoints owned by one PID.
                if(keys.TryGetValue(pid,out var previous) && snapshot.Groups[previous]!=name)
                    throw new InvalidOperationException("Conflicting assignments");
                keys[pid]=key;
                bool personal=StudioSource(device.FriendlyName);
                if(personal)local.Add(pid);
                var gain=GainFor(snapshot,name,personal);
                if(!chat)gain=gain with {Chat=0};
                if(result.TryGetValue(pid,out var other) && gain!=other){
                    // Endpoint moves can briefly expose both sessions. Do not duplicate Personal.
                    local.Remove(pid);gain=gain with {Personal=0};
                }
                if(gain!=default)result[pid]=gain;
            }
            // A process can exit after Sessions.Count or lose access during inspection.
            // Propagate hardware failures so the retry clock can reopen invalid streams.
            catch(System.Runtime.InteropServices.COMException ex) when(!MixerRetry.DeviceFault(ex)){}
            catch(System.ComponentModel.Win32Exception){}
            catch(ArgumentException){}
            catch(ObjectDisposedException){}
        }
        foreach(int pid in keys.Keys.Where(shared.Routes.Held).ToArray()){
            result.Remove(pid);keys.Remove(pid);local.Remove(pid);
        }
        if(result.Count!=0)
        {
            var groups=keys.ToDictionary(k=>k.Key,k=>snapshot.Groups[k.Value]);
            var images=new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            foreach(var path in snapshot.Rules.Keys)images.Add(Path.GetFileName(path));
            var assigned=new HashSet<int>();
            var parents=MixerTrees.Parents(images,assigned);
            shared.Parents=parents;
            foreach(int pid in assigned)
            {
                if(observed.Contains(pid))continue;
                // A dormant helper of the same executable is covered by the
                // parent's route. A different assigned child must be isolated.
                int ancestor=pid;
                var seen=new HashSet<int>{pid};
                while(parents.TryGetValue(ancestor,out ancestor) && ancestor>0 && seen.Add(ancestor))
                {
                    if(!groups.TryGetValue(ancestor,out var assignedGroup))continue;
                    if(Identity(pid) is not string exe || !snapshot.Rules.TryGetValue(exe,out var rule) || rule!=assignedGroup)
                        observed.Add(pid);
                    break;
                }
            }
            MixerTrees.Resolve(parents,groups,observed,shared.Blocked,shared.Duplicates);
            foreach(int pid in shared.Duplicates)result.Remove(pid);
            foreach(int pid in shared.Blocked)
            {
                result.Remove(pid);
            }
        }
        return result;
    }
    private FeedGain RequestedMic(MixSnapshot state)=>privacy?.Held==true?default:GainFor(state,"Mic");
    private void ReconcileMic(CreatorFeeds current,MixSnapshot state)
    {
        if(creatorMic?.Failed==true){state.MicSends=0;current.MicLevel(default);creatorMic.Dispose();creatorMic=null;}
        var micGain=RequestedMic(state);
        if(!current.HasChat)micGain=micGain with { Chat=0 };
        current.MicLevel(micGain);
        if(micGain==default){creatorMic?.Dispose();creatorMic=null;}
        else if(creatorMic==null)
        try{
            using var devices=new MMDeviceEnumerator();
            if(filterInput==null)throw new InvalidOperationException("No microphone");
            using var input=devices.GetDevice(filterInput);
            if(!IsMic(input))throw new InvalidOperationException();
            creatorMic=new MicStream();
            creatorMic.Cleaner.Heavy=HeavyFilter();
            creatorMic.Start(input,null,current.Voice);
        }catch(Exception ex){if(MixerRetry.Exclusive(ex))ExclusiveWarning();state.MicSends=0;current.MicLevel(default);creatorMic?.Dispose();creatorMic=null;Logger.WriteLine("Mic unavailable · other sends retained");}
    }
    private async void RefreshFeeds()
    {
        if(feeds is not {} current || broadcast is not {} state || changingFeeds)return;
        changingFeeds=true;
        long revision=feedRevision;
        try
        {
            if(current.Fault)throw new InvalidOperationException();
            ReconcileMic(current,state);
            var snapshot=new MixSnapshot { Rules=new(state.Rules),Groups=new(state.Groups),Draft=new(state.Draft),Routes=new(state.Routes),MutedBuses=new(state.MutedBuses),Preview=state.Preview };
            var keys=new Dictionary<int,string>();
            long version=current.Version;
            var local=new HashSet<int>();
            // Active outputs must discover the first game even with no saved rules.
            var selectedSystem=systemPort;
            var observed=new SystemSessions();
            var desired=await MixerWorker.Run(()=>DiscoverFeeds(snapshot,current.HasChat,current.VodEndpoint,keys,local,selectedSystem,observed));
            if(feeds!=current)return;
#if !MIXER_DESKTOP
            captureConflicts=new HashSet<int>(observed.Routes.Conflicts.Concat(observed.Routes.Waiting.Keys).Concat(observed.Blocked));
#endif
            var rejected=new HashSet<int>(feedKeys.Keys.Where(observed.Routes.Held));
            if(rejected.Count>0){
                current.HoldTrees(rejected);
                foreach(int pid in rejected)verifiedGroups.Remove(pid);
            }
            // A stale scan cannot grant a route. It can still revoke unsafe
            // sends immediately, even while a fader changes every frame.
            if(observed.Blocked.Count>0)
            {
                protectedTrees.UnionWith(observed.Blocked);
                current.HoldTrees(observed.Blocked);
                feedNote="App sends held · Overlapping process trees";
            }
            if(current.OutputConflict)feedNote="External sends paused · Check mix outputs and restart routing";
            if(revision!=feedRevision || selectedSystem!=systemPort)return;
            bool held=false;
            if(selectedSystem!=null)
            {
                sharedSystem=observed;
                var safe=SharedSystemGain(state,observed);
                current.SystemLevel(safe);
                held=safe!=GainFor(state,"System",true);
            }
            var pending=observed.Routes.Waiting;
            foreach(var (pid,move) in pending)
            {
                if(move.Destination==null || observed.Routes.Conflicts.Contains(pid) ||
                    requestedRoutes.GetValueOrDefault(pid)==move)continue;
                if(!ApplyPolicyForProcess(move.Image,pid,move.Destination))
                    Logger.WriteLine("Windows app route not applied. Sends held.");
            }
            requestedRoutes=pending.Where(p=>!observed.Routes.Conflicts.Contains(p.Key)).ToDictionary();
            protectedTrees=observed.Blocked;
            feedParents=observed.Parents;
            automaticFeedImages=observed.Automatic;
            verifiedGroups=keys.ToDictionary(k=>k.Key,k=>snapshot.Groups[k.Value]);
            feedKeys=keys;personalPids.Clear();personalPids.UnionWith(local);
            await MixerWorker.Run<Task>(()=>current.Update(desired,version)).Unwrap().WaitAsync(TimeSpan.FromSeconds(4));
            if(feeds==current && !current.Fault)playbackRetry.Cancel();
            if(feeds==current)
            {
                bool Pending(int row)=>snapshot.Routes.Any(r=>r.Value && r.Key.EndsWith("."+row,StringComparison.Ordinal));
                feedNote=current.OutputConflict?"External sends paused · Check for apps using mix outputs, then restart outputs":
                    observed.Routes.Unidentified?"Route pending · Check app permissions and reassign":
                    pending.Count>0 || observed.Routes.HasConflicts?"Route pending · Check playback device and restart the app":
                    protectedTrees.Count>0?"App sends held · Overlapping process trees":
                    held?"System sends limited · An app rule excludes a shared destination":
                    !current.HasVod && Pending(3)?"VOD 1 unavailable · Check VAIO3 on Potato":
                    (!current.HasVod2 && Pending(4) || !current.HasVod3 && Pending(5))?"VOD unavailable · Check In 4 and In 5 on Potato":
                    !current.HasChat && Pending(2)?"Chat unavailable · Check VB-CABLE":
                    keys.Keys.Any(pid=>!local.Contains(pid))?"Direct audio detected · Personal gain may affect capture":
                    current.Count==0 && creatorMic==null?"Routing live · Waiting for apps":
                    $"Feeds on · {current.Count} app sessions · Mic "+(creatorMic==null?"off":"on");
            }
        }
        catch(Exception ex)
        {
            if(feeds==current)
            {
                RestartOutputs(state,ex);
                Logger.WriteLine("Creator outputs: "+ex.GetType().Name);
            }
        }
        finally
        {
            changingFeeds=false;
            if(feeds!=null && revision!=feedRevision)RefreshFeeds();
        }
    }
    private HashSet<string> automaticFeedImages=new();
    private HashSet<int> protectedTrees=new();
    private void EnforceMicMute(int micMask)
    {
        if((micMask&1)!=0 && micMonitor!=null)StopMicMonitor();
        if(voiceFilter!=null && MixerMute.BlockFilter(micMask,filterMask))StopVoice();
    }
    private void ChangeFeeds(MixSnapshot state)=>UpdateFeedLevels(state,true);
    private void UpdateFeedLevels(MixSnapshot state,bool discover)
    {
        EnforceMicMute(state.MutedBuses.GetValueOrDefault("Mic"));
        systemProfile=state;
#if !MIXER_DESKTOP
        if(discover)liveCaptureRules=new(state.Rules,StringComparer.OrdinalIgnoreCase);
        refreshCinema?.Invoke();
#endif
        if(recoverMix!=null)recoverMix=state;
        if(SystemActive)(systemOnly??feeds)?.SystemLevel(SharedSystemGain(state,sharedSystem));
        if(feeds==null)return;
        feeds.InvalidateRoutes(pid=>{
            if(!feedKeys.TryGetValue(pid,out var key))return default;
            string? name=GameCaptureRouting.Override(state.Rules,state.Groups,key[4..]) ??
                (automaticFeedImages.Contains(key[4..])?"Game":null);
            if(name==null ||
               verifiedGroups.GetValueOrDefault(pid)!=name || name=="Solo" || protectedTrees.Contains(pid))return default;
            var gain=GainFor(state,name,personalPids.Contains(pid));
            return gain;
        },RequestedMic(state));
        // Opening a send is independent of app discovery and pointer state.
        // Listener switches reuse the current stream and never start capture.
        if(discover)ReconcileMic(feeds,state);
        broadcast=state;feedRevision++;
        // Gain changes already reached the live taps. Coalesce session discovery while dragging.
        if(discover && Control.MouseButtons==MouseButtons.None)RefreshFeeds();
    }
    private MicResume? pendingMicResume;
    private long nextMicResume;
    private void RetrySavedMic()
    {
        if(pendingMicResume is not {} expected || broadcast is not {} state ||
           Environment.TickCount64<nextMicResume)return;
        nextMicResume=Environment.TickCount64+5000;
        if(!expected.CanRetry(MicResume.Parse(MixerProfileStore.User.Read("wx_mic_resume","")),
            state.MutedBuses.GetValueOrDefault("Mic"),creatorMic!=null || state.MicSends!=0 || sleeping || routingPaused || privacy.Held)){
            pendingMicResume=null;
            return;
        }
        RestoreSavedMic(state,expected);
        if(state.MicSends!=0){
            ChangeFeeds(state);
            if(creatorMic!=null)pendingMicResume=null;
        }
    }
    private void RestoreSavedMic(MixSnapshot state,MicResume? expected=null)
    {
        if (routingPaused || sleeping || privacy?.Held == true || feeds == null || feeds.OutputConflict ||
            state.MutedBuses.GetValueOrDefault("Mic") == 63 || creatorMic != null) return;
        try
        {
            var choice = MicResume.Parse(MixerProfileStore.User.Read("wx_mic_resume", ""));
            if (choice == null || choice.Sends == 0 || expected!=null && choice!=expected) return;
            using var devices = new MMDeviceEnumerator();
            var preference=MixerProfileStore.User.Read("wx_mic_device",preferredMic??"");
            var selected = ResolveMic(devices, preference);
            if (selected == null || filterInput != null && filterInput != selected &&
                (expected==null || micMonitor!=null || voiceFilter!=null)) return;
            using var input = devices.GetDevice(selected);
            int routes = 0;
            for (int row = 1; row <= 5; row++)
                if (state.Routes.GetValueOrDefault("Mic." + row)) routes |= 1 << row;
            int approved = choice.Allowed(selected, preference, routes, state.MutedBuses.GetValueOrDefault("Mic"),
                input.State != DeviceState.Active || !IsMic(input) || input.AudioEndpointVolume.Mute);
            if (approved == 0) return;
            filterInput = selected;
            state.MicSends |= approved;
            Logger.WriteLine("Mixer restored explicit sends for selected microphone");
        }
        catch (Exception ex) { Logger.WriteLine("Saved microphone unavailable: " + ex.GetType().Name); }
    }

    private void ToggleFeeds(MixSnapshot state)
    {
        if(feeds!=null || sleeping || IsDisposed || Disposing ||
           playbackRetry.Pending && !playbackRetry.Ready(Environment.TickCount64))return;
        ReleaseSystem();
        try
        {
            feeds=new CreatorFeeds();
            if(voiceFilter!=null && filterOutput!=null)throw new InvalidOperationException("Filter busy");
            using var system=new MMDeviceEnumerator();
            var listener=ListeningId(system,state)??throw new InvalidOperationException("Use dedicated outputs");
            using var device=system.GetDevice(listener);
            if(!device.FriendlyName.Contains("VB-Audio",StringComparison.OrdinalIgnoreCase)){
                if(state.UseB)state.ListenerB??=listener;else state.ListenerA??=listener;
                feeds.Open(listener);
            }else throw new InvalidOperationException("Use dedicated outputs");
            Disposed+=CloseFeeds;
            listenSignal=new EventWaitHandle(false,EventResetMode.ManualReset,ListenSignal);
            listenSignal.Reset();
            state.Preview=false;
            feedTimer=new(){Interval=950};
            feedTimer.Tick+=(_,_)=>{
                RetrySavedMic();
                if(broadcast!=null)ApplyMonitorChoice(broadcast,MonitorChoice());
                RefreshFeeds();
            };
            feedTimer.Start();
            recoverMix=null;
            feedNote="Starting outputs…";
            broadcast=state;CheckSystemPort();
            var consent=MicResume.Parse(MixerProfileStore.User.Read("wx_mic_resume",""));
            pendingMicResume=consent?.CanRetry(consent,state.MutedBuses.GetValueOrDefault("Mic"),privacy.Held)==true?consent:null;
            nextMicResume=Environment.TickCount64+5000;
            RestoreSavedMic(state,consent);
            ChangeFeeds(state);
            if(creatorMic!=null)pendingMicResume=null;
        }
        catch(Exception ex)
        {
            if(feeds?.ExclusiveBusy==true || MixerRetry.Exclusive(ex) || recoverMix!=null ||
               ex.Message=="Listening device unavailable" || ex.HResult==unchecked((int)0x88890004))
            {
                RestartOutputs(state,ex);return;
            }
            StopFeeds();
            feedNote=ex.Message switch
            {
                "Filter busy"=>"Stop the separate microphone relay before starting outputs",
                "Another mixer is using the outputs"=>"Routing is active in the other WinXotic mixer",
                "Output already in use"=>"Off · Another app is sending audio to a dedicated output",
                "Use dedicated outputs"=>"Off · Choose speakers or headphones under Assignments",
                _=>"Routing unavailable · Check Audio setup"
            };
            Logger.WriteLine("Opening creator outputs: "+ex.GetType().Name);
        }
    }
}
