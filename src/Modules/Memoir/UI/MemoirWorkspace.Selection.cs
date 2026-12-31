using System.Drawing.Drawing2D;
using RadimHub.Modules.Memoir.Data;

namespace RadimHub.Modules.Memoir.UI;

/// <summary>
/// Selecting several notes on the board: with a rectangle over the empty surface, Ctrl+click or Ctrl+A. The selected notes
/// move together; their bar aligns and spreads them, moves them to another page and deletes them. Every such action is one
/// step of the page's history. Read-only notes can be selected, not changed.
/// </summary>
internal sealed partial class MemoirWorkspace
{
    /// <summary>One arrow key without the grid.</summary>
    internal const int Nudge = 4;
    private readonly Dictionary<NoteBlock, Point> _group = [];
    private Marquee? _marquee;
    private Placement? _nudged;
    private bool _keyRepeats;

    internal enum Arrangement { Left, Middle, Right, Top, Center, Bottom, SpreadAcross, SpreadDown }

    /// <summary>The rectangle over the board: its corners in the coordinates of the scrolled content and what was selected before.</summary>
    private sealed record Marquee(Point From, Point To, HashSet<NoteBlock> Before, bool Add)
    {
        public Rectangle Area => Rectangle.FromLTRB(Math.Min(From.X, To.X), Math.Min(From.Y, To.Y), Math.Max(From.X, To.X), Math.Max(From.Y, To.Y));
        public bool Open => Area is var area && (area.Width > SystemInformation.DragSize.Width || area.Height > SystemInformation.DragSize.Height);
    }

    /// <summary>The places of a group step; holding an arrow key only moves its end.</summary>
    private sealed class Placement
    {
        public required (MemoirNote Note, Point At)[] Before { get; init; }
        public required (MemoirNote Note, Point At)[] After { get; set; }
        public object? Step { get; set; }
    }

    /// <summary>The selected notes in the reading order of the page.</summary>
    internal IEnumerable<NoteBlock> Selection => _blocks.Where(block => block.Selected);
    internal FloatingBar SelectionBar => _selectionBar;
    internal ContextMenuStrip SelectionMenu => _selectionMenu;

    // ---- Bar and menu ----------------------------------------------------------------------------------------------

    private FloatingBar BuildSelectionBar()
    {
        QuietButton Command(string name, MemoirIcon icon, string label, Arrangement arrangement)
        {
            var button = new QuietButton { Name = "MemoirArrange" + name, Icon = icon, AccessibleName = label, Tag = arrangement };
            button.Click += (_, _) => Arrange(arrangement);
            // The mouse gives the keyboard back to the board; Tab and Space stay in the bar.
            button.MouseUp += (_, _) => _canvas.Focus();
            _tips.SetToolTip(button, label);
            return button;
        }
        var more = new QuietButton { Name = "MemoirSelectionMore", Icon = MemoirIcon.Dots, AccessibleName = "Další akce s vybranými", KeepsFocus = true };
        more.Click += (_, _) => _selectionMenu.Show(more, new Point(0, more.Height + Px(4)));
        _tips.SetToolTip(more, "Přesunout nebo odstranit vybrané");

        var move = new ToolStripMenuItem("Přesunout na stránku") { Name = "MemoirSelectionMove" };
        _selectionMenu.Items.AddRange([move, new ToolStripSeparator(), Item("MemoirSelectionDelete", "Odstranit vybrané", DeleteSelection, "Delete")]);
        _selectionMenu.Opening += (_, e) =>
        {
            if (ReadOnlyNow || !Selection.Any()) { e.Cancel = true; return; }
            FillTargets(move, SendSelection, includeCurrent: false);
        };
        return new FloatingBar(
            [Command("Left", MemoirIcon.EdgeLeft, "Zarovnat vlevo", Arrangement.Left), Command("Middle", MemoirIcon.MiddleX, "Zarovnat na střed", Arrangement.Middle),
                Command("Right", MemoirIcon.EdgeRight, "Zarovnat vpravo", Arrangement.Right)],
            [Command("Top", MemoirIcon.EdgeTop, "Zarovnat nahoru", Arrangement.Top), Command("Center", MemoirIcon.MiddleY, "Zarovnat na střed výšky", Arrangement.Center),
                Command("Bottom", MemoirIcon.EdgeBottom, "Zarovnat dolů", Arrangement.Bottom)],
            [Command("Across", MemoirIcon.SpreadX, "Rozmístit vodorovně", Arrangement.SpreadAcross), Command("Down", MemoirIcon.SpreadY, "Rozmístit svisle", Arrangement.SpreadDown)],
            [more]) { Name = "MemoirSelectionBar", AccessibleName = "Vybrané poznámky", Visible = false };
    }

