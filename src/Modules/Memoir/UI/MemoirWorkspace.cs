using System.Globalization;
using RadimHub.Controls;
using RadimHub.Modules.Memoir.Data;
using RadimHub.VisualIdentity;

namespace RadimHub.Modules.Memoir.UI;

/// <summary>
/// Memoir workspace (RH-079, MEM-EW): one navigation panel with the search and the tree of notebooks, topics and subpages,
/// a narrow header with the path and the page mode, and the open page as the largest area. Changes save automatically after
/// a short delay and always on a page change, tab close and shutdown; a failed save keeps everything in memory and says so.
/// The data, the delayed save and the save state belong to the shared <see cref="MemoirSession"/>, which the Home board
/// edits as well; the workspace is one of its views.
/// </summary>
internal sealed partial class MemoirWorkspace : UserControl, IMemoirView
{
    internal const string ModuleId = "Memoir";
    internal const int SaveDelay = MemoirSession.SaveDelay, NavigationWidth = 248, HeaderHeight = 52;

    private readonly MemoirSession _session;
    private readonly bool _ownsSession;
    private readonly Func<string, string, bool> _offerCopy;
    private readonly ToolTip _tips = new();
    private readonly SurfacePanel _nav = new() { Name = "MemoirNavigation", AccessibleName = "Navigace Memoiru" };
    private readonly MemoirSearchField _searchField = new();
    private readonly MemoirTree _tree = new();
    private readonly Label _notebooksTitle = new() { Name = "MemoirNotebooksTitle", Text = "Bloky", AutoSize = true, UseMnemonic = false, Font = new Font("Segoe UI", 9.5f, FontStyle.Bold) };
    private readonly Label _noNotebooks = new() { Name = "MemoirNoNotebooks", Text = "Zatím žádný blok.", AutoSize = true, UseMnemonic = false, Visible = false };
    private readonly QuietButton _addNotebook = new() { Name = "MemoirAddNotebook", Icon = MemoirIcon.Plus, AccessibleName = "Nový blok" };
    private readonly SurfacePanel _header = new() { Name = "MemoirHeader" };
    private readonly QuietButton _toggleNav = new() { Name = "MemoirToggleNavigation", Icon = MemoirIcon.Panel, AccessibleName = "Skrýt nebo zobrazit navigaci" };
    private readonly PathLabel _path = new() { Name = "MemoirPageTitle" };
    private readonly Label _status = new() { Name = "MemoirSaveState", AutoSize = true, Text = "Uloženo", UseMnemonic = false };
    private readonly QuietButton _modePage = new() { Name = "MemoirModePage", Text = "Stránka", Underlined = true, AccessibleRole = AccessibleRole.RadioButton };
    private readonly QuietButton _modeBoard = new() { Name = "MemoirModeBoard", Text = "Nástěnka", Underlined = true, AccessibleRole = AccessibleRole.RadioButton };
    private readonly QuietButton _pageMenuButton = new() { Name = "MemoirPageMenu", Icon = MemoirIcon.Dots, AccessibleName = "Možnosti stránky" };
    private readonly QuietButton _leaveFocus = new() { Name = "MemoirLeaveFocus", Text = "Ukončit soustředění", Icon = MemoirIcon.Close, Visible = false };
    private readonly Label _notice = new() { Name = "MemoirNotice", Visible = false, Padding = new(18, 8, 18, 8), UseMnemonic = false };
    private readonly Panel _stage = new() { Name = "MemoirStage", TabStop = false };
    private readonly CanvasPanel _canvas = new() { Name = "MemoirCanvas", AutoScroll = true, TabStop = false };
    private readonly Label _heading = new() { Name = "MemoirHeading", UseMnemonic = false, Font = new Font("Segoe UI", 24f, FontStyle.Bold), Visible = false };
    private readonly Label _date = new() { Name = "MemoirPageDate", UseMnemonic = false, Visible = false };
    private readonly QuietButton _append = new() { Name = "MemoirAppend", Text = "Pište, nebo znakem / vložte seznam, checklist, lístek či obrázek", Icon = MemoirIcon.Plus, LeftAligned = true, AccessibleName = "Přidat text na konec stránky", Visible = false };
    private readonly Panel _dropLine = new() { Name = "MemoirDropLine", Visible = false, Enabled = false };
    private readonly EmptyState _empty = new() { Visible = false };
    private readonly Label _hint = new() { Name = "MemoirHint", AutoSize = true, UseMnemonic = false };
    private readonly QuietButton _addText = new() { Name = "MemoirAddText", Text = "Text", Icon = MemoirIcon.Text, AccessibleName = "Přidat text" };
    private readonly QuietButton _addSticky = new() { Name = "MemoirAddSticky", Text = "Lístek", Icon = MemoirIcon.Sticky, AccessibleName = "Přidat barevný lístek" };
    private readonly QuietButton _addChecklist = new() { Name = "MemoirAddChecklist", Text = "Checklist", Icon = MemoirIcon.Check, AccessibleName = "Přidat checklist" };
    private readonly QuietButton _addMore = new() { Name = "MemoirAddMore", Text = "Další", Icon = MemoirIcon.Plus, AccessibleName = "Vložit něco dalšího" };
    private readonly QuietButton _gridButton = new() { Name = "MemoirGrid", Text = "Mřížka", Icon = MemoirIcon.Grid, AccessibleName = "Přichytávat k mřížce", AccessibleRole = AccessibleRole.CheckButton };
    private readonly FloatingBar _boardBar, _selectionBar, _zoomBar;
    private readonly ContextMenuStrip _notebookMenu = new() { Name = "MemoirNotebookContext", ShowImageMargin = false };
    private readonly ContextMenuStrip _pageMenu = new() { Name = "MemoirPageContext", ShowImageMargin = false };
    private readonly ContextMenuStrip _noteMenu = new() { Name = "MemoirNoteContext", ShowImageMargin = false };
    private readonly ContextMenuStrip _calloutMenu = new() { Name = "MemoirCalloutContext" };
    private readonly ContextMenuStrip _selectionMenu = new() { Name = "MemoirSelectionContext", ShowImageMargin = false };
    private readonly ContextMenuStrip _insertMenu = new() { Name = "MemoirInsertContext" };
    private readonly ContextMenuStrip _results = new() { Name = "MemoirResults", ShowImageMargin = false, ShowItemToolTips = true };
    private readonly WorkspaceBackdrop _backdrop;
    private readonly List<NoteBlock> _blocks = [];
    private readonly Dictionary<MemoirNotebook, MemoirPage> _lastPage = [];
    private MemoirNotebook? _notebook, _menuNotebook;
    private MemoirPage? _page, _menuPage;
    private NoteBlock? _active, _menuNote, _insertAfter;
    private ControlTokens _tokens = ControlTokens.Dark;
    private MemoirPalette _palette = MemoirPalette.For(true);
    private bool _dark = true, _grid, _navigation = true, _focusMode, _layoutDirty;

