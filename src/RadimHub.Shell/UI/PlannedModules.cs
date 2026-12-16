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
/// Inactive home card with a dashed outline and a temporary glyph. It takes no focus and starts no work.
/// </summary>
public sealed class PlannedModuleCard : Control
{
    public const string Badge = "Připravujeme";
    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    internal HomeCardMetrics Metrics { get; set { field = value; Invalidate(); } } = new(new(), CardPresentation.Card);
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
        Size = new(240, Metrics.Height(DpiScale));
    }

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
        if (Metrics.DockItem || Metrics.LineItem)
        {
            PaintQuiet(g, w, h, contrast, name);
            return;
        }
        using var dashed = new Pen(contrast ? SystemColors.GrayText : Palette.Border, 1) { DashPattern = [4, 3] };
        using var shape = HubDrawing.Rounded(new(1, 1, w - 2, h - 2), ModuleCard.Radius);
        g.DrawPath(dashed, shape);
        if (Metrics.RowItem)
        {
            PaintQuietRow(g, w, h, contrast, name);
            return;
        }

        float pad = Metrics.Pad;
        // SET-R17: a quiet glyph of 40 % of the card height in every style, without an identity of its own; the
        // transparency option lowers it like the artwork of the active modules.
        float tile = Math.Min(w * .3f, h * .4f);
        float opacity = 1 - Metrics.Options.Transparency / 100f;
        HubDrawing.Icon(g, Module.Glyph, new(w - pad - tile, (h - tile) / 2, tile, tile),
            contrast ? SystemColors.WindowText : Blend(BackColor, QuietInk, (int)(opacity * 100)), 1.6f);

        using var title = HubDrawing.Font(Metrics.TitleSize, FontStyle.Bold);
        using var badge = HubDrawing.Font(13 + 2 * Metrics.Tier);
        float width = Math.Max(1, w - 2 * pad - tile - 4);
        float titleHeight = title.GetHeight(ModuleCard.MeasureGraphics) + 2;
        float badgeHeight = badge.GetHeight(ModuleCard.MeasureGraphics) + 1;
        float y = Metrics.Full ? Math.Min(pad - 2, h / 11) - 1 : (h - titleHeight - badgeHeight - 2) / 2;
        HubDrawing.Text(g, Module.Name, title, name, new(pad, y, width, titleHeight));
        HubDrawing.Text(g, Badge, badge, contrast ? SystemColors.WindowText : Palette.Muted,
            new(pad, y + titleHeight + 2, width, badgeHeight));
    }

    /// <summary>SET-R16: the Dashboard row of a placeholder – a muted glyph on the left, no identity bar, nothing to click.</summary>
    private void PaintQuietRow(Graphics g, float w, float h, bool contrast, Color name)
    {
        float pad = Metrics.Pad, icon = Math.Min(Metrics.RowIcon, h - 12) * .82f;
        float left = ModuleCard.RowBar + pad - 2 + Math.Min(Metrics.RowIcon, h - 12) * .09f;
        HubDrawing.Icon(g, Module.Glyph, new(left, (h - icon) / 2, icon, icon), contrast ? SystemColors.GrayText : QuietInk, 1.5f);
        float x = ModuleCard.RowBar + pad - 2 + Math.Min(Metrics.RowIcon, h - 12) + 12, available = Math.Max(1, w - x - pad);
        using var title = HubDrawing.Font(Metrics.TitleSize, FontStyle.Bold);
        using var badge = HubDrawing.Font(13 + Metrics.Tier);
        float titleHeight = title.GetHeight(ModuleCard.MeasureGraphics) + 1, badgeHeight = badge.GetHeight(ModuleCard.MeasureGraphics) + 1;
        float y = (h - titleHeight - badgeHeight) / 2;
        HubDrawing.Text(g, Module.Name, title, name, new(x, y, available, titleHeight));
        HubDrawing.Text(g, Badge, badge, contrast ? SystemColors.GrayText : Palette.Muted, new(x, y + titleHeight, available, badgeHeight));
    }

    /// <summary>SET-02/03: the dock tile and the editorial row of a placeholder – a muted glyph and name, nothing to click.</summary>
    private void PaintQuiet(Graphics g, float w, float h, bool contrast, Color name)
    {
        Color glyph = contrast ? SystemColors.GrayText : QuietInk;
        Color muted = contrast ? SystemColors.GrayText : Palette.Muted;
        if (Metrics.DockItem)
        {
            float icon = Math.Min(Metrics.DockIcon, h - 30) * .82f;
            var box = new RectangleF((w - icon) / 2, 7 + (Metrics.DockIcon - icon) / 2, icon, icon);
            HubDrawing.Icon(g, Module.Glyph, box, glyph, 1.5f);
            using var font = HubDrawing.Font(Metrics.DockFont);
            HubDrawing.Text(g, Module.Name, font, muted, new(3, 7 + Metrics.DockIcon + 5, w - 6, font.GetHeight(ModuleCard.MeasureGraphics) + 2),
                alignment: StringAlignment.Center);
            return;
        }
        using (var rule = new Pen(contrast ? SystemColors.GrayText : Palette.Border) { DashPattern = [4, 3] }) g.DrawLine(rule, 6, h - 1, w - 6, h - 1);
        float size = ModuleCard.EditorialIcon(Metrics), pad = 10, x = pad + size + 14;
        HubDrawing.Icon(g, Module.Glyph, new(pad, (h - size) / 2, size, size), glyph, 1.5f);
        using var title = HubDrawing.Font(ModuleCard.EditorialTitle(Metrics), FontStyle.Bold);
        using var body = HubDrawing.Font(ModuleCard.EditorialBody(Metrics));
        float titleHeight = title.GetHeight(ModuleCard.MeasureGraphics) + 1, bodyHeight = body.GetHeight(ModuleCard.MeasureGraphics) + 1;
        bool badge = !Metrics.IsCompact;
        float y = (h - titleHeight - (badge ? bodyHeight : 0)) / 2;
        HubDrawing.Text(g, Module.Name, title, name, new(x, y, Math.Max(1, w - x - pad), titleHeight));
        if (badge) HubDrawing.Text(g, Badge, body, muted, new(x, y + titleHeight, Math.Max(1, w - x - pad), bodyHeight));
    }

    /// <summary>SET-R17: the glyph of a planned module, halfway from the background of the card to the muted text.</summary>
    private Color QuietInk => Blend(BackColor, Palette.Muted, 50);

    private static Color Blend(Color a, Color b, int percent) => Color.FromArgb(
        (a.R * (100 - percent) + b.R * percent) / 100,
        (a.G * (100 - percent) + b.G * percent) / 100,
        (a.B * (100 - percent) + b.B * percent) / 100);
}
