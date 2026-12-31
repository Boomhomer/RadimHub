namespace RadimHub.VisualIdentity;

/// <summary>
/// Harvester (motif E of docs/HARVESTER_ARTWORK.md): a crate with a collected document and a product picture, its buckle is a
/// glowing chip. Hero adds a rear disc and two traces; Small has its own simpler shapes.
/// </summary>
internal static class HarvesterArtwork
{
    public static void Paint(Graphics g, ArtworkVariant variant, ArtworkPalette p)
    {
        if (variant == ArtworkVariant.Small) { PaintSmall(g, p); return; }
        bool hero = variant == ArtworkVariant.Hero;
        float line = hero ? 1.25f : 1.8f, detail = hero ? .95f : 1.4f;
        if (hero) PaintHeroRear(g, p);

        ArtworkInk.Rotated(g, -9, 14, 14, () =>
        {
            using (var page = Shape.Rect(8, 5, 13, 17, 1.8f)) { ArtworkInk.Body(g, page, p); ArtworkInk.Stroke(g, page, p.Line, line); }
            ArtworkInk.Line(g, p.Line, detail, new(11, 9.5f), new(18, 9.5f));
            ArtworkInk.Line(g, p.Line, detail, new(11, 13), new(18, 13));
        });
        ArtworkInk.Rotated(g, 8, 25, 14, () =>
        {
            using (var picture = Shape.Rect(18, 6, 15, 15, 1.8f)) { ArtworkInk.Key(g, picture, p); ArtworkInk.Stroke(g, picture, p.Line, line); }
            ArtworkInk.Line(g, p.OnKey, detail, new(20.5f, 17), new(24, 12.5f), new(27, 16), new(28.5f, 14.5f), new(30.5f, 17));
            using var sun = Shape.Circle(28.4f, 10, 1.2f);
            ArtworkInk.Fill(g, sun, p.OnKey);
        });
        using (var crate = Shape.Polygon(new(5, 19.5f), new(35, 19.5f), new(32.5f, 35.5f), new(7.5f, 35.5f)))
        {
            ArtworkInk.Body(g, crate, p);
            ArtworkInk.Stroke(g, crate, p.Line, line);
        }
        foreach (var (from, to, y) in new[] { (6f, 16f, 25f), (24, 34, 25), (7, 16, 30.5f), (24, 33, 30.5f) }) ArtworkInk.Line(g, p.Line, detail, new(from, y), new(to, y));

        if (p.Dark && !p.Mono && !p.Glow.IsEmpty)
            foreach ((float pad, int alpha) in new[] { (2.8f, 16), (1.8f, 26), (.9f, 40) })
            {
                using var halo = Shape.Rect(16.5f - pad, 24 - pad, 7 + 2 * pad, 7 + 2 * pad, 1.4f + pad * .6f);
                ArtworkInk.Fill(g, halo, Color.FromArgb(alpha, p.Glow));
            }
        using (var chip = Shape.Rect(16.5f, 24, 7, 7, 1.4f)) { ArtworkInk.Key(g, chip, p); ArtworkInk.Stroke(g, chip, p.Line, line); }
        using var core = Shape.Rect(18.32f, 25.82f, 3.36f, 3.36f, .7f);
        ArtworkInk.Stroke(g, core, p.OnKey, .8f * detail);
    }

    private static void PaintSmall(Graphics g, ArtworkPalette p)
    {
        const float line = 2.4f;
        using (var page = new Shape().M(6.5f, 19).V(7.5f).A(2.4f, true, 8.9f, 5.1f).H(15).V(19).Z()) { ArtworkInk.Body(g, page, p); ArtworkInk.Stroke(g, page, p.Line, line); }
        using (var picture = Shape.Rect(15.5f, 3, 18.5f, 20, 2.6f)) ArtworkInk.Key(g, picture, p);
        ArtworkInk.Line(g, p.OnKey, 2.2f, new(19, 16.5f), new(23.5f, 10.5f), new(30.5f, 17.5f));
        using (var crate = Shape.Polygon(new(4, 20), new(36, 20), new(33.5f, 36), new(6.5f, 36))) { ArtworkInk.Body(g, crate, p); ArtworkInk.Stroke(g, crate, p.Line, line); }
        using var chip = Shape.Rect(16, 25, 8, 6.5f, 1.3f);
        ArtworkInk.Key(g, chip, p);
    }

    private static void PaintHeroRear(Graphics g, ArtworkPalette p)
    {
        using (var disc = Shape.Circle(20, 20, 17.2f)) { ArtworkInk.Fill(g, disc, p.Back); ArtworkInk.Stroke(g, disc, p.BackLine, .8f); }
        ArtworkInk.Line(g, p.BackLine, .8f, new(5, 28), new(.5f, 28), new(-2.5f, 25), new(-2.5f, 20));
        ArtworkInk.Line(g, p.BackLine, .8f, new(35, 28), new(39.5f, 28), new(42.5f, 25), new(42.5f, 12));
        foreach (PointF c in new PointF[] { new(-2.5f, 18.7f), new(42.5f, 10.7f) })
        {
            using var via = Shape.Circle(c.X, c.Y, 1.3f);
            ArtworkInk.Fill(g, via, p.Back);
            ArtworkInk.Stroke(g, via, p.BackLine, .8f);
        }
    }
}