    /// <summary>A workspace with its own session (tests and a module without the shared one).</summary>
    public MemoirWorkspace(string dataDirectory, Func<IDisposable>? enterWriter = null, Func<string, string, bool>? offerCopy = null)
        : this(new MemoirSession(dataDirectory, enterWriter), offerCopy, ownsSession: true) { }

    internal MemoirWorkspace(MemoirSession session, Func<string, string, bool>? offerCopy, bool ownsSession = false)
    {
        Name = "MemoirWorkspace";
        AutoScaleDimensions = new(96, 96);
        AutoScaleMode = AutoScaleMode.Dpi;
        Font = new Font("Segoe UI", 10f);
        MinimumSize = new(640, 420);
        _offerCopy = offerCopy ?? OfferCopy;
        _session = session;
        _ownsSession = ownsSession;
        _boardBar = new FloatingBar([_addText, _addChecklist, _addSticky], [_addImage, _addTable, _addMore], [_gridButton]) { Name = "MemoirBoardBar", AccessibleName = "Vkládání na nástěnku", Visible = false };

        _nav.Controls.AddRange([_searchField, _notebooksTitle, _addNotebook, _noNotebooks, _tree]);
        _header.Controls.AddRange([_toggleNav, _path, _status, _modePage, _modeBoard, _pageMenuButton, _leaveFocus]);
        _canvas.Controls.AddRange([_heading, _date, _append, _hint, _empty, _dropLine, _importFrame, _dropFrame]);
        BuildFormatBar();
        BuildMedia();
        BuildTables();
        BuildKnowledgeUi();
        _selectionBar = BuildSelectionBar();
        _zoomBar = BuildZoomBar();
        _stage.Controls.AddRange([_viewer, _formatBar, _pictureBar, _tableBar, _selectionBar, _boardBar, _zoomBar, _canvas]);
        Controls.AddRange([_nav, _header, _notice, _metaBar, _stage]);
        _append.TabIndex = 10_000; // after every note

        // The motif belongs to the empty state only: written pages and boards stay clean, as in the mockups.
        _backdrop = new WorkspaceBackdrop(_canvas, ModuleId, () => _page is { Notes.Count: > 0 } ? [_canvas.ClientRectangle]
            : _canvas.Controls.Cast<Control>().Where(control => control.Visible).Select(control => control.Bounds));
        foreach (var (control, tip) in new (Control, string)[]
        {
            (_addNotebook, "Nový blok"),
            (_toggleNav, "Skrýt nebo zobrazit navigaci"), (_modePage, "Poznámky pod sebou"), (_modeBoard, "Poznámky volně na ploše"),
            (_pageMenuButton, "Možnosti stránky a soustředěný režim"), (_leaveFocus, "Zpět na celé ovládání (Esc)"),
            (_addText, "Přidat text"), (_addChecklist, "Přidat checklist"), (_addSticky, "Přidat barevný lístek"), (_addImage, "Vložit obrázek ze souboru"), (_addTable, "Přidat tabulku"), (_addMore, "Rámeček, soubor, odkaz a další"), (_gridButton, "Přichytávat posun a velikost k mřížce"),
            (_searchField.Box, "Hledat v názvech a textu poznámek (Enter)")
        }) _tips.SetToolTip(control, tip);

        BuildTreeMenus();
        BuildNoteMenus();
        BuildInsertMenu();
        Wire();
        _session.Attach(this);
        MemoirLayout layout = _session.View;
        _navigation = layout.Navigation;
        _gridButton.Active = _grid = layout.Grid;
        _tree.SetCollapsed(layout.Collapsed ?? []);
        _tree.Rebuild(Document);
        MemoirPage? last = Document.Notebooks.SelectMany(notebook => notebook.Pages).FirstOrDefault(page => page.Id == layout.Page);
        if (last is not null) OpenPage(last); else SelectNotebook(Document.Notebooks.FirstOrDefault());
        _layoutDirty = false;
        UpdatePageTitle();
        ApplyTheme(dark: true);
        StatusChanged();
    }

    private bool ReadOnlyNow => _session.ReadOnly;
    internal MemoirSession Session => _session;
    internal MemoirDocument Document => _session.Document;
    internal MemoirStore Store => _session.Store;
    internal MemoirNotebook? CurrentNotebook => _notebook;
    internal MemoirPage? CurrentPage => _page;
    internal IReadOnlyList<NoteBlock> Blocks => _blocks;
    internal bool Dirty => _session.Dirty || _blocks.Any(block => block.ContentDirty);
    internal string StatusText => _status.Text;
    internal Panel Canvas => _canvas;
    internal MemoirTree Tree => _tree;
    internal FluentTextBox SearchBox => _searchField.Box;
    internal ContextMenuStrip Results => _results;
    internal ContextMenuStrip PageMenu => _pageMenu;
    internal ContextMenuStrip NoteMenu => _noteMenu;
    internal bool FocusMode => _focusMode;
    /// <summary>Test seam: answers rename prompts instead of a dialog (null cancels).</summary>
    [System.ComponentModel.DesignerSerializationVisibility(System.ComponentModel.DesignerSerializationVisibility.Hidden)]
    internal Func<string, string, string?>? PromptOverride { get; set; }
    /// <summary>Test seam: answers delete confirmations instead of a dialog.</summary>
    [System.ComponentModel.DesignerSerializationVisibility(System.ComponentModel.DesignerSerializationVisibility.Hidden)]
    internal Func<string, bool>? ConfirmOverride { get; set; }

