using System.IO;
using System.Diagnostics;
using GHelper.Intelligence;

internal static class AudioTests
{
    private const int Rate = 16000;
    private const int FrameSamples = 400; // 25 ms

    private static float[] Tone(double hz, double amp, int n = FrameSamples)
    {
        var s = new float[n];
        for (int i = 0; i < n; i++) s[i] = (float)(amp * Math.Sin(2 * Math.PI * hz * i / Rate));
        return s;
    }

    private static float[] Noise(double amp, int n = FrameSamples)
    {
        var rng = new Random(1234); var s = new float[n];
        for (int i = 0; i < n; i++) s[i] = (float)((rng.NextDouble() * 2 - 1) * amp);
        return s;
    }

    public static void RunAnalyzer()
    {
        var a = new AudioReactiveAnalyzer();
        double dt = FrameSamples / (double)Rate;
        AudioFrame Run(float[] frame, int count)
        {
            AudioFrame f = default;
            for (int i = 0; i < count; i++) f = a.Process(frame, Rate, dt);
            return f;
        }
        var silence = Run(new float[FrameSamples], 40);
        Console.WriteLine($"AUDIO silence level={silence.Level:0.0000} rms={silence.Rms:0.0000} voice={silence.VoiceActivity} floor={a.NoiseFloor:0.0000}");
        var quiet = Run(Tone(220, 0.02), 40);
        Console.WriteLine($"AUDIO quiet level={quiet.Level:0.000} voice={quiet.VoiceActivity}");
        var normal = Run(Tone(220, 0.15), 40);
        Console.WriteLine($"AUDIO normal level={normal.Level:0.000} voice={normal.VoiceActivity}");
        var loud = Run(Tone(220, 0.6), 40);
        Console.WriteLine($"AUDIO emphasized level={loud.Level:0.000} peak={loud.Peak:0.000} voice={loud.VoiceActivity}");
        var noise = Run(Noise(0.01), 80);
        Console.WriteLine($"AUDIO noise level={noise.Level:0.000} floor={a.NoiseFloor:0.0000} voice={noise.VoiceActivity}");
        var decay = Run(new float[FrameSamples], 40);
        Console.WriteLine($"AUDIO decay level={decay.Level:0.0000} voice={decay.VoiceActivity}");

        // Attack/release timing
        var b = new AudioReactiveAnalyzer();
        var attack = b.Process(Tone(220, 0.2), Rate, dt);
        double after1 = attack.Level;
        for (int i = 0; i < 4; i++) attack = b.Process(new float[FrameSamples], Rate, dt);
        double after100 = attack.Level;
        for (int i = 0; i < 40; i++) attack = b.Process(new float[FrameSamples], Rate, dt);
        double after1s = attack.Level;
        Console.WriteLine($"AUDIO attack after1frame={after1:0.000} release100ms={after100:0.000} release1s={after1s:0.0000}");

        // Band separation
        var c = new AudioReactiveAnalyzer();
        AudioFrame Band(double hz) { AudioFrame f = default; for (int i = 0; i < 20; i++) f = c.Process(Tone(hz, 0.2), Rate, dt); return f; }
        var low = Band(150); var mid = Band(900); var high = Band(3200);
        Console.WriteLine($"AUDIO bands low(150)={low.Low:0.00}/{low.Mid:0.00}/{low.High:0.00} mid(900)={mid.Low:0.00}/{mid.Mid:0.00}/{mid.High:0.00} high(3200)={high.Low:0.00}/{high.Mid:0.00}/{high.High:0.00}");

        bool ok = silence.Level < 0.02 && !silence.VoiceActivity
            && quiet.Level > silence.Level + 0.01 && normal.Level > quiet.Level + 0.05 && loud.Level > normal.Level + 0.05 && loud.Level <= 1.0
            && decay.Level < 0.02 && !decay.VoiceActivity
            && after1 > 0.15 && after100 > 0.01 && after1s < 0.02
            && low.Low > low.Mid && low.Low > low.High && mid.Mid > mid.Low && mid.Mid > mid.High && high.High > high.Low && high.High > high.Mid;
        Console.WriteLine("AUDIO ANALYZER " + (ok ? "PASS" : "FAIL"));
    }

