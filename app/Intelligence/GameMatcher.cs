using System.Globalization;
using System.Text;
using System.Text.RegularExpressions;
using GHelper.Library;

namespace GHelper.Intelligence;

internal sealed record GameCandidate(LibraryGame Game, double Score, string Reason);

// Searchable index over the installed WinXotic game library. It normalizes titles, maps
// roman numerals and number words to digits, generates abbreviations such as DS3 and uses
// token, fuzzy and phonetic matching so natural spoken titles resolve without exact text.
internal static class GameMatcher
{
    private sealed record Entry(LibraryGame Game, string Normalized, string[] Aliases, string[] Tokens, string SoundexKey);

    private static readonly object IndexGate = new();
    private static IReadOnlyList<LibraryGame>? indexedSource;
    private static Entry[] index = [];

    private static readonly Dictionary<string, int> NumberWords = new(StringComparer.OrdinalIgnoreCase)
    {
        ["zero"] = 0, ["one"] = 1, ["two"] = 2, ["three"] = 3, ["four"] = 4, ["five"] = 5,
        ["six"] = 6, ["seven"] = 7, ["eight"] = 8, ["nine"] = 9, ["ten"] = 10, ["eleven"] = 11,
        ["twelve"] = 12, ["thirteen"] = 13, ["fourteen"] = 14, ["fifteen"] = 15, ["sixteen"] = 16,
        ["seventeen"] = 17, ["eighteen"] = 18, ["nineteen"] = 19, ["twenty"] = 20, ["thirty"] = 30,
        ["forty"] = 40, ["fifty"] = 50, ["sixty"] = 60, ["seventy"] = 70, ["eighty"] = 80, ["ninety"] = 90,
        ["hundred"] = 100, ["thousand"] = 1000,
        ["first"] = 1, ["second"] = 2, ["third"] = 3, ["fourth"] = 4, ["fifth"] = 5, ["sixth"] = 6,
        ["seventh"] = 7, ["eighth"] = 8, ["ninth"] = 9, ["tenth"] = 10, ["eleventh"] = 11, ["twelfth"] = 12,
        ["thirteenth"] = 13, ["fourteenth"] = 14, ["fifteenth"] = 15, ["sixteenth"] = 16,
        ["seventeenth"] = 17, ["eighteenth"] = 18, ["nineteenth"] = 19, ["twentieth"] = 20,
        ["thirtieth"] = 30, ["fortieth"] = 40, ["fiftieth"] = 50, ["sixtieth"] = 60,
        ["seventieth"] = 70, ["eightieth"] = 80, ["ninetieth"] = 90
    };

    // Tokens that look like valid Roman numerals but are ordinary English words.
    private static readonly HashSet<string> EnglishRomanWords = new(StringComparer.OrdinalIgnoreCase)
    {
        "mix", "civil", "vivid", "mild", "mill", "lid", "dim", "mid", "did", "ill", "civic", "livid", "mimic", "mini"
    };

    private static readonly Regex RomanPattern = new(@"^M{0,4}(CM|CD|D?C{0,3})(XC|XL|L?X{0,3})(IX|IV|V?I{0,3})$", RegexOptions.Compiled);

    private static readonly HashSet<string> NoiseWords = new(StringComparer.OrdinalIgnoreCase)
    {
        "the", "a", "an", "of", "and", "edition", "definitive", "deluxe", "complete",
        "goty", "game", "collection", "hd", "version", "series", "tm", "r"
    };

    private static readonly Regex Filler = new(@"^(?:all right|alright|okay|ok|so|hey|yeah|yes|now|um|uh|please|well)[,\s]+", RegexOptions.IgnoreCase | RegexOptions.Compiled);

