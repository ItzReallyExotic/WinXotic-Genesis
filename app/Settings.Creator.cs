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
    private void ApplyMonitorChoice(MixSnapshot mix,bool audience)
    {
        if(mix.Preview==audience)return;
        mix.Preview=audience;
        micMonitor?.ListenLevel(audience?0:mix.Draft.GetValueOrDefault("Mic",.5f));
        if(feeds!=null)ChangeFeeds(mix);
    }
    private MicStream? creatorMic;
    private System.Windows.Forms.Timer? feedTimer;
    private string feedNote="Waiting for routing";
    private long feedRevision;
    private bool changingFeeds;
    private Dictionary<int,string> feedKeys=new();
    private MixSnapshot? broadcast;
    private static string? Identity(int pid)
    {
        try{using var p=System.Diagnostics.Process.GetProcessById(pid);return p.MainModule?.FileName?.ToUpperInvariant();}
        catch(Exception){return null;}
    }
    // Only redirect explicitly assigned apps. Journal before the Windows write,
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
        // Hold aggregate sends before Windows starts moving the session.
        // A persisted preference does not prove a running app has moved.
        if(feeds!=null && systemPort!=null && c.Key.StartsWith("app:"+systemPort+":",StringComparison.Ordinal))
        {
            sharedSystem=null;
            feeds.SystemLevel(SharedSystemGain(broadcast??new MixSnapshot(),null));
        }
        if(c.Pids is not {Length:>0})return false;
        int pid=c.Pids[0];
        if(Identity(pid) is not string path)return false;
        return ApplyPolicyForProcess(path,pid,source);
    }
    private bool ApplyPolicyForProcess(string path,int pid,string source)
    {
        if(Identity(pid)!=path)return false;
        if(source=="Solo"||feeds==null)return RestorePolicy(path,pid);
        int port=source switch{"System"=>0,"Game"=>1,"Chat"=>2,_=>3};
        using var devices=new MMDeviceEnumerator();
        string? target=null;
        foreach(var d in devices.EnumerateAudioEndPoints(DataFlow.Render,DeviceState.Active))
        using(d)if(CreatorFeeds.IsPort(d.FriendlyName,StudioPorts[port])
            && StudioPorts[port]!=feeds.VodEndpoint)target=d.ID;
        if(target==null || !MixerAppPolicy.TryGet(pid,out var before))return false;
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
        feedKeys.Clear();
        Disposed-=CloseFeeds;
        feedNote="Waiting for routing";
    }
    private void CloseFeeds(object? sender,EventArgs e)=>StopFeeds();

    private static readonly string[] StudioPorts=["Voicemeeter Input","Voicemeeter In 1","Voicemeeter In 2","Voicemeeter In 3"];
    private static bool StudioSource(string label)=>StudioPorts.Any(p=>CreatorFeeds.IsPort(label,p));
    private readonly HashSet<int> personalPids=new();
    private static FeedGain GainFor(MixSnapshot data,string name,bool personal=false)
    {
        bool Enabled(int row)=>(name!="Mic" || (data.MicSends&(1<<row))!=0) && data.Routes.GetValueOrDefault(name+"."+row,row==0 && name!="Mic")
            && (data.MutedBuses.GetValueOrDefault(name)&(1<<row))==0;
        float gain=Math.Clamp(data.Draft.GetValueOrDefault(name+".aud",.5f),0,1);
        float live=Enabled(1)?gain*Math.Clamp(data.Draft.GetValueOrDefault("Audience",1),0,1):0;
        float self=personal && Enabled(0)?Math.Clamp(data.Draft.GetValueOrDefault(name,.5f),0,1):0;
        return new(live,Enabled(3)?gain:0,Enabled(2)?gain:0,Enabled(4)?gain:0,Enabled(5)?gain:0,
            (personal || name=="Mic") && data.Preview?live:self);
    }
    // Loopback sums all streams before session notifications are delivered.
    // Even asleep or redirected apps may send a first packet to the default.
    private sealed class SystemSessions
    {
        internal readonly Dictionary<int,(string Key,string? Path)> Active=new();
        internal readonly HashSet<int> Blocked=new();
        internal readonly HashSet<int> Duplicates=new();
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
                state.Groups.GetValueOrDefault(key,"Solo");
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
            var path=Identity(pid);
            if(path==null){result.Incomplete=true;continue;}
            using var process=System.Diagnostics.Process.GetProcessById(pid);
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
        foreach(var device in system.EnumerateAudioEndPoints(DataFlow.Render,DeviceState.Active))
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
                if(reserved || shared.Active.ContainsKey(pid))continue;
                string? label;
                try{label=MixerSessionName(session);}catch(ArgumentException){continue;}
                if(label==null || label.StartsWith("Streamlabs",StringComparison.OrdinalIgnoreCase) || label=="obs64")continue;
                string key="app:"+device.ID+":"+label;
                if(snapshot.Rules.Count>0 && Identity(pid) is string exe && snapshot.Rules.TryGetValue(exe,out var savedGroup)){
                    key="exe:"+exe;
                    snapshot.Groups[key]=savedGroup;
                }
                else if(snapshot.Groups.ContainsKey(key) && snapshot.Rules.Any(rule=>string.Equals(System.IO.Path.GetFileNameWithoutExtension(rule.Key),label,StringComparison.OrdinalIgnoreCase)))continue;
                if(!snapshot.Groups.TryGetValue(key,out var name) || name=="Solo")continue;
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
        if(result.Count!=0)
        {
            var groups=keys.ToDictionary(k=>k.Key,k=>snapshot.Groups[k.Value]);
            var images=new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            foreach(var path in snapshot.Rules.Keys)images.Add(Path.GetFileName(path));
            var assigned=new HashSet<int>();
            var parents=MixerTrees.Parents(images,assigned);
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
                if(!result.TryGetValue(pid,out var current))continue;
                if(snapshot.Preview || current.Personal==0)result.Remove(pid);
                else result[pid]=new(0,0,Personal:current.Personal);
            }
        }
        return result;
    }
    private async void RefreshFeeds()
    {
        if(feeds is not {} current || broadcast is not {} state || changingFeeds)return;
        changingFeeds=true;
        long revision=feedRevision;
        try
        {
            if(current.Fault)throw new InvalidOperationException();
            if(creatorMic?.Failed==true){state.MicSends=0;current.MicLevel(default);creatorMic.Dispose();creatorMic=null;}
            var micGain=GainFor(state,"Mic");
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
            var snapshot=new MixSnapshot { Rules=new(state.Rules),Groups=new(state.Groups),Draft=new(state.Draft),Routes=new(state.Routes),MutedBuses=new(state.MutedBuses),Preview=state.Preview };
            var keys=new Dictionary<int,string>();
            long version=current.Version;
            var local=new HashSet<int>();
            bool routed=NeedsAppRouting(snapshot);
            var selectedSystem=systemPort;
            var observed=new SystemSessions();
            var desired=routed || selectedSystem!=null?await MixerWorker.Run(()=>DiscoverFeeds(snapshot,current.HasChat,current.VodEndpoint,keys,local,selectedSystem,observed)):new Dictionary<int,FeedGain>();
            if(feeds!=current)return;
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
                var prior=sharedSystem;
                sharedSystem=observed;
                var safe=SharedSystemGain(state,observed);
                current.SystemLevel(safe);
                held=safe!=GainFor(state,"System",true);
                foreach(var (pid,app) in observed.Active)
                {
                    if(app.Path==null || !state.Rules.TryGetValue(app.Path,out var rule) ||
                        rule is "Solo" or "System" || prior?.Active.GetValueOrDefault(pid).Path==app.Path)continue;
                    // Retry once when a saved app first appears on the default.
                    // Keep the guard until a later scan verifies it actually left.
                    if(!ApplyPolicyForProcess(app.Path,pid,rule))Logger.WriteLine("App still on shared System");
                }
            }
            foreach(var (pid,key) in keys){
                if(key.StartsWith("exe:") && state.Rules.TryGetValue(key[4..],out var savedGroup))state.Groups[key]=savedGroup;
                if(!key.StartsWith("exe:") || local.Contains(pid) || feedKeys.GetValueOrDefault(pid)==key)continue;
                if(!ApplyPolicyForProcess(key[4..],pid,state.Groups[key]))Logger.WriteLine("Direct playback remains active");
            }
            protectedTrees=observed.Blocked;
            feedKeys=keys;personalPids.Clear();personalPids.UnionWith(local);
            await MixerWorker.Run<Task>(()=>current.Update(desired,version)).Unwrap().WaitAsync(TimeSpan.FromSeconds(4));
            if(feeds==current && !current.Fault)playbackRetry.Cancel();
            if(feeds==current)
            {
                bool Pending(int row)=>snapshot.Routes.Any(r=>r.Value && r.Key.EndsWith("."+row,StringComparison.Ordinal));
                feedNote=current.OutputConflict?"External sends paused · Check for apps using mix outputs, then restart outputs":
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
    private HashSet<int> protectedTrees=new();
    private void ChangeFeeds(MixSnapshot state)
    {
        systemProfile=state;
        if(recoverMix!=null)recoverMix=state;
        if(SystemActive)(systemOnly??feeds)?.SystemLevel(SharedSystemGain(state,sharedSystem));
        if(feeds==null)return;
        feeds.InvalidateRoutes(pid=>{
            if(!feedKeys.TryGetValue(pid,out var key) || !state.Groups.TryGetValue(key,out var name) || name=="Solo")return default;
            var gain=GainFor(state,name,personalPids.Contains(pid));
            return protectedTrees.Contains(pid)?new(0,0,Personal:state.Preview?0:gain.Personal):gain;
        },GainFor(state,"Mic"));
        broadcast=state;feedRevision++;
        // Gain changes already reached the live taps. Coalesce session discovery while dragging.
        if(Control.MouseButtons==MouseButtons.None)RefreshFeeds();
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
                if(broadcast!=null)ApplyMonitorChoice(broadcast,MonitorChoice());
                RefreshFeeds();
            };
            feedTimer.Start();
            recoverMix=null;
            feedNote="Starting outputs…";
            broadcast=state;CheckSystemPort();
            ChangeFeeds(state);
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
