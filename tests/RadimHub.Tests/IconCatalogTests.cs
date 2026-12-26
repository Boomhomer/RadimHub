using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Drawing.Text;
using System.Globalization;
using System.Runtime.InteropServices;
using System.Security;
using System.Text;
using System.Text.Json;
using RadimHub.Controls;
using RadimHub.Mastermind;
using SkiaSharp;

/// <summary>Shared icon catalog IK-B (docs/ICON_CATALOG_PLAN.md).</summary>
internal static class IconCatalogTests
{
    private static readonly Color LightInk = Color.FromArgb(0x18, 0x24, 0x3A), DarkInk = Color.FromArgb(0xF3, 0xF5, 0xFF),
        DarkPaper = Color.FromArgb(0x11, 0x1B, 0x2E);
    private static readonly CatalogIconStyle Light = new(LightInk, Color.White, false), Dark = new(DarkInk, DarkPaper, true);

    private static void Require(bool condition, string message)
    {
        if (!condition) throw new Exception(message);
    }

    public static void Table()
    {
        var all = IconCatalog.All;
        Require(all.Count == 151, $"Expected 151 icons, got {all.Count}");
        Require(all.Select(i => i.Id).Distinct(StringComparer.Ordinal).Count() == 151, "Duplicate icon IDs");
        Require(all.All(i => i.Name.Length > 0 && i.Group.Length > 0 && i.Layers.Count > 0), "Icon without a name, group or layers");
        Require(all.All(i => ReferenceEquals(IconCatalog.Find(i.Id), i)), "Find must return the catalog entry");
        Require(IconCatalog.Find(null) == null && IconCatalog.Find("") == null && IconCatalog.Find("STATUS-CHECK") == null, "Unknown ID must return null");
        foreach (var old in IconLibrary.BuiltIn)
        {
            var icon = IconCatalog.Find(old.Id);
            Require(icon != null && icon.Name == old.Name && icon.Keywords == old.Keywords
                && icon.Group == IconLibrary.CategoryName(old.Category), $"{old.Id} differs from the Mastermind library");
        }
    }

    public static void MatchesApprovedData()
    {
        string text = File.ReadAllText(Path.Combine(FindRoot(), "docs", "ICON_CATALOG_DATA.md"));
        int from = text.IndexOf("```json", StringComparison.Ordinal) + 7;
        using var json = JsonDocument.Parse(text[from..text.IndexOf("```", from, StringComparison.Ordinal)]);
        var rows = json.RootElement.EnumerateArray().ToArray();
        Require(rows.Length == IconCatalog.All.Count, $"Approved data has {rows.Length} icons");
        for (int n = 0; n < rows.Length; n++)
        {
            var row = rows[n];
            var icon = IconCatalog.All[n];
            string Text(string key) => row.TryGetProperty(key, out var v) ? v.GetString()! : "";
            Require(icon.Id == Text("id") && icon.Name == Text("name") && icon.Group == Text("group") && icon.Keywords == Text("keywords")
                && icon.Accent == ToneOf(row, "color"), $"{icon.Id}: entry differs from the approved data");
            var layers = row.GetProperty("layers").EnumerateArray().Select(l => new CatalogIconLayer(
                l.GetProperty("m").GetString() == "fill", l.GetProperty("d").GetString()!, ToneOf(l, "c"),
                l.TryGetProperty("w", out var w) ? w.GetSingle() : 1f));
            Require(icon.Layers.SequenceEqual(layers), $"{icon.Id}: layers differ from the approved data");
        }
    }

    private static CatalogTone ToneOf(JsonElement row, string key)
    {
        if (!row.TryGetProperty(key, out var c)) return default;
        if (c.ValueKind == JsonValueKind.String) return new(c.GetString() == "on" ? CatalogToneKind.On : CatalogToneKind.Paper);
        int Rgb(int n) => int.Parse(c[n].GetString()![1..], NumberStyles.HexNumber, CultureInfo.InvariantCulture);
        return new(CatalogToneKind.Fixed, Rgb(0), Rgb(1));
    }

