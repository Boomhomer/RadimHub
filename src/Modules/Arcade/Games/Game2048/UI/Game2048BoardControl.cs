using System.ComponentModel;
using System.Diagnostics;
using System.Drawing.Drawing2D;
using RadimHub.Modules.Arcade.Common;

namespace RadimHub.Modules.Arcade.Game2048.UI;

/// <summary>
/// Premium 60 FPS 2048 board: elevated 3D bezel, recessed slots, glossy gradient tiles 2..4096+ with glow on 128+,
/// cubic ease-out tile sliding, merge pop-scale, spawn-in, keyboard + mouse swipe support and victory/game-over cards.
/// </summary>
public sealed class Game2048BoardControl : Control
{
    private const double SlideMs = 115.0;
    private const double PopMs = 160.0;

    private readonly System.Windows.Forms.Timer _animTimer = new() { Interval = 16 };
    private readonly Stopwatch _clock = Stopwatch.StartNew();
    private Move2048Result? _activeAnim;
    private double _animStartMs;

    private Game2048Session? _session;
    private bool _dark = true;
    private string _boardTheme = ArcadeVisualThemes.ObsidianId;
    private Point? _dragStart;
    private Rectangle _frameRect;
    private Rectangle _boardRect;

    public event Action<MoveDirection>? MoveRequested;
    public event Action? UndoRequested;
    public event Action? HintRequested;
    public event Action? ContinueEndlessRequested;

    public Game2048BoardControl()
    {
        Name = "Game2048Board";
        AccessibleName = "Herní mřížka 2048";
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
    }

    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    public Game2048Session? Session
    {
        get => _session;
        set
        {
            _session = value;
            _activeAnim = null;
            _animTimer.Stop();
            Invalidate();
        }
    }

    public void ApplyTheme(bool dark, string boardTheme)
    {
        _dark = dark;
        _boardTheme = ArcadeVisualThemes.Normalize(boardTheme);
        Invalidate();
    }

    public void AnimateMove(Move2048Result result)
    {
        if (!result.Moved) return;
        _activeAnim = result;
        _animStartMs = _clock.Elapsed.TotalMilliseconds;
        if (!IsDisposed && !_animTimer.Enabled) _animTimer.Start();
        Invalidate();
    }

    private void OnAnimTick()
    {
        if (_activeAnim is null) { _animTimer.Stop(); return; }
        double elapsed = _clock.Elapsed.TotalMilliseconds - _animStartMs;
        Invalidate();
        if (elapsed >= SlideMs + PopMs)
        {
            _activeAnim = null;
            _animTimer.Stop();
        }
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
        if (_session is null) return;
        if (e.Control && e.KeyCode == Keys.Z) { UndoRequested?.Invoke(); e.Handled = e.SuppressKeyPress = true; return; }
        if (e.KeyCode == Keys.H) { HintRequested?.Invoke(); e.Handled = e.SuppressKeyPress = true; return; }
        if (_session.Reached2048 && !_session.ContinuingEndless && e.KeyCode is Keys.Enter or Keys.Space)
        {
            ContinueEndlessRequested?.Invoke();
            e.Handled = e.SuppressKeyPress = true;
            return;
        }

        MoveDirection? dir = e.KeyCode switch
        {
            Keys.Left or Keys.A => MoveDirection.Left,
            Keys.Right or Keys.D => MoveDirection.Right,
            Keys.Up or Keys.W => MoveDirection.Up,
            Keys.Down or Keys.S => MoveDirection.Down,
            _ => null
        };
        if (dir is { } d)
        {
            MoveRequested?.Invoke(d);
            e.Handled = e.SuppressKeyPress = true;
        }
    }

    protected override void OnMouseDown(MouseEventArgs e)
    {
        base.OnMouseDown(e);
        Focus();
        if (e.Button != MouseButtons.Left) return;
        if (_session is { Reached2048: true, ContinuingEndless: false })
        {
            ContinueEndlessRequested?.Invoke();
            return;
        }
        _dragStart = e.Location;
    }

