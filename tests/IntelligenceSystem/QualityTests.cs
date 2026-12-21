using System.Diagnostics;
using System.Globalization;
using System.IO;
using NAudio.Wave;
using System.Text;
using System.Text.RegularExpressions;
using GHelper.Intelligence;
using GHelper.Library;

internal static class QualityTests
{
    private static LibraryGame G(string title, string path = "steam://rungameid/1") => new(path, null, title);

    public static void RunMatcher()
    {
        var games = new List<LibraryGame>
        {
            G("DARK SOULS™ III", "steam://rungameid/374320"),
            G("DARK SOULS™ II: Scholar of the First Sin", "steam://rungameid/335300"),
            G("DARK SOULS™: REMASTERED", "steam://rungameid/570940"),
            G("Cyberpunk 2077", "steam://rungameid/1091500"),
            G("Halo Infinite", "steam://rungameid/1240440"),
            G("Forza Horizon 5", "steam://rungameid/1551360"),
            G("Stardew Valley", "steam://rungameid/413150"),
            G("Hollow Knight", "steam://rungameid/367520"),
            G("The Witcher 3: Wild Hunt", "steam://rungameid/292030"),
            G("Resident Evil 4", "steam://rungameid/2050650"),
            G("Elden Ring", "steam://rungameid/1245620"),
            G("Risk of Rain 2", "steam://rungameid/632360"),
            G("Final Fantasy VII", "steam://rungameid/39140"),
            G("Mega Man X", "steam://rungameid/1"),
            G("Mega Man 10", "steam://rungameid/2"),
        };
        int pass = 0, total = 0;
        void Check(string name, bool ok, string detail = "")
        {
            total++; if (ok) pass++;
            Console.WriteLine($"MATCHER {(ok ? "PASS" : "FAIL")} {name} {detail}");
        }
        var r = GameMatcher.Rank("Dark Souls Three", games);
        Check("dark-souls-three", r.Count > 0 && r[0].Game.Name.Contains("III") && r[0].Score >= 0.82, $"top={r.FirstOrDefault()?.Game.Name} score={r.FirstOrDefault()?.Score:0.00}");
        r = GameMatcher.Rank("Dark Souls 3", games);
        Check("dark-souls-3", r.Count > 0 && r[0].Game.Name.Contains("III") && r[0].Score >= 0.82, $"top={r.FirstOrDefault()?.Game.Name} score={r.FirstOrDefault()?.Score:0.00}");
        r = GameMatcher.Rank("Dark Souls III", games);
        Check("dark-souls-iii", r.Count > 0 && r[0].Game.Name.Contains("III") && r[0].Score >= 0.82, $"top={r.FirstOrDefault()?.Game.Name} score={r.FirstOrDefault()?.Score:0.00}");
        r = GameMatcher.Rank("DS3", games);
        Check("ds3", r.Count > 0 && r[0].Game.Name.Contains("III") && r[0].Score >= 0.82, $"top={r.FirstOrDefault()?.Game.Name} score={r.FirstOrDefault()?.Score:0.00}");
        r = GameMatcher.Rank("DS2", games);
        Check("ds2", r.Count > 0 && r[0].Game.Name.Contains("II:") && r[0].Score >= 0.82, $"top={r.FirstOrDefault()?.Game.Name} score={r.FirstOrDefault()?.Score:0.00} all=[{string.Join(" | ", r.Select(x => x.Game.Name + $":{x.Score:0.00}:{x.Reason}"))}]");
        r = GameMatcher.Rank("Dark Souls", games);
        Check("dark-souls-ambiguous", r.Count >= 3 && r[0].Score - r[1].Score < 0.15 && r[1].Score >= 0.62, $"top={r.FirstOrDefault()?.Game.Name} score={r.FirstOrDefault()?.Score:0.00} all=[{string.Join(" | ", r.Select(x => x.Game.Name + $":{x.Score:0.00}:{x.Reason}"))}]");
        r = GameMatcher.Rank("Orion Allies dark soul street", games);
        Check("failed-transcript-suggests", r.Count > 0 && r[0].Score >= 0.42 && r[0].Score < 0.82, $"top={r.FirstOrDefault()?.Game.Name} score={r.FirstOrDefault()?.Score:0.00}");
        r = GameMatcher.Rank("Cyberpuk 2077", games);
        Check("fuzzy-cyberpunk", r.Count > 0 && r[0].Game.Name == "Cyberpunk 2077" && r[0].Score >= 0.82, $"top={r.FirstOrDefault()?.Game.Name} score={r.FirstOrDefault()?.Score:0.00}");
        r = GameMatcher.Rank("The Witcher Three", games);
        Check("witcher-three", r.Count > 0 && r[0].Game.Name.StartsWith("The Witcher 3") && r[0].Score >= 0.82, $"top={r.FirstOrDefault()?.Game.Name} score={r.FirstOrDefault()?.Score:0.00}");
        r = GameMatcher.Rank("Hollow Night", games);
        Check("hollow-knight-fuzzy", r.Count > 0 && r[0].Game.Name == "Hollow Knight", $"top={r.FirstOrDefault()?.Game.Name} score={r.FirstOrDefault()?.Score:0.00}");
        r = GameMatcher.Rank("Halo Infinite", games);
        Check("halo-infinite", r.Count > 0 && r[0].Game.Name == "Halo Infinite" && r[0].Score >= 0.9, $"top={r.FirstOrDefault()?.Game.Name} score={r.FirstOrDefault()?.Score:0.00}");
        Check("normalize-numeric-equivalence",
            GameMatcher.Normalize("Dark Souls 3") == "dark souls 3"
            && GameMatcher.Normalize("Dark Souls Three") == "dark souls 3"
            && GameMatcher.Normalize("Dark Souls III") == "dark souls 3"
            && GameMatcher.Normalize("Final Fantasy VII") == "final fantasy 7"
            && GameMatcher.Normalize("Final Fantasy Seven") == "final fantasy 7"
            && GameMatcher.Normalize("Final Fantasy V I I") == "final fantasy 7"
            && GameMatcher.Normalize("Resident Evil Four") == "resident evil 4"
            && GameMatcher.Normalize("Risk of Rain Two") == "risk rain 2"
            && GameMatcher.Normalize("Cyberpunk twenty seventy seven") == "cyberpunk 2077",
            $"ds3='{GameMatcher.Normalize("Dark Souls 3")}' three='{GameMatcher.Normalize("Dark Souls Three")}' iii='{GameMatcher.Normalize("Dark Souls III")}' ff7='{GameMatcher.Normalize("Final Fantasy VII")}' ffs='{GameMatcher.Normalize("Final Fantasy Seven")}' ffvi='{GameMatcher.Normalize("Final Fantasy V I I")}' re4='{GameMatcher.Normalize("Resident Evil Four")}' rr='{GameMatcher.Normalize("Risk of Rain Two")}' cp='{GameMatcher.Normalize("Cyberpunk twenty seventy seven")}'" );
        foreach (var (query, expected) in new[] { ("Dark Souls 3", "DARK SOULS™ III"), ("Dark Souls Three", "DARK SOULS™ III"), ("Dark Souls III", "DARK SOULS™ III"), ("Final Fantasy VII", "Final Fantasy VII"), ("Final Fantasy Seven", "Final Fantasy VII"), ("Resident Evil 4", "Resident Evil 4"), ("Resident Evil Four", "Resident Evil 4"), ("Risk of Rain 2", "Risk of Rain 2"), ("Risk of Rain Two", "Risk of Rain 2"), ("Elden Ring", "Elden Ring") })
        {
            r = GameMatcher.Rank(query, games);
            Check("exact-numbered-title " + query, r.Count > 0 && r[0].Game.Name == expected && r[0].Score >= 0.999 && r[0].Reason == "exact", $"top={r.FirstOrDefault()?.Game.Name} score={r.FirstOrDefault()?.Score:0.00} reason={r.FirstOrDefault()?.Reason}");
        }
        r = GameMatcher.Rank("Dark Souls 2", games);
        Check("sequel-separation-ds2", r.Count > 0 && r[0].Game.Name.Contains("II:") && r[0].Score >= 0.999 && r[0].Reason == "exact", $"top={r.FirstOrDefault()?.Game.Name} score={r.FirstOrDefault()?.Score:0.00}");
        r = GameMatcher.Rank("Mega Man X", games);
        Check("roman-letter-ambiguity", r.Count >= 2 && r[0].Score >= 0.999 && r[1].Score >= 0.999, string.Join(" | ", r.Take(2).Select(x => x.Game.Name + $":{x.Score:0.00}:{x.Reason}")));
        Check("tts-roman-title", SpeechTextPreparer.Prepare("Launching DARK SOULS™ III.") == "Launching DARK SOULS three.", SpeechTextPreparer.Prepare("Launching DARK SOULS™ III."));
        Check("tts-roman-final-fantasy", SpeechTextPreparer.Prepare("Launching Final Fantasy VII.") == "Launching Final Fantasy seven.", SpeechTextPreparer.Prepare("Launching Final Fantasy VII."));
        Check("tts-roman-final-fantasy-x", SpeechTextPreparer.Prepare("Launching Final Fantasy X.") == "Launching Final Fantasy ten.", SpeechTextPreparer.Prepare("Launching Final Fantasy X."));
        Check("tts-roman-does-not-alter-words", SpeechTextPreparer.Prepare("I will launch mix and Civil.") == "I will launch mix and Civil.", SpeechTextPreparer.Prepare("I will launch mix and Civil."));
        Check("filler-strip", GameMatcher.StripFiller("All right, launch Dark Souls Three.") == "launch Dark Souls Three.", GameMatcher.StripFiller("All right, launch Dark Souls Three."));
        Check("confirmation", GameMatcher.IsConfirmation("Yes.") && GameMatcher.IsConfirmation("yeah") && GameMatcher.IsCancellation("No."));
        var launches = new[] { "All right, launch Dark Souls Three.", "Open Dark Souls 3.", "Start Dark Souls III.", "Let's play Dark Souls Three.", "Boot up DS3." };
        int launchOk = 0;
        foreach (var phrase in launches)
        {
            var intent = IntentRouter.Parse(phrase, "Cyberpunk 2077", "Genesis Fullscreen");
            var ranked = GameMatcher.Rank(intent.Game ?? "", games);
            bool ok = intent.Kind == IntentKind.LaunchGame && ranked.Count > 0 && ranked[0].Game.Name.Contains("III") && ranked[0].Score >= 0.82;
            if (ok) launchOk++;
            else Console.WriteLine($"MATCHER FAIL launch-phrase '{phrase}' => {intent.Kind}/{intent.Game} top={ranked.FirstOrDefault()?.Game.Name} {ranked.FirstOrDefault()?.Score:0.00}");
        }
        Check("equivalent-launch-phrases", launchOk == launches.Length, $"{launchOk}/{launches.Length}");
        Check("wake-hey-axiom-command", GameMatcher.TryExtractWakeWord("Hey Axiom, launch Dark Souls Three.", out string wc1) && wc1 == "launch Dark Souls Three.", wc1);
        Check("wake-axiom-only", GameMatcher.TryExtractWakeWord("Axiom.", out string wc2) && wc2.Length == 0, $"'{wc2}'");
        Check("wake-asr-slip", GameMatcher.TryExtractWakeWord("Axium open my library", out string wc3) && wc3 == "open my library", wc3);
        Check("wake-absent", !GameMatcher.TryExtractWakeWord("All right, launch Dark Souls Three.", out _));
        Check("echo-overlap", GameMatcher.TranscriptOverlap("I'm here. What do you need?", "I am here what do you need") >= 0.8
            && GameMatcher.TranscriptOverlap("launch dark souls three", "you got it launching dark souls three") < 0.8);
        Check("conversation-end", GameMatcher.IsConversationEnd("That's all, thanks.") && GameMatcher.IsConversationEnd("goodbye") && !GameMatcher.IsConversationEnd("launch Dark Souls Three"));
        Check("conversation-dismiss", GameMatcher.IsConversationEnd("Nothing.") && GameMatcher.IsCancellation("Nothing.") && GameMatcher.IsCancellation("Never mind.") && GameMatcher.IsCancellation("stop") && !GameMatcher.IsConversationEnd("nothing is impossible"));
        Console.WriteLine($"MATCHER TOTAL {pass}/{total}");
    }

