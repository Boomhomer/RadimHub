using System.Text.Json.Nodes;
using RadimHub.Archivist;
using RadimHub.Backup;
using RadimHub.Contracts;
using RadimHub.Controls;
using RadimHub.Modules.Archivist;
using RadimHub.Modules.Archivist.UI;
using RadimHub.Restore;
using RadimHub.Storage;

internal static partial class ArchivistTests
{
    private static void Heritage13WishlistAndCleanup()
    {
        using var env = new Env();
        using var session = new Session(env, size: new(1280, 860));
        string media = Path.Combine(env.Root, "media");
        session.Import(HeritageFixture(media, 6), "Sbírka");
        var view = session.View;
        view.Store.SetMediaFolder("Sbírka", media);
        Press(view, "ArchivistDismiss");

        // --- 1. HER-13-01: Wishlist WANTED card subtle red tint in Light & Dark ---
        var darkLook = new DialogTheme(true);
        var lightLook = new DialogTheme(false);
        foreach (var look in (DialogTheme[])[darkLook, lightLook])
        {
            var normal = GalleryView.WantedCardBack(look, selected: false, hot: false);
            var hover = GalleryView.WantedCardBack(look, selected: false, hot: true);
            var sel = GalleryView.WantedCardBack(look, selected: true, hot: false);
            // Subtle collector red: R channel shifts noticeably warmer relative to G compared to normal Panel, never alarm red (R - G < 80)
            Check((normal.R - normal.G) > (look.Tokens.Panel.R - look.Tokens.Panel.G) + 10, $"WANTED normal tint invalid ({look.Dark}): {normal} vs {look.Tokens.Panel}");
            Check(normal.R - normal.G < 80, $"WANTED tint too garish ({look.Dark}): {normal}");
            Check(hover != normal && sel != normal, $"WANTED hover/selected must stay distinct ({look.Dark}): normal={normal} hover={hover} sel={sel}");
        }

        // Mark P000001 and P000002 as WANTED so both Catalog and Wishlist show WANTED cards
        view.Store.Commit(view.Catalog!, c =>
        {
            foreach (string id in (string[])["P000001", "P000002"])
            {
                var item = c.Items.First(i => i.Id == id);
                var d = RecordDraft.Edit(item);
                d.SetFlag("isWishlist", true);
                d.SetText("wishlistSourceUrl", "Aukro");
                d.SetText("wishlistNote", "Sběratelský kus do ročníku 1912");
                c.Edit(d, DateTimeOffset.UtcNow);
            }
        }, default);
        session.Await(view.Reload());

        if (_screenshots != null)
        {
            // Capture catalog with WANTED cards (100% and 140% scale, Dark & Light)
            session.Shell.SetTheme(HubTheme.Dark);
            Application.DoEvents();
            Capture(session.Shell, "her13-after-catalog-wanted-dark");
            session.Shell.SetTheme(HubTheme.Light);
            Application.DoEvents();
            Capture(session.Shell, "her13-after-catalog-wanted-light");

            // Capture Wishlist view (Dark & Light)
            Press(view, "ArchivistNavWishlist");
            session.Settle();
            session.Shell.SetTheme(HubTheme.Dark);
            Application.DoEvents();
            Capture(session.Shell, "her13-after-wishlist-dark");
            session.Shell.SetTheme(HubTheme.Light);
            Application.DoEvents();
            Capture(session.Shell, "her13-after-wishlist-light");
            Press(view, "ArchivistNavCatalog");
            session.Settle();
        }

        // --- 2. HER-13-01B: Editor image removal (unlink without deleting file on disk) ---
        string frontFile = Path.Combine(media, "0.jpg");
        Check(File.Exists(frontFile), "Original 0.jpg exists before removal");
        view.Pick("P000001");
        view.StartEdit();
        var frontSlot = view.Editor.FrontSlot;
        Check(frontSlot.Stored != null && !frontSlot.PendingRemove, "P000001 front stored");
        var removeBtn = Find<FluentButton>(frontSlot, "ArchivistEditorImage.front.remove");
        Check(removeBtn.Visible, "Odebrat button visible for stored image");
        removeBtn.PerformClick();
        Application.DoEvents();
        Check(frontSlot.PendingRemove && view.Editor.IsDirty, "PendingRemove marks editor dirty");
        // Undo restores stored state
        Find<FluentButton>(frontSlot, "ArchivistEditorImage.front.undo").PerformClick();
        Application.DoEvents();
        Check(!frontSlot.PendingRemove && !view.Editor.IsDirty, "Vrátit clears PendingRemove");
        // Remove again and save
        removeBtn.PerformClick();
        Application.DoEvents();
        bool savedRemove = false;
        session.Await(Task.Run(async () => { })); // settle
        var saveTask = view.SaveDraft();
        session.Await(saveTask);
        savedRemove = saveTask.Result;
        Check(savedRemove, "SaveDraft with PendingRemove succeeds");
        Check(File.Exists(frontFile), "Physical file 0.jpg MUST stay on disk after unlinking!");
        var p1After = view.Catalog!.Catalog.Items.First(i => i.Id == "P000001");
        Check(!MediaSlot.Declared(p1After).Any(s => s.Role == "front" && s.Path.Length > 0), "P000001 front unlinked from catalog");

        // --- 3. HER-13-01B: Diagnostics detection and cleanup of empty/unlinked bindings (repro of import artifacts) ---
        view.Store.Commit(view.Catalog!, c =>
        {
            // Simulate P000440/P000441 empty Rub (imageBackKey/hasBackImage without relativePath) and P000455 empty component page
            var r2 = c.Items.First(i => i.Id == "P000002").Raw;
            r2["hasBackImage"] = true;
            r2["imageBackKey"] = "P000002_back";
            r2.Remove("imageBackRelativePath");
            r2.Remove("imageBackFileName");
            r2.Remove("imageBack");

            var r3 = c.Items.First(i => i.Id == "P000003").Raw;
            var comps = r3["components"] as JsonArray ?? [];
            comps.Add(new JsonObject
            {
                ["id"] = "postalReceipt-1",
                ["componentType"] = "postalReceipt",
                ["pages"] = new JsonArray
                {
                    new JsonObject { ["id"] = "page-1", ["fileName"] = "Scan-2026-04-04_18-50-42.jpg" }
                }
            });
            r3["components"] = comps;
        }, default);
        session.Await(view.Reload());

        using (var diag = new MediaDiagnosticsDialog(new DialogTheme(true), () => view.Catalog, media,
            (_, _, _) => Task.FromResult(false),
            _ => Task.FromResult<int?>(null),
            async empty =>
            {
                var now = DateTimeOffset.UtcNow;
                await Task.Run(() => view.Store.Commit(view.Catalog!, c =>
                {
                    foreach (var slot in empty) c.ClearSlotImage(slot.RecordId, slot.Role, now);
                }, default));
                session.Await(view.Reload());
                return empty.Count;
            }))
        {
            diag.Show(session.Shell);
            session.Await(diag.ScanAsync());
            Check(diag.EmptySlots.Count >= 2, $"Diagnostics should detect >=2 empty slots, got {diag.EmptySlots.Count}");
            var clearBtn = Find<FluentButton>(diag, "ArchivistDiagClearEmpty");
            Check(clearBtn.Visible && clearBtn.Enabled, "Vyčistit prázdné vazby button enabled");
            if (_screenshots != null) Capture(diag, "her13-diagnostics-empty-dark");
            clearBtn.PerformClick();
            // Wait for async cleanup + rescan to finish
            for (int i = 0; i < 120 && (diag.Working || diag.EmptySlots.Count > 0); i++) { Application.DoEvents(); Thread.Sleep(25); }
            Application.DoEvents();
            Check(diag.EmptySlots.Count == 0, $"Empty slots must be 0 after cleanup, got {diag.EmptySlots.Count}");
            diag.Close();
        }
        // Verify valid files and valid links are completely intact
        Check(File.Exists(frontFile), "Disk files untouched by empty cleanup");
        Check(MediaSlot.Declared(view.Catalog!.Catalog).Count(s => s.Path.Length > 0) >= 3, "Valid bindings untouched");
    }

