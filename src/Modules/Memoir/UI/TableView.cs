using System.ComponentModel;
using System.Drawing.Drawing2D;
using System.Runtime.InteropServices;
using RadimHub.Controls;
using RadimHub.Modules.Memoir.Data;

namespace RadimHub.Modules.Memoir.UI;

/// <summary>
/// The table of a note. The cells are painted, one text box serves the cell that is being written. The keyboard has two states
/// as in Excel: on a cell (arrows move, with Shift they select an area, any letter overwrites, F2 writes, Delete empties) and in
/// its text (Esc returns to the cell). Tab and Enter go on to the next cell in both. The columns fill the width of the note;
/// when even narrow ones do not fit, the table scrolls sideways. Changes go straight into the shared note;
/// <see cref="Edited"/> carries the table as it was before.
/// </summary>
internal sealed class TableView : Panel
{
    private const int RowHeight = 33, Side = 11, Narrow = 72, Corner = 8, TallestView = 20_000;
    private const TextFormatFlags Flags = TextFormatFlags.WordBreak | TextFormatFlags.TextBoxControl | TextFormatFlags.NoPadding | TextFormatFlags.NoPrefix;
    private readonly MemoirNote _note;
    private readonly ChecklistView.ItemBox _box = new() { Name = "TableCell", BorderStyle = BorderStyle.None, Multiline = true, AcceptsReturn = false, WordWrap = true, MaxLength = MemoirTable.MaxCell, Visible = false };
    private MemoirPalette _palette = MemoirPalette.For(true);
    private Font _bold;
    private int[] _lefts = [0], _tops = [0];
    private Dictionary<string[], int> _heights = [];
    private (int[] Lefts, Font Font)? _measured;
    private MemoirColumn[]? _preview;
    private int _row, _column, _anchorRow, _anchorColumn, _border = -1;
    private Size _laid;
    private bool _editing, _loading, _selecting, _editOnUp, _wide, _tall;
    private Point _press;
    private int[] _pressLefts = [];

    public TableView(MemoirNote note)
    {
        _note = note;
        Name = "NoteTable";
        AutoScroll = true;
        TabStop = true;
        AccessibleRole = AccessibleRole.Table;
        SetStyle(ControlStyles.Selectable | ControlStyles.OptimizedDoubleBuffer | ControlStyles.AllPaintingInWmPaint | ControlStyles.UserPaint | ControlStyles.ResizeRedraw, true);
        _bold = new Font(Font, FontStyle.Bold);
        Controls.Add(_box);
        _box.TextChanged += (_, _) => Typed();
        _box.KeyDown += BoxKeyDown;
        _box.Leave += (_, _) => EndEdit(refocus: false);
        _box.Pasting = PasteArea;
        _box.TooLong += () => Refused?.Invoke(MemoirTable.LongCell);
        Describe();
    }

    private MemoirTable Table => _note.Table!;
    private MemoirColumn[] Columns => _preview ?? Table.Columns;

    /// <summary>The table changed: its previous state, the cell that is being typed, and whether its rows, columns or look changed.</summary>
    public event Action<MemoirTable, (int Row, int Column)?, bool>? Edited;
    /// <summary>The rows need another height.</summary>
    public event Action? HeightChanged;
    /// <summary>The keyboard moved to this part of the view.</summary>
    public event Action<Rectangle>? RowShown;
    /// <summary>Another cell is chosen.</summary>
    public event Action? CellChanged;
    public event Action<Point>? MenuRequested;
    /// <summary>A paste could not be used; the text says why.</summary>
    public event Action<string>? Refused;

    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    public bool ReadOnly { get; set { if (field == value) return; field = value; _box.ReadOnly = value; if (value) EndEdit(refocus: false); Invalidate(); } }
    /// <summary>Rows and columns can be added, removed, moved and resized; on Home only the cells are written.</summary>
    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    public bool CanShape { get; set; } = true;
    /// <summary>Takes a message that belongs to the whole note, not to a cell.</summary>
    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    public Func<Message, bool>? Pick { get; set; }
    internal TextBox Box => _box;
    internal bool Editing => _editing;
    internal bool Resizing => _border >= 0;
    internal (int Row, int Column) Cell => (_row, _column);
    /// <summary>The selected area; a single cell most of the time.</summary>
    internal (int Row, int Column, int Rows, int Columns) Area =>
        (Math.Min(_row, _anchorRow), Math.Min(_column, _anchorColumn), Math.Abs(_row - _anchorRow) + 1, Math.Abs(_column - _anchorColumn) + 1);

