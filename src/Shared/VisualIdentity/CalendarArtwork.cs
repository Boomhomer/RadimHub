namespace RadimHub.VisualIdentity;

/// <summary>
/// Calendar (SET-R17): a desk calendar with a coloured band, rings and a grid with one highlighted day. Hero adds the
/// previous page, the desk line and connectors and shows a 4 × 3 grid; Compact a 3 × 2 grid; the small variant only the
/// highlighted day and two rings.
/// </summary>
internal static class CalendarArtwork
{
    public static void Paint(Graphics g, ArtworkVariant variant, ArtworkPalette p)
    {
        bool hero = variant == ArtworkVariant.Hero, small = variant == ArtworkVariant.Small;
        float line = hero ? 1.25f : small ? 2.7f : 1.9f;
        if (hero)
        {
            using (var previous = Shape.Rect(10, 5, 31, 26, 3.5f)) { ArtworkInk.Fill(g, previous, p.Back); ArtworkInk.Stroke(g, previous, p.BackLine, .8f); }
            ArtworkInk.Line(g, p.BackLine, .8f, new(1, 36.6f), new(41, 36.6f));
            ArtworkInk.Connector(g, p, new(-2, 22.2f), new(1, 15), new(-2, 15), new(-2, 21));
            ArtworkInk.Connector(g, p, new(44, 6.8f), new(41, 12), new(44, 12), new(44, 8));
        }
        using (var sheet = Shape.Rect(4, 7.5f, 32, 27, 4)) { ArtworkInk.Body(g, sheet, p); ArtworkInk.Stroke(g, sheet, p.Line, line); }
        float bandBottom = small ? 16 : 15.5f;
        using (var band = new Shape().M(4, bandBottom).V(11.5f).A(4, true, 8, 7.5f).H(32).A(4, true, 36, 11.5f).V(bandBottom).Z())
        {
            ArtworkInk.Key(g, band, p); ArtworkInk.Stroke(g, band, p.Line, line);
        }
        if (small)
        {
            using (var today = Shape.Rect(20, 21, 9.5f, 8, 1.6f)) ArtworkInk.Fill(g, today, p.Line);
            foreach (float x in new[] { 12.5f, 27.5f }) ArtworkInk.Line(g, p.Line, 3.6f, new(x, 4), new(x, 10.5f));
            return;
        }
        // Hero: 4 × 3 cells, the seventh highlighted; Compact: 3 × 2 cells, the fifth highlighted.
        float[] xs = hero ? [8.3f, 14.55f, 20.8f, 27.05f] : [8.7f, 17.03f, 25.37f];
        float[] ys = hero ? [18.9f, 23.5f, 28.1f] : [19.3f, 26.2f];
        float w = hero ? 4.65f : 5.93f, h = hero ? 3 : 4.5f;
        int highlight = hero ? 6 : 4;
        for (int i = 0; i < xs.Length * ys.Length; i++)
        {
            float x = xs[i % xs.Length], y = ys[i / xs.Length];
            if (i == highlight)
            {
                using var day = Shape.Rect(x - .5f, y - .5f, w + 1, h + 1, 1.1f);
                // The highlighted day: the contour colour on dark surfaces, the brightest gradient on light ones.
                if (p.Dark || p.Mono) ArtworkInk.Fill(g, day, p.Line); else ArtworkInk.Key(g, day, p);
                ArtworkInk.Stroke(g, day, p.Line, .9f);
            }
            else
            {
                using var cell = Shape.Rect(x, y, w, h, .9f);
                ArtworkInk.Fill(g, cell, p.Cell);
            }
        }
        foreach (float x in new[] { 11.5f, 20f, 28.5f }) ArtworkInk.Line(g, p.Line, hero ? 2.5f : 3, new(x, 4), new(x, 10.5f));
    }
}
