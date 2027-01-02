using System.Drawing.Drawing2D;
using RadimHub.Controls;

namespace RadimHub.Modules.Arcade.Common;

/// <summary>
/// Shared rich visual palette for all Arcade mini-games: stage backdrop, ambient radial glow,
/// elevated 3D board bezel, surface gradients, crisp inks and accents across 4 switchable themes.
/// </summary>
public sealed record ArcadeVisualPalette(
    string Id,
    string DisplayName,
    Color Swatch,
    bool IsLightBoard,
    Color StageTop,
    Color StageBottom,
    Color StageGlow,
    int StageGlowAlpha,
    Color ShadowColor,
    Color FrameTop,
    Color FrameBottom,
    Color FrameBorder,
    Color FrameHighlight,
    Color CellBgA,
    Color CellBgB,
    Color GridThin,
    Color GridBox,
    Color InkPrimary,
    Color InkSecondary,
    Color ErrorInk,
    Color Accent,
    Color AccentSoft,
    Color AccentGlow,
    Color OnAccent,
    Color SurfaceBg,
    Color SurfaceTop,
    Color SurfaceBottom,
    Color SurfaceBorder,
    Color SurfaceText,
    Color SurfaceMuted,
    Color SuccessInk);

public enum ArcadeIconKind
{
    Flag, Mine, Undo, Redo, Hint, Restart, Star, Trophy, Shield, Sparkle, Palette, Grid, Eye
}

public static class ArcadeVisualThemes
{
    public const string ObsidianId = "obsidian";
    public const string PaperId = "paper";
    public const string SapphireId = "sapphire";
    public const string EmeraldId = "emerald";

    public static readonly (string Id, string Label, Color Swatch)[] All =
    [
        (ObsidianId, "Obsidián (výchozí)", Color.FromArgb(245, 130, 68)),
        (PaperId, "Teplý papír (NYT)", Color.FromArgb(218, 185, 132)),
        (SapphireId, "Půlnoční safír", Color.FromArgb(78, 168, 255)),
        (EmeraldId, "Smaragdový stůl", Color.FromArgb(56, 211, 159))
    ];

    public static string Normalize(string? id) => id?.Trim().ToLowerInvariant() switch
    {
        PaperId => PaperId,
        SapphireId => SapphireId,
        EmeraldId => EmeraldId,
        _ => ObsidianId
    };

    public static string LabelFor(string? id) => Normalize(id) switch
    {
        PaperId => "Papír",
        SapphireId => "Safír",
        EmeraldId => "Smaragd",
        _ => "Obsidián"
    };

    public static ArcadeVisualPalette Resolve(string? themeId, bool appDark) => Normalize(themeId) switch
    {
        PaperId => Paper(appDark),
        SapphireId => Sapphire(appDark),
        EmeraldId => Emerald(appDark),
        _ => appDark ? ObsidianDark() : ObsidianLight()
    };

    private static ArcadeVisualPalette ObsidianDark() => new(
        ObsidianId, "Obsidián", Color.FromArgb(245, 130, 68), false,
        StageTop: Color.FromArgb(14, 19, 31), StageBottom: Color.FromArgb(9, 13, 22),
        StageGlow: Color.FromArgb(245, 125, 62), StageGlowAlpha: 38, ShadowColor: Color.FromArgb(0, 0, 0),
        FrameTop: Color.FromArgb(36, 44, 62), FrameBottom: Color.FromArgb(22, 28, 42),
        FrameBorder: Color.FromArgb(72, 86, 114), FrameHighlight: Color.FromArgb(118, 136, 172),
        CellBgA: Color.FromArgb(25, 32, 48), CellBgB: Color.FromArgb(33, 42, 62),
        GridThin: Color.FromArgb(52, 63, 86), GridBox: Color.FromArgb(112, 130, 164),
        InkPrimary: Color.FromArgb(239, 244, 255), InkSecondary: Color.FromArgb(156, 170, 198),
        ErrorInk: Color.FromArgb(255, 108, 118),
        Accent: Color.FromArgb(245, 128, 66), AccentSoft: Color.FromArgb(255, 168, 114),
        AccentGlow: Color.FromArgb(255, 142, 78), OnAccent: Color.FromArgb(16, 18, 24),
        SurfaceBg: Color.FromArgb(22, 29, 44), SurfaceTop: Color.FromArgb(33, 42, 62),
        SurfaceBottom: Color.FromArgb(22, 29, 44), SurfaceBorder: Color.FromArgb(62, 75, 102),
        SurfaceText: Color.FromArgb(236, 241, 252), SurfaceMuted: Color.FromArgb(148, 162, 190),
        SuccessInk: Color.FromArgb(72, 214, 148));

