using System.ComponentModel;
using System.Diagnostics;
using System.Drawing.Drawing2D;
using RadimHub.Modules.Arcade.Data;
using RadimHub.Modules.Arcade.Sudoku;

namespace RadimHub.Modules.Arcade.UI;

/// <summary>
/// Elevated, themed 9×9 Sudoku board with soft shadow, subtle 3×3 checkerboard shading,
/// glowing cell selection, crisp pencil candidates, and smooth 60 FPS completion/victory animations.
/// </summary>
public sealed class SudokuBoardControl : Control
{
    private readonly System.Windows.Forms.Timer _animTimer = new() { Interval = 16 };
    private readonly Stopwatch _clock = Stopwatch.StartNew();
    private readonly double[] _pulseStartMs = new double[SudokuEngine.CellCount];
    private readonly double[] _pulseDurationMs = new double[SudokuEngine.CellCount];
    private readonly bool[] _pulseIsWave = new bool[SudokuEngine.CellCount];

    private SudokuGame? _game;
    private ArcadePreferences _prefs = new();
    private bool _dark = true;
    private int _hoverIndex = -1;
    private Rectangle _boardRect;
    private Rectangle _frameRect;

    public event Action<int>? CellSelected;
    public event Action<int, MouseButtons>? CellClicked;
    public event Action? OutsideClicked;
    public event Action<int, bool>? DigitEntered;
    public event Action? ClearRequested;
    public event Action? TogglePencilRequested;
    public event Action? UndoRequested;
    public event Action? RedoRequested;
    public event Action? HintRequested;
    public event Action? PauseToggleRequested;
    public event Action? EscapeRequested;

    public SudokuBoardControl()
    {
        Name = "SudokuBoard";
        AccessibleName = "Herní mřížka Sudoku 9×9";
        AccessibleRole = AccessibleRole.Graphic;
        TabStop = true;
        SetStyle(
            ControlStyles.UserPaint |
            ControlStyles.AllPaintingInWmPaint |
            ControlStyles.OptimizedDoubleBuffer |
            ControlStyles.ResizeRedraw |
            ControlStyles.Selectable |
            ControlStyles.SupportsTransparentBackColor,
            true);
        BackColor = Color.Transparent;
        Cursor = Cursors.Hand;

        _animTimer.Tick += (_, _) => OnAnimationTick();
    }

    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    public SudokuGame? Game
    {
        get => _game;
        set
        {
            _game = value;
            ClearAnimations();
            Invalidate();
        }
    }

    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    public ArcadePreferences Preferences
    {
        get => _prefs;
        set { _prefs = value; Invalidate(); }
    }

    public Rectangle BoardBounds => _boardRect;
    public Rectangle FrameBounds => _frameRect;

    /// <summary>Returns the client-coordinate rectangle of cell <paramref name="index"/> (0..80), or Empty if not laid out.</summary>
    public Rectangle CellBounds(int index)
    {
        if (index is < 0 or >= SudokuEngine.CellCount) return Rectangle.Empty;
        Rectangle board = _boardRect.Width >= 90 ? _boardRect : ComputeLayout().board;
        int cell = board.Width / 9;
        if (cell <= 0) return Rectangle.Empty;
        int r = index / 9, c = index % 9;
        return new Rectangle(board.Left + c * cell, board.Top + r * cell, cell, cell);
    }

    public void ApplyTheme(bool dark)
    {
        _dark = dark;
        Invalidate();
    }

