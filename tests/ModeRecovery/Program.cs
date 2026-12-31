using GHelper.Ally;

void Check(bool ok,string message){
    if(!ok)throw new Exception(message);
    Console.WriteLine("PASS "+message);
}
var recovery=new ModeRecovery();
int ticket=recovery.Begin(0);
Check(ticket!=0 && recovery.Begin(35)==0 && recovery.Begin(3250)==0,"Paired automatic, interactive and display notifications");
int now=0,attempts=0,accepted=0;
Task Advance(int delay){now+=delay;return Task.CompletedTask;}
bool Write(){
    attempts++;
    if(now<11000)return false; // not enumerated
    return ++accepted>1;       // first feature report fails
}
Check(await recovery.Restore(ticket,()=>true,Write,Advance) && now>11000 && accepted==2,
    "Delayed reconnect and failed binding retry at "+attempts+" attempts");
int writes=0;
Check(!await recovery.Restore(ticket,()=>false,()=>++writes>0,Advance) && writes==0,"Disabled or protected controller untouched");
Check(!await recovery.Restore(ticket,()=>true,()=>{writes++;return false;},delay=>{
    recovery.Cancel();return Task.CompletedTask;
}) && writes==1,"Further suspend cancels outstanding writes");
ticket=recovery.Begin(0);
writes=now=0;
Check(!await recovery.Restore(ticket,()=>true,()=>{writes++;return false;},Advance) && writes==11 && now<35000,
    "Permanently missing controller bounded retry");
byte[] shortcut=[4,0,0,0,0,4,0x8c,0x88,0x8a,0x0c];
bool gamepad=false;
for(int n=0;n<1000;n++){
    recovery.Cancel();
    ticket=recovery.Begin(n);
    if(!await recovery.Restore(ticket,()=>true,()=>true,Advance))throw new Exception("Wake missed");
    for(int press=0;press<2;press++){
        byte[] primary=gamepad ? [1,8] : [3,0,0,0,1];
        var report=ModeRecovery.Report(0x5a,3,[1,7],[],primary,shortcut);
        if(!report.AsSpan(38,10).SequenceEqual(shortcut)||!report.AsSpan(27,primary.Length).SequenceEqual(primary))
            throw new Exception("Back + R3 binding changed");
        gamepad=ModeRecovery.NextGamepad(gamepad,false,!gamepad);
        if(gamepad!=(press==0))throw new Exception("Wrong direction");
    }
}
Check(!gamepad,"1000 simulated wakes and 2000 Back + R3 toggles with delayed applied state");
Check(ModeRecovery.NextGamepad(false,true,false) && !ModeRecovery.NextGamepad(false,true,true),"Auto follows applied mode");
Check(ModeRecovery.Report(0x5a,3,[],[],[],[1,2])[39]==2,"Custom secondary mapping retained");
