using RadimHub.Contracts;

namespace RadimHub.Shell.UI;

/// <summary>
/// Home screen of the Shell (RH-066 RN-03 Command Center; adaptive and with four layouts since RN-03.1). One set of
/// controls serves every layout: the intro labels, one <see cref="HubClock"/>, one <see cref="ModuleCard"/> per module,
/// one <see cref="PlannedModuleCard"/> per placeholder and one <see cref="HomeDashboard"/> over one
/// <see cref="HomeDashboardData"/>. A layout only changes the presentation of these controls and where they sit, so a
/// switch creates, subscribes and disposes nothing. The clock sits in the bottom right corner of every layout. The home
/// scrolls vertically only; the adaptive rules are in <see cref="LayoutFor"/>.
/// </summary>
public sealed class HubHome : Panel
{
    internal const int MaxColumns = 8, ClockGap = 32;
    private readonly Label _eyebrow = new() { Name = "HomeEyebrow", AutoSize = false, UseMnemonic = false };
    private readonly Label _title = new() { Name = "HomeTitle", AutoSize = false, UseMnemonic = false };
    private readonly Label _subtitle = new() { Name = "HomeSubtitle", AutoSize = false, UseMnemonic = false };
    private readonly Label _section = new() { Name = "ModulesSection", AutoSize = false, UseMnemonic = false };
    private readonly Label _plannedSection = new() { Name = "PlannedSection", AutoSize = false, UseMnemonic = false };
    private readonly Control _divider = new() { Name = "HomeDivider", TabStop = false, AccessibleRole = AccessibleRole.Separator };
    private readonly HubClock _clock;
    private readonly HomeDashboardData _data;
    private readonly HomeDashboard _dashboard;
    private readonly ToolTip _tips = new() { AutoPopDelay = 15000 };
    private readonly TimeProvider _time;
    private readonly List<ModuleCard> _cards = [];
    private readonly List<PlannedModuleCard> _planned = [];
    private ShellPalette _palette = ShellPalette.For(HubTheme.Dark);
    private Form? _form;
    private bool _arranging, _active;
    public IReadOnlyList<ModuleCard> Cards => _cards;
    /// <summary>Inactive placeholders of approved future modules; never part of navigation or the Tab order.</summary>
    public IReadOnlyList<PlannedModuleCard> PlannedCards => _planned;
    public HubClock Clock => _clock;
    internal HomeDashboard Overview => _dashboard;
    internal HomeDashboardData Data => _data;
    /// <summary>Opens the Shell's existing task overview from the dashboard; set by the main window.</summary>
    [System.ComponentModel.DesignerSerializationVisibility(System.ComponentModel.DesignerSerializationVisibility.Hidden)]
    internal Action? ShowTasks { get; set; }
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
            foreach (ModuleCard card in _cards) card.ScaleOverride = value;
            foreach (PlannedModuleCard card in _planned) card.ScaleOverride = value;
            PerformLayout();
        }
    }
    private float HomeScale => ScaleOverride ?? DeviceDpi / 96f;
    public HubHome(IEnumerable<ModuleInfo> modules, Action<string> open) : this(modules, open, []) { }
    internal HubHome(IEnumerable<ModuleInfo> modules, Action<string> open, IEnumerable<PlannedModule> planned, TimeProvider? time = null)
    {
        _time = time ?? TimeProvider.System;
        ModuleInfo[] registered = modules.ToArray();
        // Created first: setting Dock or AutoScroll already lays the home out.
        _clock = new HubClock(_time);
        _data = new HomeDashboardData(registered.Length, Today);
        _dashboard = new HomeDashboard(_data, registered.Any(module => module.Id == "Kalendar"), () => ShowTasks?.Invoke(),
            () => open("Kalendar"));
        // A new day with another date, name day or holiday may need another clock size (RN-03 review P3-01).
        _clock.ContentSizeChanged += (_, _) => PerformLayout();
        _clock.DayChanged += (_, _) => _data.Refresh(Today);
        _dashboard.HeightChanged += (_, _) => PerformLayout();
        AutoScroll = true; Dock = DockStyle.Fill; DoubleBuffered = true; TabStop = false;
        Controls.AddRange([_eyebrow, _title, _subtitle, _clock, _divider, _section]);
        foreach (ModuleInfo module in registered)
        {
            var card = new ModuleCard(module) { TabIndex = _cards.Count };
            card.Click += (_, _) => open(module.Id); _cards.Add(card); Controls.Add(card);
        }
        foreach (PlannedModule module in planned)
        {
            var card = new PlannedModuleCard(module);
            _planned.Add(card); Controls.Add(card);
        }
        _dashboard.TabIndex = _cards.Count;
        Controls.Add(_plannedSection);
        Controls.Add(_dashboard);
        ApplyMode();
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

    private void ApplyMode()
    {
        (string eyebrow, string title, string subtitle, string section, string planned) = Mode switch
        {
            HomeLayoutKind.DashboardWorkspace => ("RADIMNEXUS", "Pracovní přehled", "Stav aplikace, úlohy, poznámky a zálohy na jednom místě.",
                "Aplikace", "Připravujeme"),
            HomeLayoutKind.ApplicationDock => ("DNES", "Přehled dne", "Co právě běží, co vás čeká a v jakém stavu jsou zálohy.",
                "Aplikace", "Připravujeme"),
            HomeLayoutKind.EditorialWorkspace => ("RADIMNEXUS", "Váš pracovní prostor", "Nástroje a přehled bez zbytečného šumu.",
                "APLIKACE", "PŘIPRAVUJEME"),
            _ => ("NÁSTROJE PRO KAŽDÝ DEN", "Váš pracovní prostor", "Všechny vaše nástroje na jednom místě.", "Vaše aplikace", "Připravujeme")
        };
        _eyebrow.Text = eyebrow; _title.Text = title; _subtitle.Text = subtitle; _section.Text = section; _plannedSection.Text = planned;
        CardPresentation presentation = Mode switch
        {
            HomeLayoutKind.DashboardWorkspace => CardPresentation.Row,
            HomeLayoutKind.ApplicationDock => CardPresentation.Dock,
            HomeLayoutKind.EditorialWorkspace => CardPresentation.Line,
            _ => CardPresentation.Card
        };
        foreach (ModuleCard card in _cards)
        {
            card.Presentation = presentation;
            // The dock shows only the name; its tooltip carries the description and version.
            _tips.SetToolTip(card, presentation == CardPresentation.Dock ? $"{card.Module.Description}\nVerze {card.Module.Version}" : null);
        }
        foreach (PlannedModuleCard card in _planned)
        {
            card.Presentation = presentation;
            _tips.SetToolTip(card, presentation == CardPresentation.Dock ? card.Module.Description + "\nModul se připravuje." : null);
        }
        _dashboard.Presentation = Mode switch
        {
            HomeLayoutKind.ApplicationDock => OverviewPresentation.Hero,
            HomeLayoutKind.EditorialWorkspace => OverviewPresentation.Editorial,
            _ => OverviewPresentation.Panel
        };
        // Classic Grid stays a plain launcher: no overview, no reads.
        _dashboard.Visible = Mode != HomeLayoutKind.ClassicGrid;
        _divider.Visible = Mode != HomeLayoutKind.DashboardWorkspace;
        AutoScrollPosition = Point.Empty;
        ApplyPalette(_palette);
        // Leaving Classic Grid reads once; a switch between two layouts with the overview reads nothing new.
        UpdateActivity(force: false);
        PerformLayout();
        Invalidate();
    }

    public void ApplyPalette(ShellPalette palette)
    {
        _palette = palette;
        bool contrast = SystemInformation.HighContrast;
        BackColor = contrast ? SystemColors.Window : palette.Canvas;
        _eyebrow.ForeColor = contrast ? SystemColors.WindowText : palette.AccentLight;
        _title.ForeColor = contrast ? SystemColors.WindowText : palette.Text;
        _section.ForeColor = _plannedSection.ForeColor = contrast ? SystemColors.WindowText
            : Mode == HomeLayoutKind.EditorialWorkspace ? palette.AccentLight
            : Mode == HomeLayoutKind.DashboardWorkspace ? palette.Muted : palette.Text;
        _subtitle.ForeColor = contrast ? SystemColors.WindowText : palette.Muted;
        _divider.BackColor = contrast ? SystemColors.WindowText : palette.Border;
        _clock.Palette = palette;
        _dashboard.Palette = palette;
        foreach (ModuleCard card in _cards) card.Palette = palette;
        foreach (PlannedModuleCard card in _planned) card.Palette = palette;
        UpdateBackColors();
        Invalidate();
    }

    /// <summary>The application panel of Dashboard Workspace has its own surface; everything else sits on the canvas.</summary>
    private Color BandColor => SystemInformation.HighContrast ? SystemColors.Window : _palette.Chrome;

    private void UpdateBackColors()
    {
        Color canvas = BackColor, band = PanelBand.Width > 0 ? BandColor : canvas;
        foreach (Label label in new[] { _eyebrow, _title, _subtitle }) label.BackColor = canvas;
        _section.BackColor = _plannedSection.BackColor = band;
        _clock.BackColor = canvas;
        _dashboard.BackColor = canvas;
        foreach (ModuleCard card in _cards) card.BackColor = band;
        foreach (PlannedModuleCard card in _planned) card.BackColor = band;
    }

    // WinForms tells children only when a parent becomes visible, not when it is hidden: stop the clock here.
    protected override void OnVisibleChanged(EventArgs e)
    {
        base.OnVisibleChanged(e);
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
        bool active = !IsDisposed && Visible && Mode != HomeLayoutKind.ClassicGrid &&
            _form is not { WindowState: FormWindowState.Minimized };
        bool start = active && (!_active || force);
        _active = _data.Active = active;
        if (start) _data.Refresh(Today);
    }

    // A switch to or from a high contrast theme changes the system colors at run time.
    protected override void OnSystemColorsChanged(EventArgs e) { base.OnSystemColorsChanged(e); ApplyPalette(_palette); }

    protected override void OnPaintBackground(PaintEventArgs e)
    {
        base.OnPaintBackground(e);
        if (PanelBand.Width <= 0) return;
        // The application panel spans the whole visible height; scrolling moves its content, not its surface.
        using var band = new SolidBrush(BandColor);
        e.Graphics.FillRectangle(band, 0, 0, PanelBand.Width, ClientSize.Height);
        using var edge = new Pen(SystemInformation.HighContrast ? SystemColors.WindowText : _palette.Border);
        e.Graphics.DrawLine(edge, PanelBand.Width - 1, 0, PanelBand.Width - 1, ClientSize.Height);
    }

    protected override void OnScroll(ScrollEventArgs se) { base.OnScroll(se); if (PanelBand.Width > 0) Invalidate(new Rectangle(0, 0, PanelBand.Width, ClientSize.Height)); }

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
        // Classic Grid keeps the active modules' columns; the planned section wraps independently.
        int count = Mode == HomeLayoutKind.ClassicGrid ? _cards.Count : Math.Max(_cards.Count, _planned.Count);
        HomeLayout layout = Adaptive = LayoutFor(width, height, scroll / _scale, Math.Max(1, count));
        float t = layout.Tier;
        // The clock: 80–110 px time, 18–24 px date and 14–18 px details, growing with the tier.
        _clock.SetSizes(HubClock.MinTimeSize + 30 * t, HubClock.MinDateSize + 6 * t, HubClock.MinDetailSize + 4 * t);
        // Large logical areas (Extra) let the cards grow in Classic Grid and every item of the overview layouts.
        float items = Mode == HomeLayoutKind.ClassicGrid ? t : layout.CardTier;
        foreach (ModuleCard card in _cards) card.Tier = layout.CardTier;
        foreach (PlannedModuleCard card in _planned) card.Tier = items;
        _dashboard.Tier = items;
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
        AutoScrollMinSize = new(0, bottom - _scrollY + Px(24 + 12 * t));
    }

    /// <summary>Bottom margin above the status bar (physical px).</summary>
    private int BottomMargin => Px(24 + 12 * Adaptive.Tier);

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

    /// <summary>Eyebrow, title and subtitle stacked at the top; returns the bottom (client coordinates).</summary>
    private int PlaceIntro(int x, int y, int width)
    {
        int eyebrow = _eyebrow.Font.Height, title = _title.Font.Height, subtitle = _subtitle.Font.Height;
        int gap = Px(8 + 4 * Adaptive.Tier);
        _eyebrow.SetBounds(x, y, width, eyebrow);
        _title.SetBounds(x - Px(2), y + eyebrow + gap, width + Px(2), title);
        _subtitle.SetBounds(x, y + eyebrow + gap + title + Px(4), width, subtitle);
        return y + eyebrow + gap + title + Px(4) + subtitle;
    }

    private void SetIntroFonts(float title, string titleFamily = "Segoe UI", FontStyle titleStyle = FontStyle.Bold)
    {
        float t = Adaptive.Tier;
        SetFont(_eyebrow, 9 + 1.5f * t, FontStyle.Bold);
        SetFont(_title, title, titleStyle, titleFamily);
        SetFont(_subtitle, 11 + 2.5f * t, FontStyle.Regular);
    }

    // ---- Classic Grid ---------------------------------------------------------------------------------------------

    private int ArrangeClassic(HomeLayout layout)
    {
        float t = layout.Tier;
        SetIntroFonts(28 + 14 * t + 4 * layout.Extra);
        SetFont(_section, 11 + 2 * t, FontStyle.Bold); SetFont(_plannedSection, 11 + 2 * t, FontStyle.Bold);
        int width = Px(layout.Width), gap = Px(layout.Gap);
        int x = Px(layout.Left) + AutoScrollPosition.X;
        int top = Px(28 + 20 * t) + _scrollY;
        Block = new Rectangle(Px(layout.Left), Px(28 + 20 * t), width, 0);

        int y = PlaceIntro(x, top, width) + Px(24 + 12 * t);
        _divider.SetBounds(x, y, width, Math.Max(1, Px(1)));
        y += Px(22 + 10 * t);
        _section.SetBounds(x, y, width, _section.Font.Height + Px(4));
        y += _section.Height + Px(10 + 4 * t);

        Columns = layout.Columns;
        int cardWidth = Math.Min(Px(layout.CardWidth), (width - (layout.Columns - 1) * gap) / layout.Columns);
        y = Grid(_cards, card => card.HeightForWidth(cardWidth), x, y, layout.Columns, cardWidth, gap) - gap;
        Block = Block with { Height = y - _scrollY - Block.Y };

        // Bottom row: the placeholders on the left, the clock on the right, both anchored to the bottom of the view.
        int after = y + Px(28 + 12 * t);
        FitClock(after);
        int clockWidth = _clock.ContentWidth + Px(4), clockHeight = _clock.HeightFor(clockWidth);
        int label = _plannedSection.Font.Height + Px(4), labelGap = Px(10 + 4 * t);
        int beside = width - clockWidth - Px(48 + 16 * t);
        _plannedSection.Visible = _planned.Count > 0;
        if (_planned.Count == 0)
        {
            ClockStacked = true;
            return PlaceClock(x + width, after, out _);
        }
        if (beside >= Px(360))
        {
            ClockStacked = false;
            int columns = Math.Clamp((beside + gap) / (Px(220 + 80 * t) + gap), 1, Math.Min(_planned.Count, 4));
            int tile = (beside - (columns - 1) * gap) / columns;
            int planned = GridHeight(_planned, card => card.HeightForWidth(tile), columns, gap);
            int block = Math.Max(label + labelGap + planned, clockHeight);
            int row = AnchorBottom(after, block);
            int plannedTop = row + block - (label + labelGap + planned);
            _plannedSection.SetBounds(x, plannedTop, beside, label);
            Grid(_planned, card => card.HeightForWidth(tile), x, plannedTop + label + labelGap, columns, tile, gap);
            _clock.Alignment = StringAlignment.Far;
            _clock.SetBounds(x + width - clockWidth, row + block - clockHeight, clockWidth, clockHeight);
            return row + block;
        }
        // Narrow: the placeholders take the full width in the card columns, the clock follows on its own row.
        ClockStacked = true;
        _plannedSection.SetBounds(x, after, width, label);
        int next = Grid(_planned, card => card.HeightForWidth(cardWidth), x, after + label + labelGap, layout.Columns, cardWidth, gap) - gap;
        return PlaceClock(x + width, next + Px(28 + 8 * t), out _);
    }

    // ---- Dashboard Workspace --------------------------------------------------------------------------------------

    private int ArrangeDashboard(HomeLayout layout, float logicalWidth, int scroll)
    {
        float t = layout.Tier;
        SetIntroFonts(24 + 10 * t + 4 * layout.Extra);
        SetFont(_section, 10 + 1.5f * t, FontStyle.Bold); SetFont(_plannedSection, 10 + 1.5f * t, FontStyle.Bold);
        _plannedSection.Visible = _planned.Count > 0;
        int top = Px(28 + 20 * t) + _scrollY;
        int label = _section.Font.Height + Px(4);
        int clientWidth = ClientSize.Width - (VerticalScroll.Visible ? 0 : scroll);
        if (logicalWidth >= 1000)
        {
            // The application panel on the left, the overview dominating the rest.
            int panel = Px(Math.Clamp(logicalWidth * .26f, 300, 360 + 60 * t + 160 * layout.Extra));
            PanelBand = new Rectangle(0, 0, panel, ClientSize.Height);
            int pad = Px(20 + 8 * t), inner = panel - pad * 2, rowX = pad - Px(8), rowWidth = inner + Px(16);
            int y = top;
            _section.SetBounds(pad, y, inner, label);
            y += label + Px(8 + 2 * t);
            Columns = 1;
            foreach (ModuleCard card in _cards)
            {
                int h = card.HeightForWidth(rowWidth);
                card.SetBounds(rowX, y, rowWidth, h);
                y += h + Px(2);
            }
            if (_planned.Count > 0)
            {
                y += Px(18 + 8 * t);
                _plannedSection.SetBounds(pad, y, inner, label);
                y += label + Px(4);
                foreach (PlannedModuleCard card in _planned)
                {
                    int h = card.HeightForWidth(inner);
                    card.SetBounds(pad, y, inner, h);
                    y += h;
                }
            }
            int panelBottom = y;
            int left = panel + Px(40 + 24 * t), right = clientWidth - Px(layout.Side);
            int available = Math.Max(Px(200), right - left), width = Math.Min(available, Px(1800 + 900 * layout.Extra));
            int x = left + (available - width) / 2;
            Block = new Rectangle(x, top - _scrollY, width, 0);
            y = PlaceIntro(x, top, width) + Px(28 + 12 * t);
            int overview = _dashboard.HeightForWidth(width);
            _dashboard.SetBounds(x, y, width, overview);
            y += overview;
            Block = Block with { Height = y - _scrollY - Block.Y };
            int clockBottom = PlaceClock(x + width, y + Px(24 + 8 * t), out int clockTop);
            ClockStacked = clockTop > ClientSize.Height - BottomMargin - _clock.Height + _scrollY;
            return Math.Max(panelBottom, clockBottom);
        }
        // Compact: the application rows first, the overview below them.
        PanelBand = Rectangle.Empty;
        int frameX = Px(layout.Left), frame = Px(layout.Width), gap = Px(layout.Gap);
        int yy = PlaceIntro(frameX, top, frame) + Px(24 + 8 * t);
        _section.SetBounds(frameX, yy, frame, label);
        yy += label + Px(6);
        int columns = Columns = frame >= Px(640) ? 2 : 1;
        int item = (frame - (columns - 1) * gap) / columns;
        yy = Grid(_cards, card => card.HeightForWidth(item), frameX, yy, columns, item, Px(2)) - Px(2);
        if (_planned.Count > 0)
        {
            yy += Px(18);
            _plannedSection.SetBounds(frameX, yy, frame, label);
            yy += label + Px(4);
            yy = Grid(_planned, card => card.HeightForWidth(item), frameX, yy, columns, item, 0);
        }
        yy += Px(24 + 8 * t);
        Block = new Rectangle(frameX, top - _scrollY, frame, yy - top);
        int dashboard = _dashboard.HeightForWidth(frame);
        _dashboard.SetBounds(frameX, yy, frame, dashboard);
        ClockStacked = true;
        return PlaceClock(frameX + frame, yy + dashboard + Px(28), out _);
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
        SetIntroFonts(30 + 14 * t + 4 * layout.Extra);
        SetFont(_section, 10 + 1.5f * t, FontStyle.Bold); SetFont(_plannedSection, 10 + 1.5f * t, FontStyle.Bold);
        (int x, int width) = Frame(layout, logicalWidth, logicalHeight, scroll, 3000);
        int top = Px(28 + 20 * t) + _scrollY;
        Block = new Rectangle(x, top - _scrollY, width, 0);
        int y = PlaceIntro(x, top, width) + Px(28 + 16 * t);
        int overview = _dashboard.HeightForWidth(width);
        _dashboard.SetBounds(x, y, width, overview);
        y += overview;
        Block = Block with { Height = y - _scrollY - Block.Y };

        // The dock: modules, a gap and the placeholders in one flow left of the clock; it wraps to more rows when needed.
        FitClock(y + Px(56 + 16 * t));
        int clockWidth = _clock.ContentWidth + Px(4), clockHeight = _clock.HeightFor(clockWidth);
        int available = width - clockWidth - Px(40 + 16 * t);
        ClockStacked = available < Px(320);
        if (ClockStacked) available = width;
        int itemGap = Px(4), groupGap = Px(28 + 8 * t), rowGap = Px(6);
        int itemHeight = (int)Math.Ceiling(DockMetrics.For(layout.CardTier).Height * _scale);
        var flow = new List<(Control Item, int X, int Row)>();
        int cursor = 0, row = 0, plannedStart = -1;
        void Add(Control item, int itemWidth, int lead)
        {
            if (cursor > 0 && cursor + lead + itemWidth > available) { row++; cursor = 0; lead = 0; }
            cursor += lead;
            flow.Add((item, cursor, row));
            cursor += itemWidth;
        }
        foreach (ModuleCard card in _cards) Add(card, Math.Min(available, card.DockWidth()), cursor == 0 ? 0 : itemGap);
        foreach (PlannedModuleCard card in _planned)
        {
            Add(card, Math.Min(available, card.DockWidth()), cursor == 0 ? 0 : plannedStart < 0 ? groupGap : itemGap);
            if (plannedStart < 0) plannedStart = flow.Count - 1;
        }
        Columns = flow.Count(item => item.Row == 0 && item.Item is ModuleCard);
        int rows = row + 1, dockHeight = rows * itemHeight + (rows - 1) * rowGap;
        int caption = _section.Font.Height + Px(4), captionGap = Px(8);
        int band = caption + captionGap + dockHeight;
        int block = ClockStacked ? band : Math.Max(band, clockHeight);
        int bandTop = AnchorBottom(y + Px(56 + 16 * t), block);
        int dockTop = bandTop + block - dockHeight;
        _divider.SetBounds(x, bandTop - Px(24 + 8 * t), width, Math.Max(1, Px(1)));
        _section.SetBounds(x, dockTop - captionGap - caption, Math.Max(Px(60), available), caption);
        foreach ((Control item, int itemX, int itemRow) in flow)
        {
            int itemWidth = item is ModuleCard card ? Math.Min(available, card.DockWidth()) : Math.Min(available, ((PlannedModuleCard)item).DockWidth());
            item.SetBounds(x + itemX, dockTop + itemRow * (itemHeight + rowGap), itemWidth, itemHeight);
        }
        _plannedSection.Visible = plannedStart >= 0;
        if (plannedStart >= 0)
        {
            Control first = flow[plannedStart].Item;
            _plannedSection.SetBounds(first.Left, first.Top - captionGap - caption, Math.Max(Px(60), x + available - first.Left), caption);
            // Over the second row the caption would cover the first one; the dashed chips speak for themselves there.
            _plannedSection.Visible = flow[plannedStart].Row == 0;
            if (_plannedSection.Visible) _section.Width = Math.Max(Px(40), first.Left - groupGap / 2 - x);
        }
        if (!ClockStacked)
        {
            _clock.Alignment = StringAlignment.Far;
            _clock.SetBounds(x + width - clockWidth, bandTop + block - clockHeight, clockWidth, clockHeight);
            return bandTop + block;
        }
        return PlaceClock(x + width, bandTop + block + Px(24), out _);
    }

    // ---- Editorial Workspace --------------------------------------------------------------------------------------

    private int ArrangeEditorial(HomeLayout layout, float logicalWidth, float logicalHeight, int scroll)
    {
        float t = layout.Tier;
        SetIntroFonts(36 + 20 * t + 6 * layout.Extra, "Segoe UI Light", FontStyle.Regular);
        SetFont(_section, 9.5f + 1.5f * t, FontStyle.Bold); SetFont(_plannedSection, 9.5f + 1.5f * t, FontStyle.Bold);
        _plannedSection.Visible = _planned.Count > 0;
        (int x, int width) = Frame(layout, logicalWidth, logicalHeight, scroll, 2600);
        int top = Px(28 + 20 * t) + _scrollY;
        bool wide = width >= Px(1000);
        int left = wide ? (int)(width * .42f) : width;
        int columnGap = wide ? Math.Max(Px(48), (int)(width * .06f)) : 0;
        Block = new Rectangle(x, top - _scrollY, left, 0);
        int y = PlaceIntro(x, top, Math.Max(left, Math.Min(width, Px(900)))) + Px(28 + 8 * t);
        int label = _section.Font.Height + Px(4);
        int appsTop = y;
        _section.SetBounds(x, y, left, label);
        y += label + Px(8);
        _divider.SetBounds(x, y, left, Math.Max(1, Px(1)));
        y += Math.Max(1, Px(1));
        Columns = 1;
        foreach (ModuleCard card in _cards)
        {
            int h = card.HeightForWidth(left);
            card.SetBounds(x, y, left, h);
            y += h;
        }
        if (_planned.Count > 0)
        {
            y += Px(24 + 8 * t);
            _plannedSection.SetBounds(x, y, left, label);
            y += label + Px(4);
            foreach (PlannedModuleCard card in _planned)
            {
                int h = card.HeightForWidth(left);
                card.SetBounds(x, y, left, h);
                y += h;
            }
        }
        Block = Block with { Height = y - _scrollY - Block.Y };
        if (wide)
        {
            // The overview starts level with the application list, the clock closes the right column.
            int rightX = x + left + columnGap, rightWidth = width - left - columnGap;
            int overview = _dashboard.HeightForWidth(rightWidth);
            _dashboard.SetBounds(rightX, appsTop, rightWidth, overview);
            int clockBottom = PlaceClock(x + width, appsTop + overview + Px(40 + 8 * t), out int clockTop);
            ClockStacked = clockTop > ClientSize.Height - BottomMargin - _clock.Height + _scrollY;
            return Math.Max(y, clockBottom);
        }
        y += Px(36 + 8 * t);
        int height = _dashboard.HeightForWidth(width);
        _dashboard.SetBounds(x, y, width, height);
        ClockStacked = true;
        return PlaceClock(x + width, y + height + Px(28), out _);
    }

    /// <summary>
    /// Adaptive rules of the home (RN-03.1), all in logical px of the home's client area:
    /// <list type="bullet">
    /// <item>Tier t (0–1, in steps of 0.05) grows with both the width (1000 → 1800 px) and the height (560 → 880 px), so a
    /// wide but low window stays compact. Type, spacing, clock (80–110 px) and cards follow t at different rates.</item>
    /// <item>Side margins are 4 % of the width, at least 24 and at most 112 px; the content is at most 2 × the height
    /// (at least 1200 px) and never above 3000 px, so ultrawide windows do not stretch it.</item>
    /// <item>Columns aim at a preferred card width (170 → 400 px with t), at most one row for the current modules and
    /// never below the minimum card width (160 → 260 px). A card is at most 360 → 520 px wide; when the cards stop
    /// growing the content block narrows to the grid (at least 960 px) and is centered.</item>
    /// <item>On large logical areas (from about 1900 × 1000 px, fully at 2900 × 1600 px) an extra factor lets the cards,
    /// their text and the title grow further, up to 720 px wide cards, so a tall maximized window is used as well.</item>
    /// </list>
    /// The other layouts share t, the margins and the ultrawide cap; see their arrangement methods.
    /// </summary>
    internal static HomeLayout LayoutFor(float width, float height, float scrollBar, int count)
    {
        static float Clamp01(float value) => Math.Clamp(value, 0, 1);
        float tier = MathF.Round(Math.Min(Clamp01((width - 1000) / 800), Clamp01((height - 560) / 320)) * 20) / 20;
        float extra = MathF.Round(Math.Min(Clamp01((width - 1900) / 1000), Clamp01((height - 1000) / 600)) * 20) / 20;
        float side = Math.Clamp(width * .04f, 24, 112);
        float content = Math.Max(1, Math.Min(width - side * 2 - scrollBar, Math.Min(3000, Math.Max(1200, height * 2f))));
        float gap = 16 + 8 * tier;
        float preferred = 170 + 230 * tier + 200 * extra, minimum = 160 + 100 * tier, maximum = 360 + 160 * tier + 200 * extra;
        int columns = Math.Clamp((int)Math.Round((content + gap) / (preferred + gap)), 1, Math.Min(count, MaxColumns));
        while (columns > 1 && (content - (columns - 1) * gap) / columns < minimum) columns--;
        float card = MathF.Floor(Math.Min(maximum, (content - (columns - 1) * gap) / columns));
        float grid = columns * card + (columns - 1) * gap;
        // Until the cards reach their maximum the block spans the content; then it narrows to the grid and is centered.
        float block = card < maximum ? content : Math.Min(content, Math.Max(grid, 960));
        float left = Math.Max(side, (width - scrollBar - block) / 2);
        return new(tier, extra, side, left, block, columns, card, gap, tier + .4f * extra);
    }

    private static int Grid<T>(List<T> cards, Func<T, int> height, int x, int y, int columns, int width, int gap) where T : Control
    {
        for (int start = 0; start < cards.Count; start += columns)
        {
            int row = cards.Skip(start).Take(columns).Max(height);
            for (int column = 0; column < columns && start + column < cards.Count; column++)
                cards[start + column].SetBounds(x + column * (width + gap), y, width, row);
            y += row + gap;
        }
        return y;
    }

    private static int GridHeight<T>(List<T> cards, Func<T, int> height, int columns, int gap) where T : Control
    {
        int total = 0;
        for (int start = 0; start < cards.Count; start += columns)
            total += cards.Skip(start).Take(columns).Max(height) + (start > 0 ? gap : 0);
        return total;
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
            _data.Stop();
            if (_form is not null) { _form.Resize -= OnFormResize; _form = null; }
            _tips.Dispose();
            foreach (Label label in Controls.OfType<Label>()) if (label.Tag is Font font) font.Dispose();
        }
        base.Dispose(disposing);
    }
}

/// <summary>Result of <see cref="HubHome.LayoutFor"/> in logical px.</summary>
internal readonly record struct HomeLayout(float Tier, float Extra, float Side, float Left, float Width, int Columns,
    float CardWidth, float Gap, float CardTier);
