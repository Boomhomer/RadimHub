using System.Drawing.Drawing2D;
using RadimHub.Controls;
using RadimHub.Modules.Kalendar.Data;

namespace RadimHub.Modules.Kalendar.UI;

/// <summary>Vykreslený vodorovný pruh vícedenní události v měsíčním přehledu (sdílený pro kreslení i hit-test).</summary>
internal sealed record MonthBarVisual(BarSegment Segment, Rectangle Bounds);

/// <summary>Vykreslená jednodenní položka v buňce dne měsíčního přehledu.</summary>
internal sealed record MonthSingleVisual(CalendarNote Note, DateOnly Day, Rectangle Bounds);

/// <summary>Tlačítko přetečení „+N další“ pro konkrétní den v měsíčním přehledu.</summary>
internal sealed record MonthOverflowVisual(DateOnly Day, IReadOnlyList<CalendarNote> Hidden, Rectangle Bounds)
{
    public string Label => MoreLink.Label(Hidden.Count);
}

/// <summary>Jedna klávesová zastávka v měsíčním přehledu (unikátní událost nebo tlačítko přetečení).</summary>
internal abstract record MonthFocusStop(Rectangle Bounds, string AccessibleName, string ToolTipText);
internal sealed record MonthEventStop(CalendarNote Note, DateOnly AnchorDay, Rectangle Bounds, string AccessibleName, string ToolTipText)
    : MonthFocusStop(Bounds, AccessibleName, ToolTipText);
internal sealed record MonthOverflowStop(MonthOverflowVisual Overflow, Rectangle Bounds, string AccessibleName, string ToolTipText)
    : MonthFocusStop(Bounds, AccessibleName, ToolTipText);

/// <summary>
/// CAL-VIS-01: plnohodnotný měsíční přehled (6 týdnů × 7 dní, pondělí–neděle).
/// Vykresluje vícedenní události jako souvislé vodorovné pruhy se zaoblením jen na skutečných koncích,
/// pevnou dráhou v rámci týdne, nebarevnou indikací pokračování a přístupným přetečením „+N další“.
/// Sdílená geometrie mezi vykreslením, hit-testem a přístupností; 1 klávesová zastávka na událost.
/// </summary>
internal sealed class MonthCalendarView : Control
{
    private static readonly string[] FullWeekDays = ["Pondělí", "Úterý", "Středa", "Čtvrtek", "Pátek", "Sobota", "Neděle"];
    private static readonly string[] ShortWeekDays = ["Po", "Út", "St", "Čt", "Pá", "So", "Ne"];

    private readonly ToolTip _tips;
    private CalendarNote[] _notes = [];
    private Font _font = DefaultFont, _bold = DefaultFont, _small = DefaultFont;
    private ControlTokens _tokens = ControlTokens.Dark;
    private bool _dark = true;
    private bool _dirty = true;
    private Size _laidOutSize;

    private readonly Rectangle[] _cells = new Rectangle[42];
    private readonly List<MonthWeekLayout> _weeks = [];
    private readonly List<MonthBarVisual> _bars = [];
    private readonly List<MonthSingleVisual> _singles = [];
    private readonly List<MonthOverflowVisual> _overflows = [];
    private readonly List<MonthFocusStop> _focusStops = [];

    private Guid? _hoverEventId;
    private DateOnly? _hoverOverflowDay;
    private DateOnly? _hoverDay;
    private int _focusIndex = -1;
    private string? _lastHoverTip;
    private bool _keyboardTipShown;

    public MonthCalendarView(ToolTip tips)
    {
        _tips = tips;
        SetStyle(ControlStyles.Selectable | ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint |
            ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true);
        TabStop = true;
        Name = "MonthCalendarView";
        AccessibleRole = AccessibleRole.Table;
        AccessibleName = "Měsíční přehled";
        AccessibleDescription = "Šipky procházejí události a přetečení, Enter otevře editaci nebo seznam skrytých událostí, Page Up a Page Down mění měsíc.";
    }

    public DateOnly Month { get; private set; }
    public DateOnly Today { get; private set; }
    public DateOnly SelectedDay { get; private set; }
    [System.ComponentModel.DesignerSerializationVisibility(System.ComponentModel.DesignerSerializationVisibility.Hidden)]
    public Guid? SelectedEventId { get; set; }
    [System.ComponentModel.DesignerSerializationVisibility(System.ComponentModel.DesignerSerializationVisibility.Hidden)]
    internal TimeZoneInfo Zone { get; set; } = TimeZoneInfo.Local;

    public DateOnly GridStart => Month.AddDays(-(((int)Month.DayOfWeek + 6) % 7));
    public DateOnly GridEnd => GridStart.AddDays(41);

