using System.IO;
using GHelper.Intelligence;

internal sealed class FakeHost : IIntelligenceHost
{
    public string HubName => "Genesis Fullscreen";
    public string? SelectedGame => "Cyberpunk 2077";
    public int Tdp; public string? Profile; public int Brightness; public string? ControllerMode; public int Refresh;
    public string? Navigated; public string? Launched; public string? TrailerGame; public string? TrailerSource;
    public string? DiagnosticsTopic; public bool UndoCalled; public bool Applied; public OptimizationPlan? AppliedPlan;
    public int Calls;
    public int Suggestions;
    public Task<GameSuggestion?> SuggestGameAsync(string text, CancellationToken token)
    {
        Suggestions++;
        return Task.FromResult<GameSuggestion?>(new GameSuggestion("Portal 2", "Launch Portal 2?", false));
    }

    public Task<ActionResult> NavigateAsync(string destination, CancellationToken token) { Calls++; Navigated = destination; return Task.FromResult(new ActionResult(true, $"Opened {destination}.", true)); }
    public Task<ActionResult> LaunchGameAsync(string game, CancellationToken token) { Calls++; if (game == "porthole") return Task.FromResult(new ActionResult(false, "Launch Portal 2?", false, "confirm:Portal 2")); Launched = game; return Task.FromResult(new ActionResult(true, $"Launched {game}.", true)); }
    public Task<ActionResult> SetTdpAsync(int watts, CancellationToken token) { Calls++; Tdp = watts; return Task.FromResult(new ActionResult(true, $"TDP set to {watts}W and read back.", true)); }
    public Task<ActionResult> SetProfileAsync(string profile, CancellationToken token) { Calls++; Profile = profile; return Task.FromResult(new ActionResult(true, $"Profile set to {profile}.", true)); }
    public Task<ActionResult> SetBrightnessAsync(int percent, CancellationToken token) { Calls++; Brightness = percent; return Task.FromResult(new ActionResult(true, $"Brightness set to {percent}%.", true)); }
    public Task<ActionResult> SetControllerModeAsync(string mode, CancellationToken token) { Calls++; ControllerMode = mode; return Task.FromResult(new ActionResult(true, $"Controller mode set to {mode}.", true)); }
    public Task<ActionResult> SetRefreshRateAsync(int hz, CancellationToken token) { Calls++; Refresh = hz; return Task.FromResult(new ActionResult(true, $"Refresh rate set to {hz} Hz.", true)); }
    public Task<ActionResult> ImportTrailerAsync(string game, string source, CancellationToken token) { Calls++; TrailerGame = game; TrailerSource = source; return Task.FromResult(new ActionResult(true, $"Imported {source} trailer for {game}.", true)); }
    public Task<ActionResult> RunDiagnosticsAsync(string topic, CancellationToken token) { Calls++; DiagnosticsTopic = topic; return Task.FromResult(new ActionResult(true, "Measured telemetry: CPU 18W, GPU 22W, battery 84%. No stutter source confirmed in logs.", true)); }
    public Task<ActionResult> ApplyOptimizationAsync(OptimizationPlan plan, CancellationToken token) { Calls++; Applied = true; AppliedPlan = plan; return Task.FromResult(new ActionResult(true, $"Applied {plan.RecommendedTdpWatts}W plan for {plan.Game}.", true)); }
    public Task<ActionResult> UndoAsync(CancellationToken token) { Calls++; UndoCalled = true; return Task.FromResult(new ActionResult(true, "Restored previous configuration.", true)); }
    public string TelemetrySummary() => "CPU 18W, GPU 22W, battery 84%, AC connected.";
}

