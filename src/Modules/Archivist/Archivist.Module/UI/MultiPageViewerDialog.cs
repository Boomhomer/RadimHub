using System.Drawing.Drawing2D;
using RadimHub.Archivist;
using RadimHub.Controls;

namespace RadimHub.Modules.Archivist.UI;

/// <summary>
/// HER-14-04: specialized multi-page document viewer supporting Single Page, Spread (Dvoustrana),
/// Accordion Panel &amp; Virtual Unfolded Strip (Leporelo – rozvinutý pás with explicit A/B side order), and Attachments.
/// Virtualized rendering: decodes only visible pages/panels without loading full-res scans of an entire book into RAM.
/// </summary>
internal sealed class MultiPageViewerDialog : ArchivistDialog
{
    public enum ViewMode { Single, Spread, AccordionStrip, Attachments }

    private DocumentOverview _overview;
    private readonly GalleryViewerContext? _context;
    private readonly string _catalogName;
    private readonly string? _mediaFolder;
    private readonly ThumbnailManager? _thumbs;
    private readonly ArchivistImageService? _imageService;

    private readonly FluentButton _btnPrevRecord = new() { Name = "ViewerPrevRecord", Text = "« Záznam", AccessibleName = "Předchozí záznam (Ctrl+šipka vlevo)", Size = new(104, 30) };
    private readonly FluentButton _btnNextRecord = new() { Name = "ViewerNextRecord", Text = "Záznam »", AccessibleName = "Další záznam (Ctrl+šipka vpravo)", Size = new(104, 30) };
    private readonly Label _recordPosition = new() { Name = "ViewerRecordPosition", AutoSize = true, UseMnemonic = false, Margin = new(8, 6, 8, 0) };
    private readonly FluentButton _btnSingle = new() { Name = "ViewerModeSingle", Text = "Jedna stránka", Size = new(122, 32) };
    private readonly FluentButton _btnSpread = new() { Name = "ViewerModeSpread", Text = "Dvoustrana", Size = new(106, 32) };
    private readonly FluentButton _btnStrip = new() { Name = "ViewerModeStrip", Text = "Rozvinutý pás", Size = new(122, 32) };
    private readonly FluentButton _btnSideSwitch = new() { Name = "ViewerAccordionSide", Text = "Strana A", Size = new(96, 32) };
    private readonly FluentButton _btnAttachments = new() { Name = "ViewerModeAttachments", Text = "Přílohy", Size = new(90, 32) };
    private readonly FluentButton _btnPrev = new() { Name = "ViewerPrev", Text = "‹ Předchozí", Size = new(106, 32) };
    private readonly FluentButton _btnNext = new() { Name = "ViewerNext", Text = "Další ›", Size = new(96, 32) };
    private readonly Label _position = new() { Name = "ViewerPosition", AutoSize = true, UseMnemonic = false, Margin = new(8, 8, 8, 0) };
    private readonly ViewerCanvas _canvas = new() { Name = "ViewerCanvas", Dock = DockStyle.Fill };
    private readonly PageFilmstripView _filmstrip = new() { Dock = DockStyle.Bottom, Height = 136, AllowReorder = false };
    private readonly FluentButton _close = new() { Name = "ViewerClose", Text = "Zavřít", Size = new(88, 32), DialogResult = DialogResult.OK };

    private ViewMode _mode;
    private bool _accordionSideB;
    private int _index;
    private CancellationTokenSource? _loadCts;

