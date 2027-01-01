using System.ComponentModel;
using System.Drawing.Drawing2D;
using RadimHub.Controls;
using RadimHub.PdfProcessing;

namespace RadimHub.Modules.PdfConverter.UI;

/// <summary>
/// Scribe 0.3.0: interactive single-PDF page editor (thumbnails, reorder via drag or Alt+arrows, rotate CW/CCW,
/// remove, extract selected, Undo/Redo). Never modifies the original PDF file.
/// </summary>
internal sealed class ScribePageEditorView : Panel
{
    private readonly Panel _toolbar = new() { Name = "ScribePageToolbar", TabStop = false };
    private readonly FluentButton _openBtn = new() { Name = "ScribePageOpen", Text = "Otevřít PDF…", AccessibleName = "Otevřít PDF k úpravě stránek" };
    private readonly FluentButton _saveBtn = new() { Name = "ScribePageSave", Text = "Uložit jako nové PDF", Primary = true, AccessibleName = "Uložit upravené PDF do nového souboru" };
    private readonly FluentButton _rotLeftBtn = new() { Name = "ScribePageRotLeft", Text = "↺ Vlevo", AccessibleName = "Otočit vybrané stránky vlevo o 90°" };
    private readonly FluentButton _rotRightBtn = new() { Name = "ScribePageRotRight", Text = "↻ Vpravo", AccessibleName = "Otočit vybrané stránky vpravo o 90°" };
    private readonly FluentButton _removeBtn = new() { Name = "ScribePageRemove", Text = "Odebrat", AccessibleName = "Odebrat vybrané stránky" };
    private readonly FluentButton _extractBtn = new() { Name = "ScribePageExtract", Text = "Vytáhnout vybrané", AccessibleName = "Uložit vybrané stránky do nového PDF" };
    private readonly FluentButton _undoBtn = new() { Name = "ScribePageUndo", Text = "Zpět", AccessibleName = "Vrátit poslední úpravu stránek (Ctrl+Z)" };
    private readonly FluentButton _redoBtn = new() { Name = "ScribePageRedo", Text = "Znovu", AccessibleName = "Znovu provést vrácenou úpravu (Ctrl+Y)" };
    private readonly Label _summary = new() { Name = "ScribePageSummary", AutoEllipsis = true, UseMnemonic = false, TextAlign = ContentAlignment.MiddleLeft };
    private readonly Label _footer = new() { Name = "ScribePageFooter", Text = "Stránky přesuneš přetažením nebo Alt+šipkami. Původní PDF se nikdy nepřepíše.", AutoEllipsis = true, UseMnemonic = false, TextAlign = ContentAlignment.MiddleLeft };
    private readonly PageGrid _grid = new() { Name = "ScribePageGrid", AccessibleName = "Náhledy stránek PDF" };

    private ScribeLook _look = new(true);
    private string? _sourcePath;
    private string? _sourcePassword;
    private bool _unlockedByPassword;
    private int _originalPageCount;
    private readonly List<PdfPageSpec> _pages = [];
    private readonly Stack<PdfPageSpec[]> _undo = new();
    private readonly Stack<PdfPageSpec[]> _redo = new();
    private readonly Dictionary<int, (float W, float H)> _pageSizes = [];
    private readonly Dictionary<int, Bitmap> _baseThumbs = [];
    private readonly Dictionary<(int Index, int Turns), Bitmap> _rotatedThumbs = [];
    private CancellationTokenSource? _thumbCts;

    public event Action? OpenRequested;
    public event Action? SaveDirectRequested;
    public event Action? ExtractSelectedRequested;
    public event Action? StateChanged;
    public event Action<string[]>? FileDropped;