    /// <summary>The zoom of the board; the font of the cells comes with it.</summary>
    internal float Zoom { get; private set; } = 1;
    internal void SetZoom(float zoom, Font font)
    {
        Zoom = zoom;
        Font = font;
        Relayout();
    }

    protected override void OnFontChanged(EventArgs e)
    {
        base.OnFontChanged(e);
        Font old = _bold;
        _bold = new Font(Font, FontStyle.Bold);
        old?.Dispose();
    }

    private int Px(float logical) => (int)Math.Round(logical * Zoom * DeviceDpi / 96f);

    public void ApplyPalette(MemoirPalette palette, Color surface)
    {
        _palette = palette;
        BackColor = surface;
        _box.ForeColor = palette.Text;
        PaintBox();
        PanelScroll.ApplyTheme(this, palette.Dark);
        Invalidate();
    }

    private void PaintBox()
    {
        _box.BackColor = IsHead(_row) ? _palette.TableHead : BackColor;
        _box.Font = IsHead(_row) ? _bold : Font;
        _box.TextAlign = Table.Columns[_column].Align switch { CellAlign.Center => HorizontalAlignment.Center, CellAlign.Right => HorizontalAlignment.Right, _ => HorizontalAlignment.Left };
    }

    private bool IsHead(int row) => row == 0 && Table.Header;

    // ---- Layout ----------------------------------------------------------------------------------------------------

    /// <summary>
    /// The edges of the columns: they stretch or shrink to the width, but a column does not get narrower than <see cref="Narrow"/>
    /// unless the user made it so. When that is not enough, they keep their own widths and the table is wider than the note.
    /// </summary>
    private int[] Fit(int width)
    {
        double[] own = [.. Columns.Select(column => (double)Px(column.Width))], shown = [.. own];
        double[] least = [.. own.Select(wide => Math.Min(wide, Px(Narrow)))];
        if (own.Sum() <= width || least.Sum() <= width)
        {
            var narrow = new HashSet<int>();
            while (true)
            {
                double scale = (width - narrow.Sum(i => least[i])) / Enumerable.Range(0, own.Length).Where(i => !narrow.Contains(i)).Sum(i => own[i]);
                int[] tight = [.. Enumerable.Range(0, own.Length).Where(i => !narrow.Contains(i) && own[i] * scale < least[i] - .001)];
                if (tight.Length == 0 || tight.Length + narrow.Count == own.Length)
                {
                    for (int i = 0; i < own.Length; i++) shown[i] = narrow.Contains(i) ? least[i] : own[i] * scale;
                    break;
                }
                narrow.UnionWith(tight);
            }
        }
        var lefts = new int[own.Length + 1];
        double edge = 0;
        for (int i = 0; i < own.Length; i++) { edge += shown[i]; lefts[i + 1] = (int)Math.Round(edge); }
        return lefts;
    }

    private int[] Measure(int[] lefts)
    {
        MemoirTable table = Table;
        if (_measured is not { } last || last.Font != Font || !last.Lefts.AsSpan().SequenceEqual(lefts)) { _heights = []; _measured = (lefts, Font); }
        var heights = new Dictionary<string[], int>(table.Rows.Length);
        var tops = new int[table.Rows.Length + 1];
        for (int i = 0; i < table.Rows.Length; i++)
        {
            string[] row = table.Rows[i];
            if (IsHead(i) || !_heights.TryGetValue(row, out int height))
            {
                height = Px(RowHeight);
                for (int j = 0; j < row.Length; j++)
                    if (row[j].Length > 0)
                        height = Math.Max(height, TextRenderer.MeasureText(row[j], IsHead(i) ? _bold : Font, new Size(Math.Max(Px(8), lefts[j + 1] - lefts[j] - 2 * Px(Side)), int.MaxValue), Flags).Height + 2 * Px(7)); // the same rounding as in TextBounds
            }
            if (!IsHead(i)) heights[row] = height;
            tops[i + 1] = tops[i] + height;
        }
        _heights = heights;
        return tops;
    }

    /// <summary>The height a page gives the table; an extremely tall one scrolls inside.</summary>
    public int ContentHeight(int width)
    {
        int[] lefts = Fit(width);
        return Math.Min(TallestView, Measure(lefts)[^1] + (lefts[^1] > width ? SystemInformation.HorizontalScrollBarHeight : 0));
    }

