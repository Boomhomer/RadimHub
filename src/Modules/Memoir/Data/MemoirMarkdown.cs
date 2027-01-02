using System.Text;
using System.Text.RegularExpressions;
using RadimHub.Restore;

namespace RadimHub.Modules.Memoir.Data;

/// <summary>Result of parsing a safe Markdown subset into a new Memoir page preview.</summary>
public sealed record MarkdownImportResult(string Title, List<MemoirNote> Notes, string[] Warnings);

/// <summary>
/// Safe Markdown subset export and import for Memoir 0.5.0 (MEM-KM-04).
/// No HTML execution, no external path/network access, plain UTF-8 text exchange with explicit fidelity warnings.
/// </summary>
public static partial class MemoirMarkdown
{
    public const int MaxImportBytes = 2 * 1024 * 1024;

    [GeneratedRegex(@"^\[([^\]]+)\]\((.+)\)$")]
    private static partial Regex StandaloneLinkRegex();

    [GeneratedRegex(@"^!\[([^\]]*)\]\((.+)\)$")]
    private static partial Regex StandaloneImageRegex();

    [GeneratedRegex(@"^[-*+]\s+\[([ xX])\]\s*(.*)$")]
    private static partial Regex ChecklistLineRegex();

    [GeneratedRegex(@"^>\s*\[!(NOTE|TIP|WARNING|IMPORTANT|CAUTION)\]\s*(.*)$", RegexOptions.IgnoreCase)]
    private static partial Regex CalloutMarkerRegex();

    [GeneratedRegex(@"<(script|iframe|object|embed|style|svg|html|body|form)\b", RegexOptions.IgnoreCase)]
    private static partial Regex RawHtmlTagRegex();

    // ---- Export ----------------------------------------------------------------------------------------------------

