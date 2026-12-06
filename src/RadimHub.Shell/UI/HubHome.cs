using RadimHub.Contracts;

namespace RadimHub.Shell.UI;

/// <summary>
/// Home screen of the Shell (RH-066 RN-03, Command Center; adaptive since RN-03.1): the intro with the large clock, a
/// divider, the cards of the registered modules and, below them, the compact inactive placeholders of planned modules.
/// It scrolls vertically only. The layout follows the logical size of the home (window size and DPI) through an
/// adaptive tier; see <see cref="LayoutFor"/> for the rules.
/// </summary>
public sealed class HubHome : Panel
{
    internal const int MaxColumns = 8, ClockGap = 32;
    private readonly Label _eyebrow = new() { Text = "NÁSTROJE PRO KAŽDÝ DEN", AutoSize = false };
    private readonly Label _title = new() { Text = "Váš pracovní prostor", AutoSize = false };
    private readonly Label _subtitle = new() { Text = "Všechny vaše nástroje na jednom místě.", AutoSize = false };
    private readonly Label _section = new() { Name = "ModulesSection", Text = "Vaše aplikace", AutoSize = false };
    private readonly Label _plannedSection = new() { Name = "PlannedSection", Text = "Připravujeme", AutoSize = false };
    private readonly Control _divider = new() { Name = "HomeDivider", TabStop = false, AccessibleRole = AccessibleRole.Separator };
    private readonly HubClock _clock;
    private readonly List<ModuleCard> _cards = [];
    private readonly List<PlannedModuleCard> _planned = [];
    private ShellPalette _palette = ShellPalette.For(HubTheme.Dark);
    private bool _arranging;
    public IReadOnlyList<ModuleCard> Cards => _cards;
    /// <summary>Inactive placeholders of approved future modules; never part of navigation or the Tab order.</summary>
    public IReadOnlyList<PlannedModuleCard> PlannedCards => _planned;
    public HubClock Clock => _clock;
    /// <summary>True when the clock sits below the intro because the width does not fit both side by side.</summary>
    internal bool ClockStacked { get; private set; }
    /// <summary>Number of card columns of the last layout.</summary>
    internal int Columns { get; private set; }
    /// <summary>The adaptive rules applied by the last layout (logical units).</summary>
    internal HomeLayout Adaptive { get; private set; }
    /// <summary>Content block of the last layout in client coordinates (without the scroll offset).</summary>
    internal Rectangle Block { get; private set; }
    /// <summary>Number of layout passes; a clock minute must not add any.</summary>
    internal int Arrangements { get; private set; }
    /// <summary>Test hook: lays out and paints the home as at the given scale instead of the monitor DPI.</summary>
    [System.ComponentModel.DesignerSerializationVisibility(System.ComponentModel.DesignerSerializationVisibility.Hidden)]
    internal float? ScaleOverride
    {
        get;
        set
        {
            field = value;
            _clock.ScaleOverride = value;
            foreach (ModuleCard card in _cards) card.ScaleOverride = value;
            foreach (PlannedModuleCard card in _planned) card.ScaleOverride = value;
            PerformLayout();
        }
    }
    private float HomeScale => ScaleOverride ?? DeviceDpi / 96f;
    public HubHome(IEnumerable<ModuleInfo> modules, Action<string> open) : this(modules, open, []) { }
    internal HubHome(IEnumerable<ModuleInfo> modules, Action<string> open, IEnumerable<PlannedModule> planned, TimeProvider? time = null)
    {
        // Created first: setting Dock or AutoScroll already lays the home out.
        _clock = new HubClock(time ?? TimeProvider.System);
        // A new day with a longer date or name day line needs a wider clock box (RN-03 review P3-01).
        _clock.ContentWidthChanged += (_, _) => PerformLayout();
        AutoScroll = true; Dock = DockStyle.Fill; DoubleBuffered = true; TabStop = false;
        Controls.AddRange([_eyebrow, _title, _subtitle, _clock, _divider, _section]);
        foreach (ModuleInfo module in modules)
        {
            var card = new ModuleCard(module) { TabIndex = _cards.Count };
            card.Click += (_, _) => open(module.Id); _cards.Add(card); Controls.Add(card);
        }
        foreach (PlannedModule module in planned)
        {
            var card = new PlannedModuleCard(module);
            _planned.Add(card); Controls.Add(card);
        }
        _plannedSection.Visible = _planned.Count > 0;
        Controls.Add(_plannedSection);
    }
    public void ApplyPalette(ShellPalette palette)
    {
        _palette = palette;
        bool contrast = SystemInformation.HighContrast;
        BackColor = contrast ? SystemColors.Window : palette.Canvas;
        _eyebrow.ForeColor = contrast ? SystemColors.WindowText : palette.AccentLight;
        _title.ForeColor = _section.ForeColor = _plannedSection.ForeColor = contrast ? SystemColors.WindowText : palette.Text;
        _subtitle.ForeColor = contrast ? SystemColors.WindowText : palette.Muted;
        _divider.BackColor = contrast ? SystemColors.WindowText : palette.Border;
        foreach (Label label in Controls.OfType<Label>()) label.BackColor = BackColor;
        _clock.BackColor = BackColor; _clock.Palette = palette;
        foreach (ModuleCard card in _cards) { card.BackColor = BackColor; card.Palette = palette; }
        foreach (PlannedModuleCard card in _planned) { card.BackColor = BackColor; card.Palette = palette; }
    }
    // WinForms tells children only when a parent becomes visible, not when it is hidden: stop the clock here.
    protected override void OnVisibleChanged(EventArgs e) { base.OnVisibleChanged(e); _clock.UpdateRunning(); }
    // A switch to or from a high contrast theme changes the system colors at run time.
    protected override void OnSystemColorsChanged(EventArgs e) { base.OnSystemColorsChanged(e); ApplyPalette(_palette); }
    protected override void OnLayout(LayoutEventArgs levent)
    {
        if (_arranging) return;
        _arranging = true;
        try
        {
            // ScrollableControl must inspect the new card bounds, not the previous
            // wide row. A second pass accounts for a scrollbar changing ClientSize.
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
    private void Arrange()
    {
        Arrangements++;
        float scale = HomeScale;
        int Px(float value) => (int)Math.Round(value * scale);
        // The scrollbar width is always reserved (ClientSize already lacks it while it is visible), so its appearance
        // never changes the layout width.
        int scroll = VerticalScroll.Visible ? 0 : SystemInformation.VerticalScrollBarWidth;
        HomeLayout layout = Adaptive = LayoutFor(ClientSize.Width / scale, ClientSize.Height / scale, scroll / scale,
            Math.Max(1, Math.Max(_cards.Count, _planned.Count)));
        float t = layout.Tier;
        SetFont(_eyebrow, 9 + 1.5f * t, FontStyle.Bold); SetFont(_title, 28 + 14 * t + 4 * layout.Extra, FontStyle.Bold);
        SetFont(_subtitle, 11 + 2.5f * t, FontStyle.Regular);
        SetFont(_section, 11 + 2 * t, FontStyle.Bold); SetFont(_plannedSection, 11 + 2 * t, FontStyle.Bold);
        _clock.SetSizes(HubClock.MinTimeSize + 36 * t, HubClock.MinDateSize + 5 * t, HubClock.MinDetailSize + 3 * t);
        foreach (ModuleCard card in _cards) card.Tier = layout.CardTier;
        foreach (PlannedModuleCard card in _planned) card.Tier = t;

        int width = Px(layout.Width), gap = Px(layout.Gap);
        int x = Px(layout.Left) + AutoScrollPosition.X;
        int top = Px(28 + 20 * t) + AutoScrollPosition.Y;
        Block = new Rectangle(Px(layout.Left), Px(28 + 20 * t), width, 0);

        // Intro on the left, the clock on the right; stacked when both do not fit side by side.
        int introWidth = new[] { Measure(_eyebrow), Measure(_title), Measure(_subtitle) }.Max() + Px(8);
        int clockWidth = _clock.ContentWidth + Px(4), clockHeight = _clock.ContentHeight;
        int eyebrow = _eyebrow.Font.Height, title = _title.Font.Height, subtitle = _subtitle.Font.Height;
        int introGap = Px(8 + 4 * t);
        int introHeight = eyebrow + introGap + title + Px(4) + subtitle;
        ClockStacked = introWidth + Px(ClockGap) + clockWidth > width;
        int bandHeight = ClockStacked ? introHeight + Px(20) + clockHeight : Math.Max(introHeight, clockHeight);
        int introTop = top + (ClockStacked ? 0 : (bandHeight - introHeight) / 2);
        int introSpace = ClockStacked ? width : width - clockWidth - Px(ClockGap);
        _eyebrow.SetBounds(x, introTop, introSpace, eyebrow);
        _title.SetBounds(x - Px(2), introTop + eyebrow + introGap, introSpace + Px(2), title);
        _subtitle.SetBounds(x, introTop + eyebrow + introGap + title + Px(4), introSpace, subtitle);
        _clock.Alignment = ClockStacked ? StringAlignment.Near : StringAlignment.Far;
        if (ClockStacked) _clock.SetBounds(x, top + introHeight + Px(20), Math.Min(width, clockWidth), clockHeight);
        else _clock.SetBounds(x + width - clockWidth, top + (bandHeight - clockHeight) / 2, clockWidth, clockHeight);

        int y = top + bandHeight + Px(24 + 12 * t);
        _divider.SetBounds(x, y, width, Math.Max(1, Px(1)));
        y += Px(22 + 10 * t);
        _section.SetBounds(x, y, width, _section.Font.Height + Px(4));
        y += _section.Height + Px(10 + 4 * t);

        Columns = layout.Columns;
        int cardWidth = Math.Min(Px(layout.CardWidth), (width - (layout.Columns - 1) * gap) / layout.Columns);
        y = Grid(_cards, card => card.HeightForWidth(cardWidth), x, y, layout.Columns, cardWidth, gap);
        if (_planned.Count > 0)
        {
            // Same columns as the module cards, in their own section below them.
            y += Px(18 + 10 * t);
            _plannedSection.SetBounds(x, y, width, _plannedSection.Font.Height + Px(4));
            y += _plannedSection.Height + Px(10 + 4 * t);
            y = Grid(_planned, card => card.HeightForWidth(cardWidth), x, y, layout.Columns, cardWidth, gap);
        }
        Block = Block with { Height = y - AutoScrollPosition.Y - Block.Y };
        AutoScrollMinSize = new(0, y - AutoScrollPosition.Y + Px(8 + 16 * t));
    }

    /// <summary>
    /// Adaptive rules of the home (RN-03.1), all in logical px of the home's client area:
    /// <list type="bullet">
    /// <item>Tier t (0–1, in steps of 0.05) grows with both the width (1000 → 1800 px) and the height (560 → 880 px), so a
    /// wide but low window stays compact. Type, spacing, clock (64–100 px) and cards follow t at different rates.</item>
    /// <item>Side margins are 4 % of the width, at least 24 and at most 112 px; the content is at most 2 × the height
    /// (at least 1200 px) and never above 3000 px, so ultrawide windows do not stretch it.</item>
    /// <item>Columns aim at a preferred card width (170 → 400 px with t), at most one row for the current modules and
    /// never below the minimum card width (160 → 260 px). A card is at most 360 → 520 px wide; when the cards stop
    /// growing the content block narrows to the grid (at least 960 px) and is centered.</item>
    /// <item>On large logical areas (from about 1900 × 1000 px, fully at 2900 × 1600 px) an extra factor lets the cards,
    /// their text and the title grow further, up to 720 px wide cards, so a tall maximized window is used as well.</item>
    /// </list>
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
    private static int Measure(Label label) =>
        TextRenderer.MeasureText(label.Text, label.Font, Size.Empty, TextFormatFlags.NoPadding | TextFormatFlags.SingleLine).Width;
    private void SetFont(Control control, float points, FontStyle style)
    {
        // Only replace owned fonts when the DPI or the adaptive tier changes, not on every layout.
        float size = points * 96f / 72 * HomeScale;
        if (control.Font.Unit == GraphicsUnit.Pixel && Math.Abs(control.Font.Size - size) < .1f && control.Font.Style == style) return;
        Font previous = control.Font;
        bool owned = control.Tag is Font;
        control.Font = new Font("Segoe UI", size, style, GraphicsUnit.Pixel); control.Tag = control.Font;
        if (owned) previous.Dispose();
    }
    protected override void OnDpiChangedAfterParent(EventArgs e) { base.OnDpiChangedAfterParent(e); PerformLayout(); }
    protected override void Dispose(bool disposing)
    {
        if (disposing) foreach (Label label in Controls.OfType<Label>()) if (label.Tag is Font font) font.Dispose();
        base.Dispose(disposing);
    }
}

/// <summary>Result of <see cref="HubHome.LayoutFor"/> in logical px.</summary>
internal readonly record struct HomeLayout(float Tier, float Extra, float Side, float Left, float Width, int Columns,
    float CardWidth, float Gap, float CardTier);
