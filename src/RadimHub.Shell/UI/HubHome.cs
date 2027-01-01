using RadimHub.Contracts;
using RadimHub.Core;
using RadimHub.Modules.Memoir.UI;

namespace RadimHub.Shell.UI;

/// <summary>
/// Home screen of the Shell (RH-066 RN-03 Command Center; adaptive and with four layouts since RN-03.1). One set of
/// controls serves every layout: one <see cref="HubClock"/>, one <see cref="ModuleCard"/> per module,
/// one <see cref="PlannedModuleCard"/> per placeholder and one <see cref="HomeDashboard"/> over one
/// <see cref="HomeDashboardData"/>. A layout only changes the presentation of these controls and where they sit, so a
/// switch creates, subscribes and disposes nothing. The clock sits in the bottom right corner of every layout. The home
/// scrolls vertically only; the adaptive rules are in <see cref="LayoutFor"/>.
/// </summary>
public sealed class HubHome : Panel
{
    internal const int MaxColumns = 8, ClockGap = 32;
    internal static string Category(string id) => id switch
    {
        "ImageConverter" or "XmlFeedExplorer" or "PdfConverter" or "Harvester" => "Pracovní nástroje",
        "Rozcestnik" or "Kalendar" or "Memoir" or "AddressBook" => "Organizace a plánování",
        // SET-R13: Mastermind belongs with the catalogues; this one source serves all four layouts.
        "Mastermind" or "Archivist" or "Cookbook" => "Katalogy a sbírky",
        "ArchiveTool" => "Soubory a úložiště",
        "Arcade" => "Zábava a minihry",
        _ => "Aplikace"
    };

    private sealed record Group(Label Heading, List<ModuleCard> Active, List<PlannedModuleCard> Planned);
    private readonly List<Group> _groups = [];
    private IEnumerable<Group> VisibleGroups => _groups.Where(group => group.Active.Count > 0 || ShowPlanned);
    private readonly List<ModuleCard> _buttons = [];
    internal HomeCards Options { get; private set; } = new();
    private HomeAppearance _appearance = new();
    private bool _panelShown;
    private bool ShowPlanned => !Options.HidePlanned && _planned.Count > 0;

    internal void SetCards(HomeCards options)
    {
        if (Options == options) return;
        Options = options;
        ApplyMode();
    }

    private readonly Control _divider = new() { Name = "HomeDivider", TabStop = false, AccessibleRole = AccessibleRole.Separator };
    /// <summary>SET-03: the launcher bar of Application Dock; it hosts the module tiles only while the dock is shown.</summary>
    private readonly HomeDockBar _dock = new() { TabIndex = 0 };
    /// <summary>RH-080: the application panel of Dashboard Workspace; it scrolls on its own while the overview scrolls with the home.</summary>
    private readonly Panel _side = new() { Name = "HomeAppPanel", AccessibleName = "Aplikační panel", Visible = false, TabIndex = 0 };
    private readonly List<Control> _lentItems = [];
    private ScrollableControl? _lent;
    private Control[] _homeOrder = [];
    private Rectangle _dockBounds, _sideBounds;
    private int _dockReserve;
    internal HomeDockBar DockBar => _dock;
    internal Panel AppPanel => _side;
    private readonly HubClock _clock;
    private readonly HomeDashboardData _data;
    private readonly HomeDashboard _dashboard;
    private readonly ToolTip _tips = new() { AutoPopDelay = 15000 };
    private readonly TimeProvider _time;
    private readonly List<ModuleCard> _cards = [];
    private readonly List<PlannedModuleCard> _planned = [];
    private ShellPalette _palette = ShellPalette.For(HubTheme.Dark);
    private Form? _form;
    private MemoirHomeBoard? _board;
    private bool _arranging, _active;
    /// <summary>The pinned Memoir notes (MEM-02B): one board for every layout, shown when chosen in Settings.</summary>
    internal MemoirHomeBoard? Board => _board;
    private bool ShowBoard => _board is not null && _appearance.Notes;

    /// <summary>Adds the one Home board; every layout places it in its free working area.</summary>
    internal void SetBoard(MemoirHomeBoard board)
    {
        if (_board is not null) return;
        _board = board;
        board.TabIndex = _buttons.Count + 1;
        board.Visible = ShowBoard;
        board.HeightChanged += (_, _) => PerformLayout();
        Controls.Add(board);
        board.ApplyTheme(_palette.IsDark, BackColor);
        PerformLayout();
    }
    public IReadOnlyList<ModuleCard> Cards => _cards;
    /// <summary>Inactive placeholders of approved future modules; never part of navigation or the Tab order.</summary>
    public IReadOnlyList<PlannedModuleCard> PlannedCards => _planned;
    public HubClock Clock => _clock;
    internal HomeDashboard Overview => _dashboard;
    internal HomeDashboardData Data => _data;
    /// <summary>Opens the Shell's existing task overview from the dashboard; set by the main window.</summary>
    [System.ComponentModel.DesignerSerializationVisibility(System.ComponentModel.DesignerSerializationVisibility.Hidden)]
    internal Action? ShowTasks { get; set; }
    /// <summary>Opens Settings directly to Backups and Maintenance from the dashboard; set by the main window.</summary>
    [System.ComponentModel.DesignerSerializationVisibility(System.ComponentModel.DesignerSerializationVisibility.Hidden)]
    internal Action? ShowBackups { get; set; }
    /// <summary>True when the clock does not share the bottom row with other content and follows it on its own row.</summary>
    internal bool ClockStacked { get; private set; }
    /// <summary>Number of module columns of the last layout (Classic Grid cards, panel rows or editorial lines).</summary>
    internal int Columns { get; private set; }
    /// <summary>The adaptive rules applied by the last layout (logical units).</summary>
    internal HomeLayout Adaptive { get; private set; }
    /// <summary>Main content block of the last layout in client coordinates (without the scroll offset).</summary>
    internal Rectangle Block { get; private set; }
    /// <summary>The application panel of Dashboard Workspace in client coordinates; empty in the other layouts.</summary>
    internal Rectangle PanelBand { get; private set; }
    /// <summary>Number of layout passes; a clock minute must not add any.</summary>
    internal int Arrangements { get; private set; }

