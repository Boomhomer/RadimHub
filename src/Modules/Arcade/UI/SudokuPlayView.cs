using System.Drawing.Drawing2D;
using RadimHub.Controls;
using RadimHub.Modules.Arcade.Data;
using RadimHub.Modules.Arcade.Sudoku;
using RadimHub.VisualIdentity;

namespace RadimHub.Modules.Arcade.UI;

/// <summary>
/// Clean, centered Sudoku gameplay view: slim top bar, large centered 9×9 board, floating MS Office style
/// 3×3 cell number picker on cell click, slim bottom action toolbar and subtle remaining-digit strip.
/// </summary>
internal sealed class SudokuPlayView : Panel
{
    private readonly Panel _topBar = new() { Name = "SudokuTopBar", Dock = DockStyle.Top };
    private readonly FluentButton _backBtn = new() { Name = "SudokuBackToSetup", Text = "← Zpět" };
    private readonly Label _heading = new() { Name = "SudokuHeading", AutoSize = true, UseMnemonic = false };
    private readonly Label _metaLabel = new() { Name = "SudokuMeta", AutoSize = true, UseMnemonic = false };
    private readonly Label _timerLabel = new() { Name = "SudokuTimer", AutoSize = true, UseMnemonic = false };
    private readonly FluentButton _pauseBtn = new() { Name = "SudokuPause", Text = "Pauza", AccessibleName = "Pozastavit nebo pokračovat" };
    private readonly FluentButton _optionsBtn = new() { Name = "SudokuOptionsBtn", Text = "Možnosti ▾", AccessibleName = "Možnosti zobrazení Sudoku" };
    private readonly FluentButton _newSetupBtn = new() { Name = "SudokuNewSetupBtn", Text = "Nová hra…" };
    private readonly ContextMenuStrip _optionsMenu = new() { Name = "SudokuOptionsMenu" };
    private readonly ToolStripMenuItem _miSame = new("Zvýraznit stejná čísla") { CheckOnClick = true };
    private readonly ToolStripMenuItem _miConflicts = new("Zvýraznit konflikty") { CheckOnClick = true };
    private readonly ToolStripMenuItem _miAutoNotes = new("Čistit poznámky automaticky") { CheckOnClick = true };
    private readonly ToolStripMenuItem _miTimer = new("Zobrazit stopky") { CheckOnClick = true };

    private readonly Panel _arena = new() { Name = "SudokuArena", Dock = DockStyle.Fill };
    private readonly Label _modeStatusLabel = new() { Name = "SudokuModeStatus", AutoSize = false, AutoEllipsis = true, UseMnemonic = false };
    private readonly Label _progressLabel = new() { Name = "SudokuProgressLabel", AutoSize = true, UseMnemonic = false };
    private readonly ProgressStrip _progressBar = new();
    private readonly SudokuBoardControl _board = new();
    private readonly SudokuCellPicker _picker = new();

    private readonly ToolbarCard _actionBar = new();
    private readonly FluentButton _pencilBtn = new() { Name = "SudokuPencil", Text = "Tužka (N)" };
    private readonly FluentButton _eraseBtn = new() { Name = "SudokuErase", Text = "Smazat" };
    private readonly FluentButton _undoBtn = new() { Name = "SudokuUndo", Text = "Zpět" };
    private readonly FluentButton _redoBtn = new() { Name = "SudokuRedo", Text = "Znovu" };
    private readonly FluentButton _hintBtn = new() { Name = "SudokuHint", Text = "Nápověda" };
    private readonly FluentButton _restartBtn = new() { Name = "SudokuRestart", Text = "Restart" };

    private readonly RemainingStrip _remainingStrip = new();
    private readonly Label _notice = new() { Name = "ArcadeNotice", AutoSize = false, Visible = false, UseMnemonic = false, TextAlign = ContentAlignment.MiddleCenter };

    private SudokuGame? _game;
    private ArcadePreferences _prefs = new();
    private bool _dark = true;
    private bool _syncingMenu;

    public SudokuBoardControl Board => _board;
    internal SudokuCellPicker Picker => _picker;

    public event Action? BackToSetupRequested;
    public event Action<int, bool>? DigitEntered;
    public event Action? EraseRequested;
    public event Action? TogglePencilRequested;
    public event Action? UndoRequested;
    public event Action? RedoRequested;
    public event Action? HintRequested;
    public event Action? RestartRequested;
    public event Action? PauseToggleRequested;
    public event Action<ArcadePreferences>? PreferencesChanged;

