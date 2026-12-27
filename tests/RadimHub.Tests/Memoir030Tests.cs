using System.Drawing.Imaging;
using System.Reflection;
using RadimHub.Core;
using RadimHub.Modules.Memoir.Data;
using RadimHub.Modules.Memoir.UI;
using RadimHub.Shell;
using RadimHub.Shell.UI;

/// <summary>
/// Memoir 0.3.0 (docs/MEMOIR_0_3_0_PLAN.md): the navigation panel, the empty workspace and the checklist with finished items
/// below. Synthetic data in temporary directories only.
/// </summary>
internal static partial class RadimNexusTests
{
    internal static void RegisterMemoir030(Action<string, Action> run, string? screenshots)
    {
        run("MEM-030-A panel: an empty Memoir offers the first block and writes at once, the last deleted block brings it back", PanelEmpty);
        run("MEM-030-A panel: the plus of a heading, block and topic adds in its place and never closes the row", PanelPlus);
        run("MEM-030-A panel: long names, hidden count, keyboard and read-only data", PanelNamesAndReadOnly);
        run("MEM-030-A checklist: finished below – the stored order stays, new items, order inside a group, writing", DoneLastOrder);
        run("MEM-030-A checklist: the mouse waits before an item moves, the keyboard does not", DoneLastDelay);
        run("MEM-030-A checklist: start over is one undo step, in Memoir and on Home", ChecklistStartOver);
        run("MEM-030-A checklist: 0 items, all finished and 500 items", DoneLastCounts);
        run("MEM-030-A view: shared by Memoir and Home, kept by a move, copy, undo and restart, never part of the notes", DoneLastView);
        run("MEM-030-B selection: rectangle, Ctrl+click, Ctrl+A, Escape; writing ends it", SelectionPicking);
        run("MEM-030-B selection: a common move with the grid, at the edge and cancelled, arrows, always one undo", SelectionMoving);
        run("MEM-030-B selection: six alignments and two spreads, one undo and redo", SelectionArranging);
        run("MEM-030-B selection: delete and move to a page with written text, undo, redo, Home and restart", SelectionDeleteAndSend);
        run("MEM-030-B selection: the bar stays whole on the board, menus, 20 and 100 notes, read-only data", SelectionBarAndLimits);
        run("MEM-030-C zoom: bar, keys and wheel, the place under the pointer stays, the page and Home stay at 100 %", ZoomSteps);
        run("MEM-030-C zoom: moving, resizing, grid and selection at every zoom and DPI change only what they should", ZoomPlaces);
        run("MEM-030-C zoom: writing, theme, mode and undo keep the same stored text as 100 %", ZoomWriting);
        run("MEM-030-C zoom: show all, restart, own zoom of every page, read-only data and a damaged layout", ZoomFitAndStore);
        if (screenshots is not null) run("MEM-030-C: capture the zoom", () => ZoomShots(screenshots));
        if (screenshots is not null) run("MEM-030-B: capture the selection", () => SelectionShots(screenshots));
        if (screenshots is not null) run("MEM-030-A: capture the panel and the checklist", () => Memoir030Shots(screenshots));
    }

    /// <summary>The plus of a row, pressed and released as a mouse does.</summary>
    private static void ClickPlus(MemoirTree tree, object tag)
    {
        TreeNode node = tree.Find(tag)!;
        node.EnsureVisible();
        Rectangle plus = tree.PlusBounds(node);
        Check(!plus.IsEmpty, "No plus at " + node.Text);
        nint at = MakeLParam(plus.X + plus.Width / 2, plus.Y + plus.Height / 2);
        SendMessage(tree.Handle, 0x201, 1, at); SendMessage(tree.Handle, 0x202, 0, at); UiEvents();
    }

    // ---- Panel -----------------------------------------------------------------------------------------------------