    /// <summary>
    /// The edges of the cells and the scroll bars they need, decided from the whole size: with the present bars counted in,
    /// each of them could keep the other one.
    /// </summary>
    private void Arrange()
    {
        int width = Width;
        void Lay() { _lefts = Fit(width); _tops = Measure(_lefts); _wide = _lefts[^1] > width; }
        Lay();
        _tall = _tops[^1] > Height - (_wide ? SystemInformation.HorizontalScrollBarHeight : 0);
        if (!_tall) return;
        width -= SystemInformation.VerticalScrollBarWidth;
        Lay();
    }

    /// <summary>Shows the current table of the note after it changed anywhere.</summary>
    public void Relayout()
    {
        int before = _tops[^1];
        bool wide = _wide;
        MemoirTable table = Table;
        Arrange();
        _laid = Size;
        AutoScrollMinSize = new(_wide ? _lefts[^1] : 0, _tall ? _tops[^1] : 0);
        bool gone = _row >= table.Rows.Length || _column >= table.Columns.Length;
        (_row, _anchorRow) = (Math.Min(_row, table.Rows.Length - 1), Math.Min(_anchorRow, table.Rows.Length - 1));
        (_column, _anchorColumn) = (Math.Min(_column, table.Columns.Length - 1), Math.Min(_anchorColumn, table.Columns.Length - 1));
        if (_editing && gone) EndEdit(refocus: true);
        if (_editing)
        {
            string text = table.Rows[_row][_column];
            if (_box.Text != text) { _loading = true; _box.Text = text; _box.SelectionStart = _box.TextLength; _loading = false; }
            PlaceBox();
        }
        Describe();
        Invalidate();
        if (_tops[^1] != before || wide != _wide) HeightChanged?.Invoke();
    }

    protected override void OnLayout(LayoutEventArgs e)
    {
        // First, because the base shows the scroll bars from the size that is set here.
        if (_note is not null && _laid != Size) Relayout();
        base.OnLayout(e);
    }

    // Without a window the base counts in the scroll bars it had before, though they take no space yet, and could drop a needed one.
    protected override void OnHandleCreated(EventArgs e) { base.OnHandleCreated(e); PerformLayout(); }

    internal Rectangle CellBounds(int row, int column) => new(_lefts[column] + AutoScrollPosition.X, _tops[row] + AutoScrollPosition.Y, _lefts[column + 1] - _lefts[column], _tops[row + 1] - _tops[row]);

    internal Rectangle TextBounds(int row, int column)
    {
        Rectangle cell = CellBounds(row, column);
        int line = (IsHead(row) ? _bold : Font).Height, top = cell.Height <= Px(RowHeight) ? Math.Max(0, (cell.Height - line) / 2) : Px(7);
        return new(cell.X + Px(Side), cell.Y + top, Math.Max(Px(8), cell.Width - 2 * Px(Side)), Math.Max(line, cell.Height - 2 * top));
    }

    private void PlaceBox()
    {
        PaintBox();
        _box.Bounds = TextBounds(_row, _column);
    }

    private void ShowCell()
    {
        Rectangle cell = CellBounds(_row, _column);
        int x = -AutoScrollPosition.X, y = -AutoScrollPosition.Y;
        int left = cell.Left < 0 ? x + cell.Left : cell.Right > ClientSize.Width ? x + Math.Min(cell.Left, cell.Right - ClientSize.Width) : x;
        int top = cell.Top < 0 ? y + cell.Top : cell.Bottom > ClientSize.Height ? y + Math.Min(cell.Top, cell.Bottom - ClientSize.Height) : y;
        if (left != x || top != y) { AutoScrollPosition = new(left, top); if (_editing) PlaceBox(); Invalidate(); }
        RowShown?.Invoke(CellBounds(_row, _column));
    }

    // The cells decide what is visible, not the focused text box.
    protected override Point ScrollToControl(Control activeControl) => DisplayRectangle.Location;

    // ---- Changes ---------------------------------------------------------------------------------------------------

    private void Set(MemoirTable next, (int, int)? typed = null, bool shape = false)
    {
        MemoirTable before = Table;
        if (ReadOnly || shape && !CanShape || next.Same(before)) return;
        _note.Table = next;
        _note.Text = next.ToText();
        Relayout();
        Edited?.Invoke(before, typed, shape);
    }

    /// <summary>Changes the rows, the columns or the look and selects a cell of the result.</summary>
    private void Shape(MemoirTable next, int row, int column, int rows = 1, int columns = 1)
    {
        if (ReadOnly || !CanShape || !next.IsValid) return;
        EndEdit(refocus: true);
        Set(next, shape: true);
        SelectArea(row, column, rows, columns);
    }

