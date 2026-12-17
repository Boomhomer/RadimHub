using RadimHub.Controls;
using RadimHub.Modules.Kalendar.Data;

namespace RadimHub.Modules.Kalendar.UI;

internal enum EditorMode { New, Edit }
internal enum RecordMode { Event, AllDay, Note }

/// <summary>
/// Společný editor poznámek a událostí v panelu dne. Pole Timed označuje režim události
/// včetně celodenního podrežimu. Přepnutí režimu neukládá rozpracovaný koncept.
/// Enter uloží (ve víceřádkových podrobnostech vloží nový řádek), Ctrl+Enter uloží odkudkoli, Esc zruší,
/// Ctrl+T vybere typ, Ctrl+D přejde na podrobnosti. Ukončení a ukládání řídí pracovní plocha.
/// </summary>
internal sealed class NoteEditor : UserControl
{
    private static readonly NoteKind[] Kinds = [NoteKind.Volno, NoteKind.HomeOffice, NoteKind.Lekar, NoteKind.Jine];
    private readonly Label _modeLabel = Caption("EditorModeLabel", "Typ záznamu");
    private readonly Label _detailLabel = Caption("EditorDetailLabel", "Podrobnosti");
    private readonly Label _textLabel = Caption("EditorTextLabel", "Název");
    private readonly Label _dateLabel = Caption("EditorDateLabel", "Datum");
    private readonly Label _kindLabel = Caption("EditorKindLabel", "Druh");
    private readonly Label _toLabel = Caption("EditorToLabel", "do");
    private readonly Label _durationLabel = Caption("EditorDurationLabel", "Délka");
    private readonly Label _hint = new() { Name = "EditorHint", UseMnemonic = false, AutoSize = false };
    private readonly Label _counter = new() { Name = "DetailCounter", UseMnemonic = false, AutoSize = false, TextAlign = ContentAlignment.MiddleRight };
    private ControlTokens _tokens = ControlTokens.Dark;
    private bool _dark = true;
    private bool _settingKind, _syncing;
    private int? _start, _duration;
    private string? _problem;
    private Control? _problemField;
    private int _arrangedHeight = -1;
    private int _allDaySpan;
    private (string From, string To, string Start, string End, string Duration, RecordMode Type, NoteKind Kind) _initial;
    private (string, string, string, string, string, RecordMode, NoteKind) Schedule =>
        (FromField.Text, ToField.Text, StartField.Text, EndField.Text, DurationField.Text, RecordType, Kind);
    private Font? _smallFont;
    private (string From, string To)? _timedDates;

    public bool AllDay => RecordType == RecordMode.AllDay;
    internal TimeZoneInfo Zone = TimeZoneInfo.Local;
    internal ContextMenuStrip DurationMenu { get; } = new() { ShowImageMargin = false };
    internal FluentButton DurationChoices { get; } = new()
    {
        Name = "DurationChoices", Text = "▾", AccessibleName = "Předvolby délky (Alt+šipka dolů)",
    };

    public FluentComboBox TypeField { get; } = new()
    {
        Name = "RecordType", AccessibleName = "Typ záznamu", DropDownStyle = ComboBoxStyle.DropDownList,
    };

