using GHelper.UI;
using System.Runtime.InteropServices;
using System.Runtime.CompilerServices;

namespace GHelper;

internal sealed class MixerChrome : NativeWindow
{
    private static readonly ConditionalWeakTable<Form,MixerChrome> windows=new();
    private sealed class CaptionButton:Button
    {
        protected override bool ShowFocusCues=>false;
    }
    private readonly Form window;
    private readonly NotifyIcon tray;
    private readonly Button maximize;
    private bool maximized;
    private Rectangle saved;
    private bool fullscreen;
    [DllImport("user32.dll")] private static extern bool ReleaseCapture();
    [DllImport("user32.dll")] private static extern IntPtr SendMessage(IntPtr h,int msg,IntPtr w,IntPtr l);
    internal static void Attach(Form form,Control contents,string title,Action close,Action? settings=null)
    {
        contents.Dock=DockStyle.Fill;
        windows.Add(form,new MixerChrome(form,title,close,settings));
    }
    internal static void Toggle(Form form){if(windows.TryGetValue(form,out var chrome))chrome.Switch();}
    private MixerChrome(Form form,string title,Action close,Action? settings)
    {
        window=form;
        form.FormBorderStyle=FormBorderStyle.None;
        form.Padding=new Padding(6);
        form.BackColor=Color.FromArgb(5,11,30);
        form.KeyPreview=true;
        var header=new Panel {Dock=DockStyle.Top,Height=54,BackColor=form.BackColor};
        header.Paint+=(_,e)=>{
            var g=e.Graphics;
            HudDrawing.Surface(g,header.ClientRectangle,12,form.BackColor,Color.Cyan);
            HudDrawing.Icon(g,HudGlyph.Mixer,new(31,27),29,Color.Cyan);
            using var type=new Font("Segoe UI Semibold",15,FontStyle.Bold);
            TextRenderer.DrawText(g,title,type,new Rectangle(57,0,header.Width-(settings==null?206:294),54),Color.White,
                TextFormatFlags.VerticalCenter|TextFormatFlags.SingleLine|TextFormatFlags.EndEllipsis);
        };
        header.Resize+=(_,_)=>header.Invalidate();
        header.MouseDown+=(_,e)=>{
            if(e.Button!=MouseButtons.Left)return;
            if(e.Clicks==2){Maximize();return;}
            if(!fullscreen && !maximized){ReleaseCapture();SendMessage(form.Handle,0xA1,2,0);}
        };
        void Restore()
        {
            form.Show();form.WindowState=FormWindowState.Normal;
            if(fullscreen || maximized)form.Bounds=fullscreen?Screen.FromControl(form).Bounds:Screen.FromControl(form).WorkingArea;
            form.Activate();
        }
        var menu=new ContextMenuStrip();
        menu.Items.Add("Open WinXotic Mixer",null,(_,_)=>Restore());
        menu.Items.Add("Fullscreen / windowed",null,(_,_)=>{Restore();Switch();});
        if(settings!=null)menu.Items.Add("Settings and global hotkeys",null,(_,_)=>{Restore();settings();});
        menu.Items.Add(form is SettingsForm?"Quit WinXotic Mixer":"Dock in WinXotic",null,(_,_)=>close());
        tray=new NotifyIcon {Text=title,Icon=form.Icon??SystemIcons.Application,ContextMenuStrip=menu,Visible=true};
        tray.DoubleClick+=(_,_)=>Restore();
        Button Command(string label,int width,Action action)
        {
            var b=new CaptionButton {Text=label,AccessibleName=label,Width=width,Dock=DockStyle.Right,FlatStyle=FlatStyle.Flat,
                BackColor=Color.FromArgb(12,27,55),ForeColor=Color.Cyan,TabStop=false};
            b.FlatAppearance.BorderSize=0;b.FlatAppearance.MouseOverBackColor=Color.FromArgb(55,50,125);
            b.Click+=(_,_)=>action();
            header.Controls.Add(b);return b;
        }
        if(settings!=null)Command("Settings",88,settings);
        Button Caption(string glyph,string name,Action action)
        {
            var button=Command(glyph,46,action);
            button.Font=new Font("Segoe MDL2 Assets",10);
            button.AccessibleName=name;
            button.ForeColor=Color.White;
            button.BackColor=header.BackColor;
            button.FlatAppearance.MouseOverBackColor=name=="Close"?Color.FromArgb(196,43,28):Color.FromArgb(32,49,77);
            return button;
        }
        Caption("\uE921","Minimize",()=>form.WindowState=FormWindowState.Minimized);
        maximize=Caption("\uE922","Maximize",Maximize);
        Caption("\uE8BB","Close",form.Close);
        form.Controls.Add(header);
        header.SendToBack();
        form.KeyDown+=(_,e)=>{
            if(e.KeyCode==Keys.F11 || fullscreen && e.KeyCode==Keys.Escape){e.Handled=true;Switch();}
        };
        form.HandleCreated+=(_,_)=>AssignHandle(form.Handle);
        form.HandleDestroyed+=(_,_)=>ReleaseHandle();
        if(form.IsHandleCreated)AssignHandle(form.Handle);
        form.Disposed+=(_,_)=>{tray.Visible=false;tray.Dispose();menu.Dispose();windows.Remove(form);};
    }
    private void UpdateCaption()
    {
        maximize.Text=fullscreen||maximized?"\uE923":"\uE922";
        maximize.AccessibleName=fullscreen||maximized?"Restore":"Maximize";
    }
    private void Maximize()
    {
        if(fullscreen){fullscreen=false;maximized=false;window.Bounds=saved;}
        else
        {
            if(!maximized)saved=window.Bounds;
            maximized=!maximized;
            window.Bounds=maximized?Screen.FromControl(window).WorkingArea:saved;
        }
        UpdateCaption();
    }
    private void Switch()
    {
        if(window.WindowState!=FormWindowState.Normal)window.WindowState=FormWindowState.Normal;
        if(!fullscreen && !maximized)saved=window.Bounds;
        fullscreen=!fullscreen;
        window.Bounds=fullscreen?Screen.FromControl(window).Bounds:maximized?Screen.FromControl(window).WorkingArea:saved;
        UpdateCaption();
    }
    protected override void WndProc(ref Message m)
    {
        base.WndProc(ref m);
        if(m.Msg!=0x84 || fullscreen || maximized || m.Result!=1)return;
        var p=window.PointToClient(new Point((short)(long)m.LParam,(short)((long)m.LParam>>16)));
        int x=p.X<6?-1:p.X>=window.Width-6?1:0,y=p.Y<6?-1:p.Y>=window.Height-6?1:0;
        m.Result=(x,y) switch {(-1,-1)=>13,(1,-1)=>14,(-1,1)=>16,(1,1)=>17,(-1,0)=>10,(1,0)=>11,(0,-1)=>12,(0,1)=>15,_=>1};
    }
}
