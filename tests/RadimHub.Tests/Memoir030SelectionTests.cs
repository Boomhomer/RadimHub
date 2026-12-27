using System.Drawing.Imaging;
using System.Reflection;
using RadimHub.Modules.Memoir.Data;
using RadimHub.Modules.Memoir.UI;

/// <summary>Memoir 0.3.0, block B: several notes selected on the board. Synthetic data in temporary directories only.</summary>
internal static partial class RadimNexusTests
{
    private const int LeftButton = 1, ControlKey = 8;

    private static MemoirDocument BoardDocument(params Rectangle[] places)
    {
        var document = new MemoirDocument();
        var notebook = new MemoirNotebook { Name = "Blok" };
        var board = new MemoirPage { Title = "Nástěnka", Mode = PageMode.Board, Modified = DateTimeOffset.Now };
        for (int i = 0; i < places.Length; i++)
            board.Notes.Add(new()
            {
                Kind = i % 3 == 2 ? NoteKind.Checklist : i % 3 == 1 ? NoteKind.Sticky : NoteKind.Text, Color = i % 3 == 1 ? "yellow" : null, Title = i % 2 == 0 ? "Poznámka " + i : null, Text = "text " + i,
                Items = i % 3 == 2 ? [new() { Text = "položka" }] : null, X = places[i].X, Y = places[i].Y, Width = places[i].Width, Height = places[i].Height
            });
        notebook.Pages.Add(board);
        notebook.Pages.Add(new MemoirPage { Title = "Cíl", Mode = PageMode.Board, Modified = DateTimeOffset.Now });
        document.Notebooks.Add(notebook);
        MemoirDocument.DeriveTexts(document);
        return document;
    }

    private static readonly Rectangle[] ThreeNotes = [new(48, 72, 200, 120), new(290, 100, 240, 140), new(560, 250, 180, 100)];

    private static void Mouse(Control control, uint message, Point at, int keys = LeftButton) => SendMessage(control.Handle, message, keys, MakeLParam(at.X, at.Y));

    private static void DragMouse(Control control, Point from, Point to, bool release = true)
    {
        // The pointer moves over the screen; a dragged note moves with it.
        Point middle = control.PointToScreen(new((from.X + to.X) / 2, (from.Y + to.Y) / 2)), end = control.PointToScreen(to);
        Mouse(control, 0x201, from);
        Mouse(control, 0x200, control.PointToClient(middle)); Mouse(control, 0x200, control.PointToClient(end));
        if (release) Mouse(control, 0x202, control.PointToClient(end), 0);
        UiEvents();
    }

    private static void Pick(Control part, Point at) { Mouse(part, 0x201, at, LeftButton | ControlKey); Mouse(part, 0x202, at, ControlKey); UiEvents(); }
    private static string Picked(MemoirWorkspace ws) => string.Join(",", ws.Selection.Select(block => ws.Blocks.ToList().IndexOf(block)));
    private static string PlacesOf(IEnumerable<MemoirNote> notes) => string.Join(" ", notes.Select(note => $"{note.X},{note.Y},{note.Width}x{note.Height}"));

    /// <summary>The blocks stand where their notes say, whatever the scroll position is.</summary>
    private static void CheckShown(MemoirWorkspace ws)
    {
        float scale = ws.DeviceDpi / 96f * ws.ZoomPercent / 100f; Point scroll = ws.Canvas.AutoScrollPosition;
        foreach (NoteBlock block in ws.Blocks)
            Check(block.Left == (int)Math.Round(block.Note.X * scale) + scroll.X && block.Top == (int)Math.Round(block.Note.Y * scale) + scroll.Y, $"Block at {block.Bounds}, note {block.Note.X},{block.Note.Y}");
    }

