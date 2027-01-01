using System.ComponentModel;
using System.Drawing.Drawing2D;
using System.Globalization;
using System.Text;
using System.Text.Json;
using RadimHub.Contracts;
using RadimHub.Modules.Kalendar.Data;

namespace RadimHub.Shell.UI;

/// <summary>State of one dashboard data source (RN-03.1); each state has its own presentation.</summary>
internal enum DataState { Loading, Ready, Empty, Unavailable, Error, Stale }

/// <summary>Shell state and tasks: a projection of the snapshot the Shell already builds for its status bar.</summary>
internal sealed record ShellOverview(string State, bool Warning, int Modules, int OpenModules, IReadOnlyList<string> Faulted,
    int Running, string? RunningTask, int? RunningPercent, string? Problem, bool HasDetails)
{
    public static ShellOverview Initial(int modules) => new("Připraveno", false, modules, 0, [], 0, null, null, null, false);
}

/// <summary>Položka přehledu Calendaru; <see cref="Time"/> má jen časovaná událost (RH-077 O10).</summary>
internal sealed record CalendarEntry(DateOnly From, DateOnly To, string Text, NoteKind Kind, TimeSlot? Time = null, bool AllDay = false);

/// <summary>
/// Upcoming notes as read on <see cref="Today"/>. <see cref="TodayCount"/> counts every note on that day, multi-day notes
/// included, before the list is limited to <see cref="HomeDashboardData.MaxEntries"/> entries (RN-04 P3-01).
/// <see cref="TodayEvents"/> is the part of them with a time (RH-077 CAL-S4), so the headline tells notes and events apart.
/// </summary>
internal sealed record CalendarOverview(DataState State, DateOnly Today, IReadOnlyList<CalendarEntry> Entries, int More, string? Message,
    int TodayCount = 0, int TodayEvents = 0);

/// <summary>What the backup source reads: the local plan and the last verified automatic backup.</summary>
/// <summary>
/// SPB-V2-CLEANUP: the state of the automatic V2 backups read from their own evidence (the only global backup); Verified is
/// the last complete verified automatic backup, never inferred without evidence.
/// </summary>
internal sealed record BackupReading(string Status, DateTimeOffset? Verified = null);

internal sealed record BackupOverview(DataState State, BackupReading? Reading, string? Notice, string? Message);

/// <summary>
/// Read-only sources of the home overview (RN-03.1). Each is optional: a missing source shows its section as unavailable.
/// The production Shell reads the Calendar document through <c>CalendarTransfer.Read</c> (the same read-only access as the
/// backup; no module context, no tab, no folder created) and the backup plan and the record of the automatic backups
/// without a lock. Nothing here writes, starts a task, opens a module or touches the network.
/// </summary>
internal sealed class HomeSources(Func<CalendarDocument>? calendar, Func<BackupReading>? backups, Func<string?>? backupNotice = null)
{
    public Func<CalendarDocument>? Calendar { get; } = calendar;
    public Func<BackupReading>? Backups { get; } = backups;
    public Func<string?>? BackupNotice { get; } = backupNotice;
    /// <summary>Isolated test hosts mark their synthetic data; the overview then says so.</summary>
    public bool Synthetic { get; init; }
    /// <summary>Raised on the UI thread when the backup state may have changed (the scheduler's own event).</summary>
    public event Action? BackupsChanged;
    public void NotifyBackups() => BackupsChanged?.Invoke();
}

/// <summary>
/// The one data layer of the home overview (RN-03.1), shared by every home layout. It refreshes only on events: the home
/// becoming visible, a new day of the home clock, a change reported by the backup scheduler and the Shell's own status
/// snapshot. Reads run off the UI thread; a read that fails after a successful one keeps the last data marked as stale.
/// After <see cref="Stop"/> late results are dropped and no event is raised. A read that is running when the home deactivates
/// may finish and publish, but no further read starts until the home is active again; activation always refreshes, so a
/// request made meanwhile is not lost (RN-04 P2-01).
/// </summary>
internal sealed class HomeDashboardData
{
    internal const int MaxEntries = 5;
    private HomeSources? _sources;
    private bool _stopped, _calendarBusy, _calendarAgain, _backupsBusy, _backupsAgain;
    private DateOnly _today;

    public HomeDashboardData(int modules, DateOnly today)
    {
        _today = today;
        Shell = ShellOverview.Initial(modules);
        Calendar = new(DataState.Unavailable, today, [], 0, null);
        Backups = new(DataState.Unavailable, null, null, null);
    }