    /// <summary>The layout shown; a change rearranges the same controls without restarting anything.</summary>
    [System.ComponentModel.DesignerSerializationVisibility(System.ComponentModel.DesignerSerializationVisibility.Hidden)]
    internal HomeLayoutKind Mode
    {
        get;
        set
        {
            if (field == value) return;
            field = value;
            ApplyMode();
        }
    }

    /// <summary>Test hook: lays out and paints the home as at the given scale instead of the monitor DPI.</summary>
    [System.ComponentModel.DesignerSerializationVisibility(System.ComponentModel.DesignerSerializationVisibility.Hidden)]
    internal float? ScaleOverride
    {
        get;
        set
        {
            field = value;
            _clock.ScaleOverride = value;
            _dashboard.ScaleOverride = value;
            foreach (ModuleCard card in _buttons) card.ScaleOverride = value;
            foreach (PlannedModuleCard card in _planned) card.ScaleOverride = value;
            PerformLayout();
        }
    }
    private float HomeScale => ScaleOverride ?? DeviceDpi / 96f;
    public HubHome(IEnumerable<ModuleInfo> modules, Action<string> open) : this(modules, open, []) { }
    internal HubHome(IEnumerable<ModuleInfo> modules, Action<string> open, IEnumerable<PlannedModule> planned, TimeProvider? time = null, Action? showSettings = null)
    {
        _time = time ?? TimeProvider.System;
        string[] order = ["ImageConverter", "XmlFeedExplorer", "PdfConverter", "Harvester", "Rozcestnik", "Kalendar", "Memoir",
            "AddressBook", "Mastermind", "Archivist", "Cookbook", "ArchiveTool", "Arcade"];
        int Rank(string id)
        {
            int index = Array.IndexOf(order, id);
            return index < 0 ? order.Length : index;
        }
        ModuleInfo[] registered = modules.OrderBy(module => Rank(module.Id)).ToArray();
        // Created first: setting Dock or AutoScroll already lays the home out.
        _clock = new HubClock(_time);
        _data = new HomeDashboardData(registered.Length, Today);
        _dashboard = new HomeDashboard(_data, registered.Any(module => module.Id == "Kalendar"), () => ShowTasks?.Invoke(),
            () => open("Kalendar"), openBackups: showSettings is not null ? () => ShowBackups?.Invoke() : null);
        // A new day with another date, name day or holiday may need another clock size (RN-03 review P3-01).
        _clock.ContentSizeChanged += (_, _) => PerformLayout();
        _clock.DayChanged += (_, _) => _data.Refresh(Today);
        _data.Changed += UpdateLiveCard;
        _dashboard.HeightChanged += (_, _) => PerformLayout();
        SuspendLayout();
        AutoScroll = true; Dock = DockStyle.Fill; DoubleBuffered = true; TabStop = false;
        // The launcher bar is first in the z-order: the main area of the dock scrolls under it.
        Controls.AddRange([_dock, _side, _clock, _divider]);
        RadimHub.Controls.PanelScroll.Attach(_side);
        foreach (ModuleInfo module in registered)
        {
            var card = new ModuleCard(module) { TabIndex = _cards.Count };
            card.Click += (_, _) => open(module.Id); _cards.Add(card); Controls.Add(card);
        }
        foreach (PlannedModule module in planned.OrderBy(module => Rank(module.Id)))
        {
            var card = new PlannedModuleCard(module);
            _planned.Add(card); Controls.Add(card);
        }
        _buttons.AddRange(_cards);
        Label Heading(string text)
        {
            var label = new Label { Text = text, AutoSize = false, UseMnemonic = false };
            Controls.Add(label);
            return label;
        }
        foreach (string category in _cards.Select(card => Category(card.Module.Id))
            .Concat(_planned.Select(card => Category(card.Module.Id))).Distinct())
        {
            _groups.Add(new(Heading(category), _cards.Where(card => Category(card.Module.Id) == category).ToList(),
                _planned.Where(card => Category(card.Module.Id) == category).ToList()));
        }
        if (showSettings is not null)
        {
            var settings = new ModuleCard { TabIndex = _buttons.Count };
            settings.Click += (_, _) => showSettings();
            _buttons.Add(settings);
            Controls.Add(settings);
            _groups.Add(new(Heading("Systém"), [settings], []));
        }
        _dashboard.TabIndex = _buttons.Count;
        Controls.Add(_dashboard);
        ApplyMode();
        ResumeLayout();
    }

    private DateOnly Today => DateOnly.FromDateTime(_time.GetLocalNow().DateTime);

