using GHelper;
using NAudio.CoreAudioApi;
using NAudio.CoreAudioApi.Interfaces;
using System.Runtime.InteropServices;

int checks=0;
void Check(bool result,string message)
{
    if(!result)throw new Exception(message);
    checks++;
}

var retry=new MixerRetry();
var wake=new WakeCycle();
Check(wake.Suspend() && wake.Sleeping && !wake.Suspend(),"Single suspend teardown");
Check(wake.Resume(100) && !wake.Sleeping,"Automatic wake");
Check(!wake.Resume(500) && !wake.Resume(3000),"Discard paired user wake without tearing down reopened devices");
Check(wake.Suspend() && wake.Resume(3001),"New short sleep supersedes debounce");
Check(wake.Resume(9000),"Recovery after missed suspend event");
var screen=new DisplayWake();
Check(screen.Begin(true,out bool bind) && !bind,"Initial display-on never initializes controller twice");
screen.Off(true);
Check(!screen.Begin(false,out _),"Unattended automatic wake does not activate overlay");
Check(screen.Begin(true,out bind) && bind,"User wake without display-on restores bindings");
Check(!screen.Begin(true,out _),"User wake and display-on coalesced");
screen.Off(false);
Check(screen.Begin(true,out bind) && bind,"Cancelled settling retains the wake repair");
screen.Restored();
screen.Off(false);
Check(screen.Begin(true,out bind) && !bind,"Display-only off/on never rewrites controller bindings");
int restores=0,cycles=0;
for(int n=0;n<1000;n++){
    if(wake.Suspend())cycles++;
    screen.Off(true);
    if(wake.Resume(10000+n*3))restores++;
    if(wake.Resume(10001+n*3))restores++;
    if(!screen.Begin(true,out bind)||!bind||screen.Begin(true,out _))throw new Exception("Duplicate wake work");
    screen.Restored();
}
Check(restores==1000 && cycles==restores,"1000 rapid sleep/wake cycles with paired notifications");
long time=0;
var changes=new List<(MixerChange Kind,string? Id)>();
IMMNotificationClient client=new MixerNotifications((kind,id)=>{
    changes.Add((kind,id));
    if(id!="headset")return;
    if(kind==MixerChange.Removed)retry.Failure(time);
    if(kind==MixerChange.Available)retry.Reconnected(time);
});
client.OnDeviceRemoved("unused");
Check(!retry.Pending,"Unrelated removal");
client.OnDeviceStateChanged("headset",DeviceState.Unplugged);
Check(retry.Pending&&!retry.Ready(499)&&retry.Ready(500),"Hot unplug");
client.OnDeviceStateChanged("headset",DeviceState.Active);
Check(!retry.Ready(349)&&retry.Ready(350),"Hot reconnect settles");
retry.Cancel();
client.OnDeviceAdded("headset");
Check(!retry.Pending,"No auto-start after manual cancel");
client.OnDefaultDeviceChanged(DataFlow.Capture,Role.Communications,"mic");
client.OnDefaultDeviceChanged(DataFlow.Render,Role.Multimedia,"speakers");
Check(changes[^2]==(MixerChange.CaptureDefault,"mic"),"Mic default");
Check(changes[^1]==(MixerChange.RenderDefault,"speakers"),"Listening default");
client.OnPropertyValueChanged("speakers",default);
Check(changes.Count==6,"Ignore property chatter");

foreach(uint hr in new uint[]{0x88890004,0x88890026,0x88890010,0x8889000a})
    Check(MixerRetry.DeviceFault(new COMException("Simulated fault",unchecked((int)hr))),"Device failure "+hr);
Check(!MixerRetry.DeviceFault(new COMException("Session ended",unchecked((int)0x80070490))),"Session churn");
Check(MixerRetry.Exclusive(new Exception("Wrapped",new COMException("Busy",unchecked((int)0x8889000a)))),"Exclusive warning");
foreach(int delay in new[]{500,1000,2000,4000,8000,16000,30000,30000})
{
    retry.Failure(time);
    Check(!retry.Ready(time+delay-1)&&retry.Ready(time+delay),"Invalidation backoff "+delay);
    time+=delay;
}
client.OnDeviceAdded("headset");
Check(retry.Ready(time),"Arrival never postpones a due retry");
retry.Cancel();
retry.Failure(time);
Check(retry.Ready(time+500),"Fresh stream resets retry sequence");
Console.WriteLine($"{checks} simulated mixer notification and recovery checks passed.");