    public IReadOnlyList<MonthWeekLayout> Weeks => _weeks;
    public IReadOnlyList<MonthBarVisual> Bars => _bars;
    public IReadOnlyList<MonthSingleVisual> Singles => _singles;
    public IReadOnlyList<MonthOverflowVisual> Overflows => _overflows;
    public IReadOnlyList<MonthFocusStop> FocusStops => _focusStops;
    public MonthFocusStop? FocusedStop => _focusIndex >= 0 && _focusIndex < _focusStops.Count ? _focusStops[_focusIndex] : null;
    public Rectangle CellBounds(int index) => _cells[index];

    public event EventHandler<DateOnly>? DaySelected;
    public event EventHandler<DateOnly>? DayOpened;
    public event EventHandler<(CalendarNote Note, DateOnly Day)>? EventActivated;
    public event EventHandler<MonthOverflowVisual>? OverflowRequested;
    public event EventHandler<int>? MonthShiftRequested;

    public void SetFonts(Font font, Font bold, Font small)
    {
        _font = font; _bold = bold; _small = small; Font = font;
        _dirty = true;
        Invalidate();
    }

    public void ApplyTheme(ControlTokens tokens, bool dark)
    {
        _tokens = tokens; _dark = dark;
        BackColor = tokens.Canvas;
        ForeColor = tokens.Text;
        Invalidate();
    }

    public void Bind(DateOnly monthAnyDay, DateOnly selectedDay, DateOnly today, IEnumerable<CalendarNote> notes, TimeZoneInfo zone)
    {
        Month = new DateOnly(monthAnyDay.Year, monthAnyDay.Month, 1);
        SelectedDay = selectedDay;
        Today = today;
        Zone = zone;
        _notes = notes.ToArray();
        _dirty = true;
        LayoutGrid();
        Invalidate();
    }

    public void SetSelectedDay(DateOnly day)
    {
        if (SelectedDay == day) return;
        SelectedDay = day;
        Invalidate();
    }

    public void FocusEvent(Guid id)
    {
        LayoutGrid();
        int idx = _focusStops.FindIndex(s => s is MonthEventStop ev && ev.Note.Id == id);
        if (idx >= 0)
        {
            _focusIndex = idx;
            SelectedEventId = id;
            Focus();
            ShowKeyboardTooltip();
            Invalidate();
        }
    }

    protected override void OnSizeChanged(EventArgs e)
    {
        base.OnSizeChanged(e);
        if (ClientSize != _laidOutSize) { _dirty = true; LayoutGrid(); }
    }

    protected override void OnDpiChangedAfterParent(EventArgs e)
    {
        base.OnDpiChangedAfterParent(e);
        _dirty = true;
        LayoutGrid();
    }

    private int HeaderHeight => LogicalToDeviceUnits(28);
    private int DayHeaderHeight => LogicalToDeviceUnits(22);
    private int SlotHeight => LogicalToDeviceUnits(20);
    private int SlotGap => LogicalToDeviceUnits(2);
    private int PadX => LogicalToDeviceUnits(4);

