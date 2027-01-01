using RadimHub.Controls;
using RadimHub.Modules.Memoir.Data;
using RadimHub.VisualIdentity;

namespace RadimHub.Modules.Memoir.UI;

/// <summary>
/// The pinned notes on Home (MEM-02B, working name HomeNotesBoard): one component for every Home layout; the Home container
/// only decides where it sits and how wide it is (<see cref="HeightForWidth"/>). The cards are the notes themselves, edited
/// through the shared <see cref="MemoirSession"/> with the same delayed save as the workspace. Cards keep their place in
/// a simple grid (no moving or resizing on Home); each one can be unpinned or opened in Memoir.
/// </summary>
public sealed class MemoirHomeBoard : Control, IMemoirView
{
    internal const int MinCard = 240, MaxColumns = 4, Gap = 12, MinCardHeight = 150, MaxCardHeight = 260, HeaderHeight = 34;
    private readonly MemoirSession _session;
    private readonly Action<MemoirNote> _open;
    private readonly ToolTip _tips = new();
    private readonly Label _title = new() { Name = "HomeNotesTitle", Text = "Připnuté poznámky", AutoSize = true, UseMnemonic = false };
    private readonly FluentButton _addText = new() { Name = "HomeNotesAddText", Text = "+ Poznámka", AccessibleName = "Nová rychlá poznámka" };
    private readonly FluentButton _addChecklist = new() { Name = "HomeNotesAddChecklist", Text = "+ Checklist", AccessibleName = "Nový rychlý checklist" };
    private readonly Label _status = new() { Name = "HomeNotesStatus", AutoSize = true, UseMnemonic = false, TextAlign = ContentAlignment.MiddleRight };
    private readonly Label _notice = new() { Name = "HomeNotesNotice", AutoSize = false, Visible = false, UseMnemonic = false, Padding = new(8, 6, 8, 6) };
    private readonly Label _empty = new() { Name = "HomeNotesEmpty", AutoSize = false, UseMnemonic = false,
        Text = "Zatím tu nejsou žádné připnuté poznámky. V Memoiru zvolte u poznámky „⋯“ → „Připnout na Domů“." };
    private readonly FluentButton _openMemoir = new() { Name = "HomeNotesOpenMemoir", Text = "Otevřít Memoir", AccessibleName = "Otevřít Memoir" };
    private readonly ContextMenuStrip _menu = new() { Name = "HomeNotesMenu", ShowImageMargin = false };
    private readonly List<NoteBlock> _blocks = [];
    private NoteBlock? _menuNote;
    private bool _dark = true;

    internal MemoirHomeBoard(MemoirSession session, Action<MemoirNote> open, Action openMemoir)
    {
        _session = session;
        _open = open;
        Name = "HomeNotesBoard";
        AccessibleName = "Připnuté poznámky";
        AccessibleRole = AccessibleRole.Grouping;
        TabStop = false;
        SetStyle(ControlStyles.OptimizedDoubleBuffer | ControlStyles.AllPaintingInWmPaint | ControlStyles.ResizeRedraw, true);
        _title.Font = new Font("Segoe UI", 11f, FontStyle.Bold);
        Controls.AddRange([_title, _addText, _addChecklist, _status, _notice, _empty, _openMemoir]);
        _addText.Click += (_, _) => AddQuickNote(NoteKind.Text);
        _addChecklist.Click += (_, _) => AddQuickNote(NoteKind.Checklist);
        _tips.SetToolTip(_addText, "Přidat novou připnutou poznámku přímo na Domů");
        _tips.SetToolTip(_addChecklist, "Přidat nový připnutý checklist přímo na Domů");
        _openMemoir.Click += (_, _) => openMemoir();
        _status.Click += (_, _) => { if (_session.SaveFailed) _session.Flush(); };
        _menu.Items.Add(new ToolStripMenuItem("Otevřít v Memoiru", null, (_, _) => { if (_menuNote is { } block) OpenNote(block); }) { Name = "HomeNotesOpen" });
        _menu.Items.Add(new ToolStripMenuItem("Odepnout z Domů", null, (_, _) => { if (_menuNote is { } block) Unpin(block); }) { Name = "HomeNotesUnpin" });
        ToolStripMenuItem doneLast = new("Hotové dolů", null, (_, _) => { if (_menuNote is { } block) _session.SetDoneLast(block.Note, !_session.DoneLast(block.Note)); }) { Name = "HomeNotesDoneLast" },
            startOver = new("Začít znovu", null, (_, _) => _menuNote?.List?.StartOver()) { Name = "HomeNotesStartOver" };
        _menu.Items.AddRange([doneLast, startOver]);
        _menu.Opening += (_, e) =>
        {
            if (_menuNote is null) { e.Cancel = true; return; }
            _menu.Items["HomeNotesUnpin"]!.Enabled = !_session.ReadOnly;
            _menuNote.ShowListCommands(doneLast, startOver, _session.DoneLast(_menuNote.Note));
            string place = _session.Document.Locate(_menuNote.Note) is { } where ? where.Notebook.Name + " › " + where.Page.Title : "";
            _menu.Items["HomeNotesOpen"]!.Text = place.Length == 0 ? "Otevřít v Memoiru" : "Otevřít v Memoiru (" + Shorten(place) + ")";
        };
        _session.Attach(this);
        VisibleChanged += (_, _) => { if (Visible && !IsDisposed) { _session.CommitAll(); RefreshNotes(); } };
        RefreshNotes();
        StatusChanged();
        ApplyTheme(dark: true, ControlTokens.Dark.Canvas);
    }

