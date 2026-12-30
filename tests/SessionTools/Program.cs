using System.IO;
using System.Reflection;
using System.Text.Json;

var runtime = Assembly.LoadFrom(Path.GetFullPath(args.Single()));
var form = runtime.GetType("GHelper.SettingsForm", true);
var setup = form.GetNestedType("Setup", BindingFlags.NonPublic);
foreach (var mode in new[] {0,1,2})
foreach (var adaptive in new[] {false,true})
foreach (var pad in new[] {-1,0,1,2,3})
{
    string json = JsonSerializer.Serialize(new { Mode=mode, Adaptive=adaptive, Fps=60, Goal=60, Budget=17,
        Input=1, Width=1600, Height=900, Hz=60, Scaling=true, Gyro=false, Pad=pad, DockWidth=660, Audio="Display" });
    if(JsonSerializer.Serialize(JsonSerializer.Deserialize(json,setup),setup)!=json) throw new Exception("Setup round trip");
}
Console.WriteLine("PASS 30 setup JSON round trips against packaged runtime");
var changes = form.GetNestedType("Changes", BindingFlags.NonPublic);
var lease = Activator.CreateInstance(changes);
var flags = BindingFlags.NonPublic|BindingFlags.Instance;
void Add(Action action) => changes.GetMethod("Add",flags).Invoke(lease,[action]);
int value=3;
Add(()=>{if(value==2)value=1;});
Add(()=>throw new IOException());
Add(()=>{if(value==3)value=2;});
changes.GetMethod("Restore",flags).Invoke(lease,null);
if(value!=1) throw new Exception("Lease order");
value=8;
changes.GetMethod("Restore",flags).Invoke(lease,null);
if(value!=8) throw new Exception("Stale release");
Console.WriteLine("PASS reverse restore, failure isolation and idempotence");
var session=runtime.GetType("GHelper.Library.QuickResumeSession",true);
var track=session.GetMethod("Track",BindingFlags.NonPublic|BindingFlags.Static);
var identity=session.GetMethod("Identity",BindingFlags.NonPublic|BindingFlags.Static);
using var current=System.Diagnostics.Process.GetCurrentProcess();
foreach (string rom in new[]{"synthetic-A.rom","synthetic-B.rom"})
{
    using var game=(IDisposable)track.Invoke(null,["fixture",current,rom]);
    if(!Equals(identity.Invoke(null,[current.Id,"host.exe"]),rom) ||
        !Equals(identity.Invoke(null,[0,"other.exe"]),"other.exe")) throw new Exception("ROM isolation");
}
Console.WriteLine("PASS two ROMs on one host and unrelated process isolation");