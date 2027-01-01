using System.Globalization;
using RadimHub.Controls;
using RadimHub.Modules.Memoir.Data;

namespace RadimHub.Modules.Memoir.UI;

/// <summary>
/// The open page. Both modes show the same blocks in the same canvas, so switching keeps the editors, their text and undo
/// history: the board places them freely, the page flows them below each other in a readable column.
/// </summary>
internal sealed partial class MemoirWorkspace
{
    internal const int Column = 660, GridStep = 24;
    private const int NoteGap = 22, RowGap = 8;
    private bool _placing;
    private int _dropIndex = -1;
    private (bool, bool, bool, bool, bool)? _emptyState;

    private PageMode Mode => _page?.Mode ?? PageMode.Board;
    private bool Flowing => Mode == PageMode.Page;

    /// <summary>Commits the open page and saves pending changes; a failed save keeps the data in memory and the switch goes on.</summary>
    private void LeavePage()
    {
        CommitBlocks();
        if (Dirty) Flush();
    }

    private void ShowPage(MemoirPage? page)
    {
        if (page == _page && (page is null || _blocks.Count == page.Notes.Count)) { _tree.Show(page); UpdatePageTitle(); UpdateCommands(); return; }
        MemoirPage? previous = _page;
        LeavePage();
        ClearCanvas();
        _page = page;
        if (page is not null && _notebook is not null && page.State == PageState.Active) { _lastPage[_notebook] = page; _layoutDirty = true; }
        _tree.Show(page);
        _canvas.SuspendLayout();
        _canvas.AutoScrollPosition = Point.Empty;
        if (page is not null) foreach (MemoirNote note in page.Notes) AddBlock(note, _blocks.Count);
        _canvas.ResumeLayout();
        TrackPageNavigation(previous, page);
        UpdatePageTitle();
        UpdateCommands();
        PlaceBlocks();
        _canvas.Invalidate();
    }

    private void ClearCanvas()
    {
        CommitBlocks();
        foreach (NoteBlock block in _blocks) { _canvas.Controls.Remove(block); block.Dispose(); }
        _blocks.Clear();
        _active = null;
        _marquee = null;
        UpdateSelectionBar();
    }

    /// <summary>Shows the page as a board or as a flowing page. Notes, their board places and the open editors stay.</summary>
    internal void SetMode(PageMode mode)
    {
        if (_page is not { } page || page.Mode == mode || ReadOnlyNow) return;
        ClearSelection();
        page.Mode = mode;
        _canvas.AutoScrollPosition = Point.Empty;
        foreach (NoteBlock block in _blocks) block.Look = mode == PageMode.Page ? NoteLook.Page : NoteLook.Board;
        foreach (NoteBlock block in _blocks) { block.Zoom = Zoom; if (!Flowing) FitPicture(block); }
        UpdatePageTitle();
        UpdateCommands();
        PlaceBlocks();
        PerformLayout();
        _canvas.Invalidate();
        MarkDirty(null); // the way of showing a page is not a change of its content
    }

    /// <summary>The height of an image on the board follows its width and caption, so nothing of the card stays empty.</summary>
    private static void FitPicture(NoteBlock block)
    {
        if (block.Picture is null) return;
        int height = block.PictureHeight(block.Note.Width);
        if (Math.Abs(height - block.Note.Height) > 1) block.Note.Height = height; // a rounding is no reason to change the note
    }