    public NoteEditor()
    {
        Name = "NoteEditor";
        AccessibleName = "Zápis poznámky";
        AccessibleRole = AccessibleRole.Grouping;
        Margin = Padding.Empty;
        int tab = 0;
        TextField = new FluentTextBox
        {
            Name = "NoteText", AccessibleName = "Text poznámky", MaxLength = CalendarNote.MaxTextLength,
            PlaceholderText = "Napište poznámku a stiskněte Enter", TabIndex = tab++,
        };
        KindField = new FluentComboBox
        {
            Name = "NoteKind", AccessibleName = "Druh poznámky", DropDownStyle = ComboBoxStyle.DropDownList, TabIndex = tab++,
        };
        foreach (NoteKind kind in Kinds) KindField.Items.Add(NoteRules.Label(kind));
        FromField = new FluentTextBox { Name = "NoteFrom", AccessibleName = "Datum od", PlaceholderText = "od", TabIndex = tab++ };
        ToField = new FluentTextBox { Name = "NoteTo", AccessibleName = "Datum do, volitelné", PlaceholderText = "do (volitelné)", TabIndex = tab++ };
        StartField = new FluentTextBox { Name = "EventStart", AccessibleName = "Začátek, například 9:30", PlaceholderText = "9:30", TabIndex = tab++ };
        EndField = new FluentTextBox { Name = "EventEnd", AccessibleName = "Konec, například 10:30; 24:00 je konec dne", PlaceholderText = "10:30", TabIndex = tab++ };
        DurationField = new FluentTextBox
        {
            Name = "EventDuration", AccessibleName = "Délka v minutách, například 45 nebo 1 h 30 min",
            TabIndex = tab++,
        };
        foreach (int minutes in TimeText.QuickDurations)
        {
            var item = new ToolStripMenuItem($"{minutes} min");
            item.Click += (_, _) =>
            {
                DurationField.Text = TimeText.FormatDuration(minutes);
                DurationField.Focus();
            };
            DurationMenu.Items.Add(item);
        }
        DurationChoices.Click += (_, _) => ShowDurationChoices();
        TypeField.Items.AddRange(["Událost", "Celodenní událost", "Poznámka"]);
        DetailField = new FluentTextBox
        {
            Name = "NoteDetail", AccessibleName = $"Podrobnosti, volitelné, nejvýše {CalendarNote.MaxDetailLength} znaků. Enter vloží nový řádek, Ctrl+Enter uloží.",
            Multiline = true, AcceptsReturn = true, WordWrap = true, ScrollBars = ScrollBars.None, TabIndex = tab++, Visible = false,
        };
        SaveButton = new FluentButton { Name = "EditorSave", Text = "Uložit", AccessibleName = "Uložit (Ctrl+Enter)", Primary = true, TabIndex = tab++, Margin = Padding.Empty };
        CancelButton = new FluentButton { Name = "EditorCancel", Text = "Zrušit", AccessibleName = "Zrušit (Esc)", TabIndex = tab++, Margin = Padding.Empty };
        Controls.AddRange([_modeLabel, _detailLabel, _textLabel, _dateLabel, _kindLabel, _toLabel, _durationLabel, _hint, _counter,
            TypeField, TextField, KindField, FromField, ToField, StartField, EndField, DurationField, DurationChoices, DetailField, SaveButton, CancelButton]);
        TypeField.SelectedIndexChanged += (_, _) =>
        {
            if (!_syncing && TypeField.SelectedIndex >= 0) SetRecordType((RecordMode)TypeField.SelectedIndex);
        };
        TextField.TextChanged += (_, _) => DetectKind();
        KindField.SelectionChangeCommitted += (_, _) => KindManual = true;
        foreach (FluentTextBox box in new[] { TextField, FromField, ToField }) box.TextChanged += (_, _) => box.InvalidInput = false;
        FromField.TextChanged += (_, _) =>
        {
            if (_syncing || !Timed) return;
            if (!AllDay) UpdateEnd();
            else if (DateText.TryParse(FromField.Text, HostDay, out var date) &&
                     date.DayNumber + _allDaySpan <= DateOnly.MaxValue.DayNumber)
                ToField.Text = DateText.Full(date.AddDays(_allDaySpan));
        };
        ToField.TextChanged += (_, _) => { if (AllDay) RememberSpan(); else OnEndChanged(); };
        StartField.TextChanged += (_, _) => OnStartChanged();
        EndField.TextChanged += (_, _) => OnEndChanged();
        DurationField.TextChanged += (_, _) => OnDurationChanged();
        DetailField.TextChanged += (_, _) => UpdateCounter();
        SaveButton.Click += (_, _) => Submit?.Invoke(this, EventArgs.Empty);
        CancelButton.Click += (_, _) => Cancel?.Invoke(this, EventArgs.Empty);
        Kind = NoteKind.Jine;
        ApplyState();
    }

    private static Label Caption(string name, string text) => new() { Name = name, Text = text, UseMnemonic = false, AutoSize = false };

