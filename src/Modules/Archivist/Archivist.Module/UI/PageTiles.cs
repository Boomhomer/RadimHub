using System.ComponentModel;
using System.Drawing.Drawing2D;
using RadimHub.Archivist;
using RadimHub.Controls;

namespace RadimHub.Modules.Archivist.UI;

/// <summary>One picture among others: a new file, or a stored scan by its path or as data of the catalogue.</summary>
internal sealed record PageTile(string Caption, string? File = null, string Stored = "", string? Embedded = null, string Empty = "bez skenu", string Spoken = "")
{
    public bool HasPicture => File != null || Stored.Length > 0 || Embedded != null;
}

/// <summary>What stays together: the sides of a panel, one page, or one new document with the choice of its type.</summary>
internal sealed record PageGroup(string Title, IReadOnlyList<PageTile> Tiles, string? Choice = null, string? Under = null);

/// <summary>Small pictures of files and pages, loaded only when they are shown and at most two at a time.</summary>
internal sealed class PagePictures : IDisposable
{
    private const int Edge = 320;
    private readonly Dictionary<string, Bitmap?> _made = new(StringComparer.OrdinalIgnoreCase);
    private readonly Queue<(string Path, bool Relative)> _waiting = new();
    private readonly HashSet<string> _asked = new(StringComparer.OrdinalIgnoreCase);
    private CancellationTokenSource _stop = new();
    private int _running;
    private bool _disposed;

    /// <summary>Gives a bitmap of a file (path, whether it is below the media folder, longer side), null when it cannot be shown.</summary>
    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    public Func<string, bool, int, CancellationToken, Task<Bitmap?>>? Load { get; set; }
    /// <summary>The thumbnails of stored pictures (path, embedded data); the bitmap belongs to them.</summary>
    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    public Func<string, string?, (Bitmap? Picture, bool Loading)>? Thumbnail { get; set; }
    public event Action? Ready;

    /// <summary>The picture if it is there; otherwise it is loaded and <see cref="Ready"/> tells.</summary>
    public (Bitmap? Picture, bool Loading) Get(PageTile tile)
    {
        if (tile.File == null && Thumbnail != null) return Thumbnail(tile.Stored, tile.Embedded);
        if (tile.File == null && tile.Stored.Length == 0 || Load == null || _disposed) return (null, false);
        string key = tile.File ?? "\n" + tile.Stored;
        if (_made.TryGetValue(key, out var made)) return (made, false);
        if (_asked.Add(key)) { _waiting.Enqueue((tile.File ?? tile.Stored, tile.File == null)); Next(); }
        return (null, true);
    }

    private async void Next()
    {
        if (_running >= 2 || _waiting.Count == 0 || Load is not { } load) return;
        var (path, relative) = _waiting.Dequeue();
        var token = _stop.Token;
        _running++;
        Bitmap? bitmap = null;
        try { bitmap = await load(path, relative, Edge, token); } catch (Exception) { } // a picture that cannot be read is shown as such
        _running--;
        if (_disposed || token.IsCancellationRequested) bitmap?.Dispose();
        else { _made[relative ? "\n" + path : path] = bitmap; Ready?.Invoke(); }
        if (!_disposed) Next();
    }

    public void Forget()
    {
        _stop.Cancel();
        _stop.Dispose();
        _stop = new();
        _waiting.Clear(); _asked.Clear();
        foreach (var bitmap in _made.Values) bitmap?.Dispose();
        _made.Clear();
    }

    public void Dispose() { if (_disposed) return; Forget(); _disposed = true; }
}

/// <summary>
/// Heritage 1.7.0: pictures in groups, as a strip below the large picture or as a board in a window. It only shows them and says
/// what the user wants; the pages belong to the owner. Everything works by the mouse and by the keyboard.
/// </summary>
internal sealed class PageTiles : Control
{
    private readonly bool _strip;
    private readonly System.Windows.Forms.Timer _drift = new() { Interval = 40 };
    private IReadOnlyList<PageGroup> _items = [];
    private PageTile[] _tiles = [];
    private int[] _groupOf = [];
    private Rectangle[] _groups = [], _frames = [];
    private Rectangle _add;
    private readonly HashSet<int> _checked = [];
    private DialogTheme _look = new(true);
    private int _offset, _extent, _selected = -1, _over = -1, _press = -1, _scrollFrom = -1, _scrollAt;
    private bool _dragging, _dropping, _addHot;
    private double _aspect;
    private Point _pressed;
    private PagePictures? _pictures;

