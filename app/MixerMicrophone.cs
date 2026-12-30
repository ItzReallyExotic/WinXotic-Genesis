namespace GHelper;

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
