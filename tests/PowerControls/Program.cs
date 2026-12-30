using GHelper.Mode;
using GHelper.Display;
using System.Diagnostics;
using System.Text.RegularExpressions;

internal static class Program
{
    private static int passed;
    private static void Check(bool ok, string name)
    {
        if (!ok) throw new Exception("FAIL "+name);
        Console.WriteLine($"PASS {++passed} {name}");
    }

    [STAThread]
    static void Main(string[] args)
    {
        foreach (var choice in Enum.GetValues<GHelper.PowerChoice>())
        {
            var calls = new List<string>();
            GHelper.DirectPower.Dispatch(choice,()=>{calls.Add("prepare");return Task.CompletedTask;},
                state=>{calls.Add(state.ToString());return true;},()=>calls.Add("resume"),calls.Add).GetAwaiter().GetResult();
            string expected = choice switch { GHelper.PowerChoice.Sleep=>"prepare,Suspend",GHelper.PowerChoice.Hibernate=>"prepare,Hibernate",
                GHelper.PowerChoice.Restart=>"/r /t 0",_=>"/s /t 0" };
            Check(string.Join(",",calls)==expected,"direct "+choice+" exactly once without forced app closure");
        }
        bool resumed = false;
        try { GHelper.DirectPower.Dispatch(GHelper.PowerChoice.Sleep,()=>Task.CompletedTask,_=>false,()=>resumed=true,_=>throw new Exception()).GetAwaiter().GetResult(); }
        catch(IOException) { }
        Check(resumed,"declined sleep resumes tracked session");
        // All write paths use an in-memory power plan, never the native adapter.
        Guid plan=Guid.NewGuid(), active=plan;
        int ac=4, dc=1, writes=0, activations=0;
        bool failDc=false, failApply=false, ignored=false, switchPlans=false, concurrent=false;
        var policy=new CpuBoostPolicy(()=>active,(_,plugged)=>plugged ? ac : dc,
            (_,plugged,value)=>
            {
                writes++;
                if (!plugged && failDc) return false;
                if (plugged) ac=value;
                else if (!ignored) dc=value;
                if (switchPlans) active=Guid.NewGuid();
                return true;
            },
            candidate=>
            {
                if (candidate!=active) throw new Exception("reactivated stale plan");
                activations++;
                if (concurrent) ac=6;
                return !failApply;
            });
        Check(policy.Effective(PowerLineStatus.Online)==4 && policy.Effective(PowerLineStatus.Offline)==1,
            "different AC and battery indices");
        Check(policy.Effective(PowerLineStatus.Unknown)==-1 && writes==0,"unknown supply does not imply AC");
        Check(!policy.TrySet(-1) && !policy.TrySet(7) && writes==0,"invalid requests rejected");
        active=Guid.Empty;
        Check(!policy.TrySet(1) && policy.Effective(PowerLineStatus.Online)==-1 && writes==0,"missing plan refused");
        active=plan;
        dc=-1;
        Check(!policy.TrySet(3) && writes==0,"unreadable battery plan refused");
        dc=1;
        failDc=true;
        Check(!policy.TrySet(0) && ac==4 && dc==1,"partial write rolls back AC");
        failDc=false;
        failApply=true;
        Check(!policy.TrySet(2) && ac==4 && dc==1,"activation failure restores original indices");
        failApply=false;
        ignored=true;
        Check(!policy.TrySet(5) && ac==4 && dc==1,"silent write failure caught by readback");
        ignored=false;
        int count=activations;
        switchPlans=true;
        Check(!policy.TrySet(0) && active!=plan && activations==count && ac==4 && dc==1,"changed plan never reactivated");
        switchPlans=false;
        active=plan;
        concurrent=true;
        Check(!policy.TrySet(2) && ac==6 && dc==1,"newer controller value retained");
        concurrent=false;
        Check(policy.TrySet(0) && ac==0 && dc==0,"disable confirmed on both sources");
        count=writes;
        Check(policy.TrySet(0) && writes==count,"no redundant write");
        Check(Enumerable.Range(0,7).All(mode=>policy.TrySet(mode) && ac==mode && dc==mode),"all supported boost modes accepted");
        if (args.Contains("--recovery")) BoostRecoveryTests.Run(Check);
        if (args.Contains("--sessions"))
        {
            ac=4; dc=1;
            Check(policy.BeginTemporary() && !policy.BeginTemporary(),"single boost snapshot");
            Check(policy.TrySet(0) && policy.TrySet(2) && policy.EndTemporary() && ac==4 && dc==1,"restore separate AC and battery after multiple changes");
            count=writes;
            Check(policy.EndTemporary() && writes==count,"duplicate disposal ignored");
            Check(policy.BeginTemporary() && policy.TrySet(0),"temporary override begins");
            ac=5;
            Check(policy.EndTemporary() && ac==5 && dc==1,"external AC override preserved while battery restored");
            Check(policy.BeginTemporary() && policy.TrySet(3),"begin before plan switch");
            active=Guid.NewGuid();
            count=writes;
            Check(!policy.TrySet(1) && !policy.EndTemporary() && writes==count,"changed plan is never rewritten");
            active=plan;
            ac=4; dc=1;
            Check(policy.BeginTemporary() && policy.TrySet(0),"begin before failed restore");
            failDc=true;
            Check(!policy.EndTemporary() && ac==0 && dc==0,"partial restore rolls back and signals failure");
            failDc=false;
            dc=-1;
            Check(!policy.BeginTemporary(),"no temporary boost with missing baseline");
            var owner=new TemporaryProfile();
            int saved=1;
            var changes = new List<(int,int)>();
            IDisposable? Borrow(int requested)=>owner.Borrow(requested,()=>saved,m=>m>=0 && m<4,(old,next)=>changes.Add((old,next)));
            Check(Borrow(1)==null && Borrow(-1)==null && Borrow(4)==null && changes.Count==0,"invalid and unchanged mode skipped");
            var lease=Borrow(3);
            Check(owner.Current==3 && saved==1 && Borrow(2)==null,"only one temporary profile and saved value unchanged");
            lease!.Dispose();
            lease.Dispose();
            Check(owner.Current==null && changes.SequenceEqual([(1,3),(3,1)]),"single restoration at process end");
            var revoked=Borrow(2);
            owner.Revoke();
            saved=2;
            var next=Borrow(3);
            revoked!.Dispose();
            Check(owner.Current==3 && changes.Count==4,"revoked lease cannot restore over new session");
            next!.Dispose();
            Check(changes.Last()==(3,2),"new manual preference is the next baseline");
            changes.Clear();
            try
            {
                using var unused=owner.Borrow(3,()=>saved,_=>true,(old,mode)=>
                {
                    changes.Add((old,mode));
                    if(mode==3) throw new IOException();
                });
                throw new Exception("failure bypassed");
            }
            catch(IOException) {}
            Check(owner.Current==null && changes.SequenceEqual([(2,3),(3,2)]),"partial apply rolls back on exception");
            try
            {
                using var cancellation=Borrow(1);
                throw new OperationCanceledException();
            }
            catch(OperationCanceledException) {}
            Check(owner.Current==null && changes.Last()==(1,2),"cancelled tracking releases profile");
            int releases=0;
            bool valid=true;
            var removed=owner.Borrow(3,()=>saved,_=>valid,(_,_)=>{},()=>releases++);
            valid=false;
            removed!.Dispose();
            Check(releases==1 && owner.Current==null,"deleted prior mode still releases boost");
            var overridden=owner.Borrow(1,()=>saved,_=>true,(_,_)=>{},()=>releases++);
            owner.Revoke();
            overridden!.Dispose();
            Check(releases==2,"manual takeover releases boost exactly once");
        }
        using var box=new ComboBox();
        box.Items.AddRange(["off","on","aggressive","efficient","efficient aggressive","guaranteed","efficient guaranteed"]);
        var selector=new CpuBoostSelector(box);
        int edits=0;
        box.SelectedValueChanged+=(_,_)=> { if (selector.UserChoice) edits++; };
        selector.Refresh(4);
        selector.Refresh(1);
        Check(box.SelectedIndex==1 && edits==0,"refresh produces no user edits");
        box.SelectedIndex=5;
        Check(edits==1,"controller index change commits once");
        selector.Refresh(-1);
        Check(!box.Enabled && box.SelectedIndex==-1 && edits==1,"unknown state unavailable, never false off");
        TestBrightness().GetAwaiter().GetResult();
        if (args.Contains("--read-only"))
        {
            CompareNativeRead();
            Console.WriteLine(LcdBrightness.Read()==null ? "LCD unavailable on current desktop" : "LCD reading available");
        }
    }