    private float DpiScale => DeviceDpi / 96f;
    private int Px(float logical) => (int)Math.Round(logical * DpiScale);
    private int Logical(int device) => (int)Math.Round(device / DpiScale);

    // ---- Wiring ----------------------------------------------------------------------------------------------------

    private void Wire()
    {
        _addNotebook.Click += (_, _) => NewNotebook();
        _empty.Action.Click += (_, _) => RunEmptyAction();
        _tree.AddRequested += AddBelow;
        _tree.PageChosen += OpenPage;
        _tree.MenuRequested += ShowTreeMenu;
        _tree.CollapsedChanged += () => _layoutDirty = true;
        _tree.KeyDown += TreeKeyDown;
        _toggleNav.Click += (_, _) => SetNavigation(!_navigation);
        _modePage.Click += (_, _) => SetMode(PageMode.Page);
        _modeBoard.Click += (_, _) => SetMode(PageMode.Board);
        _pageMenuButton.Click += (_, _) => { _menuPage = _page; _pageMenu.Show(_pageMenuButton, new Point(_pageMenuButton.Width, _pageMenuButton.Height), ToolStripDropDownDirection.BelowLeft); };
        _leaveFocus.Click += (_, _) => SetFocusMode(false);
        _append.Click += (_, _) => AddNote(NoteKind.Text);
        _addText.Click += (_, _) => AddNote(NoteKind.Text);
        _addChecklist.Click += (_, _) => AddNote(NoteKind.Checklist);
        _addSticky.Click += (_, _) => AddNote(NoteKind.Sticky);
        _addTable.Click += (_, _) => AddNote(NoteKind.Table);
        _addMore.Click += (_, _) =>
        {
            _slash = _insertAfter = null;
            _insertMenu.Show(_addMore, new Point(0, -Px(4)), ToolStripDropDownDirection.AboveRight);
        };
        _gridButton.Click += (_, _) => SetGrid(!_grid);
        _searchField.Box.KeyDown += (_, e) =>
        {
            if (e.KeyCode == Keys.Enter) { RunSearch(); e.SuppressKeyPress = true; }
            else if (e.KeyCode == Keys.Escape && SearchBox.Text.Length > 0) { SearchBox.Clear(); e.SuppressKeyPress = true; }
        };
        _heading.DoubleClick += (_, _) => RenamePage(_page);
        _canvas.MouseDown += (_, e) => { _canvas.Focus(); if (e.Button == MouseButtons.Left) BeginMarquee(e.Location); };
        _canvas.MouseMove += (_, e) => DragMarquee(e.Location);
        _canvas.MouseUp += (_, _) => EndMarquee(apply: true);
        _canvas.MouseCaptureChanged += (_, _) => { if (!_canvas.Capture) EndMarquee(apply: true); };
        _canvas.ZoomWheel += WheelZoom;
        _canvas.Paint += PaintCanvas;
        _canvas.Scroll += (_, _) => { _canvas.Invalidate(); UpdateFormatBar(); UpdateSelectionBar(); UpdatePictureBar(); UpdateTableBar(); };
        _canvas.MouseWheel += (_, _) => { UpdateSelectionBar(); UpdatePictureBar(); UpdateTableBar(); };
        _canvas.ClientSizeChanged += (_, _) => { if (Flowing) PlaceBlocks(); };
        _canvas.HandleCreated += (_, _) => BeginInvoke(PlaceBlocks); // the height of the text is known only now
        _header.Paint += (_, e) => { if (_page is not null && !Flowing) DrawEdge(e.Graphics, new(0, _header.Height - 1), new(_header.Width, _header.Height - 1)); };
        _nav.Paint += (_, e) => DrawEdge(e.Graphics, new(_nav.Width - 1, 0), new(_nav.Width - 1, _nav.Height));
        foreach (Label label in new[] { _status, _date }) label.Click += (_, _) => { if (_session.SaveFailed) Flush(); };
        // Switching from the Home board: its typed text first, then this view shows the current notes.
        VisibleChanged += (_, _) =>
        {
            if (IsDisposed) return;
            if (Visible) { _session.CommitAll(); RefreshNotes(); }
            else SaveLayout();
        };
        DpiChangedAfterParent += (_, _) => { PerformLayout(); PlaceBlocks(); };
    }

    private void DrawEdge(Graphics g, Point from, Point to)
    {
        using var pen = new Pen(_palette.Line);
        g.DrawLine(pen, from, to);
    }

    protected override bool ProcessCmdKey(ref Message msg, Keys keyData)
    {
        _keyRepeats = (msg.LParam & 1 << 30) != 0;
        try { return RunKey(keyData) || base.ProcessCmdKey(ref msg, keyData); }
        finally { _keyRepeats = false; }
    }

