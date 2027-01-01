using System.Drawing.Imaging;
using RadimHub.Modules.Memoir.Data;
using RadimHub.Modules.Memoir.UI;

/// <summary>MEM-040, block C: tables.</summary>
internal static partial class RadimNexusTests
{
    private static void RegisterMemoir040Tables(Action<string, Action> run, string? screenshots)
    {
        run("MEM-040-C data: a table in schema 3 and in the backup, refused shapes, search", TableRules);
        run("MEM-040-C exchange: cells copied from Excel and back, quotes, uneven rows, limits", TableExchange);
        run("MEM-040-C keyboard: write, Tab, Enter, areas, clear, a row behind the last cell, undo by cells", TableKeyboard);
        run("MEM-040-C shape: rows and columns are added, moved and removed, header, alignment, each one step", TableShape);
        run("MEM-040-C paste: into a cell, over the edge, too large, outside a text as a new table", TablePaste);
        run("MEM-040-C width: columns fill the note, an edge is dragged, many columns scroll, a long text", TableWidths);
        run("MEM-040-C board, zoom, Home and restart: the same table, on Home only its cells are written", TableEverywhere);
        if (screenshots is not null) run("MEM-040-C: capture images", () => TableShots(screenshots));
    }

    private static readonly string[][] Shopping =
    [
        ["Položka", "Kusů", "Cena", "Kde"], ["Obklad šedozelený", "14 m²", "8 260 Kč", "Prodejna u nádraží"], ["Dlažba", "5 m²", "3 450 Kč", "Prodejna u nádraží"],
        ["Vana 160 cm", "1", "11 900 Kč", "e-shop"], ["Baterie", "2", "4 380 Kč", ""], ["Spárovací hmota", "3", "690 Kč", ""]
    ];

    private static string Shown(MemoirTable table) => string.Join("|", table.Rows.Select(row => string.Join(",", row)));

    /// <summary>A key as the focused part of the table gets it.</summary>
    private static void TableKey(TableView table, Keys keys)
    {
        if (table.RunKey(keys)) { UiEvents(); return; }
        Control target = table.Editing ? table.Box : table;
        typeof(Control).GetMethod("OnKeyDown", System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic)!.Invoke(target, [new KeyEventArgs(keys)]);
        UiEvents();
    }

    private static void TableWrite(TableView table, string text)
    {
        foreach (char letter in text) SendMessage(table.Editing ? table.Box.Handle : table.Handle, 0x102, letter, 0);
        UiEvents();
    }

    private static NoteBlock NewTable(MemoirWorkspace ws, string[][] cells) { ws.PasteTable(cells, null); UiEvents(); return ws.Blocks[^1]; }

