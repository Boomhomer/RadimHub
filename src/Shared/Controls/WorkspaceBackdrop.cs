using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Runtime.InteropServices;
using RadimHub.VisualIdentity;

namespace RadimHub.Controls;

/// <summary>
/// The faint module motif in the empty bottom-right corner of a workspace (RN-05). One shared rule for every module:
/// the motif is drawn only where nothing is placed, never under text, and not at all in narrow or scrolled surfaces
/// or in high contrast. It is rendered once per size, theme and DPI and then only copied.
/// </summary>
/// <remarks>
/// The surface paints the motif itself. Opaque descendants that draw their own background (participants) call
/// <see cref="Paint"/> right after clearing it, so the motif continues across them. Every other visible child of the
/// surface counts as occupied unless the module supplies its own occupied areas.
/// </remarks>
public sealed class WorkspaceBackdrop : IDisposable
{
    // Logical pixels at 96 DPI.
    public const int MinSurfaceWidth = 560, MinSurfaceHeight = 300, MinWidth = 200, MaxWidth = 560, Clearance = 12;
    public const float WidthShare = .42f, Overflow = .1f, Shrink = .88f;

    private readonly Control _surface;
    private readonly ModuleIdentity _identity;
    private readonly Func<IEnumerable<Rectangle>>? _occupied;
    private readonly bool _horizontalScrollRepaints;
    private Bitmap? _cache, _source;
    private bool _vectorOnly;
    private (Size Size, bool Dark) _cacheKey;
    private bool _dark = true;
    private bool _updating;

    /// <param name="horizontalScrollRepaints">The surface repaints all of itself after a horizontal scroll, so the
    /// motif may stay while a horizontal scroll bar is shown.</param>
    public WorkspaceBackdrop(Control surface, string moduleId, Func<IEnumerable<Rectangle>>? occupied = null,
        bool paintSurface = true, bool horizontalScrollRepaints = false)
    {
        _surface = surface;
        _horizontalScrollRepaints = horizontalScrollRepaints;
        _identity = ModuleIdentity.For(moduleId);
        _occupied = occupied;
        if (paintSurface) surface.Paint += OnSurfacePaint;
        surface.Resize += OnChanged;
        surface.Layout += OnChanged;
        surface.VisibleChanged += OnChanged;
        surface.DpiChangedAfterParent += OnChanged;
    }

    /// <summary>The motif's rectangle in surface coordinates; it may extend past the surface, which clips it.</summary>
    public Rectangle Bounds { get; private set; }

    public bool IsShown => !Bounds.IsEmpty;

    public void ApplyTheme(bool dark)
    {
        if (_dark == dark) return;
        _dark = dark;
        Invalidate(Bounds);
    }

    /// <summary>Recomputes the placement; the old and the new area repaint when it changed.</summary>
    public void Update()
    {
        if (_updating) return;
        _updating = true;
        try
        {
            Rectangle placement = Place();
            if (placement == Bounds) return;
            Rectangle old = Bounds;
            Bounds = placement;
            Invalidate(old);
            Invalidate(placement);
        }
        finally { _updating = false; }
    }

    /// <summary>Draws the part of the motif that lies in <paramref name="target"/>, the surface or one of its descendants.</summary>
    public void Paint(Graphics graphics, Control target)
    {
        Update();
        if (!IsShown) return;
        Point offset = target == _surface ? Point.Empty : _surface.PointToClient(target.PointToScreen(Point.Empty));
        Bitmap art = Art(Bounds.Size);
        GraphicsState state = graphics.Save();
        try
        {
            graphics.InterpolationMode = InterpolationMode.NearestNeighbor;
            graphics.PixelOffsetMode = PixelOffsetMode.Half;
            graphics.DrawImage(art, new Rectangle(Bounds.X - offset.X, Bounds.Y - offset.Y, art.Width, art.Height));
        }
        finally { graphics.Restore(state); }
    }

