using RadimHub.Archivist;
using RadimHub.Contracts;
using RadimHub.Controls;
using RadimHub.Modules.Archivist.UI;

/// <summary>AR-05B: collections, the Wishlist, bulk changes over pages, tags, places and parts, driven through the real controls.</summary>
internal static partial class ArchivistTests
{
    private static void Press(Control root, string name)
    {
        var button = Find<FluentButton>(root, name);
        Check(button.Visible && button.Enabled, name + " cannot be pressed");
        button.PerformClick();
        Application.DoEvents();
    }

    private static void Row(ManagerView page, string first)
    {
        var list = Find<ListBox>(page, page.Name + "List");
        list.SelectedItem = page.Shown.FirstOrDefault(r => r.First == first) ?? throw new InvalidOperationException($"{first} is not among {string.Join(" | ", page.Shown.Select(r => r.First))}");
        Application.DoEvents();
    }

    private static string Rows(ManagerView page) => string.Join(" | ", page.Shown.Select(r => $"{r.First}: {r.Second}"));
    private static string Told(ReportView view) => view.Report.ToString();
    private static string Told(ArchivistWorkspace view) => view.DetailReport.ToString();
    private static void Menu(ModuleMenu menu, string name) { var item = menu.Items.OfType<ToolStripMenuItem>().Single(i => i.Name == name); Check(item.Enabled, name + " is not offered"); item.PerformClick(); Application.DoEvents(); }

    /// <summary>The dialogs that come one after another, each with its own answer. A dialog that nobody expected fails the test.</summary>
    private static Func<string> Answers(Session session, params (Type Type, Action<Form> Drive)[] answers)
    {
        int at = 0;
        string shown = "";
        session.Dialog<Form>(dialog =>
        {
            Check(at < answers.Length && answers[at].Type == dialog.GetType(), $"unexpected dialog {dialog.GetType().Name}, number {at + 1}");
            shown += string.Join('\n', All(dialog).OfType<Label>().Select(l => l.Text)) + "\n";
            answers[at++].Drive(dialog);
        });
        return () => { Check(at == answers.Length, $"{at} dialogs of {answers.Length}"); return shown; };
    }

    private static (Type, Action<Form>) On<T>(Action<T> drive) where T : Form => (typeof(T), form => drive((T)form));
    private static (Type, Action<Form>) Yes => On<ConfirmDialog>(d => Press(d, "ArchivistConfirmOk"));
    private static (Type, Action<Form>) No => On<ConfirmDialog>(d => Press(d, "ArchivistConfirmCancel"));
    private static (Type, Action<Form>) Named(string name, string description = "") => On<CollectionDialog>(d =>
    {
        Find<TextBox>(d, "ArchivistCollectionName").Text = name;
        Find<TextBox>(d, "ArchivistCollectionDescription").Text = description;
        Press(d, "ArchivistCollectionOk");
    });
    private static (Type, Action<Form>) PickWhere(Func<CollectionInfo?, bool> which) => On<PickCollectionDialog>(d =>
    {
        var list = Find<ListBox>(d, "ArchivistPickList");
        list.SelectedItem = list.Items.Cast<PickCollectionDialog.Choice>().Single(c => which(c.Collection));
        Press(d, "ArchivistPickOk");
    });
    private static (Type, Action<Form>) Pick(string? collection) => PickWhere(c => c?.Name == collection);

    private static void Bulk(BulkDialog dialog, string path, string text) => Find<TextBox>(dialog, "ArchivistBulk." + path).Text = text;
    private static void Preview(BulkDialog dialog) { Press(dialog, "ArchivistBulkNext"); Pump(() => !dialog.Working); }
    private static string Catalogs(Env env) => Snapshot(Held(env));
    private static CollectionInfo Named(ArchivistWorkspace view, string name) => view.Catalog!.Catalog.DescribeCollections().Single(c => c.Name == name);
    private static string Members(ArchivistWorkspace view, string name) => string.Join(',', Named(view, name).Members);
    private static OutputHooks FailingDisk => new(Step: (step, _) => { if (step == "save") throw new IOException("simulovaná chyba"); });

