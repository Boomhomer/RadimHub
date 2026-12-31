using System.Drawing.Drawing2D;
using RadimHub.Controls;
using RadimHub.Modules.Memoir.Data;

namespace RadimHub.Modules.Memoir.UI;

/// <summary>The colours of the approved mockups (docs/design/memoir-020), light and dark, or the system ones in high contrast.</summary>
internal sealed record MemoirPalette(bool Dark, Color Nav, Color Page, Color Line, Color Text, Color Muted, Color Faint, Color Selected,
    Color SelectedText, Color Accent, Color Card, Color Popup, Color Dot, Color Error)
{
    private static Color Hex(int rgb) => Color.FromArgb(255, Color.FromArgb(rgb));

    private static readonly MemoirPalette LightTheme = new(false, Hex(0xF4F6FC), Hex(0xFFFFFF), Hex(0xE1E7F2), Hex(0x18243A), Hex(0x52617C),
        Hex(0x697793), Hex(0xE3EAF7), Hex(0x18243A), Hex(0x4F7A12), Hex(0xFFFFFF), Hex(0xFFFFFF), Hex(0xD5DDEB), Hex(0xB42318));
    private static readonly MemoirPalette DarkTheme = new(true, Hex(0x111B2E), Hex(0x0B1220), Hex(0x22314F), Hex(0xF3F5FF), Hex(0xAFBBD3),
        Hex(0x8796B4), Hex(0x1D2C49), Hex(0xF3F5FF), Hex(0x9BD94A), Hex(0x131E33), Hex(0x1A2842), Hex(0x1F2C47), Hex(0xFF9A8F));

    public static MemoirPalette For(bool dark) => !SystemInformation.HighContrast ? dark ? DarkTheme : LightTheme
        : new(dark, SystemColors.Window, SystemColors.Window, SystemColors.WindowText, SystemColors.WindowText, SystemColors.WindowText,
            SystemColors.WindowText, SystemColors.Highlight, SystemColors.HighlightText, SystemColors.Highlight, SystemColors.Window,
            SystemColors.Window, SystemColors.Window, SystemColors.WindowText);

    /// <summary>The tick on the accent.</summary>
    public Color OnAccent => SystemInformation.HighContrast ? SystemColors.HighlightText : Hex(Dark ? 0x12200A : 0xFFFFFF);

    /// <summary>The tile of a notebook in the tree, its icon, and the line that ties subpages to their topic.</summary>
    public Color Tint => SystemInformation.HighContrast ? SystemColors.Window : Hex(Dark ? 0x2A4024 : 0xDDEBC8);
    public Color TintText => SystemInformation.HighContrast ? SystemColors.WindowText : Accent;
    public Color Guide => SystemInformation.HighContrast ? SystemColors.WindowText : Hex(Dark ? 0x3C5078 : 0xB9C5DA);

    /// <summary>The paper of a sticky note; the text keeps the theme's text colour on it.</summary>
    public Color Paper(string? key) => SystemInformation.HighContrast ? SystemColors.Window : Hex((key, Dark) switch
    {
        ("green", false) => 0xEAF7DD, ("green", true) => 0x1E2C1C, ("blue", false) => 0xE8F3FF, ("blue", true) => 0x16283F,
        ("pink", false) => 0xFDEAF3, ("pink", true) => 0x331E2C, ("purple", false) => 0xF1EAFD, ("purple", true) => 0x271F3D,
        ("orange", false) => 0xFFEFDD, ("orange", true) => 0x33251A, (_, false) => 0xFFF9D6, _ => 0x2C2A1C
    });

    /// <summary>The strong colour of a sticky note: its strip on the left and the swatch in the menu.</summary>
    public Color Strip(string? key) => SystemInformation.HighContrast ? SystemColors.WindowText : Hex((key, Dark) switch
    {
        ("green", false) => 0x7DB53A, ("green", true) => 0x9BD060, ("blue", false) => 0x4C97E0, ("blue", true) => 0x63AEF5,
        ("pink", false) => 0xD9659C, ("pink", true) => 0xF08ABB, ("purple", false) => 0x9470D8, ("purple", true) => 0xB396F0,
        ("orange", false) => 0xE08A3C, ("orange", true) => 0xF5A45C, (_, false) => 0xE0BC1E, _ => 0xF0CF45
    });

    /// <summary>The first row of a table, when it is its header.</summary>
    public Color TableHead => SystemInformation.HighContrast ? SystemColors.Window : Hex(Dark ? 0x182540 : 0xF4F6FC);

    /// <summary>The surface of a callout and its icon (docs/design/memoir-040); in high contrast only the icon and the heading tell the kinds apart.</summary>
    public Color CalloutPaper(CalloutKind kind) => SystemInformation.HighContrast ? SystemColors.Window : Hex((kind, Dark) switch
    {
        (CalloutKind.Tip, false) => 0xEDF6E3, (CalloutKind.Tip, true) => 0x1C2C1B, (CalloutKind.Warning, false) => 0xFFF3E2, (CalloutKind.Warning, true) => 0x33261A,
        (CalloutKind.Quote, false) => 0xF1F3F8, (CalloutKind.Quote, true) => 0x18233A, (CalloutKind.Decision, false) => 0xF3EDFC, (CalloutKind.Decision, true) => 0x271F40,
        (_, false) => 0xEAF2FE, _ => 0x15273F
    });
    public Color CalloutInk(CalloutKind kind) => SystemInformation.HighContrast ? SystemColors.WindowText : Hex((kind, Dark) switch
    {
        (CalloutKind.Tip, false) => 0x4F7A12, (CalloutKind.Tip, true) => 0x9BD94A, (CalloutKind.Warning, false) => 0xB45309, (CalloutKind.Warning, true) => 0xFFB870,
        (CalloutKind.Quote, false) => 0x52617C, (CalloutKind.Quote, true) => 0xAFBBD3, (CalloutKind.Decision, false) => 0x6B3FB5, (CalloutKind.Decision, true) => 0xC9AEFF,
        (_, false) => 0x1D56B0, _ => 0x8CC4FF
    });
}

