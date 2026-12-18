using System.Drawing.Drawing2D;
using System.Drawing.Text;
using RadimHub.Controls;
using RadimHub.Modules.Kalendar.Data;

namespace RadimHub.Modules.Kalendar.UI;

/// <summary>Vykreslený svislý pruh vícedenní události v týdenním panelu (sdílený pro kreslení i hit-test).</summary>
internal sealed record WeekBarVisual(BarSegment Segment, Rectangle Bounds);

/// <summary>Indikátor přetečení svislých drah v týdenním panelu.</summary>
internal sealed record WeekBarOverflowVisual(IReadOnlyList<BarSegment> Hidden, Rectangle Bounds)
{
    public string Label => "+" + Hidden.Count;
}

/// <summary>
/// CAL-VIS-02: svislý pruh vícedenních událostí v levém týdenním seznamu dnů.
/// Jednotlivé pruhy přesně navazují na skutečné svislé hranice řádků dnů (i při proměnné výšce řádků),
/// nepřekrývají běžné události ani ovládání a při překročení limitu drah nabízejí přístupné přetečení „+N“.
/// </summary>
internal sealed class WeekBarStrip : Control
{
    private readonly ToolTip _tips;
    private ControlTokens _tokens = ControlTokens.Dark;
    private bool _dark = true;
    private Font _small = DefaultFont;

    private CalendarNote[] _weekNotes = [];
    private DateOnly _monday;
    private int _maxLanes = 2;
    private WeekBarLayout? _layout;
    private readonly int[] _rowTops = new int[7];
    private readonly int[] _rowBottoms = new int[7];
    private readonly List<WeekBarVisual> _bars = [];
    private WeekBarOverflowVisual? _overflow;

    private Guid? _hoverEventId;
    private bool _hoverOverflow;
    private int _focusIndex = -1; // 0.._bars.Count-1 = bar, _bars.Count = overflow
    private string? _lastHoverTip;
    private bool _keyboardTipShown;

    public WeekBarStrip(ToolTip tips)
    {
        _tips = tips;
        SetStyle(ControlStyles.Selectable | ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint |
            ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true);
        TabStop = false;
        Name = "WeekBarStrip";
        AccessibleRole = AccessibleRole.List;
        AccessibleName = "Vícedenní události týdne";
        AccessibleDescription = "Šipky procházejí vícedenní události týdne, Enter otevře editaci nebo seznam skrytých pruhů.";
    }

    [System.ComponentModel.DesignerSerializationVisibility(System.ComponentModel.DesignerSerializationVisibility.Hidden)]
    internal TimeZoneInfo Zone { get; set; } = TimeZoneInfo.Local;

    [System.ComponentModel.DesignerSerializationVisibility(System.ComponentModel.DesignerSerializationVisibility.Hidden)]
    public Guid? SelectedEventId { get; set; }

    public WeekBarLayout? BarLayout => _layout;
    public IReadOnlyList<WeekBarVisual> Bars => _bars;
    public WeekBarOverflowVisual? Overflow => _overflow;
    public int MaxLanes => _maxLanes;
    public bool HasBars => _layout is { TotalLanes: > 0 };

    public event EventHandler<(CalendarNote Note, DateOnly Day)>? EventActivated;
    public event EventHandler<WeekBarOverflowVisual>? OverflowRequested;
    public event EventHandler<DateOnly>? DaySelected;

    public void SetFont(Font small) { _small = small; Invalidate(); }

    public void ApplyTheme(ControlTokens tokens, bool dark)
    {
        _tokens = tokens; _dark = dark;
        BackColor = tokens.Canvas;
        Invalidate();
    }

    private int LaneWidth => LogicalToDeviceUnits(22);
    private int LaneGap => LogicalToDeviceUnits(3);
    private int PadX => LogicalToDeviceUnits(4);
    private int PadY => LogicalToDeviceUnits(3);

    public int PreferredWidth
    {
        get
        {
            if (_layout is not { TotalLanes: > 0 } layout) return 0;
            int columns = layout.VisibleLaneCount + (layout.HasOverflow ? 1 : 0);
            if (columns <= 0) return 0;
            return PadX * 2 + columns * LaneWidth + Math.Max(0, columns - 1) * LaneGap + LogicalToDeviceUnits(2);
        }
    }

    public void Bind(DateOnly monday, IEnumerable<CalendarNote> weekNotes, int logicalPanelWidth, TimeZoneInfo zone)
    {
        _monday = monday;
        _weekNotes = weekNotes.ToArray();
        Zone = zone;
        UpdateLaneLimit(logicalPanelWidth);
    }