    /// <summary>Triggers a subtle cell pulse and optional row/col/box completion wave after a move.</summary>
    public void NotifyMoveFeedback(int cellIndex)
    {
        if (_game is null || cellIndex is < 0 or >= SudokuEngine.CellCount) return;
        double now = _clock.Elapsed.TotalMilliseconds;

        if (_game.Completed)
        {
            for (int i = 0; i < 81; i++)
            {
                int r = i / 9, c = i % 9;
                _pulseStartMs[i] = now + (r + c) * 34.0;
                _pulseDurationMs[i] = 520.0;
                _pulseIsWave[i] = true;
            }
            StartAnimations();
            return;
        }

        _pulseStartMs[cellIndex] = now;
        _pulseDurationMs[cellIndex] = 260.0;
        _pulseIsWave[cellIndex] = false;

        int row = cellIndex / 9, col = cellIndex % 9;
        int boxR = (row / 3) * 3, boxC = (col / 3) * 3;
        bool[] conflicts = _game.GetConflicts();

        bool UnitComplete(IEnumerable<int> indices)
        {
            int mask = 0;
            foreach (int i in indices)
            {
                int v = _game.Values[i];
                if (v == 0 || conflicts[i]) return false;
                mask |= 1 << (v - 1);
            }
            return mask == 0x1FF;
        }

        var rowIdx = Enumerable.Range(0, 9).Select(c => row * 9 + c).ToArray();
        var colIdx = Enumerable.Range(0, 9).Select(r => r * 9 + col).ToArray();
        var boxIdx = Enumerable.Range(0, 9).Select(k => (boxR + k / 3) * 9 + (boxC + k % 3)).ToArray();

        if (UnitComplete(rowIdx)) TriggerWave(rowIdx, now);
        if (UnitComplete(colIdx)) TriggerWave(colIdx, now);
        if (UnitComplete(boxIdx)) TriggerWave(boxIdx, now);

        StartAnimations();
    }

    private void TriggerWave(int[] indices, double now)
    {
        for (int k = 0; k < indices.Length; k++)
        {
            int idx = indices[k];
            _pulseStartMs[idx] = now + k * 34.0;
            _pulseDurationMs[idx] = 440.0;
            _pulseIsWave[idx] = true;
        }
    }

    private void StartAnimations()
    {
        if (!IsDisposed && !_animTimer.Enabled) _animTimer.Start();
        Invalidate();
    }

    private void ClearAnimations()
    {
        Array.Clear(_pulseDurationMs);
        _animTimer.Stop();
    }

    private void OnAnimationTick()
    {
        double now = _clock.Elapsed.TotalMilliseconds;
        bool anyActive = false;
        for (int i = 0; i < 81; i++)
        {
            if (_pulseDurationMs[i] <= 0) continue;
            if (now <= _pulseStartMs[i] + _pulseDurationMs[i]) anyActive = true;
            else _pulseDurationMs[i] = 0;
        }
        Invalidate();
        if (!anyActive) _animTimer.Stop();
    }

    private float DpiScale => DeviceDpi / 96f;

    private (Rectangle frame, Rectangle board) ComputeLayout()
    {
        float s = DpiScale;
        int shadowMargin = (int)Math.Round(14 * s);
        int bezel = (int)Math.Round(9 * s);
        int totalInset = shadowMargin + bezel;
        int availW = Math.Max(90, ClientSize.Width - totalInset * 2);
        int availH = Math.Max(90, ClientSize.Height - totalInset * 2);
        int side = Math.Min(availW, availH);
        side = Math.Max(90, (side / 9) * 9);
        int bx = (ClientSize.Width - side) / 2;
        int by = (ClientSize.Height - side) / 2;
        Rectangle board = new(bx, by, side, side);
        Rectangle frame = new(bx - bezel, by - bezel, side + bezel * 2, side + bezel * 2);
        return (frame, board);
    }

    private int CellAt(Point p)
    {
        if (_boardRect.Width <= 0 || !_boardRect.Contains(p)) return -1;
        int cellSize = _boardRect.Width / 9;
        if (cellSize <= 0) return -1;
        int col = Math.Clamp((p.X - _boardRect.Left) / cellSize, 0, 8);
        int row = Math.Clamp((p.Y - _boardRect.Top) / cellSize, 0, 8);
        return row * 9 + col;
    }

    protected override void OnMouseMove(MouseEventArgs e)
    {
        base.OnMouseMove(e);
        int idx = _game is { Paused: false } ? CellAt(e.Location) : -1;
        if (idx != _hoverIndex)
        {
            _hoverIndex = idx;
            Invalidate();
        }
    }