    /// <summary>Read-only sources of the overview; null shows its sections as unavailable.</summary>
    internal void SetSources(HomeSources? sources)
    {
        _data.Sources = sources;
        UpdateActivity(force: true);
    }

    /// <summary>The Shell's status snapshot (state, tasks, open modules); applied only on a real change.</summary>
    internal void SetOverview(ShellOverview overview) => _data.SetShell(overview);

    internal void SetAppearance(HomeAppearance appearance, bool panelShown)
    {
        if (_appearance == appearance && _panelShown == panelShown) return;
        _appearance = appearance;
        _panelShown = panelShown;
        _dashboard.SetSummaryOnly(panelShown);
        if (_board is not null) _board.Visible = ShowBoard;
        UpdateLiveCard();
        ApplyPalette(_palette);
        UpdateActivity(force: false);
        PerformLayout();
    }

    private void UpdateLiveCard()
    {
        if (_cards.FirstOrDefault(c => c.Module.Id == "Kalendar") is not { } card) return;
        var calendar = _data.Calendar;
        string? text = !_appearance.LiveCards ? null : calendar.State == DataState.Ready &&
            calendar.TodayCount == 0 && calendar.Entries.FirstOrDefault() is { } entry
            ? HomeDashboard.When(entry, calendar.Today) + " · " + entry.Text
            : HomeDashboard.CalendarHeadline(calendar);
        if (card.SetLiveText(text) && Mode == HomeLayoutKind.ApplicationDock) PerformLayout();
    }

    private HomeCardMetrics _metrics = new(new(), CardPresentation.Card);

    private void ApplyMode()
    {
        SuspendLayout();
        foreach (Group group in _groups)
            group.Heading.Visible = (group.Active.Count > 0 || ShowPlanned) && Mode != HomeLayoutKind.ApplicationDock;
        // The dock lends the tiles to its bar; Dashboard Workspace decides between its panel and the home in its layout.
        if (Mode != HomeLayoutKind.DashboardWorkspace) Lend(Mode == HomeLayoutKind.ApplicationDock ? _dock : null);
        _dock.Visible = Mode == HomeLayoutKind.ApplicationDock;
        if (Mode != HomeLayoutKind.DashboardWorkspace) _side.Visible = false;
        _metrics = new(Options, Mode switch
        {
            HomeLayoutKind.DashboardWorkspace => CardPresentation.Row,
            HomeLayoutKind.ApplicationDock => CardPresentation.Dock,
            HomeLayoutKind.EditorialWorkspace => CardPresentation.Line,
            _ => CardPresentation.Card
        });
        foreach (ModuleCard card in _buttons)
        {
            card.Metrics = _metrics;
            _tips.SetToolTip(card, card.IsSettings ? card.Module.Description : $"{card.Module.Description}\nVerze {card.Module.Version}");
        }
        foreach (PlannedModuleCard card in _planned)
        {
            card.Metrics = _metrics;
            card.Visible = ShowPlanned;
            _tips.SetToolTip(card, card.Module.Description + "\nModul se připravuje.");
        }
        _dashboard.Presentation = Mode switch
        {
            HomeLayoutKind.ApplicationDock => OverviewPresentation.Hero,
            HomeLayoutKind.EditorialWorkspace => OverviewPresentation.Editorial,
            _ => OverviewPresentation.Panel
        };
        // Classic Grid reads only for an enabled card or panel.
        _dashboard.Visible = Mode != HomeLayoutKind.ClassicGrid;
        _divider.Visible = Mode == HomeLayoutKind.EditorialWorkspace;
        AutoScrollPosition = Point.Empty;
        ApplyPalette(_palette);
        // Leaving Classic Grid reads once; a switch between two layouts with the overview reads nothing new.
        UpdateActivity(force: false);
        ResumeLayout(false);
        PerformLayout();
        Invalidate();
    }

    /// <summary>
    /// SET-R15: the tinted home background. It used the full hover tone (teal), which read too green; it is now halfway
    /// between the canvas and that tone. Off and the immediate switch are unchanged; no new setting.
    /// </summary>
    internal static Color Tint(ShellPalette palette) => ModuleCard.Blend(palette.Canvas, palette.Hover, 45);

    public void ApplyPalette(ShellPalette palette)
    {
        _palette = palette;
        bool contrast = SystemInformation.HighContrast;
        BackColor = contrast ? SystemColors.Window : _appearance.Tinted ? Tint(palette) : palette.Canvas;
        foreach (Group group in _groups)
            group.Heading.ForeColor = contrast ? SystemColors.WindowText
            : Mode == HomeLayoutKind.EditorialWorkspace ? ModuleCard.Blend(palette.AccentLight, palette.Text, 20)
            : Mode == HomeLayoutKind.DashboardWorkspace ? palette.Muted : palette.Text;
        _divider.BackColor = contrast ? SystemColors.WindowText : palette.Border;
        _dock.Palette = palette;
        RadimHub.Controls.PanelScroll.ApplyTheme(_side, palette.IsDark);
        _clock.Palette = palette;
        _dashboard.Palette = palette;
        foreach (ModuleCard card in _buttons) card.Palette = palette;
        foreach (PlannedModuleCard card in _planned) card.Palette = palette;
        UpdateBackColors();
        _board?.ApplyTheme(palette.IsDark, BackColor);
        Invalidate();
    }

