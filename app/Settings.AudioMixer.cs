using GHelper.UI;
using NAudio.CoreAudioApi;
using System.Diagnostics;
using System.Text.Json;

namespace GHelper;

public partial class SettingsForm
{
    private TrackBar? cinemaGain=null;
#if !MIXER_DESKTOP
    private int cinemaRestore = 60;
#endif
    private sealed record MixChannel(string Key, string Name, Func<float> Read, Action<float> Write,
        Func<bool> Muted, Action<bool> Mute, Func<float> Peak,int[]? Pids=null,bool VirtualSource=false,Action<bool>? Exclude=null)
    {
        public string? Image { get; init; }
        public bool AutomaticGame {get;init;}
        public int Port { get; init; } = -1;
    }
    private sealed record MixValue(float Gain, bool Muted);
    private sealed class MixSnapshot : System.Text.Json.Serialization.IJsonOnDeserialized
    {
        public int EncoderStep {get;set;}=1;
        public bool Accelerate {get;set;}
        public void OnDeserialized()
        {
            EncoderStep=Math.Clamp(EncoderStep,1,5);
            foreach(var map in new[]{Draft,LinkOffsets})
                if(map!=null)foreach(var (key,value) in map)
                    if(float.IsFinite(value)&&Math.Abs(value)<=1)
                        map[key]=MathF.Round(value*100,MidpointRounding.AwayFromZero)/100;
        }
        public Guid MuteRevision {get;set;}
        public string? PreferredPlayback {get;set;}
        public string? PreferredComms {get;set;}
        public string? ListenerA {get;set;}
        public string? ListenerB {get;set;}
        public bool UseB {get;set;}
        public bool LockDefaults {get;set;}
        public Dictionary<string,int> MutedBuses {get;set;}=new();
        public int? MicBeforeMute {get;set;}
        public Dictionary<string,string> Labels {get;set;}=new();
        public Dictionary<string,int> Accents {get;set;}=new();
        public Dictionary<string,int> Leds {get;set;}=new();
        public Dictionary<string,int> Symbols {get;set;}=new();
        public Dictionary<string,string> Rules {get;set;}=new();
        // A saved routing plan must never open a different physical microphone on startup.
        [System.Text.Json.Serialization.JsonIgnore] public int MicSends {get;set;}
        [System.Text.Json.Serialization.JsonIgnore] public bool Preview {get;set;}
        public List<string> StripOrder { get; set; } = new();
        public int MicFloorDb { get; set; } = -42;
        public HashSet<string> Extras { get; set; } = new() { "Game" };
        public Dictionary<string,bool> Routes { get; set; } = new();
        public Dictionary<string,float> Draft { get; set; } = new();
        public Dictionary<string,float> LinkOffsets { get; set; } = new();
        public HashSet<string> Unlinked { get; set; } = new();
        public Dictionary<string,int> Modes { get; set; } = new();
        public Dictionary<string,MixValue> Levels { get; set; } = new();
        public Dictionary<string,string> Groups { get; set; } = new();
        public List<string> Pins { get; set; } = new();
        public Dictionary<string,string> Names { get; set; } = new();
    }

    // Exactly one live output owner. Wake the other process without polling
    // the profile on the audio thread, even if it has never shown its desk.
#if MIXER_DESKTOP
    private const string MuteInbox=@"Local\WinXotic.Mute.Desktop",MutePeer=@"Local\WinXotic.Mute.Genesis";
#else
    private const string MuteInbox=@"Local\WinXotic.Mute.Genesis",MutePeer=@"Local\WinXotic.Mute.Desktop";
#endif
    private static string AckName(Guid revision)=>@"Local\WinXotic.Mute.Ack."+revision.ToString("N");
    private EventWaitHandle? muteWake;
    private RegisteredWaitHandle? muteWait;
    private int muteScheduled;
    private void StartMuteWatch()
    {
        try{
            muteWake=new(false,EventResetMode.AutoReset,MuteInbox);
            muteWait=ThreadPool.RegisterWaitForSingleObject(muteWake,(_,_)=>{
                if(Interlocked.Exchange(ref muteScheduled,1)!=0)return;
                try{BeginInvoke((Action)ReceiveMute);}
                catch(InvalidOperationException){Interlocked.Exchange(ref muteScheduled,0);}
            },null,Timeout.Infinite,false);
        }catch(Exception){Logger.WriteLine("Mixer mute notifications unavailable");}
    }
    private void EndMuteWatch()
    {
        muteWait?.Unregister(null);muteWait=null;
        muteWake?.Dispose();muteWake=null;
    }
    private static void ApplyMuteRevision(MixSnapshot current,MixSnapshot saved)
    {
        current.MutedBuses=new(saved.MutedBuses);
        current.MicBeforeMute=saved.MicBeforeMute;
        current.Routes=new(saved.Routes);
        current.MuteRevision=saved.MuteRevision;
        // Permissions are local. A remote profile can revoke, never grant.
        for(int row=1;row<=5;row++)
            if(!saved.Routes.GetValueOrDefault("Mic."+row))current.MicSends&=~(1<<row);
    }
    private static void ConfirmMute(Guid revision)
    {
        if(EventWaitHandle.TryOpenExisting(AckName(revision),out var ack))using(ack)ack.Set();
    }
    private void ReceiveMute()
    {
        Interlocked.Exchange(ref muteScheduled,0);
        if(muteWake==null || IsDisposed || Disposing)return;
        try{
            var json=MixerProfileStore.User.Read("wx_mix_0","null");
            if(!ValidMixerProfile(json) || JsonSerializer.Deserialize<MixSnapshot>(json) is not {} saved ||
               saved.MuteRevision==Guid.Empty)return;
            var owner=feeds;
            bool relay=relayLease!=null;
            var current=broadcast??systemProfile;
            if(current!=null){
                ApplyMuteRevision(current,saved);
                if(privacy.Held)current.MutedBuses["Mic"]=63;
            }
            EnforceMicMute(saved.MutedBuses.GetValueOrDefault("Mic"));
            if(owner!=null && broadcast!=null){
                ChangeFeeds(broadcast);
                if(feeds==owner && !owner.Fault)ConfirmMute(saved.MuteRevision);
            }else if(relay)ConfirmMute(saved.MuteRevision);
        }catch(Exception){Logger.WriteLine("Remote mute pending · check audio output owner");}
    }
    internal static bool ValidMixerProfile(string json)
    {
        try
        {
            var data=JsonSerializer.Deserialize<MixSnapshot>(json);
            return data is { MutedBuses:not null,Labels:not null,Accents:not null,Leds:not null,
                Symbols:not null,Rules:not null,Levels:not null,Groups:not null,Pins:not null,
                Names:not null,Extras:not null,Routes:not null,Draft:not null,Modes:not null,
                StripOrder:not null,Unlinked:not null,LinkOffsets:not null }
                && data.LinkOffsets.Values.All(v=>float.IsFinite(v) && Math.Abs(v)<=1)
                && data.Draft.Values.All(v=>float.IsFinite(v) && v>=0 && v<=1)
                && data.Levels.Values.All(v=>v!=null && float.IsFinite(v.Gain) && v.Gain is >=0 and <=1)
                && data.Modes.Values.All(v=>v is >=0 and <=4)
                && data.MutedBuses.Values.All(v=>v is >=0 and <=63)
                && data.MicBeforeMute is null or >=0 and <63
                && data.Symbols.Values.All(v=>Enum.IsDefined((HudGlyph)v))
                && !data.Extras.Any(string.IsNullOrWhiteSpace)
                && !data.Unlinked.Any(string.IsNullOrWhiteSpace)
                && !data.Pins.Any(string.IsNullOrWhiteSpace)
                && !data.Labels.Values.Any(string.IsNullOrWhiteSpace)
                && !data.Names.Values.Any(v=>v==null)
                && !data.StripOrder.Any(string.IsNullOrWhiteSpace)
                && !data.Groups.Values.Any(string.IsNullOrWhiteSpace)
                && !data.Rules.Values.Any(string.IsNullOrWhiteSpace);
        }
        catch(JsonException){return false;}
    }