    private static void PanelEmpty()
    {
        using var f = new MemoirFixture();
        MemoirWorkspace ws = f.Workspace;
        bool Shown(string name) => f.Find<Control>(name).Visible;
        void Empty(string state)
        {
            Check(Shown("MemoirEmpty") && f.Find<Button>("MemoirEmptyAction") is { Visible: true, Text: "Vytvořit první blok" } && Shown("MemoirNoNotebooks") && Shown("MemoirAddNotebook") &&
                !Shown("MemoirTree") && !Shown("MemoirModePage") && !Shown("MemoirModeBoard") && !Shown("MemoirPageMenu") && !Shown("MemoirBoardBar") && !Shown("MemoirHint"), "Empty Memoir " + state);
            Control pane = f.Find<Control>("MemoirEmpty");
            Check(Math.Abs(pane.Left + pane.Width / 2 - ws.Canvas.Width / 2) <= 1 && pane.Top > 0 && pane.Bottom <= ws.Canvas.Height, "Place of the empty state " + pane.Bounds);
        }
        Empty("at the start");
        f.Answers.Enqueue(null); f.Click("MemoirEmptyAction");
        Check(ws.Document.Notebooks.Count == 0, "Cancelled name created a block");
        f.Answers.Enqueue("Domácnost"); f.Click("MemoirEmptyAction");
        Check(ws.Document.Notebooks.Single() is { Name: "Domácnost", Pages: [{ Title: "Nová stránka", Mode: PageMode.Page }] } && ws.CurrentPage == ws.Document.Notebooks[0].Pages[0], "First block");
        Check(ws.Blocks.Single().Editor.Focused, "The caret is not in the first page");
        Check(!Shown("MemoirEmpty") && !Shown("MemoirNoNotebooks") && Shown("MemoirTree") && Shown("MemoirModePage") && Shown("MemoirPageMenu"), "Controls after the first block");
        Letters(ws.Blocks[0].Editor, "Ahoj");
        Check(ws.Flush() && ws.CurrentPage!.Notes.Single().Text == "Ahoj", "Writing");

        // A block without pages offers a page at the same place.
        ws.DeletePage(); UiEvents();
        Check(ws.CurrentPage is null && f.Find<Button>("MemoirEmptyAction") is { Visible: true, Text: "Nová stránka" } && Shown("MemoirTree") && !Shown("MemoirModePage"), "Block without pages");
        f.Answers.Enqueue("Nákupy"); f.Click("MemoirEmptyAction");
        Check(ws.CurrentPage is { Title: "Nákupy", Notes.Count: 0 } && !Shown("MemoirEmpty") && f.Find<Control>("MemoirAppend").Focused, "Page from the empty block");
        ws.DeleteNotebook(); UiEvents();
        Empty("after the last block");
        f.Restart(); ws = f.Workspace;
        Empty("after a restart");
    }

    private static void PanelPlus()
    {
        using var f = new MemoirFixture();
        MemoirWorkspace ws = f.Workspace;
        f.Answers.Enqueue("Domácnost"); f.Click("MemoirAddNotebook");
        f.Answers.Enqueue("Práce"); f.Click("MemoirAddNotebook");
        MemoirNotebook home = ws.Document.Notebooks[0], work = ws.Document.Notebooks[1];
        Check(ws.CurrentNotebook == work && ws.Document.Notebooks.Count == 2, "Plus of the heading");
        // The row decides, not the open page.
        f.Answers.Enqueue("Chalupa"); ClickPlus(ws.Tree, home);
        MemoirPage cottage = PageNamed(ws, "Chalupa");
        Check(home.Pages.Contains(cottage) && work.Pages.Count == 1 && ws.CurrentPage == cottage && ws.Tree.Find(home)!.IsExpanded, "Plus of a block");
        f.Answers.Enqueue("Kontakty"); ClickPlus(ws.Tree, cottage);
        MemoirPage contacts = PageNamed(ws, "Kontakty");
        Check(contacts.ParentId == cottage.Id && ws.CurrentPage == contacts, "Plus of a topic");
        Check(ws.Tree.PlusBounds(ws.Tree.Find(contacts)!).IsEmpty, "A subpage has a plus");

        // Cancelled: nothing is added and the row neither opens nor closes.
        foreach (object row in new object[] { home, cottage })
        {
            bool open = ws.Tree.Find(row)!.IsExpanded;
            f.Answers.Enqueue(null); ClickPlus(ws.Tree, row);
            Check(ws.Tree.Find(row)!.IsExpanded == open && home.Pages.Count == 3 && ws.CurrentPage == contacts, "Cancelled plus changed the row");
        }
        // A closed block and topic open for the new page.
        ws.Tree.Find(cottage)!.Collapse(); ws.Tree.Find(home)!.Collapse(); ws.OpenPage(work.Pages[0]); UiEvents();
        Check(!ws.Tree.Find(home)!.IsExpanded, "Not closed");
        f.Answers.Enqueue("Recepty"); ClickPlus(ws.Tree, home);
        Check(ws.Tree.Find(home)!.IsExpanded && ws.CurrentPage!.Title == "Recepty" && !ws.Tree.Find(cottage)!.IsExpanded, "Closed block");
        f.Answers.Enqueue("Vybavení"); ClickPlus(ws.Tree, cottage);
        Check(ws.Tree.Find(cottage)!.IsExpanded && ws.CurrentPage!.Title == "Vybavení" && Outline(home).EndsWith("Chalupa -Kontakty -Vybavení Recepty", StringComparison.Ordinal), "Closed topic: " + Outline(home));

        // Released elsewhere: no command. The rest of the row still works.
        TreeNode node = ws.Tree.Find(home)!; Rectangle plus = ws.Tree.PlusBounds(node); int pages = home.Pages.Count;
        SendMessage(ws.Tree.Handle, 0x201, 1, MakeLParam(plus.X + 5, plus.Y + 5)); SendMessage(ws.Tree.Handle, 0x202, 0, MakeLParam(60, plus.Y + 5)); UiEvents();
        Check(home.Pages.Count == pages && node.IsExpanded, "Released outside the plus");
        ClickRow(ws.Tree, home, 60);
        Check(!ws.Tree.Find(home)!.IsExpanded, "Click on the name");

        // Everything from the keyboard: the menu of a block creates another one.
        var menu = Menu(ws, "_notebookMenu");
        f.Answers.Enqueue("Cestování"); menu.Items["MemoirNotebookNew"]!.PerformClick(); UiEvents();
        Check(ws.Document.Notebooks.Count == 3 && ws.CurrentNotebook!.Name == "Cestování", "New block from the menu");
    }