    public PageTiles(string name, string accessible, bool strip)
    {
        Name = name;
        AccessibleName = accessible;
        AccessibleRole = AccessibleRole.List;
        _strip = strip;
        AllowDrop = TabStop = true;
        SetStyle(ControlStyles.Selectable | ControlStyles.ResizeRedraw | ControlStyles.AllPaintingInWmPaint | ControlStyles.UserPaint | ControlStyles.OptimizedDoubleBuffer, true);
        _drift.Tick += (_, _) => Drift();
    }

    /// <summary>The text of the last tile, which adds more; null shows none.</summary>
    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    public string? AddText { get; set; }
    /// <summary>Every group has a tick; the choice of a group opens by a click or F4.</summary>
    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    public bool Ticks { get; set; }
    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    public bool Movable { get; set; } = true;
    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    public PagePictures? Pictures
    {
        get => _pictures;
        set { if (_pictures != null) _pictures.Ready -= Came; _pictures = value; if (value != null) value.Ready += Came; }
    }

    public event Action<int>? Picked;
    public event Action<int, int>? Moved;
    /// <summary>Ctrl with an arrow: the selected one goes one place back or forth.</summary>
    public event Action<int>? StepAsked;
    public event Action<int>? RemoveAsked;
    public event Action<int, Point>? MenuAsked;
    public event Action<int, Rectangle>? ChoiceAsked;
    public event Action? AddAsked;
    public event Action? Ticked;
    /// <summary>Dropped files and the tile under them, or -1.</summary>
    public event Action<string[], int>? FilesOffered;

    internal IReadOnlyList<PageGroup> Items => _items;
    internal int Count => _tiles.Length;
    public int Selected => _selected;
    public int GroupOf(int tile) => tile >= 0 && tile < _groupOf.Length ? _groupOf[tile] : -1;
    public IReadOnlyCollection<int> Checked => _checked;
    internal Rectangle TileBounds(int tile) => At(_frames[tile]);
    internal Rectangle GroupBounds(int group) => At(_groups[group]);
    internal Rectangle AddBounds => _add.IsEmpty ? _add : At(_add);
    internal bool Overflows => _extent > View;
    internal int Offset => _offset;

    public void Show(IReadOnlyList<PageGroup> items, int selected, bool keepTicks = false)
    {
        _items = items;
        _tiles = [.. items.SelectMany(g => g.Tiles)];
        _groupOf = [.. items.SelectMany((g, i) => g.Tiles.Select(_ => i))];
        if (!keepTicks) _checked.Clear(); else _checked.RemoveWhere(g => g >= items.Count);
        if (!_tiles.Any(t => t.HasPicture)) _aspect = 0;
        _selected = _tiles.Length == 0 ? -1 : Math.Clamp(selected, 0, _tiles.Length - 1);
        _over = _press = -1;
        _dragging = false;
        Arrange();
        Reveal();
        Say();
    }

    public void Pick(int tile)
    {
        if (tile < 0 || tile >= _tiles.Length || tile == _selected) return;
        _selected = tile;
        Reveal();
        Say();
        Invalidate();
        Picked?.Invoke(tile);
        if (IsHandleCreated && Focused) AccessibilityNotifyClients(AccessibleEvents.Focus, tile);
    }

    public void Tick(IEnumerable<int> groups) { _checked.Clear(); _checked.UnionWith(groups); Invalidate(); Ticked?.Invoke(); }
    private void Toggle(int group) { if (!_checked.Remove(group)) _checked.Add(group); Invalidate(); Ticked?.Invoke(); }

    private void Say() => AccessibleDescription = _selected < 0 ? "Zatím bez obrázků" : Describe(_selected);
    private string Describe(int tile)
    {
        var t = _tiles[tile];
        var group = _items[_groupOf[tile]];
        return string.Join(", ", new[] { t.Spoken.Length > 0 ? t.Spoken : group.Title, t.Caption, t.HasPicture ? "" : t.Empty, group.Choice ?? "" }.Where(s => s.Length > 0).Distinct());
    }

