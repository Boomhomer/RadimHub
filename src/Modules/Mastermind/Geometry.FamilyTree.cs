using SkiaSharp;

namespace RadimHub.Mastermind;

internal sealed record FamilyBridge(
    SKPoint Left,
    SKPoint Right,
    int ColorRgb);

internal sealed record FamilyBranchLink(
    SKPoint StemTop,
    float BusY,
    SKPoint[] ChildTops,
    int ColorRgb);

internal sealed partial class Geometry
{
    public List<FamilyBridge> FamilyBridges { get; } = [];
    public List<FamilyBranchLink> FamilyBranches { get; } = [];
    public HashSet<Guid> FamilySuppressedParentEdges { get; } = [];

    private const float FamilyPartnerGap = 32f;
    private const float FamilySiblingGap = 40f;
    private const float FamilyGenGap = 70f;
    private const float FamilyTreeGap = 80f;

    private sealed class FamilyUnit
    {
        public required Node Primary { get; init; }
        public required List<Node> Partners { get; init; }
        public required List<FamilyUnit> Children { get; init; }
        public float CoupleWidth { get; set; }
        public float CoupleHeight { get; set; }
        public float SubtreeWidth { get; set; }
        public int Depth { get; init; }
    }

    private void LayoutFamilyTree(Map map, ILookup<Guid?, Node> children, bool expand)
    {
        Node[] Visible(Node n) => n.Folded && !expand ? [] : children[n.Id].ToArray();

        // Sesbírat mapu partnerů (uzly s PartnerId odkazující na existující uzel)
        var byId = map.Nodes.ToDictionary(n => n.Id);
        var partnersOf = new Dictionary<Guid, List<Node>>();
        var attachedPartners = new HashSet<Guid>();
        foreach (var n in map.Nodes.OrderBy(n => n.Order))
        {
            if (n.PartnerId is Guid pid && pid != n.Id && byId.ContainsKey(pid))
            {
                // Vyhnout se oboustrannému cyklu: pokud má pid také PartnerId == n.Id, primární je ten s menším pořadím nebo RootId
                var target = byId[pid];
                bool targetIsSecondary = target.PartnerId == n.Id && (n.Id == map.RootId || (target.Id != map.RootId && n.Order < target.Order));
                if (targetIsSecondary) continue;
                if (!partnersOf.TryGetValue(pid, out var list))
                    partnersOf[pid] = list = [];
                list.Add(n);
                attachedPartners.Add(n.Id);
            }
        }

        // Rekurzivní sestavení stromu rodinných jednotek
        var visited = new HashSet<Guid>();

        void MeasureNode(Node n)
        {
            if (Boxes.ContainsKey(n.Id)) return;
            var resolved = ResolvedStyles.TryGetValue(n.Id, out var rs) ? rs : n.Style;
            bool hasKids = children[n.Id].Any(c => !attachedPartners.Contains(c.Id));
            Boxes[n.Id] = Box.Measure(n, hasKids, map.ViewMode, resolved);
            EffectiveLayouts[n.Id] = Structure.FamilyTree;
            FamilySuppressedParentEdges.Add(n.Id);
        }

        FamilyUnit BuildUnit(Node primary, int depth)
        {
            visited.Add(primary.Id);
            MeasureNode(primary);

            var unitPartners = new List<Node>();
            if (partnersOf.TryGetValue(primary.Id, out var pList))
            {
                foreach (var p in pList)
                {
                    if (visited.Add(p.Id))
                    {
                        MeasureNode(p);
                        unitPartners.Add(p);
                    }
                }
            }

            // Děti mohou být připojeny pod Primary (standard) nebo výjimečně pod partnerem
            var childNodes = new List<Node>();
            foreach (var c in Visible(primary))
                if (!attachedPartners.Contains(c.Id) && !visited.Contains(c.Id))
                    childNodes.Add(c);
            foreach (var p in unitPartners)
                foreach (var c in Visible(p))
                    if (!attachedPartners.Contains(c.Id) && !visited.Contains(c.Id))
                        childNodes.Add(c);

            var childUnits = new List<FamilyUnit>(childNodes.Count);
            foreach (var c in childNodes)
            {
                if (!visited.Contains(c.Id))
                    childUnits.Add(BuildUnit(c, depth + 1));
            }

            float coupleW = Boxes[primary.Id].Bounds.Width;
            float coupleH = Boxes[primary.Id].Bounds.Height;
            foreach (var p in unitPartners)
            {
                coupleW += FamilyPartnerGap + Boxes[p.Id].Bounds.Width;
                coupleH = MathF.Max(coupleH, Boxes[p.Id].Bounds.Height);
            }

            float kidsW = childUnits.Count == 0
                ? 0f
                : childUnits.Sum(u => u.SubtreeWidth) + FamilySiblingGap * (childUnits.Count - 1);

            return new FamilyUnit
            {
                Primary = primary,
                Partners = unitPartners,
                Children = childUnits,
                CoupleWidth = coupleW,
                CoupleHeight = coupleH,
                SubtreeWidth = MathF.Max(coupleW, kidsW),
                Depth = depth
            };
        }

        // Hlavní kořen + případné další nezávislé kořeny (které nejsou partnery někoho jiného)
        var rootNodes = new List<Node> { byId[map.RootId] };
        foreach (var top in children[null])
        {
            if (top.Id != map.RootId && !attachedPartners.Contains(top.Id))
                rootNodes.Add(top);
        }

        var forest = new List<FamilyUnit>();
        foreach (var r in rootNodes)
        {
            if (!visited.Contains(r.Id))
                forest.Add(BuildUnit(r, 0));
        }

        // Pojistka: případné uzly, které zůstaly mimo (např. skryté za partnerem)
        foreach (var n in map.Nodes.OrderBy(n => n.Order))
        {
            if (!visited.Contains(n.Id))
            {
                // Zkontroluj, zda předek není sbalený
                bool hiddenByFold = false;
                var cur = n.ParentId;
                int guard = 0;
                while (cur is Guid pid && byId.TryGetValue(pid, out var pNode) && guard++ < 256)
                {
                    if (pNode.Folded && !expand) { hiddenByFold = true; break; }
                    cur = pNode.ParentId;
                }
                if (!hiddenByFold)
                    forest.Add(BuildUnit(n, 0));
            }
        }

        // Výšky jednotlivých generací napříč lesem
        var genHeights = new Dictionary<int, float>();
        void CollectGenHeights(FamilyUnit u)
        {
            genHeights[u.Depth] = MathF.Max(genHeights.GetValueOrDefault(u.Depth), u.CoupleHeight);
            foreach (var c in u.Children) CollectGenHeights(c);
        }
        foreach (var tree in forest) CollectGenHeights(tree);

        int maxDepth = genHeights.Keys.DefaultIfEmpty(0).Max();
        var genTops = new float[maxDepth + 1];
        genTops[0] = 0f;
        for (int d = 0; d < maxDepth; d++)
            genTops[d + 1] = genTops[d] + genHeights.GetValueOrDefault(d) + FamilyGenGap;

        void PlaceUnit(FamilyUnit u, float centerX)
        {
            float rowMidY = genTops[u.Depth] + genHeights[u.Depth] * 0.5f;
            float curLeft = centerX - u.CoupleWidth * 0.5f;

            // Umístit primární osobu
            var pBox = Boxes[u.Primary.Id];
            var pr = pBox.Bounds;
            var pCenter = u.Primary.Offset.Move(curLeft + pr.Width * 0.5f, rowMidY);
            pr = SKRect.Create(pCenter.X - pr.Width * 0.5f, pCenter.Y - pr.Height * 0.5f, pr.Width, pr.Height);
            Boxes[u.Primary.Id] = pBox with { Bounds = pr };
            curLeft += pr.Width;

            var prevRight = pr;
            SKPoint? firstBridgeMid = null;
            int coupleColor = pBox.ResolvedStyle.Line;

            foreach (var partner in u.Partners)
            {
                curLeft += FamilyPartnerGap;
                var partBox = Boxes[partner.Id];
                var partRect = partBox.Bounds;
                var partCenter = partner.Offset.Move(curLeft + partRect.Width * 0.5f, rowMidY);
                partRect = SKRect.Create(partCenter.X - partRect.Width * 0.5f, partCenter.Y - partRect.Height * 0.5f, partRect.Width, partRect.Height);
                Boxes[partner.Id] = partBox with { Bounds = partRect };

                var leftPt = new SKPoint(prevRight.Right, (prevRight.MidY + partRect.MidY) * 0.5f);
                var rightPt = new SKPoint(partRect.Left, (prevRight.MidY + partRect.MidY) * 0.5f);
                FamilyBridges.Add(new FamilyBridge(leftPt, rightPt, coupleColor));
                firstBridgeMid ??= new SKPoint((leftPt.X + rightPt.X) * 0.5f, leftPt.Y);

                curLeft += partRect.Width;
                prevRight = partRect;
            }

            if (u.Children.Count == 0) return;

            float kidsTotalW = u.Children.Sum(c => c.SubtreeWidth) + FamilySiblingGap * (u.Children.Count - 1);
            float kidCursor = centerX - kidsTotalW * 0.5f;
            var childTops = new List<SKPoint>(u.Children.Count);

            foreach (var childUnit in u.Children)
            {
                float childCenterX = kidCursor + childUnit.SubtreeWidth * 0.5f;
                PlaceUnit(childUnit, childCenterX);
                var cb = Boxes[childUnit.Primary.Id].Bounds;
                childTops.Add(new SKPoint(cb.MidX, cb.Top));
                kidCursor += childUnit.SubtreeWidth + FamilySiblingGap;
            }

            var stemTop = firstBridgeMid ?? new SKPoint(pr.MidX, pr.Bottom);
            float minChildTop = childTops.Min(pt => pt.Y);
            float coupleBottom = MathF.Max(pr.Bottom, u.Partners.Count > 0 ? u.Partners.Max(p => Boxes[p.Id].Bounds.Bottom) : pr.Bottom);
            float busY = coupleBottom + (minChildTop - coupleBottom) * 0.5f;
            FamilyBranches.Add(new FamilyBranchLink(stemTop, busY, childTops.ToArray(), coupleColor));
        }

        float totalForestW = forest.Sum(t => t.SubtreeWidth) + FamilyTreeGap * Math.Max(0, forest.Count - 1);
        float forestCursor = -totalForestW * 0.5f;
        foreach (var tree in forest)
        {
            PlaceUnit(tree, forestCursor + tree.SubtreeWidth * 0.5f);
            forestCursor += tree.SubtreeWidth + FamilyTreeGap;
        }
    }
}
