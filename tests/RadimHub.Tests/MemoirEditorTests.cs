using System.Drawing.Imaging;
using System.Text;
using System.Text.Json;
using RadimHub.Backup;
using RadimHub.Modules.Memoir.Data;
using RadimHub.Modules.Memoir.UI;
using RadimHub.Restore;

/// <summary>
/// MEM-EW (Memoir 0.2.0): schema 2 and payload 2, the tree of notebooks, topics and subpages, page modes and the editor.
/// Synthetic data in temporary directories only.
/// </summary>
internal static partial class RadimNexusTests
{
    internal static void RegisterMemoirEditor(Action<string, Action> run, string? screenshots)
    {
        run("MEM-EW-A data: schema 1 opens unchanged, the first change saves schema 2 with every note, place and pin", MemoirSchemaUpgrade);
        run("MEM-EW-A data: schema 2 round trip; invalid parents, checklists and schema 2 fields in schema 1 are refused", MemoirSchemaRules);
        run("MEM-EW-A data: payload 1 and 2 validate and restore by replace and merge, unknown payloads are refused", MemoirPayloads);
        run("MEM-EW-B: subpages – create, order, collapse, demote, promote, move and delete a topic, survive a restart", MemoirSubpages);
        run("MEM-EW-B: page and board – switching keeps board places, editors, native undo and the caret", MemoirModes);
        run("MEM-EW-B: reading order, insert below, move and copy to another page with ID and pin", MemoirNoteOrder);
        run("MEM-EW-B: grid, focus mode, shortcuts and the layout file apart from the notes", MemoirLayoutState);
        run("MEM-EW-B: read-only data and a restore freeze refuse every new command", MemoirReadOnlyCommands);
        if (screenshots is not null) run("MEM-EW-B: capture the real application", () => MemoirEditorShots(screenshots));
    }

    // ---- A: data ---------------------------------------------------------------------------------------------------

    private static readonly Guid OldNotebook = new("11111111-1111-1111-1111-111111111111"), OldPage = new("22222222-2222-2222-2222-222222222222"),
        OldPinned = new("33333333-3333-3333-3333-333333333333"), OldText = new("44444444-4444-4444-4444-444444444444");

    /// <summary>A literal file as Memoir 0.1.1 wrote it, with a pinned sticky note.</summary>
    private const string Schema1File = """
        {
          "schema": 1,
          "notebooks": [
            {
              "id": "11111111-1111-1111-1111-111111111111",
              "name": "Domácnost",
              "pages": [
                {
                  "id": "22222222-2222-2222-2222-222222222222",
                  "title": "Týdenní plán",
                  "modified": "2026-12-20T10:00:00+01:00",
                  "notes": [
                    { "id": "33333333-3333-3333-3333-333333333333", "kind": "sticky", "title": "Lednice", "rtf": "", "text": "Mléko, máslo",
                      "color": "yellow", "x": 430, "y": 24, "width": 240, "height": 200, "pinned": true },
                    { "id": "44444444-4444-4444-4444-444444444444", "kind": "text", "rtf": "", "text": "Zavolat instalatérovi",
                      "x": 24, "y": 300, "width": 380, "height": 160 }
                  ]
                }
              ]
            }
          ]
        }
        """;

    private static void CheckOldNotes(MemoirDocument document, string state)
    {
        MemoirPage page = document.Notebooks.Single().Pages.Single(p => p.Id == OldPage);
        MemoirNote pinned = page.Notes[0], text = page.Notes[1];
        Check(document.Notebooks[0].Id == OldNotebook && page is { Title: "Týdenní plán", Mode: PageMode.Board, ParentId: null } &&
            pinned is { Kind: NoteKind.Sticky, Pinned: true, Title: "Lednice", Color: "yellow", X: 430, Y: 24, Width: 240, Height: 200, Items: null } &&
            pinned.Id == OldPinned && text.Id == OldText && text is { Pinned: false, X: 24, Y: 300, Width: 380, Height: 160 } &&
            pinned.Text == "Mléko, máslo", "Schema 1 content differs: " + state);
    }

    private static void MemoirSchemaUpgrade()
    {
        using var context = new UiContext();
        using var temp = new TestDirectory();
        string file = Path.Combine(temp.Root, MemoirStore.FileName);
        File.WriteAllText(file, Schema1File);
        byte[] before = File.ReadAllBytes(file);

        // Opening, showing and closing the module writes nothing.
        using (var window = new Form { Size = new(1100, 700) })
        {
            var workspace = new MemoirWorkspace(temp.Root) { Dock = DockStyle.Fill };
            window.Controls.Add(workspace); window.Show(); UiEvents();
            workspace.ApplyTheme(false); workspace.ApplyTheme(true); UiEvents();
            CheckOldNotes(workspace.Document, "opened");
            Check(!workspace.Dirty, "Opening schema 1 marked it changed");
            workspace.Stop(); window.Close();
        }
        Check(File.ReadAllBytes(file).SequenceEqual(before), "Opening rewrote the schema 1 file");

        var store = new MemoirStore(temp.Root);
        MemoirLoad load = store.Load();
        Check(load.CanSave, "Schema 1 is not writable: " + load.Error);
        load.Document.Notebooks[0].Pages.Add(new MemoirPage { Title = "Podstránka", ParentId = OldPage, Mode = PageMode.Page });

        // A failed first write keeps the valid schema 1 file.
        store.FailNextWrite = () => new IOException("Disk je plný.");
        Check(!store.Save(load.Document, out _) && File.ReadAllBytes(file).SequenceEqual(before), "Failed upgrade changed the file");
        Check(store.Save(load.Document, out string? error), "Upgrade save: " + error);
        Check(JsonDocument.Parse(File.ReadAllBytes(file)).RootElement.GetProperty("schema").GetInt32() == 2, "The first change did not write schema 2");
        MemoirDocument again = new MemoirStore(temp.Root).Load().Document;
        CheckOldNotes(again, "after the upgrade");
        Check(again.Notebooks[0].Pages[1] is { Mode: PageMode.Page } sub && sub.ParentId == OldPage, "Subpage lost");
    }

