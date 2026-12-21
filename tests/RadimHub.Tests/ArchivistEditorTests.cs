using System.Text.Json.Nodes;
using RadimHub.Archivist;
using RadimHub.Contracts;
using RadimHub.Controls;
using RadimHub.Modules.Archivist.UI;

/// <summary>AR-05A-03/04: the form of the five types, a new record, unsaved changes, failures of a save and deletion.</summary>
internal static partial class ArchivistTests
{
    private static string Held(Env env) => Path.Combine(env.Module, "managed", "catalogs");
    private static bool Known(Env env, string name) => new CatalogSet(env.Module).Read().Any(e => e.Name == name);
    private static string CatalogFile(Env env, string name, string file = "catalog.json") => new CatalogSet(env.Module) is var set ? set.Place(set.Read().Single(e => e.Name == name).Id).At(file) : "";
    private static JsonNode Stored(Env env, string name) => StrictJson.Parse(File.ReadAllBytes(CatalogFile(env, name)), NativeCatalog.MaxDepth);
    private static string Differences(JsonNode before, JsonNode after) => string.Join(' ', StrictJson.Differences(before, after).Select(d => $"{d.Kind}:{d.Pointer}").Order(StringComparer.Ordinal));
    private static T Input<T>(Session session, string path) where T : Control => Find<T>(session.View.Editor, "ArchivistEdit." + path);

    private static bool Command(Session session, Keys keys)
    {
        Message message = default;
        // Another window of the computer may be the active one; the key then goes to the first field, as after a click there.
        if (session.View.Editing && !All(session.View.Editor).Any(c => c.Focused)) { session.Shell.Activate(); Input<TextBox>(session, "title").Focus(); }
        bool done = (bool)typeof(Control).GetMethod("ProcessCmdKey", System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic)!.Invoke(session.View.Editing ? All(session.View.Editor).FirstOrDefault(c => c.Focused) ?? Input<TextBox>(session, "title") : session.View.Gallery, [message, keys])!;
        Application.DoEvents();
        return done;
    }

    /// <summary>The next question about unsaved changes gets this answer.</summary>
    private static Func<int> Answer(Session session, string button)
    {
        int asked = 0;
        session.Dialog<UnsavedDialog>(dialog => { asked++; Find<FluentButton>(dialog, "ArchivistUnsaved" + button).PerformClick(); });
        return () => asked;
    }

