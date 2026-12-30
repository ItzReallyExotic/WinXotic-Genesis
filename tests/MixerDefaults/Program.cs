using GHelper;

// Synthetic endpoint IDs and a disposable store only. No Windows audio calls.
int checks=0;
void Check(bool ok,string message)
{
    if(!ok)throw new Exception(message);
    checks++;
}
var directory=Directory.CreateTempSubdirectory("MixerDefaults-");
try
{
    Check(MixerDefaultsBackup.NeedsWrite("Cetra","Cetra","System"),"initial policy write");
    Check(!MixerDefaultsBackup.NeedsWrite("Cetra","System","System"),"paired role already moved");
    try{MixerDefaultsBackup.NeedsWrite("Cetra","Other","System");throw new Exception("concurrent change overwritten");}
    catch(InvalidOperationException){checks++;}
    string[] roles=["Render.Console","Render.Multimedia","Render.Communications",
                    "Capture.Console","Capture.Multimedia","Capture.Communications"];
    var current=roles.ToDictionary(r=>r,r=>"initial-"+r);
    bool Replace(string role,string expected,string value)
    {
        Check(current[role]==expected,"Stale write");
        current[role]=value;
        return true;
    }
    void Mutate(Action<MixerDefaultsBackup> action)=>MixerDefaultsBackup.Edit((data,flush)=>{
        action(data);
        return true;
    },directory.FullName);
    Mutate(data=>{foreach(var key in roles)data.Capture(key,current[key]);});
    Mutate(data=>{
        Check(!data.Automatic,"Recovery should require opt-in");
        foreach(var key in roles)
        {
            data.Capture(key,"replacement");
            Check(data.Original[key]==current[key],"Original overwritten");
            data.Stage(key,current[key],"temp","owner");
            current[key]="temp";
        }
    });
    Mutate(data=>{
        data.Restore(false,_=>true,r=>current[r],Replace);
        Check(current.Values.All(x=>x=="temp"),"Opt out ignored");
        data.Automatic=true;
        data.Restore(false,s=>s=="other",r=>current[r],Replace);
        Check(data.Pending.Count==6,"Another process lost its changes");
        data.Stage(roles[0],"temp","temp2","owner");
        current[roles[0]]="temp2";
        current[roles[1]]="user-change";
    });
    Mutate(data=>{
        int skipped=data.Restore(false,s=>s=="owner",r=>current[r],
            (key,before,id)=>key!=roles[2] && Replace(key,before,id));
        Check(skipped==1 && data.Pending.Count==1,"Disconnected role lost");
        Check(current[roles[1]]=="user-change","Clobbered later user change");
        Check(current[roles[0]]==data.Original[roles[0]],"Intermediate value restored");
        Check(current[roles[2]]=="temp","Unavailable target changed");
    });
    Mutate(data=>{
        data.Restore(false,_=>true,r=>current[r],Replace);
        Check(data.Pending.Count==0,"Retry failed");
        data.Automatic=false;
        foreach(var key in roles)current[key]="external";
        Check(data.Restore(true,_=>false,r=>current[r],Replace)==0,"Emergency restore failed");
        foreach(var key in roles)Check(current[key]=="initial-"+key,"Wrong emergency target");
        data.Stage(roles[0],current[roles[0]],"never-applied","owner");
        data.Automatic=true;
    });
    Mutate(data=>{
        data.Restore(false,_=>true,r=>current[r],(_,_,_)=>throw new Exception("Unapplied write must not restore"));
        Check(data.Pending.Count==0,"Aborted change left active");
    });
    Console.WriteLine($"PASS {checks} Windows defaults backup and restore assertions using fake endpoints");
}
finally
{
    foreach(string name in new[]{"OriginalWindowsAudio.json","OriginalWindowsAudio.json.bak"})
        File.Delete(Path.Combine(directory.FullName,name));
    directory.Delete();
}