    protected override void OnMouseUp(MouseEventArgs e)
    {
        base.OnMouseUp(e);
        if (_dragStart is not { } p0 || e.Button != MouseButtons.Left) return;
        _dragStart = null;
        int dx = e.X - p0.X, dy = e.Y - p0.Y;
        int threshold = (int)(26 * S);
        if (Math.Abs(dx) < threshold && Math.Abs(dy) < threshold) return;
        MoveDirection dir = Math.Abs(dx) >= Math.Abs(dy)
            ? (dx > 0 ? MoveDirection.Right : MoveDirection.Left)
            : (dy > 0 ? MoveDirection.Down : MoveDirection.Up);
        MoveRequested?.Invoke(dir);
    }

    private float S => DeviceDpi / 96f;

    private static (Color Top, Color Bottom, Color Ink, Color Glow) TileStyle(int val, bool lightBoard) => val switch
    {
        2 => lightBoard
            ? (Color.FromArgb(245, 241, 232), Color.FromArgb(234, 227, 214), Color.FromArgb(52, 46, 40), Color.Empty)
            : (Color.FromArgb(52, 63, 88), Color.FromArgb(39, 48, 68), Color.FromArgb(236, 242, 255), Color.Empty),
        4 => lightBoard
            ? (Color.FromArgb(244, 231, 206), Color.FromArgb(235, 218, 186), Color.FromArgb(52, 46, 40), Color.Empty)
            : (Color.FromArgb(66, 80, 112), Color.FromArgb(50, 62, 88), Color.FromArgb(240, 246, 255), Color.Empty),
        8 => (Color.FromArgb(248, 174, 112), Color.FromArgb(234, 138, 76), Color.White, Color.Empty),
        16 => (Color.FromArgb(248, 146, 92), Color.FromArgb(228, 108, 54), Color.White, Color.Empty),
        32 => (Color.FromArgb(248, 118, 92), Color.FromArgb(220, 78, 58), Color.White, Color.Empty),
        64 => (Color.FromArgb(244, 88, 72), Color.FromArgb(204, 48, 42), Color.White, Color.FromArgb(244, 96, 76)),
        128 => (Color.FromArgb(246, 210, 106), Color.FromArgb(222, 174, 58), Color.FromArgb(32, 24, 12), Color.FromArgb(246, 204, 88)),
        256 => (Color.FromArgb(248, 202, 86), Color.FromArgb(224, 162, 42), Color.FromArgb(30, 22, 10), Color.FromArgb(250, 196, 74)),
        512 => (Color.FromArgb(252, 194, 68), Color.FromArgb(226, 148, 28), Color.FromArgb(26, 18, 8), Color.FromArgb(255, 188, 62)),
        1024 => (Color.FromArgb(108, 192, 255), Color.FromArgb(52, 132, 232), Color.White, Color.FromArgb(88, 180, 255)),
        2048 => (Color.FromArgb(72, 228, 166), Color.FromArgb(32, 174, 122), Color.FromArgb(8, 24, 18), Color.FromArgb(72, 232, 172)),
        _ => (Color.FromArgb(182, 118, 255), Color.FromArgb(126, 62, 224), Color.White, Color.FromArgb(176, 112, 255))
    };

