using System.Drawing.Drawing2D;
using RadimHub.Controls;
using RadimHub.Modules.Arcade.Common;

namespace RadimHub.Modules.Arcade.Memory.UI;

/// <summary>Premium Pexeso gameplay view: glowing stage, 4 switchable themes, combo HUD, 3D card board and icon dock.</summary>
internal sealed class MemoryPlayView : Panel
{
    private readonly Panel _topBar = new() { Name = "MemoryTopBar", Dock = DockStyle.Top };
    private readonly FluentButton _backBtn = new() { Name = "MemoryBackToSetup", Text = "← Zpět" };
    private readonly Label _heading = new() { Name = "MemoryHeading", AutoSize = true, UseMnemonic = false };
    private readonly Label _timerLabel = new() { Name = "MemoryTimer", AutoSize = true, UseMnemonic = false };
    private readonly FluentButton _pauseBtn = new() { Name = "MemoryPause", Text = "Pauza" };
    private readonly FluentButton _themeBtn = new() { Name = "MemoryThemeBtn", Text = "Vzhled ▾" };
    private readonly FluentButton _newSetupBtn = new() { Name = "MemoryNewSetupBtn", Text = "Nová hra…" };

    private readonly ContextMenuStrip _themeMenu = new();
    private readonly List<(string Id, ToolStripMenuItem Item)> _themeItems = [];

    private readonly ArcadeStagePanel _stage = new() { Name = "MemoryArena", Dock = DockStyle.Fill };
    private readonly MemoryHudStrip _hud = new();
    private readonly MemoryBoardControl _board = new();
    private readonly MemoryDock _dock = new();

    private MemoryGame? _game;
    private string _boardTheme = ArcadeVisualThemes.ObsidianId;
    private bool _dark = true;

    public MemoryBoardControl Board => _board;

    public event Action? BackToSetupRequested;
    public event Action<int>? CardClicked;
    public event Action? HintRequested;
    public event Action? RestartRequested;
    public event Action? PauseToggleRequested;
    public event Action<string>? BoardThemeChanged;

    public MemoryPlayView()
    {
        Name = "MemoryPlayView";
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

        _board.CardClicked += idx => CardClicked?.Invoke(idx);
        _board.PauseToggleRequested += () => PauseToggleRequested?.Invoke();
        _board.HintRequested += () => HintRequested?.Invoke();

        _dock.HintClicked += () => HintRequested?.Invoke();
        _dock.RestartClicked += () => RestartRequested?.Invoke();

        _stage.FocusBoard = _board;
        _stage.Controls.AddRange([_hud, _board, _dock]);
        _stage.Layout += (_, _) => LayoutStage();

        Controls.Add(_stage);
        Controls.Add(_topBar);
    }

