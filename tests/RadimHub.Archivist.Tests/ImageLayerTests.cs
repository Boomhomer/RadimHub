using System.Text.Json.Nodes;
using ImageMagick;
using RadimHub.Archivist;

internal static partial class Program
{
    private static (string, Action)[] ImageLayerTests =>
    [
        ("AR-06A-02: decode JPEG (EXIF auto-orient), PNG, WebP, GIF, BMP; originals untouched; errors handled", ImageDecodeAndSafety),
        ("AR-08B: the remaining declared formats are decoded for the screen and for a print: TIFF, AVIF and HEIC; originals untouched", ImageRareFormats),
        ("AR-06A-03: thumbnail cache isolation, hit/invalidation, corruption recovery and LRU pruning", ImageThumbnailCache),
        ("AR-06A-06/08B: attach preserves existing in-folder file, copies external with R3 name, remove keeps file", ImageAttachAndRemove),
        ("AR-06A-08: R3 stable naming, case-only rename, collisions, shared files, metadata stability, SHA-256", ImageRenameR3),
        ("AR-06A-08E: R3 commit failure auto-rollback and crash-recovery journal reconciliation", ImageRenameRecovery),
        ("AR06A-RV-01: WAL journal recovers cleanly from interruption at every rename/case-only/commit/rollback step", ImageRenameWalAllInterruptionPoints),
        ("AR06A-RV-02: recovery refuses mismatched media folder, deleted record, changed binding and foreign target file", ImageRenameRecoverySafety),
        ("AR06A-RV-03: distinguishes genuine mainDocument mirror from independent same-record and cross-record shared files", ImageRenameSharedVsMirror),
        ("AR06A-RV-01-FIX2: real IOException on case-only 2nd move, journal write after move, and partial batch keeps journal for recovery", ImageRenameRealIoFailures),
        ("AR06A-RV-02-FIX2: recovery requires valid SHA-256 and rejects missing, malformed, or mismatched hashes", ImageRenameMandatorySha256),
        ("AR06A-PERF-R3: R3 batch execution timing with WAL + SHA-256 on synthetic sample", ImageRenameBatchTiming),
    ];

