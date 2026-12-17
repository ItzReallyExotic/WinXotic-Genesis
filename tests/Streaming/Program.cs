using System.Net;
using GHelper;
using GHelper.UI;
using GHelper.Streaming;
using static GHelper.SettingsForm;

int passes=0;
void Check(bool ok,string name)
{
    if (!ok) throw new InvalidOperationException("FAIL "+name);
    Console.WriteLine($"PASS {++passes} {name}");
}
var home = new SidebarItem(HudPage.Home,HudGlyph.Home);
var remote = new SidebarItem(HudPage.Remote,HudGlyph.Streaming);
var console = new SidebarItem(HudPage.PlayStation,HudGlyph.Controller);
Check((int)HudPage.Remote==5 && (int)HudPage.PlayStation==6 && (int)HudPage.PowerMenu==15,"preserve saved sidebar numeric IDs");
Check(MergeStreamingEntries([remote,home,console]).SequenceEqual([remote,home]),"one streaming entry");
Check(MergeStreamingEntries([remote with {Hidden=true},home,console]).SequenceEqual([home,console with {Page=HudPage.Remote}]),"retain visible console icon and location");
Check(MergeStreamingEntries([remote with {Hidden=true},console with {Hidden=true}]).Single().Hidden,"both hidden remains hidden");

AppConfig.Set("exotic_remote_hosts","[{\"Name\":\"Legacy\",\"Address\":\"10.1.2.3\",\"WakeSeconds\":54}]");
AppConfig.Set("exotic_remote_last_host","10.1.2.3");
AppConfig.Set("exotic_remote_stream","{\"Fps\":90,\"HostAudio\":true}");
var prior=RemoteSettings.Hosts().Single();
Check(prior.WakeSeconds==54 && !prior.UseProfile && RemoteSettings.Options().Fps==90,"legacy host uses shared settings");
var id=Guid.NewGuid();
var pc=prior with {UseProfile=true, MoonlightId=id, Profile=RemoteSettings.Shared()};
var other=new RemoteHost("Synthetic second","192.168.1.5");
RemoteSettings.SaveHosts([pc,other]);
RemoteSettings.SaveOptions(RemoteSettings.Options() with {Fps=140,Mbps=65,Codec="HEVC"});
var saved=RemoteSettings.Hosts();
Check(saved[0].MoonlightId==id && saved[0].WakeSeconds==54 && saved[1]==other,"unrelated hosts and wake settings retained");
Check(RemoteSettings.Options() is {Fps:120,Mbps:65,Codec:"HEVC",HostAudio:true},"host-specific options sanitized");
AppConfig.Set("exotic_remote_last_host",other.Address);
Check(RemoteSettings.Options().Fps==90,"second host uses unchanged global profile");
RemoteSettings.SaveOptions(RemoteSettings.Options() with {Fps=60});
AppConfig.Set("exotic_remote_last_host",pc.Address);
Check(RemoteSettings.Options().Fps==120 && RemoteSettings.Shared().Fps==60,"editing global profile leaves private profile intact");
RemoteSettings.SaveHosts([saved[0] with {UseProfile=false},other]);
Check(RemoteSettings.Options().Fps==60 && RemoteSettings.Hosts()[0].Profile?.Fps==120,"opting out retains prior profile");
var argv=StreamingBackend.StreamArguments(pc.Address,"Game & Apps",saved[0].Profile!);
Check(argv[^3]=="--" && argv[^2]==pc.Address && argv[^1]=="Game & Apps","stream arguments separate target and title");
Check(CloudProvider.Available.Select(p=>p.Url.AbsoluteUri).SequenceEqual(new[]{"https://www.xbox.com/play","https://play.geforcenow.com/"}),"fixed HTTPS service shortcuts");

foreach(var address in new[]{"10.1.2.3","172.16.20.10","192.168.1.5","100.64.1.2","fd12::3","::ffff:10.1.2.3"})
    Check(PrivateEndpoint.Require(address).Length>0,"LAN or VPN address permitted");