    private static void CollectionsWork()
    {
        using var env = new Env();
        using (var session = new Session(env))
        {
            session.Import(env.Copy("typical.json"), "Sbírka");
            var view = session.View;
            var page = view.CollectionPage;
            Find<ModuleNavigationItem>(view, "ArchivistNavCollections").PerformClick();
            Check(page.Visible && !view.Gallery.Visible && !Find<Control>(view, "ArchivistSearch").Visible && !Find<Control>(view, "ArchivistCreate").Visible && Rows(page) == "Vzorov: S0001 · 2 záznamy | Prázdná: S0003 · 0 záznamů", Rows(page));
            Check(Told(page.Detail).Contains("Hledaná pohlednice", StringComparison.Ordinal) && Told(page.Detail).Contains("Ruční pořadí", StringComparison.Ordinal), Told(page.Detail));
            // New, with diacritics.
            var asked = Answers(session, Named("Žluťoučké město", "Řádek jedna\r\nřádek dva"));
            Press(view, "ArchivistCollectionNew"); session.Settle(); asked();
            Check(page.Selected!.First == "Žluťoučké město" && page.Selected.Second == "S0004 · 0 záznamů" && view.StateText.Contains("nová kolekce", StringComparison.Ordinal), Rows(page));
            var search = Find<TextBox>(page, "ArchivistCollectionsSearch");
            search.Text = "ZLUTOUCKE"; Application.DoEvents(); Check(page.Shown.Count() == 1, "search");
            search.Text = "nic takového"; Application.DoEvents();
            Check(!page.Shown.Any() && Told(page.Detail).StartsWith("Nic nenalezeno", StringComparison.Ordinal) && !Find<CollectionPortfolio>(page, "CollectionPortfolio").Controls.OfType<Button>().Any(), "nothing found");
            Key(search, Keys.Escape); Check(page.Shown.Count() == 3, "Esc");
            void CollectionAction(string action)
            {
                using var menu = view.BuildCollectionMenu((CollectionInfo)page.Selected!.Item);
                Menu(menu, action);
            }
            Row(page, "Žluťoučké město");
            asked = Answers(session, Named("Žluté město", "Popis")); CollectionAction("EditCollection"); session.Settle(); asked();
            Check(page.Selected!.First == "Žluté město" && Told(page.Detail).Contains("Popis: Popis", StringComparison.Ordinal), "edited " + Told(page.Detail));
            // The same values and a closed dialog write nothing.
            string before = Catalogs(env);
            asked = Answers(session, Named("Žluté město", "Popis")); CollectionAction("EditCollection"); session.Settle(); asked();
            asked = Answers(session, On<CollectionDialog>(_ => { })); Press(view, "ArchivistCollectionNew"); session.Settle(); asked();
            Check(before == Catalogs(env), "no change was written");

            // Members from the gallery: the choice says what it would do; nothing already there is added twice.
            view.Navigate(false);
            view.Pick("P000001"); view.Pick("P000003", toggle: true);
            string offered = "";
            asked = Answers(session, On<PickCollectionDialog>(d => offered = string.Join('|', Find<ListBox>(d, "ArchivistPickList").Items.Cast<PickCollectionDialog.Choice>().Select(c => c.Effect))));
            Menu(view.BuildBatchMenu(), "ArchivistBatchCollect"); session.Settle(); asked();
            Check(offered == "Přidá 1 záznam, už obsahuje 1|Přidá 2 záznamy|Přidá 2 záznamy|Založí kolekci a přidá do ní 2 záznamy", offered);
            asked = Answers(session, Pick("Vzorov")); session.Await(view.CollectSelected()); asked();
            Check(Members(view, "Vzorov") == "P000007,P000001,P000003" && view.NoticeText!.Contains("přibylo: 1 záznam", StringComparison.Ordinal) && view.Selection.Count == 2, "added " + view.NoticeText);
            Check(Told(view).Contains("S0001: Vzorov", StringComparison.Ordinal), "membership in the detail " + Told(view));
            asked = Answers(session, Pick(null), Named("Nová z výběru")); session.Await(view.CollectSelected()); asked();
            Check(Members(view, "Nová z výběru") == "P000001,P000003", "a new one with its members");
            // Cover: only one selected confirmed member.
            Check(!view.BuildBatchMenu().Items.OfType<ToolStripMenuItem>().Single(i => i.Name == "ArchivistBatchCover").Enabled, "a cover of two records");
            view.Pick("P000003"); asked = Answers(session, Pick("Vzorov")); Menu(view.BuildBatchMenu(), "ArchivistBatchCover"); session.Settle(); asked();
            Check(Named(view, "Vzorov").Cover == "P000003" && Told(view).Contains("titulní záznam", StringComparison.Ordinal), "cover");
            // Removing says that the cover goes too; a refusal keeps everything.
            before = Catalogs(env);
            asked = Answers(session, Pick("Vzorov"), No); session.Await(view.UncollectSelected());
            Check(asked().Contains("titulní záznam", StringComparison.Ordinal) && before == Catalogs(env), "refused removing");
            asked = Answers(session, Pick("Vzorov"), Yes); session.Await(view.UncollectSelected()); asked();
            Check(Members(view, "Vzorov") == "P000007,P000001" && Named(view, "Vzorov").Cover == null && view.Catalog!.Catalog.Items.Count() == 6, "removed");

            // From the collection to its records and, after deleting it, back to a question without it.
            view.Navigate(ArchivistWorkspace.Place.Collections); Row(page, "Vzorov"); CollectionAction("OpenCollection"); Answered(session);
            Check(view.Shown == ArchivistWorkspace.Place.Catalog && view.Selection.Results.Count == 2 && Find<Label>(view, "ArchivistTitle").Text.Contains("Vzorov", StringComparison.Ordinal) && view.Selection.Results[0].Id == "P000007", "records of the collection " + Chips(view));
            view.Navigate(ArchivistWorkspace.Place.Collections); Row(page, "Vzorov");
            view.Store.Hooks = FailingDisk;
            before = Catalogs(env);
            asked = Answers(session, Yes); CollectionAction("DeleteCollection"); session.Settle();
            Check(asked().Contains("Členství v ní ztratí 2 záznamy", StringComparison.Ordinal) && before == Catalogs(env) && page.Shown.Any(r => r.First == "Vzorov") && view.NoticeText!.Contains("nepodařilo uložit", StringComparison.Ordinal), "a failed deletion " + view.NoticeText);
            view.Store.Hooks = null;
            asked = Answers(session, On<ConfirmDialog>(d => { Check(ReferenceEquals(d.AcceptButton, Find<FluentButton>(d, "ArchivistConfirmCancel")), "Enter deletes"); Press(d, "ArchivistConfirmOk"); }));
            CollectionAction("DeleteCollection"); session.Settle(); asked();
            Check(page.Shown.All(r => r.First != "Vzorov") && page.Selected != null && view.Query.Active.Count == 0 && view.Selection.Results.Count == 6, "deleted " + Chips(view));
        }
        using (var session = new Session(env))
        {
            string found = string.Join('|', session.View.Catalog!.Catalog.DescribeCollections().Select(c => $"{c.Code} {c.Name} {c.Members.Count}"));
            Check(found == "S0003 Prázdná 0|S0004 Žluté město 0|S0005 Nová z výběru 2" && session.View.Selection.Results.Count == 6, "after the restart " + found);
        }
    }

