using System.ComponentModel;
using RadimHub.Controls;
using RadimHub.Modules.Memoir.Data;
using RadimHub.VisualIdentity;

namespace RadimHub.Modules.Memoir.UI;

/// <summary>
/// Knowledge Management UI in Memoir 0.5.0 (MEM-KM): navigation history (Back/Forward), favorites, tags bar,
/// derived backlinks, quick nav filters (Favorites / Tags / Recent / Archive &amp; Trash), template gallery,
/// version history, reversible archive/trash and Markdown/PDF exchange.
/// </summary>
internal sealed partial class MemoirWorkspace
{
    private readonly List<Guid> _navBack = [];
    private readonly List<Guid> _navForward = [];
    private readonly List<Guid> _recentPages = [];
    private bool _navigatingHistory;

    private readonly QuietButton _navBackBtn = new() { Name = "MemoirNavBack", Text = "←", AccessibleName = "Zpět na předchozí stránku", Enabled = false };
    private readonly QuietButton _navForwardBtn = new() { Name = "MemoirNavForward", Text = "→", AccessibleName = "Vpřed na další stránku", Enabled = false };
    private readonly QuietButton _favButton = new() { Name = "MemoirFavoritePage", Text = "☆", AccessibleName = "Přidat nebo odebrat z oblíbených", Visible = false };
    private readonly QuietButton _backlinksButton = new() { Name = "MemoirBacklinks", Text = "↩ 0", AccessibleName = "Zpětné odkazy na tuto stránku", Visible = false };

    // Left panel quick access strip (Favorites / Tags / Recent / Archive & Trash)
    private readonly Panel _kmQuickRow = new() { Name = "MemoirQuickBar", TabStop = false };
    private readonly QuietButton _quickFav = new() { Name = "MemoirQuickFavorites", Text = "★", AccessibleName = "Oblíbené stránky" };
    private readonly QuietButton _quickTags = new() { Name = "MemoirQuickTags", Text = "#", AccessibleName = "Filtrovat podle štítku" };
    private readonly QuietButton _quickRecent = new() { Name = "MemoirQuickRecent", Text = "◷", AccessibleName = "Naposledy otevřené" };
    private readonly QuietButton _quickArchive = new() { Name = "MemoirQuickArchive", Text = "Archiv/Koš", AccessibleName = "Archiv a koš" };

    // Context strip above stage for page tags & Archive/Trash status banner
    private readonly Panel _metaBar = new() { Name = "MemoirMetaBar", Visible = false, TabStop = false };
    private readonly FlowLayoutPanel _metaFlow = new() { Dock = DockStyle.Fill, WrapContents = true, AutoSize = false, Padding = new(16, 5, 16, 5) };
    private readonly ContextMenuStrip _kmPopupMenu = new() { Name = "MemoirKmPopup", ShowImageMargin = false };

    internal QuietButton NavBackButton => _navBackBtn;
    internal QuietButton FavoriteButton => _favButton;
    internal QuietButton BacklinksButton => _backlinksButton;
    internal Panel MetaBar => _metaBar;
    internal bool CanNavigateBack => _navBack.Count > 0;
    internal bool CanNavigateForward => _navForward.Count > 0;
    internal IReadOnlyList<Guid> RecentPageIds => _recentPages;

    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    internal Func<MemoirDocument, (MemoirPage Page, MemoirNote? Note)?>? InternalLinkOverride { get; set; }

