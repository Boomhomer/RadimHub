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
/// With <see cref="DoneLast"/> the finished items are shown below the others. The stored order never changes with it, so a
/// row is not an index of the items: <see cref="_lines"/> says what each row shows.
/// </summary>
internal sealed class ChecklistView : Panel
{
    private const int RowHeight = 30, DividerHeight = 26, BoxSize = 17, TextLeft = 28;
    /// <summary>How long an item ticked with the mouse stays in its place after the last click.</summary>
    internal const int MoveDelay = 600;
    private const TextFormatFlags Flags = TextFormatFlags.WordBreak | TextFormatFlags.TextBoxControl | TextFormatFlags.NoPadding | TextFormatFlags.NoPrefix;
    private readonly MemoirNote _note;
    private readonly ItemBox _box = new() { Name = "ChecklistItem", BorderStyle = BorderStyle.None, Multiline = true, AcceptsReturn = false, WordWrap = true, MaxLength = MemoirDocument.MaxItemText, Visible = false };
    private readonly ContextMenuStrip _menu = new() { Name = "ChecklistItemMenu", ShowImageMargin = false };
    private MemoirPalette _palette = MemoirPalette.For(true);
    private readonly System.Windows.Forms.Timer _settle = new() { Interval = MoveDelay };
    /// <summary>The items ticked or unticked with the mouse that wait in their former group, with their new state.</summary>
    private readonly Dictionary<Guid, bool> _held = [];
    private List<Line> _lines = [];
    private int[] _tops = [0];
    private int _row, _pressed = -1, _drop = -1, _laidWidth = -1;
    private Guid? _editing;
    private bool _loading, _doneLast;
    private Point _press;

