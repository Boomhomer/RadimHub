namespace RadimHub.VisualIdentity;

/// <summary>
/// Memoir (RH-079, SET-R17): a notebook with a binding and a tilted sticky note. Hero adds a page and a small note
/// behind, connectors and two text lines; Compact keeps one text line; the small variant the notebook, three rings and
/// the note only.
/// </summary>
internal static class MemoirArtwork
{
    public static void Paint(Graphics g, ArtworkVariant variant, ArtworkPalette p)
    {
        bool hero = variant == ArtworkVariant.Hero, small = variant == ArtworkVariant.Small;
        float line = hero ? 1.25f : small ? 2.7f : 1.9f, detail = hero ? .95f : 1.5f;
        if (hero)
        {
            using (var page = Shape.Rect(13, 2, 24, 31, 3)) { ArtworkInk.Fill(g, page, p.Back); ArtworkInk.Stroke(g, page, p.BackLine, .8f); }
            ArtworkInk.Rotated(g, -9, 1, 29, () =>
            {
                using var note = Shape.Rect(-4, 24, 11, 11, 1.5f);
                ArtworkInk.Fill(g, note, p.Back); ArtworkInk.Stroke(g, note, p.BackLine, .8f);
            });
            ArtworkInk.Connector(g, p, new(41, 2.8f), new(37, 8), new(41, 8), new(41, 4));
            ArtworkInk.Connector(g, p, new(41, 32.2f), new(37, 27), new(41, 27), new(41, 31));
        }
        using (var notebook = Shape.Rect(7, 4, 23, 31, 3.2f)) { ArtworkInk.Body(g, notebook, p); ArtworkInk.Stroke(g, notebook, p.Line, line); }
        if (small)
            foreach (float y in new[] { 11f, 19.5f, 28f }) ArtworkInk.Line(g, p.Line, 3, new(4, y), new(9.6f, y));
        else
        {
            ArtworkInk.Line(g, p.Line, detail, new(12.5f, 4.6f), new(12.5f, 34.4f));
            foreach (float y in new[] { 9.5f, 16.2f, 22.9f, 29.6f }) ArtworkInk.Line(g, p.Line, hero ? 2.1f : 2.5f, new(4, y), new(9.6f, y));
            if (hero)
            {
                ArtworkInk.Line(g, p.Line, 1.3f, new(16, 10.5f), new(26, 10.5f));
                ArtworkInk.Line(g, p.Line, 1.3f, new(16, 14.5f), new(23.5f, 14.5f));
            }
            else ArtworkInk.Line(g, p.Line, 1.8f, new(17, 11.5f), new(25, 11.5f));
        }
        ArtworkInk.Rotated(g, 8, 27.5f, 26, () =>
        {
            using (var note = new Shape().M(21, 18).H(34).A(1.5f, true, 35.5f, 19.5f).V(28).L(30, 34).H(21)
                .A(1.5f, true, 19.5f, 32.5f).V(19.5f).A(1.5f, true, 21, 18).Z())
            {
                ArtworkInk.Key(g, note, p); ArtworkInk.Stroke(g, note, p.Line, line);
            }
            if (small) return;
            using (var fold = new Shape().M(35.5f, 28).H(31.5f).A(1.5f, false, 30, 29.5f).V(34).Z())
            {
                ArtworkInk.Fill(g, fold, p.Body2); ArtworkInk.Stroke(g, fold, p.Line, detail);
            }
            float text = hero ? 1.3f : 1.7f;
            ArtworkInk.Line(g, p.OnKey, text, new(23, 22.5f), new(32, 22.5f));
            ArtworkInk.Line(g, p.OnKey, text, new(23, 26.3f), new(28.5f, 26.3f));
        });
    }
}
