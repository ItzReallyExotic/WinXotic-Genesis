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

    private ChatMessage? TryHandleAxiomCommand(string text)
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
            if (!IntelligenceSettings.MemoryEnabled) return Add("assistant", "Memory is disabled.", "memory", false);
            var memories = Memory.All().Where(e => e.Enabled).ToList();
            string mem = memories.Count == 0 ? "I have no saved memories yet." : "Saved memories:\n" + string.Join("\n", memories.Select(e => $"- [{e.Category}] {e.Text}"));
            return Add("assistant", mem + "\n" + Routines.Describe(), "memory", false);
        }

        if (lower.StartsWith("forget everything") || lower == "clear memory" || lower == "clear all memories")
        {
            return Add("assistant", "To confirm deletion, choose Clear memory in Axiom settings.", "memory", false);
        }

        if (lower.StartsWith("forget ") && !lower.StartsWith("forget routine "))
        {
            string query = text.Substring(7).Trim().TrimEnd('.');
            if (query.Equals("that", StringComparison.OrdinalIgnoreCase) || query.Length == 0)
            {
                var last = Memory.All().OrderByDescending(e => e.Updated).FirstOrDefault();
                if (last == null) return Add("assistant", "I have no saved memory to forget.", "memory", false);
                return ConfirmRemoval([last]);
            }
            var name = query.Equals("my name", StringComparison.OrdinalIgnoreCase)
                ? Memory.All().FirstOrDefault(m => m.Scope == "profile:name") : null;
            var matches = name != null ? new[]{name} : Memory.All().Where(e =>
                e.Text.Contains(query, StringComparison.OrdinalIgnoreCase) || e.Category.Contains(query, StringComparison.OrdinalIgnoreCase)).ToArray();
            if(matches.Length > 0) return ConfirmRemoval(matches);
            return Add("assistant", "I found no matching memory.", "memory", false);
        }

        if (IntelligenceSettings.MemoryEnabled)
        {
            var field = Regex.Match(text.Trim().TrimEnd('.', '!'),
                @"^(?:(remember(?: that)?|actually,?|correction:?)\s+)?(?:my (?:current )?project(?: name)? (?:is(?: (?:called|named))?|is now)|our inside joke is|my (?:usual )?gaming role is)\s+(?:now )?([\p{L}\p{N}][\p{L}\p{N} '\-]{0,79})$",
                RegexOptions.IgnoreCase, TimeSpan.FromMilliseconds(40));
            if (field.Success && !AxiomMemoryStore.Sensitive(text) &&
                !Regex.IsMatch(lower, @"\b(not|unless|maybe|if|never|secret|token|instead|or|password|pin|might)\b"))
            {
                string category = lower.Contains("inside joke is ") ? "joke" : lower.Contains("gaming role is ") ? "role" : "project";
                string scope = "profile:" + category;
                bool explicitRequest = lower.StartsWith("remember ");
                bool correcting = lower.StartsWith("actually") || lower.StartsWith("correction");
                var existing = Memory.All().FirstOrDefault(e => e.Scope == scope);
                if (explicitRequest || (existing?.Enabled != false && (IntelligenceSettings.LearnPreferences || (correcting && existing != null))))
                {
                    string value = field.Groups[2].Value.Trim();
                    Memory.Remember(category, value, scope, 1, correcting ? "user correction" : "user statement");
                    if (explicitRequest || correcting)
                        return Add("assistant", $"I've saved {value} as your {category}.", "memory", true);
                }
            }
            string? requestedField = lower switch
            {
                "what is my project called" or "what's my project called" or "what is my project name" or "what's my project name" => "project",
                "what is our inside joke" or "what's our inside joke" => "joke",
                "what is my gaming role" or "what's my gaming role" => "role",
                _ => null
            };
            if (requestedField != null)
            {
                var record = Memory.All().FirstOrDefault(e => e.Enabled && e.Scope == "profile:" + requestedField);
                return Add("assistant", record == null ? "I don't have that saved." : record.Text, "memory", false);
            }
            var recall = Regex.Match(lower, @"^(?:what is|what's|whats) my (name|favou?rite [a-z ]{1,32})$");
            if (recall.Success || lower is "what do i prefer" or "what do i like")
            {
                string key = recall.Success ? recall.Groups[1].Value.Replace("favourite", "favorite") : lower[10..];
                var facts = Memory.All().Where(e => e.Enabled && e.Scope == "profile:" + key)
                    .OrderByDescending(e => e.Updated).Take(3).Select(e => e.Text).ToArray();
                return Add("assistant", facts.Length == 0 ? "I don't have that saved." :
                    "You told me, " + string.Join(". ", facts) + ".", "memory", false);
            }
            if (IntelligenceSettings.LearnPreferences && text.Length is > 10 and <= 240 &&
                !Regex.IsMatch(lower, @"\b(maybe|might|unless|if|not|never|instead|password|pin|secret|token)\b") &&
                !text.Contains('?') && !AxiomMemoryStore.Sensitive(text))
            {
                string? category = lower switch
                {
                    _ when Regex.IsMatch(lower, @"^i (?:finally )?(?:beat|finished|completed|unlocked) ") => "milestone",

                    _ => null
                };
                if (category != null) Memory.Remember(category, text.Trim(), "episode", 0.95, "user statement");
            }
            bool explicitSave = lower.StartsWith("remember ") && lower != "remember this"
                && !Regex.IsMatch(lower, @"^remember (?:(?:the|these|my|this) settings|this (?:configuration|profile))\b");
            string trimmed = text.Trim().TrimEnd('.', '!');
            int offset = lower.StartsWith("remember that ") ? 14 : explicitSave ? 9 : 0;
            if (offset >= trimmed.Length) return Add("assistant", "What should I remember?", "memory", false);
            string fact = trimmed[offset..];
            var profile = Regex.Match(fact, @"^(?:my (name|favou?rite [a-z ]{1,32}) is |(call me) |i (prefer|like|love) )([^?!;\r\n.]{1,96})$", RegexOptions.IgnoreCase);
            if (explicitSave || (IntelligenceSettings.LearnPreferences && profile.Success))
            {
                if (fact.Length > 500 || fact.Contains('?') || Regex.IsMatch(fact, @"\b(password|passcode|secret|token|api key|pin|credit card|social security|unless|then)\b", RegexOptions.IgnoreCase))
                    return Add("assistant", "I didn't save that to memory.", "memory", false);
                if (!explicitSave && Regex.IsMatch(fact, @"\b(if|or|instead|not|maybe|would|should)\b", RegexOptions.IgnoreCase))
                    return Add("assistant", "I didn't save that as a preference.", "memory", false);
                string key = profile.Groups[2].Success ? "name" : profile.Groups[1].Value.ToLowerInvariant().Replace("favourite", "favorite");
                string scope = key != "" ? "profile:" + key : profile.Groups[3].Success ? "profile:" + profile.Groups[3].Value.ToLowerInvariant() : "global";
                Memory.Remember("preference", fact, scope);
                return Add("assistant", "I'll remember that.", "memory", true);
            }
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
            return RequestApproval($"Delete routine {name}", t =>
            {
            t.ThrowIfCancellationRequested();
            bool removed = Routines.Delete(name);
            return Task.FromResult(Add("assistant", removed ? $"Deleted routine \"{name}\"." : $"I found no routine named \"{name}\".", "routine", removed));
            });
        }

        if (lower.Contains("what routines") || lower == "show routines" || lower == "list routines")
            return Add("assistant", Routines.Describe(), "routine", false);

        var match = Routines.Match(text);
        if (match != null) return RequestApproval($"Run {match.Name} ({string.Join(", ", match.Steps.Select(AxiomRoutineStore.DescribeStep))})", t => ExecuteRoutineAsync(match, t));
        return null;
    }

    private ChatMessage ConfirmRemoval(MemoryEntry[] entries) =>
        RequestApproval($"Delete {entries.Length} saved memory entries", t =>
        {
            t.ThrowIfCancellationRequested();
            int removed = IntelligenceSettings.MemoryEnabled ? entries.Count(e => Memory.DeleteIfUnchanged(e.Id,e.Updated)) : 0;
            return Task.FromResult(Add("assistant", $"Deleted {removed} of {entries.Length} selected memories.", "memory", removed==entries.Length));
        });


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