    private static void TableRules()
    {
        MemoirNote Note(MemoirTable? table) => new() { Kind = NoteKind.Table, Title = "Co koupit", Width = 400, Height = 220, Table = table };
        MemoirDocument With(params MemoirNote[] notes)
        {
            var document = new MemoirDocument();
            document.Notebooks.Add(new MemoirNotebook { Name = "Blok", Pages = { new MemoirPage { Title = "Stránka", Notes = [.. notes] } } });
            MemoirDocument.DeriveTexts(document);
            return document;
        }
        MemoirTable table = MemoirTable.Of(Shopping);
        Check(table.Header && string.Join(",", table.Columns.Select(column => column.Align)) == "Left,Right,Right,Left", "Alignment of numbers: " + string.Join(",", table.Columns.Select(column => column.Align)));
        MemoirDocument all = With(Note(table), Note(MemoirTable.Empty() with { Columns = [new(120, CellAlign.Center), new(120, CellAlign.Right), new(40)] }));
        byte[] json = all.ToJson();
        Check(MemoirDocument.FromJson(json).ToJson().SequenceEqual(json) && MemoirDocument.FromJson(json).Notebooks[0].Pages[0].Notes[0].Table!.Same(table), "Schema 3 round trip");
        Check(MemoirTransfer.ToDocument(MemoirTransfer.ToPortable(all)).ToJson().SequenceEqual(json), "Portable round trip");
        var payload = System.Text.Json.JsonSerializer.SerializeToElement(MemoirTransfer.ToPortable(all), new System.Text.Json.JsonSerializerOptions { PropertyNamingPolicy = System.Text.Json.JsonNamingPolicy.CamelCase });
        Check(MemoirTransfer.Decode(MemoirTransfer.PayloadVersion, payload).ToJson().SequenceEqual(json), "Round trip through the backup");
        Check(all.Search("nadrazi").Count == 1 && all.Search("nadrazi")[0].Note!.Title == "Co koupit", "Search in cells");
        MemoirNote copy = all.Notebooks[0].Pages[0].Notes[0].Copy();
        Check(copy.Table!.Same(table) && copy.Id != all.Notebooks[0].Pages[0].Notes[0].Id, "Copy");
        string[] Row(int cells, string text = "") => [.. Enumerable.Repeat(text, cells)];
        MemoirColumn[] two = [new(100), new(100)];
        foreach (var (name, note) in new (string, MemoirNote)[]
        {
            ("no table", Note(null)), ("no rows", Note(new(false, two, []))), ("no columns", Note(new(false, [], [[]]))), ("uneven", Note(new(false, two, [Row(2), Row(1)]))),
            ("201 rows", Note(new(false, two, [.. Enumerable.Range(0, 201).Select(_ => Row(2))]))), ("21 columns", Note(new(false, [.. Enumerable.Repeat(new MemoirColumn(50), 21)], [Row(21)]))),
            ("long cell", Note(new(false, two, [Row(2, new string('x', 1001))]))), ("narrow", Note(new(false, [new(39), new(50)], [Row(2)]))), ("alignment", Note(new(false, [new(50, (CellAlign)7), new(50)], [Row(2)]))),
            ("table in a text", new MemoirNote { Width = 300, Height = 200, Table = table })
        }) Check(Refused(With(note)), "Accepted: " + name);
        // The largest table of ordinary cells stays far below the limit of the backup.
        MemoirTable large = MemoirTable.Of([.. Enumerable.Range(0, 200).Select(_ => Row(20, "Obklad šedý"))]);
        Check(With(Note(large)).ToJson().Length < 600_000, "Size of a full table");
    }

    private static void TableExchange()
    {
        foreach (var (text, cells) in new[]
        {
            ("a\tb\r\nc\td\r\n", "a,b|c,d"), ("a\tb", "a,b"), ("a\r\nb\r\n", "a|b"), ("a\n\nb", "a||b"), ("a\tb\tc\nd", "a,b,c|d,,"), ("\t\r\n", ","),
            ("\"první\r\ndruhý\"\tb\r\n", "první druhý,b"), ("\"a\t\"\"b\"\"\"\tc", "a \"b\",c"), ("\"citace\"\tb", "\"citace\",b"), ("15\"\tb", "15\",b"), ("\"nezavřená\tb\nc\td", "\"nezavřená,b|c,d"), ("", "")
        }) Check(string.Join("|", MemoirTable.Parse(text).Select(row => string.Join(",", row))) == cells, $"{text} -> {string.Join("|", MemoirTable.Parse(text).Select(row => string.Join(",", row)))}");
        MemoirTable table = MemoirTable.Of(Shopping);
        Check(Shown(table with { Rows = MemoirTable.Parse(table.Copy(0, 0, 6, 4)) }) == Shown(table), "Copied and pasted back");
        Check(table.Copy(1, 1, 2, 2) == "14 m²\t8 260 Kč\r\n5 m²\t3 450 Kč\r\n", "Copied area");
        Check(MemoirTable.Refusal(200, 20, [[""]]) is null && MemoirTable.Refusal(201, 1, [[""]]) is not null && MemoirTable.Refusal(1, 21, [[""]]) is not null && MemoirTable.Refusal(1, 1, [[new string('x', 1001)]]) is not null, "Limits");
    }