    private static void PanelNamesAndReadOnly()
    {
        using var f = new MemoirFixture();
        MemoirDocument document = EditorShotDocument();
        document.Notebooks[0].Name = "Domácnost a všechno kolem ní, co se nikam jinam nevejde";
        document.Notebooks[0].Pages.Single(p => p.Title == "Chalupa").Title = "Chalupa na horách se zahradou a studnou";
        Seed(f, document);
        MemoirWorkspace ws = f.Workspace;
        MemoirTree tree = ws.Tree;
        MethodInfo hot = typeof(MemoirTree).GetMethod("SetHot", BindingFlags.Instance | BindingFlags.NonPublic)!;
        FieldInfo tip = typeof(MemoirTree).GetField("_tipText", BindingFlags.Instance | BindingFlags.NonPublic)!;
        TreeNode block = tree.Nodes[0], topic = tree.Find(document.Notebooks[0].Pages[0]) ?? block.Nodes[0], cottage = block.Nodes[1];
        string Tip(TreeNode node, bool plus) { hot.Invoke(tree, [node, plus]); return (string)tip.GetValue(tree)!; }
        Check(Tip(block, true) == "Nová stránka" && Tip(topic, true) == "Nová podstránka" && Tip(block, false) == block.Text && Tip(cottage, false) == cottage.Text && Tip(topic, false) == "", "Hints");
        hot.Invoke(tree, [null, false]);
        ws.SearchBox.Focus();
        Check(tree.PlusVisible(block) && !tree.PlusVisible(cottage), "A topic shows its plus without the pointer");
        hot.Invoke(tree, [cottage, false]);
        Check(tree.PlusVisible(cottage), "No plus under the pointer");
        hot.Invoke(tree, [null, false]);
        tree.Focus(); tree.SelectQuietly(cottage.Tag!);
        Check(tree.PlusVisible(cottage), "No plus on the row of the keyboard");
        using (ws.Session.TryFreeze())
        {
            Check(!f.Find<Control>("MemoirAddNotebook").Visible && tree.PlusBounds(block).IsEmpty && !tree.PlusVisible(cottage), "Plus in read-only notes");
        }
        Check(f.Find<Control>("MemoirAddNotebook").Visible && !tree.PlusBounds(tree.Nodes[0]).IsEmpty, "Plus after the freeze");

        // An empty Memoir during a restore: the text without a button. Unreadable notes are not an empty Memoir.
        using var g = new MemoirFixture();
        using (g.Workspace.Session.TryFreeze()) Check(g.Find<Control>("MemoirEmpty").Visible && !g.Find<Control>("MemoirEmptyAction").Visible, "Button during a restore");
        Check(g.Find<Control>("MemoirEmptyAction").Visible, "Button after a restore");
        g.Close(); File.WriteAllText(Path.Combine(g.Temp.Root, MemoirStore.FileName), "{ broken"); g.Open();
        Check(!g.Find<Control>("MemoirEmpty").Visible && !g.Find<Control>("MemoirNoNotebooks").Visible && g.Find<Label>("MemoirNotice").Visible, "Unreadable notes shown as an empty Memoir");
    }

    // ---- Checklist -------------------------------------------------------------------------------------------------

    /// <summary>A page (or board) with the shopping list of the mockup, pinned to Home.</summary>
    private static MemoirDocument ShoppingDocument(PageMode mode = PageMode.Page)
    {
        var page = new MemoirPage { Title = "Nákupy", Mode = mode, Modified = DateTimeOffset.Now };
        page.Notes.Add(new() { Kind = NoteKind.Checklist, Title = "Nákup", X = 24, Y = 24, Width = 360, Height = 330, Pinned = true, Items =
            [new() { Text = "Mléko" }, new() { Text = "Chléb", Done = true }, new() { Text = "Vejce" }, new() { Text = "Máslo", Done = true }, new() { Text = "Kvásek" }] });
        var document = new MemoirDocument { Notebooks = { new MemoirNotebook { Name = "Domácnost", Pages = { page, new MemoirPage { Title = "Druhá", Modified = DateTimeOffset.Now } } } } };
        MemoirDocument.DeriveTexts(document);
        return document;
    }

