using SkiaSharp;

namespace RadimHub.Mastermind;

internal sealed class Viewport
{
    public float Scale { get; private set; } = 1;
    public SKPoint Origin { get; private set; }

    public SKPoint World(Point p) => new((p.X - Origin.X) / Scale, (p.Y - Origin.Y) / Scale);
    public void Pan(float x, float y) => Origin += new SKPoint(x, y);

    /// <summary>Vrátí uložené přiblížení a střed pohledu, i když se plocha mezitím zvětšila nebo zmenšila.</summary>
    public void Restore(float scale, SKPoint center, Point middle)
    {
        Scale = scale;
        Origin = new(middle.X - center.X * scale, middle.Y - center.Y * scale);
    }

    public void Zoom(Point cursor, float factor)
    {
        var anchor = World(cursor);
        Scale = Math.Clamp(Scale * factor, .005f, 6);
        Origin = new(cursor.X - anchor.X * Scale, cursor.Y - anchor.Y * Scale);
    }

    public void Fit(Size size, SKRect bounds, float dpi)
    {
        Scale = Math.Clamp(Math.Min((size.Width - 48) / bounds.Width,
            (size.Height - 48) / bounds.Height), .00001f, dpi * 1.25f);
        Origin = new(size.Width / 2f - bounds.MidX * Scale, size.Height / 2f - bounds.MidY * Scale);
    }
}
