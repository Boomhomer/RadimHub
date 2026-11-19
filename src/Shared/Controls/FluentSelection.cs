using System.ComponentModel;
using System.Drawing.Drawing2D;
namespace RadimHub.Controls;

internal static class SelectionGlyph
{
    internal static void Paint(ButtonBase control, Graphics g, Color accent, CheckState state, bool radio, bool focus)
    {
        g.Clear(control.BackColor);
        g.SmoothingMode = SmoothingMode.AntiAlias;
        int size = control.LogicalToDeviceUnits(19), gap = control.LogicalToDeviceUnits(9);
        var glyph = new Rectangle(control.LogicalToDeviceUnits(4), (control.Height - size) / 2, size, size);
        bool selected = state != CheckState.Unchecked;
        Color fill = !control.Enabled ? FluentPaint.Blend(control.BackColor, control.ForeColor, 25) :
            selected ? accent : control.BackColor;
        using var brush = new LinearGradientBrush(glyph, FluentPaint.Blend(fill, Color.White, selected ? 23 : 8),
            FluentPaint.Blend(fill, Color.Black, 8), 90f);
        using var edge = new Pen(FluentPaint.Edge(control, accent), control.LogicalToDeviceUnits(1));
        var radius = new Size(control.LogicalToDeviceUnits(5), control.LogicalToDeviceUnits(5));
        if (radio) { g.FillEllipse(brush, glyph); g.DrawEllipse(edge, glyph); }
        else { g.FillRoundedRectangle(brush, glyph, radius); g.DrawRoundedRectangle(edge, glyph, radius); }
        if (selected)
        {
            Color mark = fill.GetBrightness() > .55f ? Color.Black : Color.White;
            using var pen = new Pen(mark, control.LogicalToDeviceUnits(2));
            int x = glyph.Left, y = glyph.Top;
            if (radio)
            {
                using var dot = new SolidBrush(mark);
                g.FillEllipse(dot, Rectangle.Inflate(glyph, -size / 3, -size / 3));
            }
            else if (state == CheckState.Indeterminate) g.DrawLine(pen, x + size / 4, y + size / 2, x + 3 * size / 4, y + size / 2);
            else g.DrawLines(pen, new Point[] { new(x + size / 5, y + size / 2), new(x + 2 * size / 5, y + 3 * size / 4), new(x + 4 * size / 5, y + size / 4) });
        }
        Rectangle text = Rectangle.FromLTRB(glyph.Right + gap, 0, control.Width, control.Height);
        TextRenderer.DrawText(g, control.Text, control.Font, text, control.ForeColor, TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis);
        if (focus)
        {
            var ring = Rectangle.Inflate(glyph, control.LogicalToDeviceUnits(3), control.LogicalToDeviceUnits(3));
            using var outline = new Pen(accent, control.LogicalToDeviceUnits(2));
            if (radio) g.DrawEllipse(outline, ring); else g.DrawRoundedRectangle(outline, ring, radius);
        }
    }
}
public sealed class FluentCheckBox : CheckBox, IAccentControl
{
    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    public Color Accent { get; set; } = SystemColors.Highlight;
    public FluentCheckBox() => MinimumSize = new(0, 30);
    public override Size GetPreferredSize(Size proposedSize)
    {
        Size native = base.GetPreferredSize(proposedSize);
        return new(native.Width + LogicalToDeviceUnits(19), native.Height);
    }
    protected override void OnPaint(PaintEventArgs e)
    {
        if (SystemInformation.HighContrast || Appearance != Appearance.Normal || RightToLeft == RightToLeft.Yes || CheckAlign != ContentAlignment.MiddleLeft) base.OnPaint(e);
        else SelectionGlyph.Paint(this, e.Graphics, Accent, CheckState, false, Focused && ShowFocusCues);
    }
}
public sealed class FluentRadioButton : RadioButton, IAccentControl
{
    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    public Color Accent { get; set; } = SystemColors.Highlight;
    public override Size GetPreferredSize(Size proposedSize) => base.GetPreferredSize(proposedSize) + new Size(LogicalToDeviceUnits(19), 0);
    public FluentRadioButton() => MinimumSize = new(0, 30);
    protected override void OnPaint(PaintEventArgs e)
    {
        if (SystemInformation.HighContrast || Appearance != Appearance.Normal || RightToLeft == RightToLeft.Yes || CheckAlign != ContentAlignment.MiddleLeft) base.OnPaint(e);
        else SelectionGlyph.Paint(this, e.Graphics, Accent, Checked ? CheckState.Checked : CheckState.Unchecked, true, Focused && ShowFocusCues);
    }
}
