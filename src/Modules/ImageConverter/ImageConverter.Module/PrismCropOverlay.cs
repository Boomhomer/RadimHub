using System.Drawing.Drawing2D;
using RadimHub.ImageProcessing;

namespace RadimHub.Modules.ImageConverter;

/// <summary>
/// The graphic editor of a manual crop (IC-E2) over the input of the crop step in <see cref="PrismCompareView"/>. All
/// geometry is in whole real pixels of the step input, whatever the zoom, the pan, the DPI or a reduced display bitmap:
/// the view converts screen points to real image points and the editor rounds them to pixels and keeps the area inside the
/// image. A new area is dragged outside the current one, the area moves from inside, and its corners and edges resize it.
/// A ratio (width / height) keeps the shape for every gesture; Shift keeps the current shape while dragging. Keyboard:
/// arrows move by 1 px (Shift 10 px), Ctrl+arrows resize the right or bottom edge.
/// </summary>
internal sealed class PrismCropOverlay(Control host) : ICompareOverlay
{
    internal enum Grip { None, New, Move, Left, Top, Right, Bottom, TopLeft, TopRight, BottomLeft, BottomRight }

    private Grip _grip;
    private PointF _start;
    private ImageCropArea _startArea;
    private double? _dragRatio;

    internal int ImageWidth { get; private set; }
    internal int ImageHeight { get; private set; }
    internal ImageCropArea Area { get; private set; }
    /// <summary>False when the step has no valid area for this input; the editor then shows no area until a new one is drawn.</summary>
    internal bool HasArea { get; private set; }
    /// <summary>Locked width / height of the area; null is free.</summary>
    internal double? Ratio { get; set; }
    /// <summary>A ratio crop is placed by its anchor: it is shown, not edited.</summary>
    internal bool ReadOnly { get; set; }
    internal Color Accent { get; set; } = Color.SteelBlue;
    internal bool Dragging => _grip != Grip.None;

    /// <summary>A changed area; the flag is true at the end of a gesture or for a keyboard step (the value to store).</summary>
    internal event Action<ImageCropArea, bool>? AreaChanged;

    internal void SetImage(int width, int height) { ImageWidth = width; ImageHeight = height; host.Invalidate(); }

    internal void SetArea(ImageCropArea? area)
    {
        if (_grip != Grip.None) return;
        HasArea = area is not null;
        Area = area ?? default;
        host.Invalidate();
    }

    /// <summary>The largest area of <paramref name="ratio"/> centred in <paramref name="area"/>, at least 1 px.</summary>
    internal static ImageCropArea Inner(ImageCropArea area, double ratio)
    {
        int w = area.Width, h = area.Height;
        if (w / (double)h > ratio) w = Math.Max(1, (int)Math.Round(h * ratio, MidpointRounding.AwayFromZero));
        else h = Math.Max(1, (int)Math.Round(w / ratio, MidpointRounding.AwayFromZero));
        w = Math.Min(w, area.Width); h = Math.Min(h, area.Height);
        return new(area.X + (area.Width - w) / 2, area.Y + (area.Height - h) / 2, w, h);
    }

    private bool Ready => ImageWidth > 0 && ImageHeight > 0 && !ReadOnly;
    private float Handle => host.LogicalToDeviceUnits(8);

    private static RectangleF Screen(PaneView view, ImageCropArea area)
    {
        var a = view.ToScreen(new(area.X, area.Y));
        return new(a.X, a.Y, area.Width * view.Scale, area.Height * view.Scale);
    }

    internal Grip HitTest(PaneView view, PointF point)
    {
        if (!Ready) return Grip.None;
        if (!HasArea) return Grip.New;
        var r = Screen(view, Area);
        float t = Handle;
        bool left = Math.Abs(point.X - r.Left) <= t, right = Math.Abs(point.X - r.Right) <= t;
        bool top = Math.Abs(point.Y - r.Top) <= t, bottom = Math.Abs(point.Y - r.Bottom) <= t;
        bool insideX = point.X > r.Left - t && point.X < r.Right + t, insideY = point.Y > r.Top - t && point.Y < r.Bottom + t;
        if (top && left) return Grip.TopLeft;
        if (top && right) return Grip.TopRight;
        if (bottom && left) return Grip.BottomLeft;
        if (bottom && right) return Grip.BottomRight;
        if (left && insideY) return Grip.Left;
        if (right && insideY) return Grip.Right;
        if (top && insideX) return Grip.Top;
        if (bottom && insideX) return Grip.Bottom;
        return r.Contains(point) ? Grip.Move : Grip.New;
    }