    private NoteBlock AddBlock(MemoirNote note, int index)
    {
        bool ro = ReadOnlyNow || _page is { State: PageState.Trashed };
        var block = new NoteBlock(note, _tips) { ReadOnly = ro, Look = Flowing ? NoteLook.Page : NoteLook.Board, Snap = SnapToGrid, Zoom = Zoom };
        block.ApplyTheme(_dark);
        _session.Track(block);
        block.Changed += _ => { MarkDirty(_page); UpdateFormatBar(); };
        block.SlashTyped += SlashMenu;
        block.LinkChosen += OpenLink;
        block.PictureOpened += Enlarge;
        block.FaceMenu += (_, at) => ShowNoteMenu(block, (Control?)block.Table ?? block.Face!, at);
        block.RowOpened += OpenOutside;
        block.CalloutPressed += (_, at) => { _menuNote = block; _calloutMenu.Show(block, at); };
        if (block.Picture is { } picture)
        {
            picture.GotFocus += (_, _) => UpdatePictureBar();
            picture.LostFocus += (_, _) => UpdatePictureBar();
        }
        else if (block.HasEditor) AcceptDrops(block.Editor);
        if (block.Table is { } table)
        {
            foreach (Control part in new Control[] { table, table.Box }) { part.GotFocus += (_, _) => UpdateTableBar(); part.LostFocus += (_, _) => UpdateTableBar(); }
            table.CellChanged += UpdateTableBar;
            table.Refused += Tell;
        }
        if (block.List is { } list) list.Refused += Tell;
        block.CaretShown += (shown, top, bottom) => { if (Flowing && !_placing) ScrollTo(shown.Top + top, shown.Top + bottom); };
        block.Editor.MouseUp += (_, _) => { if (IsHandleCreated) BeginInvoke(UpdateFormatBar); };
        block.Editor.GotFocus += (_, _) => UpdateFormatBar();
        block.Editor.LostFocus += (_, _) => UpdateFormatBar();
        block.Placed += BlockPlaced;
        block.Activated += activated =>
        {
            _active = activated;
            if (Flowing) return;
            activated.BringToFront();
            // Writing ends the selection; the handle of a selected note works with all of them.
            if (!(activated.Selected && (activated.MenuButton.Focused || activated.Face?.Focused == true))) ClearSelection();
        };
        block.Picked += TogglePicked;
        block.ZoomWheel += WheelZoom;
        block.Grabbed += GrabSelection;
        block.Dragged += DragSelection;
        block.Released += _ => { _group.Clear(); UpdateSelectionBar(); UpdatePictureBar(); UpdateTableBar(); };
        block.HeightChanged += _ =>
        {
            if (_placing || !Flowing && ReadOnlyNow) return;
            if (!Flowing) FitPicture(block);
            PlaceBlocks();
        };
        block.Reordering += Reorder;
        block.ReorderEnded += EndReorder;
        block.MenuButton.Click += (_, _) => ShowNoteMenu(block, block.MenuButton, new Point(0, block.MenuButton.Height));
        block.MouseUp += (_, e) => { if (e.Button == MouseButtons.Right) ShowNoteMenu(block, block, e.Location); };
        block.Editor.MenuRequested += point => ShowNoteMenu(block, block.Editor, point);
        block.InsertButton.Click += (_, _) => { _slash = null; _insertAfter = block; _insertMenu.Show(block.InsertButton, new Point(0, block.InsertButton.Height)); };
        block.Editor.SelectionChanged += (_, _) => { KeepCaretVisible(block); UpdateFormatBar(); };
        _blocks.Insert(index, block);
        _canvas.Controls.Add(block);
        block.BringToFront();
        for (int i = 0; i < _blocks.Count; i++) _blocks[i].TabIndex = i;
        return block;
    }

    // ---- Placement -------------------------------------------------------------------------------------------------

    /// <summary>Places every block: from its stored position on the board, below each other on a page.</summary>
    private void PlaceBlocks()
    {
        if (_placing || IsDisposed) return;
        _placing = true;
        try
        {
            if (Flowing) { FlowBlocks(); _placing = false; UpdatePictureBar(); UpdateTableBar(); return; }
            Point scroll = _canvas.AutoScrollPosition;
            foreach (NoteBlock block in _blocks)
                block.SetBounds(At(block.Note.X) + scroll.X, At(block.Note.Y) + scroll.Y, At(block.Note.Width), At(block.Note.Height));
            if (_importFrame.Visible) PlaceImport();
            UpdateExtent();
        }
        finally { _placing = false; }
        UpdateSelectionBar();
        UpdatePictureBar();
        UpdateTableBar();
    }

