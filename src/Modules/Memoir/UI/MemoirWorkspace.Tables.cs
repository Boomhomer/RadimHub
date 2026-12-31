using System.Runtime.InteropServices;
using RadimHub.Modules.Memoir.Data;

namespace RadimHub.Modules.Memoir.UI;

/// <summary>Tables on a page (MEM-RC): the bar of the focused one with its rows and columns, and a new table from copied cells.</summary>
internal sealed partial class MemoirWorkspace
{
    private readonly QuietButton _addTable = new() { Name = "MemoirAddTable", Text = "Tabulka", Icon = MemoirIcon.Table, AccessibleName = "Přidat tabulku" },
        _rowTool = Tool("MemoirTableRow", "Řádek", "Řádek tabulky", drop: true), _columnTool = Tool("MemoirTableColumn", "Sloupec", "Sloupec tabulky", drop: true),
        _cellAlign = Tool("MemoirTableAlign", "", "Zarovnání sloupce", MemoirIcon.AlignLeft), _headerTool = Tool("MemoirTableHeader", "Záhlaví", "První řádek jako záhlaví"),
        _tableMore = Tool("MemoirTableMore", "", "Další možnosti tabulky", MemoirIcon.Dots);
    private readonly ContextMenuStrip _rowMenu = new() { Name = "MemoirRowMenu", ShowImageMargin = false }, _columnMenu = new() { Name = "MemoirColumnMenu", ShowImageMargin = false },
        _cellAlignMenu = new() { Name = "MemoirCellAlignMenu", ShowImageMargin = false, ShowCheckMargin = true };
    private FloatingBar _tableBar = null!;
    private NoteBlock? _tabled;

    internal FloatingBar TableBar => _tableBar;
    private ContextMenuStrip[] TableMenus => [_rowMenu, _columnMenu, _cellAlignMenu];

    private void BuildTables()
    {
        void On(Action<TableView> run) { if (_tabled is { IsDisposed: false, Table: { } table } && !ReadOnlyNow) { run(table); UpdateTableBar(); } }
        ToolStripMenuItem Item(ContextMenuStrip menu, string name, string text, Action<TableView> run, string? keys = null)
        {
            var item = new ToolStripMenuItem(text, null, (_, _) => On(run)) { Name = name, ShortcutKeyDisplayString = keys };
            menu.Items.Add(item);
            return item;
        }
        void Drop(QuietButton button, ContextMenuStrip menu, Action<TableView> opening)
        {
            button.Click += (_, _) => menu.Show(button, new Point(0, button.Height + Px(4)));
            menu.Opening += (_, e) => { e.Cancel = _tabled?.Table is null || ReadOnlyNow; if (!e.Cancel) opening(_tabled!.Table!); };
            menu.Closed += (_, _) => { if (!IsDisposed && IsHandleCreated) BeginInvoke(UpdateTableBar); };
        }
        ToolStripMenuItem above = Item(_rowMenu, "MemoirRowAbove", "Vložit nad", table => table.InsertRow(below: false)), below = Item(_rowMenu, "MemoirRowBelow", "Vložit pod", table => table.InsertRow(below: true)),
            up = Item(_rowMenu, "MemoirRowUp", "Posunout nahoru", table => table.ShiftRows(-1), "Alt+↑"), down = Item(_rowMenu, "MemoirRowDown", "Posunout dolů", table => table.ShiftRows(1), "Alt+↓");
        _rowMenu.Items.Add(new ToolStripSeparator());
        ToolStripMenuItem removeRow = Item(_rowMenu, "MemoirRowRemove", "Odstranit řádek", table => table.RemoveRows());
        Drop(_rowTool, _rowMenu, table =>
        {
            above.Enabled = below.Enabled = table.CanInsertRow;
            (up.Enabled, down.Enabled, removeRow.Enabled) = (table.CanShiftRows(-1), table.CanShiftRows(1), table.CanRemoveRows);
            removeRow.Text = table.Area.Rows > 1 ? "Odstranit vybrané řádky" : "Odstranit řádek";
        });
        ToolStripMenuItem before = Item(_columnMenu, "MemoirColumnBefore", "Vložit vlevo", table => table.InsertColumn(right: false)), after = Item(_columnMenu, "MemoirColumnAfter", "Vložit vpravo", table => table.InsertColumn(right: true)),
            left = Item(_columnMenu, "MemoirColumnLeft", "Posunout vlevo", table => table.ShiftColumns(-1), "Alt+←"), right = Item(_columnMenu, "MemoirColumnRight", "Posunout vpravo", table => table.ShiftColumns(1), "Alt+→");
        _columnMenu.Items.Add(new ToolStripSeparator());
        ToolStripMenuItem removeColumn = Item(_columnMenu, "MemoirColumnRemove", "Odstranit sloupec", table => table.RemoveColumns());
        Drop(_columnTool, _columnMenu, table =>
        {
            before.Enabled = after.Enabled = table.CanInsertColumn;
            (left.Enabled, right.Enabled, removeColumn.Enabled) = (table.CanShiftColumns(-1), table.CanShiftColumns(1), table.CanRemoveColumns);
            removeColumn.Text = table.Area.Columns > 1 ? "Odstranit vybrané sloupce" : "Odstranit sloupec";
        });
        foreach (var (align, text) in new[] { (CellAlign.Left, "Vlevo"), (CellAlign.Center, "Na střed"), (CellAlign.Right, "Vpravo") })
            Item(_cellAlignMenu, "MemoirCell" + align, text, table => table.SetAlign(align)).Tag = align;
        Drop(_cellAlign, _cellAlignMenu, table =>
        {
            foreach (ToolStripMenuItem item in _cellAlignMenu.Items) item.AccessibleDescription = (item.Checked = Equals(item.Tag, _tabled!.Note.Table!.Columns[table.Cell.Column].Align)) ? "Vybráno" : null;
        });
        _headerTool.Click += (_, _) => On(table => table.ToggleHeader());
        _tableMore.Click += (_, _) => { if (_tabled is { IsDisposed: false } block) ShowNoteMenu(block, _tableMore, new Point(0, _tableMore.Height + Px(4))); };
        _tableBar = new FloatingBar([_rowTool, _columnTool], [_cellAlign], [_headerTool], [_tableMore]) { Name = "MemoirTableBar", AccessibleName = "Tabulka", Visible = false };
        foreach (QuietButton button in _tableBar.Buttons) _tips.SetToolTip(button, button.AccessibleName);
    }

