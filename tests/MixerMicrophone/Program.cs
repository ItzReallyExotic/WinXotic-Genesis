using GHelper;

// Simulated endpoint lists only. This executable never opens an audio device.
var cetra=("h", "Headset (ROG CETRA TRUE WIRELESS)");
var array=("a", "Microphone Array (Realtek(R) Audio)");
var cable=("c", "CABLE Output (VB-Audio Virtual Cable)");
var speakers=("s", "Stereo Mix (Realtek(R) Audio)");
var volume=new PersonalVolume();
float windows=1,personal=.92f;
int writes=0;
void CheckVolume(float expected){
    volume.Sync(()=>windows,()=>personal,v=>{windows=v;writes++;},v=>{personal=v;writes++;});
    if(windows!=expected || personal!=expected)throw new Exception("Master mismatch");
}
CheckVolume(1);
foreach(float v in new[]{.98f,.74f,.01f,0f,.02f,1f}){windows=v;CheckVolume(v);}
foreach(float v in new[]{.92f,.33f,0f,.01f,1f}){personal=v;CheckVolume(v);}
windows=.34f;personal=.45f;CheckVolume(.34f);
volume=new();personal=.92f;CheckVolume(.34f);
int settled=writes;
for(int i=0;i<100;i++)CheckVolume(.34f);
if(writes!=settled)throw new Exception("Notification loop");
volume=new();windows=.51f;personal=.35f;
for(int i=0;i<100;i++)volume.Sync(()=>windows,()=>personal,v=>throw new Exception("Rounding feedback"),v=>{personal=.5099f;writes++;});
if(writes!=settled+1)throw new Exception("Repeated device writes");
Console.WriteLine("PASS absolute startup 100/92, Windows and Personal changes, limits, reconnect, coalescing and rounding");
var external=("u","USB microphone");
string? Input(string? failed,bool muted,params (string Id,string Name)[] devices)=>
    AxiomAudioRoute.Input("u","a","a",null,devices,failed,id=>muted&&id=="u");
var preferredInput=Input(null,false,array,external);
var backupInput=Input(null,false,array);
if(preferredInput!="u" || backupInput!="a" || Input(null,false,cable)!=null ||
   Input(null,true,external,array)!=null || Input("u",false,external,array)!="a" ||
   AxiomAudioRoute.Input(null,"u","a",null,[array,external],null,_=>false)!="u")
    throw new Exception("Mixer priority, fallback or mute");
void Route(bool allowed,bool starting,bool running,string? actual,string? desired,AxiomAudioRoute.Action expect){
    if(AxiomAudioRoute.Compare(allowed,starting,running,actual,desired)!=expect)throw new Exception("Route reconciliation");
}
Route(true,false,true,"a",preferredInput,AxiomAudioRoute.Action.Switch);
Route(true,false,true,"u",backupInput,AxiomAudioRoute.Action.Switch);
Route(true,false,true,"a",null,AxiomAudioRoute.Action.Stop);
Route(true,false,false,null,null,AxiomAudioRoute.Action.Keep);
Route(true,false,false,null,preferredInput,AxiomAudioRoute.Action.Recover);
Route(true,false,true,"u",preferredInput,AxiomAudioRoute.Action.Keep);
Route(false,false,false,null,preferredInput,AxiomAudioRoute.Action.Keep);
Route(true,true,false,null,preferredInput,AxiomAudioRoute.Action.Keep);
Console.WriteLine("PASS mixer priority, missed change, failure, mute, disconnect, reconnect, disabled and stable listening");
int checks=0;
foreach(var (association,label,expected) in new[]{
    (@"{1}.BTHENUM\{0000",cetra.Item2,true),
    (@"bthhfenum\audio","Headset",true),
    ("","Hands-Free AG Audio",true),
    (@"{1}.HDAUDIO\FUNC",array.Item2,false),
    (@"USB\VID","Wireless headset",false)})
{
    if(MixerMicrophone.CallAudio(association,label)!=expected)throw new Exception("Call audio classification");
    checks++;
}
var headphones=("h","Headphones (ROG CETRA TRUE WIRELESS)");
var onboard=("r","Speakers (Realtek(R) Audio)");
var usb=("u","USB DAC");
var system=("v","WinXotic System Sounds (VB-Audio Voicemeeter VAIO)");
void Listener(string? expected,string? preferred,string? alternate,string? normal,params (string Id,string Name)[] active)
{
    var id=MixerMicrophone.PickListener(preferred,alternate,null,normal,active);
    if(id!=expected)throw new Exception($"Listener expected {expected}, got {id}");
    checks++;
}
Listener("h","h","r","v",system,onboard,headphones);
Listener("r","h","r","v",system,onboard,usb);
Listener("r","h",null,"u",usb,onboard);
Listener("h","h","r","r",headphones,onboard);
Listener("u",null,null,"u",usb,onboard);
Listener("r",null,null,"v",system,onboard);
Listener("u","h","u","v",system,onboard,usb);
Listener(null,"h",null,"v",system);
void Expect(string scenario, string? expected, string? preferred, string? normal,
    string? comms, params (string Id,string Name)[] active)
{
    string? actual=MixerMicrophone.Pick(preferred,normal,comms,active);
    if(actual!=expected)
        throw new InvalidOperationException($"{scenario}: expected {expected??"none"}, got {actual??"none"}");
    checks++;
}