    private enum RowKind { Item, Restart, Add, Divider }
    /// <summary>What a row shows; <see cref="Below"/> marks the group of the finished items.</summary>
    private readonly record struct Line(RowKind Kind, MemoirItem? Item = null, bool Below = false);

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
        _box.TooLong += () => Refused?.Invoke($"Do položky se vejde nejvýš {MemoirDocument.MaxItemText} znaků. Delší text patří do textové poznámky.");
        _settle.Tick += (_, _) => { if (_pressed < 0 || (MouseButtons & MouseButtons.Left) == 0) Settle(); }; // never under a pressed button
        ToolStripMenuItem Item(string name, string text, string keys, Action run) => new(text, null, (_, _) => run()) { Name = name, ShortcutKeyDisplayString = keys };
        _menu.Items.AddRange([Item("ChecklistUp", "Posunout nahoru", "Alt+↑", () => Shift(_row, _row - 1)), Item("ChecklistDown", "Posunout dolů", "Alt+↓", () => Shift(_row, _row + 1)),
            new ToolStripSeparator(), Item("ChecklistRemove", "Odstranit položku", "Delete", () => Remove(_row))]);
        _menu.Opening += (_, e) =>
        {
            if (ReadOnly || ItemAt(_row) is null) { e.Cancel = true; return; }
            _menu.Items["ChecklistUp"]!.Enabled = SameGroup(_row, _row - 1);
            _menu.Items["ChecklistDown"]!.Enabled = SameGroup(_row, _row + 1);
        };
        Describe();
    }

    private List<MemoirItem> Items => _note.Items!;
    /// <summary>
    /// The items changed: their previous state and the item whose text is being typed. No previous state means that an item
    /// left empty was dropped, which is no step of the history.
    /// </summary>
    public event Action<List<MemoirItem>?, Guid?>? Edited;
    /// <summary>A paste could not be used; the text says why.</summary>
    public event Action<string>? Refused;
    /// <summary>The rows need another height.</summary>
    public event Action? HeightChanged;
    /// <summary>The keyboard moved to this part of the view.</summary>
    public event Action<Rectangle>? RowShown;

    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    public bool ReadOnly { get; set { if (field == value) return; field = value; _box.ReadOnly = value; if (value) EndEdit(refocus: false); Relayout(); } }
    /// <summary>Says whether the finished items are shown below the others; read again with every layout.</summary>
    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    public Func<bool>? DoneLast { get; set; }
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
    /// <summary>An item ticked with the mouse still waits for its move.</summary>
    internal bool Settling => _settle.Enabled;
    /// <summary>The rows as they are shown, for tests: items, "&gt;" restart, "*" add and "-" the divider.</summary>
    internal string Shown => string.Join("|", _lines.Select(line => line.Kind switch { RowKind.Item => (line.Item!.Done ? "+" : "") + line.Item.Text, RowKind.Restart => ">", RowKind.Add => "*", _ => "-" }));

    /// <summary>The zoom of the board; the font of the rows comes with it.</summary>
    internal float Zoom { get; private set; } = 1;
    internal void SetZoom(float zoom, Font font)
    {
        Zoom = zoom;
        Font = font;
        Relayout();
    }

    private int Px(float logical) => (int)Math.Round(logical * Zoom * DeviceDpi / 96f);
    private int Rows => _lines.Count;
    private MemoirItem? ItemAt(int row) => row >= 0 && row < Rows ? _lines[row].Item : null;
    private int IndexOf(int row) => ItemAt(row) is { } item ? Items.FindIndex(other => other.Id == item.Id) : -1;
    internal int RowOf(Guid id) => _lines.FindIndex(line => line.Item?.Id == id);
    private bool SameGroup(int row, int other) => ItemAt(row) is not null && ItemAt(other) is not null && _lines[row].Below == _lines[other].Below;

    /// <summary>The rows in their order: the items, starting over when all are finished, adding, and below them the finished ones.</summary>
    private List<Line> Arrange()
    {
        bool split = DoneLast?.Invoke() == true;
        if (split != _doneLast) { _doneLast = split; _held.Clear(); _settle.Stop(); }
        bool Low(MemoirItem item) => split && item.Done != (_held.TryGetValue(item.Id, out bool done) && done == item.Done);
        var lines = new List<Line>(Items.Count + 3);
        foreach (MemoirItem item in Items) if (!Low(item)) lines.Add(new(RowKind.Item, item));
        bool below = lines.Count < Items.Count;
        if (!ReadOnly)
        {
            if (Items.Count > 0 && _held.Count == 0 && Items.TrueForAll(item => item.Done)) lines.Add(new(RowKind.Restart));
            lines.Add(new(RowKind.Add));
        }
        if (!below) return lines;
        lines.Add(new(RowKind.Divider));
        foreach (MemoirItem item in Items) if (Low(item)) lines.Add(new(RowKind.Item, item, Below: true));
        return lines;
    }

    /// <summary>The waiting items move to their group.</summary>
    internal void Settle()
    {
        _settle.Stop();
        if (_held.Count == 0) return;
        if (_editing is { } id && _held.ContainsKey(id)) EndEdit(refocus: true); // the writing does not jump away with it
        _held.Clear();
        Relayout();
    }

    /// <summary>
    /// The row the keyboard stands on after the rows changed: the same item, or the next one of its group when the item left it.
    /// </summary>
    private int Follow(List<Line> before)
    {
        if (_row >= before.Count) return Allowed(_row);
        Line stood = before[_row];
        if (stood.Item is null) return _lines.FindIndex(line => line.Kind == stood.Kind) is >= 0 and var same ? same : Allowed(_row);
        int now = RowOf(stood.Item.Id);
        if (now < 0) return Allowed(_row);
        if (_lines[now].Below == stood.Below) return now;
        bool Group(Line line) => line.Item is not null && line.Below == stood.Below;
        int left = _lines.Count(Group);
        if (left > 0) return _lines.FindIndex(Group) + Math.Min(_row - before.FindIndex(Group), left - 1);
        return stood.Below ? now : _lines.FindIndex(line => line.Kind == RowKind.Add);
    }

    /// <summary>The divider is no place for the keyboard; an item always follows it.</summary>
    private int Allowed(int row)
    {
        row = Math.Clamp(row, 0, Math.Max(0, Rows - 1));
        return row < Rows && _lines[row].Kind == RowKind.Divider ? row + 1 : row;
    }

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

    private int[] Measure(List<Line> lines, int width)
    {
        int text = Math.Max(Px(40), width - Px(TextLeft) - Px(4));
        var tops = new int[lines.Count + 1];
        for (int i = 0; i < lines.Count; i++)
        {
            int height = lines[i].Item is { Text.Length: > 0 } item ? TextRenderer.MeasureText(item.Text, Font, new Size(text, int.MaxValue), Flags).Height : 0;
            tops[i + 1] = tops[i] + Math.Max(Px(lines[i].Kind == RowKind.Divider ? DividerHeight : RowHeight), height + Px(10));
        }
        return tops;
    }

    public int ContentHeight(int width) => Measure(Arrange(), width)[^1];

    /// <summary>Shows the current items of the note after they changed anywhere.</summary>
    public void Relayout()
    {
        int before = _tops[^1];
        List<Line> shown = _lines;
        _lines = Arrange();
        _tops = Measure(_lines, ClientSize.Width);
        _laidWidth = ClientSize.Width;
        if (Scrolls) AutoScrollMinSize = new(0, _tops[^1]);
        _row = Follow(shown);
        if (_editing is { } id)
        {
            int index = RowOf(id);
            if (index < 0) EndEdit(refocus: true);
            else
            {
                _row = index;
                string text = _lines[index].Item!.Text;
                if (_box.Text != text) { _loading = true; _box.Text = text; _box.SelectionStart = _box.TextLength; _loading = false; }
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

    /// <summary>Ticks or unticks an item. With the mouse it keeps its place for a moment, so the next click hits what it aimed at.</summary>
    internal void Toggle(int row, bool wait = false)
    {
        if (ReadOnly || IndexOf(row) is not (>= 0 and var index)) return;
        MemoirItem item = Items[index];
        bool stays = _lines[row].Below == item.Done;
        _held.Remove(item.Id);
        if (wait && _doneLast)
        {
            if (stays) _held[item.Id] = !item.Done;
            _settle.Stop();
            if (_held.Count > 0) _settle.Start();
        }
        Change(items => items[index].Done = !items[index].Done);
    }

    /// <summary>Unticks every item in one step.</summary>
    internal void StartOver()
    {
        if (ReadOnly || !Items.Exists(item => item.Done)) return;
        _held.Clear();
        _settle.Stop();
        Change(items => { foreach (MemoirItem item in items) item.Done = false; });
    }

    /// <summary>Moves an item to the place of another one of its group; the stored order follows.</summary>
    internal void Shift(int from, int to)
    {
        if (from == to || ReadOnly || !SameGroup(from, to)) return;
        int source = IndexOf(from), target = IndexOf(to);
        if (source < 0 || target < 0) return;
        Guid id = Items[source].Id;
        Change(items => { MemoirItem item = items[source]; items.RemoveAt(source); items.Insert(target, item); });
        _row = RowOf(id);
        Describe();
        Show(_row);
    }

    internal void Remove(int row)
    {
        if (ReadOnly || IndexOf(row) is not (>= 0 and var index)) return;
        if (_editing == Items[index].Id) { _editing = null; Focus(); _box.Visible = false; }
        Change(items => items.RemoveAt(index));
    }

    /// <summary>Adds an unfinished item at an index of the stored order and starts writing it.</summary>
    internal void Add(int index, string text = "")
    {
        if (ReadOnly || Items.Count >= MemoirDocument.MaxItems) return;
        var item = new MemoirItem { Text = text };
        Change(items => items.Insert(index, item));
        Edit(RowOf(item.Id), 0);
    }

    /// <summary>
    /// Enter in the text of an item: the rest moves to a new item below, in one step. With nothing left in front of the caret
    /// there is nothing to split off, because an empty item is not kept; only a selected text goes.
    /// </summary>
    private void Split(int row, string text, string rest)
    {
        if (ReadOnly || IndexOf(row) is not (>= 0 and var index)) return;
        MemoirItem item = Items[index];
        bool below = text.Trim().Length > 0;
        var added = new MemoirItem { Text = rest };
        if (below || rest != item.Text) Change(items =>
        {
            items[index].Text = below ? text : rest;
            if (below) items.Insert(index + 1, added);
        });
        Edit(RowOf(below ? added.Id : item.Id), 0);
    }

    /// <summary>Starts writing in a row; the caret goes to the given place or to the end.</summary>
    internal void Edit(int row, int caret = int.MaxValue)
    {
        if (ReadOnly) return;
        if (ItemAt(row) is not { } item)
        {
            RowKind kind = row >= 0 && row < Rows ? _lines[row].Kind : RowKind.Add;
            if (kind == RowKind.Restart) StartOver(); else if (kind == RowKind.Add) Add(Items.Count);
            return;
        }
        if (_editing is not null && _editing != item.Id)
        {
            DropEmpty();
            row = RowOf(item.Id);
        }
        _row = row;
        _editing = item.Id;
        _loading = true;
        _box.Text = item.Text;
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
                bool first = !SameGroup(row, row - 1);
                if (_box.TextLength > 0 && first) return;
                if (_box.TextLength == 0) { if (first) EndEdit(refocus: true); else Edit(row - 1); break; }
                string text = _box.Text;
                int current = IndexOf(row), above = IndexOf(row - 1);
                if (current < 0 || above < 0 || Items[above].Text.Length + text.Length > MemoirDocument.MaxItemText) return;
                Guid joined = Items[above].Id;
                int joint = Items[above].Text.Length;
                _editing = null;
                Change(items => { items[above].Text += text; items.RemoveAt(current); });
                Edit(RowOf(joined), joint);
                break;
            case Keys.Up when plain && _box.GetLineFromCharIndex(caret) == 0:
                if (_lines.FindLastIndex(Math.Max(0, row - 1), line => line.Item is not null) is not (>= 0 and var up) || up >= row) return;
                Edit(up); break;
            case Keys.Down when plain && _box.GetLineFromCharIndex(caret) == _box.GetLineFromCharIndex(_box.TextLength):
                if (_lines.FindIndex(row + 1, line => line.Item is not null) is not (>= 0 and var down)) return;
                Edit(down); break;
            case Keys.Space when e.Modifiers == Keys.Control:
                Guid? next = SameGroup(row, row + 1) ? ItemAt(row + 1)!.Id : SameGroup(row, row - 1) ? ItemAt(row - 1)!.Id : null;
                Toggle(row);
                if (!_doneLast) break;
                // The item moves at once; the writing goes on in the next one of the group.
                if (next is { } id) Edit(RowOf(id));
                else { EndEdit(refocus: true); Select(_lines.FindIndex(line => line.Kind == RowKind.Add)); }
                break;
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
            case Keys.Up: Select(_row > 0 && _lines[_row - 1].Kind == RowKind.Divider ? _row - 2 : _row - 1); break;
            case Keys.Down: Select(_row + 1); break;
            case Keys.Home: Select(0); break;
            case Keys.End: Select(Rows - 1); break;
            case Keys.Space: if (ItemAt(_row) is not null) Toggle(_row); else Edit(_row); break;
            case Keys.Enter or Keys.F2: Edit(_row); break;
            case Keys.Delete: Remove(_row); break;
            default: return;
        }
        e.SuppressKeyPress = true;
    }

    internal void Select(int row)
    {
        _row = Allowed(row);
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
        int place = _lines.Take(_row + 1).Count(line => line.Item is not null);
        string row = ItemAt(_row) is { } item ? $"{item.Text}, {(item.Done ? "hotovo" : "nehotovo")}, položka {place} z {Items.Count}"
            : _row < Rows && _lines[_row].Kind == RowKind.Restart ? "Začít znovu, odškrtne všechny položky" : "Přidat položku";
        AccessibleName = "Checklist, " + row;
        _box.AccessibleName = "Text položky " + place + " z " + Items.Count;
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

    /// <summary>Takes a message that belongs to the whole note, not to an item.</summary>
    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    public Func<Message, bool>? Pick { get; set; }

    protected override void WndProc(ref Message m) { if (Pick?.Invoke(m) != true) base.WndProc(ref m); }

    protected override void OnMouseDown(MouseEventArgs e)
    {
        base.OnMouseDown(e);
        int row = RowAt(e.Y);
        if (e.Button == MouseButtons.Right && ItemAt(row) is { } chosen)
        {
            Focus(); // ends writing, which may drop an empty row
            Select(Math.Max(0, RowOf(chosen.Id)));
            _menu.Show(this, e.Location);
            return;
        }
        if (e.Button != MouseButtons.Left) return;
        if (row < 0) { Focus(); return; }
        if (_lines[row].Kind == RowKind.Divider) { Focus(); return; }
        if (ItemAt(row) is not null && e.X < Px(TextLeft))
        {
            if (!ReadOnly) (_pressed, _press) = (row, e.Location);
            return;
        }
        Point at = e.Location;
        if (_lines[row].Kind == RowKind.Restart) { Focus(); StartOver(); return; }
        MemoirItem? aimed = ItemAt(row);
        Edit(row);
        if (_editing is not null && _editing == aimed?.Id) _box.Select(CaretAt(at), 0);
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
        Cursor = row < 0 ? Cursors.Default : _lines[row].Kind == RowKind.Divider ? Cursors.Default : ItemAt(row) is null || e.X < Px(TextLeft) ? Cursors.Hand : ReadOnly ? Cursors.Default : Cursors.IBeam;
        if (_pressed < 0) return;
        if (_drop < 0 && Math.Abs(e.Y - _press.Y) <= SystemInformation.DragSize.Height * 2) return;
        int y = e.Y - AutoScrollPosition.Y;
        // Only between the items of the same group.
        int[] group = [.. Enumerable.Range(0, Rows).Where(i => SameGroup(_pressed, i))];
        if (group.Length == 0) { _pressed = _drop = -1; return; }
        _drop = group[0] + group.Count(i => (_tops[i] + _tops[i + 1]) / 2 < y);
        Invalidate();
    }

    protected override void OnMouseUp(MouseEventArgs e)
    {
        base.OnMouseUp(e);
        (int pressed, int drop) = (_pressed, _drop);
        _pressed = _drop = -1;
        if (ItemAt(pressed) is not { } item) return;
        if (drop >= 0) { Shift(pressed, drop > pressed ? drop - 1 : drop); Invalidate(); return; }
        if (_editing is null) { Focus(); Select(pressed); }
        Toggle(RowOf(item.Id), wait: true);
    }

    // ---- Painting --------------------------------------------------------------------------------------------------

    protected override void OnPaint(PaintEventArgs e)
    {
        Graphics g = e.Graphics;
        g.Clear(BackColor);
        using Font done = new(Font, FontStyle.Strikeout), bold = new(Font, FontStyle.Bold), small = new(Font.FontFamily, Font.SizeInPoints - Zoom);
        const TextFormatFlags line = TextFormatFlags.VerticalCenter | TextFormatFlags.NoPadding | TextFormatFlags.EndEllipsis;
        float box = Px(BoxSize);
        for (int i = 0; i < Rows && i < _tops.Length - 1; i++)
        {
            Rectangle row = RowBounds(i), text = TextBounds(i);
            if (row.Bottom < e.ClipRectangle.Top || row.Top > e.ClipRectangle.Bottom) continue;
            g.SmoothingMode = SmoothingMode.AntiAlias;
            var square = new RectangleF(.8f, row.Y + (Px(RowHeight) - box) / 2f, box - 1.6f * Math.Min(1, Zoom), box - 1.6f * Math.Min(1, Zoom));
            RowKind kind = _lines[i].Kind;
            if (kind == RowKind.Divider)
            {
                string label = "Hotovo " + (Rows - i - 1);
                int width = TextRenderer.MeasureText(g, label, small, Size.Empty, TextFormatFlags.NoPadding).Width;
                TextRenderer.DrawText(g, label, small, new Rectangle(0, row.Y, row.Width, row.Height), _palette.Muted, line);
                using var rule = new Pen(_palette.Line);
                g.DrawLine(rule, width + Px(10), row.Y + row.Height / 2, row.Width - Px(4), row.Y + row.Height / 2);
                continue;
            }
            if (Focused && i == _row)
            {
                int left = Px(TextLeft) - Px(kind == RowKind.Restart ? 9 : 5);
                using GraphicsPath ring = MemoirIcons.Rounded(new RectangleF(left, row.Y + 1, row.Width - left - Px(2), row.Height - 3), Px(6));
                using var pen = new Pen(_palette.Accent, Math.Max(1, Px(1.5f)));
                g.DrawPath(pen, ring);
            }
            if (kind == RowKind.Restart)
            {
                MemoirIcons.Draw(g, MemoirIcon.Restart, new RectangleF(0, row.Y + (row.Height - Px(16)) / 2f, Px(16), Px(16)), _palette.Accent);
                TextRenderer.DrawText(g, "Začít znovu", bold, new Rectangle(Px(23), row.Y, row.Width - Px(23), row.Height), _palette.Accent, line);
                continue;
            }
            if (kind == RowKind.Add)
            {
                MemoirIcons.Draw(g, MemoirIcon.Plus, new RectangleF(0, row.Y + (row.Height - Px(16)) / 2f, Px(16), Px(16)), _palette.Faint);
                TextRenderer.DrawText(g, "Přidat položku", Font, new Rectangle(text.X, row.Y, text.Width, row.Height), _palette.Faint, line);
                if (ShowsCount && Items.Count > 0) TextRenderer.DrawText(g, Count, Font, new Rectangle(text.X, row.Y, text.Width, row.Height), _palette.Muted,
                    TextFormatFlags.VerticalCenter | TextFormatFlags.NoPadding | TextFormatFlags.Right);
                continue;
            }
            MemoirItem item = _lines[i].Item!;
            using (GraphicsPath path = MemoirIcons.Rounded(square, Zoom < 1 ? .2f * square.Width : Px(4.5f)))
            {
                if (item.Done)
                {
                    using (var fill = new SolidBrush(_palette.Accent)) g.FillPath(fill, path);
                    using var tick = new Pen(_palette.OnAccent, Math.Max(1.2f, 1.9f * Zoom * DeviceDpi / 96f)) { StartCap = LineCap.Round, EndCap = LineCap.Round, LineJoin = LineJoin.Round };
                    float u = box / 17f;
                    g.DrawLines(tick, [new PointF(square.X + 3.6f * u, square.Y + 8.1f * u), new PointF(square.X + 6.6f * u, square.Y + 11.1f * u), new PointF(square.X + 12 * u, square.Y + 4.7f * u)]);
                }
                else using (var edge = new Pen(_palette.Faint, 1.5f * Zoom * DeviceDpi / 96f)) g.DrawPath(edge, path);
            }
            if (item.Id == _editing) continue;
            int spare = row.Height <= Px(RowHeight) ? Math.Max(0, (text.Height - Font.Height) / 2) : 0;
            TextRenderer.DrawText(g, item.Text, item.Done ? done : Font, new Rectangle(text.X, text.Y + spare, text.Width, text.Height), item.Done ? _palette.Muted : _palette.Text, Flags);
        }
        if (_drop < 0) return;
        using var drop = new SolidBrush(_palette.Accent);
        g.FillRectangle(drop, 0, _tops[_drop] + AutoScrollPosition.Y - Px(1), ClientSize.Width, Px(3));
    }

    protected override void OnScroll(ScrollEventArgs e) { base.OnScroll(e); Invalidate(); }

    protected override void Dispose(bool disposing)
    {
        if (disposing) { _editing = null; _menu.Dispose(); _settle.Dispose(); }
        base.Dispose(disposing);
    }

    /// <summary>The text box of one item: one paragraph only, and the wheel belongs to the list or the page.</summary>
    internal sealed class ItemBox : TextBox
    {
        /// <summary>Takes a paste that is more than one text.</summary>
        [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
        public Func<bool>? Pasting { get; set; }
        /// <summary>A paste would not fit; nothing was inserted.</summary>
        public event Action? TooLong;
        [DllImport("user32.dll")] private static extern nint SendMessage(nint window, int message, nint wParam, nint lParam);

        // The text stands exactly where the painted row has it.
        private void Align() { if (IsHandleCreated) SendMessage(Handle, 0xD3, 3, 0); } // EM_SETMARGINS
        protected override void OnHandleCreated(EventArgs e) { base.OnHandleCreated(e); Align(); }
        protected override void OnFontChanged(EventArgs e) { base.OnFontChanged(e); Align(); }

        /// <summary>Writes over the selection. MaxLength limits only the keyboard, and a longer text could not be saved.</summary>
        public void Insert(string text)
        {
            if (TextLength - SelectionLength + text.Length > MaxLength) TooLong?.Invoke();
            else Paste(text);
        }

        protected override void WndProc(ref Message m)
        {
            if (m.Msg == 0x20A && Parent is { } list) { m.Result = SendMessage(list.Handle, m.Msg, m.WParam, m.LParam); return; }
            if (m.Msg == 0x302) // WM_PASTE
            {
                if (Pasting?.Invoke() == true) return;
                if (!ReadOnly && Clipboard.ContainsText()) Insert(string.Join(' ', Clipboard.GetText().Split(['\r', '\n'], StringSplitOptions.RemoveEmptyEntries)));
                return;
            }
            base.WndProc(ref m);
        }
    }
}
