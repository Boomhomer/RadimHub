using System.ComponentModel;
using System.Drawing.Drawing2D;
using System.Runtime.InteropServices;
using RadimHub.Controls;
using RadimHub.Modules.Memoir.Data;

namespace RadimHub.Modules.Memoir.UI;

/// <summary>
/// The items of a checklist note. The rows are painted, one text box serves the row that is being written. The keyboard has
/// two states: on a row (arrows, Space ticks it, Enter or F2 writes, Delete removes) and in its text (Enter adds the next
/// item, Backspace in an empty one removes it, Esc returns to the row). Alt+arrows or dragging the box reorder. Changes go
/// straight into the shared note; <see cref="Edited"/> carries the items as they were before.
/// </summary>
internal sealed class ChecklistView : Panel
{
    private const int RowHeight = 30, BoxSize = 17, TextLeft = 28;
    private const TextFormatFlags Flags = TextFormatFlags.WordBreak | TextFormatFlags.TextBoxControl | TextFormatFlags.NoPadding | TextFormatFlags.NoPrefix;
    private readonly MemoirNote _note;
    private readonly ItemBox _box = new() { Name = "ChecklistItem", BorderStyle = BorderStyle.None, Multiline = true, AcceptsReturn = false, WordWrap = true, MaxLength = MemoirDocument.MaxItemText, Visible = false };
    private readonly ContextMenuStrip _menu = new() { Name = "ChecklistItemMenu", ShowImageMargin = false };
    private MemoirPalette _palette = MemoirPalette.For(true);
    private int[] _tops = [0];
    private int _row, _pressed = -1, _drop = -1, _laidWidth = -1;
    private Guid? _editing;
    private bool _loading;
    private Point _press;

    public ChecklistView(MemoirNote note)
    {
        _note = note;
        Name = "NoteChecklist";
        AutoScroll = true;
        TabStop = true;
        AccessibleRole = AccessibleRole.List;
        SetStyle(ControlStyles.Selectable | ControlStyles.OptimizedDoubleBuffer | ControlStyles.AllPaintingInWmPaint | ControlStyles.UserPaint | ControlStyles.ResizeRedraw, true);
        Controls.Add(_box);
        _box.TextChanged += (_, _) => Typed();
        _box.KeyDown += BoxKeyDown;
        _box.Leave += (_, _) => EndEdit(refocus: false);
        ToolStripMenuItem Item(string name, string text, string keys, Action run) => new(text, null, (_, _) => run()) { Name = name, ShortcutKeyDisplayString = keys };
        _menu.Items.AddRange([Item("ChecklistUp", "Posunout nahoru", "Alt+↑", () => Shift(_row, _row - 1)), Item("ChecklistDown", "Posunout dolů", "Alt+↓", () => Shift(_row, _row + 1)),
            new ToolStripSeparator(), Item("ChecklistRemove", "Odstranit položku", "Delete", () => Remove(_row))]);
        _menu.Opening += (_, e) =>
        {
            if (ReadOnly || _row >= Items.Count) { e.Cancel = true; return; }
            _menu.Items["ChecklistUp"]!.Enabled = _row > 0;
            _menu.Items["ChecklistDown"]!.Enabled = _row < Items.Count - 1;
        };
        Describe();
    }

    private List<MemoirItem> Items => _note.Items!;
    /// <summary>
    /// The items changed: their previous state and the item whose text is being typed. No previous state means that an item
    /// left empty was dropped, which is no step of the history.
    /// </summary>
    public event Action<List<MemoirItem>?, Guid?>? Edited;
    /// <summary>The rows need another height.</summary>
    public event Action? HeightChanged;
    /// <summary>The keyboard moved to this part of the view.</summary>
    public event Action<Rectangle>? RowShown;

    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    public bool ReadOnly { get; set { if (field == value) return; field = value; _box.ReadOnly = value; if (value) EndEdit(refocus: false); Relayout(); } }
    /// <summary>Without a title the number of finished items stands in the last row.</summary>
    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    public bool ShowsCount { get; set { if (field != value) { field = value; Invalidate(); } } }
    /// <summary>A card scrolls its rows; on a page the note is as tall as they are.</summary>
    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    public bool Scrolls { get; set { if (field == value) return; field = value; AutoScroll = value; Relayout(); } } = true;
    public string Count => $"{Items.Count(item => item.Done)} z {Items.Count}";
    internal TextBox Box => _box;
    internal ContextMenuStrip Menu => _menu;
    internal int Row => _row;
    internal bool Editing => _editing is not null;