Expect("first run", "a", null, "a", "h", cetra, array);
Expect("communications fallback", "h", null, null, "h", array, cetra);
Expect("stable fallback", "a", null, null, null, cetra, array);
Expect("reordered endpoints", "a", null, null, null, array, cetra);
Expect("no physical source", null, null, "c", "s", speakers, cable);
Expect("no endpoints", null, null, null, null);
Expect("blank data", null, "", "b", " ", (" ", "Headset"), ("b", "  "));
Expect("explicit virtual source rejected", "a", "c", "a", "h", array, cable, cetra);
Expect("virtual Windows defaults", "a", null, "c", "s", array, speakers, cable);
Expect("same model, distinct endpoint", "second", "second", "h", "a", cetra, ("second",cetra.Item2));

const string saved="H";
Expect("saved preference beats both defaults", "h", saved, "a", "a", array, cetra);
Expect("unplug", "a", saved, "h", "a", array, cable);
Expect("all disconnected", null, saved, "c", null, cable);
Expect("replug", "h", saved, "a", "a", cable, array, cetra);
Expect("identity casing", "h", null, "H", "a", array, cetra);
foreach(string name in new[]{
    "Voice Chat Mic (BEACN Mix Create)", "Mic (NVIDIA Broadcast)", "SteelSeries Sonar - Microphone",
    "Voicemeeter Out B2", "Wave Link MicrophoneFX", "Voicemod Virtual Audio Device", "Stereo Mix",
    "Loopback", "Microphone (Steam Streaming Microphone)", "CABLE Output (VB-Audio Virtual Cable)"})
{
    Expect(name+" excluded", null, null, "v", "v", ("v",name));
    Expect(name+" invalid selection", "h", "v", "h", "h", ("v",name), cetra);
}
foreach(string name in new[]{"BEACN Mic", "Elgato Wave XLR", "USB Audio Device", "SteelSeries Arctis"})
    Expect(name+" physical", "m", null, "m", null, ("m",name));

Expect("Cetra missing with other default","a",saved,"u","u",("u","USB Microphone"),array);
foreach(var test in new[]{(cetra.Item2,5,true),(array.Item2,4,true),(cable.Item2,2,false),("Line In",2,false),("Steam Streaming Microphone",4,false),("Mic (USB)",4,true),("Speakers",1,false)}){
    if(MixerMicrophone.Input(test.Item1,test.Item2)!=test.Item3)throw new Exception(test.Item1);
    checks++;
}
foreach(var test in new[]{("Headphones (Cetra)",3,true),("Speakers (Realtek)",1,true),("Voicemeeter In 4",1,false),("CABLE Input (VB-Audio)",1,false),("Steam Streaming Speakers",1,false)}){
    if(MixerMicrophone.Output(test.Item1,test.Item2)!=test.Item3)throw new Exception(test.Item1);
    checks++;
}
for(int mask=0;mask<32;mask++)
{
    var routes=new Dictionary<string,bool>{{"Mic.1",(mask&1)!=0},{"Mic.2",(mask&2)!=0},{"Mic.3",(mask&4)!=0},{"Mic.4",(mask&8)!=0},{"Mic.5",(mask&16)!=0},{"Game.1",true}};
    if(MixerMicrophone.HasRoute(routes)!=(mask!=0))throw new Exception("Mic routing guard failed");
    checks++;
}
Console.WriteLine($"PASS {checks} microphone selection and routing checks");