    private void BuildKnowledgeUi()
    {
        _recentPages.AddRange((_session.View.RecentPages ?? []).Distinct().Take(12));

        _navBackBtn.Click += (_, _) => NavigateBack();
        _navForwardBtn.Click += (_, _) => NavigateForward();
        _favButton.Click += (_, _) => ToggleFavoritePage(_page);
        _backlinksButton.Click += (_, _) => ShowBacklinksMenu();

        _quickFav.Click += (_, _) => ShowFavoritesMenu();
        _quickTags.Click += (_, _) => ShowTagsFilterMenu();
        _quickRecent.Click += (_, _) => ShowRecentMenu();
        _quickArchive.Click += (_, _) => OpenArchiveTrashDialog(startOnTrash: false);

        _tips.SetToolTip(_navBackBtn, "Zpět na předchozí stránku (Alt+←)");
        _tips.SetToolTip(_navForwardBtn, "Vpřed (Alt+→)");
        _tips.SetToolTip(_favButton, "Oblíbená stránka");
        _tips.SetToolTip(_backlinksButton, "Stránky, které odkazují na tuto stránku");
        _tips.SetToolTip(_quickFav, "Oblíbené stránky");
        _tips.SetToolTip(_quickTags, "Filtrovat podle štítku");
        _tips.SetToolTip(_quickRecent, "Naposledy otevřené stránky");
        _tips.SetToolTip(_quickArchive, "Otevřít Archiv a koš");

        _kmQuickRow.Controls.AddRange([_quickFav, _quickTags, _quickRecent, _quickArchive]);
        _nav.Controls.Add(_kmQuickRow);
        _header.Controls.AddRange([_navBackBtn, _navForwardBtn, _favButton, _backlinksButton]);
        _metaBar.Controls.Add(_metaFlow);
    }

    private void ThemeKnowledgeUi()
    {
        _kmQuickRow.BackColor = _palette.Nav;
        foreach (QuietButton b in new[] { _quickFav, _quickTags, _quickRecent, _quickArchive })
            b.ApplyPalette(_palette, _palette.Nav);
        foreach (QuietButton b in new[] { _navBackBtn, _navForwardBtn, _favButton, _backlinksButton })
            b.ApplyPalette(_palette, _palette.Page);
        _metaBar.BackColor = _palette.Nav;
        _metaFlow.BackColor = _palette.Nav;
        _kmPopupMenu.Renderer = new MemoirMenuRenderer(_palette);
        _kmPopupMenu.ForeColor = _palette.Text;
        RefreshMetaBar();
    }

    private void TrackPageNavigation(MemoirPage? previous, MemoirPage? next)
    {
        if (!_navigatingHistory && previous is not null && next is not null && previous.Id != next.Id)
        {
            if (_navBack.Count == 0 || _navBack[^1] != previous.Id) _navBack.Add(previous.Id);
            if (_navBack.Count > 50) _navBack.RemoveAt(0);
            _navForward.Clear();
        }
        if (next is not null && next.State == PageState.Active)
        {
            _recentPages.Remove(next.Id);
            _recentPages.Insert(0, next.Id);
            if (_recentPages.Count > 12) _recentPages.RemoveAt(_recentPages.Count - 1);
            _layoutDirty = true;
        }
        UpdateKnowledgeHeader();
        RefreshMetaBar();
    }

    internal bool NavigateBack()
    {
        while (_navBack.Count > 0)
        {
            Guid targetId = _navBack[^1];
            _navBack.RemoveAt(_navBack.Count - 1);
            if (Document.FindPage(targetId) is { } found)
            {
                if (_page is not null) _navForward.Add(_page.Id);
                _navigatingHistory = true;
                try { OpenPage(found.Page); }
                finally { _navigatingHistory = false; }
                UpdateKnowledgeHeader();
                return true;
            }
        }
        UpdateKnowledgeHeader();
        return false;
    }

    internal bool NavigateForward()
    {
        while (_navForward.Count > 0)
        {
            Guid targetId = _navForward[^1];
            _navForward.RemoveAt(_navForward.Count - 1);
            if (Document.FindPage(targetId) is { } found)
            {
                if (_page is not null) _navBack.Add(_page.Id);
                _navigatingHistory = true;
                try { OpenPage(found.Page); }
                finally { _navigatingHistory = false; }
                UpdateKnowledgeHeader();
                return true;
            }
        }
        UpdateKnowledgeHeader();
        return false;
    }