    /// <summary>Shows the bar above the selected notes, or below them, always whole inside the board; while the mouse works it hides.</summary>
    private void UpdateSelectionBar()
    {
        if (IsDisposed || _selectionBar is null || _placing) return;
        NoteBlock[] selected = [.. Selection];
        if (selected.Length == 0 || Flowing || _marquee is not null || _blocks.Any(block => block.Moving))
        {
            // A hidden button would pass the focus to some note.
            if (_selectionBar.ContainsFocus) _canvas.Focus();
            _selectionBar.Visible = false;
            return;
        }
        foreach (QuietButton button in _selectionBar.Buttons)
            button.Enabled = !ReadOnlyNow && selected.Length >= button.Tag switch { Arrangement.SpreadAcross or Arrangement.SpreadDown => 3, Arrangement => 2, _ => 1 };
        int edge = Px(8), gap = Px(20);
        Size room = _canvas.ClientSize; // without the scroll bars
        // In a narrow window only the number stays, then the commands alone.
        Size bar = default;
        foreach (string caption in new[] { "Vybráno " + selected.Length, selected.Length.ToString(System.Globalization.CultureInfo.InvariantCulture), "" })
        {
            _selectionBar.Caption = caption;
            bar = _selectionBar.Arrange();
            if (bar.Width <= room.Width - 2 * edge) break;
        }
        _selectionBar.AccessibleName = "Vybrané poznámky: " + selected.Length;
        Rectangle notes = selected.Select(block => block.Bounds).Aggregate(Rectangle.Union);
        int floor = (_boardBar.Visible ? Math.Min(_boardBar.Top, _zoomBar.Top) : room.Height) - edge - bar.Height, y = notes.Top - gap - bar.Height;
        if (y < edge) y = notes.Top - Px(6) - bar.Height >= edge ? edge : notes.Bottom + Px(12) <= floor ? notes.Bottom + Px(12) : edge;
        _selectionBar.SetBounds(Math.Clamp(notes.Left, edge, Math.Max(edge, room.Width - bar.Width - edge)), Math.Clamp(y, edge, Math.Max(edge, floor)), bar.Width, bar.Height);
        _selectionBar.Visible = true;
        _selectionBar.BringToFront();
    }

    // ---- Selecting -------------------------------------------------------------------------------------------------

    internal void SelectNotes(IEnumerable<NoteBlock> notes)
    {
        HashSet<NoteBlock> chosen = [.. notes];
        foreach (NoteBlock block in _blocks) block.Selected = chosen.Contains(block);
        if (chosen.Count > 0) _active = null; // the board has the keyboard now
        UpdateSelectionBar();
    }

    internal void ClearSelection() { if (Selection.Any()) SelectNotes([]); }

    private void TogglePicked(NoteBlock block)
    {
        _canvas.Focus();
        SelectNotes(block.Selected ? Selection.Where(other => other != block) : Selection.Append(block));
    }

    private void BeginMarquee(Point at)
    {
        if (Flowing || _page is null) return;
        Point start = at - (Size)_canvas.AutoScrollPosition;
        bool add = ModifierKeys.HasFlag(Keys.Control);
        _marquee = new(start, start, [.. Selection], add);
        if (!add) ClearSelection();
        UpdateSelectionBar();
    }

    private void DragMarquee(Point at)
    {
        if (_marquee is not { } marquee) return;
        // Over the edge the board follows the pointer.
        Size over = new(at.X < 0 ? at.X : Math.Max(0, at.X - _canvas.ClientSize.Width), at.Y < 0 ? at.Y : Math.Max(0, at.Y - _canvas.ClientSize.Height));
        Point scroll = _canvas.AutoScrollPosition;
        if (!over.IsEmpty) _canvas.AutoScrollPosition = new(Math.Max(0, over.Width - scroll.X), Math.Max(0, over.Height - scroll.Y));
        _marquee = marquee = marquee with { To = at - (Size)_canvas.AutoScrollPosition };
        _canvas.Invalidate();
        if (!marquee.Open) return;
        Rectangle area = marquee.Area;
        area.Offset(_canvas.AutoScrollPosition);
        SelectNotes(_blocks.Where(block => marquee.Add && marquee.Before.Contains(block) || block.Bounds.IntersectsWith(area)));
    }

