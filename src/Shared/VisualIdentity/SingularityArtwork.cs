namespace RadimHub.VisualIdentity;

/// <summary>
/// Singularity (RH-048 / SG-ART): "Event Horizon" accretion disk with dark recess, glowing center chip,
/// and four 0/45/90° swirling PCB traces with 90° rotational symmetry into four vias.
/// Hero adds a rear halo and two outer traces/vias; Small keeps only the disk, horizon and chip.
/// Geometry transcribed verbatim from docs/SINGULARITY_ARTWORK.md and docs/evidence/singularity-artwork/*.svg.
/// </summary>
internal static class SingularityArtwork
{
    public static void Paint(Graphics g, ArtworkVariant variant, ArtworkPalette p)
    {
        bool hero = variant == ArtworkVariant.Hero, small = variant == ArtworkVariant.Small;
        float line = hero ? 1.25f : small ? 2.4f : 1.7f;
        float detail = hero ? 0.95f : small ? 2.0f : 1.35f;

        if (hero) PaintHeroRear(g, p);

        // Accretion disk
        using (var disk = Shape.Circle(20f, 20f, small ? 15.2f : 13.2f))
        {
            ArtworkInk.Body(g, disk, p);
            ArtworkInk.Stroke(g, disk, p.Line, line);
        }

        // Event horizon recess
        using (var horizon = Shape.Circle(20f, 20f, small ? 9.6f : 8.4f))
        {
            ArtworkInk.Fill(g, horizon, p.Recess);
            ArtworkInk.Stroke(g, horizon, p.Soft, detail);
        }

        if (!small)
        {
            // Four 90°-rotationally symmetric PCB traces (drawn over disk & horizon, under chip)
            ArtworkInk.Line(g, p.Line, detail, new(6.6f, 4.4f), new(10.6f, 4.4f), new(17.4f, 11.2f), new(17.4f, 16f));
            ArtworkInk.Line(g, p.Line, detail, new(35.6f, 6.6f), new(35.6f, 10.6f), new(28.8f, 17.4f), new(24f, 17.4f));
            ArtworkInk.Line(g, p.Line, detail, new(33.4f, 35.6f), new(29.4f, 35.6f), new(22.6f, 28.8f), new(22.6f, 24f));
            ArtworkInk.Line(g, p.Line, detail, new(4.4f, 33.4f), new(4.4f, 29.4f), new(11.2f, 22.6f), new(16f, 22.6f));

            // Four outer vias (body fill + line stroke + recess hole)
            foreach (PointF c in new PointF[] { new(4.9f, 4.4f), new(35.6f, 4.9f), new(35.1f, 35.6f), new(4.4f, 35.1f) })
            {
                using (var via = Shape.Circle(c.X, c.Y, 1.7f))
                {
                    ArtworkInk.Body(g, via, p);
                    ArtworkInk.Stroke(g, via, p.Line, line);
                }
                using var hole = Shape.Circle(c.X, c.Y, 0.61f);
                ArtworkInk.Fill(g, hole, p.Recess);
            }
        }

        float chipSize = small ? 9.6f : 8f;
        float chipPos = 20f - chipSize / 2f;

        // Soft glow behind center chip in dark color mode only (never in Light or High Contrast Mono)
        if (p.Dark && !p.Mono && !p.Glow.IsEmpty)
        {
            foreach ((float pad, int alpha) in new[] { (2.8f, 16), (1.8f, 26), (0.9f, 40) })
            {
                using var halo = Shape.Rect(chipPos - pad, chipPos - pad, chipSize + pad * 2, chipSize + pad * 2, 1.6f + pad * 0.6f);
                ArtworkInk.Fill(g, halo, Color.FromArgb(alpha, p.Glow));
            }
        }

        // Center chip
        using (var chip = Shape.Rect(chipPos, chipPos, chipSize, chipSize, 1.6f))
        {
            ArtworkInk.Key(g, chip, p);
            ArtworkInk.Stroke(g, chip, p.Line, line);
        }

        if (!small)
        {
            using var core = Shape.Rect(18.08f, 18f, 3.84f, 4f, 0.8f);
            ArtworkInk.Stroke(g, core, p.OnKey, detail);
        }
    }

    private static void PaintHeroRear(Graphics g, ArtworkPalette p)
    {
        ArtworkInk.Line(g, p.BackLine, 0.8f, new(3.2f, 4.4f), new(0.5f, 4.4f), new(-2.5f, 7.4f), new(-2.5f, 12f));
        ArtworkInk.Line(g, p.BackLine, 0.8f, new(36.8f, 35.6f), new(39.5f, 35.6f), new(42.5f, 32.6f), new(42.5f, 28f));

        foreach (PointF c in new PointF[] { new(-2.5f, 13.3f), new(42.5f, 26.7f) })
        {
            using var via = Shape.Circle(c.X, c.Y, 1.3f);
            ArtworkInk.Fill(g, via, p.Back);
            ArtworkInk.Stroke(g, via, p.BackLine, 0.8f);
        }

        using var halo = Shape.Circle(20f, 20f, 17.2f);
        ArtworkInk.Fill(g, halo, p.Back);
        ArtworkInk.Stroke(g, halo, p.BackLine, 0.8f);
    }
}