    private static async Task TestBrightness()
    {
        var panel = new LcdReading("fixture",46);
        int writes = 0;
        bool Reject(string id,int value) { writes++; return false; }
        var result = await LcdBrightness.ChangeAsync(panel.Instance,46,()=>panel,Reject,default);
        Check(result.Confirmed && writes==0,"no redundant brightness write");
        result = await LcdBrightness.ChangeAsync("another",70,()=>panel,Reject,default);
        Check(!result.Confirmed && writes==0,"different display never receives change");
        result = await LcdBrightness.ChangeAsync(panel.Instance,70,()=>null,Reject,default);
        Check(!result.Confirmed && writes==0 && result.Current==null,"missing panel refused");
        result = await LcdBrightness.ChangeAsync(panel.Instance,70,()=>panel,Reject,default);
        Check(!result.Confirmed && writes==1 && result.Current==panel,"provider rejection preserves observed value");
        int reads=0;
        result = await LcdBrightness.ChangeAsync(panel.Instance,70,()=>++reads<3 ? panel : panel with {Percent=70},(_,_)=>true,default).ConfigureAwait(false);
        Check(result.Confirmed && reads==3,"delayed panel readback confirms exact request");
        result = await LcdBrightness.ChangeAsync(panel.Instance,70,()=>panel,(_,_)=>true,default).ConfigureAwait(false);
        Check(!result.Confirmed && result.Current==panel,"ignored brightness request not reported as success");
        using var cancellation=new CancellationTokenSource();
        cancellation.Cancel();
        try { await LcdBrightness.ChangeAsync(panel.Instance,70,()=>panel,Reject,cancellation.Token);throw new Exception("ignored cancellation"); }
        catch(OperationCanceledException) {Check(writes==1,"cancelled request skips provider");}
    }

