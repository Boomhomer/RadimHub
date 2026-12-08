using System.Globalization;

namespace RadimHub.FileNaming;

/// <summary>The letter case of a new name.</summary>
public enum FileNameCase { Keep, Lower, Upper }

/// <summary>
/// A rule of a rename without conversion (IC-E3, RH-025): the name from a <see cref="FileNameTemplate"/>, an optional
/// replacement in it, a prefix, a suffix and a letter case. The extension of the file always stays: changing it would not
/// convert anything, it would only mislabel the content. Only the name is computed here; the rename itself belongs to the
/// caller, which must plan, check and never overwrite.
/// </summary>
public sealed record FileRenameRule
{
    public string Template { get; init; } = FileNameTemplate.Default;
    public string Prefix { get; init; } = "";
    public string Suffix { get; init; } = "";
    /// <summary>Text replaced in the name formed by the template; empty replaces nothing.</summary>
    public string Find { get; init; } = "";
    public string Replace { get; init; } = "";
    public bool MatchCase { get; init; }
    public FileNameCase Case { get; init; }
    public int CounterStart { get; init; } = 1;
    public int CounterDigits { get; init; } = 3;

    /// <summary>The reason the rule cannot be used, or null.</summary>
    public string? Problem()
    {
        if (!FileNameTemplate.TryParse(Template, out var template, out var problem)) return problem;
        if (template!.UsesDimensions) return "Přejmenování nemění obsah, {Width} a {Height} v něm nejsou k dispozici.";
        if (template.UsesFormat) return "Přejmenování nemění formát, {Format} v něm není k dispozici; přípona zůstává.";
        foreach (var (text, what) in new[] { (Prefix, "Předpona"), (Suffix, "Přípona názvu"), (Replace, "Nahrazení") })
            if (text.Length > 128 || text.IndexOfAny(['/', '\\', ':', '<', '>', '"', '|', '?', '*']) >= 0 || text.Any(char.IsControl))
                return what + " obsahuje znak, který název souboru nesmí obsahovat, nebo je delší než 128 znaků.";
        if (Find.Length > 128) return "Hledaný text je delší než 128 znaků.";
        if (!Enum.IsDefined(Case)) return "Neznámá velikost písmen.";
        if (CounterStart is < 0 or > 1_000_000) return "Počáteční pořadové číslo musí být 0–1 000 000.";
        if (CounterDigits is < 1 or > FileNameTemplate.MaxDigits) return $"Počet číslic pořadového čísla musí být 1–{FileNameTemplate.MaxDigits}.";
        return null;
    }

    /// <summary>
    /// The new file name (with the original extension) of <paramref name="fileName"/> at position <paramref name="ordinal"/>
    /// (from 0) of the prepared list. Throws <see cref="FileNameTemplateException"/> when no valid name results.
    /// </summary>
    public string NewName(string fileName, int ordinal, DateOnly date)
    {
        ArgumentNullException.ThrowIfNull(fileName);
        if (Problem() is { } problem) throw new FileNameTemplateException(problem);
        if (ordinal < 0) throw new ArgumentOutOfRangeException(nameof(ordinal));
        string extension = Path.GetExtension(fileName);
        string stem = Path.GetFileNameWithoutExtension(fileName);
        var template = FileNameTemplate.Parse(Template);
        string name = template.Expand(new()
        {
            Name = stem, Extension = extension.TrimStart('.'), Counter = CounterStart + ordinal, Date = date
        }, CounterDigits);
        if (Find.Length > 0) name = name.Replace(Find, Replace, MatchCase ? StringComparison.Ordinal : StringComparison.OrdinalIgnoreCase);
        name = Prefix + name + Suffix;
        name = Case switch
        {
            FileNameCase.Lower => name.ToLower(CultureInfo.GetCultureInfo("cs-CZ")),
            FileNameCase.Upper => name.ToUpper(CultureInfo.GetCultureInfo("cs-CZ")),
            _ => name,
        };
        try { name = ImageNamePlanner.Component(name, FileNameTemplate.MaxName); }
        catch (ArgumentException) { throw new FileNameTemplateException("Pravidlo dává prázdný název."); }
        return name + extension;
    }
}
