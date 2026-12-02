using System.Drawing.Drawing2D;

namespace RadimHub.Modules.ImageConverter;

internal sealed class ConverterPreview : Control
{
    private Bitmap? _image;
    internal Bitmap? Image => _image;
    [System.ComponentModel.DesignerSerializationVisibility(System.ComponentModel.DesignerSerializationVisibility.Hidden)]
    internal string Message { get; set; } = "Vyberte obrázek v seznamu";
    internal ConverterPreview()
    {
        DoubleBuffered = true; Dock = DockStyle.Fill; TabStop = false; AccessibleRole = AccessibleRole.Graphic;
        AccessibleName = "Náhled vybraného obrázku";
    }
    internal void SetImage(Bitmap? image)
    {
        var old = _image; _image = image; old?.Dispose(); Invalidate();
    }
    protected override void OnPaint(PaintEventArgs e)
    {
        base.OnPaint(e);
        if (_image is null)
        {
            TextRenderer.DrawText(e.Graphics, Message, Font, Rectangle.Inflate(ClientRectangle, -12, -12), ForeColor,
                TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.WordBreak);
            return;
        }
        int tile = Math.Max(8, (int)(12 * DeviceDpi / 96f));
        using var checker = new SolidBrush(Color.FromArgb(30, ForeColor));
        for (int y = 0; y < Height; y += tile)
        for (int x = 0; x < Width; x += tile)
            if ((x / tile + y / tile) % 2 == 0) e.Graphics.FillRectangle(checker, x, y, tile, tile);
        float fit = Math.Min((Width - 16f) / _image.Width, (Height - 16f) / _image.Height);
        if (fit <= 0) return;
        float w = _image.Width * fit, h = _image.Height * fit;
        e.Graphics.InterpolationMode = InterpolationMode.HighQualityBicubic;
        e.Graphics.DrawImage(_image, (Width - w) / 2, (Height - h) / 2, w, h);
    }
    protected override void Dispose(bool disposing)
    {
        if (disposing) SetImage(null);
        base.Dispose(disposing);
    }
}
