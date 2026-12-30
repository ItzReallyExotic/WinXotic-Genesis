using GHelper.UI;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using Command = GHelper.UI.ConsoleHome.Command;

static class Program
{
    static int checks;
    static void Check(bool ok,string label)
    {
        if(!ok) throw new Exception("FAIL "+label);
        Console.WriteLine($"PASS {++checks} {label}");
    }

    [STAThread]
    static int Main(string[] args)
    {
        Application.SetHighDpiMode(HighDpiMode.DpiUnaware);
        using (var icon = ShortcutIcon.Extract(Path.Combine(Environment.SystemDirectory,"cmd.exe")))
            Check(icon is { Width: > 0, Height: > 0 }, "local executable icon");
        Check(ShortcutIcon.Extract(Path.Combine(AppContext.BaseDirectory,"missing.exe")) == null, "missing app fallback");
        Check(ShortcutIcon.Extract("https://example.com/a.exe") == null, "no remote shortcut fetch");
        using var host = new SettingsForm { Opacity=0,StartPosition=FormStartPosition.Manual,
            Bounds=new Rectangle(-22000,-22000,1672,941), FormBorderStyle=FormBorderStyle.None, ShowInTaskbar=false };
        // WinForms clamps form sizes to the display tracking limit on handhelds.
        // Require exact coverage of the actual test surface on every display.
        var viewport = new Rectangle(Point.Empty, host.Size);
        Check(viewport.Width >= 1280 && viewport.Height >= 720, "HD fixture viewport");
        using var owner = new SettingsForm { TopLevel=false, FormBorderStyle=FormBorderStyle.None,Bounds=new(0,0,460,660) };
        host.Controls.Add(owner);

        string invoked="";
        Command Link(string label,string icon,string value="",bool current=false) =>
            new(label,icon,()=>invoked=label,value,current);
        Command[] rail=[Link("Library","\uE8FD"),Link("Add ROM","\uE710"),Link("Streaming","\uE701"),
            Link("Media","\uE8B2"),Link("Save sync","\uE895"),Link("Capture","\uE722"),Link("Shortcuts","\uE8A7"),
            Link("Tools","\uE90F"),Link("Settings","\uE713")];
        Command[] profiles=[Link("Silent","\uE8BE","8 W"), Link("Balanced","\uE9D2","13 W",true),
            Link("Turbo","\uE945","25 W"),Link("Custom","\uE9E9")];
        Command[] settings=[Link("Power limit","\uE945","13 W"),Link("Refresh rate","\uE7F4","120 Hz"),
            Link("Variable refresh","\uE7F4","Open Display"),Link("Resolution","\uE740","1920 x 1080"),
            Link("Frame limit","\uE9D9","60 FPS"),Link("Lossless Scaling","\uE740","Open Scaling"),
            Link("Frame generation","\uE950","Open GPU"),Link("Super resolution","\uE950","Open GPU"),
            Link("CPU boost","\uE950","Enabled"),Link("Fan curve","\uE713","Balanced"),
            Link("Brightness","\uE706","72%")];
        ConsoleHome.Group[] tabs=[new("All",settings),new("Display",[settings[1],settings[2],settings[3],settings[10]]),
            new("Frames",[settings[4],settings[5]]),new("GPU",[settings[6],settings[7]]),
            new("System",[settings[8],settings[9]]),new("Scaling",[settings[5]])];
        string[] names=["Nova Driftway","Snowline","Glass Harbor","Sky Circuit","Relay"];
        var games=names.Select((name,n)=>new ConsoleHome.Title(name,()=>invoked="Play "+name,()=>invoked="Details "+name,
            (banner,_)=>Task.FromResult<Image?>(Artwork(n,banner)))).ToArray();
        if(args.Contains("--preview") || args.Contains("--preview-check"))
        {
            bool check=args.Contains("--preview-check");
            var featured=settings.Select(item=>item.Name=="Brightness" ? item with { IsBrightness=true } : item).ToArray();
            ConsoleHome.Group[] sections=[..tabs,new("Battery",[Link("Charge limit","\uE83F")]),
                new("Controller",[Link("Mappings","\uE7FC")])];
            sections[0]=new("All",featured);
            sections[1]=new("Display",[featured[1],featured[2],featured[3],featured[10]]);
            using Form window=check ? new SettingsForm() : new Form();
            window.Text="WinXotic | Synthetic Home preview | Arrows, Enter, Q/E tabs, X details, Y sidebar, Esc close";
            window.BackColor=Color.FromArgb(6,10,23);
            window.MinimumSize=new Size(820,500);
            window.KeyPreview=true;
            window.ClientSize=new Size(1280,720);
            window.StartPosition=FormStartPosition.CenterScreen;
            if(check)
            {
                window.StartPosition=FormStartPosition.Manual;
                window.Location=new(-22000,-22000);
                window.ShowInTaskbar=false;
                window.Opacity=0;
            }
            owner.Dock=DockStyle.Fill;
            window.Controls.Add(owner);
            owner.Show();
            ConsoleHome? current=null;
            void HandleKey(object? sender,KeyEventArgs e)
            {
                if(e.KeyCode==Keys.Escape) { e.SuppressKeyPress=true; window.Close(); return; }
                if(current is not { IsDisposed:false } page || page.DialogResult!=DialogResult.None) return;
                int direction=e.KeyCode switch { Keys.Up=>1, Keys.Down=>2, Keys.Left=>4, Keys.Right=>8, _=>0 };
                if(direction!=0) ControllerNavigation.Move(page,page.ActiveControl,direction);
                else if(e.KeyCode==Keys.Enter) ControllerNavigation.Activate(page.ActiveControl,page);
                else if(!page.NavigateHome(e.KeyCode switch { Keys.Q=>0x100, Keys.E=>0x200, Keys.X=>0x4000, Keys.Y=>0x8000, _=>0 })) return;
                e.SuppressKeyPress=true;
            }
            window.KeyDown+=HandleKey;
            using var deadline=new System.Windows.Forms.Timer { Interval=5000 };
            deadline.Tick+=(_,_)=>window.Close();
            if(check) deadline.Start();
            int rounds=0;
            window.Shown+=async (_,_) =>
            {
                while(!window.IsDisposed && window.Visible)
                {
                    using var page=new ConsoleHome("SYNTHETIC TEST",rail,profiles,sections,games,
                        ()=>invoked="Add game",()=>invoked="All games",editSidebar:()=>invoked="Edit sidebar");
                    current=page;
                    var route=ScreenNavigation.ShowFullscreenAsync(owner,page);
                    page.Publish(["CPU 55 C","BAT -12 W","TDP 13 W","APU 10 W","FAN 2100"]);
                    page.PublishBrightness(72);
                    foreach(Control control in page.Controls)
                        control.PreviewKeyDown+=(_,e)=>
                        {
                            if(e.KeyCode is Keys.Left or Keys.Right or Keys.Up or Keys.Down or Keys.Enter)
                                e.IsInputKey=true;
                        };
                    if(check)
                    {
                        Check(page.Visible && page.Size==window.ClientSize,"preview fits window");
                        if(rounds==0)
                        {
                            window.ClientSize=new(1024,576);
                            Check(page.Size==window.ClientSize,"preview resize");
                            HandleKey(window,new KeyEventArgs(Keys.E));
                            Check(page.ActiveControl?.AccessibleName=="Display","preview tab change");
                            HandleKey(window,new KeyEventArgs(Keys.Right));
                            Check(page.ActiveControl?.AccessibleName=="Frames","preview arrow direction");
                            HandleKey(window,new KeyEventArgs(Keys.X));
                        }
                        else page.DialogResult=DialogResult.Cancel;
                    }
                    var result=await route;
                    current=null;
                    if(window.IsDisposed || !window.Visible) return;
                    if(result!=DialogResult.OK) { window.Close(); return; }
                    page.SelectedAction?.Invoke();
                    window.Text="WinXotic | Synthetic action only: "+invoked+" | Esc close";
                    rounds++;
                }
            };
            Application.Run(window);
            if(check) Check(rounds==1 && invoked=="Details Nova Driftway","synthetic action returns to preview and exits");
            return 0;
        }
        host.Show();
        owner.Show();
        var old=owner.Bounds;
        if(args.Contains("--single")) games=games.Take(1).ToArray();
        if(args.Contains("--empty")) games=[];
        using var home=new ConsoleHome("SYNTHETIC TEST",rail,profiles,tabs,games,()=>invoked="add",()=>invoked="library",cacheSurface:!args.Contains("--direct"),
            editSidebar:args.Contains("--sidebar") ? ()=>invoked="edit" : null);
        var done=ScreenNavigation.ShowFullscreenAsync(owner,home);
        Pump(()=>home.Visible && home.IsHandleCreated);
        home.Publish(["CPU 55 C","BAT -12 W","TDP 13 W","APU 10 W","FAN 2100"]);
        owner.Bounds=viewport;
        Application.DoEvents();
        Check(home.Size==viewport.Size,"actual full-screen route dimensions");
        if (args.Contains("--edges"))
        {
            Button Find(string label)=>home.Controls.OfType<Button>().Single(b=>b.Visible && b.AccessibleName==label);
            void Walk(string start,int direction,params string[] route)
            {
                var origin=Find(start);
                origin.Focus();
                Check(origin.Focused,"start "+start);
                foreach(var label in route)
                {
                    bool moved=home.Navigate(origin,direction);
                    Application.DoEvents();
                    Check(moved && Find(label).Focused,$"{start} direction {direction} expected {label}, reached {home.ActiveControl?.AccessibleName}");
                }
            }
            Walk("Refresh rate",4,"Power limit","Home");
            Walk("Power limit",8,"Refresh rate",games.Length switch {0=>"All games",1=>"Play",_=>"Previous game"});
            if(games.Length>1) Walk("Previous game",8,"Play","Details","Next game","All games","Return to HUD");
            if(games.Length==1) Walk("Play",8,"Details","All games","Return to HUD");
            Walk("Add game",8,"All games","Return to HUD");
            Walk(games.Length==0?"Add game":games[0].Name,4,"Fan curve","CPU boost","Home");
            Check(home.SelectedAction==null && invoked=="" && !done.IsCompleted,"navigation alone never launches");
            return 0;
        }
        if (args.Contains("--return-race"))
        {
            Button Find(string name)=>home.Controls.OfType<Button>().Single(button=>button.AccessibleName==name && button.Visible);
            Check(ControllerNavigation.Activate(Find("Return to HUD"),home),"request HUD return");
            ControllerNavigation.Activate(Find("Play"),home);
            Pump(()=>done.IsCompleted);
            Check(done.Result==DialogResult.Cancel && home.SelectedAction==null && owner.Bounds==old,
                "rapid Play cannot replace HUD return");
            return 0;
        }
        if (args.Contains("--spotlight"))
        {
            Button Find(string name)=>home.Controls.OfType<Button>().Single(button=>button.AccessibleName==name && button.Visible);
            var target=Find("Relay");
            target.Select();
            Check(ControllerNavigation.Activate(home.ActiveControl,home),"A selects poster");
            Check(home.ActiveControl==Find("Play") && home.SelectedAction==null && invoked=="" && !done.IsCompleted,
                "Play focused without launching");
            Check(ControllerNavigation.Activate(home.ActiveControl,home),"next press confirms Play");
            ControllerNavigation.Activate(Find("Details"),home);
            Pump(()=>done.IsCompleted);
            Check(done.Result==DialogResult.OK && owner.Bounds==old && invoked=="","HUD restored without dispatch");
            home.SelectedAction!();
            Check(invoked=="Play Relay","confirmed target survives extra input");
            return 0;
        }
        if (args.Contains("--measure")) return HomeMeasurements.Run(home);
        void Layout(ConsoleHome? page=null)
        {
            var screen=page??home;
            var items=screen.Controls.OfType<Button>().Where(b=>b.Visible).ToArray();
            Check(items.Length>25 && items.All(b=>screen.ClientRectangle.Contains(b.Bounds)),"controls in bounds");
            Check(items.All(b=>items.All(c=>b==c||!b.Bounds.IntersectsWith(c.Bounds))),"no overlapping action targets");
            Check(items.All(b=>!string.IsNullOrWhiteSpace(b.AccessibleName)),"accessible controls");
            var edges=items.ToDictionary(button=>button,button=>new[]{1,2,4,8}
                .Select(direction=>ControllerNavigation.Destination(screen,button,direction)).OfType<Button>().ToHashSet());
            foreach(bool reverse in new[]{false,true})
            {
                var reached=new HashSet<Button>{items[0]};
                var pending=new Queue<Button>(reached);
                while(pending.TryDequeue(out var item))
                {
                    foreach(var other in items)
                        if((reverse?edges[other].Contains(item):edges[item].Contains(other)) && reached.Add(other))
                            pending.Enqueue(other);
                }
                var missing=items.Except(reached).Select(button=>button.AccessibleName);
                Check(reached.Count==items.Length,(reverse?"return to sidebar":"reach every button")+" "+string.Join(", ",missing));
            }
        }
        void Click(string label)
        {
            var item=home.Controls.OfType<Button>().Single(b=>b.Visible && b.AccessibleName==label);
            Check(ControllerNavigation.Activate(item,home),"activate "+label);
        }
        void Capture(string name,ConsoleHome? page=null)
        {
            var screen=page??home;
            using var image=new Bitmap(screen.Width,screen.Height);
            screen.DrawToBitmap(image,screen.ClientRectangle);
            image.Save(Path.Combine(AppContext.BaseDirectory,name+".png"),ImageFormat.Png);
        }
        Layout();
        Capture($"console-{viewport.Width}");
        Check(HomeMeasurements.MatchesDirect(home),"cached initial pixels match direct paint");
        Check(home.AccessibleDescription?.Contains("BAT -12 W")==true,"full-screen readings reach accessibility");
        Check(!home.NavigateHome(0x300),"opposite shoulder chord ignored");
        Check(home.NavigateHome(0x100) && home.ActiveControl?.AccessibleName=="Scaling","left shoulder wraps and focuses");
        Check(home.NavigateHome(0x200) && home.ActiveControl?.AccessibleName=="All","right shoulder wraps and focuses");
        home.Publish(["BAT +19.8W","APU 13.7W","TDP 18W"]);
        Check(HomeMeasurements.MatchesDirect(home),"cached readings update after publication");
        Check(home.AccessibleDescription=="BAT +19.8W | APU 13.7W | TDP 18W","live telemetry change respects custom order");
        home.Publish(["CPU 55 C","BAT -12 W","TDP 13 W","APU 10 W","FAN 2100"]);
        void Metrics()
        {
            string[] initial=["CPU 55 C","BAT -12 W","TDP 13 W","APU 10 W","FAN 2100"];
            for(int i=0;i<initial.Length;i++)
            {
                string[] updated=[..initial];
                updated[i]="GPU 123456789 long temperature";
                home.Publish(updated);
                Check(HomeMeasurements.MatchesDirect(home,allHeader:true),"changed metric cell "+i+" at "+home.Width);
            }
            home.Publish([]);
            Check(HomeMeasurements.MatchesDirect(home,allHeader:true),"clear unavailable readings");
            home.Publish(initial);
            Check(HomeMeasurements.MatchesDirect(home,allHeader:true),"restore all readings");
            home.Publish(["GPU 60 C","APU 9 W","FAN 2222","BAT -11 W","TDP 14 W"]);
            home.Publish(initial);
            Check(HomeMeasurements.MatchesDirect(home,allHeader:true),"coalesced updates retain last value");
        }
        if(args.Contains("--readings")) Metrics();
        Click("More controls    1 / 2");
        Check(home.Controls.OfType<Button>().Any(b=>b.Visible && b.AccessibleName=="Brightness"),"second page");
        Click("Display");
        Check(!home.Controls.OfType<Button>().Any(b=>b.Visible && b.AccessibleName=="CPU boost"),"filter excludes other groups");
        Click("Next game");
        Check(HomeMeasurements.MatchesDirect(home),"cached banner updates after selection");
        Click("Relay");
        Click("Previous game");
        owner.Size=new(1280,720);
        Application.DoEvents();
        Check(home.Size==owner.Size,"resize follows actual host");
        Layout();
        Capture("console-1280");
        if(args.Contains("--readings")) Metrics();
        Check(HomeMeasurements.MatchesDirect(home),"cached layout updates after resize");
        Click("Play");
        Pump(()=>done.IsCompleted);
        Check(done.Result==DialogResult.OK && invoked=="" && owner.Bounds==old,"restore HUD before dispatch");
        home.SelectedAction!();
        Check(invoked=="Play Sky Circuit","specified fixture only");
        Check(!ScreenNavigation.HasChildRoute(owner),"no stranded route");
        {
            invoked="";
            var handoffProfiles=new[]{new Command("Profile handoff","\uE8BE",()=>invoked="handoff","Current",true,Handoff:true)};
            using var handoffHome=new ConsoleHome("SYNTHETIC TEST",rail,handoffProfiles,tabs,games,()=>{},()=>{});
            var handoffRoute=ScreenNavigation.ShowFullscreenAsync(owner,handoffHome);
            Pump(()=>handoffHome.Visible && handoffHome.IsHandleCreated);
            owner.Bounds=viewport;
            Application.DoEvents();
            var target=handoffHome.Controls.OfType<Button>().Single(b=>b.Visible && b.AccessibleName=="Profile handoff");
            ControllerNavigation.Activate(target,handoffHome);
            Check(invoked=="handoff" && !handoffRoute.IsCompleted && owner.Bounds==viewport
                && ScreenNavigation.HasChildRoute(owner) && !handoffHome.WorkspaceActive,
                "handoff action runs inside full-screen Home");
            handoffHome.DialogResult=DialogResult.Cancel;
            Pump(()=>handoffRoute.IsCompleted);
            Check(handoffRoute.Result==DialogResult.Cancel && owner.Bounds==old,
                "inline handoff exits only on explicit full-screen exit");
        }
        {
            invoked="";
            var swapRail=new[]{new Command("Library","\uE8FD",()=>invoked="library",FullscreenHandoff:true)};
            using var swapHome=new ConsoleHome("SYNTHETIC TEST",swapRail,profiles,tabs,games,()=>{},()=>{});
            using var destination=new Form { FormBorderStyle=FormBorderStyle.None, StartPosition=FormStartPosition.Manual };
            bool opened=false;
            swapHome.HandoffAction=()=>{ opened=true; ScreenNavigation.OpenFullscreen(owner,destination); };
            var swapRoute=ScreenNavigation.ShowFullscreenAsync(owner,swapHome);
            Pump(()=>swapHome.Visible && swapHome.IsHandleCreated);
            owner.Bounds=viewport;
            Application.DoEvents();
            var libraryButton=swapHome.Controls.OfType<Button>().Single(b=>b.Visible && b.AccessibleName=="Library");
            ControllerNavigation.Activate(libraryButton,swapHome);
            Pump(()=>swapRoute.IsCompleted);
            swapHome.SelectedAction?.Invoke();
            Check(swapRoute.Result==DialogResult.OK && opened && invoked=="library"
                && ScreenNavigation.HasChildRoute(owner) && owner.Width>=1600 && owner.Height>=900,
                "Library handoff keeps owner fullscreen and opens destination");
            destination.DialogResult=DialogResult.Cancel;
            Pump(()=>!ScreenNavigation.HasChildRoute(owner));
            Application.DoEvents();
            Check(owner.Bounds==old && !ScreenNavigation.HasChildRoute(owner),"destination close restores HUD");
            owner.Bounds=old;
        }
        {
            invoked="";
            var pageParent=new Panel();
            using var pageContent=new Panel { Dock=DockStyle.Fill, AccessibleName="Synthetic HUD page" };
            pageParent.Controls.Add(pageContent);
            int closed=0;
            Command[] workspaceRail=[new("Streaming","\uE701",()=>{},Handoff:true,
                Workspace:home=>{ invoked="run"; home.OpenWorkspace("Streaming",pageContent,()=>closed++); })];
            using var workspaceHome=new ConsoleHome("SYNTHETIC TEST",workspaceRail,profiles,tabs,games,()=>{},()=>{});
            var workspaceRoute=ScreenNavigation.ShowFullscreenAsync(owner,workspaceHome);
            Pump(()=>workspaceHome.Visible && workspaceHome.IsHandleCreated);
            owner.Bounds=viewport;
            Application.DoEvents();
            var streaming=workspaceHome.Controls.OfType<Button>().Single(b=>b.Visible && b.AccessibleName=="Streaming");
            ControllerNavigation.Activate(streaming,workspaceHome);
            Check(workspaceHome.WorkspaceActive && pageContent.Parent!=pageParent && invoked=="run"
                && !workspaceRoute.IsCompleted && ScreenNavigation.HasChildRoute(owner)
                && workspaceHome.WorkspaceNavigationScope==pageContent,
                "workspace page opens inside full-screen Home");
            Check(!workspaceHome.NavigateHome(0x4000),"workspace blocks hidden menu shortcuts");
            Check(workspaceHome.HandleBack() && !workspaceHome.WorkspaceActive && pageContent.Parent==pageParent
                && pageContent.Dock==DockStyle.Fill && closed==1 && !workspaceRoute.IsCompleted
                && workspaceHome.WorkspaceNavigationScope==null,
                "Back returns to previous full-screen menu");
            int externalClosed=0;
            using var externalHome=new ConsoleHome("SYNTHETIC TEST",rail,profiles,tabs,games,()=>{},()=>{});
            externalHome.OpenExternalWorkspace("External workspace",()=>externalClosed++,pageContent);
            Check(externalHome.WorkspaceActive && externalHome.WorkspaceNavigationScope==pageContent
                && externalHome.HandleBack() && !externalHome.WorkspaceActive && externalClosed==1,
                "external workspace uses host controls and returns to menu");
            workspaceHome.DialogResult=DialogResult.Cancel;
            Pump(()=>workspaceRoute.IsCompleted);
            Check(workspaceRoute.Result==DialogResult.Cancel && owner.Bounds==old&&ScreenNavigation.HasChildRoute(owner)==false,
                "workspace route closes only on explicit HUD return");
            owner.Bounds=old;
        }
        {
            int hits=0; bool toggle=false;
            var nativePage=new FeaturePage { Title="Capture", Subtitle="Screenshots, recording and Xbox Game Bar", Status=()=>"Ready." };
            nativePage.Add(
                new FeatureAction { Title="Take a screenshot", Icon="\uE722", Hint="Send Win+Shift+S", Run=()=>hits++ },
                new FeatureAction { Title="Toggle game recording", Icon="\uE722", Hint="Send Win+Alt+R", Run=()=>hits++ },
                new FeatureAction { Title="Open Xbox Game Bar", Icon="\uE9D9", Hint="Send Win+G", Run=()=>hits++ },
                new FeatureToggle { Title="Capture overlay", Icon="\uE722", Hint="Keep controls visible", Get=()=>toggle, Set=value=>toggle=value });
            using(var nativePreview=new Form { ClientSize=new Size(1434,688), FormBorderStyle=FormBorderStyle.None,
                StartPosition=FormStartPosition.Manual, Location=new(-22000,-22000), ShowInTaskbar=false })
            using(var standalone=new FeaturePageView(nativePage))
            {
                standalone.Dock=DockStyle.Fill;
                nativePreview.Controls.Add(standalone);
                nativePreview.Show();
                Application.DoEvents();
                standalone.FocusFirst();
                Pump(()=>standalone.Tiles[0].Focused);
                Application.DoEvents();
                using var bitmap=new Bitmap(nativePreview.ClientSize.Width,nativePreview.ClientSize.Height);
                nativePreview.DrawToBitmap(bitmap,nativePreview.ClientRectangle);
                bitmap.Save(Path.Combine(AppContext.BaseDirectory,"native-feature-standalone.png"),ImageFormat.Png);
                Check(standalone.Tiles.All(t=>t.Visible && t.Width>0 && t.Height>0 && t.Parent!=null && t.Parent.ClientRectangle.IntersectsWith(t.Bounds)),"native page tiles sized inside viewport");
            }
            Command[] nativeRail=[new("Capture","\uE722",()=>{},Handoff:true,Workspace:home=>home.OpenFeaturePage(nativePage))];
            using var nativeHome=new ConsoleHome("SYNTHETIC TEST",nativeRail,profiles,[new("All",settings)],games,()=>{},()=>{});
            var nativeRoute=ScreenNavigation.ShowFullscreenAsync(owner,nativeHome);
            Pump(()=>nativeHome.Visible && nativeHome.IsHandleCreated);
            owner.Bounds=viewport;
            Application.DoEvents();
            var railCapture=nativeHome.Controls.OfType<Button>().Single(b=>b.Visible && b.AccessibleName=="Capture");
            railCapture.Focus();
            Check(ControllerNavigation.Activate(railCapture,nativeHome),"native page tile is reachable");
            var view=nativeHome.WorkspaceNavigationScope as FeaturePageView;
            Check(nativeHome.WorkspaceActive && view!=null && view.Tiles.Count==4 && view.Width>1000 && view.Height>500 && !nativeRoute.IsCompleted
                && ScreenNavigation.HasChildRoute(owner) && owner.Bounds==viewport,
                "native feature page opens inside full-screen Home");
            Pump(()=>view!.Tiles[0].Focused);
            Check(view.Tiles[0].Focused,"native page focuses first control");
            Check(ControllerNavigation.Move(view,null,8) && view.Tiles[1].Focused,"native page right moves inside row");
            Check(ControllerNavigation.Move(view,null,2) && view.Tiles[3].Focused,"native page down moves to next row");
            Check(ControllerNavigation.Activate(view.Tiles[3],nativeHome) && toggle && !nativeRoute.IsCompleted,"native toggle changes state inside page");
            Check(ControllerNavigation.Move(view,null,4) && view.Tiles[2].Focused,"native page left moves to paired action");
            Check(ControllerNavigation.Activate(view.Tiles[2],nativeHome) && hits==1 && nativeHome.WorkspaceActive,"native action runs without leaving fullscreen");
            Check(nativeHome.HandleBack() && !nativeHome.WorkspaceActive && !nativeRoute.IsCompleted && railCapture.Focused,"native page Back returns to Home and restores focus");
            nativeHome.DialogResult=DialogResult.Cancel;
            Pump(()=>nativeRoute.IsCompleted);
            Check(nativeRoute.Result==DialogResult.Cancel && owner.Bounds==old,"native page exit only on explicit full-screen exit");
            owner.Bounds=old;
        }
        if(args.Contains("--reference"))
        {
            var featured=settings.Select(item=>item.Name=="Brightness" ? item with { IsBrightness=true } : item).ToArray();
            ConsoleHome.Group[] showcaseTabs=[..tabs,new("Battery",[Link("Charge limit","\uE83F")]),
                new("Controller",[Link("Mappings","\uE7FC")])];
            showcaseTabs[0]=new("All",featured);
            showcaseTabs[1]=new("Display",[featured[1],featured[2],featured[3],featured[10]]);
            using var showcase=new ConsoleHome("SYNTHETIC TEST",rail,profiles,showcaseTabs,games,
                ()=>invoked="add",()=>invoked="library",editSidebar:()=>invoked="edit");
            var shown=ScreenNavigation.ShowFullscreenAsync(owner,showcase);
            Pump(()=>showcase.Visible && showcase.IsHandleCreated);
            showcase.Publish(["CPU 55 C","BAT -12 W","TDP 13 W","APU 10 W","FAN 2100"]);
            Button Item(string label)=>showcase.Controls.OfType<Button>().Single(b=>b.Visible && b.AccessibleName==label);
            void Tap(string label)=>Check(ControllerNavigation.Activate(Item(label),showcase),"access "+label);
            foreach(int? sample in new int?[]{null,-1,101,0,100,72})
            {
                showcase.PublishBrightness(sample);
                Check(Item("Brightness").AccessibleDescription==(sample is >=0 and <=100 ? $"{sample}%" : "Unavailable"),"LCD range "+sample);
            }
            foreach(var size in new[]{viewport.Size,new Size(1280,720)})
            {
                owner.Size=size;
                Application.DoEvents();
                Layout(showcase);
                Capture("console-reference-"+size.Width,showcase);
            }
            showcaseTabs[0]=new("All",[..featured,Link("Additional control","\uE950")]);
            Tap("All");
            Layout(showcase);
            Tap("More    1 / 2");
            Check(Item("Additional control").Visible && Item("Brightness").Visible,"brightness coexists with extra page");
            Tap("Display");
            Tap("Next game");
            Tap("Home");
            Check(showcase.ActiveControl?.AccessibleName=="All" && Item("CPU boost").Visible,"Home resets category");
            Tap("Brightness");
            Pump(()=>shown.IsCompleted);
            Check(shown.Result==DialogResult.OK && owner.Bounds==old && invoked=="Play Sky Circuit","defer brightness route");
            showcase.SelectedAction!();
            Check(invoked=="Brightness","brightness opens existing control");
        }
        // Each reroute goes through the production route and activation logic. No command here
        // is bound to a device, URI, shell, live profile, or executable.
        foreach(var command in rail.Concat(profiles).Concat(settings).Select(item=>item.Name)
            .Concat(new[]{"Details","Add game","All games","Return to HUD"}))
        {
            invoked="";
            owner.Bounds=old;
            using var page=new ConsoleHome("SYNTHETIC TEST",rail,profiles,tabs,games,
                ()=>invoked="Add game",()=>invoked="All games");
            var result=ScreenNavigation.ShowFullscreenAsync(owner,page);
            Pump(()=>page.Visible && page.IsHandleCreated);
            owner.Size=viewport.Size;
            if(command=="Brightness")
                ControllerNavigation.Activate(page.Controls.OfType<Button>().Single(b=>b.Visible && b.AccessibleName=="Display"),page);
            var button=page.Controls.OfType<Button>().Single(b=>b.Visible && b.AccessibleName==command);
            ControllerNavigation.Activate(button,page);
            if(command=="Add game")
            {
                Check(invoked=="Add game" && !result.IsCompleted && owner.Bounds==viewport
                    && ScreenNavigation.HasChildRoute(owner),
                    "Add game opens inside full-screen Home");
                page.DialogResult=DialogResult.Cancel;
                Pump(()=>result.IsCompleted);
                Check(result.Result==DialogResult.Cancel && owner.Bounds==old && !ScreenNavigation.HasChildRoute(owner),
                    "Add game keeps Home until explicit full-screen exit");
                continue;
            }
            Pump(()=>result.IsCompleted);
            if(result.Result==DialogResult.OK) page.SelectedAction!();
            var expected=command switch {"Details"=>"Details Nova Driftway","Return to HUD"=>"",_=>command};
            Check(invoked==expected && !page.KeepFullscreenOnHandoff && owner.Bounds==old
                && !ScreenNavigation.HasChildRoute(owner),
                "dispatch and restore "+command);
        }
        if(args.Contains("--profiles"))
        {
            foreach(var (count,current) in new[]{(5,-1),(20,18)})
            {
                var entries=Enumerable.Range(0,count).Select(k=>Link("Profile "+k,"\uE9E9","Target 12 W",k==current)).ToArray();
                invoked="";
                using var profileHome=new ConsoleHome("SYNTHETIC TEST",rail,entries,tabs,[],()=>{},()=>{});
                var result=ScreenNavigation.ShowFullscreenAsync(owner,profileHome);
                Pump(()=>profileHome.Visible && profileHome.IsHandleCreated);
                owner.Size=new(1280,720);
                var more=profileHome.Controls.OfType<Button>().SingleOrDefault(b=>b.Visible && b.AccessibleName=="More modes");
                Check(more!=null,"more than four performance profiles have a pager");
                var visited=new HashSet<string>();
                var pages=current>=0 ? (count-1+1)/2 : (count+2)/3;
                for(int page=1;page<=pages;page++)
                {
                    var shown=profileHome.Controls.OfType<Button>().Where(b=>b.Visible && b.AccessibleName!.StartsWith("Profile ")).ToArray();
                    if(current>=0) Check(shown.Any(b=>b.AccessibleName=="Profile "+current),"active profile stays visible");
                    foreach(var entry in shown) visited.Add(entry.AccessibleName!);
                    Check(more!.AccessibleDescription==$"Page {page} of {pages}" && ControllerNavigation.Activate(more,profileHome)
                        && invoked=="" && !result.IsCompleted,"page changes without applying a profile");
                }
                Check(visited.SetEquals(entries.Select(e=>e.Name)),"all configured performance modes reachable");
                Check(more!.AccessibleDescription==$"Page 1 of {pages}","profile pager wraps");
                ControllerNavigation.Activate(more,profileHome);
                var target=profileHome.Controls.OfType<Button>().Single(b=>b.Visible && b.AccessibleName=="Profile 3");
                Check(ControllerNavigation.Activate(target,profileHome) && invoked=="","rebound tile defers dispatch until HUD restoration");
                Pump(()=>result.IsCompleted);
                profileHome.SelectedAction!();
                Check(invoked=="Profile 3" && owner.Bounds==old,"second page routes exact identity");
            }
        }
        if(args.Contains("--sidebar"))
        {
            foreach(bool byKey in new[]{true,false})
            {
                invoked="";
                using var editor=new ConsoleHome("SYNTHETIC TEST",rail,profiles,tabs,games,
                    ()=>{},()=>{},editSidebar:()=>invoked="edit");
                var route=ScreenNavigation.ShowFullscreenAsync(owner,editor);
                Pump(()=>editor.Visible && editor.IsHandleCreated);
                var button=editor.Controls.OfType<Button>().Single(b=>b.AccessibleName=="Edit sidebar");
                Check(!editor.NavigateHome(0xc000),"ignore X and Y chord");
                Check(byKey ? editor.NavigateHome(0x8000) : ControllerNavigation.Activate(button,editor),
                    "choose sidebar editor");
                Check(invoked=="edit" && !route.IsCompleted && owner.Bounds==Screen.FromControl(owner).Bounds,
                    "sidebar editor opens inside full-screen Home");
                editor.DialogResult=DialogResult.Cancel;
                Pump(()=>route.IsCompleted);
                Check(route.Result==DialogResult.Cancel && owner.Bounds==old,
                    "sidebar editor returns only on explicit full-screen exit");
                owner.Bounds=old;
            }
            using var posters=new ConsoleHome("SYNTHETIC TEST",rail,profiles,tabs,games,()=>{},()=>{});
            var active=ScreenNavigation.ShowFullscreenAsync(owner,posters);
            Pump(()=>posters.Visible && posters.IsHandleCreated);
            Check(!posters.NavigateHome(0x8000),"disabled without editor binding");
            var poster=posters.Controls.OfType<Button>().Single(b=>b.AccessibleName=="Relay");
            poster.Select();
            Check(posters.ActiveControl==poster && posters.NavigateHome(0x4000),"X on focused poster");
            Pump(()=>active.IsCompleted);
            posters.SelectedAction!();
            Check(invoked=="Details Relay","focused poster wins over previous selection");

            using var commands=new FlowLayoutPanel { Dock=DockStyle.Bottom, Height=80 };
            int writes=0;
            var up=new Button { Text="Move up", Enabled=false };
            var down=new Button { Text="Move down" };
            down.Click+=(_,_)=>writes++;
            commands.Controls.AddRange([up,down]);
            using var list=new SidebarDestinationList(commands) { Dock=DockStyle.Fill };
            owner.Controls.AddRange([commands,list]);
            list.Items.AddRange(["One","Two","Three","Four"]);
            Check(!ControllerNavigation.Activate(list,owner),"no command for empty selection");
            list.SelectedIndex=1;
            Check(ControllerNavigation.Activate(list,owner) && owner.ActiveControl==down &&
                list.SelectedIndex==1 && writes==0,"A keeps middle selection and skips disabled command");
            Check(ControllerNavigation.Activate(down,owner) && writes==1,"second A runs selected command once");
        }
        if(args.Contains("--readings"))
        {
            using var commands=new FlowLayoutPanel { Dock=DockStyle.Bottom, Height=80 };
            var move=new Button { Text="Move up" };
            commands.Controls.Add(move);
            using var readings=new HudReadingList(commands) { Dock=DockStyle.Fill, CheckOnClick=true };
            owner.Controls.AddRange([commands,readings]);
            readings.Items.AddRange(["CPU","GPU","Battery","Fan"]);
            readings.SelectedIndex=1;
            Check(ControllerNavigation.Activate(readings,owner) && readings.GetItemChecked(1),"A checks reading");
            Check(ControllerNavigation.Adjust(readings,8) && owner.ActiveControl==move &&
                readings.SelectedIndex==1 && readings.GetItemChecked(1),"Right enters commands preserving middle row");
            Check(ControllerNavigation.Activate(readings,owner) && !readings.GetItemChecked(1),"A clears reading");
        }
        using var details=new ConsoleHome("SYNTHETIC TEST",rail,profiles,tabs,games,()=>{},()=>{});
        invoked="";
        var detailRoute=ScreenNavigation.ShowFullscreenAsync(owner,details);
        Pump(()=>details.Visible && details.IsHandleCreated);
        Check(details.NavigateHome(0x4000) && !details.NavigateHome(0x4000),"X dispatches once");
        Pump(()=>detailRoute.IsCompleted);
        details.SelectedAction!();
        Check(invoked=="Details Nova Driftway" && owner.Bounds==old,"details restore route");
        using var empty=new ConsoleHome("SYNTHETIC TEST",rail,profiles,tabs,[],()=>invoked="Add game",()=>invoked="All games");
        var close=ScreenNavigation.ShowFullscreenAsync(owner,empty);
        Pump(()=>empty.Visible && empty.IsHandleCreated);
        owner.Size=new Size(1280,720);
        Check(!empty.Controls.OfType<Button>().Any(b=>b.AccessibleName is "Play" or "Details"),"empty library has no target actions");
        Check(!empty.NavigateHome(0x4000),"X inactive without a game");
        foreach(var tab in tabs)
        {
            var group=empty.Controls.OfType<Button>().Single(b=>b.Visible && b.AccessibleName==tab.Name);
            ControllerNavigation.Activate(group,empty);
            Check(tab.Items.Take(10).All(item=>empty.Controls.OfType<Button>().Any(b=>b.Visible && b.AccessibleName==item.Name)),
                "select category "+tab.Name);
        }
        ControllerNavigation.Activate(empty.Controls.OfType<Button>().Single(b=>b.AccessibleName=="Return to HUD"),empty);
        Pump(()=>close.IsCompleted);
        Check(close.Result==DialogResult.Cancel && empty.SelectedAction==null,"back does not trigger an action");
        return 0;
    }