    public string? SourcePath => _sourcePath;
    public string? SourcePassword => _sourcePassword;
    public bool UnlockedByPassword => _unlockedByPassword;
    public int OriginalPageCount => _originalPageCount;
    public IReadOnlyList<PdfPageSpec> Pages => _pages;
    public IReadOnlyList<PdfPageSpec> SelectedPages => [.. _grid.SelectedIndices.Order().Where(i => i >= 0 && i < _pages.Count).Select(i => _pages[i])];
    public IReadOnlyList<int> SelectedPositions => [.. _grid.SelectedIndices.Order()];
    public bool CanUndo => _undo.Count > 0;
    public bool CanRedo => _redo.Count > 0;

    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    public bool Busy { get; set { if (field == value) return; field = value; UpdateUi(); } }

    public ScribePageEditorView()
    {
        Name = "ScribePageEditor";
        DoubleBuffered = true;
        AllowDrop = true;
        _toolbar.Controls.AddRange([_openBtn, _saveBtn, _rotLeftBtn, _rotRightBtn, _removeBtn, _extractBtn, _undoBtn, _redoBtn]);
        Controls.AddRange([_toolbar, _summary, _grid, _footer]);

        _openBtn.Click += (_, _) => OpenRequested?.Invoke();
        _saveBtn.Click += (_, _) => SaveDirectRequested?.Invoke();
        _extractBtn.Click += (_, _) => ExtractSelectedRequested?.Invoke();
        _rotLeftBtn.Click += (_, _) => RotateSelected(-1);
        _rotRightBtn.Click += (_, _) => RotateSelected(1);
        _removeBtn.Click += (_, _) => RemoveSelected();
        _undoBtn.Click += (_, _) => Undo();
        _redoBtn.Click += (_, _) => Redo();

        _grid.SelectionChanged += UpdateUi;
        _grid.MoveRequested += ReorderSelected;
        _grid.KeyCommand += OnGridKey;
        _grid.FileDropped += paths => FileDropped?.Invoke(paths);

        ApplyTheme(_look);
        UpdateUi();
    }

    public void ApplyTheme(ScribeLook look)
    {
        _look = look;
        BackColor = look.Tokens.Canvas;
        _toolbar.BackColor = look.Tokens.Canvas;
        _summary.BackColor = _footer.BackColor = look.Tokens.Canvas;
        _summary.ForeColor = _footer.ForeColor = look.Tokens.Muted;
        foreach (FluentButton b in (FluentButton[])[_openBtn, _saveBtn, _rotLeftBtn, _rotRightBtn, _removeBtn, _extractBtn, _undoBtn, _redoBtn])
            look.Apply(b);
        _grid.ApplyTheme(look);
        Invalidate(true);
    }

    /// <summary>Loads one PDF document (already verified readable with <paramref name="password"/>) and begins progressive thumbnail rendering.</summary>
    public void LoadDocument(string path, string? password, int pageCount, IReadOnlyList<(float W, float H)> sizes, bool unlocked)
    {
        CancelThumbs();
        ClearThumbs();
        _sourcePath = path;
        _sourcePassword = password;
        _unlockedByPassword = unlocked;
        _originalPageCount = pageCount;
        _pages.Clear();
        _pageSizes.Clear();
        _undo.Clear();
        _redo.Clear();
        for (int i = 0; i < pageCount; i++)
        {
            _pages.Add(new PdfPageSpec(i, 0));
            _pageSizes[i] = i < sizes.Count ? sizes[i] : (595f, 842f);
        }
        _grid.SetModel(_pages, _pageSizes, GetThumb);
        _grid.ClearSelection();
        UpdateUi();
        StartThumbnailRendering(path, password, pageCount);
    }

    public void ClearDocument()
    {
        CancelThumbs();
        ClearThumbs();
        _sourcePath = null;
        _sourcePassword = null;
        _unlockedByPassword = false;
        _originalPageCount = 0;
        _pages.Clear();
        _pageSizes.Clear();
        _undo.Clear();
        _redo.Clear();
        _grid.SetModel(_pages, _pageSizes, GetThumb);
        _grid.ClearSelection();
        UpdateUi();
    }

