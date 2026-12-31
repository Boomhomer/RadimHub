using SkiaSharp;

namespace RadimHub.Mastermind;

internal readonly record struct ConnectorPath(
    ConnectorRoute Route,
    SKPoint[] Points,
    SKPoint Control,
    SKPoint MidPoint,
    SKPoint BendHandle,
    bool HorizontalBend,
    SKPoint StartTangentFrom,
    SKPoint EndTangentFrom,
    AnchorSide ResolvedStart,
    AnchorSide ResolvedEnd);

/// <summary>
/// Společná geometrie spojnic (vztahů i přímých šipek postupu) pro vykreslení, zásah myší, úchyt ohybu a popisek.
/// </summary>
internal static class ConnectorGeometry
{
    public const float CornerRadius = 8f;
    public const float StubLength = 24f;

    public static bool IsDefaultLegacyRelation(Relation edge) =>
        edge.Route == ConnectorRoute.Curve
        && edge.StartSide == AnchorSide.Auto
        && edge.EndSide == AnchorSide.Auto
        && edge.BendOffset == 0f
        && edge.LabelOffset == default;

    public static SKPoint SideNormal(AnchorSide side) => side switch
    {
        AnchorSide.Top => new(0, -1),
        AnchorSide.Right => new(1, 0),
        AnchorSide.Bottom => new(0, 1),
        AnchorSide.Left => new(-1, 0),
        _ => new(1, 0)
    };

    public static ConnectorPath Build(
        Box fromBox, Box toBox,
        ConnectorRoute route,
        AnchorSide startSide, AnchorSide endSide,
        float bendOffset,
        bool preferVertical = false)
    {
        var rStart = startSide == AnchorSide.Auto
            ? NodeShapes.AutoSide(fromBox.Bounds, toBox.Bounds, preferVertical)
            : startSide;
        var rEnd = endSide == AnchorSide.Auto
            ? NodeShapes.AutoSide(toBox.Bounds, fromBox.Bounds, preferVertical)
            : endSide;

        // Pro klasický oblouk v 0.8.0 (Auto/Auto, BendOffset == 0) zachováme přesné body a kontrolní bod.
        if (route == ConnectorRoute.Curve && startSide == AnchorSide.Auto && endSide == AnchorSide.Auto && bendOffset == 0f)
        {
            bool vertical = Math.Abs(fromBox.Center.Y - toBox.Center.Y) > Math.Abs(fromBox.Center.X - toBox.Center.X);
            var p0 = Geometry.Anchor(fromBox, toBox, vertical);
            var p2 = Geometry.Anchor(toBox, fromBox, vertical);
            var ctrl = new SKPoint((p0.X + p2.X) / 2f + (vertical ? 48f : 0f), (p0.Y + p2.Y) / 2f - (vertical ? 0f : 48f));
            var mid = QuadAt(p0, ctrl, p2, 0.5f);
            return new(ConnectorRoute.Curve, [p0, p2], ctrl, mid, mid, vertical, ctrl, ctrl, rStart, rEnd);
        }

        var start = NodeShapes.SidePoint(fromBox.Bounds, fromBox.ResolvedStyle.Shape, rStart);
        var end = NodeShapes.SidePoint(toBox.Bounds, toBox.ResolvedStyle.Shape, rEnd);

        if (route == ConnectorRoute.Straight)
        {
            var mid = new SKPoint((start.X + end.X) * 0.5f, (start.Y + end.Y) * 0.5f);
            bool horizBend = MathF.Abs(end.Y - start.Y) > MathF.Abs(end.X - start.X);
            return new(ConnectorRoute.Straight, [start, end], mid, mid, mid, horizBend, end, start, rStart, rEnd);
        }

        if (route == ConnectorRoute.Curve)
        {
            var n1 = SideNormal(rStart);
            var n2 = SideNormal(rEnd);
            float dist = MathF.Sqrt(MathF.Pow(end.X - start.X, 2) + MathF.Pow(end.Y - start.Y, 2));
            float push = Math.Clamp(dist * 0.28f, 36f, 120f);
            float dx = end.X - start.X, dy = end.Y - start.Y;
            float len = MathF.Max(1f, dist);
            float perpX = -dy / len, perpY = dx / len;
            // Jemné automatické prohnutí podle směrů kotev + ruční posun.
            float autoX = (n1.X + n2.X) * push * 0.5f;
            float autoY = (n1.Y + n2.Y) * push * 0.5f;
            if (MathF.Abs(autoX) < 4f && MathF.Abs(autoY) < 4f)
            {
                bool vertical = MathF.Abs(dy) > MathF.Abs(dx);
                autoX = vertical ? 48f : 0f;
                autoY = vertical ? 0f : -48f;
            }
            var ctrl = new SKPoint(
                (start.X + end.X) * 0.5f + autoX + perpX * bendOffset,
                (start.Y + end.Y) * 0.5f + autoY + perpY * bendOffset);
            var mid = QuadAt(start, ctrl, end, 0.5f);
            bool horizBend = MathF.Abs(dy) > MathF.Abs(dx);
            return new(ConnectorRoute.Curve, [start, end], ctrl, mid, mid, horizBend, ctrl, ctrl, rStart, rEnd);
        }

        // Lomené (ortogonální) vedení
        return BuildOrthogonal(fromBox.Bounds, toBox.Bounds, start, end, rStart, rEnd, bendOffset);
    }

