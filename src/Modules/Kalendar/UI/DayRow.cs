using RadimHub.Controls;
using RadimHub.Modules.Kalendar.Data;

namespace RadimHub.Modules.Kalendar.UI;

/// <summary>Záznam zobrazený v plochách Calendaru (řádek poznámky nebo blok časové osy).</summary>
internal interface INoteView
{
    CalendarNote Note { get; }
    DateOnly Day { get; }
}

/// <summary>
/// Jedna poznámka v řádku dne: značka druhu, u časované položky začátek („09:00“), text a u vícedenní
/// poznámky rozsah.
/// </summary>
internal sealed class NoteLine : Control, INoteView
{
    private bool _hover;
    private ControlTokens _tokens = ControlTokens.Dark;
    private bool _dark = true;

    public NoteLine(CalendarNote note, DateOnly day)
    {
        SetStyle(ControlStyles.Selectable | ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint |
            ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true);
        TabStop = false;
        AccessibleRole = AccessibleRole.ListItem;
        AccessibleDescription = "Enter upraví, Delete smaže, Shift+F10 otevře nabídku.";
        Cursor = Cursors.Hand;
        Assign(note, day);
    }

    public CalendarNote Note { get; private set; } = null!;
    public DateOnly Day { get; private set; }
    [System.ComponentModel.DesignerSerializationVisibility(System.ComponentModel.DesignerSerializationVisibility.Hidden)]
    internal TimeZoneInfo Zone { get; set; } = TimeZoneInfo.Local;
    [System.ComponentModel.DesignerSerializationVisibility(System.ComponentModel.DesignerSerializationVisibility.Hidden)]
    internal bool AllDayPillStyle { get; set; }

    /// <summary>Znovupoužití prvku pro jinou poznámku: vytváření oken je s tisíci poznámek drahé.</summary>
    [System.Diagnostics.CodeAnalysis.MemberNotNull(nameof(Note))]
    public void Assign(CalendarNote note, DateOnly day)
    {
        Note = note;
        Day = day;
        Name = "Note_" + note.Id.ToString("N");
        string range = note.IsMultiDay ? ", " + DateText.NoteRange(note.From, note.To) : "";
        string progress = AllDayPillStyle && note.DayCount > 1 && note.Covers(day)
            ? $", {EventSpanLayout.DayOrdinal(note, day).DayIndex}. den z {note.DayCount}" : "";
        string time = note.Time is { } slot ? TimeText.FormatSlot(slot) + ", " : note.AllDay ? "Celý den, " : "";
        AccessibleName = $"{NoteRules.Label(note.Kind)}: {time}{note.Text}{progress}{range}";
        Invalidate();
    }
    public string ToolTipText => EventSpanLayout.BuildTooltip(Note, Note.Covers(Day) ? Day : null, Zone);

    /// <summary>Začátek podrobností pro tooltip (celé jsou v editoru); kopie týdne ani kompaktní přehled je neobsahují.</summary>
    public static string Preview(string detail) => detail.Length > 400 ? detail[..400] + "…" : detail;

    public void ApplyTheme(ControlTokens tokens, bool dark, Font font)
    {
        _tokens = tokens; _dark = dark; Font = font;
        Invalidate();
    }

    protected override bool IsInputKey(Keys keyData) =>
        keyData is Keys.Up or Keys.Down or Keys.Enter or Keys.Delete || base.IsInputKey(keyData);

    protected override void OnMouseEnter(EventArgs e) { _hover = true; Invalidate(); base.OnMouseEnter(e); }
    protected override void OnMouseLeave(EventArgs e) { _hover = false; Invalidate(); base.OnMouseLeave(e); }
    protected override void OnGotFocus(EventArgs e) { Invalidate(); base.OnGotFocus(e); }
    protected override void OnLostFocus(EventArgs e) { Invalidate(); base.OnLostFocus(e); }

