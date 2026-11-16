using System.Drawing.Drawing2D;
using RadimHub.VisualIdentity;

namespace Rozcestnik;

internal sealed class ModuleBrandMark : Control
{
    private readonly ModuleIdentity _identity = ModuleIdentity.For("Rozcestnik");
    private Color _accent;
    public ModuleBrandMark()
    {
        SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint |
            ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true);
        Name = "RozcestnikBrandMark"; AccessibleName = "Značka modulu Rozcestník – propojené uzly";
        AccessibleRole = AccessibleRole.Graphic; TabStop = false;
        ApplyPalette(ModulePalette.Light);
    }
    internal void ApplyPalette(ModulePalette palette)
    {
        // The sidebar intentionally retains its dark surface in both themes.
        BackColor = palette.Sidebar; ForeColor = _identity.Ink(darkSurface: true);
        _accent = _identity.AccentFor(darkSurface: true); Invalidate();
    }
    protected override void OnPaint(PaintEventArgs e)
    {
        base.OnPaint(e); e.Graphics.Clear(BackColor); e.Graphics.SmoothingMode = SmoothingMode.AntiAlias;
        float scale = DeviceDpi / 96f;
        float size = Math.Min(36 * scale, Math.Min(Width, Height) - 6 * scale);
        ModuleArtworkDrawing.DrawCompact(e.Graphics, new((Width - size) / 2, (Height - size) / 2, size, size),
            _identity.Motif, ForeColor, _accent);
    }
}
