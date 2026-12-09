using System.ComponentModel;
using System.Drawing.Drawing2D;
using RadimHub.Controls;
using RadimHub.Modules.Kalendar.Data;

namespace RadimHub.Modules.Kalendar.UI;

/// <summary>
/// Malý měsíc v sidebaru: ISO čísla týdnů vlevo, tečky u dnů s poznámkou, značka mostu,
/// zvýrazněný zobrazený týden a dnešek. Klik nebo Enter na den vyvolá <see cref="DayChosen"/>,
/// na číslo týdne <see cref="WeekChosen"/>. Šipky posouvají vybraný den (šipka vlevo z pondělí
/// přejde na číslo týdne, šipka vpravo zpět), Page Up / Page Down mění měsíc.
/// </summary>
internal sealed class MiniMonth : Control
{
    private static readonly string[] WeekDays = ["Po", "Út", "St", "Čt", "Pá", "So", "Ne"];
    private const int WeekHover = 100; // _hoverIndex 100–105 = číslo týdne v řádku 0–5
    private ControlTokens _tokens = ControlTokens.Dark;
    private bool _dark = true;
    private HashSet<DateOnly> _marked = [];
    private Font _font = Control.DefaultFont, _bold = Control.DefaultFont, _small = Control.DefaultFont;
    private int _hoverIndex = -1;

    public MiniMonth()
    {
        SetStyle(ControlStyles.Selectable | ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint |
            ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true);
        TabStop = true;
        Name = "MiniMonth";
        AccessibleRole = AccessibleRole.Table;
        AccessibleDescription = "Šipky vyberou den, šipka vlevo z pondělí vybere číslo týdne, Enter otevře týden, " +
            "Page Up a Page Down mění měsíc.";
        Margin = new(0, 0, 0, 8);
    }

    public DateOnly Month { get; private set; }
    public DateOnly SelectedDay { get; private set; }
    /// <summary>Výběr je na čísle týdne (řádek vybraného pondělí), ne na dni.</summary>
    public bool WeekSelected { get; private set; }
    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    public DateOnly Today { get => _today; set { if (_today != value) { _today = value; Invalidate(); } } }
    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    public IsoWeek ShownWeek { get => _shownWeek; set { if (_shownWeek != value) { _shownWeek = value; Invalidate(); } } }
    private DateOnly _today;
    private IsoWeek _shownWeek;
    public event EventHandler<DateOnly>? DayChosen;
    public event EventHandler<IsoWeek>? WeekChosen;
    /// <summary>Měsíc se změnil a vlastník má dodat tečky pro nové období.</summary>
    public event EventHandler? MonthChanged;
    /// <summary>Pod myší je jiný den nebo číslo týdne; vlastník nastaví tooltip podle <see cref="HoverToolTip"/>.</summary>
    public event EventHandler? HoverChanged;
    /// <summary>Den pod myší, nebo null.</summary>
    public DateOnly? HoverDay => _hoverIndex is >= 0 and < 42 ? GridStart.AddDays(_hoverIndex) : null;
    /// <summary>Týden, jehož číslo je pod myší, nebo null.</summary>
    public IsoWeek? HoverWeek => _hoverIndex >= WeekHover ? IsoWeek.Of(GridStart.AddDays(7 * (_hoverIndex - WeekHover))) : null;

    /// <summary>Tooltip pro místo pod myší: den (datum, svátek, most, jmeniny) nebo číslo týdne.</summary>
    public string? HoverToolTip =>
        HoverDay is { } day ? DayInfo.ToolTip(day, _marked.Contains(day))
        : HoverWeek is { } week ? $"{DateText.WeekTitle(week)}: {DateText.WeekRange(week)}{Environment.NewLine}Klik otevře týden"
        : null;

    public DateOnly GridStart => Month.AddDays(-(((int)Month.DayOfWeek + 6) % 7));
    public DateOnly GridEnd => GridStart.AddDays(41);
    public IReadOnlySet<DateOnly> Marked => _marked;