    public bool UpdateLaneLimit(int logicalPanelWidth)
    {
        int nextLimit = EventSpanLayout.WeekVerticalLaneLimit(logicalPanelWidth);
        int prevWidth = PreferredWidth;
        _maxLanes = nextLimit;
        _layout = _monday == default ? null : EventSpanLayout.LayoutWeekBars(_weekNotes, _monday, _maxLanes);
        bool hasBars = HasBars;
        Visible = hasBars;
        TabStop = hasBars;
        RebuildVisuals();
        Invalidate();
        return PreferredWidth != prevWidth;
    }

    /// <summary>Aktualizuje svislé souřadnice řádků dnů (v lokálních souřadnicích tohoto pruhu, 0..Height).</summary>
    public void UpdateRowBounds(IReadOnlyList<DayRow> rows, int originY)
    {
        for (int i = 0; i < 7 && i < rows.Count; i++)
        {
            _rowTops[i] = rows[i].Top - originY;
            _rowBottoms[i] = rows[i].Bottom - originY;
        }
        RebuildVisuals();
        Invalidate();
    }

    private void RebuildVisuals()
    {
        Guid? prevFocused = _focusIndex >= 0 && _focusIndex < _bars.Count ? _bars[_focusIndex].Segment.Note.Id : null;
        bool prevOverflow = _overflow != null && _focusIndex == _bars.Count;

        _bars.Clear();
        _overflow = null;
        if (_layout is not { TotalLanes: > 0 } layout)
        {
            _focusIndex = -1;
            return;
        }

        foreach (BarSegment seg in layout.VisibleBars)
        {
            int x = PadX + seg.Lane * (LaneWidth + LaneGap);
            int top = _rowTops[seg.StartColumn] + (seg.ContinuesBefore ? 0 : PadY);
            int bottom = _rowBottoms[seg.EndColumn] - (seg.ContinuesAfter ? 0 : PadY);
            if (bottom <= top) bottom = top + LogicalToDeviceUnits(16);
            _bars.Add(new WeekBarVisual(seg, new Rectangle(x, top, LaneWidth, bottom - top)));
        }

        if (layout.HasOverflow)
        {
            int col = layout.VisibleLaneCount;
            int x = PadX + col * (LaneWidth + LaneGap);
            int minCol = layout.HiddenBars.Min(b => b.StartColumn);
            int maxCol = layout.HiddenBars.Max(b => b.EndColumn);
            int top = _rowTops[minCol] + PadY;
            int bottom = Math.Max(top + LogicalToDeviceUnits(28), _rowBottoms[maxCol] - PadY);
            _overflow = new WeekBarOverflowVisual(layout.HiddenBars, new Rectangle(x, top, LaneWidth, bottom - top));
        }

        if (prevFocused is Guid id)
            _focusIndex = _bars.FindIndex(b => b.Segment.Note.Id == id);
        else if (prevOverflow && _overflow != null)
            _focusIndex = _bars.Count;
        else if (_focusIndex >= StopCount)
            _focusIndex = StopCount - 1;

        AccessibilityNotifyClients(AccessibleEvents.Reorder, -1);
    }

    private int StopCount => _bars.Count + (_overflow != null ? 1 : 0);

    // ---- sdílený hit-test -------------------------------------------------------------------

    public WeekBarVisual? HitBar(Point p)
    {
        for (int i = _bars.Count - 1; i >= 0; i--)
            if (_bars[i].Bounds.Contains(p)) return _bars[i];
        return null;
    }

    public WeekBarOverflowVisual? HitOverflow(Point p) =>
        _overflow is { } ov && ov.Bounds.Contains(p) ? ov : null;

    public DateOnly DayAtY(int y)
    {
        for (int i = 0; i < 7; i++)
            if (y >= _rowTops[i] && y < _rowBottoms[i]) return _monday.AddDays(i);
        return y < _rowTops[0] ? _monday : _monday.AddDays(6);
    }

    // ---- myš a klávesnice -------------------------------------------------------------------

