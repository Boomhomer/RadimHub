using System.ComponentModel;
using System.Diagnostics;
using System.Drawing.Drawing2D;
using RadimHub.Controls;
using RadimHub.Modules.Arcade.Common;

namespace RadimHub.Modules.Arcade.Memory.UI;

/// <summary>
/// Premium 60 FPS Pexeso board: elevated 3D table, horizontal 3D card flip animations,
/// diamond-patterned card backs, multi-color vector IconCatalog card faces with Czech labels,
/// match celebration glow, peek hint and victory overlay.
/// </summary>
public sealed class MemoryBoardControl : Control
{
    private const double FlipMs = 240.0;
    private const double GlowMs = 460.0;

    private readonly System.Windows.Forms.Timer _animTimer = new() { Interval = 16 };
    private readonly System.Windows.Forms.Timer _mismatchTimer = new() { Interval = 760 };
    private readonly System.Windows.Forms.Timer _hintTimer = new() { Interval = 1150 };
    private readonly Stopwatch _clock = Stopwatch.StartNew();

    private double[] _flipStartMs = [];
    private bool[] _flipToFaceUp = [];
    private double[] _matchGlowStartMs = [];
    private readonly HashSet<int> _hintPeek = [];

    private MemoryGame? _game;
    private bool _dark = true;
    private string _boardTheme = ArcadeVisualThemes.ObsidianId;
    private int _hoverIndex = -1;
    private int _focusIndex = -1;
    private bool _keyboardActive;
    private Rectangle _frameRect;
    private Rectangle _boardRect;
    private RectangleF[] _cardRects = [];

    public Rectangle FrameBounds => _frameRect;

    public event Action<int>? CardClicked;
    public event Action? PauseToggleRequested;
    public event Action? HintRequested;

    public MemoryBoardControl()
    {
        Name = "MemoryBoard";
        AccessibleName = "Herní stůl Pexeso";
        TabStop = true;
        Cursor = Cursors.Hand;
        SetStyle(
            ControlStyles.UserPaint |
            ControlStyles.AllPaintingInWmPaint |
            ControlStyles.OptimizedDoubleBuffer |
            ControlStyles.ResizeRedraw |
            ControlStyles.Selectable |
            ControlStyles.SupportsTransparentBackColor,
            true);
        BackColor = Color.Transparent;

        _animTimer.Tick += (_, _) => OnAnimTick();
        _mismatchTimer.Tick += (_, _) =>
        {
            _mismatchTimer.Stop();
            if (_game is { PendingMismatch: true })
            {
                var (a, b) = _game.ClearMismatch();
                AnimateFlip(a, toFaceUp: false);
                AnimateFlip(b, toFaceUp: false);
            }
        };
        _hintTimer.Tick += (_, _) =>
        {
            _hintTimer.Stop();
            int[] peeked = [.. _hintPeek];
            _hintPeek.Clear();
            foreach (int idx in peeked)
                if (_game is not null && !_game.IsFaceUp(idx)) AnimateFlip(idx, toFaceUp: false);
            Invalidate();
        };
    }

    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    public MemoryGame? Game
    {
        get => _game;
        set
        {
            _game = value;
            _mismatchTimer.Stop();
            _hintTimer.Stop();
            _hintPeek.Clear();
            int n = value?.TotalCards ?? 0;
            _flipStartMs = new double[n];
            _flipToFaceUp = new bool[n];
            _matchGlowStartMs = new double[n];
            _cardRects = new RectangleF[n];
            _animTimer.Stop();
            _hoverIndex = -1;
            _focusIndex = -1;
            _keyboardActive = false;
            Invalidate();
        }
    }

    public void ApplyTheme(bool dark, string boardTheme)
    {
        _dark = dark;
        _boardTheme = ArcadeVisualThemes.Normalize(boardTheme);
        Invalidate();
    }

    public void AnimateFlip(int index, bool toFaceUp)
    {
        if (index < 0 || index >= _flipStartMs.Length) return;
        _flipStartMs[index] = _clock.Elapsed.TotalMilliseconds;
        _flipToFaceUp[index] = toFaceUp;
        StartAnim();
    }

    public void AnimateMatch(int a, int b)
    {
        double now = _clock.Elapsed.TotalMilliseconds;
        if (a >= 0 && a < _matchGlowStartMs.Length) _matchGlowStartMs[a] = now;
        if (b >= 0 && b < _matchGlowStartMs.Length) _matchGlowStartMs[b] = now;
        StartAnim();
    }

