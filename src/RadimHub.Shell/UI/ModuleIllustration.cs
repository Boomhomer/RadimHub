using RadimHub.VisualIdentity;

namespace RadimHub.Shell.UI;

internal static class ModuleIllustration
{
    public static void Draw(Graphics graphics, RectangleF bounds, ModuleVisualProfile profile, ShellPalette palette, bool emphasized) =>
        ModuleArtworkDrawing.Draw(graphics, bounds, Motif(profile.Artwork), profile.Ink(palette),
            palette.IsDark ? profile.Accent : profile.LightAccent, ArtworkMode.Hero, emphasized);

    public static void DrawCompact(Graphics graphics, RectangleF bounds, ModuleVisualProfile profile, ShellPalette palette) =>
        ModuleArtworkDrawing.DrawCompact(graphics, bounds, Motif(profile.Artwork), profile.Ink(palette),
            palette.IsDark ? profile.Accent : profile.LightAccent);

    private static ModuleMotif Motif(ModuleArtwork artwork) => artwork switch
    {
        ModuleArtwork.Connections => ModuleMotif.Connections,
        ModuleArtwork.ImageLayers => ModuleMotif.ImageLayers,
        ModuleArtwork.XmlDocument => ModuleMotif.XmlDocument,
        ModuleArtwork.DeskCalendar => ModuleMotif.DeskCalendar,
        _ => ModuleMotif.Workspace
    };
}