    private static void TableKeyboard()
    {
        using MemoirFixture f = PictureFixture(PageMode.Page);
        MemoirWorkspace ws = f.Workspace;
        ws.Insert(InsertKind.Table); UiEvents();
        NoteBlock block = ws.Blocks.Single();
        TableView table = block.Table!;
        MemoirTable Now() => ws.CurrentPage!.Notes[0].Table!;
        Check(table.Focused && ws.TableBar.Visible && Now().Rows.Length == 3 && Now().Header, "A new table is ready to be written");
        TableWrite(table, "Barva"); Check(table.Editing && Now().Rows[0][0] == "Barva", "Written: " + Shown(Now()));
        TableKey(table, Keys.Tab); Check(!table.Editing && table.Cell == (0, 1) && table.Focused, "Tab"); TableWrite(table, "Kde");
        TableKey(table, Keys.Enter); Check(table.Cell == (1, 1) && table.Focused, "Enter goes down"); TableWrite(table, "dílna");
        TableKey(table, Keys.Escape); Check(table.Cell == (1, 1) && !table.Editing && Now().Rows[1][1] == "dílna", "Escape keeps the text");
        TableKey(table, Keys.F2); TableWrite(table, " 2"); Check(Now().Rows[1][1] == "dílna 2", "F2 adds");
        TableKey(table, Keys.Escape); TableWrite(table, "puda"); Check(Now().Rows[1][1] == "puda", "A letter overwrites");
        TableKey(table, Keys.Shift | Keys.Tab); Check(table.Cell == (1, 0), "Shift+Tab");
        // Typing, F2 and overwriting of one cell are one step, other cells their own.
        ws.RunHistory(undo: true); Check(Shown(Now()) == "Barva,Kde,|,,|,,", "Undo 1: " + Shown(Now()));
        ws.RunHistory(undo: true); ws.RunHistory(undo: true); Check(Shown(Now()) == ",,|,,|,,", "Undo 3");
        ws.RunHistory(undo: false); ws.RunHistory(undo: false); ws.RunHistory(undo: false); Check(Shown(Now()) == "Barva,Kde,|,puda,|,,", "Redo: " + Shown(Now()));
        table.Focus(); table.Select(2, 2); TableKey(table, Keys.Tab);
        Check(Now().Rows.Length == 4 && table.Cell == (3, 0), "Tab in the last cell adds a row");
        ws.RunHistory(undo: true); Check(Now().Rows.Length == 3 && table.Cell == (2, 0), "Undo of the row: " + table.Cell);
        table.Select(0, 0); TableKey(table, Keys.Shift | Keys.Right); TableKey(table, Keys.Shift | Keys.Down);
        Check(table.Area == (0, 0, 2, 2), "Area " + table.Area);
        TableKey(table, Keys.Delete); Check(Shown(Now()) == ",,|,,|,,", "Cleared"); ws.RunHistory(undo: true); Check(Now().Rows[0][0] == "Barva" && Now().Rows[1][1] == "puda", "One undo of the clearing");
        table.Select(0, 0); Check(!table.RunKey(Keys.Shift | Keys.Tab), "Shift+Tab leaves the first cell"); TableKey(table, Keys.End); Check(table.Cell == (0, 2), "End"); TableKey(table, Keys.Control | Keys.End); Check(table.Cell == (2, 2), "Ctrl+End");
        TableKey(table, Keys.Control | Keys.A); Check(table.Area == (0, 0, 3, 3), "Ctrl+A");
        // The mouse: the first click chooses, the second one writes, a drag selects.
        Point At(int row, int column) { Rectangle cell = table.CellBounds(row, column); return new(cell.Left + 15, cell.Top + cell.Height / 2); }
        void Press(Point point, uint message, int buttons) => SendMessage(table.Handle, message, buttons, MakeLParam(point.X, point.Y));
        Press(At(1, 1), 0x201, 1); Press(At(1, 1), 0x202, 0); UiEvents(); Check(table.Cell == (1, 1) && !table.Editing, "First click");
        Press(At(1, 1), 0x201, 1); Press(At(1, 1), 0x202, 0); UiEvents(); Check(table.Editing, "Second click");
        TableKey(table, Keys.Escape); Press(At(0, 0), 0x201, 1); Press(At(2, 1), 0x200, 1); Press(At(2, 1), 0x202, 0); UiEvents(); Check(table.Area == (0, 0, 3, 2) && !table.Editing, "Dragged area " + table.Area);
    }