    public static string ExportPage(MemoirDocument doc, MemoirPage page, out string[] warnings)
    {
        var sb = new StringBuilder();
        var warns = new HashSet<string>(StringComparer.CurrentCulture);

        sb.Append("# ").AppendLine(SingleLine(page.Title));

        var tags = MemoirKnowledge.TagsOf(doc, page);
        if (tags.Count > 0)
        {
            sb.AppendLine();
            sb.Append("Štítky: ").AppendLine(string.Join(", ", tags.Select(t => $"`#{t.Name}`")));
        }

        if (page.Mode == PageMode.Board)
            warns.Add("Rozložení Nástěnky (polohy a velikosti karet) se v Markdownu nepřenáší; poznámky jsou zapsány v pořadí pod sebou.");

        foreach (MemoirNote note in page.Notes)
        {
            sb.AppendLine();
            switch (note.Kind)
            {
                case NoteKind.Text:
                case NoteKind.Sticky:
                    if (note.Kind == NoteKind.Sticky)
                        warns.Add("Barva barevných lístků se v Markdownu nepřenáší.");
                    if (!string.IsNullOrEmpty(note.Rtf))
                        warns.Add("Formátování textu (RTF barvy, písma a styly) bylo převedeno na prostý text.");
                    if (!string.IsNullOrWhiteSpace(note.Title))
                        sb.Append("## ").AppendLine(SingleLine(note.Title!)).AppendLine();
                    if (!string.IsNullOrWhiteSpace(note.Text))
                        sb.AppendLine(note.Text.ReplaceLineEndings("\n").TrimEnd());
                    break;

                case NoteKind.Checklist:
                    if (!string.IsNullOrWhiteSpace(note.Title))
                        sb.Append("## ").AppendLine(SingleLine(note.Title!)).AppendLine();
                    foreach (MemoirItem item in note.Items ?? [])
                        sb.Append(item.Done ? "- [x] " : "- [ ] ").AppendLine(SingleLine(item.Text));
                    break;

                case NoteKind.Callout:
                    if (!string.IsNullOrEmpty(note.Rtf))
                        warns.Add("Formátování textu (RTF barvy, písma a styly) bylo převedeno na prostý text.");
                    string? marker = note.Callout switch
                    {
                        CalloutKind.Info => "[!NOTE]",
                        CalloutKind.Tip => "[!TIP]",
                        CalloutKind.Warning => "[!WARNING]",
                        CalloutKind.Decision => "[!IMPORTANT]",
                        _ => null
                    };
                    if (marker is not null)
                    {
                        sb.Append("> ").Append(marker);
                        if (!string.IsNullOrWhiteSpace(note.Title))
                            sb.Append(' ').Append(SingleLine(note.Title!));
                        sb.AppendLine();
                    }
                    else if (!string.IsNullOrWhiteSpace(note.Title))
                    {
                        sb.Append("> **").Append(SingleLine(note.Title!)).AppendLine("**");
                    }
                    foreach (string line in (note.Text ?? "").ReplaceLineEndings("\n").Split('\n'))
                        sb.Append("> ").AppendLine(line);
                    break;

                case NoteKind.Table:
                    if (!string.IsNullOrWhiteSpace(note.Title))
                        sb.Append("## ").AppendLine(SingleLine(note.Title!)).AppendLine();
                    if (note.Table is { } table && table.Columns.Length > 0 && table.Rows.Length > 0)
                    {
                        int cols = table.Columns.Length;
                        string Row(string[] cells) => "| " + string.Join(" | ", Enumerable.Range(0, cols)
                            .Select(c => EscapeCell(c < cells.Length ? cells[c] : ""))) + " |";

                        if (table.Header)
                        {
                            sb.AppendLine(Row(table.Rows[0]));
                        }
                        else
                        {
                            sb.AppendLine(Row(Enumerable.Range(1, cols).Select(c => $"Sloupec {c}").ToArray()));
                        }
                        sb.Append("| ");
                        sb.Append(string.Join(" | ", table.Columns.Select(col => col.Align switch
                        {
                            CellAlign.Center => ":---:",
                            CellAlign.Right => "---:",
                            _ => "---"
                        })));
                        sb.AppendLine(" |");
                        int startRow = table.Header ? 1 : 0;
                        for (int r = startRow; r < table.Rows.Length; r++)
                            sb.AppendLine(Row(table.Rows[r]));
                    }
                    break;

                case NoteKind.Link:
                    if (note.Target is { } target)
                    {
                        if (MemoirTarget.Web(target) is not null)
                        {
                            string title = !string.IsNullOrWhiteSpace(note.Title) ? SingleLine(note.Title!) : MemoirTarget.Shown(target);
                            sb.Append('[').Append(title).Append("](").Append(target).AppendLine(")");
                        }
                        else if (MemoirTarget.IsInternal(target))
                        {
                            ResolvedLink resolved = MemoirKnowledge.ResolveInternalLink(doc, target);
                            string title = !string.IsNullOrWhiteSpace(note.Title) ? SingleLine(note.Title!) : resolved.DisplayTitle;
                            sb.Append("- Interní odkaz: **").Append(title).Append("**");
                            if (resolved.Found && resolved.Location.Length > 0)
                                sb.Append(" (").Append(resolved.Location).Append(')');
                            sb.AppendLine();
                            warns.Add("Interní odkazy Memoiru byly do Markdownu zapsány jako textová reference.");
                        }
                        else
                        {
                            string title = !string.IsNullOrWhiteSpace(note.Title) ? SingleLine(note.Title!) : MemoirTarget.NameOf(target);
                            sb.Append("- Odkaz na soubor: **").Append(title).Append("** (`").Append(target).AppendLine("`)");
                            warns.Add("Odkazy na místní soubory a složky jsou v Markdownu zapsány pouze jako textová cesta.");
                        }
                    }
                    break;

                case NoteKind.Image:
                    sb.Append("*[Obrázek: ").Append(SingleLine(note.Title ?? note.Media?.Name ?? "obrázek")).AppendLine("]*");
                    warns.Add("Vložené obrázky se do textového Markdownu nepřenášejí (zůstávají v nativní záloze a PDF exportu).");
                    break;

                case NoteKind.File:
                    sb.Append("*[Příloha: ").Append(SingleLine(note.Media?.Name ?? note.Title ?? "soubor")).AppendLine("]*");
                    warns.Add("Vložené přílohy se do textového Markdownu nepřenášejí.");
                    break;
            }
        }

        warnings = [.. warns];
        return sb.ToString();
    }

