using System.Text.Json;

namespace GHelper;

// One file per Windows user. The original map is immutable once each role has
// been observed. Pending records identify changes made by this mixer only.
internal sealed class MixerDefaultsBackup
{
    internal sealed record Change(string Before,string Applied,string Owner);
    public Dictionary<string,string> Original {get;set;}=new();
    public Dictionary<string,Change> Pending {get;set;}=new();
    public bool Automatic {get;set;}

    internal void Capture(string key,string id)
    {
        if(!string.IsNullOrWhiteSpace(id))Original.TryAdd(key,id);
    }
    // Windows can move Console and Multimedia together on the first policy call.
    internal static bool NeedsWrite(string before,string current,string target)
    {
        if(current==target)return false;
        if(current!=before)throw new InvalidOperationException("Windows audio selection changed during setup");
        return true;
    }
    internal void Stage(string key,string current,string target,string owner)
    {
        Capture(key,current);
        if(current==target)return;
        string before=Pending.TryGetValue(key,out var last) && last.Applied==current?last.Before:current;
        if(before==target)Pending.Remove(key);
        else Pending[key]=new(before,target,owner);
    }
    internal int Restore(bool manual,Func<string,bool> eligible,Func<string,string> read,
        Func<string,string,string,bool> replace)
    {
        if(!manual && !Automatic)return 0;
        int skipped=0;
        foreach(var (key,original) in Original)
        {
            Pending.TryGetValue(key,out var change);
            if(!manual && (change==null || !eligible(change.Owner)))continue;
            try
            {
                var current=read(key);
                if(!manual && current!=change!.Applied)
                {
                    // The user or Windows selected something else after our write.
                    Pending.Remove(key);
                    continue;
                }
                string target=manual?original:change!.Before;
                if(current!=target && (!replace(key,current,target) || read(key)!=target))
                {
                    skipped++;
                    continue;
                }
                Pending.Remove(key);
            }
            catch(Exception){skipped++;}
        }
        return skipped;
    }
    internal static T Edit<T>(Func<MixerDefaultsBackup,Action,T> operation,string? storage=null)
    {
        using var guard=new Mutex(false,@"Local\WinXotic.Mixer.WindowsAudioDefaults");
        try{if(!guard.WaitOne(1500))throw new IOException("Audio defaults busy");}
        catch(AbandonedMutexException){}
        try
        {
            var root=storage??Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),"WinXotic Mixer");
            var path=Path.Combine(root,"OriginalWindowsAudio.json");
            Directory.CreateDirectory(root);
            string saved;
            try{saved=File.ReadAllText(path);}
            catch(FileNotFoundException){saved="{}";}
            var state=JsonSerializer.Deserialize<MixerDefaultsBackup>(saved);
            if(state?.Original==null || state.Pending==null)throw new InvalidDataException("Invalid Windows audio backup");
            void Flush()
            {
                var json=JsonSerializer.Serialize(state);
                if(saved==json)return;
                var temp=path+"."+Guid.NewGuid().ToString("N")+".tmp";
                try
                {
                    using(var stream=new FileStream(temp,FileMode.CreateNew,FileAccess.Write,FileShare.None))
                    {
                        stream.Write(System.Text.Encoding.UTF8.GetBytes(json));
                        stream.Flush(true);
                    }
                    File.Move(temp,path,true);
                }
                finally{if(File.Exists(temp))File.Delete(temp);}
                saved=json;
            }
            T result=operation(state,Flush);
            Flush();
            return result;
        }
        finally{guard.ReleaseMutex();}
    }
}