    protected override void OnMouseLeave(EventArgs e)
    {
        base.OnMouseLeave(e);
        if (_hoverIndex >= 0) { _hoverIndex = -1; Invalidate(); }
    }

    protected override void OnMouseDown(MouseEventArgs e)
    {
        base.OnMouseDown(e);
        Focus();
        if (e.Button is not (MouseButtons.Left or MouseButtons.Right) || _game is null) return;
        if (_game.Paused)
        {
            if (e.Button == MouseButtons.Left) PauseToggleRequested?.Invoke();
            return;
        }
        int idx = CellAt(e.Location);
        if (idx >= 0)
        {
            _game.SelectedIndex = idx;
            CellSelected?.Invoke(idx);
            CellClicked?.Invoke(idx, e.Button);
            Invalidate();
        }
        else
        {
            OutsideClicked?.Invoke();
        }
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

        if (e.Control && e.KeyCode == Keys.Z) { UndoRequested?.Invoke(); e.Handled = e.SuppressKeyPress = true; return; }
        if (e.Control && e.KeyCode == Keys.Y) { RedoRequested?.Invoke(); e.Handled = e.SuppressKeyPress = true; return; }

        if (e.KeyCode is Keys.P or Keys.Space && !e.Control && !e.Alt)
        {
            PauseToggleRequested?.Invoke();
            e.Handled = e.SuppressKeyPress = true;
            return;
        }

        if (_game.Paused) return;

        int sel = _game.SelectedIndex < 0 ? 0 : _game.SelectedIndex;
        int r = sel / 9, c = sel % 9;
        switch (e.KeyCode)
        {
            case Keys.Escape: EscapeRequested?.Invoke(); e.Handled = e.SuppressKeyPress = true; return;
            case Keys.Up or Keys.W: MoveSelection((r + 8) % 9, c); e.Handled = true; return;
            case Keys.Down or Keys.S: MoveSelection((r + 1) % 9, c); e.Handled = true; return;
            case Keys.Left or Keys.A: MoveSelection(r, (c + 8) % 9); e.Handled = true; return;
            case Keys.Right or Keys.D: MoveSelection(r, (c + 1) % 9); e.Handled = true; return;
            case Keys.Back or Keys.Delete or Keys.D0 or Keys.NumPad0:
                ClearRequested?.Invoke(); e.Handled = e.SuppressKeyPress = true; return;
            case Keys.N:
                TogglePencilRequested?.Invoke(); e.Handled = e.SuppressKeyPress = true; return;
            case Keys.H:
                HintRequested?.Invoke(); e.Handled = e.SuppressKeyPress = true; return;
        }

        int digit = e.KeyCode switch
        {
            >= Keys.D1 and <= Keys.D9 => e.KeyCode - Keys.D0,
            >= Keys.NumPad1 and <= Keys.NumPad9 => e.KeyCode - Keys.NumPad0,
            _ => 0
        };
        if (digit is >= 1 and <= 9 && !e.Control && !e.Alt)
        {
            DigitEntered?.Invoke(digit, e.Shift);
            e.Handled = e.SuppressKeyPress = true;
        }
    }

