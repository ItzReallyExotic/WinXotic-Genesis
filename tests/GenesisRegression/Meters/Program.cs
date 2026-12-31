using System.Reflection;
using System.Collections;
using System.Linq.Expressions;
using System.Runtime.Loader;

class Probe{ [System.Runtime.InteropServices.DllImport("user32.dll")] static extern int GetGuiResources(IntPtr h,int type); delegate void Sink(ReadOnlySpan<float> samples);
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
 float foreignPeak=.7f,foreignVolume=.75f;
 var list=new[]{"Mic","Chat","Music","System","Browser","Game","Alerts","Aux","custom_1"};
 foreach(var source in list){
  string key=source=="Mic"?"mic:fake":"app:"+source;
  if(source!="Mic")groups[key]=source;
  for(int i=1;i<6;i++)routes[source+"."+i]=true;
  inputs.Add(Activator.CreateInstance(chanT,flags,null,new object[]{key,source,(Func<float>)(()=>foreignVolume),(Action<float>)(_=>throw new Exception()),(Func<bool>)(()=>hardware),(Action<bool>)(_=>throw new Exception()),(Func<float>)(()=>{if(source=="Mic")rawReads++;return foreignPeak;}),new[]{42},true,null},null));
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
 if(!desk.IsHandleCreated || !desk.Visible)throw new InvalidOperationException("Meter probe must exercise live controls");
 using var bmp=new Bitmap(1200,800);
 using var g=Graphics.FromImage(bmp);
 void Draw(){using var paint=new PaintEventArgs(g,desk.ClientRectangle);Call("OnPaint",paint);}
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
 var draft=(Dictionary<string,float>)Snap("Draft");
 var levels=(Dictionary<string,(float L,float R,float A,float B)>)Get("stereo");
 var tracks=(Dictionary<string,(Rectangle Bounds,Color Color,Rectangle Thumb)>)Get("tracks");
 var preview=snapT.GetProperty("Preview");
 bool aud=false;
 float signal=.8f;float send=.33f;
 Set("SelectListen",(Func<bool,bool>)(v=>{aud=v;preview.SetValue(snapshot,v);return true;}));
 Set("MixPeak",(Func<bool,float>)(a=>a?.25f:.75f));
 Set("AudienceGain",(Func<int,float>)(pid=>send));
 Set("Meter",(Func<int,(float,float,float,float)>)(pid=>(signal,signal/2,signal*.7f,signal*.35f)));
 foreach(var k in list){draft[k]=.6f;draft[k+".aud"]=send;}
 void Refresh(){Call("Redraw");Draw();Frame();Draw();}
 void Page(string key){
  Call("HardwareCommand","page",-20);Refresh();
  for(int i=0;i<3&&!tracks.ContainsKey(key);i++){Call("HardwareCommand","page",1);Refresh();}
 }
 bool Near(float a,float b)=>Math.Abs(a-b)<.0001f;
 sys=true;
 if(args.Contains("--system-check")){
  var stat=BindingFlags.NonPublic|BindingFlags.Static;
  var engine=sf.GetMethod("IsEngineSession",stat);
  var native=((Lazy<string>)sf.GetField("enginePath",stat).GetValue(null)).Value;
  bool Engine(string name,string image)=> (bool)engine.Invoke(null,new object[]{"id",name,"id|"+image+"%b"+Guid.NewGuid().ToString("B")});
  Check(!string.IsNullOrEmpty(native)&&Engine("audiodg",native),"Exact Windows audio engine");
  Check(!Engine("audiodg",native+".exe")&&!Engine("audiodg",@"\Temp\audiodg.exe")&&!Engine("other",native),"Reject similar names and unrelated processes");
  Page("Mic");routes["Mic.1"]=false;snapT.GetProperty("MicSends").SetValue(snapshot,0);
  var privacyType=asm.GetType("GHelper.MicPrivacy",true);
  var privacy=Activator.CreateInstance(privacyType,true);
  Set("Privacy",privacy);
  bool Held()=>(bool)privacyType.GetProperty("Held",flags).GetValue(privacy);
  int saves=0;
  Set("CommitSafety",(Action)(()=>saves++));
  void Broadcast(){Refresh();Click("Mute Mic audience");Refresh();}
  bool Closed()=>!routes["Mic.1"]&&(int)Snap("MicSends")==0&&saves==0&&!Held();
  masks["Mic"]=63;Broadcast();
  Check(Closed()&&masks["Mic"]==63,"Legacy full mute without saved exclusions blocks Audience");
  masks["Mic"]=0;hardware=true;Broadcast();
  Check(Closed()&&hardware&&((string)Get("message")).Contains("Windows"),"Windows mute blocks Audience");
  hardware=false;outputs=false;Broadcast();
  Check(Closed(),"Stopped outputs block Audience");
  outputs=true;Set("BusReady",(Func<int,bool>)(row=>row!=1));Broadcast();
  Check(Closed(),"Unavailable Audience output blocks activation");
  Set("BusReady",(Func<int,bool>)(_=>true));
  var micInput=inputs[0];inputs.RemoveAt(0);Broadcast();
  Check(Closed(),"Missing mic blocks Audience");
  inputs.Insert(0,micInput);Broadcast();
  Check(routes["Mic.1"]&&(int)Snap("MicSends")==2&&masks["Mic"]==0&&saves==1&&!Held()&&!listen&&Peak("Mic.aud"),"Single broadcast click saves and arms Audience alone");
  Broadcast();
  Check(routes["Mic.1"]&&(int)Snap("MicSends")==2&&masks["Mic"]==2&&saves==2&&!Peak("Mic.aud"),"Active broadcast click mutes Audience without removing route");
  hardware=true;Broadcast();
  Check(masks["Mic"]==2&&saves==2&&hardware,"Windows mute blocks reactivation of saved Audience");
  hardware=false;masks["Mic"]=14;snapT.GetProperty("MicSends").SetValue(snapshot,20);
  Broadcast();
  Check(masks["Mic"]==12&&(int)Snap("MicSends")==22&&saves==3&&!Held()&&!listen,"Broadcast enables saved Audience while preserving unrelated consent and exclusions");
  Broadcast();
  Check(masks["Mic"]==14&&(int)Snap("MicSends")==22&&saves==4,"Broadcast mutes just Audience among active sends");
  Set("CommitSafety",(Action)(()=>{}));routes["Mic.1"]=false;snapT.GetProperty("MicSends").SetValue(snapshot,0);
  masks["Mic"]=63;snapT.GetProperty("MicBeforeMute").SetValue(snapshot,4);
  Refresh();Check(!Held(),"Legacy mixer-only state leaves Windows alone");
  Click("Mute Mic all sends");Refresh();
  Check(Held()&&masks["Mic"]==63&&!Peak("Mic")&&!Peak("Mic.aud"),"First explicit Mic press holds Windows and mixer");
  Click("Mute Mic audience");Refresh();
  Check(Held()&&masks["Mic"]==63,"Audience cannot change Windows master");
  Click("Mute Mic all sends");Refresh();
  Check(!Held()&&masks["Mic"]==4&&(int)Snap("MicSends")==0,"Second press restores exclusions without arming");
  masks["Mic"]=0;routes["Mic.1"]=true;snapT.GetProperty("MicSends").SetValue(snapshot,2);
  Click("Mute Mic audience");Refresh();
  Check(!Held()&&masks["Mic"]==2,"Audience only never requests endpoint mute");
  masks["Mic"]=0;Set("Privacy",null);
  routes["Mic.1"]=true;snapT.GetProperty("MicSends").SetValue(snapshot,62);
 }
 Page("Mic");
 string Profile()=>System.Text.Json.JsonSerializer.Serialize(snapshot);
 string beforeExternal=Profile();
 rawReads=0;
 foreach(float other in new[]{.7f,0f,.35f,0f}){
  foreignPeak=other;Refresh();
  Check(Peak("Mic.aud") && Peak("Mic") && rawReads==0 && Profile()==beforeExternal,"Independent tap with external peak "+other);
 }
 foreach(var k in list){
  Page(k);
  beforeExternal=Profile();
  hardware=true;foreignVolume=.12f;Refresh();
  // System loopback is independent of this one muted app. Other apps can play.
  bool otherAudio=k=="System" && sys;
  Check(Peak(k)==otherAudio && Peak(k+".aud")==otherAudio && Profile()==beforeExternal,"External mute and volume leave "+k+" profile intact");
  hardware=false;foreignVolume=.75f;Refresh();
  var b=k+".aud";
  Check(tracks.ContainsKey(k)&&tracks.ContainsKey(b)&&Near(levels[k].L,.48f)&&Near(levels[b].L,.264f)&&Near(levels[b].R,.132f),"Independent stereo "+k);
  foreach(var key in new[]{k,b}){
   bool bounded=true;
   var paint=deskT.GetMethod("PaintMeter",flags);
   using var buffer=new Bitmap(560,720);
   using var ctx=Graphics.FromImage(buffer);
   int previousCount=-1;
   foreach(float f in new[]{1f,.75f,.33f,.1f,0f,.51f}){
    draft[key]=f;Call("Redraw");Draw();
    var tr=tracks[key];
    int cap=Math.Clamp(tr.Bounds.Bottom-tr.Thumb.Bottom,0,tr.Bounds.Height);
    int Paint(float v){
     levels[key]=(v,v,v*.65f,v*.65f);
     ctx.Clear(Color.Black);
     paint.Invoke(desk,new object[]{ctx,key,tr.Bounds,Color.Lime,tr.Thumb});
     int count=0;
     for(int y=tr.Bounds.Top;y<tr.Bounds.Bottom;y++){
      var pixel=buffer.GetPixel(tr.Bounds.X+1,y);
      if(pixel.G<200)continue;
      if(y<tr.Thumb.Bottom)bounded=false;
      count++;
     }
     return count;
    }
    int loud=Paint(1f),quiet=Paint(.01f);
    bounded &= loud<=cap && (cap==0?loud==0:quiet<loud) && (f==0?loud==0:true);
    if(f<1f&&f!=.51f)bounded &= loud<=previousCount;
    previousCount=loud;
    levels[key]=default;
    ((Dictionary<string,float>)Get("envelopes"))[key]=1;
    ctx.Clear(Color.Black);
    paint.Invoke(desk,new object[]{ctx,key,tr.Bounds,Color.Lime,tr.Thumb});
    for(int y=tr.Bounds.Top;y<Math.Min(tr.Bounds.Bottom,tr.Thumb.Bottom);y++)
     if(buffer.GetPixel(tr.Bounds.X+1,y).G>=200)bounded=false;
   }
   Check(bounded,"Thumb ceiling, peak, dynamics and stale decay "+key);
   draft[key]=key==k?.6f:send;Refresh();
  }
  masks[k]=1; Refresh();Check(!Peak(k)&&Peak(b),"Personal muted "+k);
  masks[k]=2; Refresh();Check(Peak(k)&&!Peak(b),"Audience muted "+k);
  masks[k]=0;routes[b.Replace(".aud",".1")]=false;Refresh();Check(Peak(k)&&!Peak(b),"Audience disabled "+k);
  routes[k+".1"]=true;signal=0;Refresh();Check(!Peak(k)&&!Peak(b)&&Level(b)==0,"Idle "+k);signal=.8f;
 }
 inputs.Clear();sys=false;
 inputs.Add(Activator.CreateInstance(chanT,flags,null,new object[]{"cinema","Media",(Func<float>)(()=>.5f),(Action<float>)(_=>{}),(Func<bool>)(()=>false),(Action<bool>)(_=>{}),(Func<float>)(()=>throw new Exception("No endpoint fallback")),null,true,null},null));
 Set("Meter",(Func<int,(float,float,float,float)>)(pid=>pid==-2?(.8f,.4f,.5f,.25f):default));
 send=.165f; Page("Music");
 Check(Near(levels["Music"].L,.24f)&&Near(levels["Music.aud"].L,.132f),"Media trim and distinct bus gains");
 Check(levels.Where(x=>tracks.ContainsKey(x.Key)&&!x.Key.StartsWith("Music")).All(x=>x.Value==default),"No idle channel bleed");
 bool Lit(string k){
  var t=tracks[k];
  for(int y=t.Bounds.Top;y<t.Bounds.Bottom;y++)
    if(!t.Thumb.Contains(t.Bounds.X,y)&&bmp.GetPixel(t.Bounds.X+1,y).ToArgb()==t.Color.ToArgb())return true;
  return false;
 }
 Check(Lit("Music")&&Lit("Music.aud"),"Both actual bars lit in rendered bitmap");
 using(var shot=bmp.Clone(desk.ClientRectangle,bmp.PixelFormat))shot.Save("meters.png");
 Click("Listen Audience");Frame();Draw();
 int right=(int)Get("selectedPixels");
 Click("Listen Personal");Frame();Draw();
 Check(right>0&&right<(int)Get("selectedPixels"),"Selection uses only chosen mix");
 foreach(var k in list.Where(x=>x!="Mic")){
  groups["cinema"]=k;Page(k);Check(Peak(k)&&Peak(k+".aud"),"Media move "+k);
 }
 groups["cinema"]="Music";Page("Music");
 draft["Audience"]=0;Refresh();Check(!Peak("Music.aud")&&Peak("Music"),"Audience master zero");draft["Audience"]=1;
 void Cycle(int n){
  for(int i=0;i<n;i++){
   Click("Listen Audience");Frame();Draw();Click("Listen Personal");Frame();Draw();
   desk.Visible=false;desk.Visible=true;Frame();Draw();Application.DoEvents();
  }
 }
 (long bytes,int handles,int gdi,int user,bool uia) Stats(){
  GC.Collect();GC.WaitForPendingFinalizers();GC.Collect();
  using var p=System.Diagnostics.Process.GetCurrentProcess();
  bool uia=p.Modules.Cast<System.Diagnostics.ProcessModule>().Any(m=>m.ModuleName.Equals("UIAutomationCore.dll",StringComparison.OrdinalIgnoreCase));
  var t=(GC.GetTotalMemory(false),p.HandleCount,GetGuiResources(p.Handle,0),GetGuiResources(p.Handle,1),uia);
  Console.WriteLine($"Managed bytes, handles, GDI, USER, UIA: {t} threads={p.Threads.Count}");return t;
 }
 // Keep cold samples visible and exercise the control before measuring steady-state churn.
 Cycle(15);Stats();Cycle(100);var first=Stats();
 int batches=args.Contains("--extended")?4:2;
 var last=first;
 bool restarted=false;
 for(int batch=1;batch<=batches;batch++){
  Cycle(100);last=Stats();
  // Desktop accessibility clients can initialize COM and UIA asynchronously.
  // A single first attachment starts a new measurement regardless of handle count.
  // Never retry on resource growth or subtract an estimated cost from the result.
  if(!restarted && !first.uia && last.uia){
   Console.WriteLine("UI Automation initialized during sampling. Measuring a full window after attachment.");
   restarted=true;
   Cycle(100);first=Stats();batch=0;
  }
 }
 Check(last.bytes-first.bytes<1000000&&last.handles-first.handles<10&&last.gdi-first.gdi<8&&last.user-first.user<8,$"Bounded {200*batches} switches and {100*batches} hide/reopens");
 Environment.ExitCode=fail;
}}
