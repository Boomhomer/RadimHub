using System.IO.Compression;
using System.Security.Cryptography;
using System.Text.Json;
using RadimHub.Backup;
using RadimHub.Mastermind;
using RadimHub.Modules.Rozcestnik;
using RadimHub.Restore;
using RadimHub.Shell;
using RadimHub.Shell.BackupV2;
using SkiaSharp;

internal static partial class BackupLab
{
    private sealed class HeadlessV2 : IDisposable
    {
        public ShellComposition Composition { get; }
        public MainForm Form { get; }
        public V2Live V2 { get; }
        private readonly object _pages;

        public HeadlessV2(LiveRoot live)
        {
            ShellBackupScheduler.FirstCheck = TimeSpan.FromHours(1);
            Composition = ShellComposition.Start(live.Paths, live.Links);
            Require(Composition.CanOpenEditors, "HeadlessV2 start failed: " + Composition.Startup.Outcome);
            // Do NOT call Form.Show() -> OnFormClosing/modal "Nastavení nebylo uloženo" never fires on Dispose!
            Form = Composition.CreateShell(new RozcestnikModule(Composition.Lifecycle.EnterWriter, live.Links));
            V2 = Composition.V2 ?? throw new InvalidOperationException("V2Live chybí.");
            _pages = V2.Pages(new(Composition.Tasks));
        }

        public void Dispose()
        {
            _ = _pages;
            Form.Dispose();
        }
    }

    private static byte[] MakeStoragePng(int w, int h, SKColor color)
    {
        using var surface = SKSurface.Create(new SKImageInfo(w, h, SKColorType.Bgra8888, SKAlphaType.Premul));
        surface.Canvas.Clear(color);
        using var img = surface.Snapshot();
        using var data = img.Encode(SKEncodedImageFormat.Png, 100);
        return data.ToArray();
    }

    private static string FileSha256(string path) =>
        Convert.ToHexString(SHA256.HashData(File.ReadAllBytes(path))).ToLowerInvariant();

