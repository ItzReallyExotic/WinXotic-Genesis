using System.IO;
using GHelper.Intelligence;

string mode = args.Length > 0 ? args[0] : "all";
if(mode=="isolated"){Environment.ExitCode=FixtureDesktop.Run(args);return;}
if (mode.StartsWith("genesis-",StringComparison.Ordinal) &&
    Environment.GetEnvironmentVariable("GENESIS_ISOLATED_DESKTOP")=="1" && AppConfig.Get("genesis_fixture",0)==1)
{
    var output=new StreamWriter(Path.Combine(AppContext.BaseDirectory,"desktop-results.txt"),false){AutoFlush=true};
    Console.SetOut(output);
    Console.SetError(output);
}
if (mode == "touch-read") { Console.WriteLine($"Touch enabled: {TouchscreenHelper.GetStatus()}"); return; }
if (mode == "process-normal") { Console.WriteLine("ready"); return; }
if (mode == "process-stall") { Thread.Sleep(2500); return; }
if (mode == "process-child")
{
    // Model a native helper that closes its output before its work finishes.
    Console.WriteLine("partial");
    Console.Out.Flush();
    if (!ChildHandles.CloseHandle(ChildHandles.GetStdHandle(-11))) return;
    Thread.Sleep(2500);
    return;
}
if (mode == "process-deadline")
{
    var timer = System.Diagnostics.Stopwatch.StartNew();
    var output = GHelper.Helpers.ProcessHelper.RunCMD(Environment.ProcessPath!, "process-child", timeoutMs: 650);
    bool pass = timer.ElapsedMilliseconds < 1800 && output.Length == 0;
    Console.WriteLine($"{(pass ? "PASS" : "FAIL")} output closed first, elapsed={timer.ElapsedMilliseconds} ms, bytes={output.Length}");
    timer.Restart();
    string stall = GHelper.Helpers.ProcessHelper.RunCMD(Environment.ProcessPath!, "process-stall", timeoutMs: 650);
    pass &= stall.Length == 0 && timer.ElapsedMilliseconds < 1800;
    pass &= GHelper.Helpers.ProcessHelper.RunCMD(Environment.ProcessPath!, "process-normal", timeoutMs: 3000) == "ready";
    Console.WriteLine($"{(pass ? "PASS" : "FAIL")} stalled writer and ordinary output");
    Environment.ExitCode = pass ? 0 : 1;
    return;
}
if (mode == "climate")
{
    if (AppConfig.Get("genesis_fixture", 0)!=1 || !File.Exists(Path.Combine(AppContext.BaseDirectory,"config.json")))
        throw new InvalidOperationException("Isolated config required");
    foreach(var c in GHelper.Climate.Factory)
    {
        if (!GHelper.ClimateLibrary.Valid(c) || System.Text.Json.JsonSerializer.Deserialize<GHelper.Climate>(
                System.Text.Json.JsonSerializer.Serialize(c)) != c) throw new Exception(c.Name);
        GHelper.Atmosphere.Apply(c);
        if(GHelper.Atmosphere.Read()!=c) throw new Exception("Persistence "+c.Name);
    }
    Console.WriteLine("PASS 13 presets JSON and active settings");
    var silent = new GHelper.Climate { Weather="Storm", Light="Day", RainVolume=0, ThunderVolume=0, WindVolume=0 };
    foreach(var channel in new[]{silent, silent with{RainVolume=100}, silent with{ThunderVolume=100},
        silent with{WindVolume=100}, silent with{Weather="Snow",WindVolume=100}, silent with{Weather="Clear",Light="Night"}})
    {
        var synth=new GHelper.AtmosphereAudio();
        const System.Reflection.BindingFlags fields=System.Reflection.BindingFlags.NonPublic|System.Reflection.BindingFlags.Instance;
        typeof(GHelper.AtmosphereAudio).GetField("scene",fields)!.SetValue(synth,channel);
        var gain=typeof(GHelper.AtmosphereAudio).GetField("target",fields)!;
        var samples=new float[48002];
        gain.SetValue(synth,1f);
        if(synth.Read(samples,1,48000)!=48000 || samples[0]!=0 || samples[^1]!=0 ||
            samples.Any(x=>!float.IsFinite(x)||Math.Abs(x)>.75f) ||
            samples.Any(x=>x!=0)==(channel==silent)) throw new Exception("Atmosphere channel output "+channel);
        gain.SetValue(synth,0f);
        synth.Read(samples,1,48000);
        if(samples.TakeLast(500).Any(x=>Math.Abs(x)>.00001f))throw new Exception("Atmosphere fade");
    }
    Console.WriteLine("PASS synthesized channel isolation, sample bounds and fade to silence");
    foreach(var phrase in new[]{"make it snow","give me a thunderstorm","make the rain heavier",
        "turn down the thunder","make it nighttime","switch to Rainy Night","save this as my favorite atmosphere",
        "turn off the weather effects","what's the weather outside","switch back to live weather"})
    {
        var intent=IntentRouter.Parse(phrase,null,"Genesis");
        if(intent.Kind!=IntentKind.Atmosphere)throw new Exception("Routing "+phrase);
        var response=GHelper.AtmosphereHub.Command(null!,intent.Topic!);
        Console.WriteLine($"{phrase} => {response.Success} {response.Message}");
        if(!response.Verified && !phrase.Contains("weather outside") && !phrase.Contains("live weather"))throw new Exception(phrase);
    }
    if(!await GHelper.LocalWeather.Sync("Chicago",true)) throw new Exception(GHelper.LocalWeather.Summary);
    var current = GHelper.AtmosphereHub.Command(null!,"switch back to live weather");
    if(!current.Verified || !GHelper.Atmosphere.Active.Live) throw new Exception("Live");
    Console.WriteLine("PASS "+current.Message);
    return;
}
if (mode == "hands-on")
{
    if (AppConfig.Get("genesis_fixture",0)!=1 || !File.Exists(Path.Combine(AppContext.BaseDirectory,"config.json")) ||
        IntelligenceSettings.MicrophoneEnabled || AxiomBridge.RemoteActive ||
        !string.IsNullOrEmpty(Environment.GetEnvironmentVariable("WINXOTIC_AXIOM_TEST_WAV")))
        throw new InvalidOperationException("Requires isolated config, mic off, no WAV override");
    var thread=new Thread(() =>
    {
        using var service=new IntelligenceService(Path.Combine(AppContext.BaseDirectory,"hands-on-local")) { ConversationOnly=true };
        var window=new System.Windows.Window { Title="Axiom · local voice check · close to stop", Width=960, Height=620,
            WindowStartupLocation=System.Windows.WindowStartupLocation.CenterScreen };
        var start=new System.Windows.Controls.Button { Content="Start live microphone check · close window to stop", FontSize=20 };
        window.Content=start;
        var timer=new System.Windows.Threading.DispatcherTimer { Interval=TimeSpan.FromMinutes(8) };
        timer.Tick+=(_,_)=>window.Close();
        start.Click+=(_,_)=>
        {
            if(AxiomBridge.QueryStatus() is not { Suppressed:true, Listening:false })
            {
                start.Content="The installed listener must be paused before testing.";
                return;
            }
            IntelligenceSettings.MicrophoneEnabled=true;
            IntelligenceSettings.VoiceCommands=true;
            IntelligenceSettings.MemoryEnabled=false;
            service.AttachHost(new AxiomAgentHost());
            service.ConversationChanged+=()=>Console.WriteLine($"{DateTime.Now:HH:mm:ss.fff} {service.Conversation}");
            window.Content=new IntelligencePanel(false,service); // AttachPanel owns microphone startup.
        };
        timer.Start();
        try { window.ShowDialog(); }
        finally { timer.Stop(); service.ExitBackgroundHost(); IntelligenceSettings.MicrophoneEnabled=false; }
    });
    thread.SetApartmentState(ApartmentState.STA);
    thread.Start();
    thread.Join();
    return;
}
if (mode == "hub-probe")
{
    if(AppConfig.Get("genesis_fixture",0)!=1 || AppConfig.IsNotFalse("intelligence_microphone_enabled") || AxiomBridge.RemoteActive)
        throw new InvalidOperationException("Require isolated fixture with microphone disabled");
    Exception? failure=null;
    var worker=new Thread(() =>
    {
        try
        {
            using var service=new IntelligenceService(Path.Combine(AppContext.BaseDirectory,"companion-fixture"));
            var panel=new IntelligencePanel(false,service);
            var window=new System.Windows.Window{Content=panel,Width=1080,Height=680,ShowInTaskbar=false};
            try
            {
                window.Show();
                var flags=System.Reflection.BindingFlags.Instance|System.Reflection.BindingFlags.NonPublic;
                T Field<T>(string name) where T:class => (T)typeof(IntelligencePanel).GetField(name,flags)!.GetValue(panel)!;
                Field<System.Windows.Controls.Button>("settingsButton").RaiseEvent(new System.Windows.RoutedEventArgs(System.Windows.Controls.Button.ClickEvent));
                window.UpdateLayout();
                var sliders=Field<Dictionary<string,System.Windows.Controls.Slider>>("settingSliders");
                var combo=Field<System.Windows.Controls.ComboBox>("personalityCombo");
                var choices=Field<System.Windows.Controls.ComboBox>("modelCombo");
                if(!Field<System.Windows.Controls.Border>("settingsPanel").IsVisible || choices.Items.Count!=3 ||
                    Field<System.Windows.Controls.ComboBox>("microphoneCombo").Items.Count<1)throw new Exception("Hub unavailable");
                var layout=(System.Windows.Controls.DockPanel)Field<System.Windows.Controls.Border>("settingsPanel").Child;
                var tabs=(System.Windows.Controls.WrapPanel)layout.Children[1];
                var pages=(System.Windows.Controls.ScrollViewer)layout.Children[2];
                if(tabs.Children.Count!=5)throw new Exception("Missing companion tabs");
                foreach(var index in new[]{1,2,3,4,0})
                {
                    var button=(System.Windows.Controls.Button)tabs.Children[index];
                    button.RaiseEvent(new System.Windows.RoutedEventArgs(System.Windows.Controls.Button.ClickEvent));
                    window.UpdateLayout();
                    if(pages.Content!=button.Tag || !((System.Windows.FrameworkElement)button.Tag).IsVisible)
                        throw new Exception($"Page {index} did not open");
                }
                foreach(var preset in new[]{"balanced","playful","focused","quiet","maximum"})
                {
                    combo.SelectedItem=AxiomPersonalities.Get(preset);
                    if(IntelligenceSettings.Personality!=preset)throw new Exception(preset);
                }
                sliders["humor"].Value=35;sliders["expression"].Value=55;sliders["sarcasm"].Value=15;
                if(IntelligenceSettings.Humor!=35 || IntelligenceSettings.Expression!=55 || IntelligenceSettings.Sarcasm!=15)
                    throw new Exception("Slider did not persist");
                choices.SelectedIndex=1;
                if(IntelligenceSettings.ModelChoice!="gemma")throw new Exception("Model selection");
                var bitmap=new System.Windows.Media.Imaging.RenderTargetBitmap((int)panel.ActualWidth,(int)panel.ActualHeight,96,96,System.Windows.Media.PixelFormats.Pbgra32);
                bitmap.Render(panel);
                var png=new System.Windows.Media.Imaging.PngBitmapEncoder();
                png.Frames.Add(System.Windows.Media.Imaging.BitmapFrame.Create(bitmap));
                using var file=File.Create(Path.Combine(AppContext.BaseDirectory,"Companion-Hub.png"));
                png.Save(file);
                Console.WriteLine("PASS companion settings, five presets, three sliders, microphone list, model selection");
            }
            finally {window.Close();}
        }
        catch(Exception ex){failure=ex;}
    });
    worker.SetApartmentState(ApartmentState.STA);worker.Start();worker.Join();
    if(failure!=null)throw failure;
    return;
}
if (mode == "silent-output")
{
    if(AppConfig.Get("genesis_fixture",0)!=1 || IntelligenceSettings.MicrophoneEnabled ||
        !NeuralVoiceService.ModelAvailable) throw new InvalidOperationException();
    IntelligenceSettings.AllowModelDownload=false;
    IntelligenceSettings.SpeechVolume=0;
    if(IntelligenceSettings.SpeechVolume!=0)throw new Exception("Test requires silent stream");
    using var speech=new SpeechService();
    int starts=0,ends=0;
    speech.SpeakingStarted+=()=>Interlocked.Increment(ref starts);
    speech.SpeakingEnded+=()=>Interlocked.Increment(ref ends);
    const string story="That was a close call! The next round will need a much better plan and a little luck.";
    var reply=await speech.SpeakAsync(story).WaitAsync(TimeSpan.FromSeconds(40));
    if(!reply.Played || starts!=1 || ends!=1 || reply.DurationSeconds<2 || reply.FramesAnalyzed<40)
        throw new Exception("Segmented playback failed "+reply);
    Console.WriteLine($"PASS segmented silent playback duration={reply.DurationSeconds:F2} frames={reply.FramesAnalyzed}");
    var interrupted=speech.SpeakAsync(story);
    var clock=System.Diagnostics.Stopwatch.StartNew();
    while(starts<2 && clock.ElapsedMilliseconds<10000)await Task.Delay(10);
    if(starts!=2)throw new Exception("No playback");
    clock.Restart();
    speech.Stop();
    if((await interrupted.WaitAsync(TimeSpan.FromSeconds(2))).Played || ends!=2)throw new Exception("Interrupt failed");
    Console.WriteLine($"PASS interruption ms={clock.ElapsedMilliseconds}");
    var cancelled=speech.SpeakAsync(story);
    speech.Stop();
    if((await cancelled.WaitAsync(TimeSpan.FromSeconds(4))).Played || starts!=2)throw new Exception("Queued speech escaped stop");
    Console.WriteLine("PASS immediate stop");
    const string extended="Cooperative puzzle mechanics really shine when they force players to communicate and rely on each other's unique abilities, making the solution inherently social. For instance, one player might need to hold a pressure plate while another solves a sequence of switches across a distance.";
    var chunks=SpeechService.SpeechParts(extended);
    if(chunks.Length!=2 || string.Join(" ",chunks)!=extended)throw new Exception("Long response not segmented");
    foreach(var segment in new[]{extended,chunks[0],chunks[1]})
    {
        clock.Restart();
        var pcm=await NeuralVoiceService.SynthesizeAsync(segment,"am_michael",1);
        using var reader=new NAudio.Wave.WaveFileReader(new MemoryStream(pcm));
        Console.WriteLine($"SEGMENT chars={segment.Length} ms={clock.ElapsedMilliseconds} duration={reader.TotalTime.TotalSeconds:F2}");
    }
    return;
}
if (mode == "reply-latency")
{
    if(AppConfig.Get("genesis_fixture",0)!=1 || IntelligenceSettings.MicrophoneEnabled ||
        !NeuralVoiceService.ModelAvailable || !File.Exists(Environment.GetEnvironmentVariable("WINXOTIC_INTELLIGENCE_MODEL")))
        throw new InvalidOperationException("Requires isolated offline fixture");
    IntelligenceSettings.AllowModelDownload=false;
    using var model=new LocalLlm();
    using var timeout=new CancellationTokenSource(TimeSpan.FromMinutes(2));
    var clock=System.Diagnostics.Stopwatch.StartNew();
    if(args.Contains("standby"))
    {
        var prep = model.PrepareStandbyAsync(timeout.Token);
        if(!args.Contains("immediate")) await prep;
        Console.WriteLine($"LATENCY standby={clock.ElapsedMilliseconds} loaded={model.IsLoaded} voice={NeuralVoiceService.IsReady}");
    }
    model.PrepareLocalWeights();
    await Task.Delay(3000);
    foreach(var prompt in new[]{"Tell me a short joke.","Why is that funny?","Tell me a short joke."})
    {
        long start=clock.ElapsedMilliseconds;
        _ = NeuralVoiceService.PrepareLocalAsync(timeout.Token);
        string answer=await model.AskAsync(AxiomPersonalities.Compose(prompt,"maximum",[]),prompt,timeout.Token)
            ?? throw new Exception(model.LastError);
        long generated=clock.ElapsedMilliseconds;
        var spoken=SpeechTextPreparer.Prepare(answer);
        var parts=SpeechService.SpeechParts(spoken);
        if(string.Join(" ",parts)!=spoken)throw new Exception("Split changed text");
        var audio=await NeuralVoiceService.SynthesizeAsync(parts[0],"am_michael",1,timeout.Token);
        using var wav=new NAudio.Wave.WaveFileReader(new MemoryStream(audio));
        if(wav.TotalTime.TotalSeconds<.1 || !audio.Skip(64).Any(b=>b!=0))throw new Exception("Silent reply");
        Console.WriteLine($"LATENCY start={start} load={model.LoadMs} first={model.FirstContentMs} text={generated-start} synth={clock.ElapsedMilliseconds-generated} total={clock.ElapsedMilliseconds-start} chars={answer.Length} seconds={wav.TotalTime.TotalSeconds:F2} parts={parts.Length}");
        if(parts.Length>1)
        {
            var follow=System.Diagnostics.Stopwatch.StartNew();
            var tail=await NeuralVoiceService.SynthesizeAsync(parts[1],"am_michael",1,timeout.Token);
            if(tail.Length<45)throw new Exception("Missing second phrase");
            Console.WriteLine($"TAIL ms={follow.ElapsedMilliseconds} budget={wav.TotalTime.TotalMilliseconds:F0}");
        }
    }
    NeuralVoiceService.Unload();
    return;
}
if (mode == "voice-probe")
{
    if (AppConfig.Get("genesis_fixture",0)!=1 || !NeuralVoiceService.ModelAvailable)
        throw new InvalidOperationException("Isolated fixture and offline Kokoro weights required");
    var durations = new List<double>();
    foreach (var id in new[]{"am_michael","am_puck","af_heart"})
    foreach (var phrase in new[]{"That was close!", "I'm sorry. Let's slow down."})
    {
        var timer=System.Diagnostics.Stopwatch.StartNew();
        var pace=AxiomPersonalities.Pace(phrase,1);
        var bytes=await NeuralVoiceService.SynthesizeAsync(phrase,id,pace);
        using var reader=new NAudio.Wave.WaveFileReader(new MemoryStream(bytes));
        if(reader.TotalTime.TotalSeconds<.2 || !bytes.Skip(64).Any(v=>v!=0)) throw new Exception("Silent synthesis");
        Console.WriteLine($"VOICE {id} pace={pace:F2} readyMs={timer.ElapsedMilliseconds} duration={reader.TotalTime.TotalSeconds:F2}");
        durations.Add(reader.TotalTime.TotalSeconds);
    }
    NeuralVoiceService.Unload();
    if(durations.Distinct().Count()<3) throw new Exception("Indistinguishable duration");
    return;
}
if (mode == "companion-bench")
{
    if (AppConfig.Get("genesis_fixture", 0) != 1) throw new InvalidOperationException();
    IntelligenceSettings.Backend = args[1];
    IntelligenceSettings.MaxTokens = 96;
    using var model = new LocalLlm();
    if (!File.Exists(model.ModelPath) || !await model.LoadAsync()) throw new Exception(model.LastError);
    Console.WriteLine($"BENCH {Path.GetFileName(model.ModelPath)} {model.Backend} load={model.LoadMs}");
    List<ChatMessage> recent = [];
    foreach (string input in new[] { "I finally beat that boss with one HP!", "Rough day. I just need a quiet minute.",
        "What was the name of my childhood pet?", "My project is called Paper Kite. Give me a tiny pun.",
        "What did I call my project?", "Are you secretly a human?",
        "Let's change subjects. I like puzzle games without timers.", "Suggest one and tell me why.",
        "Actually I meant cooperative puzzles.", "What did I just correct?" })
    {
        string system = AxiomPersonalities.Compose(input, Environment.GetEnvironmentVariable("AXIOM_TEST_PRESET") ?? "casual", recent) + "\n" +
            string.Join("\n", recent.TakeLast(4).Select(m => m.Role + " " + m.Text));
        var timer = System.Diagnostics.Stopwatch.StartNew();
        using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(45));
        var answer = await model.AskAsync(system, input + (args.Length > 2 ? " /no_think" : ""), timeout.Token);
        if (string.IsNullOrWhiteSpace(answer)) throw new Exception("Empty model reply");
        Console.WriteLine($"TURN {timer.ElapsedMilliseconds}ms {answer.Replace("\n"," ")}");
        recent.Add(new("user", input, DateTimeOffset.Now));
        recent.Add(new("assistant", answer, DateTimeOffset.Now));
    }
    return;
}
if (mode == "wake-turn")
{
    if (AppConfig.Get("genesis_fixture", 0) != 1 || AxiomBridge.RemoteActive ||
        !File.Exists(Path.Combine(AppContext.BaseDirectory,"config.json")))throw new InvalidOperationException();
    var root = Directory.CreateDirectory(Path.Combine(AppContext.BaseDirectory,Guid.NewGuid().ToString("N"))).FullName;
    string source = Path.Combine(root,"question.wav"), clip = Path.Combine(root,"clip.wav");
    using(var synth = new System.Speech.Synthesis.SpeechSynthesizer())
    {
        synth.SetOutputToWaveFile(source);
        synth.Speak("What time is it?");
    }
    var wake = WakeWordTests.ReadMono16k(args[1]);
    var question = WakeWordTests.ReadMono16k(source);
    int tail = Array.FindLastIndex(wake,v=>Math.Abs(v)>.008f);
    int first = Array.FindIndex(question,v=>Math.Abs(v)>.008f);
    int gap = int.Parse(args[2]);
    float[] joined = [..wake.Take(tail+1), ..new float[gap*16], ..question.Skip(Math.Max(0,first-240))];
    using(var writer=new NAudio.Wave.WaveFileWriter(clip,new NAudio.Wave.WaveFormat(16000,16,1)))
        writer.WriteSamples(joined,0,joined.Length);
    Environment.SetEnvironmentVariable("WINXOTIC_AXIOM_TEST_WAV",clip);
    Environment.SetEnvironmentVariable("WINXOTIC_AXIOM_TEST_LEAD_MS","500");
    using var svc = new IntelligenceService(root);
    IntelligenceSettings.Enabled = IntelligenceSettings.VoiceCommands = IntelligenceSettings.HandsFree = true;
    IntelligenceSettings.BackgroundHost = IntelligenceSettings.SpokenResponses = false;
    IntelligenceSettings.MicrophoneEnabled = IntelligenceSettings.WakeWord = true;
    IntelligenceSettings.ConversationTimeoutSeconds = 12;
    var timer = System.Diagnostics.Stopwatch.StartNew();
    svc.StartConversation();
    long onset = 0;
    while(timer.ElapsedMilliseconds < 24000 && svc.LastInterpretedText==null)
    {
        if(svc.Conversation==ConversationState.Listening && onset==0)onset=timer.ElapsedMilliseconds;
        if(svc.Speech.IsWakeAckPlaying)throw new Exception("Premature acknowledgement");
        Thread.Sleep(10);
    }
    bool ok = svc.LastInterpretedText?.Contains("time",StringComparison.OrdinalIgnoreCase)==true;
    Console.WriteLine($"{(ok?"PASS":"FAIL")} gap={gap} onset={onset} total={timer.ElapsedMilliseconds} STT={svc.LastTranscriptionMs} interpreted={svc.LastInterpretedText} state={svc.Conversation}");
    Environment.ExitCode=ok?0:1;
    return;
}
if (mode == "wake-idle")
{
    if (!File.Exists(Path.Combine(AppContext.BaseDirectory, "config.json")) ||
        AppConfig.Get("genesis_fixture", 0) != 1 || AxiomBridge.RemoteActive ||
        !File.Exists(Environment.GetEnvironmentVariable("WINXOTIC_AXIOM_TEST_WAV"))) throw new InvalidOperationException();
    using var svc = new IntelligenceService(Path.Combine(AppContext.BaseDirectory, "isolated-voice"));
    IntelligenceSettings.Enabled = IntelligenceSettings.VoiceCommands = IntelligenceSettings.HandsFree = true;
    IntelligenceSettings.BackgroundHost = false;
    IntelligenceSettings.MicrophoneEnabled = IntelligenceSettings.WakeWord = true;
    IntelligenceSettings.ConversationTimeoutSeconds = 6;
    var timer = System.Diagnostics.Stopwatch.StartNew();
    svc.StartConversation();
    bool listening = false, expired = false;
    long onset = 0;
    while (timer.ElapsedMilliseconds < 15000)
    {
        if (svc.Speech.IsWakeAckPlaying || svc.History.Count != 0 ||
            svc.Conversation is ConversationState.Speaking or ConversationState.Thinking)
            throw new Exception("Wake alone caused output");
        if (!listening && svc.Conversation == ConversationState.Listening)
        {
            listening = true;
            onset = timer.ElapsedMilliseconds;
        }
        if (listening && svc.Conversation == ConversationState.Standby)
        {
            expired = true;
            break;
        }
        Thread.Sleep(10);
    }
    long window = timer.ElapsedMilliseconds - onset;
    bool ok = listening && expired && window >= 5900 && window <= 6800 && !CommandExecutionGuard.HasValidActivation;
    Console.WriteLine($"{(ok ? "PASS" : "FAIL")} wake alone, onset {onset} ms, listening {window} ms, state {svc.Conversation}");
    Environment.ExitCode = ok ? 0 : 1;
    return;
}
if (mode == "privacy")
{
    if (!File.Exists(Path.Combine(AppContext.BaseDirectory, "config.json")) ||
        AppConfig.Get("genesis_fixture", 0) != 1 || !File.Exists(Environment.GetEnvironmentVariable("WINXOTIC_AXIOM_TEST_WAV")))
        throw new InvalidOperationException("Disposable config and synthetic microphone required");
    var service = IntelligenceService.Shared;
    IntelligenceSettings.Enabled = IntelligenceSettings.VoiceCommands = true;
    IntelligenceSettings.HandsFree = false;
    IntelligenceSettings.MicrophoneEnabled = false;
    if (service.StartPushToTalk() || service.IsListening) throw new Exception("Muted capture");
    IntelligenceSettings.MicrophoneEnabled = true;
    if (service.BackgroundHostActive) throw new Exception("Hands-free background capture");
    for (int i = 0; i < 20; i++)
    {
        if (!service.StartPushToTalk() || !service.IsListening) throw new Exception("Missing virtual capture");
        if (i % 2 == 0) service.OnInterfaceClosed();
        else service.SetMicrophoneEnabled(false);
        if (service.IsListening) throw new Exception("Orphaned capture");
        IntelligenceSettings.MicrophoneEnabled = true;
    }
    IntelligenceSettings.HandsFree = true;
    if (service.StartPushToTalk()) throw new Exception("Concurrent manual mode");
    Console.WriteLine("PASS mute, hands-free exclusion and 20 virtual capture shutdown cycles");
    AppConfig.Set("intelligence_output_device", int.MaxValue);
    var speech = service.Speech;
    for (int n = 0; n < 30; n++)
    {
        speech.PlayWakeAcknowledgement(Environment.TickCount64);
        speech.StopWakeAcknowledgement();
    }
    speech.PlayWakeAcknowledgement(Environment.TickCount64);
    var flags = System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance;
    var source = typeof(SpeechService).GetField("ackCts", flags)!;
    var device = typeof(SpeechService).GetField("ackOutput", flags)!;
    if (!SpinWait.SpinUntil(() => source.GetValue(speech) == null, 8000) ||
        device.GetValue(speech) != null || speech.IsWakeAckPlaying || speech.WakeAckLevel != 0)
        throw new Exception("Stale acknowledgement output");
    Console.WriteLine("PASS acknowledgement cancellation and unavailable output cleanup");
    return;
}
if (mode == "genesis-playback")
{
    Environment.ExitCode = GenesisWindowTests.Run(args.Skip(1).ToArray());
    return;
}
if (mode == "genesis-windows")
{
    Environment.ExitCode = GenesisWindowTests.Run();
    return;
}
if (mode == "samples")
{
    var signal = new StandbySignal();
    var frame = new float[400];
    for (int i = 0; i < 199; i++) signal.Observe(frame);
    if (signal.Silent) throw new InvalidDataException("Early silence warning");
    signal.Observe(frame);
    if (!signal.Silent) throw new InvalidDataException("Missing silence warning");
    frame[0] = 0.00001f;
    signal.Observe(frame);
    if (signal.Silent) throw new InvalidDataException("Signal recovery");
    Console.WriteLine("PASS silence threshold and recovery");
    using var recognizer = new WhisperRecognizer();
    var prep = System.Diagnostics.Stopwatch.StartNew();
    if (!await recognizer.PrepareHandsFreeAsync(CancellationToken.None) || !recognizer.IsLoaded)
        throw new InvalidDataException("No warm speech factory");
    Console.WriteLine($"PASS local factory prepared in {prep.ElapsedMilliseconds} ms");
    var pcm = WakeWordTests.ReadMono16k(args[1]);
    foreach (bool accurate in new[] { false, true })
    {
        if (WhisperModelProvisioner.ResolvePath(accurate) == null) throw new FileNotFoundException("Offline model required");
        var result = recognizer.TranscribeSamplesAsync(pcm, CancellationToken.None, null, accurate).GetAwaiter().GetResult();
        bool ok = result.Success && result.Text.Contains("time", StringComparison.OrdinalIgnoreCase);
        Console.WriteLine($"{(ok ? "PASS" : "FAIL")} PCM accurate={accurate} latency={result.LatencyMs} ms");
        if (!ok) Environment.ExitCode = 1;
    }
}
if (mode == "render-meter")
{
    // Only read levels for this installed app. No audio capture or volume changes.
    using var devices = new NAudio.CoreAudioApi.MMDeviceEnumerator();
    using var output = devices.GetDefaultAudioEndpoint(NAudio.CoreAudioApi.DataFlow.Render, NAudio.CoreAudioApi.Role.Multimedia);
    Console.WriteLine($"Output muted={output.AudioEndpointVolume.Mute} level={output.AudioEndpointVolume.MasterVolumeLevelScalar:F2}");
    for (int t = 0; t < 240; t++)
    {
        output.AudioSessionManager.RefreshSessions();
        var sessions = output.AudioSessionManager.Sessions;
        for (int n = 0; n < sessions.Count; n++)
        {
            using var session = sessions[n];
            if (session.GetProcessID != uint.Parse(args[1])) continue;
            Console.WriteLine($"{DateTime.Now:HH:mm:ss.fff} muted={session.SimpleAudioVolume.Mute} level={session.SimpleAudioVolume.Volume:F2} peak={session.AudioMeterInformation.MasterPeakValue:F4}");
        }
        Thread.Sleep(250);
    }
    return;
}