    private void Came()
    {
        if (IsDisposed) return;
        if (_aspect == 0 && Measured()) { Arrange(); Reveal(); }
        Invalidate();
    }

    // The frames take the shape of the first picture, so a fold of wide views is not shown in tall frames.
    private bool Measured()
    {
        if (_pictures == null || Ticks) return false;
        var first = _tiles.FirstOrDefault(t => t.HasPicture);
        if (first == null || _pictures.Get(first).Picture is not { } picture) return false;
        _aspect = Math.Clamp((double)picture.Width / picture.Height, .62, 1.55);
        return true;
    }

    // ---- Places -------------------------------------------------------------------------------------------------------------

    private int Px(int logical) => LogicalToDeviceUnits(logical);
    private int Line => TextRenderer.MeasureText("Ágj", Font).Height;
    private int BarRoom => Px(10);
    private int View => Math.Max(1, _strip ? ClientSize.Width : ClientSize.Height);
    private Rectangle At(Rectangle r) { r.Offset(_strip ? -_offset : 0, _strip ? 0 : -_offset); return r; }

    protected override void OnSizeChanged(EventArgs e) { base.OnSizeChanged(e); Arrange(); Reveal(); }
    protected override void OnFontChanged(EventArgs e) { base.OnFontChanged(e); Arrange(); }

    private void Arrange()
    {
        if (_aspect == 0) Measured();
        double aspect = _aspect > 0 ? _aspect : .7;
        _groups = new Rectangle[_items.Count];
        _frames = new Rectangle[_tiles.Length];
        _add = Rectangle.Empty;
        int gap = Px(_strip ? 8 : 12), pad = Px(_strip ? 6 : 10), line = Line, tile = 0;
        if (_strip)
        {
            int height = Math.Max(Px(40), ClientSize.Height - BarRoom - 1), x = 1, h = Math.Max(Px(20), height - 2 * pad - line - Px(2)), w = Math.Max(Px(34), (int)(h * aspect));
            for (int g = 0; g < _items.Count; g++)
            {
                int n = _items[g].Tiles.Count, start = x;
                for (int i = 0; i < n; i++) _frames[tile++] = new(start + pad + i * (w + Px(5)), 1 + pad, w, h);
                _groups[g] = new(start, 1, Math.Max(2 * pad + n * w + (n - 1) * Px(5), 0), height - 1);
                x = _groups[g].Right + gap;
            }
            if (AddText != null) { _add = new(x, 1, Math.Max(Px(96), w + 2 * pad), height - 1); x = _add.Right + gap; }
            _extent = x - gap + 1;
        }
        else
        {
            int room = Math.Max(Px(100), ClientSize.Width - BarRoom - Px(4)), wish = Px(Ticks ? 196 : 150);
            int columns = Math.Max(1, (room + gap) / (wish + gap)), width = Math.Min((room - (columns - 1) * gap) / columns, wish * 3 / 2), most = _items.Count == 0 ? 1 : _items.Max(g => g.Tiles.Count);
            int w = width - 2 * pad, h = Ticks ? w * 7 / 10 : (int)Math.Min(w / aspect, Px(most > 1 ? 150 : 190)), title = Ticks ? 0 : line + Px(6), foot = Ticks ? Px(6) + Px(32) : 0;
            int each = h + Px(4) + line, height = pad + title + most * each + (most - 1) * Px(6) + foot + pad;
            for (int g = 0; g < _items.Count; g++)
            {
                var place = new Rectangle(Px(2) + g % columns * (width + gap), Px(2) + g / columns * (height + gap), width, height);
                _groups[g] = place;
                for (int i = 0; i < _items[g].Tiles.Count; i++) _frames[tile++] = new(place.X + pad, place.Y + pad + title + i * (each + Px(6)), w, h);
            }
            _extent = _items.Count == 0 ? 0 : _groups[^1].Bottom + Px(3);
        }
        Scroll(_offset);
        Invalidate();
    }

