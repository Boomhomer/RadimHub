using ImageMagick;
using ImageMagick.Drawing;

namespace RadimHub.PdfProcessing.Tests;

/// <summary>Scribe 0.3.0 &amp; 0.4.0 library verification: page editing/splitting, compression, text extraction and password unlock.</summary>
internal static partial class Verification
{
    private static async Task EditAndToolsAsync(string root)
    {
        string Fixture(string name) => Path.Combine(AppContext.BaseDirectory, "Fixtures", name);
        string Folder(string name) => Directory.CreateDirectory(Path.Combine(root, name)).FullName;

        await Check("0.3.0 Náhledy, pořadí, otočení (90/180/270°), odebrání a uložení bez přepisu originálu", async () =>
        {
            string src = Fixture("dvacet-stran.pdf");
            byte[] srcBefore = File.ReadAllBytes(src);
            using (var doc = new PdfDocument(src))
            {
                Require(doc.PageCount == 20, $"počet {doc.PageCount}");
                Require(doc.GetPageRotation(0) == 0 && doc.GetPageRotation(1) == 1 && doc.GetPageRotation(2) == 2 && doc.GetPageRotation(3) == 3, "původní natočení");
                byte[] thumb = doc.RenderThumbnailBmp(0, 180);
                Require(thumb.Length > 1000 && thumb[0] == (byte)'B' && thumb[1] == (byte)'M', "BMP náhled");
            }

            // Reorder (page 4, page 1 rotated +90°, page 2 rotated +90° -> orig 90°+90°=180°, page 3 removed)
            PdfPageSpec[] specs = [new(3, 0), new(0, 1), new(1, 1)];
            string direct = Path.Combine(Folder("stranky-primo"), "upraveno.pdf");
            await PdfPageEditor.SaveDirectAsync(src, direct, specs);
            using (var edited = new PdfDocument(direct))
            {
                Require(edited.PageCount == 3, $"výstup {edited.PageCount}");
                Require(edited.GetPageRotation(0) == 3, $"str 0 rot {edited.GetPageRotation(0)}");
                Require(edited.GetPageRotation(1) == 1, $"str 1 rot {edited.GetPageRotation(1)}");
                Require(edited.GetPageRotation(2) == 2, $"str 2 rot {edited.GetPageRotation(2)}");
            }

            // Refuses overwriting the source PDF
            bool refusedSame = false;
            try { await PdfPageEditor.SaveDirectAsync(src, src, specs); }
            catch (PdfException ex) when (ex.Code == PdfErrorCode.Write) { refusedSame = true; }
            Require(refusedSame, "přepis originálu nebyl odmítnut");
            Require(File.ReadAllBytes(src).SequenceEqual(srcBefore), "originál změněn");
        });

        await Check("0.3.0 Rozdělení PDF: po jedné stránce, po N stránkách a podle rozsahů", async () =>
        {
            string src = Fixture("dvacet-stran.pdf");
            PdfPageSpec[] six = [.. Enumerable.Range(0, 6).Select(i => new PdfPageSpec(i, 0))];

            // EveryPage -> 6 files
            var r1 = await PdfPageEditor.RunAsync(src, Folder("split-one"), new() { Pages = six, SplitMode = PdfSplitMode.EveryPage });
            Require(r1.Files[0].State == PdfFileState.Completed && r1.Files[0].Outputs.Count == 6, $"every page: {r1.Files[0].Outputs.Count}");
            foreach (string f in r1.Files[0].Outputs) { using var d = new PdfDocument(f); Require(d.PageCount == 1, "1 strana"); }

            // EveryNPages (N=4) -> 2 files (4 + 2 pages)
            var r2 = await PdfPageEditor.RunAsync(src, Folder("split-n"), new() { Pages = six, SplitMode = PdfSplitMode.EveryNPages, PagesPerFile = 4 });
            Require(r2.Files[0].State == PdfFileState.Completed && r2.Files[0].Outputs.Count == 2, $"every N: {r2.Files[0].Outputs.Count}");
            using (var p1 = new PdfDocument(r2.Files[0].Outputs[0])) Require(p1.PageCount == 4, "4 strany");
            using (var p2 = new PdfDocument(r2.Files[0].Outputs[1])) Require(p2.PageCount == 2, "2 strany");

            // ByRanges with semicolons ("1-2, 6; 3-5") -> 2 files (3 + 3 pages)
            var r3 = await PdfPageEditor.RunAsync(src, Folder("split-ranges"), new() { Pages = six, SplitMode = PdfSplitMode.ByRanges, Ranges = "1-2, 6; 3-5" });
            Require(r3.Files[0].State == PdfFileState.Completed && r3.Files[0].Outputs.Count == 2, $"by ranges: {r3.Files[0].Outputs.Count}");
            using (var p1 = new PdfDocument(r3.Files[0].Outputs[0])) Require(p1.PageCount == 3, "skupina 1");
            using (var p2 = new PdfDocument(r3.Files[0].Outputs[1])) Require(p2.PageCount == 3, "skupina 2");
        });

        await Check("0.4.0 Zmenšení PDF: úspora velikosti na velké fotce, průhlednost zachována, bez úspory originál", async () =>
        {
            // Create a large photographic image (1600x1000 smooth gradient + fine grain -> > 2 MB PDF)
            string bigImg = Path.Combine(Folder("komprese-vstup"), "velka-fotka.png");
            int w = 1600, h = 1000;
            byte[] rgb = new byte[w * h * 3];
            uint state = 0x12345678;
            for (int y = 0; y < h; y++)
            {
                for (int x = 0; x < w; x++)
                {
                    state = state * 1664525u + 1013904223u;
                    int noise = (int)((state >> 24) & 31) - 16;
                    int o = (y * w + x) * 3;
                    rgb[o] = (byte)Math.Clamp(x * 255 / w + noise, 0, 255);
                    rgb[o + 1] = (byte)Math.Clamp(y * 255 / h + noise, 0, 255);
                    rgb[o + 2] = (byte)Math.Clamp(((x + y) * 128 / (w + h)) + 64 + noise, 0, 255);
                }
            }
            var settings = new PixelReadSettings((uint)w, (uint)h, StorageType.Char, PixelMapping.RGB);
            using (var img = new MagickImage(rgb, settings))
                img.Write(bigImg, MagickFormat.Png);
            var composed = await PdfComposition.RunAsync([bigImg], Folder("komprese-pdf"), new() { PageSize = PdfPageSize.A4, Margin = 10 });
            string bigPdf = composed.Files[0].Outputs[0];
            long beforeBytes = new FileInfo(bigPdf).Length;

            var emailRes = await PdfCompression.RunAsync([bigPdf], Folder("komprese-email"), new() { Preset = PdfCompressionPreset.Email });
            Require(emailRes.Files[0].State == PdfFileState.Completed, emailRes.Files[0].Error ?? "chyba");
            long afterBytes = new FileInfo(emailRes.Files[0].Outputs[0]).Length;
            Require(afterBytes < beforeBytes && emailRes.Files[0].Note!.Contains("→") && emailRes.Files[0].Note!.Contains("−"),
                $"úspora: {beforeBytes} -> {afterBytes} ({emailRes.Files[0].Note})");
            using (var checkPdf = new PdfDocument(emailRes.Files[0].Outputs[0])) Require(checkPdf.PageCount == 1, "počet stran");

            // Transparent image PDF: transparency must be skipped and reported
            var alphaRes = await PdfCompression.RunAsync([Fixture("obrazky.pdf")], Folder("komprese-alpha"), new() { Preset = PdfCompressionPreset.Email });
            Require(alphaRes.Files[0].State == PdfFileState.Completed, alphaRes.Files[0].Error ?? "chyba alpha");
            Require(alphaRes.Files[0].Note!.Contains("průhledných obrázků vynecháno"), $"poznámka alpha: {alphaRes.Files[0].Note}");

            // Text-only tiny PDF: no savings -> original copy kept byte-identical
            string tinySrc = Fixture("stitek_2.pdf");
            var tinyRes = await PdfCompression.RunAsync([tinySrc], Folder("komprese-beze-zmeny"), new() { Preset = PdfCompressionPreset.Print });
            Require(tinyRes.Files[0].State == PdfFileState.Completed, tinyRes.Files[0].Error ?? "chyba tiny");
            Require(tinyRes.Files[0].Note!.Contains("bez úspory") && File.ReadAllBytes(tinyRes.Files[0].Outputs[0]).SequenceEqual(File.ReadAllBytes(tinySrc)),
                $"bez úspory: {tinyRes.Files[0].Note}");
        });

        await Check("0.4.0 PDF na text: česká diakritika, záhlaví stránek, rozsah a detekce skenu", async () =>
        {
            var res = await PdfTextExtraction.RunAsync([Fixture("stitek.pdf")], Folder("text-cs"), new() { IncludePageHeaders = true });
            Require(res.Files[0].State == PdfFileState.Completed, res.Files[0].Error ?? "chyba");
            string text = File.ReadAllText(res.Files[0].Outputs[0]);
            Require(text.Contains("Příliš žluťoučký kůň úpěl ďábelské ódy") && text.Contains("ěščřžýáíé"), "česká diakritika chybí");
            Require(text.Contains("--- Stránka 1 ---") && text.Contains("--- Stránka 3 ---"), "záhlaví stránek chybí");

            Require(PageRange.TryParse("2", out var p2), "rozsah 2");
            var res2 = await PdfTextExtraction.RunAsync([Fixture("stitek.pdf")], Folder("text-p2"), new() { Pages = p2, IncludePageHeaders = false });
            string text2 = File.ReadAllText(res2.Files[0].Outputs[0]);
            Require(text2.Contains("strana 2") && !text2.Contains("strana 1") && !text2.Contains("--- Stránka"), "výběr stránky 2");

            // Image-only PDF -> reports no text layer
            string blankImg = Path.Combine(Folder("text-sken"), "sken.png");
            using (var img = new MagickImage(MagickColors.LightGray, 200, 200)) img.Write(blankImg, MagickFormat.Png);
            string scanPdf = (await PdfComposition.RunAsync([blankImg], Folder("text-sken-pdf"), new())).Files[0].Outputs[0];
            var scanRes = await PdfTextExtraction.RunAsync([scanPdf], Folder("text-sken-out"), new());
            Require(scanRes.Files[0].State == PdfFileState.Completed && scanRes.Files[0].Note!.Contains("neobsahuje textovou vrstvu"),
                $"sken poznámka: {scanRes.Files[0].Note}");
        });

        await Check("0.4.0 Heslo PDF: špatné odmítnuto, správné otevře a uloží odemčenou kopii", async () =>
        {
            string locked = Fixture("heslo.pdf");
            bool wrongFailed = false;
            try { using var _ = new PdfDocument(locked, "spatne-heslo"); }
            catch (PdfException ex) when (ex.Code == PdfErrorCode.Password) { wrongFailed = true; }
            Require(wrongFailed, "špatné heslo nebylo odmítnuto");

            using (var ok = new PdfDocument(locked, "tajne"))
                Require(ok.PageCount == 3 && ok.WasPasswordProtected, "otevření s heslem");

            string unlocked = await PdfUnlock.UnlockToFolderAsync(locked, Folder("odemceno"), "tajne");
            using (var openedFree = new PdfDocument(unlocked))
                Require(openedFree.PageCount == 3 && !openedFree.WasPasswordProtected, "odemčené PDF bez hesla");

            // Password-protected PDF works in PdfTextExtraction via in-memory Passwords map
            var txt = await PdfTextExtraction.RunAsync([locked], Folder("heslo-text"),
                new() { Passwords = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase) { [locked] = "tajne" } });
            Require(txt.Files[0].State == PdfFileState.Completed && File.ReadAllText(txt.Files[0].Outputs[0]).Contains("ZKUŠEBNÍ ŠTÍTEK"),
                "text z chráněného PDF");
        });
    }
}
