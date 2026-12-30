using WinXotic.Beacn;
using View = WinXotic.Beacn.View;
using Microsoft.Win32;
using System.Runtime.InteropServices;
namespace GHelper;
public partial class SettingsForm
{
    private sealed partial class MixDesk
    {
#if !MIXER_DESKTOP
        internal Action? ToggleDevice, Connections, RestPanel;
#endif
        int bank;
        float DialValue(string k)
        {
            float saved=Data.Draft.GetValueOrDefault(k,.5f);
            if(Studio(k))return saved;
            return Members(k).Where(m=>meters.ContainsKey(m.Key)).Select(m=>meters[m.Key].Level).DefaultIfEmpty(saved).Max();
        }
        internal Func<string,string[]> ActiveNames=_=>[];
        string Names(string channel)
        {
            var names=ActiveNames(channel);
            if(names.Length==0)return "";
            int start=(int)((Environment.TickCount64/2600)%((names.Length+2)/3))*3;
            return string.Join("\n",names.Skip(start).Take(3));
        }
        internal View Lcd()
        {
            var names=Strips;
            int pages=Math.Max(1,(names.Length+3)/4);
            bank=Math.Clamp(bank,0,pages-1);
            var slots=names.Skip(bank*4).Take(4).Select(k=>{
                int mode=Math.Clamp(Data.Modes.GetValueOrDefault(k),0,4);
                int scope=Scope(mode);
                return new Slot(Label(k),(int)MathF.Round(100*DialValue(k)),(int)MathF.Round(100*Data.Draft.GetValueOrDefault(k+".aud",.5f)),!Data.Unlinked.Contains(k),(Mask(k)&scope)==scope||k=="Mic"&&mode==0&&MicHeld,Tint(k).ToArgb()&0xffffff,mode,Data.Leds.GetValueOrDefault(k,0xff123c),Names(k));
            }).ToArray();
            return new(slots,bank,pages,audienceFocus);
        }
        internal void Dial(WinXotic.Beacn.Input action)
        {
            if(action.Key=="overflow"){HardwareCommand("usboverflow",0);return;}
            if(action.Key=="mix"){audienceFocus=!audienceFocus;Redraw();return;}
            var names=Strips;
            if(action.Key is "left" or "right"){bank=Math.Clamp(bank+(action.Key=="left"?-1:1),0,(names.Length-1)/4);return;}
            if(action.Index is <0 or >3 || bank*4+action.Index>=names.Length)return;
            var k=names[bank*4+action.Index];
            if(action.Key=="turn"){
                float v=audienceFocus?Data.Draft.GetValueOrDefault(k+".aud",.5f):DialValue(k);
                Level(k,audienceFocus,MathF.Round(v*100+action.Value)/100);
            }else if(action.Key=="dial"){
                TogglePair(Data,k,DialValue(k));Commit();Redraw();
            }else if(action.Key=="mute")ToggleMute(k,Data.Modes.GetValueOrDefault(k),true);
        }
    }
    [DllImport("user32.dll")]static extern IntPtr RegisterPowerSettingNotification(IntPtr h,ref Guid id,int flags);
    [DllImport("user32.dll")]static extern bool UnregisterPowerSettingNotification(IntPtr h);
    sealed class GateWindow : NativeWindow, IDisposable
    {
        readonly Controller controller;
        readonly IntPtr registration;
        internal GateWindow(Controller target){
            controller=target;
            CreateHandle(new CreateParams());
            Guid display=new("6FE69556-704A-47A0-8F24-C28D936FDA47");
            registration=RegisterPowerSettingNotification(Handle,ref display,0);
            SystemEvents.SessionSwitch+=Session;
        }
        void Session(object sender,SessionSwitchEventArgs e){
            if(e.Reason is SessionSwitchReason.SessionLock or SessionSwitchReason.SessionUnlock)
                controller.Gate(1,e.Reason==SessionSwitchReason.SessionLock);
        }
        protected override void WndProc(ref Message m){
            if(m.Msg==0x218){
                if(m.WParam==4)controller.Gate(2,true);
                if(m.WParam==7||m.WParam==18)controller.Gate(2,false);
                if(m.WParam==0x8013&&m.LParam!=0&&Marshal.ReadInt32(m.LParam,16)==4)
                    controller.Gate(4,Marshal.ReadInt32(m.LParam,20)==0);
            }
            base.WndProc(ref m);
        }
        public void Dispose(){SystemEvents.SessionSwitch-=Session;if(registration!=0)UnregisterPowerSettingNotification(registration);DestroyHandle();}
    }
#if !MIXER_DESKTOP
    private MixDesk? workspaceDesk;
    private WinXotic.Beacn.Controller? mixController;
    void ToggleBeacn(){
        bool off=!AppConfig.Is("mix_create_off");
        AppConfig.Set("mix_create_off",off?1:0);
        mixController?.Gate(8,off);
    }
#endif
    void BindBeacn(MixDesk primary){
        var desk=primary;
        var control=new Controller();
#if !MIXER_DESKTOP
        mixController=control;
        StartMixerDiscovery();
        control.Gate(8,AppConfig.Is("mix_create_off"));
#endif
        var gate=new GateWindow(control);
        var timer=new System.Windows.Forms.Timer{Interval=80};
        long next=0;
        string[] ActiveNames(string channel){
            if(channel=="Mic")return [];
            var names=new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            foreach(var c in desk.Inputs){
                if(c.Key.StartsWith("mic:")||c.Key.StartsWith("master:"))continue;
                if(desk.Snapshot().Groups.GetValueOrDefault(c.Key,c.Key=="cinema"?"Music":"Solo")!=channel)continue;
                if(!desk.Visible&&c.Key!="cinema")continue;
                names.Add(desk.Alias(c).Split(" · ")[0]);
            }
            if(!desk.Visible||names.Count==0)foreach(var key in feedKeys.Values){
                if(desk.Snapshot().Groups.GetValueOrDefault(key)!=channel)continue;
                string label=key.StartsWith("exe:")?Path.GetFileNameWithoutExtension(key[4..]):key.Split(':').Last();
                if(label.Length>0)names.Add(char.ToUpperInvariant(label[0])+label[1..]);
            }
            return names.ToArray();
        }
        int scheduled=0;
        void UpdatePanel(){
#if !MIXER_DESKTOP
            desk=workspaceDesk is {IsDisposed:false,Visible:true} w?w:primary;
#endif
            if(desk.IsDisposed||Disposing)return;
            desk.ActiveNames=ActiveNames;
            try{
                control.Drain(input=>{desk.Dial(input);next=0;});
                if(Environment.TickCount64>=next){
                    control.Publish(desk.Lcd());
                    next=Environment.TickCount64+65;
                }
            }catch(Exception ex){control.Report(ex.GetType().Name);}
        }
        control.Wake=()=>{
            if(Interlocked.Exchange(ref scheduled,1)!=0)return;
            try{BeginInvoke((Action)(()=>{Interlocked.Exchange(ref scheduled,0);UpdatePanel();}));}
            catch(InvalidOperationException){Interlocked.Exchange(ref scheduled,0);}
        };
        timer.Tick+=(_,_)=>{if(control.Online||next==0)UpdatePanel();};
        bool ended=false;
        void StopPanel(object? sender,EventArgs e){
            if(ended)return;
            ended=true;
            Application.ApplicationExit-=StopPanel;
            timer.Dispose();gate.Dispose();control.Dispose();
        }
        FormClosed+=StopPanel;
        Disposed+=StopPanel;
        Application.ApplicationExit+=StopPanel;
        timer.Start();control.Start();
    }
}