    internal bool CanInsertRow => Table.Rows.Length < MemoirTable.MaxRows;
    internal bool CanInsertColumn => Table.Columns.Length < MemoirTable.MaxColumns;
    internal void InsertRow(bool below) { int at = below ? Area.Row + Area.Rows : Area.Row; Shape(Table.InsertRow(at), at, _column); }
    internal void InsertColumn(bool right) { int at = right ? Area.Column + Area.Columns : Area.Column; Shape(Table.InsertColumn(at), _row, at); }
    internal bool CanRemoveRows => Area.Rows < Table.Rows.Length;
    internal bool CanRemoveColumns => Area.Columns < Table.Columns.Length;
    internal void RemoveRows() { if (CanRemoveRows) Shape(Table.RemoveRows(Area.Row, Area.Rows), Math.Min(Area.Row, Table.Rows.Length - Area.Rows - 1), _column); }
    internal void RemoveColumns() { if (CanRemoveColumns) Shape(Table.RemoveColumns(Area.Column, Area.Columns), _row, Math.Min(Area.Column, Table.Columns.Length - Area.Columns - 1)); }
    internal bool CanShiftRows(int step) => Area.Row + step >= 0 && Area.Row + Area.Rows + step <= Table.Rows.Length;
    internal bool CanShiftColumns(int step) => Area.Column + step >= 0 && Area.Column + Area.Columns + step <= Table.Columns.Length;
    internal void ShiftRows(int step) { if (CanShiftRows(step)) Shape(Table.ShiftRows(Area.Row, Area.Rows, step), Area.Row + step, Area.Column, Area.Rows, Area.Columns); }
    internal void ShiftColumns(int step) { if (CanShiftColumns(step)) Shape(Table.ShiftColumns(Area.Column, Area.Columns, step), Area.Row, Area.Column + step, Area.Rows, Area.Columns); }
    internal void ToggleHeader() => Look(Table with { Header = !Table.Header });
    internal void SetAlign(CellAlign align) => Look(Table with { Columns = [.. Table.Columns.Select((column, i) => i >= Area.Column && i < Area.Column + Area.Columns ? column with { Align = align } : column)] });

    /// <summary>The cells stay where they are, so the writing goes on.</summary>
    private void Look(MemoirTable next) => Set(next, shape: true);

    internal void Copy()
    {
        var (row, column, rows, columns) = Area;
        string text = Table.Copy(row, column, rows, columns);
        if (rows == 1 && columns == 1) text = Table.Rows[row][column];
        try { if (text.Length > 0) Clipboard.SetText(text); }
        catch (ExternalException) { } // another program holds the clipboard
    }

    /// <summary>Empties the selected cells in one step.</summary>
    internal void Clear()
    {
        var (row, column, rows, columns) = Area;
        Set(Table.Fill(row, column, Block(rows, columns, "")));
    }

    private static string[][] Block(int rows, int columns, string text) => [.. Enumerable.Range(0, rows).Select(_ => Enumerable.Repeat(text, columns).ToArray())];

    /// <summary>The copied text for the cells, null when files or anything else come first.</summary>
    private static string? Copied()
    {
        try { return !Clipboard.ContainsFileDropList() && Clipboard.ContainsText() ? Clipboard.GetText() : null; }
        catch (ExternalException) { return null; }
    }

    /// <summary>A paste into the text of a cell: an area of cells fills the table, a single one goes to the caret.</summary>
    private bool PasteArea()
    {
        if (ReadOnly || Copied() is not { Length: > 0 } text) return false;
        string[][] cells = MemoirTable.Parse(text);
        if (cells.Length == 1 && cells[0].Length == 1) _box.Insert(cells[0][0]); // Excel puts a cell with a line break in quotation marks
        else Paste(cells);
        return true;
    }

    /// <summary>
    /// Writes the copied cells from the first selected one on. A single text fills the whole selection. Rows and columns that
    /// are missing are added, on Home the paste is refused instead.
    /// </summary>
    internal void Paste(string[][] cells)
    {
        if (ReadOnly) return;
        var (row, column, rows, columns) = Area;
        if (cells.Length == 1 && cells[0].Length == 1) cells = Block(rows, columns, cells[0][0]);
        int height = Math.Max(Table.Rows.Length, row + cells.Length), width = Math.Max(Table.Columns.Length, column + cells[0].Length);
        bool grows = height > Table.Rows.Length || width > Table.Columns.Length;
        string? refusal = grows && !CanShape ? "Vkládaná oblast se do tabulky nevejde. Řádky a sloupce přidáte v Memoiru." : MemoirTable.Refusal(height, width, cells);
        if (refusal is not null) { Refused?.Invoke(refusal); return; }
        EndEdit(refocus: true);
        Set(Table.Fill(row, column, cells), shape: grows);
        SelectArea(row, column, cells.Length, cells[0].Length);
    }

