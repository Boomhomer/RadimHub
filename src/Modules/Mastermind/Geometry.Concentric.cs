using SkiaSharp;

namespace RadimHub.Mastermind;

internal sealed record ConcentricRingGuide(
    Guid LayerNodeId,
    SKPoint Center,
    float InnerRadius,
    float OuterRadius,
    int AccentRgb);

internal sealed partial class Geometry
{
    public List<ConcentricRingGuide> ConcentricRings { get; } = [];
    public HashSet<Guid> ConcentricSuppressedParentEdges { get; } = [];

    private const float ConcentricMinBandWidth = 96f;
    private const float ConcentricCoreMargin = 28f;

    private void LayoutConcentric(Map map, ILookup<Guid?, Node> children, bool expand)
    {
        Node[] Visible(Node n) => n.Folded && !expand ? [] : children[n.Id].ToArray();

        void MeasureAll(Node n)
        {
            var resolved = ResolvedStyles.TryGetValue(n.Id, out var rs) ? rs : n.Style;
            Boxes[n.Id] = Box.Measure(n, children.Contains(n.Id), map.ViewMode, resolved);
            EffectiveLayouts[n.Id] = Structure.Concentric;
            foreach (var c in Visible(n)) MeasureAll(c);
        }

        var root = map.Nodes.Single(n => n.Id == map.RootId);
        MeasureAll(root);
        var freeRoots = children[null].Where(n => n.Id != map.RootId).ToArray();
        foreach (var fr in freeRoots) MeasureAll(fr);

        var measuredSizes = Boxes.ToDictionary(kv => kv.Key, kv => new SKSize(kv.Value.Bounds.Width, kv.Value.Bounds.Height));
        int[] defaultAccents = [0x2563eb, 0x059669, 0xd97706, 0x7c3aed, 0xdb2777, 0x0891b2];

        // 1. Jádro (kořen) přesně ve středu (0, 0)
        var rootSize = measuredSizes[root.Id];
        var rootPos = root.Offset.Move(0f, 0f);
        var rootRect = SKRect.Create(rootPos.X - rootSize.Width * 0.5f, rootPos.Y - rootSize.Height * 0.5f, rootSize.Width, rootSize.Height);
        Boxes[root.Id] = Boxes[root.Id] with { Bounds = rootRect };
        var center = new SKPoint(rootRect.MidX, rootRect.MidY);
        RadialCenter = center;

        var layers = Visible(root);
        float coreRadius = MathF.Sqrt(rootSize.Width * rootSize.Width + rootSize.Height * rootSize.Height) * 0.5f + ConcentricCoreMargin;

        var allPlaced = new List<SKRect> { rootRect };
        float curInner = coreRadius;
        bool uniformLayerFill = layers.Length > 1 && layers.Select(l => Boxes[l.Id].ResolvedStyle.Fill).Distinct().Count() == 1;

        for (int i = 0; i < layers.Length; i++)
        {
            var layer = layers[i];
            ConcentricSuppressedParentEdges.Add(layer.Id);

            // Sesbírat všechna viditelná podtémata v této vrstvě
            var ringItems = new List<Node>();
            void CollectLayerItems(Node p)
            {
                foreach (var c in Visible(p))
                {
                    ConcentricSuppressedParentEdges.Add(c.Id);
                    ringItems.Add(c);
                    CollectLayerItems(c);
                }
            }
            CollectLayerItems(layer);

            var headerSize = measuredSizes[layer.Id];
            float maxItemH = ringItems.Count == 0 ? 0f : ringItems.Max(n => measuredSizes[n.Id].Height);
            float maxItemW = ringItems.Count == 0 ? 0f : ringItems.Max(n => measuredSizes[n.Id].Width);
            float bandWidth = MathF.Max(ConcentricMinBandWidth,
                MathF.Max(headerSize.Height + 44f, MathF.Max(maxItemH + 40f, maxItemW * 0.72f + 36f)));

            // Pokud je v mezikruží hodně položek, zvětšit poloměr, aby obvod stačil bez překryvů
            float totalArcNeeded = headerSize.Width + 44f + ringItems.Sum(n => MathF.Max(measuredSizes[n.Id].Width, measuredSizes[n.Id].Height) + 28f);
            float minMidRForCircumference = totalArcNeeded / (2f * MathF.PI);
            if (curInner + bandWidth * 0.5f < minMidRForCircumference)
                bandWidth = MathF.Max(bandWidth, (minMidRForCircumference - curInner) * 2f);

            float outerR = curInner + bandWidth;
            var layerPlaced = new List<SKRect>();

            for (int attempt = 0; attempt < 10; attempt++)
            {
                layerPlaced.Clear();
                float midR = (curInner + outerR) * 0.5f;

                // Hlavička vrstvy přesně nahoře (-PI/2)
                float headAngle = -MathF.PI * 0.5f;
                var hPos = layer.Offset.Move(center.X, center.Y - midR);
                var hRect = SKRect.Create(hPos.X - headerSize.Width * 0.5f, hPos.Y - headerSize.Height * 0.5f, headerSize.Width, headerSize.Height);
                Boxes[layer.Id] = Boxes[layer.Id] with { Bounds = hRect };
                RadialAngles[layer.Id] = headAngle;
                layerPlaced.Add(hRect);

                // Podtémata rozložit symetricky kolem zbytku kružnice (mimo horní sektor hlavičky)
                if (ringItems.Count > 0)
                {
                    float headerGuard = MathF.Max(0.32f, MathF.Atan2(headerSize.Width * 0.5f + 22f, MathF.Max(60f, midR)));
                    float startAngle = -MathF.PI * 0.5f + headerGuard;
                    float usableArc = MathF.Max(0.4f, 2f * MathF.PI - 2f * headerGuard);
                    for (int k = 0; k < ringItems.Count; k++)
                    {
                        var item = ringItems[k];
                        var isz = measuredSizes[item.Id];
                        float t = (k + 0.5f) / ringItems.Count;
                        float ang = startAngle + t * usableArc;
                        float ix = center.X + MathF.Cos(ang) * midR;
                        float iy = center.Y + MathF.Sin(ang) * midR;
                        var iPos = item.Offset.Move(ix, iy);
                        var iRect = SKRect.Create(iPos.X - isz.Width * 0.5f, iPos.Y - isz.Height * 0.5f, isz.Width, isz.Height);
                        Boxes[item.Id] = Boxes[item.Id] with { Bounds = iRect };
                        RadialAngles[item.Id] = ang;
                        layerPlaced.Add(iRect);
                    }
                }

                // Ověřit nulové kolize uvnitř vrstvy i vůči předchozím vrstvám
                bool collides = HasAnyOverlap(layerPlaced);
                if (!collides)
                {
                    foreach (var lr in layerPlaced)
                    {
                        if (allPlaced.Any(prev => prev.IntersectsWith(lr)))
                        {
                            collides = true;
                            break;
                        }
                    }
                }
                if (!collides) break;
                outerR += MathF.Max(46f, bandWidth * 0.35f);
            }

            allPlaced.AddRange(layerPlaced);
            var style = Boxes[layer.Id].ResolvedStyle;
            int accent = !uniformLayerFill && style.Fill is not (0xffffff or 0xf8fafc or 0x1e293b)
                ? style.Fill
                : !uniformLayerFill && style.Border != 0xcdd9e7
                    ? style.Border
                    : defaultAccents[i % defaultAccents.Length];
            ConcentricRings.Add(new ConcentricRingGuide(layer.Id, center, curInner, outerR, accent));
            curInner = outerR;
        }

        // Volná témata přehledně pod vnější kružnicí
        float freeY = center.Y + curInner + 56f;
        foreach (var fr in freeRoots)
        {
            var sz = measuredSizes[fr.Id];
            var pos = fr.Offset.Move(center.X, freeY + sz.Height * 0.5f);
            var rect = SKRect.Create(pos.X - sz.Width * 0.5f, pos.Y - sz.Height * 0.5f, sz.Width, sz.Height);
            Boxes[fr.Id] = Boxes[fr.Id] with { Bounds = rect };
            freeY = rect.Bottom + 16f;
            foreach (var k in Visible(fr))
            {
                var ksz = measuredSizes[k.Id];
                var kRect = SKRect.Create(rect.Left + 24f, freeY, ksz.Width, ksz.Height);
                Boxes[k.Id] = Boxes[k.Id] with { Bounds = kRect };
                freeY = kRect.Bottom + 12f;
            }
        }
    }
}
