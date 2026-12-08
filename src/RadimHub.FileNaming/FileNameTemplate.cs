using System.Globalization;
using System.Text;

namespace RadimHub.FileNaming;

/// <summary>A variable of <see cref="FileNameTemplate"/> for the overview and the insertion in a user interface.</summary>
public sealed record FileNameVariable(string Token, string Description);

/// <summary>The values of the variables of one file; a null value is unknown and its variable is refused.</summary>
public sealed record FileNameValues
{
    /// <summary>The original name without the extension.</summary>
    public string Name { get; init; } = "";
    /// <summary>The original extension without the dot.</summary>
    public string Extension { get; init; } = "";
    /// <summary>The output format as its extension without the dot (jpg, png, webp…).</summary>
    public string? Format { get; init; }
    /// <summary>The final value of the sequence number (start already added).</summary>
    public int? Counter { get; init; }
    public DateOnly? Date { get; init; }
    public int? Width { get; init; }
    public int? Height { get; init; }
}

/// <summary>A refused template or a name that cannot be formed; the message is for the user (Czech).</summary>
public sealed class FileNameTemplateException(string message) : ArgumentException(message);

/// <summary>
/// A template of a file name without the extension (IC-E3, RH-045): literal text and variables in braces, for example
/// <c>{Name}-{Width}x{Height}</c> or <c>produkt-{Counter}</c>. Variable names ignore letter case. The template forms only a
/// name: a path separator, a drive, characters that a Windows file name cannot contain and unknown variables are refused
/// when the template is read. Values are cleaned like every component name of FileNaming (invalid characters become
/// <c>_</c>, Unicode is normalized, trailing dots and spaces are removed, reserved device names get <c>_</c>) and the name is
/// limited in length. The extension is never part of the template: the caller adds the one of the real format.
/// <para>
/// The sequence number is written with <see cref="FileNameValues.Counter"/> and the digit count of
/// <see cref="Expand"/>; it is the position of a file in a prepared list, not the numbering a collision policy adds.
/// </para>
/// </summary>
public sealed class FileNameTemplate
{
    /// <summary>The name of the original file: the default of a conversion.</summary>
    public const string Default = "{Name}";
    /// <summary>The longest name formed (without an extension), leaving room for a page suffix and collision numbering.</summary>
    public const int MaxName = 150;
    public const int MaxLength = 256, MaxDigits = 9, MaxCounter = 999_999_999;

    public static IReadOnlyList<FileNameVariable> Variables { get; } =
    [
        new("{Name}", "původní název bez přípony"),
        new("{Extension}", "původní přípona bez tečky"),
        new("{Format}", "výstupní formát (jpg, png, webp…)"),
        new("{Counter}", "pořadové číslo podle seznamu"),
        new("{Date}", "datum zpracování (rrrr-mm-dd)"),
        new("{Width}", "šířka výsledku v px"),
        new("{Height}", "výška výsledku v px"),
    ];

    private enum Token { Name, Extension, Format, Counter, Date, Width, Height }
    private readonly (string? Literal, Token Token)[] _parts;

    private FileNameTemplate(string text, (string?, Token)[] parts) { Text = text; _parts = parts; }

    public string Text { get; }
    public bool UsesCounter => _parts.Any(p => p.Literal is null && p.Token == Token.Counter);
    public bool UsesDate => _parts.Any(p => p.Literal is null && p.Token == Token.Date);
    public bool UsesDimensions => _parts.Any(p => p.Literal is null && p.Token is Token.Width or Token.Height);
    public bool UsesFormat => _parts.Any(p => p.Literal is null && p.Token == Token.Format);
    /// <summary>True when different files can get different names: the template uses the name or the sequence number.</summary>
    public bool Distinguishes => _parts.Any(p => p.Literal is null && p.Token is Token.Name or Token.Counter);
    public bool IsDefault => _parts is [(null, Token.Name)];

