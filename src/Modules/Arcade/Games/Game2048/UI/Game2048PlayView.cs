using System.Drawing.Drawing2D;
using RadimHub.Controls;
using RadimHub.Modules.Arcade.Common;

namespace RadimHub.Modules.Arcade.Game2048.UI;

/// <summary>Premium 2048 gameplay view with glowing stage, 4 switchable themes, score/best HUD, 60 FPS board and vector icon dock.</summary>
internal sealed class Game2048PlayView : Panel
{
    private readonly Panel _topBar = new() { Name = "Game2048TopBar", Dock = DockStyle.Top };
    private readonly FluentButton _backBtn = new() { Name = "Game2048BackToSetup", Text = "← Zpět" };
    private readonly Label _heading = new() { Name = "Game2048Heading", AutoSize = true, UseMnemonic = false };
    private readonly FluentButton _themeBtn = new() { Name = "Game2048ThemeBtn", Text = "Vzhled ▾" };
    private readonly FluentButton _newSetupBtn = new() { Name = "Game2048NewSetupBtn", Text = "Nová hra…" };

    private readonly ContextMenuStrip _themeMenu = new();
    private readonly List<(string Id, ToolStripMenuItem Item)> _themeItems = [];

    private readonly ArcadeStagePanel _stage = new() { Name = "Game2048Arena", Dock = DockStyle.Fill };
    private readonly Hud2048Strip _hud = new();
    private readonly Game2048BoardControl _board = new();
    private readonly Dock2048 _dock = new();

    private Game2048Session? _session;
    private int _bestScore;
    private int _lastDelta;
    private string _boardTheme = ArcadeVisualThemes.ObsidianId;
    private bool _dark = true;

    public Game2048BoardControl Board => _board;

    public event Action? BackToSetupRequested;
    public event Action<MoveDirection>? MoveRequested;
    public event Action? UndoRequested;
    public event Action? HintRequested;
    public event Action? RestartRequested;
    public event Action? ContinueEndlessRequested;
    public event Action<string>? BoardThemeChanged;

    public Game2048PlayView()
    {
        Name = "Game2048PlayView";
        Dock = DockStyle.Fill;
        DoubleBuffered = true;

        _heading.Font = new Font("Segoe UI", 12.5f, FontStyle.Bold);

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
        _themeBtn.Click += (_, _) => _themeMenu.Show(_themeBtn, new Point(0, _themeBtn.Height));
        _themeMenu.Closed += (_, _) => BeginInvoke(() => { if (!IsDisposed && Visible) _board.Focus(); });

        _topBar.Controls.AddRange([_backBtn, _heading, _themeBtn, _newSetupBtn]);
        _topBar.Layout += (_, _) => LayoutTopBar();

        _board.MoveRequested += dir => MoveRequested?.Invoke(dir);
        _board.UndoRequested += () => UndoRequested?.Invoke();
        _board.HintRequested += () => HintRequested?.Invoke();
        _board.ContinueEndlessRequested += () => ContinueEndlessRequested?.Invoke();

        _dock.UndoClicked += () => { UndoRequested?.Invoke(); _board.Focus(); };
        _dock.HintClicked += () => { HintRequested?.Invoke(); _board.Focus(); };
        _dock.RestartClicked += () => { RestartRequested?.Invoke(); _board.Focus(); };

        _stage.FocusBoard = _board;
        _stage.Controls.AddRange([_hud, _board, _dock]);
        _stage.Layout += (_, _) => LayoutStage();

        Controls.Add(_stage);
        Controls.Add(_topBar);
    }

    public void Bind(Game2048Session session, int bestScore, string boardTheme)
    {
        _session = session;
        _bestScore = bestScore;
        _lastDelta = 0;
        _boardTheme = ArcadeVisualThemes.Normalize(boardTheme);
        _board.Session = session;
        ApplyVisualTheme();
        RefreshState(bestScore, 0);
    }

    internal void TestClickThemeMenuItem(int index)
    {
        if (index < 0 || index >= _themeItems.Count) return;
        _themeMenu.Show(_themeBtn, new Point(0, _themeBtn.Height));
        _themeItems[index].Item.PerformClick();
        _themeMenu.Close();
    }

    internal void SelectBoardTheme(string themeId)
    {
        string normalized = ArcadeVisualThemes.Normalize(themeId);
        if (_boardTheme == normalized) { _board.Focus(); return; }
        _boardTheme = normalized;
        ApplyVisualTheme();
        BoardThemeChanged?.Invoke(normalized);
        _board.Focus();
    }

