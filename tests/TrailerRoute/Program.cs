using GHelper.Library;
using GHelper.UI;
using System.Diagnostics;

internal static class Program
{
    sealed class SyntheticHost : SettingsForm
    {
        public void LeaveApp() => OnDeactivate(EventArgs.Empty);
        public void ReturnToApp() => OnActivated(EventArgs.Empty);
    }
    static int checks;
    static void Check(bool pass, string reason)
    {
        if (!pass) throw new InvalidOperationException(reason);
        checks++;
    }
    static void Pump(Func<bool> ready, string reason)
    {
        var watch=Stopwatch.StartNew();
        while (!ready() && watch.Elapsed < TimeSpan.FromSeconds(8))
        {
            Application.DoEvents();
            Thread.Sleep(10);
        }
        Check(ready(),reason);
    }
    static IEnumerable<Control> Children(Control parent)
    {
        foreach (Control child in parent.Controls)
        {
            yield return child;
            foreach (var sub in Children(child)) yield return sub;
        }
    }

    [STAThread]
    static void Main(string[] args)
    {
        Application.SetHighDpiMode(HighDpiMode.DpiUnaware);
        Application.SetUnhandledExceptionMode(UnhandledExceptionMode.ThrowException);
        try
        {
            using var limit=new CancellationTokenSource(TimeSpan.FromSeconds(12));
            var clip=Path.Combine(AppConfig.Root.FullName,"fixture video.mp4");
            TrailerDownload.RunToolAsync("ffmpeg.exe",["-nostdin","-v","error","-f","lavfi","-i",
                "testsrc2=size=128x72:rate=12:duration=4","-threads","1","-c:v","libx264","-pix_fmt","yuv420p",clip],limit.Token)
                .GetAwaiter().GetResult();
            using var host=new SyntheticHost { Opacity=0, StartPosition=FormStartPosition.Manual,
                Bounds=new(-22000,-22000,1672,941), FormBorderStyle=FormBorderStyle.None, ShowInTaskbar=false };
            using var owner=new SettingsForm { TopLevel=false, FormBorderStyle=FormBorderStyle.None, Bounds=new(0,0,460,660) };
            host.Controls.Add(owner);
            host.Show();
            owner.Show();
            var game=new LibraryGame("synthetic",null,"Synthetic test game");
            var lib=new GameLibrary();
            lib.Import([game]);
            using(var stale=new CosmicLibraryForm(lib,game) { InitialGamePath="other" })
                Check(!stale.Details(true),"changed selection");
            using(var play=new CosmicLibraryForm(lib,game) { InitialGamePath=game.Path, LaunchInitialGame=true })
                Check(!play.Details(true),"play stays separate");
            if(args.Contains("--paging")) VerifyPaging(owner,lib,game);
            if(args.Contains("--activation")) VerifyActivation(host,owner,lib,game,clip);
            foreach(bool micro in new[]{true,false})
            {
                string local=Path.Combine(AppConfig.Root.FullName,micro ? "micro.mp4" : "full.mp4");
                File.Copy(clip,local);
                lib.Save(game.Path,new(Metadata:new(Trailer:"https://example.invalid/test")));
                Verify(owner,lib,game,local,micro);
                using var exclusive=File.Open(local,FileMode.Open,FileAccess.Read,FileShare.None);
                Check(exclusive.Length>0,"file released");
            }
            Console.WriteLine($"PASS WinXotic Home to fullscreen trailer route checks={checks}");
        }
        finally { AppConfig.Root.Delete(true); }
    }