internal static class ServiceTests
{
    public static void Run()
    {
        if (AppConfig.Get("genesis_fixture", 0) != 1 || AxiomBridge.RemoteActive)
            throw new InvalidOperationException("Requires disposable local config and isolated host");
        string dataDir = Path.Combine(Path.GetTempPath(), "genesis-service-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(dataDir);
        try
        {
            using var svc = new IntelligenceService(dataDir);
            var host = new FakeHost();
            svc.AttachHost(host);
            svc.ClearHistory(); svc.ClearProfiles(); svc.Memory.Clear(); svc.Routines.Clear();
            int pass = 0, total = 0;
            void Check(string name, bool ok, string detail = "")
            {
                total++; if (ok) pass++;
                Console.WriteLine($"SERVICE {(ok ? "PASS" : "FAIL")} {name} {detail}");
            }
            async Task<ChatMessage> Ask(string text) => await svc.AskAsync(text, speak: false);

            var privatePath = Path.Combine(dataDir,"conversation-only");
            using (var session = new IntelligenceService(privatePath) { ConversationOnly=true })
            {
                session.AttachHost(host);
                var blocked = session.AskAsync("Set TDP to 15W", speak:false).GetAwaiter().GetResult();
                Check("voice-check-no-action", !blocked.Verified && !session.HasPendingConfirmation && host.Tdp == 0);
            }
            using (var reopened = new IntelligenceService(privatePath))
            {
                reopened.AttachHost(host);
                Check("voice-check-no-history", reopened.History.Count == 0);
            }
            var r = Ask("Set TDP to 15W").GetAwaiter().GetResult();
            Check("tdp-pending", svc.HasPendingConfirmation && host.Tdp == 0 && !r.Verified);
            Ask("Cancel").GetAwaiter().GetResult();
            Check("tdp-cancel", !svc.HasPendingConfirmation && host.Tdp == 0);
            Ask("Set TDP to 15W").GetAwaiter().GetResult();
            r = Ask("Yes").GetAwaiter().GetResult();
            Check("tdp", host.Tdp == 15 && r.Verified, $"tdp={host.Tdp} verified={r.Verified} msg={r.Text}");
            r = Ask("Switch me to mouse mode.").GetAwaiter().GetResult();
            Check("controller", host.ControllerMode == "mouse" && r.Verified, $"mode={host.ControllerMode}");
            r = Ask("Set my brightness to 50 percent.").GetAwaiter().GetResult();
            Check("brightness", host.Brightness == 50 && r.Verified, $"brightness={host.Brightness}");
            r = Ask("Open my game library.").GetAwaiter().GetResult();
            Check("navigate", host.Navigated == "library" && r.Verified, $"nav={host.Navigated}");
            r = Ask("Launch Cyberpunk.").GetAwaiter().GetResult();
            Check("launch", string.Equals(host.Launched, "Cyberpunk", StringComparison.OrdinalIgnoreCase) && r.Verified, $"launched={host.Launched}");
            r = Ask("Import the Steam trailer for this game.").GetAwaiter().GetResult();
            Check("trailer", host.TrailerGame == "Cyberpunk 2077" && host.TrailerSource == "steam" && r.Verified, $"game={host.TrailerGame} src={host.TrailerSource}");
            r = Ask("Why is my game stuttering?").GetAwaiter().GetResult();
            Check("diagnostics", host.DiagnosticsTopic != null && r.Verified, $"topic={host.DiagnosticsTopic}");
            r = Ask("Optimize Cyberpunk for 40 FPS.").GetAwaiter().GetResult();
            Check("optimize-plan", svc.PendingPlan != null && !host.Applied && svc.PendingPlan.TargetFps == 40, $"plan={svc.PendingPlan?.Summary}");
            var approved = svc.ApprovePendingAsync(speak: false).GetAwaiter().GetResult();
            Check("optimize-approve", host.Applied && approved != null && approved.Verified, $"applied={host.Applied} msg={approved?.Text}");
            r = Ask("Undo the last change.").GetAwaiter().GetResult();
            Check("undo", host.UndoCalled && r.Verified, $"undo={host.UndoCalled}");
            int before = svc.Profiles.Count;
            r = Ask("Remember these settings for next time.").GetAwaiter().GetResult();
            Check("remember", svc.Profiles.Count > before && r.Verified, $"profiles={svc.Profiles.Count}");
            int callsBefore = host.Calls;
            r = Ask("Make it rain in my library.").GetAwaiter().GetResult();
            Check("atmosphere-rain-dispatch", host.Calls == callsBefore + 1 && r.Verified &&
                host.Navigated?.TrimEnd('.') == "atmosphere/make it rain in my library", $"msg={r.Text}");
            r = Ask("Help me understand this screen.").GetAwaiter().GetResult();
            Check("help-current", r.Text.Contains("Genesis Fullscreen", StringComparison.OrdinalIgnoreCase), $"msg={r.Text}");
            r = Ask("Hello.").GetAwaiter().GetResult();
            Check("greeting", r.Text.Contains("Axiom Intelligence", StringComparison.OrdinalIgnoreCase), $"msg={r.Text}");
            r = Ask("Where do I change my TDP?").GetAwaiter().GetResult();
            Check("navigate-tdp", host.Navigated == "performance" && r.Verified, $"nav={host.Navigated}");
            r = Ask("Report my battery percentage and current TDP.").GetAwaiter().GetResult();
            Check("telemetry-report", r.Verified && r.Text.Contains("battery 84%", StringComparison.OrdinalIgnoreCase) && r.Text.Contains("CPU 18W", StringComparison.OrdinalIgnoreCase), $"msg={r.Text}");
            r = Ask("Set refresh rate to 60 Hz.").GetAwaiter().GetResult();
            Check("refresh-rate", host.Refresh == 60 && r.Verified, $"refresh={host.Refresh} msg={r.Text}");

            r = Ask("Remember that I prefer 60 FPS over maximum graphics.").GetAwaiter().GetResult();
            Check("memory-remember", svc.Memory.All().Any(m => m.Text.Contains("60 FPS", StringComparison.OrdinalIgnoreCase)) && r.Verified, $"count={svc.Memory.Count}");
            r = Ask("What have I taught you?").GetAwaiter().GetResult();
            Check("memory-list", r.Text.Contains("60 FPS", StringComparison.OrdinalIgnoreCase), $"msg={r.Text}");
            r = Ask("When I say PlayStation, I mean Remote Play.").GetAwaiter().GetResult();
            Check("memory-alias", svc.Memory.All().Any(m => m.Category == "alias" && m.Text.Contains("PlayStation", StringComparison.OrdinalIgnoreCase)), $"count={svc.Memory.Count}");
            r = Ask("When I say bedtime mode, lower brightness to 20 percent, enable silent mode and set the refresh rate to 60 Hz.").GetAwaiter().GetResult();
            Check("routine-create", svc.Routines.All().Any(x => x.Name == "bedtime mode") && r.Verified, $"routines={svc.Routines.Count} msg={r.Text}");
            r = Ask("bedtime mode").GetAwaiter().GetResult();
            Check("routine-pending", svc.HasPendingConfirmation && !r.Verified);
            r = Ask("Yes").GetAwaiter().GetResult();
            Check("routine-run", host.Brightness == 20 && host.Profile == "silent" && host.Refresh == 60 && r.Verified, $"brightness={host.Brightness} profile={host.Profile} refresh={host.Refresh}");
            string export = Path.Combine(Path.GetTempPath(), "axiom-memory-" + Guid.NewGuid().ToString("N") + ".axiom");
            svc.Memory.ExportEncrypted(export);
            int beforeImport = svc.Memory.Count;
            svc.Memory.Clear();
            int imported = svc.Memory.ImportEncrypted(export);
            Check("memory-export-import", imported == beforeImport && svc.Memory.Count == beforeImport, $"before={beforeImport} imported={imported}");
            try { File.Delete(export); } catch { }
            r = Ask("Forget that.").GetAwaiter().GetResult();
            Check("memory-pending", svc.HasPendingConfirmation && !r.Verified);
            r = Ask("Yes").GetAwaiter().GetResult();
            Check("memory-forget", r.Verified, $"count={svc.Memory.Count}");
            Ask("Remember my project is Paper Kite.").GetAwaiter().GetResult();
            Ask("Remember our inside joke is pocket comet.").GetAwaiter().GetResult();
            Ask("Actually, my project is Harbor Light.").GetAwaiter().GetResult();
            Ask("Actually, our inside joke is velvet meteor.").GetAwaiter().GetResult();
            r = Ask("What is my project called?").GetAwaiter().GetResult();
            Check("project-correction", r.Text == "Harbor Light" &&
                svc.Memory.All().Count(x => x.Scope == "profile:project") == 1, r.Text);
            r = Ask("What's our inside joke?").GetAwaiter().GetResult();
            Check("joke-correction", r.Text == "velvet meteor", r.Text);
            var joke = svc.Memory.All().FirstOrDefault(x => x.Scope == "profile:joke");
            if (joke != null) svc.Memory.Delete(joke.Id);
            r = Ask("What's our inside joke?").GetAwaiter().GetResult();
            Check("joke-forgotten", r.Text == "I don't have that saved.", r.Text);

            var a = new AxiomMemoryStore(Path.Combine(dataDir, "device-a"));
            var b = new AxiomMemoryStore(Path.Combine(dataDir, "device-b"));
            var other = new AxiomMemoryStore(Path.Combine(dataDir, "device-b"));
            a.Remember("preference", "Test project Gale", "profile:project");
            a.Remember("alias", "Test alias => something");
            a.SetEnabled(a.Remember("preference", "Inactive record").Id, false);
            string transfer = Path.Combine(dataDir,"test.axmem");
            string phrase = Guid.NewGuid().ToString();
            a.ExportPortable(transfer, phrase);
            Check("no-cleartext-in-archive", !System.Text.Encoding.UTF8.GetString(File.ReadAllBytes(transfer)).Contains("Gale"));
            bool wrong = false;
            try { b.ImportPortable(transfer, phrase + "x"); }
            catch (System.Security.Cryptography.CryptographicException) { wrong = true; }
            Check("wrong-passphrase-no-write", wrong && b.Count == 0);
            Check("portable-active-only", b.ImportPortable(transfer, phrase) == 1 && b.ImportPortable(transfer, phrase) == 0);
            Check("portable-reopen", new AxiomMemoryStore(Path.Combine(dataDir, "device-b")).All().Single().Text == "Test project Gale");
            Check("portable-other-reader", other.All().Single().Text == "Test project Gale");
            byte[] changed = File.ReadAllBytes(transfer);
            changed[^1] ^= 1;
            File.WriteAllBytes(transfer, changed);
            bool damaged = false;
            try { b.ImportPortable(transfer, phrase); }
            catch (System.Security.Cryptography.CryptographicException) { damaged = true; }
            Check("damaged-archive-no-write", damaged && b.Count == 1);
            var target = other.All().Single();
            Check("portable-correction", other.Correct(target.Id, "Updated Gale") && b.All().Single().Text == "Updated Gale");
            Check("portable-disable", b.SetEnabled(target.Id, false) && other.Search("Gale").Count == 0);
            Check("portable-delete", b.Delete(target.Id) && other.Count == 0);
            int prior = svc.Memory.Count;
            var privateReply = Ask("Remember my password is example-fixture-only").GetAwaiter().GetResult();
            Check("credential-excluded", privateReply.Action == "privacy" && svc.Memory.Count == prior &&
                !svc.History.Any(m => m.Text.Contains("example-fixture-only")));
            // Expired voice activation must be rejected before any host action.
            CommandExecutionGuard.Invalidate();
            var expired = CommandExecutionGuard.Arm(1);
            Thread.Sleep(30);
            int callsBeforeExpired = host.Calls;
            int tdpBeforeExpired = host.Tdp;
            r = svc.AskAsync("Set TDP to 12W", speak: false, default, expired).GetAwaiter().GetResult();
            Check("expired-activation-rejected", host.Calls == callsBeforeExpired && host.Tdp == tdpBeforeExpired && r.Text.Contains("expired", StringComparison.OrdinalIgnoreCase), $"msg={r.Text}");

            // A valid unexpired activation allows the voice-originated command.
            var validActivation = CommandExecutionGuard.Arm(5000);
            r = svc.AskAsync("Set TDP to 13W", speak: false, default, validActivation).GetAwaiter().GetResult();
            Check("valid-activation-needs-confirmation", svc.HasPendingConfirmation && !r.Verified && host.Tdp != 13);
            var nextActivation = CommandExecutionGuard.Arm(5000);
            r = svc.AskAsync("Yes", speak: false, default, nextActivation).GetAwaiter().GetResult();
            Check("valid-activation-allows-voice-command", host.Tdp == 13 && r.Verified, $"tdp={host.Tdp} msg={r.Text}");
            CommandExecutionGuard.Invalidate();

            // Disabled mode must not call host
            IntelligenceSettings.Enabled = false;
            int c2 = host.Calls;
            r = Ask("Set TDP to 20W").GetAwaiter().GetResult();
            Check("disabled", host.Calls == c2 && r.Text.Contains("disabled", StringComparison.OrdinalIgnoreCase), $"msg={r.Text}");
            IntelligenceSettings.Enabled = true;

            int beforeQuestions = host.Calls;
            foreach (var question in new[] { "How do I switch to mouse mode?", "What time is it?",
                "Don't launch Portal 2.", "Should I set brightness to 75 percent?", "Launch Portal 2 or play Terraria." })
                Ask(question).GetAwaiter().GetResult();
            Check("no-side-effects-on-questions", host.Calls == beforeQuestions);
            svc.Llm.Suspend = true;
            Ask("Tell me a story about Portal 2.").GetAwaiter().GetResult();
            Check("no-game-suggestions-for-conversation", host.Suggestions == 0 && host.Calls == beforeQuestions);
            Ask("Launch porthole").GetAwaiter().GetResult();
            Check("fuzzy-launch-asks", svc.HasPendingConfirmation);
            Ask("What time is it?").GetAwaiter().GetResult();
            Check("question-clears-game-prompt", !svc.HasPendingConfirmation && host.Calls == beforeQuestions + 1);
            Ask("Launch porthole").GetAwaiter().GetResult();
            Ask("Yes").GetAwaiter().GetResult();
            Check("confirm-exact-game-once", !svc.HasPendingConfirmation && host.Launched == "Portal 2" && host.Calls == beforeQuestions + 3);
            Check("explicit-conversation-key", IntelligenceService.RequestsConversation("Start a conversation.")
                && IntelligenceService.RequestsConversation("Yes. Start a conversation.")
                && IntelligenceService.RequestsConversation("Please start a conversation.")
                && !IntelligenceService.RequestsConversation("How do I start a conversation?")
                && !IntelligenceService.RequestsConversation("Do not start a conversation."));
            Check("ordinary-wake-default", !svc.Continuous);
            const System.Reflection.BindingFlags flags = System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance;
            var generation = typeof(IntelligenceService).GetField("stopGeneration", flags)!;
            var continuous = typeof(IntelligenceService).GetField("continuousGeneration", flags)!;
            void SeedSession() => continuous.SetValue(svc, generation.GetValue(svc));
            SeedSession();
            var chat = typeof(IntelligenceService).GetField("chatOnlyGeneration", flags)!;
            chat.SetValue(svc, generation.GetValue(svc));
            int beforeChat = host.Calls;
            var restricted = svc.AskAsync("Set TDP to 15 watts", false, default, CommandExecutionGuard.Arm()).GetAwaiter().GetResult();
            Check("chat-followup-cannot-change-hardware", restricted.Action == "wake required" && host.Calls == beforeChat);
            CommandExecutionGuard.Invalidate();
            svc.EndForGame();
            Check("game-ends-session", !svc.Continuous);
            var processing = typeof(IntelligenceService).GetField("processing", flags)!;
            var launch = CommandExecutionGuard.Arm();
            SeedSession();
            processing.SetValue(svc, 1);
            svc.EndForGame(fromAxiom: true);
            Check("agent-launch-keeps-verification", !svc.Continuous && CommandExecutionGuard.IsValid(launch));
            processing.SetValue(svc, 0);
            CommandExecutionGuard.Invalidate();
            SeedSession();
            svc.PriorityInterrupt("fixture");
            Check("stop-ends-session", !svc.Continuous);
            SeedSession();
            svc.OnInterfaceClosed();
            Check("interface-ends-session", !svc.Continuous);
            // History persistence
            IntelligenceSettings.MemoryEnabled = true;
            IntelligenceSettings.LearnPreferences = true;
            Ask("My name is River.").GetAwaiter().GetResult();
            Ask("My name is Brook.").GetAwaiter().GetResult();
            Ask("My favorite color is violet.").GetAwaiter().GetResult();
            Ask("I prefer quiet games.").GetAwaiter().GetResult();
            Check("profile-correction", Ask("What's my name?").Result.Text.Contains("Brook") && !svc.Memory.All().Any(m => m.Text.Contains("River")));
            Check("preference-recall", Ask("What do I prefer?").Result.Text.Contains("quiet games"));
            Check("restart-favorite", new AxiomMemoryStore(dataDir).All().Any(m => m.Text.Contains("violet")));
            Ask("Forget my favorite color").GetAwaiter().GetResult();
            Check("pending-delete-my-favorite-color", svc.HasPendingConfirmation);
            Ask("Yes").GetAwaiter().GetResult();
            Check("forget-favorite", !Ask("What is my favorite color?").Result.Text.Contains("violet"));
            int count = svc.Memory.Count;
            Ask("Remember that my password is fixture").GetAwaiter().GetResult();
            Check("no-secret-in-profile", svc.Memory.Count == count);
            IntelligenceSettings.LearnPreferences = false;
            Ask("My name is Morgan").GetAwaiter().GetResult();
            Check("learning-off", Ask("What is my name?").Result.Text.Contains("Brook"));
            Ask("Remember the project topic is lunar maps").GetAwaiter().GetResult();
            Check("explicit-topic", new AxiomMemoryStore(dataDir).All().Any(m => m.Text.Contains("lunar maps")));
            Ask("Forget my name").GetAwaiter().GetResult();
            Check("pending-delete-my-name", svc.HasPendingConfirmation);
            Ask("Yes").GetAwaiter().GetResult();
            Check("forget-name", !Ask("What is my name?").Result.Text.Contains("Brook"));
            string ack = Path.Combine(dataDir, "ack.wav");
            string[] cacheArgs = ["wake-ack-cache", "0", "", "0", Path.Combine(dataDir, "fallback.wav"), ack, "conversation"];
            var notice = ack + ".conversation-v1.dat";
            Check("notice-cache", SpeechService.GenerateWakeAckCache(cacheArgs) == 0 && File.Exists(notice)
                && AxiomDpapi.Unprotect(File.ReadAllBytes(notice)).Length > 44);
            var stamp = File.GetLastWriteTimeUtc(notice);
            Check("notice-reused", SpeechService.GenerateWakeAckCache(cacheArgs) == 0 && File.GetLastWriteTimeUtc(notice) == stamp);
            string hist = Path.Combine(dataDir, "history.dat");
            bool histExists = File.Exists(hist) && !File.ReadAllText(hist).Contains("Brook") && System.Text.Encoding.UTF8.GetString(AxiomDpapi.Unprotect(File.ReadAllBytes(hist))).Contains("Brook");
            Check("history-persisted", histExists, hist);

            Console.WriteLine($"SERVICE TOTAL {pass}/{total}"); if (pass != total) Environment.ExitCode = 1;
        }
        finally
        {
            try { if (Directory.Exists(dataDir)) Directory.Delete(dataDir, true); } catch { }
        }
    }
}