    public void SetFonts(Font font, Font bold, Font small) { _font = font; _bold = bold; _small = small; Height = PreferredHeight; }

    public int PreferredHeight => LogicalToDeviceUnits(30 + 20 + 6 * 26 + 4);

    public void ShowMonth(DateOnly anyDay, DateOnly cursor) => ShowMonth(anyDay, cursor, week: false);

    private void ShowMonth(DateOnly anyDay, DateOnly cursor, bool week)
    {
        DateOnly month = new(anyDay.Year, anyDay.Month, 1);
        bool changed = month != Month;
        Month = month;
        SelectedDay = cursor;
        WeekSelected = week && cursor.DayOfWeek == DayOfWeek.Monday;
        UpdateName();
        if (changed) MonthChanged?.Invoke(this, EventArgs.Empty);
        // Pod myší je po změně měsíce jiné místo: tooltip se musí obnovit.
        if (changed && _hoverIndex >= 0) HoverChanged?.Invoke(this, EventArgs.Empty);
        Invalidate();
    }

    public void SetMarked(HashSet<DateOnly> marked) { _marked = marked; UpdateName(); Invalidate(); }

    /// <summary>Vybere číslo týdne (jeho pondělí) bez změny zobrazeného měsíce.</summary>
    public void SelectWeek(IsoWeek week)
    {
        SelectedDay = week.Monday;
        WeekSelected = true;
        UpdateName();
        Invalidate();
    }

    public void ApplyTheme(ControlTokens tokens, bool dark)
    {
        _tokens = tokens; _dark = dark;
        BackColor = tokens.Panel;
        Invalidate();
    }

    private string MonthName(DateOnly month)
    {
        string name = DateText.Czech.DateTimeFormat.MonthNames[month.Month - 1];
        return char.ToUpper(name[0], DateText.Czech) + name[1..] + " " + month.Year;
    }

    private void UpdateName()
    {
        string month = $"Měsíc {MonthName(Month).ToLower(DateText.Czech)}, ";
        if (WeekSelected)
        {
            IsoWeek week = IsoWeek.Of(SelectedDay);
            AccessibleName = month + $"vybraný týden {week.Week}, {DateText.WeekRange(week)}";
            return;
        }
        AccessibleName = month + $"vybraný den {DateText.LongDate(SelectedDay)}" +
            DayInfo.Spoken(SelectedDay) + (_marked.Contains(SelectedDay) ? ", má poznámky" : "");
    }

    private Rectangle HeaderRect => new(0, 0, Width, LogicalToDeviceUnits(30));
    private Rectangle PreviousRect => new(Width - LogicalToDeviceUnits(56), LogicalToDeviceUnits(3), LogicalToDeviceUnits(24), LogicalToDeviceUnits(24));
    private Rectangle NextRect => new(Width - LogicalToDeviceUnits(28), LogicalToDeviceUnits(3), LogicalToDeviceUnits(24), LogicalToDeviceUnits(24));
    private int GridTop => LogicalToDeviceUnits(30 + 20);
    private int CellHeight => LogicalToDeviceUnits(26);
    /// <summary>Úzký sloupec s čísly týdnů vlevo od dní.</summary>
    internal int WeekColumnWidth => LogicalToDeviceUnits(22);
    private float CellWidth => (Width - WeekColumnWidth) / 7f;

    public Rectangle CellBounds(int index) =>
        Rectangle.Round(new RectangleF(WeekColumnWidth + index % 7 * CellWidth, GridTop + index / 7 * CellHeight, CellWidth, CellHeight));

    public Rectangle WeekBounds(int row) => new(0, GridTop + row * CellHeight, WeekColumnWidth, CellHeight);

