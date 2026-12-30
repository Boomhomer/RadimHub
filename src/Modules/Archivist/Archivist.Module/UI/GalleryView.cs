using System.Drawing.Drawing2D;
using RadimHub.Archivist;
using RadimHub.Controls;

namespace RadimHub.Modules.Archivist.UI;

/// <summary>
/// One page of records as cards or rows. A single painted control with its own keyboard and accessible children, so a page
/// costs neither hundreds of controls nor bitmaps. It shows the selection but does not decide about it: what the user picks
/// goes to the workspace, which may have to ask about an unfinished edit first.
/// </summary>
internal sealed class GalleryView : ScrollableControl
{
    public const int PageSize = 300, RowHeight = 46;
    private const int Gap = 10, Edge = 12, CardWidth = 300, CardPadding = 12;
    private static readonly string[] Winds = ["S", "SSV", "SV", "VSV", "V", "VJV", "JV", "JJV", "J", "JJZ", "JZ", "ZJZ", "Z", "ZSZ", "SZ", "SSZ"];

    private readonly GallerySelection _selection;
    private readonly HashSet<string> _flipped = new(StringComparer.Ordinal);
    private ThumbnailManager? _thumbs;
    private readonly System.Windows.Forms.Timer _redraw = new() { Interval = 32 };
    private readonly System.Windows.Forms.Timer _clickTimer = new();
    private string? _pendingPreviewId, _pendingPreviewRole;
    private Func<string>? _catalogName;
    private Func<string?>? _mediaFolder;
    private DialogTheme _look = new(true);
    private Font? _bold, _small;
    private int _line, _boldLine, _smallLine;
    private CatalogIndex? _index;
    private bool _wanted, _collection;
    internal event Action<string>? Acquire;
    internal event Action<string, Point>? MemberMenu;

    internal void SetScope(CatalogIndex index, bool wanted, bool collection)
    {
        (_index, _wanted, _collection) = (index, wanted, collection);
    }

    private int _page, _percent = 100, _hot = -1;
    private bool _list;
    private string _message = "";