    // ---- Writing ---------------------------------------------------------------------------------------------------

    /// <summary>Starts writing in the current cell; the caret goes to the end.</summary>
    internal void Edit()
    {
        if (ReadOnly) return;
        (_anchorRow, _anchorColumn, _editing, _loading) = (_row, _column, true, true);
        _box.Text = Table.Rows[_row][_column];
        _loading = false;
        PlaceBox();
        _box.Visible = true;
        _box.Focus();
        _box.Select(_box.TextLength, 0);
        ShowCell();
        Describe();
        Invalidate();
    }

    private void Typed()
    {
        if (!_loading && _editing) Set(Table.With(_row, _column, MemoirTable.OneLine(_box.Text)), (_row, _column));
    }

    private void EndEdit(bool refocus)
    {
        if (!_editing) return;
        _editing = false;
        if (refocus && _box.Focused) Focus();
        _box.Visible = false;
        Describe();
        Invalidate();
    }

    private void BoxKeyDown(object? sender, KeyEventArgs e)
    {
        int line = _box.GetLineFromCharIndex(_box.SelectionStart);
        switch (e.KeyCode)
        {
            case Keys.Enter when e.Modifiers is Keys.None or Keys.Shift: Step(e.Shift ? -1 : 1, 0); break;
            case Keys.Up when e.Modifiers == Keys.None && line == 0: Step(-1, 0); break;
            case Keys.Down when e.Modifiers == Keys.None && line == _box.GetLineFromCharIndex(_box.TextLength): Step(1, 0); break;
            default: return;
        }
        e.SuppressKeyPress = true;
    }

    protected override bool ProcessCmdKey(ref Message msg, Keys keyData) => RunKey(keyData) || base.ProcessCmdKey(ref msg, keyData);

    /// <summary>The keys that the table takes before its note, the page and the Shell.</summary>
    internal bool RunKey(Keys keys)
    {
        if (!Focused && !_box.Focused) return false;
        switch (keys)
        {
            case Keys.Tab: return Next();
            case Keys.Tab | Keys.Shift: return Previous();
            case Keys.Escape when _border >= 0: EndResize(apply: false); return true;
            case Keys.Escape when _editing: EndEdit(refocus: true); return true;
            case Keys.Alt | Keys.Up: ShiftRows(-1); return true;
            case Keys.Alt | Keys.Down: ShiftRows(1); return true;
            case Keys.Alt | Keys.Left: ShiftColumns(-1); return true;
            case Keys.Alt | Keys.Right: ShiftColumns(1); return true;
        }
        if (_box.Focused) return false;
        switch (keys)
        {
            case Keys.Control | Keys.A: SelectArea(0, 0, Table.Rows.Length, Table.Columns.Length); return true;
            case Keys.Control | Keys.C or Keys.Control | Keys.Insert: Copy(); return true;
            case Keys.Control | Keys.X or Keys.Shift | Keys.Delete: Copy(); Clear(); return true;
            case Keys.Control | Keys.V or Keys.Shift | Keys.Insert:
                if (Copied() is not { Length: > 0 } text) return false; // files and images belong to the page
                Paste(MemoirTable.Parse(text));
                return true;
            case Keys.Apps or Keys.Shift | Keys.F10:
                Rectangle cell = CellBounds(_row, _column);
                MenuRequested?.Invoke(new(cell.Left, cell.Bottom));
                return true;
            default: return false;
        }
    }

    /// <summary>Tab: the next cell, and a new row behind the last one. Where no row can be added the key leaves the table.</summary>
    private bool Next()
    {
        if (_column + 1 < Table.Columns.Length) { Select(_row, _column + 1); return true; }
        if (_row + 1 < Table.Rows.Length) { Select(_row + 1, 0); return true; }
        if (ReadOnly || !CanShape || !CanInsertRow) return false;
        Shape(Table.InsertRow(Table.Rows.Length), Table.Rows.Length, 0);
        return true;
    }

    private bool Previous()
    {
        if (_column > 0) Select(_row, _column - 1);
        else if (_row > 0) Select(_row - 1, Table.Columns.Length - 1);
        else return false;
        return true;
    }