    public Color Surface => AllDayPillStyle
        ? KalendarPalette.EventFill(Note.Kind, _tokens, _dark, Focused, _hover)
        : Focused ? KalendarPalette.Selected(_tokens, _dark) : _hover ? KalendarPalette.Hover(_tokens) : Parent?.BackColor ?? _tokens.Panel;

    protected override void OnPaint(PaintEventArgs e)
    {
        Graphics g = e.Graphics;
        g.Clear(Parent?.BackColor ?? _tokens.Panel);
        g.SmoothingMode = System.Drawing.Drawing2D.SmoothingMode.AntiAlias;
        int insetY = AllDayPillStyle ? LogicalToDeviceUnits(2) : 0;
        var box = new Rectangle(0, insetY, Width - 1, Math.Max(1, Height - 1 - insetY * 2));
        int radius = LogicalToDeviceUnits(AllDayPillStyle ? 5 : 6);
        if (AllDayPillStyle)
        {
            bool contBefore = Note.IsMultiDay && Note.From < Day;
            bool contAfter = Note.IsMultiDay && Note.To > Day;
            using var path = KalendarPalette.SelectiveRounded(box, radius, !contBefore, !contAfter, !contAfter, !contBefore);
            using (var fill = new SolidBrush(Surface)) g.FillPath(fill, path);
            using (var border = new Pen(KalendarPalette.EventBorder(Note.Kind, _tokens, _dark, Focused), Focused ? LogicalToDeviceUnits(ControlTokens.FocusWidth) : 1))
                g.DrawPath(border, path);
            if (!contBefore)
            {
                using var strip = new SolidBrush(KalendarPalette.Kind(Note.Kind, _dark));
                g.FillRectangle(strip, box.X + 1, box.Y + LogicalToDeviceUnits(2), LogicalToDeviceUnits(3), Math.Max(1, box.Height - LogicalToDeviceUnits(3)));
            }
        }
        else if (Focused || _hover)
        {
            using var fill = new SolidBrush(Surface);
            g.FillRoundedRectangle(fill, box, new Size(radius, radius));
        }
        if (Focused && !AllDayPillStyle)
        {
            using var pen = new Pen(KalendarPalette.Accent(_dark), LogicalToDeviceUnits(ControlTokens.FocusWidth));
            g.DrawRoundedRectangle(pen, Rectangle.Inflate(box, -1, -1), new Size(radius, radius));
        }
        int pad = LogicalToDeviceUnits(10), marker = LogicalToDeviceUnits(11);
        KalendarPalette.DrawMarker(g, new RectangleF(pad, (Height - marker) / 2f, marker, marker), Note.Kind, _dark);
        int textLeft = pad + marker + LogicalToDeviceUnits(10);
        var flags = TextFormatFlags.SingleLine | TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis | TextFormatFlags.NoPrefix;
        int right = Width - pad;
        if (AllDayPillStyle)
        {
            // CAL-VIS-03: celodenní a vícedenní časované (>= 24 h) zobrazí pořadí dne a délku (např. „Dovolená · 3. den z 5“).
            string rightInfo = "";
            if (Note.Time is { } timedSlot)
            {
                rightInfo = Note.From == Day ? $"od {TimeText.Format(timedSlot.StartMinute)} →"
                    : Note.To == Day ? $"↳ do {TimeText.FormatEnd(timedSlot.EndMinute)}"
                    : "‹ pokračuje ›";
            }
            else if (Note.IsMultiDay)
            {
                rightInfo = (Note.From < Day ? "‹ " : "") + DateText.NoteRange(Note.From, Note.To) + (Note.To > Day ? " ›" : "");
            }
            if (rightInfo.Length > 0 && Width >= LogicalToDeviceUnits(220))
            {
                Size size = TextRenderer.MeasureText(g, rightInfo, Font, new Size(int.MaxValue, Height), TextFormatFlags.SingleLine | TextFormatFlags.NoPrefix);
                int infoLeft = Math.Max(textLeft + LogicalToDeviceUnits(60), right - size.Width);
                TextRenderer.DrawText(g, rightInfo, Font, Rectangle.FromLTRB(infoLeft, 0, right, Height), _tokens.Muted, flags | TextFormatFlags.Right);
                right = infoLeft - LogicalToDeviceUnits(10);
            }
            string pillText = EventSpanLayout.FormatAllDayTitle(Note, Day);
            TextRenderer.DrawText(g, pillText, Font, Rectangle.FromLTRB(textLeft, 0, Math.Max(textLeft, right), Height), _tokens.Text, flags);
            return;
        }
        if (Note.IsMultiDay && Width >= LogicalToDeviceUnits(260))
        {
            string range = DateText.NoteRange(Note.From, Note.To);
            Size size = TextRenderer.MeasureText(g, range, Font, new Size(int.MaxValue, Height), TextFormatFlags.SingleLine | TextFormatFlags.NoPrefix);
            int rangeLeft = Math.Max(textLeft + LogicalToDeviceUnits(60), right - size.Width);
            TextRenderer.DrawText(g, range, Font, Rectangle.FromLTRB(rangeLeft, 0, right, Height), _tokens.Muted, flags | TextFormatFlags.Right);
            right = rangeLeft - LogicalToDeviceUnits(12);
        }
        if (Note.Time is { } slot)
        {
            // Začátek časované položky před textem; u přesahu půlnoci (< 24 h) nebarevná indikace pokračování (nikdy neořízne elipsa).
            string start = Note.From < Day ? "↳"
                : EventSpanLayout.IsTimedOvernight(Note) && Note.To > Day ? TimeText.Format(slot.StartMinute) + "→"
                : TimeText.Format(slot.StartMinute);
            int width = TextRenderer.MeasureText(g, start, Font, new Size(int.MaxValue, Height), TextFormatFlags.SingleLine | TextFormatFlags.NoPrefix).Width;
            TextRenderer.DrawText(g, start, Font, new Rectangle(textLeft, 0, width, Height), _tokens.Muted, flags);
            textLeft += width + LogicalToDeviceUnits(4);
        }
        string displayText = Note.AllDay && Parent is DayRow ? "◇ " + Note.Text : Note.Text;
        TextRenderer.DrawText(g, displayText, Font, Rectangle.FromLTRB(textLeft, 0, Math.Max(textLeft, right), Height), _tokens.Text, flags);
    }
}