    public bool MouseDown(PaneView view, MouseEventArgs e)
    {
        if (!Ready || e.Button != MouseButtons.Left) return false;
        _grip = HitTest(view, e.Location);
        if (_grip == Grip.None) return false;
        _start = view.ToImage(e.Location);
        _startArea = HasArea ? Area : new(Snap(_start.X, ImageWidth), Snap(_start.Y, ImageHeight), 1, 1);
        _dragRatio = Ratio ?? ((Control.ModifierKeys & Keys.Shift) != 0 && HasArea ? Area.Width / (double)Area.Height : null);
        return true;
    }

    public void MouseMove(PaneView view, MouseEventArgs e)
    {
        if (_grip == Grip.None) return;
        var point = view.ToImage(e.Location);
        if (Ratio is null) _dragRatio = (Control.ModifierKeys & Keys.Shift) != 0 ? _startArea.Width / (double)_startArea.Height : null;
        var area = Drag(_grip, _startArea, _start, point, _dragRatio);
        if (area == Area && HasArea) return;
        Area = area; HasArea = true;
        host.Invalidate();
        AreaChanged?.Invoke(area, false);
    }

    public void MouseUp(PaneView view, MouseEventArgs e)
    {
        if (_grip == Grip.None) return;
        _grip = Grip.None;
        if (HasArea) AreaChanged?.Invoke(Area, true);
    }

    private static int Snap(float value, int size) => Math.Clamp((int)Math.Round(value, MidpointRounding.AwayFromZero), 0, size);

    /// <summary>The area of a gesture from <paramref name="start"/> to <paramref name="point"/> (real image pixels).</summary>
    internal ImageCropArea Drag(Grip grip, ImageCropArea origin, PointF start, PointF point, double? ratio)
    {
        int W = ImageWidth, H = ImageHeight;
        switch (grip)
        {
            case Grip.Move:
            {
                int dx = (int)Math.Round(point.X - start.X, MidpointRounding.AwayFromZero), dy = (int)Math.Round(point.Y - start.Y, MidpointRounding.AwayFromZero);
                return origin with { X = Math.Clamp(origin.X + dx, 0, W - origin.Width), Y = Math.Clamp(origin.Y + dy, 0, H - origin.Height) };
            }
            case Grip.New:
            {
                int ax = Snap(start.X, W), ay = Snap(start.Y, H), bx = Snap(point.X, W), by = Snap(point.Y, H);
                return Corner(ax, ay, bx >= ax ? 1 : -1, by >= ay ? 1 : -1, Math.Abs(bx - ax), Math.Abs(by - ay), ratio);
            }
            case Grip.TopLeft or Grip.TopRight or Grip.BottomLeft or Grip.BottomRight:
            {
                bool west = grip is Grip.TopLeft or Grip.BottomLeft, north = grip is Grip.TopLeft or Grip.TopRight;
                int fx = west ? origin.Right : origin.X, fy = north ? origin.Bottom : origin.Y;
                int px = Snap(point.X, W), py = Snap(point.Y, H);
                int dirX = west ? -1 : 1, dirY = north ? -1 : 1;
                // The dragged corner never passes the fixed one: at least 1 px remains.
                return Corner(fx, fy, dirX, dirY, Math.Max(1, (px - fx) * dirX), Math.Max(1, (py - fy) * dirY), ratio);
            }
            default:
            {
                bool horizontal = grip is Grip.Left or Grip.Right;
                if (horizontal)
                {
                    bool west = grip == Grip.Left;
                    int fx = west ? origin.Right : origin.X, dir = west ? -1 : 1;
                    int w = Math.Clamp((Snap(point.X, W) - fx) * dir, 1, west ? fx : W - fx);
                    if (ratio is not { } q) return new(west ? fx - w : fx, origin.Y, w, origin.Height);
                    // With a ratio the height follows, centred on the current centre and kept inside the image.
                    double cy = origin.Y + origin.Height / 2.0;
                    double maxH = 2 * Math.Min(cy, H - cy);
                    w = (int)Math.Max(1, Math.Min(w, Math.Floor(maxH * q)));
                    int h = Math.Clamp((int)Math.Round(w / q, MidpointRounding.AwayFromZero), 1, H);
                    int y = Math.Clamp((int)Math.Round(cy - h / 2.0, MidpointRounding.AwayFromZero), 0, H - h);
                    return new(west ? fx - w : fx, y, w, h);
                }
                else
                {
                    bool north = grip == Grip.Top;
                    int fy = north ? origin.Bottom : origin.Y, dir = north ? -1 : 1;
                    int h = Math.Clamp((Snap(point.Y, H) - fy) * dir, 1, north ? fy : H - fy);
                    if (ratio is not { } q) return new(origin.X, north ? fy - h : fy, origin.Width, h);
                    double cx = origin.X + origin.Width / 2.0;
                    double maxW = 2 * Math.Min(cx, W - cx);
                    h = (int)Math.Max(1, Math.Min(h, Math.Floor(maxW / q)));
                    int w = Math.Clamp((int)Math.Round(h * q, MidpointRounding.AwayFromZero), 1, W);
                    int x = Math.Clamp((int)Math.Round(cx - w / 2.0, MidpointRounding.AwayFromZero), 0, W - w);
                    return new(x, north ? fy - h : fy, w, h);
                }
            }
        }
    }