    private static void Heritage13MediaBackupRevision()
    {
        using var env = new Env();
        using var session = new Session(env, size: new(1280, 860));
        string media = Path.Combine(env.Root, "media");
        session.Import(HeritageFixture(media, 4), "Sbírka");
        var view = session.View;
        view.Store.SetMediaFolder("Sbírka", media);
        Press(view, "ArchivistDismiss");

        string externalRoot = Path.GetFullPath(Path.Combine(AppContext.BaseDirectory, "..", "..", "..", "..", "..", "artifacts", "her13-tmp-" + Guid.NewGuid().ToString("N")));
        string repoDir = Path.Combine(externalRoot, "media-repo");
        string shellV2Root = Path.Combine(externalRoot, "shell-v2");
        string archivesDir = Path.Combine(shellV2Root, "archives");
        string managedDir = Path.Combine(shellV2Root, "managed");
        string restoreTarget = Path.Combine(externalRoot, "restored-media");
        Directory.CreateDirectory(repoDir);
        Directory.CreateDirectory(shellV2Root);
        RestoreGate.EnsurePrivateRoot(archivesDir);
        RestoreGate.EnsurePrivateRoot(managedDir);
        try
        {

        MediaRepository.Create(repoDir).Dispose();
        Check(view.Store.SetMediaBackup(new(MediaBackupMode.CatalogAndMedia, repoDir)), "Enable CatalogAndMedia");

        var registry = new BackupRegistry([ArchivistTransfer.Backup(view.Store.ModuleDirectory)]);
        var engine = new BackupEngine(registry);
        var profileId = new Guid("3f6c2a8e-91d4-4b7e-a0c5-5e2d8b17c946");
        var bridge = new SyntheticCatalogBridge(engine, archivesDir, managedDir, profileId);
        view.CatalogBackups = bridge;

        // --- Scenario 1: First media backup when NO Shell catalog archive exists yet ---
        using (var dlg = new MediaBackupDialog(new DialogTheme(true), view.Store, new ModuleWork(new RadimHub.Core.TaskService()), repoDir, null, _ => null, _ => null, bridge))
        {
            dlg.Show(session.Shell);
            for (int i = 0; i < 80 && dlg.Plan == null; i++) { Application.DoEvents(); Thread.Sleep(25); }
            Check(dlg.Plan != null && dlg.Plan.NeedsCatalogBackup, $"First backup should require automatic Shell catalog archive (plan={dlg.Plan != null}, needs={dlg.Plan?.NeedsCatalogBackup}, status='{dlg.StatusText}')");
            Check(!All(dlg).Any(c => c.Name is "ArchivistMediaBackupCreate" or "ArchivistMediaBackupPick"),
                "Manual archive picker controls must be omitted when Shell bridge is active");
            if (_screenshots != null) Capture(dlg, "her13-after-mediabackup-dialog-dark");
            // Verify MediaBackup.Run refuses NeedsCatalogBackup directly
            bool refusedPending = false;
            try { MediaBackup.Run(view.Store, dlg.Plan!, dlg.Plan!.Id, false); }
            catch (MigrationException ex) when (ex.Code == "notPaired") { refusedPending = true; }
            Check(refusedPending, "MediaBackup.Run must refuse NeedsCatalogBackup plan");
            dlg.Close();
        }

        // Execute Scenario 1 through bridge (auto-create Shell archive + prepare + protect + run)
        var created1 = bridge.CreateCatalogArchiveAsync().GetAwaiter().GetResult();
        var plan1 = MediaBackup.Prepare(view.Store, repoDir, created1.ArchivePath);
        Check(plan1.Complete && !plan1.NeedsCatalogBackup, "Prepared plan1 complete");
        var res1 = MediaBackup.Run(view.Store, plan1, plan1.Id, false);
        Check(res1.Snapshot.Complete && res1.NewObjects > 0, $"First backup wrote objects: new={res1.NewObjects}");
        var check1 = MediaBackup.Verify(view.Store, repoDir);
        Check(check1.Healthy, "Repository healthy after first backup");

        // --- Scenario 2: Repeated backup of unchanged media reuses matching Shell archive & all objects ---
        string fp1 = MediaBackup.CurrentFingerprint(view.Store);
        var matched = bridge.FindMatchingArchiveAsync(fp1).GetAwaiter().GetResult();
        Check(matched != null && matched.BackupId == created1.BackupId, "Repeated backup finds existing matching Shell archive");
        var plan2 = MediaBackup.Prepare(view.Store, repoDir, matched!.ArchivePath);
        var res2 = MediaBackup.Run(view.Store, plan2, plan2.Id, false);
        Check(res2.NewObjects == 0 && res2.ReusedFiles == plan2.Files, $"Unchanged media reused all objects (new={res2.NewObjects}, reused={res2.ReusedFiles})");

        // --- Scenario 3: Catalog change without media change ---
        view.Store.Commit(view.Catalog!, c =>
        {
            var item = c.Items.First(i => i.Id == "P000001");
            var d = RecordDraft.Edit(item);
            d.SetText("notes", "Změna metadat v 1.3.0");
            c.Edit(d, DateTimeOffset.UtcNow);
        }, default);
        session.Await(view.Reload());
        string fp2 = MediaBackup.CurrentFingerprint(view.Store);
        Check(fp2 != fp1, "Fingerprint changed after catalog edit");
        Check(bridge.FindMatchingArchiveAsync(fp2).GetAwaiter().GetResult() == null, "Old archive no longer matches changed catalog");
        // Verify Prepare refuses mismatched archive
        bool refusedMismatch = false;
        try { MediaBackup.Prepare(view.Store, repoDir, created1.ArchivePath); }
        catch (MigrationException ex) when (ex.Code == "notPaired") { refusedMismatch = true; }
        Check(refusedMismatch, "Incompatible catalog archive refused");
        // Auto-create new archive and run backup => 0 new media objects
        var created2 = bridge.CreateCatalogArchiveAsync().GetAwaiter().GetResult();
        var plan3 = MediaBackup.Prepare(view.Store, repoDir, created2.ArchivePath);
        var res3 = MediaBackup.Run(view.Store, plan3, plan3.Id, false);
        Check(res3.NewObjects == 0 && res3.ReusedFiles == plan3.Files, "Catalog-only change reuses all media objects");

        // --- Scenario 4: Media file addition, modification, and R3 rename ---
        File.WriteAllBytes(Path.Combine(media, "extra_new.jpg"), File.ReadAllBytes(Path.Combine(media, "0.jpg")).Concat(new byte[] { 1, 2, 3, 4 }).ToArray());
        var plan4 = MediaBackup.Prepare(view.Store, repoDir, created2.ArchivePath);
        var res4 = MediaBackup.Run(view.Store, plan4, plan4.Id, false);
        Check(res4.NewObjects == 1, $"Added media file created exactly 1 new object (got {res4.NewObjects})");

        // R3 rename + backup
        var r3Plan = ImageRenamePlan.Build(view.Catalog!.Catalog, media);
        var r3Target = r3Plan.Items.First(i => i.Status == RenameItemStatus.Ready);
        var r3Exec = ImageRenameEngine.Execute(view.Store, view.Catalog!, media, r3Plan.Subset([r3Target]));
        Check(r3Exec.CatalogCommitted && r3Exec.RenamedCount == 1, "R3 rename succeeded");
        session.Await(view.Reload());
        var created3 = bridge.CreateCatalogArchiveAsync().GetAwaiter().GetResult();
        var plan5 = MediaBackup.Prepare(view.Store, repoDir, created3.ArchivePath);
        var res5 = MediaBackup.Run(view.Store, plan5, plan5.Id, false);
        Check(res5.NewObjects == 0, "R3 rename preserves SHA-256 deduplication (0 new objects)");

        // --- Scenario 5: Retention protection (pinning) of paired managed Shell archive ---
        var auto = new AutomaticBackups(engine, managedDir);
        var initState = auto.MigrateManaged(profileId, initialize: true);
        var planDef = new ManagedPlan(Guid.NewGuid(), 1, ManagedMode.Custom, [ArchivistModule.Id], Enabled: true,
            Hours: 24, Count: 1, Bytes: 512L << 20, AllowIncomplete: false, Destination: null, Versions: [1]);
        auto.ConfigureManaged(profileId, initState.Revision, planDef);
        var captured = auto.CaptureManagedAsync(profileId, planDef.Id, planDef.Revision, runNow: true).GetAwaiter().GetResult();
        Check(captured.Outcome == LocalOutcome.Verified && captured.Artifact != null, $"Managed capture failed: {captured.Outcome} {captured.Reason}");
        Guid managedId = captured.Artifact!.Id;
        // Bridge finds managed archive AND protects (pins) it!
        string fpCurrent = MediaBackup.CurrentFingerprint(view.Store);
        var managedMatch = bridge.FindMatchingArchiveAsync(fpCurrent).GetAwaiter().GetResult();
        Check(managedMatch != null && managedMatch.IsManaged && managedMatch.BackupId == managedId && !managedMatch.IsPinned,
            "Bridge discovered unpinned managed archive");
        Check(bridge.ProtectArchiveAsync(managedMatch!.BackupId).GetAwaiter().GetResult(), "ProtectArchiveAsync succeeded");
        var afterPin = auto.InspectManaged(profileId);
        var pinnedItem = afterPin.Backups.Single(b => b.Id == managedId);
        Check(pinnedItem.Pinned, "Paired managed catalog archive MUST be pinned against automatic retention!");
        Check(!ManagedRetention.Replaceable(pinnedItem, planDef, ManagedRetention.Held(afterPin)),
            "ManagedRetention.Replaceable MUST return false for pinned paired archive!");

        // --- Scenario 6: Interrupted backup (cancellation) leaves repository intact ---
        using (var cts = new CancellationTokenSource())
        {
            cts.Cancel();
            bool cancelled = false;
            try { MediaBackup.Run(view.Store, plan5, plan5.Id, false, token: cts.Token); }
            catch (OperationCanceledException) { cancelled = true; }
            Check(cancelled, "Cancelled backup throws OperationCanceledException");
        }
        Check(MediaBackup.Verify(view.Store, repoDir).Healthy, "Repository stays healthy after interrupted backup");

        // --- Scenario 7: Coordinated restore & pre-1.3.0 snapshot compatibility ---
        var statusNow = MediaStatus.Read(view.Store);
        Check(statusNow.LastComplete != null, "LastComplete present");
        string? autoFound = MediaStatus.FindArchive(view.Store, statusNow.LastComplete!, bridge);
        Check(autoFound != null && File.Exists(autoFound), "MediaStatus.FindArchive locates paired archive via Shell bridge");

        // Simulate pre-1.3.0 snapshot restore (first snapshot res1, without remembered local mapping, found by bridge/hint)
        Directory.CreateDirectory(restoreTarget);
        var snap1 = statusNow.Snapshots.Select(s => s.Snapshot).OfType<MediaSnapshot>().First(s => s.Id == res1.Snapshot.Id);
        var restorePlan = MediaRestore.Prepare(view.Store, repoDir, snap1.Id,
            new Dictionary<string, string> { [snap1.Trees.First().Id] = restoreTarget }, created1.ArchivePath);
        Check(restorePlan.Coordinated, "Coordinated restore plan prepared for pre-1.3.0-compatible snapshot");
        var restored = MediaRestore.Run(view.Store, restorePlan, restorePlan.Id, acceptUnknownSpace: true);
        Check(restored.Files == snap1.Files.Count && restored.Coordinated, $"Coordinated restore restored all {restored.Files} files");
        MediaConnection.Dismiss(view.Store);

        // --- Scenario 8: Settings UI clearly separates Shell catalog backup vs Heritage media backup ---
        view.Navigate(ArchivistWorkspace.Place.Settings);
        session.Settle();
        for (int i = 0; i < 60 && (view.SettingsPage.Reading || view.SettingsPage.ReadingMedia); i++) { Application.DoEvents(); Thread.Sleep(25); }
        Check(view.SettingsPage.All.Contains("RadimNexus", StringComparison.Ordinal), "Settings clearly states Shell/RadimNexus owns catalog backups");
        if (_screenshots != null)
        {
            session.Shell.SetTheme(HubTheme.Dark);
            Application.DoEvents();
            Capture(session.Shell, "her13-after-settings-dark");
            session.Shell.SetTheme(HubTheme.Light);
            Application.DoEvents();
            Capture(session.Shell, "her13-after-settings-light");
        }
        }
        finally
        {
            try { if (Directory.Exists(externalRoot)) Directory.Delete(externalRoot, true); } catch { }
        }
    }