    private static void CollectionsUndecided()
    {
        using var env = new Env();
        using var session = new Session(env);
        session.Import(env.Copy("edge-cases.json"), "Okrajové");
        var view = session.View;
        var before = Stored(env, "Okrajové");
        CollectionInfo Now(string id) => view.Catalog!.Catalog.DescribeCollections().Single(c => c.Id == id);
        var undecided = view.Catalog!.Catalog.DescribeCollections().First(c => c.Undecided > 0 && !c.Fixed);
        view.Navigate(ArchivistWorkspace.Place.Collections);
        var page = view.CollectionPage;
        Find<ListBox>(page, "ArchivistCollectionsList").SelectedItem = page.Shown.Single(r => r.Key == undecided.Id); Application.DoEvents();
        Check(page.Selected!.Second.Contains("nerozhodnuto", StringComparison.Ordinal) && Told(page.Detail).Contains("žádná úprava ji nepřepíše", StringComparison.Ordinal), Told(page.Detail));
        // All records into it: no undecided link changes its value, candidates or state.
        view.Navigate(false); view.Gallery.Focus(); Key(view.Gallery, Keys.Control | Keys.A);
        var asked = Answers(session, PickWhere(c => c?.Id == undecided.Id));
        session.Await(view.CollectSelected()); asked();
        var now = Now(undecided.Id);
        Check(now.Undecided == undecided.Undecided && now.Members.Count > undecided.Members.Count && undecided.Members.SequenceEqual(now.Members.Take(undecided.Members.Count)), $"members {undecided.Members.Count} → {now.Members.Count}, {view.NoticeText}");
        string changed = Differences(before["conflicts"]!, Stored(env, "Okrajové")["conflicts"]!);
        Check(new[] { "/state", "/value", "/candidates", "/owner" }.All(f => !changed.Contains(f, StringComparison.Ordinal)), "conflicts " + changed);
        var cover = view.Catalog.Catalog.DescribeCollections().FirstOrDefault(c => c is { CoverUndecided: true, Members.Count: > 0 });
        Check(cover != null, "the fixture has no undecided cover");
        view.Pick(cover!.Members[0]);
        string files = Catalogs(env);
        asked = Answers(session, PickWhere(c => c?.Id == cover.Id), No); session.Await(view.CoverSelected());
        Check(asked().Contains("rozhodne", StringComparison.Ordinal) && files == Catalogs(env), "an undecided cover was overwritten without a decision");
        asked = Answers(session, PickWhere(c => c?.Id == cover.Id), Yes); session.Await(view.CoverSelected()); asked();
        Check(Now(cover.Id) is { CoverUndecided: false } done && done.Cover == cover.Members[0], "decided cover");
    }

    private static void WishlistWork()
    {
        using var env = new Env();
        using (var session = new Session(env))
        {
            session.Import(env.Copy("typical.json"), "Sbírka");
            var view = session.View;
            ModuleNavigationItem wishlist = Find<ModuleNavigationItem>(view, "ArchivistNavWishlist"), all = Find<ModuleNavigationItem>(view, "ArchivistNavCatalog");
            view.Pick("P000001"); Check(!Find<Control>(view, "ArchivistAcquired").Visible && !Offers(view, "ProfileSource"), "commands of a record that is not wanted");
            view.Navigate(true); wishlist.PerformClick(); Answered(session);
            Check(view.Gallery.Visible && wishlist.IsSelected && !all.IsSelected && view.Selection.Results.Select(r => r.Id).SequenceEqual(["P000007"]) && view.Selection.Current == "P000007", "the Wishlist");
            Uri? opened = null; view.OpenLink = link => opened = link;
            Key(view.Gallery, Keys.Enter);
            Menu(view.BuildRecordMenu()!, "ProfileSource"); Check(opened?.AbsoluteUri == "https://example.org/nabidka?id=1&x=2", "source " + opened);
            // The fields in the form; an address that is no web page is stored but never opened.
            view.StartEdit();
            Check(Input<CheckBox>(session, "wishlist").Checked && Input<TextBox>(session, "wishlistSourceUrl").Text.StartsWith("https://", StringComparison.Ordinal), "fields");
            Input<TextBox>(session, "wishlistNote").Text = "Žádaná cena 120 Kč"; Input<TextBox>(session, "wishlistSourceUrl").Text = "file:///C:/Windows/notepad.exe";
            session.Await(view.SaveDraft());
            Check(!Offers(view, "ProfileSource") && ArchivistWorkspace.SourceOf(view.Selection.Results[0].Item) == null && Told(view).Contains("Žádaná cena 120 Kč", StringComparison.Ordinal), "a local address is offered to open");
            var before = Stored(env, "Sbírka");
            Press(view, "ArchivistAcquired"); session.Settle();
            string changes = string.Join(' ', Differences(before, Stored(env, "Sbírka")).Split(' ').Where(d => !d.EndsWith("/updatedAt", StringComparison.Ordinal)));
            Check(changes == "Changed:/catalog/postcards/5/wishlist", changes);
            Check(view.Selection.Results.Count == 0 && view.NoticeText!.Contains("Poznámka a zdroj zůstaly", StringComparison.Ordinal), "acquired " + view.NoticeText);
            all.PerformClick(); Answered(session);
            Check(view.Query.Wanted == null && view.Selection.Results.Count == 6 && all.IsSelected, "back to the catalogue");
            view.Pick("P000007"); Check(Told(view).Contains("Žádaná cena", StringComparison.Ordinal), "the note after acquiring");
            // Several at once; what is already there is counted and stays.
            view.Pick("P000001"); view.Pick("P000002", toggle: true);
            var asked = Answers(session, Yes); session.Await(view.WantSelected(true)); asked();
            view.Pick("P000001"); view.Pick("P000002", toggle: true); view.Pick("P000003", toggle: true);
            asked = Answers(session, No); session.Await(view.WantSelected(true)); Check(asked().Contains("přibude 1 záznam", StringComparison.Ordinal), "counts");
            asked = Answers(session, Yes); session.Await(view.WantSelected(false)); Check(asked().Contains("zmizí 2 záznamy", StringComparison.Ordinal), "acquired together");
            session.Await(view.WantSelected(false)); Check(view.NoticeText!.StartsWith("Žádný z vybraných", StringComparison.Ordinal), "nothing to do " + view.NoticeText);
            asked = Answers(session, Yes); session.Await(view.WantSelected(true)); asked();
        }
        using (var session = new Session(env)) { session.View.ShowWishlist(); Answered(session); Check(session.View.Selection.Results.Select(r => r.Id).SequenceEqual(["P000001", "P000002", "P000003"]), "after the restart"); }
    }

