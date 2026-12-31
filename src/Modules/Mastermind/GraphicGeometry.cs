using SkiaSharp;

namespace RadimHub.Mastermind;

internal sealed record GraphicVisual(GraphicObject Object, SKRect Bounds, SKRect Members, Box Text, SKRect TitleBounds = default, RadialArc? Arc = null);

internal sealed partial class Geometry
{
    public Dictionary<Guid, GraphicVisual> GraphicVisuals { get; } = [];

    public static Position DefaultCalloutOffset(Map map, Guid sourceId, GraphicObject item)
    {
        var measure = Box.Measure(new Node(item.Id, null, 0, item.Text, item.Style), false).Bounds;
        var layouts = StructureRules.LegacySeven.Append(map.Layout).Distinct()
            .Select(layout => new Geometry(Switch(map, layout), true)).ToArray();
        var best = default(Position);
        int bestScore = int.MaxValue;
        foreach (float x in new[] { 0f, 80f, -80f, 160f, -160f, 240f, -240f, 400f, -400f, 600f, 800f })
            foreach (float y in new[] { 0f, 60f, -60f, 120f, -120f, 180f, -180f, 240f, -240f, 300f, -300f })
            {
                int score = 0;
                foreach (var layout in layouts)
                {
                    var sourceBox = layout.Boxes[sourceId].Bounds;
                    var candidate = SKRect.Create(sourceBox.Right + 30 + x, sourceBox.Top + y, measure.Width, measure.Height);
                    score += layout.Boxes.Values.Count(b => b.Bounds.IntersectsWith(candidate));
                    score += layout.GraphicVisuals.Values.Count(v => v.Object.Kind != GraphicKind.Boundary && v.Bounds.IntersectsWith(candidate));
                }
                if (score >= bestScore) continue;
                bestScore = score;
                best = new(x, y);
                if (score == 0) return best;
            }
        return best;
    }

    public Guid? HitGraphic(SKPoint p, bool boundaries, float tolerance)
    {
        foreach (var visual in GraphicVisuals.Values.Reverse())
        {
            if ((visual.Object.Kind == GraphicKind.Boundary) != boundaries ||
                !(boundaries ? SKRect.Inflate(visual.Bounds, tolerance, tolerance) : visual.Bounds).Contains(p)) continue;
            if (!boundaries) return visual.Object.Id;
            var inner = SKRect.Inflate(visual.Bounds, -tolerance, -tolerance);
            if (!inner.Contains(p)) return visual.Object.Id;
            if (!visual.TitleBounds.IsEmpty && SKRect.Inflate(visual.TitleBounds, tolerance, tolerance).Contains(p))
                return visual.Object.Id;
        }
        return null;
    }

