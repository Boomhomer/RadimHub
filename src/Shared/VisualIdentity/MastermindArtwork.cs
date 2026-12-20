namespace RadimHub.VisualIdentity;

/// <summary>
/// Mastermind (SET-R17 / MM-ART): brain made of two hemispheres with a glowing center chip and 0/45/90° PCB traces
/// into five vias. Hero adds a rear layer of six outer traces and vias; Small keeps only the hemispheres and chip.
/// Geometry transcribed verbatim from docs/MASTERMIND_ARTWORK.md and docs/evidence/mastermind-artwork/*.svg.
/// </summary>
internal static class MastermindArtwork
{
    public static void Paint(Graphics g, ArtworkVariant variant, ArtworkPalette p)
    {
        bool hero = variant == ArtworkVariant.Hero, small = variant == ArtworkVariant.Small;
        float line = hero ? 1.25f : small ? 2.3f : 1.9f;
        float detail = hero ? 0.95f : 1.5f;

        if (hero) PaintHeroRear(g, p);

        // Two mirrored brain hemispheres (gap 2.4 around x = 20)
        using (var left = Hemisphere(mirror: false))
        {
            ArtworkInk.Body(g, left, p);
            ArtworkInk.Stroke(g, left, p.Line, line);
        }
        using (var right = Hemisphere(mirror: true))
        {
            ArtworkInk.Body(g, right, p);
            ArtworkInk.Stroke(g, right, p.Line, line);
        }

        if (!small)
        {
            // PCB traces (0/45/90°) from chip to five vias
            ArtworkInk.Line(g, p.Line, detail, new(15.5f, 18f), new(12.5f, 18f), new(10f, 15.5f), new(10f, 12.5f));
            ArtworkInk.Line(g, p.Line, detail, new(15.5f, 23f), new(11.5f, 23f), new(9f, 25.5f));
            ArtworkInk.Line(g, p.Line, detail, new(24.5f, 18f), new(27.5f, 18f), new(30f, 15.5f), new(30f, 12.5f));
            ArtworkInk.Line(g, p.Line, detail, new(24.5f, 23f), new(28.5f, 23f), new(31f, 25.5f));
            ArtworkInk.Line(g, p.Line, detail, new(20f, 15.5f), new(20f, 9.5f));

            // Five vias (body fill + line stroke + recess hole)
            foreach (PointF c in new PointF[] { new(10f, 11.2f), new(30f, 11.2f), new(8.2f, 26.3f), new(31.8f, 26.3f), new(20f, 8.2f) })
            {
                using (var via = Shape.Circle(c.X, c.Y, 1.7f))
                {
                    ArtworkInk.Body(g, via, p);
                    ArtworkInk.Stroke(g, via, p.Line, line);
                }
                using var hole = Shape.Circle(c.X, c.Y, 0.6f);
                ArtworkInk.Fill(g, hole, p.Recess);
            }
        }

        // Soft cyan chip glow in dark color mode only (never in Light or High Contrast Mono)
        if (p.Dark && !p.Mono && !p.Glow.IsEmpty)
        {
            foreach ((float pad, int alpha) in new[] { (3.0f, 16), (2.0f, 26), (1.0f, 40) })
            {
                using var halo = Shape.Rect(15.5f - pad, 15.5f - pad, 9f + pad * 2, 10f + pad * 2, 1.8f + pad * 0.6f);
                ArtworkInk.Fill(g, halo, Color.FromArgb(alpha, p.Glow));
            }
        }

        // Center chip
        using (var chip = Shape.Rect(15.5f, 15.5f, 9f, 10f, 1.8f))
        {
            ArtworkInk.Key(g, chip, p);
            ArtworkInk.Stroke(g, chip, p.Line, line);
        }

        if (!small)
        {
            // Chip top & bottom pins
            ArtworkInk.Line(g, p.Line, detail, new(18f, 14f), new(18f, 15.5f));
            ArtworkInk.Line(g, p.Line, detail, new(22f, 14f), new(22f, 15.5f));
            ArtworkInk.Line(g, p.Line, detail, new(18f, 25.5f), new(18f, 27f));
            ArtworkInk.Line(g, p.Line, detail, new(22f, 25.5f), new(22f, 27f));

            // Inner chip rectangle
            using var core = Shape.Rect(17.8f, 18f, 4.4f, 5f, 0.8f);
            ArtworkInk.Stroke(g, core, p.OnKey, detail);
        }
    }

    private static void PaintHeroRear(Graphics g, ArtworkPalette p)
    {
        ArtworkInk.Line(g, p.BackLine, 0.8f, new(8.3f, 11.2f), new(3.5f, 11.2f), new(0.5f, 8.2f), new(0.5f, 5.5f));
        ArtworkInk.Line(g, p.BackLine, 0.8f, new(6.5f, 26.3f), new(2.5f, 26.3f), new(-0.5f, 29.3f), new(-0.5f, 32f));
        ArtworkInk.Line(g, p.BackLine, 0.8f, new(31.7f, 11.2f), new(36.5f, 11.2f), new(39.5f, 8.2f), new(39.5f, 5.5f));
        ArtworkInk.Line(g, p.BackLine, 0.8f, new(33.5f, 26.3f), new(37.5f, 26.3f), new(40.5f, 29.3f), new(40.5f, 32f));
        ArtworkInk.Line(g, p.BackLine, 0.8f, new(21.7f, 8.2f), new(25.5f, 8.2f), new(28f, 5.7f), new(28f, 3.5f));
        ArtworkInk.Line(g, p.BackLine, 0.8f, new(18.3f, 8.2f), new(14.5f, 8.2f), new(12f, 5.7f), new(12f, 3.5f));

        foreach ((float cx, float cy, float r) in new[]
        {
            (0.5f, 4.2f, 1.4f), (39.5f, 4.2f, 1.4f),
            (-0.5f, 33.3f, 1.4f), (40.5f, 33.3f, 1.4f),
            (28f, 2.3f, 1.2f), (12f, 2.3f, 1.2f)
        })
        {
            using var via = Shape.Circle(cx, cy, r);
            ArtworkInk.Fill(g, via, p.Back);
            ArtworkInk.Stroke(g, via, p.BackLine, 0.8f);
        }
    }

    private static Shape Hemisphere(bool mirror)
    {
        float X(float x) => mirror ? 40f - x : x;
        return new Shape()
            .M(X(18.8f), 5.5f)
            .C(X(14f), 3.6f, X(8.6f), 5.6f, X(7.6f), 10.6f)
            .C(X(3.4f), 11.6f, X(2.2f), 17.8f, X(5f), 20.8f)
            .C(X(2.8f), 25.2f, X(5.8f), 31f, X(10.8f), 31.2f)
            .C(X(12.6f), 35.4f, X(17.6f), 35.8f, X(18.8f), 32.4f)
            .Z();
    }
}