    private static ArcadeVisualPalette ObsidianLight() => new(
        ObsidianId, "Obsidián", Color.FromArgb(219, 98, 42), true,
        StageTop: Color.FromArgb(244, 246, 251), StageBottom: Color.FromArgb(232, 237, 246),
        StageGlow: Color.FromArgb(236, 122, 64), StageGlowAlpha: 28, ShadowColor: Color.FromArgb(24, 34, 54),
        FrameTop: Color.FromArgb(255, 255, 255), FrameBottom: Color.FromArgb(241, 244, 250),
        FrameBorder: Color.FromArgb(188, 198, 216), FrameHighlight: Color.FromArgb(255, 255, 255),
        CellBgA: Color.FromArgb(255, 255, 255), CellBgB: Color.FromArgb(242, 245, 251),
        GridThin: Color.FromArgb(212, 220, 234), GridBox: Color.FromArgb(132, 146, 170),
        InkPrimary: Color.FromArgb(24, 31, 46), InkSecondary: Color.FromArgb(100, 114, 138),
        ErrorInk: Color.FromArgb(206, 36, 52),
        Accent: Color.FromArgb(216, 92, 38), AccentSoft: Color.FromArgb(236, 128, 74),
        AccentGlow: Color.FromArgb(236, 118, 58), OnAccent: Color.White,
        SurfaceBg: Color.FromArgb(255, 255, 255), SurfaceTop: Color.FromArgb(255, 255, 255),
        SurfaceBottom: Color.FromArgb(244, 247, 252), SurfaceBorder: Color.FromArgb(204, 213, 228),
        SurfaceText: Color.FromArgb(26, 33, 48), SurfaceMuted: Color.FromArgb(100, 114, 138),
        SuccessInk: Color.FromArgb(26, 152, 96));

    private static ArcadeVisualPalette Paper(bool appDark) => new(
        PaperId, "Teplý papír", Color.FromArgb(214, 174, 112), true,
        StageTop: appDark ? Color.FromArgb(29, 25, 22) : Color.FromArgb(243, 237, 226),
        StageBottom: appDark ? Color.FromArgb(20, 17, 15) : Color.FromArgb(232, 224, 210),
        StageGlow: Color.FromArgb(235, 192, 128), StageGlowAlpha: appDark ? 34 : 30, ShadowColor: Color.FromArgb(24, 18, 10),
        FrameTop: Color.FromArgb(252, 249, 242), FrameBottom: Color.FromArgb(239, 232, 218),
        FrameBorder: Color.FromArgb(182, 168, 144), FrameHighlight: Color.FromArgb(255, 253, 248),
        CellBgA: Color.FromArgb(252, 249, 242), CellBgB: Color.FromArgb(242, 235, 222),
        GridThin: Color.FromArgb(216, 206, 188), GridBox: Color.FromArgb(124, 110, 90),
        InkPrimary: Color.FromArgb(30, 28, 24), InkSecondary: Color.FromArgb(116, 106, 90),
        ErrorInk: Color.FromArgb(194, 42, 42),
        Accent: Color.FromArgb(196, 108, 38), AccentSoft: Color.FromArgb(218, 138, 66),
        AccentGlow: Color.FromArgb(216, 132, 54), OnAccent: Color.White,
        SurfaceBg: appDark ? Color.FromArgb(42, 36, 30) : Color.FromArgb(252, 249, 243),
        SurfaceTop: appDark ? Color.FromArgb(52, 45, 38) : Color.FromArgb(254, 252, 247),
        SurfaceBottom: appDark ? Color.FromArgb(38, 33, 28) : Color.FromArgb(243, 237, 226),
        SurfaceBorder: appDark ? Color.FromArgb(88, 76, 62) : Color.FromArgb(204, 192, 172),
        SurfaceText: appDark ? Color.FromArgb(246, 240, 230) : Color.FromArgb(34, 30, 24),
        SurfaceMuted: appDark ? Color.FromArgb(182, 168, 148) : Color.FromArgb(116, 106, 92),
        SuccessInk: Color.FromArgb(46, 148, 86));