    public static void WriteMarkdownFile(string path, string markdown)
    {
        LocalStoragePath.Require(path);
        string dir = Path.GetDirectoryName(path) ?? throw new InvalidDataException("Neplatná cesta cílového souboru.");
        Directory.CreateDirectory(dir);
        string temp = Path.Combine(dir, $".memoir-md-{Guid.NewGuid():N}.tmp");
        try
        {
            File.WriteAllText(temp, markdown, new UTF8Encoding(encoderShouldEmitUTF8Identifier: false));
            File.Move(temp, path, overwrite: true);
        }
        finally
        {
            if (File.Exists(temp)) File.Delete(temp);
        }
    }

    // ---- Import ----------------------------------------------------------------------------------------------------

    public static MarkdownImportResult ReadMarkdownFile(string path)
    {
        LocalStoragePath.Require(path);
        var info = new FileInfo(path);
        if (!info.Exists) throw new FileNotFoundException("Soubor Markdown neexistuje.", path);
        if (info.Length > MaxImportBytes)
            throw new InvalidDataException("Soubor Markdown překračuje povolenou velikost 2 MiB.");
        string text = File.ReadAllText(path, Encoding.UTF8);
        string fallback = Path.GetFileNameWithoutExtension(path);
        return ParseMarkdown(text, string.IsNullOrWhiteSpace(fallback) ? "Import z Markdownu" : fallback);
    }