    private static void TableShape()
    {
        using MemoirFixture f = PictureFixture(PageMode.Page);
        MemoirWorkspace ws = f.Workspace;
        NoteBlock block = NewTable(ws, [["a", "b"], ["1", "2"], ["3", "4"]]);
        TableView table = block.Table!;
        MemoirTable Now() => ws.CurrentPage!.Notes[0].Table!;
        void Step(string name, Action run, string expected, (int, int) cell)
        {
            string before = Shown(Now()); run(); UiEvents();
            Check(Shown(Now()) == expected && table.Cell == cell, $"{name}: {Shown(Now())} at {table.Cell}");
            ws.RunHistory(undo: true); Check(Shown(Now()) == before, "Undo of " + name); ws.RunHistory(undo: false); Check(Shown(Now()) == expected, "Redo of " + name);
            table.Select(cell.Item1, cell.Item2);
        }
        table.Select(1, 0);
        Step("row below", () => table.InsertRow(below: true), "a,b|1,2|,|3,4", (2, 0));
        Step("row up", () => TableKey(table, Keys.Alt | Keys.Up), "a,b|,|1,2|3,4", (1, 0));
        Step("column right", () => table.InsertColumn(right: true), "a,,b|,,|1,,2|3,,4", (1, 1));
        Step("column left", () => TableKey(table, Keys.Alt | Keys.Left), ",a,b|,,|,1,2|,3,4", (1, 0));
        Step("remove column", () => table.RemoveColumns(), "a,b|,|1,2|3,4", (1, 0));
        Step("remove row", () => table.RemoveRows(), "a,b|1,2|3,4", (1, 0));
        table.SelectArea(1, 0, 2, 2); TableKey(table, Keys.Alt | Keys.Up); Check(Shown(Now()) == "1,2|3,4|a,b" && table.Area == (0, 0, 2, 2), "Moved area " + Shown(Now()));
        ws.RunHistory(undo: true);
        table.SelectArea(0, 0, 3, 1); Check(!table.CanRemoveRows && table.CanRemoveColumns, "The last row stays");
        table.SetAlign(CellAlign.Right); Check(Now().Columns[0].Align == CellAlign.Right && Now().Columns[1].Align == CellAlign.Right && Now().Columns[1].Width > 0, "Alignment");
        table.ToggleHeader(); UiEvents(); Check(!Now().Header, "Header");
        ws.RunHistory(undo: true); Check(Now().Header, "Undo of the header");
        ws.NoteMenu.Close();
        PressTool(f, "MemoirTableMore");
        Check(ws.NoteMenu.Visible && ws.NoteMenu.Items["MemoirCopyTable"]!.Available, "Menu of the table"); ws.NoteMenu.Close(); UiEvents();
    }

