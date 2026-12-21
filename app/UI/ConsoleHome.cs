using System.Drawing.Drawing2D;

namespace GHelper.UI;

// The full-screen view emits intents. Only SettingsForm owns profile, device and launch operations.
internal sealed partial class ConsoleHome : Form, IHomeNavigation, IFullscreenHandoff, IDirectionalNavigator
{
    internal record Command(string Name, string Icon, Action Run, string Detail = "", bool Current = false, bool IsBrightness = false, bool Handoff = false, Action<ConsoleHome>? Workspace = null, bool FullscreenHandoff = false);
    public bool KeepFullscreenOnHandoff { get; private set; }
    internal Action? HandoffAction;
    Action? IFullscreenHandoff.FullscreenHandoffAction => HandoffAction;
    internal record Title(string Name, Action Play, Action Details, Func<bool,CancellationToken,Task<Image?>> Artwork);
    internal record Group(string Name, Command[] Items);
    internal Action? SelectedAction { get; private set; }
    private readonly CancellationTokenSource lifetime = new();
    private readonly List<Tile> tabs = [], cards = [], covers = [];
    private readonly List<Tile> railTiles = [], profileTiles = [], spotlightTiles = [], footerTiles = [];
    private Tile? detailsTile, prevGameTile, nextGameTile, allGamesTile, addGameTile, editSidebarTile, returnHudTile;
    private FeaturePageView? featurePage;
    private readonly Title[] games;
    private readonly Group[] groups;
    private readonly Dictionary<int,Image> banners = new();
    private readonly Dictionary<Control,Rectangle> design = new();
    private readonly string version;
    private readonly Action? editSidebar;
    private string[] readings = [];
    private string[]? paintedReadings;
    private int selected, category, offset;
    private Tile? cycle, brightness;
    private readonly Tile? play;
    private int? brightnessPercent;
    private bool loaded;
    private WorkspaceSurface? workspace;
    private Tile? workspaceBack;
    private Control? workspaceContent;
    private Control? workspaceOriginalParent;
    private DockStyle workspaceOriginalDock;
    private int workspaceOriginalIndex = -1;
    private Action? workspaceClosed;
    private Control? workspaceReturnFocus;
    private string workspaceTitle = "";
    private bool workspaceOpen;
    private Control? workspaceNavigationScope;
    internal bool WorkspaceActive => workspaceOpen;
    public Control? WorkspaceNavigationScope => workspaceOpen ? workspaceNavigationScope : null;
    private Bitmap? surface, header;
    private readonly bool cacheSurface;
    private bool surfaceDirty=true, headerDirty=true;
    private int HeaderHeight => (int)Math.Ceiling(76*Height/941f);

    private void ReleaseSurfaces()
    {
        surface?.Dispose();
        header?.Dispose();
        surface=header=null;
        paintedReadings=null;
        surfaceDirty=headerDirty=true;
    }
    private static readonly Color Ice = Color.FromArgb(72,233,249), Lilac = Color.FromArgb(193,121,255);
    private static readonly Color Night = Color.FromArgb(6,10,23);

    internal ConsoleHome(string version, IEnumerable<Command> rail, IEnumerable<Command> profiles,
        Group[] groups, Title[] games, Action add, Action library,bool cacheSurface=true,Action? editSidebar=null)
    {
        this.cacheSurface=cacheSurface;
        this.editSidebar=editSidebar;
        this.version=version;
        this.games=games.Take(5).ToArray();
        this.groups=groups;
        AutoScaleMode=AutoScaleMode.None;
        FormBorderStyle=FormBorderStyle.None;
        BackColor=Night;
        DoubleBuffered=true;
        ShowInTaskbar=false;
        ClientSize=new Size(1672,941);
        KeyPreview=true;
        var atomicCore=new GHelper.Intelligence.AtomicCoreHost { TabIndex=0, AccessibleName="Axiom Intelligence" };
        atomicCore.Activated += () => { if(GHelper.Intelligence.IntelligenceService.Shared.Host is GHelper.SettingsForm host) host.OpenIntelligence(); else GHelper.Intelligence.IntelligenceWindow.ShowFor(this,false); };
        design.Add(atomicCore,new Rectangle(19,54,186,56));
        Controls.Add(atomicCore);
        var shortcuts=rail.Take(10).ToArray();
        if(shortcuts.Length!=0)
        {
            var homeTile=Place(new("Home","\uE80F",ResetHome,Current:true),19,111,186,66);
            homeTile.Rail=true; railTiles.Add(homeTile);
            int spacing=Math.Min(65,632/shortcuts.Length);
            for(int i=0;i<shortcuts.Length;i++)
            {
                var railTile=Place(Route(shortcuts[i]),19,184+spacing*i,186,spacing-1);
                railTile.Rail=true; railTiles.Add(railTile);
            }
        }
        PlaceProfiles(profiles.ToArray());
        for(int j=0;j<groups.Length;j++)
        {
            int n=j, step=720/groups.Length;
            string icon = groups[n].Name switch
            {
                "Display"=>"\uE7F4", "Frames"=>"\uE9D9", "GPU"=>"\uE950", "System"=>"\uE713",
                "Scaling"=>"\uE740", "Battery"=>"\uE83F", "Controller"=>"\uE7FC", _=>"\uE9D2"
            };
            var tab = Place(new(groups[n].Name,icon,()=>{ShowGroup(n);tabs[n].Focus();},Current:n==0),232+n*step,216,step-2,70,true);
            tab.Category = true;
            tabs.Add(tab);
        }
        for(int j=0;j<10;j++)
        {
            int row=j/2;
            var tile=Place(new("","",()=>{}),228+(j%2)*369,row==0 ? 300 : 411+(row-1)*75,363,row==0 ? 108 : 73);
            tile.Setting=true;
            tile.Featured=row==0;
            cards.Add(tile);
        }
        brightness=Place(new("Brightness","\uE706",()=>{}),228,717,732,80);
        brightness.Visible=false;
        cycle=Place(new("More controls","\uE72A",()=>ShowGroup(category,true)),228,717,732,80,true);
        cycle.Visible=false;
        if(groups.Length!=0) ShowGroup(0);
        if(this.games.Length>0)
        {
            play=Place(new("Play","\uE768",()=>Choose(this.games[selected].Play,false),Current:true),1020,410,127,54);
            spotlightTiles.Add(play);
            detailsTile=Place(new("Details","\uE946",()=>Choose(this.games[selected].Details,false)),1153,410,143,54);
            spotlightTiles.Add(detailsTile);
            if(this.games.Length>1)
            {
                prevGameTile=Place(new("Previous game","\uE76B",()=>Pick(selected-1)),977,343,52,61,true);
                prevGameTile.Arrow=true; spotlightTiles.Add(prevGameTile);
                nextGameTile=Place(new("Next game","\uE76C",()=>Pick(selected+1)),1611,343,52,61,true);
                nextGameTile.Arrow=true; spotlightTiles.Add(nextGameTile);
            }
        }
        allGamesTile=Place(new("All games","\uE8FD",()=>Choose(library,false)),1460,594,161,44);
        spotlightTiles.Add(allGamesTile);
        for(int j=0;j<this.games.Length;j++)
        {
            int n=j;
            var tile=Place(new(this.games[n].Name,"",()=>Preview(n),Current:n==0),987+j*112,651,108,148,true);
            tile.Poster=true;
            covers.Add(tile);
        }
        addGameTile=Place(new("Add game","\uE710",()=>Stay(add)),987+this.games.Length*112,651,108,148,true);
        addGameTile.Poster=true;
        if(editSidebar!=null)
        {
            editSidebarTile=Place(new("Edit sidebar","Y",()=>Stay(editSidebar)),1094,859,242,53);
            editSidebarTile.Shortcut=true; footerTiles.Add(editSidebarTile);
        }
        returnHudTile=Place(new("Return to HUD","\uE72B",()=>{ if(WorkspaceActive) CloseWorkspace(false); DialogResult=DialogResult.Cancel; }),1408,859,219,53);
        footerTiles.Add(returnHudTile);
        workspace=new WorkspaceSurface { Visible=false };
        design.Add(workspace,new Rectangle(222,88,1434,746));
        Controls.Add(workspace);
        workspace.Resize += (_,_)=>LayoutWorkspace();
        workspaceBack=new Tile { Center=true, TabIndex=design.Count };
        workspaceBack.Bind(new Command("Back","\uE72B",()=>CloseWorkspace()));
        workspaceBack.Click += (_,_)=>CloseWorkspace();
        workspace.Controls.Add(workspaceBack);
        workspace.Layout += (_,_) => LayoutWorkspace();
        Resize += (_,_)=>Arrange();
        Shown += async (_,_)=>await LoadArtworkAsync();
        Arrange();
    }

