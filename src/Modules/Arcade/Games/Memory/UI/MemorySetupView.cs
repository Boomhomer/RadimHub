using System.Drawing.Drawing2D;
using RadimHub.Controls;
using RadimHub.Modules.Arcade.Common;

namespace RadimHub.Modules.Arcade.Memory.UI;

/// <summary>Pre-game setup screen for Pexeso (Memory) with version pill, resume banner, 3 board sizes and 4 vector icon decks.</summary>
internal sealed class MemorySetupView : Panel
{
    private readonly FluentButton _backBtn = new() { Name = "MemorySetupBack", Text = "← Výběr her" };
    private readonly Label _heading = new() { Name = "MemorySetupHeading", Text = "Pexeso · Nastavení hry", AutoSize = true, UseMnemonic = false };
    private readonly ArcadeVersionPill _versionBadge = new("MemorySetupVersion", "v" + MemoryInfo.Version);

    private readonly ResumeBanner _resumeCard = new() { Visible = false };
    private readonly ArcadeCardPanel _configCard = new() { Name = "MemoryConfigCard" };
    private readonly Label _sizeLabel = new() { Text = "Velikost plochy", AutoSize = true, UseMnemonic = false };
    private readonly SizeTile[] _sizeTiles;
    private readonly Label _deckLabel = new() { Text = "Sada vektorových motivů", AutoSize = true, UseMnemonic = false };
    private readonly FluentButton[] _deckBtns;
    private readonly FluentButton _startBtn = new() { Name = "MemoryStartBtn", Text = "Spustit hru", Primary = true };

    private MemorySize _selectedSize = MemorySize.Classic6x4;
    private MemoryDeck _selectedDeck = MemoryDeck.Mixed;
    private bool _dark = true;

    public event Action? BackRequested;
    public event Action? ResumeRequested;
    public event Action? DiscardSavedRequested;
    public event Action<MemorySize, MemoryDeck>? StartRequested;

    public MemorySize SelectedSize => _selectedSize;
    public MemoryDeck SelectedDeck => _selectedDeck;

    public MemorySetupView()
    {
        Name = "MemorySetupView";
        Dock = DockStyle.Fill;
        AutoScroll = true;
        DoubleBuffered = true;

        _heading.Font = new Font("Segoe UI", 16f, FontStyle.Bold);
        _sizeLabel.Font = _deckLabel.Font = new Font("Segoe UI", 10.5f, FontStyle.Bold);

        _sizeTiles =
        [
            new(MemorySize.Small4x4, "MemorySize4x4"),
            new(MemorySize.Classic6x4, "MemorySize6x4"),
            new(MemorySize.Large6x6, "MemorySize6x6")
        ];
        foreach (SizeTile tile in _sizeTiles)
        {
            tile.Clicked += sz =>
            {
                _selectedSize = sz;
                foreach (SizeTile t in _sizeTiles) t.Selected = t.SizeKind == sz;
            };
            _configCard.Controls.Add(tile);
        }

        MemoryDeck[] decks = [MemoryDeck.Mixed, MemoryDeck.Cooking, MemoryDeck.Technology, MemoryDeck.Ideas];
        _deckBtns = decks.Select(d =>
        {
            var b = new FluentButton { Name = "MemoryDeck" + d, Text = MemoryInfo.DeckLabel(d), Tag = d };
            b.Click += (_, _) => { _selectedDeck = d; StyleDeckButtons(); };
            _configCard.Controls.Add(b);
            return b;
        }).ToArray();

        _backBtn.Click += (_, _) => BackRequested?.Invoke();
        _resumeCard.ResumeClicked += () => ResumeRequested?.Invoke();
        _resumeCard.DiscardClicked += () => DiscardSavedRequested?.Invoke();
        _startBtn.Click += (_, _) => StartRequested?.Invoke(_selectedSize, _selectedDeck);

        _configCard.Controls.AddRange([_sizeLabel, _deckLabel, _startBtn]);
        Controls.AddRange([_backBtn, _heading, _versionBadge, _resumeCard, _configCard]);
        PanelScroll.Attach(this);
        Layout += (_, _) => Arrange();
    }

    public void UpdateState(MemoryStats stats, SavedMemoryGame? active)
    {
        foreach (SizeTile tile in _sizeTiles)
        {
            tile.Selected = tile.SizeKind == _selectedSize;
            tile.UpdateStats(stats.For(tile.SizeKind));
        }
        _resumeCard.Visible = active is not null;
        if (active is not null) _resumeCard.UpdateSaved(active);
        StyleDeckButtons();
        Arrange();
    }

    private void StyleDeckButtons()
    {
        ControlTokens t = ControlTokens.For(_dark);
        ArcadeVisualPalette pal = ArcadeVisualThemes.Resolve(ArcadeVisualThemes.ObsidianId, _dark);
        foreach (FluentButton b in _deckBtns)
        {
            bool active = b.Tag is MemoryDeck d && d == _selectedDeck;
            b.Primary = active;
            b.Accent = pal.Accent;
            b.BackColor = t.Panel;
            b.ForeColor = active ? pal.OnAccent : t.Text;
            b.Invalidate();
        }
    }