    public static MarkdownImportResult ParseMarkdown(string markdown, string fallbackTitle = "Import z Markdownu")
    {
        if (markdown is null) throw new InvalidDataException("Prázdný obsah Markdownu.");
        if (Encoding.UTF8.GetByteCount(markdown) > MaxImportBytes)
            throw new InvalidDataException("Obsah Markdownu překračuje povolenou velikost 2 MiB.");

        string[] lines = markdown.ReplaceLineEndings("\n").Split('\n');
        var warns = new HashSet<string>(StringComparer.CurrentCulture);
        var notes = new List<MemoirNote>();
        string? pageTitle = null;
        string? pendingHeading = null;
        int y = 24;

        void AddTextParagraph(List<string> paraLines)
        {
            if (paraLines.Count == 0) return;
            string joined = string.Join('\n', paraLines).Trim();
            paraLines.Clear();
            if (joined.Length == 0 && pendingHeading is null) return;
            notes.Add(new MemoirNote
            {
                Kind = NoteKind.Text,
                Title = pendingHeading,
                Text = joined,
                Rtf = "",
                X = 24,
                Y = y,
                Width = 560,
                Height = Math.Clamp(90 + joined.Count(c => c == '\n') * 22, MemoirDocument.MinHeight, 600)
            });
            pendingHeading = null;
            y += 140;
        }

        var paragraph = new List<string>();
        int i = 0;
        while (i < lines.Length)
        {
            string raw = lines[i];
            string trimmed = raw.Trim();

            if (RawHtmlTagRegex().IsMatch(trimmed))
            {
                warns.Add("Surové HTML prvky/skripty byly z bezpečnostních důvodů vynechány.");
                i++;
                continue;
            }

            // Blank line closes current paragraph
            if (trimmed.Length == 0)
            {
                AddTextParagraph(paragraph);
                i++;
                continue;
            }

            // Page title (# Heading) — first H1 becomes page title
            if (trimmed.StartsWith("# ", StringComparison.Ordinal) && pageTitle is null)
            {
                AddTextParagraph(paragraph);
                pageTitle = ClampName(trimmed[2..].Trim());
                i++;
                continue;
            }

            // Section heading (## or ###)
            if (trimmed.StartsWith("## ", StringComparison.Ordinal) || trimmed.StartsWith("### ", StringComparison.Ordinal))
            {
                AddTextParagraph(paragraph);
                if (pendingHeading is not null)
                    AddTextParagraph([""]);
                int cut = trimmed.IndexOf(' ');
                pendingHeading = ClampName(trimmed[(cut + 1)..].Trim());
                i++;
                continue;
            }

            // Image syntax ![alt](src) — never loads local disk or network
            if (StandaloneImageRegex().IsMatch(trimmed))
            {
                warns.Add("Odkazy na obrázky v Markdownu (![…](…)) se automaticky nenačítají z disku ani ze sítě.");
                i++;
                continue;
            }

            // Checklist block (- [ ] / - [x])
            if (ChecklistLineRegex().IsMatch(trimmed))
            {
                AddTextParagraph(paragraph);
                var items = new List<MemoirItem>();
                while (i < lines.Length && ChecklistLineRegex().Match(lines[i].Trim()) is { Success: true } m)
                {
                    if (items.Count < MemoirDocument.MaxItems)
                    {
                        string itemText = m.Groups[2].Value.Trim();
                        if (itemText.Length > MemoirDocument.MaxItemText) itemText = itemText[..MemoirDocument.MaxItemText];
                        items.Add(new MemoirItem { Done = m.Groups[1].Value is "x" or "X", Text = itemText });
                    }
                    else
                    {
                        warns.Add($"Checklist přesáhl limit {MemoirDocument.MaxItems} položek; přebytečné položky byly vynechány.");
                    }
                    i++;
                }
                if (items.Count > 0)
                {
                    notes.Add(new MemoirNote
                    {
                        Kind = NoteKind.Checklist,
                        Title = pendingHeading,
                        Items = items,
                        Text = MemoirNote.ItemsText(items),
                        X = 24,
                        Y = y,
                        Width = 540,
                        Height = Math.Clamp(90 + items.Count * 28, MemoirDocument.MinHeight, 800)
                    });
                    pendingHeading = null;
                    y += 160;
                }
                continue;
            }

            // GFM Table
            if (trimmed.StartsWith('|') && i + 1 < lines.Length && IsTableSeparator(lines[i + 1].Trim()))
            {
                AddTextParagraph(paragraph);
                string[] headerCells = SplitTableRow(trimmed);
                CellAlign[] aligns = ParseTableAlignments(lines[i + 1].Trim(), headerCells.Length);
                var rows = new List<string[]> { headerCells };
                i += 2;
                while (i < lines.Length && lines[i].Trim().StartsWith('|'))
                {
                    if (rows.Count < MemoirTable.MaxRows)
                        rows.Add(FitRow(SplitTableRow(lines[i].Trim()), headerCells.Length));
                    else
                        warns.Add($"Tabulka přesáhla limit {MemoirTable.MaxRows} řádků.");
                    i++;
                }
                int colCount = Math.Min(headerCells.Length, MemoirTable.MaxColumns);
                if (headerCells.Length > MemoirTable.MaxColumns)
                    warns.Add($"Tabulka přesáhla limit {MemoirTable.MaxColumns} sloupců; nadbytečné sloupce byly zkráceny.");
                var columns = Enumerable.Range(0, colCount).Select(c => new MemoirColumn(150, aligns[c])).ToArray();
                string[][] normalizedRows = rows.Select(r => Enumerable.Range(0, colCount).Select(c =>
                {
                    string val = c < r.Length ? r[c] : "";
                    return val.Length > MemoirTable.MaxCell ? val[..MemoirTable.MaxCell] : val;
                }).ToArray()).ToArray();
                if (colCount > 0 && normalizedRows.Length > 0)
                {
                    var table = new MemoirTable(Header: true, columns, normalizedRows);
                    notes.Add(new MemoirNote
                    {
                        Kind = NoteKind.Table,
                        Title = pendingHeading,
                        Table = table,
                        Text = table.ToText(),
                        X = 24,
                        Y = y,
                        Width = 560,
                        Height = Math.Clamp(90 + normalizedRows.Length * 32, MemoirDocument.MinHeight, 800)
                    });
                    pendingHeading = null;
                    y += 180;
                }
                continue;
            }

            // Callout / Blockquote (> ...)
            if (trimmed.StartsWith('>'))
            {
                AddTextParagraph(paragraph);
                CalloutKind kind = CalloutKind.Quote;
                string? calloutTitle = pendingHeading;
                var body = new List<string>();
                Match markerMatch = CalloutMarkerRegex().Match(trimmed);
                if (markerMatch.Success)
                {
                    kind = markerMatch.Groups[1].Value.ToUpperInvariant() switch
                    {
                        "NOTE" => CalloutKind.Info,
                        "TIP" => CalloutKind.Tip,
                        "WARNING" or "CAUTION" => CalloutKind.Warning,
                        "IMPORTANT" => CalloutKind.Decision,
                        _ => CalloutKind.Info
                    };
                    string extra = markerMatch.Groups[2].Value.Trim();
                    if (extra.Length > 0) calloutTitle = ClampName(extra);
                    i++;
                }
                while (i < lines.Length && lines[i].Trim().StartsWith('>'))
                {
                    string qLine = lines[i].Trim();
                    qLine = qLine.Length > 1 && qLine[1] == ' ' ? qLine[2..] : qLine[1..];
                    body.Add(qLine);
                    i++;
                }
                string bodyText = string.Join('\n', body).Trim();
                notes.Add(new MemoirNote
                {
                    Kind = NoteKind.Callout,
                    Callout = kind,
                    Title = calloutTitle,
                    Text = bodyText,
                    Rtf = "",
                    X = 24,
                    Y = y,
                    Width = 540,
                    Height = Math.Clamp(96 + body.Count * 22, MemoirDocument.MinHeight, 500)
                });
                pendingHeading = null;
                y += 140;
                continue;
            }

            // Standalone web link [Label](https://...)
            if (StandaloneLinkRegex().Match(trimmed) is { Success: true } linkMatch)
            {
                string linkLabel = linkMatch.Groups[1].Value.Trim();
                string linkUrl = linkMatch.Groups[2].Value.Trim();
                if (MemoirTarget.From(linkUrl) is { } validTarget && MemoirTarget.Web(validTarget) is not null)
                {
                    AddTextParagraph(paragraph);
                    notes.Add(new MemoirNote
                    {
                        Kind = NoteKind.Link,
                        Title = ClampName(linkLabel.Length > 0 ? linkLabel : pendingHeading ?? MemoirTarget.NameOf(validTarget)),
                        Target = validTarget,
                        Text = validTarget,
                        X = 24,
                        Y = y,
                        Width = 420,
                        Height = MemoirDocument.RowHeight
                    });
                    pendingHeading = null;
                    y += 80;
                    i++;
                    continue;
                }
                else
                {
                    warns.Add($"Odkaz „{linkUrl}“ nemá povolenou webovou adresu http/https a byl převeden na prostý text.");
                    if (linkLabel.Length > 0) paragraph.Add(linkLabel);
                    i++;
                    continue;
                }
            }

            // Fenced code block ``` ... ```
            if (trimmed.StartsWith("```", StringComparison.Ordinal))
            {
                AddTextParagraph(paragraph);
                i++;
                var codeLines = new List<string>();
                while (i < lines.Length && !lines[i].Trim().StartsWith("```", StringComparison.Ordinal))
                {
                    codeLines.Add(lines[i]);
                    i++;
                }
                if (i < lines.Length) i++;
                AddTextParagraph(codeLines);
                continue;
            }

            paragraph.Add(raw);
            i++;
        }

        AddTextParagraph(paragraph);
        if (pendingHeading is not null) AddTextParagraph([""]);

        PlaceInColumns(notes);
        string finalTitle = !string.IsNullOrWhiteSpace(pageTitle) ? pageTitle! : ClampName(fallbackTitle);
        return new(finalTitle, notes, [.. warns]);
    }

