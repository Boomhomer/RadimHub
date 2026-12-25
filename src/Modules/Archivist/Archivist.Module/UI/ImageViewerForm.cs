using System.Drawing.Drawing2D;
using RadimHub.Archivist;
using RadimHub.Controls;

namespace RadimHub.Modules.Archivist.UI;

/// <summary>
/// Native full-size image viewer for Heritage (AR-06A-05 + HER-150 Continuous Gallery Viewer).
/// Supports zoom (10%–800%, mouse wheel &amp; buttons), drag panning, fit-to-window, 1:1 actual pixels,
/// switching sides/components/pages (Left/Right) independently of switching records in the active filtered &amp; sorted
/// gallery context (Ctrl+Left / Ctrl+Right &amp; record bar buttons) with bounded background preloading of neighbors.
/// Read-only: never edits originals or catalogue data.
/// </summary>
internal sealed class ImageViewerForm : Form
{
    private const int ViewerMaxEdge = 4096;
    private const float MinZoom = 0.1f, MaxZoom = 8.0f;
    private const int MaxPrefetchEntries = 4;

    private readonly ArchivistImageService _images;
    private readonly string? _mediaFolder;
    private readonly GalleryViewerContext? _context;
    private readonly DialogTheme _look;
    private IReadOnlyList<RecordImageSlot> _slots;
    private string _recordTitle;

    // Top record navigation strip (visible when Continuous Gallery Viewer context is provided)
    private readonly Panel _recordBar = new() { Name = "ViewerRecordBar", Dock = DockStyle.Top, Height = 40, Padding = new(10, 4, 10, 4) };
    private readonly FluentButton _prevRecord = new() { Name = "ViewerPrevRecord", Text = "« Předchozí záznam", AccessibleName = "Předchozí záznam (Ctrl+šipka vlevo)", Size = new(156, 30) };
    private readonly FluentButton _nextRecord = new() { Name = "ViewerNextRecord", Text = "Další záznam »", AccessibleName = "Další záznam (Ctrl+šipka vpravo)", Size = new(136, 30) };
    private readonly Label _recordPosition = new() { Name = "ViewerRecordPosition", AutoSize = true, UseMnemonic = false, Margin = new(10, 6, 8, 0) };
    private readonly Label _recordTitleLabel = new() { Name = "ViewerRecordTitle", AutoSize = false, AutoEllipsis = true, UseMnemonic = false, TextAlign = ContentAlignment.MiddleLeft };

    // Image side/page & zoom toolbar
    private readonly Panel _toolbar = new() { Dock = DockStyle.Top, Height = 44, Padding = new(10, 5, 10, 5) };
    private readonly FlowLayoutPanel _navFlow = new() { Dock = DockStyle.Left, AutoSize = true, WrapContents = false, Margin = Padding.Empty };
    private readonly FlowLayoutPanel _zoomFlow = new() { Dock = DockStyle.Right, AutoSize = true, WrapContents = false, Margin = Padding.Empty };
    private readonly FluentButton _prev = new() { Name = "ViewerPrev", Text = "‹ Předchozí", AccessibleName = "Předchozí strana obrázku", Size = new(104, 32) };
    private readonly FluentButton _next = new() { Name = "ViewerNext", Text = "Další ›", AccessibleName = "Další strana obrázku", Size = new(90, 32) };
    private readonly Label _info = new() { Name = "ViewerInfo", AutoSize = true, UseMnemonic = false, Margin = new(10, 7, 10, 0) };
    private readonly FluentButton _zoomOut = new() { Name = "ViewerZoomOut", Text = "−", AccessibleName = "Oddálit", Size = new(34, 32) };
    private readonly Label _zoomLabel = new() { Name = "ViewerZoomLabel", AutoSize = true, UseMnemonic = false, Margin = new(6, 7, 6, 0) };
    private readonly FluentButton _zoomIn = new() { Name = "ViewerZoomIn", Text = "+", AccessibleName = "Přiblížit", Size = new(34, 32) };
    private readonly FluentButton _fitBtn = new() { Name = "ViewerFit", Text = "Přizpůsobit", Size = new(96, 32) };
    private readonly FluentButton _actualBtn = new() { Name = "ViewerActual", Text = "1:1", Size = new(46, 32) };
    private readonly FluentButton _closeBtn = new() { Name = "ViewerClose", Text = "Zavřít", Size = new(74, 32) };
    private readonly ViewerCanvas _canvas = new() { Dock = DockStyle.Fill };
    private readonly ToolTip _tips = new();
    private readonly Font _boldFont;