/// <summary>
/// Řádek dne: vlevo název dne, datum a případný svátek, vpravo náhled záznamů.
/// Klik do volného místa vyvolá <see cref="DayRequested"/>. Výška roste s počtem poznámek.
/// </summary>
internal sealed class DayRow : Control
{
    private readonly List<NoteLine> _lines = [];
    private readonly MoreLink _more = new() { Name = "More", Visible = false };
    private int _total;
    private ControlTokens _tokens = ControlTokens.Dark;
    private bool _dark = true;
    private bool _hover;
    private Font _font = Control.DefaultFont, _bold = Control.DefaultFont, _small = Control.DefaultFont;

    public DayRow()
    {
        SetStyle(ControlStyles.Selectable | ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint |
            ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true);
        TabStop = true;
        AccessibleRole = AccessibleRole.Row;
        Controls.Add(_more);
        _more.Activated += (_, _) => MoreRequested?.Invoke(this, EventArgs.Empty);
    }

    /// <summary>
    /// RH-077 CAL-S2 (O8): nejvýše tolik položek v kompaktním přehledu rozděleného režimu; 0 = všechny.
    /// Zbytek zastupuje odkaz „+N dalších“, který vybere den; v pravém panelu jsou dostupné všechny.
    /// </summary>
    [System.ComponentModel.DesignerSerializationVisibility(System.ComponentModel.DesignerSerializationVisibility.Hidden)]
    public int Limit { get; set; }
    /// <summary>Kolik položek dne kompaktní přehled nezobrazil.</summary>
    public int MoreCount => _total - _lines.Count;
    public MoreLink More => _more;
    public event EventHandler? MoreRequested;
    /// <summary>Vybraný den (zobrazený v pravém panelu); nezávislý na fokusu.</summary>
    public bool IsSelected { get; private set; }

