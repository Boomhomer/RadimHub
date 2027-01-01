using System.Drawing.Drawing2D;
using RadimHub.Controls;
using RadimHub.Modules.Arcade.Data;
using RadimHub.Modules.Arcade.Sudoku;
using RadimHub.VisualIdentity;

namespace RadimHub.Modules.Arcade.UI;

/// <summary>
/// Dedicated Home / Game Picker screen of the Arcade module: overview stats, featured interactive Sudoku card
/// (with quick Resume or Configure/Play) and subtle cards for planned future mini-games.
/// </summary>
internal sealed class ArcadeHomeView : Panel
{
    private readonly Label _title = new() { Name = "ArcadeHomeTitle", Text = "Vítejte v Arcade", AutoSize = true, UseMnemonic = false };
    private readonly Label _subtitle = new() { Name = "ArcadeHomeSubtitle", AutoSize = false, UseMnemonic = false,
        Text = "Vyberte si minihru pro chvilku oddychu. Každá hra si automaticky pamatuje rozehraný postup i nejlepší výsledky." };
    private readonly Label _secAvailable = new() { Text = "Dostupné minihry", AutoSize = true, UseMnemonic = false };
    private readonly Label _secUpcoming = new() { Text = "Připravované minihry", AutoSize = true, UseMnemonic = false };

    private readonly StatPill _pillWon = new("ArcadeHomeWon", "Vyhrané hry");
    private readonly StatPill _pillStreak = new("ArcadeHomeStreak", "Denní série");

    private readonly FeaturedGameCard _sudokuCard = new();
    private readonly UpcomingGameCard[] _upcomingCards =
    [
        new("ArcadeUpcomingMines", "Hledání min", "Klasická logická hra s odkrýváním polí a vlaječkami."),
        new("ArcadeUpcoming2048", "2048", "Posouvání dlaždic a skládání co nejvyššího skóre."),
        new("ArcadeUpcomingMemory", "Pexeso", "Trénink paměti s čistými vektorovými motivy.")
    ];

    private bool _dark = true;

    public event Action? OpenSudokuSetupRequested;
    public event Action? ResumeSudokuRequested;

    public ArcadeHomeView()
    {
        Name = "ArcadeHomeView";
        Dock = DockStyle.Fill;
        AutoScroll = true;
        DoubleBuffered = true;

        _title.Font = new Font("Segoe UI", 18f, FontStyle.Bold);
        _subtitle.Font = new Font("Segoe UI", 10f);
        _secAvailable.Font = new Font("Segoe UI", 11f, FontStyle.Bold);
        _secUpcoming.Font = new Font("Segoe UI", 11f, FontStyle.Bold);

        _sudokuCard.OpenSetupClicked += () => OpenSudokuSetupRequested?.Invoke();
        _sudokuCard.ResumeClicked += () => ResumeSudokuRequested?.Invoke();

        Controls.AddRange([_title, _subtitle, _pillWon, _pillStreak, _secAvailable, _sudokuCard, _secUpcoming]);
        Controls.AddRange(_upcomingCards);
        PanelScroll.Attach(this);
        Layout += (_, _) => Arrange();
    }

    public void UpdateState(ArcadeDocument doc, DateOnly today)
    {
        int totalWon = doc.SudokuStats.TotalWon;
        int streak = doc.SudokuStats.CurrentDailyStreak(today);
        _pillWon.Value = totalWon.ToString();
        _pillStreak.Value = $"{streak} {(streak == 1 ? "den" : streak is >= 2 and <= 4 ? "dny" : "dní")}";
        _sudokuCard.UpdateState(doc, today);
        Arrange();
    }

    public void ApplyTheme(bool dark)
    {
        _dark = dark;
        ControlTokens tokens = ControlTokens.For(dark);
        Color accent = ModuleIdentity.For(ArcadeModule.Id).AccentFor(dark);
        Color ink = ModuleIdentity.For(ArcadeModule.Id).Ink(dark);

        BackColor = tokens.Canvas;
        _title.ForeColor = _secAvailable.ForeColor = _secUpcoming.ForeColor = tokens.Text;
        _subtitle.ForeColor = tokens.Muted;
        _pillWon.ApplyTheme(dark, accent, ink);
        _pillStreak.ApplyTheme(dark, accent, ink);
        _sudokuCard.ApplyTheme(dark);
        foreach (UpcomingGameCard c in _upcomingCards) c.ApplyTheme(dark);
        PanelScroll.ApplyTheme(this, dark);
        Invalidate(true);
    }