    /// <summary>The shortcuts of the workspace; false leaves the key to the focused control and the Shell.</summary>
    internal bool RunKey(Keys keys)
    {
        if (_viewer.Visible)
        {
            // The page below stays as it is while an image covers it.
            if (keys == Keys.Escape || keys == Keys.Enter && _viewer.Focused) { _viewer.Close(); return true; }
            return keys is (Keys.Control | Keys.Z) or (Keys.Control | Keys.Y) or (Keys.Control | Keys.Shift | Keys.Z) or (Keys.Control | Keys.V);
        }
        if (RunSelectionKey(keys) || RunZoomKey(keys)) return true;
        switch (keys)
        {
            case Keys.Control | Keys.V or Keys.Shift | Keys.Insert: return PastePictures();
            case Keys.Escape when _import is not null: CancelImport(); return true;
            case Keys.Delete when _blocks.Find(block => block.Face is { Focused: true }) is { } face:
                if (!ReadOnlyNow) DeleteNote(face);
                return true;
            case Keys.Alt | Keys.Left or Keys.BrowserBack:
                if (NavigateBack()) return true;
                return false;
            case Keys.Alt | Keys.Right or Keys.BrowserForward:
                if (NavigateForward()) return true;
                return false;
            case Keys.Control | Keys.K:
                SetFocusMode(false);
                SetNavigation(true);
                SearchBox.Focus(); SearchBox.SelectAll();
                return true;
            case Keys.Control | Keys.Z or Keys.Control | Keys.Y or Keys.Control | Keys.Shift | Keys.Z:
                if (SearchBox.Focused) return false;
                RunHistory(undo: keys == (Keys.Control | Keys.Z));
                return true;
            case Keys.F11: SetFocusMode(!_focusMode); return true;
            case Keys.Escape when _focusMode: SetFocusMode(false); return true;
            case Keys.Alt | Keys.Shift | Keys.Up or Keys.Alt | Keys.Shift | Keys.Down:
                int step = (keys & Keys.KeyCode) == Keys.Up ? -1 : 1;
                if (_tree.Focused) { if (_tree.SelectedNode?.Tag is MemoirPage page) ShiftPage(page, step); return true; }
                if (!Flowing || _blocks.FirstOrDefault(block => block.ContainsFocus) is not { } note) return false;
                MoveNote(note, _blocks.IndexOf(note) + step);
                return true;
            default: return false;
        }
    }

    // ---- Layout ----------------------------------------------------------------------------------------------------

    protected override void OnLayout(LayoutEventArgs e)
    {
        base.OnLayout(e);
        if (_boardBar is null || Width == 0 || Height == 0) return;
        bool nav = _navigation && !_focusMode;
        int left = nav ? Px(NavigationWidth) : 0, width = Math.Max(1, Width - left), head = Px(HeaderHeight), pad = Px(10);
        _nav.Visible = nav;
        if (nav)
        {
            _nav.SetBounds(0, 0, left, Height);
            int inner = left - 2 * pad, plus = Px(26), qTop = Px(54), qH = Px(26), top0 = qTop + qH + Px(6), row = Px(30), list = top0 + row + Px(2);
            _searchField.SetBounds(pad, Px(12), inner, Px(36));
            _kmQuickRow.SetBounds(pad, qTop, inner, qH);
            int qx = 0;
            foreach (QuietButton qb in new[] { _quickFav, _quickTags, _quickRecent })
            {
                int qw = Px(30);
                qb.SetBounds(qx, 0, qw, qH);
                qx += qw + Px(3);
            }
            _quickArchive.SetBounds(qx, 0, Math.Max(Px(60), inner - qx), qH);
            _notebooksTitle.Location = new(pad + Px(5), top0 + (row - _notebooksTitle.Height) / 2);
            _addNotebook.SetBounds(pad + inner - Px(4) - plus, top0 + (row - plus) / 2, plus, plus);
            _noNotebooks.Location = new(pad + Px(5), list + Px(6));
            _tree.SetBounds(pad, list, inner, Math.Max(1, Height - list - Px(12)));
        }
        _header.SetBounds(left, 0, width, head);
        _toggleNav.Visible = _navBackBtn.Visible = _navForwardBtn.Visible = !_focusMode;
        // Without a page there is nothing to switch and no menu to open.
        _modePage.Visible = _modeBoard.Visible = _pageMenuButton.Visible = !_focusMode && _page is not null;
        _leaveFocus.Visible = _focusMode;
        int right = width - pad, middle = (head - Px(32)) / 2, x = pad;
        if (_focusMode)
        {
            int leave = _leaveFocus.ContentWidth();
            _leaveFocus.SetBounds(right - leave, middle, leave, Px(32));
            right -= leave + Px(12);
            x = Px(18);
        }
        else
        {
            _toggleNav.SetBounds(x, middle, Px(32), Px(32));
            x += Px(36);
            _navBackBtn.SetBounds(x, middle, Px(28), Px(32));
            x += Px(30);
            _navForwardBtn.SetBounds(x, middle, Px(28), Px(32));
            x += Px(34);
        }
        if (!_focusMode && _page is not null)
        {
            _pageMenuButton.SetBounds(right - Px(32), middle, Px(32), Px(32));
            right -= Px(32) + Px(8);
            if (_favButton.Visible)
            {
                _favButton.SetBounds(right - Px(28), middle, Px(28), Px(32));
                right -= Px(32);
            }
            if (_backlinksButton.Visible)
            {
                int bw = Math.Max(Px(44), _backlinksButton.ContentWidth());
                _backlinksButton.SetBounds(right - bw, middle, bw, Px(32));
                right -= bw + Px(8);
            }
            foreach (QuietButton mode in new[] { _modeBoard, _modePage })
            {
                int tab = mode.ContentWidth();
                mode.SetBounds(right - tab, 0, tab, head - 1);
                right -= tab + Px(16);
            }
        }
        // A flowing page shows the save state below its heading.
        _status.Visible = !Flowing && (_page is not null || _session.SaveFailed);
        if (_status.Visible || !Flowing && _page is not null)
        {
            _status.Location = new(right - _status.Width, (head - _status.Height) / 2);
            right -= _status.Width + Px(12);
        }
        _path.SetBounds(x, 0, Math.Max(1, right - x), head - 1);

        int top = head;
        if (_notice.Visible)
        {
            int height = TextRenderer.MeasureText(_notice.Text, _notice.Font, new Size(Math.Max(1, width - _notice.Padding.Horizontal), 0),
                TextFormatFlags.WordBreak).Height + _notice.Padding.Vertical;
            _notice.SetBounds(left, top, width, height);
            top += height;
        }
        if (_metaBar.Visible)
        {
            int mh = Px(36);
            _metaBar.SetBounds(left, top, width, mh);
            top += mh;
        }
        _stage.SetBounds(left, top, width, Math.Max(1, Height - top));
        _canvas.SetBounds(0, 0, _stage.Width, _stage.Height);
        _viewer.SetBounds(0, 0, _stage.Width, _stage.Height);
        Size empty = _empty.Arrange(_stage.Width - 2 * Px(24));
        _empty.SetBounds((_stage.Width - empty.Width) / 2, Math.Max(Px(16), (_stage.Height - Px(70) - empty.Height) / 2), empty.Width, empty.Height);
        _boardBar.Visible = _page is not null && !Flowing && !_focusMode;
        Size bar = _boardBar.Arrange(_stage.Width - 2 * Px(8));
        // In the middle, or a little to the left when that keeps the zoom beside it.
        int centre = (_stage.Width - bar.Width) / 2, aside = _stage.Width - _zoomBar.Arrange().Width - Px(20) - Px(12) - bar.Width;
        _boardBar.SetBounds(aside >= Px(20) ? Math.Min(centre, aside) : centre, _stage.Height - bar.Height - Px(20), bar.Width, bar.Height);
        PlaceZoomBar();
        _header.Invalidate();
        UpdateFormatBar();
        UpdateSelectionBar();
        UpdatePictureBar();
        UpdateTableBar();
    }

