using RadimHub.Controls;
using RadimHub.Modules.Arcade.Data;
using RadimHub.Modules.Arcade.Sudoku;
using RadimHub.VisualIdentity;

namespace RadimHub.Modules.Arcade.UI;

/// <summary>
/// Main workspace of the Arcade module: left game selector sidebar + Sudoku arena with board,
/// 3×3 number pad, pencil notes, Undo/Redo, hints, timer, daily challenge and stats.
/// </summary>
public sealed class ArcadeWorkspace : UserControl
{
    private readonly ArcadeStore _store;
    private readonly TimeProvider _time;
    private readonly TableLayoutPanel _root = new() { Dock = DockStyle.Fill, ColumnCount = 2, RowCount = 1, Margin = Padding.Empty };
    private readonly Panel _sidebar = new() { Name = "ArcadeSidebar", Dock = DockStyle.Fill, Padding = new(14, 14, 14, 14) };
    private readonly Panel _main = new() { Name = "ArcadeMain", Dock = DockStyle.Fill };

    // Sidebar controls
    private readonly Label _sideTitle = new() { Name = "ArcadeTitle", Text = "Arcade", AutoSize = true, UseMnemonic = false };
    private readonly Label _sideSub = new() { Text = "Minihry RadimNexusu", AutoSize = true, UseMnemonic = false };
    private readonly FluentButton _gameSudoku = new() { Name = "ArcadeGameSudoku", Text = "Sudoku", Primary = true };
    private readonly Label _dailyBadge = new() { Name = "ArcadeDailyBadge", AutoSize = false, UseMnemonic = false };
    private readonly Panel _statsCard = new() { Name = "ArcadeStatsCard" };
    private readonly Label _statsHeading = new() { Text = "Statistiky Sudoku", AutoSize = true, UseMnemonic = false };
    private readonly Label _statsBody = new() { Name = "ArcadeStatsBody", AutoSize = false, UseMnemonic = false };
    private readonly Label _upcoming = new() { Name = "ArcadeUpcoming", AutoSize = false, UseMnemonic = false,
        Text = "Další minihry (Hledání min, 2048, Pexeso…) jsou připravené pro budoucí verze." };

    // Top bar controls
    private readonly Panel _topBar = new() { Name = "SudokuTopBar", Dock = DockStyle.Top };
    private readonly Label _gameHeading = new() { Name = "SudokuHeading", AutoSize = true, UseMnemonic = false };
    private readonly Label _timerLabel = new() { Name = "SudokuTimer", AutoSize = true, UseMnemonic = false };
    private readonly Label _metaLabel = new() { Name = "SudokuMeta", AutoSize = true, UseMnemonic = false };
    private readonly FluentButton _pauseBtn = new() { Name = "SudokuPause", Text = "Pauza", AccessibleName = "Pozastavit nebo pokračovat" };
    private readonly FluentComboBox _difficultyBox = new() { Name = "SudokuDifficulty", AccessibleName = "Obtížnost Sudoku", DropDownStyle = ComboBoxStyle.DropDownList };
    private readonly FluentButton _newGameBtn = new() { Name = "SudokuNewGame", Text = "Nová hra", Primary = true };
    private readonly FluentButton _dailyBtn = new() { Name = "SudokuDaily", Text = "Denní výzva" };

    // Arena: board + right controls
    private readonly Panel _arena = new() { Name = "SudokuArena", Dock = DockStyle.Fill };
    private readonly SudokuBoardControl _board = new();
    private readonly Panel _controlsPanel = new() { Name = "SudokuControlsPanel" };
    private readonly FluentButton[] _numButtons = new FluentButton[9];
    private readonly FluentButton _pencilBtn = new() { Name = "SudokuPencil", Text = "Tužka (N)" };
    private readonly FluentButton _eraseBtn = new() { Name = "SudokuErase", Text = "Smazat" };
    private readonly FluentButton _undoBtn = new() { Name = "SudokuUndo", Text = "Zpět" };
    private readonly FluentButton _redoBtn = new() { Name = "SudokuRedo", Text = "Znovu" };
    private readonly FluentButton _hintBtn = new() { Name = "SudokuHint", Text = "Nápověda" };
    private readonly FluentButton _restartBtn = new() { Name = "SudokuRestart", Text = "Restart" };
    private readonly FluentCheckBox _chkSame = new() { Name = "SudokuOptSame", Text = "Zvýraznit stejná čísla", AutoSize = true };
    private readonly FluentCheckBox _chkConflicts = new() { Name = "SudokuOptConflicts", Text = "Zvýraznit konflikty", AutoSize = true };
    private readonly FluentCheckBox _chkAutoNotes = new() { Name = "SudokuOptAutoNotes", Text = "Čistit poznámky automaticky", AutoSize = true };
    private readonly Label _statusNotice = new() { Name = "ArcadeNotice", AutoSize = false, Visible = false, UseMnemonic = false };