    protected override bool IsInputKey(Keys keyData) => (keyData & Keys.KeyCode) is Keys.Up or Keys.Down or Keys.Left or Keys.Right or Keys.Home or Keys.End && (keyData & Keys.Alt) == 0 || base.IsInputKey(keyData);

    protected override void OnKeyDown(KeyEventArgs e)
    {
        base.OnKeyDown(e);
        if (e.Handled || e.Alt) return;
        int bottom = Table.Rows.Length - 1, right = Table.Columns.Length - 1;
        switch (e.KeyCode)
        {
            case Keys.Up: Select(e.Control ? 0 : _row - 1, _column, e.Shift); break;
            case Keys.Down: Select(e.Control ? bottom : _row + 1, _column, e.Shift); break;
            case Keys.Left: Select(_row, e.Control ? 0 : _column - 1, e.Shift); break;
            case Keys.Right: Select(_row, e.Control ? right : _column + 1, e.Shift); break;
            case Keys.Home: Select(e.Control ? 0 : _row, 0, e.Shift); break;
            case Keys.End: Select(e.Control ? bottom : _row, right, e.Shift); break;
            case Keys.Enter when !e.Control: Step(e.Shift ? -1 : 1, 0); break;
            case Keys.F2 when e.Modifiers == Keys.None: Edit(); break;
            case Keys.Delete or Keys.Back when e.Modifiers == Keys.None: Clear(); break;
            default: return;
        }
        e.SuppressKeyPress = true;
    }

    /// <summary>A letter on a cell replaces its text.</summary>
    protected override void OnKeyPress(KeyPressEventArgs e)
    {
        base.OnKeyPress(e);
        if (e.Handled || ReadOnly || char.IsControl(e.KeyChar)) return;
        e.Handled = true;
        Edit();
        _box.Text = e.KeyChar.ToString();
        _box.Select(_box.TextLength, 0);
    }

    // ---- Selection -------------------------------------------------------------------------------------------------

    private void Step(int rows, int columns) => Select(_row + rows, _column + columns);

    /// <summary>Chooses a cell; with <paramref name="extend"/> the selection reaches from the previous one to it.</summary>
    internal void Select(int row, int column, bool extend = false)
    {
        EndEdit(refocus: true);
        (_row, _column) = (Math.Clamp(row, 0, Table.Rows.Length - 1), Math.Clamp(column, 0, Table.Columns.Length - 1));
        if (!extend) (_anchorRow, _anchorColumn) = (_row, _column);
        Chosen();
    }

    internal void SelectArea(int row, int column, int rows, int columns)
    {
        EndEdit(refocus: true);
        (_row, _column, _anchorRow, _anchorColumn) = (row, column, row + rows - 1, column + columns - 1);
        Chosen();
    }

    private void Chosen()
    {
        Describe();
        ShowCell();
        Invalidate();
        CellChanged?.Invoke();
    }

    private void Describe()
    {
        MemoirTable table = Table;
        string text = table.Rows[_row][_column], head = table.Header && _row > 0 && table.Rows[0][_column].Length > 0 ? table.Rows[0][_column] + ", " : "";
        string place = $"{head}řádek {_row + 1} z {table.Rows.Length}, sloupec {_column + 1} z {table.Columns.Length}";
        AccessibleName = Area is { Rows: 1, Columns: 1 } ? $"Tabulka, {(text.Length == 0 ? "prázdná buňka" : text)}, {place}" : $"Tabulka, vybráno {Area.Rows} × {Area.Columns} buněk";
        _box.AccessibleName = "Text buňky, " + place;
        if (Focused) AccessibilityNotifyClients(AccessibleEvents.NameChange, -1);
    }

    protected override void OnGotFocus(EventArgs e) { base.OnGotFocus(e); Invalidate(); }
    protected override void OnLostFocus(EventArgs e) { base.OnLostFocus(e); Invalidate(); }

    // ---- Mouse -----------------------------------------------------------------------------------------------------

    private static int IndexAt(int[] edges, int at) => Array.FindLastIndex(edges, edges.Length - 2, edge => edge <= at) is >= 0 and var index && at < edges[^1] ? index : -1;

    private (int Row, int Column) CellAt(Point point, bool nearest = false)
    {
        int x = point.X - AutoScrollPosition.X, y = point.Y - AutoScrollPosition.Y;
        if (nearest) (x, y) = (Math.Clamp(x, 0, _lefts[^1] - 1), Math.Clamp(y, 0, _tops[^1] - 1));
        return (IndexAt(_tops, y), IndexAt(_lefts, x));
    }