    /// <summary>The content height changed (cards added or removed, a notice shown); the Home container lays out again.</summary>
    public event EventHandler? HeightChanged;

    internal IReadOnlyList<NoteBlock> Blocks => _blocks;
    internal ContextMenuStrip Menu => _menu;

    private float DpiScale => DeviceDpi / 96f;
    private int Px(float logical) => (int)Math.Round(logical * DpiScale);

    private static string Shorten(string text) => text.Length > 60 ? text[..59] + "…" : text;

    // ---- Content -----------------------------------------------------------------------------------------------------

    void IMemoirView.CommitEdits()
    {
        foreach (NoteBlock block in _blocks) block.Commit();
    }

    /// <summary>Shows the current pinned notes: removed or unpinned ones go, new pins come, the others reload when changed.</summary>
    public void RefreshNotes()
    {
        if (IsDisposed) return;
        MemoirNote[] pinned = [.. _session.Document.PinnedNotes().Select(entry => entry.Note)];
        bool changed = false;
        foreach (NoteBlock block in _blocks.Where(block => !pinned.Contains(block.Note)).ToArray())
        {
            block.Commit();
            _blocks.Remove(block);
            Controls.Remove(block);
            block.Dispose();
            changed = true;
        }
        for (int index = 0; index < pinned.Length; index++)
        {
            MemoirNote note = pinned[index];
            NoteBlock? block = _blocks.FirstOrDefault(existing => existing.Note == note);
            if (block is null)
            {
                block = Create(note);
                changed = true;
            }
            else block.Reload();
            if (_blocks.IndexOf(block) != index) { _blocks.Remove(block); _blocks.Insert(index, block); changed = true; }
            block.ReadOnly = _session.ReadOnly;
            block.ApplyTheme(_dark);
            block.PerformLayout();
        }
        UpdateEmpty();
        if (changed) { PerformLayout(); HeightChanged?.Invoke(this, EventArgs.Empty); }
        Invalidate(true);
    }

    private NoteBlock Create(MemoirNote note)
    {
        var block = new NoteBlock(note, _tips) { Look = NoteLook.Home, ReadOnly = _session.ReadOnly, TabStop = true };
        _session.Track(block);
        block.LinkChosen += MemoirWorkspace.OpenLink;
        block.Changed += changed => _session.Changed(_session.Document.Locate(changed.Note)?.Page, this);
        block.MenuButton.Click += (_, _) => { _menuNote = block; _menu.Show(block.MenuButton, new Point(0, block.MenuButton.Height)); };
        block.MouseUp += (_, e) => { if (e.Button == MouseButtons.Right) { _menuNote = block; _menu.Show(block, e.Location); } };
        block.PictureOpened += OpenNote;
        block.FaceMenu += (_, at) => { _menuNote = block; _menu.Show((Control?)block.Table ?? block.Face!, at); };
        if (block.Table is { } table) table.Refused += Tell;
        if (block.List is { } list) list.Refused += Tell;
        block.RowOpened += opened => _ = NoteOpener.OpenAsync(_session, opened.Note, Tell);
        block.MouseDoubleClick += (_, e) => { if (e.Y < Px(NoteBlock.Header)) OpenNote(block); };
        _tips.SetToolTip(block.MenuButton, "Otevřít v Memoiru nebo odepnout z Domů");
        _blocks.Add(block);
        Controls.Add(block);
        return block;
    }