    private static void BulkWork()
    {
        using var env = new Env();
        string preview = "";
        (Type, Action<Form>) Run(Action<BulkDialog> fill) => On<BulkDialog>(d => { fill(d); Preview(d); preview = d.Preview.ToString(); Press(d, "ArchivistBulkNext"); });
        using (var session = new Session(env))
        {
            session.Import(Many(env, 650), "Mnoho");
            var view = session.View;
            // The page, the whole result and the selected ones are told apart.
            Press(view, "ArchivistSelectPage");
            Check(view.Selection.Count == 300 && !Find<Control>(view, "ArchivistSelectPage").Visible && Find<FluentButton>(view, "ArchivistSelectAll").Text == "Vybrat vše (650)", "one page " + view.Selection.Count);
            Press(view, "ArchivistNextPage");
            Check(Find<Label>(view, "ArchivistSelected").Text == "Vybráno: 300, z toho mimo tuto stránku 300", Find<Label>(view, "ArchivistSelected").Text);
            Press(view, "ArchivistClearSelection");
            view.Pick("P000010"); view.Pick("P000011", toggle: true); view.Pick("P000640", toggle: true);
            string files = Catalogs(env);
            var before = Stored(env, "Mnoho");
            // Preview and cancel, also after going back.
            var asked = Answers(session, On<BulkDialog>(d =>
            {
                var next = Find<FluentButton>(d, "ArchivistBulkNext");
                Check(!next.Enabled, "an empty change");
                Bulk(d, "city", "Úžice"); Bulk(d, "+", "nový, štítek 2"); Find<CheckBox>(d, "ArchivistBulkOnlyEmpty").Checked = true;
                Preview(d); preview = d.Preview.ToString();
                Check(d.Plan != null && next.Text == "Změnit záznamy" && !next.Focused, "preview");
                Press(d, "ArchivistBulkBack"); Check(d.Plan == null && Find<TextBox>(d, "ArchivistBulk.city").Text == "Úžice", "back");
                Preview(d); Press(d, "ArchivistBulkCancel");
            }));
            session.Await(view.EditSelected());
            Check(asked().Contains("Vybráno: 3, z toho mimo tuto stránku 2", StringComparison.Ordinal), "scope");
            Check(preview.Contains("Změní se 3 záznamy z 3", StringComparison.Ordinal) && preview.Contains("Město: 2 záznamy", StringComparison.Ordinal) && files == Catalogs(env), "cancelled: " + preview);
            // No half of a batch: a failing disk, no space, a cancellation.
            foreach (var hooks in new OutputHooks[] { FailingDisk, new(FreeSpace: _ => 10) })
            {
                view.Store.Hooks = hooks; asked = Answers(session, Run(d => Bulk(d, "city", "Úžice"))); session.Await(view.EditSelected()); asked();
                Check(files == Catalogs(env) && view.Selection.Count == 3 && view.Catalog!.Catalog.Items.All(i => i.Text("city") != "Úžice") && view.NoticeText != null, "a failed batch " + view.NoticeText);
            }
            using (var reached = new ManualResetEventSlim()) using (var go = new ManualResetEventSlim())
            {
                view.Store.Hooks = new(Step: (step, _) => { if (step == "staged") { reached.Set(); go.Wait(10_000); } });
                asked = Answers(session, Run(d => Bulk(d, "city", "Úžice"))); var working = view.EditSelected();
                Pump(() => reached.IsSet); Check(!Find<FluentButton>(view, "ArchivistBatch").Enabled, "another batch meanwhile");
                Pump(() => Find<FluentButton>(view, "ArchivistStop").Visible); Press(view, "ArchivistStop"); go.Set();
                session.Await(working); Check(files == Catalogs(env) && view.NoticeText!.Contains("zrušena", StringComparison.Ordinal), "cancelled batch " + view.NoticeText);
            }
            view.Store.Hooks = null;
            // Written: exactly the selected records; the selection stays and the filters know the new values.
            asked = Answers(session, Run(d => { Bulk(d, "city", "Úžice"); Bulk(d, "+", "společný"); Bulk(d, "-", "štítek 3"); })); session.Await(view.EditSelected()); asked();
            string[] touched = [.. Differences(before, Stored(env, "Mnoho")).Split(' ').Select(d => d.Split("/postcards/")[1].Split('/')[0]).Distinct().Order(StringComparer.Ordinal)];
            Check(touched.SequenceEqual(["10", "639", "9"]) && view.Selection.Count == 3 && view.NoticeText!.Contains("změněno: 3 záznamy", StringComparison.Ordinal), string.Join(' ', touched) + view.NoticeText);
            Check(view.Catalog!.Catalog.Items.ElementAt(10).Tags.SequenceEqual(["společný"]), "tags");
            Filter(session, "City", "Úžice"); Check(view.Selection.Results.Count == 3 && view.Selection.Count == 3, "the new city in the filter");
            // What leaves the filter leaves also the selection, and it is said.
            asked = Answers(session, Run(d => Bulk(d, "city", "Zličín"))); session.Await(view.EditSelected()); asked();
            Check(view.Selection is { Count: 0, Results.Count: 0 } && view.NoticeText!.Contains("už neodpovídá 3 záznamy", StringComparison.Ordinal) && preview.Contains("přepíše 3 dosavadní hodnoty", StringComparison.Ordinal), view.NoticeText + preview);
            view.Ask(view.Query.Reset()); Answered(session);
            // The same once more changes nothing and cannot be confirmed.
            view.Gallery.Focus(); Key(view.Gallery, Keys.Control | Keys.A);
            asked = Answers(session, On<BulkDialog>(d => { Bulk(d, "country", "Země"); Preview(d); Check(d.Plan == null && !Find<FluentButton>(d, "ArchivistBulkNext").Enabled && d.Preview.ToString().StartsWith("Nic se nezmění", StringComparison.Ordinal), "nothing to change"); }));
            files = Catalogs(env); session.Await(view.EditSelected()); asked(); Check(files == Catalogs(env), "nothing was written");
            // An outside change stops the batch as a whole.
            var other = new CatalogStore(env.Module); var theirs = other.Open("Mnoho"); theirs.Catalog.Items.ElementAt(2).Set("title", "Odjinud"); other.Save(theirs);
            files = Catalogs(env);
            asked = Answers(session, Run(d => Bulk(d, "year", "1999"))); session.Await(view.EditSelected()); asked();
            Check(files == Catalogs(env) && Find<Control>(view, "ArchivistReload").Visible, "outside change " + view.NoticeText);
            session.Await(view.Reload()); Check(view.Selection.Count == 650, "the selection after the reload");
            asked = Answers(session, Run(d => { Find<FluentComboBox>(d, "ArchivistBulk.documentType").SelectedIndex = 2; Find<FluentComboBox>(d, "ArchivistBulk.category").SelectedIndex = 1; Find<CheckBox>(d, "ArchivistBulkTitles").Checked = true; }));
            session.Await(view.EditSelected()); asked();
        }
        using (var session = new Session(env))
        {
            var items = session.View.Catalog!.Catalog.Items.ToArray();
            Check(items.Length == 650 && items.All(i => i.DocumentType == RecordSchema.Types[1] && i.Text("category") == "pre1945") && items[0].Title == "Město 1 – Korespondenční lístek (1901)" && items[9].Text("city") == "Zličín", "all pages after the restart " + items[0].Title);
        }
    }