    protected override void OnMouseMove(MouseEventArgs e)
    {
        base.OnMouseMove(e);
        if (_keyboardTipShown) { _tips.Hide(this); _keyboardTipShown = false; }
        WeekBarOverflowVisual? ov = HitOverflow(e.Location);
        WeekBarVisual? bar = ov == null ? HitBar(e.Location) : null;
        Guid? hoverId = bar?.Segment.Note.Id;
        bool hoverOv = ov != null;
        Cursor = hoverId != null || hoverOv ? Cursors.Hand : Cursors.Default;

        string? tip = null;
        if (ov != null)
        {
            tip = "Další vícedenní události týdne:" + Environment.NewLine +
                string.Join(Environment.NewLine, ov.Hidden.Select(s => $"{s.Note.Text} ({DateText.NoteRange(s.Note.From, s.Note.To)})"));
        }
        else if (bar != null)
        {
            DateOnly day = DayAtY(e.Y);
            if (!bar.Segment.Note.Covers(day)) day = bar.Segment.StartDay;
            tip = EventSpanLayout.BuildTooltip(bar.Segment.Note, day, Zone);
        }

        if (tip != _lastHoverTip)
        {
            _lastHoverTip = tip;
            _tips.SetToolTip(this, tip);
        }
        if (hoverId != _hoverEventId || hoverOv != _hoverOverflow)
        {
            _hoverEventId = hoverId;
            _hoverOverflow = hoverOv;
            Invalidate();
        }
    }

    protected override void OnMouseLeave(EventArgs e)
    {
        base.OnMouseLeave(e);
        if (_hoverEventId != null || _hoverOverflow)
        {
            _hoverEventId = null;
            _hoverOverflow = false;
            _lastHoverTip = null;
            _tips.SetToolTip(this, null);
            Invalidate();
        }
    }

    protected override void OnMouseDown(MouseEventArgs e)
    {
        base.OnMouseDown(e);
        if (e.Button != MouseButtons.Left) return;
        if (HitOverflow(e.Location) is { } ov)
        {
            _focusIndex = _bars.Count;
            Focus();
            Invalidate();
            OverflowRequested?.Invoke(this, ov);
            return;
        }
        if (HitBar(e.Location) is { } bar)
        {
            DateOnly clickedDay = DayAtY(e.Y);
            if (!bar.Segment.Note.Covers(clickedDay)) clickedDay = bar.Segment.StartDay;
            _focusIndex = _bars.IndexOf(bar);
            SelectedEventId = bar.Segment.Note.Id;
            Focus();
            Invalidate();
            EventActivated?.Invoke(this, (bar.Segment.Note, clickedDay));
            return;
        }
        DaySelected?.Invoke(this, DayAtY(e.Y));
    }

    protected override bool IsInputKey(Keys keyData) =>
        keyData is Keys.Up or Keys.Down or Keys.Left or Keys.Right or Keys.Enter or Keys.Space or Keys.Escape || base.IsInputKey(keyData);

    protected override void OnKeyDown(KeyEventArgs e)
    {
        base.OnKeyDown(e);
        if (e.Handled) return;
        if (e.KeyCode == Keys.Escape)
        {
            if (_keyboardTipShown) { _tips.Hide(this); _keyboardTipShown = false; }
            _focusIndex = -1;
            SelectedEventId = null;
            Invalidate();
            e.Handled = true;
            return;
        }
        if (StopCount == 0) return;
        if (e.KeyCode is Keys.Down or Keys.Right)
        {
            _focusIndex = (_focusIndex + 1) % StopCount;
            UpdateFocusState();
            e.Handled = true;
        }
        else if (e.KeyCode is Keys.Up or Keys.Left)
        {
            _focusIndex = _focusIndex <= 0 ? StopCount - 1 : _focusIndex - 1;
            UpdateFocusState();
            e.Handled = true;
        }
        else if (e.KeyCode is Keys.Enter or Keys.Space)
        {
            if (_focusIndex >= 0 && _focusIndex < _bars.Count)
            {
                BarSegment seg = _bars[_focusIndex].Segment;
                SelectedEventId = seg.Note.Id;
                EventActivated?.Invoke(this, (seg.Note, seg.StartDay));
                e.Handled = true;
            }
            else if (_overflow != null && _focusIndex == _bars.Count)
            {
                OverflowRequested?.Invoke(this, _overflow);
                e.Handled = true;
            }
        }
    }

    private void UpdateFocusState()
    {
        SelectedEventId = _focusIndex >= 0 && _focusIndex < _bars.Count ? _bars[_focusIndex].Segment.Note.Id : null;
        if (Focused && _focusIndex >= 0)
        {
            AccessibilityNotifyClients(AccessibleEvents.Focus, _focusIndex);
            ShowKeyboardTooltip();
        }
        Invalidate();
    }