    private void ResetHome()
    {
        if(WorkspaceActive) CloseWorkspace(false);
        if(groups.Length!=0) ShowGroup(0);
        if(games.Length!=0 && selected!=0) Pick(0);
        tabs.FirstOrDefault()?.Focus();
    }

    internal void PublishBrightness(int? percent)
    {
        if(IsDisposed || Disposing || brightness==null) return;
        brightnessPercent=percent is >=0 and <=100 ? percent : null;
        brightness.Bind(brightness.Item with {Detail=brightnessPercent is int level ? $"{level}%" : "Unavailable"});
    }

    private void PlaceProfiles(Command[] profiles)
    {
        Tile At(int slot,Command item)
        {
            var tile=Place(item,230+181*slot,107,178,79);
            profileTiles.Add(tile);
            return tile;
        }
        if(profiles.Length<=4)
        {
            for(int i=0;i<profiles.Length;i++) At(i,Route(profiles[i]));
            return;
        }

        int active=Array.FindIndex(profiles,item=>item.Current);
        int pinned=active<0 ? 0 : 1;
        if(pinned!=0) At(0,Route(profiles[active]));
        var choices=profiles.Where((_,index)=>index!=active).Select(Route).ToArray();
        int stride=3-pinned;
        int page=0, pages=(choices.Length+stride-1)/stride;
        var slots=Enumerable.Range(0,stride).Select(i=>At(pinned+i,choices[i])).ToArray();
        Tile more=null!;
        more=At(3,new("More modes","\uE72A",NextPage,$"Page 1 of {pages}"));
        void NextPage()
        {
            page=(page+1)%pages;
            for(int i=0;i<slots.Length;i++)
            {
                int index=page*stride+i;
                if(index<choices.Length) slots[i].Bind(choices[index]);
                slots[i].Visible=index<choices.Length;
            }
            more.Bind(more.Item with {Detail=$"Page {page+1} of {pages}"});
            more.Focus();
        }
    }

    private async Task LoadArtworkAsync()
    {
        if(loaded) return;
        loaded=true;
        var token=lifetime.Token;
        for(int i=0;i<games.Length;i++)
        foreach(bool banner in new[]{false,true})
        {
            if(token.IsCancellationRequested) return;
            try
            {
                var image=await games[i].Artwork(banner,token);
                if(image==null) continue;
                if(token.IsCancellationRequested) { image.Dispose(); return; }
                if(banner) { banners[i]=image; if(i==selected) InvalidateSpotlight(); }
                else { covers[i].Cover=image; covers[i].Invalidate(); }
            }
            catch(OperationCanceledException) when(token.IsCancellationRequested) { return; }
            catch(Exception ex) when(ex is IOException or ArgumentException or UnauthorizedAccessException or InvalidDataException)
            { System.Diagnostics.Debug.WriteLine(ex.GetType().Name); }
        }
    }

    internal void Publish(IEnumerable<string> values)
    {
        var next=values.Take(5).ToArray();
        if(readings.SequenceEqual(next)) return;
        readings=next;
        AccessibleDescription=string.Join(" | ",readings);
        headerDirty=true;
        Invalidate(new Rectangle(0,0,Width,HeaderHeight));
    }

    private Tile Place(Command item,int x,int y,int w,int h,bool center=false)
    {
        var tile=new Tile { Center=center, TabIndex=design.Count };
        tile.Bind(item);
        tile.Click += (_,_)=>tile.Item.Run();
        design.Add(tile,new Rectangle(x,y,w,h));
        Controls.Add(tile);
        return tile;
    }

    private Command Route(Command item)
    {
        var original=item;
        return item with { Run=()=>Invoke(original) };
    }

    private void Invoke(Command item)
    {
        if (DialogResult!=DialogResult.None || IsDisposed || Disposing) return;
        if (item.FullscreenHandoff && HandoffAction != null) { Choose(item.Run, true); return; }
        if (item.Workspace!=null) { item.Workspace(this); return; }
        if (item.Handoff) { Stay(item.Run); return; }
        Choose(item.Run,false);
    }

    private void Stay(Action action)
    {
        if (DialogResult!=DialogResult.None || IsDisposed || Disposing) return;
        action();
    }

    private void Choose(Action action,bool keepFullscreen=false)
    {
        if (DialogResult!=DialogResult.None || IsDisposed || Disposing) return;
        KeepFullscreenOnHandoff=keepFullscreen;
        SelectedAction=action;
        DialogResult=DialogResult.OK;
    }

    internal void OpenWorkspace(string title,Control content,Action? closed=null)
    {
        if(workspace==null || content==null) return;
        CloseWorkspace(false);
        workspaceOpen=true;
        workspaceClosed=closed;
        workspaceTitle=title ?? "";
        workspace.Title=workspaceTitle;
        workspaceReturnFocus=ActiveControl;
        workspaceOriginalParent=content.Parent;
        workspaceOriginalDock=content.Dock;
        workspaceOriginalIndex=workspaceOriginalParent!=null ? workspaceOriginalParent.Controls.GetChildIndex(content) : -1;
        // Reparenting a data-bound panel must keep the same BindingContext; otherwise
        // WinForms resets every bound ComboBox and fires handlers against empty selections.
        if(content.BindingContext!=null) workspace.BindingContext=content.BindingContext;
        if(content.Parent!=null) content.Parent.Controls.Remove(content);
        workspaceContent=content;
        workspaceNavigationScope=content;
        content.Dock=DockStyle.None;
        content.Visible=true;
        workspace.Controls.Add(content);
        LayoutWorkspace();
        workspace.Visible=true;
        workspace.BringToFront();
        workspaceBack?.BringToFront();
        workspace.Invalidate(true);
        AccessibleDescription=workspaceTitle;
    }

