using GHelper.UI;
using System.Text.Json;

var root = Directory.CreateTempSubdirectory("WinXotic-ScreenshotFolders-");
try
{
    string Make(string name) => Directory.CreateDirectory(Path.Combine(root.FullName, name)).FullName;
    void Check(bool ok, string label)
    {
        if (!ok) throw new Exception(label);
        Console.WriteLine("PASS "+label);
    }

    string home = Make("Home"), pictures = Make("Photos"), videos = Make("Videos"), docs = Make("Docs"),
        roaming = Make("Roaming"), steam = Make("Steam"), cloud = Make("Cloud");
    string snaps = Make("RedirectedShots"), clips = Make("RelocatedCaptures");
    string[] Read() => ScreenshotFolders.Resolve(home, pictures, videos, docs, roaming, steam,
        [snaps, clips, snaps.ToLowerInvariant(), pictures, home, @"C:\", "relative"], [cloud]).ToArray();

    var expected = new[]
    {
        snaps, clips, Make("Cloud/Pictures/Screenshots"), Make("Cloud/Videos/Captures"),
        Make("Home/Pictures/Screenshots"), Make("Home/Videos/Captures"), Make("Photos/Screenshots"),
        Make("Photos/WinXotic/Screenshots"), Make("Videos/Captures"), Make("Videos/Radeon ReLive"),
        Make("Steam/userdata/123/760/remote/321/screenshots"), Make("Steam/userdata/456/760/remote/18446744073709551615/screenshots"),
        Make("Export"), Make("SteamExport"), Make("Green"), Make("Shared"), Make("Shared/2026-12")
    };
    string steamConfig = Path.Combine(Make("Steam/config"), "config.vdf");
    File.WriteAllText(steamConfig, "\"ScreenshotPath\" \""+Make("Export")+"\"");
    File.WriteAllText(Path.Combine(Make("Steam/userdata/123/config"),"localconfig.vdf"),
        "\"ScreenshotPath\" \""+Make("SteamExport").Replace(@"\",@"\\")+"\"");
    File.WriteAllText(Path.Combine(Make("Roaming/Greenshot"), "Greenshot.ini"), "[Core]\r\nOutputFilePath = "+Make("Green")+"\r\n");
    string shareConfig = Path.Combine(Make("Docs/ShareX"), "ApplicationConfig.json");
    void Share(string path) => File.WriteAllText(shareConfig, JsonSerializer.Serialize(
        new { UseCustomScreenshotsPath = true, CustomScreenshotsPath = path }));
    Share(Make("Shared"));
    Make("Steam/userdata/123/760/remote/321/screenshots/thumbnails");
    Make("Steam/userdata/guest/760/remote/321/screenshots");
    Make("Shared/Private");
    Make("Cloud/Pictures/Family");
    Check(Read().Order().SequenceEqual(expected.Order()),"17 capture locations, redirected paths, no broad roots, duplicates or nested photos");
    string arrival = Make("Steam/userdata/123/760/remote/789/screenshots");
    Check(Read().Contains(arrival),"new Steam game discovered on next refresh");
    Share(pictures);
    string privateMonth = Make("Photos/2026-11");
    Check(!Read().Any(f=>f==pictures || f==privateMonth),"broad tool preference ignored before enumerating months");
    File.WriteAllText(shareConfig, "{broken");
    string fallback=Make("Docs/ShareX/Screenshots/2026-10");
    Check(Read().Contains(fallback) && Read().Contains(clips),"bad tool config recovers independently");
}
finally { root.Delete(true); }
