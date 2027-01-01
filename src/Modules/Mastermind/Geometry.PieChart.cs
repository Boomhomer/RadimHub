using System.Globalization;
using SkiaSharp;

namespace RadimHub.Mastermind;

internal sealed record PieSliceGuide(
    Guid SliceNodeId,
    SKPoint Center,
    float Radius,
    float StartAngleDeg,
    float SweepAngleDeg,
    double Weight,
    double SharePercent,
    string PercentLabel,
    int FillRgb);

internal sealed record PieLeaderGuide(
    Guid SliceNodeId,
    SKPoint EdgePoint,
    SKPoint ElbowPoint,
    SKPoint BoxAnchor,
    int ColorRgb);

internal sealed partial class Geometry
{
    public List<PieSliceGuide> PieSlices { get; } = [];
    public List<PieLeaderGuide> PieLeaders { get; } = [];
    public HashSet<Guid> PieSuppressedParentEdges { get; } = [];

    private const float PieRadiusDefault = 156f;
    private const float PieCalloutGapX = 64f;
    private const float PieCalloutRowGap = 16f;
    private const float PieSubGapX = 36f;
    private const float PieSubGapY = 10f;

    internal static double EffectiveSliceWeight(Node n) =>
        n.WeightValue is double w && double.IsFinite(w) && w > 0 ? w : 1.0;

    /// <summary>
    /// Vypočítá procentní podíly zaokrouhlené na 0,1 % metodou největších zbytků tak, aby součet činil přesně 100,0 %.
    /// </summary>
    internal static double[] ComputeNormalizedPercents(double[] weights)
    {
        if (weights.Length == 0) return [];
        double total = weights.Sum();
        if (total <= 0) return weights.Select(_ => 0.0).ToArray();

        // Počítáme v desetinách procenta (součet = 1000)
        int[] tenths = new int[weights.Length];
        double[] remainders = new double[weights.Length];
        int sumTenths = 0;
        for (int i = 0; i < weights.Length; i++)
        {
            double exact = (weights[i] / total) * 1000.0;
            int floored = (int)Math.Floor(exact);
            tenths[i] = floored;
            remainders[i] = exact - floored;
            sumTenths += floored;
        }
        int missing = 1000 - sumTenths;
        if (missing > 0)
        {
            var order = Enumerable.Range(0, weights.Length)
                .OrderByDescending(i => remainders[i])
                .ThenByDescending(i => weights[i])
                .ToArray();
            for (int k = 0; k < missing; k++)
                tenths[order[k % order.Length]]++;
        }
        return tenths.Select(t => t / 10.0).ToArray();
    }

    internal static string FormatPercentLabel(double percent)
    {
        double rounded = Math.Round(percent, 1);
        return Math.Abs(rounded - Math.Round(rounded)) < 0.05
            ? $"{Math.Round(rounded):0} %"
            : string.Format(CultureInfo.GetCultureInfo("cs-CZ"), "{0:0.0} %", rounded);
    }

    public Guid? HitPieSlice(SKPoint p)
    {
        foreach (var slice in PieSlices)
        {
            float dx = p.X - slice.Center.X;
            float dy = p.Y - slice.Center.Y;
            float distSq = dx * dx + dy * dy;
            if (distSq > slice.Radius * slice.Radius) continue;
            if (slice.SweepAngleDeg >= 359.99f) return slice.SliceNodeId;

            float angDeg = MathF.Atan2(dy, dx) * 180f / MathF.PI;
            float rel = (angDeg - slice.StartAngleDeg) % 360f;
            if (rel < 0f) rel += 360f;
            if (rel <= slice.SweepAngleDeg)
                return slice.SliceNodeId;
        }
        return null;
    }

