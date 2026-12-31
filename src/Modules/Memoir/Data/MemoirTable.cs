using System.Text;
using System.Text.Json.Serialization;

namespace RadimHub.Modules.Memoir.Data;

/// <summary>How the cells of a column are aligned.</summary>
public enum CellAlign { Left, Center, Right }

/// <summary>A column of a table: its width in logical pixels, which stretches or shrinks with the note, and its alignment.</summary>
public sealed record MemoirColumn(int Width, [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)] CellAlign Align = CellAlign.Left)
{
    public const int MinWidth = 40, MaxWidth = 1200, UsualWidth = 120;
}

/// <summary>
/// The table of a note (schema 3): plain text in rows of the same length. Never changed in place, and neither are its rows:
/// every change makes another table that shares the untouched rows, so a step of the history only keeps the two tables.
/// </summary>
public sealed record MemoirTable(bool Header, MemoirColumn[] Columns, string[][] Rows)
{
    public const int MaxRows = 200, MaxColumns = 20, MaxCell = 1000;

    internal bool IsValid => Columns is { Length: >= 1 and <= MaxColumns } && Rows is { Length: >= 1 and <= MaxRows } &&
        Columns.All(column => column is { Width: >= MemoirColumn.MinWidth and <= MemoirColumn.MaxWidth } && Enum.IsDefined(column.Align)) &&
        Rows.All(row => row is not null && row.Length == Columns.Length && row.All(cell => cell is { Length: <= MaxCell }));

    /// <summary>A new table: a header and two rows.</summary>
    internal static MemoirTable Empty() => Of([.. Enumerable.Range(0, 3).Select(_ => new[] { "", "", "" })]);

    /// <summary>A table of copied cells; its columns are about as wide as their texts and columns of amounts stand on the right.</summary>
    internal static MemoirTable Of(string[][] cells) => new(cells.Length > 1, [.. Enumerable.Range(0, cells[0].Length).Select(column =>
    {
        int longest = cells.Max(row => row[column].Length);
        string[] below = [.. cells.Skip(cells.Length > 1 ? 1 : 0).Select(row => row[column]).Where(cell => cell.Length > 0)];
        return new MemoirColumn(longest == 0 ? MemoirColumn.UsualWidth : Math.Clamp(28 + 8 * longest, 72, 280),
            below.Length > 0 && below.All(IsAmount) ? CellAlign.Right : CellAlign.Left);
    })], cells);

    /// <summary>A number with or without a unit, such as 14 m² or −3 450 Kč.</summary>
    private static bool IsAmount(string cell) => cell.Length <= 16 && char.IsAsciiDigit(cell.TrimStart('-', '−', '+', ' ').FirstOrDefault()) && cell.Count(char.IsLetter) <= 3;

    internal bool Same(MemoirTable other) => ReferenceEquals(this, other) || Header == other.Header && Columns.AsSpan().SequenceEqual(other.Columns) &&
        Rows.Length == other.Rows.Length && Rows.Zip(other.Rows).All(pair => ReferenceEquals(pair.First, pair.Second) || pair.First.AsSpan().SequenceEqual(pair.Second));

    /// <summary>The searchable text: one row per line.</summary>
    internal string ToText() => string.Join('\n', Rows.Select(row => string.Join(" · ", row.Where(cell => cell.Length > 0))));

    /// <summary>Another text of one cell.</summary>
    internal MemoirTable With(int row, int column, string text) => Fill(row, column, [[text]]);

    /// <summary>Writes an area from a cell on; what lies outside the table adds rows and columns.</summary>
    internal MemoirTable Fill(int row, int column, string[][] cells)
    {
        int width = Math.Max(Columns.Length, column + cells[0].Length), height = Math.Max(Rows.Length, row + cells.Length);
        MemoirColumn[] columns = width == Columns.Length ? Columns : [.. Columns, .. Enumerable.Range(0, width - Columns.Length).Select(_ => NewColumn())];
        var rows = new string[height][];
        for (int i = 0; i < height; i++)
        {
            string[]? old = i < Rows.Length ? Rows[i] : null;
            bool written = i >= row && i < row + cells.Length;
            if (old is not null && !written && old.Length == width) { rows[i] = old; continue; }
            rows[i] = [.. Enumerable.Range(0, width).Select(j => written && j >= column && j < column + cells[0].Length ? cells[i - row][j - column] : old is not null && j < old.Length ? old[j] : "")];
        }
        return this with { Columns = columns, Rows = rows };
    }

    private MemoirColumn NewColumn() => new(Math.Clamp((int)Columns.Average(column => column.Width), MemoirColumn.MinWidth, MemoirColumn.MaxWidth));