    private void BuildGraphics(Map map)
    {
        var boundaryDrafts = new Dictionary<Guid, (GraphicObject Object, HashSet<Guid> VisibleIds, SKRect Members, Box Text, SKRect Bounds, SKRect TitleBounds)>();
        var boundaryEntries = new List<(GraphicObject Object, HashSet<Guid> VisibleIds, SKRect Members, Box Text)>();

        foreach (var graphic in map.Graphics)
        {
            if (graphic.Kind != GraphicKind.Boundary || map.Layout == Structure.Matrix) continue;
            var visible = graphic.Members.Where(Boxes.ContainsKey).Select(id => Boxes[id]).ToArray();
            if (visible.Length == 0) continue;
            var members = visible.Select(b => b.Bounds).Aggregate(SKRect.Union);
            var text = Box.Measure(new Node(graphic.Id, null, 0, graphic.Text, graphic.Style), false);
            boundaryEntries.Add((graphic, visible.Select(b => b.Node.Id).ToHashSet(), members, text));
        }

        // Compute inner (fewer-member) boundaries first so strictly enclosing boundaries wrap them cleanly.
        var placedTitles = new List<SKRect>();
        foreach (var entry in boundaryEntries.OrderBy(e => e.VisibleIds.Count))
        {
            var (graphic, visibleIds, members, text) = entry;
            bool hasText = graphic.Text.Length > 0;
            float titleH = hasText ? text.Lines.Length * text.LineHeight + 2f : 0f;
            float titleW = hasText ? Math.Max(20f, text.Bounds.Width - Math.Max(0, graphic.Style.Padding - 4) * 2f) : 0f;
            float topPad = hasText ? titleH + 8f : 14f;
            var bounds = new SKRect(members.Left - 14f, members.Top - topPad, members.Right + 14f, members.Bottom + 14f);

            foreach (var inner in boundaryDrafts.Values)
            {
                if (!inner.VisibleIds.IsProperSubsetOf(visibleIds)) continue;
                var wrapped = new SKRect(inner.Bounds.Left - 8f, inner.Bounds.Top - 6f, inner.Bounds.Right + 8f, inner.Bounds.Bottom + 8f);
                bounds = SKRect.Union(bounds, wrapped);
            }

            if (hasText && bounds.Width < titleW + 20f)
                bounds.Right = bounds.Left + titleW + 20f;

            var titleBounds = SKRect.Empty;
            if (hasText)
            {
                var leftCandidate = SKRect.Create(bounds.Left + 10f, bounds.Top + 3f, titleW, titleH);
                var rightCandidate = SKRect.Create(Math.Max(bounds.Left + 10f, bounds.Right - 10f - titleW), bounds.Top + 3f, titleW, titleH);
                var bottomCandidate = SKRect.Create(bounds.Left + 10f, bounds.Bottom - titleH - 3f, titleW, titleH);
                bool Collides(SKRect candidate) =>
                    placedTitles.Any(t => SKRect.Inflate(t, 4f, 2f).IntersectsWith(candidate))
                    || Boxes.Values.Any(b => b.Bounds.IntersectsWith(candidate));
                if (!Collides(leftCandidate)) titleBounds = leftCandidate;
                else if (!Collides(rightCandidate)) titleBounds = rightCandidate;
                else if (!Collides(bottomCandidate)) titleBounds = bottomCandidate;
                else if (!placedTitles.Any(t => SKRect.Inflate(t, 4f, 2f).IntersectsWith(rightCandidate))) titleBounds = rightCandidate;
                else titleBounds = leftCandidate;
                placedTitles.Add(titleBounds);
            }

            boundaryDrafts[graphic.Id] = (graphic, visibleIds, members, text, bounds, titleBounds);
        }

        foreach (var graphic in map.Graphics)
        {
            if (graphic.Kind == GraphicKind.Boundary)
            {
                if (boundaryDrafts.TryGetValue(graphic.Id, out var draft))
                    GraphicVisuals.Add(graphic.Id, new(draft.Object, draft.Bounds, draft.Members, draft.Text, draft.TitleBounds));
                continue;
            }
            if (graphic.Kind == GraphicKind.Summary && map.Layout == Structure.Matrix) continue;
            var visible = graphic.Members.Where(Boxes.ContainsKey).Select(id => Boxes[id]).ToArray();
            if (visible.Length == 0 || graphic.Kind == GraphicKind.Summary && visible.Length < 2) continue;
            var members = visible.Select(b => b.Bounds).Aggregate(SKRect.Union);
            var span = graphic.Kind == GraphicKind.Summary && !StructureRules.UsesManualPositions(map.Layout)
                ? map.Branches(graphic.Members).Where(Boxes.ContainsKey).Select(id => Boxes[id].Bounds).Aggregate(SKRect.Union)
                : members;
            var node = new Node(graphic.Id, null, 0, graphic.Text, graphic.Style);
            var text = Box.Measure(node, false);
            var parentEffLayout = visible[0].Node.ParentId is Guid pId && EffectiveLayouts.TryGetValue(pId, out var pEff) ? pEff : map.Layout;
            bool left = parentEffLayout == Structure.Mind && visible[0].Node.ParentId is Guid parent
                && Boxes.TryGetValue(parent, out var parentBox) && members.MidX < parentBox.Center.X;
            bool timelineAbove = map.Layout == Structure.Timeline && TimelineSides.TryGetValue(visible[0].Node.Id, out int tSide) && tSide < 0;
            bool ishikawaAbove = map.Layout == Structure.Ishikawa && IshikawaSides.TryGetValue(visible[0].Node.Id, out int iSide) && iSide < 0;
            bool summaryAbove = timelineAbove || ishikawaAbove;
            bool horizontalSummary = parentEffLayout == Structure.Organization || map.Layout is Structure.Organization or Structure.Timeline or Structure.Ishikawa;
            RadialArc? radialArc = null;
            SKRect bounds;
            if (graphic.Kind == GraphicKind.Summary && map.Layout == Structure.Radial)
            {
                var branchBoxes = map.Branches(graphic.Members).Where(Boxes.ContainsKey).Select(id => Boxes[id]).ToArray();
                float minAng = float.PositiveInfinity, maxAng = float.NegativeInfinity, outerR = 0f;
                foreach (var bb in branchBoxes)
                {
                    if (RadialAngles.TryGetValue(bb.Node.Id, out float a))
                    {
                        if (a < minAng) minAng = a;
                        if (a > maxAng) maxAng = a;
                    }
                    float dist = MathF.Sqrt(MathF.Pow(bb.Bounds.MidX - RadialCenter.X, 2) + MathF.Pow(bb.Bounds.MidY - RadialCenter.Y, 2))
                        + MathF.Sqrt(bb.Bounds.Width * bb.Bounds.Width + bb.Bounds.Height * bb.Bounds.Height) * 0.5f;
                    if (dist > outerR) outerR = dist;
                }
                if (!float.IsFinite(minAng) || !float.IsFinite(maxAng)) { minAng = 0f; maxAng = 0.5f; }
                if (maxAng - minAng < 0.08f) { minAng -= 0.06f; maxAng += 0.06f; }
                float arcRadius = outerR + 24f;
                float midAng = (minAng + maxAng) * 0.5f;
                radialArc = new RadialArc(RadialCenter, arcRadius, minAng, maxAng);
                float labelR = arcRadius + 28f + MathF.Max(text.Bounds.Width, text.Bounds.Height) * 0.5f;
                float lx = RadialCenter.X + MathF.Cos(midAng) * labelR;
                float ly = RadialCenter.Y + MathF.Sin(midAng) * labelR;
                bounds = SKRect.Create(lx - text.Bounds.Width / 2f, ly - text.Bounds.Height / 2f, text.Bounds.Width, text.Bounds.Height);
                for (int step = 0; step < 8; step++)
                {
                    bool collides = Boxes.Values.Any(b => b.Bounds.IntersectsWith(bounds))
                        || GraphicVisuals.Values.Any(v => v.Object.Kind == GraphicKind.Summary && v.Bounds.IntersectsWith(bounds));
                    if (!collides) break;
                    bounds.Offset(MathF.Cos(midAng) * 32f, MathF.Sin(midAng) * 32f);
                }
            }
            else
            {
                bounds = graphic.Kind switch
                {
                    GraphicKind.Callout => SKRect.Create(members.Right + 30 + graphic.Offset.X, members.Top + graphic.Offset.Y, text.Bounds.Width, text.Bounds.Height),
                    GraphicKind.Summary when summaryAbove => SKRect.Create(span.MidX - text.Bounds.Width / 2, span.Top - 60 - text.Bounds.Height, text.Bounds.Width, text.Bounds.Height),
                    GraphicKind.Summary when horizontalSummary => SKRect.Create(span.MidX - text.Bounds.Width / 2, span.Bottom + 60, text.Bounds.Width, text.Bounds.Height),
                    GraphicKind.Summary when left => SKRect.Create(span.Left - 60 - text.Bounds.Width, span.MidY - text.Bounds.Height / 2, text.Bounds.Width, text.Bounds.Height),
                    _ => SKRect.Create(span.Right + 60, span.MidY - text.Bounds.Height / 2, text.Bounds.Width, text.Bounds.Height)
                };
                if (graphic.Kind == GraphicKind.Callout && map.Layout is Structure.Process or Structure.Matrix or Structure.Cycle
                    && Boxes.Values.Any(b => b.Bounds.IntersectsWith(bounds)))
                {
                    foreach (var (dx, dy) in new (float, float)[] { (0, -60), (0, 60), (140, 0), (-140 - bounds.Width - members.Width, 0), (260, 0), (0, -140), (0, 140), (420, 0), (-360, 0) })
                    {
                        var cand = SKRect.Create(bounds.Left + dx, bounds.Top + dy, bounds.Width, bounds.Height);
                        if (!Boxes.Values.Any(b => b.Bounds.IntersectsWith(cand))) { bounds = cand; break; }
                    }
                }
                if (graphic.Kind == GraphicKind.Summary)
                {
                    for (int step = 0; step < 8; step++)
                    {
                        bool collides = Boxes.Values.Any(b => b.Bounds.IntersectsWith(bounds))
                            || GraphicVisuals.Values.Any(v => v.Object.Kind == GraphicKind.Summary && v.Bounds.IntersectsWith(bounds));
                        if (!collides) break;
                        if (summaryAbove) bounds.Offset(0, -36);
                        else if (horizontalSummary) bounds.Offset(0, 36);
                        else bounds.Offset(left ? -36 : 36, 0);
                    }
                }
            }
            GraphicVisuals.Add(graphic.Id, new(graphic, bounds, span, text, default, radialArc));
        }
    }
}