    private static readonly HashSet<string> MixerInfrastructure = new(StringComparer.OrdinalIgnoreCase)
    {
        "Streamlabs OBS","obs64","obs32","WinXoticGenesis","WinXotic","GHelper","OneGameLauncher","OneGameLauncherExtended",
        "audiodg","System","Idle","svchost","explorer","RuntimeBroker","ShellExperienceHost",
        "StartMenuExperienceHost","SearchHost","TextInputHost","ApplicationFrameHost","GameBar",
        "GameBarFTServer","GameBarPresenceWriter","steamwebhelper","steam","EpicGamesLauncher",
        "EpicWebHelper","RiotClientServices","RiotClientUx","Battle.net","XboxPcApp",
        "voicemeeter","voicemeeter8","voicemeeter8x64","voicemeeterpro","msedgewebview2"
    };
    private static string? MixerSessionName(AudioSessionControl session)
    {
        if(session.IsSystemSoundsSession ||
            session.State!=NAudio.CoreAudioApi.Interfaces.AudioSessionState.AudioSessionStateActive)return null;
        int pid=(int)session.GetProcessID;
        if(pid<=0 || pid==Environment.ProcessId)return null;
        string name;
        try { using var process=Process.GetProcessById(pid);name=process.ProcessName; }
        catch(Exception ex) when(ex is ArgumentException or InvalidOperationException or System.ComponentModel.Win32Exception){return null;}
        if(string.IsNullOrWhiteSpace(name) || MixerInfrastructure.Contains(name)
            || name.StartsWith("WinXotic",StringComparison.OrdinalIgnoreCase)
            || name.StartsWith("OneGameLauncher",StringComparison.OrdinalIgnoreCase))return null;
        return name;
    }

