using SkiaSharp;

namespace RadimHub.Mastermind;

internal sealed record ConnectorDragPreview(SKPoint StartWorld, SKPoint CurrentWorld);

internal sealed record EditorOverlay(
    HashSet<Guid> Selection,
    Guid? PrimaryNode,
    Guid? HoveredNode,
    Guid? DropTargetNode,
    Relation? SelectedRelation,
    Relation? HoveredRelation,
    bool ShowGrid,
    SKRect VisibleWorldBounds,
    Guid? SelectedIncomingNode = null,
    Guid? HoveredIncomingNode = null,
    ConnectorDragPreview? ConnectorDrag = null,
    bool ShowEdgeDots = false,
    HashSet<Guid>? DimmedNodes = null,
    Guid? HoveredLinkNode = null);

internal static partial class Renderer
{
    private static SKColor ColorOf(int rgb, int opacity = 100) =>
        new((uint)rgb | ((uint)(255 * opacity / 100) << 24));

    internal static bool IsDarkColor(int rgb)
    {
        int r = (rgb >> 16) & 0xff, g = (rgb >> 8) & 0xff, b = rgb & 0xff;
        return (0.299 * r + 0.587 * g + 0.114 * b) < 128;
    }

    private static double RelativeLuminance(int rgb)
    {
        static double Channel(int c)
        {
            double s = c / 255.0;
            return s <= 0.03928 ? s / 12.92 : Math.Pow((s + 0.055) / 1.055, 2.4);
        }
        return 0.2126 * Channel((rgb >> 16) & 0xff)
            + 0.7152 * Channel((rgb >> 8) & 0xff)
            + 0.0722 * Channel(rgb & 0xff);
    }

    private static double ContrastRatio(int a, int b)
    {
        double la = RelativeLuminance(a), lb = RelativeLuminance(b);
        return (Math.Max(la, lb) + 0.05) / (Math.Min(la, lb) + 0.05);
    }

    internal static int LegibleOn(int fgRgb, int bgRgb, double minRatio = 4.5)
    {
        if (ContrastRatio(fgRgb, bgRgb) >= minRatio) return fgRgb;
        int target = IsDarkColor(bgRgb) ? 0xffffff : 0x111827;
        int fr = (fgRgb >> 16) & 0xff, fg = (fgRgb >> 8) & 0xff, fb = fgRgb & 0xff;
        int tr = (target >> 16) & 0xff, tg = (target >> 8) & 0xff, tb = target & 0xff;
        for (int step = 1; step <= 16; step++)
        {
            double t = step / 16.0;
            int mixed = ((int)Math.Round(fr + (tr - fr) * t) << 16)
                | ((int)Math.Round(fg + (tg - fg) * t) << 8)
                | (int)Math.Round(fb + (tb - fb) * t);
            if (ContrastRatio(mixed, bgRgb) >= minRatio) return mixed;
        }
        return target;
    }