    /// <summary>Escape puts back what was selected before the rectangle.</summary>
    private void EndMarquee(bool apply)
    {
        if (_marquee is not { } marquee) return;
        _marquee = null;
        _canvas.Capture = false;
        if (!apply) SelectNotes(marquee.Before);
        _canvas.Invalidate();
        UpdateSelectionBar();
    }

    private void PaintMarquee(Graphics g)
    {
        if (_marquee is not { Open: true } marquee) return;
        Rectangle area = marquee.Area;
        area.Offset(_canvas.AutoScrollPosition);
        using (var fill = new SolidBrush(Color.FromArgb(28, _palette.Accent))) if (!SystemInformation.HighContrast) g.FillRectangle(fill, area);
        using var edge = new Pen(_palette.Accent) { DashStyle = SystemInformation.HighContrast ? DashStyle.Dash : DashStyle.Solid };
        g.DrawRectangle(edge, area);
    }

    /// <summary>The keys of the board and its selection; they belong to a text as soon as it is being written.</summary>
    private bool RunSelectionKey(Keys keys)
    {
        if (Flowing || _page is null) return false;
        if (keys == Keys.Escape && _marquee is not null) { EndMarquee(apply: false); return true; }
        // The keyboard may be on the board, not in the note that the mouse holds.
        if (keys == Keys.Escape && _blocks.Find(block => block.Moving) is { } held) { held.CancelMove(); return true; }
        bool board = _canvas.Focused || Selection.Any(block => block.MenuButton.Focused || block.Picture?.Focused == true);
        if (!board && !_selectionBar.ContainsFocus) return false;
        if (keys == (Keys.Control | Keys.A)) { SelectNotes(_blocks); return true; }
        if (!Selection.Any() || _marquee is not null || _blocks.Any(block => block.Moving)) return false;
        Size? step = keys switch { Keys.Left => new(-1, 0), Keys.Right => new(1, 0), Keys.Up => new(0, -1), Keys.Down => new(0, 1), _ => null };
        switch (keys)
        {
            case Keys.Escape: ClearSelection(); return true;
            case Keys.Delete: DeleteSelection(); return true;
            case Keys.Apps or Keys.Shift | Keys.F10:
                _selectionMenu.Show(_selectionBar, new Point(0, _selectionBar.Height + Px(4)));
                return true;
            default:
                if (step is not { } way || !board) return false;
                NudgeSelection(way);
                return true;
        }
    }

    // ---- Moving ----------------------------------------------------------------------------------------------------

    private void GrabSelection(NoteBlock block)
    {
        _group.Clear();
        if (!block.Selected) { ClearSelection(); return; }
        foreach (NoteBlock selected in Selection.Where(other => other != block).ToArray())
        {
            _group[selected] = selected.Location;
            selected.BringToFront();
        }
        if (_group.Count > 0) _group[block] = block.Location;
        block.BringToFront();
    }

    /// <summary>The whole group stays on the board and, with the grid on, moves by whole steps from where the held note snaps.</summary>
    private Rectangle SnapSelection(Rectangle bounds)
    {
        NoteBlock held = _blocks.First(block => block.Moving);
        Point scroll = _canvas.AutoScrollPosition;
        int Place(int device, int offset, int from, int first)
        {
            int to = _grid ? (int)Math.Round((device - offset) / BoardScale / GridStep) * GridStep : OnBoard(device - offset), over = first + to - from;
            if (over < 0) to += _grid ? (-over + GridStep - 1) / GridStep * GridStep : -over;
            return At(to) + offset;
        }
        return bounds with
        {
            X = Place(bounds.X, scroll.X, held.Note.X, _group.Keys.Min(block => block.Note.X)),
            Y = Place(bounds.Y, scroll.Y, held.Note.Y, _group.Keys.Min(block => block.Note.Y))
        };
    }

    private void DragSelection(NoteBlock block)
    {
        if (!_group.TryGetValue(block, out Point start)) return;
        var delta = (Size)(block.Location - (Size)start);
        _canvas.SuspendLayout();
        foreach ((NoteBlock other, Point from) in _group) if (other != block) other.Location = from + delta;
        _canvas.ResumeLayout();
        UpdateSelectionBar();
    }

    /// <summary>The end of a drag: every note moves by the same distance as the held one.</summary>
    private void PlaceSelection(NoteBlock held)
    {
        Point scroll = _canvas.AutoScrollPosition;
        int x = Landed(held.Left - scroll.X, held.Note.X) - held.Note.X, y = Landed(held.Top - scroll.Y, held.Note.Y) - held.Note.Y;
        _group.Clear();
        ShiftSelection(x, y);
        PlaceBlocks(); // also when the rounded distance is nothing
        _canvas.Focus();
    }