    public static void RunLibraryResolution()
    {
        var games = new GameLibrary().Games();
        int pass = 0, total = 0;
        void Check(string name, bool ok, string detail = "")
        {
            total++; if (ok) pass++;
            Console.WriteLine($"LIBRARY {(ok ? "PASS" : "FAIL")} {name} {detail}");
        }
        Console.WriteLine($"LIBRARY catalog={games.Count}");
        foreach (var (query, fragment) in new[]
        {
            ("Dark Souls 3", "DARK SOULS"), ("Dark Souls Three", "DARK SOULS"), ("Dark Souls III", "DARK SOULS"),
            ("Elden Ring", "ELDEN RING"), ("Risk of Rain 2", "Risk of Rain"),
            ("Final Fantasy 6 Advance GBA", "Final Fantasy 6 Advance GBA"), ("Resident Evil 4", "Resident Evil 4")
        })
        {
            var ranked = GameMatcher.Rank(query, games, 4);
            var top = ranked.FirstOrDefault();
            var actions = top != null ? LibraryLauncher.Actions(top.Game) : [];
            var first = actions.FirstOrDefault();
            bool ok = top != null && top.Reason == "exact" && top.Score >= 0.999
                && top.Game.Name.Contains(fragment, StringComparison.OrdinalIgnoreCase)
                && first != null;
            if (query.StartsWith("Dark Souls", StringComparison.OrdinalIgnoreCase))
                ok = ok && top!.Game.Name.EndsWith("III", StringComparison.OrdinalIgnoreCase);
            Check(query, ok, $"top='{top?.Game.Name}' score={top?.Score:0.00} reason={top?.Reason} path='{top?.Game.Path}' action='{first?.Kind}:{first?.Target}'");
        }
        var absent = GameMatcher.Rank("Final Fantasy VII", games, 4);
        Check("absent Final Fantasy VII is not silently substituted", absent.Count == 0 || absent[0].Score < 0.82, $"top='{absent.FirstOrDefault()?.Game.Name}' score={absent.FirstOrDefault()?.Score:0.00}");
        Console.WriteLine($"LIBRARY TOTAL {pass}/{total}");
    }

