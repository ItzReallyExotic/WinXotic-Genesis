namespace GHelper;

internal enum AudioStep { Busy, Restart, Inspect, Migrate, Potato, Cable, Labels, Ready }
internal sealed record AudioPlan(bool Vod, string Boot="", AudioStep Pending=AudioStep.Ready, bool Batch=false)
{
    // A single cable also exposes CABLE In 16ch. Only count the chat ports.
    internal static bool ChatPort(string name,bool playback)
    {
        string port=playback?"CABLE Input":"CABLE Output";
        return name.Equals(port,StringComparison.OrdinalIgnoreCase) ||
            name.Equals(port+" (VB-Audio Virtual Cable)",StringComparison.OrdinalIgnoreCase);
    }

    internal static bool Conflict(int failed,int devices,int inputs,int outputs)=>
        failed>0 || devices>1 || inputs>1 || outputs>1;

    internal AudioStep Next(string current, bool busy, bool problem, bool mix, bool live, bool potato,
        bool tracks, bool cable, bool pair, bool named)
    {
        if(busy)return AudioStep.Busy;
        if(Boot==current && Boot!="")
        {
            // Only offer the other installer after a clean exit and visible mixer.
            if(Batch && Pending==AudioStep.Potato && !problem && live && (!Vod || tracks) && !cable && !pair)return AudioStep.Cable;
            return AudioStep.Restart;
        }
        if(problem || (cable && !pair))return AudioStep.Inspect;
        if(Vod && live && !potato && !tracks)return AudioStep.Migrate;
        if(!live || (Vod && !tracks))
            return mix || potato || live || tracks ? AudioStep.Inspect : AudioStep.Potato;
        if(!pair)return AudioStep.Cable;
        return named ? AudioStep.Ready : AudioStep.Labels;
    }
}
