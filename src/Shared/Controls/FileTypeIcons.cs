using System.Drawing.Drawing2D;
using System.Drawing.Text;

namespace RadimHub.Controls;

/// <summary>The symbol drawn on a format icon; formats of one family share it and differ by label and color.</summary>
public enum FileTypeGlyph { Sheet, Document, Pdf, Slides, Table, Markup, Braces, Text, Database, Archive, Executable, Shortcut, Image, Layers, Code, Script, Markdown }

/// <summary>A dedicated icon of a file format: the label it shows, a shorter label for narrow icons, its color and symbol.</summary>
public sealed record FileTypeIcon(string Id, string Label, string ShortLabel, Color Color, FileTypeGlyph Glyph);

/// <summary>
/// Shared catalog and vector renderer of file format icons (RH-053). The format comes only from the extension of the
/// path text, case-insensitive, compound extensions first; no file content, file system or registry is read. The icon is
/// a document page with a colored label band, the format abbreviation and a symbol, so it never depends on color alone.
/// Rendered bitmaps are kept in a small bounded cache that is disposed as a whole when it fills.
/// </summary>
public static class FileTypeIcons
{
    private const int CacheLimit = 96;
    private static readonly object CacheLock = new();
    private static readonly Dictionary<(string Id, int Size, int Outline, int Paper), Bitmap> Cache = new();

    private static readonly FileTypeIcon[] Catalog =
    [
        new("xlsx", "XLSX", "XLS", Hex(0x1D7044), FileTypeGlyph.Sheet),
        new("docx", "DOCX", "DOC", Hex(0x2B5797), FileTypeGlyph.Document),
        new("pdf", "PDF", "PDF", Hex(0xC62828), FileTypeGlyph.Pdf),
        new("pptx", "PPTX", "PPT", Hex(0xC4511F), FileTypeGlyph.Slides),
        new("csv", "CSV", "CSV", Hex(0x2E7D32), FileTypeGlyph.Table),
        new("xml", "XML", "XML", Hex(0x6A4C93), FileTypeGlyph.Markup),
        new("json", "JSON", "JSN", Hex(0x8D6E00), FileTypeGlyph.Braces),
        new("txt", "TXT", "TXT", Hex(0x546E7A), FileTypeGlyph.Text),
        new("accdb", "ACCDB", "ACC", Hex(0xA4373A), FileTypeGlyph.Database),
        new("sql", "SQL", "SQL", Hex(0x00758F), FileTypeGlyph.Database),
        new("zip", "ZIP", "ZIP", Hex(0x7B5E00), FileTypeGlyph.Archive),
        new("7z", "7Z", "7Z", Hex(0x37474F), FileTypeGlyph.Archive),
        new("rar", "RAR", "RAR", Hex(0x5E35B1), FileTypeGlyph.Archive),
        new("tar.gz", "TAR.GZ", "TGZ", Hex(0x6D4C41), FileTypeGlyph.Archive),
        new("tar.bz2", "TAR.BZ2", "TBZ", Hex(0x795548), FileTypeGlyph.Archive),
        new("tar.xz", "TAR.XZ", "TXZ", Hex(0x5D4037), FileTypeGlyph.Archive),
        new("tar.zst", "TAR.ZST", "TZS", Hex(0x4E342E), FileTypeGlyph.Archive),
        new("exe", "EXE", "EXE", Hex(0x455A64), FileTypeGlyph.Executable),
        new("lnk", "LNK", "LNK", Hex(0x0277BD), FileTypeGlyph.Shortcut),
        new("jpg", "JPG", "JPG", Hex(0xAD1457), FileTypeGlyph.Image),
        new("png", "PNG", "PNG", Hex(0x00897B), FileTypeGlyph.Image),
        new("psd", "PSD", "PSD", Hex(0x1565C0), FileTypeGlyph.Layers),
        new("py", "PY", "PY", Hex(0x306998), FileTypeGlyph.Code),
        new("bas", "BAS", "BAS", Hex(0x3F51B5), FileTypeGlyph.Code),
        new("html", "HTML", "HTM", Hex(0xD84315), FileTypeGlyph.Markup),
        new("md", "MD", "MD", Hex(0x424242), FileTypeGlyph.Markdown),
        new("bat", "BAT", "BAT", Hex(0x33691E), FileTypeGlyph.Script),
        new("ps1", "PS1", "PS1", Hex(0x01579B), FileTypeGlyph.Script)
    ];

