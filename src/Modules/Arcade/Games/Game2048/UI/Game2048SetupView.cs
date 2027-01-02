using System.Drawing.Drawing2D;
using RadimHub.Controls;
using RadimHub.Modules.Arcade.Common;

namespace RadimHub.Modules.Arcade.Game2048.UI;

/// <summary>Pre-game setup screen for 2048 with independent version pill, resume banner and 4×4 / 5×5 size cards.</summary>
internal sealed class Game2048SetupView : Panel
{
    private readonly FluentButton _backBtn = new() { Name = "Game2048SetupBack", Text = "← Výběr her" };
    private readonly Label _heading = new() { Name = "Game2048SetupHeading", Text = "2048 · Nastavení hry", AutoSize = true, UseMnemonic = false };
    private readonly ArcadeVersionPill _versionBadge = new("Game2048SetupVersion", "v" + Game2048Info.Version);

    private readonly ResumeBanner _resumeCard = new() { Visible = false };
    private readonly ArcadeCardPanel _configCard = new() { Name = "Game2048ConfigCard" };
    private readonly Label _sizeLabel = new() { Text = "Velikost mřížky", AutoSize = true, UseMnemonic = false };
    private readonly SizeTile[] _tiles;
    private readonly Label _tipLabel = new() { AutoSize = false, UseMnemonic = false,
        Text = "Posouvejte dlaždice šipkami, klávesami WASD nebo tažením myší. Stejná čísla se sloučí v dvojnásobek – cílem je dosáhnout 2048 (a pokračovat klidně dál)." };
    private readonly FluentButton _startBtn = new() { Name = "Game2048StartBtn", Text = "Spustit hru", Primary = true };

    private Game2048Size _selected = Game2048Size.Grid4;
    private bool _dark = true;

    public event Action? BackRequested;
    public event Action? ResumeRequested;
    public event Action? DiscardSavedRequested;
    public event Action<Game2048Size>? StartRequested;

    public Game2048Size SelectedSize => _selected;

    public Game2048SetupView()
    {
        Name = "Game2048SetupView";
        Dock = DockStyle.Fill;
        AutoScroll = true;
        DoubleBuffered = true;

        _heading.Font = new Font("Segoe UI", 16f, FontStyle.Bold);
        _sizeLabel.Font = new Font("Segoe UI", 10.5f, FontStyle.Bold);
        _tipLabel.Font = new Font("Segoe UI", 9.4f);

        _tiles =
        [
            new(Game2048Size.Grid4, "Game2048Size4", "Klasická 4×4", "Originální formát · rychlá a napínavá výzva"),
            new(Game2048Size.Grid5, "Game2048Size5", "Rozšířená 5×5", "Více prostoru pro strategii a vysoké kombinace")
        ];
        foreach (SizeTile tile in _tiles)
        {
            tile.Clicked += sz =>
            {
                _selected = sz;
                foreach (SizeTile t in _tiles) t.Selected = t.GridSize == sz;
            };
            _configCard.Controls.Add(tile);
        }

        _backBtn.Click += (_, _) => BackRequested?.Invoke();
        _resumeCard.ResumeClicked += () => ResumeRequested?.Invoke();
        _resumeCard.DiscardClicked += () => DiscardSavedRequested?.Invoke();
        _startBtn.Click += (_, _) => StartRequested?.Invoke(_selected);

        _configCard.Controls.AddRange([_sizeLabel, _tipLabel, _startBtn]);
        Controls.AddRange([_backBtn, _heading, _versionBadge, _resumeCard, _configCard]);
        PanelScroll.Attach(this);
        Layout += (_, _) => Arrange();
    }

    public void UpdateState(Game2048Stats stats, SavedGame2048? active)
    {
        foreach (SizeTile tile in _tiles)
        {
            tile.Selected = tile.GridSize == _selected;
            tile.UpdateStats(stats.For(tile.GridSize));
        }
        _resumeCard.Visible = active is not null;
        if (active is not null) _resumeCard.UpdateSaved(active);
        Arrange();
    }

