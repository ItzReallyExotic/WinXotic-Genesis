using System.Runtime.InteropServices;
using GHelper.Library;
using GHelper.UI;

namespace GHelper;

public partial class SettingsForm
{
    [DllImport("user32.dll")] private static extern nint WindowFromPoint(Point point);
    [DllImport("user32.dll")] private static extern bool GetKeyboardState([Out] byte[] keys);
    [DllImport("user32.dll")] private static extern bool SetKeyboardState(byte[] keys);

    // Send native button messages on the isolated test desktop only. WinForms
    // checks both the UI thread button state and the window under the release.
    private static void MouseClickShot(Button shot,bool inside,Action? afterPress=null)
    {
        Point center=new(shot.Width/2,shot.Height/2);
        Check(WindowFromPoint(shot.PointToScreen(center))==shot.Handle,"Screenshot button obscured");
        nint xy=(center.Y<<16)|center.X;
        var original=new byte[256];
        Check(GetKeyboardState(original),"read isolated keyboard state");
        try{
            var state=(byte[])original.Clone();
            state[1]=0x80;
            Check(SetKeyboardState(state),"set isolated left-button state");
            SendMessage(shot.Handle,0x201,1,xy);
            afterPress?.Invoke();
            state[1]=0;
            Check(SetKeyboardState(state),"release isolated left-button state");
            SendMessage(shot.Handle,0x202,0,inside?xy:-1);
        }finally{SetKeyboardState(original);}
    }

