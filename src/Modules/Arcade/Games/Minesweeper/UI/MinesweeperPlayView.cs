using System.Drawing.Drawing2D;
using RadimHub.Controls;
using RadimHub.Modules.Arcade.Common;

namespace RadimHub.Modules.Arcade.Minesweeper.UI;

/// <summary>Premium Minesweeper gameplay view matching Sudoku 0.4.0: ambient stage, theme picker, HUD, 3D board and vector icon dock.</summary>
internal sealed class MinesweeperPlayView : Panel
{
    private readonly Panel _topBar = new() { Name = "MinesTopBar", Dock = DockStyle.Top };
    private readonly FluentButton _backBtn = new() { Name = "MinesBackToSetup", Text = "← Zpět" };
    private readonly Label _heading = new() { Name = "MinesHeading", AutoSize = true, UseMnemonic = false };
    private readonly Label _timerLabel = new() { Name = "MinesTimer", AutoSize = true, UseMnemonic = false };
    private readonly FluentButton _pauseBtn = new() { Name = "MinesPause", Text = "Pauza" };
    private readonly FluentButton _themeBtn = new() { Name = "MinesThemeBtn", Text = "Vzhled ▾" };
    private readonly FluentButton _newSetupBtn = new() { Name = "MinesNewSetupBtn", Text = "Nová hra…" };

    private readonly ContextMenuStrip _themeMenu = new();
    private readonly List<(string Id, ToolStripMenuItem Item)> _themeItems = [];

    private readonly ArcadeStagePanel _stage = new() { Name = "MinesArena", Dock = DockStyle.Fill };
    private readonly MinesHudStrip _hud = new();
    private readonly MinesweeperBoardControl _board = new();
    private readonly MinesIconDock _dock = new();

    private MinesweeperGame? _game;
    private string _boardTheme = ArcadeVisualThemes.ObsidianId;
    private bool _dark = true;

    public MinesweeperBoardControl Board => _board;

    public event Action? BackToSetupRequested;
    public event Action<int>? CellRevealRequested;
    public event Action<int>? CellFlagRequested;
    public event Action<int>? CellChordRequested;
    public event Action? ToggleFlagModeRequested;
    public event Action? HintRequested;
    public event Action? RestartRequested;
    public event Action? PauseToggleRequested;
    public event Action<string>? BoardThemeChanged;

    public MinesweeperPlayView()
    {
        Name = "MinesweeperPlayView";
        Dock = DockStyle.Fill;
        DoubleBuffered = true;

        _heading.Font = new Font("Segoe UI", 12.5f, FontStyle.Bold);
        _timerLabel.Font = new Font("Segoe UI", 13.5f, FontStyle.Bold);

        foreach (var (id, label, swatch) in ArcadeVisualThemes.All)
        {
            var mi = new ToolStripMenuItem(label) { Image = ArcadeVisualThemes.CreateSwatchIcon(swatch) };
            string captured = id;
            mi.Click += (_, _) => SelectBoardTheme(captured);
            _themeItems.Add((id, mi));
            _themeMenu.Items.Add(mi);
        }

        _backBtn.Click += (_, _) => BackToSetupRequested?.Invoke();
        _newSetupBtn.Click += (_, _) => BackToSetupRequested?.Invoke();
        _pauseBtn.Click += (_, _) => PauseToggleRequested?.Invoke();
        _themeBtn.Click += (_, _) => _themeMenu.Show(_themeBtn, new Point(0, _themeBtn.Height));
        _themeMenu.Closed += (_, _) => BeginInvoke(() => { if (!IsDisposed && Visible) _board.Focus(); });

        _topBar.Controls.AddRange([_backBtn, _heading, _timerLabel, _pauseBtn, _themeBtn, _newSetupBtn]);
        _topBar.Layout += (_, _) => LayoutTopBar();

        _board.CellLeftClicked += idx => CellRevealRequested?.Invoke(idx);
        _board.CellRightClicked += idx => CellFlagRequested?.Invoke(idx);
        _board.CellChordClicked += idx => CellChordRequested?.Invoke(idx);
        _board.PauseToggleRequested += () => PauseToggleRequested?.Invoke();
        _board.ToggleFlagModeRequested += () => ToggleFlagModeRequested?.Invoke();
        _board.HintRequested += () => HintRequested?.Invoke();

        _dock.FlagModeClicked += () => ToggleFlagModeRequested?.Invoke();
        _dock.HintClicked += () => HintRequested?.Invoke();
        _dock.RestartClicked += () => RestartRequested?.Invoke();

        _stage.FocusBoard = _board;
        _stage.Controls.AddRange([_hud, _board, _dock]);
        _stage.Layout += (_, _) => LayoutStage();

        Controls.Add(_stage);
        Controls.Add(_topBar);
    }