    private static void SelectionPicking()
    {
        using var f = new MemoirFixture();
        Seed(f, BoardDocument(ThreeNotes));
        MemoirWorkspace ws = f.Workspace;
        ws.OpenPage(PageNamed(ws, "Nástěnka"));
        FloatingBar bar = ws.SelectionBar;
        Check(!bar.Visible && Picked(ws) == "", "Nothing selected at the start");

        // The rectangle marks what it touches; during the drag already, without the bar.
        DragMouse(ws.Canvas, new(20, 20), new(320, 130), release: false);
        Check(Picked(ws) == "0,1" && !bar.Visible, "During the rectangle: " + Picked(ws));
        Mouse(ws.Canvas, 0x202, new(320, 130), 0); UiEvents();
        Check(Picked(ws) == "0,1" && bar is { Visible: true, Caption: "Vybráno 2" } && ws.Canvas.Focused, "Rectangle: " + bar.Caption);
        Check(ws.Selection.All(block => block.MenuButton.Visible && block.AccessibleDescription == "Vybráno"), "Marks of a selected note");
        DragMouse(ws.Canvas, new(540, 20), new(545, 60));
        Check(Picked(ws) == "" && !bar.Visible, "Rectangle over nothing: " + Picked(ws));

        // Ctrl+click anywhere on the top strip: the edge, the title, the handle, a text and items without a title.
        foreach (var (index, part) in new (int, Func<NoteBlock, Control>)[] { (0, b => b), (0, b => b.TitleBox), (1, b => b.Editor), (1, b => b.MenuButton), (2, b => b.TitleBox) })
        {
            ws.Canvas.Focus();
            Control target = part(ws.Blocks[index]);
            if (target == ws.Blocks[index].MenuButton) { ws.SelectNotes([ws.Blocks[index]]); UiEvents(); }
            string expected = target is NoteHandle ? "" : index.ToString();
            Pick(target, new(6, 6));
            Check(Picked(ws) == expected && ws.Canvas.Focused && !ws.NoteMenu.Visible, $"Ctrl+click on {target.Name} of {index}: {Picked(ws)}");
            if (expected.Length > 0) Pick(target, new(6, 6));
            Check(Picked(ws) == "", "Second Ctrl+click");
        }
        // Lower in the text Ctrl+click belongs to the text.
        Pick(ws.Blocks[0].Editor, new(6, 40));
        Check(Picked(ws) == "" && ws.Blocks[0].Editor.Focused, "Ctrl+click in the text");

        ws.Canvas.Focus();
        Check(ws.RunKey(Keys.Control | Keys.A) && Picked(ws) == "0,1,2" && bar.Caption == "Vybráno 3", "Ctrl+A");
        // Escape during a rectangle returns the selection, the next one ends it.
        DragMouse(ws.Canvas, new(20, 20), new(60, 100), release: false);
        Check(Picked(ws) == "0", "New rectangle: " + Picked(ws));
        Check(ws.RunKey(Keys.Escape) && Picked(ws) == "0,1,2", "Escape in the rectangle: " + Picked(ws));
        Mouse(ws.Canvas, 0x202, new(60, 100), 0); UiEvents();
        Check(ws.RunKey(Keys.Escape) && Picked(ws) == "" && !bar.Visible && !ws.RunKey(Keys.Escape), "Escape");

        // Writing ends the selection and the keys belong to the text.
        ws.RunKey(Keys.Control | Keys.A);
        Mouse(ws.Blocks[0].Editor, 0x201, new(6, 40)); Mouse(ws.Blocks[0].Editor, 0x202, new(6, 40), 0); UiEvents();
        Check(Picked(ws) == "" && ws.Blocks[0].Editor.Focused, "Click into a text");
        foreach (Keys key in new[] { Keys.Delete, Keys.Left, Keys.Control | Keys.A, Keys.Escape }) Check(!ws.RunKey(key), "Key taken from the text: " + key);
        Letters(ws.Blocks[0].Editor, "x");
        Check(ws.Blocks[0].Editor.Text.Contains('x'), "Writing");

        // A press on an unselected note, a menu of it, the page mode and another page end it as well.
        void Again() { ws.Canvas.Focus(); ws.SelectNotes(ws.Blocks.Take(2)); UiEvents(); Check(Picked(ws) == "0,1", "Again"); }
        Again(); Mouse(ws.Blocks[2], 0x201, new(8, 8)); Mouse(ws.Blocks[2], 0x202, new(8, 8), 0); UiEvents();
        Check(Picked(ws) == "", "Press on another note");
        Again(); ws.SetMode(PageMode.Page); UiEvents();
        Check(Picked(ws) == "" && !bar.Visible && !ws.RunKey(Keys.Control | Keys.A), "Page mode");
        ws.SetMode(PageMode.Board); Again(); ws.OpenPage(PageNamed(ws, "Cíl")); ws.OpenPage(PageNamed(ws, "Nástěnka"));
        Check(Picked(ws) == "" && !bar.Visible, "Another page");
    }

