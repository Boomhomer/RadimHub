using SkiaSharp;

namespace RadimHub.Mastermind;

/// <summary>
/// Jednotná geometrie, obrys, vykreslení, zásah myší a kotvy pro všech 9 tvarů uzlů.
/// Původní 4 tvary (Rounded, Rectangle, Capsule, Ellipse) zachovávají přesnou matematiku 0.8.0.
/// </summary>
internal static class NodeShapes
{
    public static readonly Shape[] All =
    [
        Shape.Rounded, Shape.Rectangle, Shape.Capsule, Shape.Ellipse,
        Shape.Decision, Shape.Data, Shape.Preparation, Shape.Database, Shape.Document
    ];

    public static bool IsV7Shape(Shape shape) =>
        shape is Shape.Decision or Shape.Data or Shape.Preparation or Shape.Database or Shape.Document;

    public static string DisplayName(Shape shape) => shape switch
    {
        Shape.Rounded => "Zaoblený",
        Shape.Rectangle => "Obdélník",
        Shape.Capsule => "Kapsle",
        Shape.Ellipse => "Elipsa",
        Shape.Decision => "Rozhodnutí",
        Shape.Data => "Data",
        Shape.Preparation => "Příprava",
        Shape.Database => "Databáze",
        Shape.Document => "Dokument",
        _ => "Zaoblený"
    };

    /// <summary>Rozšíří rozměr uzlu tak, aby se obsah spolehlivě vešel dovnitř tvaru.</summary>
    public static (float Width, float Height) ExpandBounds(Shape shape, float w, float h) => shape switch
    {
        Shape.Ellipse => (w * 1.42f, h * 1.42f),
        Shape.Capsule => (w + h * .65f, h),
        Shape.Decision => (MathF.Max(w * 1.65f + 16f, w + h * 0.85f), MathF.Max(h * 1.75f + 14f, h + w * 0.30f)),
        Shape.Data => (w + MathF.Min(h * 0.56f, 44f), h),
        Shape.Preparation => (w + MathF.Min(h * 0.70f, 44f), h),
        Shape.Database => (w + 12f, h + MathF.Min(h * 0.48f, 28f)),
        Shape.Document => (w + 6f, h + MathF.Min(h * 0.28f, 16f)),
        _ => (w, h)
    };

    /// <summary>Vodorovné odsazení textu od levého/pravého okraje obdélníku tvaru.</summary>
    public static float HorizontalInset(Shape shape, SKRect r) => shape switch
    {
        Shape.Capsule => r.Height * .325f,
        Shape.Ellipse => r.Width * .1479f,
        Shape.Decision => r.Width * .24f,
        Shape.Data => DataSkew(r),
        Shape.Preparation => PrepTip(r),
        Shape.Database => 6f,
        Shape.Document => 3f,
        _ => 0f
    };

    /// <summary>Svislý posun středu obsahu (např. pod horní elipsou válce Databáze nebo nad vlnkou Dokumentu).</summary>
    public static float VerticalContentShift(Shape shape, SKRect r) => shape switch
    {
        Shape.Database => DatabaseCapRy(r) * 0.65f,
        Shape.Document => -DocumentWave(r) * 0.45f,
        _ => 0f
    };

    private static float DataSkew(SKRect r) => MathF.Min(r.Height * 0.24f, MathF.Min(r.Width * 0.18f, 20f));
    private static float PrepTip(SKRect r) => MathF.Min(r.Height * 0.36f, MathF.Min(r.Width * 0.22f, 22f));
    private static float DatabaseCapRy(SKRect r) => MathF.Min(r.Height * 0.16f, 11f);
    private static float DocumentWave(SKRect r) => MathF.Min(r.Height * 0.15f, 10f);

    /// <summary>Sestaví uzavřenou cestu tvaru (pro výplň, obrys, přerušovanou čáru i přesný zásah myší).</summary>
    public static void AddToPath(SKPath path, Shape shape, SKRect r, float radius)
    {
        switch (shape)
        {
            case Shape.Ellipse:
                path.AddOval(r);
                break;
            case Shape.Rectangle:
                path.AddRect(r);
                break;
            case Shape.Rounded:
            case Shape.Capsule:
                if (radius <= 0f) path.AddRect(r);
                else path.AddRoundRect(r, radius, radius);
                break;
            case Shape.Decision:
                path.MoveTo(r.MidX, r.Top);
                path.LineTo(r.Right, r.MidY);
                path.LineTo(r.MidX, r.Bottom);
                path.LineTo(r.Left, r.MidY);
                path.Close();
                break;
            case Shape.Data:
            {
                float skew = DataSkew(r);
                path.MoveTo(r.Left + skew, r.Top);
                path.LineTo(r.Right, r.Top);
                path.LineTo(r.Right - skew, r.Bottom);
                path.LineTo(r.Left, r.Bottom);
                path.Close();
                break;
            }
            case Shape.Preparation:
            {
                float tip = PrepTip(r);
                path.MoveTo(r.Left + tip, r.Top);
                path.LineTo(r.Right - tip, r.Top);
                path.LineTo(r.Right, r.MidY);
                path.LineTo(r.Right - tip, r.Bottom);
                path.LineTo(r.Left + tip, r.Bottom);
                path.LineTo(r.Left, r.MidY);
                path.Close();
                break;
            }
            case Shape.Database:
            {
                float ry = DatabaseCapRy(r);
                var topOval = new SKRect(r.Left, r.Top, r.Right, r.Top + 2f * ry);
                var bottomOval = new SKRect(r.Left, r.Bottom - 2f * ry, r.Right, r.Bottom);
                path.MoveTo(r.Left, r.Top + ry);
                path.ArcTo(topOval, 180f, 180f, false);
                path.LineTo(r.Right, r.Bottom - ry);
                path.ArcTo(bottomOval, 0f, 180f, false);
                path.Close();
                break;
            }
            case Shape.Document:
            {
                float wave = DocumentWave(r);
                float baseY = r.Bottom - wave;
                path.MoveTo(r.Left, r.Top);
                path.LineTo(r.Right, r.Top);
                path.LineTo(r.Right, baseY);
                path.CubicTo(
                    r.Left + r.Width * 0.72f, baseY - wave * 1.4f,
                    r.Left + r.Width * 0.35f, r.Bottom + wave * 0.7f,
                    r.Left, baseY + wave * 0.35f);
                path.Close();
                break;
            }
            default:
                path.AddRoundRect(r, radius, radius);
                break;
        }
    }

