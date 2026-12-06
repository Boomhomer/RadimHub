using RadimHub.Contracts;

namespace RadimHub.Shell.UI;

/// <summary>
/// Home screen of the Shell (RH-066 RN-03, Command Center): the intro with the large clock, a divider, the cards of the
/// registered modules in up to four columns and, below them, the compact inactive placeholders of planned modules.
/// It scrolls vertically only and lays itself out from the current width and DPI.
/// </summary>
public sealed class HubHome : Panel
{
    internal const int MaxWidth = 1160, MinCard = 160, MaxColumns = 4, Gap = 16, ClockGap = 32;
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
        float scale = HomeScale;
        int Px(float value) => (int)Math.Round(value * scale);
        SetFont(_eyebrow, 9, FontStyle.Bold); SetFont(_title, 28, FontStyle.Bold); SetFont(_subtitle, 11, FontStyle.Regular);
        SetFont(_section, 11, FontStyle.Bold); SetFont(_plannedSection, 11, FontStyle.Bold);
        int padding = Px(ClientSize.Width < Px(680) ? 24 : 40), gap = Px(Gap);
        // The scrollbar width is always reserved, so its appearance never reflows the grid.
        int available = Math.Max(1, ClientSize.Width - padding * 2 - SystemInformation.VerticalScrollBarWidth);
        int width = Math.Min(Px(MaxWidth), available);
        int x = Math.Max(padding, (ClientSize.Width - SystemInformation.VerticalScrollBarWidth - width) / 2) + AutoScrollPosition.X;
        int top = Px(28) + AutoScrollPosition.Y;

        // Intro on the left, the clock on the right; stacked when both do not fit side by side.
        int introWidth = new[] { Measure(_eyebrow), Measure(_title), Measure(_subtitle) }.Max() + Px(8);
        int clockWidth = _clock.ContentWidth + Px(4), clockHeight = _clock.ContentHeight;
        int eyebrow = _eyebrow.Font.Height, title = _title.Font.Height, subtitle = _subtitle.Font.Height;
        int introHeight = eyebrow + Px(8) + title + Px(4) + subtitle;
        ClockStacked = introWidth + Px(ClockGap) + clockWidth > width;
        int bandHeight = ClockStacked ? introHeight + Px(20) + clockHeight : Math.Max(introHeight, clockHeight);
        int introTop = top + (ClockStacked ? 0 : (bandHeight - introHeight) / 2);
        int introSpace = ClockStacked ? width : width - clockWidth - Px(ClockGap);
        _eyebrow.SetBounds(x, introTop, introSpace, eyebrow);
        _title.SetBounds(x - Px(2), introTop + eyebrow + Px(8), introSpace + Px(2), title);
        _subtitle.SetBounds(x, introTop + eyebrow + Px(8) + title + Px(4), introSpace, subtitle);
        _clock.Alignment = ClockStacked ? StringAlignment.Near : StringAlignment.Far;
        if (ClockStacked) _clock.SetBounds(x, top + introHeight + Px(20), Math.Min(width, clockWidth), clockHeight);
        else _clock.SetBounds(x + width - clockWidth, top + (bandHeight - clockHeight) / 2, clockWidth, clockHeight);

        int y = top + bandHeight + Px(24);
        _divider.SetBounds(x, y, width, Math.Max(1, Px(1)));
        y += Px(22);
        _section.SetBounds(x, y, width, _section.Font.Height + Px(4));
        y += _section.Height + Px(10);

        int columns = Math.Clamp((width + gap) / (Px(MinCard) + gap), 1, MaxColumns);
        Columns = columns;
        int cardWidth = (width - (columns - 1) * gap) / columns;
        y = Grid(_cards, card => card.HeightForWidth(cardWidth), x, y, columns, cardWidth, gap);
        if (_planned.Count > 0)
        {
            // Same columns as the module cards, in their own section below them.
            y += Px(18);
            _plannedSection.SetBounds(x, y, width, _plannedSection.Font.Height + Px(4));
            y += _plannedSection.Height + Px(10);
            y = Grid(_planned, card => card.HeightForWidth(cardWidth), x, y, columns, cardWidth, gap);
        }
        AutoScrollMinSize = new(0, y - AutoScrollPosition.Y + Px(8));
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
        // Only replace owned fonts when DPI actually changes, not on every layout.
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