    private void NudgeSelection(Size way)
    {
        int step = _grid ? GridStep : Nudge;
        ShiftSelection(way.Width * step, way.Height * step, held: _keyRepeats);
        // The side that moves stays in view.
        NoteBlock? first = way switch
        {
            { Width: < 0 } => Selection.MinBy(block => block.Left), { Width: > 0 } => Selection.MaxBy(block => block.Right),
            { Height: < 0 } => Selection.MinBy(block => block.Top), _ => Selection.MaxBy(block => block.Bottom)
        };
        _canvas.ScrollControlIntoView(first!);
        UpdateSelectionBar();
    }

    private void ShiftSelection(int x, int y, bool held = false)
    {
        MemoirNote[] notes = [.. Selection.Select(block => block.Note)];
        if (notes.Length == 0) return;
        x = Math.Clamp(x, -notes.Min(note => note.X), MemoirDocument.MaxPosition - notes.Max(note => note.X));
        y = Math.Clamp(y, -notes.Min(note => note.Y), MemoirDocument.MaxPosition - notes.Max(note => note.Y));
        PlaceNotes([.. notes.Select(note => (note, new Point(note.X + x, note.Y + y)))], held);
    }

    /// <summary>Puts the notes on their new places as one step; with <paramref name="held"/> the step before continues.</summary>
    private void PlaceNotes((MemoirNote Note, Point At)[] places, bool held = false)
    {
        if (_page is not { } page || ReadOnlyNow) return;
        bool Put((MemoirNote Note, Point At)[] targets)
        {
            bool any = false;
            foreach ((MemoirNote note, Point at) in targets)
                if (page.Notes.Contains(note)) { (note.X, note.Y) = (at.X, at.Y); any = true; }
            return any;
        }
        (MemoirNote Note, Point At)[] before = [.. places.Select(place => (place.Note, new Point(place.Note.X, place.Note.Y)))];
        if (before.SequenceEqual(places)) return;
        Put(places);
        if (held && _nudged is { } nudged && _session.History(page).IsLast(nudged.Step) && nudged.Before.Select(place => place.Note).SequenceEqual(places.Select(place => place.Note)))
            nudged.After = places;
        else
        {
            var placement = new Placement { Before = before, After = places };
            placement.Step = Record([.. places.Select(place => place.Note)], () => Put(placement.Before), () => Put(placement.After));
            _nudged = placement;
        }
        PlaceBlocks();
        MarkDirty(page);
    }

    // ---- Arranging -------------------------------------------------------------------------------------------------

    internal void Arrange(Arrangement arrangement)
    {
        MemoirNote[] notes = [.. Selection.Select(block => block.Note)];
        if (notes.Length < 2) return;
        PlaceNotes(Arranged(notes, arrangement));
    }

    /// <summary>The new places: aligned to the edge of the whole selection, or spread between its outer notes. Sizes never change.</summary>
    private static (MemoirNote, Point)[] Arranged(MemoirNote[] notes, Arrangement arrangement)
    {
        int left = notes.Min(note => note.X), right = notes.Max(note => note.X + note.Width), top = notes.Min(note => note.Y), bottom = notes.Max(note => note.Y + note.Height);
        if (arrangement is Arrangement.SpreadAcross or Arrangement.SpreadDown)
        {
            bool across = arrangement == Arrangement.SpreadAcross;
            int[] places = Spread([.. notes.Select(note => across ? (note.X, note.Width) : (note.Y, note.Height))]);
            return [.. notes.Select((note, index) => (note, across ? new Point(places[index], note.Y) : new Point(note.X, places[index])))];
        }
        return [.. notes.Select(note => (note, arrangement switch
        {
            Arrangement.Left => new Point(left, note.Y),
            Arrangement.Middle => new Point(left + (right - left - note.Width) / 2, note.Y),
            Arrangement.Right => new Point(right - note.Width, note.Y),
            Arrangement.Top => new Point(note.X, top),
            Arrangement.Center => new Point(note.X, top + (bottom - top - note.Height) / 2),
            _ => new Point(note.X, bottom - note.Height)
        }))];
    }