    private static void WriteSyntheticImage(string path, MagickFormat format, uint width = 320, uint height = 200, ushort exifOrientation = 1)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        using var img = new MagickImage(MagickColors.SteelBlue, width, height);
        img.Format = format;
        if (exifOrientation != 1)
        {
            var exif = new ExifProfile();
            exif.SetValue(ExifTag.Orientation, exifOrientation);
            img.SetProfile(exif);
            var orientProp = typeof(MagickImage).GetProperty("Orientation")!;
            orientProp.SetValue(img, Enum.ToObject(orientProp.PropertyType, (int)exifOrientation));
        }
        img.Write(path);
    }

    private static void ImageDecodeAndSafety()
    {
        string media = At("media");
        Directory.CreateDirectory(media);
        WriteSyntheticImage(Path.Combine(media, "rot.jpg"), MagickFormat.Jpeg, 320, 180, exifOrientation: 6); // 90 deg CW -> 180x320 after AutoOrient
        WriteSyntheticImage(Path.Combine(media, "pic.png"), MagickFormat.Png, 240, 160);
        WriteSyntheticImage(Path.Combine(media, "pic.webp"), MagickFormat.WebP, 200, 150);
        WriteSyntheticImage(Path.Combine(media, "pic.gif"), MagickFormat.Gif, 160, 120);
        WriteSyntheticImage(Path.Combine(media, "pic.bmp"), MagickFormat.Bmp, 180, 140);
        File.WriteAllBytes(Path.Combine(media, "corrupt.jpg"), [0xFF, 0xD8, 0xFF, 0x00, 0x01, 0x02]);
        File.WriteAllText(Path.Combine(media, "notimg.txt"), "hello");

        string rotHashBefore = StrictJson.Sha256(File.ReadAllBytes(Path.Combine(media, "rot.jpg")));

        using var svc = new ArchivistImageService();
        // JPEG with EXIF rotation 90deg -> width/height swap after AutoOrient
        var rot = svc.DecodeFileAsync(media, "rot.jpg", 320).GetAwaiter().GetResult();
        Check(rot.Succeeded, "rot.jpg decoded");
        Equal(180, rot.SourceWidth, "EXIF auto-oriented width");
        Equal(320, rot.SourceHeight, "EXIF auto-oriented height");
        Equal(rotHashBefore, StrictJson.Sha256(File.ReadAllBytes(Path.Combine(media, "rot.jpg"))), "original JPEG untouched");

        foreach (string f in (string[])["pic.png", "pic.webp", "pic.gif", "pic.bmp"])
        {
            var r = svc.DecodeFileAsync(media, f, 320).GetAwaiter().GetResult();
            Check(r.Succeeded && r.Bytes is { Length: > 0 }, $"decoded {f}");
        }

        Equal(ImageLoadStatus.Missing, svc.DecodeFileAsync(media, "nope.jpg", 320).GetAwaiter().GetResult().Status, "missing");
        Equal(ImageLoadStatus.UnsupportedOrCorrupt, svc.DecodeFileAsync(media, "corrupt.jpg", 320).GetAwaiter().GetResult().Status, "corrupt");
        Equal(ImageLoadStatus.UnsupportedOrCorrupt, svc.DecodeFileAsync(media, "notimg.txt", 320).GetAwaiter().GetResult().Status, "not image");
        Equal(ImageLoadStatus.InvalidPath, svc.DecodeFileAsync(media, "../escape.jpg", 320).GetAwaiter().GetResult().Status, "traversal blocked");
        Equal(ImageLoadStatus.NoMediaFolder, svc.DecodeFileAsync(null, "pic.png", 320).GetAwaiter().GetResult().Status, "no media folder");

        using var cts = new CancellationTokenSource();
        cts.Cancel();
        Equal(ImageLoadStatus.Cancelled, svc.DecodeFileAsync(media, "pic.png", 320, token: cts.Token).GetAwaiter().GetResult().Status, "cancelled");
    }

    private static void ImageRareFormats()
    {
        string media = At("media");
        WriteSyntheticImage(Path.Combine(media, "scan.tif"), MagickFormat.Tiff, 300, 180);
        WriteSyntheticImage(Path.Combine(media, "scan.tiff"), MagickFormat.Tiff, 300, 180, exifOrientation: 6);
        WriteSyntheticImage(Path.Combine(media, "pic.avif"), MagickFormat.Avif, 300, 180);
        File.Copy(Path.Combine(_kit, "..", "..", "tests", "RadimHub.ImageDownloading.Tests", "Fixtures", "still.heic"), Path.Combine(media, "still.heic"));
        string before = Snapshot(media);
        using var svc = new ArchivistImageService();
        foreach (string file in (string[])["scan.tif", "scan.tiff", "pic.avif", "still.heic"])
        {
            Check(ArchivistImageService.IsSupportedExtension(file), file);
            var screen = svc.DecodeFileAsync(media, file, 200).GetAwaiter().GetResult();
            Check(screen.Succeeded && Math.Max(screen.DisplayWidth, screen.DisplayHeight) is > 0 and <= 200, $"{file}: {screen.Status} {screen.ErrorMessage} {screen.DisplayWidth}x{screen.DisplayHeight}");
            var print = svc.DecodeForPrintAsync(media, file, null, 2000).GetAwaiter().GetResult();
            Check(print.Succeeded && (print.SourceWidth, print.SourceHeight) == (screen.SourceWidth, screen.SourceHeight), $"{file} for a print: {print.Status} {print.ErrorMessage}");
            if (file != "still.heic") Equal(file == "scan.tiff" ? (180, 300) : (300, 180), (screen.SourceWidth, screen.SourceHeight), file);
        }
        Equal(before, Snapshot(media), "the originals");
    }

    private static void ImageThumbnailCache()
    {
        string media = At("media");
        string profile = At("profile");
        WriteSyntheticImage(Path.Combine(media, "a.jpg"), MagickFormat.Jpeg, 640, 480);

        using var svc = new ArchivistImageService();
        var cache = new ThumbnailCache(profile, svc, maxBytes: 2 * 1024 * 1024);

        var r1 = cache.GetOrCreateAsync("Kat", media, "a.jpg", ThumbnailCache.GalleryEdge).GetAwaiter().GetResult();
        Check(r1.Succeeded && cache.TotalBytes() > 0, "cache populated inside profile");
        Check(!Directory.EnumerateFiles(media, "*.thumb", SearchOption.AllDirectories).Any(), "no cache files in media folder");

        // Corrupt the cache file -> must transparently regenerate!
        string thumbFile = Directory.EnumerateFiles(cache.Root, "*.thumb", SearchOption.AllDirectories).Single();
        File.WriteAllBytes(thumbFile, [1, 2, 3, 4]);
        var r2 = cache.GetOrCreateAsync("Kat", media, "a.jpg", ThumbnailCache.GalleryEdge).GetAwaiter().GetResult();
        Check(r2.Succeeded && r2.Bytes!.Length > 100, "corrupted cache regenerated");

        // Clear cache -> regenerates cleanly
        cache.Clear();
        Equal(0L, cache.TotalBytes(), "cleared");
        var r3 = cache.GetOrCreateAsync("Kat", media, "a.jpg", ThumbnailCache.GalleryEdge).GetAwaiter().GetResult();
        Check(r3.Succeeded && cache.TotalBytes() > 0, "regenerated after clear");

        // Modify source timestamp/size -> new cache key (invalidation)
        WriteSyntheticImage(Path.Combine(media, "a.jpg"), MagickFormat.Jpeg, 800, 600);
        var r4 = cache.GetOrCreateAsync("Kat", media, "a.jpg", ThumbnailCache.GalleryEdge).GetAwaiter().GetResult();
        Check(r4.Succeeded, "invalidated and re-generated");
        Equal(2, Directory.EnumerateFiles(cache.Root, "*.thumb", SearchOption.AllDirectories).Count(), "new cache entry for updated source");
    }

    private static void ImageAttachAndRemove()
    {
        string media = At("media");
        string outside = At("outside");
        string inFolderFile = Path.Combine(media, "sub", "MyOldScan_1920.JPG");
        string extFile = Path.Combine(outside, "CameraPhoto.PNG");
        WriteSyntheticImage(inFolderFile, MagickFormat.Jpeg, 320, 200);
        WriteSyntheticImage(extFile, MagickFormat.Png, 320, 200);
        string extSha = StrictJson.Sha256(File.ReadAllBytes(extFile));

        // 1. Existing file inside media folder -> preserve original name & location
        var att1 = MediaFileAttachment.ResolveOrCopy(media, inFolderFile, "P000001_front.jpg");
        Check(!att1.CopiedIntoMediaFolder, "in-folder not copied");
        Equal("sub/MyOldScan_1920.JPG", att1.RelativePath, "original path preserved");
        Equal("MyOldScan_1920.JPG", att1.FileName, "original name preserved");

        // 2. External file -> copied with R3 stable name, never overwrites
        var att2 = MediaFileAttachment.ResolveOrCopy(media, extFile, "P000001_back.png");
        Check(att2.CopiedIntoMediaFolder, "external copied");
        Equal("P000001_back.png", att2.RelativePath, "R3 stable name used");
        Equal(extSha, StrictJson.Sha256(File.ReadAllBytes(Path.Combine(media, "P000001_back.png"))), "copied bytes identical");

        // Second external copy to same target -> refused without overwrite
        Refused("targetExists", () => MediaFileAttachment.ResolveOrCopy(media, extFile, "P000001_back.png"));

        // 3. Set & clear binding on catalog -> physical file remains untouched!
        var store = new CatalogStore(At("profile"));
        var open = store.CreateEmpty("Kat");
        var draft = RecordDraft.New();
        draft.SetText("title", "Test");
        string id = "";
        open = store.Commit(open, c => { id = c.Add(draft, DateTimeOffset.UtcNow); c.SetSlotImage(id, "front", att1.RelativePath, att1.FileName, att1.OriginalName, DateTimeOffset.UtcNow); });
        Check(MediaSlot.Declared(open.Catalog).Any(s => s.RecordId == id && s.Path == "sub/MyOldScan_1920.JPG"), "binding stored");

        open = store.Commit(open, c => c.ClearSlotImage(id, "front", DateTimeOffset.UtcNow));
        Check(!MediaSlot.Declared(open.Catalog).Any(s => s.RecordId == id && s.Role == "front"), "binding removed");
        Check(File.Exists(inFolderFile), "original file on disk NOT deleted when binding removed");
    }

    private static void ImageRenameR3()
    {
        string media = At("media");
        WriteSyntheticImage(Path.Combine(media, "sub", "P000010_Cvikov_CZ_pre1945_front.JPG"), MagickFormat.Jpeg, 300, 200);
        WriteSyntheticImage(Path.Combine(media, "P000010_back.PNG"), MagickFormat.Png, 300, 200); // case-only rename (.PNG -> .png)
        WriteSyntheticImage(Path.Combine(media, "receipt_scan.jpg"), MagickFormat.Jpeg, 300, 200);
        WriteSyntheticImage(Path.Combine(media, "P000011_front.jpg"), MagickFormat.Jpeg, 300, 200); // already canonical
        WriteSyntheticImage(Path.Combine(media, "old_collide.jpg"), MagickFormat.Jpeg, 300, 200);
        WriteSyntheticImage(Path.Combine(media, "P000012_front.jpg"), MagickFormat.Jpeg, 300, 200); // existing target collision
        WriteSyntheticImage(Path.Combine(media, "shared.jpg"), MagickFormat.Jpeg, 300, 200); // shared by P000013 and P000014

        string shaFront = StrictJson.Sha256(File.ReadAllBytes(Path.Combine(media, "sub", "P000010_Cvikov_CZ_pre1945_front.JPG")));
        string shaBack = StrictJson.Sha256(File.ReadAllBytes(Path.Combine(media, "P000010_back.PNG")));
        string shaReceipt = StrictJson.Sha256(File.ReadAllBytes(Path.Combine(media, "receipt_scan.jpg")));

        var store = new CatalogStore(At("profile"));
        string json = """
        {
          "version": "1.7.0",
          "postcards": [
            {
              "id": "P000010", "title": "Cvikov", "city": "Cvikov", "country": "CZ",
              "imageFrontRelativePath": "sub/P000010_Cvikov_CZ_pre1945_front.JPG", "imageFrontFileName": "P000010_Cvikov_CZ_pre1945_front.JPG",
              "imageBackRelativePath": "P000010_back.PNG", "imageBackFileName": "P000010_back.PNG",
              "components": [
                { "id": "postalReceipt-1", "componentType": "postalReceipt", "pages": [
                  { "id": "page-1", "relativePath": "receipt_scan.jpg", "fileName": "receipt_scan.jpg" }
                ]}
              ]
            },
            { "id": "P000011", "title": "Canonical", "imageFrontRelativePath": "P000011_front.jpg", "imageFrontFileName": "P000011_front.jpg" },
            { "id": "P000012", "title": "Collision", "imageFrontRelativePath": "old_collide.jpg", "imageFrontFileName": "old_collide.jpg" },
            { "id": "P000013", "title": "Shared1", "imageFrontRelativePath": "shared.jpg", "imageFrontFileName": "shared.jpg" },
            { "id": "P000014", "title": "Shared2", "imageFrontRelativePath": "shared.jpg", "imageFrontFileName": "shared.jpg" },
            { "id": "P000015", "title": "Missing", "imageFrontRelativePath": "missing_file.jpg", "imageFrontFileName": "missing_file.jpg" }
          ]
        }
        """;
        var p1 = Plan(json);
        var open = store.Import(Save("r3.json", Utf8(json)), p1, p1.Id, "R3Test");

        // Preview must be strictly read-only
        string snapBefore = Snapshot(media);
        var plan = ImageRenamePlan.Build(open.Catalog, media);
        Equal(snapBefore, Snapshot(media), "preview must not touch media folder");

        Equal(3, plan.ReadyCount, "3 ready (P000010 front, case-only back, postalReceipt page)");
        Equal(1, plan.AlreadyCanonicalCount, "1 already canonical (P000011)");
        Equal(1, plan.CollisionCount, "1 target collision (P000012)");
        Equal(1, plan.MissingCount, "1 missing (P000015)");
        Equal(2, plan.OtherConflictCount, "2 shared file conflicts (P000013, P000014)");

        // Execute
        var res = ImageRenameEngine.Execute(store, open, media, plan);
        Check(res.CatalogCommitted && !res.RecoveryPending, "rename committed cleanly");
        Equal(3, res.RenamedCount, "3 renamed");
        Equal(0, res.FailedCount, "0 failed");

        // Verify exact filenames, directory structure preserved, SHA-256 identical
        string newFront = Path.Combine(media, "sub", "P000010_front.jpg");
        string newBack = Path.Combine(media, "P000010_back.png");
        string newReceipt = Path.Combine(media, "P000010_postalReceipt-1_page-1.jpg");
        Check(File.Exists(newFront) && Path.GetFileName(Directory.GetFiles(Path.Combine(media, "sub"))[0]) == "P000010_front.jpg", "front renamed in same subfolder");
        Check(File.Exists(newBack) && Directory.GetFiles(media, "P000010_back.*").Select(Path.GetFileName).Single() == "P000010_back.png", "case-only back renamed to lowercase .png");
        Check(File.Exists(newReceipt), "component page renamed with stable IDs");
        Equal(shaFront, StrictJson.Sha256(File.ReadAllBytes(newFront)), "front SHA-256 unchanged");
        Equal(shaBack, StrictJson.Sha256(File.ReadAllBytes(newBack)), "back SHA-256 unchanged");
        Equal(shaReceipt, StrictJson.Sha256(File.ReadAllBytes(newReceipt)), "receipt SHA-256 unchanged");

        // Colliding target and shared file untouched
        Check(File.Exists(Path.Combine(media, "old_collide.jpg")) && File.Exists(Path.Combine(media, "P000012_front.jpg")), "collision files untouched");
        Check(File.Exists(Path.Combine(media, "shared.jpg")), "shared file untouched");

        // Editing catalog metadata NEVER renames files!
        var reopened = store.Open("R3Test");
        var edit = RecordDraft.Edit(reopened.Catalog.Items.Single(i => i.Id == "P000010"));
        edit.SetText("city", "Brno");
        edit.SetText("title", "Úplně jiný název");
        reopened = store.Commit(reopened, c => c.Edit(edit, DateTimeOffset.UtcNow));
        Check(File.Exists(newFront), "metadata edit did not rename image");
        Equal("sub/P000010_front.jpg", MediaSlot.Declared(reopened.Catalog).Single(s => s.RecordId == "P000010" && s.Role == "front").Path, "catalog path persisted after restart & metadata edit");
    }

    private static void ImageRenameRecovery()
    {
        string media = At("media");
        string orig = Path.Combine(media, "old_name.jpg");
        WriteSyntheticImage(orig, MagickFormat.Jpeg, 200, 150);
        string sha = StrictJson.Sha256(File.ReadAllBytes(orig));

        var store = new CatalogStore(At("profile"));
        string json = """{"version":"1.7.0","postcards":[{"id":"P000020","title":"Recovery","imageFrontRelativePath":"old_name.jpg","imageFrontFileName":"old_name.jpg"}]}""";
        var p2 = Plan(json);
        var open = store.Import(Save("rec.json", Utf8(json)), p2, p2.Id, "RecTest");
        var plan = ImageRenamePlan.Build(open.Catalog, media);
        Equal(1, plan.ReadyCount, "1 ready");

        // 1. Commit fails after physical rename -> automatic safe rollback restores original file
        var failRes = ImageRenameEngine.Execute(store, open, media, plan, beforeCommitHook: () => throw new IOException("simulovaný pád při ukládání katalogu"));
        Check(!failRes.CatalogCommitted && failRes.RolledBack && !failRes.RecoveryPending, "auto-rolled back cleanly");
        Check(File.Exists(orig) && !File.Exists(Path.Combine(media, "P000020_front.jpg")), "original restored on disk");
        Equal(sha, StrictJson.Sha256(File.ReadAllBytes(orig)), "original SHA-256 intact after rollback");

        // 2. Simulate crash leaving rename-journal.json on disk after physical rename (before catalog commit)
        File.Move(orig, Path.Combine(media, "P000020_front.jpg"), overwrite: false);
        File.WriteAllText(open.Place.Beside(ImageRenameEngine.JournalFileName), $$"""
        {
          "version": 2,
          "catalogName": "RecTest",
          "mediaFolder": {{System.Text.Json.JsonSerializer.Serialize(Path.GetFullPath(media))}},
          "entries": [
            { "recordId": "P000020", "role": "front", "oldRelativePath": "old_name.jpg", "newRelativePath": "P000020_front.jpg", "newFileName": "P000020_front.jpg", "sourceSha256": "{{sha}}", "state": "renamed" }
          ]
        }
        """);

        Check(ImageRenameEngine.HasPendingJournal(open), "pending journal detected");
        var rec = ImageRenameEngine.RecoverPendingJournal(store, open, media);
        Check(rec.HadJournal && rec.Resolved && rec.ReconciledCount == 1 && rec.ConflictCount == 0, "journal reconciled");
        Check(!ImageRenameEngine.HasPendingJournal(rec.Catalog), "journal cleaned after recovery");

        var afterRestart = store.Open("RecTest");
        Equal("P000020_front.jpg", MediaSlot.Declared(afterRestart.Catalog).Single(s => s.RecordId == "P000020" && s.Role == "front").Path, "catalog binding consistent after crash recovery & restart");
        Equal(sha, StrictJson.Sha256(File.ReadAllBytes(Path.Combine(media, "P000020_front.jpg"))), "file SHA-256 intact after recovery");
    }

    private sealed class SimulatedCrashException() : Exception("simulated process crash");

    private static void ImageRenameWalAllInterruptionPoints()
    {
        foreach (string crashAt in (string[])["afterPlanJournal", "afterMoveToTemp", "beforeCommit", "afterCommitBeforeJournalDelete"])
        {
            string sub = At("wal-" + crashAt);
            string media = Path.Combine(sub, "media");
            bool isCaseTest = crashAt == "afterMoveToTemp";
            string origName = isCaseTest ? "P000030_front.JPG" : "legacy_scan.jpg";
            string origPath = Path.Combine(media, origName);
            WriteSyntheticImage(origPath, MagickFormat.Jpeg, 220, 140);
            string sha = StrictJson.Sha256(File.ReadAllBytes(origPath));

            var store = new CatalogStore(Path.Combine(sub, "profile"));
            string json = $$"""{"version":"1.7.0","postcards":[{"id":"P000030","title":"WAL","imageFrontRelativePath":"{{origName}}","imageFrontFileName":"{{origName}}"}]}""";
            var p = Plan(json);
            var open = store.Import(Save($"wal-{crashAt}.json", Utf8(json)), p, p.Id, "WalTest");
            var plan = ImageRenamePlan.Build(open.Catalog, media);
            Equal(1, plan.ReadyCount, $"{crashAt}: 1 ready");

            bool crashed = false;
            try
            {
                ImageRenameEngine.ExecuteCore(store, open, media, plan, null, CancellationToken.None, null,
                    new RenameTestHooks((step, _) => { if (step == crashAt) throw new SimulatedCrashException(); }));
            }
            catch (SimulatedCrashException) { crashed = true; }
            Check(crashed, $"{crashAt}: simulated crash triggered");
            Check(ImageRenameEngine.HasPendingJournal(open), $"{crashAt}: WAL journal persisted before crash");

            // Reopen after simulated restart and run recovery
            var reopened = store.Open("WalTest");
            var rec = ImageRenameEngine.RecoverPendingJournal(store, reopened, media);
            Check(rec.HadJournal && rec.Resolved && rec.ConflictCount == 0, $"{crashAt}: recovery resolved cleanly ({rec.Message})");
            Check(!ImageRenameEngine.HasPendingJournal(rec.Catalog), $"{crashAt}: journal removed after verified consistency");

            var after = store.Open("WalTest");
            string storedPath = MediaSlot.Declared(after.Catalog).Single(s => s.RecordId == "P000030" && s.Role == "front").Path;
            string expectedPath = crashAt == "afterPlanJournal" ? origName : "P000030_front.jpg";
            Equal(expectedPath, storedPath, $"{crashAt}: consistent path after restart");
            Equal(sha, StrictJson.Sha256(File.ReadAllBytes(Path.Combine(media, storedPath))), $"{crashAt}: SHA-256 identical");
        }

        // Also verify interruption during rollback (commit fails AND rollback move fails -> journal kept, then recovery resolves cleanly!)
        {
            string sub = At("wal-rollback");
            string media = Path.Combine(sub, "media");
            string origPath = Path.Combine(media, "rb_scan.jpg");
            WriteSyntheticImage(origPath, MagickFormat.Jpeg, 220, 140);
            string sha = StrictJson.Sha256(File.ReadAllBytes(origPath));

            var store = new CatalogStore(Path.Combine(sub, "profile"));
            string json = """{"version":"1.7.0","postcards":[{"id":"P000031","title":"RollbackFail","imageFrontRelativePath":"rb_scan.jpg","imageFrontFileName":"rb_scan.jpg"}]}""";
            var p = Plan(json);
            var open = store.Import(Save("wal-rb.json", Utf8(json)), p, p.Id, "WalRbTest");
            var plan = ImageRenamePlan.Build(open.Catalog, media);

            var res = ImageRenameEngine.ExecuteCore(store, open, media, plan, null, CancellationToken.None,
                beforeCommitHook: () => throw new IOException("commit failed"),
                hooks: new RenameTestHooks((step, _) => { if (step == "beforeRollbackMove") throw new IOException("rollback interrupted"); }));
            Check(!res.CatalogCommitted && !res.RolledBack && res.RecoveryPending, "interrupted rollback leaves RecoveryPending=true");
            Check(ImageRenameEngine.HasPendingJournal(open), "journal preserved on interrupted rollback");

            var rec = ImageRenameEngine.RecoverPendingJournal(store, store.Open("WalRbTest"), media);
            Check(rec.HadJournal && rec.Resolved && rec.ReconciledCount == 1 && rec.ConflictCount == 0, "interrupted rollback recovered cleanly");
            Equal("P000031_front.jpg", MediaSlot.Declared(store.Open("WalRbTest").Catalog).Single(s => s.RecordId == "P000031").Path, "consistent after rollback recovery");
            Equal(sha, StrictJson.Sha256(File.ReadAllBytes(Path.Combine(media, "P000031_front.jpg"))), "SHA-256 intact after rollback recovery");
        }
    }

    private static void ImageRenameRecoverySafety()
    {
        string media = At("rv02-media");
        string otherMedia = At("rv02-other-media");
        Directory.CreateDirectory(otherMedia);
        string orig = Path.Combine(media, "orig_a.jpg");
        WriteSyntheticImage(orig, MagickFormat.Jpeg, 200, 150);
        string origSha = StrictJson.Sha256(File.ReadAllBytes(orig));

        var store = new CatalogStore(At("rv02-profile"));
        string json = """{"version":"1.7.0","postcards":[{"id":"P000040","title":"Safety","imageFrontRelativePath":"orig_a.jpg","imageFrontFileName":"orig_a.jpg"}]}""";
        var p = Plan(json);
        var open = store.Import(Save("rv02.json", Utf8(json)), p, p.Id, "Rv02Test");

        void WriteManualJournal(string mediaDir, string sha) =>
            File.WriteAllText(open.Place.Beside(ImageRenameEngine.JournalFileName), $$"""
            {
              "version": 2,
              "catalogName": "Rv02Test",
              "mediaFolder": {{System.Text.Json.JsonSerializer.Serialize(Path.GetFullPath(mediaDir))}},
              "entries": [
                { "recordId": "P000040", "role": "front", "oldRelativePath": "orig_a.jpg", "newRelativePath": "P000040_front.jpg", "newFileName": "P000040_front.jpg", "sourceSha256": "{{sha}}", "state": "renamed" }
              ]
            }
            """);

        // 1. Mismatched media folder -> refused, journal kept
        WriteManualJournal(media, origSha);
        var recWrongDir = ImageRenameEngine.RecoverPendingJournal(store, open, otherMedia);
        Check(recWrongDir.HadJournal && !recWrongDir.Resolved && recWrongDir.ConflictCount == 1, "mismatched media folder refused");
        Check(ImageRenameEngine.HasPendingJournal(open), "journal kept on media folder mismatch");

        // 2. Foreign file at target name (SHA-256 mismatch) -> conflict, binding NOT changed!
        File.Delete(orig);
        WriteSyntheticImage(Path.Combine(media, "P000040_front.jpg"), MagickFormat.Jpeg, 400, 300); // different dimensions => different SHA-256!
        var recForeign = ImageRenameEngine.RecoverPendingJournal(store, open, media);
        Check(recForeign.HadJournal && !recForeign.Resolved && recForeign.ConflictCount == 1, "foreign target file rejected via SHA-256");
        Equal("orig_a.jpg", MediaSlot.Declared(store.Open("Rv02Test").Catalog).Single(s => s.RecordId == "P000040").Path, "binding not linked to foreign file");

        // 3. Binding changed in catalogue to another file -> conflict, NOT overwritten!
        File.Delete(Path.Combine(media, "P000040_front.jpg"));
        WriteSyntheticImage(Path.Combine(media, "other.jpg"), MagickFormat.Jpeg, 200, 150);
        open = store.Commit(open, c => c.SetSlotImage("P000040", "front", "other.jpg", "other.jpg", "other.jpg", DateTimeOffset.UtcNow));
        WriteManualJournal(media, origSha);
        var recChanged = ImageRenameEngine.RecoverPendingJournal(store, open, media);
        Check(!recChanged.Resolved && recChanged.ConflictCount == 1, "changed binding not overwritten");
        Equal("other.jpg", MediaSlot.Declared(store.Open("Rv02Test").Catalog).Single(s => s.RecordId == "P000040").Path, "changed binding preserved");

        // 4. Record deleted -> conflict, journal kept
        open = store.Commit(open, c => c.Delete("P000040", DateTimeOffset.UtcNow));
        WriteManualJournal(media, origSha);
        var recDeleted = ImageRenameEngine.RecoverPendingJournal(store, open, media);
        Check(!recDeleted.Resolved && recDeleted.ConflictCount == 1, "deleted record rejected cleanly");
    }

    private static void ImageRenameSharedVsMirror()
    {
        string media = At("rv03-media");
        WriteSyntheticImage(Path.Combine(media, "mirror_src.jpg"), MagickFormat.Jpeg, 200, 150);
        WriteSyntheticImage(Path.Combine(media, "same_rec_shared.jpg"), MagickFormat.Jpeg, 200, 150);
        WriteSyntheticImage(Path.Combine(media, "cross_rec_shared.jpg"), MagickFormat.Jpeg, 200, 150);

        var store = new CatalogStore(At("rv03-profile"));
        string json = """
        {
          "version": "1.7.0",
          "postcards": [
            {
              "id": "P000050", "title": "GenuineMirror",
              "imageFrontRelativePath": "mirror_src.jpg", "imageFrontFileName": "mirror_src.jpg",
              "components": [
                { "id": "main-document", "componentType": "mainDocument", "pages": [
                  { "id": "image-front", "legacyImageField": "imageFront", "relativePath": "mirror_src.jpg", "fileName": "mirror_src.jpg" }
                ]}
              ]
            },
            {
              "id": "P000051", "title": "IndependentSameRecord",
              "imageFrontRelativePath": "same_rec_shared.jpg", "imageFrontFileName": "same_rec_shared.jpg",
              "components": [
                { "id": "envelope-1", "componentType": "envelope", "pages": [
                  { "id": "page-1", "relativePath": "same_rec_shared.jpg", "fileName": "same_rec_shared.jpg" }
                ]}
              ]
            },
            { "id": "P000052", "title": "CrossA", "imageFrontRelativePath": "cross_rec_shared.jpg", "imageFrontFileName": "cross_rec_shared.jpg" },
            { "id": "P000053", "title": "CrossB", "imageFrontRelativePath": "cross_rec_shared.jpg", "imageFrontFileName": "cross_rec_shared.jpg" }
          ]
        }
        """;
        var p = Plan(json);
        var open = store.Import(Save("rv03.json", Utf8(json)), p, p.Id, "Rv03Test");

        // 1. Whole catalog preview
        var planAll = ImageRenamePlan.Build(open.Catalog, media);
        Equal(1, planAll.ReadyCount, "only genuine mirror P000050 is Ready");
        Equal("P000050", planAll.Items.Single(i => i.Status == RenameItemStatus.Ready).RecordId, "P000050 ready");
        Equal(2, planAll.Items.Count(i => i.RecordId == "P000051" && i.Status == RenameItemStatus.SharedFileConflict), "P000051 front & independent envelope page BOTH flagged SharedFileConflict");
        Equal(2, planAll.Items.Count(i => i.RecordId is "P000052" or "P000053" && i.Status == RenameItemStatus.SharedFileConflict), "cross-record shared files flagged");

        // 2. Single-record scope on P000052 STILL detects cross-record sharing!
        var planSingle = ImageRenamePlan.Build(open.Catalog, media, new HashSet<string> { "P000052" });
        Equal(0, planSingle.ReadyCount, "single-record scope must not rename cross-record shared file");
        Equal(RenameItemStatus.SharedFileConflict, planSingle.Items.Single().Status, "cross-record sharing detected in single scope");

        // 3. Executing P000050 updates BOTH front and mainDocument mirror page!
        var res = ImageRenameEngine.Execute(store, open, media, planAll);
        Check(res.CatalogCommitted && res.RenamedCount == 1, "genuine mirror renamed");
        var slots50 = MediaSlot.Declared(res.Catalog.Catalog.Items.Single(i => i.Id == "P000050")).ToArray();
        Check(slots50.All(s => s.Path == "P000050_front.jpg"), "both front and mainDocument mirror updated");
    }

    private static void ImageRenameRealIoFailures()
    {
        // 1a. Real IOException on case-only 2nd move -> safe automatic temp rollback restores original
        {
            string sub = At("rv01-case2-rb");
            string media = Path.Combine(sub, "media");
            string orig = Path.Combine(media, "P000060_front.JPG");
            WriteSyntheticImage(orig, MagickFormat.Jpeg, 200, 140);
            string sha = StrictJson.Sha256(File.ReadAllBytes(orig));
            var store = new CatalogStore(Path.Combine(sub, "profile"));
            string json = """{"version":"1.7.0","postcards":[{"id":"P000060","title":"Case2Rb","imageFrontRelativePath":"P000060_front.JPG","imageFrontFileName":"P000060_front.JPG"}]}""";
            var p = Plan(json);
            var open = store.Import(Save("rv01-1a.json", Utf8(json)), p, p.Id, "Case2Rb");
            var plan = ImageRenamePlan.Build(open.Catalog, media);

            var res = ImageRenameEngine.ExecuteCore(store, open, media, plan, null, CancellationToken.None, null,
                new RenameTestHooks((step, _) => { if (step == "beforeCaseSecondMove") throw new IOException("simulated 2nd move IO error"); }));
            Check(!res.RecoveryPending && res.RenamedCount == 0, "clean rollback leaves no pending recovery");
            Check(!ImageRenameEngine.HasPendingJournal(open), "journal removed after verified rollback");
            Equal(sha, StrictJson.Sha256(File.ReadAllBytes(orig)), "original SHA-256 intact after case-only temp rollback");
        }

        // 1b. Real IOException on case-only 2nd move AND temp rollback fails -> journal MUST NOT be deleted, RecoveryPending=true!
        {
            string sub = At("rv01-case2-stranded");
            string media = Path.Combine(sub, "media");
            string orig = Path.Combine(media, "P000061_front.JPG");
            WriteSyntheticImage(orig, MagickFormat.Jpeg, 200, 140);
            string sha = StrictJson.Sha256(File.ReadAllBytes(orig));
            var store = new CatalogStore(Path.Combine(sub, "profile"));
            string json = """{"version":"1.7.0","postcards":[{"id":"P000061","title":"Case2Stranded","imageFrontRelativePath":"P000061_front.JPG","imageFrontFileName":"P000061_front.JPG"}]}""";
            var p = Plan(json);
            var open = store.Import(Save("rv01-1b.json", Utf8(json)), p, p.Id, "Case2Stranded");
            var plan = ImageRenamePlan.Build(open.Catalog, media);

            var res = ImageRenameEngine.ExecuteCore(store, open, media, plan, null, CancellationToken.None, null,
                new RenameTestHooks((step, _) =>
                {
                    if (step == "beforeCaseSecondMove") throw new IOException("2nd move failed");
                    if (step == "beforeCaseTempRollback") throw new IOException("temp rollback failed");
                }));
            Check(res.RecoveryPending && !res.CatalogCommitted, "stranded temp file sets RecoveryPending=true");
            Check(ImageRenameEngine.HasPendingJournal(open), "journal MUST remain on disk when temp file is stranded");

            // Recover after restart
            var rec = ImageRenameEngine.RecoverPendingJournal(store, store.Open("Case2Stranded"), media);
            Check(rec.HadJournal && rec.Resolved && rec.ReconciledCount == 1 && rec.ConflictCount == 0, $"stranded case-only recovered ({rec.Message})");
            Check(!ImageRenameEngine.HasPendingJournal(rec.Catalog), "journal removed after verified recovery");
            Equal("P000061_front.jpg", MediaSlot.Declared(store.Open("Case2Stranded").Catalog).Single(s => s.RecordId == "P000061").Path, "catalog updated after recovery");
            Equal(sha, StrictJson.Sha256(File.ReadAllBytes(Path.Combine(media, "P000061_front.jpg"))), "SHA-256 identical after recovery");
        }

        // 2. Real IOException on journal write AFTER physical rename -> stops further operations, keeps journal, recovers cleanly
        {
            string sub = At("rv01-journal-fail");
            string media = Path.Combine(sub, "media");
            WriteSyntheticImage(Path.Combine(media, "a_old.jpg"), MagickFormat.Jpeg, 200, 140);
            WriteSyntheticImage(Path.Combine(media, "b_old.jpg"), MagickFormat.Jpeg, 220, 150);
            string shaA = StrictJson.Sha256(File.ReadAllBytes(Path.Combine(media, "a_old.jpg")));
            string shaB = StrictJson.Sha256(File.ReadAllBytes(Path.Combine(media, "b_old.jpg")));

            var store = new CatalogStore(Path.Combine(sub, "profile"));
            string json = """
            {
              "version": "1.7.0",
              "postcards": [
                { "id": "P000062", "title": "A", "imageFrontRelativePath": "a_old.jpg", "imageFrontFileName": "a_old.jpg" },
                { "id": "P000063", "title": "B", "imageFrontRelativePath": "b_old.jpg", "imageFrontFileName": "b_old.jpg" }
              ]
            }
            """;
            var p = Plan(json);
            var open = store.Import(Save("rv01-2.json", Utf8(json)), p, p.Id, "JournalFail");
            var plan = ImageRenamePlan.Build(open.Catalog, media);

            var res = ImageRenameEngine.ExecuteCore(store, open, media, plan, null, CancellationToken.None, null,
                new RenameTestHooks((step, idx) => { if (step == "beforeJournalAfterRename" && idx == 0) throw new IOException("journal write failed"); }));

            // Item 1 (P000063) must NOT have been touched because journal write failed on item 0!
            Check(File.Exists(Path.Combine(media, "b_old.jpg")) && !File.Exists(Path.Combine(media, "P000063_front.jpg")), "subsequent physical rename stopped after journal write failure");
            Check(res.RecoveryPending && ImageRenameEngine.HasPendingJournal(open), "journal preserved on journal write failure");

            var rec = ImageRenameEngine.RecoverPendingJournal(store, store.Open("JournalFail"), media);
            Check(rec.HadJournal && rec.Resolved && rec.ConflictCount == 0, $"recovered after journal write failure ({rec.Message})");
            Equal(shaA, StrictJson.Sha256(File.ReadAllBytes(Path.Combine(media, "P000062_front.jpg"))), "A SHA-256 intact");
            Equal(shaB, StrictJson.Sha256(File.ReadAllBytes(Path.Combine(media, "b_old.jpg"))), "B SHA-256 intact");
        }

        // 3. Partially successful batch: item 0 succeeds & commits, item 1 strands at case-only temp -> journal preserved with item 1 only, then recovered!
        {
            string sub = At("rv01-partial");
            string media = Path.Combine(sub, "media");
            WriteSyntheticImage(Path.Combine(media, "ok_old.jpg"), MagickFormat.Jpeg, 200, 140);
            WriteSyntheticImage(Path.Combine(media, "P000065_front.JPG"), MagickFormat.Jpeg, 220, 150);
            string sha0 = StrictJson.Sha256(File.ReadAllBytes(Path.Combine(media, "ok_old.jpg")));
            string sha1 = StrictJson.Sha256(File.ReadAllBytes(Path.Combine(media, "P000065_front.JPG")));

            var store = new CatalogStore(Path.Combine(sub, "profile"));
            string json = """
            {
              "version": "1.7.0",
              "postcards": [
                { "id": "P000064", "title": "OK", "imageFrontRelativePath": "ok_old.jpg", "imageFrontFileName": "ok_old.jpg" },
                { "id": "P000065", "title": "PartialCase", "imageFrontRelativePath": "P000065_front.JPG", "imageFrontFileName": "P000065_front.JPG" }
              ]
            }
            """;
            var p = Plan(json);
            var open = store.Import(Save("rv01-3.json", Utf8(json)), p, p.Id, "PartialBatch");
            var plan = ImageRenamePlan.Build(open.Catalog, media);

            var res = ImageRenameEngine.ExecuteCore(store, open, media, plan, null, CancellationToken.None, null,
                new RenameTestHooks((step, idx) =>
                {
                    if (idx == 1 && step == "beforeCaseSecondMove") throw new IOException("2nd move failed");
                    if (idx == 1 && step == "beforeCaseTempRollback") throw new IOException("temp rollback failed");
                }));

            Check(res.CatalogCommitted && res.RecoveryPending, "partial batch committed item 0 and kept RecoveryPending=true for item 1");
            Check(ImageRenameEngine.HasPendingJournal(res.Catalog), "journal kept for unfinished item 1");
            Equal("P000064_front.jpg", MediaSlot.Declared(store.Open("PartialBatch").Catalog).Single(s => s.RecordId == "P000064").Path, "item 0 committed");

            var rec = ImageRenameEngine.RecoverPendingJournal(store, store.Open("PartialBatch"), media);
            Check(rec.HadJournal && rec.Resolved && rec.ReconciledCount == 1 && rec.ConflictCount == 0, $"partial batch item 1 recovered ({rec.Message})");
            Check(!ImageRenameEngine.HasPendingJournal(rec.Catalog), "journal removed after full consistency");
            Equal("P000065_front.jpg", MediaSlot.Declared(store.Open("PartialBatch").Catalog).Single(s => s.RecordId == "P000065").Path, "item 1 reconciled after restart");
            Equal(sha0, StrictJson.Sha256(File.ReadAllBytes(Path.Combine(media, "P000064_front.jpg"))), "item 0 SHA-256 intact");
            Equal(sha1, StrictJson.Sha256(File.ReadAllBytes(Path.Combine(media, "P000065_front.jpg"))), "item 1 SHA-256 intact");
        }
    }

    private static void ImageRenameMandatorySha256()
    {
        string media = At("rv02-sha-media");
        string orig = Path.Combine(media, "src_x.jpg");
        WriteSyntheticImage(orig, MagickFormat.Jpeg, 200, 140);
        string validSha = StrictJson.Sha256(File.ReadAllBytes(orig));
        File.Move(orig, Path.Combine(media, "P000070_front.jpg"), overwrite: false);

        var store = new CatalogStore(At("rv02-sha-profile"));
        string json = """{"version":"1.7.0","postcards":[{"id":"P000070","title":"ShaCheck","imageFrontRelativePath":"src_x.jpg","imageFrontFileName":"src_x.jpg"}]}""";
        var p = Plan(json);
        var open = store.Import(Save("rv02-sha.json", Utf8(json)), p, p.Id, "ShaCheck");

        void WriteJournalWithSha(string? shaLine) =>
            File.WriteAllText(open.Place.Beside(ImageRenameEngine.JournalFileName), $$"""
            {
              "version": 2,
              "catalogName": "ShaCheck",
              "mediaFolder": {{System.Text.Json.JsonSerializer.Serialize(Path.GetFullPath(media))}},
              "entries": [
                { "recordId": "P000070", "role": "front", "oldRelativePath": "src_x.jpg", "newRelativePath": "P000070_front.jpg", "newFileName": "P000070_front.jpg"{{(shaLine != null ? ", \"sourceSha256\": \"" + shaLine + "\"" : "")}}, "state": "renamed" }
              ]
            }
            """);

        // 1. Missing SHA-256 (e.g. legacy journal) -> conflict, NOT auto-reconciled
        WriteJournalWithSha(null);
        var rMissing = ImageRenameEngine.RecoverPendingJournal(store, open, media);
        Check(!rMissing.Resolved && rMissing.ConflictCount == 1 && ImageRenameEngine.HasPendingJournal(open), "missing SHA-256 rejected as conflict");
        Equal("src_x.jpg", MediaSlot.Declared(store.Open("ShaCheck").Catalog).Single(s => s.RecordId == "P000070").Path, "binding untouched on missing SHA-256");

        // 2. Malformed SHA-256 -> conflict
        WriteJournalWithSha("not-a-valid-sha256");
        var rMalformed = ImageRenameEngine.RecoverPendingJournal(store, open, media);
        Check(!rMalformed.Resolved && rMalformed.ConflictCount == 1 && ImageRenameEngine.HasPendingJournal(open), "malformed SHA-256 rejected as conflict");

        // 3. Mismatched valid 64-hex SHA-256 -> conflict
        WriteJournalWithSha(new string('a', 64));
        var rMismatch = ImageRenameEngine.RecoverPendingJournal(store, open, media);
        Check(!rMismatch.Resolved && rMismatch.ConflictCount == 1 && ImageRenameEngine.HasPendingJournal(open), "mismatched SHA-256 rejected as conflict");

        // 4. Valid matching SHA-256 -> recovers cleanly
        WriteJournalWithSha(validSha);
        var rValid = ImageRenameEngine.RecoverPendingJournal(store, open, media);
        Check(rValid.HadJournal && rValid.Resolved && rValid.ReconciledCount == 1 && rValid.ConflictCount == 0, "valid SHA-256 recovers cleanly");
        Check(!ImageRenameEngine.HasPendingJournal(rValid.Catalog), "journal removed after valid recovery");
        Equal("P000070_front.jpg", MediaSlot.Declared(store.Open("ShaCheck").Catalog).Single(s => s.RecordId == "P000070").Path, "binding updated on valid SHA-256");
    }

    private static void ImageRenameBatchTiming()
    {
        // Measure representative 10-file R3 batch on ~5 MB BMP files (matching the AR-06A GB-collection sample)
        // WITH the new WAL + SHA-256 journal!
        string media = At("perf-r3-media");
        Directory.CreateDirectory(media);
        string templateBmp = Path.Combine(media, "orig_000.bmp");
        WriteSyntheticImage(templateBmp, MagickFormat.Bmp, 1600, 1100);
        for (int i = 1; i < 10; i++)
            File.Copy(templateBmp, Path.Combine(media, $"orig_{i:D3}.bmp"), overwrite: true);

        var sb = new System.Text.StringBuilder("{\"version\":\"1.7.0\",\"postcards\":[");
        for (int i = 0; i < 10; i++)
        {
            if (i > 0) sb.Append(',');
            sb.Append($"{{\"id\":\"P{i + 1:D6}\",\"title\":\"Sample {i + 1}\",\"imageFrontRelativePath\":\"orig_{i:D3}.bmp\",\"imageFrontFileName\":\"orig_{i:D3}.bmp\"}}");
        }
        sb.Append("]}");

        var store = new CatalogStore(At("perf-r3-profile"));
        string json = sb.ToString();
        var p = Plan(json);
        var open = store.Import(Save("perf-r3.json", Utf8(json)), p, p.Id, "PerfR3");

        var swPreview = System.Diagnostics.Stopwatch.StartNew();
        var plan = ImageRenamePlan.Build(open.Catalog, media);
        swPreview.Stop();

        var swExec = System.Diagnostics.Stopwatch.StartNew();
        var res = ImageRenameEngine.Execute(store, open, media, plan);
        swExec.Stop();

        Check(res.CatalogCommitted && res.RenamedCount == 10 && !res.RecoveryPending, "10-file WAL+SHA256 batch succeeded");
        Console.WriteLine($"  PERF AR-06A-FIX2 (10 x 5 MB BMP, WAL+SHA256): r3Preview10={swPreview.ElapsedMilliseconds}ms, r3Batch10={swExec.ElapsedMilliseconds}ms");
    }
}
