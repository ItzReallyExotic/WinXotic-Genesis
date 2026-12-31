using NAudio.CoreAudioApi;
using NAudio.CoreAudioApi.Interfaces;
using System.Runtime.InteropServices;

namespace GHelper;

// Only one hardware refresh may run. A second sleep supersedes queued work
// without waiting for the previous native driver call on the UI thread.
internal sealed class WakeWork
{
    private readonly object gate=new();
    private Action? pending;
    private Task? worker;
    internal Task Submit(Action action)
    {
        lock(gate){
            pending=action;
            return worker??=Task.Run(Drain);
        }
    }
    internal void CancelPending(){lock(gate)pending=null;}
    private void Drain()
    {
        Exception? failure=null;
        while(true){
            Action? action;
            lock(gate){
                action=pending;pending=null;
                if(action==null){worker=null;break;}
            }
            try{action();}catch(Exception ex){failure=ex;}
        }
        if(failure!=null)throw new InvalidOperationException("Wake refresh failed",failure);
    }
}

// UI-thread state only. Windows can report automatic and interactive wake
// for one suspension. A new suspend always supersedes the previous cycle.
internal sealed class WakeCycle
{
    internal bool Sleeping {get;private set;}
    private long? resumed;
    internal bool Suspend()
    {
        if(Sleeping)return false;
        Sleeping=true;
        return true;
    }
    internal bool Resume(long now)
    {
        if(!Sleeping && resumed is long last && now-last<5000)return false;
        Sleeping=false;
        resumed=now;
        return true;
    }
}

internal sealed class DisplayWake
{
    private bool pending=true,restoreBindings;
    internal void Off(bool suspend)
    {
        pending=true;
        restoreBindings|=suspend;
    }
    internal bool Begin(bool interactive,out bool bindings)
    {
        bindings=false;
        if(!interactive || !pending)return false;
        pending=false;
        bindings=restoreBindings;
        return true;
    }
    internal void Restored()=>restoreBindings=false;
}

// UI thread owns the retry clock. Use elapsed time, never wall-clock time.
internal sealed class MixerRetry
{
    private int failures;
    private long due;
    internal bool Pending {get;private set;}
    internal bool Ready(long now)=>Pending && now>=due;
    internal void Cancel(){Pending=false;failures=0;}
    internal void Failure(long now)
    {
        Pending=true;
        due=now+Math.Min(30000,500<<failures);
        failures=Math.Min(6,failures+1);
    }
    internal void Reconnected(long now)
    {
        if(Pending)due=Math.Min(due,now+350);
    }
    internal static bool Exclusive(Exception? ex)
    {
        for(;ex!=null;ex=ex.InnerException)
            if(ex.HResult==unchecked((int)0x8889000a))return true;
        return false;
    }
    internal static bool DeviceFault(Exception ex)=>Exclusive(ex) ||
        (uint)ex.HResult is 0x88890004 or 0x88890010 or 0x88890026;
}

internal enum MixerChange {Removed,Available,RenderDefault,CaptureDefault,Suspend,Resume}

// Never query audio services, wait for the UI or dispose an endpoint in a callback.
[ComVisible(true),ClassInterface(ClassInterfaceType.None)]
internal sealed class MixerNotifications(Action<MixerChange,string?> notify) : IMMNotificationClient
{
    public void OnDeviceRemoved(string id)=>notify(MixerChange.Removed,id);
    public void OnDeviceAdded(string id)=>notify(MixerChange.Available,id);
    public void OnDeviceStateChanged(string id,DeviceState state)=>
        notify(state==DeviceState.Active?MixerChange.Available:MixerChange.Removed,id);
    public void OnDefaultDeviceChanged(DataFlow flow,Role role,string id)
    {
        if(flow==DataFlow.Render)notify(MixerChange.RenderDefault,id);
        if(flow==DataFlow.Capture)notify(MixerChange.CaptureDefault,id);
    }
    public void OnPropertyValueChanged(string id,PropertyKey key){}
}