    // Opens a fullscreen-native feature page inside the live Home workspace. The page draws with
    // the ConsoleHome design language and calls the existing services; no legacy HUD is embedded.
    internal void OpenFeaturePage(FeaturePage page)
    {
        if (workspace == null || page == null) return;
        var returnFocus = ScreenNavigation.FocusedWithin(this) ?? ActiveControl;
        CloseWorkspace(false);
        var view = new FeaturePageView(page);
        featurePage = view;
        OpenWorkspace(page.Title, view);
        if (returnFocus is { IsDisposed: false } && Contains(returnFocus)) workspaceReturnFocus = returnFocus;
        view.FocusFirst();
    }

    internal void CloseFeaturePage()
    {
        if (WorkspaceActive) CloseWorkspace();
    }

    // Kept for host-composed navigation scopes; production features use fullscreen-native pages.
    internal void OpenExternalWorkspace(string title,Action? closed=null,Control? navigationScope=null)
    {
        if(workspace==null) return;
        CloseWorkspace(false);
        workspaceOpen=true;
        workspaceClosed=closed;
        workspaceTitle=title ?? "";
        workspaceNavigationScope=navigationScope;
        workspaceReturnFocus=ActiveControl;
        AccessibleDescription=workspaceTitle;
    }

    internal void CloseWorkspace(bool restoreFocus=true)
    {
        workspaceOpen=false;
        workspaceNavigationScope=null;
        if(workspaceContent is { } content)
        {
            workspace?.Controls.Remove(content);
            if(content is FeaturePageView native)
            {
                if(ReferenceEquals(featurePage,native)) featurePage=null;
                native.Dispose();
            }
            else
            {
                content.Dock=workspaceOriginalDock;
                if(workspaceOriginalParent is { IsDisposed:false } parent)
                {
                    parent.Controls.Add(content);
                    if(workspaceOriginalIndex>=0 && workspaceOriginalIndex<parent.Controls.Count)
                        parent.Controls.SetChildIndex(content,workspaceOriginalIndex);
                }
            }
            workspaceContent=null;
        }
        if(workspace!=null) workspace.Visible=false;
        workspaceOriginalParent=null;
        workspaceOriginalIndex=-1;
        workspaceTitle="";
        var closed=workspaceClosed;
        workspaceClosed=null;
        closed?.Invoke();
        if(restoreFocus)
        {
            if(workspaceReturnFocus is { IsDisposed:false, Visible:true, Enabled:true } previous && Contains(previous)) previous.Focus();
            else tabs.FirstOrDefault()?.Focus();
        }
        workspaceReturnFocus=null;
        AccessibleDescription="";
    }

    private void LayoutWorkspace()
    {
        if(workspace==null) return;
        if(workspaceBack!=null) workspaceBack.Bounds=new Rectangle(10,8,104,34);
        if(workspaceContent is { } content && workspace.ClientSize.Width>0 && workspace.ClientSize.Height>0)
        {
            if(content is FeaturePageView)
            {
                int width=Math.Max(1,workspace.ClientSize.Width-24);
                content.Bounds=new Rectangle(12,46,width,Math.Max(1,workspace.ClientSize.Height-58));
                workspaceBack?.BringToFront();
                return;
            }
            float scale=Math.Min(workspace.ClientSize.Width/1434f,workspace.ClientSize.Height/746f);
            int max=Math.Max(200,(int)(1100*scale));
            int centeredWidth=Math.Max(1,Math.Min(workspace.ClientSize.Width-24,max));
            int x=Math.Max(0,(workspace.ClientSize.Width-centeredWidth)/2);
            content.Bounds=new Rectangle(x,50,centeredWidth,Math.Max(1,workspace.ClientSize.Height-62));
        }
    }

    public bool HandleBack()
    {
        if(!WorkspaceActive) return false;
        CloseWorkspace();
        return true;
    }

    public bool NavigateDirection(int direction) => Navigate(ActiveControl, direction);

    public bool Navigate(Control? focus, int direction)
    {
        if (DialogResult != DialogResult.None || IsDisposed || Disposing) return false;
        if (WorkspaceActive)
        {
            if (workspaceNavigationScope is IDirectionalNavigator navigator)
                return navigator.Navigate(ScreenNavigation.FocusedWithin(workspaceNavigationScope) ?? focus, direction);
            return false;
        }
        return NavigateFocus(focus, direction);
    }

    private static List<Tile> VisibleIn(IEnumerable<Tile> source) =>
        source.Where(tile => tile.Visible && tile.Enabled && !tile.IsDisposed).ToList();

    private static Tile? Step(IReadOnlyList<Tile> list, Tile current, int delta)
    {
        int index = -1;
        for (int i = 0; i < list.Count; i++)
            if (ReferenceEquals(list[i], current)) { index = i; break; }
        if (index < 0) return null;
        int next = Math.Clamp(index + delta, 0, list.Count - 1);
        return list[next];
    }

