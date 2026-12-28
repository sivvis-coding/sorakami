using System.Text.RegularExpressions;

namespace SoraKami.Reports;

/// <summary>Understands that the player wants something noted, and what. Nothing is kept here: they have to see it and say yes.</summary>
public static partial class Dictation
{
    /// <param name="words">As they come from the microphone.</param>
    /// <returns>What they have already said of it, which may be nothing yet. Null if it is not about noting.</returns>
    public static (ReportKind Kind, string Text)? Read(string words)
    {
        if (Order().Match(words) is not { Success: true } said) return null;
        var text = Manners().Replace(said.Groups["text"].Value, "").Trim();
        bool idea = said.Groups["what"].Value.ToLowerInvariant() is ['s', ..] or ['i', ..] or ['m', ..];
        return (idea ? ReportKind.Idea : ReportKind.Bug, text.Any(char.IsLetterOrDigit) ? char.ToUpper(text[0]) + text[1..] : "");
    }

    // It has to begin like that: "no apuntes un fallo" and "¿dónde se apunta un fallo?" are something else.
    [GeneratedRegex("""
        ^\W*(?:(?:oye|vale|venga|bueno|por\ favor|quiero|puedes|podr[ií]as)\W+)*
        (?:ap[uú]nt|an[oó]t)(?:a|ar|ame|arme|alo|ate)\s+
        (?:como\s+)?(?:una?\s+|est[ea]\s+|otr[oa]\s+)?
        (?<what>fa(?:ll|y)o|error|bug|problema|sugerencia|idea|mejora)\b
        [\s.,:;?!]*(?:de\s+que\s+|que\s+)?(?<text>.*)$
        """, RegexOptions.IgnoreCase | RegexOptions.IgnorePatternWhitespace | RegexOptions.Singleline)]
    private static partial Regex Order();
    [GeneratedRegex(@"[\s,.;]*\bpor favor\b[\s.!?]*$", RegexOptions.IgnoreCase)] private static partial Regex Manners();
}