    internal void SetNavigation(bool visible)
    {
        if (_navigation == visible) return;
        _navigation = visible;
        _layoutDirty = true;
        PerformLayout();
    }

    /// <summary>Hides the navigation and the commands around the page. The page, its editors and the caret stay.</summary>
    internal void SetFocusMode(bool on)
    {
        if (_focusMode == on || on && _page is null) return;
        _focusMode = on;
        PerformLayout();
        if (_active is { IsDisposed: false } block) block.FocusContent();
        else if (on) _canvas.Focus();
    }

    /// <summary>Stores how the workspace was left, apart from the notes; never during or after a restore.</summary>
    private void SaveLayout()
    {
        if (!_layoutDirty || _session.Frozen) return;
        Guid[]? recent = _recentPages.Count > 0 ? [.. _recentPages] : null;
        if (_session.SaveView(_session.View with { Navigation = _navigation, Grid = _grid, Page = _page?.Id, Collapsed = [.. _tree.Collapsed], RecentPages = recent })) _layoutDirty = false;
    }

    private void UpdateCommands()
    {
        bool editable = !ReadOnlyNow, open = _page is not null;
        _addNotebook.Enabled = _addNotebook.Visible = _tree.CanAdd = editable;
        _pageMenuButton.Enabled = open;
        _addText.Enabled = _addChecklist.Enabled = _addSticky.Enabled = _addImage.Enabled = _addTable.Enabled = _addMore.Enabled = _append.Enabled = _modePage.Enabled = _modeBoard.Enabled = editable && open;
        _modePage.Active = open && Flowing;
        _modeBoard.Active = open && !Flowing;
        _modePage.AccessibleDescription = _modePage.Active ? "Vybráno" : null;
        _modeBoard.AccessibleDescription = _modeBoard.Active ? "Vybráno" : null;
        _searchField.Box.Enabled = Document.Notebooks.Count > 0;
        UpdateZoomBar();
        UpdateSelectionBar();
        UpdatePictureBar();
        UpdateTableBar();
        UpdateKnowledgeHeader();
    }

    // ---- Saving ----------------------------------------------------------------------------------------------------

    private void CommitBlocks()
    {
        foreach (NoteBlock block in _blocks) block.Commit();
    }

    private void MarkDirty(MemoirPage? page, bool others = false) => _session.Changed(page, this, others);

    /// <summary>Saves pending changes now. False when they could not be saved; they stay in memory.</summary>
    internal bool Flush() => _session.Flush();

    void IMemoirView.CommitEdits() => CommitBlocks();

    /// <summary>The save state, read-only state or restore freeze of the shared session changed.</summary>
    public void StatusChanged()
    {
        if (IsDisposed) return;
        string status = _status.Text;
        SetStatus(_session.StatusText, _session.SaveFailed);
        UpdateDate();
        if (ReadOnlyNow) CancelImport();
        string? notice = _session.SaveFailed
            ? "Poznámky se nepodařilo uložit. " + _session.LastError + "\nZměny zůstávají otevřené v Memoiru; další úprava nebo klepnutí na stav uložení zkusí uložení znovu."
            : _session.LoadError ?? (_session.Frozen ? "Probíhá obnova dat. Memoir je do jejího dokončení jen pro čtení." : null);
        bool relayout = status != _status.Text || _notice.Visible != notice is not null || notice is not null && notice != _notice.Text;
        _notice.Text = notice ?? "";
        _notice.ForeColor = _session.SaveFailed || _session.LoadError is not null ? _palette.Error : _palette.Text;
        _notice.Visible = notice is not null;
        foreach (NoteBlock block in _blocks) block.ReadOnly = ReadOnlyNow;
        UpdateCommands();
        UpdateEmpty();
        if (relayout) PerformLayout();
    }

