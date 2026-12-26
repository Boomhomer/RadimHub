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
}