    /// <summary>The column whose right edge is under the pointer. The last one follows the note, unless the table is wider.</summary>
    private int BorderAt(Point point)
    {
        if (ReadOnly || !CanShape || CellAt(point, nearest: true).Row < 0 || point.Y - AutoScrollPosition.Y >= _tops[^1]) return -1;
        int x = point.X - AutoScrollPosition.X, reach = Math.Max(3, Px(4)), last = _wide ? _lefts.Length : _lefts.Length - 1;
        for (int i = 1; i < last; i++) if (Math.Abs(x - _lefts[i]) <= reach) return i - 1;
        return -1;
    }

    protected override void WndProc(ref Message m) { if (Pick?.Invoke(m) != true) base.WndProc(ref m); }

    protected override void OnMouseDown(MouseEventArgs e)
    {
        base.OnMouseDown(e);
        bool focused = Focused;
        Focus(); // ends writing
        if (e.Button == MouseButtons.Left && BorderAt(e.Location) is >= 0 and var border)
        {
            (_border, _press, _pressLefts) = (border, e.Location, [.. _lefts]);
            return;
        }
        var (row, column) = CellAt(e.Location);
        if (row < 0 || column < 0) return;
        var (top, left, rows, columns) = Area;
        if (e.Button == MouseButtons.Right)
        {
            if (row < top || row >= top + rows || column < left || column >= left + columns) Select(row, column);
            MenuRequested?.Invoke(e.Location);
            return;
        }
        if (e.Button != MouseButtons.Left) return;
        bool extend = ModifierKeys == Keys.Shift;
        (_selecting, _editOnUp) = (true, focused && !extend && (row, column) == (_row, _column) && rows * columns == 1);
        Select(row, column, extend);
    }

    protected override void OnMouseMove(MouseEventArgs e)
    {
        base.OnMouseMove(e);
        if (_border >= 0) { DragBorder(e.X - _press.X); return; }
        if (_selecting)
        {
            var (row, column) = CellAt(e.Location, nearest: true);
            if ((row, column) != (_row, _column)) { _editOnUp = false; Select(row, column, extend: true); }
            return;
        }
        Cursor = BorderAt(e.Location) >= 0 ? Cursors.VSplit : Cursors.Default;
    }

    protected override void OnMouseUp(MouseEventArgs e)
    {
        base.OnMouseUp(e);
        if (_border >= 0) { EndResize(apply: true); return; }
        bool edit = _selecting && _editOnUp;
        _selecting = _editOnUp = false;
        if (!edit) return;
        Edit();
        if (!_editing) return;
        Point inside = new(e.X - _box.Left, Math.Clamp(e.Y - _box.Top, 0, _box.Height - 1));
        int index = _box.GetCharIndexFromPosition(inside);
        _box.Select(index == _box.TextLength - 1 && inside.X > _box.GetPositionFromCharIndex(index).X + Px(4) ? _box.TextLength : index, 0);
    }

    protected override void OnMouseCaptureChanged(EventArgs e)
    {
        base.OnMouseCaptureChanged(e);
        if (!Capture) { _selecting = false; if (_border >= 0) EndResize(apply: true); }
    }

    // The sideways bar alone is no reason to keep the wheel from the page.
    protected override void OnMouseWheel(MouseEventArgs e) { if (_tall) base.OnMouseWheel(e); }

    /// <summary>The dragged edge takes from the next column; in a table wider than the note only its own column changes.</summary>
    private void DragBorder(int by)
    {
        int[] wide = [.. Enumerable.Range(0, _pressLefts.Length - 1).Select(i => _pressLefts[i + 1] - _pressLefts[i])];
        int least = Px(MemoirColumn.MinWidth);
        bool scrolls = _wide;
        by = Math.Max(by, Math.Min(0, least - wide[_border]));
        if (!scrolls) { by = Math.Min(by, Math.Max(0, wide[_border + 1] - least)); wide[_border + 1] -= by; }
        wide[_border] += by;
        double unit = Zoom * DeviceDpi / 96.0 * Math.Max(1, scrolls ? 1 : wide.Max() / (MemoirColumn.MaxWidth * Zoom * DeviceDpi / 96.0));
        _preview = [.. Table.Columns.Select((column, i) => column with { Width = Math.Clamp((int)Math.Round(wide[i] / unit), MemoirColumn.MinWidth, MemoirColumn.MaxWidth) })];
        Relayout();
    }

