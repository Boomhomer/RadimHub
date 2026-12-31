using SkiaSharp;

namespace RadimHub.Mastermind;

internal sealed record CycleArc(
    SKPoint Center,
    float Radius,
    float StartAngleRad,
    float SweepAngleRad,
    int ColorRgb);

internal sealed partial class Geometry
{
    public List<CycleArc> CycleArcs { get; } = [];
    public HashSet<Guid> CycleSuppressedParentEdges { get; } = [];

    private const float CycleMinRadius = 175f;
    private const float CycleSubGap = 46f;
    private const float CycleSiblingGap = 18f;

    private void LayoutCycle(Map map, ILookup<Guid?, Node> children, bool expand)
    {
        Node[] Visible(Node n) => n.Folded && !expand ? [] : children[n.Id].ToArray();

        void MeasureAll(Node n)
        {
            var resolved = ResolvedStyles.TryGetValue(n.Id, out var rs) ? rs : n.Style;
            Boxes[n.Id] = Box.Measure(n, children.Contains(n.Id), map.ViewMode, resolved);
            EffectiveLayouts[n.Id] = Structure.Cycle;
            foreach (var c in Visible(n)) MeasureAll(c);
        }

        var root = map.Nodes.Single(n => n.Id == map.RootId);
        MeasureAll(root);
        var freeRoots = children[null].Where(n => n.Id != map.RootId).ToArray();
        foreach (var fr in freeRoots) MeasureAll(fr);

        // 1. Umístit kořen přesně doprostřed kruhu
        var rootBox = Boxes[root.Id];
        var rr = rootBox.Bounds;
        var center = root.Offset.Move(0f, 0f);
        rr.Offset(center.X - rr.Width * 0.5f, center.Y - rr.Height * 0.5f);
        Boxes[root.Id] = rootBox with { Bounds = rr };
        var ringCenter = new SKPoint(rr.MidX, rr.MidY);
        RadialCenter = ringCenter;

        var steps = Visible(root);
        int nSteps = steps.Length;
        if (nSteps == 0)
        {
            PlaceCycleFreeRoots(freeRoots, Visible, rr.Bottom + 60f);
            return;
        }

        // 2. Vypočítat poloměr kruhu z velikosti kořene i kroků tak, aby se nic nepřekrývalo
        float rootHalfDiag = MathF.Sqrt(rr.Width * rr.Width + rr.Height * rr.Height) * 0.5f;
        float maxStepDiag = steps.Max(s =>
        {
            var b = Boxes[s.Id].Bounds;
            return MathF.Sqrt(b.Width * b.Width + b.Height * b.Height) * 0.5f;
        });
        float circumferenceNeeded = steps.Sum(s =>
        {
            var b = Boxes[s.Id].Bounds;
            return MathF.Max(b.Width, b.Height) + 56f;
        });
        float radius = MathF.Max(CycleMinRadius,
            MathF.Max(rootHalfDiag + maxStepDiag + 58f, circumferenceNeeded / (2f * MathF.PI)));

        var stepAngles = new float[nSteps];
        for (int i = 0; i < nSteps; i++)
        {
            // Po směru hodinových ručiček od 12 hodin (-PI/2)
            stepAngles[i] = -MathF.PI * 0.5f + i * (2f * MathF.PI / nSteps);
            RadialAngles[steps[i].Id] = stepAngles[i];
            CycleSuppressedParentEdges.Add(steps[i].Id);
        }

        // Uložit čistě změřené velikosti před rozmístěním (pro případné zvětšení poloměru u velkých podstromů)
        var measuredSizes = Boxes.ToDictionary(kv => kv.Key, kv => new SKSize(kv.Value.Bounds.Width, kv.Value.Bounds.Height));
        var mainTreeIds = Boxes.Keys.Where(id => !freeRoots.Any(fr => fr.Id == id)).ToArray();

        float maxOuterY = ringCenter.Y + radius + maxStepDiag;
        for (int attempt = 0; attempt < 10; attempt++)
        {
            maxOuterY = ringCenter.Y + radius + maxStepDiag;
            var placedList = new List<SKRect>(mainTreeIds.Length) { Boxes[root.Id].Bounds };

            for (int i = 0; i < nSteps; i++)
            {
                float angle = stepAngles[i];
                var sb = Boxes[steps[i].Id];
                var sz = measuredSizes[steps[i].Id];
                float sx = ringCenter.X + MathF.Cos(angle) * radius;
                float sy = ringCenter.Y + MathF.Sin(angle) * radius;
                var pos = steps[i].Offset.Move(sx, sy);
                var sr = SKRect.Create(pos.X - sz.Width * 0.5f, pos.Y - sz.Height * 0.5f, sz.Width, sz.Height);
                Boxes[steps[i].Id] = sb with { Bounds = sr };
                placedList.Add(sr);
                maxOuterY = MathF.Max(maxOuterY, sr.Bottom);

                // Podtémata kroků vedou ven z kruhu
                PlaceCycleSubtree(steps[i], angle, Visible, measuredSizes, placedList, ref maxOuterY);
            }

            if (!HasAnyOverlap(placedList)) break;
            radius *= 1.38f;
        }

        // 3. Směrové obloukové šipky po kružnici mezi po sobě jdoucími kroky (včetně návratu poslední -> první)
        if (nSteps >= 2)
        {
            for (int i = 0; i < nSteps; i++)
            {
                var curNode = steps[i];
                var nextNode = steps[(i + 1) % nSteps];
                float a1 = stepAngles[i];
                float a2 = i + 1 < nSteps ? stepAngles[i + 1] : stepAngles[0] + 2f * MathF.PI;
                var b1 = Boxes[curNode.Id].Bounds;
                var b2 = Boxes[nextNode.Id].Bounds;
                float trim1 = AngularHalfSpan(b1, a1, radius) + 0.045f;
                float trim2 = AngularHalfSpan(b2, a2, radius) + 0.055f;
                float startA = a1 + trim1;
                float sweepA = (a2 - a1) - trim1 - trim2;
                if (sweepA > 0.04f)
                {
                    var style = Boxes[curNode.Id].ResolvedStyle;
                    int arcColor = style.Fill is not (0xffffff or 0xf8fafc) ? style.Fill : style.Line;
                    CycleArcs.Add(new CycleArc(ringCenter, radius, startA, sweepA, arcColor));
                }
            }
        }
        else if (nSteps == 1)
        {
            // Jediný krok: jemný naznačený kruh
            Rings.Add(new RingGuide(ringCenter, radius));
        }

        PlaceCycleFreeRoots(freeRoots, Visible, maxOuterY + 60f);
    }

