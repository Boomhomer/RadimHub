using System.Reflection;
using System.Text.Json.Nodes;
using ImageMagick;
using RadimHub.Archivist;
using RadimHub.Backup;
using RadimHub.Backup.V2;
using RadimHub.Contracts;
using RadimHub.Controls;
using RadimHub.Core;
using RadimHub.Integration;
using RadimHub.Modules.Archivist;
using RadimHub.Modules.Archivist.UI;
using RadimHub.Restore;
using RadimHub.Shell;

/// <summary>Heritage 1.6.0: the editor with one large side and the Czech and German name and the description of a place. Synthetic data only.</summary>
internal static partial class ArchivistTests
{
    private const string PlaceLabel = "location.label", PlaceGerman = "location.germanLabel", PlaceDescription = "location.description";

    private static void Heritage160Register(Action<string, Action> ui)
    {
        ui("HER-160-A: one large side, switching, drop on a small and on the large picture, remove and undo, the draft stays, a sharp preview", Heritage160Images);
        ui("HER-160-A: a postcard fits whole at 2322×1276, the picture stays while the form scrolls, other types and windows", Heritage160Windows);
        ui("HER-160-B: Czech and German name and description of a place from the form to search, detail, title and bulk edit", Heritage160Places);
        ui("HER-160-B: Backup V2 and its restore keep the new fields of a place", Heritage160Backup);
        ui("HER-160-B: Heritage 1.5.0 keeps the new fields of a place when it saves", Heritage160OldVersion);
    }

    private static string Heritage160Catalog(string root)
    {
        string media = Path.Combine(root, "media");
        MakeTestImage(Path.Combine(media, "lic.jpg"), MagickColors.Coral, 2400, 1600);
        MakeTestImage(Path.Combine(media, "maly.jpg"), MagickColors.Teal, 300, 200);
        string json = Path.Combine(root, "her160.json");
        File.WriteAllText(json, """
        {
          "version": "1.7.0",
          "postcards": [
            { "id": "P000001", "documentType": "postcard", "title": "Vzorov", "city": "Vzorov", "germanName": "Musterthal", "country": "Česko", "category": "pre1945", "year": "1925", "tags": ["radnice", "náměstí"], "notes": "Vydavatel neznámý.", "imageFrontRelativePath": "lic.jpg", "imageFrontFileName": "lic.jpg" },
            { "id": "P000002", "documentType": "postcard", "title": "Bez líce", "city": "Vzorov", "location": { "label": "Stará radnice", "lat": 50.1, "lng": 14.2 }, "imageBackRelativePath": "maly.jpg", "imageBackFileName": "maly.jpg" },
            { "id": "P000003", "documentType": "letter", "title": "Dopis", "city": "Vzorov", "imageFrontRelativePath": "lic.jpg", "imageFrontFileName": "lic.jpg" },
            { "id": "P000004", "documentType": "book", "title": "Kniha", "city": "Vzorov", "imageFrontRelativePath": "lic.jpg", "imageFrontFileName": "lic.jpg" }
          ]
        }
        """);
        return json;
    }

    private static Session Heritage160Session(Env env, Size size)
    {
        string json = Heritage160Catalog(env.Root);
        var session = new Session(env, size: size);
        session.Import(json, "Sbírka");
        session.View.Store.SetMediaFolder("Sbírka", Path.Combine(env.Root, "media"));
        session.View.Thumbnails!.ClearMemory();
        if (session.View.NoticeText != null) Press(session.View, "ArchivistDismiss");
        return session;
    }

    private static CatalogItem Record(ArchivistWorkspace view, string id) => view.Catalog!.Catalog.Items.Single(i => i.Id == id);

