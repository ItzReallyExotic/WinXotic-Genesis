using GHelper.Library;

internal static partial class Program
{
    private sealed class Response(byte[] bytes) : HttpMessageHandler
    {
        internal int Count;
        internal bool Truncate;
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request,CancellationToken token)
        {
            if(request.RequestUri?.Host!="fixture.invalid") throw new InvalidOperationException("Unexpected provider");
            Count++;
            var body=new ByteArrayContent(bytes);
            if(Truncate) body.Headers.ContentLength=bytes.Length+1;
            return Task.FromResult(new HttpResponseMessage(System.Net.HttpStatusCode.OK){Content=body});
        }
    }

    private static async Task Migration(Form host)
    {
        using var timeout=new CancellationTokenSource(TimeSpan.FromSeconds(75));
        var token=timeout.Token;
        var root=AppConfig.Root.FullName;
        var clip=Path.Combine(root,"synthetic.mp4");
        await TrailerDownload.RunToolAsync("ffmpeg.exe",["-nostdin","-v","error","-f","lavfi","-i",
            "testsrc2=size=128x72:rate=12:duration=4","-threads","1","-c:v","libx264","-pix_fmt","yuv420p",clip],token);
        var response=new Response(File.ReadAllBytes(clip));
        using var provider=new HttpClient(response);
        var library=new GameLibrary();
        var game=new LibraryGame("test-game",null,"Synthetic game");
        var other=new LibraryGame("second-game",null,"Synthetic duplicate");
        library.Import([game,other]);
        const string url="https://fixture.invalid/trailer.mp4";
        var events=new List<string>();
        using var hidden=new CosmicLibraryForm(library,game);
        Check(!hidden.ActionButton.Enabled,"fullscreen action disabled before local assignment");
        using var queue=new LibraryMediaQueue(library,events.Add,path=>hidden.RefreshTrailerAssignment(path),(key,uri,ct,progress)=>
            TrailerDownload.CacheWithClientAsync(provider,key,uri,ct,progress,Consent(url)));
        async Task Wait()
        {
            while(queue.Busy) await Task.Delay(25,token);
        }
        response.Truncate=true;
        queue.Enqueue([game],false,true,true,url,micro:false,permission:Consent(url));
        await Wait();
        Check(queue.QueueDetails().Length==1 && !OfflineTrailer.Available(library.Get(game.Path).Metadata?.LocalVideo),
            "truncated HTTP content never assigned");
        Check(TrailerDownload.StorageSnapshot().Length==0,"failed response has no committed media");
        response.Truncate=false;
        queue.Retry(game.Path);
        await Wait();
        Check(response.Count==2 && queue.QueueDetails().Length==0,"retry uses production downloader and temporary response handler");
        Check(hidden.ActionButton.Enabled && hidden.ActionButton.Text=="Play trailer","queue completion enables hidden fullscreen action with autoplay off");
        var first=library.Get(game.Path).Metadata!;
        Check(OfflineTrailer.Available(first.LocalVideo) && first.FullSourceHash==OfflineTrailer.Fingerprint(new Uri(url)),
            "cache validated before pending assignment");
        queue.Enqueue([game],false,false,true,url,micro:true,permission:Consent(url,true));
        await Wait();
        var before=library.Get(game.Path).Metadata!;
        Check(File.Exists(before.LocalMicroVideo) && before.LocalVideo==first.LocalVideo &&
            before.MicroSourceHash==first.FullSourceHash,"micro assignment independent of full slot");
        var duplicate=Path.Combine(root,"other.mp4");
        File.Copy(before.LocalVideo,duplicate);
        library.Save(other.Path,new(Favorite:true, Metadata:new(LocalVideo:duplicate,PreviousFull:before.LocalVideo)));
        string prior=AppConfig.GetString("phase4_library_state");
        AppConfig.Storage=Path.Combine(root,"second-volume-fixture");
        var destination=TrailerDownload.Root;
        try
        {
            await TrailerMigration.CopyAsync(library,destination,new CancellationToken(true));
            throw new Exception("Ignored cancellation");
        }
        catch(OperationCanceledException) { Check(!Directory.Exists(destination),"pre-canceled migration writes nothing"); }
        AppConfig.Fail=true;
        try
        {
            await TrailerMigration.CopyAsync(library,destination,token);
            throw new Exception("Ignored commit failure");
        }
        catch(IOException ex) when(ex.Message=="fixture write failure")
        { Check(AppConfig.GetString("phase4_library_state")==prior && library.LastRelocation().Length==0,"failed path commit keeps all original assignments"); }
        finally {AppConfig.Fail=false;}
        var cached=TrailerDownload.StorageSnapshot();
        Check(cached.Length==2 && cached.All(item=>!item.Managed),"interrupted copies retained once per digest");
        var tempBytes=File.ReadAllBytes(cached[0].File);
        File.WriteAllText(cached[0].File,"mismatch");
        try {await TrailerMigration.CopyAsync(library,destination,token);throw new Exception("Tampered copy accepted");}
        catch(IOException){Check(library.Get(game.Path).Metadata==before,"tampered destination cannot replace original assignment");}
        File.WriteAllBytes(cached[0].File,tempBytes);
        var moved=await TrailerMigration.CopyAsync(library,destination,token);
        Check(moved.Titles==2 && moved.Copied==0 && moved.Reused==4 && moved.Skipped==0,"retry reuses validated existing copies");
        var after=library.Get(game.Path).Metadata!;
        var second=library.Get(other.Path);
        Check(after.LocalVideo.StartsWith(destination) && after.LocalMicroVideo.StartsWith(destination) &&
            after.LocalVideo==second.Metadata!.LocalVideo && second.Metadata.PreviousFull==after.LocalVideo &&
            second.Favorite && after.FullSourceHash==before.FullSourceHash,"all paths remapped without affecting preferences or provenance");
        Check(File.Exists(before.LocalVideo) && File.Exists(before.LocalMicroVideo) && File.Exists(duplicate),"source files retained");
        Check(library.RetainedTrailers().Contains(duplicate),"undo originals protected against cleanup");
        var again=await TrailerMigration.CopyAsync(library,destination,token);
        Check(again.Titles==0 && library.LastRelocation().Length==2,"idempotent migration retains undo");
        var persisted=AppConfig.GetString("phase4_library_state");
        AppConfig.Set("phase4_library_state","{}");
        _=new GameLibrary().Get(game.Path);
        AppConfig.Set("phase4_library_state",persisted);
        var reloaded = new GameLibrary();
        AppConfig.Set("cosmic_trailer_stop_inactive",0);
        AppConfig.Set("cosmic_trailer_loop",0);
        using(var player=new CosmicLibraryForm(reloaded,game){TopLevel=false, Dock=DockStyle.Fill})
        {
            host.Controls.Add(player);
            player.Show();
            Check(player.Selection.Path==after.LocalVideo && player.ActionButton.Enabled,"fullscreen action resolves migrated media after catalog reload");
            var playing=WinXoticHealth.Playing;
            player.ActionButton.PerformClick();
            while(WinXoticHealth.Playing==playing) await Task.Delay(25,token);
            Check(player.ActionButton.Text=="Stop trailer" && response.Count==3,"actual fullscreen action starts Windows decoder offline");
            player.RefreshPlayback();
            Check(player.ActionButton.Text=="Stop trailer","autoplay off preserves a manual clip across focus refresh");
            var snapshot = reloaded.Get(game.Path);
            reloaded.Save(game.Path,snapshot with { Metadata=null });
            player.RefreshTrailerAssignment(game.Path);
            // RefreshAssignment retires removed slots immediately, even during manual playback.
            Check(!player.ActionButton.Enabled && player.ActionButton.Text != "Stop trailer",
                "removed assignment stops playback immediately");
            player.ActionButton.PerformClick();
            Check(!player.ActionButton.Enabled,"removed assignment cannot replay");
            reloaded.Save(game.Path,snapshot);
            player.RefreshTrailerAssignment(game.Path);
            Check(player.ActionButton.Enabled && player.ActionButton.Text=="Play trailer","restored clip is playable");
            player.ActionButton.PerformClick();
            Check(player.ActionButton.Text=="Stop trailer","manual stop remains reachable after restore");
            player.ActionButton.PerformClick();
            Check(player.ActionButton.Text=="Resume trailers","fullscreen button stops playback");
            AppConfig.Set("cosmic_trailer_enabled",1);
            var started = WinXoticHealth.Playing;
            player.ActionButton.PerformClick();
            while(WinXoticHealth.Playing==started) await Task.Delay(25,token);
            var elapsed = System.Diagnostics.Stopwatch.StartNew();
            while(player.ActionButton.Text=="Stop trailer" && elapsed.Elapsed.TotalSeconds<6) await Task.Delay(40,token);
            Check(player.ActionButton.Text=="Play trailer" && WinXoticHealth.Playing == started+1,
                "natural end releases a non-looping decoder without fallback or timeout");
            player.RefreshPlayback();
            Check(player.ActionButton.Text=="Play trailer","same selection cannot restart a completed one-shot through autoplay");
            player.ActionButton.PerformClick();
            Check(player.ActionButton.Text=="Stop trailer","explicit replay after natural end is available");
            player.ActionButton.PerformClick();
        }
        var latest=library.Get(game.Path);
        library.Save(game.Path,latest with { Metadata=after with {LocalVideo=before.LocalVideo} });
        try {await TrailerMigration.UndoAsync(library,token);throw new Exception("Stale migration accepted");}
        catch(IOException){Check(library.Get(game.Path).Metadata!.LocalVideo==before.LocalVideo && library.LastRelocation().Length==2,
            "newer assignment blocks stale path rollback");}
        library.Save(game.Path,latest);
        File.AppendAllText(duplicate,"changed");
        try {await TrailerMigration.UndoAsync(library,token);throw new Exception("Changed source accepted");}
        catch(IOException){Check(library.Get(game.Path).Metadata==after,"changed original blocks whole undo");}
        File.Copy(before.LocalVideo,duplicate,true);
        Check(await TrailerMigration.UndoAsync(library,token)==2 && library.Get(game.Path).Metadata==before &&
            library.Get(other.Path).Metadata!.LocalVideo==duplicate,"verified undo restores prior paths");
        Check(File.Exists(after.LocalVideo) && File.Exists(after.LocalMicroVideo) && library.LastRelocation().Length==0,
            "undo leaves copied files intact");
        Check(!Directory.EnumerateFiles(root,"*.tmp",SearchOption.AllDirectories).Any(),"staging cleanup");
    }
}