    private void UpdateKnowledgeHeader()
    {
        if (_navBackBtn is null) return;
        _navBackBtn.Enabled = _navBack.Count > 0;
        _navForwardBtn.Enabled = _navForward.Count > 0;
        bool open = _page is not null && !_focusMode;
        _favButton.Visible = open && _page!.State == PageState.Active;
        if (_page is not null)
        {
            _favButton.Text = _page.Favorite ? "★" : "☆";
            _favButton.Active = _page.Favorite;
            _favButton.Enabled = !ReadOnlyNow;
            int backCount = MemoirKnowledge.BacklinksOf(Document, _page).Count;
            _backlinksButton.Visible = open && backCount > 0;
            _backlinksButton.Text = $"↩ {backCount}";
        }
        else
        {
            _backlinksButton.Visible = false;
        }
    }

    private void RefreshMetaBar()
    {
        if (_metaFlow is null || IsDisposed) return;
        _metaFlow.SuspendLayout();
        foreach (Control c in _metaFlow.Controls.Cast<Control>().ToArray()) c.Dispose();
        _metaFlow.Controls.Clear();

        if (_page is null || _focusMode)
        {
            _metaBar.Visible = false;
            _metaFlow.ResumeLayout();
            return;
        }

        bool show = false;
        Color accent = ModuleIdentity.For(ModuleId).AccentFor(_dark);

        if (_page.State != PageState.Active)
        {
            show = true;
            string msg = _page.State == PageState.Trashed
                ? "Tato stránka je v Koši (pouze pro čtení)."
                : "Tato stránka je v Archivu.";
            var banner = new Label
            {
                Text = msg, AutoSize = true, ForeColor = _page.State == PageState.Trashed ? _palette.Error : _palette.Text,
                Font = new Font("Segoe UI", 9f, FontStyle.Bold), Margin = new(0, 4, 10, 0)
            };
            _metaFlow.Controls.Add(banner);
            if (!ReadOnlyNow)
            {
                var restoreBtn = new FluentButton
                {
                    Text = "Obnovit stránku", Primary = true, Accent = accent,
                    ForeColor = _dark ? Color.FromArgb(0x0F, 0x17, 0x2A) : Color.White,
                    AutoSize = true, Height = 26, Margin = new(0, 0, 6, 0)
                };
                restoreBtn.Click += (_, _) => RestorePageAction(_page);
                _metaFlow.Controls.Add(restoreBtn);
                if (_page.State == PageState.Trashed)
                {
                    var permBtn = new FluentButton { Text = "Trvale smazat…", Accent = accent, BackColor = _palette.Nav, ForeColor = _palette.Error, AutoSize = true, Height = 26, Margin = new(0, 0, 6, 0) };
                    permBtn.Click += (_, _) => PermanentDeletePageAction(_page);
                    _metaFlow.Controls.Add(permBtn);
                }
            }
        }

        var tags = MemoirKnowledge.TagsOf(Document, _page);
        if (tags.Count > 0)
        {
            show = true;
            foreach (MemoirTag tag in tags)
            {
                Color pillColor = TagDisplayColor(tag.Color);
                var pill = new QuietButton
                {
                    Text = "#" + tag.Name, AutoSize = true, Height = 24, Margin = new(0, 1, 6, 0),
                    AccessibleName = "Štítek " + tag.Name
                };
                pill.ApplyPalette(_palette, _palette.Nav);
                pill.Mark = pillColor;
                pill.Click += (_, _) => ShowPagesWithTag(tag);
                _metaFlow.Controls.Add(pill);
            }
            if (!ReadOnlyNow && _page.State == PageState.Active)
            {
                var editTags = new QuietButton { Text = "+ Štítek", AutoSize = true, Height = 24, Margin = new(0, 1, 4, 0) };
                editTags.ApplyPalette(_palette, _palette.Nav);
                editTags.Click += (_, _) => OpenPageTagsDialog(_page);
                _metaFlow.Controls.Add(editTags);
            }
        }

        bool changed = _metaBar.Visible != show;
        _metaBar.Visible = show;
        _metaFlow.ResumeLayout();
        if (changed) PerformLayout();
    }