    public void SetSelected(bool selected)
    {
        if (IsSelected == selected) return;
        IsSelected = selected;
        BackColor = Surface; // poznámky kreslí podklad barvou rodiče a překreslí se s ním
        AccessibilityNotifyClients(AccessibleEvents.StateChange, -1);
        Invalidate();
    }

    protected override AccessibleObject CreateAccessibilityInstance() => new RowAccessible(this);

    private sealed class RowAccessible(DayRow owner) : ControlAccessibleObject(owner)
    {
        public override AccessibleStates State =>
            base.State | AccessibleStates.Selectable | (owner.IsSelected ? AccessibleStates.Selected : 0);
    }

    public DateOnly Day { get; private set; }
    public bool IsToday { get; private set; }
    public string? Holiday { get; private set; }
    /// <summary>Jmeniny dne podle občanského kalendáře, nebo null u dne bez jména.</summary>
    public string? NameDay { get; private set; }
    /// <summary>Most: pracovní den mezi nepracovními dny (víkend nebo svátek).</summary>
    public bool IsBridge { get; private set; }
    /// <summary>Myš je nad záhlavím dne (název, datum a popisky); vlastník podle toho nastaví tooltip.</summary>
    public bool HeaderHovered { get; private set; }
    public event EventHandler? HeaderHoverChanged;
    public IReadOnlyList<NoteLine> Lines => _lines;
    /// <summary>RN-05: společný motiv pracovní plochy; den ho kreslí pod svým obsahem jen ve volném místě.</summary>
    [System.ComponentModel.DesignerSerializationVisibility(System.ComponentModel.DesignerSerializationVisibility.Hidden)]
    public WorkspaceBackdrop? Backdrop { get; set; }

    /// <summary>Místa s textem v souřadnicích řádku: záhlaví dne, záznamy a nápověda pro výběr.</summary>
    public IEnumerable<Rectangle> OccupiedAreas
    {
        get
        {
            yield return new Rectangle(0, 0, HeaderWidth, Height);
            foreach (NoteLine line in _lines) if (line.Visible) yield return line.Bounds;
            if (_more.Visible) yield return _more.Bounds;
            // Nápověda se ukáže až při najetí myší, proto je místo pro ni obsazené stále.
            Rectangle add = AddArea;
            int hint = TextRenderer.MeasureText("Vybrat den", _font).Width + LogicalToDeviceUnits(10);
            yield return new Rectangle(add.Left, add.Top, hint, Math.Min(LineHeight, Math.Max(0, add.Height)));
        }
    }
    public bool Weekend => CzechCalendar.IsWeekend(Day);
    public event EventHandler? DayRequested;
    /// <summary>Nový prvek poznámky: vlastník na něj jednou připojí obsluhu událostí.</summary>
    public event EventHandler<NoteLine>? NoteCreated;
    /// <summary>Prvek dostal poznámku (nový i znovu použitý), například pro aktualizaci tooltipu.</summary>
    public event EventHandler<NoteLine>? NoteBound;
    /// <summary>Prvek se odstraní a uvolní.</summary>
    public event EventHandler<NoteLine>? NoteRemoved;

    public int HeaderWidth => LogicalToDeviceUnits(Width < LogicalToDeviceUnits(280) ? 102 : Width < LogicalToDeviceUnits(640) ? 128 : 168);
    private int LineHeight => LogicalToDeviceUnits(30);
    private int MoreHeight => LogicalToDeviceUnits(24);
    private int Pad => LogicalToDeviceUnits(10);
    /// <summary>Volné místo pro klik pod poznámkami; víkend je nižší.</summary>
    private int AddHeight => LogicalToDeviceUnits(Weekend ? 14 : 30);
    private int NotesLeft => HeaderWidth + LogicalToDeviceUnits(4);
    private int NotesWidth => Math.Max(LogicalToDeviceUnits(120), Width - NotesLeft - LogicalToDeviceUnits(14));

