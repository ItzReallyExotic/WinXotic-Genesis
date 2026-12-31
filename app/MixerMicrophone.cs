namespace GHelper;

// Only endpoint scalars participate. No per-channel, monitor or Audience gain.
internal sealed class PersonalVolume
{
    private float? windowsBefore,listenerBefore;
    private static bool Same(float a,float b)=>Math.Abs(a-b)<.00001f;

    internal void Sync(Func<float> windows,Func<float> listener,Action<float> setWindows,Action<float> setListener)
    {
        float w=windows(),p=listener();
        if(!float.IsFinite(w) || !float.IsFinite(p))return;
        bool windowsChanged=windowsBefore is not float oldW || !Same(w,oldW);
        bool listenerChanged=listenerBefore is float oldP && !Same(p,oldP);
        // Windows wins on attachment, device replacement and simultaneous edits.
        // Remember actual readback so hardware step rounding cannot bounce back.
        if(!Same(w,p)){
            if(windowsChanged){setListener(w);p=listener();}
            else if(listenerChanged){setWindows(p);w=windows();}
        }
        windowsBefore=w;
        listenerBefore=p;
    }
}

internal static class AxiomAudioRoute
{
    internal static string? Input(string? mixer,string? fallback,string? normal,string? communications,
        (string Id,string Name)[] physical,string? failed,Func<string,bool> muted)
    {
        string? preferred=string.IsNullOrWhiteSpace(mixer)?fallback:mixer;
        string? chosen=MixerMicrophone.Pick(preferred,normal,communications,physical);
        if(chosen==null || muted(chosen))return null;
        if(chosen!=failed)return chosen;
        var backup=MixerMicrophone.Pick(preferred,normal,communications,physical.Where(d=>d.Id!=failed).ToArray());
        return backup!=null && !muted(backup)?backup:null;
    }

    internal enum Action { Keep, Stop, Switch, Recover }
    internal static Action Compare(bool allowed,bool starting,bool running,string? active,string? desired)
    {
        if(!allowed || starting)return Action.Keep;
        if(!running)return desired==null?Action.Keep:Action.Recover;
        if(desired==null)return Action.Stop;
        return active==desired?Action.Keep:Action.Switch;
    }
}