    private static MemoirDocument EditorDocument()
    {
        MemoirDocument document = SampleDocument(2, 3, 2);
        List<MemoirPage> pages = document.Notebooks[0].Pages;
        pages[1].ParentId = pages[2].ParentId = pages[0].Id;
        pages[1].Mode = PageMode.Page;
        pages[1].Notes.Add(new MemoirNote
        {
            Kind = NoteKind.Checklist, Title = "Úkoly", X = 24, Y = 300, Width = 360, Height = 220, Pinned = true,
            Items = [new() { Text = "Objednat dřevo", Done = true }, new() { Text = "Vyčistit okapy" }]
        });
        MemoirDocument.DeriveTexts(document);
        return document;
    }

    private static bool Refused(MemoirDocument document)
    {
        try { MemoirDocument.Validate(document); return false; }
        catch (InvalidDataException) { return true; }
    }

    private static void MemoirSchemaRules()
    {
        MemoirDocument document = EditorDocument();
        byte[] json = document.ToJson();
        MemoirDocument loaded = MemoirDocument.FromJson(json);
        Check(loaded.ToJson().SequenceEqual(json), "Schema 2 round trip");
        MemoirNote list = loaded.Notebooks[0].Pages[1].Notes[^1];
        Check(list.Items!.Count == 2 && list.Items[0].Done && !list.Items[1].Done && list.Text == "Objednat dřevo\nVyčistit okapy", "Checklist lost");
        Check(loaded.Search("vycistit OKAPY").Single().Note == list, "Search does not reach checklist items");
        Check(loaded.Notebooks[0].Topics().Count() == 1 && loaded.Notebooks[0].Subpages(loaded.Notebooks[0].Pages[0]).Count() == 2, "Hierarchy lost");

        void Bad(string name, Action<MemoirDocument> change)
        {
            MemoirDocument copy = MemoirDocument.FromJson(json);
            change(copy);
            Check(Refused(copy), "Accepted: " + name);
        }
        Bad("missing parent", d => d.Notebooks[0].Pages[1].ParentId = Guid.NewGuid());
        Bad("own parent", d => d.Notebooks[0].Pages[0].ParentId = d.Notebooks[0].Pages[0].Id);
        Bad("parent in another notebook", d => d.Notebooks[1].Pages[0].ParentId = d.Notebooks[0].Pages[0].Id);
        Bad("third level", d => d.Notebooks[0].Pages[2].ParentId = d.Notebooks[0].Pages[1].Id);
        Bad("unknown mode", d => d.Notebooks[0].Pages[0].Mode = (PageMode)7);
        Bad("checklist without items", d => d.Notebooks[0].Pages[1].Notes[^1].Items = null);
        Bad("items on a text note", d => d.Notebooks[0].Pages[0].Notes[0].Items = []);
        Bad("duplicate item ID", d => d.Notebooks[0].Pages[1].Notes[^1].Items![1].Id = d.Notebooks[0].Pages[1].Notes[^1].Items![0].Id);
        Bad("item ID of a note", d => d.Notebooks[0].Pages[1].Notes[^1].Items![1].Id = d.Notebooks[0].Pages[0].Notes[0].Id);
        Bad("too long item", d => d.Notebooks[0].Pages[1].Notes[^1].Items![0].Text = new string('x', MemoirDocument.MaxItemText + 1));
        Bad("too many items", d => d.Notebooks[0].Pages[1].Notes[^1].Items = [.. Enumerable.Range(0, MemoirDocument.MaxItems + 1).Select(_ => new MemoirItem())]);

        // Schema 1 never contained the new fields; a file claiming both is not trusted.
        string mixed = Encoding.UTF8.GetString(json).Replace("\"schema\": 2", "\"schema\": 1", StringComparison.Ordinal);
        Check(Fails(() => MemoirDocument.FromJson(Encoding.UTF8.GetBytes(mixed))) is InvalidDataException, "Schema 1 with schema 2 fields accepted");
        Check(Fails(() => MemoirDocument.FromJson("{\"schema\":0,\"notebooks\":[]}"u8)) is InvalidDataException, "Schema 0 accepted");
    }

    private static MemoirDocument Restored(string directory, BackupComponent component, RestoreMode mode, params RestoreResolution[] resolutions)
    {
        TargetPreview preview = MemoirTransfer.Restore(directory).Plan(component, mode, resolutions, new PathRemapper([]));
        Check(preview.Conflicts.Count == 0, "Unexpected conflict");
        return MemoirDocument.FromJson(preview.Candidate);
    }