    public static string Normalize(string? value)
    {
        if (string.IsNullOrWhiteSpace(value)) return "";
        // Trademark signs decompose to letters under form-KD (™ -> "TM"), so strip them first.
        string s = value.Replace("\u2122", " ").Replace("\u00AE", " ").Replace("\u00A9", " ").Replace("\u2019", "'").Normalize(NormalizationForm.FormKD);
        var sb = new StringBuilder(s.Length);
        foreach (char c in s)
        {
            if (char.IsLetterOrDigit(c)) sb.Append(char.ToLowerInvariant(c));
            else if (c == '&') sb.Append(" and ");
            else sb.Append(' ');
        }
        string[] parts = Regex.Replace(sb.ToString(), @"\s+", " ").Trim().Split(' ', StringSplitOptions.RemoveEmptyEntries);
        var result = new List<string>(parts.Length);
        for (int i = 0; i < parts.Length;)
        {
            // Spaced Roman letters from dictation ("V I I") form one numeral when they are
            // contiguous single roman characters. Ordinary words are never split or altered.
            if (IsSingleRomanLetter(parts[i]))
            {
                int run = i;
                var letters = new StringBuilder();
                while (run < parts.Length && IsSingleRomanLetter(parts[run]) && letters.Length < 12)
                {
                    letters.Append(parts[run]);
                    run++;
                }
                if (letters.Length >= 2 && TryRoman(letters.ToString(), out int spacedValue))
                {
                    result.Add(spacedValue.ToString(CultureInfo.InvariantCulture));
                    i = run;
                    continue;
                }
            }
            // Spoken numbers may span several words ("twenty one", "twenty seventy seven",
            // "two thousand and seventy seven"). Parse the whole contiguous run.
            if (NumberWords.ContainsKey(parts[i]))
            {
                int run = i;
                var words = new List<string>();
                while (run < parts.Length)
                {
                    if (NumberWords.ContainsKey(parts[run])) { words.Add(parts[run]); run++; }
                    else if (parts[run] == "and" && run + 1 < parts.Length && NumberWords.ContainsKey(parts[run + 1])) run++;
                    else break;
                }
                result.Add(ParseNumberRun(words));
                i = run;
                continue;
            }
            string token = parts[i];
            if (!NoiseWords.Contains(token))
            {
                if (TryRoman(token, out int roman)) result.Add(roman.ToString(CultureInfo.InvariantCulture));
                else result.Add(token);
            }
            i++;
        }
        return string.Join(" ", result);
    }

    private static bool IsSingleRomanLetter(string token) => token.Length == 1 && "ivxlcdm".Contains(token[0]);

    private static string ParseNumberRun(List<string> words)
    {
        var values = words.Select(w => NumberWords[w]).ToList();
        if (values.Any(v => v == 100 || v == 1000))
        {
            long total = 0, current = 0;
            foreach (int v in values)
            {
                if (v == 100) current = (current == 0 ? 1 : current) * 100;
                else if (v == 1000) { total += (current == 0 ? 1 : current) * 1000; current = 0; }
                else current += v;
            }
            return (total + current).ToString(CultureInfo.InvariantCulture);
        }
        // Year/title readings: "twenty seventy seven" -> 2077, "nineteen eighty four" -> 1984.
        var groups = new List<long>();
        for (int i = 0; i < values.Count;)
        {
            int v = values[i];
            if (v >= 20 && v <= 90 && v % 10 == 0 && i + 1 < values.Count && values[i + 1] is >= 1 and <= 9)
            {
                groups.Add(v + values[i + 1]);
                i += 2;
            }
            else { groups.Add(v); i++; }
        }
        return groups.Count == 1
            ? groups[0].ToString(CultureInfo.InvariantCulture)
            : string.Concat(groups.Select(g => g.ToString(CultureInfo.InvariantCulture)));
    }

    private static bool TryRoman(string token, out int value)
    {
        value = 0;
        if (string.IsNullOrEmpty(token) || token.Length > 15 || EnglishRomanWords.Contains(token)) return false;
        string upper = token.ToUpperInvariant();
        if (!RomanPattern.IsMatch(upper)) return false;
        int total = 0;
        for (int i = 0; i < upper.Length; i++)
        {
            int current = RomanValue(upper[i]);
            int next = i + 1 < upper.Length ? RomanValue(upper[i + 1]) : 0;
            total += current < next ? -current : current;
        }
        if (total < 1 || total > 3999 || RomanText(total) != upper) return false;
        // Multi-character numerals always normalize. Single letters only for I, V and X so
        // ordinary single letters such as "L" or "D" in a title are not turned into numbers.
        if (token.Length == 1 && !"ivx".Contains(token[0])) return false;
        value = total;
        return true;
    }

