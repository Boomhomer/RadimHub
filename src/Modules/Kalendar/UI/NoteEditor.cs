using RadimHub.Controls;
using RadimHub.Modules.Kalendar.Data;

namespace RadimHub.Modules.Kalendar.UI;

internal enum EditorMode { New, Edit }

/// <summary>
/// Společný editor poznámek a událostí v panelu dne. Pole Timed označuje režim události
/// včetně celodenního podrežimu. Přepnutí režimu neukládá rozpracovaný koncept.
/// Enter uloží (ve víceřádkových podrobnostech vloží nový řádek), Ctrl+Enter uloží odkudkoli, Esc zruší,
/// Ctrl+T přidá nebo zruší čas, Ctrl+D rozbalí podrobnosti. Ukončení a ukládání řídí pracovní plocha.
/// </summary>
internal sealed class NoteEditor : UserControl
{
    private static readonly NoteKind[] Kinds = [NoteKind.Volno, NoteKind.HomeOffice, NoteKind.Lekar, NoteKind.Jine];
    private readonly Label _title = new() { Name = "EditorTitle" };
    private readonly Label _textLabel = Caption("EditorTextLabel", "Název");
    private readonly Label _dateLabel = Caption("EditorDateLabel", "Datum");
    private readonly Label _kindLabel = Caption("EditorKindLabel", "Druh");
    private readonly Label _toLabel = Caption("EditorToLabel", "do");
    private readonly Label _startLabel = Caption("EditorStartLabel", "Začátek");
    private readonly Label _endLabel = Caption("EditorEndLabel", "Konec");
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
    private (string From, string To, string Start, string End, string Duration, bool AllDay, NoteKind Kind) _initial;
    private (string, string, string, string, string, bool, NoteKind) Schedule =>
        (FromField.Text, ToField.Text, StartField.Text, EndField.Text, DurationField.Text, AllDay, Kind);
    private Font? _titleFont, _smallFont;

    public bool AllDay { get; private set; }
    internal TimeZoneInfo Zone = TimeZoneInfo.Local;
    private readonly FluentButton _allDay = new() { Name = "AllDayToggle" };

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
        DurationField = new FluentTextBox { Name = "EventDuration", AccessibleName = "Délka, například 45, 1:30 nebo 1 h 30 min", PlaceholderText = "1 h", TabIndex = tab++ };
        var quick = new List<FluentButton>();
        foreach (int minutes in TimeText.QuickDurations)
        {
            var button = new FluentButton
            {
                Name = "Quick" + minutes, Text = minutes + " min", AccessibleName = $"Délka {minutes} minut", TabIndex = tab++,
                Margin = Padding.Empty,
            };
            int value = minutes;
            button.Click += (_, _) => { DurationField.Text = TimeText.FormatDuration(value); DurationField.Focus(); DurationField.SelectAll(); };
            quick.Add(button);
        }
        QuickButtons = quick;
        DetailsButton = new FluentButton { Name = "DetailsToggle", Text = "Podrobnosti", TabIndex = tab++, Margin = Padding.Empty };
        DetailField = new FluentTextBox
        {
            Name = "NoteDetail", AccessibleName = $"Podrobnosti, volitelné, nejvýše {CalendarNote.MaxDetailLength} znaků. Enter vloží nový řádek, Ctrl+Enter uloží.",
            Multiline = true, AcceptsReturn = true, WordWrap = true, ScrollBars = ScrollBars.Vertical, TabIndex = tab++, Visible = false,
        };
        TimeButton = new FluentButton { Name = "TimeToggle", Text = "+ Čas", TabIndex = tab++, Margin = Padding.Empty };
        SaveButton = new FluentButton { Name = "EditorSave", Text = "Uložit", AccessibleName = "Uložit (Ctrl+Enter)", Primary = true, TabIndex = tab++, Margin = Padding.Empty };
        CancelButton = new FluentButton { Name = "EditorCancel", Text = "Zrušit", AccessibleName = "Zrušit (Esc)", TabIndex = tab++, Margin = Padding.Empty };
        _title.UseMnemonic = false;
        _title.AutoSize = false;
        Controls.AddRange([_allDay, _title, _textLabel, _dateLabel, _kindLabel, _toLabel, _startLabel, _endLabel, _durationLabel, _hint, _counter,
            TextField, KindField, FromField, ToField, StartField, EndField, DurationField, .. quick, DetailsButton, DetailField, TimeButton, SaveButton, CancelButton]);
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
        _allDay.Click += (_, _) =>
        {
            AllDay = !AllDay;
            if (!AllDay)
            {
                if (_start == null)
                {
                    string endDate = ToField.Text;
                    SetTime(540, 60);
                    ToField.Text = endDate;
                }
                OnEndChanged();
            }
            else { RememberSpan(); SetProblem(null, null); }
            ApplyState();
        };
        StartField.TextChanged += (_, _) => OnStartChanged();
        EndField.TextChanged += (_, _) => OnEndChanged();
        DurationField.TextChanged += (_, _) => OnDurationChanged();
        DetailField.TextChanged += (_, _) => UpdateCounter();
        DetailsButton.Click += (_, _) => ToggleDetails();
        TimeButton.Click += (_, _) => TimeToggleRequested?.Invoke(this, EventArgs.Empty);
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
    public IReadOnlyList<FluentButton> QuickButtons { get; }
    public FluentTextBox DetailField { get; }
    public FluentButton DetailsButton { get; }
    public FluentButton TimeButton { get; }
    public FluentButton SaveButton { get; }
    public FluentButton CancelButton { get; }
    public Label Hint => _hint;
    public Label TitleLabel => _title;

