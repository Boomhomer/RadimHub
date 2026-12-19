namespace RadimHub.VisualIdentity;

/// <summary>
/// Archivist (AR-04): the address side of a postcard with its stamp. Hero adds a second card behind, connectors, the
/// message lines and a postmark; Compact keeps the stamp, the divider and the address; the small variant the card, the
/// stamp and one address line.
/// </summary>
internal static class PostcardArtwork
{
    public static void Paint(Graphics g, ArtworkVariant variant, ArtworkPalette p)
    {
        bool hero = variant == ArtworkVariant.Hero, small = variant == ArtworkVariant.Small;
        float line = hero ? 1.25f : small ? 2.7f : 1.9f, detail = hero ? .95f : 1.5f;
        if (hero)
        {
            ArtworkInk.Rotated(g, -10, 20, 20, () =>
            {
                using var rear = Shape.Rect(-1, 4, 36, 25, 2.5f);
                ArtworkInk.Fill(g, rear, p.Back); ArtworkInk.Stroke(g, rear, p.BackLine, .8f);
            });
            ArtworkInk.Connector(g, p, new(42.5f, 4), new(35, 9.5f), new(42.5f, 9.5f), new(42.5f, 5.2f));
            ArtworkInk.Connector(g, p, new(-3, 36.5f), new(6, 33), new(-3, 33), new(-3, 35.3f));
        }
        using (var card = hero ? Shape.Rect(1, 10, 38, 25, 2.8f) : Shape.Rect(3, 7.5f, 34, 25, 3.2f))
        { ArtworkInk.Body(g, card, p); ArtworkInk.Stroke(g, card, p.Line, line); }
        if (small)
        {
            using (var stamp = Shape.Rect(22, 11.5f, 10, 9, 1)) ArtworkInk.Key(g, stamp, p);
            ArtworkInk.Line(g, p.Line, 2.6f, new(9, 26), new(30, 26));
            return;
        }
        if (hero)
        {
            ArtworkInk.Line(g, p.Line, detail, new(20, 13.5f), new(20, 31.5f));
            ArtworkInk.Line(g, p.Line, 1.3f, new(5, 16), new(16, 16));
            ArtworkInk.Line(g, p.Line, 1.3f, new(5, 20.2f), new(14.5f, 20.2f));
            ArtworkInk.Line(g, p.Line, 1.3f, new(5, 24.4f), new(16, 24.4f));
            ArtworkInk.Line(g, p.Line, 1.3f, new(5, 28.6f), new(11.5f, 28.6f));
            using (var stamp = Shape.Rect(28.5f, 12.8f, 7.5f, 9, .8f)) { ArtworkInk.Key(g, stamp, p); ArtworkInk.Stroke(g, stamp, p.Line, detail); }
            using (var postmark = Shape.Circle(27, 18.5f, 3.6f)) ArtworkInk.Stroke(g, postmark, p.Line, .8f);
            ArtworkInk.Line(g, p.Line, 1.3f, new(23, 26.4f), new(35.5f, 26.4f));
            ArtworkInk.Line(g, p.Line, 1.3f, new(23, 30.4f), new(32, 30.4f));
            return;
        }
        ArtworkInk.Line(g, p.Line, detail, new(19, 12), new(19, 28));
        ArtworkInk.Line(g, p.Line, 1.8f, new(7.5f, 14.5f), new(14.5f, 14.5f));
        ArtworkInk.Line(g, p.Line, 1.8f, new(7.5f, 20), new(14.5f, 20));
        using (var stamp = Shape.Rect(25, 11, 8, 9, 1)) { ArtworkInk.Key(g, stamp, p); ArtworkInk.Stroke(g, stamp, p.Line, detail); }
        ArtworkInk.Line(g, p.Line, 1.8f, new(23.5f, 25.5f), new(32.5f, 25.5f));
    }
}