    private readonly System.Windows.Forms.Timer _clock = new() { Interval = 1000 };
    private ArcadeDocument _doc = ArcadeDocument.Empty;
    private SudokuGame _game = null!;
    private bool _dark = true;
    private bool _canSave = true;
    private bool _frozen;
    private bool _syncing;
    private bool _winRecordedForCurrentGame;

    public SudokuGame CurrentGame => _game;
    public SudokuBoardControl Board => _board;
    public ArcadeDocument Document => _doc;

    public ArcadeWorkspace(ArcadeStore store, TimeProvider? time = null)
    {
        _store = store;
        _time = time ?? TimeProvider.System;
        Name = "ArcadeWorkspace";
        MinimumSize = new Size(760, 520);
        AutoScaleDimensions = new SizeF(96, 96);
        AutoScaleMode = AutoScaleMode.Dpi;

        _root.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 224));
        _root.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        _root.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
        _root.Controls.Add(_sidebar, 0, 0);
        _root.Controls.Add(_main, 1, 0);
        Controls.Add(_root);

        BuildSidebar();
        BuildMainArea();
        WireEvents();
        LoadInitialState();
        ApplyTheme(dark: true);
    }

    private DateOnly Today => DateOnly.FromDateTime(_time.GetLocalNow().DateTime);

    private void BuildSidebar()
    {
        _sideTitle.Font = new Font("Segoe UI", 16f, FontStyle.Bold);
        _sideSub.Font = new Font("Segoe UI", 9.2f);
        _dailyBadge.Font = new Font("Segoe UI", 8.8f, FontStyle.Bold);
        _statsHeading.Font = new Font("Segoe UI", 9.5f, FontStyle.Bold);
        _statsBody.Font = new Font("Segoe UI", 9f);
        _upcoming.Font = new Font("Segoe UI", 8.6f);

        _statsCard.Controls.AddRange([_statsHeading, _statsBody]);
        _sidebar.Controls.AddRange([_sideTitle, _sideSub, _gameSudoku, _dailyBadge, _statsCard, _upcoming]);
        _sidebar.Layout += (_, _) => LayoutSidebar();
    }

    private void BuildMainArea()
    {
        _gameHeading.Font = new Font("Segoe UI", 13f, FontStyle.Bold);
        _timerLabel.Font = new Font("Segoe UI", 13f, FontStyle.Bold);
        _metaLabel.Font = new Font("Segoe UI", 9.5f);

        _difficultyBox.Items.AddRange(["Lehká", "Střední", "Těžká", "Expert"]);
        _difficultyBox.SelectedIndex = 1;

        _topBar.Controls.AddRange([_gameHeading, _timerLabel, _pauseBtn, _metaLabel, _difficultyBox, _newGameBtn, _dailyBtn]);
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
            btn.Click += (_, _) => EnterDigit(digit, forceNote: false);
            _numButtons[i] = btn;
            _controlsPanel.Controls.Add(btn);
        }

        _controlsPanel.Controls.AddRange([_pencilBtn, _eraseBtn, _undoBtn, _redoBtn, _hintBtn, _restartBtn,
            _chkSame, _chkConflicts, _chkAutoNotes, _statusNotice]);
        _controlsPanel.Layout += (_, _) => LayoutControlsPanel();

        _arena.Controls.AddRange([_board, _controlsPanel]);
        _arena.Layout += (_, _) => LayoutArena();

        _main.Controls.Add(_arena);
        _main.Controls.Add(_topBar);
    }

    private void WireEvents()
    {
        _gameSudoku.Click += (_, _) => _board.Focus();
        _newGameBtn.Click += (_, _) => StartNewGame((SudokuDifficulty)Math.Max(0, _difficultyBox.SelectedIndex));
        _dailyBtn.Click += (_, _) => StartDailyChallenge();
        _pauseBtn.Click += (_, _) => TogglePause();
        _pencilBtn.Click += (_, _) => TogglePencil();
        _eraseBtn.Click += (_, _) => EraseSelected();
        _undoBtn.Click += (_, _) => RunUndo();
        _redoBtn.Click += (_, _) => RunRedo();
        _hintBtn.Click += (_, _) => UseHint();
        _restartBtn.Click += (_, _) => RestartCurrentGame();

        _chkSame.CheckedChanged += (_, _) => OnPreferencesChanged();
        _chkConflicts.CheckedChanged += (_, _) => OnPreferencesChanged();
        _chkAutoNotes.CheckedChanged += (_, _) => OnPreferencesChanged();

        _board.DigitEntered += EnterDigit;
        _board.ClearRequested += EraseSelected;
        _board.TogglePencilRequested += TogglePencil;
        _board.UndoRequested += RunUndo;
        _board.RedoRequested += RunRedo;
        _board.HintRequested += UseHint;
        _board.PauseToggleRequested += TogglePause;

        _clock.Tick += (_, _) => OnTimerTick();
        VisibleChanged += (_, _) =>
        {
            if (IsDisposed) return;
            if (!Visible)
            {
                _clock.Stop();
                SaveProgress();
            }
            else if (!_game.Completed && !_game.Paused && !_frozen)
            {
                _clock.Start();
            }
        };
    }

    private void LoadInitialState()
    {
        var (doc, error, canSave) = _store.Load();
        _doc = doc;
        _canSave = canSave;
        if (error is not null) ShowNotice(error);

        _syncing = true;
        try
        {
            _chkSame.Checked = _doc.Preferences.HighlightSameNumbers;
            _chkConflicts.Checked = _doc.Preferences.HighlightConflicts;
            _chkAutoNotes.Checked = _doc.Preferences.AutoClearNotes;
        }
        finally { _syncing = false; }
        _board.Preferences = _doc.Preferences;

        if (_doc.ActiveSudoku is { } saved)
        {
            _game = new SudokuGame(saved);
            _winRecordedForCurrentGame = _game.Completed;
            _difficultyBox.SelectedIndex = (int)_game.Difficulty;
        }
        else
        {
            _game = new SudokuGame(SudokuEngine.Generate(SudokuDifficulty.Medium));
            _winRecordedForCurrentGame = false;
            _difficultyBox.SelectedIndex = (int)SudokuDifficulty.Medium;
        }

        _board.Game = _game;
        RefreshAllUi();
        if (!_game.Completed) _clock.Start();
    }

    public void StartNewGame(SudokuDifficulty difficulty, int? seed = null)
    {
        if (_frozen) return;
        _game = new SudokuGame(SudokuEngine.Generate(difficulty, seed));
        _winRecordedForCurrentGame = false;
        _difficultyBox.SelectedIndex = (int)difficulty;
        _board.Game = _game;
        RefreshAllUi();
        SaveProgress();
        _clock.Start();
        _board.Focus();
    }

    public void StartDailyChallenge()
    {
        if (_frozen) return;
        DateOnly today = Today;
        _game = new SudokuGame(SudokuEngine.GenerateDaily(today));
        _winRecordedForCurrentGame = false;
        _difficultyBox.SelectedIndex = (int)SudokuDifficulty.Medium;
        _board.Game = _game;
        RefreshAllUi();
        SaveProgress();
        _clock.Start();
        _board.Focus();
    }

    private void EnterDigit(int digit, bool forceNote)
    {
        if (_frozen || _game.SelectedIndex < 0) return;
        if (_game.InputDigit(_game.SelectedIndex, digit, _doc.Preferences.AutoClearNotes, forceNote))
        {
            HandleBoardChanged();
        }
    }

    private void EraseSelected()
    {
        if (_frozen || _game.SelectedIndex < 0) return;
        if (_game.ClearCell(_game.SelectedIndex))
            HandleBoardChanged();
    }

    private void TogglePencil()
    {
        if (_frozen) return;
        _game.PencilMode = !_game.PencilMode;
        RefreshActionButtons();
        _board.Focus();
    }

    private void RunUndo()
    {
        if (_frozen) return;
        if (_game.Undo()) HandleBoardChanged();
    }

    private void RunRedo()
    {
        if (_frozen) return;
        if (_game.Redo()) HandleBoardChanged();
    }

    private void UseHint()
    {
        if (_frozen) return;
        if (_game.ApplyHint(_doc.Preferences.AutoClearNotes))
            HandleBoardChanged();
    }

    private void RestartCurrentGame()
    {
        if (_frozen) return;
        if (_game.Restart())
            HandleBoardChanged();
    }

    private void TogglePause()
    {
        if (_game.Completed) return;
        _game.Paused = !_game.Paused;
        if (_game.Paused) _clock.Stop();
        else if (Visible && !_frozen) _clock.Start();
        _board.Invalidate();
        RefreshActionButtons();
    }

    private void OnTimerTick()
    {
        if (!Visible || _game.Completed || _game.Paused || _frozen) return;
        if (FindForm() is { WindowState: FormWindowState.Minimized }) return;
        _game.ElapsedSeconds++;
        _timerLabel.Text = FormatTime(_game.ElapsedSeconds);
    }

    private void OnPreferencesChanged()
    {
        if (_syncing || _frozen) return;
        ArcadePreferences prefs = _doc.Preferences with
        {
            HighlightSameNumbers = _chkSame.Checked,
            HighlightConflicts = _chkConflicts.Checked,
            AutoClearNotes = _chkAutoNotes.Checked
        };
        _doc = _doc with { Preferences = prefs };
        _board.Preferences = prefs;
        SaveProgress();
    }

    private void HandleBoardChanged()
    {
        if (_game.Completed && !_winRecordedForCurrentGame)
        {
            _winRecordedForCurrentGame = true;
            _clock.Stop();
            _doc = _doc with
            {
                SudokuStats = _doc.SudokuStats.RecordWin(_game.Difficulty, _game.ElapsedSeconds, _game.DailyDate),
                ActiveSudoku = null
            };
        }
        RefreshAllUi();
        SaveProgress();
    }

    public bool SaveProgress()
    {
        if (!_canSave || _frozen) return false;
        ArcadeDocument next = _doc with { ActiveSudoku = _game.Completed ? null : _game.ToSaved() };
        if (_store.Save(next, out string? error))
        {
            _doc = next;
            HideNotice();
            return true;
        }
        if (error is not null) ShowNotice(error);
        return false;
    }

    public void SetFrozen(bool frozen)
    {
        _frozen = frozen;
        if (frozen) _clock.Stop();
        else if (Visible && !_game.Completed && !_game.Paused) _clock.Start();
        Enabled = !frozen;
    }

    private void ShowNotice(string text)
    {
        _statusNotice.Text = text;
        _statusNotice.Visible = true;
    }

    private void HideNotice()
    {
        _statusNotice.Text = "";
        _statusNotice.Visible = false;
    }

    private void RefreshAllUi()
    {
        string modeTitle = _game.DailyDate is { } d
            ? $"Sudoku · Denní výzva ({d:d. M. yyyy})"
            : $"Sudoku · {SudokuEngine.DifficultyLabel(_game.Difficulty)}";
        _gameHeading.Text = modeTitle;
        _timerLabel.Text = FormatTime(_game.ElapsedSeconds);
        _metaLabel.Text = $"Chyby: {_game.Mistakes}   ·   Nápovědy: {_game.HintsUsed}";

        bool dailyDone = _doc.SudokuStats.CompletedDailies.Contains(Today);
        _dailyBadge.Text = dailyDone ? "✓ Dnešní výzva splněna" : "★ Dnešní výzva připravena";

        DifficultyStats diffStats = _doc.SudokuStats.For(_game.Difficulty);
        int streak = _doc.SudokuStats.CurrentDailyStreak(Today);
        string bestText = diffStats.BestSeconds is { } b ? FormatTime(b) : "–";
        _statsBody.Text =
            $"Vyhráno celkem: {_doc.SudokuStats.TotalWon}\n" +
            $"Denní série: {streak} {(streak == 1 ? "den" : streak is >= 2 and <= 4 ? "dny" : "dní")}\n" +
            $"Obtížnost {SudokuEngine.DifficultyLabel(_game.Difficulty)}:\n" +
            $"  Výhry: {diffStats.Won}  ·  Nejlepší: {bestText}";

        RefreshActionButtons();
        _board.Invalidate();
    }

    private void RefreshActionButtons()
    {
        ControlTokens tokens = ControlTokens.For(_dark);
        Color accent = ModuleIdentity.For(ArcadeModule.Id).AccentFor(_dark);
        Color onAccent = _dark ? ControlTokens.Dark.Canvas : Color.White;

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
    }

    public void ApplyTheme(bool dark)
    {
        _dark = dark;
        ControlTokens tokens = ControlTokens.For(dark);
        ModuleIdentity identity = ModuleIdentity.For(ArcadeModule.Id);
        Color accent = identity.AccentFor(dark);
        Color accentInk = identity.Ink(dark);
        Color onAccent = dark ? ControlTokens.Dark.Canvas : Color.White;

        BackColor = _root.BackColor = _main.BackColor = _arena.BackColor = _controlsPanel.BackColor = tokens.Canvas;
        _sidebar.BackColor = _topBar.BackColor = tokens.Panel;
        _statsCard.BackColor = tokens.Raised;

        _sideTitle.ForeColor = _gameHeading.ForeColor = _timerLabel.ForeColor = _statsHeading.ForeColor = tokens.Text;
        _sideSub.ForeColor = _metaLabel.ForeColor = _statsBody.ForeColor = _upcoming.ForeColor = tokens.Muted;
        _dailyBadge.ForeColor = accentInk;
        _statusNotice.ForeColor = tokens.Error;

        void StyleButton(FluentButton b, bool primary, Color bg)
        {
            b.Primary = primary;
            b.Accent = accent;
            b.BackColor = bg;
            b.ForeColor = primary ? onAccent : tokens.Text;
            b.Invalidate();
        }

        StyleButton(_gameSudoku, primary: true, tokens.Panel);
        StyleButton(_newGameBtn, primary: true, tokens.Panel);
        StyleButton(_dailyBtn, primary: false, tokens.Panel);
        StyleButton(_pauseBtn, primary: false, tokens.Panel);

        foreach (FluentButton b in _numButtons) StyleButton(b, primary: false, tokens.Canvas);
        StyleButton(_pencilBtn, primary: _game?.PencilMode == true, tokens.Canvas);
        foreach (FluentButton b in new[] { _eraseBtn, _undoBtn, _redoBtn, _hintBtn, _restartBtn })
            StyleButton(b, primary: false, tokens.Canvas);

        _difficultyBox.BackColor = tokens.Raised;
        _difficultyBox.ForeColor = tokens.Text;
        _difficultyBox.Accent = accent;

        foreach (FluentCheckBox cb in new[] { _chkSame, _chkConflicts, _chkAutoNotes })
        {
            cb.BackColor = tokens.Canvas;
            cb.ForeColor = tokens.Text;
            cb.Accent = accent;
        }

        _board.ApplyTheme(dark);
        if (_game is not null) RefreshActionButtons();
        Invalidate(true);
    }

    private float S => DeviceDpi / 96f;
    private int Px(float v) => (int)Math.Round(v * S);

    protected override void OnSizeChanged(EventArgs e)
    {
        base.OnSizeChanged(e);
        int sideW = Px(Width < Px(940) ? 188 : 224);
        if (_root.ColumnStyles.Count > 0 && Math.Abs(_root.ColumnStyles[0].Width - sideW) > 0.5f)
            _root.ColumnStyles[0].Width = sideW;
        _topBar.Height = Px(Width < Px(960) ? 92 : 56);
    }

    private void LayoutSidebar()
    {
        int pad = Px(14), w = Math.Max(100, _sidebar.ClientSize.Width - pad * 2);
        int y = pad;
        _sideTitle.Location = new Point(pad, y);
        y += _sideTitle.PreferredHeight + Px(2);
        _sideSub.Location = new Point(pad, y);
        y += _sideSub.PreferredHeight + Px(18);

        _gameSudoku.SetBounds(pad, y, w, Px(38));
        y += Px(44);
        _dailyBadge.SetBounds(pad, y, w, Px(24));
        y += Px(34);

        int cardH = Px(112);
        _statsCard.SetBounds(pad, y, w, cardH);
        _statsHeading.Location = new Point(Px(10), Px(10));
        _statsBody.SetBounds(Px(10), Px(32), Math.Max(60, w - Px(20)), cardH - Px(40));

        int upH = Px(52);
        _upcoming.SetBounds(pad, Math.Max(y + cardH + Px(14), _sidebar.ClientSize.Height - pad - upH), w, upH);
    }

    private void LayoutTopBar()
    {
        int w = _topBar.ClientSize.Width;
        int pad = Px(16);
        int ctrlH = Px(34);
        bool twoRows = w < Px(760);
        int row1Y = twoRows ? Px(10) : (_topBar.Height - ctrlH) / 2;

        _gameHeading.Location = new Point(pad, row1Y + (ctrlH - _gameHeading.PreferredHeight) / 2);

        if (!twoRows)
        {
            int right = w - pad;
            int dailyW = Px(112), newW = Px(94), diffW = Px(104), pauseW = Px(86);
            _dailyBtn.SetBounds(right - dailyW, row1Y, dailyW, ctrlH); right -= dailyW + Px(8);
            _newGameBtn.SetBounds(right - newW, row1Y, newW, ctrlH); right -= newW + Px(8);
            _difficultyBox.SetBounds(right - diffW, row1Y, diffW, ctrlH); right -= diffW + Px(14);
            _pauseBtn.SetBounds(right - pauseW, row1Y, pauseW, ctrlH); right -= pauseW + Px(10);
            int timerW = Math.Max(Px(54), _timerLabel.PreferredWidth);
            _timerLabel.Location = new Point(right - timerW, row1Y + (ctrlH - _timerLabel.PreferredHeight) / 2);
            _metaLabel.Visible = right - timerW - _gameHeading.Right > Px(160);
            if (_metaLabel.Visible)
                _metaLabel.Location = new Point(_gameHeading.Right + Px(18), row1Y + (ctrlH - _metaLabel.PreferredHeight) / 2);
        }
        else
        {
            int timerW = Math.Max(Px(54), _timerLabel.PreferredWidth);
            int pauseW = Px(82);
            _pauseBtn.SetBounds(w - pad - pauseW, row1Y, pauseW, ctrlH);
            _timerLabel.Location = new Point(_pauseBtn.Left - Px(8) - timerW, row1Y + (ctrlH - _timerLabel.PreferredHeight) / 2);
            _metaLabel.Visible = false;

            int row2Y = row1Y + ctrlH + Px(8);
            int diffW = Px(100), newW = Px(90), dailyW = Px(110);
            _difficultyBox.SetBounds(pad, row2Y, diffW, ctrlH);
            _newGameBtn.SetBounds(_difficultyBox.Right + Px(8), row2Y, newW, ctrlH);
            _dailyBtn.SetBounds(_newGameBtn.Right + Px(8), row2Y, dailyW, ctrlH);
        }
    }

    private void LayoutArena()
    {
        int pad = Px(16);
        int w = _arena.ClientSize.Width, h = _arena.ClientSize.Height;
        int panelW = Px(w < Px(760) ? 228 : 264);
        int gap = Px(16);
        int boardW = Math.Max(Px(280), w - pad * 2 - panelW - gap);
        int boardH = Math.Max(Px(280), h - pad * 2);

        _board.SetBounds(pad, pad, boardW, boardH);
        _controlsPanel.SetBounds(pad + boardW + gap, pad, panelW, boardH);
    }

    private void LayoutControlsPanel()
    {
        int w = _controlsPanel.ClientSize.Width;
        int h = _controlsPanel.ClientSize.Height;
        bool compact = h < Px(430);
        int gap = Px(compact ? 6 : 8);
        int y = Px(compact ? 2 : 6);

        // 3x3 number pad
        int btnW = (w - gap * 2) / 3;
        int btnH = Px(compact ? 35 : 44);
        for (int i = 0; i < 9; i++)
        {
            int r = i / 3, c = i % 3;
            _numButtons[i].SetBounds(c * (btnW + gap), y + r * (btnH + gap), btnW, btnH);
        }
        y += 3 * (btnH + gap) + Px(compact ? 4 : 8);

        // Action buttons (2 columns x 3 rows)
        int actW = (w - gap) / 2;
        int actH = Px(compact ? 31 : 36);
        FluentButton[] actions = [_pencilBtn, _eraseBtn, _undoBtn, _redoBtn, _hintBtn, _restartBtn];
        for (int i = 0; i < actions.Length; i++)
        {
            int r = i / 2, c = i % 2;
            actions[i].SetBounds(c * (actW + gap), y + r * (actH + gap), actW, actH);
        }
        y += 3 * (actH + gap) + Px(compact ? 8 : 14);

        // Checkboxes
        int chkStep = Px(compact ? 23 : 28);
        foreach (FluentCheckBox cb in new[] { _chkSame, _chkConflicts, _chkAutoNotes })
        {
            cb.Location = new Point(0, y);
            y += Math.Max(chkStep, cb.PreferredSize.Height + Px(compact ? 3 : 6));
        }

        _statusNotice.SetBounds(0, y + Px(4), w, Px(42));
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
            _clock.Stop();
            _clock.Dispose();
        }
        base.Dispose(disposing);
    }
}