    public static void Draw(SKCanvas canvas, Map map, Geometry scene, HashSet<Guid> selection, float scale,
        EditorOverlay? overlay = null)
    {
        canvas.Clear(ColorOf(map.Background));
        if (overlay is { ShowGrid: true })
            DrawDotGrid(canvas, map.Background, overlay.VisibleWorldBounds, scale);

        using var paint = new SKPaint { IsAntialias = true, StrokeCap = SKStrokeCap.Round, StrokeJoin = SKStrokeJoin.Round };
        foreach (var visual in scene.GraphicVisuals.Values.Where(v => v.Object.Kind == GraphicKind.Boundary))
            DrawGraphicFill(canvas, visual, paint);

        // Karty kvadrantů a popisky os Matice 2x2 (SWOT / Priority)
        if (scene.MatrixQuadrants.Count > 0)
        {
            bool darkBg = IsDarkColor(map.Background);
            foreach (var q in scene.MatrixQuadrants)
            {
                bool isDrop = overlay?.DropTargetNode == q.HeaderNodeId;
                paint.Style = SKPaintStyle.Fill;
                paint.PathEffect = null;
                paint.Color = ColorOf(q.AccentRgb, isDrop ? (darkBg ? 26 : 16) : (darkBg ? 14 : 8));
                canvas.DrawRoundRect(q.CardBounds, 12f, 12f, paint);

                paint.Style = SKPaintStyle.Stroke;
                paint.Color = isDrop ? ColorOf(0x16a085) : ColorOf(q.AccentRgb, darkBg ? 65 : 48);
                paint.StrokeWidth = isDrop ? 2.4f : 1.5f;
                canvas.DrawRoundRect(q.CardBounds, 12f, 12f, paint);
            }
        }
        if (scene.MatrixAxes.Count > 0)
        {
            bool darkBg = IsDarkColor(map.Background);
            using var axisFont = new SKFont(Box.TypefaceFor("Segoe UI", bold: true), 13f) { Subpixel = true, LinearMetrics = true };
            paint.Style = SKPaintStyle.Fill;
            paint.Color = ColorOf(LegibleOn(darkBg ? 0x94a3b8 : 0x475569, map.Background, 4.0));
            foreach (var ax in scene.MatrixAxes)
            {
                if (ax.Vertical)
                {
                    canvas.Save();
                    canvas.Translate(ax.Anchor.X, ax.Anchor.Y);
                    canvas.RotateDegrees(-90f);
                    float ty = -(axisFont.Metrics.Ascent + axisFont.Metrics.Descent) * 0.5f;
                    canvas.DrawText(ax.Text, 0f, ty, SKTextAlign.Center, axisFont, paint);
                    canvas.Restore();
                }
                else
                {
                    float ty = ax.Anchor.Y - (axisFont.Metrics.Ascent + axisFont.Metrics.Descent) * 0.5f;
                    canvas.DrawText(ax.Text, ax.Anchor.X, ty, SKTextAlign.Center, axisFont, paint);
                }
            }
        }

        // Obloukové směrové šipky Cyklu (po směru hodin)
        if (scene.CycleArcs.Count > 0)
        {
            foreach (var arc in scene.CycleArcs)
            {
                var oval = new SKRect(arc.Center.X - arc.Radius, arc.Center.Y - arc.Radius,
                    arc.Center.X + arc.Radius, arc.Center.Y + arc.Radius);
                using var arcPath = new SKPath();
                arcPath.AddArc(oval, arc.StartAngleRad * 180f / MathF.PI, arc.SweepAngleRad * 180f / MathF.PI);
                var arcColor = ColorOf(LegibleOn(arc.ColorRgb, map.Background, 3.0));
                paint.Style = SKPaintStyle.Stroke;
                paint.PathEffect = null;
                paint.Color = arcColor;
                paint.StrokeWidth = 3f;
                canvas.DrawPath(arcPath, paint);

                float endAng = arc.StartAngleRad + arc.SweepAngleRad;
                var tip = new SKPoint(arc.Center.X + MathF.Cos(endAng) * arc.Radius, arc.Center.Y + MathF.Sin(endAng) * arc.Radius);
                float prevAng = endAng - MathF.Min(0.12f, arc.SweepAngleRad * 0.5f);
                var fromPt = new SKPoint(arc.Center.X + MathF.Cos(prevAng) * arc.Radius, arc.Center.Y + MathF.Sin(prevAng) * arc.Radius);
                DrawRelationArrow(canvas, paint, fromPt, tip, arcColor, 11f, 3f);
            }
        }

        // Vennův diagram: průsvitné překrývající se barevné kruhy pod kartami
        if (scene.VennCircles.Count > 0)
        {
            bool darkBg = IsDarkColor(map.Background);
            foreach (var vc in scene.VennCircles)
            {
                paint.Style = SKPaintStyle.Fill;
                paint.PathEffect = null;
                paint.Color = ColorOf(vc.AccentRgb, darkBg ? 26 : 18);
                canvas.DrawCircle(vc.Center, vc.Radius, paint);
            }
            foreach (var vc in scene.VennCircles)
            {
                paint.Style = SKPaintStyle.Stroke;
                paint.PathEffect = null;
                paint.Color = ColorOf(LegibleOn(vc.AccentRgb, map.Background, 3.0), darkBg ? 88 : 80);
                paint.StrokeWidth = 2.2f;
                canvas.DrawCircle(vc.Center, vc.Radius, paint);
            }
        }

        // Soustředné kruhy: barevná mezikruží (EvenOdd) od vnějšího k vnitřnímu
        if (scene.ConcentricRings.Count > 0)
        {
            bool darkBg = IsDarkColor(map.Background);
            for (int i = scene.ConcentricRings.Count - 1; i >= 0; i--)
            {
                var cr = scene.ConcentricRings[i];
                using var band = new SKPath { FillType = SKPathFillType.EvenOdd };
                band.AddCircle(cr.Center.X, cr.Center.Y, cr.OuterRadius);
                if (cr.InnerRadius > 0.5f)
                    band.AddCircle(cr.Center.X, cr.Center.Y, cr.InnerRadius);
                paint.Style = SKPaintStyle.Fill;
                paint.PathEffect = null;
                paint.Color = ColorOf(cr.AccentRgb, darkBg ? 22 : 13);
                canvas.DrawPath(band, paint);

                paint.Style = SKPaintStyle.Stroke;
                paint.Color = ColorOf(LegibleOn(cr.AccentRgb, map.Background, 2.8), darkBg ? 74 : 62);
                paint.StrokeWidth = 1.8f;
                canvas.DrawCircle(cr.Center, cr.OuterRadius, paint);
            }
            // Jemný vnitřní kruh kolem jádra
            var innerMost = scene.ConcentricRings[0];
            if (innerMost.InnerRadius > 0.5f)
            {
                paint.Style = SKPaintStyle.Stroke;
                paint.Color = ColorOf(LegibleOn(innerMost.AccentRgb, map.Background, 2.5), darkBg ? 60 : 50);
                paint.StrokeWidth = 1.4f;
                canvas.DrawCircle(innerMost.Center, innerMost.InnerRadius, paint);
            }
        }

        // Koláčový graf: barevné výseče + radiální vodicí čáry
        if (scene.PieSlices.Count > 0)
        {
            var pieSel = overlay?.Selection ?? selection;
            foreach (var slice in scene.PieSlices)
            {
                bool isSliceSel = pieSel.Contains(slice.SliceNodeId);
                bool isSliceHover = overlay?.HoveredNode == slice.SliceNodeId;
                float explode = isSliceSel ? 7f : isSliceHover ? 3.5f : 0f;
                float midRad = (slice.StartAngleDeg + slice.SweepAngleDeg * 0.5f) * MathF.PI / 180f;
                var c = explode > 0f
                    ? new SKPoint(slice.Center.X + MathF.Cos(midRad) * explode, slice.Center.Y + MathF.Sin(midRad) * explode)
                    : slice.Center;
                var oval = new SKRect(c.X - slice.Radius, c.Y - slice.Radius, c.X + slice.Radius, c.Y + slice.Radius);

                using var wedge = new SKPath();
                if (slice.SweepAngleDeg >= 359.95f)
                {
                    wedge.AddOval(oval);
                }
                else
                {
                    wedge.MoveTo(c);
                    wedge.ArcTo(oval, slice.StartAngleDeg, slice.SweepAngleDeg, false);
                    wedge.Close();
                }

                paint.Style = SKPaintStyle.Fill;
                paint.PathEffect = null;
                paint.Color = ColorOf(slice.FillRgb);
                canvas.DrawPath(wedge, paint);

                // Čistá spára mezi výsečemi v barvě pozadí (nebo modrý rámeček při výběru)
                paint.Style = SKPaintStyle.Stroke;
                paint.StrokeWidth = isSliceSel ? 2.6f : 2f;
                paint.Color = isSliceSel ? ColorOf(0x2f6feb) : ColorOf(map.Background);
                canvas.DrawPath(wedge, paint);

                // Vnitřní procentní popisek u dostatečně velkých výsečí
                if (slice.SweepAngleDeg >= 22f)
                {
                    float labelR = slice.SweepAngleDeg >= 359.95f ? 0f : slice.Radius * 0.62f;
                    var lp = new SKPoint(c.X + MathF.Cos(midRad) * labelR, c.Y + MathF.Sin(midRad) * labelR);
                    using var pctFont = new SKFont(Box.TypefaceFor("Segoe UI", bold: true), 13.5f) { Subpixel = true, LinearMetrics = true };
                    paint.Style = SKPaintStyle.Fill;
                    paint.Color = ColorOf(LegibleOn(IsDarkColor(slice.FillRgb) ? 0xffffff : 0x0f172a, slice.FillRgb, 4.5));
                    float ty = lp.Y - (pctFont.Metrics.Ascent + pctFont.Metrics.Descent) * 0.5f;
                    canvas.DrawText(slice.PercentLabel, lp.X, ty, SKTextAlign.Center, pctFont, paint);
                }
            }

            // Vodicí čáry od obvodu koláče k popisným boxům
            foreach (var leader in scene.PieLeaders)
            {
                bool isSel = pieSel.Contains(leader.SliceNodeId);
                paint.Style = SKPaintStyle.Stroke;
                paint.PathEffect = null;
                paint.Color = isSel ? ColorOf(0x2f6feb) : ColorOf(LegibleOn(leader.ColorRgb, map.Background, 3.0), 82);
                paint.StrokeWidth = isSel ? 2.2f : 1.6f;
                using var lp = new SKPath();
                lp.MoveTo(leader.EdgePoint);
                lp.LineTo(leader.ElbowPoint);
                lp.LineTo(leader.BoxAnchor);
                canvas.DrawPath(lp, paint);

                paint.Style = SKPaintStyle.Fill;
                canvas.DrawCircle(leader.EdgePoint, 3.2f, paint);
            }
        }

        // Rodokmen: partnerské spojnice a generační větvení
        if (scene.FamilyBridges.Count > 0 || scene.FamilyBranches.Count > 0)
        {
            foreach (var bridge in scene.FamilyBridges)
            {
                var c = ColorOf(LegibleOn(bridge.ColorRgb, map.Background, 2.8));
                paint.Style = SKPaintStyle.Stroke;
                paint.PathEffect = null;
                paint.Color = c;
                paint.StrokeWidth = 2.4f;
                canvas.DrawLine(bridge.Left, bridge.Right, paint);

                // Malý dekorativní bod ve středu partnerské spojnice
                var mid = new SKPoint((bridge.Left.X + bridge.Right.X) * 0.5f, (bridge.Left.Y + bridge.Right.Y) * 0.5f);
                paint.Style = SKPaintStyle.Fill;
                paint.Color = ColorOf(map.Background);
                canvas.DrawCircle(mid, 4f, paint);
                paint.Style = SKPaintStyle.Stroke;
                paint.Color = c;
                paint.StrokeWidth = 2f;
                canvas.DrawCircle(mid, 4f, paint);
            }
            foreach (var br in scene.FamilyBranches)
            {
                if (br.ChildTops.Length == 0) continue;
                var c = ColorOf(LegibleOn(br.ColorRgb, map.Background, 2.8));
                paint.Style = SKPaintStyle.Stroke;
                paint.PathEffect = null;
                paint.Color = c;
                paint.StrokeWidth = 2.2f;

                // Svislý kmen ze středu páru na sběrnici BusY
                canvas.DrawLine(br.StemTop.X, br.StemTop.Y, br.StemTop.X, br.BusY, paint);

                float minX = MathF.Min(br.StemTop.X, br.ChildTops.Min(pt => pt.X));
                float maxX = MathF.Max(br.StemTop.X, br.ChildTops.Max(pt => pt.X));
                if (maxX - minX > 1f)
                    canvas.DrawLine(minX, br.BusY, maxX, br.BusY, paint);

                foreach (var ct in br.ChildTops)
                    canvas.DrawLine(ct.X, br.BusY, ct.X, ct.Y, paint);
            }
        }

        if (scene.Rings.Count > 0)
        {
            paint.Style = SKPaintStyle.Stroke;
            paint.Color = IsDarkColor(map.Background) ? new SKColor(0xd0, 0xde, 0xf5, 34) : new SKColor(0x4b, 0x5f, 0x80, 32);
            paint.StrokeWidth = 1.2f;
            using var ringDash = SKPathEffect.CreateDash([4, 6], 0);
            paint.PathEffect = ringDash;
            foreach (var ring in scene.Rings)
                DrawOutline(canvas, paint, path => path.AddCircle(ring.Center.X, ring.Center.Y, ring.Radius));
            paint.PathEffect = null;
        }

        foreach (var spine in scene.Spines)
        {
            paint.Style = SKPaintStyle.Stroke;
            paint.PathEffect = null;
            paint.Color = ColorOf(spine.Color);
            paint.StrokeWidth = spine.Thickness;
            canvas.DrawLine(spine.Start, spine.End, paint);
            if (spine.ArrowHead)
                DrawRelationArrow(canvas, paint, spine.Start, spine.End, paint.Color, Math.Max(10f, spine.Thickness * 3.2f), spine.Thickness);
        }

        // Precompute shared bus coordinate per parent (and side in Mind/Tree) for crisp aligned connectors.
        var childrenByParent = scene.Boxes.Values.Where(b => b.Node.ParentId.HasValue)
            .ToLookup(b => b.Node.ParentId!.Value);
        var orgBusY = new Dictionary<Guid, float>();
        var horizBusX = new Dictionary<(Guid Parent, int Side), float>();
        if (map.Layout == Structure.Organization)
        {
            foreach (var group in childrenByParent)
            {
                if (!scene.Boxes.TryGetValue(group.Key, out var parent)) continue;
                float minChildTop = group.Min(c => c.Bounds.Top);
                float span = minChildTop - parent.Bounds.Bottom;
                orgBusY[group.Key] = span > 12f
                    ? parent.Bounds.Bottom + span * 0.5f
                    : parent.Bounds.Bottom + Geometry.VerticalGap * 0.45f;
            }
        }
        else if (map.Layout is Structure.Mind or Structure.Tree)
        {
            foreach (var group in childrenByParent)
            {
                if (!scene.Boxes.TryGetValue(group.Key, out var parent)) continue;
                foreach (int side in new[] { -1, 1 })
                {
                    var sideKids = group.Where(c => (c.Center.X >= parent.Center.X ? 1 : -1) == side).ToArray();
                    if (sideKids.Length == 0) continue;
                    if (side > 0)
                    {
                        float minLeft = sideKids.Min(c => c.Bounds.Left);
                        float span = minLeft - parent.Bounds.Right;
                        horizBusX[(group.Key, 1)] = span > 12f
                            ? parent.Bounds.Right + span * 0.5f
                            : parent.Bounds.Right + Geometry.HorizontalGap * 0.45f;
                    }
                    else
                    {
                        float maxRight = sideKids.Max(c => c.Bounds.Right);
                        float span = parent.Bounds.Left - maxRight;
                        horizBusX[(group.Key, -1)] = span > 12f
                            ? parent.Bounds.Left - span * 0.5f
                            : parent.Bounds.Left - Geometry.HorizontalGap * 0.45f;
                    }
                }
            }
        }

        foreach (var b in scene.Boxes.Values)
        {
            if (b.Node.ParentId is not Guid id) continue;
            if (scene.ProcessEdges.ContainsKey(b.Node.Id)) continue;
            if (scene.MatrixSuppressedParentEdges.Contains(b.Node.Id)) continue;
            if (scene.CycleSuppressedParentEdges.Contains(b.Node.Id)) continue;
            if (scene.FamilySuppressedParentEdges.Contains(b.Node.Id)) continue;
            if (scene.VennSuppressedParentEdges.Contains(b.Node.Id)) continue;
            if (scene.ConcentricSuppressedParentEdges.Contains(b.Node.Id)) continue;
            if (scene.PieSuppressedParentEdges.Contains(b.Node.Id)) continue;
            var a = scene.Boxes[id];
            var style = b.ResolvedStyle;
            paint.Style = SKPaintStyle.Stroke;
            paint.Color = ColorOf(style.Line);
            paint.StrokeWidth = style.Thickness;
            using var path = new SKPath();
            if (scene.Edges.TryGetValue(b.Node.Id, out var customEdge))
            {
                if (customEdge.Hanging)
                {
                    float spineX = a.Bounds.Left + MathF.Min(Geometry.HangingIndent * 0.45f, a.Bounds.Width * 0.35f);
                    var fromHang = new SKPoint(spineX, a.Bounds.Bottom);
                    var toHang = new SKPoint(b.Bounds.Left, b.Center.Y);
                    path.MoveTo(fromHang);
                    float dy = toHang.Y - fromHang.Y;
                    float dx = toHang.X - fromHang.X;
                    float r = MathF.Min(7f, MathF.Min(MathF.Abs(dx), MathF.Abs(dy)));
                    if (r >= 1.5f && dy > 0 && dx > 0)
                    {
                        path.LineTo(spineX, toHang.Y - r);
                        path.QuadTo(spineX, toHang.Y, spineX + r, toHang.Y);
                        path.LineTo(toHang);
                    }
                    else
                    {
                        path.LineTo(spineX, toHang.Y);
                        path.LineTo(toHang);
                    }
                    canvas.DrawPath(path, paint);
                    continue;
                }
                path.MoveTo(customEdge.From);
                if (customEdge.Straight || style.Link == Link.Line)
                {
                    path.LineTo(customEdge.To);
                }
                else if (style.Link == Link.Elbow)
                {
                    DrawRoundedElbow(path, customEdge.From, customEdge.To, customEdge.BusCoord, customEdge.Vertical);
                }
                else if (customEdge.Vertical)
                {
                    float dy = customEdge.To.Y - customEdge.From.Y;
                    path.CubicTo(
                        new SKPoint(customEdge.From.X, customEdge.From.Y + dy * 0.55f),
                        new SKPoint(customEdge.To.X, customEdge.To.Y - dy * 0.55f),
                        customEdge.To);
                }
                else
                {
                    path.CubicTo(
                        new SKPoint(customEdge.BusCoord, customEdge.From.Y),
                        new SKPoint(customEdge.BusCoord, customEdge.To.Y),
                        customEdge.To);
                }
                canvas.DrawPath(path, paint);
                continue;
            }
            if (scene.Hanging.Contains(b.Node.Id))
            {
                // Clean left-spined vertical org-list connector from parent bottom-left into child left center.
                float spineX = a.Bounds.Left + MathF.Min(Geometry.HangingIndent * 0.45f, a.Bounds.Width * 0.35f);
                var fromHang = new SKPoint(spineX, a.Bounds.Bottom);
                var toHang = new SKPoint(b.Bounds.Left, b.Center.Y);
                path.MoveTo(fromHang);
                float dy = toHang.Y - fromHang.Y;
                float dx = toHang.X - fromHang.X;
                float r = MathF.Min(7f, MathF.Min(MathF.Abs(dx), MathF.Abs(dy)));
                if (r >= 1.5f && dy > 0 && dx > 0)
                {
                    path.LineTo(spineX, toHang.Y - r);
                    path.QuadTo(spineX, toHang.Y, spineX + r, toHang.Y);
                    path.LineTo(toHang);
                }
                else
                {
                    path.LineTo(spineX, toHang.Y);
                    path.LineTo(toHang);
                }
                canvas.DrawPath(path, paint);
                continue;
            }
            bool vertical = map.Layout == Structure.Organization || StructureRules.UsesManualPositions(map.Layout) &&
                Math.Abs(a.Center.Y - b.Center.Y) > Math.Abs(a.Center.X - b.Center.X);
            var from = Geometry.Anchor(a, b, vertical);
            var to = Geometry.Anchor(b, a, vertical);
            float busCoord = vertical
                ? (orgBusY.TryGetValue(id, out float by) ? by : (from.Y + to.Y) / 2f)
                : (horizBusX.TryGetValue((id, b.Center.X >= a.Center.X ? 1 : -1), out float bx) ? bx : (from.X + to.X) / 2f);
            path.MoveTo(from);
            if (style.Link == Link.Curve)
            {
                if (vertical)
                {
                    // Vertical departure and arrival prevent wide org branches from bunching under the root.
                    float dy = to.Y - from.Y;
                    var c1 = new SKPoint(from.X, from.Y + dy * 0.62f);
                    var c2 = new SKPoint(to.X, to.Y - dy * 0.62f);
                    path.CubicTo(c1, c2, to);
                }
                else
                {
                    path.CubicTo(new SKPoint(busCoord, from.Y), new SKPoint(busCoord, to.Y), to);
                }
            }
            else if (style.Link == Link.Elbow)
            {
                DrawRoundedElbow(path, from, to, busCoord, vertical);
            }
            else
            {
                path.LineTo(to);
            }
            canvas.DrawPath(path, paint);
        }

        foreach (var pedge in scene.ProcessEdges.Values)
        {
            var conn = pedge.Path;
            if (conn.Points.Length < 2) continue;
            var p = conn.Points[0];
            var q = conn.Points[^1];
            bool isSelected = overlay?.SelectedIncomingNode == pedge.ChildId;
            bool isHovered = overlay?.HoveredIncomingNode == pedge.ChildId;
            using var path = new SKPath();
            ConnectorGeometry.BuildSkPath(path, conn);

            if (isSelected)
            {
                paint.Style = SKPaintStyle.Stroke;
                paint.PathEffect = null;
                paint.Color = new SKColor(0x39, 0x77, 0xf2, 80);
                paint.StrokeWidth = 7f / Math.Max(.4f, scale);
                canvas.DrawPath(path, paint);
            }
            paint.Style = SKPaintStyle.Stroke;
            paint.Color = isSelected ? ColorOf(0x3977f2) : isHovered ? ColorOf(0x2563eb) : ColorOf(LegibleOn(pedge.Color, map.Background, 3.0));
            paint.StrokeWidth = pedge.Thickness;
            using var edgeDash = pedge.Stroke == Stroke.Solid ? null : SKPathEffect.CreateDash(pedge.Stroke == Stroke.Dashed ? [6, 6] : [1, 5], 0);
            paint.PathEffect = edgeDash;
            canvas.DrawPath(path, paint);
            paint.PathEffect = null;

            float arrowSize = Math.Max(7f, 5f + pedge.Thickness * 1.5f) + (isSelected ? 2f : 0f);
            float arrowWidth = Math.Max(2f, pedge.Thickness);
            if (pedge.Arrows is ArrowEnds.End or ArrowEnds.Both) DrawRelationArrow(canvas, paint, conn.EndTangentFrom, q, paint.Color, arrowSize, arrowWidth);
            if (pedge.Arrows is ArrowEnds.Start or ArrowEnds.Both) DrawRelationArrow(canvas, paint, conn.StartTangentFrom, p, paint.Color, arrowSize, arrowWidth);

            if (isSelected)
            {
                paint.Style = SKPaintStyle.Fill;
                paint.Color = ColorOf(0x3977f2);
                float dot = 4.5f / Math.Max(.5f, scale);
                canvas.DrawCircle(p, dot, paint);
                canvas.DrawCircle(q, dot, paint);
                float handleR = 5.5f / Math.Max(.5f, scale);
                paint.Style = SKPaintStyle.Fill;
                paint.Color = SKColors.White;
                canvas.DrawCircle(conn.BendHandle, handleR, paint);
                paint.Style = SKPaintStyle.Stroke;
                paint.Color = ColorOf(0x3977f2);
                paint.StrokeWidth = 2f / Math.Max(.5f, scale);
                canvas.DrawCircle(conn.BendHandle, handleR, paint);
            }
        }

        foreach (var edge in map.Relations)
        {
            if (!scene.TryRelationPath(edge, out var conn) || conn.Points.Length < 2) continue;
            var p = conn.Points[0];
            var q = conn.Points[^1];
            bool isSelected = overlay?.SelectedRelation == edge;
            bool isHovered = overlay?.HoveredRelation == edge;
            using var curve = new SKPath();
            ConnectorGeometry.BuildSkPath(curve, conn);

            if (isSelected)
            {
                paint.Style = SKPaintStyle.Stroke;
                paint.PathEffect = null;
                paint.Color = new SKColor(0x39, 0x77, 0xf2, 80);
                paint.StrokeWidth = 7f / Math.Max(.4f, scale);
                canvas.DrawPath(curve, paint);
            }
            paint.Style = SKPaintStyle.Stroke;
            paint.Color = isSelected ? ColorOf(0x3977f2) : isHovered ? ColorOf(0xd64b8a) : ColorOf(LegibleOn(edge.Color, map.Background, 3.0));
            paint.StrokeWidth = edge.Thickness;
            using var relationDash = edge.Stroke == Stroke.Solid ? null : SKPathEffect.CreateDash(edge.Stroke == Stroke.Dashed ? [6, 6] : [1, 5], 0);
            paint.PathEffect = relationDash;
            canvas.DrawPath(curve, paint);
            paint.PathEffect = null;

            // Subtle directional arrowhead at target endpoint
            float arrowSize = Math.Max(7f, 5f + edge.Thickness * 1.5f) + (isSelected ? 2f : 0f);
            float arrowWidth = Math.Max(2f, edge.Thickness);
            if (edge.Arrows is ArrowEnds.End or ArrowEnds.Both) DrawRelationArrow(canvas, paint, conn.EndTangentFrom, q, paint.Color, arrowSize, arrowWidth);
            if (edge.Arrows is ArrowEnds.Start or ArrowEnds.Both) DrawRelationArrow(canvas, paint, conn.StartTangentFrom, p, paint.Color, arrowSize, arrowWidth);

            if (isSelected)
            {
                paint.Style = SKPaintStyle.Fill;
                paint.Color = ColorOf(0x3977f2);
                float dot = 4.5f / Math.Max(.5f, scale);
                canvas.DrawCircle(p, dot, paint);
                canvas.DrawCircle(q, dot, paint);
                // Uchyt pro ruční posun ohybu spojnice
                float handleR = 5.5f / Math.Max(.5f, scale);
                paint.Style = SKPaintStyle.Fill;
                paint.Color = SKColors.White;
                canvas.DrawCircle(conn.BendHandle, handleR, paint);
                paint.Style = SKPaintStyle.Stroke;
                paint.Color = ColorOf(0x3977f2);
                paint.StrokeWidth = 2f / Math.Max(.5f, scale);
                canvas.DrawCircle(conn.BendHandle, handleR, paint);
            }
        }
        paint.PathEffect = null;

        foreach (var visual in scene.GraphicVisuals.Values.Where(v => v.Object.Kind == GraphicKind.Boundary))
            DrawGraphicOutline(canvas, visual, paint);

        var activeSelection = overlay?.Selection ?? selection;
        foreach (var box in scene.Boxes.Values)
        {
            var n = box.Node;
            var s = box.ResolvedStyle;
            var r = box.Bounds;
            bool dimmed = overlay?.DimmedNodes != null && overlay.DimmedNodes.Contains(n.Id);
            int dimLayer = -1;
            if (dimmed)
            {
                using var layerPaint = new SKPaint { Color = new SKColor(255, 255, 255, 62) };
                dimLayer = canvas.SaveLayer(layerPaint);
            }
            void ShapeAt(SKRect rect) => NodeShapes.Draw(canvas, s.Shape, rect, box.Radius, paint);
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
            if (s.Shape == Shape.Database)
            {
                paint.Style = SKPaintStyle.Stroke;
                paint.StrokeWidth = MathF.Max(1f, s.Weight);
                paint.Color = s.Weight > 0 ? ColorOf(s.Border) : ColorOf(LegibleOn(s.Ink, s.Fill, 2.5), 45);
                NodeShapes.DrawInteriorDetail(canvas, s.Shape, r, paint);
            }

            bool isSelected = activeSelection.Contains(n.Id);
            bool isHovered = overlay?.HoveredNode == n.Id;
            bool isDropTarget = overlay?.DropTargetNode == n.Id;

            if (isDropTarget)
            {
                float pad = 6f / Math.Max(.35f, scale) + s.Weight / 2f;
                paint.Style = SKPaintStyle.Fill;
                paint.Color = new SKColor(0x28, 0xa8, 0x8a, 46);
                ShapeAt(SKRect.Inflate(r, pad, pad));
                paint.Style = SKPaintStyle.Stroke;
                using var targetDash = SKPathEffect.CreateDash([6f / Math.Max(.4f, scale), 4f / Math.Max(.4f, scale)], 0);
                paint.PathEffect = targetDash;
                paint.Color = ColorOf(0x16a085);
                paint.StrokeWidth = 2.2f / Math.Max(.4f, scale);
                ShapeAt(SKRect.Inflate(r, pad, pad));
                paint.PathEffect = null;
            }
            else if (isSelected)
            {
                float inv = 1f / Math.Max(.3f, scale);
                float pad = 4f * inv + s.Weight / 2f;
                bool isPrimary = overlay?.PrimaryNode == n.Id || activeSelection.Count == 1;
                paint.Style = SKPaintStyle.Stroke;
                paint.Color = new SKColor(0x39, 0x77, 0xf2, isPrimary ? (byte)64 : (byte)42);
                paint.StrokeWidth = (isPrimary ? 6f : 4f) * inv;
                ShapeAt(SKRect.Inflate(r, pad + 1.5f * inv, pad + 1.5f * inv));

                paint.Color = IsDarkColor(s.Fill) ? ColorOf(0x66a3ff) : ColorOf(0x2f6feb);
                paint.StrokeWidth = (isPrimary ? 2.2f : 1.7f) * inv;
                ShapeAt(SKRect.Inflate(r, pad, pad));
            }
            else if (isHovered)
            {
                float inv = 1f / Math.Max(.3f, scale);
                float pad = 3f * inv + s.Weight / 2f;
                paint.Style = SKPaintStyle.Stroke;
                paint.Color = new SKColor(0x39, 0x77, 0xf2, 130);
                paint.StrokeWidth = 1.5f * inv;
                ShapeAt(SKRect.Inflate(r, pad, pad));
            }

            paint.Style = SKPaintStyle.Fill;
            paint.Color = ColorOf(s.Ink);
            using var font = Box.FontFor(s);
            var card = box.Card;
            float totalContentH = card.TopExtraHeight + box.Lines.Length * box.LineHeight + card.BottomExtraHeight;
            float top = r.MidY - totalContentH / 2f + NodeShapes.VerticalContentShift(s.Shape, r);
            if (card.ShowPicture && n.Picture != null)
            {
                if (n.Picture.IsSvg)
                {
                    var svg = SafeSvg.GetOrParse("pic:" + AttachmentRules.ComputeSha256(n.Picture.Bytes), n.Picture.Bytes, SafeSvg.MaxPictureBytes);
                    float factor = Math.Min(160f / MathF.Max(1f, svg.ViewBox.Width), 100f / MathF.Max(1f, svg.ViewBox.Height));
                    float pw = svg.ViewBox.Width * factor;
                    float ph = svg.ViewBox.Height * factor;
                    var rect = SKRect.Create(r.MidX - pw / 2f, top + (100f - ph) / 2f, pw, ph);
                    SafeSvg.Draw(canvas, svg, rect, ColorOf(s.Ink));
                }
                else
                {
                    using var image = SKImage.FromEncodedData(n.Picture.Preview);
                    float factor = Math.Min(160f / image.Width, 100f / image.Height);
                    var rect = SKRect.Create(r.MidX - image.Width * factor / 2, top,
                        image.Width * factor, image.Height * factor);
                    canvas.DrawImage(image, rect, new SKSamplingOptions(SKFilterMode.Linear));
                }
                top += 108f;
            }
            if (card.ShowGraphicIcon || card.Badges.Length > 0)
            {
                DrawTopBadgeRow(canvas, paint, n, s, card, r.MidX, top, overlay?.HoveredLinkNode == n.Id);
                top += 26f;
            }
            float y = top + box.LineHeight / 2f - (font.Metrics.Ascent + font.Metrics.Descent) / 2f;
            float inset = s.Padding + 4 + s.Weight / 2f + NodeShapes.HorizontalInset(s.Shape, r);
            float x = s.Align switch { Alignment.Left => r.Left + inset, Alignment.Right => r.Right - inset, _ => r.MidX };
            foreach (var line in box.Lines)
            {
                canvas.DrawText(line, x, y, (SKTextAlign)s.Align, font, paint);
                y += box.LineHeight;
            }
            float curY = top + box.Lines.Length * box.LineHeight;
            if (card.BottomExtraHeight > 0)
            {
                DrawNodeCardDetails(canvas, paint, n, s, r, inset, card, curY);
            }

            bool showFoldAffordance = box.HasChildren && (n.Folded || (overlay != null && (isHovered || isSelected)));
            if (showFoldAffordance)
            {
                var badgeCenter = FoldBadgeCenter(map, scene, box);
                paint.Style = SKPaintStyle.Fill;
                paint.Color = n.Folded ? ColorOf(0x3157a9) : (IsDarkColor(map.Background) ? ColorOf(0x36496b) : ColorOf(0xe4ecf8));
                canvas.DrawCircle(badgeCenter, 9, paint);
                paint.Style = SKPaintStyle.Stroke;
                paint.Color = n.Folded ? SKColors.White : ColorOf(0x3157a9);
                paint.StrokeWidth = 1.5f;
                if (!n.Folded) canvas.DrawCircle(badgeCenter, 9, paint);
                paint.StrokeWidth = 2f;
                canvas.DrawLine(badgeCenter.X - 4, badgeCenter.Y, badgeCenter.X + 4, badgeCenter.Y, paint);
                if (n.Folded)
                    canvas.DrawLine(badgeCenter.X, badgeCenter.Y - 4, badgeCenter.X, badgeCenter.Y + 4, paint);
            }
            if (dimLayer >= 0) canvas.RestoreToCount(dimLayer);
        }
        foreach (var visual in scene.GraphicVisuals.Values.Where(v => v.Object.Kind == GraphicKind.Summary))
            DrawGraphic(canvas, visual, paint, map.Layout);
        foreach (var visual in scene.GraphicVisuals.Values.Where(v => v.Object.Kind == GraphicKind.Callout))
            DrawGraphic(canvas, visual, paint, map.Layout);
        foreach (var pedge in scene.ProcessEdges.Values)
        {
            if (pedge.LabelBounds.IsEmpty || string.IsNullOrEmpty(pedge.Label)) continue;
            var label = pedge.LabelBounds;
            bool isSelected = overlay?.SelectedIncomingNode == pedge.ChildId;
            int labelRgb = isSelected ? LegibleOn(0x3977f2, map.Background, 4.5) : LegibleOn(pedge.Color, map.Background, 4.5);
            paint.Style = SKPaintStyle.Fill;
            paint.Color = ColorOf(map.Background);
            canvas.DrawRoundRect(label, 4, 4, paint);
            paint.Style = SKPaintStyle.Stroke;
            paint.Color = isSelected ? ColorOf(labelRgb) : ColorOf(labelRgb, 60);
            paint.StrokeWidth = isSelected ? 1.8f : 1f;
            canvas.DrawRoundRect(label, 4, 4, paint);
            paint.Style = SKPaintStyle.Fill;
            paint.Color = ColorOf(labelRgb);
            using var font = Box.FontFor(new Style { Size = 14 });
            var lines = pedge.Label.ReplaceLineEndings("\n").Split('\n');
            float y = label.Top + 4 - font.Metrics.Ascent;
            foreach (var line in lines)
            {
                canvas.DrawText(line, label.MidX, y, SKTextAlign.Center, font, paint);
                y += font.Spacing;
            }
        }
        foreach (var edge in map.Relations)
        {
            if (!scene.TryRelationLabel(edge, out var label)) continue;
            bool isSelected = overlay?.SelectedRelation == edge;
            int labelRgb = isSelected ? LegibleOn(0x3977f2, map.Background, 4.5) : LegibleOn(edge.Color, map.Background, 4.5);
            paint.Style = SKPaintStyle.Fill;
            paint.Color = ColorOf(map.Background);
            canvas.DrawRoundRect(label, 4, 4, paint);
            paint.Style = SKPaintStyle.Stroke;
            paint.Color = isSelected ? ColorOf(labelRgb) : ColorOf(labelRgb, 60);
            paint.StrokeWidth = isSelected ? 1.8f : 1f;
            canvas.DrawRoundRect(label, 4, 4, paint);
            paint.Style = SKPaintStyle.Fill;
            paint.Color = ColorOf(labelRgb);
            using var font = Box.FontFor(new Style { Size = 14 });
            var lines = edge.Label.ReplaceLineEndings("\n").Split('\n');
            float y = label.Top + 4 - font.Metrics.Ascent;
            foreach (var line in lines)
            {
                canvas.DrawText(line, label.MidX, y, SKTextAlign.Center, font, paint);
                y += font.Spacing;
            }
        }

        // Body pro tažení nové spojnice z okrajů vybraného uzlu (Vývojový, Síť, Volné)
        if (overlay is { ShowEdgeDots: true, PrimaryNode: Guid dotId } && overlay.Selection.Count == 1
            && scene.Boxes.TryGetValue(dotId, out var dotBox))
        {
            float inv = 1f / Math.Max(.45f, scale);
            float dotR = 4.6f * inv;
            foreach (var side in new[] { AnchorSide.Top, AnchorSide.Right, AnchorSide.Bottom, AnchorSide.Left })
            {
                var pt = NodeShapes.SidePoint(dotBox.Bounds, dotBox.ResolvedStyle.Shape, side);
                paint.Style = SKPaintStyle.Fill;
                paint.Color = SKColors.White;
                canvas.DrawCircle(pt, dotR, paint);
                paint.Style = SKPaintStyle.Stroke;
                paint.Color = ColorOf(0x2f6feb);
                paint.StrokeWidth = 1.8f * inv;
                canvas.DrawCircle(pt, dotR, paint);
            }
        }

        // Náhled tažené nové spojnice (přerušovaná modrá šipka)
        if (overlay?.ConnectorDrag is { } drag)
        {
            float inv = 1f / Math.Max(.45f, scale);
            paint.Style = SKPaintStyle.Stroke;
            paint.Color = ColorOf(0x2f6feb);
            paint.StrokeWidth = 2.2f * inv;
            using var dragDash = SKPathEffect.CreateDash([6f * inv, 4f * inv], 0);
            paint.PathEffect = dragDash;
            canvas.DrawLine(drag.StartWorld, drag.CurrentWorld, paint);
            paint.PathEffect = null;
            DrawRelationArrow(canvas, paint, drag.StartWorld, drag.CurrentWorld, ColorOf(0x2f6feb), 10f * inv, 2.2f * inv);
        }
    }