    private const string Stored = "Mléko|+Chléb|Vejce|+Máslo|Kvásek", Below = "Mléko|Vejce|Kvásek|*|-|+Chléb|+Máslo";

    private static void ClickBox(ChecklistView list, int row)
    {
        var bounds = (Rectangle)typeof(ChecklistView).GetMethod("RowBounds", BindingFlags.Instance | BindingFlags.NonPublic)!.Invoke(list, [row])!;
        nint at = MakeLParam(8, bounds.Y + bounds.Height / 2);
        SendMessage(list.Handle, 0x201, 1, at); SendMessage(list.Handle, 0x202, 0, at); UiEvents();
    }

    private static void DoneLastOrder()
    {
        using var f = new NotesFixture(ShoppingDocument());
        MemoirWorkspace ws = f.Workspace!;
        MemoirNote note = ws.Blocks[0].Note;
        ChecklistView list = ws.Blocks[0].List!;
        void Is(string shown, string stored, string step) => Check(list.Shown == shown && Rows(note) == stored, $"{step}: {list.Shown} / {Rows(note)}");
        byte[] before = ws.Document.ToJson();
        Is("Mléko|+Chléb|Vejce|+Máslo|Kvásek|*", Stored, "Off");
        ws.Session.SetDoneLast(note, true);
        Is(Below, Stored, "On");
        Check(ws.Document.ToJson().SequenceEqual(before) && !ws.Dirty && note.Text == "Mléko\nChléb\nVejce\nMáslo\nKvásek", "The notes changed");
        ws.Session.SetDoneLast(note, false);
        Is("Mléko|+Chléb|Vejce|+Máslo|Kvásek|*", Stored, "Off again");
        ws.Session.SetDoneLast(note, true);

        // Unticking brings an item back to its place; a new one is unfinished and stands above.
        list.Focus(); list.Select(5); Press(list, Keys.Space);
        Is("Mléko|Chléb|Vejce|Kvásek|*|-|+Máslo", "Mléko|Chléb|Vejce|+Máslo|Kvásek", "Untick");
        ws.RunHistory(undo: true); Is(Below, Stored, "Undo");
        list.Focus(); list.Select(3); Press(list, Keys.Enter); Letters(list.Box, "Ryze"); Press(list.Box, Keys.Escape);
        Is("Mléko|Vejce|Kvásek|Ryze|*|-|+Chléb|+Máslo", Stored + "|Ryze", "New item");
        Check(list.Row == 3, "Row after writing " + list.Row);

        // The keyboard passes the divider, order changes only inside a group.
        list.Select(4); Press(list, Keys.Down); Check(list.Row == 6, "Down over the divider " + list.Row);
        Press(list, Keys.Up); Check(list.Row == 4, "Up over the divider " + list.Row);
        list.Shift(1, 0); Is("Vejce|Mléko|Kvásek|Ryze|*|-|+Chléb|+Máslo", "Vejce|Mléko|+Chléb|+Máslo|Kvásek|Ryze", "Order above");
        Check(list.Row == 0, "The moved row " + list.Row);
        list.Shift(7, 6); Is("Vejce|Mléko|Kvásek|Ryze|*|-|+Máslo|+Chléb", "Vejce|Mléko|+Máslo|+Chléb|Kvásek|Ryze", "Order below");
        string stored = Rows(note);
        list.Shift(3, 4); list.Shift(3, 6); list.Shift(6, 3); Check(Rows(note) == stored, "Order between the groups: " + Rows(note));
        // Dragging far below ends at the last unfinished item.
        var rows = typeof(ChecklistView).GetMethod("RowBounds", BindingFlags.Instance | BindingFlags.NonPublic)!;
        int Middle(int row) { var bounds = (Rectangle)rows.Invoke(list, [row])!; return bounds.Y + bounds.Height / 2; }
        SendMessage(list.Handle, 0x201, 1, MakeLParam(8, Middle(0))); SendMessage(list.Handle, 0x200, 1, MakeLParam(8, Middle(7) + 10)); SendMessage(list.Handle, 0x202, 0, MakeLParam(8, Middle(7) + 10)); UiEvents();
        Check(list.Shown.StartsWith("Mléko|Kvásek|Ryze|Vejce|*", StringComparison.Ordinal), "Drag: " + list.Shown);

        // Splitting a finished item: its rest is unfinished, one undo joins it.
        string split = Rows(note);
        list.Edit(6, 2); Press(list.Box, Keys.Enter);
        Check(list.Shown == "Mléko|slo|Kvásek|Ryze|Vejce|*|-|+Má|+Chléb" && list.Editing && list.Row == 1 && list.Box.Text == "slo", "Split of a finished item: " + list.Shown);
        ws.RunHistory(undo: true); UiEvents();
        Check(Rows(note) == split, "Undo of the split: " + Rows(note));
        // Joining works inside a group only.
        list.Edit(6, 0); Press(list.Box, Keys.Back);
        Check(Rows(note) == split, "Joined over the divider: " + Rows(note));
        list.Edit(1, 0); Press(list.Box, Keys.Back); Press(list.Box, Keys.Escape);
        Check(list.Shown.StartsWith("MlékoKvásek|Ryze|Vejce|*", StringComparison.Ordinal), "Join: " + list.Shown);
        // The search selects the right row.
        ws.SearchBox.Text = "chleb"; ws.Reveal(ws.Document.Search("chleb").First(hit => hit.Note is not null)); UiEvents();
        Check(list.Shown.Split('|')[list.Row] == "+Chléb" && list.AccessibleName!.Contains("Chléb, hotovo", StringComparison.Ordinal), "Search " + list.AccessibleName);
    }