    private static void SelectionMoving()
    {
        using var f = new MemoirFixture();
        Seed(f, BoardDocument(ThreeNotes));
        MemoirWorkspace ws = f.Workspace;
        MemoirPage page = PageNamed(ws, "Nástěnka");
        ws.OpenPage(page); ws.SetGrid(false);
        string start = PlacesOf(page.Notes);
        void One(string what, string after)
        {
            Check(PlacesOf(page.Notes) == after, $"{what}: {PlacesOf(page.Notes)}, expected {after}"); CheckShown(ws);
            Check(ws.RunHistory(undo: true) && PlacesOf(page.Notes) == start && Picked(ws) == "0,1", $"Undo of {what}: {PlacesOf(page.Notes)} / {Picked(ws)}"); CheckShown(ws);
            Check(ws.RunHistory(undo: false) && PlacesOf(page.Notes) == after, "Redo of " + what);
            ws.RunHistory(undo: true); CheckShown(ws);
        }
        string Moved(int x, int y) => PlacesOf(page.Notes.Select((note, i) => i > 1 ? note : new MemoirNote { X = ThreeNotes[i].X + x, Y = ThreeNotes[i].Y + y, Width = note.Width, Height = note.Height }));
        Letters(ws.Blocks[0].Editor, "rozepsáno ");
        ws.Canvas.Focus(); ws.SelectNotes(ws.Blocks.Take(2)); UiEvents();

        DragMouse(ws.Blocks[1], new(8, 8), new(58, 38), release: false);
        Check(ws.Blocks[0].Left == 98 && ws.Blocks[1].Left == 340 && ws.Blocks[2].Left == 560 && !ws.SelectionBar.Visible, "Both move under the mouse: " + ws.Blocks[0].Left);
        Mouse(ws.Blocks[1], 0x202, new(8, 8), 0); UiEvents();
        One("drag", Moved(50, 30));
        Check(ws.Blocks[0].Editor.Text.Contains("rozepsáno ", StringComparison.Ordinal), "Written text lost");
        Check(ws.SelectionBar.Visible && ws.Canvas.Focused, "The selection stays");

        // Escape returns all of them, also with the keyboard on the board.
        DragMouse(ws.Blocks[0], new(8, 8), new(90, 60), release: false);
        Check(ws.RunKey(Keys.Escape), "Escape in a drag"); Mouse(ws.Blocks[0], 0x202, new(8, 8), 0); UiEvents();
        Check(PlacesOf(page.Notes) == start && Picked(ws) == "0,1", "Cancelled drag"); CheckShown(ws);

        // At the edge the group stops whole; spacing stays.
        DragMouse(ws.Blocks[1], new(8, 8), new(-272, -92));
        One("drag to the corner", Moved(-48, -72));
        // The grid: the held note snaps, the others keep their distance; at the edge by whole steps.
        ws.SetGrid(true);
        DragMouse(ws.Blocks[1], new(8, 8), new(48, 38));
        One("grid", Moved(336 - 290, 120 - 100));
        DragMouse(ws.Blocks[1], new(8, 8), new(-272, -92));
        One("grid at the edge", Moved(264 - 290, 48 - 100));

        // Arrows: a step of the grid or 4, stop at the edge, a held key is one step of the history.
        Check(ws.RunKey(Keys.Right), "Arrow"); One("arrow with the grid", Moved(24, 0));
        ws.SetGrid(false); ws.RunKey(Keys.Up); One("arrow", Moved(0, -4));
        void Key(Keys key, bool repeat)
        {
            var message = Message.Create(ws.Canvas.Handle, 0x100, (nint)key, repeat ? 1 << 30 : 0);
            Check(ws.Canvas.PreProcessMessage(ref message), "Key not taken " + key);
        }
        Key(Keys.Down, false); for (int i = 0; i < 9; i++) Key(Keys.Down, true);
        One("held arrow", Moved(0, 40));
        Key(Keys.Left, false); Key(Keys.Left, false);
        Check(PlacesOf(page.Notes) == Moved(-8, 0) && ws.RunHistory(undo: true) && PlacesOf(page.Notes) == Moved(-4, 0) && ws.RunHistory(undo: true) && PlacesOf(page.Notes) == start, "Two presses are two steps");
        for (int i = 0; i < 40; i++) ws.RunKey(Keys.Left);
        Check(page.Notes[0].X == 0 && page.Notes[1].X == 242, "Arrows at the edge: " + PlacesOf(page.Notes)); CheckShown(ws);

        // One note alone moves without its size, a resize without its place.
        ws.ClearSelection(); (int w, int h) = (page.Notes[2].Width, page.Notes[2].Height);
        DragMouse(ws.Blocks[2], new(8, 8), new(38, 28));
        Check(page.Notes[2] is { X: 590, Y: 270 } && page.Notes[2].Width == w && page.Notes[2].Height == h && page.Notes[0].X == 0, "Single move: " + PlacesOf(page.Notes));

        // Scrolled far away: the places follow the board, not the window.
        page.Notes[2].X = 2400; page.Notes[2].Y = 1800; ws.RefreshNotes(); ws.SetMode(PageMode.Page); ws.SetMode(PageMode.Board);
        ws.Canvas.AutoScrollPosition = new(1800, 1300); UiEvents();
        ws.Canvas.Focus(); ws.SelectNotes([ws.Blocks[1], ws.Blocks[2]]);
        (int x1, int y1) = (page.Notes[1].X, page.Notes[1].Y);
        DragMouse(ws.Blocks[2], new(8, 8), new(-32, -12));
        Check(page.Notes[2] is { X: 2360, Y: 1780 } && page.Notes[1].X == x1 - 40 && page.Notes[1].Y == y1 - 20, "Scrolled: " + PlacesOf(page.Notes)); CheckShown(ws);
        Check(ws.Flush(), "Save"); string saved = PlacesOf(page.Notes);
        f.Restart(); Check(PlacesOf(PageNamed(f.Workspace, "Nástěnka").Notes) == saved, "Restart");
    }

