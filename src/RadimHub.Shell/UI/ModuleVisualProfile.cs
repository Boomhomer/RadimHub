namespace RadimHub.Shell.UI;

public enum ModuleArtwork { Connections, ImageLayers, Workspace }

// Presentation belongs to Shell; registration requires no changes to module metadata/API.
public sealed record ModuleVisualProfile(HubIcon Icon, ModuleArtwork Artwork,
    Color Accent, Color Highlight, Color LightInk)
{
    private static readonly ModuleVisualProfile Links = new(HubIcon.Links, ModuleArtwork.Connections,
        Color.FromArgb(33, 183, 170), Color.FromArgb(112, 221, 208), Color.FromArgb(8, 116, 108));
    private static readonly ModuleVisualProfile Images = new(HubIcon.Image, ModuleArtwork.ImageLayers,
        Color.FromArgb(139, 140, 248), Color.FromArgb(190, 190, 255), Color.FromArgb(82, 75, 174));
    private static readonly ModuleVisualProfile Default = new(HubIcon.Hub, ModuleArtwork.Workspace,
        Color.FromArgb(110, 165, 195), Color.FromArgb(179, 209, 226), Color.FromArgb(54, 94, 119));

    public static ModuleVisualProfile For(string moduleId) => moduleId switch
    {
        "Rozcestnik" => Links,
        "ImageConverter" => Images,
        _ => Default
    };
    public Color Ink(ShellPalette palette) => palette.IsDark ? Highlight : LightInk;
    internal Color Surface(ShellPalette palette, bool hover, bool pressed) =>
        Blend(palette.Surface, Accent, pressed ? .18f : hover ? .11f : .025f);
    private static Color Blend(Color surface, Color accent, float amount) => Color.FromArgb(
        (int)(surface.R + (accent.R - surface.R) * amount),
        (int)(surface.G + (accent.G - surface.G) * amount),
        (int)(surface.B + (accent.B - surface.B) * amount));
}