    private int Px(float logical) => (int)Math.Round(logical * DeviceDpi / 96f);
    /// <summary>The items and the row that adds one.</summary>
    private int Rows => Items.Count + (ReadOnly ? 0 : 1);

    public void ApplyPalette(MemoirPalette palette, Color surface)
    {
        _palette = palette;
        BackColor = _box.BackColor = surface;
        _box.ForeColor = palette.Text;
        PanelScroll.ApplyTheme(this, palette.Dark);
        _menu.Renderer = new MemoirMenuRenderer(palette); _menu.ForeColor = palette.Text;
        Invalidate();
    }

    // ---- Layout ----------------------------------------------------------------------------------------------------

    private int[] Measure(int width)
    {
        int text = Math.Max(Px(40), width - Px(TextLeft) - Px(4));
        var tops = new int[Rows + 1];
        for (int i = 0; i < Rows; i++)
        {
            int height = i < Items.Count && Items[i].Text.Length > 0 ? TextRenderer.MeasureText(Items[i].Text, Font, new Size(text, int.MaxValue), Flags).Height : 0;
            tops[i + 1] = tops[i] + Math.Max(Px(RowHeight), height + Px(10));
        }
        return tops;
    }

    public int ContentHeight(int width) => Measure(width)[^1];

    /// <summary>Shows the current items of the note after they changed anywhere.</summary>
    public void Relayout()
    {
        int before = _tops[^1];
        _tops = Measure(ClientSize.Width);
        _laidWidth = ClientSize.Width;
        if (Scrolls) AutoScrollMinSize = new(0, _tops[^1]);
        _row = Math.Clamp(_row, 0, Math.Max(0, Rows - 1));
        if (_editing is { } id)
        {
            int index = Items.FindIndex(item => item.Id == id);
            if (index < 0) EndEdit(refocus: true);
            else
            {
                _row = index;
                if (_box.Text != Items[index].Text) { _loading = true; _box.Text = Items[index].Text; _box.SelectionStart = _box.TextLength; _loading = false; }
                PlaceBox();
            }
        }
        Describe();
        Invalidate();
        if (_tops[^1] != before) HeightChanged?.Invoke();
    }

    protected override void OnLayout(LayoutEventArgs e)
    {
        base.OnLayout(e);
        if (_note is not null && _laidWidth != ClientSize.Width) Relayout();
    }

    private Rectangle RowBounds(int row) => new(0, _tops[row] + AutoScrollPosition.Y, ClientSize.Width, _tops[row + 1] - _tops[row]);

    private Rectangle TextBounds(int row)
    {
        Rectangle bounds = RowBounds(row);
        return new(Px(TextLeft), bounds.Y + Px(5), Math.Max(1, bounds.Width - Px(TextLeft) - Px(4)), bounds.Height - Px(10));
    }

    private void PlaceBox()
    {
        Rectangle text = TextBounds(_row);
        int line = Font.Height, spare = Math.Max(0, (text.Height - line) / 2);
        _box.Bounds = _tops[_row + 1] - _tops[_row] <= Px(RowHeight) ? new(text.X, text.Y + spare, text.Width, line + Px(2)) : text;
    }

    private void Show(int row)
    {
        Rectangle bounds = RowBounds(row);
        if (VerticalScroll.Visible)
        {
            int current = -AutoScrollPosition.Y;
            if (bounds.Top < 0) AutoScrollPosition = new(0, current + bounds.Top);
            else if (bounds.Bottom > ClientSize.Height) AutoScrollPosition = new(0, current + bounds.Bottom - ClientSize.Height);
            if (_editing is not null) PlaceBox();
        }
        RowShown?.Invoke(RowBounds(row));
    }

