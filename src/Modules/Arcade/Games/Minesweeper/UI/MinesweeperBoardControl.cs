using System.ComponentModel;
using System.Diagnostics;
using System.Drawing.Drawing2D;
using RadimHub.Modules.Arcade.Common;

namespace RadimHub.Modules.Arcade.Minesweeper.UI;

/// <summary>
/// Premium 60 FPS Minesweeper board: elevated 3D bezel with soft shadow, tactile unrevealed tiles,
/// BFS reveal wave animation, crisp colored numbers 1–8, vector flags & 3D mines, chord-preview and victory/defeat cards.
/// </summary>
public sealed class MinesweeperBoardControl : Control
{
    private readonly System.Windows.Forms.Timer _animTimer = new() { Interval = 16 };
    private readonly Stopwatch _clock = Stopwatch.StartNew();
    private double[] _animStartMs = [];
    private double[] _animDurMs = [];
    private byte[] _animKind = []; // 1 = reveal pop, 2 = flag pop, 3 = win wave

    private MinesweeperGame? _game;
    private bool _dark = true;
    private string _boardTheme = ArcadeVisualThemes.ObsidianId;
    private int _hoverIndex = -1;
    private int _focusIndex = -1;
    private bool _keyboardActive;
    private int _chordAnchor = -1;
    private Rectangle _frameRect;
    private Rectangle _boardRect;
    private int _cellSize;

    public event Action<int>? CellLeftClicked;
    public event Action<int>? CellRightClicked;
    public event Action<int>? CellChordClicked;
    public event Action? PauseToggleRequested;
    public event Action? ToggleFlagModeRequested;
    public event Action? HintRequested;

    public MinesweeperBoardControl()
    {
        Name = "MinesweeperBoard";
        AccessibleName = "Herní deska Hledání min";
        TabStop = true;
        Cursor = Cursors.Hand;
        SetStyle(
            ControlStyles.UserPaint |
            ControlStyles.AllPaintingInWmPaint |
            ControlStyles.OptimizedDoubleBuffer |
            ControlStyles.ResizeRedraw |
            ControlStyles.Selectable |
            ControlStyles.SupportsTransparentBackColor,
            true);
        BackColor = Color.Transparent;
        _animTimer.Tick += (_, _) => OnAnimTick();
    }

    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    public MinesweeperGame? Game
    {
        get => _game;
        set
        {
            _game = value;
            int n = value?.TotalCells ?? 0;
            _animStartMs = new double[n];
            _animDurMs = new double[n];
            _animKind = new byte[n];
            _animTimer.Stop();
            _hoverIndex = -1;
            _focusIndex = -1;
            _keyboardActive = false;
            _chordAnchor = -1;
            Invalidate();
        }
    }

    public void ApplyTheme(bool dark, string boardTheme)
    {
        _dark = dark;
        _boardTheme = ArcadeVisualThemes.Normalize(boardTheme);
        Invalidate();
    }

    public void AnimateRevealWave(IReadOnlyList<(int Index, int Distance)> cells)
    {
        if (_game is null || cells.Count == 0) return;
        double now = _clock.Elapsed.TotalMilliseconds;
        foreach (var (idx, dist) in cells)
        {
            if (idx < 0 || idx >= _animDurMs.Length) continue;
            _animStartMs[idx] = now + Math.Min(dist, 12) * 22.0;
            _animDurMs[idx] = 240.0;
            _animKind[idx] = 1;
        }
        if (_game.Status == MinesweeperStatus.Won)
        {
            for (int i = 0; i < _game.TotalCells; i++)
            {
                int r = i / _game.Cols, c = i % _game.Cols;
                _animStartMs[i] = now + (r + c) * 22.0;
                _animDurMs[i] = 460.0;
                _animKind[i] = 3;
            }
        }
        StartAnim();
    }

    public void AnimateFlag(int index)
    {
        if (index < 0 || index >= _animDurMs.Length) return;
        _animStartMs[index] = _clock.Elapsed.TotalMilliseconds;
        _animDurMs[index] = 200.0;
        _animKind[index] = 2;
        StartAnim();
    }

    private void StartAnim()
    {
        if (!IsDisposed && !_animTimer.Enabled) _animTimer.Start();
        Invalidate();
    }

