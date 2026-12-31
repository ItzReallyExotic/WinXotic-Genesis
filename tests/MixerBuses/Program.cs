using GHelper;
using NAudio.Wave;
using NAudio.CoreAudioApi;
using NAudio.Wave.SampleProviders;
using System.Diagnostics;

static void Require(bool ok,string description)
{
    if(!ok)throw new InvalidOperationException(description);
}

// Use a unique test name. Never open or block the live audio lease.
static MixerOutputLease Lease(Guid token)=>new($@"Local\WinXoticMixer.OutputTest.{token:N}");
if(args is ["--lease-child",var token,var mode])
{
    var remote=Lease(Guid.Parse(token));
    Require(remote.TryAcquireRelay(null,out var privateTest) && privateTest==null,"Private test blocked");
    if(mode=="relay")
    {
        Require(!remote.TryAcquireRelay("CABLE Input",out var denied) && denied==null,"Child relay bypassed mixer");
    }
    else
    {
        using var denied=remote.TryAcquire();
        Require(denied==null,"Child mixer bypassed relay");
    }
    return;
}
Require(MixerTrees.Parents().ContainsKey(Environment.ProcessId),"Windows process snapshot unavailable");
{
    const string game=@"C:\TEST\GAME\CLIENT.EXE", music=@"C:\TEST\MUSIC\CLIENT.EXE";
    string first=MixerRouting.SessionKey("original","client",game);
    string second=MixerRouting.SessionKey("original","client",music);
    Require(first!=second,"Different executables with the same basename merged");
    Dictionary<string,string> rules=[], groups=[];
    MixerRouting.Assign(rules,groups,game,"Game");
    MixerRouting.Assign(rules,groups,music,"Music");
    rules=System.Text.Json.JsonSerializer.Deserialize<Dictionary<string,string>>(System.Text.Json.JsonSerializer.Serialize(rules))!;
    Require(MixerRouting.Group(rules,groups,first,game)=="Game" &&
        MixerRouting.Group(rules,groups,second,music)=="Music","App rules lost on profile reload");
    var scan=new MixerRouting.Scan();
    for(int i=0;i<4;i++)scan.AddPort(i,"port"+i);
    foreach(var (name,port) in new[]{("Game",1),("Chat",2),("System",0),("Music",3),("Browser",3),("Alerts",3),("Aux",3),("custom_12",3)})
        Require(scan.Destination(name)=="port"+port,"Incorrect destination for "+name);
    Require(scan.Destination("Solo")==null && scan.Destination("Mic")==null,"Reserved routes accepted");
    Require(!scan.Confirm(10,game,"Game","before","physical") && scan.Held(10),"Unverified Windows move acknowledged");
    Require(scan.Confirm(20,music,"Music","music","port3") && !scan.Held(20),"Independent app blocked");
    var move=scan.Waiting[10];
    var ignored=new MixerRouting.Scan();
    ignored.AddPort(1,"port1");
    Require(!ignored.Confirm(10,game,"Game","before","physical") && ignored.Waiting[10]==move,"Ignored route not held");
    var recreated=new MixerRouting.Scan();
    recreated.AddPort(1,"port1");
    Require(!recreated.Confirm(10,game,"Game","after","physical") && recreated.Waiting[10]!=move,"Recreated session not retried");
    Require(recreated.Confirm(11,game,rules[game],"child","port1") && recreated.Confirm(12,game,rules[game],"sibling","port1"),"Sibling sessions not assigned");
    recreated.Observe(12,"old");
    Require(recreated.Held(12) && !recreated.Held(11),"Endpoint overlap leaked or blocked sibling");
    MixerRouting.Assign(rules,groups,game,"Chat");
    Require(MixerRouting.Group(rules,groups,"new endpoint",game)=="Chat" && rules[music]=="Music","Reassignment affected unrelated app");
    var moved=new MixerRouting.Scan();
    moved.AddPort(2,"chat");
    Require(moved.Confirm(31,game,rules[game],"restarted","chat"),"Restart lost rule");
    moved.AddPort(2,"duplicate");
    Require(!moved.Confirm(32,game,"Chat","copy","chat"),"Ambiguous port accepted");
    moved.Observe(40,"unknown-a");moved.Observe(40,"unknown-b");
    Require(!moved.HasConflicts,"Unassigned app raised route conflict");
    MixerRouting.Assign(rules,groups,game,"Solo");
    Require(MixerRouting.Group(rules,groups,first,game)=="Solo" && groups["exe:"+game]=="Solo","Old app rule survived unassignment");
    Console.WriteLine("PASS application identity, all destinations, conflicting devices, ignored requests, recreation, sibling isolation, reassignment and profile reload");
}
{
    var parents=new Dictionary<int,int>{{1,0},{2,1},{3,2},{4,0}};
    var groups=new Dictionary<int,string>{{1,"Game"},{3,"Chat"},{4,"Music"}};
    HashSet<int> blocked=[],duplicates=[];
    MixerTrees.Resolve(parents,groups,[1,3,4],blocked,duplicates);
    Require(blocked.SetEquals([1]) && duplicates.Count==0,"Child leak or sibling interference");
    groups[3]="Game";
    blocked.Clear();
    MixerTrees.Resolve(parents,groups,[1,3,4],blocked,duplicates);
    Require(blocked.Count==0 && duplicates.SetEquals([3]),"Same-source tree counted twice");
    duplicates.Clear();
    MixerTrees.Resolve(parents,groups,[1,2,3,4],blocked,duplicates);
    Require(blocked.SetEquals([1]) && duplicates.Count==0,"Unassigned descendant or lost independent tap");
    MixerTrees.Resolve(new(),groups,[1,2,3,4],blocked,duplicates);
    Require(blocked.SetEquals(groups.Keys),"Missing ancestry did not fail closed");
    using var engine=new CreatorFeeds();
    var tone=new SignalGenerator(48000,2){Frequency=440,Gain=.5,Type=SignalGeneratorType.Sin};
    var gate=new CreatorFeeds.GuardedOutput(engine,tone);
    var probe=new float[960];
    gate.Read(probe,0,probe.Length);
    Require(probe.Any(v=>v!=0),"Output not live before contention");
    engine.HoldOutputs();
    for(int i=0;i<50;i++){
        gate.Read(probe,0,probe.Length);
        Require(probe.All(v=>v==0),"Contention unmuted a protected bus");
    }
    tone.Read(probe,0,probe.Length);
    Require(probe.Any(v=>v!=0),"Underlying personal source was silenced");
    Console.WriteLine("PASS Windows ancestry snapshot, tree conflicts, duplicate suppression and latched output isolation");
}
static void CheckChild(Guid token,string mode)
{
    var info=new ProcessStartInfo(Environment.ProcessPath!){UseShellExecute=false,CreateNoWindow=true};
    if(Path.GetFileNameWithoutExtension(info.FileName).Equals("dotnet",StringComparison.OrdinalIgnoreCase))
        info.ArgumentList.Add(typeof(MixerOutputLease).Assembly.Location);
    info.ArgumentList.Add("--lease-child");
    info.ArgumentList.Add(token.ToString());
    info.ArgumentList.Add(mode);
    using var child=Process.Start(info)!;
    Require(child.WaitForExit(15000) && child.ExitCode==0,"Cross-process lease test failed");
}
static void TestOutputOwnership()
{
    var token=Guid.NewGuid();
    var lease=Lease(token);
    using(var mixer=lease.TryAcquire())
    {
        Require(mixer!=null,"Cannot acquire mixer lease");
        Require(!lease.TryAcquireRelay("Voicemeeter AUX Input",out var denied) && denied==null,"Relay bypassed mixer");
        CheckChild(token,"relay");
    }
    Require(lease.TryAcquireRelay("CABLE Input",out var relay) && relay!=null,"Relay could not acquire after stop");
    using(relay)
    {
        Require(lease.TryAcquireRelay(null,out var test) && test==null,"Private test acquired a lease");
        Require(!lease.TryAcquireRelay("another device",out _),"Second relay bypassed ownership");
        CheckChild(token,"mixer");
    }
    using var reopened=lease.TryAcquire();
    Require(reopened!=null,"Denied child leaked lease after relay stop");
    Console.WriteLine("PASS cross-process mixer/relay exclusion, same-process denial, private test, stop/reopen");
}
TestOutputOwnership();