    private void FlowBlocks()
    {
        // The new height may bring or remove the scroll bar and with it change the width: the second pass settles it.
        for (int pass = 0; pass < 2; pass++)
        {
            int client = _canvas.ClientSize.Width, gutter = Px(NoteBlock.Gutter), side = gutter + Px(8);
            int column = Math.Max(Px(200), Math.Min(Px(Column), client - 2 * side));
            int left = Math.Max(side, (client - column) / 2);
            Point scroll = _canvas.AutoScrollPosition;
            int y = Px(26);
            Size title = TextRenderer.MeasureText(_heading.Text.Length == 0 ? " " : _heading.Text, _heading.Font, new Size(column, 0),
                TextFormatFlags.WordBreak | TextFormatFlags.NoPadding | TextFormatFlags.NoPrefix);
            // The label draws with its own small margin; the shift puts the letters on the edge of the column.
            _heading.SetBounds(left - Px(8), y + scroll.Y, column + Px(16), title.Height + Px(2));
            y += title.Height + Px(7);
            _date.SetBounds(left - Px(3), y + scroll.Y, column, _date.PreferredHeight);
            y += _date.PreferredHeight + Px(NoteGap);
            void Import()
            {
                _importFrame.SetBounds(left, y + scroll.Y, column, Px(FrameHeight));
                y += Px(FrameHeight) + Px(NoteGap);
            }
            bool import = _importFrame.Visible, last = _importAfter is not null && !_blocks.Contains(_importAfter);
            if (import && _importAfter is null) Import();
            for (int i = 0; i < _blocks.Count; i++)
            {
                NoteBlock block = _blocks[i];
                int height = block.PageHeight(gutter + column);
                block.SetBounds(left - gutter, y + scroll.Y, gutter + column, height);
                bool list = block.Row is not null && i + 1 < _blocks.Count && _blocks[i + 1].Row is not null && !(import && block == _importAfter);
                y += height + Px(list ? RowGap : NoteGap); // files and links below each other belong together
                if (import && block == _importAfter) Import();
            }
            if (import && last) Import();
            _append.SetBounds(left - Px(8), y + scroll.Y, Math.Min(column, _append.ContentWidth()), Px(30));
            y += Px(30) + Px(80);
            _canvas.AutoScrollMinSize = new(0, y);
            if (_canvas.ClientSize.Width == client) break;
        }
        _backdrop.Update();
    }

    /// <summary>The board scrolls far enough to reach every note plus a free margin to move notes further.</summary>
    private void UpdateExtent()
    {
        int right = _blocks.Select(block => block.Note.X + block.Note.Width).DefaultIfEmpty().Max();
        int bottom = _blocks.Select(block => block.Note.Y + block.Note.Height).DefaultIfEmpty().Max();
        _canvas.AutoScrollMinSize = _blocks.Count == 0 ? Size.Empty : new(At(right) + Px(24), At(bottom) + Px(72));
        _backdrop.Update();
    }

    private void BlockPlaced(NoteBlock block, bool resized)
    {
        if (Flowing) return;
        if (ReadOnlyNow) { PlaceBlocks(); return; }
        if (!resized && _group.Count > 0) { PlaceSelection(block); return; }
        Point scroll = _canvas.AutoScrollPosition;
        MemoirNote note = block.Note;
        (int, int, int, int) before = (note.X, note.Y, note.Width, note.Height);
        // Only what the user changed: the rounding must not touch the rest.
        if (resized)
        {
            // The edges lie on the grid, not the sizes; the smallest size has priority.
            int Length(int device, int from, int current, int least) => device == At(current) ? current : device <= At(least) ? least
                : Math.Clamp((_grid ? OnGrid(from + device / BoardScale) - from : OnBoard(device)), least, MemoirDocument.MaxSize);
            note.Width = Length(block.Width, note.X, note.Width, MemoirDocument.MinWidth);
            note.Height = block.Picture is not null ? block.PictureHeight(note.Width) : block.Row is not null ? note.Height : Length(block.Height, note.Y, note.Height, MemoirDocument.MinHeight);
        }
        else
        {
            note.X = Math.Clamp(Landed(block.Left - scroll.X, note.X), 0, MemoirDocument.MaxPosition);
            note.Y = Math.Clamp(Landed(block.Top - scroll.Y, note.Y), 0, MemoirDocument.MaxPosition);
        }
        (int, int, int, int) after = (note.X, note.Y, note.Width, note.Height);
        MemoirPage page = _page!;
        bool Place((int, int, int, int) place) { (note.X, note.Y, note.Width, note.Height) = place; return page.Notes.Contains(note); }
        if (before != after) Record(note, () => Place(before), () => Place(after));
        PlaceBlocks(); // the rounded place may be a pixel away from where the mouse left the block
    }

    /// <summary>With the grid on, the moved corner or the resized edges stay on the grid of the board.</summary>
    private Rectangle SnapToGrid(Rectangle bounds, bool resizing)
    {
        if (!resizing && _group.Count > 0) return SnapSelection(bounds);
        if (!_grid) return bounds;
        Point scroll = _canvas.AutoScrollPosition;
        int Snap(int device, int offset) => At(OnGrid((device - offset) / BoardScale)) + offset;
        return resizing
            ? Rectangle.FromLTRB(bounds.Left, bounds.Top, Snap(bounds.Right, scroll.X), Snap(bounds.Bottom, scroll.Y))
            : bounds with { X = Snap(bounds.X, scroll.X), Y = Snap(bounds.Y, scroll.Y) };
    }

