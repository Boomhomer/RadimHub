using System.Drawing.Drawing2D;
using RadimHub.Archivist;
using RadimHub.Controls;

namespace RadimHub.Modules.Archivist.UI;

/// <summary>
/// HER-14-03/04: virtualized owner-drawn horizontal filmstrip for multi-page documents and accordion folds.
/// Renders only visible items using <see cref="ThumbnailManager"/> LRU — handles 100–300+ pages without creating child Controls.
/// </summary>
internal sealed class PageFilmstripView : Control
{
    private const int TileW = 104, TileH = 128, Gap = 8, Pad = 8;
    private readonly List<DocumentPageView> _pages = [];
    private readonly HashSet<PageRef> _selected = [];
    private ThumbnailManager? _thumbs;
    private DialogTheme _look = new(true);
    private string _catalogName = "";
    private string? _mediaFolder;
    private int _current = -1, _hot = -1;
    private int _scrollX;
    private int _dragStart = -1;
    private Point _dragOrigin;
    private bool _draggingExternal;

    public PageFilmstripView()
    {
        Name = "ArchivistPageFilmstrip";
        AccessibleName = "Pás stran dokumentu";
        DoubleBuffered = true;
        AllowDrop = true;
        Height = 148;
        SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.UserPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw | ControlStyles.Selectable, true);
    }

    public event Action<int>? CurrentChanged;
    public event Action<int, int>? PageReordered;
    public event Action<string[]>? ExternalFilesDropped;
    public event Action<int>? PageActivated;

    public IReadOnlyList<DocumentPageView> Pages => _pages;
    public int CurrentIndex => _current;
    public DocumentPageView? CurrentPage => _current >= 0 && _current < _pages.Count ? _pages[_current] : null;
    public IReadOnlyCollection<PageRef> SelectedRefs => _selected;
    [System.ComponentModel.DesignerSerializationVisibility(System.ComponentModel.DesignerSerializationVisibility.Hidden)]
    public bool AllowReorder { get; set; }

    public void Attach(ThumbnailManager? thumbs)
    {
        _thumbs = thumbs;
        if (_thumbs != null) _thumbs.Ready += _ => { if (Visible && !IsDisposed) Invalidate(); };
    }

    public void ApplyTheme(DialogTheme look)
    {
        _look = look;
        BackColor = look.Tokens.Canvas;
        ForeColor = look.Tokens.Text;
        Invalidate();
    }

    public void SetPages(IReadOnlyList<DocumentPageView> pages, string catalogName, string? mediaFolder, PageRef? keepRef = null)
    {
        _catalogName = catalogName;
        _mediaFolder = mediaFolder;
        var prevRef = keepRef ?? CurrentPage?.Ref;
        _pages.Clear();
        _pages.AddRange(pages);
        _selected.RemoveWhere(r => !_pages.Any(p => p.Ref == r));
        _hot = -1;
        if (_pages.Count == 0)
        {
            _current = -1;
            _scrollX = 0;
        }
        else
        {
            int idx = prevRef.HasValue ? _pages.FindIndex(p => p.Ref == prevRef.Value) : -1;
            _current = idx >= 0 ? idx : Math.Clamp(_current, 0, _pages.Count - 1);
            if (_selected.Count == 0 && _current >= 0) _selected.Add(_pages[_current].Ref);
            EnsureVisible(_current);
        }
        ClampScroll();
        Invalidate();
    }

    public void SelectIndex(int index, bool notify = true)
    {
        if (_pages.Count == 0) return;
        int next = Math.Clamp(index, 0, _pages.Count - 1);
        _current = next;
        _selected.Clear();
        _selected.Add(_pages[next].Ref);
        EnsureVisible(next);
        Invalidate();
        if (notify) CurrentChanged?.Invoke(next);
    }

    private int Px(int n) => LogicalToDeviceUnits(n);
    private int Step => Px(TileW + Gap);
    private int ContentWidth => _pages.Count == 0 ? 0 : Px(Pad * 2) + _pages.Count * Step - Px(Gap);
    private int MaxScroll => Math.Max(0, ContentWidth - ClientSize.Width);

    private void ClampScroll() => _scrollX = Math.Clamp(_scrollX, 0, MaxScroll);

    public void EnsureVisible(int index)
    {
        if (index < 0 || index >= _pages.Count || ClientSize.Width <= 0) return;
        int x0 = Px(Pad) + index * Step;
        int x1 = x0 + Px(TileW);
        if (x0 < _scrollX) _scrollX = Math.Max(0, x0 - Px(Pad));
        else if (x1 > _scrollX + ClientSize.Width) _scrollX = Math.Min(MaxScroll, x1 - ClientSize.Width + Px(Pad));
    }

    private Rectangle TileRect(int index) => new(Px(Pad) + index * Step - _scrollX, Px(Pad), Px(TileW), Math.Max(Px(80), ClientSize.Height - Px(Pad * 2)));

    private int HitTest(Point pt)
    {
        if (_pages.Count == 0) return -1;
        int first = Math.Max(0, (_scrollX - Px(Pad)) / Math.Max(1, Step));
        int last = Math.Min(_pages.Count - 1, (_scrollX + ClientSize.Width) / Math.Max(1, Step) + 1);
        for (int i = first; i <= last; i++)
            if (TileRect(i).Contains(pt)) return i;
        return -1;
    }

    protected override bool IsInputKey(Keys keyData) => (keyData & Keys.KeyCode) is Keys.Left or Keys.Right or Keys.Home or Keys.End || base.IsInputKey(keyData);

    protected override void OnKeyDown(KeyEventArgs e)
    {
        base.OnKeyDown(e);
        if (_pages.Count == 0) return;
        int? next = e.KeyCode switch
        {
            Keys.Left => Math.Max(0, _current - 1),
            Keys.Right => Math.Min(_pages.Count - 1, _current + 1),
            Keys.Home => 0,
            Keys.End => _pages.Count - 1,
            _ => null
        };
        if (next is { } idx && idx != _current) { SelectIndex(idx); e.Handled = true; }
    }

    protected override void OnMouseWheel(MouseEventArgs e)
    {
        base.OnMouseWheel(e);
        if (MaxScroll > 0)
        {
            _scrollX = Math.Clamp(_scrollX - Math.Sign(e.Delta) * Step, 0, MaxScroll);
            Invalidate();
        }
    }

    protected override void OnMouseDown(MouseEventArgs e)
    {
        base.OnMouseDown(e);
        Focus();
        int idx = HitTest(e.Location);
        if (idx < 0) return;
        var p = _pages[idx];
        if (e.Button == MouseButtons.Left)
        {
            if (ModifierKeys.HasFlag(Keys.Control))
            {
                if (!_selected.Remove(p.Ref)) _selected.Add(p.Ref);
                _current = idx;
                CurrentChanged?.Invoke(idx);
            }
            else if (ModifierKeys.HasFlag(Keys.Shift) && _current >= 0)
            {
                int a = Math.Min(_current, idx), b = Math.Max(_current, idx);
                for (int i = a; i <= b; i++) _selected.Add(_pages[i].Ref);
                _current = idx;
                CurrentChanged?.Invoke(idx);
            }
            else
            {
                SelectIndex(idx);
            }
            if (e.Clicks >= 2) PageActivated?.Invoke(idx);
            else if (AllowReorder) { _dragStart = idx; _dragOrigin = e.Location; }
            Invalidate();
        }
    }

    protected override void OnMouseMove(MouseEventArgs e)
    {
        base.OnMouseMove(e);
        int hit = HitTest(e.Location);
        if (hit != _hot) { _hot = hit; Invalidate(); }
        if (AllowReorder && _dragStart >= 0 && e.Button == MouseButtons.Left &&
            (Math.Abs(e.X - _dragOrigin.X) > 8 || Math.Abs(e.Y - _dragOrigin.Y) > 8))
        {
            int from = _dragStart;
            _dragStart = -1;
            DoDragDrop($"her14-page:{from}", DragDropEffects.Move);
        }
    }

    protected override void OnMouseUp(MouseEventArgs e) { base.OnMouseUp(e); _dragStart = -1; }
    protected override void OnMouseLeave(EventArgs e) { base.OnMouseLeave(e); if (_hot != -1) { _hot = -1; Invalidate(); } }
    protected override void OnSizeChanged(EventArgs e) { base.OnSizeChanged(e); ClampScroll(); Invalidate(); }

    protected override void OnDragEnter(DragEventArgs drgevent)
    {
        base.OnDragEnter(drgevent);
        if (drgevent.Data?.GetDataPresent(DataFormats.FileDrop) == true)
        {
            drgevent.Effect = DragDropEffects.Copy;
            _draggingExternal = true;
            Invalidate();
        }
        else if (AllowReorder && drgevent.Data?.GetDataPresent(DataFormats.StringFormat) == true &&
                 drgevent.Data.GetData(DataFormats.StringFormat) is string s && s.StartsWith("her14-page:", StringComparison.Ordinal))
        {
            drgevent.Effect = DragDropEffects.Move;
        }
    }

    protected override void OnDragLeave(EventArgs e) { base.OnDragLeave(e); if (_draggingExternal) { _draggingExternal = false; Invalidate(); } }

    protected override void OnDragDrop(DragEventArgs drgevent)
    {
        base.OnDragDrop(drgevent);
        if (_draggingExternal) { _draggingExternal = false; Invalidate(); }
        if (drgevent.Data?.GetDataPresent(DataFormats.FileDrop) == true && drgevent.Data.GetData(DataFormats.FileDrop) is string[] files && files.Length > 0)
        {
            ExternalFilesDropped?.Invoke(files);
            return;
        }
        if (AllowReorder && drgevent.Data?.GetData(DataFormats.StringFormat) is string s && s.StartsWith("her14-page:", StringComparison.Ordinal) &&
            int.TryParse(s[11..], out int from))
        {
            int to = HitTest(PointToClient(new Point(drgevent.X, drgevent.Y)));
            if (to >= 0 && to != from) PageReordered?.Invoke(from, to);
        }
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        var g = e.Graphics;
        var t = _look.Tokens;
        g.Clear(t.Canvas);

        if (_pages.Count == 0)
        {
            TextRenderer.DrawText(g, "Žádné strany. Přidejte stranu nebo přetáhněte obrázky sem.", Font, ClientRectangle, t.Muted,
                TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPrefix);
            return;
        }

        int first = Math.Max(0, (_scrollX - Px(Pad)) / Math.Max(1, Step));
        int last = Math.Min(_pages.Count - 1, (_scrollX + ClientSize.Width) / Math.Max(1, Step) + 1);
        using var smallFont = new Font(Font.FontFamily, Math.Max(7.5f, Font.Size - 1f));

        for (int i = first; i <= last; i++)
        {
            var page = _pages[i];
            var rect = TileRect(i);
            bool isCur = i == _current, isSel = _selected.Contains(page.Ref), isHot = i == _hot;
            Color fill = page.Existence == PageExistence.Missing
                ? GalleryView.Mix(t.Panel, GalleryView.WantedTint(_look.Dark), _look.Dark ? 22 : 12)
                : isSel ? GalleryView.Mix(t.Panel, _look.Accent, 22) : isHot ? t.Raised : t.Panel;
            Color edge = isCur ? _look.Accent : isSel ? GalleryView.Mix(t.Border, _look.Accent, 55) : t.Border;

            g.SmoothingMode = SmoothingMode.AntiAlias;
            using (var shape = GalleryView.Round(rect, Px(6)))
            {
                using var b = new SolidBrush(fill); g.FillPath(b, shape);
                using var p = new Pen(edge, isCur ? Px(2) : 1); g.DrawPath(p, shape);
            }
            g.SmoothingMode = SmoothingMode.Default;

            int textH = Px(28);
            var imgBox = new Rectangle(rect.X + Px(5), rect.Y + Px(5), rect.Width - Px(10), Math.Max(Px(36), rect.Height - textH - Px(10)));
            using (var ib = new SolidBrush(t.Raised)) g.FillRectangle(ib, imgBox);

            Bitmap? bmp = null;
            if (_thumbs != null && page.HasScan && _catalogName.Length > 0)
            {
                var (loaded, _, _) = _thumbs.GetOrRequest(_catalogName, _mediaFolder, page.RelativePath, null, ThumbnailCache.GalleryEdge);
                bmp = loaded;
            }
            if (bmp != null)
            {
                RecordImageStrip.DrawAspectFit(g, bmp, imgBox);
            }
            else
            {
                string ph = page.Existence == PageExistence.Missing ? "Chybí\nfyzicky" : page.HasScan ? "Načítám…" : "Bez skenu";
                TextRenderer.DrawText(g, ph, smallFont, imgBox, page.Existence == PageExistence.Missing ? t.Error : t.Muted,
                    TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.WordBreak | TextFormatFlags.NoPrefix);
            }

            // Small badges on top-left (Titulní / Poškozeno)
            if (page.IsCover)
            {
                var badge = new Rectangle(imgBox.X + Px(2), imgBox.Y + Px(2), Px(44), Px(16));
                using var bb = new SolidBrush(_look.Accent); g.FillRectangle(bb, badge);
                TextRenderer.DrawText(g, "Titulní", smallFont, badge, _look.OnAccent, TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPrefix);
            }
            else if (page.Condition == PageCondition.Damaged)
            {
                var badge = new Rectangle(imgBox.X + Px(2), imgBox.Y + Px(2), Px(56), Px(16));
                using var bb = new SolidBrush(t.Error); g.FillRectangle(bb, badge);
                TextRenderer.DrawText(g, "Poškozeno", smallFont, badge, Color.White, TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPrefix);
            }

            var lblBox = new Rectangle(rect.X + Px(4), imgBox.Bottom + Px(3), rect.Width - Px(8), textH);
            string caption = $"{i + 1}. {CatalogText.OneLine(page.Label, 24)}";
            TextRenderer.DrawText(g, caption, smallFont, lblBox, t.Text, TextFormatFlags.HorizontalCenter | TextFormatFlags.Top | TextFormatFlags.EndEllipsis | TextFormatFlags.NoPrefix);
        }

        if (_draggingExternal)
        {
            using var pen = new Pen(_look.Accent, Px(2)) { DashStyle = DashStyle.Dash };
            g.DrawRectangle(pen, Rectangle.Inflate(ClientRectangle, -Px(2), -Px(2)));
        }
    }
}