    private int IndexAt(Point p)
    {
        if (p.Y < GridTop || p.Y >= GridTop + 6 * CellHeight || p.X < 0) return -1;
        int row = (p.Y - GridTop) / CellHeight;
        if (p.X < WeekColumnWidth) return WeekHover + row;
        int column = Math.Clamp((int)((p.X - WeekColumnWidth) / CellWidth), 0, 6);
        return row * 7 + column;
    }

    protected override void OnMouseMove(MouseEventArgs e)
    {
        int index = IndexAt(e.Location);
        if (index != _hoverIndex) SetHover(index);
        Cursor = index >= 0 || PreviousRect.Contains(e.Location) || NextRect.Contains(e.Location) ? Cursors.Hand : Cursors.Default;
        base.OnMouseMove(e);
    }

    protected override void OnMouseLeave(EventArgs e) { SetHover(-1); base.OnMouseLeave(e); }

    private void SetHover(int index)
    {
        if (index == _hoverIndex) return;
        _hoverIndex = index;
        Invalidate();
        HoverChanged?.Invoke(this, EventArgs.Empty);
    }

    protected override void OnMouseDown(MouseEventArgs e)
    {
        base.OnMouseDown(e);
        if (e.Button != MouseButtons.Left) return;
        if (PreviousRect.Contains(e.Location)) { Shift(-1); return; }
        if (NextRect.Contains(e.Location)) { Shift(1); return; }
        int index = IndexAt(e.Location);
        if (index < 0) return;
        if (index >= WeekHover)
        {
            DateOnly monday = GridStart.AddDays(7 * (index - WeekHover));
            SelectedDay = monday;
            WeekSelected = true;
            UpdateName();
            Invalidate();
            WeekChosen?.Invoke(this, IsoWeek.Of(monday));
            return;
        }
        DateOnly day = GridStart.AddDays(index);
        SelectedDay = day;
        WeekSelected = false;
        UpdateName();
        Invalidate();
        DayChosen?.Invoke(this, day);
    }

    private void Shift(int months)
    {
        DateOnly month = Month.AddMonths(months);
        int day = Math.Min(SelectedDay.Day, DateTime.DaysInMonth(month.Year, month.Month));
        ShowMonth(month, new DateOnly(month.Year, month.Month, day));
    }

    private void Step(int days)
    {
        DateOnly cursor = SelectedDay.AddDays(days);
        ShowMonth(cursor, cursor, WeekSelected);
    }

    private void SelectWeekColumn(bool week)
    {
        WeekSelected = week;
        UpdateName();
        Invalidate();
    }

    protected override bool IsInputKey(Keys keyData) =>
        keyData is Keys.Left or Keys.Right or Keys.Up or Keys.Down or Keys.Enter or Keys.Space || base.IsInputKey(keyData);

    protected override bool ProcessCmdKey(ref Message msg, Keys keyData)
    {
        if (Focused && keyData is Keys.PageUp or Keys.PageDown) { Shift(keyData == Keys.PageUp ? -1 : 1); return true; }
        return base.ProcessCmdKey(ref msg, keyData);
    }

    protected override void OnKeyDown(KeyEventArgs e)
    {
        switch (e.KeyCode)
        {
            case Keys.Left when WeekSelected: e.Handled = true; break;
            case Keys.Left when SelectedDay.DayOfWeek == DayOfWeek.Monday: SelectWeekColumn(true); e.Handled = true; break;
            case Keys.Left: Step(-1); e.Handled = true; break;
            case Keys.Right when WeekSelected: SelectWeekColumn(false); e.Handled = true; break;
            case Keys.Right: Step(1); e.Handled = true; break;
            case Keys.Up: Step(-7); e.Handled = true; break;
            case Keys.Down: Step(7); e.Handled = true; break;
            case Keys.Enter or Keys.Space when WeekSelected: WeekChosen?.Invoke(this, IsoWeek.Of(SelectedDay)); e.Handled = true; break;
            case Keys.Enter or Keys.Space: DayChosen?.Invoke(this, SelectedDay); e.Handled = true; break;
        }
        base.OnKeyDown(e);
    }