    public void Bind(MinesweeperGame game, string boardTheme)
    {
        _game = game;
        _boardTheme = ArcadeVisualThemes.Normalize(boardTheme);
        _board.Game = game;
        ApplyVisualTheme();
        RefreshState();
    }

    internal void SelectBoardTheme(string themeId)
    {
        string normalized = ArcadeVisualThemes.Normalize(themeId);
        if (_boardTheme == normalized) return;
        _boardTheme = normalized;
        ApplyVisualTheme();
        BoardThemeChanged?.Invoke(normalized);
    }

    public void RefreshTimerOnly()
    {
        if (_game is null) return;
        _timerLabel.Text = FormatTime(_game.ElapsedSeconds);
    }

    public void RefreshState()
    {
        if (_game is null) return;
        var spec = MinesweeperInfo.Spec(_game.Difficulty);
        _heading.Text = $"Hledání min · {spec.Label}";
        _timerLabel.Text = FormatTime(_game.ElapsedSeconds);
        _pauseBtn.Text = _game.Paused ? "Pokračovat" : "Pauza";
        _pauseBtn.Enabled = !_game.IsFinished;
        _hud.UpdateState(_game);
        _dock.UpdateState(_game);
        _board.Invalidate();
        LayoutTopBar();
    }

    public void ApplyTheme(bool dark, string? boardTheme = null)
    {
        _dark = dark;
        if (boardTheme is not null) _boardTheme = ArcadeVisualThemes.Normalize(boardTheme);
        ApplyVisualTheme();
    }

    private void ApplyVisualTheme()
    {
        ControlTokens t = ControlTokens.For(_dark);
        ArcadeVisualPalette pal = ArcadeVisualThemes.Resolve(_boardTheme, _dark);
        BackColor = pal.StageBottom;
        _topBar.BackColor = t.Panel;
        _heading.ForeColor = _timerLabel.ForeColor = t.Text;

        _themeBtn.Text = $"Vzhled: {ArcadeVisualThemes.LabelFor(_boardTheme)} ▾";
        foreach (var (id, mi) in _themeItems) mi.Checked = id == _boardTheme;

        void Style(FluentButton b, bool primary)
        {
            b.Primary = primary;
            b.Accent = pal.Accent;
            b.BackColor = t.Panel;
            b.ForeColor = primary ? pal.OnAccent : t.Text;
            b.Invalidate();
        }
        Style(_backBtn, false);
        Style(_pauseBtn, false);
        Style(_themeBtn, false);
        Style(_newSetupBtn, true);

        _themeMenu.Renderer = new ToolStripProfessionalRenderer(new ArcadeMenuColors(t, pal.Accent));
        _themeMenu.BackColor = t.Panel;
        _themeMenu.ForeColor = t.Text;
        foreach (ToolStripItem item in _themeMenu.Items) item.ForeColor = t.Text;

        _stage.ApplyTheme(_dark, _boardTheme);
        _hud.ApplyTheme(_dark, _boardTheme);
        _board.ApplyTheme(_dark, _boardTheme);
        _dock.ApplyTheme(_dark, _boardTheme);
        LayoutTopBar();
        Invalidate(true);
    }

