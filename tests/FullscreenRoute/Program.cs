using GHelper.Library;
using GHelper.UI;
using System.Runtime.InteropServices;
internal static class Program
{
    [DllImport("user32.dll", EntryPoint = "GetWindowLongW")]
    private static extern int GetWindowLong(nint window, int index);
    private sealed class NoClipHost : SettingsForm
    {
        protected override CreateParams CreateParams
        {
            get
            {
                var parms = base.CreateParams;
                parms.Style &= ~ClipChildren;
                return parms;
            }
        }
    }
    private const int ClipChildren = 0x02000000;
    [DllImport("user32.dll")]
    private static extern bool PostMessage(IntPtr hWnd, uint msg, IntPtr wParam, IntPtr lParam);
    private sealed class HandoffScreen : Form, IFullscreenHandoff
    {
        public bool KeepFullscreenOnHandoff => true;
        [System.ComponentModel.DesignerSerializationVisibility(System.ComponentModel.DesignerSerializationVisibility.Hidden)]
        public Action? Handoff { get; set; }
        Action? IFullscreenHandoff.FullscreenHandoffAction => Handoff;
    }
    private static void Pump(int ms)
    {
        var until = Environment.TickCount64 + ms;
        do { Application.DoEvents(); Thread.Sleep(10); } while (Environment.TickCount64 < until);
    }

