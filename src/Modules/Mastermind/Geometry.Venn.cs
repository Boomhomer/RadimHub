using SkiaSharp;

namespace RadimHub.Mastermind;

internal sealed record VennCircleGuide(
    Guid CircleNodeId,
    SKPoint Center,
    float Radius,
    int AccentRgb);

internal sealed partial class Geometry
{
    public List<VennCircleGuide> VennCircles { get; } = [];
    public HashSet<Guid> VennSuppressedParentEdges { get; } = [];

    private const float VennMinRadius = 165f;
    private const float VennItemGap = 10f;

    private void LayoutVenn(Map map, ILookup<Guid?, Node> children, bool expand)
    {
        Node[] Visible(Node n) => n.Folded && !expand ? [] : children[n.Id].ToArray();

        void MeasureAll(Node n)
        {
            var resolved = ResolvedStyles.TryGetValue(n.Id, out var rs) ? rs : n.Style;
            Boxes[n.Id] = Box.Measure(n, children.Contains(n.Id), map.ViewMode, resolved);
            EffectiveLayouts[n.Id] = Structure.Venn;
            foreach (var c in Visible(n)) MeasureAll(c);
        }

        var root = map.Nodes.Single(n => n.Id == map.RootId);
        MeasureAll(root);
        var freeRoots = children[null].Where(n => n.Id != map.RootId).ToArray();
        foreach (var fr in freeRoots) MeasureAll(fr);

        var mainNodes = Visible(root);
        int circleCount = Math.Min(mainNodes.Length, 4);
        var circleNodes = mainNodes.Take(circleCount).ToArray();
        var overflowMain = mainNodes.Skip(circleCount).ToArray();

        var circleIdToIndex = new Dictionary<Guid, int>();
        for (int i = 0; i < circleCount; i++)
        {
            circleIdToIndex[circleNodes[i].Id] = i;
            VennSuppressedParentEdges.Add(circleNodes[i].Id);
        }

        // Rozdělit podtémata na běžná (uvnitř kruhu) a průniková (společná pro 2+ kruhů)
        var ownItems = Enumerable.Range(0, circleCount).Select(_ => new List<Node>()).ToArray();
        var intersectionBuckets = new Dictionary<string, (int[] CircleIndices, List<Node> Items)>(StringComparer.Ordinal);

        int[] DetectSharedCircles(Node item, int ownerIndex)
        {
            var linkedCircles = new SortedSet<int> { ownerIndex };
            foreach (var rel in map.Relations)
            {
                if (rel.From == item.Id && circleIdToIndex.TryGetValue(rel.To, out int toIdx))
                    linkedCircles.Add(toIdx);
                else if (rel.To == item.Id && circleIdToIndex.TryGetValue(rel.From, out int fromIdx))
                    linkedCircles.Add(fromIdx);
            }
            if (linkedCircles.Count >= 2)
                return linkedCircles.ToArray();

            bool markedShared = IsIntersectionMarker(item);
            if (markedShared && circleCount >= 2)
                return Enumerable.Range(0, circleCount).ToArray();

            return [];
        }

        void CollectCircleDescendants(Node parent, int ownerIndex)
        {
            foreach (var child in Visible(parent))
            {
                VennSuppressedParentEdges.Add(child.Id);
                var shared = DetectSharedCircles(child, ownerIndex);
                if (shared.Length >= 2)
                {
                    string key = string.Join(",", shared);
                    if (!intersectionBuckets.TryGetValue(key, out var bucket))
                        intersectionBuckets[key] = bucket = (shared, []);
                    bucket.Items.Add(child);
                }
                else
                {
                    ownItems[ownerIndex].Add(child);
                }
                CollectCircleDescendants(child, ownerIndex);
            }
        }

        for (int i = 0; i < circleCount; i++)
            CollectCircleDescendants(circleNodes[i], i);

        // Volný uzel propojený vztahem na 2+ kruhy nebo označený jako průnik jde také do průniku!
        var remainingFree = new List<Node>();
        foreach (var fr in freeRoots)
        {
            var linked = new SortedSet<int>();
            foreach (var rel in map.Relations)
            {
                if (rel.From == fr.Id && circleIdToIndex.TryGetValue(rel.To, out int toIdx))
                    linked.Add(toIdx);
                else if (rel.To == fr.Id && circleIdToIndex.TryGetValue(rel.From, out int fromIdx))
                    linked.Add(fromIdx);
            }
            if (linked.Count >= 2 || (IsIntersectionMarker(fr) && circleCount >= 2))
            {
                var arr = linked.Count >= 2 ? linked.ToArray() : Enumerable.Range(0, circleCount).ToArray();
                string key = string.Join(",", arr);
                if (!intersectionBuckets.TryGetValue(key, out var bucket))
                    intersectionBuckets[key] = bucket = (arr, []);
                bucket.Items.Add(fr);
                void CollectFreeIntersectionKids(Node p)
                {
                    foreach (var k in Visible(p))
                    {
                        VennSuppressedParentEdges.Add(k.Id);
                        bucket.Items.Add(k);
                        CollectFreeIntersectionKids(k);
                    }
                }
                CollectFreeIntersectionKids(fr);
            }
            else
            {
                remainingFree.Add(fr);
            }
        }

        // Uložit naměřené rozměry před iteračním hledáním poloměru bez překryvů
        var measuredSizes = Boxes.ToDictionary(kv => kv.Key, kv => new SKSize(kv.Value.Bounds.Width, kv.Value.Bounds.Height));
        int[] defaultAccents = [0x2563eb, 0x16a34a, 0xd97706, 0x7c3aed];

        // Relativní středy kruhů a vnější směry pro hlavičky a vlastní obsah
        (SKPoint OffsetFactor, SKPoint OuterDir)[] layoutSpec = circleCount switch
        {
            1 => [(new(0f, 0f), new(0f, -1f))],
            2 => [(new(-0.56f, 0f), new(-1f, 0f)), (new(0.56f, 0f), new(1f, 0f))],
            3 => [(new(0f, -0.48f), new(0f, -1f)), (new(-0.54f, 0.42f), new(-0.85f, 0.52f)), (new(0.54f, 0.42f), new(0.85f, 0.52f))],
            _ => [(new(-0.50f, -0.44f), new(-0.78f, -0.62f)), (new(0.50f, -0.44f), new(0.78f, -0.62f)),
                  (new(-0.50f, 0.44f), new(-0.78f, 0.62f)), (new(0.50f, 0.44f), new(0.78f, 0.62f))]
        };

        // Počáteční odhad poloměru z obsahu
        float radius = VennMinRadius;
        for (int i = 0; i < circleCount; i++)
        {
            float stackH = ownItems[i].Sum(n => measuredSizes[n.Id].Height) + Math.Max(0, ownItems[i].Count - 1) * VennItemGap;
            float maxW = ownItems[i].Count == 0 ? 0f : ownItems[i].Max(n => measuredSizes[n.Id].Width);
            radius = MathF.Max(radius, MathF.Max(stackH * 0.85f + 46f, maxW * 0.92f + 44f));
        }
        foreach (var (_, items) in intersectionBuckets.Values)
        {
            float stackH = items.Sum(n => measuredSizes[n.Id].Height) + Math.Max(0, items.Count - 1) * VennItemGap;
            float maxW = items.Count == 0 ? 0f : items.Max(n => measuredSizes[n.Id].Width);
            radius = MathF.Max(radius, MathF.Max(stackH * 0.95f + 56f, maxW * 1.15f + 40f));
        }

        var centers = new SKPoint[circleCount];
        float topMost = 0f;
        float rightMost = 0f;
        float bottomMost = 0f;

        for (int attempt = 0; attempt < 10; attempt++)
        {
            var placedRects = new List<SKRect>();
            topMost = float.PositiveInfinity;
            rightMost = float.NegativeInfinity;
            bottomMost = float.NegativeInfinity;

            for (int i = 0; i < circleCount; i++)
            {
                centers[i] = new SKPoint(layoutSpec[i].OffsetFactor.X * radius, layoutSpec[i].OffsetFactor.Y * radius);
                topMost = MathF.Min(topMost, centers[i].Y - radius);
                rightMost = MathF.Max(rightMost, centers[i].X + radius);
                bottomMost = MathF.Max(bottomMost, centers[i].Y + radius);
            }
            if (circleCount == 0)
            {
                topMost = 0f; rightMost = 0f; bottomMost = 0f;
            }

            // 1. Hlavičky kruhů mimo vlastní kruh ve směru OuterDir
            for (int i = 0; i < circleCount; i++)
            {
                var cn = circleNodes[i];
                var sz = measuredSizes[cn.Id];
                var dir = layoutSpec[i].OuterDir;
                float hx, hy;
                if (circleCount == 2)
                {
                    hx = centers[i].X + dir.X * radius * 0.28f;
                    hy = centers[i].Y - radius - sz.Height * 0.5f - 14f;
                }
                else if (circleCount == 3 && i == 0)
                {
                    hx = centers[i].X;
                    hy = centers[i].Y - radius - sz.Height * 0.5f - 14f;
                }
                else if (circleCount == 3)
                {
                    hx = centers[i].X + dir.X * (radius * 0.36f);
                    hy = centers[i].Y + radius + sz.Height * 0.5f + 14f;
                }
                else if (circleCount == 4)
                {
                    hx = centers[i].X + (i % 2 == 0 ? -radius * 0.32f : radius * 0.32f);
                    hy = i < 2
                        ? centers[i].Y - radius - sz.Height * 0.5f - 14f
                        : centers[i].Y + radius + sz.Height * 0.5f + 14f;
                }
                else
                {
                    hx = centers[i].X;
                    hy = centers[i].Y - radius - sz.Height * 0.5f - 14f;
                }

                var pos = cn.Offset.Move(hx, hy);
                var rect = SKRect.Create(pos.X - sz.Width * 0.5f, pos.Y - sz.Height * 0.5f, sz.Width, sz.Height);
                Boxes[cn.Id] = Boxes[cn.Id] with { Bounds = rect };
                placedRects.Add(rect);
                topMost = MathF.Min(topMost, rect.Top);
                rightMost = MathF.Max(rightMost, rect.Right);
                bottomMost = MathF.Max(bottomMost, rect.Bottom);
            }

            // 2. Vlastní položky uvnitř nepřekryté oblasti každého kruhu
            for (int i = 0; i < circleCount; i++)
            {
                var items = ownItems[i];
                if (items.Count == 0) continue;
                var dir = layoutSpec[i].OuterDir;
                float shift = circleCount == 1 ? 0f : radius * 0.36f;
                float anchorX = centers[i].X + dir.X * shift;
                float anchorY = centers[i].Y + dir.Y * shift;
                float totalH = items.Sum(n => measuredSizes[n.Id].Height) + (items.Count - 1) * VennItemGap;
                float curY = anchorY - totalH * 0.5f;
                foreach (var item in items)
                {
                    var sz = measuredSizes[item.Id];
                    var pos = item.Offset.Move(anchorX, curY + sz.Height * 0.5f);
                    var rect = SKRect.Create(pos.X - sz.Width * 0.5f, pos.Y - sz.Height * 0.5f, sz.Width, sz.Height);
                    Boxes[item.Id] = Boxes[item.Id] with { Bounds = rect };
                    placedRects.Add(rect);
                    curY += sz.Height + VennItemGap;
                }
            }

            // 3. Průnikové položky v těžišti příslušného průniku
            foreach (var (indices, items) in intersectionBuckets.Values)
            {
                float cx = indices.Average(idx => centers[idx].X);
                float cy = indices.Average(idx => centers[idx].Y);
                float totalH = items.Sum(n => measuredSizes[n.Id].Height) + (items.Count - 1) * VennItemGap;
                float curY = cy - totalH * 0.5f;
                foreach (var item in items)
                {
                    var sz = measuredSizes[item.Id];
                    var pos = item.Offset.Move(cx, curY + sz.Height * 0.5f);
                    var rect = SKRect.Create(pos.X - sz.Width * 0.5f, pos.Y - sz.Height * 0.5f, sz.Width, sz.Height);
                    Boxes[item.Id] = Boxes[item.Id] with { Bounds = rect };
                    placedRects.Add(rect);
                    curY += sz.Height + VennItemGap;
                }
            }

            // 4. Kořen jako nadpis nahoře nad celým diagramem
            var rootSize = measuredSizes[root.Id];
            var rootPos = root.Offset.Move(0f, topMost - 26f - rootSize.Height * 0.5f);
            var rootRect = SKRect.Create(rootPos.X - rootSize.Width * 0.5f, rootPos.Y - rootSize.Height * 0.5f, rootSize.Width, rootSize.Height);
            Boxes[root.Id] = Boxes[root.Id] with { Bounds = rootRect };
            placedRects.Add(rootRect);

            if (!HasAnyOverlap(placedRects)) break;
            radius *= 1.24f;
        }

        // Uložit kruhy jako vizuální vodiče
        for (int i = 0; i < circleCount; i++)
        {
            var style = Boxes[circleNodes[i].Id].ResolvedStyle;
            int accent = style.Fill is not (0xffffff or 0xf8fafc or 0x1e293b)
                ? style.Fill
                : style.Border != 0xcdd9e7
                    ? style.Border
                    : defaultAccents[i % defaultAccents.Length];
            VennCircles.Add(new VennCircleGuide(circleNodes[i].Id, centers[i], radius, accent));
        }

        // 5. Případné nadbytečné uzly (5.+ kategorie nebo nepřiřazená volná témata) přehledně vpravo
        float extraX = rightMost + 64f;
        float extraY = circleCount > 0 ? centers.Min(c => c.Y) - radius * 0.6f : 0f;
        void PlaceOverflowStack(Node node, float indent)
        {
            VennSuppressedParentEdges.Add(node.Id);
            var sz = measuredSizes[node.Id];
            var pos = node.Offset.Move(extraX + indent + sz.Width * 0.5f, extraY + sz.Height * 0.5f);
            var rect = SKRect.Create(pos.X - sz.Width * 0.5f, pos.Y - sz.Height * 0.5f, sz.Width, sz.Height);
            Boxes[node.Id] = Boxes[node.Id] with { Bounds = rect };
            extraY = rect.Bottom + VennItemGap;
            foreach (var k in Visible(node)) PlaceOverflowStack(k, indent + 18f);
        }
        foreach (var ov in overflowMain)
        {
            PlaceOverflowStack(ov, 0f);
            extraY += 12f;
        }
        foreach (var fr in remainingFree)
        {
            PlaceOverflowStack(fr, 0f);
            extraY += 12f;
        }
    }

    private static bool IsIntersectionMarker(Node n)
    {
        static bool Matches(string s) =>
            s.Contains("průnik", StringComparison.OrdinalIgnoreCase)
            || s.Contains("společn", StringComparison.OrdinalIgnoreCase)
            || s.Contains("sdílen", StringComparison.OrdinalIgnoreCase);

        if (Matches(n.Text) || Matches(n.Subtitle)) return true;
        return n.Tags.Any(t => Matches(t.Name));
    }
}
