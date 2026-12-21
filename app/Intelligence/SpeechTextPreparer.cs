using System.Globalization;
using System.Text;
using System.Text.RegularExpressions;

namespace GHelper.Intelligence;

// Converts written assistant replies into natural spoken text without changing their meaning.
public static class SpeechTextPreparer
{
    private static readonly (string Pattern, string Replacement)[] Pronunciation =
    [
        (@"\bWinXotic\b", "Win Exotic"),
        (@"\bROG\b", "R O G"),
        (@"\bTDP\b", "T D P"),
        (@"\bFPS\b", "F P S"),
        (@"\bGPU\b", "G P U"),
        (@"\bCPU\b", "C P U"),
        (@"\bAPU\b", "A P U"),
        (@"\bVRR\b", "V R R"),
        (@"\bHDR\b", "H D R"),
        (@"\bAFMF\b", "A F M F"),
        (@"\bRSR\b", "R S R"),
        (@"\bRIS\b", "R I S"),
        (@"\bUSB\b", "U S B"),
        (@"\bHDMI\b", "H D M I"),
        (@"\bOLED\b", "O L E D"),
        (@"\bLCD\b", "L C D"),
        (@"\bAPI\b", "A P I"),
        (@"\bURL\b", "U R L"),
        (@"\bOS\b", "O S"),
        (@"\bPC\b", "P C"),
        (@"\bAI\b", "A I"),
        (@"\bXbox\b", "X box"),
        (@"\bPlayStation\b", "Play Station"),
        (@"\bCyberpunk\b", "Cyberpunk")
    ];

    private static readonly Regex RomanToken = new(@"\b[IVXLCDM]{2,}\b", RegexOptions.IgnoreCase | RegexOptions.Compiled);
    private static readonly Regex SingleRomanTitleToken = new(@"\b[VX]\b", RegexOptions.Compiled);
    private static readonly HashSet<string> EnglishRomanWords = new(StringComparer.OrdinalIgnoreCase)
    {
        "mix", "civil", "vivid", "mild", "mill", "lid", "dim", "mid", "did", "ill", "civic", "livid", "mimic", "mini"
    };

    public static string Prepare(string text)
    {
        if (string.IsNullOrWhiteSpace(text)) return "";
        string result = text;

        // Game titles often contain trademark marks; they are not spoken.
        result = result.Replace("\u2122", "").Replace("\u00AE", "").Replace("\u00A9", "");

        // Remove code blocks and inline code markers.
        result = Regex.Replace(result, @"```[\s\S]*?```", " ");
        result = Regex.Replace(result, @"`([^`]*)`", "$1");

        // Keep link text, drop the URL. Replace bare URLs with a spoken word.
        result = Regex.Replace(result, @"\[([^\]]+)\]\((?:https?://|www\.)[^)]+\)", "$1");
        result = Regex.Replace(result, @"https?://\S+|www\.\S+", "link");

        // Remove Markdown emphasis, headings, blockquotes and bullet markers.
        result = Regex.Replace(result, @"\*\*([^*]+)\*\*", "$1");
        result = Regex.Replace(result, @"__([^_]+)__", "$1");
        result = Regex.Replace(result, @"(?<!\w)[*_]([^*_]+)[*_](?!\w)", "$1");
        result = Regex.Replace(result, @"(?m)^\s{0,3}#{1,6}\s*", "");
        result = Regex.Replace(result, @"(?m)^\s{0,3}>\s?", "");
        result = Regex.Replace(result, @"(?m)^\s{0,3}[-*+]\s+", "");
        result = Regex.Replace(result, @"(?m)^\s{0,3}\d+[.)]\s+", "");

        // Speak Roman numerals in game titles as numbers ("DARK SOULS III" -> "three",
        // "Final Fantasy VII" -> "seven"). Only standalone valid numerals are changed;
        // letters inside unrelated words and the pronoun "I" are left untouched.
        result = RomanToken.Replace(result, m => TrySpokenRoman(m.Value, out string spoken) ? spoken : m.Value);
        result = SingleRomanTitleToken.Replace(result, m => m.Value == "V" ? "five" : m.Value == "X" ? "ten" : m.Value);

        // Expand common WinXotic terms and acronyms.
        foreach (var (pattern, replacement) in Pronunciation)
            result = Regex.Replace(result, pattern, replacement, RegexOptions.IgnoreCase);

        // Speak units naturally while keeping the numbers.
        result = Regex.Replace(result, @"(\d+(?:\.\d+)?)\s*%\b", "$1 percent");
        result = Regex.Replace(result, @"(\d+(?:\.\d+)?)\s*°C\b", "$1 degrees Celsius");
        result = Regex.Replace(result, @"(\d+(?:\.\d+)?)\s*W\b", "$1 watts");
        result = Regex.Replace(result, @"(\d+(?:\.\d+)?)\s*Hz\b", "$1 hertz");
        result = Regex.Replace(result, @"(\d+(?:\.\d+)?)\s*GB\b", "$1 gigabytes");
        result = Regex.Replace(result, @"(\d+(?:\.\d+)?)\s*MB\b", "$1 megabytes");
        result = Regex.Replace(result, @"(\d+(?:\.\d+)?)\s*mAh\b", "$1 milliamp hours");

        // Remove emoji and collapse whitespace.
        result = Regex.Replace(result, @"[\uD800-\uDBFF][\uDC00-\uDFFF]", "");
        result = Regex.Replace(result, @"[ \t]+", " ");
        result = Regex.Replace(result, @"\s*\n\s*", ". ");
        result = Regex.Replace(result, @"\.{2,}", ".");
        result = Regex.Replace(result, @"\s+([,.!?;:])", "$1");
        return result.Trim();
    }