    public void LayoutGrid()
    {
        if (!_dirty && ClientSize == _laidOutSize) return;
        _dirty = false;
        _laidOutSize = ClientSize;

        Guid? prevFocusedEvent = FocusedStop is MonthEventStop prevEv ? prevEv.Note.Id : null;
        DateOnly? prevFocusedOverflow = FocusedStop is MonthOverflowStop prevOv ? prevOv.Overflow.Day : null;

        _weeks.Clear();
        _bars.Clear();
        _singles.Clear();
        _overflows.Clear();
        _focusStops.Clear();

        int width = Math.Max(1, ClientSize.Width);
        int height = Math.Max(1, ClientSize.Height);
        int gridTop = HeaderHeight;
        int gridHeight = Math.Max(6, height - gridTop);

        int ColLeft(int col) => width * col / 7;
        int RowTop(int row) => gridTop + gridHeight * row / 6;

        for (int row = 0; row < 6; row++)
        {
            int top = RowTop(row), bottom = RowTop(row + 1);
            for (int col = 0; col < 7; col++)
            {
                int left = ColLeft(col), right = ColLeft(col + 1);
                _cells[row * 7 + col] = Rectangle.FromLTRB(left, top, right, bottom);
            }
        }

        int rowHeight = gridHeight / 6;
        int slotPitch = SlotHeight + SlotGap;
        int slotsPerDay = Math.Max(1, (rowHeight - DayHeaderHeight - LogicalToDeviceUnits(4)) / Math.Max(1, slotPitch));

        DateOnly gridStart = GridStart;
        var seenEventIds = new HashSet<Guid>();
        var eventStops = new List<MonthEventStop>();
        var overflowStops = new List<MonthOverflowStop>();

        for (int row = 0; row < 6; row++)
        {
            DateOnly monday = gridStart.AddDays(row * 7);
            MonthWeekLayout week = EventSpanLayout.LayoutMonthWeek(_notes, monday, slotsPerDay);
            _weeks.Add(week);
            int cellTop = RowTop(row);
            int contentTop = cellTop + DayHeaderHeight;

            foreach (BarSegment seg in week.VisibleBars)
            {
                int left = ColLeft(seg.StartColumn) + (seg.ContinuesBefore ? 0 : PadX);
                int right = ColLeft(seg.EndColumn + 1) - (seg.ContinuesAfter ? 0 : PadX);
                int y = contentTop + seg.Lane * slotPitch;
                var rect = new Rectangle(left, y, Math.Max(LogicalToDeviceUnits(12), right - left), SlotHeight);
                _bars.Add(new MonthBarVisual(seg, rect));
                if (seenEventIds.Add(seg.Note.Id))
                {
                    eventStops.Add(new MonthEventStop(
                        seg.Note,
                        seg.StartDay,
                        rect,
                        AccessibleTextForEvent(seg.Note, seg.StartDay),
                        EventSpanLayout.BuildTooltip(seg.Note, seg.StartDay, Zone)));
                }
            }

            foreach (MonthDayLayout dayLayout in week.Days)
            {
                int left = ColLeft(dayLayout.Column) + PadX;
                int right = ColLeft(dayLayout.Column + 1) - PadX;
                int itemWidth = Math.Max(LogicalToDeviceUnits(12), right - left);
                int rowIdx = dayLayout.FirstSingleRow;

                foreach (CalendarNote note in dayLayout.VisibleSingleItems)
                {
                    int y = contentTop + rowIdx * slotPitch;
                    var rect = new Rectangle(left, y, itemWidth, SlotHeight);
                    _singles.Add(new MonthSingleVisual(note, dayLayout.Day, rect));
                    if (seenEventIds.Add(note.Id))
                    {
                        eventStops.Add(new MonthEventStop(
                            note,
                            dayLayout.Day,
                            rect,
                            AccessibleTextForEvent(note, dayLayout.Day),
                            EventSpanLayout.BuildTooltip(note, dayLayout.Day, Zone)));
                    }
                    rowIdx++;
                }

                if (dayLayout.HiddenCount > 0)
                {
                    int overflowRow = Math.Min(slotsPerDay - 1, Math.Max(rowIdx, dayLayout.FirstSingleRow));
                    int y = contentTop + overflowRow * slotPitch;
                    var rect = new Rectangle(left, y, itemWidth, SlotHeight);
                    var ov = new MonthOverflowVisual(dayLayout.Day, dayLayout.HiddenItems, rect);
                    _overflows.Add(ov);
                    string acc = $"{ov.Label} dne {DateText.LongDate(dayLayout.Day)}, Enter zobrazí skryté události";
                    string tip = $"Další události dne {DateText.Short(dayLayout.Day)}:" + Environment.NewLine +
                        string.Join(Environment.NewLine, dayLayout.HiddenItems.Take(10).Select(n => FormatCompactLine(n, dayLayout.Day))) +
                        (dayLayout.HiddenItems.Count > 10 ? Environment.NewLine + "…" : "");
                    overflowStops.Add(new MonthOverflowStop(ov, rect, acc, tip));
                }
            }
        }

        // Jedna klávesová zastávka na unikátní událost (v pořadí začátku) + zastávky přetečení.
        eventStops.Sort((a, b) => EventSpanLayout.CompareForLanes(a.Note, b.Note));
        _focusStops.AddRange(eventStops);
        _focusStops.AddRange(overflowStops);

        _focusIndex = -1;
        if (prevFocusedEvent is Guid eid)
            _focusIndex = _focusStops.FindIndex(s => s is MonthEventStop ev && ev.Note.Id == eid);
        else if (prevFocusedOverflow is DateOnly od)
            _focusIndex = _focusStops.FindIndex(s => s is MonthOverflowStop ov && ov.Overflow.Day == od);

        AccessibleName = $"Měsíční přehled: {MonthTitle(Month)}, vybraný den {DateText.LongDate(SelectedDay)}";
        AccessibilityNotifyClients(AccessibleEvents.Reorder, -1);
    }

    public static string MonthTitle(DateOnly month)
    {
        string name = DateText.Czech.DateTimeFormat.MonthNames[month.Month - 1];
        return char.ToUpper(name[0], DateText.Czech) + name[1..] + " " + month.Year;
    }

    private static string AccessibleTextForEvent(CalendarNote note, DateOnly day)
    {
        string kind = NoteRules.Label(note.Kind);
        string span = note.AllDay
            ? (note.DayCount > 1 ? $"celodenní {DateText.NoteRange(note.From, note.To)}" : $"celodenní {DateText.Short(note.From)}")
            : note.Time is { } slot
                ? $"{DateText.Short(note.From)} {TimeText.Format(slot.StartMinute)}–{TimeText.FormatEnd(slot.EndMinute)}"
                : DateText.Short(day);
        return $"{note.Text}, {kind}, {span}";
    }

