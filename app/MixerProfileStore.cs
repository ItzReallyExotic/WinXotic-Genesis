using System.Text.Json.Nodes;

namespace GHelper;

// Desktop and Hub share only mixer preferences, never runtime mic grants or OS policy journals.
internal sealed class MixerProfileStore(string root)
{
    internal static readonly MixerProfileStore User=new(Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),"WinXotic Mixer"));
    private string FileName(string key)
    {
        if(key is not ("wx_mix_0" or "wx_mix_1" or "wx_mix_2" or "wx_mix_3" or
            "wx_follow_master" or "wx_filter_heavy" or "wx_mic_resume" or "wx_mic_device" or "wx_system_default" or "wx_speaker_mic" or "wx_resume_outputs"))
            throw new ArgumentException("Unknown mixer preference",nameof(key));
        return Path.Combine(root,key+".json");
    }
    private const int MaxProfileBytes=4*1024*1024;
    internal long Stamp(string key)
    {
        try{return File.GetLastWriteTimeUtc(FileName(key)).Ticks;}
        catch(IOException){return 0;}
        catch(UnauthorizedAccessException){return 0;}
    }
    private static bool Valid(string key,string value)
    {
        if(key is "wx_follow_master" or "wx_filter_heavy" or "wx_system_default" or "wx_speaker_mic" or "wx_resume_outputs")return value is "0" or "1";
        if(!key.StartsWith("wx_mix_",StringComparison.Ordinal))return true;
        if(!int.TryParse(key.AsSpan(7),out var slot))return value=="null" || JsonNode.Parse(value) is JsonObject;
        if(value=="null")return slot!=0;
        return JsonNode.Parse(value) is JsonObject obj && obj.ContainsKey("Routes") &&
            SettingsForm.ValidMixerProfile(value);
    }
#if !MIXER_DESKTOP
    internal bool TryReadCurrentRoutes(out string json)
    {
        json="null";
        try{
            using var stream=new FileStream(FileName("wx_mix_0"),FileMode.Open,FileAccess.Read,FileShare.ReadWrite|FileShare.Delete);
            if(stream.Length>MaxProfileBytes)return false;
            using var reader=new StreamReader(stream);
            json=reader.ReadToEnd();
            return Valid("wx_mix_0",json);
        }catch(Exception ex) when(ex is FileNotFoundException or DirectoryNotFoundException){
            json=AppConfig.GetString("wx_mix_0","null");
            return true;
        }catch(Exception){return false;}
    }
#endif
    internal string Read(string key,string fallback)
    {
        var file=FileName(key);
        // Never recover a superseded permission from a backup.
        foreach(var path in key is "wx_mic_resume" or "wx_speaker_mic" or "wx_resume_outputs"?new[]{file}:new[]{file,file+".bak"})
        {
            try{
                using var stream=new FileStream(path,FileMode.Open,FileAccess.Read,FileShare.ReadWrite|FileShare.Delete);
                if(stream.Length>MaxProfileBytes)continue;
                using var reader=new StreamReader(stream);
                var value=reader.ReadToEnd();
                if(System.Text.Encoding.UTF8.GetByteCount(value)>MaxProfileBytes || !Valid(key,value))continue;
                return value;
            }catch(Exception ex) when(ex is IOException or UnauthorizedAccessException or System.Text.Json.JsonException or ArgumentException){}
        }
        return fallback;
    }
    // A stale open window must not overwrite unrelated edits made by the other view.
    private static void Merge(JsonObject target,JsonObject before,JsonObject after)
    {
        foreach(var key in before.Select(p=>p.Key).Union(after.Select(p=>p.Key)))
        {
            if(JsonNode.DeepEquals(before[key],after[key]))continue;
            if(!after.ContainsKey(key))target.Remove(key);
            else if(before[key] is JsonObject old && after[key] is JsonObject now && target[key] is JsonObject current)
                Merge(current,old,now);
            else target[key]=after[key]?.DeepClone();
        }
    }
    internal void Write(string key,string value,string? baseline=null)
    {
        using var guard=new Mutex(false,@"Local\WinXotic.Mixer.ProfileWriter");
        try{if(!guard.WaitOne(500))throw new IOException("Mixer profile is busy");}
        catch(AbandonedMutexException){}
        try{
            Directory.CreateDirectory(root);
            var file=FileName(key);
            if(baseline!=null && Read(key,"null") is string latest && latest!=baseline &&
               JsonNode.Parse(latest) is JsonObject target && JsonNode.Parse(baseline) is JsonObject before &&
               JsonNode.Parse(value) is JsonObject after){
                Merge(target,before,after);
                value=target.ToJsonString();
            }
            string tmp=file+"."+Guid.NewGuid().ToString("N")+".tmp";
            try{
                if(System.Text.Encoding.UTF8.GetByteCount(value)>MaxProfileBytes || !Valid(key,value))throw new InvalidDataException("Invalid mixer profile");
                using(var stream=new FileStream(tmp,FileMode.CreateNew,FileAccess.Write,FileShare.None)){
                    stream.Write(System.Text.Encoding.UTF8.GetBytes(value));
                    stream.Flush(true);
                }
                if(!File.Exists(file))File.Move(tmp,file);
                else{
                    bool valid=false;
                    try{valid=new FileInfo(file).Length<=MaxProfileBytes && Valid(key,File.ReadAllText(file));}
                    catch(Exception ex) when(ex is System.Text.Json.JsonException or ArgumentException){ }
                    // Never replace a known good backup with a damaged primary.
                    File.Replace(tmp,file,valid && value!="null"?file+".bak":null);
                    if(value=="null")File.Delete(file+".bak");
                }
            }finally{if(File.Exists(tmp))File.Delete(tmp);}
        }finally{guard.ReleaseMutex();}
    }
}