    private static void Heritage160Images()
    {
        using var env = new Env();
        using var session = Heritage160Session(env, new(1600, 1000));
        var view = session.View;
        string media = Path.Combine(env.Root, "media"), outside = Path.Combine(env.Root, "venku");
        MakeTestImage(Path.Combine(outside, "rub.jpg"), MagickColors.Olive, 1200, 800);
        MakeTestImage(Path.Combine(outside, "lic2.jpg"), MagickColors.Plum, 1200, 800);
        string files = MediaTree(media);

        view.Pick("P000001");
        view.StartEdit();
        var editor = view.Editor;
        var (front, back) = (editor.FrontSlot, editor.BackSlot);
        Check(editor.ShownSide == front && front.Visible && !back.Visible, "the front comes first");
        // The large picture is loaded for the size it is shown in, not only as a thumbnail.
        Pump(() => front.PreviewEdge >= Math.Min(2048, Math.Max(front.Width, front.Height) - 60), "a sharp preview");
        int edge = front.PreviewEdge;

        // Text written into the form stays when the sides are switched, by the mouse and by the keyboard.
        Input<TextBox>(session, "notes").Text = "rozepsáno";
        typeof(Control).GetMethod("OnClick", BindingFlags.Instance | BindingFlags.NonPublic)!.Invoke(editor.BackSide, [EventArgs.Empty]);
        Check(editor.ShownSide == back && back.Visible && !front.Visible, "a click shows the back");
        Key(editor.FrontSide, Keys.Enter);
        Check(editor.ShownSide == front && front.PreviewEdge == edge, "Enter shows the front without a new load");
        Key(editor.BackSide, Keys.Space);
        Check(editor.ShownSide == back && Input<TextBox>(session, "notes").Text == "rozepsáno" && editor.IsDirty, "the draft stays");
        editor.ShowSide(front);

        // A file dropped on the small picture belongs to its own side, one on the large picture to the shown side.
        editor.BackSide.SimulateDrop(Dropped(Path.Combine(outside, "rub.jpg")));
        Check(back.Pending == Path.Combine(outside, "rub.jpg") && front.Pending == null, "the small back takes the back");
        var asked = Answers(session, Yes);
        editor.ShowSide(front);
        front.SimulateDrop(Dropped(Path.Combine(outside, "lic2.jpg")));
        Check(asked().Contains("Nahradit líc?", StringComparison.Ordinal) && front.Pending == Path.Combine(outside, "lic2.jpg"), "the large front takes the front");

        // Undo returns the stored picture; removing is only a plan until the save.
        Find<FluentButton>(front, front.Name + ".undo").PerformClick();
        Check(front.Pending == null && front.Stored == "lic.jpg" && !front.Missing, "undone");
        Find<FluentButton>(front, front.Name + ".remove").PerformClick();
        Check(front.PendingRemove && front.Missing && editor.FrontSide.AccessibleName!.Contains("odpojí se", StringComparison.Ordinal), "removed: " + editor.FrontSide.AccessibleName);
        Find<FluentButton>(front, front.Name + ".undo").PerformClick();
        Check(!front.PendingRemove && !front.Missing, "the removal is undone");
        Check(MediaTree(media) == files, "nothing is written before the save");
        var save = view.SaveDraft();
        session.Await(save);
        var stored = Record(view, "P000001");
        Check(save.Result && stored.Text("notes") == "rozepsáno" && stored.Text("imageFrontRelativePath") == "lic.jpg" && stored.Text("imageBackRelativePath").Length > 0, "saved: " + view.NoticeText);

        // A record with only a back opens with it; a small original is not read again and again.
        view.Pick("P000002");
        view.StartEdit();
        Check(editor.ShownSide == back && editor.FrontSide.AccessibleName!.Contains("chybí", StringComparison.Ordinal), "the only side is the large one");
        Pump(() => back.HasPreview);
        Check(back.PreviewEdge <= 300, "no pixels are invented");
        session.Await(view.LeaveDraft());
    }