    public void Dispose()
    {
        _surface.Paint -= OnSurfacePaint;
        _surface.Resize -= OnChanged;
        _surface.Layout -= OnChanged;
        _surface.VisibleChanged -= OnChanged;
        _surface.DpiChangedAfterParent -= OnChanged;
        _cache?.Dispose();
        _cache = null;
        _source?.Dispose();
        _source = null;
    }

    private void OnSurfacePaint(object? sender, PaintEventArgs e) => Paint(e.Graphics, _surface);
    private void OnChanged(object? sender, EventArgs e) => Update();

    private Rectangle Place()
    {
        if (!_surface.Visible || SystemInformation.HighContrast || Scrolled()) return Rectangle.Empty;
        float scale = _surface.DeviceDpi / 96f;
        Size client = _surface.ClientSize;
        if (client.Width < MinSurfaceWidth * scale || client.Height < MinSurfaceHeight * scale) return Rectangle.Empty;
        int clearance = (int)Math.Round(Clearance * scale);
        Rectangle[] occupied = [.. Occupied().Where(area => !area.IsEmpty).Select(area => Rectangle.Inflate(area, clearance, clearance))];
        for (float width = Math.Min(client.Width * WidthShare, MaxWidth * scale); width >= MinWidth * scale; width *= Shrink)
        {
            int w = (int)Math.Round(width), h = (int)Math.Round(width * 144 / 224);
            var art = new Rectangle(client.Width - w + (int)(w * Overflow), client.Height - h + (int)(h * Overflow), w, h);
            Rectangle visible = Rectangle.Intersect(art, new Rectangle(Point.Empty, client));
            if (!occupied.Any(area => area.IntersectsWith(visible))) return art;
        }
        return Rectangle.Empty;
    }

    private IEnumerable<Rectangle> Occupied() => _occupied is not null ? _occupied()
        : _surface.Controls.Cast<Control>().Where(child => child.Visible).Select(child => child.Bounds);

    // A scrolled surface moves its pixels with the content; a fixed corner motif would smear.
    private bool Scrolled()
    {
        if (!_surface.IsHandleCreated) return false;
        const int Style = -16, VerticalScroll = 0x00200000, HorizontalScroll = 0x00100000;
        return (GetWindowLong(_surface.Handle, Style) & (_horizontalScrollRepaints ? VerticalScroll : VerticalScroll | HorizontalScroll)) != 0;
    }

    private Bitmap Art(Size size)
    {
        if (_cache is not null && _cacheKey == (size, _dark)) return _cache;
        _cache?.Dispose();
        var art = new Bitmap(size.Width, size.Height, PixelFormat.Format32bppPArgb);
        // The decoded raster source is kept for later sizes and themes; it stays null for vector-only modules.
        if (!_vectorOnly && _source is null) { _source = ModuleArtworkImage.CreateSource(_identity.Motif); _vectorOnly = _source is null; }
        Bitmap? source = _source;
        using (Graphics g = Graphics.FromImage(art))
        {
            g.Clear(Color.Transparent);
            if (source is not null)
            {
                // Fitted to the motif box with the source's aspect and the same faint opacity as the vector motif.
                Rectangle target = Rectangle.Round(ModuleArtworkImage.Target(new RectangleF(0, 0, size.Width, size.Height), source.Size));
                using Bitmap image = ModuleArtworkImage.Render(source, target.Size, _dark, 72 / 255f);
                g.DrawImage(image, target);
            }
            else ModuleArtworkDrawing.Draw(g, new RectangleF(0, 0, size.Width, size.Height), _identity.Motif,
                _identity.Ink(_dark), _identity.AccentFor(_dark), ArtworkMode.Background);
        }
        _cacheKey = (size, _dark);
        return _cache = art;
    }

    private void Invalidate(Rectangle area)
    {
        if (!area.IsEmpty && _surface.IsHandleCreated) _surface.Invalidate(area, invalidateChildren: true);
    }

    [DllImport("user32.dll", EntryPoint = "GetWindowLongW")]
    private static extern int GetWindowLong(nint window, int index);
}
