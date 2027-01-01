using System.ComponentModel;
using System.Drawing.Drawing2D;
using RadimHub.Controls;
using RadimHub.Modules.Arcade.Data;
using RadimHub.Modules.Arcade.Sudoku;
using RadimHub.VisualIdentity;

namespace RadimHub.Modules.Arcade.UI;

/// <summary>
/// Custom double-buffered 9×9 Sudoku board with DPI scaling, peer/same-number/conflict highlighting,
/// 3×3 candidate pencil marks, paused veil and victory overlay.
/// </summary>
public sealed class SudokuBoardControl : Control
{
    private SudokuGame? _game;
    private ArcadePreferences _prefs = new();
    private bool _dark = true;
    private int _hoverIndex = -1;
    private Rectangle _boardRect;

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
        SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer |
            ControlStyles.ResizeRedraw | ControlStyles.Selectable, true);
        Cursor = Cursors.Hand;
    }

    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    public SudokuGame? Game
    {
        get => _game;
        set { _game = value; Invalidate(); }
    }

    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    public ArcadePreferences Preferences
    {
        get => _prefs;
        set { _prefs = value; Invalidate(); }
    }

    public Rectangle BoardBounds => _boardRect;

    /// <summary>Returns the client-coordinate rectangle of cell <paramref name="index"/> (0..80), or Empty if not laid out.</summary>
    public Rectangle CellBounds(int index)
    {
        if (index is < 0 or >= SudokuEngine.CellCount) return Rectangle.Empty;
        Rectangle board = _boardRect.Width >= 90 ? _boardRect : ComputeBoardRect();
        int cell = board.Width / 9;
        if (cell <= 0) return Rectangle.Empty;
        int r = index / 9, c = index % 9;
        return new Rectangle(board.Left + c * cell, board.Top + r * cell, cell, cell);
    }

    public void ApplyTheme(bool dark)
    {
        _dark = dark;
        BackColor = ControlTokens.For(dark).Canvas;
        Invalidate();
    }

    private float DpiScale => DeviceDpi / 96f;

    private Rectangle ComputeBoardRect()
    {
        int pad = (int)Math.Round(6 * DpiScale);
        int availW = Math.Max(90, ClientSize.Width - pad * 2);
        int availH = Math.Max(90, ClientSize.Height - pad * 2);
        int side = Math.Min(availW, availH);
        // Make side divisible by 9 for razor-sharp pixel-aligned cell grid lines.
        side = Math.Max(90, (side / 9) * 9);
        int x = (ClientSize.Width - side) / 2;
        int y = (ClientSize.Height - side) / 2;
        return new Rectangle(x, y, side, side);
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
        ControlTokens tokens = ControlTokens.For(_dark);
        ModuleIdentity identity = ModuleIdentity.For(ArcadeModule.Id);
        Color accent = identity.AccentFor(_dark);
        Color accentInk = identity.Ink(_dark);
        bool highContrast = SystemInformation.HighContrast;

        g.Clear(highContrast ? SystemColors.Window : BackColor);
        g.SmoothingMode = SmoothingMode.AntiAlias;
        g.TextRenderingHint = System.Drawing.Text.TextRenderingHint.ClearTypeGridFit;

        _boardRect = ComputeBoardRect();
        if (_boardRect.Width < 90) return;

        int cell = _boardRect.Width / 9;
        float s = DpiScale;

        // Board surface background
        Color boardBg = highContrast ? SystemColors.Window : _dark ? Blend(tokens.Panel, tokens.Raised, 30) : Color.White;
        Color peerBg = highContrast ? SystemColors.Control : Blend(boardBg, accent, _dark ? 11 : 7);
        Color sameBg = highContrast ? SystemColors.ControlDark : Blend(boardBg, accent, _dark ? 26 : 16);
        Color selectedBg = highContrast ? SystemColors.Highlight : Blend(boardBg, accent, _dark ? 38 : 24);
        Color hoverBg = highContrast ? SystemColors.Control : Blend(boardBg, tokens.Text, _dark ? 8 : 5);
        Color conflictBg = highContrast ? SystemColors.Window : Blend(boardBg, tokens.Error, _dark ? 28 : 16);
        Color givenBg = highContrast ? SystemColors.Window : _dark ? Blend(boardBg, tokens.Canvas, 22) : Blend(boardBg, tokens.Raised, 45);

        using (var bgBrush = new SolidBrush(boardBg))
            g.FillRectangle(bgBrush, _boardRect);

        if (_game is not null)
        {
            bool[] conflicts = _prefs.HighlightConflicts ? _game.GetConflicts() : new bool[81];
            int sel = _game.SelectedIndex;
            int selR = sel >= 0 ? sel / 9 : -1;
            int selC = sel >= 0 ? sel % 9 : -1;
            int selBox = sel >= 0 ? (selR / 3) * 3 + (selC / 3) : -1;
            int selDigit = sel >= 0 ? _game.Values[sel] : 0;

            float digitPx = Math.Max(14f, cell * 0.56f);
            float notePx = Math.Max(8f, cell * 0.245f);
            using var givenFont = new Font("Segoe UI", digitPx, FontStyle.Bold, GraphicsUnit.Pixel);
            using var userFont = new Font("Segoe UI", digitPx, FontStyle.Regular, GraphicsUnit.Pixel);
            using var noteFont = new Font("Segoe UI", notePx, FontStyle.Regular, GraphicsUnit.Pixel);
            using var noteBoldFont = new Font("Segoe UI", notePx, FontStyle.Bold, GraphicsUnit.Pixel);
            using var centerFmt = new StringFormat { Alignment = StringAlignment.Center, LineAlignment = StringAlignment.Center };

            for (int i = 0; i < 81; i++)
            {
                int r = i / 9, c = i % 9, box = (r / 3) * 3 + (c / 3);
                Rectangle cr = new(_boardRect.Left + c * cell, _boardRect.Top + r * cell, cell, cell);
                bool isSel = i == sel;
                bool isGiven = _game.IsGiven(i);
                int val = _game.Values[i];
                bool isConflict = !_game.Paused && conflicts[i];
                bool isSameDigit = !_game.Paused && _prefs.HighlightSameNumbers && selDigit > 0 && val == selDigit;
                bool isPeer = !_game.Paused && sel >= 0 && !isSel && (r == selR || c == selC || box == selBox);

                Color fill = boardBg;
                if (!_game.Paused)
                {
                    if (isSel) fill = selectedBg;
                    else if (isConflict) fill = conflictBg;
                    else if (isSameDigit) fill = sameBg;
                    else if (isPeer) fill = peerBg;
                    else if (i == _hoverIndex) fill = hoverBg;
                    else if (isGiven) fill = givenBg;
                }

                if (fill != boardBg)
                {
                    using var b = new SolidBrush(fill);
                    g.FillRectangle(b, cr);
                }

                if (_game.Paused) continue;

                if (val > 0)
                {
                    Color ink = highContrast
                        ? (isSel ? SystemColors.HighlightText : SystemColors.WindowText)
                        : isConflict ? tokens.Error
                        : isGiven ? tokens.Text
                        : accentInk;
                    using var textBrush = new SolidBrush(ink);
                    g.DrawString(val.ToString(), isGiven ? givenFont : userFont, textBrush, cr, centerFmt);
                }
                else if (_game.Notes[i] != 0)
                {
                    ushort mask = _game.Notes[i];
                    float subW = cell / 3f, subH = cell / 3f;
                    for (int d = 1; d <= 9; d++)
                    {
                        if ((mask & (1 << (d - 1))) == 0) continue;
                        int nr = (d - 1) / 3, nc = (d - 1) % 3;
                        RectangleF nrRect = new(cr.Left + nc * subW, cr.Top + nr * subH, subW, subH);
                        bool highlightNote = _prefs.HighlightSameNumbers && selDigit == d;
                        Color noteColor = highContrast ? SystemColors.WindowText : highlightNote ? accentInk : tokens.Muted;
                        using var nb = new SolidBrush(noteColor);
                        g.DrawString(d.ToString(), highlightNote ? noteBoldFont : noteFont, nb, nrRect, centerFmt);
                    }
                }
            }

            // Grid lines: thin inner cell lines + bold 3x3 box lines
            Color thinColor = highContrast ? SystemColors.GrayText : Blend(tokens.Border, boardBg, _dark ? 35 : 25);
            Color boldColor = highContrast ? SystemColors.WindowText : Blend(tokens.Border, tokens.Text, _dark ? 45 : 35);
            using var thinPen = new Pen(thinColor, Math.Max(1f, s));
            using var boldPen = new Pen(boldColor, Math.Max(2f, 2.2f * s));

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

            // Selected cell crisp focus ring
            if (!_game.Paused && sel >= 0)
            {
                int r = sel / 9, c = sel % 9;
                Rectangle selRect = new(_boardRect.Left + c * cell + 1, _boardRect.Top + r * cell + 1, cell - 2, cell - 2);
                using var selPen = new Pen(highContrast ? SystemColors.Highlight : accent, Math.Max(2f, 2.4f * s));
                g.DrawRectangle(selPen, selRect);
            }
        }

        // Outer frame
        using (var outerPen = new Pen(highContrast ? SystemColors.WindowText : Blend(tokens.Border, tokens.Text, 30), Math.Max(2f, 2.2f * s)))
            g.DrawRectangle(outerPen, _boardRect);

        // Paused veil
        if (_game is { Paused: true })
        {
            using var veil = new SolidBrush(Color.FromArgb(_dark ? 215 : 225, tokens.Panel));
            g.FillRectangle(veil, _boardRect);
            using var titleF = new Font("Segoe UI", 20f * s, FontStyle.Bold, GraphicsUnit.Pixel);
            using var subF = new Font("Segoe UI", 13f * s, FontStyle.Regular, GraphicsUnit.Pixel);
            using var tb = new SolidBrush(tokens.Text);
            using var mb = new SolidBrush(tokens.Muted);
            using var fmt = new StringFormat { Alignment = StringAlignment.Center, LineAlignment = StringAlignment.Center };
            g.DrawString("Hra pozastavena", titleF, tb, new RectangleF(_boardRect.Left, _boardRect.Top + _boardRect.Height * 0.40f, _boardRect.Width, 32 * s), fmt);
            g.DrawString("Kliknutím nebo stiskem Mezerníku pokračujte", subF, mb, new RectangleF(_boardRect.Left, _boardRect.Top + _boardRect.Height * 0.50f, _boardRect.Width, 24 * s), fmt);
        }
        else if (_game is { Completed: true })
        {
            int bannerH = (int)Math.Round(72 * s);
            Rectangle banner = new(_boardRect.Left + (int)(16 * s), _boardRect.Top + (_boardRect.Height - bannerH) / 2, _boardRect.Width - (int)(32 * s), bannerH);
            using var path = Rounded(banner, 10 * s);
            using var bg = new SolidBrush(tokens.Panel);
            using var border = new Pen(accent, 2f * s);
            g.FillPath(bg, path);
            g.DrawPath(border, path);
            using var titleF = new Font("Segoe UI", 18f * s, FontStyle.Bold, GraphicsUnit.Pixel);
            using var subF = new Font("Segoe UI", 12.5f * s, FontStyle.Regular, GraphicsUnit.Pixel);
            using var tb = new SolidBrush(accentInk);
            using var mb = new SolidBrush(tokens.Text);
            using var fmt = new StringFormat { Alignment = StringAlignment.Center, LineAlignment = StringAlignment.Center };
            string timeText = TimeSpan.FromSeconds(_game.ElapsedSeconds).ToString(@"mm\:ss");
            string title = _game.DailyDate is { } d ? $"Denní výzva {d:d. M.} vyřešena!" : "Sudoku vyřešeno!";
            g.DrawString(title, titleF, tb, new RectangleF(banner.Left, banner.Top + 10 * s, banner.Width, 26 * s), fmt);
            g.DrawString($"Čas {timeText}  ·  Chyby: {_game.Mistakes}  ·  Nápovědy: {_game.HintsUsed}", subF, mb,
                new RectangleF(banner.Left, banner.Top + 38 * s, banner.Width, 22 * s), fmt);
        }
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