    internal static SKPoint FoldBadgeCenter(Map map, Geometry scene, Box box)
    {
        if (map.Layout == Structure.Process)
            return map.Direction == ProcessDirection.TopDown
                ? new(box.Bounds.MidX, box.Bounds.Bottom)
                : new(box.Bounds.Right, box.Bounds.MidY);
        if (map.Layout == Structure.Matrix)
            return new(box.Bounds.Right, box.Bounds.MidY);
        if (map.Layout == Structure.FamilyTree)
            return new(box.Bounds.MidX, box.Bounds.Bottom);
        if (map.Layout == Structure.Venn)
            return new(box.Bounds.Right, box.Bounds.MidY);
        if (map.Layout == Structure.PieChart)
            return box.Center.X < 0f
                ? new(box.Bounds.Left, box.Bounds.MidY)
                : new(box.Bounds.Right, box.Bounds.MidY);
        if (map.Layout is Structure.Cycle or Structure.Concentric && box.Node.Id != map.RootId && scene.RadialAngles.TryGetValue(box.Node.Id, out float cAng))
        {
            float cos = MathF.Cos(cAng), sin = MathF.Sin(cAng);
            float hw = box.Bounds.Width * 0.5f, hh = box.Bounds.Height * 0.5f;
            float tx = MathF.Abs(cos) > 1e-4f ? hw / MathF.Abs(cos) : float.PositiveInfinity;
            float ty = MathF.Abs(sin) > 1e-4f ? hh / MathF.Abs(sin) : float.PositiveInfinity;
            float t = MathF.Min(tx, ty);
            return new(box.Bounds.MidX + cos * t, box.Bounds.MidY + sin * t);
        }
        if (map.Layout == Structure.Timeline)
        {
            if (box.Node.Id == map.RootId) return new(box.Bounds.Right, box.Bounds.MidY);
            if (scene.TimelineSides.TryGetValue(box.Node.Id, out int side))
                return side < 0 ? new(box.Bounds.MidX, box.Bounds.Top) : new(box.Bounds.MidX, box.Bounds.Bottom);
        }
        if (map.Layout == Structure.Ishikawa)
        {
            return new(box.Bounds.Left, box.Bounds.MidY);
        }
        if (map.Layout == Structure.Radial && box.Node.Id != map.RootId && scene.RadialAngles.TryGetValue(box.Node.Id, out float ang))
        {
            float cos = MathF.Cos(ang), sin = MathF.Sin(ang);
            float hw = box.Bounds.Width * 0.5f, hh = box.Bounds.Height * 0.5f;
            float tx = MathF.Abs(cos) > 1e-4f ? hw / MathF.Abs(cos) : float.PositiveInfinity;
            float ty = MathF.Abs(sin) > 1e-4f ? hh / MathF.Abs(sin) : float.PositiveInfinity;
            float t = MathF.Min(tx, ty);
            return new(box.Bounds.MidX + cos * t, box.Bounds.MidY + sin * t);
        }
        var effective = scene.EffectiveLayouts.TryGetValue(box.Node.Id, out var eff) ? eff : map.Layout;
        if (effective == Structure.Organization)
            return new(box.Bounds.MidX, box.Bounds.Bottom);
        if (effective == Structure.Mind && box.Node.Id != map.RootId && scene.Boxes.TryGetValue(map.RootId, out var root)
            && box.Center.X < root.Center.X)
            return new(box.Bounds.Left, box.Bounds.MidY);
        return new(box.Bounds.Right, box.Bounds.MidY);
    }