    /// <summary>
    /// Another view (Home) changed the shared notes: the tree, the open page and its blocks show the current state. Text typed
    /// here and not committed yet stays; a removed notebook, page or note disappears.
    /// </summary>
    public void RefreshNotes()
    {
        if (IsDisposed) return;
        _tree.Rebuild(Document);
        if (_notebook is null && Document.Notebooks.Count > 0)
        {
            SelectNotebook(Document.Notebooks[0]);
            return;
        }
        if (_notebook is not null && !Document.Notebooks.Contains(_notebook))
        {
            ClearCanvas();
            _notebook = null; _page = null;
            SelectNotebook(Document.Notebooks.FirstOrDefault());
            return;
        }
        if (_page is not null && (_notebook is null || !_notebook.Pages.Contains(_page) || !_blocks.Select(block => block.Note).SequenceEqual(_page.Notes)))
        {
            MemoirPage? page = _notebook?.Pages.Contains(_page) == true ? _page : _notebook is null ? null : InOrder(_notebook).FirstOrDefault();
            ClearCanvas();
            _page = null;
            ShowPage(page);
            return;
        }
        foreach (NoteBlock block in _blocks) { block.Reload(); block.PerformLayout(); block.ApplyTheme(_dark); }
        UpdatePageTitle();
        UpdateCommands();
        if (Flowing) PlaceBlocks();
    }

    private void SetStatus(string text, bool error)
    {
        _status.Text = text;
        _status.ForeColor = error ? _palette.Error : _palette.Muted;
        foreach (Label label in new[] { _status, _date }) _tips.SetToolTip(label, error ? "Klepnutím zkusíte uložit znovu" : null);
    }

    /// <summary>Tab close: saves pending changes; a failed save keeps the tab and the data.</summary>
    internal string? PrepareClose() => _session.PrepareClose();

    /// <summary>Shutdown: saves pending changes; on failure offers the text of the changed pages for the clipboard.</summary>
    internal void Stop() => _session.Stop(_offerCopy);

    private bool OfferCopy(string text, string error) =>
        MessageBox.Show(FindForm(), "Poznámky se nepodařilo uložit.\n\n" + error + "\n\nZkopírovat text změněných stránek do schránky?",
            "Memoir", MessageBoxButtons.YesNo, MessageBoxIcon.Warning) == DialogResult.Yes;

    // ---- Search ----------------------------------------------------------------------------------------------------

    internal void RunSearch(bool includeArchiveTrash = false)
    {
        CommitBlocks();
        foreach (ToolStripItem old in _results.Items.Cast<ToolStripItem>().ToArray()) old.Dispose();
        _results.Items.Clear();
        const int maxShown = 40;
        IReadOnlyList<MemoirDocument.Hit> hits = Document.Search(SearchBox.Text, maxShown + 1, includeArchived: includeArchiveTrash, includeTrashed: includeArchiveTrash);
        if (SearchBox.Text.Trim().Length == 0) return;
        if (hits.Count == 0) _results.Items.Add(new ToolStripMenuItem("Nic nenalezeno") { Enabled = false });
        int count = Math.Min(hits.Count, maxShown);
        for (int i = 0; i < count; i++)
        {
            MemoirDocument.Hit hit = hits[i];
            string where = hit.Page is null ? "Blok " + hit.Notebook.Name : MemoirKnowledge.FormatLocation(hit.Notebook, hit.Page);
            string text = hit.Note is null ? where : where + ":  " + hit.Snippet;
            var item = new ToolStripMenuItem(text.Length > 110 ? text[..109] + "…" : text) { ToolTipText = text };
            item.Click += (_, _) => Reveal(hit);
            _results.Items.Add(item);
        }
        if (hits.Count > maxShown)
            _results.Items.Add(new ToolStripMenuItem($"Zobrazeno prvních {maxShown} výsledků — upřesněte hledání") { Enabled = false });
        if (!includeArchiveTrash && Document.Notebooks.SelectMany(n => n.Pages).Any(p => p.State != PageState.Active))
        {
            _results.Items.Add(new ToolStripSeparator());
            var inc = new ToolStripMenuItem("Hledat také v Archivu a Koši");
            inc.Click += (_, _) => RunSearch(includeArchiveTrash: true);
            _results.Items.Add(inc);
        }
        _results.Show(_searchField, new Point(0, _searchField.Height));
    }

    private void BringIntoView(NoteBlock block)
    {
        if (Flowing) { ScrollTo(block.Top, Math.Min(block.Bottom, block.Top + _canvas.ClientSize.Height / 2)); return; }
        _canvas.ScrollControlIntoView(block);
        block.BringToFront();
    }

    /// <summary>Opens the note's page (from Home) and puts the caret into it.</summary>
    internal void RevealNote(MemoirNote note)
    {
        if (Document.Locate(note) is not { } place) return;
        OpenPage(place.Page);
        if (_blocks.FirstOrDefault(block => block.Note == note) is not { } block) return;
        BringIntoView(block);
        block.FocusContent();
    }

    /// <summary>Opens the hit's page and selects the found text in its note.</summary>
    internal void Reveal(MemoirDocument.Hit hit)
    {
        if (hit.Page is null) SelectNotebook(hit.Notebook); else OpenPage(hit.Page);
        if (hit.Note is null || _blocks.FirstOrDefault(block => block.Note == hit.Note) is not { } block) return;
        BringIntoView(block);
        block.FocusContent();
        string query = SearchBox.Text.Trim();
        if (block.List is { } list)
        {
            MemoirItem? found = block.Note.Items!.Find(item => CultureInfo.InvariantCulture.CompareInfo.IndexOf(item.Text, query, CompareOptions.IgnoreCase | CompareOptions.IgnoreNonSpace) >= 0);
            if (found is not null) list.Select(list.RowOf(found.Id));
            return;
        }
        if (block.Table is { } table)
        {
            string[][] rows = block.Note.Table!.Rows;
            for (int i = 0; i < rows.Length; i++)
                if (Array.FindIndex(rows[i], cell => CultureInfo.InvariantCulture.CompareInfo.IndexOf(cell, query, CompareOptions.IgnoreCase | CompareOptions.IgnoreNonSpace) >= 0) is >= 0 and var column) { table.Select(i, column); return; }
            return;
        }
        if (block.Picture is not null) return;
        int index = CultureInfo.InvariantCulture.CompareInfo.IndexOf(block.Editor.Text.AsSpan(), query.AsSpan(),
            CompareOptions.IgnoreCase | CompareOptions.IgnoreNonSpace, out int length);
        if (index >= 0) { block.Editor.Select(index, length); block.Editor.ScrollToCaret(); }
    }