    // The rows decide what is visible, not the focused text box.
    protected override Point ScrollToControl(Control activeControl) => DisplayRectangle.Location;

    // ---- Changes ---------------------------------------------------------------------------------------------------

    private void Change(Action<List<MemoirItem>> change, Guid? typed = null, bool step = true)
    {
        if (ReadOnly) return;
        List<MemoirItem> before = MemoirHistory.Copy(Items);
        change(Items);
        _note.Text = MemoirNote.ItemsText(Items);
        Relayout();
        Edited?.Invoke(step ? before : null, typed);
    }

    internal void Toggle(int row) { if (row < Items.Count) Change(items => items[row].Done = !items[row].Done); }

    internal void Shift(int from, int to)
    {
        if (from == to || from < 0 || to < 0 || from >= Items.Count || to >= Items.Count) return;
        _row = to;
        Change(items => { MemoirItem item = items[from]; items.RemoveAt(from); items.Insert(to, item); });
        Show(_row);
    }

    internal void Remove(int row)
    {
        if (row >= Items.Count || ReadOnly) return;
        if (_editing == Items[row].Id) { _editing = null; Focus(); _box.Visible = false; }
        Change(items => items.RemoveAt(row));
    }

    /// <summary>Adds an item and starts writing it.</summary>
    internal void Add(int row, string text = "")
    {
        if (ReadOnly || Items.Count >= MemoirDocument.MaxItems) return;
        Change(items => items.Insert(row, new MemoirItem { Text = text }));
        Edit(row, 0);
    }

    /// <summary>
    /// Enter in the text of an item: the rest moves to a new item below, in one step. With nothing left in front of the caret
    /// there is nothing to split off, because an empty item is not kept; only a selected text goes.
    /// </summary>
    private void Split(int row, string text, string rest)
    {
        if (ReadOnly) return;
        bool below = text.Trim().Length > 0;
        if (below || rest != Items[row].Text) Change(items =>
        {
            items[row].Text = below ? text : rest;
            if (below) items.Insert(row + 1, new MemoirItem { Text = rest });
        });
        Edit(below ? row + 1 : row, 0);
    }

    /// <summary>Starts writing in a row; the caret goes to the given place or to the end.</summary>
    internal void Edit(int row, int caret = int.MaxValue)
    {
        if (ReadOnly) return;
        if (row >= Items.Count) { Add(Items.Count); return; }
        if (_editing is not null && _editing != Items[row].Id)
        {
            Guid wanted = Items[row].Id;
            DropEmpty();
            row = Items.FindIndex(item => item.Id == wanted);
        }
        _row = row;
        _editing = Items[row].Id;
        _loading = true;
        _box.Text = Items[row].Text;
        _loading = false;
        PlaceBox();
        _box.Visible = true;
        _box.Focus();
        _box.Select(Math.Min(caret, _box.TextLength), 0);
        Describe();
        Show(row);
        Invalidate();
    }

    private void Typed()
    {
        if (_loading || _editing is not { } id) return;
        Change(items => { if (items.Find(item => item.Id == id) is { } item) item.Text = _box.Text; }, id);
    }

    /// <summary>The item left empty is not kept.</summary>
    private void DropEmpty()
    {
        Guid? id = _editing;
        _editing = null;
        int index = Items.FindIndex(item => item.Id == id);
        if (index >= 0 && Items[index].Text.Trim().Length == 0 && !ReadOnly && !IsDisposed) Change(items => items.RemoveAt(index), step: false);
    }

    private void EndEdit(bool refocus)
    {
        if (_editing is null) return;
        DropEmpty();
        if (refocus && _box.Focused) Focus();
        _box.Visible = false;
        Describe();
        Invalidate();
    }