    private static string FindRoot()
    {
        foreach (string start in new[] { AppContext.BaseDirectory, Environment.CurrentDirectory })
            for (var dir = new DirectoryInfo(start); dir != null; dir = dir.Parent)
                if (File.Exists(Path.Combine(dir.FullName, "docs", "ICON_CATALOG_DATA.md"))) return dir.FullName;
        throw new FileNotFoundException("Run the test inside the repository: docs/ICON_CATALOG_DATA.md was not found.");
    }

    public static void PathData()
    {
        static RectangleF Bounds(string d) { using var p = CatalogIconRenderer.CreatePath(d); using var flat = Flat(p); return flat.GetBounds(); }
        static GraphicsPath Flat(GraphicsPath p) { var c = (GraphicsPath)p.Clone(); c.Flatten(null, .01f); return c; }
        static PointF Last(string d) { using var p = CatalogIconRenderer.CreatePath(d); return p.GetLastPoint(); }
        static bool Near(float a, double b) => Math.Abs(a - b) < .02;
        static void Same(string a, string b)
        {
            using var p = CatalogIconRenderer.CreatePath(a);
            using var q = CatalogIconRenderer.CreatePath(b);
            Require(p.PointCount == q.PointCount && p.PathTypes.SequenceEqual(q.PathTypes)
                && p.PathPoints.Zip(q.PathPoints).All(z => Near(z.First.X, z.Second.X) && Near(z.First.Y, z.Second.Y)), $"'{a}' and '{b}' differ: {string.Join(' ', p.PathPoints)} | {string.Join(' ', q.PathPoints)}");
        }
        Same("M1 2L3 4H7V9z", "m1 2l2 2h4v5z");
        Same("M1 2 3 4 5 6", "M1 2L3 4L5 6");
        Same("m1 2 3 4", "M1 2L4 6");
        Same("M4 .7a.7.7 0 1 0 0 1.4.7.7 0 1 0 0-1.4z", "M4 0.7A0.7 0.7 0 1 0 4 2.1A0.7 0.7 0 1 0 4 0.7Z");
        Same("M3 3a1 1 0 011-1", "M3 3A1 1 0 0 1 4 2");
        Same("M0 0C1 1 2 1 3 0S5-1 6 0", "M0 0c1 1 2 1 3 0c1-1 2-1 3 0");
        Same("M0 0Q3 6 6 0", "M0 0C2 4 4 4 6 0");
        Same("M2 2h4v4zl1 1", "M2 2L6 2L6 6zM2 2L3 3");
        // Half a circle: the sweep flag selects the side, the large flag the longer arc.
        var up = Bounds("M2 8A6 6 0 0 1 14 8");
        var down = Bounds("M2 8A6 6 0 0 0 14 8");
        Require(Near(up.Top, 2) && Near(up.Bottom, 8) && Near(down.Top, 8) && Near(down.Bottom, 14), "Sweep flag");
        var small = Bounds("M8 2A6 6 0 0 1 14 8");
        var large = Bounds("M8 2A6 6 0 1 1 14 8");
        Require(Near(small.Width, 6) && Near(small.Height, 6) && large.Width > 11 && large.Height > 11, "Large arc flag");
        var ellipse = Bounds("M1.8 8a6.2 3 0 0 1 12.4 0");
        Require(Near(ellipse.Top, 5) && Near(ellipse.Width, 12.4), "Elliptical arc");
        // Radii too small for the chord grow to fit.
        Require(Near(Bounds("M2 8A1 1 0 0 1 14 8").Top, 2) && Near(Last("M2 8A1 1 0 0 1 14 8").X, 14), "Scaled radii");
        foreach (string bad in new[] { "", " ", "L1 1", "5 5", "M1", "M1 1L2", "M1 1X2 2", "M1 1T2 2", "M1 1a1 1 0 2 0 1 1", "M1 1z 3", "M1 1L2 2#", "M1 1L- 2", "M1 1zz" })
        {
            bool rejected = false;
            try { CatalogIconRenderer.CreatePath(bad).Dispose(); }
            catch (FormatException) { rejected = true; }
            Require(rejected, $"Invalid path data '{bad}' must be rejected");
        }
    }

