using RadimHub.Controls;
using System.Drawing.Drawing2D;
using System.ComponentModel;

namespace RadimHub.Shell.UI;

// Button keeps native keyboard, mnemonic, UI Automation and default-action behavior.
public class HubButton : FluentButton
{
    private ShellPalette _palette = ShellPalette.For(Contracts.HubTheme.Dark);
    private bool _selected;
    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    public ShellPalette Palette { get => _palette; set { _palette = value; Invalidate(); } }
    [DefaultValue(null)]
    public HubIcon? Icon { get; set; }
    /// <summary>Flat chrome style of the header and status bar (RN-02): no frame at rest, a quiet fill on hover.</summary>
    [DefaultValue(false)]
    public bool Chrome { get; set; }
    /// <summary>Selected chrome item: raised fill and an indicator line in <see cref="Indicator"/>.</summary>
    [DefaultValue(false)]
    public bool Selected
    {
        get => _selected;
        set
        {
            if (_selected == value) return;
            _selected = value;
            AccessibilityNotifyClients(AccessibleEvents.StateChange, -1);
            Invalidate();
        }
    }
    /// <summary>Optional color of the selection indicator; the Shell accent when empty.</summary>
    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    public Color? Indicator { get; set; }
    /// <summary>Optional custom glyph painter (logical 24-unit box) used instead of <see cref="Icon"/>.</summary>
    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    public Action<Graphics, RectangleF, ShellPalette>? Glyph { get; set; }
    /// <summary>Optional small status dot in the top right corner of a chrome item.</summary>
    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    public Color? Badge { get; set; }
    /// <summary>Hides the text of a chrome item when the header lacks room; the name stays in the accessible name and tooltip.</summary>
    [DefaultValue(false)]
    public bool Compact { get; set { if (field == value) return; field = value; Invalidate(); } }
    protected float DpiScale => ScaleOverride ?? DeviceDpi / 96f;
    /// <summary>Test hook: paints as at the given scale instead of the monitor DPI (RN-03 home scale tests).</summary>
    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    internal float? ScaleOverride { get; set { field = value; Invalidate(); } }
    internal const int ChromeIcon = 18, ChromePadding = 10, ChromeGap = 8, ChromeText = 13;
    public HubButton()
    {
        SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer |
            ControlStyles.ResizeRedraw, true);
        FlatStyle = FlatStyle.Flat; FlatAppearance.BorderSize = 0; UseVisualStyleBackColor = false;
        Cursor = Cursors.Hand; TabStop = true; AccessibleRole = AccessibleRole.PushButton;
        Size = new(112, 36);
    }
    private bool HasGlyph => Glyph is not null || Icon is not null;
    /// <summary>Logical width reserved at the right edge of a chrome item, for example a close button.</summary>
    internal virtual float TrailingWidth => 0;
    /// <summary>Logical width with the text cut to a short, still readable start (RN-02.1 tab shrinking).</summary>
    internal float ChromeMinimumWidth(float text = 34) => ChromePadding * 2 + (HasGlyph ? ChromeIcon + ChromeGap : 0) + text + TrailingWidth;
    /// <summary>Logical width of a chrome item with or without its text.</summary>
    internal float ChromeWidth(bool compact)
    {
        if (compact || string.IsNullOrEmpty(Text)) return ChromePadding * 2 + ChromeIcon + TrailingWidth;
        // Measured in the selected (bold) weight, so selecting an item never shifts the navigation or cuts its name.
        using var font = HubDrawing.Font(ChromeText, FontStyle.Bold);
        float text = Measure.MeasureString(Text.Replace("&", ""), font).Width;
        return ChromePadding * 2 + (HasGlyph ? ChromeIcon + ChromeGap : 0) + text + TrailingWidth;
    }
    /// <summary>Paints the trailing area (logical units); nothing by default.</summary>
    protected virtual void PaintTrailing(Graphics g, RectangleF area, Color ink, Color back) { }
    private static readonly Graphics Measure = Graphics.FromImage(new Bitmap(1, 1));
    protected override void OnPaint(PaintEventArgs e)
    {
        if (Chrome) { PaintChrome(e.Graphics); return; }
        Graphics g = e.Graphics;
        Accent = Palette.Accent;
        PaintSurface(g, Primary ? Palette.Accent : BackColor, Primary ? Palette.PrimaryText : Palette.Text);
        g.ScaleTransform(DpiScale, DpiScale);
        float w = Width / DpiScale, h = Height / DpiScale;
        Color text = Enabled ? Primary ? Palette.PrimaryText : Palette.Text : Palette.Muted;
        if (Icon is HubIcon icon) HubDrawing.Icon(g, icon, new(string.IsNullOrEmpty(Text) ? (w - 20) / 2 : 12, (h - 20) / 2, 20, 20), text);
        using var font = HubDrawing.Font(13, FontStyle.Bold);
        if (!string.IsNullOrEmpty(Text)) HubDrawing.Text(g, Text.Replace("&", ""), font, text,
            new(Icon is null ? 10 : 40, 0, w - (Icon is null ? 20 : 48), h), alignment: Icon is null ? StringAlignment.Center : StringAlignment.Near);
        if (Focused && ShowFocusCues)
        {
            using var pen = new Pen(Palette.AccentLight, 1.5f);
            using var focus = HubDrawing.Rounded(new(3, 3, w - 6, h - 6), 6); g.DrawPath(pen, focus);
        }
    }
    private void PaintChrome(Graphics g)
    {
        bool contrast = SystemInformation.HighContrast;
        Color back = contrast ? SystemColors.Control : BackColor;
        Color strong = contrast ? SystemColors.ControlText : Palette.Text;
        Color accent = contrast ? SystemColors.Highlight : Indicator ?? Palette.AccentLight;
        g.Clear(back);
        g.SmoothingMode = SmoothingMode.AntiAlias;
        g.ScaleTransform(DpiScale, DpiScale);
        float w = Width / DpiScale, h = Height / DpiScale;
        bool active = Enabled && (Hovered || Pressed);
        int fill = Pressed && Enabled ? 16 : Selected ? 11 : active ? 7 : 0;
        if (fill > 0 && !contrast)
        {
            using var brush = new SolidBrush(Blend(back, strong, fill));
            using var path = HubDrawing.Rounded(new(0.5f, 0.5f, w - 1, h - 1), 6);
            g.FillPath(brush, path);
        }
        Color ink = !Enabled ? Blend(back, Palette.Muted, 55) : Selected || active ? strong : Blend(Palette.Muted, strong, 35);
        if (contrast && !Enabled) ink = SystemColors.GrayText;
        bool text = !Compact && !string.IsNullOrEmpty(Text);
        float trailing = TrailingWidth;
        float x = text || trailing > 0 ? ChromePadding : (w - ChromeIcon) / 2;
        if (HasGlyph)
        {
            var box = new RectangleF(x, (h - ChromeIcon) / 2, ChromeIcon, ChromeIcon);
            if (Glyph is not null && Enabled && !contrast) Glyph(g, box, Palette);
            else if (Icon is HubIcon icon) HubDrawing.Icon(g, icon, box, ink, 1.6f);
            else if (Glyph is not null) using (var dot = new SolidBrush(ink)) g.FillEllipse(dot, box.X + 5, box.Y + 5, 8, 8);
            x += ChromeIcon + ChromeGap;
        }
        if (text)
        {
            using var font = HubDrawing.Font(ChromeText, Selected ? FontStyle.Bold : FontStyle.Regular);
            HubDrawing.Text(g, Text.Replace("&", ""), font, ink, new(x - 1, 0, w - x - ChromePadding - trailing + 3, h));
        }
        if (trailing > 0) PaintTrailing(g, new(w - trailing - ChromePadding / 2f, 0, trailing, h), ink, back);
        if (Badge is Color badge && Enabled)
        {
            using var ring = new SolidBrush(back); using var dot = new SolidBrush(contrast ? SystemColors.Highlight : badge);
            g.FillEllipse(ring, w - 13, 4, 9, 9); g.FillEllipse(dot, w - 11.5f, 5.5f, 6, 6);
        }
        if (Selected)
        {
            using var line = new Pen(accent, 2.5f) { StartCap = LineCap.Round, EndCap = LineCap.Round };
            float inset = Math.Min(10, w / 4);
            g.DrawLine(line, inset, h - 2, w - inset, h - 2);
        }
        if (Focused && ShowFocusCues)
        {
            using var pen = new Pen(contrast ? SystemColors.Highlight : Palette.AccentLight, 1.5f);
            using var focus = HubDrawing.Rounded(new(1.5f, 1.5f, w - 3, h - 3), 5); g.DrawPath(pen, focus);
        }
    }
    private static Color Blend(Color a, Color b, int percent) => Color.FromArgb(
        (a.R * (100 - percent) + b.R * percent) / 100,
        (a.G * (100 - percent) + b.G * percent) / 100,
        (a.B * (100 - percent) + b.B * percent) / 100);
}

public sealed class HubIconButton : HubButton
{
    public HubIconButton(HubIcon icon, string accessibleName)
    { Icon = icon; AccessibleName = accessibleName; AccessibleDescription = accessibleName; Size = new(36, 36); }
}