    private static bool TrySpokenRoman(string token, out string spoken)
    {
        spoken = "";
        if (EnglishRomanWords.Contains(token)) return false;
        string upper = token.ToUpperInvariant();
        if (!Regex.IsMatch(upper, @"^M{0,4}(CM|CD|D?C{0,3})(XC|XL|L?X{0,3})(IX|IV|V?I{0,3})$")) return false;
        int total = 0;
        for (int i = 0; i < upper.Length; i++)
        {
            int current = Value(upper[i]);
            int next = i + 1 < upper.Length ? Value(upper[i + 1]) : 0;
            total += current < next ? -current : current;
        }
        if (total < 1 || total > 3999 || ToRoman(total) != upper) return false;
        spoken = NumberToWords(total);
        return spoken.Length > 0;
    }

    private static int Value(char c) => c switch
    {
        'I' => 1, 'V' => 5, 'X' => 10, 'L' => 50, 'C' => 100, 'D' => 500, 'M' => 1000, _ => 0
    };

    private static string ToRoman(int value)
    {
        if (value < 1 || value > 3999) return "";
        var sb = new StringBuilder();
        foreach (var (number, text) in new[] { (1000, "M"), (900, "CM"), (500, "D"), (400, "CD"), (100, "C"), (90, "XC"), (50, "L"), (40, "XL"), (10, "X"), (9, "IX"), (5, "V"), (4, "IV"), (1, "I") })
        {
            while (value >= number) { sb.Append(text); value -= number; }
        }
        return sb.ToString();
    }

    private static string NumberToWords(int value)
    {
        if (value < 1 || value > 3999) return "";
        string[] ones = ["", "one", "two", "three", "four", "five", "six", "seven", "eight", "nine", "ten", "eleven", "twelve", "thirteen", "fourteen", "fifteen", "sixteen", "seventeen", "eighteen", "nineteen"];
        string[] tens = ["", "", "twenty", "thirty", "forty", "fifty", "sixty", "seventy", "eighty", "ninety"];
        var parts = new List<string>();
        if (value >= 1000) { parts.Add(ones[value / 1000] + " thousand"); value %= 1000; }
        if (value >= 100) { parts.Add(ones[value / 100] + " hundred"); value %= 100; }
        if (value >= 20) { string part = tens[value / 10]; if (value % 10 > 0) part += " " + ones[value % 10]; parts.Add(part); }
        else if (value > 0) parts.Add(ones[value]);
        return string.Join(" ", parts);
    }
}