    private static void DrawDotGrid(SKCanvas canvas, int backgroundRgb, SKRect worldBounds, float scale)
    {
        if (worldBounds.Width <= 0 || worldBounds.Height <= 0) return;
        float step = 24f;
        while (step * scale < 14f) step *= 2f;
        float radius = Math.Clamp(1.1f / Math.Max(.25f, scale), 0.8f, 3.5f);
        byte alpha = IsDarkColor(backgroundRgb) ? (byte)42 : (byte)36;
        using var dotPaint = new SKPaint
        {
            IsAntialias = true,
            Style = SKPaintStyle.Fill,
            Color = IsDarkColor(backgroundRgb) ? new SKColor(0xd8, 0xe4, 0xff, alpha) : new SKColor(0x3a, 0x4c, 0x6b, alpha)
        };
        float startX = MathF.Floor(worldBounds.Left / step) * step;
        float startY = MathF.Floor(worldBounds.Top / step) * step;
        int maxCols = 220, maxRows = 160;
        int cols = 0;
        for (float x = startX; x <= worldBounds.Right && cols < maxCols; x += step, cols++)
        {
            int rows = 0;
            for (float y = startY; y <= worldBounds.Bottom && rows < maxRows; y += step, rows++)
                canvas.DrawCircle(x, y, radius, dotPaint);
        }
    }

