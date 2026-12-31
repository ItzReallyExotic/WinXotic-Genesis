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
 Draw();Frame();Draw();
 Console.WriteLine(asm.FullName);
 bool master=deskT.GetMethod("ToggleMicMaster",flags)!=null;
 if(args.Contains("--mic")){
  var rt=asm.GetType("GHelper.CreatorFeeds");
  var router=Activator.CreateInstance(rt,true);
  var players=(Array)rt.GetField("players",flags).GetValue(router);
  var buses=(Array)rt.GetField("mixes",flags).GetValue(router);
  var mic=rt.GetField("microphone",flags).GetValue(router);
  var sends=(Array)mic.GetType().GetField("Mix",flags).GetValue(mic);
  var mixers=buses.Cast<object>().Select(bus=>bus.GetType().GetMethod("Read",flags).CreateDelegate<Func<float[],int,int,int>>(bus)).ToArray();
  rt.GetField("headphones",flags).SetValue(router,true);
  for(int i=0;i<6;i++){
   var sentinel=System.Runtime.CompilerServices.RuntimeHelpers.GetUninitializedObject(players.GetType().GetElementType());
   GC.SuppressFinalize(sentinel);players.SetValue(sentinel,i);
   var bus=buses.GetValue(i);bus.GetType().GetMethod("AddMixerInput",flags).Invoke(bus,new[]{sends.GetValue(i)});
  }
  var submit=rt.GetMethod("Voice",flags).CreateDelegate<Action<float[]>>(router);
  float[] mono=Enumerable.Range(0,480).Select(n=>.4f*MathF.Sin(2*MathF.PI*700*n/48000)).ToArray();
  float[] buffer=new float[960];
  int[] micRows={1,3,2,4,5,0};
  string[] labels={"Audience","VOD 1","VB-CABLE Chat","VOD 2","VOD 3","Personal preview"};
  int blocksChecked=0;
  int[] misses=new int[6];
  void ReadMic(int silent){
   for(int i=0;i<6;i++){
    Array.Fill(buffer,float.NaN);
    mixers[i](buffer,0,960);
    bool off=i==5?(silent&2)!=0:(silent&(1<<micRows[i]))!=0;
    for(int j=0;j<960;j++)if(buffer[j]!=(off?0:mono[j/2]*.5f)){if(misses[i]<6)Console.WriteLine($"At {blocksChecked/6} bus {i} silent {silent} sample {j} actual {buffer[j]} expected {mono[j/2]*.5f}");misses[i]++;break;}
    blocksChecked++;
   }
  }
  void Pump(){submit(mono);foreach(var read in mixers)read(buffer,0,960);}
  snapT.GetProperty("Preview").SetValue(snapshot,true);
  var gain=sf.GetMethod("GainFor",BindingFlags.NonPublic|BindingFlags.Static);
  void RouteMic()=>rt.GetMethod("InvalidateRoutes",flags).Invoke(router,new object[]{null,gain.Invoke(null,new object[]{snapshot,"Mic",false})});
  Set("CommitSafety",(Action)RouteMic);
  RouteMic();Pump();submit(mono);ReadMic(0);
  int[] scopes={63,1,2,4,56};
  for(int mode=0;mode<5;mode++){
   void Toggle(){if(mode==0){Draw();Click(master?"Mute Mic all sends":"Mute mode action Mic");}else Call("ToggleMute","Mic",mode,false);}
   for(int n=0;n<4;n++)submit(mono);
   Toggle();
   for(int n=0;n<4;n++)ReadMic(scopes[mode]);
   for(int n=0;n<24;n++){submit(mono);ReadMic(scopes[mode]);}
   Toggle();ReadMic(63);Pump();submit(mono);ReadMic(0);
   submit(mono);Toggle();submit(mono);Toggle();ReadMic(scopes[mode]);ReadMic(scopes[mode]);
   Pump();submit(mono);ReadMic(0);
  }
  if(master){
   Call("ToggleMute","Mic",3,false);
   Draw();Click("Mute Mic all sends");
   for(int row=0;row<6;row++)Call("ToggleRoute","Mic",row);
   for(int mode=1;mode<5;mode++)Call("ToggleMute","Mic",mode,false);
   submit(mono);ReadMic(63);
   Check(masks["Mic"]==63,"All-send mute cannot be lifted by route or scope edits");
   Draw();Click("Mute Mic all sends");Pump();submit(mono);ReadMic(4);
   Check(masks["Mic"]==4,"Unmute restores prior Chat exclusion");
   Call("ToggleMute","Mic",3,false);
   snapT.GetProperty("MicSends").SetValue(snapshot,0); RouteMic();
   Draw();Click("Mute Mic all sends");Draw();Click("Mute Mic all sends");
   submit(mono);ReadMic(63);
   Check((int)Snap("MicSends")==0,"Primary mute never arms held sends");
   Call("HardwareCommand","mute",0);Call("HardwareCommand","mute",0);
   Check((int)Snap("MicSends")==0,"Controller mute never arms held sends");
   Draw();Click("Mute mode action Mic");
   Check((int)Snap("MicSends")==62,"Explicit Enable arms saved sends");
   var block=asm.GetType("GHelper.MixerMute").GetMethod("BlockFilter",BindingFlags.NonPublic|BindingFlags.Static,null,new[]{typeof(int),typeof(int)},null);
   var relay=rt.GetMethod("RelayMask",BindingFlags.NonPublic|BindingFlags.Static);
   (string name,int expected)[] ports={(null,0),("CABLE Input (VB-Audio Virtual Cable)",4),("WinXotic Audience",2),("Voicemeeter AUX Input",2),("WinXotic VOD 1",8),("Voicemeeter VAIO3 Input",8),("Voicemeeter In 4",16),("WinXotic VOD 2",16),("Voicemeeter In 5",32),("WinXotic VOD 3",32),("WinXotic Chat",62),("Unclassified",62)};
   Check(ports.All(p=>(int)relay.Invoke(null,new object[]{p.name})==p.expected),"Relay destinations in vendor, WinXotic, private and ambiguous configurations");
   int invalid=0;
   foreach(int scope in new[]{0,2,4,8,16,32,62})for(int bits=0;bits<64;bits++)
    if((bool)block.Invoke(null,new object[]{bits,scope})!=(bits==63 || (bits&scope)!=0))invalid++;
   Check(invalid==0,"448 relay and private test mask combinations");
  }
  for(int armed=0;armed<64;armed+=2){
   snapT.GetProperty("MicSends").SetValue(snapshot,armed);
   for(int mute=0;mute<64;mute++){
    masks["Mic"]=mute;RouteMic();Pump();submit(mono);ReadMic((~armed&62)|mute);
   }
  }
  for(int i=0;i<6;i++)Check(misses[i]==0,labels[i]+" actual CreatorFeeds.Voice -> MixerBus "+blocksChecked/6+" blocks, "+misses[i]+" mismatches");
  Console.WriteLine("Rendered "+blocksChecked+" blocks from generated 700 Hz mono input. No endpoint open.");
  Environment.ExitCode=fail;return;
 }

 Check(Level("Mic")>0 && Peak("Mic"),"initial stereo level");
 Click("Mute mode action Mic");
 Check(masks["Mic"]==63&&!Peak("Mic")&&Level("Mic")==0,"immediate clear after mute");
 int before=peakReads;
 foreach(var tab in new[]{"ShowTable","ShowAssignments","ShowTable"}){
  Call(tab); Draw();Frame();Draw();
  Check(!Peak("Mic")&&Level("Mic")==0&&peakReads==before,"mute holds "+tab);
 }
 desk.Visible=false;desk.Visible=true;Frame();Draw();
 Check(!Peak("Mic")&&Level("Mic")==0&&peakReads==before,"mute holds hidden to visible");
 Click("Mute mode action Mic");Frame();Draw();
 Check(Peak("Mic")&&Level("Mic")>0&&peakReads>before,"unmute resumes");
 hardware=true;Frame();Draw();
 Check(Level("Mic")==0&&!Peak("Mic"),"physical mute");
 hardware=false;Frame();Draw();
 Click(master?"Mute Mic all sends":"Mute Mic personal");Frame();Draw();
 Check(!listen&&masks["Mic"]==(master?63:1)&&Level("Mic")==0,"primary mic icon mutes as designed without enabling monitoring");
 if(master){Click("Mute Mic all sends");Frame();Draw();}
 listen=false;masks["Mic"]=0;
 outputs=false;Set("nextFallback",0L);Frame();Draw();before=rawReads;
 Check(Level("Mic")>0 && rawReads>0,"fallback signal");
 Call("ToggleMute","Mic",0,false); Set("nextFallback",0L); Frame();Draw();
 Check(Level("Mic")==0&&!Peak("Mic")&&rawReads==before,"raw fallback mute");
 Call("ToggleMute","Mic",0,false);Frame();Draw();
 Check(Level("Mic")>0&&rawReads>before,"fallback unmute");
 outputs=true;sys=true;
 desk.Size=new Size(1180,760);Set("Expanded",true);
 Set("Side",false); Call("Redraw");Draw();Frame();Draw();
 foreach(var k in list){
  if(!((IDictionary)Get("tracks")).Contains(k)){Call("HardwareCommand","page",1);Draw();Frame();Draw();}
  Call("ToggleMute",k,0,false);Draw();Frame();Draw();
  Check(Level(k)==0&&!Peak(k),"wide mute "+k);
  Call("ToggleMute",k,0,false);Draw();Frame();Draw();
  Check(Level(k)>0,"wide unmute "+k);
 }
 hardware=true;Frame();Draw();
  Check(Level("System")>0&&Peak("System"),"muting individual sessions preserves the independent system tap");
 before=systemReads;Call("ToggleMute","System",0,false);Draw();Frame();Draw();
 Check(Level("System")==0&&!Peak("System")&&systemReads==before,"system source mute stops system tap meter reads");
 hardware=false;
 Call("HardwareCommand","page",-1);Draw();Frame();Draw();
 listen=true;
 Call("ToggleMute","Mic",1,false);Frame();Draw();
 Check(!listen&&Level("Mic")==0&&!Peak("Mic"),"personal mute stops mic monitoring");
 Call("ToggleMute","Mic",1,false);Frame();Draw();
 Check(!listen&&Level("Mic")>0,"unmute does not silently start monitoring");
 foreach(var bit in new[]{2,3,4}){
  Call("ToggleMute","Mic",bit,false);Frame();Draw();
  Check(Level("Mic")>0,"independent personal meter maintained for scope "+bit);
  Call("ToggleMute","Mic",bit,false);
 }
 var gainFor=sf.GetMethod("GainFor",BindingFlags.NonPublic|BindingFlags.Static);
 int seen=0,errors=0;
 foreach(var k in list)foreach(bool preview in new[]{true,false})for(int mask=0;mask<64;mask++){
  masks[k]=mask;snapT.GetProperty("Preview").SetValue(snapshot,preview);
  var result=gainFor.Invoke(null,new object[]{snapshot,k,k!="Mic"});
  string[] names={"Personal","Live","Chat","Vod","Vod2","Vod3"};
  for(int i=0;i<6;i++){
   float expected=(mask&(1<<i))==0?.5f:0;
   if(i==0)expected=preview?((mask&2)==0?.5f:0):k=="Mic"?0:expected;
   float actual=(float)result.GetType().GetProperty(names[i]).GetValue(result);
   seen++;
   if(actual!=expected)errors++;
  }
 }
 Check(errors==0,"GainFor sends across personal and audience preview, nine channels, 64 masks, "+seen+" checks");
 var ft=asm.GetType("GHelper.FeedPair",true);
 var pair=Activator.CreateInstance(ft,true);
 var renderer=(Array)ft.GetField("Mix",flags).GetValue(pair);
 var push=ft.GetMethod("Push",flags).CreateDelegate<Sink>(pair);
 var set=ft.GetMethod("Set",flags);
 float[] tone=new float[960],output=new float[960];
 for(int i=0;i<tone.Length;i++)tone[i]=i%2==0?.5f:-.5f;
 var readers=renderer.Cast<object>().Select(bus=>bus.GetType().GetMethod("Read",flags).CreateDelegate<Func<float[],int,int,int>>(bus)).ToArray();
 int[] rows={1,3,2,4,5,0};
 int blocks=0,mismatch=0;
 foreach(var key in list)foreach(bool preview in new[]{false,true}){
  snapT.GetProperty("Preview").SetValue(snapshot,preview);
  void Apply(int mask){
   masks[key]=mask;
   var plan=gainFor.Invoke(null,new object[]{snapshot,key,key!="Mic"});
   set.Invoke(pair,new[]{plan});
  }
  void Render(int mask,bool verify){
   for(int i=0;i<6;i++){
    readers[i](output,0,output.Length);
    if(!verify)continue;
    int row=rows[i];bool quiet=row==0&&preview?(mask&2)!=0:(mask&(1<<row))!=0 || (row==0&&key=="Mic");
    blocks++;
    for(int j=0;j<output.Length;j++)if(output[j]!=(quiet?0:tone[j]*.5f)){mismatch++;break;}
   }
  }
  for(int mask=0;mask<64;mask++){
   Apply(0);push(tone);Render(0,false);push(tone);Render(0,true);
   push(tone);Apply(mask);Render(mask,true);
   push(tone);Render(mask,true);
   Apply(63);push(tone);Render(63,true);
   Apply(0);Render(63,true);
  }
 }
 Check(mismatch==0,"Rendered "+blocks+" synthetic output blocks via GainFor and FeedPair, "+mismatch+" mismatches");
 if(asm.GetType("GHelper.CinemaAudio") is {} ct){
 var movie=Activator.CreateInstance(chanT,flags,null,new object[]{"cinema","WinXotic Cinema",(Func<float>)(()=>.6f),(Action<float>)(_=>throw new Exception()),(Func<bool>)(()=>false),(Action<bool>)(_=>throw new Exception()),(Func<float>)(()=>.5f),null,true,null},null);
 inputs.Add(movie);
 masks.Clear();routes.Clear();sys=false;hardware=false;
 snapT.GetProperty("Preview").SetValue(snapshot,false);
 bool HasZone(string name)=>((IEnumerable)Get("zones")).Cast<object>().Any(z=>(string)z.GetType().GetProperty("Name").GetValue(z)==name);
 desk.Size=new Size(560,720);Set("Side",true);Set("Expanded",false);
 Call("ShowTable");Draw();Frame();Draw();
 Check(HasZone("app cinema")&&HasZone("Channel Music")&&Level("Music")>0,"Cinema active strip and application chip");
 Call("ShowAssignments");Draw();Frame();Draw();Check(HasZone("Assign cinema"),"Cinema visible in assignments");
 Click("Mute mode action Music");Frame();Draw();
 Check(Level("Music")==0&&Level("Chat")>0&&Level("System")>0,"Music mute preserves Chat and System");
 Click("Mute mode action Music");Frame();Draw();
 Call("ToggleMute","System",0,false);Frame();Draw();
 Check(Level("Music")>0&&Level("System")==0,"System mute preserves Cinema");
 masks.Clear();
 var rt=asm.GetType("GHelper.CreatorFeeds");
 var router=Activator.CreateInstance(rt,true);
 var players=(Array)rt.GetField("players",flags).GetValue(router);
 for(int i=0;i<6;i++){
   var sentinel=System.Runtime.CompilerServices.RuntimeHelpers.GetUninitializedObject(players.GetType().GetElementType());
   GC.SuppressFinalize(sentinel);players.SetValue(sentinel,i);
 }
 var buses=(Array)rt.GetField("mixes",flags).GetValue(router);
 var mixers=buses.Cast<object>().Select(bus=>bus.GetType().GetMethod("Read",flags).CreateDelegate<Func<float[],int,int,int>>(bus)).ToArray();
 var gains=sf.GetMethod("MovieGains",BindingFlags.NonPublic|BindingFlags.Static);
 var systemPcm=File.ReadAllBytes("system.wav");
 float[] sysTone=new float[4800];
 for(int i=0;i<2400;i++)sysTone[2*i]=sysTone[2*i+1]=BitConverter.ToInt16(systemPcm,44+2*i)/32768f;
 double Hz(float[] a,int hz){
   double x=0,y=0;
   for(int i=0;i<a.Length/2;i++){double angle=i*2*Math.PI*hz/48000;x+=Math.Sin(angle)*a[i*2];y+=Math.Cos(angle)*a[i*2];}
   return Math.Round(4*Math.Sqrt(x*x+y*y)/a.Length,5);
 }
 var testPair=Activator.CreateInstance(ft,true);
 var systemPush=ft.GetMethod("Push",flags).CreateDelegate<Sink>(testPair);
 var systemBus=((Array)ft.GetField("Mix",flags).GetValue(testPair)).GetValue(5);
 var systemRead=systemBus.GetType().GetMethod("Read",flags).CreateDelegate<Func<float[],int,int,int>>(systemBus);
 set.Invoke(testPair,new[]{gainFor.Invoke(null,new object[]{snapshot,"System",true})});
 float[] sysResult=new float[4800];systemPush(sysTone);systemRead(sysResult,0,sysResult.Length);
 Check(Hz(sysResult,1000)>.04&&Hz(sysResult,440)<.005,"Independent System tone 1000 Hz");
 using var audio=(IDisposable)Activator.CreateInstance(ct,flags,null,new object[]{Path.GetFullPath("cinema.mp4")},null);
 var update=ct.GetMethod("Update",flags);
 var portType=asm.GetType("GHelper.CinemaPort",true);
 var pick=portType.GetMethod("Unique",BindingFlags.NonPublic|BindingFlags.Static);
 var indexFor=portType.GetMethod("Index",BindingFlags.NonPublic|BindingFlags.Static);
 var select=ct.GetMethod("Assign",flags);
 int activePort=-1;
 int closed=0;
 var sendType=asm.GetType("GHelper.MixerSend");
 var p0=Expression.Parameter(typeof(int));var p1=Expression.Parameter(sendType);
 Func<int,IDisposable> create=i=>{activePort=i;return new Dummy(()=>{closed++;activePort=-1;});};
 var factory=Expression.Lambda(typeof(Func<,,>).MakeGenericType(typeof(int),sendType,typeof(IDisposable)),Expression.Invoke(Expression.Constant(create),p0),p0,p1).Compile();
 var fakePort=ct.GetField("portSend",flags).GetValue(audio);
 var virtualRead=sendType.GetMethod("Read",flags).CreateDelegate<Func<float[],int,int,int>>(fakePort);
 string adapter="VB-Audio Voicemeeter VAIO";
 foreach(var portNum in Enumerable.Range(0,4)){
    string alias=new[]{"WinXotic System Sounds","WinXotic Game","WinXotic Chat","WinXotic Apps - Browser + Music"}[portNum];
    var devices=new[]{("wrong","Fake",alias),("correct",adapter,alias+" ("+adapter+")")};
    string Pick((string,string,string)[] items)=>(string)pick.Invoke(null,new object[]{portNum,items});
    Check(Pick(devices)=="correct"&&Pick(devices.Concat(devices).ToArray())==null&&Pick(devices.Take(1).ToArray())==null,"Select exact "+alias+" without ambiguity");
 }
 string sourceGroup="Music";bool systemTap=false;
 void Sync(double pos,bool running=true,bool seek=false,float volume=1){
  select.Invoke(audio,new object[]{sourceGroup,factory});
  var gain=gains.Invoke(null,new object[]{snapshot,volume});
  update.Invoke(audio,new object[]{router,(Func<string>)(()=>throw new Exception("No endpoint permitted")),gain,TimeSpan.FromSeconds(pos),running,seek,(masks.GetValueOrDefault(sourceGroup)&1)!=0?0f:volume*.5f,systemTap});
 }
 float[] segment=new float[4800];
 double ReadBus(int index){
   mixers[index](segment,0,segment.Length);
   Console.WriteLine($"Bus {index} 440={Hz(segment,440)} 1000={Hz(segment,1000)}");
   return Hz(segment,440);
 }
 Sync(0);
 for(int n=0;n<100&& (float)ct.GetMethod("Peak",flags).Invoke(audio,null)==0;n++){Thread.Sleep(20);Sync(0);}
 Thread.Sleep(50);
 Check(!(bool)ct.GetProperty("Failed",flags).GetValue(audio),"Media Foundation decoder opened generated MP4");
 virtualRead(segment,0,segment.Length);
 Check(Hz(segment,440)>.01 && activePort==3,"Default Music receives actual movie PCM");
 Check(ReadBus(5)>.03&&Hz(segment,1000)<.006,"Cinema tone 440 Hz with no System contribution");
 Check(ReadBus(0)==0&&ReadBus(1)==0&&ReadBus(2)==0,"No private movie routed by default");
 Sync(.18,false);virtualRead(segment,0,segment.Length);Check(ReadBus(5)==0,"Pause flushes playback");
 Sync(.81,true,true);Thread.Sleep(90);virtualRead(segment,0,segment.Length);
 Check(ReadBus(5)<.001,"Seek to silent section");
 Sync(1.2,true,true);Thread.Sleep(90);virtualRead(segment,0,segment.Length);
 Check(ReadBus(5)>.03,"Seek to active section");
 Sync(0,true,true);Thread.Sleep(90);virtualRead(segment,0,segment.Length);
 Check(ReadBus(5)>.03,"Restart video");
 masks["Music"]=63; Sync(.1);Check(ReadBus(5)==0,"Immediate Cinema mute");
 masks["Music"]=0;routes["Music.1"]=true;routes["Music.3"]=true;Sync(.22,true,true);Thread.Sleep(90);virtualRead(segment,0,segment.Length);
 Check(ReadBus(5)>.03&&ReadBus(0)>.012&&ReadBus(1)>.012&&ReadBus(2)==0,"Cinema independent audience and VOD");
 foreach(var group in new[]{"System","Chat","Game","Browser","Music","Alerts","Aux","custom_1","Solo"}){

    Call("Assign","cinema",group);
    sourceGroup=group;systemTap=group=="System";
    int expected=group switch{"System"=>0,"Chat"=>2,"Game"=>1,"Solo"=>-1,_=>3};
    Sync(.15,true,true);Thread.Sleep(90);
    virtualRead(segment,0,segment.Length);double toneHz=Hz(segment,440);
    Check(groups.GetValueOrDefault("cinema")==group&&activePort==expected && (expected<0?toneHz==0:toneHz>.01),"Assignment and exact PCM port "+group);
    Check(systemTap?ReadBus(5)==0:ReadBus(5)>.01,"Single listener "+group);
    if(group=="Solo")continue;
    masks[group]=63;Sync(.25);virtualRead(segment,0,segment.Length);
    Check(segment.All(v=>v==0)&&ReadBus(5)==0,"Muted virtual and personal "+group);
    masks[group]=0;
 }
 Check(closed==9,"Released all previous virtual ports");
 bool liveSwitch=true;
 foreach(var group in new[]{"Music","System","Browser","Game","Alerts","Chat","custom_1","Aux","Solo"}){
   Call("Assign","cinema",group);sourceGroup=group;systemTap=group=="System";
   Sync(.2);Thread.Sleep(68);virtualRead(segment,0,segment.Length);
   liveSwitch&=group=="Solo"?segment.All(x=>x==0):Hz(segment,440)>.01;
   foreach(var reader in mixers)reader(segment,0,segment.Length);
 }
 Check(liveSwitch&&closed==17,"Continuous reassignment with active reader and no pause");
 Sync(.3,false);audio.Dispose();Check(ReadBus(5)==0,"Close leaves no stale audio");
 }
 Console.WriteLine("Failures "+fail);
 Environment.ExitCode=fail;
 }
}



class Dummy(Action close):IDisposable {public void Dispose()=>close();}