    private float S => DeviceDpi / 96f;
    private int Px(float v) => (int)Math.Round(v * S);

    protected override void OnSizeChanged(EventArgs e)
    {
        base.OnSizeChanged(e);
        _topBar.Height = Px(Width < Px(720) ? 90 : 54);
    }

    private void LayoutTopBar()
    {
        int w = _topBar.ClientSize.Width, pad = Px(14), ctrlH = Px(34);
        bool twoRows = w < Px(720);
        int row1Y = twoRows ? Px(8) : (_topBar.Height - ctrlH) / 2;
        _backBtn.SetBounds(pad, row1Y, Px(74), ctrlH);
        _heading.Location = new Point(_backBtn.Right + Px(12), row1Y + (ctrlH - _heading.PreferredHeight) / 2);

        int themeW = Math.Max(Px(122), TextRenderer.MeasureText(_themeBtn.Text, _themeBtn.Font).Width + Px(24));
        int newW = Px(92), pauseW = Px(84);

        if (!twoRows)
        {
            int right = w - pad;
            _newSetupBtn.SetBounds(right - newW, row1Y, newW, ctrlH); right -= newW + Px(8);
            _themeBtn.SetBounds(right - themeW, row1Y, themeW, ctrlH); right -= themeW + Px(8);
            _pauseBtn.SetBounds(right - pauseW, row1Y, pauseW, ctrlH); right -= pauseW + Px(12);
            int tw = Math.Max(Px(52), _timerLabel.PreferredWidth);
            _timerLabel.Location = new Point(right - tw, row1Y + (ctrlH - _timerLabel.PreferredHeight) / 2);
        }
        else
        {
            int right = w - pad;
            _pauseBtn.SetBounds(right - pauseW, row1Y, pauseW, ctrlH); right -= pauseW + Px(10);
            int tw = Math.Max(Px(52), _timerLabel.PreferredWidth);
            _timerLabel.Location = new Point(right - tw, row1Y + (ctrlH - _timerLabel.PreferredHeight) / 2);
            int row2Y = row1Y + ctrlH + Px(6);
            _themeBtn.SetBounds(pad, row2Y, themeW, ctrlH);
            _newSetupBtn.SetBounds(_themeBtn.Right + Px(8), row2Y, newW, ctrlH);
        }
    }

    private void LayoutStage()
    {
        int w = _stage.ClientSize.Width, h = _stage.ClientSize.Height;
        int padX = Px(16), padY = Px(10);
        int hudH = Px(34), dockH = Px(58);
        int availW = Math.Max(Px(260), w - padX * 2);
        int availH = Math.Max(Px(220), h - hudH - dockH - Px(12) - padY * 2);

        // Compute ideal board control size based on cols/rows ratio
        float aspect = _game is not null ? (float)_game.Cols / _game.Rows : 1f;
        int boardW, boardH;
        if (availW / aspect <= availH)
        {
            boardW = Math.Min(availW, Px(aspect > 1.2f ? 840 : 580));
            boardH = Math.Min(availH, (int)Math.Round(boardW / aspect));
        }
        else
        {
            boardH = Math.Min(availH, Px(580));
            boardW = Math.Min(availW, (int)Math.Round(boardH * aspect));
        }
        boardW = Math.Max(Px(240), boardW);
        boardH = Math.Max(Px(220), boardH);

        int hudW = Math.Min(availW, Math.Max(boardW - Px(28), Px(380)));
        int dockW = Math.Min(availW, Px(340));
        int totalH = hudH + Px(4) + boardH + Px(6) + dockH;
        int top = Math.Max(padY, (h - totalH) / 2);

        _hud.SetBounds((w - hudW) / 2, top, hudW, hudH);
        _board.SetBounds((w - boardW) / 2, top + hudH + Px(4), boardW, boardH);
        _dock.SetBounds((w - dockW) / 2, _board.Bottom + Px(6), dockW, dockH);
        _stage.Invalidate();
    }