    private static void TablePaste()
    {
        using MemoirFixture f = PictureFixture(PageMode.Page);
        MemoirWorkspace ws = f.Workspace;
        MemoirPage page = ws.CurrentPage!;
        var told = new List<string>(); ws.TellOverride = told.Add;
        Clipboard.SetText("Položka\tCena\r\nVana\t11 900\r\n"); ws.Canvas.Focus();
        Check(ws.RunKey(Keys.Control | Keys.V) && page.Notes.Count == 1 && page.Notes[0].Kind == NoteKind.Table && Shown(page.Notes[0].Table!) == "Položka,Cena|Vana,11 900", "A new table outside a text");
        ws.RunHistory(undo: true); Check(page.Notes.Count == 0, "One undo"); ws.RunHistory(undo: false); UiEvents();
        TableView table = ws.Blocks[0].Table!;
        table.Focus(); table.Select(1, 1); TableKey(table, Keys.Control | Keys.V);
        Check(Shown(page.Notes[0].Table!) == "Položka,Cena,|Vana,Položka,Cena|,Vana,11 900" && table.Area == (1, 1, 2, 2), "Over the edge: " + Shown(page.Notes[0].Table!));
        ws.RunHistory(undo: true); Check(Shown(page.Notes[0].Table!) == "Položka,Cena|Vana,11 900", "One undo of the paste");
        table.Focus(); table.Select(0, 0); TableKey(table, Keys.F2); table.Box.SelectAll();
        Clipboard.SetText("Věc"); SendMessage(table.Box.Handle, 0x302, 0, 0); UiEvents(); Check(table.Editing && page.Notes[0].Table!.Rows[0][0] == "Věc", "One text goes into the text of the cell");
        Clipboard.SetText("x\ty"); SendMessage(table.Box.Handle, 0x302, 0, 0); UiEvents(); Check(!table.Editing && Shown(page.Notes[0].Table!) == "x,y|Vana,11 900", "Cells pasted while writing");
        table.SelectArea(0, 0, 2, 2); Clipboard.SetText("0"); TableKey(table, Keys.Control | Keys.V); Check(Shown(page.Notes[0].Table!) == "0,0|0,0", "One text into an area");
        table.Copy(); Check(Clipboard.GetText() == "0\t0\r\n0\t0\r\n", "Copied");
        Clipboard.SetText(string.Concat(Enumerable.Repeat("a\tb\r\n", 201)));
        string before = Shown(page.Notes[0].Table!); TableKey(table, Keys.Control | Keys.V); Check(told.Count == 1 && told[0].Contains("200 řádků", StringComparison.Ordinal) && Shown(page.Notes[0].Table!) == before, "Too many rows");
        ws.Canvas.Focus(); ws.RunKey(Keys.Control | Keys.V); Check(told.Count == 2 && page.Notes.Count == 1, "Too large for a new table");
        // One cell with a line break comes from Excel in quotation marks, also into a cell that is being written.
        table.Focus(); table.Select(0, 0); table.Edit(); table.Box.SelectAll(); Clipboard.SetText("\"jeden\ndva\"\r\n"); SendMessage(table.Box.Handle, 0x302, 0, 0); UiEvents();
        Check(table.Editing && page.Notes[0].Table!.Rows[0][0] == "jeden dva", "A quoted cell while writing: " + page.Notes[0].Table!.Rows[0][0]);
        // A text that could not be saved would stop the saving of all notes.
        Clipboard.SetText(new string('x', 995)); SendMessage(table.Box.Handle, 0x302, 0, 0); UiEvents();
        Check(told.Count == 3 && told[2].Contains("1000 znaků", StringComparison.Ordinal) && page.Notes[0].Table!.Rows[0][0] == "jeden dva", "Too long for the cell");
        ChecklistView list = ws.AddNote(NoteKind.Checklist)!.List!; list.Edit(0); TextBox item = list.Controls.OfType<TextBox>().Single();
        Clipboard.SetText(new string('x', 1001)); SendMessage(item.Handle, 0x302, 0, 0); UiEvents(); Check(told.Count == 4 && item.TextLength == 0, "Too long for an item");
        Clipboard.SetText(new string('x', 1000)); SendMessage(item.Handle, 0x302, 0, 0); UiEvents(); Check(told.Count == 4 && item.TextLength == 1000, "The longest item");
    }

    private static void TableWidths()
    {
        using MemoirFixture f = PictureFixture(PageMode.Page);
        MemoirWorkspace ws = f.Workspace;
        NoteBlock block = NewTable(ws, Shopping);
        TableView table = block.Table!;
        MemoirTable Now() => ws.CurrentPage!.Notes[0].Table!;
        int Wide(int column) => table.CellBounds(0, column).Width;
        Check(table.CellBounds(0, 3).Right == table.ClientSize.Width && !table.HorizontalScroll.Visible && !table.VerticalScroll.Visible && block.Height == 6 * ws.LogicalToDeviceUnits(33), $"Fills the note: {table.CellBounds(0, 3)}, {block.Size}, {table.ClientSize} in {table.Size}");
        int first = Wide(0), second = Wide(1);
        Point edge = new(table.CellBounds(0, 0).Right, 50);
        SendMessage(table.Handle, 0x201, 1, MakeLParam(edge.X, edge.Y)); SendMessage(table.Handle, 0x200, 1, MakeLParam(edge.X - 40, edge.Y)); Check(table.Resizing, "Resizing"); SendMessage(table.Handle, 0x202, 0, MakeLParam(edge.X - 40, edge.Y)); UiEvents();
        Check(Math.Abs(Wide(0) - first + 40) <= 1 && Math.Abs(Wide(1) - second - 40) <= 1 && table.CellBounds(0, 3).Right == table.ClientSize.Width, $"Dragged edge: {first},{second} -> {Wide(0)},{Wide(1)}");
        ws.RunHistory(undo: true); Check(Wide(0) == first, "Undo of the width");
        table.Focus(); table.Select(1, 1); table.Paste([[string.Join(' ', Enumerable.Repeat("dlouhý text", 12))]]); UiEvents();
        Check(table.CellBounds(1, 1).Height > 100 && block.Height == table.CellBounds(5, 0).Bottom, $"A long text makes its row higher: {table.CellBounds(1, 1)}, {block.Height}");
        // The pin takes some width from a note without a title; the text wraps earlier and the whole note must stay in sight.
        ws.TogglePin(block); NoteBlock todo = ws.AddNote(NoteKind.Checklist)!; ws.TogglePin(todo);
        for (int words = 1; words <= 30; words++)
        {
            string text = string.Join(' ', Enumerable.Repeat("slovo", words));
            table.Focus(); table.Select(1, 1); table.Paste([[text]]); todo.List!.Edit(0); todo.List.Controls.OfType<TextBox>().Single().Text = text; UiEvents();
            Check(!table.VerticalScroll.Visible && block.Height == table.CellBounds(5, 0).Bottom, $"Pinned table, {words} words: {block.Height}, {table.CellBounds(5, 0).Bottom}");
            Check(!todo.List.VerticalScroll.Visible, $"Pinned checklist, {words} words: {todo.Height}");
        }
        ws.DeleteNote(todo); ws.DeleteNote(block);
        block = NewTable(ws, [.. Enumerable.Range(0, 200).Select(i => Enumerable.Range(0, 20).Select(j => $"{i}/{j}").ToArray())]); table = block.Table!;
        Check(table.HorizontalScroll.Visible && !table.VerticalScroll.Visible && block.Height >= 200 * ws.LogicalToDeviceUnits(33), "20 columns scroll sideways " + block.Height);
        var watch = System.Diagnostics.Stopwatch.StartNew();
        table.Focus(); TableKey(table, Keys.Control | Keys.End); Check(table.CellBounds(199, 19).Right <= table.ClientSize.Width, "The last cell is in sight: " + table.CellBounds(199, 19));
        for (int i = 0; i < 20; i++) TableWrite(table, "x");
        Check(Now().Rows[199][19].Length == 20 && watch.ElapsedMilliseconds < 6000, "Writing in a full table took " + watch.ElapsedMilliseconds);
    }

