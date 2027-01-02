using System.Drawing.Drawing2D;
using RadimHub.Controls;
using RadimHub.Modules.Arcade.Data;
using RadimHub.Modules.Arcade.Sudoku;

namespace RadimHub.Modules.Arcade.UI;

/// <summary>
/// Premium Sudoku play stage: ambient glowing backdrop, switchable board themes,
/// game HUD pills, elevated 3D 9×9 board, floating pointer cell picker,
/// vector icon action bar and circular remaining-digit progress rings.
/// </summary>
internal sealed class SudokuPlayView : Panel
{
    private readonly Panel _topBar = new() { Name = "SudokuTopBar", Dock = DockStyle.Top };
    private readonly FluentButton _backBtn = new() { Name = "SudokuBackToSetup", Text = "← Zpět" };
    private readonly Label _heading = new() { Name = "SudokuHeading", AutoSize = true, UseMnemonic = false };
    private readonly Label _timerLabel = new() { Name = "SudokuTimer", AutoSize = true, UseMnemonic = false };
    private readonly FluentButton _pauseBtn = new() { Name = "SudokuPause", Text = "Pauza", AccessibleName = "Pozastavit nebo pokračovat" };
    private readonly FluentButton _themeBtn = new() { Name = "SudokuThemeBtn", Text = "Vzhled ▾", AccessibleName = "Výběr barevného motivu desky Sudoku" };
    private readonly FluentButton _optionsBtn = new() { Name = "SudokuOptionsBtn", Text = "Možnosti ▾", AccessibleName = "Možnosti zobrazení Sudoku" };
    private readonly FluentButton _newSetupBtn = new() { Name = "SudokuNewSetupBtn", Text = "Nová hra…" };

    private readonly ContextMenuStrip _themeMenu = new() { Name = "SudokuThemeMenu" };
    private readonly List<(string Id, ToolStripMenuItem Item)> _themeItems = [];

    private readonly ContextMenuStrip _optionsMenu = new() { Name = "SudokuOptionsMenu" };
    private readonly ToolStripMenuItem _miSame = new("Zvýraznit stejná čísla") { CheckOnClick = true };
    private readonly ToolStripMenuItem _miConflicts = new("Zvýraznit konflikty") { CheckOnClick = true };
    private readonly ToolStripMenuItem _miAutoNotes = new("Čistit poznámky automaticky") { CheckOnClick = true };
    private readonly ToolStripMenuItem _miTimer = new("Zobrazit stopky") { CheckOnClick = true };

    private readonly GameStagePanel _stage = new() { Name = "SudokuArena", Dock = DockStyle.Fill };
    private readonly SudokuHudStrip _hud = new();
    private readonly SudokuBoardControl _board = new();
    private readonly SudokuCellPicker _picker = new();
    private readonly SudokuIconToolbar _actionBar = new();
    private readonly SudokuDigitRings _digitRings = new();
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
        _timerLabel.Font = new Font("Segoe UI", 13.5f, FontStyle.Bold);

        foreach (var (id, label, swatch) in SudokuVisualThemes.All)
        {
            var mi = new ToolStripMenuItem(label) { Image = CreateSwatchIcon(swatch) };
            string capturedId = id;
            mi.Click += (_, _) => SelectBoardTheme(capturedId);
            _themeItems.Add((id, mi));
            _themeMenu.Items.Add(mi);
        }

        _optionsMenu.Items.AddRange([_miSame, _miConflicts, _miAutoNotes, _miTimer]);
        foreach (ToolStripMenuItem item in new[] { _miSame, _miConflicts, _miAutoNotes, _miTimer })
            item.CheckedChanged += (_, _) => EmitPreferences();

        _backBtn.Click += (_, _) => { _picker.HidePicker(); BackToSetupRequested?.Invoke(); };
        _newSetupBtn.Click += (_, _) => { _picker.HidePicker(); BackToSetupRequested?.Invoke(); };
        _pauseBtn.Click += (_, _) => { _picker.HidePicker(); PauseToggleRequested?.Invoke(); };
        _themeBtn.Click += (_, _) => { _picker.HidePicker(); _themeMenu.Show(_themeBtn, new Point(0, _themeBtn.Height)); };
        _themeMenu.Closed += (_, _) => BeginInvoke(() => { if (!IsDisposed && Visible) _board.Focus(); });
        _optionsBtn.Click += (_, _) => { _picker.HidePicker(); _optionsMenu.Show(_optionsBtn, new Point(0, _optionsBtn.Height)); };

        _topBar.Controls.AddRange([_backBtn, _heading, _timerLabel, _pauseBtn, _themeBtn, _optionsBtn, _newSetupBtn]);
        _topBar.Layout += (_, _) => LayoutTopBar();

        // Icon toolbar wiring
        _actionBar.PencilClicked += () => TogglePencilRequested?.Invoke();
        _actionBar.EraseClicked += () => { _picker.HidePicker(); EraseRequested?.Invoke(); };
        _actionBar.UndoClicked += () => { _picker.HidePicker(); UndoRequested?.Invoke(); };
        _actionBar.RedoClicked += () => { _picker.HidePicker(); RedoRequested?.Invoke(); };
        _actionBar.HintClicked += () => { _picker.HidePicker(); HintRequested?.Invoke(); };
        _actionBar.RestartClicked += () => { _picker.HidePicker(); RestartRequested?.Invoke(); };