    private static void EditTypes()
    {
        using var env = new Env();
        using var session = new Session(env);
        session.Import(env.Copy("typical.json"), "Sbírka");
        var view = session.View;
        string evidence = Snapshot(Held(env)).Split('\n').Where(l => l.Contains(".source.json ", StringComparison.Ordinal) || l.Contains(".import-report.json ", StringComparison.Ordinal)).Aggregate((a, b) => a + b);
        var changes = new (string Id, string Path, string Value, string[] Seen, string[] Hidden)[]
        {
            ("P000001", "title", "Vzorov – náměstí 📷", ["isPosted", "hasStamp", "location.label", "notes"], ["documentDetails.sender", "documentDetails.currency"]),
            ("P000002", "documentDetails.messageText", "První\r\nDruhý", ["documentDetails.pageCount", "documentDetails.envelopeIncluded", "documentDetails.sentDate", "sentDate"], ["documentDetails.technique", "location.label"]),
            ("P000003", "documentDetails.technique", "albuminový tisk", ["documentDetails.originality", "documentDetails.depictedPeople", "location.label"], ["isPosted", "documentDetails.sender"]),
            ("P000004", "documentDetails.amountText", "1.300,-", ["documentDetails.paymentStatus", "documentDetails.companyStamp", "documentDetails.recipient"], ["isPosted", "location.label"]),
            ("P000005", "documentDetails.recipient", "Příjemce C", ["documentDetails.messageText", "isPosted"], ["documentDetails.pageCount", "location.label"])
        };
        foreach (var (id, path, value, seen, hidden) in changes)
        {
            var before = Stored(env, "Sbírka");
            view.Pick(id);
            Key(view.Gallery, Keys.Enter);
            Check(view.Detail.Visible, id + ": profile did not open");
            Find<FluentButton>(view, "ArchivistEditRecord").PerformClick();
            Application.DoEvents();
            Check(view.Editing && view.Editor.Visible && !view.Detail.Visible && view.Editor.StatusText == "Beze změn" && !Find<FluentButton>(view, "ArchivistSave").Enabled, id + ": opening is a change " + view.Editor.StatusText);
            foreach (string field in seen) Check(Input<Control>(session, field).Visible, $"{id}: {field} is not shown");
            foreach (string field in hidden) Check(!Input<Control>(session, field).Visible, $"{id}: {field} is shown");
            CheckForm(view, "just opened " + id, 1);
            if (_screenshots != null) foreach (HubTheme theme in Enum.GetValues<HubTheme>()) { session.Shell.SetTheme(theme); Application.DoEvents(); Capture(session.Shell, $"ar05a-edit-{view.Editor.Draft!.Type}-{theme.ToString().ToLowerInvariant()}"); }
            // There and back through all types: no change.
            var type = Find<FluentComboBox>(view, "ArchivistEditType");
            int own = type.SelectedIndex;
            for (int i = 0; i < type.Items.Count; i++) type.SelectedIndex = i;
            type.SelectedIndex = own;
            Check(!view.Editor.IsDirty && view.Editor.Draft!.Type == view.Selection.Results[Current(view)].Item.DocumentType, id + ": the type there and back is a change");
            Input<TextBox>(session, path).Text = value;
            Check(view.Editor.IsDirty && view.Editor.StatusText == "Neuložené změny" && Differences(before, Stored(env, "Sbírka")) == "", id + ": typing saved something");
            Check(id == "P000002" ? Command(session, Keys.Control | Keys.Enter) : Command(session, Keys.Control | Keys.S), "the key of the save");
            session.Settle();
            int at = before["catalog"]!["postcards"]!.AsArray().ToList().FindIndex(r => (string?)r!["id"] == id);
            string pointer = $"/catalog/postcards/{at}/";
            Check(!view.Editing && view.NoticeText == null && Differences(before, Stored(env, "Sbírka")) == string.Join(' ', new[] { $"Changed:{pointer}{path.Replace('.', '/')}", $"Changed:{pointer}updatedAt" }.Order(StringComparer.Ordinal)), $"{id}: {view.NoticeText} {Differences(before, Stored(env, "Sbírka"))}");
            Check(view.Selection.Current == id && view.Detail.Visible && view.Detail.Report.ToString().Contains(value.Split('\r')[0], StringComparison.Ordinal) && view.StateText.Contains("uloženo, ID " + id, StringComparison.Ordinal), id + ": the detail after the save " + view.StateText);
            Find<FluentButton>(view, "ArchivistBack").PerformClick();
        }
        Check(view.Catalog!.Origin == CatalogOrigin.Edited && evidence == Snapshot(Held(env)).Split('\n').Where(l => l.Contains(".source.json ", StringComparison.Ordinal) || l.Contains(".import-report.json ", StringComparison.Ordinal)).Aggregate((a, b) => a + b), "the evidence of the import changed");

        // Yes, no and unknown; a first click on an unknown mark says yes; a wrong number is refused right at the field.
        view.Pick("P000002"); view.StartEdit();
        var posted = Input<FluentComboBox>(session, "isPosted");
        Check(posted.Items.Cast<object>().Select(o => o.ToString()).SequenceEqual(["Není známo", "Ano", "Ne"]) && posted.SelectedIndex == 1, "posted");
        posted.SelectedIndex = 0; Check(view.Editor.Draft!.Flag("isPosted") == null && view.Editor.IsDirty, "unknown"); posted.SelectedIndex = 1; Check(!view.Editor.IsDirty, "back");
        var pages = Input<TextBox>(session, "documentDetails.pageCount");
        pages.Text = "tři";
        Check(!view.SaveDraft().Result && view.Editing && view.Editor.StatusText.StartsWith("Neuloženo, opravte", StringComparison.Ordinal) && Find<Label>(view.Editor, "ArchivistEdit.documentDetails.pageCount.note") is { Visible: true } note && note.Text.Contains("celé číslo", StringComparison.Ordinal) && pages.AccessibleDescription == note.Text
            && Find<Panel>(view.Editor, "ArchivistEditorFields") is var area && area.ClientRectangle.Contains(area.RectangleToClient(note.RectangleToScreen(note.ClientRectangle))) && pages.Focused, "a wrong number: " + view.Editor.StatusText);
        if (_screenshots != null) Capture(session.Shell, "ar05a-edit-problem");
        pages.Text = "4"; Check(!Find<Label>(view.Editor, "ArchivistEdit.documentDetails.pageCount.note").Visible, "the problem stays after a repair");
        Find<FluentButton>(view, "ArchivistSave").PerformClick(); session.Settle();
        Check((string?)Stored(env, "Sbírka")["catalog"]!["postcards"]![1]!["documentDetails"]!["pageCount"] == "4", "the repaired number");

        // Tags by the keyboard, by a suggestion, removed and as a text.
        view.Pick("P000004"); view.StartEdit();
        var tags = All(view.Editor).OfType<TagEditor>().Single();
        var add = Find<TextBox>(view.Editor, "ArchivistTagAdd");
        add.Text = "nam"; Check(tags.Offered.SequenceEqual(["náměstí"]), "suggested " + string.Join('|', tags.Offered));
        All(tags).OfType<FluentButton>().Single(b => Equals(b.Tag, "náměstí")).PerformClick(); Application.DoEvents();
        add.Text = "účet, Účet"; Key(add, Keys.Enter);
        Check(tags.Shown.SequenceEqual(["náměstí", "účet"]) && add.Text == "", "tags " + string.Join('|', tags.Shown));
        All(tags).OfType<FluentButton>().First(b => Equals(b.Tag, "náměstí")).PerformClick(); Application.DoEvents();
        Find<FluentButton>(view.Editor, "ArchivistTagMode").PerformClick();
        Find<TextBox>(view.Editor, "ArchivistTagText").Text = "účet, firma"; Find<FluentButton>(view.Editor, "ArchivistTagMode").PerformClick();
        add.Text = "nedopsaný"; Check(view.Editor.IsDirty, "typed tag");
        session.Await(view.SaveDraft());
        Check(Stored(env, "Sbírka")["catalog"]!["postcards"]![3]!["tags"]!.AsArray().Select(t => (string)t!).SequenceEqual(["účet", "firma", "nedopsaný"]), "stored tags");
    }