// In-memory data never reaches a device. The left channel changes sign,
// the right is silent for half of each block to distinguish RMS and peak.
float[] block=[.5f,.25f,-.5f,0];
static void Settle(FeedPair source)
{
    var silence=new float[MixerSend.RampFrames*2];
    source.Push(silence);
    foreach(var bus in source.Mix)bus.Read(silence,0,silence.Length);
}
var pair=new FeedPair();
{
    int[] rows=[1,3,2,4,5,0];
    float[] signal=Enumerable.Repeat(.375f,960).ToArray(),render=new float[960];
    for(int mask=0;mask<64;mask++){
        float Level(int row)=>MixerMute.Silent(mask,row,true)?0:1;
        pair.Set(new(1,1,1,1,1,1));
        Settle(pair);
        pair.Push(signal);
        foreach(var output in pair.Mix)output.Read(render,0,render.Length);
        pair.Push(signal); // queued before mute
        pair.Set(new(Level(1),Level(3),Level(2),Level(4),Level(5),Level(0)));
        pair.Push(signal);
        for(int i=0;i<rows.Length;i++){
            pair.Mix[i].Read(render,0,render.Length);
            float expected=(mask&(1<<rows[i]))==0?.375f:0;
            Require(render.All(x=>x==expected),$"First block mask {mask} row {rows[i]}");
            pair.Mix[i].Read(render,0,render.Length);
            Require(render.All(x=>x==expected),$"Held mute mask {mask} row {rows[i]}");
        }
        pair.Set(default);
        pair.Push(signal);
        Require(!pair.Active && pair.Meter()==default,"Muted meter retained peak or RMS");
        pair.Set(new(1,1,1,1,1,1));
        Require(pair.Meter()==default,"Stale peak after unmute");
        foreach(var output in pair.Mix){
            output.Read(render,0,render.Length);
            Require(render.All(x=>x==0),"Replayed muted input");
        }
    }
    Require(MixerMute.Silent(0,0,true,true)&&MixerMute.Silent(0,0,false),"Endpoint or route mute ignored");
    foreach(var (target,bits) in new (string?,int)[]{(null,0),("CABLE Input",4),("WinXotic Audience",2),
        ("Voicemeeter AUX Input",2),("Voicemeeter VAIO3 Input",8),("WinXotic VOD 1",8),
        ("WinXotic VOD 2",16),("Voicemeeter In 5",32),("WinXotic System Sounds",62),("Unknown",62)}){
        Require(CreatorFeeds.RelayMask(target)==bits,"Relay identity "+target);
        for(int mask=0;mask<64;mask++)
            Require(MixerMute.BlockFilter(mask,bits)==(mask==63 || (mask&bits)!=0),"Relay mute scope "+target);
    }
    Console.WriteLine("PASS 64 masks across six outputs, immediate silence, independent sends, meter reset, unmute and relay");
}
FeedGain[] isolated=[new(.5f,0),new(0,.5f),new(0,0,Chat:.5f),
    new(0,0,Vod2:.5f),new(0,0,Vod3:.5f),new(0,0,Personal:.5f)];