    private static void MemoirPayloads()
    {
        using var temp = new TestDirectory();
        string schema1 = Schema1File.Replace("\"schema\"", "\"schemaVersion\"", StringComparison.Ordinal);
        JsonElement Json(string text) => JsonDocument.Parse(text).RootElement.Clone();
        BackupComponent Component(int version, JsonElement payload) => new(BackupComponentIds.Memoir, version, payload, BackupComponentStatus.Supported);
        // Payload 1 always wrote every nullable field.
        schema1 = schema1.Replace("\"kind\": \"text\",", "\"kind\": \"text\", \"title\": null, \"color\": null,", StringComparison.Ordinal);
        JsonElement one = Json(schema1);
        BackupAdapter adapter = MemoirTransfer.Backup(temp.Root);
        Check(adapter is { PayloadVersion: 2, MinimumPayloadVersion: 1 }, "Payload versions");
        adapter.Validate(1, one);
        CheckOldNotes(MemoirTransfer.Decode(1, one), "payload 1");
        CheckOldNotes(Restored(temp.Root, Component(1, one), RestoreMode.Replace), "payload 1 replace");

        // Payload 2 of the current file: the same document back.
        MemoirDocument document = EditorDocument();
        var store = new MemoirStore(temp.Root); store.Load();
        Check(store.Save(document, out string? error), "Seed: " + error);
        JsonElement two = JsonSerializer.SerializeToElement(MemoirTransfer.ToPortable(MemoirTransfer.Read(temp.Root)),
            new JsonSerializerOptions { PropertyNamingPolicy = JsonNamingPolicy.CamelCase });
        adapter.Validate(2, two);
        Check(Restored(temp.Root, Component(2, two), RestoreMode.Replace).ToJson().SequenceEqual(document.ToJson()), "Payload 2 replace differs");
        Check(Restored(temp.Root, Component(2, two), RestoreMode.Merge).ToJson().SequenceEqual(document.ToJson()), "Merge of the same data changed it");

        // Merge adds the old notebook after the local ones and keeps the local subpages and checklist.
        MemoirDocument merged = Restored(temp.Root, Component(1, one), RestoreMode.Merge);
        Check(merged.Notebooks.Count == 3 && merged.Notebooks[2].Id == OldNotebook && merged.Notebooks[0].Pages[1].ParentId == document.Notebooks[0].Pages[0].Id &&
            merged.Notebooks[0].Pages[1].Notes[^1].Items!.Count == 2, "Merge of payload 1");

        // A changed subpage placement is a conflict the user decides.
        document.Notebooks[0].Pages[2].ParentId = null;
        Check(store.Save(document, out _), "Changed");
        TargetPreview conflict = MemoirTransfer.Restore(temp.Root).Plan(Component(2, two), RestoreMode.Merge, [], new PathRemapper([]));
        Check(conflict.Conflicts.Count == 1, "Changed hierarchy is not a conflict");
        MemoirDocument incoming = Restored(temp.Root, Component(2, two), RestoreMode.Merge, new RestoreResolution(conflict.Conflicts[0].Key, RestoreChoice.UseIncoming));
        Check(incoming.Notebooks[0].Pages[2].ParentId == incoming.Notebooks[0].Pages[0].Id, "Incoming hierarchy not used");

        // The strict contracts: new fields in payload 1, an unknown kind, parent or version.
        string text = two.GetRawText();
        foreach (var (name, version, payload) in new (string, int, string)[]
        {
            ("payload 2 as 1", 1, text), ("payload 1 as 2", 2, schema1), ("payload 3", 3, text),
            ("mode in payload 1", 1, schema1.Replace("\"title\": \"Týdenní plán\",", "\"title\": \"Týdenní plán\", \"mode\": \"page\",", StringComparison.Ordinal)),
            ("checklist in payload 1", 1, schema1.Replace("\"sticky\"", "\"checklist\"", StringComparison.Ordinal)),
            ("unknown mode", 2, text.Replace("\"mode\":\"page\"", "\"mode\":\"wall\"", StringComparison.Ordinal)),
            ("unknown field", 2, text.Replace("\"mode\":\"page\"", "\"zoom\":\"page\"", StringComparison.Ordinal)),
            ("foreign parent", 2, text.Replace("\"parentId\":\"" + document.Notebooks[0].Pages[0].Id, "\"parentId\":\"" + Guid.NewGuid(), StringComparison.Ordinal))
        })
            Check(Fails(() => MemoirTransfer.Decode(version, Json(payload))) is InvalidDataException or JsonException, "Accepted: " + name);
    }

    // ---- B: tree, modes and order ----------------------------------------------------------------------------------

    private static string Outline(MemoirNotebook notebook) =>
        string.Join(" ", MemoirWorkspace.InOrder(notebook).Select(page => (page.ParentId is null ? "" : "-") + page.Title));

    private static MemoirPage PageNamed(MemoirWorkspace ws, string title) => ws.Document.Notebooks.SelectMany(n => n.Pages).Single(p => p.Title == title);

    /// <summary>Opens the page's menu as the tree does and runs one command.</summary>
    private static void PageCommand(MemoirFixture f, MemoirPage page, string item, string? target = null)
    {
        TreeNode node = f.Workspace.Tree.Find(page)!;
        node.EnsureVisible(); UiEvents();
        Rectangle row = node.Bounds;
        SendMessage(f.Workspace.Tree.Handle, 0x204, 2, MakeLParam(row.X + 4, row.Y + row.Height / 2));
        SendMessage(f.Workspace.Tree.Handle, 0x205, 0, MakeLParam(row.X + 4, row.Y + row.Height / 2)); UiEvents();
        var menu = (ToolStripMenuItem)f.Workspace.PageMenu.Items[item]!;
        Check(menu.Enabled, "Command not available: " + item);
        ToolStripItem run = target is null ? menu : menu.DropDownItems.Cast<ToolStripItem>().Single(entry => entry.Text == target);
        f.Workspace.PageMenu.Close(); run.PerformClick(); UiEvents();
    }

