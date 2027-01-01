using System.Collections.Concurrent;
using System.Globalization;
using SkiaSharp;

namespace RadimHub.Mastermind;

internal sealed record Box(Node Node, string[] Lines, float LineHeight, SKRect Bounds, bool HasChildren, NodeCardMetrics Card, Style ResolvedStyle)
{
    private static readonly ConcurrentDictionary<(string Family, bool Bold, bool Italic), SKTypeface> Typefaces = new();

    public static string Badges(Node node, ViewMode mode = ViewMode.Standard) => NodeCardLayout.BuildBadges(node, mode);

    public float Extra => Card.TopExtraHeight;

    public Position Center => new(Bounds.MidX, Bounds.MidY);

    public static SKTypeface TypefaceFor(string family, bool bold = false, bool italic = false) =>
        Typefaces.GetOrAdd((family, bold, italic), static key => SKTypeface.FromFamilyName(key.Family,
            key.Bold ? SKFontStyleWeight.Bold : SKFontStyleWeight.Normal, SKFontStyleWidth.Normal,
            key.Italic ? SKFontStyleSlant.Italic : SKFontStyleSlant.Upright));

    public static SKFont FontFor(Style s) =>
        new(TypefaceFor(s.Family, s.Bold, s.Italic), s.Size) { Subpixel = true, LinearMetrics = true };

    public static Box Measure(Node n, bool children, ViewMode viewMode = ViewMode.Standard, Style? resolvedStyle = null, string? pieShareText = null)
    {
        var s = resolvedStyle ?? n.Style;
        using var font = FontFor(s);
        var lines = new List<string>();
        foreach (var paragraph in n.Text.ReplaceLineEndings("\n").Split('\n'))
        {
            string line = "";
            if (!s.Wrap) line = paragraph;
            else
            {
                var elements = StringInfo.GetTextElementEnumerator(paragraph);
                while (elements.MoveNext())
                {
                    var next = elements.GetTextElement();
                    if (line.Length > 0 && font.MeasureText(line + next) > Math.Max(220, s.Size * 9))
                    {
                        int cut = line.LastIndexOf(' ') + 1;
                        if (cut == 0) cut = line.Length;
                        lines.Add(line[..cut]);
                        line = line[cut..];
                    }
                    line += next;
                }
            }
            lines.Add(line);
        }
        float height = font.Spacing;
        float titleWidth = Math.Max(32, lines.Max(l => font.MeasureText(l)));
        var card = NodeCardLayout.Measure(n, viewMode, titleWidth, s, pieShareText);
        float w = card.RequiredContentWidth + 2 * s.Padding + s.Weight + 8;
        float h = height * lines.Count + 2 * s.Padding + s.Weight + card.TopExtraHeight + card.BottomExtraHeight;
        (w, h) = NodeShapes.ExpandBounds(s.Shape, w, h);
        return new(n, lines.ToArray(), height, SKRect.Create(w, h), children, card, s);
    }

    public float Radius => ResolvedStyle.Shape switch
    {
        Shape.Rectangle => 0, Shape.Capsule => Math.Min(Bounds.Height, Bounds.Width) / 2, _ => 12
    };

    public bool Contains(SKPoint p) => NodeShapes.Contains(ResolvedStyle.Shape, Bounds, Radius, p);
}