    private readonly Dictionary<string, DecodedImage> _prefetch = new(StringComparer.Ordinal);
    private readonly LinkedList<string> _prefetchOrder = [];
    private readonly Lock _prefetchLock = new();

    private int _index;
    private CancellationTokenSource? _loadCts;
    private CancellationTokenSource? _prefetchCts;
    private Bitmap? _bitmap;
    private string _statusMessage = "Načítám obrázek…";
    private int _srcW, _srcH;
    private bool _fitMode = true;
    private float _zoom = 1f;
    private PointF _pan = PointF.Empty;
    private bool _dragging;
    private Point _dragStart;
    private PointF _panStart;

    public ImageViewerForm(DialogTheme look, ArchivistImageService images, string? mediaFolder, string recordTitle, IReadOnlyList<RecordImageSlot> slots, int startIndex = 0, GalleryViewerContext? context = null)
    {
        _look = look;
        _images = images;
        _mediaFolder = mediaFolder;
        _context = context;
        _recordTitle = context?.CurrentTitle ?? recordTitle;
        _slots = slots;
        _index = Math.Clamp(startIndex, 0, Math.Max(0, slots.Count - 1));

        Name = "ArchivistImageViewer";
        StartPosition = FormStartPosition.CenterParent;
        Size = new(1080, 760);
        MinimumSize = new(680, 460);
        KeyPreview = true;
        Font = new Font("Segoe UI", 9.5f);
        _boldFont = new Font(Font, FontStyle.Bold);
        _recordPosition.Font = _boldFont;
        _recordTitleLabel.Font = Font;

        _recordBar.Visible = _context != null;
        _recordBar.Controls.AddRange([_prevRecord, _recordPosition, _recordTitleLabel, _nextRecord]);
        _recordBar.SizeChanged += (_, _) => LayoutRecordBar();

        _navFlow.Controls.AddRange([_prev, _next, _info]);
        _zoomFlow.Controls.AddRange([_zoomOut, _zoomLabel, _zoomIn, _fitBtn, _actualBtn, _closeBtn]);
        _toolbar.Controls.Add(_navFlow);
        _toolbar.Controls.Add(_zoomFlow);
        Controls.Add(_canvas);
        Controls.Add(_toolbar);
        Controls.Add(_recordBar);

        _prevRecord.Click += (_, _) => MoveRecord(-1);
        _nextRecord.Click += (_, _) => MoveRecord(+1);
        _prev.Click += (_, _) => Go(_index - 1);
        _next.Click += (_, _) => Go(_index + 1);
        _zoomIn.Click += (_, _) => SetZoom(_zoom * 1.25f);
        _zoomOut.Click += (_, _) => SetZoom(_zoom / 1.25f);
        _fitBtn.Click += (_, _) => { _fitMode = true; _pan = PointF.Empty; UpdateZoomState(); _canvas.Invalidate(); };
        _actualBtn.Click += (_, _) => { _fitMode = false; _zoom = 1f; _pan = PointF.Empty; UpdateZoomState(); _canvas.Invalidate(); };
        _closeBtn.Click += (_, _) => Close();

        _tips.SetToolTip(_prevRecord, "Předchozí záznam v aktuálním seznamu (Ctrl+←)");
        _tips.SetToolTip(_nextRecord, "Další záznam v aktuálním seznamu (Ctrl+→)");
        _tips.SetToolTip(_prev, "Předchozí strana / obrázek záznamu (←)");
        _tips.SetToolTip(_next, "Další strana / obrázek záznamu (→)");

        _canvas.Paint += PaintCanvas;
        _canvas.MouseWheel += CanvasWheel;
        _canvas.MouseDown += CanvasMouseDown;
        _canvas.MouseMove += CanvasMouseMove;
        _canvas.MouseUp += (_, _) => { _dragging = false; _canvas.Cursor = _bitmap != null && !_fitMode ? Cursors.SizeAll : Cursors.Default; };
        _canvas.Resize += (_, _) => { if (_fitMode) { UpdateZoomState(); _canvas.Invalidate(); } };

        UpdateWindowAndRecordBar();
        ApplyTheme();
        Shown += (_, _) => { LayoutRecordBar(); _ = LoadCurrentAsync(); };
    }

