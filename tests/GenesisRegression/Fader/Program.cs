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
 var values=new Dictionary<string,float>();
 int writes=0;
 void Add(string key,float level,bool studio){
  values[key]=level;
  if(!key.StartsWith("master:"))groups[key]="Music";
  inputs.Add(Activator.CreateInstance(chanT,flags,null,new object[]{key,key,(Func<float>)(()=>values[key]),(Action<float>)(v=>{values[key]=v;writes++;}),(Func<bool>)(()=>false),(Action<bool>)(_=>throw new Exception()),(Func<float>)(()=>0),new[]{42},studio,null},null));
 }
 Add("app:low",.25f,false);Add("app:high",.75f,false);Add("master:fake",.5f,false);
 var draft=(Dictionary<string,float>)Snap("Draft");
 var unlinked=(HashSet<string>)Snap("Unlinked");unlinked.Add("Music");
 for(int j=0;j<=5;j++)routes["Music."+j]=true;
 bool listen=false,outputs=true,sys=false;
 int peakReads=0,systemReads=0;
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

 int fails=0;
 void Check(bool ok,string msg){if(!ok)fails++;Console.WriteLine((ok?"PASS ":"FAIL ")+msg);}
 bool Eq(float a,float b)=>Math.Abs(a-b)<0.00001f;
 object Zone(string name)=>((IEnumerable)Get("zones")).Cast<object>().First(z=>(string)z.GetType().GetProperty("Name").GetValue(z)==name);
 Rectangle Bounds(object z)=>(Rectangle)z.GetType().GetProperty("R").GetValue(z);
 void Slide(object z,Point p)=>((Action<Point>)z.GetType().GetProperty("Slide").GetValue(z))(p);
 void Refresh(){Set("nextCheck",long.MaxValue);Call("Sample",true);Draw();}
 Console.WriteLine($"File {Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(File.ReadAllBytes(path)))}");
 int Turn(string key,int delta,bool wheel,long now)=>(int)Call("Turn",key,delta,wheel,now);
 Check(Turn("Mic",1,false,1)==1 && Turn("Mic",1,false,2)==1,"Fast turns remain 1% with acceleration off");
 Check(Turn("Music",40,true,4)==0&&Turn("Music",40,true,5)==0&&Turn("Music",40,true,6)==1,"High resolution wheel accumulates a detent");
 Check(Turn("Mic",60,true,7)==0&&Turn("Chat",60,true,8)==0&&Turn("Chat",-60,true,9)==0,"Partial wheel steps isolated and reversible");
 snapT.GetProperty("Accelerate").SetValue(snapshot,true);
 Check(Turn("Mic",1,false,100)==1&&Turn("Mic",1,false,160)==2&&Turn("Mic",1,false,170)==4
    &&Turn("Mic",-1,false,171)==-1&&Turn("Mic.aud",-1,false,172)==-1,"Speed, direction and destination isolation");
 snapT.GetProperty("EncoderStep").SetValue(snapshot,3);
 Check(Turn("Mic",1,false,300)==3&&Turn("Mic",int.MaxValue,false,301)==100&&Turn("Mic",int.MinValue,false,302)==-100,"Sensitivity and large delta saturation");
 var roundTrip=System.Text.Json.JsonSerializer.Deserialize(System.Text.Json.JsonSerializer.Serialize(snapshot,snapT),snapT);
 Check((bool)snapT.GetProperty("Accelerate").GetValue(roundTrip)&&(int)snapT.GetProperty("EncoderStep").GetValue(roundTrip)==3,"Profile roundtrip");
 snapT.GetProperty("Accelerate").SetValue(snapshot,false);snapT.GetProperty("EncoderStep").SetValue(snapshot,1);
 draft["Mic"]=.329f;draft["Mic.aud"]=.712f;Call("Level","Mic",false,.447f);
 Check(Eq(draft["Mic"],.45f)&&Eq(draft["Mic.aud"],.83f),"Mic and linked follower use whole percent");
 draft.Clear();
 foreach(int width in new[]{480,560,1180}){
  desk.Size=new Size(width,750);Set("Side",width!=1180);Set("Expanded",width==1180);
  foreach(string focus in new[]{"Music personal","Music audience","Listening volume","Audience volume"}){
   values["app:low"]=.25f;values["app:high"]=.75f;values["master:fake"]=.5f;
   draft.Clear();draft["Audience"]=.5f;
   Refresh();Set("focus",focus);Set("adjust",true);
   float Current()=>focus switch{"Music personal"=>values["app:high"],"Listening volume"=>values["master:fake"],"Audience volume"=>draft["Audience"],_=>draft.GetValueOrDefault("Music.aud",.5f)};
   float before=Current();Call("Adjust",8);float up=Current();
   if(focus is "Listening volume" or "Audience volume"){
    float other=focus=="Listening volume"?draft["Audience"]:values["master:fake"];
    Check(Eq(other,.5f)&&Eq(values["app:low"],.25f)&&Eq(values["app:high"],.75f),$"{width} {focus} isolates the other master and app balance");
   }
   Call("Adjust",4);float back=Current();
   Check(Eq(up,before+.01f)&&Eq(back,before),$"{width} {focus} {Bounds(Zone(focus)).Size} {before:F6} → {up:F6} → {back:F6}");
  }
 }
 values["app:low"]=.25f;values["app:high"]=.75f;draft.Clear();Refresh();
 Set("selected",2);Set("audienceFocus",false);Call("HardwareCommand","gain",1);
 Check(Eq(values["app:high"],.76f),"Hardware +1 from larger unequal session");
 Check(Eq(values["app:low"],.76f/3),"Unequal sessions keep their balance after a nudge");
 values["app:high"]=.2f;
 Refresh();
 Check(Eq((float)Call("StripLevel","Music",false),.76f),"External app change cannot move the mixer slider");
 Call("HardwareCommand","gain",1);
 Check(Eq(values["app:high"],.77f),"External change cannot rebase mixer step");
 Call("HardwareCommand","gain",-1);
 Add("app:silent",0,false);Refresh();
 Call("Level","Music",false,0f);Call("Level","Music",false,.75f);
 Check(Eq(values["app:low"],.25f)&&Eq(values["app:high"],.75f)&&values["app:silent"]==0,"Direct group preserves balance and silent trim through zero");
 Add("app:virtual",.9f,true);draft["Music"]=.5f;Refresh();
 Set("focus","Music personal");Set("adjust",true);Call("Adjust",8);
 Check(Eq(draft["Music"],.51f)&&Eq(values["app:high"],.765f)&&Eq(values["app:virtual"],.9f),"Mixed group uses group value and leaves virtual trim alone");
 Call("Adjust",4);
 foreach(float boundary in new float[]{0,1}){
  Call("Level","Music",false,boundary);Call("Level","Music",false,.5f);
  Check(Eq(values["app:high"],.75f)&&Eq(values["app:low"],.25f)&&values["app:silent"]==0&&Eq(values["app:virtual"],.9f),$"Mixed group balance round trip via {boundary}, retrieved high={values["app:high"]}");
 }
 inputs.Clear();Add("app:studio",1,true);
 unlinked.Clear();draft.Clear();Refresh();
 draft["Music"]=.75f;draft["Music.aud"]=.5f;
 Call("Level","Music",false,.76f);
 Check(Eq(draft["Music.aud"],.51f),"Linked sends keep prior 25-point separation");
 Call("Level","Music",false,0f);Call("Level","Music",false,.75f);
 Check(Eq(draft["Music.aud"],.5f),"Linked sends recover from follower clipping");
 ((Dictionary<string,float>)Snap("LinkOffsets")).Clear();draft.Clear();
 var gf=sf.GetMethod("GainFor",BindingFlags.NonPublic|BindingFlags.Static);
 var mf=sf.GetMethod("MovieGains",BindingFlags.NonPublic|BindingFlags.Static);
 var ft=asm.GetType("GHelper.FeedPair",true);
 var pair=Activator.CreateInstance(ft,true);
 var push=ft.GetMethod("Push",flags).CreateDelegate<Sink>(pair);
 var set=ft.GetMethod("Set",flags);
 var buses=(Array)ft.GetField("Mix",flags).GetValue(pair);
 var readers=buses.Cast<object>().Select(bus=>bus.GetType().GetMethod("Read",flags).CreateDelegate<Func<float[],int,int,int>>(bus)).ToArray();
 var tone=Enumerable.Range(0,960).Select(i=>i%2==0?.5f:-.5f).ToArray();
 float[] output=new float[960];
 void Plan(bool cinema=false)=>set.Invoke(pair,new[]{cinema?mf.Invoke(null,new object[]{snapshot,.5f}):gf.Invoke(null,new object[]{snapshot,"Music",true})});
 int count=0,errors=0;
 void Render(float expected,bool warm=false){
  push(tone);
  foreach(var read in readers){
   read(output,0,960);if(warm)continue;count++;
   for(int j=0;j<960;j++)if(!Eq(output[j],tone[j]*expected)){errors++;if(errors<4)Console.WriteLine($"expected {expected:F5} actual {output[j]*2:F5}");break;}
  }
 }
 writes=0;
 foreach(int width in new[]{480,560,1180}){
  desk.Size=new Size(width,750);Set("Side",width!=1180);Set("Expanded",width==1180);Refresh();
  var z=Zone("Music personal");var rect=Bounds(z);
  var track=((Dictionary<string,(Rectangle Bounds,Color Color,Rectangle Thumb)>)Get("tracks"))["Music"].Bounds;
  float prev=-1;int non=0,offGrid=0;var points=new HashSet<int>();float largest=0;
  for(int y=track.Bottom;y>=track.Top;y--){
   Slide(z,new Point(rect.Left+2,y));
   float v=draft["Music"];points.Add((int)Math.Round(v*100));
   if(!Eq(v,MathF.Round(v*100)/100))offGrid++;if(v<prev)non++;if(prev>=0)largest=Math.Max(largest,v-prev);prev=v;
   Plan();Render(v,true);Render(v);
  }
  Check(offGrid==0,$"vertical width={width} snapped positions, off-grid={offGrid}");Check(Eq(prev,1)&&non==0,$"vertical width={width} travel={track.Height}px distinct percents={points.Count} max step={largest*100:F3}% monotone");
 }
 for(int pct=0;pct<=100;pct++){
  float v=pct/100f;
  Call("Level","Music",false,v);
  Plan();Render(v,true);Render(v);
  if(pct is 1 or 10 or 25 or 50 or 75 or 100)Console.WriteLine($"gain pct={pct} PCM={output[958]*2:F6} dB={20*Math.Log10(output[958]*2):F3}");
  Plan(true);Render(v*.5f,true);Render(v*.5f);
  push(tone);masks["Music"]=63;Plan();Render(0);masks.Clear();Plan();Render(v,true);Render(v);
 }
 Check(errors==0,$"{count} actual stereo blocks sampled. Mismatches {errors}. Single gain, Cinema half-scale, mute boundary.");
 Check(writes==0,$"virtual fader native writes {writes}");
 var slider=asm.GetType("GHelper.UI.Slider",true);
 foreach(bool vertical in new[]{false,true}){
  using var c=(Control)Activator.CreateInstance(slider);c.Size=vertical?new Size(24,264):new Size(264,24);
  if(vertical)slider.GetProperty("Vertical").SetValue(c,true);
  var value=slider.GetProperty("Value");
  int mismatch=0;value.SetValue(c,0);
  for(int k=1;k<=100;k++){slider.GetMethod("Nudge",flags).Invoke(c,new object[]{1});if((int)value.GetValue(c)!=k)mismatch++;}
  var levels=new HashSet<int>();
  for(int k=0;k<264;k++){
   var evt=new MouseEventArgs(MouseButtons.Left,1,vertical?12:k,vertical?263-k:12,0);
   slider.GetMethod("_calculateValue",flags).Invoke(c,new object[]{evt});
   levels.Add((int)value.GetValue(c));
  }
  Check(mismatch==0&&levels.Count==101,$"compact vertical={vertical} 1% nudges, distinct pointer positions={levels.Count}");
 }
 if(slider.GetProperty("PreserveGrab",flags) is {} preserve){
  using var c=(Control)Activator.CreateInstance(slider);c.Visible=false;c.Size=new Size(264,24);
  var value=slider.GetProperty("Value");preserve.SetValue(c,true);
  int Mouse(string evt,int x,MouseButtons b=MouseButtons.Left){
   slider.GetMethod("OnMouse"+evt,flags).Invoke(c,new object[]{new MouseEventArgs(b,1,x,12,0)});
   return (int)value.GetValue(c);
  }
  value.SetValue(c,50);
  Check(Mouse("Down",140)==50 && Mouse("Move",140)==50 && Mouse("Move",145)==52 && Mouse("Move",140)==50,"PreserveGrab skips jump and returns to anchor");
  Check(Mouse("Move",0)==0 && Mouse("Move",263)==100,"PreserveGrab reaches both limits");
  Mouse("Up",263);
  Check(Mouse("Down",40,MouseButtons.Right)==100 && Mouse("Move",31,MouseButtons.Right)==100,"PreserveGrab ignores secondary clicks");
 }
 if(asm.GetType("GHelper.MixerRouting").GetMethod("ScaleSessions",BindingFlags.Static|BindingFlags.NonPublic) is {} scale){
  var ratios=new Dictionary<string,float>();float[] levels={.25f,.75f,0};string[] ids={"a","b","silent"};
  void Scale(float target)=>scale.Invoke(null,new object[]{levels,ids,ratios,target});
  Scale(.76f);Check(Eq(levels[0],.76f/3)&&Eq(levels[1],.76f)&&levels[2]==0,"ScaleSessions maintains session mix");
  Scale(0);Array.Reverse(ids);Scale(.75f);
  Check(Eq(levels[2],.25f)&&Eq(levels[1],.75f)&&levels[0]==0,"ScaleSessions follows identity through zero and reorder");
  levels[2]=.5f;Scale(2f);
  Check(Eq(levels[2],2f/3)&&Eq(levels[1],1)&&levels[0]==0,"ScaleSessions rebases after app trim and clamps high");
  Scale(-1f);Check(levels.All(v=>v==0),"ScaleSessions clamps negative to zero");
 }
 Environment.ExitCode=fails;
 }}