    public EditorMode Mode { get; private set; }
    /// <summary>
    /// Den, ve kterém je editor zobrazený: řádek týdne u poznámky bez času (u vícedenní den, kde byla otevřena),
    /// vybraný den panelu u časované události. Pole data může uživatel změnit; den hostitele se tím nemění.
    /// </summary>
    public DateOnly HostDay { get; private set; }
    public Guid? NoteId { get; private set; }
    public bool Active { get; private set; }
    /// <summary>Druh zvolený ručně se už automaticky nemění.</summary>
    public bool KindManual { get; private set; }
    /// <summary>Časovaná událost: editor patří do panelu dne a ukládá čas (O9).</summary>
    public bool Timed { get; private set; }
    public bool DetailsOpen { get; private set; }
    /// <summary>Pole „od“ je i u nové poznámky vidět, protože koncept prošel formulářem s datem.</summary>
    public bool ShowsFrom => Timed || Mode == EditorMode.Edit || _fromShown;
    private bool _fromShown;
    /// <summary>
    /// Pořadí konceptu: mění se při každém otevření a přesunu mezi hostiteli. Odložená obsluha (například Leave)
    /// porovná hodnotu a nepotvrdí jiný nebo přesunutý koncept.
    /// </summary>
    public int Generation { get; private set; }
    /// <summary>Aktuální problém času (zobrazený v nápovědě), nebo null.</summary>
    public string? TimeProblem => _problem;

    public event EventHandler? Submit;
    public event EventHandler? Cancel;
    /// <summary>Uživatel chce přidat nebo zrušit čas; pracovní plocha přesune editor k druhému hostiteli.</summary>
    public event EventHandler? TimeToggleRequested;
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
    public bool HasContent => Mode == EditorMode.Edit || (Timed && Schedule != _initial) || NoteRules.Clean(TextField.Text).Length > 0 || NoteRules.CleanDetail(DetailField.Text) != null;

    // ---- otevření ------------------------------------------------------------------------------

    public void BeginNew(DateOnly day)
    {
        Reset(EditorMode.New, day, null);
        KindManual = false;
        TextField.Text = ""; Kind = NoteKind.Jine;
        FromField.Text = DateText.Full(day); ToField.Text = "";
        DetailField.Text = "";
        ApplyState();
    }