    // Explicit focus regions keep directional input predictable. Each region consumes its own
    // edges so one press never moves two regions at the same time.
    private bool NavigateFocus(Control? start, int direction)
    {
        if (DialogResult != DialogResult.None || IsDisposed || Disposing) return false;
        if (direction is not (1 or 2 or 4 or 8)) return false;
        var current = ScreenNavigation.FocusedWithin(this) as Tile ?? start as Tile ?? ActiveControl as Tile;
        var rail = VisibleIn(railTiles);
        var profiles = VisibleIn(profileTiles);
        var tabsVisible = VisibleIn(tabs);
        var visibleCards = VisibleIn(cards);
        var footer = VisibleIn(footerTiles);
        var spotlight = spotlightTiles.Where(tile => tile.Visible && tile.Enabled && !tile.IsDisposed).ToList();
        var coverList = VisibleIn(covers);
        if (addGameTile != null && addGameTile.Visible && addGameTile.Enabled) coverList.Add(addGameTile);
        Tile? activeTab = category >= 0 && category < tabs.Count ? tabs[category] : tabsVisible.FirstOrDefault();
        Tile? LeftColumnExit() => rail.FirstOrDefault() ?? profiles.FirstOrDefault() ?? activeTab;
        Tile? FromGames() => visibleCards.LastOrDefault(t => cards.IndexOf(t) % 2 == 1)
            ?? visibleCards.LastOrDefault() ?? activeTab ?? LeftColumnExit();
        Tile? IntoGames() => prevGameTile ?? play ?? allGamesTile ?? coverList.FirstOrDefault();
        if (current == null || current.IsDisposed || !current.Visible || !current.Enabled)
        {
            if (FocusFirstIn(rail)) return true;
            if (FocusFirstIn(tabsVisible)) return true;
            if (FocusFirstIn(visibleCards)) return true;
            return FocusFirstIn(footer);
        }

        if (rail.Contains(current))
        {
            if (direction is 1 or 2) return MoveTo(Step(rail, current, direction == 1 ? -1 : 1));
            if (direction == 8) return MoveTo(profiles.FirstOrDefault() ?? tabsVisible.FirstOrDefault() ?? visibleCards.FirstOrDefault());
            return true;
        }

        if (profiles.Contains(current))
        {
            if (direction is 4 or 1) return MoveTo(rail.FirstOrDefault());
            return MoveTo(activeTab);
        }

        if (tabs.Contains(current))
        {
            if (direction is 4 or 8)
            {
                if (tabs.Count == 0) return true;
                int index = Math.Max(0, tabs.IndexOf(current));
                if (direction == 4 && index == 0 && rail.Count > 0) return MoveTo(rail[0]);
                if (direction == 8 && index == tabs.Count - 1) return MoveTo(IntoGames());
                int next = (index + (direction == 4 ? -1 : 1) + tabs.Count) % tabs.Count;
                ShowGroup(next);
                return MoveTo(tabs[next]);
            }
            if (direction == 1) return MoveTo(profiles.FirstOrDefault() ?? rail.FirstOrDefault());
            if (direction == 2)
            {
                if (FocusFirstIn(visibleCards)) return true;
                if (brightness != null && brightness.Visible && brightness.Enabled && MoveTo(brightness)) return true;
                if (cycle != null && cycle.Visible && cycle.Enabled && MoveTo(cycle)) return true;
                if (FocusFirstIn(footer)) return true;
                return FocusFirstIn(spotlight);
            }
            return true;
        }

        if (current == brightness || current == cycle)
        {
            if (direction == 4) return MoveTo(LeftColumnExit());
            if (direction == 8) return MoveTo(IntoGames());
            if (direction == 1) return MoveTo(visibleCards.LastOrDefault() ?? activeTab);
            if (direction == 2) return FocusFirstIn(footer) || FocusFirstIn(spotlight);
            return true;
        }

        if (cards.Contains(current))
        {
            int index = cards.IndexOf(current);
            int row = index / 2, col = index % 2;
            if (direction is 4 or 8)
            {
                if (direction == 4 && col == 0) return MoveTo(LeftColumnExit());
                if (direction == 8 && col == 1) return MoveTo(IntoGames());
                int other = direction == 8 ? index + 1 : index - 1;
                if (other >= 0 && other < cards.Count && cards[other].Visible && cards[other].Enabled)
                    return MoveTo(cards[other]);
                return MoveTo(direction == 4 ? LeftColumnExit() : IntoGames());
            }
            if (direction == 1)
            {
                if (row == 0) return MoveTo(activeTab);
                int up = index - 2;
                while (up >= 0 && !cards[up].Visible) up -= 2;
                return MoveTo(up >= 0 ? cards[up] : activeTab);
            }
            int down = index + 2;
            while (down < cards.Count && !cards[down].Visible) down += 2;
            if (down < cards.Count) return MoveTo(cards[down]);
            if (brightness != null && brightness.Visible && brightness.Enabled && MoveTo(brightness)) return true;
            if (cycle != null && cycle.Visible && cycle.Enabled && MoveTo(cycle)) return true;
            if (FocusFirstIn(footer)) return true;
            return FocusFirstIn(spotlight);
        }

        if (current == play)
        {
            if (direction == 4) return MoveTo(prevGameTile ?? FromGames());
            if (direction == 8) return MoveTo(detailsTile ?? nextGameTile ?? play);
            if (direction == 1) return MoveTo(activeTab);
            return MoveTo(SelectedCover(coverList) ?? coverList.FirstOrDefault());
        }

        if (current == detailsTile)
        {
            if (direction == 4) return MoveTo(play);
            if (direction == 8) return MoveTo(nextGameTile ?? allGamesTile ?? activeTab);
            if (direction == 1) return MoveTo(activeTab);
            return MoveTo(SelectedCover(coverList) ?? coverList.FirstOrDefault());
        }

        if (current == prevGameTile)
        {
            if (direction == 4) return MoveTo(FromGames());
            if (direction == 8) return MoveTo(play);
            if (direction == 1) return MoveTo(activeTab);
            if (direction == 2) return MoveTo(coverList.FirstOrDefault() ?? AllCoverOrFooter(coverList, footer));
            return true;
        }

        if (current == nextGameTile)
        {
            if (direction == 8) return MoveTo(allGamesTile ?? activeTab);
            if (direction == 4) return MoveTo(detailsTile ?? play);
            if (direction == 1) return MoveTo(activeTab);
            if (direction == 2) return MoveTo(SelectedCover(coverList) ?? coverList.FirstOrDefault());
            return true;
        }

        if (current == allGamesTile)
        {
            if (direction == 4) return MoveTo(FromGames());
            if (direction == 8) return MoveTo(returnHudTile ?? activeTab);
            if (direction == 1) return MoveTo(detailsTile ?? play ?? activeTab);
            if (direction == 2) return MoveTo(coverList.LastOrDefault() ?? footer.FirstOrDefault());
            return true;
        }

        if (coverList.Contains(current))
        {
            if (direction is 4 or 8)
            {
                int index = coverList.IndexOf(current);
                int next = index + (direction == 4 ? -1 : 1);
                if (next >= 0 && next < coverList.Count) return MoveTo(coverList[next]);
                return MoveTo(direction == 4 ? FromGames() : allGamesTile ?? activeTab);
            }
            if (direction == 1)
            {
                if (current == addGameTile) return MoveTo(allGamesTile ?? detailsTile ?? play);
                return MoveTo(play ?? allGamesTile);
            }
            return FocusFirstIn(footer) || FocusFirstIn(spotlight);
        }

        if (footer.Contains(current))
        {
            if (direction == 4 && current == footer[0]) return MoveTo(LeftColumnExit());
            if (direction == 8 && current == footer[^1]) return MoveTo(activeTab ?? LeftColumnExit());
            if (direction is 4 or 8) return MoveTo(Step(footer, current, direction == 4 ? -1 : 1));
            if (direction == 1)
            {
                if (current == returnHudTile) return MoveTo(allGamesTile ?? coverList.LastOrDefault());
                return MoveTo(coverList.LastOrDefault() ?? spotlight.LastOrDefault());
            }
            return true;
        }

        return MoveTo(activeTab ?? rail.FirstOrDefault() ?? visibleCards.FirstOrDefault());
    }

    private static Tile? AllCoverOrFooter(List<Tile> covers, List<Tile> footer) =>
        covers.LastOrDefault() ?? footer.FirstOrDefault();

    private Tile? SelectedCover(List<Tile> coverList)
    {
        if (selected < 0 || selected >= covers.Count) return null;
        var tile = covers[selected];
        return coverList.Contains(tile) ? tile : null;
    }

    private bool MoveTo(Tile? tile)
    {
        return FocusTile(tile);
    }

    private bool FocusFirstIn(IEnumerable<Tile> source)
    {
        foreach (var tile in source)
            if (tile.Visible && tile.Enabled && !tile.IsDisposed && FocusTile(tile)) return true;
        return false;
    }

    private bool FocusTile(Tile? tile)
    {
        if (tile == null || tile.IsDisposed || !tile.Visible || !tile.Enabled) return false;
        int coverIndex = covers.IndexOf(tile);
        if (coverIndex >= 0 && coverIndex != selected) Pick(coverIndex);
        tile.Select();
        return tile.Focus() || tile.Focused || ActiveControl == tile;
    }