foreach(var address in new[]{"203.0.113.7","172.32.1.2","100.128.1.2","0.0.0.0","127.0.0.1","169.254.169.254",
    "224.0.0.1","::1","ff02::1","2001:db8::1","::ffff:203.0.113.7","https://example.invalid","--help","host:80"})
{
    bool denied=false;
    try {PrivateEndpoint.Require(address);} catch(InvalidOperationException){denied=true;}
    Check(denied,"public, reserved or invalid endpoint denied");
}
var ip=IPAddress.Parse(pc.Address);
var resolved=await PrivateEndpoint.ResolveAsync("pc.invalid",default,(_,_)=>Task.FromResult(new[]{ip}));
Check(resolved==pc.Address,"synthetic DNS resolves to pinned private address");
foreach(var answers in new[]{new[]{ip,IPAddress.Parse("203.0.113.7")},Array.Empty<IPAddress>()})
{
    bool denied=false;
    try {await PrivateEndpoint.ResolveAsync("pc.invalid",default,(_,_)=>Task.FromResult(answers));}
    catch(InvalidOperationException){denied=true;}
    Check(denied,"mixed or empty DNS response rejected");
}
using var cancel=new CancellationTokenSource();
cancel.Cancel();
try {await PrivateEndpoint.ResolveAsync("pc.invalid",cancel.Token,(_,_)=>throw new Exception("lookup executed"));throw new Exception("ignored cancellation");}
catch(OperationCanceledException){Check(true,"cancelled lookup never dispatched");}

var migrated=new List<RemoteHost>{pc,other};
var moved=new RemoteHost("Changed name","192.168.1.21",id);
Check(MoonlightTarget.Merge(migrated,moved) && migrated.Count==2 && migrated[0]==(pc with {Address=moved.Address}),
    "address refresh by UUID preserves PC name, profile, wake data and other clients");
Check(!MoonlightTarget.Merge(migrated,moved with {MoonlightId=Guid.NewGuid()}) && migrated[0].MoonlightId==id,
    "different UUID cannot claim existing profile");
Check(!MoonlightTarget.Merge(migrated,moved with {Address=other.Address}),"do not overwrite another PC on address change");
var target=MoonlightTarget.Select(migrated[0],moved.Address,[moved]);
Check(target.Argument==id.ToString("D").ToUpperInvariant() && target.Endpoint==moved.Address,"paired UUID with private endpoint");
Check(target==MoonlightTarget.Select(migrated[0],moved.Address,[moved]),"unchanged target matches catalog");
Check(MoonlightTarget.Select(pc,pc.Address,[]).Argument==pc.Address,"portable or unknown registry uses private IP");
Check(MoonlightTarget.Select(other,other.Address,[pc]).Argument==other.Address,"unpaired host uses private IP");
foreach (var conflict in new[]{moved,pc with {MoonlightId=Guid.NewGuid()},pc with {Address="203.0.113.7"}})
{
    bool rejected=false;
    try {MoonlightTarget.Select(pc,pc.Address,[conflict]);} catch(InvalidOperationException){rejected=true;}
    Check(rejected,"saved identity or address conflict blocked");
}
bool refused=false;
try {MoonlightTarget.Select(pc,"203.0.113.9",[pc]);} catch(InvalidOperationException){refused=true;}
Check(refused,"saved UUID cannot override private endpoint requirement");

