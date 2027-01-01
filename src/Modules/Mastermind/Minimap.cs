using System.Drawing.Drawing2D;
using RadimHub.Controls;
using SkiaSharp;

namespace RadimHub.Mastermind;

/// <summary>
/// Pure coordinate mapping between world space and minimap panel space.
/// Handles negative world coordinates, empty/single-node maps, and arbitrary aspect ratios.
/// </summary>
internal readonly record struct MinimapTransform(
    SKRect WorldBounds,
    float Scale,
    float OffsetX,
    float OffsetY,
    float PanelWidth,
    float PanelHeight)
{
    public const float Padding = 8f;

    public static MinimapTransform Create(SKRect contentBounds, SKRect viewportWorld, float panelWidth, float panelHeight)
    {
        float pw = MathF.Max(16f, panelWidth);
        float ph = MathF.Max(16f, panelHeight);
        var bounds = contentBounds.IsEmpty
            ? new SKRect(-100, -60, 100, 60)
            : contentBounds;
        if (!viewportWorld.IsEmpty && viewportWorld.Width > 0 && viewportWorld.Height > 0)
            bounds = SKRect.Union(bounds, viewportWorld);

        float marginX = MathF.Max(36f, bounds.Width * 0.08f);
        float marginY = MathF.Max(36f, bounds.Height * 0.08f);
        bounds = SKRect.Inflate(bounds, marginX, marginY);
        if (bounds.Width < 120f) bounds = SKRect.Inflate(bounds, (120f - bounds.Width) / 2f, 0);
        if (bounds.Height < 80f) bounds = SKRect.Inflate(bounds, 0, (80f - bounds.Height) / 2f);

        float innerW = MathF.Max(8f, pw - 2f * Padding);
        float innerH = MathF.Max(8f, ph - 2f * Padding);
        float scale = MathF.Min(innerW / bounds.Width, innerH / bounds.Height);
        float drawW = bounds.Width * scale;
        float drawH = bounds.Height * scale;
        float ox = (pw - drawW) / 2f - bounds.Left * scale;
        float oy = (ph - drawH) / 2f - bounds.Top * scale;
        return new(bounds, scale, ox, oy, pw, ph);
    }

    public SKPoint WorldToMini(SKPoint world) => new(world.X * Scale + OffsetX, world.Y * Scale + OffsetY);

    public SKPoint MiniToWorld(SKPoint mini) => new((mini.X - OffsetX) / Scale, (mini.Y - OffsetY) / Scale);

    public SKRect WorldRectToMini(SKRect worldRect)
    {
        var tl = WorldToMini(new SKPoint(worldRect.Left, worldRect.Top));
        var br = WorldToMini(new SKPoint(worldRect.Right, worldRect.Bottom));
        return new SKRect(tl.X, tl.Y, br.X, br.Y);
    }
}

internal sealed class MinimapControl : Control
{
    private Geometry? scene;
    private SKRect viewportWorld;
    private int mapBackground = 0xf6f8fc;
    private bool dark;
    private Color accent = SystemColors.Highlight;
    private bool dragging;
    private MinimapTransform transform;

    public event Action<SKPoint>? CenterRequested;
    public event Action? CollapseRequested;

