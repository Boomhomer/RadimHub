using System.Globalization;
using RadimHub.Controls;
using RadimHub.Modules.Memoir.Data;
using RadimHub.VisualIdentity;

namespace RadimHub.Modules.Memoir.UI;

/// <summary>
/// Memoir workspace (RH-079 MEM-01): notebooks in the module sidebar, the pages of the selected notebook next to it and
/// the largest area for the page canvas with its text blocks and sticky notes. Changes save automatically after a short
/// delay and always on a page change, tab close and shutdown; a failed save keeps everything in memory and says so.
/// Since MEM-02 the data, the delayed save and the save state belong to the shared <see cref="MemoirSession"/>, which the
/// Home board edits as well; the workspace is one of its views.
/// </summary>
internal sealed class MemoirWorkspace : UserControl, IMemoirView
{
    internal const string ModuleId = "Memoir";
    internal const int SaveDelay = MemoirSession.SaveDelay, PagesWide = 220, PagesNarrow = 180, NarrowBelow = 1000;
    private static readonly Color StickyText = Color.FromArgb(31, 41, 55), StickyMuted = Color.FromArgb(75, 85, 99);

    private readonly MemoirSession _session;
    private readonly bool _ownsSession;
    private readonly Func<string, string, bool> _offerCopy;
    private readonly ToolTip _tips = new();
    private readonly TableLayoutPanel _layout = new() { Dock = DockStyle.Fill, ColumnCount = 3, RowCount = 1, Margin = Padding.Empty };
    private readonly ModuleSidebar _sidebar;
    private readonly ModuleSidebarStack _notebooks = new() { Name = "MemoirNotebooks", Padding = new(0, 4, 0, 0) };
    private readonly FluentButton _addNotebook = new() { Name = "MemoirAddNotebook", Text = "+ Nový blok", AccessibleName = "Nový poznámkový blok" };
    private readonly FluentButton _notebookMenuButton = new() { Name = "MemoirNotebookMenu", Text = "⋯", AccessibleName = "Možnosti bloku" };
    private readonly TableLayoutPanel _pagesPanel = new() { Dock = DockStyle.Fill, ColumnCount = 3, RowCount = 2, Margin = Padding.Empty, Padding = new(10, 12, 10, 10) };
    private readonly Label _pagesTitle = new() { Text = "Stránky", AutoSize = true, Anchor = AnchorStyles.Left, Font = new Font("Segoe UI", 11f, FontStyle.Bold) };
    private readonly FluentButton _addPage = new() { Name = "MemoirAddPage", Text = "+", AccessibleName = "Nová stránka", Size = new(34, 32) };
    private readonly FluentButton _pageMenuButton = new() { Name = "MemoirPageMenu", Text = "⋯", AccessibleName = "Možnosti stránky", Size = new(34, 32) };
    private readonly ListBox _pages = new() { Name = "MemoirPages", BorderStyle = BorderStyle.None, DrawMode = DrawMode.OwnerDrawFixed, IntegralHeight = false, AccessibleName = "Stránky bloku" };
    private readonly TableLayoutPanel _editor = new() { Dock = DockStyle.Fill, ColumnCount = 2, RowCount = 4, Margin = Padding.Empty, Padding = new(16, 12, 16, 0) };
    private readonly Label _pageTitle = new() { Name = "MemoirPageTitle", AutoEllipsis = true, Dock = DockStyle.Fill, Font = new Font("Segoe UI", 13f, FontStyle.Bold), TextAlign = ContentAlignment.MiddleLeft, UseMnemonic = false };
    private readonly Label _status = new() { Name = "MemoirSaveState", AutoSize = true, Anchor = AnchorStyles.Right, Text = "Uloženo" };
    private readonly FlowLayoutPanel _toolbar = new() { Name = "MemoirToolbar", AutoSize = true, Dock = DockStyle.Fill, WrapContents = true, Margin = new(0, 4, 0, 6) };
    private readonly FluentButton _addText = new() { Name = "MemoirAddText", Text = "+ Textový blok", Size = new(128, 34) };
    private readonly FluentButton _addSticky = new() { Name = "MemoirAddSticky", Text = "+ Lístek", Size = new(92, 34) };
    private readonly FluentButton _bold = new() { Name = "MemoirBold", Text = "B", AccessibleName = "Tučné (Ctrl+B)", Size = new(36, 34) };
    private readonly FluentButton _italic = new() { Name = "MemoirItalic", Text = "I", AccessibleName = "Kurzíva (Ctrl+I)", Size = new(36, 34) };
    private readonly FluentButton _underline = new() { Name = "MemoirUnderline", Text = "U", AccessibleName = "Podtržení (Ctrl+U)", Size = new(36, 34) };
    private readonly FluentButton _bullets = new() { Name = "MemoirBullets", Text = "• Odrážky", AccessibleName = "Odrážky (Ctrl+Shift+L)", Size = new(92, 34) };
    private readonly FluentTextBox _search = new() { Name = "MemoirSearch", PlaceholderText = "Hledat v poznámkách", AccessibleName = "Hledat v poznámkách", Width = 220 };
    private readonly Label _notice = new() { Name = "MemoirNotice", AutoSize = true, Dock = DockStyle.Fill, Visible = false, Padding = new(10, 8, 10, 8), Margin = new(0, 0, 0, 8), UseMnemonic = false };
    private readonly CanvasPanel _canvas = new() { Name = "MemoirCanvas", Dock = DockStyle.Fill, AutoScroll = true, Margin = Padding.Empty, TabStop = false };
    private readonly Label _hint = new() { Name = "MemoirHint", AutoSize = true, UseMnemonic = false };
    private readonly ContextMenuStrip _notebookMenu = new() { Name = "MemoirNotebookContext", ShowImageMargin = false };
    private readonly ContextMenuStrip _pageMenu = new() { Name = "MemoirPageContext", ShowImageMargin = false };
    private readonly ContextMenuStrip _noteMenu = new() { Name = "MemoirNoteContext" };
    private readonly ContextMenuStrip _results = new() { Name = "MemoirResults", ShowImageMargin = false, ShowItemToolTips = true };
    private readonly WorkspaceBackdrop _backdrop;
    private readonly List<NoteBlock> _blocks = [];
    private readonly Dictionary<MemoirNotebook, MemoirPage> _lastPage = [];
    private MemoirNotebook? _notebook;
    private MemoirPage? _page;
    private NoteBlock? _active, _menuNote;
    private ControlTokens _tokens = ControlTokens.Dark;
    private bool _dark = true, _switching;

