using System.IO;
using System.Diagnostics;
using System.Windows;
using System.Windows.Threading;
using GHelper.Intelligence;

internal static class AnimationTests
{
    private static void Pump(int ms)
    {
        var frame = new DispatcherFrame();
        var timer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(ms) };
        timer.Tick += (_, _) => { timer.Stop(); frame.Continue = false; };
        timer.Start();
        Dispatcher.PushFrame(frame);
    }

    public static void Run()
    {
        var thread = new Thread(() =>
        {
            var state = IntelligenceState.Shared;
            state.Configure(true, 1.0, false);
            state.ResetAudio();
            state.SetState(IntelligenceVisualState.Idle, "Ready");

            var core = new AtomicCoreControl { Width = 220, Height = 220 };
            var core2 = new AtomicCoreControl { Width = 120, Height = 120 };
            var panel = new System.Windows.Controls.StackPanel { Orientation = System.Windows.Controls.Orientation.Horizontal };
            panel.Children.Add(core); panel.Children.Add(core2);
            var win = new Window { Width = 420, Height = 300, WindowStyle = WindowStyle.None, ShowInTaskbar = false, ShowActivated = false, Left = -2000, Top = -2000, Content = panel };
            win.Show();
            Pump(400);

            long f0 = core.FrameCount;
            Pump(600);
            long f1 = core.FrameCount;
            double idleLevel = core.LastRenderedLevel;
            double idleFps = (f1 - f0) / 0.6;
            Console.WriteLine($"ANIM idle frames={f1 - f0} fps={idleFps:0.0} avgMs={core.AverageFrameMs:0.00} maxMs={core.MaxFrameMs:0.00} level={idleLevel:0.000}");

            // Audio-to-animation response and shared state across two instances
            state.SetState(IntelligenceVisualState.Speaking, "Speaking");
            var sw = Stopwatch.StartNew();
            state.SetAudio(new AudioFrame(0.2, 0.5, 0.3, 0.4, 0.2, 0.8, true));
            double syncMs = -1;
            while (sw.ElapsedMilliseconds < 500)
            {
                Pump(10);
                if (core.LastRenderedLevel > 0.2 && core2.LastRenderedLevel > 0.2) { syncMs = sw.ElapsedMilliseconds; break; }
            }
            double speakLevel = core.LastRenderedLevel;
            double speakLevel2 = core2.LastRenderedLevel;
            Console.WriteLine($"ANIM speaking syncMs={syncMs} level={speakLevel:0.000} level2={speakLevel2:0.000} audio={core.LastAudioLevel:0.000}");

            // Silence during speaking must decay
            state.SetAudio(new AudioFrame(0, 0, 0, 0, 0, 0, false));
            Pump(700);
            double quietLevel = core.LastRenderedLevel;
            Console.WriteLine($"ANIM speaking-silence level={quietLevel:0.000}");

            // Interruption must stop immediately
            state.SetAudio(new AudioFrame(0.2, 0.5, 0.3, 0.4, 0.2, 0.8, true));
            Pump(250);
            double beforeStop = core.LastRenderedLevel;
            state.SetState(IntelligenceVisualState.Interrupted, "Stopped");
            state.ResetAudio();
            Pump(180);
            double afterStop = core.LastRenderedLevel;
            Console.WriteLine($"ANIM interrupted before={beforeStop:0.000} after={afterStop:0.000}");

            // Success pulse returns to idle
            state.SetState(IntelligenceVisualState.Idle, "Ready");
            state.PulseSuccess("Done");
            Pump(80);
            var successState = state.State;
            Pump(1100);
            var afterSuccess = state.State;
            Console.WriteLine($"ANIM success during={successState} after={afterSuccess}");

            // Disabled and reduced motion keep rendering
            state.Configure(false, 1.0, false);
            Pump(100);
            var disabledState = state.State;
            long fd0 = core.FrameCount; Pump(300); long fd1 = core.FrameCount;
            state.Configure(true, 1.0, true);
            Pump(100);
            long fr0 = core.FrameCount; Pump(300); long fr1 = core.FrameCount;
            bool reduced = state.ReducedMotion;
            state.Configure(true, 1.0, false);
            Pump(100);
            Console.WriteLine($"ANIM disabled={disabledState} frames={fd1 - fd0} reduced={reduced} frames={fr1 - fr0}");

            // Focus must not move layout
            double w0 = core.ActualWidth, h0 = core.ActualHeight;
            core.Focus();
            Pump(150);
            bool layoutStable = Math.Abs(core.ActualWidth - w0) < 0.1 && Math.Abs(core.ActualHeight - h0) < 0.1;
            Console.WriteLine($"ANIM focus layoutStable={layoutStable} size={core.ActualWidth:0}x{core.ActualHeight:0}");

            double avg = core.AverageFrameMs, max = core.MaxFrameMs;
            Console.WriteLine($"ANIM final frames={core.FrameCount} avgMs={avg:0.00} maxMs={max:0.00} fps={1000.0 / Math.Max(0.01, avg):0.0}");

            bool ok = f1 - f0 > 15 && idleLevel < 0.05 && syncMs >= 0 && syncMs < 150 && speakLevel > 0.2 && speakLevel2 > 0.2
                && quietLevel < 0.15 && beforeStop > 0.2 && afterStop < 0.05
                && successState == IntelligenceVisualState.Success && afterSuccess == IntelligenceVisualState.Idle
                && disabledState == IntelligenceVisualState.Disabled && fd1 - fd0 > 5 && reduced && fr1 - fr0 > 5 && layoutStable;
            Console.WriteLine("ANIM " + (ok ? "PASS" : "FAIL"));
            win.Close();
        });
        thread.SetApartmentState(ApartmentState.STA);
        thread.Start();
        thread.Join();
    }
}