    public FluentTextBox TextField { get; }
    public FluentComboBox KindField { get; }
    public FluentTextBox FromField { get; }
    public FluentTextBox ToField { get; }
    public FluentTextBox StartField { get; }
    public FluentTextBox EndField { get; }
    public FluentTextBox DurationField { get; }
    public FluentTextBox DetailField { get; }
    public FluentButton SaveButton { get; }
    public FluentButton CancelButton { get; }
    public Label Hint => _hint;

    public EditorMode Mode { get; private set; }
    /// <summary>
    /// Vybraný den, ve kterém byl editor otevřen. Změny data ve formuláři den hostitele nemění.
    /// </summary>
    public DateOnly HostDay { get; private set; }
    public Guid? NoteId { get; private set; }
    public bool Active { get; private set; }
    /// <summary>Druh zvolený ručně se už automaticky nemění.</summary>
    public bool KindManual { get; private set; }
    public RecordMode RecordType { get; private set; }
    public bool Timed => RecordType != RecordMode.Note;
    /// <summary>
    /// Pořadí konceptu: mění se při každém otevření a přesunu mezi hostiteli. Odložená obsluha (například Leave)
    /// porovná hodnotu a nepotvrdí jiný nebo přesunutý koncept.
    /// </summary>
    public int Generation { get; private set; }
    /// <summary>Aktuální problém času (zobrazený v nápovědě), nebo null.</summary>
    public string? TimeProblem => _problem;

    public event EventHandler? Submit;
    public event EventHandler? Cancel;
    /// <summary>Změnila se potřebná výška (podrobnosti, čas, pole „do“, nápověda); hostitel přepočítá rozložení.</summary>
    public event EventHandler? HeightChanged;

    [System.ComponentModel.DesignerSerializationVisibility(System.ComponentModel.DesignerSerializationVisibility.Hidden)]
    public NoteKind Kind
    {
        get => KindField.SelectedIndex >= 0 ? Kinds[KindField.SelectedIndex] : NoteKind.Jine;
        set { _settingKind = true; KindField.SelectedIndex = Array.IndexOf(Kinds, value); _settingKind = false; }
    }

    public string Draft => TextField.Text;
    public string DetailText => DetailField.Text;
    /// <summary>Koncept má obsah, který nesmí zmizet: text nebo podrobnosti (samotný předvyplněný čas není obsah).</summary>
    public bool HasContent => Mode == EditorMode.Edit || Schedule != _initial || NoteRules.Clean(TextField.Text).Length > 0 || NoteRules.CleanDetail(DetailField.Text) != null;

    // ---- otevření ------------------------------------------------------------------------------

    public void BeginNew(DateOnly day)
    {
        Reset(EditorMode.New, day, null);
        KindManual = false;
        TextField.Text = ""; Kind = NoteKind.Jine;
        FromField.Text = DateText.Full(day); ToField.Text = "";
        DetailField.Text = "";
        SetRecordType(RecordMode.Note);
        _initial = Schedule;
    }

    /// <summary>Nová časovaná událost ve vybraném dni od <paramref name="start"/> s výchozí délkou 60 min.</summary>
    public void BeginNewTimed(DateOnly day, int start)
    {
        Reset(EditorMode.New, day, null);
        KindManual = false;
        TextField.Text = ""; Kind = NoteKind.Jine;
        FromField.Text = DateText.Full(day); ToField.Text = "";
        DetailField.Text = "";
        SetRecordType(RecordMode.Event);
        SetTime(start, TimeText.DefaultDuration);
        _initial = Schedule;
        ApplyState();
    }

    public void BeginEdit(CalendarNote note, DateOnly hostDay)
    {
        Reset(EditorMode.Edit, hostDay, note.Id);
        KindManual = true;
        TextField.Text = note.Text; Kind = note.Kind;
        FromField.Text = DateText.Full(note.From);
        ToField.Text = note.IsMultiDay ? DateText.Full(note.To) : "";
        DetailField.Text = note.Detail?.Replace("\n", Environment.NewLine) ?? "";
        SetRecordType(note.AllDay ? RecordMode.AllDay : note.IsTimed ? RecordMode.Event : RecordMode.Note);
        if (AllDay) { ToField.Text = DateText.Full(note.To); RememberSpan(); }
        if (note.Time is { } slot) SetTime(slot.StartMinute, slot.DurationMinutes);
        ApplyState();
    }