    private static ConnectorPath BuildOrthogonal(
        SKRect fromRect, SKRect toRect,
        SKPoint start, SKPoint end,
        AnchorSide rStart, AnchorSide rEnd,
        float bendOffset)
    {
        var n1 = SideNormal(rStart);
        var n2 = SideNormal(rEnd);
        bool startVert = rStart is AnchorSide.Top or AnchorSide.Bottom;
        bool endVert = rEnd is AnchorSide.Top or AnchorSide.Bottom;
        var sOut = new SKPoint(start.X + n1.X * StubLength, start.Y + n1.Y * StubLength);
        var eOut = new SKPoint(end.X + n2.X * StubLength, end.Y + n2.Y * StubLength);

        var pts = new List<SKPoint> { start };
        SKPoint handle;
        bool horizontalBend;

        if (startVert && endVert)
        {
            // Svislý výstup i vstup: vodorovná sběrnice uprostřed (posun bendOffset ji posouvá nahoru/dolů).
            bool forward = (rStart == AnchorSide.Bottom && end.Y >= start.Y + 8f)
                || (rStart == AnchorSide.Top && end.Y <= start.Y - 8f);
            if (forward && rStart != rEnd)
            {
                if (MathF.Abs(start.X - end.X) < 1f && MathF.Abs(bendOffset) < 1f)
                {
                    pts.Add(end);
                    handle = new((start.X + end.X) * 0.5f, (start.Y + end.Y) * 0.5f);
                    horizontalBend = false;
                }
                else
                {
                    float midY = (start.Y + end.Y) * 0.5f + bendOffset;
                    pts.Add(new(start.X, midY));
                    pts.Add(new(end.X, midY));
                    pts.Add(end);
                    handle = new((start.X + end.X) * 0.5f, midY);
                    horizontalBend = false; // posunuje se svisle (Y)
                }
            }
            else
            {
                // Návratová nebo stejnostranná spojnice: obejde oba uzly po straně.
                float sideX = (bendOffset < 0
                    ? MathF.Min(fromRect.Left, toRect.Left) - StubLength - 18f
                    : MathF.Max(fromRect.Right, toRect.Right) + StubLength + 18f) + bendOffset;
                pts.Add(sOut);
                pts.Add(new(sideX, sOut.Y));
                pts.Add(new(sideX, eOut.Y));
                pts.Add(eOut);
                pts.Add(end);
                handle = new(sideX, (sOut.Y + eOut.Y) * 0.5f);
                horizontalBend = true; // posunuje se vodorovně (X)
            }
        }
        else if (!startVert && !endVert)
        {
            bool forward = (rStart == AnchorSide.Right && end.X >= start.X + 8f)
                || (rStart == AnchorSide.Left && end.X <= start.X - 8f);
            if (forward && rStart != rEnd)
            {
                if (MathF.Abs(start.Y - end.Y) < 1f && MathF.Abs(bendOffset) < 1f)
                {
                    pts.Add(end);
                    handle = new((start.X + end.X) * 0.5f, (start.Y + end.Y) * 0.5f);
                    horizontalBend = true;
                }
                else
                {
                    float midX = (start.X + end.X) * 0.5f + bendOffset;
                    pts.Add(new(midX, start.Y));
                    pts.Add(new(midX, end.Y));
                    pts.Add(end);
                    handle = new(midX, (start.Y + end.Y) * 0.5f);
                    horizontalBend = true;
                }
            }
            else
            {
                float sideY = (bendOffset > 0
                    ? MathF.Max(fromRect.Bottom, toRect.Bottom) + StubLength + 18f
                    : MathF.Min(fromRect.Top, toRect.Top) - StubLength - 18f) + bendOffset;
                pts.Add(sOut);
                pts.Add(new(sOut.X, sideY));
                pts.Add(new(eOut.X, sideY));
                pts.Add(eOut);
                pts.Add(end);
                handle = new((sOut.X + eOut.X) * 0.5f, sideY);
                horizontalBend = false;
            }
        }
        else
        {
            // Kolmý roh (např. z Top/Bottom na Left/Right — přesně jako návratová šipka v 1-proces.png!)
            if (startVert)
            {
                // Výstup svisle (např. z Top uzlu "Vyzvat zákazníka"), vstup vodorovně (např. Right na "Zapsat údaje").
                bool cleanCorner = (rStart == AnchorSide.Top ? end.Y < start.Y - 6f : end.Y > start.Y + 6f)
                    && (rEnd == AnchorSide.Right ? start.X > end.X + 6f : start.X < end.X - 6f);
                if (cleanCorner && MathF.Abs(bendOffset) < 1f)
                {
                    var corner = new SKPoint(start.X, end.Y);
                    pts.Add(corner);
                    pts.Add(end);
                    handle = corner;
                    horizontalBend = true;
                }
                else
                {
                    float turnX = start.X + bendOffset;
                    float turnY = end.Y;
                    if (MathF.Abs(bendOffset) >= 1f)
                    {
                        pts.Add(sOut);
                        pts.Add(new(turnX, sOut.Y));
                        pts.Add(new(turnX, turnY));
                        pts.Add(end);
                        handle = new(turnX, (sOut.Y + turnY) * 0.5f);
                        horizontalBend = true;
                    }
                    else
                    {
                        pts.Add(sOut);
                        pts.Add(new(eOut.X, sOut.Y));
                        pts.Add(eOut);
                        pts.Add(end);
                        handle = new((sOut.X + eOut.X) * 0.5f, sOut.Y);
                        horizontalBend = false;
                    }
                }
            }
            else
            {
                // Výstup vodorovně (Left/Right), vstup svisle (Top/Bottom)
                bool cleanCorner = (rStart == AnchorSide.Right ? end.X > start.X + 6f : end.X < start.X - 6f)
                    && (rEnd == AnchorSide.Top ? start.Y < end.Y - 6f : start.Y > end.Y + 6f);
                if (cleanCorner && MathF.Abs(bendOffset) < 1f)
                {
                    var corner = new SKPoint(end.X, start.Y);
                    pts.Add(corner);
                    pts.Add(end);
                    handle = corner;
                    horizontalBend = false;
                }
                else
                {
                    float turnY = start.Y + bendOffset;
                    if (MathF.Abs(bendOffset) >= 1f)
                    {
                        pts.Add(sOut);
                        pts.Add(new(sOut.X, turnY));
                        pts.Add(new(end.X, turnY));
                        pts.Add(end);
                        handle = new((sOut.X + end.X) * 0.5f, turnY);
                        horizontalBend = false;
                    }
                    else
                    {
                        pts.Add(sOut);
                        pts.Add(new(sOut.X, eOut.Y));
                        pts.Add(eOut);
                        pts.Add(end);
                        handle = new(sOut.X, (sOut.Y + eOut.Y) * 0.5f);
                        horizontalBend = true;
                    }
                }
            }
        }

        // Odstranit případné nulové / duplicitní body
        var clean = SimplifyPolyline(pts);
        var mid = PolylineMidpoint(clean);
        var startFrom = clean.Length >= 2 ? clean[1] : end;
        var endFrom = clean.Length >= 2 ? clean[^2] : start;
        return new(ConnectorRoute.Orthogonal, clean, mid, mid, handle, horizontalBend, startFrom, endFrom, rStart, rEnd);
    }