    protected override bool ProcessCmdKey(ref Message msg, Keys keys)
    {
        if (DialogResult != DialogResult.None || IsDisposed || Disposing) return base.ProcessCmdKey(ref msg, keys);
        int direction = keys switch { Keys.Up => 1, Keys.Down => 2, Keys.Left => 4, Keys.Right => 8, _ => 0 };
        if (WorkspaceActive)
        {
            var focused = ScreenNavigation.FocusedWithin(this);
            if (focused != null && workspaceNavigationScope is { } scope && scope.Contains(focused))
                return false;
            if (direction != 0)
            {
                if (workspaceNavigationScope is IDirectionalNavigator navigator && navigator.Navigate(null, direction)) return true;
                featurePage?.FocusFirst();
                return true;
            }
            if (keys is Keys.Enter or Keys.Space)
            {
                ControllerNavigation.Activate(focused, this);
                return true;
            }
            return base.ProcessCmdKey(ref msg, keys);
        }
        if (direction != 0)
        {
            NavigateFocus(ActiveControl, direction);
            return true;
        }
        if (keys is Keys.Enter or Keys.Space)
        {
            ControllerNavigation.Activate(ActiveControl, this);
            return true;
        }
        if (keys == Keys.Q) return NavigateHome(0x100) || base.ProcessCmdKey(ref msg, keys);
        if (keys == Keys.E) return NavigateHome(0x200) || base.ProcessCmdKey(ref msg, keys);
        if (keys == Keys.X) return NavigateHome(0x4000) || base.ProcessCmdKey(ref msg, keys);
        if (keys == Keys.Y) return NavigateHome(0x8000) || base.ProcessCmdKey(ref msg, keys);
        return base.ProcessCmdKey(ref msg, keys);
    }

    public bool NavigateHome(int pressed)
    {
        if (DialogResult != DialogResult.None || IsDisposed || Disposing) return false;
        if (WorkspaceActive) return false;
        if (pressed == 0x4000 && games.Length > 0)
        {
            // The D-pad can focus a different poster without activating its preview.
            int focused = ActiveControl is Tile tile ? covers.IndexOf(tile) : -1;
            Choose(games[focused >= 0 ? focused : selected].Details,false);
            return true;
        }
        if (pressed == 0x8000 && editSidebar != null)
        {
            Stay(editSidebar);
            return true;
        }
        if (tabs.Count < 2 || pressed is not (0x100 or 0x200)) return false;
        ShowGroup((category + (pressed == 0x100 ? -1 : 1) + tabs.Count) % tabs.Count);
        tabs[category].Focus();
        return true;
    }

    private void ShowGroup(int number,bool more=false)
    {
        category=number;
        var all=groups[number].Items;
        var display=all.FirstOrDefault(item=>item.IsBrightness);
        var items=display==null ? all : all.Where(item=>!item.IsBrightness).ToArray();
        bool paged=items.Length>cards.Count;
        if(brightness!=null && cycle!=null)
        {
            if(display!=null)
            {
                brightness.Bind(Route(display with {Icon="\uE706", Detail=brightnessPercent is int level ? $"{level}%" : "Unavailable"}));
                Position(brightness,new(228,717,paged ? 508 : 732,80));
            }
            brightness.Visible=display!=null;
            Position(cycle,display==null ? new(228,717,732,80) : new(738,717,222,80));
        }
        offset=more && offset+cards.Count<items.Length ? offset+cards.Count : 0;
        for(int i=0;i<tabs.Count;i++) tabs[i].Mark(i==number);
        for(int i=0;i<cards.Count;i++)
        {
            var tile=cards[i];
            tile.Visible=i+offset<items.Length;
            if(i+offset<items.Length) tile.Bind(Route(items[i+offset]));
        }
        if(cycle!=null)
        {
            cycle.Visible=items.Length>cards.Count;
            var label=display==null ? "More controls" : "More";
            cycle.Bind(cycle.Item with {Name=$"{label}    {offset/10+1} / {(items.Length+9)/10}"});
        }
    }

    private void Preview(int index)
    {
        if (DialogResult!=DialogResult.None || IsDisposed || Disposing) return;
        Pick(index);
        // A selects the poster. Only the next explicit press can start Play.
        play?.Select();
    }

    private void Pick(int index)
    {
        selected=(index+games.Length)%games.Length;
        for(int i=0;i<covers.Count;i++) covers[i].Mark(i==selected);
        InvalidateSpotlight();
    }

    private void InvalidateSpotlight()
    {
        surfaceDirty=true;
        Invalidate(new Rectangle(Width*970/1672,Height*76/941,Width*702/1672,Height*504/941),true);
    }

    private void Position(Control control,Rectangle designBounds)
    {
        design[control]=designBounds;
        control.Bounds=ScaleBounds(designBounds);
    }

    private Rectangle ScaleBounds(Rectangle b)=>new(b.X*ClientSize.Width/1672,b.Y*ClientSize.Height/941,
        Math.Max(1,b.Width*ClientSize.Width/1672),Math.Max(1,b.Height*ClientSize.Height/941));

    private void Arrange()
    {
        ReleaseSurfaces();
        if(Width==0||Height==0) return;
        SuspendLayout();
        foreach(var (control,b) in design)
        {
            control.Bounds=ScaleBounds(b);
            if(control is Tile t) t.ScaleFactor=Math.Min(ClientSize.Width/1672f,ClientSize.Height/941f);
        }
        LayoutWorkspace();
        ResumeLayout(false);
        Invalidate(true);
    }

    private static void Write(Graphics g,string text,Rectangle area,float px,Color color,
        bool centered=false,bool icon=false,bool bold=false)
    {
        using var font=new Font(icon?"Segoe MDL2 Assets":bold?"Segoe UI Semibold":"Segoe UI",
            Math.Max(8,px),FontStyle.Regular,GraphicsUnit.Pixel);
        TextRenderer.DrawText(g,text,font,area,color,TextFormatFlags.SingleLine|TextFormatFlags.VerticalCenter|
            TextFormatFlags.EndEllipsis|TextFormatFlags.NoPadding|TextFormatFlags.NoPrefix|
            (centered?TextFormatFlags.HorizontalCenter:TextFormatFlags.Left));
    }

    private static GraphicsPath Rounded(Rectangle b,int r)
    {
        int d=Math.Clamp(2*r,2,Math.Min(b.Width,b.Height));
        var path=new GraphicsPath();
        path.AddArc(b.X,b.Y,d,d,180,90);
        path.AddArc(b.Right-d,b.Y,d,d,270,90);
        path.AddArc(b.Right-d,b.Bottom-d,d,d,0,90);
        path.AddArc(b.X,b.Bottom-d,d,d,90,90);
        path.CloseFigure();
        return path;
    }