    private float S => DeviceDpi / 96f;
    private int Px(float v) => (int)Math.Round(v * S);

    private void Arrange()
    {
        int viewW = Math.Max(Px(420), ClientSize.Width - SystemInformation.VerticalScrollBarWidth - Px(8));
        int maxW = Math.Min(viewW - Px(48), Px(880));
        int left = Math.Max(Px(24), (viewW - maxW) / 2);
        int scrollY = AutoScrollPosition.Y;
        int y = scrollY + Px(24);

        // Header row: title/subtitle on left, stat pills on right when wide enough
        bool pillsInline = maxW >= Px(620);
        int pillW = Px(124), pillH = Px(56), pillGap = Px(10);
        int textW = pillsInline ? maxW - (pillW * 2 + pillGap + Px(16)) : maxW;

        _title.Location = new Point(left, y);
        int subY = y + _title.PreferredHeight + Px(4);
        int subH = TextRenderer.MeasureText(_subtitle.Text, _subtitle.Font, new Size(Math.Max(120, textW), 0), TextFormatFlags.WordBreak).Height + Px(4);
        _subtitle.SetBounds(left, subY, textW, subH);

        if (pillsInline)
        {
            _pillStreak.SetBounds(left + maxW - pillW, y, pillW, pillH);
            _pillWon.SetBounds(_pillStreak.Left - pillGap - pillW, y, pillW, pillH);
            y = Math.Max(subY + subH, y + pillH) + Px(22);
        }
        else
        {
            y = subY + subH + Px(12);
            _pillWon.SetBounds(left, y, pillW, pillH);
            _pillStreak.SetBounds(left + pillW + pillGap, y, pillW, pillH);
            y += pillH + Px(20);
        }

        // Available games
        _secAvailable.Location = new Point(left, y);
        y += _secAvailable.PreferredHeight + Px(10);

        int featuredH = Px(maxW < Px(560) ? 210 : 172);
        _sudokuCard.SetBounds(left, y, maxW, featuredH);
        y += featuredH + Px(26);

        // Upcoming games
        _secUpcoming.Location = new Point(left, y);
        y += _secUpcoming.PreferredHeight + Px(10);

        int cols = maxW >= Px(640) ? 3 : maxW >= Px(420) ? 2 : 1;
        int gap = Px(12);
        int cardW = (maxW - gap * (cols - 1)) / cols;
        int cardH = Px(112);
        for (int i = 0; i < _upcomingCards.Length; i++)
        {
            int r = i / cols, c = i % cols;
            _upcomingCards[i].SetBounds(left + c * (cardW + gap), y + r * (cardH + gap), cardW, cardH);
        }
        int rows = (_upcomingCards.Length + cols - 1) / cols;
        y += rows * cardH + Math.Max(0, rows - 1) * gap + Px(28);

        AutoScrollMinSize = new Size(0, y - scrollY);
    }

    private sealed class StatPill : Control
    {
        private readonly string _caption;
        private string _value = "0";
        private bool _dark = true;
        private Color _accent, _ink;

        [System.ComponentModel.DesignerSerializationVisibility(System.ComponentModel.DesignerSerializationVisibility.Hidden)]
        public string Value { get => _value; set { _value = value; Invalidate(); } }

        public StatPill(string name, string caption)
        {
            Name = name;
            _caption = caption;
            SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true);
        }

