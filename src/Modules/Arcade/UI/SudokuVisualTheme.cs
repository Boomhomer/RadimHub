using System.Drawing.Drawing2D;
using RadimHub.Controls;

namespace RadimHub.Modules.Arcade.UI;

/// <summary>
/// Rich visual palette for the Sudoku play stage, elevated 3D board, floating cell picker,
/// HUD pills, icon action bar and circular remaining-digit rings.
/// </summary>
internal sealed record SudokuVisualPalette(
    string Id,
    string DisplayName,
    Color Swatch,
    bool IsLightBoard,
    // Stage backdrop & ambient glow
    Color StageTop,
    Color StageBottom,
    Color StageGlow,
    int StageGlowAlpha,
    Color ShadowColor,
    // Elevated board frame & 3x3 checkerboard cells
    Color FrameTop,
    Color FrameBottom,
    Color FrameBorder,
    Color FrameHighlight,
    Color CellBgA,
    Color CellBgB,
    Color GivenBgA,
    Color GivenBgB,
    Color PeerTint,
    int PeerAlpha,
    Color SameTint,
    int SameAlpha,
    Color SelectedTop,
    Color SelectedBottom,
    Color HoverTint,
    int HoverAlpha,
    Color ConflictBg,
    // Grid lines
    Color GridThin,
    Color GridBox,
    // Typography
    Color GivenInk,
    Color UserInk,
    Color NoteInk,
    Color NoteHighlightInk,
    Color ErrorInk,
    // Accents & controls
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

internal static class SudokuVisualThemes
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

    public static SudokuVisualPalette Resolve(string? themeId, bool appDark)
    {
        string id = Normalize(themeId);
        return id switch
        {
            PaperId => Paper(appDark),
            SapphireId => Sapphire(appDark),
            EmeraldId => Emerald(appDark),
            _ => appDark ? ObsidianDark() : ObsidianLight()
        };
    }

    private static SudokuVisualPalette ObsidianDark() => new(
        Id: ObsidianId,
        DisplayName: "Obsidián",
        Swatch: Color.FromArgb(245, 130, 68),
        IsLightBoard: false,
        StageTop: Color.FromArgb(14, 19, 31),
        StageBottom: Color.FromArgb(9, 13, 22),
        StageGlow: Color.FromArgb(245, 125, 62),
        StageGlowAlpha: 38,
        ShadowColor: Color.FromArgb(0, 0, 0),
        FrameTop: Color.FromArgb(36, 44, 62),
        FrameBottom: Color.FromArgb(22, 28, 42),
        FrameBorder: Color.FromArgb(72, 86, 114),
        FrameHighlight: Color.FromArgb(118, 136, 172),
        CellBgA: Color.FromArgb(25, 32, 48),
        CellBgB: Color.FromArgb(31, 39, 58),
        GivenBgA: Color.FromArgb(20, 26, 40),
        GivenBgB: Color.FromArgb(25, 32, 49),
        PeerTint: Color.FromArgb(245, 132, 74),
        PeerAlpha: 22,
        SameTint: Color.FromArgb(245, 132, 74),
        SameAlpha: 56,
        SelectedTop: Color.FromArgb(108, 60, 44),
        SelectedBottom: Color.FromArgb(76, 42, 34),
        HoverTint: Color.FromArgb(255, 255, 255),
        HoverAlpha: 14,
        ConflictBg: Color.FromArgb(104, 34, 44),
        GridThin: Color.FromArgb(52, 63, 86),
        GridBox: Color.FromArgb(124, 142, 176),
        GivenInk: Color.FromArgb(239, 244, 255),
        UserInk: Color.FromArgb(255, 174, 108),
        NoteInk: Color.FromArgb(156, 170, 198),
        NoteHighlightInk: Color.FromArgb(255, 186, 122),
        ErrorInk: Color.FromArgb(255, 108, 118),
        Accent: Color.FromArgb(245, 128, 66),
        AccentSoft: Color.FromArgb(255, 168, 114),
        AccentGlow: Color.FromArgb(255, 142, 78),
        OnAccent: Color.FromArgb(16, 18, 24),
        SurfaceBg: Color.FromArgb(22, 29, 44),
        SurfaceTop: Color.FromArgb(33, 42, 62),
        SurfaceBottom: Color.FromArgb(22, 29, 44),
        SurfaceBorder: Color.FromArgb(62, 75, 102),
        SurfaceText: Color.FromArgb(236, 241, 252),
        SurfaceMuted: Color.FromArgb(148, 162, 190),
        SuccessInk: Color.FromArgb(72, 214, 148));

    private static SudokuVisualPalette ObsidianLight() => new(
        Id: ObsidianId,
        DisplayName: "Obsidián",
        Swatch: Color.FromArgb(219, 98, 42),
        IsLightBoard: true,
        StageTop: Color.FromArgb(244, 246, 251),
        StageBottom: Color.FromArgb(232, 237, 246),
        StageGlow: Color.FromArgb(236, 122, 64),
        StageGlowAlpha: 28,
        ShadowColor: Color.FromArgb(24, 34, 54),
        FrameTop: Color.FromArgb(255, 255, 255),
        FrameBottom: Color.FromArgb(241, 244, 250),
        FrameBorder: Color.FromArgb(188, 198, 216),
        FrameHighlight: Color.FromArgb(255, 255, 255),
        CellBgA: Color.FromArgb(255, 255, 255),
        CellBgB: Color.FromArgb(244, 247, 252),
        GivenBgA: Color.FromArgb(247, 249, 253),
        GivenBgB: Color.FromArgb(236, 241, 249),
        PeerTint: Color.FromArgb(226, 104, 48),
        PeerAlpha: 18,
        SameTint: Color.FromArgb(226, 104, 48),
        SameAlpha: 44,
        SelectedTop: Color.FromArgb(255, 224, 206),
        SelectedBottom: Color.FromArgb(252, 206, 180),
        HoverTint: Color.FromArgb(20, 30, 52),
        HoverAlpha: 12,
        ConflictBg: Color.FromArgb(254, 220, 224),
        GridThin: Color.FromArgb(214, 221, 234),
        GridBox: Color.FromArgb(124, 138, 162),
        GivenInk: Color.FromArgb(24, 31, 46),
        UserInk: Color.FromArgb(202, 78, 24),
        NoteInk: Color.FromArgb(104, 118, 142),
        NoteHighlightInk: Color.FromArgb(202, 78, 24),
        ErrorInk: Color.FromArgb(206, 36, 52),
        Accent: Color.FromArgb(216, 92, 38),
        AccentSoft: Color.FromArgb(236, 128, 74),
        AccentGlow: Color.FromArgb(236, 118, 58),
        OnAccent: Color.White,
        SurfaceBg: Color.FromArgb(255, 255, 255),
        SurfaceTop: Color.FromArgb(255, 255, 255),
        SurfaceBottom: Color.FromArgb(244, 247, 252),
        SurfaceBorder: Color.FromArgb(204, 213, 228),
        SurfaceText: Color.FromArgb(26, 33, 48),
        SurfaceMuted: Color.FromArgb(100, 114, 138),
        SuccessInk: Color.FromArgb(26, 152, 96));

    private static SudokuVisualPalette Paper(bool appDark) => new(
        Id: PaperId,
        DisplayName: "Teplý papír",
        Swatch: Color.FromArgb(214, 174, 112),
        IsLightBoard: true,
        StageTop: appDark ? Color.FromArgb(29, 25, 22) : Color.FromArgb(243, 237, 226),
        StageBottom: appDark ? Color.FromArgb(20, 17, 15) : Color.FromArgb(232, 224, 210),
        StageGlow: Color.FromArgb(235, 192, 128),
        StageGlowAlpha: appDark ? 34 : 30,
        ShadowColor: Color.FromArgb(24, 18, 10),
        FrameTop: Color.FromArgb(252, 249, 242),
        FrameBottom: Color.FromArgb(239, 232, 218),
        FrameBorder: Color.FromArgb(182, 168, 144),
        FrameHighlight: Color.FromArgb(255, 253, 248),
        CellBgA: Color.FromArgb(252, 249, 242),
        CellBgB: Color.FromArgb(243, 237, 225),
        GivenBgA: Color.FromArgb(247, 242, 232),
        GivenBgB: Color.FromArgb(237, 230, 215),
        PeerTint: Color.FromArgb(196, 142, 70),
        PeerAlpha: 24,
        SameTint: Color.FromArgb(42, 108, 212),
        SameAlpha: 34,
        SelectedTop: Color.FromArgb(247, 226, 188),
        SelectedBottom: Color.FromArgb(240, 210, 160),
        HoverTint: Color.FromArgb(62, 48, 26),
        HoverAlpha: 12,
        ConflictBg: Color.FromArgb(250, 216, 214),
        GridThin: Color.FromArgb(216, 206, 188),
        GridBox: Color.FromArgb(118, 104, 84),
        GivenInk: Color.FromArgb(30, 28, 24),
        UserInk: Color.FromArgb(28, 86, 188),
        NoteInk: Color.FromArgb(116, 106, 90),
        NoteHighlightInk: Color.FromArgb(28, 86, 188),
        ErrorInk: Color.FromArgb(194, 42, 42),
        Accent: Color.FromArgb(196, 108, 38),
        AccentSoft: Color.FromArgb(218, 138, 66),
        AccentGlow: Color.FromArgb(216, 132, 54),
        OnAccent: Color.White,
        SurfaceBg: appDark ? Color.FromArgb(42, 36, 30) : Color.FromArgb(252, 249, 243),
        SurfaceTop: appDark ? Color.FromArgb(52, 45, 38) : Color.FromArgb(254, 252, 247),
        SurfaceBottom: appDark ? Color.FromArgb(38, 33, 28) : Color.FromArgb(243, 237, 226),
        SurfaceBorder: appDark ? Color.FromArgb(88, 76, 62) : Color.FromArgb(204, 192, 172),
        SurfaceText: appDark ? Color.FromArgb(246, 240, 230) : Color.FromArgb(34, 30, 24),
        SurfaceMuted: appDark ? Color.FromArgb(182, 168, 148) : Color.FromArgb(116, 106, 92),
        SuccessInk: Color.FromArgb(46, 148, 86));

    private static SudokuVisualPalette Sapphire(bool appDark) => new(
        Id: SapphireId,
        DisplayName: "Půlnoční safír",
        Swatch: Color.FromArgb(78, 168, 255),
        IsLightBoard: false,
        StageTop: appDark ? Color.FromArgb(11, 20, 38) : Color.FromArgb(228, 236, 248),
        StageBottom: appDark ? Color.FromArgb(7, 13, 26) : Color.FromArgb(212, 224, 242),
        StageGlow: Color.FromArgb(74, 164, 255),
        StageGlowAlpha: 44,
        ShadowColor: Color.FromArgb(4, 10, 22),
        FrameTop: Color.FromArgb(26, 44, 76),
        FrameBottom: Color.FromArgb(15, 27, 50),
        FrameBorder: Color.FromArgb(62, 102, 158),
        FrameHighlight: Color.FromArgb(106, 164, 236),
        CellBgA: Color.FromArgb(18, 31, 56),
        CellBgB: Color.FromArgb(24, 41, 72),
        GivenBgA: Color.FromArgb(14, 25, 46),
        GivenBgB: Color.FromArgb(19, 34, 62),
        PeerTint: Color.FromArgb(78, 168, 255),
        PeerAlpha: 24,
        SameTint: Color.FromArgb(78, 168, 255),
        SameAlpha: 62,
        SelectedTop: Color.FromArgb(42, 92, 152),
        SelectedBottom: Color.FromArgb(30, 68, 118),
        HoverTint: Color.FromArgb(255, 255, 255),
        HoverAlpha: 14,
        ConflictBg: Color.FromArgb(106, 34, 52),
        GridThin: Color.FromArgb(44, 68, 108),
        GridBox: Color.FromArgb(102, 152, 214),
        GivenInk: Color.FromArgb(236, 245, 255),
        UserInk: Color.FromArgb(116, 214, 255),
        NoteInk: Color.FromArgb(146, 176, 214),
        NoteHighlightInk: Color.FromArgb(136, 222, 255),
        ErrorInk: Color.FromArgb(255, 112, 126),
        Accent: Color.FromArgb(74, 164, 255),
        AccentSoft: Color.FromArgb(124, 196, 255),
        AccentGlow: Color.FromArgb(88, 180, 255),
        OnAccent: Color.FromArgb(8, 16, 30),
        SurfaceBg: appDark ? Color.FromArgb(17, 29, 52) : Color.FromArgb(242, 247, 255),
        SurfaceTop: appDark ? Color.FromArgb(26, 44, 76) : Color.FromArgb(252, 254, 255),
        SurfaceBottom: appDark ? Color.FromArgb(16, 28, 50) : Color.FromArgb(235, 243, 254),
        SurfaceBorder: appDark ? Color.FromArgb(54, 86, 134) : Color.FromArgb(174, 198, 228),
        SurfaceText: appDark ? Color.FromArgb(232, 242, 255) : Color.FromArgb(18, 32, 56),
        SurfaceMuted: appDark ? Color.FromArgb(140, 170, 208) : Color.FromArgb(86, 112, 148),
        SuccessInk: Color.FromArgb(78, 222, 166));

    private static SudokuVisualPalette Emerald(bool appDark) => new(
        Id: EmeraldId,
        DisplayName: "Smaragdový stůl",
        Swatch: Color.FromArgb(56, 211, 159),
        IsLightBoard: false,
        StageTop: appDark ? Color.FromArgb(11, 28, 24) : Color.FromArgb(228, 242, 236),
        StageBottom: appDark ? Color.FromArgb(7, 19, 16) : Color.FromArgb(212, 232, 224),
        StageGlow: Color.FromArgb(52, 206, 152),
        StageGlowAlpha: 40,
        ShadowColor: Color.FromArgb(4, 14, 11),
        FrameTop: Color.FromArgb(24, 56, 48),
        FrameBottom: Color.FromArgb(14, 36, 31),
        FrameBorder: Color.FromArgb(56, 118, 100),
        FrameHighlight: Color.FromArgb(98, 186, 158),
        CellBgA: Color.FromArgb(16, 40, 34),
        CellBgB: Color.FromArgb(22, 52, 44),
        GivenBgA: Color.FromArgb(13, 33, 28),
        GivenBgB: Color.FromArgb(18, 44, 37),
        PeerTint: Color.FromArgb(56, 211, 159),
        PeerAlpha: 22,
        SameTint: Color.FromArgb(56, 211, 159),
        SameAlpha: 56,
        SelectedTop: Color.FromArgb(36, 106, 86),
        SelectedBottom: Color.FromArgb(26, 80, 65),
        HoverTint: Color.FromArgb(255, 255, 255),
        HoverAlpha: 14,
        ConflictBg: Color.FromArgb(108, 36, 44),
        GridThin: Color.FromArgb(40, 82, 70),
        GridBox: Color.FromArgb(96, 168, 144),
        GivenInk: Color.FromArgb(242, 248, 244),
        UserInk: Color.FromArgb(132, 244, 196),
        NoteInk: Color.FromArgb(146, 188, 174),
        NoteHighlightInk: Color.FromArgb(156, 250, 208),
        ErrorInk: Color.FromArgb(255, 114, 118),
        Accent: Color.FromArgb(56, 211, 159),
        AccentSoft: Color.FromArgb(116, 234, 192),
        AccentGlow: Color.FromArgb(72, 224, 172),
        OnAccent: Color.FromArgb(8, 24, 18),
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

    /// <summary>Draws a soft layered drop shadow beneath a rounded rectangle.</summary>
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

    /// <summary>Draws crisp anti-aliased vector game icons.</summary>
    public static void DrawGameIcon(Graphics g, GameIconKind icon, RectangleF box, Color color, float scale)
    {
        float cx = box.X + box.Width / 2f;
        float cy = box.Y + box.Height / 2f;
        float r = Math.Min(box.Width, box.Height) * 0.42f;
        using var pen = new Pen(color, Math.Max(1.5f, 1.85f * scale)) { StartCap = LineCap.Round, EndCap = LineCap.Round, LineJoin = LineJoin.Round };
        using var fill = new SolidBrush(color);

        switch (icon)
        {
            case GameIconKind.Pencil:
                // Angled pencil body + nib
                g.DrawLine(pen, cx - r * 0.72f, cy + r * 0.72f, cx + r * 0.56f, cy - r * 0.56f);
                g.DrawLine(pen, cx - r * 0.32f, cy + r * 0.88f, cx + r * 0.88f, cy - r * 0.32f);
                g.DrawLine(pen, cx + r * 0.56f, cy - r * 0.56f, cx + r * 0.88f, cy - r * 0.32f);
                g.DrawLine(pen, cx - r * 0.72f, cy + r * 0.72f, cx - r * 0.88f, cy + r * 0.88f);
                g.DrawLine(pen, cx - r * 0.32f, cy + r * 0.88f, cx - r * 0.88f, cy + r * 0.88f);
                break;

            case GameIconKind.Erase:
                // Tilted eraser block + baseline
                PointF[] eraser =
                [
                    new(cx - r * 0.15f, cy - r * 0.78f),
                    new(cx + r * 0.82f, cy + r * 0.05f),
                    new(cx + r * 0.18f, cy + r * 0.76f),
                    new(cx - r * 0.78f, cy - r * 0.08f)
                ];
                g.DrawPolygon(pen, eraser);
                g.DrawLine(pen, cx - r * 0.28f, cy + r * 0.34f, cx + r * 0.34f, cy - r * 0.36f);
                g.DrawLine(pen, cx - r * 0.82f, cy + r * 0.82f, cx + r * 0.82f, cy + r * 0.82f);
                break;

            case GameIconKind.Undo:
                g.DrawArc(pen, cx - r * 0.72f, cy - r * 0.42f, r * 1.48f, r * 1.28f, 225, 220);
                g.DrawLine(pen, cx - r * 0.75f, cy - r * 0.15f, cx - r * 0.75f, cy - r * 0.72f);
                g.DrawLine(pen, cx - r * 0.75f, cy - r * 0.15f, cx - r * 0.18f, cy - r * 0.15f);
                break;

            case GameIconKind.Redo:
                g.DrawArc(pen, cx - r * 0.76f, cy - r * 0.42f, r * 1.48f, r * 1.28f, 95, 220);
                g.DrawLine(pen, cx + r * 0.75f, cy - r * 0.15f, cx + r * 0.75f, cy - r * 0.72f);
                g.DrawLine(pen, cx + r * 0.75f, cy - r * 0.15f, cx + r * 0.18f, cy - r * 0.15f);
                break;

            case GameIconKind.Hint:
                // Lightbulb + subtle top rays
                g.DrawArc(pen, cx - r * 0.56f, cy - r * 0.72f, r * 1.12f, r * 1.12f, 145, 250);
                g.DrawLine(pen, cx - r * 0.32f, cy + r * 0.36f, cx + r * 0.32f, cy + r * 0.36f);
                g.DrawLine(pen, cx - r * 0.28f, cy + r * 0.62f, cx + r * 0.28f, cy + r * 0.62f);
                g.DrawLine(pen, cx - r * 0.18f, cy + r * 0.86f, cx + r * 0.18f, cy + r * 0.86f);
                g.DrawLine(pen, cx, cy - r * 0.98f, cx, cy - r * 0.82f);
                g.DrawLine(pen, cx - r * 0.78f, cy - r * 0.66f, cx - r * 0.64f, cy - r * 0.54f);
                g.DrawLine(pen, cx + r * 0.78f, cy - r * 0.66f, cx + r * 0.64f, cy - r * 0.54f);
                break;

            case GameIconKind.Restart:
                g.DrawArc(pen, cx - r * 0.74f, cy - r * 0.74f, r * 1.48f, r * 1.48f, 35, 290);
                g.DrawLine(pen, cx + r * 0.68f, cy - r * 0.24f, cx + r * 0.68f, cy - r * 0.78f);
                g.DrawLine(pen, cx + r * 0.68f, cy - r * 0.24f, cx + r * 0.18f, cy - r * 0.24f);
                break;

            case GameIconKind.Palette:
                g.DrawEllipse(pen, cx - r * 0.76f, cy - r * 0.76f, r * 1.52f, r * 1.52f);
                float dot = r * 0.24f;
                g.FillEllipse(fill, cx - r * 0.36f - dot / 2, cy - r * 0.22f - dot / 2, dot, dot);
                g.FillEllipse(fill, cx + r * 0.08f - dot / 2, cy - r * 0.42f - dot / 2, dot, dot);
                g.FillEllipse(fill, cx + r * 0.36f - dot / 2, cy - r * 0.02f - dot / 2, dot, dot);
                break;

            case GameIconKind.Star:
                PointF[] star = new PointF[10];
                for (int i = 0; i < 10; i++)
                {
                    double ang = -Math.PI / 2 + i * Math.PI / 5;
                    float rad = i % 2 == 0 ? r * 0.92f : r * 0.42f;
                    star[i] = new PointF(cx + (float)Math.Cos(ang) * rad, cy + (float)Math.Sin(ang) * rad);
                }
                g.FillPolygon(fill, star);
                break;
        }
    }
}

internal enum GameIconKind { Pencil, Erase, Undo, Redo, Hint, Restart, Palette, Star }
