using NAudio.CoreAudioApi;
using Windows.Media.Control;
using Session=Windows.Media.Control.GlobalSystemMediaTransportControlsSession;

namespace GHelper.UI;

internal sealed class WindowsPlaybackTarget : IPlaybackTarget
{
    private GlobalSystemMediaTransportControlsSessionManager? manager;
    private static MediaControls ControlsFor(Session session)
    {
        var info=session.GetPlaybackInfo();
        if(info?.Controls is not {} c)return default;
        return new(info.PlaybackStatus==GlobalSystemMediaTransportControlsSessionPlaybackStatus.Playing,
            c.IsPlayEnabled,c.IsPauseEnabled,c.IsPlayPauseToggleEnabled,c.IsPreviousEnabled,c.IsNextEnabled);
    }
    // GSMTC does not expose session volume. Only use a unique matching render
    // session. Never fall back to another app, the system master or a mic.
    private static bool? AppMute(string id,bool? expected,CancellationToken token)
    {
        if(string.IsNullOrEmpty(id))return null;
        AudioSessionControl? match=null;
        MMDevice? endpoint=null;
        try{
            using var system=new MMDeviceEnumerator();
            foreach(var device in system.EnumerateAudioEndPoints(DataFlow.Render,DeviceState.Active)){
                try{
                    var sessions=device.AudioSessionManager.Sessions;
                    for(int i=0;i<sessions.Count;i++){
                        token.ThrowIfCancellationRequested();
                        var session=sessions[i];
                        try{
                            int pid=(int)session.GetProcessID;
                            if(pid<=0 || pid==Environment.ProcessId || session.IsSystemSoundsSession ||
                                session.State==NAudio.CoreAudioApi.Interfaces.AudioSessionState.AudioSessionStateExpired)continue;
                            using var process=System.Diagnostics.Process.GetProcessById(pid);
                            if(!MediaTransport.Matches(id,process.ProcessName))continue;
                            if(match!=null)return null;
                            match=session;endpoint=device;
                        }finally{if(session!=match)session.Dispose();}
                    }
                }finally{if(device!=endpoint)device.Dispose();}
            }
            if(match==null)return null;
            var volume=match.SimpleAudioVolume;
            bool before=volume.Mute;
            if(!expected.HasValue)return before;
            if(before!=expected.Value || token.IsCancellationRequested)return null;
            volume.Mute=!before;
            return volume.Mute;
        }catch(Exception){return null;}
        finally{match?.Dispose();endpoint?.Dispose();}
    }
    // WinRT activation can block the first switch into Cinema. Keep session discovery off the UI thread.
    public Task<MediaTarget> ReadAsync(CancellationToken token) =>
        Task.Run(() => ReadSessionAsync(token), token);

    private async Task<MediaTarget> ReadSessionAsync(CancellationToken token)
    {
        manager??=await GlobalSystemMediaTransportControlsSessionManager.RequestAsync().AsTask(token);
        if(manager.GetCurrentSession() is not {} player)return default;
        string id=player.SourceAppUserModelId;
        string app=Path.GetFileName(id).Split('!').LastOrDefault()??"Media app";
        if(app.EndsWith(".exe",StringComparison.OrdinalIgnoreCase))app=app[..^4];
        bool? muted=AppMute(id,null,token);
        if(manager.GetCurrentSession()!=player)return default;
        return new(player,app+(muted==null?" · App mute unavailable":""),ControlsFor(player),muted);
    }
    public async Task<bool> SendAsync(MediaTarget shown,MediaOperation action,bool mute,CancellationToken token)
    {
        if(shown.Source is not Session player || manager?.GetCurrentSession()!=player)return false;
        if(mute){
            if(shown.Muted is not bool current)return false;
            string id=player.SourceAppUserModelId;
            return await Task.Run(()=>AppMute(id,current,token),token)==!current;
        }
        if(!ControlsFor(player).Allows(action,shown.Controls))return false;
        var request=action switch{
            MediaOperation.Play=>player.TryPlayAsync(),
            MediaOperation.Pause=>player.TryPauseAsync(),
            MediaOperation.Toggle=>player.TryTogglePlayPauseAsync(),
            MediaOperation.Previous=>player.TrySkipPreviousAsync(),
            MediaOperation.Next=>player.TrySkipNextAsync(),
            _=>throw new InvalidOperationException()
        };
        return await request.AsTask(token);
    }
}