    /// <summary>The application panel of Dashboard Workspace has its own surface; everything else sits on the canvas.</summary>
    private Color BandColor => SystemInformation.HighContrast ? SystemColors.Window : _palette.Chrome;

    private void UpdateBackColors()
    {
        Color canvas = BackColor, band = PanelBand.Width > 0 ? BandColor : canvas;
        foreach (Group group in _groups) group.Heading.BackColor = band;
        _clock.BackColor = canvas;
        _dashboard.BackColor = canvas;
        // The dock tiles sit on the surface of the launcher bar.
        Color item = _lent == _dock ? _dock.Surface : band;
        _side.BackColor = BandColor;
        foreach (ModuleCard card in _buttons) card.BackColor = item;
        foreach (PlannedModuleCard card in _planned) card.BackColor = item;
    }

    // WinForms tells children only when a parent becomes visible, not when it is hidden: stop the clock here.
    protected override void OnVisibleChanged(EventArgs e)
    {
        base.OnVisibleChanged(e);
        UpdateVisibility();
    }

    internal void UpdateVisibility()
    {
        _clock.UpdateRunning();
        UpdateActivity(force: false);
    }

    protected override void OnParentChanged(EventArgs e) { base.OnParentChanged(e); AttachForm(); }
    protected override void OnHandleCreated(EventArgs e) { base.OnHandleCreated(e); AttachForm(); UpdateActivity(force: false); }

    private void AttachForm()
    {
        Form? form = FindForm();
        if (form == _form) return;
        if (_form is not null) _form.Resize -= OnFormResize;
        _form = form;
        if (_form is not null) _form.Resize += OnFormResize;
    }

    private void OnFormResize(object? sender, EventArgs e) => UpdateActivity(force: false);

    /// <summary>
    /// The overview reads only while it is shown: a layout with an overview, the home visible, the window not minimized.
    /// Becoming active (or a forced change of sources or layout) reads once; nothing polls.
    /// </summary>
    private void UpdateActivity(bool force)
    {
        bool backups = _panelShown || Mode != HomeLayoutKind.ClassicGrid;
        bool enableBackups = backups && !_data.IncludeBackups;
        _data.IncludeBackups = backups;
        bool active = !IsDisposed && Visible && (backups || _appearance.LiveCards) &&
            _form is not { WindowState: FormWindowState.Minimized };
        bool start = active && (!_active || force || enableBackups);
        _active = _data.Active = active;
        if (start) _data.Refresh(Today);
    }

    // A switch to or from a high contrast theme changes the system colors at run time.
    protected override void OnSystemColorsChanged(EventArgs e) { base.OnSystemColorsChanged(e); ApplyPalette(_palette); }

    /// <summary>
    /// Lends the tiles (with the category headings for the panel of Dashboard Workspace) to a scrolling container – the
    /// launcher bar of Application Dock or the application panel – or returns them to the home in their former order. The
    /// controls stay the same (RN-03.1: a switch creates nothing).
    /// </summary>
    private void Lend(ScrollableControl? host)
    {
        if (host == _lent) return;
        if (_lent is { } previous)
        {
            SuspendLayout();
            foreach (Control item in _lentItems) Controls.Add(item);
            // The former order first, then anything added meanwhile (the pinned notes board).
            Control[] order = [.. _homeOrder.Where(Controls.Contains), .. Controls.Cast<Control>().Except(_homeOrder)];
            for (int i = 0; i < order.Length; i++) Controls.SetChildIndex(order[i], i);
            ResumeLayout(false);
            _lentItems.Clear();
            _homeOrder = [];
            previous.AutoScrollMinSize = Size.Empty;
            _lent = null;
        }
        if (host is null) return;
        _homeOrder = [.. Controls.Cast<Control>()];
        _lentItems.AddRange(_buttons.Cast<Control>().Concat(_planned));
        if (host == _side) _lentItems.AddRange(_groups.Select(group => group.Heading));
        host.SuspendLayout();
        foreach (Control item in _lentItems) host.Controls.Add(item);
        host.ResumeLayout(false);
        _lent = host;
        UpdateBackColors();
    }

    /// <summary>The bar and the panel stay in place while the home scrolls (scroll bar, wheel or focus).</summary>
    private void KeepDock()
    {
        if (_dock.Visible && _dockBounds.Width > 0 && _dock.Bounds != _dockBounds) _dock.Bounds = _dockBounds;
        if (_side.Visible && _sideBounds.Width > 0 && _side.Bounds != _sideBounds) _side.Bounds = _sideBounds;
    }

    protected override void WndProc(ref Message m)
    {
        base.WndProc(ref m);
        if (m.Msg is 0x0115 or 0x020A) KeepDock();
    }

    protected override void OnPaintBackground(PaintEventArgs e)
    {
        KeepDock();
        base.OnPaintBackground(e);
        if (PanelBand.Width <= 0) return;
        // The application panel spans the whole visible height; scrolling moves its content, not its surface.
        using var band = new SolidBrush(BandColor);
        e.Graphics.FillRectangle(band, 0, 0, PanelBand.Width, ClientSize.Height);
        using var edge = new Pen(SystemInformation.HighContrast ? SystemColors.WindowText : _palette.Border);
        e.Graphics.DrawLine(edge, PanelBand.Width - 1, 0, PanelBand.Width - 1, ClientSize.Height);
    }