    private static string FormatCompactLine(CalendarNote note, DateOnly day)
    {
        if (EventSpanLayout.IsMultiDayBar(note) && note.Covers(day))
            return EventSpanLayout.FormatAllDayTitle(note, day);
        if (note.Time is { } slot)
        {
            TimeSlot slice = note.Covers(day) ? note.Slice(day) : slot;
            string prefix = note.From < day ? "↳ " : "";
            string suffix = note.To > day ? " →" : "";
            return $"{prefix}{TimeText.FormatSlot(slice)}{suffix} {note.Text}";
        }
        return note.AllDay ? $"Celý den · {note.Text}" : note.Text;
    }

    // ---- sdílený hit-test -------------------------------------------------------------------

    public MonthOverflowVisual? HitOverflow(Point p)
    {
        LayoutGrid();
        for (int i = _overflows.Count - 1; i >= 0; i--)
            if (_overflows[i].Bounds.Contains(p)) return _overflows[i];
        return null;
    }

    public MonthBarVisual? HitBar(Point p)
    {
        LayoutGrid();
        for (int i = _bars.Count - 1; i >= 0; i--)
            if (_bars[i].Bounds.Contains(p)) return _bars[i];
        return null;
    }

    public MonthSingleVisual? HitSingle(Point p)
    {
        LayoutGrid();
        for (int i = _singles.Count - 1; i >= 0; i--)
            if (_singles[i].Bounds.Contains(p)) return _singles[i];
        return null;
    }

    public DateOnly? HitDay(Point p)
    {
        LayoutGrid();
        for (int i = 0; i < 42; i++)
            if (_cells[i].Contains(p)) return GridStart.AddDays(i);
        return null;
    }

    // ---- myš a klávesnice -------------------------------------------------------------------

    protected override void OnMouseMove(MouseEventArgs e)
    {
        base.OnMouseMove(e);
        if (_keyboardTipShown) { _tips.Hide(this); _keyboardTipShown = false; }

        MonthOverflowVisual? ov = HitOverflow(e.Location);
        MonthBarVisual? bar = ov == null ? HitBar(e.Location) : null;
        MonthSingleVisual? single = ov == null && bar == null ? HitSingle(e.Location) : null;
        DateOnly? day = HitDay(e.Location);

        Guid? hoverEvent = bar?.Segment.Note.Id ?? single?.Note.Id;
        DateOnly? hoverOv = ov?.Day;
        bool changed = hoverEvent != _hoverEventId || hoverOv != _hoverOverflowDay || day != _hoverDay;
        _hoverEventId = hoverEvent;
        _hoverOverflowDay = hoverOv;
        _hoverDay = day;
        Cursor = hoverEvent != null || hoverOv != null ? Cursors.Hand : Cursors.Default;

        string? tip = null;
        if (ov != null)
        {
            tip = $"Další události dne {DateText.Short(ov.Day)}:" + Environment.NewLine +
                string.Join(Environment.NewLine, ov.Hidden.Take(10).Select(n => FormatCompactLine(n, ov.Day))) +
                (ov.Hidden.Count > 10 ? Environment.NewLine + "…" : "");
        }
        else if (bar != null)
        {
            DateOnly tipDay = day is { } d && bar.Segment.Note.Covers(d) ? d : bar.Segment.StartDay;
            tip = EventSpanLayout.BuildTooltip(bar.Segment.Note, tipDay, Zone);
        }
        else if (single != null)
        {
            tip = EventSpanLayout.BuildTooltip(single.Note, single.Day, Zone);
        }

        if (tip != _lastHoverTip)
        {
            _lastHoverTip = tip;
            _tips.SetToolTip(this, tip);
        }
        if (changed) Invalidate();
    }

    protected override void OnMouseLeave(EventArgs e)
    {
        base.OnMouseLeave(e);
        if (_hoverEventId != null || _hoverOverflowDay != null || _hoverDay != null)
        {
            _hoverEventId = null;
            _hoverOverflowDay = null;
            _hoverDay = null;
            _lastHoverTip = null;
            _tips.SetToolTip(this, null);
            Invalidate();
        }
    }

