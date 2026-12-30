using SkiaSharp;

namespace RadimHub.Mastermind;

internal static partial class Renderer
{
    private static void DrawGraphicFill(SKCanvas canvas, GraphicVisual v, SKPaint paint)
    {
        var s = v.Object.Style;
        paint.Style = SKPaintStyle.Fill;
        paint.Color = ColorOf(s.Fill, s.Opacity);
        float radius = s.Shape == Shape.Rectangle ? 0 : 12;
        canvas.DrawRoundRect(v.Bounds, radius, radius, paint);
    }

    /// <summary>Přerušovaný obrys se kreslí jako cesta: SVG plátno Skia ho u hotových tvarů a úseček vynechá.</summary>
    private static void DrawOutline(SKCanvas canvas, SKPaint paint, Action<SKPath> shape)
    {
        using var path = new SKPath();
        shape(path);
        canvas.DrawPath(path, paint);
    }

    // Ostrý obdélník má u AddRoundRect jiný začátek, přerušování by se proti dosavadnímu vzhledu posunulo.
    private static void AddCard(SKPath path, SKRect bounds, float radius)
    {
        if (radius == 0) path.AddRect(bounds); else path.AddRoundRect(bounds, radius, radius);
    }

    private static void DrawGraphicOutline(SKCanvas canvas, GraphicVisual v, SKPaint paint)
    {
        var s = v.Object.Style;
        using var dash = s.Stroke == Stroke.Solid ? null : SKPathEffect.CreateDash(s.Stroke == Stroke.Dashed ? [8, 6] : [1, 5], 0);
        paint.Style = SKPaintStyle.Stroke;
        paint.Color = ColorOf(s.Border);
        paint.StrokeWidth = s.Weight;
        paint.PathEffect = dash;
        float radius = s.Shape == Shape.Rectangle ? 0 : 12;
        if (s.Weight > 0) DrawOutline(canvas, paint, path => AddCard(path, v.Bounds, radius));
        paint.PathEffect = null;
        if (v.Object.Kind == GraphicKind.Boundary && !v.TitleBounds.IsEmpty)
            DrawGraphicText(canvas, v, v.TitleBounds, paint);
    }

    private static void DrawGraphic(SKCanvas canvas, GraphicVisual v, SKPaint paint, Structure layout)
    {
        var s = v.Object.Style;
        using var connectorDash = s.Stroke == Stroke.Solid ? null : SKPathEffect.CreateDash(s.Stroke == Stroke.Dashed ? [8, 6] : [1, 5], 0);
        paint.Style = SKPaintStyle.Stroke;
        paint.Color = ColorOf(s.Line);
        paint.StrokeWidth = s.Thickness;
        paint.PathEffect = connectorDash;
        void Line(SKPoint from, SKPoint to) => DrawOutline(canvas, paint, path => { path.MoveTo(from); path.LineTo(to); });
        if (v.Object.Kind == GraphicKind.Callout)
        {
            bool vertical = Math.Abs(v.Bounds.MidY - v.Members.MidY) > Math.Abs(v.Bounds.MidX - v.Members.MidX);
            if (vertical)
                Line(new(v.Members.MidX, v.Bounds.MidY < v.Members.MidY ? v.Members.Top : v.Members.Bottom),
                    new(v.Bounds.MidX, v.Bounds.MidY < v.Members.MidY ? v.Bounds.Bottom : v.Bounds.Top));
            else
                Line(new(v.Bounds.MidX < v.Members.MidX ? v.Members.Left : v.Members.Right, v.Members.MidY),
                    new(v.Bounds.MidX < v.Members.MidX ? v.Bounds.Right : v.Bounds.Left, v.Bounds.MidY));
        }
        else if (v.Arc is RadialArc arc)
        {
            float startDeg = arc.StartAngle * 180f / MathF.PI;
            float sweepDeg = (arc.EndAngle - arc.StartAngle) * 180f / MathF.PI;
            var oval = new SKRect(arc.Center.X - arc.Radius, arc.Center.Y - arc.Radius,
                arc.Center.X + arc.Radius, arc.Center.Y + arc.Radius);
            using var arcPath = new SKPath();
            arcPath.AddArc(oval, startDeg, sweepDeg);
            canvas.DrawPath(arcPath, paint);

            // Radial end ticks pointing slightly inward
            foreach (float ang in new[] { arc.StartAngle, arc.EndAngle })
            {
                var outer = new SKPoint(arc.Center.X + MathF.Cos(ang) * arc.Radius, arc.Center.Y + MathF.Sin(ang) * arc.Radius);
                var inner = new SKPoint(arc.Center.X + MathF.Cos(ang) * (arc.Radius - 10f), arc.Center.Y + MathF.Sin(ang) * (arc.Radius - 10f));
                Line(inner, outer);
            }
            // Radial stem from arc midpoint out to summary box center
            float midAng = (arc.StartAngle + arc.EndAngle) * 0.5f;
            var midPt = new SKPoint(arc.Center.X + MathF.Cos(midAng) * arc.Radius, arc.Center.Y + MathF.Sin(midAng) * arc.Radius);
            Line(midPt, new SKPoint(v.Bounds.MidX, v.Bounds.MidY));
        }
        else if (layout is Structure.Organization or Structure.Timeline or Structure.Ishikawa
            || v.Bounds.Top >= v.Members.Bottom || v.Bounds.Bottom <= v.Members.Top)
        {
            bool above = v.Bounds.MidY < v.Members.MidY;
            float y = above ? v.Bounds.Bottom + 18 : v.Bounds.Top - 18;
            float tick = above ? -10f : 10f;
            Line(new(v.Members.Left, y - tick), new(v.Members.Left, y));
            Line(new(v.Members.Left, y), new(v.Members.Right, y));
            Line(new(v.Members.Right, y), new(v.Members.Right, y - tick));
            Line(new(v.Members.MidX, y), new(v.Bounds.MidX, above ? v.Bounds.Bottom : v.Bounds.Top));
        }
        else
        {
            bool left = v.Bounds.MidX < v.Members.MidX;
            float x = left ? v.Bounds.Right + 18 : v.Bounds.Left - 18;
            float tick = left ? 10f : -10f;
            Line(new(x + tick, v.Members.Top), new(x, v.Members.Top));
            Line(new(x, v.Members.Top), new(x, v.Members.Bottom));
            Line(new(x, v.Members.Bottom), new(x + tick, v.Members.Bottom));
            Line(new(x, v.Members.MidY), new(left ? v.Bounds.Right : v.Bounds.Left, v.Bounds.MidY));
        }
        paint.PathEffect = null;
        DrawGraphicFill(canvas, v, paint);
        DrawGraphicOutline(canvas, v, paint);
        DrawGraphicText(canvas, v, v.Bounds, paint);
    }

    private static void DrawGraphicText(SKCanvas canvas, GraphicVisual v, SKRect bounds, SKPaint paint)
    {
        paint.Style = SKPaintStyle.Fill;
        paint.Color = ColorOf(v.Object.Style.Ink);
        using var font = Box.FontFor(v.Object.Style);
        float y = bounds.MidY - (v.Text.Lines.Length - 1) * v.Text.LineHeight / 2 - (font.Metrics.Ascent + font.Metrics.Descent) / 2;
        foreach (var line in v.Text.Lines)
        {
            canvas.DrawText(line, bounds.MidX, y, SKTextAlign.Center, font, paint);
            y += v.Text.LineHeight;
        }
    }
}