    protected override void OnScroll(ScrollEventArgs se) { base.OnScroll(se); KeepDock(); if (PanelBand.Width > 0) Invalidate(new Rectangle(0, 0, PanelBand.Width, ClientSize.Height)); }

    protected override void OnLayout(LayoutEventArgs levent)
    {
        if (_arranging) return;
        _arranging = true;
        try
        {
            // ScrollableControl must inspect the new bounds, not the previous ones.
            // A second pass accounts for a scrollbar changing ClientSize.
            for (int pass = 0; pass < 2; pass++)
            {
                Size previous = ClientSize;
                Arrange();
                base.OnLayout(levent);
                if (ClientSize == previous) break;
            }
        }
        finally { _arranging = false; }
    }

    // Shared values of one layout pass (physical px unless named logical).
    private float _scale;
    private int _scrollY;
    private int Px(float value) => (int)Math.Round(value * _scale);

    private void Arrange()
    {
        Arrangements++;
        _scale = HomeScale;
        _scrollY = AutoScrollPosition.Y;
        // The scrollbar width is always reserved (ClientSize already lacks it while it is visible), so its appearance
        // never changes the layout width.
        int scroll = VerticalScroll.Visible ? 0 : SystemInformation.VerticalScrollBarWidth;
        float width = ClientSize.Width / _scale, height = ClientSize.Height / _scale;
        // Classic Grid places the shown placeholders on the card columns too (MEM-01A); the other layouts count cards only.
        int count = VisibleGroups.Sum(group => Math.Max(1, Mode == HomeLayoutKind.ClassicGrid && ShowPlanned
            ? Math.Max(group.Active.Count, group.Planned.Count) : group.Active.Count));
        HomeLayout layout = Adaptive = LayoutFor(width, height, scroll / _scale, Math.Max(1, count), Options.Size);
        float t = layout.Tier;
        // The clock: 80–110 px time, 18–24 px date and 14–18 px details, growing with the tier.
        _clock.Configure(_appearance, (width - scroll / _scale - 2 * layout.Side) * .96f);
        _clock.SetSizes(HubClock.MinTimeSize + 30 * t, HubClock.MinDateSize + 6 * t, HubClock.MinDetailSize + 4 * t);
        _dashboard.Tier = layout.Tier + .4f * layout.Extra;
        _dockReserve = 0;
        Rectangle band = PanelBand;
        int bottom = Mode switch
        {
            HomeLayoutKind.DashboardWorkspace => ArrangeDashboard(layout, width, scroll),
            HomeLayoutKind.ApplicationDock => ArrangeDock(layout, width, height, scroll),
            HomeLayoutKind.EditorialWorkspace => ArrangeEditorial(layout, width, height, scroll),
            _ => ArrangeClassic(layout)
        };
        if (Mode != HomeLayoutKind.DashboardWorkspace) PanelBand = Rectangle.Empty;
        if (PanelBand != band) { UpdateBackColors(); Invalidate(); }
        AutoScrollMinSize = new(0, bottom - _scrollY + (_dockReserve > 0 ? _dockReserve : Px(24 + 12 * t)));
    }

    /// <summary>Bottom margin above the status bar, or above the launcher bar of the dock (physical px).</summary>
    private int BottomMargin => _dockReserve > 0 ? _dockReserve : Px(24 + 12 * Adaptive.Tier);

    /// <summary>Top of a block of the given height anchored to the bottom of the view, but never above <paramref name="after"/>.</summary>
    private int AnchorBottom(int after, int blockHeight) => Math.Max(after, ClientSize.Height - BottomMargin - blockHeight + _scrollY);

    private int PlaceClock(int right, int after, out int top)
    {
        FitClock(after);
        int width = _clock.ContentWidth + Px(4), height = _clock.HeightFor(width);
        top = AnchorBottom(after, height);
        _clock.Alignment = StringAlignment.Far;
        _clock.SetBounds(right - width, top, width, height);
        return top + height;
    }

    /// <summary>
    /// Chooses the clock sizes: the tier's sizes when the clock fits below <paramref name="after"/> in the view, otherwise
    /// smaller steps down to 80 / 18 / 14 px, so a long holiday line need not push the clock out of the view.
    /// </summary>
    private void FitClock(int after)
    {
        int room = ClientSize.Height - BottomMargin + _scrollY - after;
        for (float tier = Adaptive.Tier; ; tier = Math.Max(0, tier - .25f))
        {
            _clock.SetSizes(HubClock.MinTimeSize + 30 * tier, HubClock.MinDateSize + 6 * tier, HubClock.MinDetailSize + 4 * tier);
            if (tier == 0 || _clock.HeightFor(_clock.ContentWidth + Px(4)) <= room) return;
        }
    }

    private int ArrangeGroup(Group group, int x, int top, int width, int columns, int gap)
    {
        Label heading = group.Heading;
        SetFont(heading, Mode is HomeLayoutKind.ClassicGrid or HomeLayoutKind.EditorialWorkspace ? 11 : 10, FontStyle.Bold);
        heading.SetBounds(x, top, width, heading.Font.Height + Px(4));
        int y = heading.Bottom + Px(5);
        int tile = (width + gap) / columns - gap;
        int height = _metrics.Height(_scale);
        if (_panelShown && Mode == HomeLayoutKind.ClassicGrid && Adaptive.Columns == 2 && !_metrics.IsCompact)
            height -= Px(22);
        y = Grid(group.Active, height, x, y, columns, tile, gap);
        if (ShowPlanned)
            y = Grid(group.Planned, height, x, y, columns, tile, gap);
        return y - gap;
    }