if (args.Contains("--origins"))
{
    foreach (var value in new[] { "10.1", "0x0a000001", "167772161", "012.0.0.1", "10.000.0.1", "10.0.1.999",
        "[pc.invalid]", "[10.1.1.1]", "[fd00::1]:48000", "fd00::1%5", "pc.invalid\n", "pc.invalid:443",
        "https://pc.invalid", "user@pc.invalid", @"\\pc.invalid\share", "--help", "pc.invalid/path" })
    {
        bool rejected = false;
        try { await PrivateEndpoint.ResolveAsync(value, default, (_,_) => throw new Exception("unexpected lookup")); }
        catch (InvalidOperationException) { rejected = true; }
        Check(rejected, "ambiguous or malformed PC rejected before DNS");
    }
    Check(await PrivateEndpoint.ResolveAsync("[fd00::a]",default,(_,_) => throw new Exception("unexpected lookup"))=="fd00::a",
        "bracketed private IPv6 retained");
    Check(PrivateEndpoint.Require("::ffff:"+pc.Address)==pc.Address,"mapped address canonicalized");
    var alias=pc with {Address="::ffff:"+pc.Address};
    Check(MoonlightTarget.Select(pc,pc.Address,[alias]).Argument==id.ToString("D").ToUpperInvariant(),
        "mapped private address retains pairing");
    foreach (var registry in new RemoteHost[][] { [pc,moved], [moved,pc], [pc,alias with {MoonlightId=Guid.NewGuid()}],
        [pc,pc with {Address="203.0.113.8"}] })
    {
        bool rejected=false;
        try {MoonlightTarget.Select(pc,pc.Address,registry);} catch (InvalidOperationException){rejected=true;}
        Check(rejected,"conflicting paired registry blocked regardless of order");
    }
    bool stale=false;
    try {MoonlightTarget.Select(pc,moved.Address,[pc]);} catch (InvalidOperationException){stale=true;}
    Check(stale,"numeric profile cannot silently switch endpoints");
    var profiles=new List<RemoteHost>{pc,other};
    foreach (var invalid in new[] { "203.0.113.7", "10.1", "bad.invalid:1234", "::ffff:"+other.Address })
        Check(!MoonlightTarget.Merge(profiles,pc with {Address=invalid}) && profiles.SequenceEqual(new[]{pc,other}),
            "disallowed import preserves profile collection");
    var named=pc with {Address="desktop.invalid"};
    var before=MoonlightTarget.Select(named,pc.Address,[named]);
    var after=MoonlightTarget.Select(named,moved.Address,[named]);
    Check(before!=after && before.Argument==after.Argument,"changed DNS invalidates catalog despite matching UUID");

    Check(MoonlightTarget.HasConflict(pc,[pc,moved]) &&
        MoonlightTarget.HasConflict(pc,[pc,pc with {MoonlightId=Guid.NewGuid()}]) &&
        !MoonlightTarget.HasConflict(pc,[pc,other]),"skip conflicting imports before profile changes");
    var intact=System.Text.Json.JsonSerializer.Serialize(pc);
    var damagedList="["+intact+",{\"Address\":\"10.2.3.4\",\"MoonlightId\":\"invalid\"}]";
    var overflow=System.Text.Json.JsonSerializer.Serialize(Enumerable.Repeat(pc,41));
    foreach(var damaged in new[]{damagedList,overflow,"[","null","{}"})
    {
        AppConfig.Set("exotic_remote_hosts",damaged);
        var recovered=RemoteSettings.Hosts(out bool editable);
        Check(!editable && (damaged==damagedList ? recovered.SequenceEqual(new[]{pc}) :
            damaged==overflow ? recovered.Length==40 : recovered.Length==0),"readable records survive malformed or oversized lists");
        Check(!RemoteSettings.SaveHosts([other]) && !RemoteSettings.SaveOptions(new StreamOptions(Fps:30)) &&
            AppConfig.GetString("exotic_remote_hosts","")==damaged && RemoteSettings.Shared().Fps==60,
            "editing damaged PC lists cannot lose hosts or overwrite shared defaults");
    }
    AppConfig.Set("exotic_remote_hosts","["+intact+"]");
    Check(RemoteSettings.SaveOptions(new StreamOptions(Fps:75)) && RemoteSettings.Options().Fps==75,
        "restoring host list re-enables per-PC editing");
}

