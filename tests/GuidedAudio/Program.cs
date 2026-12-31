using GHelper;
using System.Text.Json;
using static GHelper.AudioStep;

int count=0;
void Assert(bool ok,string name)
{
    if(!ok)throw new Exception(name);
    Console.WriteLine($"PASS {++count}: {name}");
}
var vod=new AudioPlan(true);
var live=new AudioPlan(false);
AudioStep Check(AudioPlan p,bool mixer=false,bool tracks=false,bool pair=false,bool labels=false,
    bool problem=false,string boot="A",bool busy=false,bool partial=false,bool disabled=false)
    =>p.Next(boot,busy,problem,mixer||partial,mixer,tracks,tracks,pair||disabled,pair,labels);
Assert(Check(vod)==Potato,"clean VOD");
Assert(Check(live)==Potato,"clean live");
Assert(Check(vod,pair:true)==Potato,"keep healthy cable");
Assert(Check(vod,true,false,true)==Migrate,"Banana to Potato");
Assert(Check(live,true,true,true,true)==Ready,"keep Potato for live");
Assert(Check(vod,partial:true)==Inspect,"partial mixer");
Assert(Check(vod,disabled:true)==Inspect,"disabled cable");
Assert(Check(vod,true,true,true,true,AudioPlan.Conflict(5,6,1,1))==Inspect,"five Code 10 devices plus healthy pair");
Assert(AudioPlan.Conflict(0,2,1,1) && AudioPlan.Conflict(0,1,2,1),"duplicate PnP and endpoint");
Assert(Check(vod,busy:true)==Busy,"vendor running");
AudioPlan RoundTrip(AudioPlan value)=>JsonSerializer.Deserialize<AudioPlan>(JsonSerializer.Serialize(value))!;
var pending=RoundTrip(new(true,"A",Potato));
Assert(Check(pending)==Restart && Check(pending,true,true)==Restart,"repeat and reopen before reboot");
Assert(Check(pending with {Batch=true},true,true)==Cable,"one restart when mixer visible and clean exit");
Assert(Check(pending with {Batch=true},true,true,true)==Restart,"do not repeat cable");
Assert(Check(pending,true,true,boot:"B")==Cable,"verify after reboot");
var cable=RoundTrip(new(true,"B",Cable));
Assert(Check(cable,true,true,boot:"B")==Restart,"no second cable launch");
Assert(Check(cable,true,true,true,boot:"C")==Labels,"new boot checks labels");
Assert(Check(cable,true,true,true,true,boot:"C")==Ready,"verified");
Assert(Check(RoundTrip(new(true,"A",Migrate)),pair:true,boot:"B")==Potato,"migration survives restart");
const string adapter="VB-Audio Voicemeeter VAIO";
string[] originals=["Voicemeeter Input","Voicemeeter In 1","Voicemeeter In 2","Voicemeeter In 3","Voicemeeter In 4","Voicemeeter In 5","Voicemeeter AUX Input","Voicemeeter VAIO3 Input"];
string[] expected=["System Sounds","Game","Chat","Apps - Browser + Music","VOD 2","VOD 3","Audience","VOD 1"];
for(int i=0;i<originals.Length;i++)
{
    string label="WinXotic "+expected[i];
    Assert(MixerSystemEndpoint.Identify(adapter,originals[i]+" ("+adapter+")")==i &&
        MixerSystemEndpoint.Alias(i)==label && MixerSystemEndpoint.Identify(adapter,label)==i &&
        MixerSystemEndpoint.Canonical(label)==originals[i],"stock and recreated alias "+label);
}
Assert(MixerSystemEndpoint.Identify("Realtek",originals[0])==-1 &&
    MixerSystemEndpoint.Identify(adapter,"My custom name")==-1,"ignore unrelated and custom");
Assert(MixerSystemEndpoint.Identify(adapter+"3",originals[7])==7 &&
    MixerSystemEndpoint.Identify(adapter+"3",originals[0])==-1,"dedicated VAIO3 adapter");
Assert(AudioPlan.ChatPort("CABLE Input (VB-Audio Virtual Cable)",true) &&
    !AudioPlan.ChatPort("CABLE In 16ch (VB-Audio Virtual Cable)",true) &&
    AudioPlan.ChatPort("CABLE Output (VB-Audio Virtual Cable)",false),"one cable plus its 16ch port");
