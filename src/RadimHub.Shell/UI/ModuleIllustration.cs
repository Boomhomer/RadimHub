using RadimHub.VisualIdentity;

namespace RadimHub.Shell.UI;

internal static class ModuleIllustration
{
    public static void Draw(Graphics graphics, RectangleF bounds, ModuleVisualProfile profile, ShellPalette palette, bool emphasized) =>
        ModuleArtworkDrawing.Draw(graphics, bounds, Motif(profile.Artwork), profile.Ink(palette),
            palette.IsDark ? profile.Accent : profile.LightAccent, ArtworkMode.Hero, emphasized);

    /// <summary>
    /// Hero artwork that keeps its aspect ratio in any box (RN-03 compact cards). The vector motifs with their own
    /// frame already fit uniformly; the generic large drawing stretches to its box, so it gets a 224 × 144 box.
    /// </summary>
    public static void DrawFitted(Graphics graphics, RectangleF bounds, ModuleVisualProfile profile, ShellPalette palette, bool emphasized)
    {
        if (!HasOwnMotif(profile)) bounds = Fit(bounds, Ratio(profile));
        Draw(graphics, bounds, profile, palette, emphasized);
    }

    /// <summary>Width to height of the Hero: the SET-R17 frame of 52 × 40 units, or 224 × 144 of the neutral motif.</summary>
    internal static float Ratio(ModuleVisualProfile profile) => HasOwnMotif(profile)
        ? ModuleArtworkDrawing.HeroFrame.Width / ModuleArtworkDrawing.HeroFrame.Height : 224f / 144;

    /// <summary>Every module with an identity has its own motif; only unknown modules use the neutral workspace.</summary>
    internal static bool HasOwnMotif(ModuleVisualProfile profile) => profile.Artwork != ModuleArtwork.Workspace;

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
        if (HasOwnMotif(profile))
            DrawCompact(graphics, bounds, profile, palette);
        else
        {
            float inset = bounds.Width / 12;
            HubDrawing.Icon(graphics, profile.Icon, RectangleF.Inflate(bounds, -inset, -inset), profile.Ink(palette));
        }
    }

    /// <summary>The high-contrast glyph: the monochrome mark of the motif, or the generic icon of an unknown module.</summary>
    public static void DrawContrastGlyph(Graphics graphics, RectangleF bounds, ModuleVisualProfile profile, float inset = 0)
    {
        if (HasOwnMotif(profile))
            ModuleArtworkDrawing.DrawMono(graphics, bounds, Motif(profile.Artwork), SystemColors.WindowText, SystemColors.Window);
        else HubDrawing.Icon(graphics, profile.Icon, RectangleF.Inflate(bounds, -inset, -inset), SystemColors.WindowText);
    }

    private static ModuleMotif Motif(ModuleArtwork artwork) => artwork switch
    {
        ModuleArtwork.Compass => ModuleMotif.Compass,
        ModuleArtwork.ImageLayers => ModuleMotif.ImageLayers,
        ModuleArtwork.XmlDocument => ModuleMotif.XmlDocument,
        ModuleArtwork.DeskCalendar => ModuleMotif.DeskCalendar,
        ModuleArtwork.MindMap => ModuleMotif.MindMap,
        ModuleArtwork.Singularity => ModuleMotif.Singularity,
        ModuleArtwork.Notebook => ModuleMotif.Notebook,
        ModuleArtwork.Postcard => ModuleMotif.Postcard,
        ModuleArtwork.Scribe => ModuleMotif.Scribe,
        ModuleArtwork.CookingPot => ModuleMotif.CookingPot,
        ModuleArtwork.Crate => ModuleMotif.Crate,
        ModuleArtwork.Arcade => ModuleMotif.Arcade,
        ModuleArtwork.Gear => ModuleMotif.Gear,
        _ => ModuleMotif.Workspace
    };
}