    protected override void OnMouseDown(MouseEventArgs e)
    {
        base.OnMouseDown(e);
        if (e.Button != MouseButtons.Left) return;
        Focus();
        if (HitOverflow(e.Location) is { } ov)
        {
            _focusIndex = _focusStops.FindIndex(s => s is MonthOverflowStop o && o.Overflow.Day == ov.Day);
            SelectedDay = ov.Day;
            Invalidate();
            OverflowRequested?.Invoke(this, ov);
            return;
        }
        if (HitBar(e.Location) is { } bar)
        {
            DateOnly clickedDay = HitDay(e.Location) is { } d && bar.Segment.Note.Covers(d) ? d : bar.Segment.StartDay;
            SelectedEventId = bar.Segment.Note.Id;
            SelectedDay = clickedDay;
            _focusIndex = _focusStops.FindIndex(s => s is MonthEventStop ev && ev.Note.Id == bar.Segment.Note.Id);
            Invalidate();
            EventActivated?.Invoke(this, (bar.Segment.Note, clickedDay));
            return;
        }
        if (HitSingle(e.Location) is { } single)
        {
            SelectedEventId = single.Note.Id;
            SelectedDay = single.Day;
            _focusIndex = _focusStops.FindIndex(s => s is MonthEventStop ev && ev.Note.Id == single.Note.Id);
            Invalidate();
            EventActivated?.Invoke(this, (single.Note, single.Day));
            return;
        }
        if (HitDay(e.Location) is { } day)
        {
            SelectedEventId = null;
            _focusIndex = -1;
            SelectedDay = day;
            Invalidate();
            DaySelected?.Invoke(this, day);
        }
    }

    protected override void OnMouseDoubleClick(MouseEventArgs e)
    {
        base.OnMouseDoubleClick(e);
        if (e.Button != MouseButtons.Left) return;
        if (HitOverflow(e.Location) != null || HitBar(e.Location) != null || HitSingle(e.Location) != null) return;
        if (HitDay(e.Location) is { } day) DayOpened?.Invoke(this, day);
    }

    protected override bool IsInputKey(Keys keyData) =>
        keyData is Keys.Left or Keys.Right or Keys.Up or Keys.Down or Keys.Enter or Keys.Space or Keys.Home or Keys.End or Keys.Escape
            or Keys.PageUp or Keys.PageDown || base.IsInputKey(keyData);

    protected override void OnKeyDown(KeyEventArgs e)
    {
        base.OnKeyDown(e);
        if (e.Handled) return;
        if (e.KeyCode == Keys.PageUp) { MonthShiftRequested?.Invoke(this, -1); e.Handled = true; return; }
        if (e.KeyCode == Keys.PageDown) { MonthShiftRequested?.Invoke(this, 1); e.Handled = true; return; }

        if (e.KeyCode == Keys.Escape)
        {
            if (_keyboardTipShown) { _tips.Hide(this); _keyboardTipShown = false; }
            if (_focusIndex >= 0 || SelectedEventId != null)
            {
                _focusIndex = -1;
                SelectedEventId = null;
                Invalidate();
                e.Handled = true;
            }
            return;
        }

        if (e.KeyCode is Keys.Down or Keys.Right && _focusStops.Count > 0)
        {
            MoveFocusStop(1);
            e.Handled = true;
            return;
        }
        if (e.KeyCode is Keys.Up or Keys.Left && _focusStops.Count > 0)
        {
            MoveFocusStop(-1);
            e.Handled = true;
            return;
        }
        if (e.KeyCode == Keys.Home && _focusStops.Count > 0)
        {
            SetFocusStop(0);
            e.Handled = true;
            return;
        }
        if (e.KeyCode == Keys.End && _focusStops.Count > 0)
        {
            SetFocusStop(_focusStops.Count - 1);
            e.Handled = true;
            return;
        }
        if (e.KeyCode is Keys.Enter or Keys.Space)
        {
            if (FocusedStop is MonthEventStop ev)
            {
                SelectedEventId = ev.Note.Id;
                SelectedDay = ev.AnchorDay;
                EventActivated?.Invoke(this, (ev.Note, ev.AnchorDay));
                e.Handled = true;
            }
            else if (FocusedStop is MonthOverflowStop ov)
            {
                SelectedDay = ov.Overflow.Day;
                OverflowRequested?.Invoke(this, ov.Overflow);
                e.Handled = true;
            }
            else
            {
                DayOpened?.Invoke(this, SelectedDay);
                e.Handled = true;
            }
        }
    }

    public void MoveFocusStop(int delta)
    {
        if (_focusStops.Count == 0) return;
        int next = _focusIndex < 0
            ? (delta > 0 ? 0 : _focusStops.Count - 1)
            : (_focusIndex + delta + _focusStops.Count) % _focusStops.Count;
        SetFocusStop(next);
    }

    private void SetFocusStop(int index)
    {
        _focusIndex = Math.Clamp(index, 0, _focusStops.Count - 1);
        MonthFocusStop stop = _focusStops[_focusIndex];
        if (stop is MonthEventStop ev)
        {
            SelectedEventId = ev.Note.Id;
            SelectedDay = ev.AnchorDay;
        }
        else if (stop is MonthOverflowStop ov)
        {
            SelectedEventId = null;
            SelectedDay = ov.Overflow.Day;
        }
        if (Focused)
        {
            AccessibilityNotifyClients(AccessibleEvents.Focus, _focusIndex);
            AccessibilityNotifyClients(AccessibleEvents.Selection, _focusIndex);
            ShowKeyboardTooltip();
        }
        Invalidate();
    }

