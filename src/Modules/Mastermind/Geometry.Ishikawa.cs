using SkiaSharp;

namespace RadimHub.Mastermind;

internal sealed partial class Geometry
{
    public Dictionary<Guid, int> IshikawaSides { get; } = [];

    private const float IshikawaHeadGap = 64f;
    private const float IshikawaMinRise = 96f;
    private const float IshikawaSpinePad = 30f;
    private const float IshikawaCatPad = 24f;
    private const float IshikawaRibSlant = 0.40f;
    private const float IshikawaStemX = 28f;
    private const float IshikawaSubGapY = 18f;
    private const float IshikawaSubGapX = 44f;
    private const float IshikawaMinJunctionStep = 56f;
    private const float IshikawaTailPad = 48f;

    private void LayoutIshikawa(Map map, ILookup<Guid?, Node> children, bool expand)
    {
        Node[] Visible(Node n) => n.Folded && !expand ? [] : children[n.Id].ToArray();

        void MeasureAll(Node n)
        {
            Boxes[n.Id] = Box.Measure(n, children.Contains(n.Id), map.ViewMode);
            EffectiveLayouts[n.Id] = Structure.Ishikawa;
            foreach (var c in Visible(n)) MeasureAll(c);
        }

        // Measure a left-growing horizontal tree (Level 2 and deeper)
        var leftW = new Dictionary<Guid, float>();
        var leftH = new Dictionary<Guid, float>();

        void MeasureLeftTree(Node n)
        {
            var kids = Visible(n);
            foreach (var c in kids) MeasureLeftTree(c);
            var r = Boxes[n.Id].Bounds;
            if (kids.Length == 0)
            {
                leftW[n.Id] = r.Width;
                leftH[n.Id] = r.Height;
                return;
            }
            float maxKidW = kids.Max(c => leftW[c.Id]);
            float kidsH = kids.Sum(c => leftH[c.Id]) + IshikawaSubGapY * (kids.Length - 1);
            leftW[n.Id] = r.Width + IshikawaSubGapX + maxKidW;
            leftH[n.Id] = MathF.Max(r.Height, kidsH);
        }

        void PlaceLeftTree(Node n, float rightEdgeX, float centerY, int side)
        {
            IshikawaSides[n.Id] = side;
            var box = Boxes[n.Id];
            var r = box.Bounds;
            var center = n.Offset.Move(rightEdgeX - r.Width / 2f, centerY);
            r.Offset(center.X - r.Width / 2f, center.Y - r.Height / 2f);
            Boxes[n.Id] = box with { Bounds = r };

            var kids = Visible(n);
            if (kids.Length == 0) return;

            float totalH = kids.Sum(c => leftH[c.Id]) + IshikawaSubGapY * (kids.Length - 1);
            float cursorY = center.Y - totalH / 2f;
            float nextRightX = r.Left - IshikawaSubGapX;
            float busX = r.Left - IshikawaSubGapX * 0.5f;

            foreach (var c in kids)
            {
                float childCenterY = cursorY + leftH[c.Id] / 2f;
                PlaceLeftTree(c, nextRightX, childCenterY, side);
                var cb = Boxes[c.Id];
                var from = new SKPoint(r.Left, r.MidY);
                var to = new SKPoint(cb.Bounds.Right, cb.Bounds.MidY);
                Edges[c.Id] = new EdgeVisual(n.Id, c.Id, from, to, Vertical: false, BusCoord: busX);
                cursorY += leftH[c.Id] + IshikawaSubGapY;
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

            float spineY = rr.MidY;
            float spineRightX = rr.Left;
            var ribs = Visible(root);
            float spineLeftX = spineRightX - IshikawaHeadGap - IshikawaTailPad;

            if (ribs.Length > 0)
            {
                float limitAbove = spineRightX - IshikawaHeadGap;
                float limitBelow = spineRightX - IshikawaHeadGap;
                float prevJunctionX = spineRightX - IshikawaHeadGap + IshikawaMinJunctionStep;
                float minJunctionX = spineRightX - IshikawaHeadGap;

                for (int i = 0; i < ribs.Length; i++)
                {
                    var cat = ribs[i];
                    int dir = i % 2 == 0 ? -1 : 1; // alternate above (-1) and below (+1)
                    var catBox = Boxes[cat.Id];
                    var l2s = Visible(cat);
                    foreach (var c in l2s) MeasureLeftTree(c);

                    float kidsStackH = l2s.Length == 0
                        ? 0f
                        : l2s.Sum(c => leftH[c.Id]) + IshikawaSubGapY * (l2s.Length - 1);
                    float ribRise = MathF.Max(IshikawaMinRise, kidsStackH + IshikawaSpinePad + IshikawaCatPad);

                    // Compute exact horizontal extents relative to junctionX
                    float slantDx = ribRise * IshikawaRibSlant;
                    float leftExtent = slantDx + catBox.Bounds.Width / 2f;
                    float rightExtent = MathF.Max(0f, catBox.Bounds.Width / 2f - slantDx);

                    if (l2s.Length > 0)
                    {
                        float startDist = IshikawaSpinePad;
                        for (int j = 0; j < l2s.Length; j++)
                        {
                            float distFromSpine = startDist + leftH[l2s[j].Id] / 2f;
                            float childLeftExtent = distFromSpine * IshikawaRibSlant + IshikawaStemX + leftW[l2s[j].Id];
                            if (childLeftExtent > leftExtent) leftExtent = childLeftExtent;
                            startDist += leftH[l2s[j].Id] + IshikawaSubGapY;
                        }
                    }

                    float sideLimit = dir < 0 ? limitAbove : limitBelow;
                    float junctionX = MathF.Min(sideLimit - rightExtent, prevJunctionX - IshikawaMinJunctionStep);
                    float tipX = junctionX - slantDx;
                    float tipY = spineY + dir * ribRise;

                    // Place Level-1 category box at outer tip of the diagonal rib
                    IshikawaSides[cat.Id] = dir;
                    var cr = catBox.Bounds;
                    float catCenterY = dir < 0 ? tipY - cr.Height / 2f : tipY + cr.Height / 2f;
                    var catCenter = cat.Offset.Move(tipX, catCenterY);
                    cr.Offset(catCenter.X - cr.Width / 2f, catCenter.Y - cr.Height / 2f);
                    Boxes[cat.Id] = catBox with { Bounds = cr };

                    // Diagonal rib connector from category box inner edge to spine junction
                    var ribStart = new SKPoint(cr.MidX, dir < 0 ? cr.Bottom : cr.Top);
                    var ribEnd = new SKPoint(junctionX, spineY);
                    Edges[cat.Id] = new EdgeVisual(root.Id, cat.Id, ribEnd, ribStart, Vertical: false, BusCoord: junctionX, Straight: true);

                    // Place Level-2 horizontal branches attached to the diagonal rib
                    if (l2s.Length > 0)
                    {
                        float distCursor = IshikawaSpinePad;
                        foreach (var c in l2s)
                        {
                            float distFromSpine = distCursor + leftH[c.Id] / 2f;
                            float cy = spineY + dir * distFromSpine;
                            float ribXAtY = junctionX - distFromSpine * IshikawaRibSlant;
                            PlaceLeftTree(c, ribXAtY - IshikawaStemX, cy, dir);

                            var cb = Boxes[c.Id];
                            var from = new SKPoint(ribXAtY, cb.Bounds.MidY);
                            var to = new SKPoint(cb.Bounds.Right, cb.Bounds.MidY);
                            Edges[c.Id] = new EdgeVisual(cat.Id, c.Id, from, to, Vertical: false, BusCoord: ribXAtY, Straight: true);
                            distCursor += leftH[c.Id] + IshikawaSubGapY;
                        }
                    }

                    float nextSideLimit = junctionX - leftExtent - BranchGap;
                    if (dir < 0) limitAbove = MathF.Min(limitAbove, nextSideLimit);
                    else limitBelow = MathF.Min(limitBelow, nextSideLimit);
                    prevJunctionX = junctionX;
                    minJunctionX = MathF.Min(minJunctionX, junctionX);
                }

                spineLeftX = minJunctionX - IshikawaTailPad;
            }

            var rootStyle = ResolvedStyles.TryGetValue(root.Id, out var rs) ? rs : root.Style;
            Spines.Add(new SpineGuide(
                new SKPoint(spineLeftX, spineY),
                new SKPoint(spineRightX, spineY),
                rootStyle.Line,
                MathF.Max(3.2f, rootStyle.Thickness + 1.2f),
                ArrowHead: true));

            floatingOffsetY += 360f;
        }
    }
}