    private void LayoutPieChart(Map map, ILookup<Guid?, Node> children, bool expand)
    {
        Node[] Visible(Node n) => n.Folded && !expand ? [] : children[n.Id].ToArray();

        var root = map.Nodes.Single(n => n.Id == map.RootId);
        var sliceNodes = Visible(root);
        var weights = sliceNodes.Select(EffectiveSliceWeight).ToArray();
        var percents = ComputeNormalizedPercents(weights);
        var percentBySliceId = new Dictionary<Guid, (double Percent, string Label)>();
        for (int i = 0; i < sliceNodes.Length; i++)
            percentBySliceId[sliceNodes[i].Id] = (percents[i], FormatPercentLabel(percents[i]));

        void MeasureAll(Node n)
        {
            var resolved = ResolvedStyles.TryGetValue(n.Id, out var rs) ? rs : n.Style;
            string? share = percentBySliceId.TryGetValue(n.Id, out var p) ? p.Label : null;
            Boxes[n.Id] = Box.Measure(n, children.Contains(n.Id), map.ViewMode, resolved, share);
            EffectiveLayouts[n.Id] = Structure.PieChart;
            foreach (var c in Visible(n)) MeasureAll(c);
        }

        MeasureAll(root);
        var freeRoots = children[null].Where(n => n.Id != map.RootId).ToArray();
        foreach (var fr in freeRoots) MeasureAll(fr);

        var pieCenter = new SKPoint(0f, 0f);
        float radius = sliceNodes.Length > 6 ? 174f : PieRadiusDefault;
        int[] defaultPalette = [0x2563eb, 0x059669, 0xd97706, 0x7c3aed, 0xdb2777, 0x0891b2, 0x4f46e5, 0x65a30d];

        // 1. Vypočítat úhly výsečí od -90° (12 hodin) po směru hodin
        double totalWeight = weights.Sum();
        float curAngleDeg = -90f;
        var sliceMidAnglesRad = new float[sliceNodes.Length];
        var sliceColors = new int[sliceNodes.Length];

        for (int i = 0; i < sliceNodes.Length; i++)
        {
            var sn = sliceNodes[i];
            PieSuppressedParentEdges.Add(sn.Id);
            float sweep = totalWeight > 0 ? (float)(weights[i] / totalWeight * 360.0) : 360f / Math.Max(1, sliceNodes.Length);
            var st = Boxes[sn.Id].ResolvedStyle;
            int fill = st.Fill is not (0xffffff or 0xf8fafc or 0x1e293b)
                ? st.Fill
                : st.Border != 0xcdd9e7
                    ? st.Border
                    : defaultPalette[i % defaultPalette.Length];
            sliceColors[i] = fill;
            var (pct, pctLabel) = percentBySliceId[sn.Id];
            PieSlices.Add(new PieSliceGuide(sn.Id, pieCenter, radius, curAngleDeg, sweep, weights[i], pct, pctLabel, fill));
            sliceMidAnglesRad[i] = (curAngleDeg + sweep * 0.5f) * MathF.PI / 180f;
            curAngleDeg += sweep;
        }

        // 2. Změřit potřebnou výšku podstromu pro každou výseč (pokud má podtémata)
        var subHeights = new Dictionary<Guid, float>();
        float MeasureSubtreeHeight(Node n)
        {
            var kids = Visible(n);
            float ownH = Boxes[n.Id].Bounds.Height;
            if (kids.Length == 0) return subHeights[n.Id] = ownH;
            float sum = kids.Sum(MeasureSubtreeHeight) + PieSubGapY * (kids.Length - 1);
            return subHeights[n.Id] = MathF.Max(ownH, sum);
        }
        foreach (var sn in sliceNodes) MeasureSubtreeHeight(sn);

        // 3. Rozdělit popisné boxy výsečí na pravý a levý sloupec kolem koláče
        var rightIndices = new List<int>();
        var leftIndices = new List<int>();
        for (int i = 0; i < sliceNodes.Length; i++)
        {
            float cos = MathF.Cos(sliceMidAnglesRad[i]);
            if (cos >= -0.001f) rightIndices.Add(i);
            else leftIndices.Add(i);
        }

        float topMost = -radius;
        float bottomMost = radius;

        void PlaceColumn(List<int> indices, int side)
        {
            if (indices.Count == 0) return;
            // Seřadit shora dolů podle svislého průmětu středu výseče
            var ordered = indices
                .OrderBy(i => MathF.Sin(sliceMidAnglesRad[i]))
                .ThenBy(i => side > 0 ? i : -i)
                .ToArray();

            var targetY = new float[ordered.Length];
            var blockH = new float[ordered.Length];
            for (int k = 0; k < ordered.Length; k++)
            {
                int idx = ordered[k];
                targetY[k] = pieCenter.Y + MathF.Sin(sliceMidAnglesRad[idx]) * (radius + 22f);
                blockH[k] = subHeights[sliceNodes[idx].Id];
            }

            // Vyřešit překryvy svislým odtlačením (push-down + centrování)
            var placedY = (float[])targetY.Clone();
            for (int k = 1; k < placedY.Length; k++)
            {
                float minY = placedY[k - 1] + (blockH[k - 1] + blockH[k]) * 0.5f + PieCalloutRowGap;
                if (placedY[k] < minY) placedY[k] = minY;
            }
            // Vycentrovat sloupec kolem středu koláče, pokud výrazně přetekl dolů
            float colTop = placedY[0] - blockH[0] * 0.5f;
            float colBot = placedY[^1] + blockH[^1] * 0.5f;
            float colMid = (colTop + colBot) * 0.5f;
            float desiredMid = targetY.Average();
            float shift = colBot - colTop > radius * 2.1f
                ? pieCenter.Y - colMid
                : desiredMid - colMid;
            for (int k = 0; k < placedY.Length; k++) placedY[k] += shift;

            float colEdgeX = side > 0 ? pieCenter.X + radius + PieCalloutGapX : pieCenter.X - radius - PieCalloutGapX;

            for (int k = 0; k < ordered.Length; k++)
            {
                int idx = ordered[k];
                var sn = sliceNodes[idx];
                var sb = Boxes[sn.Id];
                float bw = sb.Bounds.Width, bh = sb.Bounds.Height;
                float cx = side > 0 ? colEdgeX + bw * 0.5f : colEdgeX - bw * 0.5f;
                var pos = sn.Offset.Move(cx, placedY[k]);
                var rect = SKRect.Create(pos.X - bw * 0.5f, pos.Y - bh * 0.5f, bw, bh);
                Boxes[sn.Id] = sb with { Bounds = rect };
                topMost = MathF.Min(topMost, rect.Top);
                bottomMost = MathF.Max(bottomMost, rect.Bottom);

                // Vodicí čára od obvodu výseče k boxu
                float ang = sliceMidAnglesRad[idx];
                var edgePt = new SKPoint(pieCenter.X + MathF.Cos(ang) * radius, pieCenter.Y + MathF.Sin(ang) * radius);
                var boxAnchor = new SKPoint(side > 0 ? rect.Left : rect.Right, rect.MidY);
                float elbowX = side > 0 ? MathF.Min(boxAnchor.X - 18f, edgePt.X + 26f) : MathF.Max(boxAnchor.X + 18f, edgePt.X - 26f);
                if (side > 0 && elbowX < pieCenter.X + radius + 12f) elbowX = pieCenter.X + radius + 16f;
                if (side < 0 && elbowX > pieCenter.X - radius - 12f) elbowX = pieCenter.X - radius - 16f;
                var elbowPt = new SKPoint(elbowX, boxAnchor.Y);
                PieLeaders.Add(new PieLeaderGuide(sn.Id, edgePt, elbowPt, boxAnchor, sliceColors[idx]));

                // Podtémata výseče ven od popisného boxu
                PlaceSliceSubtree(sn, rect, side, Visible, subHeights, ref topMost, ref bottomMost);
            }
        }

        PlaceColumn(rightIndices, 1);
        PlaceColumn(leftIndices, -1);

        // 4. Kořen jako nadpis nad celým koláčovým grafem
        var rootBox = Boxes[root.Id];
        var rr = rootBox.Bounds;
        var rootPos = root.Offset.Move(0f, topMost - 30f - rr.Height * 0.5f);
        rr = SKRect.Create(rootPos.X - rr.Width * 0.5f, rootPos.Y - rr.Height * 0.5f, rr.Width, rr.Height);
        Boxes[root.Id] = rootBox with { Bounds = rr };

        // 5. Volná témata přehledně pod grafem
        float freeY = bottomMost + 44f;
        foreach (var fr in freeRoots)
        {
            var fb = Boxes[fr.Id];
            var frRect = fb.Bounds;
            var pos = fr.Offset.Move(0f, freeY + frRect.Height * 0.5f);
            frRect = SKRect.Create(pos.X - frRect.Width * 0.5f, pos.Y - frRect.Height * 0.5f, frRect.Width, frRect.Height);
            Boxes[fr.Id] = fb with { Bounds = frRect };
            freeY = frRect.Bottom + 16f;
            foreach (var k in Visible(fr))
            {
                var kb = Boxes[k.Id];
                var kr = SKRect.Create(frRect.Left + 24f, freeY, kb.Bounds.Width, kb.Bounds.Height);
                Boxes[k.Id] = kb with { Bounds = kr };
                freeY = kr.Bottom + 12f;
            }
        }
    }

