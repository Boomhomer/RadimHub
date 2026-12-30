using System.ComponentModel;
using System.Drawing.Imaging;
using System.Drawing.Printing;
using SkiaSharp;

namespace RadimHub.Mastermind;

/// <summary>Papír nabízený tiskárnou, v setinách palce a na výšku.</summary>
internal sealed record PrintPaper(string Name, float Width, float Height, PaperSize? Size = null);

/// <summary>Tiskárna a okraje, kam nedosáhne (vlevo, nahoře, vpravo, dole na výšku, v setinách palce).</summary>
internal sealed record PrintTarget(string Name, PrintPaper[] Papers, int DefaultPaper, Func<PrintPaper, (float Left, float Top, float Right, float Bottom)> Unreachable);

/// <summary>
/// Rozdělení mapy na strany. Náhled i tisk vycházejí ze stejných výřezů. Jednotka mapy je při 100 % 1/96 palce.
/// </summary>
internal sealed record PrintLayout(SizeF Paper, RectangleF Area, float Scale, int Columns, int Rows, SKRect[] Pages)
{
    internal const int MaxPages = 64;
    internal const float Hundredths = 100f / 96f;
    private const float Border = 16f;

    /// <param name="percent">Pevné měřítko, nebo null pro celou mapu na jedné straně.</param>
    public static PrintLayout Create(Map map, Geometry scene, PrintPaper paper, bool landscape, float marginMm, int? percent,
        (float Left, float Top, float Right, float Bottom) unreachable = default)
    {
        var size = landscape ? new SizeF(paper.Height, paper.Width) : new SizeF(paper.Width, paper.Height);
        float margin = marginMm / 25.4f * 100f;
        // Otočení na šířku záleží na ovladači, proto se bere větší z protějších okrajů.
        float sides = Math.Max(unreachable.Left, unreachable.Right), ends = Math.Max(unreachable.Top, unreachable.Bottom);
        float x = Math.Max(margin, landscape ? ends : sides), y = Math.Max(margin, landscape ? sides : ends);
        var area = new RectangleF(x, y, size.Width - 2 * x, size.Height - 2 * y);
        if (area.Width < 50 || area.Height < 50) throw new InvalidDataException("Okraje nenechávají na papíru místo pro mapu. Zmenšete je.");

        var bounds = SKRect.Inflate(scene.Bounds, Border, Border);
        float scale = percent is int fixedScale ? fixedScale / 100f
            : Math.Min(2f, Math.Min(area.Width / (bounds.Width * Hundredths), area.Height / (bounds.Height * Hundredths)));
        float width = area.Width / Hundredths / scale, height = area.Height / Hundredths / scale;
        int columns = percent == null ? 1 : Count(bounds.Width / width), rows = percent == null ? 1 : Count(bounds.Height / height);
        if ((long)columns * rows > MaxPages)
            throw new InvalidDataException($"Mapa by v tomto měřítku zabrala {(long)columns * rows} stran, nejvíc může mít {MaxPages}. Zvolte menší měřítko nebo větší papír.");
        float left = bounds.MidX - columns * width / 2f, top = bounds.MidY - rows * height / 2f;
        var pages = new List<SKRect>();
        for (int row = 0; row < rows; row++)
            for (int column = 0; column < columns; column++)
            {
                var page = SKRect.Create(left + column * width, top + row * height, width, height);
                if (columns * rows == 1 || !Empty(map, scene, page)) pages.Add(page);
            }
        return new(size, area, scale, columns, rows, [.. pages]);

        // Zaokrouhlení nesmí přidat stranu kvůli zlomku bodu.
        static int Count(float share) => (int)Math.Min(int.MaxValue / 2, Math.Max(1, MathF.Ceiling(share - .002f)));
    }

    /// <summary>Pozice strany v mřížce, aby šly listy složit.</summary>
    public (int Column, int Row) PlaceOf(int page)
    {
        float left = Pages.Min(p => p.Left), top = Pages.Min(p => p.Top);
        return ((int)MathF.Round((Pages[page].Left - left) / Pages[page].Width) + 1, (int)MathF.Round((Pages[page].Top - top) / Pages[page].Height) + 1);
    }

    private static bool Empty(Map map, Geometry scene, SKRect page)
    {
        const int size = 400;
        float scale = size / Math.Max(page.Width, page.Height);
        using var bitmap = new SKBitmap(new SKImageInfo(Math.Max(1, (int)(page.Width * scale)), Math.Max(1, (int)(page.Height * scale)), SKColorType.Bgra8888, SKAlphaType.Premul));
        using (var canvas = new SKCanvas(bitmap)) Draw(canvas, map, scene, page, scale);
        var pixels = System.Runtime.InteropServices.MemoryMarshal.Cast<byte, uint>(bitmap.GetPixelSpan());
        uint background = 0xff000000 | (uint)map.Background;
        return pixels.IndexOfAnyExcept(background) < 0;
    }

    private static void Draw(SKCanvas canvas, Map map, Geometry scene, SKRect page, float scale)
    {
        canvas.Scale(scale);
        canvas.Translate(-page.Left, -page.Top);
        Renderer.Draw(canvas, map, scene, [], scale);
    }

