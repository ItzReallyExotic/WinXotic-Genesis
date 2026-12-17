using System.Diagnostics;
using GHelper.Library;

if (args.Length!=2 || !Path.IsPathFullyQualified(args[0]) || !Path.IsPathFullyQualified(args[1]) ||
    !Path.GetFileName(args[0]).Equals("ffmpeg.exe",StringComparison.OrdinalIgnoreCase) ||
    !Path.GetFileName(args[1]).Equals("ffprobe.exe",StringComparison.OrdinalIgnoreCase))
    throw new ArgumentException("Pass the approved absolute FFmpeg and FFprobe executable paths.");
using var timeout=new CancellationTokenSource(TimeSpan.FromSeconds(12));
int checks=0;
void Check(bool ok,string label)
{
    if (!ok) throw new Exception(label);
    Console.WriteLine($"PASS {++checks} {label}");
}
void Deny(string name,params string[] lines)
{
    bool refused=false;
    try { MediaDependencies.ValidateVersion(name,lines); }
    catch (IOException) { refused=true; }
    Check(refused,name+" malformed or mismatched response refused");
}
Deny("FFmpeg","ok","ffprobe version 9.1");
Deny("FFmpeg","ffmpeg version 9.1");
Deny("FFmpeg","ffmpeg version 9.1","ffprobe version 8.1");
Deny("FFmpeg","ffmpeg version 9.1","ffmpeg version 9.1");
Deny("yt-dlp","unrelated");
Deny("Deno","ffmpeg version 9.1");
Check(MediaDependencies.ValidateVersion("yt-dlp",["2026.12.01"])=="2026.12.01","date release");
Check(MediaDependencies.ValidateVersion("Deno",["deno 2.3.1 (stable)"])=="2.3.1","runtime version");
bool blocked=false;
try { MediaDependencies.RequireAutomaticSetup("FFmpeg"); }
catch(MediaDependencies.ProvisioningException){ blocked=true; }
Check(blocked,"obey disabled automatic installation on demand");
AppConfig.Auto=true;
MediaDependencies.Gameplay=true;
blocked=false;
try { MediaDependencies.RequireAutomaticSetup("FFmpeg"); }
catch(IOException){ blocked=true; }
Check(blocked,"defer setup during gameplay");
MediaDependencies.Gameplay=false;
MediaDependencies.RequireAutomaticSetup("FFmpeg");
Check(true,"allowed setup decision with no network or installation");
var timer=Stopwatch.StartNew();
var actual=await MediaDependencies.VerifySetAsync("FFmpeg",args,timeout.Token,true);
double cold=timer.Elapsed.TotalMilliseconds;
timer.Restart();
var reused=await MediaDependencies.VerifySetAsync("FFmpeg",args,timeout.Token,true);
double warm=timer.Elapsed.TotalMilliseconds;
Check(actual==reused,"verified version cache retains matching pair");
bool rejected=false;
try {await MediaDependencies.VerifySetAsync("FFmpeg",[args[1],args[0]],timeout.Token,true);}
catch(IOException){rejected=true;}
Check(rejected,"real swapped FFmpeg and FFprobe rejected even on cache hit");
bool cancelled=false;
try {await MediaDependencies.VerifySetAsync("FFmpeg",args,new CancellationToken(true),true);}
catch(OperationCanceledException){cancelled=true;}
Check(cancelled,"cancellation checked on cache hit");
Console.WriteLine($"FFmpeg {actual} coldMs={cold:F2} warmMs={warm:F2}");

namespace GHelper.Library
{
    internal static class AppConfig
    {
        internal static bool Auto;
        internal static bool Is(string key)=>key=="cosmic_media_auto_install" && Auto;
        internal static string GetString(string key)=>"";
    }
    internal static class WinXoticHealth {internal static void Report(string key,string state,string reason)=>throw new NotSupportedException();}
    internal static class Logger {internal static void WriteLine(string message)=>throw new NotSupportedException();}
    internal static class BackgroundActivity
    {
        internal static bool DownloadsDeferred=>true;
        internal static Transfer TrackDownload()=>throw new NotSupportedException("No downloads");
        internal sealed class Transfer : IDisposable {public void Complete(){} public void Dispose(){}}
    }
}
