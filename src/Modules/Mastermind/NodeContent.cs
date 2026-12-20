using System.Globalization;
using System.Security.Cryptography;
using System.Text.Json.Serialization;
using RadimHub.Restore;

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
                // Accept Czech decimal comma or dot, and optional properly-grouped thousands separators (space / NBSP)
                if (!TryNormalizeNumberInput(trimmed, out var normalized)
                    || !decimal.TryParse(normalized, NumberStyles.AllowLeadingSign | NumberStyles.AllowDecimalPoint,
                        CultureInfo.InvariantCulture, out var number))
                {
                    stored = "";
                    error = "Zadejte platné číslo (např. 42, 12,5 nebo 1 250,5).";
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

    private static bool TryNormalizeNumberInput(string trimmed, out string normalized)
    {
        normalized = "";
        if (trimmed.Length == 0) return false;
        int pos = 0;
        string sign = "";
        if (trimmed[0] is '+' or '-')
        {
            sign = trimmed[0] == '-' ? "-" : "";
            pos = 1;
            if (pos >= trimmed.Length) return false;
        }
        string body = trimmed[pos..];
        int commaCount = body.Count(c => c == ',');
        int dotCount = body.Count(c => c == '.');
        if (commaCount + dotCount > 1) return false;

        int decIdx = commaCount == 1 ? body.IndexOf(',') : dotCount == 1 ? body.IndexOf('.') : -1;
        string intPart = decIdx >= 0 ? body[..decIdx] : body;
        string fracPart = decIdx >= 0 ? body[(decIdx + 1)..] : "";

        if (decIdx >= 0 && (fracPart.Length == 0 || !fracPart.All(char.IsAsciiDigit)))
            return false;
        if (intPart.Length == 0) return false;

        string cleanInt;
        if (intPart.Contains(' ') || intPart.Contains('\u00A0'))
        {
            var groups = intPart.Split([' ', '\u00A0'], StringSplitOptions.None);
            if (groups.Length < 2) return false;
            if (groups[0].Length is < 1 or > 3 || !groups[0].All(char.IsAsciiDigit)) return false;
            for (int i = 1; i < groups.Length; i++)
                if (groups[i].Length != 3 || !groups[i].All(char.IsAsciiDigit)) return false;
            cleanInt = string.Concat(groups);
        }
        else
        {
            if (!intPart.All(char.IsAsciiDigit)) return false;
            cleanInt = intPart;
        }

        normalized = decIdx >= 0 ? $"{sign}{cleanInt}.{fracPart}" : $"{sign}{cleanInt}";
        return true;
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
        other is not null && Bullet == other.Bullet && (Runs ?? []).SequenceEqual(other.Runs ?? []);

    public override int GetHashCode() => HashCode.Combine(Bullet, Runs?.Length ?? 0);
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
        other is not null && (Paragraphs ?? []).SequenceEqual(other.Paragraphs ?? []);

    public override int GetHashCode() => Paragraphs?.Length ?? 0;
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

internal sealed record AttachmentRef(Guid Id, string Name, long Size, string MediaType, string Sha256)
{
    internal const int MaxNameLength = 128;
    internal const int MaxMediaTypeLength = 128;
    internal const int MaxPerNode = 16;
    internal const int MaxPerDocument = 128;
    internal const int MaxSingleBytes = 4 * 1024 * 1024;
    internal const long MaxTotalUniqueBytes = 8L * 1024 * 1024;

    [JsonIgnore] public byte[]? Bytes { get; init; }

    [JsonIgnore]
    public bool Valid => Id != Guid.Empty
        && AttachmentRules.IsSafeDisplayName(Name)
        && Size is > 0 and <= MaxSingleBytes
        && MediaType is { Length: > 0 and <= MaxMediaTypeLength } && !MediaType.Any(char.IsControl)
        && AttachmentRules.IsValidSha256(Sha256);

    public bool Equals(AttachmentRef? other) =>
        other is not null && Id == other.Id && Name == other.Name && Size == other.Size
        && MediaType == other.MediaType && Sha256 == other.Sha256;

    public override int GetHashCode() => HashCode.Combine(Id, Name, Size, MediaType, Sha256);
}

internal static class AttachmentRules
{
    private static readonly HashSet<string> ReservedDeviceNames = new(StringComparer.OrdinalIgnoreCase)
    {
        "CON", "PRN", "AUX", "NUL", "CLOCK$",
        "COM0", "COM1", "COM2", "COM3", "COM4", "COM5", "COM6", "COM7", "COM8", "COM9", "COM¹", "COM²", "COM³",
        "LPT0", "LPT1", "LPT2", "LPT3", "LPT4", "LPT5", "LPT6", "LPT7", "LPT8", "LPT9", "LPT¹", "LPT²", "LPT³"
    };

    public static bool IsReservedWindowsName(string? name)
    {
        if (string.IsNullOrWhiteSpace(name)) return false;
        int dot = name.IndexOf('.');
        string head = (dot >= 0 ? name[..dot] : name).TrimEnd(' ');
        return head.Length > 0 && ReservedDeviceNames.Contains(head);
    }

    public static bool IsValidSha256(string? hex)
    {
        if (hex is not { Length: 64 }) return false;
        foreach (char c in hex)
            if (c is not ((>= '0' and <= '9') or (>= 'a' and <= 'f'))) return false;
        return true;
    }

    public static string ComputeSha256(byte[] bytes) =>
        Convert.ToHexString(SHA256.HashData(bytes)).ToLowerInvariant();

    public static bool IsSafeDisplayName(string? name)
    {
        if (string.IsNullOrWhiteSpace(name) || name.Length > AttachmentRef.MaxNameLength) return false;
        if (name != name.Trim() || name.EndsWith('.')) return false;
        if (name.Contains("..", StringComparison.Ordinal) || name.IndexOfAny(['/', '\\', ':', '*', '?', '"', '<', '>', '|']) >= 0)
            return false;
        if (name.Any(char.IsControl)) return false;
        if (IsReservedWindowsName(name)) return false;
        return true;
    }

    public static string SanitizeExportFileName(string? raw)
    {
        string normalizedInput = (raw ?? "").Replace('\\', '/');
        // Strip Windows ADS suffix if present in the last segment before taking filename
        string baseName = Path.GetFileName(normalizedInput);
        var chars = baseName.Select(c =>
            char.IsControl(c) || c is '/' or '\\' or ':' or '*' or '?' or '"' or '<' or '>' or '|' ? '_' : c).ToArray();
        string cleaned = new string(chars).Trim().TrimEnd('.');
        while (cleaned.Contains("..", StringComparison.Ordinal)) cleaned = cleaned.Replace("..", "_", StringComparison.Ordinal);
        cleaned = cleaned.Trim().TrimEnd('.');
        if (cleaned.Length == 0) cleaned = "priloha.bin";
        if (IsReservedWindowsName(cleaned))
            cleaned = "file_" + cleaned;
        if (cleaned.Length > AttachmentRef.MaxNameLength)
        {
            string ext = Path.GetExtension(cleaned);
            if (ext.Length > 16) ext = "";
            cleaned = cleaned[..Math.Max(1, AttachmentRef.MaxNameLength - ext.Length)].TrimEnd(' ', '.') + ext;
            if (IsReservedWindowsName(cleaned))
                cleaned = "file_" + cleaned[..Math.Min(cleaned.Length, AttachmentRef.MaxNameLength - 5)];
        }
        return IsSafeDisplayName(cleaned) ? cleaned : "priloha.bin";
    }

    public static string DetectMediaType(string fileName) => Path.GetExtension(fileName).ToLowerInvariant() switch
    {
        ".txt" => "text/plain",
        ".md" => "text/markdown",
        ".csv" => "text/csv",
        ".json" => "application/json",
        ".xml" => "application/xml",
        ".pdf" => "application/pdf",
        ".png" => "image/png",
        ".jpg" or ".jpeg" => "image/jpeg",
        ".webp" => "image/webp",
        ".zip" => "application/zip",
        _ => "application/octet-stream"
    };

    public static string FormatSize(long bytes)
    {
        if (bytes < 1024) return $"{bytes} B";
        if (bytes < 1024 * 1024) return $"{bytes / 1024.0:0.#} KiB";
        return $"{bytes / (1024.0 * 1024.0):0.##} MiB";
    }

    public static AttachmentRef FromFile(string path)
    {
        LocalStoragePath.Require(path);
        using var fs = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read);
        if (fs.Length is <= 0 or > AttachmentRef.MaxSingleBytes)
            throw new InvalidDataException($"Příloha musí být neprázdná a nejvýše {AttachmentRef.MaxSingleBytes / (1024 * 1024)} MiB.");
        byte[] bytes = new byte[fs.Length];
        fs.ReadExactly(bytes);
        if (fs.ReadByte() != -1) throw new InvalidDataException("Velikost souboru se během načítání změnila.");
        return FromBytes(Path.GetFileName(path), bytes);
    }

    public static AttachmentRef FromBytes(string originalFileName, byte[] bytes)
    {
        if (bytes is null || bytes.Length is <= 0 or > AttachmentRef.MaxSingleBytes)
            throw new InvalidDataException($"Příloha musí být neprázdná a nejvýše {AttachmentRef.MaxSingleBytes / (1024 * 1024)} MiB.");
        byte[] copy = (byte[])bytes.Clone();
        string safeName = SanitizeExportFileName(originalFileName);
        string sha = ComputeSha256(copy);
        return new AttachmentRef(Guid.NewGuid(), safeName, copy.Length, DetectMediaType(safeName), sha) { Bytes = copy };
    }

    public static void ExportToFile(AttachmentRef attachment, string destinationPath, bool overwrite = false)
    {
        LocalStoragePath.Require(destinationPath);
        if (attachment.Bytes == null || attachment.Bytes.Length != attachment.Size
            || ComputeSha256(attachment.Bytes) != attachment.Sha256)
            throw new InvalidDataException("Integrita dat přílohy neodpovídá kontrolnímu součtu SHA-256.");
        string dir = Path.GetDirectoryName(destinationPath) ?? throw new InvalidDataException("Neplatná cílová cesta.");
        Directory.CreateDirectory(dir);
        if (!overwrite && File.Exists(destinationPath))
            throw new IOException("Cílový soubor již existuje.");
        string temp = Path.Combine(dir, $"{Guid.NewGuid():N}.tmp");
        LocalStoragePath.Require(temp);
        using var output = new FileStream(temp, FileMode.CreateNew, FileAccess.Write, FileShare.None);
        try
        {
            output.Write(attachment.Bytes);
            output.Flush(true);
            output.Dispose();
            File.Move(temp, destinationPath, overwrite);
        }
        finally
        {
            output.Dispose();
            if (File.Exists(temp)) File.Delete(temp);
        }
    }
}

internal enum ViewMode { Standard = 0, Compact = 1, Expanded = 2 }

internal static class ViewModeRules
{
    public static string DisplayName(ViewMode mode) => mode switch
    {
        ViewMode.Compact => "Kompaktní",
        ViewMode.Expanded => "Rozšířený",
        _ => "Standardní"
    };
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

    internal static bool HasV5NodeContent(Node? n) =>
        n is not null && (
            n.Subtitle is { Length: > 0 }
            || n.Tags is { Length: > 0 }
            || n.Status is { Length: > 0 }
            || n.Progress.HasValue
            || n.Fields is { Length: > 0 }
            || n.RichNote != null
            || n.InternalLink != null
            || n.Attachments is { Length: > 0 });
}
