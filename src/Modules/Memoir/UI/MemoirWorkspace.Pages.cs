using RadimHub.Modules.Memoir.Data;

namespace RadimHub.Modules.Memoir.UI;

/// <summary>Notebooks, topics and subpages: the commands of the tree and of the page menu.</summary>
internal sealed partial class MemoirWorkspace
{
    /// <summary>The pages of a notebook as the tree shows them: every topic followed by its subpages.</summary>
    internal static IEnumerable<MemoirPage> InOrder(MemoirNotebook notebook) =>
        notebook.Topics().SelectMany(topic => notebook.Subpages(topic).Prepend(topic));

    private MemoirNotebook? NotebookOf(MemoirPage page) => Document.Notebooks.FirstOrDefault(notebook => notebook.Pages.Contains(page));

    // ---- Notebooks -------------------------------------------------------------------------------------------------

    /// <summary>Opens the notebook's last shown page (or its first one).</summary>
    internal void SelectNotebook(MemoirNotebook? notebook)
    {
        if (notebook is not null && notebook == _notebook && _page is not null) return;
        LeavePage();
        _notebook = notebook;
        ShowPage(notebook is null ? null
            : _lastPage.TryGetValue(notebook, out MemoirPage? last) && notebook.Pages.Contains(last) ? last : InOrder(notebook).FirstOrDefault());
    }

    /// <summary>Creates a notebook with its first page; <paramref name="write"/> also puts the caret into a first text there.</summary>
    private void NewNotebook(bool write = false)
    {
        if (ReadOnlyNow) return;
        string? name = Ask("Nový poznámkový blok", "Název bloku:", Unique("Nový blok", Document.Notebooks.Select(n => n.Name)));
        if (name is null) return;
        var notebook = new MemoirNotebook { Name = name };
        var page = new MemoirPage { Title = "Nová stránka", Modified = DateTimeOffset.Now, Mode = PageMode.Page };
        notebook.Pages.Add(page);
        Document.Notebooks.Add(notebook);
        _tree.Rebuild(Document);
        SelectNotebook(notebook);
        MarkDirty(page);
        if (write) AddNote(NoteKind.Text);
    }

    private void RenameNotebook(MemoirNotebook? notebook)
    {
        if (notebook is null || ReadOnlyNow) return;
        string? name = Ask("Přejmenovat blok", "Název bloku:", notebook.Name);
        if (name is null || name == notebook.Name) return;
        notebook.Name = name;
        _tree.Rebuild(Document);
        UpdatePageTitle();
        MarkDirty(null, others: true);
    }

    internal void DeleteNotebook() => DeleteNotebook(_notebook);

    private void DeleteNotebook(MemoirNotebook? notebook)
    {
        if (notebook is null || ReadOnlyNow) return;
        int notes = notebook.Pages.Sum(page => page.Notes.Count);
        if (!Confirm($"Odstranit blok „{notebook.Name}“ včetně {Count(notebook.Pages.Count, PageForms)} a {Count(notes, NoteForms)}?\n\nTuto akci nelze vrátit.")) return;
        int index = Document.Notebooks.IndexOf(notebook);
        bool open = notebook == _notebook;
        if (open) { ClearCanvas(); _page = null; _notebook = null; }
        Document.Notebooks.Remove(notebook);
        _lastPage.Remove(notebook);
        _tree.Rebuild(Document);
        if (open) SelectNotebook(Document.Notebooks.Count == 0 ? null : Document.Notebooks[Math.Min(index, Document.Notebooks.Count - 1)]);
        MarkDirty(null, others: true);
        Flush();
    }

    // ---- Pages -----------------------------------------------------------------------------------------------------

    // Czech number forms after "včetně" and "s" stay readable for every count.
    private static readonly (string One, string Many) PageForms = ("stránky", "stránek"), SubpageForms = ("podstránky", "podstránek"), NoteForms = ("poznámky", "poznámek");
    private static string Count(int count, (string One, string Many) forms) => count + " " + (count == 1 ? forms.One : forms.Many);

    /// <summary>Opens a page of any notebook.</summary>
    internal void OpenPage(MemoirPage page)
    {
        if (NotebookOf(page) is not { } notebook) return;
        if (notebook != _notebook) { LeavePage(); _notebook = notebook; }
        ShowPage(page);
    }

