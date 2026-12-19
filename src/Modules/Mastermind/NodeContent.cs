using System.Globalization;
using System.Text.Json.Serialization;

namespace RadimHub.Mastermind;

internal sealed record NodeTag(string Name, int? Color = null)
{
    internal const int MaxLength = 48;
    internal const int MaxPerNode = 16;

    [JsonIgnore]
    public bool Valid => !string.IsNullOrWhiteSpace(Name) && Name.Length <= MaxLength
        && Name == Name.Trim()
        && !Name.Any(char.IsControl)
        && (Color is null || Color.Value is >= 0 and <= 0xffffff);
}

internal enum CustomFieldType { Text, Number, Date, Boolean }

internal sealed record CustomField(string Name, CustomFieldType Type, string Value)
{
    internal const int MaxNameLength = 64;
    internal const int MaxValueLength = 512;
    internal const int MaxPerNode = 24;
    private static readonly CultureInfo Czech = CultureInfo.GetCultureInfo("cs-CZ");

    [JsonIgnore]
    public bool Valid => !string.IsNullOrWhiteSpace(Name) && Name.Length <= MaxNameLength
        && Name == Name.Trim()
        && !Name.Any(char.IsControl)
        && Enum.IsDefined(Type)
        && Value != null && Value.Length <= MaxValueLength
        && IsValidValue(Type, Value);

    public static bool IsValidValue(CustomFieldType type, string value)
    {
        if (value == null || value.Length > MaxValueLength) return false;
        return type switch
        {
            CustomFieldType.Text => !value.Any(c => char.IsControl(c) && c != '\t'),
            CustomFieldType.Number => value.Length == 0 || decimal.TryParse(
                value, NumberStyles.AllowLeadingSign | NumberStyles.AllowDecimalPoint,
                CultureInfo.InvariantCulture, out _),
            CustomFieldType.Date => value.Length == 0 || DateOnly.TryParseExact(
                value, "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out _),
            CustomFieldType.Boolean => value is "" or "true" or "false",
            _ => false
        };
    }

    public static string TypeDisplayName(CustomFieldType type) => type switch
    {
        CustomFieldType.Text => "Text",
        CustomFieldType.Number => "Číslo",
        CustomFieldType.Date => "Datum",
        CustomFieldType.Boolean => "Ano / Ne",
        _ => "Text"
    };

    public string FormatDisplay(CultureInfo? culture = null)
    {
        var c = culture ?? Czech;
        if (Value.Length == 0) return "—";
        return Type switch
        {
            CustomFieldType.Text => Value,
            CustomFieldType.Number => decimal.TryParse(
                Value, NumberStyles.AllowLeadingSign | NumberStyles.AllowDecimalPoint,
                CultureInfo.InvariantCulture, out var num)
                ? num.ToString("G29", c)
                : Value,
            CustomFieldType.Date => DateOnly.TryParseExact(
                Value, "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out var date)
                ? date.ToString("d. M. yyyy", c)
                : Value,
            CustomFieldType.Boolean => Value == "true" ? "Ano" : Value == "false" ? "Ne" : "—",
            _ => Value
        };
    }

    public static bool TryParseUserValue(CustomFieldType type, string input, out string stored, out string error)
    {
        error = "";
        string trimmed = (input ?? "").Trim();
        if (trimmed.Length == 0)
        {
            stored = "";
            return true;
        }
        switch (type)
        {
            case CustomFieldType.Text:
                if (trimmed.Length > MaxValueLength || trimmed.Any(c => char.IsControl(c) && c != '\t'))
                {
                    stored = "";
                    error = $"Text může mít nejvýše {MaxValueLength} znaků bez řídicích znaků.";
                    return false;
                }
                stored = trimmed;
                return true;

            case CustomFieldType.Number:
                // Accept Czech (comma) or invariant (dot) decimal separator without thousands ambiguity
                string normalized = trimmed.Replace(" ", "").Replace("\u00A0", "").Replace(',', '.');
                if (!decimal.TryParse(normalized, NumberStyles.AllowLeadingSign | NumberStyles.AllowDecimalPoint,
                    CultureInfo.InvariantCulture, out var number))
                {
                    stored = "";
                    error = "Zadejte platné číslo (např. 42 nebo 12,5).";
                    return false;
                }
                stored = number.ToString(CultureInfo.InvariantCulture);
                return true;

            case CustomFieldType.Date:
                string[] formats = ["yyyy-MM-dd", "d. M. yyyy", "d.M.yyyy", "dd.MM.yyyy", "dd. MM. yyyy"];
                if (!DateOnly.TryParseExact(trimmed, formats, Czech, DateTimeStyles.None, out var date)
                    && !DateOnly.TryParseExact(trimmed, formats, CultureInfo.InvariantCulture, DateTimeStyles.None, out date))
                {
                    stored = "";
                    error = "Zadejte platné datum bez času (např. 19. 12. 2026 nebo 2026-12-19).";
                    return false;
                }
                stored = date.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);
                return true;

            case CustomFieldType.Boolean:
                string lower = trimmed.ToLowerInvariant();
                if (lower is "true" or "ano" or "1" or "yes") { stored = "true"; return true; }
                if (lower is "false" or "ne" or "0" or "no") { stored = "false"; return true; }
                stored = "";
                error = "Zvolte Ano, Ne nebo ponechte prázdné.";
                return false;

            default:
                stored = "";
                error = "Nepodporovaný typ pole.";
                return false;
        }
    }

    public static bool TryConvertStoredValue(CustomFieldType from, CustomFieldType to, string stored, out string converted)
    {
        if (from == to || string.IsNullOrEmpty(stored))
        {
            converted = stored ?? "";
            return true;
        }
        if (to == CustomFieldType.Text)
        {
            converted = new CustomField("x", from, stored).FormatDisplay();
            if (converted == "—") converted = "";
            return true;
        }
        return TryParseUserValue(to, stored, out converted, out _);
    }
}

internal sealed record NoteRun(string Text, bool Bold = false, bool Italic = false, bool Underline = false)
{
    [JsonIgnore]
    public bool Valid => Text != null && !Text.Any(c => char.IsControl(c) && c != '\t');
}

internal sealed record NoteParagraph(NoteRun[] Runs, bool Bullet = false)
{
    public bool Equals(NoteParagraph? other) =>
        other is not null && Bullet == other.Bullet && Runs.SequenceEqual(other.Runs);