    private void ShowKeyboardTooltip()
    {
        if (!Focused || !IsHandleCreated || _focusIndex < 0 || _focusIndex >= StopCount) return;
        Rectangle bounds;
        string tip;
        if (_focusIndex < _bars.Count)
        {
            WeekBarVisual bar = _bars[_focusIndex];
            bounds = bar.Bounds;
            tip = EventSpanLayout.BuildTooltip(bar.Segment.Note, bar.Segment.StartDay, Zone);
        }
        else if (_overflow != null)
        {
            bounds = _overflow.Bounds;
            tip = "Další vícedenní události týdne:" + Environment.NewLine +
                string.Join(Environment.NewLine, _overflow.Hidden.Select(s => $"{s.Note.Text} ({DateText.NoteRange(s.Note.From, s.Note.To)})"));
        }
        else return;

        _tips.Show(tip, this, new Point(bounds.Right + LogicalToDeviceUnits(4), Math.Max(0, bounds.Top)), 6000);
        _keyboardTipShown = true;
    }

    protected override void OnGotFocus(EventArgs e)
    {
        base.OnGotFocus(e);
        if (_focusIndex < 0 && StopCount > 0) _focusIndex = 0;
        UpdateFocusState();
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
        Graphics g = e.Graphics;
        g.Clear(_tokens.Canvas);

        // Jemné horizontální oddělovače v úrovni hranic řádků dnů + pravá dělicí linka
        using (var sep = new Pen(KalendarPalette.Blend(_tokens.Canvas, _tokens.Border, 50)))
        {
            for (int i = 0; i < 7; i++)
                g.DrawLine(sep, 0, _rowBottoms[i] - 1, Width - 1, _rowBottoms[i] - 1);
        }
        using (var rightBorder = new Pen(_tokens.Border))
            g.DrawLine(rightBorder, Width - 1, 0, Width - 1, Height);

        int radius = LogicalToDeviceUnits(4);
        foreach (WeekBarVisual bar in _bars)
        {
            BarSegment seg = bar.Segment;
            CalendarNote note = seg.Note;
            bool selected = SelectedEventId == note.Id;
            bool focused = Focused && _focusIndex >= 0 && _focusIndex < _bars.Count && _bars[_focusIndex].Segment.Note.Id == note.Id;
            bool hover = _hoverEventId == note.Id;
            Rectangle r = new(bar.Bounds.X, bar.Bounds.Y, bar.Bounds.Width - 1, bar.Bounds.Height - 1);
            bool roundTop = !seg.ContinuesBefore;
            bool roundBottom = !seg.ContinuesAfter;

            GraphicsState st = g.Save();
            g.SmoothingMode = SmoothingMode.AntiAlias;
            using (var path = KalendarPalette.SelectiveRounded(r, radius, roundTop, roundTop, roundBottom, roundBottom))
            {
                using var fill = new SolidBrush(KalendarPalette.EventFill(note.Kind, _tokens, _dark, selected || focused, hover));
                g.FillPath(fill, path);
                using var pen = new Pen(
                    KalendarPalette.EventBorder(note.Kind, _tokens, _dark, selected || focused),
                    selected || focused ? LogicalToDeviceUnits(ControlTokens.FocusWidth) : 1);
                g.DrawPath(pen, path);
            }
            if (roundTop)
            {
                int cap = LogicalToDeviceUnits(3);
                using var capBrush = new SolidBrush(KalendarPalette.Kind(note.Kind, _dark));
                g.FillRectangle(capBrush, r.X + 2, r.Y + 1, Math.Max(1, r.Width - 3), cap);
            }
            g.Restore(st);

            // Svislý název + nebarevné šipky pokračování (▲ / ▼)
            int topText = r.Y + LogicalToDeviceUnits(roundTop ? 6 : 3);
            int bottomText = r.Bottom - LogicalToDeviceUnits(3);
            if (seg.ContinuesBefore)
            {
                int arrowH = LogicalToDeviceUnits(12);
                TextRenderer.DrawText(g, "▲", _small, new Rectangle(r.X, r.Y + 1, r.Width, arrowH), _tokens.Muted,
                    TextFormatFlags.NoPrefix | TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPadding);
                topText = r.Y + arrowH + LogicalToDeviceUnits(2);
            }
            if (seg.ContinuesAfter)
            {
                int arrowH = LogicalToDeviceUnits(12);
                TextRenderer.DrawText(g, "▼", _small, new Rectangle(r.X, r.Bottom - arrowH, r.Width, arrowH), _tokens.Muted,
                    TextFormatFlags.NoPrefix | TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPadding);
                bottomText = r.Bottom - arrowH - LogicalToDeviceUnits(2);
            }

            int availH = bottomText - topText;
            if (availH >= LogicalToDeviceUnits(18))
            {
                GraphicsState textState = g.Save();
                g.TextRenderingHint = TextRenderingHint.ClearTypeGridFit;
                g.SetClip(new Rectangle(r.X + 1, topText, Math.Max(1, r.Width - 2), availH));
                g.TranslateTransform(r.X + r.Width / 2f, topText);
                g.RotateTransform(90f);
                using var brush = new SolidBrush(_tokens.Text);
                using var fmt = new StringFormat(StringFormatFlags.NoWrap)
                {
                    Alignment = StringAlignment.Near,
                    LineAlignment = StringAlignment.Center,
                    Trimming = StringTrimming.EllipsisCharacter,
                };
                g.DrawString(note.Text, _small, brush, new RectangleF(0, -r.Width / 2f, availH, r.Width), fmt);
                g.Restore(textState);
            }
        }

        if (_overflow is { } ov)
        {
            bool focused = Focused && _focusIndex == _bars.Count;
            Rectangle r = new(ov.Bounds.X, ov.Bounds.Y, ov.Bounds.Width - 1, ov.Bounds.Height - 1);
            GraphicsState st = g.Save();
            g.SmoothingMode = SmoothingMode.AntiAlias;
            using (var path = KalendarPalette.SelectiveRounded(r, radius, true, true, true, true))
            {
                using var fill = new SolidBrush(focused ? KalendarPalette.Selected(_tokens, _dark) : _hoverOverflow ? KalendarPalette.Hover(_tokens) : _tokens.Panel);
                g.FillPath(fill, path);
                using var pen = new Pen(focused ? KalendarPalette.Accent(_dark) : _tokens.Border, focused ? LogicalToDeviceUnits(ControlTokens.FocusWidth) : 1)
                {
                    DashStyle = focused ? DashStyle.Solid : DashStyle.Dash,
                };
                g.DrawPath(pen, path);
            }
            g.Restore(st);
            TextRenderer.DrawText(g, ov.Label, _small, new Rectangle(r.X, r.Y + LogicalToDeviceUnits(4), r.Width, Math.Min(r.Height, LogicalToDeviceUnits(24))),
                KalendarPalette.Ink(_dark), TextFormatFlags.NoPrefix | TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPadding);
        }
    }