    static void Pump(Func<bool> ready)
    {
        long end=Environment.TickCount64+3000;
        while(!ready() && Environment.TickCount64<end) { Application.DoEvents(); Thread.Sleep(5); }
        if(!ready()) throw new TimeoutException("route did not settle");
    }

    static Image Artwork(int index,bool banner)
    {
        Color[] tones=[Color.DarkOrchid, Color.CornflowerBlue, Color.Coral, Color.MediumSeaGreen, Color.HotPink];
        int width=banner?805:160, height=banner?530:220;
        var art=new Bitmap(width,height);
        using var g=Graphics.FromImage(art);
        g.SmoothingMode=SmoothingMode.AntiAlias;
        g.ScaleTransform(width/800f,height/520f);
        using var sky=new LinearGradientBrush(new Rectangle(0,0,800,520),Color.FromArgb(7,6,44),tones[index],90);
        g.FillRectangle(sky,0,0,800,520);
        var rnd=new Random(index);
        for(int i=0;i<240;i++) g.FillEllipse(Brushes.White,rnd.Next(800),rnd.Next(320),2,2);
        using var sun=new LinearGradientBrush(new Rectangle(0,40,800,250),Color.FromArgb(240,231,197),Color.FromArgb(254,70,104),90);
        var x=370+16*index;
        g.FillEllipse(sun,x,53,211,211);
        for(int i=0;i<8;i++)g.FillRectangle(sky,x,169+i*12,212,2+i);
        for(int layer=0;layer<4;layer++)
        {
            using var land=new SolidBrush(Color.FromArgb(90-layer*19,57-layer*13,130-layer*24));
            var points=Enumerable.Range(0,27).Select(i=>new Point(i*32,
                137+layer*47+rnd.Next(95)+(int)(70*Math.Sin(i*.16)))).Append(new(832,520)).Append(new(0,520)).ToArray();
            g.FillPolygon(land,points);
        }
        using var pen=new Pen(Color.Aqua,3);
        g.DrawBezier(pen,500,330,300,360,870,370,402,520);
        g.DrawBezier(pen,500,330,310,360,890,370,541,520);
        return art;
    }
}
