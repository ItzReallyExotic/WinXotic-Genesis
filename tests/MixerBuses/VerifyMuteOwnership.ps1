# Exercise production mute and hardware handlers with isolated in-memory sessions.
$ErrorActionPreference="Stop"
$src=Get-Content "$PSScriptRoot/../../app/Settings.MixDesk.cs" -Raw
function Get-TestSection([string]$begin,[string]$end){
 $index=$src.IndexOf($begin)
 $src.Substring($index,$src.IndexOf($end,$index)-$index)
}
$code=@"
using System;
using System.Linq;
using System.Collections.Generic;
public class MuteHarness {
sealed class Info{
 public Dictionary<string,int> MutedBuses=new(),Modes=new();
 public Dictionary<string,float> Draft=new();
 public Dictionary<string,bool> Routes=new();
 public int MicSends=0;
}
Info Data=new();
class Member {public string Key="app"; public float Gain; public float Read()=>Gain;}
Member[] Inputs={new Member{Gain=.2f},new Member{Gain=.8f}};
Member[] Members(string key)=>Inputs;
bool Allowed(string key,int row)=>row==1||row==3;
bool OutputOn()=>true;
bool Monitoring()=>false;
void ToggleMonitor(){}
void Commit(){}
void CommitSafety(){}
bool midiOverflow=false;
void ApplyExclusion(Member input){}
void Redraw(){}
void Notice(string text){}
bool Studio(string key)=>key=="Mic";
void Set(string key,float? level,bool? muted){}
string[] Strips={"Mic","Game"};
int selected=0,offset=0,perPage=2;
string focus="";
bool audienceFocus=false;
bool Paused()=>true;
void OutputSetup(){}
float written;
void Level(string key,bool audience,float gain)=>written=gain;
$(Get-TestSection 'private int Mask' 'private static void TogglePair')
$(Get-TestSection 'internal void HardwareCommand' 'private void Listen')
$(Get-TestSection 'private readonly HashSet<string> personalMutes' 'internal void ExcludeSessions')
public static string Test(){
 var t=new MuteHarness();
 t.Data.MutedBuses["Mic"]=56;
 t.HardwareCommand("mute",0); t.HardwareCommand("channelmute",0);
 if(t.Data.MicSends!=0||t.Mask("Mic")!=56)throw new Exception("hardware rearmed");
 t.ToggleMute("Mic",0);
 if(t.Data.MicSends!=10||t.Mask("Mic")!=56)throw new Exception("prior bus exclusions lost");
 t.HardwareCommand("channel",1);t.HardwareCommand("gain",5);
 if(Math.Abs(t.written-.85f)>.001)throw new Exception("wrong hardware gain");
 t.HardwareCommand("overflow",0);
 if(!t.midiOverflow||t.Data.MicSends!=0||t.Mask("Mic")!=63||t.Mask("Game")!=63)throw new Exception("overflow failed open");
 t.HardwareCommand("midiready",0);
 if(t.midiOverflow||t.Data.MicSends!=0||t.Mask("Mic")!=63)throw new Exception("unsafe reconnect");
 bool a=false,b=true,c=true;
 foreach(bool flag in new[]{true,true,false,false}){
   t.OwnMute("sessionA",flag,()=>a,x=>a=x);
   t.OwnMute("sessionB",flag,()=>b,x=>b=x);
   t.OwnMute("replacement",false,()=>c,x=>c=x);
   if(a!=flag||!b||!c)throw new Exception("session ownership");
 }
 return "PASS both hardware mic buttons, explicit arm with VOD masked, grouped gain, owned/external/replacement mutes";
}
}
"@
Add-Type -TypeDefinition $code
[MuteHarness]::Test()