    private static SKPoint[] SimplifyPolyline(List<SKPoint> pts)
    {
        var result = new List<SKPoint>(pts.Count);
        foreach (var p in pts)
        {
            if (result.Count == 0 || MathF.Abs(result[^1].X - p.X) > 0.5f || MathF.Abs(result[^1].Y - p.Y) > 0.5f)
                result.Add(p);
        }
        return result.Count >= 2 ? [.. result] : [pts[0], pts[^1]];
    }

    public static SKPoint PolylineMidpoint(SKPoint[] pts)
    {
        if (pts.Length < 2) return pts.Length == 1 ? pts[0] : default;
        float total = 0f;
        for (int i = 1; i < pts.Length; i++)
            total += Dist(pts[i - 1], pts[i]);
        if (total < 1e-4f) return pts[0];
        float half = total * 0.5f, acc = 0f;
        for (int i = 1; i < pts.Length; i++)
        {
            float seg = Dist(pts[i - 1], pts[i]);
            if (acc + seg >= half && seg > 1e-4f)
            {
                float t = (half - acc) / seg;
                return new(pts[i - 1].X + (pts[i].X - pts[i - 1].X) * t, pts[i - 1].Y + (pts[i].Y - pts[i - 1].Y) * t);
            }
            acc += seg;
        }
        return pts[^1];
    }