    // Aliases of the same format. RHA is reserved for a future RadimHub archive and intentionally not recognized.
    private static readonly Dictionary<string, FileTypeIcon> ByExtension = Catalog
        .Select(icon => KeyValuePair.Create(icon.Id, icon))
        .Concat([KeyValuePair.Create("jpeg", Find("jpg")), KeyValuePair.Create("htm", Find("html"))])
        .ToDictionary(entry => entry.Key, entry => entry.Value, StringComparer.OrdinalIgnoreCase);

    // Longest first: "a.tar.gz" is TAR.GZ, never a generic GZ.
    private static readonly string[] Compound = ByExtension.Keys.Where(key => key.Contains('.'))
        .OrderByDescending(key => key.Length).ToArray();

    /// <summary>Every format of the catalog, each once.</summary>
    public static IReadOnlyList<FileTypeIcon> All => Catalog;

    /// <summary>The format of a path or file name by its extension; null for an unknown extension or a web address.</summary>
    public static FileTypeIcon? FromPath(string? path)
    {
        if (string.IsNullOrWhiteSpace(path)) return null;
        string text = path.Trim().Trim('"').TrimEnd('\\', '/');
        if (text.Contains("://", StringComparison.Ordinal)) return null;
        int separator = text.LastIndexOfAny(['\\', '/']);
        string name = separator >= 0 ? text[(separator + 1)..] : text;
        foreach (string compound in Compound)
            if (name.Length > compound.Length + 1 && name.EndsWith("." + compound, StringComparison.OrdinalIgnoreCase))
                return ByExtension[compound];
        int dot = name.LastIndexOf('.');
        return dot > 0 && dot < name.Length - 1 && ByExtension.TryGetValue(name[(dot + 1)..], out var icon) ? icon : null;
    }

    /// <summary>
    /// Draws the icon centered in a square of <paramref name="bounds"/> (device pixels, so DPI scaling follows the
    /// caller's layout). The page uses the caller's outline and paper colors, the label band the format color.
    /// </summary>
    public static void Draw(Graphics graphics, RectangleF bounds, FileTypeIcon icon, Color outline, Color paper)
    {
        int size = (int)Math.Floor(Math.Min(bounds.Width, bounds.Height));
        if (size <= 4) return;
        var key = (icon.Id, size, outline.ToArgb(), paper.ToArgb());
        Bitmap? bitmap;
        lock (CacheLock)
        {
            if (!Cache.TryGetValue(key, out bitmap))
            {
                if (Cache.Count >= CacheLimit) ClearCache();
                bitmap = Render(icon, size, outline, paper);
                Cache[key] = bitmap;
            }
            float left = bounds.Left + (bounds.Width - size) / 2F, top = bounds.Top + (bounds.Height - size) / 2F;
            graphics.DrawImage(bitmap, (int)Math.Round(left), (int)Math.Round(top), size, size);
        }
    }

    /// <summary>Number of cached bitmaps, for tests.</summary>
    public static int CachedCount { get { lock (CacheLock) return Cache.Count; } }

    /// <summary>Releases every cached bitmap.</summary>
    public static void ClearCache()
    {
        lock (CacheLock)
        {
            foreach (Bitmap bitmap in Cache.Values) bitmap.Dispose();
            Cache.Clear();
        }
    }