    protected override void OnGotFocus(EventArgs e) { Invalidate(); base.OnGotFocus(e); }
    protected override void OnLostFocus(EventArgs e) { Invalidate(); base.OnLostFocus(e); }

    /// <summary>Značka mostu: malý trojúhelník v pravém horním rohu buňky (mimo kroužek dneška i tečku).</summary>
    internal Point[] BridgeMark(Rectangle cell)
    {
        int size = LogicalToDeviceUnits(5);
        int right = cell.Right - 1, top = cell.Y;
        return [new(right - size, top), new(right, top), new(right, top + size)];
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        Graphics g = e.Graphics;
        g.Clear(BackColor);
        g.SmoothingMode = SmoothingMode.AntiAlias;
        Color accent = KalendarPalette.Accent(_dark);
        var single = TextFormatFlags.NoPrefix | TextFormatFlags.SingleLine | TextFormatFlags.VerticalCenter;
        TextRenderer.DrawText(g, MonthName(Month), _bold, new Rectangle(0, 0, PreviousRect.Left - 4, HeaderRect.Height), _tokens.Text, single | TextFormatFlags.EndEllipsis);
        Chevron(g, PreviousRect, left: true);
        Chevron(g, NextRect, left: false);
        for (int i = 0; i < 7; i++)
        {
            Rectangle column = CellBounds(i);
            var cell = new Rectangle(column.X, LogicalToDeviceUnits(30), column.Width, LogicalToDeviceUnits(20));
            TextRenderer.DrawText(g, WeekDays[i], _small, cell, _tokens.Muted, single | TextFormatFlags.HorizontalCenter);
        }
        DateOnly start = GridStart;
        var radius = new Size(LogicalToDeviceUnits(8), LogicalToDeviceUnits(8));
        for (int row = 0; row < 6; row++)
        {
            IsoWeek week = IsoWeek.Of(start.AddDays(row * 7));
            bool shown = week == ShownWeek;
            if (shown)
            {
                Rectangle band = Rectangle.Union(CellBounds(row * 7), CellBounds(row * 7 + 6));
                band.Inflate(-LogicalToDeviceUnits(1), -LogicalToDeviceUnits(2));
                using var fill = new SolidBrush(KalendarPalette.Selected(_tokens, _dark));
                g.FillRoundedRectangle(fill, band, radius);
            }
            Rectangle weekCell = WeekBounds(row);
            Rectangle weekBox = Rectangle.Inflate(weekCell, -LogicalToDeviceUnits(1), -LogicalToDeviceUnits(2));
            if (_hoverIndex == WeekHover + row)
            {
                using var hover = new SolidBrush(KalendarPalette.Hover(_tokens));
                g.FillRoundedRectangle(hover, weekBox, new Size(LogicalToDeviceUnits(6), LogicalToDeviceUnits(6)));
            }
            if (Focused && WeekSelected && IsoWeek.Of(SelectedDay) == week)
            {
                using var focus = new Pen(_tokens.Text, LogicalToDeviceUnits(1)) { DashStyle = DashStyle.Dot };
                g.DrawRectangle(focus, weekBox);
            }
            // Číslo zobrazeného týdne je výraznější (barva textu), ostatní tlumená.
            TextRenderer.DrawText(g, week.Week.ToString(DateText.Czech), _small, weekCell, shown ? _tokens.Text : _tokens.Muted,
                single | TextFormatFlags.HorizontalCenter);
        }
        for (int i = 0; i < 42; i++)
        {
            DateOnly day = start.AddDays(i);
            Rectangle cell = CellBounds(i);
            bool inMonth = day.Month == Month.Month;
            int size = Math.Min(cell.Width, cell.Height) - LogicalToDeviceUnits(3);
            var circle = new Rectangle(cell.X + (cell.Width - size) / 2, cell.Y + (cell.Height - size) / 2 - LogicalToDeviceUnits(1), size, size);
            if (i == _hoverIndex)
            {
                using var hover = new SolidBrush(KalendarPalette.Hover(_tokens));
                g.FillEllipse(hover, circle);
            }
            if (day == Today)
            {
                using var ring = new Pen(accent, LogicalToDeviceUnits(2));
                g.DrawEllipse(ring, Rectangle.Inflate(circle, -1, -1));
            }
            if (Focused && !WeekSelected && day == SelectedDay)
            {
                using var focus = new Pen(_tokens.Text, LogicalToDeviceUnits(1)) { DashStyle = DashStyle.Dot };
                g.DrawRectangle(focus, Rectangle.Inflate(cell, -LogicalToDeviceUnits(1), -LogicalToDeviceUnits(1)));
            }
            Color ink = inMonth ? _tokens.Text : _tokens.Muted;
            TextRenderer.DrawText(g, day.Day.ToString(DateText.Czech), day == Today ? _bold : _font,
                new Rectangle(cell.X, cell.Y - LogicalToDeviceUnits(2), cell.Width, cell.Height), ink, single | TextFormatFlags.HorizontalCenter);
            if (_marked.Contains(day))
            {
                int dot = LogicalToDeviceUnits(4);
                using var brush = new SolidBrush(accent);
                g.FillEllipse(brush, cell.X + (cell.Width - dot) / 2, cell.Bottom - dot - LogicalToDeviceUnits(1), dot, dot);
            }
            if (CzechCalendar.IsBridge(day))
            {
                using var mark = new SolidBrush(_tokens.Muted);
                g.FillPolygon(mark, BridgeMark(cell));
            }
        }
    }

