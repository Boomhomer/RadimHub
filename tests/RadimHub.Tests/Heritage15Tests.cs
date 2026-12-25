using System.Diagnostics;
using System.Drawing;
using System.Drawing.Imaging;
using System.IO.Compression;
using System.Reflection;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json.Nodes;
using RadimHub.Archivist;
using RadimHub.Backup;
using RadimHub.Backup.V2;
using RadimHub.Contracts;
using RadimHub.Core;
using RadimHub.Modules.Archivist;
using RadimHub.Modules.Archivist.UI;
using RadimHub.Modules.Rozcestnik;
using RadimHub.Restore;
using RadimHub.Shell;
using RadimHub.Shell.BackupV2;

/// <summary>
/// Heritage 1.5.0 targeted tests &amp; offscreen Light/Dark visual captures:
/// - Blok A (HER-142-01): independent gallery backup (R4 v2, catalogBackup: null), bidirectional independence from Shell Backup V2,
///   independent restore with SHA-256 verification, safe standalone connection refusing mismatched links, read-only age-mismatch
///   diagnostics, legacy R4 v1 backward compatibility &amp; pinned archive protection, and workspace.json legacy mode migration.
/// - Blok B (Continuous Gallery Viewer): filtered/sorted record navigation via Ctrl+Left/Right and buttons, boundaries without wrap,
///   title &amp; position display, independent side/page navigation (plain Left/Right) in both ImageViewerForm &amp; MultiPageViewerDialog,
///   background neighbor preloading, and graceful handling of records without media or with missing files on disk.
/// All UI checks run offscreen (Opacity=0, ShowInTaskbar=false, DrawToBitmap) without stealing desktop focus.
/// </summary>
internal static class Heritage15Tests
{
    public static void Register(Action<string, Action> run, string? screenshots)
    {
        run("HER15-A1: independent gallery backup (R4 v2) without catalog archive and with stale archive, SHA-256 & zero .rhbackup", () => IndependentGalleryBackup());
        run("HER15-A2: bidirectional independence (Shell Backup V2 <-> Heritage), FindLatestArchiveAsync & age-mismatch diagnostics", () => BidirectionalIndependenceAndDiagnostics());
        run("HER15-A3: independent gallery restore, SHA-256 verification & MediaConnection.CheckStandalone refusing mismatched links", () => IndependentRestoreAndSafeConnection());
        run("HER15-A4: legacy R4 v1 backward readability, untouched manifest, pinned archive protection & workspace.json mode migration", () => LegacyR4CompatibilityAndMigration());
        run("HER15-A5: Blok A UI (no mode/catalog controls in Heritage Settings & dialogs) + Light/Dark offscreen captures", () => BlokAUiAndVisuals(screenshots));
        run("HER15-B1: Continuous Gallery Viewer (filtered/collection/Wishlist context, Ctrl+arrows, boundaries, side nav, no-media/missing, prefetch) + Light/Dark captures", () => ContinuousViewerImageForm(screenshots));
        run("HER15-B2: Continuous Gallery Viewer in MultiPageViewerDialog (Ctrl+arrows vs spread/accordion pages) + Light/Dark captures", () => ContinuousViewerMultiPage(screenshots));
    }

    private static void Check(bool ok, string msg) { if (!ok) throw new InvalidOperationException("HER15: " + msg); }
    private static string Sha256File(string path) => Convert.ToHexStringLower(SHA256.HashData(File.ReadAllBytes(path)));

    private static byte[] MakeSyntheticPng(int w, int h, Color bg, Color accent, string label)
    {
        using var bmp = new Bitmap(w, h, PixelFormat.Format32bppArgb);
        using (var g = Graphics.FromImage(bmp))
        {
            g.Clear(bg);
            using var pen = new Pen(accent, 4);
            g.DrawRectangle(pen, 8, 8, w - 16, h - 16);
            using var brush = new SolidBrush(accent);
            g.FillEllipse(brush, w / 4, h / 4, w / 2, h / 2);
            using var font = new Font("Segoe UI", Math.Max(12, h / 14f), FontStyle.Bold);
            using var textBrush = new SolidBrush(Color.White);
            g.DrawString(label, font, textBrush, 20, 20);
        }
        using var ms = new MemoryStream();
        bmp.Save(ms, System.Drawing.Imaging.ImageFormat.Png);
        return ms.ToArray();
    }

    private static string NewRunRoot(string prefix)
    {
        string baseRoot = Environment.GetEnvironmentVariable("RADIMHUB_TEST_WORKDIR")
            ?? Path.GetFullPath(Path.Combine(AppContext.BaseDirectory, "..", "..", "..", "..", "..", "artifacts", "_her15_tmp"));
        Directory.CreateDirectory(baseRoot);
        string dir = Path.Combine(baseRoot, prefix + "-" + Guid.NewGuid().ToString("N"));
        RestoreGate.EnsurePrivateRoot(dir);
        return dir;
    }

    private static void CleanupDir(string dir)
    {
        try { if (Directory.Exists(dir)) Directory.Delete(dir, true); } catch { }
    }

    private static void SaveCapture(Control control, string? dir, string fileName)
    {
        if (string.IsNullOrWhiteSpace(dir)) return;
        Directory.CreateDirectory(dir);
        control.PerformLayout();
        Application.DoEvents();
        using var bmp = new Bitmap(Math.Max(1, control.Width), Math.Max(1, control.Height));
        control.DrawToBitmap(bmp, new Rectangle(0, 0, bmp.Width, bmp.Height));
        bmp.Save(Path.Combine(dir, fileName + ".png"), System.Drawing.Imaging.ImageFormat.Png);
    }

    private static void PumpUntil(Func<bool> ready, int timeoutMs = 15000)
    {
        var sw = Stopwatch.StartNew();
        while (!ready() && sw.ElapsedMilliseconds < timeoutMs)
        {
            Application.DoEvents();
            Thread.Sleep(15);
        }
    }

    private static IEnumerable<Control> Descendants(Control root)
    {
        foreach (Control child in root.Controls)
        {
            yield return child;
            foreach (var sub in Descendants(child)) yield return sub;
        }
    }

    private static bool SendKey(Form form, Keys keyData)
    {
        var mi = typeof(Control).GetMethod("ProcessCmdKey", BindingFlags.Instance | BindingFlags.NonPublic)!;
        var msg = new Message();
        return (bool)mi.Invoke(form, [msg, keyData])!;
    }

