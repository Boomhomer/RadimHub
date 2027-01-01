using System.Drawing.Imaging;
using System.Text;
using System.Text.Json;
using RadimHub.Backup;
using RadimHub.Modules.Memoir.Data;
using RadimHub.Modules.Memoir.UI;
using RadimHub.Restore;
using RadimHub.Core;
using RadimHub.Shell;
using RadimHub.Shell.UI;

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
        run("MEM-EW-C: palette – readable colours and links only for http and https", MemoirInks);
        run("MEM-EW-C: formatting changes one property of a mixed selection, lists and levels survive a restart", MemoirFormatting);
        run("MEM-EW-C: colours follow the theme, the note stays unchanged and undo survives theme, tab and mode", MemoirThemeColors);
        run("MEM-EW-C: format bar – shown at the selection, keeps the focus, shows the state", MemoirFormatBarUse);
        run("MEM-EW-C: checklist – writing, ticking, order, search, restart and Home over the same items", MemoirChecklists);
        run("MEM-EW-C: slash on an empty line inserts every kind, elsewhere it stays a character", MemoirSlash);
        run("MEM-EW-C: undo and redo – every change in one step, in the order it was made", MemoirUndo);
        run("MEM-EW-C: undo survives leaving the page and closing the tab; other pages stay untouched", MemoirUndoPages);
        run("MEM-EW-D: Home – formatted note, checklist and sticky note in every layout, tick and undo on a card", MemoirHomeCards);
        run("MEM-EW-D: automatic backups – a plan saved with payload 1 stops until the settings are saved again", MemoirAutomaticPlan);
        run("MEM-EW-D: 125, 150 and 175 % scale – Memoir opens and controls stay inside their parents without overlap or cut captions", MemoirScale);
        if (screenshots is not null)
        {
            run("MEM-EW-B: capture the real application", () => MemoirEditorShots(screenshots));
            run("MEM-EW-D: capture Home and the 150 % scale", () => MemoirFinalShots(screenshots));
        }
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
        Check(JsonDocument.Parse(File.ReadAllBytes(file)).RootElement.GetProperty("schema").GetInt32() == MemoirDocument.Schema, $"The first change did not write schema {MemoirDocument.Schema}");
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
        Check(loaded.ToJson().SequenceEqual(json), "Schema 3 round trip");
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
        string mixed = Encoding.UTF8.GetString(json).Replace($"\"schema\": {MemoirDocument.Schema}", "\"schema\": 1", StringComparison.Ordinal);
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
        Check(adapter is { PayloadVersion: MemoirTransfer.PayloadVersion, MinimumPayloadVersion: 1 }, "Payload versions");
        adapter.Validate(1, one);
        CheckOldNotes(MemoirTransfer.Decode(1, one), "payload 1");
        CheckOldNotes(Restored(temp.Root, Component(1, one), RestoreMode.Replace), "payload 1 replace");

        // Payload 3 of the current file: the same document back.
        MemoirDocument document = EditorDocument();
        var store = new MemoirStore(temp.Root); store.Load();
        Check(store.Save(document, out string? error), "Seed: " + error);
        JsonElement currentPayload = JsonSerializer.SerializeToElement(MemoirTransfer.ToPortable(MemoirTransfer.Read(temp.Root)),
            new JsonSerializerOptions { PropertyNamingPolicy = JsonNamingPolicy.CamelCase });
        JsonElement three = Json(currentPayload.GetRawText().Replace($"\"schemaVersion\":{MemoirDocument.Schema}", "\"schemaVersion\":3", StringComparison.Ordinal));
        JsonElement two = Json(three.GetRawText().Replace("\"schemaVersion\":3", "\"schemaVersion\":2", StringComparison.Ordinal));
        adapter.Validate(2, two);
        adapter.Validate(3, three);
        adapter.Validate(MemoirTransfer.PayloadVersion, currentPayload);
        Check(Restored(temp.Root, Component(2, two), RestoreMode.Replace).ToJson().SequenceEqual(document.ToJson()), "Payload 2 replace differs");
        Check(Restored(temp.Root, Component(3, three), RestoreMode.Replace).ToJson().SequenceEqual(document.ToJson()), "Payload 3 replace differs");
        Check(Restored(temp.Root, Component(MemoirTransfer.PayloadVersion, currentPayload), RestoreMode.Merge).ToJson().SequenceEqual(document.ToJson()), "Merge of the same data changed it");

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
        string text = three.GetRawText(), older = two.GetRawText();
        foreach (var (name, version, payload) in new (string, int, string)[]
        {
            ("payload 2 as 1", 1, older), ("payload 1 as 2", 2, schema1), ("payload 3 as 2", 2, text), ("payload 2 as 3", 3, older), ("payload future", MemoirTransfer.PayloadVersion + 1, text),
            ("image in payload 2", 2, older.Replace("\"checklist\"", "\"image\"", StringComparison.Ordinal)), ("image without content", 3, text.Replace("\"checklist\"", "\"image\"", StringComparison.Ordinal)),
            ("mode in payload 1", 1, schema1.Replace("\"title\": \"Týdenní plán\",", "\"title\": \"Týdenní plán\", \"mode\": \"page\",", StringComparison.Ordinal)),
            ("checklist in payload 1", 1, schema1.Replace("\"sticky\"", "\"checklist\"", StringComparison.Ordinal)),
            ("unknown mode", 3, text.Replace("\"mode\":\"page\"", "\"mode\":\"wall\"", StringComparison.Ordinal)),
            ("unknown field", 3, text.Replace("\"mode\":\"page\"", "\"zoom\":\"page\"", StringComparison.Ordinal)),
            ("foreign parent", 3, text.Replace("\"parentId\":\"" + document.Notebooks[0].Pages[0].Id, "\"parentId\":\"" + Guid.NewGuid(), StringComparison.Ordinal))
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
        foreach (string title in new[] { "Chalupa", "Zahrada" }) { f.Answers.Enqueue(title); ClickPlus(ws.Tree, ws.CurrentNotebook!); }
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
        f.Answers.Enqueue("Druhá"); ClickPlus(ws.Tree, ws.CurrentNotebook!);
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
            Check(!f.Find<Button>("MemoirModePage").Enabled && !f.Find<Button>("MemoirAddText").Enabled && ws.Tree.PlusBounds(ws.Tree.Nodes[0]).IsEmpty, "Commands stay enabled");
            Check(ws.Document.ToJson().SequenceEqual(before) && f.Confirmations.Count == 0, "A frozen command changed the notes");
        }
        Check(File.ReadAllBytes(file).SequenceEqual(before) && f.Find<Button>("MemoirModePage").Enabled, "Freeze wrote or did not release");
        // A checklist from a newer file is shown and stays intact.
        ws.OpenPage(notebook.Pages[1]);
        NoteBlock list = ws.Blocks.Single(b => b.Note.Kind == NoteKind.Checklist);
        Check(list.List is not null && list.Note.Text.Contains("Vyčistit okapy", StringComparison.Ordinal) && list.Editor.Parent is null, "Checklist");
    }

    // ---- C: writing ------------------------------------------------------------------------------------------------

    private static RichText Selected(NoteBlock block, int start, int length) { block.Editor.Focus(); block.Editor.Select(start, length); UiEvents(); return block.Format; }

    private static void Press(Control control, Keys key)
    {
        SendMessage(control.Handle, 0x100, (int)(key & Keys.KeyCode), 0); SendMessage(control.Handle, 0x101, (int)(key & Keys.KeyCode), 0); UiEvents();
    }

    private static MemoirFixture OnPage(params string[] texts)
    {
        var f = new MemoirFixture();
        var document = new MemoirDocument();
        var notebook = new MemoirNotebook { Name = "Blok" };
        var page = new MemoirPage { Title = "Stránka", Mode = PageMode.Page, Modified = DateTimeOffset.Now };
        for (int i = 0; i < texts.Length; i++) page.Notes.Add(new() { Text = texts[i], X = 24, Y = 24 + 200 * i, Width = 300, Height = 180 });
        notebook.Pages.Add(page);
        notebook.Pages.Add(new() { Title = "Druhá", Mode = PageMode.Page, Modified = DateTimeOffset.Now });
        document.Notebooks.Add(notebook);
        Seed(f, document);
        return f;
    }

    private static void MemoirInks()
    {
        foreach (bool dark in new[] { false, true })
        {
            MemoirPalette palette = MemoirPalette.For(dark);
            Color[] papers = [palette.Page, palette.Card, .. MemoirDocument.StickyColors.Select(palette.Paper)];
            foreach (MemoirInk ink in MemoirInk.Texts)
                foreach (Color paper in papers) Check(Contrast(ink.For(palette), paper) >= 4.5, $"{ink.Key} on {paper}: {Contrast(ink.For(palette), paper):0.0}");
            foreach (MemoirInk mark in MemoirInk.Highlights)
                foreach (Color letters in MemoirInk.Texts.Select(ink => ink.For(palette)).Prepend(palette.Text))
                    Check(Contrast(letters, mark.For(palette)) >= (letters == palette.Text ? 4.5 : 3), $"{letters} on highlight {mark.Key}: {Contrast(letters, mark.For(palette)):0.0}");
        }
        foreach (MemoirInk[] inks in new[] { MemoirInk.Texts, MemoirInk.Highlights })
            Check(inks.SelectMany(ink => new[] { ink.Light, ink.Dark }).Distinct().Count() == inks.Length * 2, "Two colours share a value");
        const string text = "Viz (https://example.com/a?b=1). file:///c:/x http:// javascript:http HTTP://Example.org, konec";
        Uri? At(string part) => RichText.LinkAt(text, text.IndexOf(part, StringComparison.Ordinal) + 1);
        Check(At("https")?.AbsoluteUri == "https://example.com/a?b=1" && At("HTTP")?.Host == "example.org", "Links not found");
        Check(At("file") is null && At("http:// ") is null && At("javascript") is null && At("konec") is null, "Not a link");
    }

    private static void MemoirFormatting()
    {
        using var f = OnPage("první řádek\ndruhý řádek\ntřetí");
        NoteBlock block = f.Workspace.Blocks[0];
        // „první“ large, „řádek“ red: bold over both keeps the size and the colour.
        Selected(block, 0, 5).SetSize(18); Selected(block, 6, 5).SetColor("red", MemoirPalette.For(true));
        RichText format = Selected(block, 0, 11);
        TextState mixed = format.State();
        Check(mixed is { Size: null, Color: null, Bold: false }, "Mixed state: " + mixed);
        block.ToggleStyle(FontStyle.Bold);
        Check(format.State() is { Size: null, Color: null, Bold: true }, "Bold levelled the selection: " + format.State());
        Check(Selected(block, 0, 5).State() is { Size: 18, Color: "", Bold: true } && Selected(block, 6, 5).State() is { Size: 10.5f, Color: "red", Bold: true }, "Bold changed another property");
        Selected(block, 3, 5).SetHighlight("yellow", MemoirPalette.For(true));
        Check(Selected(block, 6, 2).State() is { Color: "red", Highlight: "yellow", Bold: true } && Selected(block, 0, 2).State().Highlight == "", "Highlight");
        // The level belongs to the whole paragraph and is one step back.
        Selected(block, 14, 0).SetLevel(TextLevel.Heading);
        Check(Selected(block, 12, 11).State() is { Level: TextLevel.Heading, Bold: true } && Selected(block, 24, 4).State().Level == TextLevel.Text, "Heading");
        f.Workspace.RunHistory(undo: true);
        Check(Selected(block, 12, 11).State() is { Level: TextLevel.Text, Bold: false }, "Heading is not one step");
        f.Workspace.RunHistory(undo: false);
        Selected(block, 12, 16).SetList(RichText.Numbers);
        Selected(block, 24, 1).SetAlignment(1);
        Selected(block, 0, 1).ToggleList(RichText.Bullets);
        f.Restart(); block = f.Workspace.Blocks[0];
        Check(Selected(block, 0, 5).State() is { Size: 18, Bold: true, List: 1 } && Selected(block, 6, 5).State() is { Color: "red", Highlight: null or "yellow" }, "Formats after a restart");
        Check(Selected(block, 12, 11).State() is { Level: TextLevel.Heading, List: 2, Alignment: 0 } && Selected(block, 24, 4).State() is { List: 2, Alignment: 1 }, "Lists after a restart: " + Selected(block, 12, 11).State() + Selected(block, 24, 4).State());
        Check(block.Editor.SelectionAlignment == HorizontalAlignment.Center, "Centre is not the centre");
        Check(block.Editor.Text == "první řádek\ndruhý řádek\ntřetí", "Text: " + block.Editor.Text);
        Selected(block, 12, 16).SetList(0);
        Check(Selected(block, 12, 16).State().List == 0, "List not removed");
        // Enter in an empty item ends the list.
        NoteBlock items = f.Workspace.AddNote(NoteKind.Text)!;
        items.Format.SetList(RichText.Bullets);
        SendMessage(items.Editor.Handle, 0x102, 'a', 0); Press(items.Editor, Keys.Enter);
        Check(items.Format.State().List == 1, "Enter does not continue the list");
        Press(items.Editor, Keys.Enter);
        Check(items.Format.State().List == 0, "Enter in an empty item does not end the list");
        // An empty note: the chosen level applies to what is typed next.
        NoteBlock empty = f.Workspace.AddNote(NoteKind.Text)!;
        Press(empty.Editor, Keys.None);
        empty.Format.SetLevel(TextLevel.Subheading);
        foreach (char letter in "abc") SendMessage(empty.Editor.Handle, 0x102, letter, 0);
        Check(Selected(empty, 0, 3).State() is { Level: TextLevel.Subheading, Color: "" }, "Level of an empty paragraph");
    }

    private static void MemoirThemeColors()
    {
        using var f = OnPage("červená a žlutá");
        MemoirWorkspace ws = f.Workspace;
        NoteBlock block = ws.Blocks[0];
        MemoirPalette dark = MemoirPalette.For(true), light = MemoirPalette.For(false);
        Selected(block, 0, 7).SetColor("red", dark); Selected(block, 10, 5).SetHighlight("yellow", dark);
        Check(ws.Flush() && !ws.Dirty, "Save");
        byte[] saved = File.ReadAllBytes(ws.Store.FilePath);
        Color Shown(int index) { block.Editor.Select(index, 1); return block.Editor.SelectionColor; }
        Check(Shown(0).ToArgb() == Color.FromArgb(0xFF, 0x9A, 0x8F).ToArgb() && Shown(8).ToArgb() == dark.Text.ToArgb(), "Dark colours");
        ws.ApplyTheme(false);
        Check(Shown(0).ToArgb() == Color.FromArgb(0xB4, 0x23, 0x18).ToArgb() && Shown(8).ToArgb() == light.Text.ToArgb(), "Light colours: " + Shown(0) + Shown(8));
        block.Editor.Select(10, 1);
        Check(block.Editor.SelectionBackColor.ToArgb() == Color.FromArgb(0xFF, 0xF0, 0xA8).ToArgb(), "Light highlight");
        Check(!ws.Dirty && ws.Flush() && File.ReadAllBytes(ws.Store.FilePath).SequenceEqual(saved), "The theme changed the note");
        // Undo from before the theme change: works, and the restored text has the colour of the current theme.
        ws.Hide(); ws.Show(); ws.SetMode(PageMode.Board); ws.SetMode(PageMode.Page); UiEvents();
        Check(block.Editor.CanUndo && ws.RunHistory(undo: true), "Undo lost");
        Check(Selected(block, 10, 5).State().Highlight == "" && Shown(0).ToArgb() == Color.FromArgb(0xB4, 0x23, 0x18).ToArgb(), "Highlight not undone alone");
        ws.RunHistory(undo: true);
        Check(Selected(block, 0, 15).State() is { Color: "", Highlight: "" } && Shown(0).ToArgb() == light.Text.ToArgb(), "Undone text in the colour of the other theme: " + Shown(0));
        ws.RunHistory(undo: false); ws.RunHistory(undo: false);
        Check(Selected(block, 0, 7).State().Color == "red" && Selected(block, 10, 5).State().Highlight == "yellow", "Redo");
        block.Editor.Select(10, 1);
        Check(block.Editor.SelectionBackColor.ToArgb() == Color.FromArgb(0xFF, 0xF0, 0xA8).ToArgb(), "Redone highlight in the other theme");
    }

    private static void MemoirFormatBarUse()
    {
        using var f = OnPage("Zazimovat zahradní nábytek", "druhá");
        MemoirWorkspace ws = f.Workspace;
        NoteBlock block = ws.Blocks[0];
        Selected(block, 0, 0);
        Check(!ws.FormatBar.Visible, "Bar without a selection");
        Selected(block, 10, 8);
        Check(ws.FormatBar.Visible && ws.FormatBar.Parent!.ClientRectangle.Contains(ws.FormatBar.Bounds), "Bar not shown whole");
        Point text = ws.FormatBar.Parent!.PointToClient(block.Editor.PointToScreen(block.Editor.GetPositionFromCharIndex(10)));
        Check(ws.FormatBar.Top > text.Y + 10, "The bar covers the selected text");
        QuietButton bold = f.Find<QuietButton>("MemoirFormatBold");
        void Tap(Control control)
        {
            bool clicked = false;
            void Seen(object? sender, EventArgs e) => clicked = true;
            control.Click += Seen;
            SendMessage(control.Handle, 0x201, 1, MakeLParam(5, 5)); SendMessage(control.Handle, 0x202, 0, MakeLParam(5, 5));
            // The button raises its click only when no other window covers it, which a test cannot promise.
            if (!clicked) typeof(Control).GetMethod("OnClick", System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic)!.Invoke(control, [EventArgs.Empty]);
            control.Click -= Seen; UiEvents();
        }
        Tap(bold);
        Check(block.Editor is { Focused: true, SelectionStart: 10, SelectionLength: 8 } && bold.Active && ws.FormatBar.Visible && block.Format.State().Bold == true, "The bar took the focus or did nothing");
        Tap(f.Find<QuietButton>("MemoirFormatLevel"));
        ContextMenuStrip level = Menu(ws, "_levelMenu");
        Check(level.Visible && block.Editor.Focused && level.Items.Cast<ToolStripMenuItem>().Single(item => item.Checked).Text == "Text", "Level menu");
        level.Items[0].PerformClick(); level.Close(); UiEvents();
        Check(block.Format.State().Level == TextLevel.Heading && f.Find<QuietButton>("MemoirFormatLevel").Text == "Nadpis" && ws.FormatBar.Visible, "Level");
        ws.Blocks[1].Editor.Focus(); UiEvents();
        Check(!ws.FormatBar.Visible, "Bar stays for another note");
        Selected(block, 0, 4);
        using (ws.Session.TryFreeze()) { ws.Blocks[1].Editor.Focus(); Selected(block, 0, 5); Check(!ws.FormatBar.Visible, "Bar on read-only text"); }
        // Ctrl+click opens a link, a plain click does not.
        var opened = new List<Uri>();
        MemoirWorkspace.OpenLinkOverride = opened.Add;
        try { MemoirWorkspace.OpenLink(new("https://example.com/")); MemoirWorkspace.OpenLink(new("file:///c:/windows")); }
        finally { MemoirWorkspace.OpenLinkOverride = null; }
        Check(opened.Count == 1, "Link schemes");
        Selected(ws.Blocks[1], 0, 5); ws.Blocks[1].Editor.SelectedText = "viz https://example.com/x tady";
        Point link = ws.Blocks[1].Editor.GetPositionFromCharIndex(8);
        Check(ws.Blocks[1].Editor.LinkAt(new(link.X + 2, link.Y + 5))?.AbsolutePath == "/x" && ws.Blocks[1].Editor.LinkAt(new(link.X + 500, link.Y + 5)) is null, "Link under the pointer");
    }

    private static ContextMenuStrip Menu(MemoirWorkspace ws, string field) =>
        (ContextMenuStrip)typeof(MemoirWorkspace).GetField(field, System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic)!.GetValue(ws)!;

    private static string Rows(MemoirNote note) => string.Join("|", note.Items!.Select(item => (item.Done ? "+" : "") + item.Text));

    private static void MemoirChecklists()
    {
        using var f = new NotesFixture();
        MemoirWorkspace ws = f.Workspace!;
        ws.PromptOverride = (_, _) => "Blok";
        ((Button)ws.Controls.Find("MemoirAddNotebook", true).Single()).PerformClick();
        MemoirPage page = ws.CurrentPage!;
        NoteBlock block = ws.AddNote(NoteKind.Checklist)!;
        ChecklistView list = block.List!;
        void Write(string text) { foreach (char letter in text) SendMessage(list.Box.Handle, 0x102, letter, 0); UiEvents(); }
        Check(list.Editing && list.Box.Focused, "A new checklist does not start writing");
        Write("Drevo"); Press(list.Box, Keys.Enter); Write("Okapy"); Press(list.Box, Keys.Enter); Write("Smes"); Press(list.Box, Keys.Enter);
        Press(list.Box, Keys.Enter); // the empty item ends the writing
        Check(Rows(block.Note) == "Drevo|Okapy|Smes" && !list.Editing && list.Focused, "Writing: " + Rows(block.Note));
        list.Select(1); Press(list, Keys.Space);
        Check(Rows(block.Note) == "Drevo|+Okapy|Smes" && list.Count == "1 z 3", "Space: " + Rows(block.Note));
        list.Shift(1, 0);
        Check(Rows(block.Note) == "+Okapy|Drevo|Smes" && list.Row == 0, "Order: " + Rows(block.Note));
        // Splitting and joining a row, removing it, ticking with the mouse.
        list.Edit(1, 2); Press(list.Box, Keys.Enter);
        Check(Rows(block.Note) == "+Okapy|Dr|evo|Smes", "Split: " + Rows(block.Note));
        Press(list.Box, Keys.Back);
        Check(Rows(block.Note) == "+Okapy|Drevo|Smes" && list.Box.SelectionStart == 2, "Join: " + Rows(block.Note));
        Press(list.Box, Keys.Escape); Press(list, Keys.Down); Press(list, Keys.Delete);
        Check(Rows(block.Note) == "+Okapy|Drevo", "Delete: " + Rows(block.Note));
        SendMessage(list.Handle, 0x201, 1, MakeLParam(8, 45)); SendMessage(list.Handle, 0x202, 0, MakeLParam(8, 45)); UiEvents();
        Check(Rows(block.Note) == "+Okapy|+Drevo", "Mouse: " + Rows(block.Note));
        int height = block.Height;
        list.Add(2, string.Concat(Enumerable.Repeat("dlouhá položka ", 20)).Trim()); Press(list.Box, Keys.Escape);
        Check(block.Height > height + 40 && block.Note.Height == 220, $"A wrapped item does not grow the page: {height} → {block.Height}");

        // Home shows the same items; a tick there is seen here and undone here.
        ws.TogglePin(block);
        Check(ws.Flush() && ws.Document.Search("okapy").Single().Note == block.Note, "Search");
        Guid[] ids = [.. block.Note.Items!.Select(item => item.Id)];
        NoteBlock card = f.Board.Blocks.Single();
        card.List!.Toggle(0); UiEvents();
        Check(Rows(block.Note).StartsWith("Okapy|+Drevo", StringComparison.Ordinal) && ws.Dirty, "Home tick");
        ws.RefreshNotes();
        Check(ws.RunHistory(undo: true) && Rows(block.Note).StartsWith("+Okapy|+Drevo", StringComparison.Ordinal), "Undo of a Home tick");
        f.Restart(openWorkspace: true); ws = f.Workspace!;
        MemoirNote note = ws.Document.Notebooks[0].Pages.Single(p => p.Id == page.Id).Notes.Single();
        Check(note.Items!.Select(item => item.Id).SequenceEqual(ids) && Rows(note).StartsWith("+Okapy|+Drevo|dlouhá", StringComparison.Ordinal) && note.Pinned, "Restart: " + Rows(note));
        // Limits and read-only.
        list = ws.Blocks[0].List!;
        using (ws.Session.TryFreeze()) { list.Toggle(0); list.Remove(0); list.Add(0, "x"); list.Shift(0, 1); Check(Rows(note).StartsWith("+Okapy|+Drevo|dlouhá", StringComparison.Ordinal) && note.Items!.Count == 3, "Frozen checklist changed"); }
        while (note.Items!.Count < MemoirDocument.MaxItems) note.Items.Add(new() { Text = "x" });
        list.Relayout(); list.Add(0, "navíc");
        Check(note.Items.Count == MemoirDocument.MaxItems, "Item limit");
    }

    private static void MemoirSlash()
    {
        using var f = OnPage("datum 1", "druhá");
        MemoirWorkspace ws = f.Workspace;
        MemoirPage page = ws.CurrentPage!;
        void Slash(NoteBlock block) { block.Editor.Focus(); SendMessage(block.Editor.Handle, 0x102, '/', 0); UiEvents(); }
        void Choose(string name) { Check(ws.InsertMenu.Visible, "No insert menu for " + name); ws.InsertMenu.Items[name]!.PerformClick(); ws.InsertMenu.Close(); UiEvents(); }
        // Inside a text the slash is a character, also at the end of a line.
        ws.Blocks[0].Editor.Select(7, 0); Slash(ws.Blocks[0]);
        Check(!ws.InsertMenu.Visible && ws.Blocks[0].Editor.Text == "datum 1/", "Slash in a text: " + ws.Blocks[0].Editor.Text);
        // On an empty line it opens the menu; Escape keeps the character.
        NoteBlock block = ws.Blocks[0];
        block.Editor.Select(8, 0); block.Editor.SelectedText = "\n"; Slash(block);
        Check(ws.InsertMenu.Visible && block.Editor.Focused, "Menu on an empty line");
        ws.InsertMenu.Close(ToolStripDropDownCloseReason.Keyboard); UiEvents();
        Check(block.Editor.Text == "datum 1/\n/", "Escape removed the slash");
        block.Editor.Select(9, 1); block.Editor.SelectedText = "";
        Slash(block); Choose("MemoirInsertNumbers");
        Check(block.Editor.Text == "datum 1/\n" && block.Format.State().List == 2 && page.Notes.Count == 2, "Numbers on the line");
        block.Format.SetList(0);
        Slash(block); Choose("MemoirInsertHeading");
        foreach (char letter in "Velky") SendMessage(block.Editor.Handle, 0x102, letter, 0);
        Check(block.Format.State().Level == TextLevel.Heading && Selected(block, 0, 5).State().Level == TextLevel.Text, "Heading on the line");
        // A checklist from a line of a written note goes below it.
        block.Editor.Select(block.Editor.TextLength, 0); block.Editor.SelectedText = "\n"; Slash(block); Choose("MemoirInsertChecklist");
        Check(page.Notes.Count == 3 && page.Notes[1].Kind == NoteKind.Checklist && ws.Blocks[1].List!.Editing && !block.Editor.Text.EndsWith('/'), "Checklist below");
        // From an otherwise empty note it replaces it, and one step back returns the empty note.
        f.Click("MemoirAppend"); Slash(ws.Blocks[^1]); Choose("MemoirInsertSticky");
        Check(page.Notes.Count == 4 && page.Notes[^1] is { Kind: NoteKind.Sticky, Color: not null }, "Sticky in place of the empty note");
        ws.RunHistory(undo: true);
        Check(page.Notes.Count == 4 && page.Notes[^1] is { Kind: NoteKind.Text, Text: "" }, "Undo of the replacement");
        // The plus button adds a note of the chosen form below.
        ws.Blocks[0].Editor.Focus(); UiEvents(); ws.Blocks[0].InsertButton.PerformClick(); UiEvents(); Choose("MemoirInsertSubheading");
        Check(page.Notes.Count == 5 && ws.Blocks[1].Editor.Focused && ws.Blocks[1].Format.State().Level == TextLevel.Subheading, "Plus button");
        // The board has the same command.
        ws.SetMode(PageMode.Board);
        NoteBlock onBoard = ws.AddNote(NoteKind.Text)!;
        Slash(onBoard); Choose("MemoirInsertChecklist");
        Check(ws.Blocks[^1] is { Look: NoteLook.Board, List: not null } && ws.Flush(), "Slash on the board");
    }

    private static string PageState(MemoirWorkspace ws)
    {
        ws.Session.CommitAll();
        return string.Join(";", ws.CurrentPage!.Notes.Select(n => $"{n.Title}/{n.Text.TrimEnd()}/{n.Color}/{n.X},{n.Y},{n.Width},{n.Height}/{(n.Items is null ? "" : Rows(n))}"));
    }

    private static void MemoirUndo()
    {
        using var f = OnPage("A", "B", "C");
        MemoirWorkspace ws = f.Workspace;
        var states = new List<string> { PageState(ws) };
        void Do(string name, Action run) { run(); UiEvents(); string state = PageState(ws); Check(state != states[^1], name + " changed nothing"); states.Add(state); }
        void Key(NoteBlock block, char letter) { block.Editor.Focus(); block.Editor.Select(block.Editor.TextLength, 0); SendMessage(block.Editor.Handle, 0x102, letter, 0); }
        Do("type", () => Key(ws.Blocks[0], '1'));
        Do("order", () => ws.MoveNote(ws.Blocks[0], 2));
        Do("type the same note again", () => Key(ws.Blocks[2], '2'));
        Do("type another", () => Key(ws.Blocks[0], '3'));
        Do("title", () => { ws.Blocks[1].EditTitle(); ws.Blocks[1].TitleBox.SelectedText = "Na"; ws.Blocks[1].TitleBox.SelectedText = "dpis"; });
        Do("sticky", () => ws.AddNote(NoteKind.Sticky));
        Do("colour", () => ws.SetColor(ws.Blocks[3], "purple"));
        ws.SetMode(PageMode.Board);
        Do("move and resize", () =>
        {
            NoteBlock block = ws.Blocks[1];
            SendMessage(block.Handle, 0x201, 1, MakeLParam(8, 10)); SendMessage(block.Handle, 0x200, 1, MakeLParam(68, 50)); SendMessage(block.Handle, 0x202, 0, MakeLParam(68, 50));
        });
        ws.SetMode(PageMode.Page);
        Do("checklist", () => ws.AddNote(NoteKind.Checklist));
        ChecklistView list = ws.Blocks[4].List!;
        Do("write an item", () => { foreach (char letter in "ukol") SendMessage(list.Box.Handle, 0x102, letter, 0); });
        Press(list.Box, Keys.Escape);
        Do("tick", () => list.Toggle(0));
        Do("copy here", () => ws.SendNote(ws.Blocks[0], ws.CurrentPage!, copy: true));
        Do("delete", () => ws.DeleteNote(ws.Blocks[1]));
        Check(f.Confirmations.Count == 0, "Deleting a note asked");
        Do("move to another page", () => ws.SendNote(ws.Blocks[0], ws.CurrentNotebook!.Pages[1], copy: false));

        ws.Canvas.Focus();
        for (int round = 0; round < 2; round++)
        {
            for (int i = states.Count - 2; i >= 0; i--)
            {
                if (i == states.Count - 6) ws.SetMode(PageMode.Board);
                Check(ws.RunKey(Keys.Control | Keys.Z), "Shortcut"); UiEvents();
                Check(PageState(ws) == states[i], $"Undo to {i}:\n{PageState(ws)}\nexpected\n{states[i]}");
            }
            Check(!ws.RunHistory(undo: true) && ws.CurrentNotebook!.Pages[1].Notes.Count == 0, "More to undo");
            for (int i = 1; i < states.Count; i++)
            {
                ws.RunKey(i % 2 == 0 ? Keys.Control | Keys.Y : Keys.Control | Keys.Shift | Keys.Z); UiEvents();
                Check(PageState(ws) == states[i], $"Redo to {i}:\n{PageState(ws)}\nexpected\n{states[i]}");
            }
            Check(!ws.RunHistory(undo: false) && ws.CurrentNotebook!.Pages[1].Notes.Count == 1, "More to redo");
        }
        // A new change ends the redo.
        ws.RunHistory(undo: true); Key(ws.Blocks[0], 'z');
        Check(!ws.RunHistory(undo: false) && ws.Flush(), "Redo after a new change");
    }

    private static void MemoirUndoPages()
    {
        using var f = new NotesFixture();
        MemoirWorkspace ws = f.Workspace!;
        ws.PromptOverride = (_, _) => "Blok";
        ((Button)ws.Controls.Find("MemoirAddNotebook", true).Single()).PerformClick();
        MemoirPage page = ws.CurrentPage!;
        NoteBlock block = ws.AddNote(NoteKind.Text)!;
        foreach (char letter in "prvni") SendMessage(block.Editor.Handle, 0x102, letter, 0);
        block.Format.SetLevel(TextLevel.Heading);
        ws.AddNote(NoteKind.Sticky);
        ClickPlus(ws.Tree, ws.CurrentNotebook!);
        Check(ws.CurrentPage != page && !ws.RunHistory(undo: true) && page.Notes.Count == 2, "Undo changed another page");
        ws.OpenPage(page);
        Check(ws.RunHistory(undo: true) && page.Notes.Count == 1, "Undo after leaving the page");
        Check(ws.RunHistory(undo: true) && page.Notes[0].Text.Length == 0, "Typing after leaving the page: " + page.Notes[0].Text);
        Check(ws.RunHistory(undo: false) && page.Notes[0].Text.StartsWith("prvni", StringComparison.Ordinal) && Selected(ws.Blocks[0], 0, 5).State().Level == TextLevel.Heading, "Redo after leaving the page");
        Check(f.Module.PrepareCloseAsync().Result is null, "Tab close"); f.Module.CloseAsync().GetAwaiter().GetResult();
        f.ShowWorkspace(); ws = f.Workspace!;
        Check(ws.CurrentPage == page && ws.RunHistory(undo: true) && page.Notes[0].Text.Length == 0 && ws.RunHistory(undo: true) && page.Notes.Count == 0, "Undo after closing the tab");
        using (ws.Session.TryFreeze()) Check(!ws.RunHistory(undo: false) && page.Notes.Count == 0, "Redo during a restore");
        Check(ws.RunHistory(undo: false) && page.Notes.Count == 1 && ws.Flush(), "Redo after closing the tab");
    }

    // ---- Screenshots -----------------------------------------------------------------------------------------------

    /// <summary>The content of the mockups.</summary>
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
                Text = "Odjezd v pátek po obědě. Klíče má soused, vrátit v neděli.\nZkontrolovat kotel a dolít vodu\nOdečíst elektroměr do konce roku\nZazimovat zahradní nábytek" },
            new() { Kind = NoteKind.Checklist, Title = "Úkoly", X = 48, Y = 264, Width = 432, Height = 240, Items =
                [new() { Text = "Objednat dřevo", Done = true }, new() { Text = "Zavolat instalatérovi", Done = true }, new() { Text = "Koupit nemrznoucí směs" }, new() { Text = "Vyčistit okapy" }] },
            new() { Kind = NoteKind.Sticky, Color = "yellow", Title = "Nezapomenout", Pinned = true, X = 528, Y = 48, Width = 264, Height = 144,
                Text = "Mléko, máslo, vejce, kvásek", Rtf = Rtf(@"Ml\'e9ko, m\'e1slo, vejce, kv\'e1sek") },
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
            NoteBlock first = ws.Blocks[0];
            MemoirPalette palette = MemoirPalette.For(dark);
            RichText Mark(string part) => Selected(first, first.Editor.Text.IndexOf(part, StringComparison.Ordinal), part.Length);
            Mark("vrátit v neděli").SetHighlight("yellow", palette);
            Mark("Zkontrolovat kotel a dolít vodu\nOdečíst elektroměr do konce roku\nZazimovat zahradní nábytek").SetList(RichText.Numbers);
            Mark("do konce roku").SetColor("red", palette); first.ToggleStyle(FontStyle.Bold);
            Mark("zahradní nábytek").Toggle(FontStyle.Bold);
            Shot("stranka");
            Selected(first, 0, 0);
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
            Menu(ws.NoteMenu, () => { ws.Blocks[1].FocusContent(); ws.Blocks[1].MenuButton.PerformClick(); }, "menu-poznamky");
            foreach (string name in new[] { "_levelMenu", "_sizeMenu", "_colorMenu", "_highlightMenu", "_alignMenu" })
            {
                Selected(ws.Blocks[0], ws.Blocks[0].Editor.Text.IndexOf("do konce", StringComparison.Ordinal), 6);
                ContextMenuStrip choice = RadimNexusTests.Menu(ws, name);
                Menu(choice, () => choice.Show(ws, new Point(400, 300)), "format" + name.Replace("Menu", "").Replace('_', '-'));
            }
            ws.Blocks[1].List!.Edit(2); Shot("checklist"); Press(ws.Blocks[1].List!.Box, Keys.Escape);
            NoteBlock line = ws.AddNote(NoteKind.Text)!;
            Menu(ws.InsertMenu, () => SendMessage(line.Editor.Handle, 0x102, '/', 0), "vkladani");
            Menu(ws.Results, () => { ws.SearchBox.Text = "klíče"; ws.RunSearch(); }, "hledani");
        }
    }

    // ---- D: Home, backups and scale --------------------------------------------------------------------------------

    /// <summary>The editor content with a formatted note, a checklist and a sticky note pinned.</summary>
    private static MemoirDocument HomeCardDocument()
    {
        MemoirDocument document = EditorShotDocument();
        List<MemoirNote> notes = document.Notebooks[0].Pages.Single(page => page.Title == "Zazimování").Notes;
        notes[0].Pinned = notes[1].Pinned = true;
        notes[0].Rtf = @"{\rtf1\ansi\ansicpg1250\deff0{\fonttbl{\f0 Segoe UI;}{\f1 Symbol;}}{\colortbl ;\red192\green57\blue43;}\f0\fs21 Odjezd v p\'e1tek po ob\'ecd\'ec, " +
            @"{\b kl\'ed\'e8e m\'e1 soused}.\par{\pntext\f1\'B7\tab}{\*\pn\pnlvlblt\pnf1\pnindent0{\pntxtb\'B7}}\fi-200\li200 zkontrolovat kotel\par{\pntext\f1\'B7\tab}ode\'e8\'edst elektrom\'ecr\par}";
        notes[0].Text = "Odjezd v pátek po obědě, klíče má soused.\nzkontrolovat kotel\nodečíst elektroměr\n";
        return document;
    }

    private static void MemoirHomeCards()
    {
        using var shell = new HomeShell(new HomeAppearance(Notes: true), dark: true, new Size(1280, 860), HomeCardDocument());
        HubHome home = shell.Home;
        foreach (HomeLayoutKind layout in BoardLayouts) { home.Mode = layout; Settle(home); CheckBoard(home, "cards " + layout); }
        home.Mode = HomeLayoutKind.ClassicGrid; Settle(home);
        NoteBlock card = home.Board!.Blocks.Single(block => block.List is not null);
        ChecklistView list = card.List!;
        Check(list.Visible && list.Bounds.Bottom <= card.Height && list.Bounds.Right <= card.Width, $"Checklist outside its card: {list.Bounds} in {card.Size}");
        list.Focus(); list.Select(2); Press(list, Keys.Space);
        Check(card.Note.Items![2].Done && shell.Memoir.Session is { Dirty: true }, "Space on a Home card");
        BoardKey(home.Board!, Keys.Control | Keys.Z);
        Check(!card.Note.Items[2].Done, "Undo on a Home card");
        BoardKey(home.Board!, Keys.Control | Keys.Y);
        Check(card.Note.Items[2].Done, "Redo on a Home card");
        Pump(() => !shell.Memoir.Session!.Dirty);
        MemoirNote saved = MemoirDocument.FromJson(File.ReadAllBytes(Path.Combine(shell.NotesDirectory, MemoirStore.FileName)))
            .PinnedNotes().Select(entry => entry.Note).Single(note => note.Id == card.Note.Id);
        Check(saved.Items![2].Done, "The Home tick was not saved");
    }

    private static void BoardKey(Control control, Keys key)
    {
        object[] arguments = [new Message(), key];
        typeof(MemoirHomeBoard).GetMethod("ProcessCmdKey", System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic)!.Invoke(control, arguments);
        UiEvents();
    }

    private static void MemoirAutomaticPlan()
    {
        using var temp = new TestDirectory();
        string notes = Path.Combine(temp.Root, "notes"), evidence = Path.Combine(temp.Root, "managed");
        Directory.CreateDirectory(notes);
        using (var user = System.Security.Principal.WindowsIdentity.GetCurrent())
        {
            // The evidence requires an owned folder with a protected access list.
            var access = new System.Security.AccessControl.DirectorySecurity();
            access.SetOwner(user.User!);
            access.SetAccessRuleProtection(true, false);
            access.AddAccessRule(new(user.User!, System.Security.AccessControl.FileSystemRights.FullControl,
                System.Security.AccessControl.InheritanceFlags.ContainerInherit | System.Security.AccessControl.InheritanceFlags.ObjectInherit,
                System.Security.AccessControl.PropagationFlags.None, System.Security.AccessControl.AccessControlType.Allow));
            System.IO.FileSystemAclExtensions.Create(new DirectoryInfo(evidence), access);
        }
        File.WriteAllText(Path.Combine(notes, MemoirStore.FileName), Schema1File);
        var profile = Guid.NewGuid();
        // The released 0.1.1 wrote payload 1 and its plan remembers that version.
        object payload = JsonDocument.Parse(Schema1File.Replace("\"schema\"", "\"schemaVersion\"", StringComparison.Ordinal)
            .Replace("\"kind\": \"text\",", "\"kind\": \"text\", \"title\": null, \"color\": null,", StringComparison.Ordinal)).RootElement.Clone();
        AutomaticBackups Owner(BackupAdapter memoir, out BackupRegistry registry)
        {
            registry = new([memoir]);
            return new(new BackupEngine(registry), evidence);
        }
        ManagedPlan Draft(BackupRegistry registry) => RadimHub.Shell.BackupV2.DraftPage.Draft(registry, ManagedMode.Custom, [BackupComponentIds.Memoir], "24", "5", "1024", false) with { Enabled = true };
        AutomaticBackups old = Owner(BackupAdapter.Create(BackupComponentIds.Memoir, 1, _ => ValueTask.FromResult(payload)), out BackupRegistry released);
        old.MigrateManaged(profile, initialize: true);
        ManagedPlan plan = Draft(released);
        old.ConfigureManaged(profile, old.InspectManaged(profile).Revision, plan);
        LocalRun first = Pooled(() => old.CaptureManagedAsync(profile, plan.Id, plan.Revision));
        Check(first.Outcome == LocalOutcome.Verified && plan.Versions.SequenceEqual([1]), "0.1.1 capture " + first.Outcome);

        // 0.2.0 over the same evidence: no backup and no change, never a false success.
        AutomaticBackups current = Owner(MemoirTransfer.Backup(notes), out BackupRegistry registry);
        long revision = current.InspectManaged(profile).Revision;
        var runs = Pooled(() => current.RunManagedAsync(profile, plan.Id, CancellationToken.None));
        ManagedIndex state = current.InspectManaged(profile);
        Check(runs.Single().Outcome == LocalOutcome.Uncertain && state.Backups.Length == 1 && state.Revision == revision && state.Capture is null,
            "The old plan did not stop: " + runs.Single().Outcome);

        // Saving the settings again (the same plan, the next revision) starts it with payload 2; the older backup stays readable.
        ManagedPlan renewed = Draft(registry) with { Id = plan.Id, Revision = plan.Revision + 1 };
        current.ConfigureManaged(profile, revision, renewed);
        LocalRun second = Pooled(() => current.CaptureManagedAsync(profile, renewed.Id, renewed.Revision));
        Check(second.Outcome == LocalOutcome.Verified && second.Artifact?.Payloads.Single().Version == MemoirTransfer.PayloadVersion, "After saving again " + second.Outcome);
        foreach (Guid id in new[] { first.Artifact!.Id, second.Artifact!.Id })
            using (Pooled(() => current.OpenManagedAsync(profile, id))) { }
        Check(current.InspectManaged(profile).Backups.Length == 2, "Backups in the evidence");
    }

    /// <summary>
    /// The application is system DPI aware, so every control takes the DPI of the system at its start. Replacing that value
    /// makes metrics, automatic scaling and text of TextRenderer real; native text is scaled by <see cref="ScaleNative"/>.
    /// </summary>
    internal sealed class ScaledSystem : IDisposable
    {
        private static readonly System.Reflection.FieldInfo Field = new[] { typeof(Control).Assembly }
            .Concat(typeof(Control).Assembly.GetReferencedAssemblies().Select(System.Reflection.Assembly.Load))
            .SelectMany(a => a.GetTypes()).Where(t => t.Name == "ScaleHelper")
            .SelectMany(t => t.GetFields(System.Reflection.BindingFlags.Static | System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Public))
            .Single(f => f.Name.Contains("InitialSystemDpi", StringComparison.Ordinal));
        private readonly object? _previous = Field.GetValue(null);

        public ScaledSystem(float scale)
        {
            Field.SetValue(null, (int)(96 * scale));
            using var probe = new Control();
            Check(probe.DeviceDpi == (int)(96 * scale), "The DPI was not replaced");
        }

        public void Dispose() => Field.SetValue(null, _previous);
    }

    private static void ScaleNative(MemoirWorkspace ws, float scale)
    {
        foreach (NoteBlock block in ws.Blocks) block.Editor.ZoomFactor = scale;
        ws.PerformLayout();
        foreach (NoteBlock block in ws.Blocks) block.PerformLayout();
        UiEvents();
    }

    private static void MemoirScale()
    {
        foreach (float scale in new[] { 1.25f, 1.5f, 1.75f })
        foreach (Size logical in new[] { new Size(1296, 780), new Size(840, 600) })
        {
            using var scaled = new ScaledSystem(scale);
            Size size = new((int)(logical.Width * scale), (int)(logical.Height * scale));
            // Without the Shell: it reports a failed module in a message box, here the error has to end the test.
            using var f = new MemoirFixture();
            Seed(f, EditorShotDocument(), dark: true, size);
            MemoirWorkspace ws = f.Workspace;
            ws.OpenPage(PageNamed(ws, "Zazimování"));
            Check(ws.DeviceDpi == (int)(96 * scale), "Scale of the workspace");
            foreach (PageMode mode in new[] { PageMode.Page, PageMode.Board })
            {
                ws.SetMode(mode); UiEvents();
                foreach (Control control in Descendants(ws).Where(c => c.Visible && c.Parent is { } parent && parent is not RichTextBox && c is not NoteBlock && c is Button or Label or TextBox))
                {
                    if (control.FindForm() is null || ws.Blocks.Any(block => block.Contains(control))) continue;
                    Check(control.Left >= 0 && control.Top >= 0 && control.Right <= control.Parent!.ClientSize.Width + 1 && (control.Parent is ScrollableControl { AutoScroll: true } || control.Bottom <= control.Parent.ClientSize.Height + 1),
                        $"{control.Name} {control.Bounds} outside {control.Parent!.Name} {control.Parent.ClientSize} at {size} {mode}");
                    foreach (Control other in control.Parent.Controls)
                        Check(other == control || !other.Visible || other is not (Button or Label or TextBox) || !other.Bounds.IntersectsWith(control.Bounds),
                            $"{control.Name} overlaps {other.Name} at {size} {mode}");
                }
            }
        }
    }

    private static void MemoirFinalShots(string directory)
    {
        Directory.CreateDirectory(directory);
        void Save(Form form, string name) { UiEvents(); using Bitmap bitmap = Capture(form); bitmap.Save(Path.Combine(directory, name + ".png"), ImageFormat.Png); }
        foreach (bool dark in new[] { false, true })
        {
            string theme = dark ? "tma" : "svetlo";
            using (var shell = new HomeShell(new HomeAppearance(Notes: true), dark, new Size(1280, 860), HomeCardDocument()))
                foreach (HomeLayoutKind layout in BoardLayouts)
                {
                    shell.Home.Mode = layout; Settle(shell.Home);
                    shell.Home.ScrollControlIntoView(shell.Home.Board!); Settle(shell.Home);
                    Save(shell.Form, $"domu-{HomeLayoutCatalog.Of(layout).Id}-{theme}");
                    shell.Home.AutoScrollPosition = Point.Empty;
                }
            using var scaled = new ScaledSystem(1.5f);
            foreach (Size size in new[] { new Size(1944, 1350), new Size(1260, 900) })
            {
                using var f = new MemoirFixture();
                Seed(f, HomeCardDocument(), dark, size);
                string window = size.Width > 1500 ? "bezne" : "minimalni";
                MemoirWorkspace ws = f.Workspace;
                ws.OpenPage(PageNamed(ws, "Zazimování"));
                ScaleNative(ws, 1.5f);
                Selected(ws.Blocks[0], 0, 6); Save(f.Window, $"150-stranka-{window}-{theme}"); Selected(ws.Blocks[0], 0, 0);
                ws.SetMode(PageMode.Board); ws.SetGrid(true); ScaleNative(ws, 1.5f);
                Save(f.Window, $"150-nastenka-{window}-{theme}");
            }
        }
    }
}
