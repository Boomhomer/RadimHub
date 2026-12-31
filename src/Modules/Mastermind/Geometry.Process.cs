using SkiaSharp;

namespace RadimHub.Mastermind;

internal sealed record ProcessEdge(
    Guid ParentId,
    Guid ChildId,
    ConnectorPath Path,
    int Color,
    int Thickness,
    Stroke Stroke,
    ArrowEnds Arrows,
    string Label,
    SKRect LabelBounds);

internal sealed partial class Geometry
{
    public Dictionary<Guid, ProcessEdge> ProcessEdges { get; } = [];
    public HashSet<Relation> ProcessBackEdges { get; } = [];
    public Dictionary<Guid, int> ProcessLayers { get; } = [];

    private const float ProcessLayerGap = 72f;
    private const float ProcessSlotGap = 48f;
    private const float ProcessComponentGap = 110f;

    public bool TryProcessEdge(Guid childId, out ProcessEdge edge) => ProcessEdges.TryGetValue(childId, out edge!);

    public Guid? HitProcessEdge(SKPoint point, float tolerance)
    {
        foreach (var edge in ProcessEdges.Values)
        {
            if (!edge.LabelBounds.IsEmpty && edge.LabelBounds.Contains(point)) return edge.ChildId;
            if (ConnectorGeometry.HitTest(edge.Path, point, tolerance)) return edge.ChildId;
        }
        return null;
    }

    public bool HitProcessEdgeBendHandle(Guid childId, SKPoint point, float radius)
    {
        if (!ProcessEdges.TryGetValue(childId, out var edge)) return false;
        float dx = point.X - edge.Path.BendHandle.X, dy = point.Y - edge.Path.BendHandle.Y;
        return dx * dx + dy * dy <= radius * radius;
    }

    public bool HitProcessEdgeLabel(Guid childId, SKPoint point) =>
        ProcessEdges.TryGetValue(childId, out var edge) && !edge.LabelBounds.IsEmpty && edge.LabelBounds.Contains(point);

