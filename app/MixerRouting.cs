namespace GHelper;

// The shared Apps endpoint is an input to several different mixer channels.
// Bind the channel to the full executable path, never just the display name.
internal static class MixerRouting
{
    // Normalize to the loudest session, remembering the balance through zero.
    internal static void ScaleSessions(float[] values,string[] ids,Dictionary<string,float> ratios,float target)
    {
        float peak=values.Max();
        target=Math.Clamp(target,0f,1f);
        if(peak>0)for(int i=0;i<values.Length;i++)ratios[ids[i]]=values[i]/peak;
        for(int i=0;i<values.Length;i++)values[i]=target*ratios.GetValueOrDefault(ids[i],1f);
    }

    internal static int Port(string? group)=>group switch {
        "System"=>0,"Game"=>1,"Chat"=>2,
        "Music" or "Browser" or "Alerts" or "Aux" or "Cinema"=>3,
        string s when s.StartsWith("custom_",StringComparison.Ordinal)=>3,
        _=>-1
    };
    internal static string SessionKey(string endpoint,string label,string? image)
        =>"app:"+endpoint+":"+(image==null?"":image+":")+label;
    internal static string Group(Dictionary<string,string> rules,Dictionary<string,string> groups,
        string key,string? image)
        =>image!=null && rules.TryGetValue(image,out var assigned)?assigned:groups.GetValueOrDefault(key,"Solo");
    internal static void Assign(Dictionary<string,string> rules,Dictionary<string,string> groups,
        string image,string group)
    {
        if(string.IsNullOrWhiteSpace(image) || group!="Solo" && Port(group)<0)
            throw new ArgumentException("Invalid app route");
        rules[image]=group;
        groups["exe:"+image]=group;
    }

    // A Windows policy write is only a request. Observe actual sessions before
    // opening a process-tree tap. A single process on two endpoints cannot be
    // separated by process loopback, even while the old session is draining.
    internal readonly record struct Pending(string Image,string Group,string Session,string? Destination);
    internal sealed class Scan
    {
        private readonly Dictionary<int,string?> ports=[];
        private readonly Dictionary<int,string> locations=[];
        private readonly HashSet<int> assigned=[];
        internal readonly Dictionary<int,Pending> Waiting=[];
        internal readonly HashSet<int> Conflicts=[];
        internal bool Unidentified {get;set;}
        internal bool HasConflicts=>assigned.Overlaps(Conflicts);
        internal void Reject(int pid){assigned.Add(pid);Conflicts.Add(pid);}
        internal void AddPort(int index,string id)
        {
            if(index is <0 or >3)return;
            if(!ports.TryAdd(index,id) && ports[index]!=id)ports[index]=null;
        }
        internal string? Destination(string group)=>ports.GetValueOrDefault(Port(group));
        internal void Observe(int pid,string endpoint)
        {
            if(!locations.TryAdd(pid,endpoint) && locations[pid]!=endpoint)Conflicts.Add(pid);
        }
        internal bool Confirm(int pid,string image,string group,string session,string endpoint)
        {
            assigned.Add(pid);
            Observe(pid,endpoint);
            string? destination=Destination(group);
            if(destination==null || destination!=endpoint){
                if(!Waiting.TryGetValue(pid,out var prior) || string.CompareOrdinal(session,prior.Session)<0)
                    Waiting[pid]=new(image,group,session,destination);
                return false;
            }
            return !Conflicts.Contains(pid) && !Waiting.ContainsKey(pid);
        }
        internal bool Held(int pid)=>Conflicts.Contains(pid) || Waiting.ContainsKey(pid);
    }
}
