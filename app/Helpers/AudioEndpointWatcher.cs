using NAudio.CoreAudioApi;
using NAudio.CoreAudioApi.Interfaces;

namespace GHelper.Helpers;

// Raises a callback when the Windows default playback device changes so the
// main trailer can rebind its audio without a restart.
internal sealed class AudioEndpointWatcher : IMMNotificationClient, IDisposable
{
    private readonly MMDeviceEnumerator enumerator = new();
    private readonly Action<string> callback;
    private string? lastDeviceId;
    private bool disposed;

    internal AudioEndpointWatcher(Action<string> onDefaultDeviceChanged)
    {
        callback = onDefaultDeviceChanged;
        try
        {
            using var current = enumerator.GetDefaultAudioEndpoint(DataFlow.Render, Role.Multimedia);
            lastDeviceId = current.ID;
        }
        catch (Exception ex)
        {
            Logger.WriteLine("Trailer audio device watcher: " + ex.GetType().Name);
        }
        enumerator.RegisterEndpointNotificationCallback(this);
    }

    public void OnDefaultDeviceChanged(DataFlow flow, Role role, string defaultDeviceId)
    {
        if (disposed || flow != DataFlow.Render || role != Role.Multimedia) return;
        if (string.Equals(lastDeviceId, defaultDeviceId, StringComparison.OrdinalIgnoreCase)) return;
        lastDeviceId = defaultDeviceId;
        try { callback(defaultDeviceId ?? ""); }
        catch (Exception ex) { Logger.WriteLine("Trailer audio device handler: " + ex.GetType().Name); }
    }

    public void OnDeviceStateChanged(string deviceId, DeviceState newState) { }
    public void OnDeviceAdded(string pwstrDeviceId) { }
    public void OnDeviceRemoved(string deviceId) { }
    public void OnPropertyValueChanged(string pwstrDeviceId, PropertyKey key) { }

    public void Dispose()
    {
        if (disposed) return;
        disposed = true;
        try { enumerator.UnregisterEndpointNotificationCallback(this); } catch { }
        try { enumerator.Dispose(); } catch { }
    }
}
