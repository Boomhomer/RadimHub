using System.Runtime.InteropServices;
using RadimHub.Contracts;
using RadimHub.Controls;
using RadimHub.Modules.Kalendar.Data;

namespace RadimHub.Modules.Kalendar.UI;

/// <summary>
/// Pracovní plocha Kalendáře: sidebar, záhlaví týdne a rozdělená plocha (RH-077 CAL-S2) se sedmi řádky dní
/// s rychlým zápisem vlevo a panelem vybraného dne s časovou osou vpravo. V úzkém okně jeden panel
/// s přepínačem Týden | Den.
/// Každá změna se ukládá okamžitě přes <see cref="CalendarBook"/>; při chybě zůstává
/// rozepsaný text v editoru a přechod jinam se neprovede.
/// </summary>
internal sealed class KalendarWorkspace : UserControl
{
    private readonly CalendarBook _book;
    private readonly TimeProvider _time;
    private readonly Func<string, string, bool> _offerCopy;
    private readonly Font _font = new("Segoe UI", 10f);
    private readonly Font _bold = new("Segoe UI", 10.5f, FontStyle.Bold);
    private readonly Font _small = new("Segoe UI", 8.5f);
    private readonly Font _titleFont = new("Segoe UI", 16f, FontStyle.Bold);
    private readonly Font _subFont = new("Segoe UI", 10f);
    private readonly DayRow[] _rows = new DayRow[7];
    private readonly NoteEditor _editor = new();
    private readonly DaysPanel _days = new();
    private readonly WeekBarStrip _weekBars;
    private readonly WorkspaceBackdrop _backdrop;
    private readonly ModuleSidebar _sidebar;
    private readonly TableLayoutPanel _header = new();
    private readonly Label _weekTitle = new();
    private readonly Label _weekRange = new();
    private readonly FluentButton _previous = new();
    private readonly FluentButton _todayButton = new();
    private readonly FluentButton _next = new();
    private readonly TableLayoutPanel _modeSwitch = new();
    private readonly FluentButton _modeWeek = new();
    private readonly FluentButton _modeMonth = new();
    private readonly FluentButton _copyWeek = new();
    private readonly MonthCalendarView _monthGrid;
    private bool _monthMode;
    private readonly FluentTextBox _search = new();
    private readonly TableLayoutPanel _notice = new();
    private readonly Label _message = new();
    private readonly FluentButton _undo = new();
    private readonly ToolTip _tips = new();
    private readonly ContextMenuStrip _menu = new();
    internal ContextMenuStrip CopyMenu { get; } = new() { ShowImageMargin = false };
    private readonly System.Windows.Forms.Timer _clock = new() { Interval = 20_000 };
    private readonly System.Windows.Forms.Timer _undoTimer = new() { Interval = 250 };
    private readonly System.Windows.Forms.Timer _searchDelay = new() { Interval = 150 };
    private readonly MiniMonth _month = new();
    private readonly WrapLabel _nameDay = new();
    private readonly Label _upcomingTitle = new();
    private readonly Label _upcomingEmpty = new();
    private readonly List<NoteItem> _upcoming = [];
    private readonly ModuleSidebarStack _sidebarBody = new();
    private readonly KindLegend _legend = new();
    private readonly ModuleSidebarStack _results = new();
    private readonly Label _resultsTitle = new();
    private readonly List<NoteItem> _resultItems = [];
    private const int MaxResults = 200;
    private readonly RatioSplitContainer _split = new() { Name = "Split" };
    private readonly DayPanel _dayPanel;
    private readonly CalendarLayoutStore _layoutStore;
    private readonly FlowLayoutPanel _viewSwitch = new();
    private readonly FluentButton _weekView = new();
    private readonly FluentButton _dayView = new();
    private readonly Label _viewDay = new();
    private readonly ContextMenuStrip _overflowMenu = new() { Name = "OverflowMenu" };
    /// <summary>Rozdělení na dva panely od této šířky obsahu (logické px), návrat do úzkého režimu pod <see cref="SplitLeave"/>.</summary>
    internal const int SplitEnter = 760, SplitLeave = 736;
    internal const int WeekMinimum = 300, DayMinimum = 420, SplitterWidth = 7;
    /// <summary>O8: nejvýše tolik položek dne v kompaktním levém panelu (víkendové řádky jsou nižší).</summary>
    internal const int CompactWeekday = 5, CompactWeekend = 3;
    private bool _narrow, _modeApplied, _narrowDay, _ready, _switchingPanels, _movingEditor;
    private int _savedPercent;
    private ControlTokens _tokens = ControlTokens.Dark;
    private bool _dark = true;
    private bool _stopping;
    private bool _messageIsError;
    private Task? _shutdown;