    internal MemoirTable InsertRow(int at) => this with { Rows = [.. Rows[..at], [.. Columns.Select(_ => "")], .. Rows[at..]] };
    internal MemoirTable InsertColumn(int at) => this with { Columns = [.. Columns[..at], NewColumn(), .. Columns[at..]], Rows = [.. Rows.Select(row => (string[])[.. row[..at], "", .. row[at..]])] };
    internal MemoirTable RemoveRows(int from, int count) => this with { Rows = [.. Rows[..from], .. Rows[(from + count)..]] };
    internal MemoirTable RemoveColumns(int from, int count) => Rearrange(columns => [.. columns[..from], .. columns[(from + count)..]]);

    /// <summary>Moves a group of rows or columns by one place.</summary>
    internal MemoirTable ShiftRows(int from, int count, int step) => this with { Rows = Shift(Rows, from, count, step) };
    internal MemoirTable ShiftColumns(int from, int count, int step) => Rearrange(columns => Shift(columns, from, count, step));

    private MemoirTable Rearrange(Func<int[], int[]> order)
    {
        int[] columns = order([.. Enumerable.Range(0, Columns.Length)]);
        return this with { Columns = [.. columns.Select(column => Columns[column])], Rows = [.. Rows.Select(row => (string[])[.. columns.Select(column => row[column])])] };
    }

    private static T[] Shift<T>(T[] all, int from, int count, int step)
    {
        var list = new List<T>(all);
        List<T> group = list.GetRange(from, count);
        list.RemoveRange(from, count);
        list.InsertRange(from + step, group);
        return [.. list];
    }

    // ---- Exchange with Excel ---------------------------------------------------------------------------------------

    /// <summary>
    /// The cells of a copied area: tabs between columns, lines between rows. A cell in quotation marks may hold both; a cell
    /// here has one line, so they become spaces. Shorter rows are filled up.
    /// </summary>
    internal static string[][] Parse(string text)
    {
        var rows = new List<List<string>> { new() };
        int at = 0;
        while (true)
        {
            int end;
            string cell;
            if (at < text.Length && text[at] == '"' && Closing(text, at) is int close and > 0)
            {
                cell = text[(at + 1)..close].Replace("\"\"", "\"");
                end = close + 1;
            }
            else
            {
                end = text.AsSpan(at).IndexOfAny('\t', '\r', '\n') is >= 0 and var length ? at + length : text.Length;
                cell = text[at..end];
            }
            rows[^1].Add(OneLine(cell));
            if (end >= text.Length) break;
            at = end + 1;
            if (text[end] == '\t') continue;
            if (text[end] == '\r' && at < text.Length && text[at] == '\n') at++;
            if (at >= text.Length) break; // the end of the last row
            rows.Add([]);
        }
        int width = rows.Max(row => row.Count);
        return [.. rows.Select(row => (string[])[.. row, .. Enumerable.Repeat("", width - row.Count)])];
    }

    /// <summary>The end of a quoted cell; Excel quotes only a cell with a tab or a line break, other quotation marks are text.</summary>
    private static int Closing(string text, int start)
    {
        bool needed = false;
        for (int i = start + 1; i < text.Length; i++)
        {
            if (text[i] is '\t' or '\n' or '\r') needed = true;
            if (text[i] != '"') continue;
            if (i + 1 < text.Length && text[i + 1] == '"') { i++; continue; }
            return needed && (i + 1 == text.Length || text[i + 1] is '\t' or '\r' or '\n') ? i : -1;
        }
        return -1;
    }

    /// <summary>The text as one line of a cell.</summary>
    internal static string OneLine(string text) => text.AsSpan().IndexOfAny('\t', '\r', '\n') < 0 ? text
        : string.Join(' ', text.Split(['\t', '\r', '\n'], StringSplitOptions.RemoveEmptyEntries));

    /// <summary>An area as Excel copies it.</summary>
    internal string Copy(int row, int column, int height, int width)
    {
        var text = new StringBuilder();
        for (int i = row; i < row + height; i++) text.AppendJoin('\t', Rows[i].Skip(column).Take(width).Select(OneLine)).Append("\r\n");
        return text.ToString();
    }

    internal static string LongCell => $"Do buňky se vejde nejvýš {MaxCell} znaků. Delší text patří do textové poznámky.";

    /// <summary>Why an area cannot be used, or null.</summary>
    internal static string? Refusal(int rows, int columns, string[][] cells) =>
        rows > MaxRows || columns > MaxColumns ? $"Tabulka může mít nejvýš {MaxRows} řádků a {MaxColumns} sloupců, tato by měla {rows} × {columns}. Vložte menší oblast."
        : cells.Any(row => row.Any(cell => cell.Length > MaxCell)) ? LongCell : null;
}
