using System.ComponentModel;
using System.Drawing.Drawing2D;
using RadimHub.Controls;

namespace RadimHub.Mastermind;

internal sealed class StructureGallery : Panel
{
    private readonly StructureTile[] tiles;
    private readonly List<Label> groupHeaders = [];
    private StructureVariant current;
    private bool dark;
    private Color accent = SystemColors.Highlight;

    public StructureGallery(bool compact, Action<StructureVariant> onSelect)
    {
        AutoSize = true;
        // Galerie v inspektoru přepočítá na měřítko obrazovky Workspace, nabídka lišty v něm neleží a počítá si rozměry sama.
        int U(int size) => compact ? size : LogicalToDeviceUnits(size);
        Padding = new(compact ? 0 : U(10));
        int cols = compact ? 2 : 4;
        int tileW = compact ? 114 : U(124);
        int tileH = compact ? 68 : U(74);

        var stack = new Panel { Dock = DockStyle.Top, AutoSize = true };
        var tileList = new List<StructureTile>();
        var groups = StructureRules.GalleryOptions.GroupBy(o => o.Group).ToArray();

        // Přidávat odspodu nahoru kvůli DockStyle.Top
        for (int gIdx = groups.Length - 1; gIdx >= 0; gIdx--)
        {
            var group = groups[gIdx];
            var items = group.ToArray();
            int rows = (items.Length + cols - 1) / cols;
            var grid = new TableLayoutPanel
            {
                Dock = DockStyle.Top, AutoSize = true, ColumnCount = cols, RowCount = rows, Margin = new(0, 0, 0, compact ? 4 : U(6))
            };
            for (int c = 0; c < cols; c++)
                grid.ColumnStyles.Add(new(SizeType.Percent, 100f / cols));

            for (int i = 0; i < items.Length; i++)
            {
                var opt = items[i];
                var tile = new StructureTile(opt, compact)
                {
                    Size = new(tileW, tileH),
                    Dock = compact ? DockStyle.Fill : DockStyle.None,
                    Margin = new(3)
                };
                tile.Click += (_, _) => onSelect(opt.Variant);
                tileList.Add(tile);
                grid.Controls.Add(tile, i % cols, i / cols);
            }

            var grpLabel = new Label
            {
                Text = group.Key,
                Dock = DockStyle.Top,
                Height = compact ? 20 : U(22),
                Font = new Font("Segoe UI", 8.2f, FontStyle.Bold),
                TextAlign = ContentAlignment.BottomLeft,
                Padding = new(3, compact ? 4 : U(4), 0, 2)
            };
            groupHeaders.Add(grpLabel);
            stack.Controls.Add(grid);
            stack.Controls.Add(grpLabel);
        }

        tiles = [.. tileList];

        if (!compact)
        {
            int popupW = cols * (tileW + 6) + Padding.Horizontal + U(16);
            MinimumSize = new(popupW, 0);
            var header = new Label
            {
                Text = "Struktura aktivního listu", Dock = DockStyle.Top, Height = U(24),
                Font = new Font("Segoe UI", 9.5f, FontStyle.Bold), TextAlign = ContentAlignment.MiddleLeft,
                Padding = new(4, 0, 0, 4)
            };
            var scroll = new Panel { Dock = DockStyle.Top, AutoSize = true, MaximumSize = new(popupW - Padding.Horizontal, U(520)), AutoScroll = true };
            PanelScroll.Attach(scroll);
            scroll.Controls.Add(stack);
            Controls.Add(scroll);
            Controls.Add(header);
        }
        else
        {
            Controls.Add(stack);
        }
    }

    public void UpdateSelection(StructureVariant variant)
    {
        current = variant;
        foreach (var tile in tiles) tile.Selected = tile.Option.Variant == current;
    }

    public void ApplyTheme(bool isDark, Color accentColor)
    {
        dark = isDark;
        accent = accentColor;
        var t = ControlTokens.For(dark);
        BackColor = t.Panel;
        ForeColor = t.Text;
        void ThemeTree(Control parent)
        {
            foreach (Control c in parent.Controls)
            {
                if (c is StructureTile st) { st.ApplyTheme(dark, accent); continue; }
                c.BackColor = t.Panel;
                c.ForeColor = groupHeaders.Contains(c) ? t.Muted : t.Text;
                ThemeTree(c);
            }
        }
        ThemeTree(this);
    }

    private sealed class StructureTile : FluentButton
    {
        private bool selected;
        private bool dark;
        public StructureOption Option { get; }