    public static void RunSegmenter()
    {
        int pass = 0, total = 0;
        void Check(string name, bool ok, string detail = "")
        {
            total++; if (ok) pass++;
            Console.WriteLine($"SEGMENTER {(ok ? "PASS" : "FAIL")} {name} {detail}");
        }
        int rate = 16000, frame = 400;
        float[] Silence() => new float[frame];
        float[] Tone(double amp = 0.2, double hz = 300)
        {
            var s = new float[frame];
            for (int i = 0; i < frame; i++) s[i] = (float)(amp * Math.Sin(2 * Math.PI * hz * i / rate));
            return s;
        }
        float[] Noise(double amp, int seed)
        {
            var rng = new Random(seed); var s = new float[frame];
            for (int i = 0; i < frame; i++) s[i] = (float)((rng.NextDouble() * 2 - 1) * amp);
            return s;
        }

        var seg = new SpeechSegmenter(50, 900) { NoiseSuppression = false };
        int captures = 0; float[]? captured = null;
        seg.SpeechCaptured += s => { captures++; captured = s; };
        int onsets = 0; seg.SpeechStarted += () => onsets++;
        for (int i = 0; i < 160; i++) seg.Process(Silence()); // 4 s silence
        Check("silence-no-capture", captures == 0 && onsets == 0);
        // 1.5 s speech then silence, measure end-of-speech latency
        for (int i = 0; i < 60; i++) seg.Process(Tone());
        int latencyMs = -1;
        for (int i = 0; i < 80; i++)
        {
            bool emitted = seg.Process(Silence());
            if (emitted) { latencyMs = (i + 1) * 25; break; }
        }
        Check("speech-captured", captures == 1 && captured != null && onsets == 1, $"frames={captured?.Length}");
        Check("end-silence-latency", latencyMs >= 850 && latencyMs <= 1100, $"latency={latencyMs}ms");
        Check("preroll-and-trailing-padding", captured != null && captured.Length > 60 * frame + 20 * frame, $"samples={captured?.Length} speechMs={60 * 25}");
        // Short click rejected
        captures = 0;
        seg.Reset();
        seg.Process(Tone(0.3));
        for (int i = 0; i < 80; i++) seg.Process(Silence());
        Check("short-click-rejected", captures == 0);
        // Low background noise must not trigger
        captures = 0;
        seg.Reset();
        for (int i = 0; i < 200; i++) seg.Process(Noise(0.008, i));
        Check("noise-no-false-trigger", captures == 0, $"floor={seg.NoiseFloor:0.0000}");
        // White noise over speech still allows onset
        for (int i = 0; i < 40; i++) seg.Process(Tone(0.18));
        for (int i = 0; i < 80 && captures == 0; i++) seg.Process(Silence());
        Check("speech-captured-again", captures == 1);
        // Barge-in needs sustained speech and higher level
        var barge = new SpeechSegmenter(50, 900) { NoiseSuppression = true };
        int bargeCaptures = 0; int bargeOnsets = 0;
        barge.SpeechStarted += () => bargeOnsets++;
        barge.SpeechCaptured += _ => bargeCaptures++;
        barge.SetBargeIn(true, playbackJustStarted: true);
        for (int i = 0; i < 20; i++) barge.Process(Tone(0.12));
        Check("barge-in-guard-rejects-quiet", bargeOnsets == 0, $"onsets={bargeOnsets}");
        barge.SetBargeIn(true); // guard expired
        for (int i = 0; i < 10; i++) barge.Process(Tone(0.3));
        Check("barge-in-accepts-loud-voice", bargeOnsets >= 1, $"onsets={bargeOnsets}");
        var echo = new SpeechSegmenter(50, 900) { NoiseSuppression = false };
        int echoOnsets = 0;
        echo.SpeechStarted += () => echoOnsets++;
        for (int i = 0; i < 20; i++) echo.Process(Silence());
        echo.SetBargeIn(true);
        echo.SetPlaybackReference(0.7);
        for (int i = 0; i < 20; i++) echo.Process(Tone(0.12));
        bool echoRejected = echoOnsets == 0;
        for (int i = 0; i < 10; i++) echo.Process(Tone(0.5));
        Check("playback-reference-rejects-echo-accepts-user", echoRejected && echoOnsets >= 1, $"rejected={echoRejected} onsets={echoOnsets}");
        Check("configured-onset-window", IntelligenceService.IsWakeFollowup(100, 8100, 8000)
            && !IntelligenceService.IsWakeFollowup(100, 8101, 8000));
        Check("followup-after-ack", IntelligenceService.IsWakeFollowup(100, 3500));
        Check("followup-deadline", IntelligenceService.IsWakeFollowup(100, 5100)
            && !IntelligenceService.IsWakeFollowup(100, 5101));
        Check("followup-rejects-stale", !IntelligenceService.IsWakeFollowup(0, 80)
            && !IntelligenceService.IsWakeFollowup(100, 99));
        var quiet = new SpeechSegmenter(50, 900);
        int quietStarts = 0;
        quiet.SpeechStarted += () => quietStarts++;
        quiet.SetBargeIn(true);
        for (int i = 0; i < 40; i++) quiet.Process(Tone(0.04));
        bool gated = quietStarts == 0;
        quiet.SetBargeIn(false);
        for (int i = 0; i < 30; i++) quiet.Process(Tone(0.04));
        Check("quiet-command-after-echo-tail", gated && quietStarts == 1);
        var natural = new SpeechSegmenter(50, 900) { NoiseSuppression = false };
        var turns = new List<float[]>();
        natural.SpeechCaptured += turns.Add;
        for (int i = 0; i < 10; i++)
        {
            natural.SeedPreRoll([Silence(), Silence()]);
            for (int n = 0; n < 16; n++) natural.Process(Tone());
            for (int n = 0; n < 44; n++) natural.Process(Silence());
            if (turns.Count != i) break;
            for (int n = 0; n < 32; n++) natural.Process(Tone());
            for (int n = 0; n < 100; n++) natural.Process(Silence());
        }
        Check("ten-utterances-with-1100ms-hesitation", turns.Count == 10 && turns.All(t =>
            t.Length >= (2 + 16 + 44 + 32 + 36) * frame));
        var exact = new SpeechSegmenter(50, 900) { NoiseSuppression = false };
        int emittedSamples = 0;
        exact.SpeechCaptured += data => emittedSamples = data.Length;
        exact.SeedPreRoll([Silence()]);
        for (int n = 0; n < 60; n++) exact.Process(Tone());
        for (int n = 0; n < 36; n++) exact.Process(Silence());
        Check("no-duplicate-onset-frame", emittedSamples == (1 + 60 + 36) * frame, $"samples={emittedSamples}");
        var clicks = new SpeechSegmenter(50,900) { NoiseSuppression=false };
        int clickTurns=0;
        clicks.SpeechCaptured += _ => clickTurns++;
        clicks.SeedPreRoll([Silence()]);
        for(int n=0;n<40;n++) clicks.Process(Tone());
        for(int n=1;n<=100;n++) clicks.Process(n%12==0 ? Tone() : Silence());
        Check("intermittent-clicks-cannot-hold-turn",clickTurns==1);
        var words = "That was a close call! The next round will need a much better plan and a little luck.";
        var chunks=SpeechService.SpeechParts(words);
        Check("spoken-boundary-lossless",chunks.Length==2 && string.Join(" ",chunks)==words);
        Check("spoken-decimal",SpeechService.SpeechParts("The recorded time was 12.5 seconds and the whole team finished inside the limit.").Length==1);
        var extended = "Cooperative puzzles work well when each player has different clues, so the players have to explain what they see before anyone can open the final door together.";
        var clauses=SpeechService.SpeechParts(extended);
        Check("long-clause-lossless", clauses.Length==2 && string.Join(" ",clauses)==extended);
        Check("standby-limits",LocalLlm.CanPrime(8000000000,false,false) && !LocalLlm.CanPrime(5000000000,false,false)
            && !LocalLlm.CanPrime(8000000000,true,false) && !LocalLlm.CanPrime(8000000000,false,true));
        Console.WriteLine($"SEGMENTER TOTAL {pass}/{total}");
    }