    public ShellOverview Shell { get; private set; }
    public CalendarOverview Calendar { get; private set; }
    public BackupOverview Backups { get; private set; }
    public bool Synthetic => _sources?.Synthetic == true;
    /// <summary>Number of completed source reads; a test checks that nothing reads while Home is hidden.</summary>
    internal int Reads { get; private set; }
    /// <summary>True while a read of either source is in progress (tests: nothing follows a deactivated read).</summary>
    internal bool Busy => _calendarBusy || _backupsBusy;
    public event Action? Changed;

    public HomeSources? Sources
    {
        get => _sources;
        set
        {
            if (_sources is not null) _sources.BackupsChanged -= OnBackupsChanged;
            _sources = value;
            if (_sources is not null) _sources.BackupsChanged += OnBackupsChanged;
            Calendar = new(_sources?.Calendar is null ? DataState.Unavailable : DataState.Loading, _today, [], 0, null);
            Backups = new(_sources?.Backups is null ? DataState.Unavailable : DataState.Loading, null, null, null);
            Raise();
        }
    }

    /// <summary>True when a read may run: the home is visible in a window that is not minimized (set by the home).</summary>
    public bool Active { get; set; }
    public bool IncludeBackups { get; set; } = true;

    private void OnBackupsChanged() { if (Active && IncludeBackups) _ = RefreshBackupsAsync(); }

    /// <summary>Takes the Shell's status snapshot; only a real change raises <see cref="Changed"/>.</summary>
    public void SetShell(ShellOverview overview)
    {
        if (_stopped || ShellEquals(Shell, overview)) return;
        Shell = overview;
        Raise();
    }

    private static bool ShellEquals(ShellOverview a, ShellOverview b) => a with { Faulted = b.Faulted } == b && a.Faulted.SequenceEqual(b.Faulted);

    /// <summary>Refreshes the read-only sources (on show, on a new day); a running read is followed by one more.</summary>
    public void Refresh(DateOnly today)
    {
        if (_stopped || !Active) return;
        _today = today;
        _ = RefreshCalendarAsync();
        if (IncludeBackups) _ = RefreshBackupsAsync();
    }

    public void Stop()
    {
        _stopped = true;
        if (_sources is not null) _sources.BackupsChanged -= OnBackupsChanged;
    }

    private async Task RefreshCalendarAsync()
    {
        if (_sources?.Calendar is not { } read) return;
        if (_calendarBusy) { _calendarAgain = true; return; }
        _calendarBusy = true;
        try
        {
            do
            {
                _calendarAgain = false;
                DateOnly today = _today;
                CalendarOverview next;
                try
                {
                    CalendarDocument document = await Task.Run(read);
                    IReadOnlyList<CalendarNote> notes = CalendarQueries.Upcoming(document, today);
                    CalendarEntry[] entries = notes.Take(MaxEntries).Select(note => new CalendarEntry(note.From, note.To, note.Text, note.Kind, note.Time, note.AllDay)).ToArray();
                    int onToday = notes.Count(note => note.From <= today && note.To >= today);
                    int eventsToday = notes.Count(note => (note.IsTimed || note.AllDay) && note.Covers(today));
                    next = new(entries.Length == 0 ? DataState.Empty : DataState.Ready, today, entries, notes.Count - entries.Length, null, onToday,
                        eventsToday);
                }
                catch (Exception error) when (IsReadError(error))
                {
                    string message = error is UnknownSchemaException
                        ? "Poznámky zapsala novější verze RadimNexusu."
                        : "Poznámky Calendaru se nepodařilo přečíst. Důvod ukáže Calendar po otevření.";
                    next = Calendar.State is DataState.Ready or DataState.Empty or DataState.Stale
                        ? Calendar with { State = DataState.Stale, Message = message }
                        : new(DataState.Error, today, [], 0, message);
                }
                if (_stopped) return;
                Reads++;
                Calendar = next;
                Raise();
            }
            // A request made meanwhile is served only while the home is shown; activation refreshes again (P2-01).
            while (_calendarAgain && !_stopped && Active);
        }
        finally { _calendarBusy = false; }
    }

    private async Task RefreshBackupsAsync()
    {
        if (_sources?.Backups is not { } read) return;
        if (_backupsBusy) { _backupsAgain = true; return; }
        _backupsBusy = true;
        try
        {
            do
            {
                _backupsAgain = false;
                BackupOverview next;
                string? notice = _sources?.BackupNotice?.Invoke();
                try { next = new(DataState.Ready, await Task.Run(read), notice, null); }
                catch (Exception error) when (IsReadError(error))
                {
                    const string message = "Stav automatických záloh se nepodařilo přečíst.";
                    next = Backups.Reading is not null ? Backups with { State = DataState.Stale, Notice = notice, Message = message }
                        : new(DataState.Error, null, notice, message);
                }
                if (_stopped) return;
                Reads++;
                Backups = next;
                Raise();
            }
            while (_backupsAgain && !_stopped && Active && IncludeBackups);
        }
        finally { _backupsBusy = false; }
    }