    private void LayoutProcess(Map map, ILookup<Guid?, Node> children, bool expand)
    {
        bool topDown = map.Direction == ProcessDirection.TopDown;
        Node[] Visible(Node n) => n.Folded && !expand ? [] : children[n.Id].ToArray();

        // 1. Změřit všechny viditelné uzly (kořen a volné kořeny)
        var visibleList = new List<Node>();
        var visibleSet = new HashSet<Guid>();
        void MeasureAll(Node n)
        {
            if (!visibleSet.Add(n.Id)) return;
            var resolved = ResolvedStyles.TryGetValue(n.Id, out var rs) ? rs : n.Style;
            Boxes[n.Id] = Box.Measure(n, children.Contains(n.Id), map.ViewMode, resolved);
            EffectiveLayouts[n.Id] = Structure.Process;
            visibleList.Add(n);
            foreach (var c in Visible(n)) MeasureAll(c);
        }

        var roots = children[null].OrderBy(n => n.Id == map.RootId ? 0 : 1).ThenBy(n => n.Order).ToArray();
        foreach (var r in roots) MeasureAll(r);

        // 2. Sestavit orientované hrany (rodič->potomek + vztahy) a najít zpětné hrany (cykly)
        var adj = visibleList.ToDictionary(n => n.Id, _ => new List<(Guid To, Relation? Rel)>());
        var treeParents = new Dictionary<Guid, Guid>();
        foreach (var n in visibleList)
        {
            if (n.ParentId is Guid pid && visibleSet.Contains(pid))
            {
                adj[pid].Add((n.Id, null));
                treeParents[n.Id] = pid;
            }
        }
        foreach (var rel in map.Relations)
        {
            if (!visibleSet.Contains(rel.From) || !visibleSet.Contains(rel.To)) continue;
            var from = rel.Arrows == ArrowEnds.Start ? rel.To : rel.From;
            var to = rel.Arrows == ArrowEnds.Start ? rel.From : rel.To;
            adj[from].Add((to, rel));
        }

        // DFS pro označení zpětných hran (uzavírajících smyčku)
        var visiting = new HashSet<Guid>();
        var visited = new HashSet<Guid>();
        var dagEdges = visibleList.ToDictionary(n => n.Id, _ => new List<Guid>());
        var inDegree = visibleList.ToDictionary(n => n.Id, _ => 0);

        void Dfs(Guid u)
        {
            visiting.Add(u);
            foreach (var (v, rel) in adj[u])
            {
                if (rel != null && (visiting.Contains(v) || IsTreeAncestor(v, u, treeParents)))
                {
                    ProcessBackEdges.Add(rel);
                    continue;
                }
                dagEdges[u].Add(v);
                inDegree[v]++;
                if (!visited.Contains(v) && !visiting.Contains(v)) Dfs(v);
            }
            visiting.Remove(u);
            visited.Add(u);
        }

        foreach (var r in roots) if (!visited.Contains(r.Id)) Dfs(r.Id);
        foreach (var n in visibleList) if (!visited.Contains(n.Id)) Dfs(n.Id);

        // 3. Přiřazení vrstev nejdelší cestou v DAG (Kahnův topologický průchod)
        var queue = new Queue<Guid>();
        foreach (var n in visibleList)
        {
            ProcessLayers[n.Id] = 0;
            if (inDegree[n.Id] == 0) queue.Enqueue(n.Id);
        }
        var topo = new List<Guid>(visibleList.Count);
        var remIn = new Dictionary<Guid, int>(inDegree);
        while (queue.Count > 0)
        {
            var u = queue.Dequeue();
            topo.Add(u);
            int uLayer = ProcessLayers[u];
            foreach (var v in dagEdges[u])
            {
                if (ProcessLayers[v] < uLayer + 1) ProcessLayers[v] = uLayer + 1;
                if (--remIn[v] == 0) queue.Enqueue(v);
            }
        }
        // Bezpečnostní záchyt pro případ nepropojeného cyklu v relacích
        foreach (var n in visibleList)
        {
            if (remIn[n.Id] > 0)
            {
                int depth = 0;
                var cur = n.Id;
                while (treeParents.TryGetValue(cur, out var p) && depth < 256) { cur = p; depth++; }
                ProcessLayers[n.Id] = Math.Max(ProcessLayers[n.Id], depth);
            }
        }

        // Označit i případné vztahy vedoucí do stejné nebo nižší vrstvy jako zpětné hrany
        foreach (var rel in map.Relations)
        {
            if (!visibleSet.Contains(rel.From) || !visibleSet.Contains(rel.To)) continue;
            if (ProcessLayers[rel.To] <= ProcessLayers[rel.From])
                ProcessBackEdges.Add(rel);
        }

        // 4. Rozdělit podle kořenových komponent (aby volná témata nestála přes hlavní postup)
        var byId = visibleList.ToDictionary(n => n.Id);
        Guid RootOf(Guid id)
        {
            var cur = id;
            int guard = 0;
            while (treeParents.TryGetValue(cur, out var p) && guard++ < 256) cur = p;
            return cur;
        }

        var components = visibleList.GroupBy(n => RootOf(n.Id))
            .OrderBy(g => g.Key == map.RootId ? 0 : 1)
            .ThenBy(g => byId[g.Key].Order)
            .ToArray();

        float componentCrossCursor = 0f;

        foreach (var comp in components)
        {
            var compNodes = comp.ToArray();
            var layers = compNodes.GroupBy(n => ProcessLayers[n.Id]).OrderBy(g => g.Key).ToArray();
            var layerIndexOf = new Dictionary<Guid, float>();
            var orderedLayers = new List<Node[]>(layers.Length);

            // Pořadí ve vrstvě: podle pozice rodiče v předchozí vrstvě a pak podle Order sourozenců
            var parentsOf = compNodes.ToDictionary(n => n.Id, _ => new List<Guid>());
            foreach (var n in compNodes)
            {
                if (n.ParentId is Guid p && visibleSet.Contains(p) && RootOf(p) == comp.Key)
                    parentsOf[n.Id].Add(p);
            }
            foreach (var rel in map.Relations)
            {
                if (ProcessBackEdges.Contains(rel)) continue;
                if (visibleSet.Contains(rel.From) && visibleSet.Contains(rel.To)
                    && RootOf(rel.From) == comp.Key && RootOf(rel.To) == comp.Key
                    && ProcessLayers[rel.From] < ProcessLayers[rel.To])
                    parentsOf[rel.To].Add(rel.From);
            }

            foreach (var layerGroup in layers)
            {
                var sorted = layerGroup
                    .OrderBy(n =>
                    {
                        if (n.ParentId is Guid p && layerIndexOf.TryGetValue(p, out float pIdx)) return pIdx;
                        var ps = parentsOf[n.Id].Where(layerIndexOf.ContainsKey).ToArray();
                        return ps.Length > 0 ? ps.Average(id => layerIndexOf[id]) : 0f;
                    })
                    .ThenBy(n => n.Order)
                    .ToArray();
                for (int i = 0; i < sorted.Length; i++) layerIndexOf[sorted[i].Id] = i;
                orderedLayers.Add(sorted);
            }

            // Vypočítat hlavní (flow) a příčnou (cross) souřadnici pro vrstvy
            float flowCursor = 0f;
            var placedPos = new Dictionary<Guid, SKPoint>();
            float compMinCross = float.PositiveInfinity, compMaxCross = float.NegativeInfinity;

            for (int li = 0; li < orderedLayers.Count; li++)
            {
                var row = orderedLayers[li];
                float layerFlowSize = row.Max(n => topDown ? Boxes[n.Id].Bounds.Height : Boxes[n.Id].Bounds.Width);
                float flowCenter = flowCursor + layerFlowSize * 0.5f;

                float totalCross = row.Sum(n => topDown ? Boxes[n.Id].Bounds.Width : Boxes[n.Id].Bounds.Height)
                    + ProcessSlotGap * Math.Max(0, row.Length - 1);

                // Pokud má vrstva 1 uzel a jeho rodič je již umístěn a nemá jiné potomky v této vrstvě, zarovnat pod rodiče
                float crossStart;
                if (row.Length == 1 && row[0].ParentId is Guid pId && placedPos.TryGetValue(pId, out var pPos))
                {
                    float pCross = topDown ? pPos.X : pPos.Y;
                    crossStart = pCross - totalCross * 0.5f;
                }
                else if (row.Length > 1)
                {
                    // Zarovnat střed řady pod průměr rodičů (nebo pod 0)
                    var parentCrosses = row
                        .Where(n => n.ParentId is Guid p && placedPos.ContainsKey(p))
                        .Select(n => topDown ? placedPos[n.ParentId!.Value].X : placedPos[n.ParentId!.Value].Y)
                        .ToArray();
                    float anchorCross = parentCrosses.Length > 0 ? parentCrosses.Average() : 0f;
                    // Zvláštní případ: rozhodovací uzel s 2 větvemi (Ano dolů, Ne vpravo/dolů)
                    if (row.Length == 2 && row[0].ParentId == row[1].ParentId
                        && row[0].ParentId is Guid decId && Boxes[decId].ResolvedStyle.Shape == Shape.Decision
                        && placedPos.TryGetValue(decId, out var decPos))
                    {
                        float decCross = topDown ? decPos.X : decPos.Y;
                        float firstSize = topDown ? Boxes[row[0].Id].Bounds.Width : Boxes[row[0].Id].Bounds.Height;
                        // První větev (typicky Ano) přímo pod rozhodnutím, druhá (Ne) vpravo/dole
                        crossStart = decCross - firstSize * 0.5f;
                    }
                    else
                    {
                        crossStart = anchorCross - totalCross * 0.5f;
                    }
                }
                else
                {
                    crossStart = -totalCross * 0.5f;
                }

                float curCross = crossStart;
                foreach (var n in row)
                {
                    var b = Boxes[n.Id].Bounds;
                    float crossSize = topDown ? b.Width : b.Height;
                    float crossCenter = curCross + crossSize * 0.5f;
                    var pos = topDown ? new SKPoint(crossCenter, flowCenter) : new SKPoint(flowCenter, crossCenter);
                    placedPos[n.Id] = pos;
                    compMinCross = MathF.Min(compMinCross, curCross);
                    compMaxCross = MathF.Max(compMaxCross, curCross + crossSize);
                    curCross += crossSize + ProcessSlotGap;
                }

                flowCursor += layerFlowSize + ProcessLayerGap;
            }

            // Posunout komponentu vedle předchozí, aby se nekryly
            float compShiftCross = componentCrossCursor == 0f
                ? 0f
                : componentCrossCursor - compMinCross;
            if (float.IsFinite(compMaxCross))
                componentCrossCursor = (componentCrossCursor == 0f ? compMaxCross : componentCrossCursor + (compMaxCross - compMinCross)) + ProcessComponentGap;

            foreach (var n in compNodes)
            {
                var box = Boxes[n.Id];
                var r = box.Bounds;
                var p = placedPos[n.Id];
                float cx = topDown ? p.X + compShiftCross : p.X;
                float cy = topDown ? p.Y : p.Y + compShiftCross;
                var center = n.Offset.Move(cx, cy);
                r.Offset(center.X - r.Width * 0.5f, center.Y - r.Height * 0.5f);
                Boxes[n.Id] = box with { Bounds = r };
            }
        }

        // 5. Sestavit plnohodnotné šipky postupu (rodič -> potomek) se stejným vedením a popisky jako spojnice
        using var labelFont = Box.FontFor(new Style { Size = 14 });
        var placedEdgeLabels = new List<SKRect>();
        foreach (var n in visibleList)
        {
            if (n.ParentId is not Guid pid || !Boxes.TryGetValue(pid, out var parentBox)) continue;
            var childBox = Boxes[n.Id];
            var route = n.IncomingRoute ?? ConnectorRoute.Orthogonal;
            var startSide = n.IncomingStartSide;
            var endSide = n.IncomingEndSide;

            if (startSide == AnchorSide.Auto)
                startSide = AutoProcessStartSide(parentBox, childBox, topDown);
            if (endSide == AnchorSide.Auto)
                endSide = AutoProcessEndSide(parentBox, childBox, topDown, startSide);

            var path = ConnectorGeometry.Build(parentBox, childBox, route, startSide, endSide, n.IncomingBendOffset, preferVertical: topDown);
            int color = n.IncomingColor ?? childBox.ResolvedStyle.Line;
            int thickness = childBox.ResolvedStyle.Thickness;
            var stroke = n.IncomingStroke ?? Stroke.Solid;
            var arrows = n.IncomingArrows ?? ArrowEnds.End;
            string label = n.IncomingLabel ?? "";

            SKRect labelBounds = SKRect.Empty;
            if (!string.IsNullOrEmpty(label))
            {
                var lines = label.ReplaceLineEndings("\n").Split('\n');
                float lw = MathF.Max(1f, lines.Max(l => labelFont.MeasureText(l))) + 12f;
                float lh = labelFont.Spacing * lines.Length + 8f;
                if (n.IncomingLabelOffset != default)
                {
                    labelBounds = SKRect.Create(
                        path.MidPoint.X + n.IncomingLabelOffset.X - lw * 0.5f,
                        path.MidPoint.Y + n.IncomingLabelOffset.Y - lh * 0.5f,
                        lw, lh);
                }
                else
                {
                    labelBounds = PlaceProcessEdgeLabel(path, lw, lh, placedEdgeLabels);
                }
                placedEdgeLabels.Add(labelBounds);
            }

            ProcessEdges[n.Id] = new ProcessEdge(pid, n.Id, path, color, thickness, stroke, arrows, label, labelBounds);
        }
    }