    private void EndResize(bool apply)
    {
        MemoirColumn[]? columns = _preview;
        (_border, _preview) = (-1, null);
        Capture = false;
        if (apply && columns is not null) Look(Table with { Columns = columns });
        Relayout();
        CellChanged?.Invoke();
    }

    // ---- Painting --------------------------------------------------------------------------------------------------

    protected override void OnPaint(PaintEventArgs e)
    {
        Graphics g = e.Graphics;
        g.Clear(BackColor);
        MemoirTable table = Table;
        if (_tops.Length != table.Rows.Length + 1 || _lefts.Length != table.Columns.Length + 1) return; // a layout follows
        g.SmoothingMode = SmoothingMode.AntiAlias;
        var whole = new Rectangle(AutoScrollPosition.X, AutoScrollPosition.Y, _lefts[^1], _tops[^1]);
        using GraphicsPath frame = MemoirIcons.Rounded(new RectangleF(whole.X + .5f, whole.Y + .5f, whole.Width - 1.5f, whole.Height - 1.5f), Px(Corner));
        var (top, left, rows, columns) = Area;
        bool active = ContainsFocus;
        GraphicsState state = g.Save();
        g.SetClip(frame, CombineMode.Intersect);
        if (table.Header) using (var head = new SolidBrush(_palette.TableHead)) g.FillRectangle(head, whole.X, whole.Y, whole.Width, _tops[1]);
        if (active && rows * columns > 1)
        {
            Rectangle first = CellBounds(top, left), last = CellBounds(top + rows - 1, left + columns - 1);
            using var area = new SolidBrush(_palette.Selected);
            g.FillRectangle(area, Rectangle.Union(first, last));
        }
        g.SmoothingMode = SmoothingMode.None;
        using (var line = new Pen(_palette.Line))
        {
            for (int i = 1; i < _tops.Length - 1; i++) g.DrawLine(line, whole.X, whole.Y + _tops[i] - 1, whole.Right, whole.Y + _tops[i] - 1);
            for (int i = 1; i < _lefts.Length - 1; i++) g.DrawLine(line, whole.X + _lefts[i] - 1, whole.Y, whole.X + _lefts[i] - 1, whole.Bottom);
        }
        g.Restore(state);
        Color selected = SystemInformation.HighContrast ? _palette.SelectedText : _palette.Text;
        for (int i = 0; i < table.Rows.Length; i++)
        {
            Rectangle row = CellBounds(i, 0);
            if (row.Bottom < e.ClipRectangle.Top || row.Top > e.ClipRectangle.Bottom) continue;
            for (int j = 0; j < table.Columns.Length; j++)
            {
                if (table.Rows[i][j].Length == 0 || _editing && (i, j) == (_row, _column)) continue;
                Rectangle text = TextBounds(i, j);
                if (text.Right < e.ClipRectangle.Left || text.Left > e.ClipRectangle.Right) continue;
                bool inside = active && rows * columns > 1 && i >= top && i < top + rows && j >= left && j < left + columns;
                TextRenderer.DrawText(g, table.Rows[i][j], IsHead(i) ? _bold : Font, text, inside ? selected : _palette.Text, Flags |
                    table.Columns[j].Align switch { CellAlign.Center => TextFormatFlags.HorizontalCenter, CellAlign.Right => TextFormatFlags.Right, _ => TextFormatFlags.Left });
            }
        }
        g.SmoothingMode = SmoothingMode.AntiAlias;
        using (var edge = new Pen(_palette.Line)) g.DrawPath(edge, frame);
        if (!active) return;
        Rectangle cell = CellBounds(_row, _column);
        int width = Math.Max(2, Px(2));
        using GraphicsPath ring = MemoirIcons.Rounded(new RectangleF(cell.X + width / 2f - 1 + (_column == 0 ? 1 : 0), cell.Y + width / 2f - 1 + (_row == 0 ? 1 : 0), cell.Width - width + (_column == 0 ? 0 : 1), cell.Height - width + (_row == 0 ? 0 : 1)), Px(3));
        using var accent = new Pen(_palette.Accent, width);
        g.DrawPath(accent, ring);
    }

    protected override void OnScroll(ScrollEventArgs e) { base.OnScroll(e); Invalidate(); }

    protected override void Dispose(bool disposing)
    {
        if (disposing) _editing = false;
        base.Dispose(disposing);
        if (disposing) _bold.Dispose();
    }
}