    private static void SelectionArranging()
    {
        using var f = new MemoirFixture();
        Seed(f, BoardDocument([.. ThreeNotes, new(900, 40, 150, 90)]));
        MemoirWorkspace ws = f.Workspace;
        MemoirPage page = PageNamed(ws, "Nástěnka");
        ws.OpenPage(page); ws.Canvas.Focus(); ws.SelectNotes(ws.Blocks.Take(3)); UiEvents();
        string start = PlacesOf(page.Notes);
        // The selection spans 48–740 × 72–350.
        foreach (var (name, x, y) in new (string, int[], int[])[]
        {
            ("Left", [48, 48, 48], [72, 100, 250]), ("Middle", [294, 274, 304], [72, 100, 250]), ("Right", [540, 500, 560], [72, 100, 250]),
            ("Top", [48, 290, 560], [72, 72, 72]), ("Center", [48, 290, 560], [151, 141, 161]), ("Bottom", [48, 290, 560], [230, 210, 250]),
            // Across there is room: (560 − 248 − 240) / 2 = 36. Down there is none, the middles 132 and 300 get 216 between them.
            ("Across", [48, 284, 560], [72, 100, 250]), ("Down", [48, 290, 560], [72, 146, 250])
        })
        {
            f.Click("MemoirArrange" + name);
            string expected = PlacesOf(page.Notes.Select((note, i) => i > 2 ? note : new MemoirNote { X = x[i], Y = y[i], Width = note.Width, Height = note.Height }));
            string after = PlacesOf(page.Notes);
            Check(after == expected, $"{name}: {after}, expected {expected}"); CheckShown(ws);
            f.Click("MemoirArrange" + name);
            Check(PlacesOf(page.Notes) == after, name + " twice");
            Check(ws.RunHistory(undo: true) && PlacesOf(page.Notes) == start && Picked(ws) == "0,1,2", "Undo " + name);
            Check(ws.RunHistory(undo: false) && PlacesOf(page.Notes) == after, "Redo " + name); ws.RunHistory(undo: true);
        }
        Check(!ws.RunHistory(undo: true), "An action without a change left a step");
        // The commands need two and three notes.
        bool On(string name) => f.Find<Button>("MemoirArrange" + name).Enabled;
        ws.SelectNotes(ws.Blocks.Take(2)); Check(On("Left") && On("Bottom") && !On("Across") && !On("Down"), "Two notes");
        ws.SelectNotes(ws.Blocks.Take(1)); Check(!On("Left") && !On("Down") && f.Find<Button>("MemoirSelectionMore").Enabled, "One note");
        // A note gone meanwhile is skipped by an undo.
        ws.SelectNotes(ws.Blocks.Take(3)); f.Click("MemoirArrangeLeft");
        MemoirNote gone = page.Notes[1]; page.Notes.Remove(gone); ws.RefreshNotes(); UiEvents();
        Check(ws.RunHistory(undo: true) && page.Notes[0].X == 48 && page.Notes[1].X == 560 && gone.X == 48 && !page.Notes.Contains(gone), "Missing note");
    }