internal sealed partial class Geometry
{
    public Dictionary<Guid, Box> Boxes { get; } = [];
    public Dictionary<Guid, Style> ResolvedStyles { get; } = [];
    public HashSet<Guid> Hanging { get; } = [];
    public Dictionary<Guid, Structure> EffectiveLayouts { get; } = [];
    public List<SpineGuide> Spines { get; } = [];
    public List<RingGuide> Rings { get; } = [];
    public Dictionary<Guid, EdgeVisual> Edges { get; } = [];
    private readonly Structure mapLayout;
    private readonly ProcessDirection mapDirection;
    private readonly Dictionary<Relation, SKRect> relationLabels = [];
    private readonly Dictionary<Relation, ConnectorPath> relationPaths = [];
    public SKRect Bounds
    {
        get
        {
            var rect = Boxes.Values.Select(b => b.Bounds)
                .Concat(relationLabels.Values)
                .Concat(GraphicVisuals.Values.Select(v => v.Bounds))
                .Aggregate(SKRect.Union);
            foreach (var (rel, conn) in relationPaths)
            {
                if (ConnectorGeometry.IsDefaultLegacyRelation(rel)) continue;
                foreach (var pt in conn.Points)
                    rect = SKRect.Union(rect, new SKRect(pt.X - 6f, pt.Y - 6f, pt.X + 6f, pt.Y + 6f));
            }
            foreach (var edge in ProcessEdges.Values)
            {
                foreach (var pt in edge.Path.Points)
                    rect = SKRect.Union(rect, new SKRect(pt.X - 6f, pt.Y - 6f, pt.X + 6f, pt.Y + 6f));
                if (!edge.LabelBounds.IsEmpty)
                    rect = SKRect.Union(rect, edge.LabelBounds);
            }
            foreach (var q in MatrixQuadrants)
                rect = SKRect.Union(rect, q.CardBounds);
            foreach (var ax in MatrixAxes)
                rect = SKRect.Union(rect, new SKRect(ax.Anchor.X - 36f, ax.Anchor.Y - 18f, ax.Anchor.X + 36f, ax.Anchor.Y + 18f));
            foreach (var arc in CycleArcs)
            {
                for (int i = 0; i <= 6; i++)
                {
                    float a = arc.StartAngleRad + arc.SweepAngleRad * (i / 6f);
                    float px = arc.Center.X + MathF.Cos(a) * arc.Radius;
                    float py = arc.Center.Y + MathF.Sin(a) * arc.Radius;
                    rect = SKRect.Union(rect, new SKRect(px - 10f, py - 10f, px + 10f, py + 10f));
                }
            }
            foreach (var spine in Spines)
            {
                rect = SKRect.Union(rect, new SKRect(
                    MathF.Min(spine.Start.X, spine.End.X),
                    MathF.Min(spine.Start.Y, spine.End.Y),
                    MathF.Max(spine.Start.X, spine.End.X),
                    MathF.Max(spine.Start.Y, spine.End.Y)));
            }
            foreach (var vc in VennCircles)
                rect = SKRect.Union(rect, new SKRect(vc.Center.X - vc.Radius - 6f, vc.Center.Y - vc.Radius - 6f, vc.Center.X + vc.Radius + 6f, vc.Center.Y + vc.Radius + 6f));
            foreach (var cr in ConcentricRings)
                rect = SKRect.Union(rect, new SKRect(cr.Center.X - cr.OuterRadius - 6f, cr.Center.Y - cr.OuterRadius - 6f, cr.Center.X + cr.OuterRadius + 6f, cr.Center.Y + cr.OuterRadius + 6f));
            foreach (var ps in PieSlices)
                rect = SKRect.Union(rect, new SKRect(ps.Center.X - ps.Radius - 8f, ps.Center.Y - ps.Radius - 8f, ps.Center.X + ps.Radius + 8f, ps.Center.Y + ps.Radius + 8f));
            foreach (var br in FamilyBranches)
            {
                rect = SKRect.Union(rect, new SKRect(br.StemTop.X - 4f, MathF.Min(br.StemTop.Y, br.BusY) - 4f, br.StemTop.X + 4f, MathF.Max(br.StemTop.Y, br.BusY) + 4f));
                foreach (var ct in br.ChildTops)
                    rect = SKRect.Union(rect, new SKRect(ct.X - 4f, MathF.Min(ct.Y, br.BusY) - 4f, ct.X + 4f, MathF.Max(ct.Y, br.BusY) + 4f));
            }
            foreach (var v in GraphicVisuals.Values)
            {
                if (v.Arc is RadialArc arc)
                {
                    for (int i = 0; i <= 8; i++)
                    {
                        float a = arc.StartAngle + (arc.EndAngle - arc.StartAngle) * (i / 8f);
                        float px = arc.Center.X + MathF.Cos(a) * arc.Radius;
                        float py = arc.Center.Y + MathF.Sin(a) * arc.Radius;
                        rect = SKRect.Union(rect, new SKRect(px - 6f, py - 6f, px + 6f, py + 6f));
                    }
                }
            }
            return rect;
        }
    }
    public bool TryRelationLabel(Relation relation, out SKRect bounds) => relationLabels.TryGetValue(relation, out bounds);
    public Box? Hit(SKPoint p)
    {
        var box = Boxes.Values.LastOrDefault(b => b.Contains(p));
        if (box != null) return box;
        if (PieSlices.Count > 0 && HitPieSlice(p) is Guid sliceId && Boxes.TryGetValue(sliceId, out var sliceBox))
            return sliceBox;
        return null;
    }