    /// <summary>Reads a template; throws <see cref="FileNameTemplateException"/> with the reason.</summary>
    public static FileNameTemplate Parse(string text)
    {
        ArgumentNullException.ThrowIfNull(text);
        if (text.Length == 0) throw new FileNameTemplateException("Šablona názvu je prázdná.");
        if (text.Length > MaxLength) throw new FileNameTemplateException($"Šablona názvu je delší než {MaxLength} znaků.");
        var parts = new List<(string?, Token)>();
        int offset = 0;
        while (offset < text.Length)
        {
            if (text[offset] == '{')
            {
                int end = text.IndexOf('}', offset + 1);
                if (end < 0) throw new FileNameTemplateException("Šablona názvu má neuzavřenou proměnnou – chybí znak }.");
                string name = text[(offset + 1)..end];
                if (!Enum.TryParse<Token>(name, ignoreCase: true, out var token) || !Enum.IsDefined(token) || name.Any(c => !char.IsAsciiLetter(c)))
                    throw new FileNameTemplateException($"Neznámá proměnná {{{name}}}. Dostupné: " + string.Join(", ", Variables.Select(v => v.Token)) + ".");
                parts.Add((null, token));
                offset = end + 1;
            }
            else
            {
                int start = offset;
                while (offset < text.Length && text[offset] != '{')
                {
                    char c = text[offset];
                    if (c == '}') throw new FileNameTemplateException("Šablona názvu obsahuje znak } bez otevírací závorky.");
                    if (c is '/' or '\\' or ':') throw new FileNameTemplateException("Šablona tvoří jen název souboru; cesta, složka ani jednotka v ní nesmí být (znaky / \\ :).");
                    if (Invalid(c)) throw new FileNameTemplateException($"Šablona obsahuje znak, který název souboru nesmí obsahovat ({Visible(c)}).");
                    offset++;
                }
                parts.Add((text[start..offset], default));
            }
        }
        if (parts.Count > 32) throw new FileNameTemplateException("Šablona názvu má příliš mnoho částí.");
        return new(text, [.. parts]);
    }

    /// <summary>Reads a template without throwing; <paramref name="problem"/> is the reason of a refusal.</summary>
    public static bool TryParse(string? text, out FileNameTemplate? template, out string? problem)
    {
        template = null; problem = null;
        try { template = Parse(text ?? ""); return true; }
        catch (FileNameTemplateException e) { problem = e.Message; return false; }
    }

    /// <summary>
    /// The name of one file without an extension. Throws <see cref="FileNameTemplateException"/> when a used value is unknown
    /// or nothing usable remains.
    /// </summary>
    public string Expand(FileNameValues values, int counterDigits = 3)
    {
        ArgumentNullException.ThrowIfNull(values);
        if (counterDigits is < 1 or > MaxDigits) throw new FileNameTemplateException($"Počet číslic pořadového čísla musí být 1–{MaxDigits}.");
        var name = new StringBuilder();
        foreach (var (literal, token) in _parts)
        {
            if (literal is not null) { name.Append(literal); continue; }
            name.Append(token switch
            {
                Token.Name => values.Name,
                Token.Extension => values.Extension,
                Token.Format => values.Format ?? throw new FileNameTemplateException("Výstupní formát není pro {Format} znám."),
                Token.Counter => values.Counter is int counter and >= 0 and <= MaxCounter ? counter.ToString("D" + counterDigits, CultureInfo.InvariantCulture)
                    : throw new FileNameTemplateException("Pořadové číslo pro {Counter} není k dispozici nebo je mimo rozsah."),
                Token.Date => values.Date is { } date ? date.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture)
                    : throw new FileNameTemplateException("Datum pro {Date} není k dispozici."),
                Token.Width => values.Width is int width and > 0 ? width.ToString(CultureInfo.InvariantCulture)
                    : throw new FileNameTemplateException("Šířku výsledku nelze předem určit, {Width} nelze použít."),
                _ => values.Height is int height and > 0 ? height.ToString(CultureInfo.InvariantCulture)
                    : throw new FileNameTemplateException("Výšku výsledku nelze předem určit, {Height} nelze použít."),
            });
            if (name.Length > 8192) throw new FileNameTemplateException("Název je příliš dlouhý.");
        }
        try { return ImageNamePlanner.Component(name.ToString(), MaxName); }
        catch (ArgumentException) { throw new FileNameTemplateException("Šablona dává prázdný název (po odstranění teček a mezer na okrajích nic nezůstane)."); }
    }

    private static bool Invalid(char c) => char.IsControl(c) || char.GetUnicodeCategory(c) == UnicodeCategory.Format ||
        c is '<' or '>' or '"' or '|' or '?' or '*';

    private static string Visible(char c) => char.IsControl(c) || char.GetUnicodeCategory(c) == UnicodeCategory.Format ? $"U+{(int)c:X4}" : c.ToString();

    public override string ToString() => Text;
}
