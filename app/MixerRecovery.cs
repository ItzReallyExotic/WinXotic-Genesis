using NAudio.CoreAudioApi;
using NAudio.CoreAudioApi.Interfaces;
using System.Runtime.InteropServices;

namespace GHelper;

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