    private Color TagDisplayColor(string colorKey) => colorKey switch
    {
        "green" => Color.FromArgb(0x16, 0xa3, 0x4a),
        "yellow" => Color.FromArgb(0xca, 0x8a, 0x04),
        "orange" => Color.FromArgb(0xea, 0x58, 0x0c),
        "pink" => Color.FromArgb(0xdb, 0x27, 0x77),
        "purple" => Color.FromArgb(0x7c, 0x3a, 0xed),
        "teal" => Color.FromArgb(0x0d, 0x94, 0x88),
        "gray" => Color.FromArgb(0x64, 0x74, 0x8b),
        _ => Color.FromArgb(0x25, 0x63, 0xeb)
    };

    // ---- Favorites, Tags, Backlinks & Quick Menus ------------------------------------------------------------------

    internal void ToggleFavoritePage(MemoirPage? page)
    {
        if (page is null || ReadOnlyNow || page.State != PageState.Active) return;
        page.Favorite = !page.Favorite;
        _tree.Rebuild(Document);
        UpdateKnowledgeHeader();
        MarkDirty(null, others: true);
    }

    internal void OpenPageTagsDialog(MemoirPage? page)
    {
        if (page is null || ReadOnlyNow) return;
        Color accent = ModuleIdentity.For(ModuleId).AccentFor(_dark);
        using var dlg = new PageTagsDialog(Document, page, _tokens, accent);
        dlg.ShowDialog(FindForm());
        if (dlg.Changed)
        {
            RefreshMetaBar();
            MarkDirty(page, others: true);
        }
    }

    private void ShowPopupMenu(Control anchor, IEnumerable<(string Text, Action? Action)> items)
    {
        foreach (ToolStripItem old in _kmPopupMenu.Items.Cast<ToolStripItem>().ToArray()) old.Dispose();
        _kmPopupMenu.Items.Clear();
        bool any = false;
        foreach (var (text, action) in items)
        {
            any = true;
            var mi = new ToolStripMenuItem(text.Replace("&", "&&")) { Enabled = action is not null };
            if (action is not null) mi.Click += (_, _) => action();
            _kmPopupMenu.Items.Add(mi);
        }
        if (!any) _kmPopupMenu.Items.Add(new ToolStripMenuItem("Žádné položky") { Enabled = false });
        _kmPopupMenu.Show(anchor, new Point(0, anchor.Height));
    }

    private void ShowFavoritesMenu()
    {
        var items = new List<(string Text, Action? Action)>();
        foreach (var nb in Document.Notebooks)
        {
            foreach (var p in nb.Pages)
            {
                if (p.State == PageState.Active && p.Favorite)
                    items.Add(($"★ {MemoirKnowledge.FormatLocation(nb, p)}", () => OpenPage(p)));
            }
        }
        if (items.Count == 0) items.Add(("Zatím nemáte žádné oblíbené stránky", null));
        ShowPopupMenu(_quickFav, items);
    }

    private void ShowTagsFilterMenu()
    {
        var items = new List<(string Text, Action? Action)>();
        foreach (var tag in (Document.Tags ?? []).OrderBy(t => t.Name, StringComparer.CurrentCultureIgnoreCase))
        {
            int cnt = Document.Notebooks.SelectMany(n => n.Pages).Count(p => p.State == PageState.Active && p.TagIds?.Contains(tag.Id) == true);
            var captured = tag;
            items.Add(($"#{tag.Name} ({cnt})", () => ShowPagesWithTag(captured)));
        }
        if (items.Count == 0) items.Add(("Zatím nejsou vytvořeny žádné štítky", null));
        ShowPopupMenu(_quickTags, items);
    }

