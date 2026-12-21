using GHelper.Library;
using System.Text.Json;

internal static partial class Program
{
    private static int passed;
    private static void Check(bool yes, string label)
    {
        if (!yes) throw new InvalidOperationException("FAIL "+label);
        Console.WriteLine($"PASS {++passed:D2} {label}");
    }

    private sealed class Host : Form
    {
        protected override bool ShowWithoutActivation => true;
    }

    [STAThread]
    public static int Main(string[] args)
    {
        using var form = new Host { ShowInTaskbar=false, FormBorderStyle=FormBorderStyle.None,
            StartPosition=FormStartPosition.Manual, Bounds=new Rectangle(-20000,-20000,320,180) };
        int result=1;
        form.Shown+=async (_,_) =>
        {
            try
            {
                if (args.Contains("--reassign"))
                {
                    using var surface=new Panel { Dock=DockStyle.Fill };
                    using var art=new PictureBox { Dock=DockStyle.Fill };
                    form.Controls.Add(surface);
                    surface.Controls.Add(art);
                    using var trailer=new LibraryTrailer(surface,art);
                    string Clip(string name)
                    {
                        string file=Path.Combine(AppConfig.Root.FullName,name+".mp4");
                        File.WriteAllBytes(file,[1,2,3]);
                        return file;
                    }
                    var slots=new LibraryMetadata(LocalVideo:Clip("full"));
                    trailer.PlaySelected(OfflineTrailer.Resolve(slots,0),slots);
                    var updated=slots with { LocalMicroVideo=Clip("micro") };
                    trailer.RefreshAssignment(updated);
                    Check(trailer.HasRequest && trailer.ManualFor(updated) && !trailer.ManualFor(slots),"late fallback attached without stopping manual playback");
                    var edited=updated with { LocalMicroVideo=Clip("replacement") };
                    trailer.RefreshAssignment(edited);
                    Check(trailer.ManualFor(edited) && !trailer.ManualFor(updated),"replacement fallback retained");
                    trailer.RefreshAssignment(edited with { LocalVideo="" });
                    Check(!trailer.HasRequest,"removed full slot cancels pending playback");
                    trailer.PlaySelected(OfflineTrailer.Resolve(edited,2),edited);
                    trailer.RefreshAssignment(edited with { LocalVideo=Clip("different") });
                    Check(!trailer.HasRequest,"replaced followup cancels pending sequence");
                    trailer.PlaySelected(OfflineTrailer.Resolve(edited,1),edited);
                    trailer.RefreshAssignment(null);
                    Check(!trailer.HasRequest && surface.Controls.Count==1 && art.Visible,"clearing slots retires pending micro before decoder start");
                }
                else if (args.Contains("--same-asset"))
                {
                    var full=Path.Combine(AppConfig.Root.FullName,"shared.mp4");
                    File.WriteAllBytes(full,[1,2,3]);
                    var alias=Path.Combine(AppConfig.Root.FullName,".","shared.mp4");
                    var pair=new LibraryMetadata(LocalVideo:full,LocalMicroVideo:alias);
                    Check(OfflineTrailer.Resolve(pair,2)==new OfflineTrailer(full),"single play for deduplicated clips");
                    Check(OfflineTrailer.Resolve(pair,1)==new OfflineTrailer(alias,true),"explicit micro mode retained");
                    Check(OfflineTrailer.Resolve(pair,0).Alternate(pair).Path==null,"no retry through alias");
                    Check(OfflineTrailer.Resolve(pair,1).Alternate(pair).Path==null,"no reverse retry through alias");
                    Check(OfflineTrailer.Resolve(pair,3).Path==null && OfflineTrailer.Resolve(pair,3,true).Path==full,"manual playback in static mode");
                    Check(!OfflineTrailer.Available(@"/\invalid.example\fixtures\fake.mp4"),"mixed UNC rejected before access");
                }
                else if (args.Contains("--interruption")) await Interruption();
                else if (args.Contains("--permissions")) await Permissions(form);
                else if (args.Contains("--migration")) await Migration(form);
                else if (args.Contains("--bulk")) await Bulk();
                else if (args.Contains("--replay")) await Replay();
                else await Run(form,args.Contains("--player"));
                result=0;
            }
            catch(Exception e) { Console.Error.WriteLine(e); }
            finally { form.Close(); }
        };
        try { Application.Run(form); }
        finally { AppConfig.Root.Delete(true); }
        return result;
    }

    private static TrailerPermission Consent(string url,bool micro=false) =>
        new(OfflineTrailer.Fingerprint(new Uri(url)),micro,true,true);