internal static class MixerMicrophone
{
    // Classic Bluetooth hands-free capture can switch stereo playback to mono call audio.
    internal static bool CallAudio(string? association,string name) =>
        association?.Contains(@"BTHENUM\",StringComparison.OrdinalIgnoreCase)==true ||
        association?.Contains("BTHHF",StringComparison.OrdinalIgnoreCase)==true ||
        name.Contains("Hands-Free",StringComparison.OrdinalIgnoreCase) ||
        name.Contains("Hands Free AG",StringComparison.OrdinalIgnoreCase);

    internal static bool HasRoute(IReadOnlyDictionary<string,bool> routes)=>
        routes.GetValueOrDefault("Mic.1") || routes.GetValueOrDefault("Mic.2") || routes.GetValueOrDefault("Mic.3") || routes.GetValueOrDefault("Mic.4") || routes.GetValueOrDefault("Mic.5");

    private static readonly string[] VirtualNames =
    [
        "VB-Audio", "Voicemeeter", "WinXotic ", "Virtual Cable", "Steam Streaming", "Stereo Mix",
        "CABLE Output", "What U Hear", "Loopback", "Virtual Audio Cable", "Virtual Microphone",
        "Virtual Audio Device", "NVIDIA Broadcast", "NVIDIA RTX Voice", "SteelSeries Sonar",
        "Elgato Wave Link", "Wave Link Stream", "Wave Link MicrophoneFX", "Voicemod",
        "BEACN Mix Create", "BEACN Mic Relay", "BEACN Virtual", "BEACN System", "BEACN Chat",
        "Virtual Audio", "Virtual Output", "VB-CABLE", "BlackHole", "Mix Minus", "Stream Mix",
        "Sonar -", "Wave Link", "Elgato Sound Capture", "OBS Monitor", "Nahimic mirroring"
    ];

    internal static bool Hardware(string name)=>!string.IsNullOrWhiteSpace(name) &&
        !VirtualNames.Any(s=>name.Contains(s,StringComparison.OrdinalIgnoreCase));
    internal static bool Input(string name,int form)=>Hardware(name) &&
        (form is 4 or 5 || (form is -1 or 0 or 10 && new[]{"microphone","headset","mic "," mic","cetra"}.Any(
            s=>name.Contains(s,StringComparison.OrdinalIgnoreCase))));
    internal static bool Output(string name,int form)=>Hardware(name) && form is not (4 or 6);

    internal static string? PickListener(string? preferred,string? alternate,string? last,string? normal,
        IReadOnlyList<(string Id,string Name)> active)
    {
        var devices=active.Where(d=>Hardware(d.Name) && !string.IsNullOrWhiteSpace(d.Id)).ToArray();
        string? onboard=devices.FirstOrDefault(d=>d.Name.Contains("Realtek",StringComparison.OrdinalIgnoreCase)).Id;
        foreach(var id in new[]{preferred,alternate,preferred!=null?onboard:null,normal,last,onboard})
            if(id!=null && devices.Any(d=>d.Id==id))return id;
        return devices.OrderBy(d=>d.Id,StringComparer.OrdinalIgnoreCase).FirstOrDefault().Id;
    }

    internal static string? Pick(string? preferred, string? normal, string? communications,
        IReadOnlyList<(string Id,string Name)> active)
    {
        var valid=active.Where(d=>Hardware(d.Name) && !string.IsNullOrWhiteSpace(d.Id) && !string.IsNullOrWhiteSpace(d.Name));
        string? chosen=valid.FirstOrDefault(d=>string.Equals(d.Id,preferred,StringComparison.OrdinalIgnoreCase)).Id;
        if(chosen!=null)return chosen;
        var candidates=valid.ToArray();
        if(!string.IsNullOrWhiteSpace(preferred))
        {
            var backup=candidates.FirstOrDefault(d=>d.Name.Contains("Realtek",StringComparison.OrdinalIgnoreCase)
                && d.Name.Contains("Array",StringComparison.OrdinalIgnoreCase));
            if(backup.Id!=null)return backup.Id;
        }
        foreach(var id in new[]{normal,communications})
        {
            var match=candidates.FirstOrDefault(d=>string.Equals(d.Id,id,StringComparison.OrdinalIgnoreCase)).Id;
            if(match!=null)return match;
        }
        return candidates.OrderBy(d=>d.Id,StringComparer.OrdinalIgnoreCase).FirstOrDefault().Id;
    }
}

// A hardware mute is owned only for this running session, never inferred from
// a saved mixer mask. Release only on explicit user action for the same input.
internal interface IMicSwitch:IDisposable
{
    string Id {get;}
    bool Muted {get;set;}
    bool ChangedExternally {get;}
}
internal sealed class MicPrivacy:IDisposable
{
    private IMicSwitch? device;
    private bool owned;
    internal bool Held {get;private set;}
    internal string Status {get;private set;}="";
    internal const string Local="Mixer muted only · Press Mic to mute this Windows input for all apps";
    private const string Failed="Mixer muted · Windows mic mute unverified · Check Windows input";
    internal void Hold()
    {
        Held=true;
        Status=Failed;
    }
    internal void Sync(Func<string?> selected,Func<string,IMicSwitch> open)
    {
        if(!Held)return;
        try{
            var id=selected();
            if(device!=null && device.Id!=id)Dispose();
            if(string.IsNullOrEmpty(id)){Status=Failed;return;}
            if(device==null){
                device=open(id);
                if(device.Id!=id){Dispose();Status=Failed;return;}
                owned=!device.Muted;
            }
            if(device.ChangedExternally)owned=false;
            if(!device.Muted)device.Muted=true;
            Status=!device.Muted?Failed:owned?"Windows mic muted for all apps on this input · Mixer sends muted":
                "Windows mic muted · Unmute in Windows after releasing mixer mute";
        }catch{Status=Failed;Dispose();}
    }
    internal bool Release(Func<string?> selected)
    {
        if(!Held)return true;
        try{
            if(device!=null && device.Id==selected() && owned && !device.ChangedExternally){
                if(device.Muted)device.Muted=false;
                if(device.Muted)throw new InvalidOperationException();
                Status="Windows mic unmuted · Previous mixer exclusions restored";
            }else Status="Mixer mute released · Check Windows mic mute separately";
        }catch{
            Status="Unmute failed · Mixer still muted · Check Windows input";
            return false;
        }
        Held=false;Dispose();return true;
    }
    public void Dispose()
    {
        var old=device;device=null;owned=false;
        try{old?.Dispose();}catch{}
    }
}

// A route, a preset and a previous session are not consent. Only an explicit
// action on this endpoint can add bits. Bit 0 (personal listening) is never saved.
internal sealed record MicResume(string Device, int Sends)
{
    internal static MicResume Change(MicResume? prior, string id, int bits, int enabled)
    {
        int keep = prior?.Device == id ? prior.Sends & ~bits : 0;
        return new(id, keep | (enabled & bits & 62));
    }

    internal static MicResume? Parse(string json)
    {
        try
        {
            var saved = System.Text.Json.JsonSerializer.Deserialize<MicResume>(json);
            return saved != null && !string.IsNullOrWhiteSpace(saved.Device) && (saved.Sends & ~62) == 0 ? saved : null;
        }
        catch (System.Text.Json.JsonException) { return null; }
    }

    internal bool CanRetry(MicResume? latest,int muted,bool blocked)=>
        !blocked && latest==this && (Sends & ~muted & 62)!=0;

    internal int Allowed(string? selected, string? preferred, int routes, int muted, bool blocked)
    {
        if (blocked || !string.Equals(Device, selected, StringComparison.OrdinalIgnoreCase) ||
            !string.IsNullOrEmpty(preferred) && !string.Equals(Device, preferred, StringComparison.OrdinalIgnoreCase))
            return 0;
        return Sends & routes & ~muted & 62;
    }
}