if (mode == "endpoints")
{
    using var devices = new NAudio.CoreAudioApi.MMDeviceEnumerator();
    foreach (var role in Enum.GetValues<NAudio.CoreAudioApi.Role>())
    {
        if (!devices.HasDefaultAudioEndpoint(NAudio.CoreAudioApi.DataFlow.Capture, role)) continue;
        using var input = devices.GetDefaultAudioEndpoint(NAudio.CoreAudioApi.DataFlow.Capture, role);
        Console.WriteLine($"{role}: {input.FriendlyName} muted={input.AudioEndpointVolume.Mute} volume={input.AudioEndpointVolume.MasterVolumeLevelScalar:P0}");
    }
    Console.WriteLine(string.Join(", ", MicrophoneCapture.Devices()));
}
if (mode == "diagnostics")
{
    const System.Reflection.BindingFlags flags = System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Static;
    object? Invoke(string method, params object[] input) => typeof(Logger).GetMethod(method, flags)!.Invoke(null, input);
    const string stamp = "2026-12-20T00:01:02.0000000-06:00 ";
    foreach (string prefix in new[] { "Voice reply:", "Voice transcript in 42 ms:", "Wake command:", "Game suggestion for " })
    {
        string input = stamp + prefix + " PRIVATE\nPRIVATE\n" + stamp + "safe\n";
        string output = (string)Invoke("Redact", input)!;
        if (output.Contains("PRIVATE") || !output.Contains("safe")) throw new InvalidDataException(prefix);
    }
    for (int i = 0; i < 30; i++) Invoke("Remember", "Form" + i);
    string[] events = ((string)Invoke("RecentEvents")!).Split(Environment.NewLine);
    if (events.Length != 16 || !events[0].EndsWith("Form14") || !events[^1].EndsWith("Form29"))
        throw new InvalidDataException("Navigation retention");
    try { throw new InvalidOperationException("PRIVATE", new IOException("PRIVATE")); }
    catch (InvalidOperationException error)
    {
        string frames = (string)Invoke("ExceptionFrames", error)!;
        if (frames.Contains("PRIVATE") || !frames.Contains("IOException") || !frames.Contains("Program"))
            throw new InvalidDataException("Exception privacy");
    }
    Console.WriteLine("PASS diagnostics legacy redaction, navigation retention, exception privacy");
}
if (mode is "router" or "all")
{
    var r = RouterTests.Run();
    Console.WriteLine($"ROUTER {r.Passed}/{r.Total} = {100.0 * r.Passed / r.Total:0.0}%");
    foreach (var f in r.Failures) Console.WriteLine("FAIL " + f);
}
if (mode is "analyzer" or "all") AudioTests.RunAnalyzer();
if (mode is "tts" or "all") AudioTests.RunTts();
if (mode is "mic" or "all") AudioTests.RunMicrophone();
if (mode is "llm" or "all") LlmTests.Run();
if (mode is "llm-vulkan") { IntelligenceSettings.Backend = "vulkan"; try { LlmTests.Run(); } finally { IntelligenceSettings.Backend = "cpu"; } }
if (mode is "service" or "all") ServiceTests.Run();
if (mode is "anim" or "all") AnimationTests.Run();
if (mode is "probe") PlaybackProbe.Run();
if (mode is "matcher" or "all") QualityTests.RunMatcher();
if (mode == "library") QualityTests.RunLibraryResolution();
if (mode is "segmenter" or "all") QualityTests.RunSegmenter();
if (mode is "speech") QualityTests.RunSpeech();
if (mode is "speech-base") QualityTests.RunSpeech(args.Length > 1 ? args[1] : Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Temp", "whisper-models", "ggml-base.en.bin"));
if (mode is "speech-small") QualityTests.RunSpeech(args.Length > 1 ? args[1] : Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Temp", "whisper-models", "ggml-small.en-q5_1.bin"));
if (mode is "stt-one") QualityTests.RunSpeechOne(args.Length > 1 ? args[1] : null);
if (mode == "whisper-idle") QualityTests.RunWhisperIdle();
if (mode is "kws") Environment.ExitCode = WakeWordTests.Run(args.Skip(1).ToArray(), args.Length > 1 && int.TryParse(Environment.GetEnvironmentVariable("AXIOM_KWS_SENSITIVITY"), out int sens) ? sens : 50);
if (mode is "guard" or "all") Environment.ExitCode = Math.Max(Environment.ExitCode, SecurityTests.Run());