    private static bool IsReadError(Exception error) => error is IOException or UnauthorizedAccessException or InvalidDataException
        or JsonException or NotSupportedException or ArgumentException or System.Security.SecurityException or UnknownSchemaException;

    private void Raise() { if (!_stopped) Changed?.Invoke(); }
}

/// <summary>Presentation of the overview by a home layout (RN-03.1).</summary>
internal enum OverviewPresentation
{
    /// <summary>Dashboard Workspace: sections in one or two columns with hairlines and compact rows.</summary>
    Panel,
    /// <summary>Application Dock: up to four columns with larger type, divided by vertical hairlines.</summary>
    Hero,
    /// <summary>Editorial Workspace: one typographic column with small-caps labels and thin rules.</summary>
    Editorial,
    InfoCenter
}

/// <summary>
/// The overview of the home (RN-03.1): application state, tasks, the nearest Calendar notes and automatic backups,
/// painted as open sections. It reads only <see cref="HomeDashboardData"/>; the two links reuse the Shell's task overview
/// and the normal module navigation. It owns no timer and no subscription besides the data's change event.
/// </summary>
public sealed class HomeDashboard : Control
{
    private enum Tone { Normal, Muted, Accent, Warning, Error }
    private sealed record Line(string Text, Tone Tone, string? Lead = null);
    private sealed record Section(string Name, string Label, string Headline, Tone HeadlineTone, IReadOnlyList<Line> Lines,
        double? Progress, HubButton? Link);
    private sealed record Placed(Section Section, RectangleF Bounds, float LinkTop);
    private readonly record struct Style(int Columns, float Label, float Headline, string HeadlineFamily, float Body, float Pad,
        float ColumnGap, float RowGap, bool VerticalRules);

    private static readonly CultureInfo Czech = CultureInfo.GetCultureInfo("cs-CZ");
    private readonly HomeDashboardData _data;
    private readonly HubButton _tasksLink, _calendarLink;
    private readonly HubButton? _backupsLink;
    private readonly Action _openCalendar;
    private readonly bool _calendarRegistered;
    private ShellPalette _palette = ShellPalette.For(HubTheme.Dark);
    private List<Placed> _placed = [];
    private readonly List<RectangleF> _calendarEntryRects = [];
    private int _hoverCalendarEntry = -1;
    private float _layoutWidth = -1;