    // ---- Dialogs ---------------------------------------------------------------------------------------------------

    private static string Unique(string name, IEnumerable<string> existing)
    {
        var used = existing.ToHashSet(StringComparer.CurrentCultureIgnoreCase);
        if (!used.Contains(name)) return name;
        for (int i = 2; ; i++) if (!used.Contains($"{name} {i}")) return $"{name} {i}";
    }

    private bool Confirm(string text) => ConfirmOverride?.Invoke(text) ??
        MessageBox.Show(FindForm(), text, "Memoir", MessageBoxButtons.YesNo, MessageBoxIcon.Warning, MessageBoxDefaultButton.Button2) == DialogResult.Yes;

    /// <summary>Asks for a name; returns null when cancelled. Names are trimmed and limited to the stored length.</summary>
    private string? Ask(string title, string caption, string value)
    {
        string? answer = PromptOverride is { } prompt ? prompt(title, value) : ShowPrompt(title, caption, value);
        answer = answer?.Trim();
        if (string.IsNullOrEmpty(answer)) return null;
        return answer.Length > MemoirDocument.MaxName ? answer[..MemoirDocument.MaxName] : answer;
    }

    private string? ShowPrompt(string title, string caption, string value)
    {
        Color accent = ModuleIdentity.For(ModuleId).AccentFor(_dark);
        using var dialog = new Form
        {
            Text = title, Name = "MemoirPrompt", AutoScaleDimensions = new(96, 96), AutoScaleMode = AutoScaleMode.Dpi,
            StartPosition = FormStartPosition.CenterParent, FormBorderStyle = FormBorderStyle.FixedDialog, MaximizeBox = false,
            MinimizeBox = false, ShowInTaskbar = false, Font = new Font("Segoe UI", 10f), ClientSize = new(420, 150),
            BackColor = _tokens.Panel, ForeColor = _tokens.Text
        };
        var label = new Label { Text = caption, AutoSize = true, Location = new(16, 16) };
        var box = new FluentTextBox { Text = value, MaxLength = MemoirDocument.MaxName, Location = new(16, 42), Width = 388, Accent = accent, BackColor = _tokens.Raised, ForeColor = _tokens.Text };
        var ok = new FluentButton { Text = "OK", DialogResult = DialogResult.OK, Primary = true, Accent = accent, Size = new(96, 34), Location = new(200, 100) };
        var cancel = new FluentButton { Text = "Zrušit", DialogResult = DialogResult.Cancel, Accent = accent, Size = new(96, 34), Location = new(308, 100), BackColor = _tokens.Panel, ForeColor = _tokens.Text };
        dialog.Controls.AddRange([label, box, ok, cancel]);
        dialog.AcceptButton = ok; dialog.CancelButton = cancel;
        dialog.Shown += (_, _) => { box.Focus(); box.SelectAll(); };
        DialogResult result = dialog.ShowDialog(FindForm());
        dialog.Font.Dispose();
        return result == DialogResult.OK ? box.Text : null;
    }

    // ---- Theme -----------------------------------------------------------------------------------------------------

    public void ApplyTheme(bool dark)
    {
        _dark = dark;
        _tokens = ControlTokens.For(dark);
        _palette = MemoirPalette.For(dark);
        BackColor = _header.BackColor = _stage.BackColor = _canvas.BackColor = _palette.Page;
        ForeColor = _palette.Text;
        _nav.BackColor = _palette.Nav;
        _searchField.ApplyPalette(_palette);
        _tree.ApplyPalette(_palette);
        _addNotebook.ApplyPalette(_palette, _palette.Nav);
        foreach (Label label in new[] { _notebooksTitle, _noNotebooks }) { label.BackColor = _palette.Nav; label.ForeColor = _palette.Muted; }
        _empty.ApplyPalette(_palette);
        foreach (QuietButton button in new[] { _toggleNav, _modePage, _modeBoard, _pageMenuButton, _leaveFocus, _append }) button.ApplyPalette(_palette, _palette.Page);
        _boardBar.ApplyPalette(_palette);
        _selectionBar.ApplyPalette(_palette);
        _zoomBar.ApplyPalette(_palette);
        ThemeInsertMenu();
        _path.ApplyPalette(_palette);
        foreach (Label label in new[] { _heading, _date, _hint, _status }) label.BackColor = _palette.Page;
        _heading.ForeColor = _palette.Text;
        _hint.ForeColor = _palette.Muted;
        _status.ForeColor = _date.ForeColor = _session.SaveFailed ? _palette.Error : _palette.Muted;
        _notice.BackColor = _palette.Nav;
        _notice.ForeColor = _session.SaveFailed || _session.LoadError is not null ? _palette.Error : _palette.Text;
        _dropLine.BackColor = _palette.Accent;
        PanelScroll.ApplyTheme(_canvas, dark);
        var renderer = new MemoirMenuRenderer(_palette);
        foreach (ContextMenuStrip menu in Menus) { menu.Renderer = renderer; menu.ForeColor = _palette.Text; }
        foreach (ToolStripMenuItem item in ((ToolStripMenuItem)_noteMenu.Items["MemoirNoteColor"]!).DropDownItems)
        {
            item.Image?.Dispose();
            item.Image = Swatch(_palette.Strip((string)item.Tag!));
        }
        _backdrop.ApplyTheme(dark);
        foreach (NoteBlock block in _blocks) block.ApplyTheme(dark);
        ThemeFormatBar();
        ThemeMedia();
        ThemeTables();
        ThemeKnowledgeUi();
        Invalidate(true);
    }

