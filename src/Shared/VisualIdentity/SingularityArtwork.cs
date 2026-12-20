using System.Drawing.Drawing2D;

namespace RadimHub.VisualIdentity;

/// <summary>
/// Original procedural vector artwork for Singularity (ArchiveTool, RH-048 AT-C-01).
/// Concentric compression rings converging onto a central archive core; supports Hero (52x40),
/// Compact (40x40), Small (&lt;24 px) and high-contrast Monochrome variants.
/// </summary>
internal static class SingularityArtwork
{
    public static void Paint(Graphics g, ArtworkVariant variant, ArtworkPalette p)
    {
        if (variant == ArtworkVariant.Hero)
        {
            // Rear orbital arcs and connectors in the extended Hero frame (-6..46, 0..40)
            ArtworkInk.Connector(g, p, new PointF(-2.5f, 11.5f), new PointF(-2.5f, 11.5f), new PointF(4.5f, 11.5f), new PointF(7.5f, 14.5f));
            ArtworkInk.Connector(g, p, new PointF(42.5f, 28.5f), new PointF(42.5f, 28.5f), new PointF(35.5f, 28.5f), new PointF(32.5f, 25.5f));

            using (var backDisc = Shape.Circle(20, 20, 17.5f))
            {
                ArtworkInk.Fill(g, backDisc, p.Back);
                ArtworkInk.Stroke(g, backDisc, p.BackLine, 1.0f);
            }
        }

        float stroke = variant == ArtworkVariant.Small ? 2.4f : 1.7f;

        // Outer compression ring
        using (var outer = Shape.Circle(20, 20, variant == ArtworkVariant.Small ? 15.5f : 14.2f))
        {
            ArtworkInk.Body(g, outer, p);
            ArtworkInk.Stroke(g, outer, p.Line, stroke);
        }

        // Inner gravitational recess ring
        using (var mid = Shape.Circle(20, 20, variant == ArtworkVariant.Small ? 10.2f : 9.4f))
        {
            ArtworkInk.Fill(g, mid, p.Recess);
            ArtworkInk.Stroke(g, mid, p.Soft, variant == ArtworkVariant.Small ? 1.8f : 1.2f);
        }

        // Four radial compression notches (cardinal inward ticks)
        float tickOuter = variant == ArtworkVariant.Small ? 15.0f : 13.8f;
        float tickInner = variant == ArtworkVariant.Small ? 10.6f : 9.8f;
        float tickWidth = variant == ArtworkVariant.Small ? 2.0f : 1.4f;
        ArtworkInk.Line(g, p.Line, tickWidth, new PointF(20, 20 - tickOuter), new PointF(20, 20 - tickInner));
        ArtworkInk.Line(g, p.Line, tickWidth, new PointF(20, 20 + tickInner), new PointF(20, 20 + tickOuter));
        ArtworkInk.Line(g, p.Line, tickWidth, new PointF(20 - tickOuter, 20), new PointF(20 - tickInner, 20));
        ArtworkInk.Line(g, p.Line, tickWidth, new PointF(20 + tickInner, 20), new PointF(20 + tickOuter, 20));

        // Central bright singularity archive core
        using (var core = Shape.Circle(20, 20, variant == ArtworkVariant.Small ? 5.6f : 5.0f))
        {
            ArtworkInk.Key(g, core, p);
            ArtworkInk.Stroke(g, core, p.Line, variant == ArtworkVariant.Small ? 1.8f : 1.4f);
        }

        if (variant != ArtworkVariant.Small)
        {
            // Subtle inner archive highlight dot
            using var glint = Shape.Circle(18.5f, 18.5f, 1.4f);
            ArtworkInk.Fill(g, glint, p.OnKey);
        }
    }
}
