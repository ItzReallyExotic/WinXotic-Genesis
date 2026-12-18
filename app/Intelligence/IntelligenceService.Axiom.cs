using System.Text.RegularExpressions;

namespace GHelper.Intelligence;

public sealed partial class IntelligenceService
{
    private string ApplyAliases(string text)
    {
        if (!IntelligenceSettings.MemoryEnabled) return text;
        string result = text;
        foreach (var entry in Memory.All().Where(e => e.Enabled && e.Category == "alias"))
        {
            int split = entry.Text.IndexOf("=>", StringComparison.Ordinal);
            if (split <= 0) continue;
            string trigger = entry.Text[..split].Trim();
            string meaning = entry.Text[(split + 2)..].Trim();
            if (trigger.Length == 0 || meaning.Length == 0) continue;
            result = Regex.Replace(result, Regex.Escape(trigger), meaning, RegexOptions.IgnoreCase);
        }
        return result;
    }

    private async Task<ChatMessage?> TryHandleAxiomCommandAsync(string text, CancellationToken token)
    {
        string lower = text.Trim().TrimEnd('.', '!', '?').ToLowerInvariant();
        if (lower.Length == 0) return null;

        if (lower.StartsWith("when i say ") || lower.StartsWith("if i say "))
        {
            var alias = Regex.Match(text, @"^(?:when|if)\s+i\s+say\s+(.+?)\s*[,:]?\s+i\s+mean\s+(.+)$", RegexOptions.IgnoreCase);
            if (alias.Success)
            {
                string trigger = alias.Groups[1].Value.Trim().Trim('"', '\'');
                string meaning = alias.Groups[2].Value.Trim().TrimEnd('.');
                if (!IntelligenceSettings.MemoryEnabled) return Add("assistant", "Memory is disabled in Axiom settings. Enable memory first.", "memory", false);
                Memory.Remember("alias", trigger + " => " + meaning, "global", 1.0, "user");
                return Add("assistant", $"I will treat \"{trigger}\" as \"{meaning}\" from now on.", "memory", true);
            }
            if (AxiomRoutineParser.TryParse(text, out var routine, out string error) && routine != null)
            {
                if (!IntelligenceSettings.MemoryEnabled) return Add("assistant", "Memory is disabled in Axiom settings. Enable memory first.", "memory", false);
                Routines.Save(routine);
                string steps = string.Join(", ", routine.Steps.Select(AxiomRoutineStore.DescribeStep));
                return Add("assistant", $"Saved routine \"{routine.Name}\": {steps}. Say \"{routine.Name}\" to run it.", "routine", true);
            }
            return Add("assistant", error, "routine", false);
        }

        if (lower is "what have i taught you" or "what do you remember" or "show my memories" or "show memories")
        {
            var memories = Memory.All();
            string mem = memories.Count == 0 ? "I have no saved memories yet." : "Saved memories:\n" + string.Join("\n", memories.Select(e => $"- [{e.Category}] {e.Text}"));
            return Add("assistant", mem + "\n" + Routines.Describe(), "memory", false);
        }

        if (lower.StartsWith("forget everything") || lower == "clear memory" || lower == "clear all memories")
        {
            Memory.Clear();
            return Add("assistant", "I cleared all saved memories. Routines are kept until you delete them.", "memory", true);
        }

        if (lower.StartsWith("forget "))
        {
            string query = text.Substring(7).Trim().TrimEnd('.');
            if (query.Equals("that", StringComparison.OrdinalIgnoreCase) || query.Length == 0)
            {
                var last = Memory.All().OrderByDescending(e => e.Updated).FirstOrDefault();
                if (last == null) return Add("assistant", "I have no saved memory to forget.", "memory", false);
                Memory.Delete(last.Id);
                return Add("assistant", $"Forgot: {last.Text}", "memory", true);
            }
            bool removed = Memory.Forget(query);
            return Add("assistant", removed ? $"Forgot memories matching \"{query}\"." : $"I found no memory matching \"{query}\".", "memory", removed);
        }

        if (lower.StartsWith("remember that "))
        {
            if (!IntelligenceSettings.MemoryEnabled) return Add("assistant", "Memory is disabled in Axiom settings. Enable memory first.", "memory", false);
            string fact = text.Substring(14).Trim().TrimEnd('.');
            Memory.Remember("preference", fact, "global", 1.0, "user");
            return Add("assistant", $"I will remember: {fact}.", "memory", true);
        }

        if (lower is "remember this" or "remember this.")
        {
            if (!IntelligenceSettings.MemoryEnabled) return Add("assistant", "Memory is disabled in Axiom settings. Enable memory first.", "memory", false);
            string fact = Host?.TelemetrySummary() ?? "Current WinXotic configuration.";
            Memory.Remember("configuration", fact, "global", 1.0, "user");
            return Add("assistant", "I saved the current configuration to memory.", "memory", true);
        }

        if (lower.StartsWith("delete routine ") || lower.StartsWith("forget routine "))
        {
            string name = text.Substring(text.IndexOf(' ', StringComparison.Ordinal) + 1).Trim();
            name = name.Substring(name.IndexOf(' ', StringComparison.Ordinal) + 1).Trim();
            bool removed = Routines.Delete(name);
            return Add("assistant", removed ? $"Deleted routine \"{name}\"." : $"I found no routine named \"{name}\".", "routine", removed);
        }

        if (lower.Contains("what routines") || lower == "show routines" || lower == "list routines")
            return Add("assistant", Routines.Describe(), "routine", false);

        var match = Routines.Match(text);
        if (match != null) return await ExecuteRoutineAsync(match, token);
        return null;
    }

    private async Task<ChatMessage> ExecuteRoutineAsync(AxiomRoutine routine, CancellationToken token)
    {
        var host = Host!;
        IntelligenceState.Shared.SetState(IntelligenceVisualState.Executing, "Running " + routine.Name);
        var steps = new List<string>();
        bool allOk = true, allVerified = true;
        foreach (var step in routine.Steps)
        {
            token.ThrowIfCancellationRequested();
            if (!CommandExecutionGuard.EnsureAuthorized())
                return Add("assistant", "Routine cancelled because its wake activation ended.", "cancelled", false);
            ActionResult result = step.Capability switch
            {
                "set_brightness" => await host.SetBrightnessAsync(step.Number ?? 50, token),
                "set_profile" => await host.SetProfileAsync(step.Text ?? "balanced", token),
                "set_refresh_rate" => await host.SetRefreshRateAsync(step.Number ?? 60, token),
                "set_tdp" => await host.SetTdpAsync(step.Number ?? 15, token),
                "set_controller_mode" => await host.SetControllerModeAsync(step.Text ?? "auto", token),
                "navigate" => await host.NavigateAsync(step.Text ?? "library", token),
                "launch_game" => await host.LaunchGameAsync(step.Text ?? "", token),
                _ => new ActionResult(false, "Unsupported routine step: " + step.Capability, false)
            };
            steps.Add(result.Message);
            allOk &= result.Success;
            allVerified &= result.Verified;
            if (!result.Success) break;
        }
        if (allOk && allVerified) IntelligenceState.Shared.PulseSuccess("Routine done");
        else IntelligenceState.Shared.SetState(IntelligenceVisualState.Attention, allOk ? "Routine finished" : "Routine stopped");
        return Add("assistant", $"Routine \"{routine.Name}\": {string.Join(" ", steps)}", "routine", allOk && allVerified);
    }
}