    private sealed class SyntheticCatalogBridge(BackupEngine engine, string archivesDir, string managedDir, Guid profile) : ICatalogBackupBridge
    {
        public async Task<CatalogBackupMatch?> FindMatchingArchiveAsync(string fingerprint, CancellationToken token = default)
        {
            if (Directory.Exists(managedDir))
            {
                try
                {
                    var state = new AutomaticBackups(engine, managedDir).InspectManaged(profile);
                    foreach (var b in state.Backups.Where(x => x.Complete && x.Format == 2).OrderByDescending(x => x.PublishedUtc))
                    {
                        string p = Path.Combine(managedDir, b.Name);
                        if (!File.Exists(p)) continue;
                        var a = await ArchivedCatalogs.ReadAsync(p, token).ConfigureAwait(false);
                        if (a != null && a.Snapshot.Fingerprint == fingerprint)
                            return new(a.BackupId, p, a.CreatedUtc, a.Snapshot.Fingerprint, true, b.Pinned);
                    }
                }
                catch (OperationCanceledException) { throw; }
                catch (Exception) { }
            }
            if (Directory.Exists(archivesDir))
            {
                foreach (string p in Directory.EnumerateFiles(archivesDir, "*.rhbackup").OrderByDescending(File.GetCreationTimeUtc))
                {
                    var a = await ArchivedCatalogs.ReadAsync(p, token).ConfigureAwait(false);
                    if (a != null && a.Snapshot.Fingerprint == fingerprint)
                        return new(a.BackupId, p, a.CreatedUtc, a.Snapshot.Fingerprint, false, true);
                }
            }
            return null;
        }