    public static void BuildSkPath(SKPath path, ConnectorPath conn)
    {
        if (conn.Points.Length < 2) return;
        if (conn.Route == ConnectorRoute.Curve)
        {
            path.MoveTo(conn.Points[0]);
            path.QuadTo(conn.Control.X, conn.Control.Y, conn.Points[^1].X, conn.Points[^1].Y);
            return;
        }
        if (conn.Route == ConnectorRoute.Straight || conn.Points.Length == 2)
        {
            path.MoveTo(conn.Points[0]);
            path.LineTo(conn.Points[^1]);
            return;
        }
        // Lomená čára se zaoblenými rohy
        var pts = conn.Points;
        path.MoveTo(pts[0]);
        for (int i = 1; i < pts.Length - 1; i++)
        {
            var prev = pts[i - 1];
            var cur = pts[i];
            var next = pts[i + 1];
            float d1 = Dist(prev, cur), d2 = Dist(cur, next);
            float r = MathF.Min(CornerRadius, MathF.Min(d1, d2) * 0.45f);
            if (r >= 1.5f)
            {
                var pIn = Lerp(cur, prev, r / d1);
                var pOut = Lerp(cur, next, r / d2);
                path.LineTo(pIn);
                path.QuadTo(cur, pOut);
            }
            else path.LineTo(cur);
        }
        path.LineTo(pts[^1]);
    }

    public static bool HitTest(ConnectorPath conn, SKPoint point, float tolerance)
    {
        float maxDistSq = tolerance * tolerance;
        if (conn.Route == ConnectorRoute.Curve && conn.Points.Length >= 2)
        {
            var p0 = conn.Points[0];
            var p1 = conn.Control;
            var p2 = conn.Points[^1];
            var prev = p0;
            const int steps = 20;
            for (int i = 1; i <= steps; i++)
            {
                var cur = QuadAt(p0, p1, p2, i / (float)steps);
                if (DistSqToSegment(point, prev, cur) <= maxDistSq) return true;
                prev = cur;
            }
            return false;
        }
        for (int i = 1; i < conn.Points.Length; i++)
        {
            if (DistSqToSegment(point, conn.Points[i - 1], conn.Points[i]) <= maxDistSq) return true;
        }
        return false;
    }

    public static SKPoint QuadAt(SKPoint p0, SKPoint p1, SKPoint p2, float t)
    {
        float u = 1f - t;
        return new(
            u * u * p0.X + 2f * u * t * p1.X + t * t * p2.X,
            u * u * p0.Y + 2f * u * t * p1.Y + t * t * p2.Y);
    }

    private static float Dist(SKPoint a, SKPoint b) => MathF.Sqrt(MathF.Pow(b.X - a.X, 2) + MathF.Pow(b.Y - a.Y, 2));
    private static SKPoint Lerp(SKPoint a, SKPoint b, float t) => new(a.X + (b.X - a.X) * t, a.Y + (b.Y - a.Y) * t);

    internal static float DistSqToSegment(SKPoint p, SKPoint a, SKPoint b)
    {
        float dx = b.X - a.X, dy = b.Y - a.Y;
        float lenSq = dx * dx + dy * dy;
        float t = lenSq < 1e-6f ? 0f : Math.Clamp(((p.X - a.X) * dx + (p.Y - a.Y) * dy) / lenSq, 0f, 1f);
        float px = a.X + t * dx - p.X, py = a.Y + t * dy - p.Y;
        return px * px + py * py;
    }
}