    /// <summary>Vykreslí tisknutelnou plochu jedné strany.</summary>
    public Bitmap Render(Map map, Geometry scene, int page, Size size)
    {
        var bitmap = new Bitmap(size.Width, size.Height, PixelFormat.Format32bppPArgb);
        var data = bitmap.LockBits(new(Point.Empty, size), ImageLockMode.WriteOnly, bitmap.PixelFormat);
        try
        {
            using var surface = SKSurface.Create(new SKImageInfo(size.Width, size.Height, SKColorType.Bgra8888, SKAlphaType.Premul), data.Scan0, data.Stride)
                ?? throw new InvalidDataException("Stranu se nepodařilo vykreslit.");
            Draw(surface.Canvas, map, scene, Pages[page], size.Width / Pages[page].Width);
            surface.Canvas.Flush();
        }
        finally { bitmap.UnlockBits(data); }
        return bitmap;
    }

    /// <summary>Nakreslí stranu na papír. Počátek plochy je v bodě papíru <paramref name="origin"/> (setiny palce).</summary>
    public void Print(Graphics g, Map map, Geometry scene, int page, PointF origin, float dpi)
    {
        // Velký papír by v plném rozlišení zabral stovky MB, strana má proto nejvíc 40 milionů bodů.
        dpi = Math.Min(Math.Clamp(dpi, 96, 300), MathF.Sqrt(40e6f / (Area.Width * Area.Height)) * 100);
        using var bitmap = Render(map, scene, page, new((int)MathF.Round(Area.Width / 100 * dpi), (int)MathF.Round(Area.Height / 100 * dpi)));
        g.PageUnit = GraphicsUnit.Display;
        g.InterpolationMode = System.Drawing.Drawing2D.InterpolationMode.HighQualityBicubic;
        g.PixelOffsetMode = System.Drawing.Drawing2D.PixelOffsetMode.Half;
        g.DrawImage(bitmap, new RectangleF(Area.X - origin.X, Area.Y - origin.Y, Area.Width, Area.Height));
    }
}

/// <summary>Cesta k tiskárně ve Windows.</summary>
internal static class PrintJob
{
    public static string[] Printers()
    {
        try
        {
            string standard = new PrinterSettings().PrinterName;
            return [.. PrinterSettings.InstalledPrinters.Cast<string>().OrderBy(p => p == standard ? 0 : 1).ThenBy(p => p, StringComparer.CurrentCultureIgnoreCase)];
        }
        catch (Win32Exception) { throw new InvalidDataException("Windows teď neposkytují seznam tiskáren. Zkontrolujte službu Zařazování tisku."); }
    }

    public static PrintTarget Target(string printer) => Guarded(printer, () =>
    {
        var settings = new PrinterSettings { PrinterName = printer };
        if (!settings.IsValid) throw new InvalidPrinterException(settings);
        var papers = settings.PaperSizes.Cast<PaperSize>().Where(p => p.Width >= 200 && p.Height >= 200)
            .Select(p => new PrintPaper(p.PaperName, p.Width, p.Height, p)).ToArray();
        if (papers.Length == 0) throw new InvalidDataException($"Tiskárna „{printer}“ nenabízí žádný použitelný papír.");
        int preferred = Array.FindIndex(papers, p => p.Size!.Kind == PaperKind.A4);
        return new PrintTarget(printer, papers, Math.Max(0, preferred), paper => Guarded(printer, () =>
        {
            var area = new PageSettings(settings) { PaperSize = paper.Size!, Landscape = false }.PrintableArea;
            return (Math.Max(0, area.Left), Math.Max(0, area.Top), Math.Max(0, paper.Width - area.Right), Math.Max(0, paper.Height - area.Bottom));
        }));
    });

    /// <summary>Odešle strany do fronty tiskárny. Vrací false, když tisk uživatel nebo ovladač zrušil.</summary>
    public static bool Send(PrintTarget target, PrintPaper paper, bool landscape, PrintLayout layout, Map map, Geometry scene, int from, int to, string name) =>
        Guarded(target.Name, () =>
        {
            using var document = new PrintDocument { DocumentName = name, PrintController = new StandardPrintController(), OriginAtMargins = false };
            document.PrinterSettings.PrinterName = target.Name;
            document.DefaultPageSettings = new PageSettings(document.PrinterSettings) { PaperSize = paper.Size!, Landscape = landscape, Margins = new(0, 0, 0, 0) };
            int page = from;
            bool cancelled = false;
            document.PrintPage += (_, e) =>
            {
                // Plocha tiskárny začíná v prvním bodě, kam dosáhne, výřezy se počítají od kraje papíru.
                layout.Print(e.Graphics!, map, scene, page, new(e.PageSettings.HardMarginX, e.PageSettings.HardMarginY), e.Graphics!.DpiX);
                e.HasMorePages = ++page <= to;
            };
            document.EndPrint += (_, e) => cancelled = e.Cancel;
            document.Print();
            return !cancelled && page > to;
        });

    private static T Guarded<T>(string printer, Func<T> work)
    {
        try { return work(); }
        catch (InvalidPrinterException) { throw new InvalidDataException($"Tiskárna „{printer}“ není dostupná. Zkontrolujte ji ve Windows."); }
        catch (Win32Exception e) { throw new InvalidDataException($"Tiskárna „{printer}“ tisk odmítla: {e.Message.TrimEnd('.')}."); }
    }
}