    private static void DrawRoundedElbow(SKPath path, SKPoint from, SKPoint to, float bus, bool vertical)
    {
        if (vertical)
        {
            float dx = to.X - from.X;
            if (MathF.Abs(dx) < 2f) { path.LineTo(to); return; }
            float dy1 = bus - from.Y, dy2 = to.Y - bus;
            float r = MathF.Min(10f, MathF.Min(MathF.Abs(dx) / 2f, MathF.Min(MathF.Abs(dy1), MathF.Abs(dy2))));
            if (r < 1.5f) { path.LineTo(from.X, bus); path.LineTo(to.X, bus); path.LineTo(to); return; }
            float sx = MathF.Sign(dx), sy1 = MathF.Sign(dy1), sy2 = MathF.Sign(dy2);
            path.LineTo(from.X, bus - sy1 * r);
            path.QuadTo(from.X, bus, from.X + sx * r, bus);
            path.LineTo(to.X - sx * r, bus);
            path.QuadTo(to.X, bus, to.X, bus + sy2 * r);
            path.LineTo(to);
        }
        else
        {
            float dy = to.Y - from.Y;
            if (MathF.Abs(dy) < 2f) { path.LineTo(to); return; }
            float dx1 = bus - from.X, dx2 = to.X - bus;
            float r = MathF.Min(10f, MathF.Min(MathF.Abs(dy) / 2f, MathF.Min(MathF.Abs(dx1), MathF.Abs(dx2))));
            if (r < 1.5f) { path.LineTo(bus, from.Y); path.LineTo(bus, to.Y); path.LineTo(to); return; }
            float sy = MathF.Sign(dy), sx1 = MathF.Sign(dx1), sx2 = MathF.Sign(dx2);
            path.LineTo(bus - sx1 * r, from.Y);
            path.QuadTo(bus, from.Y, bus, from.Y + sy * r);
            path.LineTo(bus, to.Y - sy * r);
            path.QuadTo(bus, to.Y, bus + sx2 * r, to.Y);
            path.LineTo(to);
        }
    }

