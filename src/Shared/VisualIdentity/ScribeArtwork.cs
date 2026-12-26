namespace RadimHub.VisualIdentity;

/// <summary>
/// Scribe (ID PdfConverter): a page signed by a pen, with the finished picture behind it. Geometry transcribed from
/// docs/evidence/scribe-pdf-a/scribe-hero-c-*.svg and scribe-compact-c-*.svg. Hero adds the picture and the text lines;
/// Small keeps the page and a heavier pen without the fold and the signature.
/// </summary>
internal static class ScribeArtwork
{
    public static void Paint(Graphics g, ArtworkVariant variant, ArtworkPalette p)
    {
        if (variant != ArtworkVariant.Hero) { Front(g, p, variant == ArtworkVariant.Small ? 2.6f : 1.9f, variant); return; }
        // The SVG frame starts at x 0, the shared Hero frame at -6.
        var state = g.Save();
        try
        {
            g.TranslateTransform(-6, 0);
            Picture(g, p);
            Front(g, p, 1.25f, variant);
        }
        finally { g.Restore(state); }
    }

    private static void Picture(Graphics g, ArtworkPalette p)
    {
        using (var frame = Shape.Rect(24, 8.5f, 21, 16.5f, 2))
        {
            ArtworkInk.Fill(g, frame, p.Back);
            ArtworkInk.Stroke(g, frame, p.BackLine, .9f);
        }
        using (var hill = Shape.Polygon(new(26, 22.5f), new(31.5f, 16.5f), new(35.5f, 20.5f), new(38, 18), new(43, 22.5f)))
            ArtworkInk.Fill(g, hill, p.BackLine);
        using (var sun = Shape.Circle(39.6f, 13, 1.7f)) ArtworkInk.Fill(g, sun, p.BackLine);
        ArtworkInk.Line(g, p.BackLine, .8f, new(37, 25), new(37, 28.5f), new(39, 30.5f), new(44, 30.5f));
        using var dot = Shape.Circle(45.2f, 30.5f, 1.2f);
        ArtworkInk.Fill(g, dot, p.Back);
        ArtworkInk.Stroke(g, dot, p.BackLine, .8f);
    }

    private static void Front(Graphics g, ArtworkPalette p, float line, ArtworkVariant variant)
    {
        using (var page = new Shape().M(8, 4).H(21).L(28, 11).V(34).A(2, true, 26, 36).H(8).A(2, true, 6, 34).V(6).A(2, true, 8, 4).Z())
        {
            ArtworkInk.Body(g, page, p);
            ArtworkInk.Stroke(g, page, p.Line, line);
        }
        if (variant != ArtworkVariant.Small)
        {
            using var fold = new Shape().M(21, 4).V(9).A(2, false, 23, 11).H(28).Z();
            ArtworkInk.Fill(g, fold, p.Recess);
            ArtworkInk.Stroke(g, fold, p.Line, line);
            using var signature = new Shape().M(10.5f, 31.5f).C(13, 28.5f, 14.5f, 33, 17, 30.7f);
            ArtworkInk.Stroke(g, signature, p.Line, line);
        }
        if (variant == ArtworkVariant.Hero)
        {
            ArtworkInk.Line(g, p.Line, 1.1f, new(10.5f, 15), new(17.5f, 15));
            ArtworkInk.Line(g, p.Line, 1.1f, new(10.5f, 19), new(22.5f, 19));
            ArtworkInk.Line(g, p.Line, 1.1f, new(10.5f, 23), new(19.5f, 23));
        }
        using (var pen = new Shape().M(17, 30.7f).L(19.2f, 24.1f).L(31.6f, 14.4f).A(2, true, 34.4f, 14.7f).L(36, 16.7f)
            .A(2, true, 35.7f, 19.5f).L(23.4f, 29.3f).Z())
        {
            ArtworkInk.Key(g, pen, p);
            ArtworkInk.Stroke(g, pen, p.Line, line);
        }
        if (variant != ArtworkVariant.Small)
            ArtworkInk.Line(g, p.Dark ? p.Recess : p.Line, .8f * line, new(17, 30.7f), new(21.3f, 26.8f));
    }
}