    /// <summary>Creates a topic, or a subpage below <paramref name="topic"/>.</summary>
    private void NewPage(MemoirNotebook? notebook, MemoirPage? topic = null)
    {
        if (notebook is null || ReadOnlyNow) return;
        string? title = Ask(topic is null ? "Nová stránka" : "Nová podstránka", topic is null ? "Název stránky:" : $"Název podstránky tématu „{topic.Title}“:",
            Unique(topic is null ? "Nová stránka" : "Nová podstránka", notebook.Pages.Select(p => p.Title)));
        if (title is null) return;
        var page = new MemoirPage { Title = title, Modified = DateTimeOffset.Now, Mode = PageMode.Page, ParentId = topic?.Id };
        LeavePage();
        notebook.Pages.Add(page);
        _tree.Rebuild(Document);
        OpenPage(page);
        MarkDirty(page);
    }

    private void RenamePage(MemoirPage? page)
    {
        if (page is null || ReadOnlyNow) return;
        string? title = Ask("Přejmenovat stránku", "Název stránky:", page.Title);
        if (title is null || title == page.Title) return;
        page.Title = title;
        _tree.Rebuild(Document);
        UpdatePageTitle();
        PlaceBlocks();
        MarkDirty(page, others: true);
    }

    internal void DeletePage() => DeletePage(_page);

    /// <summary>Deletes a page after a confirmation; a topic takes its subpages with it and the question names their number.
    /// Subpages in the archive or trash are not seen here, so they stay there and become topics.</summary>
    internal void DeletePage(MemoirPage? page)
    {
        if (page is null || NotebookOf(page) is not { } notebook || ReadOnlyNow) return;
        MemoirPage[] removed = [page, .. notebook.Subpages(page)], kept = [.. notebook.AllSubpages(page).Except(removed)];
        int notes = removed.Sum(item => item.Notes.Count), below = removed.Length - 1;
        string question = below > 0 ? $"Odstranit téma „{page.Title}“ včetně {Count(below, SubpageForms)} a {Count(notes, NoteForms)}?\n\nTuto akci nelze vrátit."
            : notes == 0 ? $"Odstranit prázdnou stránku „{page.Title}“?"
            : $"Odstranit stránku „{page.Title}“ včetně {Count(notes, NoteForms)}?\n\nTuto akci nelze vrátit.";
        if (kept.Length > 0) question += "\n\nPodstránky tohoto tématu, které jsou v archivu nebo v koši, tam zůstanou.";
        if (!Confirm(question)) return;
        int index = InOrder(notebook).ToList().IndexOf(page);
        bool open = _page is not null && removed.Contains(_page);
        if (open) { ClearCanvas(); _page = null; }
        notebook.Pages.RemoveAll(removed.Contains);
        foreach (MemoirPage item in kept) item.ParentId = null;
        HashSet<Guid> goneIds = [.. removed.Select(p => p.Id)];
        _recentPages.RemoveAll(goneIds.Contains);
        _navBack.RemoveAll(goneIds.Contains);
        _navForward.RemoveAll(goneIds.Contains);
        _layoutDirty = true;
        _tree.Rebuild(Document);
        if (open)
        {
            MemoirPage[] left = [.. InOrder(notebook)];
            ShowPage(left.Length == 0 ? null : left[Math.Min(index, left.Length - 1)]);
        }
        MarkDirty(null, others: true);
        Flush();
    }

    /// <summary>Moves the open page to another notebook and follows it there.</summary>
    internal void MovePage(MemoirNotebook target) => MovePage(_page, target);

    /// <summary>Moves a page to the end of another notebook; a topic takes its subpages, also the archived
    /// and trashed ones, and a subpage becomes a topic there.</summary>
    internal void MovePage(MemoirPage? page, MemoirNotebook target)
    {
        if (page is null || NotebookOf(page) is not { } source || target == source || ReadOnlyNow) return;
        LeavePage();
        MemoirPage[] moved = [page, .. source.AllSubpages(page)];
        source.Pages.RemoveAll(moved.Contains);
        page.ParentId = null;
        target.Pages.AddRange(moved);
        // A hidden subpage returns below its topic, not to the notebook it left with it.
        foreach (MemoirPage item in moved) if (item.OriginalNotebookId == source.Id) item.OriginalNotebookId = target.Id;
        _lastPage.Remove(source);
        _tree.Rebuild(Document);
        MarkDirty(page, others: true);
        OpenPage(page);
        Flush();
    }