    public SudokuPlayView()
    {
        Name = "SudokuPlayView";
        Dock = DockStyle.Fill;
        DoubleBuffered = true;

        _heading.Font = new Font("Segoe UI", 12.5f, FontStyle.Bold);
        _timerLabel.Font = new Font("Segoe UI", 13f, FontStyle.Bold);
        _metaLabel.Font = new Font("Segoe UI", 9.3f);
        _modeStatusLabel.Font = new Font("Segoe UI", 9f);
        _progressLabel.Font = new Font("Segoe UI", 9f, FontStyle.Bold);

        _optionsMenu.Items.AddRange([_miSame, _miConflicts, _miAutoNotes, _miTimer]);
        foreach (ToolStripMenuItem item in new[] { _miSame, _miConflicts, _miAutoNotes, _miTimer })
            item.CheckedChanged += (_, _) => EmitPreferences();

        _backBtn.Click += (_, _) => { _picker.HidePicker(); BackToSetupRequested?.Invoke(); };
        _newSetupBtn.Click += (_, _) => { _picker.HidePicker(); BackToSetupRequested?.Invoke(); };
        _pauseBtn.Click += (_, _) => { _picker.HidePicker(); PauseToggleRequested?.Invoke(); };
        _optionsBtn.Click += (_, _) => { _picker.HidePicker(); _optionsMenu.Show(_optionsBtn, new Point(0, _optionsBtn.Height)); };

        _topBar.Controls.AddRange([_backBtn, _heading, _metaLabel, _timerLabel, _pauseBtn, _optionsBtn, _newSetupBtn]);
        _topBar.Layout += (_, _) => LayoutTopBar();

        _pencilBtn.Click += (_, _) => TogglePencilRequested?.Invoke();
        _eraseBtn.Click += (_, _) => { _picker.HidePicker(); EraseRequested?.Invoke(); };
        _undoBtn.Click += (_, _) => { _picker.HidePicker(); UndoRequested?.Invoke(); };
        _redoBtn.Click += (_, _) => { _picker.HidePicker(); RedoRequested?.Invoke(); };
        _hintBtn.Click += (_, _) => { _picker.HidePicker(); HintRequested?.Invoke(); };
        _restartBtn.Click += (_, _) => { _picker.HidePicker(); RestartRequested?.Invoke(); };

        _actionBar.Controls.AddRange([_pencilBtn, _eraseBtn, _undoBtn, _redoBtn, _hintBtn, _restartBtn]);
        _actionBar.Layout += (_, _) => LayoutActionBar();

        // Board & floating picker wiring
        _board.CellClicked += OnBoardCellClicked;
        _board.OutsideClicked += () => _picker.HidePicker();
        _board.EscapeRequested += () => _picker.HidePicker();
        _board.DigitEntered += (d, shift) => { _picker.HidePicker(); DigitEntered?.Invoke(d, shift); };
        _board.ClearRequested += () => { _picker.HidePicker(); EraseRequested?.Invoke(); };
        _board.TogglePencilRequested += () => TogglePencilRequested?.Invoke();
        _board.UndoRequested += () => { _picker.HidePicker(); UndoRequested?.Invoke(); };
        _board.RedoRequested += () => { _picker.HidePicker(); RedoRequested?.Invoke(); };
        _board.HintRequested += () => { _picker.HidePicker(); HintRequested?.Invoke(); };
        _board.PauseToggleRequested += () => { _picker.HidePicker(); PauseToggleRequested?.Invoke(); };

        _picker.DigitPicked += (cellIndex, digit, pencil) =>
        {
            if (_game is null) return;
            _game.SelectedIndex = cellIndex;
            DigitEntered?.Invoke(digit, pencil);
            if (!pencil || _game.Completed) _picker.HidePicker();
            else _picker.SyncState(_game, _game.PencilMode);
            _board.Focus();
        };
        _picker.ClearPicked += cellIndex =>
        {
            if (_game is null) return;
            _game.SelectedIndex = cellIndex;
            EraseRequested?.Invoke();
            _picker.HidePicker();
            _board.Focus();
        };
        _picker.PencilModeChanged += pencil =>
        {
            if (_game is not null && _game.PencilMode != pencil)
                TogglePencilRequested?.Invoke();
        };
        _picker.DismissRequested += () => { _picker.HidePicker(); _board.Focus(); };

        _remainingStrip.DigitClicked += digit =>
        {
            if (_game is null || _game.Paused || _game.Completed) return;
            _picker.HidePicker();
            if (_game.SelectedIndex >= 0 && !_game.IsGiven(_game.SelectedIndex))
                DigitEntered?.Invoke(digit, false);
            _board.Focus();
        };

        _arena.MouseDown += (_, _) => _picker.HidePicker();
        _arena.Controls.AddRange([_picker, _modeStatusLabel, _progressLabel, _progressBar, _board, _actionBar, _remainingStrip, _notice]);
        _arena.Layout += (_, _) => LayoutArena();

        Controls.Add(_arena);
        Controls.Add(_topBar);
    }

