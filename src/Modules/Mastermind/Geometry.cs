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

    public static Box Measure(Node n, bool children, ViewMode viewMode = ViewMode.Standard, Style? resolvedStyle = null)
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
        var card = NodeCardLayout.Measure(n, viewMode, titleWidth, s);
        float w = card.RequiredContentWidth + 2 * s.Padding + s.Weight + 8;
        float h = height * lines.Count + 2 * s.Padding + s.Weight + card.TopExtraHeight + card.BottomExtraHeight;
        if (s.Shape == Shape.Ellipse) { w *= 1.42f; h *= 1.42f; }
        if (s.Shape == Shape.Capsule) w += h * .65f;
        return new(n, lines.ToArray(), height, SKRect.Create(w, h), children, card, s);
    }

    public float Radius => ResolvedStyle.Shape switch
    {
        Shape.Rectangle => 0, Shape.Capsule => Math.Min(Bounds.Height, Bounds.Width) / 2, _ => 12
    };

    public bool Contains(SKPoint p)
    {
        if (!Bounds.Contains(p)) return false;
        float x = Math.Abs(p.X - Bounds.MidX), y = Math.Abs(p.Y - Bounds.MidY);
        if (ResolvedStyle.Shape == Shape.Ellipse)
            return Math.Pow(2 * x / Bounds.Width, 2) + Math.Pow(2 * y / Bounds.Height, 2) <= 1;
        return Math.Pow(Math.Max(0, x - Bounds.Width / 2 + Radius), 2)
            + Math.Pow(Math.Max(0, y - Bounds.Height / 2 + Radius), 2) <= Radius * Radius;
    }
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
    private readonly Dictionary<Relation, SKRect> relationLabels = [];
    public SKRect Bounds
    {
        get
        {
            var rect = Boxes.Values.Select(b => b.Bounds)
                .Concat(relationLabels.Values)
                .Concat(GraphicVisuals.Values.Select(v => v.Bounds))
                .Aggregate(SKRect.Union);
            foreach (var spine in Spines)
            {
                rect = SKRect.Union(rect, new SKRect(
                    MathF.Min(spine.Start.X, spine.End.X),
                    MathF.Min(spine.Start.Y, spine.End.Y),
                    MathF.Max(spine.Start.X, spine.End.X),
                    MathF.Max(spine.Start.Y, spine.End.Y)));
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
    public Box? Hit(SKPoint p) => Boxes.Values.LastOrDefault(b => b.Contains(p));

    public static SKPoint Anchor(Box a, Box b, bool vertical) => vertical
        ? new(a.Center.X, a.Center.Y < b.Center.Y ? a.Bounds.Bottom : a.Bounds.Top)
        : new(a.Center.X < b.Center.X ? a.Bounds.Right : a.Bounds.Left, a.Center.Y);

    public bool TryRelationCurve(Relation edge, out SKPoint start, out SKPoint control, out SKPoint end)
    {
        start = control = end = default;
        if (!Boxes.TryGetValue(edge.From, out var a) || !Boxes.TryGetValue(edge.To, out var b)) return false;
        bool vertical = Math.Abs(a.Center.Y - b.Center.Y) > Math.Abs(a.Center.X - b.Center.X);
        start = Anchor(a, b, vertical);
        end = Anchor(b, a, vertical);
        control = new((start.X + end.X) / 2f + (vertical ? 48f : 0f), (start.Y + end.Y) / 2f - (vertical ? 0f : 48f));
        return true;
    }

    public Relation? HitRelation(Map map, SKPoint point, float tolerance)
    {
        float maxDistSq = tolerance * tolerance;
        foreach (var edge in map.Relations.Reverse())
        {
            if (relationLabels.TryGetValue(edge, out var label) && label.Contains(point)) return edge;
            if (!TryRelationCurve(edge, out var p0, out var p1, out var p2)) continue;
            var prev = p0;
            const int steps = 20;
            for (int i = 1; i <= steps; i++)
            {
                float t = i / (float)steps;
                float u = 1f - t;
                var cur = new SKPoint(
                    u * u * p0.X + 2f * u * t * p1.X + t * t * p2.X,
                    u * u * p0.Y + 2f * u * t * p1.Y + t * t * p2.Y);
                if (DistanceSqToSegment(point, prev, cur) <= maxDistSq) return edge;
                prev = cur;
            }
        }
        return null;
    }

    private static float DistanceSqToSegment(SKPoint p, SKPoint a, SKPoint b)
    {
        float dx = b.X - a.X, dy = b.Y - a.Y;
        float lenSq = dx * dx + dy * dy;
        float t = lenSq < 1e-6f ? 0f : Math.Clamp(((p.X - a.X) * dx + (p.Y - a.Y) * dy) / lenSq, 0f, 1f);
        float px = a.X + t * dx - p.X, py = a.Y + t * dy - p.Y;
        return px * px + py * py;
    }

    public static Map Switch(Map map, Structure layout)
    {
        if (layout != Structure.Free) return (map with { Layout = layout }).PruneGraphics();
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
            var center = map.Layout == Structure.Free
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
            if (string.IsNullOrEmpty(relation.Label) || !TryRelationCurve(relation, out var a, out var c, out var b)) continue;
            var lines = relation.Label.ReplaceLineEndings("\n").Split('\n');
            float width = Math.Max(1, lines.Max(line => font.MeasureText(line))) + 12;
            float height = font.Spacing * lines.Length + 8;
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
            foreach (float t in new[] { .5f, .35f, .65f, .2f, .8f })
            {
                float u = 1 - t;
                var point = new SKPoint(u * u * a.X + 2 * u * t * c.X + t * t * b.X,
                    u * u * a.Y + 2 * u * t * c.Y + t * t * b.Y);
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
