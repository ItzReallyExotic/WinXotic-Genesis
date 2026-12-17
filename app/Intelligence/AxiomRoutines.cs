using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;

namespace GHelper.Intelligence;

public sealed record RoutineStep(string Capability, string? Text = null, int? Number = null);
public sealed record AxiomRoutine(string Name, string[] Triggers, RoutineStep[] Steps, string Scope, bool Enabled, DateTimeOffset Created);

// Declarative routines built only from typed capabilities. No shell or arbitrary command strings.
public sealed class AxiomRoutineStore
{
    private readonly object gate = new();
    private readonly List<AxiomRoutine> routines = [];
    private readonly string filePath;
    private static readonly JsonSerializerOptions Json = new() { WriteIndented = true };

    public AxiomRoutineStore(string? directory = null)
    {
        string dir = directory ?? Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "WinXotic", "Intelligence");
        Directory.CreateDirectory(dir);
        filePath = Path.Combine(dir, "routines.dat");
        Load();
    }

    public IReadOnlyList<AxiomRoutine> All() { lock (gate) return routines.ToList(); }
    public int Count { get { lock (gate) return routines.Count; } }

    public AxiomRoutine Save(AxiomRoutine routine)
    {
        lock (gate)
        {
            int i = routines.FindIndex(r => r.Name.Equals(routine.Name, StringComparison.OrdinalIgnoreCase));
            if (i >= 0) routines[i] = routine; else routines.Add(routine);
            SaveToDisk();
            return routine;
        }
    }

    public void Clear() { lock (gate) { routines.Clear(); SaveToDisk(); } }

    public bool Delete(string name)
    {
        lock (gate)
        {
            int removed = routines.RemoveAll(r => r.Name.Equals(name, StringComparison.OrdinalIgnoreCase) || r.Triggers.Any(t => t.Equals(name, StringComparison.OrdinalIgnoreCase)));
            if (removed > 0) SaveToDisk();
            return removed > 0;
        }
    }

    public AxiomRoutine? Match(string text)
    {
        string lower = (text ?? "").Trim().ToLowerInvariant();
        lock (gate)
        {
            return routines.FirstOrDefault(r => r.Enabled && (r.Name.Equals(lower, StringComparison.OrdinalIgnoreCase) || r.Triggers.Any(t => lower == t.ToLowerInvariant() || lower.StartsWith(t.ToLowerInvariant() + " ", StringComparison.OrdinalIgnoreCase))));
        }
    }

    public string Describe()
    {
        var list = All();
        if (list.Count == 0) return "No routines are saved.";
        return string.Join("\n", list.Select(r => $"- {r.Name}: {string.Join(", ", r.Steps.Select(DescribeStep))}"));
    }

    public static string DescribeStep(RoutineStep s) => s.Capability switch
    {
        "set_brightness" => $"brightness {s.Number}%",
        "set_profile" => $"profile {s.Text}",
        "set_refresh_rate" => $"refresh rate {s.Number} Hz",
        "set_tdp" => $"TDP {s.Number} W",
        "set_controller_mode" => $"controller {s.Text}",
        "navigate" => $"open {s.Text}",
        "launch_game" => $"launch {s.Text}",
        _ => s.Capability
    };

    private void Load()
    {
        try
        {
            if (!File.Exists(filePath)) return;
            var loaded = JsonSerializer.Deserialize<List<AxiomRoutine>>(Encoding.UTF8.GetString(AxiomDpapi.Unprotect(File.ReadAllBytes(filePath))));
            if (loaded != null) routines.AddRange(loaded);
        }
        catch { }
    }

    private void SaveToDisk()
    {
        string tmp = filePath + ".tmp";
        File.WriteAllBytes(tmp, AxiomDpapi.Protect(Encoding.UTF8.GetBytes(JsonSerializer.Serialize(routines, Json))));
        File.Move(tmp, filePath, true);
    }
}