    private static void Heritage160Windows()
    {
        using var env = new Env();
        using var session = Heritage160Session(env, new(2322, 1276));
        var view = session.View;
        var area = Screen.FromControl(session.Shell).WorkingArea;
        foreach (var size in new[] { new Size(2322, 1276), new Size(1280, 800), session.Shell.MinimumSize })
            foreach (var theme in new[] { HubTheme.Dark, HubTheme.Light })
                foreach (string id in new[] { "P000001", "P000003", "P000004" })
                {
                    session.Shell.Location = area.Location;
                    session.Shell.Size = new(Math.Min(area.Width, size.Width), Math.Min(area.Height, size.Height));
                    session.Shell.SetTheme(theme);
                    // A search in use has its own row above the editor, so the form has less height.
                    view.Ask(view.Query with { Search = theme == HubTheme.Light ? "Vzorov" : "" });
                    Answered(session);
                    view.Pick(id);
                    view.StartEdit();
                    var editor = view.Editor;
                    if (id == "P000001")
                    {
                        Input<TextBox>(session, "location.label").Text = "Stará radnice";
                        Input<TextBox>(session, "location.germanLabel").Text = "Altes Rathaus";
                        Input<TextBox>(session, "location.description").Text = "Radnice s věží na západní straně náměstí.";
                        Check(!Input<Control>(session, "wishlistNote").Visible, "the note of the Wishlist waits for the tick at " + id);
                        Input<CheckBox>(session, "wishlist").CheckState = CheckState.Checked;
                        Check(Input<Control>(session, "wishlistNote").Visible && Input<Control>(session, "wishlistSourceUrl").Visible, "the note and the source after the tick");
                    }
                    Application.DoEvents();
                    string state = $"{id} {size.Width}×{size.Height} {theme}";
                    var fields = Find<Panel>(editor, "ArchivistEditorFields");
                    var media = Find<Control>(editor, "ArchivistEditorCard.media");
                    CheckForm(view, state, 1);
                    // 1.7.0: a document with more pages shows them in a strip instead of the two sides.
                    if (editor.Pages == null) CheckSides(view, state); else CheckStage170(editor.Stage, state);
                    var types = Find<FluentComboBox>(editor, "ArchivistEditType");
                    Check(types.Items.Cast<object>().All(t => TextRenderer.MeasureText(t.ToString(), types.Font).Width + 60 <= types.DropDownWidth), "a type is cut in the open list at " + state);
                    Check(fields.ClientSize.Height == fields.Height, $"no scroll bar below the form at {state}: {fields.ClientSize} of {fields.Size}");
                    if (size.Width == 2322 && area.Width >= 2322 && area.Height >= 1276)
                    {
                        if (id == "P000001") Check(fields.DisplayRectangle.Height <= fields.ClientSize.Height, $"the whole postcard without scrolling at {state}: {fields.DisplayRectangle.Height} of {fields.ClientSize.Height}");
                        Check(media.Width > fields.Width, $"the picture has the larger part at {state}: {media.Width} and {fields.Width}");
                    }
                    if (id == "P000001" && size.Width == 2322)
                    {
                        // The window made smaller and larger again while the record is edited.
                        foreach (var other in new[] { new Size(1280, 800), session.Shell.MinimumSize, session.Shell.Size })
                        {
                            session.Shell.Size = other;
                            Application.DoEvents();
                            Check(fields.ClientSize.Height == fields.Height, $"no scroll bar below the form after the change to {other} at {state}: {fields.ClientSize} of {fields.Size}");
                        }
                    }
                    if (media.Parent == editor)
                    {
                        var before = media.Bounds;
                        fields.AutoScrollPosition = new(0, 300);
                        Application.DoEvents();
                        Check(media.Bounds == before, "the picture stays while the form scrolls at " + state);
                        fields.AutoScrollPosition = Point.Empty;
                    }
                    if (_screenshots != null)
                    {
                        Pump(() => editor.FrontSlot.PreviewEdge > 360);
                        Capture(session.Shell, $"her160-{id}-{size.Width}-{theme.ToString().ToLowerInvariant()}");
                    }
                    var asked = id == "P000001" ? Answers(session, On<UnsavedDialog>(d => Press(d, "ArchivistUnsavedDiscard"))) : null;
                    session.Await(view.LeaveDraft());
                    asked?.Invoke();
                }
    }

