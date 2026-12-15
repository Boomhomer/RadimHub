namespace RadimHub.VisualIdentity;

/// <summary>
/// Settings (SET-R17): a gear with eight teeth, a recessed ring and a hub. Hero adds a smaller rear gear and a
/// connector; Compact centres the same gear in its square; the small variant has a slimmer gear and a plain hub.
/// </summary>
internal static class GearArtwork
{
    private const float Root = 12.2f, Tip = 16.4f;

    public static void Paint(Graphics g, ArtworkVariant variant, ArtworkPalette p)
    {
        if (variant == ArtworkVariant.Small)
        {
            using (var gear = Shape.Gear(20, 20, 11.6f, 16)) { ArtworkInk.Body(g, gear, p); ArtworkInk.Stroke(g, gear, p.Line, 2.7f); }
            using (var hub = Shape.Circle(20, 20, 5)) { ArtworkInk.Key(g, hub, p); ArtworkInk.Stroke(g, hub, p.Line, 2.7f); }
            using var core = Shape.Circle(20, 20, 2);
            ArtworkInk.Fill(g, core, p.Recess);
            return;
        }
        bool hero = variant == ArtworkVariant.Hero;
        if (hero)
        {
            // The rear gear at half size, drawn in its own scaled space as in the drawing.
            var state = g.Save();
            try
            {
                g.TranslateTransform(36, 9.2f); g.ScaleTransform(.5f, .5f);
                using (var rear = Shape.Gear(0, 0, 11.4f, 16)) { ArtworkInk.Fill(g, rear, p.Back); ArtworkInk.Stroke(g, rear, p.BackLine, 1.3f); }
                using var hole = Shape.Circle(0, 0, 5);
                ArtworkInk.Fill(g, hole, p.Hole); ArtworkInk.Stroke(g, hole, p.BackLine, 1.3f);
            }
            finally { g.Restore(state); }
            ArtworkInk.Connector(g, p, new(-1.5f, 35.2f), new(4, 29), new(-1.5f, 29), new(-1.5f, 34));
        }
        float cx = hero ? 18 : 20, cy = hero ? 22 : 20, line = hero ? 1.25f : 1.9f, detail = hero ? .95f : 1.5f;
        using (var gear = Shape.Gear(cx, cy, Root, Tip)) { ArtworkInk.Body(g, gear, p); ArtworkInk.Stroke(g, gear, p.Line, line); }
        using (var ring = Shape.Circle(cx, cy, 8.6f)) ArtworkInk.Fill(g, ring, p.Recess);
        using (var hub = Shape.Circle(cx, cy, 6)) { ArtworkInk.Key(g, hub, p); ArtworkInk.Stroke(g, hub, p.Line, line); }
        using var center = Shape.Circle(cx, cy, 2.4f);
        ArtworkInk.Fill(g, center, p.Recess); ArtworkInk.Stroke(g, center, p.Line, detail);
    }
}
