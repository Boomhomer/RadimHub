using System.Drawing.Drawing2D;
using RadimHub.Modules.Arcade.Sudoku;

namespace RadimHub.Modules.Arcade.UI;

/// <summary>
/// Premium floating MS Sudoku style 3×3 cell number picker with directional pointer arrow
/// pointing at the clicked cell, segmented Number/Pencil pill switch, airy digit tiles with
/// corner remaining badges and a vector Erase button.
/// </summary>
internal sealed class SudokuCellPicker : Control
{
    private const int CardLogicalWidth = 204;
    private const int ArrowLogicalWidth = 9;
    private const int LogicalHeight = 252;

    private SudokuGame? _game;
    private int _cellIndex = -1;
    private bool _pencilMode;
    private bool _dark = true;
    private string _boardTheme = SudokuVisualThemes.ObsidianId;
    private int _hoverHit = -1; // 1..9 = digits, 100 = Number tab, 101 = Pencil tab, 102 = Clear
    private bool _arrowOnLeft = true;
    private float _arrowCenterY = 48f;

    private RectangleF _cardRect;
    private Rectangle _trackRect, _tabNumberRect, _tabPencilRect, _clearRect;
    private readonly Rectangle[] _digitRects = new Rectangle[9];

    public event Action<int, int, bool>? DigitPicked;
    public event Action<int>? ClearPicked;
    public event Action<bool>? PencilModeChanged;
    public event Action? DismissRequested;
    public event Action? VisibilityOrBoundsChanged;

    public int CellIndex => _cellIndex;
    public bool PencilMode => _pencilMode;
    public RectangleF CardBoundsInParent => new(Left + _cardRect.X, Top + _cardRect.Y, _cardRect.Width, _cardRect.Height);