    internal static void RunMastermindStorageSuite()
    {
        string root = Path.Combine(Path.GetTempPath(), "rh-mm-storage-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(root);
        try
        {
            Test01_Upgrade060AndIdempotency(Path.Combine(root, "s01-upgrade"));
            Test02_InterruptedMigrationRecovery(Path.Combine(root, "s02-recovery"));
            Test03_RestoreLegacy060BackupAndNew061RoundTrip(Path.Combine(root, "s03-legacy-backup"));
            Test04_FullCapacity63Maps128Icons32TemplatesBackupRestore(Path.Combine(root, "s04-full-capacity"));
            Test05_ContainerIntegrityCorruptionRejected(Path.Combine(root, "s05-integrity"));
            Test06_Fix01NonDestructiveCleanupConflicts(Path.Combine(root, "s06-fix01-conflicts"));
            Test07_Fix02LegacyBackupCrossValidationRejectedBeforeApply(Path.Combine(root, "s07-fix02-legacy-validation"));
        }
        finally
        {
            if (Directory.Exists(root)) Directory.Delete(root, true);
        }
    }

    private static void Test01_Upgrade060AndIdempotency(string dir)
    {
        var store = new ManagedMaps(dir);
        store.EnsureStore();

        // Build authentic 0.6.0 loose-file storage layout: library.json + i-<32hex>.png + t-<guid>.mmtemplate + map.mmind
        var icons = new List<(CustomIconRef Ref, byte[] Bytes)>();
        for (int i = 0; i < 3; i++)
        {
            byte[] png = MakeStoragePng(24, 24, new SKColor((byte)(40 + i * 60), 120, 200, 255));
            var ic = IconLibrary.LoadAndValidatePng(png, $"StaraIkona{i + 1}");
            File.WriteAllBytes(Path.Combine(store.Folder, ManagedMaps.LegacyIconFileName32(ic.Sha256)), png);
            icons.Add((ic, png));
        }

        var tpls = new List<(string Id, string FileName, byte[] Bytes)>();
        for (int i = 0; i < 2; i++)
        {
            string id = Guid.NewGuid().ToString("N");
            string file = ManagedMaps.TemplateFileName(id);
            byte[] bytes = MapFile.SerializeTemplateBytes(i == 0 ? MapTemplates.Plan() : MapTemplates.Meeting());
            File.WriteAllBytes(Path.Combine(store.Folder, file), bytes);
            tpls.Add((id, file, bytes));
        }

        var map = Map.New();
        map = map.Add(map.RootId, default, out var nid).Change([nid], n => n with
        {
            Text = "Uzel 0.6.0",
            GraphicIcon = NodeIcon.FromCustom(icons[0].Ref)
        });
        MapFile.Write(Path.Combine(store.Folder, "Projekt060.mmind"), map, null, staging: store.Parent);

        var lib060 = Library.Empty with
        {
            Maps = [new LibraryEntry("Projekt060.mmind", "Práce", true, DateTimeOffset.UtcNow)],
            Themes = [new NamedTheme("Můj motiv 060", MapTheme.Sand)],
            FavoriteIcons = ["builtin:prio-star", "custom:" + icons[0].Ref.Sha256],
            CustomIcons = icons.Select(x => new LibraryIconEntry(x.Ref.Sha256, x.Ref.Name, x.Ref.Width, x.Ref.Height)).ToArray(),
            Palettes = [new BranchPalette("Paleta 060", [0x112233, 0x445566])],
            Presets = [new StylePreset("Preset 060", PresetTarget.Node, new StyleOverride { Fill = 0xffeecc })],
            Templates = tpls.Select((t, idx) => new LibraryTemplateEntry(t.Id, $"Šablona {idx + 1}", "Plánování", t.FileName, DateTimeOffset.UtcNow)).ToArray()
        };
        lib060.Write(Path.Combine(store.Folder, ManagedMaps.Catalogue), store.Parent);

        // Run migration 0.6.0 -> 0.6.1
        bool migrated = store.MigrateLegacyStorageIfNeeded();
        Require(migrated, "0.6.0 storage must migrate to library.mmpack");
        Require(File.Exists(Path.Combine(store.Folder, ManagedMaps.LibraryPack)), "library.mmpack must exist after migration");
        Require(!File.Exists(Path.Combine(store.Folder, ManagedMaps.Catalogue)), "old library.json must be removed after verified migration");
        Require(!Directory.EnumerateFiles(store.Folder, "i-*.png").Any(), "old loose icon files must be removed");
        Require(!Directory.EnumerateFiles(store.Folder, "t-*.mmtemplate").Any(), "old loose template files must be removed");

        var afterLib = store.ReadLibrary();
        Require(afterLib.CustomIcons.Length == 3 && afterLib.Templates.Length == 2, "All 3 icons and 2 templates must survive migration");
        Require(afterLib.FavoriteIcons.Contains("custom:" + icons[0].Ref.Sha256), "Favorite icons must survive migration");
        foreach (var (ic, bytes) in icons)
            Require(store.ReadCustomIconBytes(ic.Sha256)!.SequenceEqual(bytes), $"Icon {ic.Name} SHA-256 mismatch after migration");
        foreach (var t in tpls)
            Require(store.ReadCustomTemplate(t.FileName).Nodes.Length >= 4, $"Template {t.FileName} unreadable after migration");

        // Idempotency: repeated migration returns false and preserves exact SHA-256
        string packShaBefore = FileSha256(Path.Combine(store.Folder, ManagedMaps.LibraryPack));
        bool secondRun = store.MigrateLegacyStorageIfNeeded();
        Require(!secondRun, "Repeated migration must be a no-op");
        Require(FileSha256(Path.Combine(store.Folder, ManagedMaps.LibraryPack)) == packShaBefore, "Repeated migration must not alter library.mmpack");
        Console.WriteLine("  [STORAGE-01] 0.6.0 -> 0.6.1 upgrade & idempotency PASS");
    }

    private static void Test02_InterruptedMigrationRecovery(string dir)
    {
        // Case A: valid library.mmpack + leftover legacy library.json & i-*.png (crash right before cleanup)
        var storeA = new ManagedMaps(Path.Combine(dir, "case-a"));
        storeA.EnsureStore();
        byte[] pngA = MakeStoragePng(16, 16, SKColors.Teal);
        var libA = storeA.ImportCustomIconTransactional(pngA, "CrashIcon", null, out var entryA, out _);
        // Simulate leftover legacy files next to valid library.mmpack
        libA.Write(Path.Combine(storeA.Folder, ManagedMaps.Catalogue), storeA.Parent);
        File.WriteAllBytes(Path.Combine(storeA.Folder, ManagedMaps.LegacyIconFileName32(entryA.Sha256)), pngA);
        bool recoveredA = storeA.MigrateLegacyStorageIfNeeded();
        Require(recoveredA && !File.Exists(Path.Combine(storeA.Folder, ManagedMaps.Catalogue))
            && !File.Exists(Path.Combine(storeA.Folder, ManagedMaps.LegacyIconFileName32(entryA.Sha256))),
            "Crash recovery Case A must clean up verified legacy leftovers");
        Require(storeA.ReadCustomIconBytes(entryA.Sha256)!.SequenceEqual(pngA), "Icon bytes intact after Case A recovery");

        // Case B: corrupt/truncated library.mmpack + intact legacy library.json & i-*.png -> rebuilds cleanly
        var storeB = new ManagedMaps(Path.Combine(dir, "case-b"));
        storeB.EnsureStore();
        byte[] pngB = MakeStoragePng(16, 16, SKColors.Coral);
        var icB = IconLibrary.LoadAndValidatePng(pngB, "RebuildIcon");
        File.WriteAllBytes(Path.Combine(storeB.Folder, ManagedMaps.LegacyIconFileName32(icB.Sha256)), pngB);
        var libB = Library.Empty with { CustomIcons = [new LibraryIconEntry(icB.Sha256, icB.Name, icB.Width, icB.Height)] };
        libB.Write(Path.Combine(storeB.Folder, ManagedMaps.Catalogue), storeB.Parent);
        File.WriteAllBytes(Path.Combine(storeB.Folder, ManagedMaps.LibraryPack), "CORRUPT_TRUNCATED_ZIP"u8.ToArray());

        bool recoveredB = storeB.MigrateLegacyStorageIfNeeded();
        Require(recoveredB && storeB.ReadLibrary().CustomIcons.Length == 1, "Crash recovery Case B must rebuild from intact legacy files");
        Require(storeB.ReadCustomIconBytes(icB.Sha256)!.SequenceEqual(pngB), "Icon bytes intact after Case B rebuild");
        Console.WriteLine("  [STORAGE-01] Interrupted migration recovery (Cases A & B) PASS");
    }

    private static void Test03_RestoreLegacy060BackupAndNew061RoundTrip(string dir)
    {
        // Build a real Backup V2 archive in 0.6.0 loose-file format using a legacy-format backup adapter,
        // then restore it via production MastermindTransfer 0.6.1 into a clean profile!
        var legacySource = new LiveRoot(Path.Combine(dir, "legacy-src"));
        var cleanDest = new LiveRoot(Path.Combine(dir, "legacy-dst"));
        var legacyFolder = new ManagedMaps(legacySource.Paths.ModuleDirectory(MastermindModule.Id));
        legacyFolder.EnsureStore();

        byte[] png = MakeStoragePng(24, 24, SKColors.DarkMagenta);
        var ic = IconLibrary.LoadAndValidatePng(png, "Legacy060Icon");
        string iconFile = ManagedMaps.LegacyIconFileName32(ic.Sha256);
        File.WriteAllBytes(Path.Combine(legacyFolder.Folder, iconFile), png);

        string tplId = Guid.NewGuid().ToString("N");
        string tplFile = ManagedMaps.TemplateFileName(tplId);
        byte[] tplBytes = MapFile.SerializeTemplateBytes(MapTemplates.Plan());
        File.WriteAllBytes(Path.Combine(legacyFolder.Folder, tplFile), tplBytes);

        var map = Map.New();
        map = map.Add(map.RootId, default, out var nid).Change([nid], n => n with { Text = "Mapa z 0.6.0", GraphicIcon = NodeIcon.FromCustom(ic) });
        MapFile.Write(Path.Combine(legacyFolder.Folder, "StaraMapa.mmind"), map, null, staging: legacyFolder.Parent);

        var lib060 = Library.Empty with
        {
            Maps = [new LibraryEntry("StaraMapa.mmind", "Archiv", true, DateTimeOffset.UtcNow)],
            CustomIcons = [new LibraryIconEntry(ic.Sha256, ic.Name, ic.Width, ic.Height)],
            Templates = [new LibraryTemplateEntry(tplId, "Stará šablona", "Plánování", tplFile, DateTimeOffset.UtcNow)]
        };
        lib060.Write(Path.Combine(legacyFolder.Folder, ManagedMaps.Catalogue), legacyFolder.Parent);

        // Produce a genuine Backup V2 archive containing the 0.6.0 logical IDs: library, m-StaraMapa, i-<32hex>, t-<32hex>
        string legacyArchivePath = Path.Combine(dir, "backup-060.rhbackup");
        var legacyAdapter = BackupAdapter.Create(MastermindModule.Id, 1, _ => ValueTask.FromResult(new { Storage = "maps" }), _ => { })
            .WithFiles(token =>
            {
                var names = new[] { ManagedMaps.Catalogue, "StaraMapa.mmind", iconFile, tplFile };
                var streams = new List<FileStream>();
                var files = new List<BinaryBackupFile>();
                foreach (var name in names)
                {
                    string p = Path.Combine(legacyFolder.Folder, name);
                    var s = BackupContentReader.OpenStableFile(p);
                    streams.Add(s);
                    string digest = DiskTransaction.Hash(s, token);
                    s.Position = 0;
                    string fid = name == ManagedMaps.Catalogue ? "library"
                        : name.EndsWith(".mmind") ? "m-" + Path.GetFileNameWithoutExtension(name)
                        : name.EndsWith(".png") ? Path.GetFileNameWithoutExtension(name)
                        : Path.GetFileNameWithoutExtension(name);
                    files.Add(new(fid, name, s.Length, LocalBackupFile.Identify(s.SafeFileHandle, p), digest, Deflate: name == ManagedMaps.Catalogue));
                }
                return ValueTask.FromResult(BinaryBackupSnapshot.Create(
                    legacyFolder.Folder,
                    JsonSerializer.SerializeToElement(new { storage = "maps" }),
                    files, [],
                    new ActionDisposable(() => { foreach (var s in streams) s.Dispose(); }),
                    () => true));
            });
        var engine = new BackupEngine(new BackupRegistry([legacyAdapter]));
        using (var outStream = File.Create(legacyArchivePath))
        {
            var manifest = Pumped(() => engine.WriteV2CandidateAsync(outStream, [MastermindModule.Id], CancellationToken.None));
            Require(manifest.Components.Length == 1, "Legacy 0.6.0 backup archive creation failed");
        }
        Require(File.Exists(legacyArchivePath), "Legacy 0.6.0 backup archive file missing");

        // Restore the 0.6.0 archive via production HeadlessV2 into cleanDest!
        using (var destShell = new HeadlessV2(cleanDest))
        {
            var v2 = destShell.V2;
            var imported = Pumped(() => v2.ImportAsync(legacyArchivePath, CancellationToken.None));
            Require(imported is { State: V2PublicationState.Verified, Receipt.FileName: not null }, "Import of 0.6.0 archive must succeed");
            string archived = Path.Combine(v2.Archives, imported.Receipt!.FileName!);
            _ = Pumped(() => v2.Verify(archived, CancellationToken.None));
            var plan = Pumped(() => v2.Preview(archived, [MastermindModule.Id], RestoreMode.Replace, false, []));
            try
            {
                var res = Pumped(() => v2.ApplyAsync(plan, plan.ConfirmationHash, CancellationToken.None));
                Require(res.Transaction.Outcome == RestoreOutcome.Committed, "Restore of 0.6.0 backup must commit");
            }
            finally { Pumped(async () => { await plan.DisposeAsync(); return true; }); }
        }

        // Verify restored 0.6.0 data and seamless upgrade to 0.6.1 library.mmpack
        var destStore = new ManagedMaps(cleanDest.Paths.ModuleDirectory(MastermindModule.Id));
        Require(destStore.MigrateLegacyStorageIfNeeded(), "Restored 0.6.0 storage should migrate cleanly to library.mmpack");
        Require(destStore.ReadCustomIconBytes(ic.Sha256)!.SequenceEqual(png), "Restored 0.6.0 icon SHA-256 mismatch");
        Require(destStore.ReadCustomTemplate(tplFile).Nodes.Length >= 4, "Restored 0.6.0 template unreadable");
        Require(MapFile.Read(Path.Combine(destStore.Folder, "StaraMapa.mmind"), out _).Map.Nodes.Any(n => n.Text == "Mapa z 0.6.0"), "Restored 0.6.0 map unreadable");
        Console.WriteLine("  [STORAGE-02] Restore legacy 0.6.0 Backup V2 archive -> clean profile + upgrade PASS");
    }

    private static void Test04_FullCapacity63Maps128Icons32TemplatesBackupRestore(string dir)
    {
        var srcRoot = new LiveRoot(Path.Combine(dir, "cap-src"));
        var dstRoot = new LiveRoot(Path.Combine(dir, "cap-dst"));
        var srcStore = new ManagedMaps(srcRoot.Paths.ModuleDirectory(MastermindModule.Id));
        srcStore.EnsureStore();

        // Populate simultaneously: 128 unique icons + 32 custom templates + 63 managed maps!
        var iconShas = new List<(string Sha, byte[] Bytes)>();
        for (int i = 0; i < ManagedMaps.IconLimit; i++)
        {
            byte[] png = MakeStoragePng(16, 16, new SKColor((byte)(i * 2), (byte)(255 - i), (byte)((i * 11) % 256), 255));
            srcStore.ImportCustomIconTransactional(png, $"I{i + 1}", null, out var entry, out _);
            iconShas.Add((entry.Sha256, png));
        }

        var tplFiles = new List<string>();
        var baseTpl = MapTemplates.Meeting();
        for (int i = 0; i < ManagedMaps.TemplateLimit; i++)
        {
            srcStore.SaveCustomTemplateTransactional(baseTpl, $"Sablona {i + 1}", "Test", null, out var entry);
            tplFiles.Add(entry.FileName);
        }

        var baseMap = Map.New();
        var mapEntries = new List<LibraryEntry>();
        for (int i = 0; i < ManagedMaps.MapLimit; i++)
        {
            string name = $"mapa-{i + 1:D2}.mmind";
            MapFile.Write(Path.Combine(srcStore.Folder, name), baseMap, null, staging: srcStore.Parent);
            mapEntries.Add(new LibraryEntry(name, "Kapacita", i == 0, DateTimeOffset.UtcNow));
        }
        var curLib = srcStore.ReadLibrary();
        srcStore.WriteLibrary(curLib with { Maps = mapEntries.ToArray() });

        // Verify total file count in managed/maps == 64 (63 maps + 1 library.mmpack)
        int totalFiles = Directory.EnumerateFileSystemEntries(srcStore.Folder).Count();
        Require(totalFiles == 64, $"Expected exactly 64 files in managed/maps (63 maps + library.mmpack), got {totalFiles}");

        // Verify 129th unique icon is rejected WITHOUT changing library.mmpack SHA-256
        string packShaBefore129 = FileSha256(Path.Combine(srcStore.Folder, ManagedMaps.LibraryPack));
        bool rejected129 = false;
        try { srcStore.ImportCustomIconTransactional(MakeStoragePng(16, 16, new SKColor(9, 8, 7, 255)), "I129", null, out _, out _); }
        catch (InvalidDataException) { rejected129 = true; }
        Require(rejected129, "129th unique icon must be rejected at full capacity");
        Require(FileSha256(Path.Combine(srcStore.Folder, ManagedMaps.LibraryPack)) == packShaBefore129, "Rejected 129th icon must not change library.mmpack");

        // Real Backup V2 publish of full capacity (63 maps + 128 icons + 32 templates)
        string archive;
        using (var srcShell = new HeadlessV2(srcRoot))
        {
            var v2 = srcShell.V2;
            var review = v2.InspectSelection([MastermindModule.Id]);
            archive = review.File;
            var pub = Pumped(() => v2.Publish(review, true, null));
            Require(pub.State == V2PublicationState.Verified && File.Exists(archive), "Full capacity 0.6.1 Backup V2 publish failed: " + pub.State);
        }

        // Real Backup V2 restore into clean profile
        using (var dstShell = new HeadlessV2(dstRoot))
        {
            var v2 = dstShell.V2;
            var imported = Pumped(() => v2.ImportAsync(archive, CancellationToken.None));
            Require(imported is { State: V2PublicationState.Verified, Receipt.FileName: not null }, "Import of full capacity 0.6.1 backup failed");
            string archived = Path.Combine(v2.Archives, imported.Receipt!.FileName!);
            _ = Pumped(() => v2.Verify(archived, CancellationToken.None));
            var plan = Pumped(() => v2.Preview(archived, [MastermindModule.Id], RestoreMode.Replace, false, []));
            try
            {
                var res = Pumped(() => v2.ApplyAsync(plan, plan.ConfirmationHash, CancellationToken.None));
                Require(res.Transaction.Outcome == RestoreOutcome.Committed, "Restore of full capacity 0.6.1 backup failed");
            }
            finally { Pumped(async () => { await plan.DisposeAsync(); return true; }); }
        }

        // Verify restored profile has all 63 maps, 128 icons, 32 templates and identical library.mmpack SHA-256
        var dstStore = new ManagedMaps(dstRoot.Paths.ModuleDirectory(MastermindModule.Id));
        var dstLib = dstStore.ReadLibrary();
        Require(dstLib.Maps.Length == 63 && dstLib.CustomIcons.Length == 128 && dstLib.Templates.Length == 32,
            $"Restored counts mismatch: maps={dstLib.Maps.Length}, icons={dstLib.CustomIcons.Length}, tpls={dstLib.Templates.Length}");
        Require(FileSha256(Path.Combine(dstStore.Folder, ManagedMaps.LibraryPack)) == packShaBefore129, "Restored library.mmpack SHA-256 mismatch");
        Require(dstStore.ReadCustomIconBytes(iconShas[0].Sha)!.SequenceEqual(iconShas[0].Bytes), "Restored icon 0 mismatch");
        Require(dstStore.ReadCustomIconBytes(iconShas[127].Sha)!.SequenceEqual(iconShas[127].Bytes), "Restored icon 128 mismatch");
        Require(dstStore.ReadCustomTemplate(tplFiles[31]).Nodes.Length >= 4, "Restored template 32 unreadable");
        Console.WriteLine("  [STORAGE-04/05] Full capacity (63 maps + 128 icons + 32 templates) Backup V2 round-trip PASS");
    }

    private static void Test05_ContainerIntegrityCorruptionRejected(string dir)
    {
        var store = new ManagedMaps(Path.Combine(dir, "corrupt"));
        store.EnsureStore();
        byte[] png = MakeStoragePng(16, 16, SKColors.Gold);
        store.ImportCustomIconTransactional(png, "Integrita", null, out var entry, out _);

        // Corrupt library.mmpack by removing the icon entry while leaving it referenced in library.json
        string packPath = Path.Combine(store.Folder, ManagedMaps.LibraryPack);
        string corruptPack = Path.Combine(dir, "missing-entry.mmpack");
        using (var srcZip = ZipFile.OpenRead(packPath))
        using (var dstZip = ZipFile.Open(corruptPack, ZipArchiveMode.Create))
        {
            foreach (var e in srcZip.Entries)
            {
                if (e.FullName == ManagedMaps.IconPackEntry(entry.Sha256)) continue;
                using var ins = e.Open();
                using var outs = dstZip.CreateEntry(e.FullName).Open();
                ins.CopyTo(outs);
            }
        }
        File.Copy(corruptPack, packPath, overwrite: true);

        bool readRejected = false;
        try { _ = store.ReadLibrary(); }
        catch (InvalidDataException) { readRejected = true; }
        Require(readRejected, "Missing icon entry inside library.mmpack must be rejected on ReadLibrary");

        // Backup capture must also reject the corrupted container
        var adapter = MastermindTransfer.Backup(Path.Combine(dir, "corrupt"));
        var badEngine = new BackupEngine(new BackupRegistry([adapter]));
        bool backupRejected = false;
        try
        {
            using var ms = new MemoryStream();
            Pumped(() => badEngine.WriteV2CandidateAsync(ms, [MastermindModule.Id], CancellationToken.None));
        }
        catch { backupRejected = true; }
        Require(backupRejected, "Backup V2 capture must reject library.mmpack with missing icon entry");
        Console.WriteLine("  [STORAGE-03] Missing entry inside library.mmpack safely rejected PASS");
    }

    private static void Test06_Fix01NonDestructiveCleanupConflicts(string dir)
    {
        var store = new ManagedMaps(dir);
        store.EnsureStore();
        byte[] realPng = MakeStoragePng(24, 24, SKColors.DodgerBlue);
        byte[] conflictPng = MakeStoragePng(24, 24, SKColors.Crimson);
        var lib = store.ImportCustomIconTransactional(realPng, "RealIcon", null, out var entry, out _);

        string loosePath = Path.Combine(store.Folder, ManagedMaps.LegacyIconFileName32(entry.Sha256));

        // 1. Matching content -> safely removed
        File.WriteAllBytes(loosePath, realPng);
        store.MigrateLegacyStorageIfNeeded();
        Require(!File.Exists(loosePath), "FIX-01: identical loose icon file should be cleaned up");

        // 2. Different content under the SAME filename -> preserved and diagnosed!
        File.WriteAllBytes(loosePath, conflictPng);
        string conflictSha = FileSha256(loosePath);
        store.MigrateLegacyStorageIfNeeded();
        Require(File.Exists(loosePath) && FileSha256(loosePath) == conflictSha, "FIX-01: conflicting loose icon with different bytes MUST NOT be deleted");
        var (_, orphans1) = store.DiagnoseAssets();
        Require(orphans1.Contains(Path.GetFileName(loosePath)), "FIX-01: conflicting loose icon must be diagnosed");

        // 3. Conflicting library.json next to valid library.mmpack -> preserved and diagnosed!
        var conflictLib = lib with { Themes = [new NamedTheme("KonfliktniMotiv", MapTheme.Night)] };
        string legacyJsonPath = Path.Combine(store.Folder, ManagedMaps.Catalogue);
        conflictLib.Write(legacyJsonPath, store.Parent);
        string conflictJsonSha = FileSha256(legacyJsonPath);
        store.MigrateLegacyStorageIfNeeded();
        Require(File.Exists(legacyJsonPath) && FileSha256(legacyJsonPath) == conflictJsonSha, "FIX-01: conflicting library.json MUST NOT be deleted");
        var (_, orphans2) = store.DiagnoseAssets();
        Require(orphans2.Contains(ManagedMaps.Catalogue), "FIX-01: conflicting library.json must be diagnosed");

        // 4. Conflicting icons.mmassets archive (same entry name, different content) -> preserved and diagnosed!
        string legArchPath = Path.Combine(store.Folder, ManagedMaps.LegacyIconsArchive);
        using (var z = ZipFile.Open(legArchPath, ZipArchiveMode.Create))
        {
            using var es = z.CreateEntry($"{entry.Sha256}.png").Open();
            es.Write(conflictPng, 0, conflictPng.Length);
        }
        string conflictArchSha = FileSha256(legArchPath);
        store.MigrateLegacyStorageIfNeeded();
        Require(File.Exists(legArchPath) && FileSha256(legArchPath) == conflictArchSha, "FIX-01: conflicting icons.mmassets archive MUST NOT be deleted");
        var (_, orphans3) = store.DiagnoseAssets();
        Require(orphans3.Contains(ManagedMaps.LegacyIconsArchive), "FIX-01: conflicting icons.mmassets must be diagnosed");

        // 5. Repeated migration keeps all conflicting artifacts intact and library.mmpack valid
        store.MigrateLegacyStorageIfNeeded();
        Require(File.Exists(loosePath) && File.Exists(legacyJsonPath) && File.Exists(legArchPath), "FIX-01: repeated migration must not delete conflicting files");
        Require(store.ReadCustomIconBytes(entry.Sha256)!.SequenceEqual(realPng), "FIX-01: verified library.mmpack content must remain intact");
        Console.WriteLine("  [FIX-01] Non-destructive SHA-256 content-verified cleanup & conflict preservation PASS");
    }

    private static void Test07_Fix02LegacyBackupCrossValidationRejectedBeforeApply(string dir)
    {
        // Seed destination profile with existing data that must remain untouched on rejected restore previews
        var dstRoot = new LiveRoot(Path.Combine(dir, "dst-untouched"));
        var dstStore = new ManagedMaps(dstRoot.Paths.ModuleDirectory(MastermindModule.Id));
        dstStore.EnsureStore();
        string dstMapPath = Path.Combine(dstStore.Folder, "CilovaMapa.mmind");
        MapFile.Write(dstMapPath, Map.New(), null, staging: dstStore.Parent);
        dstStore.WriteLibrary(Library.Empty.Remember("CilovaMapa.mmind"));
        string dstMapShaBefore = FileSha256(dstMapPath);
        string dstLibShaBefore = FileSha256(Path.Combine(dstStore.Folder, ManagedMaps.Catalogue));

        byte[] png24 = MakeStoragePng(24, 24, SKColors.MediumSeaGreen);
        var realIcon = IconLibrary.LoadAndValidatePng(png24, "TestIcon");
        string iconFile32 = ManagedMaps.LegacyIconFileName32(realIcon.Sha256);

        string BuildBadLegacyArchive(string caseName, Library catalog, bool includeIconFile)
        {
            string srcDir = Path.Combine(dir, "src-" + caseName);
            var sStore = new ManagedMaps(srcDir);
            sStore.EnsureStore();
            catalog.Write(Path.Combine(sStore.Folder, ManagedMaps.Catalogue), sStore.Parent);
            var memberNames = new List<string> { ManagedMaps.Catalogue };
            if (includeIconFile)
            {
                File.WriteAllBytes(Path.Combine(sStore.Folder, iconFile32), png24);
                memberNames.Add(iconFile32);
            }
            string archivePath = Path.Combine(dir, $"bad-{caseName}.rhbackup");
            var adapter = BackupAdapter.Create(MastermindModule.Id, 1, _ => ValueTask.FromResult(new { Storage = "maps" }), _ => { })
                .WithFiles(token =>
                {
                    var streams = new List<FileStream>();
                    var files = new List<BinaryBackupFile>();
                    foreach (var name in memberNames)
                    {
                        string p = Path.Combine(sStore.Folder, name);
                        var s = BackupContentReader.OpenStableFile(p);
                        streams.Add(s);
                        string digest = DiskTransaction.Hash(s, token);
                        s.Position = 0;
                        string fid = name == ManagedMaps.Catalogue ? "library" : Path.GetFileNameWithoutExtension(name);
                        files.Add(new(fid, name, s.Length, LocalBackupFile.Identify(s.SafeFileHandle, p), digest, Deflate: name == ManagedMaps.Catalogue));
                    }
                    return ValueTask.FromResult(BinaryBackupSnapshot.Create(
                        sStore.Folder,
                        JsonSerializer.SerializeToElement(new { storage = "maps" }),
                        files, [],
                        new ActionDisposable(() => { foreach (var s in streams) s.Dispose(); }),
                        () => true));
                });
            var engine = new BackupEngine(new BackupRegistry([adapter]));
            using var outStream = File.Create(archivePath);
            _ = Pumped(() => engine.WriteV2CandidateAsync(outStream, [MastermindModule.Id], CancellationToken.None));
            return archivePath;
        }

        // Case 1: Full SHA-256 mismatch (same first 32 hex chars as filename, different tail 32 hex chars)
        string fakeTailSha = realIcon.Sha256[..32] + new string('0', 32);
        if (fakeTailSha == realIcon.Sha256) fakeTailSha = realIcon.Sha256[..32] + new string('f', 32);
        string archBadSha = BuildBadLegacyArchive("sha-mismatch",
            Library.Empty with { CustomIcons = [new LibraryIconEntry(fakeTailSha, "BadSha", 24, 24)] }, includeIconFile: true);

        // Case 2: Dimension mismatch (library claims 64x64, actual PNG is 24x24)
        string archBadDims = BuildBadLegacyArchive("dim-mismatch",
            Library.Empty with { CustomIcons = [new LibraryIconEntry(realIcon.Sha256, "BadDims", 64, 64)] }, includeIconFile: true);

        // Case 3: Missing icon file referenced in library.json
        string archMissing = BuildBadLegacyArchive("missing-icon",
            Library.Empty with { CustomIcons = [new LibraryIconEntry(realIcon.Sha256, "Missing", 24, 24)] }, includeIconFile: false);

        using (var dstShell = new HeadlessV2(dstRoot))
        {
            var v2 = dstShell.V2;
            foreach (var (label, arch) in new[] { ("sha-mismatch", archBadSha), ("dim-mismatch", archBadDims), ("missing-icon", archMissing) })
            {
                var imported = Pumped(() => v2.ImportAsync(arch, CancellationToken.None));
                Require(imported is { State: V2PublicationState.Verified, Receipt.FileName: not null }, $"Import failed for {label}");
                string archived = Path.Combine(v2.Archives, imported.Receipt!.FileName!);
                _ = Pumped(() => v2.Verify(archived, CancellationToken.None));
                bool rejected = false;
                try
                {
                    var plan = Pumped(() => v2.Preview(archived, [MastermindModule.Id], RestoreMode.Replace, false, []));
                    Pumped(async () => { await plan.DisposeAsync(); return true; });
                }
                catch { rejected = true; }
                Require(rejected, $"FIX-02: inconsistent legacy 0.6.0 backup ({label}) MUST be rejected during Preview");
            }
        }

        // Verify destination profile is 100% untouched after all 3 rejected restore attempts
        Require(FileSha256(dstMapPath) == dstMapShaBefore, "FIX-02: destination map was altered after rejected restore");
        Require(FileSha256(Path.Combine(dstStore.Folder, ManagedMaps.Catalogue)) == dstLibShaBefore, "FIX-02: destination library.json was altered after rejected restore");
        Console.WriteLine("  [FIX-02] Legacy 0.6.0 backup cross-validation (SHA-256, dims, missing) rejected before apply PASS");
    }

    private sealed class ActionDisposable(Action dispose) : IDisposable
    {
        public void Dispose() => dispose();
    }
}