    private static void DoneLastDelay()
    {
        using var f = new NotesFixture(ShoppingDocument());
        MemoirWorkspace ws = f.Workspace!;
        MemoirNote note = ws.Blocks[0].Note;
        ChecklistView list = ws.Blocks[0].List!;
        ws.Session.SetDoneLast(note, true);
        // Two quick clicks on neighbours hit what they aimed at; both move together.
        ClickBox(list, 0); Check(list.Shown.StartsWith("+Mléko|Vejce|Kvásek|*|-", StringComparison.Ordinal) && list.Settling, "Moved at once: " + list.Shown);
        ClickBox(list, 1); Check(list.Shown.StartsWith("+Mléko|+Vejce|Kvásek|*|-", StringComparison.Ordinal), "Second click: " + list.Shown);
        ClickBox(list, 1); ClickBox(list, 1);
        list.Settle();
        Check(list.Shown == "Kvásek|*|-|+Mléko|+Chléb|+Vejce|+Máslo" && !list.Settling && list.Row == 0, $"Settled: {list.Shown}, row {list.Row}");
        // Back below: the same wait. The last one ticked offers starting over only after the move.
        ClickBox(list, 3); Check(list.Shown == "Kvásek|*|-|Mléko|+Chléb|+Vejce|+Máslo", "Unticked at once: " + list.Shown);
        list.Settle(); Check(list.Shown == "Mléko|Kvásek|*|-|+Chléb|+Vejce|+Máslo", "Untick settled: " + list.Shown);
        ClickBox(list, 0); ClickBox(list, 1); Check(!list.Shown.Contains('>'), "Starting over appeared under the pointer");
        // The real timer, measured from the last click.
        var watch = System.Diagnostics.Stopwatch.StartNew();
        Pump(() => !list.Settling);
        Check(watch.ElapsedMilliseconds >= ChecklistView.MoveDelay - 100 && list.Shown == ">|*|-|+Mléko|+Chléb|+Vejce|+Máslo|+Kvásek", $"Timer {watch.ElapsedMilliseconds} ms: {list.Shown}");
        // Undo while an item waits.
        list.StartOver(); ClickBox(list, 0); ws.RunHistory(undo: true); UiEvents();
        Check(list.Shown == "Mléko|Chléb|Vejce|Máslo|Kvásek|*", "Undo of a waiting tick: " + list.Shown);
        list.Settle();

        // The keyboard: at once, and it stays on the next unfinished row.
        list.Focus(); list.Select(1); Press(list, Keys.Space);
        Check(list.Shown == "Mléko|Vejce|Máslo|Kvásek|*|-|+Chléb" && list.Row == 1 && !list.Settling, $"Space: {list.Shown}, row {list.Row}");
        list.Select(3); Press(list, Keys.Space);
        Check(list.Row == 2 && list.Shown.StartsWith("Mléko|Vejce|Máslo|*", StringComparison.Ordinal), $"Space on the last one: {list.Shown}, row {list.Row}");
        list.Edit(0); HomeKey(list.Box, Keys.Control | Keys.Space);
        Check(list.Shown.StartsWith("Vejce|Máslo|*", StringComparison.Ordinal) && list.Editing && list.Box.Text == "Vejce", "Ctrl+Space while writing: " + list.Shown + " " + list.Box.Text);
        Press(list.Box, Keys.Escape); list.Select(0); Press(list, Keys.Space); Press(list, Keys.Space);
        Check(list.Shown.StartsWith(">|*|-", StringComparison.Ordinal) && list.Row == 1, $"All ticked: {list.Shown}, row {list.Row}");
    }