    private static void SelectionDeleteAndSend()
    {
        using var f = new MemoirFixture();
        MemoirDocument seed = BoardDocument([.. ThreeNotes, new(800, 40, 150, 90)]);
        seed.Notebooks[0].Pages[0].Notes[1].Pinned = true;
        seed.Notebooks[0].Pages[1].Notes.Add(new() { Title = "Už tam je", Text = "a", X = 300, Y = 90, Width = 200, Height = 200 });
        Seed(f, seed);
        MemoirWorkspace ws = f.Workspace;
        MemoirPage page = PageNamed(ws, "Nástěnka"), target = PageNamed(ws, "Cíl");
        ws.OpenPage(page);
        MemoirNote[] all = [.. page.Notes]; string start = PlacesOf(all);
        Letters(ws.Blocks[0].Editor, "Rozepsáno ");
        void Choose() { ws.Canvas.Focus(); ws.SelectNotes([ws.Blocks[0], ws.Blocks[1], ws.Blocks[3]]); UiEvents(); }
        Choose();
        Check(ws.RunKey(Keys.Delete) && page.Notes.SequenceEqual([all[2]]) && ws.Blocks.Count == 1 && f.Confirmations.Count == 0 && !ws.SelectionBar.Visible && ws.Canvas.Focused, "Delete");
        Check(!ws.Document.PinnedNotes().Any(), "Pinned note stays on Home");
        Check(ws.RunHistory(undo: true) && page.Notes.SequenceEqual(all) && PlacesOf(page.Notes) == start && Picked(ws) == "0,1,3" && all[0].Text.Contains("Rozepsáno ", StringComparison.Ordinal) &&
            ws.Blocks[0].Editor.Text.Contains("Rozepsáno ", StringComparison.Ordinal) && ws.Document.PinnedNotes().Single().Note == all[1], "Undo of a delete: " + PlacesOf(page.Notes));
        Check(ws.RunHistory(undo: false) && page.Notes.SequenceEqual([all[2]]) && ws.RunHistory(undo: true) && page.Notes.SequenceEqual(all), "Redo of a delete");
        // The step before is the writing, still there.
        Check(ws.RunHistory(undo: true) && !all[0].Text.Contains("Rozepsáno", StringComparison.Ordinal) && ws.RunHistory(undo: false) && all[0].Text.Contains("Rozepsáno", StringComparison.Ordinal), "Writing before the delete");

        // To a page where something is in the way: all of them below it in the same arrangement.
        Letters(ws.Blocks[1].Editor, "Lístek "); Choose();
        ws.SelectionMenu.Show(ws, new Point(300, 200)); UiEvents();
        var move = (ToolStripMenuItem)ws.SelectionMenu.Items["MemoirSelectionMove"]!;
        Check(((ToolStripMenuItem)move.DropDownItems[0]).DropDownItems.Cast<ToolStripItem>().Select(item => item.Text).SequenceEqual(["Cíl"]), "Targets");
        ws.SelectionMenu.Close();
        ws.SendSelection(target); UiEvents();
        string sent = PlacesOf(target.Notes);
        Check(page.Notes.SequenceEqual([all[2]]) && target.Notes.Skip(1).SequenceEqual([all[0], all[1], all[3]]) && !ws.Dirty, "Send");
        Check(PlacesOf(target.Notes.Skip(1)) == "24,346,200x120 266,374,240x140 776,314,150x90", "Arrangement: " + sent);
        Check(all[1].Text.Contains("Lístek ", StringComparison.Ordinal) && all[1].Pinned, "Text and pin");
        Check(ws.RunHistory(undo: true) && page.Notes.SequenceEqual(all) && PlacesOf(page.Notes) == start && target.Notes.Count == 1 && Picked(ws) == "0,1,3", "Undo of a send: " + PlacesOf(page.Notes));
        Check(ws.RunHistory(undo: false) && PlacesOf(target.Notes) == sent && page.Notes.Count == 1, "Redo of a send");
        // One of them deleted on the target meanwhile: the undo returns the others.
        target.Notes.Remove(all[3]);
        Check(ws.RunHistory(undo: true) && page.Notes.SequenceEqual([all[0], all[1], all[2]]) && target.Notes.Count == 1, "Undo without a missing note");
        Check(ws.Flush(), "Save");
        f.Restart();
        Check(PageNamed(f.Workspace, "Nástěnka").Notes.Select(note => note.Id).SequenceEqual([all[0].Id, all[1].Id, all[2].Id]) && PageNamed(f.Workspace, "Nástěnka").Notes[1].Text.Contains("Lístek ", StringComparison.Ordinal), "Restart");

        // Home takes back the content of a note only, never a group step.
        using var home = new NotesFixture(HomeGroupDocument());
        MemoirWorkspace memoir = home.Workspace!;
        MemoirPage board = PageNamed(memoir, "Nástěnka"); MemoirNote pinned = board.Notes[0];
        memoir.OpenPage(board); memoir.SetGrid(false); memoir.Canvas.Focus(); memoir.SelectNotes(memoir.Blocks.Take(2)); memoir.RunKey(Keys.Right);
        string shifted = PlacesOf(board.Notes);
        NoteBlock card = OnHome(home, pinned);
        card.Editor.Focus(); HomeKey(card.Editor, UndoKey);
        Check(PlacesOf(board.Notes) == shifted, "Home took back a group step");
        InMemoir(home, pinned); memoir.Canvas.Focus();
        Check(memoir.RunHistory(undo: true) && pinned.X == ThreeNotes[0].X, "Memoir takes it back");
    }