    /// <summary>A workspace with its own session (tests and a module without the shared one).</summary>
    public MemoirWorkspace(string dataDirectory, Func<IDisposable>? enterWriter = null, Func<string, string, bool>? offerCopy = null)
        : this(new MemoirSession(dataDirectory, enterWriter), offerCopy, ownsSession: true) { }

    internal MemoirWorkspace(MemoirSession session, Func<string, string, bool>? offerCopy, bool ownsSession = false)
    {
        Name = "MemoirWorkspace";
        AutoScaleDimensions = new(96, 96);
        AutoScaleMode = AutoScaleMode.Dpi;
        Font = new Font("Segoe UI", 10f);
        MinimumSize = new(ModuleLayoutTokens.SidebarWidth + PagesNarrow + 380, 420);
        _offerCopy = offerCopy ?? OfferCopy;
        _session = session;
        _ownsSession = ownsSession;

        var footer = new TableLayoutPanel { ColumnCount = 2, RowCount = 1, Margin = Padding.Empty };
        footer.ColumnStyles.Add(new(SizeType.Percent, 100)); footer.ColumnStyles.Add(new(SizeType.Absolute, 46));
        _addNotebook.Dock = _notebookMenuButton.Dock = DockStyle.Fill;
        _addNotebook.Margin = new(0, 0, 4, 0); _notebookMenuButton.Margin = Padding.Empty;
        footer.Controls.Add(_addNotebook, 0, 0); footer.Controls.Add(_notebookMenuButton, 1, 0);
        _sidebar = new ModuleSidebar(new ModuleBrandHeader(ModuleId, "Memoir", "Poznámkové bloky"), _notebooks, footer);

        _pagesPanel.ColumnStyles.Add(new(SizeType.Percent, 100));
        _pagesPanel.ColumnStyles.Add(new(SizeType.AutoSize)); _pagesPanel.ColumnStyles.Add(new(SizeType.AutoSize));
        _pagesPanel.RowStyles.Add(new(SizeType.AutoSize)); _pagesPanel.RowStyles.Add(new(SizeType.Percent, 100));
        _addPage.Margin = new(4, 0, 0, 8); _pageMenuButton.Margin = new(4, 0, 0, 8);
        _pagesPanel.Controls.Add(_pagesTitle, 0, 0); _pagesPanel.Controls.Add(_addPage, 1, 0); _pagesPanel.Controls.Add(_pageMenuButton, 2, 0);
        _pages.Dock = DockStyle.Fill; _pages.Margin = Padding.Empty; _pages.ItemHeight = 46;
        _pagesPanel.Controls.Add(_pages, 0, 1); _pagesPanel.SetColumnSpan(_pages, 3);
        _pagesPanel.Paint += (_, e) =>
        {
            using var edge = new Pen(_tokens.Border);
            e.Graphics.DrawLine(edge, _pagesPanel.Width - 1, 0, _pagesPanel.Width - 1, _pagesPanel.Height);
        };

        _editor.ColumnStyles.Add(new(SizeType.Percent, 100)); _editor.ColumnStyles.Add(new(SizeType.AutoSize));
        _editor.RowStyles.Add(new(SizeType.Absolute, 40)); _editor.RowStyles.Add(new(SizeType.AutoSize));
        _editor.RowStyles.Add(new(SizeType.AutoSize)); _editor.RowStyles.Add(new(SizeType.Percent, 100));
        _editor.Controls.Add(_pageTitle, 0, 0); _editor.Controls.Add(_status, 1, 0);
        var separator1 = new Control { Size = new(12, 34), TabStop = false };
        var separator2 = new Control { Size = new(12, 34), TabStop = false };
        _search.Margin = new(3, 3, 3, 3);
        _toolbar.Controls.AddRange([_addText, _addSticky, separator1, _bold, _italic, _underline, _bullets, separator2, _search]);
        _editor.Controls.Add(_toolbar, 0, 1); _editor.SetColumnSpan(_toolbar, 2);
        _editor.Controls.Add(_notice, 0, 2); _editor.SetColumnSpan(_notice, 2);
        _editor.Controls.Add(_canvas, 0, 3); _editor.SetColumnSpan(_canvas, 2);
        _canvas.Controls.Add(_hint);

        _layout.ColumnStyles.Add(new(SizeType.Absolute, ModuleLayoutTokens.SidebarWidth));
        _layout.ColumnStyles.Add(new(SizeType.Absolute, PagesWide));
        _layout.ColumnStyles.Add(new(SizeType.Percent, 100));
        _layout.RowStyles.Add(new(SizeType.Percent, 100));
        _layout.Controls.Add(_sidebar, 0, 0); _layout.Controls.Add(_pagesPanel, 1, 0); _layout.Controls.Add(_editor, 2, 0);
        Controls.Add(_layout);

        _backdrop = new WorkspaceBackdrop(_canvas, ModuleId,
            () => _blocks.Where(block => block.Visible).Select(block => block.Bounds).Append(_hint.Visible ? _hint.Bounds : Rectangle.Empty));
        foreach (var (control, tip) in new (Control, string)[]
        {
            (_addNotebook, "Vytvořit poznámkový blok"), (_notebookMenuButton, "Přejmenovat nebo odstranit vybraný blok"),
            (_addPage, "Nová stránka ve vybraném bloku"), (_pageMenuButton, "Přejmenovat, přesunout nebo odstranit stránku"),
            (_addText, "Přidat textový blok na stránku"), (_addSticky, "Přidat barevný lístek na stránku"),
            (_bold, "Tučné (Ctrl+B)"), (_italic, "Kurzíva (Ctrl+I)"), (_underline, "Podtržení (Ctrl+U)"),
            (_bullets, "Odrážky (Ctrl+Shift+L)"), (_search, "Hledat v názvech a textu poznámek (Enter)")
        }) _tips.SetToolTip(control, tip);
        _bold.Font = new Font("Segoe UI", 10f, FontStyle.Bold);
        _italic.Font = new Font("Segoe UI", 10f, FontStyle.Italic);
        _underline.Font = new Font("Segoe UI", 10f, FontStyle.Underline);

        BuildMenus();
        Wire();
        _session.Attach(this);
        if (_session.LoadError is not null) ShowNotice(_session.LoadError, error: true);
        RebuildNotebooks();
        SelectNotebook(Document.Notebooks.FirstOrDefault());
        UpdateCommands();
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
    internal ListBox PageList => _pages;
    internal FluentTextBox SearchBox => _search;
    internal ContextMenuStrip Results => _results;
    /// <summary>Test seam: answers rename prompts instead of a dialog (null cancels).</summary>
    [System.ComponentModel.DesignerSerializationVisibility(System.ComponentModel.DesignerSerializationVisibility.Hidden)]
    internal Func<string, string, string?>? PromptOverride { get; set; }
    /// <summary>Test seam: answers delete confirmations instead of a dialog.</summary>
    [System.ComponentModel.DesignerSerializationVisibility(System.ComponentModel.DesignerSerializationVisibility.Hidden)]
    internal Func<string, bool>? ConfirmOverride { get; set; }

    private float DpiScale => DeviceDpi / 96f;
    private int Px(float logical) => (int)Math.Round(logical * DpiScale);
    private int Logical(int device) => (int)Math.Round(device / DpiScale);

    // ---- Wiring and menus ---------------------------------------------------------------------------------------

    private void Wire()
    {
        _addNotebook.Click += (_, _) => NewNotebook();
        _notebookMenuButton.Click += (_, _) => { if (_notebook is not null) _notebookMenu.Show(_notebookMenuButton, new Point(0, _notebookMenuButton.Height)); };
        _addPage.Click += (_, _) => NewPage();
        _pageMenuButton.Click += (_, _) => { if (_page is not null) _pageMenu.Show(_pageMenuButton, new Point(0, _pageMenuButton.Height)); };
        _addText.Click += (_, _) => AddNote(NoteKind.Text);
        _addSticky.Click += (_, _) => AddNote(NoteKind.Sticky);
        _bold.Click += (_, _) => Format(block => block.ToggleStyle(FontStyle.Bold));
        _italic.Click += (_, _) => Format(block => block.ToggleStyle(FontStyle.Italic));
        _underline.Click += (_, _) => Format(block => block.ToggleStyle(FontStyle.Underline));
        _bullets.Click += (_, _) => Format(block => block.ToggleBullet());
        _pages.SelectedIndexChanged += (_, _) => { if (!_switching && _pages.SelectedItem is MemoirPage page) ShowPage(page); };
        _pages.DrawItem += DrawPage;
        _pages.DoubleClick += (_, _) => RenamePage();
        _pages.ContextMenuStrip = _pageMenu;
        _pages.MouseDown += (_, e) =>
        {
            if (e.Button != MouseButtons.Right) return;
            int index = _pages.IndexFromPoint(e.Location);
            if (index >= 0) _pages.SelectedIndex = index;
        };
        _pages.KeyDown += (_, e) =>
        {
            if (e.KeyCode == Keys.F2) { RenamePage(); e.Handled = true; }
            else if (e.KeyCode == Keys.Delete) { DeletePage(); e.Handled = true; }
        };
        _pageMenu.Opening += (_, e) => { if (_page is null || ReadOnlyNow) e.Cancel = true; else FillMoveMenu(); };
        _notebookMenu.Opening += (_, e) => { if (_notebook is null || ReadOnlyNow) e.Cancel = true; };
        _search.KeyDown += (_, e) =>
        {
            if (e.KeyCode == Keys.Enter) { RunSearch(); e.SuppressKeyPress = true; }
            else if (e.KeyCode == Keys.Escape && _search.Text.Length > 0) { _search.Clear(); e.SuppressKeyPress = true; }
        };
        _canvas.MouseDown += (_, _) => _canvas.Focus();
        _canvas.Scroll += (_, _) => _canvas.Invalidate();
        _status.Click += (_, _) => { if (_session.SaveFailed) Flush(); };
        // Switching from the Home board: its typed text first, then this view shows the current notes.
        VisibleChanged += (_, _) => { if (Visible && !IsDisposed) { _session.CommitAll(); RefreshNotes(); } };
        SizeChanged += (_, _) => UpdateColumns();
        DpiChangedAfterParent += (_, _) => { UpdateColumns(); PlaceBlocks(); };
    }

    private void BuildMenus()
    {
        _notebookMenu.Items.Add(new ToolStripMenuItem("Přejmenovat blok…", null, (_, _) => RenameNotebook()) { Name = "MemoirRenameNotebook", ShortcutKeyDisplayString = "F2" });
        _notebookMenu.Items.Add(new ToolStripMenuItem("Odstranit blok…", null, (_, _) => DeleteNotebook()) { Name = "MemoirDeleteNotebook" });
        _pageMenu.Items.Add(new ToolStripMenuItem("Přejmenovat stránku…", null, (_, _) => RenamePage()) { Name = "MemoirRenamePage", ShortcutKeyDisplayString = "F2" });
        _pageMenu.Items.Add(new ToolStripMenuItem("Přesunout do bloku") { Name = "MemoirMovePage" });
        _pageMenu.Items.Add(new ToolStripSeparator());
        _pageMenu.Items.Add(new ToolStripMenuItem("Odstranit stránku…", null, (_, _) => DeletePage()) { Name = "MemoirDeletePage", ShortcutKeyDisplayString = "Delete" });
        var colors = new ToolStripMenuItem("Barva lístku") { Name = "MemoirNoteColor" };
        foreach (string key in MemoirDocument.StickyColors)
        {
            var item = new ToolStripMenuItem(ColorName(key)) { Tag = key, Image = Swatch(StickyColor(key)) };
            item.Click += (_, _) => { if (_menuNote is { } block) SetColor(block, key); };
            colors.DropDownItems.Add(item);
        }
        var pin = new ToolStripMenuItem("Připnout na Domů", null, (_, _) => { if (_menuNote is { } block) TogglePin(block); }) { Name = "MemoirPinNote" };
        _noteMenu.Items.Add(pin);
        _noteMenu.Items.Add(colors);
        _noteMenu.Items.Add(new ToolStripMenuItem("Odstranit poznámku…", null, (_, _) => { if (_menuNote is { } block) DeleteNote(block); }) { Name = "MemoirDeleteNote" });
        _noteMenu.Opening += (_, e) =>
        {
            if (_menuNote is null || ReadOnlyNow) { e.Cancel = true; return; }
            colors.Visible = _menuNote.Note.Kind == NoteKind.Sticky;
            pin.Text = _menuNote.Note.Pinned ? "Odepnout z Domů" : "Připnout na Domů";
            foreach (ToolStripMenuItem item in colors.DropDownItems) item.Checked = Equals(item.Tag, _menuNote.Note.Color);
        };
    }

    private static Bitmap Swatch(Color color)
    {
        var bitmap = new Bitmap(16, 16);
        using Graphics g = Graphics.FromImage(bitmap);
        using var fill = new SolidBrush(color);
        g.FillRectangle(fill, 1, 1, 14, 14);
        g.DrawRectangle(Pens.Gray, 1, 1, 13, 13);
        return bitmap;
    }

    internal static string ColorName(string key) => key switch
    {
        "yellow" => "Žlutá", "green" => "Zelená", "blue" => "Modrá", "pink" => "Růžová", "purple" => "Fialová", _ => "Oranžová"
    };

    internal static Color StickyColor(string? key) => key switch
    {
        "green" => Color.FromArgb(207, 245, 181), "blue" => Color.FromArgb(199, 227, 255), "pink" => Color.FromArgb(255, 209, 232),
        "purple" => Color.FromArgb(227, 212, 255), "orange" => Color.FromArgb(255, 216, 176), _ => Color.FromArgb(255, 243, 163)
    };

    private void UpdateColumns()
    {
        if (_layout.ColumnStyles.Count < 2) return;
        float pages = Width < Px(NarrowBelow) ? PagesNarrow : PagesWide;
        _layout.ColumnStyles[0].Width = Px(ModuleLayoutTokens.SidebarWidth);
        _layout.ColumnStyles[1].Width = Px(pages);
    }

    private void UpdateCommands()
    {
        bool editable = !ReadOnlyNow;
        _addNotebook.Enabled = editable;
        _notebookMenuButton.Enabled = editable && _notebook is not null;
        _addPage.Enabled = editable && _notebook is not null;
        _pageMenuButton.Enabled = editable && _page is not null;
        _addText.Enabled = _addSticky.Enabled = editable && _page is not null;
        _bold.Enabled = _italic.Enabled = _underline.Enabled = _bullets.Enabled = editable && _page is not null;
        _search.Enabled = Document.Notebooks.Count > 0;
    }

    // ---- Notebooks -------------------------------------------------------------------------------------------------

    private void RebuildNotebooks()
    {
        _notebooks.SuspendLayout();
        foreach (Control old in _notebooks.Controls.Cast<Control>().ToArray()) { _notebooks.Controls.Remove(old); old.Dispose(); }
        foreach (MemoirNotebook notebook in Document.Notebooks)
        {
            var item = new ModuleNavigationItem(notebook.Name, DrawNotebookIcon) { Name = "Notebook" + notebook.Id.ToString("N"), Tag = notebook };
            item.Click += (_, _) => SelectNotebook(notebook);
            item.ContextMenuStrip = _notebookMenu;
            item.MouseDown += (_, e) => { if (e.Button == MouseButtons.Right && _notebook != notebook) SelectNotebook(notebook); };
            item.KeyDown += (_, e) => { if (e.KeyCode == Keys.F2) { SelectNotebook(notebook); RenameNotebook(); e.Handled = true; } };
            item.ApplyTheme(ModuleId, _dark);
            item.IsSelected = notebook == _notebook;
            _tips.SetToolTip(item, notebook.Name);
            _notebooks.Controls.Add(item);
        }
        _notebooks.ResumeLayout();
    }

    private static void DrawNotebookIcon(Graphics g, Rectangle box, Color ink)
    {
        g.SmoothingMode = System.Drawing.Drawing2D.SmoothingMode.AntiAlias;
        float w = box.Width, unit = w / 20f;
        using var pen = new Pen(ink, Math.Max(1.2f, 1.6f * unit)) { LineJoin = System.Drawing.Drawing2D.LineJoin.Round };
        var page = new RectangleF(box.X + 5 * unit, box.Y + 2 * unit, 12 * unit, 16 * unit);
        g.DrawRectangle(pen, page.X, page.Y, page.Width, page.Height);
        for (int i = 0; i < 3; i++) g.DrawLine(pen, box.X + 3 * unit, box.Y + (6 + 4 * i) * unit, box.X + 7 * unit, box.Y + (6 + 4 * i) * unit);
    }

    internal void SelectNotebook(MemoirNotebook? notebook)
    {
        if (notebook is not null && notebook == _notebook && _page is not null) return;
        if (!LeavePage()) return;
        _notebook = notebook;
        foreach (ModuleNavigationItem item in _notebooks.Controls.OfType<ModuleNavigationItem>()) item.IsSelected = item.Tag == notebook;
        RebuildPages();
        MemoirPage? page = notebook is null ? null
            : _lastPage.TryGetValue(notebook, out MemoirPage? last) && notebook.Pages.Contains(last) ? last : notebook.Pages.FirstOrDefault();
        ShowPage(page);
    }

    private void NewNotebook()
    {
        if (ReadOnlyNow) return;
        string? name = Ask("Nový poznámkový blok", "Název bloku:", Unique("Nový blok", Document.Notebooks.Select(n => n.Name)));
        if (name is null) return;
        var notebook = new MemoirNotebook { Name = name };
        var page = new MemoirPage { Title = "Nová stránka", Modified = DateTimeOffset.Now };
        notebook.Pages.Add(page);
        Document.Notebooks.Add(notebook);
        RebuildNotebooks();
        SelectNotebook(notebook);
        MarkDirty(page);
    }

    private void RenameNotebook()
    {
        if (_notebook is not { } notebook || ReadOnlyNow) return;
        string? name = Ask("Přejmenovat blok", "Název bloku:", notebook.Name);
        if (name is null || name == notebook.Name) return;
        notebook.Name = name;
        RebuildNotebooks();
        MarkDirty(null, others: true);
    }

    internal void DeleteNotebook()
    {
        if (_notebook is not { } notebook || ReadOnlyNow) return;
        int notes = notebook.Pages.Sum(page => page.Notes.Count);
        if (!Confirm($"Odstranit blok „{notebook.Name}“ včetně {notebook.Pages.Count} stránek a {notes} poznámek?\n\nTuto akci nelze vrátit.")) return;
        int index = Document.Notebooks.IndexOf(notebook);
        ClearCanvas();
        _page = null;
        Document.Notebooks.Remove(notebook);
        _lastPage.Remove(notebook);
        _notebook = null;
        RebuildNotebooks();
        SelectNotebook(Document.Notebooks.Count == 0 ? null : Document.Notebooks[Math.Min(index, Document.Notebooks.Count - 1)]);
        MarkDirty(null, others: true);
        Flush();
    }

    // ---- Pages -----------------------------------------------------------------------------------------------------

    private void RebuildPages()
    {
        _switching = true;
        try
        {
            _pages.BeginUpdate();
            _pages.Items.Clear();
            if (_notebook is not null) foreach (MemoirPage page in _notebook.Pages) _pages.Items.Add(page);
            _pages.SelectedItem = _page is not null && _notebook?.Pages.Contains(_page) == true ? _page : null;
            _pages.EndUpdate();
        }
        finally { _switching = false; }
    }

    private void DrawPage(object? sender, DrawItemEventArgs e)
    {
        if (e.Index < 0 || e.Index >= _pages.Items.Count) return;
        var page = (MemoirPage)_pages.Items[e.Index];
        bool selected = (e.State & DrawItemState.Selected) != 0;
        bool contrast = SystemInformation.HighContrast;
        Color accent = ModuleIdentity.For(ModuleId).AccentFor(_dark);
        Color back = contrast ? selected ? SystemColors.Highlight : SystemColors.Window : selected ? _tokens.Raised : _tokens.Panel;
        Color text = contrast ? selected ? SystemColors.HighlightText : SystemColors.WindowText : _tokens.Text;
        using (var fill = new SolidBrush(back)) e.Graphics.FillRectangle(fill, e.Bounds);
        if (selected && !contrast)
            using (var mark = new SolidBrush(accent)) e.Graphics.FillRectangle(mark, e.Bounds.X, e.Bounds.Y + Px(8), Px(3), e.Bounds.Height - Px(16));
        var titleBox = new Rectangle(e.Bounds.X + Px(12), e.Bounds.Y + Px(5), e.Bounds.Width - Px(16), e.Bounds.Height / 2);
        using var bold = new Font(_pages.Font, FontStyle.Bold);
        TextRenderer.DrawText(e.Graphics, page.Title, bold, titleBox, text, TextFormatFlags.EndEllipsis | TextFormatFlags.NoPrefix | TextFormatFlags.Left);
        string detail = $"{page.Notes.Count} {Plural(page.Notes.Count)} · {page.Modified.LocalDateTime.ToString("d. M. yyyy", CultureInfo.GetCultureInfo("cs-CZ"))}";
        var detailBox = titleBox with { Y = titleBox.Bottom };
        TextRenderer.DrawText(e.Graphics, detail, _pages.Font, detailBox, contrast ? text : _tokens.Muted, TextFormatFlags.EndEllipsis | TextFormatFlags.NoPrefix | TextFormatFlags.Left);
        if ((e.State & DrawItemState.Focus) != 0) ControlPaint.DrawFocusRectangle(e.Graphics, e.Bounds);
    }

    private static string Plural(int count) => count == 1 ? "poznámka" : count is >= 2 and <= 4 ? "poznámky" : "poznámek";

    private void NewPage()
    {
        if (_notebook is not { } notebook || ReadOnlyNow) return;
        string? title = Ask("Nová stránka", "Název stránky:", Unique("Nová stránka", notebook.Pages.Select(p => p.Title)));
        if (title is null) return;
        var page = new MemoirPage { Title = title, Modified = DateTimeOffset.Now };
        notebook.Pages.Add(page);
        if (!LeavePage()) return;
        RebuildPages();
        ShowPage(page);
        MarkDirty(page);
    }

    private void RenamePage()
    {
        if (_page is not { } page || ReadOnlyNow) return;
        string? title = Ask("Přejmenovat stránku", "Název stránky:", page.Title);
        if (title is null || title == page.Title) return;
        page.Title = title;
        _pages.Invalidate();
        UpdatePageTitle();
        MarkDirty(page, others: true);
    }

    internal void DeletePage()
    {
        if (_page is not { } page || _notebook is not { } notebook || ReadOnlyNow) return;
        if (!Confirm(page.Notes.Count == 0 ? $"Odstranit prázdnou stránku „{page.Title}“?"
            : $"Odstranit stránku „{page.Title}“ s {page.Notes.Count} {Plural(page.Notes.Count)}?\n\nTuto akci nelze vrátit.")) return;
        int index = notebook.Pages.IndexOf(page);
        ClearCanvas();
        _page = null;
        notebook.Pages.Remove(page);
        RebuildPages();
        ShowPage(notebook.Pages.Count == 0 ? null : notebook.Pages[Math.Min(index, notebook.Pages.Count - 1)]);
        MarkDirty(null, others: true);
        Flush();
    }

    private void FillMoveMenu()
    {
        var move = (ToolStripMenuItem)_pageMenu.Items["MemoirMovePage"]!;
        foreach (ToolStripItem old in move.DropDownItems.Cast<ToolStripItem>().ToArray()) old.Dispose();
        move.DropDownItems.Clear();
        foreach (MemoirNotebook target in Document.Notebooks.Where(notebook => notebook != _notebook))
            move.DropDownItems.Add(new ToolStripMenuItem(target.Name, null, (_, _) => MovePage(target)) { Tag = target });
        move.Enabled = move.DropDownItems.Count > 0;
    }

    /// <summary>Moves the current page with all its notes to another notebook and follows it there.</summary>
    internal void MovePage(MemoirNotebook target)
    {
        if (_page is not { } page || _notebook is not { } source || target == source || ReadOnlyNow) return;
        if (!LeavePage()) return;
        source.Pages.Remove(page);
        target.Pages.Add(page);
        _lastPage[target] = page;
        _lastPage.Remove(source);
        MarkDirty(page, others: true);
        SelectNotebook(target);
        Flush();
    }

    // ---- Page canvas -----------------------------------------------------------------------------------------------

    /// <summary>Commits the open page and saves pending changes before another page is shown.</summary>
    private bool LeavePage()
    {
        CommitBlocks();
        if (Dirty) Flush(); // a failed save keeps the data in memory; the switch goes on
        return true;
    }

    private void ShowPage(MemoirPage? page)
    {
        if (page == _page && (page is null || _blocks.Count == page.Notes.Count)) { UpdatePageTitle(); UpdateCommands(); return; }
        LeavePage();
        ClearCanvas();
        _page = page;
        if (page is not null && _notebook is not null) _lastPage[_notebook] = page;
        _switching = true;
        try { _pages.SelectedItem = page; }
        finally { _switching = false; }
        _canvas.SuspendLayout();
        _canvas.AutoScrollPosition = Point.Empty;
        if (page is not null) foreach (MemoirNote note in page.Notes) AddBlock(note);
        _canvas.ResumeLayout();
        PlaceBlocks();
        UpdatePageTitle();
        UpdateCommands();
    }

    private void ClearCanvas()
    {
        CommitBlocks();
        foreach (NoteBlock block in _blocks) { _canvas.Controls.Remove(block); block.Dispose(); }
        _blocks.Clear();
        _active = null;
    }

    private void UpdatePageTitle()
    {
        _pageTitle.Text = _page is null ? _notebook is null ? "Memoir" : _notebook.Name : _notebook!.Name + "  ›  " + _page.Title;
        _hint.Text = Document.Notebooks.Count == 0
            ? "Zatím tu nejsou žádné poznámkové bloky.\nVytvořte první tlačítkem „+ Nový blok“ vlevo dole."
            : _page is null ? "Blok nemá žádnou stránku.\nPřidejte ji tlačítkem „+“ v seznamu stránek."
            : "Prázdná stránka.\nPřidejte textový blok nebo barevný lístek z lišty nahoře.";
        _hint.Visible = _page is null || _page.Notes.Count == 0;
        _hint.Location = new(Px(8), Px(8));
        _backdrop.Update();
    }

    private NoteBlock AddBlock(MemoirNote note)
    {
        var block = new NoteBlock(note, _tips) { ReadOnly = ReadOnlyNow };
        block.Changed += BlockChanged;
        block.Placed += BlockPlaced;
        block.Activated += activated => { _active = activated; activated.BringToFront(); };
        block.MenuButton.Click += (_, _) => { _menuNote = block; _noteMenu.Show(block.MenuButton, new Point(0, block.MenuButton.Height)); };
        block.MouseUp += (_, e) => { if (e.Button == MouseButtons.Right) { _menuNote = block; _noteMenu.Show(block, e.Location); } };
        _blocks.Add(block);
        _canvas.Controls.Add(block);
        block.BringToFront();
        ColorBlock(block);
        return block;
    }

    /// <summary>Places every block from its logical position (on open, after a DPI change).</summary>
    private void PlaceBlocks()
    {
        Point scroll = _canvas.AutoScrollPosition;
        foreach (NoteBlock block in _blocks)
            block.SetBounds(Px(block.Note.X) + scroll.X, Px(block.Note.Y) + scroll.Y, Px(block.Note.Width), Px(block.Note.Height));
        UpdateExtent();
    }

    /// <summary>The canvas scrolls far enough to reach every note plus a free margin to move notes further.</summary>
    private void UpdateExtent()
    {
        int right = _blocks.Select(block => block.Note.X + block.Note.Width).DefaultIfEmpty().Max();
        int bottom = _blocks.Select(block => block.Note.Y + block.Note.Height).DefaultIfEmpty().Max();
        _canvas.AutoScrollMinSize = _blocks.Count == 0 ? Size.Empty : new(Px(right + 24), Px(bottom + 24));
        _backdrop.Update();
    }

    private void BlockPlaced(NoteBlock block)
    {
        if (ReadOnlyNow) { PlaceBlocks(); return; }
        Point scroll = _canvas.AutoScrollPosition;
        MemoirNote note = block.Note;
        note.X = Math.Clamp(Logical(block.Left - scroll.X), 0, MemoirDocument.MaxPosition);
        note.Y = Math.Clamp(Logical(block.Top - scroll.Y), 0, MemoirDocument.MaxPosition);
        note.Width = Math.Clamp(Logical(block.Width), MemoirDocument.MinWidth, MemoirDocument.MaxSize);
        note.Height = Math.Clamp(Logical(block.Height), MemoirDocument.MinHeight, MemoirDocument.MaxSize);
        UpdateExtent();
    }

    private void BlockChanged(NoteBlock block) => MarkDirty(_page);

    internal NoteBlock? AddNote(NoteKind kind)
    {
        if (_page is not { } page || ReadOnlyNow) return null;
        Point scroll = _canvas.AutoScrollPosition;
        int step = 28 * (page.Notes.Count % 6);
        var note = new MemoirNote
        {
            Kind = kind, Color = kind == NoteKind.Sticky ? MemoirDocument.StickyColors[page.Notes.Count(n => n.Kind == NoteKind.Sticky) % MemoirDocument.StickyColors.Length] : null,
            X = Logical(-scroll.X) + 24 + step, Y = Logical(-scroll.Y) + 24 + step,
            Width = kind == NoteKind.Sticky ? 240 : 360, Height = kind == NoteKind.Sticky ? 200 : 220
        };
        page.Notes.Add(note);
        NoteBlock block = AddBlock(note);
        PlaceBlocks();
        UpdatePageTitle();
        _pages.Invalidate();
        block.Editor.Focus();
        MarkDirty(page);
        return block;
    }

    internal void DeleteNote(NoteBlock block)
    {
        if (_page is not { } page || ReadOnlyNow) return;
        block.Commit();
        bool content = block.Note.Text.Trim().Length > 0 || block.Note.Title is not null;
        if (content && !Confirm("Odstranit tuto poznámku i s jejím textem?\n\nTuto akci nelze vrátit.")) return;
        page.Notes.Remove(block.Note);
        _blocks.Remove(block);
        _canvas.Controls.Remove(block);
        if (_active == block) _active = null;
        block.Dispose();
        UpdateExtent();
        UpdatePageTitle();
        _pages.Invalidate();
        // A pinned note leaves Home with it; the Home board refreshes now.
        MarkDirty(page, others: true);
    }

    internal void SetColor(NoteBlock block, string key)
    {
        if (block.Note.Kind != NoteKind.Sticky || block.Note.Color == key || ReadOnlyNow) return;
        block.Note.Color = key;
        ColorBlock(block);
        MarkDirty(_page, others: block.Note.Pinned);
    }

    /// <summary>Pins the note to Home or unpins it; the note itself stays where it is.</summary>
    internal void TogglePin(NoteBlock block)
    {
        if (ReadOnlyNow) return;
        _session.SetPinned(block.Note, !block.Note.Pinned, this);
        block.PerformLayout();
        block.Invalidate();
    }

    private void Format(Action<NoteBlock> apply)
    {
        if (_active is not { IsDisposed: false } block || ReadOnlyNow) return;
        apply(block);
        block.Editor.Focus();
    }

    private void ColorBlock(NoteBlock block) => ColorNote(block, _dark);

    /// <summary>The colours of a note in the workspace and on Home: the sticky paper, or the theme surface for a text block.</summary>
    internal static void ColorNote(NoteBlock block, bool dark)
    {
        ControlTokens tokens = ControlTokens.For(dark);
        Color accent = ModuleIdentity.For(ModuleId).AccentFor(dark);
        if (block.Note.Kind == NoteKind.Sticky)
        {
            Color paper = StickyColor(block.Note.Color);
            block.ApplyColors(paper, Shade(paper, .07f), StickyText, StickyMuted, Shade(paper, .28f), Shade(paper, .55f));
        }
        else block.ApplyColors(tokens.Raised, tokens.Panel, tokens.Text, tokens.Muted, tokens.Border, accent);
    }

    private static Color Shade(Color color, float amount) =>
        Color.FromArgb((int)(color.R * (1 - amount)), (int)(color.G * (1 - amount)), (int)(color.B * (1 - amount)));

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
        SetStatus(_session.StatusText, _session.SaveFailed);
        if (_session.SaveFailed)
            ShowNotice("Poznámky se nepodařilo uložit. " + _session.LastError + "\nZměny zůstávají otevřené v Memoiru; další úprava " +
                "nebo klepnutí na stav uložení zkusí uložení znovu.", error: true);
        else if (_session.LoadError is { } load) ShowNotice(load, error: true);
        else if (_session.Frozen) ShowNotice("Probíhá obnova dat. Memoir je do jejího dokončení jen pro čtení.", error: false);
        else _notice.Visible = false;
        foreach (NoteBlock block in _blocks) block.ReadOnly = ReadOnlyNow;
        UpdateCommands();
        _pages.Invalidate();
    }

