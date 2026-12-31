using System.Reflection;
using System.Collections;
using System.Linq.Expressions;
using System.Runtime.Loader;

class Probe{ delegate void Sink(ReadOnlySpan<float> samples);
 [STAThread]static void Main(string[] args){
 var path=Path.GetFullPath(args[0]);
 AssemblyLoadContext.Default.Resolving+=(ctx,name)=>{var p=Path.Combine(Path.GetDirectoryName(path),name.Name+".dll");return File.Exists(p)?ctx.LoadFromAssemblyPath(p):null;};
 var asm=AssemblyLoadContext.Default.LoadFromAssemblyPath(path);
 var sf=asm.GetType("GHelper.SettingsForm",true);
 var flags=BindingFlags.NonPublic|BindingFlags.Public|BindingFlags.Instance;
 var deskT=sf.GetNestedType("MixDesk",BindingFlags.NonPublic);
 var chanT=sf.GetNestedType("MixChannel",BindingFlags.NonPublic);
 var snapT=sf.GetNestedType("MixSnapshot",BindingFlags.NonPublic);
 using var desk=(Control)Activator.CreateInstance(deskT,true);
 object Call(string name,params object[] args)=>deskT.GetMethod(name,flags).Invoke(desk,args);
 void Set(string name,object value)=>deskT.GetField(name,flags).SetValue(desk,value);
 object Get(string name)=>deskT.GetField(name,flags).GetValue(desk);
 object snapshot=Activator.CreateInstance(snapT,true);
 object Snap(string prop)=>snapT.GetProperty(prop).GetValue(snapshot);
 var masks=(Dictionary<string,int>)Snap("MutedBuses");
 var routes=(Dictionary<string,bool>)Snap("Routes");
 var groups=(Dictionary<string,string>)Snap("Groups");
 var inputs=(IList)Activator.CreateInstance(typeof(List<>).MakeGenericType(chanT));
 bool hardware=false,listen=false,outputs=true,sys=false;
 int peakReads=0,rawReads=0,systemReads=0;
 var list=new[]{"Mic","Chat","Music","System","Browser","Game","Alerts","Aux","custom_1"};
 foreach(var source in list){
  string key=source=="Mic"?"mic:fake":"app:"+source;
  if(source!="Mic")groups[key]=source;
  for(int i=1;i<6;i++)routes[source+"."+i]=true;
  inputs.Add(Activator.CreateInstance(chanT,flags,null,new object[]{key,source,(Func<float>)(()=>.75f),(Action<float>)(_=>throw new Exception()),(Func<bool>)(()=>hardware),(Action<bool>)(_=>throw new Exception()),(Func<float>)(()=>{if(source=="Mic")rawReads++;return .7f;}),new[]{42},true,null},null));
 }
 ((HashSet<string>)Snap("Extras")).Add("custom_1");
 snapT.GetProperty("MicSends").SetValue(snapshot,62);
 Set("Inputs",inputs);
 Set("Snapshot",Expression.Lambda(typeof(Func<>).MakeGenericType(snapT),Expression.Constant(snapshot)).Compile());
 var arg=Expression.Parameter(chanT);
 Set("Alias",Expression.Lambda(typeof(Func<,>).MakeGenericType(chanT,typeof(string)),Expression.Property(arg,"Name"),arg).Compile());
 Set("CommitSafety",(Action)(()=>{}));Set("Commit",(Action)(()=>{}));
 Set("OutputOn",(Func<bool>)(()=>outputs));Set("SystemOn",(Func<bool>)(()=>sys));
 Set("FilterActive",(Func<bool>)(()=>false));Set("Monitoring",(Func<bool>)(()=>listen));
 Set("ToggleMonitor",(Func<string>)(()=>{listen=!listen;return "toggle";}));
 Set("BusReady",(Func<int,bool>)(_=>true));Set("ChatAvailable",(Func<bool>)(()=>true));
 Set("OutputStatus",(Func<string>)(()=>"synthetic"));Set("Paused",(Func<bool>)(()=>false));
 Set("Meter",(Func<int,(float,float,float,float)>)(pid=>{if(pid==0)peakReads++;if(pid==-1)systemReads++;return (.8f,.8f,.7f,.7f);}));
 desk.Size=new Size(560,720);Set("Side",true);
 desk.CreateControl();
 using var bmp=new Bitmap(1200,800);
 using var g=Graphics.FromImage(bmp);
 void Draw(){Call("OnPaint",new PaintEventArgs(g,desk.ClientRectangle));}
 void Frame(){Call("Frame");}
 void Click(string name){
  foreach(var zone in (IEnumerable)Get("zones"))if((string)zone.GetType().GetProperty("Name").GetValue(zone)==name){
    ((Action)zone.GetType().GetProperty("Click").GetValue(zone))();return;
  }
  throw new Exception("Missing "+name);
 }
 float Level(string k)=>((Dictionary<string,float>)Get("envelopes")).GetValueOrDefault(k);
 bool Peak(string k)=>((Dictionary<string,(float,float,float,float)>)Get("stereo")).GetValueOrDefault(k)!=default;
 int fail=0;
 void Check(bool ok,string name){Console.WriteLine((ok?"PASS ":"FAIL ")+name);if(!ok)fail++;}
 Set("measured",true);
 var clock=System.Diagnostics.Stopwatch.StartNew();
 int reads=0,hidden=0,paints=0,invalid=0;
 void Cost(string source){
    reads++;if(source is "Game" or "Alerts" or "Aux" or "custom_1")hidden++;
    var target=clock.ElapsedTicks+System.Diagnostics.Stopwatch.Frequency/5000;
    while(clock.ElapsedTicks<target)Thread.SpinWait(10);
 }
 var sources=list.Skip(1).ToArray();
 for(int i=0;i<32;i++){
  string source=sources[i%sources.Length];string key="app:s"+i;
  groups[key]=source;
  inputs.Add(Activator.CreateInstance(chanT,flags,null,new object[]{key,source,(Func<float>)(()=>.75f),(Action<float>)(_=>throw new Exception()),(Func<bool>)(()=>{Cost(source);return false;}),(Action<bool>)(_=>throw new Exception()),(Func<float>)(()=>.7f),new[]{42},true,null},null));
 }
 desk.Size=new Size(455,700);
 desk.Invalidated+=(s,e)=>invalid++;
 Call("ShowTable"); Draw();
 Call("HardwareCommand","page",1);Draw();Frame();
 Call("HardwareCommand","page",-1);Draw();Frame();
 Console.WriteLine("visible "+string.Join(",",((IDictionary)Get("tracks")).Keys.Cast<string>()));
 var frames=new List<double>();var draw=new List<double>();var action=new List<double>();
 for(int i=-16;i<96;i++){
  if(i==0){reads=hidden=paints=invalid=0;}
  long start=clock.ElapsedTicks;
  int old=invalid;
  Frame();
  double Ms(long t)=>1000d*(clock.ElapsedTicks-t)/System.Diagnostics.Stopwatch.Frequency;
  if(i>=0)frames.Add(Ms(start));
  bool control=i%6==0;
  if(control)Call("HardwareCommand","submix",0);
  if(invalid!=old){var paintStart=clock.ElapsedTicks;Draw();paints++;if(i>=0)draw.Add(Ms(paintStart));}
  if(i>=0&&control)action.Add(Ms(start));
  var sleep=(int)Math.Floor(15-Ms(start));if(sleep>0)Thread.Sleep(sleep);
 }
 void Report(string label,List<double> times){
  times.Sort();Console.WriteLine($"{label} ms n={times.Count} p50={times[times.Count/2]:F3} p95={times[(int)(times.Count*.95)]:F3} max={times.Last():F3}");
 }
 Console.WriteLine($"96 frames, 32 synthetic app session delegates at 0.2 ms each, 16 controller toggles, reads={reads} hidden={hidden} paints={paints} invalidated={invalid}");
 Report("frame",frames);Report("paint",draw);Report("frame plus action to paint",action);
 }
}