    private static (CatalogStore Store, OpenCatalog Open, string MediaDir, Dictionary<string, string> OriginalHashes) SeedSmallGallery(string profileDir, string mediaDir)
    {
        Directory.CreateDirectory(mediaDir);
        Directory.CreateDirectory(Path.Combine(mediaDir, "Sub"));
        var files = new Dictionary<string, byte[]>
        {
            ["P000001_front.png"] = MakeSyntheticPng(320, 220, Color.FromArgb(30, 58, 102), Color.FromArgb(88, 166, 255), "P1 LIC"),
            ["P000001_back.png"] = MakeSyntheticPng(320, 220, Color.FromArgb(55, 48, 38), Color.FromArgb(204, 152, 92), "P1 RUB"),
            ["Sub/P000002_front.png"] = MakeSyntheticPng(320, 220, Color.FromArgb(28, 72, 62), Color.FromArgb(72, 200, 150), "P2 LIC"),
            ["nesparovany.png"] = MakeSyntheticPng(160, 120, Color.FromArgb(70, 40, 70), Color.FromArgb(210, 120, 210), "EXTRA")
        };
        var hashes = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        foreach (var (rel, bytes) in files)
        {
            string full = Path.Combine(mediaDir, rel.Replace('/', Path.DirectorySeparatorChar));
            File.WriteAllBytes(full, bytes);
            File.SetLastWriteTimeUtc(full, new DateTime(2025, 6, 15, 10, 0, 0, DateTimeKind.Utc));
            hashes[rel] = Convert.ToHexStringLower(SHA256.HashData(bytes));
        }

        string jsonPath = Path.Combine(profileDir, "seed.json");
        Directory.CreateDirectory(profileDir);
        File.WriteAllText(jsonPath, """
        {
          "version": "1.7.0",
          "postcards": [
            { "id": "P000001", "title": "Praha Hrad", "city": "Praha", "imageFrontRelativePath": "P000001_front.png", "imageBackRelativePath": "P000001_back.png" },
            { "id": "P000002", "title": "Brno Špilberk", "city": "Brno", "imageFrontRelativePath": "Sub/P000002_front.png" }
          ]
        }
        """, Encoding.UTF8);

        var store = new CatalogStore(Path.Combine(profileDir, "Modules", ArchivistModule.Id));
        var plan = ImportPlan.Create(File.ReadAllBytes(jsonPath));
        store.Import(jsonPath, plan, plan.Id, "Sbírka");
        store.SetMediaFolder("Sbírka", mediaDir);
        // Seed generated thumbnail cache to confirm gallery backup excludes caches
        Directory.CreateDirectory(store.ThumbnailFolder);
        File.WriteAllBytes(Path.Combine(store.ThumbnailFolder, "thumb-cache.bin"), "CACHE_NOT_ORIGINAL"u8.ToArray());
        var open = store.Open("Sbírka");
        return (store, open, mediaDir, hashes);
    }

    // ---- Blok A tests ---------------------------------------------------------------------------------------------------

    private static void IndependentGalleryBackup()
    {
        string root = NewRunRoot("her15-a1");
        try
        {
            string profile = Path.Combine(root, "profile");
            string media = Path.Combine(root, "media");
            string repo = Path.Combine(root, "repo");
            string v2Root = Path.Combine(profile, "Backups", "V2");
            Directory.CreateDirectory(repo);
            var (store, open, _, origHashes) = SeedSmallGallery(profile, media);
            MediaRepository.Create(repo).Dispose();
            Check(store.SetMediaBackupFolder(repo), "SetMediaBackupFolder failed");

            // 1. No Shell Backup V2 archive exists at all -> independent gallery backup succeeds
            Check(!Directory.Exists(v2Root), "No Backup V2 store should exist before test");
            var plan1 = MediaBackup.PrepareIndependent(store, repo, readEverything: true);
            Check(plan1.IsIndependent && plan1.CatalogBackup == null && plan1.Complete && plan1.Files == 4 && plan1.Unpaired == 1,
                $"Unexpected independent plan: indep={plan1.IsIndependent}, complete={plan1.Complete}, files={plan1.Files}");
            var res1 = MediaBackup.Run(store, plan1, plan1.Id, acceptIncomplete: false);
            Check(res1.Snapshot.IsIndependent && res1.Snapshot.ManifestVersion == MediaSnapshot.IndependentVersion && res1.Snapshot.CatalogBackup == null,
                $"Expected v2 independent snapshot, got v={res1.Snapshot.ManifestVersion}");
            Check(res1.NewObjects == 4 && res1.ContentVerified, $"Expected 4 new verified objects, got new={res1.NewObjects}, verified={res1.ContentVerified}");
            Check(!Directory.Exists(v2Root), "Independent gallery backup must NOT create any Backup V2 archive or folder");
            // Ensure cache bytes were NOT backed up
            Check(res1.Snapshot.Files.All(f => !f.Path.Contains("thumb-cache", StringComparison.OrdinalIgnoreCase)), "Thumbnail cache leaked into gallery backup");
            // Verify originals SHA-256 untouched
            foreach (var (rel, expected) in origHashes)
                Check(Sha256File(Path.Combine(media, rel.Replace('/', Path.DirectorySeparatorChar))) == expected, $"Original mutated: {rel}");

            // 2. Create a Shell Backup V2 archive, then mutate the catalog so that archive is STALE
            string archivesDir = Path.Combine(v2Root, "archives");
            RestoreGate.EnsurePrivateRoot(archivesDir);
            var registry = new BackupRegistry([ArchivistTransfer.Backup(store.ModuleDirectory)]);
            var engine = new BackupEngine(registry);
            string staleArchive = Path.Combine(archivesDir, "stale-catalog.rhbackup");
            using (var fs = File.Create(staleArchive))
                engine.WriteV2CandidateAsync(fs, [ArchivistModule.Id], CancellationToken.None).GetAwaiter().GetResult();
            int archiveCountBefore = Directory.GetFiles(v2Root, "*.rhbackup", SearchOption.AllDirectories).Length;
            Check(archiveCountBefore == 1, "Expected 1 stale archive");

            store.Commit(open, c => c.Items.First().Set("title", "Praha Hrad (upraveno)"));
            string addedFile = Path.Combine(media, "novy.png");
            File.WriteAllBytes(addedFile, MakeSyntheticPng(200, 140, Color.DarkSlateBlue, Color.Gold, "NEW"));

            // Independent gallery backup MUST succeed even with a stale catalog archive and MUST NOT create a new .rhbackup
            var plan2 = MediaBackup.PrepareIndependent(store, repo, readEverything: false);
            Check(plan2.IsIndependent && plan2.Files == 5, $"Expected 5 files, got {plan2.Files}");
            var res2 = MediaBackup.Run(store, plan2, plan2.Id, acceptIncomplete: false);
            Check(res2.NewObjects == 1 && res2.ReusedFiles == 4 && res2.Snapshot.ManifestVersion == 2,
                $"Expected 1 new + 4 reused v2, got new={res2.NewObjects}, reused={res2.ReusedFiles}");
            int archiveCountAfter = Directory.GetFiles(v2Root, "*.rhbackup", SearchOption.AllDirectories).Length;
            Check(archiveCountAfter == archiveCountBefore, $"No new .rhbackup allowed; before={archiveCountBefore}, after={archiveCountAfter}");
            Check(MediaBackup.Verify(store, repo).Healthy, "Repository must verify healthy");
        }
        finally { CleanupDir(root); }
    }