    private static ArcadeVisualPalette Sapphire(bool appDark) => new(
        SapphireId, "Půlnoční safír", Color.FromArgb(78, 168, 255), false,
        StageTop: appDark ? Color.FromArgb(11, 20, 38) : Color.FromArgb(228, 236, 248),
        StageBottom: appDark ? Color.FromArgb(7, 13, 26) : Color.FromArgb(212, 224, 242),
        StageGlow: Color.FromArgb(74, 164, 255), StageGlowAlpha: 44, ShadowColor: Color.FromArgb(4, 10, 22),
        FrameTop: Color.FromArgb(26, 44, 76), FrameBottom: Color.FromArgb(15, 27, 50),
        FrameBorder: Color.FromArgb(62, 102, 158), FrameHighlight: Color.FromArgb(106, 164, 236),
        CellBgA: Color.FromArgb(18, 31, 56), CellBgB: Color.FromArgb(26, 44, 78),
        GridThin: Color.FromArgb(44, 68, 108), GridBox: Color.FromArgb(102, 152, 214),
        InkPrimary: Color.FromArgb(236, 245, 255), InkSecondary: Color.FromArgb(146, 176, 214),
        ErrorInk: Color.FromArgb(255, 112, 126),
        Accent: Color.FromArgb(74, 164, 255), AccentSoft: Color.FromArgb(124, 196, 255),
        AccentGlow: Color.FromArgb(88, 180, 255), OnAccent: Color.FromArgb(8, 16, 30),
        SurfaceBg: appDark ? Color.FromArgb(17, 29, 52) : Color.FromArgb(242, 247, 255),
        SurfaceTop: appDark ? Color.FromArgb(26, 44, 76) : Color.FromArgb(252, 254, 255),
        SurfaceBottom: appDark ? Color.FromArgb(16, 28, 50) : Color.FromArgb(235, 243, 254),
        SurfaceBorder: appDark ? Color.FromArgb(54, 86, 134) : Color.FromArgb(174, 198, 228),
        SurfaceText: appDark ? Color.FromArgb(232, 242, 255) : Color.FromArgb(18, 32, 56),
        SurfaceMuted: appDark ? Color.FromArgb(140, 170, 208) : Color.FromArgb(86, 112, 148),
        SuccessInk: Color.FromArgb(78, 222, 166));

    private static ArcadeVisualPalette Emerald(bool appDark) => new(
        EmeraldId, "Smaragdový stůl", Color.FromArgb(56, 211, 159), false,
        StageTop: appDark ? Color.FromArgb(11, 28, 24) : Color.FromArgb(228, 242, 236),
        StageBottom: appDark ? Color.FromArgb(7, 19, 16) : Color.FromArgb(212, 232, 224),
        StageGlow: Color.FromArgb(52, 206, 152), StageGlowAlpha: 40, ShadowColor: Color.FromArgb(4, 14, 11),
        FrameTop: Color.FromArgb(24, 56, 48), FrameBottom: Color.FromArgb(14, 36, 31),
        FrameBorder: Color.FromArgb(56, 118, 100), FrameHighlight: Color.FromArgb(98, 186, 158),
        CellBgA: Color.FromArgb(16, 40, 34), CellBgB: Color.FromArgb(23, 55, 46),
        GridThin: Color.FromArgb(40, 82, 70), GridBox: Color.FromArgb(96, 168, 144),
        InkPrimary: Color.FromArgb(242, 248, 244), InkSecondary: Color.FromArgb(146, 188, 174),
        ErrorInk: Color.FromArgb(255, 114, 118),
        Accent: Color.FromArgb(56, 211, 159), AccentSoft: Color.FromArgb(116, 234, 192),
        AccentGlow: Color.FromArgb(72, 224, 172), OnAccent: Color.FromArgb(8, 24, 18),
        SurfaceBg: appDark ? Color.FromArgb(16, 38, 32) : Color.FromArgb(242, 250, 246),
        SurfaceTop: appDark ? Color.FromArgb(24, 54, 46) : Color.FromArgb(252, 255, 253),
        SurfaceBottom: appDark ? Color.FromArgb(14, 34, 29) : Color.FromArgb(234, 246, 240),
        SurfaceBorder: appDark ? Color.FromArgb(52, 102, 86) : Color.FromArgb(172, 210, 196),
        SurfaceText: appDark ? Color.FromArgb(236, 248, 242) : Color.FromArgb(16, 40, 32),
        SurfaceMuted: appDark ? Color.FromArgb(142, 184, 170) : Color.FromArgb(82, 122, 108),
        SuccessInk: Color.FromArgb(86, 232, 172));