    // ---- přístupnost ------------------------------------------------------------------------

    protected override AccessibleObject CreateAccessibilityInstance() => new StripAccessible(this);

    private sealed class StripAccessible(WeekBarStrip owner) : ControlAccessibleObject(owner)
    {
        public override int GetChildCount() => owner.StopCount;
        public override AccessibleObject? GetChild(int index) =>
            index >= 0 && index < owner.StopCount ? new BarAccessible(owner, index, this) : null;
        public override AccessibleObject? GetFocused() =>
            owner.Focused && owner._focusIndex >= 0 ? GetChild(owner._focusIndex) : owner.Focused ? this : null;
    }

    private sealed class BarAccessible(WeekBarStrip owner, int index, AccessibleObject parent) : AccessibleObject
    {
        private bool IsOverflow => index == owner._bars.Count && owner._overflow != null;
        public override string? Name
        {
            get
            {
                if (IsOverflow) return $"Další vícedenní události týdne: {owner._overflow!.Hidden.Count}, Enter zobrazí seznam";
                BarSegment seg = owner._bars[index].Segment;
                return $"{seg.Note.Text}, {NoteRules.Label(seg.Note.Kind)}, {DateText.NoteRange(seg.Note.From, seg.Note.To)}";
            }
            set { }
        }
        public override AccessibleRole Role => IsOverflow ? AccessibleRole.ButtonDropDown : AccessibleRole.ListItem;
        public override AccessibleObject? Parent => parent;
        public override Rectangle Bounds => owner.RectangleToScreen(IsOverflow ? owner._overflow!.Bounds : owner._bars[index].Bounds);
        public override AccessibleStates State
        {
            get
            {
                AccessibleStates s = AccessibleStates.Focusable | AccessibleStates.Selectable;
                if (owner._focusIndex == index) s |= AccessibleStates.Selected | (owner.Focused ? AccessibleStates.Focused : 0);
                return s;
            }
        }
        public override void DoDefaultAction()
        {
            owner._focusIndex = index;
            owner.Focus();
            if (IsOverflow) owner.OverflowRequested?.Invoke(owner, owner._overflow!);
            else
            {
                BarSegment seg = owner._bars[index].Segment;
                owner.EventActivated?.Invoke(owner, (seg.Note, seg.StartDay));
            }
        }
    }
}
