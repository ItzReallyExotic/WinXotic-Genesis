using System.Diagnostics;
namespace GHelper.UI
{
    internal static partial class ScreenNavigation
    {
        public static DialogResult Pick(Form owner,FileDialog picker)=>throw new Exception("No file picker");
    }
    static class ControlHelper { internal static void DrawGradientBorder(Graphics g,Rectangle r,Color c,float radius) => throw new NotSupportedException(); }
    class CosmicLabel : Label { }
}
namespace GHelper.Mode
{
    static class Modes
    {
        internal static Dictionary<int,string> GetDictonary()=>new(){{0,"Synthetic mode"}};
    }
}
namespace GHelper.Library
{
    record Game(string Path);
    record State(string Platform);
    class GameLibrary
    {
        public static int Imports;
        internal List<Game> Import(Game[] games) { Imports++; return [..games]; }
        internal State Get(string path)=>new("");
        internal void Save(string path, State state) => throw new Exception("Unexpected library write");
    }
    static class MediaDependencies { internal static bool Gameplay=>false; }
}
namespace GHelper
{
    static partial class AppConfig
    {
        public static int Get(string key,int fallback)=>int.TryParse(GetString(key,""),out var value) ? value : fallback;
        public static bool Is(string key)=>Get(key,0)==1;
        public static bool IsNotFalse(string key)=>Get(key,1)!=0;
        public static void Set(string key,int value)=>Set(key,value.ToString());
    }
}
namespace GHelper.Streaming
{
    sealed record PlayStationConsole(string Nickname,string Address,string Profile,int Presentation)
    {
        internal Library.Game ToLibraryGame()=>new("synthetic");
    }
    sealed class PlayStationSettingsPage : Form
    {
        internal PlayStationSettingsPage(string profile)=>throw new Exception("Registry access disabled");
    }
    sealed class PlayStationDeviceLease : IDisposable
    {
        internal PlayStationDeviceLease(bool stream)=>throw new Exception("Hardware disabled");
        public void Dispose() { }
    }
    static class PlayStationBackend
    {
        internal const string Version="Fixture",Release="about:blank";
        internal static string Client="synthetic";
        internal static string Find()=>Client;
        internal static bool IsManaged(string client)=>true;
        internal static bool IsClient(string path)=>false;
        internal static TaskCompletionSource<string[]>? Pending;
        internal static Task<string[]> RegisteredAsync(string client,string profile,CancellationToken token)
            =>Pending?.Task ?? Task.FromResult(new[]{"Alpha","Beta"});
        internal static string[] StreamArguments(string nickname,string address,string profile,int presentation)
            =>throw new Exception("No streaming in fixtures");
        internal static Process Start(string client,string[] args)=>throw new Exception("Client disabled");
        internal static Task<string> InstallAsync(CancellationToken token)=>throw new Exception("Install disabled");
        internal static Task<string> CheckStableReleaseAsync(CancellationToken token)=>throw new Exception("Network disabled");
    }
}