    private void OnAnimTick()
    {
        double now = _clock.Elapsed.TotalMilliseconds;
        bool active = false;
        for (int i = 0; i < _animDurMs.Length; i++)
        {
            if (_animDurMs[i] <= 0) continue;
            if (now <= _animStartMs[i] + _animDurMs[i]) active = true;
            else _animDurMs[i] = 0;
        }
        Invalidate();
        if (!active) _animTimer.Stop();
    }

    private float S => DeviceDpi / 96f;

    private (Rectangle frame, Rectangle board, int cell) ComputeLayout()
    {
        if (_game is null) return (Rectangle.Empty, Rectangle.Empty, 0);
        float s = S;
        int shadowPad = (int)Math.Round(14 * s);
        int bezel = (int)Math.Round(9 * s);
        int inset = shadowPad + bezel;
        int availW = Math.Max(90, ClientSize.Width - inset * 2);
        int availH = Math.Max(90, ClientSize.Height - inset * 2);
        int cell = Math.Max(14, Math.Min(availW / _game.Cols, availH / _game.Rows));
        cell = Math.Min(cell, (int)Math.Round(52 * s));
        int bw = cell * _game.Cols;
        int bh = cell * _game.Rows;
        int bx = (ClientSize.Width - bw) / 2;
        int by = (ClientSize.Height - bh) / 2;
        return (new Rectangle(bx - bezel, by - bezel, bw + bezel * 2, bh + bezel * 2), new Rectangle(bx, by, bw, bh), cell);
    }

    internal Point CellCenter(int index)
    {
        if (_game is null || _cellSize <= 0) (_, _boardRect, _cellSize) = ComputeLayout();
        if (_game is null || _cellSize <= 0 || index < 0 || index >= _game.TotalCells) return Point.Empty;
        int r = index / _game.Cols, c = index % _game.Cols;
        return new Point(_boardRect.Left + c * _cellSize + _cellSize / 2, _boardRect.Top + r * _cellSize + _cellSize / 2);
    }

    internal void TestMouseDown(Point pt, MouseButtons btn) => OnMouseDown(new MouseEventArgs(btn, 1, pt.X, pt.Y, 0));
    internal void TestKeyDown(Keys key) => OnKeyDown(new KeyEventArgs(key));

    private int CellAt(Point p)
    {
        if (_game is null || _cellSize <= 0 || !_boardRect.Contains(p)) return -1;
        int c = Math.Clamp((p.X - _boardRect.Left) / _cellSize, 0, _game.Cols - 1);
        int r = Math.Clamp((p.Y - _boardRect.Top) / _cellSize, 0, _game.Rows - 1);
        return r * _game.Cols + c;
    }

    protected override void OnMouseMove(MouseEventArgs e)
    {
        base.OnMouseMove(e);
        int idx = _game is { Paused: false, IsFinished: false } ? CellAt(e.Location) : -1;
        if (idx != _hoverIndex) { _hoverIndex = idx; Invalidate(); }
    }

    protected override void OnMouseLeave(EventArgs e)
    {
        base.OnMouseLeave(e);
        if (_hoverIndex >= 0 || _chordAnchor >= 0) { _hoverIndex = -1; _chordAnchor = -1; Invalidate(); }
    }

    protected override void OnMouseDown(MouseEventArgs e)
    {
        base.OnMouseDown(e);
        Focus();
        if (_game is null) return;
        if (_game.Paused)
        {
            if (e.Button == MouseButtons.Left) PauseToggleRequested?.Invoke();
            return;
        }
        if (_game.IsFinished) return;

        int idx = CellAt(e.Location);
        if (idx < 0) return;
        _focusIndex = idx;
        _keyboardActive = false;

        if (e.Button == MouseButtons.Right)
        {
            CellRightClicked?.Invoke(idx);
        }
        else if (e.Button == MouseButtons.Middle || (e.Button == MouseButtons.Left && _game.Revealed[idx] && _game.Adjacent[idx] > 0))
        {
            _chordAnchor = idx;
            Invalidate();
            CellChordClicked?.Invoke(idx);
        }
        else if (e.Button == MouseButtons.Left)
        {
            if (_game.FlagMode) CellRightClicked?.Invoke(idx);
            else CellLeftClicked?.Invoke(idx);
        }
    }

    protected override void OnMouseUp(MouseEventArgs e)
    {
        base.OnMouseUp(e);
        if (_chordAnchor >= 0) { _chordAnchor = -1; Invalidate(); }
    }

