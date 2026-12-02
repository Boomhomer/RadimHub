using System.Text.RegularExpressions;

namespace RadimHub.Modules.Kalendar.Data;

/// <summary>
/// Předvyplnění druhu podle textu nové poznámky. Hledá celá slova „volno“, „home office“,
/// „HO“ a „lékař“ bez ohledu na velikost písmen; při více shodách rozhoduje první výskyt.
/// </summary>
public static partial class KindDetector
{
    [GeneratedRegex(@"(?<![\p{L}\p{N}_])(?:(?<volno>volno)|(?<home>home\s+office)|(?<ho>ho)|(?<lekar>lékař))(?![\p{L}\p{N}_])",
        RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex Pattern();

    public static NoteKind? Detect(string? text)
    {
        if (string.IsNullOrEmpty(text)) return null;
        Match match = Pattern().Match(text);
        if (!match.Success) return null;
        if (match.Groups["volno"].Success) return NoteKind.Volno;
        if (match.Groups["lekar"].Success) return NoteKind.Lekar;
        return NoteKind.HomeOffice;
    }
}
