// No real game pause, gamepad input, app preferences, hardware or telemetry.
namespace GHelper
{
    static class LosslessScalingHotkey {internal record struct Chord(Keys Key);}
    static class AppConfig {internal const string AntiCheatMode=""; internal static bool Is(string key)=>false;}
    static class Logger {internal static void WriteLine(string text){}}
    static class WinXoticHealth {internal static void Report(string area,string status,string text){}}
    static class Program
    {
        internal static readonly Services toast=new();
        internal static Services? hardwareOverlay=>null;
        internal static Services? SideHubVisibility=>null;
    }
    sealed class Services
    {
        internal void RunToast(string message){}
        internal void SyncState(string tag){}
        internal void StopOverlay(){}
    }
}
namespace GHelper.Library
{
    static class LibraryGamepad
    {
        internal const ushort Back=0x2000;
        internal static ushort Buttons;
        internal static int Reads;
        internal static ushort Read(){Reads++;return Buttons;}
        internal static bool TryBack(ushort buttons)=>(buttons&Back)!=0;
    }
    sealed class RecentTrailerShelf
    {
        internal void SelectForAudio(PictureBox? box,string source){}
        internal void ClearAudioFocus(){}
    }
    static class PadBridge
    {
        internal static bool Menu{get;set;}
        internal static bool MenuReady{get;set;}=true;
    }
    static class PadTopology {internal static bool InteractiveHub(bool visible,bool minimized)=>visible && !minimized;}
    sealed class QuickResumeSession
    {
        internal static QuickResumeSession? Current=>null;
        internal int GameId=>0;
        internal bool PauseOnHub{get;set;}
        internal bool Suspended=>false;
        internal Task SuspendAsync()=>Task.CompletedTask;
        internal void Resume(){}
    }
}
namespace GHelper.UI
{
    static class ScreenNavigation
    {
        internal static void DismissOwnedRoutes(Form form){}
        internal static bool CloseDropdown(Control root)=>false;
        internal static bool HasChildRoute(Form surface)=>false;
        internal static bool PassiveHudAcceptsInput(Form surface)=>
            surface is SettingsForm {PassiveOverlay:true,Visible:true,Enabled:true};
        internal static bool CanHandleBack(Form surface)=>surface.Visible && surface.Enabled &&
            (surface.ContainsFocus || PassiveHudAcceptsInput(surface));
        internal static Control? FocusedWithin(Control root)
        {
            if(root.Focused)return root;
            foreach(Control child in root.Controls)
                if(child.ContainsFocus)return FocusedWithin(child);
            return null;
        }
    }
    sealed class HudSidebarButton:Button {}
    sealed class BrowsePathField:TextBox {internal void Browse(){}}
    sealed class Slider:Control {internal void Nudge(int delta){}}
}