    public static GraphicsPath Rounded(RectangleF bounds, float radius)
    {
        var path = new GraphicsPath();
        float d = Math.Max(1f, Math.Min(radius * 2f, Math.Min(bounds.Width, bounds.Height)));
        path.AddArc(bounds.X, bounds.Y, d, d, 180, 90);
        path.AddArc(bounds.Right - d, bounds.Y, d, d, 270, 90);
        path.AddArc(bounds.Right - d, bounds.Bottom - d, d, d, 0, 90);
        path.AddArc(bounds.X, bounds.Bottom - d, d, d, 90, 90);
        path.CloseFigure();
        return path;
    }

    public static Color Blend(Color a, Color b, int percent)
    {
        int p = Math.Clamp(percent, 0, 100);
        return Color.FromArgb(
            (a.R * (100 - p) + b.R * p) / 100,
            (a.G * (100 - p) + b.G * p) / 100,
            (a.B * (100 - p) + b.B * p) / 100);
    }

    public static Color Alpha(Color c, int alpha) => Color.FromArgb(Math.Clamp(alpha, 0, 255), c.R, c.G, c.B);

    public static void DrawSoftShadow(Graphics g, RectangleF bounds, float radius, Color shadowColor, float scale, int layers = 6, float offsetY = 5f)
    {
        for (int i = layers; i >= 1; i--)
        {
            float spread = i * 2.2f * scale;
            int alpha = (int)Math.Round(24f * (layers - i + 1) / (layers * 1.15f));
            RectangleF r = new(bounds.X - spread * 0.65f, bounds.Y + offsetY * scale - spread * 0.35f,
                bounds.Width + spread * 1.3f, bounds.Height + spread * 1.15f);
            using var path = Rounded(r, radius + spread * 0.45f);
            using var brush = new SolidBrush(Color.FromArgb(Math.Clamp(alpha, 2, 42), shadowColor));
            g.FillPath(brush, path);
        }
    }

    public static Bitmap CreateSwatchIcon(Color color)
    {
        var bmp = new Bitmap(14, 14);
        using Graphics g = Graphics.FromImage(bmp);
        g.SmoothingMode = SmoothingMode.AntiAlias;
        using var b = new SolidBrush(color);
        using var p = new Pen(Color.FromArgb(90, 0, 0, 0), 1f);
        g.FillEllipse(b, 1, 1, 11, 11);
        g.DrawEllipse(p, 1, 1, 11, 11);
        return bmp;
    }

