using System.Runtime.InteropServices;
using RadimHub.Contracts;
using RadimHub.Controls;
using RadimHub.Modules.Kalendar.Data;

namespace RadimHub.Modules.Kalendar.UI;

/// <summary>
/// Pracovní plocha Kalendáře: sidebar, záhlaví týdne a sedm řádků dní s rychlým zápisem.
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
    private readonly WorkspaceBackdrop _backdrop;
    private readonly ModuleSidebar _sidebar;
    private readonly TableLayoutPanel _header = new();
    private readonly Label _weekTitle = new();
    private readonly Label _weekRange = new();
    private readonly FluentButton _previous = new();
    private readonly FluentButton _todayButton = new();
    private readonly FluentButton _next = new();
    private readonly FluentButton _copyWeek = new();
    private readonly FluentTextBox _search = new();
    private readonly TableLayoutPanel _notice = new();
    private readonly Label _message = new();
    private readonly FluentButton _undo = new();
    private readonly ToolTip _tips = new();
    private readonly ContextMenuStrip _menu = new();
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
    private ControlTokens _tokens = ControlTokens.Dark;
    private bool _dark = true;
    private bool _stopping;
    private bool _messageIsError;
    private Task? _shutdown;

    public KalendarWorkspace(string dataDirectory, TimeProvider time, Func<string, string, bool>? offerCopy = null,
        Func<IDisposable>? enterWriter = null)
    {
        _time = time;
        _offerCopy = offerCopy ?? OfferCopy;
        _book = new CalendarBook(new CalendarStore(dataDirectory, enterWriter), time);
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
            row.AddRequested += (_, _) => Post(() => OpenNew(row.Day));
            row.NoteCreated += (_, line) => WireLine(line);
            row.NoteBound += (_, line) => UpdateTip(line);
            row.NoteRemoved += (_, line) => { _tips.SetToolTip(line, null); _lineTips.Remove(line); };
            row.KeyDown += (_, e) => OnItemKey(row, e);
            // Tooltip mostu jen nad záhlavím dne, ne nad poznámkami.
            row.HeaderHoverChanged += (_, _) =>
                _tips.SetToolTip(row, row.HeaderHovered && row.IsBridge ? DayInfo.BridgeTip : null);
            _rows[i] = row;
            _days.Controls.Add(row);
        }
        _days.Rows = _rows;
        // RN-05: společný motiv pracovní plochy ve volném místě pod posledními poznámkami týdne.
        _backdrop = new WorkspaceBackdrop(_days, KalendarModule.Id, () => _rows.SelectMany(row =>
            row.OccupiedAreas.Select(area => new Rectangle(area.X + row.Left, area.Y + row.Top, area.Width, area.Height))));
        foreach (DayRow row in _rows) row.Backdrop = _backdrop;
        _days.Name = "Days";
        _days.AccessibleName = "Dny týdne";
        _editor.Submit += (_, _) => TryCommit(continueNew: true);
        _editor.Cancel += (_, _) => CancelEdit();
        _editor.Leave += (_, _) => Post(() => { if (_editor.Active && !_editor.ContainsFocus) TryCommit(continueNew: false); });
        _editor.FromField.Leave += (_, _) => ResolveDateWords();
        _editor.ToField.Leave += (_, _) => ResolveDateWords();

        _menu.Items.Add(new ToolStripMenuItem("Upravit", null, (_, _) => { if (_menu.SourceControl is NoteLine l) OpenEdit(l.Note.Id, l.Day); }) { Name = "MenuEdit" });
        _menu.Items.Add(new ToolStripMenuItem("Smazat", null, (_, _) => { if (_menu.SourceControl is NoteLine l) Delete(l.Note.Id); }) { Name = "MenuDelete", ShortcutKeyDisplayString = "Delete" });

        var work = new TableLayoutPanel { Dock = DockStyle.Fill, Margin = Padding.Empty, ColumnCount = 1, RowCount = 3 };
        work.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        work.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        work.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        work.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
        work.Controls.Add(_header, 0, 0);
        work.Layout += (_, _) => FitSearch();
        work.Controls.Add(_notice, 0, 1);
        work.SizeChanged += (_, _) => FitMessage();
        var content = new Panel { Dock = DockStyle.Fill, Margin = Padding.Empty, Name = "Content" };
        content.Controls.Add(_days);
        content.Controls.Add(_results);
        work.Controls.Add(content, 0, 2);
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
        foreach (Control surface in new Control[] { layout, work, content, _header, _weekTitle, _weekRange, _notice, _message, _days, _sidebar, _sidebarBody, _nameDay, _upcomingTitle, _upcomingEmpty, _legend, _results, _resultsTitle })
            surface.MouseDown += (_, _) => CommitOnOutsideClick();

        _clock.Tick += (_, _) => CheckClock();
        _undoTimer.Tick += (_, _) => UpdateUndo();

        CalendarLoad load = _book.Open();
        Today = CurrentDay();
        Week = IsoWeek.Of(Today);
        _month.ShowMonth(Today, Today);
        if (load.Error != null) ShowMessage(load.Error, error: true);
        else ShowMessage(null);
        Render();
        ApplyTheme(HubTheme.Dark);
        ResumeLayout();
        _clock.Start();
    }

    // ---- stav pro testy a modul ---------------------------------------------------------

    internal CalendarBook Book => _book;
    internal NoteEditor Editor => _editor;
    internal IReadOnlyList<DayRow> Rows => _rows;
    internal IsoWeek Week { get; private set; }
    internal DateOnly Today { get; private set; }
    internal string? NoticeText => _notice.Visible ? _message.Text : null;
    internal bool MessageIsError => _notice.Visible && _messageIsError;
    internal bool UndoVisible => _notice.Visible && _undo.Visible;
    internal FluentButton UndoButton => _undo;
    internal FluentTextBox SearchBox => _search;
    internal Label WeekTitle => _weekTitle;
    internal Label WeekRange => _weekRange;
    internal DaysPanel DaysView => _days;
    internal ContextMenuStrip NoteMenu => _menu;
    internal FluentButton CopyWeekButton => _copyWeek;
    /// <summary>Zápis do schránky; testy ho mohou nahradit, aby nezávisely na sdílené schránce systému.</summary>
    [System.ComponentModel.DesignerSerializationVisibility(System.ComponentModel.DesignerSerializationVisibility.Hidden)]
    internal Action<string> SetClipboard { get; set; } = Clipboard.SetText;

    private DateOnly CurrentDay() => DateOnly.FromDateTime(_time.GetLocalNow().DateTime);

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
        Setup(_copyWeek, "CopyWeek", "\uE8C8", "Kopírovat týden jako text", 40);
        _copyWeek.TabIndex = 3;
        _copyWeek.Click += (_, _) => CopyWeek();
        _previous.Font = _next.Font = _copyWeek.Font = new Font("Segoe MDL2 Assets", 10f);
        _previous.Click += (_, _) => ShowWeek(Week.Previous);
        _next.Click += (_, _) => ShowWeek(Week.Next);
        _todayButton.Click += (_, _) => ShowToday();
        _tips.SetToolTip(_previous, "Předchozí týden (Page Up)");
        _tips.SetToolTip(_next, "Další týden (Page Down)");
        _tips.SetToolTip(_todayButton, "Dnešní týden (Ctrl+Home)");
        _tips.SetToolTip(_copyWeek, "Kopírovat týden jako text (Ctrl+Shift+C)");
        _search.Name = "Search";
        _search.AccessibleName = "Hledat v poznámkách";
        _search.PlaceholderText = "Hledat v poznámkách";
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
        line.ContextMenuStrip = _menu;
        line.MouseDown += (_, e) =>
        {
            if (e.Button == MouseButtons.Left) { Guid id = line.Note.Id; DateOnly day = line.Day; Post(() => OpenEdit(id, day)); }
        };
        line.KeyDown += (_, e) => OnItemKey(line, e);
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
        _weekTitle.Text = DateText.WeekTitle(Week);
        _weekRange.Text = DateText.WeekRange(Week);
        _weekTitle.AccessibleName = $"{DateText.WeekTitle(Week)}, {DateText.WeekRange(Week)}";
        FitSearch();
        CalendarNote[] week = _book.Document.Between(Week.Monday, Week.Sunday).ToArray();
        _days.SuspendLayout();
        for (int i = 0; i < 7; i++)
        {
            DateOnly day = Week.Monday.AddDays(i);
            bool host = _editor.Active && _editor.HostDay == day;
            _rows[i].Bind(day, CalendarQueries.Order(week.Where(n => n.Covers(day))), day == Today, host ? _editor : null, host ? _editor.NoteId : null);
            _rows[i].ApplyTheme(_tokens, _dark);
        }
        _days.ResumeLayout(false);
        _days.PerformLayout(); // výšky dní závisí na obsahu řádků, ne na změně ovládacích prvků panelu
        UpdateUndo();
        RefreshSidebar();
    }

    // ---- sidebar: měsíc, 14 dní, legenda --------------------------------------------------

    private void BuildSidebar()
    {
        _sidebarBody.AccessibleName = "Přehled kalendáře";
        _sidebarBody.Name = "SidebarBody";
        _month.SetFonts(_font, _bold, _small);
        _month.TabIndex = 0;
        _month.DayChosen += (_, day) => Post(() =>
        {
            if (ShowWeek(IsoWeek.Of(day), day)) _month.Focus();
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
                Post(() => { if (ShowWeek(IsoWeek.Of(day))) FocusNote(id, day); });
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
        _tips.SetToolTip(item, note.Text + Environment.NewLine + NoteRules.Label(note.Kind) + " (" + KalendarPalette.Shape(note.Kind) + ") · " + date);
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
        if (!note.IsMultiDay) return Day(note.From);
        if (note.From <= Today) return (note.From < Today ? "probíhá, " : "") + "do " + DateText.Short(note.To);
        return DateText.NoteRange(note.From, note.To);
    }

    // ---- hledání -------------------------------------------------------------------------

    internal ModuleSidebarStack ResultsView => _results;
    internal IReadOnlyList<NoteItem> Results => _resultItems;
    internal IReadOnlyList<NoteItem> Upcoming => _upcoming;
    internal MiniMonth MonthView => _month;
    internal Label TodayNameDay => _nameDay;
    internal ToolTip Tips => _tips;
    internal KindLegend Legend => _legend;

    /// <summary>Hledá okamžitě (bez prodlevy psaní). Prázdný dotaz vrátí zobrazení týdne.</summary>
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
            return;
        }
        IReadOnlyList<CalendarNote> found = CalendarQueries.Search(_book.Document, query);
        _results.SuspendLayout();
        _resultsTitle.Text = found.Count switch
        {
            0 => "Nic nenalezeno.",
            1 => "Nalezena 1 poznámka",
            < 5 => $"Nalezeny {found.Count} poznámky",
            _ => $"Nalezeno {found.Count} poznámek",
        } + (found.Count > MaxResults ? $", zobrazeno prvních {MaxResults}" : "");
        foreach (CalendarNote note in found.Take(MaxResults))
        {
            string date = note.IsMultiDay ? DateText.Range(note.From, note.To)
                : DateText.Czech.DateTimeFormat.AbbreviatedDayNames[(int)note.From.DayOfWeek] + " " + DateText.Full(note.From);
            var item = NewItem(note, date, "Result_" + note.Id.ToString("N"), _resultItems);
            _resultItems.Add(item);
            item.Activated += (_, _) => { CalendarNote target = note; Post(() => OpenResult(target)); };
            _results.Controls.Add(item);
        }
        _results.ResumeLayout(true);
        _results.Visible = true;
        _days.Visible = false;
        _results.AutoScrollPosition = Point.Empty;
    }

    /// <summary>Otevře týden, ve kterém poznámka začíná, a zavře výsledky hledání.</summary>
    internal bool OpenResult(CalendarNote note)
    {
        if (!TryCommit(continueNew: false)) return false;
        _search.Text = "";
        RunSearch();
        if (!ShowWeek(IsoWeek.Of(note.From))) return false;
        FocusNote(note.Id, note.From);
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
        _month.ShowMonth(pick, pick);
        if (_results.Visible) { _search.Text = ""; RunSearch(); }
        Render();
        _days.AutoScrollPosition = Point.Empty;
        return true;
    }

    internal bool ShowToday()
    {
        Today = CurrentDay();
        if (!ShowWeek(IsoWeek.Of(Today))) return false;
        DayRow row = _rows.First(r => r.Day == Today);
        _days.EnsureVisible(row);
        row.Focus();
        return true;
    }

    /// <summary>Po půlnoci přesune zvýraznění dneška; zobrazený týden se nemění.</summary>
    internal void CheckClock()
    {
        DateOnly today = CurrentDay();
        if (today == Today) return;
        Today = today;
        foreach (DayRow row in _rows) row.SetToday(row.Day == today);
        RefreshSidebar();
    }

    // ---- zápis --------------------------------------------------------------------------

    internal void OpenNew(DateOnly day)
    {
        if (_stopping || _book.Frozen) return;
        if (!TryCommit(continueNew: false)) return;
        DayRow? row = _rows.FirstOrDefault(r => r.Day == day);
        if (row == null) return;
        _editor.BeginNew(day);
        row.AttachEditor(_editor, null);
        _days.PerformLayout();
        _editor.FocusText();
        _days.EnsureVisible(_editor);
    }

    internal void OpenEdit(Guid id, DateOnly hostDay)
    {
        if (_stopping || _book.Frozen) return;
        if (_editor.Active && _editor.NoteId == id) { _editor.FocusText(); return; }
        if (!TryCommit(continueNew: false)) return;
        CalendarNote? note = _book.Document.Find(id);
        DayRow? row = _rows.FirstOrDefault(r => r.Day == hostDay);
        if (note == null || row == null) return;
        _editor.BeginEdit(note, hostDay);
        row.AttachEditor(_editor, id);
        _days.PerformLayout();
        _editor.FocusText();
        _days.EnsureVisible(_editor);
    }

    /// <summary>
    /// Uloží rozepsaný zápis. Prázdný nový zápis se zahodí, prázdná úprava nic nezmění.
    /// Vrací false, pokud se uložení nepodařilo; editor pak zůstává otevřený s textem.
    /// </summary>
    internal bool TryCommit(bool continueNew)
    {
        if (!_editor.Active) return true;
        ResolveDateWords();
        string text = NoteRules.Clean(_editor.Draft);
        DateOnly host = _editor.HostDay;
        if (_editor.Mode == EditorMode.New)
        {
            if (text.Length == 0) { CloseEditor(); return true; }
            if (!ReadTo(host, out DateOnly? to)) return false;
            BookResult added = _book.Add(text, host, to, _editor.Kind);
            if (!added.Success) return Fail(added.Error!, _editor.TextField);
            ShowMessage(null);
            if (continueNew && !_stopping)
            {
                _editor.Continue();
                Render();
                _editor.FocusText();
                _days.EnsureVisible(_editor);
            }
            else { CloseEditor(); Render(); }
            return true;
        }

        Guid id = _editor.NoteId!.Value;
        if (text.Length == 0)
        {
            CloseEditor();
            Render();
            ShowMessage("Prázdný text se neuložil. Poznámka zůstala beze změny.");
            FocusNote(id, host);
            return true;
        }
        if (!DateText.TryParse(_editor.FromField.Text, FromReference(), out DateOnly from))
        {
            _editor.FromField.InvalidInput = true;
            return Fail("Datum „od“ zadejte jako den a měsíc, například 5. 12. nebo 5. 12. 2026.", _editor.FromField);
        }
        if (!ReadTo(from, out DateOnly? end)) return false;
        BookResult updated = _book.Update(id, text, from, end, _editor.Kind);
        if (!updated.Success) return Fail(updated.Error!, _editor.TextField);
        ShowMessage(null);
        CloseEditor();
        Render();
        FocusNote(id, host);
        return true;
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
        if (_editor.Mode == EditorMode.Edit)
        {
            if (DateText.TryParseWord(_editor.FromField.Text, _editor.HostDay, today, out DateOnly from)) ShowDate(_editor.FromField, from);
            if (!DateText.TryParse(_editor.FromField.Text, FromReference(), out start)) return;
        }
        if (DateText.TryParseWord(_editor.ToField.Text, start, today, out DateOnly to)) ShowDate(_editor.ToField, to);
    }

    private static void ShowDate(FluentTextBox field, DateOnly date)
    {
        field.Text = DateText.Full(date);
        field.SelectionStart = field.TextLength;
    }

    private bool ReadTo(DateOnly from, out DateOnly? to)
    {
        to = null;
        if (string.IsNullOrWhiteSpace(_editor.ToField.Text)) return true;
        if (DateText.TryParse(_editor.ToField.Text, from, out DateOnly parsed)) { to = parsed; return true; }
        _editor.ToField.InvalidInput = true;
        Fail("Datum „do“ zadejte jako den a měsíc, například 5. 12. nebo 5. 12. 2026.", _editor.ToField);
        return false;
    }

    private bool Fail(string error, Control focus)
    {
        ShowMessage(error, error: true);
        if (!_stopping && _editor.Active && Visible) Post(() => { if (_editor.Active && !_editor.ContainsFocus) focus.Focus(); });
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
        else _rows.FirstOrDefault(r => r.Day == host)?.Focus();
    }

    private void CloseEditor()
    {
        _editor.End();
        foreach (DayRow row in _rows) if (row.HostsEditor) row.DetachEditor();
        _days.PerformLayout();
    }

    private void CommitOnOutsideClick()
    {
        if (_editor.Active) Post(() => TryCommit(continueNew: false));
    }

    // ---- obnova dat ---------------------------------------------------------------------

    /// <summary>
    /// Zmrazí zápis před obnovou dat. Neprázdný rozepsaný text obnovu odmítne a zůstane
    /// v editoru beze změny; uživatel ho musí nejdřív dokončit nebo zrušit.
    /// </summary>
    /// <summary>
    /// Prepares closing the module tab (RH-066 RN-02.1) with the editor's own commit: a typed note is saved exactly as on
    /// Enter. When it cannot be saved the reason is returned and the editor keeps the text unchanged.
    /// </summary>
    internal string? PrepareClose() =>
        TryCommit(continueNew: false) ? null : NoticeText ?? "Rozepsanou poznámku se nepodařilo uložit.";

    internal bool TryFreezeForRestore()
    {
        if (_editor.Active && NoteRules.Clean(_editor.Draft).Length > 0)
        {
            ShowMessage("Před obnovou dat dokončete nebo zrušte rozepsanou poznámku.", error: true);
            return false;
        }
        if (_editor.Active) CloseEditor();
        _book.Frozen = true;
        _copyWeek.Enabled = false;
        foreach (DayRow row in _rows) row.AddEnabled = false;
        ShowMessage("Probíhá obnova dat. Calendar je dočasně jen pro čtení.");
        return true;
    }

    internal void UnfreezeAfterRestore()
    {
        _book.Frozen = false;
        _copyWeek.Enabled = true;
        foreach (DayRow row in _rows) row.AddEnabled = true;
        ShowMessage(null);
    }

    // ---- kopírování týdne -------------------------------------------------------------------

    /// <summary>
    /// Zkopíruje zobrazený týden jako prostý text. Rozepsaný text se nejdřív uloží, aby
    /// schránka odpovídala uloženým poznámkám. Text poznámek se nikam nezapisuje ani neloguje.
    /// </summary>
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
        DateOnly day = focused?.Day ?? _rows.FirstOrDefault(r => r.Lines.Any(l => l.Note.Id == id))?.Day ?? Week.Monday;
        BookResult result = _book.Delete(id);
        if (!result.Success) { ShowMessage(result.Error, error: true); return false; }
        Render();
        ShowMessage(result.Note!.IsMultiDay ? "Vícedenní poznámka byla smazána celá." : "Poznámka byla smazána.");
        _rows.FirstOrDefault(r => r.Day == day)?.Focus();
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
        else if (e.KeyCode == Keys.Enter)
        {
            if (item is DayRow row) { DateOnly day = row.Day; Post(() => OpenNew(day)); }
            else if (item is NoteLine line) { Guid id = line.Note.Id; DateOnly day = line.Day; Post(() => OpenEdit(id, day)); }
            e.Handled = true;
        }
        else if (e.KeyCode == Keys.Delete && item is NoteLine target)
        {
            Guid id = target.Note.Id;
            Post(() => Delete(id));
            e.Handled = true;
        }
    }

    protected override bool ProcessCmdKey(ref Message msg, Keys keyData)
    {
        bool typing = ActiveLeaf() is TextBoxBase;
        switch (keyData)
        {
            // V malém měsíci mění Page Up a Page Down měsíc, ne týden.
            case Keys.PageUp when !_month.Focused: ShowWeek(Week.Previous); return true;
            case Keys.PageDown when !_month.Focused: ShowWeek(Week.Next); return true;
            case Keys.Alt | Keys.Left: ShowWeek(Week.Previous); return true;
            case Keys.Alt | Keys.Right: ShowWeek(Week.Next); return true;
            case (Keys.Control | Keys.Home) or (Keys.Alt | Keys.Home): ShowToday(); return true;
            case Keys.Control | Keys.F: _search.Focus(); _search.SelectAll(); return true;
            case Keys.Control | Keys.Shift | Keys.C: CopyWeek(); return true;
            case Keys.Escape when _search.Focused && _search.TextLength > 0: _search.Text = ""; RunSearch(); return true;
            case Keys.Enter or Keys.Down when _search.Focused && _search.TextLength > 0:
                if (_searchDelay.Enabled) RunSearch();
                if (_resultItems.Count == 0) return true;
                if (keyData == Keys.Enter) OpenResult(_resultItems[0].Note); else _resultItems[0].Focus();
                return true;
            case Keys.Control | Keys.Z when !typing && _book.Undoable != null: Undo(); return true;
        }
        return base.ProcessCmdKey(ref msg, keyData);
    }

    private Control? ActiveLeaf()
    {
        Control? active = ActiveControl;
        while (active is ContainerControl container && container.ActiveControl != null) active = container.ActiveControl;
        return active;
    }

    private void FocusNote(Guid id, DateOnly day)
    {
        NoteLine? line = _rows.FirstOrDefault(r => r.Day == day)?.Lines.FirstOrDefault(l => l.Note.Id == id)
            ?? _rows.SelectMany(r => r.Lines).FirstOrDefault(l => l.Note.Id == id);
        if (line != null) { line.Focus(); _days.EnsureVisible(line); }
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
        _backdrop.ApplyTheme(_dark);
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
        foreach (ToolStripItem item in _menu.Items) { item.BackColor = _tokens.Raised; item.ForeColor = _tokens.Text; }
        foreach (DayRow row in _rows) row.ApplyTheme(_tokens, _dark);
        _month.ApplyTheme(_tokens, _dark);
        _legend.ApplyTheme(_tokens, _dark, _small);
        _sidebarBody.BackColor = _tokens.Panel;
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
        if (!Visible && _editor.Active && !_stopping) TryCommit(continueNew: false);
        // Při otevření modulu patří fokus dnešnímu dni, ne prvnímu prvku v pořadí tabulátoru.
        if (Visible && !_stopping) Post(() =>
        {
            if (!Visible || _editor.Active || ContainsFocus && ActiveLeaf() is not MiniMonth) return;
            (_rows.FirstOrDefault(r => r.Day == Today) ?? _rows.FirstOrDefault())?.Focus();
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
        bool hasDraft = _editor.Active && NoteRules.Clean(_editor.Draft).Length > 0;
        _stopping = true;
        if (!hasDraft || TryCommit(continueNew: false)) { _editor.End(); return Task.CompletedTask; }
        string text = NoteRules.Clean(_editor.Draft);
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
            "\n\nZkopírovat její text do schránky?", "Calendar", MessageBoxButtons.YesNo, MessageBoxIcon.Warning) == DialogResult.Yes;

    private void Post(Action action)
    {
        if (IsHandleCreated && !IsDisposed) BeginInvoke(action);
        else action();
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing)
        {
            _clock.Dispose(); _undoTimer.Dispose(); _searchDelay.Dispose(); _tips.Dispose(); _menu.Dispose();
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

    protected override void OnLayout(LayoutEventArgs levent)
    {
        int width = ClientSize.Width;
        int total = Rows.Sum(r => r.PreferredHeightFor(width));
        if (total > ClientSize.Height && !VerticalScroll.Visible) width -= SystemInformation.VerticalScrollBarWidth;
        int y = AutoScrollPosition.Y;
        foreach (DayRow row in Rows)
        {
            int height = row.PreferredHeightFor(width);
            row.SetBounds(0, y, width, height);
            y += height;
        }
        AutoScrollMinSize = new Size(0, y - AutoScrollPosition.Y);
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