    private void BoxKeyDown(object? sender, KeyEventArgs e)
    {
        int row = _row, caret = _box.SelectionStart;
        bool plain = e.Modifiers == Keys.None;
        switch (e.KeyCode)
        {
            case Keys.Enter when plain:
                if (_box.TextLength == 0) { EndEdit(refocus: true); break; }
                if (Items.Count < MemoirDocument.MaxItems) Split(row, _box.Text[..caret], _box.Text[(caret + _box.SelectionLength)..]);
                break;
            case Keys.Back when plain && caret == 0 && _box.SelectionLength == 0:
                if (_box.TextLength > 0 && row == 0) return;
                if (_box.TextLength == 0) { if (row == 0) EndEdit(refocus: true); else Edit(row - 1); break; }
                string text = _box.Text;
                if (Items[row - 1].Text.Length + text.Length > MemoirDocument.MaxItemText) return;
                int joint = Items[row - 1].Text.Length;
                _editing = null;
                Change(items => { items[row - 1].Text += text; items.RemoveAt(row); });
                Edit(row - 1, joint);
                break;
            case Keys.Up when plain && _box.GetLineFromCharIndex(caret) == 0:
                if (row == 0) return;
                Edit(row - 1); break;
            case Keys.Down when plain && _box.GetLineFromCharIndex(caret) == _box.GetLineFromCharIndex(_box.TextLength):
                if (row >= Items.Count - 1) return;
                Edit(row + 1); break;
            case Keys.Space when e.Modifiers == Keys.Control: Toggle(row); break;
            case Keys.Escape when plain: EndEdit(refocus: true); break;
            default: return;
        }
        e.SuppressKeyPress = true;
    }

    protected override bool ProcessCmdKey(ref Message msg, Keys keyData)
    {
        if (keyData is (Keys.Alt | Keys.Up) or (Keys.Alt | Keys.Down) && (Focused || _box.Focused))
        {
            Shift(_row, _row + (keyData == (Keys.Alt | Keys.Up) ? -1 : 1));
            return true;
        }
        if (keyData == Keys.Escape && _drop >= 0) { _drop = _pressed = -1; Capture = false; Invalidate(); return true; }
        return base.ProcessCmdKey(ref msg, keyData);
    }

    protected override bool IsInputKey(Keys keyData) => keyData is Keys.Up or Keys.Down or Keys.Home or Keys.End || base.IsInputKey(keyData);

    protected override void OnKeyDown(KeyEventArgs e)
    {
        base.OnKeyDown(e);
        if (e.Handled || e.Modifiers != Keys.None || Rows == 0) return;
        switch (e.KeyCode)
        {
            case Keys.Up: Select(_row - 1); break;
            case Keys.Down: Select(_row + 1); break;
            case Keys.Home: Select(0); break;
            case Keys.End: Select(Rows - 1); break;
            case Keys.Space: if (_row < Items.Count) Toggle(_row); else Edit(_row); break;
            case Keys.Enter or Keys.F2: Edit(_row); break;
            case Keys.Delete: Remove(_row); break;
            default: return;
        }
        e.SuppressKeyPress = true;
    }

    internal void Select(int row)
    {
        _row = Math.Clamp(row, 0, Math.Max(0, Rows - 1));
        Describe();
        if (Rows > 0) Show(_row);
        Invalidate();
    }

    /// <summary>Puts the keyboard into the list: an empty one starts with its first item.</summary>
    public void Activate()
    {
        if (Items.Count == 0 && !ReadOnly) { Focus(); Edit(0); } else Focus();
    }

    private void Describe()
    {
        string row = _row < Items.Count ? $"{Items[_row].Text}, {(Items[_row].Done ? "hotovo" : "nehotovo")}, položka {_row + 1} z {Items.Count}" : "Přidat položku";
        AccessibleName = "Checklist, " + row;
        _box.AccessibleName = "Text položky " + (_row + 1) + " z " + Items.Count;
        if (Focused) AccessibilityNotifyClients(AccessibleEvents.NameChange, -1);
    }

    protected override void OnGotFocus(EventArgs e) { base.OnGotFocus(e); Invalidate(); }
    protected override void OnLostFocus(EventArgs e) { base.OnLostFocus(e); Invalidate(); }

