using GHelper;
using GHelper.Helpers;
using System.Text;
using System.Text.Json;

int passed = 0;
void Check(bool ok, string name)
{
    if (!ok) throw new Exception(name);
    Console.WriteLine($"PASS {++passed} {name}");
}
void Refuse<T>(Action operation, string name) where T : Exception
{
    try { operation(); }
    catch (T) { Check(true, name); return; }
    throw new Exception("Operation unexpectedly succeeded: " + name);
}

var root = Directory.CreateTempSubdirectory("wx-synthetic-recovery-");
try
{
    string path = Path.Combine(root.FullName, "settings.json");
    var options = new JsonSerializerOptions { AllowTrailingCommas = true };
    void Commit(string json) => SettingsStore.Commit(path, stream => stream.Write(Encoding.UTF8.GetBytes(json)), options);
    const string original = "{\"brightness\":50,}";
    const string updated = "{\"brightness\":47}";
    Commit(original);
    Check(File.ReadAllText(path) == original, "initial commit");
    Commit(updated);
    Check(File.ReadAllText(path + ".bak") == original, "previous version preserved");
    File.WriteAllText(path,"{");
    Commit(updated);
    Check(File.ReadAllText(path + ".bak") == original, "damaged primary cannot overwrite usable backup");
    Check(File.ReadAllText(Directory.GetFiles(root.FullName,"*.damaged-*").Single()) == "{", "damaged primary retained");
    foreach(var invalid in new[]{"null","[1]","{"})
        Refuse<InvalidDataException>(()=>Commit(invalid),"malformed staged settings denied");
    Refuse<IOException>(()=>SettingsStore.Commit(path, stream =>
    {
        stream.WriteByte(42);
        throw new IOException("synthetic write failure");
    }, options),"interrupted staging denied");
    using(var held = File.Open(path, FileMode.Open, FileAccess.Read, FileShare.None))
        Refuse<IOException>(()=>Commit(original),"locked primary preserved");
    Check(File.ReadAllText(path) == updated && File.ReadAllText(path+".bak")==original,"surviving settings intact");
    Check(!Directory.GetFiles(root.FullName,"*.tmp").Any(),"failed staging files removed");
    var budget=new SettingsStore();
    Check(Enumerable.Range(0,4).Select(_=>budget.RetryDelay(new IOException())).SequenceEqual(new[]{2000,8000,0,0}),
        "two delayed attempts then stop");
    budget.Reset();
    Check(budget.RetryDelay(new UnauthorizedAccessException())==0 && budget.RetryDelay(new InvalidDataException())==0,
        "permission and format failures cannot spin");
    Check(budget.RetryDelay(new IOException())==2000,"fresh edit resets retry budget");
    Check(!WinXoticHealth.BoostResult(false) && WinXoticHealth.Summary().Contains("active plan"),"unconfirmed change preserves failure and next action");
    Check(WinXoticHealth.BoostResult(true) && WinXoticHealth.Summary().Contains("Healthy"),"confirmed readback replaces failure");
    foreach(var item in new (string subsystem,Exception error,string hint)[]{
        ("Save Sync",new IOException("PRIVATE-DETAIL"),"compare revisions"),
        ("Streaming",new TimeoutException("PRIVATE-DETAIL"),"private route"),
        ("Moonlight catalog",new HttpRequestException("PRIVATE-DETAIL"),"pairing"),
        ("Settings",new UnauthorizedAccessException("PRIVATE-DETAIL"),"permissions"),
        ("Trailer playback",new FileNotFoundException("PRIVATE-DETAIL"),"decoder")})
    {
        int before=Logger.Count;
        WinXoticHealth.Failure(item.subsystem,item.error);
        WinXoticHealth.Failure(item.subsystem,item.error);
        Check(WinXoticHealth.Summary().Contains(item.hint) && Logger.Count==before+1,"actionable deduplicated "+item.subsystem);
    }
    Check(!WinXoticHealth.Summary().Contains("PRIVATE-DETAIL"),"exception details excluded");
}
finally { root.Delete(true); }

// No production logger, settings profile, client, game database or hardware access.
static class Logger
{
    public static int Count;
    public static string Redact(string value) => value;
    public static void WriteLine(string text)
    {
        if(text.Contains("PRIVATE-DETAIL")) throw new Exception("Unexpected diagnostic data");
        Count++;
    }
    public static void Capture(string name,Exception ex) => throw new Exception("Unexpected capture");
}
namespace GHelper { static class WinXoticVersion { internal const string Display="fixture"; } }
namespace GHelper.Library
{
    record Game(string Path);
    sealed class GameLibrary
    {
        public List<Game> Games()=>throw new Exception("Unexpected library call");
        public void Get(string path)=>throw new Exception("Unexpected lookup");
    }
}
