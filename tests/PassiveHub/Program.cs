using System.Runtime.InteropServices;
using GHelper.UI;

namespace GHelper;

public partial class SettingsForm : Form
{
    [DllImport("user32.dll",EntryPoint="GetWindowLongW")]
    private static extern int GetWindowLong(nint hwnd,int index);
    [DllImport("user32.dll")] private static extern nint GetActiveWindow();
    [DllImport("user32.dll")] private static extern nint SendMessage(nint h,int message,nint w,nint l);
    [DllImport("user32.dll")] private static extern nint SetActiveWindow(nint hwnd);
    private Func<bool>? backHudPage;
    private Library.RecentTrailerShelf? recentShelf=null;
    private Panel? hudViewport;
    private void OpenGameTools()=>throw new InvalidOperationException("Unexpected X");
    private void HideAll(){Hide();ExitPassiveOverlay();}
    private int menuCap=0,consoleHomeGeneration,consoleHomeOpeningGeneration;
    private readonly CancellationTokenSource? consoleHomeOpenCancel=null;
    private Form? consoleHome {get;set;}
    private void ReleaseMenuCap()=>menuCap=0;

    private static int registeredPid;
    private static bool RecognizedGame(string image,int pid)=>pid==registeredPid && image.Equals(Environment.ProcessPath,StringComparison.OrdinalIgnoreCase);
    [DllImport("user32.dll",SetLastError=true,CharSet=CharSet.Unicode)]
    private static extern nint CreateDesktop(string name,nint device,nint mode,int flags,int access,nint security);
    [DllImport("user32.dll",SetLastError=true)] private static extern bool SetThreadDesktop(nint desktop);
    private static void Isolate(string name){
        var desktop=CreateDesktop(name,0,0,0,0x01ff,0);
        if(desktop==0 || !SetThreadDesktop(desktop))throw new System.ComponentModel.Win32Exception();
        // Never switch the input desktop. This process exits on its own isolated thread.
    }

    internal void Cycle(bool passive,Form desktop,nint simulatedGame)
    {
        bool protect=ProtectHudWindow(passive?simulatedGame:desktop.Handle);
        Check(protect==passive,"game classification");
        hudInputForeground=passive?()=>simulatedGame:HudGetForegroundWindow;
        PrepareHudShow(protect);
        Show();
        Application.DoEvents();
        const int mask=WsExNoActivate|WsExToolWindow;
        Check(Visible && PassiveOverlay==passive && ShowWithoutActivation==passive,"mode");
        Check((GetWindowLong(Handle,GwlExStyle)&mask)==(passive?mask:0),"window styles");
        Check(Library.PadBridge.Menu,"pad ownership");
        if(passive){
            RestoreHudForeground(); // must be a no-op
            Check(!ContainsFocus && GetActiveWindow()==desktop.Handle,"passive Hub stole activation");
        }else{
            Check(ContainsFocus && GetActiveWindow()==Handle,"normal Hub cannot take focus");
        }
        int calls=0;
        using var action=new Button{Text="Select"};
        action.Click+=(_,_)=>calls++;
        Controls.Add(action);
        Check(ControllerNavigation.Activate(action,this) && calls==1,"action unavailable");
        if(passive){
            Check(GetActiveWindow()==desktop.Handle,"activation changed after action");
            SendMessage(action.Handle,0x201,1,0x50005);
            SendMessage(action.Handle,0x202,0,0x50005);
            Check(GetActiveWindow()==desktop.Handle,"button press stole activation");
        }
        bool available=false,saved=false;
        int requests=0,writes=0;
        using var studio=new CaptureStudio(()=>{requests++;return available?simulatedGame:0;},()=>{},()=>{},()=>{},()=>[],
            savedAudio:saved,saveAudio:value=>{writes++;saved=value;})
            {Size=new Size(520,650)};
        studio.CanPreview=()=>available;
        Controls.Add(studio);
        studio.BringToFront();
        var audio=studio.Controls.OfType<Button>().Single(b=>b.Text=="Game audio · Off");
        var pos=audio.PointToScreen(new Point(10,10));
        nint xy=(pos.Y<<16)|(pos.X&65535);
        void Tap(bool cancel){
            SendMessage(audio.Handle,0x246,1,xy);
            SendMessage(audio.Handle,cancel?0x24c:0x247,1,xy);
        }
        audio.PerformClick();
        Check(studio.IncludeAudio && saved && requests==0 && studio.Pinned==0,"no-game opt-in attempted capture");
        audio.PerformClick();
        Check(!studio.IncludeAudio && !saved && requests==0 && writes==2,"no-game opt-out not saved");
        available=true;
        Tap(true);
        Check(!studio.IncludeAudio && writes==2,"canceled gesture armed audio");
        Tap(false);
        Check(studio.IncludeAudio && audio.Text=="Game audio · On","touch did not enable audio");
        if(passive)Check(GetActiveWindow()==desktop.Handle,"audio tap stole focus");
        Tap(false);
        Check(!studio.IncludeAudio,"touch did not disable audio");
        Check(ControllerNavigation.Activate(audio,this) && studio.IncludeAudio,"controller did not enable audio");
        Check(saved && requests==0 && studio.Pinned==0 && writes==5,"changing preference started preview");
        studio.Pin(simulatedGame);
        studio.Recording(()=>true,()=>true);
        Tap(false);
        Check(!audio.Enabled && studio.IncludeAudio,"recording option changed mid-session");
        studio.Recording(null);
        Check(audio.Enabled && studio.IncludeAudio && saved && writes==5,"recording completion cleared preference");
        available=false;
        studio.Pin(simulatedGame);
        Check(studio.Pinned==0 && studio.IncludeAudio && saved,"route loss cleared preference");
        available=true;
        nint stale;
        using(var ended=new Form())stale=ended.Handle;
        studio.Pin(stale);
        Check(studio.Pinned==0 && studio.IncludeAudio && saved,"closed source cleared preference");
        studio.Visible=false;
        studio.Visible=true;
        Check(studio.IncludeAudio && saved && writes==5,"hide/reopen changed preference");
        using(var restored=new CaptureStudio(()=>0,()=>{},()=>{},()=>{},()=>[],savedAudio:saved))
            Check(restored.IncludeAudio && restored.Pinned==0,"new panel failed to restore On");
        SendMessage(audio.Handle,0xf5,0,0);
        Check(!studio.IncludeAudio && !saved && writes==6,"native button click did not save Off");
        if(passive)Check(GetActiveWindow()==desktop.Handle,"native click took activation");
        studio.Recording(()=>true,()=>false);
        studio.Recording(null);
        studio.Visible=false;
        using(var restored=new CaptureStudio(()=>0,()=>{},()=>{},()=>{},()=>[],savedAudio:saved))
            Check(!restored.IncludeAudio && !studio.IncludeAudio && writes==6,"new panel failed to restore Off");
        Hide();
        ExitPassiveOverlay();
        Application.DoEvents();
        Check(!Library.PadBridge.Menu,"menu input still held");
        Check(!Visible && !PassiveOverlay && hudFocusGuard==0 && !ShowWithoutActivation,"close reset");
        Check((GetWindowLong(Handle,GwlExStyle)&mask)==0,"styles persisted");
    }