    private static void ClickRow(MemoirTree tree, object tag, int logicalX)
    {
        TreeNode node = tree.Find(tag)!;
        node.EnsureVisible();
        nint at = MakeLParam(logicalX * tree.DeviceDpi / 96, node.Bounds.Y + node.Bounds.Height / 2);
        SendMessage(tree.Handle, 0x201, 1, at); SendMessage(tree.Handle, 0x202, 0, at); UiEvents();
    }

    private static void MemoirSubpages()
    {
        using var f = new MemoirFixture();
        MemoirWorkspace ws = f.Workspace;
        f.Answers.Enqueue("Domácnost"); f.Click("MemoirAddNotebook");
        f.Answers.Enqueue("Práce"); f.Click("MemoirAddNotebook");
        MemoirNotebook home = ws.Document.Notebooks[0], work = ws.Document.Notebooks[1];
        ws.SelectNotebook(home); UiEvents();
        foreach (string title in new[] { "Chalupa", "Zahrada" }) { f.Answers.Enqueue(title); f.Click("MemoirAddPage"); }
        MemoirPage cottage = PageNamed(ws, "Chalupa"), garden = PageNamed(ws, "Zahrada");
        foreach (string title in new[] { "Kontakty", "Zazimování" }) { f.Answers.Enqueue(title); PageCommand(f, cottage, "MemoirNewSubpage"); }
        MemoirPage contacts = PageNamed(ws, "Kontakty"), winter = PageNamed(ws, "Zazimování");
        Check(Outline(home) == "Nová stránka Chalupa -Kontakty -Zazimování Zahrada" && ws.CurrentPage == winter && winter.Mode == PageMode.Page, "Created: " + Outline(home));
        // A subpage of a subpage does not exist: the command on a subpage adds its sibling.
        f.Answers.Enqueue("Vybavení"); PageCommand(f, winter, "MemoirNewSubpage");
        MemoirPage gear = PageNamed(ws, "Vybavení");
        Check(gear.ParentId == cottage.Id, "Third level created");
        Type(ws.AddNote(NoteKind.Text)!.Editor, "Sekera"); ws.TogglePin(ws.Blocks[0]);

        PageCommand(f, winter, "MemoirPageUp");
        Check(Outline(home) == "Nová stránka Chalupa -Zazimování -Kontakty -Vybavení Zahrada", "Subpage order: " + Outline(home));
        ws.Tree.Focus(); ws.Tree.SelectQuietly(garden);
        Check(ws.RunKey(Keys.Alt | Keys.Shift | Keys.Up) && Outline(home).StartsWith("Nová stránka Zahrada Chalupa", StringComparison.Ordinal), "Topic order by keyboard");
        Check(ws.CurrentPage == gear, "Ordering opened another page");

        // Collapsing the topic of the open page keeps the page; a click on a notebook only closes it.
        ClickRow(ws.Tree, cottage, 28);
        Check(!ws.Tree.Find(cottage)!.IsExpanded && ws.CurrentPage == gear, "Collapsing changed the page");
        ClickRow(ws.Tree, work, 60);
        Check(!ws.Tree.Find(work)!.IsExpanded && ws.CurrentPage == gear, "Clicking a notebook changed the page");
        ClickRow(ws.Tree, garden, 80);
        Check(ws.CurrentPage == garden, "Click did not open the page");

        // Demote, refuse a topic with subpages, promote.
        PageCommand(f, garden, "MemoirDemotePage", "Chalupa");
        Check(garden.ParentId == cottage.Id && Outline(home).EndsWith("-Zahrada", StringComparison.Ordinal), "Demote: " + Outline(home));
        ws.SetParent(cottage, home.Pages[0]);
        Check(cottage.ParentId is null, "A topic with subpages went below another topic");
        PageCommand(f, garden, "MemoirPromotePage");
        Check(garden.ParentId is null && Outline(home).EndsWith("-Vybavení Zahrada", StringComparison.Ordinal), "Promote: " + Outline(home));

        // A topic takes its subpages to another notebook; the state survives the restart.
        PageCommand(f, cottage, "MemoirMovePage", "Práce");
        Check(Outline(work) == "Nová stránka Chalupa -Zazimování -Kontakty -Vybavení" && Outline(home) == "Nová stránka Zahrada" && ws.CurrentPage == cottage &&
            ws.CurrentNotebook == work, "Topic move: " + Outline(work));
        ClickRow(ws.Tree, cottage, 28);
        Guid open = cottage.Id;
        f.Restart(); ws = f.Workspace;
        work = ws.Document.Notebooks[1];
        Check(Outline(work) == "Nová stránka Chalupa -Zazimování -Kontakty -Vybavení" && ws.CurrentPage!.Id == open && !ws.Tree.Find(ws.CurrentPage)!.IsExpanded,
            "Structure, open page or collapsed topic after a restart");
        Check(ws.Document.PinnedNotes().Single().Note.Text == "Sekera", "Pin lost with the move");

        // A subpage moved alone becomes a topic. Deleting a topic names its subpages and takes them with it.
        ws.MovePage(PageNamed(ws, "Kontakty"), ws.Document.Notebooks[0]);
        Check(PageNamed(ws, "Kontakty").ParentId is null && ws.CurrentPage!.Title == "Kontakty", "Subpage move");
        f.ConfirmAnswer = false; ws.DeletePage(PageNamed(ws, "Chalupa"));
        Check(f.Confirmations[^1].Contains("včetně 2 podstránek a 1 poznámky", StringComparison.Ordinal) && work.Pages.Count == 4, "Question: " + f.Confirmations[^1]);
        f.ConfirmAnswer = true; ws.DeletePage(PageNamed(ws, "Chalupa")); UiEvents();
        Check(Outline(work) == "Nová stránka" && ws.CurrentPage!.Title == "Kontakty" && !ws.Document.PinnedNotes().Any() && ws.Flush() && !ws.Dirty, "Topic delete");
    }

