using GHelper.UI;
using System.Text.RegularExpressions;

internal static class Routes
{
    // Verify the production registrations before driving the controls with harmless
    // substitutes. Never launch external utilities or change settings in this test.
    internal static int[] Check([System.Runtime.CompilerServices.CallerFilePath] string caller="")
    {
        string root=Path.GetFullPath(Path.Combine(Path.GetDirectoryName(caller)!,"../../app"));
        string all=string.Join("\n",Directory.GetFiles(root,"Settings*.cs").Select(File.ReadAllText));
        var expected=new Dictionary<SettingsArea,string[]>{
            [SettingsArea.Sound]=["Audio mixer","Axiom voice"],
            [SettingsArea.Media]=["Cinema player size","Library and media"],
            [SettingsArea.Look]=["Configure HUD readings","Cosmic theme","Customize sidebar","Restore default sidebar layout"],
            [SettingsArea.Play]=["Keyboard & Lighting","Game tools · X","Pause offline games in menu"],
            [SettingsArea.System]=["Startup","App & System","Drivers & Firmware"],
            [SettingsArea.Utilities]=["AniMe Matrix","Rear Lighting","Utilities"],
            [SettingsArea.Advanced]=["Lossless Scaling shortcut","Health & Diagnostics","HUD and overlay"]
        };
        var registrations=Regex.Matches(all,@"HudPage\.Settings,\s*HudGlyph\.\w+,\s*""([^""]+)""[^;]*?area:\s*SettingsArea\.(\w+)");
        var counts=new List<int>();
        foreach(var area in Enum.GetValues<SettingsArea>()){
            var names=registrations.Where(m=>m.Groups[2].Value==area.ToString()).Select(m=>m.Groups[1].Value).ToArray();
            if(!names.Order().SequenceEqual(expected[area].Order()))
                throw new Exception($"Incorrect {area} registrations: {string.Join(", ",names)}");
            counts.Add(names.Length);
        }
        string hud=File.ReadAllText(Path.Combine(root,"Settings.Hud.cs"));
        string full=File.ReadAllText(Path.Combine(root,"Settings.FullscreenPages.cs"));
        var categories=hud.Split("var categories = new[] {")[1].Split("};")[0];
        var tools=full.Split("var groups = new FeaturePage { Title = \"Tools\"")[1].Split("return groups;")[0];
        foreach(var (page,caption) in new[]{("Tools","Browser"),("Social","Social"),("SyncSave","Sync Save")}){
            if(!categories.Contains($"(HudPage.{page}, \"{caption}\"") || !tools.Contains($"Act(\"{caption}\""))
                throw new Exception($"Missing {caption} in Tools");
        }
        if(categories.Contains("Utilities") || tools.Contains("Utilities") ||
            !full.Split("private FeaturePage SettingsPage(")[1].Contains("OpenNativeFeaturePage(home,\"page:utilities\",\"Utilities\")") ||
            !all.Contains("HudPage.Tools, HudGlyph.Browser, \"Web address\"") ||
            !hud.Contains("if(page==HudPage.Browser)page=HudPage.Tools;"))
            throw new Exception("Unexpected Utilities or Browser route");
        Console.WriteLine($"OK {counts.Sum()} production registrations and both Tools menus");
        return counts.ToArray();
    }
}