    private static void DrawNodeCardDetails(SKCanvas canvas, SKPaint paint, Node n, Style s, SKRect r, float inset, NodeCardMetrics card, float curY)
    {
        float contentLeft = r.Left + inset;
        float contentRight = r.Right - inset;
        float contentWidth = Math.Max(20f, contentRight - contentLeft);
        bool darkBg = IsDarkColor(s.Fill);
        int mutedInk = LegibleOn(darkBg ? 0xcbd5e1 : 0x475569, s.Fill, 4.0);
        int dividerRgb = darkBg ? 0x64748b : 0xcbd5e1;

        // 0a. Life dates (Rodokmen: * narození  † úmrtí)
        if (card.LifeDatesText.Length > 0)
        {
            curY += 3f;
            using var dateFont = new SKFont(Box.TypefaceFor(s.Family, false, false), 11.5f) { Subpixel = true, LinearMetrics = true };
            paint.Style = SKPaintStyle.Fill;
            paint.Color = ColorOf(mutedInk);
            float dx = s.Align switch { Alignment.Left => contentLeft, Alignment.Right => contentRight, _ => r.MidX };
            float dy = curY + NodeCardMetrics.LifeDatesHeight / 2f - (dateFont.Metrics.Ascent + dateFont.Metrics.Descent) / 2f;
            canvas.DrawText(card.LifeDatesText, dx, dy, (SKTextAlign)s.Align, dateFont, paint);
            curY += NodeCardMetrics.LifeDatesHeight;
        }

        // 0b. Pie chart share pill (Koláčový graf: "45 %")
        if (card.PieShareText.Length > 0)
        {
            curY += 4f;
            using var shFont = new SKFont(Box.TypefaceFor(s.Family, true, false), 11.5f) { Subpixel = true, LinearMetrics = true };
            float pillW = shFont.MeasureText(card.PieShareText) + 14f;
            float pillH = NodeCardMetrics.PieShareHeight - 2f;
            float px = s.Align switch
            {
                Alignment.Left => contentLeft,
                Alignment.Right => contentRight - pillW,
                _ => r.MidX - pillW * 0.5f
            };
            var pr = SKRect.Create(px, curY + 1f, pillW, pillH);
            int pillBg = darkBg ? 0x1e293b : 0xe2e8f0;
            int pillFg = LegibleOn(darkBg ? 0xf8fafc : 0x0f172a, pillBg, 4.5);
            paint.Style = SKPaintStyle.Fill;
            paint.Color = ColorOf(pillBg, darkBg ? 55 : 75);
            canvas.DrawRoundRect(pr, pillH * 0.5f, pillH * 0.5f, paint);
            paint.Color = ColorOf(pillFg);
            float ty = pr.MidY - (shFont.Metrics.Ascent + shFont.Metrics.Descent) * 0.5f;
            canvas.DrawText(card.PieShareText, pr.MidX, ty, SKTextAlign.Center, shFont, paint);
            curY += NodeCardMetrics.PieShareHeight;
        }

        // 1. Subtitle
        if (card.SubtitleLines.Length > 0)
        {
            curY += 4f;
            using var subFont = new SKFont(Box.TypefaceFor(s.Family, false, false), card.SubtitleFontSize) { Subpixel = true, LinearMetrics = true };
            paint.Style = SKPaintStyle.Fill;
            paint.Color = ColorOf(mutedInk);
            float sx = s.Align switch { Alignment.Left => contentLeft, Alignment.Right => contentRight, _ => r.MidX };
            float sy = curY + card.SubtitleLineHeight / 2f - (subFont.Metrics.Ascent + subFont.Metrics.Descent) / 2f;
            foreach (var sl in card.SubtitleLines)
            {
                canvas.DrawText(sl, sx, sy, (SKTextAlign)s.Align, subFont, paint);
                sy += card.SubtitleLineHeight;
            }
            curY += card.SubtitleLines.Length * card.SubtitleLineHeight;
        }

        // 2. Tags (colored pills)
        if (card.TagPills.Length > 0)
        {
            curY += 6f;
            using var tagFont = new SKFont(Box.TypefaceFor(s.Family, false, false), 11f) { Subpixel = true, LinearMetrics = true };
            float pillH = NodeCardMetrics.TagPillHeight;
            for (int row = 0; row < card.TagRowCount; row++)
            {
                var rowPills = card.TagPills.Where(p => p.Row == row).ToArray();
                float rowW = rowPills.Length == 0 ? 0 : rowPills[^1].X + rowPills[^1].Width;
                float startX = s.Align switch
                {
                    Alignment.Left => contentLeft,
                    Alignment.Right => contentRight - rowW,
                    _ => r.MidX - rowW / 2f
                };
                float py = curY + row * (pillH + NodeCardMetrics.TagRowGap);
                foreach (var pill in rowPills)
                {
                    var pr = SKRect.Create(startX + pill.X, py, pill.Width, pillH);
                    int pillBg = pill.ColorRgb ?? (darkBg ? 0x334155 : 0xe2e8f0);
                    int pillFg = LegibleOn(IsDarkColor(pillBg) ? 0xffffff : 0x1e293b, pillBg, 4.5);
                    paint.Style = SKPaintStyle.Fill;
                    paint.Color = ColorOf(pillBg);
                    canvas.DrawRoundRect(pr, pillH / 2f, pillH / 2f, paint);
                    paint.Color = ColorOf(pillFg);
                    float ty = pr.MidY - (tagFont.Metrics.Ascent + tagFont.Metrics.Descent) / 2f;
                    canvas.DrawText(pill.Text, pr.MidX, ty, SKTextAlign.Center, tagFont, paint);
                }
            }
            curY += card.TagRowCount * pillH + (card.TagRowCount - 1) * NodeCardMetrics.TagRowGap;
        }

        // 3. Status & Progress row
        if (card.ShowStatusRow)
        {
            curY += 6f;
            using var stFont = new SKFont(Box.TypefaceFor(s.Family, true, false), 11f) { Subpixel = true, LinearMetrics = true };
            float rowH = NodeCardMetrics.StatusRowHeight;
            float statusW = card.StatusText.Length > 0 ? stFont.MeasureText(card.StatusText) + 14f : 0f;
            float barW = card.Mode == ViewMode.Expanded ? 92f : 68f;
            string pctText = card.ProgressValue is int pv ? $"{pv} %" : "";
            float progW = card.ProgressValue.HasValue ? barW + 6f + stFont.MeasureText(pctText) : 0f;
            float totalRowW = statusW + (statusW > 0 && progW > 0 ? 8f : 0f) + progW;
            float rx = s.Align switch
            {
                Alignment.Left => contentLeft,
                Alignment.Right => contentRight - totalRowW,
                _ => r.MidX - totalRowW / 2f
            };
            float midY = curY + rowH / 2f;

            if (statusW > 0)
            {
                int stBg = darkBg ? 0x1e3a5f : 0xdbeafe;
                int stFg = LegibleOn(darkBg ? 0x93c5fd : 0x1d4ed8, stBg, 4.5);
                var sr = SKRect.Create(rx, midY - 9.5f, statusW, 19f);
                paint.Style = SKPaintStyle.Fill;
                paint.Color = ColorOf(stBg);
                canvas.DrawRoundRect(sr, 6f, 6f, paint);
                paint.Color = ColorOf(stFg);
                canvas.DrawText(card.StatusText, sr.MidX, sr.MidY - (stFont.Metrics.Ascent + stFont.Metrics.Descent) / 2f, SKTextAlign.Center, stFont, paint);
                rx += statusW + 8f;
            }
            if (card.ProgressValue is int pct)
            {
                float barH = card.Mode == ViewMode.Expanded ? 9f : 8f;
                var track = SKRect.Create(rx, midY - barH / 2f, barW, barH);
                paint.Style = SKPaintStyle.Fill;
                paint.Color = ColorOf(darkBg ? 0x334155 : 0xe2e8f0);
                canvas.DrawRoundRect(track, barH / 2f, barH / 2f, paint);
                if (pct > 0)
                {
                    float fillW = Math.Max(barH, barW * (pct / 100f));
                    var fill = SKRect.Create(rx, midY - barH / 2f, Math.Min(barW, fillW), barH);
                    paint.Color = ColorOf(pct >= 100 ? 0x16a34a : 0x2563eb);
                    canvas.DrawRoundRect(fill, barH / 2f, barH / 2f, paint);
                }
                paint.Style = SKPaintStyle.Stroke;
                paint.StrokeWidth = 1f;
                paint.Color = ColorOf(dividerRgb);
                canvas.DrawRoundRect(track, barH / 2f, barH / 2f, paint);

                paint.Style = SKPaintStyle.Fill;
                paint.Color = ColorOf(LegibleOn(s.Ink, s.Fill, 4.5));
                canvas.DrawText(pctText, rx + barW + 6f, midY - (stFont.Metrics.Ascent + stFont.Metrics.Descent) / 2f, SKTextAlign.Left, stFont, paint);
            }
            curY += rowH;
        }

        // 4. Expanded: Custom Fields table
        if (card.FieldRows.Length > 0)
        {
            curY += 4f;
            paint.Style = SKPaintStyle.Stroke;
            paint.StrokeWidth = 1f;
            paint.Color = ColorOf(dividerRgb, 70);
            canvas.DrawLine(contentLeft, curY, contentRight, curY, paint);
            curY += 4f;

            using var keyFont = new SKFont(Box.TypefaceFor(s.Family, true, false), 11f) { Subpixel = true, LinearMetrics = true };
            using var valFont = new SKFont(Box.TypefaceFor(s.Family, false, false), 11f) { Subpixel = true, LinearMetrics = true };
            float rowH = NodeCardMetrics.FieldRowHeight;
            foreach (var (key, val) in card.FieldRows)
            {
                float ty = curY + rowH / 2f - (valFont.Metrics.Ascent + valFont.Metrics.Descent) / 2f;
                paint.Style = SKPaintStyle.Fill;
                paint.Color = ColorOf(mutedInk);
                canvas.DrawText(key, contentLeft, ty, SKTextAlign.Left, keyFont, paint);
                paint.Color = ColorOf(LegibleOn(s.Ink, s.Fill, 4.5));
                canvas.DrawText(val, contentRight, ty, SKTextAlign.Right, valFont, paint);
                curY += rowH;
            }
            if (card.FieldsOverflowText != null)
            {
                float ty = curY + rowH / 2f - (valFont.Metrics.Ascent + valFont.Metrics.Descent) / 2f;
                paint.Style = SKPaintStyle.Fill;
                paint.Color = ColorOf(mutedInk);
                canvas.DrawText(card.FieldsOverflowText, r.MidX, ty, SKTextAlign.Center, valFont, paint);
                curY += rowH;
            }
        }

        // 5. Expanded: Footer (attachments & internal link summary)
        if (card.FooterLines.Length > 0)
        {
            curY += 6f;
            using var footFont = new SKFont(Box.TypefaceFor(s.Family, false, false), 11f) { Subpixel = true, LinearMetrics = true };
            float rowH = NodeCardMetrics.FooterRowHeight;
            paint.Style = SKPaintStyle.Fill;
            paint.Color = ColorOf(mutedInk);
            foreach (var line in card.FooterLines)
            {
                float ty = curY + rowH / 2f - (footFont.Metrics.Ascent + footFont.Metrics.Descent) / 2f;
                canvas.DrawText(line, contentLeft, ty, SKTextAlign.Left, footFont, paint);
                curY += rowH;
            }
        }
    }

