using System.Xml;
using GHelper;
using Target = GHelper.LosslessScalingTarget;
void Check(bool ok,string label)
{
    if(!ok) throw new Exception(label);
    Console.WriteLine("PASS "+label);
}
var target=new Target((nint)10,12,101,"example.exe");
var native = target with { Pid = Environment.ProcessId+1, Executable=@"C:\Steam\steamapps\common\Example\Example-game.exe" };
Check(native.Eligible(false,false,_=>false),"external game layout");
Check((native with {Executable=@"C:\Game\Binaries\Win64\Game-Win64-Shipping.exe"}).Eligible(false,false,_=>false),"Unreal game layout");
foreach(string n in new[]{"WinXoticGenesis","LosslessScaling","explorer","chrome","steam","GameLauncher"})
    Check(!(native with {Executable=@"C:\Apps\"+n+".exe"}).Eligible(true,true,_=>true),"blocked "+n);
var unknown=native with {Executable=@"C:\Apps\Other.exe"};
Check(!unknown.Eligible(false,false,_=>false) && unknown.Eligible(true,false,_=>false) && unknown.Eligible(false,true,_=>false),"only known target");
Check(!(native with {Pid=Environment.ProcessId}).Eligible(true,true,_=>true),"self rejected");
int sent=0;
Action submit=()=>sent++;
Check(await Target.WaitForTargetAsync(target,()=>target,()=>true,submit) && sent==1,"one dispatch to stable target");
Check(!await Target.WaitForTargetAsync(target,()=>null,()=>true,submit),"absent game timeout");
Check(!await Target.WaitForTargetAsync(target,()=>target with {Pid=100},()=>true,submit),"changed process");
Check(!await Target.WaitForTargetAsync(target,()=>target with {Started=102},()=>true,submit),"reused process ID");
Check(!await Target.WaitForTargetAsync(target,()=>target with {Window=20},()=>true,submit),"changed window");
int seen=0;
Check(!await Target.WaitForTargetAsync(target,()=>++seen<3 ? target : null,()=>true,submit),"late focus loss");
int allowed=0;
Check(!await Target.WaitForTargetAsync(target,()=>target,()=>++allowed<3,submit),"late authorization withdrawal");
Check(sent==1,"no accidental sends");
Check(LosslessScalingHotkey.TryParse("Alt+S",out var chord)&&chord.Key==Keys.S&&chord.Modifiers==Keys.Alt,"legacy Alt+S");
Check(LosslessScalingHotkey.TryParse("Ctrl+Alt+F9",out var custom)&&custom.Key==Keys.F9,"alternate chord");
Check(!LosslessScalingHotkey.TryParse("Ctrl+Alt",out _),"invalid chord refused");
using var xml=XmlReader.Create(new StringReader("<Settings><Hotkey>S</Hotkey><HotkeyModifierKeys>Alt</HotkeyModifierKeys></Settings>"));
Check(LosslessScalingHotkey.ReadSettings(xml)==chord,"saved settings recognized");
if(args.Contains("--guards"))
{
    int released=0;
    Check(await Target.WaitForTargetAsync(target,()=>target,()=>true,submit,()=>++released>2) && sent==2,
        "transient held keys wait for two stable observations");
    Check(!await Target.WaitForTargetAsync(target,()=>target,()=>true,submit,()=>false) && sent==2,
        "held modifiers block dispatch");
    int reads=0;
    Check(!await Target.WaitForTargetAsync(target,()=>target,()=>true,submit,()=>++reads<3) && sent==2,
        "late press cancels dispatch");
    void Blocked(Action operation,string label)
    {
        try { operation(); }
        catch(InvalidOperationException) { Check(sent==2,label); return; }
        throw new Exception("FAIL "+label);
    }
    var approved = new LosslessScalingHotkey.Binding(chord,"manual");
    void Emit(LosslessScalingHotkey.Chord value)
    {
        if(value!=chord) throw new Exception("wrong key");
        sent++;
    }
    Blocked(()=>LosslessScalingHotkey.DispatchChecked(approved,()=>approved with {Chord=custom},()=>true,Emit),"changed key");
    Blocked(()=>LosslessScalingHotkey.DispatchChecked(approved,()=>approved with {Source="fallback"},()=>true,Emit),"changed configuration source");
    bool eligible=true;
    Blocked(()=>LosslessScalingHotkey.DispatchChecked(approved,()=>{eligible=false;return approved;},()=>eligible,Emit),
        "eligibility checked after resolution");
    Check(target.MatchesGame("EXAMPLE.exe","launcher.exe"),"tracked game recognized");
    Check(!target.MatchesGame("other.exe","example.exe"),"launcher excluded when tracking configured");
    Check(target.MatchesGame("", "example.exe") && !target.MatchesGame("", null),"direct game only");
    var tool = new Target.Tool(32,5500,1);
    Check(Target.UniqueTool([],1)==null,"tool missing");
    Check(Target.UniqueTool([tool],2)==null,"other desktop session");
    Check(Target.UniqueTool([tool,tool with {Session=2}],1)==tool,"only one matching instance");
    Check(Target.UniqueTool([tool,tool with {Pid=35}],1)==null,"ambiguous matching instances");
    var restarted = tool with { Started=6600 };
    Blocked(()=>LosslessScalingHotkey.DispatchChecked(approved,()=>approved,()=>Target.UniqueTool([restarted],1)==tool,Emit),
        "restarted tool with reused process ID");
    LosslessScalingHotkey.DispatchChecked(approved,()=>approved,()=>true,Emit);
    Check(sent==3,"unchanged chord invokes simulated sink once");
    Check(LosslessScalingHotkey.Describe(()=>approved)=="Alt + S (manual)","configured label");
    foreach(string body in new[]{
        "<Hotkey/><HotkeyModifierKeys/>",
        "<Hotkey>S</Hotkey><Hotkey>S</Hotkey><HotkeyModifierKeys>Alt</HotkeyModifierKeys>",
        "<Hotkey>S</Hotkey><HotkeyModifierKeys>Alt</HotkeyModifierKeys><HotkeyModifierKeys>Shift</HotkeyModifierKeys>",
        "<Hotkey><Value>S</Value></Hotkey><HotkeyModifierKeys>Alt</HotkeyModifierKeys>"
    })
    {
        using var reader=XmlReader.Create(new StringReader("<Settings>"+body+"</Settings>"));
        string status=LosslessScalingHotkey.Describe(()=>new(LosslessScalingHotkey.ReadSettings(reader),"test"));
        Check(status.StartsWith("Shortcut unavailable"),"invalid or ambiguous input stays unavailable");
    }
}
if(args.Contains("--handoff"))
{
    nint front=target.Window;
    Check(Target.Capture(()=>front,_=>target)==target,"stable foreground snapshot");
    Check(Target.Capture(()=>front,_=>{front=20;return target;})==null,"focus drift during process inspection");
    Check(Target.Capture(()=>front,_=>target)==null,"mismatched window during inspection");
    Check(Target.Capture(()=>0,_=>throw new Exception("zero handle inspected"))==null,"absent foreground");
    var session=new Target.HudSession();
    session.Open(target);
    var request=session.Pending!;
    session.LostFocus();
    Check(session.Pending==null && !session.Begin(request),"taskbar return cannot reuse abandoned target");
    session.Open(target);
    Check(!session.Begin(request),"stale confirmation on same game rejected");
    var activation=session.Pending!;
    Check(session.Begin(activation) && !session.Begin(activation),"one scaling request per HUD opening");
    session.LostFocus();
    Check(session.Pending==null && session.Sending(activation),"intentional HUD hide preserves accepted request");

    int focused=0,commands=0;
    bool Focus(nint window)
    {
        if(window!=target.Window) throw new Exception("wrong focus request");
        focused++;
        front=window;
        return true;
    }
    bool Allowed()=>session.Sending(activation);
    bool Restore()=>target.RestoreFocus(30,Allowed,_=>target,()=>front,Focus);
    Check(!Restore() && focused==0,"unrelated foreground never displaced");
    front=30;
    Check(!target.RestoreFocus(30,Allowed,_=>target with { Started=999 },()=>front,Focus) && focused==0,
        "window reused during HUD hide");
    bool permission=true;
    Check(!target.RestoreFocus(30,()=>permission,_=>{permission=false;return target;},()=>front,Focus)
        && focused==0,"withdrawal during process check");
    Check(!target.RestoreFocus(30,Allowed,_=>target,()=>front,_=>false),"focus refusal blocks handoff");
    Check(Restore() && focused==1 && front==target.Window,"handoff from still-foreground HUD");
    Check(Restore() && focused==1,"no redundant focus request");
    Check(await Target.WaitForTargetAsync(target,()=>target,Allowed,()=>commands++) && commands==1,
        "first simulated toggle");
    session.Finish();
    Check(!Allowed() && !Restore() && session.Pending==null,"completed handoff cannot replay");

    session.Open(target);
    var interrupted=session.Pending!;
    session.Begin(interrupted);
    Check(!await Target.WaitForTargetAsync(target,()=>{session.Open(target);return target;},
        ()=>session.Sending(interrupted),()=>commands++) && commands==1,"HUD reopened mid-wait cancels dispatch");
    session.Finish();
    var deactivation=session.Pending!;
    Check(session.Begin(deactivation),"new request survives prior cleanup");
    front=0;
    Check(target.RestoreFocus(30,()=>session.Sending(deactivation),_=>target,()=>front,Focus) && focused==2,
        "foreground gap after intentional hide");
    Check(await Target.WaitForTargetAsync(target,()=>target,()=>session.Sending(deactivation),()=>commands++) && commands==2,
        "second simulated toggle after explicit reopen");
    session.Open(null);
    Check(!session.Sending(deactivation) && session.Pending==null,"failed recapture cancels pending and active");
}
if(args.Contains("--settings"))
{
    Check(LosslessScalingHotkey.TrySaveOverride(chord) && LosslessScalingHotkey.Current()==new LosslessScalingHotkey.Binding(chord,"manual"),
        "committed manual override");
    AppConfig.Failure=new IOException();
    Check(!LosslessScalingHotkey.TrySaveOverride(custom) && LosslessScalingHotkey.Current().Chord==chord,
        "write failure preserves previous shortcut");
    AppConfig.Failure=new UnauthorizedAccessException();
    Check(!LosslessScalingHotkey.TrySaveOverride(null) && LosslessScalingHotkey.Current().Chord==chord,
        "failed reset retains override");
    AppConfig.Failure=null;
    Check(!LosslessScalingHotkey.TrySaveOverride(default(LosslessScalingHotkey.Chord)) && LosslessScalingHotkey.Current().Chord==chord,
        "invalid binding cannot be committed");
    Check(LosslessScalingHotkey.TrySaveOverride(custom) && LosslessScalingHotkey.Current().Chord==custom,
        "alternate override round-trip");
    Check(LosslessScalingHotkey.TrySaveOverride(null) && AppConfig.Saved=="","committed reset");
    LosslessScalingHotkey.Chord Read(string key,string modifiers)
    {
        using var reader=XmlReader.Create(new StringReader(
            $"<Settings><Hotkey>{key}</Hotkey><HotkeyModifierKeys>{modifiers}</HotkeyModifierKeys></Settings>"));
        return LosslessScalingHotkey.ReadSettings(reader);
    }
    Check(Read("F9","Control, Alt")==custom && Read("S","None").Modifiers==Keys.None,"explicit modifier forms");
    foreach(var (key,modifiers) in new[]{("S","None Alt"),("S",""),("S","Alt Alt"),("Alt+S","Control"),("S","Ctrl Control"),("S","Win Windows")})
    {
        try { Read(key,modifiers); throw new Exception("ambiguous binding accepted"); }
        catch (InvalidDataException) { Check(true,"ambiguous saved binding refused"); }
    }
}
if(args.Contains("--installed"))
{
    Check(Target.ToolRunning(),"same-session Lossless Scaling process");
    var actual=LosslessScalingHotkey.Resolve(out var source);
    Check(source=="Lossless Scaling" && actual==chord,"read-only installed settings match Alt+S");
}
namespace GHelper
{
    static class AppConfig
    {
        public static Exception? Failure;
        public static string? Saved;
        public static string GetString(string key,string fallback)=>Saved??fallback;
        public static void CommitStrings(IReadOnlyDictionary<string,string> changes)
        {
            if(Failure!=null) throw Failure;
            Saved=changes[LosslessScalingHotkey.OverrideSetting];
        }
    }
}
