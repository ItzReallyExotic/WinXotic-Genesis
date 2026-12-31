using System.Runtime.InteropServices;
using NAudio.CoreAudioApi;

namespace GHelper;

internal static class MixerSystemEndpoint
{
    internal const string Label="WinXotic System Sounds";
    private const string BaseName="Voicemeeter Input";
    private const string Adapter="VB-Audio Voicemeeter VAIO";
    private const string Aux="VB-Audio Voicemeeter AUX VAIO", Third="VB-Audio Voicemeeter VAIO3";
    private static readonly string[] Adapters=[Adapter,Aux,Third];
    private static readonly object Gate=new();
    private static bool Is(string name,string expected)=>
        string.Equals(name,expected,StringComparison.OrdinalIgnoreCase) ||
        Adapters.Any(a=>string.Equals(name,expected+" ("+a+")",StringComparison.OrdinalIgnoreCase));

    internal static bool Matches(string friendlyName)=>Is(friendlyName,BaseName) || Is(friendlyName,Label);

    private static readonly (string Original,string Alias)[] Names=[
        (BaseName,Label),
        ("Voicemeeter In 1","WinXotic Game"),("Voicemeeter In 2","WinXotic Chat"),
        ("Voicemeeter In 3","WinXotic Apps - Browser + Music"),("Voicemeeter In 4","WinXotic VOD 2"),
        ("Voicemeeter In 5","WinXotic VOD 3"),("Voicemeeter AUX Input","WinXotic Audience"),
        ("Voicemeeter VAIO3 Input","WinXotic VOD 1")
    ];
    internal static string Canonical(string friendlyName)
    {
        if(Is(friendlyName,"WinXotic Apps"))return "Voicemeeter In 3"+friendlyName["WinXotic Apps".Length..];
        foreach(var pair in Names)
            if(Is(friendlyName,pair.Alias))return pair.Original+friendlyName[pair.Alias.Length..];
        return friendlyName;
    }
    internal static int Identify(string adapter,string name)
    {
        if(!Adapters.Contains(adapter,StringComparer.OrdinalIgnoreCase))return -1;
        if(name.Contains(" (") && !name.EndsWith(" ("+adapter+")",StringComparison.OrdinalIgnoreCase))return -1;
        int index=Is(name,"WinXotic Apps") ? 3 : Array.FindIndex(Names,p=>Is(name,p.Original) || Is(name,p.Alias));
        if(adapter.Equals(Aux,StringComparison.OrdinalIgnoreCase) && index!=6)return -1;
        if(adapter.Equals(Third,StringComparison.OrdinalIgnoreCase) && index!=7)return -1;
        return index;
    }
    internal static string Alias(int index)=>Names[index].Alias;
    private sealed record Port(string Id,string Name,int Index);
    private static Dictionary<int,Port> Locate()
    {
        using var system=new MMDeviceEnumerator();
        var found=new Dictionary<int,Port>();
        foreach(var endpoint in system.EnumerateAudioEndPoints(DataFlow.Render,DeviceState.Active))
        using(endpoint)
        {

            var name=endpoint.FriendlyName;
            int index=Identify(endpoint.DeviceFriendlyName,name);
            if(index>=0 && !found.TryAdd(index,new Port(endpoint.ID,name,index)))
                throw new InvalidOperationException("Duplicate playback line.");
        }
        return found;
    }

    // Base VAIO is reserved for System on both editions.
    internal static string? Find(bool namedOnly=true)
    {
        try
        {
            var found=Locate();
            return found.TryGetValue(0,out var device) &&
                (!namedOnly || Is(device.Name,Label))?device.Id:null;
        }
        catch(Exception){return null;}
    }