    private void Reset(EditorMode mode, DateOnly day, Guid? id)
    {
        Mode = mode; HostDay = day; NoteId = id; Active = true;
        Generation++;
        _allDaySpan = 0;
        _timedDates = null;
        RecordType = RecordMode.Note;
        _syncing = true;
        StartField.Text = EndField.Text = DurationField.Text = "";
        _syncing = false;
        _start = null; _duration = null;
        SetProblem(null, null);
        ClearInvalid();
    }

    /// <summary>Připraví další zápis do stejného dne po uložení Enterem.</summary>
    public void Continue() => BeginNew(HostDay);

    public void End() { Active = false; NoteId = null; Generation++; }

    /// <summary>Přesun mezi hostiteli: odložené události předchozího umístění už koncept nepotvrdí.</summary>
    public void Moved() => Generation++;

    public void SetRecordType(RecordMode type)
    {
        if (RecordType == RecordMode.Event && type != RecordMode.Event)
            _timedDates = (FromField.Text, ToField.Text);
        RecordType = type;
        Generation++;
        _syncing = true;
        TypeField.SelectedIndex = (int)type;
        _syncing = false;
        SetProblem(null, null);
        if (type == RecordMode.AllDay)
        {
            if (string.IsNullOrWhiteSpace(ToField.Text)) ToField.Text = FromField.Text;
            RememberSpan();
        }
        else if (type == RecordMode.Event)
        {
            if (StartField.Text.Length == 0)
            {
                string endDate = ToField.Text;
                SetTime(540, TimeText.DefaultDuration);
                if (!string.IsNullOrWhiteSpace(endDate)) ToField.Text = endDate;
            }
            else if (_timedDates != (FromField.Text, ToField.Text)) OnEndChanged();
        }
        ApplyState();
    }

    public void FocusDetails()
    {
        DetailField.Focus();
        DetailField.SelectionStart = DetailField.TextLength;
    }

    public void FocusText()
    {
        TextField.Focus();
        TextField.SelectionStart = TextField.TextLength;
    }

    public void ClearInvalid()
    {
        foreach (FluentTextBox box in new[] { TextField, FromField, ToField, StartField, EndField, DurationField, DetailField }) box.InvalidInput = false;
    }

    /// <summary>Úplný koncept jako prostý text (nouzová kopie při ukončení): všechny údaje, ne jen název.</summary>
    public string Summary()
    {
        var lines = new List<string> { NoteRules.Clean(TextField.Text) };
        string date = FromField.Text.Trim();
        if (ToField.Text.Trim().Length > 0) date += " – " + ToField.Text.Trim();
        lines.Add("Datum: " + date);
        if (AllDay) lines.Add("Celý den");
        else if (Timed) lines.Add($"Čas: {StartField.Text.Trim()}–{EndField.Text.Trim()} ({DurationField.Text.Trim()})");
        lines.Add("Druh: " + NoteRules.Label(Kind));
        if (NoteRules.CleanDetail(DetailField.Text) is { } detail) lines.Add("Podrobnosti:" + Environment.NewLine + detail.Replace("\n", Environment.NewLine));
        return string.Join(Environment.NewLine, lines);
    }

    // ---- čas ---------------------------------------------------------------------------------

    private void SetTime(int start, int duration)
    {
        _syncing = true;
        _start = start; _duration = duration;
        StartField.Text = TimeText.Format(start);
        DurationField.Text = TimeText.FormatDuration(duration);
        _syncing = false;
        UpdateEnd();
    }

