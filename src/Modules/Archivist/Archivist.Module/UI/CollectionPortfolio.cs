using RadimHub.Archivist;
using RadimHub.Controls;

namespace RadimHub.Modules.Archivist.UI;

/// <summary>A focusable cover button for each collection. Thumbnails stay owned by the shared manager.</summary>
internal sealed class CollectionPortfolio : FlowLayoutPanel
{
    private readonly Action<CollectionInfo> _open;
    private readonly Action<CollectionInfo, Control> _menu;
    private readonly Func<CollectionInfo, (Bitmap? Image, string State)> _cover;
    private readonly Font _heading = new("Segoe UI", 13, FontStyle.Bold);
    private DialogTheme _theme = new(true);
    private readonly Label _empty = new() { AutoSize = true, Text = "Žádné kolekce k zobrazení.", Margin = new(16) };

    public CollectionPortfolio(Action<CollectionInfo> open, Action<CollectionInfo, Control> menu,
        Func<CollectionInfo, (Bitmap?, string)> cover)
    {
        Name = "CollectionPortfolio";
        (_open, _menu, _cover) = (open, menu, cover);
        Dock = DockStyle.Fill;
        AutoScroll = true;
        Padding = new(7);
        Controls.Add(_empty);
        SizeChanged += (_, _) => ResizeCards();
    }

    private int Px(int n) => LogicalToDeviceUnits(n);
    private void ResizeCards()
    {
        SuspendLayout();
        int width = Math.Max(1, Width - SystemInformation.VerticalScrollBarWidth - Padding.Horizontal);
        int columns = Math.Max(1, width / Px(420));
        foreach (var card in Controls.OfType<Button>()) card.Size = new(Math.Max(1, width / columns - card.Margin.Horizontal), Px(320));
        ResumeLayout();
    }

    internal void Fill(ManagerRow[] rows)
    {
        var offset = -AutoScrollPosition.Y;
        SuspendLayout();
        foreach (var card in Controls.OfType<Button>().ToArray()) card.Dispose();
        _empty.Visible = rows.Length == 0;
        foreach (var row in rows)
        {
            var c = (CollectionInfo)row.Item;
            var button = new Button
            {
                Name = "Cover." + c.Code, Tag = c.Id, Margin = new(Px(5)), FlatStyle = FlatStyle.Flat,
                AccessibleName = $"{row.First}, {row.Second}", AccessibleDescription = "Enter otevře kolekci, Shift+F10 nabídne akce."
            };
            button.FlatAppearance.BorderSize = 0;
            button.Paint += (_, e) => Draw(button, c, e.Graphics);
            button.MouseUp += (_, e) =>
            {
                if (e.Button == MouseButtons.Right) _menu(c, button);
            };
            button.Click += (_, e) =>
            {
                if (e is MouseEventArgs mouse && MenuArea(button).Contains(mouse.Location)) _menu(c, button);
                else _open(c);
            };
            button.KeyDown += (_, e) =>
            {
                if (e.KeyData != (Keys.Shift | Keys.F10) && e.KeyData != Keys.Apps) return;
                _menu(c, button);
                e.Handled = true;
            };
            Controls.Add(button);
        }
        ResizeCards();
        ResumeLayout(true);
        AutoScrollPosition = new(0, offset);
    }

    private Rectangle MenuArea(Button b) => new(b.Width - Px(68), b.Height - Px(60), Px(52), Px(36));

    private void Draw(Button button, CollectionInfo c, Graphics g)
    {
        var t = _theme.Tokens;
        int w = button.Width, h = button.Height;
        if (w < Px(100) || h < Px(100)) return;
        g.Clear(t.Panel);
        using var edge = new Pen(button.Focused ? _theme.Accent : t.Border, button.Focused ? Px(2) : 1);
        using var frame = GalleryView.Round(new(1, 1, w - 3, h - 3), Px(6));
        g.DrawPath(edge, frame);
        var box = new Rectangle(Px(12), Px(12), w - Px(24), h - Px(92));
        using var fill = new SolidBrush(t.Raised);
        g.FillRectangle(fill, box);
        var (image, state) = _cover(c);
        const TextFormatFlags flags = TextFormatFlags.NoPrefix | TextFormatFlags.EndEllipsis | TextFormatFlags.SingleLine | TextFormatFlags.VerticalCenter;
        if (image != null) RecordImageStrip.DrawAspectFit(g, image, box);
        else TextRenderer.DrawText(g, state, Font, box, t.Muted, flags | TextFormatFlags.HorizontalCenter);
        TextRenderer.DrawText(g, CatalogText.CollectionTitle(c), _heading, new Rectangle(Px(12), h-Px(72), w-Px(90), Px(32)), t.Text, flags);
        TextRenderer.DrawText(g, $"{c.Code}    ·    {CatalogText.Records(c.Members.Count)}", Font, new Rectangle(Px(12), h-Px(40), w-Px(90), Px(28)), t.Muted, flags);
        g.DrawRectangle(edge, MenuArea(button));
        TextRenderer.DrawText(g, "•••", Font, MenuArea(button), t.Text, flags | TextFormatFlags.HorizontalCenter);
    }

    internal void Apply(DialogTheme theme)
    {
        _theme = theme;
        BackColor = theme.Tokens.Canvas;
        ForeColor = theme.Tokens.Text;
        PanelScroll.ApplyTheme(this, theme.Dark);
        Invalidate(true);
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing) _heading.Dispose();
        base.Dispose(disposing);
    }
}