    private static void BidirectionalIndependenceAndDiagnostics()
    {
        string root = NewRunRoot("her15-a2");
        try
        {
            string profile = Path.Combine(root, "profile");
            string media = Path.Combine(root, "media");
            string repo = Path.Combine(root, "repo");
            Directory.CreateDirectory(repo);
            var (store, open, _, _) = SeedSmallGallery(profile, media);
            MediaRepository.Create(repo).Dispose();
            store.SetMediaBackupFolder(repo);

            var paths = new HubPaths(profile);
            string links = Path.Combine(paths.ModuleDirectory("Rozcestnik"), "links.json");
            var composition = ShellComposition.Start(paths, links);
            try
            {
                using var form = composition.CreateShell(new RozcestnikModule(composition.Lifecycle.EnterWriter, links));
                var v2 = composition.V2 ?? throw new InvalidOperationException("V2Live missing");

                // Confirm ShellComposition no longer wires ArchiveCatalogs callback on ArchivistModule (Variant A)
                var host = (ModuleHost)typeof(MainForm).GetField("_host", BindingFlags.Instance | BindingFlags.NonPublic)!.GetValue(form)!;
                var modules = (Dictionary<string, IModule>)typeof(ModuleHost).GetField("_modules", BindingFlags.Instance | BindingFlags.NonPublic)!.GetValue(host)!;
                var archModule = (ArchivistModule)modules[ArchivistModule.Id];
                Check(archModule.ArchiveCatalogs == null, "HER-142-01: ShellComposition must not wire ArchiveCatalogs callback");
                Check(archModule.CatalogBackups != null, "HER-142-01: CatalogBackups bridge must remain wired for read-only diagnostics & legacy v1");

                // 1. Before any Shell Backup V2 archive: diagnostic warns clearly (read-only)
                var noBackupDiag = MediaText.CatalogAgeDiagnostic(store, null, v2, CancellationToken.None);
                Check(noBackupDiag.Warn && noBackupDiag.Text.Contains("nemá zálohu v Backup V2", StringComparison.Ordinal),
                    "Expected missing catalog backup diagnostic: " + noBackupDiag.Text);

                // 2. Shell publishes a real Backup V2 archive of Heritage -> MUST NOT trigger media backup!
                var review = v2.InspectSelection([ArchivistModule.Id]);
                var published = Task.Run(() => v2.Publish(review, true, null)).GetAwaiter().GetResult();
                Check(published.State == V2PublicationState.Verified && File.Exists(review.File), "Shell Backup V2 publish failed");

                // Verify media repository still has 0 snapshots (Shell never ran media backup)
                using (var openedRepo = MediaRepository.Open(repo))
                    Check(openedRepo.Snapshots().Count == 0, "Shell Backup V2 must NEVER trigger Heritage media backup");

                // Verify .rhbackup contains zero original media bytes
                using (var zip = ZipFile.OpenRead(review.File))
                    Check(zip.Entries.All(e => !e.FullName.Contains("P000001_front", StringComparison.OrdinalIgnoreCase)),
                        "Original images must never enter Backup V2 archive");

                // 3. FindLatestArchiveAsync returns the published Backup V2 archive strictly read-only
                var latest = Task.Run(() => v2.FindLatestArchiveAsync(CancellationToken.None)).GetAwaiter().GetResult();
                Check(latest != null && latest.ArchivePath == review.File, "FindLatestArchiveAsync must locate the verified Shell V2 archive");

                // 4. Independent gallery backup right after -> diagnostic shows close timestamps (no false alarm)
                var plan = MediaBackup.PrepareIndependent(store, repo);
                var snap = MediaBackup.Run(store, plan, plan.Id, false).Snapshot;
                var freshDiag = MediaText.CatalogAgeDiagnostic(store, snap, v2, CancellationToken.None);
                Check(!freshDiag.Warn && freshDiag.Text.Contains("pouze diagnostika", StringComparison.Ordinal),
                    "Expected clean close-age diagnostic: " + freshDiag.Text);

                // 5. Mutate catalog without re-running Shell Backup V2 -> diagnostic flags mismatch without creating any backup
                store.Commit(open, c => c.Items.First().Set("notes", "Upraveno po záloze"));
                int v2CountBefore = Directory.GetFiles(v2.Archives, "*.rhbackup").Length;
                var staleDiag = MediaText.CatalogAgeDiagnostic(store, snap, v2, CancellationToken.None);
                Check(staleDiag.Warn && staleDiag.Text.Contains("změnil", StringComparison.Ordinal) && staleDiag.Text.Contains("pouze diagnostika", StringComparison.Ordinal),
                    "Expected stale catalog diagnostic: " + staleDiag.Text);
                Check(Directory.GetFiles(v2.Archives, "*.rhbackup").Length == v2CountBefore, "Diagnostic must never create a backup");

                form.Close();
                PumpUntil(() => form.IsDisposed);
            }
            finally { composition.Tasks.Dispose(); }
        }
        finally { CleanupDir(root); }
    }

