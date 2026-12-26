using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using ImageMagick;

namespace RadimHub.PdfEngine.Probe;

/// <summary>Checks over the synthetic fixtures. Each one prints PASS or FAIL; the exit code is the number of failures.</summary>
internal static class Verification
{
    private static int _failed;

    public static async Task<int> RunAsync(string? parent)
    {
        string root = Batch.NewFolder(parent ?? Path.Combine(Path.GetTempPath(), "ScribePdfA"), DateTime.Now);
        string Fixture(string name) => Path.Combine(AppContext.BaseDirectory, "Fixtures", name);
        string Folder(string name) => Directory.CreateDirectory(Path.Combine(root, name)).FullName;
        Task<List<BatchFile>> Convert(string folder, params string[] names) => Batch.RunAsync(names.Select(Fixture), Folder(folder), 200, 90);
        Console.WriteLine($"{RuntimeInformation.OSDescription}, {RuntimeInformation.FrameworkDescription}\n{root}\n");
        string before = Hashes();

        await Check("Štítek: 3 strany, názvy, rozměry, RGB, progresivní JPEG, údaj DPI", async () =>
        {
            BatchFile file = (await Convert("stitek", "stitek.pdf")).Single();
            Require(file.Outputs.Select(Path.GetFileName).SequenceEqual(["stitek.jpg", "stitek_2.jpg", "stitek_3.jpg"]), string.Join(", ", file.Outputs));
            foreach (string output in file.Outputs)
            {
                using var image = new MagickImage(output);
                Size(image, 756, 1512);
                Require(image.ColorSpace == ColorSpace.sRGB && image.Format is MagickFormat.Jpeg or MagickFormat.Jpg, $"{image.ColorSpace} {image.Format}");
                Require(image.Quality == 90, $"kvalita {image.Quality}");
                Require(image.Interlace is Interlace.Jpeg or Interlace.Plane or Interlace.Line, $"prokládání {image.Interlace}");
                Near(image, 300, 80, 0, 0x33, 0x99);
                Near(image, 200, 300, 0, 0xA6, 0x51);
                Console.WriteLine($"     {Path.GetFileName(output)}: hustota {image.Density.ChangeUnits(DensityUnit.PixelsPerInch).X:0.0} DPI, {new FileInfo(output).Length / 1024} KiB");
                // The JPEG writer stores whole dots per centimetre: 78, which readers show as 198 DPI.
                double dpi = image.Density.ChangeUnits(DensityUnit.PixelsPerInch).X;
                Require(Math.Abs(dpi - 200) < 3, $"hustota {dpi:0.0} DPI");
            }
        });
        await Check("Kolize názvů: stitek + stitek_2 + stejný název znovu, nic se nepřepíše", async () =>
        {
            string[] names = (await Convert("kolize", "stitek.pdf", "stitek_2.pdf", "stitek_2.pdf")).SelectMany(f => f.Outputs).Select(o => Path.GetFileName(o)!).ToArray();
            Require(names.SequenceEqual(["stitek.jpg", "stitek_2.jpg", "stitek_3.jpg", "stitek_2 (2).jpg", "stitek_2 (3).jpg"]), string.Join(", ", names));
            Require(Directory.GetFiles(Folder("kolize")).Length == 5, "počet souborů");
        });
        await Check("Diakritika v názvu", async () =>
        {
            string source = Path.Combine(Folder("zdroj"), "Příliš žluťoučký kůň.pdf");
            File.Copy(Fixture("stitek_2.pdf"), source);
            string output = (await Batch.RunAsync([source], Folder("diakritika"), 200, 90)).Single().Outputs.Single();
            Require(File.Exists(output) && Path.GetFileName(output) == "Příliš žluťoučký kůň.jpg", output);
        });
        await Check("20 stran A4 a otočení 0/90/180/270", async () =>
        {
            BatchFile file = (await Convert("dvacet", "dvacet-stran.pdf")).Single();
            Require(file.Outputs.Count == 20, $"{file.Outputs.Count} stran");
            (int X, int Y)[] corners = [(50, 50), (-50, 50), (-50, -50), (50, -50)];
            for (int i = 0; i < 20; i++)
            {
                using var image = new MagickImage(file.Outputs[i]);
                if (i % 2 == 0) Size(image, 1654, 2339); else Size(image, 2339, 1654);
                for (int c = 0; c < 4; c++)
                {
                    int x = corners[c].X < 0 ? (int)image.Width + corners[c].X : corners[c].X, y = corners[c].Y < 0 ? (int)image.Height + corners[c].Y : corners[c].Y;
                    if (c == i % 4) Near(image, x, y, 255, 0, 0); else Near(image, x, y, 255, 255, 255);
                }
            }
        });
        await Check("CMYK a průhlednost na bílém podkladu", async () =>
        {
            using var image = new MagickImage((await Convert("cmyk", "cmyk-pruhlednost.pdf")).Single().Outputs.Single());
            Console.WriteLine($"     CMYK jako RGB: C {Text(image, 98, 98)}, M {Text(image, 98, 295)}, Y {Text(image, 98, 492)}, K {Text(image, 98, 690)}");
            Near(image, 590, 300, 0, 128, 0); Near(image, 590, 490, 128, 255, 128); Near(image, 300, 300, 255, 255, 255);
            (byte r, byte g, byte b) = Pixel(image, 98, 98); Require(r < 90 && g > 120 && b > 180, "azurová");
            (r, g, b) = Pixel(image, 98, 295); Require(r > 180 && g < 90, "purpurová");
        });
        await Check("Anotace se vykreslí", async () =>
        {
            using var image = new MagickImage((await Convert("anotace", "anotace.pdf")).Single().Outputs.Single());
            Near(image, 278, 278, 255, 0, 255);
        });
        await Check("Vyplněná pole formuláře se vykreslí, i bez uložené podoby", async () =>
        {
            using var image = new MagickImage((await Convert("formular", "formular.pdf")).Single().Outputs.Single());
            int upper = Dark(image, 60, 120, 430, 90), lower = Dark(image, 60, 315, 430, 90);
            Console.WriteLine($"     tmavé pixely: s podobou {upper}, bez podoby {lower}");
            Require(upper > 500 && lower > 500, "hodnota pole chybí");
        });
        await Check("Vadné soubory: srozumitelná chyba, ostatní se převedou, žádné zbytky", async () =>
        {
            List<BatchFile> files = await Convert("vadne", "poskozeny.pdf", "heslo.pdf", "prazdny.pdf", "neni-pdf.pdf", "nadmerna.pdf", "jen-omezeni.pdf", "stitek_2.pdf");
            foreach (BatchFile file in files) Console.WriteLine($"     {Path.GetFileName(file.Source)}: {file.Error ?? "OK"}");
            Require(files.Select(f => f.Code).SequenceEqual([PdfErrorCode.NotPdf, PdfErrorCode.Password, PdfErrorCode.NotPdf, PdfErrorCode.NotPdf, PdfErrorCode.TooLarge, null, null]), "kódy chyb");
            Require(files[5].Outputs.Count == 3 && files[6].Outputs.Count == 1, "platné soubory");
            Require(Directory.GetFiles(Folder("vadne")).Length == 4, "zbylé soubory");
        });
        await Check("Limity: PDF nad 5 000 stran a nad 1 GB se odmítne, ostatní se převedou", async () =>
        {
            string input = Folder("limity-vstup"), pages = Path.Combine(input, "stran-5001.pdf"), size = Path.Combine(input, "velky.pdf");
            File.WriteAllText(pages, "%PDF-1.4\n1 0 obj<</Type/Catalog/Pages 2 0 R>>endobj\n2 0 obj<</Type/Pages/Count 5001/Kids[3 0 R]>>endobj\n" +
                "3 0 obj<</Type/Page/Parent 2 0 R/MediaBox[0 0 72 72]>>endobj\ntrailer<</Root 1 0 R/Size 4>>\n%%EOF\n");
            using (FileStream large = File.Create(size)) large.SetLength(PdfFile.MaxFileBytes + 1);
            try
            {
                List<BatchFile> files = await Batch.RunAsync([pages, size, Fixture("stitek_2.pdf")], Folder("limity"), 200, 90);
                foreach (BatchFile file in files) Console.WriteLine($"     {Path.GetFileName(file.Source)}: {file.Error ?? "OK"}");
                Require(files.Select(f => f.Code).SequenceEqual([PdfErrorCode.TooLarge, PdfErrorCode.TooLarge, null]), "kódy chyb");
                Require(Directory.GetFiles(Folder("limity")).Length == 1, "počet obrázků");
            }
            finally { File.Delete(size); }
        });
        await Check("Zrušení mezi stránkami: hotové zůstane celé, nic rozepsaného", async () =>
        {
            using var source = new CancellationTokenSource();
            int done = 0;
            bool canceled = false;
            try { await Batch.RunAsync([Fixture("dvacet-stran.pdf")], Folder("zruseni"), 200, 90, source.Token, _ => { if (++done == 3) source.Cancel(); }); }
            catch (OperationCanceledException) { canceled = true; }
            string[] files = Directory.GetFiles(Folder("zruseni"));
            Require(canceled && files.Length == 3 && files.All(f => f.EndsWith(".jpg")), $"{canceled}, {files.Length} souborů");
            foreach (string file in files) { using var image = new MagickImage(file); Size(image, 0, 0); }
        });
        await Check("Dávka 100 štítků (300 stran)", async () =>
        {
            var watch = Stopwatch.StartNew();
            List<BatchFile> files = await Batch.RunAsync(Enumerable.Repeat(Fixture("stitek.pdf"), 100), Folder("davka"), 200, 90);
            using Process process = Process.GetCurrentProcess();
            Console.WriteLine($"     {watch.Elapsed.TotalSeconds:0.0} s, {watch.Elapsed.TotalMilliseconds / 300:0} ms na stránku, špička paměti {process.PeakWorkingSet64 / 1048576} MiB");
            Require(files.Sum(f => f.Outputs.Count) == 300 && Directory.GetFiles(Folder("davka")).Length == 300, "počet obrázků");
        });
        await Check("Zdrojové soubory se nezměnily", () => { Require(before == Hashes(), "SHA-256"); return Task.CompletedTask; });
        Console.WriteLine(_failed == 0 ? "\nVŠE PASS" : $"\nFAIL: {_failed}");
        return _failed;
    }