    private static int RomanValue(char c) => c switch
    {
        'I' => 1, 'V' => 5, 'X' => 10, 'L' => 50, 'C' => 100, 'D' => 500, 'M' => 1000, _ => 0
    };

    private static string RomanText(int value)
    {
        if (value < 1 || value > 3999) return "";
        var sb = new StringBuilder();
        foreach (var (number, text) in new[] { (1000, "M"), (900, "CM"), (500, "D"), (400, "CD"), (100, "C"), (90, "XC"), (50, "L"), (40, "XL"), (10, "X"), (9, "IX"), (5, "V"), (4, "IV"), (1, "I") })
        {
            while (value >= number) { sb.Append(text); value -= number; }
        }
        return sb.ToString();
    }

    public static string[] Aliases(LibraryGame game)
    {
        string title = game.Name ?? "";
        string normalized = Normalize(title);
        var aliases = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        if (normalized.Length > 0) aliases.Add(normalized);

        // Without subtitle: "Dark Souls III: ..." -> "dark souls 3"
        string stem = title;
        int colon = stem.IndexOf(':');
        if (colon > 0) stem = stem[..colon];
        string stemNorm = Normalize(stem);
        if (stemNorm.Length > 0) aliases.Add(stemNorm);

        // Abbreviations: initials plus any numeric token. Use both the full title and the
        // stem before a subtitle so "Dark Souls II: Scholar of the First Sin" still yields "ds2".
        foreach (string source in new[] { normalized, stemNorm })
        {
            string[] tokens = source.Split(' ', StringSplitOptions.RemoveEmptyEntries);
            if (tokens.Length < 2) continue;
            var initials = new StringBuilder();
            string digits = "";
            foreach (string token in tokens)
            {
                if (token.All(char.IsDigit)) digits += token;
                else if (token.Length > 0) initials.Append(token[0]);
            }
            if (initials.Length >= 2)
            {
                aliases.Add(initials.ToString());
                if (digits.Length > 0) aliases.Add(initials + digits);
            }
        }
        return aliases.Where(a => a.Length > 0).ToArray();
    }

    public static IReadOnlyList<GameCandidate> Rank(string query, IReadOnlyList<LibraryGame> games, int max = 5)
    {
        var entries = GetIndex(games);
        string normalized = Normalize(CleanQuery(query));
        if (normalized.Length == 0) return [];
        string[] queryTokens = normalized.Split(' ', StringSplitOptions.RemoveEmptyEntries);
        var scored = new List<GameCandidate>();

        foreach (var entry in entries)
        {
            double best = 0;
            string reason = "";
            foreach (string alias in entry.Aliases)
            {
                if (alias.Length == 0) continue;
                if (alias == normalized) { best = 1.0; reason = "exact"; break; }
            }
            if (best < 1.0)
            {
                foreach (string alias in entry.Aliases)
                {
                    double phrase = PhraseScore(alias, normalized, queryTokens);
                    if (phrase > best) { best = phrase; reason = "phrase"; }
                }
            }
            if (best < 0.99)
            {
                double token = TokenScore(entry, queryTokens);
                if (token > best) { best = token; reason = "tokens"; }
            }
            if (best > 0.05) scored.Add(new GameCandidate(entry.Game, best, reason));
        }

        return scored.OrderByDescending(c => c.Score)
            .ThenBy(c => c.Game.Name.Length)
            .ThenBy(c => c.Game.Name, StringComparer.OrdinalIgnoreCase)
            .Take(max)
            .ToArray();
    }

    private static string CleanQuery(string? query)
    {
        string text = (query ?? "").Trim().TrimEnd('.', '!', '?', ',', ';');
        text = Regex.Replace(text, @"^(?:the\s+)?(?:game|app)\s+", "", RegexOptions.IgnoreCase);
        text = Regex.Replace(text, @"\s+(?:please|now|for me|right now|on steam)$", "", RegexOptions.IgnoreCase);
        return text.Trim();
    }