    public override int GetHashCode() => HashCode.Combine(Bullet, Runs.Length);
}

internal sealed record RichNote(NoteParagraph[] Paragraphs)
{
    internal const int MaxParagraphs = 500;
    internal const int MaxRunsTotal = 4000;
    internal const int MaxCharacters = 32000;

    [JsonIgnore]
    public bool HasFormatting => Paragraphs.Any(p => p.Bullet || p.Runs.Any(r => r.Bold || r.Italic || r.Underline));

    [JsonIgnore]
    public bool Valid
    {
        get
        {
            if (Paragraphs == null || Paragraphs.Length > MaxParagraphs) return false;
            int totalRuns = 0;
            int totalChars = 0;
            foreach (var p in Paragraphs)
            {
                if (p?.Runs == null) return false;
                if (p.Bullet) totalChars += 2;
                foreach (var r in p.Runs)
                {
                    if (r is not { Valid: true }) return false;
                    if (++totalRuns > MaxRunsTotal) return false;
                    totalChars += r.Text.Length;
                    if (totalChars > MaxCharacters) return false;
                }
            }
            if (Paragraphs.Length > 1) totalChars += Paragraphs.Length - 1;
            return totalChars <= MaxCharacters;
        }
    }

    public string ToPlainText()
    {
        if (Paragraphs.Length == 0) return "";
        return string.Join("\n", Paragraphs.Select(p =>
            (p.Bullet ? "• " : "") + string.Concat(p.Runs.Select(r => r.Text))));
    }