    private static Bitmap Render(FileTypeIcon icon, int size, Color outline, Color paper)
    {
        var bitmap = new Bitmap(size, size, System.Drawing.Imaging.PixelFormat.Format32bppPArgb);
        using Graphics g = Graphics.FromImage(bitmap);
        g.SmoothingMode = SmoothingMode.AntiAlias;
        g.PixelOffsetMode = PixelOffsetMode.HighQuality;
        g.TextRenderingHint = TextRenderingHint.AntiAliasGridFit;

        float left = size * 0.16F, top = size * 0.06F, width = size * 0.68F, height = size * 0.88F, fold = width * 0.28F;
        float stroke = Math.Max(1.2F, size * 0.036F);
        using var page = new GraphicsPath();
        page.AddPolygon(new PointF[]
        {
            new(left, top), new(left + width - fold, top), new(left + width, top + fold),
            new(left + width, top + height), new(left, top + height)
        });
        using (var fill = new SolidBrush(paper)) g.FillPath(fill, page);
        using var pen = new Pen(outline, stroke) { LineJoin = LineJoin.Round };
        g.DrawPath(pen, page);
        g.DrawLines(pen, new PointF[] { new(left + width - fold, top), new(left + width - fold, top + fold), new(left + width, top + fold) });

        // Label band across the lower part of the page, extending slightly past its left edge. Small icons get a
        // taller band over the whole width so the abbreviation stays readable without the symbol.
        bool small = size < 30;
        float bandTop = small ? size * 0.48F : top + height * 0.56F, bandHeight = small ? size * 0.46F : height * 0.30F;
        var band = small ? new RectangleF(0, bandTop, size, bandHeight)
            : new RectangleF(size * 0.06F, bandTop, left + width - size * 0.06F + stroke / 2F, bandHeight);
        using (var bandPath = Rounded(band, Math.Max(1.5F, size * 0.05F)))
        using (var bandBrush = new SolidBrush(icon.Color))
            g.FillPath(bandBrush, bandPath);
        DrawLabel(g, icon, band, small);

        // Symbol in the upper part of the page; omitted where it could not be read.
        if (!small)
        {
            var area = new RectangleF(left + width * 0.18F, top + height * 0.16F, width * 0.56F, height * 0.34F);
            using var glyphPen = new Pen(icon.Color, Math.Max(1.2F, size * 0.04F)) { StartCap = LineCap.Round, EndCap = LineCap.Round, LineJoin = LineJoin.Round };
            using var glyphBrush = new SolidBrush(icon.Color);
            DrawGlyph(g, icon.Glyph, area, glyphPen, glyphBrush);
        }
        return bitmap;
    }

    private static void DrawLabel(Graphics g, FileTypeIcon icon, RectangleF band, bool small)
    {
        using var format = new StringFormat(StringFormat.GenericTypographic)
        { Alignment = StringAlignment.Center, LineAlignment = StringAlignment.Center, FormatFlags = StringFormatFlags.NoWrap };
        float available = band.Width - (small ? 0F : band.Height * 0.25F);
        foreach (string text in small ? new[] { icon.ShortLabel } : new[] { icon.Label, icon.ShortLabel })
        {
            for (float em = band.Height * (small ? 0.9F : 0.70F); em >= 4.5F; em -= 0.5F)
            {
                using var font = new Font("Segoe UI", em, FontStyle.Bold, GraphicsUnit.Pixel);
                if (g.MeasureString(text, font, PointF.Empty, format).Width > available) continue;
                using var white = new SolidBrush(Color.White);
                g.DrawString(text, font, white, band, format);
                return;
            }
        }
    }