    private static void Heritage160Places()
    {
        using var env = new Env();
        using var session = Heritage160Session(env, new(1600, 1000));
        var view = session.View;
        // Another value saved into an older record brings no new field.
        view.Pick("P000002");
        view.StartEdit();
        Input<TextBox>(session, "notes").Text = "jen poznámka";
        session.Await(view.SaveDraft());
        Check(((JsonObject)Record(view, "P000002").Raw["location"]!).Select(p => p.Key).SequenceEqual(["label", "lat", "lng"]), "an older record gets no empty fields: " + Record(view, "P000002").Raw["location"]);

        view.Pick("P000001");
        view.StartEdit();
        Check(Input<TextBox>(session, PlaceDescription).Multiline, "the description has more lines");
        Input<TextBox>(session, PlaceGerman).Text = "Altes Rathaus";
        Input<TextBox>(session, PlaceDescription).Text = "Radnice s věží.\r\nPřestavěna roku 1908.";
        // The proposed title takes the German name only when there is no Czech one.
        Input<TextBox>(session, "title").Text = "";
        Press(view.Editor, "ArchivistMakeTitle");
        Check(Input<TextBox>(session, "title").Text.Contains("Altes Rathaus", StringComparison.Ordinal), "the German title: " + Input<TextBox>(session, "title").Text);
        Input<TextBox>(session, "title").Text = "";
        Input<TextBox>(session, PlaceLabel).Text = "Stará radnice";
        Press(view.Editor, "ArchivistMakeTitle");
        string title = Input<TextBox>(session, "title").Text;
        Check(title.Contains("Stará radnice", StringComparison.Ordinal) && !title.Contains("Rathaus", StringComparison.Ordinal), "the Czech title: " + title);
        session.Await(view.SaveDraft());

        // The stored record after a new opening of the catalogue.
        var item = new CatalogStore(env.Module).Open("Sbírka").Catalog.Items.Single(i => i.Id == "P000001");
        Check(StrictJson.Text(item.Raw["location"]!["label"]) == "Stará radnice" && StrictJson.Text(item.Raw["location"]!["germanLabel"]) == "Altes Rathaus" &&
            StrictJson.Text(item.Raw["location"]!["description"])!.ReplaceLineEndings("\n") == "Radnice s věží.\nPřestavěna roku 1908." && item.Text("city") == "Vzorov" && item.Text("germanName") == "Musterthal", "stored: " + item.Raw);
        view.StartEdit();
        Check(Input<TextBox>(session, PlaceGerman).Text == "Altes Rathaus" && Input<TextBox>(session, PlaceDescription).Text.Contains("1908", StringComparison.Ordinal) && !view.Editor.IsDirty, "opened again");
        session.Await(view.LeaveDraft());

        var search = new CatalogSearch(view.Catalog!.Catalog);
        foreach (string text in new[] { "altes rathaus", "prestavena", "stara radnice" })
            Check(search.Run(new() { Search = text }).Any(r => r.Id == "P000001"), "found by " + text);
        Check(search.Run(new() { LocationLabel = false }).All(r => r.Id is "P000003" or "P000004"), "records without a name of the place");
        string detail = Told(view);
        foreach (string text in new[] { "Stará radnice", "Altes Rathaus", "Přestavěna roku 1908." }) Check(detail.Contains(text, StringComparison.Ordinal), text + " in the detail: " + detail);

        // The bulk edit has the German name; the description belongs to one record only.
        view.Pick("P000002"); view.Pick("P000001", toggle: true);
        var asked = Answers(session, On<BulkDialog>(d =>
        {
            Check(!All(d).Any(c => c.Name == "ArchivistBulk." + PlaceDescription), "no description of a place in the bulk edit");
            Bulk(d, PlaceGerman, "Rathaus");
            Preview(d);
            Press(d, "ArchivistBulkNext");
        }));
        session.Await(view.EditSelected());
        asked();
        Check(StrictJson.Text(Record(view, "P000002").Raw["location"]!["germanLabel"]) == "Rathaus" && StrictJson.Text(Record(view, "P000002").Raw["location"]!["label"]) == "Stará radnice", "bulk: " + Record(view, "P000002").Raw["location"]);
    }

    private static CatalogStore Heritage160Store(string module)
    {
        Directory.CreateDirectory(module);
        var store = new CatalogStore(module);
        store.Commit(store.CreateEmpty("Sbírka"), c =>
        {
            var draft = RecordDraft.New();
            draft.SetText("title", "Radnice"); draft.SetText("city", "Vzorov");
            draft.SetText(PlaceLabel, "Stará radnice"); draft.SetText(PlaceGerman, "Altes Rathaus"); draft.SetText(PlaceDescription, "Radnice s věží.\nPřestavěna roku 1908.");
            c.Add(draft, DateTimeOffset.UtcNow);
        });
        return store;
    }

    private static void Heritage160Backup() => BackupTrip160(_ => { }, after => Check(after.Contains("Altes Rathaus", StringComparison.Ordinal), "restored: " + after));

