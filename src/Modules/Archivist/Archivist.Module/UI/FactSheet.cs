using System.Drawing.Drawing2D;
using RadimHub.Controls;

namespace RadimHub.Modules.Archivist.UI;

/// <summary>
/// HER-12-REVIEW-FIX (FIX-03): the data of one record as cards of sections, label and value side by side. It is painted from
/// the same <see cref="ReportText"/> as before, so nothing is lost, and it is exactly as high as its content: the profile
/// around it has the only vertical scroll bar. Ctrl+C copies everything, the screen reader gets the whole text.
/// </summary>
internal sealed class FactSheet : Control
{
    internal readonly record struct Row(ReportText.Kind Kind, string Label, string Value);
    internal sealed record Card(string Heading, IReadOnlyList<Row> Rows)
    {
        public Rectangle Bounds { get; set; }
        public List<(Rectangle Label, Rectangle Value)> Places { get; } = [];
    }

    private const int Columns2 = 720, Columns3 = 1500, CardPad = 16, CardGap = 12, RowGap = 6;
    private readonly List<Card> _cards = [];
    private ReportText _report = new();
    private DialogTheme _theme = new(true);
    private Font? _heading;
    private int _laidWidth = -1, _height;

    public FactSheet()
    {
        Name = "ProfileFacts";
        AccessibleName = "Detail záznamu";
        AccessibleRole = AccessibleRole.Document;
        TabStop = true;
        SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw | ControlStyles.Selectable, true);
        var menu = new ContextMenuStrip();
        menu.Items.Add("Kopírovat údaje", null, (_, _) => Copy());
        ContextMenuStrip = menu;
    }

    internal IReadOnlyList<Card> Cards => _cards;
    internal ReportText Report => _report;
    private int Px(int n) => LogicalToDeviceUnits(n);
    private Font HeadingFont => _heading ??= new Font(Font.FontFamily, Font.SizeInPoints * 1.08f, FontStyle.Bold);
    private const TextFormatFlags Wrap = TextFormatFlags.WordBreak | TextFormatFlags.NoPrefix | TextFormatFlags.TextBoxControl | TextFormatFlags.NoPadding;

    /// <summary>The sections without what the header above already shows: the title, the type, the ID and the tags.</summary>
    internal void Show(ReportText report, IReadOnlyCollection<string> shownAbove) => Show(report, (_, key) => shownAbove.Contains(key));

    /// <summary>
    /// The sections without what is already shown elsewhere (HER-DETAIL): <paramref name="shown"/> gets the section ("" before
    /// the first one) and the label of a pair, or „!“ and the text of any other line.
    /// </summary>
    internal void Show(ReportText report, Func<string, string, bool> shown)
    {
        _report = report;
        _cards.Clear();
        string heading = "Identifikace", section = "";
        var rows = new List<Row>();
        void Close() { if (rows.Count > 0) _cards.Add(new(heading, rows)); rows = []; }
        foreach (var line in report.Lines)
        {
            if (line.Kind == ReportText.Kind.Title) continue;
            if (line.Kind == ReportText.Kind.Section) { Close(); heading = section = line.Text; continue; }
            if (shown(section, line.Kind == ReportText.Kind.Pair ? line.Text : "!" + line.Text)) continue;
            rows.Add(new(line.Kind, line.Text, line.Value));
        }
        Close();
        Text = report.ToString();
        _laidWidth = -1;
        Invalidate();
    }

    internal void Apply(DialogTheme theme) { _theme = theme; BackColor = theme.Tokens.Canvas; Invalidate(); }

    /// <summary>Arranges the cards for the width and returns the height they need.</summary>
    internal int Arrange(int width)
    {
        if (width == _laidWidth) return _height;
        _laidWidth = width;
        int gap = Px(CardGap), pad = Px(CardPad), columns = Math.Min(Math.Max(1, _cards.Count), width >= Px(Columns3) ? 3 : width >= Px(Columns2) ? 2 : 1);
        int cardWidth = (width - (columns - 1) * gap) / columns;
        int inner = Math.Max(Px(80), cardWidth - 2 * pad), labelWidth = Math.Min(Px(180), inner * 2 / 5);
        int headingHeight = TextRenderer.MeasureText("Ágj", HeadingFont).Height;
        var bottoms = new int[columns];
        foreach (var card in _cards)
        {
            card.Places.Clear();
            int column = Array.IndexOf(bottoms, bottoms.Min());
            int x = column * (cardWidth + gap), top = bottoms[column], y = top + pad + headingHeight + Px(8);
            foreach (var row in card.Rows)
            {
                if (row.Kind == ReportText.Kind.Pair)
                {
                    int valueWidth = Math.Max(Px(40), inner - labelWidth - Px(12));
                    int lh = Measure(row.Label, labelWidth), vh = Measure(row.Value, valueWidth), line = Measure("Ágj", inner);
                    if (vh > 3 * line)
                    {
                        // A long value (a note, a text) gets the whole width of the card below its label.
                        lh = Measure(row.Label, inner);
                        vh = Measure(row.Value, inner);
                        card.Places.Add((new(x + pad, y, inner, lh), new(x + pad, y + lh + Px(2), inner, vh)));
                        y += lh + Px(2) + vh + Px(RowGap);
                        continue;
                    }
                    card.Places.Add((new(x + pad, y, labelWidth, lh), new(x + pad + labelWidth + Px(12), y, valueWidth, vh)));
                    y += Math.Max(lh, vh) + Px(RowGap);
                }
                else
                {
                    int h = Measure(row.Label, inner);
                    card.Places.Add((Rectangle.Empty, new(x + pad, y, inner, h)));
                    y += h + Px(RowGap);
                }
            }
            card.Bounds = new(x, top, cardWidth, y - Px(RowGap) + pad - top);
            bottoms[column] = card.Bounds.Bottom + gap;
        }
        _height = Math.Max(1, bottoms.Max() - (_cards.Count > 0 ? gap : 0));
        return _height;
    }

    private int Measure(string text, int width) => Math.Max(TextRenderer.MeasureText("Ágj", Font).Height,
        TextRenderer.MeasureText(text.Length == 0 ? " " : text, Font, new(Math.Max(1, width), int.MaxValue), Wrap).Height);

    protected override void OnPaint(PaintEventArgs e)
    {
        var g = e.Graphics;
        var tokens = _theme.Tokens;
        bool contrast = SystemInformation.HighContrast;
        Arrange(Width);
        int pad = Px(CardPad);
        foreach (var card in _cards)
        {
            if (!e.ClipRectangle.IntersectsWith(card.Bounds)) continue;
            g.SmoothingMode = SmoothingMode.AntiAlias;
            using (var shape = GalleryView.Round(new(card.Bounds.X, card.Bounds.Y, card.Bounds.Width - 1, card.Bounds.Height - 1), Px(8)))
            {
                using (var fill = new SolidBrush(contrast ? SystemColors.Window : tokens.Panel)) g.FillPath(fill, shape);
                using var edge = new Pen(contrast ? SystemColors.WindowText : tokens.Border);
                g.DrawPath(edge, shape);
            }
            g.SmoothingMode = SmoothingMode.Default;
            Color ink = contrast ? SystemColors.WindowText : _theme.Ink, text = contrast ? SystemColors.WindowText : tokens.Text, muted = contrast ? text : tokens.Muted;
            TextRenderer.DrawText(g, card.Heading, HeadingFont, new Rectangle(card.Bounds.X + pad, card.Bounds.Y + pad, card.Bounds.Width - 2 * pad, HeadingFont.Height + Px(4)), ink, TextFormatFlags.NoPrefix | TextFormatFlags.EndEllipsis | TextFormatFlags.NoPadding);
            for (int i = 0; i < card.Rows.Count; i++)
            {
                var row = card.Rows[i];
                var (label, value) = card.Places[i];
                if (row.Kind == ReportText.Kind.Pair)
                {
                    TextRenderer.DrawText(g, row.Label, Font, label, muted, Wrap);
                    TextRenderer.DrawText(g, row.Value, Font, value, text, Wrap);
                }
                else TextRenderer.DrawText(g, row.Label, Font, value, row.Kind switch
                {
                    ReportText.Kind.Muted => muted,
                    ReportText.Kind.Warning => contrast ? text : tokens.Error,
                    _ => text
                }, Wrap);
            }
        }
        if (Focused && ShowFocusCues) ControlPaint.DrawFocusRectangle(g, ClientRectangle);
    }

    private void Copy()
    {
        try { Clipboard.SetText(_report.ToString()); } catch (System.Runtime.InteropServices.ExternalException) { }
    }

    protected override bool IsInputKey(Keys keyData) => (keyData & Keys.KeyCode) is Keys.Up or Keys.Down or Keys.PageUp or Keys.PageDown or Keys.Home or Keys.End || base.IsInputKey(keyData);

    protected override void OnKeyDown(KeyEventArgs e)
    {
        base.OnKeyDown(e);
        if (e.KeyData == (Keys.Control | Keys.C)) { Copy(); e.Handled = true; return; }
        if (Parent?.Parent is not ScrollableControl scroller) return;
        int top = -scroller.AutoScrollPosition.Y, page = Math.Max(Px(40), scroller.ClientSize.Height - Px(40));
        int? to = e.KeyCode switch
        {
            Keys.Up => top - Px(40), Keys.Down => top + Px(40), Keys.PageUp => top - page, Keys.PageDown => top + page,
            Keys.Home => 0, Keys.End => int.MaxValue / 2, _ => null
        };
        if (to is not { } next) return;
        scroller.AutoScrollPosition = new(0, Math.Max(0, next));
        e.Handled = true;
    }

    protected override void OnGotFocus(EventArgs e) { base.OnGotFocus(e); Invalidate(); }
    protected override void OnLostFocus(EventArgs e) { base.OnLostFocus(e); Invalidate(); }
    protected override void OnFontChanged(EventArgs e) { _heading?.Dispose(); _heading = null; _laidWidth = -1; base.OnFontChanged(e); }
    protected override void OnDpiChangedAfterParent(EventArgs e) { _heading?.Dispose(); _heading = null; _laidWidth = -1; base.OnDpiChangedAfterParent(e); }

    protected override void Dispose(bool disposing)
    {
        if (disposing) { _heading?.Dispose(); ContextMenuStrip?.Dispose(); }
        base.Dispose(disposing);
    }
}
