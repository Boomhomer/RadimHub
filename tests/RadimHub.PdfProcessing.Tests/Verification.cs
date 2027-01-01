using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using ImageMagick;

namespace RadimHub.PdfProcessing.Tests;

/// <summary>Checks over the synthetic fixtures. Each one prints PASS or FAIL; the exit code is the number of failures.</summary>
internal static partial class Verification
{
    private static int _failed;
    private static string? _only;

    public static async Task<int> RunAsync(string? parent)
    {
        string root = PdfBatch.CreateOutputFolder(parent ?? Path.Combine(Path.GetTempPath(), "ScribeTests"), DateTime.Now);
        string Fixture(string name) => Path.Combine(AppContext.BaseDirectory, "Fixtures", name);
        string Folder(string name) => Directory.CreateDirectory(Path.Combine(root, name)).FullName;
        async Task<IReadOnlyList<PdfFileResult>> Run(string folder, params string[] sources) =>
            (await PdfBatch.RunAsync(sources, Folder(folder), new())).Files;
        Task<IReadOnlyList<PdfFileResult>> Convert(string folder, params string[] names) => Run(folder, [.. names.Select(Fixture)]);
        Console.WriteLine($"{RuntimeInformation.OSDescription}, {RuntimeInformation.FrameworkDescription}\n{root}\n");
        string before = Hashes();

        await Check("Štítek: 3 strany, názvy, rozměry, RGB, progresivní JPEG, údaj DPI", async () =>
        {
            PdfFileResult file = (await Convert("stitek", "stitek.pdf")).Single();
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
            string output = (await Run("diakritika", source)).Single().Outputs.Single();
            Require(File.Exists(output) && Path.GetFileName(output) == "Příliš žluťoučký kůň.jpg", output);
        });
        await Check("20 stran A4 a otočení 0/90/180/270", async () =>
        {
            PdfFileResult file = (await Convert("dvacet", "dvacet-stran.pdf")).Single();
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
        await Check("Další typy polí formuláře s akcemi a skripty se vykreslí", async () =>
        {
            using var image = new MagickImage((await Convert("formular-druhy", "formular-druhy.pdf")).Single().Outputs.Single());
            string[] fields = ["zaškrtnutí", "přepínač", "tlačítko", "rozbalovací seznam", "seznam", "více řádků", "heslo", "formát a výpočet"];
            for (int i = 0; i < fields.Length; i++)
                Require(Dark(image, 70, (int)((26 + 40 * i) * 200 / 72d) + 12, 380, 70) > 150, $"chybí hodnota pole {fields[i]}");
        });
        await Check("Vadné soubory: srozumitelná chyba, ostatní se převedou, žádné zbytky", async () =>
        {
            IReadOnlyList<PdfFileResult> files = await Convert("vadne", "poskozeny.pdf", "heslo.pdf", "prazdny.pdf", "neni-pdf.pdf", "nadmerna.pdf", "jen-omezeni.pdf", "stitek_2.pdf");
            foreach (PdfFileResult file in files) Console.WriteLine($"     {Path.GetFileName(file.Source)}: {file.Error ?? "OK"}");
            Require(files.Select(f => f.Code).SequenceEqual([PdfErrorCode.NotPdf, PdfErrorCode.Password, PdfErrorCode.NotPdf, PdfErrorCode.NotPdf, PdfErrorCode.TooLarge, null, null]), "kódy chyb");
            Require(files[5].Outputs.Count == 3 && files[6].Outputs.Count == 1, "platné soubory");
            Require(Directory.GetFiles(Folder("vadne")).Length == 4, "zbylé soubory");
        });
        await Check("Limity: PDF nad 5 000 stran a nad 1 GB se odmítne, ostatní se převedou", async () =>
        {
            string input = Folder("limity-vstup"), pages = Path.Combine(input, "stran-5001.pdf"), size = Path.Combine(input, "velky.pdf");
            WritePdf(pages, 5001, 72);
            string allowed = Path.Combine(input, "stran-5000.pdf");
            WritePdf(allowed, 5000, 72);
            using (var pdf = new PdfDocument(allowed)) Require(pdf.PageCount == PdfLimits.MaxPages, "5 000 stran má projít");
            using (FileStream large = File.Create(size)) large.SetLength(PdfLimits.MaxFileBytes + 1);
            try
            {
                IReadOnlyList<PdfFileResult> files = await Run("limity", pages, size, Fixture("stitek_2.pdf"));
                foreach (PdfFileResult file in files) Console.WriteLine($"     {Path.GetFileName(file.Source)}: {file.Error ?? "OK"}");
                Require(files.Select(f => f.Code).SequenceEqual([PdfErrorCode.TooLarge, PdfErrorCode.TooLarge, null]), "kódy chyb");
                Require(Directory.GetFiles(Folder("limity")).Length == 1, "počet obrázků");
            }
            finally { File.Delete(size); }
        });
        await Check("Zrušení mezi stránkami: hotové zůstane celé, nic rozepsaného, další soubor nezačne", async () =>
        {
            using var source = new CancellationTokenSource();
            var progress = new Recorder(p => { if (p.PagesDone == 3) source.Cancel(); });
            PdfBatchResult result = await PdfBatch.RunAsync([Fixture("dvacet-stran.pdf"), Fixture("stitek.pdf")], Folder("zruseni"), new(), progress, source.Token);
            string[] files = Directory.GetFiles(Folder("zruseni"));
            // The page in progress may still be finished after the cancellation.
            Require(result.Canceled && result.Files.All(f => f.State == PdfFileState.Canceled), "stav");
            Require(files.Length is >= 3 and <= 5 && files.All(f => f.EndsWith(".jpg")), $"{files.Length} souborů");
            Require(files.Order().SequenceEqual(result.Files[0].Outputs.Order()) && result.Files[1].Outputs.Count == 0, "seznam výstupů");
            foreach (string file in files) { using var image = new MagickImage(file); Size(image, 0, 0); }
        });
        await Check("Zrušení před začátkem nevytvoří nic", async () =>
        {
            PdfBatchResult result = await PdfBatch.RunAsync([Fixture("stitek.pdf")], Folder("zruseni-hned"), new(), null, new CancellationToken(true));
            Require(result.Canceled && Directory.GetFiles(Folder("zruseni-hned")).Length == 0, "soubory");
        });
        await Check("Průběh: pořadí hlášení, počty stránek a konečné stavy", async () =>
        {
            var progress = new Recorder(null);
            await PdfBatch.RunAsync([Fixture("stitek.pdf"), Fixture("heslo.pdf"), Fixture("dvacet-stran.pdf")], Folder("prubeh"), new() { Dpi = 72 }, progress);
            PdfBatchProgress[] Of(int index) => [.. progress.Items.Where(p => p.Index == index)];
            Require(Of(0).Select(p => p.PagesDone).SequenceEqual([0, 1, 2, 3, 3]) && Of(0).All(p => p.PageCount == 3), "štítek");
            Require(Of(1) is [{ State: PdfFileState.Failed, PageCount: 0, Error.Length: > 0 }], "heslo");
            Require(Of(2).Select(p => p.PagesDone).SequenceEqual([.. Enumerable.Range(0, 21), 20]), "dvacet stran");
            Require(Of(0)[^1].State == PdfFileState.Completed && Of(2)[^1].State == PdfFileState.Completed, "konečný stav");
            Require(!progress.Overlapped, "souběžná hlášení");
        });
        await Check("Chyby čtení a zápisu: chybějící a zamčený soubor, existující obrázek se nepřepíše", async () =>
        {
            string locked = Path.Combine(Folder("zamek"), "zamceny.pdf");
            File.Copy(Fixture("stitek_2.pdf"), locked);
            File.WriteAllText(Path.Combine(Folder("zapis"), "stitek_2.jpg"), "původní");
            IReadOnlyList<PdfFileResult> files;
            using (new FileStream(locked, FileMode.Open, FileAccess.ReadWrite, FileShare.None))
                files = await Run("zapis", Path.Combine(root, "neni.pdf"), locked, Fixture("stitek.pdf"), Fixture("anotace.pdf"));
            foreach (PdfFileResult file in files) Console.WriteLine($"     {Path.GetFileName(file.Source)}: {file.Error ?? "OK"}");
            Require(files.Select(f => f.Code).SequenceEqual([PdfErrorCode.Read, PdfErrorCode.Read, PdfErrorCode.Write, null]), "kódy chyb");
            Require(File.ReadAllText(Path.Combine(Folder("zapis"), "stitek_2.jpg")) == "původní", "přepsaný soubor");
            Require(Directory.GetFiles(Folder("zapis"), "*.tmp").Length == 0, "zbylé dočasné soubory");
            files = (await PdfBatch.RunAsync([Fixture("anotace.pdf")], Path.Combine(root, "neni-slozka"), new())).Files;
            Require(files[0].Code == PdfErrorCode.Write && files[0].Outputs.Count == 0, "chybějící výstupní složka");
        });
        await Check("Dlouhá cesta nad 260 znaků", async () =>
        {
            string deep = Folder(Path.Combine("dlouha", new string('a', 120), new string('b', 120)));
            string source = Path.Combine(deep, "štítek.pdf");
            File.Copy(Fixture("stitek_2.pdf"), source);
            PdfFileResult file = (await PdfBatch.RunAsync([source], deep, new())).Files.Single();
            Require(source.Length > 260 && file.State == PdfFileState.Completed && File.Exists(file.Outputs[0]), $"{file.Error}");
        });
        await Check("DPI a kvalita: rozměr podle DPI, neplatné hodnoty se odmítnou", async () =>
        {
            PdfFileResult low = (await PdfBatch.RunAsync([Fixture("stitek_2.pdf")], Folder("dpi"), new() { Dpi = 100, Quality = 40 })).Files.Single();
            using var image = new MagickImage(low.Outputs.Single());
            Size(image, 378, 756); Require(image.Quality == 40, $"kvalita {image.Quality}");
            foreach (PdfConversionOptions bad in new PdfConversionOptions[] { new() { Dpi = 35 }, new() { Dpi = 1201 }, new() { Quality = 0 }, new() { Quality = 101 } })
            {
                bool refused = false;
                try { await PdfBatch.RunAsync([], root, bad); } catch (ArgumentOutOfRangeException) { refused = true; }
                Require(refused, bad.ToString());
            }
        });
        await Check("Dávka 100 štítků (300 stran)", async () =>
        {
            var watch = Stopwatch.StartNew();
            IReadOnlyList<PdfFileResult> files = await Run("davka", [.. Enumerable.Repeat(Fixture("stitek.pdf"), 100)]);
            using Process process = Process.GetCurrentProcess();
            Console.WriteLine($"     {watch.Elapsed.TotalSeconds:0.0} s, {watch.Elapsed.TotalMilliseconds / 300:0} ms na stránku, špička paměti {process.PeakWorkingSet64 / 1048576} MiB");
            Require(files.Sum(f => f.Outputs.Count) == 300 && Directory.GetFiles(Folder("davka")).Length == 300, "počet obrázků");
        });
        // After the batch, whose peak memory would otherwise include the largest page.
        await Check("Největší povolená stránka projde, o pár pixelů větší se odmítne", async () =>
        {
            string input = Folder("stranka-vstup"), largest = Path.Combine(input, "nejvetsi.pdf"), over = Path.Combine(input, "pres-limit.pdf");
            WritePdf(largest, 1, 4815); // 13 375 px at 200 DPI, a bitmap of 512 MiB
            WritePdf(over, 1, 4818);
            var watch = Stopwatch.StartNew();
            IReadOnlyList<PdfFileResult> files = await Run("stranka", largest, over);
            using Process process = Process.GetCurrentProcess();
            Console.WriteLine($"     {watch.Elapsed.TotalSeconds:0.0} s, špička paměti {process.PeakWorkingSet64 / 1048576} MiB; {files[1].Error}");
            Require(files[0].State == PdfFileState.Completed && files[1].Code == PdfErrorCode.TooLarge, $"{files[0].Error} {files[1].Error}");
        });
        await Check("Nedostatek paměti ukončí jen svůj soubor", async () =>
        {
            string input = Folder("pamet-vstup");
            WritePdf(Path.Combine(input, "a-velka.pdf"), 1, 3600); // a bitmap of about 286 MiB
            File.Copy(Fixture("stitek_2.pdf"), Path.Combine(input, "b-stitek.pdf"));
            var start = new ProcessStartInfo(Environment.ProcessPath!, ["convert", Folder("pamet"), input]) { RedirectStandardOutput = true, StandardOutputEncoding = System.Text.Encoding.UTF8 };
            start.Environment["DOTNET_GCHeapHardLimit"] = "0x8000000"; // 128 MiB of managed memory
            using Process child = Process.Start(start)!;
            string output = await child.StandardOutput.ReadToEndAsync();
            await child.WaitForExitAsync();
            Console.WriteLine("     " + output.Split('\n')[0].Trim());
            Require(child.ExitCode == 1 && output.Contains("CHYBA a-velka.pdf") && output.Contains("nestačí paměť") && output.Contains("OK    b-stitek.pdf"), output);
        });
        await ModesAsync(root);
        await EditAndToolsAsync(root);
        await Check("Zdrojové soubory se nezměnily", () => { Require(before == Hashes(), "SHA-256"); return Task.CompletedTask; });
        Console.WriteLine(_failed == 0 ? "\nVŠE PASS" : $"\nFAIL: {_failed}");
        return _failed;
    }

    /// <summary>Randomly damaged copies. A crash of the native library ends the process, which the caller sees in the exit code.</summary>
    public static int Fuzz(string path, int seed, int count)
    {
        byte[] original = File.ReadAllBytes(path);
        string temp = Path.Combine(Path.GetTempPath(), $"scribe-fuzz-{Environment.ProcessId}.pdf"), joined = temp + "-slozka";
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
                    using var pdf = new PdfDocument(temp);
                    for (int page = 0; page < Math.Min(pdf.PageCount, 5); page++)
                    {
                        pdf.RenderBmp(page, 72);
                        using var images = pdf.OpenImages(page);
                        for (int n = 0; n < Math.Min(images.Count, 20); n++) images.Read(n);
                    }
                    opened++;
                }
                catch (PdfException) { refused++; }
                Directory.CreateDirectory(joined);
                PdfComposition.RunAsync([temp], joined, new()).GetAwaiter().GetResult();
                Directory.Delete(joined, true);
            }
        }
        finally { File.Delete(temp); }
        Console.WriteLine($"{Path.GetFileName(path)}: {count} kopií od {seed}, vykresleno {opened}, odmítnuto {refused}, bez pádu");
        return 0;
    }

    private static async Task Check(string name, Func<Task> body)
    {
        if (_only is not null && !name.Contains(_only, StringComparison.OrdinalIgnoreCase)) return;
        try { await body(); Console.WriteLine($"PASS {name}"); }
        catch (Exception e) { _failed++; Console.WriteLine($"FAIL {name}: {e.Message}"); }
    }

    /// <summary>Blank square pages of the given size in points; the page count is only declared, which is what PDFium reads.</summary>
    private static void WritePdf(string path, int pages, int points) => File.WriteAllText(path,
        $"%PDF-1.4\n1 0 obj<</Type/Catalog/Pages 2 0 R>>endobj\n2 0 obj<</Type/Pages/Count {pages}/Kids[3 0 R]>>endobj\n" +
        $"3 0 obj<</Type/Page/Parent 2 0 R/MediaBox[0 0 {points} {points}]>>endobj\ntrailer<</Root 1 0 R/Size 4>>\n%%EOF\n");

    private sealed class Recorder(Action<PdfBatchProgress>? action) : IProgress<PdfBatchProgress>
    {
        private int _inside;
        public readonly List<PdfBatchProgress> Items = [];
        public bool Overlapped;
        public void Report(PdfBatchProgress value)
        {
            if (Interlocked.Increment(ref _inside) != 1) Overlapped = true;
            Items.Add(value); action?.Invoke(value);
            Interlocked.Decrement(ref _inside);
        }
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