    private void PlaceSliceSubtree(
        Node parent,
        SKRect parentRect,
        int side,
        Func<Node, Node[]> visible,
        Dictionary<Guid, float> subHeights,
        ref float topMost,
        ref float bottomMost)
    {
        var kids = visible(parent);
        if (kids.Length == 0) return;

        float totalH = kids.Sum(k => subHeights[k.Id]) + PieSubGapY * (kids.Length - 1);
        float curY = parentRect.MidY - totalH * 0.5f;

        foreach (var child in kids)
        {
            var cb = Boxes[child.Id];
            float cw = cb.Bounds.Width, ch = cb.Bounds.Height;
            float blockH = subHeights[child.Id];
            float cx = side > 0
                ? parentRect.Right + PieSubGapX + cw * 0.5f
                : parentRect.Left - PieSubGapX - cw * 0.5f;
            float cy = curY + blockH * 0.5f;
            var pos = child.Offset.Move(cx, cy);
            var rect = SKRect.Create(pos.X - cw * 0.5f, pos.Y - ch * 0.5f, cw, ch);
            Boxes[child.Id] = cb with { Bounds = rect };
            topMost = MathF.Min(topMost, rect.Top);
            bottomMost = MathF.Max(bottomMost, rect.Bottom);

            var fromPt = new SKPoint(side > 0 ? parentRect.Right : parentRect.Left, parentRect.MidY);
            var toPt = new SKPoint(side > 0 ? rect.Left : rect.Right, rect.MidY);
            Edges[child.Id] = new EdgeVisual(parent.Id, child.Id, fromPt, toPt, Vertical: false, BusCoord: (fromPt.X + toPt.X) * 0.5f);

            PlaceSliceSubtree(child, rect, side, visible, subHeights, ref topMost, ref bottomMost);
            curY += blockH + PieSubGapY;
        }
    }
}