    private Rectangle TickBox(int group) => new(_groups[group].X + Px(16), _groups[group].Y + Px(16), Px(22), Px(22));
    private Rectangle ChoiceBox(int group) { var g = _groups[group]; return new(g.X + Px(10), g.Bottom - Px(10) - Px(32), g.Width - Px(20), Px(32)); }

    private void Scroll(int offset)
    {
        offset = Math.Clamp(offset, 0, Math.Max(0, _extent - View));
        if (offset == _offset) return;
        _offset = offset;
        Invalidate();
    }

    private void Reveal()
    {
        if (_selected < 0 || _groups.Length == 0) return;
        var frame = _groups[_groupOf[_selected]];
        int from = _strip ? frame.Left : frame.Top, to = _strip ? frame.Right : frame.Bottom;
        if (to - from > View) { var own = _frames[_selected]; (from, to) = _strip ? (own.Left, own.Right) : (own.Top, own.Bottom); }
        if (from < _offset) Scroll(from - Px(2));
        else if (to > _offset + View) Scroll(to - View + Px(2));
    }

    private Rectangle Bar()
    {
        if (!Overflows) return Rectangle.Empty;
        int length = Math.Max(Px(28), (int)((long)View * View / _extent)), at = (int)((long)(View - length) * _offset / Math.Max(1, _extent - View));
        return _strip ? new(at, ClientSize.Height - Px(6), length, Px(5)) : new(ClientSize.Width - Px(6), at, Px(5), length);
    }

    private int TileAt(Point p, bool wholeGroup = false)
    {
        for (int i = 0; i < _frames.Length; i++) if (At(_frames[i]).Contains(p)) return i;
        if (!wholeGroup) return -1;
        for (int i = 0; i < _frames.Length; i++) if (At(_groups[_groupOf[i]]).Contains(p) && (i + 1 == _frames.Length || _groupOf[i + 1] != _groupOf[i])) return i;
        return -1;
    }

    // ---- Mouse and keys -----------------------------------------------------------------------------------------------------

    protected override void OnMouseDown(MouseEventArgs e)
    {
        base.OnMouseDown(e);
        Focus();
        if (e.Button == MouseButtons.Left && Overflows && (_strip ? e.Y >= ClientSize.Height - BarRoom : e.X >= ClientSize.Width - BarRoom))
        {
            var bar = Bar();
            int at = _strip ? e.X : e.Y, start = _strip ? bar.X : bar.Y, length = _strip ? bar.Width : bar.Height;
            if (at < start || at > start + length) { Scroll(_offset + (at < start ? -View : View)); return; }
            (_scrollFrom, _scrollAt) = (at, _offset);
            return;
        }
        if (e.Button == MouseButtons.Left && AddText != null && At(_add).Contains(e.Location)) { AddAsked?.Invoke(); return; }
        int tile = TileAt(e.Location, wholeGroup: true);
        if (tile < 0) return;
        Pick(tile);
        if (e.Button == MouseButtons.Right) { MenuAsked?.Invoke(tile, e.Location); return; }
        if (e.Button != MouseButtons.Left) return;
        if (_items[_groupOf[tile]].Choice != null && At(ChoiceBox(_groupOf[tile])).Contains(e.Location)) { ChoiceAsked?.Invoke(tile, At(ChoiceBox(_groupOf[tile]))); return; }
        if (Ticks) { Toggle(_groupOf[tile]); return; }
        (_press, _pressed) = (tile, e.Location);
    }

    protected override void OnMouseMove(MouseEventArgs e)
    {
        base.OnMouseMove(e);
        if (_scrollFrom >= 0) { Scroll(_scrollAt + (int)((long)((_strip ? e.X : e.Y) - _scrollFrom) * _extent / View)); return; }
        bool hot = AddText != null && At(_add).Contains(e.Location);
        if (hot != _addHot) { _addHot = hot; Invalidate(); }
        Cursor = hot ? Cursors.Hand : _dragging ? Cursors.SizeAll : Cursors.Default;
        if (_press < 0 || !Movable) return;
        var slack = SystemInformation.DragSize;
        if (!_dragging && Math.Abs(e.X - _pressed.X) <= slack.Width && Math.Abs(e.Y - _pressed.Y) <= slack.Height) return;
        _dragging = true;
        _drift.Start();
        Over(TileAt(e.Location, wholeGroup: true));
    }