    private static void DrawGlyph(Graphics g, FileTypeGlyph glyph, RectangleF r, Pen pen, Brush brush)
    {
        float x = r.Left, y = r.Top, w = r.Width, h = r.Height, cx = x + w / 2F, cy = y + h / 2F;
        switch (glyph)
        {
            case FileTypeGlyph.Sheet:
                g.DrawRectangle(pen, x, y, w, h);
                g.DrawLine(pen, x + w / 3F, y, x + w / 3F, y + h);
                g.DrawLine(pen, x, cy, x + w, cy);
                break;
            case FileTypeGlyph.Table:
                for (int row = 0; row < 3; row++)
                {
                    float ry = y + h * (0.15F + row * 0.35F);
                    g.DrawLine(pen, x, ry, x + w * 0.35F, ry);
                    g.DrawLine(pen, x + w * 0.55F, ry, x + w, ry);
                }
                break;
            case FileTypeGlyph.Document:
            case FileTypeGlyph.Text:
                float[] lengths = glyph == FileTypeGlyph.Document ? [1F, 0.8F, 1F] : [0.9F, 0.6F, 0.75F];
                for (int line = 0; line < 3; line++)
                    g.DrawLine(pen, x, y + h * (0.12F + line * 0.38F), x + w * lengths[line], y + h * (0.12F + line * 0.38F));
                break;
            case FileTypeGlyph.Pdf:
                using (var path = new GraphicsPath())
                {
                    // A bookmark ribbon.
                    path.AddPolygon(new PointF[] { new(cx - w * 0.28F, y), new(cx + w * 0.28F, y), new(cx + w * 0.28F, y + h), new(cx, y + h * 0.7F), new(cx - w * 0.28F, y + h) });
                    g.FillPath(brush, path);
                }
                break;
            case FileTypeGlyph.Slides:
                g.DrawRectangle(pen, x, y, w, h * 0.72F);
                g.DrawLine(pen, cx, y + h * 0.72F, cx, y + h);
                g.FillRectangle(brush, x + w * 0.22F, y + h * 0.22F, w * 0.3F, h * 0.28F);
                break;
            case FileTypeGlyph.Markup:
                g.DrawLines(pen, new PointF[] { new(x + w * 0.3F, y), new(x, cy), new(x + w * 0.3F, y + h) });
                g.DrawLines(pen, new PointF[] { new(x + w * 0.7F, y), new(x + w, cy), new(x + w * 0.7F, y + h) });
                break;
            case FileTypeGlyph.Braces:
                g.DrawBezier(pen, x + w * 0.32F, y, x + w * 0.1F, y, x + w * 0.2F, cy, x, cy);
                g.DrawBezier(pen, x, cy, x + w * 0.2F, cy, x + w * 0.1F, y + h, x + w * 0.32F, y + h);
                g.DrawBezier(pen, x + w * 0.68F, y, x + w * 0.9F, y, x + w * 0.8F, cy, x + w, cy);
                g.DrawBezier(pen, x + w, cy, x + w * 0.8F, cy, x + w * 0.9F, y + h, x + w * 0.68F, y + h);
                break;
            case FileTypeGlyph.Database:
                float e = h * 0.28F;
                g.DrawEllipse(pen, x + w * 0.1F, y, w * 0.8F, e);
                g.DrawLine(pen, x + w * 0.1F, y + e / 2F, x + w * 0.1F, y + h - e / 2F);
                g.DrawLine(pen, x + w * 0.9F, y + e / 2F, x + w * 0.9F, y + h - e / 2F);
                g.DrawArc(pen, x + w * 0.1F, y + h - e, w * 0.8F, e, 0, 180);
                break;
            case FileTypeGlyph.Archive:
                g.DrawLine(pen, cx, y, cx, y + h * 0.55F);
                for (int tooth = 0; tooth < 3; tooth++)
                {
                    float ty = y + h * (0.08F + tooth * 0.18F);
                    g.DrawLine(pen, cx - w * 0.16F, ty, cx + w * 0.16F, ty);
                }
                g.FillRectangle(brush, cx - w * 0.18F, y + h * 0.62F, w * 0.36F, h * 0.38F);
                break;
            case FileTypeGlyph.Executable:
                g.DrawRectangle(pen, x, y, w, h);
                g.FillRectangle(brush, x, y, w, h * 0.3F);
                break;
            case FileTypeGlyph.Shortcut:
                g.DrawRectangle(pen, x + w * 0.05F, y + h * 0.05F, w * 0.9F, h * 0.9F);
                g.DrawBezier(pen, x + w * 0.25F, y + h * 0.85F, x + w * 0.25F, y + h * 0.35F, x + w * 0.45F, y + h * 0.3F, x + w * 0.78F, y + h * 0.3F);
                g.DrawLines(pen, new PointF[] { new(x + w * 0.6F, y + h * 0.1F), new(x + w * 0.8F, y + h * 0.3F), new(x + w * 0.6F, y + h * 0.5F) });
                break;
            case FileTypeGlyph.Image:
                g.DrawRectangle(pen, x, y, w, h);
                g.FillPolygon(brush, new PointF[] { new(x, y + h), new(x + w * 0.38F, y + h * 0.38F), new(x + w * 0.62F, y + h * 0.72F), new(x + w * 0.76F, y + h * 0.55F), new(x + w, y + h) });
                g.FillEllipse(brush, x + w * 0.66F, y + h * 0.12F, w * 0.18F, w * 0.18F);
                break;
            case FileTypeGlyph.Layers:
                for (int layer = 2; layer >= 0; layer--)
                {
                    float ly = y + h * layer * 0.25F;
                    var points = new PointF[] { new(cx, ly), new(x + w, ly + h * 0.22F), new(cx, ly + h * 0.44F), new(x, ly + h * 0.22F) };
                    if (layer == 0) g.FillPolygon(brush, points); else g.DrawPolygon(pen, points);
                }
                break;
            case FileTypeGlyph.Code:
                g.DrawLines(pen, new PointF[] { new(x + w * 0.28F, y + h * 0.1F), new(x, cy), new(x + w * 0.28F, y + h * 0.9F) });
                g.DrawLines(pen, new PointF[] { new(x + w * 0.72F, y + h * 0.1F), new(x + w, cy), new(x + w * 0.72F, y + h * 0.9F) });
                g.DrawLine(pen, x + w * 0.58F, y, x + w * 0.42F, y + h);
                break;
            case FileTypeGlyph.Script:
                g.DrawLines(pen, new PointF[] { new(x, y + h * 0.15F), new(x + w * 0.35F, cy), new(x, y + h * 0.85F) });
                g.DrawLine(pen, x + w * 0.5F, y + h * 0.9F, x + w, y + h * 0.9F);
                break;
            case FileTypeGlyph.Markdown:
                g.DrawLines(pen, new PointF[] { new(x, y + h), new(x, y), new(x + w * 0.3F, y + h * 0.5F), new(x + w * 0.6F, y), new(x + w * 0.6F, y + h) });
                g.DrawLine(pen, x + w * 0.85F, y, x + w * 0.85F, y + h);
                g.DrawLines(pen, new PointF[] { new(x + w * 0.72F, y + h * 0.7F), new(x + w * 0.85F, y + h), new(x + w * 0.98F, y + h * 0.7F) });
                break;
        }
    }

    private static GraphicsPath Rounded(RectangleF r, float radius)
    {
        var path = new GraphicsPath();
        float d = Math.Min(radius * 2F, Math.Min(r.Width, r.Height));
        path.AddArc(r.Left, r.Top, d, d, 180, 90);
        path.AddArc(r.Right - d, r.Top, d, d, 270, 90);
        path.AddArc(r.Right - d, r.Bottom - d, d, d, 0, 90);
        path.AddArc(r.Left, r.Bottom - d, d, d, 90, 90);
        path.CloseFigure();
        return path;
    }

    private static FileTypeIcon Find(string id) => Catalog.Single(icon => icon.Id == id);
    private static Color Hex(int rgb) => Color.FromArgb(255, Color.FromArgb(rgb));
}
