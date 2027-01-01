using System.Drawing.Drawing2D;
using RadimHub.Controls;
using RadimHub.Modules.Arcade.Data;
using RadimHub.Modules.Arcade.Sudoku;

namespace RadimHub.Modules.Arcade.UI;

/// <summary>
/// Pre-game setup screen for Sudoku: players explicitly configure mode (Classic vs Daily Challenge),
/// difficulty and game aids before manually starting — or resume a saved paused game.
/// </summary>
internal sealed class SudokuSetupView : Panel
{
    private readonly FluentButton _backBtn = new() { Name = "SudokuSetupBack", Text = "← Výběr her" };
    private readonly Label _heading = new() { Name = "SudokuSetupHeading", Text = "Sudoku · Nastavení hry", AutoSize = true, UseMnemonic = false };
    private readonly VersionPill _versionBadge = new("SudokuSetupVersion", "v" + SudokuInfo.Version);

    // Optional resume banner card
    private readonly ResumeBannerCard _resumeCard = new() { Visible = false };

    // Main config card
    private readonly RoundedPanel _configCard = new() { Name = "SudokuConfigCard" };
    private readonly Label _modeLabel = new() { Text = "Režim hry", AutoSize = true, UseMnemonic = false };
    private readonly FluentButton _modeClassic = new() { Name = "SudokuModeClassic", Text = "Klasická hra", Primary = true };
    private readonly FluentButton _modeDaily = new() { Name = "SudokuModeDaily", Text = "Denní výzva" };

    private readonly Label _diffLabel = new() { Text = "Obtížnost", AutoSize = true, UseMnemonic = false };
    private readonly DifficultyTile[] _diffTiles;
    private readonly Label _dailyInfo = new() { Name = "SudokuDailyInfo", AutoSize = false, Visible = false, UseMnemonic = false };

    private readonly Label _optsLabel = new() { Text = "Herní pomocníci", AutoSize = true, UseMnemonic = false };
    private readonly FluentCheckBox _chkSame = new() { Name = "SudokuOptSame", Text = "Zvýraznit stejná čísla", AutoSize = true };
    private readonly FluentCheckBox _chkConflicts = new() { Name = "SudokuOptConflicts", Text = "Zvýraznit konflikty", AutoSize = true };
    private readonly FluentCheckBox _chkAutoNotes = new() { Name = "SudokuOptAutoNotes", Text = "Čistit poznámky automaticky", AutoSize = true };
    private readonly FluentCheckBox _chkTimer = new() { Name = "SudokuOptTimer", Text = "Zobrazit stopky", AutoSize = true };

    private readonly FluentButton _startBtn = new() { Name = "SudokuStartBtn", Text = "Spustit hru", Primary = true };

    private SudokuDifficulty _selectedDifficulty = SudokuDifficulty.Medium;
    private string _boardTheme = "obsidian";
    private bool _dailyMode;
    private bool _dark = true;
    private bool _syncing;

    public event Action? BackRequested;
    public event Action? ResumeRequested;
    public event Action? DiscardSavedRequested;
    public event Action<SudokuDifficulty>? StartClassicRequested;
    public event Action? StartDailyRequested;
    public event Action<ArcadePreferences>? PreferencesChanged;

    public SudokuDifficulty SelectedDifficulty => _selectedDifficulty;
    public bool IsDailyMode => _dailyMode;