    private void Over(int tile) { if (_over == tile) return; _over = tile; Invalidate(); }

    // A drag held near an edge moves the strip along.
    private void Drift()
    {
        if (!_dragging) { _drift.Stop(); return; }
        var p = PointToClient(MousePosition);
        int at = _strip ? p.X : p.Y, edge = Px(36);
        if (at < edge) Scroll(_offset - Px(14)); else if (at > View - edge) Scroll(_offset + Px(14));
    }

    protected override void OnMouseUp(MouseEventArgs e)
    {
        base.OnMouseUp(e);
        _scrollFrom = -1;
        int from = _press, to = _over;
        bool moved = _dragging && from >= 0 && to >= 0 && from != to;
        StopDrag();
        if (moved) Moved?.Invoke(from, to);
    }

    private void StopDrag() { _press = _over = -1; _dragging = false; _drift.Stop(); Invalidate(); }
    protected override void OnMouseCaptureChanged(EventArgs e) { base.OnMouseCaptureChanged(e); if (!Capture) { _scrollFrom = -1; if (_dragging) StopDrag(); } }
    protected override void OnMouseLeave(EventArgs e) { base.OnMouseLeave(e); if (_addHot) { _addHot = false; Invalidate(); } }
    protected override void OnMouseWheel(MouseEventArgs e)
    {
        base.OnMouseWheel(e);
        if (!Overflows) return;
        Scroll(_offset - Math.Sign(e.Delta) * Math.Max(Px(60), View / 5));
        if (e is HandledMouseEventArgs handled) handled.Handled = true;
    }

    protected override bool IsInputKey(Keys key) => (key & Keys.KeyCode) is Keys.Left or Keys.Right or Keys.Up or Keys.Down or Keys.Home or Keys.End || key == Keys.Escape && _dragging || base.IsInputKey(key);

    protected override void OnKeyDown(KeyEventArgs e)
    {
        base.OnKeyDown(e);
        bool done = true;
        switch (e.KeyData)
        {
            case Keys.Escape when _dragging: StopDrag(); break;
            case Keys.Left: Pick(_selected - 1); break;
            case Keys.Right when _selected + 1 < _tiles.Length: Pick(_selected + 1); break;
            case Keys.Up or Keys.Down when !_strip: Pick(Beside(e.KeyData == Keys.Down)); break;
            case Keys.Home: Pick(0); break;
            case Keys.End: Pick(_tiles.Length - 1); break;
            case Keys.Control | Keys.Left when Movable && _selected >= 0: StepAsked?.Invoke(-1); break;
            case Keys.Control | Keys.Right when Movable && _selected >= 0: StepAsked?.Invoke(1); break;
            case Keys.Delete when _selected >= 0 && RemoveAsked != null: RemoveAsked(_selected); break;
            case Keys.Space when Ticks && _selected >= 0: Toggle(_groupOf[_selected]); break;
            case Keys.Control | Keys.A when Ticks: Tick(Enumerable.Range(0, _items.Count)); break;
            case Keys.F4 or Keys.Alt | Keys.Down when _selected >= 0 && _items[_groupOf[_selected]].Choice != null: ChoiceAsked?.Invoke(_selected, At(ChoiceBox(_groupOf[_selected]))); break;
            case Keys.Apps or Keys.Shift | Keys.F10 when _selected >= 0 && MenuAsked != null: var frame = TileBounds(_selected); MenuAsked(_selected, new(frame.Left, frame.Bottom)); break;
            case Keys.Insert when AddText != null: AddAsked?.Invoke(); break;
            default: done = false; break;
        }
        if (done) e.Handled = e.SuppressKeyPress = true;
    }

    // The nearest picture in the direction; the sides of a panel are below each other.
    private int Beside(bool down)
    {
        if (_selected < 0) return -1;
        var here = _frames[_selected];
        int best = -1;
        long least = long.MaxValue;
        for (int i = 0; i < _frames.Length; i++)
        {
            int dy = _frames[i].Y - here.Y, dx = _frames[i].X - here.X;
            if (down ? dy <= 0 : dy >= 0) continue;
            long far = Math.Abs(dy) * 1000L + Math.Abs(dx);
            if (far < least) (least, best) = (far, i);
        }
        return best;
    }

