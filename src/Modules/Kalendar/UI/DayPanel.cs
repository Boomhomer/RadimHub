using System.Drawing.Drawing2D;
using RadimHub.Controls;
using RadimHub.Modules.Kalendar.Data;

namespace RadimHub.Modules.Kalendar.UI;

/// <summary>
/// RH-077 CAL-S2: pravý panel rozdělené plochy pro vybraný den. Záhlaví dne, oblast celodenních a časově
/// neurčených záznamů s vlastním posuvem (nevytlačí osu) a svislá časová osa 00:00–24:00. Panel jen zobrazuje
/// data z <see cref="CalendarBook"/>; úpravy a mazání předává vlastníkovi stávajícími cestami.
/// </summary>
internal sealed class DayPanel : Panel
{
    private readonly ToolTip _tips;
    private readonly ContextMenuStrip _menu;
    private readonly Dictionary<Control, string> _tipCache = [];
    private Font _font = DefaultFont, _bold = DefaultFont, _small = DefaultFont;
    private ControlTokens _tokens = ControlTokens.Dark;
    private bool _dark = true;
    private bool _bound;

    public DayPanel(ToolTip tips, ContextMenuStrip menu)
    {
        _tips = tips;
        _menu = menu;
        Name = "DayPanel";
        AccessibleName = "Vybraný den";
        AccessibleRole = AccessibleRole.Pane;
        DoubleBuffered = true;
        Header = new DayHeader { Name = "DayHeader", TabIndex = 0 };
        AllDay = new AllDayList { Name = "AllDay", TabIndex = 1 };
        Timeline = new TimelineView { Name = "Timeline", TabIndex = 3 };
        EditorArea = new EditorArea { Name = "EditorArea", TabIndex = 1, Visible = false };
        Controls.Add(Timeline);
        Controls.Add(AllDay);
        Controls.Add(EditorArea);
        Controls.Add(Header);
        AllDay.TabIndex = 2;
        Header.KeyDown += (_, e) => OnItemKey(Header, e);
        Header.NowRequested += (_, _) => { Timeline.ScrollToNow(); FocusNearestEvent(); };
        Header.AddRequested += (_, _) => CreateRequested?.Invoke(this, null);
        TimelineCanvas canvas = Timeline.Canvas;
        canvas.ContextMenuStrip = _menu;
        canvas.KeyDown += (_, e) => OnItemKey(canvas, e);
        canvas.ItemActivated += (_, item) => Activate(item);
        canvas.HoverChanged += (_, item) => Tip(canvas, item?.ToolTipText ?? "");
        canvas.CurrentChanged += (_, item) =>
        {
            if (item != null) Timeline.EnsureVisible(item.Bounds);
            if (canvas.Focused && item != null && canvas.IsHandleCreated)
                _tips.Show(item.ToolTipText, canvas, new Point(item.Bounds.Left + LogicalToDeviceUnits(8), item.Bounds.Bottom + LogicalToDeviceUnits(4)), 6000);
            else if (item == null)
                _tips.Hide(canvas);
        };
        canvas.GotFocus += (_, _) =>
        {
            if (canvas.Current is { } item && canvas.IsHandleCreated)
                _tips.Show(item.ToolTipText, canvas, new Point(item.Bounds.Left + LogicalToDeviceUnits(8), item.Bounds.Bottom + LogicalToDeviceUnits(4)), 6000);
        };
        canvas.LostFocus += (_, _) => _tips.Hide(canvas);
        canvas.EmptyClicked += (_, minute) => CreateRequested?.Invoke(this, minute);
    }

    /// <summary>Oblast formuláře časované události (jediný <see cref="NoteEditor"/>, O9) mezi záhlavím a záznamy dne.</summary>
    public EditorArea EditorArea { get; }
    public bool HostsEditor => EditorArea.Editor != null;

    /// <summary>„+ Událost“ (null = výchozí začátek) nebo klik do volného místa osy (začátek přichycený na 15 min).</summary>
    public event EventHandler<int?>? CreateRequested;

    public void AttachEditor(NoteEditor editor)
    {
        if (ReferenceEquals(EditorArea.Editor, editor)) return;
        EditorArea.Attach(editor);
        EditorArea.Visible = true;
        PerformLayout();
    }

    public void DetachEditor()
    {
        if (EditorArea.Editor == null) return;
        EditorArea.Detach();
        EditorArea.Visible = false;
        PerformLayout();
    }

    public DayHeader Header { get; }
    public AllDayList AllDay { get; }
    public TimelineView Timeline { get; }
    public DateOnly Day { get; private set; }
    public bool IsToday { get; private set; }
    public IReadOnlyList<NoteLine> Lines => AllDay.Lines;
    /// <summary>Zobrazené události osy (kreslené položky, ne samostatná okna).</summary>
    public IReadOnlyList<EventItem> Blocks => Timeline.Canvas.EventItems;
    public IReadOnlyList<OverflowItem> Chips => Timeline.Canvas.Overflows;

    /// <summary>Úprava záznamu (klik, Enter, nabídka); vlastník otevře stávající editor.</summary>
    public event EventHandler<INoteView>? EditRequested;
    public event EventHandler<INoteView>? DeleteRequested;
    /// <summary>Indikátor „+N“: vlastník ukáže seznam skrytých událostí.</summary>
    public event EventHandler<OverflowItem>? OverflowRequested;

    public void SetFonts(Font font, Font bold, Font small)
    {
        _font = font; _bold = bold; _small = small;
        Header.SetFonts(font, bold, small);
        AllDay.SetFonts(font, bold, small);
        Timeline.Canvas.SetFonts(font, bold, small);
    }

    /// <summary>Zobrazí den. <paramref name="notes"/> jsou záznamy dne v pořadí <see cref="CalendarQueries.Order"/>.</summary>
    public void Bind(DateOnly day, IReadOnlyList<CalendarNote> notes, bool today, TimeZoneInfo zone, int nowMinute)
    {
        bool dayChanged = day != Day, first = !_bound;
        _bound = true;
        Day = day;
        IsToday = today;
        SuspendLayout();
        CalendarNote[] allDayEvents = notes.Where(EventSpanLayout.IsAllDayStripEvent).ToArray();
        Array.Sort(allDayEvents, EventSpanLayout.CompareForLanes);
        CalendarNote[] undatedNotes = notes.Where(n => !n.IsTimed && !n.AllDay).ToArray();
        CalendarNote[] timelineEvents = notes.Where(EventSpanLayout.IsTimelineEvent).ToArray();
        Header.Bind(day, today, notes.Count, timelineEvents.Length, TimeText.ClockChangeOn(zone, day));
        AllDay.Bind(day, [.. allDayEvents, .. undatedNotes], zone, _tokens, _dark, _font, line =>
        {
            line.ContextMenuStrip = _menu;
            line.MouseDown += (_, e) => { if (e.Button == MouseButtons.Left) EditRequested?.Invoke(this, line); };
            line.KeyDown += (_, e) => OnItemKey(line, e);
            line.GotFocus += (_, _) => { if (line.IsHandleCreated) _tips.Show(line.ToolTipText, line, new Point(LogicalToDeviceUnits(8), line.Height + LogicalToDeviceUnits(2)), 6000); };
            line.LostFocus += (_, _) => _tips.Hide(line);
        }, Untip);
        foreach (NoteLine line in AllDay.Lines) Tip(line, line.ToolTipText);
        Timeline.Canvas.Zone = zone;
        Timeline.Canvas.Bind(day, timelineEvents, today ? nowMinute : null);
        ResumeLayout(false);
        PerformLayout();
        if (dayChanged) AccessibilityNotifyClients(AccessibleEvents.NameChange, -1);
        // Výchozí pozice osy: 07:00, u dneška hodina před aktuálním časem; další dny pozici zachovají.
        if (first) Timeline.ScrollToMinute(today ? Math.Max(0, nowMinute - 60) : 7 * 60);
    }

    public void UpdateNow(bool today, int nowMinute)
    {
        if (IsToday != today)
        {
            IsToday = today;
            Header.SetToday(today);
        }
        Timeline.Canvas.SetNow(today ? nowMinute : null);
    }

    public void ApplyTheme(ControlTokens tokens, bool dark)
    {
        _tokens = tokens; _dark = dark;
        BackColor = tokens.Canvas;
        Header.ApplyTheme(tokens, dark);
        EditorArea.ApplyTheme(tokens);
        AllDay.ApplyTheme(tokens, dark, _font);
        Timeline.ApplyTheme(tokens, dark);
    }