    /// <summary>
    /// Another view (Home) changed the shared notes: the lists, the open page and its blocks show the current state. Text typed
    /// here and not committed yet stays; a removed notebook, page or note disappears.
    /// </summary>
    public void RefreshNotes()
    {
        if (IsDisposed) return;
        RebuildNotebooks();
        if (_notebook is not null && !Document.Notebooks.Contains(_notebook))
        {
            ClearCanvas();
            _notebook = null; _page = null;
            SelectNotebook(Document.Notebooks.FirstOrDefault());
            return;
        }
        RebuildPages();
        if (_page is not null && (_notebook is null || !_notebook.Pages.Contains(_page) || !_blocks.Select(block => block.Note).SequenceEqual(_page.Notes)))
        {
            MemoirPage? page = _notebook?.Pages.Contains(_page) == true ? _page : _notebook?.Pages.FirstOrDefault();
            ClearCanvas();
            _page = null;
            ShowPage(page);
            return;
        }
        foreach (NoteBlock block in _blocks) { block.Reload(); block.PerformLayout(); ColorBlock(block); }
        UpdatePageTitle();
        UpdateCommands();
    }

    private void SetStatus(string text, bool error)
    {
        _status.Text = text;
        _status.ForeColor = error ? _tokens.Error : _tokens.Muted;
        _tips.SetToolTip(_status, error ? "Klepnutím zkusíte uložit znovu" : null);
    }