    /// <summary>
    /// Undo and redo of the focused card go through the history of its page, so they continue in Memoir and back. The editors'
    /// own shortcuts never run: the history would take them for new typing.
    /// </summary>
    protected override bool ProcessCmdKey(ref Message msg, Keys keyData)
    {
        bool undo = keyData == (Keys.Control | Keys.Z);
        if ((undo || keyData is (Keys.Control | Keys.Y) or (Keys.Control | Keys.Shift | Keys.Z)) && _blocks.FirstOrDefault(block => block.ContainsFocus) is { } block)
        {
            if (!_session.ReadOnly && _session.Document.Locate(block.Note) is { } place && _session.History(place.Page).RunContent(block, undo) is not null)
            {
                block.Reload();
                if (!block.ContainsFocus) block.FocusContent(); // an undone title may hide its box
                _session.Changed(place.Page, this);
            }
            return true;
        }
        return base.ProcessCmdKey(ref msg, keyData);
    }

    private void UpdateEmpty()
    {
        bool empty = _blocks.Count == 0;
        _empty.Visible = _openMemoir.Visible = empty;
    }

    /// <summary>Test seam: receives a message instead of a dialog.</summary>
    [System.ComponentModel.DesignerSerializationVisibility(System.ComponentModel.DesignerSerializationVisibility.Hidden)]
    internal Action<string>? TellOverride { get; set; }

    private void Tell(string text)
    {
        if (TellOverride is { } tell) tell(text);
        else if (!IsDisposed) MessageBox.Show(FindForm(), text, "Memoir", MessageBoxButtons.OK, MessageBoxIcon.Information);
    }

    private void OpenNote(NoteBlock block)
    {
        block.Commit();
        _open(block.Note);
    }

    /// <summary>Unpins a note; the note stays in Memoir as it is.</summary>
    internal void Unpin(NoteBlock block)
    {
        if (_session.ReadOnly) return;
        _session.SetPinned(block.Note, false, this);
        RefreshNotes();
    }

    /// <summary>Creates a new pinned text note or checklist directly from Home and focuses its editor.</summary>
    internal NoteBlock? AddQuickNote(NoteKind kind)
    {
        if (_session.ReadOnly || IsDisposed) return null;
        _session.CommitAll();
        MemoirDocument doc = _session.Document;
        MemoirNotebook? notebook = doc.Notebooks.FirstOrDefault(nb => nb.Pages.Any(p => p.IsActive))
            ?? doc.Notebooks.FirstOrDefault();
        if (notebook is null)
        {
            notebook = new MemoirNotebook { Name = "Rychlé poznámky" };
            doc.Notebooks.Add(notebook);
        }
        MemoirPage? page = notebook.Pages.FirstOrDefault(p => p.IsActive);
        if (page is null)
        {
            page = new MemoirPage { Title = "Domů", Mode = PageMode.Page, Modified = DateTimeOffset.Now };
            notebook.Pages.Add(page);
        }
        int offset = (page.Notes.Count % 6) * 28;
        var note = new MemoirNote
        {
            Kind = kind,
            Pinned = true,
            X = 24 + offset,
            Y = 24 + offset,
            Width = 280,
            Height = kind == NoteKind.Checklist ? 180 : 160,
            Items = kind == NoteKind.Checklist ? [new MemoirItem()] : null
        };
        page.Notes.Add(note);
        _session.Changed(page, this, others: true);
        RefreshNotes();
        NoteBlock? block = _blocks.FirstOrDefault(b => b.Note == note);
        block?.FocusContent();
        return block;
    }

    // ---- State -------------------------------------------------------------------------------------------------------

    /// <summary>The save state, a failed write, a blocked file or a restore freeze: visible on Home as in the workspace.</summary>
    public void StatusChanged()
    {
        if (IsDisposed) return;
        ControlTokens tokens = ControlTokens.For(_dark);
        _status.Text = _session.StatusText;
        _status.ForeColor = _session.SaveFailed ? tokens.Error : tokens.Muted;
        _tips.SetToolTip(_status, _session.SaveFailed ? "Klepnutím zkusíte uložit znovu" : null);
        string? notice = _session.SaveFailed
            ? "Poznámky se nepodařilo uložit. " + _session.LastError + " Změny zůstávají otevřené; další úprava nebo klepnutí na stav uložení zkusí uložení znovu."
            : _session.LoadError ?? (_session.Frozen ? "Probíhá obnova dat. Poznámky jsou do jejího dokončení jen pro čtení." : null);
        bool was = _notice.Visible;
        _notice.Text = notice ?? "";
        _notice.ForeColor = _session.SaveFailed || _session.LoadError is not null ? tokens.Error : tokens.Text;
        _notice.Visible = notice is not null;
        _addText.Enabled = _addChecklist.Enabled = !_session.ReadOnly;
        foreach (NoteBlock block in _blocks) block.ReadOnly = _session.ReadOnly;
        if (was != _notice.Visible || _notice.Visible) { PerformLayout(); HeightChanged?.Invoke(this, EventArgs.Empty); }
    }