internal enum MemoirIcon { None, Search, Panel, Plus, Dots, Grip, ChevronRight, ChevronDown, Text, Sticky, Grid, Close, Notebook, Page, Check, Heading, Bullets, Numbers, AlignLeft, AlignCenter, AlignRight, Restart,
    EdgeLeft, MiddleX, EdgeRight, EdgeTop, MiddleY, EdgeBottom, SpreadX, SpreadY, Minus, Fit,
    // From the shared catalogue.
    Image, OpenOut, Save, Attachment, Link, Info, Tip, Warning, Quote, Decision, Table }

/// <summary>The few line icons of the mockups, drawn in their 16 × 16 frame.</summary>
internal static class MemoirIcons
{
    public static void Draw(Graphics g, MemoirIcon icon, RectangleF box, Color ink)
    {
        if (icon == MemoirIcon.None) return;
        string? shared = icon switch { MemoirIcon.Image => "ui-image", MemoirIcon.OpenOut => "ui-open-link", MemoirIcon.Save => "ui-save",
            MemoirIcon.Attachment => "mark-attachment", MemoirIcon.Link => "tech-link", MemoirIcon.Info => "status-info", MemoirIcon.Tip => "idea-bulb",
            MemoirIcon.Warning => "status-warning", MemoirIcon.Quote => "text-quote", MemoirIcon.Decision => "mark-decision", MemoirIcon.Table => "ui-table", _ => null };
        if (shared is not null)
        {
            CatalogIconRenderer.Draw(g, shared, box, new CatalogIconStyle(ink, Color.Transparent, ink.GetBrightness() > .5f) { Mono = true });
            return;
        }
        GraphicsState state = g.Save();
        g.SmoothingMode = SmoothingMode.AntiAlias;
        g.TranslateTransform(box.X, box.Y);
        g.ScaleTransform(box.Width / 16f, box.Height / 16f);
        using var pen = new Pen(ink, 1.6f) { StartCap = LineCap.Round, EndCap = LineCap.Round, LineJoin = LineJoin.Round };
        using var fill = new SolidBrush(ink);
        void Line(params float[] p) => g.DrawLines(pen, [.. Enumerable.Range(0, p.Length / 2).Select(i => new PointF(p[2 * i], p[2 * i + 1]))]);
        void Dot(float x, float y, float r) => g.FillEllipse(fill, x - r, y - r, 2 * r, 2 * r);
        switch (icon)
        {
            case MemoirIcon.Search: g.DrawEllipse(pen, 2, 2, 10, 10); Line(10.8f, 10.8f, 14, 14); break;
            case MemoirIcon.Panel: g.DrawRectangle(pen, 2, 3, 12, 10); Line(6, 3, 6, 13); break;
            case MemoirIcon.Plus: Line(8, 3, 8, 13); Line(3, 8, 13, 8); break;
            case MemoirIcon.Dots: Dot(3, 8, 1.4f); Dot(8, 8, 1.4f); Dot(13, 8, 1.4f); break;
            case MemoirIcon.Grip: foreach (float y in new[] { 3f, 8, 13 }) { Dot(5, y, 1.3f); Dot(11, y, 1.3f); } break;
            case MemoirIcon.ChevronRight: Line(6, 4, 10, 8, 6, 12); break;
            case MemoirIcon.ChevronDown: Line(4, 6, 8, 10, 12, 6); break;
            case MemoirIcon.Text: Line(3, 4, 3, 3, 13, 3, 13, 4); Line(8, 3, 8, 13); break;
            case MemoirIcon.Sticky: Line(3, 2.5f, 13, 2.5f, 13, 9.5f, 9, 13.5f, 3, 13.5f, 3, 2.5f); Line(13, 9.5f, 9, 9.5f, 9, 13.5f); break;
            case MemoirIcon.Grid: Line(2, 5.5f, 14, 5.5f); Line(2, 10.5f, 14, 10.5f); Line(5.5f, 2, 5.5f, 14); Line(10.5f, 2, 10.5f, 14); break;
            case MemoirIcon.Notebook: Line(4, 2, 13, 2, 13, 14, 4, 14, 4, 2); Line(2.5f, 5, 5.5f, 5); Line(2.5f, 11, 5.5f, 11); Line(8, 6, 10.5f, 6); break;
            case MemoirIcon.Page: Line(3.5f, 2, 9, 2, 12.5f, 5.5f, 12.5f, 14, 3.5f, 14, 3.5f, 2); Line(6, 8, 10, 8); Line(6, 11, 10, 11); break;
            case MemoirIcon.Check: g.DrawRectangle(pen, 2.5f, 2.5f, 11, 11); Line(5.2f, 8.2f, 7.2f, 10.2f, 10.8f, 5.8f); break;
            case MemoirIcon.Heading: Line(4, 3, 4, 13); Line(12, 3, 12, 13); Line(4, 8, 12, 8); break;
            case MemoirIcon.Bullets: foreach (float y in new[] { 4f, 8, 12 }) { Dot(2.5f, y, 1.1f); Line(6, y, 14, y); } break;
            case MemoirIcon.Numbers: Line(2, 3.4f, 3.2f, 2.6f, 3.2f, 6.2f); Line(2, 10, 3.6f, 10, 2, 13, 3.8f, 13); Line(7, 4.5f, 14, 4.5f); Line(7, 11.5f, 14, 11.5f); break;
            case MemoirIcon.AlignLeft: Line(2, 4, 14, 4); Line(2, 8, 10, 8); Line(2, 12, 12, 12); break;
            case MemoirIcon.AlignCenter: Line(2, 4, 14, 4); Line(4, 8, 12, 8); Line(3, 12, 13, 12); break;
            case MemoirIcon.AlignRight: Line(2, 4, 14, 4); Line(6, 8, 14, 8); Line(4, 12, 14, 12); break;
            case MemoirIcon.Restart: g.DrawArc(pen, 3, 3, 10, 10, 0, 316); Line(13, 2.5f, 13, 5, 10.5f, 5); break;
            case MemoirIcon.EdgeLeft: Line(2.5f, 2, 2.5f, 14); Line(5, 4.5f, 13.5f, 4.5f); Line(5, 10.5f, 10, 10.5f); break;
            case MemoirIcon.MiddleX: Line(8, 2, 8, 14); Line(3.5f, 4.5f, 12.5f, 4.5f); Line(5.5f, 10.5f, 10.5f, 10.5f); break;
            case MemoirIcon.EdgeRight: Line(13.5f, 2, 13.5f, 14); Line(2.5f, 4.5f, 11, 4.5f); Line(6, 10.5f, 11, 10.5f); break;
            case MemoirIcon.EdgeTop: Line(2, 2.5f, 14, 2.5f); Line(4.5f, 5, 4.5f, 13.5f); Line(10.5f, 5, 10.5f, 10); break;
            case MemoirIcon.MiddleY: Line(2, 8, 14, 8); Line(4.5f, 3.5f, 4.5f, 12.5f); Line(10.5f, 5.5f, 10.5f, 10.5f); break;
            case MemoirIcon.EdgeBottom: Line(2, 13.5f, 14, 13.5f); Line(4.5f, 2.5f, 4.5f, 11); Line(10.5f, 6, 10.5f, 11); break;
            case MemoirIcon.SpreadX: Line(2.5f, 2, 2.5f, 14); Line(13.5f, 2, 13.5f, 14); Line(6.5f, 4.5f, 9.5f, 4.5f, 9.5f, 11.5f, 6.5f, 11.5f, 6.5f, 4.5f); break;
            case MemoirIcon.SpreadY: Line(2, 2.5f, 14, 2.5f); Line(2, 13.5f, 14, 13.5f); Line(4.5f, 6.5f, 11.5f, 6.5f, 11.5f, 9.5f, 4.5f, 9.5f, 4.5f, 6.5f); break;
            case MemoirIcon.Minus: Line(3, 8, 13, 8); break;
            case MemoirIcon.Fit: Line(2.5f, 6, 2.5f, 2.5f, 6, 2.5f); Line(10, 2.5f, 13.5f, 2.5f, 13.5f, 6); Line(13.5f, 10, 13.5f, 13.5f, 10, 13.5f); Line(6, 13.5f, 2.5f, 13.5f, 2.5f, 10); break;
            case MemoirIcon.Close: Line(4, 4, 12, 12); Line(12, 4, 4, 12); break;
        }
        g.Restore(state);
    }

    public static GraphicsPath Rounded(RectangleF box, float radius)
    {
        var path = new GraphicsPath();
        path.AddRoundedRectangle(box, new SizeF(radius * 2, radius * 2));
        return path;
    }
}
