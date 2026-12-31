using System.Reflection;
using System.Collections;
using System.Linq.Expressions;
using System.Runtime.Loader;

class Probe{ delegate void Sink(ReadOnlySpan<float> samples);
 [System.Runtime.InteropServices.DllImport("user32.dll")]
 static extern int GetGuiResources(IntPtr process,int kind);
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
 Add("cinema",.5f,true);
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


 void Refresh(){Set("nextCheck",long.MaxValue);Call("Sample",true);Draw();}
 Console.WriteLine($"File {Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(File.ReadAllBytes(path)))}");

 var gf=sf.GetMethod("GainFor",BindingFlags.NonPublic|BindingFlags.Static);
 var mf=sf.GetMethod("MovieGains",BindingFlags.NonPublic|BindingFlags.Static);
 var shared=sf.GetMethod("SharedSystemGain",BindingFlags.NonPublic|BindingFlags.Static);
 var system=Activator.CreateInstance(sf.GetNestedType("SystemSessions",BindingFlags.NonPublic),true);
 var preview=snapT.GetProperty("Preview");
 snapT.GetProperty("MicSends").SetValue(snapshot,62);
 draft["Audience"]=.5f;
 var keys=new[]{"Mic","System","Chat","Browser","Music","Game","Aux","Alerts","custom_1"};
 foreach(string key in keys){
  draft[key]=.25f;draft[key+".aud"]=.875f;
  for(int row=0;row<6;row++)routes[key+"."+row]=true;
 }
 float G(object g,string field)=>(float)g.GetType().GetProperty(field).GetValue(g);
 object Gain(string key,bool own=true)=>gf.Invoke(null,new object[]{snapshot,key,own});
 object Cinema()=>mf.Invoke(null,new object[]{snapshot,.5f});
 string[] fields={"Live","Chat","Vod","Vod2","Vod3"};
 int comparisons=0;
 foreach(string key in keys){
  int errors=0;
  for(int mute=0;mute<64;mute++)foreach(bool personal in new[]{false,true})foreach(bool audience in new[]{false,true}){
   masks[key]=mute;
   routes[key+".0"]=personal;
   routes[key+".1"]=audience;
   groups["cinema"]=key;
   float outgoing=audience&&(mute&2)==0?.875f*.5f:0;
   float local=personal&&(mute&1)==0&&key!="Mic"?.25f:0;
   object before=null;
   foreach(bool selected in new[]{false,true}){
    preview.SetValue(snapshot,selected);
    var signal=Gain(key,key!="Mic");
    float expected=selected?outgoing:local;
    void Compare(bool ok){comparisons++;if(!ok)errors++;}
    Compare(Eq(G(signal,"Personal"),expected));
    Compare(Eq(G(signal,"Live"),outgoing));
    if(key!="Mic"){
     Compare(G(Gain(key,false),"Personal")==0);
     var movie=Cinema();
     Compare(Eq(G(movie,"Personal"),expected*.5f));
     foreach(string field in fields)Compare(Eq(G(movie,field),G(signal,field)*.5f));
    }
    if(key=="System")Compare(Eq(G(shared.Invoke(null,new[]{snapshot,system}),"Personal"),expected));
    if(selected)foreach(string field in fields)Compare(Eq(G(signal,field),G(before,field)));
    else before=signal;
   }
  }
  Check(errors==0,$"{key} preview, independent masks, direct guard and broadcast invariance ({errors} mismatches)");
  masks.Clear();
 }
 Console.WriteLine($"Checked {comparisons} selected gain paths");
 groups["cinema"]="Solo";
 preview.SetValue(snapshot,true);
 Check(G(Cinema(),"Personal")==0,"Solo Cinema excluded from Audience");
 preview.SetValue(snapshot,false);
 Check(G(Cinema(),"Personal")==.5f,"Solo Cinema audible on Personal only");
 groups["cinema"]="Music";
 var rt=asm.GetType("GHelper.CreatorFeeds",true);
 var router=Activator.CreateInstance(rt,true);
 var players=(Array)rt.GetField("players",flags).GetValue(router);
 for(int i=0;i<6;i++){
  var sentinel=System.Runtime.CompilerServices.RuntimeHelpers.GetUninitializedObject(players.GetType().GetElementType());
  GC.SuppressFinalize(sentinel);players.SetValue(sentinel,i);
 }
 var buses=(Array)rt.GetField("mixes",flags).GetValue(router);
 var read=buses.Cast<object>().Select(bus=>bus.GetType().GetMethod("Read",flags).CreateDelegate<Func<float[],int,int,int>>(bus)).ToArray();
 Func<float[],int,int,int> Wrapper(string name,object source){
  var t=rt.GetNestedType(name,BindingFlags.NonPublic);
  var wrap=Activator.CreateInstance(t,flags,null,new object[]{router,source},null);
  return t.GetMethod("Read",flags).CreateDelegate<Func<float[],int,int,int>>(wrap);
 }
 read[5]=Wrapper("ListenerSource",players.GetValue(5));
 read[0]=Wrapper("GuardedOutput",buses.GetValue(0));
 var ft=asm.GetType("GHelper.FeedPair",true);
 var pair=Activator.CreateInstance(ft,true);
 var push=ft.GetMethod("Push",flags).CreateDelegate<Sink>(pair);
 void ApplyCinema()=>ft.GetMethod("Set",flags).Invoke(pair,new[]{Cinema()});
 rt.GetMethod("AddCinema",flags).Invoke(router,new[]{pair});
 ApplyCinema();
 // Deliberately skip the form constructor, live signal, and native discovery.
 var fake=System.Runtime.CompilerServices.RuntimeHelpers.GetUninitializedObject(sf);
 GC.SuppressFinalize(fake);
 void Field(string name,object value)=>sf.GetField(name,flags).SetValue(fake,value);
 Field("changingFeeds",true);Field("feeds",router);Field("refreshCinema",(Action)ApplyCinema);
 var apply=sf.GetMethod("ApplyMonitorChoice",flags);
 Set("SelectListen",(Func<bool,bool>)(next=>{apply.Invoke(fake,new[]{snapshot,(object)next});return next==(bool)Snap("Preview");}));
 Refresh();
 void Switch(bool audience){
  var z=Zone(audience?"Listen Audience":"Listen Personal");
  ((Action)z.GetType().GetProperty("Click").GetValue(z))();
  if(audience!=(bool)Snap("Preview"))throw new Exception("Wrong UI selection");
 }
 float[] pcm=Enumerable.Range(0,960).Select(i=>i%2==0?.25f:-.25f).ToArray();
 float[] buf=new float[960];
 void Warm(){push(pcm);foreach(var r in read)r(buf,0,buf.Length);}
 bool Verify(int i,float gain){
  read[i](buf,0,buf.Length);
  return buf.Select((sample,k)=>Eq(sample,pcm[k]*gain)).All(ok=>ok);
 }
 int repeats=0,stale=0,outgoingErrors=0,listenerErrors=0;
 foreach(bool audience in new[]{true,false,true,false}){
  Warm();push(pcm);
  Switch(audience);
  if(!Verify(5,0))stale++;
  for(int i=0;i<5;i++)if(!Verify(i,i==0?.21875f:.4375f))outgoingErrors++;
  Warm();push(pcm);
  if(!Verify(5,audience?.21875f:.125f))listenerErrors++;
  for(int i=0;i<5;i++)if(!Verify(i,i==0?.21875f:.4375f))outgoingErrors++;
  push(pcm);Switch(audience);
  if(!Verify(5,audience?.21875f:.125f))repeats++;
  for(int i=0;i<5;i++)if(!Verify(i,i==0?.21875f:.4375f))outgoingErrors++;
 }
 Check(stale==0,$"Cinema switch drops queued old listener only ({stale} stale)");
 Check(outgoingErrors==0,$"60 outgoing Cinema blocks undisturbed by switches ({outgoingErrors} errors)");
 Check(listenerErrors==0,"Personal and Audience amplitudes never sum");
 Check(repeats==0,"Repeated selected button keeps the current queue");
 Check(writes==0,"Switch leaves app and endpoint volumes untouched");
 Check(!System.Text.Json.JsonSerializer.Serialize(snapshot).Contains("Preview"),"Preview selection is ephemeral");
 if(rt.GetMethod("MixPeak",flags) is {} peakMethod){
  float Peak(bool audience)=>(float)peakMethod.Invoke(router,new object[]{audience});
  Warm();push(pcm);Verify(5,.125f);Verify(0,.21875f);
  Check(Eq(Peak(false),.03125f)&&Eq(Peak(true),.0546875f),"Listener and outgoing peak reflect actual block with different gain");
  Switch(true);
  Check(Peak(false)==0&&Eq(Peak(true),.0546875f),"Switch clears listener peak and preserves Audience output");
  Warm();Warm();
  Check(Eq(Peak(false),.0546875f)&&Eq(Peak(true),.0546875f),"Audience and selected listener peaks match");
  var inverse=Activator.CreateInstance(ft,true);
  var mirror=(Array)ft.GetField("Mix",flags).GetValue(inverse);
  var send=ft.GetMethod("Push",flags).CreateDelegate<Sink>(inverse);
  ft.GetMethod("Set",flags).Invoke(inverse,new[]{Cinema()});
  foreach(int i in new[]{0,5})buses.GetValue(i).GetType().GetMethod("AddMixerInput",flags).Invoke(buses.GetValue(i),new[]{mirror.GetValue(i)});
  var opposite=pcm.Select(v=>-v).ToArray();
  for(int i=0;i<3;i++){send(opposite);Warm();}
  Check(Eq(Peak(false),0)&&Eq(Peak(true),0),"Opposite sources cancel at the actual monitored sum");
  foreach(int i in new[]{0,5})buses.GetValue(i).GetType().GetMethod("RemoveMixerInput",flags).Invoke(buses.GetValue(i),new[]{mirror.GetValue(i)});
  Warm();Thread.Sleep(145);
  Check(Peak(false)==0&&Peak(true)==0,"Meter clears after the render queue stops");
  Switch(false);
 }
 if(deskT.GetField("MixPeak",flags)!=null){
  Set("MixPeak",(Func<bool,float>)(aud=>aud?.8f:.02f));
  Set("AudienceGain",(Func<int,float>)(pid=>pid==-2?.21875f:0));
  Set("Meter",(Func<int,(float,float,float,float)>)(pid=>pid==-2?(.8f,.8f,.6f,.6f):default));
  values["cinema"]=.5f;
  foreach(bool chosen in new[]{true,false}){
   Switch(chosen);Draw();Call("Frame");Draw();
   var button=Zone(chosen?"Listen Audience":"Listen Personal");
   var rect=(Rectangle)button.GetType().GetProperty("R").GetValue(button);
   var rail=(Rectangle)Get("selectedMeter");
   var pixels=(int)Get("selectedPixels");
   Check(rect.Contains(rail)&&rail.Width>0&&pixels>0&&(chosen?pixels>.8*rail.Width:pixels<.6*rail.Width),$"Active meter follows selected button audience={chosen}");
  }
  var stereo=(Dictionary<string,(float L,float R,float A,float B)>)Get("stereo");
  foreach(int bits in new[]{0,1,2,63}){
   masks["Music"]=bits;Call("Frame");Draw();
   float a=stereo.GetValueOrDefault("Music").L,b=stereo.GetValueOrDefault("Music.aud").L;
   Check(Eq(a,(bits&1)!=0?0:.1f)&&Eq(b,(bits&2)!=0?0:.175f),$"Cinema strip Personal={a:F3} Audience={b:F3} mask={bits}");
  }
  masks.Clear();
 }
 rt.GetMethod("RemoveCinema",flags).Invoke(router,new[]{pair});
 var microphone=rt.GetField("microphone",flags).GetValue(router);
 var micSends=(Array)ft.GetField("Mix",flags).GetValue(microphone);
 var bus5=buses.GetValue(5);
 bus5.GetType().GetMethod("AddMixerInput",flags).Invoke(bus5,new[]{micSends.GetValue(5)});
 var voice=rt.GetMethod("Voice",flags).CreateDelegate<Action<float[]>>(router);
 var mono=Enumerable.Repeat(.25f,480).ToArray();
 foreach(bool phones in new[]{false,true}){
  rt.GetField("headphones",flags).SetValue(router,phones);
  foreach(bool audience in new[]{true,false}){
   Switch(audience);
   for(int n=0;n<2;n++){voice(mono);read[5](buf,0,960);}
   Check(buf.All(v=>Eq(v,phones&&audience?.109375f:0)),$"Mic preview isolation headphones={phones}, audience={audience}");
  }
 }
 bus5.GetType().GetMethod("RemoveMixerInput",flags).Invoke(bus5,new[]{micSends.GetValue(5)});
 rt.GetField("headphones",flags).SetValue(router,false);
 rt.GetField("speakers",flags).SetValue(router,true);
 var bus0=buses.GetValue(0);
 bus0.GetType().GetMethod("AddMixerInput",flags).Invoke(bus0,new[]{micSends.GetValue(0)});
 var permit=rt.GetMethod("AllowSpeakerMic",flags).CreateDelegate<Action<bool>>(router);
 Switch(true);
 foreach(bool allow in new[]{false,true,true,false,true}){
  permit(allow);
  for(int i=0;i<12;i++){voice(mono);read[0](buf,0,960);read[5](buf,0,960);}
  Check(buf.All(v=>Eq(v,allow?.109375f:0)),"Speaker choice "+allow+" matches listener without doubles");
  voice(mono);read[0](buf,0,960);
  Check(buf.All(v=>Eq(v,.109375f)),"Outgoing mic unchanged by speaker choice "+allow);
 }
 Switch(false);permit(true);voice(mono);read[5](buf,0,960);
 Check(buf.All(v=>v==0),"Personal rejects speaker mic");
 // Earlier listener-only assertions deliberately did not drain bus zero.
 for(int i=0;i<20;i++){read[0](buf,0,960);read[5](buf,0,960);}
 Field("speakerRequested",true);
 var elapsedUs=new List<double>();
 var silence=new float[480];
 int missed=0,duplicates=0,dropouts=0;
 for(int cycle=0;cycle<250;cycle++){
  foreach(bool audience in new[]{true,false}){
   for(int n=0;n<5;n++){voice(silence);read[0](buf,0,960);read[5](buf,0,960);}
   long start=System.Diagnostics.Stopwatch.GetTimestamp();
   Switch(audience);
   elapsedUs.Add(System.Diagnostics.Stopwatch.GetElapsedTime(start).TotalMicroseconds);
   voice(mono);
   read[0](buf,0,960);if(!buf.All(v=>Eq(v,.109375f)))dropouts++;
   read[5](buf,0,960);
   if(audience && !buf.All(v=>Eq(v,.109375f)))missed++;
   if(!audience && buf.Any(v=>v!=0))duplicates++;
  }
 }
 elapsedUs.Sort();
 Check(missed==0 && duplicates==0 && dropouts==0,$"500 switches after silence: missed first 10 ms blocks={missed}, stale={duplicates}, outgoing errors={dropouts}, UI handler median={elapsedUs[250]:F1}us p95={elapsedUs[474]:F1}us max={elapsedUs.Last():F1}us");
 Field("speakerRequested",false);
 bus0.GetType().GetMethod("RemoveMixerInput",flags).Invoke(bus0,new[]{micSends.GetValue(0)});
 var profile=asm.GetType("GHelper.MixerProfileStore",true);
 var root=Directory.CreateTempSubdirectory("wx-audio-test-");
 try{
  object Store()=>Activator.CreateInstance(profile,flags,null,new object[]{root.FullName},null);
  string Choice()=>(string)profile.GetMethod("Read",flags).Invoke(Store(),new object[]{"wx_speaker_mic",""});
  Check(Choice()=="","No default permission");
  foreach(string value in new[]{"1","0"}){
   profile.GetMethod("Write",flags).Invoke(Store(),new object[]{"wx_speaker_mic",value,null});
   Check(Choice()==value,"New store remembers "+value);
  }
  File.WriteAllText(Path.Combine(root.FullName,"wx_speaker_mic.json"),"bad");
  Check(Choice()=="","Damaged choice cannot restore revoked consent");
 }finally{root.Delete(true);}
 rt.GetMethod("AddCinema",flags).Invoke(router,new[]{pair});
 for(int index=1;index<5;index++)read[index]=Wrapper("GuardedOutput",buses.GetValue(index));
 Switch(true);Warm();Warm();push(pcm);
 Check(Verify(5,.21875f)&&Verify(0,.21875f),"Cinema listener and audience audible before simulated output conflict");
 push(pcm);
 rt.GetMethod("HoldOutputs",flags).Invoke(router,null);
 bool Held(){
  bool silent=true;
  for(int i=0;i<5;i++)silent&=Verify(i,0);
  return silent;
 }
 Check(Verify(5,0)&&Held(),"Conflict immediately silences queued audience preview and five renderers");
 var mixPeak=rt.GetMethod("MixPeak",flags);
 Check((float)mixPeak.Invoke(router,new object[]{false})==0&&(float)mixPeak.Invoke(router,new object[]{true})==0,"Conflict clears audience and monitor peaks");
 Switch(false);Warm();push(pcm);
 Check(Verify(5,.125f)&&Held(),"Personal remains independent while outbound senders are held");
 Switch(true);Warm();push(pcm);
 Check(Verify(5,0)&&Held(),"Switching back cannot bypass the conflict hold");
 Switch(false);
 rt.GetMethod("RemoveCinema",flags).Invoke(router,new[]{pair});
 if(args.Contains("--stress")){
  using var process=System.Diagnostics.Process.GetCurrentProcess();
  (long Heap,long Private,int Handles,int Gdi,int User) Sample(){
   GC.Collect();GC.WaitForPendingFinalizers();GC.Collect();process.Refresh();
   return (GC.GetTotalMemory(false),process.PrivateMemorySize64,process.HandleCount,GetGuiResources(process.Handle,0),GetGuiResources(process.Handle,1));
  }
  // Fresh hidden controls get the same mocked delegates, never a native device.
  void OpenClose(){
   using var slot=(Control)Activator.CreateInstance(deskT,true);
   foreach(var field in new[]{"Inputs","Snapshot","Alias","CommitSafety","Commit","OutputOn","SystemOn","FilterActive","Monitoring","ToggleMonitor","BusReady","ChatAvailable","OutputStatus","Paused","Meter","Side","SelectListen","AudienceGain","MixPeak"}){
    if(deskT.GetField(field,flags) is {} prop)prop.SetValue(slot,prop.GetValue(desk));
   }
   slot.Size=desk.Size;slot.CreateControl();
   deskT.GetField("nextCheck",flags).SetValue(slot,long.MaxValue);
   deskT.GetMethod("Sample",flags).Invoke(slot,new object[]{true});
   deskT.GetMethod("OnPaint",flags).Invoke(slot,new object[]{new PaintEventArgs(g,slot.ClientRectangle)});
   deskT.GetMethod("Frame",flags).Invoke(slot,null);
  }
  void Batch(int toggles,int panels){
   for(int n=0;n<toggles;n++){Switch((n&1)==0);Call("Frame");}
   for(int n=0;n<panels;n++)OpenClose();
  }
  Batch(100,10);
  var start=Sample();
  Batch(500,20);
  var mid=Sample();
  Batch(500,20);
  var end=Sample();
  Console.WriteLine($"Heap bytes/private bytes/handles/GDI/USER warm={start} mid={mid} end={end}");
  Check(end.Heap-start.Heap<2*1024*1024 && end.Private-mid.Private<16*1024*1024 && end.Handles-start.Handles<=8 && end.Gdi-start.Gdi<=4 && end.User-start.User<=4,"1000 monitor toggles and 40 hidden desk creation/disposal cycles bounded after warmup");
 }
 Environment.ExitCode=fails;
 }}