    private static void IndependentRestoreAndSafeConnection()
    {
        string root = NewRunRoot("her15-a3");
        try
        {
            string profile = Path.Combine(root, "profile");
            string media = Path.Combine(root, "media");
            string repo = Path.Combine(root, "repo");
            string restoredOk = Path.Combine(root, "restored-ok");
            string restoredMismatch = Path.Combine(root, "restored-mismatch");
            foreach (string d in new[] { repo, restoredOk, restoredMismatch }) Directory.CreateDirectory(d);

            var (store, open, _, origHashes) = SeedSmallGallery(profile, media);
            MediaRepository.Create(repo).Dispose();
            var plan = MediaBackup.PrepareIndependent(store, repo, readEverything: true);
            var snap = MediaBackup.Run(store, plan, plan.Id, false).Snapshot;

            // 1. Coordinated restore against v2 independent snapshot must be refused
            bool refusedCoord = false;
            try { MediaRestore.Prepare(store, repo, snap.Id, new Dictionary<string, string> { [snap.Trees.Single().Id] = restoredOk }, Path.Combine(root, "fake.rhbackup")); }
            catch (MigrationException ex) when (ex.Code == "notPaired") { refusedCoord = true; }
            Check(refusedCoord, "Coordinated restore must be refused for v2 independent snapshot");

            // 2. Standalone restore without any catalog archive succeeds and matches SHA-256 byte-for-byte
            var targets1 = new Dictionary<string, string> { [snap.Trees.Single().Id] = restoredOk };
            var rPlan1 = MediaRestore.Prepare(store, repo, snap.Id, targets1, archivePath: null);
            var rRes1 = MediaRestore.Run(store, rPlan1, rPlan1.Id, acceptUnknownSpace: false);
            Check(!rRes1.Coordinated && rRes1.Files == 4 && rRes1.StateSaved, "Standalone restore failed");
            foreach (var (rel, expected) in origHashes)
                Check(Sha256File(Path.Combine(restoredOk, rel.Replace('/', Path.DirectorySeparatorChar))) == expected, $"Restored SHA-256 mismatch: {rel}");

            // 3. Req #6: add a new link to catalog that does NOT exist in the restored snapshot -> CheckStandalone reports mismatch and ConnectStandalone REFUSES
            var extraRecord = RecordDraft.New();
            extraRecord.SetText("title", "Nová pohlednice po záloze");
            extraRecord.SetText("imageFrontRelativePath", "chybejici_v_zaloze.png");
            store.Commit(open, c => c.Add(extraRecord, DateTimeOffset.UtcNow));
            string folderBefore = store.MediaFolder("Sbírka")!;

            var badConn = MediaConnection.CheckStandalone(store, snap, targets1);
            Check(badConn.Problems.Count > 0 && badConn.Problems.Any(p => p.Path.Contains("chybejici_v_zaloze.png", StringComparison.OrdinalIgnoreCase)),
                "CheckStandalone must detect link missing in restored folder");
            bool refusedConnect = false;
            try { MediaConnection.ConnectStandalone(store, badConn); }
            catch (MigrationException ex) when (ex.Code == "connectionDamaged") { refusedConnect = true; }
            Check(refusedConnect, "ConnectStandalone must refuse when links mismatch");
            Check(store.MediaFolder("Sbírka") == folderBefore, "Refused ConnectStandalone must not change mediaFolder");

            // 4. Restore into a second folder on a matching catalog -> CheckStandalone verifies IDs & links without mutating catalog JSON
            string profile2 = Path.Combine(root, "profile2");
            string media2 = Path.Combine(root, "media2");
            var (store2, open2, _, _) = SeedSmallGallery(profile2, media2);
            var targets2 = new Dictionary<string, string> { [snap.Trees.Single().Id] = restoredMismatch };
            var rPlan2 = MediaRestore.Prepare(store2, repo, snap.Id, targets2, archivePath: null);
            MediaRestore.Run(store2, rPlan2, rPlan2.Id, acceptUnknownSpace: false);
            // Note: store2 has different random catalog ID from store1 -> CheckStandalone MUST detect catalogMismatch and refuse!
            var crossCatConn = MediaConnection.CheckStandalone(store2, snap, targets2);
            Check(crossCatConn.Problems.Any(p => p.Kind == "catalogMismatch"), "CheckStandalone must flag different catalog ID mismatch");

            // Remove the extra record from store1 so all links match restoredOk again
            string addedId = store.Open("Sbírka").Catalog.Items.First(i => i.Title == "Nová pohlednice po záloze").Id;
            store.Commit(store.Open("Sbírka"), c => c.Delete(addedId, DateTimeOffset.UtcNow));
            string fpBefore = CatalogSnapshot.OfStore(store.ModuleDirectory).Fingerprint;
            var okConn = MediaConnection.CheckStandalone(store, snap, targets1);
            Check(okConn.Problems.Count == 0 && okConn.Rows.Single().After == restoredOk, $"Expected clean standalone connection, got {okConn.Problems.Count} problems");
            MediaConnection.ConnectStandalone(store, okConn);
            Check(store.MediaFolder("Sbírka") == restoredOk, "ConnectStandalone did not update mediaFolder");
            Check(CatalogSnapshot.OfStore(store.ModuleDirectory).Fingerprint == fpBefore, "ConnectStandalone must never modify catalog JSON");
        }
        finally { CleanupDir(root); }
    }