    public static void DrawIcon(Graphics g, ArcadeIconKind icon, RectangleF box, Color color, float scale)
    {
        float cx = box.X + box.Width / 2f;
        float cy = box.Y + box.Height / 2f;
        float r = Math.Min(box.Width, box.Height) * 0.42f;
        using var pen = new Pen(color, Math.Max(1.5f, 1.85f * scale)) { StartCap = LineCap.Round, EndCap = LineCap.Round, LineJoin = LineJoin.Round };
        using var fill = new SolidBrush(color);

        switch (icon)
        {
            case ArcadeIconKind.Flag:
                g.DrawLine(pen, cx - r * 0.42f, cy - r * 0.86f, cx - r * 0.42f, cy + r * 0.88f);
                g.DrawLine(pen, cx - r * 0.72f, cy + r * 0.88f, cx - r * 0.08f, cy + r * 0.88f);
                PointF[] pennant =
                [
                    new(cx - r * 0.38f, cy - r * 0.82f),
                    new(cx + r * 0.84f, cy - r * 0.36f),
                    new(cx - r * 0.38f, cy + r * 0.14f)
                ];
                g.FillPolygon(fill, pennant);
                break;

            case ArcadeIconKind.Mine:
                float core = r * 0.56f;
                g.FillEllipse(fill, cx - core, cy - core, core * 2, core * 2);
                for (int i = 0; i < 8; i++)
                {
                    double ang = i * Math.PI / 4;
                    float len = i % 2 == 0 ? r * 0.96f : r * 0.80f;
                    g.DrawLine(pen, cx, cy, cx + (float)Math.Cos(ang) * len, cy + (float)Math.Sin(ang) * len);
                }
                using (var sheen = new SolidBrush(Color.FromArgb(190, Color.White)))
                    g.FillEllipse(sheen, cx - core * 0.42f, cy - core * 0.42f, core * 0.44f, core * 0.44f);
                break;

            case ArcadeIconKind.Undo:
                g.DrawArc(pen, cx - r * 0.72f, cy - r * 0.42f, r * 1.48f, r * 1.28f, 225, 220);
                g.DrawLine(pen, cx - r * 0.75f, cy - r * 0.15f, cx - r * 0.75f, cy - r * 0.72f);
                g.DrawLine(pen, cx - r * 0.75f, cy - r * 0.15f, cx - r * 0.18f, cy - r * 0.15f);
                break;

            case ArcadeIconKind.Redo:
                g.DrawArc(pen, cx - r * 0.76f, cy - r * 0.42f, r * 1.48f, r * 1.28f, 95, 220);
                g.DrawLine(pen, cx + r * 0.75f, cy - r * 0.15f, cx + r * 0.75f, cy - r * 0.72f);
                g.DrawLine(pen, cx + r * 0.75f, cy - r * 0.15f, cx + r * 0.18f, cy - r * 0.15f);
                break;

            case ArcadeIconKind.Hint:
                g.DrawArc(pen, cx - r * 0.56f, cy - r * 0.72f, r * 1.12f, r * 1.12f, 145, 250);
                g.DrawLine(pen, cx - r * 0.32f, cy + r * 0.36f, cx + r * 0.32f, cy + r * 0.36f);
                g.DrawLine(pen, cx - r * 0.28f, cy + r * 0.62f, cx + r * 0.28f, cy + r * 0.62f);
                g.DrawLine(pen, cx - r * 0.18f, cy + r * 0.86f, cx + r * 0.18f, cy + r * 0.86f);
                g.DrawLine(pen, cx, cy - r * 0.98f, cx, cy - r * 0.82f);
                g.DrawLine(pen, cx - r * 0.78f, cy - r * 0.66f, cx - r * 0.64f, cy - r * 0.54f);
                g.DrawLine(pen, cx + r * 0.78f, cy - r * 0.66f, cx + r * 0.64f, cy - r * 0.54f);
                break;

            case ArcadeIconKind.Restart:
                g.DrawArc(pen, cx - r * 0.74f, cy - r * 0.74f, r * 1.48f, r * 1.48f, 35, 290);
                g.DrawLine(pen, cx + r * 0.68f, cy - r * 0.24f, cx + r * 0.68f, cy - r * 0.78f);
                g.DrawLine(pen, cx + r * 0.68f, cy - r * 0.24f, cx + r * 0.18f, cy - r * 0.24f);
                break;

            case ArcadeIconKind.Star:
                PointF[] star = new PointF[10];
                for (int i = 0; i < 10; i++)
                {
                    double ang = -Math.PI / 2 + i * Math.PI / 5;
                    float rad = i % 2 == 0 ? r * 0.92f : r * 0.42f;
                    star[i] = new PointF(cx + (float)Math.Cos(ang) * rad, cy + (float)Math.Sin(ang) * rad);
                }
                g.FillPolygon(fill, star);
                break;

            case ArcadeIconKind.Trophy:
                g.DrawArc(pen, cx - r * 0.58f, cy - r * 0.78f, r * 1.16f, r * 1.06f, 0, 180);
                g.DrawLine(pen, cx - r * 0.58f, cy - r * 0.78f, cx + r * 0.58f, cy - r * 0.78f);
                g.DrawLine(pen, cx - r * 0.58f, cy - r * 0.78f, cx - r * 0.58f, cy - r * 0.25f);
                g.DrawLine(pen, cx + r * 0.58f, cy - r * 0.78f, cx + r * 0.58f, cy - r * 0.25f);
                g.DrawLine(pen, cx, cy + r * 0.28f, cx, cy + r * 0.78f);
                g.DrawLine(pen, cx - r * 0.46f, cy + r * 0.78f, cx + r * 0.46f, cy + r * 0.78f);
                break;

            case ArcadeIconKind.Eye:
                g.DrawArc(pen, cx - r * 0.90f, cy - r * 0.56f, r * 1.80f, r * 1.12f, 200, 140);
                g.DrawArc(pen, cx - r * 0.90f, cy - r * 0.56f, r * 1.80f, r * 1.12f, 20, 140);
                g.FillEllipse(fill, cx - r * 0.26f, cy - r * 0.26f, r * 0.52f, r * 0.52f);
                break;

            default:
                g.FillEllipse(fill, cx - r * 0.4f, cy - r * 0.4f, r * 0.8f, r * 0.8f);
                break;
        }
    }
}