    private void ShowKeyboardTooltip()
    {
        if (!Focused || FocusedStop is not { } stop || !IsHandleCreated) return;
        Point at = new(stop.Bounds.Left + LogicalToDeviceUnits(8), Math.Min(ClientSize.Height - LogicalToDeviceUnits(8), stop.Bounds.Bottom + LogicalToDeviceUnits(4)));
        _tips.Show(stop.ToolTipText, this, at, 6000);
        _keyboardTipShown = true;
    }

    protected override void OnGotFocus(EventArgs e)
    {
        base.OnGotFocus(e);
        if (_focusIndex < 0 && _focusStops.Count > 0) _focusIndex = 0;
        if (FocusedStop is MonthEventStop ev) SelectedEventId = ev.Note.Id;
        ShowKeyboardTooltip();
        Invalidate();
    }

    protected override void OnLostFocus(EventArgs e)
    {
        base.OnLostFocus(e);
        if (_keyboardTipShown) { _tips.Hide(this); _keyboardTipShown = false; }
        Invalidate();
    }

    // ---- vykreslení -------------------------------------------------------------------------

    protected override void OnPaint(PaintEventArgs e)
    {
        LayoutGrid();
        Graphics g = e.Graphics;
        g.Clear(_tokens.Canvas);

        Color accent = KalendarPalette.Accent(_dark);
        int width = ClientSize.Width;
        bool narrowCols = width < LogicalToDeviceUnits(580);
        string[] headers = narrowCols ? ShortWeekDays : FullWeekDays;
        var centerFlags = TextFormatFlags.NoPrefix | TextFormatFlags.SingleLine | TextFormatFlags.VerticalCenter | TextFormatFlags.HorizontalCenter;

        // Hlavička dnů týdne (Po–Ne)
        using (var headerBg = new SolidBrush(_tokens.Panel))
            g.FillRectangle(headerBg, 0, 0, width, HeaderHeight);
        for (int col = 0; col < 7; col++)
        {
            Rectangle cell = _cells[col];
            var hdr = new Rectangle(cell.Left, 0, cell.Width, HeaderHeight);
            TextRenderer.DrawText(g, headers[col], _small, hdr, col >= 5 ? _tokens.Muted : _tokens.Text, centerFlags);
        }

        // Buňky 6 × 7
        DateOnly start = GridStart;
        Color gridLine = KalendarPalette.Blend(_tokens.Canvas, _tokens.Border, 70);
        using var borderPen = new Pen(gridLine, 1);
        using var weekendFill = new SolidBrush(KalendarPalette.Blend(_tokens.Canvas, _tokens.Panel, _dark ? 40 : 60));
        using var outMonthFill = new SolidBrush(KalendarPalette.Blend(_tokens.Canvas, _tokens.Panel, _dark ? 20 : 30));
        using var selectedDayFill = new SolidBrush(KalendarPalette.Blend(_tokens.Panel, accent, _dark ? 12 : 8));
        using var normalDayFill = new SolidBrush(_tokens.Panel);

        var dayNumFlags = TextFormatFlags.NoPrefix | TextFormatFlags.SingleLine | TextFormatFlags.VerticalCenter | TextFormatFlags.Left;
        for (int i = 0; i < 42; i++)
        {
            DateOnly day = start.AddDays(i);
            Rectangle cell = _cells[i];
            bool inMonth = day.Month == Month.Month;
            bool weekend = CzechCalendar.IsWeekend(day);
            bool selected = day == SelectedDay;
            Brush bg = selected ? selectedDayFill : !inMonth ? outMonthFill : weekend ? weekendFill : normalDayFill;
            g.FillRectangle(bg, cell);
            g.DrawRectangle(borderPen, cell.X, cell.Y, cell.Width - 1, cell.Height - 1);

            if (selected)
            {
                using var selPen = new Pen(accent, LogicalToDeviceUnits(1));
                g.DrawRectangle(selPen, cell.X + 1, cell.Y + 1, cell.Width - 3, cell.Height - 3);
            }

            string numText = day.Day == 1 ? $"{day.Day}. {day.Month}." : day.Day.ToString(DateText.Czech);
            var numRect = new Rectangle(cell.X + PadX, cell.Y + LogicalToDeviceUnits(2), cell.Width - 2 * PadX, DayHeaderHeight - LogicalToDeviceUnits(2));
            if (day == Today)
            {
                Size sz = TextRenderer.MeasureText(g, numText, _bold, Size.Empty, TextFormatFlags.NoPrefix | TextFormatFlags.NoPadding);
                int pillW = Math.Max(LogicalToDeviceUnits(22), sz.Width + LogicalToDeviceUnits(10));
                int pillH = DayHeaderHeight - LogicalToDeviceUnits(4);
                var pill = new Rectangle(cell.X + PadX, cell.Y + LogicalToDeviceUnits(2), pillW, pillH);
                GraphicsState st = g.Save();
                g.SmoothingMode = SmoothingMode.AntiAlias;
                using var todayBg = new SolidBrush(accent);
                using var path = KalendarPalette.SelectiveRounded(pill, pillH / 2, true, true, true, true);
                g.FillPath(todayBg, path);
                g.Restore(st);
                TextRenderer.DrawText(g, numText, _bold, pill, KalendarPalette.OnAccent(_dark), centerFlags | TextFormatFlags.NoPadding);
            }
            else
            {
                Color ink = inMonth ? _tokens.Text : _tokens.Muted;
                TextRenderer.DrawText(g, numText, _small, numRect, ink, dayNumFlags);
            }
        }

        // Vodorovné souvislé pruhy vícedenních událostí (CAL-VIS-01 + CAL-VIS-05)
        int radius = LogicalToDeviceUnits(4);
        int marker = LogicalToDeviceUnits(8);
        var textFlags = TextFormatFlags.NoPrefix | TextFormatFlags.SingleLine | TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis;
        foreach (MonthBarVisual bar in _bars)
        {
            BarSegment seg = bar.Segment;
            CalendarNote note = seg.Note;
            bool selected = SelectedEventId == note.Id;
            bool focused = Focused && FocusedStop is MonthEventStop fe && fe.Note.Id == note.Id;
            bool hover = _hoverEventId == note.Id;

            Rectangle r = new(bar.Bounds.X, bar.Bounds.Y, bar.Bounds.Width - 1, bar.Bounds.Height - 1);
            bool roundLeft = !seg.ContinuesBefore;
            bool roundRight = !seg.ContinuesAfter;

            GraphicsState st = g.Save();
            g.SmoothingMode = SmoothingMode.AntiAlias;
            using (var path = KalendarPalette.SelectiveRounded(r, radius, roundLeft, roundRight, roundRight, roundLeft))
            {
                using var fill = new SolidBrush(KalendarPalette.EventFill(note.Kind, _tokens, _dark, selected || focused, hover));
                g.FillPath(fill, path);
                using var pen = new Pen(
                    KalendarPalette.EventBorder(note.Kind, _tokens, _dark, selected || focused),
                    selected || focused ? LogicalToDeviceUnits(ControlTokens.FocusWidth) : 1);
                g.DrawPath(pen, path);
            }
            // Levý akcentní proužek pouze na skutečném začátku události
            if (roundLeft)
            {
                int strip = LogicalToDeviceUnits(3);
                using var stripBrush = new SolidBrush(KalendarPalette.Kind(note.Kind, _dark));
                g.FillRectangle(stripBrush, r.X + 1, r.Y + 2, strip, Math.Max(1, r.Height - 3));
            }
            g.Restore(st);

            int textLeft = r.X + LogicalToDeviceUnits(roundLeft ? 7 : 4);
            int textRight = r.Right - LogicalToDeviceUnits(4);
            if (!seg.ContinuesBefore && r.Width >= LogicalToDeviceUnits(44))
            {
                KalendarPalette.DrawMarker(g, new RectangleF(textLeft, r.Y + (r.Height - marker) / 2f, marker, marker), note.Kind, _dark);
                textLeft += marker + LogicalToDeviceUnits(4);
            }
            string label = (seg.ContinuesBefore ? "‹ " : "") + note.Text + (seg.ContinuesAfter ? " ›" : "");
            TextRenderer.DrawText(g, label, _small, Rectangle.FromLTRB(textLeft, r.Y, Math.Max(textLeft, textRight), r.Bottom + 1), _tokens.Text, textFlags);
        }

        // Jednodenní položky v buňkách dnů
        foreach (MonthSingleVisual item in _singles)
        {
            CalendarNote note = item.Note;
            bool selected = SelectedEventId == note.Id;
            bool focused = Focused && FocusedStop is MonthEventStop fe && fe.Note.Id == note.Id;
            bool hover = _hoverEventId == note.Id;
            Rectangle r = new(item.Bounds.X, item.Bounds.Y, item.Bounds.Width - 1, item.Bounds.Height - 1);

            bool overnight = EventSpanLayout.IsTimedOvernight(note);
            bool contBefore = overnight && note.From < item.Day;
            bool contAfter = overnight && note.To > item.Day;

            GraphicsState st = g.Save();
            g.SmoothingMode = SmoothingMode.AntiAlias;
            using (var path = KalendarPalette.SelectiveRounded(r, radius, !contBefore, !contAfter, !contAfter, !contBefore))
            {
                using var fill = new SolidBrush(KalendarPalette.EventFill(note.Kind, _tokens, _dark, selected || focused, hover));
                g.FillPath(fill, path);
                using var pen = new Pen(
                    KalendarPalette.EventBorder(note.Kind, _tokens, _dark, selected || focused),
                    selected || focused ? LogicalToDeviceUnits(ControlTokens.FocusWidth) : 1);
                g.DrawPath(pen, path);
            }
            g.Restore(st);

            int textLeft = r.X + LogicalToDeviceUnits(4);
            int textRight = r.Right - LogicalToDeviceUnits(3);
            if (r.Width >= LogicalToDeviceUnits(44))
            {
                KalendarPalette.DrawMarker(g, new RectangleF(textLeft, r.Y + (r.Height - marker) / 2f, marker, marker), note.Kind, _dark);
                textLeft += marker + LogicalToDeviceUnits(4);
            }
            string caption;
            if (note.Time is { } slot)
            {
                TimeSlot slice = note.Covers(item.Day) ? note.Slice(item.Day) : slot;
                string prefix = contBefore ? "↳ " : TimeText.Format(slice.StartMinute) + " ";
                string suffix = contAfter ? " →" : "";
                caption = prefix + note.Text + suffix;
            }
            else
            {
                caption = note.Text;
            }
            TextRenderer.DrawText(g, caption, _small, Rectangle.FromLTRB(textLeft, r.Y, Math.Max(textLeft, textRight), r.Bottom + 1), _tokens.Text, textFlags);
        }

        // Indikátory přetečení „+N další“
        foreach (MonthOverflowVisual ov in _overflows)
        {
            bool focused = Focused && FocusedStop is MonthOverflowStop fo && fo.Overflow.Day == ov.Day;
            bool hover = _hoverOverflowDay == ov.Day;
            Rectangle r = new(ov.Bounds.X, ov.Bounds.Y, ov.Bounds.Width - 1, ov.Bounds.Height - 1);
            if (focused || hover)
            {
                GraphicsState st = g.Save();
                g.SmoothingMode = SmoothingMode.AntiAlias;
                using var bg = new SolidBrush(focused ? KalendarPalette.Selected(_tokens, _dark) : KalendarPalette.Hover(_tokens));
                using var path = KalendarPalette.SelectiveRounded(r, radius, true, true, true, true);
                g.FillPath(bg, path);
                if (focused)
                {
                    using var pen = new Pen(accent, LogicalToDeviceUnits(ControlTokens.FocusWidth));
                    g.DrawPath(pen, path);
                }
                g.Restore(st);
            }
            TextRenderer.DrawText(g, ov.Label, _small, r, KalendarPalette.Ink(_dark),
                TextFormatFlags.NoPrefix | TextFormatFlags.SingleLine | TextFormatFlags.VerticalCenter | TextFormatFlags.Left | TextFormatFlags.EndEllipsis);
        }
    }