    private static void BulkOverDraft()
    {
        using var env = new Env();
        using var session = new Session(env);
        session.Import(env.Copy("typical.json"), "Sbírka");
        var view = session.View;
        view.Pick("P000001"); view.StartEdit(); Input<TextBox>(session, "notes").Text = "rozepsané"; view.Pick("P000002", toggle: true);
        // Every change first asks about the draft; staying cancels the change.
        foreach (var (what, run) in new (string, Func<Task>)[] { ("bulk", view.EditSelected), ("collect", view.CollectSelected), ("wishlist", () => view.WantSelected(true)), ("new collection", view.NewCollection), ("places", view.ImportPlaces) })
        {
            var stay = Answer(session, "Stay"); session.Await(run());
            Check(stay() == 1 && view.Editing && Input<TextBox>(session, "notes").Text == "rozepsané", what + " lost the draft");
        }
        // Saved by the question, then the batch works with the saved version.
        var asked = Answers(session, On<UnsavedDialog>(d => Press(d, "ArchivistUnsavedSave")), On<BulkDialog>(d => { Bulk(d, "country", "Nová země"); Preview(d); Press(d, "ArchivistBulkNext"); }));
        session.Await(view.EditSelected()); asked();
        var item = view.Catalog!.Catalog.Items.First();
        Check(item.Text("notes") == "rozepsané" && item.Text("country") == "Nová země", "the draft and the batch");
    }

    private static void TagsWork()
    {
        using var env = new Env();
        using (var session = new Session(env))
        {
            session.Import(env.Copy("typical.json"), "Sbírka");
            var view = session.View;
            var page = view.TagPage;
            Find<ModuleNavigationItem>(view, "ArchivistNavTags").PerformClick();
            Check(page.Visible && page.Shown.Any(r => r is { First: "náměstí", Second: "2 záznamy" }), Rows(page));
            string byName = Rows(page);
            Press(page, "ArchivistTagOrder"); Check(page.Shown.First().First == "náměstí" && Find<FluentButton>(page, "ArchivistTagOrder").Text == "Podle názvu", "by count");
            Press(page, "ArchivistTagOrder"); Check(Rows(page) == byName, "by name");
            // Another case is another tag: it is only pointed out, never merged by itself.
            string impact = "";
            (Type, Action<Form>) Rename(string to, bool yes = true) => On<RenameTagDialog>(d =>
            {
                Check(!Find<FluentButton>(d, "ArchivistRenameTagOk").Enabled, "the same name");
                Find<TextBox>(d, "ArchivistRenameTagName").Text = to;
                impact = Find<Label>(d, "ArchivistRenameTagImpact").Text;
                if (yes) Press(d, "ArchivistRenameTagOk");
            });
            Row(page, "kostel"); Check(Told(page.Detail).Contains("P000001", StringComparison.Ordinal), "records of the tag");
            var asked = Answers(session, Rename("NÁMĚSTÍ")); Press(page, "ArchivistTagRename"); session.Settle(); asked();
            Check(page.Selected!.First == "NÁMĚSTÍ" && page.Shown.Any(r => r.First == "náměstí") && Told(page.Detail).Contains("sám neslučuje", StringComparison.Ordinal), Rows(page) + Told(page.Detail));
            string files = Catalogs(env);
            asked = Answers(session, Rename("náměstí", yes: false)); Press(page, "ArchivistTagRename"); session.Settle(); asked();
            Check(impact.Contains("sloučí", StringComparison.Ordinal) && impact.Contains("zůstane jeden", StringComparison.Ordinal) && files == Catalogs(env), "the impact of a merge " + impact);
            asked = Answers(session, Rename("náměstí")); Press(page, "ArchivistTagRename"); session.Settle(); asked();
            Check(page.Selected!.First == "náměstí" && page.Shown.All(r => r.First != "NÁMĚSTÍ") && view.Catalog!.Catalog.Items.First().Tags.Count(t => t == "náměstí") == 1, "merged " + Rows(page));
            // The look: a wrong colour cannot be saved, the picked one can, the reset takes it away.
            view.PickColor = (_, _) => Color.FromArgb(18, 52, 86);
            asked = Answers(session, On<TagStyleDialog>(d =>
            {
                Find<TextBox>(d, "ArchivistTagColor0").Text = "modrá"; Check(!Find<FluentButton>(d, "ArchivistTagStyleOk").Enabled, "a wrong colour");
                Press(d, "ArchivistTagPick0"); Find<TextBox>(d, "ArchivistTagIcon").Text = "📮"; Press(d, "ArchivistTagStyleOk");
            }));
            Press(page, "ArchivistTagLook"); session.Settle(); asked();
            Check(page.Selected!.Look is { Color: "#123456", Icon: "📮" }, "look " + page.Selected.Look);
            // Searching goes to the catalogue; the gallery, the detail and the form know the new name.
            Press(page, "ArchivistTagSearch"); Answered(session);
            Check(view.Gallery.Visible && view.Query.Search == "náměstí" && view.Selection.Results.Count == 2, "search of the tag " + view.Selection.Results.Count);
            view.Pick("P000001"); Check(Told(view).Contains("náměstí", StringComparison.Ordinal), "detail");
            view.StartEdit(); Check(All(view.Editor).OfType<TagEditor>().Single().Shown.Contains("náměstí"), "form"); session.Await(view.LeaveDraft());
            view.Navigate(ArchivistWorkspace.Place.Tags); Row(page, "náměstí");
            asked = Answers(session, On<TagStyleDialog>(d => Press(d, "ArchivistTagStyleReset"))); Press(page, "ArchivistTagLook"); session.Settle(); asked(); Check(page.Selected!.Look == null, "reset");
        }
        using (var session = new Session(env)) Check(session.View.Catalog!.Catalog.DescribeTags().Single(t => t.Name == "náměstí") is { Records: 2, HasStyle: false }, "after the restart");
    }