    private static void Frame(Graphics g, Rectangle b,int r,Color top,Color bottom,Color edge,bool active=false)
    {
        if(b.Width<4||b.Height<4) return;
        using var path=Rounded(b,r);
        using var brush=new LinearGradientBrush(b,top,bottom,55);
        g.FillPath(brush,path);
        if(active)
        {
            using var glow=new Pen(Color.FromArgb(50,edge),6);
            g.DrawPath(glow,path);
        }
        using var rim=new LinearGradientBrush(b,active ? Color.White : edge,edge,32f);
        if(active)
            rim.InterpolationColors=new ColorBlend { Positions=[0,.34f,.64f,1],
                Colors=[edge,Color.White,edge,Color.FromArgb(154,edge)] };
        using var pen=new Pen(rim,active?2:1);
        g.DrawPath(pen,path);
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        if(Width<=0 || Height<=0) return;
        // Keep only one bounded background and a short, independently redrawn telemetry strip.
        if(!cacheSurface || (long)Width*Height>2_304_000 || Width>4096)
        {
            PaintContent(e.Graphics,e.ClipRectangle);
            base.OnPaint(e);
            return;
        }
        const System.Drawing.Imaging.PixelFormat format = System.Drawing.Imaging.PixelFormat.Format32bppRgb;
        var clip=Rectangle.Intersect(ClientRectangle,e.ClipRectangle);
        if(clip.IsEmpty) return;
        surface ??= new Bitmap(Width,Height,format);
        if(surfaceDirty)
        {
            // The top of the body cache holds clean chrome, so a reading update
            // can restore the strip without rasterizing the logo and frames again.
            using var canvas=Graphics.FromImage(surface);
            PaintContent(canvas,ClientRectangle,includeReadings:false);
            surfaceDirty=false;
        }
        if(clip.Top<HeaderHeight && headerDirty)
        {
            header ??= new Bitmap(Width,HeaderHeight,format);
            using var canvas=Graphics.FromImage(header);
            if(paintedReadings?.Length!=readings.Length || Width<1000)
            {
                var strip=new Rectangle(0,0,Width,HeaderHeight);
                canvas.CompositingMode=CompositingMode.SourceCopy;
                canvas.DrawImage(surface,strip,strip,GraphicsUnit.Pixel);
                canvas.CompositingMode=CompositingMode.SourceOver;
                canvas.SmoothingMode=SmoothingMode.AntiAlias;
                PaintReadings(canvas);
            }
            else PaintReadings(canvas,surface);
            paintedReadings=readings;
            headerDirty=false;
        }

        // Both buffers are opaque. Preserve caller compositing for any overlay paint.
        var previous=e.Graphics.CompositingMode;
        e.Graphics.CompositingMode=CompositingMode.SourceCopy;
        try
        {
            if(clip.Bottom>HeaderHeight)
            {
                var body=Rectangle.Intersect(clip,new Rectangle(0,HeaderHeight,Width,Height-HeaderHeight));
                e.Graphics.DrawImage(surface,body,body,GraphicsUnit.Pixel);
            }
            if(clip.Top<HeaderHeight) e.Graphics.DrawImageUnscaled(header!,Point.Empty);
        }
        finally { e.Graphics.CompositingMode=previous; }
        base.OnPaint(e);
    }

    private void PaintReadings(Graphics g,Bitmap? clean=null)
    {
        float sx=ClientSize.Width/1672f,sy=ClientSize.Height/941f,scale=Math.Min(sx,sy);
        Rectangle Box(int x,int y,int w,int h)=>new((int)(x*sx),(int)(y*sy),Math.Max(1,(int)(w*sx)),Math.Max(1,(int)(h*sy)));
        using var rule=new Pen(Color.FromArgb(97,Ice),Math.Max(1,scale));
        int step=readings.Length>0?1128/readings.Length:0;
        for(int i=0;i<readings.Length;i++)
        {
            int left=512+step*i;
            if(clean!=null)
            {
                if(paintedReadings![i]==readings[i]) continue;
                // Keep the next cell's antialiased separator intact.
                int x=(int)(left*sx)-2, end=(int)((left+step)*sx)-2;
                var cell=new Rectangle(x,0,end-x,HeaderHeight);
                // Copy whole pixels. Antialiasing a patch halves its boundary pixel.
                g.SmoothingMode=SmoothingMode.None;
                g.CompositingMode=CompositingMode.SourceCopy;
                g.DrawImage(clean,cell,cell,GraphicsUnit.Pixel);
                g.CompositingMode=CompositingMode.SourceOver;
                g.SmoothingMode=SmoothingMode.AntiAlias;
            }
            var mark=Box(left,20,1,32);
            g.DrawLine(rule,mark.Left,mark.Top,mark.Left,mark.Bottom);
            string symbol=readings[i].Split(' ')[0] switch
            {
                "CPU" or "GPU"=>"\uE950", "BAT" or "LVL"=>"\uE83F", "FAN"=>"\uE9CA", _=>"\uE945"
            };
            Write(g,symbol,Box(left+14,8,36,56),23*scale,Ice,true,true);
            Write(g,readings[i],Box(left+59,8,step-64,56),19*scale,Color.White,false,false,true);
        }
    }