    private void UpdateEnd()
    {
        if (_start is not int start || _duration is not int duration || !DateText.TryParse(FromField.Text, HostDay, out var from)) return;
        int offset = (start + duration - 1) / 1440;
        if (offset >= CalendarNote.MaxDays || from.DayNumber + offset > DateOnly.MaxValue.DayNumber)
        {
            SetProblem("Rozsah překračuje povolené datum nebo 366 dní.", DurationField);
            return;
        }
        _syncing = true;
        ToField.Text = DateText.Full(from.AddDays(offset));
        EndField.Text = TimeText.FormatEnd(start + duration);
        _syncing = false;
        EndField.InvalidInput = false;
        SetProblem(null, null);
        UpdateHint();
    }

    private void OnStartChanged()
    {
        if (_syncing) return;
        StartField.InvalidInput = false;
        // Neúplný vstup („1“ cestou k „13:00“) se nehodnotí jako chyba a nic nepřepíše; platný začátek zachová délku.
        if (!TimeText.TryParseStart(StartField.Text, out int start)) { _start = null; return; }
        _start = start;
        UpdateEnd();
    }

    private void RememberSpan()
    {
        if (DateText.TryParse(FromField.Text, HostDay, out var start) &&
            DateText.TryParse(ToField.Text, start, out var end) && end >= start)
            _allDaySpan = end.DayNumber - start.DayNumber;
    }

    private void OnEndChanged()
    {
        if (_syncing) return;
        EndField.InvalidInput = false;
        if (_start is not int start || !TimeText.TryParseEnd(EndField.Text, out int end)) { ClearProblemOf(EndField); return; }
        if (!Timed || AllDay || !DateText.TryParse(FromField.Text, HostDay, out var from) ||
            !DateText.TryParse(ToField.Text, from, out var to)) return;
        if (!TimeText.Range(from, to, start, end, out TimeSlot slot))
        {
            SetProblem(from == to && start == 0 && end == 0 ? TimeText.AmbiguousDay : TimeText.EndBeforeStart, EndField);
            return;
        }
        _duration = slot.DurationMinutes;
        _syncing = true;
        DurationField.Text = TimeText.FormatDuration(slot.DurationMinutes);
        _syncing = false;
        SetProblem(null, null);
        UpdateHint();
    }

    private void ShowDurationChoices()
    {
        DurationMenu.Show(DurationField, new Point(0, DurationField.Height));
    }

    private void OnDurationChanged()
    {
        if (_syncing) return;
        DurationField.InvalidInput = false;
        if (!TimeText.TryParseDuration(DurationField.Text, out int duration, CalendarNote.MaxDays * 1440)) return;
        _duration = duration;
        UpdateEnd();
    }

    private void ClearProblemOf(Control field)
    {
        if (ReferenceEquals(_problemField, field)) SetProblem(null, null);
    }

    /// <summary>Zobrazí problém v nápovědě formuláře (role Alert) a zvýrazní pole; nic nemaže ani neukládá.</summary>
    public void SetProblem(string? problem, Control? field)
    {
        if (_problem == problem && ReferenceEquals(_problemField, field)) return;
        _problem = problem;
        _problemField = field;
        UpdateHint();
    }

    private void UpdateHint()
    {
        string? warning = Timed && !AllDay && _start is int s && _duration is int d &&
            DateText.TryParse(FromField.Text, HostDay, out var date) ? TimeText.Warning(date, new(s, d), Zone) : null;
        string text = _problem ?? (warning != null ? warning + " · čas zůstane beze změny." : "");
        _hint.Text = text;
        _hint.Visible = text.Length > 0;
        _hint.ForeColor = _problem != null ? _tokens.Error : _tokens.Muted;
        _hint.AccessibleRole = _problem != null ? AccessibleRole.Alert : AccessibleRole.StaticText;
        _hint.AccessibleName = text;
        Relayout();
    }

    private void UpdateCounter()
    {
        int length = NoteRules.CleanDetail(DetailField.Text)?.Length ?? 0;
        bool over = length > CalendarNote.MaxDetailLength;
        _counter.Text = length.ToString("#,0", DateText.Czech) + " / " + CalendarNote.MaxDetailLength.ToString("#,0", DateText.Czech) + " znaků" +
            (over ? " – zkraťte podrobnosti" : "");
        _counter.ForeColor = over ? _tokens.Error : _tokens.Muted;
        _counter.Visible = over;
        Relayout();
    }

