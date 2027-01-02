using RadimHub.Controls;
using RadimHub.Modules.Arcade.Common;
using RadimHub.Modules.Arcade.Data;
using RadimHub.Modules.Arcade.Game2048;
using RadimHub.Modules.Arcade.Game2048.UI;
using RadimHub.Modules.Arcade.Memory;
using RadimHub.Modules.Arcade.Memory.UI;
using RadimHub.Modules.Arcade.Minesweeper;
using RadimHub.Modules.Arcade.Minesweeper.UI;
using RadimHub.Modules.Arcade.Sudoku;
using RadimHub.VisualIdentity;

namespace RadimHub.Modules.Arcade.UI;

public enum ArcadeScreen
{
    Home,
    SudokuSetup, SudokuPlay,
    MinesweeperSetup, MinesweeperPlay,
    Game2048Setup, Game2048Play,
    MemorySetup, MemoryPlay
}

/// <summary>
/// Main workspace of the Arcade module: left navigation sidebar + Home game picker +
/// Setup and Play views for all 4 independently versioned mini-games (Sudoku, Hledání min, 2048, Pexeso).
/// Opening Arcade never starts a game or timer automatically.
/// </summary>
public sealed class ArcadeWorkspace : UserControl
{
    private readonly ArcadeStore _store;
    private readonly TimeProvider _time;
    private readonly TableLayoutPanel _root = new() { Dock = DockStyle.Fill, ColumnCount = 2, RowCount = 1, Margin = Padding.Empty };
    private readonly Panel _sidebar = new() { Name = "ArcadeSidebar", Dock = DockStyle.Fill, Padding = new(14, 14, 14, 14), AutoScroll = true };
    private readonly Panel _host = new() { Name = "ArcadeHost", Dock = DockStyle.Fill };
    private readonly Panel _viewsHost = new() { Name = "ArcadeViewsHost", Dock = DockStyle.Fill };
    private readonly Panel _noticeBanner = new() { Name = "ArcadeNoticeBanner", Dock = DockStyle.Top, Height = 34, Visible = false, Padding = new(14, 0, 14, 0) };
    private readonly Label _noticeBannerLabel = new() { Name = "ArcadeNoticeText", Dock = DockStyle.Fill, TextAlign = ContentAlignment.MiddleLeft, AutoEllipsis = true, UseMnemonic = false };

    // Sidebar controls
    private readonly Label _sideTitle = new() { Name = "ArcadeTitle", Text = "Arcade", AutoSize = true, UseMnemonic = false };
    private readonly Label _sideSub = new() { Text = "Minihry RadimNexusu", AutoSize = true, UseMnemonic = false };
    private readonly FluentButton _navHome = new() { Name = "ArcadeNavHome", Text = "Výběr her", Primary = true };
    private readonly FluentButton _navSudoku = new() { Name = "ArcadeGameSudoku", Text = "Sudoku" };
    private readonly FluentButton _navMines = new() { Name = "ArcadeGameMines", Text = "Hledání min" };
    private readonly FluentButton _nav2048 = new() { Name = "ArcadeGame2048", Text = "2048" };
    private readonly FluentButton _navMemory = new() { Name = "ArcadeGameMemory", Text = "Pexeso" };
    private readonly Label _dailyBadge = new() { Name = "ArcadeDailyBadge", AutoSize = false, UseMnemonic = false };
    private readonly Panel _statsCard = new() { Name = "ArcadeStatsCard" };
    private readonly Label _statsHeading = new() { Text = "Statistiky", AutoSize = true, UseMnemonic = false };
    private readonly Label _statsBody = new() { Name = "ArcadeStatsBody", AutoSize = false, UseMnemonic = false };

    // Screens
    private readonly ArcadeHomeView _homeView = new();
    private readonly SudokuSetupView _sudokuSetup = new();
    private readonly SudokuPlayView _sudokuPlay = new();
    private readonly MinesweeperSetupView _minesSetup = new();
    private readonly MinesweeperPlayView _minesPlay = new();
    private readonly Game2048SetupView _game2048Setup = new();
    private readonly Game2048PlayView _game2048Play = new();
    private readonly MemorySetupView _memorySetup = new();
    private readonly MemoryPlayView _memoryPlay = new();

    private readonly System.Windows.Forms.Timer _clock = new() { Interval = 1000 };
    private ArcadeDocument _doc = ArcadeDocument.Empty;

    private SudokuGame? _sudokuGame;
    private bool _sudokuWinRecorded;

    private MinesweeperGame? _minesGame;
    private bool _minesResultRecorded;

    private Game2048Session? _game2048;
    private bool _game2048WinRecorded;
    private bool _game2048EndRecorded;

    private MemoryGame? _memoryGame;
    private bool _memoryWinRecorded;

    private ArcadeScreen _screen = ArcadeScreen.Home;
    private bool _dark = true;
    private bool _canSave = true;
    private bool _frozen;
    [System.ComponentModel.DesignerSerializationVisibility(System.ComponentModel.DesignerSerializationVisibility.Hidden)]
    internal Func<string, bool>? ConfirmOverride { get; set; }

    public ArcadeScreen ActiveScreen => _screen;
    public SudokuGame? CurrentGame => _sudokuGame;
    public SudokuBoardControl Board => _sudokuPlay.Board;
    internal SudokuPlayView PlayView => _sudokuPlay;
    public MinesweeperGame? CurrentMinesweeper => _minesGame;
    internal MinesweeperPlayView MinesPlayView => _minesPlay;
    public Game2048Session? CurrentGame2048 => _game2048;
    internal Game2048PlayView Game2048PlayView => _game2048Play;
    public MemoryGame? CurrentMemory => _memoryGame;
    internal MemoryPlayView MemoryPlayView => _memoryPlay;
    public ArcadeDocument Document => _doc;