    private void Activate(TimelineItem item)
    {
        if (item is EventItem ev) EditRequested?.Invoke(this, ev);
        else if (item is OverflowItem overflow) OverflowRequested?.Invoke(this, overflow);
    }

    private void Tip(Control control, string text)
    {
        if (_tipCache.TryGetValue(control, out string? current) && current == text) return;
        _tipCache[control] = text;
        _tips.SetToolTip(control, text.Length == 0 ? null : text);
    }

    private void Untip(Control control)
    {
        _tipCache.Remove(control);
        _tips.SetToolTip(control, null);
    }

    protected override void OnLayout(LayoutEventArgs levent)
    {
        int width = ClientSize.Width, height = ClientSize.Height;
        int header = Header.PreferredHeightFor(width);
        Header.SetBounds(0, 0, width, header);
        int available = Math.Max(0, height - header);
        // Formulář události dostane celou potřebnou výšku, pokud pod ním zůstane aspoň pruh celodenních záznamů a kus osy
        // (138 px); v nízkém okně má vlastní posuv.
        int editor = 0;
        if (EditorArea.Editor != null)
        {
            editor = Math.Min(EditorArea.PreferredHeightFor(width), Math.Max(LogicalToDeviceUnits(200), available - LogicalToDeviceUnits(138)));
            editor = Math.Min(editor, available);
        }
        EditorArea.SetBounds(0, header, width, editor);
        available = Math.Max(0, available - editor);
        // Oblast celodenních záznamů má nejvýše asi třetinu výšky; zbytek patří ose, i při mnoha poznámkách.
        int cap = Math.Max(AllDay.MinimumHeight, available * 35 / 100);
        int allDay = Math.Min(Math.Min(AllDay.PreferredHeight, cap), available);
        AllDay.SetBounds(0, header + editor, width, allDay);
        Timeline.SetBounds(0, header + editor + allDay, width, Math.Max(0, available - allDay));
    }

    // ---- klávesnice -------------------------------------------------------------------------------------

    /// <summary>Pořadí pro šipky: záhlaví, celodenní záznamy a osa (uvnitř osy chronologicky po položkách).</summary>
    private List<Control> Targets()
    {
        var order = new List<Control> { Header };
        order.AddRange(AllDay.Lines);
        if (Timeline.Canvas.Items.Count > 0) order.Add(Timeline.Canvas);
        return order;
    }

    private void OnItemKey(Control item, KeyEventArgs e)
    {
        TimelineCanvas canvas = Timeline.Canvas;
        if (e.Modifiers == Keys.None && e.KeyCode is Keys.Up or Keys.Down)
        {
            int step = e.KeyCode == Keys.Down ? 1 : -1;
            e.Handled = true;
            if (item == canvas && canvas.MoveCurrent(step)) return;
            List<Control> order = Targets();
            int index = order.IndexOf(item) + step;
            if (index < 0 || index >= order.Count) return;
            if (order[index] == canvas) canvas.SelectEdge(first: step > 0);
            FocusItem(order[index]);
        }
        else if (e.Modifiers == Keys.None && e.KeyCode == Keys.Home) { FocusHeader(); e.Handled = true; }
        else if (e.Modifiers == Keys.None && e.KeyCode == Keys.End)
        {
            List<Control> order = Targets();
            if (order[^1] == canvas) canvas.SelectEdge(first: false);
            FocusItem(order[^1]);
            e.Handled = true;
        }
        else if (e.KeyCode is Keys.Enter or Keys.Space && item == canvas && canvas.Current is { } current) { Activate(current); e.Handled = true; }
        else if (e.KeyCode == Keys.Enter && item is NoteLine line) { EditRequested?.Invoke(this, line); e.Handled = true; }
        else if (e.KeyCode == Keys.Delete && item == canvas && canvas.Current is EventItem ev) { DeleteRequested?.Invoke(this, ev); e.Handled = true; }
        else if (e.KeyCode == Keys.Delete && item is NoteLine target) { DeleteRequested?.Invoke(this, target); e.Handled = true; }
        else if ((e.KeyCode == Keys.Apps || e.KeyData == (Keys.Shift | Keys.F10)) && item == canvas && canvas.Current is EventItem menuItem)
        {
            _menu.Show(canvas, new Point(menuItem.Bounds.Left + LogicalToDeviceUnits(12), menuItem.Bounds.Top + Math.Min(menuItem.Bounds.Height, LogicalToDeviceUnits(24))));
            e.Handled = true;
        }
    }

    public void FocusItem(Control item)
    {
        item.Focus();
        if (item.Parent == AllDay) AllDay.EnsureVisible(item);
        else if (item == Timeline.Canvas && Timeline.Canvas.Current is { } current) Timeline.EnsureVisible(current.Bounds);
    }

    /// <summary>Fokus na záhlaví dne (cíl F6 a návrat po smazání).</summary>
    public void FocusHeader() => Header.Focus();

    /// <summary>Fokus na záznam podle ID: celodenní řádek, událost osy nebo „+N“ se skrytou událostí.</summary>
    public bool FocusNote(Guid id)
    {
        if (AllDay.Lines.FirstOrDefault(l => l.Note.Id == id) is { } line) { FocusItem(line); return true; }
        if (Timeline.Canvas.Find(id) is not { } item) return false;
        Timeline.Canvas.Select(item);
        FocusItem(Timeline.Canvas);
        return true;
    }

    private void FocusNearestEvent()
    {
        int top = -Timeline.AutoScrollPosition.Y;
        TimelineItem? first = Timeline.Canvas.Items.FirstOrDefault(i => i.Bounds.Bottom > top);
        if (first == null) return;
        Timeline.Canvas.Select(first);
        FocusItem(Timeline.Canvas);
    }
}

/// <summary>Záhlaví dne v pravém panelu; s fokusem slouží jako cíl F6 a začátek pořadí šipek.</summary>
internal sealed class DayHeader : Control
{
    private readonly FluentButton _now = new() { Name = "NowButton", Text = "Nyní", AccessibleName = "Posunout osu na aktuální čas", Width = 72 };
    private readonly FluentButton _add = new() { Name = "AddEvent", Text = "+ Událost", AccessibleName = "Přidat událost s časem do tohoto dne", Width = 104 };
    private readonly Font _title = new("Segoe UI", 13f, FontStyle.Bold);
    private Font _font = DefaultFont, _bold = DefaultFont, _small = DefaultFont;
    private ControlTokens _tokens = ControlTokens.Dark;
    private bool _dark = true;
    private int _total, _timed;

    public DayHeader()
    {
        SetStyle(ControlStyles.Selectable | ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint |
            ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true);
        TabStop = true;
        AccessibleRole = AccessibleRole.Grouping;
        AccessibleDescription = "Enter přidá událost, šipka dolů přejde na záznamy dne, F6 přepíná mezi oblastmi.";
        _now.Margin = Padding.Empty;
        _now.Visible = false;
        _now.Click += (_, _) => NowRequested?.Invoke(this, EventArgs.Empty);
        _add.Margin = Padding.Empty;
        _add.Click += (_, _) => AddRequested?.Invoke(this, EventArgs.Empty);
        Controls.Add(_now);
        Controls.Add(_add);
    }

    public DateOnly Day { get; private set; }
    public bool IsToday { get; private set; }
    public string? Holiday { get; private set; }
    public string? NameDay { get; private set; }
    public bool IsBridge { get; private set; }
    public ClockChange? ClockChange { get; private set; }
    public FluentButton NowButton => _now;
    public FluentButton AddButton => _add;
    public event EventHandler? NowRequested;
    /// <summary>„+ Událost“ nebo Enter na záhlaví dne.</summary>
    public event EventHandler? AddRequested;
    /// <summary>Zmrazení při obnově dat: tlačítko pro novou událost se vypne.</summary>
    [System.ComponentModel.DesignerSerializationVisibility(System.ComponentModel.DesignerSerializationVisibility.Hidden)]
    public bool AddEnabled { get => _add.Enabled; set => _add.Enabled = value; }

    public void SetFonts(Font font, Font bold, Font small) { _font = font; _bold = bold; _small = small; _now.Font = font; _add.Font = font; }

    public void Bind(DateOnly day, bool today, int total, int timed, ClockChange? change)
    {
        Day = day; IsToday = today; _total = total; _timed = timed; ClockChange = change;
        Holiday = CzechCalendar.HolidayName(day);
        NameDay = CzechNameDays.Text(day);
        IsBridge = CzechCalendar.IsBridge(day);
        _now.Visible = _nowShown = today;
        UpdateAccessibleName();
        PerformLayout();
        Invalidate();
    }