if (args.Contains("--profiles"))
{
    var root = Directory.CreateTempSubdirectory("wx-synthetic-stream-");
    try
    {
        var path = AppConfig.FixturePath = Path.Combine(root.FullName, "settings.json");
        Check(RemoteSettings.SaveHosts([pc,other], RemoteSettings.Hosts(), pc.Address), "atomic host and selection commit");
        AppConfig.Set("exotic_remote_last_host","");
        Check(RemoteSettings.Edit().Host == pc,"legacy picker with no selection uses first PC profile");
        AppConfig.ReloadFixture();
        var first = RemoteSettings.Edit();
        var report = new StreamMeasurements().Report(pc.Address, first.Settings) with { PairedId = pc.MoonlightId };
        RemoteSettings.SaveReport(report);
        Check(RemoteSettings.SaveOptions(first.Settings with { Fps = 80 }, first), "save private video settings");
        AppConfig.ReloadFixture();
        var reopened = RemoteSettings.Edit();
        var launch = StreamingBackend.StreamArguments(reopened.Address, "Synthetic", reopened.Settings);
        Check(reopened.Host?.MoonlightId == id && launch[Array.IndexOf(launch,"--fps")+1] == "80" &&
            launch[^2] == pc.Address && RemoteSettings.Shared().Fps == 60, "reloaded private profile drives launch arguments");
        Check(RemoteSettings.Report() == report && RemoteSettings.ReportFor(other) == null, "measurements stay scoped to host");
        Check(!RemoteSettings.SaveOptions(first.Settings, first), "reject stale settings after same-host edit");
        var current = RemoteSettings.Hosts();
        Check(!RemoteSettings.SaveHosts([other], [pc,other], other.Address), "reject obsolete host list");
        Check(RemoteSettings.SaveHosts(current,current,other.Address), "select second PC");
        AppConfig.ReloadFixture();
        Check(RemoteSettings.Edit().Host == other && RemoteSettings.Report() == null &&
            !RemoteSettings.SaveOptions(first.Settings,reopened), "switch protects shared settings and hides previous measurements");
        var replacement = pc with { MoonlightId = Guid.NewGuid() };
        Check(RemoteSettings.SaveHosts([replacement,other],current,pc.Address) &&
            !RemoteSettings.SaveOptions(first.Settings,reopened) && RemoteSettings.Report() == null, "same-address replacement invalidates edit and report");
        Check(!RemoteSettings.SaveHosts([pc,pc with {Address="::ffff:"+pc.Address,MoonlightId=null}]) &&
            !RemoteSettings.SaveHosts([pc,other with {MoonlightId=id}]) && !RemoteSettings.SaveHosts([pc with {Address="203.0.113.4"}]) &&
            !RemoteSettings.SaveHosts([pc],null,other.Address), "reject duplicate aliases, IDs, invalid address and missing selection");
        AppConfig.Set("exotic_remote_hosts",System.Text.Json.JsonSerializer.Serialize(new[]{replacement, other with { Address="203.0.113.4" }}));
        Check(RemoteSettings.SaveOptions(new StreamOptions(Fps:82)) && RemoteSettings.Hosts()[1].Address == "203.0.113.4",
            "unrelated legacy address preserved without approving it for connections");
        AppConfig.ReloadFixture();
        replacement = RemoteSettings.Hosts()[0];
        var before = File.ReadAllBytes(path);
        using (File.Open(path,FileMode.Open,FileAccess.Read,FileShare.None))
            Check(!RemoteSettings.SaveHosts([other],RemoteSettings.Hosts(),other.Address) &&
                !RemoteSettings.SaveOptions(new StreamOptions(Fps:100)), "locked file rejects both edits");
        Check(RemoteSettings.Edit().Host == replacement && File.ReadAllBytes(path).SequenceEqual(before) &&
            !root.EnumerateFiles("*.tmp").Any(), "failed writes leave memory and disk unchanged");
        AppConfig.Set("exotic_remote_last_host",other.Address);
        AppConfig.Set("exotic_remote_stream","{");
        Check(!RemoteSettings.SaveOptions(new StreamOptions()) && AppConfig.GetString("exotic_remote_stream","") == "{",
            "damaged shared defaults remain recoverable");
    }
    finally
    {
        AppConfig.FixturePath = null;
        if (root.Parent?.FullName != Path.TrimEndingDirectorySeparator(Path.GetTempPath()) ||
            !root.Name.StartsWith("wx-synthetic-stream-",StringComparison.Ordinal)) throw new IOException("Unexpected fixture");
        root.Delete(true);
    }
}