    private void StartThumbnailRendering(string path, string? password, int pageCount)
    {
        var cts = _thumbCts = new CancellationTokenSource();
        CancellationToken token = cts.Token;
        _ = Task.Run(() =>
        {
            try
            {
                using var pdf = new PdfDocument(path, password);
                for (int i = 0; i < pageCount && !token.IsCancellationRequested; i++)
                {
                    byte[] bmpBytes = pdf.RenderThumbnailBmp(i, 190);
                    Bitmap bmp;
                    using (var ms = new MemoryStream(bmpBytes, false))
                    using (var raw = new Bitmap(ms))
                        bmp = new Bitmap(raw); // detached copy independent of stream

                    int idx = i;
                    if (token.IsCancellationRequested || IsDisposed) { bmp.Dispose(); break; }
                    try
                    {
                        BeginInvoke(() =>
                        {
                            if (IsDisposed || token.IsCancellationRequested || _sourcePath != path) { bmp.Dispose(); return; }
                            if (_baseThumbs.TryGetValue(idx, out Bitmap? old)) old.Dispose();
                            _baseThumbs[idx] = bmp;
                            _grid.Invalidate();
                        });
                    }
                    catch (ObjectDisposedException) { bmp.Dispose(); break; }
                    catch (InvalidOperationException) { bmp.Dispose(); break; }
                }
            }
            catch { /* thumbnail failures are non-fatal; placeholder card stays clean */ }
        }, token);
    }

    private Bitmap? GetThumb(PdfPageSpec spec)
    {
        int turns = spec.NormalizedTurns;
        if (!_baseThumbs.TryGetValue(spec.SourcePageIndex, out Bitmap? baseBmp)) return null;
        if (turns == 0) return baseBmp;
        var key = (spec.SourcePageIndex, turns);
        if (_rotatedThumbs.TryGetValue(key, out Bitmap? cached)) return cached;
        var copy = new Bitmap(baseBmp);
        copy.RotateFlip(turns switch
        {
            1 => RotateFlipType.Rotate90FlipNone,
            2 => RotateFlipType.Rotate180FlipNone,
            _ => RotateFlipType.Rotate270FlipNone
        });
        _rotatedThumbs[key] = copy;
        return copy;
    }

    public void SelectPositions(IEnumerable<int> indices)
    {
        _grid.SetSelection(indices);
        UpdateUi();
    }

    public void SelectAll()
    {
        _grid.SetSelection(Enumerable.Range(0, _pages.Count));
        UpdateUi();
    }

    public void RotateSelected(int deltaQuarterTurns)
    {
        if (Busy) return;
        int[] sel = [.. _grid.SelectedIndices.Order()];
        if (sel.Length == 0) return;
        PushUndo();
        foreach (int pos in sel)
            if (pos >= 0 && pos < _pages.Count)
                _pages[pos] = _pages[pos] with { AddedQuarterTurns = (_pages[pos].NormalizedTurns + deltaQuarterTurns + 4) & 3 };
        _grid.Invalidate();
        UpdateUi();
    }

    public void RemoveSelected()
    {
        if (Busy) return;
        int[] sel = [.. _grid.SelectedIndices.Order()];
        if (sel.Length == 0) return;
        PushUndo();
        for (int i = sel.Length - 1; i >= 0; i--)
            if (sel[i] >= 0 && sel[i] < _pages.Count) _pages.RemoveAt(sel[i]);
        _grid.ClearSelection();
        _grid.RefreshLayout();
        UpdateUi();
    }