    private static void EditStrange()
    {
        using var env = new Env();
        using var session = new Session(env);
        session.Import(env.Copy("edge-cases.json"), "Okrajové");
        var view = session.View;
        foreach (string id in view.Selection.Results.Select(r => r.Id).ToArray())
        {
            var before = Stored(env, "Okrajové");
            view.Pick(id); view.StartEdit();
            Check(view.Editing && !view.Editor.IsDirty && view.Editor.Draft!.Id == id, id + ": opening is a change");
            var notes = Input<TextBox>(session, "notes");
            string text = notes.Text + "doplněno";
            notes.Text = text;
            session.Await(view.SaveDraft());
            var found = StrictJson.Differences(before, Stored(env, "Okrajové"));
            Check(!view.Editing && found.Count == 2 && found.All(d => d.Pointer.EndsWith("/notes", StringComparison.Ordinal) || d.Pointer.EndsWith("/updatedAt", StringComparison.Ordinal)), $"{id}: {view.NoticeText} {string.Join(' ', found.Select(d => d.Kind + d.Pointer))}");
        }
        // The unknown type is offered as it is and nothing replaces it by itself.
        view.Pick("P000011"); view.StartEdit();
        var type = Find<FluentComboBox>(view, "ArchivistEditType");
        Check(type.Text == "Neznámý typ „blueprint“" && type.Items.Count == 6 && !Input<Control>(session, "isPosted").Visible && Input<Control>(session, "title").Visible, "unknown type " + type.Text);
        session.Await(view.LeaveDraft());

        // Shapes that the form cannot show faithfully are described and kept.
        string file = CatalogFile(env, "Okrajové");
        var changed = Stored(env, "Okrajové");
        var record = changed["catalog"]!["postcards"]![0]!.AsObject();
        record["title"] = new JsonObject { ["cs"] = "x" }; record["city"] = "a\0b"; record["country"] = "dva\nřádky"; record["hasStamp"] = "true"; record["isPosted"] = "asi"; record["documentDetails"] = "text"; record["category"] = "interwar"; record["documentType"] = "letter";
        File.WriteAllBytes(file, StrictJson.Write(changed));
        session.Await(view.Reload());
        view.Pick((string)record["id"]!); view.StartEdit();
        foreach (string path in (string[])["title", "city", "country", "documentDetails.sender", "documentDetails.messageText", "documentDetails.envelopeIncluded"])
            Check(!(Input<Control>(session, path).Parent is FramedBox framed ? framed.Enabled : Input<Control>(session, path).Enabled) && Find<Label>(view.Editor, $"ArchivistEdit.{path}.note").Text.Contains("zachová se", StringComparison.Ordinal), path + " can be edited");
        Check(Input<FluentComboBox>(session, "isPosted").Text == "Uloženo: asi" && Input<FluentComboBox>(session, "category").Text == "Uloženo: interwar" && Input<CheckBox>(session, "hasStamp").CheckState == CheckState.Indeterminate && !view.Editor.IsDirty, "unusual values");
        if (_screenshots != null) Capture(session.Shell, "ar05a-edit-unusual");
        Input<FluentComboBox>(session, "isPosted").SelectedIndex = 1; Input<FluentComboBox>(session, "isPosted").SelectedIndex = 3; Check(!view.Editor.IsDirty, "the stored value chosen again");
        typeof(Control).GetMethod("OnClick", System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic)!.Invoke(Input<CheckBox>(session, "hasStamp"), [EventArgs.Empty]);
        Check(view.Editor.Draft!.Flag("hasStamp") == true, "the first click on an unknown mark");
        session.Await(view.SaveDraft());
        Check(Differences(changed, Stored(env, "Okrajové")) is "Changed:/catalog/postcards/0/hasStamp Changed:/catalog/postcards/0/updatedAt", Differences(changed, Stored(env, "Okrajové")));
    }