    public void RefreshState(int bestScore, int scoreDelta = 0)
    {
        if (_session is null) return;
        _bestScore = Math.Max(bestScore, _session.Score);
        _lastDelta = scoreDelta;
        _heading.Text = $"2048 · {Game2048Info.Label(_session.GridSize)}";
        _hud.UpdateState(_session, _bestScore, _lastDelta);
        _dock.UpdateState(_session);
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
        _heading.ForeColor = t.Text;

        _themeBtn.Text = $"Vzhled: {ArcadeVisualThemes.LabelFor(_boardTheme)} ▾";
        foreach (var (id, mi) in _themeItems) mi.Checked = id == _boardTheme;

        void Style(FluentButton b, bool primary)
        {
            b.Primary = primary; b.Accent = pal.Accent; b.BackColor = t.Panel; b.ForeColor = primary ? pal.OnAccent : t.Text; b.Invalidate();
        }
        Style(_backBtn, false);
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
        _topBar.Height = Px(Width < Px(560) ? 90 : 54);
    }

    private void LayoutTopBar()
    {
        int w = _topBar.ClientSize.Width, pad = Px(14), ctrlH = Px(34);
        bool twoRows = w < Px(560);
        int row1Y = twoRows ? Px(8) : (_topBar.Height - ctrlH) / 2;
        _backBtn.SetBounds(pad, row1Y, Px(74), ctrlH);
        _heading.Location = new Point(_backBtn.Right + Px(12), row1Y + (ctrlH - _heading.PreferredHeight) / 2);
        int themeW = Math.Max(Px(122), TextRenderer.MeasureText(_themeBtn.Text, _themeBtn.Font).Width + Px(24));
        int newW = Px(92);
        if (!twoRows)
        {
            int right = w - pad;
            _newSetupBtn.SetBounds(right - newW, row1Y, newW, ctrlH); right -= newW + Px(8);
            _themeBtn.SetBounds(right - themeW, row1Y, themeW, ctrlH);
        }
        else
        {
            int row2Y = row1Y + ctrlH + Px(6);
            _themeBtn.SetBounds(pad, row2Y, themeW, ctrlH);
            _newSetupBtn.SetBounds(_themeBtn.Right + Px(8), row2Y, newW, ctrlH);
        }
    }

    private void LayoutStage()
    {
        int w = _stage.ClientSize.Width, h = _stage.ClientSize.Height;
        int padX = Px(16), padY = Px(10);
        int hudH = Px(56), dockH = Px(58);
        int availW = Math.Max(Px(260), w - padX * 2);
        int availH = Math.Max(Px(240), h - hudH - dockH - Px(14) - padY * 2);
        int side = Math.Min(Math.Min(availW, availH), Px(540));
        int visualW = Math.Max(Px(280), side - Px(28));
        int hudW = Math.Min(availW, Math.Max(visualW, Px(420)));
        int dockW = Math.Min(availW, Px(340));
        int totalH = hudH + Px(4) + side + Px(6) + dockH;
        int top = Math.Max(padY, (h - totalH) / 2);

        _hud.SetBounds((w - hudW) / 2, top, hudW, hudH);
        _board.SetBounds((w - side) / 2, top + hudH + Px(4), side, side);
        _dock.SetBounds((w - dockW) / 2, _board.Bottom + Px(6), dockW, dockH);
        _stage.Invalidate();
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

    private sealed class Hud2048Strip : Control
    {
        private Game2048Session? _session;
        private int _best;
        private int _delta;
        private bool _dark = true;
        private string _theme = ArcadeVisualThemes.ObsidianId;

        public Hud2048Strip()
        {
            SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer |
                ControlStyles.ResizeRedraw | ControlStyles.SupportsTransparentBackColor, true);
            BackColor = Color.Transparent;
        }

        public void UpdateState(Game2048Session? s, int best, int delta) { _session = s; _best = best; _delta = delta; Invalidate(); }
        public void ApplyTheme(bool dark, string theme) { _dark = dark; _theme = ArcadeVisualThemes.Normalize(theme); Invalidate(); }

        protected override void OnPaint(PaintEventArgs e)
        {
            if (_session is null) return;
            Graphics g = e.Graphics;
            ArcadeVisualPalette pal = ArcadeVisualThemes.Resolve(_theme, _dark);
            float s = DeviceDpi / 96f;
            g.SmoothingMode = SmoothingMode.AntiAlias;
            g.TextRenderingHint = System.Drawing.Text.TextRenderingHint.ClearTypeGridFit;

            float gap = 10f * s;
            float pillW = (Width - gap * 2) / 3f;
            float pillH = Height - 4f * s;
            float y = 2f * s;

            DrawMetricPill(g, new RectangleF(0, y, pillW, pillH), "SKÓRE",
                _session.Score.ToString("N0"), _delta > 0 ? $"+{_delta}" : null, pal.Accent, pal, s);
            DrawMetricPill(g, new RectangleF(pillW + gap, y, pillW, pillH), "REKORD",
                _best.ToString("N0"), _session.Score > 0 && _session.Score >= _best ? "NOVÝ" : null, pal.SuccessInk, pal, s);
            DrawMetricPill(g, new RectangleF((pillW + gap) * 2, y, pillW, pillH), "TAHY / MAX",
                $"{_session.Moves} · {_session.MaxTile}", null, pal.SurfaceMuted, pal, s);
        }

        private static void DrawMetricPill(Graphics g, RectangleF r, string caption, string value, string? tag, Color accent, ArcadeVisualPalette pal, float s)
        {
            using (var p = ArcadeVisualThemes.Rounded(r, 11f * s))
            using (var bg = new LinearGradientBrush(r, pal.SurfaceTop, pal.SurfaceBottom, 90f))
            using (var pen = new Pen(pal.SurfaceBorder, 1f * s))
            {
                g.FillPath(bg, p);
                g.DrawPath(pen, p);
            }
            using var capF = new Font("Segoe UI", 9.5f * s, FontStyle.Bold, GraphicsUnit.Pixel);
            using var valF = new Font("Segoe UI", 17f * s, FontStyle.Bold, GraphicsUnit.Pixel);
            using var tagF = new Font("Segoe UI", 8.8f * s, FontStyle.Bold, GraphicsUnit.Pixel);
            using var center = new StringFormat { Alignment = StringAlignment.Center, LineAlignment = StringAlignment.Center };
            using var cb = new SolidBrush(pal.SurfaceMuted);
            using var vb = new SolidBrush(pal.SurfaceText);
            g.DrawString(caption, capF, cb, new RectangleF(r.X + 4, r.Y + 4f * s, r.Width - 8, 14f * s), center);
            g.DrawString(value, valF, vb, new RectangleF(r.X + 4, r.Y + 18f * s, r.Width - 8, r.Height - 22f * s), center);

            if (!string.IsNullOrEmpty(tag))
            {
                float tw = Math.Max(30f * s, g.MeasureString(tag, tagF).Width + 8f * s);
                RectangleF tr = new(r.Right - tw - 5f * s, r.Y + 4f * s, tw, 13f * s);
                using var tp = ArcadeVisualThemes.Rounded(tr, 6f * s);
                using var tbg = new SolidBrush(ArcadeVisualThemes.Alpha(accent, 42));
                using var ttx = new SolidBrush(accent);
                g.FillPath(tbg, tp);
                g.DrawString(tag, tagF, ttx, tr, center);
            }
        }
    }

