using RadimHub.Modules.Memoir.Data;
using RadimHub.Modules.Memoir.UI;

/// <summary>Memoir 0.5.2: what used to leave notes that could not be saved any more.</summary>
internal static class Memoir052Tests
{
    public static void Register(Action<string, Action> run)
    {
        run("Memoir 0.5.2: odstranění tématu nechá podstránky v archivu a koši a Memoir jde dál uložit", DeleteKeepsHiddenSubpages);
        run("Memoir 0.5.2: přesun tématu do jiného bloku vezme i schované podstránky", MoveTakesHiddenSubpages);
        run("Memoir 0.5.2: téma se schovanou podstránkou nejde vložit pod jiné téma", HiddenSubpageBlocksDemotion);
        run("Memoir 0.5.2: obnovení tématu do původního bloku nenechá podstránku bez tématu", RestoreKeepsGroupTogether);
        run("Memoir 0.5.2: dlouhý Markdown jde uložit, pokračuje dalším sloupcem a drží pořadí", LongMarkdownIsValid);
        run("Memoir 0.5.2: kopie a obnovení stránky s dlouhým názvem jdou uložit", LongTitlesStayValid);
    }

    private static void Require(bool condition, string message)
    {
        if (!condition) throw new Exception("MEM-052: " + message);
    }

    private static MemoirPage Page(MemoirNotebook notebook, string title, MemoirPage? topic = null)
    {
        var page = new MemoirPage { Title = title, Mode = PageMode.Page, Modified = DateTimeOffset.Now, ParentId = topic?.Id };
        notebook.Pages.Add(page);
        return page;
    }