    private static double PhraseScore(string alias, string query, string[] queryTokens)
    {
        if (alias.Length == 0 || query.Length == 0) return 0;
        if (alias == query) return 1.0;
        // Short initials like "ds" or "re" must not match inside unrelated words
        // ("ds2", "street"); only full phrases or exact aliases may use containment.
        if (alias.Length >= 4 && query.Contains(alias, StringComparison.Ordinal))
        {
            double coverage = (double)alias.Length / Math.Max(alias.Length, query.Length);
            return 0.78 + 0.17 * coverage;
        }
        if (query.Length >= 4 && alias.Contains(query, StringComparison.Ordinal))
            return 0.70 + 0.15 * ((double)query.Length / alias.Length);
        // Compact form without spaces (e.g. "ds3").
        string compactAlias = alias.Replace(" ", "");
        string compactQuery = query.Replace(" ", "");
        if (compactAlias == compactQuery) return 0.97;
        return 0;
    }

    private static double TokenScore(Entry entry, string[] queryTokens)
    {
        if (entry.Tokens.Length == 0 || queryTokens.Length == 0) return 0;
        int matched = 0;
        double weight = 0;
        foreach (string token in queryTokens)
        {
            double best = 0;
            foreach (string candidate in entry.Tokens)
            {
                double t = TokenSimilarity(token, candidate);
                if (t > best) best = t;
            }
            // Query words that do not match any title word still count against the score,
            // but common filler in a failed transcript should not erase a real match.
            weight += best;
            if (best >= 0.8) matched++;
        }
        double coverage = weight / queryTokens.Length;
        double titleCoverage = (double)matched / Math.Max(1, entry.Tokens.Length);
        double score = coverage * 0.72 + titleCoverage * 0.28;
        if (queryTokens.Length >= 2 && matched >= 2) score = Math.Max(score, 0.48);
        return Math.Clamp(score, 0, 0.95);
    }

    private static double TokenSimilarity(string a, string b)
    {
        if (a == b) return 1.0;
        if (a.Length >= 3 && b.Length >= 3 && (a.StartsWith(b, StringComparison.Ordinal) || b.StartsWith(a, StringComparison.Ordinal)))
            return 0.9;
        int max = Math.Max(a.Length, b.Length);
        if (max == 0) return 0;
        // Small edit distance only for longer tokens, to absorb plural and spelling slips.
        if (max >= 4)
        {
            int distance = Levenshtein(a, b, max > 6 ? 2 : 1);
            if (distance <= (max > 6 ? 2 : 1)) return 1.0 - (double)distance / max * 0.6;
        }
        if (a.Length >= 3 && b.Length >= 3 && Soundex(a) == Soundex(b)) return 0.72;
        // ASR often swaps word order or keeps most sounds: "street" vs "three".
        // Require most letters of the shorter token to appear in order before giving partial credit.
        if (a.Length >= 4 && b.Length >= 4)
        {
            int lcs = LongestCommonSubsequence(a, b);
            double ratio = (double)lcs / Math.Min(a.Length, b.Length);
            if (ratio >= 0.75) return 0.55;
        }
        return 0;
    }

    private static int LongestCommonSubsequence(string a, string b)
    {
        var previous = new int[b.Length + 1];
        var current = new int[b.Length + 1];
        for (int i = 1; i <= a.Length; i++)
        {
            for (int j = 1; j <= b.Length; j++)
                current[j] = a[i - 1] == b[j - 1] ? previous[j - 1] + 1 : Math.Max(previous[j], current[j - 1]);
            (previous, current) = (current, previous);
            Array.Clear(current);
        }
        return previous[b.Length];
    }