    private int ArrangeList(int x, int top, int width, int columns, int gap = 5)
    {
        Columns = columns;
        int y = top;
        foreach (Group group in VisibleGroups)
            y = ArrangeGroup(group, x, y, width, columns, Px(gap)) + Px(12);
        return y;
    }

    private int ArrangeClassic(HomeLayout layout)
    {
        bool tight = _panelShown && layout.Columns == 2;
        int x = Px(layout.Left), width = Px(layout.Width), gap = Px(tight ? 6 : layout.Gap);
        int top = Px(tight ? 10 : 18) + _scrollY;
        int tile = Math.Min(Px(layout.CardWidth), (width + gap) / layout.Columns - gap);
        // MEM-01A (ADX-F04): categories flow in their fixed order in rows on one column grid. A category takes as many
        // columns as its widest item row (active cards, or placeholders when shown) and starts a new row when it does not
        // fit; the categories of one row share their top, so headings and cards align. Placeholders use the card columns.
        int[] next = Enumerable.Repeat(top, layout.Columns).ToArray();
        int column = 0, rowTop = top, rowBottom = top, rowGap = Px(tight ? 8 : 14);
        Columns = 0;
        foreach (Group group in VisibleGroups)
        {
            int items = Math.Max(group.Active.Count, ShowPlanned ? group.Planned.Count : 0);
            int span = Math.Clamp(items, 1, layout.Columns);
            if (column > 0 && column + span > layout.Columns) { column = 0; rowTop = rowBottom; }
            int left = x + column * (tile + gap);
            int bottom = ArrangeGroup(group, left, rowTop, span * (tile + gap) - gap, span, gap) + rowGap;
            Array.Fill(next, bottom, column, span);
            rowBottom = Math.Max(rowBottom, bottom);
            if (rowTop == top) Columns += Math.Min(group.Active.Count, span);
            column += span;
        }
        int end = next.Max();
        Block = new Rectangle(x, top - _scrollY, width, end - top);
        if (ShowBoard)
        {
            // MEM-02B: the pinned notes take the space below the cards; the clock follows them on its own row.
            int below = PlaceBoard(x, end - rowGap, width);
            ClockStacked = true;
            return PlaceClock(x + width, below + Px(16), out _);
        }
        // The clock may share a row only when it fits entirely in the last column.
        int after = _clock.ContentWidth + Px(12) <= tile ? next[^1] : end;
        ClockStacked = after == end;
        return PlaceClock(x + width, Math.Max(after, end - _clock.ContentHeight), out _);
    }

    // ---- Dashboard Workspace --------------------------------------------------------------------------------------

    private int ArrangeDashboard(HomeLayout layout, float logicalWidth, int scroll)
    {
        float t = layout.Tier;
        int top = Px(20 + 6 * t) + _scrollY;
        int clientWidth = ClientSize.Width - (VerticalScroll.Visible ? 0 : scroll);
        if (logicalWidth >= 1000 && _clock.ContentWidth < clientWidth * .57f)
        {
            // The application panel on the left, the overview dominating the rest. RH-080: the panel stays in place and
            // scrolls on its own; the overview, the notes and the clock scroll with the home.
            int panel = Px(Math.Clamp(logicalWidth * .26f, 300, 360 + 60 * t + 160 * layout.Extra));
            PanelBand = new Rectangle(0, 0, panel, ClientSize.Height);
            Lend(_side);
            _sideBounds = new Rectangle(0, 0, panel - 1, ClientSize.Height);
            _side.Bounds = _sideBounds;
            _side.Visible = true;
            int pad = Px(20 + 8 * t), rowX = pad - Px(8), sideTop = Px(20 + 6 * t) + _side.AutoScrollPosition.Y;
            int Rows(int bar) => ArrangeList(rowX, sideTop, panel - 1 - bar - 2 * rowX, 1);
            int panelBottom = Rows(0);
            // A scroll bar takes its width from the rows, so they never run under it.
            int bar = SystemInformation.VerticalScrollBarWidth;
            if (panelBottom - _side.AutoScrollPosition.Y + Px(24) > _side.Height) panelBottom = Rows(bar - Px(8));
            _side.AutoScrollMinSize = new Size(0, panelBottom - _side.AutoScrollPosition.Y + Px(24));
            int left = panel + Px(40 + 24 * t), right = clientWidth - Px(layout.Side);
            int available = Math.Max(Px(200), right - left), width = Math.Min(available, Px(1800 + 900 * layout.Extra));
            int x = left + (available - width) / 2;
            Block = new Rectangle(x, top - _scrollY, width, 0);
            int y = top;
            int overview = _dashboard.HeightForWidth(width);
            _dashboard.SetBounds(x, y, width, overview);
            y += overview;
            Block = Block with { Height = y - _scrollY - Block.Y };
            // MEM-02B: the pinned notes fill the free middle below the overview.
            y = PlaceBoard(x, y, width);
            int clockBottom = PlaceClock(x + width, y + Px(24 + 8 * t), out int clockTop);
            ClockStacked = clockTop > ClientSize.Height - BottomMargin - _clock.Height + _scrollY;
            return clockBottom;
        }
        // Compact: the application rows first, the overview below them.
        PanelBand = Rectangle.Empty;
        _side.Visible = false;
        Lend(null);
        int frameX = Px(layout.Left), frame = Px(layout.Width);
        int yy = ArrangeList(frameX, top, frame, frame >= Px(640) ? 2 : 1) + Px(12);
        Block = new Rectangle(frameX, top - _scrollY, frame, yy - top);
        int dashboard = _dashboard.HeightForWidth(frame);
        _dashboard.SetBounds(frameX, yy, frame, dashboard);
        ClockStacked = true;
        return PlaceClock(frameX + frame, PlaceBoard(frameX, yy + dashboard, frame) + Px(28), out _);
    }