    private static void ChecklistStartOver()
    {
        foreach (bool below in new[] { false, true })
        {
            using var f = new NotesFixture(ShoppingDocument());
            MemoirWorkspace ws = f.Workspace!;
            MemoirNote note = ws.Blocks[0].Note;
            ChecklistView list = ws.Blocks[0].List!;
            ws.Session.SetDoneLast(note, below);
            const string clean = "Mléko|Chléb|Vejce|Máslo|Kvásek", all = "+Mléko|+Chléb|+Vejce|+Máslo|+Kvásek";
            // From the menu, with some finished.
            void Command(string name) { ws.Blocks[0].FocusContent(); ws.Blocks[0].MenuButton.PerformClick(); UiEvents(); ToolStripItem item = ws.NoteMenu.Items[name]!; Check(item is { Available: true, Enabled: true }, name); ws.NoteMenu.Close(); item.PerformClick(); UiEvents(); }
            Command("MemoirStartOver");
            Check(Rows(note) == clean, "Menu: " + Rows(note));
            Check(ws.RunHistory(undo: true) && Rows(note) == Stored && ws.RunHistory(undo: false) && Rows(note) == clean, "One step: " + Rows(note));
            ws.Blocks[0].MenuButton.PerformClick(); UiEvents();
            Check(!ws.NoteMenu.Items["MemoirStartOver"]!.Enabled, "Offered with nothing finished"); ws.NoteMenu.Close();
            // The row in the list, when all is finished.
            foreach (MemoirItem item in note.Items!.ToArray()) list.Toggle(list.RowOf(item.Id));
            Check(Rows(note) == all && list.Shown == (below ? ">|*|-|" + all : all + "|>|*"), "All finished: " + list.Shown);
            int row = below ? 0 : 5;
            ClickBox(list, row);
            Check(Rows(note) == clean && list.Shown == clean + "|*", "Row: " + list.Shown);
            Check(ws.RunHistory(undo: true) && Rows(note) == all, "Undo of the row");
            list.Focus(); list.Select(row); Press(list, Keys.Enter);
            Check(Rows(note) == clean, "Row by keyboard");
            ws.RunHistory(undo: true);

            // Home: the same two commands and one undo there.
            NoteBlock card = OnHome(f, note);
            Check(card.List!.Shown == (below ? ">|*|-|" + all : all + "|>|*"), "Home shows " + card.List.Shown);
            card.MenuButton.PerformClick(); UiEvents();
            ToolStripItem home = f.Board.Menu.Items["HomeNotesStartOver"]!; Check(home is { Available: true, Enabled: true }, "Home command"); f.Board.Menu.Close(); home.PerformClick(); UiEvents();
            Check(Rows(note) == clean, "Start over on Home");
            HomeKey(card.List, UndoKey); Check(Rows(note) == all, "Undo on Home: " + Rows(note));
            HomeKey(card.List, RedoKey); Check(Rows(note) == clean, "Redo on Home");
            Check(f.Module.Session!.Flush(), "Save");
        }
    }

    private static void DoneLastCounts()
    {
        MemoirDocument document = ShoppingDocument();
        MemoirNote note = document.Notebooks[0].Pages[0].Notes[0];
        note.Items!.Clear(); note.Text = "";
        using var f = new NotesFixture(document);
        MemoirWorkspace ws = f.Workspace!;
        note = ws.Blocks[0].Note;
        ChecklistView list = ws.Blocks[0].List!;
        ws.Session.SetDoneLast(note, true);
        Check(list.Shown == "*", "Empty list: " + list.Shown);
        list.Focus(); list.Select(0); Press(list, Keys.Space); Letters(list.Box, "A"); Press(list.Box, Keys.Escape);
        Check(list.Shown == "A|*", "First item: " + list.Shown);
        list.Remove(0); Check(list.Shown == "*" && list.Row == 0, "Last item removed: " + list.Shown);
        using (ws.Session.TryFreeze()) Check(list.Shown == "", "Read-only empty list: " + list.Shown);
        for (int i = 0; i < MemoirDocument.MaxItems; i++) note.Items!.Add(new() { Text = "Položka " + i, Done = i % 2 == 0 });
        list.Relayout();
        string[] shown = list.Shown.Split('|');
        Check(shown.Length == 502 && shown[0] == "Položka 1" && shown[250] == "*" && shown[251] == "-" && shown[252] == "+Položka 0" && shown[^1] == "+Položka 498", "500 items");
        var watch = System.Diagnostics.Stopwatch.StartNew();
        list.Focus(); list.Select(0); Press(list, Keys.Space);
        Check(note.Items![1].Done && list.Row == 0 && list.Shown.StartsWith("Položka 3|", StringComparison.Ordinal) && watch.ElapsedMilliseconds < 1000, $"Tick among 500 items, {watch.ElapsedMilliseconds} ms");
        list.Select(int.MaxValue); Press(list, Keys.Delete);
        Check(note.Items.Count == 499 && list.Shown.EndsWith("+Položka 496", StringComparison.Ordinal), "Last of 500 removed");
        using (ws.Session.TryFreeze())
        {
            string rows = Rows(note);
            list.Toggle(0); list.StartOver(); list.Shift(0, 1); list.Remove(0); ws.Session.SetDoneLast(note, false);
            Check(Rows(note) == rows && !list.Shown.Contains('*') && list.Shown.Contains("|-|", StringComparison.Ordinal), "Frozen list changed");
        }
    }

