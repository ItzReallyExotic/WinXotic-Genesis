namespace GHelper;

internal static class AppConfig
{
    static readonly Dictionary<string,string> store = [];
    public static int Writes;
    public static bool Reject;
    public static string GetString(string key,string fallback) => store.GetValueOrDefault(key,fallback);
    public static bool Is(string key) => GetString(key,"0") == "1";
    public static void Set(string key,string value) => store[key]=value;
    public static void Set(string key,int value) => store[key]=value.ToString();
    public static void Flush() => Writes++;
    public static void CommitStrings(IReadOnlyDictionary<string,string> changes)
    {
        if(Reject) throw new IOException("simulated storage failure");
        foreach(var pair in changes) store[pair.Key]=pair.Value;
        Flush();
    }
}
internal static class Logger { public static void WriteLine(string text) {} }

public partial class SettingsForm
{
    internal static void TestLayout()
    {
        static SettingsForm Open()
        {
            var page = new SettingsForm();
            page.LoadHudLayout();
            return page;
        }
        static void Check(bool value,string note)
        {
            if(!value) throw new Exception("FAIL "+note);
            Console.WriteLine("PASS "+note);
        }
        var first = Open();
        Check(!first.sidebarDraggingLocked && first.hudOrder.Count==0,"original defaults");
        first.ToggleSidebarDragLock();
        Check(Open().sidebarDraggingLocked && AppConfig.Writes==1,"drag lock after reopen");
        first.hudOrder.AddRange(["gpu","brightness","fan"]);
        first.hudCategoryOverrides["gpu"]=HudFilter.Frames;
        first.SaveHudLayout();
        var second = Open();
        Check(second.hudOrder.SequenceEqual(first.hudOrder) && AppConfig.Writes==2,"ordered tiles after reopen");
        Check(second.hudCategoryOverrides["gpu"]==HudFilter.Frames,"assigned category after reopen");
        second.ToggleSidebarDragLock();
        Check(!Open().sidebarDraggingLocked && AppConfig.Writes==3,"sidebar unlock after reopen");
        AppConfig.Reject=true;
        second.hudOrder.Reverse();
        second.hudCategoryOverrides.Clear();
        Check(!second.SaveHudLayout(),"durable commit failure surfaced");
        Check(second.hudOrder.SequenceEqual(first.hudOrder) && second.hudCategoryOverrides["gpu"]==HudFilter.Frames,
            "failed operation rolls back both live collections");
        Check(Open().hudOrder.SequenceEqual(first.hudOrder) && Open().hudCategoryOverrides["gpu"]==HudFilter.Frames,
            "reopen retains entire old layout");
        Check(!second.ToggleSidebarDragLock() && !second.sidebarDraggingLocked,"failed lock commit is not applied");
        AppConfig.Reject=false;
        AppConfig.Set("cosmic_hud_order","[");
        Check(Open().hudCategoryOverrides["gpu"]==HudFilter.Frames,"corrupt order preserves categories");
        AppConfig.Set("cosmic_hud_order","""[null,5,"a","a","",{},"b"]""");
        AppConfig.Set("cosmic_hud_categories","{");
        Check(Open().hudOrder.SequenceEqual(["a","b"]),"recover valid tile IDs despite corrupt categories");
        AppConfig.Set("cosmic_hud_categories","""{"a":32,"b":null,"c":"x","d":999,"e":0,"f":3,"g":64}""");
        var restored = Open();
        Check(restored.hudCategoryOverrides.Count==2 && restored.hudCategoryOverrides["a"]==HudFilter.Battery
            && restored.hudCategoryOverrides["g"]==HudFilter.Controller,"recover each valid category individually");
        Check(AppConfig.Writes==3,"recovery never overwrites saved preferences on read");
    }
}
