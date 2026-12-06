using System.Drawing.Drawing2D;
using RadimHub.Contracts;

namespace RadimHub.Shell.UI;

public sealed class ModuleCard : HubButton
{
    public ModuleInfo Module { get; }
    public ModuleVisualProfile VisualProfile { get; }
    public ModuleCard(ModuleInfo module)
    {
        Module = module; Name = "Card" + module.Id; Text = module.Name;
        VisualProfile = ModuleVisualProfile.For(module.Id);
        AccessibleName = "Otevřít " + module.Name;
        AccessibleDescription = module.Description + " Verze " + module.Version;
        Size = new(420, 352);
    }
    internal int HeightForWidth(int width) => MeasureHeight(Module.Name, Module.Description, width, DpiScale);
    // Shared by functional and planned cards so a mixed home grid keeps one card metric.
    internal static int MeasureHeight(string name, string description, int width, float scale)
    {
        using var bitmap = new Bitmap(1, 1); using Graphics g = Graphics.FromImage(bitmap);
        using var title = HubDrawing.Font(23, FontStyle.Bold); using var body = HubDrawing.Font(14);
        float available = Math.Max(100, width / scale - 48);
        float titleHeight = g.MeasureString(name, title, (int)available).Height;
        float bodyHeight = g.MeasureString(description, body, (int)available).Height;
        return (int)Math.Ceiling((280 + titleHeight + Math.Max(40, bodyHeight)) * scale);
    }
    protected override void OnPaint(PaintEventArgs e)
    {
        Graphics g = e.Graphics;
        g.Clear(BackColor); g.SmoothingMode = SmoothingMode.AntiAlias;
        g.ScaleTransform(DpiScale, DpiScale);
        float w = Width / DpiScale, h = Height / DpiScale;
        using var shape = HubDrawing.Rounded(new(1, 1, w - 2, h - 2), 14);
        using var fill = new SolidBrush(VisualProfile.Surface(Palette, Hovered, Pressed));
        bool focus = Focused;
        Color ink = VisualProfile.Ink(Palette);
        using var border = new Pen(focus ? ink : Palette.Border, focus ? 2 : 1);
        g.FillPath(fill, shape); g.DrawPath(border, shape);
        var clip = g.Save();
        g.SetClip(shape, CombineMode.Intersect);
        using (var atmosphere = new SolidBrush(Color.FromArgb(Hovered ? 14 : 7, VisualProfile.Accent)))
            g.FillEllipse(atmosphere, w - 230, -88, 320, 280);
        float illustrationWidth = Math.Min(240, w - 92);
        RectangleF artworkBounds = VisualProfile.Artwork == ModuleArtwork.Connections
            ? new(w - illustrationWidth - 18, 38, illustrationWidth, 142)
            : new(w - illustrationWidth - 18, 48, illustrationWidth, 126);
        ModuleIllustration.Draw(g, artworkBounds, VisualProfile, Palette, Hovered || focus);
        g.Restore(clip);
        using var iconTile = HubDrawing.Rounded(new(26, 28, 56, 56), 14);
        using var tile = new SolidBrush(Color.FromArgb(Hovered ? 40 : 24, VisualProfile.Accent)); g.FillPath(tile, iconTile);
        if (VisualProfile.Artwork is ModuleArtwork.Connections or ModuleArtwork.XmlDocument or ModuleArtwork.DeskCalendar)
            ModuleIllustration.DrawCompact(g, new(36, 38, 36, 36), VisualProfile, Palette);
        else HubDrawing.Icon(g, VisualProfile.Icon, new(39, 41, 30, 30), ink);
        using var small = HubDrawing.Font(12); using var title = HubDrawing.Font(23, FontStyle.Bold);
        using var body = HubDrawing.Font(14); using var action = HubDrawing.Font(13, FontStyle.Bold);
        HubDrawing.Text(g, "v" + Module.Version, small, Palette.Muted, new(w - 112, 24, 88, 24), alignment: StringAlignment.Far);
        float titleHeight = g.MeasureString(Module.Name, title, (int)(w - 48)).Height;
        HubDrawing.Text(g, Module.Name, title, Palette.Text, new(24, 180, w - 48, titleHeight), wrap: true);
        HubDrawing.Text(g, Module.Description, body, Palette.Muted, new(24, 190 + titleHeight, w - 48, h - titleHeight - 272), wrap: true);
        using var separator = new Pen(Palette.Border); g.DrawLine(separator, 24, h - 64, w - 24, h - 64);
        HubDrawing.Text(g, "Otevřít modul", action, ink, new(24, h - 53, w - 80, 36));
        HubDrawing.Icon(g, HubIcon.Arrow, new(w - 48 + (Hovered ? 3 : 0), h - 45, 20, 20), ink);
    }
}