    internal HomeDashboard(HomeDashboardData data, bool calendarRegistered, Action showTasks, Action openCalendar,
        bool infoCenter = false, Action? openBackups = null)
    {
        if (infoCenter) Presentation = OverviewPresentation.InfoCenter;
        _data = data;
        _openCalendar = openCalendar;
        _calendarRegistered = calendarRegistered;
        SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer |
            ControlStyles.ResizeRedraw, true);
        SetStyle(ControlStyles.Selectable, false);
        Name = "HomeOverview"; TabStop = false;
        AccessibleRole = AccessibleRole.Grouping; AccessibleName = "Pracovní přehled";
        _tasksLink = Link("OverviewTasks", "Přehled úloh", HubIcon.Tasks, showTasks);
        _calendarLink = Link("OverviewCalendar", "Otevřít Calendar", HubIcon.Arrow, openCalendar);
        if (openBackups is not null)
            _backupsLink = Link("OverviewBackups", "Otevřít zálohy", HubIcon.Archive, openBackups);
        if (infoCenter)
        {
            Name = AccessibleName = "InfoCenter";
            _tasksLink.Name = "InfoTasks";
            _calendarLink.Name = "InfoCalendar";
            if (_backupsLink is not null) _backupsLink.Name = "InfoBackups";
        }
        _calendarLink.Visible = calendarRegistered;
        Controls.AddRange(_backupsLink is not null ? [_tasksLink, _calendarLink, _backupsLink] : [_tasksLink, _calendarLink]);
        _data.Changed += OnDataChanged;
        UpdateAccessibility();
    }

    private static HubButton Link(string name, string text, HubIcon icon, Action run)
    {
        var button = new HubButton { Name = name, Text = text, AccessibleName = text, Icon = icon, Chrome = true };
        button.Click += (_, _) => run();
        return button;
    }

    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    internal OverviewPresentation Presentation { get; set { if (field == value) return; field = value; _layoutWidth = -1; Invalidate(); } }
    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    internal float Tier { get; set { if (field == value) return; field = value; _layoutWidth = -1; Invalidate(); } }
    /// <summary>Test hook: paints as at the given scale instead of the monitor DPI.</summary>
    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    internal float? ScaleOverride
    {
        get; set
        {
            field = value;
            _tasksLink.ScaleOverride = _calendarLink.ScaleOverride = value;
            if (_backupsLink is not null) _backupsLink.ScaleOverride = value;
            _layoutWidth = -1; Invalidate();
        }
    }
    private float DpiScale => ScaleOverride ?? DeviceDpi / 96f;
    internal HubButton TasksLink => _tasksLink;
    internal HubButton CalendarLink => _calendarLink;
    internal HubButton? BackupsLink => _backupsLink;
    internal IReadOnlyList<RectangleF> CalendarEntryBounds => _calendarEntryRects;
    /// <summary>Names of the sections shown, in reading order.</summary>
    internal IReadOnlyList<string> SectionNames => Sections().Select(section => section.Name).ToArray();
    /// <summary>Raised when the data changed the height this overview needs.</summary>
    internal event EventHandler? HeightChanged;

    private IEnumerable<HubButton> AllLinks()
    {
        yield return _tasksLink;
        yield return _calendarLink;
        if (_backupsLink is not null) yield return _backupsLink;
    }

    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    public ShellPalette Palette
    {
        get => _palette;
        set
        {
            _palette = value;
            foreach (HubButton link in AllLinks()) { link.Palette = value; link.BackColor = BackColor; }
            Invalidate();
        }
    }

    protected override void OnBackColorChanged(EventArgs e)
    {
        base.OnBackColorChanged(e);
        foreach (HubButton link in AllLinks()) link.BackColor = BackColor;
    }

    private void OnDataChanged()
    {
        if (IsDisposed) return;
        // The data already changed. Compare with the allocated height, not a second measurement of the new data.
        int before = Height;
        _layoutWidth = -1;
        UpdateAccessibility();
        if (Width > 0 && HeightForWidth(Width) != before) HeightChanged?.Invoke(this, EventArgs.Empty);
        PlaceLinks(); Invalidate();
    }

    private Style CurrentStyle(float width)
    {
        float t = Tier;
        return Presentation switch
        {
            OverviewPresentation.InfoCenter => new(1, 12, 17, "Segoe UI Semibold", 13, 0, 0, 18, false),
            OverviewPresentation.Hero => new(width >= 1060 ? 4 : width >= 560 ? 2 : 1, 11.5f + 1.5f * t, 26 + 10 * t, "Segoe UI Light",
                14 + 2 * t, 0, 36 + 16 * t, 28 + 12 * t, true),
            OverviewPresentation.Editorial => new(width >= 860 ? 2 : 1, 11 + 1.5f * t, 19 + 5 * t, "Segoe UI Semibold",
                13.5f + 2 * t, 0, 40 + 16 * t, 22 + 10 * t, false),
            _ => new(width >= 720 ? 2 : 1, 11 + 1.5f * t, 20 + 6 * t, "Segoe UI Semibold", 13.5f + 1.5f * t, 0,
                40 + 16 * t, 24 + 10 * t, false)
        };
    }

    /// <summary>Height the overview needs at the given physical width.</summary>
    internal int HeightForWidth(int width)
    {
        float scale = DpiScale;
        (List<Placed> placed, float height) = Arrange(width / scale);
        return (int)Math.Ceiling(height * scale);
    }

    private (List<Placed>, float) Arrange(float width)
    {
        Style style = CurrentStyle(width);
        Section[] sections = Sections();
        int columns = Math.Max(1, Math.Min(style.Columns, sections.Length));
        float columnWidth = (width - (columns - 1) * style.ColumnGap) / columns;
        var placed = new List<Placed>();
        float y = 0, total = 0;
        for (int start = 0; start < sections.Length; start += columns)
        {
            float row = 0;
            var rowItems = sections.Skip(start).Take(columns).Select(section => (section, Measure(section, columnWidth, style))).ToArray();
            row = rowItems.Max(item => item.Item2.Height);
            for (int i = 0; i < rowItems.Length; i++)
            {
                float x = i * (columnWidth + style.ColumnGap);
                placed.Add(new(rowItems[i].section, new(x, y, columnWidth, row), rowItems[i].Item2.LinkTop));
            }
            y += row;
            total = y;
            if (start + columns < sections.Length) y += style.RowGap;
        }
        return (placed, total);
    }

    private (float Height, float LinkTop) Measure(Section section, float width, Style style)
    {
        using var label = HubDrawing.Font(style.Label, FontStyle.Bold);
        using var headline = new Font(style.HeadlineFamily, style.Headline, FontStyle.Regular, GraphicsUnit.Pixel);
        using var body = HubDrawing.Font(style.Body);
        Graphics g = ModuleCard.MeasureGraphics;
        float rule = Presentation == OverviewPresentation.Hero ? 0 : 14 + 2 * Tier;
        float y = rule + label.GetHeight(g) + 6 + Wrap(g, section.Headline, headline, width, 2) + 6;
        foreach (Line line in section.Lines) y += Wrap(g, Compose(line), body, width, 2) + 4;
        if (section.Progress is not null) y += 8;
        float linkTop = y + 4;
        // Control.Visible also reads false under a hidden parent; the section decides whether its link is shown.
        if (section.Link is not null) y = linkTop + 32;
        return (y, linkTop);
    }

    private static string Compose(Line line) => line.Lead is null ? line.Text : line.Lead + "  " + line.Text;

    private static float Wrap(Graphics g, string text, Font font, float width, int lines) =>
        Math.Min(g.MeasureString(text, font, (int)Math.Max(1, width)).Height, font.GetHeight(g) * lines + 1);

    protected override void OnLayout(LayoutEventArgs levent)
    {
        base.OnLayout(levent);
        PlaceLinks();
    }

    private void PlaceLinks()
    {
        float scale = DpiScale;
        if (Math.Abs(_layoutWidth - Width) > .5f)
        {
            _placed = Arrange(Width / scale).Item1;
            _layoutWidth = Width;
        }
        foreach (HubButton link in AllLinks())
        {
            Placed? owner = _placed.FirstOrDefault(item => item.Section.Link == link);
            if (owner is null) { link.Visible = false; continue; }
            link.Visible = link != _calendarLink || _calendarRegistered;
            int width = (int)Math.Ceiling(link.ChromeWidth(false) * scale);
            link.SetBounds((int)(owner.Bounds.X * scale) - (int)(HubButton.ChromePadding * scale),
                (int)((owner.Bounds.Y + owner.LinkTop) * scale), width, (int)(32 * scale));
        }
    }

    protected override void OnResize(EventArgs e) { base.OnResize(e); _layoutWidth = -1; PlaceLinks(); }
    protected override void OnDpiChangedAfterParent(EventArgs e) { base.OnDpiChangedAfterParent(e); _layoutWidth = -1; PerformLayout(); }

    protected override void OnPaint(PaintEventArgs e)
    {
        Graphics g = e.Graphics;
        bool contrast = SystemInformation.HighContrast;
        g.Clear(contrast ? SystemColors.Window : BackColor);
        g.SmoothingMode = SmoothingMode.AntiAlias;
        g.TextRenderingHint = System.Drawing.Text.TextRenderingHint.ClearTypeGridFit;
        float scale = DpiScale;
        if (Math.Abs(_layoutWidth - Width) > .5f) PlaceLinks();
        g.ScaleTransform(scale, scale);
        Style style = CurrentStyle(Width / scale);
        using var label = HubDrawing.Font(style.Label, FontStyle.Bold);
        using var headline = new Font(style.HeadlineFamily, style.Headline, FontStyle.Regular, GraphicsUnit.Pixel);
        using var body = HubDrawing.Font(style.Body);
        using var rule = new Pen(contrast ? SystemColors.WindowText : _palette.Border, 1);
        _calendarEntryRects.Clear();
        foreach (Placed item in _placed)
        {
            RectangleF r = item.Bounds;
            float y = r.Y;
            if (Presentation != OverviewPresentation.Hero)
            {
                g.DrawLine(rule, r.X, y + .5f, r.Right, y + .5f);
                y += 14 + 2 * Tier;
            }
            else if (r.X > 0)
            {
                float x = r.X - style.ColumnGap / 2;
                g.DrawLine(rule, x, r.Y + 4, x, r.Bottom - 4);
            }
            Color labelColor = contrast ? SystemColors.WindowText : Presentation == OverviewPresentation.Panel ? _palette.Muted : _palette.AccentLight;
            HubDrawing.Text(g, item.Section.Label.ToUpper(Czech), label, labelColor, new(r.X, y, r.Width, label.GetHeight(g)));
            y += label.GetHeight(g) + 6;
            float headlineHeight = Wrap(g, item.Section.Headline, headline, r.Width, 2);
            HubDrawing.Text(g, item.Section.Headline, headline, Color(item.Section.HeadlineTone, contrast), new(r.X - 1, y, r.Width + 2, headlineHeight),
                wrap: true, top: true);
            y += headlineHeight + 6;
            foreach (Line line in item.Section.Lines)
            {
                float height = Wrap(g, Compose(line), body, r.Width, 2);
                bool clickableCalendarEntry = _calendarRegistered && item.Section.Name == "calendar" && line.Lead is not null;
                int entryIndex = clickableCalendarEntry ? _calendarEntryRects.Count : -1;
                if (clickableCalendarEntry)
                {
                    RectangleF hitRect = new(r.X - 4, y - 2, r.Width + 8, height + 4);
                    _calendarEntryRects.Add(hitRect);
                    if (entryIndex == _hoverCalendarEntry && !contrast)
                    {
                        using var hoverBrush = new SolidBrush(_palette.Hover);
                        using var hoverPath = HubDrawing.Rounded(hitRect, 6);
                        g.FillPath(hoverBrush, hoverPath);
                    }
                }
                if (line.Lead is { } lead)
                {
                    using var bold = HubDrawing.Font(style.Body, FontStyle.Bold);
                    float leadWidth = Math.Min(r.Width * .45f, g.MeasureString(lead, bold).Width + 6);
                    HubDrawing.Text(g, lead, bold, Color(Tone.Accent, contrast), new(r.X, y, leadWidth, body.GetHeight(g)), top: true);
                    HubDrawing.Text(g, line.Text, body, Color(line.Tone, contrast), new(r.X + leadWidth, y, r.Width - leadWidth, height), wrap: true, top: true);
                }
                else HubDrawing.Text(g, line.Text, body, Color(line.Tone, contrast), new(r.X, y, r.Width, height), wrap: true, top: true);
                y += height + 4;
                if (item.Section.Progress is double progress && line == item.Section.Lines[0])
                {
                    using var track = new SolidBrush(contrast ? SystemColors.GrayText : _palette.Border);
                    using var fill = new SolidBrush(contrast ? SystemColors.Highlight : _palette.Accent);
                    float width = Math.Min(r.Width, 320);
                    g.FillRectangle(track, r.X, y + 1, width, 3);
                    g.FillRectangle(fill, r.X, y + 1, width * (float)Math.Clamp(progress, 0, 1), 3);
                    y += 8;
                }
            }
        }
    }

    private int CalendarEntryAt(Point clientPoint)
    {
        if (!_calendarRegistered || _calendarEntryRects.Count == 0) return -1;
        float scale = DpiScale;
        PointF logical = new(clientPoint.X / scale, clientPoint.Y / scale);
        for (int i = 0; i < _calendarEntryRects.Count; i++)
            if (_calendarEntryRects[i].Contains(logical)) return i;
        return -1;
    }

    protected override void OnMouseMove(MouseEventArgs e)
    {
        base.OnMouseMove(e);
        int hit = CalendarEntryAt(e.Location);
        if (hit != _hoverCalendarEntry)
        {
            _hoverCalendarEntry = hit;
            Cursor = hit >= 0 ? Cursors.Hand : Cursors.Default;
            Invalidate();
        }
    }

    protected override void OnMouseLeave(EventArgs e)
    {
        base.OnMouseLeave(e);
        if (_hoverCalendarEntry >= 0)
        {
            _hoverCalendarEntry = -1;
            Cursor = Cursors.Default;
            Invalidate();
        }
    }

    protected override void OnMouseClick(MouseEventArgs e)
    {
        base.OnMouseClick(e);
        if (e.Button == MouseButtons.Left && CalendarEntryAt(e.Location) >= 0)
            _openCalendar();
    }

    private Color Color(Tone tone, bool contrast) => contrast ? SystemColors.WindowText : tone switch
    {
        // SET-R11/R12: the secondary lines of the Editorial and Dock overview read a step stronger.
        Tone.Muted => Presentation is OverviewPresentation.Hero or OverviewPresentation.Editorial
            ? ModuleCard.Blend(_palette.Muted, _palette.Text, 30) : _palette.Muted,
        Tone.Accent => _palette.AccentLight,
        Tone.Warning => _palette.IsDark ? System.Drawing.Color.FromArgb(240, 190, 90) : System.Drawing.Color.FromArgb(150, 92, 0),
        Tone.Error => _palette.Error,
        _ => _palette.Text
    };

    private bool _summaryOnly;
    internal void SetSummaryOnly(bool value)
    {
        if (_summaryOnly == value) return;
        _summaryOnly = value;
        OnDataChanged();
    }

    private Section[] Sections()
    {
        if (Presentation == OverviewPresentation.InfoCenter) return [CalendarSection(), BackupSection(), TasksSection()];
        return _summaryOnly ? [StateSection()] : [StateSection(), TasksSection(), CalendarSection(), BackupSection()];
    }

    private Section StateSection()
    {
        ShellOverview shell = _data.Shell;
        var lines = new List<Line>
        {
            new($"{Count(shell.Modules, "modul", "moduly", "modulů")} k dispozici · {Count(shell.OpenModules, "otevřený", "otevřené", "otevřených")}", Tone.Muted)
        };
        foreach (string name in shell.Faulted)
            lines.Add(new($"{name} se nepodařilo bezpečně zavřít; znovu ho otevřete po restartu.", Tone.Error));
        if (_data.Synthetic) lines.Add(new("Izolovaný testovací host · syntetická data", Tone.Warning));
        return new("state", "Stav aplikace", shell.State, shell.Warning ? Tone.Error : Tone.Normal, lines, null, null);
    }

    private Section TasksSection()
    {
        ShellOverview shell = _data.Shell;
        var lines = new List<Line>();
        string headline = shell.Running == 0 ? "Žádné běžící úlohy" : Count(shell.Running, "běžící úloha", "běžící úlohy", "běžících úloh");
        if (shell.RunningTask is { } task)
            lines.Add(new(task + (shell.RunningPercent is int percent ? $" · {percent} %" : " · probíhá"), Tone.Normal));
        if (shell.Problem is { } problem) lines.Add(new(problem, Tone.Error));
        if (lines.Count == 0) lines.Add(new("Úlohy modulů a zálohování se zobrazí tady i ve stavové liště.", Tone.Muted));
        return new("tasks", "Úlohy", headline, Tone.Normal, lines, shell.RunningPercent is int p && shell.RunningTask is not null ? p / 100d : null,
            shell.HasDetails ? _tasksLink : null);
    }

    private Section CalendarSection()
    {
        CalendarOverview calendar = _data.Calendar;
        var lines = new List<Line>();
        string headline = CalendarHeadline(calendar);
        // Stale data were read on another day, possibly before midnight: absolute dates only, never Dnes or Zítra (P3-02).
        DateOnly? relativeTo = calendar.State == DataState.Stale ? null : calendar.Today;
        foreach (CalendarEntry entry in calendar.Entries)
            lines.Add(new($"{NoteRules.Label(entry.Kind)} · {entry.Text}", Tone.Normal, When(entry, relativeTo)));
        if (calendar.More > 0) lines.Add(new($"a {Count(calendar.More, "další poznámka", "další poznámky", "dalších poznámek")} v Calendaru", Tone.Muted));
        if (calendar.State == DataState.Unavailable) lines.Add(new("Calendar není v této instalaci k dispozici.", Tone.Muted));
        if (calendar.State == DataState.Empty) lines.Add(new("Nic naplánovaného na nejbližších 14 dní.", Tone.Muted));
        if (calendar.State == DataState.Stale && calendar.Entries.Count == 0)
            lines.Add(new("Při posledním načtení nebylo na 14 dní nic naplánováno.", Tone.Muted));
        if (calendar.Message is { } message) lines.Add(new(message, calendar.State == DataState.Stale ? Tone.Warning : Tone.Error));
        if (calendar.State == DataState.Stale) lines.Add(new("Zobrazené poznámky nemusí být aktuální.", Tone.Warning));
        return new("calendar", "Calendar · 14 dní", headline, calendar.State == DataState.Error ? Tone.Error : Tone.Normal, lines, null,
            _calendarRegistered ? _calendarLink : null);
    }

    private Section BackupSection()
    {
        BackupOverview backups = _data.Backups;
        var lines = new List<Line>();
        string headline;
        if (backups.Reading is { } reading)
        {
            // The evidence status reads "first fact · further facts"; the first one is the headline.
            string[] parts = reading.Status.Split(" · ", StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
            headline = parts.Length == 0 ? "Automatické zálohy" : "Automatické zálohy · " + parts[0];
            foreach (string part in parts.Skip(1))
                lines.Add(new(char.ToUpper(part[0], Czech) + part[1..], part.StartsWith("zkontrolujte", StringComparison.Ordinal) ? Tone.Warning : Tone.Muted));
            if (reading.Verified is { } verified)
                lines.Add(new("Ověřená automatická záloha " + verified.ToLocalTime().ToString("d. M. yyyy 'v' H:mm", Czech), Tone.Muted));
        }
        else headline = backups.State switch
        {
            DataState.Loading => "Zjišťuji stav záloh…",
            DataState.Error => "Stav záloh nelze přečíst",
            _ => "Stav záloh není k dispozici"
        };
        if (backups.Notice is { } notice) lines.Add(new(notice, Tone.Warning));
        if (backups.Message is { } message) lines.Add(new(message, backups.State == DataState.Stale ? Tone.Warning : Tone.Error));
        if (backups.State == DataState.Unavailable) lines.Add(new("Zálohování není v této instalaci integrované.", Tone.Muted));
        return new("backups", "Zálohování", headline, backups.State == DataState.Error ? Tone.Error : Tone.Normal, lines, null, _backupsLink);
    }

    /// <summary>
    /// Headline of the Calendar section. The count of today's notes comes from all notes read (P3-01), not from the limited
    /// list. Stale data name the day they were read on instead of claiming today (P3-02).
    /// </summary>
    internal static string CalendarHeadline(CalendarOverview calendar) => calendar.State switch
    {
        DataState.Loading => "Načítám poznámky…",
        DataState.Unavailable => "Poznámky nejsou k dispozici",
        DataState.Error => "Poznámky nelze přečíst",
        DataState.Empty => "Žádné poznámky na 14 dní",
        DataState.Stale => "Poznámky načtené " + calendar.Today.ToString("d. M.", Czech),
        _ => calendar.TodayCount > 0 ? "Dnes " + TodaySummary(calendar.TodayCount - calendar.TodayEvents, calendar.TodayEvents) : "Nejbližší poznámky"
    };

    /// <summary>
    /// „2 poznámky a 1 událost“: poznámky bez času a události s časem zvlášť (RH-077 CAL-S4); nulová část se vynechá.
    /// Ve spojeném titulku drží pevné mezery číslo u slova a spojku „a“ u následující části, aby úzký sloupec
    /// nezalomil „a 2 | události“.
    /// </summary>
    internal static string TodaySummary(int notes, int events)
    {
        if (notes <= 0 || events <= 0) return notes > 0 ? Count(notes, "poznámka", "poznámky", "poznámek") : Count(events, "událost", "události", "událostí");
        const char Fixed = (char)0xA0; // pevná mezera U+00A0
        return Count(notes, "poznámka", "poznámky", "poznámek").Replace(' ', Fixed) + " a" + Fixed +
            Count(events, "událost", "události", "událostí").Replace(' ', Fixed);
    }

    /// <summary>Date label of an entry: relative to <paramref name="today"/>, or absolute when it is null (stale data).</summary>
    internal static string When(CalendarEntry entry, DateOnly? today)
    {
        // RH-077 O10: a timed event shows its start; today's events only the time ("09:00"), others "Zítra 10:00".
        if (entry.AllDay)
            return "Celý den · " + (entry.From == entry.To ? Day(entry.From, today) :
                Day(entry.From, today) + " – " + entry.To.ToString("d. M.", Czech));
        if (entry.Time is { } slot && today is { } now && entry.From < now)
            return "do " + entry.To.ToString("d. M.", Czech) + " " + TimeText.FormatEnd(slot.EndMinute);
        if (entry.Time is { } timedSlot)
        {
            string start = TimeText.Format(timedSlot.StartMinute);
            return today is { } current && entry.From == current ? start : Day(entry.From, today) + " " + start;
        }
        // A note that already runs ends on a date, like the Calendar's own "do 8. 12." (never "do Dnes" or "do Zítra").
        if (today is { } day && entry.From < day) return "do " + entry.To.ToString("d. M.", Czech);
        string from = Day(entry.From, today);
        return entry.To == entry.From ? from : from + " – " + entry.To.ToString("d. M.", Czech);
    }

    private static string Day(DateOnly day, DateOnly? today) =>
        day == today ? "Dnes" : day == today?.AddDays(1) ? "Zítra" :
        Czech.DateTimeFormat.GetAbbreviatedDayName(day.DayOfWeek) + " " + day.ToString("d. M.", Czech);

    internal static string Count(int count, string one, string few, string many) =>
        $"{count} " + (count == 1 ? one : count is >= 2 and <= 4 ? few : many);

    private void UpdateAccessibility()
    {
        var text = new StringBuilder();
        foreach (Section section in Sections())
        {
            text.Append(section.Label).Append(": ").Append(section.Headline);
            foreach (Line line in section.Lines) text.Append(". ").Append(Compose(line));
            text.Append(". ");
        }
        AccessibleDescription = text.ToString().Trim();
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing) _data.Changed -= OnDataChanged;
        base.Dispose(disposing);
    }
}
