using GHelper.Library;

var root=Directory.CreateTempSubdirectory("wx-rom-scan-");
int failed=0;
void Check(bool ok,string name)
{
    Console.WriteLine((ok?"PASS ":"FAIL ")+name);
    if (!ok) failed++;
}
string Sample(string relative,string content)
{
    var path=Path.GetFullPath(relative,root.FullName);
    Directory.CreateDirectory(Path.GetDirectoryName(path)!);
    File.WriteAllText(path,content);
    return path;
}
try
{
    if(args.Contains("--titles"))
    {
        var primary = new LibraryGame("steam://rungameid/381/",3,null);
        var old = new LibraryGame("steam://run/381",7,"Synthetic A & B");
        var db = new GameLibrary();
        AppConfig.Set("phase4_library_catalog",System.Text.Json.JsonSerializer.Serialize(new[]{primary}));
        string prior = System.Text.Json.JsonSerializer.Serialize(new LibraryGame?[]{null,old});
        AppConfig.Set("cosmic_games",prior);
        var merged=db.Games().Single();
        Check(merged.Title==old.Title && merged.Path==primary.Path && merged.Profile==3,"legacy title fills missing catalog label without replacing launcher");
        Check(AppConfig.GetString("cosmic_games","")==prior,"title display leaves source records untouched");
        AppConfig.Set("phase4_library_catalog",System.Text.Json.JsonSerializer.Serialize(new[]{primary with {Title="User override"}}));
        Check(db.Games().Single().Name=="User override","manual catalog title wins");
        Check(primary.Name=="Steam App 381","missing Steam name displays identity");
        Check(new LibraryGame("fixture://start/?private=123",null,null).Name=="Untitled game","empty URI fallback excludes query");
        Check(new LibraryGame(@"C:\synthetic\title.v2.exe",null,null).Name=="title.v2","filename retains embedded periods");
        AppConfig.Set("phase4_library_catalog","[]");
        AppConfig.Set("cosmic_games","[]");
    }
    var exe=Sample("test.exe","inert text, never launched");
    if(args.Contains("--playlist"))
    {
        var folder=Directory.CreateDirectory(Path.Combine(root.FullName,"sets")).FullName;
        var emu=new EmulatorScan("Fixture",exe,root.FullName,"{rom}","cue iso m3u","Test",folder);
        var boot=Sample("sets/nested/boot.iso","placeholder");
        Sample("sets/notes.txt","not a boot target");
        var invalid=Sample("sets/mixed.m3u","nested/boot.iso\nnotes.txt");
        Sample("sets/bad.cue","FILE \"nested/boot.iso\" BINARY\nFILE \"loop.cue\" BINARY");
        Sample("sets/loop.cue","FILE \"bad.cue\" BINARY");
        var cueFile=Sample("sets/valid.cue","FILE \"valid.bin\" BINARY");
        Sample("sets/valid.bin","unlisted track");
        int errors=0;
        var scan=LibraryImport.ScanRoms(emu,default,null,(_,_,count)=>errors=count).ToArray();
        Check(scan.Length==2 && scan.Any(x=>x.Game.Path==boot) && scan.Any(x=>x.Game.Path==cueFile),
            "reject mixed playlist and CUE cycle without hiding bootable siblings");
        Check(errors==3,"report each invalid descriptor once");
        File.WriteAllText(invalid,"#EXTM3U\nnested/boot.iso\nvalid.cue");
        var repaired=LibraryImport.ScanRoms(emu,default).ToArray();
        Check(repaired.Length==1 && repaired[0].Game.Path==invalid,"repaired playlist groups supported targets with unlisted track");
        return failed==0 ? 0 : 1;
    }
    var id=Guid.NewGuid();
    var sidecar=$"export/ExtraMetadata/games/{id:D}";
    var expectedFull=Sample(sidecar+"/VideoTrailer.mp4","full");
    var expectedMicro=Sample(sidecar+"/VideoMicrotrailer.mp4","micro");
    ImportedGame ReadExport(string? full=null,string? micro=null)
    {
        var game=new {Id=id, Name="Synthetic export", GameActions=new[]{new {Path=exe}}, TrailerFile=full,MicroTrailerFile=micro};
        string file=Sample("export/library.json",System.Text.Json.JsonSerializer.Serialize(new[]{game}));
        return LibraryImport.ReadPlayniteExport(file,default).Single();
    }
    var standard=ReadExport();
    Check(standard.TrailerFile==expectedFull && standard.MicroTrailerFile==expectedMicro,"Playnite Extra Metadata Loader full and micro paths");
    var manual=Sample("export/myclip.mp4","explicit");
    var declared=ReadExport("missing.mp4","myclip.mp4");
    Check(declared.TrailerFile==null && declared.MicroTrailerFile==manual,"specified sidecars override default paths independently");
    var escape=ReadExport("../test.exe",expectedMicro);
    Check(escape.TrailerFile==null && escape.MicroTrailerFile==null,"outside and absolute sidecars blocked");
    var games=Directory.CreateDirectory(Path.Combine(root.FullName,"games")).FullName;
    var profile=new EmulatorScan("Fixture",exe,root.FullName,"{rom}","cue bin m3u iso","Test",games);
    var nested=Sample("games/sub/box/region/item.ISO","A");
    Sample("games/sub/box/region/item-copy.iso","A");
    Sample("games/sub/box/region/unrelated.txt","B");
    Sample("games/sub/box/region/empty.iso","");
    Sample("games/sub/track.bin","track");
    var cue=Sample("games/sub/set.cue","FILE track.bin BINARY");
    Sample("games/title (Disc 1).iso","1");
    Sample("games/title (Disc 2).iso","2");
    var result=await RomImport.RunAsync(games,exe,true,profile,null,default);
    Check(result.Error==null && result.Games.Any(g=>g.Path.EndsWith(".iso",StringComparison.OrdinalIgnoreCase) && g.Path.Contains("region")),"deep recursive import");
    Check(result.Progress.Duplicates==1,"duplicate copies");
    Check(result.Progress.Unsupported==1,"unsupported file accounting");
    Check(result.Games.Any(g=>g.Title=="title"&&g.Actions?.Length==2),"multi-disc set");
    Check(result.Games.Any(g=>g.Path==cue) && !result.Games.Any(g=>g.Path.EndsWith(".bin")),"unquoted CUE reference hides component");
    Check(result.Progress.Failed==1,"only empty file failed");
    Check(LibraryImport.PreferredScan(exe,Path.GetDirectoryName(nested)!)?.RomDirectory==Path.GetDirectoryName(nested),"child inherits saved scan without widening its root");
    var repeat=await RomImport.RunAsync(games,exe,true,profile,null,default);
    Check(repeat.Games.Length==0,"repeated scan");
    var ps3=Sample("games/Title/PS3_GAME/USRDIR/EBOOT.BIN","boot");
    var update=Sample("games/Title/PS3_UPDATE/PS3UPDAT.PUP","ignore");
    var rpcs3=profile with { Name="RPCS3",Extensions="bin", Platform="PlayStation 3" };
    var result2=await RomImport.RunAsync(games,exe,true,rpcs3,null,default,true);
    Check(result2.Games.Any(g=>g.Path==ps3&&g.Name=="Title"),"changed profile bypasses previous scan throttle");
    Check(!result2.Games.Any(g=>g.Path==update),"no update files");
    var noGames=Directory.CreateDirectory(Path.Combine(root.FullName,"empty")).FullName;
    var empty=profile with { RomDirectory=noGames };
    await RomImport.RunAsync(noGames,exe,true,empty,null,default);
    Check(LibraryImport.SavedScans().Any(x=>x.RomDirectory==noGames),"confirmed empty collection retained");
    var newFile=Sample("empty/added/later.iso","later");
    var later=await RomImport.RunAsync(noGames,exe,true,empty,null,default,true);
    Check(later.Games.Any(g=>g.Path==newFile),"rescan after initial empty result");
    var other=Sample("outside.iso","outside");
    var playlist=Sample("games/untrusted.m3u","../outside.iso");
    Check(!LibraryImport.ScanRoms(profile,default).Any(item=>item.Game.Path==playlist),"playlist cannot introduce files outside selected folder");
    var own=profile with { RomDirectory=Path.GetDirectoryName(nested)!,Platform="Child profile" };
    AppConfig.Set(LibraryImport.ScanKey,LibraryImport.MergeScan(own));
    Check(LibraryImport.PreferredScan(exe,own.RomDirectory)?.Platform=="Child profile","nearest collection preference");
    var clean=Directory.CreateDirectory(Path.Combine(root.FullName,"clean")).FullName;
    var archive=Sample("clean/discs/one.bin","track one");
    var descriptor=Sample("clean/discs/one.cue","FILE \"one.bin\" BINARY");
    var play=Sample("clean/sets/all.m3u","../discs/one.cue");
    var cleanProfile=profile with {RomDirectory=clean};
    var discSet=LibraryImport.ScanRoms(cleanProfile,default).ToArray();
    Check(discSet.Length==1 && discSet[0].Game.Path==play,"valid cross-folder playlist remains grouped");
    var miss=Sample("clean/missing.cue","FILE broken.bin BINARY");
    Check(!LibraryImport.ScanRoms(cleanProfile,default).Any(x=>x.Game.Path==miss),"missing track rejected");
    var first=await RomImport.RunAsync(clean,exe,true,cleanProfile,null,default,true);
    var nextProfile=cleanProfile with { Name="Alternate",Extensions="gba" };
    var gba=Sample("clean/subdir/Test.GBA","test-gba");
    var changed=await RomImport.RunAsync(clean,exe,true,nextProfile,null,default,true);
    Check(changed.Games.Any(x=>x.Path==gba),"two automatic profiles on the same tree");
    var same=await RomImport.RunAsync(clean,exe,true,nextProfile,null,default,true);
    Check(same.Progress.Operation=="Recently scanned","repeated successful automatic profile throttled");
    var many=Directory.CreateDirectory(Path.Combine(root.FullName,"many")).FullName;
    for(int i=0;i<300;i++) Sample($"many/sub-{i%4}/nested/{i}.gba",$"unique-{i}");
    var large=await RomImport.RunAsync(many,exe,true,nextProfile,null,default);
    Check(large.Progress.Imported==300 && large.Progress.Recent.Length==24,"multi-batch import under explicitly selected root");
    var cancelAfterBatch=new CancellationTokenSource();
    var laterRoot=Directory.CreateDirectory(Path.Combine(root.FullName,"later")).FullName;
    for(int i=0;i<300;i++) Sample($"later/sub/{i}.gba",$"resume-{i}");
    var interrupted=await RomImport.RunAsync(laterRoot,exe,true,nextProfile,new StopAfterBatch(cancelAfterBatch),cancelAfterBatch.Token);
    Check(interrupted.Canceled && interrupted.Games.Length==256,"completed batch retained on interruption");
    var resumed=await RomImport.RunAsync(laterRoot,exe,true,nextProfile,null,default);
    Check(resumed.Progress.Duplicates==256 && resumed.Games.Length==44,"resume only missing files");
    var cancelled=await RomImport.RunAsync(games,exe,true,profile,null,new CancellationToken(true));
    Check(cancelled.Canceled && cancelled.Games.Length==0,"cancellation");
}
finally { root.Delete(true); }
return failed==0 ? 0 : 1;

sealed class StopAfterBatch(CancellationTokenSource source):IProgress<RomImportProgress>
{
    public void Report(RomImportProgress progress)
    {
        if(progress.Operation=="Saved a batch to the library") source.Cancel();
    }
}
