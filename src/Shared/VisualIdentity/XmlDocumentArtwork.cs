namespace RadimHub.VisualIdentity;

/// <summary>
/// Synapse (SET-R17): a document with a folded corner, the <c>&lt;/&gt;</c> mark and a magnifying glass. Hero adds two
/// rear documents, connectors and text lines; the small variant keeps the document, a simplified mark and the lens.
/// </summary>
internal static class XmlDocumentArtwork
{
    public static void Paint(Graphics g, ArtworkVariant variant, ArtworkPalette p)
    {
        bool hero = variant == ArtworkVariant.Hero, small = variant == ArtworkVariant.Small;
        float line = hero ? 1.25f : small ? 2.7f : 1.9f, detail = hero ? .95f : 1.5f;
        if (hero)
        {
            foreach ((float dx, float dy) in new[] { (-6f, 3f), (7f, -1f) })
            {
                using var rear = Page(dx, dy);
                ArtworkInk.Fill(g, rear, p.Back); ArtworkInk.Stroke(g, rear, p.BackLine, .8f);
            }
            ArtworkInk.Connector(g, p, new(41, 14.2f), new(37, 8), new(41, 8), new(41, 13));
            ArtworkInk.Connector(g, p, new(-4, 19.2f), new(-1, 12), new(-4, 12), new(-4, 18));
        }
        using (var page = new Shape().M(7.5f, 3).H(20.5f).L(29, 11.5f).V(31.5f).A(2.5f, true, 26.5f, 34).H(7.5f)
            .A(2.5f, true, 5, 31.5f).V(5.5f).A(2.5f, true, 7.5f, 3).Z())
        {
            ArtworkInk.Body(g, page, p); ArtworkInk.Stroke(g, page, p.Line, line);
        }
        if (small)
        {
            ArtworkInk.Line(g, p.Line, 2.6f, new(14, 11.5f), new(9.8f, 16), new(14, 20.5f));
            using (var dot = Shape.Circle(19.5f, 11.5f, 1.3f)) ArtworkInk.Fill(g, dot, p.Line);
            ArtworkInk.Line(g, p.Line, 4.4f, new(31.04f, 29.04f), new(37, 35.5f));
            using (var lens = Shape.Circle(26, 24, 7)) { ArtworkInk.Key(g, lens, p); ArtworkInk.Stroke(g, lens, p.Line, 2.7f); }
            using var glass = Shape.Circle(26, 24, 3);
            ArtworkInk.Fill(g, glass, p.Recess);
            return;
        }
        using (var fold = new Shape().M(20.5f, 3).V(9.5f).A(2, false, 22.5f, 11.5f).H(29).Z())
        {
            ArtworkInk.Fill(g, fold, p.Recess); ArtworkInk.Stroke(g, fold, p.Line, detail);
        }
        float mark = hero ? 1.7f : 2;
        ArtworkInk.Line(g, p.Line, mark, new(12, 15), new(8.8f, 18.5f), new(12, 22));
        ArtworkInk.Line(g, p.Line, mark, new(16.8f, 14.2f), new(14, 22.8f));
        ArtworkInk.Line(g, p.Line, mark, new(18.8f, 15), new(21.4f, 18));
        if (hero)
        {
            ArtworkInk.Line(g, p.Line, detail, new(9, 27), new(15, 27));
            ArtworkInk.Line(g, p.Line, detail, new(9, 30), new(14, 30));
        }
        ArtworkInk.Line(g, p.Line, hero ? 3.4f : 4, new(31.752f, 29.752f), new(37, 36));
        using (var lens = Shape.Circle(27, 25, 6.6f)) { ArtworkInk.Key(g, lens, p); ArtworkInk.Stroke(g, lens, p.Line, line); }
        using (var glass = Shape.Circle(27, 25, 4.5f)) ArtworkInk.Fill(g, glass, p.Recess);
        using var glint = new Shape().M(24.5f, 25.2f).A(3.4f, true, 26.8f, 22.5f);
        ArtworkInk.Stroke(g, glint, p.Line, detail);
    }

    // A rear document of the hero, shifted from its drawing position.
    private static Shape Page(float dx, float dy) =>
        new Shape().M(7 + dx, 3 + dy).H(21 + dx).L(29 + dx, 11 + dy).V(32 + dy).A(2, true, 27 + dx, 34 + dy).H(7 + dx)
            .A(2, true, 5 + dx, 32 + dy).V(5 + dy).A(2, true, 7 + dx, 3 + dy).Z();
}