    public static SKPoint Anchor(Box a, Box b, bool vertical) => vertical
        ? new(a.Center.X, a.Center.Y < b.Center.Y ? a.Bounds.Bottom : a.Bounds.Top)
        : new(a.Center.X < b.Center.X ? a.Bounds.Right : a.Bounds.Left, a.Center.Y);

    private ConnectorPath BuildRelationConnector(Relation edge, Box fromBox, Box toBox)
    {
        var route = edge.Route;
        var startSide = edge.StartSide;
        var endSide = edge.EndSide;
        if (mapLayout == Structure.Process && ProcessBackEdges.Contains(edge))
        {
            if (startSide == AnchorSide.Auto && endSide == AnchorSide.Auto)
                (startSide, endSide) = AutoProcessBackEdgeSides(fromBox, toBox, mapDirection == ProcessDirection.TopDown);
            if (ConnectorGeometry.IsDefaultLegacyRelation(edge))
                route = ConnectorRoute.Orthogonal;
        }
        return ConnectorGeometry.Build(fromBox, toBox, route, startSide, endSide, edge.BendOffset,
            preferVertical: mapLayout == Structure.Process && mapDirection == ProcessDirection.TopDown);
    }

    public bool TryRelationPath(Relation edge, out ConnectorPath path)
    {
        if (relationPaths.TryGetValue(edge, out path)) return true;
        path = default;
        if (!Boxes.TryGetValue(edge.From, out var a) || !Boxes.TryGetValue(edge.To, out var b)) return false;
        path = BuildRelationConnector(edge, a, b);
        return true;
    }

    public bool TryRelationCurve(Relation edge, out SKPoint start, out SKPoint control, out SKPoint end)
    {
        start = control = end = default;
        if (!TryRelationPath(edge, out var conn) || conn.Points.Length < 2) return false;
        start = conn.Points[0];
        control = conn.Control;
        end = conn.Points[^1];
        return true;
    }

    public bool HitRelationBendHandle(Relation edge, SKPoint point, float radius)
    {
        if (!TryRelationPath(edge, out var conn)) return false;
        float dx = point.X - conn.BendHandle.X, dy = point.Y - conn.BendHandle.Y;
        return dx * dx + dy * dy <= radius * radius;
    }

    public bool HitRelationLabel(Relation edge, SKPoint point) =>
        relationLabels.TryGetValue(edge, out var rect) && rect.Contains(point);

    public Relation? HitRelation(Map map, SKPoint point, float tolerance)
    {
        foreach (var edge in map.Relations.Reverse())
        {
            if (relationLabels.TryGetValue(edge, out var label) && label.Contains(point)) return edge;
            if (!TryRelationPath(edge, out var conn)) continue;
            if (ConnectorGeometry.HitTest(conn, point, tolerance)) return edge;
        }
        return null;
    }

    public static Map Switch(Map map, Structure layout)
    {
        if (!StructureRules.UsesManualPositions(layout)) return (map with { Layout = layout }).PruneGraphics();
        // Include hidden descendants so unfolding later retains their positions.
        var all = new Geometry(map, true);
        return (map with { Layout = layout, Nodes = map.Nodes.Select(n =>
            n with { Manual = n.Manual ?? all.Boxes[n.Id].Center }).ToArray() }).PruneGraphics();
    }

