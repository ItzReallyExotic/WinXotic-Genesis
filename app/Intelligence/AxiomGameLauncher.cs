using GHelper.Library;

namespace GHelper.Intelligence;

// Game resolution and launching from the installed WinXotic library. Shared by the WinXotic
// interface host and the independent Axiom background agent so voice launches behave the
// same with or without the WinXotic window open.
public static class AxiomGameLauncher
{
    public static async Task<ActionResult> LaunchAsync(string game, CancellationToken token)
    {
        string wanted = (game ?? "").Trim();
        if (wanted.Length == 0) return new ActionResult(false, "Tell me which game to launch.", false);
        if (!CommandExecutionGuard.EnsureAuthorized())
            return new ActionResult(false, "That launch was cancelled because its wake activation ended.", false, "cancelled");
        var library = new GameLibrary();
        var games = await Task.Run(() => library.Games().ToArray(), token).ConfigureAwait(false);
        var ranked = GameMatcher.Rank(wanted, games, 4);
        if (ranked.Count == 0 || ranked[0].Score < 0.42)
            return new ActionResult(false, $"I could not find '{wanted}' in your WinXotic library. Check the name, or open the library to see your games.", false);
        var top = ranked[0];
        int exactCount = ranked.Count(c => c.Reason == "exact" && c.Score >= 0.999);
        bool exactUnique = top.Reason == "exact" && top.Score >= 0.999 && exactCount == 1;
        bool secondClose = !exactUnique && ranked.Count > 1 && ranked[1].Score >= 0.62 && top.Score - ranked[1].Score < 0.15;
        bool confident = exactUnique || (top.Score >= 0.82 && !secondClose);
        if (!confident)
        {
            // Never execute an uncertain match. Offer the best title and wait for a yes.
            string options = ranked.Count > 1 && ranked[1].Score >= 0.62
                ? $" Or maybe {ranked[1].Game.Name}?"
                : "";
            string message = $"Did you mean {top.Game.Name}?{options}";
            Logger.WriteLine($"Launch match uncertain for '{wanted}': top='{top.Game.Name}' score={top.Score:0.00} reason={top.Reason} exactCount={exactCount} secondClose={secondClose}");
            return new ActionResult(false, message, false, "confirm:" + top.Game.Name);
        }
        Logger.WriteLine($"Launch match resolved for '{wanted}': '{top.Game.Name}' score={top.Score:0.00} reason={top.Reason} exactUnique={exactUnique}");
        var target = top.Game;
        var actions = LibraryLauncher.Actions(target);
        if (actions.Count == 0) return new ActionResult(false, $"{target.Name} has no launch action.", false);
        try
        {
            // Final check immediately before the side effect; cancelled or expired voice turns
            // must never start a game later.
            token.ThrowIfCancellationRequested();
            if (!CommandExecutionGuard.EnsureAuthorized())
                return new ActionResult(false, "That launch was cancelled because its wake activation ended.", false, "cancelled");
            var action = actions[0];
            var process = LibraryLauncher.Start(action);
            var (started, verified, processName) = await GameLaunchVerifier.VerifyAsync(target, action, process, token).ConfigureAwait(false);
            Logger.WriteLine($"Launch '{target.Name}' requested: started={started} verified={verified} process={processName ?? "none"} action={action.Kind}");
            if (!started)
                return new ActionResult(false, $"I could not start {target.Name}.", false);
            if (verified)
                return new ActionResult(true, $"You got it. Launching {target.Name}.", true);
            return new ActionResult(true, $"I sent the launch request for {target.Name}. I could not confirm the game process yet, so check the screen.", false);
        }
        catch (Exception ex)
        {
            Logger.WriteLine("Launch failed: " + ex.Message);
            return new ActionResult(false, $"I could not launch {target.Name}: {ex.Message}", false);
        }
    }

    public static async Task<GameSuggestion?> SuggestAsync(string text, CancellationToken token)
    {
        string wanted = (text ?? "").Trim();
        if (wanted.Length < 3) return null;
        var library = new GameLibrary();
        var games = await Task.Run(() => library.Games().ToArray(), token).ConfigureAwait(false);
        var ranked = GameMatcher.Rank(wanted, games, 3);
        if (ranked.Count == 0 || ranked[0].Score < 0.42) return null;
        var top = ranked[0];
        int exactCount = ranked.Count(c => c.Reason == "exact" && c.Score >= 0.999);
        bool exactUnique = top.Reason == "exact" && top.Score >= 0.999 && exactCount == 1;
        bool secondClose = ranked.Count > 1 && ranked[1].Score >= 0.62 && top.Score - ranked[1].Score < 0.15;
        bool confident = exactUnique || (top.Score >= 0.95 && !secondClose);
        string message = $"Did you mean {top.Game.Name}?";
        Logger.WriteLine($"Game suggestion for '{wanted}': '{top.Game.Name}' score={top.Score:0.00} reason={top.Reason}");
        return new GameSuggestion(top.Game.Name, message, confident);
    }
}
