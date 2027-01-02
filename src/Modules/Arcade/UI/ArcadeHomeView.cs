using System.Drawing.Drawing2D;
using RadimHub.Controls;
using RadimHub.Modules.Arcade.Common;
using RadimHub.Modules.Arcade.Data;
using RadimHub.Modules.Arcade.Game2048;
using RadimHub.Modules.Arcade.Memory;
using RadimHub.Modules.Arcade.Minesweeper;
using RadimHub.Modules.Arcade.Sudoku;
using RadimHub.VisualIdentity;

namespace RadimHub.Modules.Arcade.UI;

internal enum ArcadeGameArtKind { Sudoku, Minesweeper, Game2048, Memory }

/// <summary>
/// Dedicated Home / Game Picker screen of the Arcade module: overview stats and a rich 2×2 gallery
/// of all 4 independently versioned mini-games (Sudoku, Hledání min, 2048, Pexeso), each with
/// custom vector mini-artwork, live version pill and direct Configure/Play or Resume actions.
/// </summary>
internal sealed class ArcadeHomeView : Panel
{
    private readonly Label _title = new() { Name = "ArcadeHomeTitle", Text = "Vítejte v Arcade", AutoSize = true, UseMnemonic = false };
    private readonly Label _subtitle = new() { Name = "ArcadeHomeSubtitle", AutoSize = false, UseMnemonic = false,
        Text = "Vyberte si minihru pro chvilku oddychu. Každá hra má vlastní nastavení, 4 vizuální motivy a automaticky si pamatuje rozehraný postup." };
    private readonly Label _secAvailable = new() { Text = "Dostupné minihry", AutoSize = true, UseMnemonic = false };

    private readonly StatPill _pillWon = new("ArcadeHomeWon", "Vyhrané hry");
    private readonly StatPill _pillStreak = new("ArcadeHomeStreak", "Denní série");

    private readonly GameTileCard _sudokuCard;
    private readonly GameTileCard _minesCard;
    private readonly GameTileCard _game2048Card;
    private readonly GameTileCard _memoryCard;
    private readonly GameTileCard[] _cards;

    public event Action? OpenSudokuSetupRequested;
    public event Action? ResumeSudokuRequested;
    public event Action? OpenMinesSetupRequested;
    public event Action? ResumeMinesRequested;
    public event Action? Open2048SetupRequested;
    public event Action? Resume2048Requested;
    public event Action? OpenMemorySetupRequested;
    public event Action? ResumeMemoryRequested;

    public ArcadeHomeView()
    {
        Name = "ArcadeHomeView";
        Dock = DockStyle.Fill;
        AutoScroll = true;
        DoubleBuffered = true;

        _title.Font = new Font("Segoe UI", 18f, FontStyle.Bold);
        _subtitle.Font = new Font("Segoe UI", 10f);
        _secAvailable.Font = new Font("Segoe UI", 11f, FontStyle.Bold);

        _sudokuCard = new("ArcadeSudokuCard", "ArcadeHomeOpenSudoku", "ArcadeHomeResumeSudoku",
            ArcadeGameArtKind.Sudoku, SudokuInfo.Title, SudokuInfo.Version, SudokuInfo.Description);
        _minesCard = new("ArcadeMinesCard", "ArcadeHomeOpenMines", "ArcadeHomeResumeMines",
            ArcadeGameArtKind.Minesweeper, MinesweeperInfo.Title, MinesweeperInfo.Version, MinesweeperInfo.Description);
        _game2048Card = new("Arcade2048Card", "ArcadeHomeOpen2048", "ArcadeHomeResume2048",
            ArcadeGameArtKind.Game2048, Game2048Info.Title, Game2048Info.Version, Game2048Info.Description);
        _memoryCard = new("ArcadeMemoryCard", "ArcadeHomeOpenMemory", "ArcadeHomeResumeMemory",
            ArcadeGameArtKind.Memory, MemoryInfo.Title, MemoryInfo.Version, MemoryInfo.Description);

        _sudokuCard.OpenSetupClicked += () => OpenSudokuSetupRequested?.Invoke();
        _sudokuCard.ResumeClicked += () => ResumeSudokuRequested?.Invoke();
        _minesCard.OpenSetupClicked += () => OpenMinesSetupRequested?.Invoke();
        _minesCard.ResumeClicked += () => ResumeMinesRequested?.Invoke();
        _game2048Card.OpenSetupClicked += () => Open2048SetupRequested?.Invoke();
        _game2048Card.ResumeClicked += () => Resume2048Requested?.Invoke();
        _memoryCard.OpenSetupClicked += () => OpenMemorySetupRequested?.Invoke();
        _memoryCard.ResumeClicked += () => ResumeMemoryRequested?.Invoke();

        _cards = [_sudokuCard, _minesCard, _game2048Card, _memoryCard];

        Controls.AddRange([_title, _subtitle, _pillWon, _pillStreak, _secAvailable]);
        Controls.AddRange(_cards);
        PanelScroll.Attach(this);
        Layout += (_, _) => Arrange();
    }