    /// <summary>Puts a page below another topic of the same notebook, or makes a subpage a topic (null).</summary>
    internal void SetParent(MemoirPage page, MemoirPage? topic)
    {
        if (ReadOnlyNow || NotebookOf(page) is not { } notebook || page.ParentId == topic?.Id) return;
        if (topic is not null && (topic == page || topic.ParentId is not null || !notebook.Pages.Contains(topic) || notebook.AllSubpages(page).Any())) return;
        MemoirPage? former = notebook.Pages.FirstOrDefault(item => item.Id == page.ParentId);
        page.ParentId = topic?.Id;
        notebook.Pages.Remove(page);
        // A promoted page follows its former topic, a demoted one comes last among the subpages.
        if (topic is null && former is not null) notebook.Pages.Insert(notebook.Pages.IndexOf(former) + 1, page);
        else notebook.Pages.Add(page);
        StructureChanged(page);
    }

    private static MemoirPage? Neighbour(MemoirNotebook notebook, MemoirPage page, int step)
    {
        List<MemoirPage> level = [.. notebook.Pages.Where(item => item.ParentId == page.ParentId)];
        int index = level.IndexOf(page) + step;
        return index >= 0 && index < level.Count ? level[index] : null;
    }

    /// <summary>Moves a page by one place among the topics, or among the subpages of its topic.</summary>
    internal bool ShiftPage(MemoirPage page, int step)
    {
        if (ReadOnlyNow || NotebookOf(page) is not { } notebook || Neighbour(notebook, page, step) is not { } other) return false;
        notebook.Pages.Remove(page);
        notebook.Pages.Insert(notebook.Pages.IndexOf(other) + (step > 0 ? 1 : 0), page);
        StructureChanged(page);
        return true;
    }

    private void StructureChanged(MemoirPage page)
    {
        _tree.Rebuild(Document);
        _tree.SelectQuietly(page);
        UpdatePageTitle();
        // The order and place of a page is not a change of its content: its date stays.
        MarkDirty(null, others: true);
    }

    // ---- Menus -----------------------------------------------------------------------------------------------------

    private static ToolStripMenuItem Item(string name, string text, Action run, string? keys = null) =>
        new(text, null, (_, _) => run()) { Name = name, ShortcutKeyDisplayString = keys };

