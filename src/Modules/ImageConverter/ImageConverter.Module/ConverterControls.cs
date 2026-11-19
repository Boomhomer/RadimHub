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