    private void ApplyState()
    {
        bool clock = RecordType == RecordMode.Event;
        _dateLabel.Text = Timed ? "Začátek" : "Datum od";
        _toLabel.Text = AllDay ? "Konec včetně" : Timed ? "Konec" : "Datum do (volitelné)";
        _textLabel.Text = Timed ? "Název" : "Text poznámky";
        TextField.AccessibleName = _textLabel.Text;
        TextField.PlaceholderText = Timed ? "Název události" : "Text poznámky";
        FromField.AccessibleName = Timed ? "Datum začátku" : "Datum od";
        ToField.AccessibleName = _toLabel.Text + (clock ? " – datum" : "");
        foreach (Control control in new Control[] { StartField, EndField, DurationField, DurationChoices, _durationLabel })
            control.Visible = clock;
        DetailField.Visible = true;
        AccessibleName = Mode == EditorMode.New ? "Nový záznam" : "Úprava záznamu";
        Control[] order = [TypeField, TextField, FromField, StartField, ToField, EndField, DurationField, DurationChoices,
            KindField, DetailField, SaveButton, CancelButton];
        for (int i = 0; i < order.Length; i++) order[i].TabIndex = i;
        UpdateCounter();
        UpdateHint();
    }

    private void Relayout()
    {
        PerformLayout();
        int height = HeightFor(Width > 0 ? Width : LogicalToDeviceUnits(400));
        if (height != _arrangedHeight) { _arrangedHeight = height; HeightChanged?.Invoke(this, EventArgs.Empty); }
    }

    private void DetectKind()
    {
        if (_settingKind || !Active || Mode != EditorMode.New || KindManual) return;
        Kind = KindDetector.Detect(TextField.Text) ?? NoteKind.Jine;
    }

    protected override bool ProcessCmdKey(ref Message msg, Keys keyData)
    {
        bool dropped = KindField.DroppedDown || TypeField.DroppedDown;
        switch (keyData)
        {
            case Keys.Alt | Keys.Down when DurationField.Focused: ShowDurationChoices(); return true;
            case Keys.Control | Keys.Enter when !dropped: Submit?.Invoke(this, EventArgs.Empty); return true;
            case Keys.Control | Keys.T when !dropped: TypeField.Focus(); TypeField.DroppedDown = true; return true;
            case Keys.Control | Keys.D: FocusDetails(); return true;
            // Enter ve víceřádkových podrobnostech vloží řádek; na tlačítku ho zpracuje tlačítko.
            case Keys.Enter when !dropped && !DetailField.Focused && ActiveControl is not Button:
                Submit?.Invoke(this, EventArgs.Empty); return true;
            case Keys.Escape when !dropped: Cancel?.Invoke(this, EventArgs.Empty); return true;
        }
        return base.ProcessCmdKey(ref msg, keyData);
    }

    /// <summary>Výška editoru pro danou šířku (stejný výpočet jako rozložení).</summary>
    public int HeightFor(int width) => Arrange(width, apply: false);

    protected override void OnLayout(LayoutEventArgs e)
    {
        base.OnLayout(e);
        Arrange(Width, apply: true);
    }

