using System.Drawing.Drawing2D;
using RadimHub.VisualIdentity;

namespace RadimHub.Modules.ImageConverter;

internal sealed class ConverterBrandPanel : Control
{
    internal ConverterBrandPanel()
    {
        DoubleBuffered = true; TabStop = false;
        AccessibleName = "Image Converter – fotografie, vrstvy a transformace"; AccessibleRole = AccessibleRole.Graphic;
    }
    protected override void OnPaint(PaintEventArgs e)
    {
        base.OnPaint(e);
        var profile = ModuleIdentity.For("ImageConverter");
        float s = DeviceDpi / 96f;
        bool dark = BackColor.GetBrightness() < .5f;
        var background = new RectangleF(100 * s, 16 * s, Width - 90 * s, Height - 12 * s);
        ModuleArtworkDrawing.Draw(e.Graphics, background, profile.Motif, profile.Ink(dark), profile.AccentFor(dark), ArtworkMode.Background);
        // Fade the decoration beneath the actual text; geometry remains shared.
        using var fade = new LinearGradientBrush(ClientRectangle, BackColor, Color.FromArgb(110, BackColor), 0f);
        e.Graphics.FillRectangle(fade, ClientRectangle);
        ModuleArtworkDrawing.Draw(e.Graphics, new(16 * s, 17 * s, 36 * s, 36 * s), profile.Motif,
            profile.Ink(dark), profile.AccentFor(dark), ArtworkMode.Compact);
        TextRenderer.DrawText(e.Graphics, "Image Converter", Font, new Point((int)(62 * s), (int)(18 * s)), ForeColor);
        TextRenderer.DrawText(e.Graphics, "Připravte. Nastavte. Proměňte.", SystemFonts.MessageBoxFont,
            new Point((int)(16 * s), (int)(65 * s)), ForeColor);
    }
}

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