    // ---- Application Dock -----------------------------------------------------------------------------------------

    private (int X, int Width) Frame(HomeLayout layout, float width, float height, int scroll, float cap)
    {
        float bar = scroll / _scale;
        float frame = Math.Max(1, Math.Min(width - layout.Side * 2 - bar, Math.Min(cap, Math.Max(1200, height * 2))));
        float left = Math.Max(layout.Side, (width - bar - frame) / 2);
        return (Px(left), Px(frame));
    }

    private int ArrangeDock(HomeLayout layout, float logicalWidth, float logicalHeight, int scroll)
    {
        float t = layout.Tier;
        (int x, int width) = Frame(layout, logicalWidth, logicalHeight, scroll, 3000);

        // SET-03: one row of launcher tiles; categories are divided by separators, never wrapped. The plate is centered
        // and as wide as its tiles; wider content scrolls inside the band.
        // All tiles share one width: at least the icon with a margin, and the longest shown name without an ellipsis.
        int item = _metrics.DockWidth(_scale), itemHeight = _metrics.Height(_scale);
        using (var font = HubDrawing.Font(_metrics.DockFont * _scale))
            foreach (string name in _buttons.Select(card => card.Module.Name).Concat(_planned.Where(_ => ShowPlanned).Select(card => card.Module.Name)))
                item = Math.Max(item, (int)Math.Ceiling(ModuleCard.MeasureGraphics.MeasureString(name, font).Width) + Px(6));
        int gap = Px(2), pad = Px(10), split = Px(14), above = Px(10), margin = Px(12 + 6 * t);
        int content = pad * 2 - gap, groups = 0;
        foreach (Group group in VisibleGroups)
        {
            int count = group.Active.Count + (ShowPlanned ? group.Planned.Count : 0);
            if (count == 0) continue;
            content += count * (item + gap) + (groups++ > 0 ? split - gap : 0);
        }
        bool overflow = content > width;
        int plateWidth = Math.Min(width, content), plateHeight = itemHeight + pad * 2;
        int bandHeight = above + plateHeight + margin + (overflow ? SystemInformation.HorizontalScrollBarHeight : 0);
        // The band gets its height (with room for the scroll bar) before the scroll range, so it never needs a vertical bar.
        _dockBounds = new Rectangle(x, ClientSize.Height - bandHeight, width, bandHeight);
        _dock.Bounds = _dockBounds;
        Size minimum = overflow ? new(content, 0) : Size.Empty;
        if (_dock.AutoScrollMinSize != minimum) _dock.AutoScrollMinSize = minimum;
        _dock.Plate = new Rectangle((width - plateWidth) / 2, above, plateWidth, plateHeight);
        int offset = _dock.AutoScrollPosition.X, cursor = _dock.Plate.X + pad;
        var separators = new List<int>();
        Columns = 0;
        foreach (Group group in VisibleGroups)
        {
            Control[] items = [.. group.Active.Cast<Control>().Concat(group.Planned.Where(_ => ShowPlanned))];
            if (items.Length == 0) continue;
            if (Columns > 0) { separators.Add(cursor - gap + split / 2); cursor += split - gap; }
            foreach (Control control in items)
            {
                control.SetBounds(cursor + offset, above + pad, item, itemHeight);
                cursor += item + gap;
                Columns++;
            }
        }
        _dock.SetSeparators(separators);
        _dockReserve = bandHeight + Px(12 + 4 * t);

        // The main area above the bar: the overview, the pinned notes and the clock in its bottom right corner.
        int top = Px(20 + 6 * t) + _scrollY;
        Block = new Rectangle(x, top - _scrollY, width, 0);
        int overview = _dashboard.HeightForWidth(width);
        _dashboard.SetBounds(x, top, width, overview);
        int y = top + overview;
        Block = Block with { Height = y - _scrollY - Block.Y };
        y = PlaceBoard(x, y, width);
        int clockBottom = PlaceClock(x + width, y + Px(24 + 8 * t), out int clockTop);
        ClockStacked = clockTop > ClientSize.Height - BottomMargin - _clock.Height + _scrollY;
        return clockBottom;
    }

    // ---- Editorial Workspace --------------------------------------------------------------------------------------

