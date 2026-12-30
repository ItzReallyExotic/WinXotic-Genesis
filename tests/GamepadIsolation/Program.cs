using GHelper.UI;
using Pad = GHelper.Library.LibraryGamepad;
using Sample = GHelper.Library.LibraryGamepad.Sample;
using Layout = GHelper.Library.PadTopology;

int passed=0;
void Check(bool ok,string name)
{
    if(!ok) throw new Exception("FAIL "+name);
    Console.WriteLine($"PASS {++passed} {name}");
}

const string ally="VID_0B05&PID_1B4C",external="VID_045E&PID_0B13",mirror=Layout.Mirror;
string?[] single=[ally,null,null,null],dual=[ally,null,external,null];
Check(Layout.Supported(single) && Layout.Supported(dual),"supported single and external controllers");
Check(!Layout.Supported([null,null,null,null]),"waiting for reconnect");
Check(!Layout.Supported([ally,ally,null,null]),"duplicate models cannot be isolated");
Check(!Layout.Supported([ally,external,"third",null]),"no spare mirror slots");
Check(!Layout.Supported([ally,mirror,null,null]),"never mirror a virtual device");
Check(Layout.Intact(single,[ally,mirror,null,null]),"one physical and one virtual");
Check(!Layout.Intact(single,[ally,null,null,null]),"missing virtual controller");
Check(!Layout.Intact(single,[ally,mirror,external,null]),"external arrival requires rebinding");
Check(Layout.Intact(dual,[ally,mirror,external,mirror]),"both controllers assigned");
Check(!Layout.Intact(dual,[ally,mirror,null,mirror]),"external disconnect releases both leases");
Check(!Layout.Intact(dual,[external,mirror,ally,mirror]),"slot swap never relays wrong player");
Check(!Layout.MayLease(true,false,false,false) && !Layout.MayLease(false,true,false,false)
    && !Layout.MayLease(false,false,true,false) && !Layout.MayLease(false,false,false,true),
    "respect existing active, inverse, blocked and allowlisted settings");
Check(Layout.MayLease(false,false,false,false),"clean filter available");
Check(Layout.Capturing(true,false,false,false) && Layout.Capturing(false,true,true,false),"visible Hub captures");
Check(!Layout.Capturing(false,true,false,false) && !Layout.Capturing(false,true,true,true),
    "stale hidden or minimized foreground releases input");
bool HubCapture(bool visible,bool minimized,bool ownForeground) =>
    Layout.Capturing(Layout.InteractiveHub(visible,minimized),ownForeground,
        !ownForeground || visible,ownForeground && minimized);
Check(HubCapture(true,false,false) && !HubCapture(true,true,false) && HubCapture(true,false,false),
    "game foreground: minimize releases input and restore re-arms it");
Check(!HubCapture(true,true,true) && !HubCapture(false,false,true),
    "stale Hub foreground cannot recapture after minimize or hide");
Check(!Layout.Capturing(false,true,true,false,cinema:true) &&
    Layout.Capturing(false,true,true,false,cinema:false) &&
    Layout.Capturing(true,true,true,false,cinema:true),
    "floating Cinema releases gameplay, controller dialogs and visible Hub stay protected");
var gate = new GHelper.Library.PadGate();
Check(gate.WaitingForNeutral && GHelper.Library.PadGate.Neutral(new Pad.State{LeftTrigger=30,RightTrigger=30,LeftX=7848,RightX=-8688}),"calibrated idle counts as neutral");
Check(!GHelper.Library.PadGate.Neutral(new Pad.State{LeftX=7849}) && !GHelper.Library.PadGate.Neutral(new Pad.State{RightY=short.MinValue}),"stick edge and extreme are active");
var full = new Pad.State { Packet=13,Buttons=0xffff,LeftTrigger=255,RightTrigger=255,LeftX=-32768,LeftY=32000,RightX=23456,RightY=30000 };
Check(gate.Route(full,false).Equals(default(Pad.State)),"startup held buttons blocked");
gate.Route(default,false);
Check(!gate.WaitingForNeutral,"release clears pending gate");
Check(gate.Route(full,false).Equals(full),"game receives full packet");
for(int n=0;n<5000;n++)
    if(!gate.Route(full,true).Equals(default(Pad.State)))throw new Exception("Menu leaked input");
