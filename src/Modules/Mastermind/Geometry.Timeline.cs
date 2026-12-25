using SkiaSharp;

namespace RadimHub.Mastermind;

internal sealed partial class Geometry
{
    public Dictionary<Guid, int> TimelineSides { get; } = [];

    private const float TimelineRootGap = 56f;
    private const float TimelineAxisStem = 44f;
    private const float TimelineMinStep = 56f;
    private const float TimelineSubGapY = 44f;
    private const float TimelineSubGapX = 24f;
    private const float TimelineTailPad = 56f;

    private void LayoutTimeline(Map map, ILookup<Guid?, Node> children, bool expand)
    {
        Node[] Visible(Node n) => n.Folded && !expand ? [] : children[n.Id].ToArray();

        void MeasureAll(Node n)
        {
            Boxes[n.Id] = Box.Measure(n, children.Contains(n.Id), map.ViewMode);
            EffectiveLayouts[n.Id] = Structure.Timeline;
            foreach (var c in Visible(n)) MeasureAll(c);
        }

        // Measure vertical subtree width/height (expanding upward when dir == -1, downward when dir == +1)
        var subW = new Dictionary<Guid, float>();
        var subH = new Dictionary<Guid, float>();

        void MeasureSubtree(Node n)
        {
            var kids = Visible(n);
            foreach (var c in kids) MeasureSubtree(c);
            var r = Boxes[n.Id].Bounds;
            if (kids.Length == 0)
            {
                subW[n.Id] = r.Width;
                subH[n.Id] = r.Height;
                return;
            }
            float kidsW = kids.Sum(c => subW[c.Id]) + TimelineSubGapX * (kids.Length - 1);
            float maxKidH = kids.Max(c => subH[c.Id]);
            subW[n.Id] = MathF.Max(r.Width, kidsW);
            subH[n.Id] = r.Height + TimelineSubGapY + maxKidH;
        }

        void PlaceSubtree(Node n, float centerX, float anchorEdgeY, int dir)
        {
            // dir == -1: grows UPWARD (anchorEdgeY is Bottom of n); dir == +1: grows DOWNWARD (anchorEdgeY is Top of n)
            TimelineSides[n.Id] = dir;
            var box = Boxes[n.Id];
            var r = box.Bounds;
            float cy = dir < 0 ? anchorEdgeY - r.Height / 2f : anchorEdgeY + r.Height / 2f;
            var center = n.Offset.Move(centerX, cy);
            r.Offset(center.X - r.Width / 2f, center.Y - r.Height / 2f);
            Boxes[n.Id] = box with { Bounds = r };

            var kids = Visible(n);
            if (kids.Length == 0) return;

            float totalW = kids.Sum(c => subW[c.Id]) + TimelineSubGapX * (kids.Length - 1);
            float cursorX = center.X - totalW / 2f;
            float nextEdgeY = dir < 0 ? r.Top - TimelineSubGapY : r.Bottom + TimelineSubGapY;
            float busY = dir < 0 ? r.Top - TimelineSubGapY * 0.5f : r.Bottom + TimelineSubGapY * 0.5f;

            foreach (var c in kids)
            {
                float childCenterX = cursorX + subW[c.Id] / 2f;
                PlaceSubtree(c, childCenterX, nextEdgeY, dir);
                var cb = Boxes[c.Id];
                var from = new SKPoint(r.MidX, dir < 0 ? r.Top : r.Bottom);
                var to = new SKPoint(cb.Bounds.MidX, dir < 0 ? cb.Bounds.Bottom : cb.Bounds.Top);
                Edges[c.Id] = new EdgeVisual(n.Id, c.Id, from, to, Vertical: true, BusCoord: busY);
                cursorX += subW[c.Id] + TimelineSubGapX;
            }
        }

        float floatingOffsetY = 0f;
        foreach (var root in children[null])
        {
            MeasureAll(root);
            var rootBox = Boxes[root.Id];
            var rr = rootBox.Bounds;
            var rootCenter = root.Offset.Move(0f, floatingOffsetY);
            rr.Offset(rootCenter.X - rr.Width / 2f, rootCenter.Y - rr.Height / 2f);
            Boxes[root.Id] = rootBox with { Bounds = rr };

            float axisY = rr.MidY;
            var milestones = Visible(root);
            float axisStartX = rr.Right;
            float axisEndX = axisStartX + TimelineRootGap + TimelineTailPad;

            if (milestones.Length > 0)
            {
                foreach (var m in milestones) MeasureSubtree(m);

                float rightAbove = axisStartX + TimelineRootGap;
                float rightBelow = axisStartX + TimelineRootGap;
                float prevStemX = axisStartX + TimelineRootGap - TimelineMinStep;
                float maxStemX = axisStartX + TimelineRootGap;

                for (int i = 0; i < milestones.Length; i++)
                {
                    var m = milestones[i];
                    int dir = i % 2 == 0 ? -1 : 1; // alternate above (-1) and below (+1)
                    float halfW = subW[m.Id] / 2f;
                    float sideRight = dir < 0 ? rightAbove : rightBelow;
                    float minCenterFromSide = sideRight + halfW;
                    float minCenterFromChrono = prevStemX + TimelineMinStep;
                    float centerX = MathF.Max(minCenterFromSide, minCenterFromChrono);

                    float edgeY = dir < 0 ? axisY - TimelineAxisStem : axisY + TimelineAxisStem;
                    PlaceSubtree(m, centerX, edgeY, dir);

                    var mb = Boxes[m.Id];
                    var stemStart = new SKPoint(mb.Bounds.MidX, axisY);
                    var stemEnd = new SKPoint(mb.Bounds.MidX, dir < 0 ? mb.Bounds.Bottom : mb.Bounds.Top);
                    Edges[m.Id] = new EdgeVisual(root.Id, m.Id, stemStart, stemEnd, Vertical: true, BusCoord: axisY, Straight: true);

                    float subtreeRight = centerX + halfW + BranchGap;
                    if (dir < 0) rightAbove = MathF.Max(rightAbove, subtreeRight);
                    else rightBelow = MathF.Max(rightBelow, subtreeRight);
                    prevStemX = centerX;
                    maxStemX = MathF.Max(maxStemX, MathF.Max(mb.Bounds.Right, centerX + halfW));
                }

                axisEndX = maxStemX + TimelineTailPad;
            }

            var rootStyle = ResolvedStyles.TryGetValue(root.Id, out var rs) ? rs : root.Style;
            Spines.Add(new SpineGuide(
                new SKPoint(axisStartX, axisY),
                new SKPoint(axisEndX, axisY),
                rootStyle.Line,
                MathF.Max(3f, rootStyle.Thickness + 1f),
                ArrowHead: true));

            floatingOffsetY += 320f;
        }
    }
}