    public void SetToday(bool today)
    {
        IsToday = today;
        _now.Visible = _nowShown = today;
        UpdateAccessibleName();
        PerformLayout();
        Invalidate();
    }

    /// <summary>Text o změně času; osa zůstává nominální (24 stejných hodin).</summary>
    public static string? ClockText(ClockChange? change) => change switch
    {
        null => null,
        { Forward: true } c => $"Změna času: v {TimeText.Format(c.AtMinute)} se hodiny posunou na {TimeText.Format(c.ToMinute)} (den má 23 h). Osa ukazuje nominální čas.",
        { } c => $"Změna času: v {TimeText.Format(c.AtMinute)} se hodiny vrátí na {TimeText.Format(c.ToMinute)} (den má 25 h). Osa ukazuje nominální čas.",
    };

    private string InfoLine => string.Join(" · ", new[]
    {
        IsBridge ? DayInfo.BridgeTip : null,
        NameDay is { } names ? "Jmeniny: " + names : null,
        ClockText(ClockChange),
    }.Where(s => s != null));

    private void UpdateAccessibleName()
    {
        string count = _total switch { 0 => "bez záznamů", 1 => "1 záznam", < 5 => $"{_total} záznamy", _ => $"{_total} záznamů" };
        string timed = _timed > 0 ? $", časovaných {_timed}" : "";
        AccessibleName = $"Den: {DateText.DayName(Day)} {DateText.LongDate(Day)}{(IsToday ? ", dnes" : "")}{DayInfo.Spoken(Day)}" +
            $"{(ClockChange != null ? ", " + ClockText(ClockChange) : "")}, {count}{timed}";
    }

    private int Pad => LogicalToDeviceUnits(12);
    private int Left0 => LogicalToDeviceUnits(18);
    private int Buttons => LogicalToDeviceUnits(104) + LogicalToDeviceUnits(8) + (_nowShown ? LogicalToDeviceUnits(72) + LogicalToDeviceUnits(8) : 0);
    private int TextRight(int width) => width - LogicalToDeviceUnits(14) - Buttons;
    private bool _nowShown;

    public int PreferredHeightFor(int width)
    {
        int y = Pad + _title.Height + LogicalToDeviceUnits(2);
        if (Holiday != null) y += _font.Height;
        string info = InfoLine;
        if (info.Length > 0)
            y += TextRenderer.MeasureText(info, _small, new Size(Math.Max(40, TextRight(width) - Left0), int.MaxValue), TextFormatFlags.WordBreak | TextFormatFlags.NoPrefix).Height;
        return y + Pad;
    }

    public void ApplyTheme(ControlTokens tokens, bool dark)
    {
        _tokens = tokens; _dark = dark;
        BackColor = tokens.Canvas;
        _now.BackColor = tokens.Panel; _now.ForeColor = tokens.Text; _now.Accent = KalendarPalette.Accent(dark); _now.Invalidate();
        _add.BackColor = tokens.Panel; _add.ForeColor = tokens.Text; _add.Accent = KalendarPalette.Accent(dark); _add.Invalidate();
        Invalidate();
    }

    protected override void OnLayout(LayoutEventArgs levent)
    {
        base.OnLayout(levent);
        _now.Height = _add.Height = LogicalToDeviceUnits(32);
        _now.Width = LogicalToDeviceUnits(72);
        _add.Width = LogicalToDeviceUnits(104);
        int right = Width - LogicalToDeviceUnits(14);
        if (_nowShown) { _now.Location = new Point(right - _now.Width, Pad); right = _now.Left - LogicalToDeviceUnits(8); }
        _add.Location = new Point(right - _add.Width, Pad);
    }

    protected override bool IsInputKey(Keys keyData) => keyData is Keys.Up or Keys.Down or Keys.Home or Keys.End or Keys.Enter || base.IsInputKey(keyData);
    protected override void OnKeyDown(KeyEventArgs e)
    {
        if (e.KeyData == Keys.Enter && _add.Enabled) { AddRequested?.Invoke(this, EventArgs.Empty); e.Handled = true; }
        base.OnKeyDown(e);
    }
    protected override void OnGotFocus(EventArgs e) { Invalidate(); base.OnGotFocus(e); }
    protected override void OnLostFocus(EventArgs e) { Invalidate(); base.OnLostFocus(e); }
    protected override void OnMouseDown(MouseEventArgs e) { Focus(); base.OnMouseDown(e); }

    protected override void OnPaint(PaintEventArgs e)
    {
        Graphics g = e.Graphics;
        g.Clear(BackColor);
        var flags = TextFormatFlags.NoPrefix | TextFormatFlags.SingleLine | TextFormatFlags.EndEllipsis;
        int x = Left0, y = Pad, right = TextRight(Width);
        string name = DateText.DayName(Day);
        var measure = TextFormatFlags.NoPrefix | TextFormatFlags.SingleLine;
        Size nameSize = TextRenderer.MeasureText(g, name, _title, new Size(int.MaxValue, int.MaxValue), measure);
        TextRenderer.DrawText(g, name, _title, new Rectangle(x, y, Math.Max(0, right - x), _title.Height), IsToday ? KalendarPalette.Ink(_dark) : _tokens.Text, flags);
        int after = x + nameSize.Width + LogicalToDeviceUnits(4);
        string date = DateText.LongDate(Day);
        int dateTop = y + (_title.Height - _font.Height) / 2 + LogicalToDeviceUnits(1);
        Size dateSize = TextRenderer.MeasureText(g, date, _font, new Size(int.MaxValue, int.MaxValue), measure);
        TextRenderer.DrawText(g, date, _font, new Rectangle(after, dateTop, Math.Max(0, right - after), _font.Height), _tokens.Muted, flags);
        if (IsToday)
        {
            // Štítek „Dnes“: rámeček s textem, ne jen barva.
            int left = after + dateSize.Width + LogicalToDeviceUnits(8);
            Size text = TextRenderer.MeasureText(g, "Dnes", _small, Size.Empty, TextFormatFlags.NoPrefix | TextFormatFlags.NoPadding);
            var badge = new Rectangle(left, dateTop + (_font.Height - text.Height - LogicalToDeviceUnits(4)) / 2, text.Width + LogicalToDeviceUnits(14), text.Height + LogicalToDeviceUnits(4));
            if (badge.Right <= right)
            {
                var state = g.Save();
                g.SmoothingMode = SmoothingMode.AntiAlias;
                using (var pen = new Pen(KalendarPalette.Accent(_dark), LogicalToDeviceUnits(1)))
                    g.DrawRoundedRectangle(pen, badge, new Size(badge.Height, badge.Height));
                g.Restore(state);
                TextRenderer.DrawText(g, "Dnes", _small, badge, KalendarPalette.Ink(_dark),
                    TextFormatFlags.NoPrefix | TextFormatFlags.NoPadding | TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter);
            }
        }
        y += _title.Height + LogicalToDeviceUnits(2);
        if (Holiday != null)
        {
            TextRenderer.DrawText(g, Holiday, _font, new Rectangle(x, y, Math.Max(0, right - x), _font.Height), _tokens.Text, flags);
            y += _font.Height;
        }
        string info = InfoLine;
        if (info.Length > 0)
            TextRenderer.DrawText(g, info, _small, new Rectangle(x, y, Math.Max(0, right - x), Height - y), _tokens.Muted,
                TextFormatFlags.NoPrefix | TextFormatFlags.WordBreak);
        if (Focused)
        {
            using var focus = new Pen(KalendarPalette.Accent(_dark), LogicalToDeviceUnits(ControlTokens.FocusWidth));
            int inset = LogicalToDeviceUnits(2);
            g.DrawRectangle(focus, inset, inset, Width - 2 * inset - 1, Height - 2 * inset - 1);
        }
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing) _title.Dispose();
        base.Dispose(disposing);
    }
}

/// <summary>
/// Hostitel společného editoru poznámek a událostí v panelu dne,
/// oblast jen určuje okraje a posuv, když je formulář vyšší než vyhrazené místo.
/// </summary>
internal sealed class EditorArea : Panel
{
    private ControlTokens _tokens = ControlTokens.Dark;

    public EditorArea()
    {
        AutoScroll = true;
        DoubleBuffered = true;
        AccessibleRole = AccessibleRole.Grouping;
        AccessibleName = "Editor záznamu";
    }