Require(pair.Mix.Length==isolated.Length,"Expected six buses");
for(int source=0;source<isolated.Length;source++)
{
    pair.Set(isolated[source]);
    Settle(pair);
    pair.Push(block);
    var meter=pair.Meter();
    Require(meter.L==.5f && meter.R==.25f && meter.RmsL==.5f &&
        Math.Abs(meter.RmsR-MathF.Sqrt(.03125f))<1e-6f,"Stereo peak/RMS mismatch");
    for(int dest=0;dest<pair.Mix.Length;dest++)
    {
        float[] samples=new float[4];
        float expected=source==dest?.25f:0;
        Require(pair.Mix[dest].Read(samples,0,4)==4 &&
            samples.SequenceEqual([expected,expected/2,-expected,0f]),$"Wrong bus gain {source} → {dest}");
    }
}
Console.WriteLine("PASS 36 send combinations and stereo peak/RMS");
Thread.Sleep(125);
Require(pair.Meter()==default,"Stale meter values");
pair.Set(new(1,1,1,1,1,1));
pair.Push(block);
pair.Set(default);
pair.Set(new(1,1,1,1,1,1));
foreach(var bus in pair.Mix)
{
    float[] samples=new float[4];
    Require(bus.Read(samples,0,4)==4 && samples.All(x=>x==0),"Muted samples replayed after unmute");
}
var other=new FeedPair();
other.Set(new(.5f,0));
var sum=new MixerBus();
sum.AddMixerInput(pair.Mix[0]);sum.AddMixerInput(other.Mix[0]);
Settle(pair);Settle(other);
pair.Push(block);
other.Push(block);
float[] summed=new float[4];
Require(sum.Read(summed,0,4)==4 && summed.SequenceEqual([.75f,.375f,-.75f,0f]),"Two-source summation");
Console.WriteLine("PASS meter expiry, six mute flushes, two-source sum");
var send=new MixerSend();
float[] ones=Enumerable.Repeat(1f,960).ToArray(),outBlock=new float[960];
float previous=0;
foreach(float target in new[]{1f,.2f,.93f,0f})
{
    send.Set(target);send.Push(ones);send.Read(outBlock,0,outBlock.Length);
    for(int i=0;i<480;i++)
    {
        float expected=target==0?0:previous+(target-previous)*Math.Min(1f,(i+1)/(float)MixerSend.RampFrames);
        Require(Math.Abs(outBlock[i*2]-expected)<.00002f && outBlock[i*2]==outBlock[i*2+1],"Ramp discontinuity");
    }
    previous=target;
}
Console.WriteLine("PASS 336-frame stereo ramp, gain retargets and mute");
var surround=new WaveFormat(44100,16,8);
var pcm=new byte[441*surround.BlockAlign];
var converter=new MixerInput(surround);
int frames=0;
float peakL=0,peakR=0;
StereoSink measure=s=>{
    frames+=s.Length/2;
    for(int i=0;i<s.Length;i+=2){
        peakL=Math.Max(peakL,Math.Abs(s[i]));peakR=Math.Max(peakR,Math.Abs(s[i+1]));
    }
};
for(int channel=0;channel<8;channel++)
{
    converter=new MixerInput(surround);
    frames=0;peakL=peakR=0;
    Array.Clear(pcm);
    for(int j=0;j<441;j++)pcm[j*16+channel*2+1]=64;
    for(int i=0;i<100;i++)converter.Push(pcm,measure);
    Require(frames==48000 && Math.Max(peakL,peakR)>.03f,$"Channel {channel} downmix or clock drift");
    if(channel is 0 or 4 or 6)Require(peakR==0,"Left leaked right");
    else if(channel is 1 or 5 or 7)Require(peakL==0,"Right leaked left");
    else Require(peakL==peakR,"Center imbalance");
}
var pipeline=new FeedPair();
pipeline.Set(new(1,0));
var busMix=new MixerBus();
busMix.AddMixerInput(pipeline.Mix[0]);
var sink=new MixerOutput(busMix,surround);
var rendered=new byte[pcm.Length];
void RoundTrip()
{
    converter.Push(pcm,pipeline.Accept);
    sink.Read(rendered,0,rendered.Length);
}
for(int i=0;i<50;i++)RoundTrip();
long allocated=GC.GetAllocatedBytesForCurrentThread();
for(int i=0;i<500;i++)RoundTrip();
allocated=GC.GetAllocatedBytesForCurrentThread()-allocated;
Require(allocated==0,$"Render/convert allocated {allocated} bytes");
Require(BitConverter.ToInt16(rendered,2)>2000 && BitConverter.ToInt16(rendered,0)==0,"Roundtrip front pair");
for(int c=2;c<8;c++)Require(BitConverter.ToInt16(rendered,c*2)==0,"Unexpected surround output");
Console.WriteLine("PASS all 7.1 channels, 44.1 kHz PCM16 ↔ 48 kHz float and 500 blocks with zero managed allocation");
if(args.Length==0)return;
if(args is ["--system"]){
    using var api=new MMDeviceEnumerator();
    using var physical=api.GetDefaultAudioEndpoint(DataFlow.Render,Role.Multimedia);
    using var port=api.EnumerateAudioEndPoints(DataFlow.Render,DeviceState.Active).Single(d=>CreatorFeeds.IsPort(d.FriendlyName,CreatorFeeds.BananaVod));
    Require(port.ID!=physical.ID && port.DeviceFriendlyName.StartsWith("VB-Audio"),"Need unused virtual port");
    using var router=new CreatorFeeds();
    router.Open(physical.ID,personalOnly:true);
    router.AttachSystem(port.ID,default);
    using var generator=new NAudio.Wave.WasapiOut(port,AudioClientShareMode.Shared,true,40);
    var tone=new SignalGenerator(48000,2){Gain=.002,Frequency=643,Type=SignalGeneratorType.Sin};
    generator.Init(new SampleToWaveProvider16(tone));generator.Play();
    float peak=0;
    for(int i=0;i<45;i++){Thread.Sleep(20);peak=Math.Max(peak,router.Meter(-1).L);}
    generator.Stop();
    Console.WriteLine("System input peak "+peak);
    Require(peak>.0001 && peak<.01 && !router.Fault,"System input");
    router.DetachSystem();
    Require(router.Meter(-1)==default,"Stale meter");
    return;
}
Require(args is ["--devices"],"Usage: MixerBuses [--devices | --system]");