    private static void CompareNativeRead()
    {
        // Query only. Never activate, modify or replace a plan.
        var source=SystemInformation.PowerStatus.PowerLineStatus;
        var info=new ProcessStartInfo(Path.Combine(Environment.SystemDirectory,"powercfg.exe"))
            {UseShellExecute=false,RedirectStandardOutput=true,CreateNoWindow=true};
        info.ArgumentList.Add("/qh");
        info.ArgumentList.Add("SCHEME_CURRENT");
        info.ArgumentList.Add("54533251-82be-4824-96c1-47b60b740d00");
        info.ArgumentList.Add("be337238-0d82-4146-a960-4f3749d470c7");
        using var query=Process.Start(info)!;
        var text=query.StandardOutput.ReadToEnd();
        query.WaitForExit();
        var indexes=Regex.Matches(text,"0x([a-fA-F0-9]{8})");
        Check(query.ExitCode==0 && indexes.Count==2 && source!=PowerLineStatus.Unknown,"Windows exposes AC and DC boost indices");
        int expected=Convert.ToInt32(indexes[source==PowerLineStatus.Online ? 0 : 1].Groups[1].Value,16);
        Check(PowerNative.GetEffectiveCPUBoost()==expected && PowerNative.GetCPUBoost()==expected,
            "native active-source read matches powercfg query");
    }
}

namespace GHelper
{
    static class Logger { public static void WriteLine(string message) {} }
    static class AppConfig { public static string GetModeString(string key) => throw new NotSupportedException(); }
    static class Program
    {
        public enum PowerSource { USBC }
        public static PowerSource currentSource => throw new NotSupportedException();
    }
}
