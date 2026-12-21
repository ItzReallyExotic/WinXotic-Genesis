using System.Diagnostics;
using System.IO;
using GHelper.Library;
using Forms = System.Windows.Forms;

internal static class GenesisWindowTests
{
    public static int Run(string[]? media = null)
    {
        string config = Path.Combine(AppContext.BaseDirectory, "config.json");
        if (!File.Exists(config) || AppConfig.Get("genesis_fixture", 0) != 1 ||
            AppConfig.IsNotFalse("intelligence_microphone_enabled"))
            throw new InvalidOperationException("Requires a separate fixture output directory and disabled microphone.");
        int result = 1;
        var thread = new Thread(() =>
        {
            try
            {
                Forms.Application.SetUnhandledExceptionMode(Forms.UnhandledExceptionMode.ThrowException);
                var library = new GameLibrary();
                if (media != null)
                {
                    TestPlayback(library, media);
                    result = 0;
                    return;
                }
                var game = new LibraryGame(Path.Combine(AppContext.BaseDirectory, "fixture.unavailable"), null, "Genesis fixture");
                library.Import([game]);
                var timer = Stopwatch.StartNew();
                var retired = new List<WeakReference>();
                int returns = 0;
                for (int round = 1; round <= 10; round++)
                {
                    var start = timer.ElapsedMilliseconds;
                    using var window = new GenesisFullscreenForm(library, new System.Drawing.Rectangle(30, 30, 1000, 600),
                        _ => null, () => returns++) { ReadPad = () => 0 };
                    retired.Add(new WeakReference(window));
                    window.Show();
                    void Pump(int ms)
                    {
                        long end = timer.ElapsedMilliseconds + ms;
                        do { Forms.Application.DoEvents(); Thread.Sleep(10); } while (timer.ElapsedMilliseconds < end);
                    }
                    Pump(500);
                    window.Size = new System.Drawing.Size(1080, 650);
                    window.Hide();
                    Pump(80);
                    window.Show();
                    Pump(400);
                    if (Forms.Application.OpenForms.OfType<GenesisFullscreenForm>().Count() != 1 ||
                        window.SelectedGameName != game.Name) throw new InvalidOperationException("Selection or ownership");
                    window.Close();
                    Pump(100);
                    if (!window.IsDisposed || returns != round || Forms.Application.OpenForms.OfType<GenesisFullscreenForm>().Any())
                        throw new InvalidOperationException("Close or return callback");
                    using var proc = Process.GetCurrentProcess();
                    Console.WriteLine($"PASS round={round} elapsed={timer.ElapsedMilliseconds-start} ms handles={proc.HandleCount} WS={proc.WorkingSet64}");
                }
                // The JIT can retain the final local until the method returns.
                for (int n = 0; n < 3; n++)
                {
                    Forms.Application.DoEvents();
                    Thread.Sleep(200);
                    GC.Collect();
                    GC.WaitForPendingFinalizers();
                }
                int survivors = retired.SkipLast(1).Count(reference => reference.IsAlive);
                Console.WriteLine($"Retained earlier windows={survivors} of {retired.Count-1}");
                if (retired.Count != 10 || survivors != 0) throw new InvalidOperationException("Window retention");
                result = 0;
            }
            catch (Exception error)
            {
                Console.Error.WriteLine(error.GetType().Name + " " + error.Message + " " + error.StackTrace);
            }
        });
        thread.SetApartmentState(ApartmentState.STA);
        thread.IsBackground = true;
        thread.Start();
        return thread.Join(TimeSpan.FromSeconds(Environment.GetEnvironmentVariable("GENESIS_CHAT_PROBE")=="1" ? 510 : 80)) ? result : 2;
    }