    /// <summary>An area from the fixed corner (<paramref name="fx"/>, <paramref name="fy"/>) towards the directions, inside the image.</summary>
    private ImageCropArea Corner(int fx, int fy, int dirX, int dirY, int w, int h, double? ratio)
    {
        int maxW = dirX > 0 ? ImageWidth - fx : fx, maxH = dirY > 0 ? ImageHeight - fy : fy;
        if (maxW < 1) { dirX = -dirX; maxW = dirX > 0 ? ImageWidth - fx : fx; }
        if (maxH < 1) { dirY = -dirY; maxH = dirY > 0 ? ImageHeight - fy : fy; }
        w = Math.Clamp(w, 1, Math.Max(1, maxW)); h = Math.Clamp(h, 1, Math.Max(1, maxH));
        if (ratio is { } q)
        {
            // The larger of the two proposals decides; the shape then shrinks to fit the image.
            if (w / (double)h > q) h = (int)Math.Round(w / q, MidpointRounding.AwayFromZero); else w = (int)Math.Round(h * q, MidpointRounding.AwayFromZero);
            if (w > maxW) { w = maxW; h = (int)Math.Round(w / q, MidpointRounding.AwayFromZero); }
            if (h > maxH) { h = maxH; w = (int)Math.Round(h * q, MidpointRounding.AwayFromZero); }
            w = Math.Clamp(w, 1, Math.Max(1, maxW)); h = Math.Clamp(h, 1, Math.Max(1, maxH));
        }
        return new(dirX > 0 ? fx : fx - w, dirY > 0 ? fy : fy - h, w, h);
    }