    private static MemoirDocument HomeGroupDocument()
    {
        MemoirDocument document = BoardDocument(ThreeNotes);
        document.Notebooks[0].Pages[0].Notes[0].Pinned = true;
        return document;
    }

    private static void SelectionBarAndLimits()
    {
        using var f = new MemoirFixture(size: new Size(840, 600));
        Rectangle[] Grid(int count) => [.. Enumerable.Range(0, count).Select(i => new Rectangle(24 + i % 5 * 260, 24 + i / 5 * 170, 240, 150))];
        MemoirDocument document = BoardDocument(Grid(100));
        document.Notebooks[0].Pages.Add(new MemoirPage { Title = "Dvacet", Mode = PageMode.Board, Modified = DateTimeOffset.Now });
        document.Notebooks[0].Pages[^1].Notes.AddRange(BoardDocument(Grid(20)).Notebooks[0].Pages[0].Notes);
        Seed(f, document, size: new Size(840, 600));
        MemoirWorkspace ws = f.Workspace;
        FloatingBar bar = ws.SelectionBar;
        void Whole(string where)
        {
            Check(bar.Visible && ws.Canvas.ClientRectangle.Contains(bar.Bounds) && !bar.Bounds.IntersectsWith(f.Find<Control>("MemoirBoardBar").Bounds), $"Bar {where}: {bar.Bounds} in {ws.Canvas.ClientRectangle}");
            Check(bar.Buttons.All(button => bar.ClientRectangle.Contains(button.Bounds)), "Buttons " + where);
        }
        foreach ((string title, int count) in new[] { ("Dvacet", 20), ("Nástěnka", 100) })
        {
            ws.OpenPage(PageNamed(ws, title)); ws.Canvas.Focus();
            foreach (int index in new[] { 0, 4, 9, count - 1 })
            {
                ws.SelectNotes([ws.Blocks[index], ws.Blocks[Math.Max(0, index - 1)]]); Whole($"{title} {index}");
                ws.Canvas.ScrollControlIntoView(ws.Blocks[index]); ws.PerformLayout(); UiEvents(); Whole($"{title} {index} scrolled");
            }
            ws.RunKey(Keys.Control | Keys.A); Whole("all"); Check(bar.Caption.EndsWith(count.ToString(), StringComparison.Ordinal), bar.Caption);
            string before = PlacesOf(ws.CurrentPage!.Notes);
            ws.RunKey(Keys.Right); DragMouse(ws.Blocks[0], new(8, 8), new(28, 28)); f.Click("MemoirArrangeTop"); CheckShown(ws);
            Check(ws.RunHistory(true) && ws.RunHistory(true) && ws.RunHistory(true) && PlacesOf(ws.CurrentPage.Notes) == before && !ws.RunHistory(true), "Three steps with " + count);
        }
        // The narrowest window shows only the number.
        f.Window.Size = new(660, 480); UiEvents(); Whole("narrow");
        ws.SetFocusMode(true); Check(bar.Visible && ws.Selection.Any(), "Focus mode"); ws.SetFocusMode(false); UiEvents();

        // The menu of a selected note works with all, of another one with that one.
        ws.SelectNotes(ws.Blocks.Take(2)); ws.Blocks[0].MenuButton.PerformClick(); UiEvents();
        Check(ws.SelectionMenu.Visible && !ws.NoteMenu.Visible, "Menu of the selection"); ws.SelectionMenu.Close();
        ws.Blocks[7].MenuButton.Visible = true; ws.Blocks[7].MenuButton.PerformClick(); UiEvents();
        Check(ws.NoteMenu.Visible && !ws.Selection.Any(), "Menu of another note"); ws.NoteMenu.Close();
        ws.Canvas.Focus(); ws.SelectNotes(ws.Blocks.Take(2)); Check(ws.RunKey(Keys.Apps), "Menu key"); UiEvents(); Check(ws.SelectionMenu.Visible, "Menu from the keyboard"); ws.SelectionMenu.Close();

        // Read-only: selecting works, nothing changes.
        Check(ws.Flush(), "Save");
        using (ws.Session.TryFreeze())
        {
            ws.Canvas.Focus(); ws.RunKey(Keys.Control | Keys.A); UiEvents();
            string before = PlacesOf(ws.CurrentPage!.Notes);
            Check(ws.Selection.Count() == 100 && bar.Visible && bar.Buttons.All(button => !button.Enabled), "Read-only bar");
            ws.RunKey(Keys.Right); ws.RunKey(Keys.Delete); ws.Arrange(MemoirWorkspace.Arrangement.Left); ws.SendSelection(PageNamed(ws, "Cíl")); DragMouse(ws.Blocks[0], new(8, 8), new(60, 60));
            Check(PlacesOf(ws.CurrentPage.Notes) == before && !ws.Dirty, "Read-only notes changed"); CheckShown(ws);
            Pick(ws.Blocks[0], new(6, 6)); Check(ws.Selection.Count() == 99, "Read-only Ctrl+click");
        }
        UiEvents(); Check(bar.Buttons.All(button => button.Enabled), "Enabled again");
    }