    private static void TestPlayback(GameLibrary library, string[] roots)
    {
        var games = new List<LibraryGame>();
        foreach (var root in roots)
        foreach (var folder in Directory.GetDirectories(root))
        {
            var clips = new DirectoryInfo(folder).GetFiles("*.mp4");
            var full = clips.SingleOrDefault(f => !f.Name.Contains("micro"));
            var micro = clips.Where(f => f.Name.Contains("micro")).MaxBy(f => f.LastWriteTimeUtc);
            if (full == null || micro == null) continue;
            var game = new LibraryGame(Path.Combine(AppContext.BaseDirectory, $"sample{games.Count}.fixture"), null, $"Fixture {games.Count}");
            library.Import([game]);
            library.Save(game.Path, new(Metadata: new(LocalVideo: full.FullName, LocalMicroVideo: micro.FullName)));
            games.Add(game);
        }
        if (games.Count != 6) throw new InvalidDataException("Expected two three-game libraries");
        using (var hud = new Forms.Form { ClientSize = new(480, 360), ShowInTaskbar = false,
            StartPosition = Forms.FormStartPosition.Manual, Location = new(-20000,-20000) })
        using (var recent = new RecentTrailerShelf(hud, () => true))
        {
            var covers = new List<Forms.PictureBox>();
            foreach (var game in games)
            {
                var n = covers.Count;
                var cover = new Forms.PictureBox { Bounds = new(n % 3 * 150, n / 3 * 165, 140, 150) };
                hud.Controls.Add(cover);
                covers.Add(cover);
                var meta = library.Get(game.Path).Metadata!;
                var old = new DirectoryInfo(Path.GetDirectoryName(meta.LocalMicroVideo!)!)
                    .GetFiles("*micro*.mp4").MinBy(f => f.LastWriteTimeUtc)!;
                recent.Add(cover, n == 0 ? old.FullName : meta.LocalMicroVideo!,
                    () => throw new Exception("Unexpected launch"), null, meta.LocalVideo);
            }
            System.Windows.Controls.MediaElement[] Players() => covers.SelectMany(c => c.Controls.Cast<Forms.Control>())
                .OfType<System.Windows.Forms.Integration.ElementHost>().Select(h => h.Child)
                .OfType<System.Windows.Controls.MediaElement>().ToArray();
            hud.Show();
            recent.Sync();
            var watch = Stopwatch.StartNew();
            while (watch.ElapsedMilliseconds < 7000 && Players().Count(p => p.Position.TotalSeconds > .1) != 6) Pump(50);
            if (Players().Length != 6 || Players().Any(p => !p.IsMuted || !p.HasVideo || p.Position.TotalSeconds <= 0))
                throw new Exception("Recent shelf playback");
            if (Players()[0].HasAudio) throw new Exception("Expected legacy silent preview fixture");
            recent.SelectForAudio(covers[0]);
            watch.Restart();
            while (watch.ElapsedMilliseconds < 5000 && Players()[0].IsMuted) Pump(50);
            if (!Players()[0].HasAudio || Players()[0].IsMuted || Players().Count(v => !v.IsMuted) != 1)
                throw new Exception("Silent preview did not switch to full clip audio");
            if (Environment.GetEnvironmentVariable("GENESIS_CHECK_OUTPUT") == "1")
            {
                using var devices = new NAudio.CoreAudioApi.MMDeviceEnumerator();
                using var output = devices.GetDefaultAudioEndpoint(NAudio.CoreAudioApi.DataFlow.Render, NAudio.CoreAudioApi.Role.Multimedia);
                for (int index = 0; index < 3; index++)
                {
                    recent.SelectForAudio(covers[index]);
                    float peak = 0;
                    for (int tick = 0; tick < 32; tick++)
                    {
                        Pump(100);
                        var sessions = output.AudioSessionManager.Sessions;
                        for (int j = 0; j < sessions.Count; j++)
                        {
                            using var session = sessions[j];
                            if (session.GetProcessID == Environment.ProcessId)
                                peak = Math.Max(peak, session.AudioMeterInformation.MasterPeakValue);
                        }
                    }
                    Console.WriteLine($"Fixture audio {index} track={Players()[index].HasAudio} position={Players()[index].Position.TotalSeconds:F2} peak={peak:F4}");
                    if (peak <= 0) throw new Exception("Render session silent");
                }
                recent.SelectForAudio(covers[0]);
                Pump(1000);
            }
            recent.SelectForAudio(covers[1]);
            watch.Restart();
            while (watch.ElapsedMilliseconds < 5000 && Players()[1].IsMuted) Pump(50);
            if (!Players()[0].IsMuted || Players()[1].IsMuted || Players().Count(v => !v.IsMuted) != 1)
                throw new Exception("Exclusive shelf audio handoff");
            recent.Leave(covers[1]);
            if (Players().Any(v => !v.IsMuted)) throw new Exception("Leave did not mute shelf");
            Console.WriteLine("PASS legacy silent to full audio, exclusive focus and leave");
            covers[0].Top = 600;
            recent.Sync();
            if (Players().Length != 5) throw new Exception("Offscreen player retained");
            hud.Hide();
            Pump(150);
            if (Players().Length != 0) throw new Exception("Hidden shelf retained players");
            hud.Show();
            Pump(250);
            if (Players().Length != 5) throw new Exception("Shown shelf did not resume");
            hud.Close();
            Console.WriteLine("PASS six muted Side Hub previews, viewport eviction, hide, resume and close");
        }
        const System.Reflection.BindingFlags flags = System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance;
        static void Pump(int ms)
        {
            var sw = Stopwatch.StartNew();
            while (sw.ElapsedMilliseconds < ms) { Forms.Application.DoEvents(); Thread.Sleep(12); }
        }
        AppConfig.Set("cosmic_trailer_volume", 5);
        foreach (var game in games)
        {
            ushort buttons=0;
            using var form = new GenesisFullscreenForm(library, new System.Drawing.Rectangle(0, 0, 1120, 630),
                _ => null, () => { }) { InitialGamePath = game.Path, ReadPad = () => buttons };
            form.Show();
            var view = typeof(GenesisFullscreenForm).GetField("view", flags)!.GetValue(form)!;
            var shelf = (Dictionary<string,System.Windows.Controls.MediaElement>)view.GetType().GetField("shelfPlayers", flags)!.GetValue(view)!;
            System.Windows.Controls.MediaElement? Movie() =>
                (System.Windows.Controls.MediaElement?)view.GetType().GetField("movie", flags)!.GetValue(view);
            var clock = Stopwatch.StartNew();
            do { Pump(100); } while (clock.ElapsedMilliseconds < 8500 &&
                (Movie()?.Position.TotalSeconds is not > 0.4 || !shelf.Values.Any(p => p.Position.TotalSeconds > 0.2)));
            var main = Movie();
            if (((GenesisFullscreenView)view).BrandArt.Background is not System.Windows.Media.ImageBrush)
                throw new Exception("Brand artwork did not bind");
            int moving = shelf.Values.Count(p => p.Position.TotalSeconds > 0);
            Console.WriteLine($"{game.Name} selected={form.SelectedGameName} video={main?.HasVideo} audio={main?.HasAudio} position={main?.Position.TotalSeconds} muted={main?.IsMuted} shelf={moving}/{shelf.Count}");
            if (form.SelectedGameName != game.Name || main == null || !main.HasAudio || !main.HasVideo ||
                main.Position.TotalSeconds <= 0 || main.IsMuted || main.Volume <= 0 || moving < 1 ||
                shelf.Values.Any(p => !p.IsMuted)) throw new Exception("Playback or audio focus failed");
            if (game == games[0])
            {
                var console = (GenesisFullscreenView)view;
                if(Environment.GetEnvironmentVariable("GENESIS_FOCUS_PROBE")=="1")
                {
                    if(Environment.GetEnvironmentVariable("GENESIS_STALL_PROBE")=="1")
                    {
                        main.Stop();
                        Pump(5500);
                        if(Movie()!=main || main.Position.TotalSeconds<0.15 || main.IsMuted || !main.HasAudio)
                            throw new Exception("Stalled decoder did not restart");
                        Console.WriteLine($"PASS real decoder restarted pos={main.Position.TotalSeconds:F2}");
                        var pause=view.GetType().GetField("trailerPaused",flags)!;
                        pause.SetValue(view,true);
                        main.Stop();
                        Pump(4500);
                        if(main.Position>TimeSpan.Zero)throw new Exception("Pause was ignored");
                        pause.SetValue(view,false);
                        main.Play();
                        Pump(500);
                        Console.WriteLine("PASS paused decoder stays stopped");
                    }
                    var autoField=view.GetType().GetField("trailerAuto",flags)!;
                    var saved=autoField.GetValue(view);
                    autoField.SetValue(view,false);
                    for(int n=0;n<3;n++)
                    {
                        var position=Movie()!.Position;
                        console.SetActive(false);
                        Pump(150);
                        if(Movie()!=null || shelf.Count>0) throw new Exception("Inactive playback remained");
                        console.SetActive(true);
                        var wait=Stopwatch.StartNew();
                        while(wait.ElapsedMilliseconds<4000 && (Movie()?.Position<=position+TimeSpan.FromMilliseconds(180) || Movie()?.HasAudio!=true)) Pump(60);
                        if(Movie() is not {HasAudio:true, IsMuted:false, Volume:>0} restored || restored.Position<=position+TimeSpan.FromMilliseconds(180) ||
                            shelf.Values.Any(p=>!p.IsMuted)) throw new Exception("Manual trailer lost after focus return");
                        Console.WriteLine($"PASS focus restoration {n} {position} -> {restored.Position}");
                    }
                    autoField.SetValue(view,saved);
                    main=Movie()!;
                }
                if (Environment.GetEnvironmentVariable("GENESIS_FRAME_PROBE")=="1")
                {
                    bool chat=Environment.GetEnvironmentVariable("GENESIS_CHAT_PROBE")=="1";
                    using var model=chat ? new GHelper.Intelligence.LocalLlm() : null;
                    using var stop=new CancellationTokenSource(TimeSpan.FromMinutes(7));
                    Task? replies=null;
                    if(model!=null)
                    {
                        GHelper.Intelligence.IntelligenceSettings.MaxTokens=64;
                        replies=Task.Run(async () =>
                        {
                            using var speech=Environment.GetEnvironmentVariable("GENESIS_SILENT_VOICE")=="1" ?
                                new GHelper.Intelligence.SpeechService() : null;
                            var timer=Stopwatch.StartNew();
                            long firstSound=0;
                            if(speech!=null)
                            {
                                GHelper.Intelligence.IntelligenceSettings.SpeechVolume=0;
                                GHelper.Intelligence.IntelligenceSettings.AllowModelDownload=false;
                                speech.SpeakingStarted+=()=>Interlocked.Exchange(ref firstSound,timer.ElapsedMilliseconds);
                                await model.PrepareStandbyAsync(stop.Token);
                                Console.WriteLine($"PREP ms={timer.ElapsedMilliseconds} loaded={model.IsLoaded}");
                            }
                            var turns=new[]{"We finished the build!","The project is called Blue Harbor.","What did I name it?",
                                "Give me an odd metaphor for testing.","I won a boss fight on one hit point!",
                                "No jokes now. I am tired.","What is a checkpoint?","Tell me about a cooperative puzzle mechanic.",
                                "Why do I like being the healer? You can say you don't know.","What are you?"};
                            var history=new List<GHelper.Intelligence.ChatMessage>();
                            for(int i=0;i<turns.Length;i++)
                            {
                                var sys=GHelper.Intelligence.AxiomPersonalities.Compose(turns[i],"maximum",history)+"\n"+
                                    string.Join("\n",history.TakeLast(4).Select(h=>h.Role+" "+h.Text));
                                timer.Restart();
                                firstSound=0;
                                if(speech!=null)_=GHelper.Intelligence.NeuralVoiceService.PrepareLocalAsync(stop.Token);
                                var result=await model.AskAsync(sys,turns[i],stop.Token);
                                if(string.IsNullOrWhiteSpace(result))throw new InvalidOperationException(model.LastError);
                                Console.WriteLine($"CHAT {i+1} first={model.FirstContentMs} total={timer.ElapsedMilliseconds} {result.Replace('\n',' ')}");
                                history.Add(new("user",turns[i],DateTimeOffset.Now));
                                history.Add(new("assistant",result,DateTimeOffset.Now));
                                if(speech!=null)
                                {
                                    var played=await speech.SpeakAsync(GHelper.Intelligence.SpeechTextPreparer.Prepare(result),stop.Token);
                                    if(!played.Played || firstSound<=0)throw new Exception("Voice output failed "+played.Error);
                                    Console.WriteLine($"SPOKEN {i+1} ms={firstSound} duration={played.DurationSeconds:F2}");
                                }
                                if(i<turns.Length-1)await Task.Delay(speech==null?12000:1200,stop.Token);
                            }
                        });
                    }
                    using var process=Process.GetCurrentProcess();
                    Console.WriteLine($"PROFILE pid={process.Id} ready={clock.ElapsedMilliseconds} ms");
                    foreach(var scene in new[]{new GHelper.Climate{Enabled=false,Name="Off"},GHelper.Climate.Factory[5],
                        GHelper.Climate.Factory[6],GHelper.Climate.Factory[12]})
                    {
                        GHelper.Atmosphere.Apply(chat ? scene with{Volume=5} : scene);
                        Pump(1500);
                        var ms=new List<double>();
                        var watch=Stopwatch.StartNew();
                        double prior=0;
                        void Frame(object? sender,EventArgs args)
                        {
                            double now=watch.Elapsed.TotalMilliseconds;
                            if(prior!=0)ms.Add(now-prior);
                            prior=now;
                        }
                        process.Refresh();
                        double cpu=process.TotalProcessorTime.TotalMilliseconds;
                        Console.WriteLine($"BEGIN {scene.Name} {DateTime.Now:HH:mm:ss.fff}");
                        System.Windows.Media.CompositionTarget.Rendering+=Frame;
                        try
                        {
                            for(int cycle=0;cycle<(chat?25:1);cycle++)
                            {
                                Pump(chat?2000:12000);
                                if(replies?.IsFaulted==true)replies.GetAwaiter().GetResult();
                                if(chat && (Movie()==null || Movie()!.IsMuted || shelf.Values.Any(p=>!p.IsMuted)))
                                    {
                                    string State() => $"active={System.Windows.Window.GetWindow(console)?.IsActive} main={Movie()?.Position.TotalSeconds} mute={Movie()?.IsMuted} audibleShelf={shelf.Values.Count(p=>!p.IsMuted)}";
                                    var gap=Stopwatch.StartNew();
                                    Console.WriteLine($"FOCUS gap {State()}");
                                    while(gap.ElapsedMilliseconds<1500 && (Movie()?.IsMuted!=false || shelf.Values.Any(p=>!p.IsMuted))) Pump(50);
                                    Console.WriteLine($"FOCUS after {gap.ElapsedMilliseconds}ms {State()}");
                                    if(Movie()?.IsMuted!=false || shelf.Values.Any(p=>!p.IsMuted)){
                                        stop.Cancel();
                                        throw new Exception("Audio focus lost during inference");
                                    }
                                }
                            }
                        }
                        finally{System.Windows.Media.CompositionTarget.Rendering-=Frame;}
                        process.Refresh();
                        ms.Sort();
                        if(ms.Count<2)throw new Exception("No render samples");
                        Console.WriteLine($"FRAME {scene.Name} samples={ms.Count} meanMs={ms.Average():F2} medianMs={ms[ms.Count/2]:F2} p95Ms={ms[(int)(ms.Count*.95)]:F2} maxMs={ms.Last():F2} cores={(process.TotalProcessorTime.TotalMilliseconds-cpu)/watch.Elapsed.TotalMilliseconds:F3} wsMiB={process.WorkingSet64/1048576} privateMiB={process.PrivateMemorySize64/1048576} handles={process.HandleCount} main={Movie()?.Position.TotalSeconds:F2} shelf={shelf.Count}");
                    }
                    if(replies!=null)
                    {
                        while(!replies.IsCompleted && !stop.IsCancellationRequested)Pump(100);
                        replies.GetAwaiter().GetResult();
                        Console.WriteLine("PASS simultaneous local text inference and trailer focus");
                    }
                }
                if (Environment.GetEnvironmentVariable("GENESIS_CLIMATE_SHOTS") is { } output)
                {
                    var stage=(System.Windows.Controls.Canvas)console.FindName("Stage");
                    var rail=(System.Windows.Controls.StackPanel)console.FindName("Rail");
                    void Save(System.Windows.FrameworkElement visual,string file)
                    {
                        visual.UpdateLayout();
                        var bitmap=new System.Windows.Media.Imaging.RenderTargetBitmap((int)visual.ActualWidth,(int)visual.ActualHeight,96,96,System.Windows.Media.PixelFormats.Pbgra32);
                        bitmap.Render(visual);
                        var encoder=new System.Windows.Media.Imaging.PngBitmapEncoder();
                        encoder.Frames.Add(System.Windows.Media.Imaging.BitmapFrame.Create(bitmap));
                        using var stream=File.Create(Path.Combine(output,file+".png"));
                        encoder.Save(stream);
                    }
                    var button=rail.Children.OfType<System.Windows.Controls.Button>().Single(b=>
                        System.Windows.Automation.AutomationProperties.GetName(b)=="Atmosphere Hub");
                    void Press(System.Windows.Controls.Button b)
                    {
                        b.RaiseEvent(new System.Windows.RoutedEventArgs(System.Windows.Controls.Button.ClickEvent));
                        Pump(170);
                    }
                    Press(button);
                    var hub=Forms.Application.OpenForms.OfType<GHelper.AtmosphereHub>().Single();
                    if(hub.Owner!=form)throw new Exception("Atmosphere lost its dashboard owner");
                    var grid=(System.Windows.Controls.Grid)hub.GetType().GetField("grid",flags)!.GetValue(hub)!;
                    var presets=(System.Windows.Controls.StackPanel)hub.GetType().GetField("library",flags)!.GetValue(hub)!;
                    var old=GHelper.Atmosphere.Active;
                    foreach(var p in GHelper.Climate.Factory)
                    {
                        Press(presets.Children.OfType<System.Windows.Controls.Button>().Single(b=>b.Content.ToString()!.TrimStart('★',' ')==p.Name));
                        if(GHelper.Atmosphere.Active!=old || !Equals(hub.GetType().GetField("draft",flags)!.GetValue(hub),p))
                            throw new Exception("Preset preview mutated active scene or failed");
                    }
                    Press(presets.Children.OfType<System.Windows.Controls.Button>().Single(b=>b.Content.ToString()!.TrimStart('★',' ')=="Midnight Snowfall"));
                    Pump(850);
                    Save(grid,"Atmosphere-Hub");
                    var apply=grid.Children.OfType<System.Windows.Controls.WrapPanel>().SelectMany(p=>p.Children.OfType<System.Windows.Controls.Button>()).Single(b=>b.Content.ToString()=="Apply atmosphere");
                    Press(apply);
                    if(GHelper.Atmosphere.Read().Weather!="Snow")throw new Exception("Save failed");
                    Console.WriteLine($"hub playback same={Movie()==main} pos={Movie()?.Position} shelf={shelf.Count}");
                    hub.Close();
                    Pump(1100);
                    if(GHelper.AtmosphereHub.Showing || !form.ContainsFocus)throw new Exception("Focus lost after closing hub");
                    Save(stage,"Genesis-Snow");
                    var resumed=Movie() ?? throw new Exception("No active player on return");
                    double pos=resumed.Position.TotalSeconds;
                    Pump(650);
                    Save(stage,"Genesis-Snow-2");
                    Console.WriteLine($"dashboard same={resumed==main} pos={pos} to {resumed.Position.TotalSeconds} muted={resumed.IsMuted} shelf={shelf.Count}");
                    if(resumed!=main || resumed.Position.TotalSeconds==pos || resumed.IsMuted || shelf.Count==0 || shelf.Values.Any(p=>!p.IsMuted))
                        throw new Exception("Playback changed with climate");
                    var voice=GHelper.AtmosphereHub.Command(form,"give me a thunderstorm");
                    if(!voice.Verified || GHelper.Atmosphere.Active.Weather!="Storm")throw new Exception("Atmosphere command");
                    Pump(1000);Save(stage,"Genesis-Storm");
                    Console.WriteLine("PASS 13 preset previews, applied snow, dashboard playback and storm command handler");
                }
                string Region() => view.GetType().GetMethod("RegionOf", flags)!.Invoke(view,
                    [System.Windows.Input.Keyboard.FocusedElement])!.ToString()!;
                void Step(int direction, string expected)
                {
                    if (buttons==0 && direction==8)
                        Console.WriteLine($"INPUT active={Forms.Form.ActiveForm==form} contains={form.ContainsFocus} wpf={console.IsKeyboardFocusWithin} popup={console.ContextMenuOpen} hub={GHelper.AtmosphereHub.Showing}");
                    buttons=(ushort)direction;
                    var read=typeof(GenesisFullscreenForm).GetMethod("ReadController",flags)!;
                    read.Invoke(form,null);
                    buttons=0;
                    read.Invoke(form,null);
                    Pump(75);
                    if (Region() != expected)
                        throw new Exception($"Direction {direction} expected {expected} reached {Region()}");
                }
                for (int pass = 0; pass < 3; pass++)
                {
                    Step(8, "Carousel");
                    if (form.SelectedGameName == game.Name) throw new Exception("Selection stuck");
                    Step(4, "Carousel");
                    if (form.SelectedGameName != game.Name) throw new Exception("Selection skipped");
                    Step(1, "Filters");
                    Step(4, "Sidebar");
                    Step(2, "Sidebar");
                    Step(1, "Sidebar");
                    Step(8, "Filters");
                    Step(2, "Carousel");
                    Step(2, "Sidebar");
                    Step(4, "Carousel");
                    Step(1, "Filters");
                    Step(1, "Sidebar");
                    Step(4, "Carousel");
                }
                Console.WriteLine("PASS 39 fullscreen gamepad steps verified by actual keyboard focus");
                if(Environment.GetEnvironmentVariable("GENESIS_FOCUS_PROBE")=="1")
                {
                    view.GetType().GetMethod("StopManual",flags)!.Invoke(view,null);
                    console.SetActive(false);
                    console.SetActive(true);
                    Pump(500);
                    if(Movie()!=null) throw new Exception("User stop was ignored");
                    Console.WriteLine("PASS explicit trailer stop persists on return");
                }
            }
            form.Close();
            Pump(200);
            if (Movie() != null || shelf.Count != 0) throw new Exception("Decoder cleanup failed");
        }
    }
}
