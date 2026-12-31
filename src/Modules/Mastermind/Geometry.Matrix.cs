using SkiaSharp;

namespace RadimHub.Mastermind;

internal sealed record MatrixQuadrant(
    Guid HeaderNodeId,
    SKRect CardBounds,
    SKRect HeaderBounds,
    int AccentRgb,
    int Row,
    int Col);

internal sealed record MatrixAxisText(
    string Text,
    SKPoint Anchor,
    bool Vertical);

internal sealed partial class Geometry
{
    public List<MatrixQuadrant> MatrixQuadrants { get; } = [];
    public List<MatrixAxisText> MatrixAxes { get; } = [];
    public HashSet<Guid> MatrixSuppressedParentEdges { get; } = [];

    private const float MatrixMinColW = 250f;
    private const float MatrixMinRowH = 170f;
    private const float MatrixGap = 16f;
    private const float MatrixCardPad = 14f;
    private const float MatrixItemGap = 10f;
    private const float MatrixIndent = 18f;
    private const float MatrixAxisTopH = 28f;
    private const float MatrixAxisLeftW = 30f;

    public Guid? HitMatrixQuadrant(SKPoint p)
    {
        foreach (var q in MatrixQuadrants)
            if (q.CardBounds.Contains(p)) return q.HeaderNodeId;
        return null;
    }