    internal int CurrentIndex => _index;
    internal int RecordIndex => _context?.Index ?? 0;
    internal int RecordCount => _context?.Count ?? 1;
    internal string? CurrentRecordId => _context?.Current.Id;
    internal string RecordPositionText => _recordPosition.Text;
    internal string RecordTitleText => _recordTitle;
    internal bool CanPreviousRecord => _prevRecord.Enabled;
    internal bool CanNextRecord => _nextRecord.Enabled;
    internal bool FitMode => _fitMode;
    internal float Zoom => _zoom;
    internal bool HasImage => _bitmap != null;
    internal string StatusMessage => _statusMessage;
    internal string SlotInfoText => _info.Text;
    internal int PrefetchCachedCount { get { lock (_prefetchLock) return _prefetch.Count; } }

    private void LayoutRecordBar()
    {
        if (!_recordBar.Visible) return;
        int pad = LogicalToDeviceUnits(10), gap = LogicalToDeviceUnits(10);
        int h = LogicalToDeviceUnits(30), top = (_recordBar.ClientSize.Height - h) / 2;
        int w = _recordBar.ClientSize.Width;
        int prevW = LogicalToDeviceUnits(156), nextW = LogicalToDeviceUnits(136);
        _prevRecord.SetBounds(pad, top, prevW, h);
        _nextRecord.SetBounds(Math.Max(pad + prevW + gap, w - pad - nextW), top, nextW, h);
        int posW = TextRenderer.MeasureText(_recordPosition.Text, _recordPosition.Font).Width + LogicalToDeviceUnits(8);
        int posX = _prevRecord.Right + gap;
        _recordPosition.SetBounds(posX, top + LogicalToDeviceUnits(5), posW, h - LogicalToDeviceUnits(6));
        int titleX = _recordPosition.Right + LogicalToDeviceUnits(6);
        int titleW = Math.Max(0, _nextRecord.Left - gap - titleX);
        _recordTitleLabel.SetBounds(titleX, top, titleW, h);
    }

    private void ApplyTheme()
    {
        var t = _look.Tokens;
        BackColor = t.Canvas;
        ForeColor = t.Text;
        _recordBar.BackColor = t.Raised;
        _recordPosition.ForeColor = t.Text;
        _recordTitleLabel.ForeColor = t.Muted;
        _toolbar.BackColor = t.Panel;
        _navFlow.BackColor = _zoomFlow.BackColor = t.Panel;
        _info.ForeColor = t.Text;
        _zoomLabel.ForeColor = t.Muted;
        _canvas.BackColor = _look.Dark ? Color.FromArgb(14, 18, 26) : Color.FromArgb(236, 240, 246);
        foreach (var b in (FluentButton[])[_prevRecord, _nextRecord]) _look.Apply(b, t.Raised);
        foreach (var b in (FluentButton[])[_prev, _next, _zoomOut, _zoomIn, _fitBtn, _actualBtn, _closeBtn])
            _look.Apply(b, t.Panel);
    }