    protected override void OnPaint(PaintEventArgs e)
    {
        Graphics g = e.Graphics;
        ArcadeVisualPalette pal = ArcadeVisualThemes.Resolve(_boardTheme, _dark);
        float s = S;
        g.SmoothingMode = SmoothingMode.AntiAlias;
        g.TextRenderingHint = System.Drawing.Text.TextRenderingHint.ClearTypeGridFit;

        int shadowPad = (int)Math.Round(14 * s);
        int bezel = (int)Math.Round(10 * s);
        int side = Math.Max(140, Math.Min(ClientSize.Width, ClientSize.Height) - (shadowPad + bezel) * 2);
        int bx = (ClientSize.Width - side) / 2;
        int by = (ClientSize.Height - side) / 2;
        _boardRect = new Rectangle(bx, by, side, side);
        _frameRect = new Rectangle(bx - bezel, by - bezel, side + bezel * 2, side + bezel * 2);

        if (_session is null) return;
        int n = _session.N;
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

        // Recessed board well + empty tile slots
        float pad = Math.Max(6f, side * 0.028f);
        float gap = Math.Max(6f, side * (n == 5 ? 0.022f : 0.026f));
        float cell = (side - pad * 2 - gap * (n - 1)) / n;
        float tileRadius = Math.Clamp(cell * 0.16f, 6f, 12f * s);

        using (var bp = ArcadeVisualThemes.Rounded(_boardRect, 12f * s))
        using (var bbg = new SolidBrush(pal.CellBgA))
            g.FillPath(bbg, bp);

        Color slotFill = pal.IsLightBoard
            ? ArcadeVisualThemes.Blend(pal.CellBgB, pal.GridThin, 45)
            : ArcadeVisualThemes.Blend(pal.CellBgB, pal.StageBottom, 35);

        RectangleF SlotRect(float r, float c) => new(_boardRect.Left + pad + c * (cell + gap), _boardRect.Top + pad + r * (cell + gap), cell, cell);

        for (int r = 0; r < n; r++)
        {
            for (int c = 0; c < n; c++)
            {
                RectangleF sr = SlotRect(r, c);
                using var sp = ArcadeVisualThemes.Rounded(sr, tileRadius);
                using var sb = new SolidBrush(slotFill);
                g.FillPath(sb, sp);
            }
        }

        double elapsed = _activeAnim is not null ? _clock.Elapsed.TotalMilliseconds - _animStartMs : 9999.0;
        using var center = new StringFormat { Alignment = StringAlignment.Center, LineAlignment = StringAlignment.Center };

        if (_activeAnim is not null && elapsed < SlideMs)
        {
            // Phase 1: smooth cubic ease-out sliding
            float t = (float)(elapsed / SlideMs);
            float ease = 1f - (1f - t) * (1f - t) * (1f - t);
            foreach (TileSlide sl in _activeAnim.Slides)
            {
                float r = sl.FromRow + (sl.ToRow - sl.FromRow) * ease;
                float c = sl.FromCol + (sl.ToCol - sl.FromCol) * ease;
                DrawTile(g, SlotRect(r, c), sl.Value, tileRadius, 1f, pal.IsLightBoard, center, s);
            }
        }
        else
        {
            // Phase 2 (pop / spawn) or steady state
            float popPhase = _activeAnim is not null ? (float)Math.Clamp((elapsed - SlideMs) / PopMs, 0.0, 1.0) : 1f;
            var mergedTargets = _activeAnim is not null
                ? _activeAnim.Slides.Where(sl => sl.Merged).Select(sl => sl.ToRow * n + sl.ToCol).ToHashSet()
                : null;

            for (int r = 0; r < n; r++)
            {
                for (int c = 0; c < n; c++)
                {
                    int idx = r * n + c;
                    int val = _session.Cells[idx];
                    if (val <= 0) continue;

                    float scale = 1f;
                    if (_activeAnim is not null && popPhase < 1f)
                    {
                        if (r == _activeAnim.SpawnRow && c == _activeAnim.SpawnCol)
                            scale = 0.25f + 0.75f * (1f - (1f - popPhase) * (1f - popPhase));
                        else if (mergedTargets is not null && mergedTargets.Contains(idx))
                            scale = 1f + 0.14f * (float)Math.Sin(popPhase * Math.PI);
                    }
                    DrawTile(g, SlotRect(r, c), val, tileRadius, scale, pal.IsLightBoard, center, s);
                }
            }
        }

        // Victory (2048 reached) or Game Over overlay
        bool showWin = _session.Reached2048 && !_session.ContinuingEndless;
        bool showOver = _session.IsGameOver;
        if (showWin || showOver)
        {
            using var veil = new SolidBrush(Color.FromArgb(pal.IsLightBoard ? 145 : 165, pal.ShadowColor));
            using var bp = ArcadeVisualThemes.Rounded(_boardRect, 12f * s);
            g.FillPath(veil, bp);

            int bh = (int)Math.Round(114 * s);
            int bw = Math.Min(_boardRect.Width - (int)(24 * s), (int)(340 * s));
            RectangleF banner = new(_boardRect.Left + (_boardRect.Width - bw) / 2f, _boardRect.Top + (_boardRect.Height - bh) / 2f, bw, bh);
            ArcadeVisualThemes.DrawSoftShadow(g, banner, 14f * s, pal.ShadowColor, s, layers: 5, offsetY: 4f);

            using var cardP = ArcadeVisualThemes.Rounded(banner, 14f * s);
            using var cardBg = new LinearGradientBrush(banner, pal.SurfaceTop, pal.SurfaceBottom, 90f);
            using var cardPen = new Pen(showWin ? pal.SuccessInk : pal.Accent, 2f * s);
            g.FillPath(cardBg, cardP);
            g.DrawPath(cardPen, cardP);

            float isz = 26f * s;
            ArcadeVisualThemes.DrawIcon(g, showWin ? ArcadeIconKind.Trophy : ArcadeIconKind.Star,
                new RectangleF(banner.Left + (banner.Width - isz) / 2f, banner.Top + 10f * s, isz, isz),
                showWin ? pal.SuccessInk : pal.Accent, s);

            using var tf = new Font("Segoe UI", 19f * s, FontStyle.Bold, GraphicsUnit.Pixel);
            using var sf = new Font("Segoe UI", 12f * s, FontStyle.Regular, GraphicsUnit.Pixel);
            using var tb = new SolidBrush(pal.SurfaceText);
            using var mb = new SolidBrush(pal.SurfaceMuted);
            g.DrawString(showWin ? "Dosaženo 2048!" : "Konec hry", tf, tb,
                new RectangleF(banner.Left, banner.Top + 40f * s, banner.Width, 26f * s), center);
            string sub = showWin
                ? $"Skóre {_session.Score:N0} · Kliknutím pokračujte dál"
                : $"Skóre {_session.Score:N0} · Max dlaždice {_session.MaxTile}";
            g.DrawString(sub, sf, mb, new RectangleF(banner.Left, banner.Top + 72f * s, banner.Width, 24f * s), center);
        }
    }