    static async Task Permissions(Form owner)
    {
        using var timeout=new CancellationTokenSource(TimeSpan.FromSeconds(12));
        var token=timeout.Token;
        const string source="https://www.youtube.com/watch?v=fixture0001";
        const string changed="https://www.youtube.com/watch?v=fixture0002";
        const string steam="https://video.steamstatic.com/fixture.mp4";
        var permission=Consent(source);
        var uri=new Uri(source);
        Check(!TrailerPermission.Allows(permission with {Rights=false},uri,false),"platform alone rejected");
        Check(!TrailerPermission.Allows(permission with {Platform=false},uri,false),"rights alone rejected");
        Check(!TrailerPermission.Allows(permission,new Uri(changed),false),"source mismatch rejected");
        Check(!TrailerPermission.Allows(permission,uri,true),"scope mismatch rejected");
        Check(TrailerPermission.Allows(permission,uri,false),"both attestations for exact video and slot");
        var saved=new LibraryMetadata(Trailer:source, AuthorizedTrailer:true, Permission:permission);
        Check(saved.WithTrailer(changed,true).Permission==null && saved.WithTrailer("",false).Permission==null,
            "changing or revoking a saved link invalidates permission");
        var response=new Response([1,2,3]);
        using var client=new HttpClient(response);
        foreach(string blocked in new[]{ "https://youtube.googleapis.com/youtube/v3/video.mp4",
            "https://www.googleapis.com/youtube/v3/video.mp4","https://www.youtube.com/clip.mp4",
            "https://cdn.googlevideo.com/media.mp4","https://youtu.be/fixture0001?v=x&v=y" })
        {
            bool denied=false;
            try { await TrailerDownload.CacheWithClientAsync(client,"fixture",new Uri(blocked),token,permission:Consent(blocked)); }
            catch(InvalidOperationException){ denied=true; }
            Check(denied && response.Count==0,"API and unsupported video endpoints blocked before transfer");
        }
        foreach(var grant in new TrailerPermission?[]{null,permission with {Platform=false},Consent(changed)})
        {
            bool denied=false;
            try {await TrailerDownload.CacheWithClientAsync(client,"fixture",uri,token,permission:grant);}
            catch(InvalidOperationException){denied=true;}
            Check(denied && response.Count==0,"native adapter refuses missing or altered permission before tool invocation");
        }
        var library=new GameLibrary();
        var a=new LibraryGame("a",null,"First synthetic game");
        var b=new LibraryGame("b",null,"Second synthetic game");
        var c=new LibraryGame("c",null,"Third synthetic game");
        var d=new LibraryGame("d",null,"Synthetic saved source");
        library.Import([a,b,c,d]);
        var legacy=new {a.Path, Url=source, Trailer=true,Replace=true,OriginalSlot=""};
        var edited=new {b.Path, Url=changed, Trailer=true,Replace=true,OriginalSlot="",Permission=permission};
        var intact=new {c.Path, Url=source, Trailer=true,Replace=true,OriginalSlot="",Permission=permission};
        AppConfig.Set("cosmic_media_queue",JsonSerializer.Serialize(new object[]{legacy,edited,intact}));
        var calls=new List<(string path,string uri)>();
        using var queue=new LibraryMediaQueue(library,_=>{},_=>{},(path,url,_,_)=>{
            calls.Add((path,url.AbsoluteUri));
            throw new IOException("isolated fixture");
        });
        async Task Wait(){while(queue.Busy) await Task.Delay(20,token);}
        queue.ResumeWork();
        await Wait();
        Check(calls.SequenceEqual(new[]{(c.Path,source)}) &&
            queue.QueueDetails().Count(line=>line.Contains("Permission required"))==2,
            "resume dispatches approved work while retaining two blocked jobs");
        queue.Retry(a.Path);
        await Wait();
        Check(calls.Count==1 && AppConfig.GetString("cosmic_media_queue").Contains(changed),"retry cannot authorize legacy or edited rows");
        Check(!queue.Enqueue([a],false,true,true,source) &&
            !queue.Enqueue([a],false,true,true,source,permission:permission with {Platform=false}) &&
            !queue.Enqueue([a],false,false,true,source,micro:true,permission:permission),
            "manual calls cannot bypass confirmation");
        Check(queue.Enqueue([a],false,true,true,source,permission:permission),"explicit reapproval accepted");
        await Wait();
        Check(calls.Count==2 && calls.Last()==(a.Path,source) && queue.QueueDetails().Length==3 &&
            queue.QueueDetails().Count(line=>line.Contains("Permission required"))==1,
            "reapproval replaces only matching legacy job");
        void Review(bool accept)
        {
            GHelper.UI.ScreenNavigation.InspectDialog=dialog=>
            {
                var list=dialog.Controls.OfType<ListBox>().Single();
                list.SelectedIndex=Enumerable.Range(0,list.Items.Count).Single(index=>list.Items[index]!.ToString()!.Contains("Permission required"));
                GHelper.UI.ScreenNavigation.InspectDialog=prompt=>
                {
                    var checks=prompt.Controls.OfType<CheckBox>().ToArray();
                    var allow=prompt.Controls.OfType<FlowLayoutPanel>().Single().Controls.OfType<Button>().Single(b=>b.DialogResult==DialogResult.OK);
                    Check(prompt.Controls.OfType<TextBox>().Single().Text==changed && checks.Length==2 && !allow.Enabled,
                        "review identifies changed video with both confirmations off");
                    checks[0].Checked=true;
                    Check(!allow.Enabled,"one confirmation cannot activate approval");
                    if (!accept) {prompt.DialogResult=DialogResult.Cancel;return;}
                    checks[1].Checked=true;
                    Check(allow.Enabled,"second confirmation enables approval");
                    allow.PerformClick();
                };
                dialog.Controls.OfType<FlowLayoutPanel>().Single().Controls.OfType<Button>().Single(b=>b.Text=="Review Source").PerformClick();
            };
            queue.ShowQueue(owner);
        }
        Review(false);
        await Wait();
        Check(calls.Count==2,"canceled permission dialog preserves job without acquisition");
        Review(true);
        await Wait();
        Check(calls.Count==3 && calls.Last()==(b.Path,changed),"review dispatches only newly confirmed source");
        queue.CancelAll();
        LibraryMetadataProviders.Steam=steam;
        AppConfig.Set("cosmic_trailer_authorized_first",1);
        foreach(var invalid in new TrailerPermission?[]{null,permission with {Platform=false},Consent(changed)})
        {
            calls.Clear();
            library.Save(d.Path,new(Metadata:saved with {Permission=invalid}));
            queue.Enqueue([d],false,true,micro:false);
            await Wait();
            Check(calls.SequenceEqual(new[]{(d.Path,steam)}),"bulk skips legacy or mismatched YouTube grant");
            queue.CancelAll();
        }
    }

