using System.Text;
using System.Text.RegularExpressions;

namespace RadimHub.Harvester;

/// <summary>One row of the pasted table. Links keep the order of the columns.</summary>
public sealed record SourceRow(int Row, string Code, string Eprel, IReadOnlyList<string> Links);

/// <summary>Reads a table copied from Excel. The HTML form keeps addresses hidden under a text, the plain text is the fallback.</summary>
public static class PastedTable
{
    private sealed record Cell(string Text, string? Link);

    public static IReadOnlyList<SourceRow> Read(string? html, string? text)
    {
        var table = FromHtml(html);
        if (table.Count == 0) table = FromText(text ?? "");
        int first = table.FindIndex(row => row.Any(cell => cell.Text.Length > 0));
        if (first < 0) return [];

        int code = 0, eprel = 1;
        var header = table[first].Select(cell => Regex.Replace(cell.Text, @"[\s_-]", "").ToUpperInvariant()).ToList();
        bool named = header.Contains("SORTKOD") || header.Contains("EPREL") || header.Any(name => Regex.IsMatch(name, @"^URL\d*$"));
        if (named)
        {
            code = Math.Max(0, header.IndexOf("SORTKOD"));
            eprel = header.IndexOf("EPREL");
        }
        else if (table.All(row => row.Count < 2 || row[1].Text.Length == 0 || Address(row[1]))) eprel = -1; // Table without the EPREL column.

        var rows = new List<SourceRow>();
        for (int index = named ? first + 1 : first; index < table.Count; index++)
        {
            var row = table[index];
            string value = code < row.Count ? row[code].Text : "";
            var links = row.Where((_, column) => column != code && column != eprel).SelectMany(cell => Links(cell.Link ?? cell.Text)).Distinct().ToArray();
            string number = eprel >= 0 && eprel < row.Count ? row[eprel].Text : "";
            if (value.Length > 0 || links.Length > 0 || number.Length > 0) rows.Add(new(index + 1, value, number, links));
        }
        return rows;
    }

    private static bool Address(Cell cell) => cell.Link != null || Regex.IsMatch(cell.Text, "^https?:/", RegexOptions.IgnoreCase);

    /// <summary>More addresses in one cell can be separated by a semicolon, a space or a line, as in FileDownload.</summary>
    private static IEnumerable<string> Links(string value) => value.Split(';')
        .SelectMany(part => Regex.Split(part.Trim(), @"(?:\s|%20)+(?=https?:/)", RegexOptions.IgnoreCase))
        .Select(part => Regex.Replace(part.Trim(), "^(https?:)/(?!/)", "$1//", RegexOptions.IgnoreCase)).Where(part => part.Length > 0);

    private static List<List<Cell>> FromHtml(string? html)
    {
        var table = new List<List<Cell>>();
        if (html == null || Html.Parse(html).QuerySelector("table") is not { } source) return table;
        foreach (var row in source.QuerySelectorAll("tr"))
        {
            var cells = new List<Cell>();
            foreach (var cell in row.Children.Where(node => node.LocalName is "td" or "th"))
            {
                string? link = cell.QuerySelector("a[href]")?.GetAttribute("href")?.Trim();
                cells.Add(new(Clean(cell.TextContent), link != null && Regex.IsMatch(link, "^https?:/", RegexOptions.IgnoreCase) ? link : null));
                if (int.TryParse(cell.GetAttribute("colspan"), out int span)) for (int i = 1; i < Math.Min(span, 100); i++) cells.Add(new("", null));
            }
            table.Add(cells);
        }
        return table;
    }

    /// <summary>Cells separated by tabs. A cell with a line break or a quotation mark is quoted by Excel.</summary>
    private static List<List<Cell>> FromText(string text)
    {
        var table = new List<List<Cell>>();
        var row = new List<Cell>();
        var cell = new StringBuilder();
        bool quoted = false, start = true;
        for (int i = 0; i < text.Length; i++)
        {
            char c = text[i];
            if (quoted)
            {
                if (c != '"') cell.Append(c);
                else if (i + 1 < text.Length && text[i + 1] == '"') { cell.Append('"'); i++; }
                else quoted = false;
            }
            else if (c == '"' && start) { quoted = true; start = false; }
            else if (c is '\t' or '\n')
            {
                row.Add(new(Clean(cell.ToString()), null));
                cell.Clear();
                start = true;
                if (c == '\n') { table.Add(row); row = []; }
            }
            else { cell.Append(c); start = false; }
        }
        if (cell.Length > 0 || row.Count > 0) { row.Add(new(Clean(cell.ToString()), null)); table.Add(row); }
        return table;
    }

    private static string Clean(string value) => Regex.Replace(value.Replace('\u00A0', ' '), @"\s+", " ").Trim();
}