    public bool KeyDown(PaneView view, Keys keys)
    {
        if (!Ready || !HasArea) return false;
        var code = keys & Keys.KeyCode;
        if (code is not (Keys.Left or Keys.Right or Keys.Up or Keys.Down)) return false;
        int step = (keys & Keys.Shift) != 0 ? 10 : 1;
        int dx = code == Keys.Left ? -step : code == Keys.Right ? step : 0, dy = code == Keys.Up ? -step : code == Keys.Down ? step : 0;
        var area = Area;
        if ((keys & Keys.Control) != 0)
        {
            int w = Math.Clamp(area.Width + dx, 1, ImageWidth - area.X), h = Math.Clamp(area.Height + dy, 1, ImageHeight - area.Y);
            if (Ratio is { } q)
            {
                if (dx != 0) h = (int)Math.Round(w / q, MidpointRounding.AwayFromZero); else w = (int)Math.Round(h * q, MidpointRounding.AwayFromZero);
                if (w > ImageWidth - area.X || h > ImageHeight - area.Y || w < 1 || h < 1) return true;
            }
            area = area with { Width = w, Height = h };
        }
        else area = area with { X = Math.Clamp(area.X + dx, 0, ImageWidth - area.Width), Y = Math.Clamp(area.Y + dy, 0, ImageHeight - area.Height) };
        if (area != Area) { Area = area; host.Invalidate(); AreaChanged?.Invoke(area, true); }
        return true;
    }

    public Cursor? CursorAt(PaneView view, Point location) => HitTest(view, location) switch
    {
        Grip.Move => Cursors.SizeAll,
        Grip.Left or Grip.Right => Cursors.SizeWE,
        Grip.Top or Grip.Bottom => Cursors.SizeNS,
        Grip.TopLeft or Grip.BottomRight => Cursors.SizeNWSE,
        Grip.TopRight or Grip.BottomLeft => Cursors.SizeNESW,
        Grip.New => Cursors.Cross,
        _ => null,
    };

    public void Paint(Graphics graphics, PaneView view)
    {
        if (ImageWidth <= 0 || !HasArea) return;
        var image = view.ImageBounds;
        var r = Screen(view, Area);
        var state = graphics.Save();
        graphics.SmoothingMode = SmoothingMode.None;
        // The parts that the crop removes are dimmed.
        using (var outside = new Region(image))
        {
            outside.Exclude(r);
            using var dim = new SolidBrush(Color.FromArgb(150, 0, 0, 0));
            graphics.FillRegion(dim, outside);
        }
        float line = host.LogicalToDeviceUnits(1);
        using (var thirds = new Pen(Color.FromArgb(110, 255, 255, 255), line))
            for (int i = 1; i < 3; i++)
            {
                graphics.DrawLine(thirds, r.Left + r.Width * i / 3, r.Top, r.Left + r.Width * i / 3, r.Bottom);
                graphics.DrawLine(thirds, r.Left, r.Top + r.Height * i / 3, r.Right, r.Top + r.Height * i / 3);
            }
        using (var frame = new Pen(Accent, host.LogicalToDeviceUnits(2)) { DashStyle = ReadOnly ? DashStyle.Dash : DashStyle.Solid })
            graphics.DrawRectangle(frame, r.X, r.Y, r.Width, r.Height);
        if (!ReadOnly)
        {
            float s = Handle;
            using var fill = new SolidBrush(Color.White);
            using var edge = new Pen(Accent, line);
            foreach (var p in new PointF[] { new(r.Left, r.Top), new(r.Right, r.Top), new(r.Left, r.Bottom), new(r.Right, r.Bottom),
                new(r.Left + r.Width / 2, r.Top), new(r.Left + r.Width / 2, r.Bottom), new(r.Left, r.Top + r.Height / 2), new(r.Right, r.Top + r.Height / 2) })
            {
                graphics.FillRectangle(fill, p.X - s / 2, p.Y - s / 2, s, s);
                graphics.DrawRectangle(edge, p.X - s / 2, p.Y - s / 2, s, s);
            }
        }
        string text = $"{Area.Width:N0} × {Area.Height:N0} px";
        var font = host.Font;
        var size = TextRenderer.MeasureText(graphics, text, font);
        var at = new Point((int)Math.Max(view.Pane.X + 4, r.Left), (int)(r.Top - size.Height - 6 >= view.Pane.Y ? r.Top - size.Height - 6 : r.Top + 6));
        var box = new Rectangle(at.X, at.Y, size.Width + 8, size.Height + 2);
        using (var back = new SolidBrush(Color.FromArgb(200, 20, 20, 28))) graphics.FillRectangle(back, box);
        TextRenderer.DrawText(graphics, text, font, box, Color.White, TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPrefix);
        graphics.Restore(state);
    }
}