    private static void Check(bool ok,string name)
    {
        if(!ok)throw new InvalidOperationException(name);
    }

    static void Main(string[] args)
    {
        string name=args.Length==0?"PassiveHub-"+Guid.NewGuid().ToString("N"):args[0];
        Isolate(name);
        Application.SetHighDpiMode(HighDpiMode.DpiUnaware);
        if(args.Length>0){
            using var fake=new Form{ShowInTaskbar=false};
            fake.Show();
            using var fullscreen=new Form{FormBorderStyle=FormBorderStyle.None,ShowInTaskbar=false,
                StartPosition=FormStartPosition.Manual,Bounds=Screen.FromControl(fake).Bounds};
            fullscreen.Show();
            Console.WriteLine(fake.Handle.ToInt64());
            Console.WriteLine(fullscreen.Handle.ToInt64());
            Console.Out.Flush();
            var stop=Task.Run(Console.ReadLine);
            var deadline=Environment.TickCount64+45000;
            while(!stop.IsCompleted && Environment.TickCount64<deadline){Application.DoEvents();Thread.Sleep(10);}
            return;
        }
        using var child=System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo(Environment.ProcessPath!,name){
            RedirectStandardInput=true,RedirectStandardOutput=true,UseShellExecute=false,CreateNoWindow=true})!;
        var simulatedGame=(nint)long.Parse(child.StandardOutput.ReadLine()!);
        nint fullscreenHandle=(nint)long.Parse(child.StandardOutput.ReadLine()!);
        Check(ProtectHudWindow(fullscreenHandle),"fullscreen fallback missing");
        Console.WriteLine("PASS fullscreen fallback for an unlisted window");
        Check(!ProtectHudWindow(simulatedGame) && !ProtectHudWindow(0),"ordinary desktop classified as game");
        registeredPid=child.Id;
        Check(LosslessScalingTarget.Inspect(simulatedGame)?.Pid==registeredPid,"synthetic game missing");
        using var desktop=new Form{ShowInTaskbar=false,StartPosition=FormStartPosition.Manual,Location=new(-15000,-15000)};
        using var hub=new SettingsForm{ShowInTaskbar=false,StartPosition=FormStartPosition.Manual,Location=new(-15000,-15000)};
        desktop.Show();
        _=hub.Handle;
        hub.InitializeHudOverlayGuard();
        for(int i=0;i<16;i++){
            SetActiveWindow(desktop.Handle);
            Application.DoEvents();
            Check(GetActiveWindow()==desktop.Handle,"synthetic foreground missing");
            hub.Cycle(true,desktop,simulatedGame);
            hub.Cycle(false,desktop,simulatedGame);
        }
        Console.WriteLine("PASS 16 passive + 16 interactive cycles, styles, activation, command and reset");
        hub.hudInputForeground=()=>simulatedGame;
        hub.PrepareHudShow(true);
        hub.Show();
        hub.TakeHudControl();
        Check(!hub.PassiveOverlay && Library.PadBridge.Menu && GetActiveWindow()==hub.Handle &&
            hub.hudFocusGuard==0, "explicit control transfer failed");
        hub.Hide();
        Check(!Library.PadBridge.Menu,"promoted input left active");
        Console.WriteLine("PASS explicit focus transfer and release");
        Console.WriteLine("PASS saved audio On/Off, no game, no implicit pin, recording, source loss, hide and restore");
        hub.hudInputForeground=()=>simulatedGame;
        hub.PrepareHudShow(true);
        hub.Show();
        hub.ResetHudAfterFailure();
        Check(!hub.Visible && !hub.PassiveOverlay,"failure did not clear passive mode");
        Console.WriteLine("PASS recovery clears passive mode");
        hub.TestPolling(desktop,simulatedGame);
        child.StandardInput.Close();
        Check(child.WaitForExit(3000),"fixture shutdown");
        Check(!ProtectHudWindow(simulatedGame) && !ProtectHudWindow(fullscreenHandle),"closed game still protected");
        Console.WriteLine("PASS closed windows rejected");
    }
}
