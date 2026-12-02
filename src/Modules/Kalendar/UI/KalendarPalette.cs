using System.Drawing.Drawing2D;
using RadimHub.Controls;
using RadimHub.Modules.Kalendar.Data;

namespace RadimHub.Modules.Kalendar.UI;

/// <summary>
/// Schválené barvy modulu a značky druhů. Neutrální plochy a text jsou vždy z ControlTokens,
/// akcent slouží jen ke zvýraznění. Barvy identity se v bloku 3 přesunou do sdíleného ModuleIdentity.
/// </summary>
internal static class KalendarPalette
{
    public static Color Accent(bool dark) => dark ? Color.FromArgb(0xEE, 0x6A, 0xC8) : Color.FromArgb(0xA8, 0x1B, 0x86);
    public static Color Ink(bool dark) => dark ? Color.FromArgb(0xF9, 0xC6, 0xEA) : Color.FromArgb(0x87, 0x15, 0x6C);
    /// <summary>Text na akcentním povrchu primárního tlačítka.</summary>
    public static Color OnAccent(bool dark) => dark ? Color.Black : Color.White;

    public static Color Kind(NoteKind kind, bool dark) => (kind, dark) switch
    {
        (NoteKind.Volno, true) => Color.FromArgb(0x2D, 0xB8, 0x72),
        (NoteKind.Volno, false) => Color.FromArgb(0x0B, 0x7A, 0x4B),
        (NoteKind.HomeOffice, true) => Color.FromArgb(0x5B, 0x9D, 0xFF),
        (NoteKind.HomeOffice, false) => Color.FromArgb(0x1D, 0x4E, 0xD8),
        (NoteKind.Lekar, true) => Color.FromArgb(0xFD, 0xE0, 0x47),
        (NoteKind.Lekar, false) => Color.FromArgb(0x71, 0x3F, 0x12),
        (_, true) => Color.FromArgb(0xCB, 0xD5, 0xE1),
        _ => Color.FromArgb(0x5B, 0x6B, 0x84),
    };

    public static string Shape(NoteKind kind) => kind switch
    {
        NoteKind.Volno => "kolečko",
        NoteKind.HomeOffice => "čtverec",
        NoteKind.Lekar => "trojúhelník",
        _ => "kosočtverec",
    };

    /// <summary>Povrch vybraného řádku a řádku pod myší; testy na něm ověřují kontrast značek.</summary>
    public static Color Selected(ControlTokens tokens, bool dark) => Blend(tokens.Raised, Accent(dark), dark ? 14 : 10);
    public static Color Hover(ControlTokens tokens) => tokens.Raised;

    public static Color Blend(Color a, Color b, int percent) => Color.FromArgb(
        (a.R * (100 - percent) + b.R * percent) / 100,
        (a.G * (100 - percent) + b.G * percent) / 100,
        (a.B * (100 - percent) + b.B * percent) / 100);

    /// <summary>Vektorová značka druhu vepsaná do čtverce <paramref name="box"/>.</summary>
    public static void DrawMarker(Graphics g, RectangleF box, NoteKind kind, bool dark)
    {
        GraphicsState state = g.Save();
        g.SmoothingMode = SmoothingMode.AntiAlias;
        using var brush = new SolidBrush(Kind(kind, dark));
        float s = Math.Min(box.Width, box.Height);
        var r = new RectangleF(box.X + (box.Width - s) / 2, box.Y + (box.Height - s) / 2, s, s);
        switch (kind)
        {
            case NoteKind.Volno:
                g.FillEllipse(brush, r);
                break;
            case NoteKind.HomeOffice:
                var square = RectangleF.Inflate(r, -s * .06f, -s * .06f);
                using (var path = Rounded(square, s * .18f)) g.FillPath(brush, path);
                break;
            case NoteKind.Lekar:
                g.FillPolygon(brush, new PointF[]
                {
                    new(r.X + s / 2, r.Y + s * .04f), new(r.Right, r.Bottom - s * .06f), new(r.X, r.Bottom - s * .06f),
                });
                break;
            default:
                g.FillPolygon(brush, new PointF[]
                {
                    new(r.X + s / 2, r.Y), new(r.Right, r.Y + s / 2), new(r.X + s / 2, r.Bottom), new(r.X, r.Y + s / 2),
                });
                break;
        }
        g.Restore(state);
    }

    private static GraphicsPath Rounded(RectangleF r, float radius)
    {
        var path = new GraphicsPath();
        float d = radius * 2;
        path.AddArc(r.X, r.Y, d, d, 180, 90);
        path.AddArc(r.Right - d, r.Y, d, d, 270, 90);
        path.AddArc(r.Right - d, r.Bottom - d, d, d, 0, 90);
        path.AddArc(r.X, r.Bottom - d, d, d, 90, 90);
        path.CloseFigure();
        return path;
    }

    /// <summary>Kontrastní poměr podle WCAG 2.x.</summary>
    public static double Contrast(Color a, Color b)
    {
        static double Channel(int value)
        {
            double c = value / 255.0;
            return c <= .03928 ? c / 12.92 : Math.Pow((c + .055) / 1.055, 2.4);
        }
        static double Luminance(Color c) => .2126 * Channel(c.R) + .7152 * Channel(c.G) + .0722 * Channel(c.B);
        double x = Luminance(a), y = Luminance(b);
        return (Math.Max(x, y) + .05) / (Math.Min(x, y) + .05);
    }
}