    // ---- Mouse -----------------------------------------------------------------------------------------------------

    private int RowAt(int y)
    {
        int offset = y - AutoScrollPosition.Y;
        for (int i = 0; i < Rows; i++) if (offset >= _tops[i] && offset < _tops[i + 1]) return i;
        return -1;
    }

    protected override void OnMouseDown(MouseEventArgs e)
    {
        base.OnMouseDown(e);
        int row = RowAt(e.Y);
        if (e.Button == MouseButtons.Right && row >= 0 && row < Items.Count)
        {
            Guid id = Items[row].Id;
            Focus(); // ends writing, which may drop an empty row
            Select(Math.Max(0, Items.FindIndex(item => item.Id == id)));
            _menu.Show(this, e.Location);
            return;
        }
        if (e.Button != MouseButtons.Left) return;
        if (row < 0) { Focus(); return; }
        if (row < Items.Count && e.X < Px(TextLeft))
        {
            if (!ReadOnly) (_pressed, _press) = (row, e.Location);
            return;
        }
        Point at = e.Location;
        Edit(row);
        if (_editing is not null && row < Items.Count && _row == row) _box.Select(CaretAt(at), 0);
        if (ReadOnly) { Focus(); Select(row); }
    }

    /// <summary>The caret place nearest to a point of the written row.</summary>
    private int CaretAt(Point point)
    {
        Point inside = new(point.X - _box.Left, Math.Clamp(point.Y - _box.Top, 0, _box.Height - 1));
        int index = _box.GetCharIndexFromPosition(inside);
        return index == _box.TextLength - 1 && inside.X > _box.GetPositionFromCharIndex(index).X + Px(4) ? _box.TextLength : index;
    }

    protected override void OnMouseMove(MouseEventArgs e)
    {
        base.OnMouseMove(e);
        int row = RowAt(e.Y);
        Cursor = row < 0 ? Cursors.Default : row < Items.Count && e.X < Px(TextLeft) || row == Items.Count ? Cursors.Hand : ReadOnly ? Cursors.Default : Cursors.IBeam;
        if (_pressed < 0) return;
        if (_drop < 0 && Math.Abs(e.Y - _press.Y) <= SystemInformation.DragSize.Height * 2) return;
        int y = e.Y - AutoScrollPosition.Y;
        _drop = Enumerable.Range(0, Items.Count).Count(i => (_tops[i] + _tops[i + 1]) / 2 < y);
        Invalidate();
    }

    protected override void OnMouseUp(MouseEventArgs e)
    {
        base.OnMouseUp(e);
        (int pressed, int drop) = (_pressed, _drop);
        _pressed = _drop = -1;
        if (pressed < 0 || pressed >= Items.Count) return;
        if (drop >= 0) { Shift(pressed, drop > pressed ? drop - 1 : drop); Invalidate(); return; }
        Guid id = Items[pressed].Id;
        if (_editing is null) { Focus(); Select(pressed); }
        Toggle(Items.FindIndex(item => item.Id == id));
    }

    // ---- Painting --------------------------------------------------------------------------------------------------