    /// <summary>Nová časovaná událost ve vybraném dni od <paramref name="start"/> s výchozí délkou 60 min.</summary>
    public void BeginNewTimed(DateOnly day, int start)
    {
        Reset(EditorMode.New, day, null);
        KindManual = false;
        TextField.Text = ""; Kind = NoteKind.Jine;
        FromField.Text = DateText.Full(day); ToField.Text = "";
        DetailField.Text = "";
        Timed = true;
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
        DetailsOpen = note.Detail != null;
        Timed = note.IsTimed || note.AllDay;
        AllDay = note.AllDay;
        if (AllDay) { ToField.Text = DateText.Full(note.To); RememberSpan(); }
        if (note.Time is { } slot) SetTime(slot.StartMinute, slot.DurationMinutes);
        ApplyState();
    }

    private void Reset(EditorMode mode, DateOnly day, Guid? id)
    {
        Mode = mode; HostDay = day; NoteId = id; Active = true;
        Generation++;
        _allDaySpan = 0;
        Timed = AllDay = false; DetailsOpen = false; _fromShown = false;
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

    /// <summary>
    /// Přidá nebo zruší čas. Text, data, druh a podrobnosti zůstávají. Přidání předvyplní začátek (pokud chybí)
    /// a výchozí délku; zrušení časová pole jen skryje, aby je opětovné přidání vrátilo.
    /// </summary>
    public void SetTimed(bool timed, int defaultStart)
    {
        if (Timed == timed) return;
        Timed = timed; AllDay = false;
        if (timed && _start != null) OnEndChanged();
        _fromShown = true;
        if (timed && _start is null && !TimeText.TryParseStart(StartField.Text, out _))
        {
            string endDate = ToField.Text;
            SetTime(defaultStart, _duration ?? TimeText.DefaultDuration);
            if (!string.IsNullOrWhiteSpace(endDate)) ToField.Text = endDate;
        }
        ApplyState();
    }

    public void ToggleDetails()
    {
        DetailsOpen = !DetailsOpen;
        ApplyState();
        if (DetailsOpen) { DetailField.Focus(); DetailField.SelectionStart = DetailField.TextLength; }
        else if (DetailField.Focused || !ContainsFocus) DetailsButton.Focus();
    }

    public void FocusText()
    {
        TextField.Focus();
        TextField.SelectionStart = TextField.TextLength;
    }

    public void FocusStart()
    {
        StartField.Focus();
        StartField.SelectAll();
    }

    public bool ContainsFocusedControl => ContainsFocus;

    public void ClearInvalid()
    {
        foreach (FluentTextBox box in new[] { TextField, FromField, ToField, StartField, EndField, DurationField, DetailField }) box.InvalidInput = false;
    }

    /// <summary>Úplný koncept jako prostý text (nouzová kopie při ukončení): všechny údaje, ne jen název.</summary>
    public string Summary()
    {
        var lines = new List<string> { NoteRules.Clean(TextField.Text) };
        string date = FromField.Text.Trim();
        if (!ShowsFrom) date = DateText.Full(HostDay);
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
        DurationField.InvalidInput = false;
        SetProblem(null, null);
        UpdateHint();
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
        string text = _problem ?? (warning != null ? warning + " · čas zůstane beze změny." : AllDay ? "Poslední den je zahrnut." : Timed
            ? "Konec 24:00 je konec dne. Ctrl+Enter uloží, Esc zruší."
            : "Ctrl+Enter uloží, Esc zruší. Enter v podrobnostech vloží nový řádek.");
        _hint.Text = text;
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
        DetailsButton.AccessibleName = "Podrobnosti (Ctrl+D)" + (DetailsOpen ? ", rozbaleno" : ", sbaleno") + (length > 0 ? ", vyplněno" : "");
    }

    // ---- stav a rozložení -------------------------------------------------------------------------

    /// <summary>Pod formulářem jsou tlačítka Uložit a Zrušit (u události a u rozbalených podrobností).</summary>
    private bool Actions => Timed || DetailsOpen;

    private void ApplyState()
    {
        bool timed = Timed;
        _allDay.Visible = timed;
        _allDay.Text = AllDay ? "✓ Celý den" : "Celý den";
        _dateLabel.Text = "Datum od";
        _toLabel.Text = AllDay ? "Do (včetně)" : "Datum do";
        ToField.Visible = true;
        _toLabel.Visible = timed;
        FromField.Visible = ShowsFrom;
        FromField.AccessibleName = timed ? "Datum" : "Datum od";
        FromField.PlaceholderText = timed ? "datum" : "od";
        TextField.AccessibleName = timed ? "Název události" : "Text poznámky";
        TextField.PlaceholderText = timed ? "Název události" : "Napište poznámku a stiskněte Enter";
        AccessibleName = timed ? (Mode == EditorMode.New ? "Nová událost" : "Úprava události") : "Zápis poznámky";
        _title.Text = Mode == EditorMode.New ? "Nová událost" : "Upravit událost";
        TimeButton.Text = timed ? "Bez času" : "+ Čas";
        TimeButton.AccessibleName = timed ? "Bez času: převést na poznámku bez času (Ctrl+T)" : "Přidat čas: upravit jako událost v panelu dne (Ctrl+T)";
        DetailsButton.Text = (DetailsOpen ? "▾ " : "▸ ") + "Podrobnosti";
        DetailField.Visible = DetailsOpen;
        foreach (Control c in new Control[] { _title, _textLabel, _dateLabel, _kindLabel, _startLabel, _endLabel, _durationLabel, StartField, EndField, DurationField, _hint })
            c.Visible = timed;
        foreach (Control c in new Control[] { _startLabel, _endLabel, _durationLabel, StartField, EndField, DurationField }.Concat(QuickButtons))
            c.Visible = timed && !AllDay;
        _counter.Visible = DetailsOpen;
        SaveButton.Visible = CancelButton.Visible = Actions;
        UpdateCounter();
        UpdateHint();
        ApplyTabOrder(timed);
        Relayout();
    }

    /// <summary>Pořadí tabulátoru podle vizuálního pořadí daného režimu (rychlý zápis v týdnu, nebo formulář události).</summary>
    private void ApplyTabOrder(bool timed)
    {
        IEnumerable<Control> order = timed
            ? [TextField, FromField, KindField, ToField, _allDay, StartField, EndField, DurationField, .. QuickButtons, DetailsButton, DetailField, SaveButton, CancelButton, TimeButton]
            : [TextField, KindField, FromField, ToField, TimeButton, DetailsButton, DetailField, SaveButton, CancelButton, .. QuickButtons, StartField, EndField, DurationField];
        int index = 0;
        foreach (Control control in order) control.TabIndex = index++;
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
        bool dropped = KindField.DroppedDown;
        switch (keyData)
        {
            case Keys.Control | Keys.Enter: Submit?.Invoke(this, EventArgs.Empty); return true;
            case Keys.Control | Keys.T: TimeToggleRequested?.Invoke(this, EventArgs.Empty); return true;
            case Keys.Control | Keys.D: ToggleDetails(); return true;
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
        int h = LogicalToDeviceUnits(ControlTokens.Height), gap = LogicalToDeviceUnits(8), row = LogicalToDeviceUnits(6);
        void Set(Control c, int x, int y, int w, int height) { if (apply) c.SetBounds(x, y, Math.Max(0, w), height); }
        int y = Timed ? ArrangeTimed(width, apply, h, gap, row, Set) : ArrangeQuick(width, apply, h, gap, row, Set);
        if (DetailsOpen)
        {
            int detail = LogicalToDeviceUnits(Timed ? 104 : 92);
            Set(DetailField, 0, y, width, detail);
            y += detail + LogicalToDeviceUnits(2);
            Set(_counter, 0, y, width, LogicalToDeviceUnits(18));
            y += LogicalToDeviceUnits(18) + row;
        }
        if (Actions)
        {
            int button = LogicalToDeviceUnits(96);
            int x = 0;
            Set(SaveButton, x, y, button, h); x += button + gap;
            Set(CancelButton, x, y, button, h); x += button + gap;
            if (Timed)
            {
                int timeWidth = LogicalToDeviceUnits(96);
                Set(TimeButton, Math.Max(x, width - timeWidth), y, timeWidth, h);
            }
            y += h;
        }
        return y;
    }

    /// <summary>Rychlý zápis v řádku dne: text, druh, data a tlačítka času a podrobností; v úzkém řádku se zalomí.</summary>
    private int ArrangeQuick(int width, bool apply, int h, int gap, int row, Action<Control, int, int, int, int> set)
    {
        int kind = LogicalToDeviceUnits(138), date = LogicalToDeviceUnits(ShowsFrom ? 112 : 132);
        int timeButton = LogicalToDeviceUnits(64), detailButton = LogicalToDeviceUnits(116);
        int dates = (ShowsFrom ? date + gap : 0) + date;
        int buttons = timeButton + gap + detailButton;
        int side = kind + gap + dates + gap + buttons;
        if (width - side - gap >= LogicalToDeviceUnits(200))
        {
            int x = Math.Max(40, width - side - gap);
            set(TextField, 0, 0, x, h);
            x += gap;
            PlaceKindDates(x, 0, kind, date, h, gap, set);
            x += kind + gap + dates + gap;
            set(TimeButton, x, 0, timeButton, h);
            set(DetailsButton, x + timeButton + gap, 0, detailButton, h);
            return h + row;
        }
        set(TextField, 0, 0, width, h);
        int y = h + row;
        int count = ShowsFrom ? 2 : 1;
        if (kind + count * (date + gap) > width)
        {
            // Velmi úzký řádek: druh a data se rovnoměrně zúží, aby nic nepřesahovalo.
            kind = Math.Max(LogicalToDeviceUnits(96), (width - count * gap) * 38 / 100);
            date = Math.Max(LogicalToDeviceUnits(72), (width - kind - count * gap) / count);
            dates = (ShowsFrom ? date + gap : 0) + date;
        }
        PlaceKindDates(0, y, kind, date, h, gap, set);
        int fields = kind + gap + dates;
        if (fields + gap + buttons <= width)
        {
            set(TimeButton, fields + gap, y, timeButton, h);
            set(DetailsButton, fields + gap + timeButton + gap, y, detailButton, h);
            return y + h + row;
        }
        y += h + row;
        // Tlačítka v dalším řádku; v nejužším řádku si šířku rozdělí.
        if (buttons > width) { timeButton = Math.Max(LogicalToDeviceUnits(56), (width - gap) * 36 / 100); detailButton = Math.Max(0, width - gap - timeButton); }
        set(TimeButton, 0, y, timeButton, h);
        set(DetailsButton, timeButton + gap, y, detailButton, h);
        return y + h + row;
    }

    private void PlaceKindDates(int x, int y, int kind, int date, int h, int gap, Action<Control, int, int, int, int> set)
    {
        set(KindField, x, y + (h - KindField.Height) / 2, kind, KindField.Height);
        x += kind + gap;
        if (ShowsFrom) { set(FromField, x, y, date, h); x += date + gap; }
        set(ToField, x, y, date, h);
    }

    /// <summary>Formulář časované události v panelu dne: popisky nad poli, řádky se podle šířky zalamují.</summary>
    private int ArrangeTimed(int width, bool apply, int h, int gap, int row, Action<Control, int, int, int, int> set)
    {
        int caption = LogicalToDeviceUnits(18);
        int y = 0;
        set(_title, 0, y, width, LogicalToDeviceUnits(26));
        y += LogicalToDeviceUnits(28);
        set(_textLabel, 0, y, width, caption);
        set(TextField, 0, y + caption, width, h);
        y += caption + h + row;

        var fields = new List<(Control Field, Label? Caption, int Width)>
        {
            (FromField, _dateLabel, LogicalToDeviceUnits(132)),
            (KindField, _kindLabel, LogicalToDeviceUnits(150)),
        };
        fields.Add((ToField, _toLabel, LogicalToDeviceUnits(132)));
        y = Flow(fields, y, width, h, gap, row, caption, set);
        var times = new List<(Control, Label?, int)>
        {
            (StartField, _startLabel, LogicalToDeviceUnits(84)),
            (EndField, _endLabel, LogicalToDeviceUnits(84)),
            (DurationField, _durationLabel, LogicalToDeviceUnits(116)),
        };
        foreach (FluentButton quick in QuickButtons) times.Add((quick, null, LogicalToDeviceUnits(76)));
        if (!AllDay) y = Flow(times, y, width, h, gap, row, caption, set);

        int hintHeight = Math.Max(caption, TextRenderer.MeasureText(_hint.Text, _hint.Font, new Size(Math.Max(40, width), int.MaxValue),
            TextFormatFlags.WordBreak | TextFormatFlags.NoPrefix).Height);
        set(_hint, 0, y, width, hintHeight);
        y += hintHeight + row;
        set(DetailsButton, 0, y, LogicalToDeviceUnits(132), h);
        set(_allDay, LogicalToDeviceUnits(140), y, LogicalToDeviceUnits(116), h);
        y += h + row;
        return y;
    }

    /// <summary>
    /// Pole s popisky zleva doprava; co se nevejde, pokračuje dalším řádkem. Řádek má výšku nejvyššího pole: rozbalovací
    /// pole (výška podle písma) bývá vyšší než textové a nesmí přesáhnout do popisku nad sebou ani do dalšího řádku (CAL-S4).
    /// </summary>
    private static int Flow(List<(Control Field, Label? Caption, int Width)> items, int y, int width, int h, int gap, int row, int caption,
        Action<Control, int, int, int, int> set)
    {
        int cell = Math.Max(h, items.Where(i => i.Field is ComboBox).Select(i => i.Field.Height).DefaultIfEmpty(h).Max());
        int x = 0;
        foreach ((Control field, Label? label, int w) in items)
        {
            int fieldWidth = Math.Min(w, width);
            if (x > 0 && x + fieldWidth > width) { x = 0; y += caption + cell + row; }
            if (label != null) set(label, x, y, fieldWidth, caption);
            int top = y + caption;
            if (field is ComboBox) set(field, x, top + (cell - field.Height) / 2, fieldWidth, field.Height);
            else set(field, x, top + (cell - h) / 2, fieldWidth, h);
            x += fieldWidth + gap;
        }
        return y + caption + cell + row;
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
        _title.ForeColor = tokens.Text;
        SaveButton.ForeColor = KalendarPalette.OnAccent(dark);
        UpdateCounter();
        UpdateHint();
    }

    protected override void OnFontChanged(EventArgs e)
    {
        base.OnFontChanged(e);
        Font? oldTitle = _titleFont, oldSmall = _smallFont;
        _titleFont = new Font(Font.FontFamily, Font.Size + 1.5f, FontStyle.Bold);
        _smallFont = new Font(Font.FontFamily, Math.Max(7f, Font.Size - 1.5f));
        _title.Font = _titleFont;
        foreach (Label label in new[] { _textLabel, _dateLabel, _kindLabel, _toLabel, _startLabel, _endLabel, _durationLabel, _hint, _counter }) label.Font = _smallFont;
        oldTitle?.Dispose(); oldSmall?.Dispose();
        Relayout();
    }

    protected override void Dispose(bool disposing)
    {
        base.Dispose(disposing);
        if (disposing) { _titleFont?.Dispose(); _smallFont?.Dispose(); }
    }
}
