using RadimHub.Controls;
using RadimHub.Modules.Kalendar.Data;

namespace RadimHub.Modules.Kalendar.UI;

/// <summary>Jedna poznámka v řádku dne: značka druhu, text a u vícedenní poznámky rozsah.</summary>
internal sealed class NoteLine : Control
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

    /// <summary>Znovupoužití prvku pro jinou poznámku: vytváření oken je s tisíci poznámek drahé.</summary>
    [System.Diagnostics.CodeAnalysis.MemberNotNull(nameof(Note))]
    public void Assign(CalendarNote note, DateOnly day)
    {
        Note = note;
        Day = day;
        Name = "Note_" + note.Id.ToString("N");
        string range = note.IsMultiDay ? ", " + DateText.NoteRange(note.From, note.To) : "";
        AccessibleName = $"{NoteRules.Label(note.Kind)}: {note.Text}{range}";
        Invalidate();
    }
    public string ToolTipText => NoteRules.Label(Note.Kind) + " (" + KalendarPalette.Shape(Note.Kind) + ")" +
        (Note.IsMultiDay ? " · " + DateText.NoteRange(Note.From, Note.To) : "");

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

    public Color Surface => Focused ? KalendarPalette.Selected(_tokens, _dark) : _hover ? KalendarPalette.Hover(_tokens) : Parent?.BackColor ?? _tokens.Panel;

    protected override void OnPaint(PaintEventArgs e)
    {
        Graphics g = e.Graphics;
        g.Clear(Parent?.BackColor ?? _tokens.Panel);
        g.SmoothingMode = System.Drawing.Drawing2D.SmoothingMode.AntiAlias;
        var box = new Rectangle(0, 0, Width - 1, Height - 1);
        int radius = LogicalToDeviceUnits(6);
        if (Focused || _hover)
        {
            using var fill = new SolidBrush(Surface);
            g.FillRoundedRectangle(fill, box, new Size(radius, radius));
        }
        if (Focused)
        {
            using var pen = new Pen(KalendarPalette.Accent(_dark), LogicalToDeviceUnits(ControlTokens.FocusWidth));
            g.DrawRoundedRectangle(pen, Rectangle.Inflate(box, -1, -1), new Size(radius, radius));
        }
        int pad = LogicalToDeviceUnits(10), marker = LogicalToDeviceUnits(11);
        KalendarPalette.DrawMarker(g, new RectangleF(pad, (Height - marker) / 2f, marker, marker), Note.Kind, _dark);
        int textLeft = pad + marker + LogicalToDeviceUnits(10);
        var flags = TextFormatFlags.SingleLine | TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis | TextFormatFlags.NoPrefix;
        int right = Width - pad;
        if (Note.IsMultiDay)
        {
            string range = DateText.NoteRange(Note.From, Note.To);
            Size size = TextRenderer.MeasureText(g, range, Font, new Size(int.MaxValue, Height), TextFormatFlags.SingleLine | TextFormatFlags.NoPrefix);
            int rangeLeft = Math.Max(textLeft + LogicalToDeviceUnits(60), right - size.Width);
            TextRenderer.DrawText(g, range, Font, Rectangle.FromLTRB(rangeLeft, 0, right, Height), _tokens.Muted, flags | TextFormatFlags.Right);
            right = rangeLeft - LogicalToDeviceUnits(12);
        }
        TextRenderer.DrawText(g, Note.Text, Font, Rectangle.FromLTRB(textLeft, 0, Math.Max(textLeft, right), Height), _tokens.Text, flags);
    }
}

/// <summary>
/// Řádek dne: vlevo název dne, datum a případný svátek, vpravo poznámky a editor.
/// Klik do volného místa vyvolá <see cref="AddRequested"/>. Výška roste s počtem poznámek.
/// </summary>
internal sealed class DayRow : Control
{
    private readonly List<NoteLine> _lines = [];
    private NoteEditor? _editor;
    private Guid? _editorNote;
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

    /// <summary>Místa s textem v souřadnicích řádku: záhlaví dne, poznámky, editor a nápověda pro přidání.</summary>
    public IEnumerable<Rectangle> OccupiedAreas
    {
        get
        {
            yield return new Rectangle(0, 0, HeaderWidth, Height);
            foreach (NoteLine line in _lines) if (line.Visible) yield return line.Bounds;
            if (_editor != null) yield return _editor.Bounds;
            // Nápověda se ukáže až při najetí myší, proto je místo pro ni obsazené stále.
            Rectangle add = AddArea;
            int hint = TextRenderer.MeasureText("+ Přidat poznámku", _font).Width + LogicalToDeviceUnits(10);
            yield return new Rectangle(add.Left, add.Top, hint, Math.Min(LineHeight, Math.Max(0, add.Height)));
        }
    }
    public bool Weekend => CzechCalendar.IsWeekend(Day);
    public event EventHandler? AddRequested;
    private bool _addEnabled = true;
    /// <summary>Při zmrazení kvůli obnově dat den nenabízí ani nevyvolá přidání poznámky.</summary>
    [System.ComponentModel.DesignerSerializationVisibility(System.ComponentModel.DesignerSerializationVisibility.Hidden)]
    public bool AddEnabled
    {
        get => _addEnabled;
        set { if (_addEnabled == value) return; _addEnabled = value; Invalidate(); }
    }
    /// <summary>Nový prvek poznámky: vlastník na něj jednou připojí obsluhu událostí.</summary>
    public event EventHandler<NoteLine>? NoteCreated;
    /// <summary>Prvek dostal poznámku (nový i znovu použitý), například pro aktualizaci tooltipu.</summary>
    public event EventHandler<NoteLine>? NoteBound;
    /// <summary>Prvek se odstraní a uvolní.</summary>
    public event EventHandler<NoteLine>? NoteRemoved;

