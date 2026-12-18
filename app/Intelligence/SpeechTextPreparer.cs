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

    public static string Prepare(string text)
    {
        if (string.IsNullOrWhiteSpace(text)) return "";
        string result = text;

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
}