    protected override void OnPaint(PaintEventArgs e)
    {
        Graphics g = e.Graphics;
        g.Clear(BackColor);
        using var done = new Font(Font, FontStyle.Strikeout);
        float box = Px(BoxSize);
        for (int i = 0; i < Rows && i < _tops.Length - 1; i++)
        {
            Rectangle row = RowBounds(i), text = TextBounds(i);
            if (row.Bottom < e.ClipRectangle.Top || row.Top > e.ClipRectangle.Bottom) continue;
            g.SmoothingMode = SmoothingMode.AntiAlias;
            var square = new RectangleF(.8f, row.Y + (Px(RowHeight) - box) / 2f, box - 1.6f, box - 1.6f);
            if (Focused && i == _row)
                using (GraphicsPath ring = MemoirIcons.Rounded(new RectangleF(Px(TextLeft) - Px(5), row.Y + 1, row.Width - Px(TextLeft) + Px(3), row.Height - 3), Px(6)))
                using (var pen = new Pen(_palette.Accent, Px(1.5f))) g.DrawPath(pen, ring);
            if (i == Items.Count)
            {
                MemoirIcons.Draw(g, MemoirIcon.Plus, new RectangleF(0, row.Y + (row.Height - Px(16)) / 2f, Px(16), Px(16)), _palette.Faint);
                TextRenderer.DrawText(g, "Přidat položku", Font, new Rectangle(text.X, row.Y, text.Width, row.Height), _palette.Faint,
                    TextFormatFlags.VerticalCenter | TextFormatFlags.NoPadding | TextFormatFlags.EndEllipsis);
                if (ShowsCount && Items.Count > 0) TextRenderer.DrawText(g, Count, Font, new Rectangle(text.X, row.Y, text.Width, row.Height), _palette.Muted,
                    TextFormatFlags.VerticalCenter | TextFormatFlags.NoPadding | TextFormatFlags.Right);
                continue;
            }
            MemoirItem item = Items[i];
            using (GraphicsPath path = MemoirIcons.Rounded(square, Px(4.5f)))
            {
                if (item.Done)
                {
                    using (var fill = new SolidBrush(_palette.Accent)) g.FillPath(fill, path);
                    using var tick = new Pen(_palette.OnAccent, Px(1.9f)) { StartCap = LineCap.Round, EndCap = LineCap.Round, LineJoin = LineJoin.Round };
                    float u = box / 17f;
                    g.DrawLines(tick, [new PointF(square.X + 3.6f * u, square.Y + 8.1f * u), new PointF(square.X + 6.6f * u, square.Y + 11.1f * u), new PointF(square.X + 12 * u, square.Y + 4.7f * u)]);
                }
                else using (var edge = new Pen(_palette.Faint, 1.5f * DeviceDpi / 96f)) g.DrawPath(edge, path);
            }
            if (item.Id == _editing) continue;
            int spare = row.Height <= Px(RowHeight) ? Math.Max(0, (text.Height - Font.Height) / 2) : 0;
            TextRenderer.DrawText(g, item.Text, item.Done ? done : Font, new Rectangle(text.X, text.Y + spare, text.Width, text.Height), item.Done ? _palette.Muted : _palette.Text, Flags);
        }
        if (_drop < 0) return;
        using var line = new SolidBrush(_palette.Accent);
        g.FillRectangle(line, 0, _tops[_drop] + AutoScrollPosition.Y - Px(1), ClientSize.Width, Px(3));
    }

    protected override void OnScroll(ScrollEventArgs e) { base.OnScroll(e); Invalidate(); }

    protected override void Dispose(bool disposing)
    {
        if (disposing) { _editing = null; _menu.Dispose(); }
        base.Dispose(disposing);
    }

    /// <summary>The text box of one item: one paragraph only, and the wheel belongs to the list or the page.</summary>
    private sealed class ItemBox : TextBox
    {
        [DllImport("user32.dll")] private static extern nint SendMessage(nint window, int message, nint wParam, nint lParam);

        // The text stands exactly where the painted row has it.
        private void Align() { if (IsHandleCreated) SendMessage(Handle, 0xD3, 3, 0); } // EM_SETMARGINS
        protected override void OnHandleCreated(EventArgs e) { base.OnHandleCreated(e); Align(); }
        protected override void OnFontChanged(EventArgs e) { base.OnFontChanged(e); Align(); }

        protected override void WndProc(ref Message m)
        {
            if (m.Msg == 0x20A && Parent is { } list) { m.Result = SendMessage(list.Handle, m.Msg, m.WParam, m.LParam); return; }
            if (m.Msg == 0x302) // WM_PASTE
            {
                if (!ReadOnly && Clipboard.ContainsText()) Paste(string.Join(' ', Clipboard.GetText().Split(['\r', '\n'], StringSplitOptions.RemoveEmptyEntries)));
                return;
            }
            base.WndProc(ref m);
        }
    }
}
