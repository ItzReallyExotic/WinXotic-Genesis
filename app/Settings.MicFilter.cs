using GHelper.UI;
using NAudio.CoreAudioApi;

namespace GHelper;

public partial class SettingsForm
{
    private static bool HeavyFilter()=>MixerProfileStore.User.Read("wx_filter_heavy",AppConfig.GetString("wx_filter_heavy","0"))=="1";
    private long filterStamp=-1;
    private void ApplySuppression(bool heavy)
    {
        if(voiceFilter!=null)voiceFilter.Cleaner.Heavy=heavy;
        if(creatorMic!=null)creatorMic.Cleaner.Heavy=heavy;
        if(micMonitor!=null)micMonitor.Cleaner.Heavy=heavy;
    }
    private void SyncSuppression()
    {
        if(voiceFilter==null && creatorMic==null && micMonitor==null)return;
        var stamp=MixerProfileStore.User.Stamp("wx_filter_heavy");
        if(filterStamp==stamp)return;
        ApplySuppression(HeavyFilter());
        filterStamp=stamp;
    }
    private MicStream? voiceFilter;
    private EventWaitHandle? relayLease;
    private string? filterInput,filterOutput,preferredMic;
    private int filterMask;
    private readonly MicPrivacy privacy=new();
    private sealed class WindowsMicSwitch:IMicSwitch
    {
        private readonly MMDevice input;
        private readonly AudioEndpointVolume volume;
        private readonly Guid token=Guid.NewGuid();
        private volatile bool external;
        public string Id {get;}
        public bool Muted {get=>volume.Mute;set=>volume.Mute=value;}
        public bool ChangedExternally=>external;
        internal WindowsMicSwitch(string id){
            using var devices=new MMDeviceEnumerator();
            input=devices.GetDevice(id);
            try{
                if(!IsMic(input)||input.State!=DeviceState.Active||input.ID!=id)throw new InvalidOperationException();
                Id=id;volume=input.AudioEndpointVolume;volume.NotificationGuid=token;
                volume.OnVolumeNotification+=Observe;
            }catch{input.Dispose();throw;}
        }
        private void Observe(AudioVolumeNotificationData data){
            if(data.EventContext!=token && !data.Muted)external=true;
        }
        public void Dispose(){try{volume.OnVolumeNotification-=Observe;}finally{input.Dispose();}}
    }
    private string? CurrentPrivacyInput(){
        using var inputs=new MMDeviceEnumerator();
        return ResolveMic(inputs,preferredMic);
    }
    private void SyncPrivacy(){
        if(privacy.Held)privacy.Sync(CurrentPrivacyInput,id=>new WindowsMicSwitch(id));
    }
    private void ChooseMicrophone(string? id)
    {
        pendingMicResume=null;
        if (!string.Equals(preferredMic,id,StringComparison.OrdinalIgnoreCase))
            MixerProfileStore.User.Write("wx_mic_resume","null");
        MixerProfileStore.User.Write("wx_mic_device",id??"");
        preferredMic=id;
        SyncPrivacy();
    }
    internal static int EndpointKind(MMDevice d)
    {
        try{return Convert.ToInt32(d.Properties[PropertyKeys.PKEY_AudioEndpoint_FormFactor].Value);}
        catch(Exception){return -1;}
    }
    internal static bool IsMic(MMDevice d)=>d.DataFlow==DataFlow.Capture &&
        MixerMicrophone.Input(d.FriendlyName,EndpointKind(d));
    private static readonly PropertyKey EndpointAssociation = new(new Guid("b3f8fa53-0004-438e-9003-51a46e139bfc"),39);
    internal static bool CallAudio(MMDevice input)
    {
        string? association=null;
        try { association=input.Properties[EndpointAssociation].Value as string; }
        catch(System.Runtime.InteropServices.COMException) { }
        return MixerMicrophone.CallAudio(association,input.FriendlyName);
    }
    private static string? ResolveMic(MMDeviceEnumerator system,string? preferred)
    {
        var sources=new List<(string Id,string Name)>();
        foreach(var d in system.EnumerateAudioEndPoints(DataFlow.Capture,DeviceState.Active))
        using(d) if(IsMic(d) && (string.Equals(preferred,d.ID,StringComparison.OrdinalIgnoreCase)||!CallAudio(d)))
            sources.Add((d.ID,d.FriendlyName));
        string? Default(Role role)
        {
            try{return CurrentDevice(system,DataFlow.Capture,role);}
            catch(System.Runtime.InteropServices.COMException){return null;}
        }
        return MixerMicrophone.Pick(preferred,Default(Role.Multimedia),Default(Role.Communications),sources);
    }
    private System.Windows.Forms.Timer? voiceWatch;
    private void StopVoice()
    {
        voiceWatch?.Stop();
        voiceWatch?.Dispose();
        voiceWatch=null;
        var prior=voiceFilter;
        voiceFilter=null;
        try{prior?.Dispose();}
        finally
        {
            relayLease?.Dispose();
            relayLease=null;
            filterOutput=null;
            filterMask=0;
            Disposed-=DisposeVoice;
        }
    }
    private void DisposeVoice(object? sender,EventArgs e)=>StopVoice();
    private void ShowMicFilter(Form owner,Func<int> micMask)
    {
        using var dialog=new RForm { Text="Mic filter",ClientSize=new Size(540,475) };
        using var devices=new MMDeviceEnumerator();
        using var clock=new System.Windows.Forms.Timer {Interval=40};
        var source=new RComboBox {DropDownStyle=ComboBoxStyle.DropDownList,AccessibleName="Microphone"};
        var sink=new RComboBox {DropDownStyle=ComboBoxStyle.DropDownList,AccessibleName="Filtered output"};
        var ids=new List<string>();
        var outputs=new List<string?>{null};
        sink.Items.Add("Private test · meters only");
        string? preferred=filterInput;
        try
        {
            preferred=voiceFilter!=null?filterInput:ResolveMic(devices,preferredMic);
            foreach(var d in devices.EnumerateAudioEndPoints(DataFlow.Capture,DeviceState.Active))
            using(d){if(!IsMic(d))continue;source.Items.Add((CallAudio(d)?"Call audio · ":"")+d.FriendlyName);ids.Add(d.ID);}
            foreach(var d in devices.EnumerateAudioEndPoints(DataFlow.Render,DeviceState.Active))
            using(d)
            {
                if(MixerSystemEndpoint.Identify(d.DeviceFriendlyName,d.FriendlyName)<0 &&
                   !CreatorFeeds.IsPort(d.FriendlyName,CreatorFeeds.ChatDevice))continue;
                sink.Items.Add(d.FriendlyName);outputs.Add(d.ID);
            }
        }
        catch(Exception){ }
        source.SelectedIndex=ids.IndexOf(preferred??"");
        sink.SelectedIndex=voiceFilter==null?0:Math.Max(0,outputs.IndexOf(filterOutput));
        bool heavy=HeavyFilter();
        long checkedFilter=Environment.TickCount64;
        ApplySuppression(heavy);
        var light=CreateHudLink("Light","Light suppression");
        var strong=CreateHudLink("Heavy","Heavy suppression");
        var info=CreateHudLabel("",10,HudMuted);
        var status=CreateHudLabel("",9,HudText);
        var start=CreateHudLink("Start private test","Start microphone filter");
        var stop=CreateHudLink("Off","Stop microphone filter");
        var before=new Panel {BackColor=HudBackground};
        var after=new Panel {BackColor=HudBackground};
        var raw=new Panel {BackColor=Color.MediumPurple,Dock=DockStyle.Left,Width=0};
        var clean=new Panel {BackColor=Color.Turquoise,Dock=DockStyle.Left,Width=0};
        before.Controls.Add(raw);after.Controls.Add(clean);
        void Put(Control control,int x,int y,int w,int h)
        {
            control.Dock=DockStyle.None;
            control.SetBounds(x,y,w,h);
            dialog.Controls.Add(control);
        }
        Put(CreateHudLabel("Microphone",10,HudText),16,8,500,26);
        Put(source,16,37,506,34);
        Put(light,16,82,249,45);Put(strong,273,82,249,45);
        Put(info,16,132,506,45);
        Put(CreateHudLabel("Input",9,HudText),16,180,84,24);Put(before,104,185,418,13);
        Put(CreateHudLabel("Filtered",9,HudText),16,211,84,24);Put(after,104,216,418,13);
        Put(CreateHudLabel("Output",10,HudText),16,245,490,24);Put(sink,16,271,506,34);
        Put(status,16,309,506,52);
        Put(CreateHudLabel("Choose CABLE Output in chat. Mute PC affects this mic in other apps. Audience mute affects the stream only.",9,HudText),16,361,506,42);
        Put(start,16,403,335,48);Put(stop,360,403,162,48);
        var inDb=CreateHudLabel("—",9,HudMuted);
        var outDb=CreateHudLabel("—",9,HudMuted);
        before.Width=after.Width=319;
        Put(inDb,432,180,96,24);Put(outDb,432,211,96,24);
        void UpdateView()
        {
            bool on=voiceFilter!=null;
            source.Enabled=!on && creatorMic==null && micMonitor==null;sink.Enabled=!on;
            light.Activated=!heavy;strong.Activated=heavy;
            strong.Text=heavy?"✓ Heavy":"Heavy";
            light.Text=heavy?"Light":"✓ Light";
            info.Text=heavy?"Heavy saved · Strong room noise reduction. Very quiet speech may fade.":"Light saved · Gentle gate for fans and steady room noise.";
            stop.Enabled=on;start.Enabled=!on && source.SelectedIndex>=0;
            start.Text=sink.SelectedIndex==0?"Start private test":"Send filtered mic";
            status.Text=on?(filterOutput==null?"Private test active. Closing stops capture.":"Live · Filter stays on after closing. Select the receiving virtual mic in chat. Use Off here to stop."):
                sink.SelectedIndex==0?"No recording or output. Compare both meters while speaking. Choose a virtual output to use the filter in other apps.":
                "Check your routing before sending. Use a dedicated input routed only to chat. Do not loop it back to this microphone.";
        }
        void Mode(bool value)
        {
            try{MixerProfileStore.User.Write("wx_filter_heavy",value?"1":"0");}
            catch(Exception){status.Text="Could not save the filter. Please try again.";return;}
            heavy=value;
            ApplySuppression(heavy);
            UpdateView();
        }
        light.Click+=(_,_)=>Mode(false);strong.Click+=(_,_)=>Mode(true);
        source.SelectionChangeCommitted+=(_,_)=>{
            if(source.SelectedIndex<0)return;
            try{ChooseMicrophone(ids[source.SelectedIndex]);UpdateView();}
            catch(Exception){status.Text="Could not save this microphone preference.";}
        };
        sink.SelectedIndexChanged+=(_,_)=>UpdateView();
        stop.Click+=(_,_)=>{StopVoice();UpdateView();};
        start.Click+=(_,_)=>{
            if(feeds!=null && sink.SelectedIndex!=0){status.Text="Use the Voice Chat Mic row for real-time routing. Pause routing in Settings to use a separate relay.";return;}
            if(voiceFilter!=null || relayLease!=null || source.SelectedIndex<0 || sink.SelectedIndex<0)return;
            try
            {
                var outputId=outputs[sink.SelectedIndex];
                using var destination=outputId==null?null:devices.GetDevice(outputId);
                int scope=CreatorFeeds.RelayMask(destination?.FriendlyName);
                if(MixerMute.BlockFilter(micMask(),scope)){
                    status.Text="Microphone muted. Check the Mic strip before starting.";return;
                }
                if(!MixerOutputLease.Shared.TryAcquireRelay(outputId,out relayLease))
                {
                    status.Text="Another audio route is active. Use Voice Chat Mic in the active mixer or stop routing first. Private test remains available.";
                    return;
                }
                filterInput=ids[source.SelectedIndex];filterOutput=outputId;filterMask=scope;
                using var mic=devices.GetDevice(filterInput);
                if(destination!=null && mic.DeviceFriendlyName==destination.DeviceFriendlyName)
                    throw new InvalidOperationException("Feedback risk");
                voiceFilter=new MicStream();
                voiceFilter.Cleaner.Heavy=heavy;
                voiceFilter.Start(mic,destination);
                Disposed+=DisposeVoice;
                voiceWatch=new(){Interval=400};
                voiceWatch.Tick+=(_,_)=>{if(voiceFilter?.Failed==true)StopVoice();};
                voiceWatch.Start();
                UpdateView();
            }
            catch(Exception ex)
            {
                StopVoice();UpdateView();
                Logger.WriteLine("Mic filter unavailable: "+ex.GetType().Name);
                status.Text="Filter off. Check microphone access, format and virtual output. Use separate input and output devices.";
            }
        };
        clock.Tick+=(_,_)=>{
            if(Environment.TickCount64-checkedFilter>=750){
                checkedFilter=Environment.TickCount64;
                bool saved=HeavyFilter();
                if(saved!=heavy){heavy=saved;ApplySuppression(heavy);UpdateView();}
            }
            if(stop.Enabled && voiceFilter==null){UpdateView();status.Text="Filter stopped. Check the audio devices.";}
            before.BackColor=after.BackColor=Color.FromArgb(28,51,93);
            raw.BackColor=Color.FromArgb(182,124,255);clean.BackColor=Color.Turquoise;
            string Db(float peak)=>peak<.0001f?"< −80 dBFS":$"{20*MathF.Log10(peak):F0} dBFS";
            inDb.Text=voiceFilter==null?"Off":Db(voiceFilter.Cleaner.Before);
            outDb.Text=voiceFilter==null?"Off":Db(voiceFilter.Cleaner.After);
            int WidthFor(float peak)=>(int)(before.ClientSize.Width*Math.Clamp(1+MathF.Log10(Math.Max(.001f,peak))/3,0,1));
            raw.Width=WidthFor(voiceFilter?.Cleaner.Before??0);
            clean.Width=WidthFor(voiceFilter?.Cleaner.After??0);
        };
        UpdateView();clock.Start();
        try {ScreenNavigation.Show(owner,dialog);}
        finally {if(filterOutput==null)StopVoice();}
    }
}