    public void MoveSelectedStep(int step)
    {
        if (Busy) return;
        int[] sel = [.. _grid.SelectedIndices.Order()];
        if (sel.Length == 0) return;
        if (step < 0 && sel[^1] < sel.Length) return;
        if (step > 0 && sel[0] >= _pages.Count - sel.Length) return;

        PushUndo();
        var selSet = sel.ToHashSet();
        var order = Enumerable.Range(0, _pages.Count).ToList();
        if (step > 0) order.Reverse();
        for (int i = 1; i < order.Count; i++)
            if (selSet.Contains(order[i]) && !selSet.Contains(order[i - 1]))
                (order[i - 1], order[i]) = (order[i], order[i - 1]);
        if (step > 0) order.Reverse();

        var newPages = order.Select(i => _pages[i]).ToList();
        var newSel = new List<int>();
        for (int i = 0; i < order.Count; i++)
            if (selSet.Contains(order[i])) newSel.Add(i);
        _pages.Clear();
        _pages.AddRange(newPages);
        _grid.SetSelection(newSel);
        _grid.RefreshLayout();
        UpdateUi();
    }

    public void ReorderSelected(IReadOnlyList<int> movedIndices, int insertBefore)
    {
        if (Busy || movedIndices.Count == 0) return;
        var movedSet = movedIndices.Where(i => i >= 0 && i < _pages.Count).ToHashSet();
        if (movedSet.Count == 0) return;
        insertBefore = Math.Clamp(insertBefore, 0, _pages.Count);

        var moved = movedIndices.Order().Where(movedSet.Contains).Select(i => _pages[i]).ToList();
        var before = new List<PdfPageSpec>();
        var after = new List<PdfPageSpec>();
        for (int i = 0; i < _pages.Count; i++)
        {
            if (movedSet.Contains(i)) continue;
            if (i < insertBefore) before.Add(_pages[i]);
            else after.Add(_pages[i]);
        }
        var next = new List<PdfPageSpec>(_pages.Count);
        next.AddRange(before);
        next.AddRange(moved);
        next.AddRange(after);
        if (next.SequenceEqual(_pages)) return;

        PushUndo();
        _pages.Clear();
        _pages.AddRange(next);
        _grid.SetSelection(Enumerable.Range(before.Count, moved.Count));
        _grid.RefreshLayout();
        UpdateUi();
    }

    public void Undo()
    {
        if (Busy || _undo.Count == 0) return;
        _redo.Push([.. _pages]);
        _pages.Clear();
        _pages.AddRange(_undo.Pop());
        _grid.ClearSelection();
        _grid.RefreshLayout();
        UpdateUi();
    }

    public void Redo()
    {
        if (Busy || _redo.Count == 0) return;
        _undo.Push([.. _pages]);
        _pages.Clear();
        _pages.AddRange(_redo.Pop());
        _grid.ClearSelection();
        _grid.RefreshLayout();
        UpdateUi();
    }

    private void PushUndo()
    {
        _undo.Push([.. _pages]);
        _redo.Clear();
    }

    private void OnGridKey(Keys keyData)
    {
        if (keyData == (Keys.Control | Keys.A)) SelectAll();
        else if (keyData == (Keys.Control | Keys.Z)) Undo();
        else if (keyData is (Keys.Control | Keys.Y) or (Keys.Control | Keys.Shift | Keys.Z)) Redo();
        else if (keyData == Keys.Delete) RemoveSelected();
        else if (keyData == (Keys.Alt | Keys.Left)) MoveSelectedStep(-1);
        else if (keyData == (Keys.Alt | Keys.Right)) MoveSelectedStep(1);
    }