    private void ShowPagesWithTag(MemoirTag tag)
    {
        var items = new List<(string Text, Action? Action)>();
        foreach (var nb in Document.Notebooks)
        {
            foreach (var p in nb.Pages)
            {
                if (p.State == PageState.Active && p.TagIds?.Contains(tag.Id) == true)
                    items.Add((MemoirKnowledge.FormatLocation(nb, p), () => OpenPage(p)));
            }
        }
        if (items.Count == 0) items.Add(($"Žádné aktivní stránky se štítkem #{tag.Name}", null));
        ShowPopupMenu(_quickTags, items);
    }

    private void ShowRecentMenu()
    {
        var items = new List<(string Text, Action? Action)>();
        foreach (Guid id in _recentPages)
        {
            if (Document.FindPage(id) is { Page.State: PageState.Active } found)
                items.Add((MemoirKnowledge.FormatLocation(found.Notebook, found.Page), () => OpenPage(found.Page)));
        }
        if (items.Count == 0) items.Add(("Zatím žádné nedávné stránky", null));
        ShowPopupMenu(_quickRecent, items);
    }

    internal void ShowBacklinksMenu()
    {
        if (_page is null) return;
        var items = new List<(string Text, Action? Action)>();
        foreach (var b in MemoirKnowledge.BacklinksOf(Document, _page))
        {
            var captured = b;
            items.Add(($"{MemoirKnowledge.FormatLocation(captured.Notebook, captured.SourcePage)} — {captured.Context}",
                () => { OpenPage(captured.SourcePage); RevealNote(captured.LinkNote); }));
        }
        if (items.Count == 0) items.Add(("Na tuto stránku zatím nic neodkazuje", null));
        ShowPopupMenu(_backlinksButton, items);
    }

    // ---- Internal Links --------------------------------------------------------------------------------------------

    internal void AddInternalLink(NoteBlock? after, NoteBlock? replace)
    {
        if (_page is null || ReadOnlyNow) return;
        (MemoirPage Page, MemoirNote? Note)? picked = PickInternalTarget("Vložit interní odkaz");
        if (picked is not { } chosen) return;
        string target = chosen.Note is not null ? MemoirTarget.ForNote(chosen.Note.Id) : MemoirTarget.ForPage(chosen.Page.Id);
        string title = chosen.Note is not null
            ? (!string.IsNullOrWhiteSpace(chosen.Note.Title) ? $"{chosen.Page.Title} › {chosen.Note.Title}" : chosen.Page.Title)
            : chosen.Page.Title;
        InsertPictures([new(title, _ => Task.FromResult<(Picture?, string?)>((new(null, null, target, title), null)))], after, null, replace);
        UpdateKnowledgeHeader();
    }

    private (MemoirPage Page, MemoirNote? Note)? PickInternalTarget(string title)
    {
        if (InternalLinkOverride is { } answer) return answer(Document);
        Color accent = ModuleIdentity.For(ModuleId).AccentFor(_dark);
        using var dlg = new InternalLinkDialog(title, Document, _tokens, accent, _page?.Id);
        return dlg.ShowDialog(FindForm()) == DialogResult.OK ? dlg.SelectedTarget : null;
    }