    private static bool HasAnyOverlap(List<SKRect> rects)
    {
        for (int i = 0; i < rects.Count; i++)
            for (int j = i + 1; j < rects.Count; j++)
                if (rects[i].IntersectsWith(rects[j])) return true;
        return false;
    }

    private static float AngularHalfSpan(SKRect box, float angleRad, float radius)
    {
        // Průmět rozměru boxu do tečného směru kružnice
        float tx = -MathF.Sin(angleRad), ty = MathF.Cos(angleRad);
        float halfTangent = MathF.Abs(tx) * box.Width * 0.5f + MathF.Abs(ty) * box.Height * 0.5f;
        return MathF.Atan2(halfTangent + 8f, MathF.Max(40f, radius));
    }

    private void PlaceCycleSubtree(Node stepNode, float angle, Func<Node, Node[]> visible, Dictionary<Guid, SKSize> sizes, List<SKRect> placedList, ref float maxOuterY)
    {
        var kids = visible(stepNode);
        if (kids.Length == 0) return;

        // Směr větvení ven: pravá polovina doprava, levá polovina doleva; čistě nahoře/dole ven svisle
        float cos = MathF.Cos(angle), sin = MathF.Sin(angle);
        bool horizontalOut = MathF.Abs(cos) >= 0.35f;
        int dirX = cos >= 0 ? 1 : -1;
        int dirY = sin >= 0 ? 1 : -1;

        var stepBox = Boxes[stepNode.Id];
        var sr = stepBox.Bounds;

        // Změřit celkový svislý nebo vodorovný rozsah podtémat
        var subSpans = new Dictionary<Guid, float>();
        float MeasureSpan(Node n)
        {
            var ch = visible(n);
            var sz = sizes[n.Id];
            float own = horizontalOut ? sz.Height : sz.Width;
            if (ch.Length == 0) return subSpans[n.Id] = own;
            float sum = ch.Sum(MeasureSpan) + CycleSiblingGap * (ch.Length - 1);
            return subSpans[n.Id] = MathF.Max(own, sum);
        }
        foreach (var k in kids) MeasureSpan(k);

        float totalSpan = kids.Sum(k => subSpans[k.Id]) + CycleSiblingGap * (kids.Length - 1);
        float cursor = (horizontalOut ? sr.MidY : sr.MidX) - totalSpan * 0.5f;

        void PlaceBranch(Node parent, Node child, float anchorAlong, float crossCenter, ref float maxY)
        {
            var pb = Boxes[parent.Id];
            var cb = Boxes[child.Id];
            var sz = sizes[child.Id];
            float cx = horizontalOut
                ? anchorAlong + dirX * (sz.Width * 0.5f)
                : crossCenter;
            float cy = horizontalOut
                ? crossCenter
                : anchorAlong + dirY * (sz.Height * 0.5f);
            var pos = child.Offset.Move(cx, cy);
            var cr = SKRect.Create(pos.X - sz.Width * 0.5f, pos.Y - sz.Height * 0.5f, sz.Width, sz.Height);
            Boxes[child.Id] = cb with { Bounds = cr };
            placedList.Add(cr);
            RadialAngles[child.Id] = angle;
            maxY = MathF.Max(maxY, cr.Bottom);

            var fromPt = horizontalOut
                ? new SKPoint(dirX > 0 ? pb.Bounds.Right : pb.Bounds.Left, pb.Bounds.MidY)
                : new SKPoint(pb.Bounds.MidX, dirY > 0 ? pb.Bounds.Bottom : pb.Bounds.Top);
            var toPt = horizontalOut
                ? new SKPoint(dirX > 0 ? cr.Left : cr.Right, cr.MidY)
                : new SKPoint(cr.MidX, dirY > 0 ? cr.Top : cr.Bottom);
            float bus = horizontalOut ? (fromPt.X + toPt.X) * 0.5f : (fromPt.Y + toPt.Y) * 0.5f;
            Edges[child.Id] = new EdgeVisual(parent.Id, child.Id, fromPt, toPt, Vertical: !horizontalOut, BusCoord: bus);

            var gKids = visible(child);
            if (gKids.Length == 0) return;
            float gTotal = gKids.Sum(g => subSpans[g.Id]) + CycleSiblingGap * (gKids.Length - 1);
            float gCursor = (horizontalOut ? cr.MidY : cr.MidX) - gTotal * 0.5f;
            float nextAlong = horizontalOut
                ? (dirX > 0 ? cr.Right + CycleSubGap : cr.Left - CycleSubGap)
                : (dirY > 0 ? cr.Bottom + CycleSubGap : cr.Top - CycleSubGap);
            foreach (var g in gKids)
            {
                PlaceBranch(child, g, nextAlong, gCursor + subSpans[g.Id] * 0.5f, ref maxY);
                gCursor += subSpans[g.Id] + CycleSiblingGap;
            }
        }

        float firstAlong = horizontalOut
            ? (dirX > 0 ? sr.Right + CycleSubGap : sr.Left - CycleSubGap)
            : (dirY > 0 ? sr.Bottom + CycleSubGap : sr.Top - CycleSubGap);
        foreach (var k in kids)
        {
            PlaceBranch(stepNode, k, firstAlong, cursor + subSpans[k.Id] * 0.5f, ref maxOuterY);
            cursor += subSpans[k.Id] + CycleSiblingGap;
        }
    }

    private void PlaceCycleFreeRoots(Node[] freeRoots, Func<Node, Node[]> visible, float startY)
    {
        float y = startY;
        foreach (var fr in freeRoots)
        {
            var fb = Boxes[fr.Id];
            var frRect = fb.Bounds;
            var pos = fr.Offset.Move(0f, y + frRect.Height * 0.5f);
            frRect.Offset(pos.X - frRect.Width * 0.5f, pos.Y - frRect.Height * 0.5f);
            Boxes[fr.Id] = fb with { Bounds = frRect };
            y = frRect.Bottom + 18f;
            foreach (var k in visible(fr))
            {
                var kb = Boxes[k.Id];
                var kr = kb.Bounds;
                kr.Offset(frRect.Right + 40f, y - frRect.Height * 0.5f);
                Boxes[k.Id] = kb with { Bounds = kr };
                y = MathF.Max(y, kr.Bottom + 14f);
            }
        }
    }
}