    private static void DoneLastView()
    {
        using var f = new NotesFixture(ShoppingDocument());
        MemoirWorkspace ws = f.Workspace!;
        string layout = Path.Combine(f.Temp.Root, MemoirLayoutStore.FileName);
        MemoirNote note = ws.Blocks[0].Note;
        byte[] notes = File.ReadAllBytes(f.File);
        // Switched on Home, seen in Memoir and the other way round.
        NoteBlock card = OnHome(f, note);
        ToolStripItem Command() { card.MenuButton.PerformClick(); UiEvents(); ToolStripItem item = f.Board.Menu.Items["HomeNotesDoneLast"]!; f.Board.Menu.Close(); return item; }
        Command().PerformClick(); UiEvents();
        Check(card.List!.Shown == Below && ws.Blocks[0].List!.Shown == Below, "Switched on Home");
        Check(((ToolStripMenuItem)Command()).ShortcutKeyDisplayString == "✓", "No tick in the menu");
        Check(File.ReadAllBytes(f.File).SequenceEqual(notes) && File.ReadAllText(layout).Contains(note.Id.ToString(), StringComparison.Ordinal), "Written to the notes, or not to the layout");
        InMemoir(f, note); ws.Session.SetDoneLast(note, false);
        Check(f.Board.Blocks[0].List!.Shown.EndsWith("*", StringComparison.Ordinal), "Switched in Memoir"); ws.Session.SetDoneLast(note, true);

        // A copy takes it over, also on the same page; a moved note keeps it, an undone delete too.
        MemoirPage second = PageNamed(ws, "Druhá");
        ws.SendNote(ws.Blocks[0], ws.CurrentPage!, copy: true); UiEvents();
        Check(ws.Blocks.Count == 2 && ws.CurrentPage!.Notes.Count == 2 && ws.Blocks[1].List!.Shown == Below, "Copy on the page: " + ws.Blocks.Count);
        ws.SendNote(ws.Blocks[0], second, copy: false); ws.OpenPage(second); UiEvents();
        Check(ws.Blocks.Single().Note == note && ws.Blocks[0].List!.Shown == Below, "Move");
        ws.DeleteNote(ws.Blocks[0]); ws.SetNavigation(false); ws.Flush();
        f.ShowHome(); f.ShowWorkspace(); // writes the layout without the deleted note
        Check(!File.ReadAllText(layout).Contains(note.Id.ToString(), StringComparison.Ordinal), "A deleted note stays in the layout file");
        ws.RunHistory(undo: true); UiEvents();
        Check(ws.Blocks.Single().List!.Shown == Below, "Undone delete");
        f.Restart(); ws = f.Workspace!;
        Check(ws.CurrentPage!.Title == "Druhá" && ws.Blocks.Single().List!.Shown == Below && !f.Board.Blocks.Single().List!.Shown.EndsWith('*'), "Restart");

        // Closing the tab keeps the shared state, a restore writes nothing.
        Check(f.Module.PrepareCloseAsync().Result is null, "Close"); f.Module.CloseAsync().GetAwaiter().GetResult();
        f.ShowWorkspace(); ws = f.Workspace!;
        Check(ws.Blocks.Single().List!.Shown == Below && !f.Module.Workspace!.Controls.Find("MemoirNavigation", true)[0].Visible, "Reopened tab");
        byte[] saved = File.ReadAllBytes(layout);
        using (ws.Session.TryFreeze()) { ws.Session.SetDoneLast(ws.Blocks[0].Note, false); ws.SetNavigation(true); f.ShowHome(); f.ShowWorkspace(); Check(File.ReadAllBytes(layout).SequenceEqual(saved), "Layout written during a restore"); }
        // The file of 0.2.1 has no such field; a damaged one shows everything as before and keeps the notes.
        foreach (string text in new[] { "{\"schema\":1,\"layout\":{\"navigation\":true,\"grid\":true}}", "{\"schema\":1,\"layout\":{\"doneLast\":\"x\"}}" })
        {
            f.Module.StopNotes(); f.Close(); notes = File.ReadAllBytes(f.File);
            File.WriteAllText(layout, text); f.Open(); ws = f.Workspace!;
            Check(ws.Session.LoadError is null && ws.Document.PinnedNotes().Single().Note.Items!.Count == 5 && !f.Board.Blocks.Single().List!.Shown.Contains("|-|", StringComparison.Ordinal) && File.ReadAllBytes(f.File).SequenceEqual(notes), "Layout " + text);
        }
    }