    private void TestPolling(Form desktop,nint simulatedGame)
    {
        using var panel=new Panel{Dock=DockStyle.Fill};
        hudViewport=panel;
        Controls.Add(panel);
        int a=0,b=0,backs=0;
        using var first=new Button{Text="First",TabIndex=0,Bounds=new(10,10,140,44)};
        using var second=new Button{Text="Second",TabIndex=1,Bounds=new(10,70,140,44)};
        first.Click+=(_,_)=>a++;
        second.Click+=(_,_)=>b++;
        panel.Controls.AddRange([first,second]);
        backHudPage=()=>++backs==1;
        moveRecentGameFocus=(_,_)=>false;
        InitializeHudController();
        SetActiveWindow(desktop.Handle);
        hudInputForeground=()=>simulatedGame;
        const ushort accept=0x1000,down=2,up=1;
        void Pump(ushort input,int duration=125)
        {
            LibraryGamepad.Buttons=input;
            long end=Environment.TickCount64+duration;
            do{
                Application.DoEvents();
                Thread.Sleep(5);
            }while(Environment.TickCount64<end);
            Check(GetActiveWindow()==desktop.Handle && !ContainsFocus,"polling stole activation");
        }
        void Press(ushort input){Pump(input);Pump(0);}

        LibraryGamepad.Buttons=accept;
        PrepareHudShow(true);
        Show();
        int reads=LibraryGamepad.Reads;
        Pump(accept,260);
        Check(hudControllerTimer?.Enabled==true && LibraryGamepad.Reads>reads,"passive timer stopped");
        Check(a+b==0 && backs==0,"held A activated on open");
        Pump(0);
        Pump(accept,270);
        Check(a==1 && b==0,"A failed or repeated while held");
        Pump(0);
        Press(down);
        Press(accept);
        Check(a==1 && b==1,"Down + A did not activate second");
        Press(up);
        Press(accept);
        Check(a==2 && b==1,"Up + A did not return to first");
        Console.WriteLine("PASS passive timer, held A, neutral, Down/Up + A without activation");
        using var rail=new HudSidebarButton{Text="Settings",TabIndex=5,Bounds=new(200,10,72,40)};
        Controls.Add(rail);
        int railClicks=0;
        rail.Click+=(_,_)=>railClicks++;
        padRailTarget=()=>rail;
        PadBridge.MenuReady=false;
        Press(0x100);
        Check(padSelection==rail && padOutline.Handle==rail.Handle,"LB did not select rail");
        Press(accept);
        Check(railClicks==1,"rail activation failed");
        Press(0x200);
        Check(padSelection==first && padOutline.Handle==first.Handle,"RB did not return to viewport");
        rail.Visible=false;
        Console.WriteLine("PASS shared LB rail, A, RB viewport and selection outline");
        Pump(accept);
        PadBridge.MenuReady=true;
        Pump(accept);
        Check(a+b==4,"shared pad ignored A or repeated it on exclusive handover");
        Pump(0);
        Console.WriteLine("PASS shared input and held-button handover");
        Pump(LibraryGamepad.Back,240);
        Check(backs==1 && Visible,"held Back repeated or dismissed early");
        Pump(0);
        Press(LibraryGamepad.Back);
        Check(padSelection==null && padOutline.Handle==0,"hidden outline retained");
        Check(backs==2 && !Visible && !PadBridge.Menu && hudControllerTimer?.Enabled==false,"second Back did not release");
        int stopped=LibraryGamepad.Reads;
        Pump(accept);
        Check(LibraryGamepad.Reads==stopped && a+b==4,"hidden polling leaked");
        PrepareHudShow(true);
        Show();
        Pump(accept);
        Check(a+b==4,"held A activated on reopen");
        Pump(0);
        Press(accept);
        Check(a==4 && b==1,"reopen selection or rearm failed");
        HideAll();
        Console.WriteLine("PASS Back, stop, reopen, held input and rearm");
        first.Visible=second.Visible=false;
        ClientSize=new Size(520,650);
        // WindowFromPoint needs a hittable button on this private desktop.
        Location=new Point(10,10);
        SetActiveWindow(desktop.Handle);
        int shots=0;
        bool savedAudio=false;
        Func<Action>? prepare=null;
        using var capture=new CaptureStudio(()=>simulatedGame,()=>{if(prepare==null)shots++;else prepare()();},()=>{},()=>{},()=>[],
            saveAudio:choice=>savedAudio=choice){Dock=DockStyle.Fill};
        capture.CanPreview=()=>true;
        panel.Controls.Add(capture);
        PadBridge.MenuReady=false;
        LibraryGamepad.Buttons=0;
        PrepareHudShow(true);
        Show();
        Pump(0);
        Check(!capture.IncludeAudio,"shared pad auto-enabled game audio");
        Press(down);
        Press(accept);
        Check(capture.IncludeAudio && savedAudio && capture.Pinned==0,"shared Down + A failed to save On without pinning");
        Press(accept);
        Check(!capture.IncludeAudio && !savedAudio && capture.Pinned==0,"shared A failed to save Off without pinning");
        var shot=capture.Controls.OfType<Button>().Single(button=>button.Text=="Screenshot");
        var position=shot.PointToScreen(new Point(10,10));
        nint point=(position.Y<<16)|(position.X&65535);
        SendMessage(shot.Handle,0x246,2,point);
        SendMessage(shot.Handle,0x247,2,point);
        Check(shots==1,"touch screenshot action");
        for(int i=0;i<5 && padSelection?.Top<shot.Top;i++)Press(down);
        for(int i=0;i<3 && padSelection!=shot;i++)Press(4);
        Check(padSelection==shot,"pad screenshot unreachable");
        Press(accept);
        Check(shots==2,"pad screenshot action");
        Console.WriteLine("PASS touch and shared pad invoke Screenshot exactly once");
        capture.Pin(simulatedGame);
        Check(capture.Pinned==simulatedGame,"mock game pin lost before native mouse test");
        MouseClickShot(shot,false);
        Check(shots==2,"outside mouse release invoked screenshot");
        MouseClickShot(shot,true);
        Check(shots==3,"native left click did not invoke screenshot exactly once");
        Check(GetActiveWindow()==desktop.Handle && !ContainsFocus,"native click took focus");
        Pump(accept,260);
        Check(shots==4 && capture.Pinned==simulatedGame,"held A missed, repeated or changed source");
        Pump(0);
        Check(padSelection==shot && padOutline.Handle==shot.Handle,"Screenshot selection lost");
        Console.WriteLine("PASS native Screenshot, canceled mouse release, held A and passive foreground");
        // Keep the capture page deliberately scrolled and another tile selected.
        // A native click must not change either, even if the game target changes.
        capture.Dock=DockStyle.None;
        capture.Bounds=new Rectangle(0,60,475,560);
        panel.AutoScroll=true;
        panel.AutoScrollMinSize=new Size(0,ClientSize.Height+120);
        var selected=capture.Controls.OfType<Button>().Single(button=>button.Text=="Record game");
        SelectHudPad(selected);
        panel.AutoScrollPosition=new Point(0,44);
        Pump(0);
        var scroll=panel.AutoScrollPosition;
        var bounds=Bounds;
        var pageBounds=capture.Bounds;
        Check(scroll.Y<0 && padSelection==selected,"scrolled capture fixture not ready");
        int fixtureId=1,prepared=0;
        var delivered=new List<int>();
        prepare=capture.PrepareScreenshot=()=>{
            int atPress=fixtureId;
            prepared++;
            return ()=>{
                delivered.Add(atPress);
                // Simulate the UI callbacks without capturing pixels or saving files.
                capture.ScreenshotNotice(atPress switch{
                    0=>"No game available",-1=>"Could not save screenshot",_=>"Saved test shot"
                },atPress>0);
            };
        };
        void Stable(string step)
        {
            Application.DoEvents();
            Check(Visible && PassiveOverlay && Bounds==bounds,step+": form moved or hidden");
            Check(hudViewport==panel && panel.Visible && capture.Visible && capture.Parent==panel &&
                capture.Bounds==pageBounds && !first.Visible && !second.Visible,step+": capture page changed");
            Check(panel.AutoScrollPosition==scroll && padSelection==selected &&
                padOutline.Handle==selected.Handle,step+": scroll or selection changed");
            Check(GetActiveWindow()==desktop.Handle && !ContainsFocus && hudInputForeground()==simulatedGame &&
                capture.Pinned==simulatedGame && !shot.Capture,step+": lost foreground, pin or capture release");
        }
        MouseClickShot(shot,true,()=>{Check(prepared==1 && delivered.Count==0,"must prepare on mouse down");fixtureId=2;});
        Check(delivered.SequenceEqual([1]),"mouse release recaptured a different game");
        Stable("switched game");
        for(int i=0;i<3;i++){
            MouseClickShot(shot,true);
            Stable("repeat");
        }
        Check(delivered.SequenceEqual([1,2,2,2]),"repeated click callback count");
        MouseClickShot(shot,false,()=>fixtureId=3);
        SendMessage(shot.Handle,0x202,0,0x50005);
        Check(delivered.Count==4,"canceled action was replayed");
        Stable("canceled mouse");
        fixtureId=0;
        MouseClickShot(shot,true,()=>fixtureId=4);
        Check(delivered.Count==5 && delivered[^1]==0,"no-target press redirected");
        Stable("no target");
        fixtureId=-1;
        MouseClickShot(shot,true);
        Check(delivered.Count==6 && delivered[^1]==-1,"failure callback skipped");
        Stable("failed save");
        fixtureId=5;
        var center=shot.PointToScreen(new Point(10,10));
        nint screenPoint=(center.Y<<16)|(center.X&65535);
        SendMessage(shot.Handle,0x246,3,screenPoint);
        fixtureId=6;
        SendMessage(shot.Handle,0x247,3,screenPoint);
        Check(delivered.Count==7 && delivered[^1]==5,"pointer release recaptured a different game");
        Stable("touch switch");
        SendMessage(shot.Handle,0x246,4,screenPoint);
        SendMessage(shot.Handle,0x24c,4,screenPoint);
        SendMessage(shot.Handle,0x247,4,screenPoint);
        Check(delivered.Count==7 && prepared==9 && shots==4,"pointer cancel replayed or bypassed prepared action");
        Stable("canceled touch");
        Console.WriteLine("PASS mouse and touch bind the press target across switches, repeat, cancellation, missing game and failed save");
        Console.WriteLine("PASS passive foreground, form bounds, capture page, scroll, selection and pinned game remain stable");
        SelectHudPad(shot);
        Press(accept);
        Check(delivered.Count==8 && delivered[^1]==6 && prepared==10 && shots==4 &&
            capture.Pinned==simulatedGame && padSelection==shot,"controller reused a canceled target");
        Console.WriteLine("PASS controller prepares the current game once after canceled pointer input");
        Press(LibraryGamepad.Back);
        Check(!Visible && !PadBridge.Menu && hudControllerTimer?.Enabled==false,"shared Back failed");
        Console.WriteLine("PASS shared pad navigation and A on Capture Game audio, then Back");
        PadBridge.MenuReady=true;
        hudInputForeground=HudGetForegroundWindow;
    }
}