    public SudokuSetupView()
    {
        Name = "SudokuSetupView";
        Dock = DockStyle.Fill;
        AutoScroll = true;
        DoubleBuffered = true;

        _heading.Font = new Font("Segoe UI", 16f, FontStyle.Bold);
        _modeLabel.Font = _diffLabel.Font = _optsLabel.Font = new Font("Segoe UI", 10.5f, FontStyle.Bold);
        _dailyInfo.Font = new Font("Segoe UI", 9.6f);

        _diffTiles =
        [
            new(SudokuDifficulty.Easy, "SudokuDiffEasy", "Lehká", "~40 nápověd · pohodový start"),
            new(SudokuDifficulty.Medium, "SudokuDiffMedium", "Střední", "~33 nápověd · vyvážená výzva"),
            new(SudokuDifficulty.Hard, "SudokuDiffHard", "Těžká", "~28 nápověd · vyžaduje poznámky"),
            new(SudokuDifficulty.Expert, "SudokuDiffExpert", "Expert", "~24 nápověd · pro pokročilé")
        ];
        foreach (DifficultyTile tile in _diffTiles)
        {
            tile.Clicked += SelectDifficulty;
            _configCard.Controls.Add(tile);
        }

        _backBtn.Click += (_, _) => BackRequested?.Invoke();
        _resumeCard.ResumeClicked += () => ResumeRequested?.Invoke();
        _resumeCard.DiscardClicked += () => DiscardSavedRequested?.Invoke();
        _modeClassic.Click += (_, _) => SetMode(daily: false);
        _modeDaily.Click += (_, _) => SetMode(daily: true);
        _startBtn.Click += (_, _) =>
        {
            if (_dailyMode) StartDailyRequested?.Invoke();
            else StartClassicRequested?.Invoke(_selectedDifficulty);
        };

        foreach (FluentCheckBox cb in new[] { _chkSame, _chkConflicts, _chkAutoNotes, _chkTimer })
            cb.CheckedChanged += (_, _) => EmitPreferences();

        _configCard.Controls.AddRange([_modeLabel, _modeClassic, _modeDaily, _diffLabel, _dailyInfo,
            _optsLabel, _chkSame, _chkConflicts, _chkAutoNotes, _chkTimer, _startBtn]);

        Controls.AddRange([_backBtn, _heading, _versionBadge, _resumeCard, _configCard]);
        PanelScroll.Attach(this);
        Layout += (_, _) => Arrange();
    }

    public void UpdateState(ArcadePreferences prefs, SudokuStats stats, SavedSudokuGame? activeGame, DateOnly today)
    {
        _syncing = true;
        try
        {
            _chkSame.Checked = prefs.HighlightSameNumbers;
            _chkConflicts.Checked = prefs.HighlightConflicts;
            _chkAutoNotes.Checked = prefs.AutoClearNotes;
            _chkTimer.Checked = prefs.ShowTimer;
            _boardTheme = string.IsNullOrWhiteSpace(prefs.BoardTheme) ? "obsidian" : prefs.BoardTheme;
        }
        finally { _syncing = false; }

        bool dailyDone = stats.CompletedDailies.Contains(today);
        _modeDaily.Text = dailyDone ? $"Denní výzva · {today:d. M.} ✓" : $"Denní výzva · {today:d. M.}";
        int streak = stats.CurrentDailyStreak(today);
        _dailyInfo.Text = dailyDone
            ? $"Dnešní výzvu ({today:d. M. yyyy}) už máte vyřešenou! Můžete si ji zahrát znovu pro lepší čas. Aktuální série: {streak}."
            : $"Každý den stejná unikátní mřížka střední obtížnosti pro datum {today:d. M. yyyy}. Vyřešením si prodloužíte denní sérii (nyní {streak}).";

        foreach (DifficultyTile tile in _diffTiles)
        {
            tile.Selected = tile.Difficulty == _selectedDifficulty;
            tile.UpdateStats(stats.For(tile.Difficulty));
        }

        if (activeGame is { } saved)
        {
            _resumeCard.Visible = true;
            _resumeCard.UpdateSaved(saved);
        }
        else
        {
            _resumeCard.Visible = false;
        }

        UpdateModeVisuals();
        Arrange();
    }

    public void SelectDifficulty(SudokuDifficulty difficulty)
    {
        _selectedDifficulty = difficulty;
        foreach (DifficultyTile tile in _diffTiles)
            tile.Selected = tile.Difficulty == difficulty;
    }

    public void SetMode(bool daily)
    {
        _dailyMode = daily;
        UpdateModeVisuals();
        Arrange();
    }

    private static (Color Accent, Color Ink) BrandColors(bool dark)
    {
        SudokuVisualPalette pal = SudokuVisualThemes.Resolve(SudokuVisualThemes.ObsidianId, dark);
        return (pal.Accent, pal.IsLightBoard ? pal.Accent : pal.AccentSoft);
    }

