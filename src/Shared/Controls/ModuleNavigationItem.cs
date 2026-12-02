using System.ComponentModel;
using RadimHub.VisualIdentity;

namespace RadimHub.Controls;

public sealed class ModuleNavigationItem : FluentButton
{
    private readonly Action<Graphics, Rectangle, Color>? _paintIcon;
    private readonly string? _glyph;
    private readonly Font _textFont = new("Segoe UI", 10);
    private ControlTokens _tokens = ControlTokens.Dark;
    private Color _ink;
    private bool _selected;

    public ModuleNavigationItem(string text, Action<Graphics, Rectangle, Color>? paintIcon = null)
    {
        _paintIcon = paintIcon;
        Text = AccessibleName = text;
        Font = _textFont;
        Height = ModuleLayoutTokens.NavigationHeight;
        Margin = new(0, 0, 0, ModuleLayoutTokens.NavigationGap);
        UseMnemonic = false;
        TextAlign = ContentAlignment.MiddleLeft;
        Cursor = Cursors.Hand;
    }

    public ModuleNavigationItem(string text, string glyph) : this(text) => _glyph = glyph;

    [DefaultValue(false)]
    public bool IsSelected
    {
        get => _selected;
        set
        {
            if (_selected == value) return;
            _selected = value;
            AccessibleDescription = value ? "Aktivní sekce" : null;
            AccessibilityNotifyClients(AccessibleEvents.StateChange, -1);
            Invalidate();
        }
    }

    public void ApplyTheme(string moduleId, bool dark)
    {
        ModuleIdentity identity = ModuleIdentity.For(moduleId);
        _tokens = ControlTokens.For(dark);
        BackColor = _tokens.Panel;
        ForeColor = _tokens.Text;
        Accent = identity.AccentFor(dark);
        _ink = identity.Ink(dark);
        Invalidate();
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        bool highContrast = SystemInformation.HighContrast;
        Color panel = highContrast ? SystemColors.Window : _tokens.Panel;
        Color text = highContrast ? SystemColors.WindowText : _tokens.Text;
        Color ink = highContrast ? SystemColors.Highlight : _ink;
        Color muted = highContrast ? SystemColors.GrayText : _tokens.Muted;
        bool focused = Enabled && Focused && ShowFocusCues;
        bool highlighted = Enabled && (Hovered || Pressed);
        var graphics = e.Graphics;
        graphics.Clear(panel);
        if (IsSelected || highlighted || focused)
        {
            Color surface = highlighted || IsSelected
                ? highContrast ? SystemColors.Control : _tokens.Raised
                : panel;
            FluentPaint.Frame(this, graphics, focused || highlighted ? ink : _tokens.Border, surface, flatFill: true);
        }

        int inset = LogicalToDeviceUnits(ModuleLayoutTokens.NavigationPadding);
        int iconSize = LogicalToDeviceUnits(ModuleLayoutTokens.NavigationIcon);
        var icon = new Rectangle(inset, (Height - iconSize) / 2, iconSize, iconSize);
        Color iconInk = Enabled ? IsSelected ? ink : text : muted;
        if (IsSelected)
        {
            using var marker = new SolidBrush(Enabled ? ink : muted);
            graphics.FillRectangle(marker, LogicalToDeviceUnits(4), LogicalToDeviceUnits(8),
                LogicalToDeviceUnits(3), Math.Max(0, Height - LogicalToDeviceUnits(16)));
        }
        _paintIcon?.Invoke(graphics, icon, iconInk);
        if (_glyph is not null)
        {
            using var font = new Font("Segoe MDL2 Assets", iconSize, GraphicsUnit.Pixel);
            TextRenderer.DrawText(graphics, _glyph, font, icon, iconInk,
                TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPadding);
        }

        int left = _paintIcon is null && _glyph is null ? inset : icon.Right + LogicalToDeviceUnits(ModuleLayoutTokens.NavigationIconGap);
        var label = new Rectangle(left, LogicalToDeviceUnits(3), Math.Max(1, Width - left - inset),
            Math.Max(1, Height - LogicalToDeviceUnits(6)));
        const TextFormatFlags flags = TextFormatFlags.WordBreak | TextFormatFlags.EndEllipsis |
            TextFormatFlags.NoPrefix | TextFormatFlags.NoPadding | TextFormatFlags.TextBoxControl;
        int measured = TextRenderer.MeasureText(graphics, Text, Font, new Size(label.Width, int.MaxValue), flags).Height;
        int offset = Math.Max(0, (label.Height - measured) / 2);
        label.Y += offset;
        label.Height -= offset;
        TextRenderer.DrawText(graphics, Text, Font, label, Enabled ? text : muted, flags);
        if (highContrast && focused) ControlPaint.DrawFocusRectangle(graphics, Rectangle.Inflate(ClientRectangle, -2, -2), ink, panel);
    }

    protected override void Dispose(bool disposing)
    {
        base.Dispose(disposing);
        if (disposing) _textFont.Dispose();
    }
}