    public void SetFonts(Font font, Font bold, Font small) { _font = font; _bold = bold; _small = small; }

    public void Bind(DateOnly day, IEnumerable<CalendarNote> notes, bool today)
    {
        SuspendLayout();
        Day = day; IsToday = today; Holiday = CzechCalendar.HolidayName(day); NameDay = CzechNameDays.Text(day);
        IsBridge = CzechCalendar.IsBridge(day);
        int count = 0;
        _total = 0;
        foreach (CalendarNote note in notes)
        {
            _total++;
            if (Limit > 0 && count >= Limit) continue;
            NoteLine line;
            if (count < _lines.Count)
            {
                line = _lines[count];
                line.Assign(note, day);
            }
            else
            {
                line = new NoteLine(note, day);
                line.ApplyTheme(_tokens, _dark, _font);
                _lines.Add(line);
                Controls.Add(line);
                NoteCreated?.Invoke(this, line);
            }
            NoteBound?.Invoke(this, line);
            count++;
        }
        for (int i = _lines.Count - 1; i >= count; i--)
        {
            NoteLine line = _lines[i];
            _lines.RemoveAt(i);
            NoteRemoved?.Invoke(this, line);
            Controls.Remove(line);
            line.Dispose();
        }
        _more.Day = day;
        _more.Count = MoreCount;
        _more.Visible = MoreCount > 0;
        UpdateAccessibleName();
        ResumeLayout(false);
        PerformLayout();
        Invalidate();
    }

    public void SetToday(bool today)
    {
        if (IsToday == today) return;
        IsToday = today;
        UpdateAccessibleName();
        Invalidate();
    }

    private void UpdateAccessibleName()
    {
        string count = _total switch { 0 => "bez poznámek", 1 => "1 poznámka", < 5 => $"{_total} poznámky", _ => $"{_total} poznámek" };
        AccessibleName = $"{DateText.DayName(Day)} {DateText.LongDate(Day)}{(IsToday ? ", dnes" : "")}{DayInfo.Spoken(Day)}, {count}";
        AccessibleDescription = "Enter vybere den, šipky přecházejí mezi dny a poznámkami.";
    }

    public int PreferredHeightFor(int width)
    {
        int headerWidth = LogicalToDeviceUnits(width < LogicalToDeviceUnits(280) ? 102 : width < LogicalToDeviceUnits(640) ? 128 : 168);
        int content = Pad + _lines.Count * LineHeight + (MoreCount > 0 ? MoreHeight : 0) + AddHeight + Pad;
        int header = HeaderContentBottom(headerWidth) + Pad;
        int minimum = LogicalToDeviceUnits(Weekend ? 56 : 88);
        return Math.Max(minimum, Math.Max(content, header));
    }

    /// <summary>Spodní okraj textu záhlaví dne (název, datum, svátek a jmeniny) při dané šířce záhlaví.</summary>
    internal int HeaderContentBottom(int headerWidth)
    {
        int y = Pad + _bold.Height + _font.Height;
        if (Holiday != null) y += SmallTextHeight(Holiday, headerWidth);
        if (IsBridge) y += BadgeSize.Height + LogicalToDeviceUnits(4);
        if (NameDay != null) y += SmallTextHeight(NameDay, headerWidth);
        return y;
    }

    // Stejná šířka jako při kreslení: od levého okraje textu po pravý okraj záhlaví.
    private int SmallTextWidth(int headerWidth) => headerWidth - LogicalToDeviceUnits(4) - LogicalToDeviceUnits(18);

    private int SmallTextHeight(string text, int headerWidth) =>
        TextRenderer.MeasureText(text, _small, new Size(SmallTextWidth(headerWidth), int.MaxValue), SmallFlags).Height + LogicalToDeviceUnits(2);

    private const TextFormatFlags SmallFlags = TextFormatFlags.NoPrefix | TextFormatFlags.WordBreak;

    /// <summary>Text štítku mostu; tvar štítku (rámeček) ho odlišuje od jmen i bez barvy.</summary>
    internal const string BridgeLabel = "most";