        [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
        public bool Selected
        {
            get => selected;
            set { if (selected != value) { selected = value; Invalidate(); } }
        }

        public StructureTile(StructureOption option, bool compact)
        {
            Option = option;
            Text = compact ? option.CompactName : option.CompactName;
            AccessibleName = option.FullName;
        }

        public void ApplyTheme(bool isDark, Color accentColor)
        {
            dark = isDark;
            Accent = accentColor;
            Invalidate();
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            if (SystemInformation.HighContrast) { base.OnPaint(e); return; }
            var g = e.Graphics;
            g.SmoothingMode = SmoothingMode.AntiAlias;
            var t = ControlTokens.For(dark);
            g.Clear(t.Panel);

            var card = Rectangle.Inflate(ClientRectangle, -1, -1);
            int curve = LogicalToDeviceUnits(10);
            Color fill = selected ? UiChrome.Blend(t.Raised, Accent, Hovered ? 28 : 18) :
                Hovered ? UiChrome.Blend(t.Raised, Accent, 10) : t.Raised;
            Color edge = selected || (Focused && ShowFocusCues) ? Accent :
                Hovered ? UiChrome.Blend(t.Border, Accent, 55) : t.Border;
            using (var bg = new SolidBrush(fill)) g.FillRoundedRectangle(bg, card, new Size(curve, curve));
            using (var pen = new Pen(edge, selected || (Focused && ShowFocusCues) ? 1.8f : 1f))
                g.DrawRoundedRectangle(pen, card, new Size(curve, curve));

            int labelH = LogicalToDeviceUnits(22);
            var preview = new RectangleF(card.Left + LogicalToDeviceUnits(7), card.Top + LogicalToDeviceUnits(6),
                Math.Max(10, card.Width - LogicalToDeviceUnits(14)), Math.Max(10, card.Height - labelH - LogicalToDeviceUnits(8)));
            DrawDiagramPreview(g, preview, Option.Variant, t, Accent, selected);

            var labelRect = new Rectangle(card.Left + 3, card.Bottom - labelH, card.Width - 6, labelH - 2);
            using var labelFont = new Font("Segoe UI", 8.2f, selected ? FontStyle.Bold : FontStyle.Regular);
            TextRenderer.DrawText(g, Text, labelFont, labelRect, selected ? (dark ? Color.White : t.Text) : t.Text,
                TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis | TextFormatFlags.NoPrefix);
        }

        private static void DrawDiagramPreview(Graphics g, RectangleF r, StructureVariant variant, ControlTokens t, Color accent, bool active)
        {
            Color line = active ? UiChrome.Blend(t.Muted, accent, 55) : t.Muted;
            Color rootFill = active ? accent : UiChrome.Blend(t.Text, accent, 45);
            Color childFill = UiChrome.Blend(t.Panel, t.Text, 16);
            Color childEdge = UiChrome.Blend(t.Border, t.Text, 25);

            using var linePen = new Pen(line, 1.4f) { StartCap = LineCap.Round, EndCap = LineCap.Round };
            using var rootBrush = new SolidBrush(rootFill);
            using var childBrush = new SolidBrush(childFill);
            using var childPen = new Pen(childEdge, 1f);

            float cx = r.Left + r.Width / 2f, cy = r.Top + r.Height / 2f;
            void Box(float bx, float by, float bw, float bh, bool isRoot)
            {
                var rect = Rectangle.Round(new RectangleF(bx - bw / 2f, by - bh / 2f, bw, bh));
                int rad = isRoot ? Math.Min(rect.Height, 10) : 4;
                g.FillRoundedRectangle(isRoot ? rootBrush : childBrush, rect, new Size(rad, rad));
                if (!isRoot) g.DrawRoundedRectangle(childPen, rect, new Size(rad, rad));
            }

            switch (variant)
            {
                case StructureVariant.Mind:
                    float rw = r.Width * .28f, rh = r.Height * .26f;
                    float nw = r.Width * .20f, nh = r.Height * .18f;
                    float lx = r.Left + nw / 2f + 2, rx = r.Right - nw / 2f - 2;
                    float ty = r.Top + r.Height * .26f, by = r.Top + r.Height * .74f;
                    g.DrawBezier(linePen, cx - rw / 2, cy, cx - rw * .9f, cy, lx + nw * .8f, ty, lx + nw / 2, ty);
                    g.DrawBezier(linePen, cx - rw / 2, cy, cx - rw * .9f, cy, lx + nw * .8f, by, lx + nw / 2, by);
                    g.DrawBezier(linePen, cx + rw / 2, cy, cx + rw * .9f, cy, rx - nw * .8f, ty, rx - nw / 2, ty);
                    g.DrawBezier(linePen, cx + rw / 2, cy, cx + rw * .9f, cy, rx - nw * .8f, by, rx - nw / 2, by);
                    Box(cx, cy, rw, rh, true);
                    Box(lx, ty, nw, nh, false); Box(lx, by, nw, nh, false);
                    Box(rx, ty, nw, nh, false); Box(rx, by, nw, nh, false);
                    break;

                case StructureVariant.Tree:
                    float trw = r.Width * .26f, trh = r.Height * .24f;
                    float tnw = r.Width * .22f, tnh = r.Height * .17f;
                    float trx = r.Left + trw / 2f + 3;
                    float midX = r.Left + r.Width * .56f;
                    float leafX = r.Right - tnw / 2f - 2;
                    float y1 = r.Top + r.Height * .22f, y2 = cy, y3 = r.Top + r.Height * .78f;
                    float busX = (trx + trw / 2f + midX - tnw / 2f) / 2f;
                    g.DrawLine(linePen, trx + trw / 2f, cy, busX, cy);
                    g.DrawLine(linePen, busX, y1, busX, y3);
                    g.DrawLine(linePen, busX, y1, midX - tnw / 2f, y1);
                    g.DrawLine(linePen, busX, y2, midX - tnw / 2f, y2);
                    g.DrawLine(linePen, busX, y3, midX - tnw / 2f, y3);
                    g.DrawLine(linePen, midX + tnw / 2f, y1, leafX - tnw / 2f, y1);
                    g.DrawLine(linePen, midX + tnw / 2f, y3, leafX - tnw / 2f, y3);
                    Box(trx, cy, trw, trh, true);
                    Box(midX, y1, tnw, tnh, false); Box(midX, y2, tnw, tnh, false); Box(midX, y3, tnw, tnh, false);
                    Box(leafX, y1, tnw * .85f, tnh, false); Box(leafX, y3, tnw * .85f, tnh, false);
                    break;

                case StructureVariant.Organization:
                    float orw = r.Width * .32f, orh = r.Height * .24f;
                    float onw = r.Width * .24f, onh = r.Height * .22f;
                    float topY = r.Top + orh / 2f + 2;
                    float botY = r.Bottom - onh / 2f - 2;
                    float busY = (topY + orh / 2f + botY - onh / 2f) / 2f;
                    float x1 = r.Left + onw / 2f + 2, x2 = cx, x3 = r.Right - onw / 2f - 2;
                    g.DrawLine(linePen, cx, topY + orh / 2f, cx, busY);
                    g.DrawLine(linePen, x1, busY, x3, busY);
                    g.DrawLine(linePen, x1, busY, x1, botY - onh / 2f);
                    g.DrawLine(linePen, x2, busY, x2, botY - onh / 2f);
                    g.DrawLine(linePen, x3, busY, x3, botY - onh / 2f);
                    Box(cx, topY, orw, orh, true);
                    Box(x1, botY, onw, onh, false); Box(x2, botY, onw, onh, false); Box(x3, botY, onw, onh, false);
                    break;

                case StructureVariant.Radial:
                    float rad = Math.Min(r.Width, r.Height) * .36f;
                    using (var ringPen = new Pen(Color.FromArgb(80, line), 1f) { DashStyle = DashStyle.Dot })
                        g.DrawEllipse(ringPen, cx - rad, cy - rad, rad * 2f, rad * 2f);
                    float rnw = r.Width * .16f, rnh = r.Height * .16f;
                    for (int k = 0; k < 6; k++)
                    {
                        float ang = k * MathF.PI / 3f - MathF.PI / 6f;
                        float px = cx + MathF.Cos(ang) * rad;
                        float py = cy + MathF.Sin(ang) * rad;
                        g.DrawLine(linePen, cx, cy, px, py);
                        Box(px, py, rnw, rnh, false);
                    }
                    Box(cx, cy, r.Width * .22f, r.Height * .24f, true);
                    break;

                case StructureVariant.Flowchart:
                    float fTop = r.Top + r.Height * .16f, fMid = cy, fBot = r.Bottom - r.Height * .16f;
                    float fLeft = cx - r.Width * .10f, fRight = r.Right - r.Width * .18f;
                    g.DrawLine(linePen, fLeft, fTop, fLeft, fBot);
                    g.DrawLine(linePen, fLeft + r.Width * .12f, fMid, fRight, fMid);
                    g.DrawLine(linePen, fRight, fMid, fRight, fBot);
                    Box(fLeft, fTop, r.Width * .30f, r.Height * .20f, true);
                    PointF[] diamond = [new(fLeft, fMid - r.Height * .15f), new(fLeft + r.Width * .15f, fMid),
                        new(fLeft, fMid + r.Height * .15f), new(fLeft - r.Width * .15f, fMid)];
                    g.FillPolygon(childBrush, diamond);
                    g.DrawPolygon(childPen, diamond);
                    Box(fLeft, fBot, r.Width * .26f, r.Height * .18f, false);
                    Box(fRight, fBot, r.Width * .22f, r.Height * .18f, false);
                    break;

                case StructureVariant.ProcessRow:
                    float pr1 = r.Left + r.Width * .17f, pr2 = cx, pr3 = r.Right - r.Width * .17f;
                    g.DrawLine(linePen, pr1, cy, pr3, cy);
                    Box(pr1, cy, r.Width * .24f, r.Height * .30f, true);
                    Box(pr2, cy, r.Width * .24f, r.Height * .30f, false);
                    Box(pr3, cy, r.Width * .24f, r.Height * .30f, false);
                    break;

                case StructureVariant.Timeline:
                    float tlw = r.Width * .22f, tlh = r.Height * .24f;
                    float tmnw = r.Width * .18f, tmnh = r.Height * .18f;
                    float tlx = r.Left + tlw / 2f + 2;
                    g.DrawLine(linePen, tlx + tlw / 2f, cy, r.Right - 3, cy);
                    g.DrawLine(linePen, r.Right - 7, cy - 3, r.Right - 3, cy);
                    g.DrawLine(linePen, r.Right - 7, cy + 3, r.Right - 3, cy);
                    float mx1 = r.Left + r.Width * .44f, mx2 = r.Left + r.Width * .64f, mx3 = r.Left + r.Width * .84f;
                    float mtop = r.Top + r.Height * .20f, mbot = r.Top + r.Height * .80f;
                    g.DrawLine(linePen, mx1, cy, mx1, mtop + tmnh / 2f);
                    g.DrawLine(linePen, mx2, cy, mx2, mbot - tmnh / 2f);
                    g.DrawLine(linePen, mx3, cy, mx3, mtop + tmnh / 2f);
                    Box(tlx, cy, tlw, tlh, true);
                    Box(mx1, mtop, tmnw, tmnh, false);
                    Box(mx2, mbot, tmnw, tmnh, false);
                    Box(mx3, mtop, tmnw, tmnh, false);
                    break;

                case StructureVariant.Cycle:
                    float cr = Math.Min(r.Width, r.Height) * .35f;
                    using (var arcPen = new Pen(rootFill, 1.8f))
                        g.DrawEllipse(arcPen, cx - cr, cy - cr, cr * 2f, cr * 2f);
                    float cnw = r.Width * .20f, cnh = r.Height * .18f;
                    for (int k = 0; k < 4; k++)
                    {
                        float ang = k * MathF.PI / 2f - MathF.PI / 2f;
                        Box(cx + MathF.Cos(ang) * cr, cy + MathF.Sin(ang) * cr, cnw, cnh, k == 0);
                    }
                    break;

                case StructureVariant.Network:
                    float nnw = r.Width * .22f, nnh = r.Height * .22f;
                    var nA = new PointF(r.Left + r.Width * .22f, r.Top + r.Height * .28f);
                    var nB = new PointF(r.Right - r.Width * .22f, r.Top + r.Height * .24f);
                    var nC = new PointF(cx, r.Bottom - r.Height * .24f);
                    var nD = new PointF(r.Right - r.Width * .18f, r.Bottom - r.Height * .28f);
                    g.DrawLine(linePen, nA, nB);
                    g.DrawLine(linePen, nA, nC);
                    g.DrawLine(linePen, nB, nC);
                    g.DrawLine(linePen, nB, nD);
                    Box(nA.X, nA.Y, nnw, nnh, false);
                    Box(nB.X, nB.Y, nnw, nnh, true);
                    Box(nC.X, nC.Y, nnw, nnh, false);
                    Box(nD.X, nD.Y, nnw * .85f, nnh, false);
                    break;

                case StructureVariant.Free:
                    using (var dotBrush = new SolidBrush(Color.FromArgb(95, t.Muted)))
                    {
                        for (float dx = r.Left + 6; dx < r.Right - 4; dx += 11)
                            for (float dy = r.Top + 5; dy < r.Bottom - 4; dy += 11)
                                g.FillEllipse(dotBrush, dx, dy, 1.8f, 1.8f);
                    }
                    float fw = r.Width * .26f, fh = r.Height * .24f;
                    float fnw = r.Width * .22f, fnh = r.Height * .20f;
                    var pA = new PointF(r.Left + r.Width * .27f, r.Top + r.Height * .32f);
                    var pB = new PointF(r.Left + r.Width * .76f, r.Top + r.Height * .24f);
                    var pC = new PointF(r.Left + r.Width * .44f, r.Top + r.Height * .76f);
                    var pD = new PointF(r.Left + r.Width * .80f, r.Top + r.Height * .72f);
                    g.DrawLine(linePen, pA.X + fw / 2f, pA.Y, pB.X - fnw / 2f, pB.Y);
                    g.DrawLine(linePen, pA.X, pA.Y + fh / 2f, pC.X, pC.Y - fnh / 2f);
                    Box(pA.X, pA.Y, fw, fh, true);
                    Box(pB.X, pB.Y, fnw, fnh, false);
                    Box(pC.X, pC.Y, fnw, fnh, false);
                    Box(pD.X, pD.Y, fnw, fnh, false);
                    break;

                case StructureVariant.Swot:
                case StructureVariant.PriorityMatrix:
                    bool withAxes = variant == StructureVariant.PriorityMatrix;
                    float ox = withAxes ? r.Left + 8f : r.Left + 3f;
                    float oy = withAxes ? r.Top + 7f : r.Top + 3f;
                    float mw = (r.Right - ox - 5f) / 2f;
                    float mh = (r.Bottom - oy - 5f) / 2f;
                    if (withAxes)
                    {
                        g.DrawLine(linePen, ox - 4f, oy, ox - 4f, r.Bottom - 2f);
                        g.DrawLine(linePen, ox, oy - 4f, r.Right - 2f, oy - 4f);
                    }
                    Color[] qCols = [Color.FromArgb(40, 22, 163, 74), Color.FromArgb(40, 220, 38, 38),
                        Color.FromArgb(40, 37, 99, 235), Color.FromArgb(40, 217, 119, 6)];
                    for (int qi = 0; qi < 4; qi++)
                    {
                        var qr = Rectangle.Round(new RectangleF(ox + (qi % 2) * (mw + 3f), oy + (qi / 2) * (mh + 3f), mw, mh));
                        using var qb = new SolidBrush(qCols[qi]);
                        g.FillRoundedRectangle(qb, qr, new Size(3, 3));
                        g.DrawRoundedRectangle(childPen, qr, new Size(3, 3));
                    }
                    break;

                case StructureVariant.Ishikawa:
                    float ihw = r.Width * .24f, ihh = r.Height * .26f;
                    float ihx = r.Right - ihw / 2f - 2;
                    g.DrawLine(linePen, r.Left + 3, cy, ihx - ihw / 2f, cy);
                    float rx1 = r.Left + r.Width * .36f, rx2 = r.Left + r.Width * .60f;
                    float rt = r.Top + r.Height * .18f, rb = r.Top + r.Height * .82f;
                    g.DrawLine(linePen, rx1 - r.Width * .12f, rt, rx1, cy);
                    g.DrawLine(linePen, rx2 - r.Width * .12f, rt, rx2, cy);
                    g.DrawLine(linePen, rx1 - r.Width * .12f, rb, rx1, cy);
                    g.DrawLine(linePen, rx2 - r.Width * .12f, rb, rx2, cy);
                    float inw = r.Width * .17f, inh = r.Height * .16f;
                    Box(ihx, cy, ihw, ihh, true);
                    Box(rx1 - r.Width * .12f, rt, inw, inh, false);
                    Box(rx2 - r.Width * .12f, rt, inw, inh, false);
                    Box(rx1 - r.Width * .12f, rb, inw, inh, false);
                    Box(rx2 - r.Width * .12f, rb, inw, inh, false);
                    break;

                case StructureVariant.FamilyTree:
                    float ftw = r.Width * .24f, fth = r.Height * .24f;
                    float fTopY = r.Top + fth / 2f + 2f;
                    float fBotY = r.Bottom - fth / 2f - 2f;
                    float p1X = cx - ftw * .68f, p2X = cx + ftw * .68f;
                    float fBusY = (fTopY + fth / 2f + fBotY - fth / 2f) / 2f;
                    float c1X = r.Left + ftw * .62f, c2X = cx, c3X = r.Right - ftw * .62f;
                    g.DrawLine(linePen, p1X + ftw / 2f, fTopY, p2X - ftw / 2f, fTopY);
                    g.DrawLine(linePen, cx, fTopY, cx, fBusY);
                    g.DrawLine(linePen, c1X, fBusY, c3X, fBusY);
                    g.DrawLine(linePen, c1X, fBusY, c1X, fBotY - fth / 2f);
                    g.DrawLine(linePen, c2X, fBusY, c2X, fBotY - fth / 2f);
                    g.DrawLine(linePen, c3X, fBusY, c3X, fBotY - fth / 2f);
                    Box(p1X, fTopY, ftw, fth, true);
                    Box(p2X, fTopY, ftw, fth, true);
                    Box(c1X, fBotY, ftw * .86f, fth * .88f, false);
                    Box(c2X, fBotY, ftw * .86f, fth * .88f, false);
                    Box(c3X, fBotY, ftw * .86f, fth * .88f, false);
                    break;

                case StructureVariant.Venn:
                    float vr = Math.Min(r.Width, r.Height) * .31f;
                    (float dx, float dy, Color col)[] vc =
                    [
                        (0f, -vr * .42f, Color.FromArgb(65, 37, 99, 235)),
                        (-vr * .48f, vr * .36f, Color.FromArgb(65, 22, 163, 74)),
                        (vr * .48f, vr * .36f, Color.FromArgb(65, 217, 119, 6))
                    ];
                    foreach (var (dx, dy, col) in vc)
                    {
                        using var vb = new SolidBrush(col);
                        using var vp = new Pen(Color.FromArgb(190, col.R, col.G, col.B), 1.3f);
                        g.FillEllipse(vb, cx + dx - vr, cy + dy - vr, vr * 2f, vr * 2f);
                        g.DrawEllipse(vp, cx + dx - vr, cy + dy - vr, vr * 2f, vr * 2f);
                    }
                    break;

                case StructureVariant.Concentric:
                    float maxR = Math.Min(r.Width, r.Height) * .44f;
                    Color[] ringCols = [Color.FromArgb(40, 217, 119, 6), Color.FromArgb(50, 5, 150, 105), Color.FromArgb(65, 37, 99, 235)];
                    float[] ringScales = [1.0f, 0.70f, 0.40f];
                    for (int ri = 0; ri < 3; ri++)
                    {
                        float rr = maxR * ringScales[ri];
                        using var rbBrush = new SolidBrush(ringCols[ri]);
                        using var rpPen = new Pen(Color.FromArgb(180, ringCols[ri].R, ringCols[ri].G, ringCols[ri].B), 1.2f);
                        g.FillEllipse(rbBrush, cx - rr, cy - rr, rr * 2f, rr * 2f);
                        g.DrawEllipse(rpPen, cx - rr, cy - rr, rr * 2f, rr * 2f);
                    }
                    float coreR = maxR * .18f;
                    g.FillEllipse(rootBrush, cx - coreR, cy - coreR, coreR * 2f, coreR * 2f);
                    break;

                case StructureVariant.PieChart:
                    float pr = Math.Min(r.Width, r.Height) * .41f;
                    var pieRect = new RectangleF(cx - pr, cy - pr, pr * 2f, pr * 2f);
                    (float start, float sweep, Color col)[] wedges =
                    [
                        (-90f, 145f, Color.FromArgb(220, 37, 99, 235)),
                        (55f, 105f, Color.FromArgb(220, 5, 150, 105)),
                        (160f, 65f, Color.FromArgb(220, 217, 119, 6)),
                        (225f, 45f, Color.FromArgb(220, 124, 58, 237))
                    ];
                    using (var gapPen = new Pen(t.Raised, 1.3f))
                    {
                        foreach (var (st, sw, col) in wedges)
                        {
                            using var wb = new SolidBrush(col);
                            g.FillPie(wb, pieRect, st, sw);
                            g.DrawPie(gapPen, pieRect, st, sw);
                        }
                    }
                    break;
            }
        }
    }
}

internal sealed class ThemeGallery : Panel
{
    private readonly bool compact;
    private readonly Action<MapTheme> onSelect;
    private readonly Action onSaveCustom;
    private readonly Action<string> onDeleteCustom;
    private readonly Action? onOpenEditor;
    private readonly TableLayoutPanel cards = new() { Dock = DockStyle.Top, AutoSize = true, ColumnCount = 2 };
    private readonly Label titleLabel;
    private readonly FluentButton? saveButton;
    private readonly FluentButton? editorButton;
    private readonly Panel? scrollHost;
    private bool dark;
    private Color accent = SystemColors.Highlight;

