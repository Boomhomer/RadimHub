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
        g.Clear(BackColor);
        float artworkWidth = Math.Min(Width * .48f, 124 * scale);
        ModuleArtworkDrawing.Draw(g, new(Width - artworkWidth, 16 * scale, artworkWidth, Height - 24 * scale),
            _identity.Motif, _identity.Ink(darkSurface: true), _identity.AccentFor(darkSurface: true), ArtworkMode.Background);
    }
}