    private Size BadgeSize
    {
        get
        {
            Size text = TextRenderer.MeasureText(BridgeLabel, _small, Size.Empty, TextFormatFlags.NoPrefix | TextFormatFlags.NoPadding);
            return new Size(text.Width + LogicalToDeviceUnits(12), text.Height + LogicalToDeviceUnits(2));
        }
    }

    protected override void OnLayout(LayoutEventArgs levent)
    {
        base.OnLayout(levent);
        int y = Pad;
        int x = NotesLeft;
        foreach (NoteLine line in _lines)
        {
            line.SetBounds(x, y, NotesWidth, LineHeight);
            y += LineHeight;
        }
        if (_more.Visible)
        {
            _more.SetBounds(x, y, Math.Min(NotesWidth, _more.PreferredWidth), MoreHeight);
            y += MoreHeight;
        }
    }

    private Rectangle AddArea
    {
        get
        {
            int bottom = _lines.Where(l => l.Visible).Select(l => l.Bottom).DefaultIfEmpty(Pad).Max();
            if (_more.Visible) bottom = Math.Max(bottom, _more.Bottom);
            return Rectangle.FromLTRB(NotesLeft, bottom, NotesLeft + NotesWidth, Height - Pad / 2);
        }
    }

    protected override bool IsInputKey(Keys keyData) =>
        keyData is Keys.Up or Keys.Down or Keys.Enter || base.IsInputKey(keyData);

    protected override void OnMouseMove(MouseEventArgs e)
    {
        SetHeaderHover(e.X < HeaderWidth);
        bool hover = e.X >= NotesLeft;
        if (hover != _hover) { _hover = hover; Invalidate(); }
        Cursor = hover ? Cursors.IBeam : Cursors.Default;
        base.OnMouseMove(e);
    }

    protected override void OnMouseLeave(EventArgs e) { _hover = false; SetHeaderHover(false); Invalidate(); base.OnMouseLeave(e); }

    private void SetHeaderHover(bool hovered)
    {
        if (HeaderHovered == hovered) return;
        HeaderHovered = hovered;
        HeaderHoverChanged?.Invoke(this, EventArgs.Empty);
    }
    protected override void OnGotFocus(EventArgs e) { Invalidate(); base.OnGotFocus(e); }
    protected override void OnLostFocus(EventArgs e) { Invalidate(); base.OnLostFocus(e); }

    protected override void OnMouseDown(MouseEventArgs e)
    {
        base.OnMouseDown(e);
        if (e.Button == MouseButtons.Left) DayRequested?.Invoke(this, EventArgs.Empty);
    }

    public void ApplyTheme(ControlTokens tokens, bool dark)
    {
        _tokens = tokens; _dark = dark;
        BackColor = Surface;
        ForeColor = tokens.Text;
        foreach (NoteLine line in _lines) line.ApplyTheme(tokens, dark, _font);
        _more.ApplyTheme(tokens, dark, _font);
        Invalidate();
    }