    protected override void OnGotFocus(EventArgs e) { base.OnGotFocus(e); Invalidate(); }
    protected override void OnLostFocus(EventArgs e) { base.OnLostFocus(e); Invalidate(); }
    protected override void OnEnabledChanged(EventArgs e) { base.OnEnabledChanged(e); Invalidate(); }

    // ---- Files from Explorer --------------------------------------------------------------------------------------------------

    /// <summary>The supported images among dropped files.</summary>
    internal static string[] Images(IDataObject? data) => data?.GetData(DataFormats.FileDrop) is string[] files ? [.. files.Where(f => ArchivistImageService.IsSupportedExtension(f) && File.Exists(f))] : [];

    protected override void OnDragEnter(DragEventArgs e) { base.OnDragEnter(e); Drag(e); }
    protected override void OnDragOver(DragEventArgs e) { base.OnDragOver(e); Drag(e); }
    private void Drag(DragEventArgs e)
    {
        int count = Enabled && FilesOffered != null ? Images(e.Data).Length : 0;
        e.Effect = count > 0 ? DragDropEffects.Copy : DragDropEffects.None;
        int over = count == 1 ? TileAt(PointToClient(new(e.X, e.Y))) : -1;
        if (_dropping == count > 0 && over == _over) return;
        (_dropping, _over) = (count > 0, over);
        Invalidate();
    }
    protected override void OnDragLeave(EventArgs e) { base.OnDragLeave(e); _dropping = false; _over = -1; Invalidate(); }
    protected override void OnDragDrop(DragEventArgs e)
    {
        base.OnDragDrop(e);
        _dropping = false;
        _over = -1;
        Invalidate();
        if (!Enabled || Images(e.Data) is not { Length: > 0 } files) return;
        int tile = files.Length == 1 ? TileAt(PointToClient(new(e.X, e.Y))) : -1;
        FileDrop.Then(this, () => FilesOffered?.Invoke(files, tile));
    }

    /// <summary>The same steps as a drop from Explorer, for a test.</summary>
    internal void SimulateDrop(IDataObject data, Point at)
    {
        at = PointToScreen(at);
        OnDragEnter(new DragEventArgs(data, 1, at.X, at.Y, DragDropEffects.Copy, DragDropEffects.None));
        OnDragDrop(new DragEventArgs(data, 1, at.X, at.Y, DragDropEffects.Copy, DragDropEffects.Copy));
        Application.DoEvents();
    }

    // ---- Look -------------------------------------------------------------------------------------------------------------------

    public void ApplyTheme(DialogTheme look, Color surface) { _look = look; BackColor = surface; ForeColor = look.Tokens.Text; Invalidate(); }