    static async Task Interruption()
    {
        using var timeout=new CancellationTokenSource(TimeSpan.FromSeconds(20));
        var token=timeout.Token;
        var library=new GameLibrary();
        var game=new LibraryGame("fixture-game",null,"Synthetic");
        var missing=new LibraryGame("fixture-temporarily-missing",null,"Synthetic offline");
        library.Import([game]);
        var clip=Path.Combine(AppConfig.Root.FullName,"fixture.mp4");
        await TrailerDownload.RunToolAsync("ffmpeg.exe",["-nostdin","-v","error","-f","lavfi","-i",
            "testsrc2=size=128x72:rate=12:duration=4","-threads","1","-c:v","libx264","-pix_fmt","yuv420p",clip],token);
        const string url="https://fixture.invalid/file.mp4";
        const string second="https://fixture.invalid/second.mp4";
        int starts=0;
        bool waitForRevoke=false;
        var started=new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var release=new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        using var queue=new LibraryMediaQueue(library,_=>{},_=>{},async (key,uri,ct,_)=>{
            Interlocked.Increment(ref starts);
            if(waitForRevoke)
            {
                started.TrySetResult();
                await release.Task.WaitAsync(ct);
            }
            return await TrailerDownload.ImportLocalAsync(key,clip,ct);
        });
        async Task Wait() {while(queue.Busy) await Task.Delay(20,token);}
        AppConfig.Mirror=Path.Combine(AppConfig.Root.FullName,"durable-settings.json");
        AppConfig.RejectCompletion=true;
        queue.Enqueue([game],false,true,true,url,permission:Consent(url));
        await Wait();
        Check(starts==1 && queue.QueueDetails().Length==1 && library.Get(game.Path).Metadata?.LocalVideo is null,
            "failed combined checkpoint preserves pending job and original slot");
        Check(AppConfig.GetString("cosmic_media_queue").Contains(url) && AppConfig.Completion==null,
            "rejected assignment cannot advance persistent queue");
        var interrupted=JsonSerializer.Deserialize<Dictionary<string,string>>(File.ReadAllText(AppConfig.Mirror))!;
        Check(AppConfig.SawLock && interrupted["cosmic_media_queue"].Contains(url) &&
            !interrupted.ContainsKey("phase4_library_state") && !AppConfig.Root.EnumerateFiles("*.tmp").Any(),
            "locked on-disk settings retain old queue and clear temporary files");
        var export=queue.QueueDetails(forExport:true).Single();
        Check(export.Contains("Job 1") && export.Contains("manual retry") && !export.Contains(game.Name) &&
            !export.Contains(game.Path) && !export.Contains("durable-settings") && !export.Contains(url),
            "support export keeps retry status without file paths, title or source");
        queue.ResumeWork();
        Check(!queue.Busy && starts==1,"manual failures do not wake an idle queue");
        AppConfig.RejectCompletion=false;
        queue.Enqueue([missing],false,true,true,second,start:false,permission:Consent(second));
        queue.Retry(game.Path);
        await Wait();
        var snapshot=AppConfig.Completion!;
        Check(starts==2 && snapshot["phase4_library_state"].Contains(Consent(url).SourceHash)
            && !snapshot["cosmic_media_queue"].Contains(url) && snapshot["cosmic_media_queue"].Contains(second)
            && !snapshot["cosmic_media_failures"].Contains(url),"one checkpoint assigns full and retires only completed job");
        Check(queue.QueueDetails().Single().Contains("catalog") && AppConfig.GetString("cosmic_media_queue").Contains(second),
            "missing catalog entry remains recoverable");
        library.Import([missing]);
        queue.Retry(missing.Path);
        await Wait();
        Check(starts==3 && queue.QueueDetails().Length==0 && OfflineTrailer.Available(library.Get(missing.Path).Metadata?.LocalVideo),
            "restored catalog allows scoped retry");
        var prior=library.Get(game.Path).Metadata!;
        queue.Enqueue([game],false,false,true,url,micro:true,permission:Consent(url,true));
        await Wait();
        Check(AppConfig.Completion!["cosmic_media_queue"]=="[]" && AppConfig.Completion!["phase4_library_state"].Contains("MicroSourceHash")
            && OfflineTrailer.Available(library.Get(game.Path).Metadata?.LocalMicroVideo)
            && library.Get(game.Path).Metadata?.LocalVideo==prior.LocalVideo,"micro retirement shares commit and keeps full slot");
        var final=JsonSerializer.Deserialize<Dictionary<string,string>>(File.ReadAllText(AppConfig.Mirror))!;
        var restored=JsonSerializer.Deserialize<Dictionary<string,LibraryGameState>>(final["phase4_library_state"])!;
        Check(final["cosmic_media_queue"]=="[]" && final["cosmic_media_failures"]=="[]" &&
            OfflineTrailer.Available(restored[game.Path].Metadata?.LocalMicroVideo) &&
            OfflineTrailer.Available(restored[game.Path].Metadata?.LocalVideo) &&
            File.Exists(AppConfig.Mirror+".bak"),"disk reload sees both slots, no duplicate jobs and a rollback copy");
        var other=new LibraryGame("fixture-revocation",null,"Synthetic revoke");
        library.Import([other]);
        const string approved="https://fixture.invalid/revoked.mp4";
        var data=new LibraryMetadata(Trailer:approved,AuthorizedTrailer:true,Permission:Consent(approved));
        library.Save(other.Path,new(Metadata:data));
        AppConfig.Set("cosmic_trailer_authorized_first",1);
        waitForRevoke=true;
        queue.Enqueue([other],false,true,micro:false);
        await started.Task.WaitAsync(token);
        library.Save(other.Path,new(Metadata:data.WithTrailer("",false)));
        release.TrySetResult();
        await Wait();
        Check(library.Get(other.Path).Metadata is {LocalVideo:"", Permission:null} &&
            queue.QueueDetails().Single().Contains("permission",StringComparison.OrdinalIgnoreCase),
            "revoked bulk source cannot assign after transfer");
        queue.CancelAll();
    }