    private static void EditNew()
    {
        using var env = new Env();
        using (var session = new Session(env))
        {
            var view = session.View;
            session.Dialog<NameDialog>(dialog => { Find<TextBox>(dialog, "ArchivistNameBox").Text = "Nový"; Find<FluentButton>(dialog, "ArchivistNameOk").PerformClick(); });
            session.Await(view.CreateNew());
            Check(view.Detail.Visible && view.Detail.Report.ToString().Contains("Nový záznam", StringComparison.Ordinal) && !Find<FluentButton>(view, "ArchivistEditRecord").Enabled, "an empty catalogue");
            string before = Snapshot(env.Module);
            // Leaving an untouched form asks nothing, Esc over a filled one asks, and none of it writes or uses up an ID.
            Find<FluentButton>(view, "ArchivistCreate").PerformClick(); Application.DoEvents();
            Check(view.Editing && view.Editor.Draft!.IsNew && Input<TextBox>(session, "title").Focused && Find<Label>(view.Editor, "ArchivistEditorId").Text.Contains("až při uložení", StringComparison.Ordinal), "the form of a new record");
            var asked = Answer(session, "Stay");
            Command(session, Keys.Escape); Check(!view.Editing && asked() == 0, "Esc over an untouched form");
            Command(session, Keys.Control | Keys.N); Input<TextBox>(session, "title").Text = "Zahozený";
            Command(session, Keys.Escape); Check(view.Editing && asked() == 1 && Input<TextBox>(session, "title").Text == "Zahozený", "stay");
            asked = Answer(session, "Discard"); Command(session, Keys.Escape); Check(!view.Editing && asked() == 1 && before == Snapshot(env.Module), "discard wrote something");

            string[] names = ["Pohlednice", "Korespondenční lístek", "Fotografie", "Faktura", "Dopis"];
            foreach (string name in names)
            {
                Command(session, Keys.Control | Keys.N);
                var type = Find<FluentComboBox>(view, "ArchivistEditType");
                type.SelectedIndex = type.Items.Cast<object>().ToList().FindIndex(o => o.ToString() == name);
                Input<TextBox>(session, "title").Text = name; Input<TextBox>(session, "city").Text = "Brno";
                Find<FluentButton>(view, "ArchivistSave").PerformClick(); session.Settle();
                Check(!view.Editing && view.StateText.Contains("nový záznam uložen, ID P00000" + (Array.IndexOf(names, name) + 1), StringComparison.Ordinal) && view.Detail.Report.ToString().StartsWith(name, StringComparison.Ordinal) && view.Selection.Results.Count == Array.IndexOf(names, name) + 1, name + ": " + view.StateText + view.NoticeText);
            }
            // Filters that hide the new record: it is said, and its detail is shown anyway.
            Filter(session, "Type", "Faktura");
            Command(session, Keys.Control | Keys.N); Input<TextBox>(session, "title").Text = "Skrytý";
            session.Await(view.SaveDraft());
            Check(view.Selection.Results.Count == 1 && view.NoticeText?.Contains("neodpovídá", StringComparison.Ordinal) == true && view.Detail.Report.ToString().StartsWith("Skrytý", StringComparison.Ordinal), "hidden by the filter: " + view.NoticeText);
            view.StartEdit(); Check(view.Editor.Draft?.Id == "P000006", "editing the hidden record"); session.Await(view.LeaveDraft());
            view.Pick("P000004"); Check(view.Detail.Report.ToString().StartsWith("Faktura", StringComparison.Ordinal), "back in the gallery");
        }
        using (var session = new Session(env))
            Check(session.View.Selection.Results.Select(r => r.Item.Title).SequenceEqual(["Pohlednice", "Korespondenční lístek", "Fotografie", "Faktura", "Dopis", "Skrytý"]) && session.View.Catalog!.Catalog.NextId() == "P000007", "after the restart");
    }