    public ThemeGallery(bool compact, Action<MapTheme> onSelect, Action onSaveCustom, Action<string> onDeleteCustom, Action? onOpenEditor = null)
    {
        this.compact = compact;
        this.onSelect = onSelect;
        this.onSaveCustom = onSaveCustom;
        this.onDeleteCustom = onDeleteCustom;
        this.onOpenEditor = onOpenEditor;
        AutoSize = true;
        // Viz StructureGallery: nabídka lišty si měřítko i šířku určuje sama.
        int U(int size) => compact ? size : LogicalToDeviceUnits(size);
        Padding = new(compact ? 0 : U(10));
        if (!compact)
        {
            MinimumSize = new(U(472), 0);
            MaximumSize = new(U(472), U(460));
        }

        titleLabel = new Label
        {
            Text = "Motivy listu", Dock = DockStyle.Top, Height = U(24),
            Font = new Font("Segoe UI", 9f, FontStyle.Bold), TextAlign = ContentAlignment.MiddleLeft,
            Padding = new(4, 0, 0, 4), Visible = !compact
        };

        cards.ColumnStyles.Add(new(SizeType.Percent, 50));
        cards.ColumnStyles.Add(new(SizeType.Percent, 50));
        if (!compact)
        {
            cards.ColumnCount = 4;
            cards.ColumnStyles.Clear();
            cards.ColumnStyles.Add(new(SizeType.Percent, 25f));
            cards.ColumnStyles.Add(new(SizeType.Percent, 25f));
            cards.ColumnStyles.Add(new(SizeType.Percent, 25f));
            cards.ColumnStyles.Add(new(SizeType.Percent, 25f));

            var actions = new TableLayoutPanel { Dock = DockStyle.Bottom, Height = U(38), ColumnCount = onOpenEditor != null ? 2 : 1, Padding = new(0, 6, 0, 0) };
            actions.ColumnStyles.Add(new(SizeType.Percent, onOpenEditor != null ? 55 : 100));
            saveButton = new FluentButton
            {
                Text = "+ Uložit současný…", Dock = DockStyle.Fill, Margin = new(2, 0, 3, 0)
            };
            saveButton.Click += (_, _) => onSaveCustom();
            actions.Controls.Add(saveButton, 0, 0);
            if (onOpenEditor != null)
            {
                actions.ColumnStyles.Add(new(SizeType.Percent, 45));
                editorButton = new FluentButton
                {
                    Text = "Editor motivů…", Dock = DockStyle.Fill, Margin = new(3, 0, 2, 0)
                };
                editorButton.Click += (_, _) => onOpenEditor();
                actions.Controls.Add(editorButton, 1, 0);
            }

            scrollHost = new Panel { Dock = DockStyle.Top, AutoSize = true, MaximumSize = new(U(452), U(352)), AutoScroll = true };
            PanelScroll.Attach(scrollHost);
            scrollHost.Controls.Add(cards);
            Controls.AddRange([actions, scrollHost, titleLabel]);
        }
        else
        {
            Controls.Add(cards);
        }
    }