    private static void PlacesWork()
    {
        using var env = new Env();
        using (var session = new Session(env))
        {
            session.Import(env.Copy("typical.json"), "Sbírka");
            var view = session.View;
            var page = view.PlacePage;
            var records = Stored(env, "Sbírka")["catalog"]!["postcards"]!;
            (Type, Action<Form>) Fill(string czech, string german, string aliases = "") => On<PlaceDialog>(d =>
            {
                Find<TextBox>(d, "ArchivistPlaceCzech").Text = czech; Find<TextBox>(d, "ArchivistPlaceGerman").Text = german; Find<TextBox>(d, "ArchivistPlaceAliases").Text = aliases;
                Press(d, "ArchivistPlaceOk");
            });
            Find<ModuleNavigationItem>(view, "ArchivistNavPlaces").PerformClick();
            Check(page.Visible && Rows(page).StartsWith("Vzorov: Musterstadt · Vzorow, Vzorov u Příkladova", StringComparison.Ordinal) && !Find<Control>(page, "ArchivistPlaceWarnings").Visible, Rows(page));
            var asked = Answers(session, On<PlaceDialog>(d =>
            {
                var save = Find<FluentButton>(d, "ArchivistPlaceOk");
                Check(!save.Enabled, "an empty place");
                Find<TextBox>(d, "ArchivistPlaceCzech").Text = "Vzorov"; Find<TextBox>(d, "ArchivistPlaceGerman").Text = "Musterstadt";
                Check(!save.Enabled && Find<Label>(d, "ArchivistPlaceProblem").Text.Length > 0, "a place twice");
            }));
            Press(page, "ArchivistPlaceNew"); session.Settle(); asked();
            foreach (var (czech, german) in new[] { ("Žďár", "Saar"), ("Příkladov", "Beispielstadt"), ("Příkladov", "Beispielsdorf") }) { asked = Answers(session, Fill(czech, german)); Press(page, "ArchivistPlaceNew"); session.Settle(); asked(); }
            Check(page.Shown.Count() == 4 && page.Selected!.Second.StartsWith("Beispielsdorf", StringComparison.Ordinal), Rows(page));
            // The warning: aliases after a question; the records do not change.
            Press(page, "ArchivistPlaceWarnings");
            Check(page.Shown.Count() == 1 && page.Selected!.First == "Příkladov: více německých názvů" && Find<Control>(page, "ArchivistWarningAlias").Visible && !Find<Control>(page, "ArchivistPlaceDelete").Visible, Rows(page));
            asked = Answers(session, Yes); Press(page, "ArchivistWarningAlias"); session.Settle(); asked();
            Check(page.Shown.Count() == 3 && page.Shown.Any(r => r.Second.StartsWith("Beispielstadt · Beispielsdorf", StringComparison.Ordinal)) && !Find<Control>(page, "ArchivistPlaceWarnings").Visible, "aliases " + Rows(page));
            asked = Answers(session, Fill("Příkladov", "Musterdorf")); Press(page, "ArchivistPlaceNew"); session.Settle(); asked();
            Press(page, "ArchivistPlaceWarnings"); string files = Catalogs(env);
            asked = Answers(session, No); Press(page, "ArchivistWarningUnify"); session.Settle(); asked(); Check(files == Catalogs(env), "refused");
            Press(page, "ArchivistWarningIgnore"); session.Settle(); Check(page.Shown.Count() == 4 && view.Catalog!.Catalog.PlaceWarnings().Count == 0, "ignored " + Rows(page));
            Row(page, "Žďár"); asked = Answers(session, Fill("Žďár nad Sázavou", "Saar", "Žďár")); Press(page, "ArchivistPlaceEdit"); session.Settle(); asked(); Check(page.Selected!.First == "Žďár nad Sázavou", "edited");
            // Export, then deleting and importing it back.
            view.PickFolder = _ => env.Root; session.Await(view.ExportPlaces()); session.Await(view.ExportPlaces());
            string exported = Path.Combine(env.Root, "placeDictionary_export.json");
            Check(File.Exists(exported) && File.Exists(Path.Combine(env.Root, "placeDictionary_export (2).json")) && view.NoticeText!.Contains("(2)", StringComparison.Ordinal), "export " + view.NoticeText);
            asked = Answers(session, Yes); Press(page, "ArchivistPlaceDelete"); session.Settle(); asked(); Check(page.Shown.Count() == 3, "deleted");
            view.PickFile = _ => exported; asked = Answers(session, Yes); session.Await(view.ImportPlaces()); Check(asked().Contains("Přibude 1 místo", StringComparison.Ordinal) && page.Shown.Count() == 4, "import " + Rows(page));
            asked = Answers(session); session.Await(view.ImportPlaces()); asked(); Check(view.NoticeText!.StartsWith("Slovník v souboru nepřidává", StringComparison.Ordinal), view.NoticeText!);
            File.WriteAllText(exported, "{ to není slovník"); files = Catalogs(env); session.Await(view.ImportPlaces()); asked(); Check(view.NoticeText is { Length: > 0 } && files == Catalogs(env), "a wrong file");
            Check(StrictJson.Identical(records, Stored(env, "Sbírka")["catalog"]!["postcards"]!), "the dictionary changed a record");

            // Suggestions: both names by one click, also by the keyboard; nothing by itself.
            view.Navigate(false); view.Pick("P000003"); view.StartEdit();
            TextBox city = Input<TextBox>(session, "city"), other = Input<TextBox>(session, "germanName");
            city.Text = "ZDAR"; Application.DoEvents();
            Check(view.Editor.Hints.FirstOrDefault() == "Žďár nad Sázavou – Saar" && other.Text == "", "suggestions " + string.Join('|', view.Editor.Hints));
            CheckForm(view, "suggestions", 1);
            if (_screenshots != null) Capture(session.Shell, "ar05b-suggestions");
            city.Focus(); Key(city, Keys.Down);
            Find<Control>(view.Editor, "ArchivistPlaceHints").Controls.OfType<FluentButton>().First().PerformClick(); Application.DoEvents();
            Check(city.Text == "Žďár nad Sázavou" && other.Text == "Saar" && !view.Editor.Hints.Any() && Input<TextBox>(session, "title").Text == "Portrét", "filled in");
            other.Text = "Muster"; Application.DoEvents(); Check(view.Editor.Hints.Any(h => h.StartsWith("Vzorov", StringComparison.Ordinal)), "by the German name");
            other.Text = "Saar"; session.Await(view.SaveDraft()); Check(view.Catalog!.Catalog.Items.ElementAt(2).Text("germanName") == "Saar", "saved");
        }
        using (var session = new Session(env)) { var catalog = session.View.Catalog!.Catalog; Check(catalog.Places.Count == 4 && catalog.PlaceWarnings().Count == 0, "after the restart"); }
    }

