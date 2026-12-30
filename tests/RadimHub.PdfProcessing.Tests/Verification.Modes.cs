using System.Diagnostics;
using ImageMagick;
using ImageMagick.Drawing;

namespace RadimHub.PdfProcessing.Tests;

/// <summary>Scribe 0.2.0: PNG and page ranges, joining to PDF, stored images. Inputs that are not fixtures are drawn here.</summary>
internal static partial class Verification
{
    public static async Task<int> RunModesAsync(string? parent, string? only)
    {
        _only = only;
        string root = PdfBatch.CreateOutputFolder(parent ?? Path.Combine(Path.GetTempPath(), "ScribeTests"), DateTime.Now);
        await ModesAsync(root);
        Console.WriteLine(_failed == 0 ? "\nVŠE PASS" : $"\nFAIL: {_failed}");
        return _failed;
    }

    private static async Task ModesAsync(string root)
    {
        string Fixture(string name) => Path.Combine(AppContext.BaseDirectory, "Fixtures", name);
        string Folder(string name) => Directory.CreateDirectory(Path.Combine(root, name)).FullName;
        string input = Folder("obrazky-vstup");
        string In(string name) => Path.Combine(input, name);
        async Task<PdfBatchResult> Compose(string folder, PdfCompositionOptions options, params string[] sources) => await PdfComposition.RunAsync(sources, Folder(folder), options);
        async Task<List<MagickImage>> Render(string pdf, string folder, int dpi = 72)
        {
            var result = (await PdfBatch.RunAsync([pdf], Folder(folder), new() { Dpi = dpi, Format = PdfImageFormat.Png })).Files.Single();
            Require(result.State == PdfFileState.Completed, result.Error ?? "");
            return [.. result.Outputs.Select(o => new MagickImage(o))];
        }

        await Check("Rozsah stránek: zápis, neplatné hodnoty a výběr", () =>
        {
            foreach (var (text, normal, pages) in new[] { ("1", "1", "1"), (" 1-3 ,7", "1-3, 7", "1 2 3 7"), ("9-", "9-", "9 10"), ("3;2-3", "3, 2-3", "2 3"), ("8–20", "8-20", "8 9 10"), ("11", "11", "") })
            {
                Require(PageRange.TryParse(text, out var range) && range.ToString() == normal && string.Join(" ", range.Select(10)) == pages, $"„{text}“ je {range} a {string.Join(" ", range?.Select(10) ?? [])}");
                Require(PageRange.TryParse(normal, out var again) && again.ToString() == normal, "nový zápis " + normal);
            }
            foreach (string? bad in new[] { null, "", " ", "0", "3-1", "a", "1,,2", "-3", "1-2-3", "5001", "+1", "1.5" }) Require(!PageRange.TryParse(bad, out _), $"přijato „{bad}“");
            return Task.CompletedTask;
        });
        await Check("Převod vybraných stránek, názvy podle čísla stránky", async () =>
        {
            Require(PageRange.TryParse("1, 3, 19-", out var range), "rozsah");
            var files = (await PdfBatch.RunAsync([Fixture("dvacet-stran.pdf"), Fixture("stitek.pdf")], Folder("rozsah"), new() { Dpi = 72, Pages = range })).Files;
            Require(files.SelectMany(f => f.Outputs).Select(Path.GetFileName).SequenceEqual(["dvacet-stran.jpg", "dvacet-stran_3.jpg", "dvacet-stran_19.jpg", "dvacet-stran_20.jpg", "stitek.jpg", "stitek_3.jpg"]), "názvy");
            using (var third = new MagickImage(files[0].Outputs[1])) { Size(third, 595, 842); Near(third, 595 - 20, 842 - 20, 255, 0, 0); }
            PageRange.TryParse("4-", out range);
            files = (await PdfBatch.RunAsync([Fixture("stitek.pdf"), Fixture("dvacet-stran.pdf")], Folder("rozsah-mimo"), new() { Dpi = 36, Pages = range })).Files;
            Require(files[0] is { Code: PdfErrorCode.Page } && files[0].Error!.Contains("4-") && files[1].Outputs.Count == 17, files[0].Error ?? "bez chyby");
        });
        await Check("PNG: bezztrátově, stejné rozměry jako JPEG", async () =>
        {
            using var image = (await Render(Fixture("stitek_2.pdf"), "png", 200)).Single();
            Require(image.Format == MagickFormat.Png || image.Format == MagickFormat.Png24, image.Format.ToString());
            Size(image, 756, 1512);
            var (r, g, b) = Pixel(image, 300, 80);
            Require((r, g, b) == (0, 0x33, 0x99), $"barva {r}/{g}/{b}");
        });

        DrawInputs(input);
        PdfCompositionOptions natural = new() { PageSize = PdfPageSize.ByImage };
        await Check("Obrázky do PDF: JPEG beze změny bajtů, otočení podle EXIF ve všech 8 polohách", async () =>
        {
            string[] photos = [.. Enumerable.Range(1, 8).Select(n => In($"exif-{n}.jpg"))];
            var result = await Compose("exif", natural, photos);
            Require(result.Files.All(f => f.State == PdfFileState.Completed && f.Outputs.Count == 1), result.Files[0].Error ?? "stav");
            string pdf = result.Files[0].Outputs[0];
            Require(Path.GetFileName(pdf) == "exif-1.pdf" && Directory.GetFiles(Folder("exif")).Length == 1, pdf);
            var pages = await Render(pdf, "exif-strany", 150);
            for (int i = 0; i < 8; i++) using (pages[i]) { Size(pages[i], 300, 200); Corners(pages[i], $"poloha {i + 1}"); }
            var stored = (await PdfExtraction.RunAsync([pdf], Folder("exif-zpet"), new())).Files.Single().Outputs;
            Require(stored.Count == 8 && stored.Zip(photos).All(p => File.ReadAllBytes(p.First).SequenceEqual(File.ReadAllBytes(p.Second))), "bajty JPEG se změnily");
        });
        await Check("Obrázky do PDF: PNG, paleta, šedá, průhlednost, BMP, WebP, TIFF, GIF a cizí barevný profil", async () =>
        {
            string[] files = ["barva.png", "paleta.png", "seda.png", "seda.jpg", "barva.bmp", "barva.webp", "barva.tif", "dve-strany.tif", "animace.gif", "p3.jpg"];
            var result = await Compose("druhy", natural, [.. files.Select(In), In("pruhledny.png")]);
            foreach (var file in result.Files) if (file.Error is not null || file.Note is not null) Console.WriteLine($"     {Path.GetFileName(file.Source)}: {file.Error ?? file.Note}");
            Require(result.Files.All(f => f.State == PdfFileState.Completed), "stav");
            var pages = await Render(result.Files[0].Outputs[0], "druhy-strany", 150);
            for (int i = 0; i < files.Length; i++)
                using (pages[i])
                {
                    Size(pages[i], 300, 200);
                    if (files[i].StartsWith("seda")) { var (r, g, b) = Pixel(pages[i], 20, 20); Require(r == g && g == b && r is > 100 and < 160, $"{files[i]} {r}/{g}/{b}"); }
                    else Corners(pages[i], files[i], files[i] == "p3.jpg" ? 60 : 12);
                }
            using (pages[^1]) { Near(pages[^1], 20, 20, 255, 255, 255); Near(pages[^1], 280, 180, 0, 0, 255); Near(pages[^1], 280, 20, 127, 127, 255); }
            Require(result.Files[7].Note!.Contains("první") && result.Files[8].Note!.Contains("první") && result.Files[10].Note!.Contains("průhledné"), "poznámky");
            Require(PdfComposition.Inspect(In("pruhledny.png")) is (1, "300 × 200 px, průhledné na bílé"), PdfComposition.Inspect(In("pruhledny.png")).ToString());
            Require(PdfComposition.Inspect(Fixture("formular.pdf")).Details.Contains("formuláře"), "poznámka k formuláři");
        });
        await Check("Stránka A4 s okrajem, orientace podle obrázku, malý obrázek se nezvětší, rozlišení skenu", async () =>
        {
            var result = await Compose("a4", new() { Margin = 20 }, In("sirka.png"), In("vyska.png"), In("maly.png"));
            var pages = await Render(result.Files[0].Outputs[0], "a4-strany");
            Size(pages[0], 842, 595); Size(pages[1], 595, 842); Size(pages[2], 842, 595);
            // 20 mm are 56.7 points; the wide image is limited by the width: 728.5 × 364.3 points.
            Near(pages[0], 50, 297, 255, 255, 255); Near(pages[0], 64, 297, 0, 128, 0); Near(pages[0], 421, 108, 255, 255, 255); Near(pages[0], 421, 124, 0, 128, 0);
            Near(pages[2], 421 - 42, 297, 255, 255, 255); Near(pages[2], 421 - 34, 297, 0, 128, 0); // 100 px are 75 points
            foreach (var page in pages) page.Dispose();
            pages = await Render((await Compose("sken", natural, In("sken300.jpg"), In("sken300.png"))).Files[0].Outputs[0], "sken-strany");
            Size(pages[0], 144, 72); Size(pages[1], 144, 72); // 600 × 300 px at 300 DPI
            foreach (var page in pages) page.Dispose();
        });
        await Check("Spojení PDF a obrázku: pořadí, otočení stránek, hodnoty všech druhů polí zůstanou vidět", async () =>
        {
            var result = await Compose("spojeni", natural with { Name = "Výsledná nabídka" }, Fixture("dvacet-stran.pdf"), In("barva.png"), Fixture("formular.pdf"), Fixture("formular-druhy.pdf"), Fixture("anotace.pdf"), Fixture("stitek.pdf"));
            Require(result.Files.All(f => f.State == PdfFileState.Completed), string.Join(" ", result.Files.Select(f => f.Error)));
            Require(result.Files.Select(f => f.PageCount).SequenceEqual([20, 1, 1, 1, 1, 3]) && Path.GetFileName(result.Files[5].Outputs[0]) == "Výsledná nabídka.pdf", "stránky a název");
            var pages = await Render(result.Files[0].Outputs[0], "spojeni-strany", 200);
            var single = new List<MagickImage>();
            foreach (string name in new[] { "dvacet-stran.pdf", "formular.pdf", "formular-druhy.pdf", "anotace.pdf", "stitek.pdf" }) single.AddRange(await Render(Fixture(name), "spojeni-" + name, 200));
            Require(pages.Count == 27, $"{pages.Count} stran");
            Corners(pages[20], "vložený obrázek", 12, 200d / 150);
            pages[20].Dispose(); pages.RemoveAt(20);
            for (int i = 0; i < pages.Count; i++)
                using (pages[i]) using (single[i])
                {
                    Require(pages[i].Width == single[i].Width && pages[i].Height == single[i].Height, $"rozměr stránky {i + 1}");
                    double difference = pages[i].Compare(single[i], ErrorMetric.MeanAbsolute);
                    if (difference > 0) Console.WriteLine($"     stránka {i + 1}: rozdíl {difference:0.00000}");
                    Require(difference < .003, $"stránka {i + 1} se liší o {difference:0.0000}");
                }
        });
        await Check("Vadný soubor: společné PDF nevznikne, ostatní jsou označené jako nepoužité", async () =>
        {
            File.WriteAllBytes(In("useknuty.jpg"), File.ReadAllBytes(In("exif-1.jpg"))[..^500]);
            File.WriteAllText(In("text.png"), "není obrázek");
            var progress = new Recorder(null);
            string[] sources = [In("barva.png"), Fixture("heslo.pdf"), In("useknuty.jpg"), In("text.png"), In("neni.jpg"), Fixture("stitek.pdf")];
            var result = await PdfComposition.RunAsync(sources, Folder("vadne-spojeni"), new(), progress);
            foreach (var file in result.Files) Console.WriteLine($"     {Path.GetFileName(file.Source)}: {file.State} {file.Error}");
            Require(result.Files.Select(f => f.State).SequenceEqual([PdfFileState.Skipped, PdfFileState.Failed, PdfFileState.Failed, PdfFileState.Failed, PdfFileState.Failed, PdfFileState.Skipped]) && !result.Canceled, "stavy");
            Require(result.Files[1].Code == PdfErrorCode.Password && Directory.GetFiles(Folder("vadne-spojeni")).Length == 0, "soubory");
            Require(Enumerable.Range(0, 6).All(i => progress.Items.Last(p => p.Index == i).State == result.Files[i].State) && !progress.Overlapped, "průběh");
        });
        await Check("Z každého souboru vlastní PDF: PDF se zkopíruje, chyba zastaví jen svůj soubor, nic se nepřepíše", async () =>
        {
            string folder = Folder("zvlast");
            File.WriteAllText(Path.Combine(folder, "stitek_2.pdf"), "původní");
            var files = (await PdfComposition.RunAsync([In("barva.png"), In("barva.bmp"), In("text.png"), Fixture("stitek.pdf"), Fixture("stitek_2.pdf")], folder, new() { OnePdf = false })).Files;
            Require(files.Select(f => f.State).SequenceEqual([PdfFileState.Completed, PdfFileState.Completed, PdfFileState.Failed, PdfFileState.Completed, PdfFileState.Failed]), string.Join(" ", files.Select(f => f.Error)));
            Require(files.SelectMany(f => f.Outputs).Select(Path.GetFileName).SequenceEqual(["barva.pdf", "barva (2).pdf", "stitek.pdf"]), "názvy");
            Require(File.ReadAllBytes(files[3].Outputs[0]).SequenceEqual(File.ReadAllBytes(Fixture("stitek.pdf"))) && File.ReadAllText(Path.Combine(folder, "stitek_2.pdf")) == "původní" && Directory.GetFiles(folder).Length == 4, "obsah");
        });
        await Check("Zrušení skládání nic nevytvoří, neplatné volby se odmítnou", async () =>
        {
            using var source = new CancellationTokenSource();
            var progress = new Recorder(p => { if (p.Index == 1) source.Cancel(); });
            var result = await PdfComposition.RunAsync([In("barva.png"), Fixture("stitek.pdf"), In("barva.bmp")], Folder("zruseni-spojeni"), new(), progress, source.Token);
            Require(result.Canceled && result.Files.All(f => f.State == PdfFileState.Canceled) && Directory.GetFiles(result.Folder).Length == 0, "stav");
            foreach (PdfCompositionOptions bad in new PdfCompositionOptions[] { new() { Margin = 51 }, new() { Margin = -1 }, new() { Name = "a/b" }, new() { Name = " " }, new() { Name = "a." } })
            {
                bool refused = false;
                try { await PdfComposition.RunAsync([], root, bad); } catch (ArgumentException) { refused = true; }
                Require(refused, bad.ToString());
            }
        });
        await Check("Limit 5 000 stran platí i pro výsledek", async () =>
        {
            string many = In("stran-4999.pdf");
            File.WriteAllText(many, "%PDF-1.4\n1 0 obj<</Type/Catalog/Pages 2 0 R>>endobj\n2 0 obj<</Type/Pages/Count 4999/Kids[" + string.Concat(Enumerable.Range(4, 4999).Select(n => $"{n} 0 R ")) + "]>>endobj\n" +
                string.Concat(Enumerable.Range(4, 4999).Select(n => $"{n} 0 obj<</Type/Page/Parent 2 0 R/MediaBox[0 0 72 72]>>endobj\n")) + "trailer<</Root 1 0 R/Size 5003>>\n%%EOF\n");
            var files = (await Compose("limit-spojeni", new(), many, Fixture("stitek.pdf"))).Files;
            Require(files[0].State == PdfFileState.Skipped && files[1].Code == PdfErrorCode.TooLarge && Directory.GetFiles(Folder("limit-spojeni")).Length == 0, $"{files[0].Error} / {files[1].Error}");
        });
        await Check("Vytažení obrázků: původní JPEG, průhlednost, vnořený objekt, CMYK, opakovaný jen jednou, malý vynechaný", async () =>
        {
            var files = (await PdfExtraction.RunAsync([Fixture("obrazky.pdf"), Fixture("heslo.pdf"), Fixture("stitek.pdf")], Folder("vytazeni"), new())).Files;
            Require(files.Select(f => f.State).SequenceEqual([PdfFileState.Completed, PdfFileState.Failed, PdfFileState.Completed]) && files[2].Outputs.Count == 0, files[0].Error ?? "stavy");
            string[] names = [.. files[0].Outputs.Select(o => Path.GetFileName(o)!)];
            Require(names.Length == 4 && names.Count(n => n.EndsWith(".jpg")) == 3 && files[0].Note == "menších než 100 px vynecháno: 1", string.Join(", ", names) + " " + files[0].Note);
            using (var blue = new MagickImage(files[0].Outputs.First(o => o.EndsWith(".jpg")))) { Size(blue, 320, 240); Near(blue, 200, 150, 0, 0x33, 0x99); Near(blue, 20, 20, 255, 0, 0); }
            using (var clear = new MagickImage(files[0].Outputs.Single(o => o.EndsWith(".png"))))
            {
                Size(clear, 200, 150);
                using var pixels = clear.GetPixels();
                Require(clear.HasAlpha && pixels.GetPixel(20, 75).ToColor()!.A == 0 && pixels.GetPixel(180, 75).ToColor() is { A: 255, B: > 250, R: < 5 }, "průhlednost");
            }
            using (var cmyk = new MagickImage(files[0].Outputs.Last(o => o.EndsWith(".jpg")))) Require(cmyk.ColorSpace == ColorSpace.CMYK, cmyk.ColorSpace.ToString());
            files = (await PdfExtraction.RunAsync([Fixture("obrazky.pdf")], Folder("vytazeni-vse"), new() { MinSize = 1 })).Files;
            Require(files[0].Outputs.Count == 5 && files[0].Note is null, "všechny velikosti");
            using var source = new CancellationTokenSource();
            var stopped = await PdfExtraction.RunAsync([Fixture("obrazky.pdf"), Fixture("stitek.pdf")], Folder("vytazeni-zruseni"), new(), new Recorder(p => { if (p.PagesDone == 1) source.Cancel(); }), source.Token);
            Require(stopped.Canceled && stopped.Files[1].State == PdfFileState.Canceled && Directory.GetFiles(stopped.Folder).Length == stopped.Files[0].Outputs.Count, "zrušení");
        });
    }