/// <summary>Ambient glowing stage backdrop shared across Arcade play screens.</summary>
public sealed class ArcadeStagePanel : Panel
{
    private bool _dark = true;
    private string _boardTheme = ArcadeVisualThemes.ObsidianId;

    [System.ComponentModel.DesignerSerializationVisibility(System.ComponentModel.DesignerSerializationVisibility.Hidden)]
    public Control? FocusBoard { get; set; }

    public ArcadeStagePanel()
    {
        SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true);
    }

    public void ApplyTheme(bool dark, string boardTheme)
    {
        _dark = dark;
        _boardTheme = ArcadeVisualThemes.Normalize(boardTheme);
        Invalidate();
    }

    protected override void OnPaintBackground(PaintEventArgs e)
    {
        Graphics g = e.Graphics;
        ArcadeVisualPalette pal = ArcadeVisualThemes.Resolve(_boardTheme, _dark);
        if (ClientSize.Width <= 1 || ClientSize.Height <= 1) return;

        using (var grad = new LinearGradientBrush(ClientRectangle, pal.StageTop, pal.StageBottom, 90f))
            g.FillRectangle(grad, ClientRectangle);

        float cx = FocusBoard is { Width: > 40 } ? FocusBoard.Left + FocusBoard.Width / 2f : ClientSize.Width / 2f;
        float cy = FocusBoard is { Height: > 40 } ? FocusBoard.Top + FocusBoard.Height / 2f : ClientSize.Height / 2f;
        float radius = Math.Max(ClientSize.Width, ClientSize.Height) * 0.56f;
        RectangleF glowRect = new(cx - radius, cy - radius, radius * 2f, radius * 2f);
        using var gp = new GraphicsPath();
        gp.AddEllipse(glowRect);
        using var pgb = new PathGradientBrush(gp)
        {
            CenterPoint = new PointF(cx, cy),
            CenterColor = ArcadeVisualThemes.Alpha(pal.StageGlow, pal.StageGlowAlpha),
            SurroundColors = [Color.FromArgb(0, pal.StageGlow)]
        };
        g.FillPath(pgb, gp);
    }
}

/// <summary>Compact rounded version badge (e.g. "v0.1.0") used on Arcade Home cards and game Setup headers.</summary>
public sealed class ArcadeVersionPill : Control
{
    private bool _dark = true;
    private Color _accent = Color.FromArgb(245, 128, 66);
    private Color _ink = Color.FromArgb(255, 168, 114);

    public ArcadeVersionPill(string name, string text)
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
        using var path = ArcadeVisualThemes.Rounded(r, r.Height / 2f);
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

/// <summary>Shared rounded container panel used across game Setup screens.</summary>
public sealed class ArcadeCardPanel : Panel
{
    private bool _dark = true;
    public ArcadeCardPanel()
    {
        SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true);
    }
    public void ApplyTheme(bool dark) { _dark = dark; BackColor = ControlTokens.For(dark).Panel; Invalidate(); }
    protected override void OnPaint(PaintEventArgs e)
    {
        base.OnPaint(e);
        ControlTokens t = ControlTokens.For(_dark);
        e.Graphics.SmoothingMode = SmoothingMode.AntiAlias;
        using var path = ArcadeVisualThemes.Rounded(new RectangleF(0.5f, 0.5f, Width - 1, Height - 1), 10f * (DeviceDpi / 96f));
        using var pen = new Pen(t.Border);
        e.Graphics.DrawPath(pen, path);
    }
}

/// <summary>Themed ProfessionalColorTable for game dropdown menus (Vzhled / Možnosti).</summary>
public sealed class ArcadeMenuColors(ControlTokens t, Color accent) : ProfessionalColorTable
{
    public override Color ToolStripDropDownBackground => t.Panel;
    public override Color ImageMarginGradientBegin => t.Panel;
    public override Color ImageMarginGradientMiddle => t.Panel;
    public override Color ImageMarginGradientEnd => t.Panel;
    public override Color MenuBorder => t.Border;
    public override Color MenuItemBorder => accent;
    public override Color MenuItemSelected => Color.FromArgb(40, accent);
    public override Color MenuItemSelectedGradientBegin => Color.FromArgb(40, accent);
    public override Color MenuItemSelectedGradientEnd => Color.FromArgb(40, accent);
    public override Color CheckBackground => Color.FromArgb(55, accent);
    public override Color CheckSelectedBackground => Color.FromArgb(80, accent);
}