    private static void BackupTrip160(Action<CatalogStore> change, Action<string> look)
    {
        string root = Path.Combine(Path.GetTempPath(), "RadimHub-her160-" + Guid.NewGuid().ToString("N"));
        try
        {
            string links = Path.Combine(root, "links.json"), targetLinks = Path.Combine(root, "target-links.json");
            Directory.CreateDirectory(root);
            RozcestnikIntegrationTests.CreateFile(links);
            RozcestnikIntegrationTests.CreateFile(targetLinks);
            var sourcePaths = new HubPaths(Path.Combine(root, "source"));
            var targetPaths = new HubPaths(Path.Combine(root, "target"));
            string archives = Path.Combine(root, "archives"), stage = Path.Combine(root, "stage"), archive = Path.Combine(archives, "heritage.rhbackup"), before;
            var source = ShellComposition.Start(sourcePaths, links);
            try
            {
                var store = Heritage160Store(sourcePaths.ModuleDirectory(ArchivistModule.Id));
                change(store);
                before = store.Open("Sbírka").Catalog.Items.Single().Raw.ToJsonString();
                RestoreGate.EnsurePrivateRoot(archives);
                var engine = new BackupEngine(source.Registry.Backups, timeProvider: null, source.Lifecycle.EnterWriter);
                var written = Task.Run(() => engine.ExportV2InternalAsync(archive, Guid.NewGuid(), [ArchivistModule.Id])).GetAwaiter().GetResult();
                Check(written.Local.State == V2PublicationState.Verified, "the backup: " + written.Local.State);
            }
            finally { source.Tasks.Dispose(); }
            var target = ShellComposition.Start(targetPaths, targetLinks);
            try
            {
                RestoreGate.EnsurePrivateRoot(stage);
                ArchivistTransfer.EnsureRestoreParent(targetPaths.ModuleDirectory(ArchivistModule.Id));
                var preview = Task.Run(() => target.Lifecycle.Planner.PreviewV2Async(archive, stage, RecoveryStartup.LocalRoot(targetPaths), [ArchivistModule.Id], RestoreMode.Replace, [], [])).GetAwaiter().GetResult();
                try { Check(target.Lifecycle.Coordinator.ApplyV2(preview, preview.ConfirmationHash, CancellationToken.None).Transaction.Outcome == RestoreOutcome.Committed, "the restore"); }
                finally { Task.Run(() => preview.DisposeAsync().AsTask()).GetAwaiter().GetResult(); }
                string after = new CatalogStore(targetPaths.ModuleDirectory(ArchivistModule.Id)).Open("Sbírka").Catalog.Items.Single().Raw.ToJsonString();
                Check(after == before, "restored: " + after);
                look(after);
            }
            finally { target.Tasks.Dispose(); }
        }
        finally { try { Directory.Delete(root, recursive: true); } catch (IOException) { } }
    }

    /// <summary>The data library of the released 1.5.0 is taken from HERITAGE_150_DLLS or from artifacts; it edits and saves a record written here.</summary>
    private static void Heritage160OldVersion()
    {
        string old = Environment.GetEnvironmentVariable("HERITAGE_150_DLLS") ?? Path.GetFullPath(Path.Combine(_fixtures, "..", "..", "..", "artifacts", "her160", "heritage-1.5.0"));
        Check(File.Exists(Path.Combine(old, "RadimHub.Archivist.Data.dll")), "the 1.5.0 data library is missing in " + old);
        using var env = new Env();
        var store = Heritage160Store(env.Module);
        var before = (JsonObject)store.Open("Sbírka").Catalog.Items.Single().Raw.DeepClone();
        var context = new OldLoadContext(old);
        try
        {
            var data = context.LoadFromAssemblyPath(Path.Combine(old, "RadimHub.Archivist.Data.dll"));
            Check(data.Location != typeof(CatalogStore).Assembly.Location, "the old library must not be the new one");
            Type Of(string name) => data.GetType("RadimHub.Archivist." + name, throwOnError: true)!;
            object oldStore = Activator.CreateInstance(Of("CatalogStore"), env.Module, null)!;
            object open = Of("CatalogStore").GetMethod("Open", [typeof(string)])!.Invoke(oldStore, ["Sbírka"])!;
            object catalog = open.GetType().GetProperty("Catalog")!.GetValue(open)!;
            object item = ((System.Collections.IEnumerable)catalog.GetType().GetProperty("Items")!.GetValue(catalog)!).Cast<object>().Single();
            object draft = Of("RecordDraft").GetMethod("Edit")!.Invoke(null, [item])!;
            draft.GetType().GetMethod("SetText")!.Invoke(draft, [PlaceLabel, "Nová radnice"]);
            draft.GetType().GetMethod("SetText")!.Invoke(draft, ["notes", "z verze 1.5.0"]);
            catalog.GetType().GetMethod("Edit")!.Invoke(catalog, [draft, DateTimeOffset.UtcNow]);
            Of("CatalogStore").GetMethod("Save")!.Invoke(oldStore, [open, CancellationToken.None]);
        }
        finally { context.Unload(); }
        var after = store.Open("Sbírka").Catalog.Items.Single();
        Check(StrictJson.Text(after.Raw["location"]!["label"]) == "Nová radnice" && after.Text("notes") == "z verze 1.5.0", "1.5.0 did not save: " + after.Raw);
        foreach (string field in new[] { "germanLabel", "description" })
            Check(JsonNode.DeepEquals(before["location"]![field], after.Raw["location"]![field]), field + " after 1.5.0: " + after.Raw["location"]);
    }
}
