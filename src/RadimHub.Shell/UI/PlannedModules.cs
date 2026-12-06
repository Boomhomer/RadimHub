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
        new("Mastermind", "Mastermind", "Tvorba a správa myšlenkových map.", HubIcon.MindMap)
    ];

    /// <summary>Placeholders whose ID no registered module uses yet.</summary>
    public static IReadOnlyList<PlannedModule> Except(IEnumerable<ModuleInfo> registered)
    {
        var ids = registered.Select(module => module.Id).ToHashSet(StringComparer.OrdinalIgnoreCase);
        return All.Where(planned => !ids.Contains(planned.Id)).ToArray();
    }
}

/// <summary>
/// Inactive compact home tile of a planned module (RN-01, compacted in RN-03). Not a button: it takes no focus, is outside
/// the Tab order, raises no navigation and starts no work. It shares the column width of <see cref="ModuleCard"/>, uses
/// the neutral fallback identity and a dashed outline. The temporary glyph is not the module's final artwork.
/// </summary>
public sealed class PlannedModuleCard : Control
{
    public const string Badge = "Připravujeme";
    /// <summary>Adaptive tier of the home; the tile grows less than the module cards so it stays secondary.</summary>
    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    internal float Tier { get; set { if (field == value) return; field = value; Invalidate(); } }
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

    internal int HeightForWidth(int width)
    {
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
}
