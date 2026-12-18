using GHelper.Library;
using GHelper.Display;
using GHelper.Mode;
using GHelper.UI;
using Command = GHelper.UI.ConsoleHome.Command;

namespace GHelper;

public partial class SettingsForm
{
    private ConsoleHome? consoleHome;
    private bool openingConsoleHome;

    private async Task OpenConsoleHomeAsync()
    {
        if (consoleHome != null || openingConsoleHome || ScreenNavigation.HasChildRoute(this)) return;
        AttachIntelligence();
        openingConsoleHome = true;
        try
        {
            // Reading the game library can touch disk and scan hundreds of entries.
            // Keep it off the UI thread so opening Full-screen Home never stalls the hub.
            var recent = await Task.Run(() =>
            {
                var library = new GameLibrary();
                return library.Games().OrderByDescending(game => library.Get(game.Path).LastPlayed).Take(5).ToArray();
            });
            var titles = recent.Select(game => new ConsoleHome.Title(game.Name,
                () => OpenFullscreenLibrary(selectedGame:game.Path,launchSelectedGame:true),
                () => OpenFullscreenLibrary(selectedGame:game.Path),
                (banner,token) => CosmicArtwork.ReadThumbnailAsync(game.Path,
                    banner ? CosmicArtwork.Kind.Banner : CosmicArtwork.Kind.Cover, banner ? 960 : 220,token))).ToArray();

            void Browse() => OpenFullscreenLibrary();
            var rail = new List<Command>
            {
                new("Library","\uE8FD",Browse,FullscreenHandoff:true),
                new("Add ROM","\uE710",async () => await OpenSharedImporterAsync(false,romOnly:true),Handoff:true)
            };
            var shortcuts = new (HudPage page, string name, string icon)[]
            {
                (HudPage.Remote,"Streaming","\uE701"), (HudPage.Media,"Media","\uE8B2"),
                (HudPage.SyncSave,"Save sync","\uE895"), (HudPage.Capture,"Capture","\uE722"),
                (HudPage.Shortcuts,"Shortcuts","\uE8A7"), (HudPage.Tools,"Tools","\uE90F"),
                (HudPage.Settings,"Settings","\uE713")
            };
            // TabIndex follows the committed HUD layout even while the rail is animating.
            foreach (var entry in sidebarEntries.Where(row => row.Button.Visible).OrderBy(row => row.Button.TabIndex))
            {
                foreach (var shortcut in shortcuts)
                    if (shortcut.page == entry.Page)
                    {
                        var page = shortcut.page;
                        rail.Add(new(shortcut.name,shortcut.icon,() => {},Handoff:true,
                            Workspace:home => OpenNativeFeaturePage(home,"page:" + page,shortcut.name)));
                    }
            }

            var current = Modes.GetCurrent();
            var modes=Modes.GetDictonary().ToArray();
            string ProfileDetail(int id)
            {
                int watts = AppConfig.Is("auto_apply_power_" + id) ? AppConfig.Get("limit_total_" + id) : -1;
                return watts is > 0 and <= 500 ? $"Target {watts} W" : id==current ? "Current" : "";
            }
            var profiles = modes
                .Select(pair => new Command(string.IsNullOrWhiteSpace(pair.Value) ? $"Profile {pair.Key}" : pair.Value,pair.Key switch
                { 0=>"\uE9D2", 1=>"\uE8BE", 2=>"\uE945", _=>"\uE9E9" }, () =>
                {
                    if (!Modes.GetDictonary().TryGetValue(pair.Key,out var name) || name != pair.Value)
                    {
                        ShowMessage("This profile changed while Home was open. Reopen Home and choose the profile again.","Performance modes");
                        return;
                    }
                    Program.modeControl.SetPerformanceMode(pair.Key);
                }, ProfileDetail(pair.Key), pair.Key == current, Handoff:true)).ToArray();

            var items = OrderedPerformanceCards().Where(HudCardAvailable).ToArray();
            foreach(var card in items) if(card.Overview!=null) UpdateHudOverview(card);
            var groups = new List<ConsoleHome.Group>();
            foreach (var filter in new[]{HudFilter.All,HudFilter.Display,HudFilter.Frames,HudFilter.Gpu,
                HudFilter.System,HudFilter.Scaling,HudFilter.Battery,HudFilter.Controller})
            {
                var commands = new List<Command>();
                foreach (var card in items)
                {
                    var mask = EffectiveHudFilter(card.Id,card.Filter);
                    if (filter != HudFilter.All && (mask & filter) == 0) continue;
                    var target = filter == HudFilter.All
                        ? Enum.GetValues<HudFilter>().FirstOrDefault(f => (mask & f) != 0) : filter;
                    string label = card.Overview?.Text ?? card.Content.AccessibleName ?? card.Content.Text;
                    if (string.IsNullOrWhiteSpace(label)) continue;
                    bool brightness = card.Content == panelGamma && panelGamma.Controls.Find("cosmicBrightness",true).Length!=0;
                    var parts = label.Split(['\u00b7','\n'],2);
                    string cardTitle = parts[0].Trim();
                    commands.Add(new(cardTitle,target switch
                    {
                        HudFilter.Display=>"\uE7F4", HudFilter.Frames=>"\uE9D9", HudFilter.Gpu=>"\uE950",
                        HudFilter.Scaling=>"\uE740", HudFilter.Battery=>"\uE83F", _=>"\uE713"
                    }, () => {},parts.Length == 2 ? parts[1].Trim() : "Open " + target,IsBrightness:brightness,Handoff:true,
                        Workspace:home => OpenNativeFeaturePage(home,card.Id,cardTitle)));
                }
                if (commands.Count > 0) groups.Add(new(filter == HudFilter.Gpu ? "GPU" : filter.ToString(),commands.ToArray()));
            }
            long homeStarted=Environment.TickCount64;
            using var home = new ConsoleHome("v" + Application.ProductVersion.Split('+')[0],rail,profiles,groups.ToArray(),titles,
                async () => await OpenSharedImporterAsync(false),Browse,editSidebar:EditSidebarLayout);
            home.HandoffAction=() => OpenFullscreenLibrary();
            Logger.WriteLine($"Transition Home built in {Environment.TickCount64 - homeStarted} ms");
            consoleHome=home;
            if(groups.Any(group=>group.Items.Any(item=>item.IsBrightness)))
                home.Shown += async (_,_) =>
                {
                    var reading=await Task.Run(LcdBrightness.Read);
                    if(consoleHome==home && !home.IsDisposed) home.PublishBrightness(reading?.Percent);
                };
            if(hudReadings!=null) home.Publish(hudReadings.Captions);
            var result=await ScreenNavigation.ShowFullscreenAsync(this,home);
            if(result==DialogResult.OK && !IsDisposed && !Disposing)
                home.SelectedAction?.Invoke();
        }
        catch(Exception ex)
        {
            Logger.Capture("Full-screen Home",ex);
            if(!IsDisposed && !Disposing) ShowMessage("Could not open the selected workspace. See WinXotic diagnostics.","Full-screen Home");
        }
        finally { consoleHome=null; openingConsoleHome=false; }
    }
}