    public MultiPageViewerDialog(
        DialogTheme look,
        DocumentOverview overview,
        string title,
        string catalogName,
        string? mediaFolder,
        ThumbnailManager? thumbs,
        ArchivistImageService? imageService,
        GalleryViewerContext? context = null)
        : base("ArchivistMultiPageViewer", $"{title} — prohlížeč dokumentu", look, new(1100, 720), sizable: true)
    {
        (_overview, _context, _catalogName, _mediaFolder, _thumbs, _imageService) = (overview, context, catalogName, mediaFolder, thumbs, imageService);
        MinimumSize = new(820, 560);
        _filmstrip.Attach(thumbs);
        _filmstrip.ApplyTheme(look);
        _canvas.ApplyTheme(look);

        if (_context != null)
        {
            var recordBar = new FlowLayoutPanel { Name = "ViewerRecordBar", Dock = DockStyle.Top, AutoSize = true, WrapContents = true, Margin = Padding.Empty, Padding = new(0, 0, 0, 6), BackColor = look.Tokens.Canvas };
            recordBar.Controls.AddRange([_btnPrevRecord, _recordPosition, _btnNextRecord]);
            Row(recordBar);
            _recordPosition.ForeColor = look.Tokens.Text;
            foreach (var b in (FluentButton[])[_btnPrevRecord, _btnNextRecord]) look.Apply(b, look.Tokens.Canvas);
            _btnPrevRecord.Click += (_, _) => MoveRecord(-1);
            _btnNextRecord.Click += (_, _) => MoveRecord(+1);
        }

        var bar = new FlowLayoutPanel { Dock = DockStyle.Top, AutoSize = true, WrapContents = true, Margin = Padding.Empty, Padding = new(0, 0, 0, 6) };
        bar.Controls.AddRange([_btnSingle, _btnSpread, _btnStrip, _btnSideSwitch, _btnAttachments, _btnPrev, _btnNext, _position]);

        Row(bar);
        Row(_canvas, fill: true);
        Row(_filmstrip);
        Buttons(_close);
        CancelButton = _close;

        var t = look.Tokens;
        bar.BackColor = t.Canvas;
        _position.ForeColor = t.Text;
        foreach (var b in (FluentButton[])[_btnSingle, _btnSpread, _btnStrip, _btnSideSwitch, _btnAttachments, _btnPrev, _btnNext, _close])
            look.Apply(b, t.Canvas);

        _btnSingle.Click += (_, _) => SetMode(ViewMode.Single);
        _btnSpread.Click += (_, _) => SetMode(ViewMode.Spread);
        _btnStrip.Click += (_, _) => SetMode(ViewMode.AccordionStrip);
        _btnSideSwitch.Click += (_, _) => { _accordionSideB = !_accordionSideB; _btnSideSwitch.Text = _accordionSideB ? "Strana B" : "Strana A"; Render(); };
        _btnAttachments.Click += (_, _) => SetMode(ViewMode.Attachments);
        _btnPrev.Click += (_, _) => Step(-1);
        _btnNext.Click += (_, _) => Step(+1);
        _filmstrip.CurrentChanged += i => { _index = i; Render(); };

        KeyPreview = true;
        LoadOverview(overview, context?.CurrentTitle ?? title);
        Ready();
    }

    internal ViewMode Mode => _mode;
    internal int ActiveIndex => _index;
    internal bool AccordionSideB => _accordionSideB;
    internal int RecordIndex => _context?.Index ?? 0;
    internal int RecordCount => _context?.Count ?? 1;
    internal string? CurrentRecordId => _context?.Current.Id;
    internal string RecordPositionText => _recordPosition.Text;
    internal bool CanPreviousRecord => _btnPrevRecord.Enabled;
    internal bool CanNextRecord => _btnNextRecord.Enabled;

    protected override bool ProcessCmdKey(ref Message msg, Keys keyData)
    {
        switch (keyData)
        {
            case Keys.Control | Keys.Left: MoveRecord(-1); return true;
            case Keys.Control | Keys.Right: MoveRecord(+1); return true;
            case Keys.Left: Step(-1); return true;
            case Keys.Right: Step(+1); return true;
            default: return base.ProcessCmdKey(ref msg, keyData);
        }
    }