    public void RefreshItems(NamedTheme[] customThemes, MapTheme? activeTheme)
    {
        cards.SuspendLayout();
        try
        {
            while (cards.Controls.Count > 0)
            {
                var c = cards.Controls[0];
                cards.Controls.RemoveAt(0);
                c.Dispose();
            }

            cards.RowStyles.Clear();
            cards.RowCount = 0;
            int cols = compact ? 2 : 4;
            int idx = 0;
            int cardW = compact ? 120 : LogicalToDeviceUnits(102);
            int cardH = compact ? 74 : LogicalToDeviceUnits(74);

            void AddCard(string name, MapTheme theme, bool custom)
            {
                bool isActive = activeTheme == theme;
                var card = new ThemeCard(name, theme, custom, isActive, () => onSelect(theme),
                    custom ? () => onDeleteCustom(name) : null)
                {
                    Size = new(cardW, cardH),
                    Dock = compact ? DockStyle.Fill : DockStyle.None,
                    Margin = new(3)
                };
                card.ApplyTheme(dark, accent);
                int row = idx / cols;
                if (row >= cards.RowCount)
                {
                    cards.RowCount = row + 1;
                    cards.RowStyles.Add(new(SizeType.Absolute, cardH + 6));
                }
                cards.Controls.Add(card, idx % cols, row);
                idx++;
            }

            foreach (var (name, theme) in MapTheme.BuiltIn) AddCard(name, theme, false);
            foreach (var item in customThemes) AddCard(item.Name, item.Theme, true);
        }
        finally { cards.ResumeLayout(); }
    }