    internal void PaintContent(Graphics g,Rectangle clip,bool includeReadings=true)
    {
        g.SmoothingMode=SmoothingMode.AntiAlias;
        float sx=ClientSize.Width/1672f,sy=ClientSize.Height/941f,scale=Math.Min(sx,sy);
        Rectangle Box(int x,int y,int w,int h)=>new((int)(x*sx),(int)(y*sy),Math.Max(1,(int)(w*sx)),Math.Max(1,(int)(h*sy)));
        Color border=Color.FromArgb(46,68,95);
        using var bg=new LinearGradientBrush(Box(0,0,1672,941),Color.FromArgb(15,4,32),Color.FromArgb(2,12,29),30);
        g.FillRectangle(bg,ClientRectangle);
        if(clip.Bottom>HeaderHeight)
        {
            void Glow(Rectangle zone,Color color)
            {
                if(zone.Width<4 || zone.Height<4 || !zone.IntersectsWith(clip)) return;
                using var oval=new GraphicsPath();
                oval.AddEllipse(zone);
                using var halo=new PathGradientBrush(oval)
                {
                    CenterColor=color,
                    SurroundColors=[Color.FromArgb(0,color)]
                };
                g.FillPath(halo,oval);
            }
            Glow(Box(-180,695,562,260),Color.FromArgb(207,Ice));
            Glow(Box(589,88,646,288),Color.FromArgb(183,Lilac));
            Glow(Box(344,799,753,86),Color.FromArgb(142,Ice));
            Glow(Box(1075,772,560,117),Color.FromArgb(164,Lilac));
        }
        var rail=Box(12,90,201,730);
        foreach(var b in new[]{Box(2,2,1667,71),rail,Box(220,205,746,615),Box(974,584,693,237),Box(13,845,1635,83)})
        {
            if (!b.IntersectsWith(clip)) continue;
            Frame(g,b,20,b==rail?Night:Color.FromArgb(6,13,27),Night,b==rail?Color.FromArgb(74,85,151):border);
            if(b.Width>=4 && b.Height>=4 && b.Top>=HeaderHeight)
            {
                using var outline=Rounded(b,20);
                using var rim=new LinearGradientBrush(b,Lilac,Ice,b==rail?84f:16f);
                rim.InterpolationColors=new ColorBlend { Positions=[0,.25f,.51f,.77f,1],
                    Colors=[Lilac,border,Color.FromArgb(162,Ice),border,Lilac] };
                using var edge=new Pen(rim,Math.Max(1,scale*1.5f));
                g.DrawPath(edge,outline);
            }
            var span=new Rectangle(b.X+b.Width/7,b.Y,b.Width*5/7,3);
            if(span.Width<2) continue;
            using var gloss=new LinearGradientBrush(span,Lilac,Ice,0f);
            gloss.InterpolationColors=new ColorBlend { Positions=[0,.22f,.47f,.74f,1],
                Colors=[Color.Transparent,Lilac,Color.FromArgb(90,Ice),Ice,Color.Transparent] };
            using var beam=new Pen(gloss,2);
            g.DrawLine(beam,span.Left,span.Top+1,span.Right,span.Top+1);
        }
        void DrawMark(Rectangle logo)
        {
            using var violetGlow=new Pen(Color.FromArgb(35,Lilac),Math.Max(3,scale*17))
                { StartCap=LineCap.Round, EndCap=LineCap.Round, LineJoin=LineJoin.Round };
            var crown=new Point[]{new(logo.Left,logo.Top),new(logo.Left+logo.Width/4,logo.Bottom),
                new(logo.Left+logo.Width/2,logo.Top),new(logo.Left+logo.Width*3/4,logo.Bottom),new(logo.Right,logo.Top)};
            g.DrawLines(violetGlow,crown);
            using(var gradient=new LinearGradientBrush(logo,Lilac,Ice,90))
            using(var mark=new Pen(gradient,Math.Max(2,scale*9)) { StartCap=LineCap.Round, EndCap=LineCap.Round, LineJoin=LineJoin.Round })
                g.DrawLines(mark,crown);
        }
        if(clip.Top<HeaderHeight)
        {
            DrawMark(Box(46,17,52,39));
            Write(g,"WinXotic Genesis",Box(118,4,258,60),30*scale,Color.White,false,false,true);
            Write(g,version,Box(380,8,128,56),15*scale,Ice);
            if(includeReadings) PaintReadings(g);
        }
        if(clip.Bottom<=HeaderHeight) return;
        var hero=Box(973,80,695,495);
        Frame(g,hero,22,Color.FromArgb(52,27,91),Color.FromArgb(7,28,55),border);
        if(hero.Width<4 || hero.Height<4) return;
        var spotlightState=g.Save();
        using var spotlight=Rounded(hero,22);
        g.SetClip(spotlight,CombineMode.Intersect);
        if(banners.TryGetValue(selected,out var image))
        {
            float zoom=Math.Max(hero.Width/(float)image.Width,hero.Height/(float)image.Height);
            g.DrawImage(image,hero.X+(hero.Width-image.Width*zoom)/2,hero.Y+(hero.Height-image.Height*zoom)/2,image.Width*zoom,image.Height*zoom);
        }
        else
        {
            for(int i=0;i<6;i++)
            {
                using var line=new Pen(Color.FromArgb(130-i*14,i%2==0?Ice:Lilac),Math.Max(1,scale*2));
                g.DrawArc(line,Box(1060+i*33,122+i*19,495-i*66,182-i*19),185+i*10,241);
            }
            Write(g,"W",Box(1200,127,205,158),95*scale,Color.White,true,false,true);
        }
        using var shade=new LinearGradientBrush(hero,Color.Transparent,Color.FromArgb(246,Night),90);
        g.FillRectangle(shade,hero);
        g.Restore(spotlightState);
        using(var rim=new LinearGradientBrush(hero,Lilac,Ice,32f))
        using(var pen=new Pen(rim,Math.Max(1,scale)))
            g.DrawPath(pen,spotlight);
        Write(g,games.Length>0?"SPOTLIGHT":"YOUR LIBRARY",Box(1045,283,536,38),16*scale,Ice,false,false,true);
        Write(g,games.Length>0?games[selected].Name:"Add your first game",Box(1043,320,550,82),39*scale,Color.White,false,false,true);
        for(int i=0;i<games.Length;i++)
        {
            using var dot=new SolidBrush(i==selected?Ice:Color.FromArgb(157,188,207));
            g.FillEllipse(dot,Box(1313-games.Length*11+i*22,537,10,10));
        }
        Write(g,"\uE7C1",Box(990,586,44,60),25*scale,Ice,true,true);
        Write(g,"Quick launch",Box(1040,586,375,60),23*scale,Color.White,false,false,true);
        DrawMark(Box(45,867,46,34));
        foreach(var (x,letter,caption,color) in new[]{(128,"A","Select",Color.SpringGreen),(266,"B","Back",Color.LightCoral),
            (396,"\uE710","Navigate",Ice)})
        {
            var key=Box(x,867,36,36);
            using var ring=new Pen(color,Math.Max(1,scale*2));
            g.DrawEllipse(ring,key);
            Write(g,letter,key,18*scale,color,true,letter.Length==1 && x==396,true);
            Write(g,caption,Box(x+48,853,147,62),20*scale,Color.White,false,false,true);
        }
        if (games.Length>0)
        {
            using var ring=new Pen(Ice,Math.Max(1,scale*2));
            g.DrawEllipse(ring,Box(560,867,36,36));
            Write(g,"X",Box(560,867,36,36),18*scale,Ice,true,false,true);
            Write(g,"Game details",Box(608,853,174,62),20*scale,Color.White,false,false,true);
        }
        if (tabs.Count>1)
        {
            foreach(var (label,x) in new[]{("LB",805),("RB",855)})
            {
                Frame(g,Box(x,870,41,30),6,Night,Night,Color.White);
                Write(g,label,Box(x,870,41,30),16*scale,Color.White,true,false,true);
            }
            Write(g,"Switch tab",Box(910,853,145,62),20*scale,Color.White,false,false,true);
        }
    }

    protected override void Dispose(bool disposing)
    {
        if(disposing&&!lifetime.IsCancellationRequested)
        {
            CloseWorkspace(false);
            lifetime.Cancel();
            ReleaseSurfaces();
            foreach(var image in banners.Values) image.Dispose();
            foreach(var tile in covers) tile.Cover?.Dispose();
            lifetime.Dispose();
        }
        base.Dispose(disposing);
    }

    private sealed class WorkspaceSurface : Panel
    {
        internal string Title="";
        internal WorkspaceSurface()
        {
            SetStyle(ControlStyles.UserPaint|ControlStyles.AllPaintingInWmPaint|ControlStyles.OptimizedDoubleBuffer|ControlStyles.ResizeRedraw,true);
            BackColor=Night;
        }
        protected override void OnPaintBackground(PaintEventArgs e)
        {
            if(Width<=0||Height<=0) return;
            using var bg=new LinearGradientBrush(ClientRectangle,Color.FromArgb(12,7,36),Color.FromArgb(3,10,25),55);
            e.Graphics.FillRectangle(bg,ClientRectangle);
        }
        protected override void OnPaint(PaintEventArgs e)
        {
            if(Width<4||Height<4) return;
            e.Graphics.SmoothingMode=SmoothingMode.AntiAlias;
            var bounds=new Rectangle(1,1,Width-3,Height-3);
            using var path=Rounded(bounds,20);
            using var rim=new LinearGradientBrush(bounds,Lilac,Ice,24f);
            rim.InterpolationColors=new ColorBlend { Positions=[0,.25f,.51f,.77f,1],
                Colors=[Lilac,Color.FromArgb(46,68,95),Color.FromArgb(162,Ice),Color.FromArgb(46,68,95),Lilac] };
            using var edge=new Pen(rim,1.5f);
            e.Graphics.DrawPath(edge,path);
            float scale=Math.Min(Width/1434f,Height/746f);
            Write(e.Graphics,Title,new Rectangle(122,8,Math.Max(1,Width-140),36),Math.Max(15,20*scale),
                Color.White,false,false,true);
        }
    }

