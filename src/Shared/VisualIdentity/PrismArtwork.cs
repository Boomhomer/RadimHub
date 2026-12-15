namespace RadimHub.VisualIdentity;

/// <summary>
/// Prism (SET-R17): stacked photographs with mountains and a sun. Hero adds two rear frames and connectors around the
/// front photograph; Compact keeps one rear frame, the small variant only its corner.
/// </summary>
internal static class PrismArtwork
{
    public static void Paint(Graphics g, ArtworkVariant variant, ArtworkPalette p)
    {
        switch (variant)
        {
            case ArtworkVariant.Hero: Hero(g, p); break;
            case ArtworkVariant.Compact: Compact(g, p); break;
            default: Small(g, p); break;
        }
    }

    private static void Hero(Graphics g, ArtworkPalette p)
    {
        ArtworkInk.Rotated(g, -13, 17, 20, () =>
        {
            using var back = Shape.Rect(0, 7, 31, 23, 3);
            ArtworkInk.Fill(g, back, p.Back); ArtworkInk.Stroke(g, back, p.BackLine, .8f);
        });
        ArtworkInk.Rotated(g, -4, 20, 20, () =>
        {
            using var middle = Shape.Rect(5, 6.5f, 31, 23.5f, 3);
            ArtworkInk.Fill(g, middle, p.Mid); ArtworkInk.Stroke(g, middle, p.Soft, 1);
        });
        ArtworkInk.Rotated(g, 6, 25, 22.5f, () => Photo(g, p, Shape.Rect(9.5f, 10.5f, 32, 24.5f, 3.2f), 1.25f, .95f,
            [new(22.3f, 34.38f), new(31.9f, 22.26f), new(39.9f, 31.08f), new(39.9f, 34.38f)],
            [new(11.1f, 34.38f), new(11.1f, 31.57f), new(20.38f, 19.32f), new(31.26f, 34.38f)], new(33.82f, 16.87f), 2.5f));
        ArtworkInk.Connector(g, p, new(41, 2.8f), new(37.5f, 7), new(41, 7), new(41, 4));
        ArtworkInk.Connector(g, p, new(6.2f, 36), new(-1, 33), new(-1, 36), new(5, 36));
    }

    private static void Compact(Graphics g, ArtworkPalette p)
    {
        using (var back = Shape.Rect(3.5f, 5, 26, 22, 3.5f)) { ArtworkInk.Fill(g, back, p.Back); ArtworkInk.Stroke(g, back, p.Line, 1.9f); }
        Photo(g, p, Shape.Rect(9.5f, 11, 27.5f, 24, 3.2f), 1.9f, 1.5f,
            [new(20.5f, 34.05f), new(28.75f, 22.52f), new(35.62f, 31.16f), new(35.62f, 34.05f)],
            [new(10.88f, 34.05f), new(10.88f, 31.64f), new(18.85f, 19.64f), new(28.2f, 34.05f)], new(30.4f, 17.24f), 2.6f);
    }

    private static void Small(Graphics g, ArtworkPalette p)
    {
        using (var corner = new Shape().M(7, 25).V(9.5f).A(3.5f, true, 10.5f, 6).H(28)) ArtworkInk.Stroke(g, corner, p.Line, 2.7f);
        using (var photo = Shape.Rect(10.5f, 11.5f, 26, 22.5f, 3.2f)) { ArtworkInk.Body(g, photo, p); ArtworkInk.Stroke(g, photo, p.Line, 2.7f); }
        using (var ridge = Shape.Polygon(new(13.1f, 32.65f), new(21.42f, 20.95f), new(26.1f, 26.35f), new(29.22f, 23.65f), new(34.42f, 32.65f)))
            ArtworkInk.Key(g, ridge, p);
        using var sun = Shape.Circle(30.26f, 17.35f, 2.5f);
        ArtworkInk.Fill(g, sun, p.Line);
    }

    // The front photograph: body, rear mountain, front mountain and the sun.
    private static void Photo(Graphics g, ArtworkPalette p, Shape frame, float line, float detail,
        PointF[] rear, PointF[] front, PointF sun, float sunRadius)
    {
        using (frame) { ArtworkInk.Body(g, frame, p); ArtworkInk.Stroke(g, frame, p.Line, line); }
        using (var ridge = Shape.Polygon(rear)) { ArtworkInk.Fill(g, ridge, p.Ridge); ArtworkInk.Stroke(g, ridge, p.Line, detail); }
        using (var peak = Shape.Polygon(front)) { ArtworkInk.Key(g, peak, p); ArtworkInk.Stroke(g, peak, p.Line, detail); }
        using var disc = Shape.Circle(sun.X, sun.Y, sunRadius);
        ArtworkInk.Fill(g, disc, p.Line);
    }
}