    // ---- Screenshots -----------------------------------------------------------------------------------------------

    private static MemoirDocument ListShotDocument()
    {
        MemoirDocument document = EditorShotDocument();
        document.Notebooks[0].Pages.Single(p => p.Title == "Zahrada").Notes.Clear();
        var board = new MemoirPage { Title = "Nákupy", Modified = DateTimeOffset.Now };
        for (int i = 0; i < 3; i++)
            board.Notes.Add(new() { Kind = NoteKind.Checklist, Title = "Nákup", X = 24 + 336 * i, Y = 48, Width = 320, Height = 330, Pinned = true, Items =
                [.. new[] { "Mléko", "Chléb", "Vejce", "Máslo", "Kvásek" }.Select((text, n) => new MemoirItem { Text = text, Done = i == 2 || n is 1 or 3 })] });
        document.Notebooks[1].Pages.Add(board);
        foreach (MemoirNote note in document.Notebooks[0].Pages.SelectMany(p => p.Notes)) note.Pinned = false;
        MemoirDocument.DeriveTexts(document);
        return document;
    }

    private static void Memoir030Shots(string directory)
    {
        Directory.CreateDirectory(directory);
        MethodInfo hot = typeof(MemoirTree).GetMethod("SetHot", BindingFlags.Instance | BindingFlags.NonPublic)!;
        void Save(Form form, string name) { UiEvents(); using Bitmap bitmap = Capture(form); bitmap.Save(Path.Combine(directory, name + ".png"), ImageFormat.Png); }
        foreach (bool dark in new[] { false, true })
        foreach (float scale in new[] { 1f, 1.5f })
        foreach (Size logical in new[] { new Size(1296, 860), new Size(840, 600) })
        {
            using ScaledSystem? scaled = scale > 1 ? new ScaledSystem(scale) : null;
            Size size = new((int)(logical.Width * scale), (int)(logical.Height * scale));
            string suffix = $"{(int)(scale * 100)}-{(logical.Width > 1000 ? "bezne" : "minimalni")}-{(dark ? "tma" : "svetlo")}";
            using (var empty = new MemoirFixture(dark, size)) { empty.Find<Control>("MemoirEmptyAction").Select(); Save(empty.Window, "a-prazdny-" + suffix); }
            using var f = new MemoirFixture();
            Seed(f, ListShotDocument(), dark, size);
            MemoirWorkspace ws = f.Workspace;
            ws.OpenPage(PageNamed(ws, "Zazimování"));
            if (scale > 1) ScaleNative(ws, scale);
            foreach (MemoirNotebook other in ws.Document.Notebooks.Skip(1)) ws.Tree.Find(other)!.Collapse();
            UiEvents();
            hot.Invoke(ws.Tree, [ws.Tree.Find(PageNamed(ws, "Chalupa")), true]);
            Save(f.Window, "a-panel-" + suffix);
            hot.Invoke(ws.Tree, [null, false]);
            ws.OpenPage(PageNamed(ws, "Nákupy"));
            ws.Session.SetDoneLast(ws.Blocks[1].Note, true); ws.Session.SetDoneLast(ws.Blocks[2].Note, true);
            ws.Canvas.Focus();
            Save(f.Window, "a-checklist-" + suffix);
            ws.Blocks[1].List!.Focus(); ws.Blocks[1].List!.Select(5);
            Save(f.Window, "a-checklist-vyber-" + suffix);
            ws.Blocks[1].MenuButton.PerformClick(); UiEvents();
            using (var bitmap = new Bitmap(ws.NoteMenu.Width, ws.NoteMenu.Height)) { ws.NoteMenu.DrawToBitmap(bitmap, new(Point.Empty, ws.NoteMenu.Size)); bitmap.Save(Path.Combine(directory, "a-menu-" + suffix + ".png"), ImageFormat.Png); }
            ws.NoteMenu.Close();
        }
        foreach (bool dark in new[] { false, true })
        {
            using var shell = new HomeShell(new HomeAppearance(Notes: true), dark, new Size(1280, 860), ListShotDocument());
            NoteBlock[] cards = [.. shell.Home.Board!.Blocks];
            foreach (NoteBlock card in cards.Skip(1)) shell.Memoir.Session!.SetDoneLast(card.Note, true);
            Settle(shell.Home); shell.Home.ScrollControlIntoView(shell.Home.Board!); Settle(shell.Home);
            Save(shell.Form, "a-domu-" + (dark ? "tma" : "svetlo"));
        }
    }
}
