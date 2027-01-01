using RadimHub.Controls;
using RadimHub.Modules.Arcade.Data;
using RadimHub.Modules.Arcade.Sudoku;
using RadimHub.VisualIdentity;

namespace RadimHub.Modules.Arcade.UI;

public enum ArcadeScreen { Home, SudokuSetup, SudokuPlay }

/// <summary>
/// Main workspace of the Arcade module: left navigation sidebar + 3 clear screens:
/// Arcade Home (game picker), Sudoku Setup (manual game configuration / resume), and Sudoku Play.
/// Opening Arcade never starts a game or timer automatically.
/// </summary>
public sealed class ArcadeWorkspace : UserControl
{
    private readonly ArcadeStore _store;
    private readonly TimeProvider _time;
    private readonly TableLayoutPanel _root = new() { Dock = DockStyle.Fill, ColumnCount = 2, RowCount = 1, Margin = Padding.Empty };
    private readonly Panel _sidebar = new() { Name = "ArcadeSidebar", Dock = DockStyle.Fill, Padding = new(14, 14, 14, 14) };
    private readonly Panel _host = new() { Name = "ArcadeHost", Dock = DockStyle.Fill };

    // Sidebar controls
    private readonly Label _sideTitle = new() { Name = "ArcadeTitle", Text = "Arcade", AutoSize = true, UseMnemonic = false };
    private readonly Label _sideSub = new() { Text = "Minihry RadimNexusu", AutoSize = true, UseMnemonic = false };
    private readonly FluentButton _navHome = new() { Name = "ArcadeNavHome", Text = "Výběr her", Primary = true };
    private readonly FluentButton _navSudoku = new() { Name = "ArcadeGameSudoku", Text = "Sudoku" };
    private readonly Label _dailyBadge = new() { Name = "ArcadeDailyBadge", AutoSize = false, UseMnemonic = false };
    private readonly Panel _statsCard = new() { Name = "ArcadeStatsCard" };
    private readonly Label _statsHeading = new() { Text = "Statistiky", AutoSize = true, UseMnemonic = false };
    private readonly Label _statsBody = new() { Name = "ArcadeStatsBody", AutoSize = false, UseMnemonic = false };

    // Screens
    private readonly ArcadeHomeView _homeView = new();
    private readonly SudokuSetupView _setupView = new();
    private readonly SudokuPlayView _playView = new();

    private readonly System.Windows.Forms.Timer _clock = new() { Interval = 1000 };
    private ArcadeDocument _doc = ArcadeDocument.Empty;
    private SudokuGame? _game;
    private ArcadeScreen _screen = ArcadeScreen.Home;
    private bool _dark = true;
    private bool _canSave = true;
    private bool _frozen;
    private bool _winRecordedForCurrentGame;