    private static void PartsWork()
    {
        using var env = new Env();
        using (var session = new Session(env))
        {
            session.Import(env.Copy("typical.json"), "Sbírka");
            var view = session.View;
            var editor = view.Editor;
            var before = Stored(env, "Sbírka");
            view.Pick("P000002"); view.StartEdit();
            string stored = editor.PartsText;
            // 1.7.0: a letter with three pages shows them in the strip, the card below has only what lies beside them.
            Check(editor.Pages?.MainPages == 3 && editor.Stage.Visible && stored.Contains("Obálka", StringComparison.Ordinal) && !Find<Control>(editor, "ArchivistUndoParts").Visible, stored);
            Menu(editor.BuildPartMenu(), "ArchivistAddPart.attachment");
            Check(editor.IsDirty && editor.PartsText.Contains("Příloha", StringComparison.Ordinal), editor.PartsText); CheckForm(view, "parts", 1);
            editor.Stage.Refreshed(editor.Pages!.View.MainPages.Last().Ref); Menu(editor.Stage.BuildMenu()!, "ArchivistPageAddEmpty");
            Check(editor.Pages?.MainPages == 4 && editor.PartsText.Contains("Příloha", StringComparison.Ordinal), "four pages " + editor.PartsText); CheckForm(view, "pages of a letter", 1);
            Press(editor, "ArchivistUndoParts"); Check(!editor.IsDirty && editor.PartsText == stored, "taken back");
            Menu(editor.BuildPartMenu(), "ArchivistAddPart.envelope"); editor.Stage.Refreshed(editor.Pages!.View.MainPages.Last().Ref); Menu(editor.Stage.BuildMenu()!, "ArchivistPageAddEmpty");
            if (_screenshots != null)
            {
                Find<Panel>(editor, "ArchivistEditorFields").ScrollControlIntoView(Find<Control>(editor, "ArchivistUndoParts"));
                foreach (HubTheme theme in Enum.GetValues<HubTheme>()) { session.Shell.SetTheme(theme); Application.DoEvents(); Capture(session.Shell, "ar05b-parts-" + theme.ToString().ToLowerInvariant()); }
            }
            Press(editor, "ArchivistSave"); session.Settle();
            string[] changes = [.. Differences(before, Stored(env, "Sbírka")).Split(' ').Where(d => !d.EndsWith("/updatedAt", StringComparison.Ordinal))];
            Check(changes.Length == 2 && changes.All(d => d.StartsWith("Added:/catalog/postcards/1/components/", StringComparison.Ordinal)), "only additions: " + string.Join(' ', changes));
            Check(Told(view).Contains("Obálka 2", StringComparison.Ordinal), "detail " + Told(view));
            // The made title and a type without numbered pages; a new record gets its parts by the save.
            view.Pick("P000001"); view.StartEdit(); view.ShowOverride = _ => DialogResult.OK; Press(editor, "ArchivistMakeTitle"); view.ShowOverride = null; Check(Input<TextBox>(session, "title").Text.StartsWith("Vzorov", StringComparison.Ordinal) && !Input<TextBox>(session, "title").Text.Contains('_'), "title " + Input<TextBox>(session, "title").Text);
            Check(editor.BuildPartMenu().Items.OfType<ToolStripMenuItem>().All(i => i.Name != "ArchivistAddPage"), "a page of a postcard");
            Answer(session, "Discard"); session.Await(view.StartNew());
            Check(!Find<Control>(editor, "ArchivistAddPart").Visible && Find<Control>(editor, "ArchivistMakeTitle").Visible && editor.PartsText.Contains("vznikne při uložení", StringComparison.Ordinal), "a new record");
            session.Await(view.LeaveDraft());
        }
        using (var session = new Session(env)) { session.View.Pick("P000002"); Check(Told(session.View).Contains("Obálka 2", StringComparison.Ordinal), "after the restart"); }
    }