    protected override bool IsInputKey(Keys keyData)
    {
        Keys code = keyData & Keys.KeyCode;
        if (code is Keys.Up or Keys.Down or Keys.Left or Keys.Right) return true;
        return base.IsInputKey(keyData);
    }

    protected override void OnKeyDown(KeyEventArgs e)
    {
        base.OnKeyDown(e);
        if (_game is null) return;
        if (e.KeyCode == Keys.P) { PauseToggleRequested?.Invoke(); e.Handled = e.SuppressKeyPress = true; return; }
        if (_game.Paused)
        {
            if (e.KeyCode == Keys.Space) { PauseToggleRequested?.Invoke(); e.Handled = e.SuppressKeyPress = true; }
            return;
        }
        if (e.KeyCode == Keys.H) { HintRequested?.Invoke(); e.Handled = e.SuppressKeyPress = true; return; }
        if (_game.IsFinished) return;

        int cur = _focusIndex < 0 || _focusIndex >= _game.TotalCells ? (_game.Rows / 2) * _game.Cols + (_game.Cols / 2) : _focusIndex;
        int r = cur / _game.Cols, c = cur % _game.Cols;
        switch (e.KeyCode)
        {
            case Keys.Left or Keys.A: _focusIndex = r * _game.Cols + (c + _game.Cols - 1) % _game.Cols; _keyboardActive = true; Invalidate(); e.Handled = true; return;
            case Keys.Right or Keys.D: _focusIndex = r * _game.Cols + (c + 1) % _game.Cols; _keyboardActive = true; Invalidate(); e.Handled = true; return;
            case Keys.Up or Keys.W: _focusIndex = ((r + _game.Rows - 1) % _game.Rows) * _game.Cols + c; _keyboardActive = true; Invalidate(); e.Handled = true; return;
            case Keys.Down or Keys.S: _focusIndex = ((r + 1) % _game.Rows) * _game.Cols + c; _keyboardActive = true; Invalidate(); e.Handled = true; return;
            case Keys.F:
                if (_keyboardActive && _focusIndex >= 0 && !_game.Revealed[cur]) CellRightClicked?.Invoke(cur);
                else ToggleFlagModeRequested?.Invoke();
                e.Handled = e.SuppressKeyPress = true;
                return;
            case Keys.Enter or Keys.Space:
                _focusIndex = cur;
                _keyboardActive = true;
                if (_game.Revealed[cur] && _game.Adjacent[cur] > 0) CellChordClicked?.Invoke(cur);
                else if (_game.FlagMode) CellRightClicked?.Invoke(cur);
                else CellLeftClicked?.Invoke(cur);
                e.Handled = e.SuppressKeyPress = true;
                return;
        }
    }

    private static Color NumberColor(int n, bool lightBoard) => n switch
    {
        1 => lightBoard ? Color.FromArgb(28, 102, 224) : Color.FromArgb(106, 184, 255),
        2 => lightBoard ? Color.FromArgb(26, 138, 76) : Color.FromArgb(88, 222, 146),
        3 => lightBoard ? Color.FromArgb(214, 52, 62) : Color.FromArgb(255, 118, 126),
        4 => lightBoard ? Color.FromArgb(118, 56, 198) : Color.FromArgb(186, 142, 255),
        5 => lightBoard ? Color.FromArgb(166, 44, 44) : Color.FromArgb(255, 162, 92),
        6 => lightBoard ? Color.FromArgb(18, 134, 148) : Color.FromArgb(86, 224, 232),
        7 => lightBoard ? Color.FromArgb(148, 92, 18) : Color.FromArgb(255, 212, 102),
        _ => lightBoard ? Color.FromArgb(72, 82, 98) : Color.FromArgb(204, 214, 232)
    };