    private static int Levenshtein(string a, string b, int limit)
    {
        if (Math.Abs(a.Length - b.Length) > limit) return limit + 1;
        var previous = new int[b.Length + 1];
        var current = new int[b.Length + 1];
        for (int j = 0; j <= b.Length; j++) previous[j] = j;
        for (int i = 1; i <= a.Length; i++)
        {
            current[0] = i;
            int rowMin = current[0];
            for (int j = 1; j <= b.Length; j++)
            {
                int cost = a[i - 1] == b[j - 1] ? 0 : 1;
                current[j] = Math.Min(Math.Min(current[j - 1] + 1, previous[j] + 1), previous[j - 1] + cost);
                if (current[j] < rowMin) rowMin = current[j];
            }
            if (rowMin > limit) return limit + 1;
            (previous, current) = (current, previous);
        }
        return previous[b.Length];
    }

    private static string Soundex(string value)
    {
        if (string.IsNullOrEmpty(value)) return "";
        var sb = new StringBuilder();
        char first = char.ToUpperInvariant(value[0]);
        if (!char.IsLetter(first)) return value;
        sb.Append(first);
        char last = Code(first);
        for (int i = 1; i < value.Length && sb.Length < 4; i++)
        {
            char c = char.ToUpperInvariant(value[i]);
            if (!char.IsLetter(c)) continue;
            char code = Code(c);
            if (code != '0' && code != last) sb.Append(code);
            last = code;
        }
        while (sb.Length < 4) sb.Append('0');
        return sb.ToString();
    }

    private static char Code(char c) => c switch
    {
        'B' or 'F' or 'P' or 'V' => '1',
        'C' or 'G' or 'J' or 'K' or 'Q' or 'S' or 'X' or 'Z' => '2',
        'D' or 'T' => '3',
        'L' => '4',
        'M' or 'N' => '5',
        'R' => '6',
        _ => '0'
    };

    private static Entry[] GetIndex(IReadOnlyList<LibraryGame> games)
    {
        lock (IndexGate)
        {
            if (ReferenceEquals(indexedSource, games)) return index;
            var list = new List<Entry>(games.Count);
            foreach (var game in games)
            {
                string normalized = Normalize(game.Name);
                if (normalized.Length == 0) continue;
                string[] aliases = Aliases(game);
                string[] tokens = normalized.Split(' ', StringSplitOptions.RemoveEmptyEntries);
                string key = string.Join(" ", tokens.Select(Soundex));
                list.Add(new Entry(game, normalized, aliases, tokens, key));
            }
            index = list.ToArray();
            indexedSource = games;
            return index;
        }
    }

    public static string StripFiller(string text)
    {
        string result = (text ?? "").Trim();
        for (int i = 0; i < 2; i++)
        {
            string next = Filler.Replace(result, "");
            if (next.Length == result.Length) break;
            result = next;
        }
        return result;
    }

    public static bool IsConfirmation(string text)
    {
        string t = (text ?? "").Trim().Trim('.', '!', '?').ToLowerInvariant();
        return t is "yes" or "yeah" or "yep" or "yup" or "sure" or "ok" or "okay" or "do it" or "go ahead" or "launch it" or "launch" or "confirm" or "yes please" or "yeah do it" or "that's the one" or "thats the one" or "correct";
    }

    // Local wake-word match for "Axiom" / "Hey Axiom". Allows one-letter ASR slips such as
    // "axium" or "axion" and strips a leading greeting/attention word. Returns the command
    // that followed the wake word (empty for a wake-only utterance).
    public static bool TryExtractWakeWord(string? text, out string command)
    {
        command = "";
        string raw = (text ?? "").Trim();
        if (raw.Length == 0) return false;
        string cleaned = Regex.Replace(raw, @"[^\p{L}\p{N}'\s]", " ");
        string[] tokens = cleaned.Split(' ', StringSplitOptions.RemoveEmptyEntries);
        int i = 0;
        if (i < tokens.Length && IsAttentionWord(tokens[i])) i++;
        if (i >= tokens.Length) return false;
        string name = tokens[i].Replace("'", "");
        if (!IsWakeName(name)) return false;
        // Find the end of the wake token in the original text so command case is preserved.
        var matches = Regex.Matches(raw, @"[\p{L}\p{N}']+");
        int end = 0;
        foreach (Match m in matches)
        {
            string token = m.Value.Replace("'", "");
            if (IsAttentionWord(token) && m.Index < raw.Length) continue;
            if (IsWakeName(token)) { end = m.Index + m.Length; break; }
        }
        command = raw[end..].Trim().TrimStart(',', '.', '!', '?', ':', '-', ' ').Trim();
        return true;
    }