    protected override void OnPaint(PaintEventArgs e)
    {
        var g = e.Graphics;
        var tokens = _look.Tokens;
        bool contrast = SystemInformation.HighContrast;
        Color text = contrast ? Enabled ? SystemColors.WindowText : SystemColors.GrayText : tokens.Text, muted = contrast ? text : tokens.Muted, accent = contrast ? SystemColors.Highlight : _look.Accent, edge = contrast ? text : tokens.Border;
        g.SmoothingMode = SmoothingMode.AntiAlias;
        const TextFormatFlags Centre = TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis | TextFormatFlags.NoPrefix | TextFormatFlags.SingleLine;
        int line = Line, pad = Px(_strip ? 6 : 10), tile = 0;
        using var strong = new Font(Font, FontStyle.Bold);
        for (int i = 0; i < _items.Count; i++)
        {
            var group = _items[i];
            var place = At(_groups[i]);
            int first = tile;
            tile += group.Tiles.Count;
            if (!ClientRectangle.IntersectsWith(place)) continue;
            bool own = _selected >= first && _selected < tile, ticked = _checked.Contains(i);
            using (var shape = GalleryView.Round(place, Px(6)))
            {
                using (var fill = new SolidBrush(contrast ? SystemColors.Window : tokens.Canvas)) g.FillPath(fill, shape);
                using var pen = new Pen(ticked || Ticks && own && Focused ? accent : edge, ticked ? Px(2) : 1);
                g.DrawPath(pen, shape);
            }
            if (!Ticks)
            {
                var name = _strip ? new Rectangle(place.X + 2, place.Bottom - pad - line, place.Width - 4, line + Px(2)) : new Rectangle(place.X + pad, place.Y + pad - Px(2), place.Width - 2 * pad, line + Px(2));
                TextRenderer.DrawText(g, group.Title, own ? strong : Font, name, own ? contrast ? text : _look.Ink : text, Centre);
            }
            for (int t = first; t < tile; t++) Draw(t, At(_frames[t]));
            if (Ticks)
            {
                var box = At(TickBox(i));
                using (var shape = GalleryView.Round(box, Px(4)))
                {
                    using (var fill = new SolidBrush(ticked ? accent : Color.FromArgb(220, contrast ? SystemColors.Window : tokens.Panel))) g.FillPath(fill, shape);
                    using var pen = new Pen(ticked ? accent : muted, 1);
                    g.DrawPath(pen, shape);
                }
                if (ticked)
                    using (var pen = new Pen(contrast ? SystemColors.HighlightText : _look.OnAccent, Px(2)))
                        g.DrawLines(pen, [new PointF(box.X + box.Width * .25f, box.Y + box.Height * .52f), new PointF(box.X + box.Width * .43f, box.Y + box.Height * .7f), new PointF(box.X + box.Width * .76f, box.Y + box.Height * .32f)]);
            }
            if (group.Choice is { } choice)
            {
                var box = At(ChoiceBox(i));
                using (var shape = GalleryView.Round(box, Px(5)))
                {
                    using (var fill = new SolidBrush(contrast ? SystemColors.Window : tokens.Raised)) g.FillPath(fill, shape);
                    using var pen = new Pen(edge);
                    g.DrawPath(pen, shape);
                }
                TextRenderer.DrawText(g, choice, Font, new Rectangle(box.X + Px(8), box.Y, box.Width - Px(32), box.Height), text, TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis | TextFormatFlags.NoPrefix | TextFormatFlags.SingleLine);
                using var arrow = new Pen(muted, Math.Max(1.5f, Px(3) / 2f));
                float x = box.Right - Px(17), y = box.Y + box.Height / 2f, s = Px(4);
                g.DrawLines(arrow, [new PointF(x - s, y - s / 2), new PointF(x, y + s / 2), new PointF(x + s, y - s / 2)]);
            }
        }
        if (AddText is { } add && At(_add) is var last && ClientRectangle.IntersectsWith(last))
        {
            bool hot = _addHot || _dropping && _over < 0;
            using (var shape = GalleryView.Round(last, Px(6)))
            {
                if (hot) using (var fill = new SolidBrush(GalleryView.Mix(BackColor, accent, 18))) g.FillPath(fill, shape);
                using var pen = new Pen(hot ? accent : muted) { DashStyle = DashStyle.Dash };
                g.DrawPath(pen, shape);
            }
            int size = Px(7), cx = last.X + last.Width / 2, rows = TextRenderer.MeasureText(g, add, Font, new(last.Width - Px(8), int.MaxValue), TextFormatFlags.WordBreak | TextFormatFlags.NoPrefix).Height, top = last.Y + Math.Max(Px(4), (last.Height - 2 * size - Px(8) - rows) / 2);
            using (var pen = new Pen(text, Px(2))) { g.DrawLine(pen, cx - size, top + size, cx + size, top + size); g.DrawLine(pen, cx, top, cx, top + 2 * size); }
            TextRenderer.DrawText(g, add, Font, new Rectangle(last.X + Px(4), top + 2 * size + Px(8), last.Width - Px(8), rows + Px(2)), text, TextFormatFlags.HorizontalCenter | TextFormatFlags.WordBreak | TextFormatFlags.NoPrefix);
        }
        if (Bar() is { IsEmpty: false } bar)
            using (var fill = new SolidBrush(contrast ? text : GalleryView.Mix(tokens.Border, tokens.Muted, 50)))
            using (var shape = GalleryView.Round(bar, Px(2))) g.FillPath(fill, shape);
        if (!Enabled && !contrast) using (var veil = new SolidBrush(Color.FromArgb(120, BackColor))) g.FillRectangle(veil, ClientRectangle);

        void Draw(int t, Rectangle frame)
        {
            var item = _tiles[t];
            bool selected = t == _selected && !Ticks, target = t == _over;
            var (picture, loading) = item.HasPicture && _pictures != null ? _pictures.Get(item) : (null, false);
            if (picture != null)
            {
                if (Ticks) using (var fill = new SolidBrush(contrast ? SystemColors.Window : GalleryView.Mix(tokens.Canvas, Color.Black, _look.Dark ? 40 : 6))) g.FillRectangle(fill, frame);
                RecordImageStrip.DrawAspectFit(g, picture, frame);
            }
            else
            {
                using (var pen = new Pen(muted) { DashStyle = DashStyle.Dash }) g.DrawRectangle(pen, frame);
                string state = loading ? "…" : item.HasPicture ? "nelze zobrazit" : item.Empty;
                TextRenderer.DrawText(g, state, Font, Rectangle.Inflate(frame, -Px(2), -Px(2)), muted, TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.WordBreak | TextFormatFlags.NoPrefix);
            }
            if (selected || target)
                using (var pen = new Pen(accent, Px(selected && Focused || target ? 3 : 2)) { DashStyle = target && !_dragging ? DashStyle.Dash : DashStyle.Solid })
                using (var shape = GalleryView.Round(Rectangle.Inflate(frame, Px(2), Px(2)), Px(4))) g.DrawPath(pen, shape);
            if (_dragging && t == _press) using (var veil = new SolidBrush(Color.FromArgb(130, BackColor))) g.FillRectangle(veil, frame);
            if (!_strip) TextRenderer.DrawText(g, item.Caption, Font, new Rectangle(frame.X - Px(4), frame.Bottom + Px(3), frame.Width + Px(8), line), muted, Ticks ? Centre & ~TextFormatFlags.HorizontalCenter : Centre);
        }
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing) { _drift.Dispose(); Pictures = null; }
        base.Dispose(disposing);
    }

    protected override AccessibleObject CreateAccessibilityInstance() => new TilesAccessible(this);

    private sealed class TilesAccessible(PageTiles owner) : ControlAccessibleObject(owner)
    {
        public override int GetChildCount() => owner._tiles.Length;
        public override AccessibleObject? GetChild(int index) => index >= 0 && index < owner._tiles.Length ? new TileAccessible(owner, index) : null;
        public override AccessibleObject? GetFocused() => owner.Focused ? GetChild(owner._selected) ?? this : base.GetFocused();
        public override AccessibleObject? HitTest(int x, int y) => GetChild(owner.TileAt(owner.PointToClient(new(x, y)), wholeGroup: true)) ?? base.HitTest(x, y);
    }

    private sealed class TileAccessible(PageTiles owner, int index) : AccessibleObject
    {
        private bool Live => index < owner._tiles.Length;
        public override string? Name { get => Live ? owner.Describe(index) : null; set { } }
        public override AccessibleRole Role => AccessibleRole.ListItem;
        public override AccessibleObject Parent => owner.AccessibilityObject;
        public override Rectangle Bounds => Live ? owner.RectangleToScreen(owner.TileBounds(index)) : Rectangle.Empty;
        public override AccessibleStates State => !Live ? AccessibleStates.Unavailable : AccessibleStates.Selectable | AccessibleStates.Focusable
            | (index == owner._selected ? AccessibleStates.Selected | (owner.Focused ? AccessibleStates.Focused : 0) : 0) | (owner.Ticks && owner._checked.Contains(owner._groupOf[index]) ? AccessibleStates.Checked : 0);
        public override string DefaultAction => "Vybrat";
        public override void DoDefaultAction() { if (Live) owner.Pick(index); }
        public override void Select(AccessibleSelection flags) { if (Live) { if ((flags & AccessibleSelection.TakeFocus) != 0) owner.Focus(); owner.Pick(index); } }
    }
}