    public void ApplyTheme(bool isDark, Color accentColor)
    {
        dark = isDark;
        accent = accentColor;
        var t = ControlTokens.For(dark);
        BackColor = t.Panel;
        ForeColor = t.Text;
        titleLabel.BackColor = t.Panel;
        titleLabel.ForeColor = t.Text;
        cards.BackColor = t.Panel;
        if (scrollHost != null) PanelScroll.ApplyTheme(scrollHost, dark);
        if (saveButton != null)
        {
            if (saveButton.Parent != null) saveButton.Parent.BackColor = t.Panel;
            saveButton.BackColor = t.Raised;
            saveButton.ForeColor = t.Text;
            saveButton.Accent = accent;
        }
        if (editorButton != null)
        {
            editorButton.BackColor = t.Raised;
            editorButton.ForeColor = t.Text;
            editorButton.Accent = accent;
        }
        foreach (Control c in cards.Controls)
            if (c is ThemeCard card) card.ApplyTheme(dark, accent);
    }

    private sealed class ThemeCard : FluentButton
    {
        private readonly MapTheme mapTheme;
        private readonly bool isCustom;
        private readonly bool isActive;
        private readonly Action? onDelete;
        private bool dark;
        private bool hoverDelete;

        public ThemeCard(string name, MapTheme mapTheme, bool isCustom, bool isActive, Action onSelect, Action? onDelete)
        {
            Text = name;
            AccessibleName = $"Motiv {name}";
            this.mapTheme = mapTheme;
            this.isCustom = isCustom;
            this.isActive = isActive;
            this.onDelete = onDelete;
            Click += (_, _) =>
            {
                if (isCustom && hoverDelete && onDelete != null) onDelete();
                else onSelect();
            };
        }

