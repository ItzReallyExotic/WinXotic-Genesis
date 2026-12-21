using System.Runtime.InteropServices;
using GHelper;

if (args is ["--genesis-adlx", var command])
{
    switch (Environment.GetEnvironmentVariable("GENESIS_TEST_DRIVER"))
    {
        case "stall": Thread.Sleep(15000); return 1;
        case "fault": return unchecked((int)0xc0000005);
        case "normal": return command == "read" ? 0x521B : 0x520C;
        default: return 2;
    }
}
if (args is ["--broker", var mode])
{
    Environment.SetEnvironmentVariable("GENESIS_TEST_DRIVER", mode);
    var watch = System.Diagnostics.Stopwatch.StartNew();
    var result = AmdDriverSession.Query();
    if (mode == "normal")
    {
        if (!result.Read(1).Enabled || !result.Read(2).Supported || result.Read(2).Enabled ||
            result.Read(3).Supported || !AmdDriverSession.Change(2, true).Enabled) return 1;
    }
    else
    {
        if (result.Read(1).Available || watch.ElapsedMilliseconds > 8500) return 1;
        var start = watch.ElapsedMilliseconds;
        if (AmdDriverSession.Query().Read(1).Available || watch.ElapsedMilliseconds - start > 100) return 1;
    }
    Console.WriteLine($"PASS worker {mode} in {watch.ElapsedMilliseconds} ms");
    return 0;
}
if (args is ["--read-installed"])
{
    string path = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
        "Programs", "WinXotic Genesis", "ExoticAdlxBridge.dll");
    var installed = NativeLibrary.Load(path);
    NativeLibrary.SetDllImportResolver(typeof(AmdGraphicsFeatures).Assembly,
        (name, _, _) => name == "ExoticAdlxBridge.dll" ? installed : throw new InvalidOperationException(name));
    var clock = System.Diagnostics.Stopwatch.StartNew();
    for (int round = 0; round < 3; round++)
    {
        foreach (int feature in new[] { AmdGraphicsFeatures.Afmf, AmdGraphicsFeatures.Rsr, AmdGraphicsFeatures.Ris })
        {
            long start = clock.ElapsedMilliseconds;
            if (!AmdGraphicsFeatures.TryGetState(feature, out bool supported, out bool enabled)) return 1;
            Console.WriteLine($"Read {feature}: supported={supported} enabled={enabled} ms={clock.ElapsedMilliseconds - start}");
        }
    }
    return 0;
}

// Mixed write tests may only use a fixture with a dedicated marker export.
var fixture = NativeLibrary.Load(Path.GetFullPath(args.Single()));
if (!NativeLibrary.TryGetExport(fixture, "GenesisTestOnly", out _)) throw new InvalidOperationException("Fixture required");
NativeLibrary.SetDllImportResolver(typeof(AmdGraphicsFeatures).Assembly,
    (name, _, _) => name == "ExoticAdlxBridge.dll" ? fixture : throw new InvalidOperationException(name));
using var barrier = new Barrier(8);
int failures = 0;
var threads = Enumerable.Range(0, 8).Select(i => new Thread(() =>
{
    barrier.SignalAndWait();
    for (int n = 0; n < 40; n++)
    {
        bool ok = (i % 2 == 0)
            ? AmdGraphicsFeatures.TryGetState(1, out var supported, out var enabled) && supported && !enabled
            : AmdGraphicsFeatures.TrySetState(2, true);
        if (!ok) Interlocked.Increment(ref failures);
    }
})).ToArray();
foreach (var thread in threads) thread.Start();
foreach (var thread in threads) if (!thread.Join(15000)) Environment.Exit(2);
Console.WriteLine($"320 mixed calls, {failures} failed");
return failures == 0 ? 0 : 1;

static class Logger { public static void WriteLine(string text) => Console.Error.WriteLine(text); }