    static async Task Bulk()
    {
        using var limit = new CancellationTokenSource(TimeSpan.FromSeconds(12));
        var token = limit.Token;
        var library = new GameLibrary();
        var games = Enumerable.Range(0,12).Select(i=>new LibraryGame("fixture-"+i,null,"Synthetic "+i)).ToArray();
        library.Import(games);
        const string link="https://example.invalid/fixture.mp4";
        var entry = new {games[0].Path, Metadata=false, Trailer=true, Replace=true, Url=link, Permission=Consent(link), OriginalSlot=""};
        AppConfig.Set("cosmic_media_queue",JsonSerializer.Serialize(new object[]{entry,42,entry}));
        AppConfig.Set("cosmic_media_failures",JsonSerializer.Serialize(new object[]{
            new {Job=entry,Attempts=1,RetryAt=DateTimeOffset.MinValue,Error="earlier"},
            new {Job=entry,Attempts=3,RetryAt=DateTimeOffset.MinValue,Error="exhausted"},
            new {Job=entry,Attempts="malformed"}}));
        var messages = new List<string>();
        int starts=0;
        bool block=false;
        var started = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var release = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        using var queue=new LibraryMediaQueue(library,messages.Add,_=>{},async (_,uri,ct,progress)=>
        {
            Interlocked.Increment(ref starts);
            if(block)
            {
                block=false;
                progress?.Report(37);
                started.TrySetResult();
                await release.Task.WaitAsync(token);
                throw new IOException("stale callback");
            }
            throw new HttpRequestException("synthetic rejection");
        });
        async Task Wait()
        {
            while(queue.Busy) await Task.Delay(20,token);
        }
        queue.ResumeWork();
        Check(!queue.Busy && starts==0 && queue.QueueDetails().Single().Contains("exhausted"),"partial recovery pauses, keeps strongest valid retry record");
        queue.TogglePause();
        await Wait();
        Check(starts==0 && queue.QueueDetails().Single().Contains("manual retry"),"exhausted retry budget wins over expired date");
        queue.CancelAll();
        Check(AppConfig.GetString("cosmic_media_queue")=="[42]" && AppConfig.GetString("cosmic_media_failures").Contains("malformed"),
            "unreadable rows preserved when clearing visible jobs");
        int commits=AppConfig.QueueCommits;
        AppConfig.Fail=true;
        queue.Enqueue(games,false,true,true,link,micro:false,permission:Consent(link));
        Check(!queue.Busy && starts==0 && queue.QueueDetails().Length==games.Length && messages.Last().Contains("memory only"),
            "failed commit retains batch and blocks dispatch");
        Check(AppConfig.QueueCommits==commits && AppConfig.Is("cosmic_media_queue_paused"),"failed commit does not report success");
        AppConfig.Fail=false;
        queue.TogglePause();
        await Wait();
        Check(starts==games.Length && queue.QueueDetails().All(r=>r.Contains("manual retry")),"resume runs every synthetic item once");
        Check(AppConfig.QueueCommits==commits+2 && !AppConfig.Is("cosmic_media_queue_paused"),"one resume and one completion commit per batch");
        queue.Enqueue(games,false,true,true,link,micro:false,permission:Consent(link));
        await Wait();
        Check(starts==games.Length && AppConfig.QueueCommits==commits+2,"duplicate batch consumes no attempts or commits");
        queue.Retry(games[3].Path);
        await Wait();
        Check(starts==games.Length+1 && queue.QueueDetails().Length==games.Length,"retry is scoped to selected game");
        queue.CancelAll();
        block=true;
        queue.Enqueue([games[0]],false,true,true,link,micro:false,permission:Consent(link));
        await started.Task.WaitAsync(token);
        while (!messages.Any(m=>m.Contains("37%"))) await Task.Delay(10,token);
        Check(queue.QueueDetails().Single().Contains("Downloading 37%"),"actual provider progress reaches queue detail");
        queue.Cancel(games[0].Path);
        queue.Enqueue([games[0]],false,true,true,link,micro:false,permission:Consent(link));
        release.TrySetResult();
        await Wait();
        Check(starts==games.Length+3 && queue.QueueDetails().Single().Contains("synthetic rejection"),
            "late cancellation failure cannot poison identical replacement");
        queue.CancelAll();
        queue.Enqueue([games[0]],false,false,true,"https://user@example.invalid/fixture.mp4",micro:true);
        await Wait();
        Check(starts==games.Length+3 && queue.QueueDetails().Length==0 && !AppConfig.GetString("cosmic_media_queue").Contains("user@"),
            "micro override with user information rejected before storage or cache access");
        queue.CancelAll();
        Check(queue.QueueDetails().Length==0 && !queue.Busy,"pending and active jobs cleared");
    }

    // Run separately so the queue reads fixture state before initializing any static fields.
    static async Task Replay()
    {
        var game=new LibraryGame("restart-game",null,"Synthetic restart");
        var full=new {game.Path, Metadata=false, Trailer=true, Replace=true, Url="https://example.invalid/one.mp4", Permission=Consent("https://example.invalid/one.mp4"), OriginalSlot=""};
        var micro=new {game.Path, Metadata=false, Trailer=false, Micro=true, Replace=true, Url="https://example.invalid/two.mp4", Permission=Consent("https://example.invalid/two.mp4",true), OriginalSlot=""};
        AppConfig.Set("cosmic_media_queue",JsonSerializer.Serialize(new object?[]{full,null,full,micro}));
        AppConfig.Set("cosmic_media_failures",JsonSerializer.Serialize(new object?[]{null,
            new {Job=full,Attempts=3,RetryAt=DateTimeOffset.MaxValue,Error="fixture failure"}}));
        AppConfig.Set("cosmic_media_queue_paused",1);
        var library=new GameLibrary();
        library.Import([game]);
        var seen=new List<string>();
        using var queue=new LibraryMediaQueue(library,_=>{},_=>{},(_,uri,_,_)=>
        {
            seen.Add(uri.AbsoluteUri);
            throw new HttpRequestException("fixture, no transport");
        });
        queue.ResumeWork();
        Check(!queue.Busy && queue.QueueDetails().Length==2,"startup keeps paused state, discards null and duplicate records");
        queue.TogglePause();
        using var timeout=new CancellationTokenSource(TimeSpan.FromSeconds(5));
        while(queue.Busy) await Task.Delay(20,timeout.Token);
        Check(seen.SequenceEqual(new[]{micro.Url}),"resumes pending micro once, keeps exhausted full job");
        Check(queue.QueueDetails().Length==2 && queue.QueueDetails().All(row=>row.Contains("manual retry")),"manual retry records intact");
        queue.CancelAll();
        Check(AppConfig.GetString("cosmic_media_queue")=="[]" && AppConfig.GetString("cosmic_media_failures")=="[]","empty queue checkpoint");
    }