    public static void Rendering()
    {
        foreach (var icon in IconCatalog.All)
            foreach (int size in new[] { 16, 20, 32 })
            {
                const int pad = 4;
                // The fixed-color and paper layers must be found on any background, so the surface stays transparent.
                using var bmp = new Bitmap(size + 2 * pad, size + 2 * pad, PixelFormat.Format32bppArgb);
                using (var g = Graphics.FromImage(bmp))
                    Require(CatalogIconRenderer.Draw(g, icon.Id, new(pad, pad, size, size), Light), $"{icon.Id} not found");
                var px = Pixels(bmp);
                int inside = 0, outside = 0;
                for (int y = 0; y < bmp.Height; y++)
                    for (int x = 0; x < bmp.Width; x++)
                    {
                        int a = px[y * bmp.Width + x].A;
                        if (x >= pad && y >= pad && x < pad + size && y < pad + size) { if (a > 128) inside++; }
                        else if (a > 8) outside++;
                    }
                Require(inside >= size / 4, $"{icon.Id} is empty at {size} px");
                Require(outside == 0, $"{icon.Id} leaves its box at {size} px ({outside} pixels)");
            }

        // The icon stays square and centered, and the caller's Graphics state is untouched.
        using var wide = new Bitmap(60, 20, PixelFormat.Format32bppArgb);
        using (var g = Graphics.FromImage(wide))
        {
            // GDI+ may report a mode under another name than the one that was set, so compare what it reports before and after.
            g.SmoothingMode = SmoothingMode.None;
            g.PixelOffsetMode = PixelOffsetMode.None;
            g.TranslateTransform(1, 0);
            g.TranslateTransform(-1, 0);
            using var before = g.Transform;
            var expected = (g.SmoothingMode, g.PixelOffsetMode);
            CatalogIconRenderer.Draw(g, "plan-milestone", new(0, 0, 60, 20), Light);
            using var after = g.Transform;
            var actual = (g.SmoothingMode, g.PixelOffsetMode);
            Require(expected == actual && before.Elements.SequenceEqual(after.Elements), $"Graphics state must be restored: {expected} became {actual}");
            Require(expected.SmoothingMode != SmoothingMode.AntiAlias && expected.PixelOffsetMode != PixelOffsetMode.Half, "The state check needs modes the renderer changes");
            CatalogIconRenderer.Draw(g, "plan-milestone", new(0, 0, 0, 0), Light);
        }
        var w = Pixels(wide);
        var columns = Enumerable.Range(0, 60).Where(x => Enumerable.Range(0, 20).Any(y => w[y * 60 + x].A > 8)).ToArray();
        Require(columns[0] >= 20 && columns[^1] < 40 && Math.Abs(columns[0] + columns[^1] - 59) <= 1, "Icon must be a centered square");

        // Unknown ID: a visible placeholder in the text color, no exception.
        foreach (string? id in new[] { null, "", "future-icon" })
        {
            using var bmp = Render(id, 32, Light, out bool known);
            Require(!known && Pixels(bmp).Any(p => p.A > 200 && Close(p, LightInk)), "Unknown ID must draw a placeholder");
        }

        // Tint recolors a flag, but not a badge with its own colors.
        var red = Light with { Tint = Color.FromArgb(0xD9, 0x30, 0x25) };
        using (var flag = Render("prio-flag", 32, red, out _))
            Require(Pixels(flag).Where(p => p.A == 255).All(p => Close(p, red.Tint!.Value)), "Tint must recolor the flag");
        using (var plain = Render("mark-priority-4", 32, Light, out _))
        using (var tinted = Render("mark-priority-4", 32, red, out _))
            Require(Pixels(plain).SequenceEqual(Pixels(tinted)), "Tint must not recolor a badge");
        using (var day = Render("status-check", 32, Light, out _))
        using (var night = Render("status-check", 32, Dark, out _))
            Require(Pixels(day).Any(p => Close(p, Color.FromArgb(0x16, 0xA3, 0x4A))) && Pixels(night).Any(p => Close(p, Color.FromArgb(0x67, 0xC3, 0x89))), "Theme accent");

        // Several threads draw at once.
        Parallel.ForEach(Enumerable.Range(0, 8), _ =>
        {
            foreach (var icon in IconCatalog.All) Render(icon.Id, 20, Dark, out bool _).Dispose();
        });
    }