    public void ApplyTheme(bool dark)
    {
        _dark = dark;
        ControlTokens t = ControlTokens.For(dark);
        ArcadeVisualPalette pal = ArcadeVisualThemes.Resolve(ArcadeVisualThemes.ObsidianId, dark);
        Color accent = pal.Accent;
        Color ink = pal.IsLightBoard ? pal.Accent : pal.AccentSoft;

        BackColor = t.Canvas;
        _heading.ForeColor = _sizeLabel.ForeColor = t.Text;
        _tipLabel.ForeColor = t.Muted;

        _backBtn.Accent = accent; _backBtn.BackColor = t.Canvas; _backBtn.ForeColor = t.Text; _backBtn.Invalidate();
        _versionBadge.ApplyTheme(dark, accent, ink);
        _startBtn.Primary = true; _startBtn.Accent = accent; _startBtn.BackColor = t.Panel; _startBtn.ForeColor = pal.OnAccent; _startBtn.Invalidate();

        _resumeCard.ApplyTheme(dark);
        _configCard.ApplyTheme(dark);
        foreach (SizeTile tile in _tiles) tile.ApplyTheme(dark);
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

        int backW = Px(112), backH = Px(34);
        _backBtn.SetBounds(left, y, backW, backH);
        _heading.Location = new Point(left + backW + Px(14), y + (backH - _heading.PreferredHeight) / 2);
        _versionBadge.SetBounds(_heading.Right + Px(10), y + (backH - Px(24)) / 2, Px(56), Px(24));
        y += backH + Px(16);

        if (_resumeCard.Visible)
        {
            int rh = Px(maxW < Px(520) ? 120 : 86);
            _resumeCard.SetBounds(left, y, maxW, rh);
            y += rh + Px(14);
        }

        int pad = Px(18);
        int innerW = Math.Max(Px(260), maxW - pad * 2);
        int cy = pad;
        _sizeLabel.Location = new Point(pad, cy);
        cy += _sizeLabel.PreferredHeight + Px(10);

        int cols = innerW >= Px(500) ? 2 : 1;
        int gap = Px(12);
        int tileW = (innerW - gap * (cols - 1)) / cols;
        int tileH = Px(92);
        for (int i = 0; i < _tiles.Length; i++)
        {
            int r = i / cols, c = i % cols;
            _tiles[i].SetBounds(pad + c * (tileW + gap), cy + r * (tileH + gap), tileW, tileH);
        }
        int rows = (_tiles.Length + cols - 1) / cols;
        cy += rows * tileH + Math.Max(0, rows - 1) * gap + Px(14);

        int tipH = TextRenderer.MeasureText(_tipLabel.Text, _tipLabel.Font, new Size(innerW, 0), TextFormatFlags.WordBreak).Height + Px(4);
        _tipLabel.SetBounds(pad, cy, innerW, tipH);
        cy += tipH + Px(16);

        _startBtn.SetBounds(pad, cy, Math.Min(Px(220), innerW), Px(40));
        cy += Px(40) + pad;

        _configCard.SetBounds(left, y, maxW, cy);
        y += cy + Px(24);
        AutoScrollMinSize = new Size(0, y - scrollY);
    }

    private sealed class ResumeBanner : Control
    {
        private readonly FluentButton _resumeBtn = new() { Name = "Game2048ResumeBtn", Text = "Pokračovat v partii", Primary = true };
        private readonly FluentButton _discardBtn = new() { Name = "Game2048DiscardBtn", Text = "Zahodit" };
        private bool _dark = true;
        private string _info = "";

        public event Action? ResumeClicked;
        public event Action? DiscardClicked;

        public ResumeBanner()
        {
            SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true);
            _resumeBtn.Click += (_, _) => ResumeClicked?.Invoke();
            _discardBtn.Click += (_, _) => DiscardClicked?.Invoke();
            Controls.AddRange([_resumeBtn, _discardBtn]);
            Layout += (_, _) => PlaceButtons();
        }

        public void UpdateSaved(SavedGame2048 saved)
        {
            int max = saved.Cells.Length > 0 ? saved.Cells.Max() : 0;
            _info = $"Mřížka {Game2048Info.Label(saved.Size)}  ·  Skóre {saved.Score:N0}  ·  Max dlaždice {max}  ·  Tahy {saved.Moves}";
            Invalidate();
        }

        public void ApplyTheme(bool dark)
        {
            _dark = dark;
            ControlTokens t = ControlTokens.For(dark);
            ArcadeVisualPalette pal = ArcadeVisualThemes.Resolve(ArcadeVisualThemes.ObsidianId, dark);
            BackColor = t.Canvas;
            _resumeBtn.Accent = pal.Accent; _resumeBtn.BackColor = t.Panel; _resumeBtn.ForeColor = pal.OnAccent; _resumeBtn.Invalidate();
            _discardBtn.Accent = pal.Accent; _discardBtn.BackColor = t.Panel; _discardBtn.ForeColor = t.Text; _discardBtn.Invalidate();
            Invalidate();
        }