    private void UpdateModeVisuals()
    {
        ControlTokens t = ControlTokens.For(_dark);
        Color accent = BrandColors(_dark).Accent;
        Color onAccent = _dark ? ControlTokens.Dark.Canvas : Color.White;

        _modeClassic.Primary = !_dailyMode;
        _modeClassic.ForeColor = _modeClassic.Primary ? onAccent : t.Text;
        _modeClassic.Accent = accent;
        _modeClassic.Invalidate();

        _modeDaily.Primary = _dailyMode;
        _modeDaily.ForeColor = _modeDaily.Primary ? onAccent : t.Text;
        _modeDaily.Accent = accent;
        _modeDaily.Invalidate();

        _diffLabel.Visible = !_dailyMode;
        foreach (DifficultyTile tile in _diffTiles) tile.Visible = !_dailyMode;
        _dailyInfo.Visible = _dailyMode;
        _startBtn.Text = _dailyMode ? "Spustit denní výzvu" : "Spustit hru";
    }

    private void EmitPreferences()
    {
        if (_syncing) return;
        PreferencesChanged?.Invoke(new ArcadePreferences(
            HighlightSameNumbers: _chkSame.Checked,
            HighlightConflicts: _chkConflicts.Checked,
            AutoClearNotes: _chkAutoNotes.Checked,
            ShowTimer: _chkTimer.Checked,
            BoardTheme: _boardTheme));
    }

    public void ApplyTheme(bool dark)
    {
        _dark = dark;
        ControlTokens t = ControlTokens.For(dark);
        var (accent, ink) = BrandColors(dark);
        Color onAccent = dark ? ControlTokens.Dark.Canvas : Color.White;

        BackColor = t.Canvas;
        _heading.ForeColor = _modeLabel.ForeColor = _diffLabel.ForeColor = _optsLabel.ForeColor = t.Text;
        _dailyInfo.ForeColor = t.Muted;

        _backBtn.Accent = accent; _backBtn.BackColor = t.Canvas; _backBtn.ForeColor = t.Text; _backBtn.Invalidate();
        _versionBadge.ApplyTheme(dark, accent, ink);
        _startBtn.Primary = true; _startBtn.Accent = accent; _startBtn.BackColor = t.Panel; _startBtn.ForeColor = onAccent; _startBtn.Invalidate();
        _modeClassic.BackColor = _modeDaily.BackColor = t.Panel;

        _resumeCard.ApplyTheme(dark);
        _configCard.ApplyTheme(dark);
        foreach (DifficultyTile tile in _diffTiles) tile.ApplyTheme(dark);
        foreach (FluentCheckBox cb in new[] { _chkSame, _chkConflicts, _chkAutoNotes, _chkTimer })
        {
            cb.BackColor = t.Panel;
            cb.ForeColor = t.Text;
            cb.Accent = accent;
        }
        UpdateModeVisuals();
        PanelScroll.ApplyTheme(this, dark);
        Invalidate(true);
    }

    private float S => DeviceDpi / 96f;
    private int Px(float v) => (int)Math.Round(v * S);

