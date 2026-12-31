using System.Text.Json;

namespace GHelper;

internal static class GameCaptureRouting
{
    internal static bool Recognized(string image,bool tracked,bool listed,Func<string,bool> exists)
    {
        if(!Path.IsPathFullyQualified(image) || !image.EndsWith(".exe",StringComparison.OrdinalIgnoreCase) ||
            image.StartsWith(Environment.GetFolderPath(Environment.SpecialFolder.Windows)+@"\",StringComparison.OrdinalIgnoreCase))return false;
        string stem=Path.GetFileNameWithoutExtension(image).ToLowerInvariant();
        if(stem.Contains("launcher") || stem.Contains("crashreport") || stem.StartsWith("winxotic") ||
           stem.StartsWith("discord") || stem.StartsWith("riotclient") || stem.StartsWith("steamwebhelper") ||
           stem is "chrome" or "msedge" or "firefox" or "opera" or "brave" or "vivaldi" or "opera_gx" or "browser"
            or "teams" or "ms-teams" or "slack" or "telegram" or "zoom" or "whatsapp" or "skype" or "obs64"
            or "steam" or "battle.net" or "ubisoftconnect" or "eaapp" or "eadesktop" or "galaxyclient" or "xboxpcapp"
            or "explorer" or "svchost" or "system" or "audiodg" or "cmd" or "powershell" or "pwsh" or "gamebar"
            or "g-helper" or "msedgewebview2" or "applicationframehost" or "losslessscaling")return false;
        if(tracked || listed)return true;
        string dir=Path.GetDirectoryName(image)!;
        // Steam's URI-only catalog entries can lack a tracking executable.
        // Recognize the GameMaker payload only for the game's own named binary.
        if(dir.Contains(@"\steamapps\common\",StringComparison.OrdinalIgnoreCase) &&
           string.Equals(Path.GetFileName(dir).Replace(" ",""),stem.Replace(" ",""),StringComparison.OrdinalIgnoreCase) &&
           exists(Path.Combine(dir,"data.win")) && exists(Path.Combine(dir,"steam_api64.dll")) &&
           exists(Path.Combine(dir,"audiogroup1.dat")))return true;
        return stem.EndsWith("-win64-shipping",StringComparison.Ordinal) && dir.EndsWith(@"\Binaries\Win64",StringComparison.OrdinalIgnoreCase)
            || exists(Path.Combine(dir,"UnityPlayer.dll")) && exists(Path.Combine(dir,stem+"_Data","globalgamemanagers"))
            || stem.EndsWith("-game",StringComparison.Ordinal) && exists(Path.Combine(dir,"steam_api64.dll"));
    }

    internal static string? Override(Dictionary<string,string> rules,Dictionary<string,string> groups,string image)
    {
        // Session discovery uppercases process paths, but older profiles may
        // contain the original casing. Preserve explicit app rules across both.
        return Find(rules,image) ?? Find(groups,"exe:"+image);
    }

    private static string? Find(Dictionary<string,string> entries,string key)
    {
        if(entries.TryGetValue(key,out var value))return value;
        foreach(var pair in entries)
            if(pair.Key.Equals(key,StringComparison.OrdinalIgnoreCase))return pair.Value;
        return null;
    }

    internal static string? SavedRoute(Dictionary<string,string> rules,Dictionary<string,string> groups,string image)
    {
        if(Override(rules,groups,image) is {} route)return route;
        string identity=":"+image+":";
        foreach(var pair in groups)
            if(pair.Key.StartsWith("app:",StringComparison.OrdinalIgnoreCase) &&
                pair.Key.Contains(identity,StringComparison.OrdinalIgnoreCase) && pair.Value!="Game")
                return pair.Value;
        return null;
    }

    // A local change takes effect before its deferred profile write. Once the
    // other mixer writes a newer explicit Game rule, the old local veto must
    // not permanently block capture when this panel is hidden.
    internal sealed class LiveRules
    {
        private readonly Dictionary<string,string> rules;
        private readonly long stamp;
        internal LiveRules(Dictionary<string,string> source,IEqualityComparer<string> comparer)
            : this(source,comparer,MixerProfileStore.User.Stamp("wx_mix_0")){}
        internal LiveRules(Dictionary<string,string> source,IEqualityComparer<string> comparer,long stamp)
        {
            this.stamp=stamp;
            rules=new(comparer);
            foreach(var (path,group) in source)
                rules[path]=source.GetValueOrDefault(path.ToUpperInvariant(),group);
        }
        internal bool Allows(string image,long current,string? saved)
        {
            if(current==0 || saved is not (null or "Game"))return false;
            return rules.GetValueOrDefault(image,"Game")=="Game" ||
                saved=="Game" && stamp>0 && current>stamp;
        }
    }

    internal static HashSet<string> Catalog(string json)
    {
        var paths=new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        using var doc=JsonDocument.Parse(json);
        void Add(string? image){
            if(image!=null && Path.IsPathFullyQualified(image) && image.EndsWith(".exe",StringComparison.OrdinalIgnoreCase))paths.Add(image);
        }
        if(doc.RootElement.ValueKind!=JsonValueKind.Array)return paths;
        foreach(var entry in doc.RootElement.EnumerateArray()){
            if(entry.ValueKind!=JsonValueKind.Object)continue;
            if(entry.TryGetProperty("Actions",out var actions) && actions.ValueKind==JsonValueKind.Array && actions.GetArrayLength()>0){
                foreach(var action in actions.EnumerateArray()){
                    if(action.ValueKind!=JsonValueKind.Object)continue;
                    if(action.TryGetProperty("TrackingExecutable",out var tracking) && tracking.ValueKind==JsonValueKind.String && !string.IsNullOrWhiteSpace(tracking.GetString()))
                        Add(tracking.GetString());
                    else if(action.TryGetProperty("Kind",out var kind) && kind.ToString() is "0" or "3" or "Executable" or "Emulator" &&
                        action.TryGetProperty("Target",out var target) && target.ValueKind==JsonValueKind.String)Add(target.GetString());
                }
            }else if(entry.TryGetProperty("Path",out var path) && path.ValueKind==JsonValueKind.String)Add(path.GetString());
        }
        return paths;
    }
}

#if !GAME_ROUTE_TEST
public partial class SettingsForm
{
    private static readonly object gameRouteGate=new();
    private static long nextGameCheck;
    private static readonly Dictionary<(string,int),bool> recognizedGames=new();
    private static HashSet<string> knownGames=new(StringComparer.OrdinalIgnoreCase);
    private static string? lastCatalog,lastLegacy;
    private static bool RecognizedGame(string image,int pid)
    {
        if(pid<=0 || pid==Environment.ProcessId || MixerInfrastructure.Contains(Path.GetFileNameWithoutExtension(image)))return false;
        lock(gameRouteGate){
            long now=Environment.TickCount64;
            bool tracked=false;
            if(now>=nextGameCheck){
                nextGameCheck=now+2000;
                recognizedGames.Clear();
                try{
#if MIXER_DESKTOP
                    string config=Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData),"GHelper","config.json");
                    using var doc=JsonDocument.Parse(File.ReadAllText(config));
                    string Read(string key)=>doc.RootElement.TryGetProperty(key,out var value)?value.ToString():"[]";
                    string catalog=Read("phase4_library_catalog"),legacy=Read("cosmic_games");
#else
                    string catalog=AppConfig.GetString("phase4_library_catalog","[]"),legacy=AppConfig.GetString("cosmic_games","[]");
#endif
                    if(catalog!=lastCatalog || legacy!=lastLegacy){
                        var paths=GameCaptureRouting.Catalog(catalog);
                        paths.UnionWith(GameCaptureRouting.Catalog(legacy));
                        knownGames=paths;lastCatalog=catalog;lastLegacy=legacy;
                    }
                }catch(Exception){knownGames.Clear();lastCatalog=lastLegacy=null;}
            }
#if !MIXER_DESKTOP
            try{tracked=Library.QuickResumeSession.Current?.GameId==pid;}catch(InvalidOperationException){return false;}
#endif
            if(tracked)return GameCaptureRouting.Recognized(image,true,false,File.Exists);
            if(recognizedGames.TryGetValue((image,pid),out var cached))return cached;
            return recognizedGames[(image,pid)]=GameCaptureRouting.Recognized(image,false,knownGames.Contains(image),File.Exists);
        }
    }

    private static string ChannelGroup(MixSnapshot state,MixChannel channel)
    {
        if(channel.Image is not {} image)return state.Groups.GetValueOrDefault(channel.Key,"Solo");
        return GameCaptureRouting.Override(state.Rules,state.Groups,image) ??
            state.Groups.GetValueOrDefault(channel.Key,channel.AutomaticGame?"Game":"Solo");
    }

#if !MIXER_DESKTOP
    private volatile HashSet<int> captureConflicts=[];
    private long captureStamp=-1;
    private MixSnapshot? savedCaptureRoutes;
    private volatile GameCaptureRouting.LiveRules liveCaptureRules=new(new(),StringComparer.OrdinalIgnoreCase,0);

    internal bool IsGameRoute(LosslessScalingTarget target)
    {
        string image=target.Executable.ToUpperInvariant();
        if(captureConflicts.Contains(target.Pid) || !RecognizedGame(image,target.Pid))return false;
        lock(gameRouteGate){
            var store=MixerProfileStore.User;
            long stamp=store.Stamp("wx_mix_0");
            if(stamp==0)return false;
            if(stamp!=captureStamp){
                if(!store.TryReadCurrentRoutes(out string json))return false;
                if(json!="null" && !ValidMixerProfile(json))return false;
                savedCaptureRoutes=ValidMixerProfile(json)?JsonSerializer.Deserialize<MixSnapshot>(json):null;
                captureStamp=stamp;
            }
            string? route=savedCaptureRoutes is {} state?GameCaptureRouting.SavedRoute(state.Rules,state.Groups,image):null;
            return liveCaptureRules.Allows(image,stamp,route);
        }
    }
#endif
}
#endif