    public void Bind(MemoryGame game, string boardTheme)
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
        var spec = MemoryInfo.Spec(_game.Size);
        _heading.Text = $"Pexeso · {spec.Label}";
        _timerLabel.Text = FormatTime(_game.ElapsedSeconds);
        _pauseBtn.Text = _game.Paused ? "Pokračovat" : "Pauza";
        _pauseBtn.Enabled = !_game.Completed;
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
            b.Primary = primary; b.Accent = pal.Accent; b.BackColor = t.Panel; b.ForeColor = primary ? pal.OnAccent : t.Text; b.Invalidate();
        }
        Style(_backBtn, false);
        Style(_pauseBtn, false);
        Style(_themeBtn, false);
        Style(_newSetupBtn, true);

        _themeMenu.Renderer = new ToolStripProfessionalRenderer(new ArcadeMenuColors(t, pal.Accent));
        _themeMenu.BackColor = t.Panel; _themeMenu.ForeColor = t.Text;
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
        bool compact = h < Px(420);
        int padX = Px(compact ? 10 : 16), padY = Px(compact ? 5 : 10);
        int hudH = Px(compact ? 28 : 34), dockH = Px(compact ? 48 : 58);
        int gap1 = Px(compact ? 2 : 4), gap2 = Px(compact ? 3 : 6);
        int availW = Math.Max(Px(220), w - padX * 2);
        int availH = Math.Max(Px(160), h - hudH - dockH - gap1 - gap2 - padY * 2);

        int boardW = Math.Min(availW, Px(740));
        int boardH = Math.Min(availH, Px(580));
        int hudW = Math.Min(availW, Math.Max(boardW - Px(36), Px(340)));
        int dockW = Math.Min(availW, Px(250));
        int totalH = hudH + gap1 + boardH + gap2 + dockH;
        int top = Math.Max(padY, (h - totalH) / 2);

        _hud.SetBounds((w - hudW) / 2, top, hudW, hudH);
        _board.SetBounds((w - boardW) / 2, top + hudH + gap1, boardW, boardH);
        _dock.SetBounds((w - dockW) / 2, _board.Bottom + gap2, dockW, dockH);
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

    private sealed class MemoryHudStrip : Control
    {
        private MemoryGame? _game;
        private bool _dark = true;
        private string _theme = ArcadeVisualThemes.ObsidianId;

        public MemoryHudStrip()
        {
            SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer |
                ControlStyles.ResizeRedraw | ControlStyles.SupportsTransparentBackColor, true);
            BackColor = Color.Transparent;
        }

        public void UpdateState(MemoryGame? g) { _game = g; Invalidate(); }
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
            using var subF = new Font("Segoe UI", 11f * s, FontStyle.Regular, GraphicsUnit.Pixel);
            using var vCenter = new StringFormat { Alignment = StringAlignment.Near, LineAlignment = StringAlignment.Center };
            using var center = new StringFormat { Alignment = StringAlignment.Center, LineAlignment = StringAlignment.Center };

            // Left: Deck badge
            string deck = MemoryInfo.DeckLabel(_game.Deck);
            float dw = g.MeasureString(deck, boldF).Width;
            RectangleF badge = new(0, pillY, dw + 20f * s, pillH);
            using (var bp = ArcadeVisualThemes.Rounded(badge, pillH / 2f))
            using (var bg = new SolidBrush(ArcadeVisualThemes.Alpha(pal.Accent, pal.IsLightBoard ? 24 : 34)))
            using (var pen = new Pen(ArcadeVisualThemes.Alpha(pal.Accent, 110), 1f * s))
            {
                g.FillPath(bg, bp);
                g.DrawPath(pen, bp);
            }
            using (var tb = new SolidBrush(pal.IsLightBoard ? pal.Accent : pal.AccentSoft))
                g.DrawString(deck, boldF, tb, badge, center);

            // Middle: Moves + Combo streak badge
            float x = badge.Right + 12f * s;
            string movesTxt = $"Tahy: {_game.Moves}";
            float mw = g.MeasureString(movesTxt, subF).Width;
            using (var mb = new SolidBrush(pal.SurfaceMuted))
                g.DrawString(movesTxt, subF, mb, new RectangleF(x, pillY, mw + 6f, pillH), vCenter);

            if (_game.CurrentStreak >= 2)
            {
                string combo = $"Série ×{_game.CurrentStreak}";
                float cw = g.MeasureString(combo, boldF).Width + 14f * s;
                RectangleF cr = new(x + mw + 10f * s, pillY + 2f * s, cw, pillH - 4f * s);
                using var cp = ArcadeVisualThemes.Rounded(cr, cr.Height / 2f);
                using var cbg = new SolidBrush(ArcadeVisualThemes.Alpha(pal.SuccessInk, 45));
                using var ctx = new SolidBrush(pal.SuccessInk);
                g.FillPath(cbg, cp);
                g.DrawString(combo, boldF, ctx, cr, center);
            }

            // Right: Pairs progress bar + counter
            string prog = $"Páry {_game.MatchedPairs} / {_game.TotalPairs}";
            float pw = g.MeasureString(prog, boldF).Width;
            float barW = Math.Clamp(Width * 0.22f, 64f * s, 120f * s);
            float trackX = Width - (barW + pw + 14f * s);
            if (trackX > x + mw + 90f * s)
            {
                float trackH = 7f * s;
                RectangleF track = new(trackX, pillY + (pillH - trackH) / 2f, barW, trackH);
                using (var tp = ArcadeVisualThemes.Rounded(track, trackH / 2f))
                using (var tb = new SolidBrush(ArcadeVisualThemes.Alpha(pal.SurfaceBorder, 125)))
                    g.FillPath(tb, tp);
                float pct = Math.Clamp((float)_game.MatchedPairs / Math.Max(1, _game.TotalPairs), 0f, 1f);
                if (pct > 0f)
                {
                    RectangleF fill = new(track.X, track.Y, Math.Max(trackH, track.Width * pct), track.Height);
                    using var fp = ArcadeVisualThemes.Rounded(fill, trackH / 2f);
                    using var fb = new LinearGradientBrush(fill, pal.Accent, pal.SuccessInk, 0f);
                    g.FillPath(fb, fp);
                }
            }
            using (var pb = new SolidBrush(pal.SurfaceText))
                g.DrawString(prog, boldF, pb, new RectangleF(Width - pw - 6f * s, pillY, pw + 6f * s, pillH), center);
        }
    }

    private sealed class MemoryDock : Control
    {
        private readonly (string Label, ArcadeIconKind Icon)[] _items =
        [
            ("Nápověda (H)", ArcadeIconKind.Eye),
            ("Restart", ArcadeIconKind.Restart)
        ];
        private readonly Rectangle[] _rects = new Rectangle[2];
        private MemoryGame? _game;
        private bool _dark = true;
        private string _theme = ArcadeVisualThemes.ObsidianId;
        private int _hover = -1;

        public event Action? HintClicked;
        public event Action? RestartClicked;

        public MemoryDock()
        {
            Name = "MemoryActionBar";
            Cursor = Cursors.Hand;
            SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer |
                ControlStyles.ResizeRedraw | ControlStyles.SupportsTransparentBackColor, true);
            BackColor = Color.Transparent;
        }

        public void UpdateState(MemoryGame? g) { _game = g; Invalidate(); }
        public void ApplyTheme(bool dark, string theme) { _dark = dark; _theme = ArcadeVisualThemes.Normalize(theme); Invalidate(); }

        protected override void OnResize(EventArgs e)
        {
            base.OnResize(e);
            float s = DeviceDpi / 96f;
            int padX = (int)(10 * s), padY = (int)(5 * s), gap = (int)(8 * s);
            int iw = (Math.Max(120, Width - padX * 2) - gap) / 2;
            int ih = Math.Max(32, Height - padY * 2);
            for (int i = 0; i < 2; i++) _rects[i] = new Rectangle(padX + i * (iw + gap), padY, iw, ih);
        }

        private int Hit(Point p) { for (int i = 0; i < 2; i++) if (_rects[i].Contains(p)) return i; return -1; }
        protected override void OnMouseMove(MouseEventArgs e) { base.OnMouseMove(e); int h = Hit(e.Location); if (h != _hover) { _hover = h; Invalidate(); } }
        protected override void OnMouseLeave(EventArgs e) { base.OnMouseLeave(e); if (_hover != -1) { _hover = -1; Invalidate(); } }
        protected override void OnMouseDown(MouseEventArgs e)
        {
            base.OnMouseDown(e);
            if (e.Button != MouseButtons.Left) return;
            int h = Hit(e.Location);
            if (h == 0 && _game is { Paused: false, Completed: false }) HintClicked?.Invoke();
            else if (h == 1) RestartClicked?.Invoke();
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
            using var center = new StringFormat { Alignment = StringAlignment.Center, LineAlignment = StringAlignment.Center };

            for (int i = 0; i < 2; i++)
            {
                Rectangle r = _rects[i];
                bool en = i == 1 || _game is { Paused: false, Completed: false };
                bool hov = i == _hover && en;
                if (hov)
                {
                    using var p = ArcadeVisualThemes.Rounded(r, 10f * s);
                    using var bg = new SolidBrush(ArcadeVisualThemes.Alpha(pal.Accent, 30));
                    using var pen = new Pen(ArcadeVisualThemes.Alpha(pal.Accent, 95), 1f * s);
                    g.FillPath(bg, p);
                    g.DrawPath(pen, p);
                }
                Color ic = !en ? ArcadeVisualThemes.Alpha(pal.SurfaceMuted, 90) : hov ? pal.Accent : pal.SurfaceText;
                Color tc = !en ? ArcadeVisualThemes.Alpha(pal.SurfaceMuted, 90) : hov ? pal.Accent : pal.SurfaceMuted;
                float iconSz = 19f * s;
                ArcadeVisualThemes.DrawIcon(g, _items[i].Icon, new RectangleF(r.Left + (r.Width - iconSz) / 2f, r.Top + 6f * s, iconSz, iconSz), ic, s);
                using var tb = new SolidBrush(tc);
                g.DrawString(_items[i].Label, lblF, tb, new RectangleF(r.Left, r.Bottom - 18f * s, r.Width, 16f * s), center);
            }
        }
    }
}