    internal void OpenPickerForCell(int cellIndex, bool forcePencil = false)
    {
        if (_game is null || _game.Paused || _game.Completed || _game.IsGiven(cellIndex))
        {
            _picker.HidePicker();
            return;
        }
        _game.SelectedIndex = cellIndex;
        if (forcePencil && !_game.PencilMode) TogglePencilRequested?.Invoke();
        Rectangle cellInBoard = _board.CellBounds(cellIndex);
        if (cellInBoard.IsEmpty) return;
        Rectangle cellInArena = new(
            _board.Left + cellInBoard.Left,
            _board.Top + cellInBoard.Top,
            cellInBoard.Width,
            cellInBoard.Height);
        _picker.ShowForCell(_game, cellIndex, _game.PencilMode, cellInArena, _arena.ClientRectangle);
    }

    private void OnBoardCellClicked(int cellIndex, MouseButtons button)
    {
        if (_game is null || _game.Paused || _game.Completed)
        {
            _picker.HidePicker();
            return;
        }
        if (_game.IsGiven(cellIndex))
        {
            // Clicking a fixed given digit closes picker and highlights matching digits on the board.
            _picker.HidePicker();
            return;
        }
        // Toggle off if left-clicking the exact cell already hosting the picker.
        if (button == MouseButtons.Left && _picker.Visible && _picker.CellIndex == cellIndex)
        {
            _picker.HidePicker();
            return;
        }
        OpenPickerForCell(cellIndex, forcePencil: button == MouseButtons.Right);
    }

    public void Bind(SudokuGame game, ArcadePreferences prefs)
    {
        _game = game;
        _prefs = prefs;
        _picker.HidePicker();
        _board.Game = game;
        _board.Preferences = prefs;

        _syncingMenu = true;
        try
        {
            _miSame.Checked = prefs.HighlightSameNumbers;
            _miConflicts.Checked = prefs.HighlightConflicts;
            _miAutoNotes.Checked = prefs.AutoClearNotes;
            _miTimer.Checked = prefs.ShowTimer;
        }
        finally { _syncingMenu = false; }

        RefreshState();
    }

    public void RefreshTimerOnly()
    {
        if (_game is null) return;
        _timerLabel.Visible = _prefs.ShowTimer;
        _timerLabel.Text = FormatTime(_game.ElapsedSeconds);
    }