    private static void WithFolder(Action<string> test)
    {
        string root = Path.Combine(Path.GetTempPath(), "rh-mem052-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(root);
        try { test(root); }
        finally { try { Directory.Delete(root, true); } catch (IOException) { } }
    }

    /// <summary>The topic T (with active, archived and trashed subpages) and the topic U in the block A, the block B is empty.</summary>
    private static void InWorkspace(Action<MemoirWorkspace, MemoirPage> change, Action<MemoirDocument> check) => WithFolder(root =>
    {
        var doc = new MemoirDocument();
        var a = new MemoirNotebook { Name = "A" };
        doc.Notebooks.AddRange([a, new MemoirNotebook { Name = "B" }]);
        MemoirPage topic = Page(a, "T");
        Page(a, "aktivní", topic);
        MemoirKnowledge.ArchivePage(doc, a, Page(a, "v archivu", topic), DateTimeOffset.Now);
        MemoirKnowledge.TrashPage(doc, a, Page(a, "v koši", topic), DateTimeOffset.Now);
        Page(a, "U");
        var store = new MemoirStore(root);
        store.Load();
        Require(store.Save(doc, out string? error), "seed: " + error);

        using (var form = new Form { Size = new Size(1000, 700) })
        using (var ws = new MemoirWorkspace(root) { Dock = DockStyle.Fill })
        {
            form.Controls.Add(ws);
            form.Show();
            Application.DoEvents();
            change(ws, ws.Document.Notebooks[0].Pages.Single(p => p.Title == "T"));
            MemoirDocument.Validate(ws.Document);
        }
        // From the disk, so the change was really saved.
        check(MemoirDocument.FromJson(File.ReadAllBytes(Path.Combine(root, MemoirStore.FileName))));
    });

    private static MemoirPage Find(MemoirDocument doc, string title) => doc.Notebooks.SelectMany(n => n.Pages).Single(p => p.Title == title);

    private static void DeleteKeepsHiddenSubpages()
    {
        string question = "";
        InWorkspace((ws, topic) => { ws.ConfirmOverride = text => { question = text; return true; }; ws.DeletePage(topic); }, doc =>
        {
            Require(!doc.Notebooks[0].Pages.Any(p => p.Title is "T" or "aktivní"), "the topic and its visible subpage should be gone");
            MemoirPage archived = Find(doc, "v archivu"), trashed = Find(doc, "v koši");
            Require(archived is { State: PageState.Archived, ParentId: null } && trashed is { State: PageState.Trashed, ParentId: null }, "hidden subpages should stay where they are");
            MemoirKnowledge.RestorePage(doc, archived);
            MemoirKnowledge.RestorePage(doc, trashed);
            MemoirDocument.Validate(doc);
        });
        Require(question.Contains("v archivu nebo v koši"), "the question should name the kept subpages: " + question);
    }

    private static void MoveTakesHiddenSubpages() => InWorkspace((ws, topic) => ws.MovePage(topic, ws.Document.Notebooks[1]), doc =>
    {
        MemoirNotebook b = doc.Notebooks[1];
        Require(b.Pages.Count == 4 && b.AllSubpages(Find(doc, "T")).Count() == 3, "all subpages should go with the topic");
        foreach (string title in new[] { "v archivu", "v koši" })
        {
            RestorePageResult result = MemoirKnowledge.RestorePage(doc, Find(doc, title));
            Require(result.TargetNotebook == b && result.RestoredPage.ParentId == Find(doc, "T").Id, title + " should return below its topic");
        }
        MemoirDocument.Validate(doc);
    });

    private static void HiddenSubpageBlocksDemotion() => InWorkspace((ws, topic) =>
    {
        foreach (MemoirPage active in ws.Document.Notebooks[0].Subpages(topic).ToArray()) ws.SetParent(active, null);
        ws.SetParent(topic, ws.Document.Notebooks[0].Pages.Single(p => p.Title == "U"));
        Require(topic.ParentId is null, "a topic with hidden subpages must stay a topic");
        ws.RenameForSave(topic);
    }, doc => Require(Find(doc, "T").ParentId is null && Find(doc, "aktivní").ParentId is null, "saved places differ"));

    /// <summary>Closing the workspace writes the last change; a move and back makes one that is written at once.</summary>
    private static void RenameForSave(this MemoirWorkspace ws, MemoirPage topic)
    {
        ws.MovePage(topic, ws.Document.Notebooks[1]);
        ws.MovePage(topic, ws.Document.Notebooks[0]);
    }

    private static void RestoreKeepsGroupTogether()
    {
        var doc = new MemoirDocument();
        MemoirNotebook a = new() { Name = "A" }, b = new() { Name = "B" };
        doc.Notebooks.AddRange([a, b]);
        MemoirPage topic = Page(a, "T"), trashed = Page(a, "v koši", topic);
        MemoirKnowledge.TrashPage(doc, a, trashed, DateTimeOffset.Now);
        MemoirKnowledge.ArchivePage(doc, a, topic, DateTimeOffset.Now);
        RestorePageResult result = MemoirKnowledge.RestorePage(doc, topic, b);
        MemoirDocument.Validate(doc);
        Require(result.TargetNotebook == b && b.Pages.Contains(trashed) && trashed.State == PageState.Trashed, "the trashed subpage should follow its topic");
    }

    private static void LongMarkdownIsValid()
    {
        foreach (int count in new[] { 10, 400, 1500 })
        {
            MarkdownImportResult result = MemoirMarkdown.ParseMarkdown(string.Join("\n\n", Enumerable.Range(1, count).Select(i => $"## Část {i}\n\nOdstavec {i}")));
            var notebook = new MemoirNotebook { Name = "A" };
            notebook.Pages.Add(new MemoirPage { Title = result.Title, Mode = PageMode.Board, Modified = DateTimeOffset.Now, Notes = result.Notes });
            MemoirDocument.Validate(new MemoirDocument { Notebooks = [notebook] });
            Require(result.Notes.Select(n => (n.X, n.Y)).Distinct().Count() == result.Notes.Count, count + ": notes share a place");
            Require(result.Notes.Where(n => n.Text.Length > 0).Select(n => n.Text).SequenceEqual(Enumerable.Range(1, count).Select(i => $"Odstavec {i}")), count + ": order or content differs");
            Require((result.Notes.Max(n => n.X) > 24) == (count > 10), count + ": columns");
        }
    }

    private static void LongTitlesStayValid()
    {
        var doc = new MemoirDocument();
        var a = new MemoirNotebook { Name = "A" };
        doc.Notebooks.Add(a);
        MemoirPage page = Page(a, new string('x', MemoirDocument.MaxName));
        MemoirPage first = MemoirKnowledge.DuplicatePage(doc, a, page), second = MemoirKnowledge.DuplicatePage(doc, a, page);
        Require(first.Title.EndsWith("x (kopie)") && second.Title.EndsWith("x (kopie) 2"), $"titles: {first.Title}, {second.Title}");
        MemoirKnowledge.TrashPage(doc, a, page, DateTimeOffset.Now);
        Page(a, page.Title);
        MemoirKnowledge.RestorePage(doc, page);
        Require(page.Title.EndsWith("x (obnoveno)"), page.Title);
        MemoirKnowledge.DuplicatePage(doc, a, Page(a, new string('x', MemoirDocument.MaxName - 9) + "😀" + "konec"));
        MemoirDocument.Validate(doc);
        Require(!a.Pages.Any(p => p.Title.Where((c, i) => char.IsHighSurrogate(c) && (i + 1 == p.Title.Length || !char.IsLowSurrogate(p.Title[i + 1]))).Any()), "half of a character left");
        Require(MemoirKnowledge.DuplicatePage(doc, a, Page(a, "Krátký")).Title == "Krátký (kopie)", "a short title must not change");
    }
}
