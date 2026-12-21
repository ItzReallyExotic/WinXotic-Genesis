using GHelper.Intelligence;

internal static class SecurityTests
{
    public static int Run()
    {
        int pass = 0, total = 0;
        void Check(string name, bool ok, string detail = "")
        {
            total++;
            if (ok) pass++;
            Console.WriteLine($"GUARD {(ok ? "PASS" : "FAIL")} {name} {detail}");
        }

        // Dedicated interruption command parser (never depends on the LLM).
        Check("interrupt-stop", GameMatcher.ParseInterruption("Axiom stop") == GameMatcher.InterruptionKind.Stop
            && GameMatcher.ParseInterruption("Hey Axiom, stop.") == GameMatcher.InterruptionKind.Stop
            && GameMatcher.ParseInterruption("stop") == GameMatcher.InterruptionKind.Stop);
        Check("interrupt-stop-listening", GameMatcher.ParseInterruption("Axiom stop listening") == GameMatcher.InterruptionKind.StopListening
            && GameMatcher.ParseInterruption("Hey Axiom, stop listening.") == GameMatcher.InterruptionKind.StopListening);
        Check("interrupt-sleep", GameMatcher.ParseInterruption("Axiom go to sleep") == GameMatcher.InterruptionKind.Sleep
            && GameMatcher.ParseInterruption("Hey Axiom go to sleep.") == GameMatcher.InterruptionKind.Sleep);
        Check("interrupt-ordinary-speech", GameMatcher.ParseInterruption("Launch Dark Souls 3")
            == GameMatcher.InterruptionKind.None
            && GameMatcher.ParseInterruption("Yeah, it's doing that right now.")
            == GameMatcher.InterruptionKind.None);

        // Explicit runtime states exist with the required names.
        var names = Enum.GetNames<RuntimeState>();
        string required = "MUTED,STANDBY,LISTENING,PROCESSING,RESPONDING,INTERRUPTED";
        Check("runtime-states", required.Split(',').All(names.Contains), string.Join(",", names));
        Check("visual-muted-state", Enum.IsDefined(typeof(IntelligenceVisualState), IntelligenceVisualState.Muted));

        // Activation minted by wake, required by voice turns, invalidated on interruption.
        CommandExecutionGuard.Invalidate();
        var activation = CommandExecutionGuard.Arm(5000);
        Check("activation-valid-after-wake", CommandExecutionGuard.IsValid(activation) && CommandExecutionGuard.EnsureAuthorized());
        bool authorizedInVoiceTurn;
        using (CommandExecutionGuard.Enter(activation))
        {
            authorizedInVoiceTurn = CommandExecutionGuard.IsVoiceOriginated && CommandExecutionGuard.EnsureAuthorized();
        }
        Check("activation-authorized-in-voice-turn", authorizedInVoiceTurn);
        CommandExecutionGuard.Invalidate();
        bool rejectedAfterInterrupt;
        using (CommandExecutionGuard.Enter(activation))
            rejectedAfterInterrupt = !CommandExecutionGuard.EnsureAuthorized();
        Check("activation-rejected-after-interrupt", rejectedAfterInterrupt && !CommandExecutionGuard.IsValid(activation));
        var expiring = CommandExecutionGuard.Arm(15);
        Thread.Sleep(45);
        bool rejectedAfterExpiry;
        using (CommandExecutionGuard.Enter(expiring))
            rejectedAfterExpiry = !CommandExecutionGuard.EnsureAuthorized();
        Check("activation-rejected-after-expiry", rejectedAfterExpiry && !CommandExecutionGuard.IsValid(expiring));
        Check("expired-cannot-advance", CommandExecutionGuard.Advance(expiring, 30000) == null);
        var capture = CommandExecutionGuard.Arm(100);
        var processing = CommandExecutionGuard.Advance(capture, 30000);
        Thread.Sleep(130);
        Check("captured-before-deadline-survives-inference", CommandExecutionGuard.IsValid(processing));
        Check("capture-consumed-once", CommandExecutionGuard.Advance(capture, 30000) == null);
        CommandExecutionGuard.Invalidate();
        Check("stop-during-inference-blocks-execution", CommandExecutionGuard.Advance(processing!, 30000) == null);
        Check("typed-ui-turn-allowed-without-voice-activation", CommandExecutionGuard.EnsureAuthorized());
        CommandExecutionGuard.Invalidate();

        Console.WriteLine($"GUARD TOTAL {pass}/{total}");
        return total - pass;
    }
}