        // Board & floating picker wiring
        _board.CellSelected += _ => _digitRings.UpdateState(_game);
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
        _picker.VisibilityOrBoundsChanged += () => _stage.Invalidate();

        _digitRings.DigitClicked += digit =>
        {
            if (_game is null || _game.Paused || _game.Completed) return;
            _picker.HidePicker();
            if (_game.SelectedIndex >= 0 && !_game.IsGiven(_game.SelectedIndex))
                DigitEntered?.Invoke(digit, false);
            _board.Focus();
        };

        _stage.Picker = _picker;
        _stage.Board = _board;
        _stage.MouseDown += (_, _) => _picker.HidePicker();
        _stage.Controls.AddRange([_picker, _hud, _board, _actionBar, _digitRings, _notice]);
        _stage.Layout += (_, _) => LayoutStage();

        Controls.Add(_stage);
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
        Rectangle cellInStage = new(
            _board.Left + cellInBoard.Left,
            _board.Top + cellInBoard.Top,
            cellInBoard.Width,
            cellInBoard.Height);
        _picker.ShowForCell(_game, cellIndex, _game.PencilMode, cellInStage, _stage.ClientRectangle);
        _digitRings.UpdateState(_game);
    }

    internal void TriggerHint()
    {
        _picker.HidePicker();
        HintRequested?.Invoke();
    }

    internal void SelectBoardTheme(string themeId)
    {
        string normalized = SudokuVisualThemes.Normalize(themeId);
        if (_prefs.BoardTheme == normalized) return;
        _prefs = _prefs with { BoardTheme = normalized };
        ApplyBoardVisualTheme();
        PreferencesChanged?.Invoke(_prefs);
    }

    public void NotifyMoveFeedback(int cellIndex) => _board.NotifyMoveFeedback(cellIndex);

    private void OnBoardCellClicked(int cellIndex, MouseButtons button)
    {
        if (_game is null || _game.Paused || _game.Completed)
        {
            _picker.HidePicker();
            return;
        }
        if (_game.IsGiven(cellIndex))
        {
            _picker.HidePicker();
            return;
        }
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
        _prefs = prefs with { BoardTheme = SudokuVisualThemes.Normalize(prefs.BoardTheme) };
        _picker.HidePicker();
        _board.Game = game;
        _board.Preferences = _prefs;

        _syncingMenu = true;
        try
        {
            _miSame.Checked = _prefs.HighlightSameNumbers;
            _miConflicts.Checked = _prefs.HighlightConflicts;
            _miAutoNotes.Checked = _prefs.AutoClearNotes;
            _miTimer.Checked = _prefs.ShowTimer;
        }
        finally { _syncingMenu = false; }

        ApplyBoardVisualTheme();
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

        _heading.Text = _game.DailyDate is { } d
            ? $"Denní výzva · {d:d. M. yyyy}"
            : $"Sudoku · {SudokuEngine.DifficultyLabel(_game.Difficulty)}";
        _timerLabel.Visible = _prefs.ShowTimer;
        _timerLabel.Text = FormatTime(_game.ElapsedSeconds);

        _pauseBtn.Text = _game.Paused ? "Pokračovat" : "Pauza";
        _pauseBtn.Enabled = !_game.Completed;

        _hud.UpdateState(_game);
        _actionBar.UpdateState(_game);
        _digitRings.UpdateState(_game);

        if (_game.Paused || _game.Completed) _picker.HidePicker();
        else if (_picker.Visible) _picker.SyncState(_game, _game.PencilMode);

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
        ApplyBoardVisualTheme();
    }

    private void ApplyBoardVisualTheme()
    {
        ControlTokens t = ControlTokens.For(_dark);
        string boardTheme = SudokuVisualThemes.Normalize(_prefs.BoardTheme);
        SudokuVisualPalette pal = SudokuVisualThemes.Resolve(boardTheme, _dark);
        Color accent = pal.Accent;
        Color onAccent = pal.OnAccent;

        BackColor = pal.StageBottom;
        _topBar.BackColor = t.Panel;
        _heading.ForeColor = _timerLabel.ForeColor = t.Text;
        _notice.ForeColor = t.Error;

        _themeBtn.Text = $"Vzhled: {SudokuVisualThemes.LabelFor(boardTheme)} ▾";
        foreach (var (id, mi) in _themeItems)
            mi.Checked = id == boardTheme;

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
        StyleBtn(_themeBtn, false, t.Panel);
        StyleBtn(_optionsBtn, false, t.Panel);
        StyleBtn(_newSetupBtn, true, t.Panel);

        var renderer = new ToolStripProfessionalRenderer(new MenuColors(t, accent));
        foreach (ContextMenuStrip menu in new[] { _optionsMenu, _themeMenu })
        {
            menu.Renderer = renderer;
            menu.BackColor = t.Panel;
            menu.ForeColor = t.Text;
            foreach (ToolStripItem item in menu.Items) item.ForeColor = t.Text;
        }

        _stage.ApplyTheme(_dark, boardTheme);
        _hud.ApplyTheme(_dark, boardTheme);
        _board.Preferences = _prefs;
        _board.ApplyTheme(_dark);
        _picker.ApplyTheme(_dark, boardTheme);
        _actionBar.ApplyTheme(_dark, boardTheme);
        _digitRings.ApplyTheme(_dark, boardTheme);

        LayoutTopBar();
        Invalidate(true);
    }

    private void EmitPreferences()
    {
        if (_syncingMenu) return;
        _prefs = new ArcadePreferences(
            HighlightSameNumbers: _miSame.Checked,
            HighlightConflicts: _miConflicts.Checked,
            AutoClearNotes: _miAutoNotes.Checked,
            ShowTimer: _miTimer.Checked,
            BoardTheme: SudokuVisualThemes.Normalize(_prefs.BoardTheme));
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
        _topBar.Height = Px(Width < Px(780) ? 90 : 54);
        _picker.HidePicker();
    }

    private void LayoutTopBar()
    {
        int w = _topBar.ClientSize.Width;
        int pad = Px(14);
        int ctrlH = Px(34);
        bool twoRows = w < Px(780);
        int row1Y = twoRows ? Px(8) : (_topBar.Height - ctrlH) / 2;

        int backW = Px(74);
        _backBtn.SetBounds(pad, row1Y, backW, ctrlH);
        _heading.Location = new Point(_backBtn.Right + Px(12), row1Y + (ctrlH - _heading.PreferredHeight) / 2);

        int themeW = Math.Max(Px(122), TextRenderer.MeasureText(_themeBtn.Text, _themeBtn.Font).Width + Px(24));
        int optW = Px(94);
        int newW = Px(92);
        int pauseW = Px(84);

        if (!twoRows)
        {
            int right = w - pad;
            _newSetupBtn.SetBounds(right - newW, row1Y, newW, ctrlH); right -= newW + Px(8);
            _optionsBtn.SetBounds(right - optW, row1Y, optW, ctrlH); right -= optW + Px(8);
            _themeBtn.SetBounds(right - themeW, row1Y, themeW, ctrlH); right -= themeW + Px(8);
            _pauseBtn.SetBounds(right - pauseW, row1Y, pauseW, ctrlH); right -= pauseW + Px(12);

            if (_timerLabel.Visible)
            {
                int tw = Math.Max(Px(52), _timerLabel.PreferredWidth);
                _timerLabel.Location = new Point(right - tw, row1Y + (ctrlH - _timerLabel.PreferredHeight) / 2);
            }
        }
        else
        {
            int right = w - pad;
            _pauseBtn.SetBounds(right - pauseW, row1Y, pauseW, ctrlH); right -= pauseW + Px(10);
            if (_timerLabel.Visible)
            {
                int tw = Math.Max(Px(52), _timerLabel.PreferredWidth);
                _timerLabel.Location = new Point(right - tw, row1Y + (ctrlH - _timerLabel.PreferredHeight) / 2);
            }

            int row2Y = row1Y + ctrlH + Px(6);
            _themeBtn.SetBounds(pad, row2Y, themeW, ctrlH);
            _optionsBtn.SetBounds(_themeBtn.Right + Px(8), row2Y, optW, ctrlH);
            _newSetupBtn.SetBounds(_optionsBtn.Right + Px(8), row2Y, newW, ctrlH);
        }
    }

    private void LayoutStage()
    {
        int w = _stage.ClientSize.Width;
        int h = _stage.ClientSize.Height;
        int padX = Px(16), padY = Px(10);

        int hudH = Px(34);
        int actionH = Px(58);
        int ringsH = Px(50);
        bool showRings = h >= Px(470);
        int gaps = Px(4) + Px(4) + (showRings ? Px(6) : 0);

        int reservedH = hudH + actionH + (showRings ? ringsH : 0) + gaps + padY * 2;
        int maxBoardH = Math.Max(Px(270), h - reservedH);
        int maxBoardW = Math.Max(Px(270), w - padX * 2);
        int boardOuter = Math.Min(Math.Min(maxBoardH, maxBoardW), Px(600));

        // Actual visual bezel width inside SudokuBoardControl (subtracting shadow margin)
        int shadowPad = Px(14);
        int visualBoardW = Math.Max(Px(240), boardOuter - shadowPad * 2);
        int hudW = Math.Min(maxBoardW, Math.Max(visualBoardW, Px(420)));
        int barW = Math.Min(maxBoardW, Math.Max(visualBoardW, Px(490)));

        int totalH = hudH + Px(2) + boardOuter + Px(2) + actionH + (showRings ? Px(6) + ringsH : 0);
        int top = Math.Max(padY, (h - totalH) / 2);

        _hud.SetBounds((w - hudW) / 2, top, hudW, hudH);
        int boardTop = top + hudH + Px(2);
        _board.SetBounds((w - boardOuter) / 2, boardTop, boardOuter, boardOuter);

        int actionTop = boardTop + boardOuter + Px(2);
        _actionBar.SetBounds((w - barW) / 2, actionTop, barW, actionH);

        _digitRings.Visible = showRings;
        if (showRings)
            _digitRings.SetBounds((w - barW) / 2, actionTop + actionH + Px(6), barW, ringsH);

        if (_notice.Visible)
            _notice.SetBounds((w - barW) / 2, h - Px(26), barW, Px(22));

        _stage.Invalidate();
    }

    private static Bitmap CreateSwatchIcon(Color color)
    {
        var bmp = new Bitmap(14, 14);
        using Graphics g = Graphics.FromImage(bmp);
        g.SmoothingMode = SmoothingMode.AntiAlias;
        using var b = new SolidBrush(color);
        using var p = new Pen(Color.FromArgb(90, 0, 0, 0), 1f);
        g.FillEllipse(b, 1, 1, 11, 11);
        g.DrawEllipse(p, 1, 1, 11, 11);
        return bmp;
    }

    private static string FormatTime(int totalSeconds)
    {
        var ts = TimeSpan.FromSeconds(Math.Max(0, totalSeconds));
        return ts.TotalHours >= 1 ? ts.ToString(@"h\:mm\:ss") : ts.ToString(@"mm\:ss");
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing)
        {
            _optionsMenu.Dispose();
            foreach (var (_, mi) in _themeItems) mi.Image?.Dispose();
            _themeMenu.Dispose();
        }
        base.Dispose(disposing);
    }

    /// <summary>Ambient stage panel with smooth vertical backdrop gradient, centered radial glow behind the board and drop shadow beneath the floating picker.</summary>
    private sealed class GameStagePanel : Panel
    {
        private bool _dark = true;
        private string _boardTheme = SudokuVisualThemes.ObsidianId;

        [System.ComponentModel.DesignerSerializationVisibility(System.ComponentModel.DesignerSerializationVisibility.Hidden)]
        internal SudokuCellPicker? Picker { get; set; }
        [System.ComponentModel.DesignerSerializationVisibility(System.ComponentModel.DesignerSerializationVisibility.Hidden)]
        internal SudokuBoardControl? Board { get; set; }

        public GameStagePanel()
        {
            SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true);
        }

        public void ApplyTheme(bool dark, string boardTheme)
        {
            _dark = dark;
            _boardTheme = SudokuVisualThemes.Normalize(boardTheme);
            Invalidate();
        }

        protected override void OnPaintBackground(PaintEventArgs e)
        {
            Graphics g = e.Graphics;
            SudokuVisualPalette pal = SudokuVisualThemes.Resolve(_boardTheme, _dark);
            if (ClientSize.Width <= 1 || ClientSize.Height <= 1) return;

            // Smooth vertical stage backdrop
            using (var grad = new LinearGradientBrush(ClientRectangle, pal.StageTop, pal.StageBottom, 90f))
                g.FillRectangle(grad, ClientRectangle);

            // Soft radial ambient glow centered behind the board
            float cx = Board is { Width: > 40 } ? Board.Left + Board.Width / 2f : ClientSize.Width / 2f;
            float cy = Board is { Height: > 40 } ? Board.Top + Board.Height / 2f : ClientSize.Height / 2f;
            float radius = Math.Max(ClientSize.Width, ClientSize.Height) * 0.56f;
            RectangleF glowRect = new(cx - radius, cy - radius, radius * 2f, radius * 2f);
            using (var gp = new GraphicsPath())
            {
                gp.AddEllipse(glowRect);
                using var pgb = new PathGradientBrush(gp)
                {
                    CenterPoint = new PointF(cx, cy),
                    CenterColor = SudokuVisualThemes.Alpha(pal.StageGlow, pal.StageGlowAlpha),
                    SurroundColors = [Color.FromArgb(0, pal.StageGlow)]
                };
                g.FillPath(pgb, gp);
            }

            // Soft drop shadow beneath the floating cell picker when visible
            if (Picker is { Visible: true })
            {
                g.SmoothingMode = SmoothingMode.AntiAlias;
                SudokuVisualThemes.DrawSoftShadow(g, Picker.CardBoundsInParent, 12f * (DeviceDpi / 96f), pal.ShadowColor, DeviceDpi / 96f, layers: 6, offsetY: 5f);
            }
        }
    }

    /// <summary>Compact gaming HUD bar above the Sudoku board: difficulty/daily pill, mistakes/hints counters and gradient progress meter.</summary>
    private sealed class SudokuHudStrip : Control
    {
        private SudokuGame? _game;
        private bool _dark = true;
        private string _boardTheme = SudokuVisualThemes.ObsidianId;

        public SudokuHudStrip()
        {
            Name = "SudokuHudStrip";
            SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer |
                ControlStyles.ResizeRedraw | ControlStyles.SupportsTransparentBackColor, true);
            BackColor = Color.Transparent;
        }

        public void UpdateState(SudokuGame? game) { _game = game; Invalidate(); }
        public void ApplyTheme(bool dark, string boardTheme) { _dark = dark; _boardTheme = SudokuVisualThemes.Normalize(boardTheme); Invalidate(); }

        protected override void OnPaint(PaintEventArgs e)
        {
            if (_game is null) return;
            Graphics g = e.Graphics;
            SudokuVisualPalette pal = SudokuVisualThemes.Resolve(_boardTheme, _dark);
            float s = DeviceDpi / 96f;
            g.SmoothingMode = SmoothingMode.AntiAlias;
            g.TextRenderingHint = System.Drawing.Text.TextRenderingHint.ClearTypeGridFit;

            float h = Height;
            float pillH = Math.Min(h - 4f * s, 26f * s);
            float pillY = (h - pillH) / 2f;

            using var boldF = new Font("Segoe UI", 11.2f * s, FontStyle.Bold, GraphicsUnit.Pixel);
            using var subF = new Font("Segoe UI", 11f * s, FontStyle.Regular, GraphicsUnit.Pixel);
            using var vCenter = new StringFormat { Alignment = StringAlignment.Near, LineAlignment = StringAlignment.Center };
            using var center = new StringFormat { Alignment = StringAlignment.Center, LineAlignment = StringAlignment.Center };

            // Left: Difficulty / Daily badge pill
            string diffLabel = _game.DailyDate is not null ? "Denní výzva" : SudokuEngine.DifficultyLabel(_game.Difficulty);
            int dots = _game.Difficulty switch
            {
                SudokuDifficulty.Easy => 1,
                SudokuDifficulty.Medium => 2,
                SudokuDifficulty.Hard => 3,
                SudokuDifficulty.Expert => 4,
                _ => 2
            };
            float labelW = g.MeasureString(diffLabel, boldF).Width;
            float badgeContentW = _game.DailyDate is not null ? 15f * s + labelW : labelW + 40f * s;
            float badgeW = badgeContentW + 20f * s;
            RectangleF badgeRect = new(0f, pillY, badgeW, pillH);

            using (var bp = SudokuVisualThemes.Rounded(badgeRect, pillH / 2f))
            using (var bg = new SolidBrush(SudokuVisualThemes.Alpha(pal.Accent, pal.IsLightBoard ? 24 : 34)))
            using (var pen = new Pen(SudokuVisualThemes.Alpha(pal.Accent, pal.IsLightBoard ? 90 : 115), 1f * s))
            {
                g.FillPath(bg, bp);
                g.DrawPath(pen, bp);
            }

            float bx = 10f * s;
            if (_game.DailyDate is not null)
            {
                SudokuVisualThemes.DrawGameIcon(g, GameIconKind.Star, new RectangleF(bx, pillY + (pillH - 12f * s) / 2f, 12f * s, 12f * s), pal.Accent, s * 0.85f);
                bx += 15f * s;
                using var tb = new SolidBrush(pal.IsLightBoard ? pal.Accent : pal.AccentSoft);
                g.DrawString(diffLabel, boldF, tb, new RectangleF(bx, pillY, labelW + 4f, pillH), vCenter);
            }
            else
            {
                using var tb = new SolidBrush(pal.IsLightBoard ? pal.Accent : pal.AccentSoft);
                g.DrawString(diffLabel, boldF, tb, new RectangleF(bx, pillY, labelW + 4f, pillH), vCenter);
                float dotX = bx + labelW + 6f * s;
                float dotSz = 5.5f * s;
                float dotY = pillY + (pillH - dotSz) / 2f;
                for (int k = 0; k < 4; k++)
                {
                    using var db = new SolidBrush(k < dots ? pal.Accent : SudokuVisualThemes.Alpha(pal.SurfaceMuted, 95));
                    g.FillEllipse(db, dotX + k * (dotSz + 3f * s), dotY, dotSz, dotSz);
                }
            }

            // Middle-left: Mistakes & Hints compact counters (only if space permits)
            float statX = badgeRect.Right + 12f * s;
            int filled = _game.Values.Count(v => v > 0);
            string progText = $"{filled} / 81";
            float progTextW = g.MeasureString(progText, boldF).Width;
            float barW = Math.Clamp(Width * 0.24f, 68f * s, 130f * s);
            float rightZoneLeft = Width - (barW + progTextW + 14f * s);

            if (rightZoneLeft - statX > 130f * s)
            {
                bool hasErr = _game.Mistakes > 0;
                float dot = 6.5f * s;
                using (var db = new SolidBrush(hasErr ? pal.ErrorInk : pal.SuccessInk))
                    g.FillEllipse(db, statX, pillY + (pillH - dot) / 2f, dot, dot);
                string errText = $"Chyby: {_game.Mistakes}";
                float errW = g.MeasureString(errText, subF).Width;
                using (var eb = new SolidBrush(hasErr ? pal.ErrorInk : pal.SurfaceMuted))
                    g.DrawString(errText, subF, eb, new RectangleF(statX + dot + 5f * s, pillY, errW + 4f, pillH), vCenter);

                float hintX = statX + dot + 5f * s + errW + 12f * s;
                if (rightZoneLeft - hintX > 78f * s)
                {
                    string hintText = $"Nápovědy: {_game.HintsUsed}";
                    using var hb = new SolidBrush(pal.SurfaceMuted);
                    g.DrawString(hintText, subF, hb, new RectangleF(hintX, pillY, rightZoneLeft - hintX - 6f * s, pillH), vCenter);
                }
            }

            // Right: Gradient progress track + bold counter
            float trackH = 7f * s;
            RectangleF trackRect = new(rightZoneLeft, pillY + (pillH - trackH) / 2f, barW, trackH);
            using (var tp = SudokuVisualThemes.Rounded(trackRect, trackH / 2f))
            using (var tb = new SolidBrush(SudokuVisualThemes.Alpha(pal.SurfaceBorder, pal.IsLightBoard ? 130 : 120)))
                g.FillPath(tb, tp);

            float pct = Math.Clamp(filled / 81f, 0f, 1f);
            if (pct > 0f)
            {
                RectangleF fillRect = new(trackRect.X, trackRect.Y, Math.Max(trackH, trackRect.Width * pct), trackRect.Height);
                using var fp = SudokuVisualThemes.Rounded(fillRect, trackH / 2f);
                using var fb = new LinearGradientBrush(fillRect, pal.Accent, pal.AccentSoft, 0f);
                g.FillPath(fb, fp);
            }

            using (var pb = new SolidBrush(pal.SurfaceText))
                g.DrawString(progText, boldF, pb, new RectangleF(trackRect.Right + 8f * s, pillY, progTextW + 6f, pillH), center);
        }
    }

    /// <summary>Custom vector-icon game action toolbar (Pencil, Erase, Undo, Redo, Hint, Restart) with active glow & keyboard hints.</summary>
    private sealed class SudokuIconToolbar : Control
    {
        private readonly record struct ActionItem(string Name, string Label, string Tip, GameIconKind Icon);
        private static readonly ActionItem[] Items =
        [
            new("SudokuPencil", "Tužka", "Tužka – poznámky (N)", GameIconKind.Pencil),
            new("SudokuErase", "Smazat", "Smazat buňku (Delete)", GameIconKind.Erase),
            new("SudokuUndo", "Zpět", "Zpět (Ctrl+Z)", GameIconKind.Undo),
            new("SudokuRedo", "Znovu", "Znovu (Ctrl+Y)", GameIconKind.Redo),
            new("SudokuHint", "Nápověda", "Doplnit nápovědu (H)", GameIconKind.Hint),
            new("SudokuRestart", "Restart", "Začít mřížku znovu", GameIconKind.Restart)
        ];

        private readonly Rectangle[] _rects = new Rectangle[6];
        private readonly ToolTip _tooltip = new();
        private SudokuGame? _game;
        private bool _dark = true;
        private string _boardTheme = SudokuVisualThemes.ObsidianId;
        private int _hover = -1;
        private int _lastTipIndex = -1;

        public event Action? PencilClicked;
        public event Action? EraseClicked;
        public event Action? UndoClicked;
        public event Action? RedoClicked;
        public event Action? HintClicked;
        public event Action? RestartClicked;

        public SudokuIconToolbar()
        {
            Name = "SudokuActionBar";
            Cursor = Cursors.Hand;
            SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer |
                ControlStyles.ResizeRedraw | ControlStyles.SupportsTransparentBackColor, true);
            BackColor = Color.Transparent;
        }

        public void UpdateState(SudokuGame? game) { _game = game; Invalidate(); }
        public void ApplyTheme(bool dark, string boardTheme) { _dark = dark; _boardTheme = SudokuVisualThemes.Normalize(boardTheme); Invalidate(); }

        private bool IsEnabled(int index)
        {
            if (_game is null) return false;
            return index switch
            {
                0 => !_game.Completed && !_game.Paused,
                1 => !_game.Completed && !_game.Paused,
                2 => _game.CanUndo && !_game.Paused,
                3 => _game.CanRedo && !_game.Paused,
                4 => !_game.Completed && !_game.Paused,
                5 => !_game.Completed && !_game.Paused,
                _ => false
            };
        }

        protected override void OnResize(EventArgs e)
        {
            base.OnResize(e);
            float s = DeviceDpi / 96f;
            int padX = (int)Math.Round(10 * s), padY = (int)Math.Round(5 * s), gap = (int)Math.Round(6 * s);
            int availW = Math.Max(180, Width - padX * 2);
            int itemW = (availW - gap * (Items.Length - 1)) / Items.Length;
            int itemH = Math.Max(32, Height - padY * 2);
            int totalW = itemW * Items.Length + gap * (Items.Length - 1);
            int x0 = (Width - totalW) / 2;
            for (int i = 0; i < Items.Length; i++)
                _rects[i] = new Rectangle(x0 + i * (itemW + gap), padY, itemW, itemH);
        }

        private int HitTest(Point p)
        {
            for (int i = 0; i < _rects.Length; i++)
                if (_rects[i].Contains(p)) return i;
            return -1;
        }

        protected override void OnMouseMove(MouseEventArgs e)
        {
            base.OnMouseMove(e);
            int hit = HitTest(e.Location);
            if (hit != _hover)
            {
                _hover = hit;
                Cursor = hit >= 0 && IsEnabled(hit) ? Cursors.Hand : Cursors.Default;
                Invalidate();
            }
            if (hit != _lastTipIndex)
            {
                _lastTipIndex = hit;
                _tooltip.SetToolTip(this, hit >= 0 ? Items[hit].Tip : null);
            }
        }

        protected override void OnMouseLeave(EventArgs e)
        {
            base.OnMouseLeave(e);
            if (_hover != -1) { _hover = -1; Invalidate(); }
            _lastTipIndex = -1;
        }

        protected override void OnMouseDown(MouseEventArgs e)
        {
            base.OnMouseDown(e);
            if (e.Button != MouseButtons.Left) return;
            int hit = HitTest(e.Location);
            if (hit < 0 || !IsEnabled(hit)) return;
            switch (hit)
            {
                case 0: PencilClicked?.Invoke(); break;
                case 1: EraseClicked?.Invoke(); break;
                case 2: UndoClicked?.Invoke(); break;
                case 3: RedoClicked?.Invoke(); break;
                case 4: HintClicked?.Invoke(); break;
                case 5: RestartClicked?.Invoke(); break;
            }
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            Graphics g = e.Graphics;
            SudokuVisualPalette pal = SudokuVisualThemes.Resolve(_boardTheme, _dark);
            float s = DeviceDpi / 96f;
            g.SmoothingMode = SmoothingMode.AntiAlias;
            g.TextRenderingHint = System.Drawing.Text.TextRenderingHint.ClearTypeGridFit;

            // Elevated container dock pill
            RectangleF dock = new(1f, 1f, Width - 2f, Height - 3f);
            using (var dp = SudokuVisualThemes.Rounded(dock, 14f * s))
            using (var bg = new LinearGradientBrush(dock, pal.SurfaceTop, pal.SurfaceBottom, 90f))
            using (var border = new Pen(pal.SurfaceBorder, 1f * s))
            {
                g.FillPath(bg, dp);
                g.DrawPath(border, dp);
            }

            using var labelF = new Font("Segoe UI", 10.5f * s, FontStyle.Bold, GraphicsUnit.Pixel);
            using var badgeF = new Font("Segoe UI", 8.2f * s, FontStyle.Bold, GraphicsUnit.Pixel);
            using var center = new StringFormat { Alignment = StringAlignment.Center, LineAlignment = StringAlignment.Center };

            for (int i = 0; i < Items.Length; i++)
            {
                Rectangle r = _rects[i];
                bool enabled = IsEnabled(i);
                bool active = i == 0 && _game?.PencilMode == true;
                bool hover = i == _hover && enabled;

                if (active)
                {
                    using var p = SudokuVisualThemes.Rounded(r, 10f * s);
                    using var bg = new LinearGradientBrush(r, pal.AccentSoft, pal.Accent, 90f);
                    g.FillPath(bg, p);
                }
                else if (hover)
                {
                    using var p = SudokuVisualThemes.Rounded(r, 10f * s);
                    using var bg = new SolidBrush(SudokuVisualThemes.Alpha(pal.Accent, pal.IsLightBoard ? 24 : 32));
                    using var pen = new Pen(SudokuVisualThemes.Alpha(pal.Accent, 95), 1f * s);
                    g.FillPath(bg, p);
                    g.DrawPath(pen, p);
                }

                Color iconColor = active
                    ? pal.OnAccent
                    : !enabled
                        ? SudokuVisualThemes.Alpha(pal.SurfaceMuted, 95)
                        : hover ? pal.Accent : pal.SurfaceText;
                Color textColor = active
                    ? pal.OnAccent
                    : !enabled
                        ? SudokuVisualThemes.Alpha(pal.SurfaceMuted, 95)
                        : hover ? pal.Accent : pal.SurfaceMuted;

                float iconSz = 19f * s;
                RectangleF iconBox = new(r.Left + (r.Width - iconSz) / 2f, r.Top + 6f * s, iconSz, iconSz);
                SudokuVisualThemes.DrawGameIcon(g, Items[i].Icon, iconBox, iconColor, s);

                RectangleF textRect = new(r.Left, r.Bottom - 18f * s, r.Width, 16f * s);
                using (var tb = new SolidBrush(textColor))
                    g.DrawString(Items[i].Label, labelF, tb, textRect, center);

                // Small "ZAP" status pill on Pencil when active
                if (active)
                {
                    RectangleF onPill = new(r.Right - 27f * s, r.Top + 3f * s, 23f * s, 12f * s);
                    using var op = SudokuVisualThemes.Rounded(onPill, 6f * s);
                    using var ob = new SolidBrush(SudokuVisualThemes.Alpha(pal.OnAccent, 38));
                    using var ot = new SolidBrush(pal.OnAccent);
                    g.FillPath(ob, op);
                    g.DrawString("ZAP", badgeF, ot, onPill, center);
                }
            }
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing) _tooltip.Dispose();
            base.Dispose(disposing);
        }
    }

    /// <summary>Circular 1–9 game digit tokens with radial progress arc showing remaining count.</summary>
    private sealed class SudokuDigitRings : Control
    {
        private SudokuGame? _game;
        private bool _dark = true;
        private string _boardTheme = SudokuVisualThemes.ObsidianId;
        private int _hoverDigit;
        private readonly RectangleF[] _circles = new RectangleF[9];

        public event Action<int>? DigitClicked;

        public SudokuDigitRings()
        {
            Name = "SudokuRemainingStrip";
            Cursor = Cursors.Hand;
            SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer |
                ControlStyles.ResizeRedraw | ControlStyles.SupportsTransparentBackColor, true);
            BackColor = Color.Transparent;
        }

        public void UpdateState(SudokuGame? game) { _game = game; Invalidate(); }
        public void ApplyTheme(bool dark, string boardTheme) { _dark = dark; _boardTheme = SudokuVisualThemes.Normalize(boardTheme); Invalidate(); }

        private void ComputeCircles()
        {
            float s = DeviceDpi / 96f;
            float gap = 8f * s;
            float maxDia = Math.Min(Height - 4f * s, (Width - gap * 8f) / 9f);
            float dia = Math.Clamp(maxDia, 30f * s, 44f * s);
            float totalW = dia * 9f + gap * 8f;
            float x0 = (Width - totalW) / 2f;
            float y0 = (Height - dia) / 2f;
            for (int i = 0; i < 9; i++)
                _circles[i] = new RectangleF(x0 + i * (dia + gap), y0, dia, dia);
        }

        protected override void OnResize(EventArgs e)
        {
            base.OnResize(e);
            ComputeCircles();
        }

        private int HitTest(Point p)
        {
            for (int i = 0; i < 9; i++)
                if (_circles[i].Contains(p)) return i + 1;
            return 0;
        }

        protected override void OnMouseMove(MouseEventArgs e)
        {
            base.OnMouseMove(e);
            int d = HitTest(e.Location);
            if (d != _hoverDigit) { _hoverDigit = d; Invalidate(); }
        }

        protected override void OnMouseLeave(EventArgs e)
        {
            base.OnMouseLeave(e);
            if (_hoverDigit != 0) { _hoverDigit = 0; Invalidate(); }
        }

        protected override void OnMouseDown(MouseEventArgs e)
        {
            base.OnMouseDown(e);
            if (e.Button != MouseButtons.Left) return;
            int d = HitTest(e.Location);
            if (d is >= 1 and <= 9) DigitClicked?.Invoke(d);
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            ComputeCircles();
            Graphics g = e.Graphics;
            SudokuVisualPalette pal = SudokuVisualThemes.Resolve(_boardTheme, _dark);
            float s = DeviceDpi / 96f;
            g.SmoothingMode = SmoothingMode.AntiAlias;
            g.TextRenderingHint = System.Drawing.Text.TextRenderingHint.ClearTypeGridFit;

            int selectedDigit = _game is { SelectedIndex: >= 0 } ? _game.Values[_game.SelectedIndex] : 0;

            using var numF = new Font("Segoe UI", 15f * s, FontStyle.Bold, GraphicsUnit.Pixel);
            using var subF = new Font("Segoe UI", 8.8f * s, FontStyle.Bold, GraphicsUnit.Pixel);
            using var center = new StringFormat { Alignment = StringAlignment.Center, LineAlignment = StringAlignment.Center };

            for (int d = 1; d <= 9; d++)
            {
                RectangleF c = _circles[d - 1];
                int rem = _game?.RemainingCount(d) ?? 9;
                int placed = 9 - rem;
                bool done = rem == 0;
                bool hover = _hoverDigit == d;
                bool isSelDigit = selectedDigit == d && d > 0;

                // Circle body
                Color topC = isSelDigit
                    ? SudokuVisualThemes.Blend(pal.SurfaceTop, pal.Accent, pal.IsLightBoard ? 22 : 38)
                    : hover
                        ? SudokuVisualThemes.Blend(pal.SurfaceTop, pal.Accent, 18)
                        : pal.SurfaceTop;
                Color botC = isSelDigit
                    ? SudokuVisualThemes.Blend(pal.SurfaceBottom, pal.Accent, pal.IsLightBoard ? 28 : 30)
                    : pal.SurfaceBottom;

                using (var bg = new LinearGradientBrush(c, topC, botC, 90f))
                    g.FillEllipse(bg, c);

                // Background ring track
                float stroke = 2.4f * s;
                RectangleF ringRect = new(c.X + stroke / 2f, c.Y + stroke / 2f, c.Width - stroke, c.Height - stroke);
                using (var trackPen = new Pen(SudokuVisualThemes.Alpha(pal.SurfaceBorder, done ? 80 : 140), stroke))
                    g.DrawEllipse(trackPen, ringRect);

                // Progress arc (clockwise from 12 o'clock)
                if (placed > 0)
                {
                    float sweep = placed / 9f * 360f;
                    Color arcColor = done ? pal.SuccessInk : (isSelDigit || hover ? pal.AccentSoft : pal.Accent);
                    using var arcPen = new Pen(arcColor, stroke) { StartCap = LineCap.Round, EndCap = LineCap.Round };
                    g.DrawArc(arcPen, ringRect, -90f, sweep);
                }

                // Digit + remaining count or checkmark
                Color numColor = done
                    ? SudokuVisualThemes.Alpha(pal.SurfaceMuted, 130)
                    : isSelDigit ? (pal.IsLightBoard ? pal.Accent : pal.AccentSoft) : pal.SurfaceText;
                Color subColor = done ? pal.SuccessInk : pal.SurfaceMuted;

                RectangleF numArea = new(c.X, c.Y + 3f * s, c.Width, c.Height * 0.56f);
                RectangleF subArea = new(c.X, c.Y + c.Height * 0.58f, c.Width, c.Height * 0.34f);

                using (var nb = new SolidBrush(numColor))
                    g.DrawString(d.ToString(), numF, nb, numArea, center);
                using (var sb = new SolidBrush(subColor))
                    g.DrawString(done ? "✓" : rem.ToString(), subF, sb, subArea, center);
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
        public override Color MenuItemSelected => Color.FromArgb(40, accent);
        public override Color MenuItemSelectedGradientBegin => Color.FromArgb(40, accent);
        public override Color MenuItemSelectedGradientEnd => Color.FromArgb(40, accent);
        public override Color CheckBackground => Color.FromArgb(55, accent);
        public override Color CheckSelectedBackground => Color.FromArgb(80, accent);
    }
}