    internal void SetGrid(bool on)
    {
        if (_grid == on) return;
        _gridButton.Active = _grid = on;
        _layoutDirty = true;
        _canvas.Invalidate();
    }

    private void PaintCanvas(object? sender, PaintEventArgs e)
    {
        if (_page is null || Flowing) return;
        if (_grid && !SystemInformation.HighContrast) PaintGrid(e);
        PaintMarquee(e.Graphics);
    }

    private void PaintGrid(PaintEventArgs e)
    {
        Point scroll = _canvas.AutoScrollPosition;
        int size = Math.Max(1, Px(1.6f));
        using var dot = new SolidBrush(_palette.Dot);
        for (int row = Math.Max(0, OnBoard(e.ClipRectangle.Top - scroll.Y) / GridStep); ; row++)
        {
            int y = At(row * GridStep) + scroll.Y;
            if (y > e.ClipRectangle.Bottom) break;
            for (int column = Math.Max(0, OnBoard(e.ClipRectangle.Left - scroll.X) / GridStep); ; column++)
            {
                int x = At(column * GridStep) + scroll.X;
                if (x > e.ClipRectangle.Right) break;
                e.Graphics.FillRectangle(dot, x, y, size, size);
            }
        }
    }

    /// <summary>On a page the canvas follows the caret, not the whole note, which may be taller than the window.</summary>
    private void KeepCaretVisible(NoteBlock block)
    {
        if (!Flowing || _placing || !block.Editor.Focused) return;
        Point caret = block.Editor.GetPositionFromCharIndex(block.Editor.SelectionStart + block.Editor.SelectionLength);
        int y = block.Top + block.Editor.Top + caret.Y;
        ScrollTo(y, y + block.Editor.Font.Height);
    }

    private void ScrollTo(int top, int bottom)
    {
        int margin = Px(24), current = -_canvas.AutoScrollPosition.Y;
        if (top - margin < 0) _canvas.AutoScrollPosition = new(0, Math.Max(0, current + top - margin));
        else if (bottom + margin > _canvas.ClientSize.Height) _canvas.AutoScrollPosition = new(0, current + bottom + margin - _canvas.ClientSize.Height);
    }

    // ---- Notes -----------------------------------------------------------------------------------------------------

    /// <summary>Adds a note at the end, or on a page right below <paramref name="after"/>. It gets a free place on the board too.</summary>
    internal NoteBlock? AddNote(NoteKind kind, NoteBlock? after = null, InsertKind shape = InsertKind.Text, NoteBlock? replace = null, MemoirTable? cells = null)
    {
        if (_page is not { } page || ReadOnlyNow) return null;
        Point scroll = _canvas.AutoScrollPosition;
        int step = 28 * (page.Notes.Count % 6);
        if (kind == NoteKind.Table) cells ??= MemoirTable.Empty();
        var note = new MemoirNote
        {
            Kind = kind, Color = kind == NoteKind.Sticky ? MemoirDocument.StickyColors[page.Notes.Count(n => n.Kind == NoteKind.Sticky) % MemoirDocument.StickyColors.Length] : null,
            X = Math.Clamp(OnBoard(-scroll.X) + 24 + step, 0, MemoirDocument.MaxPosition), Y = Math.Clamp(OnBoard(-scroll.Y) + 24 + step, 0, MemoirDocument.MaxPosition),
            Items = kind == NoteKind.Checklist ? [] : null,
            Callout = kind == NoteKind.Callout ? CalloutKind.Info : null, Title = kind == NoteKind.Callout ? NoteBlock.CalloutName(CalloutKind.Info) : null,
            Table = cells, Text = cells?.ToText() ?? "",
            Width = kind switch { NoteKind.Sticky => 240, NoteKind.Callout => 336, NoteKind.Table => Math.Clamp(cells!.Columns.Sum(column => column.Width) + 30, 360, 640), _ => 360 },
            Height = kind switch { NoteKind.Sticky => 200, NoteKind.Callout => 110, NoteKind.Table => Math.Clamp(33 * cells!.Rows.Length + 60, 160, 480), _ => 220 }
        };
        if (Flowing) PlaceBelow(note, page);
        int index = after is null ? _blocks.Count : _blocks.IndexOf(after) + 1;
        MemoirNote? replaced = replace?.Note;
        if (replaced is not null)
        {
            // The new note takes the place of the empty one, on the board too.
            index = page.Notes.IndexOf(replaced);
            (note.X, note.Y) = (replaced.X, replaced.Y);
            replace!.Commit();
            page.Notes.RemoveAt(index);
            DropBlock(replace);
        }
        page.Notes.Insert(index, note);
        NoteBlock block = AddBlock(note, index);
        if (shape is not (InsertKind.Text or InsertKind.Checklist or InsertKind.Sticky or InsertKind.Callout or InsertKind.Table))
            _session.History(page).Quietly(() => { Shape(block, shape); block.Commit(); });
        Record(note, () =>
        {
            if (!page.Notes.Remove(note)) return false;
            if (replaced is not null) page.Notes.Insert(Math.Min(index, page.Notes.Count), replaced);
            return true;
        }, () =>
        {
            if (replaced is not null) page.Notes.Remove(replaced);
            page.Notes.Insert(Math.Min(index, page.Notes.Count), note);
            return true;
        });
        UpdatePageTitle();
        PlaceBlocks();
        // The first item of a new checklist belongs to adding it.
        _session.History(page).Quietly(block.FocusContent);
        KeepCaretVisible(block);
        MarkDirty(page);
        return block;
    }