    internal void OpenInternalLink(NoteBlock block)
    {
        if (block.Note.Target is not { } target || !MemoirTarget.IsInternal(target)) return;
        ResolvedLink resolved = MemoirKnowledge.ResolveInternalLink(Document, target);
        if (resolved.Found && resolved.Page is not null)
        {
            OpenPage(resolved.Page);
            if (resolved.Note is not null)
            {
                NoteBlock? targetBlock = _blocks.FirstOrDefault(b => b.Note == resolved.Note);
                if (targetBlock is not null)
                {
                    BringIntoView(targetBlock);
                    targetBlock.FocusContent();
                }
            }
            return;
        }
        // Broken target: never silently redirect by title; offer safe re-linking
        if (ReadOnlyNow)
        {
            Tell("Cíl interního odkazu už v poznámkách neexistuje (byl odstraněn).");
            return;
        }
        bool relink = Confirm("Cíl tohoto interního odkazu byl odstraněn nebo není dostupný.\n\nChcete vybrat novou cílovou stránku nebo blok?");
        if (!relink) return;
        if (PickInternalTarget("Vybrat nový cíl odkazu") is not { } chosen) return;
        string newTarget = chosen.Note is not null ? MemoirTarget.ForNote(chosen.Note.Id) : MemoirTarget.ForPage(chosen.Page.Id);
        string newTitle = chosen.Note is not null && !string.IsNullOrWhiteSpace(chosen.Note.Title)
            ? $"{chosen.Page.Title} › {chosen.Note.Title}" : chosen.Page.Title;
        Alter(block, (block.Note.Title, block.Note.Target), (newTitle, newTarget), v => (block.Note.Title, block.Note.Target, block.Note.Text) = (v.Item1, v.Item2, v.Item2!));
        UpdateKnowledgeHeader();
    }

    // ---- Templates, Duplication & Version History ------------------------------------------------------------------

    internal void OpenTemplateGallery(MemoirNotebook? notebook, MemoirPage? parentTopic = null)
    {
        notebook ??= _notebook ?? Document.Notebooks.FirstOrDefault();
        if (notebook is null || ReadOnlyNow) return;
        Color accent = ModuleIdentity.For(ModuleId).AccentFor(_dark);
        using var dlg = new TemplateGalleryDialog(Document, _tokens, accent);
        DialogResult res = dlg.ShowDialog(FindForm());
        if (dlg.TemplatesChanged) MarkDirty(null, others: true);
        if (res != DialogResult.OK || dlg.Chosen is not { } chosen) return;

        MemoirPage page = MemoirTemplates.CreatePageFromTemplate(Document, notebook, chosen.Template, chosen.PageTitle, parentTopic, out string[] warnings);
        _tree.Rebuild(Document);
        OpenPage(page);
        MarkDirty(page, others: true);
        if (warnings.Length > 0) Tell(string.Join("\n", warnings));
    }

    internal void OpenSaveTemplateDialog(MemoirPage? page)
    {
        if (page is null || ReadOnlyNow) return;
        CommitBlocks();
        string? name = Ask("Uložit stránku jako šablonu", "Název šablony:", page.Title);
        if (name is null) return;
        bool includeMedia = page.Notes.Any(n => n.Kind is NoteKind.Image or NoteKind.File)
            && Confirm("Zahrnout do šablony i vložené obrázky a soubory?\n\n(Doporučeno Ne pro obecnou šablonu bez citlivých příloh.)");
        try
        {
            MemoirTemplates.SavePageAsTemplate(Document, page, name, $"Vytvořeno ze stránky „{page.Title}“", includeText: true, includeMedia: includeMedia);
            MarkDirty(null, others: true);
            Tell($"Šablona „{name}“ byla uložena.");
        }
        catch (InvalidDataException ex) { Tell(ex.Message); }
    }

    internal void DuplicatePageAction(MemoirPage? page)
    {
        if (page is null || NotebookOf(page) is not { } nb || ReadOnlyNow) return;
        CommitBlocks();
        MemoirPage copy = MemoirKnowledge.DuplicatePage(Document, nb, page);
        _tree.Rebuild(Document);
        OpenPage(copy);
        MarkDirty(copy, others: true);
    }

    internal void OpenVersionHistoryDialog(MemoirPage? page)
    {
        if (page is null) return;
        CommitBlocks();
        Color accent = ModuleIdentity.For(ModuleId).AccentFor(_dark);
        using var dlg = new VersionHistoryDialog(page, ReadOnlyNow || page.State == PageState.Trashed, _tokens, accent);
        dlg.ShowDialog(FindForm());
        if (dlg.PageModified)
        {
            _tree.Rebuild(Document);
            if (page == _page)
            {
                ClearCanvas();
                _page = null;
                ShowPage(page);
            }
            MarkDirty(page, others: true);
            Flush();
        }
    }