    private void BuildTreeMenus()
    {
        _notebookMenu.Items.AddRange([
            Item("MemoirNotebookNewPage", "Nová stránka…", () => NewPage(_menuNotebook ?? _notebook)),
            Item("MemoirNotebookNewFromTemplate", "Nová stránka ze šablony…", () => OpenTemplateGallery(_menuNotebook ?? _notebook)),
            Item("MemoirNotebookImportMarkdown", "Importovat z Markdownu…", () => ImportMarkdownAction(_menuNotebook ?? _notebook)),
            Item("MemoirNotebookNew", "Nový blok…", () => NewNotebook()),
            Item("MemoirRenameNotebook", "Přejmenovat blok…", () => RenameNotebook(_menuNotebook ?? _notebook), "F2"),
            new ToolStripSeparator(),
            Item("MemoirDeleteNotebook", "Odstranit blok…", () => DeleteNotebook(_menuNotebook ?? _notebook), "Delete")]);
        _notebookMenu.Opening += (_, e) => e.Cancel = ReadOnlyNow || _menuNotebook is null;

        _pageMenu.Items.AddRange([
            Item("MemoirUndo", "Zpět", () => RunHistory(undo: true), "Ctrl+Z"),
            Item("MemoirRedo", "Znovu", () => RunHistory(undo: false), "Ctrl+Y"),
            new ToolStripSeparator() { Name = "MemoirHistoryEnd" },
            Item("MemoirNewSubpage", "Nová podstránka…", () => { if (_menuPage is { } page) NewPage(NotebookOf(page), TopicOf(page)); }),
            Item("MemoirNewFromTemplate", "Nová ze šablony…", () => { if (_menuPage is { } page) OpenTemplateGallery(NotebookOf(page), page.ParentId is null ? page : TopicOf(page)); }),
            Item("MemoirRenamePage", "Přejmenovat stránku…", () => RenamePage(_menuPage), "F2"),
            Item("MemoirDuplicatePage", "Duplikovat stránku", () => DuplicatePageAction(_menuPage)),
            new ToolStripSeparator(),
            Item("MemoirFavoriteToggle", "Oblíbená stránka", () => ToggleFavoritePage(_menuPage)),
            Item("MemoirPageTags", "Štítky stránky…", () => OpenPageTagsDialog(_menuPage)),
            Item("MemoirVersionHistory", "Historie verzí…", () => OpenVersionHistoryDialog(_menuPage)),
            Item("MemoirSaveAsTemplate", "Uložit jako šablonu…", () => OpenSaveTemplateDialog(_menuPage)),
            new ToolStripSeparator(),
            Item("MemoirExportMarkdown", "Exportovat do Markdownu…", () => ExportPageMarkdownAction(_menuPage)),
            Item("MemoirExportPdf", "Exportovat do PDF…", () => ExportPagePdfAction(_menuPage)),
            Item("MemoirImportMarkdown", "Importovat z Markdownu…", () => ImportMarkdownAction(_menuPage is { } p ? NotebookOf(p) : _notebook)),
            new ToolStripSeparator(),
            Item("MemoirPageUp", "Posunout nahoru", () => { if (_menuPage is { } page) ShiftPage(page, -1); }, "Alt+Shift+↑"),
            Item("MemoirPageDown", "Posunout dolů", () => { if (_menuPage is { } page) ShiftPage(page, 1); }, "Alt+Shift+↓"),
            Item("MemoirPromotePage", "Povýšit na téma", () => { if (_menuPage is { } page) SetParent(page, null); }),
            new ToolStripMenuItem("Přesunout pod téma") { Name = "MemoirDemotePage" },
            new ToolStripMenuItem("Přesunout do bloku") { Name = "MemoirMovePage" },
            new ToolStripSeparator(),
            Item("MemoirArchivePage", "Archivovat stránku", () => ArchivePageAction(_menuPage)),
            Item("MemoirTrashPage", "Přesunout do koše", () => TrashPageAction(_menuPage)),
            Item("MemoirRestorePage", "Obnovit stránku", () => RestorePageAction(_menuPage)),
            Item("MemoirDeletePage", "Odstranit stránku…", () => DeletePage(_menuPage), "Delete"),
            new ToolStripSeparator { Name = "MemoirFocusSeparator" },
            Item("MemoirFitBoard", "Zobrazit vše", FitBoard),
            Item("MemoirFocusMode", "Soustředěný režim", () => SetFocusMode(true), "F11")]);
        _pageMenu.Opening += (_, e) => { if (_menuPage is null) e.Cancel = true; else FillPageMenu(_menuPage); };
    }

    private MemoirPage TopicOf(MemoirPage page) => page.ParentId is { } id ? NotebookOf(page)!.Pages.First(item => item.Id == id) : page;