    private static void TableEverywhere()
    {
        using MemoirFixture f = PictureFixture(PageMode.Board);
        MemoirWorkspace ws = f.Workspace;
        f.Click("MemoirAddTable"); Check(ws.Blocks.Single().Note is { Kind: NoteKind.Table, Width: 390, Height: 160 }, "Table from the board bar " + ws.Blocks[0].Note.Width + "×" + ws.Blocks[0].Note.Height);
        ws.DeleteNote(ws.Blocks[0]);
        NoteBlock block = NewTable(ws, Shopping);
        block.Table!.Focus(); block.Table.Select(2, 0); block.Table.Paste([["Obklad šedozelený do koupelny i na chodbu"]]);
        foreach (int percent in new[] { 50, 70, 90, 110, 130, 150, 100 })
        {
            ws.SetZoom(percent); UiEvents();
            Check(block.Table!.CellBounds(0, 3).Right <= block.Table.ClientSize.Width + 1 && block.Table.CellBounds(1, 0).Height >= 33 * percent / 100, $"Zoom {percent}: {block.Table.CellBounds(1, 3)} in {block.Table.ClientSize}");
            Rectangle text = block.Table.TextBounds(2, 0);
            int needs = TextRenderer.MeasureText(block.Note.Table!.Rows[2][0], block.Table.Font, new Size(text.Width, int.MaxValue), TextFormatFlags.WordBreak | TextFormatFlags.TextBoxControl | TextFormatFlags.NoPadding | TextFormatFlags.NoPrefix).Height;
            Check(needs > block.Table.Font.Height * 3 / 2 && text.Height >= needs, $"Zoom {percent}: the last line of a wrapped text needs {needs}, has {text.Height}"); // a line that does not fit whole is not drawn
        }
        ws.RunHistory(undo: true); UiEvents();
        ws.TogglePin(block); UiEvents();
        MemoirNote note = block.Note;
        using (var window = new Form { StartPosition = FormStartPosition.Manual, Location = new(60, 60), Size = new(420, 420) })
        {
            using var home = new MemoirHomeBoard(ws.Session, _ => { }, () => { }) { Dock = DockStyle.Fill };
            var told = new List<string>(); home.TellOverride = told.Add;
            window.Controls.Add(home); window.Show(); window.Activate(); UiEvents();
            TableView table = home.Blocks.Single().Table!;
            table.Focus(); table.Select(4, 3); TableWrite(table, "e-shop"); Check(note.Table!.Rows[4][3] == "e-shop", "Written on Home");
            TableKey(table, Keys.Escape); table.Select(5, 3); Check(!table.RunKey(Keys.Tab) && note.Table.Rows.Length == 6, "Tab adds no row on Home");
            TableKey(table, Keys.Alt | Keys.Up); table.InsertRow(below: true); table.ToggleHeader(); Check(note.Table.Rows.Length == 6 && note.Table.Header && note.Table.Rows[5][0] == "Spárovací hmota", "Shape changed on Home");
            table.Paste([["1", "2"]]); Check(told.Count == 1 && note.Table.Rows[5][3].Length == 0, "Paste over the edge on Home");
            Check(ws.Session.History(ws.CurrentPage!).RunContent(home.Blocks[0], undo: true) is not null && note.Table!.Rows[4][3].Length == 0, "Undo on Home");
            Check(ws.Session.History(ws.CurrentPage!).RunContent(home.Blocks[0], undo: true) is null, "Undo on Home stops at the new note");
            ws.Session.History(ws.CurrentPage!).RunContent(home.Blocks[0], undo: false); ws.Session.Changed(ws.CurrentPage, others: true);
        }
        // A card that is lower than its content by less than a scroll bar, laid out before its window exists as on opening a page.
        foreach (int over in new[] { 2, 8, 14 })
        {
            using var window = new Form { StartPosition = FormStartPosition.Manual, Location = new(60, 60), Size = new(520, 520) };
            var table = new TableView(note) { Bounds = new(0, 0, 200, 60) }; table.PerformLayout(); // too narrow at first, it needs both scroll bars
            table.Size = new(460, table.ContentHeight(460) - over);
            window.Show(); UiEvents(); window.SuspendLayout(); window.Controls.Add(table); window.ResumeLayout(false); UiEvents();
            Check(table.VerticalScroll.Visible, $"The last {over} points of the table cannot be reached");
        }
        f.Restart(dark: false); ws = f.Workspace;
        Check(ws.Blocks.Single().Note.Table!.Rows[4][3] == "e-shop" && ws.Blocks[0].Table!.CellBounds(0, 3).Width > 0, "After a restart");
        ws.SearchBox.Text = "hmota"; ws.Reveal(ws.Session.Document.Search("hmota")[0]); UiEvents(); Check(ws.Blocks[0].Table!.Cell == (5, 0), "Found cell " + ws.Blocks[0].Table!.Cell);
    }