    private static void LegacyR4CompatibilityAndMigration()
    {
        string root = NewRunRoot("her15-a4");
        try
        {
            string profile = Path.Combine(root, "profile");
            string media = Path.Combine(root, "media");
            string repo = Path.Combine(root, "repo");
            string restoredV1 = Path.Combine(root, "restored-v1");
            foreach (string d in new[] { repo, restoredV1 }) Directory.CreateDirectory(d);

            var (store, open, _, origHashes) = SeedSmallGallery(profile, media);
            MediaRepository.Create(repo).Dispose();

            // 1. Test workspace.json migration with legacy "mode": "catalogOnly" + unknown fields (Req #8)
            string wsPath = Path.Combine(store.ModuleDirectory, "workspace.json");
            store.SetMediaBackup(new(MediaBackupMode.CatalogOnly, repo));
            var wsJson = JsonNode.Parse(File.ReadAllText(wsPath))!.AsObject();
            wsJson["unknownTopLevel"] = "keep-me";
            wsJson["mediaBackup"]!.AsObject()["unknownNested"] = 42;
            File.WriteAllText(wsPath, wsJson.ToJsonString());

            var storeReloaded = new CatalogStore(store.ModuleDirectory);
            Check(storeReloaded.MediaBackupFolder == repo, "Legacy mode=catalogOnly must still expose saved repository folder");
            // Corrupt/unknown mode string must also never crash
            wsJson["mediaBackup"]!.AsObject()["mode"] = "obsoleteWeirdMode";
            File.WriteAllText(wsPath, wsJson.ToJsonString());
            Check(storeReloaded.MediaBackupFolder == repo, "Unknown legacy mode value must be safely ignored");

            // Saving folder via new API cleans up legacy "mode" while keeping unknown keys and mediaFolders
            Check(storeReloaded.SetMediaBackupFolder(repo), "SetMediaBackupFolder failed");
            var afterWs = JsonNode.Parse(File.ReadAllText(wsPath))!.AsObject();
            Check(afterWs["mediaBackup"]!["mode"] == null && (string?)afterWs["mediaBackup"]!["folder"] == repo, "Legacy mode should be cleaned up while keeping folder");
            Check((string?)afterWs["unknownTopLevel"] == "keep-me" && (int?)afterWs["mediaBackup"]!["unknownNested"] == 42, "Unknown keys must survive migration");
            Check(storeReloaded.MediaFolder("Sbírka") == media, "mediaFolders must survive migration");

            // 2. Create a real Shell managed Backup V2 archive & legacy v1 paired R4 snapshot
            var paths = new HubPaths(profile);
            string links = Path.Combine(paths.ModuleDirectory("Rozcestnik"), "links.json");
            var composition = ShellComposition.Start(paths, links);
            try
            {
                using var form = composition.CreateShell(new RozcestnikModule(composition.Lifecycle.EnterWriter, links));
                var v2 = composition.V2 ?? throw new InvalidOperationException("V2Live missing");

                // Initialize managed backups and capture 2 managed archives (1st paired with legacy v1 R4, 2nd newer)
                var init = v2.ReadManaged(CancellationToken.None);
                Task.Run(() => v2.ExecuteManaged(new(ManagedAction.Initialize, 0, Seal: init.Seal), CancellationToken.None)).GetAwaiter().GetResult();
                var view = v2.ReadManaged(CancellationToken.None);
                var draft = DraftPage.Draft(v2.Engine.Registry, ManagedMode.Custom, [ArchivistModule.Id], "24", "10", "1024", false) with { Enabled = true };
                Task.Run(() => v2.ExecuteManaged(new(ManagedAction.Save, view.Index!.Revision, draft.Id, Draft: draft), CancellationToken.None)).GetAwaiter().GetResult();

                // Capture managed backup #1
                var owner = new AutomaticBackups(v2.Engine, v2.Managed);
                var savedPlan = owner.InspectManaged(V2Live.Profile).Plans.Single().Policy;
                var cap1 = Task.Run(() => owner.CaptureManagedAsync(V2Live.Profile, savedPlan.Id, savedPlan.Revision, runNow: true, token: CancellationToken.None)).GetAwaiter().GetResult();
                Check(cap1.Artifact != null, "Managed backup #1 failed");
                Guid v1BackupId = cap1.Artifact!.Id;
                string managedArchive1 = Path.Combine(v2.Managed, cap1.Artifact.Name);

                // Create legacy v1 paired R4 snapshot pointing to managedArchive1 & pin it (as Heritage 1.3/1.4 did)
                var v1Plan = MediaBackup.Prepare(storeReloaded, repo, managedArchive1);
                var v1Snap = MediaBackup.Run(storeReloaded, v1Plan, v1Plan.Id, false).Snapshot;
                Check(!v1Snap.IsIndependent && v1Snap.ManifestVersion == 1 && v1Snap.CatalogBackup!.BackupId == v1BackupId, "Expected legacy v1 snapshot");
                Task.Run(() => v2.ProtectArchiveAsync(v1BackupId, CancellationToken.None)).GetAwaiter().GetResult();

                // Record exact SHA-256 of the v1 manifest file on disk before taking a new v2 independent backup
                string v1ManifestPath = Path.Combine(repo, "snapshots", v1Snap.Id + ".json");
                string v1ManifestShaBefore = Sha256File(v1ManifestPath);

                // Capture managed backup #2 (so backup #1 is no longer the newest!)
                storeReloaded.Commit(open, c => c.Items.First().Set("notes", "Druhá změna"));
                var cap2 = Task.Run(() => owner.CaptureManagedAsync(V2Live.Profile, savedPlan.Id, savedPlan.Revision, runNow: true, token: CancellationToken.None)).GetAwaiter().GetResult();
                Check(cap2.Artifact != null, "Managed backup #2 failed");

                // Now create a new v2 independent gallery snapshot in the SAME repository
                var v2Plan = MediaBackup.PrepareIndependent(storeReloaded, repo);
                var v2Snap = MediaBackup.Run(storeReloaded, v2Plan, v2Plan.Id, false).Snapshot;
                Check(v2Snap.IsIndependent && v2Snap.ManifestVersion == 2 && v2Snap.CatalogBackup == null, "Expected v2 independent snapshot");

                // Verify old v1 manifest bytes on disk were NEVER rewritten
                Check(Sha256File(v1ManifestPath) == v1ManifestShaBefore, "Legacy v1 manifest must NEVER be rewritten!");

                // Verify repository lists BOTH v2 and v1 snapshots cleanly
                var status = MediaStatus.Read(storeReloaded);
                Check(status.Snapshots.Count == 2 && status.Snapshots.All(s => s.Snapshot != null), "Repository must read both v1 and v2 snapshots");

                // Verify old v1 paired managed archive is STILL protected in Shell ManualCleanup (neither unpinned nor deletable!)
                var cleanupPlan = v2.PlanManualCleanup(CancellationToken.None);
                var v1Item = cleanupPlan.Items.Single(i => i.Id == v1BackupId);
                Check(!v1Item.Removable && v1Item.Protection is ManualCleanupProtection.Pinned or ManualCleanupProtection.HeritageMediaPaired,
                    $"Legacy R4 v1 paired archive must remain protected from cleanup (Removable={v1Item.Removable}, Protection={v1Item.Protection})");

                // Verify old v1 snapshot still restores cleanly with full SHA-256 integrity
                var rV1Plan = MediaRestore.Prepare(storeReloaded, repo, v1Snap.Id, new Dictionary<string, string> { [v1Snap.Trees.Single().Id] = restoredV1 }, archivePath: null);
                var rV1Res = MediaRestore.Run(storeReloaded, rV1Plan, rV1Plan.Id, acceptUnknownSpace: false);
                Check(rV1Res.Files == 4 && Sha256File(Path.Combine(restoredV1, "P000001_front.png")) == origHashes["P000001_front.png"], "Legacy v1 restore failed SHA-256");

                form.Close();
                PumpUntil(() => form.IsDisposed);
            }
            finally { composition.Tasks.Dispose(); }
        }
        finally { CleanupDir(root); }
    }

