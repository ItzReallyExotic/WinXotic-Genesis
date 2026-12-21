// No real preferences, controller, app initialization or network.
namespace GHelper.UI
{
    internal enum HudGlyph { None, Home, Cloud, Gear }
    internal record Appearance(HudGlyph Icon);
    class RButton : Button
    {
        internal bool? HudInsertionAfter;
        internal bool HudDropHighlighted;
        internal Appearance HudAppearance=new(HudGlyph.Home);
    }
    class RComboBox : ComboBox { }
    public class RForm : Form { internal static readonly Color chartGrid = Color.Gray, foreMain = Color.White; protected override bool ShowWithoutActivation => true; }
    static class ScreenNavigation
    {
        internal static int Messages;
        public static void Message(Form owner,string message,string title)=>Messages++;
        public static DialogResult Show(Form owner, Form child) => throw new NotSupportedException();
    }
}
namespace GHelper.Library
{
    static class CosmicLibraryForm { public static bool ReduceMotion => false; }
}
namespace GHelper
{
    static class Logger { internal static void WriteLine(string message) {} }
    static class AppConfig
    {
        internal static Dictionary<string,string> settings=new();
        public static string GetString(string key,string fallback) => settings.GetValueOrDefault(key,fallback);
        public static bool Is(string key) => GetString(key,"0")=="1";
        public static void Set(string key,object value) => settings[key]=value.ToString()!;
        public static void Flush() {}
        internal static bool Fail {get;set;}
        public static void CommitStrings(IReadOnlyDictionary<string,string> changes)
        {
            if(Fail) throw new IOException("fixture");
            foreach(var pair in changes) Set(pair.Key,pair.Value);
        }
    }
}