    private static bool IsTreeAncestor(Guid candidateAncestor, Guid node, Dictionary<Guid, Guid> treeParents)
    {
        var cur = node;
        int guard = 0;
        while (treeParents.TryGetValue(cur, out var p) && guard++ < 256)
        {
            if (p == candidateAncestor) return true;
            cur = p;
        }
        return false;
    }

    private static AnchorSide AutoProcessStartSide(Box parent, Box child, bool topDown)
    {
        if (parent.ResolvedStyle.Shape == Shape.Decision)
        {
            if (topDown)
            {
                if (child.Center.X > parent.Bounds.Right + 10f) return AnchorSide.Right;
                if (child.Center.X < parent.Bounds.Left - 10f) return AnchorSide.Left;
                return AnchorSide.Bottom;
            }
            if (child.Center.Y > parent.Bounds.Bottom + 10f) return AnchorSide.Bottom;
            if (child.Center.Y < parent.Bounds.Top - 10f) return AnchorSide.Top;
            return AnchorSide.Right;
        }
        return topDown ? AnchorSide.Bottom : AnchorSide.Right;
    }

    private static AnchorSide AutoProcessEndSide(Box parent, Box child, bool topDown, AnchorSide startSide)
    {
        if (topDown)
        {
            if (child.Bounds.Top >= parent.Bounds.MidY) return AnchorSide.Top;
            return startSide == AnchorSide.Right ? AnchorSide.Left : AnchorSide.Right;
        }
        if (child.Bounds.Left >= parent.Bounds.MidX) return AnchorSide.Left;
        return startSide == AnchorSide.Bottom ? AnchorSide.Top : AnchorSide.Bottom;
    }