    private sealed class Tile : Button
    {
        internal bool Center,Poster,Rail,Category,Setting,Featured,Arrow;
        private bool hovered;
        protected override void OnMouseEnter(EventArgs e) { base.OnMouseEnter(e); hovered=true; Invalidate(); }
        protected override void OnMouseLeave(EventArgs e) { base.OnMouseLeave(e); hovered=false; Invalidate(); }
        internal bool Shortcut;
        internal Image? Cover;
        internal float ScaleFactor=1;
        internal Command Item=null!;
        internal Tile()
        {
            SetStyle(ControlStyles.UserPaint|ControlStyles.OptimizedDoubleBuffer|ControlStyles.ResizeRedraw,true);
            Cursor=Cursors.Hand;
            BackColor=Night;
        }
        protected override void OnClick(EventArgs e)
        {
            // Button.OnClick resets the form result before raising Click. Keep both
            // Cancel and OK intact until ScreenNavigation consumes the first decision.
            if (Parent is ConsoleHome home && home.DialogResult!=DialogResult.None) return;
            base.OnClick(e);
        }
        internal void Bind(Command item)
        {
            Item=item;
            AccessibleName=item.Name;
            AccessibleDescription=item.Detail;
            Invalidate();
        }
        internal void Mark(bool active)=>Bind(Item with { Current=active });
        protected override void OnSizeChanged(EventArgs e)
        {
            base.OnSizeChanged(e);
            if(Width<12||Height<12) return;
            int d=Math.Min(24,Math.Min(Width-2,Height-2));
            using var shape = new GraphicsPath();
            shape.AddArc(1,1,d,d,180,90);
            shape.AddArc(Width-d-1,1,d,d,270,90);
            shape.AddArc(Width-d-1,Height-d-1,d,d,0,90);
            shape.AddArc(1,Height-d-1,d,d,90,90);
            shape.CloseFigure();
            Region=new Region(shape);
        }
        protected override void OnPaint(PaintEventArgs e)
        {
            var g=e.Graphics;
            g.SmoothingMode=SmoothingMode.AntiAlias;
            // Keep rounded tile margins continuous with the cached parent surface.
            if(Parent is ConsoleHome { surface: { } body, surfaceDirty:false })
                g.DrawImage(body,ClientRectangle,Bounds,GraphicsUnit.Pixel);
            else g.Clear(Night);
            var s=ScaleFactor;
            bool selected=Item.Current||Focused||hovered;
            var accent=Focused&&!Item.Current?Lilac:selected?Ice:TabIndex%3==2?Lilac:Ice;
            if ((!Rail && !Arrow) || selected)
                Frame(g,new(3,3,Width-7,Height-7),11,selected?Color.FromArgb(0,122,151):Color.FromArgb(14,25,44),
                    Setting && TabIndex%2==1 ? Color.FromArgb(27,20,53) : Night,selected?accent:Color.FromArgb(39,56,78),selected);
            if (Arrow)
            {
                Write(g,Item.Icon,ClientRectangle,33*s,selected ? Ice : Color.White,true,true);
                return;
            }
            if (Item.IsBrightness && Parent is ConsoleHome home)
            {
                Write(g,Item.Icon,new(5,0,(int)(55*s),Height),32*s,Ice,true,true);
                int leftEdge=(int)(65*s);
                Write(g,Item.Name,new(leftEdge,0,(int)(192*s),Height),19*s,Color.White,false,false,true);
                int right=(int)((home.brightnessPercent is int ? 86 : 176)*s);
                if(home.brightnessPercent is int percent && Width>right+(int)(275*s))
                {
                    int x=(int)(258*s), end=Width-right, y=Height/2;
                    using var track=new Pen(Color.FromArgb(61,82,101),Math.Max(3,s*10)){StartCap=LineCap.Round,EndCap=LineCap.Round};
                    g.DrawLine(track,x,y,end,y);
                    using var fill=new Pen(Ice,track.Width){StartCap=LineCap.Round,EndCap=LineCap.Round};
                    if(percent>0) g.DrawLine(fill,x,y,x+(end-x)*percent/100,y);
                }
                Write(g,Item.Detail,new(Width-right,0,right-4,Height),19*s,Color.White,true,false,true);
                return;
            }
            if (Shortcut)
            {
                var key = new Rectangle(Width/9,Height/6,Height*2/3,Height*2/3);
                using var ring = new Pen(Color.Gold, Math.Max(1,s*2));
                g.DrawEllipse(ring,key);
                Write(g,Item.Icon,key,18*s,Color.Gold,true,false,true);
                Write(g,Item.Name,new(key.Right+6,0,Width-key.Right-12,Height),20*s,Color.White,true,false,true);
                return;
            }
            if (Category)
            {
                Write(g,Item.Icon,new(4,4,Width-8,Height/2),21*s,selected ? accent : Color.White,true,true);
                Write(g,Item.Name,new(3,Height/2-2,Width-6,Height/2-1),(Width<100*s?14:16)*s,Color.White,true,false,true);
                return;
            }
            if (selected && !Category && !Poster && Width>12 && Height>12)
            {
                var span = new Rectangle(6,Height-10,Width-12,6);
                using var sweep = new LinearGradientBrush(span,Color.Transparent,accent,0f);
                sweep.InterpolationColors=new ColorBlend { Positions=[0,.44f,.56f,1],
                    Colors=[Color.Transparent,Color.FromArgb(90,accent),Color.FromArgb(105,accent),Color.Transparent] };
                g.FillRectangle(sweep,span);
            }
            if(Poster&&Cover!=null)
            {
                g.DrawImage(Cover,new Rectangle(6,6,Width-12,Height-12));
                using var label=new SolidBrush(Color.FromArgb(206,Night));
                g.FillRectangle(label,6,Height*2/3,Width-12,Height/3-6);
            }
            if(Poster||Center&&Width<=60*s)
            {
                if(Item.Icon.Length>0) Write(g,Item.Icon,new(5,5,Width-10,Poster?Height*2/3:Height-10),27*s,accent,true,true);
                if(Poster)
                {
                    using var labelFont=new Font("Segoe UI Semibold",Math.Max(8,14*s),FontStyle.Regular,GraphicsUnit.Pixel);
                    TextRenderer.DrawText(g,Item.Name,labelFont,new Rectangle(7,Height*2/3,Width-14,Height/3-4),Color.White,
                        TextFormatFlags.NoPadding|TextFormatFlags.WordBreak|TextFormatFlags.HorizontalCenter|
                        TextFormatFlags.VerticalCenter|TextFormatFlags.EndEllipsis|TextFormatFlags.NoPrefix);
                }
                return;
            }
            if(Setting)
            {
                int inset=(int)(64*s), right=(int)(42*s), divide=Height*46/100;
                Write(g,Item.Icon,new(4,0,inset-6,Height),29*s,accent,true,true);
                Write(g,Item.Name,new(inset,4,Width-inset-right,divide),18*s,Color.White,false,false,true);
                bool numeric=Item.Detail.Length>0 && char.IsDigit(Item.Detail[0]);
                var valueColor=Item.Detail=="Enabled" ? Color.SpringGreen : numeric ? Ice : Color.FromArgb(213,225,241);
                Write(g,Item.Detail,new(inset,divide-1,Width-inset-right,Height-divide-3),
                    (Featured && numeric ? 27 : 16)*s,valueColor,false,false,true);
                Write(g,"\uE76C",new(Width-right,0,right-7,Height),17*s,selected ? Color.White : Ice,true,true);
                return;
            }
            int left=(int)(12*s);
            if(Item.Icon.Length>0)
            {
                Write(g,Item.Icon,new(left,0,(int)((Rail ? 42 : 35)*s),Height),(Rail?30:25)*s,Rail&&!Focused?Ice:accent,true,true);
                left+=(int)((Rail?48:38)*s);
            }
            int split=Item.Detail.Length>0?Height/2:Height;
            Write(g,Item.Name,new(left,Item.Detail.Length>0?3:0,Width-left-8,split),(Center&&Width<105*s?15:18)*s,Color.White,Center,false,true);
            if(Item.Detail.Length>0) Write(g,Item.Detail,new(left,split-2,Width-left-8,split-1),16*s,Ice,Center);
        }
    }
}
