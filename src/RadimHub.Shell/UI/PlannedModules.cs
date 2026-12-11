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
    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    internal CardPresentation Presentation { get; set { if (field == value) return; field = value; Invalidate(); } }
    private float Pad => 12 + 3 * Tier;
    private float Tile => 40 + 6 * Tier;
    private float Gap => 12 + 2 * Tier;
    private float NameSize => 15 + 2.5f * Tier;
    private float BodySize => 12.5f + 2 * Tier;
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

    /// <summary>Logical sizes of the open presentations (row, dock chip, editorial line).</summary>
    private float SmallTile => Presentation == CardPresentation.Dock ? 28 + 4 * Tier : 32 + 6 * Tier;
    private float SmallName => Presentation == CardPresentation.Line ? 15 + 3 * Tier : 13.5f + 1.5f * Tier;
    private float SmallBody => 12 + 1.5f * Tier;
    private float LinePad => Presentation == CardPresentation.Line ? 6 + 2 * Tier : 10 + 4 * Tier;

    /// <summary>Preferred width of a dock chip: glyph, gap and the whole name (physical px).</summary>
    internal int DockWidth()
    {
        using var font = HubDrawing.Font(SmallName);
        float name = ModuleCard.MeasureGraphics.MeasureString(Module.Name, font).Width;
        return (int)Math.Ceiling((12 + SmallTile + 8 + name + 12) * DpiScale);
    }

    internal int HeightForWidth(int width)
    {
        if (Presentation is CardPresentation.Row or CardPresentation.Line)
        {
            float textWidth = Math.Max(40, width / DpiScale - SmallTile - 24);
            using var name = HubDrawing.Font(SmallName, FontStyle.Bold); using var description = HubDrawing.Font(SmallBody);
            float measured = name.GetHeight(ModuleCard.MeasureGraphics) + 1 + ModuleCard.Measure(Module.Description, description, textWidth, 2);
            return (int)Math.Ceiling((Math.Max(SmallTile, measured) + LinePad * 2) * DpiScale);
        }
        if (Presentation == CardPresentation.Dock) return (int)Math.Ceiling(DockMetrics.For(Tier).Height * DpiScale);
        float w = width / DpiScale, text = Math.Max(60, w - Pad * 2 - Tile - Gap);
        using var bitmap = new Bitmap(1, 1); using Graphics g = Graphics.FromImage(bitmap);
        using var title = HubDrawing.Font(NameSize, FontStyle.Bold); using var body = HubDrawing.Font(BodySize);
        float lines = Math.Min(g.MeasureString(Module.Description, body, (int)text).Height, body.GetHeight(g) * 2 + 1);
        float content = g.MeasureString(Module.Name, title, (int)text).Height + 1 + lines;
        return (int)Math.Ceiling((Pad * 2 + Math.Max(Tile, content)) * DpiScale);
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        Graphics g = e.Graphics;
        bool contrast = SystemInformation.HighContrast;
        Color surface = contrast ? SystemColors.Window : Palette.Surface;
        g.Clear(contrast ? SystemColors.Window : BackColor); g.SmoothingMode = SmoothingMode.AntiAlias;
        g.ScaleTransform(DpiScale, DpiScale);
        float w = Width / DpiScale, h = Height / DpiScale;
        Color ink = contrast ? SystemColors.WindowText : VisualProfile.Ink(Palette);
        if (Presentation != CardPresentation.Card) { PaintOpen(g, w, h, contrast, ink); return; }
        using var shape = HubDrawing.Rounded(new(1, 1, w - 2, h - 2), ModuleCard.Radius);
        using var fill = new SolidBrush(surface);
        // A dashed outline marks "not yet available" without greying out the whole tile.
        using var border = new Pen(contrast ? SystemColors.GrayText : Palette.Border, 1) { DashPattern = [5, 3] };
        g.FillPath(fill, shape); g.DrawPath(border, shape);

        var tileBounds = new RectangleF(Pad, (h - Tile) / 2, Tile, Tile);
        using (var tile = HubDrawing.Rounded(tileBounds, 8))
        using (var tileFill = new SolidBrush(contrast ? SystemColors.Window : Color.FromArgb(Palette.IsDark ? 26 : 20, VisualProfile.Accent)))
            g.FillPath(tileFill, tile);
        HubDrawing.Icon(g, Module.Glyph, RectangleF.Inflate(tileBounds, -Tile * .225f, -Tile * .225f), ink, 1.5f);

        float x = Pad + Tile + Gap, width = w - x - Pad;
        using var title = HubDrawing.Font(NameSize, FontStyle.Bold); using var body = HubDrawing.Font(BodySize);
        float titleHeight = g.MeasureString(Module.Name, title, (int)width).Height;
        float bodyHeight = Math.Min(g.MeasureString(Module.Description, body, (int)width).Height, body.GetHeight(g) * 2 + 1);
        float y = (h - titleHeight - 1 - bodyHeight) / 2;
        HubDrawing.Text(g, Module.Name, title, contrast ? SystemColors.WindowText : Palette.Text, new(x, y, width, titleHeight));
        HubDrawing.Text(g, Module.Description, body, contrast ? SystemColors.WindowText : Palette.Muted,
            new(x, y + titleHeight + 1, width, bodyHeight), wrap: true, top: true);
    }

    /// <summary>
    /// The open presentations (RN-03.1): a glyph in a dashed frame and muted text; the dock chip has a dashed outline. The
    /// name stays in the muted color, so a placeholder never competes with a module that opens.
    /// </summary>
    private void PaintOpen(Graphics g, float w, float h, bool contrast, Color ink)
    {
        Color muted = contrast ? SystemColors.GrayText : Palette.Muted;
        Color name = contrast ? SystemColors.WindowText : Blend(Palette.Muted, Palette.Text, 45);
        using var dashed = new Pen(contrast ? SystemColors.GrayText : Palette.Border, 1) { DashPattern = [4, 3] };
        if (Presentation == CardPresentation.Dock)
        {
            using var chip = HubDrawing.Rounded(new(1, 1, w - 2, h - 2), 8);
            g.DrawPath(dashed, chip);
        }
        float tile = SmallTile, x = Presentation == CardPresentation.Dock ? 12 : 2;
        var tileBounds = new RectangleF(x, Presentation == CardPresentation.Dock ? (h - tile) / 2 : LinePad, tile, tile);
        using (var frame = HubDrawing.Rounded(tileBounds, 7))
        {
            if (Presentation != CardPresentation.Dock) g.DrawPath(dashed, frame);
        }
        HubDrawing.Icon(g, Module.Glyph, RectangleF.Inflate(tileBounds, -tile * .24f, -tile * .24f),
            contrast ? SystemColors.GrayText : Blend(muted, ink, 35), 1.4f);
        using var title = HubDrawing.Font(SmallName, Presentation == CardPresentation.Dock ? FontStyle.Regular : FontStyle.Bold);
        float textX = tileBounds.Right + (Presentation == CardPresentation.Dock ? 8 : 12);
        float width = Math.Max(10, w - textX - 4);
        if (Presentation == CardPresentation.Dock)
        {
            HubDrawing.Text(g, Module.Name, title, name, new(textX, 0, width, h));
            return;
        }
        using var body = HubDrawing.Font(SmallBody);
        float titleHeight = title.GetHeight(ModuleCard.MeasureGraphics);
        float bodyHeight = ModuleCard.Measure(Module.Description, body, width, 2);
        HubDrawing.Text(g, Module.Name, title, name, new(textX, LinePad, width, titleHeight));
        HubDrawing.Text(g, Module.Description, body, muted, new(textX, LinePad + titleHeight + 1, width, bodyHeight), wrap: true, top: true);
        if (Presentation == CardPresentation.Line)
        {
            using var rule = new Pen(contrast ? SystemColors.GrayText : Palette.Border, 1);
            g.DrawLine(rule, 0, h - .5f, w, h - .5f);
        }
    }

    private static Color Blend(Color a, Color b, int percent) => Color.FromArgb(
        (a.R * (100 - percent) + b.R * percent) / 100,
        (a.G * (100 - percent) + b.G * percent) / 100,
        (a.B * (100 - percent) + b.B * percent) / 100);
}