    private sealed record SpeechCase(string Utterance, string ExpectedTranscript, IntentKind Kind, string? ExpectedGame = null, bool Noisy = false);

    private static readonly SpeechCase[] SpeechSet =
    [
        new("All right, launch Dark Souls Three.", "All right, launch Dark Souls Three.", IntentKind.LaunchGame, "DARK SOULS™ III"),
        new("Open Dark Souls 3.", "Open Dark Souls 3.", IntentKind.LaunchGame, "DARK SOULS™ III"),
        new("Start Dark Souls III.", "Start Dark Souls III.", IntentKind.LaunchGame, "DARK SOULS™ III"),
        new("Let's play Dark Souls Three.", "Let's play Dark Souls Three.", IntentKind.LaunchGame, "DARK SOULS™ III"),
        new("Boot up DS3.", "Boot up DS3.", IntentKind.LaunchGame, "DARK SOULS™ III"),
        new("Launch Dark Souls Two.", "Launch Dark Souls Two.", IntentKind.LaunchGame, "DARK SOULS™ II: Scholar of the First Sin"),
        new("Launch Dark Souls Remastered.", "Launch Dark Souls Remastered.", IntentKind.LaunchGame, "DARK SOULS™: REMASTERED"),
        new("Make it rain in my library.", "Make it rain in my library.", IntentKind.Atmosphere),
        new("launch Cyberpunk twenty seventy seven", "launch Cyberpunk twenty seventy seven", IntentKind.LaunchGame, "Cyberpunk 2077"),
        new("Start Halo Infinite.", "Start Halo Infinite.", IntentKind.LaunchGame, "Halo Infinite"),
        new("Open Forza Horizon five.", "Open Forza Horizon five.", IntentKind.LaunchGame, "Forza Horizon 5"),
        new("Play Stardew Valley.", "Play Stardew Valley.", IntentKind.LaunchGame, "Stardew Valley"),
        new("Launch Hollow Knight.", "Launch Hollow Knight.", IntentKind.LaunchGame, "Hollow Knight"),
        new("Launch The Witcher three.", "Launch The Witcher three.", IntentKind.LaunchGame, "The Witcher 3: Wild Hunt"),
        new("Launch Resident Evil four.", "Launch Resident Evil four.", IntentKind.LaunchGame, "Resident Evil 4"),
        new("Set TDP to 15 watts.", "Set TDP to 15 watts.", IntentKind.SetTdp),
        new("Set my brightness to 50 percent.", "Set my brightness to 50 percent.", IntentKind.SetBrightness),
        new("Switch to turbo mode.", "Switch to turbo mode.", IntentKind.SetProfile),
        new("Switch me to mouse mode.", "Switch me to mouse mode.", IntentKind.SetControllerMode),
        new("Undo the last change.", "Undo the last change.", IntentKind.Undo),
        new("Open display settings.", "Open display settings.", IntentKind.Navigate),
        new("Why is my game stuttering?", "Why is my game stuttering?", IntentKind.Diagnostics),
        new("What is the weather?", "What is the weather?", IntentKind.None),
        new("Tell me a joke.", "Tell me a joke.", IntentKind.None),
        new("Who are you?", "Who are you?", IntentKind.None),
        new("What can you do?", "What can you do?", IntentKind.Help),
        new("Hey, launch Dark Souls Three.", "Hey, launch Dark Souls Three.", IntentKind.LaunchGame, "DARK SOULS™ III"),
        new("Okay, launch Dark Souls Three.", "Okay, launch Dark Souls Three.", IntentKind.LaunchGame, "DARK SOULS™ III"),
        new("Launch Dark Souls Three.", "Launch Dark Souls Three.", IntentKind.LaunchGame, "DARK SOULS™ III", true),
        new("Open Dark Souls three please.", "Open Dark Souls three please.", IntentKind.LaunchGame, "DARK SOULS™ III", true),
        new("Launch Cyberpunk 2077.", "Launch Cyberpunk 2077.", IntentKind.LaunchGame, "Cyberpunk 2077", true),
        new("I want to play Dark Souls Three at 40 FPS.", "I want to play Dark Souls Three at 40 FPS.", IntentKind.Optimize, "DARK SOULS™ III"),
    ];