    public ArcadeWorkspace(ArcadeStore store, TimeProvider? time = null)
    {
        _store = store;
        _time = time ?? TimeProvider.System;
        Name = "ArcadeWorkspace";
        MinimumSize = new Size(760, 520);
        AutoScaleDimensions = new SizeF(96, 96);
        AutoScaleMode = AutoScaleMode.Dpi;

        _root.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 216));
        _root.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        _root.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
        _root.Controls.Add(_sidebar, 0, 0);
        _root.Controls.Add(_host, 1, 0);
        Controls.Add(_root);

        BuildSidebar();
        _noticeBannerLabel.Font = new Font("Segoe UI", 9.4f, FontStyle.Bold);
        _noticeBanner.Controls.Add(_noticeBannerLabel);
        _viewsHost.Controls.AddRange([
            _homeView,
            _sudokuSetup, _sudokuPlay,
            _minesSetup, _minesPlay,
            _game2048Setup, _game2048Play,
            _memorySetup, _memoryPlay
        ]);
        _host.Controls.Add(_viewsHost);
        _host.Controls.Add(_noticeBanner);
        WireEvents();
        LoadInitialState();
        ApplyTheme(dark: true);
        ShowScreen(ArcadeScreen.Home);
    }

    private DateOnly Today => DateOnly.FromDateTime(_time.GetLocalNow().DateTime);
    private string CurrentBoardTheme => ArcadeVisualThemes.Normalize(_doc.Preferences.BoardTheme);

    private void BuildSidebar()
    {
        _sideTitle.Font = new Font("Segoe UI", 16f, FontStyle.Bold);
        _sideSub.Font = new Font("Segoe UI", 9.2f);
        _dailyBadge.Font = new Font("Segoe UI", 8.8f, FontStyle.Bold);
        _statsHeading.Font = new Font("Segoe UI", 9.5f, FontStyle.Bold);
        _statsBody.Font = new Font("Segoe UI", 8.9f);

        _statsCard.Controls.AddRange([_statsHeading, _statsBody]);
        _sidebar.Controls.AddRange([_sideTitle, _sideSub, _navHome, _navSudoku, _navMines, _nav2048, _navMemory, _dailyBadge, _statsCard]);
        _sidebar.Layout += (_, _) => LayoutSidebar();
    }

    private void WireEvents()
    {
        _navHome.Click += (_, _) => ShowHome();
        _navSudoku.Click += (_, _) => ShowSudokuSetup();
        _navMines.Click += (_, _) => ShowMinesweeperSetup();
        _nav2048.Click += (_, _) => ShowGame2048Setup();
        _navMemory.Click += (_, _) => ShowMemorySetup();

        // Home
        _homeView.OpenSudokuSetupRequested += ShowSudokuSetup;
        _homeView.ResumeSudokuRequested += ResumeSavedSudoku;
        _homeView.OpenMinesSetupRequested += ShowMinesweeperSetup;
        _homeView.ResumeMinesRequested += ResumeSavedMinesweeper;
        _homeView.Open2048SetupRequested += ShowGame2048Setup;
        _homeView.Resume2048Requested += ResumeSavedGame2048;
        _homeView.OpenMemorySetupRequested += ShowMemorySetup;
        _homeView.ResumeMemoryRequested += ResumeSavedMemory;

        // Sudoku
        _sudokuSetup.BackRequested += ShowHome;
        _sudokuSetup.ResumeRequested += ResumeSavedSudoku;
        _sudokuSetup.DiscardSavedRequested += DiscardSavedSudoku;
        _sudokuSetup.StartClassicRequested += diff => { if (ConfirmOverwriteIfActive(HasSudokuProgress(_doc.ActiveSudoku), "Sudoku")) StartNewGame(diff); };
        _sudokuSetup.StartDailyRequested += () => { if (ConfirmOverwriteIfActive(HasSudokuProgress(_doc.ActiveSudoku), "Sudoku")) StartDailyChallenge(); };
        _sudokuSetup.PreferencesChanged += ApplyPreferences;

        _sudokuPlay.BackToSetupRequested += ShowSudokuSetup;
        _sudokuPlay.DigitEntered += EnterSudokuDigit;
        _sudokuPlay.EraseRequested += EraseSudokuSelected;
        _sudokuPlay.TogglePencilRequested += ToggleSudokuPencil;
        _sudokuPlay.UndoRequested += RunSudokuUndo;
        _sudokuPlay.RedoRequested += RunSudokuRedo;
        _sudokuPlay.HintRequested += UseSudokuHint;
        _sudokuPlay.RestartRequested += () =>
        {
            if (_sudokuGame is { Completed: false } && _sudokuGame.CanUndo && !ConfirmAction("Opravdu chcete restartovat rozehrané Sudoku? Dosavadní tahy se ztratí.")) return;
            RestartSudoku();
        };
        _sudokuPlay.PauseToggleRequested += ToggleSudokuPause;
        _sudokuPlay.PreferencesChanged += ApplyPreferences;

        // Minesweeper
        _minesSetup.BackRequested += ShowHome;
        _minesSetup.ResumeRequested += ResumeSavedMinesweeper;
        _minesSetup.DiscardSavedRequested += DiscardSavedMinesweeper;
        _minesSetup.StartRequested += diff => { if (ConfirmOverwriteIfActive(_doc.ActiveMinesweeper is not null, "Hledání min")) StartNewMinesweeper(diff); };

        _minesPlay.BackToSetupRequested += ShowMinesweeperSetup;
        _minesPlay.CellRevealRequested += OnMinesReveal;
        _minesPlay.CellFlagRequested += OnMinesFlag;
        _minesPlay.CellChordRequested += OnMinesChord;
        _minesPlay.ToggleFlagModeRequested += OnMinesToggleFlag;
        _minesPlay.HintRequested += OnMinesHint;
        _minesPlay.RestartRequested += () =>
        {
            if (_minesGame is null) return;
            if (!_minesGame.IsFinished && _minesGame.Generated && !ConfirmAction("Opravdu chcete restartovat rozehranou hru Hledání min?")) return;
            StartNewMinesweeper(_minesGame.Difficulty);
        };
        _minesPlay.PauseToggleRequested += ToggleMinesPause;
        _minesPlay.BoardThemeChanged += ApplySharedBoardTheme;

        // 2048
        _game2048Setup.BackRequested += ShowHome;
        _game2048Setup.ResumeRequested += ResumeSavedGame2048;
        _game2048Setup.DiscardSavedRequested += DiscardSavedGame2048;
        _game2048Setup.StartRequested += sz => { if (ConfirmOverwriteIfActive(_doc.ActiveGame2048 is { Moves: > 0 }, "2048")) StartNewGame2048(sz); };

        _game2048Play.BackToSetupRequested += ShowGame2048Setup;
        _game2048Play.MoveRequested += On2048Move;
        _game2048Play.UndoRequested += On2048Undo;
        _game2048Play.HintRequested += On2048Hint;
        _game2048Play.RestartRequested += () =>
        {
            if (_game2048 is null) return;
            if (!_game2048.IsGameOver && _game2048.Moves > 0 && !ConfirmAction("Opravdu chcete restartovat rozehranou hru 2048?")) return;
            StartNewGame2048(_game2048.GridSize);
        };
        _game2048Play.ContinueEndlessRequested += On2048ContinueEndless;
        _game2048Play.BoardThemeChanged += ApplySharedBoardTheme;

        // Memory (Pexeso)
        _memorySetup.BackRequested += ShowHome;
        _memorySetup.ResumeRequested += ResumeSavedMemory;
        _memorySetup.DiscardSavedRequested += DiscardSavedMemory;
        _memorySetup.StartRequested += (sz, deck) => { if (ConfirmOverwriteIfActive(_doc.ActiveMemory is { Moves: > 0 }, "Pexeso")) StartNewMemory(sz, deck); };

        _memoryPlay.BackToSetupRequested += ShowMemorySetup;
        _memoryPlay.CardClicked += OnMemoryCardClicked;
        _memoryPlay.HintRequested += OnMemoryHint;
        _memoryPlay.RestartRequested += () =>
        {
            if (_memoryGame is null) return;
            if (!_memoryGame.Completed && _memoryGame.Moves > 0 && !ConfirmAction("Opravdu chcete restartovat rozehrané Pexeso?")) return;
            StartNewMemory(_memoryGame.Size, _memoryGame.Deck);
        };
        _memoryPlay.PauseToggleRequested += ToggleMemoryPause;
        _memoryPlay.BoardThemeChanged += ApplySharedBoardTheme;

        _clock.Tick += (_, _) => OnTimerTick();
        VisibleChanged += (_, _) =>
        {
            if (IsDisposed) return;
            if (!Visible) { _clock.Stop(); SaveProgress(); }
            else UpdateClockRunning();
        };
    }

    private void LoadInitialState()
    {
        var (doc, error, canSave) = _store.Load();
        _doc = doc;
        _canSave = canSave;
        ShowGlobalNotice(error);
        RefreshSidebarAndViews();
    }

    private void ShowGlobalNotice(string? message)
    {
        bool has = !string.IsNullOrWhiteSpace(message);
        _noticeBannerLabel.Text = has ? "⚠ " + message : "";
        _noticeBanner.Visible = has;
        _sudokuPlay.ShowNotice(null);
    }

    private bool ConfirmAction(string message)
    {
        if (ConfirmOverride is { } fn) return fn(message);
        return MessageBox.Show(FindForm(), message, "Arcade", MessageBoxButtons.YesNo, MessageBoxIcon.Question) == DialogResult.Yes;
    }

    private static bool HasSudokuProgress(SavedSudokuGame? saved)
    {
        if (saved is null) return false;
        for (int i = 0; i < saved.Values.Length; i++)
            if (saved.Values[i] != saved.Givens[i] || saved.Notes[i] != 0) return true;
        return false;
    }

    private bool ConfirmOverwriteIfActive(bool hasSaved, string gameName) =>
        !hasSaved || ConfirmAction($"Máte rozehranou partii {gameName}. Spuštěním nové hry se přepíše – pokračovat?");

    // ── Navigation ─────────────────────────────────────────────────────────────

    public void ShowHome() { PauseAndSaveIfPlaying(); ShowScreen(ArcadeScreen.Home); }
    public void ShowSudokuSetup() { PauseAndSaveIfPlaying(); ShowScreen(ArcadeScreen.SudokuSetup); }
    public void ShowMinesweeperSetup() { PauseAndSaveIfPlaying(); ShowScreen(ArcadeScreen.MinesweeperSetup); }
    public void ShowGame2048Setup() { PauseAndSaveIfPlaying(); ShowScreen(ArcadeScreen.Game2048Setup); }
    public void ShowMemorySetup() { PauseAndSaveIfPlaying(); ShowScreen(ArcadeScreen.MemorySetup); }

    private void PauseAndSaveIfPlaying()
    {
        if (_screen == ArcadeScreen.MemoryPlay && _memoryGame is { PendingMismatch: true })
        {
            _memoryPlay.Board.CancelMismatchTimer();
            _memoryGame.ClearMismatch();
        }
        if (_screen is ArcadeScreen.SudokuPlay or ArcadeScreen.MinesweeperPlay or ArcadeScreen.Game2048Play or ArcadeScreen.MemoryPlay)
        {
            _clock.Stop();
            SaveProgress();
        }
    }

    private void ShowScreen(ArcadeScreen screen)
    {
        _screen = screen;
        _homeView.Visible = screen == ArcadeScreen.Home;
        _sudokuSetup.Visible = screen == ArcadeScreen.SudokuSetup;
        _sudokuPlay.Visible = screen == ArcadeScreen.SudokuPlay;
        _minesSetup.Visible = screen == ArcadeScreen.MinesweeperSetup;
        _minesPlay.Visible = screen == ArcadeScreen.MinesweeperPlay;
        _game2048Setup.Visible = screen == ArcadeScreen.Game2048Setup;
        _game2048Play.Visible = screen == ArcadeScreen.Game2048Play;
        _memorySetup.Visible = screen == ArcadeScreen.MemorySetup;
        _memoryPlay.Visible = screen == ArcadeScreen.MemoryPlay;

        UpdateClockRunning();
        UpdateSidebarWidth();
        RefreshSidebarAndViews();
    }

    private void UpdateClockRunning()
    {
        if (_frozen || !Visible) { _clock.Stop(); return; }
        bool shouldRun = _screen switch
        {
            ArcadeScreen.SudokuPlay => _sudokuGame is { Completed: false, Paused: false },
            ArcadeScreen.MinesweeperPlay => _minesGame is { IsFinished: false, Paused: false, Status: MinesweeperStatus.Playing },
            ArcadeScreen.MemoryPlay => _memoryGame is { Completed: false, Paused: false },
            _ => false
        };
        if (shouldRun) _clock.Start();
        else _clock.Stop();
    }

    // ── Sudoku actions ─────────────────────────────────────────────────────────

    public void ResumeSavedSudoku()
    {
        if (_frozen) return;
        if (_sudokuGame is null && _doc.ActiveSudoku is { } saved)
        {
            _sudokuGame = new SudokuGame(saved);
            _sudokuWinRecorded = _sudokuGame.Completed;
        }
        if (_sudokuGame is null) { ShowSudokuSetup(); return; }
        _sudokuGame.Paused = false;
        _sudokuPlay.Bind(_sudokuGame, _doc.Preferences);
        ShowScreen(ArcadeScreen.SudokuPlay);
        _sudokuPlay.Board.Focus();
    }

    public void DiscardSavedSudoku()
    {
        if (_frozen) return;
        _sudokuGame = null; _sudokuWinRecorded = false;
        SaveDocument(_doc with { ActiveSudoku = null });
        RefreshSidebarAndViews();
    }

    public void StartNewGame(SudokuDifficulty difficulty, int? seed = null)
    {
        if (_frozen) return;
        _sudokuGame = new SudokuGame(SudokuEngine.Generate(difficulty, seed));
        _sudokuWinRecorded = false;
        _sudokuPlay.Bind(_sudokuGame, _doc.Preferences);
        ShowScreen(ArcadeScreen.SudokuPlay);
        SaveProgress();
        _sudokuPlay.Board.Focus();
    }

    public void StartDailyChallenge()
    {
        if (_frozen) return;
        _sudokuGame = new SudokuGame(SudokuEngine.GenerateDaily(Today));
        _sudokuWinRecorded = false;
        _sudokuPlay.Bind(_sudokuGame, _doc.Preferences);
        ShowScreen(ArcadeScreen.SudokuPlay);
        SaveProgress();
        _sudokuPlay.Board.Focus();
    }

    private void EnterSudokuDigit(int digit, bool forceNote)
    {
        if (_frozen || _sudokuGame is null || _sudokuGame.SelectedIndex < 0) return;
        int target = _sudokuGame.SelectedIndex;
        if (_sudokuGame.InputDigit(target, digit, _doc.Preferences.AutoClearNotes, forceNote))
        {
            HandleSudokuChanged();
            if (!forceNote && !_sudokuGame.PencilMode) _sudokuPlay.NotifyMoveFeedback(target);
        }
    }

    private void EraseSudokuSelected()
    {
        if (_frozen || _sudokuGame is null || _sudokuGame.SelectedIndex < 0) return;
        if (_sudokuGame.ClearCell(_sudokuGame.SelectedIndex)) HandleSudokuChanged();
    }

    private void ToggleSudokuPencil()
    {
        if (_frozen || _sudokuGame is null) return;
        _sudokuGame.PencilMode = !_sudokuGame.PencilMode;
        _sudokuPlay.RefreshState();
        _sudokuPlay.Board.Focus();
    }

    private void RunSudokuUndo() { if (!_frozen && _sudokuGame?.Undo() == true) HandleSudokuChanged(); }
    private void RunSudokuRedo() { if (!_frozen && _sudokuGame?.Redo() == true) HandleSudokuChanged(); }

    private void UseSudokuHint()
    {
        if (_frozen || _sudokuGame is null) return;
        int target = _sudokuGame.SelectedIndex;
        if (_sudokuGame.ApplyHint(_doc.Preferences.AutoClearNotes))
        {
            HandleSudokuChanged();
            _sudokuPlay.NotifyMoveFeedback(target >= 0 ? target : _sudokuGame.SelectedIndex);
        }
    }

    private void RestartSudoku() { if (!_frozen && _sudokuGame?.Restart() == true) HandleSudokuChanged(); }

    private void ToggleSudokuPause()
    {
        if (_sudokuGame is null || _sudokuGame.Completed) return;
        _sudokuGame.Paused = !_sudokuGame.Paused;
        UpdateClockRunning();
        _sudokuPlay.RefreshState();
    }

    private void HandleSudokuChanged()
    {
        if (_sudokuGame is null) return;
        if (_sudokuGame.Completed && !_sudokuWinRecorded)
        {
            _sudokuWinRecorded = true;
            _clock.Stop();
            _doc = _doc with
            {
                SudokuStats = _doc.SudokuStats.RecordWin(_sudokuGame.Difficulty, _sudokuGame.ElapsedSeconds, _sudokuGame.DailyDate),
                ActiveSudoku = null
            };
        }
        SaveProgress();
        RefreshSidebarAndViews();
        _sudokuPlay.RefreshState();
    }

    // ── Minesweeper actions ────────────────────────────────────────────────────

    public void StartNewMinesweeper(MinesweeperDifficulty difficulty, int? seed = null)
    {
        if (_frozen) return;
        _minesGame = new MinesweeperGame(difficulty, seed);
        _minesResultRecorded = false;
        _minesPlay.Bind(_minesGame, CurrentBoardTheme);
        ShowScreen(ArcadeScreen.MinesweeperPlay);
        SaveProgress();
        _minesPlay.Board.Focus();
    }

    public void ResumeSavedMinesweeper()
    {
        if (_frozen) return;
        if (_minesGame is null && _doc.ActiveMinesweeper is { } saved)
        {
            _minesGame = new MinesweeperGame(saved);
            _minesResultRecorded = _minesGame.IsFinished;
        }
        if (_minesGame is null) { ShowMinesweeperSetup(); return; }
        _minesGame.Paused = false;
        _minesPlay.Bind(_minesGame, CurrentBoardTheme);
        ShowScreen(ArcadeScreen.MinesweeperPlay);
        _minesPlay.Board.Focus();
    }

    public void DiscardSavedMinesweeper()
    {
        if (_frozen) return;
        _minesGame = null; _minesResultRecorded = false;
        SaveDocument(_doc with { ActiveMinesweeper = null });
        RefreshSidebarAndViews();
    }

    private void OnMinesReveal(int idx)
    {
        if (_frozen || _minesGame is null) return;
        var opened = _minesGame.Reveal(idx);
        if (opened.Count > 0)
        {
            _minesPlay.Board.AnimateRevealWave(opened);
            HandleMinesChanged();
        }
    }

    private void OnMinesFlag(int idx)
    {
        if (_frozen || _minesGame is null) return;
        if (_minesGame.ToggleMark(idx))
        {
            _minesPlay.Board.AnimateFlag(idx);
            HandleMinesChanged();
        }
    }

    private void OnMinesChord(int idx)
    {
        if (_frozen || _minesGame is null) return;
        var opened = _minesGame.ChordReveal(idx);
        if (opened.Count > 0)
        {
            _minesPlay.Board.AnimateRevealWave(opened);
            HandleMinesChanged();
        }
    }

    private void OnMinesToggleFlag()
    {
        if (_frozen || _minesGame is null) return;
        _minesGame.FlagMode = !_minesGame.FlagMode;
        _minesPlay.RefreshState();
    }

    private void OnMinesHint()
    {
        if (_frozen || _minesGame is null) return;
        var opened = _minesGame.ApplyHint();
        if (opened.Count > 0)
        {
            _minesPlay.Board.AnimateRevealWave(opened);
            HandleMinesChanged();
        }
    }

    private void ToggleMinesPause()
    {
        if (_minesGame is null || _minesGame.IsFinished) return;
        _minesGame.Paused = !_minesGame.Paused;
        UpdateClockRunning();
        _minesPlay.RefreshState();
    }

    private void HandleMinesChanged()
    {
        if (_minesGame is null) return;
        if (_minesGame.IsFinished && !_minesResultRecorded)
        {
            _minesResultRecorded = true;
            _clock.Stop();
            _doc = _doc with
            {
                MinesweeperStats = _doc.MinesweeperStats.RecordResult(
                    _minesGame.Difficulty,
                    _minesGame.Status == MinesweeperStatus.Won,
                    _minesGame.ElapsedSeconds,
                    recordBest: _minesGame.HintsUsed == 0),
                ActiveMinesweeper = null
            };
        }
        UpdateClockRunning();
        SaveProgress();
        RefreshSidebarAndViews();
        _minesPlay.RefreshState();
    }

    // ── 2048 actions ───────────────────────────────────────────────────────────

    public void StartNewGame2048(Game2048Size size, int? seed = null)
    {
        if (_frozen) return;
        _game2048 = new Game2048Session(size, seed);
        _game2048WinRecorded = false;
        _game2048EndRecorded = false;
        _game2048Play.Bind(_game2048, _doc.Game2048Stats.For(size).BestScore, CurrentBoardTheme);
        ShowScreen(ArcadeScreen.Game2048Play);
        SaveProgress();
        _game2048Play.Board.Focus();
    }

    public void ResumeSavedGame2048()
    {
        if (_frozen) return;
        if (_game2048 is null && _doc.ActiveGame2048 is { } saved)
        {
            _game2048 = new Game2048Session(saved);
            _game2048WinRecorded = _game2048.WinRecorded;
            _game2048EndRecorded = _game2048.IsGameOver;
        }
        if (_game2048 is null) { ShowGame2048Setup(); return; }
        _game2048Play.Bind(_game2048, _doc.Game2048Stats.For(_game2048.GridSize).BestScore, CurrentBoardTheme);
        ShowScreen(ArcadeScreen.Game2048Play);
        _game2048Play.Board.Focus();
    }

    public void DiscardSavedGame2048()
    {
        if (_frozen) return;
        _game2048 = null; _game2048WinRecorded = false; _game2048EndRecorded = false;
        SaveDocument(_doc with { ActiveGame2048 = null });
        RefreshSidebarAndViews();
    }

    internal void Perform2048Move(MoveDirection dir) => On2048Move(dir);
    internal void Perform2048Undo() => On2048Undo();

    private void On2048Move(MoveDirection dir)
    {
        if (_frozen || _game2048 is null) return;
        Move2048Result res = _game2048.Move(dir);
        if (!res.Moved) return;

        bool countWin = res.JustReached2048 && !_game2048WinRecorded && !_game2048.WinRecorded;
        if (countWin)
        {
            _game2048WinRecorded = true;
            _game2048.WinRecorded = true;
        }
        bool countGame = _game2048.IsGameOver && !_game2048EndRecorded;
        if (countGame) _game2048EndRecorded = true;
        _doc = _doc with
        {
            Game2048Stats = _doc.Game2048Stats.UpdateBest(_game2048.GridSize, _game2048.Score, _game2048.MaxTile, countGame: countGame, countWin: countWin),
            ActiveGame2048 = _game2048.IsGameOver ? null : _game2048.ToSaved()
        };
        _game2048Play.Board.AnimateMove(res);
        SaveProgress();
        RefreshSidebarAndViews();
        _game2048Play.RefreshState(_doc.Game2048Stats.For(_game2048.GridSize).BestScore, res.ScoreDelta);
    }

    private void On2048Undo()
    {
        if (_frozen || _game2048 is null || !_game2048.Undo()) return;
        SaveProgress();
        _game2048Play.RefreshState(_doc.Game2048Stats.For(_game2048.GridSize).BestScore, 0);
    }

    private void On2048Hint()
    {
        if (_frozen || _game2048 is null) return;
        if (_game2048.SuggestBestMove() is { } best) On2048Move(best);
    }

    private void On2048ContinueEndless()
    {
        if (_frozen || _game2048 is null) return;
        _game2048.ContinueAfter2048();
        SaveProgress();
        _game2048Play.RefreshState(_doc.Game2048Stats.For(_game2048.GridSize).BestScore, 0);
    }

    // ── Memory (Pexeso) actions ────────────────────────────────────────────────

    public void StartNewMemory(MemorySize size, MemoryDeck deck, int? seed = null)
    {
        if (_frozen) return;
        _memoryGame = new MemoryGame(size, deck, seed);
        _memoryWinRecorded = false;
        _memoryPlay.Bind(_memoryGame, CurrentBoardTheme);
        ShowScreen(ArcadeScreen.MemoryPlay);
        SaveProgress();
        _memoryPlay.Board.Focus();
    }

    public void ResumeSavedMemory()
    {
        if (_frozen) return;
        if (_memoryGame is null && _doc.ActiveMemory is { } saved)
        {
            _memoryGame = new MemoryGame(saved);
            _memoryWinRecorded = _memoryGame.Completed;
        }
        if (_memoryGame is null) { ShowMemorySetup(); return; }
        _memoryGame.Paused = false;
        _memoryPlay.Bind(_memoryGame, CurrentBoardTheme);
        ShowScreen(ArcadeScreen.MemoryPlay);
        _memoryPlay.Board.Focus();
    }

    public void DiscardSavedMemory()
    {
        if (_frozen) return;
        _memoryGame = null; _memoryWinRecorded = false;
        SaveDocument(_doc with { ActiveMemory = null });
        RefreshSidebarAndViews();
    }

    internal void FlipMemoryCard(int index) => OnMemoryCardClicked(index);

    private void OnMemoryCardClicked(int index)
    {
        if (_frozen || _memoryGame is null) return;
        _memoryPlay.Board.CancelMismatchTimer();
        var (outcome, closedA, closedB, matchedA, matchedB) = _memoryGame.FlipCard(index);
        if (closedA >= 0) _memoryPlay.Board.AnimateFlip(closedA, toFaceUp: false);
        if (closedB >= 0) _memoryPlay.Board.AnimateFlip(closedB, toFaceUp: false);
        if (outcome == FlipOutcome.Ignored) { _memoryPlay.RefreshState(); return; }

        _memoryPlay.Board.AnimateFlip(index, toFaceUp: true);
        if (outcome == FlipOutcome.Match)
        {
            _memoryPlay.Board.AnimateMatch(matchedA, matchedB);
            if (_memoryGame.Completed && !_memoryWinRecorded)
            {
                _memoryWinRecorded = true;
                _clock.Stop();
                _doc = _doc with
                {
                    MemoryStats = _doc.MemoryStats.RecordWin(
                        _memoryGame.Size,
                        _memoryGame.Moves,
                        _memoryGame.ElapsedSeconds,
                        recordBest: _memoryGame.HintsUsed == 0),
                    ActiveMemory = null
                };
            }
        }
        else if (outcome == FlipOutcome.Mismatch)
        {
            _memoryPlay.Board.ScheduleMismatchClose();
        }

        SaveProgress();
        RefreshSidebarAndViews();
        _memoryPlay.RefreshState();
    }

    private void OnMemoryHint()
    {
        if (_frozen || _memoryGame is null) return;
        var (a, b) = _memoryGame.FindHintPair();
        if (a >= 0 && b >= 0)
        {
            _memoryPlay.Board.ShowHintPeek(a, b);
            _memoryPlay.RefreshState();
        }
    }

    private void ToggleMemoryPause()
    {
        if (_memoryGame is null || _memoryGame.Completed) return;
        if (_memoryGame.PendingMismatch)
        {
            _memoryPlay.Board.CancelMismatchTimer();
            _memoryGame.ClearMismatch();
        }
        _memoryGame.Paused = !_memoryGame.Paused;
        UpdateClockRunning();
        _memoryPlay.RefreshState();
    }

    // ── Shared Preferences, Timer & Persistence ────────────────────────────────

    private void ApplyPreferences(ArcadePreferences prefs)
    {
        if (_frozen) return;
        _doc = _doc with { Preferences = prefs };
        ApplySharedThemeToAllPlayViews();
        SaveProgress();
    }

    private void ApplySharedBoardTheme(string boardTheme)
    {
        if (_frozen) return;
        string normalized = ArcadeVisualThemes.Normalize(boardTheme);
        if (_doc.Preferences.BoardTheme == normalized) return;
        _doc = _doc with { Preferences = _doc.Preferences with { BoardTheme = normalized } };
        ApplySharedThemeToAllPlayViews();
        SaveProgress();
    }

    private void ApplySharedThemeToAllPlayViews()
    {
        if (_sudokuGame is not null && _screen == ArcadeScreen.SudokuPlay)
            _sudokuPlay.Bind(_sudokuGame, _doc.Preferences);
        _minesPlay.ApplyTheme(_dark, CurrentBoardTheme);
        _game2048Play.ApplyTheme(_dark, CurrentBoardTheme);
        _memoryPlay.ApplyTheme(_dark, CurrentBoardTheme);
    }

    private void OnTimerTick()
    {
        if (!Visible || _frozen || FindForm() is { WindowState: FormWindowState.Minimized }) return;
        if (_screen == ArcadeScreen.SudokuPlay && _sudokuGame is { Completed: false, Paused: false })
        {
            _sudokuGame.ElapsedSeconds++;
            _sudokuPlay.RefreshTimerOnly();
        }
        else if (_screen == ArcadeScreen.MinesweeperPlay && _minesGame is { IsFinished: false, Paused: false, Status: MinesweeperStatus.Playing })
        {
            _minesGame.ElapsedSeconds++;
            _minesPlay.RefreshTimerOnly();
        }
        else if (_screen == ArcadeScreen.MemoryPlay && _memoryGame is { Completed: false, Paused: false })
        {
            _memoryGame.ElapsedSeconds++;
            _memoryPlay.RefreshTimerOnly();
        }
    }

    public bool SaveProgress()
    {
        if (!_canSave || _frozen) return false;
        ArcadeDocument next = _doc with
        {
            ActiveSudoku = _sudokuGame is not null ? (_sudokuGame.Completed ? null : _sudokuGame.ToSaved()) : _doc.ActiveSudoku,
            ActiveMinesweeper = _minesGame is not null ? (_minesGame.IsFinished ? null : (_minesGame.Generated ? _minesGame.ToSaved() : null)) : _doc.ActiveMinesweeper,
            ActiveGame2048 = _game2048 is not null ? (_game2048.IsGameOver ? null : _game2048.ToSaved()) : _doc.ActiveGame2048,
            ActiveMemory = _memoryGame is not null ? (_memoryGame.Completed ? null : _memoryGame.ToSaved()) : _doc.ActiveMemory
        };
        return SaveDocument(next);
    }

    private bool SaveDocument(ArcadeDocument next)
    {
        if (!_canSave || _frozen) { _doc = next; return false; }
        if (_store.Save(next, out string? error))
        {
            _doc = next;
            ShowGlobalNotice(null);
            return true;
        }
        if (error is not null) ShowGlobalNotice(error);
        return false;
    }

    public void SetFrozen(bool frozen)
    {
        _frozen = frozen;
        UpdateClockRunning();
        Enabled = !frozen;
    }

    private void RefreshSidebarAndViews()
    {
        DateOnly today = Today;
        bool dailyDone = _doc.SudokuStats.CompletedDailies.Contains(today);
        _dailyBadge.Text = dailyDone ? "✓ Dnešní výzva splněna" : "★ Dnešní výzva připravena";

        int streak = _doc.SudokuStats.CurrentDailyStreak(today);
        _statsBody.Text =
            $"Vyhráno celkem: {_doc.TotalWonAllGames}\n" +
            $"Sudoku: {_doc.SudokuStats.TotalWon} (série {streak})\n" +
            $"Hledání min: {_doc.MinesweeperStats.TotalWon}\n" +
            $"2048 rekord: {_doc.Game2048Stats.BestScoreAny:N0}\n" +
            $"Pexeso výher: {_doc.MemoryStats.TotalWon}";

        UpdateNavButtonStyles();

        if (_screen == ArcadeScreen.Home) _homeView.UpdateState(_doc, today);
        else if (_screen == ArcadeScreen.SudokuSetup) _sudokuSetup.UpdateState(_doc.Preferences, _doc.SudokuStats, _doc.ActiveSudoku, today);
        else if (_screen == ArcadeScreen.MinesweeperSetup) _minesSetup.UpdateState(_doc.MinesweeperStats, _doc.ActiveMinesweeper);
        else if (_screen == ArcadeScreen.Game2048Setup) _game2048Setup.UpdateState(_doc.Game2048Stats, _doc.ActiveGame2048);
        else if (_screen == ArcadeScreen.MemorySetup) _memorySetup.UpdateState(_doc.MemoryStats, _doc.ActiveMemory);
    }

    private void UpdateNavButtonStyles()
    {
        ControlTokens tokens = ControlTokens.For(_dark);
        Color accent = ModuleIdentity.For(ArcadeModule.Id).AccentFor(_dark);
        Color onAccent = _dark ? ControlTokens.Dark.Canvas : Color.White;

        void StyleNav(FluentButton btn, bool active)
        {
            btn.Primary = active;
            btn.Accent = accent;
            btn.BackColor = tokens.Panel;
            btn.ForeColor = active ? onAccent : tokens.Text;
            btn.Invalidate();
        }

        StyleNav(_navHome, _screen == ArcadeScreen.Home);
        StyleNav(_navSudoku, _screen is ArcadeScreen.SudokuSetup or ArcadeScreen.SudokuPlay);
        StyleNav(_navMines, _screen is ArcadeScreen.MinesweeperSetup or ArcadeScreen.MinesweeperPlay);
        StyleNav(_nav2048, _screen is ArcadeScreen.Game2048Setup or ArcadeScreen.Game2048Play);
        StyleNav(_navMemory, _screen is ArcadeScreen.MemorySetup or ArcadeScreen.MemoryPlay);
    }

    public void ApplyTheme(bool dark)
    {
        _dark = dark;
        ControlTokens tokens = ControlTokens.For(dark);
        Color accentInk = ModuleIdentity.For(ArcadeModule.Id).Ink(dark);

        BackColor = _root.BackColor = _host.BackColor = _viewsHost.BackColor = tokens.Canvas;
        _sidebar.BackColor = tokens.Panel;
        _statsCard.BackColor = tokens.Raised;
        _noticeBanner.BackColor = ArcadeVisualThemes.Blend(tokens.Panel, tokens.Error, dark ? 28 : 16);
        _noticeBannerLabel.ForeColor = tokens.Error;

        _sideTitle.ForeColor = _statsHeading.ForeColor = tokens.Text;
        _sideSub.ForeColor = _statsBody.ForeColor = tokens.Muted;
        _dailyBadge.ForeColor = accentInk;

        UpdateNavButtonStyles();
        _homeView.ApplyTheme(dark);
        _sudokuSetup.ApplyTheme(dark);
        _sudokuPlay.ApplyTheme(dark);
        _minesSetup.ApplyTheme(dark);
        _minesPlay.ApplyTheme(dark, CurrentBoardTheme);
        _game2048Setup.ApplyTheme(dark);
        _game2048Play.ApplyTheme(dark, CurrentBoardTheme);
        _memorySetup.ApplyTheme(dark);
        _memoryPlay.ApplyTheme(dark, CurrentBoardTheme);
        Invalidate(true);
    }

    private float S => DeviceDpi / 96f;
    private int Px(float v) => (int)Math.Round(v * S);

    private void UpdateSidebarWidth()
    {
        bool playing = _screen is ArcadeScreen.SudokuPlay or ArcadeScreen.MinesweeperPlay or ArcadeScreen.Game2048Play or ArcadeScreen.MemoryPlay;
        int target = Width < Px(940) ? (playing ? 168 : 186) : 216;
        int w = Px(target);
        if (_root.ColumnStyles.Count > 0 && Math.Abs(_root.ColumnStyles[0].Width - w) > 0.5f)
            _root.ColumnStyles[0].Width = w;
    }

    protected override void OnSizeChanged(EventArgs e)
    {
        base.OnSizeChanged(e);
        _noticeBanner.Height = Px(34);
        UpdateSidebarWidth();
    }

    private void LayoutSidebar()
    {
        int pad = Px(14), w = Math.Max(90, _sidebar.ClientSize.Width - pad * 2);
        int y = pad;
        _sideTitle.Location = new Point(pad, y);
        y += _sideTitle.PreferredHeight + Px(2);
        _sideSub.Location = new Point(pad, y);
        y += _sideSub.PreferredHeight + Px(14);

        foreach (FluentButton nav in new[] { _navHome, _navSudoku, _navMines, _nav2048, _navMemory })
        {
            nav.SetBounds(pad, y, w, Px(34));
            y += Px(39);
        }

        y += Px(4);
        _dailyBadge.SetBounds(pad, y, w, Px(32));
        y += Px(36);

        int cardH = Px(136);
        _statsCard.SetBounds(pad, y, w, cardH);
        _statsHeading.Location = new Point(Px(10), Px(10));
        _statsBody.SetBounds(Px(10), Px(30), Math.Max(60, w - Px(20)), cardH - Px(36));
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