    public NoteEditor? Editor { get; private set; }
    private int Pad => LogicalToDeviceUnits(14);

    public void Attach(NoteEditor editor)
    {
        Editor = editor;
        editor.HeightChanged += OnEditorHeight;
        Controls.Add(editor);
        AutoScrollPosition = Point.Empty;
        PerformLayout();
    }

    public void Detach()
    {
        if (Editor == null) return;
        Editor.HeightChanged -= OnEditorHeight;
        if (Editor.Parent == this) Controls.Remove(Editor);
        Editor = null;
    }

    private void OnEditorHeight(object? sender, EventArgs e) { PerformLayout(); Parent?.PerformLayout(); }

    public int PreferredHeightFor(int width) => Editor == null ? 0 : Editor.HeightFor(Math.Max(40, width - 2 * Pad - SystemInformation.VerticalScrollBarWidth)) + 2 * Pad;

    protected override void OnLayout(LayoutEventArgs levent)
    {
        if (Editor != null)
        {
            int width = Math.Max(40, ClientSize.Width - 2 * Pad - (VerticalScroll.Visible ? 0 : SystemInformation.VerticalScrollBarWidth));
            int height = Editor.HeightFor(width);
            Editor.SetBounds(Pad, AutoScrollPosition.Y + Pad, width, height);
            AutoScrollMinSize = new Size(0, height + 2 * Pad);
        }
        base.OnLayout(levent);
    }

    public void ApplyTheme(ControlTokens tokens)
    {
        _tokens = tokens;
        BackColor = tokens.Panel;
        Invalidate();
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        base.OnPaint(e);
        using var line = new Pen(_tokens.Border);
        e.Graphics.DrawLine(line, 0, ClientSize.Height - 1, ClientSize.Width, ClientSize.Height - 1);
    }
}

/// <summary>Celodenní a časově neurčené záznamy vybraného dne; vlastní posuv, výšku omezuje <see cref="DayPanel"/>.</summary>
internal sealed class AllDayList : Panel
{
    private readonly List<NoteLine> _lines = [];
    private Font _font = DefaultFont, _bold = DefaultFont, _small = DefaultFont;
    private ControlTokens _tokens = ControlTokens.Dark;
    private bool _dark = true;

    private int EventCount => _lines.Count(l => EventSpanLayout.IsAllDayStripEvent(l.Note));
    internal readonly FluentButton AddNote = new() { Text = "+ Poznámka", Name = "AddNote" };

    public AllDayList()
    {
        AutoScroll = true;
        DoubleBuffered = true;
        Controls.Add(AddNote);
        AccessibleName = "Celý den a poznámky dne";
        AccessibleRole = AccessibleRole.List;
    }

    public IReadOnlyList<NoteLine> Lines => _lines;
    private int SectionTitle => LogicalToDeviceUnits(26);
    private int NotesHeader => LogicalToDeviceUnits(34);
    private int LineHeight => LogicalToDeviceUnits(30);
    private int Pad => LogicalToDeviceUnits(6);
    private int AllDayHeaderHeight => EventCount > 0 ? SectionTitle : 0;
    public int MinimumHeight => AllDayHeaderHeight + NotesHeader + Pad + (_lines.Count > 0 ? LineHeight * Math.Min(2, _lines.Count) : 0);
    public int PreferredHeight => AllDayHeaderHeight + NotesHeader + Pad + _lines.Count * LineHeight + (_lines.Count > 0 ? Pad : 0);

    public void SetFonts(Font font, Font bold, Font small) { _font = font; _bold = bold; _small = small; }

    public void Bind(DateOnly day, IReadOnlyList<CalendarNote> notes, TimeZoneInfo zone, ControlTokens tokens, bool dark, Font font, Action<NoteLine> created,
        Action<NoteLine> removed)
    {
        SuspendLayout();
        for (int i = 0; i < notes.Count; i++)
        {
            bool isAllDayStrip = EventSpanLayout.IsAllDayStripEvent(notes[i]);
            if (i < _lines.Count)
            {
                _lines[i].Zone = zone;
                _lines[i].AllDayPillStyle = isAllDayStrip;
                _lines[i].Assign(notes[i], day);
                continue;
            }
            var line = new NoteLine(notes[i], day) { Zone = zone, AllDayPillStyle = isAllDayStrip };
            line.Assign(notes[i], day);
            line.ApplyTheme(tokens, dark, font);
            _lines.Add(line);
            Controls.Add(line);
            created(line);
        }
        for (int i = _lines.Count - 1; i >= notes.Count; i--)
        {
            NoteLine line = _lines[i];
            _lines.RemoveAt(i);
            removed(line);
            Controls.Remove(line);
            line.Dispose();
        }
        AccessibleName = notes.Count == 0 ? "Celý den a poznámky dne: žádné záznamy" : $"Celý den a poznámky dne: {notes.Count}";
        ResumeLayout(false);
        PerformLayout();
        Invalidate();
    }

    public void ApplyTheme(ControlTokens tokens, bool dark, Font font)
    {
        _tokens = tokens; _dark = dark;
        BackColor = tokens.Panel;
        AddNote.BackColor = tokens.Panel;
        AddNote.ForeColor = tokens.Text;
        AddNote.Accent = KalendarPalette.Accent(dark);
        AddNote.Font = font;
        foreach (NoteLine line in _lines) line.ApplyTheme(tokens, dark, font);
        Invalidate();
    }

    protected override void OnLayout(LayoutEventArgs levent)
    {
        int width = ClientSize.Width;
        if (PreferredHeight > ClientSize.Height && !VerticalScroll.Visible) width -= SystemInformation.VerticalScrollBarWidth;
        int y = AutoScrollPosition.Y + AllDayHeaderHeight;
        int left = LogicalToDeviceUnits(10);
        int notesHeaderY = y + EventCount * LineHeight;
        AddNote.SetBounds(width - left - LogicalToDeviceUnits(116), notesHeaderY + LogicalToDeviceUnits(3), LogicalToDeviceUnits(116), NotesHeader - Pad);
        bool heading = false;
        foreach (NoteLine line in _lines)
        {
            if (!heading && !EventSpanLayout.IsAllDayStripEvent(line.Note)) { heading = true; y = notesHeaderY + NotesHeader; }
            line.SetBounds(left, y, Math.Max(0, width - left - LogicalToDeviceUnits(10)), LineHeight);
            y += LineHeight;
        }
        AutoScrollMinSize = new Size(0, PreferredHeight);
        base.OnLayout(levent);
    }

    public void EnsureVisible(Control control)
    {
        int margin = LogicalToDeviceUnits(4), offset = -AutoScrollPosition.Y;
        if (control.Bottom + margin > ClientSize.Height) offset += control.Bottom + margin - ClientSize.Height;
        if (control.Top - SectionTitle < 0) offset += control.Top - SectionTitle;
        if (offset != -AutoScrollPosition.Y) AutoScrollPosition = new Point(0, Math.Max(0, offset));
    }

    protected override Point ScrollToControl(Control activeControl) => AutoScrollPosition;

    protected override void OnScroll(ScrollEventArgs se) { base.OnScroll(se); Invalidate(); }

    protected override void OnPaint(PaintEventArgs e)
    {
        base.OnPaint(e);
        Graphics g = e.Graphics;
        int top = AutoScrollPosition.Y;
        var flags = TextFormatFlags.NoPrefix | TextFormatFlags.SingleLine | TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis;
        int x = LogicalToDeviceUnits(18);
        if (EventCount > 0)
            TextRenderer.DrawText(g, "Celý den a vícedenní", _small, new Rectangle(x, top, ClientSize.Width - x, SectionTitle), _tokens.Muted, flags);
        int notesHeaderY = top + AllDayHeaderHeight + EventCount * LineHeight;
        TextRenderer.DrawText(g, "Poznámky dne", _small, new Rectangle(x, notesHeaderY,
            Math.Max(0, AddNote.Left - x), NotesHeader), _tokens.Muted, flags);
        using var line = new Pen(_tokens.Border);
        g.DrawLine(line, 0, ClientSize.Height - 1, ClientSize.Width, ClientSize.Height - 1);
    }
}

/// <summary>Posuvná oblast časové osy. Posun řídí vlastník (výchozí 07:00, u dneška hodina před aktuálním časem).</summary>
internal sealed class TimelineView : Panel
{
    private int? _pendingMinute = 7 * 60;

    public TimelineView()
    {
        AutoScroll = true;
        DoubleBuffered = true;
        AccessibleName = "Časová osa dne";
        AccessibleRole = AccessibleRole.List;
        Controls.Add(Canvas);
    }