    // ---- Reversible Archive & Trash --------------------------------------------------------------------------------

    internal void ArchivePageAction(MemoirPage? page)
    {
        if (page is null || NotebookOf(page) is not { } nb || ReadOnlyNow || page.State != PageState.Active) return;
        CommitBlocks();
        MemoirKnowledge.ArchivePage(Document, nb, page, DateTimeOffset.Now);
        LeaveArchivedOrTrashedPage(nb, page);
    }

    internal void TrashPageAction(MemoirPage? page)
    {
        if (page is null || NotebookOf(page) is not { } nb || ReadOnlyNow || page.State == PageState.Trashed) return;
        CommitBlocks();
        MemoirKnowledge.TrashPage(Document, nb, page, DateTimeOffset.Now);
        LeaveArchivedOrTrashedPage(nb, page);
    }

    private void LeaveArchivedOrTrashedPage(MemoirNotebook nb, MemoirPage moved)
    {
        _tree.Rebuild(Document);
        if (_page == moved || (_page is not null && _page.State != PageState.Active))
        {
            ClearCanvas();
            _page = null;
            ShowPage(InOrder(nb).FirstOrDefault());
        }
        MarkDirty(null, others: true);
        Flush();
    }

    internal void RestorePageAction(MemoirPage? page)
    {
        if (page is null || ReadOnlyNow || page.State == PageState.Active) return;
        RestorePageResult res = MemoirKnowledge.RestorePage(Document, page);
        _tree.Rebuild(Document);
        OpenPage(res.RestoredPage);
        MarkDirty(res.RestoredPage, others: true);
        Flush();
        Tell(res.Message);
    }

    internal void PermanentDeletePageAction(MemoirPage? page)
    {
        if (page is null || ReadOnlyNow || page.State != PageState.Trashed) return;
        if (!Confirm($"Trvale odstranit stránku „{page.Title}“ z koše?\n\nTuto akci nelze vrátit.")) return;
        MemoirNotebook? nb = NotebookOf(page);
        MemoirKnowledge.PermanentlyDeleteTrashed(Document, page);
        _tree.Rebuild(Document);
        if (_page == page)
        {
            ClearCanvas();
            _page = null;
            ShowPage(nb is not null ? InOrder(nb).FirstOrDefault() : null);
        }
        MarkDirty(null, others: true);
        Flush();
    }

    internal void OpenArchiveTrashDialog(bool startOnTrash)
    {
        Color accent = ModuleIdentity.For(ModuleId).AccentFor(_dark);
        using var dlg = new ArchiveTrashDialog(Document, ReadOnlyNow, startOnTrash, _tokens, accent);
        dlg.ShowDialog(FindForm());
        if (dlg.Changed)
        {
            _tree.Rebuild(Document);
            if (_page is not null && Document.FindPage(_page.Id) is null)
            {
                ClearCanvas();
                _page = null;
                ShowPage(_notebook is not null ? InOrder(_notebook).FirstOrDefault() : null);
            }
            MarkDirty(null, others: true);
            Flush();
        }
        if (dlg.OpenRequested is { } target) OpenPage(target);
    }

    // ---- Markdown & PDF Exchange -----------------------------------------------------------------------------------