    [STAThread]
    static int Main(string[] args)
    {
        int failures = 0;
        void Check(bool result, string name)
        {
            Console.WriteLine((result ? "PASS " : "FAIL ") + name);
            if (!result) failures++;
        }
        using var owner = new SettingsForm { Opacity = 0, ShowInTaskbar = false, StartPosition = FormStartPosition.Manual,
            Bounds = new Rectangle(40, 70, 400, 500), FormBorderStyle = FormBorderStyle.None };
        var home = new Button { Text = "Home" };
        owner.Controls.Add(home);
        var bounds = owner.Bounds;
        for (int round = 0; round < 3; round++)
        {
            using var library = new GHelper.Library.CosmicLibraryForm();
            bool sawOwner = false, prepared = false;
            void Inspect(object? sender, EventArgs e)
            {
                if (!owner.Visible) return;
                sawOwner = true;
                prepared = ScreenNavigation.HasChildRoute(owner) && library.Visible && !home.Enabled;
            }
            owner.VisibleChanged += Inspect;
            ScreenNavigation.OpenFullscreen(owner, library);
            Application.DoEvents();
            owner.VisibleChanged -= Inspect;
            if (round != 1) Check(sawOwner && prepared, "fullscreen mounted before hidden host became visible");
            Check(library.Visible && library.Size == owner.ClientSize && !home.Enabled, "library fills host and blocks old controls");
            if (round == 1) ScreenNavigation.DismissOwnedRoutes(owner);
            else library.Close();
            Application.DoEvents();
            Check(!ScreenNavigation.HasChildRoute(owner) && owner.Bounds == bounds && home.Enabled && home.Visible,
                "close restores original surface and clears route");
            if (round == 1) owner.Hide();
        }
        {   // Simulate a DPI/working-area change, then disconnect the external display.
            using var dockOwner = new SettingsForm { Opacity = 0, ShowInTaskbar = false,
                StartPosition = FormStartPosition.Manual, Bounds = bounds, FormBorderStyle = FormBorderStyle.None };
            using var dockLibrary = new CosmicLibraryForm();
            ScreenNavigation.OpenFullscreen(dockOwner, dockLibrary);
            // Windows limits top-level windows to the real virtual desktop's track size.
            var size = Screen.PrimaryScreen!.Bounds.Size;
            var external = new Rectangle(-size.Width, -120, size.Width, size.Height);
            var large = new Rectangle(-size.Width, -112, Math.Min(862, size.Width - 8), size.Height - 56);
            Check(ScreenNavigation.RefitHudRoutes(dockOwner,external,new Rectangle(-size.Width,-120,size.Width,size.Height-40),large)
                && dockOwner.Bounds == external && dockOwner.MaximumSize == Size.Empty &&
                dockLibrary.Size == external.Size, $"scaled external screen retains fullscreen library ({dockOwner.Bounds}, {dockLibrary.Size}, max {dockOwner.MaximumSize})");
            var internalDisplay = new Rectangle(0, 0, Math.Min(1280,size.Width-80), Math.Min(720,size.Height-40));
            var compact = new Rectangle(0, 5, Math.Min(575,internalDisplay.Width-5), internalDisplay.Height-50);
            ScreenNavigation.RefitHudRoutes(dockOwner,internalDisplay,new Rectangle(0,0,internalDisplay.Width,internalDisplay.Height-40),compact);
            Check(dockOwner.Bounds == internalDisplay && dockLibrary.Size == internalDisplay.Size,
                "disconnect keeps fullscreen on surviving monitor");
            dockLibrary.Close();
            Application.DoEvents();
            Check(dockOwner.Bounds == compact && dockOwner.MaximumSize == compact.Size,
                "return to Hub uses new DPI and taskbar bounds");
            Check(!ScreenNavigation.RefitHudRoutes(dockOwner,external,external,large) && dockOwner.Bounds == compact,
                "closed routes no longer override dock geometry");
        }
        {   // RForm clears WS_CLIPCHILDREN so an animated background can paint over a fullscreen child.
            using var container = new Form { ShowInTaskbar = false, Opacity = 0, StartPosition = FormStartPosition.Manual,
                Bounds = new Rectangle(-22000, -22000, 400, 300), FormBorderStyle = FormBorderStyle.None };
            using var clipOwner = new NoClipHost { TopLevel = false, FormBorderStyle = FormBorderStyle.None,
                Bounds = new Rectangle(0, 0, 400, 300) };
            container.Controls.Add(clipOwner);
            using var clipLibrary = new GHelper.Library.CosmicLibraryForm();
            ScreenNavigation.OpenFullscreen(clipOwner, clipLibrary);
            Application.DoEvents();
            Check((GetWindowLong(clipOwner.Handle, -16) & ClipChildren) != 0,
                "fullscreen route clips RForm-style owner background to child windows");
            clipLibrary.Close();
            Application.DoEvents();
            Check((GetWindowLong(clipOwner.Handle, -16) & ClipChildren) == 0,
                "close restores RForm-style owner clipping");
            container.Show();
            bool stable = true;
            for (int cycle=0; cycle<50; cycle++)
            {
                clipOwner.Show();
                using var page=new GHelper.Library.CosmicLibraryForm();
                ScreenNavigation.OpenFullscreen(clipOwner,page);
                Application.DoEvents();
                clipOwner.Hide();
                ScreenNavigation.DismissOwnedRoutes(clipOwner);
                Application.DoEvents();
                stable &= (GetWindowLong(clipOwner.Handle,-16) & (ClipChildren|0x10000000))==0
                    && !ScreenNavigation.HasChildRoute(clipOwner) && !clipOwner.Visible;
            }
            Check(stable,"50 hidden owner dismissals preserve visibility and clip flags");
        }
        {   // ZR-07: Full-screen Home hands off to Genesis fullscreen while the Side Hub is disabled.
            // The replacing route must restore the pre-fullscreen Side Hub state so its controls stay usable.
            using var host = new SettingsForm { Opacity = 0, ShowInTaskbar = false, StartPosition = FormStartPosition.Manual,
                Bounds = new Rectangle(40, 70, 400, 500), FormBorderStyle = FormBorderStyle.None };
            var hubButton = new Button { Text = "Full-screen Home", Bounds = new Rectangle(20, 30, 220, 50) };
            host.Controls.Add(hubButton);
            var originalHostBounds = host.Bounds;
            int hubClicks = 0;
            hubButton.Click += (_, _) => hubClicks++;
            using var genesis = new GHelper.Library.CosmicLibraryForm();
            using var handoffHome = new HandoffScreen { Handoff = () => ScreenNavigation.OpenFullscreen(host, genesis) };
            ScreenNavigation.OpenFullscreen(host, handoffHome);
            Pump(150);
            Check(handoffHome.Visible && !hubButton.Enabled && host.Bounds != originalHostBounds,
                "nested fullscreen handoff starts with the Side Hub controls blocked");
            handoffHome.DialogResult = DialogResult.OK;
            Pump(600);
            Check(genesis.Visible && ScreenNavigation.HasChildRoute(host) && !hubButton.Enabled,
                "Full-screen Home hands off to a live Genesis fullscreen route");
            genesis.Close();
            Pump(300);
            Check(!ScreenNavigation.HasChildRoute(host) && host.Bounds == originalHostBounds && hubButton.Enabled && hubButton.Visible,
                "leaving nested fullscreen restores Side Hub bounds, visibility and enabled controls");
            Check(ControllerNavigation.Activate(hubButton) && hubClicks == 1,
                "Side Hub control accepts controller activation immediately after fullscreen exit");
            hubButton.Focus();
            Application.DoEvents();
            Check(hubButton.Focused && hubButton.Enabled && hubButton.Visible,
                "Side Hub control accepts keyboard focus immediately after fullscreen exit");
            hubButton.PerformClick();
            Check(hubClicks == 2, "Side Hub control click handler runs immediately after fullscreen exit");

            // Dismissing the fullscreen route from the Side Hub (HideAll path) must restore the same state.
            using var genesis2 = new GHelper.Library.CosmicLibraryForm();
            using var handoffHome2 = new HandoffScreen { Handoff = () => ScreenNavigation.OpenFullscreen(host, genesis2) };
            ScreenNavigation.OpenFullscreen(host, handoffHome2);
            Pump(150);
            handoffHome2.DialogResult = DialogResult.OK;
            Pump(600);
            Check(genesis2.Visible && !hubButton.Enabled, "second nested handoff opens Genesis fullscreen");
            ScreenNavigation.DismissOwnedRoutes(host);
            Pump(250);
            Check(!ScreenNavigation.HasChildRoute(host) && host.Bounds == originalHostBounds && hubButton.Enabled && hubButton.Visible,
                "dismissing nested fullscreen from the Side Hub restores enabled, interactive controls");
            int beforeDismissClick = hubClicks;
            hubButton.PerformClick();
            Check(hubClicks == beforeDismissClick + 1, "dismissed fullscreen leaves the Side Hub control clickable");
            host.Hide();
        }
        var viewport = new Panel { AutoScroll=true, Bounds=new Rectangle(0,50,360,132) };
        owner.Controls.Add(viewport);
        var pc = new Button { Text="PC", Top=2, TabIndex=0 };
        var cloud = new Button { Text="Cloud", Top=320, TabIndex=1 };
        viewport.Controls.AddRange([pc,cloud]);
        Check(ControllerNavigation.RestoreFocus(viewport,cloud) && cloud.Focused && viewport.VerticalScroll.Value>0,
            "restore original offscreen tile and scroll it into view");
        cloud.Enabled=false;
        Check(ControllerNavigation.RestoreFocus(viewport,cloud) && pc.Focused,
            "disabled previous tile falls back to first enabled control");
        cloud.Enabled=true;
        Check(ControllerNavigation.Move(viewport,pc,2) && cloud.Focused,"down selects next control");
        Check(ControllerNavigation.RestoreFocus(viewport,home) && pc.Focused,"ignore targets outside current page");
        int clicks=0;
        pc.Click+=(_,_)=>clicks++;
        Check(ControllerNavigation.Activate(pc) && clicks==1,"single controller activation");
        viewport.Hide();
        Check(!ControllerNavigation.RestoreFocus(viewport,pc),"hidden surface declines focus");
        home.Hide();
        var rail = new Panel { AutoScroll=true, Bounds=new Rectangle(0,0,73,148), AutoScrollMinSize=new Size(0,15*37) };
        HiddenScrollbars.Attach(rail);
        var outside = new Button { Text="Other", Bounds=new Rectangle(75,190,140,35) };
        owner.Controls.AddRange([rail,outside]);
        var tiles=Enumerable.Range(0,15).Select(i=>new HudSidebarButton
        {
            Text=i.ToString(), TabIndex=i, Bounds=new Rectangle(0,37*i,46,37),
            Anchor=AnchorStyles.Top|AnchorStyles.Left|AnchorStyles.Right
        }).ToArray();
        rail.Controls.AddRange(tiles);
        tiles[3].Visible=false;
        tiles[7].Enabled=false;
        var expected=tiles.Where(t=>t.Visible && t.Enabled).ToArray();
        bool Walk(IEnumerable<HudSidebarButton> path, int direction)
        {
            var order=path.ToArray();
            if (!ControllerNavigation.RestoreFocus(rail,order[0])) return false;
            for(int i=1;i<order.Length;i++)
            {
                if (!ControllerNavigation.Move(owner,order[i-1],direction,viewport)) return false;
                Application.DoEvents();
                if (!order[i].Focused || !rail.ClientRectangle.Contains(order[i].Bounds)) return false;
            }
            return true;
        }
        Check(Walk(expected,2),"rail scrolls down through every reachable sidebar button");
        Check(rail.VerticalScroll.Value>0 && !rail.HorizontalScroll.Visible,"vertical scrolling without horizontal overflow");
        Check(rail.ClientSize.Width == rail.Width && rail.VerticalScroll.Visible,
            "hidden scrollbar removes the sidebar gutter while keeping scroll range");
        ControllerNavigation.Move(owner,expected[^1],2,viewport);
        Check(expected[^1].Focused,"down at last tile stays in rail");
        Check(Walk(expected.Reverse(),1) && rail.VerticalScroll.Value==0,"walk back to first tile");
        int selected=-1;
        foreach(var tile in expected) tile.Click+=(_,_)=>selected=tile.TabIndex;
        Check(ControllerNavigation.Activate(expected[0]) && selected==0,"sidebar activation reaches intended entry");
        rail.Height=111;
        tiles[12].TabIndex=0;
        tiles[0].TabIndex=12;
        var ordered=expected.OrderBy(t=>t.TabIndex).ToArray();
        Check(Walk(ordered,2),"reordered tab sequence retained during animated layout");
        Check(Walk(ordered.Reverse(),1),"reverse reordered traversal");
        rail.AutoScrollPosition=Point.Empty;
        Check(!tiles[0].ScrollByTouch(0,-1,false) && rail.VerticalScroll.Value==0,"touch jitter stays a tap");
        Check(tiles[0].ScrollByTouch(0,-100,false) && rail.VerticalScroll.Value==100,"locked drag supports touch scroll");
        Check(tiles[0].ScrollByTouch(0,-5000,true) && rail.VerticalScroll.Value==rail.AutoScrollMinSize.Height-rail.ClientSize.Height,
            "swipe clamps at last tile");
        Check(tiles[0].ScrollByTouch(0,5000,true) && rail.VerticalScroll.Value==0,"swipe clamps at first tile");
        Check(rail.AutoScrollPosition.Y==0 && tiles[0].Top==0,"first tile visibly aligned after swipe");
        Check(ControllerNavigation.RestoreFocus(rail,tiles[1]),"restore rail focus after swipe");
        outside.Top=tiles[1].Top+rail.Top;
        Check(ControllerNavigation.RestoreFocus(rail,tiles[1]) && ControllerNavigation.Move(owner,tiles[1],8)
            && outside.Focused,"right exits rail to content");
        Check(ControllerNavigation.Move(owner,outside,4) && tiles[1].Focused,"left returns to aligned sidebar tile");
        using var slider = new Slider { Width=120, Height=22, Value=50 };
        int edits=0;
        slider.ValueChanged+=(_,_)=>edits++;
        Check(ControllerNavigation.Adjust(slider,8) && slider.Value==51 && edits==1,"right adjusts brightness once");
        Check(!ControllerNavigation.Adjust(slider,2) && slider.Value==51,"down navigates without changing brightness");
        slider.supportedValues.AddRange([10,45,60,75]);
        Check(ControllerNavigation.Adjust(slider,4) && slider.Value==45,"left selects next lower supported step");
        slider.Value=75;
        Check(ControllerNavigation.Adjust(slider,8) && slider.Value==75,"stop at last supported step");
        slider.Enabled=false;
        Check(!ControllerNavigation.Adjust(slider,4) && slider.Value==75,"unsupported slider cannot change");
        if(args.Contains("--toggles"))
        {
            using var battery = new CheckBox { ThreeState=true, CheckState=CheckState.Indeterminate, AccessibleName="Battery" };
            owner.Controls.Add(battery);
            int changes=0;
            battery.CheckStateChanged+=(_,_)=>changes++;
            foreach(var state in new[]{CheckState.Unchecked,CheckState.Checked,CheckState.Indeterminate})
                Check(ControllerNavigation.Activate(battery,owner) && battery.CheckState==state,"three-state control reaches "+state);
            Check(changes==3,"one battery event per controller activation");
            battery.Enabled=false;
            Check(!ControllerNavigation.Activate(battery,owner) && changes==3,"disabled battery state remains unchanged");
            battery.Enabled=true;
            battery.AutoCheck=false;
            Check(!ControllerNavigation.Activate(battery,owner) && changes==3,"manual-only checkbox respects AutoCheck");
            using var list=new CheckedListBox { CheckOnClick=true };
            list.Items.AddRange(["CPU","Battery flow","Configured TDP","APU power"]);
            owner.Controls.Add(list);
            list.SelectedIndex=0;
            Check(ControllerNavigation.Adjust(list,2) && list.SelectedIndex==1 && list.CheckedIndices.Count==0,"readings navigation without edits");
            Check(ControllerNavigation.Activate(list,owner) && list.CheckedIndices.Count==1 && list.GetItemChecked(1),"activate only selected reading");
            list.Enabled=false;
            Check(!ControllerNavigation.Adjust(list,2) && list.SelectedIndex==1,"disabled list cannot change");
            list.Enabled=true;
            list.Hide();
            Check(!ControllerNavigation.Activate(list,owner) && list.GetItemChecked(1),"hidden list cannot change");
        }
        if(args.Contains("--tabs"))
        {
            using var scope = new Panel {Dock=DockStyle.Fill};
            owner.Controls.Add(scope);
            scope.BringToFront();
            var tabs = new TabControl { Dock=DockStyle.Fill };
            scope.Controls.Add(tabs);
            var save = new Button {Dock=DockStyle.Bottom,Text="Save"};
            var back = new Button {Dock=DockStyle.Top,Text="Back"};
            scope.Controls.Add(save);
            scope.Controls.Add(back);
            tabs.TabPages.Add("Trailers");
            tabs.TabPages.Add(new TabPage("Unavailable"){Enabled=false});
            tabs.TabPages.Add("Downloads");
            var settings = new Panel { Dock=DockStyle.Fill, AutoScroll=true };
            tabs.TabPages[0].Controls.Add(settings);
            var toggle = new CheckBox {Top=8,Left=30,TabIndex=0};
            var seconds = new NumericUpDown {Top=760,Left=30,TabIndex=1,Value=7};
            settings.Controls.AddRange([toggle,seconds]);
            var retry = new Button {Top=8,Left=30,Text="Retry"};
            tabs.TabPages[2].Controls.Add(retry);
            tabs.Focus();
            Application.DoEvents();
            Check(ControllerNavigation.Move(scope,tabs,2) && toggle.Focused,"down enters selected media tab");
            Check(ControllerNavigation.Move(scope,toggle,2) && seconds.ContainsFocus && settings.VerticalScroll.Value>0,
                "controller reveals scrolled trailer option");
            Check(ControllerNavigation.Adjust(seconds,8) && seconds.Value==8,"edit dwell duration");
            Check(ControllerNavigation.Move(scope,seconds,2) && save.Focused,"last field exits to footer");
            Check(ControllerNavigation.Move(scope,save,1) && seconds.ContainsFocus,"footer returns to visible option");
            Check(ControllerNavigation.Move(scope,seconds,1) && toggle.Focused,"up returns to first field");
            Check(ControllerNavigation.Move(scope,toggle,1) && tabs.Focused,"first field returns to tab strip");
            Check(ControllerNavigation.Adjust(tabs,8) && tabs.SelectedIndex==2,"right skips disabled tab");
            Check(ControllerNavigation.Adjust(tabs,8) && tabs.SelectedIndex==2,"right stops at end");
            Check(ControllerNavigation.Activate(tabs) && retry.Focused,"activate enters current tab without clicking command");
            Check(ControllerNavigation.Move(scope,retry,1) && tabs.Focused && ControllerNavigation.Adjust(tabs,4) &&
                tabs.SelectedIndex==0 && seconds.Value==8,"return to edited tab preserves pending changes");
        }
        {   // Touchscreen game-wheel physics (pure math used by the Genesis carousel).
            Check(CarouselPhysics.IsDrag(15,2) && !CarouselPhysics.IsDrag(8,0) && !CarouselPhysics.IsDrag(15,30),
                "carousel distinguishes horizontal drags from taps and vertical gestures");
            Check(CarouselPhysics.MaxDrag(200,4)==800 && CarouselPhysics.MaxDrag(0,4)==0,
                "carousel drag travel is bounded by buffered cards");
            Check(CarouselPhysics.Steps(-80,0,200,4)==0 && CarouselPhysics.Steps(-400,0,200,4)==2
                && CarouselPhysics.Steps(400,0,200,4)==-2,
                "slow drags snap precisely to nearest games");
            Check(CarouselPhysics.Steps(0,4,200,4)<=-2 && CarouselPhysics.Steps(0,-4,200,4)>=2,
                "fast swipes travel across multiple games with velocity");
            Check(CarouselPhysics.Steps(0,12,200,4)==-4 && CarouselPhysics.Steps(0,-12,200,4)==4,
                "carousel momentum is clamped to buffered cards");
            Check(CarouselPhysics.Steps(0,0,200,0)==0 && CarouselPhysics.Steps(0,0,200,1)==0,
                "single-game library cannot move past its only card");
            Check(CarouselPhysics.EaseOut(0)==0 && Math.Abs(CarouselPhysics.EaseOut(.5)-.875)<.0001
                && CarouselPhysics.EaseOut(1)==1 && CarouselPhysics.EaseOut(2)==1,
                "carousel deceleration ease-out is smooth and clamped");
            Check(CarouselPhysics.WrapIndex(0,5,-1)==4 && CarouselPhysics.WrapIndex(4,5,2)==1
                && CarouselPhysics.WrapIndex(2,0,1)==-1,
                "carousel wrapping keeps selection consistent in both directions");
            double CardLeft(int offset,double slot=100,double translation=0)=> (2+offset)*slot+4+translation;
            Check(Enumerable.Range(-2,5).All(offset=>CarouselPhysics.IsCardVisible(CardLeft(offset),92,500))
                && !CarouselPhysics.IsCardVisible(CardLeft(-3),92,500)
                && !CarouselPhysics.IsCardVisible(CardLeft(3),92,500),
                "every fully visible cover is trailer-eligible regardless of distance from selection");
            Check(CarouselPhysics.IsCardVisible(CardLeft(3,translation:-40),92,500)
                && CarouselPhysics.IsCardVisible(CardLeft(-3,translation:40),92,500)
                && !CarouselPhysics.IsCardVisible(CardLeft(-3,translation:-5),92,500),
                "partially visible edge covers become eligible while completely offscreen covers suspend");
            Check(Enumerable.Range(-4,9).All(offset=>CarouselPhysics.IsCardVisible((4+offset)*100+4,92,900)),
                "distant covers in a wide shelf all qualify by viewport visibility");
        }
        if(args.Contains("--shelf"))
        {
            int Step(int index, int direction, int count=51, int cols=5, bool grid=true) =>
                LibraryScrollSurfaces.Navigate(index/24,index%24,count,24,cols,grid,direction);
            Check(Step(23,8,grid:false)==24 && Step(24,4,grid:false)==23,"carousel moves across page without skipping games");
            Check(Step(0,4,grid:false)==0 && Step(50,8,grid:false)==50,"carousel ends stay on current title");
            Check(Step(4,8)==4 && Step(5,4)==5,"grid blocks horizontal row wrap");
            Check(Step(19,2)==23 && Step(23,1)==18,"partial row clamps to existing title");
            Check(Step(22,2)==26 && Step(26,1)==22,"page change preserves valid column both ways");
            Check(Step(47,2)==50 && Step(50,2)==50,"last short page clamps safely");
            Check(Step(0,1)==0 && Step(0,8,0)==-1,"first and empty page safe");
            Check(Enumerable.Range(1,24).All(c=>Enumerable.Range(0,51).All(i=>new[]{1,2,4,8}.All(dir=>
                Step(i,dir,cols:c) is >=0 and <51))),"all grid destinations valid across 24 column counts");

            using var frame=new Panel { Bounds=new Rectangle(12,10,330,150) };
            owner.Controls.Add(frame);
            frame.BringToFront();
            var shelf=new LibraryScrollSurfaces.Carousel {AutoScroll=true,WrapContents=false,Dock=DockStyle.Fill,Padding=new Padding(4)};
            frame.Controls.Add(shelf);
            var buttons=new List<Button>();
            for (int i=0;i<24;i++)
            {
                var tile=new Panel{Size=new Size(78,98)};
                var button=new Button{Dock=DockStyle.Bottom};
                LibraryScrollSurfaces.Caption(button,"Synthetic & "+i,true,false);
                tile.Controls.Add(button);
                shelf.Controls.Add(tile);
                buttons.Add(button);
            }
            Application.DoEvents();
            Check(buttons.All(b=>b.Text==b.AccessibleName && !b.UseMnemonic && b.Text.Contains('&')),"missing covers retain literal labels");
            LibraryScrollSurfaces.Caption(buttons[0],"Synthetic & 0",true,true);
            Check(buttons[0].Text=="" && buttons[0].AccessibleName=="Synthetic & 0","compact cover preserves screen-reader label");
            LibraryScrollSurfaces.Caption(buttons[0],"Synthetic & 0",false,true);
            Check(buttons[0].Text=="Synthetic & 0","expanded caption restored");
            bool Traverse(IEnumerable<Button> sequence)
            {
                foreach(var tile in sequence)
                {
                    shelf.FocusTile(tile);
                    Application.DoEvents();
                    if(!tile.Focused || tile.Parent!.Left<0 || tile.Parent.Right>frame.ClientSize.Width)
                    {
                        Console.WriteLine($"Shelf {tile.Text} focus={tile.Focused} tile={tile.Parent?.Bounds} viewport={frame.ClientSize} offset={shelf.AutoScrollPosition} scroll={shelf.HorizontalScroll.Maximum}/{shelf.HorizontalScroll.LargeChange}");
                        return false;
                    }
                }
                return true;
            }
            Check(Traverse(buttons),"all 24 titles scroll fully into view");
            Check(Traverse(buttons.AsEnumerable().Reverse()),"reverse navigation restores first title");
            shelf.FocusTile(buttons[^1]);
            Check(shelf.AutoScrollPosition.X<0,"last title moved viewport");
            shelf.ResetViewport();
            shelf.Dock=DockStyle.None;
            shelf.Size=frame.ClientSize + new Size(SystemInformation.VerticalScrollBarWidth,SystemInformation.HorizontalScrollBarHeight);
            Check(Traverse(buttons) && Traverse(buttons.AsEnumerable().Reverse()),"clipped scrollbar layout retains every title");
            shelf.ResetViewport();
            Check(shelf.AutoScrollPosition==Point.Empty,"page reset drops old offset");
            GHelper.Library.CosmicLibraryForm.ReduceMotion=false;
            shelf.FocusTile(buttons[^1]);
            shelf.ResetViewport();
            var until=Environment.TickCount64+300;
            while(Environment.TickCount64<until){Application.DoEvents();Thread.Sleep(10);}
            Check(shelf.AutoScrollPosition==Point.Empty,"old animated scroll stays stopped on new page");
        }
        return failures == 0 ? 0 : 1;
    }
}