    public TimelineCanvas Canvas { get; } = new() { Name = "TimelineCanvas" };

    public void ApplyTheme(ControlTokens tokens, bool dark)
    {
        BackColor = tokens.Panel;
        Canvas.ApplyTheme(tokens, dark);
    }

    /// <summary>Minuta na horním okraji viditelné části osy.</summary>
    public int TopMinute => Canvas.AxisScale.MinuteAt(Math.Max(0, -AutoScrollPosition.Y - Canvas.Top0));

    public void ScrollToMinute(int minute)
    {
        if (!IsHandleCreated || ClientSize.Height == 0) { _pendingMinute = minute; return; }
        _pendingMinute = null;
        PerformLayout();
        AutoScrollPosition = new Point(0, Math.Max(0, Canvas.YFor(Math.Clamp(minute, 0, TimelineLayout.Day))));
    }

    /// <summary>Aktuální čas asi v třetině výšky (o hodinu výš); bez čáry času na 07:00.</summary>
    public void ScrollToNow()
    {
        if (Canvas.NowMinute is int now) ScrollToMinute(Math.Max(0, now - 60));
        else ScrollToMinute(7 * 60);
    }

    protected override void OnLayout(LayoutEventArgs levent)
    {
        int width = ClientSize.Width;
        if (Canvas.PreferredHeight > ClientSize.Height && !VerticalScroll.Visible) width -= SystemInformation.VerticalScrollBarWidth;
        Canvas.SetBounds(0, AutoScrollPosition.Y, width, Canvas.PreferredHeight);
        AutoScrollMinSize = new Size(0, Canvas.PreferredHeight);
        base.OnLayout(levent);
        if (_pendingMinute is int minute && IsHandleCreated && ClientSize.Height > 0)
        {
            _pendingMinute = null;
            AutoScrollPosition = new Point(0, Math.Max(0, Canvas.YFor(minute)));
        }
    }

    protected override void OnHandleCreated(EventArgs e) { base.OnHandleCreated(e); PerformLayout(); }

    /// <summary>Posune osu tak, aby byl obdélník plátna (položka) vidět; vysoká položka od horního okraje.</summary>
    public void EnsureVisible(Rectangle canvasBounds)
    {
        int margin = LogicalToDeviceUnits(8), offset = -AutoScrollPosition.Y;
        Rectangle bounds = canvasBounds with { Y = canvasBounds.Y + Canvas.Top };
        if (bounds.Height + 2 * margin > ClientSize.Height) offset += bounds.Top - margin;
        else
        {
            if (bounds.Bottom + margin > ClientSize.Height) offset += bounds.Bottom + margin - ClientSize.Height;
            if (bounds.Top - margin < 0) offset += bounds.Top - margin;
        }
        if (offset != -AutoScrollPosition.Y) AutoScrollPosition = new Point(0, Math.Max(0, offset));
    }

    protected override Point ScrollToControl(Control activeControl) => AutoScrollPosition;
}

/// <summary>Kreslená položka osy (událost nebo „+N“) v souřadnicích plátna.</summary>
internal abstract class TimelineItem
{
    public Rectangle Bounds { get; internal set; }
    public int Index { get; internal set; }
    public abstract string AccessibleName { get; }
    public abstract string ToolTipText { get; }
    public abstract AccessibleRole Role { get; }
    public abstract string DefaultAction { get; }
    public abstract bool Contains(Guid id);
}

/// <summary>
/// Časovaná událost: neutrální zvýšený podklad, levý pruh v barvě druhu se značkou tvaru, čas a název.
/// Plná část pruhu odpovídá skutečnému intervalu; prodloužení na minimální výšku (před i za ním) má jen
/// tečkovaný obrys (CAL-R10, viz <see cref="EventBar"/>).
/// </summary>
internal sealed class EventItem(CalendarNote note, DateOnly day, TimelinePlacement placement, int realTop, int realBottom) : TimelineItem, INoteView
{
    public CalendarNote Note { get; } = note;
    public DateOnly Day { get; } = day;
    public TimelinePlacement Placement { get; } = placement;
    /// <summary>Svislé souřadnice skutečného začátku a konce na plátně (ze <c>StartMinute</c>, ne z vizuálního začátku).</summary>
    public int RealTop { get; } = realTop;
    public int RealBottom { get; } = realBottom;
    /// <summary>Výška skutečného intervalu v pixelech (bez prodloužení).</summary>
    public int RealHeight => RealBottom - RealTop;

    public string? Warning { get; init; }
    public TimeZoneInfo Zone { get; init; } = TimeZoneInfo.Local;
    public override string AccessibleName => SpokenName(Note, Placement.ConcurrentCount) +
        (Note.From < Day ? ", pokračuje z předchozího dne" : "") +
        (Note.To > Day ? ", pokračuje do dalšího dne" : "") +
        (Warning == null ? "" : ", " + Warning);
    public override AccessibleRole Role => AccessibleRole.ListItem;
    public override string DefaultAction => "Upravit";
    public override bool Contains(Guid id) => Note.Id == id;

    public static string SpokenName(CalendarNote note, int concurrent) =>
        $"{TimeText.FormatSlot(note.Time!.Value)}, {note.Text}, {NoteRules.Label(note.Kind)}" +
        (concurrent > 0 ? $", souběžně s dalšími událostmi: {concurrent}" : "");

    public override string ToolTipText => EventSpanLayout.BuildTooltip(Note, Day, Zone, Placement.ConcurrentCount, Placement.Extended);
}

/// <summary>
/// RH-077 CAL-R10: geometrie pruhu druhu v bloku události. Plná část vychází ze skutečného intervalu
/// (<c>StartMinute</c>–<c>EndMinute</c>), nikdy z vizuálního začátku: u krátké události posunuté před půlnocí
/// nahoru tak zůstane plná část dole u 24:00. Vizuální prodloužení před skutečným začátkem
/// (<see cref="Before"/>) a za koncem (<see cref="After"/>) se kreslí jen tečkovaně. Kratší skutečný interval než
/// <c>minimumMark</c> px (1 minuta je při 100 % méně než pixel) dostane jednoznačnou minimální značku
/// (<see cref="Marker"/>) na místě skutečného začátku, uvnitř bloku.
/// </summary>
internal readonly record struct EventBar(Rectangle Solid, Rectangle Before, Rectangle After, bool Marker)
{
    public static EventBar Compute(Rectangle block, int realTop, int realBottom, int barWidth, int inset, int minimumMark)
    {
        int x = block.X + inset, top = block.Top + inset, bottom = block.Bottom - inset;
        if (bottom - top < 1) { top = block.Top; bottom = Math.Max(block.Top + 1, block.Bottom); }
        int solidTop = Math.Clamp(realTop, top, bottom), solidBottom = Math.Clamp(realBottom, top, bottom);
        bool marker = solidBottom - solidTop < minimumMark;
        if (marker)
        {
            int height = Math.Min(Math.Max(1, minimumMark), bottom - top);
            solidTop = Math.Clamp(solidTop, top, bottom - height);
            solidBottom = solidTop + height;
        }
        return new(new Rectangle(x, solidTop, barWidth, solidBottom - solidTop),
            solidTop > top ? new Rectangle(x, top, barWidth, solidTop - top) : Rectangle.Empty,
            solidBottom < bottom ? new Rectangle(x, solidBottom, barWidth, bottom - solidBottom) : Rectangle.Empty,
            marker);
    }
}

/// <summary>Indikátor „+N“ skrytých souběžných událostí; Enter, mezerník nebo klik otevře seznam.</summary>
internal sealed class OverflowItem(DateOnly day, IReadOnlyList<CalendarNote> notes) : TimelineItem
{
    public DateOnly Day { get; } = day;
    public IReadOnlyList<CalendarNote> Notes { get; } = notes;
    public string Text => "+" + Notes.Count;
    public override AccessibleRole Role => AccessibleRole.ButtonDropDown;
    public override string DefaultAction => "Zobrazit seznam";
    public override bool Contains(Guid id) => Notes.Any(n => n.Id == id);

    public override string AccessibleName =>
        $"{Notes.Count} {(Notes.Count is >= 2 and <= 4 ? "další souběžné události" : Notes.Count == 1 ? "další souběžná událost" : "dalších souběžných událostí")}" +
        (Notes.Count > 0 ? $" od {TimeText.Format(Notes.Min(n => n.Slice(Day).StartMinute))}, Enter zobrazí seznam" : "");