    private static MemoirDocument SelectionShotDocument()
    {
        MemoirDocument document = EditorShotDocument();
        MemoirPage board = document.Notebooks[0].Pages.Single(p => p.Title == "Zazimování");
        board.Mode = PageMode.Board;
        board.Notes[0].Text = "Odjezd v pátek po obědě. Klíče má soused, vrátit v neděli."; board.Notes[0].Width = board.Notes[1].Width = 408; board.Notes[0].Y = 72; board.Notes[0].Height = 168;
        board.Notes[1].Height = 288; board.Notes[1].Items!.Add(new() { Text = "Zazimovat nábytek" });
        foreach (MemoirNote note in board.Notes) note.Pinned = false;
        (board.Notes[2].Y, board.Notes[3].Y) = (72, 240);
        board.Notes.Add(new() { Title = "Kontakty", Text = "Soused Karel, kominík, elektrikář. Čísla jsou na stránce Kontakty.", X = 528, Y = 384, Width = 336, Height = 168 });
        MemoirDocument.DeriveTexts(document);
        return document;
    }

    private static void SelectionShots(string directory)
    {
        Directory.CreateDirectory(directory);
        foreach (bool dark in new[] { false, true })
        foreach (float scale in new[] { 1f, 1.5f })
        foreach (Size logical in new[] { new Size(1296, 860), new Size(840, 600) })
        {
            using ScaledSystem? scaled = scale > 1 ? new ScaledSystem(scale) : null;
            string suffix = $"{(int)(scale * 100)}-{(logical.Width > 1000 ? "bezne" : "minimalni")}-{(dark ? "tma" : "svetlo")}.png";
            using var f = new MemoirFixture();
            Seed(f, SelectionShotDocument(), dark, new((int)(logical.Width * scale), (int)(logical.Height * scale)));
            MemoirWorkspace ws = f.Workspace;
            ws.OpenPage(PageNamed(ws, "Zazimování")); ws.SetGrid(true);
            if (scale > 1) ScaleNative(ws, scale);
            foreach (MemoirNotebook other in ws.Document.Notebooks.Skip(1)) ws.Tree.Find(other)!.Collapse();
            ws.Session.SetDoneLast(ws.Blocks[1].Note, true);
            void Save(string name) { UiEvents(); using Bitmap bitmap = Capture(f.Window); bitmap.Save(Path.Combine(directory, name + "-" + suffix), ImageFormat.Png); }
            ws.Canvas.Focus(); ws.SelectNotes(ws.Blocks.Skip(2)); Save("b-vyber");
            DragMouse(ws.Canvas, new((int)(500 * scale), (int)(40 * scale)), new((int)(880 * scale), (int)(300 * scale)), release: false); Save("b-tazeni");
            ws.RunKey(Keys.Escape); Mouse(ws.Canvas, 0x202, new(5, 5), 0);
        }
    }
}