    private static readonly SKPath BadgeUncheckedPath = SKPath.ParseSvgPathData("M3 3h10v10H3z")!;
    private static readonly SKPath BadgeExternalLinkPath = SKPath.ParseSvgPathData("M9 3h4v4M13 3L7 9M11 9.5V13H3V5h3.5")!;
    private static readonly SKPath BadgePaperclipPath = SKPath.ParseSvgPathData("M11.5 5.5L6.2 10.8a1.8 1.8 0 0 1-2.5-2.5l5.8-5.8a3 3 0 0 1 4.2 4.2l-5.8 5.8a4.2 4.2 0 0 1-5.9-5.9l5.2-5.2")!;

    internal static void GetNodeLinkHitRects(Box box, out SKRect? internalLinkRect, out SKRect? externalLinkRect)
    {
        internalLinkRect = null;
        externalLinkRect = null;
        var card = box.Card;
        if (!card.ShowGraphicIcon && card.Badges.Length == 0) return;
        if (!card.Badges.Any(b => b.Kind is NodeBadgeKind.InternalLink or NodeBadgeKind.Link)) return;

        var s = box.ResolvedStyle;
        var r = box.Bounds;
        float totalContentH = card.TopExtraHeight + box.Lines.Length * box.LineHeight + card.BottomExtraHeight;
        float top = r.MidY - totalContentH / 2f + NodeShapes.VerticalContentShift(s.Shape, r);
        if (card.ShowPicture && box.Node.Picture != null) top += 108f;

        const float graphicSize = 18f;
        const float markSize = 14.5f;
        const float gap = 6f;
        const float countGap = 2.5f;

        using var labelFont = new SKFont(Box.TypefaceFor("Segoe UI", bold: true), 11.5f) { Subpixel = true, LinearMetrics = true };
        using var countFont = new SKFont(Box.TypefaceFor("Segoe UI", bold: false), 11.5f) { Subpixel = true, LinearMetrics = true };

        float MeasureBadge(NodeBadge b) => b.Kind switch
        {
            NodeBadgeKind.Priority => labelFont.MeasureText(b.Text) + 8f,
            NodeBadgeKind.Attachments or NodeBadgeKind.Fields => markSize + countGap + countFont.MeasureText(b.Text),
            _ => markSize
        };

        float totalW = 0f;
        int items = 0;
        if (card.ShowGraphicIcon && box.Node.GraphicIcon != null) { totalW += graphicSize; items++; }
        foreach (var b in card.Badges)
        {
            if (items > 0) totalW += gap;
            totalW += MeasureBadge(b);
            items++;
        }

        float bx = r.MidX - totalW / 2f;
        float rowMidY = top + 12f;
        if (card.ShowGraphicIcon && box.Node.GraphicIcon != null) bx += graphicSize + gap;

        foreach (var b in card.Badges)
        {
            float bw = MeasureBadge(b);
            var hit = SKRect.Inflate(SKRect.Create(bx, rowMidY - markSize / 2f, bw, markSize), 3f, 3f);
            if (b.Kind == NodeBadgeKind.InternalLink) internalLinkRect = hit;
            else if (b.Kind == NodeBadgeKind.Link) externalLinkRect = hit;
            bx += bw + gap;
        }
    }