    private static MemoirNote[] Places(MemoirWorkspace ws) => [.. ws.CurrentPage!.Notes.Select(n => new MemoirNote { Id = n.Id, X = n.X, Y = n.Y, Width = n.Width, Height = n.Height })];
    private static bool SamePlaces(MemoirNote[] a, MemoirNote[] b) => a.Length == b.Length &&
        a.Zip(b).All(pair => (pair.First.Id, pair.First.X, pair.First.Y, pair.First.Width, pair.First.Height) == (pair.Second.Id, pair.Second.X, pair.Second.Y, pair.Second.Width, pair.Second.Height));

    private static void Seed(MemoirFixture f, MemoirDocument document, bool dark = true, Size? size = null)
    {
        f.Close();
        var store = new MemoirStore(f.Temp.Root); store.Load();
        Check(store.Save(document, out string? error), "Seed: " + error);
        f.Open(dark, size);
    }

    private static void MemoirModes()
    {
        using var f = new MemoirFixture();
        MemoirDocument seed = SampleDocument(1, 1, 30);
        Seed(f, seed);
        MemoirWorkspace ws = f.Workspace;
        MemoirNote[] places = Places(ws);
        Rectangle[] bounds = [.. ws.Blocks.Select(block => block.Bounds)];
        Check(ws.Blocks.All(block => block.Look == NoteLook.Board), "A page of 0.1.1 does not open as a board");
        NoteBlock[] blocks = [.. ws.Blocks];
        nint[] editors = [.. blocks.Select(block => block.Editor.Handle)];
        NoteBlock first = blocks[0];
        DateTimeOffset modified = ws.CurrentPage!.Modified;

        f.Click("MemoirModePage");
        Check(ws.CurrentPage.Mode == PageMode.Page && ws.CurrentPage.Modified == modified && blocks.SequenceEqual(ws.Blocks) && SamePlaces(places, Places(ws)), "Switch changed notes");
        for (int i = 1; i < blocks.Length; i++) Check(blocks[i].Top >= blocks[i - 1].Bottom && blocks[i].Left == blocks[0].Left, "Page flow at " + i);
        Check(f.Find<Label>("MemoirHeading").Visible && !f.Find<Control>("MemoirBoardBar").Visible, "Page heading or board bar");

        // Typing in a flowing note grows it and pushes the next one; native undo survives both switches.
        int height = first.Height, next = blocks[1].Top;
        string before = first.Editor.Text;
        first.Editor.Focus(); first.Editor.Select(first.Editor.TextLength, 0);
        foreach (char letter in "\rjedna\rdva\rtri") SendMessage(first.Editor.Handle, letter == '\r' ? 0x100u : 0x102u, letter, 0); // Enter is a key, not a character
        UiEvents();
        Check(first.Height > height + 30 && blocks[1].Top - next == first.Height - height, $"Note did not grow: {height} → {first.Height}, {next} → {blocks[1].Top}, read-only {first.Editor.ReadOnly}, text {first.Editor.Text.Replace('\n', '|')}");
        Check(first.Editor.GetPositionFromCharIndex(0).Y >= -2, "The grown note stays scrolled");
        string typed = first.Editor.Text;
        f.Click("MemoirModeBoard"); f.Click("MemoirModePage"); f.Click("MemoirModeBoard");
        Check(editors.SequenceEqual(ws.Blocks.Select(block => block.Editor.Handle)) && first.Editor.Text == typed && first.Editor.CanUndo, "Switching recreated an editor or lost undo");
        while (first.Editor.CanUndo) first.Editor.Undo();
        Check(first.Editor.Text == before, "Undo after switching: " + first.Editor.Text);
        Check(SamePlaces(places, Places(ws)) && bounds.SequenceEqual(ws.Blocks.Select(block => block.Bounds)), "Board places changed");

        f.Click("MemoirModePage");
        f.Restart(); ws = f.Workspace;
        Check(ws.CurrentPage!.Mode == PageMode.Page && ws.Blocks.All(block => block.Look == NoteLook.Page) && SamePlaces(places, Places(ws)), "Mode or places after a restart");
        // The caret at the end of a long page is scrolled into view.
        NoteBlock last = ws.Blocks[^1];
        last.Editor.Focus(); last.Editor.Select(last.Editor.TextLength, 0); Type(last.Editor, " konec");
        Check(last.Top < ws.Canvas.ClientSize.Height && last.Top > 0, "Caret out of view: " + last.Top);
    }

