using System.IO;
using System.Speech.Synthesis;
using NAudio.Wave;

internal static class PlaybackProbe
{
    public static void Run()
    {
        Console.WriteLine("WAVEOUT DeviceCount=" + WaveOut.DeviceCount);
        for (int i = 0; i < WaveOut.DeviceCount; i++) Console.WriteLine($"  dev {i}: {WaveOut.GetCapabilities(i).ProductName}");
        byte[] wav;
        using (var synth = new SpeechSynthesizer())
        {
            synth.SetOutputToWaveFile(Path.Combine(Path.GetTempPath(), "probe.wav"));
            synth.Speak("Testing audio playback now.");
        }
        wav = File.ReadAllBytes(Path.Combine(Path.GetTempPath(), "probe.wav"));
        Console.WriteLine("wav bytes=" + wav.Length);
        using var ms = new MemoryStream(wav);
        using var reader = new WaveFileReader(ms);
        Console.WriteLine($"fmt rate={reader.WaveFormat.SampleRate} ch={reader.WaveFormat.Channels} bits={reader.WaveFormat.BitsPerSample} dur={reader.TotalTime.TotalSeconds:0.00}");
        using var wo = new WaveOutEvent { DeviceNumber = -1, DesiredLatency = 80 };
        wo.PlaybackStopped += (_, e) => Console.WriteLine("PlaybackStopped ex=" + (e.Exception?.ToString() ?? "none"));
        wo.Init(reader);
        wo.Play();
        for (int i = 0; i < 60; i++)
        {
            Thread.Sleep(100);
            Console.WriteLine($"t={i * 100}ms state={wo.PlaybackState} pos={wo.GetPosition()}");
            if (wo.PlaybackState == PlaybackState.Stopped) break;
        }
    }
}