    private void UpdateUi()
    {
        bool hasDoc = _sourcePath is not null;
        bool hasPages = _pages.Count > 0;
        int sel = _grid.SelectedIndices.Count;
        bool idle = !Busy;

        _openBtn.Enabled = idle;
        _saveBtn.Enabled = idle && hasDoc && hasPages;
        _rotLeftBtn.Enabled = _rotRightBtn.Enabled = _removeBtn.Enabled = _extractBtn.Enabled = idle && sel > 0;
        _undoBtn.Enabled = idle && _undo.Count > 0;
        _redoBtn.Enabled = idle && _redo.Count > 0;

        if (_sourcePath is not { } srcPath)
        {
            _summary.Text = "Žádné PDF není otevřené — klikni na „Otevřít PDF…“ nebo soubor přetáhni sem.";
        }
        else
        {
            string file = Path.GetFileName(srcPath) ?? srcPath;
            string pagesTxt = Czech.Pages(_pages.Count);
            string selTxt = sel > 0 ? $", vybrané {sel}" : "";
            string pwdTxt = _unlockedByPassword ? " · otevřeno heslem (uloží se bez hesla)" : "";
            _summary.Text = $"{file} · {pagesTxt}{selTxt}{pwdTxt}";
        }
        StateChanged?.Invoke();
    }

    protected override void OnLayout(LayoutEventArgs e)
    {
        base.OnLayout(e);
        if (Width < 80 || Height < 80) return;
        int Px(int v) => LogicalToDeviceUnits(v);
        int gap = Px(6), rowH = Px(32), pad = Px(2);

        // Lay out toolbar buttons cleanly with automatic wrapping so narrow 840px and 150% DPI never clip or overlap.
        int x = 0, y = 0, maxW = Math.Max(Px(160), Width);
        FluentButton[] buttons = [_openBtn, _saveBtn, _rotLeftBtn, _rotRightBtn, _removeBtn, _extractBtn, _undoBtn, _redoBtn];
        foreach (FluentButton btn in buttons)
        {
            int bw = Math.Max(Px(64), TextRenderer.MeasureText(btn.Text, btn.Font).Width + Px(20));
            if (x > 0 && x + bw > maxW)
            {
                x = 0;
                y += rowH + gap;
            }
            btn.SetBounds(x, y, Math.Min(bw, maxW), rowH);
            x += bw + gap;
        }
        int barH = y + rowH;
        _toolbar.SetBounds(0, 0, Width, barH);

        int sumY = barH + Px(8), sumH = Px(22);
        _summary.SetBounds(0, sumY, Width, sumH);

        int footH = Px(22), footY = Math.Max(sumY + sumH + Px(20), Height - footH);
        _footer.SetBounds(0, footY, Width, footH);

        int gridY = sumY + sumH + Px(8);
        int gridH = Math.Max(Px(60), footY - gridY - Px(6) - pad);
        _grid.SetBounds(0, gridY, Width, gridH);
    }

    protected override void OnDragEnter(DragEventArgs e)
    {
        base.OnDragEnter(e);
        e.Effect = !Busy && e.Data?.GetDataPresent(DataFormats.FileDrop) == true ? DragDropEffects.Copy : DragDropEffects.None;
    }

    protected override void OnDragDrop(DragEventArgs e)
    {
        base.OnDragDrop(e);
        if (!Busy && e.Data?.GetData(DataFormats.FileDrop) is string[] paths) FileDropped?.Invoke(paths);
    }

    private void CancelThumbs()
    {
        try { _thumbCts?.Cancel(); } catch { }
        _thumbCts?.Dispose();
        _thumbCts = null;
    }