    /// <summary>
    /// A long text continues in the next column of the board. Windows places no control beyond 32 767 pixels, so a column ends far
    /// above the limit of a saved position and leaves room for the scale of the screen and the zoom. A very long text gets higher
    /// columns, so that the board does not grow only to the right.
    /// </summary>
    private static void PlaceInColumns(List<MemoirNote> notes)
    {
        const int left = 24, top = 24, step = 600, column = 8000, gap = 24;
        // A note with more lines than usual takes the height it has, otherwise the next one would lie over it.
        int[] rows = [.. notes.Select((note, i) => Math.Max(note.Height + gap, i + 1 < notes.Count ? notes[i + 1].Y - note.Y : 0))];
        double height = Math.Max(column, Math.Sqrt(rows.Sum(row => (double)row) * step));
        int x = left, y = top;
        for (int i = 0; i < notes.Count; i++)
        {
            if (y > top && y + notes[i].Height > height) (x, y) = (x + step, top);
            if (x > MemoirDocument.MaxPosition || y > MemoirDocument.MaxPosition)
                throw new InvalidDataException("Soubor Markdown má příliš mnoho odstavců na jednu stránku. Rozdělte ho na více souborů.");
            (notes[i].X, notes[i].Y) = (x, y);
            y += rows[i];
        }
    }