    public MinimapControl()
    {
        SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer
            | ControlStyles.UserPaint | ControlStyles.ResizeRedraw, true);
        TabStop = false;
        AccessibleName = "Minimapa plátna";
        Cursor = Cursors.Hand;
    }

    internal MinimapTransform CurrentTransform => transform;

    public void UpdateState(Geometry currentScene, SKRect visibleWorld, int backgroundRgb)
    {
        scene = currentScene;
        viewportWorld = visibleWorld;
        mapBackground = backgroundRgb;
        RecomputeTransform();
        Invalidate();
    }

    public void ApplyTheme(bool isDark, Color accentColor)
    {
        dark = isDark;
        accent = accentColor;
        Invalidate();
    }

    protected override void OnResize(EventArgs e)
    {
        base.OnResize(e);
        RecomputeTransform();
    }

    private void RecomputeTransform()
    {
        var content = scene is { Boxes.Count: > 0 } ? scene.Bounds : SKRect.Empty;
        transform = MinimapTransform.Create(content, viewportWorld, ClientSize.Width, ClientSize.Height);
    }

    private Rectangle CloseButtonRect()
    {
        int sz = LogicalToDeviceUnits(18);
        int pad = LogicalToDeviceUnits(4);
        return new Rectangle(Math.Max(0, ClientSize.Width - sz - pad), pad, sz, sz);
    }

    protected override void OnMouseDown(MouseEventArgs e)
    {
        base.OnMouseDown(e);
        if (e.Button != MouseButtons.Left) return;
        if (CloseButtonRect().Contains(e.Location))
        {
            CollapseRequested?.Invoke();
            return;
        }
        dragging = true;
        Capture = true;
        NavigateTo(e.Location);
    }

    protected override void OnMouseMove(MouseEventArgs e)
    {
        base.OnMouseMove(e);
        if (!dragging) return;
        if (e.Button != MouseButtons.Left) { dragging = false; Capture = false; return; }
        NavigateTo(e.Location);
    }

    protected override void OnMouseUp(MouseEventArgs e)
    {
        base.OnMouseUp(e);
        if (dragging)
        {
            dragging = false;
            Capture = false;
        }
    }

    private void NavigateTo(Point point)
    {
        if (transform.Scale <= 0) return;
        var world = transform.MiniToWorld(new SKPoint(point.X, point.Y));
        CenterRequested?.Invoke(world);
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        var g = e.Graphics;
        g.SmoothingMode = SmoothingMode.AntiAlias;
        var t = ControlTokens.For(dark);

        Color surfaceBg = Color.FromArgb(
            (mapBackground >> 16) & 0xff,
            (mapBackground >> 8) & 0xff,
            mapBackground & 0xff);
        Color cardBg = UiChrome.Blend(t.Panel, surfaceBg, 55);
        int curve = LogicalToDeviceUnits(8);
        var card = new Rectangle(0, 0, Math.Max(1, ClientSize.Width - 1), Math.Max(1, ClientSize.Height - 1));

        using (var bg = new SolidBrush(cardBg))
            g.FillRoundedRectangle(bg, card, new Size(curve, curve));

        if (scene is { Boxes.Count: > 0 } && transform.Scale > 0)
        {
            var clipState = g.Save();
            g.SetClip(Rectangle.Inflate(card, -2, -2));

            Color edgeColor = Color.FromArgb(140, dark ? Color.FromArgb(170, 186, 214) : Color.FromArgb(95, 114, 145));
            using var edgePen = new Pen(edgeColor, 1f);

            foreach (var spine in scene.Spines)
            {
                var p1 = transform.WorldToMini(spine.Start);
                var p2 = transform.WorldToMini(spine.End);
                g.DrawLine(edgePen, p1.X, p1.Y, p2.X, p2.Y);
            }

            foreach (var q in scene.MatrixQuadrants)
            {
                var qr = transform.WorldRectToMini(q.CardBounds);
                g.DrawRectangle(edgePen, qr.Left, qr.Top, MathF.Max(2f, qr.Width), MathF.Max(2f, qr.Height));
            }

            foreach (var vc in scene.VennCircles)
            {
                var vr = transform.WorldRectToMini(new SKRect(vc.Center.X - vc.Radius, vc.Center.Y - vc.Radius, vc.Center.X + vc.Radius, vc.Center.Y + vc.Radius));
                Color c = Color.FromArgb((vc.AccentRgb >> 16) & 0xff, (vc.AccentRgb >> 8) & 0xff, vc.AccentRgb & 0xff);
                using var vb = new SolidBrush(Color.FromArgb(40, c));
                using var vp = new Pen(Color.FromArgb(145, c), 1f);
                g.FillEllipse(vb, vr.Left, vr.Top, vr.Width, vr.Height);
                g.DrawEllipse(vp, vr.Left, vr.Top, vr.Width, vr.Height);
            }

            for (int i = scene.ConcentricRings.Count - 1; i >= 0; i--)
            {
                var cr = scene.ConcentricRings[i];
                var rr = transform.WorldRectToMini(new SKRect(cr.Center.X - cr.OuterRadius, cr.Center.Y - cr.OuterRadius, cr.Center.X + cr.OuterRadius, cr.Center.Y + cr.OuterRadius));
                Color c = Color.FromArgb((cr.AccentRgb >> 16) & 0xff, (cr.AccentRgb >> 8) & 0xff, cr.AccentRgb & 0xff);
                using var rb = new SolidBrush(Color.FromArgb(26, c));
                using var rp = new Pen(Color.FromArgb(135, c), 1f);
                g.FillEllipse(rb, rr.Left, rr.Top, rr.Width, rr.Height);
                g.DrawEllipse(rp, rr.Left, rr.Top, rr.Width, rr.Height);
            }

            foreach (var sl in scene.PieSlices)
            {
                var pr = transform.WorldRectToMini(new SKRect(sl.Center.X - sl.Radius, sl.Center.Y - sl.Radius, sl.Center.X + sl.Radius, sl.Center.Y + sl.Radius));
                if (pr.Width < 2f || pr.Height < 2f) continue;
                Color c = Color.FromArgb((sl.FillRgb >> 16) & 0xff, (sl.FillRgb >> 8) & 0xff, sl.FillRgb & 0xff);
                using var pb = new SolidBrush(c);
                g.FillPie(pb, pr.Left, pr.Top, pr.Width, pr.Height, sl.StartAngleDeg, sl.SweepAngleDeg);
            }

            foreach (var bridge in scene.FamilyBridges)
            {
                var p1 = transform.WorldToMini(bridge.Left);
                var p2 = transform.WorldToMini(bridge.Right);
                g.DrawLine(edgePen, p1.X, p1.Y, p2.X, p2.Y);
            }

            foreach (var br in scene.FamilyBranches)
            {
                if (br.ChildTops.Length == 0) continue;
                var stem = transform.WorldToMini(br.StemTop);
                var busRef = transform.WorldToMini(new SKPoint(br.StemTop.X, br.BusY));
                g.DrawLine(edgePen, stem.X, stem.Y, stem.X, busRef.Y);
                float minX = stem.X, maxX = stem.X;
                foreach (var ct in br.ChildTops)
                {
                    var mp = transform.WorldToMini(ct);
                    minX = MathF.Min(minX, mp.X);
                    maxX = MathF.Max(maxX, mp.X);
                    g.DrawLine(edgePen, mp.X, busRef.Y, mp.X, mp.Y);
                }
                if (maxX - minX > 0.5f) g.DrawLine(edgePen, minX, busRef.Y, maxX, busRef.Y);
            }

            foreach (var box in scene.Boxes.Values)
            {
                if (box.Node.ParentId is not Guid pid || !scene.Boxes.TryGetValue(pid, out var parent)) continue;
                if (scene.MatrixSuppressedParentEdges.Contains(box.Node.Id)
                    || scene.CycleSuppressedParentEdges.Contains(box.Node.Id)
                    || scene.FamilySuppressedParentEdges.Contains(box.Node.Id)
                    || scene.VennSuppressedParentEdges.Contains(box.Node.Id)
                    || scene.ConcentricSuppressedParentEdges.Contains(box.Node.Id)
                    || scene.PieSuppressedParentEdges.Contains(box.Node.Id)) continue;
                var p1 = transform.WorldToMini(new SKPoint(parent.Center.X, parent.Center.Y));
                var p2 = transform.WorldToMini(new SKPoint(box.Center.X, box.Center.Y));
                g.DrawLine(edgePen, p1.X, p1.Y, p2.X, p2.Y);
            }

            foreach (var box in scene.Boxes.Values)
            {
                var mr = transform.WorldRectToMini(box.Bounds);
                float w = MathF.Max(2.5f, mr.Width);
                float h = MathF.Max(1.8f, mr.Height);
                float x = mr.MidX - w / 2f;
                float y = mr.MidY - h / 2f;
                int rgb = box.ResolvedStyle.Fill;
                Color nodeColor = Color.FromArgb((rgb >> 16) & 0xff, (rgb >> 8) & 0xff, rgb & 0xff);
                if (Math.Abs(nodeColor.R - cardBg.R) + Math.Abs(nodeColor.G - cardBg.G) + Math.Abs(nodeColor.B - cardBg.B) < 40)
                    nodeColor = UiChrome.Blend(nodeColor, t.Text, 38);
                using var nodeBrush = new SolidBrush(nodeColor);
                g.FillRectangle(nodeBrush, x, y, w, h);
            }

            if (!viewportWorld.IsEmpty && viewportWorld.Width > 0 && viewportWorld.Height > 0)
            {
                var vr = transform.WorldRectToMini(viewportWorld);
                float vw = MathF.Max(8f, vr.Width);
                float vh = MathF.Max(6f, vr.Height);
                float vx = vr.MidX - vw / 2f;
                float vy = vr.MidY - vh / 2f;
                using var vpFill = new SolidBrush(Color.FromArgb(42, accent));
                using var vpPen = new Pen(accent, 1.5f);
                g.FillRectangle(vpFill, vx, vy, vw, vh);
                g.DrawRectangle(vpPen, vx, vy, vw, vh);
            }

            g.Restore(clipState);
        }

        // Subtle collapse "×" button in top-right corner
        var closeRect = CloseButtonRect();
        using (var closeBg = new SolidBrush(Color.FromArgb(175, t.Panel)))
            g.FillEllipse(closeBg, closeRect);
        using (var closePen = new Pen(t.Muted, 1.3f) { StartCap = LineCap.Round, EndCap = LineCap.Round })
        {
            int inset = LogicalToDeviceUnits(5);
            g.DrawLine(closePen, closeRect.Left + inset, closeRect.Top + inset, closeRect.Right - inset, closeRect.Bottom - inset);
            g.DrawLine(closePen, closeRect.Right - inset, closeRect.Top + inset, closeRect.Left + inset, closeRect.Bottom - inset);
        }

        using var borderPen = new Pen(t.Border, 1f);
        g.DrawRoundedRectangle(borderPen, card, new Size(curve, curve));
    }
}
