using SkiaSharp;

namespace RadimHub.Mastermind;

internal static class Renderer
{
    private static SKColor ColorOf(int rgb, int opacity = 100) =>
        new((uint)rgb | ((uint)(255 * opacity / 100) << 24));

    public static void Draw(SKCanvas canvas, Map map, Geometry scene, HashSet<Guid> selection, float scale)
    {
        canvas.Clear(ColorOf(map.Background));
        using var paint = new SKPaint { IsAntialias = true, StrokeCap = SKStrokeCap.Round };
        foreach (var b in scene.Boxes.Values)
        {
            if (b.Node.ParentId is not Guid id) continue;
            var a = scene.Boxes[id];
            bool vertical = map.Layout == Structure.Organization || map.Layout == Structure.Free &&
                Math.Abs(a.Center.Y - b.Center.Y) > Math.Abs(a.Center.X - b.Center.X);
            var from = Anchor(a, b, vertical);
            var to = Anchor(b, a, vertical);
            var mid = new SKPoint((from.X + to.X) / 2, (from.Y + to.Y) / 2);
            var first = vertical ? new SKPoint(from.X, mid.Y) : new SKPoint(mid.X, from.Y);
            var second = vertical ? new SKPoint(to.X, mid.Y) : new SKPoint(mid.X, to.Y);
            var style = b.Node.Style;
            paint.Style = SKPaintStyle.Stroke;
            paint.Color = ColorOf(style.Line);
            paint.StrokeWidth = style.Thickness;
            using var path = new SKPath();
            path.MoveTo(from);
            if (style.Link == Link.Curve) path.CubicTo(first, second, to);
            else
            {
                if (style.Link == Link.Elbow) { path.LineTo(first); path.LineTo(second); }
                path.LineTo(to);
            }
            canvas.DrawPath(path, paint);
        }

        using var relationDash = SKPathEffect.CreateDash([6, 6], 0);
        paint.Style = SKPaintStyle.Stroke;
        paint.Color = ColorOf(0xbb5481);
        paint.StrokeWidth = 2;
        paint.PathEffect = relationDash;
        foreach (var edge in map.Relations)
        {
            if (!scene.Boxes.TryGetValue(edge.From, out var a) || !scene.Boxes.TryGetValue(edge.To, out var b)) continue;
            bool vertical = Math.Abs(a.Center.Y - b.Center.Y) > Math.Abs(a.Center.X - b.Center.X);
            var p = Anchor(a,b,vertical);
            var q = Anchor(b,a,vertical);
            using var curve = new SKPath();
            curve.MoveTo(p);
            curve.QuadTo((p.X + q.X) / 2 + (vertical ? 48 : 0), (p.Y + q.Y) / 2 - (vertical ? 0 : 48), q.X, q.Y);
            canvas.DrawPath(curve, paint);
        }
        paint.PathEffect = null;

        foreach (var box in scene.Boxes.Values)
        {
            var n = box.Node;
            var s = n.Style;
            var r = box.Bounds;
            void ShapeAt(SKRect rect)
            {
                if (s.Shape == Shape.Ellipse) canvas.DrawOval(rect, paint);
                else canvas.DrawRoundRect(rect, box.Radius, box.Radius, paint);
            }
            paint.Style = SKPaintStyle.Fill;
            paint.Color = ColorOf(s.Fill, s.Opacity);
            ShapeAt(r);
            paint.Style = SKPaintStyle.Stroke;
            if (s.Weight > 0)
            {
                using var dash = s.Stroke == Stroke.Solid ? null :
                    SKPathEffect.CreateDash(s.Stroke == Stroke.Dashed ? [8, 6] : [1, 5], 0);
                paint.StrokeWidth = s.Weight;
                paint.Color = ColorOf(s.Border);
                paint.PathEffect = dash;
                ShapeAt(r);
                paint.PathEffect = null;
            }
            if (selection.Contains(n.Id))
            {
                float pad = 4 / Math.Max(.25f, scale) + s.Weight / 2f;
                paint.Color = ColorOf(0x3977f2);
                paint.StrokeWidth = 2 / scale;
                ShapeAt(SKRect.Inflate(r, pad, pad));
            }
            paint.Style = SKPaintStyle.Fill;
            paint.Color = ColorOf(s.Ink);
            using var font = Box.FontFor(s);
            float top = r.MidY - (box.Extra + box.Lines.Length * box.LineHeight) / 2;
            if (n.Picture != null)
            {
                using var image = SKImage.FromEncodedData(n.Picture.Preview);
                float factor = Math.Min(160f / image.Width, 100f / image.Height);
                var rect = SKRect.Create(r.MidX - image.Width * factor / 2, top,
                    image.Width * factor, image.Height * factor);
                canvas.DrawImage(image, rect, new SKSamplingOptions(SKFilterMode.Linear));
                top += 108;
            }
            var badges = Box.Badges(n);
            if (badges.Length > 0)
            {
                using var face = SKTypeface.FromFamilyName("Segoe UI Symbol");
                using var badgeFont = new SKFont(face, 16);
                canvas.DrawText(badges, r.MidX, top + 18, SKTextAlign.Center, badgeFont, paint);
            }
            float y = r.MidY + box.Extra / 2 - (box.Lines.Length - 1) * box.LineHeight / 2
                - (font.Metrics.Ascent + font.Metrics.Descent) / 2;
            float inset = s.Padding + 4 + s.Weight / 2f + (s.Shape == Shape.Capsule ? r.Height * .325f :
                s.Shape == Shape.Ellipse ? r.Width * .1479f : 0);
            float x = s.Align switch { Alignment.Left => r.Left + inset, Alignment.Right => r.Right - inset, _ => r.MidX };
            foreach (var line in box.Lines)
            {
                canvas.DrawText(line, x, y, (SKTextAlign)s.Align, font, paint);
                y += box.LineHeight;
            }
            if (n.Folded && box.HasChildren)
            {
                paint.Color = ColorOf(0x3157a9);
                canvas.DrawCircle(r.Right, r.MidY, 9, paint);
                paint.Color = SKColors.White;
                paint.StrokeWidth = 2;
                canvas.DrawLine(r.Right - 4, r.MidY, r.Right + 4, r.MidY, paint);
                canvas.DrawLine(r.Right, r.MidY - 4, r.Right, r.MidY + 4, paint);
            }
        }
    }

    private static SKPoint Anchor(Box a, Box b, bool vertical) => vertical
        ? new(a.Center.X, a.Center.Y < b.Center.Y ? a.Bounds.Bottom : a.Bounds.Top)
        : new(a.Center.X < b.Center.X ? a.Bounds.Right : a.Bounds.Left, a.Center.Y);
}