    /// <summary>Vykreslí tvar — pro původní 4 tvary používá totožné příkazy jako 0.8.0 (bajtová shoda PNG).</summary>
    public static void Draw(SKCanvas canvas, Shape shape, SKRect r, float radius, SKPaint paint)
    {
        if (shape == Shape.Ellipse)
        {
            if (paint.PathEffect != null)
            {
                using var path = new SKPath();
                path.AddOval(r);
                canvas.DrawPath(path, paint);
            }
            else canvas.DrawOval(r, paint);
            return;
        }
        if (shape is Shape.Rounded or Shape.Rectangle or Shape.Capsule)
        {
            if (paint.PathEffect != null)
            {
                using var path = new SKPath();
                if (radius == 0) path.AddRect(r); else path.AddRoundRect(r, radius, radius);
                canvas.DrawPath(path, paint);
            }
            else canvas.DrawRoundRect(r, radius, radius, paint);
            return;
        }
        using var shapePath = new SKPath();
        AddToPath(shapePath, shape, r, radius);
        canvas.DrawPath(shapePath, paint);
    }

    /// <summary>Vnitřní kresba tvaru (spodní oblouk horního víka u válce Databáze).</summary>
    public static void DrawInteriorDetail(SKCanvas canvas, Shape shape, SKRect r, SKPaint strokePaint)
    {
        if (shape != Shape.Database) return;
        float ry = DatabaseCapRy(r);
        var topOval = new SKRect(r.Left, r.Top, r.Right, r.Top + 2f * ry);
        using var arc = new SKPath();
        arc.AddArc(topOval, 0f, 180f);
        canvas.DrawPath(arc, strokePaint);
    }

    /// <summary>Přesný zásah myší pro všech 9 tvarů.</summary>
    public static bool Contains(Shape shape, SKRect r, float radius, SKPoint p)
    {
        if (!r.Contains(p)) return false;
        float x = MathF.Abs(p.X - r.MidX), y = MathF.Abs(p.Y - r.MidY);
        switch (shape)
        {
            case Shape.Ellipse:
                return Math.Pow(2 * x / r.Width, 2) + Math.Pow(2 * y / r.Height, 2) <= 1;
            case Shape.Rounded:
            case Shape.Rectangle:
            case Shape.Capsule:
                return Math.Pow(Math.Max(0, x - r.Width / 2 + radius), 2)
                    + Math.Pow(Math.Max(0, y - r.Height / 2 + radius), 2) <= radius * radius;
            case Shape.Decision:
                return (x / (r.Width * 0.5f)) + (y / (r.Height * 0.5f)) <= 1.001f;
            default:
                using (var path = new SKPath())
                {
                    AddToPath(path, shape, r, radius);
                    return path.Contains(p.X, p.Y);
                }
        }
    }

    /// <summary>Bod na okraji uzlu pro zadanou stranu kotvy.</summary>
    public static SKPoint SidePoint(SKRect r, Shape shape, AnchorSide side)
    {
        if (shape == Shape.Data)
        {
            float halfSkew = DataSkew(r) * 0.5f;
            return side switch
            {
                AnchorSide.Top => new(r.MidX + halfSkew * 0.5f, r.Top),
                AnchorSide.Bottom => new(r.MidX - halfSkew * 0.5f, r.Bottom),
                AnchorSide.Right => new(r.Right - halfSkew, r.MidY),
                AnchorSide.Left => new(r.Left + halfSkew, r.MidY),
                _ => new(r.MidX, r.MidY)
            };
        }
        return side switch
        {
            AnchorSide.Top => new(r.MidX, r.Top),
            AnchorSide.Right => new(r.Right, r.MidY),
            AnchorSide.Bottom => new(r.MidX, r.Bottom),
            AnchorSide.Left => new(r.Left, r.MidY),
            _ => new(r.MidX, r.MidY)
        };
    }

    /// <summary>Vybere automatickou stranu kotvy z uzlu a směrem k cíli b.</summary>
    public static AnchorSide AutoSide(SKRect a, SKRect b, bool preferVertical)
    {
        float dx = b.MidX - a.MidX, dy = b.MidY - a.MidY;
        bool vertical = preferVertical
            ? MathF.Abs(dy) >= MathF.Abs(dx) * 0.45f
            : MathF.Abs(dy) > MathF.Abs(dx);
        return vertical
            ? (dy >= 0 ? AnchorSide.Bottom : AnchorSide.Top)
            : (dx >= 0 ? AnchorSide.Right : AnchorSide.Left);
    }
}
