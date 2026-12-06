using RadimHub.Contracts;

namespace RadimHub.Shell.UI;

public sealed class HubHome : Panel
{
    private readonly Label _eyebrow = new() { Text = "NÁSTROJE PRO KAŽDÝ DEN", AutoSize = false };
    private readonly Label _title = new() { Text = "Váš pracovní prostor", AutoSize = false };
    private readonly Label _subtitle = new() { Text = "Všechny vaše nástroje na jednom místě.", AutoSize = false };
    private readonly Label _section = new() { Text = "Vaše aplikace", AutoSize = false };
    private readonly Label _plannedSection = new() { Name = "PlannedSection", Text = "Připravujeme", AutoSize = false };
    private readonly List<ModuleCard> _cards = [];
    private readonly List<PlannedModuleCard> _planned = [];
    private bool _arranging;
    public IReadOnlyList<ModuleCard> Cards => _cards;
    /// <summary>Inactive placeholders of approved future modules; never part of navigation or the Tab order.</summary>
    public IReadOnlyList<PlannedModuleCard> PlannedCards => _planned;
    public HubHome(IEnumerable<ModuleInfo> modules, Action<string> open) : this(modules, open, []) { }
    internal HubHome(IEnumerable<ModuleInfo> modules, Action<string> open, IEnumerable<PlannedModule> planned)
    {
        AutoScroll = true; Dock = DockStyle.Fill; DoubleBuffered = true; TabStop = false;
        Controls.AddRange([_eyebrow, _title, _subtitle, _section]);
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
        BackColor = palette.Canvas;
        _eyebrow.ForeColor = palette.AccentLight; _title.ForeColor = palette.Text;
        _subtitle.ForeColor = palette.Muted; _section.ForeColor = _plannedSection.ForeColor = palette.Text;
        foreach (Label label in Controls.OfType<Label>()) label.BackColor = BackColor;
        foreach (ModuleCard card in _cards) { card.BackColor = BackColor; card.Palette = palette; }
        foreach (PlannedModuleCard card in _planned) { card.BackColor = BackColor; card.Palette = palette; }
    }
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
                ArrangeCards();
                base.OnLayout(levent);
                if (ClientSize == previous) break;
            }
        }
        finally { _arranging = false; }
    }
    private void ArrangeCards()
    {
        float scale = DeviceDpi / 96f;
        int Px(int value) => (int)Math.Round(value * scale);
        int padding = Px(ClientSize.Width < Px(680) ? 24 : 48), gap = Px(20);
        int available = Math.Max(1, ClientSize.Width - padding * 2 - SystemInformation.VerticalScrollBarWidth);
        int width = Math.Min(Px(1160), available);
        int x = Math.Max(padding, (ClientSize.Width - width) / 2) + AutoScrollPosition.X;
        int y = Px(36) + AutoScrollPosition.Y;
        _eyebrow.SetBounds(x, y, width, Px(20));
        _title.SetBounds(x - Px(2), y + Px(34), width, Px(54));
        _subtitle.SetBounds(x, y + Px(100), width, Px(30));
        _section.SetBounds(x, y + Px(156), width, Px(28));
        SetFont(_eyebrow, 9, FontStyle.Bold); SetFont(_title, 28, FontStyle.Bold);
        SetFont(_subtitle, 11, FontStyle.Regular); SetFont(_section, 11, FontStyle.Bold); SetFont(_plannedSection, 11, FontStyle.Bold);
        int columns = Math.Min(Math.Max(1, _cards.Count), Math.Clamp((width + gap) / (Px(320) + gap), 1, 3));
        int cardWidth = (width - (columns - 1) * gap) / columns;
        int cardY = y + Px(198);
        for (int start = 0; start < _cards.Count; start += columns)
        {
            int height = _cards.Skip(start).Take(columns).Max(card => card.HeightForWidth(cardWidth));
            for (int column = 0; column < columns && start + column < _cards.Count; column++)
                _cards[start + column].SetBounds(x + column * (cardWidth + gap), cardY, cardWidth, height);
            cardY += height + gap;
        }
        if (_planned.Count > 0)
        {
            // Same grid metrics as the functional cards, below their own section heading.
            cardY += Px(16);
            _plannedSection.SetBounds(x, cardY, width, Px(28));
            cardY += Px(42);
            for (int start = 0; start < _planned.Count; start += columns)
            {
                int height = _planned.Skip(start).Take(columns).Max(card => card.HeightForWidth(cardWidth));
                for (int column = 0; column < columns && start + column < _planned.Count; column++)
                    _planned[start + column].SetBounds(x + column * (cardWidth + gap), cardY, cardWidth, height);
                cardY += height + gap;
            }
        }
        AutoScrollMinSize = new(0, cardY - AutoScrollPosition.Y + Px(24));
    }
    private void SetFont(Control control, float points, FontStyle style)
    {
        // Only replace owned fonts when DPI actually changes, not on every layout.
        float size = points * 96f / 72 * DeviceDpi / 96f;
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