    private void FillPageMenu(MemoirPage page)
    {
        MemoirNotebook notebook = NotebookOf(page)!;
        bool editable = !ReadOnlyNow, topic = page.ParentId is null;
        foreach (ToolStripItem item in _pageMenu.Items) item.Enabled = editable;
        // The history belongs to the open page only.
        foreach (string name in new[] { "MemoirUndo", "MemoirRedo", "MemoirHistoryEnd" }) _pageMenu.Items[name]!.Visible = page == _page;
        _pageMenu.Items["MemoirUndo"]!.Enabled = editable && _session.History(page).CanUndo;
        _pageMenu.Items["MemoirRedo"]!.Enabled = editable && _session.History(page).CanRedo;
        _pageMenu.Items["MemoirPageUp"]!.Enabled = editable && Neighbour(notebook, page, -1) is not null;
        _pageMenu.Items["MemoirPageDown"]!.Enabled = editable && Neighbour(notebook, page, 1) is not null;
        _pageMenu.Items["MemoirPromotePage"]!.Visible = !topic;
        var under = (ToolStripMenuItem)_pageMenu.Items["MemoirDemotePage"]!;
        Refill(under, notebook.Topics().Where(item => item != page && item.Id != page.ParentId)
            .Select(target => (target.Title, (Action)(() => SetParent(page, target)))));
        // A topic with subpages cannot go below another topic: there are only three levels.
        under.Enabled &= editable && !notebook.AllSubpages(page).Any();
        under.ToolTipText = notebook.Subpages(page).Any() ? "Téma s podstránkami nelze vložit pod jiné téma"
            : notebook.AllSubpages(page).Any() ? "Téma má podstránky v archivu nebo v koši, proto ho nelze vložit pod jiné téma" : null;
        var move = (ToolStripMenuItem)_pageMenu.Items["MemoirMovePage"]!;
        Refill(move, Document.Notebooks.Where(item => item != notebook).Select(target => (target.Name, (Action)(() => MovePage(page, target)))));
        move.Enabled &= editable;
        ToolStripItem focus = _pageMenu.Items["MemoirFocusMode"]!;
        focus.Enabled = true;
        bool active = page.State == PageState.Active;
        _pageMenu.Items["MemoirFavoriteToggle"]!.Text = page.Favorite ? "Odebrat z oblíbených" : "Přidat do oblíbených";
        _pageMenu.Items["MemoirFavoriteToggle"]!.Visible = active;
        _pageMenu.Items["MemoirVersionHistory"]!.Enabled = true;
        _pageMenu.Items["MemoirExportMarkdown"]!.Enabled = true;
        _pageMenu.Items["MemoirExportPdf"]!.Enabled = true;
        _pageMenu.Items["MemoirArchivePage"]!.Visible = active;
        _pageMenu.Items["MemoirTrashPage"]!.Visible = page.State != PageState.Trashed;
        _pageMenu.Items["MemoirRestorePage"]!.Visible = !active;
        ToolStripItem fit = _pageMenu.Items["MemoirFitBoard"]!;
        fit.Visible = page == _page && !Flowing;
        fit.Enabled = _blocks.Count > 0;
        focus.Visible = _pageMenu.Items["MemoirFocusSeparator"]!.Visible = page == _page;
    }

    private static void Refill(ToolStripMenuItem menu, IEnumerable<(string Text, Action Run)> items)
    {
        foreach (ToolStripItem old in menu.DropDownItems.Cast<ToolStripItem>().ToArray()) old.Dispose();
        menu.DropDownItems.Clear();
        // Titles are shown as written: an ampersand is no shortcut mark.
        foreach (var (text, run) in items) menu.DropDownItems.Add(new ToolStripMenuItem(text.Replace("&", "&&"), null, (_, _) => run()));
        menu.Enabled = menu.DropDownItems.Count > 0;
    }

    /// <summary>The plus of a row: a page in its notebook, a subpage of its topic.</summary>
    private void AddBelow(TreeNode node)
    {
        if (node.Tag is MemoirNotebook notebook) NewPage(notebook);
        else if (node.Tag is MemoirPage topic) NewPage(NotebookOf(topic), topic);
    }

    /// <summary>The button of the empty workspace.</summary>
    private void RunEmptyAction()
    {
        if (Document.Notebooks.Count == 0) { NewNotebook(write: true); return; }
        NewPage(_notebook);
        if (_page is not null) _append.Focus(); // the button is gone; Enter starts writing
    }

    private void ShowTreeMenu(TreeNode node, Point point)
    {
        if (node.Tag is MemoirPage page) { _menuPage = page; _pageMenu.Show(_tree, point); }
        else if (node.Tag is MemoirNotebook notebook) { _menuNotebook = notebook; _notebookMenu.Show(_tree, point); }
    }

    private void TreeKeyDown(object? sender, KeyEventArgs e)
    {
        object? tag = _tree.SelectedNode?.Tag;
        if (e.KeyCode is not (Keys.F2 or Keys.Delete) || e.Modifiers != Keys.None || tag is null) return;
        e.Handled = true;
        switch (tag, e.KeyCode)
        {
            case (MemoirPage page, Keys.F2): RenamePage(page); break;
            case (MemoirPage page, _): DeletePage(page); break;
            case (MemoirNotebook notebook, Keys.F2): RenameNotebook(notebook); break;
            case (MemoirNotebook notebook, _): DeleteNotebook(notebook); break;
        }
    }
}