    private void MoveSelection(int row, int col)
    {
        if (_game is null) return;
        _game.SelectedIndex = row * 9 + col;
        CellSelected?.Invoke(_game.SelectedIndex);
        Invalidate();
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        Graphics g = e.Graphics;
        bool highContrast = SystemInformation.HighContrast;
        SudokuVisualPalette pal = SudokuVisualThemes.Resolve(_prefs.BoardTheme, _dark);
        float s = DpiScale;

        g.SmoothingMode = SmoothingMode.AntiAlias;
        g.TextRenderingHint = System.Drawing.Text.TextRenderingHint.ClearTypeGridFit;

        (_frameRect, _boardRect) = ComputeLayout();
        if (_boardRect.Width < 90) return;

        int cell = _boardRect.Width / 9;
        float frameRadius = 14f * s;
        float boardRadius = 8f * s;

        // 1. Multi-layer soft drop shadow under the elevated 3D board frame
        if (!highContrast)
            SudokuVisualThemes.DrawSoftShadow(g, _frameRect, frameRadius, pal.ShadowColor, s, layers: 6, offsetY: 5f);

        // 2. Elevated bezel card with gradient & subtle top-edge sheen
        using (var framePath = SudokuVisualThemes.Rounded(_frameRect, frameRadius))
        {
            if (highContrast)
            {
                using var b = new SolidBrush(SystemColors.Window);
                using var p = new Pen(SystemColors.WindowText, 2f * s);
                g.FillPath(b, framePath);
                g.DrawPath(p, framePath);
            }
            else
            {
                using var bg = new LinearGradientBrush(_frameRect, pal.FrameTop, pal.FrameBottom, 90f);
                g.FillPath(bg, framePath);
                using var border = new Pen(pal.FrameBorder, Math.Max(1.2f, 1.3f * s));
                g.DrawPath(border, framePath);

                // Subtle top specular highlight line
                RectangleF sheenRect = new(_frameRect.Left + frameRadius, _frameRect.Top + 1f * s, _frameRect.Width - frameRadius * 2, 1f * s);
                if (sheenRect.Width > 4)
                {
                    using var sheenPen = new Pen(SudokuVisualThemes.Alpha(pal.FrameHighlight, pal.IsLightBoard ? 180 : 85), 1f * s);
                    g.DrawLine(sheenPen, sheenRect.Left, sheenRect.Top, sheenRect.Right, sheenRect.Top);
                }
            }
        }

        // 3. Clipped rounded 9×9 playing grid
        GraphicsState savedState = g.Save();
        using var boardClipPath = SudokuVisualThemes.Rounded(_boardRect, boardRadius);
        g.SetClip(boardClipPath);

        using (var baseBg = new SolidBrush(highContrast ? SystemColors.Window : pal.CellBgA))
            g.FillRectangle(baseBg, _boardRect);

        double nowMs = _clock.Elapsed.TotalMilliseconds;

        if (_game is not null)
        {
            bool[] conflicts = _prefs.HighlightConflicts ? _game.GetConflicts() : new bool[81];
            int sel = _game.SelectedIndex;
            int selR = sel >= 0 ? sel / 9 : -1;
            int selC = sel >= 0 ? sel % 9 : -1;
            int selBox = sel >= 0 ? (selR / 3) * 3 + (selC / 3) : -1;
            int selDigit = sel >= 0 ? _game.Values[sel] : 0;

            float digitPx = Math.Max(15f, cell * 0.56f);
            float notePx = Math.Max(8.5f, cell * 0.245f);
            using var givenFont = new Font("Segoe UI", digitPx, FontStyle.Bold, GraphicsUnit.Pixel);
            using var userFont = new Font("Segoe UI Semibold", digitPx, FontStyle.Regular, GraphicsUnit.Pixel);
            using var noteFont = new Font("Segoe UI", notePx, FontStyle.Regular, GraphicsUnit.Pixel);
            using var noteBoldFont = new Font("Segoe UI", notePx, FontStyle.Bold, GraphicsUnit.Pixel);
            using var centerFmt = new StringFormat { Alignment = StringAlignment.Center, LineAlignment = StringAlignment.Center };

            for (int i = 0; i < 81; i++)
            {
                int r = i / 9, c = i % 9;
                int boxR = r / 3, boxC = c / 3;
                int box = boxR * 3 + boxC;
                bool altBox = ((boxR + boxC) & 1) == 1;
                Rectangle cr = new(_boardRect.Left + c * cell, _boardRect.Top + r * cell, cell, cell);

                bool isSel = i == sel;
                bool isGiven = _game.IsGiven(i);
                int val = _game.Values[i];
                bool isConflict = !_game.Paused && conflicts[i];
                bool isSameDigit = !_game.Paused && _prefs.HighlightSameNumbers && selDigit > 0 && val == selDigit;
                bool isPeer = !_game.Paused && sel >= 0 && !isSel && (r == selR || c == selC || box == selBox);

                // Base checkerboard + given cell tint
                Color baseFill = highContrast
                    ? SystemColors.Window
                    : isGiven
                        ? (altBox ? pal.GivenBgB : pal.GivenBgA)
                        : (altBox ? pal.CellBgB : pal.CellBgA);

                using (var b = new SolidBrush(baseFill))
                    g.FillRectangle(b, cr);

                if (!_game.Paused)
                {
                    // Layered state highlights
                    if (isPeer && !isSel)
                    {
                        using var pb = new SolidBrush(highContrast ? SystemColors.Control : SudokuVisualThemes.Alpha(pal.PeerTint, pal.PeerAlpha));
                        g.FillRectangle(pb, cr);
                    }

                    if (i == _hoverIndex && !isSel)
                    {
                        using var hb = new SolidBrush(SudokuVisualThemes.Alpha(pal.HoverTint, pal.HoverAlpha));
                        g.FillRectangle(hb, cr);
                    }

                    if (isSameDigit && !isSel && !isConflict)
                    {
                        float inset = Math.Max(2f, 3f * s);
                        RectangleF pill = new(cr.X + inset, cr.Y + inset, cr.Width - inset * 2, cr.Height - inset * 2);
                        using var pillPath = SudokuVisualThemes.Rounded(pill, 6f * s);
                        using var sb = new SolidBrush(highContrast ? SystemColors.ControlDark : SudokuVisualThemes.Alpha(pal.SameTint, pal.SameAlpha));
                        g.FillPath(sb, pillPath);
                    }

                    if (isConflict)
                    {
                        using var cb = new SolidBrush(highContrast ? SystemColors.Window : pal.ConflictBg);
                        g.FillRectangle(cb, cr);
                    }

                    if (isSel)
                    {
                        if (highContrast)
                        {
                            using var sb = new SolidBrush(SystemColors.Highlight);
                            g.FillRectangle(sb, cr);
                        }
                        else
                        {
                            using var sg = new LinearGradientBrush(cr, pal.SelectedTop, pal.SelectedBottom, 90f);
                            g.FillRectangle(sg, cr);
                        }
                    }

                    // Active cell pulse / completion wave animation
                    if (_pulseDurationMs[i] > 0 && nowMs >= _pulseStartMs[i])
                    {
                        double t = (nowMs - _pulseStartMs[i]) / _pulseDurationMs[i];
                        if (t is >= 0 and <= 1)
                        {
                            float intensity = (float)Math.Sin(t * Math.PI);
                            Color flashColor = _pulseIsWave[i] ? pal.SuccessInk : pal.AccentGlow;
                            int alpha = (int)Math.Round(intensity * (_pulseIsWave[i] ? 105 : 85));
                            using var fb = new SolidBrush(SudokuVisualThemes.Alpha(flashColor, alpha));
                            g.FillRectangle(fb, cr);
                        }
                    }

                    // Conflict corner dot
                    if (isConflict && !highContrast)
                    {
                        float dot = Math.Max(4.5f, 5.5f * s);
                        using var db = new SolidBrush(pal.ErrorInk);
                        g.FillEllipse(db, cr.Right - dot - 3.5f * s, cr.Top + 3.5f * s, dot, dot);
                    }

                    // Digit or 3×3 pencil marks
                    if (val > 0)
                    {
                        Color ink = highContrast
                            ? (isSel ? SystemColors.HighlightText : SystemColors.WindowText)
                            : isConflict ? pal.ErrorInk
                            : isGiven ? pal.GivenInk
                            : pal.UserInk;

                        // Subtle drop shadow behind digits on dark boards for crisp depth
                        if (!highContrast && !pal.IsLightBoard)
                        {
                            using var shadowBrush = new SolidBrush(Color.FromArgb(95, 0, 0, 0));
                            RectangleF shadowRect = new(cr.X, cr.Y + 1.2f * s, cr.Width, cr.Height);
                            g.DrawString(val.ToString(), isGiven ? givenFont : userFont, shadowBrush, shadowRect, centerFmt);
                        }
                        using var textBrush = new SolidBrush(ink);
                        g.DrawString(val.ToString(), isGiven ? givenFont : userFont, textBrush, cr, centerFmt);
                    }
                    else if (_game.Notes[i] != 0)
                    {
                        ushort mask = _game.Notes[i];
                        float padNote = cell * 0.06f;
                        float subW = (cell - padNote * 2) / 3f;
                        float subH = (cell - padNote * 2) / 3f;
                        for (int d = 1; d <= 9; d++)
                        {
                            if ((mask & (1 << (d - 1))) == 0) continue;
                            int nr = (d - 1) / 3, nc = (d - 1) % 3;
                            RectangleF nrRect = new(cr.Left + padNote + nc * subW, cr.Top + padNote + nr * subH, subW, subH);
                            bool highlightNote = _prefs.HighlightSameNumbers && selDigit == d;
                            if (highlightNote && !highContrast)
                            {
                                using var pill = new SolidBrush(SudokuVisualThemes.Alpha(pal.Accent, 48));
                                g.FillEllipse(pill, nrRect.X + 1, nrRect.Y + 1, nrRect.Width - 2, nrRect.Height - 2);
                            }
                            Color noteColor = highContrast ? SystemColors.WindowText : highlightNote ? pal.NoteHighlightInk : pal.NoteInk;
                            using var nb = new SolidBrush(noteColor);
                            g.DrawString(d.ToString(), highlightNote ? noteBoldFont : noteFont, nb, nrRect, centerFmt);
                        }
                    }
                }
            }

            // Grid lines: crisp thin cell borders + strong 3×3 sector dividers
            using var thinPen = new Pen(highContrast ? SystemColors.GrayText : pal.GridThin, Math.Max(1f, 1f * s));
            using var boldPen = new Pen(highContrast ? SystemColors.WindowText : pal.GridBox, Math.Max(2f, 2.2f * s));

            for (int k = 1; k < 9; k++)
            {
                if (k % 3 == 0) continue;
                int x = _boardRect.Left + k * cell;
                int y = _boardRect.Top + k * cell;
                g.DrawLine(thinPen, x, _boardRect.Top, x, _boardRect.Bottom);
                g.DrawLine(thinPen, _boardRect.Left, y, _boardRect.Right, y);
            }
            for (int k = 3; k < 9; k += 3)
            {
                int x = _boardRect.Left + k * cell;
                int y = _boardRect.Top + k * cell;
                g.DrawLine(boldPen, x, _boardRect.Top, x, _boardRect.Bottom);
                g.DrawLine(boldPen, _boardRect.Left, y, _boardRect.Right, y);
            }

            // Selected cell glowing focus ring
            if (!_game.Paused && sel >= 0)
            {
                int r = sel / 9, c = sel % 9;
                RectangleF selRect = new(_boardRect.Left + c * cell + 1.5f * s, _boardRect.Top + r * cell + 1.5f * s, cell - 3f * s, cell - 3f * s);
                using var selPath = SudokuVisualThemes.Rounded(selRect, 5f * s);
                if (!highContrast)
                {
                    using var glowPen = new Pen(SudokuVisualThemes.Alpha(pal.AccentGlow, 95), 4.5f * s);
                    g.DrawPath(glowPen, selPath);
                }
                using var selPen = new Pen(highContrast ? SystemColors.Highlight : pal.Accent, Math.Max(2f, 2.2f * s));
                g.DrawPath(selPen, selPath);
            }
        }

        // Paused veil
        if (_game is { Paused: true })
        {
            using var veil = new SolidBrush(SudokuVisualThemes.Alpha(pal.FrameBottom, pal.IsLightBoard ? 235 : 225));
            g.FillRectangle(veil, _boardRect);
            using var titleF = new Font("Segoe UI", 22f * s, FontStyle.Bold, GraphicsUnit.Pixel);
            using var subF = new Font("Segoe UI", 13f * s, FontStyle.Regular, GraphicsUnit.Pixel);
            using var tb = new SolidBrush(pal.GivenInk);
            using var mb = new SolidBrush(pal.NoteInk);
            using var fmt = new StringFormat { Alignment = StringAlignment.Center, LineAlignment = StringAlignment.Center };
            g.DrawString("Hra pozastavena", titleF, tb, new RectangleF(_boardRect.Left, _boardRect.Top + _boardRect.Height * 0.40f, _boardRect.Width, 34 * s), fmt);
            g.DrawString("Kliknutím nebo stiskem Mezerníku pokračujte", subF, mb, new RectangleF(_boardRect.Left, _boardRect.Top + _boardRect.Height * 0.50f, _boardRect.Width, 24 * s), fmt);
        }
        else if (_game is { Completed: true })
        {
            using var dim = new SolidBrush(Color.FromArgb(pal.IsLightBoard ? 110 : 135, pal.ShadowColor));
            g.FillRectangle(dim, _boardRect);

            int bannerH = (int)Math.Round(108 * s);
            int bannerW = Math.Min(_boardRect.Width - (int)(32 * s), (int)(360 * s));
            RectangleF banner = new(_boardRect.Left + (_boardRect.Width - bannerW) / 2f, _boardRect.Top + (_boardRect.Height - bannerH) / 2f, bannerW, bannerH);

            if (!highContrast)
                SudokuVisualThemes.DrawSoftShadow(g, banner, 14f * s, pal.ShadowColor, s, layers: 5, offsetY: 4f);

            using var path = SudokuVisualThemes.Rounded(banner, 14f * s);
            using var bg = new LinearGradientBrush(banner, pal.SurfaceTop, pal.SurfaceBottom, 90f);
            using var border = new Pen(pal.Accent, 2f * s);
            g.FillPath(bg, path);
            g.DrawPath(border, path);

            // Star emblem
            float starSz = 26f * s;
            SudokuVisualThemes.DrawGameIcon(g, GameIconKind.Star,
                new RectangleF(banner.Left + (banner.Width - starSz) / 2f, banner.Top + 10f * s, starSz, starSz), pal.Accent, s);

            using var titleF = new Font("Segoe UI", 19f * s, FontStyle.Bold, GraphicsUnit.Pixel);
            using var subF = new Font("Segoe UI", 12.5f * s, FontStyle.Regular, GraphicsUnit.Pixel);
            using var tb = new SolidBrush(pal.SurfaceText);
            using var mb = new SolidBrush(pal.SurfaceMuted);
            using var fmt = new StringFormat { Alignment = StringAlignment.Center, LineAlignment = StringAlignment.Center };
            string timeText = TimeSpan.FromSeconds(_game.ElapsedSeconds).ToString(@"mm\:ss");
            string title = _game.DailyDate is { } d ? $"Denní výzva {d:d. M.} vyřešena!" : "Sudoku vyřešeno!";
            g.DrawString(title, titleF, tb, new RectangleF(banner.Left, banner.Top + 40f * s, banner.Width, 28f * s), fmt);
            g.DrawString($"Čas {timeText}  ·  Chyby: {_game.Mistakes}  ·  Nápovědy: {_game.HintsUsed}", subF, mb,
                new RectangleF(banner.Left, banner.Top + 70f * s, banner.Width, 24f * s), fmt);
        }

        g.Restore(savedState);

        // Crisp inner grid outline around the rounded 9×9 board
        using (var boardBorderPen = new Pen(highContrast ? SystemColors.WindowText : pal.GridBox, Math.Max(1.6f, 1.8f * s)))
            g.DrawPath(boardBorderPen, boardClipPath);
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