        private Rectangle DeleteRect => new(Width - LogicalToDeviceUnits(21), LogicalToDeviceUnits(5),
            LogicalToDeviceUnits(16), LogicalToDeviceUnits(16));

        public void ApplyTheme(bool isDark, Color accentColor)
        {
            dark = isDark;
            Accent = accentColor;
            Invalidate();
        }

        protected override void OnMouseMove(MouseEventArgs e)
        {
            base.OnMouseMove(e);
            if (!isCustom) return;
            bool next = DeleteRect.Contains(e.Location);
            if (next != hoverDelete) { hoverDelete = next; Invalidate(); }
        }

        protected override void OnMouseLeave(EventArgs e)
        {
            hoverDelete = false;
            base.OnMouseLeave(e);
        }

        private static Color FromRgb(int rgb) => Color.FromArgb(255, Color.FromArgb(rgb));

        protected override void OnPaint(PaintEventArgs e)
        {
            if (SystemInformation.HighContrast) { base.OnPaint(e); return; }
            var g = e.Graphics;
            g.SmoothingMode = SmoothingMode.AntiAlias;
            var t = ControlTokens.For(dark);
            g.Clear(t.Panel);

            var card = Rectangle.Inflate(ClientRectangle, -1, -1);
            int curve = LogicalToDeviceUnits(8);
            Color edge = isActive || (Focused && ShowFocusCues) ? Accent :
                Hovered ? UiChrome.Blend(t.Border, Accent, 55) : t.Border;
            using (var bg = new SolidBrush(t.Raised)) g.FillRoundedRectangle(bg, card, new Size(curve, curve));

            // Mini canvas preview with actual MapTheme colors
            int labelH = LogicalToDeviceUnits(22);
            var preview = new Rectangle(card.Left + 4, card.Top + 4, card.Width - 8, Math.Max(14, card.Height - labelH - 6));
            using (var canvasFill = new SolidBrush(FromRgb(mapTheme.Background)))
                g.FillRoundedRectangle(canvasFill, preview, new Size(5, 5));

            float cy = preview.Top + preview.Height / 2f;
            float rx = preview.Left + preview.Width * .22f;
            float mx = preview.Left + preview.Width * .56f;
            float tx = preview.Left + preview.Width * .85f;
            float dy = Math.Max(6f, preview.Height * .24f);
            var paired = MapTheme.DefaultPaletteFor(mapTheme);
            Style mainTop = paired != null && paired.Colors.Length >= 1
                ? mapTheme.Main with { Fill = paired.Colors[0], Line = paired.Colors[0] }
                : mapTheme.Main;
            Style mainBot = paired != null && paired.Colors.Length >= 2
                ? mapTheme.Main with { Fill = paired.Colors[1], Line = paired.Colors[1] }
                : mapTheme.Main;

            void DrawBranchLink(float x1, float y1, float x2, float y2, int rgb)
            {
                using var lp = new Pen(FromRgb(rgb), mapTheme.Main.Thickness >= 3 ? 1.8f : 1.3f);
                if (mapTheme.Main.Link == Link.Elbow)
                {
                    float mid = (x1 + x2) * 0.5f;
                    g.DrawLine(lp, x1, y1, mid, y1);
                    g.DrawLine(lp, mid, y1, mid, y2);
                    g.DrawLine(lp, mid, y2, x2, y2);
                }
                else
                {
                    g.DrawLine(lp, x1, y1, x2, y2);
                }
            }

            DrawBranchLink(rx + 8, cy, mx - 6, cy - dy * 0.65f, mainTop.Line);
            DrawBranchLink(rx + 8, cy, mx - 6, cy + dy * 0.65f, mainBot.Line);
            DrawBranchLink(mx + 6, cy - dy * 0.65f, tx - 5, cy - dy * 0.65f, mainTop.Line);
            DrawBranchLink(mx + 6, cy + dy * 0.65f, tx - 5, cy + dy * 0.65f, mainBot.Line);

            void DrawMiniNode(float cx, float ny, float w, float h, Style s)
            {
                var nr = Rectangle.Round(new RectangleF(cx - w / 2f, ny - h / 2f, w, h));
                int r = s.Shape == Shape.Rectangle ? 1 : s.Shape == Shape.Capsule ? Math.Max(2, nr.Height) : 4;
                using var fill = new SolidBrush(FromRgb(s.Fill));
                if (s.Shape == Shape.Ellipse) g.FillEllipse(fill, nr);
                else g.FillRoundedRectangle(fill, nr, new Size(r, r));
                if (s.Weight > 0)
                {
                    using var bp = new Pen(FromRgb(s.Border), 1f);
                    if (s.Shape == Shape.Ellipse) g.DrawEllipse(bp, nr);
                    else g.DrawRoundedRectangle(bp, nr, new Size(r, r));
                }
            }

            DrawMiniNode(rx, cy, Math.Max(15, preview.Width * .24f), Math.Max(11, preview.Height * .36f), mapTheme.Root);
            DrawMiniNode(mx, cy - dy * 0.65f, Math.Max(13, preview.Width * .20f), Math.Max(8, preview.Height * .26f), mainTop);
            DrawMiniNode(mx, cy + dy * 0.65f, Math.Max(13, preview.Width * .20f), Math.Max(8, preview.Height * .26f), mainBot);
            DrawMiniNode(tx, cy - dy * 0.65f, Math.Max(11, preview.Width * .17f), Math.Max(7, preview.Height * .22f), mapTheme.Topic);
            DrawMiniNode(tx, cy + dy * 0.65f, Math.Max(11, preview.Width * .17f), Math.Max(7, preview.Height * .22f), mapTheme.Topic);

            if (isCustom && (Hovered || hoverDelete))
            {
                var dr = DeleteRect;
                using var delBg = new SolidBrush(hoverDelete ? t.Error : Color.FromArgb(185, t.Panel));
                g.FillEllipse(delBg, dr);
                UiChrome.DrawIcon(g, UiIcon.Close, RectangleF.Inflate(dr, -3, -3), hoverDelete ? Color.White : t.Text, 1.3f);
            }

            using (var pen = new Pen(edge, isActive || (Focused && ShowFocusCues) ? 1.8f : 1f))
                g.DrawRoundedRectangle(pen, card, new Size(curve, curve));

            var labelRect = new Rectangle(card.Left + 4, card.Bottom - labelH, card.Width - 8, labelH - 2);
            using var labelFont = new Font("Segoe UI", 8.2f, isActive ? FontStyle.Bold : FontStyle.Regular);
            TextRenderer.DrawText(g, Text, labelFont, labelRect, isActive ? (dark ? Color.White : t.Text) : t.Text,
                TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis | TextFormatFlags.NoPrefix);
        }
    }
}