    public KalendarWorkspace(string dataDirectory, TimeProvider time, Func<string, string, bool>? offerCopy = null,
        Func<IDisposable>? enterWriter = null)
    {
        _time = time;
        _editor.Zone = time.LocalTimeZone;
        _offerCopy = offerCopy ?? OfferCopy;
        _book = new CalendarBook(new CalendarStore(dataDirectory, enterWriter), time);
        _layoutStore = new CalendarLayoutStore(dataDirectory, enterWriter);
        _dayPanel = new DayPanel(_tips, _menu);
        _monthGrid = new MonthCalendarView(_tips);
        _weekBars = new WeekBarStrip(_tips);
        Name = "KalendarWorkspace";
        AutoScaleDimensions = new(96, 96);
        AutoScaleMode = AutoScaleMode.Dpi;
        Dock = DockStyle.Fill;
        SuspendLayout();

        BuildSidebar();
        _sidebar = new ModuleSidebar(new ModuleBrandHeader(KalendarModule.Id, "Calendar", "Týdenní poznámky"), _sidebarBody, _legend);

        BuildHeader();
        BuildNotice();
        for (int i = 0; i < 7; i++)
        {
            var row = new DayRow { Name = "Day" + i, TabIndex = i };
            row.SetFonts(_font, _bold, _small);
            row.DayRequested += (_, _) => Post(() => ShowDayOf(row.Day));
            row.NoteCreated += (_, line) => WireLine(line);
            row.NoteBound += (_, line) => UpdateTip(line);
            row.NoteRemoved += (_, line) => { _tips.SetToolTip(line, null); _lineTips.Remove(line); };
            row.KeyDown += (_, e) => OnItemKey(row, e);
            row.GotFocus += (_, _) => SelectFromFocus(row.Day);
            row.More.GotFocus += (_, _) => SelectFromFocus(row.Day);
            row.More.KeyDown += (_, e) => OnItemKey(row.More, e);
            row.MoreRequested += (_, _) => Post(() => ShowDayOf(row.Day));
            // Tooltip mostu jen nad záhlavím dne, ne nad poznámkami.
            row.HeaderHoverChanged += (_, _) =>
                _tips.SetToolTip(row, row.HeaderHovered && row.IsBridge ? DayInfo.BridgeTip : null);
            _rows[i] = row;
            _days.Controls.Add(row);
        }
        _days.Rows = _rows;
        _days.BarStrip = _weekBars;
        _weekBars.SetFont(_small);
        _weekBars.EventActivated += (_, e) => Post(() => OpenEdit(e.Note.Id, e.Day));
        _weekBars.OverflowRequested += (_, ov) => ShowWeekBarOverflow(ov);
        _weekBars.DaySelected += (_, day) => Post(() => ShowDayOf(day));
        _days.Controls.Add(_weekBars);
        // RN-05: společný motiv pracovní plochy ve volném místě pod posledními poznámkami týdne.
        _backdrop = new WorkspaceBackdrop(_days, KalendarModule.Id, () => _rows.SelectMany(row =>
            row.OccupiedAreas.Select(area => new Rectangle(area.X + row.Left, area.Y + row.Top, area.Width, area.Height))));
        foreach (DayRow row in _rows) row.Backdrop = _backdrop;
        _days.Name = "Days";
        _days.AccessibleName = "Dny týdne";
        _editor.Submit += (_, _) => TryCommit(continueNew: true);
        _editor.Cancel += (_, _) => CancelEdit();
        // Odchod fokusu z editoru zápis uloží až po zpracování zpráv. Generace konceptu zajistí, že odložená obsluha
        // nepotvrdí nově otevřený koncept ani koncept po přesunu mezi týdnem a panelem dne (CAL-S3).
        _editor.Leave += (_, _) =>
        {
            if (_movingEditor || _editor.Timed) return;
            int generation = _editor.Generation;
            Post(() => { if (_editor.Active && _editor.Generation == generation && !_editor.ContainsFocus && !_days.ContainsFocus && !_movingEditor) TryCommit(continueNew: false); });
        };
        _editor.FromField.Leave += (_, _) => ResolveDateWords();
        _editor.ToField.Leave += (_, _) => ResolveDateWords();

        _menu.Items.Add(new ToolStripMenuItem("Upravit", null, (_, _) => { if (ViewOf(_menu.SourceControl) is { } l) OpenEdit(l.Note.Id, l.Day); }) { Name = "MenuEdit" });
        _menu.Items.Add(new ToolStripMenuItem("Smazat", null, (_, _) => { if (ViewOf(_menu.SourceControl) is { } l) DeleteFrom(l); }) { Name = "MenuDelete", ShortcutKeyDisplayString = "Delete" });
        // Nad časovou osou platí nabídka pro aktuální událost; nad „+N“ nebo prázdnou osou se neotevře.
        _menu.Opening += (_, e) => { if (ViewOf(_menu.SourceControl) == null) e.Cancel = true; };
        BuildDayPanel();

        var work = new TableLayoutPanel { Dock = DockStyle.Fill, Margin = Padding.Empty, ColumnCount = 1, RowCount = 4 };
        work.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        work.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        work.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        work.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        work.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
        work.Controls.Add(_header, 0, 0);
        work.Layout += (_, _) => FitSearch();
        work.Controls.Add(_notice, 0, 1);
        work.SizeChanged += (_, _) => FitMessage();
        BuildViewSwitch();
        work.Controls.Add(_viewSwitch, 0, 2);
        var content = new Panel { Dock = DockStyle.Fill, Margin = Padding.Empty, Name = "Content" };
        content.Controls.Add(_split);
        content.Controls.Add(_monthGrid);
        _monthGrid.Dock = DockStyle.Fill;
        _monthGrid.Visible = false;
        _monthGrid.SetFonts(_font, _bold, _small);
        _monthGrid.DaySelected += (_, day) => SelectMonthDay(day);
        _monthGrid.DayOpened += (_, day) => Post(() => { if (SetMonthMode(false)) ShowWeek(IsoWeek.Of(day), day); });
        _monthGrid.EventActivated += (_, e) => Post(() => OpenEditFromMonth(e.Note.Id, e.Day));
        _monthGrid.OverflowRequested += (_, ov) => ShowMonthOverflow(ov);
        _monthGrid.MonthShiftRequested += (_, delta) => ShiftMonth(delta);
        _split.Dock = DockStyle.Fill;
        _split.First.Controls.Add(_days);
        _split.First.Controls.Add(_results);
        _split.Second.Controls.Add(_dayPanel);
        _dayPanel.Dock = DockStyle.Fill;
        _split.SizeChanged += (_, _) => UpdateMode();
        work.Controls.Add(content, 0, 3);
        _days.Dock = DockStyle.Fill;
        _days.Margin = Padding.Empty;
        _results.Dock = DockStyle.Fill;
        _results.Visible = false;

        var layout = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 2, RowCount = 1, Margin = Padding.Empty };
        layout.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, ModuleLayoutTokens.SidebarWidth));
        layout.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        layout.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
        layout.Controls.Add(_sidebar, 0, 0);
        layout.Controls.Add(work, 1, 0);
        Controls.Add(layout);
        foreach (Control surface in new Control[] { layout, work, content, _viewSwitch, _viewDay, _dayPanel, _dayPanel.Header, _dayPanel.AllDay, _dayPanel.Timeline.Canvas, _notice, _message, _sidebar, _sidebarBody, _nameDay, _upcomingTitle, _upcomingEmpty, _legend, _results, _resultsTitle })
            surface.MouseDown += (_, _) => CommitOnOutsideClick();

        _clock.Tick += (_, _) => CheckClock();
        _undoTimer.Tick += (_, _) => UpdateUndo();

        CalendarLoad load = _book.Open();
        string? layoutError = LoadLayout();
        Today = CurrentDay();
        Week = IsoWeek.Of(Today);
        SelectedDay = Today;
        _month.ShowMonth(Today, Today);
        if (load.Error != null) ShowMessage(load.Error, error: true);
        else ShowMessage(layoutError);
        Render();
        ApplyTheme(HubTheme.Dark);
        _ready = true;
        ResumeLayout();
        UpdateMode();
        _clock.Start();
    }

    // ---- stav pro testy a modul ---------------------------------------------------------

    internal CalendarBook Book => _book;
    internal NoteEditor Editor => _editor;
    internal IReadOnlyList<DayRow> Rows => _rows;
    internal IsoWeek Week { get; private set; }
    internal DateOnly Today { get; private set; }
    /// <summary>
    /// RH-077 CAL-S2: autoritativní vybraný den (vždy v zobrazeném týdnu), který ukazuje pravý panel.
    /// Nezávisí na fokusu a jeho změna nikdy nic nezapisuje.
    /// </summary>
    internal DateOnly SelectedDay { get; private set; }
    internal DayPanel DayView => _dayPanel;
    internal RatioSplitContainer Split => _split;
    internal bool Narrow => _narrow;
    internal bool NarrowShowsDay => _narrow && _narrowDay;
    internal FluentButton WeekViewButton => _weekView;
    internal FluentButton DayViewButton => _dayView;
    internal ContextMenuStrip OverflowMenu => _overflowMenu;
    internal CalendarLayoutStore LayoutStore => _layoutStore;
    /// <summary>Časovač hodin (půlnoc, čára času) běží jen u zobrazeného modulu.</summary>
    internal bool ClockRunning => _clock.Enabled;
    internal string? NoticeText => _notice.Visible ? _message.Text : null;
    internal bool MessageIsError => _notice.Visible && _messageIsError;
    internal bool UndoVisible => _notice.Visible && _undo.Visible;
    internal FluentButton UndoButton => _undo;
    internal FluentTextBox SearchBox => _search;
    internal Label WeekTitle => _weekTitle;
    internal Label WeekRange => _weekRange;
    internal DaysPanel DaysView => _days;
    internal WeekBarStrip WeekBars => _weekBars;
    internal ContextMenuStrip NoteMenu => _menu;
    internal FluentButton CopyWeekButton => _copyWeek;
    /// <summary>Zápis do schránky; testy ho mohou nahradit, aby nezávisely na sdílené schránce systému.</summary>
    [System.ComponentModel.DesignerSerializationVisibility(System.ComponentModel.DesignerSerializationVisibility.Hidden)]
    internal Action<string> SetClipboard { get; set; } = Clipboard.SetText;

    private DateOnly CurrentDay() => DateOnly.FromDateTime(_time.GetLocalNow().DateTime);
    private int NowMinute() => (int)_time.GetLocalNow().TimeOfDay.TotalMinutes;

    // ---- sestavení ----------------------------------------------------------------------

    private void BuildHeader()
    {
        _header.Name = "WeekHeader";
        _header.Dock = DockStyle.Fill;
        _header.AutoSize = true;
        _header.Margin = Padding.Empty;
        _header.Padding = new(22, 14, 18, 12);
        _header.ColumnCount = 6;
        _header.RowCount = 2;
        _header.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        for (int i = 0; i < 4; i++) _header.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
        _header.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
        _header.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        _header.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        _weekTitle.Name = "WeekTitle"; _weekTitle.AutoSize = true; _weekTitle.Font = _titleFont; _weekTitle.Margin = Padding.Empty; _weekTitle.UseMnemonic = false;
        _weekRange.Name = "WeekRange"; _weekRange.AutoSize = true; _weekRange.Font = _subFont; _weekRange.Margin = new(1, 2, 0, 0); _weekRange.UseMnemonic = false;
        Setup(_previous, "PreviousWeek", "\uE76B", "Předchozí týden", 40);
        Setup(_todayButton, "TodayWeek", "Dnes", "Přejít na dnešní týden", 76);
        Setup(_next, "NextWeek", "\uE76C", "Další týden", 40);
        Setup(_copyWeek, "CopyWeek", "\uE8C8", "Kopírovat týden", 40);
        _copyWeek.TabIndex = 3;
        CopyMenu.Items.Add(new ToolStripMenuItem("Kopírovat jako text", null, (_, _) => CopyWeek())
        {
            ShortcutKeyDisplayString = "Ctrl+Shift+C",
        });
        CopyMenu.Items.Add("Kopírovat do týdne…", null, (_, _) => Post(ChooseWeek));
        _copyWeek.Click += (_, _) => CopyMenu.Show(_copyWeek, 0, _copyWeek.Height);
        _previous.Font = _next.Font = _copyWeek.Font = new Font("Segoe MDL2 Assets", 10f);
        _previous.Click += (_, _) => { if (_monthMode) ShiftMonth(-1); else ShowWeek(Week.Previous); };
        _next.Click += (_, _) => { if (_monthMode) ShiftMonth(1); else ShowWeek(Week.Next); };
        _todayButton.Click += (_, _) => ShowToday();
        _tips.SetToolTip(_previous, "Předchozí období (Page Up)");
        _tips.SetToolTip(_next, "Další období (Page Down)");
        _tips.SetToolTip(_todayButton, "Dnešní den (Ctrl+Home)");
        _tips.SetToolTip(_copyWeek, "Kopírovat týden (Ctrl+Shift+C)");
        _search.Name = "Search";
        _search.AccessibleName = "Hledat v kalendáři";
        _search.PlaceholderText = "Hledat v kalendáři";
        _tips.SetToolTip(_search, "Hledat i podle období, například 2026-12-01..2026-12-07 porada");
        _search.Width = 240;
        _search.Margin = new(16, 0, 0, 0);
        _search.Anchor = AnchorStyles.Right;
        _search.TabIndex = 4;
        _header.Controls.Add(_weekTitle, 0, 0);
        _header.Controls.Add(_weekRange, 0, 1);
        _header.Controls.Add(_previous, 1, 0);
        _header.Controls.Add(_todayButton, 2, 0);
        _header.Controls.Add(_next, 3, 0);
        _header.Controls.Add(_copyWeek, 4, 0);
        _header.Controls.Add(_search, 5, 0);
        foreach (Control c in new Control[] { _previous, _todayButton, _next, _copyWeek, _search }) _header.SetRowSpan(c, 2);
        _header.SizeChanged += (_, _) => FitSearch();
    }

    /// <summary>V úzkém okně zúží hledání, aby se název a rozsah týdne nezalamovaly.</summary>
    private void FitSearch()
    {
        int title = Math.Max(TextRenderer.MeasureText(_weekRange.Text, _subFont).Width, TextRenderer.MeasureText(_weekTitle.Text, _titleFont).Width)
            + LogicalToDeviceUnits(12);
        int buttons = _previous.Width + _todayButton.Width + _next.Width + _copyWeek.Width + LogicalToDeviceUnits(4 * 6 + 16);
        // Šířka záhlaví podle rodiče: při zmenšení okna se tak hledání zúží dřív, než rodič změří
        // výšku záhlaví. Jinak by se název a rozsah týdne měřily zalomené a záhlaví by zůstalo vysoké.
        int header = _header.Parent is { } parent ? parent.DisplayRectangle.Width - _header.Margin.Horizontal : _header.ClientSize.Width;
        int free = header - _header.Padding.Horizontal - title - buttons;
        int width = Math.Clamp(free, LogicalToDeviceUnits(120), LogicalToDeviceUnits(240));
        if (_search.Width != width) _search.Width = width;
    }

    private void Setup(FluentButton button, string name, string text, string accessible, int width)
    {
        button.Name = name;
        button.Text = text;
        button.AccessibleName = accessible;
        button.Width = width;
        button.Margin = new(6, 0, 0, 0);
        button.Anchor = AnchorStyles.Right;
        button.TabIndex = name switch { "PreviousWeek" => 0, "TodayWeek" => 1, _ => 2 };
    }

    private void BuildNotice()
    {
        _notice.Name = "Notice";
        _notice.Dock = DockStyle.Fill;
        _notice.AutoSize = true;
        _notice.Margin = Padding.Empty;
        _notice.Padding = new(22, 6, 18, 6);
        _notice.ColumnCount = 2;
        _notice.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        _notice.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
        _message.Name = "NoticeText"; _message.AutoSize = true; _message.Anchor = AnchorStyles.Left; _message.Margin = Padding.Empty;
        _message.UseMnemonic = false; _message.Font = _font;
        _undo.Name = "Undo"; _undo.Text = "Vrátit"; _undo.AccessibleName = "Vrátit smazání"; _undo.Primary = true; _undo.Width = 96;
        _undo.Margin = new(12, 0, 0, 0); _undo.Anchor = AnchorStyles.Right;
        _undo.Click += (_, _) => Undo();
        _tips.SetToolTip(_undo, "Vrátit smazání (Ctrl+Z)");
        _notice.Controls.Add(_message, 0, 0);
        _notice.Controls.Add(_undo, 1, 0);
        _notice.SizeChanged += (_, _) => FitMessage();
    }

    private void WireLine(NoteLine line)
    {
        line.AccessibleDescription = "Enter vybere den.";
        line.MouseDown += (_, e) =>
        {
            if (e.Button == MouseButtons.Left) { DateOnly day = line.Day; Post(() => ShowDayOf(day)); }
        };
        line.KeyDown += (_, e) => OnItemKey(line, e);
        line.GotFocus += (_, _) => SelectFromFocus(line.Day);
    }

    // Tooltip se mění jen při jiném textu; opakované SetToolTip u stovek prvků zdržuje změnu týdne.
    private readonly Dictionary<NoteLine, string> _lineTips = [];

    private void UpdateTip(NoteLine line)
    {
        string text = line.ToolTipText;
        if (_lineTips.TryGetValue(line, out string? current) && current == text) return;
        _lineTips[line] = text;
        _tips.SetToolTip(line, text);
    }

    // ---- vykreslení týdne -------------------------------------------------------------

    private void Render()
    {
        if (_monthMode)
        {
            DateOnly month = new(SelectedDay.Year, SelectedDay.Month, 1);
            DateOnly lastDay = month.AddMonths(1).AddDays(-1);
            _weekTitle.Text = MonthCalendarView.MonthTitle(month);
            _weekRange.Text = DateText.Range(month, lastDay);
            _weekTitle.AccessibleName = $"{_weekTitle.Text}, {_weekRange.Text}";
            FitSearch();
            DateOnly gridStart = month.AddDays(-(((int)month.DayOfWeek + 6) % 7));
            DateOnly gridEnd = gridStart.AddDays(41);
            _monthGrid.Bind(month, SelectedDay, Today, _book.Document.Between(gridStart, gridEnd), _time.LocalTimeZone);
            _monthGrid.ApplyTheme(_tokens, _dark);
        }
        else
        {
            _weekTitle.Text = DateText.WeekTitle(Week);
            _weekRange.Text = DateText.WeekRange(Week);
            _weekTitle.AccessibleName = $"{DateText.WeekTitle(Week)}, {DateText.WeekRange(Week)}";
            FitSearch();
        }
        CalendarNote[] week = _book.Document.Between(Week.Monday, Week.Sunday).ToArray();
        int logicalDaysWidth = Math.Max(200, (int)Math.Round(_days.ClientSize.Width / (DeviceDpi / 96f)));
        _days.SuspendLayout();
        _weekBars.Bind(Week.Monday, week, logicalDaysWidth, _time.LocalTimeZone);
        _weekBars.ApplyTheme(_tokens, _dark);
        for (int i = 0; i < 7; i++)
        {
            DateOnly day = Week.Monday.AddDays(i);
            _rows[i].Limit = _narrow ? 0 : CzechCalendar.IsWeekend(day) ? CompactWeekend : CompactWeekday;
            _rows[i].Bind(day, CalendarQueries.Order(week.Where(n => n.Covers(day) && !EventSpanLayout.IsMultiDayBar(n)), day), day == Today);
            _rows[i].ApplyTheme(_tokens, _dark);
        }
        _days.ResumeLayout(false);
        _days.PerformLayout(); // výšky dní závisí na obsahu řádků, ne na změně ovládacích prvků panelu
        foreach (DayRow row in _rows) row.SetSelected(row.Day == SelectedDay);
        BindDay();
        UpdateUndo();
        RefreshSidebar();
    }

    internal bool SetMonthMode(bool month)
    {
        if (!TryCommit(continueNew: false)) return false;
        if (_monthMode == month) { UpdateModeButtons(); return true; }
        _monthMode = month;
        if (month && _results.Visible) { _search.Text = ""; RunSearch(); }
        UpdateSurfaceVisibility();
        UpdateModeButtons();
        Render();
        if (month) _monthGrid.Focus();
        else _rows.FirstOrDefault(r => r.Day == SelectedDay)?.Focus();
        return true;
    }

    internal bool ShowMonth(DateOnly monthAnyDay, DateOnly? selectDay = null)
    {
        if (!TryCommit(continueNew: false)) return false;
        DateOnly month = new(monthAnyDay.Year, monthAnyDay.Month, 1);
        DateOnly target = selectDay ?? (Today.Year == month.Year && Today.Month == month.Month ? Today : month);
        SelectedDay = target;
        Week = IsoWeek.Of(target);
        _month.ShowMonth(target, target);
        if (!_monthMode) { _monthMode = true; UpdateSurfaceVisibility(); UpdateModeButtons(); }
        Render();
        return true;
    }

    internal void ShiftMonth(int deltaMonths)
    {
        DateOnly next = new DateOnly(SelectedDay.Year, SelectedDay.Month, 1).AddMonths(deltaMonths);
        int day = Math.Min(SelectedDay.Day, DateTime.DaysInMonth(next.Year, next.Month));
        ShowMonth(next, new DateOnly(next.Year, next.Month, day));
    }

    private void SelectMonthDay(DateOnly day)
    {
        if (!TryCommit(continueNew: false)) return;
        SelectedDay = day;
        Week = IsoWeek.Of(day);
        _month.ShowMonth(day, day);
        BindDay();
    }

    private void OpenEditFromMonth(Guid id, DateOnly day)
    {
        if (_stopping || _book.Frozen) return;
        if (!TryCommit(continueNew: false)) return;
        SelectedDay = day;
        Week = IsoWeek.Of(day);
        _month.ShowMonth(day, day);
        Render();
        OpenEdit(id, day);
        UpdateSurfaceVisibility();
    }

    private void ShowWeekBarOverflow(WeekBarOverflowVisual ov)
    {
        _overflowMenu.Items.Clear();
        foreach (BarSegment seg in ov.Hidden)
        {
            CalendarNote note = seg.Note;
            string range = DateText.NoteRange(note.From, note.To);
            string title = note.Text.Length > 56 ? note.Text[..56] + "…" : note.Text;
            string text = $"{title}  ({range})";
            Guid id = note.Id;
            DateOnly day = seg.StartDay;
            var item = new ToolStripMenuItem(text, null, (_, _) => Post(() => OpenEdit(id, day)))
            {
                Name = "WeekBarHidden_" + id.ToString("N"),
                AccessibleName = $"{note.Text}, {NoteRules.Label(note.Kind)}, {range}",
                BackColor = _tokens.Raised, ForeColor = _tokens.Text,
            };
            _overflowMenu.Items.Add(item);
        }
        _overflowMenu.Show(_weekBars, new Point(ov.Bounds.Right, ov.Bounds.Top));
    }

    private void ShowMonthOverflow(MonthOverflowVisual ov)
    {
        _overflowMenu.Items.Clear();
        foreach (CalendarNote note in ov.Hidden)
        {
            string prefix = EventSpanLayout.IsMultiDayBar(note) && note.Covers(ov.Day)
                ? EventSpanLayout.FormatAllDayTitle(note, ov.Day)
                : note.Time is { } slot
                    ? $"{(note.From < ov.Day ? "↳ " : "")}{TimeText.FormatSlot(note.Covers(ov.Day) ? note.Slice(ov.Day) : slot)}{(note.To > ov.Day ? " →" : "")}  {note.Text}"
                    : note.AllDay ? $"Celý den · {note.Text}" : note.Text;
            string text = prefix.Length > 72 ? prefix[..72] + "…" : prefix;
            Guid id = note.Id;
            DateOnly day = ov.Day;
            var item = new ToolStripMenuItem(text, null, (_, _) => Post(() => OpenEditFromMonth(id, day)))
            {
                Name = "MonthHidden_" + id.ToString("N"),
                AccessibleName = $"{note.Text}, {NoteRules.Label(note.Kind)}",
                BackColor = _tokens.Raised, ForeColor = _tokens.Text,
            };
            _overflowMenu.Items.Add(item);
        }
        _overflowMenu.Show(_monthGrid, new Point(ov.Bounds.Left, ov.Bounds.Bottom));
    }

    private void UpdateSurfaceVisibility()
    {
        bool showMonth = _monthMode && !_editor.Active && !_results.Visible;
        _switchingPanels = true;
        try
        {
            _monthGrid.Visible = showMonth;
            _split.Visible = !showMonth;
            _viewSwitch.Visible = !showMonth && _narrow;
        }
        finally { _switchingPanels = false; }
    }

    private void UpdateModeButtons()
    {
        _modeWeek.Primary = !_monthMode;
        _modeMonth.Primary = _monthMode;
        _modeWeek.AccessibleName = "Týdenní přehled" + (!_monthMode ? " (zobrazeno)" : "");
        _modeMonth.AccessibleName = "Měsíční přehled" + (_monthMode ? " (zobrazeno)" : "");
        Color accent = KalendarPalette.Accent(_dark);
        foreach (FluentButton button in new[] { _modeWeek, _modeMonth })
        {
            button.Accent = accent;
            button.BackColor = _tokens.Panel;
            button.ForeColor = button.Primary ? KalendarPalette.OnAccent(_dark) : _tokens.Text;
            button.Invalidate();
        }
    }

    // ---- vybraný den a pravý panel (RH-077 CAL-S2) -------------------------------------------------

    private void BuildDayPanel()
    {
        _dayPanel.SetFonts(_font, _bold, _small);
        _dayPanel.AllDay.AddNote.Click += (_, _) => OpenNew(SelectedDay);
        _dayPanel.EditRequested += (_, view) => { Guid id = view.Note.Id; DateOnly day = view.Day; Post(() => OpenEdit(id, day)); };
        _dayPanel.DeleteRequested += (_, view) => Post(() => DeleteFrom(view));
        _dayPanel.OverflowRequested += (_, chip) => ShowOverflow(chip);
        _dayPanel.CreateRequested += (_, minute) => { DateOnly day = SelectedDay; Post(() => OpenNewTimed(day, minute)); };
        _tips.SetToolTip(_dayPanel.Header.AddButton, "Nová událost s časem v tomto dni (Enter na záhlaví dne)");
        _tips.SetToolTip(_dayPanel.Header.NowButton, "Posunout osu na aktuální čas");
        _split.DefaultRatio = CalendarLayout.DefaultPercent / 100d;
        _split.MinimumRatio = CalendarLayout.MinPercent / 100d;
        _split.MaximumRatio = CalendarLayout.MaxPercent / 100d;
        _split.FirstMinimum = WeekMinimum;
        _split.SecondMinimum = DayMinimum;
        _split.SplitterSize = SplitterWidth;
        _split.SplitterName = "Poměr panelů týdne a dne";
        _split.RatioCommitted += (_, _) => SaveLayout();
        _tips.SetToolTip(_split.Splitter, "Přetažením nebo šipkami změníte šířku panelů, dvojklik vrátí výchozí poměr");
    }

    /// <summary>Vybere den zobrazeného týdne do pravého panelu. Nic neukládá a nemění fokus.</summary>
    internal void SelectDay(DateOnly day)
    {
        if (Disposing || IsDisposed) return;
        // Formulář události v panelu patří ke svému dni: jiný den se vybere až po uložení konceptu.
        if (PanelEditorBlocks(day)) return;
        SetSelection(day);
    }

    private bool PanelEditorBlocks(DateOnly day) => _editor.Active && day != _editor.HostDay;

    private void SetSelection(DateOnly day)
    {
        if (day < Week.Monday || day > Week.Sunday) return;
        bool changed = day != SelectedDay;
        SelectedDay = day;
        foreach (DayRow row in _rows) row.SetSelected(row.Day == day);
        if (changed) BindDay();
    }

    /// <summary>
    /// Fokus v týdnu vybírá den; při přepínání panelů ho WinForms posouvá samo a výběr se nemění. Při otevřeném
    /// formuláři události jiného dne se koncept nejdřív uloží (po zpracování zpráv); při chybě výběr zůstane.
    /// </summary>
    private void SelectFromFocus(DateOnly day)
    {
        if (_switchingPanels || _movingEditor) return;
        if (PanelEditorBlocks(day))
        {
            int generation = _editor.Generation;
            Post(() =>
            {
                if (_editor.Active && _editor.Generation != generation) return;
                if (TryCommit(continueNew: false)) SelectDay(day);
            });
            return;
        }
        SelectDay(day);
    }

    private void BindDay()
    {
        var notes = CalendarQueries.Agenda(_book.Document, SelectedDay);
        _dayPanel.Bind(SelectedDay, notes, SelectedDay == Today, _time.LocalTimeZone, NowMinute());
        _viewDay.Text = "Vybraný den: " + DateText.DayName(SelectedDay).ToLower(DateText.Czech) + " " + DateText.Short(SelectedDay);
    }

    /// <summary>„+N dalších“: vybere den a přesune fokus do pravého panelu (v úzkém okně přepne na Den).</summary>
    internal void ShowDayOf(DateOnly day)
    {
        if (_editor.Active && day == SelectedDay) return;
        if (PanelEditorBlocks(day) && !TryCommit(continueNew: false)) return;
        SelectDay(day);
        if (_narrow) SetNarrowDay(true);
        _dayPanel.FocusHeader();
    }

    /// <summary>Záznam, ke kterému patří nabídka: řádek poznámky nebo aktuální událost časové osy.</summary>
    private static INoteView? ViewOf(Control? source) => source switch
    {
        INoteView view => view,
        TimelineCanvas canvas => canvas.Current as EventItem,
        _ => null,
    };

    private void ShowOverflow(OverflowItem chip)
    {
        _overflowMenu.Items.Clear();
        foreach (CalendarNote note in chip.Notes)
        {
            string text = TimeText.FormatSlot(note.Time!.Value) + "  " + (note.Text.Length > 60 ? note.Text[..60] + "…" : note.Text);
            Guid id = note.Id;
            DateOnly day = chip.Day;
            var item = new ToolStripMenuItem(text, null, (_, _) => Post(() => OpenEdit(id, day)))
            {
                Name = "Hidden_" + id.ToString("N"),
                AccessibleName = EventItem.SpokenName(note, chip.Notes.Count - 1),
                BackColor = _tokens.Raised, ForeColor = _tokens.Text,
            };
            _overflowMenu.Items.Add(item);
        }
        TimelineCanvas canvas = _dayPanel.Timeline.Canvas;
        _overflowMenu.Show(canvas, new Point(chip.Bounds.Left, chip.Bounds.Bottom));
    }

    // ---- rozdělení a úzký režim ---------------------------------------------------------------

    private void BuildViewSwitch()
    {
        _viewSwitch.Name = "ViewSwitch";
        _viewSwitch.Dock = DockStyle.Fill;
        _viewSwitch.AutoSize = true;
        _viewSwitch.WrapContents = false;
        _viewSwitch.Margin = Padding.Empty;
        _viewSwitch.Padding = new(22, 0, 18, 8);
        _viewSwitch.Visible = false;
        _weekView.Name = "WeekView"; _weekView.Text = "Týden"; _weekView.Width = 84; _weekView.Margin = new(0, 0, 4, 0);
        _dayView.Name = "DayView"; _dayView.Text = "Den"; _dayView.Width = 84; _dayView.Margin = new(0, 0, 12, 0);
        _weekView.Click += (_, _) => SetNarrowDay(false);
        _dayView.Click += (_, _) => SetNarrowDay(true);
        _viewDay.Name = "ViewDay"; _viewDay.AutoSize = true; _viewDay.Anchor = AnchorStyles.Left; _viewDay.UseMnemonic = false;
        _viewDay.Font = _font; _viewDay.Margin = new(0, 8, 0, 0);
        _viewSwitch.Controls.Add(_weekView);
        _viewSwitch.Controls.Add(_dayView);
        _viewSwitch.Controls.Add(_viewDay);
        _tips.SetToolTip(_weekView, "Zobrazit týden");
        _tips.SetToolTip(_dayView, "Zobrazit vybraný den s časovou osou");
        UpdateViewButtons();
    }

    /// <summary>Přepne mezi rozdělenou plochou a úzkým režimem s hysterezí, aby plocha na hranici nekmitala.</summary>
    private void UpdateMode()
    {
        int width = _split.Width;
        if (width <= 0 || !_ready) return;
        bool narrow = _narrow ? width < LogicalToDeviceUnits(SplitEnter) : width < LogicalToDeviceUnits(SplitLeave);
        if (_modeApplied && narrow == _narrow) return;
        _modeApplied = true;
        bool hadFocus = _dayPanel.ContainsFocus, changed = narrow != _narrow;
        _narrow = narrow;
        // Rozepsaný zápis musí v úzkém okně zůstat vidět: rychlá poznámka v týdnu, událost v panelu dne.
        if (narrow && _editor.Active) _narrowDay = true;
        ApplyPanels(hadFocus);
        // Kompaktní limit dne závisí na režimu; při otevření v rozdělené ploše je týden už vykreslený.
        if (changed) Render();
    }

    /// <summary>Přepínač Týden | Den v úzkém režimu. Vybraný den, koncept i posun obou panelů zůstávají.</summary>
    internal bool SetNarrowDay(bool day)
    {
        // Panel s rozepsaným konceptem se neskryje bez uložení; při chybě se nepřepne.
        if (_editor.Active && !day && !TryCommit(continueNew: false)) return false;
        if (_narrowDay == day) { UpdateViewButtons(); return true; }
        bool hadFocus = ContainsFocus;
        _narrowDay = day;
        ApplyPanels(hadFocus);
        return true;
    }

    private void ApplyPanels(bool moveFocus)
    {
        int weekScroll = -_days.AutoScrollPosition.Y, dayScroll = -_dayPanel.Timeline.AutoScrollPosition.Y;
        RatioSplitPanels panels = !_narrow ? RatioSplitPanels.Both : _narrowDay ? RatioSplitPanels.Second : RatioSplitPanels.First;
        if (_split.Panels != panels)
        {
            _switchingPanels = true;
            try { _split.Panels = panels; }
            finally { _switchingPanels = false; }
            _days.PerformLayout();
            _days.AutoScrollPosition = new Point(0, weekScroll);
            _dayPanel.Timeline.PerformLayout();
            _dayPanel.Timeline.AutoScrollPosition = new Point(0, dayScroll);
        }
        _viewSwitch.Visible = _narrow && !(_monthMode && !_editor.Active && !_results.Visible);
        UpdateViewButtons();
        // Rozepsaný editor zůstává ve zobrazeném panelu; přesun fokusu by vyvolal Leave a nechtěné uložení konceptu.
        if (!moveFocus || _editor.Active && _editor.ContainsFocus) return;
        if (panels == RatioSplitPanels.Second)
        {
            _dayPanel.FocusHeader();
            // Skrytí týdne může fokus odebrat až po zpracování zpráv; záhlaví dne ho pak převezme znovu.
            Post(() => { if (NarrowShowsDay && !_dayPanel.ContainsFocus && (ContainsFocus || ActiveLeaf() == null)) _dayPanel.FocusHeader(); });
        }
        else if (!ContainsFocus || ActiveLeaf() is { Visible: false }) _rows.FirstOrDefault(r => r.Day == SelectedDay)?.Focus();
    }

    private void UpdateViewButtons()
    {
        _weekView.Primary = !_narrowDay;
        _dayView.Primary = _narrowDay;
        _weekView.AccessibleName = "Týden" + (!_narrowDay ? " (zobrazeno)" : "");
        _dayView.AccessibleName = "Den" + (_narrowDay ? " (zobrazeno)" : "");
        Color accent = KalendarPalette.Accent(_dark);
        foreach (FluentButton button in new[] { _weekView, _dayView })
        {
            button.Accent = accent;
            button.BackColor = _tokens.Panel;
            button.ForeColor = button.Primary ? KalendarPalette.OnAccent(_dark) : _tokens.Text;
            button.Invalidate();
        }
    }

    /// <summary>Načte poměr panelů z workspace.json; vrátí důvod, proč se použilo výchozí rozložení.</summary>
    private string? LoadLayout()
    {
        CalendarLayoutLoad load = _layoutStore.Load();
        _savedPercent = load.Layout.WeekPercent;
        _split.Ratio = load.Layout.WeekPercent / 100d;
        return load.Error;
    }

    /// <summary>
    /// Uloží poměr jen po skutečném přetažení nebo klávesnici (<see cref="RatioSplitContainer.RatioCommitted"/>);
    /// automatické přizpůsobení šířce poměr nemění. Chyba preferencí data neblokuje.
    /// </summary>
    private void SaveLayout()
    {
        int percent = Math.Clamp((int)Math.Round(_split.Ratio * 100, MidpointRounding.AwayFromZero), CalendarLayout.MinPercent, CalendarLayout.MaxPercent);
        if (percent == _savedPercent || _book.Frozen || _stopping) return;
        if (_layoutStore.Save(new CalendarLayout(percent), out string? error)) { _savedPercent = percent; return; }
        if (!_messageIsError) ShowMessage(error);
    }

    // ---- sidebar: měsíc, 14 dní, legenda --------------------------------------------------

    private void BuildSidebar()
    {
        _sidebarBody.AccessibleName = "Přehled kalendáře";
        _sidebarBody.Name = "SidebarBody";
        _modeSwitch.Name = "ModeSwitch";
        _modeSwitch.ColumnCount = 2;
        _modeSwitch.RowCount = 1;
        _modeSwitch.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 50));
        _modeSwitch.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 50));
        _modeSwitch.RowStyles.Add(new RowStyle(SizeType.Absolute, 32));
        _modeSwitch.Height = 32;
        _modeSwitch.Margin = new(0, 0, 0, 10);
        _modeSwitch.Padding = Padding.Empty;
        _modeWeek.Name = "ModeWeek";
        _modeWeek.Text = "Týden";
        _modeWeek.AccessibleName = "Týdenní přehled";
        _modeWeek.Dock = DockStyle.Fill;
        _modeWeek.Margin = new(0, 0, 3, 0);
        _modeWeek.Click += (_, _) => SetMonthMode(false);
        _modeMonth.Name = "ModeMonth";
        _modeMonth.Text = "Měsíc";
        _modeMonth.AccessibleName = "Měsíční přehled";
        _modeMonth.Dock = DockStyle.Fill;
        _modeMonth.Margin = new(3, 0, 0, 0);
        _modeMonth.Click += (_, _) => SetMonthMode(true);
        _tips.SetToolTip(_modeWeek, "Týdenní přehled s panelem dne");
        _tips.SetToolTip(_modeMonth, "Měsíční přehled s vícedenními pruhy");
        _modeSwitch.Controls.Add(_modeWeek, 0, 0);
        _modeSwitch.Controls.Add(_modeMonth, 1, 0);
        _month.SetFonts(_font, _bold, _small);
        _month.TabIndex = 0;
        _month.DayChosen += (_, day) => Post(() =>
        {
            if (_monthMode) { if (ShowMonth(day, day)) _month.Focus(); }
            else if (ShowWeek(IsoWeek.Of(day), day)) _month.Focus();
        });
        _month.MonthChanged += (_, _) => RefreshMonthMarks();
        _month.HoverChanged += (_, _) => _tips.SetToolTip(_month, _month.HoverToolTip);
        // Číslo týdne: měsíc se řídí čtvrtkem (ISO 8601), aby krajní řádky nepřepnuly měsíc.
        _month.WeekChosen += (_, week) => Post(() =>
        {
            if (!ShowWeek(week, week.Monday.AddDays(3))) return;
            _month.SelectWeek(week);
            _month.Focus();
        });
        _nameDay.Name = "TodayNameDay";
        _nameDay.Font = _font;
        _nameDay.Margin = new(0, 0, 0, 10);
        _upcomingTitle.Name = "UpcomingTitle";
        _upcomingTitle.Text = "Příštích 14 dní";
        _upcomingTitle.Font = _bold;
        _upcomingTitle.AutoSize = true;
        _upcomingTitle.Margin = new(0, 6, 0, 6);
        _upcomingTitle.UseMnemonic = false;
        _upcomingEmpty.Name = "UpcomingEmpty";
        _upcomingEmpty.Text = "Žádné poznámky.";
        _upcomingEmpty.Font = _small;
        _upcomingEmpty.AutoSize = true;
        _upcomingEmpty.Margin = new(0, 0, 0, 6);
        _sidebarBody.Controls.Add(_modeSwitch);
        _sidebarBody.Controls.Add(_nameDay);
        _sidebarBody.Controls.Add(_month);
        _sidebarBody.Controls.Add(_upcomingTitle);
        _sidebarBody.Controls.Add(_upcomingEmpty);
        _legend.Font = _small;

        _results.Name = "SearchResults";
        _results.AccessibleName = "Výsledky hledání";
        _results.Padding = new(22, 10, 18, 10);
        _resultsTitle.Name = "SearchResultsTitle";
        _resultsTitle.AutoSize = true;
        _resultsTitle.Font = _bold;
        _resultsTitle.Margin = new(0, 0, 0, 8);
        _resultsTitle.UseMnemonic = false;
        _results.Controls.Add(_resultsTitle);
        _search.TextChanged += (_, _) => { _searchDelay.Stop(); _searchDelay.Start(); };
        _searchDelay.Tick += (_, _) => { _searchDelay.Stop(); RunSearch(); };
    }

    // Přehled se přestaví jen při změně dat nebo dne. Změna týdne ho nemění
    // a nezměněné položky se znovu použijí (s tisíci poznámek je vytváření prvků drahé).
    private CalendarDocument? _upcomingDocument;
    private DateOnly _upcomingToday;

    private void RefreshSidebar()
    {
        _month.Today = Today;
        _month.ShownWeek = Week;
        string? nameDay = DayInfo.TodayLine(Today);
        _nameDay.Text = nameDay ?? "";
        _nameDay.Visible = nameDay != null;
        if (ReferenceEquals(_upcomingDocument, _book.Document) && _upcomingToday == Today) return;
        _upcomingDocument = _book.Document;
        _upcomingToday = Today;
        RefreshMonthMarks();
        IReadOnlyList<CalendarNote> notes = CalendarQueries.Upcoming(_book.Document, Today);
        Dictionary<Guid, NoteItem> previous = _upcoming.ToDictionary(i => i.Note.Id);
        var next = new List<NoteItem>(notes.Count);
        _sidebarBody.SuspendLayout();
        foreach (CalendarNote note in notes)
        {
            string label = UpcomingLabel(note);
            if (previous.Remove(note.Id, out NoteItem? item) && item.Note == note && item.DateLabel == label)
            {
                next.Add(item);
                continue;
            }
            if (item != null) DropItem(item, _sidebarBody);
            item = NewItem(note, label, "Upcoming_" + note.Id.ToString("N"), _upcoming);
            item.Activated += (_, _) =>
            {
                DateOnly day = note.From < Today ? Today : note.From;
                Guid id = note.Id;
                bool timed = note.IsTimed || note.AllDay;
                Post(() =>
                {
                    if (!ShowWeek(IsoWeek.Of(day), day)) return;
                    if (timed) OpenEdit(id, day);
                    else FocusNote(id, day);
                });
            };
            _sidebarBody.Controls.Add(item);
            next.Add(item);
        }
        foreach (NoteItem stale in previous.Values) DropItem(stale, _sidebarBody);
        _upcoming.Clear();
        _upcoming.AddRange(next);
        int first = _sidebarBody.Controls.GetChildIndex(_upcomingEmpty) + 1;
        for (int i = 0; i < next.Count; i++) _sidebarBody.Controls.SetChildIndex(next[i], first + i);
        _upcomingEmpty.Visible = notes.Count == 0;
        _sidebarBody.ResumeLayout(true);
    }

    private void DropItem(NoteItem item, Control parent)
    {
        _tips.SetToolTip(item, null);
        parent.Controls.Remove(item);
        item.Dispose();
    }

    private void RefreshMonthMarks()
    {
        _month.SetMarked(CalendarQueries.DaysWithNotes(_book.Document, _month.GridStart, _month.GridEnd));
    }

    private NoteItem NewItem(CalendarNote note, string date, string name, List<NoteItem> list)
    {
        var item = new NoteItem(note, date, name);
        item.ApplyTheme(_tokens, _dark, _font, _small);
        _tips.SetToolTip(item, note.Text + Environment.NewLine + NoteRules.Label(note.Kind) + " (" + KalendarPalette.Shape(note.Kind) + ") · " + date +
            (note.Detail is { } detail ? Environment.NewLine + Environment.NewLine + NoteLine.Preview(detail) : ""));
        item.MoveRequested += (_, step) =>
        {
            int index = list.IndexOf(item) + step;
            if (index >= 0 && index < list.Count) list[index].Focus();
            else if (index < 0 && ReferenceEquals(list, _resultItems)) _search.Focus();
        };
        return item;
    }

    private string UpcomingLabel(CalendarNote note)
    {
        string Day(DateOnly d) => d == Today ? "dnes" : d == Today.AddDays(1) ? "zítra"
            : DateText.Czech.DateTimeFormat.AbbreviatedDayNames[(int)d.DayOfWeek] + " " + DateText.Short(d);
        if (!note.IsMultiDay) return Day(note.From) + (note.Time is { } slot ? " " + TimeText.FormatSlot(slot) : note.AllDay ? " · celý den" : "");
        if (note.AllDay) return "Celý den · " + DateText.NoteRange(note.From, note.To);
        if (note.From <= Today) return (note.From < Today ? "probíhá, " : "") + "do " + DateText.Short(note.To);
        return DateText.NoteRange(note.From, note.To);
    }

    // ---- hledání -------------------------------------------------------------------------

    internal ModuleSidebarStack ResultsView => _results;
    internal IReadOnlyList<NoteItem> Results => _resultItems;
    internal IReadOnlyList<NoteItem> Upcoming => _upcoming;
    internal MiniMonth MonthView => _month;
    internal MonthCalendarView MonthGrid => _monthGrid;
    internal bool MonthMode => _monthMode;
    internal FluentButton ModeWeekButton => _modeWeek;
    internal FluentButton ModeMonthButton => _modeMonth;
    internal Label TodayNameDay => _nameDay;
    internal ToolTip Tips => _tips;
    internal KindLegend Legend => _legend;

    /// <summary>Hledá okamžitě (bez prodlevy psaní). Prázdný dotaz vrátí zobrazení týdne.</summary>
    private DateOnly? _searchFirst;
    internal void RunSearch()
    {
        _searchDelay.Stop();
        string query = _search.Text;
        foreach (NoteItem old in _resultItems) DropItem(old, _results);
        _resultItems.Clear();
        if (string.IsNullOrWhiteSpace(query))
        {
            _results.Visible = false;
            _days.Visible = true;
            UpdateSurfaceVisibility();
            return;
        }
        if (_monthMode) UpdateSurfaceVisibility();
        if (NarrowShowsDay) SetNarrowDay(false); // výsledky jsou v týdenním panelu
        DateOnly? first = null, until = null;
        var terms = query.Trim().Split(' ', 2);
        var dates = terms[0].Split("..");
        if (dates.Length == 2 && DateOnly.TryParseExact(dates[0], "yyyy-MM-dd", out var from)
            && DateOnly.TryParseExact(dates[1], "yyyy-MM-dd", out var last) && last >= from)
        {
            first = from;
            until = last == DateOnly.MaxValue ? null : last.AddDays(1);
            query = terms.Length > 1 ? terms[1] : "";
        }
        _searchFirst = first;
        IReadOnlyList<CalendarNote> found = CalendarQueries.Search(_book.Document, query, first, until);
        _results.SuspendLayout();
        _resultsTitle.Text = found.Count switch
        {
            0 => "Nic nenalezeno.",
            1 => "Nalezen 1 záznam",
            < 5 => $"Nalezeny {found.Count} záznamy",
            _ => $"Nalezeno {found.Count} záznamů",
        } + (found.Count > MaxResults ? $", zobrazeno prvních {MaxResults}" : "");
        foreach (CalendarNote note in found.Take(MaxResults))
        {
            string date = (note.IsMultiDay ? DateText.Range(note.From, note.To)
                : DateText.Czech.DateTimeFormat.AbbreviatedDayNames[(int)note.From.DayOfWeek] + " " + DateText.Full(note.From))
                + (note.Time is { } slot ? " " + TimeText.FormatSlot(slot) : note.AllDay ? " · celý den" : "");
            var item = NewItem(note, date, "Result_" + note.Id.ToString("N"), _resultItems);
            _resultItems.Add(item);
            item.Activated += (_, _) => { CalendarNote target = note; Post(() => OpenResult(target, first)); };
            _results.Controls.Add(item);
        }
        _results.ResumeLayout(true);
        _results.Visible = true;
        _days.Visible = false;
        UpdateSurfaceVisibility();
        _results.AutoScrollPosition = Point.Empty;
    }

    /// <summary>Otevře týden, ve kterém poznámka začíná, a zavře výsledky hledání.</summary>
    internal bool OpenResult(CalendarNote note, DateOnly? first = null)
    {
        if (!TryCommit(continueNew: false)) return false;
        _search.Text = "";
        RunSearch();
        DateOnly relevant = first.HasValue ? (first.Value > note.From ? first.Value : note.From) : note.Covers(SelectedDay) ? SelectedDay : note.Covers(Today) ? Today : note.From;
        if (!ShowWeek(IsoWeek.Of(relevant), relevant)) return false;
        // Výsledek identifikujeme pomocí GUID na prvním relevantním dni.
        if (note.IsTimed || note.AllDay) OpenEdit(note.Id, relevant);
        else
        {
            ShowDayOf(relevant);
            _dayPanel.FocusNote(note.Id);
        }
        return true;
    }

    // ---- týdny ------------------------------------------------------------------------

    /// <summary>Přejde na týden. Rozepsaný text se nejdřív uloží; při chybě přechod neproběhne.</summary>
    internal bool ShowWeek(IsoWeek week, DateOnly? selected = null)
    {
        if (!TryCommit(continueNew: false)) return false;
        Week = week;
        DateOnly pick = selected is { } d && week.Monday <= d && d <= week.Sunday ? d
            : week.Monday <= Today && Today <= week.Sunday ? Today : week.Monday;
        SelectedDay = pick;
        _month.ShowMonth(pick, pick);
        if (_results.Visible) { _search.Text = ""; RunSearch(); }
        Render();
        _days.AutoScrollPosition = Point.Empty;
        return true;
    }

    internal bool ShowToday()
    {
        Today = CurrentDay();
        if (_monthMode)
        {
            if (!ShowMonth(Today, Today)) return false;
            _monthGrid.Focus();
            return true;
        }
        if (!ShowWeek(IsoWeek.Of(Today), Today)) return false;
        DayRow row = _rows.First(r => r.Day == Today);
        _dayPanel.Timeline.ScrollToNow();
        if (NarrowShowsDay) { _dayPanel.FocusHeader(); return true; }
        _days.EnsureVisible(row);
        row.Focus();
        return true;
    }

    /// <summary>Po půlnoci přesune zvýraznění dneška; zobrazený týden se nemění.</summary>
    internal void CheckClock()
    {
        DateOnly today = CurrentDay();
        if (today == Today) { _dayPanel.UpdateNow(SelectedDay == Today, NowMinute()); return; }
        DateOnly previous = Today;
        Today = today;
        foreach (DayRow row in _rows) row.SetToday(row.Day == today);
        // Výběr sleduje dnešek jen tehdy, když byl vybraný dosavadní dnešek a nový den je v zobrazeném týdnu.
        if (SelectedDay == previous && Week.Monday <= today && today <= Week.Sunday) SelectDay(today);
        else BindDay();
        RefreshSidebar();
    }

    // ---- zápis --------------------------------------------------------------------------

    internal void OpenNew(DateOnly day)
    {
        if (_stopping || _book.Frozen) return;
        if (!TryCommit(continueNew: false)) return;
        if (_rows.All(r => r.Day != day)) return;
        SetSelection(day);
        _editor.BeginNew(day);
        PlaceEditor();
        _editor.FocusText();
    }

    /// <summary>
    /// Nová časovaná událost ve formuláři panelu dne: „+ Událost“, Enter na záhlaví dne (výchozí začátek) nebo klik
    /// do volného místa osy (začátek úseku 15 min). Otevření nic neukládá; prázdný koncept se při odchodu zahodí.
    /// </summary>
    internal void OpenNewTimed(DateOnly day, int? start = null)
    {
        if (_stopping || _book.Frozen) return;
        if (!TryCommit(continueNew: false)) return;
        if (day < Week.Monday || day > Week.Sunday) return;
        int minute = start ?? DefaultStart(day);
        _editor.BeginNewTimed(day, minute);
        PlaceEditor();
        _editor.FocusText();
        if (start == null) _dayPanel.Timeline.ScrollToMinute(Math.Max(0, minute - 60));
    }

    /// <summary>Výchozí začátek nové události: u dneška nejbližší čtvrthodina (nejpozději 23:45), jinak 09:00.</summary>
    private int DefaultStart(DateOnly day)
    {
        if (day != CurrentDay()) return 9 * 60;
        int next = (NowMinute() + TimelineScale.SnapMinutes - 1) / TimelineScale.SnapMinutes * TimelineScale.SnapMinutes;
        return Math.Min(next, TimelineLayout.Day - TimelineScale.SnapMinutes);
    }

    internal void OpenEdit(Guid id, DateOnly hostDay)
    {
        if (_stopping || _book.Frozen) return;
        if (_editor.Active && _editor.NoteId == id) { _editor.FocusText(); return; }
        if (!TryCommit(continueNew: false)) return;
        CalendarNote? note = _book.Document.Find(id);
        if (note == null) return;
        // Pokračování se upravuje ve vybraném dni se skutečným začátkem.
        if (!note.Covers(hostDay)) hostDay = note.From;
        if (_rows.All(r => r.Day != hostDay)) return;
        SetSelection(hostDay);
        _editor.BeginEdit(note, hostDay);
        PlaceEditor();
        _editor.FocusText();

    }

    /// <summary>
    /// Umístí editor do panelu dne. V úzkém okně se zobrazí panel s editorem. Přesun koncept nemění ani neukládá; odložená obsluha
    /// předchozího umístění ho nepotvrdí (<see cref="NoteEditor.Generation"/>).
    /// </summary>
    private void PlaceEditor()
    {
        _movingEditor = true;
        try
        {
            _editor.Moved();
            SetSelection(_editor.HostDay);
            _dayPanel.AttachEditor(_editor);
            if (_monthMode) UpdateSurfaceVisibility();
            if (_narrow && !_narrowDay) { _narrowDay = true; ApplyPanels(false); }
        }
        finally { _movingEditor = false; }
    }

    /// <summary>
    /// Uloží rozepsaný zápis jako úplný <see cref="NoteDraft"/> (text, data, druh, čas a podrobnosti). Prázdný nový
    /// zápis se zahodí, prázdný text úpravy bez jiných změn nic nezmění. Vrací false, pokud se uložení nepodařilo;
    /// editor pak zůstává otevřený se všemi rozepsanými údaji a nic se nezapíše.
    /// </summary>
    internal bool TryCommit(bool continueNew)
    {
        if (!_editor.Active) return true;
        ResolveDateWords();
        string text = NoteRules.Clean(_editor.Draft);
        DateOnly host = _editor.HostDay;
        bool timed = _editor.Timed;
        bool hadFocus = _editor.ContainsFocus || ActiveLeaf() == null;
        if (_editor.Mode == EditorMode.New)
        {
            if (!_editor.HasContent)
            {
                CloseEditor();
                if (timed && hadFocus && !_stopping && Visible) _dayPanel.FocusHeader();
                return true;
            }
            if (text.Length == 0)
            {
                _editor.TextField.InvalidInput = true;
                return Fail("Doplňte název nebo text poznámky. Změny zůstávají v editoru.", _editor.TextField);
            }
            if (!ReadDraft(text, report: true, out NoteDraft draft)) return false;
            BookResult added = _book.Add(draft);
            if (!added.Success) return Fail(added.Error!, _editor.TextField);
            ShowMessage(null);
            if (continueNew && !_stopping && !timed)
            {
                _editor.Continue();
                Render();
                _editor.FocusText();
                return true;
            }
            CloseEditor();
            AfterSave(added.Note!, host, focus: timed && (hadFocus || continueNew));
            return true;
        }

        Guid id = _editor.NoteId!.Value;
        CalendarNote? original = _book.Document.Find(id);
        if (text.Length == 0)
        {
            // Prázdný text úpravu nezmění ani nesmaže; ostatní změny (čas, datum, podrobnosti) se ale nezahodí potichu.
            if (original != null && ReadDraft(original.Text, report: false, out NoteDraft same) && Normalized(same) == NoteRules.Draft(original))
            {
                CloseEditor();
                Render();
                ShowMessage("Prázdný text se neuložil. Poznámka zůstala beze změny.");
                FocusNote(id, host);
                return true;
            }
            _editor.TextField.InvalidInput = true;
            return Fail("Text nesmí být prázdný. Ostatní změny zůstávají v editoru; text doplňte, nebo úpravu zrušte klávesou Esc.", _editor.TextField);
        }
        if (!ReadDraft(text, report: true, out NoteDraft edited)) return false;
        BookResult updated = _book.Update(id, edited);
        if (!updated.Success) return Fail(updated.Error!, _editor.TextField);
        ShowMessage(null);
        CloseEditor();
        // Dosavadní chování poznámek bez času: po úpravě fokus na poznámce. U události jen, když fokus byl v editoru.
        AfterSave(updated.Note!, host, focus: !timed || hadFocus || continueNew);
        return true;
    }

    private static NoteDraft Normalized(NoteDraft draft) =>
        draft with { Text = NoteRules.Clean(draft.Text), Detail = NoteRules.CleanDetail(draft.Detail) };

    /// <summary>
    /// Po uložení ukáže záznam tam, kam patří (jednoznačné pravidlo pro změnu data): zůstává-li v dni editoru, vybere
    /// se ten den; jinak jeho první den v zobrazeném týdnu; leží-li celý mimo zobrazený týden, přejde se na týden jeho
    /// prvního dne.
    /// </summary>
    private void AfterSave(CalendarNote note, DateOnly host, bool focus)
    {
        DateOnly target = note.Covers(host) ? host : note.From;
        if (!note.Overlaps(Week.Monday, Week.Sunday))
        {
            if (!ShowWeek(IsoWeek.Of(note.From), note.From)) return;
            if (focus) FocusNote(note.Id, note.From);
            return;
        }
        if (target < Week.Monday || target > Week.Sunday) target = note.From < Week.Monday ? Week.Monday : note.From;
        SetSelection(target);
        Render();
        if (focus) FocusNote(note.Id, target);
    }

    /// <summary>Úplný koncept z polí editoru. S <paramref name="report"/> ukáže chybu, zvýrazní pole a nechá údaje beze změny.</summary>
    private bool ReadDraft(string text, bool report, out NoteDraft draft)
    {
        draft = null!;
        DateOnly from = _editor.HostDay;
        if (!DateText.TryParse(_editor.FromField.Text, FromReference(), out from))
            return Reject(report, _editor.FromField, (_editor.Timed ? "Datum" : "Datum „od“") + " zadejte jako den a měsíc, například 5. 12. nebo 5. 12. 2026.");
        DateOnly? to = null;
        if (!string.IsNullOrWhiteSpace(_editor.ToField.Text))
        {
            if (!DateText.TryParse(_editor.ToField.Text, from, out DateOnly parsed))
                return Reject(report, _editor.ToField, "Datum „do“ zadejte jako den a měsíc, například 5. 12. nebo 5. 12. 2026.");
            to = parsed;
        }
        TimeSlot? time = null;
        if (_editor.Timed && !_editor.AllDay)
        {
            if (!ReadTime(report, from, to ?? from, out TimeSlot slot)) return false;
            time = slot;
            to = from.AddDays((slot.EndMinute - 1) / 1440);
        }
        string? detail = NoteRules.CleanDetail(_editor.DetailText);
        if (detail is { Length: > CalendarNote.MaxDetailLength })
            return Reject(report, _editor.DetailField, $"Podrobnosti mají {detail.Length.ToString("#,0", DateText.Czech)} znaků, " +
                $"povoleno je nejvýše {CalendarNote.MaxDetailLength.ToString("#,0", DateText.Czech)}. " +
                "Zkraťte je; nic se nezkrátilo ani neuložilo.");
        draft = new NoteDraft(text, from, to ?? from, _editor.Kind, time, detail, _editor.AllDay);
        return true;
    }

    /// <summary>Čas z polí začátku a délky musí souhlasit s koncovým datem a časem.</summary>
    private bool ReadTime(bool report, DateOnly from, DateOnly to, out TimeSlot slot)
    {
        slot = default;
        if (!TimeText.TryParseStart(_editor.StartField.Text, out int start))
            return Reject(report, _editor.StartField, "Začátek zadejte jako čas 0:00–23:59, například 9, 9:30 nebo 930.");
        if (!TimeText.TryParseDuration(_editor.DurationField.Text, out int duration, CalendarNote.MaxDays * 1440))
            return Reject(report, _editor.DurationField, "Délku zadejte v celých minutách, například 45, 1:30, 1,5 h nebo 1 h 30 min.");
        string end = _editor.EndField.Text.Trim();
        if (end.Length == 0) return Reject(report, _editor.EndField, "Doplňte čas konce.");
        if (end.Length > 0)
        {
            if (!TimeText.TryParseEnd(end, out int endMinute))
                return Reject(report, _editor.EndField, "Konec zadejte jako čas 0:00–24:00, například 10:30; 24:00 je konec dne.");
            if (!TimeText.Range(from, to, start, endMinute, out TimeSlot byEnd)) return Reject(report, _editor.EndField, TimeText.EndBeforeStart);
            if (byEnd.DurationMinutes != duration) return Reject(report, _editor.EndField, "Konec a délka si neodpovídají. Upravte jeden z nich.");
        }

        slot = new TimeSlot(start, duration);
        return true;
    }

    private bool Reject(bool report, Control field, string message)
    {
        if (!report) return false;
        if (field is FluentTextBox box) box.InvalidInput = true;
        if (_editor.Timed || field == _editor.DetailField) _editor.SetProblem(message, field);
        return Fail(message, field);
    }

    /// <summary>Rok pro „od“ bez roku: od začátku roku původního začátku poznámky.</summary>
    private DateOnly FromReference() =>
        _editor.NoteId is Guid id && _book.Document.Find(id) is { } original ? new DateOnly(original.From.Year, 1, 1) : _editor.HostDay;

    /// <summary>
    /// Nahradí slovo v polích „od“ a „do“ (zítra, pátek, +3 …) skutečným datem, aby bylo vidět, co se
    /// uloží. „dnes“, „zítra“ a „pozítří“ se počítají od skutečného dneška. Název dne a +N se v „od“
    /// počítají ode dne, do kterého se zapisuje, v „do“ od začátku poznámky. Neplatný text zůstává
    /// beze změny a ohlásí se až při uložení jako dosud.
    /// </summary>
    private void ResolveDateWords()
    {
        if (!_editor.Active) return;
        DateOnly today = CurrentDay(), start = _editor.HostDay;
        if (DateText.TryParseWord(_editor.FromField.Text, _editor.HostDay, today, out DateOnly from)) ShowDate(_editor.FromField, from);
        if (!DateText.TryParse(_editor.FromField.Text, FromReference(), out start)) return;
        if (DateText.TryParseWord(_editor.ToField.Text, start, today, out DateOnly to)) ShowDate(_editor.ToField, to);
    }

    private static void ShowDate(FluentTextBox field, DateOnly date)
    {
        field.Text = DateText.Full(date);
        field.SelectionStart = field.TextLength;
    }

    private bool Fail(string error, Control focus)
    {
        ShowMessage(error, error: true);
        int generation = _editor.Generation;
        if (!_stopping && _editor.Active && Visible)
            Post(() => { if (_editor.Active && _editor.Generation == generation && !_editor.ContainsFocus) focus.Focus(); });
        return false;
    }

    internal void CancelEdit()
    {
        if (!_editor.Active) return;
        Guid? id = _editor.NoteId;
        DateOnly host = _editor.HostDay;
        CloseEditor();
        if (_messageIsError && _book.CanSave) ShowMessage(null);
        if (id is Guid note) FocusNote(note, host);
        else _dayPanel.FocusHeader();
    }

    private void CloseEditor()
    {
        Guid? editedId = _editor.NoteId;
        _editor.End();
        _dayPanel.DetachEditor();
        _days.PerformLayout();
        if (_monthMode)
        {
            UpdateSurfaceVisibility();
            Render();
            if (editedId is Guid id) _monthGrid.FocusEvent(id);
            else _monthGrid.Focus();
        }
    }

    private void CommitOnOutsideClick()
    {
        if (!_editor.Active || _editor.Timed) return;
        int generation = _editor.Generation;
        Post(() =>
        {
            if (_editor.Active && _editor.Generation == generation && !_movingEditor)
                TryCommit(continueNew: false);
        });
    }

    // ---- obnova dat ---------------------------------------------------------------------

    /// <summary>
    /// Prepares closing the module tab (RH-066 RN-02.1) with the editor's own commit: a typed note is saved exactly as on
    /// Enter. When it cannot be saved the reason is returned and the editor keeps the text unchanged.
    /// </summary>
    internal Func<DialogResult>? ConfirmClose;
    internal string? PrepareClose()
    {
        if (HasUnsavedNote && _editor.Timed)
        {
            var answer = ConfirmClose?.Invoke() ?? MessageBox.Show(FindForm(), "Uložit rozpracovanou událost? Volbou Ne změny zahodíte.",
                "Calendar", MessageBoxButtons.YesNoCancel, MessageBoxIcon.Question, MessageBoxDefaultButton.Button3);
            if (answer == DialogResult.Cancel) return "Zavření zrušeno.";
            if (answer == DialogResult.No) { CloseEditor(); return null; }
        }
        return TryCommit(false) ? null : NoticeText ?? "Rozpracovaný záznam nelze uložit.";
    }

    /// <summary>
    /// Zmrazí zápis před obnovou dat. Neprázdný rozepsaný text obnovu odmítne a zůstane
    /// v editoru beze změny; uživatel ho musí nejdřív dokončit nebo zrušit.
    /// </summary>
    /// <summary>SPB-V2-CLEANUP-00: jen čtení – editor obsahuje rozepsaný neuložený text.</summary>
    internal string? SaveForAppClose() => !HasUnsavedNote || TryCommit(false) ? null : NoticeText ?? "Rozpracovaný záznam nelze uložit.";

    internal void DiscardForAppClose() { if (_editor.Active) CloseEditor(); }

    internal bool HasUnsavedNote => _editor.Active && _editor.HasContent;

    internal bool TryFreezeForRestore()
    {
        if (_editor.Active && _editor.HasContent)
        {
            ShowMessage("Před obnovou dat dokončete nebo zrušte rozpracovaný záznam.", error: true);
            return false;
        }
        if (_editor.Active) CloseEditor();
        _book.Frozen = true;
        _copyWeek.Enabled = false;
        _dayPanel.AllDay.AddNote.Enabled = _dayPanel.Header.AddEnabled = false;
        _dayPanel.Timeline.Canvas.CreateEnabled = false;
        ShowMessage("Probíhá obnova dat. Calendar je dočasně jen pro čtení.");
        return true;
    }

    internal void UnfreezeAfterRestore()
    {
        _book.Frozen = false;
        _copyWeek.Enabled = true;
        _dayPanel.AllDay.AddNote.Enabled = _dayPanel.Header.AddEnabled = true;
        _dayPanel.Timeline.Canvas.CreateEnabled = true;
        // Obnova mohla změnit i workspace.json: preference se načtou znovu (a s novou revizí).
        string? layoutError = LoadLayout();
        ShowMessage(layoutError);
    }

    // ---- kopírování týdne -------------------------------------------------------------------

    /// <summary>
    /// Zkopíruje zobrazený týden jako prostý text. Rozepsaný text se nejdřív uloží, aby
    /// schránka odpovídala uloženým poznámkám. Text poznámek se nikam nezapisuje ani neloguje.
    /// </summary>
    internal void ChooseWeek()
    {
        if (_book.Frozen || !TryCommit(false)) return;
        var source = Week;
        using var dialog = new Form
        {
            Text = "Kopírovat týden · " + DateText.WeekRange(source), StartPosition = FormStartPosition.CenterParent,
            MinimizeBox = false, MaximizeBox = false, BackColor = _tokens.Panel, ForeColor = _tokens.Text,
            ClientSize = new Size(540, 420), MinimumSize = new Size(500, 400), AutoScaleMode = AutoScaleMode.Font,
            Font = _font, Padding = new Padding(16)
        };
        var date = new DateTimePicker { Dock = DockStyle.Top, Value = source.Next.Monday.ToDateTime(TimeOnly.MinValue) };
        var heading = new Label { Dock = DockStyle.Top, Height = 50, TextAlign = ContentAlignment.MiddleLeft };
        var list = new ListBox { Dock = DockStyle.Fill, BackColor = _tokens.Panel, ForeColor = _tokens.Text,
            BorderStyle = BorderStyle.None, HorizontalScrollbar = true };
        var duplicates = new CheckBox { Dock = DockStyle.Bottom, Height = 40, Text = "Vytvořit další kopie i pro shodné položky" };
        var apply = new FluentButton { Dock = DockStyle.Bottom, Height = 36, Primary = true,
            Accent = KalendarPalette.Accent(_dark), ForeColor = KalendarPalette.OnAccent(_dark), DialogResult = DialogResult.OK };
        dialog.Controls.AddRange([list, heading, date, duplicates, apply]);
        IsoWeek Target() => IsoWeek.Of(DateOnly.FromDateTime(date.Value));
        void Preview()
        {
            list.Items.Clear();
            apply.Enabled = false;
            try
            {
                var target = Target();
                var plan = _book.PreviewWeek(source, target);
                heading.Text = "Cílový týden " + DateText.WeekRange(target) + " · shody " + plan.Count(p => p.Duplicate);
                foreach (var (draft, duplicate) in plan)
                    list.Items.Add((duplicate ? "Shoda · " : "") + DateText.NoteRange(draft.From, draft.To) + "  " +
                        (draft.AllDay ? "Celý den" : draft.Time is { } time ? TimeText.FormatSlot(time) : "Poznámka") + "  " + draft.Text);
                int count = plan.Count(p => !p.Duplicate || duplicates.Checked);
                apply.Text = $"Kopírovat ({count})";
                apply.Enabled = count > 0;
            }
            catch (ArgumentOutOfRangeException) { heading.Text = "Zvolte bližší týden."; }
        }
        date.ValueChanged += (_, _) => { duplicates.Checked = false; Preview(); };
        duplicates.CheckedChanged += (_, _) => Preview();
        Preview();
        if (dialog.ShowDialog(FindForm()) != DialogResult.OK) return;
        var result = _book.CopyWeek(source, Target(), duplicates.Checked);
        if (!result.Success) ShowMessage(result.Error, error: true);
        else ShowWeek(Target());
    }

    internal bool CopyWeek()
    {
        if (_book.Frozen) return false;
        if (!TryCommit(continueNew: false)) return false;
        try
        {
            SetClipboard(WeekText.Build(Week, _book.Document));
        }
        catch (ExternalException)
        {
            ShowMessage("Schránka je právě obsazená jinou aplikací. Zkuste kopírování znovu.", error: true);
            return false;
        }
        ShowMessage("Týden zkopírován.");
        return true;
    }

    // ---- mazání -------------------------------------------------------------------------

    internal bool Delete(Guid id)
    {
        if (!TryCommit(continueNew: false)) return false;
        NoteLine? focused = _rows.SelectMany(r => r.Lines).FirstOrDefault(l => l.Note.Id == id && l.Focused);
        DateOnly day = focused?.Day ?? _rows.FirstOrDefault(r => r.Lines.Any(l => l.Note.Id == id))?.Day ?? SelectedDay;
        bool fromDayPanel = focused == null && _dayPanel.ContainsFocus;
        BookResult result = _book.Delete(id);
        if (!result.Success) { ShowMessage(result.Error, error: true); return false; }
        Render();
        ShowMessage(result.Note!.IsMultiDay ? "Vícedenní poznámka byla smazána celá." : "Poznámka byla smazána.");
        if (fromDayPanel || NarrowShowsDay) _dayPanel.FocusHeader();
        else _rows.FirstOrDefault(r => r.Day == day)?.Focus();
        return true;
    }

    /// <summary>Smazání z prvku (řádek, blok osy, nabídka): po smazání zůstane fokus v panelu, odkud akce přišla.</summary>
    private bool DeleteFrom(INoteView view)
    {
        bool dayPanel = view is EventItem || view is Control control && _dayPanel.Contains(control);
        if (!Delete(view.Note.Id)) return false;
        if (dayPanel) _dayPanel.FocusHeader();
        return true;
    }

    internal bool Undo()
    {
        if (!TryCommit(continueNew: false)) return false;
        CalendarNote? note = _book.Undoable;
        BookResult result = _book.Undo();
        if (!result.Success) { ShowMessage(result.Error, error: true); return false; }
        ShowMessage("Poznámka byla vrácena.");
        Render();
        if (note != null)
        {
            DateOnly day = note.From < Week.Monday ? Week.Monday : note.From;
            FocusNote(note.Id, day);
        }
        return true;
    }

    private void UpdateUndo()
    {
        bool available = _book.Undoable != null;
        if (_undo.Visible != available)
        {
            _undo.Visible = available;
            if (!available && !_messageIsError && _message.Text.Contains("smazána", StringComparison.Ordinal)) ShowMessage(null);
            else _notice.Visible = _undo.Visible || !string.IsNullOrEmpty(_message.Text);
        }
        if (available) { _undo.Text = $"Vrátit ({Math.Ceiling(_book.UndoRemaining.TotalSeconds):0} s)"; _undoTimer.Start(); }
        else _undoTimer.Stop();
    }

    // ---- klávesnice -----------------------------------------------------------------------

    private void OnItemKey(Control item, KeyEventArgs e)
    {
        if (e.KeyCode is Keys.Up or Keys.Down)
        {
            var order = new List<Control>();
            foreach (DayRow row in _rows)
            {
                order.Add(row);
                order.AddRange(row.Lines.Where(l => l.Visible));
                if (row.More.Visible) order.Add(row.More);
            }
            int index = order.IndexOf(item) + (e.KeyCode == Keys.Down ? 1 : -1);
            if (index >= 0 && index < order.Count)
            {
                order[index].Focus();
                _days.EnsureVisible(order[index]);
            }
            e.Handled = true;
        }
        // Akce mohou překreslit týden a zrušit právě zpracovávaný prvek: provedou se až po klávese.
        else if (e.KeyCode == Keys.Enter && item is DayRow or NoteLine)
        {
            if (item is DayRow row) { DateOnly day = row.Day; Post(() => ShowDayOf(day)); }
            else if (item is NoteLine line) { DateOnly day = line.Day; Post(() => ShowDayOf(day)); }
            e.Handled = true;
        }
    }

    protected override bool ProcessCmdKey(ref Message msg, Keys keyData)
    {
        bool typing = ActiveLeaf() is TextBoxBase;
        switch (keyData)
        {
            // V malém měsíci mění Page Up a Page Down měsíc, ne týden.
            case Keys.PageUp when !_month.Focused: if (_monthMode) ShiftMonth(-1); else ShowWeek(Week.Previous); return true;
            case Keys.PageDown when !_month.Focused: if (_monthMode) ShiftMonth(1); else ShowWeek(Week.Next); return true;
            case Keys.Alt | Keys.Left: if (_monthMode) ShiftMonth(-1); else ShowWeek(Week.Previous); return true;
            case Keys.Alt | Keys.Right: if (_monthMode) ShiftMonth(1); else ShowWeek(Week.Next); return true;
            case (Keys.Control | Keys.Home) or (Keys.Alt | Keys.Home): ShowToday(); return true;
            case Keys.Control | Keys.F: _search.Focus(); _search.SelectAll(); return true;
            case Keys.Control | Keys.Shift | Keys.C: CopyWeek(); return true;
            case Keys.Escape when _overflowMenu.Visible: _overflowMenu.Close(); return true;
            case Keys.Escape when _search.Focused && _search.TextLength > 0: _search.Text = ""; RunSearch(); return true;
            case Keys.Enter or Keys.Down when _search.Focused && _search.TextLength > 0:
                if (_searchDelay.Enabled) RunSearch();
                if (_resultItems.Count == 0) return true;
                if (keyData == Keys.Enter) OpenResult(_resultItems[0].Note, _searchFirst); else _resultItems[0].Focus();
                return true;
            case Keys.Control | Keys.Z when !typing && _dayPanel.ContainsFocus && _book.Undoable != null: Undo(); return true;
            case Keys.F6: CycleRegion(1); return true;
            case Keys.Shift | Keys.F6: CycleRegion(-1); return true;
        }
        return base.ProcessCmdKey(ref msg, keyData);
    }

    /// <summary>F6 / Shift+F6: malý měsíc v sidebaru, měsíc nebo týden (vč. pruhů) a panel dne; skryté panely se přeskočí.</summary>
    internal void CycleRegion(int step)
    {
        var regions = new List<(Control Scope, Action Focus)> { (_sidebar, () => _month.Focus()) };
        if (_monthGrid.Visible)
        {
            regions.Add((_monthGrid, () => _monthGrid.Focus()));
        }
        else
        {
            if (_split.Panels != RatioSplitPanels.Second)
                regions.Add((_split.First, () =>
                {
                    if (_results.Visible) { if (_resultItems.Count > 0) _resultItems[0].Focus(); else _search.Focus(); return; }
                    DayRow? row = _rows.FirstOrDefault(r => r.Day == SelectedDay);
                    if (row == null) return;
                    _days.EnsureVisible(row);
                    row.Focus();
                }));
            if (_split.Panels != RatioSplitPanels.First) regions.Add((_dayPanel, _dayPanel.FocusHeader));
        }
        int current = regions.FindIndex(r => r.Scope.ContainsFocus);
        int next = current < 0 ? (step > 0 ? 1 : regions.Count - 1) : (current + step + regions.Count) % regions.Count;
        regions[Math.Clamp(next, 0, regions.Count - 1)].Focus();
    }

    private Control? ActiveLeaf()
    {
        Control? active = ActiveControl;
        while (active is ContainerControl container && container.ActiveControl != null) active = container.ActiveControl;
        return active;
    }

    /// <summary>Vrátí fokus na položku v denním panelu, případně na jeho záhlaví.</summary>
    private void FocusNote(Guid id, DateOnly day)
    {
        if (SelectedDay == day && _split.Panels != RatioSplitPanels.First && !_dayPanel.FocusNote(id))
            _dayPanel.FocusHeader();
    }

    // ---- zprávy -------------------------------------------------------------------------

    private void ShowMessage(string? text, bool error = false)
    {
        if (text == null && !_book.CanSave && _book.BlockReason != null) { text = _book.BlockReason; error = true; }
        _messageIsError = error && text != null;
        FitMessage();
        _message.Text = text ?? "";
        _message.ForeColor = _messageIsError ? _tokens.Error : _tokens.Muted;
        _message.AccessibleRole = _messageIsError ? AccessibleRole.Alert : AccessibleRole.StaticText;
        _notice.Visible = text != null || _undo.Visible;
    }

    /// <summary>
    /// Šířka zalamování hlášky podle pracovní plochy, ne podle skrytého pruhu: skrytý pruh má nulovou šířku
    /// a dlouhá hláška by se zalomila po 100 px a řádek by si ponechal jejich výšku.
    /// </summary>
    private void FitMessage()
    {
        int width = (_notice.Parent?.ClientSize.Width ?? _notice.ClientSize.Width) - _notice.Padding.Horizontal - _undo.Width - 24;
        Size limit = new(Math.Max(100, width), 0);
        if (_message.MaximumSize != limit) _message.MaximumSize = limit;
    }

    // ---- motiv, viditelnost a ukončení -----------------------------------------------

    public void ApplyTheme(HubTheme theme)
    {
        _dark = theme == HubTheme.Dark;
        _tokens = ControlTokens.For(_dark);
        Color accent = KalendarPalette.Accent(_dark);
        BackColor = _tokens.Canvas;
        ForeColor = _tokens.Text;
        _sidebar.ApplyTheme(_dark);
        _header.BackColor = _tokens.Canvas;
        _weekTitle.ForeColor = _tokens.Text;
        _weekRange.ForeColor = _tokens.Muted;
        _notice.BackColor = _tokens.Panel;
        _message.ForeColor = _messageIsError ? _tokens.Error : _tokens.Muted;
        _days.BackColor = _tokens.Canvas;
        _weekBars.ApplyTheme(_tokens, _dark);
        _backdrop.ApplyTheme(_dark);
        _split.ApplyTheme(_tokens, accent);
        _split.First.BackColor = _tokens.Canvas;
        _split.Second.BackColor = _tokens.Canvas;
        _dayPanel.ApplyTheme(_tokens, _dark);
        _monthGrid.ApplyTheme(_tokens, _dark);
        _viewSwitch.BackColor = _tokens.Canvas;
        _viewDay.ForeColor = _tokens.Muted;
        UpdateViewButtons();
        UpdateModeButtons();
        _overflowMenu.BackColor = _tokens.Raised;
        _overflowMenu.ForeColor = _tokens.Text;
        _overflowMenu.Renderer = new MenuRenderer(_tokens, accent);
        foreach (FluentButton button in new[] { _previous, _todayButton, _next, _copyWeek })
        {
            button.BackColor = _tokens.Panel; button.ForeColor = _tokens.Text; button.Accent = accent; button.Invalidate();
        }
        _undo.Accent = accent; _undo.ForeColor = KalendarPalette.OnAccent(_dark); _undo.BackColor = _tokens.Panel; _undo.Invalidate();
        _search.BackColor = _tokens.Panel; _search.ForeColor = _tokens.Text; _search.Accent = accent; _search.Invalidate();
        _editor.ApplyTheme(_tokens, _dark);
        _menu.BackColor = _tokens.Raised;
        _menu.ForeColor = _tokens.Text;
        _menu.Renderer = new MenuRenderer(_tokens, accent);
        CopyMenu.Renderer = _menu.Renderer;
        CopyMenu.BackColor = _tokens.Raised;
        foreach (ToolStripItem item in CopyMenu.Items) item.ForeColor = _tokens.Text;
        foreach (ToolStripItem item in _menu.Items) { item.BackColor = _tokens.Raised; item.ForeColor = _tokens.Text; }
        foreach (DayRow row in _rows) row.ApplyTheme(_tokens, _dark);
        _month.ApplyTheme(_tokens, _dark);
        _legend.ApplyTheme(_tokens, _dark, _small);
        _sidebarBody.BackColor = _tokens.Panel;
        _modeSwitch.BackColor = _tokens.Panel;
        _nameDay.ForeColor = _tokens.Muted;
        _upcomingTitle.ForeColor = _tokens.Text;
        _upcomingEmpty.ForeColor = _tokens.Muted;
        foreach (NoteItem item in _upcoming) item.ApplyTheme(_tokens, _dark, _font, _small);
        _results.BackColor = _tokens.Canvas;
        _resultsTitle.ForeColor = _tokens.Text;
        foreach (NoteItem item in _resultItems) item.ApplyTheme(_tokens, _dark, _font, _small);
    }

    protected override void OnVisibleChanged(EventArgs e)
    {
        base.OnVisibleChanged(e);
        // Návrat Domů skryje modul: neprázdný text se uloží. Při chybě zůstane v editoru.
        if (!Visible && _editor.Active && !_editor.Timed && !_stopping) TryCommit(continueNew: false);
        // Skrytý modul nespouští časovač hodin ani čáru času; po zobrazení se stav hned dorovná.
        if (!Visible || _stopping) _clock.Stop();
        else { _clock.Start(); CheckClock(); }
        // Při otevření modulu patří fokus vybranému dni (na začátku dnešku), ne prvnímu prvku v pořadí tabulátoru.
        if (Visible && !_stopping) Post(() =>
        {
            if (!Visible || _editor.Active || ContainsFocus && ActiveLeaf() is not MiniMonth) return;
            if (NarrowShowsDay) { _dayPanel.FocusHeader(); return; }
            (_rows.FirstOrDefault(r => r.Day == SelectedDay) ?? _rows.FirstOrDefault(r => r.Day == Today) ?? _rows.FirstOrDefault())?.Focus();
        });
    }

    /// <summary>
    /// Při zavírání uloží rozepsaný text. Pokud to nejde, nabídne jeho zkopírování; vrácený
    /// Task skončí až po odpovědi. Očekávaná chyba uložení nevyvolá výjimku.
    /// </summary>
    public Task StopAsync() => _shutdown ??= StopCore();

    private Task StopCore()
    {
        _clock.Stop();
        _undoTimer.Stop();
        bool hasDraft = _editor.Active && _editor.HasContent;
        _stopping = true;
        if (!hasDraft || TryCommit(continueNew: false)) { _editor.End(); return Task.CompletedTask; }
        // Nouzová kopie obsahuje celý koncept: text, datum, čas, druh i podrobnosti (CAL-S3).
        string text = _editor.Summary();
        string error = NoticeText ?? "Calendar se nepodařilo uložit.";
        if (!IsHandleCreated) return Task.CompletedTask;
        var done = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        BeginInvoke(() =>
        {
            try
            {
                if (_offerCopy(text, error)) SetClipboard(text);
            }
            catch (ExternalException) { }
            catch (ThreadStateException) { }
            finally { done.TrySetResult(); }
        });
        return done.Task;
    }

    private bool OfferCopy(string text, string error) =>
        MessageBox.Show(FindForm(), "Rozepsanou poznámku se nepodařilo uložit.\n\n" + error +
            "\n\nZkopírovat všechny její údaje do schránky?", "Calendar", MessageBoxButtons.YesNo, MessageBoxIcon.Warning) == DialogResult.Yes;

    private void Post(Action action)
    {
        if (IsHandleCreated && !IsDisposed) BeginInvoke(action);
        else action();
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing)
        {
            _clock.Dispose(); _undoTimer.Dispose(); _searchDelay.Dispose(); _tips.Dispose(); CopyMenu.Dispose(); _menu.Dispose(); _overflowMenu.Dispose();
            _backdrop.Dispose();
            if (_editor.Parent == null) _editor.Dispose();
        }
        base.Dispose(disposing);
        if (disposing)
        {
            _font.Dispose(); _bold.Dispose(); _small.Dispose(); _titleFont.Dispose(); _subFont.Dispose();
            _previous.Font.Dispose();
        }
    }

    private sealed class MenuRenderer : ToolStripProfessionalRenderer
    {
        private readonly Color _text;
        public MenuRenderer(ControlTokens tokens, Color accent) : base(new MenuColors(tokens, accent)) => _text = tokens.Text;
        protected override void OnRenderItemText(ToolStripItemTextRenderEventArgs e)
        {
            e.TextColor = _text;
            base.OnRenderItemText(e);
        }
    }

    private sealed class MenuColors(ControlTokens tokens, Color accent) : ProfessionalColorTable
    {
        private Color Hover => KalendarPalette.Blend(tokens.Raised, accent, 18);
        public override Color ToolStripDropDownBackground => tokens.Raised;
        public override Color ImageMarginGradientBegin => tokens.Raised;
        public override Color ImageMarginGradientMiddle => tokens.Raised;
        public override Color ImageMarginGradientEnd => tokens.Raised;
        public override Color MenuBorder => tokens.Border;
        public override Color MenuItemBorder => accent;
        public override Color MenuItemSelected => Hover;
        public override Color MenuItemSelectedGradientBegin => Hover;
        public override Color MenuItemSelectedGradientEnd => Hover;
        public override Color SeparatorDark => tokens.Border;
    }
}