    internal void ExportPageMarkdownAction(MemoirPage? page)
    {
        if (page is null) return;
        CommitBlocks();
        string md = MemoirMarkdown.ExportPage(Document, page, out string[] warnings);
        string safeName = SanitizeFileName(page.Title) + ".md";
        string? path;
        if (SaveOverride is { } save) path = save(safeName);
        else
        {
            using var dlg = new SaveFileDialog { Title = "Exportovat stránku do Markdownu", FileName = safeName, DefaultExt = "md", Filter = "Markdown (*.md)|*.md|Text (*.txt)|*.txt", OverwritePrompt = true };
            path = dlg.ShowDialog(FindForm()) == DialogResult.OK ? dlg.FileName : null;
        }
        if (path is null) return;
        try
        {
            MemoirMarkdown.WriteMarkdownFile(path, md);
            string msg = $"Stránka byla exportována do:\n{path}";
            if (warnings.Length > 0) msg += "\n\nPoznámky k věrnosti:\n• " + string.Join("\n• ", warnings);
            Tell(msg);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or InvalidDataException or ArgumentException)
        {
            Tell("Export do Markdownu se nepodařil.\n\n" + ex.Message);
        }
    }

    internal void ImportMarkdownAction(MemoirNotebook? notebook)
    {
        notebook ??= _notebook ?? Document.Notebooks.FirstOrDefault();
        if (notebook is null || ReadOnlyNow) return;
        string? path;
        if (PickOverride is { } pick) path = pick()?.FirstOrDefault();
        else
        {
            using var dlg = new OpenFileDialog { Title = "Importovat z Markdownu", Filter = "Markdown (*.md;*.markdown;*.txt)|*.md;*.markdown;*.txt|Všechny soubory|*.*" };
            path = dlg.ShowDialog(FindForm()) == DialogResult.OK ? dlg.FileName : null;
        }
        if (path is null) return;
        try
        {
            MarkdownImportResult parsed = MemoirMarkdown.ReadMarkdownFile(path);
            if (PickOverride is null)
            {
                Color accent = ModuleIdentity.For(ModuleId).AccentFor(_dark);
                using var previewDlg = new MarkdownImportPreviewDialog(parsed, _tokens, accent);
                if (previewDlg.ShowDialog(FindForm()) != DialogResult.OK) return;
            }
            var page = new MemoirPage
            {
                Title = MemoirKnowledge.UniquePageTitle(notebook, parsed.Title),
                Modified = DateTimeOffset.Now,
                Mode = PageMode.Page,
                Notes = parsed.Notes
            };
            // Invalid content would stop every further save, so it is refused before it gets among the notes.
            MemoirDocument.Validate(new MemoirDocument { Notebooks = [new MemoirNotebook { Name = notebook.Name, Pages = [page] }] });
            notebook.Pages.Add(page);
            _tree.Rebuild(Document);
            OpenPage(page);
            MarkDirty(page, others: true);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or InvalidDataException or ArgumentException)
        {
            Tell("Import Markdownu se nepodařil.\n\n" + ex.Message);
        }
    }

    internal void ExportPagePdfAction(MemoirPage? page)
    {
        if (page is null) return;
        CommitBlocks();
        string safeName = SanitizeFileName(page.Title) + ".pdf";
        string? path;
        if (SaveOverride is { } save) path = save(safeName);
        else
        {
            using var dlg = new SaveFileDialog { Title = "Exportovat stránku do PDF", FileName = safeName, DefaultExt = "pdf", Filter = "PDF dokument (*.pdf)|*.pdf", OverwritePrompt = true };
            path = dlg.ShowDialog(FindForm()) == DialogResult.OK ? dlg.FileName : null;
        }
        if (path is null) return;
        try
        {
            MemoirPdfExport.WritePdfFile(path, Document, page, _session.Media);
            Tell($"Stránka byla exportována do PDF:\n{path}");
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or InvalidDataException or ArgumentException)
        {
            Tell("Export do PDF se nepodařil.\n\n" + ex.Message);
        }
    }

    private static string SanitizeFileName(string name)
    {
        char[] invalid = Path.GetInvalidFileNameChars();
        string cleaned = new(name.Select(c => invalid.Contains(c) ? '_' : c).ToArray());
        cleaned = cleaned.Trim().Trim('.');
        return cleaned.Length == 0 ? "stranka" : cleaned.Length > 80 ? cleaned[..80] : cleaned;
    }
}