    /// <summary>One hundred photos of 12 megapixels into one PDF. Slow to prepare, therefore not a part of verify.</summary>
    public static async Task<int> PhotosAsync(string? parent)
    {
        string root = PdfBatch.CreateOutputFolder(parent ?? Path.Combine(Path.GetTempPath(), "ScribeTests"), DateTime.Now), first = Path.Combine(root, "foto.jpg");
        using (var image = new MagickImage("plasma:fractal", 4000, 3000)) { image.AddNoise(NoiseType.Gaussian); image.Quality = 88; image.Write(first); }
        string[] photos = [.. Enumerable.Range(1, 100).Select(n => { string copy = Path.Combine(root, $"foto-{n}.jpg"); File.Copy(first, copy); return copy; })];
        string output = Directory.CreateDirectory(Path.Combine(root, "vystup")).FullName;
        using var process = Process.GetCurrentProcess();
        long before = process.PeakWorkingSet64;
        var watch = Stopwatch.StartNew();
        var result = await PdfComposition.RunAsync(photos, output, new());
        process.Refresh();
        Console.WriteLine($"{result.Files.Count(f => f.State == PdfFileState.Completed)} fotek po {new FileInfo(first).Length / 1048576d:0.0} MiB za {watch.Elapsed.TotalSeconds:0.0} s, " +
            $"PDF {new FileInfo(result.Files[0].Outputs[0]).Length / 1048576} MiB, špička paměti {process.PeakWorkingSet64 / 1048576} MiB (před skládáním {before / 1048576} MiB)");
        Directory.Delete(root, true);
        return result.Files.All(f => f.State == PdfFileState.Completed) ? 0 : 1;
    }