    // Keep discovery off the meter's UI thread. No COM objects cross threads.
    private static HashSet<string> ActiveMixSessions(string? selectedMic)
    {
        using var devices=new MMDeviceEnumerator();
        var keys=new HashSet<string>();
        try { keys.Add(CurrentDevice(devices,DataFlow.Render,Role.Multimedia)); }
        catch(System.Runtime.InteropServices.COMException){ }
        if(ResolveMic(devices,selectedMic) is string mic)keys.Add(mic);
        foreach(var device in devices.EnumerateAudioEndPoints(DataFlow.Render,DeviceState.Active))
        using(device)
        {
            try
            {
                var sessions=device.AudioSessionManager.Sessions;
                for(int i=0;i<sessions.Count;i++)
                {
                    try
                    {
                        using var session=sessions[i];
                        if(MixerSessionName(session)!=null)keys.Add(session.GetSessionInstanceIdentifier);
                    }
                    catch(Exception){ /* A process or its session ended during enumeration. */ }
                }
            }
            catch(System.Runtime.InteropServices.COMException){ /* Endpoint removed. */ }
        }
        return keys;
    }

#if !MIXER_DESKTOP
    private Action? activateIntegratedMixer;
    internal void ActivateIntegratedMixer()=>activateIntegratedMixer?.Invoke();
#endif
    private Panel CreateAudioMixer(bool side=false)
    {
        var profiles=MixerProfileStore.User;
        string Preference(string key){
#if MIXER_DESKTOP
            return profiles.Read(key,"");
#else
            return profiles.Read(key,AppConfig.GetString(key,""));
#endif
        }
        preferredMic=Preference("wx_mic_device");
        if(string.IsNullOrEmpty(preferredMic))preferredMic=null;
        if(feeds==null && profiles.Read("wx_resume_outputs","")=="0")routingPaused=true;
        string? displayedListener=null;
        long generation=0;
        HashSet<string> live=new();
        var panel = new Panel { Height = HudPixels(600), Dock = DockStyle.Top, BackColor = HudSurface };
        var status = CreateHudLabel("Select a channel to adjust it.", 9, HudMuted);
        status.Height = HudPixels(42);
        status.Dock = DockStyle.Bottom;
        status.AutoEllipsis = true;
        var rows = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 1, RowCount = 4 };
        for(int i=0;i<4;i++) rows.RowStyles.Add(new RowStyle(SizeType.Percent,25));
        TableLayoutPanel Bar(params Control[] controls)
        {
            var bar = new TableLayoutPanel { Dock = DockStyle.Top, Height = HudPixels(38), ColumnCount = controls.Length, RowCount = 1 };
            foreach(var c in controls)
            {
                c.Dock = DockStyle.Fill;
                bar.ColumnStyles.Add(new ColumnStyle(SizeType.Percent,100f/controls.Length));
                bar.Controls.Add(c,bar.Controls.Count,0);
            }
            return bar;
        }
        var assignments=CreateHudLink("Assign","Channel assignments");
        var refresh=CreateHudLink("Refresh","Refresh audio sessions");
        var routing=CreateHudLink("Routing","Audio routing table");
        var devices=CreateHudLink("Devices","Windows audio devices");
        var previous=CreateHudLink("Previous","Previous channels");
        var next=CreateHudLink("Next","Next channels");
        var page=CreateHudLabel("",9,HudText);
        page.TextAlign=ContentAlignment.MiddleCenter;
        var presets=new RComboBox { DropDownStyle=ComboBoxStyle.DropDownList, AccessibleName="Mixer profile" };
        presets.Items.AddRange(["Live","Gaming","Media","Custom"]);
        presets.SelectedIndex=0;
        var save=CreateHudLink("Save","Save mixer snapshot");
        var load=CreateHudLink("Load","Load mixer snapshot");
        var reset=CreateHudLink("Delete","Delete mixer snapshot");
        var levels=new Panel { Dock=DockStyle.Fill, Visible=false, BackColor=HudSurface };
        levels.Controls.AddRange([rows,Bar(presets,save,load,reset),Bar(refresh,assignments,routing,devices),Bar(previous,page,next),status]);
        var timer=new System.Windows.Forms.Timer { Interval=200 };
        var opening=new System.Windows.Forms.Timer { Interval=35 };
        var storeTimer=new System.Windows.Forms.Timer { Interval=240 };
        var resources=new List<IDisposable>();
        var channels=new List<MixChannel>();
        var sessionRatios=new Dictionary<string,float>(StringComparer.Ordinal);
        var poll=new List<Action>();
        int index=0;
        bool writing=false;
        const string liveKey="wx_mix_0";
        MixSnapshot? Read(string key)
        {
            try
            {
                string json=Preference(key);
                return ValidMixerProfile(json)?JsonSerializer.Deserialize<MixSnapshot>(json):null;
            }
            catch(JsonException) { return null; }
        }
        var state=broadcast??recoverMix??Read(liveKey) ?? new();
        string[] GroupNames()=>["Solo","Game","Chat","Music","Browser","Alerts","System","Aux",
            ..state.Extras.Where(s=>s.StartsWith("custom_",StringComparison.Ordinal)).Order()];
        systemProfile=state;
        string baseline=JsonSerializer.Serialize(state);
        long stamp=-1,micStamp=profiles.Stamp("wx_mic_device");
        bool dirty=false,replaceProfile=false;
        bool Store(string key)
        {
            try {
                string json=JsonSerializer.Serialize(state);
                profiles.Write(key,json,key==liveKey && !replaceProfile?baseline:null);
                if(key==liveKey){
                    baseline=json;dirty=replaceProfile=false;
                    stamp=-1; // Check for merged changes from the other view.
                }
                return true;
            }catch(Exception) { if(!status.IsDisposed)status.Text="Could not save mixer settings.";return false; }
        }
        void FlushProfile(){
            storeTimer.Stop();
            if(dirty && !Store(liveKey) && !panel.IsDisposed)storeTimer.Start();
        }
        void RememberOutputs(bool on){
            try{profiles.Write("wx_resume_outputs",on?"1":"0");}
            catch(Exception){Logger.WriteLine("Mixer could not save output startup preference");}
        }
        void EnsureRouting(){
            if(routingPaused || feeds!=null || panel.IsDisposed || voiceFilter!=null && filterOutput!=null || Environment.TickCount64<retryRouting)return;
            retryRouting=Environment.TickCount64+6000;
            ToggleFeeds(state);
            if(feeds!=null && profiles.Read("wx_resume_outputs","")!="1")RememberOutputs(true);
        }
        void Changed() { dirty=true;EnsureRouting();micMonitor?.ListenLevel(state.Preview?0:state.Draft.GetValueOrDefault("Mic",.5f));storeTimer.Stop(); storeTimer.Start(); ChangeFeeds(state); }
        storeTimer.Tick+=(_,_)=>FlushProfile();
        void Run(Action work)
        {
            try { work(); }
            catch(Exception ex) { status.Text="Audio changed. Refresh channels. "+ex.GetType().Name; }
        }
        void Release()
        {
            generation++;
            timer.Stop();
            FlushProfile();
            poll.Clear();
            channels.Clear();
            foreach(var item in resources.AsEnumerable().Reverse()) Run(item.Dispose);
            resources.Clear();
        }
        string Group(MixChannel c) => c.Key=="cinema"?state.Groups.GetValueOrDefault(c.Key,"Music"):
            c.Key.StartsWith("app:") ? ChannelGroup(state,c) : "Solo";
        string Alias(MixChannel c) => c.Key=="cinema" || c.Key.StartsWith("app:") ? state.Names.GetValueOrDefault(c.Key,c.Name) : c.Name;
        MixDesk desk=null!;
        void EditAssignments()
        {
            var apps=channels.Where(c=>c.Key.StartsWith("app:") || c.Key=="cinema").ToArray();
            using var dialog=new RForm { Text="Channel assignments",ClientSize=new Size(505,580) };
            var list=new ListBox { Dock=DockStyle.Fill,AccessibleName="Applications",BackColor=HudSurface,ForeColor=HudText,
                BorderStyle=BorderStyle.None,IntegralHeight=false,Font=CosmicTypography.Command };
            var input=new TextBox { AccessibleName="Custom channel name",MaxLength=32,PlaceholderText="Channel name" };
            var rename=CreateHudLink("Rename","Rename application channel");
            var hint=CreateHudLabel("Select or drag an app to a group. Solo unlinks an app.",9,HudMuted);
            hint.Dock=DockStyle.Top;hint.Height=HudPixels(42);
            var groupNames=GroupNames();
            int targetRows=(groupNames.Length+3)/4;
            var targets=new TableLayoutPanel { Dock=DockStyle.Bottom,RowCount=targetRows,ColumnCount=4,
                AutoScroll=true,Height=HudPixels(Math.Min(4,targetRows)*49) };
            for(int n=0;n<4;n++)targets.ColumnStyles.Add(new ColumnStyle(SizeType.Percent,25));
            for(int n=0;n<targetRows;n++)targets.RowStyles.Add(new RowStyle(SizeType.Absolute,HudPixels(47)));
            void UpdateList(int selected)
            {
                list.BeginUpdate();
                list.Items.Clear();
                foreach(var app in apps)list.Items.Add(desk.GroupLabel(Group(app))+"   ·   "+Alias(app)+"   ("+app.Name+")");
                list.SelectedIndex=apps.Length==0?-1:Math.Clamp(selected,0,apps.Length-1);
                list.EndUpdate();
            }
            list.SelectedIndexChanged+=(_,_)=>{if(list.SelectedIndex>=0)input.Text=Alias(apps[list.SelectedIndex]);};
            rename.Click+=(_,_)=>{
                int n=list.SelectedIndex;
                if(n<0)return;
                if(string.IsNullOrWhiteSpace(input.Text))state.Names.Remove(apps[n].Key);
                else state.Names[apps[n].Key]=input.Text.Trim();
                Store(liveKey);UpdateList(n);
            };
            Point? origin=null;
            list.MouseDown+=(_,e)=>{origin=e.Button==MouseButtons.Left && list.IndexFromPoint(e.Location)>=0?e.Location:null;};
            list.MouseMove+=(_,e)=>{
                if(origin is not Point p || e.Button!=MouseButtons.Left || list.SelectedIndex<0 || Math.Abs(p.X-e.X)+Math.Abs(p.Y-e.Y)<8)return;
                origin=null;
                var data=new DataObject();
                data.SetData("WinXotic.Mixer",false,apps[list.SelectedIndex].Key);
                list.DoDragDrop(data,DragDropEffects.Link);
            };
            foreach(string target in groupNames)
            {
                var b=CreateHudLink(desk.GroupLabel(target),"Assign to "+desk.GroupLabel(target));
                void Assign(int n)
                {
                    if(n<0||n>=apps.Length)return;
                    desk.Assign(apps[n].Key,target);
                    UpdateList(n);
                }
                b.Click+=(_,_)=>Assign(list.SelectedIndex);
                b.AllowDrop=true;
                b.DragEnter+=(_,e)=>e.Effect=e.Data?.GetDataPresent("WinXotic.Mixer",false)==true?DragDropEffects.Link:DragDropEffects.None;
                b.DragDrop+=(_,e)=>{if(e.Data?.GetData("WinXotic.Mixer",false) is string key)Assign(Array.FindIndex(apps,a=>a.Key==key));};
                int position=targets.Controls.Count;
                targets.Controls.Add(b,position%4,position/4);
            }
            UpdateList(0);
            dialog.Controls.AddRange([list,Bar(input,rename),hint,targets]);
            ScreenNavigation.Show(panel.FindForm()??this,dialog);
            if(!panel.IsDisposed && panel.Visible)Reload();
        }
        // Persist only user edits. Device readings never become routing preferences.
        void Remember(MixChannel c,float requested){
            if(!c.Key.StartsWith("mic:"))state.Levels[c.Key]=new(requested,state.Levels.GetValueOrDefault(c.Key)?.Muted??false);
        }
        Form? detached=null;
        var dock=CreateHudLink("Dock audio mixer","Dock audio mixer");
        var back=CreateHudLink("Back to mixer","Back to mixer");
        back.Dock=DockStyle.Bottom;back.Height=HudPixels(36);
        levels.Controls.Add(back);
        var surface=new Panel { Dock=DockStyle.Fill,BackColor=HudSurface };
        desk=new MixDesk { Side=side, Inputs=channels, Snapshot=()=>state, Alias=Alias, Commit=Changed,
            Privacy=privacy,PrivacyInput=CurrentPrivacyInput,SyncPrivacyInput=SyncPrivacy,
            SpeakerListener=()=>feeds?.Speakers==true,
            SpeakerMonitor=allow=>feeds?.AllowSpeakerMic(allow),
            SelectListen=audience=>{
                if(audience && feeds==null){retryRouting=0;EnsureRouting();}
                bool actual=MonitorChoice(audience);
                speakerRequested=actual && feeds?.Speakers==true && profiles.Read("wx_speaker_mic","")=="1";
                try{ApplyMonitorChoice(state,actual);}finally{speakerRequested=false;}
                if(actual==audience)NotifyMonitorPeer();
                return actual==audience;
            },
            Rescan=Reload, Options=()=>{Draw();levels.Visible=true;levels.BringToFront();ControllerNavigation.FocusFirst(levels);},
            ChooseMic=ChooseMicrophone, SelectedMic=()=>preferredMic, MicBusy=()=>voiceFilter!=null || creatorMic!=null || micMonitor!=null,
            Monitoring=()=>micMonitor!=null,ToggleMonitor=()=>{var note=ToggleMicMonitor();micMonitor?.ListenLevel(state.Preview?0:state.Draft.GetValueOrDefault("Mic",.5f));return note;},
            Redirect=ApplyPolicy,Rebind=ChangeListener, SystemOn=()=>SystemActive,RenameAudio=RenamePorts,
            Meter=pid=>
#if !MIXER_DESKTOP
                pid==-2?cinemaAudio?.MeterPair.Meter()??default:
#endif
                (feeds??systemOnly)?.Meter(pid)??default,
            AudienceGain=pid=>
#if !MIXER_DESKTOP
                pid==-2?feeds is {OutputConflict:false}?cinemaAudio?.MeterPair.Mix[0].RequestedGain??0:0:
#endif
                feeds?.AudienceGain(pid)??0,
            MixPeak=audience=>(feeds??systemOnly)?.MixPeak(audience)??0,
            BusReady=row=>row switch {1=>feeds is {OutputConflict:false},3=>feeds?.HasVod==true,4=>feeds?.HasVod2==true,5=>feeds?.HasVod3==true,2=>feeds?.HasChat==true,_=>true},
            Paused=()=>routingPaused, OutputSetup=()=>{
                routingPaused=!routingPaused;
                if(routingPaused){RememberOutputs(false);state.MicSends=0;StopFeeds();StopMicMonitor();feedNote="Routing paused";}
                else {retryRouting=0;EnsureRouting();}
                Reload();}, OutputStatus=MixerRecoveryStatus, OutputOn=()=>feeds!=null, ChatAvailable=()=>feeds?.HasChat==true,
            Filter=()=>{ShowMicFilter(surface.FindForm()??this,()=>state.MutedBuses.GetValueOrDefault("Mic"));if(surface.Visible)Reload();}, FilterActive=()=>voiceFilter!=null,
            Expand=()=>ToggleDesk() };
#if MIXER_DESKTOP
        desk.Standalone=true;
        desk.Expand=()=>MixerChrome.Toggle(this);
#endif
#if !MIXER_DESKTOP
        desk.ToggleDevice=ToggleBeacn;
        desk.Connections=ShowMixerConnections;
        desk.RestPanel=()=>mixController?.RestDisplay();
        if(side)BindBeacn(desk);
        else {
            workspaceDesk=desk;
            desk.Disposed+=(_,_)=>{if(workspaceDesk==desk)workspaceDesk=null;};
        }
#endif
        void FitStrips()
        {
            if(!side || mixerColumns==Math.Min(8,desk.CountStrips))return;
            mixerColumns=Math.Min(8,desk.CountStrips);
            if(Visible)DockHud(Screen.FromControl(this));
        }
        desk.Commit=()=>{Changed();FitStrips();};
        desk.PersistAssignment=()=>{FlushProfile();return !dirty;};
        desk.Verified=(channel,name)=>feeds==null || channel.Image==null || name=="Solo" ||
            channel.Port==MixerRouting.Port(name) && (name=="System" && SystemActive ||
                channel.Pids?.All(pid=>verifiedGroups.GetValueOrDefault(pid)==name && !protectedTrees.Contains(pid))==true);
        desk.RestoreMic=()=>RestoreSavedMic(state);
        desk.RememberMic=(bits,enabled)=>{
            pendingMicResume=null;
            try{
                string id=filterInput??"";
                if(enabled!=0 && (id.Length==0 || preferredMic!=null && !string.Equals(id,preferredMic,StringComparison.OrdinalIgnoreCase))){
                    desk.Notice("Temporary microphone · Select it to remember sends");return;
                }
                var prior=MicResume.Parse(profiles.Read("wx_mic_resume",""));
                var choice=MicResume.Change(prior,id,bits,enabled);
                profiles.Write("wx_mic_resume",JsonSerializer.Serialize(choice));
                if(choice.Sends!=0 && !routingPaused && feeds!=null)RememberOutputs(true);
            }catch(Exception){desk.Notice("Mic choice not saved · Check mixer settings");}
        };
        desk.CommitSafety=()=>{
            state.MuteRevision=Guid.NewGuid();
            Changed();
            desk.AwaitMute(null);
            FlushProfile();
            if(dirty){desk.AwaitMute(null,"Mute not saved · Check mixer outputs");return;}
            try{
                if(feeds==null && relayLease==null &&
                   EventWaitHandle.TryOpenExisting(@"Local\WinXoticMixer.DedicatedOutputs",out var lease)){
                    lease.Dispose();
                    desk.AwaitMute(new EventWaitHandle(false,EventResetMode.ManualReset,AckName(state.MuteRevision)),
                        "Mute change pending · Check audio owner");
                }
                // A private test or monitor can run in the peer without holding the output lease.
                if(EventWaitHandle.TryOpenExisting(MutePeer,out var peer))using(peer)peer.Set();
            }catch(Exception){desk.AwaitMute(null,"Mute unconfirmed · Check audio owner");}
        };
        FitStrips();
        dock.Visible=false;
        panel.Controls.AddRange([surface,dock]);
        surface.Controls.AddRange([desk,levels]);
        back.Click+=(_,_)=>{levels.Visible=false;desk.Focus();desk.Sample();};
        void Redock()
        {
            var window=detached;
            if(window==null)return;
            FlushProfile();
            detached=null;
            desk.Expanded=false;
            dock.Visible=false;
            surface.Parent=panel;
            surface.BringToFront();
            window.Dispose();
#if !MIXER_DESKTOP
            if(side && !Visible && !Disposing && !IsDisposed)Program.SideHubVisibility?.Open("mixer-dock");
#endif
            if(panel.Visible){QueueOpen();desk.Focus();}else Release();
        }
        void ToggleDesk()
        {
            if(detached!=null){Redock();return;}
            FlushProfile();Run(SyncProfile);
            var area=Screen.FromControl(panel).WorkingArea;
            var window=new Form { Text="WinXotic · Audio Mixer", ShowInTaskbar=true, TopMost=false, Icon=Icon,
                MinimumSize=new Size(690,660),BackColor=HudSurface, StartPosition=FormStartPosition.Manual,
                Bounds=new Rectangle(area.X+area.Width/12,area.Y+area.Height/18,area.Width*5/6,area.Height*8/9) };
            detached=window;
            desk.Expanded=true;
            surface.Parent=window;
            dock.Visible=true;
            window.FormClosing+=(_,e)=>{if(e.CloseReason==CloseReason.UserClosing && detached==window){e.Cancel=true;window.BeginInvoke(Redock);}};
            MixerChrome.Attach(window,surface,"WinXotic Mixer",Redock);
            window.Show();
#if !MIXER_DESKTOP
            // The Hub has its own topmost policy. Release it while mixing on the desktop.
            if(side && Visible){
                Program.SideHubVisibility?.Close("mixer-expand");
                BeginInvoke((Action)(()=>{if(detached==window && window.Visible)window.Activate();}));
            }
#endif
            desk.Redraw();desk.Focus();
        }
#if !MIXER_DESKTOP
        if(side)activateIntegratedMixer=()=>{
            if(panel.IsDisposed || Disposing || IsDisposed)return;
            if(detached is {IsDisposed:false} window){
                if(window.WindowState==FormWindowState.Minimized)window.WindowState=FormWindowState.Normal;
                window.Activate();
                return;
            }
            if(Visible)navigateHudPage?.Invoke(HudPage.Mixer);
            Program.SideHubVisibility?.Open("mixer-dock");
        };
#endif
        dock.Click+=(_,_)=>Redock();
        void Draw()
        {
            poll.Clear();
            rows.SuspendLayout();
            foreach(var old in rows.Controls.Cast<Control>().ToArray()) old.Dispose();
            var pinned=channels.Where(c=>state.Pins.Contains(c.Key)).Take(3).ToArray();
            var rest=channels.Except(pinned).ToArray();
            int size=4-pinned.Length;
            int count=Math.Max(1,(rest.Length+size-1)/size);
            index=Math.Clamp(index,0,count-1);
            previous.Enabled=index>0;
            next.Enabled=index+1<count;
            page.Text=$"Channels  {index+1} / {count}";
            foreach(var c in pinned.Concat(rest.Skip(index*size).Take(size)))
            {
                var card=new Panel { Dock=DockStyle.Fill, Margin=new Padding(2), BackColor=Color.FromArgb(14,26,54) };
                var name=CreateHudLabel(c.Name,10,HudText);
                name.AutoEllipsis=true;
                name.Dock=DockStyle.Fill;
                name.UseMnemonic=false;
                var meter=new Panel { Dock=DockStyle.Bottom, Height=HudPixels(4), BackColor=Color.FromArgb(26,44,66) };
                var peak=new Panel { Dock=DockStyle.Left, Width=0, BackColor=Color.Aquamarine };
                meter.Controls.Add(peak);
                var gain=new GHelper.UI.Slider { Dock=DockStyle.Fill, Min=0, Max=100, Step=1, PreserveGrab=true,
                    accentColor=Color.FromArgb(80,229,246), AccessibleName=c.Name+" level", BackColor=card.BackColor };
                if(!c.Key.StartsWith("mic:"))gain.Relative=(delta,wheel)=>desk.Relative("trim:"+c.Key,delta,wheel);
                var mute=CreateHudLink("Mute","Mute "+c.Name);
                var pin=CreateHudLink("Pin","Pin "+c.Name);
                pin.Activated=pinned.Contains(c);
                pin.Text=pin.Activated?"Unpin":"Pin";
                var group=new RComboBox { DropDownStyle=ComboBoxStyle.DropDownList,AccessibleName=c.Name+" group" };
                var groupNames=GroupNames();
                group.Items.AddRange(groupNames.Select(desk.GroupLabel).ToArray());
                group.SelectedIndex=Math.Max(0,Array.IndexOf(groupNames,Group(c)));
                group.Visible=c.Key=="cinema" || c.Key.StartsWith("app:");
                group.BackColor=HudSurface;group.ForeColor=HudText;
                group.ButtonColor=HudSurface; group.BorderColor=HudBorder;
                group.SelectionChangeCommitted+=(_,_)=>{
                    if(group.SelectedIndex<0)return;
                    desk.Assign(c.Key,groupNames[group.SelectedIndex]);
                    group.SelectedIndex=Math.Max(0,Array.IndexOf(groupNames,Group(c)));
                };
                var info=new Panel { Dock=DockStyle.Top,Height=HudPixels(34) };
                foreach(var b in new Control[]{mute,pin,group}){b.Dock=DockStyle.Right;b.Width=HudPixels(b==group?92:70);}
                info.Controls.AddRange([name,group,pin,mute]);
                card.Controls.AddRange([gain,meter,info]);
                rows.Controls.Add(card,0,rows.Controls.Count);
                void Edit(bool muted)
                {
                    if(writing) return;
                    foreach(var item in channels.Where(x=>x==c))
                        Run(()=>{
                            if(item.Key.StartsWith("mic:"))return;
                            item.Mute(muted);
                            if(state.Levels.TryGetValue(item.Key,out var own))state.Levels[item.Key]=own with {Muted=muted};
                        });
                    Changed();
                }
                gain.ValueChanged+=(_,_)=>{
                    if(writing)return;
                    // An app slider trims just that app. The desk owns linked group moves.
                    Run(()=>{c.Write(gain.Value/100f);Remember(c,gain.Value/100f);});
                    Changed();
                };
                mute.Click+=(_,_)=>Run(()=>{
                    if(c.Key.StartsWith("mic:")){
                        desk.ToggleMicMaster();
                        status.Text=privacy.Status;
                    }else{bool value=!c.Muted(); Edit(value);}
                    UpdateLevels();
                });
                pin.Click+=(_,_)=>
                {
                    if(!state.Pins.Remove(c.Key))
                    {
                        if(state.Pins.Count>=3){status.Text="Unpin a channel first. One strip stays available for paging.";return;}
                        state.Pins.Add(c.Key);
                    }
                    Changed(); Draw();
                };
                poll.Add(()=>
                {
                    try{
                        int level=Math.Clamp((int)Math.Round(c.Read()*100),0,100);
                        bool quiet=c.Key.StartsWith("mic:")?state.MutedBuses.GetValueOrDefault("Mic")==63:c.Muted();
                        if(!gain.Capture && gain.Value!=level)gain.Value=level;
                        string label=Alias(c)+"   "+level+"%";
                        if(name.Text!=label)name.Text=label;
                        if(mute.Activated!=quiet)mute.Activated=quiet;
                        mute.Text=c.Key.StartsWith("mic:")?(privacy.Held?"Unmute":"Mute PC"):quiet?"Unmute":"Mute";
                        string source=c.Key.StartsWith("mic:")?"Mic":Group(c);
                        float value=c.Key.StartsWith("master:") && state.Preview?desk.MixPeak(true):
                            !desk.Verified(c,source) || quiet || source=="Mic" && c.Muted()?0:
                            state.Preview?desk.AudienceLevel(c,source):
                            MixerMute.Silent(state.MutedBuses.GetValueOrDefault(source),0,
                                state.Routes.GetValueOrDefault(source+".0",true))?0:c.Peak();
                        if(c.Key.StartsWith("mic:") && state.MicFloorDb!=0 && value<MathF.Pow(10,Math.Clamp(state.MicFloorDb,-60,-12)/20f))value=0;
                        peak.Width=float.IsFinite(value)?(int)(meter.ClientSize.Width*Math.Clamp(value,0,gain.Value/100f)):0;
                    }catch{
                        // A disconnected session must not leave its last bar on screen.
                        peak.Width=0;
                        throw;
                    }
                });
            }
            rows.ResumeLayout(true);
            UpdateLevels();
        }
        void UpdateLevels()
        {
            writing=true;
            try { foreach(var read in poll)Run(read); }
            finally{writing=false;}
        }
        string? RoutedListener()=>(feeds?.HasPersonal==true || SystemActive)?(feeds??systemOnly)?.ListenerId:null;
        void Reload()
        {
            var previousKeys=channels.Select(c=>c.Key).ToHashSet();
            Release();
            live.Clear();
#if !MIXER_DESKTOP
            if(cinemaGain is { IsDisposed:false } movie)
                channels.Add(new("cinema","WinXotic Cinema",()=>movie.Value/100f,
                    v=>movie.Value=(int)Math.Round(v*100),()=>movie.Value==0,
                    m=>movie.Value=m?0:cinemaRestore,()=>cinemaAudio?.Peak()??0,VirtualSource:true));
#endif
            FitStrips();
            status.Text="Active audio apps update automatically. Adjust each app here. Use the desk to move a group.";
            Run(()=>
            {
                var enumerator=new MMDeviceEnumerator();
                resources.Add(enumerator);
                displayedListener=RoutedListener();
                var listener=displayedListener??ListeningId(enumerator,state);
                var output=(feeds?.HasPersonal==true||SystemActive) && listener!=null ? enumerator.GetDevice(listener):enumerator.GetDefaultAudioEndpoint(DataFlow.Render,Role.Multimedia);
                resources.Add(output);
                try {live.Add(CurrentDevice(enumerator,DataFlow.Render,Role.Multimedia));}catch(Exception){}
                desk.UpdateListeners(enumerator,output);
                var master=output.AudioEndpointVolume;
                string outputId=output.ID;
                MasterLink? Link()=>masterLink?.ListenerId==outputId?masterLink:null;
                void WriteMaster(float value){
                    if(Link() is {} link)link.Set(value);
                    else master.MasterVolumeLevelScalar=value;
                }
                channels.Add(new("master:"+outputId,output.FriendlyName,()=>Link()?.Level??master.MasterVolumeLevelScalar,
                    WriteMaster,()=>master.Mute,m=>master.Mute=m,()=>output.AudioMeterInformation.MasterPeakValue));
                foreach(var device in enumerator.EnumerateAudioEndPoints(DataFlow.Render,DeviceState.Active))
                {
                    resources.Add(device);
                    Run(()=>
                    {
                        var sessions=device.AudioSessionManager.Sessions;
                        var byName=new Dictionary<(string Label,string? Image),List<AudioSessionControl>>();
                        for(int i=0;i<sessions.Count;i++)
                        {
                            int n=i;
                            Run(()=>
                            {
                                var session=sessions[n];
                                resources.Add(session);
                                var label=MixerSessionName(session);
                                if(label==null)return;
                                live.Add(session.GetSessionInstanceIdentifier);
                                var identity=(label,Identity((int)session.GetProcessID));
                                if(!byName.TryGetValue(identity,out var list))byName[identity]=list=[];
                                list.Add(session);
                            });
                        }
                        int port=MixerSystemEndpoint.Identify(device.DeviceFriendlyName,device.FriendlyName);
                        foreach(var ((label,image),list) in byName)
                        {
                            var title=device.ID==output.ID?label:label+" · "+device.FriendlyName;
                            if(image!=null && byName.Keys.Count(k=>k.Label==label)>1)
                                title+=" · "+Path.GetFileName(Path.GetDirectoryName(image));
                            var sessionIds=list.Select(x=>x.GetSessionInstanceIdentifier).ToArray();
                            void SetAppGain(float level){
                                if(list.Count==1){list[0].SimpleAudioVolume.Volume=level;return;}
                                var values=list.Select(x=>x.SimpleAudioVolume.Volume).ToArray();
                                MixerRouting.ScaleSessions(values,sessionIds,sessionRatios,level);
                                for(int i=0;i<values.Length;i++)list[i].SimpleAudioVolume.Volume=values[i];
                            }
                            channels.Add(new(MixerRouting.SessionKey(device.ID,label,image),title,
                                ()=>list.Max(x=>x.SimpleAudioVolume.Volume),SetAppGain,
                                ()=>list.All(x=>x.SimpleAudioVolume.Mute),m=>list.ForEach(x=>x.SimpleAudioVolume.Mute=m),
                                ()=>list.Max(x=>x.AudioMeterInformation.MasterPeakValue),list.Select(x=>(int)x.GetProcessID).Distinct().ToArray(),port is >=0 and <=3,
                                muted=>desk.ExcludeSessions(list,muted)){Image=image,Port=port,AutomaticGame=image!=null && list.All(x=>RecognizedGame(image,(int)x.GetProcessID))});
                        }
                    });
                }
            });
            foreach(var id in sessionRatios.Keys.Where(id=>!live.Contains(id)).ToArray())sessionRatios.Remove(id);
            // A missing playback endpoint must not prevent microphone discovery.
            Run(()=>
            {
                using var inputs=new MMDeviceEnumerator();
                var selected=ResolveMic(inputs,preferredMic);
                bool changedInput=selected!=filterInput;
                if(changedInput)
                {
                    state.MicSends=0;
                    feeds?.MicLevel(default);
                    creatorMic?.Dispose();creatorMic=null;
                    StopMicMonitor();
                    if(voiceFilter!=null)StopVoice();
                    filterInput=selected;
                }
                if(selected==null)return;
                if(preferredMic!=null && !string.Equals(preferredMic,selected,StringComparison.OrdinalIgnoreCase))desk.Notice("Preferred mic disconnected · Using a backup until it returns.");
                var input=inputs.GetDevice(selected);
                resources.Add(input);
                live.Add(input.ID);
                var mic=input.AudioEndpointVolume;
                if(feeds!=null && (changedInput || !ReferenceEquals(broadcast,state)) && state.MicSends==0){
                    RestoreSavedMic(state);
                    if(state.MicSends!=0)ChangeFeeds(state);
                }
                channels.Add(new("mic:"+input.ID,input.FriendlyName,()=>mic.MasterVolumeLevelScalar,
                    v=>mic.MasterVolumeLevelScalar=v,()=>mic.Mute,_=>{},()=>creatorMic?.Cleaner.After??micMonitor?.Cleaner.After??voiceFilter?.Cleaner.After??0));
            });
            if(panel.Visible || detached?.Visible==true)EnsureRouting();
            foreach(var c in channels){
                if(c.Image is string exe && state.Rules.TryGetValue(exe,out var rule)){
                    state.Groups[c.Key]=rule;
                    if((feeds==null || rule=="Solo") && Originals.ContainsKey(exe) && !previousKeys.Contains(c.Key))
                        Run(()=>ApplyPolicy(c,"Solo"));
                }
                // The same group can gain a new session during a reload.
                desk.ApplyExclusion(c);
            }
            if(levels.Visible)Draw();
            desk.Sample(true);
            timer.Start();
        }
        void SyncProfile()
        {
            if(dirty || desk.Busy || panel.IsDisposed)return;
            // Background startup may have deserialized a different instance
            // after the hidden panel was built. MicSends is intentionally
            // excluded from JSON. Keep the live instance and its permissions.
            if(feeds!=null && broadcast is {} owner && !ReferenceEquals(owner,state)){
                state=owner;
                baseline=JsonSerializer.Serialize(state);
                stamp=-1;
            }
            long current=profiles.Stamp(liveKey),mic=profiles.Stamp("wx_mic_device");
            if(current==stamp && micStamp==mic)return;
            bool inputChanged=micStamp!=mic;
            bool shown=panel.Visible || detached?.Visible==true;
            if(inputChanged){
                preferredMic=Preference("wx_mic_device");micStamp=mic;
                if(string.IsNullOrEmpty(preferredMic))preferredMic=null;
                if(broadcast!=null)broadcast.MicSends=0;
                state.MicSends=0;
                feeds?.MicLevel(default);
                creatorMic?.Dispose();creatorMic=null;
                StopMicMonitor();
            }
            var incoming=Read(liveKey);
            if(incoming==null){stamp=current;if(inputChanged && shown)Reload();return;}
            string json=JsonSerializer.Serialize(incoming);
            stamp=current;
            if(json==baseline && !inputChanged)return;
            string? oldDevice=state.UseB?state.ListenerB:state.ListenerA;
            string? newDevice=incoming.UseB?incoming.ListenerB:incoming.ListenerA;
            if(oldDevice!=newDevice){
                StopMicMonitor();
                if(newDevice!=null && (SystemActive || feeds!=null) && !ChangeListener(newDevice))
                    desk.Notice("Saved listener unavailable · keeping current output");
            }
            incoming.Preview=state.Preview;
            if(!inputChanged)
                for(int i=1;i<=5;i++)
                    if(incoming.Routes.GetValueOrDefault("Mic."+i))incoming.MicSends|=state.MicSends&(1<<i);
            if(feeds!=null){
                foreach(var channel in channels){
                    if(channel.Image is not string exe)continue;
                    string rule=incoming.Rules.GetValueOrDefault(exe,"Solo");
                    if(state.Rules.GetValueOrDefault(exe,"Solo")!=rule)Run(()=>ApplyPolicy(channel,rule));
                }
            }
            if(privacy.Held)incoming.MutedBuses["Mic"]=63;
            state=incoming;baseline=json;
            ChangeFeeds(state);
            if(shown){Reload();desk.Redraw();}
        }
        void ProfileControls() { save.Enabled=reset.Enabled=presets.SelectedIndex>0; }
        presets.SelectedIndexChanged+=(_,_)=>ProfileControls();
        ProfileControls();
        void SaveSnapshot(){
            // Snapshot only mixer-owned values, never current external mutes or trims.
            status.Text="Snapshot saved. Microphone levels are never restored automatically.";
            if(!Store("wx_mix_"+presets.SelectedIndex))desk.Notice("Could not save snapshot");
        }
        save.Click+=(_,_)=>SaveSnapshot();
        void LoadSnapshot(){
            var saved=Read("wx_mix_"+presets.SelectedIndex);
            if(saved==null){status.Text="No saved mix in this slot.";return;}
            StopFeeds();StopMicMonitor();retryRouting=0;
            // Loading an older preset must never revoke the current privacy mute.
            saved.MutedBuses["Mic"]=state.MutedBuses.GetValueOrDefault("Mic");
            saved.MicBeforeMute=state.MicBeforeMute;
            state=saved;replaceProfile=true;
            status.Text="Applied available channels. Microphone settings left alone.";
            foreach(var c in channels)
                if(!c.Key.StartsWith("mic:") && saved.Levels.TryGetValue(c.Key,out var level) && level is { Gain: >=0 and <=1 })
                    Run(()=>{if(level.Muted)c.Mute(true); if(!c.Muted() && c.Read()>0)c.Write(level.Gain);});
            Changed();FlushProfile();FitStrips();Draw();
        }
        load.Click+=(_,_)=>LoadSnapshot();
        reset.Click+=(_,_)=>Run(()=>{if(presets.SelectedIndex>0)profiles.Write("wx_mix_"+presets.SelectedIndex,"null");status.Text="Snapshot deleted.";});
        previous.Click+=(_,_)=>{index--;Draw();};
        next.Click+=(_,_)=>{index++;Draw();};
        assignments.Click+=(_,_)=>EditAssignments();
        refresh.Click+=(_,_)=>Reload();
        devices.Click+=(_,_)=>desk.WindowsMixer();
        routing.Click+=(_,_)=>{levels.Visible=false;desk.Focus();desk.ShowTable();};
        bool scanning=false;
        long scan=0;
        bool CanScan()=>!panel.IsDisposed && !panel.Disposing && !surface.IsDisposed &&
            surface.Visible && timer.Enabled && !desk.Busy && !writing && Control.MouseButtons==MouseButtons.None;
        timer.Tick+=async (_,_)=>{
            bool audience=MonitorChoice();
            if(state.Preview!=audience){ApplyMonitorChoice(state,audience);desk.Redraw();}
            if(!scanning && !writing && !desk.Busy && Control.MouseButtons==MouseButtons.None)Run(SyncProfile);
            if(!panel.Visible && detached?.Visible!=true || surface.FindForm()?.WindowState==FormWindowState.Minimized)return;
            if(feeds==null && !routingPaused && Environment.TickCount64>=retryRouting)EnsureRouting();
            if(levels.Visible)UpdateLevels();
            else if(desk.Visible)desk.Sample();
            if(scanning || Environment.TickCount64<scan || !CanScan())return;
            scanning=true;
            scan=Environment.TickCount64+1000;
            try
            {
                long ticket=generation;
                string? selectedMic=preferredMic;
                var current=await MixerWorker.Run(()=>ActiveMixSessions(selectedMic));
                if(ticket!=generation || !CanScan())return;
                if(displayedListener!=RoutedListener() || !live.SetEquals(current) || channels.Any(c=>c.Key=="cinema")!=(cinemaGain is { IsDisposed:false }))
                    Reload();
            }
            catch(Exception ex){scan=Environment.TickCount64+2000;Logger.WriteLine("Mixer scan: "+ex.GetType().Name);}
            finally{scanning=false;}
        };
        // Handle creation, showing and redocking can all fire in the same turn.
        // Paint the controls before enumerating devices, and retire stale requests on hide.
        void QueueOpen(){
            if(panel.IsDisposed || panel.Disposing || !panel.IsHandleCreated || !panel.Visible)return;
            desk.Redraw();
            if(!opening.Enabled)opening.Start();
        }
        opening.Tick+=(_,_)=>{
            opening.Stop();
            if(panel.IsDisposed || !panel.Visible && detached?.Visible!=true)return;
            long before=generation;
            Run(SyncProfile);
            systemProfile=state;
            if(before==generation)Reload();
            desk.Redraw();
        };
        var releaseHidden = new System.Windows.Forms.Timer { Interval = 250 };
        releaseHidden.Tick += (_,_) => {
            releaseHidden.Stop();
            if (!panel.IsDisposed && !panel.Visible && detached == null) Release();
        };
        panel.VisibleChanged+=(_,_)=>{
            if(panel.IsDisposed||panel.Disposing||detached!=null)return;
            if(panel.Visible){releaseHidden.Stop();QueueOpen();}
            else {
                opening.Stop();
                FlushProfile();
                if(!desk.Standalone){generation++;timer.Stop();releaseHidden.Start();}
            }
        };
        panel.HandleCreated+=(_,_)=>{if(panel.Visible&&!timer.Enabled)QueueOpen();};
        // The routing owner must still consume persisted mute edits while its panel is hidden.
        void HiddenSync(object? sender,EventArgs args){
            if(feeds!=null && !sleeping && !panel.Visible && detached==null && !panel.Disposing && !panel.IsDisposed)
                Run(SyncProfile);
        }
        if((side || desk.Standalone) && systemWatch!=null)systemWatch.Tick+=HiddenSync;
        void ClosingProfile(object? sender,FormClosingEventArgs args)=>FlushProfile();
        FormClosing+=ClosingProfile;
        panel.Disposed+=(_,_)=>{FormClosing-=ClosingProfile;if(systemWatch!=null)systemWatch.Tick-=HiddenSync;releaseHidden.Dispose();opening.Dispose();StopMicMonitor();detached?.Dispose();Release();timer.Dispose();storeTimer.Dispose();};
        return panel;
    }
}
