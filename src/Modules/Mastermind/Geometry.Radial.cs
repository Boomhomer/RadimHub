using SkiaSharp;

namespace RadimHub.Mastermind;

internal readonly record struct RadialArc(SKPoint Center, float Radius, float StartAngle, float EndAngle);

internal sealed partial class Geometry
{
    public Dictionary<Guid, float> RadialAngles { get; } = [];
    public SKPoint RadialCenter { get; private set; }

    private const float RadialRingGap = 40f;
    private const float RadialSiblingGap = 18f;

    private static SKPoint PerimeterPoint(SKRect rect, float angle)
    {
        float cos = MathF.Cos(angle), sin = MathF.Sin(angle);
        float hw = rect.Width * 0.5f, hh = rect.Height * 0.5f;
        float tx = MathF.Abs(cos) > 1e-5f ? hw / MathF.Abs(cos) : float.PositiveInfinity;
        float ty = MathF.Abs(sin) > 1e-5f ? hh / MathF.Abs(sin) : float.PositiveInfinity;
        float t = MathF.Min(tx, ty);
        return new SKPoint(rect.MidX + cos * t, rect.MidY + sin * t);
    }

    private void LayoutRadial(Map map, ILookup<Guid?, Node> children, bool expand)
    {
        Node[] Visible(Node n) => n.Folded && !expand ? [] : children[n.Id].ToArray();

        void MeasureAll(Node n)
        {
            Boxes[n.Id] = Box.Measure(n, children.Contains(n.Id));
            EffectiveLayouts[n.Id] = Structure.Radial;
            foreach (var c in Visible(n)) MeasureAll(c);
        }

        float floatingOffsetX = 0f;
        foreach (var root in children[null])
        {
            MeasureAll(root);
            var leaves = new Dictionary<Guid, int>();
            var depths = new Dictionary<Guid, int>();
            var byDepth = new Dictionary<int, List<(Node Node, float Angle)>>();

            int CountLeaves(Node n, int depth)
            {
                depths[n.Id] = depth;
                var kids = Visible(n);
                int count = kids.Length == 0 ? 1 : kids.Sum(c => CountLeaves(c, depth + 1));
                leaves[n.Id] = count;
                return count;
            }

            int totalLeaves = CountLeaves(root, 0);

            void AssignAngles(Node n, float startAngle, float endAngle, int depth)
            {
                float mid = (startAngle + endAngle) * 0.5f;
                RadialAngles[n.Id] = mid;
                if (depth > 0)
                {
                    if (!byDepth.TryGetValue(depth, out var list))
                        byDepth[depth] = list = [];
                    list.Add((n, mid));
                }
                var kids = Visible(n);
                if (kids.Length == 0) return;
                float cursor = startAngle;
                int denom = Math.Max(1, leaves[n.Id]);
                foreach (var c in kids)
                {
                    float wedge = (endAngle - startAngle) * (leaves[c.Id] / (float)denom);
                    AssignAngles(c, cursor, cursor + wedge, depth + 1);
                    cursor += wedge;
                }
            }

            AssignAngles(root, -MathF.PI * 0.5f, MathF.PI * 1.5f, 0);

            var rootBox = Boxes[root.Id];
            var rr = rootBox.Bounds;
            var center = root.Offset.Move(floatingOffsetX, 0f);
            rr.Offset(center.X - rr.Width / 2f, center.Y - rr.Height / 2f);
            Boxes[root.Id] = rootBox with { Bounds = rr };
            if (root.Id == map.RootId) RadialCenter = new SKPoint(rr.MidX, rr.MidY);

            int maxDepth = byDepth.Count == 0 ? 0 : byDepth.Keys.Max();
            var ringRadii = new float[maxDepth + 1];
            var maxHalfDiag = new float[maxDepth + 1];
            maxHalfDiag[0] = MathF.Sqrt(rr.Width * rr.Width + rr.Height * rr.Height) * 0.5f;

            for (int d = 1; d <= maxDepth; d++)
            {
                if (!byDepth.TryGetValue(d, out var ring) || ring.Count == 0) continue;
                float diagMax = 0f;
                foreach (var (node, _) in ring)
                {
                    var b = Boxes[node.Id].Bounds;
                    float hd = MathF.Sqrt(b.Width * b.Width + b.Height * b.Height) * 0.5f;
                    if (hd > diagMax) diagMax = hd;
                }
                maxHalfDiag[d] = diagMax;

                // 1. Minimum radius for clean radial separation from previous ring
                float minR = ringRadii[d - 1] + maxHalfDiag[d - 1] + maxHalfDiag[d] + RadialRingGap;

                // 2. Exact AABB non-overlap across all pairs on ring d
                for (int i = 0; i < ring.Count; i++)
                {
                    var (ni, ai) = ring[i];
                    var bi = Boxes[ni.Id].Bounds;
                    float ci = MathF.Cos(ai), si = MathF.Sin(ai);
                    // Check nearby neighbors (wrapping around); for small rings check all pairs
                    int span = ring.Count <= 24 ? ring.Count - 1 : Math.Min(ring.Count - 1, 8);
                    for (int step = 1; step <= span; step++)
                    {
                        int j = (i + step) % ring.Count;
                        if (j <= i && ring.Count <= 24) continue;
                        var (nj, aj) = ring[j];
                        var bj = Boxes[nj.Id].Bounds;
                        float dx = MathF.Abs(MathF.Cos(aj) - ci);
                        float dy = MathF.Abs(MathF.Sin(aj) - si);
                        float reqX = (bi.Width + bj.Width) * 0.5f + RadialSiblingGap;
                        float reqY = (bi.Height + bj.Height) * 0.5f + RadialSiblingGap;
                        float rx = dx > 1e-4f ? reqX / dx : float.PositiveInfinity;
                        float ry = dy > 1e-4f ? reqY / dy : float.PositiveInfinity;
                        float pairR = MathF.Min(rx, ry);
                        if (float.IsFinite(pairR) && pairR > minR) minR = pairR;
                    }
                }

                ringRadii[d] = minR;
                Rings.Add(new RingGuide(new SKPoint(rr.MidX, rr.MidY), minR));
            }

            // Place all nodes on their respective concentric rings
            void PlaceRadialNode(Node n, int depth)
            {
                if (depth > 0)
                {
                    float ang = RadialAngles[n.Id];
                    float rad = ringRadii[depth];
                    var box = Boxes[n.Id];
                    var r = box.Bounds;
                    var pos = n.Offset.Move(rr.MidX + MathF.Cos(ang) * rad, rr.MidY + MathF.Sin(ang) * rad);
                    r.Offset(pos.X - r.Width / 2f, pos.Y - r.Height / 2f);
                    Boxes[n.Id] = box with { Bounds = r };

                    if (n.ParentId is Guid pid && Boxes.TryGetValue(pid, out var pBox))
                    {
                        float dirAngle = MathF.Atan2(r.MidY - pBox.Bounds.MidY, r.MidX - pBox.Bounds.MidX);
                        var from = PerimeterPoint(pBox.Bounds, dirAngle);
                        var to = PerimeterPoint(r, dirAngle + MathF.PI);
                        Edges[n.Id] = new EdgeVisual(pid, n.Id, from, to, Vertical: false, BusCoord: (from.X + to.X) * 0.5f, Straight: true);
                    }
                }
                foreach (var c in Visible(n)) PlaceRadialNode(c, depth + 1);
            }

            PlaceRadialNode(root, 0);
            floatingOffsetX += (maxDepth > 0 ? ringRadii[maxDepth] * 2f + maxHalfDiag[maxDepth] * 2f : rr.Width) + 180f;
        }
    }
}