static void CheckPrivacy(bool value,string description){
    if(!value)throw new Exception(description);
    Console.WriteLine("PASS "+description);
}
var first=new FakeSwitch("first");
var second=new FakeSwitch("second");
using var privacy=new MicPrivacy();
string? chosen=first.Id;
void Sync()=>privacy.Sync(()=>chosen,id=>id==first.Id?first:second);
Sync();
CheckPrivacy(!privacy.Held && first.Writes==0,"Startup never mutes from legacy saved state");
privacy.Hold();Sync();Sync();
CheckPrivacy(first.Muted && first.Writes==1 && !second.Muted,"Only selected endpoint muted once");
CheckPrivacy(privacy.Release(()=>chosen)&&!first.Muted,"Explicit release restores owned mute");
first.Muted=true;privacy.Hold();Sync();privacy.Release(()=>chosen);
CheckPrivacy(first.Muted,"Existing Windows mute preserved");
first.Muted=false;privacy.Hold();Sync();first.ChangedExternally=true;
privacy.Release(()=>chosen);CheckPrivacy(first.Muted,"External mute change preserved");
first.ChangedExternally=false;first.Muted=false;privacy.Hold();Sync();chosen=second.Id;Sync();
CheckPrivacy(first.Muted && second.Muted && first.Closed,"Follow replacement without opening previous input");
privacy.Release(()=>chosen);CheckPrivacy(first.Muted&&!second.Muted,"Release selected only");
chosen=null;privacy.Hold();Sync();
CheckPrivacy(privacy.Held && privacy.Status.Contains("unverified"),"Missing device reports uncertainty");
chosen=second.Id;second.Blocked=true;Sync();
CheckPrivacy(!second.Muted && privacy.Status.Contains("unverified"),"Read back denied mute");
second.Blocked=false;Sync();second.Blocked=true;
CheckPrivacy(!privacy.Release(()=>chosen)&&privacy.Held&&second.Muted,"Denied release holds mixer mute");
second.Blocked=false;privacy.Dispose();
CheckPrivacy(second.Muted,"Exit never opens input");
int resumeChecks = 0;
foreach (bool enabled in new[]{false,true})
foreach (bool audience in new[]{false,true})
foreach (bool blocked in new[]{false,true})
foreach (bool replacement in new[]{false,true})
foreach (int mute in new[]{0, 2, 4, 63})
foreach (int plan in new[]{0, 2, 4, 62})
{
    var firstChoice = MicResume.Change(null,"selected",62,enabled ? 62 : 0);
    var finalChoice = MicResume.Change(firstChoice,"selected",2,audience ? 2 : 0);
    var reopened = MicResume.Parse(System.Text.Json.JsonSerializer.Serialize(finalChoice))!;
    int actual = reopened.Allowed(replacement ? "fallback" : "selected","selected",plan,mute,blocked);
    int expected = blocked || replacement ? 0 : ((enabled ? 60 : 0) | (audience ? 2 : 0)) & plan & ~mute;
    if (actual != expected) throw new Exception("Microphone restore changed sends");
    resumeChecks++;
}
var remembered=new MicResume("selected",62);
var restored=MicResume.Parse(System.Text.Json.JsonSerializer.Serialize(remembered));
if(!remembered.CanRetry(restored,0,false) || remembered.CanRetry(null,0,false) ||
   remembered.CanRetry(new("selected",0),0,false) || remembered.CanRetry(new("other",62),0,false) ||
   remembered.CanRetry(restored,63,false) || remembered.CanRetry(restored,0,true) ||
   remembered.Allowed("other","selected",62,0,false)!=0 ||
   remembered.Allowed("selected","selected",62,0,false)!=62)
    throw new Exception("Delayed mic restore ignored device consent or revocation");
Console.WriteLine("PASS delayed startup, matching saved sends, mute, revocation and replacement");
if(MicResume.Parse("broken")!=null || MicResume.Parse("{}")!=null ||
   new MicResume("fallback",62).Allowed("fallback","offline",62,0,false)!=0 ||
   MicResume.Change(new MicResume("old",62),"new",2,2).Sends!=2)
    throw new Exception("Unexpected device consent");
Console.WriteLine($"PASS {resumeChecks} simulated mic and Audience restore cases plus invalid preferences");
sealed class FakeSwitch(string id):IMicSwitch{
    private bool muted;
    public int Writes;
    public bool Closed,Blocked;
    public string Id=>id;
    public bool Muted{get=>muted;set{Writes++;if(!Blocked)muted=value;}}
    public bool ChangedExternally{get;set;}
    public void Dispose()=>Closed=true;
}