    /// <summary>A place on the board below everything there, so notes written on a page do not cover each other.</summary>
    private static void PlaceBelow(MemoirNote note, MemoirPage page)
    {
        note.X = 24;
        note.Y = Math.Min(MemoirDocument.MaxPosition, page.Notes.Select(other => other.Y + other.Height).DefaultIfEmpty().Max() + 24);
    }

    internal void DeleteNote(NoteBlock block)
    {
        if (_page is not { } page || ReadOnlyNow) return;
        block.Commit();
        MemoirNote note = block.Note;
        int index = page.Notes.IndexOf(note);
        page.Notes.RemoveAt(index);
        Record(note, () => { page.Notes.Insert(Math.Min(index, page.Notes.Count), note); return true; }, () => page.Notes.Remove(note));
        RemoveBlock(block);
        _canvas.Focus(); // Ctrl+Z brings the note back
        // A pinned note leaves Home with it; the Home board refreshes now.
        MarkDirty(page, others: true);
    }

    private void DropBlock(NoteBlock block)
    {
        _blocks.Remove(block);
        _canvas.Controls.Remove(block);
        if (_active == block) _active = null;
        if (_formatted == block) _formatted = null;
        block.Dispose();
    }

    private void RemoveBlock(NoteBlock block)
    {
        _page!.Notes.Remove(block.Note);
        DropBlock(block);
        UpdatePageTitle();
        PlaceBlocks();
    }

    /// <summary>Changes the reading order. The place on the board does not change; Home follows the new order.</summary>
    internal bool MoveNote(NoteBlock block, int index)
    {
        if (_page is not { } page || ReadOnlyNow) return false;
        int current = _blocks.IndexOf(block);
        if (current < 0 || index == current || index < 0 || index >= _blocks.Count) return false;
        _blocks.RemoveAt(current); _blocks.Insert(index, block);
        page.Notes.RemoveAt(current); page.Notes.Insert(index, block.Note);
        MemoirNote note = block.Note;
        bool Order(int place) { if (!page.Notes.Remove(note)) return false; page.Notes.Insert(Math.Min(place, page.Notes.Count), note); return true; }
        Record(note, () => Order(current), () => Order(index));
        for (int i = 0; i < _blocks.Count; i++) _blocks[i].TabIndex = i;
        PlaceBlocks();
        if (Flowing) ScrollTo(block.Top, Math.Min(block.Bottom, block.Top + _canvas.ClientSize.Height / 2));
        MarkDirty(page, others: true);
        return true;
    }