    static async Task Run(Form form,bool player)
    {
        using var limit=new CancellationTokenSource(TimeSpan.FromSeconds(55));
        var token=limit.Token;
        var root=AppConfig.Root.FullName;
        var file=Path.Combine(root,"test clip.mp4");
        await TrailerDownload.RunToolAsync("ffmpeg.exe",["-nostdin","-v","error","-f","lavfi","-i",
            "testsrc2=size=128x72:rate=12:duration=4","-threads","1","-c:v","libx264","-pix_fmt","yuv420p",file],token);
        var lib=new GameLibrary();
        var game=new LibraryGame("synthetic-game",null,"Synthetic game");
        lib.Import([game]);
        var path=game.Path;
        const string link="https://example.invalid/watch";
        lib.Save(path,new(Favorite:true,Metadata:new(Trailer:link)));
        LibraryMetadata Data()=>lib.Get(path).Metadata!;
        OfflineTrailer Select(int mode=0,bool manual=false)=>OfflineTrailer.Resolve(Data(),mode,manual);
        Check(Select().Path==null,"online link cannot satisfy offline selection");
        int downloads=0;
        var messages=new List<string>();
        using var queue=new LibraryMediaQueue(lib,messages.Add,_=>{},async (key,uri,ct,progress)=>
        {
            downloads++;
            return await TrailerDownload.ImportLocalAsync(key,file,ct);
        });
        async Task Wait()
        {
            while(queue.Busy) await Task.Delay(25,token);
        }
        async Task Assign(bool micro,string source)
        {
            queue.Enqueue([game],false,!micro,true,source,micro:micro,permission:Consent(source,micro));
            await Wait();
            if(queue.QueueDetails().Length!=0) throw new Exception(string.Join("; ",queue.QueueDetails()));
        }
        const string steam="https://video.steamstatic.com/test.mp4";
        const string yt="https://www.youtube.com/watch?v=fixture0001";
        await Assign(false,steam);
        var full=Data().LocalVideo;
        Check(Select().Path==full && full.StartsWith(TrailerDownload.Root) && Data().Trailer==link,"full assigned by queue on configured storage, online link independent");
        Check(Data().FullSourceHash==OfflineTrailer.Fingerprint(new Uri(steam)),"full provenance bound to input");
        await Assign(true,yt);
        var micro=Data().LocalMicroVideo;
        Check(full!=micro && File.Exists(micro) && Data().LocalVideo==full && Data().MicroSourceHash==OfflineTrailer.Fingerprint(new Uri(yt)),"micro download leaves full alone");
        Check(Select(1)==new OfflineTrailer(micro,true),"micro mode");
        Check(Select(2)==new OfflineTrailer(micro,true,full),"micro then full");
        Check(Select(3).Path==null && Select(3,true).Path==full,"static mode suppresses autoplay only");
        Check(await TrailerDownload.IsPlayableAsync(full,false,token) && await TrailerDownload.IsPlayableAsync(micro,true,token),"both decode with local FFmpeg");
        var persisted=JsonSerializer.Deserialize<Dictionary<string,LibraryGameState>>(AppConfig.GetString("phase4_library_state"))![path];
        Check(persisted.Favorite && persisted.Metadata==Data(),"persisted both assignments and unrelated settings");
        string originalState=AppConfig.GetString("phase4_library_state");
        AppConfig.Set("phase4_library_state","{}");
        Check(new GameLibrary().Get(path).Metadata==null,"clear in-memory state via isolated store switch");
        AppConfig.Set("phase4_library_state",originalState);
        var reloaded=new GameLibrary().Get(path);
        Check(reloaded.Metadata==persisted.Metadata && OfflineTrailer.Resolve(reloaded.Metadata,2)==new OfflineTrailer(micro,true,full),
              "fresh library deserialization preserves full and micro presentation");
        string empty=Path.Combine(root,"empty.mp4");
        File.WriteAllBytes(empty,[]);
        Check(OfflineTrailer.Resolve(Data() with { LocalVideo=empty },0)==new OfflineTrailer(micro,true),
            "empty file cannot mask other offline slot");
        Check(Select(0).Alternate(Data())==new OfflineTrailer(micro,true) && Select(1).Alternate(Data())==new OfflineTrailer(full)
            && Select(2).Alternate(Data()).Path==null,"one recovery slot per playback attempt");
        try {lib.AssignTrailer(path,Data(),empty,false); throw new Exception("empty file assigned");}
        catch(IOException) {Check(Data().LocalVideo==full,"empty assignment refused");}
        VerifyStorage(lib,file,token);
        queue.Enqueue([game],false,false,verify:true);
        await Wait();
        Check(queue.QueueDetails().Length==0 && downloads==2,"offline verification never consults web providers");
        lib.AssignTrailer(path,Data(),"",false);
        Check(Select()==new OfflineTrailer(micro,true) && Select(3,true).Micro && File.Exists(full),"micro-only manual fallback, no media deletion");
        queue.Enqueue([game],false,false,micro:true);
        await Wait();
        Check(queue.QueueDetails().Length==0 && downloads==2,"existing micro avoids full download");
        queue.Enqueue([game],false,false,verify:true);
        await Wait();
        Check(queue.QueueDetails().Single().Contains("offline full"),"online-only full flagged missing offline");
        queue.CancelAll();
        var stale=Data();
        lib.AssignTrailer(path,stale,full,false,restore:true);
        try { lib.AssignTrailer(path,stale,"",false); throw new Exception("late replacement accepted"); }
        catch(InvalidOperationException) { Check(Data().LocalVideo==full,"stale full replacement rejected"); }
        lib.AssignTrailer(path,stale,"",true);
        Check(Select(1).Path==full && Data().LocalMicroVideo=="" && File.Exists(micro),"independent slot merge and missing micro fallback");
        AppConfig.Fail=true;
        try { lib.AssignTrailer(path,Data(),"",false); throw new Exception("write failure ignored"); }
        catch(IOException) { Check(Data().LocalVideo==full,"failed commit preserves previous slot"); }
        finally {AppConfig.Fail=false;}
        var bad=Path.Combine(root,"corrupt.mp4");
        File.WriteAllText(bad,"invalid");
        Check(!await TrailerDownload.IsPlayableAsync(bad,false,token),"corrupt media rejected");
        var longClip=Path.Combine(root,"long.mp4");
        await TrailerDownload.RunToolAsync("ffmpeg.exe",["-nostdin","-v","error","-f","lavfi","-i",
            "color=size=32x32:rate=1:duration=31","-threads","1","-c:v","libx264",longClip],token);
        try { await TrailerDownload.CreateMicroTrailerAsync(path,longClip,false,token); throw new Exception("overlength accepted"); }
        catch(InvalidDataException) { Check(Data().LocalMicroVideo=="","overlength micro rejected before assignment"); }
        using var cancel=new CancellationTokenSource();
        cancel.Cancel();
        try { await TrailerDownload.ImportLocalAsync(path,file,cancel.Token); throw new Exception("cancel ignored"); }
        catch(OperationCanceledException) {Check(File.Exists(file) && Data().LocalVideo==full,"cancellation keeps source and assignment");}
        await Assign(false,yt);
        Check(Data().LocalVideo!=full && File.Exists(full) && Data().Trailer==link,"replacement preserves old file and saved link");
        var localMicro=await TrailerDownload.CreateMicroTrailerAsync(path,file,false,token);
        lib.AssignTrailer(path,Data(),localMicro,true);
        Check(Select(1).Path==localMicro && Data().FullSourceHash==OfflineTrailer.Fingerprint(new Uri(yt)),"manual micro import preserves full provenance");
        var savedFull=Data().LocalVideo;
        lib.AssignTrailer(path,Data(),Data().PreviousFull,false,restore:true);
        Check(Data().LocalVideo==full && Data().LocalMicroVideo==localMicro && Data().FullSourceHash==OfflineTrailer.Fingerprint(new Uri(steam)),"restore full with original source identity");
        lib.AssignTrailer(path,Data(),savedFull,false,restore:true);
        var twoTone=Path.Combine(root,"two-tone.mp4");
        await TrailerDownload.RunToolAsync("ffmpeg.exe",["-nostdin","-v","error","-f","lavfi","-i",
            "color=black:size=32x32:rate=30:duration=3,colorchannelmixer=rr=1,drawbox=color=white:t=fill:enable=gte(t\\,1.5)",
            "-threads","1","-c:v","libx264",twoTone],token);
        var segment=await TrailerDownload.CreateMicroTrailerAsync(path,twoTone,true,token,new(1.5,1.5));
        string frame=Path.Combine(root,"luma.raw");
        await TrailerDownload.RunToolAsync("ffmpeg.exe",["-nostdin","-v","error","-i",segment,"-pix_fmt","gray","-f","rawvideo",frame],token);
        var pixels=File.ReadAllBytes(frame);
        Check(pixels.Length==32*32*45 && pixels.All(v=>v>220),"exact selected second half, 45 white frames");
        lib.AssignTrailer(path,Data(),segment,true);
        var snapshot=JsonSerializer.Deserialize<Dictionary<string,LibraryGameState>>(AppConfig.GetString("phase4_library_state"))![path];
        Check(snapshot.Metadata!.PreviousMicro==localMicro && snapshot.Metadata.PreviousFull==full,"both restore points persisted");
        try {lib.AssignTrailer(path,Data(),savedFull,true,restore:true);throw new Exception("wrong restore accepted");}
        catch(InvalidOperationException){Check(Data().LocalMicroVideo==segment,"wrong restore slot rejected");}
        lib.AssignTrailer(path,Data(),localMicro,true,restore:true);
        Check(Data().LocalMicroVideo==localMicro && Data().LocalVideo==savedFull && Data().Trailer==link,"micro restore preserves full and online link");
        foreach(var invalid in new TrailerDownload.Segment[]{new(2,1.5),new(double.NaN,1),new(0,31),new(-1,1),new(0,0)})
        {
            try {await TrailerDownload.CreateMicroTrailerAsync(path,twoTone,true,token,invalid);throw new Exception("bad segment accepted");}
            catch(InvalidDataException){Check(Data().LocalMicroVideo==localMicro,"invalid segment refused "+invalid);}
        }
        queue.Enqueue([game],false,true,true,steam,start:false,permission:Consent(steam));
        lib.AssignTrailer(path,Data(),full,false);
        queue.ResumeWork();
        await Wait();
        Check(queue.QueueDetails().Single().Contains("newer") && Data().LocalVideo==full,"stale queued replacement rejected");
        queue.CancelAll();
        var fallbackGame=new LibraryGame("fallback",null,"Synthetic fallback");
        lib.Import([fallbackGame]);
        lib.Save(fallbackGame.Path,new(Metadata:new(Trailer:yt,AuthorizedTrailer:true,Permission:Consent(yt))));
        AppConfig.Set("cosmic_trailer_authorized_first",1);
        LibraryMetadataProviders.Steam=steam;
        var attempts=new List<string>();
        using var fallbackQueue=new LibraryMediaQueue(lib,messages.Add,_=>{},async(key,uri,ct,progress)=>
        {
            attempts.Add(uri.AbsoluteUri);
            if(uri.AbsoluteUri==yt) throw new HttpRequestException("synthetic transport failure");
            return await TrailerDownload.ImportLocalAsync(key,file,ct);
        });
        fallbackQueue.Enqueue([fallbackGame],false,true,micro:false);
        while(fallbackQueue.Busy) await Task.Delay(25,token);
        Check(attempts.SequenceEqual(new[]{yt,steam}) && File.Exists(lib.Get(fallbackGame.Path).Metadata!.LocalVideo),
            "authorized source first and Steam fallback on synthetic transport error");
        fallbackQueue.Enqueue([fallbackGame],false,true,micro:false);
        while(fallbackQueue.Busy) await Task.Delay(25,token);
        Check(attempts.Count==2,"valid assignment protected from automatic replacement");
        AppConfig.Set("cosmic_trailer_authorized_first",0);
        async Task VerifyFallback(string id,Exception? discoveryError)
        {
            var item=new LibraryGame(id,null,"Synthetic "+id);
            string approved="https://example.invalid/"+id+".mp4";
            string primary="https://video.steamstatic.com/"+id+".mp4";
            lib.Import([item]);
            lib.Save(id,new(Metadata:new(Trailer:approved,AuthorizedTrailer:true,Permission:Consent(approved))));
            LibraryMetadataProviders.Steam=primary;
            LibraryMetadataProviders.SteamFailure=discoveryError;
            var ordered=new List<string>();
            using var recovering=new LibraryMediaQueue(lib,messages.Add,_=>{},async(key,uri,ct,progress)=>
            {
                ordered.Add(uri.AbsoluteUri);
                if(uri.AbsoluteUri==primary) throw new TaskCanceledException("synthetic timeout",new TimeoutException());
                return await TrailerDownload.ImportLocalAsync(key,file,ct);
            });
            recovering.Enqueue([item],false,true,micro:false);
            while(recovering.Busy) await Task.Delay(25,token);
            string[] expected=discoveryError==null?[primary,approved]:[approved];
            Check(ordered.SequenceEqual(expected) && File.Exists(lib.Get(id).Metadata!.LocalVideo),
                "approved fallback after "+id);
        }
        await VerifyFallback("metadata-timeout",new TaskCanceledException("synthetic timeout"));
        await VerifyFallback("metadata-invalid",new System.Text.Json.JsonException());
        await VerifyFallback("download-timeout",null);
        var cancelGame=new LibraryGame("cancel-fallback",null,"Canceled discovery");
        lib.Import([cancelGame]);
        lib.Save(cancelGame.Path,new(Metadata:new(Trailer:"https://example.invalid/approved.mp4", AuthorizedTrailer:true,Permission:Consent("https://example.invalid/approved.mp4"))));
        LibraryMetadataProviders.Steam="https://video.steamstatic.com/canceled.mp4";
        var started=new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        int startedCount=0;
        using(var stopped=new LibraryMediaQueue(lib,messages.Add,_=>{},async(key,uri,ct,progress)=>
        {
            Interlocked.Increment(ref startedCount);
            started.TrySetResult();
            await Task.Delay(Timeout.Infinite,ct);
            throw new InvalidOperationException();
        }))
        {
            stopped.Enqueue([cancelGame],false,true,micro:false);
            await started.Task.WaitAsync(token);
            stopped.Cancel(cancelGame.Path);
            while(stopped.Busy) await Task.Delay(25,token);
            Check(startedCount==1 && stopped.QueueDetails().Length==0 && !File.Exists(lib.Get(cancelGame.Path).Metadata!.LocalVideo),
                "user cancellation stops fallback, assignment and retry");
        }
        LibraryMetadataProviders.Steam=steam;
        AppConfig.Set("cosmic_trailer_authorized_first",1);
        const string rejected="https://example.invalid/explicit.mp4";
        int rejectedCount=0;
        using var limited=new LibraryMediaQueue(lib,messages.Add,_=>{},(key,uri,ct,progress)=>
        {
            rejectedCount++;
            throw new HttpRequestException("fixture rejected explicit URL");
        });
        limited.Enqueue([game,game],false,true,true,rejected,permission:Consent(rejected));
        await Wait();
        Check(rejectedCount==1 && limited.QueueDetails().Length==1,"identical jobs share one failure");
        limited.Enqueue([game],false,true,true,rejected,permission:Consent(rejected));
        await Wait();
        Check(rejectedCount==1 && limited.QueueDetails().Single().Contains("fixture rejected"),"duplicate submission preserves terminal retry state");
        limited.Retry(path);
        await Wait();
        Check(rejectedCount==2 && limited.QueueDetails().Length==1,"explicit retry reopens only requested failure");
        limited.Enqueue([game],false,false,true,rejected,start:false,micro:true,permission:Consent(rejected,true));
        Check(limited.QueueDetails().Length==2,"full and micro jobs remain independent");
        GHelper.UI.ScreenNavigation.InspectDialog=dialog=>
        {
            var list=dialog.Controls.OfType<ListBox>().Single();
            var buttons=dialog.Controls.OfType<FlowLayoutPanel>().Single().Controls.OfType<Button>().ToArray();
            list.SelectedIndex=1;
            buttons.Single(b=>b.Text=="Cancel Selected").PerformClick();
            Check(limited.QueueDetails().Single().Contains("Full trailer") && list.SelectedIndex==-1,"cancel selected micro only");
            list.SelectedIndex=0;
            buttons.Single(b=>b.Text=="Retry Selected").PerformClick();
            Check(limited.Busy,"retry selected full job through queue control");
        };
        limited.ShowQueue(form);
        await Wait();
        Check(rejectedCount==3,"selected retry dispatched once");
        GHelper.UI.ScreenNavigation.InspectDialog=dialog=>
        {
            var list=dialog.Controls.OfType<ListBox>().Single();
            list.SelectedIndex=0;
            limited.Cancel(path);
            limited.Enqueue([game],false,false,true,rejected,start:false,micro:true,permission:Consent(rejected,true));
            dialog.Controls.OfType<FlowLayoutPanel>().Single().Controls.OfType<Button>().Single(b=>b.Text=="Cancel Selected").PerformClick();
            Check(limited.QueueDetails().Single().Contains("Micro trailer"),"stale selection cannot cancel replacement row");
            limited.Cancel(path);
            limited.Enqueue([game],false,true,true,rejected,start:false,permission:Consent(rejected));
            dialog.Controls.OfType<FlowLayoutPanel>().Single().Controls.OfType<Button>().Single(b=>b.Text=="Cancel Selected").PerformClick();
            Check(limited.QueueDetails().Single().Contains("Full trailer"),"stale selection cannot cancel identical resubmission");
        };
        limited.ShowQueue(form);
        GHelper.UI.ScreenNavigation.InspectDialog=null;
        limited.Cancel(path);
        Check(limited.QueueDetails().Length==0 && AppConfig.GetString("cosmic_media_queue")=="[]" &&
            AppConfig.GetString("cosmic_media_failures")=="[]","cancel clears persisted jobs and retry records");
        if(!player) return;
        var surface=new Panel {Dock=DockStyle.Fill};
        var art=new PictureBox {Dock=DockStyle.Fill};
        form.Controls.Add(surface);
        surface.Controls.Add(art);
        using var playback=new LibraryTrailer(surface,art);
        playback.Select(Select().Path);
        Check(!playback.HasRequest,"autoplay disabled");
        async Task VerifyDecoder(int mode)
        {
            int count=WinXoticHealth.Playing;
            playback.PlaySelected(Select(mode,true));
            while(playback.HasRequest && WinXoticHealth.Playing==count) await Task.Delay(30,token);
            Check(WinXoticHealth.Playing>count,"Windows decoder active mode "+mode);
            playback.Stop();
            Check(!playback.HasRequest && surface.Controls.Count==1 && art.Visible,"decoder released and artwork restored");
        }
        var actionStates = new List<bool>();
        playback.StateChanged += () => actionStates.Add(playback.HasRequest);
        string missing=Path.Combine(root,"disappearing.mp4");
        File.Copy(file,missing);
        var interrupted=Data() with { LocalVideo=missing };
        int startedBefore=WinXoticHealth.Playing;
        playback.PlaySelected(OfflineTrailer.Resolve(interrupted,0),interrupted);
        File.Delete(missing);
        while(playback.HasRequest && WinXoticHealth.Playing==startedBefore) await Task.Delay(25,token);
        Check(WinXoticHealth.Playing>startedBefore && surface.Controls.Count==2,"disappearing full clip recovers from assigned micro");
        Check(actionStates.Last(),"stop action remains active during failure recovery");
        Check(playback.ManualFor(interrupted),"recovered manual playback remains tied to its micro slot");
        surface.Hide();
        Check(!playback.HasRequest && surface.Controls.Count==1,"hiding surface releases decoder synchronously");
        surface.Show();
        await VerifyDecoder(0);
        await VerifyDecoder(1);
        int before=WinXoticHealth.Playing;
        bool handoffObserved = false, continuousRequest = true;
        void DuringHandoff(object? sender, ControlEventArgs e)
        {
            if (e.Control is not AxHost) return;
            handoffObserved = true;
            continuousRequest &= playback.HasRequest;
        }
        surface.ControlRemoved += DuringHandoff;
        playback.PlaySelected(Select(2,true));
        Check(playback.ManualFor(Data()) && !playback.ManualFor(Data() with {LocalVideo=missing}),
            "pending manual sequence detects replacement of full slot");
        while(playback.HasRequest && WinXoticHealth.Playing<before+2) await Task.Delay(30,token);
        Check(WinXoticHealth.Playing==before+2 && surface.Controls.Count==2,
            $"one active decoder after micro-to-full transition (starts={WinXoticHealth.Playing-before}, controls={surface.Controls.Count}, requested={playback.HasRequest})");
        surface.ControlRemoved -= DuringHandoff;
        Check(handoffObserved && continuousRequest,"request remains owned during ActiveX teardown");
        Check(actionStates.Last(),"stop action remains active after micro-to-full handoff");
        Check(playback.ManualFor(Data()),"manual playback survives decoder handoff");
        surface.Hide();
        while(playback.HasRequest) await Task.Delay(30,token);
        Check(surface.Controls.Count==1,"hidden surface stops decoder");
        playback.PlaySelected(Select(0,true));
        Check(!playback.HasRequest,"hidden surface rejects manual start");
        surface.Show();
        playback.PlaySelected(Select(0,true));
        Check(playback.HasRequest,"pending playback scheduled");
        surface.Hide();
        await Task.Delay(250,token);
        Check(!playback.HasRequest && surface.Controls.Count==1,"hide cancels pending delay before opening decoder");
        surface.Show();
        async Task<AxHost> StartDecoder()
        {
            var count = WinXoticHealth.Playing;
            playback.PlaySelected(Select(0,true));
            while(playback.HasRequest && WinXoticHealth.Playing==count) await Task.Delay(25,token);
            Check(WinXoticHealth.Playing==count+1,"native decoder confirmed before interruption");
            return surface.Controls.OfType<AxHost>().Single();
        }
        static bool Muted(AxHost host)
        {
            dynamic decoder=host.GetOcx()!;
            return decoder.settings.mute && decoder.settings.volume==20;
        }
        AxHost active=await StartDecoder();
        playback.RefreshPreferences();
        Check(Muted(active),"Windows decoder confirms fixture mute and volume");
        form.WindowState=FormWindowState.Minimized;
        Check(active.IsDisposed && !playback.HasRequest && surface.Controls.Count==1,"minimization retires native decoder without health timer delay");
        form.WindowState=FormWindowState.Normal;
        await Task.Delay(25,token);
        active=await StartDecoder();
        playback.Stop();
        playback.Stop();
        Check(active.IsDisposed && !playback.HasRequest && art.Visible,"repeated stop leaves no hidden host");
        using(var exclusive=File.Open(Select(0,true).Path!,FileMode.Open,FileAccess.Read,FileShare.None))
            Check(exclusive.Length>0,"native decoder released file handle");
        active=await StartDecoder();
        surface.Dispose();
        playback.Dispose();
        playback.Stop();
        playback.PlaySelected(Select(0,true));
        Check(!playback.HasRequest && active.IsDisposed,"surface disposal releases native player and blocks restart");
    }