    protected override bool ProcessCmdKey(ref Message msg, Keys keyData)
    {
        switch (keyData)
        {
            case Keys.Escape: Close(); return true;
            case Keys.Control | Keys.Left: MoveRecord(-1); return true;
            case Keys.Control | Keys.Right: MoveRecord(+1); return true;
            case Keys.Left or Keys.PageUp: Go(_index - 1); return true;
            case Keys.Right or Keys.PageDown: Go(_index + 1); return true;
            case Keys.Add or Keys.Oemplus: SetZoom(_zoom * 1.25f); return true;
            case Keys.Subtract or Keys.OemMinus: SetZoom(_zoom / 1.25f); return true;
            case Keys.D0 or Keys.NumPad0: _fitMode = true; _pan = PointF.Empty; UpdateZoomState(); _canvas.Invalidate(); return true;
            case Keys.D1 or Keys.NumPad1: _fitMode = false; _zoom = 1f; _pan = PointF.Empty; UpdateZoomState(); _canvas.Invalidate(); return true;
            default: return base.ProcessCmdKey(ref msg, keyData);
        }
    }

    /// <summary>Navigates to the previous (-1) or next (+1) record in the active filtered &amp; sorted context. No wrap-around.</summary>
    internal bool MoveRecord(int delta)
    {
        if (_context == null || !_context.Move(delta)) return false;
        var entry = _context.Current;
        _recordTitle = _context.CurrentTitle;
        _slots = RecordImageStrip.ExtractSlots(entry.Item);
        _index = 0;
        UpdateWindowAndRecordBar();
        _ = LoadCurrentAsync();
        return true;
    }

    private void UpdateWindowAndRecordBar()
    {
        if (_context != null)
        {
            _prevRecord.Enabled = _context.CanPrevious;
            _nextRecord.Enabled = _context.CanNext;
            _recordPosition.Text = _context.PositionText;
            _recordTitleLabel.Text = $"·  {_recordTitle}";
            Text = $"{_recordTitle} ({_context.PositionText}) – Prohlížeč obrázků";
            foreach (var b in (FluentButton[])[_prevRecord, _nextRecord]) _look.Apply(b, _look.Tokens.Raised);
            LayoutRecordBar();
        }
        else
        {
            Text = $"{_recordTitle} – Prohlížeč obrázků";
        }
    }

    internal void Go(int index)
    {
        if (_slots.Count == 0) return;
        int next = Math.Clamp(index, 0, _slots.Count - 1);
        if (next == _index && _bitmap != null) return;
        _index = next;
        _ = LoadCurrentAsync();
    }

    private static string SlotKey(RecordImageSlot slot) =>
        !string.IsNullOrWhiteSpace(slot.RelativePath) ? "file:" + slot.RelativePath : "emb:" + slot.Role + ":" + (slot.EmbeddedDataUrl?.Length ?? 0);

    private bool TryTakePrefetch(string key, out DecodedImage decoded)
    {
        lock (_prefetchLock)
            return _prefetch.TryGetValue(key, out decoded!);
    }

    private void PutPrefetch(string key, DecodedImage decoded)
    {
        if (!decoded.Succeeded || decoded.Bytes == null) return;
        lock (_prefetchLock)
        {
            if (_prefetch.ContainsKey(key)) return;
            _prefetch[key] = decoded;
            _prefetchOrder.AddLast(key);
            while (_prefetchOrder.Count > MaxPrefetchEntries)
            {
                string oldest = _prefetchOrder.First!.Value;
                _prefetchOrder.RemoveFirst();
                _prefetch.Remove(oldest);
            }
        }
    }

