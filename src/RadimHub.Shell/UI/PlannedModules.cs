using System.ComponentModel;
using System.Drawing.Drawing2D;
using RadimHub.Contracts;

namespace RadimHub.Shell.UI;

/// <summary>
/// An approved future module shown on the home screen as an inactive placeholder (RH-066, RN-01). It is presentation only:
/// no <see cref="IModule"/>, no registration, data store, profile or backup contract exists for it.
/// </summary>
/// <param name="Id">Provisional module ID. A registered module with the same ID replaces the placeholder automatically.</param>
internal sealed record PlannedModule(string Id, string Name, string Description, HubIcon Glyph);

internal static class PlannedModules
{
    /// <summary>The single list of placeholders. Delete an entry once the real module is registered.</summary>
    public static IReadOnlyList<PlannedModule> All { get; } =
    [
        new("PdfConverter", "Scribe", "Konverze a zpracování PDF dokumentů.", HubIcon.Document),
        new("ArchiveTool", "Singularity", "Vytváření, prohlížení a rozbalování archivů.", HubIcon.Archive),
        new("AddressBook", "AddressBook", "Správa kontaktů, osob a organizací.", HubIcon.Contacts),
        new("Mastermind", "Mastermind", "Tvorba a správa myšlenkových map.", HubIcon.MindMap),
        new("Archivist", "Archivist", "Katalogizace historických pohlednic a dokumentů.", HubIcon.Postcard),
        new("MyCookbook", "MyCookbook", "Správa receptů a plánování vaření.", HubIcon.Cookbook)
    ];

    /// <summary>Placeholders whose ID no registered module uses yet.</summary>
    public static IReadOnlyList<PlannedModule> Except(IEnumerable<ModuleInfo> registered)
    {
        var ids = registered.Select(module => module.Id).ToHashSet(StringComparer.OrdinalIgnoreCase);
        return All.Where(planned => !ids.Contains(planned.Id)).ToArray();
    }
}

/// <summary>
/// Inactive compact home item of a planned module (RN-01, compacted in RN-03, presentations since RN-03.1). Not a button:
/// it takes no focus, is outside the Tab order, raises no navigation and starts no work. It uses the neutral fallback
/// identity, muted text and a dashed outline or a dashed glyph frame, so it never looks like a module that opens. The
/// temporary glyph is not the module's final artwork.
/// </summary>
public sealed class PlannedModuleCard : Control
{
    public const string Badge = "Připravujeme";
    /// <summary>Adaptive tier of the home; the tile grows less than the module cards so it stays secondary.</summary>
    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    internal float Tier { get; set { if (field == value) return; field = value; Invalidate(); } }
    private ShellPalette _palette = ShellPalette.For(HubTheme.Dark);
    internal PlannedModule Module { get; }
    public ModuleVisualProfile VisualProfile { get; }
    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    public ShellPalette Palette { get => _palette; set { _palette = value; Invalidate(); } }
    private float DpiScale => ScaleOverride ?? DeviceDpi / 96f;
    /// <summary>Test hook: paints as at the given scale instead of the monitor DPI.</summary>
    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    internal float? ScaleOverride { get; set { field = value; Invalidate(); } }

    internal PlannedModuleCard(PlannedModule module)
    {
        Module = module; Name = "Planned" + module.Id; Text = module.Name;
        VisualProfile = ModuleVisualProfile.For(module.Id);
        SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer |
            ControlStyles.ResizeRedraw, true);
        SetStyle(ControlStyles.Selectable, false);
        TabStop = false;
        AccessibleRole = AccessibleRole.StaticText;
        AccessibleName = module.Name + ", " + Badge.ToLowerInvariant();
        AccessibleDescription = module.Description + " Modul se připravuje a zatím ho nelze otevřít.";
        Size = new(240, 72);
    }

    private float SmallTile => 28 + 4 * Tier;
    private float SmallName => 13.5f + 1.5f * Tier;

    /// <summary>Preferred width of a dock chip: glyph, gap and the whole name (physical px).</summary>
    internal int DockWidth()
    {
        using var font = HubDrawing.Font(SmallName);
        float name = Math.Max(92, ModuleCard.MeasureGraphics.MeasureString(Module.Name, font).Width);
        return (int)Math.Ceiling((12 + SmallTile + 8 + name + 12) * DpiScale);
    }

    internal int ChipHeight => (int)Math.Ceiling((48 + 6 * Tier) * DpiScale);

    protected override void OnPaint(PaintEventArgs e)
    {
        Graphics g = e.Graphics;
        bool contrast = SystemInformation.HighContrast;
        g.Clear(contrast ? SystemColors.Window : BackColor);
        g.SmoothingMode = SmoothingMode.AntiAlias;
        g.ScaleTransform(DpiScale, DpiScale);
        float w = Width / DpiScale, h = Height / DpiScale;
        if (w < 8 || h < 8) return;
        Color name = contrast ? SystemColors.WindowText : Blend(Palette.Muted, Palette.Text, 45);
        using var dashed = new Pen(contrast ? SystemColors.GrayText : Palette.Border, 1) { DashPattern = [4, 3] };
        using var chip = HubDrawing.Rounded(new(1, 1, w - 2, h - 2), ModuleCard.Radius);
        g.DrawPath(dashed, chip);
        float tile = SmallTile;
        var bounds = new RectangleF(12, (h - tile) / 2, tile, tile);
        HubDrawing.Icon(g, Module.Glyph, RectangleF.Inflate(bounds, -tile * .24f, -tile * .24f),
            contrast ? SystemColors.GrayText : Blend(Palette.Muted, VisualProfile.Ink(Palette), 35), 1.4f);
        using var title = HubDrawing.Font(SmallName);
        float x = bounds.Right + 8;
        using var badge = HubDrawing.Font(11.5f + Tier);
        float width = Math.Max(1, w - x - 4);
        HubDrawing.Text(g, Module.Name, title, name, new(x, h / 2 - 20, width, 22));
        HubDrawing.Text(g, Badge, badge, contrast ? SystemColors.WindowText : Palette.Muted,
            new(x, h / 2 + 1, width, 18));
    }

    private static Color Blend(Color a, Color b, int percent) => Color.FromArgb(
        (a.R * (100 - percent) + b.R * percent) / 100,
        (a.G * (100 - percent) + b.G * percent) / 100,
        (a.B * (100 - percent) + b.B * percent) / 100);
}