    public void ApplyTheme(bool dark)
    {
        _dark = dark;
        ControlTokens t = ControlTokens.For(dark);
        ArcadeVisualPalette pal = ArcadeVisualThemes.Resolve(ArcadeVisualThemes.ObsidianId, dark);
        Color accent = pal.Accent;
        Color ink = pal.IsLightBoard ? pal.Accent : pal.AccentSoft;

        BackColor = t.Canvas;
        _heading.ForeColor = _sizeLabel.ForeColor = _deckLabel.ForeColor = t.Text;
        _backBtn.Accent = accent; _backBtn.BackColor = t.Canvas; _backBtn.ForeColor = t.Text; _backBtn.Invalidate();
        _versionBadge.ApplyTheme(dark, accent, ink);
        _startBtn.Primary = true; _startBtn.Accent = accent; _startBtn.BackColor = t.Panel; _startBtn.ForeColor = pal.OnAccent; _startBtn.Invalidate();

        _resumeCard.ApplyTheme(dark);
        _configCard.ApplyTheme(dark);
        foreach (SizeTile tile in _sizeTiles) tile.ApplyTheme(dark);
        StyleDeckButtons();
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

        int cols = innerW >= Px(580) ? 3 : 1;
        int gap = Px(10);
        int tileW = (innerW - gap * (cols - 1)) / cols;
        int tileH = Px(cols == 3 ? 96 : 74);
        for (int i = 0; i < _sizeTiles.Length; i++)
        {
            int r = i / cols, c = i % cols;
            _sizeTiles[i].SetBounds(pad + c * (tileW + gap), cy + r * (tileH + gap), tileW, tileH);
        }
        int rows = (_sizeTiles.Length + cols - 1) / cols;
        cy += rows * tileH + Math.Max(0, rows - 1) * gap + Px(16);

        _deckLabel.Location = new Point(pad, cy);
        cy += _deckLabel.PreferredHeight + Px(8);

        int dCols = innerW >= Px(560) ? 2 : 1;
        int dW = (innerW - gap * (dCols - 1)) / dCols;
        int dH = Px(36);
        for (int i = 0; i < _deckBtns.Length; i++)
        {
            int r = i / dCols, c = i % dCols;
            _deckBtns[i].SetBounds(pad + c * (dW + gap), cy + r * (dH + Px(8)), dW, dH);
        }
        int dRows = (_deckBtns.Length + dCols - 1) / dCols;
        cy += dRows * dH + Math.Max(0, dRows - 1) * Px(8) + Px(18);

        _startBtn.SetBounds(pad, cy, Math.Min(Px(220), innerW), Px(40));
        cy += Px(40) + pad;

        _configCard.SetBounds(left, y, maxW, cy);
        y += cy + Px(24);
        AutoScrollMinSize = new Size(0, y - scrollY);
    }

    private sealed class ResumeBanner : Control
    {
        private readonly FluentButton _resumeBtn = new() { Name = "MemoryResumeBtn", Text = "Pokračovat v partii", Primary = true };
        private readonly FluentButton _discardBtn = new() { Name = "MemoryDiscardBtn", Text = "Zahodit" };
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

        public void UpdateSaved(SavedMemoryGame saved)
        {
            var spec = MemoryInfo.Spec(saved.Size);
            int pairsFound = saved.Matched.Count(m => m) / 2;
            string time = TimeSpan.FromSeconds(saved.ElapsedSeconds).ToString(@"mm\:ss");
            _info = $"{spec.Label} ({MemoryInfo.DeckLabel(saved.Deck)})  ·  Páry {pairsFound}/{spec.Pairs}  ·  Tahy {saved.Moves}  ·  Čas {time}";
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
        private bool _selected, _hovered, _dark = true;
        private string _statsText = "";

        public MemorySize SizeKind { get; }
        public event Action<MemorySize>? Clicked;

        [System.ComponentModel.DesignerSerializationVisibility(System.ComponentModel.DesignerSerializationVisibility.Hidden)]
        public bool Selected { get => _selected; set { _selected = value; Invalidate(); } }

        public SizeTile(MemorySize sz, string name)
        {
            SizeKind = sz; Name = name; Cursor = Cursors.Hand;
            SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true);
        }

        public void UpdateStats(MemorySizeStats s)
        {
            string moves = s.BestMoves is { } m ? $"{m} tahů" : "–";
            string best = s.BestSeconds is { } sec ? TimeSpan.FromSeconds(sec).ToString(@"mm\:ss") : "–";
            _statsText = $"Výhry: {s.Won}  ·  Min: {moves} · {best}";
            Invalidate();
        }

        public void ApplyTheme(bool dark) { _dark = dark; BackColor = ControlTokens.For(dark).Panel; Invalidate(); }
        protected override void OnMouseEnter(EventArgs e) { base.OnMouseEnter(e); _hovered = true; Invalidate(); }
        protected override void OnMouseLeave(EventArgs e) { base.OnMouseLeave(e); _hovered = false; Invalidate(); }
        protected override void OnMouseDown(MouseEventArgs e) { base.OnMouseDown(e); if (e.Button == MouseButtons.Left) Clicked?.Invoke(SizeKind); }

        protected override void OnPaint(PaintEventArgs e)
        {
            ControlTokens t = ControlTokens.For(_dark);
            ArcadeVisualPalette pal = ArcadeVisualThemes.Resolve(ArcadeVisualThemes.ObsidianId, _dark);
            var spec = MemoryInfo.Spec(SizeKind);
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

            using var tf = new Font("Segoe UI", 14f * s, FontStyle.Bold, GraphicsUnit.Pixel);
            using var sf = new Font("Segoe UI", 11f * s, FontStyle.Regular, GraphicsUnit.Pixel);
            using var tb = new SolidBrush(_selected ? (pal.IsLightBoard ? pal.Accent : pal.AccentSoft) : t.Text);
            using var mb = new SolidBrush(t.Muted);
            e.Graphics.DrawString(spec.Label, tf, tb, new RectangleF(12 * s, 10 * s, Width - 24 * s, 20 * s));
            e.Graphics.DrawString(spec.Subtitle, sf, mb, new RectangleF(12 * s, 34 * s, Width - 24 * s, 26 * s));
            e.Graphics.DrawString(_statsText, sf, mb, new RectangleF(12 * s, Height - 24 * s, Width - 24 * s, 18 * s));
        }
    }
}