    private void ShowNotice(string text, bool error)
    {
        _notice.Text = text;
        _notice.ForeColor = error ? _tokens.Error : _tokens.Text;
        _notice.Visible = true;
    }

    /// <summary>Tab close: saves pending changes; a failed save keeps the tab and the data.</summary>
    internal string? PrepareClose() => _session.PrepareClose();

    /// <summary>Shutdown: saves pending changes; on failure offers the text of the changed pages for the clipboard.</summary>
    internal void Stop() => _session.Stop(_offerCopy);

    private bool OfferCopy(string text, string error) =>
        MessageBox.Show(FindForm(), "Poznámky se nepodařilo uložit.\n\n" + error + "\n\nZkopírovat text změněných stránek do schránky?",
            "Memoir", MessageBoxButtons.YesNo, MessageBoxIcon.Warning) == DialogResult.Yes;

    // ---- Search ----------------------------------------------------------------------------------------------------

    internal void RunSearch()
    {
        CommitBlocks();
        foreach (ToolStripItem old in _results.Items.Cast<ToolStripItem>().ToArray()) old.Dispose();
        _results.Items.Clear();
        IReadOnlyList<MemoirDocument.Hit> hits = Document.Search(_search.Text);
        if (_search.Text.Trim().Length == 0) return;
        if (hits.Count == 0) _results.Items.Add(new ToolStripMenuItem("Nic nenalezeno") { Enabled = false });
        foreach (MemoirDocument.Hit hit in hits)
        {
            string where = hit.Page is null ? "Blok " + hit.Notebook.Name : hit.Notebook.Name + " › " + hit.Page.Title;
            string text = hit.Note is null ? where : where + ":  " + hit.Snippet;
            var item = new ToolStripMenuItem(text.Length > 110 ? text[..109] + "…" : text) { ToolTipText = text };
            item.Click += (_, _) => Reveal(hit);
            _results.Items.Add(item);
        }
        _results.Show(_search, new Point(0, _search.Height));
    }