    private void ScheduleNeighborPrefetch()
    {
        if (_context == null || IsDisposed) return;
        _prefetchCts?.Cancel();
        _prefetchCts?.Dispose();
        var cts = _prefetchCts = new CancellationTokenSource();
        var token = cts.Token;

        var candidates = new List<RecordImageSlot>(2);
        foreach (int offset in new[] { +1, -1 })
        {
            if (_context.Peek(offset) is not { } neighbor) continue;
            var neighborSlots = RecordImageStrip.ExtractSlots(neighbor.Item);
            if (neighborSlots.Count > 0) candidates.Add(neighborSlots[0]);
        }
        if (candidates.Count == 0) return;

        _ = Task.Run(async () =>
        {
            foreach (var slot in candidates)
            {
                if (token.IsCancellationRequested || IsDisposed) return;
                string key = SlotKey(slot);
                if (TryTakePrefetch(key, out _)) continue;
                try
                {
                    DecodedImage decoded = !string.IsNullOrWhiteSpace(slot.RelativePath)
                        ? await _images.DecodeFileAsync(_mediaFolder, slot.RelativePath, ViewerMaxEdge, preferPng: true, token).ConfigureAwait(false)
                        : await _images.DecodeEmbeddedAsync(slot.EmbeddedDataUrl ?? "", ViewerMaxEdge, preferPng: true, token).ConfigureAwait(false);
                    if (!token.IsCancellationRequested && !IsDisposed) PutPrefetch(key, decoded);
                }
                catch (OperationCanceledException) { return; }
                catch (Exception) { }
            }
        }, token);
    }

    internal async Task LoadCurrentAsync()
    {
        _loadCts?.Cancel();
        _loadCts?.Dispose();
        _loadCts = new CancellationTokenSource();
        var token = _loadCts.Token;

        _bitmap?.Dispose();
        _bitmap = null;
        _srcW = _srcH = 0;
        _fitMode = true;
        _pan = PointF.Empty;

        UpdateNavState();
        if (_slots.Count == 0)
        {
            _statusMessage = "Záznam nemá žádné obrázky.";
            UpdateZoomState();
            _canvas.Invalidate();
            ScheduleNeighborPrefetch();
            return;
        }

        var slot = _slots[_index];
        string key = SlotKey(slot);
        DecodedImage decoded;
        if (!TryTakePrefetch(key, out decoded))
        {
            _statusMessage = "Načítám obrázek…";
            _canvas.Invalidate();
            try
            {
                decoded = !string.IsNullOrWhiteSpace(slot.RelativePath)
                    ? await _images.DecodeFileAsync(_mediaFolder, slot.RelativePath, ViewerMaxEdge, preferPng: true, token)
                    : await _images.DecodeEmbeddedAsync(slot.EmbeddedDataUrl ?? "", ViewerMaxEdge, preferPng: true, token);
                PutPrefetch(key, decoded);
            }
            catch (OperationCanceledException) { return; }
        }

        if (IsDisposed || token.IsCancellationRequested) return;

        if (decoded.Succeeded && decoded.Bytes != null)
        {
            try
            {
                using var ms = new MemoryStream(decoded.Bytes, writable: false);
                using var temp = new Bitmap(ms);
                _bitmap = new Bitmap(temp);
                _srcW = decoded.SourceWidth;
                _srcH = decoded.SourceHeight;
                _statusMessage = "";
            }
            catch
            {
                _bitmap?.Dispose();
                _bitmap = null;
                _statusMessage = "Obrázek se nepodařilo zobrazit.";
            }
        }
        else
        {
            _statusMessage = decoded.ErrorMessage ?? RecordImageStrip.StatusText(decoded.Status);
        }

        UpdateNavState();
        UpdateZoomState();
        _canvas.Invalidate();
        ScheduleNeighborPrefetch();
    }