    public void ScheduleMismatchClose()
    {
        _mismatchTimer.Stop();
        _mismatchTimer.Start();
    }

    public void CancelMismatchTimer() => _mismatchTimer.Stop();

    public void ShowHintPeek(int a, int b)
    {
        _hintTimer.Stop();
        _hintPeek.Clear();
        if (a >= 0) { _hintPeek.Add(a); AnimateFlip(a, toFaceUp: true); }
        if (b >= 0) { _hintPeek.Add(b); AnimateFlip(b, toFaceUp: true); }
        _hintTimer.Start();
    }

    private void StartAnim()
    {
        if (!IsDisposed && !_animTimer.Enabled) _animTimer.Start();
        Invalidate();
    }

    private void OnAnimTick()
    {
        double now = _clock.Elapsed.TotalMilliseconds;
        bool active = false;
        for (int i = 0; i < _flipStartMs.Length; i++)
        {
            if (_flipStartMs[i] > 0)
            {
                if (now - _flipStartMs[i] < FlipMs) active = true;
                else _flipStartMs[i] = 0;
            }
            if (_matchGlowStartMs[i] > 0)
            {
                if (now - _matchGlowStartMs[i] < GlowMs) active = true;
                else _matchGlowStartMs[i] = 0;
            }
        }
        Invalidate();
        if (!active) _animTimer.Stop();
    }

    private float S => DeviceDpi / 96f;

    private void ComputeCardRects()
    {
        if (_game is null || _cardRects.Length != _game.TotalCards) return;
        float s = S;
        bool tight = ClientSize.Height < (int)(360 * s) || _game.Rows >= 6 && ClientSize.Height < (int)(440 * s);
        int shadowPad = (int)Math.Round((tight ? 7f : 14f) * s);
        int bezel = (int)Math.Round((tight ? 6f : 10f) * s);
        int inset = shadowPad + bezel;
        int availW = Math.Max(80, ClientSize.Width - inset * 2);
        int availH = Math.Max(80, ClientSize.Height - inset * 2);

        float gap = Math.Max(3f, (tight ? 4.5f : 9f) * s);
        float pad = Math.Max(4f, (tight ? 5.5f : 11f) * s);
        float maxCardW = (availW - pad * 2 - gap * (_game.Cols - 1)) / _game.Cols;
        float maxCardH = (availH - pad * 2 - gap * (_game.Rows - 1)) / _game.Rows;

        float cardH = Math.Min(maxCardH, Math.Min(maxCardW / 0.86f, 118f * s));
        float cardW = Math.Min(maxCardW, cardH * 0.88f);
        cardW = Math.Max(18f, cardW);
        cardH = Math.Max(20f, cardH);

        float gridW = cardW * _game.Cols + gap * (_game.Cols - 1);
        float gridH = cardH * _game.Rows + gap * (_game.Rows - 1);
        int bw = Math.Min(availW, (int)Math.Ceiling(gridW + pad * 2));
        int bh = Math.Min(availH, (int)Math.Ceiling(gridH + pad * 2));
        int bx = (ClientSize.Width - bw) / 2;
        int by = (ClientSize.Height - bh) / 2;

        _boardRect = new Rectangle(bx, by, bw, bh);
        _frameRect = new Rectangle(bx - bezel, by - bezel, bw + bezel * 2, bh + bezel * 2);

        float x0 = bx + (bw - gridW) / 2f;
        float y0 = by + (bh - gridH) / 2f;
        for (int i = 0; i < _game.TotalCards; i++)
        {
            int r = i / _game.Cols, c = i % _game.Cols;
            _cardRects[i] = new RectangleF(x0 + c * (cardW + gap), y0 + r * (cardH + gap), cardW, cardH);
        }
    }

    private int CardAt(Point p)
    {
        for (int i = 0; i < _cardRects.Length; i++)
            if (_cardRects[i].Contains(p)) return i;
        return -1;
    }

    protected override void OnMouseMove(MouseEventArgs e)
    {
        base.OnMouseMove(e);
        int idx = _game is { Paused: false, Completed: false } ? CardAt(e.Location) : -1;
        if (idx != _hoverIndex) { _hoverIndex = idx; Invalidate(); }
    }