    /// <summary>Red, green, blue and black corners of a picture of 300 × 200 px, from the top left clockwise.</summary>
    private static void Corners(MagickImage image, string what, int tolerance = 12, double scale = 1)
    {
        (int X, int Y, int R, int G, int B)[] expected = [(20, 20, 255, 0, 0), (280, 20, 0, 128, 0), (280, 180, 0, 0, 255), (20, 180, 0, 0, 0)];
        foreach (var (x, y, red, green, blue) in expected)
        {
            var (r, g, b) = Pixel(image, (int)(x * scale), (int)(y * scale));
            Require(Math.Abs(r - red) <= tolerance && Math.Abs(g - green) <= tolerance && Math.Abs(b - blue) <= tolerance, $"{what}: v [{x}, {y}] je {r}/{g}/{b}, čekáno {red}/{green}/{blue}");
        }
    }

    private static void DrawInputs(string folder)
    {
        string At(string name) => Path.Combine(folder, name);
        static MagickImage Plain(uint width, uint height, string color) => new(new MagickColor(color), width, height);
        using var picture = Plain(300, 200, "white");
        new Drawables().FillColor(new MagickColor("#FF0000")).Rectangle(0, 0, 99, 79).FillColor(new MagickColor("#008000")).Rectangle(200, 0, 299, 79)
            .FillColor(new MagickColor("#0000FF")).Rectangle(200, 120, 299, 199).FillColor(new MagickColor("#000000")).Rectangle(0, 120, 99, 199).Draw(picture);
        picture.Depth = 8;
        void Save(string name, MagickFormat format, Action<MagickImage>? change = null)
        {
            using var copy = (MagickImage)picture.Clone();
            copy.Quality = 95;
            change?.Invoke(copy);
            copy.Write(At(name), format);
        }
        Save("barva.png", MagickFormat.Png); Save("barva.bmp", MagickFormat.Bmp); Save("barva.tif", MagickFormat.Tiff); Save("barva.webp", MagickFormat.WebP);
        Save("paleta.png", MagickFormat.Png, image => image.ColorType = ColorType.Palette);
        foreach (var (name, format) in new[] { ("seda.png", MagickFormat.Png), ("seda.jpg", MagickFormat.Jpeg) })
            using (var gray = Plain(300, 200, "#808080")) { gray.ColorType = ColorType.Grayscale; gray.Quality = 95; gray.Write(At(name), format); }
        Save("p3.jpg", MagickFormat.Jpeg, image => { image.SetProfile(ColorProfiles.SRGB); image.TransformColorSpace(ColorProfiles.SRGB, ColorProfiles.AdobeRGB1998); });
        for (int n = 1; n <= 8; n++)
            // The stored pixels are turned back, so the photo looks right only when its orientation is respected.
            Save($"exif-{n}.jpg", MagickFormat.Jpeg, image =>
            {
                switch (n)
                {
                    case 2: image.Flop(); break;
                    case 3: image.Rotate(180); break;
                    case 4: image.Flip(); break;
                    case 5: image.Transpose(); break;
                    case 6: image.Rotate(-90); break;
                    case 7: image.Transverse(); break;
                    case 8: image.Rotate(90); break;
                }
                image.ResetPage();
                image.Orientation = (Orientation)n;
                var exif = new ExifProfile();
                exif.SetValue(ExifTag.Orientation, (ushort)n);
                image.SetProfile(exif);
            });
        using (var clear = new MagickImage(MagickColors.Transparent, 300, 200))
        {
            new Drawables().FillColor(new MagickColor("#0000FF")).Rectangle(200, 120, 299, 199).FillColor(new MagickColor("#0000FF80")).Rectangle(200, 0, 299, 79).Draw(clear);
            clear.Write(At("pruhledny.png"), MagickFormat.Png);
        }
        using (var pages = new MagickImageCollection { picture.Clone(), Plain(300, 200, "yellow") }) pages.Write(At("dve-strany.tif"), MagickFormat.Tiff);
        using (var frames = new MagickImageCollection { picture.Clone(), Plain(300, 200, "yellow") })
        {
            foreach (var frame in frames) frame.AnimationDelay = 20;
            frames.Write(At("animace.gif"), MagickFormat.Gif);
        }
        foreach (var (name, width, height) in new[] { ("sirka.png", 2000u, 1000u), ("vyska.png", 1000u, 2000u), ("maly.png", 100u, 50u) })
            using (var plain = Plain(width, height, "#008000")) plain.Write(At(name), MagickFormat.Png);
        foreach (var (name, format) in new[] { ("sken300.png", MagickFormat.Png), ("sken300.jpg", MagickFormat.Jpeg) })
            using (var scan = Plain(600, 300, "#008000")) { scan.Density = new Density(300, DensityUnit.PixelsPerInch); scan.Write(At(name), format); }
    }
}