    private static string FormatTime(int sec)
    {
        var ts = TimeSpan.FromSeconds(Math.Max(0, sec));
        return ts.TotalHours >= 1 ? ts.ToString(@"h\:mm\:ss") : ts.ToString(@"mm\:ss");
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing)
        {
            foreach (var (_, mi) in _themeItems) mi.Image?.Dispose();
            _themeMenu.Dispose();
        }
        base.Dispose(disposing);
    }

    private sealed class MinesHudStrip : Control
    {
        private MinesweeperGame? _game;
        private bool _dark = true;
        private string _theme = ArcadeVisualThemes.ObsidianId;

        public MinesHudStrip()
        {
            SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer |
                ControlStyles.ResizeRedraw | ControlStyles.SupportsTransparentBackColor, true);
            BackColor = Color.Transparent;
        }

        public void UpdateState(MinesweeperGame? g) { _game = g; Invalidate(); }
        public void ApplyTheme(bool dark, string theme) { _dark = dark; _theme = ArcadeVisualThemes.Normalize(theme); Invalidate(); }

        protected override void OnPaint(PaintEventArgs e)
        {
            if (_game is null) return;
            Graphics g = e.Graphics;
            ArcadeVisualPalette pal = ArcadeVisualThemes.Resolve(_theme, _dark);
            float s = DeviceDpi / 96f;
            g.SmoothingMode = SmoothingMode.AntiAlias;
            g.TextRenderingHint = System.Drawing.Text.TextRenderingHint.ClearTypeGridFit;

            float pillH = Math.Min(Height - 4f * s, 26f * s);
            float pillY = (Height - pillH) / 2f;
            using var boldF = new Font("Segoe UI", 11.2f * s, FontStyle.Bold, GraphicsUnit.Pixel);
            using var vCenter = new StringFormat { Alignment = StringAlignment.Near, LineAlignment = StringAlignment.Center };
            using var center = new StringFormat { Alignment = StringAlignment.Center, LineAlignment = StringAlignment.Center };

            // Left: Difficulty pill
            var spec = MinesweeperInfo.Spec(_game.Difficulty);
            int dots = (int)_game.Difficulty + 1;
            float lw = g.MeasureString(spec.Label, boldF).Width;
            float badgeW = lw + 46f * s;
            RectangleF badge = new(0, pillY, badgeW, pillH);
            using (var bp = ArcadeVisualThemes.Rounded(badge, pillH / 2f))
            using (var bg = new SolidBrush(ArcadeVisualThemes.Alpha(pal.Accent, pal.IsLightBoard ? 24 : 34)))
            using (var pen = new Pen(ArcadeVisualThemes.Alpha(pal.Accent, 110), 1f * s))
            {
                g.FillPath(bg, bp);
                g.DrawPath(pen, bp);
            }
            using (var tb = new SolidBrush(pal.IsLightBoard ? pal.Accent : pal.AccentSoft))
                g.DrawString(spec.Label, boldF, tb, new RectangleF(10f * s, pillY, lw + 4f, pillH), vCenter);
            float dotX = 10f * s + lw + 6f * s;
            float dotSz = 5.5f * s;
            for (int k = 0; k < 3; k++)
            {
                using var db = new SolidBrush(k < dots ? pal.Accent : ArcadeVisualThemes.Alpha(pal.SurfaceMuted, 95));
                g.FillEllipse(db, dotX + k * (dotSz + 3f * s), pillY + (pillH - dotSz) / 2f, dotSz, dotSz);
            }

            // Middle: Remaining mines counter with mine icon
            float mx = badge.Right + 12f * s;
            bool overFlag = _game.RemainingMines < 0;
            ArcadeVisualThemes.DrawIcon(g, ArcadeIconKind.Mine, new RectangleF(mx, pillY + (pillH - 14f * s) / 2f, 14f * s, 14f * s),
                overFlag ? pal.ErrorInk : pal.Accent, s * 0.85f);
            using (var mb = new SolidBrush(overFlag ? pal.ErrorInk : pal.SurfaceText))
                g.DrawString($"Miny: {_game.RemainingMines}", boldF, mb, new RectangleF(mx + 18f * s, pillY, 96f * s, pillH), vCenter);

            // Right: Safe cells progress bar + counter
            string prog = $"{_game.RevealedCount} / {_game.SafeCells}";
            float pw = g.MeasureString(prog, boldF).Width;
            float barW = Math.Clamp(Width * 0.24f, 64f * s, 128f * s);
            float trackX = Width - (barW + pw + 14f * s);
            if (trackX > mx + 92f * s)
            {
                float trackH = 7f * s;
                RectangleF track = new(trackX, pillY + (pillH - trackH) / 2f, barW, trackH);
                using (var tp = ArcadeVisualThemes.Rounded(track, trackH / 2f))
                using (var tb = new SolidBrush(ArcadeVisualThemes.Alpha(pal.SurfaceBorder, 125)))
                    g.FillPath(tb, tp);
                float pct = Math.Clamp((float)_game.RevealedCount / Math.Max(1, _game.SafeCells), 0f, 1f);
                if (pct > 0f)
                {
                    RectangleF fill = new(track.X, track.Y, Math.Max(trackH, track.Width * pct), track.Height);
                    using var fp = ArcadeVisualThemes.Rounded(fill, trackH / 2f);
                    using var fb = new LinearGradientBrush(fill, pal.Accent, pal.AccentSoft, 0f);
                    g.FillPath(fb, fp);
                }
            }
            using (var pb = new SolidBrush(pal.SurfaceText))
                g.DrawString(prog, boldF, pb, new RectangleF(Width - pw - 6f * s, pillY, pw + 6f * s, pillH), center);
        }
    }

    private sealed class MinesIconDock : Control
    {
        private readonly (string Label, ArcadeIconKind Icon)[] _items =
        [
            ("Vlaječka (F)", ArcadeIconKind.Flag),
            ("Nápověda", ArcadeIconKind.Hint),
            ("Restart", ArcadeIconKind.Restart)
        ];
        private readonly Rectangle[] _rects = new Rectangle[3];
        private MinesweeperGame? _game;
        private bool _dark = true;
        private string _theme = ArcadeVisualThemes.ObsidianId;
        private int _hover = -1;

        public event Action? FlagModeClicked;
        public event Action? HintClicked;
        public event Action? RestartClicked;

        public MinesIconDock()
        {
            Name = "MinesActionBar";
            Cursor = Cursors.Hand;
            SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer |
                ControlStyles.ResizeRedraw | ControlStyles.SupportsTransparentBackColor, true);
            BackColor = Color.Transparent;
        }

        public void UpdateState(MinesweeperGame? g) { _game = g; Invalidate(); }
        public void ApplyTheme(bool dark, string theme) { _dark = dark; _theme = ArcadeVisualThemes.Normalize(theme); Invalidate(); }

        protected override void OnResize(EventArgs e)
        {
            base.OnResize(e);
            float s = DeviceDpi / 96f;
            int padX = (int)(10 * s), padY = (int)(5 * s), gap = (int)(8 * s);
            int w = Math.Max(140, Width - padX * 2);
            int iw = (w - gap * 2) / 3;
            int ih = Math.Max(32, Height - padY * 2);
            for (int i = 0; i < 3; i++)
                _rects[i] = new Rectangle(padX + i * (iw + gap), padY, iw, ih);
        }

        private int Hit(Point p) { for (int i = 0; i < 3; i++) if (_rects[i].Contains(p)) return i; return -1; }
        protected override void OnMouseMove(MouseEventArgs e) { base.OnMouseMove(e); int h = Hit(e.Location); if (h != _hover) { _hover = h; Invalidate(); } }
        protected override void OnMouseLeave(EventArgs e) { base.OnMouseLeave(e); if (_hover != -1) { _hover = -1; Invalidate(); } }
        protected override void OnMouseDown(MouseEventArgs e)
        {
            base.OnMouseDown(e);
            if (e.Button != MouseButtons.Left) return;
            switch (Hit(e.Location))
            {
                case 0: FlagModeClicked?.Invoke(); break;
                case 1: HintClicked?.Invoke(); break;
                case 2: RestartClicked?.Invoke(); break;
            }
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            Graphics g = e.Graphics;
            ArcadeVisualPalette pal = ArcadeVisualThemes.Resolve(_theme, _dark);
            float s = DeviceDpi / 96f;
            g.SmoothingMode = SmoothingMode.AntiAlias;
            g.TextRenderingHint = System.Drawing.Text.TextRenderingHint.ClearTypeGridFit;

            RectangleF dock = new(1, 1, Width - 2, Height - 3);
            using (var dp = ArcadeVisualThemes.Rounded(dock, 14f * s))
            using (var bg = new LinearGradientBrush(dock, pal.SurfaceTop, pal.SurfaceBottom, 90f))
            using (var pen = new Pen(pal.SurfaceBorder, 1f * s))
            {
                g.FillPath(bg, dp);
                g.DrawPath(pen, dp);
            }

            using var lblF = new Font("Segoe UI", 10.5f * s, FontStyle.Bold, GraphicsUnit.Pixel);
            using var badgeF = new Font("Segoe UI", 8.2f * s, FontStyle.Bold, GraphicsUnit.Pixel);
            using var center = new StringFormat { Alignment = StringAlignment.Center, LineAlignment = StringAlignment.Center };

            for (int i = 0; i < 3; i++)
            {
                Rectangle r = _rects[i];
                bool enabled = _game is not null && (i == 2 || (!_game.Paused && !_game.IsFinished));
                bool active = i == 0 && _game?.FlagMode == true;
                bool hover = i == _hover && enabled;

                if (active)
                {
                    using var p = ArcadeVisualThemes.Rounded(r, 10f * s);
                    using var bg = new LinearGradientBrush(r, pal.AccentSoft, pal.Accent, 90f);
                    g.FillPath(bg, p);
                }
                else if (hover)
                {
                    using var p = ArcadeVisualThemes.Rounded(r, 10f * s);
                    using var bg = new SolidBrush(ArcadeVisualThemes.Alpha(pal.Accent, 30));
                    using var pen = new Pen(ArcadeVisualThemes.Alpha(pal.Accent, 95), 1f * s);
                    g.FillPath(bg, p);
                    g.DrawPath(pen, p);
                }

                Color ic = active ? pal.OnAccent : !enabled ? ArcadeVisualThemes.Alpha(pal.SurfaceMuted, 90) : hover ? pal.Accent : pal.SurfaceText;
                Color tc = active ? pal.OnAccent : !enabled ? ArcadeVisualThemes.Alpha(pal.SurfaceMuted, 90) : hover ? pal.Accent : pal.SurfaceMuted;
                float iconSz = 19f * s;
                ArcadeVisualThemes.DrawIcon(g, _items[i].Icon, new RectangleF(r.Left + (r.Width - iconSz) / 2f, r.Top + 6f * s, iconSz, iconSz), ic, s);
                using var tb = new SolidBrush(tc);
                g.DrawString(_items[i].Label, lblF, tb, new RectangleF(r.Left, r.Bottom - 18f * s, r.Width, 16f * s), center);

                if (active)
                {
                    RectangleF pill = new(r.Right - 27f * s, r.Top + 3f * s, 23f * s, 12f * s);
                    using var op = ArcadeVisualThemes.Rounded(pill, 6f * s);
                    using var ob = new SolidBrush(ArcadeVisualThemes.Alpha(pal.OnAccent, 38));
                    using var ot = new SolidBrush(pal.OnAccent);
                    g.FillPath(ob, op);
                    g.DrawString("ZAP", badgeF, ot, pill, center);
                }
            }
        }
    }
}