    private static bool IsAttentionWord(string token) => token.ToLowerInvariant() is "hey" or "ok" or "okay" or "yo" or "hi" or "hello" or "um" or "uh" or "ah";

    private static bool IsWakeName(string token)
    {
        string t = token.ToLowerInvariant();
        if (t == "axiom" || t == "axioms") return true;
        if (t.Length < 4 || t.Length > 6 || t[0] != 'a') return false;
        return Levenshtein(t, "axiom", 1) <= 1 && t.Contains('x');
    }

    // Used to reject transcripts that are just Axiom's own playback looping back into the mic.
    public static double TranscriptOverlap(string? a, string? b)
    {
        static string[] Tokens(string? s) => Normalize(s).Split(' ', StringSplitOptions.RemoveEmptyEntries);
        var x = Tokens(a); var y = Tokens(b);
        if (x.Length == 0 || y.Length == 0) return 0;
        var remaining = y.ToList();
        int common = 0;
        foreach (string token in x)
        {
            int idx = remaining.FindIndex(t => t == token || (token.Length >= 4 && t.Length >= 4 && (token.StartsWith(t, StringComparison.Ordinal) || t.StartsWith(token, StringComparison.Ordinal))));
            if (idx >= 0) { common++; remaining.RemoveAt(idx); }
        }
        return 2.0 * common / (x.Length + y.Length);
    }

    public enum InterruptionKind { None, Stop, StopListening, Sleep }

    // Dedicated priority interruption phrases. This path never depends on the LLM. It is
    // matched both from the local priority keyword spotter and as a safety net from a
    // transcript when the keyword spotter did not catch the phrase.
    public static InterruptionKind ParseInterruption(string? text)
    {
        string raw = (text ?? "").Trim().Trim('.', '!', '?').ToLowerInvariant();
        if (raw.Length == 0) return InterruptionKind.None;
        string[] tokens = Regex.Replace(raw, @"[^a-z0-9'\s]", " ").Split(' ', StringSplitOptions.RemoveEmptyEntries);
        int i = 0;
        if (i < tokens.Length && IsAttentionWord(tokens[i])) i++;
        if (i < tokens.Length && IsWakeName(tokens[i].Replace("'", ""))) i++;
        string rest = string.Join(" ", tokens.Skip(i));
        if (rest is "stop listening") return InterruptionKind.StopListening;
        if (rest is "go to sleep" or "sleep" or "go to sleep now") return InterruptionKind.Sleep;
        if (rest is "stop" or "be quiet" or "shut up" or "quiet") return InterruptionKind.Stop;
        return InterruptionKind.None;
    }

    public static bool IsConversationEnd(string text)
    {
        string t = Normalize(text);
        if (t is "goodbye" or "bye" or "thats all" or "that s all" or "thats it" or "that s it" or "we re done" or "were done" or "i m done" or "1 m done" or "im done" or "stop listening" or "end conversation" or "nothing" or "nothing else" or "nothing thank you") return true;
        return t.StartsWith("that s all", StringComparison.Ordinal) || t.StartsWith("thats all", StringComparison.Ordinal)
            || t.StartsWith("that s it", StringComparison.Ordinal) || t.StartsWith("thats it", StringComparison.Ordinal)
            || t.StartsWith("goodbye", StringComparison.Ordinal);
    }

    public static bool IsCancellation(string text)
    {
        string t = (text ?? "").Trim().Trim('.', '!', '?').ToLowerInvariant();
        return t is "no" or "nope" or "nah" or "cancel" or "never mind" or "nevermind" or "stop" or "no thanks" or "wrong" or "not that" or "don't" or "dont" or "nothing" or "nothing else" or "nothing thank you";
    }
}