    private void Arrange()
    {
        int viewW = Math.Max(Px(420), ClientSize.Width - SystemInformation.VerticalScrollBarWidth - Px(8));
        int maxW = Math.Min(viewW - Px(40), Px(780));
        int left = Math.Max(Px(20), (viewW - maxW) / 2);
        int scrollY = AutoScrollPosition.Y;
        int y = scrollY + Px(18);

        // Top bar
        int backW = Px(112), backH = Px(34);
        _backBtn.SetBounds(left, y, backW, backH);
        _heading.Location = new Point(left + backW + Px(14), y + (backH - _heading.PreferredHeight) / 2);
        int badgeW = Px(56), badgeH = Px(24);
        _versionBadge.SetBounds(_heading.Right + Px(10), y + (backH - badgeH) / 2, badgeW, badgeH);
        y += backH + Px(16);

        // Resume card (if saved game exists)
        if (_resumeCard.Visible)
        {
            int rh = Px(maxW < Px(520) ? 124 : 88);
            _resumeCard.SetBounds(left, y, maxW, rh);
            y += rh + Px(14);
        }

        // Main config card internal layout
        int pad = Px(18);
        int innerW = Math.Max(Px(260), maxW - pad * 2);
        int cy = pad;

        _modeLabel.Location = new Point(pad, cy);
        cy += _modeLabel.PreferredHeight + Px(8);

        int modeBtnW = Math.Min(Px(190), (innerW - Px(10)) / 2);
        int modeBtnH = Px(36);
        _modeClassic.SetBounds(pad, cy, modeBtnW, modeBtnH);
        _modeDaily.SetBounds(pad + modeBtnW + Px(10), cy, Math.Max(modeBtnW, Px(196)), modeBtnH);
        cy += modeBtnH + Px(18);

        if (!_dailyMode)
        {
            _diffLabel.Location = new Point(pad, cy);
            cy += _diffLabel.PreferredHeight + Px(8);

            int cols = innerW >= Px(520) ? 2 : 1;
            int gap = Px(10);
            int tileW = (innerW - gap * (cols - 1)) / cols;
            int tileH = Px(74);
            for (int i = 0; i < _diffTiles.Length; i++)
            {
                int r = i / cols, c = i % cols;
                _diffTiles[i].SetBounds(pad + c * (tileW + gap), cy + r * (tileH + gap), tileW, tileH);
            }
            int rows = (_diffTiles.Length + cols - 1) / cols;
            cy += rows * tileH + Math.Max(0, rows - 1) * gap + Px(18);
        }
        else
        {
            int infoH = TextRenderer.MeasureText(_dailyInfo.Text, _dailyInfo.Font, new Size(innerW, 0), TextFormatFlags.WordBreak).Height + Px(14);
            _dailyInfo.SetBounds(pad, cy, innerW, Math.Max(Px(44), infoH));
            cy += _dailyInfo.Height + Px(14);
        }

        _optsLabel.Location = new Point(pad, cy);
        cy += _optsLabel.PreferredHeight + Px(8);

        bool twoColOpts = innerW >= Px(460);
        FluentCheckBox[] opts = [_chkSame, _chkConflicts, _chkAutoNotes, _chkTimer];
        if (twoColOpts)
        {
            int colW = innerW / 2;
            int rowH = Px(30);
            for (int i = 0; i < opts.Length; i++)
                opts[i].Location = new Point(pad + (i % 2) * colW, cy + (i / 2) * rowH);
            cy += 2 * rowH + Px(14);
        }
        else
        {
            foreach (FluentCheckBox cb in opts)
            {
                cb.Location = new Point(pad, cy);
                cy += Px(28);
            }
            cy += Px(10);
        }

        int startW = Px(210), startH = Px(42);
        _startBtn.SetBounds(pad, cy, Math.Min(startW, innerW), startH);
        cy += startH + pad;

        _configCard.SetBounds(left, y, maxW, cy);
        y += cy + Px(24);
        AutoScrollMinSize = new Size(0, y - scrollY);
    }