    private static void BlokAUiAndVisuals(string? screenshots)
    {
        string root = NewRunRoot("her15-a5");
        try
        {
            string profile = Path.Combine(root, "profile");
            string media = Path.Combine(root, "media");
            string repo = Path.Combine(root, "repo");
            Directory.CreateDirectory(repo);
            var (store, open, _, _) = SeedSmallGallery(profile, media);
            MediaRepository.Create(repo).Dispose();

            // Write legacy mode="catalogOnly" with valid repo folder to verify UI enables backup directly
            store.SetMediaBackup(new(MediaBackupMode.CatalogOnly, repo));
            // Create 1 v2 independent snapshot so SettingsView & MediaRestoreDialog show live history
            var plan = MediaBackup.PrepareIndependent(store, repo);
            MediaBackup.Run(store, plan, plan.Id, false);

            var fakeBridge = new StubBridge(DateTimeOffset.UtcNow.AddDays(-3), "0000000000000000000000000000000000000000000000000000000000000001");
            using var tasks = new TaskService();
            var work = new ModuleWork(tasks);

            foreach (bool dark in new[] { true, false })
            {
                string themeName = dark ? "dark" : "light";
                var look = new DialogTheme(dark);

                // 1. SettingsView offscreen
                using (var host = new Form { Size = new(960, 740), StartPosition = FormStartPosition.Manual, Location = new(-20000, -20000), Opacity = 0, ShowInTaskbar = false })
                {
                    var settings = new SettingsView();
                    settings.ApplyTheme(look);
                    host.Controls.Add(settings);
                    host.Show();
                    settings.Show(store, "Sbírka", CatalogStore.CheckMediaFolder);
                    settings.ShowMedia(store, fakeBridge);
                    PumpUntil(() => !settings.Reading && !settings.ReadingMedia);

                    Check(!Descendants(settings).Any(c => c.Name == "ArchivistSettingsMode"), "Mode dropdown must be removed from SettingsView");
                    Check(!settings.All.Contains("Jen katalog (výchozí)", StringComparison.Ordinal) && !settings.All.Contains("Katalog a média", StringComparison.Ordinal),
                        "Removed mode strings must not appear in SettingsView");
                    Check(settings.BackUp.Visible && settings.BackUp.Enabled, "Zálohovat galerii button must be visible and enabled directly once repository is set");
                    Check(settings.CatalogDiagnosticText.Contains("pouze diagnostika", StringComparison.Ordinal), "Read-only age diagnostic missing: " + settings.CatalogDiagnosticText);

                    settings.ScrollControlIntoView(settings.BackUp);
                    SaveCapture(settings, screenshots, $"her15-settings-gallery-{themeName}");
                    host.Close();
                }

                // 2. MediaBackupDialog offscreen
                using (var dlg = new MediaBackupDialog(look, store, work, repo, fakeBridge))
                {
                    dlg.StartPosition = FormStartPosition.Manual;
                    dlg.Location = new(-20000, -20000);
                    dlg.Opacity = 0;
                    dlg.ShowInTaskbar = false;
                    dlg.Show();
                    PumpUntil(() => !dlg.Working && dlg.Plan != null);
                    Check(dlg.Plan != null && dlg.Plan.IsIndependent, "MediaBackupDialog must prepare independent plan");
                    Check(!Descendants(dlg).Any(c => c.Name is "ArchivistMediaBackupCreate" or "ArchivistMediaBackupPick" or "ArchivistMediaBackupArchive"),
                        "Catalog archive controls must not exist in MediaBackupDialog");
                    SaveCapture(dlg, screenshots, $"her15-backup-dialog-{themeName}");
                    dlg.Close();
                }

                // 3. MediaRestoreDialog offscreen (on v2 independent snapshot -> no _together or archive picker visible)
                var status = MediaStatus.Read(store);
                using (var dlg = new MediaRestoreDialog(look, store, work, status, _ => null, _ => null, fakeBridge))
                {
                    dlg.StartPosition = FormStartPosition.Manual;
                    dlg.Location = new(-20000, -20000);
                    dlg.Opacity = 0;
                    dlg.ShowInTaskbar = false;
                    dlg.Show();
                    Application.DoEvents();
                    var together = Descendants(dlg).OfType<Control>().Single(c => c.Name == "ArchivistMediaRestoreTogether");
                    var archBox = Descendants(dlg).OfType<Control>().Single(c => c.Name == "ArchivistMediaRestoreArchivePath");
                    Check(!together.Visible && !archBox.Visible, "v2 independent snapshot must not show catalog restore controls in MediaRestoreDialog");
                    SaveCapture(dlg, screenshots, $"her15-restore-dialog-{themeName}");
                    dlg.Close();
                }
            }
            _ = open;
        }
        finally { CleanupDir(root); }
    }

    // ---- Blok B tests ---------------------------------------------------------------------------------------------------

