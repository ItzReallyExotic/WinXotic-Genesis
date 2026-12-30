namespace GHelper.Library;

// A physical XInput slot and its virtual copy each occupy one of four slots.
// A genuine Xbox 360 has the same VID/PID as ViGEm and cannot be distinguished.
internal static class PadTopology
{
    internal const string Mirror="VID_045E&PID_028E";
    internal static bool Supported(string?[] slots)
    {
        var models=slots.OfType<string>().ToArray();
        return slots.Length==4 && models.Length is 1 or 2 &&
            models.Distinct().Count()==models.Length && models.All(m=>m!=Mirror && m!="VID_0000&PID_0000");
    }

    internal static bool Intact(string?[] physical,string?[] current)
    {
        if(current.Length!=physical.Length)return false;
        int sources=0,mirrors=0;
        for(int i=0;i<physical.Length;i++)
        {
            if(physical[i]!=null)
            {
                if(current[i]!=physical[i])return false;
                sources++;
            }
            else if(current[i]==Mirror)mirrors++;
            else if(current[i]!=null)return false;
        }
        return sources==mirrors && sources is 1 or 2;
    }

    internal static bool MayLease(bool active,bool inverted,bool hasBlockedIds,bool appListed)=>
        !active && !inverted && !hasBlockedIds && !appListed;

    // The foreground window may belong to a game. Its state cannot tell us
    // whether the Hub itself is minimized.
    internal static bool InteractiveHub(bool visible,bool minimized)=>visible && !minimized;

    internal static bool Capturing(bool menu,bool ourForeground,bool visible,bool minimized,bool cinema=false)=>
        menu || (ourForeground && visible && !minimized && !cinema);
}