    private static void WorkflowLayout()
    {
        foreach (float scale in new[] { 1f, 1.25f, 1.5f, 2f })
        {
            using var env = new Env();
            using var dpi = new SystemDpi(scale);
            using var session = new Session(env);
            session.Import(env.Copy("typical.json"), "Sbírka");
            var view = session.View;
            // Something to look at: a long name, a warning and tags with colours.
            var asked = Answers(session, Named("Pohlednice z cest po okolí Příkladova a Vzorova")); session.Await(view.NewCollection()); asked();
            view.Store.Commit(view.Catalog!, c =>
            {
                c.AddPlace("Příkladov", "Beispielstadt", [], DateTimeOffset.UtcNow); c.AddPlace("Příkladov", "Beispielsdorf", ["Příkladová"], DateTimeOffset.UtcNow);
                c.SetTagStyle("náměstí", new("#1d4ed8", "#ffffff", "#93c5fd", null, "🏛")); c.SetTagStyle("kostel", new("#fde68a", "#422006", "#b45309", null, ""));
            }, default);
            session.Await(view.Reload());
            bool captured = scale is 1f or 1.5f;
            (ArchivistWorkspace.Place Place, ManagerView Page)[] pages = [(ArchivistWorkspace.Place.Collections, view.CollectionPage), (ArchivistWorkspace.Place.Tags, view.TagPage), (ArchivistWorkspace.Place.Places, view.PlacePage)];
            foreach (Size size in new[] { new Size(1280, 860), session.Shell.MinimumSize })
                foreach (HubTheme theme in Enum.GetValues<HubTheme>())
                {
                    session.Shell.SetTheme(theme);
                    session.Shell.Size = Scaled(session, size, scale);
                    string suffix = $"{size.Width}-{scale * 100:0}-{theme.ToString().ToLowerInvariant()}";
                    foreach (var (place, page) in pages)
                    {
                        view.Navigate(place); Application.DoEvents();
                        string state = $"{place} {size} ×{scale} {theme}";
                        foreach (var control in All(page).Where(c => c.Visible && c is FluentButton or FluentTextBox or ListBox or ReportView))
                        {
                            if (!control.Visible) continue;
                            var bounds = view.RectangleToClient(control.RectangleToScreen(control.ClientRectangle));
                            Check(view.ClientRectangle.Contains(bounds) && control.Parent!.ClientRectangle.Contains(control.Bounds), $"{control.Name} is clipped at {state}: {bounds} in {view.ClientSize}, {control.Bounds} in {control.Parent!.ClientSize}");
                            if (control is FluentButton button) Check(TextRenderer.MeasureText(button.Text, button.Font).Width <= button.Width, $"{button.Text} does not fit at {state}");
                        }
                        int search = Find<TextBox>(page, page.Name + "Search").Width;
                        Check((place == ArchivistWorkspace.Place.Collections ? page.Height : page.Detail.Height) >= 150 * scale && search >= 100 * scale, $"too small at {state}: {page.Detail.Size}, search {search}");
                        if (captured) Capture(session.Shell, $"ar05b-{place.ToString().ToLowerInvariant()}-{suffix}");
                    }
                    view.Navigate(false); view.Gallery.Focus(); Key(view.Gallery, Keys.Control | Keys.A); Application.DoEvents();
                    var foot = Find<Control>(view, "ArchivistGalleryFoot");
                    foreach (Control control in foot.Controls)
                        if (control.Visible) Check(foot.ClientRectangle.Contains(control.Bounds) && (control is not FluentButton || TextRenderer.MeasureText(control.Text, control.Font).Width <= control.Width), $"{control.Name} {control.Bounds} is clipped in the foot {foot.ClientSize} at {size} ×{scale}");
                    var names = foot.Controls.Cast<Control>().Select(c => c.Name).ToList();
                    Check(names[0] == "ArchivistFound" && names.Contains("ArchivistBatch") && !names.Contains("ArchivistClearSelection"), "the order of the foot " + string.Join(' ', names));
                    // HER-12-REVIEW-FIX (FIX-02): the selection and its clearing are in the top bar, whole.
                    var tools = Find<Control>(view, "ArchivistTools");
                    foreach (string name in (string[])["ArchivistSelected", "ArchivistClearSelection"])
                    {
                        var control = Find<Control>(view, name);
                        var bounds = tools.RectangleToClient(control.RectangleToScreen(control.ClientRectangle));
                        Check(control.Visible && tools.ClientRectangle.Contains(bounds), $"{name} {bounds} is clipped in the top bar {tools.ClientSize} at {size} ×{scale}");
                    }
                    if (captured) Capture(session.Shell, $"ar05b-selected-{suffix}");
                }
            foreach (HubTheme theme in Enum.GetValues<HubTheme>())
            {
                session.Shell.SetTheme(theme); session.Shell.Size = new((int)(1180 * scale), (int)(780 * scale)); Application.DoEvents();
                void Shot(Form d, string name) { CheckDialog(d, scale); if (captured) Capture(d, $"ar05b-{name}-{scale * 100:0}-{theme.ToString().ToLowerInvariant()}"); }
                view.Navigate(false);
                view.Pick("P000001"); view.Pick("P000003", toggle: true);
                asked = Answers(session, On<BulkDialog>(d =>
                {
                    foreach (string path in (string[])["city", "country", "+", "-"]) Bulk(d, path, "Příliš žluťoučký kůň");
                    Shot(d, "bulk"); Preview(d); Shot(d, "bulk-preview");
                }));
                session.Await(view.EditSelected()); asked();
                asked = Answers(session, On<PickCollectionDialog>(d => Shot(d, "pick"))); session.Await(view.CollectSelected()); asked();
                asked = Answers(session, On<ConfirmDialog>(d => Shot(d, "want"))); session.Await(view.WantSelected(true)); asked();
                asked = Answers(session, On<CollectionDialog>(d => Shot(d, "collection"))); session.Await(view.NewCollection()); asked();
                view.Navigate(ArchivistWorkspace.Place.Collections); Row(view.CollectionPage, "Vzorov");
                asked = Answers(session, On<ConfirmDialog>(d => Shot(d, "delete-collection"))); Menu(view.BuildCollectionMenu((CollectionInfo)view.CollectionPage.Selected!.Item), "DeleteCollection"); asked();
                view.Navigate(ArchivistWorkspace.Place.Tags); Row(view.TagPage, "kostel");
                asked = Answers(session, On<RenameTagDialog>(d => { Find<TextBox>(d, "ArchivistRenameTagName").Text = "náměstí"; Shot(d, "rename"); })); Press(view, "ArchivistTagRename"); asked();
                asked = Answers(session, On<TagStyleDialog>(d => Shot(d, "style"))); Press(view, "ArchivistTagLook"); asked();
                view.Navigate(ArchivistWorkspace.Place.Places);
                asked = Answers(session, On<PlaceDialog>(d => Shot(d, "place"))); Press(view, "ArchivistPlaceNew"); asked();
                Press(view, "ArchivistPlaceWarnings"); if (captured) Capture(session.Shell, $"ar05b-warnings-{scale * 100:0}-{theme.ToString().ToLowerInvariant()}");
                asked = Answers(session, On<ConfirmDialog>(d => Shot(d, "unify"))); Press(view, "ArchivistWarningUnify"); asked();
                Press(view, "ArchivistPlaceWarnings");
            }
        }
    }
}