    internal bool MoveRecord(int delta)
    {
        if (_context == null || !_context.Move(delta)) return false;
        var entry = _context.Current;
        LoadOverview(DocumentStructure.Read(entry.Item), _context.CurrentTitle);
        return true;
    }

    private void LoadOverview(DocumentOverview overview, string title)
    {
        _overview = overview;
        _accordionSideB = false;
        _btnSideSwitch.Text = "Strana A";
        _btnSpread.Visible = overview.IsSpreadCapable;
        _btnStrip.Visible = overview.IsAccordion;
        _btnSideSwitch.Visible = HasBacks;
        _btnAttachments.Visible = overview.AttachmentPages.Count > 0;
        if (_context != null)
        {
            _btnPrevRecord.Enabled = _context.CanPrevious;
            _btnNextRecord.Enabled = _context.CanNext;
            _recordPosition.Text = $"{_context.PositionText} · {title}";
            Text = $"{title} ({_context.PositionText}) — prohlížeč dokumentu";
            foreach (var b in (FluentButton[])[_btnPrevRecord, _btnNextRecord]) Look.Apply(b, Look.Tokens.Canvas);
        }
        else
        {
            Text = $"{title} — prohlížeč dokumentu";
        }
        _mode = overview.IsAccordion ? ViewMode.AccordionStrip : overview.IsSpreadCapable ? ViewMode.Spread : ViewMode.Single;
        SetMode(_mode);
    }

    internal void SetMode(ViewMode mode)
    {
        _mode = mode;
        _index = 0;
        var stripPages = mode == ViewMode.Attachments ? _overview.AttachmentPages : _overview.MainPages;
        _filmstrip.SetPages(stripPages, _catalogName, _mediaFolder);
        _btnSingle.Primary = mode == ViewMode.Single;
        _btnSpread.Primary = mode == ViewMode.Spread;
        _btnStrip.Primary = mode == ViewMode.AccordionStrip;
        _btnAttachments.Primary = mode == ViewMode.Attachments;
        foreach (var b in (FluentButton[])[_btnSingle, _btnSpread, _btnStrip, _btnAttachments]) Look.Apply(b, Look.Tokens.Canvas);
        Render();
    }

    private void Step(int delta)
    {
        int count = _mode switch
        {
            ViewMode.Spread => SpreadCount(),
            ViewMode.Attachments => _overview.AttachmentPages.Count,
            _ => _overview.MainPages.Count
        };
        if (count <= 0) return;
        _index = Math.Clamp(_index + delta, 0, count - 1);
        if (_mode is ViewMode.Single or ViewMode.Attachments) _filmstrip.SelectIndex(_index, notify: false);
        Render();
    }

    /// <summary>1.7.0: a fold printed on one side only has no backs to switch to.</summary>
    private bool HasBacks => _overview.IsAccordion && _overview.Panels.Any(p => p.SideB != null);

    private int SpreadCount()
    {
        int n = _overview.MainPages.Count;
        if (n <= 1) return n;
        // Standalone front cover (index 0), then pairs (1,2), (3,4)... and optional standalone back cover
        return 1 + (n - 1 + 1) / 2;
    }

    private IReadOnlyList<DocumentPageView?> CurrentSpreadPages()
    {
        var pages = _overview.MainPages;
        if (pages.Count == 0) return [];
        if (_index == 0) return [pages[0]]; // Front cover standalone
        int leftIdx = 1 + (_index - 1) * 2;
        int rightIdx = leftIdx + 1;
        if (leftIdx >= pages.Count) return [];
        if (rightIdx >= pages.Count) return [pages[leftIdx]]; // Back cover standalone
        return [pages[leftIdx], pages[rightIdx]];
    }

    private IReadOnlyList<DocumentPageView?> CurrentAccordionStripPages()
    {
        var panels = _overview.Panels;
        IEnumerable<DocumentPanelView> ordered = _accordionSideB && _overview.AccordionBackOrder == "reverse"
            ? panels.Reverse()
            : panels;
        return [.. ordered.Select(p => _accordionSideB ? p.SideB : p.SideA)];
    }