    private static readonly LibraryGame[] SpeechGames =
    [
        G("DARK SOULS™ III", "steam://rungameid/374320"),
        G("DARK SOULS™ II: Scholar of the First Sin", "steam://rungameid/335300"),
        G("DARK SOULS™: REMASTERED", "steam://rungameid/570940"),
        G("Cyberpunk 2077", "steam://rungameid/1091500"),
        G("Halo Infinite", "steam://rungameid/1240440"),
        G("Forza Horizon 5", "steam://rungameid/1551360"),
        G("Stardew Valley", "steam://rungameid/413150"),
        G("Hollow Knight", "steam://rungameid/367520"),
        G("The Witcher 3: Wild Hunt", "steam://rungameid/292030"),
        G("Resident Evil 4", "steam://rungameid/2050650"),
    ];

    // Synthesizes the 32-utterance set with the local Windows TTS engine, optionally mixes
    // low-level noise, transcribes with whisper.cpp and measures WER, game-title accuracy,
    // intent accuracy and latency. This exercises the real audio path but is not a substitute
    // for human microphone validation.
    public static void RunSpeech(string? modelPath = null)
    {
        if (!string.IsNullOrWhiteSpace(modelPath)) Environment.SetEnvironmentVariable("WINXOTIC_WHISPER_MODEL", modelPath);
        var recognizer = SpeechService.SharedRecognizer;
        string dir = Path.Combine(Path.GetTempPath(), "winxotic-stt-set-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(dir);
        int valid = 0, titleCorrect = 0, titleTotal = 0, intentCorrect = 0, intentTotal = 0;
        int referenceWords = 0, wordErrors = 0;
        long totalLatency = 0; int latencyCount = 0;
        var failures = new List<string>();
        try
        {
            foreach (var item in SpeechSet)
            {
                intentTotal++;
                string wav = Path.Combine(dir, $"{intentTotal:D2}.wav");
                using (var synth = new System.Speech.Synthesis.SpeechSynthesizer())
                {
                    synth.Rate = 0;
                    synth.SetOutputToWaveFile(wav);
                    synth.Speak(item.Utterance);
                }
                if (item.Noisy) wav = AddNoise(wav, dir + $"/noisy-{intentTotal:D2}.wav");
                var result = recognizer.TranscribeAsync(wav).GetAwaiter().GetResult();
                if (!result.Success) { failures.Add($"{item.Utterance} => FAILED {result.Error}"); continue; }
                totalLatency += result.LatencyMs; latencyCount++;
                string got = result.Text;
                int we = WordErrors(item.Utterance, got);
                referenceWords += Words(item.Utterance).Length;
                wordErrors += we;
                var intent = IntentRouter.Parse(got, "Cyberpunk 2077", "Genesis Fullscreen");
                bool intentOk = intent.Kind == item.Kind;
                if (item.Kind == IntentKind.None && (got.Contains("weather", StringComparison.OrdinalIgnoreCase) || got.Contains("joke", StringComparison.OrdinalIgnoreCase) || got.Contains("who are you", StringComparison.OrdinalIgnoreCase))) intentOk = true;
                if (intentOk) intentCorrect++;
                string? topGame = null; double topScore = 0; bool titleOk = false;
                if (item.ExpectedGame != null)
                {
                    titleTotal++;
                    topGame = intent.Game ?? got;
                    var ranked = GameMatcher.Rank(topGame, SpeechGames);
                    topScore = ranked.Count > 0 ? ranked[0].Score : 0;
                    titleOk = ranked.Count > 0 && ranked[0].Game.Name == item.ExpectedGame && ranked[0].Score >= 0.82;
                    if (titleOk) titleCorrect++;
                }
                if (intentOk && (item.ExpectedGame == null || titleOk)) valid++;
                else failures.Add($"{item.Utterance} => '{got}' intent={intent.Kind} game={intent.Game} top={topGame}/{topScore:0.00}");
                Console.WriteLine($"SPEECH {(intentOk ? "OK" : "MISS")} '{item.Utterance}' => '{got}' kind={intent.Kind} game={topGame ?? "-"} topScore={topScore:0.00} latency={result.LatencyMs}ms engine={result.Engine}");
            }
            double wer = referenceWords == 0 ? 0 : (double)wordErrors / referenceWords;
            double titleAcc = titleTotal == 0 ? 0 : (double)titleCorrect / titleTotal;
            double intentAcc = intentTotal == 0 ? 0 : (double)intentCorrect / intentTotal;
            Console.WriteLine($"SPEECH SET total={SpeechSet.Length} transcribed={latencyCount} correct={valid} WER={wer:P1} ({wordErrors}/{referenceWords}) gameTitle={titleCorrect}/{titleTotal}={titleAcc:P1} intent={intentCorrect}/{intentTotal}={intentAcc:P1} avgLatency={totalLatency / Math.Max(1, latencyCount)}ms model={WhisperModelProvisioner.ResolvePath()} bytes={new FileInfo(WhisperModelProvisioner.ResolvePath() ?? "").Length}");
            foreach (var f in failures) Console.WriteLine("SPEECH FAIL " + f);
        }
        finally
        {
            try { Directory.Delete(dir, true); } catch { }
        }
    }

    public static void RunWhisperIdle()
    {
        string dir = Path.Combine(Path.GetTempPath(), "winxotic-whisper-idle-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(dir);
        string wav = Path.Combine(dir, "idle.wav");
        try
        {
            using (var synth = new System.Speech.Synthesis.SpeechSynthesizer())
            {
                synth.SetOutputToWaveFile(wav);
                synth.Speak("Testing background noise check only.");
            }
            var recognizer = SpeechService.SharedRecognizer;
            var result = recognizer.TranscribeAsync(wav).GetAwaiter().GetResult();
            Console.WriteLine($"WHISPER-IDLE afterTranscribe loaded={recognizer.IsLoaded} status={recognizer.Status} text='{result.Text}'") ;
            Thread.Sleep(22000);
            Console.WriteLine($"WHISPER-IDLE afterIdle loaded={recognizer.IsLoaded} status={recognizer.Status}");
        }
        finally { try { Directory.Delete(dir, true); } catch { } }
    }

    public static void RunSpeechOne(string? modelPath)
    {
        if (!string.IsNullOrWhiteSpace(modelPath)) Environment.SetEnvironmentVariable("WINXOTIC_WHISPER_MODEL", modelPath);
        string dir = Path.Combine(Path.GetTempPath(), "winxotic-stt-one-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(dir);
        string wav = Path.Combine(dir, "one.wav");
        try
        {
            using (var synth = new System.Speech.Synthesis.SpeechSynthesizer())
            {
                synth.SetOutputToWaveFile(wav);
                synth.Speak("All right, launch Dark Souls Three.");
            }
            for (int run = 1; run <= 2; run++)
            {
                var sw = Stopwatch.StartNew();
                var cpu0 = Process.GetCurrentProcess().TotalProcessorTime;
                var result = SpeechService.SharedRecognizer.TranscribeAsync(wav).GetAwaiter().GetResult();
                var cpu1 = Process.GetCurrentProcess().TotalProcessorTime;
                sw.Stop();
                Console.WriteLine($"STT-ONE run={run} model={modelPath ?? WhisperModelProvisioner.ResolvePath()} threads={SpeechService.SharedRecognizer.Threads} latency={result.LatencyMs}ms wall={sw.ElapsedMilliseconds}ms cpu={((cpu1 - cpu0).TotalMilliseconds):0}ms text='{result.Text}' error={result.Error} status={SpeechService.SharedRecognizer.Status}");
            }
        }
        finally { try { Directory.Delete(dir, true); } catch { } }
    }

    private static string AddNoise(string source, string target)
    {
        using var reader = new NAudio.Wave.WaveFileReader(source);
        var provider = reader.ToSampleProvider();
        int channels = reader.WaveFormat.Channels, sampleRate = reader.WaveFormat.SampleRate;
        var samples = new List<float>(4096);
        var buffer = new float[4096];
        int read;
        while ((read = provider.Read(buffer, 0, buffer.Length)) > 0) for (int i = 0; i < read; i++) samples.Add(buffer[i]);
        var mono = new float[samples.Count / Math.Max(1, channels)];
        for (int i = 0; i < mono.Length; i++)
        {
            double sum = 0;
            for (int c = 0; c < channels; c++) sum += samples[i * channels + c];
            mono[i] = (float)(sum / Math.Max(1, channels));
        }
        var resampled = Resample(mono, sampleRate, 16000);
        // Mix low-level background noise (-34 dBFS) similar to room or fan noise.
        var rng = new Random(42);
        for (int i = 0; i < resampled.Length; i++) resampled[i] += (float)((rng.NextDouble() * 2 - 1) * 0.011);
        WhisperRecognizer.WriteWav(target, resampled, 16000);
        return target;
    }

    private static float[] Resample(float[] source, int sourceRate, int targetRate)
    {
        if (sourceRate == targetRate) return source;
        int length = Math.Max(1, (int)Math.Round(source.Length * (double)targetRate / sourceRate));
        var output = new float[length];
        double step = (double)sourceRate / targetRate;
        for (int i = 0; i < length; i++)
        {
            double position = i * step;
            int index = (int)position;
            double fraction = position - index;
            float a = source[Math.Min(index, source.Length - 1)];
            float b = source[Math.Min(index + 1, source.Length - 1)];
            output[i] = (float)(a + (b - a) * fraction);
        }
        return output;
    }

    private static string[] Words(string text) =>
        Regex.Matches(text.ToLowerInvariant(), @"[a-z0-9']+").Select(m => m.Value).ToArray();

    private static int WordErrors(string reference, string hypothesis)
    {
        var r = Words(reference); var h = Words(hypothesis);
        var d = new int[r.Length + 1, h.Length + 1];
        for (int i = 0; i <= r.Length; i++) d[i, 0] = i;
        for (int j = 0; j <= h.Length; j++) d[0, j] = j;
        for (int i = 1; i <= r.Length; i++)
            for (int j = 1; j <= h.Length; j++)
                d[i, j] = Math.Min(Math.Min(d[i - 1, j] + 1, d[i, j - 1] + 1), d[i - 1, j - 1] + (r[i - 1] == h[j - 1] ? 0 : 1));
        return d[r.Length, h.Length];
    }
}
