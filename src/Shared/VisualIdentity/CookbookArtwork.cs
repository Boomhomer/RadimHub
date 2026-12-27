namespace RadimHub.VisualIdentity;

/// <summary>
/// Cookbook (motif A of docs/COOKBOOK_ARTWORK.md): a pot whose steam is three 0/45/90° PCB traces into vias and whose heat
/// is a glowing chip in the body. Hero adds a rear disc and two outer traces; Small keeps the pot, two strands of steam and
/// the chip.
/// </summary>
internal static class CookbookArtwork
{
    public static void Paint(Graphics g, ArtworkVariant variant, ArtworkPalette p)
    {
        bool hero = variant == ArtworkVariant.Hero, small = variant == ArtworkVariant.Small;
        float line = hero ? 1.25f : small ? 2.4f : 1.8f, detail = hero ? .95f : small ? 2.4f : 1.4f;
        if (hero) PaintHeroRear(g, p);

        float handle = small ? 24.5f : 24, reach = small ? 4 : 4.5f;
        ArtworkInk.Line(g, p.Line, 1.7f * line, new(7.5f, handle), new(reach, handle));
        ArtworkInk.Line(g, p.Line, 1.7f * line, new(32.5f, handle), new(40 - reach, handle));
        using (var body = new Shape().M(7.5f, 19).H(32.5f).V(29.5f).A(5.5f, true, 27, 35).H(13).A(5.5f, true, 7.5f, 29.5f).Z())
        {
            ArtworkInk.Body(g, body, p);
            ArtworkInk.Stroke(g, body, p.Line, line);
        }

        if (small)
        {
            ArtworkInk.Line(g, p.Line, detail, new(14, 11), new(14, 9), new(17, 6), new(17, 4));
            ArtworkInk.Line(g, p.Line, detail, new(23, 11), new(23, 9), new(26, 6), new(26, 4));
        }
        else
        {
            ArtworkInk.Line(g, p.Line, detail, new(11.5f, 16), new(11.5f, 13.5f), new(8.5f, 10.5f), new(8.5f, 7.5f));
            ArtworkInk.Line(g, p.Line, detail, new(20, 16), new(20, 6.2f));
            ArtworkInk.Line(g, p.Line, detail, new(28.5f, 16), new(28.5f, 13.5f), new(31.5f, 10.5f), new(31.5f, 7.5f));
            foreach (PointF c in new PointF[] { new(8.5f, 6), new(20, 4.6f), new(31.5f, 6) })
            {
                using (var via = Shape.Circle(c.X, c.Y, 1.7f)) { ArtworkInk.Body(g, via, p); ArtworkInk.Stroke(g, via, p.Line, line); }
                using var hole = Shape.Circle(c.X, c.Y, .6f);
                ArtworkInk.Fill(g, hole, p.Recess);
            }
        }

        using (var rim = small ? Shape.Rect(5.5f, 15, 29, 5, 2.2f) : Shape.Rect(5.5f, 15.6f, 29, 4.4f, 2))
        {
            ArtworkInk.Body(g, rim, p);
            ArtworkInk.Stroke(g, rim, p.Line, line);
        }
        if (!small)
        {
            ArtworkInk.Line(g, p.Line, detail, new(18, 31.2f), new(18, 35));
            ArtworkInk.Line(g, p.Line, detail, new(22, 31.2f), new(22, 35));
        }

        RectangleF chip = small ? new(15.4f, 23.2f, 9.2f, 7.6f) : new(16, 23.2f, 8, 8);
        float radius = small ? 1.4f : 1.6f;
        if (p.Dark && !p.Mono && !p.Glow.IsEmpty)
            foreach ((float pad, int alpha) in new[] { (2.8f, 16), (1.8f, 26), (.9f, 40) })
            {
                using var halo = Shape.Rect(chip.X - pad, chip.Y - pad, chip.Width + 2 * pad, chip.Height + 2 * pad, radius + pad * .6f);
                ArtworkInk.Fill(g, halo, Color.FromArgb(alpha, p.Glow));
            }
        using (var heat = Shape.Rect(chip.X, chip.Y, chip.Width, chip.Height, radius))
        {
            ArtworkInk.Key(g, heat, p);
            if (!small) ArtworkInk.Stroke(g, heat, p.Line, line);
        }
        if (small) return;
        using var core = Shape.Rect(18.08f, 25.2f, 3.84f, 4, .8f);
        ArtworkInk.Stroke(g, core, p.OnKey, detail);
    }

    private static void PaintHeroRear(Graphics g, ArtworkPalette p)
    {
        using (var disc = Shape.Circle(20, 20, 17.2f)) { ArtworkInk.Fill(g, disc, p.Back); ArtworkInk.Stroke(g, disc, p.BackLine, .8f); }
        ArtworkInk.Line(g, p.BackLine, .8f, new(4.5f, 25), new(.5f, 25), new(-2.5f, 22), new(-2.5f, 17));
        ArtworkInk.Line(g, p.BackLine, .8f, new(35.5f, 25), new(39.5f, 25), new(42.5f, 28), new(42.5f, 33));
        foreach (PointF c in new PointF[] { new(-2.5f, 15.7f), new(42.5f, 34.3f) })
        {
            using var via = Shape.Circle(c.X, c.Y, 1.3f);
            ArtworkInk.Fill(g, via, p.Back);
            ArtworkInk.Stroke(g, via, p.BackLine, .8f);
        }
    }
}