    private int ArrangeEditorial(HomeLayout layout, float logicalWidth, float logicalHeight, int scroll)
    {
        float t = layout.Tier;
        (int x, int width) = Frame(layout, logicalWidth, logicalHeight, scroll, 2600);
        int top = Px(20 + 6 * t) + _scrollY;
        bool wide = width >= Px(1000) && _clock.ContentWidth < width * .50f;
        int left = wide ? Math.Min((int)(width * .42f), Px(520 + 100 * layout.CardTier)) : width;
        int columnGap = wide ? Math.Max(Px(48), (int)(width * .06f)) : 0;
        Block = new Rectangle(x, top - _scrollY, left, 0);
        int appsTop = top;
        _divider.SetBounds(x, top, left, Math.Max(1, Px(1)));
        // SET-02 (direction A): typographic rows divided by hairlines, without gaps.
        int y = ArrangeList(x, top + Px(10), left, 1, gap: 0);
        Block = Block with { Height = y - _scrollY - Block.Y };
        if (wide)
        {
            // The overview starts level with the application list, the clock closes the right column.
            int rightX = x + left + columnGap, rightWidth = width - left - columnGap;
            int overview = _dashboard.HeightForWidth(rightWidth);
            _dashboard.SetBounds(rightX, appsTop, rightWidth, overview);
            // MEM-02B: the pinned notes continue the right column below the overview.
            int notes = PlaceBoard(rightX, appsTop + overview, rightWidth);
            int clockBottom = PlaceClock(x + width, notes + Px(40 + 8 * t), out int clockTop);
            ClockStacked = clockTop > ClientSize.Height - BottomMargin - _clock.Height + _scrollY;
            return Math.Max(y, clockBottom);
        }
        y += Px(36 + 8 * t);
        int height = _dashboard.HeightForWidth(width);
        _dashboard.SetBounds(x, y, width, height);
        ClockStacked = true;
        return PlaceClock(x + width, PlaceBoard(x, y + height, width) + Px(28), out _);
    }

    /// <summary>
    /// Places the pinned notes below <paramref name="top"/> across <paramref name="width"/> and returns their bottom; without
    /// the board (not chosen, Memoir missing) it returns <paramref name="top"/> and the layout stays exactly as before.
    /// </summary>
    private int PlaceBoard(int x, int top, int width)
    {
        if (!ShowBoard) return top;
        int y = top + Px(24), height = _board!.HeightForWidth(width);
        _board.SetBounds(x, y, width, height);
        return y + height;
    }

    internal static HomeLayout LayoutFor(float width, float height, float scrollBar, int count,
        HomeCardSize size = HomeCardSize.Standard)
    {
        static float Clamp01(float value) => Math.Clamp(value, 0, 1);
        float tier = MathF.Round(Math.Min(Clamp01((width - 1000) / 800), Clamp01((height - 560) / 320)) * 20) / 20;
        float extra = MathF.Round(Math.Min(Clamp01((width - 1900) / 1000), Clamp01((height - 1000) / 600)) * 20) / 20;
        float side = Math.Clamp(width * .04f, 24, 112);
        float content = Math.Max(1, Math.Min(width - side * 2 - scrollBar, Math.Min(3000, Math.Max(1500, height * 2f))));
        float cardTier = (int)size / 2f, gap = 12 + 4 * cardTier;
        float minimum = 260 + 100 * cardTier, maximum = 390 + 140 * cardTier;
        int columns = Math.Clamp((int)((content + gap) / (minimum + gap)), 1, Math.Min(count, MaxColumns));
        if (columns == 3 && count == 4) columns = 2;
        float card = MathF.Floor(Math.Min(maximum, (content - (columns - 1) * gap) / columns));
        float grid = columns * card + (columns - 1) * gap;
        // Until the cards reach their maximum the block spans the content; then it narrows to the grid and is centered.
        float block = card < maximum ? content : Math.Min(content, Math.Max(grid, Math.Min(960, content)));
        float left = Math.Max(side, (width - scrollBar - block) / 2);
        return new(tier, extra, side, left, block, columns, card, gap, cardTier);
    }

    private static int Grid<T>(List<T> cards, int height, int x, int y, int columns, int width, int gap) where T : Control
    {
        for (int start = 0; start < cards.Count; start += columns)
        {
            for (int column = 0; column < columns && start + column < cards.Count; column++)
                cards[start + column].SetBounds(x + column * (width + gap), y, width, height);
            y += height + gap;
        }
        return y;
    }

    private void SetFont(Control control, float points, FontStyle style, string family = "Segoe UI")
    {
        // Only replace owned fonts when the DPI, the adaptive tier or the layout changes, not on every layout.
        float size = points * 96f / 72 * HomeScale;
        if (control.Font.Unit == GraphicsUnit.Pixel && Math.Abs(control.Font.Size - size) < .1f && control.Font.Style == style &&
            control.Font.Name == family) return;
        Font previous = control.Font;
        bool owned = control.Tag is Font;
        control.Font = new Font(family, size, style, GraphicsUnit.Pixel); control.Tag = control.Font;
        if (owned) previous.Dispose();
    }
    protected override void OnDpiChangedAfterParent(EventArgs e) { base.OnDpiChangedAfterParent(e); PerformLayout(); }
    protected override void Dispose(bool disposing)
    {
        if (disposing)
        {
            _data.Changed -= UpdateLiveCard;
            _data.Stop();
            if (_form is not null) { _form.Resize -= OnFormResize; _form = null; }
            _tips.Dispose();
            foreach (Group group in _groups) if (group.Heading.Tag is Font font) font.Dispose();
        }
        base.Dispose(disposing);
    }
}

/// <summary>Result of <see cref="HubHome.LayoutFor"/> in logical px.</summary>
internal readonly record struct HomeLayout(float Tier, float Extra, float Side, float Left, float Width, int Columns,
    float CardWidth, float Gap, float CardTier);
