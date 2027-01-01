using System.Drawing.Drawing2D;
using RadimHub.Controls;
using RadimHub.Modules.Arcade.Data;
using RadimHub.Modules.Arcade.Sudoku;
using RadimHub.VisualIdentity;

namespace RadimHub.Modules.Arcade.UI;

/// <summary>
/// Focused, balanced Sudoku gameplay view: slim action bar on top and a cohesively centered
/// [9×9 Board | Controls Card] pair with 3×3 keypad, pencil/action grid, progress indicator and options menu.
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
    private readonly SudokuBoardControl _board = new();
    private readonly ControlsCard _controlsCard = new();
    private readonly Label _padTitle = new() { Text = "Číselník", AutoSize = true, UseMnemonic = false };
    private readonly Label _progressLabel = new() { Name = "SudokuProgressLabel", AutoSize = true, UseMnemonic = false };
    private readonly ProgressStrip _progressBar = new();
    private readonly FluentButton[] _numButtons = new FluentButton[9];
    private readonly FluentButton _pencilBtn = new() { Name = "SudokuPencil", Text = "Tužka (N)" };
    private readonly FluentButton _eraseBtn = new() { Name = "SudokuErase", Text = "Smazat" };
    private readonly FluentButton _undoBtn = new() { Name = "SudokuUndo", Text = "Zpět" };
    private readonly FluentButton _redoBtn = new() { Name = "SudokuRedo", Text = "Znovu" };
    private readonly FluentButton _hintBtn = new() { Name = "SudokuHint", Text = "Nápověda" };
    private readonly FluentButton _restartBtn = new() { Name = "SudokuRestart", Text = "Restart" };
    private readonly Label _shortcutsHint = new() { AutoSize = false, UseMnemonic = false,
        Text = "Šipky pohyb · 1–9 číslo · N tužka · H nápověda · P pauza" };
    private readonly Label _notice = new() { Name = "ArcadeNotice", AutoSize = false, Visible = false, UseMnemonic = false };

    private SudokuGame? _game;
    private ArcadePreferences _prefs = new();
    private bool _dark = true;
    private bool _syncingMenu;

    public SudokuBoardControl Board => _board;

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
        _padTitle.Font = new Font("Segoe UI", 10.5f, FontStyle.Bold);
        _progressLabel.Font = new Font("Segoe UI", 9f);
        _shortcutsHint.Font = new Font("Segoe UI", 8.4f);

        _optionsMenu.Items.AddRange([_miSame, _miConflicts, _miAutoNotes, _miTimer]);
        foreach (ToolStripMenuItem item in new[] { _miSame, _miConflicts, _miAutoNotes, _miTimer })
            item.CheckedChanged += (_, _) => EmitPreferences();

        _backBtn.Click += (_, _) => BackToSetupRequested?.Invoke();
        _newSetupBtn.Click += (_, _) => BackToSetupRequested?.Invoke();
        _pauseBtn.Click += (_, _) => PauseToggleRequested?.Invoke();
        _optionsBtn.Click += (_, _) => _optionsMenu.Show(_optionsBtn, new Point(0, _optionsBtn.Height));

        _topBar.Controls.AddRange([_backBtn, _heading, _metaLabel, _timerLabel, _pauseBtn, _optionsBtn, _newSetupBtn]);
        _topBar.Layout += (_, _) => LayoutTopBar();

        for (int i = 0; i < 9; i++)
        {
            int digit = i + 1;
            var btn = new FluentButton
            {
                Name = "SudokuNum" + digit,
                Text = digit.ToString(),
                AccessibleName = "Číslice " + digit
            };
            btn.Click += (_, _) => DigitEntered?.Invoke(digit, false);
            _numButtons[i] = btn;
            _controlsCard.Controls.Add(btn);
        }

        _pencilBtn.Click += (_, _) => TogglePencilRequested?.Invoke();
        _eraseBtn.Click += (_, _) => EraseRequested?.Invoke();
        _undoBtn.Click += (_, _) => UndoRequested?.Invoke();
        _redoBtn.Click += (_, _) => RedoRequested?.Invoke();
        _hintBtn.Click += (_, _) => HintRequested?.Invoke();
        _restartBtn.Click += (_, _) => RestartRequested?.Invoke();

        _board.DigitEntered += (d, shift) => DigitEntered?.Invoke(d, shift);
        _board.ClearRequested += () => EraseRequested?.Invoke();
        _board.TogglePencilRequested += () => TogglePencilRequested?.Invoke();
        _board.UndoRequested += () => UndoRequested?.Invoke();
        _board.RedoRequested += () => RedoRequested?.Invoke();
        _board.HintRequested += () => HintRequested?.Invoke();
        _board.PauseToggleRequested += () => PauseToggleRequested?.Invoke();

        _controlsCard.Controls.AddRange([_padTitle, _progressLabel, _progressBar,
            _pencilBtn, _eraseBtn, _undoBtn, _redoBtn, _hintBtn, _restartBtn, _shortcutsHint, _notice]);
        _controlsCard.Layout += (_, _) => LayoutControlsCard();

        _arena.Controls.AddRange([_board, _controlsCard]);
        _arena.Layout += (_, _) => LayoutArena();

        Controls.Add(_arena);
        Controls.Add(_topBar);
    }

    public void Bind(SudokuGame game, ArcadePreferences prefs)
    {
        _game = game;
        _prefs = prefs;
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

        for (int i = 0; i < 9; i++)
        {
            int digit = i + 1;
            int rem = _game.RemainingCount(digit);
            FluentButton btn = _numButtons[i];
            btn.Text = rem > 0 ? $"{digit}  ({rem})" : $"{digit}  ✓";
            btn.Enabled = !_game.Completed && !_game.Paused;
            btn.ForeColor = rem == 0 ? tokens.Muted : tokens.Text;
            btn.Invalidate();
        }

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
        _controlsCard.ApplyTheme(dark);
        _progressBar.ApplyTheme(dark, accent);

        _heading.ForeColor = _timerLabel.ForeColor = _padTitle.ForeColor = t.Text;
        _metaLabel.ForeColor = _progressLabel.ForeColor = _shortcutsHint.ForeColor = t.Muted;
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

        foreach (FluentButton b in _numButtons) StyleBtn(b, false, t.Panel);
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
        int pad = Px(16);
        int gap = Px(18);
        int availW = Math.Max(Px(360), w - pad * 2);
        int availH = Math.Max(Px(300), h - pad * 2);

        int panelW = Px(w < Px(760) ? 236 : 268);
        int maxBoardW = Math.Max(Px(270), availW - panelW - gap);
        int boardSide = Math.Min(maxBoardW, Math.Min(availH, Px(620)));
        // Align board container tightly around the 9x9 square + padding
        int totalW = boardSide + gap + panelW;
        int startX = Math.Max(pad, (w - totalW) / 2);
        int startY = Math.Max(pad, (h - boardSide) / 2);

        _board.SetBounds(startX, startY, boardSide, boardSide);
        _controlsCard.SetBounds(startX + boardSide + gap, startY, panelW, boardSide);
    }

    private void LayoutControlsCard()
    {
        int w = _controlsCard.ClientSize.Width;
        int h = _controlsCard.ClientSize.Height;
        int pad = Px(14);
        int innerW = Math.Max(Px(160), w - pad * 2);
        bool compact = h < Px(420);
        int gap = Px(compact ? 6 : 8);
        int y = Px(compact ? 10 : 14);

        // Header + progress
        _padTitle.Location = new Point(pad, y);
        _progressLabel.Location = new Point(w - pad - _progressLabel.PreferredWidth, y + Px(2));
        y += _padTitle.PreferredHeight + Px(6);

        _progressBar.SetBounds(pad, y, innerW, Px(5));
        y += Px(compact ? 12 : 16);

        // 3x3 keypad
        int numW = (innerW - gap * 2) / 3;
        int numH = Px(compact ? 36 : 46);
        for (int i = 0; i < 9; i++)
        {
            int r = i / 3, c = i % 3;
            _numButtons[i].SetBounds(pad + c * (numW + gap), y + r * (numH + gap), numW, numH);
        }
        y += 3 * numH + 2 * gap + Px(compact ? 10 : 16);

        // 2x3 action buttons
        int actW = (innerW - gap) / 2;
        int actH = Px(compact ? 32 : 36);
        FluentButton[] actions = [_pencilBtn, _eraseBtn, _undoBtn, _redoBtn, _hintBtn, _restartBtn];
        for (int i = 0; i < actions.Length; i++)
        {
            int r = i / 2, c = i % 2;
            actions[i].SetBounds(pad + c * (actW + gap), y + r * (actH + gap), actW, actH);
        }
        y += 3 * actH + 2 * gap + Px(compact ? 8 : 14);

        int remainingH = h - pad - y;
        _shortcutsHint.Visible = remainingH >= Px(28) && !_notice.Visible;
        if (_shortcutsHint.Visible)
            _shortcutsHint.SetBounds(pad, h - pad - Px(32), innerW, Px(32));
        if (_notice.Visible)
            _notice.SetBounds(pad, y, innerW, Math.Max(Px(24), remainingH));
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

    private sealed class ControlsCard : Panel
    {
        private bool _dark = true;
        public ControlsCard()
        {
            Name = "SudokuControlsPanel";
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
        public void ApplyTheme(bool dark, Color accent) { _dark = dark; _accent = accent; BackColor = ControlTokens.For(dark).Panel; Invalidate(); }
        protected override void OnPaint(PaintEventArgs e)
        {
            ControlTokens t = ControlTokens.For(_dark);
            e.Graphics.Clear(t.Panel);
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
}