    private void Render()
    {
        _loadCts?.Cancel();
        _loadCts?.Dispose();
        _loadCts = new CancellationTokenSource();
        var token = _loadCts.Token;

        IReadOnlyList<DocumentPageView?> slots;
        if (_mode == ViewMode.AccordionStrip)
        {
            slots = CurrentAccordionStripPages();
            _position.Text = !HasBacks ? CatalogText.Count(_overview.Panels.Count, "panel", "panely", "panelů") : $"{_overview.Panels.Count} panelů · {(_accordionSideB ? "Strana B" : "Strana A")} ({(_accordionSideB && _overview.AccordionBackOrder == "reverse" ? "obrácené pořadí" : "pořadí 1 → N")})";
        }
        else if (_mode == ViewMode.Spread)
        {
            slots = CurrentSpreadPages();
            _position.Text = $"Rozvržení {_index + 1} / {Math.Max(1, SpreadCount())}";
        }
        else
        {
            var list = _mode == ViewMode.Attachments ? _overview.AttachmentPages : _overview.MainPages;
            slots = list.Count > 0 ? [list[Math.Clamp(_index, 0, list.Count - 1)]] : [];
            _position.Text = list.Count > 0 ? $"Strana {_index + 1} / {list.Count} · {list[Math.Clamp(_index, 0, list.Count - 1)].Label}" : "Žádné strany";
        }

        _canvas.ShowSlots(slots, _mode == ViewMode.AccordionStrip, _mediaFolder, _imageService, token);
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing && _loadCts != null) { _loadCts.Cancel(); _loadCts.Dispose(); _loadCts = null; }
        base.Dispose(disposing);
    }

    /// <summary>Owner-drawn virtualized canvas for single page, spread, and horizontal accordion strip.</summary>
    private sealed class ViewerCanvas : Control
    {
        private DialogTheme _look = new(true);
        private IReadOnlyList<DocumentPageView?> _slots = [];
        private readonly Dictionary<int, Bitmap> _bitmaps = [];
        private bool _stripMode;
        private int _scrollX;

        public ViewerCanvas()
        {
            DoubleBuffered = true;
            SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.UserPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true);
        }

        public void ApplyTheme(DialogTheme look) { _look = look; BackColor = DetailLook.Stage(look); Invalidate(); }

        public void ShowSlots(IReadOnlyList<DocumentPageView?> slots, bool stripMode, string? folder, ArchivistImageService? svc, CancellationToken token)
        {
            ClearBitmaps();
            _slots = slots;
            _stripMode = stripMode;
            _scrollX = 0;
            Invalidate();
            if (svc == null || string.IsNullOrWhiteSpace(folder)) return;
            int maxEdge = stripMode ? LogicalToDeviceUnits(480) : LogicalToDeviceUnits(1280);
            for (int i = 0; i < slots.Count; i++)
            {
                int idx = i;
                var page = slots[idx];
                if (page == null || !page.HasScan) continue;
                _ = Task.Run(async () =>
                {
                    try
                    {
                        var dec = await svc.DecodeFileAsync(folder, page.RelativePath, maxEdge, false, token).ConfigureAwait(false);
                        if (!dec.Succeeded || token.IsCancellationRequested || IsDisposed) return;
                        using var ms = new MemoryStream(dec.Bytes!);
                        using var img = Image.FromStream(ms);
                        var bmp = new Bitmap(img);
                        if (IsDisposed || token.IsCancellationRequested) { bmp.Dispose(); return; }
                        BeginInvoke(() =>
                        {
                            if (IsDisposed || token.IsCancellationRequested) { bmp.Dispose(); return; }
                            if (_bitmaps.TryGetValue(idx, out var old)) old.Dispose();
                            _bitmaps[idx] = bmp;
                            Invalidate();
                        });
                    }
                    catch (OperationCanceledException) { }
                    catch (Exception) { }
                }, token);
            }
        }

        protected override void OnMouseWheel(MouseEventArgs e)
        {
            base.OnMouseWheel(e);
            if (_stripMode && _slots.Count > 0)
            {
                int panelW = LogicalToDeviceUnits(240) + LogicalToDeviceUnits(10);
                int max = Math.Max(0, _slots.Count * panelW - ClientSize.Width + LogicalToDeviceUnits(24));
                _scrollX = Math.Clamp(_scrollX - Math.Sign(e.Delta) * LogicalToDeviceUnits(120), 0, max);
                Invalidate();
            }
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            var g = e.Graphics;
            var t = _look.Tokens;
            g.Clear(DetailLook.Stage(_look));
            if (_slots.Count == 0)
            {
                TextRenderer.DrawText(g, "Žádné strany k zobrazení.", Font, ClientRectangle, t.Muted, TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPrefix);
                return;
            }
            int pad = LogicalToDeviceUnits(14);
            int gap = LogicalToDeviceUnits(10);
            if (_stripMode)
            {
                int pw = LogicalToDeviceUnits(240);
                int ph = Math.Max(LogicalToDeviceUnits(160), ClientSize.Height - pad * 2);
                for (int i = 0; i < _slots.Count; i++)
                {
                    var box = new Rectangle(pad + i * (pw + gap) - _scrollX, pad, pw, ph);
                    if (box.Right < 0 || box.Left > ClientSize.Width) continue;
                    DrawSlot(g, box, i, _slots[i]);
                }
            }
            else
            {
                int count = _slots.Count;
                int totalW = Math.Max(1, ClientSize.Width - pad * 2 - gap * (count - 1));
                int w = totalW / count;
                int h = Math.Max(1, ClientSize.Height - pad * 2);
                for (int i = 0; i < count; i++)
                    DrawSlot(g, new Rectangle(pad + i * (w + gap), pad, w, h), i, _slots[i]);
            }
        }

        private void DrawSlot(Graphics g, Rectangle box, int idx, DocumentPageView? page)
        {
            var t = _look.Tokens;
            using (var bg = new SolidBrush(t.Panel)) g.FillRectangle(bg, box);
            using (var pen = new Pen(t.Border)) g.DrawRectangle(pen, box);
            int capH = LogicalToDeviceUnits(24);
            var imgBox = new Rectangle(box.X + 4, box.Y + 4, Math.Max(1, box.Width - 8), Math.Max(1, box.Height - capH - 8));
            if (_bitmaps.TryGetValue(idx, out var bmp))
            {
                RecordImageStrip.DrawAspectFit(g, bmp, imgBox);
            }
            else
            {
                string msg = page == null ? "Chybějící strana"
                    : page.Existence == PageExistence.Missing ? $"{page.Label}\n(fyzicky chybí)"
                    : page.HasScan ? "Načítám…" : $"{page.Label}\n(nenaskenováno)";
                TextRenderer.DrawText(g, msg, Font, imgBox, page?.Existence == PageExistence.Missing ? t.Error : t.Muted,
                    TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.WordBreak | TextFormatFlags.NoPrefix);
            }
            string caption = page == null ? "Chybí" : page.Label + (page.Note.Length > 0 ? " · " + page.Note : "");
            TextRenderer.DrawText(g, caption, Font, new Rectangle(box.X + 4, imgBox.Bottom + 2, Math.Max(1, box.Width - 8), capH), t.Text,
                TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis | TextFormatFlags.NoPrefix);
        }

        private void ClearBitmaps()
        {
            foreach (var b in _bitmaps.Values) b.Dispose();
            _bitmaps.Clear();
        }

        protected override void Dispose(bool disposing) { if (disposing) ClearBitmaps(); base.Dispose(disposing); }
    }
}