// Only render silence. No app taps, microphone, endpoint policy writes or
// volume adjustments. Test the current physical listener and recovery on error.
if(EventWaitHandle.TryOpenExisting(@"Local\WinXoticMixer.DedicatedOutputs",out var busy))
{
    busy.Dispose();
    Console.WriteLine("SKIP Mixer outputs already in use");
    Environment.ExitCode=2;
    return;
}
using var devices=new MMDeviceEnumerator();
using var listener=devices.GetDefaultAudioEndpoint(DataFlow.Render,Role.Multimedia);
var before=(listener.AudioEndpointVolume.MasterVolumeLevelScalar,listener.AudioEndpointVolume.Mute);
using(var engine=new CreatorFeeds())
{
    engine.Open(listener.ID);
    Thread.Sleep(350);
    Console.WriteLine($"Opened Audience and {engine.VodEndpoint}. Chat {engine.HasChat}, VOD2 {engine.HasVod2}, VOD3 {engine.HasVod3}, Personal {engine.HasPersonal}");
    Require(engine.HasVod && engine.HasChat && engine.HasPersonal && engine.HasVod2 && engine.HasVod3,"Six outputs required");
    Require(!engine.SwitchListener("missing-endpoint") && engine.HasPersonal,"Lost listener on failed rebind");
    foreach(var candidate in devices.EnumerateAudioEndPoints(DataFlow.Render,DeviceState.Active))
    using(candidate)
    {
        if(candidate.ID==listener.ID || !(candidate.FriendlyName.Contains("Realtek",StringComparison.OrdinalIgnoreCase)||candidate.FriendlyName.Contains("CETRA",StringComparison.OrdinalIgnoreCase)))continue;
        Require(engine.SwitchListener(candidate.ID),"Cannot switch to physical speakers");
        Thread.Sleep(450);
        Require(!engine.Fault && engine.HasPersonal,"Failed after A/B switch");
        Console.WriteLine("PASS silent switch to "+candidate.FriendlyName);
        break;
    }
    Require(engine.SwitchListener(listener.ID),"Unable to reopen listener");
    Thread.Sleep(350);
    Require(!engine.Fault && engine.Count==0 && engine.Meter(0)==default,"Stream failure or unexpected capture");
}
using var after=devices.GetDefaultAudioEndpoint(DataFlow.Render,Role.Multimedia);
Require(listener.ID==after.ID && before==(after.AudioEndpointVolume.MasterVolumeLevelScalar,after.AudioEndpointVolume.Mute),
    "Default listening device, volume or mute changed");
Console.WriteLine("PASS silent six-output open, failed switch recovery and same-device rebind. Default and master unchanged.");
