namespace RadimHub.VisualIdentity;

internal enum ModuleMotif { Compass, ImageLayers, Workspace, XmlDocument, DeskCalendar, Notebook, Gear, MindMap, Singularity, Postcard, Scribe, CookingPot, Crate, Arcade }

// One authoritative source, linked into presentation consumers. No Shell dependency,
// runtime registry, module API or operational/data behavior belongs here.
internal sealed record ModuleIdentity(ModuleMotif Motif, Color Accent, Color Highlight,
    Color LightAccent, Color LightInk)
{
    private static readonly ModuleIdentity Links = new(ModuleMotif.Compass,
        Color.FromArgb(33, 183, 170), Color.FromArgb(112, 221, 208),
        Color.FromArgb(8, 127, 119), Color.FromArgb(8, 109, 101));
    private static readonly ModuleIdentity Images = new(ModuleMotif.ImageLayers,
        Color.FromArgb(139, 140, 248), Color.FromArgb(190, 190, 255),
        Color.FromArgb(82, 75, 174), Color.FromArgb(82, 75, 174));
    private static readonly ModuleIdentity Xml = new(ModuleMotif.XmlDocument,
        Color.FromArgb(245, 158, 11), Color.FromArgb(252, 211, 77),
        Color.FromArgb(180, 83, 9), Color.FromArgb(146, 64, 14));
    private static readonly ModuleIdentity Calendar = new(ModuleMotif.DeskCalendar,
        Color.FromArgb(238, 106, 200), Color.FromArgb(249, 198, 234),
        Color.FromArgb(168, 27, 134), Color.FromArgb(135, 21, 108));
    private static readonly ModuleIdentity Memoir = new(ModuleMotif.Notebook,
        Color.FromArgb(155, 217, 74), Color.FromArgb(201, 240, 143),
        Color.FromArgb(79, 122, 18), Color.FromArgb(63, 100, 16));
    private static readonly ModuleIdentity ArchiveTool = new(ModuleMotif.Singularity,
        Color.FromArgb(232, 93, 93), Color.FromArgb(255, 168, 168),
        Color.FromArgb(184, 46, 46), Color.FromArgb(143, 29, 29));
    // SET-R17: Settings of the Shell, its home card (ShellSettings) and its tab (#Settings).
    private static readonly ModuleIdentity Settings = new(ModuleMotif.Gear,
        Color.FromArgb(56, 166, 208), Color.FromArgb(143, 221, 245),
        Color.FromArgb(23, 115, 154), Color.FromArgb(18, 92, 124));
    private static readonly ModuleIdentity Default = new(ModuleMotif.Workspace,
        Color.FromArgb(110, 165, 195), Color.FromArgb(179, 209, 226),
        Color.FromArgb(54, 94, 119), Color.FromArgb(54, 94, 119));

    public static ModuleIdentity For(string moduleId) => moduleId switch
    {
        "Rozcestnik" => Links,
        "ImageConverter" => Images,
        "XmlFeedExplorer" => Xml,
        "Kalendar" => Calendar,
        "Memoir" => Memoir,
        "Mastermind" => new(ModuleMotif.MindMap, Color.FromArgb(46, 197, 255), Color.FromArgb(124, 200, 255),
            Color.FromArgb(28, 95, 224), Color.FromArgb(11, 61, 145)),
        "ArchiveTool" => ArchiveTool,
        "Archivist" => new(ModuleMotif.Postcard, Color.FromArgb(233, 121, 93), Color.FromArgb(255, 194, 174),
            Color.FromArgb(176, 69, 42), Color.FromArgb(143, 53, 32)),
        "PdfConverter" => new(ModuleMotif.Scribe, Color.FromArgb(181, 124, 242), Color.FromArgb(227, 200, 255),
            Color.FromArgb(122, 53, 194), Color.FromArgb(91, 37, 150)),
        "Cookbook" => new(ModuleMotif.CookingPot, Color.FromArgb(70, 207, 116), Color.FromArgb(168, 240, 188),
            Color.FromArgb(27, 127, 54), Color.FromArgb(20, 96, 43)),
        "Harvester" => new(ModuleMotif.Crate, Color.FromArgb(227, 207, 31), Color.FromArgb(255, 243, 160),
            Color.FromArgb(117, 105, 0), Color.FromArgb(92, 83, 5)),
        "Arcade" => new(ModuleMotif.Arcade, Color.FromArgb(255, 112, 67), Color.FromArgb(255, 187, 158),
            Color.FromArgb(214, 72, 22), Color.FromArgb(163, 49, 12)),
        "ShellSettings" or "#Settings" => Settings,
        _ => Default
    };
    // Choose by the actual drawing surface: a module may retain a dark sidebar
    // even while its working area uses the light theme.
    public Color Ink(bool darkSurface) => darkSurface ? Highlight : LightInk;
    public Color AccentFor(bool darkSurface) => darkSurface ? Accent : LightAccent;
}
