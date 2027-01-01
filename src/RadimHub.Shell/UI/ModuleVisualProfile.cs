using RadimHub.VisualIdentity;

namespace RadimHub.Shell.UI;

public enum ModuleArtwork { Compass, ImageLayers, Workspace, XmlDocument, DeskCalendar, Notebook, Gear, MindMap, Singularity, Postcard, Scribe, CookingPot, Crate, Arcade }

// Shell-specific adapter over the shared presentation source. Module metadata/API
// and the module implementations have no dependency on this Shell type.
public sealed record ModuleVisualProfile(HubIcon Icon, ModuleArtwork Artwork,
    Color Accent, Color Highlight, Color LightInk)
{
    public Color LightAccent { get; init; } = LightInk;
    public static ModuleVisualProfile For(string moduleId)
    {
        ModuleIdentity identity = ModuleIdentity.For(moduleId);
        (HubIcon icon, ModuleArtwork artwork) = identity.Motif switch
        {
            ModuleMotif.Compass => (HubIcon.Links, ModuleArtwork.Compass),
            ModuleMotif.ImageLayers => (HubIcon.Image, ModuleArtwork.ImageLayers),
            ModuleMotif.XmlDocument => (HubIcon.Details, ModuleArtwork.XmlDocument),
            ModuleMotif.DeskCalendar => (HubIcon.Hub, ModuleArtwork.DeskCalendar),
            ModuleMotif.Notebook => (HubIcon.Document, ModuleArtwork.Notebook),
            ModuleMotif.MindMap => (HubIcon.MindMap, ModuleArtwork.MindMap),
            ModuleMotif.Singularity => (HubIcon.Singularity, ModuleArtwork.Singularity),
            ModuleMotif.Postcard => (HubIcon.Postcard, ModuleArtwork.Postcard),
            ModuleMotif.Scribe => (HubIcon.Document, ModuleArtwork.Scribe),
            ModuleMotif.CookingPot => (HubIcon.Cookbook, ModuleArtwork.CookingPot),
            ModuleMotif.Crate => (HubIcon.Harvester, ModuleArtwork.Crate),
            ModuleMotif.Arcade => (HubIcon.Arcade, ModuleArtwork.Arcade),
            ModuleMotif.Gear => (HubIcon.Settings, ModuleArtwork.Gear),
            _ => (HubIcon.Hub, ModuleArtwork.Workspace)
        };
        return new(icon, artwork, identity.Accent, identity.Highlight, identity.LightInk) { LightAccent = identity.LightAccent };
    }
    public Color Ink(ShellPalette palette) => palette.IsDark ? Highlight : LightInk;
    internal Color Surface(ShellPalette palette, bool hover, bool pressed) =>
        Blend(palette.Surface, Accent, pressed ? .18f : hover ? .11f : .025f);
    private static Color Blend(Color surface, Color accent, float amount) => Color.FromArgb(
        (int)(surface.R + (accent.R - surface.R) * amount),
        (int)(surface.G + (accent.G - surface.G) * amount),
        (int)(surface.B + (accent.B - surface.B) * amount));
}
