namespace RadimHub.VisualIdentity;

/// <summary>
/// Arcade (Minihry): sleek rounded gamepad controller with a left D-pad and right glowing 4-button diamond,
/// crowned by a compact 3×3 puzzle mini-grid badge. Hero adds a rear disc and two circuit traces.
/// </summary>
internal static class ArcadeArtwork
{
    public static void Paint(Graphics g, ArtworkVariant variant, ArtworkPalette p)
    {
        if (variant == ArtworkVariant.Small) { PaintSmall(g, p); return; }
        bool hero = variant == ArtworkVariant.Hero;
        float line = hero ? 1.25f : 1.8f, detail = hero ? .95f : 1.35f;
        if (hero) PaintHeroRear(g, p);

        // Mini 3x3 puzzle tile floating slightly behind top-center
        using (var grid = Shape.Rect(13.5f, 4.5f, 13, 12.5f, 2f))
        {
            ArtworkInk.Fill(g, grid, p.Recess);
            ArtworkInk.Stroke(g, grid, p.Line, line * .9f);
        }
        foreach (float x in new[] { 17.8f, 22.2f }) ArtworkInk.Line(g, p.Soft, detail * .85f, new(x, 5.4f), new(x, 16.2f));
        foreach (float y in new[] { 8.7f, 12.9f }) ArtworkInk.Line(g, p.Soft, detail * .85f, new(14.4f, y), new(25.6f, y));
        using (var litCell = Shape.Rect(18.3f, 9.2f, 3.4f, 3.2f, .7f)) ArtworkInk.Key(g, litCell, p);

        // Main rounded gamepad body
        using (var body = new Shape()
            .M(10.5f, 16.5f)
            .H(29.5f)
            .A(6.2f, true, 35.4f, 23.6f)
            .L(33.8f, 31.8f)
            .A(4.2f, true, 26.2f, 33.4f)
            .L(24.0f, 29.2f)
            .H(16.0f)
            .L(13.8f, 33.4f)
            .A(4.2f, true, 6.2f, 31.8f)
            .L(4.6f, 23.6f)
            .A(6.2f, true, 10.5f, 16.5f)
            .Z())
        {
            ArtworkInk.Body(g, body, p);
            ArtworkInk.Stroke(g, body, p.Line, line);
        }

        // Left D-pad
        ArtworkInk.Line(g, p.Line, detail * 1.45f, new(10.6f, 23.2f), new(16.0f, 23.2f));
        ArtworkInk.Line(g, p.Line, detail * 1.45f, new(13.3f, 20.5f), new(13.3f, 25.9f));

        // Right 4-button diamond cluster with dark-mode glow halo
        PointF[] buttons = [new(27.2f, 20.6f), new(29.9f, 23.2f), new(27.2f, 25.8f), new(24.5f, 23.2f)];
        if (p.Dark && !p.Mono && !p.Glow.IsEmpty)
        {
            foreach ((float rad, int alpha) in new[] { (5.8f, 16), (4.4f, 26), (3.0f, 38) })
            {
                using var halo = Shape.Circle(27.2f, 23.2f, rad);
                ArtworkInk.Fill(g, halo, Color.FromArgb(alpha, p.Glow));
            }
        }
        foreach (PointF b in buttons)
        {
            using var dot = Shape.Circle(b.X, b.Y, 1.35f);
            ArtworkInk.Key(g, dot, p);
            ArtworkInk.Stroke(g, dot, p.Line, detail * .7f);
        }
    }

    private static void PaintSmall(Graphics g, ArtworkPalette p)
    {
        const float line = 2.4f;
        using (var body = Shape.Rect(4, 12, 32, 20, 7f))
        {
            ArtworkInk.Body(g, body, p);
            ArtworkInk.Stroke(g, body, p.Line, line);
        }
        ArtworkInk.Line(g, p.Line, 2.6f, new(10, 22), new(16.5f, 22));
        ArtworkInk.Line(g, p.Line, 2.6f, new(13.25f, 18.8f), new(13.25f, 25.2f));
        using (var b1 = Shape.Circle(27.5f, 19.5f, 2.3f)) ArtworkInk.Key(g, b1, p);
        using (var b2 = Shape.Circle(24.5f, 24.5f, 2.3f)) ArtworkInk.Key(g, b2, p);
    }

    private static void PaintHeroRear(Graphics g, ArtworkPalette p)
    {
        using (var disc = Shape.Circle(20, 20, 17.2f)) { ArtworkInk.Fill(g, disc, p.Back); ArtworkInk.Stroke(g, disc, p.BackLine, .8f); }
        ArtworkInk.Line(g, p.BackLine, .8f, new(4, 14), new(-.5f, 14), new(-3f, 16.5f), new(-3f, 23));
        ArtworkInk.Line(g, p.BackLine, .8f, new(36, 14), new(40.5f, 14), new(43f, 16.5f), new(43f, 26));
        foreach (PointF c in new PointF[] { new(-3f, 24.3f), new(43f, 27.3f) })
        {
            using var via = Shape.Circle(c.X, c.Y, 1.3f);
            ArtworkInk.Fill(g, via, p.Back);
            ArtworkInk.Stroke(g, via, p.BackLine, .8f);
        }
    }
}