    private void Chevron(Graphics g, Rectangle box, bool left)
    {
        using var pen = new Pen(_tokens.Muted, LogicalToDeviceUnits(2)) { StartCap = LineCap.Round, EndCap = LineCap.Round, LineJoin = LineJoin.Round };
        int cx = box.X + box.Width / 2, cy = box.Y + box.Height / 2, d = LogicalToDeviceUnits(4);
        g.DrawLines(pen, left
            ? new Point[] { new(cx + d / 2, cy - d), new(cx - d / 2, cy), new(cx + d / 2, cy + d) }
            : new Point[] { new(cx - d / 2, cy - d), new(cx + d / 2, cy), new(cx - d / 2, cy + d) });
    }
}

/// <summary>Poznámka v přehledu sidebaru nebo ve výsledcích hledání: značka, text a datum.</summary>
internal sealed class NoteItem : Control
{
    private bool _hover;
    private ControlTokens _tokens = ControlTokens.Dark;
    private bool _dark = true;
    private Font _small = Control.DefaultFont;

    public NoteItem(CalendarNote note, string dateText, string name)
    {
        Note = note;
        DateLabel = dateText;
        SetStyle(ControlStyles.Selectable | ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint |
            ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true);
        TabStop = true;
        Name = name;
        AccessibleRole = AccessibleRole.ListItem;
        AccessibleName = $"{NoteRules.Label(note.Kind)}: {note.Text}, {dateText}";
        AccessibleDescription = note.IsTimed ? "Enter otevře událost ve formuláři panelu dne." : "Enter otevře týden s poznámkou.";
        Cursor = Cursors.Hand;
        Margin = new(0, 0, 0, 2);
    }

    public CalendarNote Note { get; }
    public string DateLabel { get; }
    public event EventHandler? Activated;
    public event EventHandler<int>? MoveRequested;

    public void ApplyTheme(ControlTokens tokens, bool dark, Font font, Font small)
    {
        _tokens = tokens; _dark = dark; Font = font; _small = small;
        Height = LogicalToDeviceUnits(10) + font.Height + small.Height + LogicalToDeviceUnits(6);
        Invalidate();
    }

    protected override bool IsInputKey(Keys keyData) => keyData is Keys.Up or Keys.Down or Keys.Enter || base.IsInputKey(keyData);