    private int Arrange(int width, bool apply)
    {
        int gap = LogicalToDeviceUnits(7), caption = LogicalToDeviceUnits(18);
        int height = Math.Max(LogicalToDeviceUnits(ControlTokens.Height),
            Math.Max(TypeField.Height, KindField.Height));
        int row = caption + height + gap;
        bool clock = RecordType == RecordMode.Event;
        int y = 0;

        void Set(Control control, int x, int top, int w, int h)
        {
            if (apply) control.SetBounds(x, top, Math.Max(0, w), h);
        }

        void Field(Label label, Control field, int x, int top, int w)
        {
            Set(label, x, top, w, caption);
            int fieldHeight = field is ComboBox ? field.Height : height;
            Set(field, x, top + caption + (height - fieldHeight) / 2, w, fieldHeight);
        }

        int typeWidth = Math.Min(width, LogicalToDeviceUnits(188));
        Field(_modeLabel, TypeField, 0, y, typeWidth);
        if (width >= LogicalToDeviceUnits(370))
            Field(_textLabel, TextField, typeWidth + gap, y, width - typeWidth - gap);
        else
        {
            y += row;
            Field(_textLabel, TextField, 0, y, width);
        }
        y += row;

        int half = Math.Max(0, (width - gap) / 2);
        bool stack = clock && width < LogicalToDeviceUnits(394);
        int dateGroup = stack ? width : half;
        void Dates(Label label, Control date, Control time, int x)
        {
            int clockWidth = clock ? LogicalToDeviceUnits(74) : 0;
            Field(label, date, x, y, dateGroup - (clock ? clockWidth + gap : 0));
            if (clock) Set(time, x + dateGroup - clockWidth, y + caption, clockWidth, height);
        }
        Dates(_dateLabel, FromField, StartField, 0);
        if (stack) y += row;
        Dates(_toLabel, ToField, EndField, stack ? 0 : half + gap);
        y += row;

        if (clock)
        {
            int arrow = LogicalToDeviceUnits(36);
            int lengthWidth = Math.Min(half, LogicalToDeviceUnits(218));
            Field(_durationLabel, DurationField, 0, y, lengthWidth - arrow - LogicalToDeviceUnits(2));
            Set(DurationChoices, lengthWidth - arrow, y + caption, arrow, height);
        }
        Field(_kindLabel, KindField, clock ? half + gap : 0, y, half);
        y += row;

        Set(_detailLabel, 0, y, half, caption);
        Set(_counter, half, y, width - half, caption);
        int detailHeight = LogicalToDeviceUnits(52);
        Set(DetailField, 0, y + caption, width, detailHeight);
        y += caption + detailHeight + gap;

        if (_hint.Text.Length > 0)
        {
            int hintHeight = TextRenderer.MeasureText(_hint.Text, _hint.Font, new Size(Math.Max(40, width), int.MaxValue),
                TextFormatFlags.WordBreak | TextFormatFlags.NoPrefix).Height;
            Set(_hint, 0, y, width, hintHeight);
            y += hintHeight + gap;
        }
        int button = Math.Min(LogicalToDeviceUnits(100), half);
        Set(SaveButton, width - 2 * button - gap, y, button, height);
        Set(CancelButton, width - button, y, button, height);
        return y + height;
    }

    public void ApplyTheme(ControlTokens tokens, bool dark)
    {
        _tokens = tokens; _dark = dark;
        BackColor = tokens.Panel;
        Color accent = KalendarPalette.Accent(dark);
        foreach (Control field in Controls)
        {
            field.BackColor = tokens.Panel;
            field.ForeColor = field is Label ? tokens.Muted : tokens.Text;
            if (field is IAccentControl accentControl) accentControl.Accent = accent;
            field.Invalidate();
        }
        DurationMenu.BackColor = tokens.Panel;
        DurationMenu.ForeColor = tokens.Text;
        foreach (ToolStripItem item in DurationMenu.Items)
        {
            item.BackColor = tokens.Panel;
            item.ForeColor = tokens.Text;
        }
        SaveButton.ForeColor = KalendarPalette.OnAccent(dark);
        UpdateCounter();
        UpdateHint();
    }

    protected override void OnFontChanged(EventArgs e)
    {
        base.OnFontChanged(e);
        Font? oldSmall = _smallFont;
        _smallFont = new Font(Font.FontFamily, Math.Max(7f, Font.Size - 1.5f));
        foreach (Label label in new[] { _modeLabel, _detailLabel, _textLabel, _dateLabel, _kindLabel, _toLabel, _durationLabel, _hint, _counter }) label.Font = _smallFont;
        oldSmall?.Dispose();
        Relayout();
    }

    protected override void Dispose(bool disposing)
    {
        base.Dispose(disposing);
        if (disposing)
        {
            _smallFont?.Dispose();
            DurationMenu.Dispose();
        }
    }
}