    private static void MemoirNoteOrder()
    {
        using var f = new MemoirFixture();
        f.Answers.Enqueue("Blok"); f.Click("MemoirAddNotebook");
        MemoirWorkspace ws = f.Workspace;
        MemoirPage page = ws.CurrentPage!;
        foreach (string text in new[] { "A", "B", "C" }) { f.Click("MemoirAppend"); Type(ws.Blocks[^1].Editor, text); }
        string Order() { ws.Flush(); return string.Concat(page.Notes.Select(n => n.Text.Trim())); }
        Check(Order() == "ABC" && page.Mode == PageMode.Page, "Append: " + Order());
        MemoirNote[] placed = [.. page.Notes];
        Check(placed.All(a => placed.All(b => a == b || !new Rectangle(a.X, a.Y, a.Width, a.Height).IntersectsWith(new(b.X, b.Y, b.Width, b.Height)))),
            "Notes of a page cover each other on the board");
        Type(ws.AddNote(NoteKind.Sticky, ws.Blocks[0])!.Editor, "x");
        Check(Order() == "AxBC" && ws.Blocks.Select(b => b.Note).SequenceEqual(page.Notes), "Insert below: " + Order());

        MemoirNote[] before = Places(ws);
        ws.Blocks[3].Editor.Focus();
        Check(ws.RunKey(Keys.Alt | Keys.Shift | Keys.Up) && Order() == "AxCB" && ws.Blocks[2].Editor.Focused, "Keyboard order: " + Order());
        ws.RunKey(Keys.Alt | Keys.Shift | Keys.Down); ws.RunKey(Keys.Alt | Keys.Shift | Keys.Down);
        Check(Order() == "AxBC" && SamePlaces(before, Places(ws)), "Order at the end or board places: " + Order());

        // Dragging the handle: C above A; Escape leaves the order.
        void Drag(NoteBlock block, int canvasY, bool cancel)
        {
            block.Editor.Focus(); UiEvents();
            NoteHandle handle = block.MenuButton;
            Point to = handle.PointToClient(ws.Canvas.PointToScreen(new Point(200, canvasY)));
            SendMessage(handle.Handle, 0x201, 1, MakeLParam(8, 8));
            SendMessage(handle.Handle, 0x200, 1, MakeLParam(to.X, to.Y));
            Check(f.Find<Panel>("MemoirDropLine").Visible, "No drop line");
            if (cancel)
            {
                Message none = default;
                typeof(NoteBlock).GetMethod("ProcessCmdKey", System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic)!.Invoke(block, [none, Keys.Escape]);
            }
            SendMessage(handle.Handle, 0x202, 0, MakeLParam(to.X, to.Y)); UiEvents();
            Check(!f.Find<Panel>("MemoirDropLine").Visible && !ws.NoteMenu.Visible, "Drag left the line or opened the menu");
        }
        Drag(ws.Blocks[3], ws.Blocks[0].Top + 2, cancel: true);
        Check(Order() == "AxBC", "Cancelled drag: " + Order());
        Drag(ws.Blocks[3], ws.Blocks[0].Top + 2, cancel: false);
        Check(Order() == "CAxB", "Drag: " + Order());

        // Move keeps the ID and pin, copy gets a new ID and no pin.
        f.Answers.Enqueue("Druhá"); f.Click("MemoirAddPage");
        MemoirPage second = ws.CurrentPage!;
        ws.OpenPage(page);
        NoteBlock pinned = ws.Blocks[1]; ws.TogglePin(pinned);
        Guid id = pinned.Note.Id;
        ws.SendNote(pinned, second, copy: true);
        Check(second.Notes.Single() is { Pinned: false, Text: "A" } copy && copy.Id != id && Order() == "CAxB", "Copy");
        ws.SendNote(ws.Blocks[1], second, copy: false); UiEvents();
        Check(Order() == "CxB" && second.Notes[1].Id == id && second.Notes[1].Pinned && ws.Document.PinnedNotes().Single().Page == second, "Move");
        Check(!new Rectangle(second.Notes[0].X, second.Notes[0].Y, second.Notes[0].Width, second.Notes[0].Height)
            .IntersectsWith(new(second.Notes[1].X, second.Notes[1].Y, second.Notes[1].Width, second.Notes[1].Height)), "Moved note covers another");
        ws.SendNote(ws.Blocks[0], page, copy: true);
        Check(Order() == "CxBC" && !ws.Dirty, "Copy on the same page: " + Order());
        f.Restart();
        Check(string.Concat(f.Workspace.Document.Notebooks[0].Pages.Single(p => p.Id == page.Id).Notes.Select(n => n.Text.Trim())) == "CxBC", "Order after a restart");
    }