    private static string SingleLine(string text) => (text ?? "").ReplaceLineEndings(" ").Trim();

    private static string ClampName(string text)
    {
        string clean = SingleLine(text);
        if (clean.Length == 0) return "Bez názvu";
        return clean.Length <= MemoirDocument.MaxName ? clean : clean[..MemoirDocument.MaxName];
    }

    private static string EscapeCell(string value) =>
        (value ?? "").ReplaceLineEndings(" ").Replace("|", "\\|").Trim();

    private static string[] SplitTableRow(string line)
    {
        string inner = line.Trim();
        if (inner.StartsWith('|')) inner = inner[1..];
        if (inner.EndsWith('|') && !inner.EndsWith("\\|", StringComparison.Ordinal)) inner = inner[..^1];
        var cells = new List<string>();
        var current = new StringBuilder();
        for (int i = 0; i < inner.Length; i++)
        {
            if (inner[i] == '\\' && i + 1 < inner.Length && inner[i + 1] == '|')
            {
                current.Append('|');
                i++;
            }
            else if (inner[i] == '|')
            {
                cells.Add(current.ToString().Trim());
                current.Clear();
            }
            else current.Append(inner[i]);
        }
        cells.Add(current.ToString().Trim());
        return [.. cells];
    }

    private static bool IsTableSeparator(string line)
    {
        if (!line.StartsWith('|')) return false;
        string[] parts = SplitTableRow(line);
        return parts.Length > 0 && parts.All(p => p.Length >= 3 && p.All(c => c is '-' or ':' or ' '));
    }

    private static CellAlign[] ParseTableAlignments(string line, int count)
    {
        string[] parts = SplitTableRow(line);
        var result = new CellAlign[count];
        for (int i = 0; i < count; i++)
        {
            string p = i < parts.Length ? parts[i].Trim() : "---";
            bool left = p.StartsWith(':'), right = p.EndsWith(':');
            result[i] = left && right ? CellAlign.Center : right ? CellAlign.Right : CellAlign.Left;
        }
        return result;
    }

    private static string[] FitRow(string[] row, int count)
    {
        var fitted = new string[count];
        for (int i = 0; i < count; i++) fitted[i] = i < row.Length ? row[i] : "";
        return fitted;
    }
}