    /// <summary>
    /// The same gap between neighbours, the first and the last one stay. Without enough room between them the notes would
    /// have to overlap; then their middles get the same distance.
    /// </summary>
    private static int[] Spread((int Start, int Length)[] parts)
    {
        int[] places = [.. parts.Select(part => part.Start)];
        if (parts.Length < 3) return places;
        int[] order = [.. Enumerable.Range(0, parts.Length).OrderBy(index => 2L * parts[index].Start + parts[index].Length)];
        (int Start, int Length) first = parts[order[0]], last = parts[order[^1]];
        double gap = (last.Start - first.Start - first.Length - order[1..^1].Sum(index => (double)parts[index].Length)) / (parts.Length - 1), next = first.Start + first.Length + gap;
        double middle = first.Start + first.Length / 2.0, step = (last.Start + last.Length / 2.0 - middle) / (parts.Length - 1);
        for (int i = 1; i < order.Length - 1; i++)
        {
            int length = parts[order[i]].Length;
            places[order[i]] = Math.Clamp((int)Math.Round(gap >= 0 ? next : middle + i * step - length / 2.0), 0, MemoirDocument.MaxPosition);
            next += length + gap;
        }
        return places;
    }

    // ---- Deleting and moving to a page -----------------------------------------------------------------------------

    /// <summary>Takes the selected notes off the page with their written text; the result says where they were.</summary>
    private (MemoirNote Note, int Index, Point At)[] TakeSelection(MemoirPage page)
    {
        NoteBlock[] blocks = [.. Selection];
        foreach (NoteBlock block in blocks) block.Commit();
        (MemoirNote, int, Point)[] taken = [.. blocks.Select(block => (block.Note, page.Notes.IndexOf(block.Note), new Point(block.Note.X, block.Note.Y)))];
        _canvas.Focus(); // Ctrl+Z brings them back
        foreach (NoteBlock block in blocks) { page.Notes.Remove(block.Note); DropBlock(block); }
        UpdatePageTitle();
        PlaceBlocks();
        return taken;
    }

    internal void DeleteSelection()
    {
        if (_page is not { } page || ReadOnlyNow || !Selection.Any()) return;
        var taken = TakeSelection(page);
        Record([.. taken.Select(part => part.Note)], () =>
        {
            // From the first one, so every index is valid again.
            bool any = false;
            foreach (var (note, index, _) in taken)
                if (!page.Notes.Contains(note)) { page.Notes.Insert(Math.Min(index, page.Notes.Count), note); any = true; }
            return any;
        }, () => taken.Count(part => page.Notes.Remove(part.Note)) > 0);
        MarkDirty(page, others: true); // pinned notes leave Home as well
    }

    /// <summary>Moves the selected notes to another page. They keep their arrangement; when something is in the way, all of them go below it.</summary>
    internal void SendSelection(MemoirPage target)
    {
        if (_page is not { } page || ReadOnlyNow || target == page || NotebookOf(target) is null || !Selection.Any()) return;
        var taken = TakeSelection(page);
        MemoirNote[] notes = [.. taken.Select(part => part.Note)];
        static Rectangle Place(MemoirNote note) => new(note.X, note.Y, note.Width, note.Height);
        if (target.Notes.Any(other => notes.Any(note => Place(note).IntersectsWith(Place(other)))))
        {
            int x = 24 - notes.Min(note => note.X), y = target.Notes.Max(other => other.Y + other.Height) + 24 - notes.Min(note => note.Y);
            foreach (MemoirNote note in notes) (note.X, note.Y) = (Math.Clamp(note.X + x, 0, MemoirDocument.MaxPosition), Math.Clamp(note.Y + y, 0, MemoirDocument.MaxPosition));
        }
        target.Notes.AddRange(notes);
        Point[] arrivals = [.. notes.Select(note => new Point(note.X, note.Y))];
        Record(notes, () =>
        {
            bool any = false;
            foreach (var (note, index, at) in taken)
            {
                if (!target.Notes.Remove(note)) continue;
                (note.X, note.Y) = (at.X, at.Y);
                page.Notes.Insert(Math.Min(index, page.Notes.Count), note);
                any = true;
            }
            return any;
        }, () =>
        {
            bool any = false;
            if (NotebookOf(target) is null) return false;
            for (int i = 0; i < notes.Length; i++)
            {
                if (!page.Notes.Remove(notes[i])) continue;
                (notes[i].X, notes[i].Y) = (arrivals[i].X, arrivals[i].Y);
                target.Notes.Add(notes[i]);
                any = true;
            }
            return any;
        }, target);
        MarkDirty(page);
        MarkDirty(target, others: true);
        Flush();
    }
}