    /// <summary>Opens the note's page (from Home) and puts the caret into it.</summary>
    internal void RevealNote(MemoirNote note)
    {
        if (Document.Locate(note) is not { } place) return;
        SelectNotebook(place.Notebook);
        if (place.Page != _page) ShowPage(place.Page);
        if (_blocks.FirstOrDefault(block => block.Note == note) is not { } block) return;
        _canvas.ScrollControlIntoView(block);
        block.BringToFront();
        block.Editor.Focus();
    }

    /// <summary>Opens the hit's page and selects the found text in its note.</summary>
    internal void Reveal(MemoirDocument.Hit hit)
    {
        SelectNotebook(hit.Notebook);
        if (hit.Page is not null && hit.Page != _page) ShowPage(hit.Page);
        if (hit.Note is null || _blocks.FirstOrDefault(block => block.Note == hit.Note) is not { } block) return;
        _canvas.ScrollControlIntoView(block);
        block.BringToFront();
        block.Editor.Focus();
        string query = _search.Text.Trim();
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
        Color accent = ModuleIdentity.For(ModuleId).AccentFor(dark);
        BackColor = _tokens.Canvas;
        ForeColor = _tokens.Text;
        _sidebar.ApplyTheme(dark);
        _notebooks.BackColor = _tokens.Panel;
        foreach (ModuleNavigationItem item in _notebooks.Controls.OfType<ModuleNavigationItem>()) item.ApplyTheme(ModuleId, dark);
        _pagesPanel.BackColor = _pages.BackColor = _tokens.Panel;
        _pagesTitle.ForeColor = _pages.ForeColor = _tokens.Text;
        _editor.BackColor = _toolbar.BackColor = _tokens.Canvas;
        _pageTitle.ForeColor = _tokens.Text;
        _status.ForeColor = _session.SaveFailed ? _tokens.Error : _tokens.Muted;
        _notice.BackColor = _tokens.Panel;
        _notice.ForeColor = _tokens.Error;
        _canvas.BackColor = _tokens.Canvas;
        _hint.ForeColor = _tokens.Muted;
        _hint.BackColor = _tokens.Canvas;
        foreach (FluentButton button in new[] { _addNotebook, _notebookMenuButton })
        { button.BackColor = _tokens.Panel; button.ForeColor = _tokens.Text; button.Accent = accent; button.Invalidate(); }
        foreach (FluentButton button in new[] { _addPage, _pageMenuButton })
        { button.BackColor = _tokens.Panel; button.ForeColor = _tokens.Text; button.Accent = accent; button.Invalidate(); }
        foreach (FluentButton button in new[] { _addText, _addSticky, _bold, _italic, _underline, _bullets })
        { button.BackColor = _tokens.Canvas; button.ForeColor = _tokens.Text; button.Accent = accent; button.Invalidate(); }
        _search.BackColor = _tokens.Panel; _search.ForeColor = _tokens.Text; _search.Accent = accent; _search.Invalidate();
        foreach (ContextMenuStrip menu in new[] { _notebookMenu, _pageMenu, _noteMenu, _results })
        { menu.BackColor = _tokens.Raised; menu.ForeColor = _tokens.Text; }
        _backdrop.ApplyTheme(dark);
        foreach (NoteBlock block in _blocks) ColorBlock(block);
        _pages.Invalidate();
        Invalidate(true);
    }

    protected override void Dispose(bool disposing)
    {
        Font[] fonts = [.. new Control[] { this, _pagesTitle, _pageTitle, _bold, _italic, _underline }.Select(control => control.Font)];
        if (disposing)
        {
            _session.Detach(this);
            if (_ownsSession) _session.Dispose();
            _backdrop.Dispose();
            _tips.Dispose();
            foreach (ContextMenuStrip menu in new[] { _notebookMenu, _pageMenu, _noteMenu, _results }) menu.Dispose();
        }
        base.Dispose(disposing);
        if (disposing) foreach (Font font in fonts) font.Dispose();
    }

    /// <summary>The page canvas: double-buffered, scrolling in both directions, painting the module's backdrop.</summary>
    private sealed class CanvasPanel : Panel
    {
        public CanvasPanel() => SetStyle(ControlStyles.OptimizedDoubleBuffer | ControlStyles.AllPaintingInWmPaint | ControlStyles.ResizeRedraw, true);
    }
}