    private void ThemeTables() => _tableBar.ApplyPalette(_palette);

    /// <summary>Shows the bar below the focused table; when its end is not in sight, at the bottom, but never over the chosen cell.</summary>
    private void UpdateTableBar()
    {
        if (IsDisposed || _tableBar is null || _placing) return;
        NoteBlock? block = _blocks.Find(candidate => candidate.Table is { ContainsFocus: true });
        if (block is null || ReadOnlyNow || _viewer.Visible || block.Moving || block.Table!.Resizing || Selection.Any())
        {
            if (TableMenus.Any(menu => menu.Visible)) return;
            _tableBar.Visible = false;
            if (block is null) _tabled = null;
            return;
        }
        _tabled = block;
        MemoirTable table = block.Note.Table!;
        _cellAlign.Icon = table.Columns[Math.Min(block.Table.Cell.Column, table.Columns.Length - 1)].Align switch { CellAlign.Center => MemoirIcon.AlignCenter, CellAlign.Right => MemoirIcon.AlignRight, _ => MemoirIcon.AlignLeft };
        _cellAlign.Invalidate();
        _headerTool.Active = table.Header;
        _headerTool.AccessibleDescription = table.Header ? "Zapnuto" : null;
        Size bar = _tableBar.Arrange(_canvas.ClientSize.Width - 2 * Px(4));
        var view = new Rectangle(block.Left + block.Table.Left, block.Top + block.Table.Top, block.Table.Width, block.Table.Height);
        Rectangle cell = block.Table.CellBounds(block.Table.Cell.Row, block.Table.Cell.Column);
        cell.Offset(view.Location);
        int floor = _stage.Height - Px(8) - (_boardBar.Visible ? _stage.Height - _boardBar.Top : 0), y = (Flowing ? view.Bottom : block.Bottom) + Px(9);
        if (y + bar.Height > floor)
        {
            y = floor - bar.Height;
            if (cell.Bottom + Px(4) > y) y = Math.Max(Px(8), cell.Top - bar.Height - Px(8));
        }
        _tableBar.SetBounds(Math.Clamp(view.Left + (view.Width - bar.Width) / 2, Px(4), Math.Max(Px(4), _canvas.ClientSize.Width - bar.Width - Px(4))), y, bar.Width, bar.Height);
        _tableBar.Visible = view.Bottom > 0 && view.Top < _stage.Height;
        if (_tableBar.Visible) _tableBar.BringToFront();
    }

    /// <summary>The copied cells: a text with tabs, or a single column from a spreadsheet.</summary>
    private static string[][]? CopiedTable()
    {
        try
        {
            if (!Clipboard.ContainsText() || Clipboard.GetText() is not { } text || string.IsNullOrWhiteSpace(text)) return null;
            return text.Contains('\t') || Clipboard.ContainsData("XML Spreadsheet") ? MemoirTable.Parse(text) : null;
        }
        catch (ExternalException) { return null; }
    }

    /// <summary>A new table of copied cells below the current note.</summary>
    internal void PasteTable(string[][] cells, NoteBlock? after)
    {
        if (MemoirTable.Refusal(cells.Length, cells[0].Length, cells) is { } refusal) { Tell(refusal); return; }
        AddNote(NoteKind.Table, after, InsertKind.Table, cells: MemoirTable.Of(cells));
    }
}