    private static void MemoirLayoutState()
    {
        using var f = new MemoirFixture();
        Seed(f, EditorDocument());
        MemoirWorkspace ws = f.Workspace;
        string notes = ws.Store.FilePath, layout = Path.Combine(f.Temp.Root, MemoirLayoutStore.FileName);
        byte[] before = File.ReadAllBytes(notes);
        Check(!File.Exists(layout), "Opening wrote the layout");
        NoteBlock block = ws.Blocks[0];
        block.Editor.Focus();

        // Grid: moved and resized edges stay on it, without the grid they do not.
        f.Click("MemoirGrid");
        SendMessage(block.Handle, 0x201, 1, MakeLParam(8, 10));
        SendMessage(block.Handle, 0x200, 1, MakeLParam(8 + 35, 10 + 50));
        SendMessage(block.Handle, 0x202, 0, MakeLParam(8 + 35, 10 + 50)); UiEvents();
        Check(block.Note.X % MemoirWorkspace.GridStep == 0 && block.Note.Y % MemoirWorkspace.GridStep == 0 && block.Note.Y > 24, $"Snap {block.Note.X},{block.Note.Y}");
        Check(ws.Flush() && !File.ReadAllBytes(notes).SequenceEqual(before), "Move not saved");
        before = File.ReadAllBytes(notes);

        // Focus mode hides the navigation and commands and keeps the page, its editors and the caret.
        block.Editor.Select(3, 2);
        Check(ws.RunKey(Keys.F11) && ws.FocusMode && !f.Find<Control>("MemoirNavigation").Visible && !f.Find<Control>("MemoirModePage").Visible &&
            !f.Find<Control>("MemoirBoardBar").Visible && f.Find<Control>("MemoirLeaveFocus").Visible, "Focus mode");
        Check(ReferenceEquals(ws.Blocks[0], block) && block.Editor is { Focused: true, SelectionStart: 3, SelectionLength: 2 }, "Focus mode lost the caret");
        Check(ws.RunKey(Keys.Escape) && !ws.FocusMode && f.Find<Control>("MemoirNavigation").Visible && !ws.RunKey(Keys.Escape), "Escape");
        ws.RunKey(Keys.F11); f.Click("MemoirLeaveFocus");
        Check(!ws.FocusMode, "Leave button");

        f.Click("MemoirToggleNavigation");
        Check(!f.Find<Control>("MemoirNavigation").Visible, "Navigation not hidden");
        Check(ws.RunKey(Keys.Control | Keys.K) && f.Find<Control>("MemoirNavigation").Visible && ws.SearchBox.Focused, "Ctrl+K");
        f.Click("MemoirToggleNavigation");
        ws.OpenPage(ws.Document.Notebooks[1].Pages[1]);
        Guid open = ws.CurrentPage!.Id;
        f.Restart(); ws = f.Workspace;
        Check(File.Exists(layout) && !f.Find<Control>("MemoirNavigation").Visible && f.Find<QuietButton>("MemoirGrid").Active && ws.CurrentPage!.Id == open, "Layout after a restart");
        Check(File.ReadAllBytes(notes).SequenceEqual(before), "The layout changed the notes file");
        // Damaged layout: defaults, the notes are not affected.
        f.Close(); File.WriteAllText(layout, "{ broken"); f.Open();
        Check(f.Find<Control>("MemoirNavigation").Visible && f.Workspace.Session.LoadError is null, "Damaged layout");
        f.Click("MemoirToggleNavigation"); f.Close();
        Check(!new MemoirLayoutStore(f.Temp.Root).Load().Navigation, "Damaged layout not replaced");
        File.WriteAllText(layout, "{\"schema\":9}");
        f.Open(); f.Click("MemoirToggleNavigation"); f.Close();
        Check(File.ReadAllText(layout) == "{\"schema\":9}", "Newer layout overwritten");
    }

    private static void MemoirReadOnlyCommands()
    {
        using var f = new MemoirFixture();
        Seed(f, EditorDocument());
        MemoirWorkspace ws = f.Workspace;
        ws.Flush();
        string file = ws.Store.FilePath;
        byte[] before = File.ReadAllBytes(file);
        MemoirNotebook notebook = ws.Document.Notebooks[0];
        using (ws.Session.TryFreeze() ?? throw new InvalidOperationException("Freeze refused"))
        {
            NoteBlock block = ws.Blocks[0];
            ws.SetMode(PageMode.Page);
            ws.AddNote(NoteKind.Text);
            ws.MoveNote(block, 1);
            ws.SendNote(block, notebook.Pages[1], copy: true);
            ws.SendNote(block, notebook.Pages[1], copy: false);
            ws.SetParent(notebook.Pages[1], null);
            ws.ShiftPage(notebook.Pages[1], 1);
            ws.MovePage(ws.Document.Notebooks[1]);
            ws.DeletePage();
            block.EditTitle();
            Check(!f.Find<Button>("MemoirModePage").Enabled && !f.Find<Button>("MemoirAddText").Enabled && !f.Find<Button>("MemoirAddPage").Enabled, "Commands stay enabled");
            Check(ws.Document.ToJson().SequenceEqual(before) && f.Confirmations.Count == 0, "A frozen command changed the notes");
        }
        Check(File.ReadAllBytes(file).SequenceEqual(before) && f.Find<Button>("MemoirModePage").Enabled, "Freeze wrote or did not release");
        // A checklist from a newer file is shown and stays intact.
        ws.OpenPage(notebook.Pages[1]);
        NoteBlock list = ws.Blocks.Single(b => b.Note.Kind == NoteKind.Checklist);
        Check(list.Editor.ReadOnly && list.Editor.Text.Contains("Vyčistit okapy", StringComparison.Ordinal), "Checklist");
    }

    // ---- Screenshots -----------------------------------------------------------------------------------------------