    public static void HighContrast()
    {
        var mono = new CatalogIconStyle(Color.White, Color.Black, true) { Mono = true, Tint = Color.Red };
        foreach (var icon in IconCatalog.All)
        {
            using var bmp = RenderOn(icon.Id, 32, mono);
            Require(Pixels(bmp).All(p => p.R == p.G && p.G == p.B), $"{icon.Id} uses a color in high contrast");
        }
        // Every badge of a family keeps a symbol of its own.
        foreach (string family in new[] { "mark-priority-", "mark-state-", "mark-progress-" })
        {
            var ids = IconCatalog.All.Select(i => i.Id).Where(i => i.StartsWith(family, StringComparison.Ordinal)).ToArray();
            Require(ids.Length == 5, $"{family} has {ids.Length} badges");
            var images = ids.Select(id => { using var b = RenderOn(id, 32, mono); return Pixels(b); }).ToArray();
            for (int a = 0; a < 5; a++)
                for (int b = a + 1; b < 5; b++)
                {
                    int differ = images[a].Zip(images[b]).Count(z => Math.Abs(z.First.R - z.Second.R) > 128);
                    Require(differ >= 12, $"{ids[a]} and {ids[b]} look the same in high contrast ({differ} pixels)");
                }
        }
    }

    /// <summary>The 48 original icons drawn from the catalog against the current Mastermind drawing, both with Skia.
    /// The shape is compared sixteen times larger and averaged. At the real size Skia rounds edge coverage to a few levels,
    /// so equal shapes differ by single edge pixels; that number is only reported, for the decision in IK-C.</summary>
    public static void MatchesMastermind()
    {
        var failures = new List<string>();
        double worst = 0, worstReal = 0; string worstId = "", worstRealId = "";
        const int block = 16;
        foreach (var old in IconLibrary.BuiltIn)
            foreach (int size in new[] { 18, 28, 64 })
                foreach (bool dark in new[] { false, true })
                {
                    var ink = dark ? new SKColor(0xF3, 0xF5, 0xFF) : new SKColor(0x18, 0x24, 0x3A);
                    var paper = dark ? new SKColor(0x11, 0x1B, 0x2E) : SKColors.White;
                    var icon = IconCatalog.Find(old.Id)!;
                    float width = Math.Max(1.4f, size * .11f);
                    byte[] Old(int px) => Skia(px, paper, c => IconLibrary.DrawBuiltIn(c, old.Id, SKRect.Create(0, 0, px, px), ink));
                    byte[] New(int px) => Skia(px, paper, c => DrawSkia(c, icon, px, ink, paper, dark, width * px / size));
                    double share = Differs(Shrink(Old(size * block), size * block, block), Shrink(New(size * block), size * block, block), 32);
                    double real = Differs(Old(size), New(size), 32);
                    if (real > worstReal) { worstReal = real; worstRealId = $"{old.Id} {size} px"; }
                    if (share > worst) { worst = share; worstId = $"{old.Id} {size} px"; }
                    if (share > .005) failures.Add($"{old.Id} {size} px {(dark ? "dark" : "light")}: {share:P2}");
                }
        // The comparison must notice a shift of a tenth of a grid unit.
        SKColor black = SKColors.Black, white = SKColors.White;
        byte[] still = Skia(28 * block, white, c => IconLibrary.DrawBuiltIn(c, "idea-target", SKRect.Create(0, 0, 28 * block, 28 * block), black));
        byte[] moved = Skia(28 * block, white, c => IconLibrary.DrawBuiltIn(c, "idea-target", SKRect.Create(2.8f, 0, 28 * block, 28 * block), black));
        Require(Differs(Shrink(still, 28 * block, block), Shrink(moved, 28 * block, block), 32) > .005, "The comparison does not notice a shifted icon");
        Console.WriteLine($"  Mastermind parity: worst {worstId} {worst:P2}, at the real size {worstRealId} {worstReal:P2}");
        Require(failures.Count == 0, "Icons differ from Mastermind: " + string.Join("; ", failures));
    }