    private static void EditUnsaved()
    {
        using var env = new Env();
        var session = new Session(env);
        try
        {
            session.Import(env.Copy("typical.json"), "Sbírka");
            var view = session.View;
            var start = Stored(env, "Sbírka");
            void Type(string text) { if (!view.Editing) { view.Pick("P000001"); view.StartEdit(); } Input<TextBox>(session, "notes").Text = text; }
            string Notes() => (string)Stored(env, "Sbírka")["catalog"]!["postcards"]![0]!["notes"]!;

            // Another record: stay, discard, save. Ctrl and Shift only select and leave the form alone.
            Type("a");
            var asked = Answer(session, "Stay"); view.Pick("P000003"); Application.DoEvents(); Check(asked() == 1 && view.Editing && view.Selection.Current == "P000001", "stay with the record");
            view.Pick("P000003", toggle: true); view.Pick("P000005", range: true); Check(asked() == 1 && view.Editing && view.Selection.Current == "P000001" && view.Selection.Count == 3, "selecting while editing");
            asked = Answer(session, "Discard"); view.Pick("P000003"); Application.DoEvents(); Check(asked() == 1 && !view.Editing && view.Selection.Current == "P000003" && Differences(start, Stored(env, "Sbírka")) == "", "discard");
            Type("b"); asked = Answer(session, "Save"); view.Pick("P000003"); Application.DoEvents(); session.Settle(); Check(asked() == 1 && !view.Editing && view.Selection.Current == "P000003" && Notes() == "b", "save and go on");
            // Search and filters do not touch the draft.
            Type("c"); asked = Answer(session, "Stay"); view.Ask(view.Query with { Search = "faktura" }); Answered(session); Check(asked() == 0 && view.Editing && view.Editor.IsDirty && Input<TextBox>(session, "notes").Text == "c", "a search"); view.Ask(view.Query.Reset()); Answered(session);
            // Everything that replaces the catalogue asks first.
            foreach (var (what, run) in new (string, Action)[]
            {
                ("reload", () => session.Await(view.Reload())), ("open", () => session.Await(view.OpenOther())), ("new catalogue", () => session.Await(view.CreateNew())), ("import", view.ImportFile), ("new record", () => session.Await(view.StartNew()))
            })
            {
                asked = Answer(session, "Stay"); run(); Application.DoEvents();
                Check(asked() == 1 && view.Editing && view.Catalog!.Name == "Sbírka" && Input<TextBox>(session, "notes").Text == "c", what + " lost the draft");
            }
            view.Navigate(true); Check(!view.Editor.Visible, "diagnostics"); view.Navigate(false); Check(view.Editor.Visible && view.Editor.IsDirty, "the draft after the diagnostics");
            session.Shell.SetTheme(HubTheme.Light); session.Shell.SetTheme(HubTheme.Dark); Check(Input<TextBox>(session, "notes").Text == "c" && view.Editor.IsDirty, "the theme");
            // The tab and the whole application.
            asked = Answer(session, "Stay");
            // The Shell asks the module like this; its own message about the refusal would wait for a person.
            var closing = view.PrepareCloseAsync();
            Pump(() => closing.IsCompleted); Check(asked() == 1 && closing.Result == "Heritage má rozepsaný záznam." && !view.IsDisposed && view.Editing, "closing the tab");
            session.Shell.Close(); Pump(() => asked() == 2); Application.DoEvents();
            Check(!session.Shell.IsDisposed && session.Shell.Visible && session.Shell.Enabled && view.Editing && view.Editor.IsDirty, "closing the application");
            asked = Answer(session, "Save"); session.Shell.Close(); Pump(() => session.Shell.IsDisposed);
            Check(asked() == 1 && Notes() == "c", "saved by the question at the end");
        }
        finally { session.Dispose(); }
    }