    public void RefreshState()
    {
        if (_game is null) return;
        ControlTokens tokens = ControlTokens.For(_dark);
        Color accent = ModuleIdentity.For(ArcadeModule.Id).AccentFor(_dark);
        Color onAccent = _dark ? ControlTokens.Dark.Canvas : Color.White;

        _heading.Text = _game.DailyDate is { } d
            ? $"Denní výzva · {d:d. M. yyyy}"
            : $"Sudoku · {SudokuEngine.DifficultyLabel(_game.Difficulty)}";
        _timerLabel.Visible = _prefs.ShowTimer;
        _timerLabel.Text = FormatTime(_game.ElapsedSeconds);
        _metaLabel.Text = $"Chyby: {_game.Mistakes}  ·  Nápovědy: {_game.HintsUsed}";

        int filled = _game.Values.Count(v => v > 0);
        _progressLabel.Text = $"{filled} / 81";
        _progressBar.Progress = filled / 81f;
        _modeStatusLabel.Text = _game.Paused
            ? "Pozastaveno"
            : _game.Completed
                ? "Vyřešeno!"
                : _game.PencilMode
                    ? "Tužka zapnuta · klikněte do buňky pro poznámky"
                    : "Klikněte do buňky pro výběr čísla · klávesy 1–9";

        _pauseBtn.Text = _game.Paused ? "Pokračovat" : "Pauza";
        _pauseBtn.Enabled = !_game.Completed;
        _undoBtn.Enabled = _game.CanUndo && !_game.Paused;
        _redoBtn.Enabled = _game.CanRedo && !_game.Paused;
        _hintBtn.Enabled = !_game.Completed && !_game.Paused;
        _eraseBtn.Enabled = !_game.Completed && !_game.Paused;
        _restartBtn.Enabled = !_game.Completed && !_game.Paused;

        _pencilBtn.Primary = _game.PencilMode;
        _pencilBtn.Text = _game.PencilMode ? "Tužka: ZAP" : "Tužka (N)";
        _pencilBtn.ForeColor = _game.PencilMode ? onAccent : tokens.Text;
        _pencilBtn.Accent = accent;
        _pencilBtn.Invalidate();

        if (_game.Paused || _game.Completed) _picker.HidePicker();
        else if (_picker.Visible) _picker.SyncState(_game, _game.PencilMode);

        _remainingStrip.UpdateGame(_game);
        _board.Preferences = _prefs;
        _board.Invalidate();
        LayoutTopBar();
    }

    public void ShowNotice(string? text)
    {
        _notice.Text = text ?? "";
        _notice.Visible = !string.IsNullOrWhiteSpace(text);
    }

    public void ApplyTheme(bool dark)
    {
        _dark = dark;
        ControlTokens t = ControlTokens.For(dark);
        Color accent = ModuleIdentity.For(ArcadeModule.Id).AccentFor(dark);
        Color onAccent = dark ? ControlTokens.Dark.Canvas : Color.White;

        BackColor = _arena.BackColor = t.Canvas;
        _topBar.BackColor = t.Panel;
        _actionBar.ApplyTheme(dark);
        _progressBar.ApplyTheme(dark, accent);
        _remainingStrip.ApplyTheme(dark);
        _picker.ApplyTheme(dark);

        _heading.ForeColor = _timerLabel.ForeColor = _progressLabel.ForeColor = t.Text;
        _metaLabel.ForeColor = _modeStatusLabel.ForeColor = t.Muted;
        _notice.ForeColor = t.Error;

        void StyleBtn(FluentButton b, bool primary, Color bg)
        {
            b.Primary = primary;
            b.Accent = accent;
            b.BackColor = bg;
            b.ForeColor = primary ? onAccent : t.Text;
            b.Invalidate();
        }

        StyleBtn(_backBtn, false, t.Panel);
        StyleBtn(_pauseBtn, false, t.Panel);
        StyleBtn(_optionsBtn, false, t.Panel);
        StyleBtn(_newSetupBtn, true, t.Panel);

        StyleBtn(_pencilBtn, _game?.PencilMode == true, t.Panel);
        foreach (FluentButton b in new[] { _eraseBtn, _undoBtn, _redoBtn, _hintBtn, _restartBtn })
            StyleBtn(b, false, t.Panel);

        _optionsMenu.Renderer = new ToolStripProfessionalRenderer(new MenuColors(t, accent));
        _optionsMenu.BackColor = t.Panel;
        _optionsMenu.ForeColor = t.Text;
        foreach (ToolStripItem item in _optionsMenu.Items) item.ForeColor = t.Text;

        _board.ApplyTheme(dark);
        if (_game is not null) RefreshState();
        Invalidate(true);
    }

    private void EmitPreferences()
    {
        if (_syncingMenu) return;
        _prefs = new ArcadePreferences(
            HighlightSameNumbers: _miSame.Checked,
            HighlightConflicts: _miConflicts.Checked,
            AutoClearNotes: _miAutoNotes.Checked,
            ShowTimer: _miTimer.Checked);
        _board.Preferences = _prefs;
        _timerLabel.Visible = _prefs.ShowTimer;
        LayoutTopBar();
        PreferencesChanged?.Invoke(_prefs);
    }

    private float S => DeviceDpi / 96f;
    private int Px(float v) => (int)Math.Round(v * S);