    protected override void OnMouseLeave(EventArgs e)
    {
        base.OnMouseLeave(e);
        if (_hoverIndex >= 0) { _hoverIndex = -1; Invalidate(); }
    }

    protected override void OnMouseDown(MouseEventArgs e)
    {
        base.OnMouseDown(e);
        Focus();
        if (e.Button != MouseButtons.Left || _game is null) return;
        if (_game.Paused) { PauseToggleRequested?.Invoke(); return; }
        if (_game.Completed) return;
        int idx = CardAt(e.Location);
        if (idx >= 0) { _focusIndex = idx; _keyboardActive = false; CardClicked?.Invoke(idx); }
    }

    internal void TestKeyDown(Keys key) => OnKeyDown(new KeyEventArgs(key));

    protected override bool IsInputKey(Keys keyData)
    {
        Keys code = keyData & Keys.KeyCode;
        if (code is Keys.Up or Keys.Down or Keys.Left or Keys.Right) return true;
        return base.IsInputKey(keyData);
    }

    protected override void OnKeyDown(KeyEventArgs e)
    {
        base.OnKeyDown(e);
        if (_game is null) return;
        if (e.KeyCode == Keys.P) { PauseToggleRequested?.Invoke(); e.Handled = e.SuppressKeyPress = true; return; }
        if (_game.Paused)
        {
            if (e.KeyCode == Keys.Space) { PauseToggleRequested?.Invoke(); e.Handled = e.SuppressKeyPress = true; }
            return;
        }
        if (e.KeyCode == Keys.H) { HintRequested?.Invoke(); e.Handled = e.SuppressKeyPress = true; return; }
        if (_game.Completed) return;

        int cur = _focusIndex < 0 || _focusIndex >= _game.TotalCards ? 0 : _focusIndex;
        int r = cur / _game.Cols, c = cur % _game.Cols;
        switch (e.KeyCode)
        {
            case Keys.Left or Keys.A: _focusIndex = r * _game.Cols + (c + _game.Cols - 1) % _game.Cols; _keyboardActive = true; Invalidate(); e.Handled = true; return;
            case Keys.Right or Keys.D: _focusIndex = r * _game.Cols + (c + 1) % _game.Cols; _keyboardActive = true; Invalidate(); e.Handled = true; return;
            case Keys.Up or Keys.W: _focusIndex = ((r + _game.Rows - 1) % _game.Rows) * _game.Cols + c; _keyboardActive = true; Invalidate(); e.Handled = true; return;
            case Keys.Down or Keys.S: _focusIndex = ((r + 1) % _game.Rows) * _game.Cols + c; _keyboardActive = true; Invalidate(); e.Handled = true; return;
            case Keys.Enter or Keys.Space:
                _focusIndex = cur;
                _keyboardActive = true;
                CardClicked?.Invoke(cur);
                e.Handled = e.SuppressKeyPress = true;
                return;
        }
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        ComputeCardRects();
        if (_game is null || _boardRect.Width < 60) return;

        Graphics g = e.Graphics;
        ArcadeVisualPalette pal = ArcadeVisualThemes.Resolve(_boardTheme, _dark);
        float s = S;
        g.SmoothingMode = SmoothingMode.AntiAlias;
        g.TextRenderingHint = System.Drawing.Text.TextRenderingHint.ClearTypeGridFit;

        float frameRadius = 16f * s;
        ArcadeVisualThemes.DrawSoftShadow(g, _frameRect, frameRadius, pal.ShadowColor, s, layers: 6, offsetY: 5f);

        using (var fp = ArcadeVisualThemes.Rounded(_frameRect, frameRadius))
        using (var fbg = new LinearGradientBrush(_frameRect, pal.FrameTop, pal.FrameBottom, 90f))
        using (var fpen = new Pen(pal.FrameBorder, Math.Max(1.3f, 1.4f * s)))
        {
            g.FillPath(fbg, fp);
            g.DrawPath(fpen, fp);
            using var sheen = new Pen(ArcadeVisualThemes.Alpha(pal.FrameHighlight, pal.IsLightBoard ? 185 : 85), 1f * s);
            g.DrawLine(sheen, _frameRect.Left + frameRadius, _frameRect.Top + 1f * s, _frameRect.Right - frameRadius, _frameRect.Top + 1f * s);
        }

        using (var bp = ArcadeVisualThemes.Rounded(_boardRect, 12f * s))
        using (var bbg = new SolidBrush(pal.CellBgA))
            g.FillPath(bbg, bp);

        double nowMs = _clock.Elapsed.TotalMilliseconds;
        using var center = new StringFormat { Alignment = StringAlignment.Center, LineAlignment = StringAlignment.Center, Trimming = StringTrimming.EllipsisCharacter, FormatFlags = StringFormatFlags.NoWrap };

        for (int i = 0; i < _game.TotalCards; i++)
        {
            RectangleF baseR = _cardRects[i];
            if (baseR.Width < 8) continue;

            bool logicalFaceUp = !_game.Paused && (_game.IsFaceUp(i) || _hintPeek.Contains(i));
            bool showFace = logicalFaceUp;
            float scaleX = 1f;

            if (_flipStartMs[i] > 0)
            {
                double t = Math.Clamp((nowMs - _flipStartMs[i]) / FlipMs, 0.0, 1.0);
                double angle = t * Math.PI;
                scaleX = Math.Max(0.05f, (float)Math.Abs(Math.Cos(angle)));
                bool pastHalf = t >= 0.5;
                showFace = pastHalf ? _flipToFaceUp[i] : !_flipToFaceUp[i];
            }

            bool hover = !_game.Paused && !_game.Completed && (i == _hoverIndex || (_keyboardActive && Focused && i == _focusIndex)) && !_game.Matched[i] && !showFace;
            float liftY = hover ? -2.5f * s : 0f;
            float drawW = baseR.Width * scaleX;
            RectangleF r = new(baseR.X + (baseR.Width - drawW) / 2f, baseR.Y + liftY, drawW, baseR.Height);
            float cardR = Math.Clamp(Math.Min(baseR.Width, baseR.Height) * 0.14f, 6f, 11f * s);

            // Glow pulse on newly matched pair
            if (_matchGlowStartMs[i] > 0)
            {
                double mt = (nowMs - _matchGlowStartMs[i]) / GlowMs;
                if (mt is >= 0 and <= 1)
                {
                    float intensity = (float)Math.Sin(mt * Math.PI);
                    RectangleF gr = new(r.X - 3f * s, r.Y - 3f * s, r.Width + 6f * s, r.Height + 6f * s);
                    using var gp = ArcadeVisualThemes.Rounded(gr, cardR + 2f * s);
                    using var gb = new SolidBrush(ArcadeVisualThemes.Alpha(pal.SuccessInk, (int)(intensity * 135)));
                    g.FillPath(gb, gp);
                }
            }

            if (showFace)
            {
                bool matched = _game.Matched[i];
                bool isHint = _hintPeek.Contains(i) && !matched;
                Color faceTop = pal.IsLightBoard
                    ? (matched ? ArcadeVisualThemes.Blend(Color.White, pal.SuccessInk, 12) : Color.White)
                    : (matched ? ArcadeVisualThemes.Blend(pal.SurfaceTop, pal.SuccessInk, 16) : ArcadeVisualThemes.Blend(pal.SurfaceTop, pal.FrameHighlight, 16));
                Color faceBot = pal.IsLightBoard
                    ? (matched ? ArcadeVisualThemes.Blend(pal.FrameBottom, pal.SuccessInk, 10) : pal.FrameBottom)
                    : (matched ? ArcadeVisualThemes.Blend(pal.SurfaceBottom, pal.SuccessInk, 14) : pal.SurfaceBottom);
                Color bdr = matched ? pal.SuccessInk : isHint ? pal.AccentGlow : pal.Accent;

                using (var cp = ArcadeVisualThemes.Rounded(r, cardR))
                using (var cbg = new LinearGradientBrush(r, faceTop, faceBot, 90f))
                using (var cpen = new Pen(bdr, matched ? 1.5f * s : 1.7f * s))
                {
                    g.FillPath(cbg, cp);
                    g.DrawPath(cpen, cp);
                }

                // Draw crisp vector icon from IconCatalog when card is wide enough (not edge-on mid-flip)
                if (scaleX > 0.28f)
                {
                    bool showLabel = baseR.Height >= 66f * s;
                    float iconMax = Math.Min(r.Width * 0.62f, (showLabel ? r.Height * 0.52f : r.Height * 0.62f));
                    float medDia = Math.Min(r.Width * 0.72f, iconMax * 1.32f);
                    float medX = r.X + (r.Width - medDia) / 2f;
                    float medY = r.Y + (showLabel ? (r.Height - 18f * s - medDia) / 2f + 2f * s : (r.Height - medDia) / 2f);

                    // Subtle circular medallion behind the vector icon
                    using (var mb = new SolidBrush(ArcadeVisualThemes.Alpha(matched ? pal.SuccessInk : pal.Accent, pal.IsLightBoard ? 24 : 30)))
                        g.FillEllipse(mb, medX, medY, medDia, medDia);

                    RectangleF iconBox = new(r.X + (r.Width - iconMax) / 2f, medY + (medDia - iconMax) / 2f, iconMax, iconMax);
                    var style = new CatalogIconStyle(pal.InkPrimary, faceTop, !pal.IsLightBoard) { Stroke = 1.6f };
                    CatalogIconRenderer.Draw(g, _game.IconIds[i], iconBox, style);

                    if (showLabel)
                    {
                        float lblPx = Math.Clamp(baseR.Width * 0.135f, 8.5f, 11.2f * s);
                        using var lblF = new Font("Segoe UI", lblPx, FontStyle.Bold, GraphicsUnit.Pixel);
                        using var lb = new SolidBrush(matched ? pal.SuccessInk : pal.SurfaceMuted);
                        g.DrawString(_game.IconNames[i], lblF, lb, new RectangleF(r.X + 3f, r.Bottom - 18f * s, r.Width - 6f, 15f * s), center);
                    }

                    if (matched)
                    {
                        float ckSz = 13f * s;
                        RectangleF ck = new(r.Right - ckSz - 4f * s, r.Top + 4f * s, ckSz, ckSz);
                        using var ckBg = new SolidBrush(pal.SuccessInk);
                        using var ckF = new Font("Segoe UI", 8.8f * s, FontStyle.Bold, GraphicsUnit.Pixel);
                        using var ckTx = new SolidBrush(pal.OnAccent);
                        g.FillEllipse(ckBg, ck);
                        g.DrawString("✓", ckF, ckTx, ck, center);
                    }
                }
            }
            else
            {
                // Elegant card back with subtle diamond motif & accent emblem
                Color backTop = hover
                    ? ArcadeVisualThemes.Blend(pal.FrameTop, pal.Accent, pal.IsLightBoard ? 22 : 34)
                    : ArcadeVisualThemes.Blend(pal.FrameTop, pal.Accent, pal.IsLightBoard ? 10 : 16);
                Color backBot = hover
                    ? ArcadeVisualThemes.Blend(pal.FrameBottom, pal.Accent, pal.IsLightBoard ? 16 : 24)
                    : ArcadeVisualThemes.Blend(pal.FrameBottom, pal.Accent, pal.IsLightBoard ? 6 : 10);
                Color backBdr = hover ? pal.Accent : pal.SurfaceBorder;

                using var cp = ArcadeVisualThemes.Rounded(r, cardR);
                using (var cbg = new LinearGradientBrush(r, backTop, backBot, 90f))
                using (var cpen = new Pen(backBdr, hover ? 1.7f * s : 1.1f * s))
                {
                    g.FillPath(cbg, cp);
                    g.DrawPath(cpen, cp);
                }

                if (scaleX > 0.3f && r.Width > 22)
                {
                    // Inner ornamental frame + diamond emblem
                    RectangleF inner = new(r.X + 4.5f * s, r.Y + 4.5f * s, r.Width - 9f * s, r.Height - 9f * s);
                    using var ip = ArcadeVisualThemes.Rounded(inner, Math.Max(3f, cardR - 3f * s));
                    using var ipen = new Pen(ArcadeVisualThemes.Alpha(pal.Accent, hover ? 120 : 58), 1f * s);
                    g.DrawPath(ipen, ip);

                    float cx = r.X + r.Width / 2f, cy = r.Y + r.Height / 2f;
                    float dr = Math.Min(r.Width, r.Height) * 0.19f;
                    PointF[] diamond = [new(cx, cy - dr), new(cx + dr * 0.85f, cy), new(cx, cy + dr), new(cx - dr * 0.85f, cy)];
                    using var db = new SolidBrush(ArcadeVisualThemes.Alpha(pal.Accent, hover ? 130 : 65));
                    g.FillPolygon(db, diamond);
                }
            }
        }

        // Crisp keyboard focus outline visible on both face-down and face-up / matched cards
        if (_keyboardActive && Focused && !_game.Paused && !_game.Completed && _focusIndex >= 0 && _focusIndex < _cardRects.Length)
        {
            RectangleF fr = _cardRects[_focusIndex];
            if (fr.Width >= 8)
            {
                float cardR = Math.Clamp(Math.Min(fr.Width, fr.Height) * 0.14f, 6f, 11f * s);
                RectangleF ring = new(fr.X - 1.5f * s, fr.Y - 1.5f * s, fr.Width + 3f * s, fr.Height + 3f * s);
                using var rp = ArcadeVisualThemes.Rounded(ring, cardR + 1.5f * s);
                using var glow = new Pen(ArcadeVisualThemes.Alpha(pal.AccentGlow, 100), 4f * s);
                using var pen = new Pen(pal.Accent, Math.Max(2f, 2.2f * s));
                g.DrawPath(glow, rp);
                g.DrawPath(pen, rp);
            }
        }

        // Paused or Victory overlay
        if (_game.Paused)
        {
            using var bp = ArcadeVisualThemes.Rounded(_boardRect, 12f * s);
            using var veil = new SolidBrush(ArcadeVisualThemes.Alpha(pal.FrameBottom, pal.IsLightBoard ? 235 : 228));
            g.FillPath(veil, bp);
            using var tf = new Font("Segoe UI", 22f * s, FontStyle.Bold, GraphicsUnit.Pixel);
            using var sf = new Font("Segoe UI", 13f * s, FontStyle.Regular, GraphicsUnit.Pixel);
            using var tb = new SolidBrush(pal.InkPrimary);
            using var mb = new SolidBrush(pal.InkSecondary);
            g.DrawString("Hra pozastavena", tf, tb, new RectangleF(_boardRect.Left, _boardRect.Top + _boardRect.Height * 0.40f, _boardRect.Width, 34 * s), center);
            g.DrawString("Kliknutím nebo stiskem Mezerníku pokračujte", sf, mb, new RectangleF(_boardRect.Left, _boardRect.Top + _boardRect.Height * 0.50f, _boardRect.Width, 24 * s), center);
        }
        else if (_game.Completed)
        {
            int bh = (int)Math.Round(108 * s);
            int bw = Math.Min(_boardRect.Width - (int)(24 * s), (int)(350 * s));
            RectangleF banner = new(_boardRect.Left + (_boardRect.Width - bw) / 2f, _boardRect.Top + (_boardRect.Height - bh) / 2f, bw, bh);
            ArcadeVisualThemes.DrawSoftShadow(g, banner, 14f * s, pal.ShadowColor, s, layers: 5, offsetY: 4f);
            using var bp = ArcadeVisualThemes.Rounded(banner, 14f * s);
            using var bg = new LinearGradientBrush(banner, pal.SurfaceTop, pal.SurfaceBottom, 90f);
            using var pen = new Pen(pal.SuccessInk, 2f * s);
            g.FillPath(bg, bp);
            g.DrawPath(pen, bp);

            float isz = 26f * s;
            ArcadeVisualThemes.DrawIcon(g, ArcadeIconKind.Trophy,
                new RectangleF(banner.Left + (banner.Width - isz) / 2f, banner.Top + 10f * s, isz, isz), pal.SuccessInk, s);

            using var tf = new Font("Segoe UI", 19f * s, FontStyle.Bold, GraphicsUnit.Pixel);
            using var sf = new Font("Segoe UI", 12f * s, FontStyle.Regular, GraphicsUnit.Pixel);
            using var tb = new SolidBrush(pal.SurfaceText);
            using var mb = new SolidBrush(pal.SurfaceMuted);
            string time = TimeSpan.FromSeconds(_game.ElapsedSeconds).ToString(@"mm\:ss");
            g.DrawString("Všechny páry nalezeny!", tf, tb, new RectangleF(banner.Left, banner.Top + 40f * s, banner.Width, 26f * s), center);
            g.DrawString($"Tahy: {_game.Moves}  ·  Čas {time}  ·  Nejdelší série: ×{_game.BestStreak}", sf, mb,
                new RectangleF(banner.Left, banner.Top + 70f * s, banner.Width, 24f * s), center);
        }
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing)
        {
            _animTimer.Stop(); _animTimer.Dispose();
            _mismatchTimer.Stop(); _mismatchTimer.Dispose();
            _hintTimer.Stop(); _hintTimer.Dispose();
        }
        base.Dispose(disposing);
    }
}