    protected override void OnKeyDown(KeyEventArgs e)
    {
        if (e.KeyCode == Keys.Enter) { Activated?.Invoke(this, EventArgs.Empty); e.Handled = true; }
        else if (e.KeyCode is Keys.Up or Keys.Down) { MoveRequested?.Invoke(this, e.KeyCode == Keys.Down ? 1 : -1); e.Handled = true; }
        base.OnKeyDown(e);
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
        Color parent = Parent?.BackColor ?? _tokens.Panel;
        g.Clear(parent);
        g.SmoothingMode = SmoothingMode.AntiAlias;
        var box = new Rectangle(0, 0, Width - 1, Height - 1);
        var radius = new Size(LogicalToDeviceUnits(6), LogicalToDeviceUnits(6));
        if (Focused || _hover)
        {
            using var fill = new SolidBrush(Focused ? KalendarPalette.Selected(_tokens, _dark) : KalendarPalette.Hover(_tokens));
            g.FillRoundedRectangle(fill, box, radius);
        }
        if (Focused)
        {
            using var pen = new Pen(KalendarPalette.Accent(_dark), LogicalToDeviceUnits(ControlTokens.FocusWidth));
            g.DrawRoundedRectangle(pen, Rectangle.Inflate(box, -1, -1), radius);
        }
        int pad = LogicalToDeviceUnits(8), marker = LogicalToDeviceUnits(10), top = LogicalToDeviceUnits(5);
        KalendarPalette.DrawMarker(g, new RectangleF(pad, top + (Font.Height - marker) / 2f, marker, marker), Note.Kind, _dark);
        int left = pad + marker + LogicalToDeviceUnits(8);
        var flags = TextFormatFlags.NoPrefix | TextFormatFlags.SingleLine | TextFormatFlags.EndEllipsis;
        TextRenderer.DrawText(g, Note.Text, Font, new Rectangle(left, top, Width - left - pad, Font.Height), _tokens.Text, flags);
        TextRenderer.DrawText(g, DateLabel, _small, new Rectangle(left, top + Font.Height + LogicalToDeviceUnits(1), Width - left - pad, _small.Height), _tokens.Muted, flags);
    }
}

/// <summary>Legenda druhů: tvar a barva značky s názvem.</summary>
internal sealed class KindLegend : Control
{
    private ControlTokens _tokens = ControlTokens.Dark;
    private bool _dark = true;

    public KindLegend()
    {
        SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true);
        TabStop = false;
        Name = "KindLegend";
        AccessibleRole = AccessibleRole.Graphic;
        AccessibleName = "Legenda druhů: " + string.Join(", ",
            Enum.GetValues<NoteKind>().Select(k => $"{NoteRules.Label(k)} {KalendarPalette.Shape(k)}"));
    }

    public void ApplyTheme(ControlTokens tokens, bool dark, Font font)
    {
        _tokens = tokens; _dark = dark; Font = font;
        BackColor = tokens.Panel;
        Invalidate();
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        Graphics g = e.Graphics;
        g.Clear(BackColor);
        NoteKind[] kinds = Enum.GetValues<NoteKind>();
        int columns = 2, rows = 2, marker = LogicalToDeviceUnits(10);
        float w = Width / (float)columns, h = Height / (float)rows;
        for (int i = 0; i < kinds.Length; i++)
        {
            float x = i % columns * w, y = i / columns * h;
            KalendarPalette.DrawMarker(g, new RectangleF(x + LogicalToDeviceUnits(2), y + (h - marker) / 2, marker, marker), kinds[i], _dark);
            var text = Rectangle.Round(new RectangleF(x + marker + LogicalToDeviceUnits(8), y, w - marker - LogicalToDeviceUnits(8), h));
            TextRenderer.DrawText(g, NoteRules.Label(kinds[i]), Font, text, _tokens.Muted,
                TextFormatFlags.NoPrefix | TextFormatFlags.SingleLine | TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis);
        }
    }
}