/// <summary>Svislý seznam sedmi dní s posuvem; každý den má výšku podle svého obsahu.</summary>
internal sealed class DaysPanel : Panel
{
    public DaysPanel()
    {
        AutoScroll = true;
        DoubleBuffered = true;
    }

    [System.ComponentModel.DesignerSerializationVisibility(System.ComponentModel.DesignerSerializationVisibility.Hidden)]
    public DayRow[] Rows { get; set; } = [];

    [System.ComponentModel.DesignerSerializationVisibility(System.ComponentModel.DesignerSerializationVisibility.Hidden)]
    public WeekBarStrip? BarStrip { get; set; }

    protected override void OnLayout(LayoutEventArgs levent)
    {
        int width = ClientSize.Width;
        if (BarStrip != null && width > 0)
        {
            int logical = (int)Math.Round(width / (DeviceDpi / 96f));
            BarStrip.UpdateLaneLimit(logical);
        }
        int strip = BarStrip is { Visible: true } ? BarStrip.PreferredWidth : 0;
        int rowWidth = Math.Max(LogicalToDeviceUnits(120), width - strip);
        int total = Rows.Sum(r => r.PreferredHeightFor(rowWidth));
        if (total > ClientSize.Height && !VerticalScroll.Visible)
        {
            width = Math.Max(1, width - SystemInformation.VerticalScrollBarWidth);
            rowWidth = Math.Max(LogicalToDeviceUnits(120), width - strip);
        }
        int originY = AutoScrollPosition.Y;
        int y = originY;
        foreach (DayRow row in Rows)
        {
            int height = row.PreferredHeightFor(rowWidth);
            row.SetBounds(strip, y, rowWidth, height);
            y += height;
        }
        int totalHeight = Math.Max(ClientSize.Height, y - originY);
        if (BarStrip != null)
        {
            if (strip > 0)
            {
                BarStrip.SetBounds(0, originY, strip, totalHeight);
                BarStrip.UpdateRowBounds(Rows, originY);
            }
            else
            {
                BarStrip.SetBounds(0, originY, 0, 0);
            }
        }
        AutoScrollMinSize = new Size(0, y - originY);
        base.OnLayout(levent); // ScrollableControl teprve zde přepočítá posuvník podle umístěných řádků
    }

    /// <summary>Posune týden tak, aby byl prvek (i vnořený v řádku dne) celý vidět.</summary>
    public void EnsureVisible(Control control)
    {
        PerformLayout();
        Rectangle bounds = RectangleToClient(control.RectangleToScreen(control.ClientRectangle));
        int margin = LogicalToDeviceUnits(8), offset = -AutoScrollPosition.Y;
        if (bounds.Bottom + margin > ClientSize.Height) offset += bounds.Bottom + margin - ClientSize.Height;
        if (bounds.Top - margin < 0) offset += bounds.Top - margin;
        if (offset != -AutoScrollPosition.Y) AutoScrollPosition = new Point(0, Math.Max(0, offset));
    }

    // Fokus vnořeného prvku nesmí posouvat podle výchozího chování; posun řídí EnsureVisible.
    protected override Point ScrollToControl(Control activeControl) => AutoScrollPosition;
}
