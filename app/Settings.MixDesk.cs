using System.Drawing.Drawing2D;
using GHelper.UI;

namespace GHelper;

public partial class SettingsForm
{
    private sealed partial class MixDesk : Button, IDirectionalControl
    {
        private static readonly string[] Sources=["Mic","Chat","Music","System","Browser","Game","Alerts","Aux"];
        private static readonly string[] Outputs=["Personal Mix","Audience Mix","Voice Chat Mic","VOD Track 1","VOD Track 2","VOD Track 3"];
        private static readonly Color[] Highlights=[C(0x2affbc),C(0x21f6ff),C(0xe052ff),C(0x52ff72),C(0xffef39),C(0x779bff),C(0xff976e),C(0xff78cf)];
        private static Color C(int rgb)=>Color.FromArgb(255,Color.FromArgb(rgb));
        private static readonly Color Ink=C(0xf4f3f8), Dim=C(0xa6c1e4), Aqua=C(0x54ecff), Red=C(0xff637d), Face=C(0x0b1736), Edge=C(0x284774);
        internal required List<MixChannel> Inputs;
        internal required Func<MixSnapshot> Snapshot;
        internal required Func<MixChannel,string> Alias;
        internal required Action Commit;
        internal Action CommitSafety=null!;
        private EventWaitHandle? muteAck;
        private string muteStatus="";
        private bool midiOverflow;
        internal void AwaitMute(EventWaitHandle? ack,string status="")
        {
            muteAck?.Dispose();muteAck=ack;
            muteStatus=status;Redraw();
        }
        internal required Func<bool,bool> SelectListen;
        internal required Action Expand,Options,Rescan;
        internal required Action Filter,OutputSetup;
        internal required Func<string> OutputStatus;
        private string feedState="";
        internal required Func<bool> FilterActive,OutputOn,ChatAvailable,Monitoring;
        internal required Func<string> ToggleMonitor;
        internal void ShowAssignments(){route=false;nextCheck=0;Redraw();}
        internal void ShowTable(){route=true;Redraw();}
        internal bool Expanded,Side;
        internal bool Standalone=false;
        internal bool Busy=>Capture || dragging || menu!=null;
        private MixSnapshot Data=>Snapshot();
        private sealed record Zone(Rectangle R,string Name,Action Click,Action<Point>? Slide=null,string? App=null);
        private readonly List<Zone> zones=[];
        private readonly List<(Rectangle R,string Name)> drops=[];
        private readonly Dictionary<string,(float Level,bool Muted)> meters=[];
        private Zone? down;
        private string? picked,focus;
        private Point origin,pointer;
        private bool dragging,route,adjust,monitorActive;
        private int assignedPage;
        internal required Func<bool> Paused;
        internal void WindowsMixer()=>OpenSystemAudio();
        private int offset,poolPage;
        private ContextMenuStrip? menu;
        private readonly MicMeter micMeter=new();
        private string message="";
        private long expires;
        private string[] Strips
        {
            get
            {
                var enabled=Sources.Take(5).Concat(Sources.Skip(5).Where(s=>Data.Extras.Contains(s)||Data.Groups.ContainsValue(s))).Concat(Data.Extras.Where(s=>s.StartsWith("custom_"))).ToArray();
                return (Data.StripOrder??[]).Intersect(enabled).Union(enabled).ToArray();
            }
        }
        internal required Func<string,bool> Rebind;
        internal required Func<int,(float L,float R,float RmsL,float RmsR)> Meter;
        internal required Func<int,bool> BusReady;
        private int selected,perPage=6;
        private bool audienceFocus;
        internal required Func<bool> SystemOn;
        internal required Func<bool,string> RenameAudio;
        private bool Studio(string name)
        {
            if(name=="Mic" || name=="System" && SystemOn())return true;
            var members=Members(name);
            return members.Length==0?OutputOn():members.All(c=>c.VirtualSource);
        }
        private string Label(string key)=>Data.Labels.GetValueOrDefault(key,key switch{"Aux"=>"Aux 1","Alerts"=>"Aux 2",_=>key});
        private Color Tint(string key)=>Data.Accents.TryGetValue(key,out int rgb)?C(rgb):Highlights[Math.Max(0,Array.IndexOf(Sources,key))];
        private int Mask(string key)=>Data.MutedBuses.GetValueOrDefault(key);
        private static int Scope(int mode)=>mode switch{1=>1,2=>2,3=>4,4=>56,_=>63};
        private int MicPlan=>Enumerable.Range(1,5).Where(n=>Allowed("Mic",n)).Sum(n=>1<<n);
        private bool MicHeld=>MicPlan!=0 && (Data.MicSends&MicPlan)==0;
        private void ToggleMute(string key,int mode,bool hardware=false)
        {
            int bits=Scope(mode),old=Mask(key);
            int next=(old&bits)==bits?old&~bits:old|bits;
            if(key=="Mic" && mode==0 && MicHeld){
                if(hardware){
                    if(OutputOn()){Notice("Confirm the microphone on the Mic strip before enabling saved sends.");return;}
                    next=bits; // The other process may have live sends. Never arm them blindly.
                }else{
                    if(!OutputOn()||Members("Mic").Length==0){Notice("Check your microphone and audio devices.");return;}
                    Data.MicSends=MicPlan;
                    next=old==bits?0:old;
                }
            }
            Data.MutedBuses[key]=next;
            CommitSafety();
            if((bits&1)!=0){
                if(key=="Mic"){
                    if(Monitoring() && (next&1)!=0)ToggleMonitor();
                    // Mute the mixer sends without unmuting a hardware privacy mute.
                }else if(!Studio(key)&&Members(key).Length>0)Set(key,null,(next&1)!=0||!Data.Routes.GetValueOrDefault(key+".0",true));
            }
            Redraw();
        }
        private static void TogglePair(MixSnapshot state,string key,float personal)
        {
            state.Draft[key]=personal;
            if(state.Unlinked.Remove(key))
                state.LinkOffsets[key]=state.Draft.GetValueOrDefault(key+".aud",.5f)-personal;
            else{
                state.Unlinked.Add(key);
                state.LinkOffsets.Remove(key);
            }
        }
        private static bool WritePair(MixSnapshot state,string key,bool audience,float value)
        {
            string right=key+".aud";
            value=Math.Clamp(value,0,1);
            if(state.Unlinked.Contains(key)){
                state.Draft[audience?right:key]=value;
                return !audience;
            }

            // Older profiles have no saved offset. Derive it before the first move.
            // Clamp only the follower, never recompute the gap from clipped levels.
            if(!state.LinkOffsets.TryGetValue(key,out var delta)){
                delta=state.Draft.GetValueOrDefault(right,.5f)-state.Draft.GetValueOrDefault(key,.5f);
                state.LinkOffsets[key]=delta;
            }
            state.Draft[key]=audience?Math.Clamp(value-delta,0,1):value;
            state.Draft[right]=audience?value:Math.Clamp(value+delta,0,1);
            return true;
        }
        private void Level(string key,bool audience,float v)
        {
            v=Math.Clamp(v,0,1);
            bool direct=!Studio(key)&&Members(key).Length>0;
            if(direct && !Data.Unlinked.Contains(key) && !Data.LinkOffsets.ContainsKey(key))
                Data.Draft[key]=Members(key).Max(m=>meters.TryGetValue(m.Key,out var sample)?sample.Level:Data.Draft.GetValueOrDefault(key,.5f));
            if(WritePair(Data,key,audience,v) && direct)
                Set(key,Data.Draft[key],null);
            else Commit();
            Redraw();
        }
        internal void HardwareCommand(string command,int value)
        {
            var all=Strips;
            selected=Math.Clamp(selected,0,all.Length-1);
            var key=all[selected];
            switch(command){
                case "usboverflow":
                    // A missed mute must never expose a live source. Preserve the
                    // listener path, revoke mic consent and require manual recovery.
                    Data.MicSends=0;
                    foreach(var source in all)Data.MutedBuses[source]=source=="Mic"?63:Mask(source)|62;
                    CommitSafety();
                    if(Monitoring())ToggleMonitor();
                    Notice("BEACN input overloaded · Sends muted · Review channels before unmuting");
                    break;
                case "overflow":
                    // Selection is indeterminate. Never guess an unmute.
                    midiOverflow=true;
                    Data.MicSends=0;
                    foreach(var source in all)Data.MutedBuses[source]=63;
                    CommitSafety();
                    if(Monitoring())ToggleMonitor();
                    foreach(var input in Inputs)ApplyExclusion(input);
                    break;
                case "midiready":midiOverflow=false;break;
                case "stop":if(!Paused())OutputSetup();break;
                case "mute":ToggleMute("Mic",0,true);break;
                case "channelmute":ToggleMute(key,Data.Modes.GetValueOrDefault(key),true);break;
                case "master":
                    if(Inputs.FirstOrDefault(c=>c.Key.StartsWith("master:")) is {} master)
                        Set("Master",Math.Clamp(master.Read()+value*.01f,0,1),null);
                    break;
                case "audience":Data.Draft["Audience"]=Math.Clamp(Data.Draft.GetValueOrDefault("Audience",1)+value*.01f,0,1);Commit();break;
                case "submix":audienceFocus=!audienceFocus;break;
                case "channel":selected=(all.Length+selected+value)%all.Length;break;
                case "page":selected=Math.Clamp(offset+value*perPage,0,all.Length-1);offset=Math.Min(selected,Math.Max(0,all.Length-perPage));break;
                case "gain":
                    float initial=Data.Draft.GetValueOrDefault(key+(audienceFocus?".aud":""),.5f);
                    if(!audienceFocus&&!Studio(key))initial=Members(key).Select(c=>c.Read()).DefaultIfEmpty(initial).Max();
                    Level(key,audienceFocus,initial+value*.01f);
                    break;
            }
            if(selected<offset||selected>=offset+perPage)offset=selected/perPage*perPage;
            focus=all[selected]+(audienceFocus?" audience":" personal");
            Redraw();
        }
        private void Listen(bool audience)
        {
            if(!SelectListen(audience)){Notice("Audience preview needs active routing.");return;}
            Redraw();
            Notice(audience?"Audience · routed sources only · mic requires headphones":"Personal listening");
        }
        internal void MixMenu(Action? desktop=null)
        {
            var entries=new List<(string,Action)>{
                ("Channel levels and profiles…",Options),
                (Paused()?"Resume routing":"Pause routing for setup",OutputSetup),
                ("Audio setup…",AudioSetup),
                ("Windows defaults…",()=>BeginInvoke((Action)DefaultsMenu)),
                ("Restore Original Windows Audio",RestoreOriginalAudio),
                ("Style microphone…",()=>EditStrip("Mic")),
                ("Refresh sessions",Rescan)
            };
#if !MIXER_DESKTOP
            if(Connections!=null)entries.Add(("Mixer connections…",Connections));
            if(RestPanel!=null && !AppConfig.Is("mix_create_off"))entries.Add(("Rest BEACN display now",RestPanel));
            if(ToggleDevice!=null)entries.Add((AppConfig.Is("mix_create_off")?"Enable BEACN Mix Create":"Disconnect BEACN Mix Create",ToggleDevice));
#endif
            if(desktop!=null)entries.Insert(0,("Startup, tray and hotkeys…",desktop));
            Popup(entries,desktop==null?null:new Point(Math.Max(0,Width-235),0));
        }
        private void EditStrip(string? existing)
        {
            string key=existing??"custom_"+Guid.NewGuid().ToString("N");
            using var form=new Form{Text="Channel settings",ClientSize=new Size(334,182),BackColor=Face,ForeColor=Ink,StartPosition=FormStartPosition.CenterParent,FormBorderStyle=FormBorderStyle.FixedDialog,MinimizeBox=false,MaximizeBox=false};
            var name=new TextBox{Text=existing==null?"Aux "+(Data.Extras.Count+2):Label(key),MaxLength=24,Bounds=new(14,14,305,30)};
            var icon=new ComboBox{DropDownStyle=ComboBoxStyle.DropDownList,Bounds=new(14,50,305,30)};
            icon.Items.AddRange(Enum.GetNames<HudGlyph>());
            icon.SelectedItem=((HudGlyph)Data.Symbols.GetValueOrDefault(key,(int)HudGlyph.Layers)).ToString();
            Button Pick(int x,string title,Color color){
                var b=new Button{Bounds=new(x,88,145,34),Text=title,ForeColor=color};
                b.Click+=(_,_)=>{using var dialog=new ColorDialog{Color=b.ForeColor,FullOpen=true};if(dialog.ShowDialog(form)==DialogResult.OK)b.ForeColor=dialog.Color;};
                return b;
            }
            var accent=Pick(14,"Channel color",Tint(key));
            var led=Pick(174,"Mute color",C(Data.Leds.GetValueOrDefault(key,Red.ToArgb())));
            var save=new Button{Text="Save",Bounds=new(14,134,305,34),DialogResult=DialogResult.OK};
            form.Controls.AddRange([name,icon,accent,led,save]);form.AcceptButton=save;
            if(form.ShowDialog(this)!=DialogResult.OK||string.IsNullOrWhiteSpace(name.Text))return;
            Data.Labels[key]=name.Text.Trim();Data.Accents[key]=accent.ForeColor.ToArgb();Data.Leds[key]=led.ForeColor.ToArgb();
            if(Enum.TryParse<HudGlyph>(icon.Text,out var glyph))Data.Symbols[key]=(int)glyph;
            if(existing==null){Data.Extras.Add(key);offset=Math.Max(0,Strips.Length-perPage);if(picked!=null)Assign(picked,key);}
            Commit();Redraw();
        }
        internal int CountStrips=>Strips.Length;
        private readonly List<(Rectangle Bounds,string Name)> stripTargets=[];
        private string? MovingStrip=>dragging && down?.Name.StartsWith("Channel ")==true ? down.Name[8..] : null;
        private void MoveStrip(string source,Point point)
        {
            var destination=stripTargets.FirstOrDefault(t=>t.Bounds.Contains(point)).Name;
            var order=Strips.ToList();
            int index=order.IndexOf(destination!);
            if(index<0 || destination==source || !order.Remove(source))return;
            order.Insert(index,source);
            Data.StripOrder=order;
            focus="Channel "+source;
            Commit();
        }
        private string Group(MixChannel channel)=>channel.Key.StartsWith("mic:")?"Mic":
            channel.Key=="cinema"?Data.Groups.GetValueOrDefault(channel.Key,"Music"):
            Data.Groups.GetValueOrDefault(channel.Key,"Solo");
        private MixChannel[] Members(string source)=>Inputs.Where(c=>Group(c)==source).ToArray();
        internal MixDesk()
        {
            Dock=DockStyle.Fill;
            DoubleBuffered=true;
            ResizeRedraw=true;
            FlatStyle=FlatStyle.Flat;
            FlatAppearance.BorderSize=0;
            AccessibleName="Audio mixer workspace";
            BackColor=C(0x050d23);
            TabStop=true;
            frames.Tick+=(_,_)=>Frame();
            HandleCreated+=(_,_)=>Visibility();
            VisibleChanged+=(_,_)=>Visibility();
            HandleDestroyed+=(_,_)=>frames.Stop();
        }
        internal void Notice(string text){message=text;expires=Environment.TickCount64+3400;Redraw();}
        private readonly System.Windows.Forms.Timer frames=new() { Interval=15 };
        private readonly Dictionary<string,float> envelopes=new();
        private readonly Dictionary<string,(float L,float R,float A,float B)> stereo=new();
        private readonly Dictionary<string,int> appPages=new();
        private static string Suggest(string key)=>key.Split(':').Last().ToLowerInvariant() switch {
            "firefox" or "chrome" or "msedge" or "opera" or "brave"=>"Browser",
            "discord" or "teams" or "ms-teams" or "zoom" or "skype"=>"Chat",
            "spotify" or "musicbee" or "vlc" or "foobar2000"=>"Music",
            "longshot" or "eldenring" or "darksoulsiii" or "fortniteclient-win64-shipping"=>"Game",
            _=>""
        };
        private readonly Dictionary<string,(Rectangle Bounds, Color Color, Rectangle Thumb)> tracks=new();
        private readonly Dictionary<string,(int Pixels,float Target)> signals=new();
        private readonly Dictionary<string,float> pendingLevels=new();
        private long lastFrame;
        private int sampleFrames;
        private long sampleStart;
        private bool measured;
        private void Visibility()
        {
            bool active=Visible && IsHandleCreated && !Disposing && !IsDisposed;
            if(!active){ frames.Stop();micMeter.Reset();envelopes.Clear();return; }
            lastFrame=sampleStart=System.Diagnostics.Stopwatch.GetTimestamp();
            sampleFrames=0;
            frames.Start();
        }
        protected override void Dispose(bool disposing)
        {
            if(disposing){muteAck?.Dispose();muteAck=null;frames.Dispose();layer?.Dispose();layer=null;}
            base.Dispose(disposing);
        }
        private void FlushLevels()
        {
            if(pendingLevels.Count==0)return;
            foreach(var pair in pendingLevels)
            {
                var input=Inputs.FirstOrDefault(c=>c.Key==pair.Key);
                if(input==null)continue;
                try { input.Write(pair.Value); }
                catch(Exception){ Notice("Audio session unavailable. Refresh the mixer."); }
            }
            pendingLevels.Clear();
        }
        private readonly Dictionary<string,float> fallbackPeaks=[];
        private long nextFallback;
        private void Frame()
        {
            if(!Visible||IsDisposed||!IsHandleCreated||FindForm()?.WindowState==FormWindowState.Minimized)return;
            FlushLevels();
            var now=System.Diagnostics.Stopwatch.GetTimestamp();
            double dt=System.Diagnostics.Stopwatch.GetElapsedTime(lastFrame,now).TotalSeconds;
            lastFrame=now;
            if(!measured)
            {
                sampleFrames++;
                double elapsed=System.Diagnostics.Stopwatch.GetElapsedTime(sampleStart,now).TotalSeconds;
                if(elapsed>=5)
                {
                    measured=true;
                    Logger.WriteLine($"Mixer level sampling: {sampleFrames} ticks in {elapsed:F2}s ({sampleFrames/elapsed:F1} Hz)");
                }
            }
            if(expires!=0 && Environment.TickCount64>=expires){expires=0;Redraw();}
            if(Inputs.Count==0||tracks.Count==0)return;
            bool sampleFallback=Environment.TickCount64>=nextFallback;
            if(sampleFallback)nextFallback=Environment.TickCount64+50;
            foreach(var key in tracks.Keys){signals[key]=(0,0);stereo[key]=default;}
            foreach(var input in Inputs)
            {
                string source=Group(input);
                if(!signals.TryGetValue(source,out var signal))continue;
                try
                {
                    float peak=0;
                    if(OutputOn()){
                        var s=stereo[source];
                        void Merge(int pid){
                            var m=Meter(pid);
                            s=(Math.Max(s.L,m.L),Math.Max(s.R,m.R),Math.Max(s.A,m.RmsL),Math.Max(s.B,m.RmsR));
                        }
                        if(source=="Mic")Merge(0);
                        else if(input.Pids!=null)foreach(int pid in input.Pids)Merge(pid);
                        stereo[source]=s;
                    }
                    var measuredPair=stereo[source];
                    if(measuredPair.L+measuredPair.R==0 && !(source=="System" && SystemOn())){
                        if(sampleFallback || !fallbackPeaks.TryGetValue(input.Key,out peak))
                            fallbackPeaks[input.Key]=peak=input.Peak();
                    }
                    if(float.IsFinite(peak)&&peak>signal.Target)signals[source]=(0,Math.Min(peak,1));
                }
                catch(Exception){ /* Device removed. The slow scan retires expired sessions. */ }
            }
            foreach(var (source,track) in tracks)
            {
                var peak=signals[source].Target;
                if(source=="System" && SystemOn()){
                    var m=Meter(-1);
                    stereo[source]=(m.L,m.R,m.RmsL,m.RmsR);
                }
                var pair=stereo[source];
                if(pair.L+pair.R>0){peak=Math.Max(pair.L,pair.R);Invalidate(track.Bounds);}
                if(source=="Mic")peak=micMeter.Filter(peak,Data.MicFloorDb,dt);
                // dB scale keeps quiet voices legible. Fast attack and time-based release.
                float target=peak>.001f ? Math.Clamp(1+MathF.Log10(peak)/3,0,1) : 0;
                float old=envelopes.GetValueOrDefault(source);
                float current=target>=old ? target : Math.Max(target,old-(float)dt*2.65f);
                envelopes[source]=current;
                if((int)(old*track.Bounds.Height)!=(int)(current*track.Bounds.Height))
                    Invalidate(track.Bounds);
            }
        }
        private void PaintMeter(Graphics g,string source,Rectangle bounds,Color color,Rectangle thumb)
        {
            int height=(int)(envelopes.GetValueOrDefault(source)*bounds.Height);
            using var rail=new SolidBrush(C(0x02071a));
            using var fill=new SolidBrush(color);
            var saved=g.Save();
            g.ExcludeClip(thumb);
            for(int i=0;i<2;i++)
            {
                int x=bounds.Left+i*7;
                g.FillRectangle(rail,x,bounds.Top,3,bounds.Height);
                var pair=stereo.GetValueOrDefault(source);
                if(pair.L+pair.R>0){
                    int Pixels(float v)=>(int)(bounds.Height*Math.Clamp(1+MathF.Log10(Math.Max(.001f,v))/3,0,1));
                    height=Pixels(i==0?pair.A:pair.B);
                    int marker=Pixels(i==0?pair.L:pair.R);
                    if(marker>0)g.FillRectangle(Brushes.White,x,bounds.Bottom-marker,3,2);
                }
                if(height>0)g.FillRectangle(fill,x,bounds.Bottom-height,3,height);
            }
            g.Restore(saved);
        }
        internal void Sample(bool force=false)
        {
            if(!Visible || IsDisposed || (Busy&&!force))return;
            if(muteAck?.WaitOne(0)==true)AwaitMute(null);
            if(!route && Environment.TickCount64>=nextCheck)ReadDefaults();
            string nextState=OutputStatus();
            bool changed=force || nextState!=feedState || monitorActive!=Monitoring();
            monitorActive=Monitoring();
            feedState=nextState;
            if(force){
                meters.Clear();tracks.Clear();signals.Clear();fallbackPeaks.Clear();
                if(picked!=null && !Inputs.Any(c=>c.Key==picked))picked=null;
            }
            foreach(var input in Inputs)
            {
                try
                {
                    var next=(input.Read(),input.Muted());
                    if(!meters.TryGetValue(input.Key,out var prior)||prior!=next)
                    {meters[input.Key]=next;changed=true;}
                }
                catch(Exception){ }
            }
            if(changed)Redraw();
        }
        private void Set(string source, float? level, bool? mute)
        {
            var inputs=source=="Master"?Inputs.Where(a=>a.Key.StartsWith("master:")).ToArray():Members(source);
            if(inputs.Length==0){Notice("Drag an application onto "+source+" first.");return;}
            foreach(var input in inputs)
            {
                // The other window may own the router. A personal adjustment must never scale its taps.
                if(input.VirtualSource)continue;
                try
                {
                    var old=meters.GetValueOrDefault(input.Key);
                    var gain=level.HasValue?Math.Clamp(level.Value,0,1):old.Level;
                    if(level!=null)pendingLevels[input.Key]=gain;
                    bool muted=old.Muted;
                    if(mute!=null){
                        Exclude(input,mute.Value);
                        muted=input.Muted();
                    }
                    meters[input.Key]=(gain,muted);
                    Data.Levels[input.Key]=new(gain,muted);
                }
                catch(Exception){Notice("This audio session ended. Refresh the mixer.");}
            }
            if(!Capture)FlushLevels();
            Commit();Redraw();
        }
        internal required Func<MixChannel,string,bool> Redirect;
        internal void Assign(string key,string source)
        {
            if(source=="Mic"||!Inputs.Any(c=>c.Key==key&&(key.StartsWith("app:")||key=="cinema")))return;
            Data.Groups[key]=source;
            var input=Inputs.First(c=>c.Key==key);
            bool direct=false;
            if(input.Pids is {Length:>0} && Identity(input.Pids[0]) is string path){
                Data.Rules[path]=source;Data.Groups["exe:"+path]=source;
                try{direct=!Redirect(input,source);}catch(Exception){direct=true;}
            }
            ApplyExclusion(input);
            picked=null;poolPage=0;
            Commit();Notice(direct?"Group saved · Windows device switch unavailable":source=="Solo"?"Returned to Applications":"Assigned to "+Label(source));
        }
        private sealed class MixerMenuRenderer : ToolStripProfessionalRenderer
        {
            protected override void OnRenderMenuItemBackground(ToolStripItemRenderEventArgs e)
            {
                using var brush=new SolidBrush(e.Item.Selected?C(0x12528b):Face);
                e.Graphics.FillRectangle(brush,new Rectangle(Point.Empty,e.Item.Size));
            }
        }
        private void Popup(IEnumerable<(string Text,Action Run)> commands,Point? anchor=null)
        {
            var list=new ContextMenuStrip { BackColor=Face,ForeColor=Ink,ShowImageMargin=false,Renderer=new MixerMenuRenderer() };
            menu=list;
            foreach(var (text,run) in commands)
            {
                var item=list.Items.Add(text.Replace("&","&&"),null,(_,_)=>run());
                item.ForeColor=text.StartsWith("✓")?Aqua:Ink;
                item.Padding=new Padding(6,5,6,5);
            }
            // WinForms still uses the HWND after Closed returns, including on outside clicks.
            var ui=SynchronizationContext.Current;
            list.Closed+=(_,_)=>{
                if(menu==list)menu=null;
                if(ui!=null)ui.Post(_=>list.Dispose(),null);
            };
            var at=zones.FirstOrDefault(z=>z.Name==focus)?.R??Rectangle.Empty;
            list.Show(this,anchor??new Point(at.Left,at.Bottom));
        }
        private void Target(string name)
        {
            if(name=="Mic")return;
            if(picked!=null){Assign(picked,name);return;}
            var actions=new List<(string,Action)>();
            foreach(var app in Members(name).Where(a=>!a.Key.StartsWith("mic:")))
                actions.Add(("Unassign "+Alias(app),()=>Assign(app.Key,"Solo")));
            actions.Add(("Edit channel…",()=>EditStrip(name)));
            if(Array.IndexOf(Sources,name)>=5 || name.StartsWith("custom_"))
                actions.Add(("Remove "+name,()=>{
                    foreach(var app in Members(name))Assign(app.Key,"Solo");
                    foreach(var key in Data.Groups.Where(kv=>kv.Value==name).Select(kv=>kv.Key).ToArray())Data.Groups[key]="Solo";
                    foreach(var path in Data.Rules.Where(r=>r.Value==name).Select(r=>r.Key).ToArray())Data.Rules[path]="Solo";
                    Data.Extras.Remove(name);offset=0;Commit();Redraw();
                }));
            actions.Add(("Channel levels and profiles",Options));
            Popup(actions);
        }
        private void AddStrip()
        {
            var available=Sources.Skip(5).Except(Strips).ToArray();

            Popup(available.Select(s=>(s,(Action)(()=>{Data.Extras.Add(s);offset=Math.Max(0,Strips.Length-5);if(picked!=null)Assign(picked,s);Commit();Redraw();}))).Append(("Custom channel…",(Action)(()=>EditStrip(null)))));
        }
        // A grouped channel can contain both muted and audible sessions. Claim
        // only transitions we performed, keyed by Windows session instance.
        private readonly HashSet<string> personalMutes=new();
        private void OwnMute(string id,bool exclude,Func<bool> read,Action<bool> write)
        {
            if(exclude){
                if(read())return;
                write(true);
                personalMutes.Add(id);
            }
            else if(personalMutes.Contains(id)){
                if(read())write(false);
                personalMutes.Remove(id);
            }
        }
        internal void ExcludeSessions(List<NAudio.CoreAudioApi.AudioSessionControl> sessions,bool exclude)
        {
            foreach(var session in sessions)
                try{
                    OwnMute(session.GetSessionInstanceIdentifier,exclude,
                        ()=>session.SimpleAudioVolume.Mute,v=>session.SimpleAudioVolume.Mute=v);
                }catch(Exception){Notice("An audio session ended. Check Windows volume.");}
        }
        private void Exclude(MixChannel channel,bool exclude)
        {
            if(channel.Exclude!=null)channel.Exclude(exclude);
            else OwnMute(channel.Key,exclude,channel.Muted,channel.Mute);
        }
        internal void ApplyExclusion(MixChannel channel)
        {
            string group=Group(channel);
            if(group=="Mic" || channel.VirtualSource || channel.Key.StartsWith("master:"))return;
            bool excluded=group!="Solo" && (!Data.Routes.GetValueOrDefault(group+".0",true)||(Mask(group)&1)!=0);
            try{Exclude(channel,excluded);}catch(Exception){Notice("Could not update the audio session.");}
        }
        private void ChatRoutes()
        {
            void Configure(bool mic)
            {
                if(mic && Members("Mic").Length==0){Notice("Connect a microphone first.");return;}
                foreach(var key in Data.Routes.Keys.Where(k=>k.EndsWith(".2")).ToArray())Data.Routes[key]=false;
                Data.Routes["Mic.2"]=mic;
                Data.MicSends=mic && OutputOn()?Data.MicSends|4:Data.MicSends&~4;
                CommitSafety();
                Notice(mic?"Mic Relay only · Select CABLE Output as your chat mic":"Voice Chat Mic routes cleared");
            }
            Popup([("Mic Relay only",()=>Configure(true)),("Clear voice chat routes",()=>Configure(false)),
                ("Select microphone…",()=>BeginInvoke((Action)(()=>DeviceMenu(-1))))]);
        }
        private void ToggleRoute(string name,int row)
        {
            if((Mask(name)&(1<<row))!=0){
                if(row==0 && name!="Mic"){ToggleMute(name,1);return;}
                Data.MutedBuses[name]=Mask(name)&~(1<<row);CommitSafety();Redraw();return;
            }
            if(row==0)
            {
                if(name=="Mic"){if(Data.Preview){Notice("Switch listening to Personal to adjust mic monitoring.");return;}if((Mask(name)&1)!=0){Notice("Unmute Personal before monitoring.");return;}Notice(ToggleMonitor());return;}
                bool enabled=!Allowed(name,0);
                Data.Routes[name+".0"]=enabled;
                if(!Studio(name)&&Members(name).Length!=0)Set(name,null,!enabled||(Mask(name)&1)!=0);
                CommitSafety();
                Notice(name+(enabled?" allowed":" muted")+" when assigned to Personal Mix");
                Redraw();return;
            }
            string k=name+"."+row;
            Data.Routes[k]=!Allowed(name,row);
            if(name=="Mic"){
                if(Data.Routes[k] && OutputOn() && Members("Mic").Length>0)Data.MicSends|=1<<row;
                else Data.MicSends&=~(1<<row);
            }
            CommitSafety();Redraw();
            if(row==2 && Data.Routes[k] && !ChatAvailable())Notice(OutputOn()?"Check the VB-CABLE chat device.":"Chat unavailable · Check Audio setup.");
        }
        private bool Allowed(string name,int row)=>row==0 ? name=="Mic"?Monitoring():Data.Routes.GetValueOrDefault(name+".0",true) :
            Data.Routes.GetValueOrDefault(name+"."+row);
        private void Add(Rectangle r,string name,Action click,Action<Point>? slide=null,string? app=null)
        {
            if(r.Width>0 && r.Height>0)zones.Add(new Zone(r,name,click,slide,app));
        }
        private Bitmap? layer;
        private bool dirty=true;
        internal void Redraw(){dirty=true;Invalidate();}
        protected override void OnGotFocus(EventArgs e){base.OnGotFocus(e);Redraw();}
        protected override void OnLostFocus(EventArgs e){base.OnLostFocus(e);Redraw();}
        protected override void OnPaint(PaintEventArgs e)
        {
            if(Width<1||Height<1)return;
            if(Width<250 || Height<290){
                if(layer!=null)e.Graphics.DrawImage(layer,ClientRectangle);
                return;
            }
            if(layer==null || layer.Size!=ClientSize)
            {
                layer?.Dispose();
                layer=new Bitmap(Width,Height);
                dirty=true;
            }
            if(dirty)
            {
                using var surface=Graphics.FromImage(layer);
                DrawDesk(surface);
                dirty=false;
            }
            var g=e.Graphics;
            var clip=e.ClipRectangle;
            if(clip.Width<=0 || clip.Height<=0)return;
            g.DrawImage(layer,clip,clip,GraphicsUnit.Pixel);
            foreach(var (source,track) in tracks)
                if(track.Bounds.IntersectsWith(clip) && !dragging)PaintMeter(g,source,track.Bounds,track.Color,track.Thumb);
        }
        private void DrawDesk(Graphics g)
        {
            tracks.Clear();
            g.Clear(BackColor);
            if(Width<250||Height<290)return;
            g.SmoothingMode=SmoothingMode.AntiAlias;
            zones.Clear();drops.Clear();stripTargets.Clear();
            int w=Width,h=Height;
            bool wide=(Expanded || !Side) && w>=680 && h>=510;
            float scale=Math.Clamp(Math.Min(w/520f,h/600f),.84f,wide?1.12f:Math.Max(.9f,DeviceDpi/96f));
            int P(int n)=>Math.Max(1,(int)Math.Round(n*scale));
            using var normal=new Font("Segoe UI Semibold",P(12),FontStyle.Regular,GraphicsUnit.Pixel);
            using var small=new Font("Segoe UI Semibold",P(11),FontStyle.Regular,GraphicsUnit.Pixel);
            using var keyFont=new Font("Segoe UI",P(12),FontStyle.Bold,GraphicsUnit.Pixel);
            using var big=new Font("Segoe UI Semibold",P(21),FontStyle.Regular,GraphicsUnit.Pixel);
            void Box(Rectangle r,Color color,Color? border=null)
            {
                if(r.Width<1||r.Height<1)return;
                using var b=new SolidBrush(color);
                g.FillRectangle(b,r);
                if(border is Color edge){using var p=new Pen(edge);g.DrawRectangle(p,r.X,r.Y,r.Width-1,r.Height-1);}
            }
            void TextIn(string text,Rectangle r,Color color,Font? font=null,bool left=false)
            {
                if(r.Width<1||r.Height<1)return;
                TextRenderer.DrawText(g,text,font??normal,r,color,TextFormatFlags.VerticalCenter|TextFormatFlags.EndEllipsis|
                    TextFormatFlags.NoPrefix|TextFormatFlags.SingleLine|TextFormatFlags.NoPadding|(left?TextFormatFlags.Left:TextFormatFlags.HorizontalCenter));
            }
            void Glass(Rectangle r,bool lit=false)=>HudDrawing.Surface(g,r,P(7),Face,Edge,lit);
            void Accent(Rectangle r,Color tint,int radius,bool bright=false,bool listening=false)
            {
                if(r.Width<3 || r.Height<3)return;
                using var path=new GraphicsPath();
                int d=Math.Min(2*radius,Math.Min(r.Width,r.Height)-1);
                path.AddArc(r.Left,r.Top,d,d,180,90);
                path.AddArc(r.Right-d-1,r.Top,d,d,270,90);
                path.AddArc(r.Right-d-1,r.Bottom-d-1,d,d,0,90);
                path.AddArc(r.Left,r.Bottom-d-1,d,d,90,90);
                path.CloseFigure();
                using var fill=new LinearGradientBrush(r,Color.FromArgb(listening?68:bright?160:65,tint),Color.FromArgb(listening?15:8,tint),87f);
                g.FillPath(fill,path);
                using var border=new Pen(Color.FromArgb(bright?235:148,tint),bright?1.5f:1);
                g.DrawPath(border,path);
            }
            void Key(Rectangle r,string text,string id,Action click,bool on=false)
            {
                Glass(r,on);TextIn(text,r,Color.White,r.Width>P(90)?keyFont:small);Add(r,id,click);
            }
            void Mark(Rectangle r,bool active)
            {
                int d=Math.Min(P(17),r.Height-4);
                float x=r.X+(r.Width-d)/2f,y=r.Y+(r.Height-d)/2f;
                using var pen=new Pen(active?Face:Red,Math.Max(1.6f,scale*2f));
                if(active)
                {
                    using var fill=new SolidBrush(Aqua);
                    g.FillEllipse(fill,x,y,d,d);
                    g.DrawLines(pen,new PointF[]{new(x+d*.2f,y+d*.5f),new(x+d*.42f,y+d*.72f),new(x+d*.82f,y+d*.28f)});
                }
                else {g.DrawEllipse(pen,x,y,d,d);g.DrawLine(pen,x+d*.15f,y+d*.85f,x+d*.85f,y+d*.15f);}
            }
            string ShortName(MixChannel input)
            {
                string label=Alias(input);
                int at=label.IndexOf(" · ",StringComparison.Ordinal);
                return at>0 && label==input.Name?label[..at]:label;
            }
            void Chip(Rectangle r,MixChannel input,Color color)
            {
                bool mic=input.Key.StartsWith("mic:");
                if(picked==input.Key || mic)Accent(r,picked==input.Key?Aqua:color,4,picked==input.Key);
                Box(new(r.Left+3,r.Top+r.Height/2-P(5),P(2),P(10)),color);
                TextIn(mic?input.Name:ShortName(input),new(r.Left+9,r.Y,r.Width-10-(mic?17:0),r.Height),Ink,small,true);
                if(mic){TextIn("⌄",new(r.Right-19,r.Y,17,r.Height),Aqua,keyFont);Add(r,"Mic input",()=>DeviceMenu(-1));}
                else Add(r,"app "+input.Key,()=>{picked=picked==input.Key?null:input.Key;Redraw();},app:input.Key);
            }
            int top=P(37),bottom=h-Math.Clamp(h/3,P(195),P(240));
            var all=Strips;
            int gap=P(5);
            // Fill the full client width while keeping the paired faders narrow.
            int sideWidth=w;
            int start=0,stripWidth=w;
            int appHeight=!route?0:P(wide?34:30);
            if(wide)bottom=h-Math.Clamp(h*28/100,P(196),P(226));
            bool roomy=wide && h>=P(675);
            int deviceHeight=P(roomy?32:26), deviceGap=P(roomy?7:5);
            int deviceBlock=2*deviceHeight+deviceGap;
            int breathing=P(roomy?13:8);
            int master=bottom-appHeight-gap-breathing-deviceBlock;
            int captionTop=master-P(22);
            int deck=captionTop-breathing-top-5;
            int plus=wide?P(41):Math.Clamp(w/13,34,P(90));
            int visible=Math.Min(all.Length,Math.Clamp((stripWidth-plus-gap)/(wide?81:Math.Max(75,(int)(77*DeviceDpi/96f))),5,8));
            perPage=visible;offset=Math.Clamp(offset,0,all.Length-visible);
            var names=all.Skip(offset).Take(visible).ToArray();
            int col=(stripWidth-plus-gap)/visible;
            int desiredRows=deck>P(300)?4:Math.Clamp(names.Max(n=>Members(n).Length),1,4);
            int right=Standalone?w:w-P(184);
            int toolbar=right-P(all.Length>visible?65:5);
            int micWidth=Math.Max(50,Math.Min(P(150),toolbar/2));
            Key(new(micWidth+4,0,Math.Min(P(135),toolbar-micWidth-4),top-1),audienceFocus?"Edit Audience":"Edit Personal","Control submix",()=>HardwareCommand("submix",0),audienceFocus);

            Key(new(1,0,micWidth,top-1),FilterActive()?"Mic filter · ON":"Mic filter","Microphone noise removal",()=>{Filter();Redraw();},FilterActive());
            if(all.Length>visible){
                Key(new(right-P(60),0,P(28),top),"‹","Previous page",()=>HardwareCommand("page",-1));
                Key(new(right-P(30),0,P(28),top),"›","Next page",()=>HardwareCommand("page",1));
            }
            if(!Standalone){
                Key(new(right,0,P(94),top),"Settings","Mixer settings",()=>MixMenu());
                Key(new(w-P(85),0,P(85),top),Expanded?"Dock":"Expand","Expand or dock",Expand,true);
            }

            for(int i=0;i<names.Length;i++)
            {
                string name=names[i];
                var color=Tint(name);
                var card=new Rectangle(gap+i*col,top+4,col-gap,deck-3);
                int x=card.Left,y=card.Top,cw=card.Width;
                stripTargets.Add((card,name));
                bool hover=dragging && card.Contains(pointer) && (MovingStrip!=null || name!="Mic");
                Box(card,C(0x0c1630),hover || focus=="Channel "+name?color:Edge);
                Box(new(x+1,y+1,cw-2,P(29)),Color.FromArgb(32,color));
                if(name!="Mic")drops.Add((card,name));
                var heading=new Rectangle(x,y,cw,P(30));
                if(MovingStrip is string moving && hover && moving!=name)
                {
                    int edge=Array.IndexOf(all,moving)<Array.IndexOf(all,name)?card.Right-3:card.Left;
                    Box(new(edge,card.Top,3,card.Height),Aqua);
                }
                var band=new Rectangle(x+3,y+3,cw-6,P(22));
                HudDrawing.Surface(g,band,P(5),C(0x040c20),Color.Transparent);
                if(Data.Symbols.TryGetValue(name,out int glyph) && cw>=P(96)){
                    HudDrawing.Icon(g,(HudGlyph)glyph,new(band.Left+P(11),band.Top+band.Height/2),P(16),color);
                    band.X+=P(18);band.Width-=P(18);
                }
                TextIn(Label(name),band,Color.White,keyFont);
                Add(heading,"Channel "+name,()=>Target(name));
                Box(new(x+P(9),y+heading.Height-P(3),cw-P(18),P(2)),color);
                var members=Members(name);
                var readings=members.Where(m=>meters.ContainsKey(m.Key)).Select(m=>meters[m.Key]).ToArray();
                float gain=Studio(name)||readings.Length==0?Data.Draft.GetValueOrDefault(name,0.5f):readings.Max(m=>m.Level);
                bool quiet=readings.Length>0&&readings.All(m=>m.Muted);
                int foot=card.Bottom-P(28);
                int room=foot-heading.Bottom-P(83);
                int rowHeight=Math.Clamp((room-4)/4,P(14),P(18));
                int tray=foot-Math.Max(P(24),Math.Min(room,desiredRows*rowHeight+4)),end=tray-P(21);
                for(int side=0;side<2;side++)
                {
                    bool audience=side==1;
                    int fw=Math.Min(cw/2-P(8),wide?P(32):P(42));
                    int spread=wide?Math.Min(cw/4,P(30)):cw/4;
                    var track=new Rectangle(x+cw/2+(audience?spread:-spread)-fw/2,heading.Bottom+P(4),fw,end-heading.Bottom-P(4));
                    int cx=track.Left+track.Width/2;
                    bool muted=(name=="Mic" && audience && (Data.MicSends&2)==0) || (Mask(name)&(audience?2:1))!=0 || (audience?!Allowed(name,1):name=="Mic"?quiet:!Allowed(name,0));
                    HudDrawing.Surface(g,track,P(8),C(0x071229),Color.Transparent);
                    Accent(track,Array.IndexOf(all,name)==selected && audienceFocus==audience?Ink:audience?Edge:color,P(8));
                    int a=track.Top+P(9),b=track.Bottom-P(38);
                    int length=Math.Max(1,b-a);
                    float value=audience?Data.Draft.GetValueOrDefault(name+".aud",.5f):gain;
                    foreach(int delta in new[]{-4,3})
                    {
                        Box(new(cx+delta,a,3,length),C(0x02071a));
                    }
                    int thumb=b-(int)(Math.Clamp(value,0,1)*length);
                    var handle=new Rectangle(track.Left+3,thumb-P(5),fw-6,P(10));
                    if(!audience)
                    {
                        var bars=new Rectangle(cx-4,a,10,length);
                        tracks[name]=(bars,color,handle);
                        // Live levels are composited over the cached strip, excluding its handle.
                    }
                    HudDrawing.Surface(g,handle,P(4),audience?Dim:color,Color.White);
                    Box(new(handle.Left+4,thumb,Math.Max(2,handle.Width-8),1),Face);
                    string id=name+(audience?" audience":" personal");
                    void Fader(Point p)
                    {
                        selected=Array.IndexOf(all,name);audienceFocus=audience;
                        float v=Math.Clamp((b-p.Y)/(float)length,0,1);
                        Level(name,audience,v);
                    }
                    Add(new(track.Left,track.Top,fw,track.Height-P(31)),id,()=>{adjust=!adjust;Redraw();},Fader);
                    var mute=new Rectangle(track.Left+2,track.Bottom-P(30),fw-4,P(28));
                    HudDrawing.Surface(g,mute,P(6),Face,Color.Transparent);
                    using var pen=new Pen(muted?C(Data.Leds.GetValueOrDefault(name,Red.ToArgb())):audience?Dim:color,1.8f);
                    int cy=mute.Top+mute.Height/2;
                    if(audience)
                    {
                        g.DrawEllipse(pen,cx-2,cy-2,4,4);
                        foreach(int r in new[]{6,10}){g.DrawArc(pen,cx-r,cy-r,2*r,2*r,-48,96);g.DrawArc(pen,cx-r,cy-r,2*r,2*r,132,96);}
                    }
                    else
                    {
                        g.DrawArc(pen,cx-8,cy-9,16,16,180,180);
                        g.DrawRectangle(pen,cx-9,cy-1,3,7);g.DrawRectangle(pen,cx+6,cy-1,3,7);
                    }
                    if(muted)g.DrawLine(pen,cx-10,cy-10,cx+10,cy+10);
                    Add(mute,"Mute "+id,()=>{if((Mask(name)&(audience?2:1))!=0)ToggleMute(name,audience?2:1);else ToggleRoute(name,audience?1:0);});
                }
                var link=new Rectangle(x+cw/2-P(28),end,P(56),P(21));
                bool linked=!Data.Unlinked.Contains(name);
                using(var pen=new Pen(linked?Aqua:Dim,P(2)))
                {
                    int xx=link.Left+link.Width/2,yy=link.Top+link.Height/2;
                    if(linked){
                        g.DrawBezier(pen,xx,yy,xx-P(14),yy-P(17),xx-P(14),yy+P(17),xx,yy);
                        g.DrawBezier(pen,xx,yy,xx+P(14),yy-P(17),xx+P(14),yy+P(17),xx,yy);
                    }else{
                        g.DrawEllipse(pen,xx-P(13),yy-P(4),P(8),P(8));
                        g.DrawEllipse(pen,xx+P(5),yy-P(4),P(8),P(8));
                    }
                }
                Add(link,"Link "+name,()=>{
                    TogglePair(Data,name,gain);
                    Commit();
                    Notice(Label(name)+(Data.Unlinked.Contains(name)?" · Independent faders":" · Personal and Audience linked"));
                });
                HudDrawing.Surface(g,new(x+3,tray,cw-6,foot-tray),P(6),C(0x081029),Color.Transparent);
                int slots=Math.Clamp((foot-tray-4)/rowHeight,1,4);
                int last=Math.Max(0,(members.Length-1)/slots);
                int page=appPages[name]=Math.Clamp(appPages.GetValueOrDefault(name),0,last);
                if(last>0){
                    int arrow=Math.Min(P(28),link.Left-x-3);
                    Key(new(x+2,end,arrow,P(19)),"‹","Previous apps "+name,()=>{appPages[name]=page==0?last:page-1;Redraw();});
                    Key(new(x+cw-arrow-2,end,arrow,P(19)),"›","Next apps "+name,()=>{appPages[name]=page==last?0:page+1;Redraw();});
                }
                for(int n=0;n<slots && page*slots+n<members.Length;n++)
                    Chip(new(x+4,tray+2+n*rowHeight,cw-8,members.Length==1?Math.Min(P(24),foot-tray-4):rowHeight),members[page*slots+n],color);
                if(members.Length==0 && name=="Mic")Key(new(x+3,tray,cw-6,foot-tray),"Select mic  ⌄","Mic input",()=>DeviceMenu(-1));
                else if(members.Length==0)TextIn(name=="System" && SystemOn()?"Windows audio":"Drop here",new(x,tray,cw,foot-tray),Dim,small);
                int mode=Math.Clamp(Data.Modes.GetValueOrDefault(name),0,4);
                string[] modes=["Mute all","Personal","Audience","Chat","VOD"];
                int split=P(23);
                Key(new(x+3,foot+1,split,P(23)),"⌄","Mute mode "+name,()=>
                    Popup(modes.Select((m,k)=>(m,(Action)(()=>{Data.Modes[name]=k;Commit();Redraw();})))));
                Key(new Rectangle(x+split+6,foot+1,cw-split-9,P(23)),((name=="Mic"&&mode==0&&MicHeld)||(Mask(name)&Scope(mode))==Scope(mode))?"Unmute":modes[mode],"Mute mode action "+name,()=>{
                    ToggleMute(name,mode);
                });
            }
            int px=gap+col*visible;
            var add=new Rectangle(px,top+4,stripWidth-px-2,deck-3);
            if(plus>0){
                Glass(add);
                TextIn("+",add,Dim,big);
                Add(add,"Add channel",AddStrip);
            }
            var output=Inputs.FirstOrDefault(c=>c.Key.StartsWith("master:"));
            for(int i=0;i<2;i++)
            {
                bool personal=i==0;
                int switchWidth=Math.Min(P(wide?238:174),w/3);
                int x=i*w/2+4+(personal?0:switchWidth/2);
                int width=w/2-8-switchWidth/2;
                if(personal){
                    int half=switchWidth/2;
                    for(int side=0;side<2;side++){
                        bool audience=side==1;
                        bool selected=Data.Preview==audience;
                        string name=audience?"Audience":"Personal";
                        var button=new Rectangle(w/2+(side-1)*half+2,master+(deviceBlock-P(44))/2,half-4,P(44));
                        var tone=audience?C(0xd5adff):Aqua;
                        if(selected){
                            Accent(button,tone,P(8),bright:true,listening:true);
                            using var stripe=new Pen(tone,P(3)){StartCap=LineCap.Round,EndCap=LineCap.Round};
                            g.DrawLine(stripe,button.Left+button.Width/3,button.Bottom-P(6),
                                button.Right-button.Width/3,button.Bottom-P(6));
                        }else Glass(button);
                        TextIn(name,button,selected?Color.White:Dim,button.Width>=P(70)?keyFont:small);
                        Add(button,"Listen "+name,()=>Listen(audience));
                    }
                }
                int rowTop=master+(deviceBlock-P(54))/2;
                float level=personal && output!=null?meters.GetValueOrDefault(output.Key).Level:Data.Draft.GetValueOrDefault("Audience",1);
                int inset=personal?Math.Min(width-P(80),Math.Max(width/2,P(138))):P(12);
                if(personal)
                {
                    inset=Math.Max(width/2,inset);
                    TextIn("Saved listening devices",new(x+P(2),captionTop,width-P(4),P(19)),Aqua,wide?keyFont:small,true);
                }
                TextIn((personal?inset>P(133)?"Personal Mix":"Personal":"Audience Mix")+"  "+(int)Math.Round(level*100)+"%",new(x+inset,rowTop,width-inset,P(22)),Ink,wide?normal:small,true);
                var r=new Rectangle(x,rowTop+P(22),width,P(32));
                if(personal){
                    for(int n=0;n<2;n++){
                        bool b=n==1,active=Data.UseB==b;
                        var device=ListenerChoice(b);
                        var slot=new Rectangle(x,master+n*(deviceHeight+deviceGap),inset-P(10),deviceHeight);
                        if(active)Accent(slot,Aqua,P(6));else Glass(slot);
                        string display=inset>P(245)?device.Label:device.Label.Contains("CETRA",StringComparison.OrdinalIgnoreCase)?"Cetra":device.Label.Contains("Realtek",StringComparison.OrdinalIgnoreCase)?"Realtek":device.Label;
                        TextIn(display,new(x+P(7),slot.Y,slot.Width-24-P(7),slot.Height),Ink,roomy?normal:small,true);
                        TextIn("⌄",new(slot.Right-20,slot.Y,18,slot.Height),Ink,keyFont);
                        Add(new(slot.X,slot.Y,slot.Width-24,slot.Height),b?"Saved listening device 2":"Saved listening device 1",()=>ActivateListener(b));
                        Add(new(slot.Right-24,slot.Y,24,slot.Height),b?"Select alternate device":"Select primary device",()=>ListenerMenu(b));
                    }
                }
                var bar=new Rectangle(x+inset+4,r.Y,width-inset-10,r.Height);
                int mid=r.Top+r.Height/2;
                Box(new(bar.Left,mid-3,bar.Width,6),Edge);
                Box(new(bar.Left,mid-3,(int)(bar.Width*level),6),personal?Aqua:C(0xb88cff));
                Box(new(bar.Left+(int)(bar.Width*level)-3,mid-9,6,18),Ink,Edge);
                Add(bar,personal?"Listening volume":"Audience volume",()=>{adjust=!adjust;Redraw();},p=>{
                    float v=Math.Clamp((p.X-bar.Left)/(float)Math.Max(1,bar.Width),0,1);
                    if(personal)Set("Master",v,null);else{Data.Draft["Audience"]=v;Commit();Redraw();}
                });
            }
            int tab=P(30);
            int tc=Math.Min(P(139),(sideWidth-8)/2);
            Key(new(start,bottom,tc,tab),"Assignments","Assignments",ShowAssignments,!route);
            Key(new(start+tc+3,bottom,tc,tab),"Routing table","Routing table",ShowTable,route);
            if(wide)TextIn(feedState,new(2*tc+12,bottom,sideWidth-2*tc-18,tab),OutputOn()?Aqua:Dim,small,true);
            int lower=bottom+tab+3,limit=h-P(26);
            if(route)
            {
                var columns=names.Prepend("Mic").Distinct().ToArray();
                void VodArrows(int from,int to,int middle,int spacing)
                {
                    var saved=g.Save();
                    g.SmoothingMode=SmoothingMode.AntiAlias;
                    int wing=Math.Clamp((to-from)/6,3,P(6));
                    int run=to-from-wing;
                    using var line=new Pen(Aqua,Math.Max(1.4f,1.65f*scale)){StartCap=LineCap.Round,EndCap=LineCap.Round,LineJoin=LineJoin.Round};
                    using var glow=new Pen(Color.FromArgb(34,Aqua),line.Width+3);
                    using var dot=new SolidBrush(Aqua);
                    for(int branch=-1;branch<=1;branch++){
                        int y=middle+branch*spacing;
                        using var path=new GraphicsPath();
                        path.AddBezier(from,middle,from+run*.47f,middle,from+run*.52f,y,to-wing,y);
                        path.AddLine(to-wing,y,to,y);
                        path.StartFigure();
                        path.AddLines(new Point[]{new(to-wing,y-wing),new(to,y),new(to-wing,y+wing)});
                        g.DrawPath(glow,path);
                        g.DrawPath(line,path);
                    }
                    g.FillEllipse(dot,from-2,middle-2,5,5);
                    g.Restore(saved);
                }
                void Matrix(int left,int width,int firstRow,int count)
                {
                    int label=Math.Min(width/4,P(firstRow==3?82:114)),rh=(limit-lower)/(count+1);
                    int indent=Math.Clamp(label/3,22,P(38));
                    VodArrows(left+4,left+indent-3,lower+5*rh+rh/2-1,rh);
                    int available=width-label;
                    int micWidth=Math.Min(available/2,Math.Max(P(74),available/columns.Length));
                    int size=(available-micWidth)/(columns.Length-1);
                    for(int j=-1;j<count;j++)
                    {
                        int row=j<0?-1:firstRow+j;
                        int y=lower+(j+1)*rh;
                        if(row==2)Key(new(left+2,y,label-5,rh-2),label<P(108)?"Chat Mic ⌄":"Voice Chat Mic ⌄","Voice chat routing",ChatRoutes);
                        else if(row>=0){
                            int inset=row>=3?indent:0;
                            string caption=row>=3 && label-inset<P(77)?"VOD "+(row-2):Outputs[row];
                            TextIn(caption,new(left+inset+4,y,label-inset-5,rh),Ink,small,true);
                        }
                        for(int i=0;i<columns.Length;i++)
                        {
                            var name=columns[i];
                            int x=left+label+(i==0?0:micWidth+(i-1)*size);
                            var r=new Rectangle(x,y,(i==0?micWidth:size)-2,rh-2);
                            HudDrawing.Surface(g,r,P(5),i==0?C(0x093746):Face,Color.Transparent);
                            if(row<0)TextIn(i==0?"Mic Relay":Label(name),r,i==0?Aqua:Color.White,r.Width<P(76)?small:keyFont);
                            else
                            {
                                Mark(r,Allowed(name,row)&&(Mask(name)&(1<<row))==0);
                                if(name=="Mic" && row>0 && Allowed(name,row) && (Data.MicSends&(1<<row))==0)
                                    TextIn("Ⅱ",new(r.Right-P(17),r.Y,P(16),r.Height),C(0xffbe41),small);
                                else if(OutputOn() && !BusReady(row))
                                    TextIn("!",new(r.Right-P(16),r.Y,P(14),r.Height),C(0xffbe41),keyFont);
                                Add(r,Outputs[row]+" / "+name,()=>ToggleRoute(name,row));
                            }
                        }
                    }
                }
                Matrix(start,sideWidth,0,Outputs.Length);
            }

            if(!route)DrawSources(g,new Rectangle(3,lower,w-6,limit-lower),scale,normal,small);
            if(appHeight>0)
            {
                var pool=new Rectangle(4,bottom-gap-appHeight,w-8,appHeight);
                int appX=pool.X+P(86),appY=pool.Y+P(3);
                int appWidth=pool.Right-appX-3,chipHeight=pool.Height-P(3)*2;
                Accent(pool,Aqua,P(8),dragging && pool.Contains(pointer));
                drops.Add((pool,"Solo"));
                TextIn("Applications",new(pool.X+6,pool.Y,P(79),appHeight),Ink,small,true);
                var apps=Inputs.Where(c=>(c.Key.StartsWith("app:")||c.Key=="cinema") && Group(c)=="Solo")
                    .OrderBy(Alias,StringComparer.CurrentCultureIgnoreCase).ToArray();
                if(apps.Length==0)
                    TextIn(Inputs.Any(c=>c.Key.StartsWith("app:")||c.Key=="cinema")?"All apps assigned":"Play audio in a game or browser to see it here.",
                        new(appX+3,appY,appWidth-6,chipHeight),Dim,small,true);
                int across=Math.Clamp(appWidth/P(102),4,12),count=across;
                poolPage=Math.Clamp(poolPage,0,Math.Max(0,(apps.Length-1)/count));
                if(apps.Length>count)
                {
                    appWidth-=68;
                    Key(new(pool.Right-68,appY,32,chipHeight),"‹","Previous apps",()=>{poolPage--;Redraw();});
                    Key(new(pool.Right-34,appY,32,chipHeight),"›","Next apps",()=>{poolPage++;Redraw();});
                }
                int n=0;
                foreach(var app in apps.Skip(poolPage*count).Take(count))
                {
                    int colWidth=appWidth/across;
                    int ix=Array.IndexOf(Sources,Suggest(app.Key));
                    Chip(new(appX+n*colWidth,appY,colWidth-3,chipHeight),app,ix<0?Ink:Highlights[ix]);
                    n++;
                }
            }
            bool exclusive=feedState.StartsWith("Device in exclusive use",StringComparison.Ordinal);
            string warning=muteStatus!=""?muteStatus:midiOverflow?"MIDI overloaded · Sends muted · Reconnect MIDI":"";
            TextIn(warning!=""?warning:exclusive?"Device in exclusive use · Close the other audio app":Environment.TickCount64<expires?message:!route?health:MicHeld?"Mic muted · Use Unmute on the Mic strip for saved sends":wide?"":feedState,new(5,limit,w-10,h-limit),exclusive||warning!=""?C(0xffd080):Aqua,small,true);
            if(Focused && focus!=null && zones.FirstOrDefault(z=>z.Name==focus) is { } current)
            {
                // Preserve controller focus with light only, without a second outline.
                using var glow=new SolidBrush(Color.FromArgb(adjust?66:40,adjust?Color.Gold:Aqua));
                if(focus is not ("Listen Personal" or "Listen Audience"))g.FillRectangle(glow,current.R);
                using var marker=new SolidBrush(adjust?Color.Gold:Aqua);
                g.FillEllipse(marker,current.R.Left+1,current.R.Top+current.R.Height/2-2,4,4);
            }
            if(MovingStrip is string lifted)
            {
                var ghost=new Rectangle(Math.Clamp(pointer.X-45,0,w-90),Math.Clamp(pointer.Y-15,0,h-30),90,30);
                Box(ghost,C(0x103a40),Tint(lifted));
                TextIn(lifted,ghost,Ink,normal);
            }
            if(dragging && down?.App is string draggedKey && Inputs.FirstOrDefault(c=>c.Key==draggedKey) is { } held)
            {
                var ghost=new Rectangle(Math.Clamp(pointer.X-60,0,w-120),Math.Clamp(pointer.Y-30,0,h-24),120,24);
                Box(ghost,C(0x103a40),Aqua);TextIn(ShortName(held),ghost,Ink,small);
            }
        }
        private Zone? Hit(Point p)=>zones.LastOrDefault(z=>z.R.Contains(p));
        protected override void OnMouseDown(MouseEventArgs e)
        {
            if(e.Button!=MouseButtons.Left)return;
            Focus();down=Hit(e.Location);origin=pointer=e.Location;focus=down?.Name;adjust=false;
            Capture=down!=null;
            down?.Slide?.Invoke(pointer);
            Redraw();
        }
        protected override void OnMouseMove(MouseEventArgs e)
        {
            pointer=e.Location;
            if(down==null)return;
            if((down.App!=null || down.Name.StartsWith("Channel ")) && Math.Abs(pointer.X-origin.X)+Math.Abs(pointer.Y-origin.Y)>5)dragging=true;
            if(down.Slide!=null)down.Slide(pointer);
            else if(dragging)Redraw();
        }
        protected override void OnMouseCaptureChanged(EventArgs e)
        {
            if(!Capture){FlushLevels();down=null;dragging=false;Redraw();}
            base.OnMouseCaptureChanged(e);
        }
        protected override void OnMouseUp(MouseEventArgs e)
        {
            var z=down;bool moved=dragging;
            var moving=MovingStrip;
            if(z?.Slide!=null && pointer!=e.Location)z.Slide(e.Location);
            FlushLevels();
            Capture=false;down=null;dragging=false;
            if(z==null || e.Button!=MouseButtons.Left)return;
            if(moving!=null)MoveStrip(moving,e.Location);
            else if(moved && z.App!=null)
            {
                var target=drops.FirstOrDefault(d=>d.R.Contains(e.Location));
                if(target.Name!=null)Assign(z.App,target.Name);
            }
            else if(z.Slide==null && z.R.Contains(e.Location))z.Click();
            Redraw();
        }
        protected override void OnClick(EventArgs e)
        {
            if(down==null)(zones.FirstOrDefault(z=>z.Name==focus)??zones.FirstOrDefault())?.Click();
        }
        public bool Adjust(int direction)
        {
            var z=zones.FirstOrDefault(z=>z.Name==focus);
            if(z==null){focus=zones.FirstOrDefault()?.Name;Redraw();return true;}
            if(adjust && z.Slide!=null)
            {
                int inc=direction is 1 or 8?1:-1;
                bool master=z.Name.EndsWith("volume");
                bool audience=z.Name.Contains("audience",StringComparison.OrdinalIgnoreCase);
                string name=z.Name.Split(' ')[0];
                var member=master?Inputs.FirstOrDefault(c=>c.Key.StartsWith("master:")):Members(name).FirstOrDefault();
                float gain=member!=null && (master || !Studio(name))?meters.GetValueOrDefault(member.Key).Level:Data.Draft.GetValueOrDefault(name,.5f);
                if(audience)gain=Data.Draft.GetValueOrDefault(master?"Audience":name+".aud",master?1:gain);
                gain=Math.Clamp(gain+inc*.03f,0,1);
                if(master)z.Slide(new(z.R.Left+(int)(gain*z.R.Width),0));
                else Level(name,audience,gain);
                return true;
            }
            bool vertical=direction is 1 or 2;
            int sign=direction is 1 or 4?-1:1;
            int X(Rectangle r)=>r.Left+r.Width/2;
            int Y(Rectangle r)=>r.Top+r.Height/2;
            var next=zones.Select(a=>(a,dx:X(a.R)-X(z.R),dy:Y(a.R)-Y(z.R)))
                .Where(t=>(vertical?t.dy:t.dx)*sign>4)
                .OrderBy(t=>vertical?Math.Abs(t.dy)+Math.Abs(t.dx)*3:Math.Abs(t.dx)+Math.Abs(t.dy)*3).FirstOrDefault();
            if(next.a==null)return false;
            focus=next.a.Name;Redraw();return true;
        }
        protected override void OnKeyDown(KeyEventArgs e)
        {
            int d=e.KeyCode switch { Keys.Up=>1, Keys.Down=>2, Keys.Left=>4, Keys.Right=>8,_=>0 };
            if(d!=0 && Adjust(d)){e.Handled=true;return;}
            base.OnKeyDown(e);
        }
    }
}