    private static void ContinuousViewerImageForm(string? screenshots)
    {
        string root = NewRunRoot("her15-b1");
        try
        {
            string profile = Path.Combine(root, "profile");
            string media = Path.Combine(root, "media");
            Directory.CreateDirectory(media);
            File.WriteAllBytes(Path.Combine(media, "p1_front.png"), MakeSyntheticPng(420, 280, Color.FromArgb(24, 52, 92), Color.FromArgb(88, 166, 255), "P1 PRAHA LIC"));
            File.WriteAllBytes(Path.Combine(media, "p1_back.png"), MakeSyntheticPng(420, 280, Color.FromArgb(62, 50, 36), Color.FromArgb(224, 170, 96), "P1 PRAHA RUB"));
            File.WriteAllBytes(Path.Combine(media, "p2_front.png"), MakeSyntheticPng(420, 280, Color.FromArgb(30, 80, 50), Color.FromArgb(90, 210, 120), "P2 BRNO"));
            File.WriteAllBytes(Path.Combine(media, "p5_front.png"), MakeSyntheticPng(420, 280, Color.FromArgb(88, 30, 42), Color.FromArgb(240, 110, 130), "P5 VYSEHRAD LIC"));
            File.WriteAllBytes(Path.Combine(media, "p5_back.png"), MakeSyntheticPng(420, 280, Color.FromArgb(72, 42, 68), Color.FromArgb(200, 130, 230), "P5 VYSEHRAD RUB"));
            // Note: p4_missing.png is intentionally NOT created on disk!

            string jsonPath = Path.Combine(root, "viewer-seed.json");
            File.WriteAllText(jsonPath, """
            {
              "version": "1.7.0",
              "postcards": [
                { "id": "P000001", "title": "Praha – Hradčany", "city": "Praha", "imageFrontRelativePath": "p1_front.png", "imageBackRelativePath": "p1_back.png" },
                { "id": "P000002", "title": "Brno – Špilberk", "city": "Brno", "imageFrontRelativePath": "p2_front.png" },
                { "id": "P000003", "title": "Praha – Karlův most (bez obrázku)", "city": "Praha" },
                { "id": "P000004", "title": "Praha – Staroměstské náměstí (chybějící soubor)", "city": "Praha", "imageFrontRelativePath": "p4_missing.png" },
                { "id": "P000005", "title": "Praha – Vyšehrad (Hledám)", "city": "Praha", "wishlist": true, "imageFrontRelativePath": "p5_front.png", "imageBackRelativePath": "p5_back.png" }
              ]
            }
            """, Encoding.UTF8);

            var store = new CatalogStore(Path.Combine(profile, "Modules", ArchivistModule.Id));
            var importPlan = ImportPlan.Create(File.ReadAllBytes(jsonPath));
            store.Import(jsonPath, importPlan, importPlan.Id, "Sbírka");
            store.SetMediaFolder("Sbírka", media);
            var open = store.Open("Sbírka");
            string fpBefore = CatalogSnapshot.OfStore(store.ModuleDirectory).Fingerprint;

            var search = new CatalogSearch(open.Catalog);
            // Filtered context: city == "Praha" sorted by ID -> 4 records (P000001, P000003, P000004, P000005), NEVER P000002 (Brno)!
            var query = new CatalogQuery { Cities = [CatalogSearch.Fold("Praha")], Sort = CatalogSort.Id };
            var filtered = search.Run(query);
            Check(filtered.Count == 4 && filtered.Select(e => e.Id).SequenceEqual(["P000001", "P000003", "P000004", "P000005"]),
                "Expected 4 Praha records in filtered context");

            using var images = new ArchivistImageService();
            var context = GalleryViewerContext.FromSelection(filtered, filtered[0]);
            using var viewer = new ImageViewerForm(new DialogTheme(true), images, media, context.CurrentTitle, RecordImageStrip.ExtractSlots(filtered[0].Item), 0, context);
            viewer.StartPosition = FormStartPosition.Manual;
            viewer.Location = new(-20000, -20000);
            viewer.Opacity = 0;
            viewer.ShowInTaskbar = false;
            viewer.Show();
            PumpUntil(() => viewer.HasImage);

            // 1. Initial state at index 0 (1 / 4)
            Check(viewer.RecordIndex == 0 && viewer.RecordPositionText == "1 / 4" && viewer.CurrentRecordId == "P000001",
                $"Bad initial record state: idx={viewer.RecordIndex}, pos='{viewer.RecordPositionText}', id={viewer.CurrentRecordId}");
            Check(!viewer.CanPreviousRecord && viewer.CanNextRecord, "Boundary buttons at index 0");
            Check(viewer.RecordTitleText.Contains("Praha – Hradčany", StringComparison.Ordinal), "Title missing: " + viewer.RecordTitleText);
            SaveCapture(viewer, screenshots, "her15-viewer-dark");

            // 2. Boundary check: Ctrl+Left at index 0 must NOT wrap around
            SendKey(viewer, Keys.Control | Keys.Left);
            Check(viewer.RecordIndex == 0 && viewer.CurrentRecordId == "P000001", "Ctrl+Left at start must not wrap");

            // 3. Plain Right switches side (Líc -> Rub) WITHOUT switching record!
            SendKey(viewer, Keys.Right);
            PumpUntil(() => viewer.CurrentIndex == 1 && viewer.HasImage);
            Check(viewer.RecordIndex == 0 && viewer.CurrentIndex == 1 && viewer.SlotInfoText.Contains("Rub", StringComparison.Ordinal),
                $"Plain Right collided with record navigation: rec={viewer.RecordIndex}, slot={viewer.CurrentIndex}, info='{viewer.SlotInfoText}'");

            // 4. Ctrl+Right moves to P000003 (record WITHOUT media -> placeholder, no freeze, nav stays alive)
            SendKey(viewer, Keys.Control | Keys.Right);
            Application.DoEvents();
            Check(viewer.RecordIndex == 1 && viewer.CurrentRecordId == "P000003" && viewer.RecordPositionText == "2 / 4", "Did not move to P000003");
            Check(!viewer.HasImage && viewer.StatusMessage.Contains("nemá žádné obrázky", StringComparison.Ordinal), "Missing no-media placeholder: " + viewer.StatusMessage);
            Check(viewer.CanPreviousRecord && viewer.CanNextRecord, "Nav buttons must stay active on media-less record");

            // 5. Ctrl+Right moves to P000004 (missing file on disk -> error placeholder, nav stays alive)
            SendKey(viewer, Keys.Control | Keys.Right);
            PumpUntil(() => !viewer.StatusMessage.Contains("Načítám", StringComparison.Ordinal));
            Check(viewer.RecordIndex == 2 && viewer.CurrentRecordId == "P000004" && viewer.RecordPositionText == "3 / 4", "Did not move to P000004");
            Check(!viewer.HasImage && viewer.StatusMessage.Length > 0, "Missing-file placeholder expected");
            Check(viewer.CanPreviousRecord && viewer.CanNextRecord, "Nav buttons must stay active on missing-file record");

            // Wait briefly for neighbor prefetch (P000005) off UI thread
            PumpUntil(() => viewer.PrefetchCachedCount >= 2, timeoutMs: 5000);
            Check(viewer.PrefetchCachedCount >= 2, $"Expected background prefetch to cache neighbors, count={viewer.PrefetchCachedCount}");

            // 6. Ctrl+Right moves to P000005 (last record: 4 / 4)
            SendKey(viewer, Keys.Control | Keys.Right);
            PumpUntil(() => viewer.HasImage);
            Check(viewer.RecordIndex == 3 && viewer.CurrentRecordId == "P000005" && viewer.RecordPositionText == "4 / 4", "Did not move to P000005");
            Check(viewer.CanPreviousRecord && !viewer.CanNextRecord, "Boundary buttons at last index");

            // 7. Boundary check: Ctrl+Right at last index must NOT wrap around or jump to Brno P000002
            SendKey(viewer, Keys.Control | Keys.Right);
            Check(viewer.RecordIndex == 3 && viewer.CurrentRecordId == "P000005", "Ctrl+Right at end must not wrap");

            // 8. Ctrl+Left goes back cleanly
            SendKey(viewer, Keys.Control | Keys.Left);
            Application.DoEvents();
            Check(viewer.RecordIndex == 2 && viewer.CurrentRecordId == "P000004", "Ctrl+Left failed");

            // Light theme capture on record with image
            var lightCtx = GalleryViewerContext.FromSelection(filtered, filtered[0]);
            using (var lightViewer = new ImageViewerForm(new DialogTheme(false), images, media, lightCtx.CurrentTitle, RecordImageStrip.ExtractSlots(filtered[0].Item), 0, lightCtx))
            {
                lightViewer.StartPosition = FormStartPosition.Manual;
                lightViewer.Location = new(-20000, -20000);
                lightViewer.Opacity = 0;
                lightViewer.ShowInTaskbar = false;
                lightViewer.Show();
                PumpUntil(() => lightViewer.HasImage);
                SaveCapture(lightViewer, screenshots, "her15-viewer-light");
                lightViewer.Close();
            }
            viewer.Close();

            // Verify Wishlist (Hledám) and Collection contexts never jump outside their filtered results
            var wishlist = search.Run(new CatalogQuery { Wanted = true });
            var wishCtx = GalleryViewerContext.FromSelection(wishlist, wishlist[0]);
            Check(wishCtx.Count == 1 && !wishCtx.CanPrevious && !wishCtx.CanNext && wishCtx.Current.Id == "P000005", "Wishlist context mismatch");

            var collectionSlice = new[] { search.Find("P000002")!, search.Find("P000001")! };
            var collCtx = GalleryViewerContext.FromSelection(collectionSlice, collectionSlice[0]);
            Check(collCtx.Count == 2 && collCtx.Current.Id == "P000002" && collCtx.Move(+1) && collCtx.Current.Id == "P000001" && !collCtx.Move(+1), "Collection order context mismatch");

            // Verify catalog data was NEVER mutated by viewer navigation
            Check(CatalogSnapshot.OfStore(store.ModuleDirectory).Fingerprint == fpBefore, "Viewer navigation must never mutate catalog data");
        }
        finally { CleanupDir(root); }
    }