Check(gate.Route(full,false).Equals(default(Pad.State)),"closing controls gated");
Check(gate.WaitingForNeutral,"closing hold reports pending neutral");
Check(gate.Route(new Pad.State{RightTrigger=31,LeftX=short.MinValue},false).RightTrigger==0,"held trigger remains blocked");
Check(gate.Route(new Pad.State{LeftX=short.MinValue},false).LeftX==0,"held stick remains blocked");
gate.Route(default,false);
Check(gate.Route(full,false).Equals(full),"neutral restores all controls after 5000 menu samples");
gate.Route(full,true);
var drift=new Pad.State{LeftX=9000,Buttons=Pad.Back};
Check(gate.Route(drift,false).Equals(default(Pad.State)),"drift and closing button stay blocked");
var stillDrifting=new Pad.State{LeftY=15000,Buttons=Pad.Back|0x1000,LeftTrigger=250,RightTrigger=240,RightY=23000};
var playable=gate.Route(stillDrifting,false);
Check(playable.LeftX==0 && playable.LeftY==0 && playable.Buttons==0x1000,"one held stick and B do not suppress a fresh A");
Check(playable.RightY==23000 && playable.LeftTrigger==250 && playable.RightTrigger==240,"fresh stick and both triggers survive drift");
gate.Route(new Pad.State{Buttons=Pad.Back},false);
Check(gate.Route(new Pad.State{LeftX=21000,Buttons=Pad.Back},false).LeftX==21000,"released stick rearmed while closing button stays held");
gate.Route(default,false);
Check(gate.Route(new Pad.State{Buttons=Pad.Back},false).Buttons==Pad.Back,"closing button forwarded after release");
gate.Route(full,true);
gate.Route(new Pad.State{LeftTrigger=100},false);
var second=gate.Route(new Pad.State{LeftTrigger=255,RightTrigger=220,LeftX=-26000,Buttons=0x2000},false);
Check(second.LeftTrigger==0 && second.RightTrigger==220 && second.LeftX==-26000 && second.Buttons==0x2000,"held left trigger cannot block game controls");
var router=new Pad.Router();
Sample?[] pads=[new Sample(0),new Sample(0),null,null];
int[] calls=new int[4];
long now=0;
ushort Read(long step=10)
{
    now+=step;
    return router.Read(now,i=>{calls[i]++;return pads[i];});
}
Check(Read()==0,"idle controllers");
for(int i=0;i<20;i++) Read();
Check(calls[0]==21 && calls[1]==21 && calls[2]==1 && calls[3]==1,"only connected slots polled every cycle");
pads[1]=new Sample(0x1000);
Check(Read()==0x1000,"external controller behind idle handheld");
pads[0]=new Sample(Pad.Back);
Check(Read()==0x1000,"do not merge A and B from different pads");
pads[1]=new Sample(0);
Check(Read()==0 && Read()==0,"blocked second pad cannot leak held input");
pads[0]=new Sample(0);Read();
pads[0]=new Sample(Pad.Back);
Check(Read()==Pad.Back && router.TryBack(Pad.Back) && !router.TryBack(Read()),"one Back per hold across consumers");
pads[0]=new Sample(0);Read();
pads[0]=new Sample(Pad.Back);
Check(router.TryBack(Read()),"Back rearms after release");
pads[0]=null;
Check(Read()==0,"disconnect releases held keys");
pads[0]=new Sample(Pad.Back);
Check(Read(501)==0 && Read()==0,"held button on reconnect suppressed");
pads[0]=new Sample(0);Read();
pads[0]=new Sample(Pad.Back);
Check(router.TryBack(Read()),"reconnected controller accepts fresh input");
pads[0]=new Sample(0);
pads[1]=new Sample(Pad.Back);
Check(Read()==0 && router.TryBack(Read()),"simultaneous handoff supplies neutral edge");
pads[1]=new Sample(0);Read();
pads[1]=new Sample(0,25000,0);
Check(Read()==8,"stick right");
pads[1]=new Sample(0,17000,19000);
Check(Read()==8,"diagonal hysteresis");
pads[1]=new Sample(0,16000,29500);
Check(Read()==1,"dominant vertical escapes diagonal");
pads[1]=new Sample(0,29000,16000);
Check(Read()==8,"dominant horizontal escapes diagonal");
pads[1]=new Sample(0,0,25000);
Check(Read()==1,"quarter turn without neutral");
pads[1]=new Sample(0,short.MinValue,0);
Check(Read()==4,"negative extreme without overflow");
pads[1]=new Sample(2,short.MinValue,0);
Check(Read()==2,"D-pad overrides analog");
pads[1]=new Sample(10);
Check(Read()==8 && Read()==8,"diagonal overlap remains stable");
pads[1]=new Sample(2);
Check(Read()==2,"resume original direction after overlap");
pads[1]=new Sample(0,13999,0);
Check(Read()==0,"release threshold");
pads[1]=new Sample(0,19999,0);
Check(Read()==0,"entry threshold");
pads[1]=new Sample(0,0,-22000);
Check(Read()==2,"stick down");
pads[1]=new Sample(0);Read();
pads[0]=new Sample(0,15000,0);
Check(Read()==0,"stick history isolated");
pads[3]=new Sample(0);
Read(501);
pads[3]=new Sample(0x1000);
Check(Read()==0x1000,"hotplug fourth slot");
pads[3]=new Sample(0);
Read();
pads[3]=new Sample(0x1000);
pads[0]=new Sample(Pad.Back);
Check(Read()==0x1000,"last active controller wins simultaneous input");