    internal static (AnchorSide Start, AnchorSide End) AutoProcessBackEdgeSides(Box from, Box to, bool topDown)
    {
        if (topDown)
        {
            bool fromRight = from.Center.X >= to.Center.X;
            bool above = to.Center.Y < from.Bounds.Top - 10f;
            if (above && MathF.Abs(from.Center.X - to.Center.X) > 24f)
                return (AnchorSide.Top, fromRight ? AnchorSide.Right : AnchorSide.Left);
            return fromRight ? (AnchorSide.Right, AnchorSide.Right) : (AnchorSide.Left, AnchorSide.Left);
        }
        bool fromBelow = from.Center.Y >= to.Center.Y;
        bool left = to.Center.X < from.Bounds.Left - 10f;
        if (left && MathF.Abs(from.Center.Y - to.Center.Y) > 24f)
            return (AnchorSide.Left, fromBelow ? AnchorSide.Bottom : AnchorSide.Top);
        return fromBelow ? (AnchorSide.Bottom, AnchorSide.Bottom) : (AnchorSide.Top, AnchorSide.Top);
    }

    private SKRect PlaceProcessEdgeLabel(ConnectorPath path, float width, float height, List<SKRect> existing)
    {
        var candidates = new (float dx, float dy)[]
        {
            (0f, 0f), (0f, -14f), (0f, 14f), (-26f, 0f), (26f, 0f),
            (-32f, -16f), (32f, -16f), (-32f, 16f), (32f, 16f)
        };
        float OverlapArea(SKRect a, SKRect b)
        {
            var i = SKRect.Intersect(a, b);
            return i.IsEmpty ? 0f : i.Width * i.Height;
        }
        SKRect best = SKRect.Create(path.MidPoint.X - width * 0.5f, path.MidPoint.Y - height * 0.5f, width, height);
        float bestOverlap = float.PositiveInfinity;
        foreach (var anchor in new[] { path.MidPoint, path.BendHandle })
        {
            foreach (var (dx, dy) in candidates)
            {
                var cand = SKRect.Create(anchor.X + dx - width * 0.5f, anchor.Y + dy - height * 0.5f, width, height);
                float overlap = 0f;
                foreach (var box in Boxes.Values)
                    overlap += OverlapArea(cand, SKRect.Inflate(box.Bounds, 3f, 3f));
                foreach (var other in existing)
                    overlap += OverlapArea(cand, SKRect.Inflate(other, 2f, 2f));
                if (overlap < bestOverlap)
                {
                    bestOverlap = overlap;
                    best = cand;
                    if (overlap == 0f) return best;
                }
            }
        }
        return best;
    }
}
