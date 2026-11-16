using System.Drawing.Drawing2D;
using RadimHub.Contracts;

namespace RadimHub.Shell.UI;

public sealed class ModuleCard : HubButton
{
    public ModuleInfo Module { get; }
    private HubIcon ModuleIcon => Module.Id switch { "Rozcestnik" => HubIcon.Links, "ImageConverter" => HubIcon.Image, _ => HubIcon.Hub };
    public ModuleCard(ModuleInfo module)
    {
        Module = module; Name = "Card" + module.Id; Text = module.Name;
        AccessibleName = "Otevřít " + module.Name;
        AccessibleDescription = module.Description + " Verze " + module.Version;
        Size = new(380, 264);
    }
    internal int HeightForWidth(int width)
    {
        using var bitmap = new Bitmap(1, 1); using Graphics g = Graphics.FromImage(bitmap);
        using var title = HubDrawing.Font(23, FontStyle.Bold); using var body = HubDrawing.Font(14);
        float available = Math.Max(100, width / DpiScale - 48);
        float titleHeight = g.MeasureString(Module.Name, title, (int)available).Height;
        float bodyHeight = g.MeasureString(Module.Description, body, (int)available).Height;
        return (int)Math.Ceiling((190 + titleHeight + Math.Max(40, bodyHeight)) * DpiScale);
    }
    protected override void OnPaint(PaintEventArgs e)
    {
        Graphics g = e.Graphics;
        g.Clear(BackColor); g.SmoothingMode = SmoothingMode.AntiAlias;
        g.ScaleTransform(DpiScale, DpiScale);
        float w = Width / DpiScale, h = Height / DpiScale;
        using var shape = HubDrawing.Rounded(new(1, 1, w - 2, h - 2), 14);
        using var fill = new SolidBrush(Hovered || Pressed ? Palette.Hover : Palette.Surface);
        bool focus = Focused && ShowFocusCues;
        using var border = new Pen(focus ? Palette.AccentLight : Palette.Border, focus ? 2 : 1);
        g.FillPath(fill, shape); g.DrawPath(border, shape);
        using var iconTile = HubDrawing.Rounded(new(24, 24, 52, 52), 12);
        using var tile = new SolidBrush(Color.FromArgb(24, Palette.Accent)); g.FillPath(tile, iconTile);
        HubDrawing.Icon(g, ModuleIcon, new(36, 36, 28, 28), Palette.AccentLight);
        using var small = HubDrawing.Font(12); using var title = HubDrawing.Font(23, FontStyle.Bold);
        using var body = HubDrawing.Font(14); using var action = HubDrawing.Font(13, FontStyle.Bold);
        HubDrawing.Text(g, "v" + Module.Version, small, Palette.Muted, new(w - 112, 24, 88, 24), alignment: StringAlignment.Far);
        float titleHeight = g.MeasureString(Module.Name, title, (int)(w - 48)).Height;
        HubDrawing.Text(g, Module.Name, title, Palette.Text, new(24, 98, w - 48, titleHeight), wrap: true);
        HubDrawing.Text(g, Module.Description, body, Palette.Muted, new(24, 108 + titleHeight, w - 48, h - titleHeight - 178), wrap: true);
        using var separator = new Pen(Palette.Border); g.DrawLine(separator, 24, h - 58, w - 24, h - 58);
        HubDrawing.Text(g, "Otevřít modul", action, Palette.AccentLight, new(24, h - 49, w - 80, 36));
        HubDrawing.Icon(g, HubIcon.Arrow, new(w - 48, h - 41, 20, 20), Palette.AccentLight);
    }
}
