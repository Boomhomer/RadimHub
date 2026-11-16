using System.Drawing.Drawing2D;
using RadimHub.VisualIdentity;

namespace Rozcestnik;

internal sealed class ModuleBrandPanel : Panel
{
    private readonly ModuleIdentity _identity = ModuleIdentity.For("Rozcestnik");
    public ModuleBrandPanel()
    {
        SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint |
            ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true);
        Name = "RozcestnikBrandPanel"; TabStop = false;
    }
    internal void ApplyPalette(ModulePalette palette) { BackColor = palette.Sidebar; Invalidate(true); }
    protected override void OnPaintBackground(PaintEventArgs e)
    {
        if (Width <= 0 || Height <= 0) return;
        Graphics g = e.Graphics; float scale = DeviceDpi / 96f;
        using var surface = new LinearGradientBrush(ClientRectangle, BackColor, ModulePalette.Dark.Canvas, LinearGradientMode.Vertical);
        g.FillRectangle(surface, ClientRectangle);
        ModuleArtworkDrawing.Draw(g, new(-4 * scale, 42 * scale, Width + 20 * scale, Height - 52 * scale),
            _identity.Motif, _identity.Ink(darkSurface: true), _identity.AccentFor(darkSurface: true), ArtworkMode.Background);
        // Keep the existing icon and text dominant. Only the lower decorative
        // region is allowed to crop; no bright routes run behind the title.
        using var header = new SolidBrush(BackColor); g.FillRectangle(header, 0, 0, Width, 42 * scale);
        using var textFade = new LinearGradientBrush(new RectangleF(0, 42 * scale, Width, 16 * scale),
            BackColor, Color.FromArgb(0, BackColor), LinearGradientMode.Vertical);
        g.FillRectangle(textFade, 0, 42 * scale, Width, 16 * scale);
        using var bottomFade = new LinearGradientBrush(new RectangleF(0, Height - 14 * scale, Width, 14 * scale),
            Color.FromArgb(0, BackColor), BackColor, LinearGradientMode.Vertical);
        g.FillRectangle(bottomFade, 0, Height - 14 * scale, Width, 14 * scale);
    }
}