using var combo=new ControllerComboBox { DropDownStyle=ComboBoxStyle.DropDownList };
combo.Items.AddRange(["low","middle","high"]);
combo.SelectedIndex=0;
int commits=0,last=-1;
combo.SelectionChangeCommitted+=(_,_)=>{commits++;last=combo.SelectedIndex;};
combo.Preview(1);
combo.Preview(2);
Check(commits==0 && combo.SelectedIndex==2,"preview without user commit");
combo.Finish(false);
Check(commits==0 && combo.SelectedIndex==0,"Back restores prior setting");
combo.Preview(2);
combo.Finish(true);
Check(commits==1 && last==2,"A commits selected value");
combo.Finish(true);
Check(commits==1,"no duplicate commit");
combo.Preview(1);
combo.Preview(2);
combo.Finish(true);
Check(commits==1,"no action after returning to starting value");
combo.Preview(1);
combo.SelectedIndex=0;
combo.Finish(true);
Check(commits==1 && combo.SelectedIndex==0,"changed selection invalidates pending action");
combo.Preview(1);
combo.Enabled=false;
combo.Finish(true);
Check(commits==1,"disabled setting does not commit");
using var check=new CheckBox{Visible=false};
Check(!ControllerNavigation.Activate(check) && !check.Checked,"hidden control cannot be activated");
check.Visible=true;
check.Enabled=false;
Check(!ControllerNavigation.Activate(check) && !check.Checked,"disabled control cannot be activated");
int held=0;
long next=0;
Check(ControllerNavigation.RepeatDirection(3,3,ref held,ref next)==0,"opposing directions cancel");
Check(ControllerNavigation.RepeatDirection(8,0,ref held,ref next)==0,"held direction does not leak on new route");
Check(ControllerNavigation.RepeatDirection(8,8,ref held,ref next)==8,"new direction accepted");
Check(ControllerNavigation.RepeatDirection(8,0,ref held,ref next)==0,"repeat throttled");
next=0;
Check(ControllerNavigation.RepeatDirection(8,0,ref held,ref next)==8,"sustained repeat resumes");
Check(ControllerNavigation.RepeatDirection(0,0,ref held,ref next)==0 && held==0,"release clears held input");