        public void ApplyTheme(bool dark, Color accent, Color ink)
        {
            _dark = dark; _accent = accent; _ink = ink;
            BackColor = ControlTokens.For(dark).Canvas;
            Invalidate();
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            Graphics g = e.Graphics;
            ControlTokens t = ControlTokens.For(_dark);
            g.Clear(BackColor);
            g.SmoothingMode = SmoothingMode.AntiAlias;
            g.TextRenderingHint = System.Drawing.Text.TextRenderingHint.ClearTypeGridFit;
            float s = DeviceDpi / 96f;
            RectangleF rect = new(0.5f, 0.5f, Width - 1, Height - 1);
            using var path = Rounded(rect, 8 * s);
            using var bg = new SolidBrush(t.Panel);
            using var border = new Pen(t.Border);
            g.FillPath(bg, path);
            g.DrawPath(border, path);

            using var valF = new Font("Segoe UI", 17f * s, FontStyle.Bold, GraphicsUnit.Pixel);
            using var capF = new Font("Segoe UI", 11f * s, FontStyle.Regular, GraphicsUnit.Pixel);
            using var vb = new SolidBrush(_ink.IsEmpty ? t.Text : _ink);
            using var cb = new SolidBrush(t.Muted);
            using var fmt = new StringFormat { Alignment = StringAlignment.Center, LineAlignment = StringAlignment.Center };
            g.DrawString(_value, valF, vb, new RectangleF(4 * s, 6 * s, Width - 8 * s, 24 * s), fmt);
            g.DrawString(_caption, capF, cb, new RectangleF(4 * s, 32 * s, Width - 8 * s, 18 * s), fmt);
        }
    }

    private sealed class FeaturedGameCard : Control
    {
        private readonly FluentButton _primaryBtn = new() { Name = "ArcadeHomeOpenSudoku", Text = "Hrát Sudoku", Primary = true };
        private readonly FluentButton _secondaryBtn = new() { Name = "ArcadeHomeResumeSudoku", Text = "Pokračovat v partii", Visible = false };
        private bool _dark = true;
        private bool _hasActive;
        private string _statusLine = "";
        private string _dailyLine = "";

        public event Action? OpenSetupClicked;
        public event Action? ResumeClicked;

        public FeaturedGameCard()
        {
            Name = "ArcadeSudokuCard";
            SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true);
            _primaryBtn.Click += (_, _) => OpenSetupClicked?.Invoke();
            _secondaryBtn.Click += (_, _) => ResumeClicked?.Invoke();
            Controls.AddRange([_primaryBtn, _secondaryBtn]);
            Layout += (_, _) => PlaceButtons();
        }

        public void UpdateState(ArcadeDocument doc, DateOnly today)
        {
            bool dailyDone = doc.SudokuStats.CompletedDailies.Contains(today);
            _dailyLine = dailyDone ? "✓ Dnešní výzva splněna" : "★ Dnešní výzva je připravena";

            if (doc.ActiveSudoku is { } active)
            {
                _hasActive = true;
                int filled = active.Values.Count(v => v > 0);
                string time = TimeSpan.FromSeconds(active.ElapsedSeconds).ToString(@"mm\:ss");
                string kind = active.DailyDate is { } d ? $"Denní výzva {d:d. M.}" : SudokuEngine.DifficultyLabel(active.Difficulty);
                _statusLine = $"Rozehraná partie: {kind}  ·  {filled}/81 polí  ·  Čas {time}";
                _secondaryBtn.Visible = true;
                _primaryBtn.Text = "Nastavení / Nová hra";
                _primaryBtn.Primary = false;
                _secondaryBtn.Primary = true;
            }
            else
            {
                _hasActive = false;
                _statusLine = doc.SudokuStats.TotalWon > 0
                    ? $"Vyhráno her: {doc.SudokuStats.TotalWon}"
                    : "4 obtížnosti, poznámky tužkou, nápovědy a denní výzva";
                _secondaryBtn.Visible = false;
                _primaryBtn.Text = "Nastavit a hrát";
                _primaryBtn.Primary = true;
            }
            ApplyTheme(_dark);
            PlaceButtons();
            Invalidate();
        }

        public void ApplyTheme(bool dark)
        {
            _dark = dark;
            ControlTokens t = ControlTokens.For(dark);
            Color accent = ModuleIdentity.For(ArcadeModule.Id).AccentFor(dark);
            Color onAccent = dark ? ControlTokens.Dark.Canvas : Color.White;
            BackColor = t.Canvas;

            foreach (FluentButton b in new[] { _primaryBtn, _secondaryBtn })
            {
                b.Accent = accent;
                b.BackColor = t.Panel;
                b.ForeColor = b.Primary ? onAccent : t.Text;
                b.Invalidate();
            }
            Invalidate();
        }

        private float S => DeviceDpi / 96f;
        private int Px(float v) => (int)Math.Round(v * S);

        private void PlaceButtons()
        {
            int left = Width < Px(560) ? Px(18) : Px(136);
            int btnH = Px(36);
            int y = Height - Px(16) - btnH;
            if (_hasActive)
            {
                int w1 = Px(168), w2 = Px(168);
                _secondaryBtn.SetBounds(left, y, w1, btnH);
                _primaryBtn.SetBounds(left + w1 + Px(10), y, w2, btnH);
            }
            else
            {
                _primaryBtn.SetBounds(left, y, Px(164), btnH);
            }
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            Graphics g = e.Graphics;
            ControlTokens t = ControlTokens.For(_dark);
            ModuleIdentity id = ModuleIdentity.For(ArcadeModule.Id);
            Color accent = id.AccentFor(_dark);
            Color ink = id.Ink(_dark);
            float s = S;

            g.Clear(BackColor);
            g.SmoothingMode = SmoothingMode.AntiAlias;
            g.TextRenderingHint = System.Drawing.Text.TextRenderingHint.ClearTypeGridFit;

            RectangleF card = new(0.5f, 0.5f, Width - 1, Height - 1);
            using var path = Rounded(card, 10 * s);
            using var bg = new SolidBrush(t.Panel);
            using var border = new Pen(Blend(t.Border, accent, 35), 1.2f);
            g.FillPath(bg, path);
            g.DrawPath(border, path);

            // Left accent bar
            var clip = g.Save();
            g.SetClip(path, CombineMode.Intersect);
            using (var bar = new SolidBrush(accent)) g.FillRectangle(bar, 0, 0, 4 * s, Height);
            g.Restore(clip);

            bool showArt = Width >= Px(560);
            if (showArt)
            {
                DrawMiniSudokuArt(g, new RectangleF(20 * s, (Height - 92 * s) / 2f, 92 * s, 92 * s), t, accent, ink, s);
            }

            float tx = showArt ? 136 * s : 18 * s;
            float tw = Math.Max(120 * s, Width - tx - 18 * s);
            using var titleF = new Font("Segoe UI", 19f * s, FontStyle.Bold, GraphicsUnit.Pixel);
            using var descF = new Font("Segoe UI", 13f * s, FontStyle.Regular, GraphicsUnit.Pixel);
            using var metaF = new Font("Segoe UI", 12f * s, FontStyle.Bold, GraphicsUnit.Pixel);
            using var tb = new SolidBrush(t.Text);
            using var mb = new SolidBrush(t.Muted);
            using var ab = new SolidBrush(ink);

            g.DrawString("Sudoku", titleF, tb, new RectangleF(tx, 16 * s, tw, 26 * s));

            // Independent game version pill next to the game title
            string verText = "v" + SudokuInfo.Version;
            float titleW = g.MeasureString("Sudoku", titleF).Width;
            using var verF = new Font("Segoe UI", 10.5f * s, FontStyle.Bold, GraphicsUnit.Pixel);
            float verW = Math.Max(46 * s, g.MeasureString(verText, verF).Width + 14 * s);
            float verH = 20 * s;
            RectangleF verRect = new(tx + titleW + 8 * s, 19 * s, verW, verH);
            using (var vp = Rounded(verRect, verH / 2f))
            using (var vbg = new SolidBrush(Color.FromArgb(_dark ? 34 : 24, accent)))
            using (var vpen = new Pen(Color.FromArgb(_dark ? 115 : 95, accent), 1f * s))
            using (var vfmt = new StringFormat { Alignment = StringAlignment.Center, LineAlignment = StringAlignment.Center })
            {
                g.FillPath(vbg, vp);
                g.DrawPath(vpen, vp);
                g.DrawString(verText, verF, ab, verRect, vfmt);
            }

            g.DrawString("Klasická logická hra 9×9 s garantovaně jediným řešením.", descF, mb, new RectangleF(tx, 46 * s, tw, 22 * s));
            g.DrawString(_dailyLine, metaF, ab, new RectangleF(tx, 72 * s, tw, 20 * s));
            g.DrawString(_statusLine, descF, _hasActive ? tb : mb, new RectangleF(tx, 94 * s, tw, 22 * s));
        }

        private static void DrawMiniSudokuArt(Graphics g, RectangleF box, ControlTokens t, Color accent, Color ink, float s)
        {
            using var bgPath = Rounded(box, 10 * s);
            using var bg = new SolidBrush(t.Raised);
            using var border = new Pen(Blend(t.Border, accent, 40), 1.4f * s);
            g.FillPath(bg, bgPath);
            g.DrawPath(border, bgPath);

            float pad = 10 * s;
            float side = box.Width - pad * 2;
            float cell = side / 3f;
            float x0 = box.X + pad, y0 = box.Y + pad;

            // Highlight center cell
            using (var hi = new SolidBrush(Blend(t.Raised, accent, 32)))
                g.FillRectangle(hi, x0 + cell, y0 + cell, cell, cell);

            using var linePen = new Pen(Blend(t.Border, t.Text, 30), 1.2f * s);
            for (int k = 1; k <= 2; k++)
            {
                g.DrawLine(linePen, x0 + k * cell, y0, x0 + k * cell, y0 + side);
                g.DrawLine(linePen, x0, y0 + k * cell, x0 + side, y0 + k * cell);
            }
            g.DrawRectangle(linePen, x0, y0, side, side);

            string[] nums = ["5", "", "3", "", "9", "", "7", "", "1"];
            using var f = new Font("Segoe UI", 13f * s, FontStyle.Bold, GraphicsUnit.Pixel);
            using var fmt = new StringFormat { Alignment = StringAlignment.Center, LineAlignment = StringAlignment.Center };
            for (int i = 0; i < 9; i++)
            {
                if (nums[i].Length == 0) continue;
                int r = i / 3, c = i % 3;
                using var b = new SolidBrush(i == 4 ? ink : t.Text);
                g.DrawString(nums[i], f, b, new RectangleF(x0 + c * cell, y0 + r * cell, cell, cell), fmt);
            }
        }
    }

    private sealed class UpcomingGameCard : Control
    {
        private readonly string _title;
        private readonly string _desc;
        private bool _dark = true;

        public UpcomingGameCard(string name, string title, string desc)
        {
            Name = name;
            _title = title;
            _desc = desc;
            SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true);
        }

        public void ApplyTheme(bool dark)
        {
            _dark = dark;
            BackColor = ControlTokens.For(dark).Canvas;
            Invalidate();
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            Graphics g = e.Graphics;
            ControlTokens t = ControlTokens.For(_dark);
            float s = DeviceDpi / 96f;
            g.Clear(BackColor);
            g.SmoothingMode = SmoothingMode.AntiAlias;
            g.TextRenderingHint = System.Drawing.Text.TextRenderingHint.ClearTypeGridFit;

            RectangleF rect = new(0.5f, 0.5f, Width - 1, Height - 1);
            using var path = Rounded(rect, 8 * s);
            using var bg = new SolidBrush(Blend(t.Canvas, t.Panel, 55));
            using var pen = new Pen(t.Border, 1f) { DashStyle = DashStyle.Dash };
            g.FillPath(bg, path);
            g.DrawPath(pen, path);

            using var tf = new Font("Segoe UI", 14f * s, FontStyle.Bold, GraphicsUnit.Pixel);
            using var bf = new Font("Segoe UI", 11.5f * s, FontStyle.Regular, GraphicsUnit.Pixel);
            using var badgeF = new Font("Segoe UI", 10f * s, FontStyle.Bold, GraphicsUnit.Pixel);
            using var tb = new SolidBrush(Blend(t.Text, t.Muted, 35));
            using var mb = new SolidBrush(t.Muted);

            g.DrawString(_title, tf, tb, new RectangleF(14 * s, 12 * s, Width - 28 * s, 22 * s));
            g.DrawString(_desc, bf, mb, new RectangleF(14 * s, 38 * s, Width - 28 * s, 40 * s));
            g.DrawString("Připravujeme", badgeF, mb, new RectangleF(14 * s, Height - 26 * s, Width - 28 * s, 18 * s));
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
}