    private static void EditFailures()
    {
        using var env = new Env();
        using var session = new Session(env);
        session.Import(env.Copy("typical.json"), "Sbírka");
        var view = session.View;
        string before = Snapshot(Held(env));
        void Same(string what) => Check(before == Snapshot(Held(env)) && view.Editing && view.Editor.IsDirty && Input<TextBox>(session, "notes").Text == "koncept" && Input<TextBox>(session, "notes").Enabled && view.Selection.Results.Count == 6 && view.Detail.Report.ToString().Contains("První řádek", StringComparison.Ordinal), what + ": " + view.NoticeText);
        view.Pick("P000001"); view.StartEdit(); Input<TextBox>(session, "notes").Text = "koncept";
        foreach (var (what, hooks, message) in new (string, OutputHooks, string)[]
        {
            ("no space", new(FreeSpace: _ => 10), "míst"), ("a failing disk", new(Step: (step, _) => { if (step == "save") throw new IOException("simulovaná chyba"); }), "nepodařilo uložit")
        })
        {
            view.Store.Hooks = hooks;
            session.Await(view.SaveDraft());
            Same(what); Check(view.NoticeText!.Contains(message, StringComparison.Ordinal) && view.Editor.StatusText.StartsWith("Neuloženo", StringComparison.Ordinal), $"{what}: {view.NoticeText} {view.Editor.StatusText}");
        }
        // Cancelled from the Shell before the write.
        using (var reached = new ManualResetEventSlim()) using (var go = new ManualResetEventSlim())
        {
            view.Store.Hooks = new(Step: (step, _) => { if (step == "staged") { reached.Set(); go.Wait(10_000); } });
            var saving = view.SaveDraft();
            Pump(() => reached.IsSet);
            Check(!Input<TextBox>(session, "notes").Enabled && view.CloseRefusal != null && view.Editor.StatusText == "Ukládám…", "the form is not locked while saving");
            Pump(() => Find<FluentButton>(view, "ArchivistStop").Visible);
            Find<FluentButton>(view, "ArchivistStop").PerformClick(); go.Set();
            session.Await(saving); Same("cancelled"); Check(!saving.Result && view.NoticeText!.Contains("zrušena", StringComparison.Ordinal), view.NoticeText!);
        }
        view.Store.Hooks = null;
        // Somebody else wrote meanwhile: the save is blocked, the draft stays and the newer file too.
        var other = new CatalogStore(env.Module); var theirs = other.Open("Sbírka"); theirs.Catalog.Items.ElementAt(2).Set("title", "Odjinud"); other.Save(theirs);
        before = Snapshot(Held(env));
        session.Await(view.SaveDraft());
        Same("outside change"); Check(view.NoticeText!.Contains("změnily mimo", StringComparison.Ordinal) && Find<Control>(view, "ArchivistReload").Visible, view.NoticeText!);
        if (_screenshots != null) Capture(session.Shell, "ar05a-conflict");
        var asked = Answer(session, "Discard"); Find<FluentButton>(view, "ArchivistReload").PerformClick(); session.Settle();
        Check(asked() == 1 && !view.Editing && view.Catalog!.Catalog.Items.Any(i => i.Title == "Odjinud") && view.Selection.Current == "P000001", "reload after the conflict");
        // The same record deleted by the other one while its copy is edited here.
        view.StartEdit(); Input<TextBox>(session, "notes").Text = "koncept"; session.Await(view.SaveDraft());
        Check(!view.Editing && (string?)Stored(env, "Sbírka")["catalog"]!["postcards"]![0]!["notes"] == "koncept" && (string?)Stored(env, "Sbírka")["catalog"]!["postcards"]![2]!["title"] == "Odjinud", "both changes are kept");
    }