    public void UpdateState(ArcadeDocument doc, DateOnly today)
    {
        int totalWon = doc.TotalWonAllGames;
        int streak = doc.SudokuStats.CurrentDailyStreak(today);
        _pillWon.Value = totalWon.ToString();
        _pillStreak.Value = $"{streak} {(streak == 1 ? "den" : streak is >= 2 and <= 4 ? "dny" : "dní")}";

        // 1. Sudoku
        bool dailyDone = doc.SudokuStats.CompletedDailies.Contains(today);
        string sudokuAccent = dailyDone ? "✓ Dnešní výzva splněna" : "★ Dnešní výzva je připravena";
        if (doc.ActiveSudoku is { } asud)
        {
            int filled = asud.Values.Count(v => v > 0);
            string kind = asud.DailyDate is { } d ? $"Denní {d:d. M.}" : SudokuEngine.DifficultyLabel(asud.Difficulty);
            _sudokuCard.UpdateState(sudokuAccent, $"Rozehráno: {kind} · {filled}/81 · {TimeSpan.FromSeconds(asud.ElapsedSeconds):mm\\:ss}", hasActive: true);
        }
        else
        {
            string info = doc.SudokuStats.TotalWon > 0
                ? $"Vyhráno: {doc.SudokuStats.TotalWon} · 4 obtížnosti a poznámky tužkou"
                : "4 obtížnosti, poznámky tužkou, nápovědy a denní výzva";
            _sudokuCard.UpdateState(sudokuAccent, info, hasActive: false);
        }

        // 2. Hledání min
        string minesAccent = doc.MinesweeperStats.TotalWon > 0
            ? $"✓ Vyčištěných polí: {doc.MinesweeperStats.TotalWon}"
            : "Bezpečný první klik · chord-click";
        if (doc.ActiveMinesweeper is { } amin)
        {
            var sp = MinesweeperInfo.Spec(amin.Difficulty);
            _minesCard.UpdateState(minesAccent, $"Rozehráno: {sp.Label} · {amin.RevealedCount}/{amin.SafeTotal} · {TimeSpan.FromSeconds(amin.ElapsedSeconds):mm\\:ss}", hasActive: true);
        }
        else
        {
            _minesCard.UpdateState(minesAccent, "Začátečník 9×9, Pokročilý 16×16 a Expert 24×16", hasActive: false);
        }

        // 3. 2048
        string g2048Accent = doc.Game2048Stats.BestScoreAny > 0
            ? $"★ Rekord: {doc.Game2048Stats.BestScoreAny:N0} b."
            : "Mřížky 4×4 i 5×5 · krok Zpět";
        if (doc.ActiveGame2048 is { } ag2)
        {
            int max = ag2.Cells.Length > 0 ? ag2.Cells.Max() : 0;
            _game2048Card.UpdateState(g2048Accent, $"Rozehráno: {Game2048Info.Label(ag2.Size)} · Skóre {ag2.Score:N0} · Max {max}", hasActive: true);
        }
        else
        {
            _game2048Card.UpdateState(g2048Accent, "Plynulé animace dlaždic, ovládání šipkami i myší", hasActive: false);
        }

        // 4. Pexeso
        string memAccent = doc.MemoryStats.TotalWon > 0
            ? $"✓ Dokončených her: {doc.MemoryStats.TotalWon}"
            : "4 sady ze 151 vektorových ikon";
        if (doc.ActiveMemory is { } amem)
        {
            var sp = MemoryInfo.Spec(amem.Size);
            int pairs = amem.Matched.Count(m => m) / 2;
            _memoryCard.UpdateState(memAccent, $"Rozehráno: {sp.Label} · Páry {pairs}/{sp.Pairs} · Tahy {amem.Moves}", hasActive: true);
        }
        else
        {
            _memoryCard.UpdateState(memAccent, "Velikosti 4×4, 6×4 a 6×6 · 3D otáčení kartiček", hasActive: false);
        }

        Arrange();
    }