    /// <summary>Podklad dne: vybraný den má jemně tónovaný podklad (a rámeček při kreslení).</summary>
    private Color Surface
    {
        get
        {
            Color plain = Weekend ? _tokens.Canvas : _tokens.Panel;
            return IsSelected ? KalendarPalette.Blend(plain, KalendarPalette.Accent(_dark), _dark ? 9 : 7) : plain;
        }
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        Graphics g = e.Graphics;
        Color surface = Surface;
        if (BackColor != surface)
        {
            BackColor = surface; // poznámky kreslí svůj podklad barvou rodiče
            foreach (Control child in Controls) child.Invalidate();
        }
        g.Clear(BackColor);
        Backdrop?.Paint(g, this);
        int x = LogicalToDeviceUnits(18), y = Pad;
        Color accent = KalendarPalette.Accent(_dark);
        if (IsToday)
        {
            using var bar = new SolidBrush(accent);
            g.FillRectangle(bar, 0, 0, LogicalToDeviceUnits(4), Height);
        }
        var flags = TextFormatFlags.NoPrefix | TextFormatFlags.EndEllipsis | TextFormatFlags.SingleLine;
        int headerRight = HeaderWidth - LogicalToDeviceUnits(4);
        TextRenderer.DrawText(g, DateText.DayName(Day), _bold, new Rectangle(x, y, headerRight - x, _bold.Height),
            IsToday ? KalendarPalette.Ink(_dark) : _tokens.Text, flags);
        y += _bold.Height;
        string date = DateText.Short(Day) + (IsToday ? "  · dnes" : "");
        TextRenderer.DrawText(g, date, _font, new Rectangle(x, y, headerRight - x, _font.Height), _tokens.Muted, flags);
        y += _font.Height;
        // Svátek má přednost a je výraznější (barva textu), jmeniny pod ním jsou tlumené.
        if (Holiday != null) y = DrawSmall(g, Holiday, x, y, headerRight, _tokens.Text);
        if (IsBridge) y = DrawBadge(g, x, y);
        if (NameDay != null) DrawSmall(g, NameDay, x, y, headerRight, _tokens.Muted);
        Rectangle add = AddArea;
        if ((_hover || Focused) && add.Height >= LogicalToDeviceUnits(20))
        {
            var hint = new Rectangle(add.Left + LogicalToDeviceUnits(10), add.Top, add.Width, Math.Min(LineHeight, add.Height));
            TextRenderer.DrawText(g, "Vybrat den", _font, hint, _tokens.Muted,
                TextFormatFlags.NoPrefix | TextFormatFlags.VerticalCenter | TextFormatFlags.SingleLine);
        }
        using (var line = new Pen(_tokens.Border))
            g.DrawLine(line, 0, Height - 1, Width, Height - 1);
        if (IsSelected)
        {
            // Vybraný den: tenký akcentní rám a trojúhelníková značka u pravého okraje záhlaví (ne jen barva).
            using var frame = new Pen(accent, LogicalToDeviceUnits(1));
            g.DrawRectangle(frame, 0, 0, Width - 1, Height - 1);
            int size = LogicalToDeviceUnits(6), right = HeaderWidth - LogicalToDeviceUnits(6), top = Pad + _bold.Height / 2;
            var state = g.Save();
            g.SmoothingMode = System.Drawing.Drawing2D.SmoothingMode.AntiAlias;
            using var mark = new SolidBrush(accent);
            g.FillPolygon(mark, new Point[] { new(right - size, top - size), new(right, top), new(right - size, top + size) });
            g.Restore(state);
        }
        if (Focused && ShowFocusCues)
        {
            using var focus = new Pen(accent, LogicalToDeviceUnits(ControlTokens.FocusWidth));
            int inset = LogicalToDeviceUnits(2);
            g.DrawRectangle(focus, inset, inset, Width - 2 * inset - 1, Height - 2 * inset - 1);
        }
    }

    /// <summary>Jemný štítek „most“: tlumený text v zaobleném rámečku pod datem.</summary>
    private int DrawBadge(Graphics g, int x, int y)
    {
        Size size = BadgeSize;
        var box = new Rectangle(x, y + LogicalToDeviceUnits(3), size.Width, size.Height);
        var state = g.Save();
        g.SmoothingMode = System.Drawing.Drawing2D.SmoothingMode.AntiAlias;
        using (var pen = new Pen(_tokens.Muted, LogicalToDeviceUnits(1)))
            g.DrawRoundedRectangle(pen, box, new Size(size.Height, size.Height));
        g.Restore(state);
        TextRenderer.DrawText(g, BridgeLabel, _small, box, _tokens.Muted,
            TextFormatFlags.NoPrefix | TextFormatFlags.NoPadding | TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter);
        return y + size.Height + LogicalToDeviceUnits(4);
    }