    private static void TableShots(string folder)
    {
        Directory.CreateDirectory(folder);
        foreach (bool dark in new[] { true, false })
        {
            using MemoirFixture f = PictureFixture(dark ? PageMode.Page : PageMode.Board);
            MemoirWorkspace ws = f.Workspace;
            ws.ApplyTheme(dark);
            NoteBlock block = NewTable(ws, Shopping);
            block.EditTitle(); block.TitleBox.Text = "Co koupit"; UiEvents();
            if (dark) foreach (var (kind, text) in new[] { (CalloutKind.Info, "Ceny jsou z 28. prosince, doprava není započítaná."), (CalloutKind.Tip, "Zbytek obkladu schovat, na opravu stačí pět kusů.") })
            {
                NoteBlock callout = ws.AddNote(NoteKind.Callout)!; Type(callout.Editor, text); ws.SetCallout(callout, kind);
            }
            block = ws.Blocks[0];
            void Shot(string name)
            {
                UiEvents(); Thread.Sleep(150); UiEvents();
                using var bitmap = new Bitmap(f.Window.Width, f.Window.Height);
                using (Graphics g = Graphics.FromImage(bitmap)) g.CopyFromScreen(f.Window.Location, Point.Empty, bitmap.Size);
                bitmap.Save(Path.Combine(folder, $"mem040c-{name}-{(dark ? "tma" : "svetlo")}.png"), ImageFormat.Png);
            }
            f.Window.Activate(); block.Table!.Focus(); block.Table.Select(4, 3);
            ws.Canvas.AutoScrollPosition = Point.Empty; Shot(dark ? "stranka" : "nastenka");
            block.Table.SelectArea(1, 1, 3, 2); Shot("vyber");
            PressTool(f, "MemoirTableRow"); Shot("nabidka");
        }
    }
}