    public override string ToolTipText => "Další souběžné události:" + Environment.NewLine +
        string.Join(Environment.NewLine, Notes.Take(12).Select(n => TimeText.FormatSlot(n.Slice(Day)) + " " + n.Text)) +
        (Notes.Count > 12 ? Environment.NewLine + "…" : "");
}

/// <summary>
/// Časová osa jako jeden kreslený prvek: mřížka (48 logických px na hodinu, silnější hodinové a jemné půlhodinové
/// linky), události a „+N“ podle <see cref="TimelineLayout"/>, čára aktuálního času. Položky nejsou samostatná
/// okna (200 událostí v dni by jinak stálo stovky ms na přepnutí dne); fokus, klávesnice, tooltip a místní
/// nabídka jdou přes aktuální položku a čtečka obrazovky dostává podřízené přístupné objekty.
/// </summary>
internal sealed class TimelineCanvas : Control
{
    public const int HourLogical = 48, MinimumBlockLogical = 22, ColumnLogical = 90;
    private CalendarNote[] _notes = [];
    private List<TimelineItem> _items = [];
    private List<EventItem> _events = [];
    private List<OverflowItem> _overflows = [];
    private Font _font = DefaultFont, _bold = DefaultFont, _small = DefaultFont;
    private ControlTokens _tokens = ControlTokens.Dark;
    private bool _dark = true;
    private int _arrangedWidth = -1;
    private bool _dirty = true;
    private TimelineItem? _hover;

    public TimelineCanvas()
    {
        SetStyle(ControlStyles.Selectable | ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint |
            ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true);
        TabStop = false;
        AccessibleRole = AccessibleRole.List;
        AccessibleName = "Časová osa dne";
        AccessibleDescription = "Šipky přecházejí chronologicky mezi událostmi, Enter upraví, Delete smaže, Shift+F10 otevře nabídku.";
    }

    public DateOnly Day { get; private set; }
    public int? NowMinute { get; private set; }
    /// <summary>Položky chronologicky (podle horního okraje, pak sloupce); stejné pořadí jako šipky a čtečka.</summary>
    public IReadOnlyList<TimelineItem> Items => _items;
    public IReadOnlyList<EventItem> EventItems => _events;
    public IReadOnlyList<OverflowItem> Overflows => _overflows;
    public TimelineResult? Result { get; private set; }
    /// <summary>Aktuální položka (fokus klávesnice, cíl nabídky); nezávislá na vybraném dni.</summary>
    public TimelineItem? Current { get; private set; }
    public event EventHandler<TimelineItem>? ItemActivated;
    /// <summary>Klik levým tlačítkem do volného místa osy: začátek úseku 15 min pod kurzorem (nikdy 24:00).</summary>
    public event EventHandler<int>? EmptyClicked;
    /// <summary>Při zmrazení kvůli obnově dat klik do volného místa nic nevytvoří.</summary>
    [System.ComponentModel.DesignerSerializationVisibility(System.ComponentModel.DesignerSerializationVisibility.Hidden)]
    public bool CreateEnabled { get; set; } = true;

    /// <summary>Začátek nové události pro bod plátna (stejný výpočet jako klik).</summary>
    public int StartAt(Point point) => AxisScale.StartAt(point.Y - Top0);
    public event EventHandler<TimelineItem?>? HoverChanged;
    public event EventHandler<TimelineItem?>? CurrentChanged;

    public TimelineScale AxisScale => new(LogicalToDeviceUnits(HourLogical));
    public int Top0 => LogicalToDeviceUnits(12);
    public int Gutter => LogicalToDeviceUnits(56);
    public int AreaLeft => Gutter + LogicalToDeviceUnits(6);
    public int AreaRight => Width - LogicalToDeviceUnits(12);
    public int PreferredHeight => Top0 + AxisScale.Height + LogicalToDeviceUnits(14);
    public int YFor(int minute) => Top0 + AxisScale.Pixel(minute);
    public int MinimumMinutes => AxisScale.MinutesFor(LogicalToDeviceUnits(MinimumBlockLogical));
    public int MaxColumns => Math.Max(2, (AreaRight - AreaLeft) / LogicalToDeviceUnits(ColumnLogical));

    public void SetFonts(Font font, Font bold, Font small) { _font = font; _bold = bold; _small = small; Font = font; }

    internal TimeZoneInfo Zone = TimeZoneInfo.Local;

    public void Bind(DateOnly day, CalendarNote[] notes, int? nowMinute)
    {
        Day = day;
        _notes = notes;
        NowMinute = nowMinute;
        _dirty = true;
        Arrange();
        Invalidate();
    }

    public void SetNow(int? minute)
    {
        if (NowMinute == minute) return;
        int? old = NowMinute;
        NowMinute = minute;
        if (old is int o) Invalidate(NowBand(o));
        if (minute is int n) Invalidate(NowBand(n));
    }

    /// <summary>Pás čáry času: jen ten se při posunu času překreslí.</summary>
    public Rectangle NowBand(int minute) => new(0, YFor(minute) - LogicalToDeviceUnits(10), Width, LogicalToDeviceUnits(20));

    public void ApplyTheme(ControlTokens tokens, bool dark)
    {
        _tokens = tokens; _dark = dark;
        BackColor = tokens.Panel;
        Invalidate();
    }

    protected override void OnSizeChanged(EventArgs e)
    {
        base.OnSizeChanged(e);
        if (Width != _arrangedWidth) Arrange();
    }

    protected override void OnDpiChangedAfterParent(EventArgs e) { base.OnDpiChangedAfterParent(e); _dirty = true; Arrange(); }

    /// <summary>Rozmístí položky podle <see cref="TimelineLayout"/>; aktuální položka zůstane, pokud událost trvá.</summary>
    public void Arrange()
    {
        if (!_dirty && Width == _arrangedWidth) return;
        _dirty = false;
        _arrangedWidth = Width;
        Guid? current = Current switch { EventItem e => e.Note.Id, OverflowItem o => o.Notes.FirstOrDefault()?.Id, _ => null };
        TimelineResult result = TimelineLayout.Arrange(_notes.Select(n =>
        {
            var part = n.Slice(Day);
            return new TimelineInput(n.Id, n.Sequence, part.StartMinute, part.EndMinute);
        }), MinimumMinutes, MaxColumns);
        Result = result;
        Dictionary<Guid, CalendarNote> byId = _notes.ToDictionary(n => n.Id);
        int area = Math.Max(1, AreaRight - AreaLeft), gap = LogicalToDeviceUnits(3);
        Rectangle Box(int column, int span, int count, int start, int end)
        {
            int left = AreaLeft + area * column / count, right = AreaLeft + area * (column + span) / count;
            int top = YFor(start);
            return new Rectangle(left, top, Math.Max(1, right - left - gap), Math.Max(1, YFor(end) - top - 1));
        }
        var events = new List<EventItem>();
        foreach (TimelinePlacement p in result.Items)
        {
            if (p.Hidden) continue;
            var item = new EventItem(byId[p.Id], Day, p, YFor(p.StartMinute), YFor(p.EndMinute))
            {
                Warning = TimeText.Warning(byId[p.Id].From, byId[p.Id].Time!.Value, Zone),
                Zone = Zone,
                Bounds = Box(p.Column, p.ColumnSpan, p.ColumnCount, p.VisualStart, p.VisualEnd),
            };
            events.Add(item);
        }
        var overflows = result.Overflows.Select(o => new OverflowItem(Day, o.Ids.Select(id => byId[id]).ToArray())
        {
            Bounds = Box(o.Column, 1, o.ColumnCount, o.VisualStart, o.VisualEnd),
        }).ToList();
        _events = events;
        _overflows = overflows;
        _items = events.Cast<TimelineItem>().Concat(overflows).OrderBy(i => i.Bounds.Top).ThenBy(i => i.Bounds.Left).ToList();
        for (int i = 0; i < _items.Count; i++) _items[i].Index = i;
        _hover = null;
        Current = current is Guid id ? Find(id) : null;
        TabStop = _items.Count > 0;
        AccessibleName = _notes.Length == 0 ? "Časová osa dne: bez časovaných událostí"
            : $"Časová osa dne: {_notes.Length} {(_notes.Length is >= 2 and <= 4 ? "události" : _notes.Length == 1 ? "událost" : "událostí")}";
        AccessibilityNotifyClients(AccessibleEvents.Reorder, -1);
        Invalidate();
    }