    public SudokuCellPicker()
    {
        Name = "SudokuCellPicker";
        AccessibleName = "Nabídka čísel pro buňku Sudoku";
        Visible = false;
        TabStop = false;
        Cursor = Cursors.Hand;
        SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true);
    }

    private float S => DeviceDpi / 96f;
    private int Px(float v) => (int)Math.Round(v * S);

    public Size PreferredPopupSize => new(Px(CardLogicalWidth + ArrowLogicalWidth), Px(LogicalHeight));

    public void ShowForCell(SudokuGame game, int cellIndex, bool pencilMode, Rectangle cellInParent, Rectangle containerBounds)
    {
        _game = game;
        _cellIndex = cellIndex;
        _pencilMode = pencilMode;
        _hoverHit = -1;

        Size sz = PreferredPopupSize;
        int gap = Px(3);
        int margin = Px(8);

        // Place right beside the clicked cell without covering it: prefer right (arrow on left), else left (arrow on right).
        int xRight = cellInParent.Right + gap;
        int xLeft = cellInParent.Left - gap - sz.Width;
        int x;
        if (xRight + sz.Width <= containerBounds.Right - margin)
        {
            x = xRight;
            _arrowOnLeft = true;
        }
        else if (xLeft >= containerBounds.Left + margin)
        {
            x = xLeft;
            _arrowOnLeft = false;
        }
        else
        {
            // Fallback clamp if window is extremely narrow
            _arrowOnLeft = cellInParent.Left + cellInParent.Width / 2 < containerBounds.Left + containerBounds.Width / 2;
            x = Math.Clamp(_arrowOnLeft ? xRight : xLeft, containerBounds.Left + margin, Math.Max(containerBounds.Left + margin, containerBounds.Right - sz.Width - margin));
        }

        int cellMidY = cellInParent.Top + cellInParent.Height / 2;
        int y = cellMidY - Px(46);
        if (y + sz.Height > containerBounds.Bottom - margin)
            y = containerBounds.Bottom - margin - sz.Height;
        y = Math.Clamp(y, containerBounds.Top + margin, Math.Max(containerBounds.Top + margin, containerBounds.Bottom - sz.Height - margin));

        float radiusPad = Px(24);
        _arrowCenterY = Math.Clamp(cellMidY - y, radiusPad, Math.Max(radiusPad, sz.Height - radiusPad));

        Bounds = new Rectangle(x, y, sz.Width, sz.Height);
        ComputeLayout();
        UpdatePopupRegion();
        Visible = true;
        BringToFront();
        Invalidate();
        VisibilityOrBoundsChanged?.Invoke();
    }

    public void HidePicker()
    {
        bool wasVisible = Visible;
        Visible = false;
        _cellIndex = -1;
        _hoverHit = -1;
        if (wasVisible) VisibilityOrBoundsChanged?.Invoke();
    }

    public void SyncState(SudokuGame? game, bool pencilMode)
    {
        _game = game;
        _pencilMode = pencilMode;
        if (Visible) Invalidate();
    }

    public void ApplyTheme(bool dark, string boardTheme)
    {
        _dark = dark;
        _boardTheme = SudokuVisualThemes.Normalize(boardTheme);
        Invalidate();
    }

    internal void TestClickDigit(int digit)
    {
        if (!Visible || _cellIndex < 0 || digit is < 1 or > 9) return;
        DigitPicked?.Invoke(_cellIndex, digit, _pencilMode);
    }

    internal void TestClickClear()
    {
        if (!Visible || _cellIndex < 0) return;
        ClearPicked?.Invoke(_cellIndex);
    }

    internal void TestSetMode(bool pencil)
    {
        if (!Visible) return;
        _pencilMode = pencil;
        PencilModeChanged?.Invoke(pencil);
        Invalidate();
    }

    protected override void OnResize(EventArgs e)
    {
        base.OnResize(e);
        ComputeLayout();
        UpdatePopupRegion();
    }

    private void ComputeLayout()
    {
        float s = S;
        float arrowW = ArrowLogicalWidth * s;
        float cardX = _arrowOnLeft ? arrowW : 0f;
        float cardW = Math.Max(100f, Width - arrowW);
        _cardRect = new RectangleF(cardX, 0f, cardW, Height);

        int pad = Px(11);
        int gap = Px(7);
        int innerX = (int)Math.Round(_cardRect.X) + pad;
        int innerW = Math.Max(90, (int)Math.Round(_cardRect.Width) - pad * 2);

        // Segmented pill track [Číslo | Tužka]
        int trackH = Px(32);
        _trackRect = new Rectangle(innerX, pad, innerW, trackH);
        int segPad = Px(3);
        int halfW = (innerW - segPad * 3) / 2;
        _tabNumberRect = new Rectangle(innerX + segPad, pad + segPad, halfW, trackH - segPad * 2);
        _tabPencilRect = new Rectangle(innerX + segPad * 2 + halfW, pad + segPad, innerW - segPad * 3 - halfW, trackH - segPad * 2);

        // 3×3 airy digit tiles
        int gridTop = _trackRect.Bottom + Px(9);
        int cellW = (innerW - gap * 2) / 3;
        int cellH = Px(46);
        for (int i = 0; i < 9; i++)
        {
            int r = i / 3, c = i % 3;
            _digitRects[i] = new Rectangle(innerX + c * (cellW + gap), gridTop + r * (cellH + gap), cellW, cellH);
        }

        // Bottom Erase button
        int clearTop = gridTop + 3 * cellH + 2 * gap + Px(9);
        _clearRect = new Rectangle(innerX, clearTop, innerW, Math.Max(Px(30), Height - clearTop - pad));
    }

    private GraphicsPath BuildPopupOutline(float inset = 0f)
    {
        float s = S;
        float r = 12f * s;
        float d = r * 2f;
        float x0 = _cardRect.X + inset;
        float y0 = _cardRect.Y + inset;
        float x1 = _cardRect.Right - inset;
        float y1 = _cardRect.Bottom - inset;
        float arrowW = ArrowLogicalWidth * s;
        float halfArrow = 8f * s;
        float ay = Math.Clamp(_arrowCenterY, y0 + r + halfArrow + 2f, y1 - r - halfArrow - 2f);

        var path = new GraphicsPath();
        // Top-left corner -> top edge -> top-right corner
        path.AddArc(x0, y0, d, d, 180, 90);
        path.AddArc(x1 - d, y0, d, d, 270, 90);

        if (!_arrowOnLeft)
        {
            // Right edge with outward pointer
            path.AddLine(x1, y0 + r, x1, ay - halfArrow);
            path.AddLine(x1, ay - halfArrow, Width - inset, ay);
            path.AddLine(Width - inset, ay, x1, ay + halfArrow);
            path.AddLine(x1, ay + halfArrow, x1, y1 - r);
        }

        // Bottom-right corner -> bottom edge -> bottom-left corner
        path.AddArc(x1 - d, y1 - d, d, d, 0, 90);
        path.AddArc(x0, y1 - d, d, d, 90, 90);

        if (_arrowOnLeft)
        {
            // Left edge with outward pointer
            path.AddLine(x0, y1 - r, x0, ay + halfArrow);
            path.AddLine(x0, ay + halfArrow, inset, ay);
            path.AddLine(inset, ay, x0, ay - halfArrow);
            path.AddLine(x0, ay - halfArrow, x0, y0 + r);
        }

        path.CloseFigure();
        return path;
    }

    private void UpdatePopupRegion()
    {
        if (Width <= 4 || Height <= 4) return;
        using var path = BuildPopupOutline(0f);
        Region? old = Region;
        Region = new Region(path);
        old?.Dispose();
    }

    private int HitTest(Point p)
    {
        if (_tabNumberRect.Contains(p)) return 100;
        if (_tabPencilRect.Contains(p)) return 101;
        if (_clearRect.Contains(p)) return 102;
        for (int i = 0; i < 9; i++)
            if (_digitRects[i].Contains(p)) return i + 1;
        return -1;
    }

    protected override void OnMouseMove(MouseEventArgs e)
    {
        base.OnMouseMove(e);
        int hit = HitTest(e.Location);
        if (hit != _hoverHit) { _hoverHit = hit; Invalidate(); }
    }

    protected override void OnMouseLeave(EventArgs e)
    {
        base.OnMouseLeave(e);
        if (_hoverHit != -1) { _hoverHit = -1; Invalidate(); }
    }

    protected override void OnMouseDown(MouseEventArgs e)
    {
        base.OnMouseDown(e);
        if (e.Button == MouseButtons.Right) { DismissRequested?.Invoke(); return; }
        if (e.Button != MouseButtons.Left || _cellIndex < 0) return;

        int hit = HitTest(e.Location);
        if (hit is >= 1 and <= 9)
        {
            DigitPicked?.Invoke(_cellIndex, hit, _pencilMode);
        }
        else if (hit == 100)
        {
            _pencilMode = false;
            PencilModeChanged?.Invoke(false);
            Invalidate();
        }
        else if (hit == 101)
        {
            _pencilMode = true;
            PencilModeChanged?.Invoke(true);
            Invalidate();
        }
        else if (hit == 102)
        {
            ClearPicked?.Invoke(_cellIndex);
        }
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        Graphics g = e.Graphics;
        SudokuVisualPalette pal = SudokuVisualThemes.Resolve(_boardTheme, _dark);
        float s = S;

        g.Clear(pal.SurfaceTop);
        g.SmoothingMode = SmoothingMode.AntiAlias;
        g.TextRenderingHint = System.Drawing.Text.TextRenderingHint.ClearTypeGridFit;

        // Elevated popup surface + accent-tinted crisp border
        using (var outline = BuildPopupOutline(0.75f))
        using (var bg = new LinearGradientBrush(new RectangleF(0, 0, Width, Height), pal.SurfaceTop, pal.SurfaceBottom, 90f))
        using (var border = new Pen(SudokuVisualThemes.Blend(pal.SurfaceBorder, pal.Accent, 52), Math.Max(1.4f, 1.5f * s)))
        {
            g.FillPath(bg, outline);
            g.DrawPath(border, outline);
        }

        using var tabFont = new Font("Segoe UI", 11.5f * s, FontStyle.Bold, GraphicsUnit.Pixel);
        using var digitFont = new Font("Segoe UI", 20f * s, FontStyle.Bold, GraphicsUnit.Pixel);
        using var badgeFont = new Font("Segoe UI", 9f * s, FontStyle.Bold, GraphicsUnit.Pixel);
        using var clearFont = new Font("Segoe UI", 11.2f * s, FontStyle.Bold, GraphicsUnit.Pixel);
        using var centerFmt = new StringFormat { Alignment = StringAlignment.Center, LineAlignment = StringAlignment.Center };

        // 1. Segmented pill track [Číslo | Tužka]
        Color trackBg = pal.IsLightBoard
            ? SudokuVisualThemes.Blend(pal.SurfaceBottom, pal.SurfaceBorder, 32)
            : SudokuVisualThemes.Blend(pal.SurfaceBottom, pal.ShadowColor, 38);
        using (var trackPath = SudokuVisualThemes.Rounded(_trackRect, 9f * s))
        using (var tb = new SolidBrush(trackBg))
            g.FillPath(tb, trackPath);

        DrawSegmentTab(g, _tabNumberRect, "Číslo", active: !_pencilMode, hover: _hoverHit == 100, pal, tabFont, centerFmt, s, withPencilIcon: false);
        DrawSegmentTab(g, _tabPencilRect, "Tužka", active: _pencilMode, hover: _hoverHit == 101, pal, tabFont, centerFmt, s, withPencilIcon: true);

        // 2. 3×3 digit tiles with corner remaining badge
        int currentVal = _game is not null && _cellIndex >= 0 ? _game.Values[_cellIndex] : 0;
        ushort currentNotes = _game is not null && _cellIndex >= 0 ? _game.Notes[_cellIndex] : (ushort)0;

        for (int d = 1; d <= 9; d++)
        {
            Rectangle r = _digitRects[d - 1];
            int remaining = _game?.RemainingCount(d) ?? 9;
            bool isDone = remaining == 0;
            bool isActive = _pencilMode
                ? (currentNotes & (1 << (d - 1))) != 0
                : currentVal == d;
            bool isHover = _hoverHit == d;

            Color tileTop, tileBottom, tileBorder, numColor;
            if (isActive)
            {
                tileTop = SudokuVisualThemes.Blend(pal.SurfaceTop, pal.Accent, pal.IsLightBoard ? 24 : 42);
                tileBottom = SudokuVisualThemes.Blend(pal.SurfaceBottom, pal.Accent, pal.IsLightBoard ? 30 : 34);
                tileBorder = pal.Accent;
                numColor = pal.IsLightBoard ? pal.Accent : pal.AccentSoft;
            }
            else if (isHover)
            {
                tileTop = SudokuVisualThemes.Blend(pal.SurfaceTop, pal.Accent, 18);
                tileBottom = SudokuVisualThemes.Blend(pal.SurfaceBottom, pal.Accent, 12);
                tileBorder = SudokuVisualThemes.Blend(pal.SurfaceBorder, pal.Accent, 55);
                numColor = pal.SurfaceText;
            }
            else if (isDone && !_pencilMode)
            {
                tileTop = SudokuVisualThemes.Blend(pal.SurfaceBottom, trackBg, 45);
                tileBottom = tileTop;
                tileBorder = SudokuVisualThemes.Alpha(pal.SurfaceBorder, 100);
                numColor = SudokuVisualThemes.Alpha(pal.SurfaceMuted, 130);
            }
            else
            {
                tileTop = pal.IsLightBoard ? pal.SurfaceTop : SudokuVisualThemes.Blend(pal.SurfaceTop, pal.FrameHighlight, 10);
                tileBottom = pal.SurfaceBottom;
                tileBorder = pal.SurfaceBorder;
                numColor = pal.SurfaceText;
            }

            using (var tilePath = SudokuVisualThemes.Rounded(r, 9f * s))
            using (var tb = new LinearGradientBrush(r, tileTop, tileBottom, 90f))
            using (var pen = new Pen(tileBorder, isActive ? 1.7f * s : 1f * s))
            {
                g.FillPath(tb, tilePath);
                g.DrawPath(pen, tilePath);
            }

            // Main digit centered slightly left-down for visual balance with top-right badge
            RectangleF digitArea = new(r.Left, r.Top + 2f * s, r.Width, r.Height - 2f * s);
            using (var nb = new SolidBrush(numColor))
                g.DrawString(d.ToString(), digitFont, nb, digitArea, centerFmt);

            // Top-right corner remaining badge (or checkmark when 0 remaining)
            string badgeText = isDone ? "✓" : remaining.ToString();
            Color badgeColor = isDone ? pal.SuccessInk : (isActive ? pal.Accent : pal.SurfaceMuted);
            RectangleF badgeRect = new(r.Right - 17f * s, r.Top + 2f * s, 14f * s, 13f * s);
            using (var bb = new SolidBrush(badgeColor))
                g.DrawString(badgeText, badgeFont, bb, badgeRect, centerFmt);
        }

        // 3. Bottom Erase button with vector eraser icon
        bool hoverClear = _hoverHit == 102;
        Color clearTop = hoverClear ? SudokuVisualThemes.Blend(pal.SurfaceTop, pal.ErrorInk, 22) : pal.SurfaceTop;
        Color clearBot = hoverClear ? SudokuVisualThemes.Blend(pal.SurfaceBottom, pal.ErrorInk, 18) : pal.SurfaceBottom;
        Color clearBorder = hoverClear ? pal.ErrorInk : pal.SurfaceBorder;
        Color clearInk = hoverClear ? pal.ErrorInk : pal.SurfaceMuted;

        using (var cp = SudokuVisualThemes.Rounded(_clearRect, 9f * s))
        using (var cb = new LinearGradientBrush(_clearRect, clearTop, clearBot, 90f))
        using (var pen = new Pen(clearBorder, 1f * s))
        {
            g.FillPath(cb, cp);
            g.DrawPath(pen, cp);
        }

        float iconSz = 14f * s;
        float textW = g.MeasureString("Smazat buňku", clearFont).Width;
        float totalW = iconSz + 6f * s + textW;
        float startX = _clearRect.Left + (_clearRect.Width - totalW) / 2f;
        SudokuVisualThemes.DrawGameIcon(g, GameIconKind.Erase,
            new RectangleF(startX, _clearRect.Top + (_clearRect.Height - iconSz) / 2f, iconSz, iconSz), clearInk, s * 0.88f);
        using (var ctb = new SolidBrush(hoverClear ? pal.ErrorInk : pal.SurfaceText))
            g.DrawString("Smazat buňku", clearFont, ctb,
                new RectangleF(startX + iconSz + 5f * s, _clearRect.Top, textW + 4f, _clearRect.Height),
                new StringFormat { Alignment = StringAlignment.Near, LineAlignment = StringAlignment.Center });
    }

    private static void DrawSegmentTab(Graphics g, Rectangle r, string text, bool active, bool hover,
        SudokuVisualPalette pal, Font font, StringFormat fmt, float s, bool withPencilIcon)
    {
        if (active)
        {
            using var path = SudokuVisualThemes.Rounded(r, 7f * s);
            using var bg = new LinearGradientBrush(r, pal.AccentSoft, pal.Accent, 90f);
            g.FillPath(bg, path);
        }
        else if (hover)
        {
            using var path = SudokuVisualThemes.Rounded(r, 7f * s);
            using var bg = new SolidBrush(SudokuVisualThemes.Alpha(pal.SurfaceText, 18));
            g.FillPath(bg, path);
        }

        Color ink = active ? pal.OnAccent : pal.SurfaceMuted;
        if (withPencilIcon)
        {
            float iconSz = 11f * s;
            float tw = g.MeasureString(text, font).Width;
            float x0 = r.Left + (r.Width - (iconSz + 4f * s + tw)) / 2f;
            SudokuVisualThemes.DrawGameIcon(g, GameIconKind.Pencil,
                new RectangleF(x0, r.Top + (r.Height - iconSz) / 2f, iconSz, iconSz), ink, s * 0.78f);
            using var tb = new SolidBrush(ink);
            g.DrawString(text, font, tb, new RectangleF(x0 + iconSz + 3f * s, r.Top, tw + 4f, r.Height),
                new StringFormat { Alignment = StringAlignment.Near, LineAlignment = StringAlignment.Center });
        }
        else
        {
            using var tb = new SolidBrush(ink);
            g.DrawString(text, font, tb, r, fmt);
        }
    }
}