    public void ApplyTheme(bool dark, Color canvas)
    {
        _dark = dark;
        ControlTokens tokens = ControlTokens.For(dark);
        Color accent = ModuleIdentity.For(MemoirWorkspace.ModuleId).AccentFor(dark);
        BackColor = _title.BackColor = _status.BackColor = _empty.BackColor = canvas;
        _title.ForeColor = tokens.Text;
        _empty.ForeColor = tokens.Muted;
        _notice.BackColor = tokens.Panel;
        foreach (FluentButton button in new[] { _addText, _addChecklist, _openMemoir })
        {
            button.BackColor = canvas; button.ForeColor = tokens.Text; button.Accent = accent; button.Invalidate();
        }
        _menu.Renderer = new MemoirMenuRenderer(MemoirPalette.For(dark)); _menu.ForeColor = tokens.Text;
        foreach (NoteBlock block in _blocks) block.ApplyTheme(dark);
        StatusChanged();
        Invalidate(true);
    }

    // ---- Layout ------------------------------------------------------------------------------------------------------

    /// <summary>The height the board needs at the given width (physical px), for the Home container.</summary>
    public int HeightForWidth(int width) => Arrange(width, apply: false);

    protected override void OnLayout(LayoutEventArgs levent)
    {
        base.OnLayout(levent);
        Arrange(Width, apply: true);
    }

    /// <summary>A file or a link needs only its row.</summary>
    private int CardHeight(NoteBlock block) => Px(block.Row is null ? Math.Clamp(block.Note.Height, MinCardHeight, MaxCardHeight) : MemoirDocument.RowHeight);

    private int Arrange(int width, bool apply)
    {
        int gap = Px(Gap), y = 0;
        int header = Px(HeaderHeight);
        int btnW = Px(108), btnH = Px(28), btnGap = Px(8);
        int titleW = _title.PreferredSize.Width;
        int statusW = _status.PreferredSize.Width;
        bool inlineButtons = titleW + Px(14) + btnW * 2 + btnGap + Px(12) + statusW <= width;
        if (apply)
        {
            _title.Location = new(0, (header - _title.Height) / 2);
            _status.Location = new(Math.Max(_title.Right + Px(12), width - _status.Width), (header - _status.Height) / 2);
            if (inlineButtons)
            {
                int bx = _title.Right + Px(14), by = (header - btnH) / 2;
                _addText.SetBounds(bx, by, btnW, btnH);
                _addChecklist.SetBounds(bx + btnW + btnGap, by, btnW, btnH);
            }
            else
            {
                int by = header + Px(4);
                _addText.SetBounds(0, by, btnW, btnH);
                _addChecklist.SetBounds(btnW + btnGap, by, btnW, btnH);
            }
        }
        y += inlineButtons ? header + Px(4) : header + Px(4) + btnH + Px(6);
        if (_notice.Visible)
        {
            int height = TextRenderer.MeasureText(_notice.Text, _notice.Font, new Size(Math.Max(1, width - Px(16)), 0),
                TextFormatFlags.WordBreak).Height + Px(12);
            if (apply) _notice.SetBounds(0, y, width, height);
            y += height + Px(8);
        }
        if (_blocks.Count == 0)
        {
            int text = TextRenderer.MeasureText(_empty.Text, _empty.Font, new Size(Math.Max(1, width), 0), TextFormatFlags.WordBreak).Height;
            if (apply)
            {
                _empty.SetBounds(0, y, width, text);
                _openMemoir.SetBounds(0, y + text + Px(8), Px(150), Px(34));
            }
            return y + text + Px(8) + Px(34);
        }
        int columns = Math.Clamp((width + gap) / (Px(MinCard) + gap), 1, Math.Min(MaxColumns, _blocks.Count));
        int card = Math.Max(1, (width - (columns - 1) * gap) / columns);
        for (int start = 0; start < _blocks.Count; start += columns)
        {
            int row = _blocks.Skip(start).Take(columns).Max(CardHeight);
            for (int column = 0; column < columns && start + column < _blocks.Count; column++)
                if (apply) _blocks[start + column].SetBounds(column * (card + gap), y, card, _blocks[start + column].Row is null ? row : CardHeight(_blocks[start + column]));
            y += row + gap;
        }
        return y - gap;
    }

    protected override void Dispose(bool disposing)
    {
        Font title = _title.Font;
        if (disposing)
        {
            _session.Detach(this);
            _tips.Dispose();
            _menu.Dispose();
        }
        base.Dispose(disposing);
        if (disposing) title.Dispose();
    }
}