    public GalleryView(GallerySelection selection)
    {
        _selection = selection;
        Name = "ArchivistGallery";
        AccessibleName = "Záznamy katalogu";
        AccessibleRole = AccessibleRole.List;
        TabStop = true;
        AutoScroll = true;
        AllowDrop = true;
        Margin = Padding.Empty;
        SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.Selectable | ControlStyles.StandardClick | ControlStyles.StandardDoubleClick, true);
    }

    /// <summary>The user picked a record: its ID, Ctrl, Shift.</summary>
    public event Action<string, bool, bool>? Picked;
    /// <summary>Enter or double-click opens the record profile/detail (R-12).</summary>
    public event Action? Opened;
    /// <summary>Single-click on a card (after double-click interval) opens enlarged image preview (R-12).</summary>
    public event Action<string, string>? PreviewAsked;
    /// <summary>Image files dropped onto the gallery to create new records.</summary>
    public event Action<string[]>? FilesDropped;
    public event Action? PageChanged;

    public void AttachThumbnails(ThumbnailManager thumbs, Func<string> catalogName, Func<string?> mediaFolder)
    {
        _thumbs = thumbs;
        _catalogName = catalogName;
        _mediaFolder = mediaFolder;
        // Coalesce bursts of disk hits. During large-card scrolling even the last
        // completion can occur mid-frame. Let the input queue drain before painting again.
        _redraw.Tick += (_, _) => Flush();
        _clickTimer.Tick += (_, _) =>
        {
            _clickTimer.Stop();
            string? id = _pendingPreviewId, role = _pendingPreviewRole;
            _pendingPreviewId = _pendingPreviewRole = null;
            if (IsDisposed || !Visible || id == null || _selection.IndexOf(id) < 0) return;
            PreviewAsked?.Invoke(id, role ?? "front");
        };
        _thumbs.Ready += _ =>
        {
            if (IsDisposed || !Visible) return;
            if (thumbs.Pending || Environment.TickCount64 < _scrollUntil) _redraw.Start();
            else Flush();
        };

        void Flush()
        {
            _redraw.Stop();
            Invalidate();
        }
    }

    public bool IsFlipped(string id) => _flipped.Contains(id);
    public void ToggleFlip(string id) { if (!_flipped.Remove(id)) _flipped.Add(id); Invalidate(); }
    public void ResetFlips() => _flipped.Clear();

    public int Page => _page;
    public int Pages => Math.Max(1, (_selection.Results.Count + PageSize - 1) / PageSize);
    /// <summary>The records of this page.</summary>
    public int Count => Math.Min(PageSize, _selection.Results.Count - _page * PageSize);
    public CatalogEntry this[int index] => _selection.Results[_page * PageSize + index];
    public bool AsList => _list;
    public int Percent => _percent;

    public void ApplyTheme(DialogTheme look)
    {
        _look = look;
        BackColor = look.Tokens.Canvas;
        ForeColor = look.Tokens.Text;
        PanelScroll.ApplyTheme(this, look.Dark);
        Invalidate();
    }

    internal void CancelPendingClick()
    {
        _clickTimer.Stop();
        _pendingPreviewId = _pendingPreviewRole = null;
    }

    public void Arrange(int percent, bool list)
    {
        if (percent == _percent && list == _list) return;
        CancelPendingClick();
        _thumbs?.CancelPending();
        (_percent, _list) = (percent, list);
        Measure();
        Reveal();
    }

    /// <summary>After another result or selection. An empty result shows the message instead.</summary>
    /// <param name="page">A page to show, or null to follow the current record.</param>
    public void Show(string message, int? page = null)
    {
        CancelPendingClick();
        _thumbs?.CancelPending();
        _message = message;
        int current = _selection.IndexOf(_selection.Current);
        _page = Math.Clamp(page ?? Math.Max(0, current) / PageSize, 0, Pages - 1);
        _hot = -1;
        AutoScrollPosition = Point.Empty;
        Measure();
        if (page == null) Reveal();
        PageChanged?.Invoke();
        AccessibilityNotifyClients(AccessibleEvents.Reorder, -1);
    }

    public void GoToPage(int page)
    {
        page = Math.Clamp(page, 0, Pages - 1);
        if (page != _page) Show(_message, page);
    }

    /// <summary>The current record or the selection changed: the page follows the current record.</summary>
    public void SelectionMoved()
    {
        int at = _selection.IndexOf(_selection.Current);
        if (at >= 0 && at / PageSize != _page) { Show(_message); return; }
        Reveal();
        Invalidate();
        if (at >= 0 && Focused) AccessibilityNotifyClients(AccessibleEvents.Focus, at - _page * PageSize);
    }

    // ---- Geometry -----------------------------------------------------------------------------------------------------

    private int Px(int logical) => LogicalToDeviceUnits(logical);
    private Font Bold => _bold ??= new Font(Font, FontStyle.Bold);
    private Font Small => _small ??= new Font(Font.FontFamily, Font.SizeInPoints * .88f);
    // Measured with the text itself, so the lines are as high as what is really drawn in every scale.
    private static int HeightOf(Font font) => TextRenderer.MeasureText("Ágj", font).Height;
    private int LineHeight => _line > 0 ? _line : _line = HeightOf(Font);
    private int BoldLine => _boldLine > 0 ? _boldLine : _boldLine = HeightOf(Bold);
    private int SmallLine => _smallLine > 0 ? _smallLine : _smallLine = HeightOf(Small);
    private int Usable => Math.Max(1, ClientSize.Width - 2 * Px(Edge));
    internal int Columns => _list ? 1 : Math.Max(1, (Usable + Px(Gap)) / (Px(CardWidth) * _percent / 100 + Px(Gap)));
    private int ImageWidth => Math.Max(1, Math.Min(Px(ClientSize.Width < Px(760) && _percent <= 100 ? 360 : 512),
        (Usable - (Columns - 1) * Px(Gap)) / Columns - Px(24)));
    private int Band => (int)Math.Round(ImageWidth * .6) - (_collection && _percent == 100 && Columns >= 3 ? Px(10) : 0);
    // HER-12-REVIEW-FIX: one card model for drawing, hit testing and tests. The height is the sum of the same parts that
    // Parts places, inner padding included, so nothing touches the frame at any scale or card size.
    private int Pad => Px(CardPadding);
    private int HeaderHeight => Math.Max(BoldLine, Px(26));
    private int TagHeight => Math.Max(Px(24), SmallLine + Px(6));
    private int WantedHeader => Math.Max(Px(34), BoldLine + Px(10));
    private int AcquireHeight => Math.Max(Px(36), LineHeight + Px(14));
    private int ItemHeight => _list ? Px(RowHeight) : Pad + (_wanted ? WantedHeader + Px(8) : 0) + Band + Px(10) + HeaderHeight
        + (Titled ? Px(2) + LineHeight : 0) + Px(2) + LineHeight + Px(8) + TagHeight
        + (_wanted ? Px(8) + LineHeight + Px(2) + LineHeight + Px(10) + AcquireHeight : 0) + Pad;

    private IReadOnlyList<CatalogEntry>? _titledResults;
    private int _titledPage = -1;
    private bool _titled;
    /// <summary>Whether a card of this page has a title of its own: only then the cards have a line for it.</summary>
    private bool Titled
    {
        get
        {
            if (ReferenceEquals(_titledResults, _selection.Results) && _titledPage == _page) return _titled;
            (_titledResults, _titledPage) = (_selection.Results, _page);
            _titled = false;
            for (int i = 0; i < Count && !_titled; i++) _titled = OwnTitle(this[i].Item).Length > 0;
            return _titled;
        }
    }

    internal static string OwnTitle(CatalogItem item)
    {
        string title = CatalogText.OneLine(item.Text("title"));
        return title.Equals(item.Id, StringComparison.OrdinalIgnoreCase) ? "" : title;
    }

    /// <summary>Where each part of a card is. Empty rectangles are parts the card does not have.</summary>
    internal readonly record struct CardParts(Rectangle Card, Rectangle Inner, Rectangle WantedHeader, Rectangle Band, Rectangle Id,
        Rectangle Flip, Rectangle Tick, Rectangle Title, Rectangle Info, Rectangle Stamp, Rectangle Tags, Rectangle Source, Rectangle Note, Rectangle Acquire);

    private CardParts Parts(Rectangle place, CatalogEntry entry)
    {
        var item = entry.Item;
        var inner = Rectangle.Inflate(place, -Pad, -Pad);
        int x = inner.X, width = Math.Max(1, inner.Width);
        var header = _wanted ? new Rectangle(x, inner.Y, width, WantedHeader) : Rectangle.Empty;
        var band = BandRect(place);
        int y = band.Bottom + Px(10);
        var tick = new Rectangle(inner.Right - Px(20), y + (HeaderHeight - Px(20)) / 2, Px(20), Px(20));
        int pillHeight = SmallLine + Px(6), pillWidth = Math.Max(Px(44), TextWidth(Small, "Rub") + Px(18));
        var flip = entry.HasBack ? new Rectangle(tick.X - Px(10) - pillWidth, y + (HeaderHeight - pillHeight) / 2, pillWidth, pillHeight) : Rectangle.Empty;
        int idRight = (entry.HasBack ? flip.X : tick.X) - Px(8);
        var id = new Rectangle(x, y + (HeaderHeight - BoldLine) / 2, Math.Max(1, idRight - x), BoldLine);
        y += HeaderHeight;
        var title = Rectangle.Empty;
        if (OwnTitle(item).Length > 0) { title = new(x, y + Px(2), width, LineHeight); y = title.Bottom; }
        var info = new Rectangle(x, y + Px(2), width, LineHeight);
        y = info.Bottom + Px(8);
        var stamp = item.IsWishlist && !_wanted ? new Rectangle(x, y, Math.Min(width, TextWidth(Bold, "WANTED") + Px(20)), TagHeight) : Rectangle.Empty;
        int tagsX = stamp.IsEmpty ? x : stamp.Right + Px(6);
        var tags = new Rectangle(tagsX, y, Math.Max(1, inner.Right - tagsX), TagHeight);
        Rectangle source = Rectangle.Empty, note = Rectangle.Empty, acquire = Rectangle.Empty;
        if (_wanted)
        {
            acquire = new(Math.Max(x, inner.Right - Px(202)), inner.Bottom - AcquireHeight, Math.Min(width, Px(202)), AcquireHeight);
            note = new(x, acquire.Y - Px(10) - LineHeight, width, LineHeight);
            source = new(x, note.Y - Px(2) - LineHeight, width, LineHeight);
        }
        return new(place, inner, header, band, id, flip, tick, title, info, stamp, tags, source, note, acquire);
    }

    internal CardParts CardLayout(int index) => Parts(Shown(index), this[index]);

    internal static string Info(CatalogItem item, string? badge = null) => string.Join("   ·   ", new[] { CatalogText.Type(item), badge ?? "", CatalogText.PlaceAndTime(item) }.Where(v => v.Length > 0));
    internal (string? Id, int Offset, Size Size) CaptureAnchor()
    {
        int first = First();
        return (first < Count ? this[first].Id : null, Shown(first).Top, ClientSize);
    }

    internal void Restore((string? Id, int Offset, Size Size) anchor)
    {
        int index = _selection.IndexOf(anchor.Id);
        if (index < 0 || anchor.Size != ClientSize) { SelectionMoved(); return; }
        GoToPage(index / PageSize);
        AutoScrollPosition = new(0, Math.Max(0, Place(index % PageSize).Top - anchor.Offset));
        Invalidate();
    }

    /// <summary>Of the item in the whole page, regardless of the scroll position.</summary>
    private Rectangle Place(int index)
    {
        if (_list) return new(0, index * ItemHeight + Px(2), ClientSize.Width, ItemHeight);
        int columns = Columns, gap = Px(Gap), width = (Usable - (columns - 1) * gap) / columns;
        return new(Px(Edge) + index % columns * (width + gap), Px(4) + index / columns * (ItemHeight + gap), width, ItemHeight);
    }

    internal Rectangle Shown(int index) { var place = Place(index); place.Offset(AutoScrollPosition); return place; }

    internal int HitTest(Point point)
    {
        for (int i = First(); i < Count; i++)
        {
            var place = Shown(i);
            if (place.Contains(point)) return i;
            if (place.Top > point.Y && place.Top > ClientSize.Height) break;
        }
        return -1;
    }

    private int First()
    {
        int line = ItemHeight + (_list ? 0 : Px(Gap));
        return Math.Max(0, (-AutoScrollPosition.Y - Px(4)) / line * Columns);
    }

    private void Measure()
    {
        int height = Count <= 0 ? 0 : Place(Count - 1).Bottom + Px(8);
        if (AutoScrollMinSize.Height != height) AutoScrollMinSize = new(0, height);
        VerticalScroll.SmallChange = Px(48);
        Invalidate();
    }

    private void Reveal()
    {
        int at = _selection.IndexOf(_selection.Current) - _page * PageSize;
        if (at < 0 || at >= Count || ClientSize.Height == 0) return;
        var place = Place(at);
        int top = -AutoScrollPosition.Y, to = top;
        if (place.Bottom + Px(6) > top + ClientSize.Height) to = place.Bottom + Px(6) - ClientSize.Height;
        if (place.Top - Px(4) < to) to = place.Top - Px(4);
        if (to != top) { AutoScrollPosition = new(0, Math.Max(0, to)); Invalidate(); }
    }

    protected override void OnSizeChanged(EventArgs e) { base.OnSizeChanged(e); _thumbs?.CancelPending(); Measure(); Reveal(); }
    protected override void OnFontChanged(EventArgs e) { base.OnFontChanged(e); DropFonts(); Measure(); }
    protected override void OnDpiChangedAfterParent(EventArgs e) { base.OnDpiChangedAfterParent(e); DropFonts(); Measure(); }
    protected override void OnScroll(ScrollEventArgs se) { base.OnScroll(se); Invalidate(); }
    private void DropFonts() { _bold?.Dispose(); _small?.Dispose(); _bold = _small = null; _line = _boldLine = _smallLine = 0; }

    // ---- Input --------------------------------------------------------------------------------------------------------

    protected override bool IsInputKey(Keys keyData) => (keyData & Keys.KeyCode) is Keys.Up or Keys.Down or Keys.Left or Keys.Right or Keys.Home or Keys.End or Keys.PageUp or Keys.PageDown or Keys.Enter || base.IsInputKey(keyData);

    protected override void OnKeyDown(KeyEventArgs e)
    {
        CancelPendingClick();
        base.OnKeyDown(e);
        int total = _selection.Results.Count, at = _selection.IndexOf(_selection.Current);
        if (e.Handled || total == 0 || e.Alt) return;
        int start = _page * PageSize, columns = Columns, screen = Math.Max(1, ClientSize.Height / (ItemHeight + (_list ? 0 : Px(Gap)))) * columns;
        if (_collection && at >= 0 && e.KeyData == (Keys.Shift | Keys.F10))
        {
            MemberMenu?.Invoke(_selection.Results[at].Id, Shown(at - start).Location);
            e.Handled = true;
            return;
        }
        int? to = e.KeyCode switch
        {
            Keys.Left => at - 1, Keys.Right => at + 1, Keys.Up => at - columns, Keys.Down => at + columns, Keys.PageUp => at - screen, Keys.PageDown => at + screen,
            Keys.Home => e.Control ? 0 : start, Keys.End => e.Control ? total - 1 : start + Count - 1, Keys.Space => at, _ => null
        };
        if (e.KeyCode == Keys.Enter && !e.Control) { Opened?.Invoke(); e.Handled = e.SuppressKeyPress = true; return; }
        if (e.KeyCode == Keys.F && !e.Control && !e.Shift && at >= 0 && at < total && _selection.Results[at].HasBack)
        {
            ToggleFlip(_selection.Results[at].Id);
            e.Handled = e.SuppressKeyPress = true;
            return;
        }
        if (to is not { } next) return;
        e.Handled = e.SuppressKeyPress = true;
        // A step past the edge stays where it is, a whole screen stops at the edge.
        if (e.KeyCode is Keys.PageUp or Keys.PageDown) next = Math.Clamp(next, 0, total - 1);
        else if (e.KeyCode == Keys.Down && next >= total && at / columns < (total - 1) / columns) next = total - 1;
        if (next >= 0 && next < total) Picked?.Invoke(_selection.Results[next].Id, e.KeyCode == Keys.Space, e.Shift);
    }

    protected override void OnMouseDown(MouseEventArgs e)
    {
        base.OnMouseDown(e);
        Focus();
        CancelPendingClick();
        if (HitTest(e.Location) is not (>= 0 and var at)) return;
        var entry = this[at];
        if (_collection && e.Button == MouseButtons.Right) { MemberMenu?.Invoke(entry.Id, e.Location); return; }
        if (e.Button != MouseButtons.Left) return;
        var place = Shown(at);
        if (!_list)
        {
            var parts = Parts(place, entry);
            if (_wanted && parts.Acquire.Contains(e.Location)) { Acquire?.Invoke(entry.Id); return; }
            if (entry.HasBack && parts.Flip.Contains(e.Location)) { ToggleFlip(entry.Id); return; }
            if (parts.Tick.Contains(e.Location))
            {
                Picked?.Invoke(entry.Id, true, ModifierKeys.HasFlag(Keys.Shift));
                return;
            }
            // Image area: single-click opens enlarged preview immediately (without double-click delay).
            if (ModifierKeys == Keys.None && BandRect(place).Contains(e.Location))
            {
                _selection.Go(entry.Id);
                Invalidate();
                string role = entry.HasBack && _flipped.Contains(entry.Id) ? "back" : "front";
                PreviewAsked?.Invoke(entry.Id, role);
                return;
            }
        }
        // Space below the image (or list row): single-click selects, double-click opens detail.
        if (e.Clicks >= 2 && ModifierKeys == Keys.None)
        {
            _selection.Go(entry.Id);
            Opened?.Invoke();
            return;
        }
        Picked?.Invoke(entry.Id, ModifierKeys.HasFlag(Keys.Control), ModifierKeys.HasFlag(Keys.Shift));
    }

    protected override void OnVisibleChanged(EventArgs e) { base.OnVisibleChanged(e); if (!Visible) CancelPendingClick(); }
    protected override void OnLeave(EventArgs e) { base.OnLeave(e); CancelPendingClick(); }

    /// <summary>RV-11: while files are dragged over the gallery it says that they make new records, not a side of a record.</summary>
    internal const string DropText = "Pustit sem = založit nové záznamy. V dalším kroku určíte, zda jde o samostatné dokumenty, nebo o strany jednoho.";
    private bool _dropping;
    internal bool Dropping => _dropping;

    protected override void OnDragEnter(DragEventArgs drgevent)
    {
        base.OnDragEnter(drgevent);
        if (drgevent.Data?.GetDataPresent(DataFormats.FileDrop) == true)
        {
            drgevent.Effect = DragDropEffects.Copy;
            _dropping = true;
            Invalidate();
        }
    }

    protected override void OnDragLeave(EventArgs e) { base.OnDragLeave(e); if (_dropping) { _dropping = false; Invalidate(); } }

    protected override void OnDragDrop(DragEventArgs drgevent)
    {
        base.OnDragDrop(drgevent);
        if (_dropping) { _dropping = false; Invalidate(); }
        if (drgevent.Data?.GetData(DataFormats.FileDrop) is string[] files && files.Length > 0)
            FileDrop.Then(this, () => FilesDropped?.Invoke(files));
    }

    private Rectangle BandRect(Rectangle place) => new(place.X + (place.Width - ImageWidth) / 2, place.Y + Pad + (_wanted ? WantedHeader + Px(8) : 0), ImageWidth, Band);
    internal bool HasPendingClick => _clickTimer.Enabled;
    internal Rectangle CardBandRect(int index) => BandRect(Shown(index));
    internal Rectangle CardTickRect(int index) => CardLayout(index).Tick;
    internal Rectangle CardFlipRect(int index) => CardLayout(index).Flip;
    internal void SimulateMouseDown(MouseEventArgs e) => OnMouseDown(e);

    protected override void OnMouseMove(MouseEventArgs e) { base.OnMouseMove(e); Hover(HitTest(e.Location)); }
    protected override void OnMouseLeave(EventArgs e) { base.OnMouseLeave(e); Hover(-1); }
    protected override void OnGotFocus(EventArgs e) { base.OnGotFocus(e); Invalidate(); }
    protected override void OnLostFocus(EventArgs e) { base.OnLostFocus(e); Invalidate(); }
    private void Hover(int index) { if (index != _hot) { _hot = index; Invalidate(); } }

    // ---- Painting -----------------------------------------------------------------------------------------------------

    private const TextFormatFlags Line = TextFormatFlags.EndEllipsis | TextFormatFlags.NoPrefix | TextFormatFlags.SingleLine | TextFormatFlags.NoPadding;

    private static int TextWidth(Font font, string text) => TextRenderer.MeasureText(text, font, new(int.MaxValue, int.MaxValue), TextFormatFlags.NoPrefix | TextFormatFlags.SingleLine | TextFormatFlags.NoPadding).Width;
    private int WidthOf(Graphics g, string text) => TextRenderer.MeasureText(g, text, Small, new(int.MaxValue, int.MaxValue), TextFormatFlags.NoPrefix | TextFormatFlags.SingleLine | TextFormatFlags.NoPadding).Width;

    private int _lastTop;
    private long _scrollUntil;
    protected override void OnPaint(PaintEventArgs e)
    {
        if (e.ClipRectangle.Contains(ClientRectangle)) _redraw.Stop();
        if (_lastTop != AutoScrollPosition.Y)
        {
            _lastTop = AutoScrollPosition.Y;
            if (!_list && Count > 0 && BandRect(Shown(0)).Width > ThumbnailCache.GalleryEdge)
                _scrollUntil = Environment.TickCount64 + 40;
        }
        base.OnPaint(e);
        if (Count <= 0)
        {
            TextRenderer.DrawText(e.Graphics, _message, Font, Rectangle.Inflate(ClientRectangle, -Px(20), -Px(20)), _look.Tokens.Muted, TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.WordBreak | TextFormatFlags.NoPrefix);
            return;
        }
        for (int i = First(); i < Count; i++)
        {
            var place = Shown(i);
            if (place.Top > e.ClipRectangle.Bottom) break;
            if (place.IntersectsWith(e.ClipRectangle)) Draw(e.Graphics, place, i);
        }
        if (_dropping) DrawDropHint(e.Graphics);
    }

    private void DrawDropHint(Graphics g)
    {
        var tokens = _look.Tokens;
        int height = TextRenderer.MeasureText(g, DropText, Font, new(Math.Max(1, ClientSize.Width - Px(48)), int.MaxValue), TextFormatFlags.WordBreak | TextFormatFlags.NoPrefix).Height + Px(24);
        var band = new Rectangle(Px(12), Px(12), Math.Max(1, ClientSize.Width - Px(24)), height);
        using (var fill = new SolidBrush(Mix(tokens.Raised, _look.Accent, 30))) g.FillRectangle(fill, band);
        using (var pen = new Pen(_look.Accent, Px(2)) { DashStyle = DashStyle.Dash }) g.DrawRectangle(pen, band);
        TextRenderer.DrawText(g, DropText, Font, Rectangle.Inflate(band, -Px(12), -Px(6)), tokens.Text, TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.WordBreak | TextFormatFlags.NoPrefix);
    }

    /// <summary>HER-13-01: subtle collector crimson tint for WANTED cards (never alarm red, preserves contrast in both themes).</summary>
    internal static Color WantedTint(bool dark) => dark ? Color.FromArgb(165, 58, 66) : Color.FromArgb(185, 52, 62);

    internal static Color WantedCardBack(DialogTheme look, bool selected, bool hot)
    {
        var tokens = look.Tokens;
        var tint = WantedTint(look.Dark);
        if (selected) return Mix(Mix(tokens.Panel, tint, look.Dark ? 20 : 11), look.Accent, 22);
        if (hot) return Mix(tokens.Raised, tint, look.Dark ? 26 : 16);
        return Mix(tokens.Panel, tint, look.Dark ? 20 : 11);
    }

    private void Draw(Graphics g, Rectangle place, int index)
    {
        var entry = this[index];
        var tokens = _look.Tokens;
        var item = entry.Item;
        bool isWanted = _wanted || item.IsWishlist;
        bool selected = _selection.Contains(entry.Id), current = entry.Id == _selection.Current, contrast = SystemInformation.HighContrast;
        Color back = contrast
            ? selected ? SystemColors.Highlight : SystemColors.Window
            : isWanted && !_list
                ? WantedCardBack(_look, selected, index == _hot)
                : selected ? Mix(tokens.Panel, _look.Accent, 22) : index == _hot || _list && current ? tokens.Raised : _list ? tokens.Canvas : tokens.Panel;
        if (!contrast && isWanted && _list)
            back = Mix(back, WantedTint(_look.Dark), _look.Dark ? 12 : 8);
        Color text = contrast ? selected ? SystemColors.HighlightText : SystemColors.WindowText : tokens.Text, muted = contrast ? text : tokens.Muted, accent = contrast ? text : _look.Accent;
        if (_list) DrawRow(); else DrawCard();

        void DrawRow()
        {
            using (var fill = new SolidBrush(back)) g.FillRectangle(fill, place);
            if (current || selected) using (var mark = new SolidBrush(accent)) g.FillRectangle(mark, place.X, place.Y + Px(6), Px(current ? 4 : 2), place.Height - Px(12));
            int right = place.Right - Px(Edge), badges = 0;
            foreach (string badge in Badges(entry).Reverse())
            {
                int width = WidthOf(g, badge) + Px(16);
                if (badges + width > place.Width / 3) break;
                right -= width; badges += width;
                Badge(new(right, place.Y + (place.Height - SmallLine - Px(4)) / 2, width - Px(4), SmallLine + Px(4)), badge);
            }
            int left = place.X + Px(Edge), room = Math.Max(1, right - left - Px(8)), top = place.Y + (place.Height - BoldLine - LineHeight) / 2;
            string customTitle = CatalogText.OneLine(item.Text("title"));
            string heading = customTitle.Length > 0 && !customTitle.Equals(item.Id, StringComparison.OrdinalIgnoreCase)
                ? $"{CatalogText.OneLine(item.Id, 60)} — {customTitle}"
                : CatalogText.OneLine(item.Id, 60);
            TextRenderer.DrawText(g, heading, Bold, new Rectangle(left, top, room, BoldLine), text, Line);
            TextRenderer.DrawText(g, string.Join(" · ", new[] { CatalogText.Type(item), CatalogText.PlaceAndTime(item) }.Where(p => p.Length > 0)), Font, new Rectangle(left, top + BoldLine, room, LineHeight), muted, Line);
            if (current && Focused) ControlPaint.DrawFocusRectangle(g, Rectangle.Inflate(place, -Px(2), -Px(1)), text, back);
        }

        void DrawCard()
        {
            g.SmoothingMode = SmoothingMode.AntiAlias;
            var frame = new Rectangle(place.X + 1, place.Y + 1, place.Width - 3, place.Height - 3);
            using (var shape = Round(frame, Px(8)))
            {
                using (var fill = new SolidBrush(back)) g.FillPath(fill, shape);
                // Selection: a filled card with a tick. The current record: a thick frame, and a second line while the keyboard is here.
                Color borderColor = current || selected
                    ? accent
                    : !contrast && isWanted ? Mix(tokens.Border, WantedTint(_look.Dark), _look.Dark ? 35 : 30) : tokens.Border;
                using var edge = new Pen(borderColor, current ? Px(2) : 1);
                g.DrawPath(edge, shape);
            }
            if (current && Focused)
                using (var inner = Round(Rectangle.Inflate(frame, -Px(4), -Px(4)), Px(5)))
                using (var dots = new Pen(text) { DashStyle = DashStyle.Dot }) g.DrawPath(dots, inner);
            var parts = Parts(place, entry);
            var band = parts.Band;
            Color bandBack = contrast ? back : isWanted ? Mix(tokens.Raised, WantedTint(_look.Dark), _look.Dark ? 14 : 9) : Mix(tokens.Raised, _look.Accent, 8);
            using (var fill = new SolidBrush(bandBack)) g.FillRectangle(fill, band);
            bool showingBack = entry.HasBack && _flipped.Contains(entry.Id);
            string activeRole = showingBack ? "back" : "front";
            var slot = MediaSlot.Declared(item).FirstOrDefault(s => s.Role == activeRole);
            Bitmap? thumbBmp = null;
            string state = CatalogText.Images(entry.Images);
            if (_thumbs != null && slot != null && _catalogName != null)
            {
                string? emb = slot.Embedded ? StrictJson.Text(item.Raw[showingBack ? "imageBack" : "imageFront"]) : null;
                var (bmp, status, loading) = _thumbs.GetOrRequest(_catalogName(), _mediaFolder?.Invoke(), slot.Path, emb, band.Width <= ThumbnailCache.GalleryEdge ? ThumbnailCache.GalleryEdge : 768);
                thumbBmp = bmp;
                if (bmp == null) state = loading ? "Načítám…" : RecordImageStrip.StatusText(status);
            }
            if (thumbBmp != null)
            {
                if (band.Width <= ThumbnailCache.GalleryEdge)
                    RecordImageStrip.DrawAspectFit(g, thumbBmp, band);
                else
                {
                    // Large thumbnails are already sampled at 768 px. Avoid a bicubic pass
                    // over each full image on every scroll, including partly visible rows.
                    double ratio = Math.Min((double)band.Width / thumbBmp.Width, (double)band.Height / thumbBmp.Height);
                    int w = Math.Max(1, (int)Math.Round(thumbBmp.Width * ratio)), h = Math.Max(1, (int)Math.Round(thumbBmp.Height * ratio));
                    var mode = g.InterpolationMode;
                    g.InterpolationMode = InterpolationMode.Bilinear;
                    g.DrawImage(thumbBmp, band.X + (band.Width - w) / 2, band.Y + (band.Height - h) / 2, w, h);
                    g.InterpolationMode = mode;
                }
            }
            else
            {
                int caption = SmallLine + Px(4);
                DocumentMark.Draw(g, new(band.X, band.Y + Px(4), band.Width, Math.Max(1, band.Height - caption - Px(6))), CatalogSearch.TypeOf(item), muted);
                g.SmoothingMode = SmoothingMode.Default;
                TextRenderer.DrawText(g, state, Small, new Rectangle(band.X + Px(4), band.Bottom - caption, band.Width - Px(8), SmallLine), muted, Line | TextFormatFlags.HorizontalCenter);
            }
            if (entry.HasBack)
            {
                var pill = parts.Flip;
                g.SmoothingMode = SmoothingMode.AntiAlias;
                using (var shape = Round(pill, Px(4)))
                {
                    using var pFill = new SolidBrush(Color.FromArgb(215, tokens.Panel));
                    g.FillPath(pFill, shape);
                    using var pEdge = new Pen(showingBack ? accent : tokens.Border);
                    g.DrawPath(pEdge, shape);
                }
                g.SmoothingMode = SmoothingMode.Default;
                TextRenderer.DrawText(g, showingBack ? "Rub" : "Líc", Small, pill, showingBack ? accent : text, Line | TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter);
            }
            var tick = parts.Tick;
            if (!selected)
            {
                using var outline = new Pen(muted);
                g.DrawRectangle(outline, tick);
            }
            else
            {
                int size = tick.Width;
                g.SmoothingMode = SmoothingMode.AntiAlias;
                using (var disc = new SolidBrush(accent)) g.FillEllipse(disc, tick);
                using (var pen = new Pen(contrast ? back : _look.OnAccent, Px(2))) g.DrawLines(pen, [new PointF(tick.X + size * .27f, tick.Y + size * .52f), new(tick.X + size * .44f, tick.Y + size * .7f), new(tick.X + size * .75f, tick.Y + size * .33f)]);
                g.SmoothingMode = SmoothingMode.Default;
            }
            TextRenderer.DrawText(g, CatalogText.OneLine(item.Id, 60), Bold, parts.Id, text, Line);
            if (!parts.Title.IsEmpty) TextRenderer.DrawText(g, OwnTitle(item), Font, parts.Title, text, Line);
            TextRenderer.DrawText(g, Info(item, entry.DocumentSummaryBadge), Font, parts.Info, muted, Line);
            foreach (var wanted in new[] { parts.WantedHeader, parts.Stamp }.Where(r => !r.IsEmpty))
            {
                using var stamp = new SolidBrush(accent);
                g.FillRectangle(stamp, wanted);
                TextRenderer.DrawText(g, "WANTED", Bold, wanted, contrast ? back : _look.OnAccent, Line | TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter);
            }
            if (_index != null) TagPaint.DrawTags(g, parts.Tags, item.Tags.ToArray(), _index.StyleOf, _look, Small, false);
            if (_wanted)
            {
                var box = parts.Acquire;
                TextRenderer.DrawText(g, "Zdroj:  " + item.Text("wishlistSourceUrl"), Font, parts.Source, muted, Line);
                TextRenderer.DrawText(g, "Poznámka:  " + item.Text("wishlistNote"), Font, parts.Note, text, Line);
                using var border = new Pen(accent);
                using var button = Round(box, Px(6));
                g.DrawPath(border, button);
                TextRenderer.DrawText(g, "Označit jako získané…", Font, box, text, Line | TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter);
            }
        }

        void Badge(Rectangle box, string badge)
        {
            g.SmoothingMode = SmoothingMode.AntiAlias;
            using (var shape = Round(box, Px(4)))
            using (var pen = new Pen(contrast ? text : tokens.Muted)) g.DrawPath(pen, shape);
            g.SmoothingMode = SmoothingMode.Default;
            TextRenderer.DrawText(g, badge, Small, box, text, Line | TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter);
        }
    }

    /// <summary>Short marks in words: what the record has, never a colour alone.</summary>
    internal static IEnumerable<string> Badges(CatalogEntry entry)
    {
        if (entry.Item.IsWishlist) yield return "WANTED";
        if (entry.HasGps) yield return "GPS"; else if (entry.HasInvalidGps) yield return "GPS?";
        if (entry.Item.ViewHeading is { } heading) yield return "směr " + Wind(heading);
        if (entry.HasBack) yield return "rub";
    }

    internal static string Wind(double degrees) => Winds[(int)Math.Round(((degrees % 360 + 360) % 360) / 22.5, MidpointRounding.AwayFromZero) % 16];

    internal static Color Mix(Color a, Color b, int percent) => Color.FromArgb(a.R + (b.R - a.R) * percent / 100, a.G + (b.G - a.G) * percent / 100, a.B + (b.B - a.B) * percent / 100);

    internal static GraphicsPath Round(Rectangle box, int radius)
    {
        int d = Math.Max(2, Math.Min(2 * radius, Math.Min(box.Width, box.Height)));
        var path = new GraphicsPath();
        path.AddArc(box.X, box.Y, d, d, 180, 90); path.AddArc(box.Right - d, box.Y, d, d, 270, 90);
        path.AddArc(box.Right - d, box.Bottom - d, d, d, 0, 90); path.AddArc(box.X, box.Bottom - d, d, d, 90, 90);
        path.CloseFigure();
        return path;
    }

    protected override void Dispose(bool disposing) { if (disposing) { _clickTimer.Stop(); _clickTimer.Dispose(); _redraw.Dispose(); DropFonts(); } base.Dispose(disposing); }

    // ---- Accessibility ------------------------------------------------------------------------------------------------

    internal string Describe(int index)
    {
        var entry = this[index];
        return string.Join(", ", new[] { CatalogText.Title(entry.Item), CatalogText.PlaceAndTime(entry.Item), CatalogText.Type(entry.Item), CatalogText.Images(entry.Images) }.Concat(Badges(entry)).Append(CatalogText.OneLine(entry.Id, 60)).Where(p => p.Length > 0));
    }

    protected override AccessibleObject CreateAccessibilityInstance() => new GalleryAccessible(this);

    private sealed class GalleryAccessible(GalleryView owner) : ControlAccessibleObject(owner)
    {
        public override int GetChildCount() => Math.Max(0, owner.Count);
        public override AccessibleObject? GetChild(int index) => index >= 0 && index < owner.Count ? new ItemAccessible(owner, index) : null;
        public override AccessibleObject? GetFocused() => owner.Focused && owner._selection.IndexOf(owner._selection.Current) - owner._page * PageSize is var at && at >= 0 && at < owner.Count ? GetChild(at) : base.GetFocused();
        public override AccessibleObject? HitTest(int x, int y) => owner.HitTest(owner.PointToClient(new(x, y))) is >= 0 and var at ? GetChild(at) : base.HitTest(x, y);
    }

    private sealed class ItemAccessible(GalleryView owner, int index) : AccessibleObject
    {
        private bool Live => index < owner.Count;
        public override string? Name { get => Live ? owner.Describe(index) : null; set { } }
        public override AccessibleRole Role => AccessibleRole.ListItem;
        public override AccessibleObject Parent => owner.AccessibilityObject;
        public override Rectangle Bounds => Live ? owner.RectangleToScreen(owner.Shown(index)) : Rectangle.Empty;
        public override string DefaultAction => "Otevřít detail";
        public override AccessibleStates State
        {
            get
            {
                if (!Live) return AccessibleStates.Unavailable;
                var state = AccessibleStates.Selectable | AccessibleStates.MultiSelectable | AccessibleStates.Focusable;
                string id = owner[index].Id;
                if (owner._selection.Contains(id)) state |= AccessibleStates.Selected;
                if (owner.Focused && id == owner._selection.Current) state |= AccessibleStates.Focused;
                if (!owner.ClientRectangle.IntersectsWith(owner.Shown(index))) state |= AccessibleStates.Offscreen;
                return state;
            }
        }
        public override void DoDefaultAction() { if (Live) { owner._selection.Go(owner[index].Id); owner.Opened?.Invoke(); } }
        public override void Select(AccessibleSelection flags)
        {
            if (!Live) return;
            if ((flags & AccessibleSelection.TakeFocus) != 0) owner.Focus();
            owner.Picked?.Invoke(owner[index].Id, (flags & (AccessibleSelection.AddSelection | AccessibleSelection.RemoveSelection)) != 0, (flags & AccessibleSelection.ExtendSelection) != 0);
        }
    }
}

