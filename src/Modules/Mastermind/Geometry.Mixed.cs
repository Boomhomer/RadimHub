using SkiaSharp;

namespace RadimHub.Mastermind;

internal sealed partial class Geometry
{
    private void LayoutMixed(Map map, ILookup<Guid?, Node> children, bool expand)
    {
        Node[] Visible(Node n) => n.Folded && !expand ? [] : children[n.Id].ToArray();
        float GapBetween(Node a, Node b) => Visible(a).Length > 0 || Visible(b).Length > 0 ? BranchGap : SiblingGap;

        var metrics = new Dictionary<Guid, SubtreeMetrics>();
        var mindSides = map.Layout == Structure.Mind ? GraphicMembership.RootSides(map.Active) : null;

        void MeasureBoxes(Node n)
        {
            Boxes[n.Id] = Box.Measure(n, children.Contains(n.Id), map.ViewMode);
            foreach (var c in Visible(n)) MeasureBoxes(c);
        }

        (Node[] Left, Node[] Right) SplitMindChildren(Node n, Node[] kids)
        {
            if (n.Id == map.RootId && mindSides != null)
            {
                return (
                    kids.Where(c => mindSides.TryGetValue(c.Id, out int s) && s == -1).ToArray(),
                    kids.Where(c => !mindSides.TryGetValue(c.Id, out int s) || s == 1).ToArray());
            }
            var left = new List<Node>();
            var right = new List<Node>();
            for (int i = 0; i < kids.Length; i++)
                if (i % 2 == 0) right.Add(kids[i]); else left.Add(kids[i]);
            return (left.ToArray(), right.ToArray());
        }

        float StackHeight(Node[] group)
        {
            if (group.Length == 0) return 0f;
            float sum = metrics[group[0].Id].Height;
            for (int i = 1; i < group.Length; i++)
                sum += GapBetween(group[i - 1], group[i]) + metrics[group[i].Id].Height;
            return sum;
        }

        float RowWidth(Node[] group)
        {
            if (group.Length == 0) return 0f;
            float sum = metrics[group[0].Id].Width;
            for (int i = 1; i < group.Length; i++)
                sum += GapBetween(group[i - 1], group[i]) + metrics[group[i].Id].Width;
            return sum;
        }

        SubtreeMetrics MeasureSubtree(Node n, Structure inheritedLayout, int dir)
        {
            var eff = StructureRules.ResolveBranchLayout(map.Layout, inheritedLayout, n.BranchLayout);
            EffectiveLayouts[n.Id] = eff;
            var r = Boxes[n.Id].Bounds;
            var kids = Visible(n);
            if (kids.Length == 0)
            {
                var leaf = new SubtreeMetrics(r.Width, r.Height, r.Width * 0.5f, r.Height * 0.5f, eff, dir);
                metrics[n.Id] = leaf;
                return leaf;
            }

            float minX = -r.Width * 0.5f, maxX = r.Width * 0.5f;
            float minY = -r.Height * 0.5f, maxY = r.Height * 0.5f;

            void UnionChild(float childLeft, float childTop, Node child, SubtreeMetrics cm)
            {
                float l = childLeft + child.Offset.X;
                float t = childTop + child.Offset.Y;
                if (l < minX) minX = l;
                if (t < minY) minY = t;
                if (l + cm.Width > maxX) maxX = l + cm.Width;
                if (t + cm.Height > maxY) maxY = t + cm.Height;
            }

            if (eff == Structure.Organization)
            {
                foreach (var c in kids) MeasureSubtree(c, eff, 1);
                float kidsW = RowWidth(kids);
                float cursorX = -kidsW * 0.5f;
                float childTop = r.Height * 0.5f + VerticalGap;
                for (int i = 0; i < kids.Length; i++)
                {
                    var c = kids[i];
                    var cm = metrics[c.Id];
                    UnionChild(cursorX, childTop, c, cm);
                    if (i + 1 < kids.Length) cursorX += cm.Width + GapBetween(c, kids[i + 1]);
                }
                var m = new SubtreeMetrics(maxX - minX, maxY - minY, -minX, -minY, eff, 0);
                metrics[n.Id] = m;
                return m;
            }

            void UnionHorizontalGroup(Node[] group, int direction)
            {
                if (group.Length == 0) return;
                float groupH = StackHeight(group);
                float cursorY = -groupH * 0.5f;
                for (int i = 0; i < group.Length; i++)
                {
                    var c = group[i];
                    var cm = metrics[c.Id];
                    float childLeft = direction > 0
                        ? r.Width * 0.5f + HorizontalGap
                        : -r.Width * 0.5f - HorizontalGap - cm.Width;
                    UnionChild(childLeft, cursorY, c, cm);
                    if (i + 1 < group.Length) cursorY += cm.Height + GapBetween(c, group[i + 1]);
                }
            }

            bool twoSidedMind = eff == Structure.Mind && (n.Id == map.RootId || n.BranchLayout == Structure.Mind);
            if (twoSidedMind)
            {
                var (leftKids, rightKids) = SplitMindChildren(n, kids);
                foreach (var c in leftKids) MeasureSubtree(c, eff, -1);
                foreach (var c in rightKids) MeasureSubtree(c, eff, 1);
                UnionHorizontalGroup(rightKids, 1);
                UnionHorizontalGroup(leftKids, -1);
                var m = new SubtreeMetrics(maxX - minX, maxY - minY, -minX, -minY, eff, 0);
                metrics[n.Id] = m;
                return m;
            }

            // Directional horizontal tree (Tree or single-side branch inside Mind)
            int branchDir = dir == 0 ? 1 : dir;
            foreach (var c in kids) MeasureSubtree(c, eff, branchDir);
            UnionHorizontalGroup(kids, branchDir);
            var res = new SubtreeMetrics(maxX - minX, maxY - minY, -minX, -minY, eff, branchDir);
            metrics[n.Id] = res;
            return res;
        }

        void PlaceSubtree(Node n, float left, float top)
        {
            var m = metrics[n.Id];
            var box = Boxes[n.Id];
            var r = box.Bounds;
            var center = n.Offset.Move(left + m.RootCenterX, top + m.RootCenterY);
            r.Offset(center.X - r.Width * 0.5f, center.Y - r.Height * 0.5f);
            Boxes[n.Id] = box with { Bounds = r };

            var kids = Visible(n);
            if (kids.Length == 0) return;

            if (m.EffectiveLayout == Structure.Organization)
            {
                float kidsW = RowWidth(kids);
                float cursorX = center.X - kidsW * 0.5f;
                float childTop = r.Bottom + VerticalGap;
                float busY = r.Bottom + VerticalGap * 0.5f;
                for (int i = 0; i < kids.Length; i++)
                {
                    var c = kids[i];
                    var cm = metrics[c.Id];
                    PlaceSubtree(c, cursorX, childTop);
                    var cb = Boxes[c.Id];
                    var from = new SKPoint(r.MidX, r.Bottom);
                    var to = new SKPoint(cb.Bounds.MidX, cb.Bounds.Top);
                    Edges[c.Id] = new EdgeVisual(n.Id, c.Id, from, to, Vertical: true, BusCoord: busY);
                    if (i + 1 < kids.Length) cursorX += cm.Width + GapBetween(c, kids[i + 1]);
                }
                return;
            }

            void PlaceHorizontalGroup(Node[] group, int direction)
            {
                if (group.Length == 0) return;
                float groupH = StackHeight(group);
                float cursorY = center.Y - groupH * 0.5f;
                float busX = direction > 0 ? r.Right + HorizontalGap * 0.5f : r.Left - HorizontalGap * 0.5f;
                for (int i = 0; i < group.Length; i++)
                {
                    var c = group[i];
                    var cm = metrics[c.Id];
                    float childLeft = direction > 0
                        ? r.Right + HorizontalGap
                        : r.Left - HorizontalGap - cm.Width;
                    PlaceSubtree(c, childLeft, cursorY);
                    var cb = Boxes[c.Id];
                    var from = new SKPoint(direction > 0 ? r.Right : r.Left, r.MidY);
                    var to = new SKPoint(direction > 0 ? cb.Bounds.Left : cb.Bounds.Right, cb.Bounds.MidY);
                    Edges[c.Id] = new EdgeVisual(n.Id, c.Id, from, to, Vertical: false, BusCoord: busX);
                    if (i + 1 < group.Length) cursorY += cm.Height + GapBetween(c, group[i + 1]);
                }
            }

            bool twoSidedMind = m.EffectiveLayout == Structure.Mind && (n.Id == map.RootId || n.BranchLayout == Structure.Mind);
            if (twoSidedMind)
            {
                var (leftKids, rightKids) = SplitMindChildren(n, kids);
                PlaceHorizontalGroup(rightKids, 1);
                PlaceHorizontalGroup(leftKids, -1);
            }
            else
            {
                PlaceHorizontalGroup(kids, m.Direction == 0 ? 1 : m.Direction);
            }
        }

        float floatingOffsetY = 0f;
        foreach (var root in children[null])
        {
            MeasureBoxes(root);
            var m = MeasureSubtree(root, map.Layout, map.Layout == Structure.Organization ? 0 : 1);
            PlaceSubtree(root, -m.RootCenterX, floatingOffsetY - m.RootCenterY);
            floatingOffsetY += m.Height + 120f;
        }
    }
}
