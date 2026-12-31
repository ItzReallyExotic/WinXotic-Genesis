using GHelper.UI;
using System.Diagnostics;
using System.Text.Json;
using GHelper;

namespace GHelper
{
    public partial class SettingsForm:Form
    {
        [STAThread]
        static void Main(string[] args)
        {
            if(RunMixerDefaultsGuard(args))return;
            if(args.Contains("--panel-test") || args.Contains("--inspect") || args.Contains("--selftest")){LabTest(args);return;}
            if(RunAudioSetupWizard(args))return;
            bool startHidden=args.Contains("--tray",StringComparer.OrdinalIgnoreCase);
            if(Helpers.MixerLaunchGuard.UseExisting(startHidden))return;
            using var single=new Mutex(true,@"Local\WinXotic.Mixer.Desktop",out bool first);
            using var show=new EventWaitHandle(false,EventResetMode.AutoReset,@"Local\WinXotic.Mixer.Show");
            if(!first){if(!startHidden)show.Set();return;}
            ApplicationConfiguration.Initialize();
            using var window=new SettingsForm(startHidden);
            window.Shown+=(_,_)=>{
                var wait=ThreadPool.RegisterWaitForSingleObject(show,(_,_)=>{
                    try{window.BeginInvoke(window.RestoreMixer);}catch(InvalidOperationException){}
                },null,Timeout.Infinite,false);
                window.Disposed+=(_,_)=>wait.Unregister(null);
            };
            Application.Run(window);
        }
        private int mixerColumns;
        private bool mixerWide=>false;
        private void DockHud(Screen screen)=>Bounds=screen.WorkingArea;
        private int HudPixels(int n)=>n*DeviceDpi/96;
        private static readonly Color HudSurface=Color.FromArgb(10,21,45),HudText=Color.White,HudMuted=Color.LightSteelBlue,
            HudBackground=Color.FromArgb(5,12,29),HudBorder=Color.Cyan;
        private RButton CreateHudLink(string text,string name)=>new(){Text=text,AccessibleName=name,ForeColor=HudText};
        private Label CreateHudLabel(string text,int size,Color color)=>new(){Text=text,ForeColor=color,Font=new Font("Segoe UI",size),TextAlign=ContentAlignment.MiddleLeft};
        private void OpenCosmicTarget(string target)=>Process.Start(new ProcessStartInfo(target){UseShellExecute=true});
        public SettingsForm(bool startHidden=false)
        {
            Text="WinXotic Mixer";
            Icon=Icon.ExtractAssociatedIcon(Application.ExecutablePath);
            var area=Screen.PrimaryScreen!.WorkingArea;
            MinimumSize=new Size(720,630);
            StartPosition=FormStartPosition.CenterScreen;
            Size=new Size(Math.Min(area.Width,1240),Math.Min(area.Height,850));
            var panel=CreateAudioMixer();
            Controls.Add(panel);
            if(startHidden)Opacity=0;
            MixerChrome.Attach(this,panel,Text,QuitMixer,()=>board?.MixMenu(DesktopSettings));
            InitializeDesktopControls(panel);
            if(board!=null && Environment.GetCommandLineArgs().Contains("--mix-create")) BindBeacn(board);
            StartSystemWatch();
            // Some handheld shells force a maximized startup, overriding borderless bounds.
            Shown+=(_,_)=>BeginInvoke(()=>{
                if(!IsDisposed && WindowState==FormWindowState.Maximized)
                    WindowState=FormWindowState.Normal;
                if(startHidden && !IsDisposed){Hide();Opacity=1;}
            });
            FormClosing+=(_,e)=>{
                if(!quitting && preferences.TrayOnClose && e.CloseReason==CloseReason.UserClosing)
                {
                    e.Cancel=true;Hide();return;
                }
                EndSystemWatch(this,EventArgs.Empty);StopMicMonitor();StopVoice();StopFeeds();
            };
        }
    }
    internal static class AppConfig
    {
        private static readonly string Root=Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),"WinXotic Mixer");
        internal static string GetString(string key,string fallback)
        {
            try{return File.ReadAllText(Path.Combine(Root,key+".json"));}catch(IOException){return fallback;}
        }
        internal static bool Is(string key)=>GetString(key,"0")=="1";
        internal static void Set(string key,object value)
        {
            Directory.CreateDirectory(Root);
            string path=Path.Combine(Root,key+".json");
            File.WriteAllText(path+".tmp",value.ToString());File.Move(path+".tmp",path,true);
        }
    }
    internal static class Logger
    {
        internal static void WriteLine(string text)
        {
            Trace.WriteLine(text);
            if(!text.StartsWith("Creator") && !text.StartsWith("Opening creator") && !text.StartsWith("Mic filter"))return;
            try
            {
                var dir=Directory.CreateDirectory(Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),"WinXotic Mixer"));
                var log=Path.Combine(dir.FullName,"audio.log");
                if(File.Exists(log) && new FileInfo(log).Length>128000)File.WriteAllText(log,"");
                File.AppendAllText(log,DateTime.UtcNow.ToString("O")+" "+text+Environment.NewLine);
            } catch(IOException){} catch(UnauthorizedAccessException){}
        }
    }

}
namespace GHelper.UI
{
    internal interface IDirectionalControl {bool Adjust(int direction);}
    internal class RForm:Form
    {
        internal static readonly Color chartGrid=Color.SlateBlue,foreMain=Color.White;
        public RForm(){BackColor=Color.FromArgb(7,14,36);ForeColor=Color.White;StartPosition=FormStartPosition.CenterParent;
            FormBorderStyle=FormBorderStyle.FixedDialog;MaximizeBox=MinimizeBox=false;KeyPreview=true;
            KeyDown+=(_,e)=>{if(e.KeyCode==Keys.Escape)Close();};}
    }
    internal class RButton:Button
    {
        private bool on;
        [System.ComponentModel.DesignerSerializationVisibility(System.ComponentModel.DesignerSerializationVisibility.Hidden)]
        internal bool Activated {get=>on;set{if(on!=value){on=value;Invalidate();}}}
        public RButton(){FlatStyle=FlatStyle.Flat;FlatAppearance.BorderSize=0;DoubleBuffered=true;}
        internal static Color Shift(Color x,Color y,float w)=>Color.FromArgb(x.A,(int)(x.R+(y.R-x.R)*w),(int)(x.G+(y.G-x.G)*w),(int)(x.B+(y.B-x.B)*w));
        protected override void OnPaint(PaintEventArgs e)
        {
            HudDrawing.Surface(e.Graphics,ClientRectangle,7,Color.MidnightBlue,Color.Cyan,Activated || Focused,ClientRectangle.Contains(PointToClient(Cursor.Position)));
            TextRenderer.DrawText(e.Graphics,Text,Font,ClientRectangle,Enabled?Color.White:Color.SlateGray,TextFormatFlags.HorizontalCenter|TextFormatFlags.VerticalCenter|TextFormatFlags.EndEllipsis);
        }
    }
    internal class RComboBox:ComboBox
    {
        [System.ComponentModel.DesignerSerializationVisibility(System.ComponentModel.DesignerSerializationVisibility.Hidden)]
        internal Color ButtonColor {get=>BackColor;set=>BackColor=value;}
        [System.ComponentModel.DesignerSerializationVisibility(System.ComponentModel.DesignerSerializationVisibility.Hidden)]
        internal Color BorderColor {get;set;}
        public RComboBox(){FlatStyle=FlatStyle.Flat;BackColor=Color.MidnightBlue;ForeColor=Color.White;}
    }
    internal static class ScreenNavigation {public static DialogResult Show(Form owner,Form dialog)=>dialog.ShowDialog(owner);}
    internal static class ControllerNavigation {public static void FocusFirst(Control c)=>c.SelectNextControl(null,true,true,true,false);}
    internal static class CosmicTypography {internal static readonly Font Command=new("Segoe UI",10);}
}