        public async Task<CatalogBackupMatch> CreateCatalogArchiveAsync(CancellationToken token = default)
        {
            string file = Path.Combine(archivesDir, $"RadimNexus-Heritage-{Guid.NewGuid():N}.rhbackup");
            var res = (await engine.ExportV2InternalAsync(file, Guid.NewGuid(), [ArchivistModule.Id], token: token).ConfigureAwait(false)).Local;
            if (res.State != V2PublicationState.Verified || res.Receipt is not { Completed: true } seal)
                throw new InvalidDataException($"Synthetic archive export failed: state={res.State}");
            BackupFiles.ForgetCompletedManualV2(archivesDir, seal);
            var a = await ArchivedCatalogs.ReadAsync(file, token).ConfigureAwait(false) ?? throw new InvalidDataException("Missing Archivist component.");
            return new(a.BackupId, file, a.CreatedUtc, a.Snapshot.Fingerprint, false, true);
        }

        public Task<bool> ProtectArchiveAsync(Guid backupId, CancellationToken token = default)
        {
            if (!Directory.Exists(managedDir)) return Task.FromResult(true);
            var owner = new AutomaticBackups(engine, managedDir);
            var state = owner.InspectManaged(profile);
            var item = state.Backups.FirstOrDefault(b => b.Id == backupId);
            if (item == null || item.Pinned) return Task.FromResult(true);
            owner.PinManaged(profile, state.Revision, backupId, true);
            return Task.FromResult(true);
        }

