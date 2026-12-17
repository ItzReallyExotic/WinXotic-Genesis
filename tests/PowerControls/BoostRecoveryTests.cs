using GHelper.Mode;

internal static class BoostRecoveryTests
{
    internal static void Run(Action<bool, string> check)
    {
        var root = Directory.CreateTempSubdirectory("winxotic-boost-test-");
        try
        {
            foreach (string scenario in new[] {"complete","crash","partial","switch","other","corrupt",
                         "bad checksum","second","retry","denied","review","previous","restore","invalid"})
            {
                string folder = Path.Combine(root.FullName,scenario);
                string pending = Path.Combine(folder,"boost.json");
                string review = Path.Combine(folder,"boost.review.json");
                int ac=4, dc=1, writes=0;
                bool reject=false;
                Guid active=Guid.NewGuid();
                using var first=new BoostRecovery(folder);
                using var next=new BoostRecovery(folder);
                CpuBoostPolicy Create(BoostRecovery storage) => new(()=>active, (_,plugged)=>plugged?ac:dc,
                    (_,plugged,value)=>
                    {
                        if (!File.Exists(pending) && !File.Exists(review)) throw new Exception("write without prior journal");
                        writes++;
                        if (!plugged && reject) return false;
                        if (plugged) ac=value;
                        else dc=value;
                        return true;
                    },p=>p==active,storage);
                var policy=Create(first);
                var restarted=Create(next);
                if (!policy.BeginTemporary()) throw new Exception("cannot acquire test journal");
                if (scenario=="denied")
                {
                    Directory.CreateDirectory(pending);
                    check(!policy.TrySet(0) && writes==0,"no write without durable intent");
                    continue;
                }
                if (scenario=="invalid")
                {
                    check(!first.Prepare(new(active,4,1,4,1,9)) && !File.Exists(pending),"out-of-range journal refused");
                    continue;
                }
                if (!policy.TrySet(0)) throw new Exception("cannot stage temporary boost");
                if (scenario=="complete")
                {
                    check(restarted.RecoverTemporary()==BoostRecoveryResult.Unavailable && !restarted.BeginTemporary(),"exclusive owner blocks second process");
                    check(policy.EndTemporary() && ac==4 && dc==1 && !File.Exists(pending),"verified live restoration consumes intent");
                    check(restarted.RecoverTemporary()==BoostRecoveryResult.None,"no replay after normal exit");
                    continue;
                }
                if (scenario=="second" && !policy.TrySet(2)) throw new Exception("second intent failed");
                if (scenario=="previous" && !first.Prepare(new(active,4,1,0,0,2))) throw new Exception("pending intent failed");
                first.Dispose(); // Simulate the OS releasing the handle after interruption, skipping EndTemporary.
                if (scenario=="partial") dc=1;
                if (scenario=="restore") ac=4;
                if (scenario=="switch") active=Guid.NewGuid();
                if (scenario=="other") ac=6;
                if (scenario=="corrupt") File.WriteAllText(pending,"{");
                if (scenario=="bad checksum")
                {
                    var document=System.Text.Json.Nodes.JsonNode.Parse(File.ReadAllText(pending))!;
                    document["Change"]!["Ac"]=3;
                    File.WriteAllText(pending,document.ToJsonString());
                }
                if (scenario=="review") File.Move(pending,review);
                if (scenario=="retry") reject=true;
                int start=writes;
                var result=restarted.RecoverTemporary();
                if (scenario is "crash" or "partial" or "second" or "previous" or "restore")
                {
                    check(result==BoostRecoveryResult.Restored && ac==4 && dc==1 && !File.Exists(review)
                        && !File.Exists(pending) && !File.Exists(pending+".bak"),scenario+" reconciled");
                    check(restarted.RecoverTemporary()==BoostRecoveryResult.None,scenario+" idempotent restart");
                }
                else
                {
                    check(result==BoostRecoveryResult.Review && File.Exists(review) && !restarted.BeginTemporary()
                        && (scenario=="retry" ? (ac,dc)==(0,0) : writes==start),scenario+" preserves evidence");
                    int after=writes;
                    check(restarted.RecoverTemporary()==BoostRecoveryResult.Review && after==writes,scenario+" no repeat writes");
                }
            }
        }
        finally
        {
            if (root.Parent?.FullName != Path.TrimEndingDirectorySeparator(Path.GetTempPath()) ||
                !root.Name.StartsWith("winxotic-boost-test-", StringComparison.Ordinal)) throw new IOException("Unexpected fixture path");
            root.Delete(true);
        }
    }
}
