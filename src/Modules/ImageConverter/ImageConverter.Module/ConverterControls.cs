using System.Windows.Forms.VisualStyles;

namespace RadimHub.Modules.ImageConverter;

// Label's disabled renderer substitutes system gray for ForeColor. These local
// settings captions retain the theme ink while inheriting the real disabled state.
internal sealed class ConverterLabel : Label
{
    protected override void OnPaint(PaintEventArgs e)
    {
        TextRenderer.DrawText(e.Graphics, Text, Font, ClientRectangle, ForeColor,
            TextFormatFlags.WordBreak | TextFormatFlags.NoPrefix);
    }
}

// Keep native input/keyboard/accessibility semantics; explicitly paint text on
// both surfaces because Windows' disabled text and dropdowns may stay black/white.
internal sealed class ConverterCheckBox : CheckBox
{
    protected override void OnPaint(PaintEventArgs e)
    {
        e.Graphics.Clear(BackColor);
        var state = Checked ? CheckBoxState.CheckedNormal : CheckBoxState.UncheckedNormal;
        Size glyph = CheckBoxRenderer.GetGlyphSize(e.Graphics, state);
        CheckBoxRenderer.DrawCheckBox(e.Graphics, new(0, Math.Max(0, (Height - glyph.Height) / 2)), state);
        int gap = LogicalToDeviceUnits(5);
        TextRenderer.DrawText(e.Graphics, Text, Font, new Rectangle(glyph.Width + gap, 0, Math.Max(1, Width - glyph.Width - gap), Height), ForeColor,
            TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis);
        if (Focused && ShowFocusCues) ControlPaint.DrawFocusRectangle(e.Graphics, ClientRectangle, ForeColor, BackColor);
    }
}

internal sealed class ConverterButton : Button
{
    private bool _hover;
    protected override void OnMouseEnter(EventArgs e) { _hover = true; Invalidate(); base.OnMouseEnter(e); }
    protected override void OnMouseLeave(EventArgs e) { _hover = false; Invalidate(); base.OnMouseLeave(e); }
    protected override void OnPaint(PaintEventArgs e)
    {
        Color background = _hover && Enabled ? ControlPaint.Light(BackColor, .15f) : BackColor;
        e.Graphics.Clear(background);
        using var border = new Pen(Enabled ? FlatAppearance.BorderColor : ForeColor);
        e.Graphics.DrawRectangle(border, 0, 0, Math.Max(0, Width - 1), Math.Max(0, Height - 1));
        TextRenderer.DrawText(e.Graphics, Text, Font, ClientRectangle, ForeColor,
            TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis);
        if (Focused && ShowFocusCues) ControlPaint.DrawFocusRectangle(e.Graphics, Rectangle.Inflate(ClientRectangle, -4, -4), ForeColor, background);
    }
}

internal sealed class ConverterChoice : ComboBox
{
    internal ConverterChoice() { DrawMode = DrawMode.OwnerDrawFixed; FlatStyle = FlatStyle.Flat; }
    protected override void OnFontChanged(EventArgs e)
    { base.OnFontChanged(e); ItemHeight = Font.Height + LogicalToDeviceUnits(6); }
    protected override void OnDpiChangedAfterParent(EventArgs e)
    { base.OnDpiChangedAfterParent(e); ItemHeight = Font.Height + LogicalToDeviceUnits(6); }
    protected override void OnDrawItem(DrawItemEventArgs e)
    {
        using var fill = new SolidBrush(BackColor); e.Graphics.FillRectangle(fill, e.Bounds);
        string text = e.Index >= 0 && e.Index < Items.Count ? Items[e.Index]?.ToString() ?? "" : Text;
        TextRenderer.DrawText(e.Graphics, text, Font, Rectangle.Inflate(e.Bounds, -3, 0), ForeColor,
            TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis);
        if ((e.State & DrawItemState.Focus) != 0) e.DrawFocusRectangle();
    }
}

// The workspace timer paints activity. A completed progress message is capped
// below 100 by the presenter until the existing engine Completion is consumed.
internal sealed class ConverterProgress : Control
{
    [System.ComponentModel.DesignerSerializationVisibility(System.ComponentModel.DesignerSerializationVisibility.Hidden)]
    internal int Value { get; set; }
    [System.ComponentModel.DesignerSerializationVisibility(System.ComponentModel.DesignerSerializationVisibility.Hidden)]
    internal bool Indeterminate { get; set; }
    private int _pulse;
    internal ConverterProgress() { DoubleBuffered = true; TabStop = false; AccessibleRole = AccessibleRole.ProgressBar; }
    internal void Pulse() { _pulse = (_pulse + 1) % 80; Invalidate(); }
    protected override void OnPaint(PaintEventArgs e)
    {
        base.OnPaint(e);
        using var track = new SolidBrush(Color.FromArgb(40, ForeColor)); e.Graphics.FillRectangle(track, ClientRectangle);
        using var fill = new SolidBrush(ForeColor);
        if (Indeterminate) e.Graphics.FillRectangle(fill, (Width + Width / 4) * _pulse / 80 - Width / 4, 0, Width / 4, Height);
        else e.Graphics.FillRectangle(fill, 0, 0, Width * Math.Clamp(Value, 0, 100) / 100, Height);
    }
}