    private static string Backup(string id)
    {
        var directory=Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
            "WinXotic Mixer","EndpointBackup");
        var suffix=Guid.Parse(id[(id.LastIndexOf('.')+1)..]);
        return Path.Combine(directory,suffix.ToString("N")+".txt");
    }

    internal static bool AllAvailableNamed(bool vod=false)
    {
        var ports=Locate();
        return ports.ContainsKey(0) && ports.ContainsKey(6) && (!vod || (ports.ContainsKey(4) && ports.ContainsKey(5) && ports.ContainsKey(7))) &&
            ports.Values.All(p=>Is(p.Name,Names[p.Index].Alias) || (p.Index==3 && Is(p.Name,"WinXotic Apps")));
    }

    internal static bool Rename(bool enable)=>Apply(enable,false);
    internal static bool RenameAll(bool enable)=>Apply(enable,true);
    private static bool Apply(bool enable,bool all)
    {
        lock(Gate)
        try
        {
            using var mutex=new Mutex(false,@"Local\WinXoticMixerEndpointNames");
            try{if(!mutex.WaitOne(0))return false;}catch(AbandonedMutexException){}
            try
            {
                var ports=Locate();
                if(all ? ports.Count==0 || (enable && (!ports.ContainsKey(0) || !ports.ContainsKey(6))) : !ports.ContainsKey(0))return false;
                var policy=(IPolicy)Activator.CreateInstance(Type.GetTypeFromCLSID(
                    new Guid("870AF99C-171D-4F9E-AF0D-E63DF40C2BC9"),true)!)!;
                try{return ApplyVerified(policy,ports.Values.Where(p=>all || p.Index==0),enable);}
                finally{Marshal.ReleaseComObject(policy);}
            }
            finally{mutex.ReleaseMutex();}
        }
        catch(Exception){return false;}
    }

    private static bool ApplyVerified(IPolicy policy,IEnumerable<Port> ports,bool enable)
    {
        var changes=new List<(Port Device,string Target)>();
        foreach(var device in ports)
        {
            var names=Names[device.Index];
            string id=device.Id, before=device.Name, path=Backup(id);
            if(Read(policy,id)!=before)return false;
            bool original=Is(before,names.Original);
            if(!enable && original)continue;
            if(enable && original && !File.Exists(path))
            {
                Directory.CreateDirectory(Path.GetDirectoryName(path)!);
                using var file=new FileStream(path,FileMode.CreateNew,FileAccess.Write,FileShare.None);
                file.Write(System.Text.Encoding.UTF8.GetBytes(before));
                file.Flush(true);
            }
            if(enable && !original)continue; // Already named, even on a recreated endpoint.
            // A user-assigned alias without our backup is never ours to change.
            if(!File.Exists(path))return false;
            var saved=File.ReadAllText(path);
            if(!Is(saved,names.Original))return false;
            if(enable && !string.Equals(before,saved,StringComparison.OrdinalIgnoreCase))return false;
            changes.Add((device,enable?names.Alias:saved));
        }
        var attempted=new Stack<(Port Device,string Target)>();
        bool complete=false;
        try
        {
            foreach(var change in changes)
            {
                string id=change.Device.Id;
                if(Read(policy,id)!=change.Device.Name)return false;
                attempted.Push(change);
                if(!Write(policy,id,change.Target) || !Verified(policy,id,change.Target))return false;
            }
            complete=true;
            return true;
        }
        finally
        {
            if(!complete)foreach(var (device,target) in attempted)
            {
                try
                {
                    if(Read(policy,device.Id) is string current && Is(current,target))
                        Write(policy,device.Id,device.Name);
                }
                catch(Exception){ /* Preserve every backup and continue the other restores. */ }
            }
        }
    }

    private static bool Verified(IPolicy policy,string id,string target)
    {
        for(int attempt=0;attempt<4;attempt++)
        {
            if(attempt>0)Thread.Sleep(40);
            using var devices=new MMDeviceEnumerator();
            using var check=devices.GetDevice(id);
            if(Is(check.FriendlyName,target) && Read(policy,id)==check.FriendlyName)return true;
        }
        return false;
    }

    [StructLayout(LayoutKind.Sequential,Pack=4)]
    private struct Key
    {
        public Guid Format;
        public uint Index;
    }
    private static readonly Key Friendly=new(){Format=new("a45c254e-df1c-4efd-8020-67d146a850e0"),Index=14};
    private static readonly Key Description=new(){Format=Friendly.Format,Index=2};
    [StructLayout(LayoutKind.Explicit,Size=24)]
    private struct Variant
    {
        [FieldOffset(0)] public ushort Type;
        [FieldOffset(8)] public nint Text;
    }
    [DllImport("ole32.dll")] private static extern int PropVariantClear(ref Variant data);
    private static string? Read(IPolicy policy,string id)
    {
        if(policy.GetPropertyValue(id,0,in Friendly,out var value)<0)return null;
        try{return value.Type==31?Marshal.PtrToStringUni(value.Text):null;}
        finally{PropVariantClear(ref value);}
    }
    private static bool Write(IPolicy policy,string id,string name)
    {
        // Windows derives the read-only friendly label from the editable endpoint
        // description and adapter name. Do not repeat the suffix on restoration.
        foreach(var adapter in Adapters)
        {
        var suffix=" ("+adapter+")";
        if(name.EndsWith(suffix,StringComparison.OrdinalIgnoreCase))name=name[..^suffix.Length];
        }
        var value=new Variant{Type=31,Text=Marshal.StringToCoTaskMemUni(name)};
        try{return policy.SetPropertyValue(id,0,in Description,in value)>=0;}
        finally{Marshal.FreeCoTaskMem(value.Text);}
    }
    // Private Windows PolicyConfig. Deliberately no default-device methods.
    [ComImport,Guid("F8679F50-850A-41CF-9C72-430F290290C8"),InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    private interface IPolicy
    {
        void Slot0(); void Slot1(); void Slot2(); void Slot3();
        void Slot4(); void Slot5(); void Slot6(); void Slot7();
        [PreserveSig] int GetPropertyValue([MarshalAs(UnmanagedType.LPWStr)]string id,int fx,in Key key,out Variant value);
        [PreserveSig] int SetPropertyValue([MarshalAs(UnmanagedType.LPWStr)]string id,int fx,in Key key,in Variant value);
    }
}