    private sealed class Dock2048 : Control
    {
        private readonly (string Label, ArcadeIconKind Icon)[] _items =
        [
            ("Zpět", ArcadeIconKind.Undo),
            ("Nápověda", ArcadeIconKind.Hint),
            ("Restart", ArcadeIconKind.Restart)
        ];
        private readonly Rectangle[] _rects = new Rectangle[3];
        private Game2048Session? _session;
        private bool _dark = true;
        private string _theme = ArcadeVisualThemes.ObsidianId;
        private int _hover = -1;

        public event Action? UndoClicked;
        public event Action? HintClicked;
        public event Action? RestartClicked;

        public Dock2048()
        {
            Name = "Game2048ActionBar";
            Cursor = Cursors.Hand;
            SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer |
                ControlStyles.ResizeRedraw | ControlStyles.SupportsTransparentBackColor, true);
            BackColor = Color.Transparent;
        }

        public void UpdateState(Game2048Session? s) { _session = s; Invalidate(); }
        public void ApplyTheme(bool dark, string theme) { _dark = dark; _theme = ArcadeVisualThemes.Normalize(theme); Invalidate(); }

        private bool IsEnabled(int i) => _session is not null && i switch
        {
            0 => _session.CanUndo,
            1 => !_session.IsGameOver && !(_session.Reached2048 && !_session.ContinuingEndless),
            _ => true
        };

        protected override void OnResize(EventArgs e)
        {
            base.OnResize(e);
            float s = DeviceDpi / 96f;
            int padX = (int)(10 * s), padY = (int)(5 * s), gap = (int)(8 * s);
            int iw = (Math.Max(140, Width - padX * 2) - gap * 2) / 3;
            int ih = Math.Max(32, Height - padY * 2);
            for (int i = 0; i < 3; i++) _rects[i] = new Rectangle(padX + i * (iw + gap), padY, iw, ih);
        }

        private int Hit(Point p) { for (int i = 0; i < 3; i++) if (_rects[i].Contains(p)) return i; return -1; }
        protected override void OnMouseMove(MouseEventArgs e) { base.OnMouseMove(e); int h = Hit(e.Location); if (h != _hover) { _hover = h; Invalidate(); } }
        protected override void OnMouseLeave(EventArgs e) { base.OnMouseLeave(e); if (_hover != -1) { _hover = -1; Invalidate(); } }
        protected override void OnMouseDown(MouseEventArgs e)
        {
            base.OnMouseDown(e);
            if (e.Button != MouseButtons.Left) return;
            int h = Hit(e.Location);
            if (h < 0 || !IsEnabled(h)) return;
            if (h == 0) UndoClicked?.Invoke();
            else if (h == 1) HintClicked?.Invoke();
            else RestartClicked?.Invoke();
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

            for (int i = 0; i < 3; i++)
            {
                Rectangle r = _rects[i];
                bool en = IsEnabled(i), hov = i == _hover && en;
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
