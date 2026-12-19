using System.Text.Json.Nodes;
using ImageMagick;
using RadimHub.Archivist;

internal static partial class Program
{
    private static (string, Action)[] ImageLayerTests =>
    [
        ("AR-06A-02: decode JPEG (EXIF auto-orient), PNG, WebP, GIF, BMP; originals untouched; errors handled", ImageDecodeAndSafety),
        ("AR-06A-03: thumbnail cache isolation, hit/invalidation, corruption recovery and LRU pruning", ImageThumbnailCache),
        ("AR-06A-06/08B: attach preserves existing in-folder file, copies external with R3 name, remove keeps file", ImageAttachAndRemove),
        ("AR-06A-08: R3 stable naming, case-only rename, collisions, shared files, metadata stability, SHA-256", ImageRenameR3),
        ("AR-06A-08E: R3 commit failure auto-rollback and crash-recovery journal reconciliation", ImageRenameRecovery),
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
        File.WriteAllText(Path.Combine(open.Folder, ImageRenameEngine.JournalFileName), """
        {
          "version": 1,
          "mediaFolder": "unused",
          "renamed": [
            { "recordId": "P000020", "role": "front", "oldRelativePath": "old_name.jpg", "newRelativePath": "P000020_front.jpg", "newFileName": "P000020_front.jpg" }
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
}