    protected override void OnSizeChanged(EventArgs e)
    {
        base.OnSizeChanged(e);
        _topBar.Height = Px(Width < Px(700) ? 90 : 54);
        _picker.HidePicker();
    }

    private void LayoutTopBar()
    {
        int w = _topBar.ClientSize.Width;
        int pad = Px(14);
        int ctrlH = Px(34);
        bool twoRows = w < Px(700);
        int row1Y = twoRows ? Px(8) : (_topBar.Height - ctrlH) / 2;

        int backW = Px(76);
        _backBtn.SetBounds(pad, row1Y, backW, ctrlH);
        _heading.Location = new Point(_backBtn.Right + Px(12), row1Y + (ctrlH - _heading.PreferredHeight) / 2);

        if (!twoRows)
        {
            int right = w - pad;
            int newW = Px(94), optW = Px(96), pauseW = Px(88);
            _newSetupBtn.SetBounds(right - newW, row1Y, newW, ctrlH); right -= newW + Px(8);
            _optionsBtn.SetBounds(right - optW, row1Y, optW, ctrlH); right -= optW + Px(8);
            _pauseBtn.SetBounds(right - pauseW, row1Y, pauseW, ctrlH); right -= pauseW + Px(12);

            if (_timerLabel.Visible)
            {
                int tw = Math.Max(Px(52), _timerLabel.PreferredWidth);
                _timerLabel.Location = new Point(right - tw, row1Y + (ctrlH - _timerLabel.PreferredHeight) / 2);
                right -= tw + Px(14);
            }
            _metaLabel.Visible = right - _heading.Right > Px(155);
            if (_metaLabel.Visible)
                _metaLabel.Location = new Point(_heading.Right + Px(16), row1Y + (ctrlH - _metaLabel.PreferredHeight) / 2);
        }
        else
        {
            int right = w - pad;
            int pauseW = Px(84);
            _pauseBtn.SetBounds(right - pauseW, row1Y, pauseW, ctrlH); right -= pauseW + Px(8);
            if (_timerLabel.Visible)
            {
                int tw = Math.Max(Px(52), _timerLabel.PreferredWidth);
                _timerLabel.Location = new Point(right - tw, row1Y + (ctrlH - _timerLabel.PreferredHeight) / 2);
            }
            _metaLabel.Visible = false;

            int row2Y = row1Y + ctrlH + Px(6);
            int optW = Px(96), newW = Px(94);
            _optionsBtn.SetBounds(pad, row2Y, optW, ctrlH);
            _newSetupBtn.SetBounds(_optionsBtn.Right + Px(8), row2Y, newW, ctrlH);
        }
    }

    private void LayoutArena()
    {
        int w = _arena.ClientSize.Width;
        int h = _arena.ClientSize.Height;
        int padX = Px(16), padY = Px(12);

        int headerH = Px(28);
        int actionH = Px(48);
        int stripH = Px(36);
        int gaps = Px(8 + 10 + 8);
        bool showStrip = h >= Px(450);

        int reservedH = headerH + actionH + (showStrip ? stripH : 0) + gaps + padY * 2;
        int maxBoardH = Math.Max(Px(252), h - reservedH);
        int maxBoardW = Math.Max(Px(252), w - padX * 2);
        int boardSide = Math.Min(Math.Min(maxBoardH, maxBoardW), Px(580));

        // Toolbar width matches board (with a sensible floor so 6 buttons never clip text)
        int barW = Math.Min(maxBoardW, Math.Max(boardSide, Px(528)));
        int totalH = headerH + Px(8) + boardSide + Px(10) + actionH + (showStrip ? Px(8) + stripH : 0);
        int top = Math.Max(padY, (h - totalH) / 2);

        int boardLeft = (w - boardSide) / 2;
        int barLeft = (w - barW) / 2;

        // Progress header aligned to board width without overlapping right-aligned counter
        int progW = _progressLabel.PreferredWidth;
        int statusW = Math.Max(Px(60), boardSide - progW - Px(10));
        _modeStatusLabel.SetBounds(boardLeft, top, statusW, Px(18));
        _progressLabel.Location = new Point(boardLeft + boardSide - progW, top);
        _progressBar.SetBounds(boardLeft, top + Px(20), boardSide, Px(5));

        int boardTop = top + headerH + Px(8);
        _board.SetBounds(boardLeft, boardTop, boardSide, boardSide);

        int actionTop = boardTop + boardSide + Px(10);
        _actionBar.SetBounds(barLeft, actionTop, barW, actionH);

        _remainingStrip.Visible = showStrip;
        if (showStrip)
            _remainingStrip.SetBounds(barLeft, actionTop + actionH + Px(8), barW, stripH);

        if (_notice.Visible)
            _notice.SetBounds(barLeft, h - Px(28), barW, Px(24));
    }