    public const float SiblingGap = 20f;
    public const float BranchGap = 38f;
    public const float VerticalGap = 64f;
    public const float HorizontalGap = 64f;
    public const float HangingIndent = 26f;
    public const float HangingRowGap = 14f;
    private const float OrgHorizontalLimit = 2400f;
    private const float OrgCompactLimit = 4200f;

    public Geometry(Map map, bool expand = false)
    {
        mapLayout = map.Layout;
        mapDirection = map.Direction;
        bool vertical = map.Layout == Structure.Organization;
        var children = map.Nodes.OrderBy(n => n.Order).ToLookup(n => n.ParentId);
        var spans = new Dictionary<Guid, float>();
        var hangHeight = new Dictionary<Guid, float>();
        var levelHeights = new Dictionary<(Guid Root, int Depth), float>();

        Node[] Visible(Node n) => n.Folded && !expand ? [] : children[n.Id].ToArray();
        float GapBetween(Node a, Node b) => Visible(a).Length > 0 || Visible(b).Length > 0 ? BranchGap : SiblingGap;

        float Total(Node[] nodes)
        {
            if (nodes.Length == 0) return 0;
            float sum = spans[nodes[0].Id];
            for (int i = 1; i < nodes.Length; i++)
                sum += GapBetween(nodes[i - 1], nodes[i]) + spans[nodes[i].Id];
            return sum;
        }

        ResolvedStyles = StyleResolver.ResolveSheet(map.Active);
        // Measure all boxes once so we can pick the optimal hanging depth for wide Organization charts.
        void MeasureBoxes(Node n)
        {
            var resolved = ResolvedStyles.TryGetValue(n.Id, out var rs) ? rs : n.Style;
            var box = Box.Measure(n, children.Contains(n.Id), map.ViewMode, resolved);
            Boxes.Add(n.Id, box);
            foreach (var child in Visible(n)) MeasureBoxes(child);
        }

        void ComputeSpans(Node n, Guid rootId, int depth, int hangDepth)
        {
            var kids = Visible(n);
            var box = Boxes[n.Id];
            bool childrenHang = vertical && depth >= hangDepth;
            if (vertical && depth <= hangDepth)
            {
                var key = (rootId, depth);
                levelHeights[key] = Math.Max(levelHeights.GetValueOrDefault(key), box.Bounds.Height);
            }
            foreach (var child in kids) ComputeSpans(child, rootId, depth + 1, hangDepth);
            if (childrenHang)
            {
                float maxKidWidth = kids.Length == 0 ? 0 : kids.Max(c => spans[c.Id]);
                spans[n.Id] = Math.Max(box.Bounds.Width, kids.Length == 0 ? 0 : HangingIndent + maxKidWidth);
                hangHeight[n.Id] = box.Bounds.Height + (kids.Length == 0 ? 0 : kids.Sum(c => HangingRowGap + hangHeight[c.Id]));
            }
            else
            {
                spans[n.Id] = Math.Max(vertical ? box.Bounds.Width : box.Bounds.Height, Total(kids));
                hangHeight[n.Id] = box.Bounds.Height;
            }
        }

        void PlaceHanging(Node n, float leftX, float topY)
        {
            var box = Boxes[n.Id];
            var r = box.Bounds;
            var center = n.Offset.Move(leftX + r.Width / 2f, topY + r.Height / 2f);
            r.Offset(center.X - r.Width / 2f, center.Y - r.Height / 2f);
            Boxes[n.Id] = box with { Bounds = r };
            float curY = r.Bottom + HangingRowGap;
            foreach (var child in Visible(n))
            {
                Hanging.Add(child.Id);
                PlaceHanging(child, r.Left + HangingIndent, curY);
                curY += hangHeight[child.Id] + HangingRowGap;
            }
        }

        void Place(Node n, float x, float y, Guid rootId, int depth, int hangDepth, float[]? levelTops, int side = 1)
        {
            var box = Boxes[n.Id];
            var r = box.Bounds;
            bool childrenHang = vertical && depth >= hangDepth;
            float baseX = childrenHang ? x - spans[n.Id] / 2f + r.Width / 2f : x;
            var center = StructureRules.UsesManualPositions(map.Layout)
                ? n.Manual!.Value
                : vertical && levelTops != null
                    ? n.Offset.Move(baseX, levelTops[depth] + r.Height / 2f)
                    : n.Offset.Move(x, y);
            r.Offset(center.X - r.Width / 2f, center.Y - r.Height / 2f);
            Boxes[n.Id] = box with { Bounds = r };
            var kids = Visible(n);
            if (childrenHang)
            {
                float curY = r.Bottom + HangingRowGap;
                foreach (var child in kids)
                {
                    Hanging.Add(child.Id);
                    PlaceHanging(child, r.Left + HangingIndent, curY);
                    curY += hangHeight[child.Id] + HangingRowGap;
                }
                return;
            }
            if (map.Layout == Structure.Mind && n.Id == map.RootId)
            {
                var sides = GraphicMembership.RootSides(map.Active);
                Side(kids.Where(child => sides[child.Id] == 1).ToArray(), 1);
                Side(kids.Where(child => sides[child.Id] == -1).ToArray(), -1);
            }
            else Side(kids, side);

            void Side(Node[] group, int direction)
            {
                if (group.Length == 0) return;
                float pos = (vertical ? center.X : center.Y) - Total(group) / 2f;
                for (int i = 0; i < group.Length; i++)
                {
                    var child = group[i];
                    var size = Boxes[child.Id].Bounds;
                    float mid = pos + spans[child.Id] / 2f;
                    if (vertical)
                        Place(child, mid, r.Bottom + VerticalGap + size.Height / 2f, rootId, depth + 1, hangDepth, levelTops);
                    else
                        Place(child, center.X + direction * (r.Width / 2f + HorizontalGap + size.Width / 2f), mid,
                            rootId, depth + 1, hangDepth, levelTops, direction);
                    if (i + 1 < group.Length) pos += spans[child.Id] + GapBetween(child, group[i + 1]);
                }
            }
        }

        if (map.Layout == Structure.Timeline)
        {
            LayoutTimeline(map, children, expand);
        }
        else if (map.Layout == Structure.Ishikawa)
        {
            LayoutIshikawa(map, children, expand);
        }
        else if (map.Layout == Structure.Radial)
        {
            LayoutRadial(map, children, expand);
        }
        else if (map.Layout == Structure.Process)
        {
            LayoutProcess(map, children, expand);
        }
        else if (map.Layout == Structure.Matrix)
        {
            LayoutMatrix(map, children, expand);
        }
        else if (map.Layout == Structure.Cycle)
        {
            LayoutCycle(map, children, expand);
        }
        else if (map.Layout == Structure.FamilyTree)
        {
            LayoutFamilyTree(map, children, expand);
        }
        else if (map.Layout == Structure.Venn)
        {
            LayoutVenn(map, children, expand);
        }
        else if (map.Layout == Structure.Concentric)
        {
            LayoutConcentric(map, children, expand);
        }
        else if (map.Layout == Structure.PieChart)
        {
            LayoutPieChart(map, children, expand);
        }
        else if (StructureRules.SupportsBranchLayout(map.Layout)
            && map.Nodes.Any(n => n.BranchLayout is { } b && StructureRules.IsValidBranchLayout(b)))
        {
            LayoutMixed(map, children, expand);
        }
        else
        foreach (var root in children[null])
        {
            MeasureBoxes(root);
            int hangDepth = int.MaxValue;
            if (vertical)
            {
                // Keep classic pure-horizontal Org Chart while width stays readable; compact deeper tiers on wide charts.
                ComputeSpans(root, root.Id, 0, int.MaxValue);
                if (spans[root.Id] > OrgHorizontalLimit)
                {
                    levelHeights.Clear();
                    ComputeSpans(root, root.Id, 0, 2);
                    hangDepth = 2;
                    if (spans[root.Id] > OrgCompactLimit)
                    {
                        levelHeights.Clear();
                        ComputeSpans(root, root.Id, 0, 1);
                        hangDepth = 1;
                    }
                }
            }
            else
            {
                ComputeSpans(root, root.Id, 0, int.MaxValue);
            }

            float[]? levelTops = null;
            if (vertical)
            {
                int maxDepth = levelHeights.Keys.Where(k => k.Root == root.Id).Select(k => k.Depth).DefaultIfEmpty(0).Max();
                levelTops = new float[maxDepth + 1];
                levelTops[0] = -Boxes[root.Id].Bounds.Height / 2f;
                for (int d = 0; d < maxDepth; d++)
                    levelTops[d + 1] = levelTops[d] + levelHeights[(root.Id, d)] + VerticalGap;
            }
            Place(root, 0, 0, root.Id, 0, hangDepth, levelTops);
        }
        BuildGraphics(map);
        using var font = Box.FontFor(new Style { Size = 14 });
        foreach (var relation in map.Relations)
        {
            if (!Boxes.TryGetValue(relation.From, out var fromBox) || !Boxes.TryGetValue(relation.To, out var toBox)) continue;
            var conn = BuildRelationConnector(relation, fromBox, toBox);
            relationPaths[relation] = conn;
            if (string.IsNullOrEmpty(relation.Label)) continue;
            var lines = relation.Label.ReplaceLineEndings("\n").Split('\n');
            float width = Math.Max(1, lines.Max(line => font.MeasureText(line))) + 12;
            float height = font.Spacing * lines.Length + 8;
            if (relation.LabelOffset != default)
            {
                relationLabels[relation] = SKRect.Create(
                    conn.MidPoint.X + relation.LabelOffset.X - width / 2f,
                    conn.MidPoint.Y + relation.LabelOffset.Y - height / 2f,
                    width, height);
                continue;
            }
            SKRect best = default;
            float bestOverlap = float.PositiveInfinity;
            var offsets = new (float dx, float dy)[]
            {
                (0f, -14f), (0f, 14f), (0f, -34f), (0f, 34f),
                (-56f, 0f), (56f, 0f), (-96f, 0f), (96f, 0f),
                (0f, -58f), (0f, 58f), (-140f, 0f), (140f, 0f),
                (-56f, -32f), (56f, -32f), (-56f, 32f), (56f, 32f)
            };
            float OverlapArea(SKRect rect, SKRect obstacle)
            {
                var inter = SKRect.Intersect(rect, obstacle);
                return inter.IsEmpty ? 0f : inter.Width * inter.Height;
            }
            IEnumerable<SKPoint> anchors;
            if (conn.Route == ConnectorRoute.Curve)
            {
                var a = conn.Points[0];
                var c = conn.Control;
                var b = conn.Points[^1];
                anchors = new[] { .5f, .35f, .65f, .2f, .8f }.Select(t => ConnectorGeometry.QuadAt(a, c, b, t));
            }
            else
            {
                anchors = [conn.MidPoint, conn.BendHandle];
            }
            foreach (var point in anchors)
            {
                foreach (var (dx, dy) in offsets)
                {
                    var candidate = SKRect.Create(point.X + dx - width / 2, point.Y + dy - height / 2, width, height);
                    float overlap = 0f;
                    foreach (var box in Boxes.Values)
                        overlap += OverlapArea(candidate, SKRect.Inflate(box.Bounds, 3f, 3f));
                    foreach (var v in GraphicVisuals.Values)
                    {
                        if (v.Object.Kind != GraphicKind.Boundary)
                            overlap += OverlapArea(candidate, SKRect.Inflate(v.Bounds, 2f, 2f));
                        else if (!v.TitleBounds.IsEmpty)
                            overlap += OverlapArea(candidate, SKRect.Inflate(v.TitleBounds, 3f, 2f));
                    }
                    foreach (var r in relationLabels.Values)
                        overlap += OverlapArea(candidate, SKRect.Inflate(r, 2f, 2f));
                    if (overlap < bestOverlap)
                    {
                        bestOverlap = overlap;
                        best = candidate;
                        if (overlap == 0f) goto Placed;
                    }
                }
            }
        Placed:
            relationLabels[relation] = best;
        }
    }
}
