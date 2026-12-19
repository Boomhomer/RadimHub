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

    private static void DrawGraphicOutline(SKCanvas canvas, GraphicVisual v, SKPaint paint)
    {
        var s = v.Object.Style;
        using var dash = s.Stroke == Stroke.Solid ? null : SKPathEffect.CreateDash(s.Stroke == Stroke.Dashed ? [8, 6] : [1, 5], 0);
        paint.Style = SKPaintStyle.Stroke;
        paint.Color = ColorOf(s.Border);
        paint.StrokeWidth = s.Weight;
        paint.PathEffect = dash;
        if (s.Weight > 0) canvas.DrawRoundRect(v.Bounds, s.Shape == Shape.Rectangle ? 0 : 12, s.Shape == Shape.Rectangle ? 0 : 12, paint);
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
        if (v.Object.Kind == GraphicKind.Callout)
        {
            bool vertical = Math.Abs(v.Bounds.MidY - v.Members.MidY) > Math.Abs(v.Bounds.MidX - v.Members.MidX);
            if (vertical)
                canvas.DrawLine(v.Members.MidX, v.Bounds.MidY < v.Members.MidY ? v.Members.Top : v.Members.Bottom,
                    v.Bounds.MidX, v.Bounds.MidY < v.Members.MidY ? v.Bounds.Bottom : v.Bounds.Top, paint);
            else
                canvas.DrawLine(v.Bounds.MidX < v.Members.MidX ? v.Members.Left : v.Members.Right, v.Members.MidY,
                    v.Bounds.MidX < v.Members.MidX ? v.Bounds.Right : v.Bounds.Left, v.Bounds.MidY, paint);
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
                canvas.DrawLine(inner, outer, paint);
            }
            // Radial stem from arc midpoint out to summary box center
            float midAng = (arc.StartAngle + arc.EndAngle) * 0.5f;
            var midPt = new SKPoint(arc.Center.X + MathF.Cos(midAng) * arc.Radius, arc.Center.Y + MathF.Sin(midAng) * arc.Radius);
            canvas.DrawLine(midPt, new SKPoint(v.Bounds.MidX, v.Bounds.MidY), paint);
        }
        else if (layout is Structure.Organization or Structure.Timeline or Structure.Ishikawa
            || v.Bounds.Top >= v.Members.Bottom || v.Bounds.Bottom <= v.Members.Top)
        {
            bool above = v.Bounds.MidY < v.Members.MidY;
            float y = above ? v.Bounds.Bottom + 18 : v.Bounds.Top - 18;
            float tick = above ? -10f : 10f;
            canvas.DrawLine(v.Members.Left, y - tick, v.Members.Left, y, paint);
            canvas.DrawLine(v.Members.Left, y, v.Members.Right, y, paint);
            canvas.DrawLine(v.Members.Right, y, v.Members.Right, y - tick, paint);
            canvas.DrawLine(v.Members.MidX, y, v.Bounds.MidX, above ? v.Bounds.Bottom : v.Bounds.Top, paint);
        }
        else
        {
            bool left = v.Bounds.MidX < v.Members.MidX;
            float x = left ? v.Bounds.Right + 18 : v.Bounds.Left - 18;
            float tick = left ? 10f : -10f;
            canvas.DrawLine(x + tick, v.Members.Top, x, v.Members.Top, paint);
            canvas.DrawLine(x, v.Members.Top, x, v.Members.Bottom, paint);
            canvas.DrawLine(x, v.Members.Bottom, x + tick, v.Members.Bottom, paint);
            canvas.DrawLine(x, v.Members.MidY, left ? v.Bounds.Right : v.Bounds.Left, v.Bounds.MidY, paint);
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