    // ---- přístupnost ------------------------------------------------------------------------

    protected override AccessibleObject CreateAccessibilityInstance() => new MonthAccessible(this);

    private sealed class MonthAccessible(MonthCalendarView owner) : ControlAccessibleObject(owner)
    {
        public override int GetChildCount() => owner._focusStops.Count;
        public override AccessibleObject? GetChild(int index) =>
            index >= 0 && index < owner._focusStops.Count ? new StopAccessible(owner, index, this) : null;
        public override AccessibleObject? GetFocused() =>
            owner.Focused && owner._focusIndex >= 0 ? GetChild(owner._focusIndex) : owner.Focused ? this : null;
        public override AccessibleObject? GetSelected() =>
            owner._focusIndex >= 0 ? GetChild(owner._focusIndex) : null;
    }

    private sealed class StopAccessible(MonthCalendarView owner, int index, AccessibleObject parent) : AccessibleObject
    {
        private MonthFocusStop Stop => owner._focusStops[index];
        public override string? Name { get => Stop.AccessibleName; set { } }
        public override AccessibleRole Role => Stop is MonthOverflowStop ? AccessibleRole.ButtonDropDown : AccessibleRole.ListItem;
        public override AccessibleObject? Parent => parent;
        public override string? DefaultAction => Stop is MonthOverflowStop ? "Zobrazit skryté události" : "Upravit událost";
        public override Rectangle Bounds => owner.RectangleToScreen(Stop.Bounds);
        public override AccessibleStates State
        {
            get
            {
                AccessibleStates state = AccessibleStates.Focusable | AccessibleStates.Selectable;
                if (owner._focusIndex == index) state |= AccessibleStates.Selected | (owner.Focused ? AccessibleStates.Focused : 0);
                return state;
            }
        }
        public override void DoDefaultAction()
        {
            owner.SetFocusStop(index);
            owner.Focus();
            if (Stop is MonthEventStop ev) owner.EventActivated?.Invoke(owner, (ev.Note, ev.AnchorDay));
            else if (Stop is MonthOverflowStop ov) owner.OverflowRequested?.Invoke(owner, ov.Overflow);
        }
    }
}