    private void UpdateNavState()
    {
        _prev.Enabled = _index > 0;
        _next.Enabled = _index + 1 < _slots.Count;
        foreach (var b in (FluentButton[])[_prev, _next]) _look.Apply(b, _look.Tokens.Panel);
        if (_slots.Count == 0) { _info.Text = "Žádný obrázek"; return; }
        var slot = _slots[_index];
        string dims = _srcW > 0 ? $" · {_srcW}×{_srcH} px" : "";
        _info.Text = $"{_index + 1} / {_slots.Count} · {slot.Label}{dims}";
    }

    private float ComputeFitZoom()
    {
        if (_bitmap == null || _canvas.ClientSize.Width <= 16 || _canvas.ClientSize.Height <= 16) return 1f;
        float sx = (_canvas.ClientSize.Width - 24f) / _bitmap.Width;
        float sy = (_canvas.ClientSize.Height - 24f) / _bitmap.Height;
        return Math.Clamp(Math.Min(sx, sy), MinZoom, 1f);
    }

    private void SetZoom(float target)
    {
        if (_bitmap == null) return;
        _fitMode = false;
        _zoom = Math.Clamp(target, MinZoom, MaxZoom);
        UpdateZoomState();
        _canvas.Invalidate();
    }

    private void UpdateZoomState()
    {
        if (_fitMode) _zoom = ComputeFitZoom();
        _zoomLabel.Text = _bitmap == null ? "—" : $"{Math.Round(_zoom * 100):0} %";
        _canvas.Cursor = _bitmap != null && !_fitMode ? Cursors.SizeAll : Cursors.Default;
    }

    private void CanvasWheel(object? sender, MouseEventArgs e)
    {
        if (_bitmap == null) return;
        float factor = e.Delta > 0 ? 1.15f : 1f / 1.15f;
        SetZoom(_zoom * factor);
    }

    private void CanvasMouseDown(object? sender, MouseEventArgs e)
    {
        if (e.Button == MouseButtons.Left && _bitmap != null)
        {
            _dragging = true;
            _dragStart = e.Location;
            _panStart = _pan;
            _fitMode = false;
            _canvas.Cursor = Cursors.SizeAll;
        }
    }

    private void CanvasMouseMove(object? sender, MouseEventArgs e)
    {
        if (!_dragging) return;
        _pan = new PointF(_panStart.X + (e.X - _dragStart.X), _panStart.Y + (e.Y - _dragStart.Y));
        _canvas.Invalidate();
    }

    private void PaintCanvas(object? sender, PaintEventArgs e)
    {
        var g = e.Graphics;
        if (_bitmap == null)
        {
            TextRenderer.DrawText(g, _statusMessage, Font, _canvas.ClientRectangle, _look.Tokens.Muted,
                TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.WordBreak | TextFormatFlags.NoPrefix);
            return;
        }

        float z = _fitMode ? ComputeFitZoom() : _zoom;
        float drawW = _bitmap.Width * z;
        float drawH = _bitmap.Height * z;
        float x = (_canvas.ClientSize.Width - drawW) / 2f + _pan.X;
        float y = (_canvas.ClientSize.Height - drawH) / 2f + _pan.Y;

        g.InterpolationMode = z < 1f ? InterpolationMode.HighQualityBicubic : InterpolationMode.NearestNeighbor;
        g.PixelOffsetMode = PixelOffsetMode.Half;
        g.DrawImage(_bitmap, x, y, drawW, drawH);
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing)
        {
            if (_loadCts != null) { _loadCts.Cancel(); _loadCts.Dispose(); _loadCts = null; }
            if (_prefetchCts != null) { _prefetchCts.Cancel(); _prefetchCts.Dispose(); _prefetchCts = null; }
            lock (_prefetchLock) { _prefetch.Clear(); _prefetchOrder.Clear(); }
            _bitmap?.Dispose();
            _bitmap = null;
            _tips.Dispose();
            _boldFont.Dispose();
        }
        base.Dispose(disposing);
    }

    private sealed class ViewerCanvas : Panel
    {
        public ViewerCanvas() => SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.UserPaint | ControlStyles.ResizeRedraw, true);
    }
}