    private int DrawSmall(Graphics g, string text, int x, int y, int right, Color color)
    {
        int height = SmallTextHeight(text, HeaderWidth);
        TextRenderer.DrawText(g, text, _small, new Rectangle(x, y + LogicalToDeviceUnits(2), right - x, height), color, SmallFlags);
        return y + height;
    }
}

/// <summary>Odkaz „+N dalších“ v kompaktním dni: Enter, mezerník nebo klik vybere den do pravého panelu.</summary>
internal sealed class MoreLink : Control
{
    private bool _hover;
    private int _count;
    private ControlTokens _tokens = ControlTokens.Dark;
    private bool _dark = true;

    public MoreLink()
    {
        SetStyle(ControlStyles.Selectable | ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint |
            ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true);
        TabStop = false;
        Cursor = Cursors.Hand;
        AccessibleRole = AccessibleRole.Link;
        AccessibleDescription = "Enter zobrazí všechny záznamy dne v panelu dne.";
    }

    [System.ComponentModel.DesignerSerializationVisibility(System.ComponentModel.DesignerSerializationVisibility.Hidden)]
    public DateOnly Day { get; set; }
    public event EventHandler? Activated;

    [System.ComponentModel.DesignerSerializationVisibility(System.ComponentModel.DesignerSerializationVisibility.Hidden)]
    public int Count
    {
        get => _count;
        set
        {
            _count = value;
            Text = Label(value);
            AccessibleName = $"Další záznamy: {value}, zobrazit den {DateText.Short(Day)} v panelu dne";
            Invalidate();
        }
    }

    public static string Label(int count) => count is >= 1 and <= 4 ? $"+{count} další" : $"+{count} dalších";

    public int PreferredWidth => TextRenderer.MeasureText(Text, Font).Width + LogicalToDeviceUnits(24);

    public void ApplyTheme(ControlTokens tokens, bool dark, Font font)
    {
        _tokens = tokens; _dark = dark; Font = font;
        Invalidate();
    }

    protected override bool IsInputKey(Keys keyData) =>
        keyData is Keys.Up or Keys.Down or Keys.Enter or Keys.Space || base.IsInputKey(keyData);

    protected override void OnKeyDown(KeyEventArgs e)
    {
        base.OnKeyDown(e);
        if (e.Handled) return;
        if (e.KeyCode is Keys.Enter or Keys.Space) { Activated?.Invoke(this, EventArgs.Empty); e.Handled = true; }
    }

    protected override void OnMouseDown(MouseEventArgs e)
    {
        base.OnMouseDown(e);
        if (e.Button == MouseButtons.Left) Activated?.Invoke(this, EventArgs.Empty);
    }

    protected override void OnMouseEnter(EventArgs e) { _hover = true; Invalidate(); base.OnMouseEnter(e); }
    protected override void OnMouseLeave(EventArgs e) { _hover = false; Invalidate(); base.OnMouseLeave(e); }
    protected override void OnGotFocus(EventArgs e) { Invalidate(); base.OnGotFocus(e); }
    protected override void OnLostFocus(EventArgs e) { Invalidate(); base.OnLostFocus(e); }

    protected override void OnPaint(PaintEventArgs e)
    {
        Graphics g = e.Graphics;
        g.Clear(Parent?.BackColor ?? _tokens.Panel);
        using var font = _hover || Focused ? new Font(Font, FontStyle.Underline) : null;
        TextRenderer.DrawText(g, Text, font ?? Font, new Rectangle(LogicalToDeviceUnits(10), 0, Width - LogicalToDeviceUnits(10), Height),
            KalendarPalette.Ink(_dark), TextFormatFlags.NoPrefix | TextFormatFlags.VerticalCenter | TextFormatFlags.SingleLine | TextFormatFlags.EndEllipsis);
        if (Focused)
        {
            using var pen = new Pen(KalendarPalette.Accent(_dark), LogicalToDeviceUnits(ControlTokens.FocusWidth));
            int inset = LogicalToDeviceUnits(1);
            g.DrawRectangle(pen, inset, inset, Width - 2 * inset - 1, Height - 2 * inset - 1);
        }
    }
}