public static class AxiomRoutineParser
{
    private static readonly Regex Number = new(@"(\d+)", RegexOptions.Compiled);

    public static bool TryParse(string raw, out AxiomRoutine? routine, out string error)
    {
        routine = null; error = "";
        string text = Regex.Replace((raw ?? "").Trim(), @"\s+", " ");
        var m = Regex.Match(text, @"^(?:when|if)\s+i\s+say\s+(.+?)\s*[,:]\s*(.+)$", RegexOptions.IgnoreCase);
        if (!m.Success) { error = "Use: When I say <name>, <actions>."; return false; }
        string name = m.Groups[1].Value.Trim().Trim('"', '\'');
        string body = m.Groups[2].Value.Trim();
        if (name.Length == 0 || name.Length > 60) { error = "Routine name is empty or too long."; return false; }
        var steps = new List<RoutineStep>();
        foreach (string clause in Regex.Split(body, @",|\band\b", RegexOptions.IgnoreCase))
        {
            string c = clause.Trim().TrimEnd('.');
            if (c.Length == 0) continue;
            var step = ParseStep(c);
            if (step == null) { error = $"Unsupported routine step: '{c}'. Supported steps are brightness, profile, refresh rate, TDP, controller mode, navigation and game launch."; return false; }
            steps.Add(step);
        }
        if (steps.Count == 0) { error = "The routine has no supported steps."; return false; }
        routine = new AxiomRoutine(name, [name], steps.ToArray(), "global", true, DateTimeOffset.Now);
        return true;
    }

    private static RoutineStep? ParseStep(string c)
    {
        string lower = c.ToLowerInvariant();
        if (lower.Contains("brightness") && TryNumber(lower, out int b)) return new("set_brightness", Number: Math.Clamp(b, 0, 100));
        if (lower.Contains("refresh") && TryNumber(lower, out int hz)) return new("set_refresh_rate", Number: hz);
        if (lower.Contains("tdp") && TryNumber(lower, out int w)) return new("set_tdp", Number: w);
        if (lower.Contains("silent") || lower.Contains("battery saver") || lower.Contains("quiet")) return new("set_profile", Text: "silent");
        if (lower.Contains("balanced")) return new("set_profile", Text: "balanced");
        if (lower.Contains("turbo") || lower.Contains("max performance")) return new("set_profile", Text: "turbo");
        if (lower.Contains("controller") || lower.Contains("mouse mode") || lower.Contains("gamepad mode"))
        {
            if (lower.Contains("mouse")) return new("set_controller_mode", Text: "mouse");
            if (lower.Contains("wasd") || lower.Contains("keyboard")) return new("set_controller_mode", Text: "wasd");
            if (lower.Contains("gamepad") || lower.Contains("controller")) return new("set_controller_mode", Text: "gamepad");
        }
        if (lower.StartsWith("open ") || lower.StartsWith("go to ") || lower.StartsWith("show ") || lower.StartsWith("take me to "))
        {
            string dest = lower.Replace("take me to", "").Replace("open", "").Replace("show me", "").Replace("show", "").Replace("go to", "").Trim();
            string mapped = dest.Contains("library") || dest.Contains("games") ? "library" : dest.Contains("stream") ? "streaming" : dest.Contains("performance") || dest.Contains("tdp") ? "performance" : dest.Contains("display") || dest.Contains("brightness") ? "display" : dest.Contains("controller") ? "controller" : dest.Contains("setting") ? "settings" : dest.Contains("diagnostic") || dest.Contains("tool") ? "diagnostics" : "";
            if (mapped.Length > 0) return new("navigate", Text: mapped);
        }
        if (lower.StartsWith("launch ") || lower.StartsWith("play ")) return new("launch_game", Text: c.Substring(c.IndexOf(' ') + 1).Trim());
        return null;
    }

    private static bool TryNumber(string text, out int value)
    {
        var m = Number.Match(text);
        value = 0;
        return m.Success && int.TryParse(m.Groups[1].Value, out value);
    }
}