        public async Task<CatalogBackupMatch?> FindArchiveByIdAsync(Guid backupId, string fingerprint, CancellationToken token = default)
        {
            if (Directory.Exists(managedDir))
            {
                try
                {
                    var state = new AutomaticBackups(engine, managedDir).InspectManaged(profile);
                    var b = state.Backups.FirstOrDefault(x => x.Id == backupId);
                    if (b != null)
                    {
                        string p = Path.Combine(managedDir, b.Name);
                        if (File.Exists(p))
                        {
                            var a = await ArchivedCatalogs.ReadAsync(p, token).ConfigureAwait(false);
                            if (a != null && a.BackupId == backupId && (string.IsNullOrEmpty(fingerprint) || a.Snapshot.Fingerprint == fingerprint))
                                return new(a.BackupId, p, a.CreatedUtc, a.Snapshot.Fingerprint, true, b.Pinned);
                        }
                    }
                }
                catch (OperationCanceledException) { throw; }
                catch (Exception) { }
            }
            if (Directory.Exists(archivesDir))
            {
                foreach (string p in Directory.EnumerateFiles(archivesDir, "*.rhbackup").OrderByDescending(File.GetCreationTimeUtc))
                {
                    var a = await ArchivedCatalogs.ReadAsync(p, token).ConfigureAwait(false);
                    if (a != null && a.BackupId == backupId && (string.IsNullOrEmpty(fingerprint) || a.Snapshot.Fingerprint == fingerprint))
                        return new(a.BackupId, p, a.CreatedUtc, a.Snapshot.Fingerprint, false, true);
                }
            }
            return null;
        }
    }
}
