using GHelper.Display;
using static GHelper.Display.DisplayNative;
using static GHelper.Display.CosmicDisplayModes;

void Check(bool ok,string name) {
    if (!ok) throw new Exception(name);
    Console.WriteLine("PASS " + name);
}
const string device = "Internal";
var requested = new Resolution(1280,720);
Task<string?> Save() => SaveResolutionAsync(device,requested);
Reset();
Lag = 3;
Normalize = true;
Check(await Save() == null && Writes == 1 && Active.dmDisplayFrequency == 119, "one selection, delayed readback, normalized refresh");
GetResolutions(device, out var current);
Check(current == requested && Saved.dmPelsWidth == 1280, "reopen shows requested resolution");
Check(await Save() == null && Writes == 1, "no duplicate write");
Reset();
Check(await SaveResolutionAsync(device,new(1920,1080)) == null && Writes == 0,"already active");
Check(await SaveResolutionAsync(device,new(4000,2000)) != null && Writes == 0,"unsupported resolution");
Reject = true;
Check(await Save() != null && Writes == 0,"failed mode test");
Reset();
FailWrite = true;
Check((await Save())?.Contains("restored") == true && Active.dmPelsWidth == 1920 && Saved.dmPelsWidth == 1920,"failed save rolls back");
Reset();
Active = new(1600,900,60);
DropSave = true;
Check((await Save())?.Contains("restored") == true && Active.dmPelsWidth == 1600 && Saved.dmPelsWidth == 1920, "stale registry restores temporary and saved modes separately");
Reset();
DropActive = true;
Check((await Save())?.Contains("restored") == true && Saved.dmPelsWidth == 1920, "stale display rolls back");
Reset();
Unreadable = true;
Check(await Save() != null && Writes == 0,"unavailable screen");
Reset();
NoRegistry = true;
Check(await Save() == null && Active.dmPelsWidth == 1280 && Saved.dmPelsWidth == 1280,"driver without registry query");
Reset();
NoRegistry = true;
Active = new(1280,720,120);
Check(await Save() == null && Writes == 1 && Saved.dmPelsWidth == 1280,"persist already active temporary mode without registry readback");
Reset();
NoRegistry = true;
Active = new(1600,900,60);
FailWrite = true;
DropSave = true;
Check((await Save())?.Contains("unconfirmed") == true && Active.dmPelsWidth == 1600 && Saved.dmPelsWidth == 1920 && PersistWrites == 1,"unknown desktop setting never overwritten by rollback");
Reset();
DropSave = true;
FailRestore = true;
Check((await Save())?.Contains("unconfirmed") == true,"failed rollback reported accurately");

namespace GHelper.Display {
    static class Logger { public static void WriteLine(string text) => Console.WriteLine(text); }
    static class ScreenNative {
        public const int ENUM_CURRENT_SETTINGS = -1;
        public static DEVMODE CreateDevmode() => default;
        public static int GetRefreshRate(string device) => Active.dmDisplayFrequency;
    }
    static class DisplayNative {
        public struct DEVMODE(int w,int h,int hz) {
            public int dmPelsWidth=w,dmPelsHeight=h,dmDisplayFrequency=hz,dmDisplayOrientation=0,dmBitsPerPel=32,dmFields=0;
        }
        public enum DisplaySettingsFlags { CDS_UPDATEREGISTRY=1,CDS_TEST=2 }
        public static int Lag,Writes,PersistWrites;
        public static bool Normalize,Reject,FailWrite,DropSave,DropActive,Unreadable,NoRegistry,FailRestore;
        public static DEVMODE Active,Saved;
        public static void Reset(){
            Active=Saved=new(1920,1080,120);
            Lag=Writes=PersistWrites=0;
            Normalize=Reject=FailWrite=DropSave=DropActive=Unreadable=NoRegistry=FailRestore=false;
        }
        public static int EnumDisplaySettingsEx(string d,int index,ref DEVMODE mode) {
            if(d!="Internal")throw new Exception("wrong monitor");
            if(Unreadable || index>2 || (NoRegistry && index==-2))return 0;
            mode=index switch{
                -1 => Writes>0 && Lag-->0 ? new(1920,1080,120):Active,
                -2 => Saved, 0 => new(1920,1080,120), 1=>new(1280,720,60), _=>new(1280,720,120)
            };
            return 1;
        }
        public static int ChangeDisplaySettingsEx(string d,ref DEVMODE m,IntPtr h,DisplaySettingsFlags flags,IntPtr p) {
            if(d!="Internal")throw new Exception("wrong monitor");
            if(flags==DisplaySettingsFlags.CDS_TEST)return Reject ? -2:0;
            Writes++;
            if(flags==DisplaySettingsFlags.CDS_UPDATEREGISTRY)PersistWrites++;
            if(Writes>1 && FailRestore)return 0;
            if(Writes==1 && Normalize)m.dmDisplayFrequency--;
            if(flags==DisplaySettingsFlags.CDS_UPDATEREGISTRY && !DropSave)Saved=m;
            if(!DropActive)Active=m;
            return Writes==1 && FailWrite ? -1:0;
        }
    }
}