    public void ApplyTheme(bool dark)
    {
        ControlTokens tokens = ControlTokens.For(dark);
        Color accent = ModuleIdentity.For(ArcadeModule.Id).AccentFor(dark);
        Color ink = ModuleIdentity.For(ArcadeModule.Id).Ink(dark);

        BackColor = tokens.Canvas;
        _title.ForeColor = _secAvailable.ForeColor = tokens.Text;
        _subtitle.ForeColor = tokens.Muted;
        _pillWon.ApplyTheme(dark, accent, ink);
        _pillStreak.ApplyTheme(dark, accent, ink);
        foreach (GameTileCard card in _cards) card.ApplyTheme(dark);
        PanelScroll.ApplyTheme(this, dark);
        Invalidate(true);
    }

    private float S => DeviceDpi / 96f;
    private int Px(float v) => (int)Math.Round(v * S);

    private void Arrange()
    {
        int viewW = Math.Max(Px(420), ClientSize.Width - SystemInformation.VerticalScrollBarWidth - Px(8));
        int maxW = Math.Min(viewW - Px(44), Px(940));
        int left = Math.Max(Px(22), (viewW - maxW) / 2);
        int scrollY = AutoScrollPosition.Y;
        int y = scrollY + Px(22);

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

        _secAvailable.Location = new Point(left, y);
        y += _secAvailable.PreferredHeight + Px(12);

        // 2×2 responsive gallery of all 4 games
        int cols = maxW >= Px(760) ? 2 : 1;
        int gap = Px(14);
        int cardW = (maxW - gap * (cols - 1)) / cols;
        int cardH = Px(cols == 2 ? 186 : 172);
        for (int i = 0; i < _cards.Length; i++)
        {
            int r = i / cols, c = i % cols;
            _cards[i].SetBounds(left + c * (cardW + gap), y + r * (cardH + gap), cardW, cardH);
        }
        int rows = (_cards.Length + cols - 1) / cols;
        y += rows * cardH + Math.Max(0, rows - 1) * gap + Px(28);

        AutoScrollMinSize = new Size(0, y - scrollY);
    }

    private sealed class StatPill : Control
    {
        private readonly string _caption;
        private string _value = "0";
        private bool _dark = true;
        private Color _ink;

        [System.ComponentModel.DesignerSerializationVisibility(System.ComponentModel.DesignerSerializationVisibility.Hidden)]
        public string Value { get => _value; set { _value = value; Invalidate(); } }

        public StatPill(string name, string caption)
        {
            Name = name; _caption = caption;
            SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true);
        }

