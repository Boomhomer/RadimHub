using System.Drawing.Drawing2D;
using RadimHub.Controls;
using RadimHub.Modules.Arcade.Sudoku;
using RadimHub.VisualIdentity;

namespace RadimHub.Modules.Arcade.UI;

/// <summary>
/// Floating MS Office / MS Sudoku style mini-picker anchored right next to a clicked editable cell:
/// segmented Number/Pencil toggle, Erase action and a crisp 3×3 digit grid (1–9) with remaining counts
/// and active candidate highlights.
/// </summary>
internal sealed class SudokuCellPicker : Control
{
    private const int LogicalWidth = 186;
    private const int LogicalHeight = 228;

    private SudokuGame? _game;
    private int _cellIndex = -1;
    private bool _pencilMode;
    private bool _dark = true;
    private int _hoverHit = -1; // 1..9 = digits, 100 = Number tab, 101 = Pencil tab, 102 = Clear

    private Rectangle _tabNumberRect, _tabPencilRect, _clearRect;
    private readonly Rectangle[] _digitRects = new Rectangle[9];

    public event Action<int, int, bool>? DigitPicked;
    public event Action<int>? ClearPicked;
    public event Action<bool>? PencilModeChanged;
    public event Action? DismissRequested;

    public int CellIndex => _cellIndex;
    public bool PencilMode => _pencilMode;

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

    public Size PreferredPopupSize => new(Px(LogicalWidth), Px(LogicalHeight));

    public void ShowForCell(SudokuGame game, int cellIndex, bool pencilMode, Rectangle cellInParent, Rectangle containerBounds)
    {
        _game = game;
        _cellIndex = cellIndex;
        _pencilMode = pencilMode;
        _hoverHit = -1;

        Size sz = PreferredPopupSize;
        int gap = Px(8);
        int margin = Px(8);

        // Place right beside the cell without covering it: prefer right, then left; align vertically near cell.
        int x = cellInParent.Right + gap;
        if (x + sz.Width > containerBounds.Right - margin)
            x = cellInParent.Left - gap - sz.Width;
        x = Math.Clamp(x, containerBounds.Left + margin, Math.Max(containerBounds.Left + margin, containerBounds.Right - sz.Width - margin));

        int y = cellInParent.Top - Px(12);
        if (y + sz.Height > containerBounds.Bottom - margin)
            y = cellInParent.Bottom - sz.Height + Px(12);
        y = Math.Clamp(y, containerBounds.Top + margin, Math.Max(containerBounds.Top + margin, containerBounds.Bottom - sz.Height - margin));

        Bounds = new Rectangle(x, y, sz.Width, sz.Height);
        ComputeHitRects();
        Visible = true;
        BringToFront();
        Invalidate();
    }

    public void HidePicker()
    {
        Visible = false;
        _cellIndex = -1;
        _hoverHit = -1;
    }

    public void SyncState(SudokuGame? game, bool pencilMode)
    {
        _game = game;
        _pencilMode = pencilMode;
        if (Visible) Invalidate();
    }

    public void ApplyTheme(bool dark)
    {
        _dark = dark;
        BackColor = ControlTokens.For(dark).Canvas;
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
        ComputeHitRects();
        UpdateRoundedRegion();
    }

    private void UpdateRoundedRegion()
    {
        if (Width <= 2 || Height <= 2) return;
        using var path = Rounded(new RectangleF(0, 0, Width, Height), 10 * S);
        Region? old = Region;
        Region = new Region(path);
        old?.Dispose();
    }