    static void VerifyActivation(SyntheticHost host,SettingsForm owner,GameLibrary lib, LibraryGame game,string clip)
    {
        lib.Save(game.Path,new(Metadata:new(LocalVideo:clip)));
        using var view=new CosmicLibraryForm(lib,game);
        view.Prepare();
        ScreenNavigation.OpenFullscreen(owner,view);
        Pump(()=>view.Visible && view.IsHandleCreated,"nested playback route ready");
        Check(view.TopLevelControl==host && view.FindForm()==view,"nested library has a separate top level");
        var starts=WinXoticHealth.Playing;
        view.ActionButton.PerformClick();
        Check(view.ActionButton.Text=="Stop trailer","pending manual play");
        host.LeaveApp();
        Check(view.ActionButton.Text=="Play trailer" && WinXoticHealth.Playing==starts,
            "top-level deactivation cancels pending request");
        host.ReturnToApp();
        view.ActionButton.PerformClick();
        Pump(()=>WinXoticHealth.Playing==starts+1,"native decoder started in child");
        var player=Children(view).OfType<AxHost>().Single();
        AppConfig.Set("cosmic_trailer_stop_inactive",0);
        host.LeaveApp();
        Check(!player.IsDisposed && view.ActionButton.Text=="Stop trailer","keep playing preference respected");
        host.ReturnToApp();
        AppConfig.Set("cosmic_trailer_stop_inactive",1);
        host.LeaveApp();
        Check(player.IsDisposed && view.ActionButton.Text=="Play trailer","deactivation retires decoder synchronously");
        using(var file=File.Open(clip,FileMode.Open,FileAccess.Read,FileShare.None))
            Check(file.Length>0,"inactive decoder releases clip");
        host.ReturnToApp();
        Check(view.ActionButton.Text=="Play trailer","manual only does not autoplay after return");
        AppConfig.Set("cosmic_trailer_enabled",1);
        AppConfig.Set("cosmic_trailer_loop",0);
        AppConfig.Set("cosmic_trailer_stop_inactive",0);
        host.ReturnToApp();
        Pump(()=>WinXoticHealth.Playing==starts+2,"eligible autoplay resumes");
        Pump(()=>view.ActionButton.Text=="Play trailer","non-looping clip completes");
        AppConfig.Set("cosmic_trailer_stop_inactive",1);
        host.LeaveApp();
        AppConfig.Set("cosmic_trailer_stop_inactive",0);
        host.ReturnToApp();
        Check(view.ActionButton.Text=="Play trailer","completed non-looping clip stays stopped across focus");
        view.ShowReading("Synthetic context");
        Children(view).OfType<Button>().Single(button=>button.Text=="Back").PerformClick();
        view.RefreshPlayback();
        Check(view.ActionButton.Text=="Play trailer","completed clip stays stopped after panel close");
        view.ActionButton.PerformClick();
        Pump(()=>WinXoticHealth.Playing==starts+3,"explicit replay remains available");
        view.ActionButton.PerformClick();
        host.LeaveApp();
        host.ReturnToApp();
        Check(view.ActionButton.Text=="Resume trailers","user pause survives focus");
        AppConfig.Set("cosmic_trailer_enabled",0);
        AppConfig.Set("cosmic_trailer_loop",1);
        AppConfig.Set("cosmic_trailer_stop_inactive",1);
        var count=view.ActivationChanges;
        Check(count>=7,"top-level activation changes reached visible library");
        ScreenNavigation.DismissOwnedRoutes(owner);
        Pump(()=>!ScreenNavigation.HasChildRoute(owner),"deactivation fixture dismissed");
        host.LeaveApp();
        host.ReturnToApp();
        Check(view.ActivationChanges==count,"host no longer owns child listeners");
    }

    static void VerifyPaging(SettingsForm owner, GameLibrary lib, LibraryGame game)
    {
        using var view=new CosmicLibraryForm(lib,game);
        view.Prepare();
        var bounds=owner.Bounds;
        ScreenNavigation.OpenFullscreen(owner,view);
        Pump(()=>view.Visible && view.IsHandleCreated,"reading surface opened");
        owner.Size=new(1280,720);
        view.ShowReading("Short test");
        Application.DoEvents();
        LibraryScrollSurfaces.Description Body() => Children(view).OfType<LibraryScrollSurfaces.Description>().Single();
        Label Hint() => Children(view).OfType<Label>().Single(c=>c.Text.Contains("PgUp"));
        Check(!Body().CanPage && !Hint().Visible,"short description has no paging hint");
        var shortBody=Body();
        view.ShowReading(string.Join(Environment.NewLine,Enumerable.Range(1,120).Select(i=>"Synthetic line "+i)));
        Pump(()=>Body().CanPage && Hint().Visible,"long description enables paging");
        Check(shortBody.IsDisposed,"replaced description released");
        int FirstLine()=>Body().GetLineFromCharIndex(Body().GetCharIndexFromPosition(new Point(3,3)));
        var action=Children(view).OfType<Button>().Single(b=>b.Text=="First");
        action.Select();
        Check(view.ActiveControl==action && FirstLine()==0,"first action selected");
        Check(!view.Shoulders(0x1000,0x1000),"normal A goes to action handler");
        Check(view.Shoulders(0x1200,0x1200) && view.Shoulders(0x300,0x300) && FirstLine()==0,
            "shoulder chords cannot launch or page");
        Check(view.Shoulders(0x200,0x200) && FirstLine()>0 && view.ActiveControl==action,"RB advances without focus change");
        int next=FirstLine();
        Check(view.Shoulders(0x200,0) && FirstLine()==next,"held shoulder cannot skip pages");
        Check(view.Shoulders(0x100,0x100) && FirstLine()==0,"LB returns to beginning");
        Check(view.PanelKey(Keys.PageDown) && FirstLine()==next && view.PanelKey(Keys.PageUp)
            && FirstLine()==0,"keyboard and controller page by the same amount");
        Body().Select();
        Check(view.PanelKey(Keys.Enter) && view.ActiveControl==action,"Enter restores action focus without invoking");
        for(int i=0;i<120;i++) view.Shoulders(0x200,0x200);
        int lastY=Body().GetPositionFromCharIndex(Body().TextLength-1).Y;
        Check(FirstLine()>next && lastY>=0 && lastY < Body().ClientSize.Height,
            "final line visible");
        owner.Size=new(1672,941);
        Application.DoEvents();
        Check(Hint().Visible && view.ActiveControl==action,"resize preserves navigation");
        view.ShowReading(new string('W',6500));
        Pump(()=>Body().CanPage && Hint().Visible,"wrapped description also scrolls");
        view.Grid();
        Application.DoEvents();
        var grid=Children(view).OfType<FlowLayoutPanel>().Single();
        var first=grid.Controls[0];
        Check(grid.ClientSize == grid.Size,"hidden scrollbars preserve resized client bounds");
        first.Select();
        Check(view.PanelKey(Keys.Right) && view.ActiveControl==grid.Controls[2],"right skips disabled command");
        Check(view.PanelKey(Keys.Left) && view.ActiveControl==first,"left returns in same row");
        Check(view.PanelKey(Keys.Down) && view.ActiveControl is Button second && second.Top>first.Top &&
            second.Left==first.Left,"down moves to next visual row");
        for(int i=0;i<20;i++) view.PanelKey(Keys.Down);
        Check(grid.VerticalScroll.Value>0 && grid.ClientRectangle.IntersectsWith(view.ActiveControl!.Bounds),
            "wrapped actions scroll into view");
        for(int i=0;i<20;i++) view.PanelKey(Keys.Up);
        Check(view.ActiveControl==first && grid.VerticalScroll.Value==0 && first.Top==first.Margin.Top,
            "up returns to top and restores first row margin");
        Check(!view.PanelKey(Keys.F5),"unrelated keys untouched");
        ScreenNavigation.DismissOwnedRoutes(owner);
        Pump(()=>owner.Bounds==bounds && !ScreenNavigation.HasChildRoute(owner),"reading surface closed");
    }