        private void PlaceButtons()
        {
            float s = DeviceDpi / 96f;
            int pad = (int)(16 * s), h = (int)(34 * s), w1 = (int)(160 * s), w2 = (int)(86 * s);
            if (Width >= (int)(520 * s))
            {
                int y = (Height - h) / 2;
                _discardBtn.SetBounds(Width - pad - w2, y, w2, h);
                _resumeBtn.SetBounds(_discardBtn.Left - (int)(8 * s) - w1, y, w1, h);
            }
            else
            {
                int y = Height - pad - h;
                _resumeBtn.SetBounds(pad, y, w1, h);
                _discardBtn.SetBounds(_resumeBtn.Right + (int)(8 * s), y, w2, h);
            }
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            ControlTokens t = ControlTokens.For(_dark);
            ArcadeVisualPalette pal = ArcadeVisualThemes.Resolve(ArcadeVisualThemes.ObsidianId, _dark);
            float s = DeviceDpi / 96f;
            e.Graphics.Clear(BackColor);
            e.Graphics.SmoothingMode = SmoothingMode.AntiAlias;
            e.Graphics.TextRenderingHint = System.Drawing.Text.TextRenderingHint.ClearTypeGridFit;
            using var path = ArcadeVisualThemes.Rounded(new RectangleF(0.5f, 0.5f, Width - 1, Height - 1), 10 * s);
            using var bg = new SolidBrush(ArcadeVisualThemes.Blend(t.Panel, pal.Accent, _dark ? 12 : 7));
            using var pen = new Pen(ArcadeVisualThemes.Blend(t.Border, pal.Accent, 55), 1.3f);
            e.Graphics.FillPath(bg, path);
            e.Graphics.DrawPath(pen, path);
            using var tf = new Font("Segoe UI", 13.5f * s, FontStyle.Bold, GraphicsUnit.Pixel);
            using var sf = new Font("Segoe UI", 12f * s, FontStyle.Regular, GraphicsUnit.Pixel);
            using var ab = new SolidBrush(pal.IsLightBoard ? pal.Accent : pal.AccentSoft);
            using var tb = new SolidBrush(t.Text);
            float tw = Math.Max(140 * s, Width - 280 * s);
            e.Graphics.DrawString("Rozehraná partie k dispozici", tf, ab, new RectangleF(16 * s, 16 * s, tw, 22 * s));
            e.Graphics.DrawString(_info, sf, tb, new RectangleF(16 * s, 42 * s, tw, 22 * s));
        }
    }

    private sealed class SizeTile : Control
    {
        private readonly string _title, _sub;
        private string _statsText = "";
        private bool _selected, _hovered, _dark = true;

        public Game2048Size GridSize { get; }
        public event Action<Game2048Size>? Clicked;

        [System.ComponentModel.DesignerSerializationVisibility(System.ComponentModel.DesignerSerializationVisibility.Hidden)]
        public bool Selected { get => _selected; set { _selected = value; Invalidate(); } }

        public SizeTile(Game2048Size size, string name, string title, string sub)
        {
            GridSize = size; Name = name; _title = title; _sub = sub;
            Cursor = Cursors.Hand;
            SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true);
        }

        public void UpdateStats(Game2048ModeStats s)
        {
            _statsText = $"Rekord: {s.BestScore:N0}  ·  Max dlaždice: {(s.BestTile > 0 ? s.BestTile.ToString() : "–")}  ·  2048×: {s.Wins2048}";
            Invalidate();
        }

        public void ApplyTheme(bool dark) { _dark = dark; BackColor = ControlTokens.For(dark).Panel; Invalidate(); }
        protected override void OnMouseEnter(EventArgs e) { base.OnMouseEnter(e); _hovered = true; Invalidate(); }
        protected override void OnMouseLeave(EventArgs e) { base.OnMouseLeave(e); _hovered = false; Invalidate(); }
        protected override void OnMouseDown(MouseEventArgs e) { base.OnMouseDown(e); if (e.Button == MouseButtons.Left) Clicked?.Invoke(GridSize); }

        protected override void OnPaint(PaintEventArgs e)
        {
            ControlTokens t = ControlTokens.For(_dark);
            ArcadeVisualPalette pal = ArcadeVisualThemes.Resolve(ArcadeVisualThemes.ObsidianId, _dark);
            float s = DeviceDpi / 96f;
            e.Graphics.Clear(BackColor);
            e.Graphics.SmoothingMode = SmoothingMode.AntiAlias;
            e.Graphics.TextRenderingHint = System.Drawing.Text.TextRenderingHint.ClearTypeGridFit;
            using var path = ArcadeVisualThemes.Rounded(new RectangleF(1, 1, Width - 2, Height - 2), 9 * s);
            Color fill = _selected ? ArcadeVisualThemes.Blend(t.Raised, pal.Accent, _dark ? 22 : 12) : _hovered ? ArcadeVisualThemes.Blend(t.Raised, t.Text, 6) : t.Raised;
            using var bg = new SolidBrush(fill);
            using var pen = new Pen(_selected ? pal.Accent : t.Border, _selected ? 2f * s : 1f);
            e.Graphics.FillPath(bg, path);
            e.Graphics.DrawPath(pen, path);

            using var tf = new Font("Segoe UI", 14.5f * s, FontStyle.Bold, GraphicsUnit.Pixel);
            using var sf = new Font("Segoe UI", 11.2f * s, FontStyle.Regular, GraphicsUnit.Pixel);
            using var tb = new SolidBrush(_selected ? (pal.IsLightBoard ? pal.Accent : pal.AccentSoft) : t.Text);
            using var mb = new SolidBrush(t.Muted);
            e.Graphics.DrawString(_title, tf, tb, new RectangleF(14 * s, 10 * s, Width - 28 * s, 22 * s));
            e.Graphics.DrawString(_sub, sf, mb, new RectangleF(14 * s, 36 * s, Width - 28 * s, 20 * s));
            e.Graphics.DrawString(_statsText, sf, mb, new RectangleF(14 * s, Height - 26 * s, Width - 28 * s, 18 * s));
        }
    }
}