    private void ComputeHitRects()
    {
        int pad = Px(10);
        int gap = Px(6);
        int w = Math.Max(100, Width - pad * 2);

        // Top row: [Číslo | Tužka] segmented control
        int tabH = Px(28);
        int halfW = (w - Px(4)) / 2;
        _tabNumberRect = new Rectangle(pad, pad, halfW, tabH);
        _tabPencilRect = new Rectangle(pad + halfW + Px(4), pad, w - halfW - Px(4), tabH);

        // 3x3 digit grid
        int gridTop = pad + tabH + Px(8);
        int cellW = (w - gap * 2) / 3;
        int cellH = Px(44);
        for (int i = 0; i < 9; i++)
        {
            int r = i / 3, c = i % 3;
            _digitRects[i] = new Rectangle(pad + c * (cellW + gap), gridTop + r * (cellH + gap), cellW, cellH);
        }

        // Bottom row: Clear button
        int clearTop = gridTop + 3 * cellH + 2 * gap + Px(8);
        _clearRect = new Rectangle(pad, clearTop, w, Math.Max(Px(26), Height - clearTop - pad));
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
        ControlTokens t = ControlTokens.For(_dark);
        ModuleIdentity id = ModuleIdentity.For(ArcadeModule.Id);
        Color accent = id.AccentFor(_dark);
        Color ink = id.Ink(_dark);
        Color onAccent = _dark ? ControlTokens.Dark.Canvas : Color.White;
        float s = S;

        g.Clear(t.Panel);
        g.SmoothingMode = SmoothingMode.AntiAlias;
        g.TextRenderingHint = System.Drawing.Text.TextRenderingHint.ClearTypeGridFit;

        // Card container with crisp accent-tinted border
        RectangleF card = new(0.75f, 0.75f, Width - 1.5f, Height - 1.5f);
        using (var cardPath = Rounded(card, 10 * s))
        using (var bg = new SolidBrush(t.Panel))
        using (var border = new Pen(Blend(t.Border, accent, 55), 1.5f * s))
        {
            g.FillPath(bg, cardPath);
            g.DrawPath(border, cardPath);
        }

        using var tabFont = new Font("Segoe UI", 11.5f * s, FontStyle.Bold, GraphicsUnit.Pixel);
        using var digitFont = new Font("Segoe UI", 18f * s, FontStyle.Bold, GraphicsUnit.Pixel);
        using var countFont = new Font("Segoe UI", 9.5f * s, FontStyle.Regular, GraphicsUnit.Pixel);
        using var clearFont = new Font("Segoe UI", 11.5f * s, FontStyle.Regular, GraphicsUnit.Pixel);
        using var center = new StringFormat { Alignment = StringAlignment.Center, LineAlignment = StringAlignment.Center };

        // Mode tabs
        DrawTab(g, _tabNumberRect, "Číslo", !_pencilMode, _hoverHit == 100, t, accent, onAccent, tabFont, center, s);
        DrawTab(g, _tabPencilRect, "Tužka", _pencilMode, _hoverHit == 101, t, accent, onAccent, tabFont, center, s);

        int currentVal = _game is not null && _cellIndex is >= 0 and < 81 ? _game.Values[_cellIndex] : 0;
        ushort currentNotes = _game is not null && _cellIndex is >= 0 and < 81 ? _game.Notes[_cellIndex] : (ushort)0;

        // 3x3 digit grid
        for (int i = 0; i < 9; i++)
        {
            int d = i + 1;
            Rectangle r = _digitRects[i];
            int rem = _game?.RemainingCount(d) ?? 9;
            bool isHover = _hoverHit == d;
            bool isCurrentDigit = !_pencilMode && currentVal == d;
            bool isActiveNote = _pencilMode && (currentNotes & (1 << (d - 1))) != 0;
            bool active = isCurrentDigit || isActiveNote;
            bool done = rem == 0 && !active;

            Color fill = active
                ? Blend(t.Raised, accent, _dark ? 34 : 20)
                : isHover ? Blend(t.Raised, accent, _dark ? 18 : 10)
                : t.Raised;
            Color edge = active ? accent : isHover ? Blend(t.Border, accent, 50) : t.Border;

            using var cellPath = Rounded(r, 7 * s);
            using var fb = new SolidBrush(fill);
            using var bp = new Pen(edge, active ? 1.6f * s : 1f);
            g.FillPath(fb, cellPath);
            g.DrawPath(bp, cellPath);

            Color digitInk = active ? ink : done ? t.Muted : t.Text;
            using var db = new SolidBrush(digitInk);
            RectangleF numArea = new(r.Left, r.Top + 1 * s, r.Width, r.Height - 10 * s);
            g.DrawString(d.ToString(), digitFont, db, numArea, center);

            string sub = rem > 0 ? rem.ToString() : "✓";
            using var sb = new SolidBrush(done ? Blend(t.Muted, accent, 35) : t.Muted);
            RectangleF subArea = new(r.Left, r.Bottom - 14 * s, r.Width, 13 * s);
            g.DrawString(sub, countFont, sb, subArea, center);
        }

        // Clear button
        bool hoverClear = _hoverHit == 102;
        using (var cPath = Rounded(_clearRect, 7 * s))
        using (var cb = new SolidBrush(hoverClear ? Blend(t.Raised, t.Error, _dark ? 22 : 12) : t.Raised))
        using (var cp = new Pen(hoverClear ? t.Error : t.Border))
        using (var ct = new SolidBrush(hoverClear ? t.Error : t.Muted))
        {
            g.FillPath(cb, cPath);
            g.DrawPath(cp, cPath);
            g.DrawString("Smazat buňku", clearFont, ct, _clearRect, center);
        }
    }

    private static void DrawTab(Graphics g, Rectangle r, string text, bool active, bool hovered,
        ControlTokens t, Color accent, Color onAccent, Font font, StringFormat fmt, float s)
    {
        Color fill = active ? accent : hovered ? Blend(t.Raised, t.Text, 8) : t.Raised;
        Color fg = active ? onAccent : t.Text;
        using var path = Rounded(r, 6 * s);
        using var bg = new SolidBrush(fill);
        g.FillPath(bg, path);
        if (!active)
        {
            using var pen = new Pen(t.Border);
            g.DrawPath(pen, path);
        }
        using var tb = new SolidBrush(fg);
        g.DrawString(text, font, tb, r, fmt);
    }

    private static GraphicsPath Rounded(RectangleF bounds, float radius)
    {
        var path = new GraphicsPath();
        float d = Math.Min(radius * 2, Math.Min(bounds.Width, bounds.Height));
        path.AddArc(bounds.X, bounds.Y, d, d, 180, 90);
        path.AddArc(bounds.Right - d, bounds.Y, d, d, 270, 90);
        path.AddArc(bounds.Right - d, bounds.Bottom - d, d, d, 0, 90);
        path.AddArc(bounds.X, bounds.Bottom - d, d, d, 90, 90);
        path.CloseFigure();
        return path;
    }

    private static Color Blend(Color a, Color b, int percent) => Color.FromArgb(
        (a.R * (100 - percent) + b.R * percent) / 100,
        (a.G * (100 - percent) + b.G * percent) / 100,
        (a.B * (100 - percent) + b.B * percent) / 100);
}