    public ArcadeScreen ActiveScreen => _screen;
    public SudokuGame? CurrentGame => _game;
    public SudokuBoardControl Board => _playView.Board;
    internal SudokuPlayView PlayView => _playView;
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
        _host.Controls.AddRange([_homeView, _setupView, _playView]);
        WireEvents();
        LoadInitialState();
        ApplyTheme(dark: true);
        ShowScreen(ArcadeScreen.Home);
    }

    private DateOnly Today => DateOnly.FromDateTime(_time.GetLocalNow().DateTime);

    private void BuildSidebar()
    {
        _sideTitle.Font = new Font("Segoe UI", 16f, FontStyle.Bold);
        _sideSub.Font = new Font("Segoe UI", 9.2f);
        _dailyBadge.Font = new Font("Segoe UI", 8.8f, FontStyle.Bold);
        _statsHeading.Font = new Font("Segoe UI", 9.5f, FontStyle.Bold);
        _statsBody.Font = new Font("Segoe UI", 9f);

        _statsCard.Controls.AddRange([_statsHeading, _statsBody]);
        _sidebar.Controls.AddRange([_sideTitle, _sideSub, _navHome, _navSudoku, _dailyBadge, _statsCard]);
        _sidebar.Layout += (_, _) => LayoutSidebar();
    }

    private void WireEvents()
    {
        _navHome.Click += (_, _) => ShowHome();
        _navSudoku.Click += (_, _) => ShowSudokuSetup();

        _homeView.OpenSudokuSetupRequested += ShowSudokuSetup;
        _homeView.ResumeSudokuRequested += ResumeSavedSudoku;

        _setupView.BackRequested += ShowHome;
        _setupView.ResumeRequested += ResumeSavedSudoku;
        _setupView.DiscardSavedRequested += DiscardSavedSudoku;
        _setupView.StartClassicRequested += diff => StartNewGame(diff);
        _setupView.StartDailyRequested += StartDailyChallenge;
        _setupView.PreferencesChanged += ApplyPreferences;

        _playView.BackToSetupRequested += ShowSudokuSetup;
        _playView.DigitEntered += EnterDigit;
        _playView.EraseRequested += EraseSelected;
        _playView.TogglePencilRequested += TogglePencil;
        _playView.UndoRequested += RunUndo;
        _playView.RedoRequested += RunRedo;
        _playView.HintRequested += UseHint;
        _playView.RestartRequested += RestartCurrentGame;
        _playView.PauseToggleRequested += TogglePause;
        _playView.PreferencesChanged += ApplyPreferences;

        _clock.Tick += (_, _) => OnTimerTick();
        VisibleChanged += (_, _) =>
        {
            if (IsDisposed) return;
            if (!Visible)
            {
                _clock.Stop();
                SaveProgress();
            }
            else if (_screen == ArcadeScreen.SudokuPlay && _game is { Completed: false, Paused: false } && !_frozen)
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
        if (error is not null) _playView.ShowNotice(error);
        // Never auto-start a game on load; keep saved game ready to resume manually.
        _game = null;
        RefreshSidebarAndViews();
    }

    public void ShowHome()
    {
        if (_screen == ArcadeScreen.SudokuPlay)
        {
            _clock.Stop();
            SaveProgress();
        }
        ShowScreen(ArcadeScreen.Home);
    }

    public void ShowSudokuSetup()
    {
        if (_screen == ArcadeScreen.SudokuPlay)
        {
            _clock.Stop();
            SaveProgress();
        }
        ShowScreen(ArcadeScreen.SudokuSetup);
    }

    public void ResumeSavedSudoku()
    {
        if (_frozen) return;
        if (_game is null && _doc.ActiveSudoku is { } saved)
        {
            _game = new SudokuGame(saved);
            _winRecordedForCurrentGame = _game.Completed;
        }
        if (_game is null)
        {
            ShowSudokuSetup();
            return;
        }
        _game.Paused = false;
        _playView.Bind(_game, _doc.Preferences);
        ShowScreen(ArcadeScreen.SudokuPlay);
        if (!_game.Completed) _clock.Start();
        _playView.Board.Focus();
    }

    public void DiscardSavedSudoku()
    {
        if (_frozen) return;
        _clock.Stop();
        _game = null;
        _winRecordedForCurrentGame = false;
        ArcadeDocument next = _doc with { ActiveSudoku = null };
        if (_canSave && _store.Save(next, out _)) _doc = next;
        else _doc = next;
        RefreshSidebarAndViews();
    }

    public void StartNewGame(SudokuDifficulty difficulty, int? seed = null)
    {
        if (_frozen) return;
        _game = new SudokuGame(SudokuEngine.Generate(difficulty, seed));
        _winRecordedForCurrentGame = false;
        _playView.Bind(_game, _doc.Preferences);
        ShowScreen(ArcadeScreen.SudokuPlay);
        SaveProgress();
        _clock.Start();
        _playView.Board.Focus();
    }

    public void StartDailyChallenge()
    {
        if (_frozen) return;
        _game = new SudokuGame(SudokuEngine.GenerateDaily(Today));
        _winRecordedForCurrentGame = false;
        _playView.Bind(_game, _doc.Preferences);
        ShowScreen(ArcadeScreen.SudokuPlay);
        SaveProgress();
        _clock.Start();
        _playView.Board.Focus();
    }

    private void ShowScreen(ArcadeScreen screen)
    {
        _screen = screen;
        _homeView.Visible = screen == ArcadeScreen.Home;
        _setupView.Visible = screen == ArcadeScreen.SudokuSetup;
        _playView.Visible = screen == ArcadeScreen.SudokuPlay;
        if (screen != ArcadeScreen.SudokuPlay) _clock.Stop();
        UpdateSidebarWidth();
        RefreshSidebarAndViews();
    }

    private void ApplyPreferences(ArcadePreferences prefs)
    {
        if (_frozen) return;
        _doc = _doc with { Preferences = prefs };
        if (_game is not null && _screen == ArcadeScreen.SudokuPlay)
            _playView.Bind(_game, prefs);
        SaveProgress();
    }

    private void EnterDigit(int digit, bool forceNote)
    {
        if (_frozen || _game is null || _game.SelectedIndex < 0) return;
        int target = _game.SelectedIndex;
        if (_game.InputDigit(target, digit, _doc.Preferences.AutoClearNotes, forceNote))
        {
            HandleBoardChanged();
            if (!forceNote && !_game.PencilMode) _playView.NotifyMoveFeedback(target);
        }
    }

    private void EraseSelected()
    {
        if (_frozen || _game is null || _game.SelectedIndex < 0) return;
        if (_game.ClearCell(_game.SelectedIndex))
            HandleBoardChanged();
    }

    private void TogglePencil()
    {
        if (_frozen || _game is null) return;
        _game.PencilMode = !_game.PencilMode;
        _playView.RefreshState();
        _playView.Board.Focus();
    }

    private void RunUndo()
    {
        if (_frozen || _game is null) return;
        if (_game.Undo()) HandleBoardChanged();
    }

    private void RunRedo()
    {
        if (_frozen || _game is null) return;
        if (_game.Redo()) HandleBoardChanged();
    }

    private void UseHint()
    {
        if (_frozen || _game is null) return;
        int target = _game.SelectedIndex;
        if (_game.ApplyHint(_doc.Preferences.AutoClearNotes))
        {
            HandleBoardChanged();
            _playView.NotifyMoveFeedback(target >= 0 ? target : _game.SelectedIndex);
        }
    }

    private void RestartCurrentGame()
    {
        if (_frozen || _game is null) return;
        if (_game.Restart())
            HandleBoardChanged();
    }

    private void TogglePause()
    {
        if (_game is null || _game.Completed) return;
        _game.Paused = !_game.Paused;
        if (_game.Paused) _clock.Stop();
        else if (Visible && _screen == ArcadeScreen.SudokuPlay && !_frozen) _clock.Start();
        _playView.RefreshState();
    }

    private void OnTimerTick()
    {
        if (!Visible || _screen != ArcadeScreen.SudokuPlay || _game is null || _game.Completed || _game.Paused || _frozen) return;
        if (FindForm() is { WindowState: FormWindowState.Minimized }) return;
        _game.ElapsedSeconds++;
        _playView.RefreshTimerOnly();
    }

    private void HandleBoardChanged()
    {
        if (_game is null) return;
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
        SaveProgress();
        RefreshSidebarAndViews();
        _playView.RefreshState();
    }

    public bool SaveProgress()
    {
        if (!_canSave || _frozen) return false;
        SavedSudokuGame? activeToStore = _game is not null
            ? (_game.Completed ? null : _game.ToSaved())
            : _doc.ActiveSudoku;
        ArcadeDocument next = _doc with { ActiveSudoku = activeToStore };
        if (_store.Save(next, out string? error))
        {
            _doc = next;
            _playView.ShowNotice(null);
            return true;
        }
        if (error is not null) _playView.ShowNotice(error);
        return false;
    }

    public void SetFrozen(bool frozen)
    {
        _frozen = frozen;
        if (frozen) _clock.Stop();
        else if (Visible && _screen == ArcadeScreen.SudokuPlay && _game is { Completed: false, Paused: false }) _clock.Start();
        Enabled = !frozen;
    }

    private void RefreshSidebarAndViews()
    {
        DateOnly today = Today;
        bool dailyDone = _doc.SudokuStats.CompletedDailies.Contains(today);
        _dailyBadge.Text = dailyDone ? "✓ Dnešní výzva splněna" : "★ Dnešní výzva připravena";

        int streak = _doc.SudokuStats.CurrentDailyStreak(today);
        SudokuDifficulty statDiff = _game?.Difficulty ?? _setupView.SelectedDifficulty;
        DifficultyStats diffStats = _doc.SudokuStats.For(statDiff);
        string bestText = diffStats.BestSeconds is { } b ? FormatTime(b) : "–";
        _statsBody.Text =
            $"Vyhráno celkem: {_doc.SudokuStats.TotalWon}\n" +
            $"Denní série: {streak} {(streak == 1 ? "den" : streak is >= 2 and <= 4 ? "dny" : "dní")}\n" +
            $"Sudoku ({SudokuEngine.DifficultyLabel(statDiff)}):\n" +
            $"Výhry: {diffStats.Won} · Nejlepší: {bestText}";

        UpdateNavButtonStyles();

        if (_screen == ArcadeScreen.Home) _homeView.UpdateState(_doc, today);
        else if (_screen == ArcadeScreen.SudokuSetup) _setupView.UpdateState(_doc.Preferences, _doc.SudokuStats, _doc.ActiveSudoku, today);
    }

    private void UpdateNavButtonStyles()
    {
        ControlTokens tokens = ControlTokens.For(_dark);
        Color accent = ModuleIdentity.For(ArcadeModule.Id).AccentFor(_dark);
        Color onAccent = _dark ? ControlTokens.Dark.Canvas : Color.White;

        bool homeActive = _screen == ArcadeScreen.Home;
        _navHome.Primary = homeActive;
        _navHome.Accent = accent;
        _navHome.BackColor = tokens.Panel;
        _navHome.ForeColor = homeActive ? onAccent : tokens.Text;
        _navHome.Invalidate();

        bool sudokuActive = _screen is ArcadeScreen.SudokuSetup or ArcadeScreen.SudokuPlay;
        _navSudoku.Primary = sudokuActive;
        _navSudoku.Accent = accent;
        _navSudoku.BackColor = tokens.Panel;
        _navSudoku.ForeColor = sudokuActive ? onAccent : tokens.Text;
        _navSudoku.Invalidate();
    }

    public void ApplyTheme(bool dark)
    {
        _dark = dark;
        ControlTokens tokens = ControlTokens.For(dark);
        Color accentInk = ModuleIdentity.For(ArcadeModule.Id).Ink(dark);

        BackColor = _root.BackColor = _host.BackColor = tokens.Canvas;
        _sidebar.BackColor = tokens.Panel;
        _statsCard.BackColor = tokens.Raised;

        _sideTitle.ForeColor = _statsHeading.ForeColor = tokens.Text;
        _sideSub.ForeColor = _statsBody.ForeColor = tokens.Muted;
        _dailyBadge.ForeColor = accentInk;

        UpdateNavButtonStyles();
        _homeView.ApplyTheme(dark);
        _setupView.ApplyTheme(dark);
        _playView.ApplyTheme(dark);
        Invalidate(true);
    }

    private float S => DeviceDpi / 96f;
    private int Px(float v) => (int)Math.Round(v * S);

    private void UpdateSidebarWidth()
    {
        int target = Width < Px(940)
            ? (_screen == ArcadeScreen.SudokuPlay ? 168 : 186)
            : 216;
        int w = Px(target);
        if (_root.ColumnStyles.Count > 0 && Math.Abs(_root.ColumnStyles[0].Width - w) > 0.5f)
            _root.ColumnStyles[0].Width = w;
    }

    protected override void OnSizeChanged(EventArgs e)
    {
        base.OnSizeChanged(e);
        UpdateSidebarWidth();
    }

    private void LayoutSidebar()
    {
        int pad = Px(14), w = Math.Max(90, _sidebar.ClientSize.Width - pad * 2);
        int y = pad;
        _sideTitle.Location = new Point(pad, y);
        y += _sideTitle.PreferredHeight + Px(2);
        _sideSub.Location = new Point(pad, y);
        y += _sideSub.PreferredHeight + Px(16);

        _navHome.SetBounds(pad, y, w, Px(36));
        y += Px(42);
        _navSudoku.SetBounds(pad, y, w, Px(36));
        y += Px(44);

        _dailyBadge.SetBounds(pad, y, w, Px(34));
        y += Px(40);

        int cardH = Px(128);
        _statsCard.SetBounds(pad, y, w, cardH);
        _statsHeading.Location = new Point(Px(10), Px(10));
        _statsBody.SetBounds(Px(10), Px(32), Math.Max(60, w - Px(20)), cardH - Px(38));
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
