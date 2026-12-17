namespace GHelper.UI {}
namespace GHelper.Library
{
    enum LibraryActionKind { Executable, Shortcut, Storefront, Emulator }
    record LibraryAction(string Name,LibraryActionKind Kind,string Target,string Arguments="",string WorkingDirectory="",string Rom="");
    static class CosmicArtwork { public enum Kind { Cover, Banner, Logo } }
    static class AppConfig
    {
        static Dictionary<string,string> state = new();
        public static string GetString(string key,string fallback) => state.GetValueOrDefault(key,fallback);
        public static void Set(string key,string value) => state[key]=value;
        public static void CommitStrings(IReadOnlyDictionary<string,string> changes)
        {
            foreach (var kv in changes) Set(kv.Key,kv.Value);
        }
    }
    static class Logger { public static void Capture(string name,Exception ex)=>Console.WriteLine(name+" "+ex.GetType().Name); }
    static class WinXoticHealth
    {
        public static void Report(string name,string state,string reason) {}
        public static string Cause(Exception ex)=>ex.Message;
    }
}
