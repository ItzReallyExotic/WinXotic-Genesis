using System.Text.Json;
using GHelper;
using GHelper.Library;
using System.Security.Cryptography;
using System.Text;
using Sync = GHelper.Library.ExoticSaveSync;

static void Check(bool ok, string message)
{
    if (!ok) throw new Exception("FAIL " + message);
    Console.WriteLine("PASS " + message);
}
static void Refuse<T>(Action op, string message) where T:Exception
{
    try { op(); }
    catch (T) { Check(true,message); return; }
    throw new Exception("FAIL " + message);
}
static string Digest(string content) => Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(content)));
var root = Directory.CreateTempSubdirectory("wx-synthetic-save-");
try
{
    var local = Path.Combine(root.FullName, "game.sav");
    var remote = Path.Combine(root.FullName, "shared", "game.sav");
    var backups = Path.Combine(root.FullName, "backups");
    var paths = new Sync.Paths(local, remote);
    string Snapshot(string content) => Path.Combine(backups, Digest(content)+".save");
    string Match(string baseline="", bool send=false, bool receive=false, CancellationToken token=default)
        => Sync.Reconcile(paths, backups, baseline, send, receive, token);
    Refuse<IOException>(()=>Match(),"empty source and exchange refused");
    File.WriteAllText(local,"original");
    var first=Match();
    Check(first==Digest("original") && File.ReadAllText(remote)=="original","initial send and hash");
    Check(Match(first)==first && !Directory.Exists(backups),"matched files skip unnecessary backups");
    File.WriteAllText(remote,"second");
    var second=Match(first);
    Check(File.ReadAllText(local)=="second" && File.ReadAllText(Snapshot("original"))=="original","receive keeps original");
    File.WriteAllText(local,"local");
    File.WriteAllText(remote,"remote");
    Refuse<IOException>(()=>Match(second),"two changed versions require explicit choice");
    Check(File.ReadAllText(local)=="local" && File.ReadAllText(remote)=="remote","conflict keeps both");
    Refuse<InvalidOperationException>(()=>Match(second,true,true),"ambiguous choice rejected");
    var current=Match(second,receive:true);
    Check(File.ReadAllText(local)=="remote" && File.ReadAllText(Snapshot("local"))=="local"
        && File.ReadAllText(Snapshot("remote"))=="remote","resolution preserves both");
    File.WriteAllText(local,"latest");
    Refuse<OperationCanceledException>(()=>Match(current,token:new CancellationToken(true)),"cancellation blocks transfer");
    Check(File.ReadAllText(remote)=="remote","cancel preserves target");
    string conflict = Path.Combine(Path.GetDirectoryName(remote)!,"game.sync-conflict-123.sav");
    File.WriteAllText(conflict,"other");
    Refuse<IOException>(()=>Match(current,send:true),"Syncthing conflict blocks even manual send");
    File.Delete(conflict);
    Sync.RestoreSnapshot(local,Snapshot("original"),backups,default);
    Check(File.ReadAllText(local)=="original" && File.ReadAllText(Snapshot("latest"))=="latest","restore creates rollback snapshot");
    File.WriteAllText(Snapshot("local"),"damaged");
    Refuse<IOException>(()=>Sync.RestoreSnapshot(local,Snapshot("local"),backups,default),"snapshot digest mismatch refused");
    Check(File.ReadAllText(local)=="original","restore failure keeps existing save");
    Refuse<IOException>(()=>Sync.RestoreSnapshot(local,remote,backups,default),"snapshot outside backup folder refused");
    Check(!Directory.EnumerateFiles(root.FullName,"*.tmp",SearchOption.AllDirectories).Any(),"temporary files removed");
    var config=new Sync.Mapping(local,"fixture","game.sav");
    Sync.Set("synthetic",config);
    Check(Sync.Get("synthetic")==config && !Sync.TransferActive,"mapping retained");
    var gate = (SemaphoreSlim) typeof(Sync).GetField("transfer", System.Reflection.BindingFlags.Static
        | System.Reflection.BindingFlags.NonPublic)!.GetValue(null)!;
    gate.Wait();
    try
    {
        Check(!Sync.TryEnterGame() && !Sync.DuringGame,"active transfer blocks game launch");
        Refuse<InvalidOperationException>(()=>Sync.Set("synthetic",null),"active transfer blocks mapping change");
        Check(Sync.Get("synthetic")==config && Sync.TransferActive,"transfer owns original mapping until released");
    }
    finally { gate.Release(); }
    Check(Sync.TryEnterGame(),"game may launch after transfer");
    try
    {
        Refuse<InvalidOperationException>(()=>Sync.Set("synthetic",null),"mapping locked during gameplay");
        Check(Sync.Get("synthetic")==config && !Sync.TransferActive,"guard preserves mapping and releases lock");
    }
    finally { Sync.LeaveGame(); }
    Sync.Set("synthetic",null);
    Check(Sync.Get("synthetic")==null && File.Exists(local),"disable retains file");
    if (args.Contains("--conflicts"))
    {
        var shared = Path.GetDirectoryName(remote)!;
        JsonElement Folder(string folderId, bool paused=false, string mode="sendreceive", int devices=2) =>
            JsonSerializer.SerializeToElement(new { id=folderId, paused, type=mode, devices=new int[devices], path=shared });
        var expected=Sync.SelectPaths(config,Folder("fixture"));
        Check(expected.Local==local && expected.Exchange==Path.Combine(shared,"WinXoticSaves","game.sav"),"configured share only");
        foreach(var folder in new[]{Folder("wrong"),Folder("fixture",true),Folder("fixture",mode:"sendonly"),Folder("fixture",devices:1)})
            Refuse<IOException>(()=>Sync.SelectPaths(config,folder),"wrong, paused or unpaired share blocked");
        Refuse<InvalidDataException>(()=>Sync.SelectPaths(config with {Local=remote},Folder("fixture")),"live save inside share blocked");
        foreach(var bad in new[]{config with {FolderId=".."}, config with {FolderId="wrong/folder"},
            config with {SharedName="../game.sav"}, config with {Local=""}})
            Refuse<InvalidDataException>(()=>Sync.CheckMapping(bad),"invalid location rejected before service access");
        var baseline=Digest("recent");
        File.WriteAllText(remote,"recent");
        File.WriteAllText(local,"older");
        File.SetLastWriteTimeUtc(local,DateTime.UtcNow.AddDays(-1));
        Refuse<IOException>(()=>Match(baseline),"older local revision cannot automatically replace newer shared save");
        Check(File.ReadAllText(remote)=="recent","newer share retained");
        var approval=Sync.Inspect(paths);
        Check(approval.Local?.Bytes==5 && approval.Shared?.Digest==baseline && approval.Local.ToString().Contains(Digest("older")[..12]),
            "review displays metadata and content fingerprint");
        File.WriteAllText(remote,"changed after prompt");
        Refuse<IOException>(()=>Sync.Reconcile(paths,backups,baseline,true,false,default,approval),"approval invalidated by destination change");
        var choice=Sync.Inspect(paths);
        File.WriteAllText(local,"source changed");
        Refuse<IOException>(()=>Sync.Reconcile(paths,backups,baseline,true,false,default,choice),"approval invalidated by source change");
        Check(File.ReadAllText(remote)=="changed after prompt" && File.ReadAllText(local)=="source changed","both changed files preserved");
        var updated=Sync.Reconcile(paths,backups,baseline,true,false,default,Sync.Inspect(paths));
        Check(File.Exists(Snapshot("changed after prompt")) && File.Exists(Snapshot("source changed")) &&
            File.ReadAllText(remote)=="source changed","reviewed decision protects both snapshots");
        File.Delete(local);
        Refuse<IOException>(()=>Match(updated),"missing previously matched local save needs decision");
        Check(!File.Exists(local),"no automatic local resurrection");
        Match(updated,receive:true);
        File.Delete(remote);
        Refuse<IOException>(()=>Match(updated),"missing previously matched shared save needs decision");
        Check(!File.Exists(remote),"no automatic shared resurrection");
        Match(updated,send:true);
        File.WriteAllText(remote,"");
        Refuse<IOException>(()=>Match(updated),"empty replacement refused automatically");
        File.WriteAllText(remote,"older remote");
        File.SetLastWriteTimeUtc(remote,DateTime.UtcNow.AddDays(-2));
        Refuse<IOException>(()=>Match(updated),"older shared save cannot silently replace local progress");
        Check(File.ReadAllText(local)=="source changed","newer local save retained");
        var index=new {version=new[]{"a:2"},deleted=false,invalid=false};
        Sync.VerifyIndex(JsonSerializer.SerializeToElement(new {local=index,global=index}));
        Check(true,"matched index accepted");
        foreach(object bad in new object[]{new {version=new[]{"a:3"}},new {version=new[]{"a:2"},deleted=true},
            new {version=new[]{"a:2"},invalid=true},new {version=new[]{"a:2"},ignored=true},new {},false})
        {
            Refuse<IOException>(()=>Sync.VerifyIndex(JsonSerializer.SerializeToElement(new {local=index,global=bad})),"unusable global index blocked");
            Refuse<IOException>(()=>Sync.VerifyIndex(JsonSerializer.SerializeToElement(new {local=bad,global=index})),"unusable local index blocked");
        }
    }
    if (args.Contains("--rollback"))
    {
        File.WriteAllText(local,"candidate");
        File.WriteAllText(remote,"before");
        void Commit(Action race) => Sync.Replace(local,remote,Digest("candidate"),Digest("before"),backups,default,race);
        Refuse<IOException>(()=>Commit(()=>File.WriteAllText(remote,"late writer")),"late write at exact commit boundary reported");
        Check(File.ReadAllText(remote)=="late writer" && File.ReadAllText(local)=="candidate","unexpected displaced revision restored");
        Check(File.ReadAllText(Snapshot("late writer"))=="late writer","late revision independently recoverable");
        Check(!File.Exists(Sync.RecoveryFile(remote)) && !File.Exists(Sync.RecoveryFile(remote,true)),"recovered exchange clears transient files");
        File.WriteAllText(remote,"before");
        Refuse<IOException>(()=>Commit(()=>File.WriteAllText(local,"source race")),"source locked through commit");
        Check(File.ReadAllText(local)=="candidate" && File.ReadAllText(remote)=="before","blocked source mutation leaves both sides unchanged");
        var recovery=Sync.RecoveryFile(remote);
        File.WriteAllText(recovery,"interrupted");
        Refuse<IOException>(()=>Match(send:true),"interrupted exchange requires recovery before retry");
        Check(File.ReadAllText(recovery)=="interrupted" && File.ReadAllText(remote)=="before","interrupted rollback remains untouched");
        File.Delete(recovery);
        File.WriteAllText(Sync.RecoveryFile(local,true),"interrupted undo");
        Refuse<IOException>(()=>Sync.RestoreSnapshot(local,Snapshot("original"),backups,default),"interrupted undo blocks local restore");
        File.Delete(Sync.RecoveryFile(local,true));
        File.WriteAllText(Snapshot("second race"),"damaged");
        Refuse<IOException>(()=>Commit(()=>File.WriteAllText(remote,"second race")),"rollback snapshot collision fails closed");
        Check(File.ReadAllText(recovery)=="second race" && File.ReadAllText(Snapshot("second race"))=="damaged",
            "failed rollback retains exact displaced bytes and existing damaged evidence");
        Refuse<IOException>(()=>Match(send:true),"pending rollback blocks even a matching source");
        File.Delete(recovery);
        File.Delete(remote);
        Refuse<IOException>(()=>Sync.Replace(local,remote,Digest("candidate"),null,backups,default,()=>File.WriteAllText(remote,"appeared")),
            "new target created at commit boundary preserved");
        Check(File.ReadAllText(remote)=="appeared","concurrent creation survives");
        Check(!Directory.EnumerateFiles(root.FullName,"*.tmp",SearchOption.AllDirectories).Any(),"no unclaimed staging files left");
    }
    if (args.Contains("--review"))
    {
        Sync.Set("synthetic",config);
        Sync.RequireMapping("synthetic",config);
        Check(true,"saved fields accepted");
        var edited=config with {SharedName="edited.sav"};
        Refuse<InvalidOperationException>(()=>Sync.RequireMapping("synthetic",edited),"unsaved fields cannot target prior mapping");
        Sync.RecordMatch("synthetic",Digest("matched"));
        string recorded=Sync.Last("synthetic");
        Check(AppConfig.Baseline==Digest("matched") && DateTimeOffset.TryParse(recorded,out _),"baseline and timestamp committed");
        AppConfig.Reject=true;
        Refuse<IOException>(()=>Sync.Set("synthetic",edited),"mapping storage failure surfaced");
        Refuse<IOException>(()=>Sync.RecordMatch("synthetic",Digest("changed")),"history storage failure surfaced");
        Check(!Sync.TransferActive && Sync.Get("synthetic")==config && Sync.Last("synthetic")==recorded &&
            AppConfig.Baseline==Digest("matched"),"failed commit preserves mapping and matched baseline");
        AppConfig.Reject=false;
        Sync.Set("synthetic",edited);
        Check(Sync.Get("synthetic")==edited && Sync.Last("synthetic")=="" && AppConfig.Baseline=="","remap clears history together");
        foreach(string special in new[]{".stignore",".stfolder",".stversions",".syncthing.winxotic-abc.tmp",
                    "CON.sav","nul","Lpt9.save","COM1.log","name.sync-conflict-20261215.sav","slot.sav:stream"})
        {
            Refuse<InvalidDataException>(()=>Sync.CheckMapping(config with {SharedName=special}),"reserved share name");
            Refuse<InvalidDataException>(()=>Sync.CheckMapping(config with {Local=Path.Combine(root.FullName,special)}),"reserved local name");
        }
        var source=Snapshot("restore slot");
        File.WriteAllText(source,"restore slot");
        File.WriteAllText(local,"at review");
        Sync.Versions Review()=>Sync.Inspect(new(local,source));
        var approval=Review();
        File.WriteAllText(local,"later revision");
        Refuse<IOException>(()=>Sync.RestoreSnapshot(local,source,backups,default,approval),"later save blocks reviewed restore");
        Check(File.ReadAllText(local)=="later revision" && File.ReadAllText(source)=="restore slot","later save and backup intact");
        approval=Review();
        File.WriteAllText(source,"changed backup");
        Refuse<IOException>(()=>Sync.RestoreSnapshot(local,source,backups,default,approval),"changed backup blocks reviewed restore");
        File.WriteAllText(source,"restore slot");
        approval=Review();
        Refuse<OperationCanceledException>(()=>Sync.RestoreSnapshot(local,source,backups,new CancellationToken(true),approval),"cancelled restore");
        Sync.RestoreSnapshot(local,source,backups,default,approval);
        Check(File.ReadAllText(local)=="restore slot" && File.ReadAllText(Snapshot("later revision"))=="later revision","approved restore retains previous bytes");
        string interrupted=Sync.RecoveryFile(local),undo=Sync.RecoveryFile(local,true);
        File.WriteAllText(interrupted,"displaced game");
        File.WriteAllText(undo,"undo game");
        File.WriteAllText(Snapshot("undo game"),"corrupt game");
        Refuse<IOException>(()=>Sync.PreserveInterrupted(local,backups,default),"damaged duplicate prevents archive");
        Check(File.Exists(interrupted) && File.Exists(undo),"failed archive keeps both originals");
        File.Delete(Snapshot("undo game"));
        Refuse<OperationCanceledException>(()=>Sync.PreserveInterrupted(local,backups,new CancellationToken(true)),"cancel before archival");
        Check(Sync.TryEnterGame(),"game guard established");
        try { Refuse<InvalidOperationException>(()=>Sync.PreserveInterrupted(local,backups,default),"active game blocks archive"); }
        finally { Sync.LeaveGame(); }
        string other=Path.Combine(root.FullName,".syncthing.other.tmp");
        File.WriteAllText(other,"unrelated");
        Sync.PreserveInterrupted(local,backups,default);
        Check(File.ReadAllText(local)=="restore slot" && File.ReadAllText(other)=="unrelated","recovery preserves live and unrelated bytes");
        Check(File.ReadAllText(Snapshot("displaced game"))=="displaced game" && File.ReadAllText(Snapshot("undo game"))=="undo game"
            && File.ReadAllText(Snapshot("restore slot"))=="restore slot","current, displaced and undo snapshots preserved");
        var retained=Directory.GetFiles(Path.Combine(backups,"Recovery"),"*.review").Select(File.ReadAllText).Order().ToArray();
        Check(retained.SequenceEqual(["displaced game","undo game"]) && !File.Exists(interrupted) && !File.Exists(undo),"exact interrupted originals archived");
        Check(Sync.PreserveInterrupted(local,backups,default).StartsWith("No interrupted"),"repeat archive has no effect");
        Sync.RestoreSnapshot(local,Snapshot("undo game"),backups,default);
        Check(File.ReadAllText(local)=="undo game","verified interrupted version can be restored");
        File.Delete(remote);
        File.WriteAllText(Sync.RecoveryFile(remote),"save without target");
        Sync.PreserveInterrupted(remote,backups,default);
        Check(!File.Exists(remote) && File.ReadAllText(Snapshot("save without target"))=="save without target","missing target stays missing during archival");

    }

}
finally { root.Delete(true); }

namespace GHelper
{
    internal static class AppConfig
    {
        private static readonly Dictionary<string,string> data = new();
        internal static bool Is(string key) => false;
        internal static string GetString(string key,string fallback) => data.GetValueOrDefault(key,fallback);
        internal static void Set(string key,string value) => data[key]=value;
        internal static bool Reject;
        internal static string Baseline => data.Single(pair=>pair.Key.StartsWith("exotic_sync_hash_")).Value;
        internal static void CommitStrings(IReadOnlyDictionary<string,string> changes)
        {
            if (Reject) throw new IOException("injected config failure");
            foreach (var pair in changes) data[pair.Key]=pair.Value;
        }
    }
}