    private sealed class RoundedPanel : Panel
    {
        private bool _dark = true;
        public RoundedPanel()
        {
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

    private sealed class ResumeBannerCard : Control
    {
        private readonly FluentButton _resume = new() { Name = "SudokuResumeBtn", Text = "Pokračovat ve hře", Primary = true };
        private readonly FluentButton _discard = new() { Name = "SudokuDiscardBtn", Text = "Zahodit" };
        private bool _dark = true;
        private string _detail = "";

        public event Action? ResumeClicked;
        public event Action? DiscardClicked;

        public ResumeBannerCard()
        {
            Name = "SudokuResumeCard";
            SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true);
            _resume.Click += (_, _) => ResumeClicked?.Invoke();
            _discard.Click += (_, _) => DiscardClicked?.Invoke();
            Controls.AddRange([_resume, _discard]);
            Layout += (_, _) => PlaceButtons();
        }

        public void UpdateSaved(SavedSudokuGame saved)
        {
            int filled = saved.Values.Count(v => v > 0);
            string kind = saved.DailyDate is { } d ? $"Denní výzva ({d:d. M. yyyy})" : SudokuEngine.DifficultyLabel(saved.Difficulty);
            string time = TimeSpan.FromSeconds(saved.ElapsedSeconds).ToString(@"mm\:ss");
            _detail = $"{kind}  ·  Čas {time}  ·  Vyplněno {filled}/81  ·  Chyby: {saved.Mistakes}";
            Invalidate();
        }

        public void ApplyTheme(bool dark)
        {
            _dark = dark;
            ControlTokens t = ControlTokens.For(dark);
            Color accent = BrandColors(dark).Accent;
            Color onAccent = dark ? ControlTokens.Dark.Canvas : Color.White;
            BackColor = t.Canvas;
            _resume.Primary = true; _resume.Accent = accent; _resume.BackColor = t.Panel; _resume.ForeColor = onAccent; _resume.Invalidate();
            _discard.Primary = false; _discard.Accent = accent; _discard.BackColor = t.Panel; _discard.ForeColor = t.Text; _discard.Invalidate();
            Invalidate();
        }

        private float S => DeviceDpi / 96f;
        private int Px(float v) => (int)Math.Round(v * S);

        private void PlaceButtons()
        {
            int btnH = Px(36), rw = Px(160), dw = Px(90), gap = Px(8);
            if (Width >= Px(520))
            {
                int y = (Height - btnH) / 2;
                _discard.SetBounds(Width - Px(16) - dw, y, dw, btnH);
                _resume.SetBounds(_discard.Left - gap - rw, y, rw, btnH);
            }
            else
            {
                int y = Height - Px(14) - btnH;
                _resume.SetBounds(Px(16), y, rw, btnH);
                _discard.SetBounds(Px(16) + rw + gap, y, dw, btnH);
            }
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            Graphics g = e.Graphics;
            ControlTokens t = ControlTokens.For(_dark);
            var (accent, ink) = BrandColors(_dark);
            float s = S;
            g.Clear(BackColor);
            g.SmoothingMode = SmoothingMode.AntiAlias;
            g.TextRenderingHint = System.Drawing.Text.TextRenderingHint.ClearTypeGridFit;

            RectangleF rect = new(0.5f, 0.5f, Width - 1, Height - 1);
            using var path = Rounded(rect, 10 * s);
            using var bg = new SolidBrush(Blend(t.Panel, accent, _dark ? 14 : 8));
            using var pen = new Pen(accent, 1.5f * s);
            g.FillPath(bg, path);
            g.DrawPath(pen, path);

            float maxTextW = Width >= Px(520) ? Width - Px(290) : Width - Px(32);
            using var tf = new Font("Segoe UI", 14.5f * s, FontStyle.Bold, GraphicsUnit.Pixel);
            using var df = new Font("Segoe UI", 12.5f * s, FontStyle.Regular, GraphicsUnit.Pixel);
            using var ab = new SolidBrush(ink);
            using var tb = new SolidBrush(t.Text);
            g.DrawString("Máte rozehranou partii", tf, ab, new RectangleF(16 * s, 14 * s, maxTextW, 22 * s));
            g.DrawString(_detail, df, tb, new RectangleF(16 * s, 40 * s, maxTextW, 22 * s));
        }
    }

    private sealed class DifficultyTile : Control
    {
        private readonly string _title;
        private readonly string _desc;
        private string _stats = "";
        private bool _selected;
        private bool _hovered;
        private bool _dark = true;

        public SudokuDifficulty Difficulty { get; }
        public event Action<SudokuDifficulty>? Clicked;

        [System.ComponentModel.DesignerSerializationVisibility(System.ComponentModel.DesignerSerializationVisibility.Hidden)]
        public bool Selected
        {
            get => _selected;
            set { if (_selected != value) { _selected = value; Invalidate(); } }
        }

        public DifficultyTile(SudokuDifficulty difficulty, string name, string title, string desc)
        {
            Difficulty = difficulty;
            Name = name;
            AccessibleName = $"Obtížnost {title}";
            AccessibleRole = AccessibleRole.RadioButton;
            _title = title;
            _desc = desc;
            TabStop = true;
            Cursor = Cursors.Hand;
            SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true);
        }

        public void UpdateStats(DifficultyStats s)
        {
            string best = s.BestSeconds is { } b ? TimeSpan.FromSeconds(b).ToString(@"mm\:ss") : "–";
            _stats = $"Výhry: {s.Won}  ·  Nejlepší: {best}";
            Invalidate();
        }