/// <summary>A drawn sign of the document type. It is openly a symbol, so it cannot be taken for a picture of the document.</summary>
internal static class DocumentMark
{
    public static void Draw(Graphics g, Rectangle area, string type, Color ink)
    {
        bool upright = type is "letter" or "invoice" or CatalogSearch.OtherType;
        float ratio = upright ? .74f : 1.45f, h = area.Height * .92f, w = h * ratio;
        if (w > area.Width * .8f) { w = area.Width * .8f; h = w / ratio; }
        if (h < 6) return;
        float x = area.X + (area.Width - w) / 2, y = area.Y + (area.Height - h) / 2;
        using var pen = new Pen(ink, Math.Max(1f, h / 34f)) { LineJoin = LineJoin.Round };
        void Box(float left, float top, float width, float height) => g.DrawRectangle(pen, x + w * left, y + h * top, w * width, h * height);
        void Stroke(params float[] p) { for (int i = 0; i + 3 < p.Length; i += 2) g.DrawLine(pen, x + w * p[i], y + h * p[i + 1], x + w * p[i + 2], y + h * p[i + 3]); }
        Box(0, 0, 1, 1);
        switch (type)
        {
            case "postcard": Stroke(.52f, .14f, .52f, .86f); Box(.76f, .12f, .15f, .28f); Stroke(.6f, .56f, .91f, .56f); Stroke(.6f, .7f, .91f, .7f); Stroke(.6f, .84f, .8f, .84f); break;
            case "correspondenceCard": Box(.8f, .1f, .13f, .24f); Stroke(.09f, .22f, .5f, .22f); Stroke(.09f, .44f, .91f, .44f); Stroke(.09f, .6f, .91f, .6f); Stroke(.09f, .76f, .66f, .76f); break;
            case "photograph": Box(.07f, .1f, .86f, .8f); Stroke(.07f, .78f, .34f, .4f, .52f, .64f, .66f, .48f, .93f, .78f); g.DrawEllipse(pen, x + w * .7f, y + h * .19f, h * .16f, h * .16f); break;
            case "letter": Stroke(.14f, .16f, .5f, .16f); for (float line = .32f; line < .8f; line += .13f) Stroke(.14f, line, .86f, line); Stroke(.56f, .86f, .64f, .8f, .7f, .88f, .84f, .82f); break;
            case "invoice": Stroke(.14f, .13f, .6f, .13f); Box(.14f, .3f, .72f, .42f); Stroke(.14f, .44f, .86f, .44f); Stroke(.14f, .58f, .86f, .58f); Stroke(.62f, .3f, .62f, .72f); Stroke(.5f, .85f, .86f, .85f); break;
            default: Stroke(.14f, .2f, .86f, .2f); Stroke(.14f, .8f, .86f, .8f); using (var font = new Font("Segoe UI", Math.Max(4, h * .34f), FontStyle.Bold, GraphicsUnit.Pixel)) using (var brush = new SolidBrush(ink)) using (var centre = new StringFormat { Alignment = StringAlignment.Center, LineAlignment = StringAlignment.Center }) g.DrawString("?", font, brush, new RectangleF(x, y, w, h), centre); break;
        }
    }
}