    private void LayoutMatrix(Map map, ILookup<Guid?, Node> children, bool expand)
    {
        Node[] Visible(Node n) => n.Folded && !expand ? [] : children[n.Id].ToArray();

        // 1. Změřit všechny viditelné uzly
        void MeasureAll(Node n)
        {
            var resolved = ResolvedStyles.TryGetValue(n.Id, out var rs) ? rs : n.Style;
            Boxes[n.Id] = Box.Measure(n, children.Contains(n.Id), map.ViewMode, resolved);
            EffectiveLayouts[n.Id] = Structure.Matrix;
            foreach (var c in Visible(n)) MeasureAll(c);
        }

        var root = map.Nodes.Single(n => n.Id == map.RootId);
        MeasureAll(root);
        var freeRoots = children[null].Where(n => n.Id != map.RootId).ToArray();
        foreach (var fr in freeRoots) MeasureAll(fr);

        var quadrants = Visible(root);
        int qCount = quadrants.Length;

        // Sestavit plochý seznam položek uvnitř každého kvadrantu (potomek + hloubka odsazení)
        var itemsPerQ = new List<(Node Node, int Depth)>[qCount];
        for (int i = 0; i < qCount; i++)
        {
            var list = new List<(Node, int)>();
            void Collect(Node parent, int depth)
            {
                foreach (var c in Visible(parent))
                {
                    list.Add((c, depth));
                    MatrixSuppressedParentEdges.Add(c.Id);
                    Collect(c, depth + 1);
                }
            }
            MatrixSuppressedParentEdges.Add(quadrants[i].Id);
            Collect(quadrants[i], 0);
            itemsPerQ[i] = list;
        }

        int numCols = qCount <= 1 ? Math.Max(1, qCount) : 2;
        int numRows = qCount == 0 ? 0 : (qCount + 1) / 2;

        var colWidths = new float[numCols];
        var rowHeights = new float[numRows];
        Array.Fill(colWidths, MatrixMinColW);
        Array.Fill(rowHeights, MatrixMinRowH);

        for (int i = 0; i < qCount; i++)
        {
            int r = i / 2, c = i % 2;
            var headerBox = Boxes[quadrants[i].Id];
            float neededW = headerBox.Bounds.Width + 2f * MatrixCardPad;
            float neededH = headerBox.Bounds.Height + 2f * MatrixCardPad + 8f;
            foreach (var (item, depth) in itemsPerQ[i])
            {
                var ib = Boxes[item.Id];
                neededW = MathF.Max(neededW, ib.Bounds.Width + 2f * MatrixCardPad + depth * MatrixIndent);
                neededH += MatrixItemGap + ib.Bounds.Height;
            }
            if (itemsPerQ[i].Count == 0) neededH += 54f;
            colWidths[c] = MathF.Max(colWidths[c], neededW);
            rowHeights[r] = MathF.Max(rowHeights[r], neededH);
        }

        // Vyrovnat šířku sloupců u standardní 2-sloupcové matice pro vyvážený vzhled
        if (numCols == 2)
        {
            float eqW = MathF.Max(colWidths[0], colWidths[1]);
            colWidths[0] = colWidths[1] = eqW;
        }

        bool hasTopAxis = map.AxisLabels is { Length: 4 } && (!string.IsNullOrWhiteSpace(map.AxisLabels[0]) || !string.IsNullOrWhiteSpace(map.AxisLabels[1]));
        bool hasLeftAxis = map.AxisLabels is { Length: 4 } && (!string.IsNullOrWhiteSpace(map.AxisLabels[2]) || !string.IsNullOrWhiteSpace(map.AxisLabels[3]));

        float totalGridW = colWidths.Sum() + Math.Max(0, numCols - 1) * MatrixGap;
        float gridLeft = -totalGridW * 0.5f;

        // 2. Umístit kořen nahoře nad maticí
        var rootBox = Boxes[root.Id];
        var rr = rootBox.Bounds;
        float rootCenterY = -(rr.Height * 0.5f + 22f + (hasTopAxis ? MatrixAxisTopH : 0f));
        var rootPos = root.Offset.Move(0f, rootCenterY);
        rr.Offset(rootPos.X - rr.Width * 0.5f, rootPos.Y - rr.Height * 0.5f);
        Boxes[root.Id] = rootBox with { Bounds = rr };

        // 3. Umístit popisky os (pokud jsou vyplněné)
        float gridTop = 0f;
        if (hasTopAxis && numCols >= 1)
        {
            float col0Mid = gridLeft + colWidths[0] * 0.5f;
            if (!string.IsNullOrWhiteSpace(map.AxisLabels[0]))
                MatrixAxes.Add(new(map.AxisLabels[0], new SKPoint(col0Mid, gridTop - 12f), Vertical: false));
            if (numCols >= 2 && !string.IsNullOrWhiteSpace(map.AxisLabels[1]))
            {
                float col1Mid = gridLeft + colWidths[0] + MatrixGap + colWidths[1] * 0.5f;
                MatrixAxes.Add(new(map.AxisLabels[1], new SKPoint(col1Mid, gridTop - 12f), Vertical: false));
            }
        }
        if (hasLeftAxis && numRows >= 1)
        {
            float axisX = gridLeft - MatrixAxisLeftW * 0.5f - 8f;
            float row0Mid = gridTop + rowHeights[0] * 0.5f;
            if (!string.IsNullOrWhiteSpace(map.AxisLabels[2]))
                MatrixAxes.Add(new(map.AxisLabels[2], new SKPoint(axisX, row0Mid), Vertical: true));
            if (numRows >= 2 && !string.IsNullOrWhiteSpace(map.AxisLabels[3]))
            {
                float row1Mid = gridTop + rowHeights[0] + MatrixGap + rowHeights[1] * 0.5f;
                MatrixAxes.Add(new(map.AxisLabels[3], new SKPoint(axisX, row1Mid), Vertical: true));
            }
        }

        // 4. Umístit kvadranty a jejich položky
        int[] defaultAccents = [0x16a34a, 0xdc2626, 0x2563eb, 0xd97706, 0x7c3aed, 0x0891b2];
        float curY = gridTop;
        for (int row = 0; row < numRows; row++)
        {
            float curX = gridLeft;
            for (int col = 0; col < numCols; col++)
            {
                int idx = row * 2 + col;
                if (idx >= qCount) break;
                var qNode = quadrants[idx];
                var qBox = Boxes[qNode.Id];
                float cw = colWidths[col];
                float ch = rowHeights[row];
                var cardRect = SKRect.Create(curX, curY, cw, ch);

                // Hlavička kvadrantu nahoře uvnitř karty (roztáhneme na šířku vnitřku karty)
                float innerW = cw - 2f * MatrixCardPad;
                var hr = qBox.Bounds;
                float hWidth = MathF.Max(hr.Width, innerW);
                var headerBounds = SKRect.Create(curX + MatrixCardPad, curY + MatrixCardPad, hWidth, hr.Height);
                Boxes[qNode.Id] = qBox with { Bounds = headerBounds };

                int accent = qBox.ResolvedStyle.Fill is not (0xffffff or 0xf8fafc or 0x1e293b)
                    ? qBox.ResolvedStyle.Fill
                    : qBox.ResolvedStyle.Border != 0xcdd9e7
                        ? qBox.ResolvedStyle.Border
                        : defaultAccents[idx % defaultAccents.Length];
                MatrixQuadrants.Add(new MatrixQuadrant(qNode.Id, cardRect, headerBounds, accent, row, col));

                // Položky svisle pod hlavičkou
                float itemY = headerBounds.Bottom + 12f;
                foreach (var (item, depth) in itemsPerQ[idx])
                {
                    var ib = Boxes[item.Id];
                    float indent = depth * MatrixIndent;
                    float iw = MathF.Max(ib.Bounds.Width, innerW - indent);
                    var itemRect = SKRect.Create(curX + MatrixCardPad + indent, itemY, iw, ib.Bounds.Height);
                    Boxes[item.Id] = ib with { Bounds = itemRect };
                    itemY = itemRect.Bottom + MatrixItemGap;
                }

                curX += cw + MatrixGap;
            }
            curY += rowHeights[row] + MatrixGap;
        }

        // 5. Případná volná témata mimo hlavní strom pod matici, aby nic nezmizelo
        float freeY = curY + 24f;
        foreach (var fr in freeRoots)
        {
            var fb = Boxes[fr.Id];
            var frRect = fb.Bounds;
            var center = fr.Offset.Move(0f, freeY + frRect.Height * 0.5f);
            frRect.Offset(center.X - frRect.Width * 0.5f, center.Y - frRect.Height * 0.5f);
            Boxes[fr.Id] = fb with { Bounds = frRect };
            freeY = frRect.Bottom + 16f;
            void PlaceFreeKids(Node parent, float xIndent)
            {
                foreach (var k in Visible(parent))
                {
                    var kb = Boxes[k.Id];
                    var kr = kb.Bounds;
                    kr.Offset(xIndent, freeY);
                    Boxes[k.Id] = kb with { Bounds = kr };
                    freeY = kr.Bottom + 12f;
                    PlaceFreeKids(k, xIndent + 20f);
                }
            }
            PlaceFreeKids(fr, frRect.Left + 20f);
        }
    }
}