    private static void ContinuousViewerMultiPage(string? screenshots)
    {
        string root = NewRunRoot("her15-b2");
        try
        {
            string profile = Path.Combine(root, "profile");
            string media = Path.Combine(root, "media");
            Directory.CreateDirectory(media);
            for (int i = 1; i <= 4; i++)
                File.WriteAllBytes(Path.Combine(media, $"page_{i}.png"), MakeSyntheticPng(360, 480, Color.FromArgb(30 + i * 15, 45, 75), Color.FromArgb(100, 170, 240), $"STRANA {i}"));

            var store = new CatalogStore(Path.Combine(profile, "Modules", ArchivistModule.Id));
            var open = store.CreateEmpty("Dokumenty");
            store.SetMediaFolder("Dokumenty", media);

            // Create 1 booklet (4 default pages) and 1 accordionFold (3 panels)
            var d1 = RecordDraft.New();
            d1.SetText("title", "Brožura Liberec 1928");
            d1.SetText("documentType", "booklet");
            var d2 = RecordDraft.New();
            d2.SetText("title", "Leporelo Krkonoše");
            d2.SetText("documentType", "accordionFold");

            store.Commit(open, c =>
            {
                string id1 = c.Add(d1, DateTimeOffset.UtcNow);
                string id2 = c.Add(d2, DateTimeOffset.UtcNow);
                c.AddAccordionPanel(id2, doubleSided: true, insertAtPanel: null, DateTimeOffset.UtcNow);
                var ov1 = DocumentStructure.Read(c.Items.Single(x => x.Id == id1));
                for (int i = 0; i < Math.Min(4, ov1.MainPages.Count); i++)
                    c.SetPageImageById(id1, ov1.MainPages[i].Ref, $"page_{i + 1}.png", $"page_{i + 1}.png", $"page_{i + 1}.png", DateTimeOffset.UtcNow);
                var ov2 = DocumentStructure.Read(c.Items.Single(x => x.Id == id2));
                for (int i = 0; i < Math.Min(3, ov2.Panels.Count); i++)
                    if (ov2.Panels[i].SideA is { } sideA)
                        c.SetPageImageById(id2, sideA.Ref, $"page_{i + 1}.png", $"page_{i + 1}.png", $"page_{i + 1}.png", DateTimeOffset.UtcNow);
            });

            var reloaded = store.Open("Dokumenty");
            var search = new CatalogSearch(reloaded.Catalog);
            var list = search.Run(new CatalogQuery { Sort = CatalogSort.Id });
            Check(list.Count == 2, "Expected 2 multi-page records");

            using var images = new ArchivistImageService();
            using var thumbHost = new Control();
            thumbHost.CreateControl();
            using var thumbs = new ThumbnailManager(thumbHost, new ThumbnailCache(store.ThumbnailFolder, images), images);
            var context = GalleryViewerContext.FromSelection(list, list[0]);
            var ov = DocumentStructure.Read(list[0].Item);

            foreach (bool dark in new[] { true, false })
            {
                using var dlg = new MultiPageViewerDialog(new DialogTheme(dark), ov, context.CurrentTitle, "Dokumenty", media, thumbs, images, GalleryViewerContext.FromSelection(list, list[0]));
                dlg.StartPosition = FormStartPosition.Manual;
                dlg.Location = new(-20000, -20000);
                dlg.Opacity = 0;
                dlg.ShowInTaskbar = false;
                dlg.Show();
                Application.DoEvents();
                Thread.Sleep(250);
                Application.DoEvents();

                Check(dlg.RecordIndex == 0 && !dlg.CanPreviousRecord && dlg.CanNextRecord, "MultiPage initial record state");
                Check(dlg.Mode == MultiPageViewerDialog.ViewMode.Spread && dlg.ActiveIndex == 0, "Booklet should open in Spread index 0");

                // Plain Right advances spread WITHOUT changing record!
                SendKey(dlg, Keys.Right);
                Application.DoEvents();
                Check(dlg.RecordIndex == 0 && dlg.ActiveIndex == 1, "Plain Right should advance spread within booklet");

                // Ctrl+Right switches to Leporelo (record 2 / 2, AccordionStrip mode)!
                SendKey(dlg, Keys.Control | Keys.Right);
                Application.DoEvents();
                Thread.Sleep(250);
                Application.DoEvents();
                Check(dlg.RecordIndex == 1 && dlg.CanPreviousRecord && !dlg.CanNextRecord && dlg.Mode == MultiPageViewerDialog.ViewMode.AccordionStrip,
                    $"Ctrl+Right should switch to AccordionStrip record 2/2 (idx={dlg.RecordIndex}, mode={dlg.Mode})");
                Check(dlg.RecordPositionText.Contains("2 / 2", StringComparison.Ordinal) && dlg.RecordPositionText.Contains("Leporelo Krkonoše", StringComparison.Ordinal),
                    "MultiPage record position/title: " + dlg.RecordPositionText);

                SaveCapture(dlg, screenshots, $"her15-multipage-viewer-{(dark ? "dark" : "light")}");

                // Ctrl+Left returns cleanly to Booklet (1 / 2)
                SendKey(dlg, Keys.Control | Keys.Left);
                Application.DoEvents();
                Check(dlg.RecordIndex == 0 && dlg.Mode == MultiPageViewerDialog.ViewMode.Spread, "Ctrl+Left should return to booklet");
                dlg.Close();
            }
        }
        finally { CleanupDir(root); }
    }

    private sealed class StubBridge(DateTimeOffset createdUtc, string fingerprint) : ICatalogBackupBridge
    {
        public Task<CatalogBackupMatch?> FindMatchingArchiveAsync(string fp, CancellationToken token = default) => Task.FromResult<CatalogBackupMatch?>(null);
        public Task<CatalogBackupMatch> CreateCatalogArchiveAsync(CancellationToken token = default) => throw new InvalidOperationException("HER-142-01: CreateCatalogArchiveAsync must NEVER be called!");
        public Task<bool> ProtectArchiveAsync(Guid backupId, CancellationToken token = default) => Task.FromResult(true);
        public Task<CatalogBackupMatch?> FindArchiveByIdAsync(Guid backupId, string fp, CancellationToken token = default) => Task.FromResult<CatalogBackupMatch?>(null);
        public Task<CatalogBackupMatch?> FindLatestArchiveAsync(CancellationToken token = default) =>
            Task.FromResult<CatalogBackupMatch?>(new CatalogBackupMatch(Guid.NewGuid(), "managed-latest.rhbackup", createdUtc, fingerprint, IsManaged: true, IsPinned: false));
    }
}