    private void Reorder(NoteBlock block, Point screen)
    {
        int y = _canvas.PointToClient(screen).Y;
        if (y < Px(24)) PanelScroll.Wheel(_canvas, 120);
        else if (y > _canvas.ClientSize.Height - Px(24)) PanelScroll.Wheel(_canvas, -120);
        _dropIndex = _blocks.Count(other => (other.Top + other.Bottom) / 2 < y);
        int line = _dropIndex < _blocks.Count ? _blocks[_dropIndex].Top - Px(NoteGap) / 2 : _blocks[^1].Bottom + Px(NoteGap) / 2;
        _dropLine.SetBounds(block.Left + Px(NoteBlock.Gutter), line - Px(1), block.Width - Px(NoteBlock.Gutter), Px(3));
        _dropLine.Visible = true;
        _dropLine.BringToFront();
    }

    private void EndReorder(NoteBlock block, bool apply)
    {
        _dropLine.Visible = false;
        int index = _dropIndex > _blocks.IndexOf(block) ? _dropIndex - 1 : _dropIndex;
        if (apply && _dropIndex >= 0) MoveNote(block, index);
        _dropIndex = -1;
    }

    /// <summary>Moves a note to another page with its ID and pin, or copies it with a new ID and no pin.</summary>
    internal void SendNote(NoteBlock block, MemoirPage target, bool copy)
    {
        if (_page is not { } page || ReadOnlyNow || NotebookOf(target) is null || !copy && target == page) return;
        block.Commit();
        MemoirNote note = block.Note;
        if (copy)
            note = note.Copy();
        int from = page.Notes.IndexOf(block.Note);
        (int X, int Y) origin = (note.X, note.Y);
        if (!copy) RemoveBlock(block);
        var place = new Rectangle(note.X, note.Y, note.Width, note.Height);
        if (target.Notes.Any(other => place.IntersectsWith(new(other.X, other.Y, other.Width, other.Height)))) PlaceBelow(note, target);
        target.Notes.Add(note);
        if (copy) _session.CopyDoneLast(block.Note, note);
        (int X, int Y) arrival = (note.X, note.Y);
        if (copy)
        {
            CommitBlocks();
            _session.History(target).Record(note, () => target.Notes.Remove(note), () => { target.Notes.Add(note); return true; });
        }
        else Record(note, () =>
        {
            if (!target.Notes.Remove(note)) return false;
            (note.X, note.Y) = origin;
            page.Notes.Insert(Math.Min(from, page.Notes.Count), note);
            return true;
        }, () =>
        {
            if (NotebookOf(target) is null || !page.Notes.Remove(note)) return false;
            (note.X, note.Y) = arrival;
            target.Notes.Add(note);
            return true;
        }, target);
        if (target == page) { AddBlock(note, _blocks.Count); PlaceBlocks(); }
        if (!copy) MarkDirty(page);
        MarkDirty(target, others: true);
        Flush();
    }

