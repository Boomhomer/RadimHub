using System.Diagnostics;
using System.Globalization;
using System.Text;
using ImageMagick;
using RadimHub.Archivist;
using RadimHub.Contracts;
using RadimHub.Controls;
using RadimHub.Modules.Archivist.UI;

/// <summary>AR-06A: gallery &amp; detail thumbnails, front/back flip, image viewer, attachment, diagnostics, R3 rename UI, screenshots and 3k/10k/GB performance.</summary>
internal static partial class ArchivistTests
{
    private static void MakeTestImage(string path, MagickColor color, uint w = 480, uint h = 320, MagickFormat fmt = MagickFormat.Jpeg)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        using var img = new MagickImage(color, w, h);
        img.Format = fmt;
        img.Write(path);
    }

    private static void ImageGalleryViewerAndWorkflow()
    {
        using var env = new Env();
        string media = Path.Combine(env.Root, "media");
        MakeTestImage(Path.Combine(media, "Cvikov_front.JPG"), MagickColors.Coral, 640, 420);
        MakeTestImage(Path.Combine(media, "Cvikov_back.png"), MagickColors.DarkSlateGray, 640, 420, MagickFormat.Png);
        MakeTestImage(Path.Combine(media, "receipt_p1.jpg"), MagickColors.OliveDrab, 420, 600);
        MakeTestImage(Path.Combine(media, "orphan_pic.jpg"), MagickColors.MediumPurple, 400, 300);
        MakeTestImage(Path.Combine(media, "new_card.jpg"), MagickColors.Teal, 480, 320);

        string jsonFile = Path.Combine(env.Root, "ar06a.json");
        File.WriteAllText(jsonFile, """
        {
          "version": "1.7.0",
          "postcards": [
            {
              "id": "P000001", "documentType": "postcard", "title": "Cvikov – náměstí", "city": "Cvikov", "country": "Česko", "year": "1924",
              "imageFrontRelativePath": "Cvikov_front.JPG", "imageFrontFileName": "Cvikov_front.JPG",
              "imageBackRelativePath": "Cvikov_back.png", "imageBackFileName": "Cvikov_back.png",
              "components": [
                { "id": "postalReceipt-1", "componentType": "postalReceipt", "label": "Podací lístek", "pages": [
                  { "id": "page-1", "label": "Strana 1", "relativePath": "receipt_p1.jpg", "fileName": "receipt_p1.jpg" }
                ]}
              ]
            },
            {
              "id": "P000002", "documentType": "photograph", "title": "Chybějící foto", "city": "Brno", "country": "Česko",
              "imageFrontRelativePath": "missing_photo.jpg", "imageFrontFileName": "missing_photo.jpg"
            }
          ]
        }
        """, Encoding.UTF8);

        using var session = new Session(env, size: new(1280, 860));
        session.Import(jsonFile, "ObrazkyTest");
        var view = session.View;

        // Attach media folder
        view.Store.SetMediaFolder("ObrazkyTest", media);
        view.Thumbnails?.ClearMemory();
        view.Pick("P000001");
        view.Gallery.Invalidate();
        Application.DoEvents();

        // Wait for gallery front thumbnail to load asynchronously (HER-UX-03 hides the side strip while the gallery is open)
        Pump(() => view.Thumbnails!.CachedBitmapCount >= 1);
        Check(view.ImageStrip.Slots.Count == 3, $"detail strip shows front+back+component (got {view.ImageStrip.Slots.Count})");

        // Front/Back flip on gallery card (P-04)
        Check(!view.Gallery.IsFlipped("P000001"), "starts on front");
        view.Gallery.ToggleFlip("P000001");
        Check(view.Gallery.IsFlipped("P000001"), "flipped to back");
        view.Gallery.Refresh();
        Pump(() => view.Thumbnails!.CachedBitmapCount >= 2);
        view.Gallery.ToggleFlip("P000001");

        // Open full-size ImageViewerForm, test zoom & slot switch & rapid reopen/close
        for (int cycle = 0; cycle < 3; cycle++)
        {
            var asked = Answers(session, On<ImageViewerForm>(v =>
            {
                Pump(() => v.HasImage);
                Check(v.CurrentIndex == 0 && v.FitMode, "viewer opened on slot 0 in fit mode");
                Press(v, "ViewerZoomIn");
                Check(!v.FitMode && v.Zoom > 0.1f, "zoomed in");
                Press(v, "ViewerFit");
                Check(v.FitMode, "fit restored");
                Press(v, "ViewerNext");
                Pump(() => v.CurrentIndex == 1 && v.HasImage);
                if (cycle == 0 && _screenshots != null) Capture(v, "ar06a-viewer-dark");
                Press(v, "ViewerClose");
            }));
            view.OpenImageViewer("P000001", "front");
            asked();
        }

        // Create new record from image (P-10)
        // 1.7.0: the window asks what the image is; its default answer is a postcard.
        var createAsked = Answers(session, On<AddImagesDialog>(d => Press(d, "AddImagesOk")));
        var createTask = view.CreateRecordsFromImagesAsync([Path.Combine(media, "new_card.jpg")]);
        session.Await(createTask);
        createAsked();
        Check(createTask.Result && view.Selection.Results.Count == 3, "new record created from image");

        // Media Diagnostics dialog (AR-06A-07)
        var diagAsked = Answers(session, On<MediaDiagnosticsDialog>(d =>
        {
            Pump(() => !d.Working && d.LastConcordance != null);
            Check(d.LastConcordance!.Slots.Any(s => s.Disk == "absent"), "missing file detected");
            Check(d.LastConcordance.OrphanFiles.Contains("orphan_pic.jpg"), "orphan file detected");
            if (_screenshots != null) Capture(d, "ar06a-diagnostics-dark");
            Press(d, "ArchivistDiagClose");
        }));
        session.Await(view.OpenMediaDiagnosticsAsync());
        diagAsked();

        // R3 Rename Images dialog (AR-06A-08): preview + execute + verify renamed on disk & catalog
        var renAsked = Answers(session, On<RenameImagesDialog>(d =>
        {
            Pump(() => d.CurrentPlan != null);
            Check(d.CurrentPlan!.ReadyCount >= 3, $"expected >= 3 ready for R3 rename, got {d.CurrentPlan.ReadyCount}");
            if (_screenshots != null) Capture(d, "ar06a-rename-dark");
            Press(d, "ArchivistRenameExecute");
            Pump(() => d.ExecutionResult != null);
            Check(d.ExecutionResult!.CatalogCommitted && d.ExecutionResult.RenamedCount >= 3, "R3 rename executed");
            Press(d, "ArchivistRenameCancel"); // "Hotovo"
        }));
        session.Await(view.OpenRenameImagesAsync(RenameScope.WholeCatalog));
        renAsked();

        Check(File.Exists(Path.Combine(media, "P000001_front.jpg")), "P000001_front.jpg exists after R3 rename");
        Check(File.Exists(Path.Combine(media, "P000001_back.png")), "P000001_back.png exists after R3 rename");
        Check(File.Exists(Path.Combine(media, "P000001_postalReceipt-1_page-1.jpg")), "component page renamed after R3");

        // Unsaved draft protection before attaching image
        view.Pick("P000001");
        view.StartEdit();
        Find<TextBox>(view.Editor, "ArchivistEdit.title").Text = "Rozepsaný koncept";
        Application.DoEvents();
        var guardAsked = Answers(session, On<UnsavedDialog>(d => Press(d, "ArchivistUnsavedStay")));
        var attachBlocked = view.AttachImageToSlotAsync("P000001", "front", Path.Combine(media, "orphan_pic.jpg"));
        session.Await(attachBlocked);
        guardAsked();
        Check(!attachBlocked.Result && view.Editing && view.Editor.IsDirty, "unsaved draft protected before image attach");
    }

    private static void ImageLayoutAndScreenshots()
    {
        using var env = new Env();
        string media = Path.Combine(env.Root, "media");
        MakeTestImage(Path.Combine(media, "p1_front.jpg"), MagickColors.Sienna, 600, 400);
        MakeTestImage(Path.Combine(media, "p1_back.jpg"), MagickColors.SlateGray, 600, 400);
        MakeTestImage(Path.Combine(media, "p2_front.jpg"), MagickColors.DarkSeaGreen, 400, 560);

        string jsonFile = Path.Combine(env.Root, "shots.json");
        File.WriteAllText(jsonFile, """
        {
          "version": "1.7.0",
          "postcards": [
            { "id": "P000001", "documentType": "postcard", "title": "Brno – Zelný trh", "city": "Brno", "country": "Česko", "year": "1918", "imageFrontRelativePath": "p1_front.jpg", "imageBackRelativePath": "p1_back.jpg" },
            { "id": "P000002", "documentType": "photograph", "title": "Praha – Karlův most", "city": "Praha", "country": "Česko", "year": "1932", "imageFrontRelativePath": "p2_front.jpg" },
            { "id": "P000003", "documentType": "letter", "title": "Dopis bez souboru", "city": "Olomouc", "country": "Česko", "imageFrontRelativePath": "missing.jpg" }
          ]
        }
        """, Encoding.UTF8);

        using var session = new Session(env, size: new(1280, 860));
        session.Import(jsonFile, "GalerieObrazky");
        var view = session.View;
        view.Store.SetMediaFolder("GalerieObrazky", media);
        view.Thumbnails?.ClearMemory();
        view.Pick("P000001");
        view.Gallery.Invalidate();
        Pump(() => view.Thumbnails!.CachedBitmapCount >= 2);

        foreach (Size size in (Size[])[new(1280, 860), new(840, 600)])
        {
            foreach (HubTheme theme in (HubTheme[])[HubTheme.Dark, HubTheme.Light])
            {
                session.Shell.SetTheme(theme);
                session.Shell.Size = size;
                Application.DoEvents();
                Check(view.Gallery.Visible && (size.Width < 1000 || view.ImageStrip.Visible), $"gallery & detail strip visible at {size} {theme}");
                if (_screenshots != null)
                    Capture(session.Shell, $"ar06a-gallery-{size.Width}x{size.Height}-{theme.ToString().ToLowerInvariant()}");
            }
        }
    }

    private static void ImagePerformance3k10kAndGb()
    {
        // 1. 3,000 and 10,000 records with real JPEG images + cold/warm navigation + viewer + R3 preview/batch
        foreach (int count in (int[])[3000, 10000])
        {
            using var env = new Env();
            string media = Path.Combine(env.Root, "media");
            Directory.CreateDirectory(media);
            // Generate 30 distinct realistic JPEG files (~40 KB each) reused across records to keep setup fast
            for (int f = 0; f < 30; f++)
                MakeTestImage(Path.Combine(media, $"scan_{f:D2}.jpg"), MagickColor.FromRgb((byte)(60 + f * 6), (byte)(90 + f * 4), (byte)(130 + f * 3)), 800, 540);

            string catFile = Path.Combine(env.Root, $"img-{count}.json");
            using (var sw = new StreamWriter(catFile, false, new UTF8Encoding(false)))
            {
                sw.Write("{\"version\":\"1.7.0\",\"postcards\":[");
                for (int i = 0; i < count; i++)
                {
                    if (i > 0) sw.Write(',');
                    string rel = $"scan_{i % 30:D2}.jpg";
                    sw.Write($"{{\"id\":\"P{i + 1:D6}\",\"documentType\":\"postcard\",\"title\":\"Pohled {i + 1}\",\"city\":\"Brno\",\"country\":\"Česko\",\"imageFrontRelativePath\":\"{rel}\",\"imageFrontFileName\":\"{rel}\"}}");
                }
                sw.Write("]}");
            }

            using var session = new Session(env, size: new(1280, 860));
            session.Import(catFile, $"ImgPerf{count}");
            var view = session.View;
            view.Store.SetMediaFolder($"ImgPerf{count}", media);
            view.Thumbnails?.ClearMemory();

            var swFirst = Stopwatch.StartNew();
            view.Gallery.Invalidate();
            Pump(() => view.Thumbnails!.CachedBitmapCount >= 6);
            swFirst.Stop();

            // Cold navigation across 4 pages
            var swCold = Stopwatch.StartNew();
            for (int p = 1; p <= 4; p++) { view.Gallery.GoToPage(p); Application.DoEvents(); }
            swCold.Stop();

            // Warm navigation back across same pages
            var swWarm = Stopwatch.StartNew();
            for (int p = 3; p >= 0; p--) { view.Gallery.GoToPage(p); Application.DoEvents(); }
            swWarm.Stop();

            // Open full-size viewer
            var swViewer = Stopwatch.StartNew();
            var vAsked = Answers(session, On<ImageViewerForm>(v => { Pump(() => v.HasImage); swViewer.Stop(); Press(v, "ViewerClose"); }));
            view.OpenImageViewer("P000001", "front");
            vAsked();

            // R3 rename preview on whole catalog
            var swPlan = Stopwatch.StartNew();
            var plan = ImageRenamePlan.Build(view.Catalog!.Catalog, media);
            swPlan.Stop();

            long cacheKb = (view.ThumbCache?.TotalBytes() ?? 0) / 1024;
            long wsMb = Process.GetCurrentProcess().WorkingSet64 / (1024 * 1024);
            Check(view.Thumbnails!.CachedBitmapCount <= ThumbnailManager.DefaultMaxMemoryItems, "LRU memory cap respected");

            Console.WriteLine($"  PERF AR-06A ({count:N0} records): firstThumbs={swFirst.ElapsedMilliseconds}ms, cold4Pages={swCold.ElapsedMilliseconds}ms, warm4Pages={swWarm.ElapsedMilliseconds}ms, viewer={swViewer.ElapsedMilliseconds}ms, r3Preview={swPlan.ElapsedMilliseconds}ms, cache={cacheKb}KB, lru={view.Thumbnails.CachedBitmapCount}, ws={wsMb}MB");
        }

        // 2. GB-scale synthetic image collection (~1.05 GB on disk: 210 uncompressed BMPs of ~5.04 MB each = 1.06 GB)
        {
            using var env = new Env();
            string media = Path.Combine(env.Root, "gb-media");
            Directory.CreateDirectory(media);

            // Create one 1600x1100 24-bit BMP (~5.28 MB) once, then copy 205 times (~1.08 GB total) in ~1 second!
            string templateBmp = Path.Combine(media, "orig_000.bmp");
            MakeTestImage(templateBmp, MagickColors.DarkGoldenrod, 1600, 1100, MagickFormat.Bmp);
            long singleBytes = new FileInfo(templateBmp).Length;
            int fileCount = (int)Math.Ceiling((1.02 * 1024 * 1024 * 1024) / singleBytes);
            for (int i = 1; i < fileCount; i++)
                File.Copy(templateBmp, Path.Combine(media, $"orig_{i:D3}.bmp"), overwrite: true);

            long totalDiskMb = (singleBytes * fileCount) / (1024 * 1024);

            string catFile = Path.Combine(env.Root, "gb-cat.json");
            using (var sw = new StreamWriter(catFile, false, new UTF8Encoding(false)))
            {
                sw.Write("{\"version\":\"1.7.0\",\"postcards\":[");
                for (int i = 0; i < fileCount; i++)
                {
                    if (i > 0) sw.Write(',');
                    string name = $"orig_{i:D3}.bmp";
                    sw.Write($"{{\"id\":\"P{i + 1:D6}\",\"documentType\":\"postcard\",\"title\":\"Velký scan {i + 1}\",\"city\":\"Brno\",\"country\":\"Česko\",\"imageFrontRelativePath\":\"{name}\",\"imageFrontFileName\":\"{name}\"}}");
                }
                sw.Write("]}");
            }

            using var session = new Session(env, size: new(1280, 860));
            session.Import(catFile, "GbCollection");
            var view = session.View;
            view.Store.SetMediaFolder("GbCollection", media);
            view.Thumbnails?.ClearMemory();

            var swFirst = Stopwatch.StartNew();
            view.Gallery.Invalidate();
            Pump(() => view.Thumbnails!.CachedBitmapCount >= 6);
            swFirst.Stop();

            // R3 rename preview + execute representative batch (10 files) on GB collection
            var swPreview = Stopwatch.StartNew();
            var scope10 = Enumerable.Range(1, 10).Select(i => $"P{i:D6}").ToHashSet(StringComparer.Ordinal);
            var plan10 = ImageRenamePlan.Build(view.Catalog!.Catalog, media, scope10);
            swPreview.Stop();

            var swExec = Stopwatch.StartNew();
            var exec = ImageRenameEngine.Execute(view.Store, view.Catalog, media, plan10);
            swExec.Stop();

            Check(exec.CatalogCommitted && exec.RenamedCount == 10, "10-file R3 batch succeeded on GB collection");
            long cacheKb = (view.ThumbCache?.TotalBytes() ?? 0) / 1024;
            long wsMb = Process.GetCurrentProcess().WorkingSet64 / (1024 * 1024);
            Console.WriteLine($"  PERF AR-06A (GB collection: {totalDiskMb} MB, {fileCount} files): firstThumbs={swFirst.ElapsedMilliseconds}ms, r3Preview10={swPreview.ElapsedMilliseconds}ms, r3Batch10={swExec.ElapsedMilliseconds}ms, cache={cacheKb}KB, ws={wsMb}MB");
            Check(wsMb < 900, $"working set must stay bounded below collection size ({wsMb}MB vs {totalDiskMb}MB)");
        }
    }

    private static void ThumbnailInvalidationAndCorruptCache()
    {
        using var env = new Env();
        string media = Path.Combine(env.Root, "media");
        string imgPath = Path.Combine(media, "card.jpg");
        MakeTestImage(imgPath, MagickColors.Blue, 320, 200);

        using var host = new Form { Size = new(200, 200), ShowInTaskbar = false };
        _ = host.Handle;
        using var svc = new ArchivistImageService();
        var cache = new ThumbnailCache(Path.Combine(env.Root, "profile"), svc);
        using var mgr = new ThumbnailManager(host, cache, svc, revalidateIntervalMs: 0);

        // 1. Initial load -> Blue bitmap
        mgr.GetOrRequest("Kat", media, "card.jpg", null, ThumbnailCache.GalleryEdge);
        Pump(() => mgr.GetOrRequest("Kat", media, "card.jpg", null, ThumbnailCache.GalleryEdge).Bitmap != null);
        var first = mgr.GetOrRequest("Kat", media, "card.jpg", null, ThumbnailCache.GalleryEdge);
        Check(first.Bitmap != null && first.Bitmap.GetPixel(10, 10).B > 180, "initial thumbnail is blue");

        // 2. Replace file under SAME name with Red image (different dimensions + write time) -> in-memory cache must invalidate & reload!
        MakeTestImage(imgPath, MagickColors.Red, 400, 240);
        File.SetLastWriteTimeUtc(imgPath, DateTime.UtcNow.AddSeconds(10));
        mgr.InvalidateStamps();
        mgr.GetOrRequest("Kat", media, "card.jpg", null, ThumbnailCache.GalleryEdge);
        Pump(() =>
        {
            var cur = mgr.GetOrRequest("Kat", media, "card.jpg", null, ThumbnailCache.GalleryEdge);
            return cur.Bitmap != null && cur.Bitmap.GetPixel(10, 10).R > 180;
        });

        // 3. Delete file externally -> status transitions to Missing and stale Bitmap is released
        File.Delete(imgPath);
        mgr.InvalidateStamps();
        mgr.GetOrRequest("Kat", media, "card.jpg", null, ThumbnailCache.GalleryEdge);
        Pump(() =>
        {
            var cur = mgr.GetOrRequest("Kat", media, "card.jpg", null, ThumbnailCache.GalleryEdge);
            return cur.Bitmap == null && cur.Status == ImageLoadStatus.Missing;
        });

        // 4. Restore file externally -> thumbnail reappears
        MakeTestImage(imgPath, MagickColors.Green, 360, 220);
        mgr.InvalidateStamps();
        mgr.GetOrRequest("Kat", media, "card.jpg", null, ThumbnailCache.GalleryEdge);
        Pump(() =>
        {
            var cur = mgr.GetOrRequest("Kat", media, "card.jpg", null, ThumbnailCache.GalleryEdge);
            return cur.Bitmap != null && cur.Status == ImageLoadStatus.Ready && cur.Bitmap.GetPixel(10, 10).G > 100;
        });

        // 5. Corrupt disk cache file with a VALID JPEG magic header (FF D8 FF E0) followed by invalid payload -> must self-heal!
        foreach (string thumbFile in Directory.EnumerateFiles(cache.Root, "*.thumb", SearchOption.AllDirectories))
            File.WriteAllBytes(thumbFile, [0xFF, 0xD8, 0xFF, 0xE0, 0x00, 0x10, 0x4A, 0x46, 0x49, 0x46, 0xDE, 0xAD, 0xBE, 0xEF, 0x00, 0x00, 0xFF, 0x00]);

        mgr.ClearMemory();
        mgr.GetOrRequest("Kat", media, "card.jpg", null, ThumbnailCache.GalleryEdge);
        Pump(() =>
        {
            var cur = mgr.GetOrRequest("Kat", media, "card.jpg", null, ThumbnailCache.GalleryEdge);
            return cur.Bitmap != null && cur.Status == ImageLoadStatus.Ready && cur.Bitmap.GetPixel(10, 10).G > 100;
        });
    }
}
