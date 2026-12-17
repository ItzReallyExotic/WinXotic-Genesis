using GHelper;

static void Check(bool ok,string name)
{
    if (!ok) throw new Exception("FAIL "+name);
    Console.WriteLine("PASS "+name);
}
if (args.Contains("--streams"))
{
    using var pcOwner = new System.Diagnostics.Process();
    using var psOwner = new System.Diagnostics.Process();
    int pcCalls=0, psCalls=0, retries=0;
    var pc = new BackgroundActivity.StreamSession(pcOwner,false,()=>true,()=>++pcCalls>0,null);
    BackgroundActivity.BeginStream(pc);
    Check(BackgroundActivity.CaptureStream(false)==pc && BackgroundActivity.CaptureStream(true)==null,"PC card scope");
    Check(!pc.Request(true) && pcCalls==0,"PC cannot request console reconnect");
    var ps = new BackgroundActivity.StreamSession(psOwner,true,()=>true,()=>++psCalls>0,()=>++retries>0);
    BackgroundActivity.BeginStream(ps);
    BackgroundActivity.EndStream(pcOwner);
    Check(BackgroundActivity.CaptureStream(true)==ps && BackgroundActivity.CaptureStream(false)==null,"console survives stale PC exit");
    Check(!pc.Request(false) && pcCalls==0 && psCalls==0,"stale PC card has no effect");
    Check(ps.CanReconnect && ps.Request(true) && retries==1,"console reconnect request");
    Check(!ps.Request(true) && !ps.Request(false) && retries==1 && psCalls==0,"duplicate and conflicting requests blocked");
    var replacement = new BackgroundActivity.StreamSession(pcOwner,true,()=>true,()=>++psCalls>1,null);
    BackgroundActivity.BeginStream(replacement);
    Check(!replacement.CanReconnect && !replacement.Request(true),"console without reconnect capability");
    Check(!replacement.Request(false) && !replacement.Pending && replacement.Request(false) && psCalls==2,"declined close permits retry");
    var stale = new BackgroundActivity.StreamSession(psOwner,true,()=>true,()=>++psCalls>0,()=>++retries>0);
    BackgroundActivity.BeginStream(stale);
    BackgroundActivity.BeginStream(replacement);
    Check(!stale.Request(true) && !stale.Request(false) && retries==1 && psCalls==2,"same provider replacement revokes both callbacks");
    BackgroundActivity.BeginStream(new BackgroundActivity.StreamSession(pcOwner,false,()=>throw new InvalidOperationException(),()=>true,null));
    Check(!BackgroundActivity.Streaming,"disposed session unavailable");
    BackgroundActivity.EndStream(pcOwner);
    Check(!BackgroundActivity.Streaming && BackgroundActivity.CaptureStream(true)==null,"end clears stream");
}
using var download1 = BackgroundActivity.TrackDownload();
using var download2 = BackgroundActivity.TrackDownload();
var signal = BackgroundActivity.ActiveDownloadCompletion!;
download1.Complete();
download1.Dispose();
Check(!signal.IsCompleted,"first completion still waits for other tracked download");
download2.Dispose();
Check(!await signal && BackgroundActivity.ActiveDownloadCompletion==null,"incomplete scope blocks sleep");
using var download3 = BackgroundActivity.TrackDownload();
signal = BackgroundActivity.ActiveDownloadCompletion!;
download3.Complete();
download3.Dispose();
Check(await signal,"new batch completes independently");
foreach (var reason in new[] { "success","unconfirmed","failure","game","transfer","wake","dim",
    "cancel","late wake","late transfer","new download","denied","prepare failure" })
{
    using var session = new ScreenOffSession();
    if (reason!="unconfirmed") session.DisplayChanged(0);
    if (reason=="wake") session.DisplayChanged(1);
    if (reason=="dim") session.DisplayChanged(2);
    if (reason=="cancel") session.Cancel();
    bool transfer=reason=="transfer";
    GHelper.Library.MediaDependencies.Gameplay=reason=="game";
    BackgroundActivity.DownloadScope? pending=null;
    int prepared=0,suspended=0,undone=0;
    bool ready()=>!BackgroundActivity.Gameplay && !transfer && BackgroundActivity.ActiveDownloadCompletion==null;
    async Task Prepare()
    {
        prepared++;
        await Task.Yield();
        if (reason=="late wake") session.DisplayChanged(1);
        if (reason=="late transfer") transfer=true;
        if (reason=="new download") pending=BackgroundActivity.TrackDownload();
        if (reason=="prepare failure") throw new IOException();
    }
    bool result=false,failed=false;
    try
    {
        result=await session.FinishAsync(reason!="failure",ready,Prepare,
            ()=>{ suspended++; return reason!="denied"; },()=>undone++);
    }
    catch (IOException) when (reason=="prepare failure") { failed=true; }
    finally { pending?.Dispose(); }
    var expected=reason switch
    {
        "success" => (1,1,0),
        "denied" => (1,1,1),
        "late wake" or "late transfer" or "new download" or "prepare failure" => (1,0,1),
        _ => (0,0,0)
    };
    Check((prepared,suspended,undone)==expected && result==(reason=="success") && failed==(reason=="prepare failure"),reason);
}
namespace GHelper
{
    static class AppConfig
    {
        internal static bool Is(string key)=>false;
        internal static bool IsNotFalse(string key)=>true;
    }
}
namespace GHelper.Library { static class MediaDependencies { internal static bool Gameplay; } }