    private void ClearThumbs()
    {
        foreach (Bitmap b in _baseThumbs.Values) b.Dispose();
        foreach (Bitmap b in _rotatedThumbs.Values) b.Dispose();
        _baseThumbs.Clear();
        _rotatedThumbs.Clear();
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing)
        {
            CancelThumbs();
            ClearThumbs();
        }
        base.Dispose(disposing);
    }

    /// <summary>Custom-painted scrollable thumbnail grid with multi-select and drag-to-reorder.</summary>
    private sealed class PageGrid : Panel
    {
        private List<PdfPageSpec> _pages = [];
        private Dictionary<int, (float W, float H)> _sizes = [];
        private Func<PdfPageSpec, Bitmap?> _thumbProvider = _ => null;
        private readonly HashSet<int> _selected = [];
        private int _anchor = -1;
        private ScribeLook _look = new(true);

        // Drag state
        private bool _mouseDown, _dragging;
        private Point _downPoint;
        private int _dragInsert = -1;

        public IReadOnlyCollection<int> SelectedIndices => _selected;
        public event Action? SelectionChanged;
        public event Action<IReadOnlyList<int>, int>? MoveRequested;
        public event Action<Keys>? KeyCommand;
        public event Action<string[]>? FileDropped;

        public PageGrid()
        {
            DoubleBuffered = true;
            AutoScroll = true;
            AllowDrop = true;
            SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw | ControlStyles.Selectable, true);
        }

        public void ApplyTheme(ScribeLook look)
        {
            _look = look;
            BackColor = look.Tokens.Canvas;
            look.ScrollBars(this);
            Invalidate();
        }

        public void SetModel(List<PdfPageSpec> pages, Dictionary<int, (float W, float H)> sizes, Func<PdfPageSpec, Bitmap?> thumbProvider)
        {
            _pages = pages;
            _sizes = sizes;
            _thumbProvider = thumbProvider;
            RefreshLayout();
        }

        public void ClearSelection()
        {
            _selected.Clear();
            _anchor = -1;
            Invalidate();
        }

        public void SetSelection(IEnumerable<int> indices)
        {
            _selected.Clear();
            foreach (int i in indices) if (i >= 0 && i < _pages.Count) _selected.Add(i);
            _anchor = _selected.Count > 0 ? _selected.Min() : -1;
            Invalidate();
        }

        private int Px(int v) => LogicalToDeviceUnits(v);

        private (int Cols, int CellW, int CellH, int Gap, int Pad) Metrics()
        {
            int gap = Px(12), pad = Px(8);
            int cellW = Px(132), cellH = Px(178);
            int avail = Math.Max(cellW, ClientSize.Width - 2 * pad);
            int cols = Math.Max(1, (avail + gap) / (cellW + gap));
            return (cols, cellW, cellH, gap, pad);
        }

        public void RefreshLayout()
        {
            var (cols, _, cellH, gap, pad) = Metrics();
            int rows = _pages.Count == 0 ? 0 : (_pages.Count + cols - 1) / cols;
            int totalH = rows == 0 ? 0 : 2 * pad + rows * cellH + (rows - 1) * gap;
            AutoScrollMinSize = new Size(0, totalH);
            Invalidate();
        }

        protected override void OnResize(EventArgs eventargs)
        {
            base.OnResize(eventargs);
            RefreshLayout();
        }

        private Rectangle CardRect(int index)
        {
            var (cols, cellW, cellH, gap, pad) = Metrics();
            int row = index / cols, col = index % cols;
            return new Rectangle(
                pad + col * (cellW + gap) + AutoScrollPosition.X,
                pad + row * (cellH + gap) + AutoScrollPosition.Y,
                cellW, cellH);
        }

        private int HitCard(Point pt)
        {
            for (int i = 0; i < _pages.Count; i++)
                if (CardRect(i).Contains(pt)) return i;
            return -1;
        }

        private int InsertionIndex(Point pt)
        {
            if (_pages.Count == 0) return 0;
            int best = _pages.Count;
            double bestDist = double.MaxValue;
            for (int i = 0; i < _pages.Count; i++)
            {
                Rectangle r = CardRect(i);
                double cy = r.Top + r.Height / 2d;
                double leftDist = double.Hypot(pt.X - r.Left, (pt.Y - cy) * 1.4);
                if (leftDist < bestDist) { bestDist = leftDist; best = i; }
                double rightDist = double.Hypot(pt.X - r.Right, (pt.Y - cy) * 1.4);
                if (rightDist < bestDist) { bestDist = rightDist; best = i + 1; }
            }
            return best;
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            Graphics g = e.Graphics;
            g.Clear(_look.Tokens.Canvas);
            g.SmoothingMode = SmoothingMode.AntiAlias;
            g.InterpolationMode = InterpolationMode.HighQualityBicubic;

            if (_pages.Count == 0)
            {
                using var framePen = new Pen(_look.Tokens.Border, 1) { DashStyle = DashStyle.Dash };
                Rectangle box = new(Px(4), Px(4), Math.Max(10, ClientSize.Width - Px(8)), Math.Max(10, ClientSize.Height - Px(8)));
                g.DrawRectangle(framePen, box);
                TextRenderer.DrawText(g, "Sem přetáhni soubor PDF nebo klikni na „Otevřít PDF…“", Font, box, _look.Tokens.Muted,
                    TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.WordBreak);
                return;
            }

            Rectangle clip = e.ClipRectangle;
            using var labelFont = new Font("Segoe UI", 8.8f);
            for (int i = 0; i < _pages.Count; i++)
            {
                Rectangle card = CardRect(i);
                if (!card.IntersectsWith(clip)) continue;
                PaintCard(g, i, card, labelFont);
            }

            if (_dragging && _dragInsert >= 0 && _pages.Count > 0)
            {
                var (cols, _, _, gap, _) = Metrics();
                int refIdx = Math.Min(_dragInsert, _pages.Count - 1);
                Rectangle refRect = CardRect(refIdx);
                int lineX = _dragInsert < _pages.Count && _dragInsert % cols != 0
                    ? refRect.Left - gap / 2
                    : _dragInsert == _pages.Count ? refRect.Right + gap / 2 : refRect.Left - Px(3);
                using var bar = new Pen(_look.Accent, Px(3));
                g.DrawLine(bar, lineX, refRect.Top + Px(4), lineX, refRect.Bottom - Px(4));
            }
        }

        private void PaintCard(Graphics g, int index, Rectangle card, Font labelFont)
        {
            PdfPageSpec spec = _pages[index];
            bool selected = _selected.Contains(index);
            Color bg = selected ? ScribeLook.Mix(_look.Tokens.Raised, _look.Accent, _look.Dark ? 20 : 14) : _look.Tokens.Raised;
            using (var path = Rounded(card, Px(8)))
            {
                using (var fill = new SolidBrush(bg)) g.FillPath(fill, path);
                using (var pen = new Pen(selected ? _look.Accent : _look.Tokens.Border, selected ? Px(2) : 1)) g.DrawPath(pen, path);
            }

            int pad = Px(10), labelH = Px(24);
            Rectangle area = new(card.Left + pad, card.Top + pad, card.Width - 2 * pad, card.Height - 2 * pad - labelH);
            (float w, float h) = _sizes.TryGetValue(spec.SourcePageIndex, out var sz) ? sz : (595f, 842f);
            if ((spec.NormalizedTurns & 1) == 1) (w, h) = (h, w);
            float scale = Math.Min(area.Width / Math.Max(1f, w), area.Height / Math.Max(1f, h));
            int pw = Math.Max(Px(20), (int)Math.Round(w * scale));
            int ph = Math.Max(Px(20), (int)Math.Round(h * scale));
            Rectangle paper = new(area.Left + (area.Width - pw) / 2, area.Top + (area.Height - ph) / 2, pw, ph);

            using (var paperFill = new SolidBrush(Color.White)) g.FillRectangle(paperFill, paper);
            if (_thumbProvider(spec) is { } thumb)
                g.DrawImage(thumb, paper);
            using (var paperEdge = new Pen(Color.FromArgb(60, 0, 0, 0), 1)) g.DrawRectangle(paperEdge, paper);

            string caption = spec.NormalizedTurns == 0 ? $"{index + 1}" : $"{index + 1} · otočeno";
            Rectangle capRect = new(card.Left + Px(4), card.Bottom - labelH - Px(2), card.Width - Px(8), labelH);
            TextRenderer.DrawText(g, caption, labelFont, capRect, selected ? _look.Tokens.Text : _look.Tokens.Muted,
                TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis | TextFormatFlags.NoPrefix);
        }

        private static GraphicsPath Rounded(Rectangle r, int radius)
        {
            var path = new GraphicsPath();
            int d = Math.Max(2, radius * 2);
            path.AddArc(r.Left, r.Top, d, d, 180, 90);
            path.AddArc(r.Right - d - 1, r.Top, d, d, 270, 90);
            path.AddArc(r.Right - d - 1, r.Bottom - d - 1, d, d, 0, 90);
            path.AddArc(r.Left, r.Bottom - d - 1, d, d, 90, 90);
            path.CloseFigure();
            return path;
        }

        protected override void OnMouseDown(MouseEventArgs e)
        {
            base.OnMouseDown(e);
            Focus();
            if (e.Button != MouseButtons.Left) return;
            int hit = HitCard(e.Location);
            if (hit < 0)
            {
                if (_selected.Count > 0) { _selected.Clear(); _anchor = -1; Invalidate(); SelectionChanged?.Invoke(); }
                return;
            }
            bool ctrl = (ModifierKeys & Keys.Control) != 0;
            bool shift = (ModifierKeys & Keys.Shift) != 0;
            if (shift && _anchor >= 0)
            {
                int a = Math.Min(_anchor, hit), b = Math.Max(_anchor, hit);
                if (!ctrl) _selected.Clear();
                for (int i = a; i <= b; i++) _selected.Add(i);
            }
            else if (ctrl)
            {
                if (!_selected.Add(hit)) _selected.Remove(hit);
                _anchor = hit;
            }
            else if (!_selected.Contains(hit))
            {
                _selected.Clear();
                _selected.Add(hit);
                _anchor = hit;
            }
            _mouseDown = true;
            _dragging = false;
            _downPoint = e.Location;
            _dragInsert = -1;
            Invalidate();
            SelectionChanged?.Invoke();
        }

        protected override void OnMouseMove(MouseEventArgs e)
        {
            base.OnMouseMove(e);
            if (!_mouseDown || _selected.Count == 0) return;
            if (!_dragging && (Math.Abs(e.X - _downPoint.X) > 6 || Math.Abs(e.Y - _downPoint.Y) > 6))
                _dragging = true;
            if (_dragging)
            {
                int next = InsertionIndex(e.Location);
                if (next != _dragInsert) { _dragInsert = next; Invalidate(); }
            }
        }

        protected override void OnMouseUp(MouseEventArgs e)
        {
            base.OnMouseUp(e);
            if (_dragging && _dragInsert >= 0 && _selected.Count > 0)
            {
                int target = _dragInsert;
                int[] moved = [.. _selected.Order()];
                _dragging = false;
                _mouseDown = false;
                _dragInsert = -1;
                Invalidate();
                MoveRequested?.Invoke(moved, target);
                return;
            }
            _dragging = false;
            _mouseDown = false;
            _dragInsert = -1;
            Invalidate();
        }

        protected override bool ProcessCmdKey(ref Message msg, Keys keyData)
        {
            if (keyData is (Keys.Control | Keys.A) or (Keys.Control | Keys.Z) or (Keys.Control | Keys.Y)
                or (Keys.Control | Keys.Shift | Keys.Z) or Keys.Delete or (Keys.Alt | Keys.Left) or (Keys.Alt | Keys.Right))
            {
                KeyCommand?.Invoke(keyData);
                return true;
            }
            return base.ProcessCmdKey(ref msg, keyData);
        }

        protected override void OnDragEnter(DragEventArgs e)
        {
            base.OnDragEnter(e);
            e.Effect = e.Data?.GetDataPresent(DataFormats.FileDrop) == true ? DragDropEffects.Copy : DragDropEffects.None;
        }

        protected override void OnDragDrop(DragEventArgs e)
        {
            base.OnDragDrop(e);
            if (e.Data?.GetData(DataFormats.FileDrop) is string[] paths) FileDropped?.Invoke(paths);
        }
    }
}