    /// <summary>GDI+ against Skia for the whole catalog: both read the same path data the same way.</summary>
    public static void GdiMatchesSkia()
    {
        var failures = new List<string>();
        double worst = 0; string worstId = "";
        // Both are drawn sixteen times larger and averaged, so the comparison does not depend on how an engine smooths edges.
        const int size = 1024, block = 16;
        foreach (var icon in IconCatalog.All)
        {
            using var bmp = RenderOn(icon.Id, size, Light);
            byte[] gdi = Pixels(bmp).SelectMany(p => new[] { p.B, p.G, p.R, p.A }).ToArray();
            byte[] skia = Skia(size, SKColors.White, c => DrawSkia(c, icon, size, new(0x18, 0x24, 0x3A), SKColors.White, false, size * 1.5f / 16));
            double share = Differs(Shrink(gdi, size, block), Shrink(skia, size, block), 32);
            if (share > worst) { worst = share; worstId = icon.Id; }
            if (share > .005) failures.Add($"{icon.Id}: {share:P2}");
        }
        Console.WriteLine($"  GDI+ and Skia: worst {worstId} {worst:P2}");
        Require(failures.Count == 0, "GDI+ and Skia differ: " + string.Join("; ", failures));
    }

    private static void DrawSkia(SKCanvas canvas, CatalogIcon icon, float size, SKColor ink, SKColor paper, bool dark, float stroke)
    {
        float unit = size / 16f;
        foreach (var layer in icon.Layers)
        {
            var tone = layer.Tone.Kind == CatalogToneKind.Ink ? icon.Accent : layer.Tone;
            int rgb = dark ? tone.Dark : tone.Light;
            using var path = SKPath.ParseSvgPathData(layer.Data) ?? throw new Exception($"{icon.Id}: Skia rejected the path data");
            path.Transform(SKMatrix.CreateScale(unit, unit));
            using var paint = new SKPaint
            {
                IsAntialias = true, Style = layer.Filled ? SKPaintStyle.Fill : SKPaintStyle.Stroke,
                StrokeWidth = stroke * layer.Weight, StrokeCap = SKStrokeCap.Round, StrokeJoin = SKStrokeJoin.Round,
                Color = tone.Kind switch
                {
                    CatalogToneKind.Paper => paper,
                    CatalogToneKind.On => SKColors.White,
                    CatalogToneKind.Fixed => new((byte)(rgb >> 16), (byte)(rgb >> 8), (byte)rgb),
                    _ => ink
                }
            };
            canvas.DrawPath(path, paint);
        }
    }

    private static byte[] Skia(int size, SKColor paper, Action<SKCanvas> draw)
    {
        using var bmp = new SKBitmap(new SKImageInfo(size, size, SKColorType.Bgra8888, SKAlphaType.Premul));
        using (var canvas = new SKCanvas(bmp)) { canvas.Clear(paper); draw(canvas); }
        return bmp.Bytes;
    }

    private static byte[] Shrink(byte[] image, int size, int block)
    {
        int small = size / block;
        var sums = new int[small * small * 4];
        for (int y = 0; y < size; y++)
            for (int x = 0; x < size; x++)
                for (int c = 0; c < 4; c++) sums[(y / block * small + x / block) * 4 + c] += image[(y * size + x) * 4 + c];
        return Array.ConvertAll(sums, s => (byte)(s / (block * block)));
    }

    private static double Differs(byte[] a, byte[] b, int threshold)
    {
        Require(a.Length == b.Length, "Image sizes differ");
        int count = 0;
        for (int i = 0; i < a.Length; i += 4)
            if (Math.Abs(a[i] - b[i]) > threshold || Math.Abs(a[i + 1] - b[i + 1]) > threshold || Math.Abs(a[i + 2] - b[i + 2]) > threshold) count++;
        return count / (a.Length / 4.0);
    }

    private static bool Close(Color a, Color b) => Math.Abs(a.R - b.R) <= 2 && Math.Abs(a.G - b.G) <= 2 && Math.Abs(a.B - b.B) <= 2;

    private static Bitmap Render(string? id, int size, CatalogIconStyle style, out bool known)
    {
        var bmp = new Bitmap(size, size, PixelFormat.Format32bppArgb);
        using var g = Graphics.FromImage(bmp);
        known = CatalogIconRenderer.Draw(g, id, new(0, 0, size, size), style);
        return bmp;
    }

    private static Bitmap RenderOn(string id, int size, CatalogIconStyle style)
    {
        var bmp = new Bitmap(size, size, PixelFormat.Format32bppArgb);
        using var g = Graphics.FromImage(bmp);
        g.Clear(style.Paper);
        CatalogIconRenderer.Draw(g, id, new(0, 0, size, size), style);
        return bmp;
    }