    private ContextMenuStrip[] Menus => [_notebookMenu, _pageMenu, _noteMenu, _calloutMenu, _selectionMenu, _insertMenu, _results, .. FormatMenus, .. TableMenus];

    private static Bitmap Swatch(Color color)
    {
        var bitmap = new Bitmap(16, 16);
        using Graphics g = Graphics.FromImage(bitmap);
        g.SmoothingMode = System.Drawing.Drawing2D.SmoothingMode.AntiAlias;
        using var fill = new SolidBrush(color);
        g.FillEllipse(fill, 2, 2, 12, 12);
        return bitmap;
    }

    protected override void Dispose(bool disposing)
    {
        if (IsDisposed) return; // a closed tab disposes the workspace before its module does
        Font[] fonts = [Font, _heading.Font, _notebooksTitle.Font];
        if (disposing)
        {
            CancelImport();
            SaveLayout();
            _session.Detach(this);
            if (_ownsSession) _session.Dispose();
            _backdrop.Dispose();
            _tips.Dispose();
            foreach (ToolStripMenuItem item in ((ToolStripMenuItem)_noteMenu.Items["MemoirNoteColor"]!).DropDownItems) item.Image?.Dispose();
            foreach (ContextMenuStrip menu in new[] { _insertMenu, _calloutMenu, _colorMenu, _highlightMenu }) foreach (ToolStripItem item in menu.Items) item.Image?.Dispose();
            foreach (ContextMenuStrip menu in Menus) menu.Dispose();
        }
        base.Dispose(disposing);
        if (disposing) foreach (Font font in fonts) font.Dispose();
    }

    /// <summary>
    /// The page canvas: double-buffered and scrolling. On a flowing page a focused note does not pull its whole height into
    /// view, the workspace follows the caret instead.
    /// </summary>
    private sealed class CanvasPanel : Panel
    {
        public CanvasPanel() => SetStyle(ControlStyles.OptimizedDoubleBuffer | ControlStyles.AllPaintingInWmPaint | ControlStyles.ResizeRedraw, true);

        /// <summary>The wheel with Ctrl over the empty surface: its turn and the point of the screen. It never scrolls.</summary>
        public event Action<int, Point>? ZoomWheel;

        protected override void WndProc(ref Message m)
        {
            if (m.Msg == 0x20A && (m.WParam & 8) != 0) ZoomWheel?.Invoke((short)((m.WParam >> 16) & 0xFFFF), new Point((short)(m.LParam & 0xFFFF), (short)((m.LParam >> 16) & 0xFFFF)));
            else base.WndProc(ref m);
        }

        protected override Point ScrollToControl(Control activeControl)
        {
            for (Control? control = activeControl; control is not null && control != this; control = control.Parent)
                if (control is NoteBlock { Look: NoteLook.Page }) return DisplayRectangle.Location;
            return base.ScrollToControl(activeControl);
        }
    }

    private sealed class SurfacePanel : Panel
    {
        public SurfacePanel()
        {
            TabStop = false;
            SetStyle(ControlStyles.OptimizedDoubleBuffer | ControlStyles.AllPaintingInWmPaint | ControlStyles.ResizeRedraw, true);
        }
    }

    /// <summary>The path of the open page: notebook / topic / subpage; a long path shortens from its start.</summary>
    private sealed class PathLabel : Control
    {
        private string[] _parts = [];
        private MemoirPalette _palette = MemoirPalette.For(true);

        public PathLabel()
        {
            SetStyle(ControlStyles.OptimizedDoubleBuffer | ControlStyles.AllPaintingInWmPaint | ControlStyles.UserPaint | ControlStyles.ResizeRedraw, true);
            SetStyle(ControlStyles.Selectable, false);
            AccessibleRole = AccessibleRole.StaticText;
        }

        public void Show(string[] parts)
        {
            _parts = parts;
            AccessibleName = string.Join(" / ", parts);
            Invalidate();
        }

        public void ApplyPalette(MemoirPalette palette) { _palette = palette; BackColor = palette.Page; Invalidate(); }

        protected override void OnPaint(PaintEventArgs e)
        {
            const TextFormatFlags flags = TextFormatFlags.NoPadding | TextFormatFlags.NoPrefix | TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis | TextFormatFlags.SingleLine;
            e.Graphics.Clear(BackColor);
            if (_parts.Length == 0) return;
            using var bold = new Font(Font, FontStyle.Bold);
            int gap = (int)Math.Round(8 * DeviceDpi / 96f);
            int Measure(string text, Font font) => TextRenderer.MeasureText(e.Graphics, text, font, Size.Empty, flags & ~TextFormatFlags.EndEllipsis).Width;
            int slash = Measure("/", Font), last = Measure(_parts[^1], bold), x = 0;
            List<string> parents = [.. _parts[..^1]];
            while (parents.Count > 0 && last + parents.Sum(part => Measure(part, Font) + slash + 2 * gap) > Width)
            {
                if (parents[0] != "…") { parents[0] = "…"; continue; }
                if (parents.Count == 1) break;
                parents.RemoveAt(1);
            }
            foreach (string part in parents)
            {
                int width = Measure(part, Font);
                TextRenderer.DrawText(e.Graphics, part, Font, new Rectangle(x, 0, width, Height), _palette.Muted, flags);
                x += width + gap;
                TextRenderer.DrawText(e.Graphics, "/", Font, new Rectangle(x, 0, slash, Height), _palette.Muted, flags);
                x += slash + gap;
            }
            TextRenderer.DrawText(e.Graphics, _parts[^1], bold, new Rectangle(x, 0, Math.Max(1, Width - x), Height), _palette.Text, flags);
        }
    }
}
