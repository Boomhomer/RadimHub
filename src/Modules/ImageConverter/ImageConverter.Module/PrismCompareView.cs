using System.Drawing.Drawing2D;
using System.Drawing.Imaging;

namespace RadimHub.Modules.ImageConverter;

/// <summary>What the comparison view shows (IC-E, RH-023).</summary>
internal enum CompareMode { Original, Result, SideBySide, Split }

/// <summary>
/// One displayed image: a bounded display bitmap of an image of <see cref="Width"/> × <see cref="Height"/> real pixels. A
/// reduced bitmap is stretched to the real size; every coordinate of the view is in real pixels of the image.
/// </summary>
internal sealed class CompareLayer(Bitmap bitmap, int width, int height) : IDisposable
{
    internal Bitmap Bitmap { get; } = bitmap;
    internal int Width { get; } = width;
    internal int Height { get; } = height;
    internal bool Reduced => Bitmap.Width != Width || Bitmap.Height != Height;
    public void Dispose() => Bitmap.Dispose();
}

/// <summary>
/// View transform of one pane in real image pixels: <see cref="Scale"/> screen pixels per image pixel and the image point
/// shown in the pane centre. Screen pixels are device pixels of the control, so a scale of 1 is 1:1 at any DPI.
/// </summary>
internal readonly record struct PaneView(RectangleF Pane, int Width, int Height, float Scale, PointF Center)
{
    internal PointF ToScreen(PointF image) => new(Pane.X + Pane.Width / 2 + (image.X - Center.X) * Scale, Pane.Y + Pane.Height / 2 + (image.Y - Center.Y) * Scale);
    internal PointF ToImage(PointF screen) => new(Center.X + (screen.X - Pane.X - Pane.Width / 2) / Scale, Center.Y + (screen.Y - Pane.Y - Pane.Height / 2) / Scale);
    internal RectangleF ImageBounds
    {
        get { var a = ToScreen(new(0, 0)); return new(a.X, a.Y, Width * Scale, Height * Scale); }
    }
    internal static float FitScale(RectangleF pane, int width, int height) =>
        width <= 0 || height <= 0 || pane.Width <= 0 || pane.Height <= 0 ? 1 : Math.Min(pane.Width / width, pane.Height / height);
}

/// <summary>Something drawn over and interacting with the image of a single pane (the crop editor, IC-E2).</summary>
internal interface ICompareOverlay
{
    void Paint(Graphics graphics, PaneView view);
    /// <summary>Returns true when the overlay takes the gesture; the view then neither pans nor zooms with it.</summary>
    bool MouseDown(PaneView view, MouseEventArgs e);
    void MouseMove(PaneView view, MouseEventArgs e);
    void MouseUp(PaneView view, MouseEventArgs e);
    Cursor? CursorAt(PaneView view, Point location);
    bool KeyDown(PaneView view, Keys keys);
}

/// <summary>
/// The comparison of an original and a result (IC-E, RH-023): single images, side by side, or one frame split by a movable
/// divider. Zoom is relative to the fit of each pane and follows the cursor; 1:1 shows real image pixels on device pixels.
/// <para>
/// Side by side, both panes zoom by the same factor and show the same relative position (fraction of width and height), so
/// a resized result stays aligned with its original; 1:1 sets each pane to its own real pixels. The divider needs the same
/// aspect ratio (within 1 %, e.g. a pure resize): both images then fill the frame of the result and the original is scaled
/// uniformly to it. With different aspect ratios (crop, canvas, borders) an overlay would distort or misalign the images, so
/// the view refuses the divider and stays side by side.
/// </para>
/// </summary>
internal sealed class PrismCompareView : Control
{
    private CompareLayer? _original, _result;
    private CompareMode _mode = CompareMode.Original;
    // Zoom per pane relative to its fit (1 = fit) and the shared relative centre; null zoom means "fit".
    private float? _relative;
    private bool _actual;
    private PointF _focus = new(.5f, .5f);
    private float _divider = .5f;
    private Point? _drag;
    private PointF _dragFocus;
    private bool _dividerDrag;
    private ICompareOverlay? _overlay;
    private RectangleF _waiting;
    internal const float MaxScale = 32, MinRelative = .1f;