    public static RichNote FromPlainText(string text)
    {
        if (string.IsNullOrEmpty(text)) return new([]);
        var lines = text.ReplaceLineEndings("\n").Split('\n');
        var paras = lines.Select(line => new NoteParagraph(line.Length == 0 ? [] : [new NoteRun(line)], false)).ToArray();
        return new(paras);
    }

    public bool Equals(RichNote? other) =>
        other is not null && Paragraphs.SequenceEqual(other.Paragraphs);

    public override int GetHashCode() => Paragraphs.Length;
}

internal enum InternalLinkKind { Node, Sheet, Document }

internal sealed record InternalLink(
    InternalLinkKind Kind,
    Guid? TargetDocumentId = null,
    Guid? TargetSheetId = null,
    Guid? TargetNodeId = null,
    string? DocumentLocator = null,
    string Label = "")
{
    internal const int MaxLocatorLength = 4096;
    internal const int MaxLabelLength = 256;

    [JsonIgnore]
    public bool Valid => Enum.IsDefined(Kind)
        && Label != null && Label.Length <= MaxLabelLength && !Label.Any(char.IsControl)
        && Kind switch
        {
            InternalLinkKind.Node => TargetDocumentId == null && DocumentLocator == null
                && TargetNodeId is Guid nid && nid != Guid.Empty
                && (TargetSheetId == null || TargetSheetId.Value != Guid.Empty),
            InternalLinkKind.Sheet => TargetDocumentId == null && DocumentLocator == null
                && TargetNodeId == null
                && TargetSheetId is Guid sid && sid != Guid.Empty,
            InternalLinkKind.Document => TargetDocumentId is Guid did && did != Guid.Empty
                && DocumentLocator is { Length: > 0 and <= MaxLocatorLength }
                && !DocumentLocator.Any(char.IsControl)
                && DocumentLocator.EndsWith(".mmind", StringComparison.OrdinalIgnoreCase)
                && (TargetSheetId == null || TargetSheetId.Value != Guid.Empty)
                && (TargetNodeId == null || TargetNodeId.Value != Guid.Empty),
            _ => false
        };
}

internal static class InternalLinkResolver
{
    public static (Guid SheetId, Node Node)? FindNode(Map map, InternalLink link)
    {
        if (link.Kind != InternalLinkKind.Node || link.TargetNodeId is not Guid targetId) return null;
        foreach (var sheet in map.Sheets)
        {
            var found = sheet.Nodes.FirstOrDefault(n => n.Id == targetId);
            if (found != null) return (sheet.SheetId, found);
        }
        return null;
    }

    public static Sheet? FindSheet(Map map, InternalLink link)
    {
        if (link.Kind != InternalLinkKind.Sheet || link.TargetSheetId is not Guid sheetId) return null;
        return map.Sheets.FirstOrDefault(s => s.SheetId == sheetId);
    }

    public static InternalLink? Remap(InternalLink? link, Dictionary<Guid, Guid> copiedNodeIds, Guid targetSheetId)
    {
        if (link == null) return null;
        if (link.Kind == InternalLinkKind.Node && link.TargetNodeId is Guid tid && copiedNodeIds.TryGetValue(tid, out var mapped))
            return link with { TargetSheetId = targetSheetId, TargetNodeId = mapped };
        return link;
    }
}

internal static class NodeContentRules
{
    internal const int MaxSubtitleLength = 512;
    internal const int MaxStatusLength = 64;

    internal static readonly string[] StatusPresets =
    [
        "Nezahájeno",
        "Probíhá",
        "Hotovo",
        "Pozastaveno"
    ];

    internal static bool HasV5NodeContent(Node n) =>
        n.Subtitle.Length > 0
        || n.Tags.Length > 0
        || n.Status.Length > 0
        || n.Progress.HasValue
        || n.Fields.Length > 0
        || n.RichNote != null
        || n.InternalLink != null;
}