    private static Color[] Pixels(Bitmap bmp)
    {
        var data = bmp.LockBits(new(0, 0, bmp.Width, bmp.Height), ImageLockMode.ReadOnly, PixelFormat.Format32bppArgb);
        try
        {
            var raw = new int[bmp.Width * bmp.Height];
            Marshal.Copy(data.Scan0, raw, 0, raw.Length);
            return Array.ConvertAll(raw, Color.FromArgb);
        }
        finally { bmp.UnlockBits(data); }
    }

    /// <summary>Writes the visual review sheets and one SVG per icon, both generated from the catalog.</summary>
    public static int WriteReview(string sheets, string svg)
    {
        Directory.CreateDirectory(sheets);
        Directory.CreateDirectory(svg);
        var contrast = new CatalogIconStyle(Color.White, Color.Black, true) { Mono = true };
        foreach (var (name, style) in new[] { ("svetlo", Light), ("tma", Dark), ("kontrast", contrast) })
            foreach (float dpi in new[] { 1f, 1.5f })
                using (var sheet = Sheet(style, dpi))
                    sheet.Save(Path.Combine(sheets, $"ikony-{name}-{dpi * 100:0}.png"), ImageFormat.Png);
        foreach (var icon in IconCatalog.All)
            File.WriteAllText(Path.Combine(svg, icon.Id + ".svg"), Svg(icon), new UTF8Encoding(false));
        return 0;
    }

    private static Bitmap Sheet(CatalogIconStyle style, float dpi)
    {
        const int columns = 12, cellW = 108, cellH = 62;
        int rows = (IconCatalog.All.Count + columns - 1) / columns;
        var bmp = new Bitmap((int)(columns * cellW * dpi), (int)(rows * cellH * dpi), PixelFormat.Format32bppArgb);
        using var g = Graphics.FromImage(bmp);
        g.Clear(style.Paper);
        g.TextRenderingHint = TextRenderingHint.AntiAlias;
        using var font = new Font("Segoe UI", 10 * dpi, GraphicsUnit.Pixel);
        using var brush = new SolidBrush(style.Ink);
        using var format = new StringFormat { Alignment = StringAlignment.Center, Trimming = StringTrimming.EllipsisCharacter, FormatFlags = StringFormatFlags.NoWrap };
        for (int n = 0; n < IconCatalog.All.Count; n++)
        {
            float x = n % columns * cellW * dpi, y = n / columns * cellH * dpi;
            float at = x + 12 * dpi;
            foreach (int size in new[] { 32, 20, 16 })
            {
                // Whole device pixels, as the controls place them.
                float s = MathF.Round(size * dpi);
                CatalogIconRenderer.Draw(g, IconCatalog.All[n].Id, new(MathF.Round(at), MathF.Round(y + 6 * dpi + (32 * dpi - s) / 2), s, s), style);
                at += (size + 8) * dpi;
            }
            g.DrawString(IconCatalog.All[n].Name, font, brush, new RectangleF(x, y + 42 * dpi, cellW * dpi, 16 * dpi), format);
        }
        return bmp;
    }

    private static string Svg(CatalogIcon icon)
    {
        var text = new StringBuilder("<svg xmlns=\"http://www.w3.org/2000/svg\" viewBox=\"0 0 16 16\"><title>")
            .Append(SecurityElement.Escape(icon.Name)).Append("</title>");
        foreach (var layer in icon.Layers)
        {
            var tone = layer.Tone.Kind == CatalogToneKind.Ink ? icon.Accent : layer.Tone;
            string color = tone.Kind switch
            {
                CatalogToneKind.Paper or CatalogToneKind.On => "#FFFFFF",
                CatalogToneKind.Fixed => $"#{tone.Light:X6}",
                _ => "currentColor"
            };
            text.Append("<path d=\"").Append(layer.Data).Append('"');
            if (layer.Filled) text.Append($" fill=\"{color}\"/>");
            else text.Append(CultureInfo.InvariantCulture, $" fill=\"none\" stroke=\"{color}\" stroke-width=\"{1.5f * layer.Weight:0.##}\" stroke-linecap=\"round\" stroke-linejoin=\"round\"/>");
        }
        return text.Append("</svg>\n").ToString();
    }
}