    private static void VerifyStorage(GameLibrary lib,string source,CancellationToken token)
    {
        string directory=TrailerDownload.Folder("storage-test");
        Directory.CreateDirectory(directory);
        string Copy(string? filename=null)
        {
            string copy=Path.Combine(directory,filename ?? "trailer-"+Guid.NewGuid().ToString("N")+".mp4");
            File.Copy(source,copy);
            return copy;
        }
        string unused=Copy(), changed=Copy(), newlyAssigned=Copy(), old=Copy(), hidden=Copy(), unknown=Copy("trailer-archive.mp4");
        var review=TrailerDownload.StorageSnapshot().Where(entry=>Path.GetDirectoryName(entry.File)==directory).ToArray();
        Check(review.Length==6 && review.Count(entry=>entry.Managed)==5,"storage review distinguishes unknown media");
        string later=Copy();
        lib.Save("hidden-title",new(Metadata:new(LocalVideo:hidden,PreviousMicro:old)));
        lib.Save("hidden-second",new(Metadata:new(LocalMicroVideo:newlyAssigned)));
        File.AppendAllText(changed,"updated");
        try {TrailerDownload.ClearApproved(lib,review,new CancellationToken(true)); throw new Exception("cancel ignored");}
        catch(OperationCanceledException){Check(File.Exists(unused),"cancel preserves approved cache");}
        Check(TrailerDownload.ClearApproved(lib,review,token)==1 && !File.Exists(unused),"clear only confirmed unreferenced managed clip");
        Check(new[]{hidden,newlyAssigned,old}.All(File.Exists),"hidden games, newly assigned clips and rollback files retained");
        Check(new[]{unknown,later,changed}.All(File.Exists),"unknown, newer and unreviewed media untouched");
    }
}