    private static void DeleteRecords()
    {
        using var env = new Env();
        using (var session = new Session(env))
        {
            session.Import(env.Copy("typical.json"), "Sbírka");
            var view = session.View;
            string before = Snapshot(Held(env)), shown = "";
            void Question(bool yes) => session.Dialog<DeleteDialog>(dialog =>
            {
                shown = string.Join('\n', All(dialog).OfType<Label>().Select(l => l.Text));
                Check(ReferenceEquals(dialog.AcceptButton, Find<FluentButton>(dialog, "ArchivistDeleteCancel")), "Enter deletes");
                if (_screenshots != null && !yes) Capture(dialog, "ar05a-delete");
                Find<FluentButton>(dialog, yes ? "ArchivistDeleteOk" : "ArchivistDeleteCancel").PerformClick();
            });
            // The question names the record, its collection and cover; a refusal changes nothing.
            view.Pick("P000007"); Question(yes: false);
            Find<FluentButton>(view, "ArchivistDeleteRecordButton").PerformClick(); session.Settle();
            foreach (string text in (string[])["P000007", "Zmizí z 1 kolekce: „Vzorov“", "Bez titulního záznamu zůstane: „Vzorov“", "Soubory obrázků"]) Check(shown.Contains(text, StringComparison.Ordinal), text + " is not in: " + shown);
            Check(before == Snapshot(Held(env)) && view.Selection.Results.Count == 6, "a refused deletion");
            // Deleted: the neighbour takes over, the selection, counts and filters follow.
            view.Pick("P000004"); view.Pick("P000005", toggle: true); Question(yes: true);
            view.Gallery.Focus(); Key(view.Gallery, Keys.Delete); session.Settle();
            Check(view.Selection is { Count: 1, Current: "P000007" } && view.Selection.Contains("P000004") && view.FoundText == "5 záznamů" && view.StateText.Contains("smazán záznam P000005", StringComparison.Ordinal) && view.Detail.Report.ToString().Contains("P000007", StringComparison.Ordinal), $"after the deletion {view.Selection.Current} {view.Selection.Count} {view.FoundText}");
            view.Store.Hooks = new(Step: (step, _) => { if (step == "save") throw new IOException("simulovaná chyba"); });
            session.Await(view.DeleteShown()); Check(view.Selection.Results.Count == 5 && view.NoticeText!.Contains("nepodařilo uložit", StringComparison.Ordinal) && view.Catalog!.Catalog.Collections[0]!["postcardIds"]!.AsArray().Count == 2, "a failed deletion");
            view.Store.Hooks = null;
            session.Await(view.DeleteShown());
            Check(view.Selection.Current == "P000004" && view.Catalog!.Catalog.Collections[0]!["postcardIds"]!.ToJsonString() == "[\"P000001\"]" && view.Catalog.Catalog.Collections[0]!["coverPostcardId"] == null, "collection and cover");
            // The last record of a filter: nothing found, not another catalogue.
            Filter(session, "Type", "Faktura"); session.Await(view.DeleteShown());
            Check(view.Selection.Results.Count == 0 && view.Selection.Current == null && view.FoundText == "Odpovídá 0 z 3" && !Find<FluentButton>(view, "ArchivistDeleteRecordButton").Enabled && view.Query.Type == "invoice", "the last one of the filter");
            view.Navigate(true); Check(view.Diagnostics.Report.ToString().Contains("Smazáno zde: 3 záznamy", StringComparison.Ordinal), "diagnostics");
        }
        using (var session = new Session(env))
        {
            Check(session.View.Selection.Results.Select(r => r.Id).SequenceEqual(["P000001", "P000002", "P000003"]), "after the restart");
            // An undecided link: said before, left alone after.
            session.Import(env.Copy("edge-cases.json"), "Okrajové");
            var view = session.View;
            string id = view.Selection.Results.First(r => r.UncertainCollections.Count > 0).Id, shown = "";
            string links = view.Catalog!.Catalog.Collections.Select(c => c!["postcardIds"]!.ToJsonString()).Aggregate((a, b) => a + b);
            session.Dialog<DeleteDialog>(dialog => { shown = string.Join('\n', All(dialog).OfType<Label>().Select(l => l.Text)); Find<FluentButton>(dialog, "ArchivistDeleteOk").PerformClick(); });
            view.Pick(id); session.Await(view.DeleteShown());
            Check(shown.Contains("konflikt", StringComparison.Ordinal) && view.Catalog.Catalog.Items.All(i => i.Id != id) && view.Diagnostics.Report.ToString().Contains("(smazaný)", StringComparison.Ordinal), "undecided: " + shown);
            Check(view.Catalog.Catalog.Collections.Select(c => c!["postcardIds"]!.AsArray().Count).Sum() <= links.Count(c => c == ',') + 2, "links");
        }
    }
}