    static void Verify(SettingsForm owner,GameLibrary lib,LibraryGame game,string local,bool micro)
    {
        var bounds=owner.Bounds;
        var starts=WinXoticHealth.Playing;
        using var library=new CosmicLibraryForm(lib,game) { InitialGamePath=game.Path };
        library.Prepare();
        Check(!library.Details(false),"missing title cannot open wrong hub");
        void Unavailable()=>throw new InvalidOperationException("wrong command");
        var title=new ConsoleHome.Title(game.Name,Unavailable,()=>ScreenNavigation.OpenFullscreen(owner,library),
            (_,_)=>Task.FromResult<Image?>(null));
        using var home=new ConsoleHome("SYNTHETIC TEST",[],[],[new("All",[])],[title],Unavailable,Unavailable);
        var result=ScreenNavigation.ShowFullscreenAsync(owner,home);
        Pump(()=>home.Visible && home.IsHandleCreated,"Home");
        Check(home.NavigateHome(0x4000) && !home.NavigateHome(0x4000),"Details only once");
        Pump(()=>result.IsCompleted,"Home closes");
        home.SelectedAction!();
        Button? Video()=>Children(library).OfType<Button>().FirstOrDefault(b=>b.Visible && b.Text.StartsWith("Watch"));
        Pump(()=>Video()!=null,"Game Hub");
        var button=Video()!;
        Check(!button.Enabled && !library.ActionButton.Enabled,"web link only");
        lib.AssignTrailer(game.Path,lib.Get(game.Path).Metadata!,local,micro);
        Check(!library.RefreshTrailerAssignment("other") && !button.Enabled,"unrelated completion ignored");
        Check(library.RefreshTrailerAssignment(game.Path) && button.Enabled && library.ActionButton.Enabled &&
            button.AccessibleName==(micro ? "Watch micro trailer" : "Watch trailer"),"assignment reaches both actions");
        library.ChangeSelection(new LibraryGame("other",null,"Other synthetic game"));
        Check(!button.Enabled,"selection change blocks stale Watch");
        library.ChangeSelection(game);
        Check(button.Enabled,"restoring correct selection enables Watch");
        Check(WinXoticHealth.Playing==starts,"no autoplay over prompt");
        string moved=local+".moved";
        File.Move(local,moved);
        ControllerNavigation.Activate(button,library);
        Check(!button.Enabled && button.Visible && !button.IsDisposed,"missing file keeps panel open");
        File.Move(moved,local);
        library.RefreshTrailerAssignment(game.Path);
        Check(ControllerNavigation.Activate(button,library) && button.IsDisposed,"controller activates Watch");
        Pump(()=>WinXoticHealth.Playing==starts+1,"native playback");
        var player=Children(library).OfType<AxHost>().Single();
        dynamic decoder=player.GetOcx()!;
        Check(new Uri((string)decoder.URL).LocalPath.Equals(local,StringComparison.OrdinalIgnoreCase)
            && library.ActionButton.Text=="Stop trailer","local file passed to native player");
        ScreenNavigation.DismissOwnedRoutes(owner);
        Pump(()=>player.IsDisposed && owner.Bounds==bounds,"decoder release and HUD bounds");
    }
}