    public int HeaderWidth => LogicalToDeviceUnits(Width < LogicalToDeviceUnits(640) ? 128 : 168);
    private int LineHeight => LogicalToDeviceUnits(30);
    private int Pad => LogicalToDeviceUnits(10);
    /// <summary>Volné místo pro klik pod poznámkami; víkend je nižší.</summary>
    private int AddHeight => LogicalToDeviceUnits(Weekend ? 14 : 30);
    private int NotesLeft => HeaderWidth + LogicalToDeviceUnits(4);
    private int NotesWidth => Math.Max(LogicalToDeviceUnits(120), Width - NotesLeft - LogicalToDeviceUnits(14));

    public void SetFonts(Font font, Font bold, Font small) { _font = font; _bold = bold; _small = small; }

    public void Bind(DateOnly day, IEnumerable<CalendarNote> notes, bool today, NoteEditor? editor, Guid? editorNote)
    {
        SuspendLayout();
        Day = day; IsToday = today; Holiday = CzechCalendar.HolidayName(day); NameDay = CzechNameDays.Text(day);
        IsBridge = CzechCalendar.IsBridge(day);
        int count = 0;
        foreach (CalendarNote note in notes)
        {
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
        AttachEditor(editor, editorNote);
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

    /// <summary>Vloží editor na místo upravované poznámky nebo za poslední poznámku.</summary>
    public void AttachEditor(NoteEditor? editor, Guid? noteId)
    {
        if (_editor != null && !ReferenceEquals(_editor, editor) && _editor.Parent == this) Controls.Remove(_editor);
        _editor = editor; _editorNote = noteId;
        if (editor != null && editor.Parent != this) { Controls.Add(editor); editor.BringToFront(); }
        foreach (NoteLine line in _lines) line.Visible = editor == null || line.Note.Id != noteId;
        PerformLayout();
        Invalidate();
    }

    public void DetachEditor()
    {
        if (_editor?.Parent == this) Controls.Remove(_editor);
        _editor = null; _editorNote = null;
        foreach (NoteLine line in _lines) line.Visible = true;
        PerformLayout();
        Invalidate();
    }

    public bool HostsEditor => _editor != null;

    private void UpdateAccessibleName()
    {
        string count = _lines.Count switch { 0 => "bez poznámek", 1 => "1 poznámka", < 5 => $"{_lines.Count} poznámky", _ => $"{_lines.Count} poznámek" };
        AccessibleName = $"{DateText.DayName(Day)} {DateText.LongDate(Day)}{(IsToday ? ", dnes" : "")}{DayInfo.Spoken(Day)}, {count}";
        AccessibleDescription = "Enter přidá poznámku, šipky přecházejí mezi dny a poznámkami.";
    }

    public int PreferredHeightFor(int width)
    {
        int headerWidth = LogicalToDeviceUnits(width < LogicalToDeviceUnits(640) ? 128 : 168);
        int notesWidth = Math.Max(LogicalToDeviceUnits(120), width - headerWidth - LogicalToDeviceUnits(18));
        int visible = _lines.Count(l => _editor == null || l.Note.Id != _editorNote);
        int content = Pad + visible * LineHeight + (_editor != null ? _editor.HeightFor(notesWidth) + LogicalToDeviceUnits(4) : 0) + AddHeight + Pad;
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
        bool editorPlaced = false;
        foreach (NoteLine line in _lines)
        {
            if (_editor != null && line.Note.Id == _editorNote)
            {
                y = PlaceEditor(x, y);
                editorPlaced = true;
                continue;
            }
            line.SetBounds(x, y, NotesWidth, LineHeight);
            y += LineHeight;
        }
        if (_editor != null && !editorPlaced) PlaceEditor(x, y);
    }

    private int PlaceEditor(int x, int y)
    {
        int height = _editor!.HeightFor(NotesWidth);
        _editor.SetBounds(x, y + LogicalToDeviceUnits(2), NotesWidth, height);
        return y + height + LogicalToDeviceUnits(4);
    }

    /// <summary>Volné místo pro nový zápis (pod poznámkami).</summary>
    public Rectangle AddArea
    {
        get
        {
            int bottom = _lines.Where(l => l.Visible).Select(l => l.Bottom).DefaultIfEmpty(Pad).Max();
            if (_editor != null) bottom = Math.Max(bottom, _editor.Bottom);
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
        if (e.Button == MouseButtons.Left && _addEnabled) AddRequested?.Invoke(this, EventArgs.Empty);
    }

    public void ApplyTheme(ControlTokens tokens, bool dark)
    {
        _tokens = tokens; _dark = dark;
        BackColor = Weekend ? tokens.Canvas : tokens.Panel;
        ForeColor = tokens.Text;
        foreach (NoteLine line in _lines) line.ApplyTheme(tokens, dark, _font);
        Invalidate();
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        Graphics g = e.Graphics;
        BackColor = Weekend ? _tokens.Canvas : _tokens.Panel;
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
        if ((_hover || Focused) && _addEnabled && _editor == null && add.Height >= LogicalToDeviceUnits(20))
        {
            var hint = new Rectangle(add.Left + LogicalToDeviceUnits(10), add.Top, add.Width, Math.Min(LineHeight, add.Height));
            TextRenderer.DrawText(g, "+ Přidat poznámku", _font, hint, _tokens.Muted,
                TextFormatFlags.NoPrefix | TextFormatFlags.VerticalCenter | TextFormatFlags.SingleLine);
        }
        using (var line = new Pen(_tokens.Border))
            g.DrawLine(line, 0, Height - 1, Width, Height - 1);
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
