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
/// Inactive home card of a planned module. Not a button: it takes no focus, is outside the Tab order, raises no
/// navigation and starts no work. It shares the card metrics of <see cref="ModuleCard"/> and the neutral fallback identity.
/// The temporary glyph is not the module's final artwork.
/// </summary>
public sealed class PlannedModuleCard : Control
{
    public const string Badge = "Připravujeme";
    private ShellPalette _palette = ShellPalette.For(HubTheme.Dark);
    internal PlannedModule Module { get; }
    public ModuleVisualProfile VisualProfile { get; }
    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    public ShellPalette Palette { get => _palette; set { _palette = value; Invalidate(); } }
    private float DpiScale => DeviceDpi / 96f;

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
        Size = new(420, 352);
    }

    internal int HeightForWidth(int width) => ModuleCard.MeasureHeight(Module.Name, Module.Description, width, DpiScale);

    protected override void OnPaint(PaintEventArgs e)
    {
        Graphics g = e.Graphics;
        g.Clear(BackColor); g.SmoothingMode = SmoothingMode.AntiAlias;
        g.ScaleTransform(DpiScale, DpiScale);
        float w = Width / DpiScale, h = Height / DpiScale;
        Color ink = VisualProfile.Ink(Palette);
        using var shape = HubDrawing.Rounded(new(1, 1, w - 2, h - 2), 14);
        using var fill = new SolidBrush(Palette.Surface);
        // A dashed outline marks "not yet available" without greying out the whole card.
        using var border = new Pen(Palette.Border, 1) { DashPattern = [5, 3] };
        g.FillPath(fill, shape); g.DrawPath(border, shape);
        var clip = g.Save();
        g.SetClip(shape, CombineMode.Intersect);
        using (var atmosphere = new SolidBrush(Color.FromArgb(5, VisualProfile.Accent)))
            g.FillEllipse(atmosphere, w - 230, -88, 320, 280);
        float illustrationWidth = Math.Min(240, w - 92);
        var artwork = new RectangleF(w - illustrationWidth - 18, 48, illustrationWidth, 126);
        float side = Math.Min(104, Math.Min(artwork.Width, artwork.Height));
        var hero = new RectangleF(artwork.X + (artwork.Width - side) / 2, artwork.Y + (artwork.Height - side) / 2, side, side);
        using (var plate = HubDrawing.Rounded(RectangleF.Inflate(hero, 6, 6), 22))
        using (var plateFill = new SolidBrush(Color.FromArgb(12, VisualProfile.Accent)))
            g.FillPath(plateFill, plate);
        HubDrawing.Icon(g, Module.Glyph, hero, Color.FromArgb(Palette.IsDark ? 120 : 140, ink), 0.6f);
        g.Restore(clip);

        using var iconTile = HubDrawing.Rounded(new(26, 28, 56, 56), 14);
        using var tile = new SolidBrush(Color.FromArgb(18, VisualProfile.Accent)); g.FillPath(tile, iconTile);
        HubDrawing.Icon(g, Module.Glyph, new(39, 41, 30, 30), ink);

        using var small = HubDrawing.Font(12, FontStyle.Bold); using var title = HubDrawing.Font(23, FontStyle.Bold);
        using var body = HubDrawing.Font(14); using var footer = HubDrawing.Font(13);
        float badgeWidth = g.MeasureString(Badge, small).Width + 18;
        var badge = new RectangleF(w - 24 - badgeWidth, 26, badgeWidth, 24);
        using (var pill = HubDrawing.Rounded(badge, 12))
        using (var pillFill = new SolidBrush(Color.FromArgb(Palette.IsDark ? 34 : 22, VisualProfile.Accent)))
        using (var pillBorder = new Pen(Color.FromArgb(110, ink)))
        { g.FillPath(pillFill, pill); g.DrawPath(pillBorder, pill); }
        HubDrawing.Text(g, Badge, small, ink, badge, alignment: StringAlignment.Center);

        float titleHeight = g.MeasureString(Module.Name, title, (int)(w - 48)).Height;
        HubDrawing.Text(g, Module.Name, title, Palette.Text, new(24, 180, w - 48, titleHeight), wrap: true);
        HubDrawing.Text(g, Module.Description, body, Palette.Muted, new(24, 190 + titleHeight, w - 48, h - titleHeight - 272), wrap: true);
        using var separator = new Pen(Palette.Border); g.DrawLine(separator, 24, h - 64, w - 24, h - 64);
        HubDrawing.Text(g, "Zatím nelze otevřít", footer, Palette.Muted, new(24, h - 53, w - 48, 36));
    }
}