    private void LayoutActionBar()
    {
        int pad = Px(8), gap = Px(6);
        int w = _actionBar.ClientSize.Width - pad * 2;
        int h = _actionBar.ClientSize.Height - pad * 2;
        FluentButton[] buttons = [_pencilBtn, _eraseBtn, _undoBtn, _redoBtn, _hintBtn, _restartBtn];
        int btnW = Math.Max(Px(54), (w - gap * (buttons.Length - 1)) / buttons.Length);
        int totalW = btnW * buttons.Length + gap * (buttons.Length - 1);
        int x = (_actionBar.ClientSize.Width - totalW) / 2;
        for (int i = 0; i < buttons.Length; i++)
        {
            buttons[i].SetBounds(x, pad, btnW, h);
            x += btnW + gap;
        }
    }

    private static string FormatTime(int totalSeconds)
    {
        var ts = TimeSpan.FromSeconds(Math.Max(0, totalSeconds));
        return ts.TotalHours >= 1 ? ts.ToString(@"h\:mm\:ss") : ts.ToString(@"mm\:ss");
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing) _optionsMenu.Dispose();
        base.Dispose(disposing);
    }

    private sealed class ToolbarCard : Panel
    {
        private bool _dark = true;
        public ToolbarCard()
        {
            Name = "SudokuActionBar";
            SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true);
        }
        public void ApplyTheme(bool dark) { _dark = dark; BackColor = ControlTokens.For(dark).Panel; Invalidate(); }
        protected override void OnPaint(PaintEventArgs e)
        {
            ControlTokens t = ControlTokens.For(_dark);
            e.Graphics.Clear(t.Canvas);
            e.Graphics.SmoothingMode = SmoothingMode.AntiAlias;
            float s = DeviceDpi / 96f;
            using var path = Rounded(new RectangleF(0.5f, 0.5f, Width - 1, Height - 1), 10 * s);
            using var bg = new SolidBrush(t.Panel);
            using var pen = new Pen(t.Border);
            e.Graphics.FillPath(bg, path);
            e.Graphics.DrawPath(pen, path);
        }
    }

    /// <summary>Compact horizontal row of 9 remaining-count pills (1–9) below the toolbar.</summary>
    private sealed class RemainingStrip : Control
    {
        private readonly int[] _remaining = [9, 9, 9, 9, 9, 9, 9, 9, 9];
        private readonly Rectangle[] _rects = new Rectangle[9];
        private int _hover = -1;
        private bool _dark = true;

        public event Action<int>? DigitClicked;

        public RemainingStrip()
        {
            Name = "SudokuRemainingStrip";
            Cursor = Cursors.Hand;
            SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true);
        }

        public void UpdateGame(SudokuGame game)
        {
            for (int d = 1; d <= 9; d++) _remaining[d - 1] = game.RemainingCount(d);
            Invalidate();
        }

        public void ApplyTheme(bool dark)
        {
            _dark = dark;
            BackColor = ControlTokens.For(dark).Canvas;
            Invalidate();
        }

        protected override void OnMouseMove(MouseEventArgs e)
        {
            base.OnMouseMove(e);
            int hit = -1;
            for (int i = 0; i < 9; i++) if (_rects[i].Contains(e.Location)) { hit = i; break; }
            if (hit != _hover) { _hover = hit; Invalidate(); }
        }

        protected override void OnMouseLeave(EventArgs e)
        {
            base.OnMouseLeave(e);
            if (_hover >= 0) { _hover = -1; Invalidate(); }
        }

        protected override void OnMouseDown(MouseEventArgs e)
        {
            base.OnMouseDown(e);
            if (e.Button != MouseButtons.Left) return;
            for (int i = 0; i < 9; i++)
                if (_rects[i].Contains(e.Location)) { DigitClicked?.Invoke(i + 1); break; }
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            Graphics g = e.Graphics;
            ControlTokens t = ControlTokens.For(_dark);
            ModuleIdentity id = ModuleIdentity.For(ArcadeModule.Id);
            Color accent = id.AccentFor(_dark);
            float s = DeviceDpi / 96f;

            g.Clear(BackColor);
            g.SmoothingMode = SmoothingMode.AntiAlias;
            g.TextRenderingHint = System.Drawing.Text.TextRenderingHint.ClearTypeGridFit;

            int gap = (int)Math.Round(6 * s);
            int cellW = Math.Max(28, (Width - gap * 8) / 9);
            int totalW = cellW * 9 + gap * 8;
            int x0 = (Width - totalW) / 2;

            using var numF = new Font("Segoe UI", 12.5f * s, FontStyle.Bold, GraphicsUnit.Pixel);
            using var remF = new Font("Segoe UI", 9.5f * s, FontStyle.Regular, GraphicsUnit.Pixel);
            using var fmt = new StringFormat { Alignment = StringAlignment.Center, LineAlignment = StringAlignment.Center };

            for (int i = 0; i < 9; i++)
            {
                Rectangle r = new(x0 + i * (cellW + gap), 1, cellW, Height - 2);
                _rects[i] = r;
                int rem = _remaining[i];
                bool done = rem == 0;
                bool hov = _hover == i && !done;

                Color bg = done ? t.Canvas : hov ? Blend(t.Panel, accent, _dark ? 22 : 12) : t.Panel;
                Color edge = done ? Blend(t.Canvas, t.Border, 45) : hov ? accent : t.Border;

                using var path = Rounded(r, 6 * s);
                using var fb = new SolidBrush(bg);
                using var ep = new Pen(edge);
                g.FillPath(fb, path);
                g.DrawPath(ep, path);

                using var nb = new SolidBrush(done ? Blend(t.Muted, t.Canvas, 45) : t.Text);
                using var rb = new SolidBrush(done ? Blend(t.Muted, accent, 35) : t.Muted);
                g.DrawString((i + 1).ToString(), numF, nb, new RectangleF(r.Left, r.Top + 1 * s, r.Width, r.Height * 0.56f), fmt);
                g.DrawString(done ? "✓" : rem.ToString(), remF, rb, new RectangleF(r.Left, r.Top + r.Height * 0.54f, r.Width, r.Height * 0.42f), fmt);
            }
        }
    }

    private sealed class ProgressStrip : Control
    {
        private float _progress;
        private bool _dark = true;
        private Color _accent = Color.Coral;

        [System.ComponentModel.DesignerSerializationVisibility(System.ComponentModel.DesignerSerializationVisibility.Hidden)]
        public float Progress { get => _progress; set { _progress = Math.Clamp(value, 0f, 1f); Invalidate(); } }

        public ProgressStrip()
        {
            SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true);
        }
        public void ApplyTheme(bool dark, Color accent) { _dark = dark; _accent = accent; BackColor = ControlTokens.For(dark).Canvas; Invalidate(); }
        protected override void OnPaint(PaintEventArgs e)
        {
            ControlTokens t = ControlTokens.For(_dark);
            e.Graphics.Clear(t.Canvas);
            e.Graphics.SmoothingMode = SmoothingMode.AntiAlias;
            float r = Math.Max(1f, Height / 2f);
            using (var track = Rounded(new RectangleF(0, 0, Width, Height), r))
            using (var tb = new SolidBrush(t.Raised))
                e.Graphics.FillPath(tb, track);
            float fillW = Width * _progress;
            if (fillW >= 2f)
            {
                using var fill = Rounded(new RectangleF(0, 0, fillW, Height), r);
                using var fb = new SolidBrush(_accent);
                e.Graphics.FillPath(fb, fill);
            }
        }
    }

    private sealed class MenuColors(ControlTokens t, Color accent) : ProfessionalColorTable
    {
        public override Color ToolStripDropDownBackground => t.Panel;
        public override Color ImageMarginGradientBegin => t.Panel;
        public override Color ImageMarginGradientMiddle => t.Panel;
        public override Color ImageMarginGradientEnd => t.Panel;
        public override Color MenuBorder => t.Border;
        public override Color MenuItemBorder => accent;
        public override Color MenuItemSelected => t.Raised;
        public override Color CheckBackground => t.Raised;
        public override Color CheckSelectedBackground => t.Raised;
        public override Color CheckPressedBackground => t.Raised;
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