    private static void DrawTopBadgeRow(SKCanvas canvas, SKPaint paint, Node n, Style s, NodeCardMetrics card, float midX, float top, bool highlightLink = false)
    {
        const float graphicSize = 18f;
        const float markSize = 14.5f;
        const float gap = 6f;
        const float countGap = 2.5f;

        using var labelFont = new SKFont(Box.TypefaceFor("Segoe UI", bold: true), 11.5f) { Subpixel = true, LinearMetrics = true };
        using var countFont = new SKFont(Box.TypefaceFor("Segoe UI", bold: false), 11.5f) { Subpixel = true, LinearMetrics = true };

        float MeasureBadge(NodeBadge b) => b.Kind switch
        {
            NodeBadgeKind.Priority => labelFont.MeasureText(b.Text) + 8f,
            NodeBadgeKind.Attachments or NodeBadgeKind.Fields => markSize + countGap + countFont.MeasureText(b.Text),
            _ => markSize
        };

        float totalW = 0f;
        int items = 0;
        if (card.ShowGraphicIcon && n.GraphicIcon != null)
        {
            totalW += graphicSize;
            items++;
        }
        foreach (var b in card.Badges)
        {
            if (items > 0) totalW += gap;
            totalW += MeasureBadge(b);
            items++;
        }

        var inkColor = ColorOf(s.Ink);
        float bx = midX - totalW / 2f;
        float rowMidY = top + 12f;

        if (card.ShowGraphicIcon && n.GraphicIcon != null)
        {
            IconLibrary.DrawNodeIcon(canvas, n.GraphicIcon, SKRect.Create(bx, rowMidY - graphicSize / 2f, graphicSize, graphicSize), inkColor);
            bx += graphicSize + gap;
        }

        void DrawCustomVectorMark(SKPath path, SKRect rect)
        {
            float scale = MathF.Min(rect.Width, rect.Height) / 16f;
            int st = canvas.Save();
            canvas.Translate(rect.Left, rect.Top);
            canvas.Scale(scale);
            paint.Style = SKPaintStyle.Stroke;
            paint.PathEffect = null;
            paint.Color = inkColor;
            paint.StrokeWidth = 1.6f;
            paint.StrokeCap = SKStrokeCap.Round;
            paint.StrokeJoin = SKStrokeJoin.Round;
            canvas.DrawPath(path, paint);
            canvas.RestoreToCount(st);
        }

        foreach (var b in card.Badges)
        {
            var markRect = SKRect.Create(bx, rowMidY - markSize / 2f, markSize, markSize);
            switch (b.Kind)
            {
                case NodeBadgeKind.DoneTrue:
                    IconLibrary.DrawBuiltIn(canvas, "status-check", markRect, inkColor);
                    bx += markSize + gap;
                    break;
                case NodeBadgeKind.DoneFalse:
                    DrawCustomVectorMark(BadgeUncheckedPath, markRect);
                    bx += markSize + gap;
                    break;
                case NodeBadgeKind.SymbolStar:
                    IconLibrary.DrawBuiltIn(canvas, "prio-star", markRect, inkColor);
                    bx += markSize + gap;
                    break;
                case NodeBadgeKind.SymbolFlag:
                    IconLibrary.DrawBuiltIn(canvas, "prio-flag", markRect, inkColor);
                    bx += markSize + gap;
                    break;
                case NodeBadgeKind.SymbolIdea:
                    IconLibrary.DrawBuiltIn(canvas, "idea-bulb", markRect, inkColor);
                    bx += markSize + gap;
                    break;
                case NodeBadgeKind.SymbolHeart:
                    IconLibrary.DrawBuiltIn(canvas, "idea-heart", markRect, inkColor);
                    bx += markSize + gap;
                    break;
                case NodeBadgeKind.SymbolQuestion:
                    IconLibrary.DrawBuiltIn(canvas, "status-question", markRect, inkColor);
                    bx += markSize + gap;
                    break;
                case NodeBadgeKind.SymbolWarning:
                    IconLibrary.DrawBuiltIn(canvas, "status-warning", markRect, inkColor);
                    bx += markSize + gap;
                    break;
                case NodeBadgeKind.Note:
                    IconLibrary.DrawBuiltIn(canvas, "org-doc", markRect, inkColor);
                    bx += markSize + gap;
                    break;
                case NodeBadgeKind.Link:
                    if (highlightLink)
                    {
                        paint.Style = SKPaintStyle.Fill;
                        paint.Color = new SKColor(inkColor.Red, inkColor.Green, inkColor.Blue, 52);
                        canvas.DrawRoundRect(SKRect.Inflate(markRect, 3f, 3f), 4f, 4f, paint);
                    }
                    DrawCustomVectorMark(BadgeExternalLinkPath, markRect);
                    bx += markSize + gap;
                    break;
                case NodeBadgeKind.InternalLink:
                    if (highlightLink)
                    {
                        paint.Style = SKPaintStyle.Fill;
                        paint.Color = new SKColor(inkColor.Red, inkColor.Green, inkColor.Blue, 52);
                        canvas.DrawRoundRect(SKRect.Inflate(markRect, 3f, 3f), 4f, 4f, paint);
                    }
                    IconLibrary.DrawBuiltIn(canvas, "tech-link", markRect, inkColor);
                    bx += markSize + gap;
                    break;
                case NodeBadgeKind.Attachments:
                {
                    DrawCustomVectorMark(BadgePaperclipPath, markRect);
                    paint.Style = SKPaintStyle.Fill;
                    paint.Color = inkColor;
                    float ty = rowMidY - (countFont.Metrics.Ascent + countFont.Metrics.Descent) * 0.5f;
                    canvas.DrawText(b.Text, bx + markSize + countGap, ty, SKTextAlign.Left, countFont, paint);
                    bx += markSize + countGap + countFont.MeasureText(b.Text) + gap;
                    break;
                }
                case NodeBadgeKind.Fields:
                {
                    IconLibrary.DrawBuiltIn(canvas, "plan-checklist", markRect, inkColor);
                    paint.Style = SKPaintStyle.Fill;
                    paint.Color = inkColor;
                    float ty = rowMidY - (countFont.Metrics.Ascent + countFont.Metrics.Descent) * 0.5f;
                    canvas.DrawText(b.Text, bx + markSize + countGap, ty, SKTextAlign.Left, countFont, paint);
                    bx += markSize + countGap + countFont.MeasureText(b.Text) + gap;
                    break;
                }
                case NodeBadgeKind.Priority:
                {
                    float pw = labelFont.MeasureText(b.Text) + 8f;
                    var pill = SKRect.Create(bx, rowMidY - 8f, pw, 16f);
                    paint.Style = SKPaintStyle.Fill;
                    paint.Color = new SKColor(inkColor.Red, inkColor.Green, inkColor.Blue, 32);
                    canvas.DrawRoundRect(pill, 4f, 4f, paint);
                    paint.Style = SKPaintStyle.Stroke;
                    paint.Color = new SKColor(inkColor.Red, inkColor.Green, inkColor.Blue, 110);
                    paint.StrokeWidth = 1f;
                    canvas.DrawRoundRect(pill, 4f, 4f, paint);
                    paint.Style = SKPaintStyle.Fill;
                    paint.Color = inkColor;
                    float ty = rowMidY - (labelFont.Metrics.Ascent + labelFont.Metrics.Descent) * 0.5f;
                    canvas.DrawText(b.Text, pill.MidX, ty, SKTextAlign.Center, labelFont, paint);
                    bx += pw + gap;
                    break;
                }
                case NodeBadgeKind.CompactMore:
                {
                    paint.Style = SKPaintStyle.Fill;
                    paint.Color = inkColor;
                    for (int di = -1; di <= 1; di++)
                        canvas.DrawCircle(markRect.MidX + di * 4f, rowMidY, 1.5f, paint);
                    bx += markSize + gap;
                    break;
                }
            }
        }
        paint.Style = SKPaintStyle.Fill;
        paint.PathEffect = null;
        paint.Color = inkColor;
    }

    private static void DrawRelationArrow(SKCanvas canvas, SKPaint paint, SKPoint ctrl, SKPoint tip, SKColor color, float size, float strokeWidth = 2f)
    {
        float dx = tip.X - ctrl.X, dy = tip.Y - ctrl.Y;
        float len = MathF.Sqrt(dx * dx + dy * dy);
        if (len < 1e-3f) return;
        float ux = dx / len, uy = dy / len;
        float px = -uy, py = ux;
        var left = new SKPoint(tip.X - ux * size + px * size * .5f, tip.Y - uy * size + py * size * .5f);
        var right = new SKPoint(tip.X - ux * size - px * size * .5f, tip.Y - uy * size - py * size * .5f);
        paint.Style = SKPaintStyle.Stroke;
        paint.Color = color;
        paint.StrokeWidth = strokeWidth;
        canvas.DrawLine(left, tip, paint);
        canvas.DrawLine(right, tip, paint);
    }
}