    /// <summary>Událost podle ID, nebo „+N“, které ji skrývá.</summary>
    public TimelineItem? Find(Guid id) => _events.FirstOrDefault(e => e.Note.Id == id) as TimelineItem ?? _overflows.FirstOrDefault(o => o.Contains(id));

    public TimelineItem? ItemAt(Point point)
    {
        for (int i = _items.Count - 1; i >= 0; i--) if (_items[i].Bounds.Contains(point)) return _items[i];
        return null;
    }

    public void Select(TimelineItem? item)
    {
        if (ReferenceEquals(item, Current)) { if (item != null) CurrentChanged?.Invoke(this, item); return; }
        if (Current != null) Invalidate(Inflate(Current.Bounds));
        Current = item;
        if (item != null)
        {
            Invalidate(Inflate(item.Bounds));
            if (Focused)
            {
                AccessibilityNotifyClients(AccessibleEvents.Focus, item.Index);
                AccessibilityNotifyClients(AccessibleEvents.Selection, item.Index);
            }
        }
        CurrentChanged?.Invoke(this, item);
    }

    /// <summary>První nebo poslední položka (vstup šipkami do osy).</summary>
    public void SelectEdge(bool first)
    {
        if (_items.Count > 0) Select(first ? _items[0] : _items[^1]);
    }

    /// <summary>Posun na další nebo předchozí položku; false na okraji (vlastník přejde na předchozí prvek).</summary>
    public bool MoveCurrent(int step)
    {
        if (_items.Count == 0) return false;
        int index = Current == null ? (step > 0 ? 0 : _items.Count - 1) : Current.Index + step;
        if (index < 0 || index >= _items.Count) return false;
        Select(_items[index]);
        return true;
    }

    private Rectangle Inflate(Rectangle bounds) => Rectangle.Inflate(bounds, LogicalToDeviceUnits(2), LogicalToDeviceUnits(2));

    protected override bool IsInputKey(Keys keyData) =>
        keyData is Keys.Up or Keys.Down or Keys.Home or Keys.End or Keys.Enter or Keys.Space or Keys.Delete or Keys.Apps || base.IsInputKey(keyData);

    protected override void OnGotFocus(EventArgs e)
    {
        base.OnGotFocus(e);
        if (Current == null && _items.Count > 0) Select(_items[0]);
        else if (Current != null) { Invalidate(Inflate(Current.Bounds)); AccessibilityNotifyClients(AccessibleEvents.Focus, Current.Index); }
    }

    protected override void OnLostFocus(EventArgs e)
    {
        base.OnLostFocus(e);
        if (Current != null) Invalidate(Inflate(Current.Bounds));
    }

    protected override void OnMouseDown(MouseEventArgs e)
    {
        base.OnMouseDown(e);
        TimelineItem? hit = ItemAt(e.Location);
        if (hit == null)
        {
            // Volné místo: nová událost v úseku pod kurzorem; blok a „+N“ mají vlastní akce.
            if (e.Button == MouseButtons.Left && CreateEnabled && e.X >= AreaLeft && e.Y >= Top0 && e.Y < YFor(TimelineLayout.Day))
                EmptyClicked?.Invoke(this, StartAt(e.Location));
            return;
        }
        Select(hit);
        Focus();
        if (e.Button == MouseButtons.Left) ItemActivated?.Invoke(this, hit);
    }

    protected override void OnMouseMove(MouseEventArgs e)
    {
        base.OnMouseMove(e);
        TimelineItem? hit = ItemAt(e.Location);
        Cursor = hit != null ? Cursors.Hand : CreateEnabled && e.X >= AreaLeft ? Cursors.Cross : Cursors.Default;
        if (ReferenceEquals(hit, _hover)) return;
        if (_hover != null) Invalidate(Inflate(_hover.Bounds));
        _hover = hit;
        if (hit != null) Invalidate(Inflate(hit.Bounds));
        HoverChanged?.Invoke(this, hit);
    }

    protected override void OnMouseLeave(EventArgs e)
    {
        base.OnMouseLeave(e);
        if (_hover == null) return;
        Invalidate(Inflate(_hover.Bounds));
        _hover = null;
        HoverChanged?.Invoke(this, null);
    }

    // ---- kreslení ---------------------------------------------------------------------------------------

    protected override void OnPaint(PaintEventArgs e)
    {
        Graphics g = e.Graphics;
        g.Clear(BackColor);
        Rectangle clip = e.ClipRectangle;
        Color fine = KalendarPalette.Blend(_tokens.Panel, _tokens.Border, 45);
        using (var hourPen = new Pen(_tokens.Border, LogicalToDeviceUnits(1)))
        using (var halfPen = new Pen(fine, 1) { DashStyle = DashStyle.Dot })
        {
            var flags = TextFormatFlags.NoPrefix | TextFormatFlags.SingleLine | TextFormatFlags.Right | TextFormatFlags.VerticalCenter;
            int labelRight = Gutter - LogicalToDeviceUnits(4);
            for (int hour = 0; hour <= 24; hour++)
            {
                int y = YFor(hour * 60);
                if (y - _small.Height > clip.Bottom || YFor(hour * 60 + 30) < clip.Top) continue;
                g.DrawLine(hourPen, Gutter, y, Width, y);
                TextRenderer.DrawText(g, hour.ToString("00") + ":00", _small, new Rectangle(0, y - _small.Height / 2, labelRight, _small.Height), _tokens.Muted, flags);
                if (hour < 24)
                {
                    int half = YFor(hour * 60 + 30);
                    g.DrawLine(halfPen, AreaLeft, half, Width, half);
                }
            }
        }
        foreach (TimelineItem item in _items)
        {
            if (!item.Bounds.IntersectsWith(clip)) continue;
            if (item is EventItem ev) DrawEvent(g, ev);
            else if (item is OverflowItem overflow) DrawOverflow(g, overflow);
        }
        if (NowMinute is int now && NowBand(now).IntersectsWith(clip)) DrawNow(g, now);
    }

    private bool IsCurrent(TimelineItem item) => ReferenceEquals(item, Current) && Focused;

    /// <summary>Pruh druhu bloku v pixelech plátna (CAL-R10); stejný výpočet používá kreslení i testy.</summary>
    public EventBar BarFor(EventItem item) => EventBar.Compute(item.Bounds, item.RealTop, item.RealBottom,
        LogicalToDeviceUnits(4), LogicalToDeviceUnits(2), LogicalToDeviceUnits(3));