        public void ApplyTheme(bool dark) { _dark = dark; BackColor = ControlTokens.For(dark).Panel; Invalidate(); }
        protected override void OnMouseEnter(EventArgs e) { base.OnMouseEnter(e); _hovered = true; Invalidate(); }
        protected override void OnMouseLeave(EventArgs e) { base.OnMouseLeave(e); _hovered = false; Invalidate(); }
        protected override void OnClick(EventArgs e) { base.OnClick(e); Clicked?.Invoke(Difficulty); }
        protected override void OnKeyDown(KeyEventArgs e)
        {
            base.OnKeyDown(e);
            if (e.KeyCode is Keys.Enter or Keys.Space) { Clicked?.Invoke(Difficulty); e.Handled = true; }
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            Graphics g = e.Graphics;
            ControlTokens t = ControlTokens.For(_dark);
            var (accent, ink) = BrandColors(_dark);
            float s = DeviceDpi / 96f;

            g.Clear(BackColor);
            g.SmoothingMode = SmoothingMode.AntiAlias;
            g.TextRenderingHint = System.Drawing.Text.TextRenderingHint.ClearTypeGridFit;

            RectangleF rect = new(1, 1, Width - 2, Height - 2);
            using var path = Rounded(rect, 8 * s);
            Color fill = _selected ? Blend(t.Raised, accent, _dark ? 22 : 12) : _hovered ? Blend(t.Raised, t.Text, 6) : t.Raised;
            using var bg = new SolidBrush(fill);
            using var pen = new Pen(_selected ? accent : t.Border, _selected ? 2f * s : 1f);
            g.FillPath(bg, path);
            g.DrawPath(pen, path);

            using var tf = new Font("Segoe UI", 14f * s, FontStyle.Bold, GraphicsUnit.Pixel);
            using var df = new Font("Segoe UI", 11.5f * s, FontStyle.Regular, GraphicsUnit.Pixel);
            using var sf = new Font("Segoe UI", 11f * s, FontStyle.Regular, GraphicsUnit.Pixel);
            using var tb = new SolidBrush(_selected ? ink : t.Text);
            using var mb = new SolidBrush(t.Muted);

            g.DrawString(_title, tf, tb, new RectangleF(12 * s, 8 * s, Width - 24 * s, 20 * s));
            g.DrawString(_desc, df, mb, new RectangleF(12 * s, 30 * s, Width - 24 * s, 18 * s));
            g.DrawString(_stats, sf, mb, new RectangleF(12 * s, 49 * s, Width - 24 * s, 16 * s));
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

    private sealed class VersionPill : Control
    {
        private bool _dark = true;
        private Color _accent, _ink;

        public VersionPill(string name, string text)
        {
            Name = name;
            Text = text;
            SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true);
        }

        public void ApplyTheme(bool dark, Color accent, Color ink)
        {
            _dark = dark;
            _accent = accent;
            _ink = ink;
            BackColor = ControlTokens.For(dark).Canvas;
            Invalidate();
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            Graphics g = e.Graphics;
            g.Clear(BackColor);
            g.SmoothingMode = SmoothingMode.AntiAlias;
            g.TextRenderingHint = System.Drawing.Text.TextRenderingHint.ClearTypeGridFit;
            float s = DeviceDpi / 96f;
            RectangleF r = new(0.5f, 0.5f, Width - 1f, Height - 1f);
            using var path = Rounded(r, r.Height / 2f);
            using var bg = new SolidBrush(Color.FromArgb(_dark ? 34 : 24, _accent));
            using var border = new Pen(Color.FromArgb(_dark ? 115 : 95, _accent), 1f * s);
            g.FillPath(bg, path);
            g.DrawPath(border, path);
            using var font = new Font("Segoe UI", 11f * s, FontStyle.Bold, GraphicsUnit.Pixel);
            using var tb = new SolidBrush(_ink.IsEmpty ? _accent : _ink);
            using var fmt = new StringFormat { Alignment = StringAlignment.Center, LineAlignment = StringAlignment.Center };
            g.DrawString(Text, font, tb, r, fmt);
        }
    }
}
