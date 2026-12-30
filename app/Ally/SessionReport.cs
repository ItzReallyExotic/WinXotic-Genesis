using System.Globalization;
using System.Text;
using System.Text.Json;

namespace GHelper.Ally;

internal readonly record struct PerformanceSample(long Time, float Fps, float P99, float Low, float Apu,
    float Device, int Limit, int Gpu, string Reason);

internal static class SessionReport
{
    private static readonly object Gate = new();
    private static readonly Queue<PerformanceSample> history = new();
    private static readonly Queue<string> events = new();
    private static long begin, nextFlush;
    private static double joules, coveredSeconds;
    private static PerformanceSample prior;
    private static string? key;
    private static double? overhead;
    private static long measured;
    internal static double? Overhead
    {
        get { lock (Gate) return Environment.TickCount64 - measured < 60000 ? overhead : null; }
    }
    private static string last = "";
    internal static string DirectoryPath => Path.Combine(PulseMemory.Folder, "Reports");
    internal static void Note(string what)
    {
        lock (Gate)
        {
            if (events.Count == 48) events.Dequeue();
            events.Enqueue($"{DateTime.Now:HH:mm:ss}  {what}");
        }
    }
    internal static void Begin(string? identity)
    {
        lock (Gate)
        {
            Finish();
            key = identity;
            begin = Environment.TickCount64;
            nextFlush = begin + 60000;
            Note("Pulse started");
        }
    }
    internal static void Add(PerformanceSample p)
    {
        lock (Gate)
        {
            if (p.Device > p.Apu && p.Apu > 0 && p.Device - p.Apu < 40)
            {
                double sample = p.Device - p.Apu;
                overhead = overhead == null || p.Time - measured > 60000 ? sample : .9 * overhead + .1 * sample;
                measured = p.Time;
            }
            double seconds = (p.Time - prior.Time) / 1000d;
            if (seconds is > 0 and <= 3 && p.Device > 0 && prior.Device > 0)
            {
                joules += seconds * (prior.Device + p.Device) * .5;
                coveredSeconds += seconds;
            }
            if (prior.Limit != p.Limit) Note($"{p.Limit} W · {p.Reason}");
            prior = p;
            if (history.Count == 1800) history.Dequeue();
            history.Enqueue(p);
            if (p.Time >= nextFlush)
            {
                nextFlush = p.Time + 60000;
                Save(false);
            }
        }
    }
    internal static string Summary()
    {
        lock (Gate)
        {
            if (history.Count == 0) return last.Length > 0 ? last : "Start Pulse to measure a game.";
            var frames = history.Where(p => p.Fps > 0).Select(p => p.Fps).Order().ToArray();
            string Metric(IEnumerable<float> data, string unit)
            {
                var values = data.Where(x => x > 0 && float.IsFinite(x)).ToArray();
                return values.Length == 0 ? "unavailable" : $"{values.Average():F1} {unit}";
            }
            string median = frames.Length > 0 ? $"{frames[frames.Length/2]:F0}" : "unavailable";
            string energy = coveredSeconds > 0 ? $"{joules / 3600:F2} Wh over {coveredSeconds:F0}s" : "unavailable";
            return $"Pulse · last {history.Count} readings\nMedian FPS {median} · mean 1% low {Metric(history.Select(x=>x.Low),"FPS")}\n" +
                $"Mean p99 interval {Metric(history.Select(x=>x.P99),"ms")} · APU {Metric(history.Select(x=>x.Apu),"W")}\n" +
                $"Device {Metric(history.Select(x=>x.Device),"W")} · {Metric(history.Where(x=>x.Device > 0).Select(x=>x.Fps/x.Device),"FPS/W")}\n" +
                $"Session battery use {energy}\nTiming uses per-second presentation intervals. Generated frames may affect readings.";
        }
    }
    internal static string Timeline()
    {
        lock (Gate) return string.Join(Environment.NewLine, events.TakeLast(12));
    }
    internal static void Finish()
    {
        lock (Gate)
        {
            if (history.Count > 0) { last = Summary(); Save(true); }
            history.Clear();
            joules = coveredSeconds = begin = 0;
            prior = default;
            key = null;
        }
    }
    private static readonly SemaphoreSlim Writer = new(1);
    private static void Save(bool final)
    {
        if (key == null || history.Count < 5) return;
        var name = $"{key[..12]}-{begin}";
        var data = new { complete = final, summary = Summary(), timeline = events.ToArray(), samples = history.ToArray() };
        _ = WriteAsync(name, data);
    }
    private static async Task WriteAsync(string name, object data)
    {
        await Writer.WaitAsync().ConfigureAwait(false);
        try
        {
            await Task.Run(() =>
            {
                Directory.CreateDirectory(DirectoryPath);
                string file = Path.Combine(DirectoryPath, name + ".json");
                File.WriteAllText(file + ".tmp", JsonSerializer.Serialize(data));
                File.Move(file + ".tmp", file, true);
                foreach (var old in new DirectoryInfo(DirectoryPath).EnumerateFiles("*.json")
                    .Where(f => System.Text.RegularExpressions.Regex.IsMatch(f.Name, @"^[A-F0-9]{12}-[0-9]+\.json$"))
                    .OrderByDescending(f=>f.LastWriteTimeUtc).Skip(30)) old.Delete();
            }).ConfigureAwait(false);
        }
        catch (Exception e) { Note("Report unavailable · " + e.GetType().Name); }
        finally { Writer.Release(); }
    }
}