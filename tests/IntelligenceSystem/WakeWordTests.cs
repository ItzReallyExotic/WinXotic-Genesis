using System.Diagnostics;
using System.IO;
using GHelper.Intelligence;
using NAudio.Wave;

public static class WakeWordTests
{
    // Synthetic-audio engine test (not physical validation): feeds WAV files through the real
    // sherpa-onnx keyword engines and checks wake-phrase detection, priority interruption
    // detection and false triggers on unrelated speech.
    public static int Run(string[] paths, int sensitivity = 50)
    {
        string? dir = WakeWordEngine.ResolveModelDir();
        Console.WriteLine("KWS model dir: " + (dir ?? "MISSING"));
        if (dir == null) return 1;
        using var wake = new WakeWordEngine(priorityMode: false);
        using var priority = new WakeWordEngine(priorityMode: true);
        bool wakeLoaded = wake.EnsureLoaded(sensitivity);
        bool priorityLoaded = priority.EnsureLoaded(sensitivity);
        Console.WriteLine($"KWS wakeLoaded={wakeLoaded} priorityLoaded={priorityLoaded} threshold={WakeWordEngine.ThresholdForSensitivity(sensitivity):0.000} boost={WakeWordEngine.BoostForSensitivity(sensitivity):0.00} wakeError={wake.Error} priorityError={priority.Error}");
        if (!wakeLoaded || !priorityLoaded) return 1;

        int failures = 0;
        foreach (string path in paths)
        {
            if (!File.Exists(path)) { Console.WriteLine("MISSING WAV " + path); failures++; continue; }
            string name = Path.GetFileName(path);
            bool expectWake = name.StartsWith("hey_axiom", StringComparison.OrdinalIgnoreCase)
                || name.StartsWith("axiom_", StringComparison.OrdinalIgnoreCase);
            bool expectPriority = name.StartsWith("priority_", StringComparison.OrdinalIgnoreCase);
            var samples = ReadMono16k(path);
            if (expectPriority)
            {
                var (detections, labels, avg, max) = Detect(priority, samples);
                bool labelOk = detections == 0 || labels.All(WakeWordEngine.IsPriorityLabel);
                bool ok = detections >= 1 && labelOk;
                if (!ok) failures++;
                Console.WriteLine($"{(ok ? "PASS" : "FAIL")} {name}: priority detections={detections} labels=[{string.Join(",", labels)}] expected=>=1 avgFrame={avg:0.000}ms maxFrame={max:0.000}ms audio={samples.Length / 16000.0:0.00}s");
                continue;
            }
            if (expectWake)
            {
                var (detections, labels, avg, max) = Detect(wake, samples);
                bool labelOk = detections == 0 || labels.All(l => !WakeWordEngine.IsPriorityLabel(l));
                bool ok = detections >= 1 && labelOk;
                if (!ok) failures++;
                Console.WriteLine($"{(ok ? "PASS" : "FAIL")} {name}: wake detections={detections} labels=[{string.Join(",", labels)}] expected=>=1 avgFrame={avg:0.000}ms maxFrame={max:0.000}ms audio={samples.Length / 16000.0:0.00}s");
                continue;
            }
            var w = Detect(wake, samples);
            var p = Detect(priority, samples);
            bool quietOk = w.detections == 0 && p.detections == 0;
            if (!quietOk) failures++;
            Console.WriteLine($"{(quietOk ? "PASS" : "FAIL")} {name}: wake={w.detections} priority={p.detections} expected=0 avgFrame={w.avg:0.000}/{p.avg:0.000}ms audio={samples.Length / 16000.0:0.00}s");
        }
        Console.WriteLine($"KWS SUMMARY failures={failures}");
        return failures;
    }

    private static (int detections, List<string> labels, double avg, double max) Detect(WakeWordEngine engine, float[] samples)
    {
        int detections = 0;
        var labels = new List<string>();
        engine.Reset();
        double maxFrameMs = 0, totalMs = 0;
        int frames = 0;
        const int frameSamples = 400;
        for (int off = 0; off < samples.Length; off += frameSamples)
        {
            int len = Math.Min(frameSamples, samples.Length - off);
            var frame = new float[len];
            Array.Copy(samples, off, frame, 0, len);
            var sw = Stopwatch.StartNew();
            bool hit = engine.ProcessDetailed(frame, out string? label);
            sw.Stop();
            totalMs += sw.Elapsed.TotalMilliseconds;
            if (sw.Elapsed.TotalMilliseconds > maxFrameMs) maxFrameMs = sw.Elapsed.TotalMilliseconds;
            frames++;
            if (hit) { detections++; if (!string.IsNullOrEmpty(label)) labels.Add(label!); }
        }
        // 0.5 s trailing silence lets the streaming decoder flush.
        for (int i = 0; i < 20; i++)
        {
            var silence = new float[frameSamples];
            if (engine.ProcessDetailed(silence, out string? label))
            {
                detections++;
                if (!string.IsNullOrEmpty(label)) labels.Add(label!);
            }
        }
        return (detections, labels, totalMs / Math.Max(1, frames), maxFrameMs);
    }

    internal static float[] ReadMono16k(string path)
    {
        using var reader = new WaveFileReader(path);
        var provider = reader.ToSampleProvider();
        var all = new List<float>();
        var buffer = new float[4096];
        int read;
        while ((read = provider.Read(buffer, 0, buffer.Length)) > 0)
            for (int i = 0; i < read; i++) all.Add(buffer[i]);
        int channels = reader.WaveFormat.Channels;
        int sourceRate = reader.WaveFormat.SampleRate;
        int sourceFrames = channels > 0 ? all.Count / channels : 0;
        var mono = new float[sourceFrames];
        for (int i = 0; i < sourceFrames; i++)
        {
            double sum = 0;
            for (int c = 0; c < channels; c++) sum += all[i * channels + c];
            mono[i] = (float)(sum / channels);
        }
        if (sourceRate == 16000) return mono;
        int length = Math.Max(1, (int)Math.Round(mono.Length * 16000.0 / sourceRate));
        var output = new float[length];
        double step = (double)sourceRate / 16000.0;
        for (int i = 0; i < length; i++)
        {
            double position = i * step;
            int index = (int)position;
            double fraction = position - index;
            float a = mono[Math.Min(index, mono.Length - 1)];
            float b = mono[Math.Min(index + 1, mono.Length - 1)];
            output[i] = (float)(a + (b - a) * fraction);
        }
        return output;
    }
}