    /// <summary>Randomly damaged copies. A crash of the native library ends the process, which the caller sees in the exit code.</summary>
    public static int Fuzz(string path, int seed, int count)
    {
        byte[] original = File.ReadAllBytes(path);
        string temp = Path.Combine(Path.GetTempPath(), $"scribe-fuzz-{Environment.ProcessId}.pdf");
        int opened = 0, refused = 0;
        try
        {
            for (int i = seed; i < seed + count; i++)
            {
                var random = new Random(i);
                byte[] copy = (byte[])original.Clone();
                for (int n = random.Next(1, 40); n > 0; n--) copy[random.Next(copy.Length)] = (byte)random.Next(256);
                if (random.Next(4) == 0) copy = copy[..random.Next(1, copy.Length)];
                File.WriteAllBytes(temp, copy);
                try
                {
                    using var pdf = new PdfFile(temp);
                    for (int page = 0; page < Math.Min(pdf.PageCount, 5); page++) pdf.RenderBmp(page, 72);
                    opened++;
                }
                catch (PdfException) { refused++; }
            }
        }
        finally { File.Delete(temp); }
        Console.WriteLine($"{Path.GetFileName(path)}: {count} kopií od {seed}, vykresleno {opened}, odmítnuto {refused}, bez pádu");
        return 0;
    }

