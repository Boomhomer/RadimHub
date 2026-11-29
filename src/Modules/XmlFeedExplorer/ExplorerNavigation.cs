using RadimHub.Controls;
using RadimHub.VisualIdentity;

namespace RadimHub.Modules.XmlFeedExplorer;

internal sealed class ExplorerNavigationButton : FluentButton
{
    private readonly Font _iconFont = new("Segoe MDL2 Assets", 12);
    private readonly string _icon;
    private Color _selectedSurface;
    private Color _ink;
    private bool _selected;

    public ExplorerNavigationButton(string text, string icon)
    {
        Text = AccessibleName = text;
        _icon = icon;
        Dock = DockStyle.Fill;
        Margin = new(0, 0, 0, 2);
        TextAlign = ContentAlignment.MiddleLeft;
    }

    public void SelectSection(bool selected)
    {
        _selected = selected;
        AccessibleDescription = selected ? "Aktivní sekce" : null;
        Invalidate();
    }

    public void ApplyTheme(ControlTokens colors, Color accent, Color ink)
    {
        BackColor = colors.Panel;
        ForeColor = colors.Text;
        _selectedSurface = colors.Raised;
        Accent = accent;
        _ink = ink;
        Invalidate();
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        if (SystemInformation.HighContrast)
        {
            base.OnPaint(e);
            if (_selected)
            {
                using var marker = new SolidBrush(SystemColors.Highlight);
                e.Graphics.FillRectangle(marker, 2, 4, LogicalToDeviceUnits(3), Math.Max(0, Height - 8));
            }
            return;
        }
        var graphics = e.Graphics;
        var state = graphics.Save();
        if (_selected || Hovered || Focused)
            PaintSurface(graphics, _selected ? _selectedSurface : BackColor, ForeColor);
        else graphics.Clear(BackColor);
        Color ink = _selected ? _ink : ForeColor;
        int iconLeft = LogicalToDeviceUnits(12), textLeft = LogicalToDeviceUnits(39);
        if (_selected)
        {
            using var marker = new SolidBrush(Accent);
            graphics.FillRectangle(marker, LogicalToDeviceUnits(4), LogicalToDeviceUnits(9),
                LogicalToDeviceUnits(3), Math.Max(0, Height - LogicalToDeviceUnits(18)));
        }
        const TextFormatFlags flags = TextFormatFlags.NoPrefix | TextFormatFlags.VerticalCenter | TextFormatFlags.SingleLine;
        TextRenderer.DrawText(graphics, _icon, _iconFont, new Rectangle(iconLeft, 0, textLeft - iconLeft, Height),
            ink, flags | TextFormatFlags.HorizontalCenter);
        TextRenderer.DrawText(graphics, Text, Font, new Rectangle(textLeft, 0, Math.Max(0, Width - textLeft - 8), Height),
            ForeColor, flags | TextFormatFlags.EndEllipsis);
        graphics.Restore(state);
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing) _iconFont.Dispose();
        base.Dispose(disposing);
    }
}

internal sealed class ExplorerBrand : Panel
{
    private readonly ModuleIdentity _identity = ModuleIdentity.For(XmlFeedExplorerModule.Id);
    private bool _dark;

    public ExplorerBrand()
    {
        AccessibleName = "Značka XML Feed Explorer";
        AccessibleRole = AccessibleRole.Graphic;
        TabStop = false;
        DoubleBuffered = true;
        Dock = DockStyle.Fill;
        Margin = Padding.Empty;
    }

    public void ApplyTheme(ControlTokens colors, bool dark)
    {
        _dark = dark;
        BackColor = colors.Panel;
        ForeColor = colors.Text;
        Invalidate();
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        base.OnPaint(e);
        Color ink = _identity.Ink(_dark), accent = _identity.AccentFor(_dark);
        var background = new RectangleF(Width - LogicalToDeviceUnits(82), Height - LogicalToDeviceUnits(42),
            LogicalToDeviceUnits(82), LogicalToDeviceUnits(52));
        ModuleArtworkDrawing.Draw(e.Graphics, background, _identity.Motif, ink, accent, ArtworkMode.Background);
        int mark = LogicalToDeviceUnits(36);
        ModuleArtworkDrawing.DrawCompact(e.Graphics, new(LogicalToDeviceUnits(2), (Height - mark) / 2, mark, mark),
            _identity.Motif, ink, accent);
        int textLeft = LogicalToDeviceUnits(44);
        TextRenderer.DrawText(e.Graphics, "XML Feed\nExplorer", Font, new Rectangle(textLeft, 0, Math.Max(0, Width - textLeft), Height),
            ForeColor, TextFormatFlags.VerticalCenter | TextFormatFlags.NoPrefix);
    }
}