    protected override void OnPaint(PaintEventArgs e)
    {
        Graphics g = e.Graphics;
        ArcadeVisualPalette pal = ArcadeVisualThemes.Resolve(_boardTheme, _dark);
        float s = S;
        g.SmoothingMode = SmoothingMode.AntiAlias;
        g.TextRenderingHint = System.Drawing.Text.TextRenderingHint.ClearTypeGridFit;

        (_frameRect, _boardRect, _cellSize) = ComputeLayout();
        if (_game is null || _boardRect.Width < 60) return;

        float frameRadius = 14f * s;
        float boardRadius = 8f * s;

        ArcadeVisualThemes.DrawSoftShadow(g, _frameRect, frameRadius, pal.ShadowColor, s, layers: 6, offsetY: 5f);

        using (var fp = ArcadeVisualThemes.Rounded(_frameRect, frameRadius))
        using (var fbg = new LinearGradientBrush(_frameRect, pal.FrameTop, pal.FrameBottom, 90f))
        using (var fpen = new Pen(pal.FrameBorder, Math.Max(1.2f, 1.3f * s)))
        {
            g.FillPath(fbg, fp);
            g.DrawPath(fpen, fp);
            using var sheen = new Pen(ArcadeVisualThemes.Alpha(pal.FrameHighlight, pal.IsLightBoard ? 180 : 85), 1f * s);
            g.DrawLine(sheen, _frameRect.Left + frameRadius, _frameRect.Top + 1f * s, _frameRect.Right - frameRadius, _frameRect.Top + 1f * s);
        }

        GraphicsState clipState = g.Save();
        using var boardClip = ArcadeVisualThemes.Rounded(_boardRect, boardRadius);
        g.SetClip(boardClip);

        using (var baseBg = new SolidBrush(pal.CellBgA))
            g.FillRectangle(baseBg, _boardRect);

        double nowMs = _clock.Elapsed.TotalMilliseconds;
        float numPx = Math.Max(11f, _cellSize * 0.54f);
        using var numFont = new Font("Segoe UI", numPx, FontStyle.Bold, GraphicsUnit.Pixel);
        using var center = new StringFormat { Alignment = StringAlignment.Center, LineAlignment = StringAlignment.Center };

        Color tileTop = pal.IsLightBoard ? ArcadeVisualThemes.Blend(pal.FrameTop, pal.SurfaceBorder, 10) : ArcadeVisualThemes.Blend(pal.FrameTop, pal.FrameHighlight, 18);
        Color tileBot = pal.IsLightBoard ? ArcadeVisualThemes.Blend(pal.FrameBottom, pal.SurfaceBorder, 28) : ArcadeVisualThemes.Blend(pal.FrameBottom, pal.CellBgB, 55);
        Color tileHoverTop = ArcadeVisualThemes.Blend(tileTop, pal.Accent, pal.IsLightBoard ? 18 : 26);
        Color tileHoverBot = ArcadeVisualThemes.Blend(tileBot, pal.Accent, pal.IsLightBoard ? 14 : 18);
        Color tileBorder = pal.IsLightBoard ? ArcadeVisualThemes.Blend(pal.GridThin, pal.FrameBorder, 45) : ArcadeVisualThemes.Blend(pal.GridThin, pal.FrameHighlight, 25);

        float gap = Math.Max(1f, 1.4f * s);
        float tileR = Math.Clamp(_cellSize * 0.16f, 3f, 6f * s);

        for (int i = 0; i < _game.TotalCells; i++)
        {
            int r = i / _game.Cols, c = i % _game.Cols;
            bool alt = ((r + c) & 1) == 1;
            Rectangle cr = new(_boardRect.Left + c * _cellSize, _boardRect.Top + r * _cellSize, _cellSize, _cellSize);

            bool revealed = !_game.Paused && (_game.Revealed[i] || (_game.Status == MinesweeperStatus.Lost && _game.Mines[i]));
            var mark = (MinesweeperCellMark)_game.Marks[i];

            if (revealed)
            {
                bool isExploded = i == _game.ExplodedIndex;
                Color bg = isExploded
                    ? ArcadeVisualThemes.Blend(pal.CellBgA, pal.ErrorInk, pal.IsLightBoard ? 35 : 55)
                    : (alt ? pal.CellBgB : pal.CellBgA);

                using (var b = new SolidBrush(bg))
                    g.FillRectangle(b, cr);

                using (var gp = new Pen(ArcadeVisualThemes.Alpha(pal.GridThin, 110), 1f))
                    g.DrawRectangle(gp, cr.X, cr.Y, cr.Width, cr.Height);

                // Wave pop animation tint
                if (_animDurMs.Length > i && _animDurMs[i] > 0 && nowMs >= _animStartMs[i])
                {
                    double t = (nowMs - _animStartMs[i]) / _animDurMs[i];
                    if (t is >= 0 and <= 1)
                    {
                        float pulse = (float)Math.Sin(t * Math.PI);
                        Color cAnim = _animKind[i] == 3 ? pal.SuccessInk : pal.AccentGlow;
                        using var ab = new SolidBrush(ArcadeVisualThemes.Alpha(cAnim, (int)(pulse * (_animKind[i] == 3 ? 95 : 55))));
                        g.FillRectangle(ab, cr);
                    }
                }

                if (_game.Mines[i])
                {
                    float iconSz = _cellSize * 0.62f;
                    RectangleF iconBox = new(cr.X + (cr.Width - iconSz) / 2f, cr.Y + (cr.Height - iconSz) / 2f, iconSz, iconSz);
                    Color mineColor = isExploded ? Color.White : pal.ErrorInk;
                    ArcadeVisualThemes.DrawIcon(g, ArcadeIconKind.Mine, iconBox, mineColor, s * Math.Clamp(_cellSize / 32f, 0.7f, 1.25f));
                }
                else if (_game.Adjacent[i] > 0)
                {
                    int n = _game.Adjacent[i];
                    if (!pal.IsLightBoard)
                    {
                        using var sb = new SolidBrush(Color.FromArgb(95, 0, 0, 0));
                        g.DrawString(n.ToString(), numFont, sb, new RectangleF(cr.X, cr.Y + 1.2f * s, cr.Width, cr.Height), center);
                    }
                    using var nb = new SolidBrush(NumberColor(n, pal.IsLightBoard));
                    g.DrawString(n.ToString(), numFont, nb, cr, center);
                }
            }
            else
            {
                // Unrevealed 3D tactile tile
                RectangleF tr = new(cr.X + gap, cr.Y + gap, cr.Width - gap * 2, cr.Height - gap * 2);
                bool hover = !_game.Paused && !_game.IsFinished && (i == _hoverIndex || (_keyboardActive && Focused && i == _focusIndex));
                Color topC = hover ? tileHoverTop : tileTop;
                Color botC = hover ? tileHoverBot : tileBot;
                Color bdrC = hover ? pal.Accent : tileBorder;

                using (var tp = ArcadeVisualThemes.Rounded(tr, tileR))
                using (var tb = new LinearGradientBrush(tr, topC, botC, 90f))
                using (var tpen = new Pen(bdrC, hover ? 1.4f * s : 1f))
                {
                    g.FillPath(tb, tp);
                    g.DrawPath(tpen, tp);
                }

                // Subtle top bevel sheen on each tactile tile
                if (tr.Width > 12)
                {
                    using var sheen = new Pen(ArcadeVisualThemes.Alpha(pal.FrameHighlight, pal.IsLightBoard ? 180 : 65), 1f);
                    g.DrawLine(sheen, tr.Left + tileR * 0.6f, tr.Top + 1f, tr.Right - tileR * 0.6f, tr.Top + 1f);
                }

                if (!_game.Paused && mark != MinesweeperCellMark.None)
                {
                    bool wrongFlag = _game.Status == MinesweeperStatus.Lost && mark == MinesweeperCellMark.Flag && !_game.Mines[i];
                    if (mark == MinesweeperCellMark.Flag)
                    {
                        float iconSz = _cellSize * 0.56f;
                        RectangleF iconBox = new(tr.X + (tr.Width - iconSz) / 2f, tr.Y + (tr.Height - iconSz) / 2f, iconSz, iconSz);
                        ArcadeVisualThemes.DrawIcon(g, ArcadeIconKind.Flag, iconBox, wrongFlag ? pal.ErrorInk : pal.Accent, s * Math.Clamp(_cellSize / 32f, 0.7f, 1.2f));
                        if (wrongFlag)
                        {
                            using var xPen = new Pen(pal.ErrorInk, 2f * s);
                            g.DrawLine(xPen, tr.Left + 4, tr.Top + 4, tr.Right - 4, tr.Bottom - 4);
                            g.DrawLine(xPen, tr.Right - 4, tr.Top + 4, tr.Left + 4, tr.Bottom - 4);
                        }
                    }
                    else
                    {
                        using var qb = new SolidBrush(pal.AccentSoft);
                        g.DrawString("?", numFont, qb, tr, center);
                    }
                }
            }
        }

        // Crisp keyboard focus ring visible on both revealed and unrevealed cells
        if (_keyboardActive && Focused && !_game.Paused && !_game.IsFinished && _focusIndex >= 0 && _focusIndex < _game.TotalCells)
        {
            int fr = _focusIndex / _game.Cols, fc = _focusIndex % _game.Cols;
            RectangleF fRect = new(_boardRect.Left + fc * _cellSize + 1.5f * s, _boardRect.Top + fr * _cellSize + 1.5f * s, _cellSize - 3f * s, _cellSize - 3f * s);
            using var fPath = ArcadeVisualThemes.Rounded(fRect, Math.Max(3f, tileR));
            using var glowPen = new Pen(ArcadeVisualThemes.Alpha(pal.AccentGlow, 95), 4f * s);
            using var ringPen = new Pen(pal.Accent, Math.Max(2f, 2.2f * s));
            g.DrawPath(glowPen, fPath);
            g.DrawPath(ringPen, fPath);
        }

        // Paused / Won / Lost overlays
        if (_game.Paused)
        {
            using var veil = new SolidBrush(ArcadeVisualThemes.Alpha(pal.FrameBottom, pal.IsLightBoard ? 235 : 228));
            g.FillRectangle(veil, _boardRect);
            using var tf = new Font("Segoe UI", 22f * s, FontStyle.Bold, GraphicsUnit.Pixel);
            using var sf = new Font("Segoe UI", 13f * s, FontStyle.Regular, GraphicsUnit.Pixel);
            using var tb = new SolidBrush(pal.InkPrimary);
            using var mb = new SolidBrush(pal.InkSecondary);
            g.DrawString("Hra pozastavena", tf, tb, new RectangleF(_boardRect.Left, _boardRect.Top + _boardRect.Height * 0.40f, _boardRect.Width, 34 * s), center);
            g.DrawString("Kliknutím nebo stiskem Mezerníku pokračujte", sf, mb, new RectangleF(_boardRect.Left, _boardRect.Top + _boardRect.Height * 0.50f, _boardRect.Width, 24 * s), center);
        }
        else if (_game.IsFinished)
        {
            bool won = _game.Status == MinesweeperStatus.Won;
            int bh = (int)Math.Round(104 * s);
            int bw = Math.Min(_boardRect.Width - (int)(24 * s), (int)(340 * s));
            RectangleF banner = new(_boardRect.Left + (_boardRect.Width - bw) / 2f, _boardRect.Top + (_boardRect.Height - bh) / 2f, bw, bh);

            ArcadeVisualThemes.DrawSoftShadow(g, banner, 14f * s, pal.ShadowColor, s, layers: 5, offsetY: 4f);
            using var bp = ArcadeVisualThemes.Rounded(banner, 14f * s);
            using var bg = new LinearGradientBrush(banner, pal.SurfaceTop, pal.SurfaceBottom, 90f);
            using var bpen = new Pen(won ? pal.SuccessInk : pal.ErrorInk, 2f * s);
            g.FillPath(bg, bp);
            g.DrawPath(bpen, bp);

            float iconSz = 24f * s;
            ArcadeVisualThemes.DrawIcon(g, won ? ArcadeIconKind.Trophy : ArcadeIconKind.Mine,
                new RectangleF(banner.Left + (banner.Width - iconSz) / 2f, banner.Top + 10f * s, iconSz, iconSz),
                won ? pal.SuccessInk : pal.ErrorInk, s);

            using var tf = new Font("Segoe UI", 18.5f * s, FontStyle.Bold, GraphicsUnit.Pixel);
            using var sf = new Font("Segoe UI", 12f * s, FontStyle.Regular, GraphicsUnit.Pixel);
            using var tb = new SolidBrush(pal.SurfaceText);
            using var mb = new SolidBrush(pal.SurfaceMuted);
            string time = TimeSpan.FromSeconds(_game.ElapsedSeconds).ToString(@"mm\:ss");
            g.DrawString(won ? "Pole vyčištěno!" : "Šlápli jste na minu", tf, tb, new RectangleF(banner.Left, banner.Top + 38f * s, banner.Width, 26f * s), center);
            g.DrawString($"Čas {time}  ·  Odkryto {_game.RevealedCount}/{_game.SafeCells}  ·  Nápovědy: {_game.HintsUsed}", sf, mb,
                new RectangleF(banner.Left, banner.Top + 68f * s, banner.Width, 22f * s), center);
        }

        g.Restore(clipState);

        using (var bp = new Pen(pal.GridBox, Math.Max(1.5f, 1.7f * s)))
            g.DrawPath(bp, boardClip);
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing)
        {
            _animTimer.Stop();
            _animTimer.Dispose();
        }
        base.Dispose(disposing);
    }
}