    private static async Task Check(string name, Func<Task> body)
    {
        try { await body(); Console.WriteLine($"PASS {name}"); }
        catch (Exception e) { _failed++; Console.WriteLine($"FAIL {name}: {e.Message}"); }
    }

    private static void Require(bool condition, string message) { if (!condition) throw new InvalidOperationException(message); }
    private static void Size(MagickImage image, int width, int height) =>
        Require(width == 0 || Math.Abs((int)image.Width - width) <= 1 && Math.Abs((int)image.Height - height) <= 1, $"rozměr {image.Width} × {image.Height}, čekáno {width} × {height}");
    private static (byte R, byte G, byte B) Pixel(MagickImage image, int x, int y)
    {
        using IPixelCollection<byte> pixels = image.GetPixels();
        IMagickColor<byte> color = pixels.GetPixel(x, y).ToColor()!;
        return (color.R, color.G, color.B);
    }
    private static string Text(MagickImage image, int x, int y) { var (r, g, b) = Pixel(image, x, y); return $"{r}/{g}/{b}"; }
    private static void Near(MagickImage image, int x, int y, int red, int green, int blue)
    {
        var (r, g, b) = Pixel(image, x, y);
        Require(Math.Abs(r - red) <= 6 && Math.Abs(g - green) <= 6 && Math.Abs(b - blue) <= 6, $"barva v [{x}, {y}] je {r}/{g}/{b}, čekáno {red}/{green}/{blue}");
    }
    private static int Dark(MagickImage image, int left, int top, int width, int height)
    {
        using IPixelCollection<byte> pixels = image.GetPixels();
        int count = 0;
        for (int y = top; y < top + height; y++) for (int x = left; x < left + width; x++) if (pixels.GetPixel(x, y).GetChannel(0) < 100) count++;
        return count;
    }
    private static string Hashes() => string.Concat(Directory.GetFiles(Path.Combine(AppContext.BaseDirectory, "Fixtures")).Order(StringComparer.Ordinal)
        .Select(f => System.Convert.ToHexString(SHA256.HashData(File.ReadAllBytes(f)))));
}