    internal void SetColor(NoteBlock block, string key)
    {
        if (block.Note.Kind != NoteKind.Sticky || block.Note.Color == key || ReadOnlyNow) return;
        MemoirNote note = block.Note;
        string? before = note.Color;
        MemoirPage? page = _page;
        bool Paint(string? color) { note.Color = color; return page!.Notes.Contains(note); }
        note.Color = key;
        Record(note, () => Paint(before), () => Paint(key));
        block.ApplyTheme(_dark);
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

    // ---- Menus -----------------------------------------------------------------------------------------------------

    private void BuildNoteMenus()
    {
        void On(Action<NoteBlock> run) { if (_menuNote is { IsDisposed: false } block) run(block); }
        var colors = new ToolStripMenuItem("Barva lístku") { Name = "MemoirNoteColor" };
        foreach (string key in MemoirDocument.StickyColors)
        {
            var item = new ToolStripMenuItem(ColorName(key), null, (_, _) => On(block => SetColor(block, key))) { Tag = key };
            colors.DropDownItems.Add(item);
        }
        ToolStripMenuItem pin = Item("MemoirPinNote", "Připnout na Domů", () => On(TogglePin)), title = Item("MemoirNoteTitle", "Přidat nadpis", () => On(block => block.EditTitle())),
            up = Item("MemoirNoteUp", "Posunout nahoru", () => On(block => MoveNote(block, _blocks.IndexOf(block) - 1)), "Alt+Shift+↑"),
            down = Item("MemoirNoteDown", "Posunout dolů", () => On(block => MoveNote(block, _blocks.IndexOf(block) + 1)), "Alt+Shift+↓"),
            move = new("Přesunout na stránku") { Name = "MemoirNoteMove" }, copy = new("Kopírovat na stránku") { Name = "MemoirNoteCopy" };
        ToolStripMenuItem doneLast = Item("MemoirDoneLast", "Hotové dolů", () => On(block => _session.SetDoneLast(block.Note, !_session.DoneLast(block.Note)))),
            startOver = Item("MemoirStartOver", "Začít znovu", () => On(block => block.List?.StartOver()));
        ToolStripMenuItem size = new("Velikost na stránce") { Name = "MemoirPictureSize" }, enlarge = Item("MemoirPictureEnlarge", "Zvětšit", () => On(Enlarge), "Enter"),
            open = Item("MemoirPictureOpenOut", "Otevřít ve Windows", () => On(OpenOutside)), save = Item("MemoirPictureSaveCopy", "Uložit kopii…", () => On(SaveCopy));
        foreach ((MediaSize value, string name) in PictureSizes)
            size.DropDownItems.Add(new ToolStripMenuItem(name, null, (_, _) => On(block => SetPictureSize(block, value))) { Tag = value });
        ToolStripMenuItem edit = Item("MemoirEditLink", "Upravit odkaz…", () => On(EditLink)), rename = Item("MemoirRenameFile", "Přejmenovat…", () => On(RenameFile)),
            callout = new("Druh rámečku") { Name = "MemoirCalloutKind" };
        foreach (CalloutKind kind in Enum.GetValues<CalloutKind>())
            foreach (ToolStripItemCollection items in new[] { callout.DropDownItems, _calloutMenu.Items })
                items.Add(new ToolStripMenuItem(NoteBlock.CalloutName(kind), null, (_, _) => On(block => SetCallout(block, kind))) { Tag = kind });
        _calloutMenu.Opening += (_, e) => { e.Cancel = _menuNote is not { IsDisposed: false } || ReadOnlyNow; MarkCallout(_calloutMenu.Items); };
        void MarkCallout(ToolStripItemCollection items) { foreach (ToolStripMenuItem item in items) item.AccessibleDescription = (item.Checked = Equals(item.Tag, _menuNote?.Note.Callout)) ? "Vybráno" : null; }
        ToolStripMenuItem copyTable = Item("MemoirCopyTable", "Kopírovat tabulku", () => On(block => { block.Table?.SelectArea(0, 0, block.Note.Table!.Rows.Length, block.Note.Table.Columns.Length); block.Table?.Copy(); }));
        _noteMenu.Items.AddRange([copyTable, enlarge, open, save, edit, rename, size, callout, pin, title, colors, doneLast, startOver, new ToolStripSeparator(), up, down, move, copy, new ToolStripSeparator(),
            Item("MemoirDeleteNote", "Odstranit poznámku", () => On(DeleteNote))]);
        _noteMenu.Opening += (_, e) =>
        {
            if (_menuNote is not { IsDisposed: false } block || ReadOnlyNow && block.Face is null && block.Table is null) { e.Cancel = true; return; }
            copyTable.Visible = block.Table is not null;
            enlarge.Visible = block.Picture is not null;
            open.Visible = block.Face is not null;
            open.Text = block.Note.Kind == NoteKind.Link ? "Otevřít odkaz" : "Otevřít ve Windows";
            open.ShortcutKeyDisplayString = block.Row is null ? "" : "Enter";
            save.Visible = block.Note.Media is not null;
            edit.Visible = block.Note.Kind == NoteKind.Link;
            rename.Visible = block.Note.Kind == NoteKind.File;
            callout.Visible = block.Note.Kind == NoteKind.Callout;
            MarkCallout(callout.DropDownItems);
            size.Visible = block.Picture is not null && Flowing;
            foreach (ToolStripMenuItem item in size.DropDownItems) item.Checked = Equals(item.Tag, block.Note.Media?.Size);
            // Read-only notes still give their images and tables out.
            foreach (ToolStripItem item in _noteMenu.Items) if (item != copyTable && item != enlarge && item != open && item != save) item.Enabled = !ReadOnlyNow;
            title.Text = block.Picture is null ? "Přidat nadpis" : "Přidat popisek";
            int index = _blocks.IndexOf(block);
            title.Visible = block.TitleBox.TextLength == 0 && block.Row is null;
            colors.Visible = block.Note.Kind == NoteKind.Sticky;
            block.ShowListCommands(doneLast, startOver, _session.DoneLast(block.Note));
            up.Visible = down.Visible = Flowing;
            up.Enabled = index > 0 && !ReadOnlyNow; down.Enabled = index < _blocks.Count - 1 && !ReadOnlyNow;
            pin.Text = block.Note.Pinned ? "Odepnout z Domů" : "Připnout na Domů";
            foreach (ToolStripMenuItem item in colors.DropDownItems) item.Checked = Equals(item.Tag, block.Note.Color);
            if (ReadOnlyNow) return;
            FillTargets(move, target => SendNote(block, target, copy: false), includeCurrent: false);
            FillTargets(copy, target => SendNote(block, target, copy: true), includeCurrent: true);
        };
    }

    private void ShowNoteMenu(NoteBlock block, Control owner, Point point)
    {
        if (block.Selected && Selection.Count() > 1) { _selectionMenu.Show(owner, point); return; }
        if (!block.Selected) ClearSelection();
        _menuNote = block;
        _noteMenu.Show(owner, point);
    }

    /// <summary>One submenu per notebook with its topics and indented subpages.</summary>
    private void FillTargets(ToolStripMenuItem menu, Action<MemoirPage> send, bool includeCurrent)
    {
        Refill(menu, []);
        foreach (MemoirNotebook notebook in Document.Notebooks)
        {
            var group = new ToolStripMenuItem(notebook.Name.Replace("&", "&&"));
            Refill(group, InOrder(notebook).Where(page => includeCurrent || page != _page)
                .Select(page => ((page.ParentId is null ? "" : "      ") + page.Title + (page == _page ? " (tato stránka)" : ""), (Action)(() => send(page)))));
            if (group.HasDropDownItems) { menu.DropDownItems.Add(group); group.DropDown.Renderer = _noteMenu.Renderer; }
        }
        menu.Enabled = menu.HasDropDownItems;
    }

    internal static string ColorName(string key) => key switch
    {
        "yellow" => "Žlutá", "green" => "Zelená", "blue" => "Modrá", "pink" => "Růžová", "purple" => "Fialová", _ => "Oranžová"
    };

    // ---- Heading ---------------------------------------------------------------------------------------------------

    private void UpdatePageTitle()
    {
        MemoirPage? topic = _page is { ParentId: { } parent } ? _notebook?.Pages.FirstOrDefault(page => page.Id == parent) : null;
        _path.Show(_page is null ? [_notebook?.Name ?? "Memoir"] : topic is null ? [_notebook!.Name, _page.Title] : [_notebook!.Name, topic.Title, _page.Title]);
        _heading.Text = _page?.Title ?? "";
        _heading.Visible = _date.Visible = _append.Visible = Flowing;
        _hint.Text = "Prázdná nástěnka.\nPřidejte text, checklist, lístek, obrázek nebo soubor z lišty dole.";
        _hint.Visible = _page is { Notes.Count: 0 } && !Flowing;
        _hint.Location = new(Px(24), Px(24));
        UpdateDate();
        UpdateEmpty();
        _backdrop.Update();
    }

    /// <summary>Without a page the middle of the canvas says how to start, and the header has nothing to switch.</summary>
    private void UpdateEmpty()
    {
        bool none = Document.Notebooks.Count == 0, readOnly = ReadOnlyNow, unread = none && _session.LoadError is not null;
        var state = (_page is null, Flowing, none, readOnly, unread);
        if (state == _emptyState) return;
        _emptyState = state;
        if (none) _empty.Show(MemoirIcon.Notebook, readOnly ? "Zatím žádný blok" : "Začněte prvním blokem",
            "Blok drží pohromadě stránky, které k sobě patří, třeba Domácnost, Práce nebo Cestování.", readOnly ? null : "Vytvořit první blok");
        else _empty.Show(MemoirIcon.Page, "Blok nemá žádnou stránku", "Na stránku patří texty, checklisty, lístky a obrázky, pod sebou nebo volně na nástěnce.", readOnly ? null : "Nová stránka");
        // Notes that could not be read are not an empty Memoir; the notice above explains them.
        _empty.Visible = _page is null && !unread;
        _noNotebooks.Visible = none && !unread;
        _tree.Visible = !_noNotebooks.Visible;
        PerformLayout();
    }

    private void UpdateDate()
    {
        if (_page is { } page) _date.Text = page.Modified.LocalDateTime.ToString("d. MMMM yyyy", CultureInfo.GetCultureInfo("cs-CZ")) + " · " + _session.StatusText;
        _date.ForeColor = _session.SaveFailed ? _palette.Error : _palette.Muted;
    }
}