    internal PrismCompareView()
    {
        SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.UserPaint | ControlStyles.ResizeRedraw | ControlStyles.Selectable, true);
        TabStop = true; AccessibleRole = AccessibleRole.Graphic; AccessibleName = "Náhled a porovnání obrázku";
        AccessibleDescription = "Kolečko myši přibližuje ke kurzoru, tažení posouvá, dvojklik přizpůsobí. Klávesy: + a − zoom, 0 přizpůsobit, 1 skutečné pixely, " +
            "šipky posun, Shift+šipky dělicí čára.";
    }

    internal event EventHandler? ViewChanged;
    [System.ComponentModel.DesignerSerializationVisibility(System.ComponentModel.DesignerSerializationVisibility.Hidden)]
    internal string Message { get; set; } = "Vyberte obrázek v seznamu";
    [System.ComponentModel.DesignerSerializationVisibility(System.ComponentModel.DesignerSerializationVisibility.Hidden)]
    internal string? ResultMessage { get; set; }
    [System.ComponentModel.DesignerSerializationVisibility(System.ComponentModel.DesignerSerializationVisibility.Hidden)]
    internal string OriginalLabel { get; set; } = "Originál";
    [System.ComponentModel.DesignerSerializationVisibility(System.ComponentModel.DesignerSerializationVisibility.Hidden)]
    internal string ResultLabel { get; set; } = "Výsledek";
    [System.ComponentModel.DesignerSerializationVisibility(System.ComponentModel.DesignerSerializationVisibility.Hidden)]
    internal Color Accent { get; set; } = Color.SteelBlue;
    internal CompareLayer? Original => _original;
    internal CompareLayer? Result => _result;
    internal CompareMode Mode => _mode;
    internal float Divider => _divider;
    internal bool IsFit => _relative is null && !_actual;
    internal bool IsActual => _actual;

    /// <summary>True when the divider can compare the two images without distortion.</summary>
    internal bool CanSplit => _original is { } a && _result is { } b &&
        Math.Abs(a.Width / (double)a.Height / (b.Width / (double)b.Height) - 1) <= .01;

    /// <summary>The effective mode: the divider falls back to side by side when it cannot compare the images.</summary>
    internal CompareMode EffectiveMode => _mode == CompareMode.Split && !CanSplit ? CompareMode.SideBySide : _mode;

    [System.ComponentModel.DesignerSerializationVisibility(System.ComponentModel.DesignerSerializationVisibility.Hidden)]
    internal ICompareOverlay? Overlay
    {
        get => _overlay;
        set { _overlay = value; Invalidate(); }
    }

    internal void SetOriginal(CompareLayer? layer) { var old = _original; _original = layer; if (!ReferenceEquals(old, layer)) old?.Dispose(); Changed(); }
    internal void SetResult(CompareLayer? layer) { var old = _result; _result = layer; if (!ReferenceEquals(old, layer)) old?.Dispose(); Changed(); }

    internal void SetMode(CompareMode mode) { if (_mode == mode) return; _mode = mode; Changed(); }
    internal void SetDivider(float value) { _divider = Math.Clamp(value, 0, 1); Changed(); }

    internal void Fit() { _relative = null; _actual = false; _focus = new(.5f, .5f); Changed(); }

    /// <summary>Real pixels on device pixels in every pane.</summary>
    internal void ActualSize() { _relative = null; _actual = true; Changed(); }

    /// <summary>Multiplies the zoom, keeping the image point under <paramref name="anchor"/> (screen) in place.</summary>
    internal void ZoomBy(float factor, Point? anchor = null)
    {
        var panes = Panes();
        if (panes.Count == 0) return;
        var reference = anchor is { } at ? panes.FirstOrDefault(p => p.View.Pane.Contains(at)) : panes[0];
        reference ??= panes[0];
        var view = reference.View;
        var point = anchor ?? new Point((int)(view.Pane.X + view.Pane.Width / 2), (int)(view.Pane.Y + view.Pane.Height / 2));
        var image = view.ToImage(point);
        float fit = PaneView.FitScale(view.Pane, view.Width, view.Height);
        float current = view.Scale / fit;
        float next = Math.Clamp(current * factor, MinRelative, Math.Max(MinRelative, MaxScale / fit));
        _relative = next; _actual = false;
        // Keep the anchored image point under the cursor: centre = point - offset / new scale.
        float scale = fit * next;
        var center = new PointF(image.X - (point.X - view.Pane.X - view.Pane.Width / 2) / scale, image.Y - (point.Y - view.Pane.Y - view.Pane.Height / 2) / scale);
        _focus = new(center.X / view.Width, center.Y / view.Height);
        Clamp(); Changed();
    }

    /// <summary>Moves the view by screen pixels of the reference pane.</summary>
    internal void PanBy(float dx, float dy)
    {
        var panes = Panes();
        if (panes.Count == 0) return;
        var view = panes[0].View;
        _focus = new(_focus.X - dx / view.Scale / view.Width, _focus.Y - dy / view.Scale / view.Height);
        if (_relative is null && !_actual) _relative = 1;
        Clamp(); Changed();
    }

    /// <summary>Current zoom of the first pane in percent of real pixels.</summary>
    internal float ZoomPercent => Panes() is { Count: > 0 } panes ? panes[0].View.Scale * 100 : 100;

    private void Clamp() => _focus = new(Math.Clamp(_focus.X, 0, 1), Math.Clamp(_focus.Y, 0, 1));

    private void Changed() { Invalidate(); ViewChanged?.Invoke(this, EventArgs.Empty); }

    internal sealed record Pane(PaneView View, CompareLayer Layer, string Label);

    /// <summary>The panes of the effective mode and their transforms.</summary>
    internal List<Pane> Panes()
    {
        var panes = new List<Pane>();
        var area = (RectangleF)ClientRectangle;
        _waiting = RectangleF.Empty;
        if (area.Width < 4 || area.Height < 4) return panes;
        int gap = LogicalToDeviceUnits(6);
        void Add(RectangleF pane, CompareLayer? layer, string label)
        {
            if (layer is null) return;
            panes.Add(new(Transform(pane, layer.Width, layer.Height), layer, label));
        }
        switch (EffectiveMode)
        {
            case CompareMode.Original: Add(area, _original, OriginalLabel); break;
            case CompareMode.Result: Add(area, _result ?? null, ResultLabel); break;
            case CompareMode.Split:
                // One frame: the geometry of the result; the original is drawn into the same image rectangle.
                Add(area, _result, ResultLabel);
                break;
            default:
                bool across = area.Width >= area.Height;
                var first = across ? new RectangleF(area.X, area.Y, (area.Width - gap) / 2, area.Height) : new RectangleF(area.X, area.Y, area.Width, (area.Height - gap) / 2);
                var second = across ? new RectangleF(first.Right + gap, area.Y, area.Width - first.Width - gap, area.Height)
                    : new RectangleF(area.X, first.Bottom + gap, area.Width, area.Height - first.Height - gap);
                Add(first, _original, OriginalLabel);
                Add(second, _result, ResultLabel);
                if (_result is null) _waiting = second;
                break;
        }
        return panes;
    }

    private PaneView Transform(RectangleF pane, int width, int height)
    {
        float fit = PaneView.FitScale(pane, width, height);
        float scale = _actual ? 1 : fit * (_relative ?? 1);
        var center = _relative is null && !_actual ? new PointF(width / 2f, height / 2f) : new PointF(_focus.X * width, _focus.Y * height);
        scale = Math.Min(scale, MaxScale);
        // The image starts on a whole device pixel: drawing (rounded rectangle) and the coordinates of an overlay agree.
        var origin = new PaneView(pane, width, height, scale, center).ToScreen(new(0, 0));
        center = new(center.X + (origin.X - MathF.Round(origin.X)) / scale, center.Y + (origin.Y - MathF.Round(origin.Y)) / scale);
        return new(pane, width, height, scale, center);
    }

    private RectangleF DividerBounds(PaneView view)
    {
        var image = view.ImageBounds;
        float x = image.X + image.Width * _divider;
        return new(x - LogicalToDeviceUnits(5), Math.Max(view.Pane.Y, image.Y), LogicalToDeviceUnits(10), Math.Min(view.Pane.Bottom, image.Bottom) - Math.Max(view.Pane.Y, image.Y));
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        base.OnPaint(e);
        var g = e.Graphics;
        g.Clear(BackColor);
        var panes = Panes();
        if (panes.Count == 0)
        {
            string text = _mode == CompareMode.Result && _result is null ? ResultMessage ?? Message : Message;
            TextRenderer.DrawText(g, text, Font, Rectangle.Inflate(ClientRectangle, -12, -12), ForeColor,
                TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.WordBreak);
            return;
        }
        foreach (var pane in panes)
        {
            var view = pane.View;
            var clip = g.Clip; g.SetClip(view.Pane);
            var bounds = view.ImageBounds;
            Checker(g, RectangleF.Intersect(bounds, view.Pane));
            if (EffectiveMode == CompareMode.Split && _original is { } original)
            {
                float x = bounds.X + bounds.Width * _divider;
                g.SetClip(RectangleF.Intersect(view.Pane, new RectangleF(bounds.X, bounds.Y, x - bounds.X, bounds.Height)));
                Draw(g, original, bounds, view.Scale * original.Width / Math.Max(1, view.Width));
                g.SetClip(RectangleF.Intersect(view.Pane, new RectangleF(x, bounds.Y, bounds.Right - x, bounds.Height)));
                Draw(g, pane.Layer, bounds, view.Scale);
                g.SetClip(view.Pane);
                var line = DividerBounds(view);
                using var pen = new Pen(Accent, LogicalToDeviceUnits(2));
                g.DrawLine(pen, x, line.Top, x, line.Bottom);
                float knob = LogicalToDeviceUnits(14);
                using var brush = new SolidBrush(Accent);
                g.FillEllipse(brush, x - knob / 2, line.Top + line.Height / 2 - knob / 2, knob, knob);
                Label(g, OriginalLabel, new PointF(Math.Max(view.Pane.X, bounds.X) + 6, view.Pane.Y + 6), false);
                Label(g, ResultLabel, new PointF(Math.Min(view.Pane.Right, bounds.Right) - 6, view.Pane.Y + 6), true);
            }
            else
            {
                Draw(g, pane.Layer, bounds, view.Scale);
                if (EffectiveMode == CompareMode.SideBySide) Label(g, pane.Label, new PointF(view.Pane.X + 6, view.Pane.Y + 6), false);
            }
            if (_overlay is not null && panes.Count == 1) _overlay.Paint(g, view);
            g.Clip = clip;
        }
        if (!_waiting.IsEmpty && (ResultMessage ?? Message) is { } waiting)
            TextRenderer.DrawText(g, waiting, Font, Rectangle.Inflate(Rectangle.Round(_waiting), -12, -12), ForeColor,
                TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.WordBreak);
        if (Focused)
        {
            using var focus = new Pen(Accent, LogicalToDeviceUnits(2)) { DashStyle = DashStyle.Dot };
            g.DrawRectangle(focus, 1, 1, Width - 3, Height - 3);
        }
    }

    /// <summary>Nearest neighbour from 1:1 up keeps real pixels visible; reductions use high-quality filtering.</summary>
    private static void Draw(Graphics g, CompareLayer layer, RectangleF bounds, float scale)
    {
        float bitmapScale = scale * layer.Width / layer.Bitmap.Width;
        g.InterpolationMode = bitmapScale >= 1 ? InterpolationMode.NearestNeighbor : InterpolationMode.HighQualityBilinear;
        g.PixelOffsetMode = PixelOffsetMode.Half;
        using var attributes = new ImageAttributes();
        attributes.SetWrapMode(WrapMode.TileFlipXY);
        var dest = Rectangle.Round(bounds);
        g.DrawImage(layer.Bitmap, dest, 0, 0, layer.Bitmap.Width, layer.Bitmap.Height, GraphicsUnit.Pixel, attributes);
    }

    private void Checker(Graphics g, RectangleF area)
    {
        if (area.Width <= 0 || area.Height <= 0) return;
        int tile = Math.Max(6, LogicalToDeviceUnits(10));
        using var light = new SolidBrush(Color.FromArgb(28, ForeColor));
        var state = g.Save();
        g.SetClip(area, CombineMode.Intersect);
        for (int y = (int)area.Top; y < area.Bottom; y += tile)
        for (int x = (int)area.Left; x < area.Right; x += tile)
            if (((x - (int)area.Left) / tile + (y - (int)area.Top) / tile) % 2 == 0) g.FillRectangle(light, x, y, tile, tile);
        g.Restore(state);
    }

    private void Label(Graphics g, string text, PointF at, bool right)
    {
        var size = TextRenderer.MeasureText(g, text, Font);
        var box = new Rectangle((int)(right ? at.X - size.Width - 8 : at.X), (int)at.Y, size.Width + 8, size.Height + 2);
        using var back = new SolidBrush(Color.FromArgb(190, BackColor));
        g.FillRectangle(back, box);
        TextRenderer.DrawText(g, text, Font, box, ForeColor, TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPrefix);
    }

    protected override void OnMouseWheel(MouseEventArgs e)
    {
        base.OnMouseWheel(e);
        if (e.Delta != 0) ZoomBy(MathF.Pow(1.2f, e.Delta / 120f), e.Location);
    }

    protected override void OnMouseDoubleClick(MouseEventArgs e)
    {
        base.OnMouseDoubleClick(e);
        if (_overlay is null && e.Button == MouseButtons.Left) Fit();
    }

    protected override void OnMouseDown(MouseEventArgs e)
    {
        base.OnMouseDown(e);
        Focus();
        var panes = Panes();
        if (panes.Count == 0) return;
        if (_overlay is not null && panes.Count == 1 && e.Button == MouseButtons.Left && _overlay.MouseDown(panes[0].View, e)) return;
        if (EffectiveMode == CompareMode.Split && e.Button == MouseButtons.Left && DividerBounds(panes[0].View).Contains(e.Location))
        { _dividerDrag = true; Capture = true; return; }
        if (e.Button is MouseButtons.Left or MouseButtons.Middle) { _drag = e.Location; _dragFocus = _focus; Capture = true; }
    }

    protected override void OnMouseMove(MouseEventArgs e)
    {
        base.OnMouseMove(e);
        var panes = Panes();
        if (panes.Count == 0) { Cursor = Cursors.Default; return; }
        var view = panes[0].View;
        if (_dividerDrag)
        {
            var image = view.ImageBounds;
            if (image.Width > 0) SetDivider((e.X - image.X) / image.Width);
            return;
        }
        if (_drag is { } start)
        {
            if (_relative is null && !_actual) _relative = 1;
            var reference = panes[0].View;
            _focus = new(_dragFocus.X - (e.X - start.X) / reference.Scale / reference.Width, _dragFocus.Y - (e.Y - start.Y) / reference.Scale / reference.Height);
            Clamp(); Changed();
            return;
        }
        if (_overlay is not null && panes.Count == 1)
        {
            _overlay.MouseMove(view, e);
            Cursor = _overlay.CursorAt(view, e.Location) ?? Cursors.Default;
            return;
        }
        Cursor = EffectiveMode == CompareMode.Split && DividerBounds(view).Contains(e.Location) ? Cursors.SizeWE : Cursors.Default;
    }

    protected override void OnMouseUp(MouseEventArgs e)
    {
        base.OnMouseUp(e);
        var panes = Panes();
        if (_overlay is not null && panes.Count == 1 && _drag is null && !_dividerDrag) _overlay.MouseUp(panes[0].View, e);
        _drag = null; _dividerDrag = false; Capture = false;
    }

    protected override bool IsInputKey(Keys keyData) => (keyData & Keys.KeyCode) is Keys.Left or Keys.Right or Keys.Up or Keys.Down || base.IsInputKey(keyData);

    protected override void OnKeyDown(KeyEventArgs e)
    {
        base.OnKeyDown(e);
        var panes = Panes();
        if (_overlay is not null && panes.Count == 1 && _overlay.KeyDown(panes[0].View, e.KeyData)) { e.Handled = true; return; }
        float step = LogicalToDeviceUnits(40);
        switch (e.KeyCode)
        {
            case Keys.Add or Keys.Oemplus: ZoomBy(1.25f); break;
            case Keys.Subtract or Keys.OemMinus: ZoomBy(.8f); break;
            case Keys.D0 or Keys.NumPad0: Fit(); break;
            case Keys.D1 or Keys.NumPad1: ActualSize(); break;
            case Keys.Left when e.Shift && EffectiveMode == CompareMode.Split: SetDivider(_divider - .02f); break;
            case Keys.Right when e.Shift && EffectiveMode == CompareMode.Split: SetDivider(_divider + .02f); break;
            case Keys.Left: PanBy(step, 0); break;
            case Keys.Right: PanBy(-step, 0); break;
            case Keys.Up: PanBy(0, step); break;
            case Keys.Down: PanBy(0, -step); break;
            default: return;
        }
        e.Handled = true;
    }

    protected override void OnGotFocus(EventArgs e) { base.OnGotFocus(e); Invalidate(); }
    protected override void OnLostFocus(EventArgs e) { base.OnLostFocus(e); Invalidate(); }

    protected override void Dispose(bool disposing)
    {
        if (disposing) { _original?.Dispose(); _original = null; _result?.Dispose(); _result = null; }
        base.Dispose(disposing);
    }
}