    /// <summary>The content of the mockups as far as block B can create it.</summary>
    private static MemoirDocument EditorShotDocument()
    {
        string Rtf(string body) => @"{\rtf1\ansi\ansicpg1250\deff0{\fonttbl{\f0 Segoe UI;}}\f0\fs21 " + body + "}";
        var document = new MemoirDocument();
        var home = new MemoirNotebook { Name = "Domácnost" };
        MemoirPage Add(MemoirNotebook notebook, string title, MemoirPage? topic = null)
        {
            var page = new MemoirPage { Title = title, Modified = DateTimeOffset.Now, Mode = PageMode.Page, ParentId = topic?.Id };
            notebook.Pages.Add(page);
            return page;
        }
        Add(home, "Týdenní plán");
        MemoirPage cottage = Add(home, "Chalupa"), winter = Add(home, "Zazimování", cottage);
        Add(home, "Vybavení", cottage); Add(home, "Kontakty", cottage);
        Add(home, "Zahrada"); Add(home, "Recepty");
        winter.Notes.AddRange([
            new() { Title = "Co je potřeba stihnout", X = 48, Y = 48, Width = 432, Height = 192,
                Text = "Odjezd v pátek po obědě. Klíče má soused, vrátit v neděli.\nZkontrolovat kotel a dolít vodu\nOdečíst elektroměr do konce roku\nZazimovat zahradní nábytek",
                Rtf = Rtf(@"Odjezd v p\'e1tek po ob\'ecd\'ec. Kl\'ed\'e8e m\'e1 soused, {\b vr\'e1tit v ned\'ecli}.\par{\pntext\'b7\tab}{\*\pn\pnlvlblt\pnf1\pnindent0{\pntxtb\'b7}}\fi-200\li200 Zkontrolovat kotel a dol\'edt vodu\par{\pntext\'b7\tab}Ode\'e8\'edst elektrom\'ecr do konce roku\par{\pntext\'b7\tab}Zazimovat zahradn\'ed n\'e1bytek\par") },
            new() { Kind = NoteKind.Sticky, Color = "yellow", Title = "Nezapomenout", Pinned = true, X = 528, Y = 48, Width = 264, Height = 144,
                Text = "Mléko, máslo, vejce, kvásek", Rtf = Rtf(@"Ml\'e9ko, m\'e1slo, vejce, kv\'e1sek") },
            new() { Title = "Cestou zpět", X = 48, Y = 264, Width = 432, Height = 168,
                Text = "Vrátit klíče, vypnout vodu a jistič, odvézt tříděný odpad.", Rtf = Rtf(@"Vr\'e1tit kl\'ed\'e8e, vypnout vodu a jisti\'e8, odv\'e9zt t\'f8\'edd\'ecn\'fd odpad.") },
            new() { Kind = NoteKind.Sticky, Color = "blue", Title = "Servis auta", X = 528, Y = 216, Width = 312, Height = 120,
                Text = "Čtvrtek 9:00, vzít zimní kola", Rtf = Rtf(@"\'c8tvrtek 9:00, vz\'edt zimn\'ed kola") }]);
        document.Notebooks.Add(home);
        var work = new MemoirNotebook { Name = "Práce" }; Add(work, "Porady"); document.Notebooks.Add(work);
        var travel = new MemoirNotebook { Name = "Cestování" }; Add(travel, "Itálie 2027"); document.Notebooks.Add(travel);
        return document;
    }

    private static void MemoirEditorShots(string directory)
    {
        Directory.CreateDirectory(directory);
        foreach (bool dark in new[] { false, true })
        foreach (Size size in new[] { new Size(1296, 900), new Size(840, 600) })
        {
            using var shell = new HomeShell(new(), dark, size, EditorShotDocument());
            shell.Form.OpenModule("Memoir"); UiEvents();
            MemoirWorkspace ws = shell.Memoir.Workspace!;
            ws.OpenPage(PageNamed(ws, "Zazimování"));
            foreach (MemoirNotebook other in ws.Document.Notebooks.Skip(1)) ws.Tree.Find(other)!.Collapse();
            string suffix = $"{(size.Width > 1000 ? "bezne" : "minimalni")}-{(dark ? "tma" : "svetlo")}.png";
            void Shot(string name)
            {
                UiEvents();
                using Bitmap bitmap = Capture(shell.Form);
                bitmap.Save(Path.Combine(directory, name + "-" + suffix), ImageFormat.Png);
            }
            ws.Blocks[0].Editor.Focus(); ws.Blocks[0].Editor.Select(0, 0);
            Shot("stranka");
            ws.SetMode(PageMode.Board); ws.SetGrid(true);
            ws.Blocks.Single(b => b.Note.Color == "yellow").Editor.Focus();
            Shot("nastenka");
            if (size.Width < 1000) continue;
            ws.SetMode(PageMode.Page); ws.Blocks[0].Editor.Focus();
            ws.SetFocusMode(true); Shot("soustredeni"); ws.SetFocusMode(false);
            ws.OpenPage(PageNamed(ws, "Recepty")); Shot("prazdna-stranka");
            ws.OpenPage(PageNamed(ws, "Zazimování"));
            void Menu(ContextMenuStrip menu, Action open, string name)
            {
                open(); UiEvents();
                using var bitmap = new Bitmap(menu.Width, menu.Height);
                menu.DrawToBitmap(bitmap, new(Point.Empty, menu.Size));
                menu.Close();
                bitmap.Save(Path.Combine(directory, name + "-" + suffix), ImageFormat.Png);
            }
            Menu(ws.PageMenu, () => ((Button)ws.Controls.Find("MemoirPageMenu", true).Single()).PerformClick(), "menu-stranky");
            Menu(ws.NoteMenu, () => { ws.Blocks[1].Editor.Focus(); ws.Blocks[1].MenuButton.PerformClick(); }, "menu-poznamky");
            Menu(ws.Results, () => { ws.SearchBox.Text = "klíče"; ws.RunSearch(); }, "hledani");
        }
    }
}