        public void ApplyTheme(bool dark, Color accent, Color ink)
        {
            _dark = dark; _ink = ink;
            BackColor = ControlTokens.For(dark).Canvas;
            Invalidate();
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            ControlTokens t = ControlTokens.For(_dark);
            float s = DeviceDpi / 96f;
            e.Graphics.Clear(BackColor);
            e.Graphics.SmoothingMode = SmoothingMode.AntiAlias;
            e.Graphics.TextRenderingHint = System.Drawing.Text.TextRenderingHint.ClearTypeGridFit;
            using var path = ArcadeVisualThemes.Rounded(new RectangleF(0.5f, 0.5f, Width - 1, Height - 1), 8 * s);
            using var bg = new SolidBrush(t.Panel);
            using var pen = new Pen(t.Border);
            e.Graphics.FillPath(bg, path);
            e.Graphics.DrawPath(pen, path);

            using var valF = new Font("Segoe UI", 17f * s, FontStyle.Bold, GraphicsUnit.Pixel);
            using var capF = new Font("Segoe UI", 11f * s, FontStyle.Regular, GraphicsUnit.Pixel);
            using var vb = new SolidBrush(_ink.IsEmpty ? t.Text : _ink);
            using var cb = new SolidBrush(t.Muted);
            using var fmt = new StringFormat { Alignment = StringAlignment.Center, LineAlignment = StringAlignment.Center };
            e.Graphics.DrawString(_value, valF, vb, new RectangleF(4 * s, 6 * s, Width - 8 * s, 24 * s), fmt);
            e.Graphics.DrawString(_caption, capF, cb, new RectangleF(4 * s, 32 * s, Width - 8 * s, 18 * s), fmt);
        }
    }

    private sealed class GameTileCard : Control
    {
        private readonly ArcadeGameArtKind _art;
        private readonly string _title;
        private readonly string _version;
        private readonly string _desc;
        private readonly FluentButton _primaryBtn;
        private readonly FluentButton _resumeBtn;

        private bool _dark = true;
        private bool _hasActive;
        private string _accentLine = "";
        private string _statusLine = "";

        public event Action? OpenSetupClicked;
        public event Action? ResumeClicked;

        public GameTileCard(string name, string openBtnName, string resumeBtnName, ArcadeGameArtKind art, string title, string version, string desc)
        {
            Name = name;
            _art = art;
            _title = title;
            _version = "v" + version;
            _desc = desc;
            SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true);

            _primaryBtn = new FluentButton { Name = openBtnName, Text = "Nastavit a hrát", Primary = true };
            _resumeBtn = new FluentButton { Name = resumeBtnName, Text = "Pokračovat", Visible = false };
            _primaryBtn.Click += (_, _) => OpenSetupClicked?.Invoke();
            _resumeBtn.Click += (_, _) => ResumeClicked?.Invoke();
            Controls.AddRange([_primaryBtn, _resumeBtn]);
            Layout += (_, _) => PlaceButtons();
        }

        public void UpdateState(string accentLine, string statusLine, bool hasActive)
        {
            _accentLine = accentLine;
            _statusLine = statusLine;
            _hasActive = hasActive;
            _resumeBtn.Visible = hasActive;
            _resumeBtn.Primary = hasActive;
            _primaryBtn.Primary = !hasActive;
            _primaryBtn.Text = hasActive ? "Nastavení" : "Nastavit a hrát";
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
            foreach (FluentButton b in new[] { _primaryBtn, _resumeBtn })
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
            bool showArt = Width >= Px(360);
            int left = showArt ? Px(114) : Px(16);
            int btnH = Px(34);
            int y = Height - Px(14) - btnH;
            if (_hasActive)
            {
                int avail = Math.Max(Px(160), Width - left - Px(14));
                int w1 = Math.Min(Px(136), (avail - Px(8)) / 2);
                int w2 = Math.Min(Px(120), avail - w1 - Px(8));
                _resumeBtn.SetBounds(left, y, w1, btnH);
                _primaryBtn.SetBounds(left + w1 + Px(8), y, w2, btnH);
            }
            else
            {
                _primaryBtn.SetBounds(left, y, Px(154), btnH);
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
            using var path = ArcadeVisualThemes.Rounded(card, 11 * s);
            using var bg = new SolidBrush(t.Panel);
            using var border = new Pen(ArcadeVisualThemes.Blend(t.Border, accent, 32), 1.2f);
            g.FillPath(bg, path);
            g.DrawPath(border, path);

            var clip = g.Save();
            g.SetClip(path, CombineMode.Intersect);
            using (var bar = new SolidBrush(accent)) g.FillRectangle(bar, 0, 0, 4 * s, Height);
            g.Restore(clip);

            bool showArt = Width >= Px(360);
            if (showArt)
                DrawArtwork(g, _art, new RectangleF(18 * s, (Height - 80 * s) / 2f, 80 * s, 80 * s), t, accent, ink, _dark, s);

            float tx = showArt ? 114 * s : 16 * s;
            float tw = Math.Max(120 * s, Width - tx - 14 * s);
            using var titleF = new Font("Segoe UI", 17.5f * s, FontStyle.Bold, GraphicsUnit.Pixel);
            using var verF = new Font("Segoe UI", 10f * s, FontStyle.Bold, GraphicsUnit.Pixel);
            using var descF = new Font("Segoe UI", 11.8f * s, FontStyle.Regular, GraphicsUnit.Pixel);
            using var metaF = new Font("Segoe UI", 11.2f * s, FontStyle.Bold, GraphicsUnit.Pixel);
            using var tb = new SolidBrush(t.Text);
            using var mb = new SolidBrush(t.Muted);
            using var ab = new SolidBrush(ink);
            using var ell = new StringFormat { Trimming = StringTrimming.EllipsisCharacter, FormatFlags = StringFormatFlags.NoWrap };
            using var center = new StringFormat { Alignment = StringAlignment.Center, LineAlignment = StringAlignment.Center };

            g.DrawString(_title, titleF, tb, new RectangleF(tx, 14 * s, tw, 24 * s), ell);

            float titleW = g.MeasureString(_title, titleF).Width;
            float verW = Math.Max(42 * s, g.MeasureString(_version, verF).Width + 12 * s);
            float verH = 19 * s;
            if (tx + titleW + 6 * s + verW < Width - 12 * s)
            {
                RectangleF verR = new(tx + titleW + 6 * s, 17 * s, verW, verH);
                using var vp = ArcadeVisualThemes.Rounded(verR, verH / 2f);
                using var vbg = new SolidBrush(Color.FromArgb(_dark ? 34 : 24, accent));
                using var vpen = new Pen(Color.FromArgb(_dark ? 115 : 95, accent), 1f * s);
                g.FillPath(vbg, vp);
                g.DrawPath(vpen, vp);
                g.DrawString(_version, verF, ab, verR, center);
            }

            g.DrawString(_desc, descF, mb, new RectangleF(tx, 42 * s, tw, 34 * s));
            g.DrawString(_accentLine, metaF, ab, new RectangleF(tx, 80 * s, tw, 18 * s), ell);
            g.DrawString(_statusLine, descF, _hasActive ? tb : mb, new RectangleF(tx, 100 * s, tw, 20 * s), ell);
        }

        private static void DrawArtwork(Graphics g, ArcadeGameArtKind kind, RectangleF box, ControlTokens t, Color accent, Color ink, bool dark, float s)
        {
            using var bgPath = ArcadeVisualThemes.Rounded(box, 10 * s);
            using var bg = new SolidBrush(t.Raised);
            using var border = new Pen(ArcadeVisualThemes.Blend(t.Border, accent, 38), 1.3f * s);
            g.FillPath(bg, bgPath);
            g.DrawPath(border, bgPath);

            float pad = 9 * s;
            float side = box.Width - pad * 2;
            float x0 = box.X + pad, y0 = box.Y + pad;
            using var center = new StringFormat { Alignment = StringAlignment.Center, LineAlignment = StringAlignment.Center };

            switch (kind)
            {
                case ArcadeGameArtKind.Sudoku:
                {
                    float cell = side / 3f;
                    using (var hi = new SolidBrush(ArcadeVisualThemes.Blend(t.Raised, accent, 32)))
                        g.FillRectangle(hi, x0 + cell, y0 + cell, cell, cell);
                    using var lp = new Pen(ArcadeVisualThemes.Blend(t.Border, t.Text, 30), 1.1f * s);
                    for (int k = 1; k <= 2; k++)
                    {
                        g.DrawLine(lp, x0 + k * cell, y0, x0 + k * cell, y0 + side);
                        g.DrawLine(lp, x0, y0 + k * cell, x0 + side, y0 + k * cell);
                    }
                    g.DrawRectangle(lp, x0, y0, side, side);
                    using var nf = new Font("Segoe UI", 12f * s, FontStyle.Bold, GraphicsUnit.Pixel);
                    using var nb = new SolidBrush(t.Text);
                    using var ab = new SolidBrush(ink);
                    (int r, int c, string v, bool a)[] nums = [(0, 0, "5", false), (0, 2, "3", false), (1, 1, "9", true), (2, 0, "7", false), (2, 2, "1", false)];
                    foreach (var (r, c, v, a) in nums)
                        g.DrawString(v, nf, a ? ab : nb, new RectangleF(x0 + c * cell, y0 + r * cell, cell, cell), center);
                    break;
                }

                case ArcadeGameArtKind.Minesweeper:
                {
                    float gap = 3 * s;
                    float cell = (side - gap * 2) / 3f;
                    using var nf = new Font("Segoe UI", 11.5f * s, FontStyle.Bold, GraphicsUnit.Pixel);
                    for (int r = 0; r < 3; r++)
                    for (int c = 0; c < 3; c++)
                    {
                        RectangleF cr = new(x0 + c * (cell + gap), y0 + r * (cell + gap), cell, cell);
                        bool covered = (r == 0 && c == 2) || (r == 2 && c == 0) || (r == 1 && c == 1);
                        using var cp = ArcadeVisualThemes.Rounded(cr, 3.5f * s);
                        using var cb = new SolidBrush(covered ? ArcadeVisualThemes.Blend(t.Panel, accent, 20) : t.Panel);
                        using var cpen = new Pen(covered ? accent : t.Border, 1f);
                        g.FillPath(cb, cp);
                        g.DrawPath(cpen, cp);
                        if (r == 1 && c == 1)
                            ArcadeVisualThemes.DrawIcon(g, ArcadeIconKind.Flag, new RectangleF(cr.X + 2, cr.Y + 2, cr.Width - 4, cr.Height - 4), accent, s * 0.65f);
                        else if (r == 0 && c == 1)
                        {
                            using var b1 = new SolidBrush(Color.FromArgb(106, 184, 255));
                            g.DrawString("1", nf, b1, cr, center);
                        }
                        else if (r == 1 && c == 2)
                        {
                            using var b2 = new SolidBrush(Color.FromArgb(88, 222, 146));
                            g.DrawString("2", nf, b2, cr, center);
                        }
                    }
                    break;
                }

                case ArcadeGameArtKind.Game2048:
                {
                    float gap = 4 * s;
                    float cell = (side - gap) / 2f;
                    (int r, int c, string txt, Color bgc, Color fgc)[] tiles =
                    [
                        (0, 0, "2", dark ? Color.FromArgb(56, 68, 96) : Color.FromArgb(236, 230, 218), t.Text),
                        (0, 1, "8", Color.FromArgb(242, 152, 86), Color.White),
                        (1, 0, "16", Color.FromArgb(234, 110, 62), Color.White),
                        (1, 1, "64", Color.FromArgb(228, 72, 62), Color.White)
                    ];
                    using var nf = new Font("Segoe UI", 12.5f * s, FontStyle.Bold, GraphicsUnit.Pixel);
                    foreach (var (r, c, txt, bgc, fgc) in tiles)
                    {
                        RectangleF cr = new(x0 + c * (cell + gap), y0 + r * (cell + gap), cell, cell);
                        using var cp = ArcadeVisualThemes.Rounded(cr, 5 * s);
                        using var cb = new SolidBrush(bgc);
                        using var fb = new SolidBrush(fgc);
                        g.FillPath(cb, cp);
                        g.DrawString(txt, nf, fb, cr, center);
                    }
                    break;
                }

                case ArcadeGameArtKind.Memory:
                {
                    float gap = 5 * s;
                    float cw = (side - gap) / 2f;
                    float ch = side * 0.78f;
                    RectangleF c1 = new(x0, y0 + 2 * s, cw, ch);
                    RectangleF c2 = new(x0 + cw + gap, y0 + side - ch - 2 * s, cw, ch);
                    using (var p1 = ArcadeVisualThemes.Rounded(c1, 5 * s))
                    using (var b1 = new SolidBrush(ArcadeVisualThemes.Blend(t.Panel, accent, 24)))
                    using (var pen1 = new Pen(accent, 1.2f * s))
                    {
                        g.FillPath(b1, p1);
                        g.DrawPath(pen1, p1);
                        ArcadeVisualThemes.DrawIcon(g, ArcadeIconKind.Star, new RectangleF(c1.X + 4 * s, c1.Y + (c1.Height - 18 * s) / 2f, c1.Width - 8 * s, 18 * s), accent, s * 0.75f);
                    }
                    using (var p2 = ArcadeVisualThemes.Rounded(c2, 5 * s))
                    using (var b2 = new SolidBrush(t.Panel))
                    using (var pen2 = new Pen(Color.FromArgb(72, 214, 148), 1.3f * s))
                    {
                        g.FillPath(b2, p2);
                        g.DrawPath(pen2, p2);
                        CatalogIconRenderer.Draw(g, IconCatalog.All[0].Id, new RectangleF(c2.X + 4 * s, c2.Y + (c2.Height - 20 * s) / 2f, c2.Width - 8 * s, 20 * s),
                            new CatalogIconStyle(t.Text, t.Panel, dark));
                    }
                    break;
                }
            }
        }
    }
}
