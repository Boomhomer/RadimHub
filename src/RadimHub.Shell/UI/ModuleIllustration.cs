using RadimHub.VisualIdentity;

namespace RadimHub.Shell.UI;

internal static class ModuleIllustration
{
    public static void Draw(Graphics graphics, RectangleF bounds, ModuleVisualProfile profile, ShellPalette palette, bool emphasized) =>
        ModuleArtworkDrawing.Draw(graphics, bounds, Motif(profile.Artwork), profile.Ink(palette),
            palette.IsDark ? profile.Accent : profile.LightAccent, ArtworkMode.Hero, emphasized);

    /// <summary>
    /// Hero artwork that keeps its aspect ratio in any box (RN-03 compact cards). The vector motifs with their own
    /// canvas already fit uniformly; the generic large drawings stretch to their box, so they get a 224 × 144 box.
    /// </summary>
    public static void DrawFitted(Graphics graphics, RectangleF bounds, ModuleVisualProfile profile, ShellPalette palette, bool emphasized)
    {
        if (profile.Artwork is not (ModuleArtwork.Compass or ModuleArtwork.XmlDocument or ModuleArtwork.DeskCalendar or ModuleArtwork.Notebook))
            bounds = Fit(bounds, 224f / 144);
        Draw(graphics, bounds, profile, palette, emphasized);
    }

    internal static RectangleF Fit(RectangleF bounds, float ratio)
    {
        float width = Math.Min(bounds.Width, bounds.Height * ratio), height = width / ratio;
        return new(bounds.X + (bounds.Width - width) / 2, bounds.Y + (bounds.Height - height) / 2, width, height);
    }

    public static void DrawCompact(Graphics graphics, RectangleF bounds, ModuleVisualProfile profile, ShellPalette palette) =>
        ModuleArtworkDrawing.DrawCompact(graphics, bounds, Motif(profile.Artwork), profile.Ink(palette),
            palette.IsDark ? profile.Accent : profile.LightAccent);

    /// <summary>The module's small identity glyph, shared by the home card tile and the header navigation.</summary>
    public static void DrawGlyph(Graphics graphics, RectangleF bounds, ModuleVisualProfile profile, ShellPalette palette)
    {
        if (profile.Artwork is ModuleArtwork.Compass or ModuleArtwork.ImageLayers or ModuleArtwork.XmlDocument or ModuleArtwork.DeskCalendar or ModuleArtwork.Notebook)
            DrawCompact(graphics, bounds, profile, palette);
        else
        {
            float inset = bounds.Width / 12;
            HubDrawing.Icon(graphics, profile.Icon, RectangleF.Inflate(bounds, -inset, -inset), profile.Ink(palette));
        }
    }

    private static ModuleMotif Motif(ModuleArtwork artwork) => artwork switch
    {
        ModuleArtwork.Compass => ModuleMotif.Compass,
        ModuleArtwork.ImageLayers => ModuleMotif.ImageLayers,
        ModuleArtwork.XmlDocument => ModuleMotif.XmlDocument,
        ModuleArtwork.DeskCalendar => ModuleMotif.DeskCalendar,
        ModuleArtwork.Notebook => ModuleMotif.Notebook,
        _ => ModuleMotif.Workspace
    };
}
