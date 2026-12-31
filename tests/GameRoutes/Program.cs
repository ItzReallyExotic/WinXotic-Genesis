using System.Text.Json;
using GHelper;

static void Check(bool ok,string message){
    if(!ok)throw new Exception(message);
    Console.WriteLine("OK "+message);
}
string exe=@"C:\Games\Tide\Tide.exe";
string alt=@"D:\Other\Tide.exe";
var catalog=GameCaptureRouting.Catalog(JsonSerializer.Serialize(new object[]{
    new {Path=exe},new {Path="steam://run/123",Actions=new[]{new {Kind=2,TrackingExecutable=@"D:\Games\Other.exe"}}}}));
Check(catalog.Contains(exe.ToUpperInvariant()) && !catalog.Contains(alt) && catalog.Contains(@"D:\Games\Other.exe"),"Exact executable and storefront tracking path");
Check(!GameCaptureRouting.Recognized(alt,false,false,_=>false) &&
      GameCaptureRouting.Recognized(exe,false,true,_=>false) &&
      GameCaptureRouting.Recognized(alt,true,false,_=>false) &&
      GameCaptureRouting.Recognized(@"D:\Games\Demo\Binaries\Win64\Demo-Win64-Shipping.exe",false,false,_=>false),"Unknown, listed, tracked and game signature");
string maker=@"D:\Steam\steamapps\common\Sample Game\SampleGame.exe";
bool Payload(string p)=>Path.GetFileName(p) is "data.win" or "steam_api64.dll" or "audiogroup1.dat";
Check(GameCaptureRouting.Recognized(maker,false,false,Payload) &&
    !GameCaptureRouting.Recognized(maker,false,false,p=>Payload(p) && !p.EndsWith("data.win")) &&
    !GameCaptureRouting.Recognized(maker.Replace("SampleGame.exe","Helper.exe"),false,false,Payload),
    "Steam URI-only GameMaker game requires matched name and payload");
foreach(var name in new[]{"Discord","Steam","Firefox","Chrome","GameLauncher","svchost","msedge","explorer","GameBar","WinXoticGenesis"})
    Check(!GameCaptureRouting.Recognized(@"C:\Apps\"+name+".exe",true,true,_=>true),name+" excluded");
string crypt=Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFilesX86),"Steam","steamapps","common","Crypt Custodian","CryptCustodian.exe");
if(File.Exists(crypt))
    Check(GameCaptureRouting.Recognized(crypt.ToUpperInvariant(),false,false,File.Exists),"Installed Crypt Custodian payload and URI-only routing");
var mixed=GameCaptureRouting.Catalog(JsonSerializer.Serialize(new object?[]{null,new {Path=77},new {Path=exe},new {Actions=new object?[]{null}}}));
Check(mixed.Contains(exe),"Unrelated damaged catalog entries cannot remove a valid game");
var legacy=new Dictionary<string,string>{{exe,"Chat"}};
string canonical=exe.ToUpperInvariant();
Check(GameCaptureRouting.Override(legacy,new(){{"exe:"+canonical,"Game"}},canonical)=="Chat","Older mixed-case app rule beats Game");
Check(GameCaptureRouting.Override(new(),new(){{"exe:"+exe,"Solo"}},canonical)=="Solo","Legacy path Solo retained");
Check(GameCaptureRouting.SavedRoute(new(),new(){{"app:device:"+exe+":Tide","Chat"}},canonical)=="Chat","Session-level override revokes recorder");
var live=new GameCaptureRouting.LiveRules(legacy,StringComparer.OrdinalIgnoreCase,10);
Check(!live.Allows(canonical,10,"Game") && !live.Allows(canonical,10,null),"Immediate live override revokes capture before save");
Check(live.Allows(canonical,11,"Game") && !live.Allows(canonical,11,"Browser") && !live.Allows(canonical,0,"Game"),"Newer explicit Game recovers stale veto, saved non-game and I/O failure block");
legacy[canonical]="Game";
var updated=new GameCaptureRouting.LiveRules(legacy,StringComparer.OrdinalIgnoreCase,12);
Check(updated.Allows(canonical,12,"Game") && !updated.Allows(canonical,13,"Solo"),"Case-colliding legacy rule cannot crash reassignment and remote Solo wins");
string root=Directory.CreateTempSubdirectory("GameRouteFixture").FullName;
try{
    var store=new MixerProfileStore(root);
    var data=new Profile();
    string image=exe.ToUpperInvariant();
    string Resolve(Profile p)=>GameCaptureRouting.Override(p.Rules,p.Groups,image)??"Game";
    Check(Resolve(data)=="Game" && data.Rules.Count==0,"Automatic Game does not write a rule");
    string other=alt.ToUpperInvariant();
    MixerRouting.Assign(data.Rules,data.Groups,other,"Game");
    foreach(var manual in new[]{"Solo","Chat","Game","Browser","System","Solo"}){
        MixerRouting.Assign(data.Rules,data.Groups,image,manual);
        store.Write("wx_mix_0",JsonSerializer.Serialize(data));
        Check(new MixerProfileStore(root).TryReadCurrentRoutes(out string json) &&
            Resolve(JsonSerializer.Deserialize<Profile>(json)!)==manual && JsonSerializer.Deserialize<Profile>(json)!.Rules[other]=="Game","Manual "+manual+" survives restart and recognition");
    }
    File.WriteAllText(Path.Combine(root,"wx_mix_0.json"),"{");
    Check(!store.TryReadCurrentRoutes(out _),"Malformed primary cannot revive backup");
}finally{Directory.Delete(root,true);}
internal sealed class Profile
{
    public Dictionary<string,string> Groups {get;set;}=new();
    public Dictionary<string,string> Rules {get;set;}=new();
    public Dictionary<string,bool> Routes {get;set;}=new();
}
namespace GHelper{
    internal static class SettingsForm {public static bool ValidMixerProfile(string json)=>JsonSerializer.Deserialize<Profile>(json)!=null;}
    internal static class AppConfig {public static string GetString(string key,string fallback)=>fallback;}
}