    private void DrawEvent(Graphics g, EventItem item)
    {
        Rectangle r = item.Bounds;
        bool focused = IsCurrent(item), hover = ReferenceEquals(item, _hover);
        Color kind = KalendarPalette.Kind(item.Note.Kind, _dark);
        Color surface = KalendarPalette.EventFill(item.Note.Kind, _tokens, _dark, focused, hover);
        Color edge = KalendarPalette.EventBorder(item.Note.Kind, _tokens, _dark, focused);
        bool contBefore = item.Note.From < Day;
        bool contAfter = item.Note.To > Day;
        GraphicsState state = g.Save();
        g.SmoothingMode = SmoothingMode.AntiAlias;
        int radius = LogicalToDeviceUnits(4);
        var box = new Rectangle(r.X, r.Y, r.Width - 1, r.Height - 1);
        using (var path = KalendarPalette.SelectiveRounded(box, radius, !contBefore, !contBefore, !contAfter, !contAfter))
        {
            using var fill = new SolidBrush(surface);
            g.FillPath(fill, path);
            using var border = new Pen(edge, focused ? LogicalToDeviceUnits(ControlTokens.FocusWidth) : 1);
            g.DrawPath(border, path);
        }
        g.Restore(state);
        // Pruh druhu (CAL-R10): plná část = skutečný interval, prodloužení před ním i za ním jen tečkovaný obrys.
        int bar = LogicalToDeviceUnits(4), inset = LogicalToDeviceUnits(2);
        EventBar geometry = BarFor(item);
        using (var fill = new SolidBrush(kind))
        {
            g.FillRectangle(fill, geometry.Solid);
            // Minimální značka velmi krátkého intervalu: plný úsek a vodorovná ryska, aby nevypadala jako delší událost.
            if (geometry.Marker)
                g.FillRectangle(fill, geometry.Solid.Right, geometry.Solid.Top + (geometry.Solid.Height - Math.Max(1, LogicalToDeviceUnits(1))) / 2,
                    LogicalToDeviceUnits(4), Math.Max(1, LogicalToDeviceUnits(1)));
        }
        using (var dotted = new Pen(kind, 1) { DashStyle = DashStyle.Dot })
            foreach (Rectangle part in new[] { geometry.Before, geometry.After })
                if (part.Height > 1) g.DrawRectangle(dotted, part.X, part.Y, part.Width - 1, part.Height - 1);
        int pad = LogicalToDeviceUnits(6), marker = LogicalToDeviceUnits(10);
        int textLeft = r.X + inset + bar + pad;
        int lineHeight = _font.Height;
        KalendarPalette.DrawMarker(g, new RectangleF(textLeft, r.Y + pad / 2f + (lineHeight - marker) / 2f + 1, marker, marker), item.Note.Kind, _dark);
        int left = textLeft + marker + LogicalToDeviceUnits(6), right = r.Right - pad;
        var single = TextFormatFlags.NoPrefix | TextFormatFlags.SingleLine | TextFormatFlags.EndEllipsis | TextFormatFlags.VerticalCenter;
        TimeSlot slot = item.Note.Slice(Day);
        string markerText = (item.Warning == null ? "" : "⚠ ") + (contBefore ? "↳ " : "");
        string suffixText = contAfter ? " →" : "";
        int top = r.Y + pad / 2;
        if (r.Height < lineHeight * 2 + pad)
        {
            // Jednořádkový blok: „09:00 Název“ (+ nebarevná indikace pokračování přes půlnoc).
            string start = markerText + TimeText.Format(slot.StartMinute) + " ";
            int width = TextRenderer.MeasureText(g, start, _small, Size.Empty, TextFormatFlags.NoPrefix | TextFormatFlags.SingleLine).Width;
            TextRenderer.DrawText(g, start, _small, new Rectangle(left, top, Math.Max(0, right - left), lineHeight), _tokens.Muted, single);
            int titleLeft = Math.Min(right, left + width);
            TextRenderer.DrawText(g, item.Note.Text + suffixText, _font, new Rectangle(titleLeft, top, Math.Max(0, right - titleLeft), lineHeight), _tokens.Text, single);
        }
        else
        {
            TextRenderer.DrawText(g, markerText + TimeText.FormatSlot(slot) + suffixText, _small, new Rectangle(left, top, Math.Max(0, right - left), lineHeight), _tokens.Muted, single);
            int titleTop = top + lineHeight;
            TextRenderer.DrawText(g, item.Note.Text, _font, new Rectangle(textLeft, titleTop, Math.Max(0, right - textLeft), Math.Max(0, r.Bottom - titleTop - pad / 2)), _tokens.Text,
                TextFormatFlags.NoPrefix | TextFormatFlags.WordBreak | TextFormatFlags.EndEllipsis);
        }
    }

    private void DrawOverflow(Graphics g, OverflowItem item)
    {
        Rectangle r = item.Bounds;
        bool focused = IsCurrent(item), hover = ReferenceEquals(item, _hover);
        GraphicsState state = g.Save();
        g.SmoothingMode = SmoothingMode.AntiAlias;
        int radius = LogicalToDeviceUnits(4);
        var box = new Rectangle(r.X, r.Y, r.Width - 1, r.Height - 1);
        using (var fill = new SolidBrush(focused ? KalendarPalette.Selected(_tokens, _dark) : hover ? KalendarPalette.Hover(_tokens) : _tokens.Canvas))
            g.FillRoundedRectangle(fill, box, new Size(radius, radius));
        using (var pen = new Pen(focused ? KalendarPalette.Accent(_dark) : _tokens.Border, focused ? LogicalToDeviceUnits(ControlTokens.FocusWidth) : 1) { DashStyle = focused ? DashStyle.Solid : DashStyle.Dash })
            g.DrawRoundedRectangle(pen, focused ? Rectangle.Inflate(box, -1, -1) : box, new Size(radius, radius));
        g.Restore(state);
        TextRenderer.DrawText(g, item.Text, _font, new Rectangle(r.X, r.Y, r.Width, Math.Min(r.Height, _font.Height + LogicalToDeviceUnits(6))), KalendarPalette.Ink(_dark),
            TextFormatFlags.NoPrefix | TextFormatFlags.SingleLine | TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter);
    }

    private void DrawNow(Graphics g, int minute)
    {
        Color color = KalendarPalette.Accent(_dark);
        int y = YFor(minute), thick = LogicalToDeviceUnits(2);
        using var pen = new Pen(color, thick);
        g.DrawLine(pen, Gutter, y, Width, y);
        GraphicsState state = g.Save();
        g.SmoothingMode = SmoothingMode.AntiAlias;
        int r = LogicalToDeviceUnits(5);
        using var dot = new SolidBrush(color);
        g.FillEllipse(dot, Gutter - r, y - r, 2 * r, 2 * r);
        g.Restore(state);
        // Popisek času v pruhu popisků: akcentní podklad, text v kontrastní barvě.
        string text = TimeText.Format(minute);
        Size size = TextRenderer.MeasureText(g, text, _small, Size.Empty, TextFormatFlags.NoPrefix | TextFormatFlags.NoPadding);
        var box = new Rectangle(Gutter - r - size.Width - LogicalToDeviceUnits(8), y - size.Height / 2 - LogicalToDeviceUnits(1),
            size.Width + LogicalToDeviceUnits(6), size.Height + LogicalToDeviceUnits(2));
        g.FillRectangle(dot, box);
        TextRenderer.DrawText(g, text, _small, box, KalendarPalette.OnAccent(_dark),
            TextFormatFlags.NoPrefix | TextFormatFlags.NoPadding | TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter);
    }

    // ---- přístupnost --------------------------------------------------------------------------------------

    protected override AccessibleObject CreateAccessibilityInstance() => new CanvasAccessible(this);

    private sealed class CanvasAccessible(TimelineCanvas owner) : ControlAccessibleObject(owner)
    {
        public override int GetChildCount() => owner._items.Count;
        public override AccessibleObject? GetChild(int index) =>
            index >= 0 && index < owner._items.Count ? new ItemAccessible(owner, owner._items[index], this) : null;
        public override AccessibleObject? GetFocused() =>
            owner.Focused && owner.Current != null ? GetChild(owner.Current.Index) : owner.Focused ? this : null;
        public override AccessibleObject? GetSelected() => owner.Current != null ? GetChild(owner.Current.Index) : null;
        public override AccessibleObject? HitTest(int x, int y) =>
            owner.ItemAt(owner.PointToClient(new Point(x, y))) is { } item ? GetChild(item.Index) : base.HitTest(x, y);
    }

    private sealed class ItemAccessible(TimelineCanvas owner, TimelineItem item, AccessibleObject parent) : AccessibleObject
    {
        public override string? Name { get => item.AccessibleName; set { } }
        public override AccessibleRole Role => item.Role;
        public override AccessibleObject? Parent => parent;
        public override string? DefaultAction => item.DefaultAction;
        public override string? Description => item is EventItem ? "Enter upraví, Delete smaže, Shift+F10 otevře nabídku." : "Enter zobrazí seznam skrytých událostí.";
        public override Rectangle Bounds => owner.RectangleToScreen(item.Bounds);

        public override AccessibleStates State
        {
            get
            {
                AccessibleStates state = AccessibleStates.Focusable | AccessibleStates.Selectable;
                if (ReferenceEquals(owner.Current, item)) state |= AccessibleStates.Selected | (owner.Focused ? AccessibleStates.Focused : 0);
                Rectangle visible = owner.Parent is { } view ? owner.RectangleToClient(view.RectangleToScreen(view.ClientRectangle)) : owner.ClientRectangle;
                if (!visible.IntersectsWith(item.Bounds)) state |= AccessibleStates.Offscreen;
                return state;
            }
        }

        public override void DoDefaultAction() { owner.Select(item); owner.Focus(); owner.ItemActivated?.Invoke(owner, item); }

        public override void Select(AccessibleSelection flags)
        {
            if ((flags & (AccessibleSelection.TakeFocus | AccessibleSelection.TakeSelection)) == 0) return;
            owner.Select(item);
            if ((flags & AccessibleSelection.TakeFocus) != 0) owner.Focus();
        }

        public override AccessibleObject? Navigate(AccessibleNavigation direction)
        {
            int index = direction switch
            {
                AccessibleNavigation.Next or AccessibleNavigation.Down => item.Index + 1,
                AccessibleNavigation.Previous or AccessibleNavigation.Up => item.Index - 1,
                AccessibleNavigation.FirstChild or AccessibleNavigation.LastChild => -1,
                _ => -1,
            };
            return index >= 0 && index < owner._items.Count ? parent.GetChild(index) : null;
        }
    }
}