    public static void RunTts()
    {
        using var speech = new SpeechService();
        var levels = new List<double>();
        var states = new List<IntelligenceVisualState>();
        var syncErrors = new List<double>();
        bool done = false;
        var sw = Stopwatch.StartNew();
        var poll = Task.Run(async () =>
        {
            while (!done || IntelligenceState.Shared.State == IntelligenceVisualState.Speaking)
            {
                var st = IntelligenceState.Shared.State;
                if (states.Count == 0 || states[^1] != st) states.Add(st);
                if (st == IntelligenceVisualState.Speaking)
                {
                    levels.Add(IntelligenceState.Shared.Level);
                    syncErrors.Add(Math.Abs(speech.LastSyncMs - speech.LastPositionMs));
                }
                await Task.Delay(10);
            }
        });
        var result = speech.Speak("WinXotic Intelligence is online. Your gaming environment is under your command.");
        sw.Stop();
        done = true;
        poll.Wait(3000);
        Console.WriteLine($"TTS played={result.Played} duration={result.DurationSeconds:0.00}s frames={result.FramesAnalyzed} error={result.Error} wall={sw.ElapsedMilliseconds}ms");
        Console.WriteLine($"TTS levels samples={levels.Count} max={levels.DefaultIfEmpty(0).Max():0.000} avg={levels.DefaultIfEmpty(0).Average():0.000} syncErrAvgMs={syncErrors.DefaultIfEmpty(0).Average():0.0} syncErrMaxMs={syncErrors.DefaultIfEmpty(0).Max():0.0}");
        Console.WriteLine($"TTS states={string.Join(">", states)} final={IntelligenceState.Shared.State} finalLevel={IntelligenceState.Shared.Level:0.000}");

        // Cancellation / interruption
        var longTask = speech.SpeakAsync("This is a long spoken response that should be interrupted before it finishes. It keeps talking for several seconds so the cancellation can be measured accurately.");
        var sw2 = Stopwatch.StartNew();
        while (sw2.ElapsedMilliseconds < 20000 && !(IntelligenceState.Shared.State == IntelligenceVisualState.Speaking && IntelligenceState.Shared.Level > 0.03)) Thread.Sleep(10);
        bool sawSpeaking = IntelligenceState.Shared.State == IntelligenceVisualState.Speaking;
        double levelBefore = IntelligenceState.Shared.Level;
        var stopSw = Stopwatch.StartNew();
        speech.Stop();
        var cancelResult = longTask.GetAwaiter().GetResult();
        stopSw.Stop();
        Thread.Sleep(150);
        Console.WriteLine($"TTS cancel sawSpeaking={sawSpeaking} levelBefore={levelBefore:0.000} played={cancelResult.Played} error={cancelResult.Error} stopMs={stopSw.ElapsedMilliseconds} state={IntelligenceState.Shared.State} levelAfter={IntelligenceState.Shared.Level:0.000}");

        // Recognition of synthesized speech (offline SAPI)
        string wav = Path.Combine(Path.GetTempPath(), "winxotic-tts-test.wav");
        try
        {
            using (var synth = new System.Speech.Synthesis.SpeechSynthesizer())
            {
                synth.SetOutputToWaveFile(wav);
                synth.Speak("Launch Cyberpunk");
            }
            var rec = SpeechService.RecognizeFile(wav);
            Console.WriteLine($"STT success={rec.Success} text='{rec.Text}' confidence={rec.Confidence:0.00} error={rec.Error}");
        }
        catch (Exception ex) { Console.WriteLine("STT EXCEPTION " + ex.Message); }
        finally { try { File.Delete(wav); } catch { } }

        bool ok = result.Played && result.FramesAnalyzed > 0 && levels.Count > 0 && levels.Max() > 0.05
            && IntelligenceState.Shared.State is IntelligenceVisualState.Idle or IntelligenceVisualState.Interrupted
            && sawSpeaking && !cancelResult.Played && stopSw.ElapsedMilliseconds < 1500 && IntelligenceState.Shared.Level < 0.02;
        Console.WriteLine("AUDIO TTS " + (ok ? "PASS" : "FAIL"));
    }

    public static void RunMicrophone()
    {
        var devices = MicrophoneCapture.Devices();
        Console.WriteLine($"MIC devices={devices.Length} [{string.Join(" | ", devices)}]");
        if (devices.Length == 0) { Console.WriteLine("MIC BLOCKED no capture device"); return; }
        using var mic = new MicrophoneCapture();
        int frames = 0; double max = 0, maxRms = 0;
        mic.Frame += f => { Interlocked.Increment(ref frames); if (f.Level > max) max = f.Level; if (f.Rms > maxRms) maxRms = f.Rms; };
        mic.Start();
        Thread.Sleep(1500);
        bool wasCapturing = mic.IsCapturing;
        mic.Stop();
        Console.WriteLine($"MIC capturing={wasCapturing} frames={frames} maxLevel={max:0.000} maxRms={maxRms:0.0000} floor={mic.NoiseFloor:0.0000} state={IntelligenceState.Shared.State}");
        Console.WriteLine("MIC " + (frames > 10 ? "PASS" : "FAIL"));
    }
}