    private static void DrawTile(Graphics g, RectangleF baseRect, int value, float radius, float scale, bool lightBoard, StringFormat center, float s)
    {
        RectangleF r = baseRect;
        if (Math.Abs(scale - 1f) > 0.005f)
        {
            float dw = baseRect.Width * (scale - 1f) / 2f;
            float dh = baseRect.Height * (scale - 1f) / 2f;
            r = new RectangleF(baseRect.X - dw, baseRect.Y - dh, baseRect.Width + dw * 2, baseRect.Height + dh * 2);
        }
        if (r.Width < 4 || r.Height < 4) return;

        var (top, bot, ink, glow) = TileStyle(value, lightBoard);

        if (!glow.IsEmpty)
        {
            RectangleF gr = new(r.X - 2.5f * s, r.Y - 2.5f * s, r.Width + 5f * s, r.Height + 5f * s);
            using var gp = ArcadeVisualThemes.Rounded(gr, radius + 2f * s);
            using var gb = new SolidBrush(ArcadeVisualThemes.Alpha(glow, 68));
            g.FillPath(gb, gp);
        }

        using (var path = ArcadeVisualThemes.Rounded(r, radius))
        using (var bg = new LinearGradientBrush(r, top, bot, 90f))
        {
            g.FillPath(bg, path);
            using var border = new Pen(ArcadeVisualThemes.Alpha(Color.White, lightBoard ? 110 : 42), 1f * s);
            g.DrawPath(border, path);
        }

        // Subtle top glass highlight
        if (r.Width > 20)
        {
            RectangleF sheenRect = new(r.X + radius * 0.45f, r.Y + 1.5f * s, r.Width - radius * 0.9f, Math.Max(2f, r.Height * 0.14f));
            using var sp = ArcadeVisualThemes.Rounded(sheenRect, sheenRect.Height / 2f);
            using var sb = new SolidBrush(Color.FromArgb(lightBoard ? 70 : 34, Color.White));
            g.FillPath(sb, sp);
        }

        string text = value.ToString();
        float factor = text.Length switch { 1 or 2 => 0.48f, 3 => 0.40f, 4 => 0.33f, _ => 0.27f };
        float px = Math.Max(12f, r.Width * factor);
        using var font = new Font("Segoe UI", px, FontStyle.Bold, GraphicsUnit.Pixel);

        if (!lightBoard && ink == Color.White)
        {
            using var sh = new SolidBrush(Color.FromArgb(85, 0, 0, 0));
            g.DrawString(text, font, sh, new RectangleF(r.X, r.Y + 1.3f * s, r.Width, r.Height), center);
        }
        using var tb = new SolidBrush(ink);
        g.DrawString(text, font, tb, r, center);
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing)
        {
            _animTimer.Stop();
            _animTimer.Dispose();
        }
        base.Dispose(disposing);
    }
}
