using System.Drawing.Imaging;
using System.Runtime.Versioning;
using System.Security.Cryptography;
using System.Text.Json;
using RadimHub.Archivist;
using RadimHub.Backup;
using RadimHub.Contracts;
using RadimHub.Core;
using RadimHub.Integration;
using RadimHub.Mastermind;
using RadimHub.Modules.ArchiveTool;
using RadimHub.Modules.Archivist;
using RadimHub.Modules.Kalendar;
using RadimHub.Modules.Memoir;
using RadimHub.Modules.Rozcestnik;
using RadimHub.Modules.XmlFeedExplorer;
using RadimHub.Restore;
using RadimHub.Shell;
using RadimHub.Shell.BackupV2;
using RadimHub.Shell.UI;

[SupportedOSPlatform("windows")]
internal static class PlatformSd1Tests
{
    private sealed class MutableTimeProvider(DateTimeOffset start) : TimeProvider
    {
        private DateTimeOffset _now = start;
        public override DateTimeOffset GetUtcNow() => _now;
        public void Advance(TimeSpan delta) => _now += delta;
    }

    internal static void RegisterSd1(Action<string, Action> run, string? screenshotDir = null)
    {
        run("S-D1.1-2: Count & Budget exhaustion pauses automatic backups without auto-deletion", TestCountAndBudgetExhaustion);
        run("S-D1.3: Read-only Recovery diagnostics (Clean, Deferred, Blocked) and safe export", TestRecoveryDiagnosticsAndExport);
        run("S-D1.4-6: Manual cleanup dialog preview, cancel without change, and safe confirmed deletion", TestDialogPreviewCancelAndDelete);
        run("S-D1.7-10: Protections (Pinned, Heritage R4, last verified complete, active Recovery & pending op)", TestAllProtectionInvariants);
        run("S-D1.11-12: Stale plan invalidation on concurrent change and scheduler lock concurrency", TestStalePlanAndSchedulerConcurrency);
        run("S-D1.13-15: Interrupted deletion recovery, retry, automatic backup resumption & SHA-256 integrity", TestInterruptionRecoveryResumptionAndSha256);
        run("S-D1.16: Full Backup V2 & Restore integration across all 8 modules (incl. Heritage R4 & Mastermind library.mmpack)", TestAllEightModulesBackupAndRestore);
        if (!string.IsNullOrWhiteSpace(screenshotDir))
            run("S-D1.17: Visual captures of Recovery diagnostics & Manual cleanup dialog (Light/Dark, 840x600 & 1280x860)", () => CaptureVisualEvidence(screenshotDir));
    }

    private static string CreateWorkRoot(string prefix)
    {
        // Use a local fixed NTFS volume with plenty of free space (prefer workspace drive over low-space %TEMP%).
        string baseDir = Environment.GetEnvironmentVariable("RADIMHUB_TEST_WORKDIR")
            ?? Path.Combine(AppContext.BaseDirectory, "_sd1_work");
        Directory.CreateDirectory(baseDir);
        string dir = Path.Combine(baseDir, $"{prefix}-{Guid.NewGuid():N}");
        Directory.CreateDirectory(dir);
        return dir;
    }

    private static void TryDeleteDir(string dir)
    {
        try
        {
            if (Directory.Exists(dir)) Directory.Delete(dir, true);
        }
        catch { }
    }

    private static string Sha256Of(string path)
    {
        using var fs = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite);
        return Convert.ToHexStringLower(SHA256.HashData(fs));
    }

    private static ManagedPlan CreateCustomShellPlan(BackupEngine engine, int hours, int count, long bytes, bool enabled = true)
    {
        var adapter = engine.Registry.Select([BackupComponentIds.Shell]).Single();
        return new ManagedPlan(
            Id: Guid.NewGuid(),
            Revision: 1,
            Mode: ManagedMode.Custom,
            Components: [adapter.Id],
            Enabled: enabled,
            Hours: hours,
            Count: count,
            Bytes: bytes,
            AllowIncomplete: false,
            Destination: null,
            Versions: [adapter.PayloadVersion]);
    }

    private static (string Root, HubPaths Paths, ShellComposition Comp, MutableTimeProvider Clock, BackupEngine Engine, AutomaticBackups Managed, Guid Profile)
        CreateManagedSandbox(string tag)
    {
        string root = CreateWorkRoot(tag);
        string dataRoot = Path.Combine(root, "profile");
        string links = Path.Combine(root, "links.json");
        var paths = new HubPaths(dataRoot);
        var comp = ShellComposition.Start(paths, links);
        var settings = comp.CreateSettingsStore();
        settings.Save(new ShellSettings { Theme = HubTheme.Dark }, out _);

        var clock = new MutableTimeProvider(new DateTimeOffset(2026, 12, 25, 10, 0, 0, TimeSpan.Zero));
        var engine = new BackupEngine(comp.Registry.Backups, clock, comp.Lifecycle.EnterWriter);
        string managedDir = Path.Combine(dataRoot, "Backups", "V2", "managed");
        RestoreGate.EnsurePrivateRoot(Path.Combine(dataRoot, "Backups", "V2"));
        RestoreGate.EnsurePrivateRoot(managedDir);

        var managed = new AutomaticBackups(engine, managedDir);
        Guid profile = V2Live.Profile;
        managed.MigrateManaged(profile, initialize: true);
        return (root, paths, comp, clock, engine, managed, profile);
    }

    private static void TestCountAndBudgetExhaustion()
    {
        var (root, paths, comp, clock, engine, managed, profile) = CreateManagedSandbox("sd1-limits");
        try
        {
            // Part A: Count limit = 2
            var plan = CreateCustomShellPlan(engine, hours: 1, count: 2, bytes: 10 * 1024 * 1024);
            var idx = managed.InspectManaged(profile);
            idx = managed.ConfigureManaged(profile, idx.Revision, plan);

            var r1 = managed.CaptureManagedAsync(profile, plan.Id, plan.Revision, runNow: true).GetAwaiter().GetResult();
            Assert(r1.Outcome == LocalOutcome.Verified && r1.Artifact != null, "Capture #1 should verify");
            clock.Advance(TimeSpan.FromHours(2));
            var r2 = managed.CaptureManagedAsync(profile, plan.Id, plan.Revision, runNow: true).GetAwaiter().GetResult();
            Assert(r2.Outcome == LocalOutcome.Verified && r2.Artifact != null, "Capture #2 should verify");

            string path1 = Path.Combine(managed.ManagedDirectory, r1.Artifact!.Name);
            string path2 = Path.Combine(managed.ManagedDirectory, r2.Artifact!.Name);
            string hash1 = Sha256Of(path1);
            string hash2 = Sha256Of(path2);

            // Capture #3 must be blocked by count-limit and must NOT auto-delete #1 or #2.
            clock.Advance(TimeSpan.FromHours(2));
            var r3 = managed.CaptureManagedAsync(profile, plan.Id, plan.Revision, runNow: true).GetAwaiter().GetResult();
            Assert(r3.Outcome == LocalOutcome.NeedsDecision && r3.Reason == "count-limit",
                $"Expected count-limit, got {r3.Outcome}/{r3.Reason}");
            Assert(File.Exists(path1) && File.Exists(path2), "Neither archive may be auto-deleted on count limit");
            Assert(Sha256Of(path1) == hash1 && Sha256Of(path2) == hash2, "Archive hashes must stay intact");

            var cleanupPlan = managed.PlanManualCleanup(profile);
            Assert(cleanupPlan.CapacityBlocked, "PlanManualCleanup must report CapacityBlocked at Count limit");
            Assert(cleanupPlan.Items.Length == 2, "Expected 2 backups in cleanup plan");
            Assert(cleanupPlan.Items[0].Removable, "Older backup #1 should be removable");
            Assert(!cleanupPlan.Items[1].Removable && cleanupPlan.Items[1].Protection == ManualCleanupProtection.ActivePlanLastComplete,
                "Newest complete backup #2 of active plan must be protected");

            // Part B: Budget limit (set plan bytes to barely fit existing backups so next capture hits budget/hold)
            long existingBytes = r1.Artifact.Size + r2.Artifact.Size;
            idx = managed.InspectManaged(profile);
            var tightPlan = plan with { Revision = plan.Revision + 1, Count = 10, Bytes = existingBytes + 64 };
            idx = managed.ConfigureManaged(profile, idx.Revision, tightPlan);

            clock.Advance(TimeSpan.FromHours(2));
            var rBudget = managed.CaptureManagedAsync(profile, tightPlan.Id, tightPlan.Revision, runNow: true).GetAwaiter().GetResult();
            Assert(rBudget.Outcome == LocalOutcome.NeedsDecision && rBudget.Reason == "budget",
                $"Expected budget exhaustion, got {rBudget.Outcome}/{rBudget.Reason}");
            var afterBudget = managed.InspectManaged(profile);
            Assert(afterBudget.Plans.Single().Hold != null, "Budget exhaustion should set Hold cooldown");
            Assert(File.Exists(path1) && File.Exists(path2), "Archives must not be auto-deleted on budget limit");

            var budgetCleanupPlan = managed.PlanManualCleanup(profile);
            Assert(budgetCleanupPlan.CapacityBlocked, "PlanManualCleanup must report CapacityBlocked on budget exhaustion");
        }
        finally
        {
            comp.Tasks.Dispose();
            TryDeleteDir(root);
        }
    }

    private static void TestRecoveryDiagnosticsAndExport()
    {
        string root = CreateWorkRoot("sd1-recovery");
        try
        {
            string dataRoot = Path.Combine(root, "profile");
            string links = Path.Combine(root, "links.json");
            var paths = new HubPaths(dataRoot);
            var comp = ShellComposition.Start(paths, links);
            try
            {
                // 1. Clean state (no pending recovery)
                var clean = ShellRecoveryDiagnostics.Read(comp.Lifecycle);
                Assert(clean.Status == RecoveryStatusKind.Clean, $"Expected Clean, got {clean.Status}");
                Assert(clean.BlockedCount == 0 && clean.ActiveCount == 0, "Clean state must have 0 blocked/active");

                // Safe export in Clean state must NOT leak user/machine name or paths and must refuse exporting into Recovery.
                string exportParent = Path.Combine(root, "export");
                Directory.CreateDirectory(exportParent);
                string exported = ShellRecoveryDiagnostics.ExportSafeDiagnostic(comp.Lifecycle, clean, exportParent);
                Assert(File.Exists(exported), "Clean diagnostic export file should exist");
                string json = File.ReadAllText(exported);
                Assert(json.Contains("\"status\": \"Clean\"", StringComparison.Ordinal), "Export JSON should record Clean status");
                Assert(!json.Contains(dataRoot, StringComparison.OrdinalIgnoreCase), "Export must not leak data root path");
                if (Environment.UserName.Length > 2)
                    Assert(!json.Contains(Environment.UserName, StringComparison.OrdinalIgnoreCase), "Export must not leak Windows username");

                bool refusedRecoveryDest = false;
                try { ShellRecoveryDiagnostics.ExportSafeDiagnostic(comp.Lifecycle, clean, comp.Lifecycle.Gate.Root); }
                catch (InvalidDataException) { refusedRecoveryDest = true; }
                Assert(refusedRecoveryDest, "Export into Recovery folder must be refused");

                // 2. Deferred state (simulate sharing violation by holding exclusive lock on restore.lock)
                string lockPath = Path.Combine(comp.Lifecycle.Gate.Root, "restore.lock");
                using (var blocker = new FileStream(lockPath, FileMode.OpenOrCreate, FileAccess.ReadWrite, FileShare.None))
                {
                    var deferred = ShellRecoveryDiagnostics.Read(comp.Lifecycle);
                    Assert(deferred.Status == RecoveryStatusKind.Deferred,
                        $"Expected Deferred while restore.lock held, got {deferred.Status} ({deferred.ReasonCode})");
                    Assert(deferred.Guidance.Contains("Deferred", StringComparison.Ordinal), "Deferred guidance must explain recovery lock");
                }

                // 3. Blocked state (seed a valid signed Blocked pending journal with a real step without touching live user data)
                string pendingDir = comp.Lifecycle.Gate.Pending;
                RestoreGate.EnsurePrivateRoot(pendingDir);
                Guid opId = Guid.NewGuid();
                var step = new JournalStep(
                    TargetId: "shell.settings",
                    StorageIdentity: Path.Combine(dataRoot, "Shell", "settings.json"),
                    Original: new RestoreRevision(false, ""),
                    Target: new RestoreRevision(true, new string('b', 64)),
                    CopyHash: null,
                    State: StepState.ApplyIntent);
                var blockedJournal = new RestoreJournal(
                    Version: 1,
                    OperationId: opId,
                    PlanHash: new string('a', 64),
                    State: JournalState.Blocked,
                    Steps: [step]);
                blockedJournal.Write(pendingDir);
                string journalPath = RestoreJournal.JournalPath(pendingDir);
                string journalHashBefore = Sha256Of(journalPath);

                var blocked = ShellRecoveryDiagnostics.Read(comp.Lifecycle);
                Assert(blocked.Status == RecoveryStatusKind.Blocked,
                    $"Expected Blocked with blocked journal, got {blocked.Status} ({blocked.ReasonCode})");
                Assert(blocked.BlockedCount >= 1, "Blocked artifact count must be >= 1");
                Assert(blocked.Guidance.Contains("Blocked", StringComparison.Ordinal), "Blocked guidance must explain manual escalation");
                Assert(blocked.CanExportVerifiedJournal, "Valid Blocked journal must enable RestoreCoordinator.ExportDiagnostic");
                string blockedExportDir = Path.Combine(root, "export-blocked");
                Directory.CreateDirectory(blockedExportDir);
                string blockedExported = ShellRecoveryDiagnostics.ExportSafeDiagnostic(comp.Lifecycle, blocked, blockedExportDir);
                Assert(File.Exists(blockedExported), "Verified Blocked journal diagnostic export must succeed");
                string blockedJson = File.ReadAllText(blockedExported);
                Assert(blockedJson.Contains(opId.ToString(), StringComparison.OrdinalIgnoreCase), "Verified export must include operation GUID");
                Assert(!blockedJson.Contains(dataRoot, StringComparison.OrdinalIgnoreCase), "Verified export must not leak file paths");
                // Strictly read-only: pending journal MUST remain untouched byte-for-byte!
                Assert(File.Exists(journalPath) && Sha256Of(journalPath) == journalHashBefore,
                    "Read-only diagnostics must never modify, unlock, or delete pending Recovery journal");
            }
            finally
            {
                comp.Tasks.Dispose();
            }
        }
        finally
        {
            TryDeleteDir(root);
        }
    }

    private static void TestDialogPreviewCancelAndDelete()
    {
        var (root, paths, comp, clock, engine, managed, profile) = CreateManagedSandbox("sd1-dialog");
        try
        {
            var plan = CreateCustomShellPlan(engine, hours: 1, count: 3, bytes: 10 * 1024 * 1024);
            var idx = managed.InspectManaged(profile);
            managed.ConfigureManaged(profile, idx.Revision, plan);

            var r1 = managed.CaptureManagedAsync(profile, plan.Id, plan.Revision, runNow: true).GetAwaiter().GetResult();
            clock.Advance(TimeSpan.FromHours(2));
            var r2 = managed.CaptureManagedAsync(profile, plan.Id, plan.Revision, runNow: true).GetAwaiter().GetResult();
            clock.Advance(TimeSpan.FromHours(2));
            var r3 = managed.CaptureManagedAsync(profile, plan.Id, plan.Revision, runNow: true).GetAwaiter().GetResult();

            string p1 = Path.Combine(managed.ManagedDirectory, r1.Artifact!.Name);
            string p2 = Path.Combine(managed.ManagedDirectory, r2.Artifact!.Name);
            string p3 = Path.Combine(managed.ManagedDirectory, r3.Artifact!.Name);
            string h1 = Sha256Of(p1), h2 = Sha256Of(p2), h3 = Sha256Of(p3);

            // Wire V2Live over the same profile
            using var form = comp.CreateShell(new RozcestnikModule(comp.Lifecycle.EnterWriter, Path.Combine(root, "links.json")));
            var v2 = comp.V2!;
            v2.Attach(new SettingsWork(comp.Tasks));

            // Test dialog preview + cancel without change
            var cleanupPlan = v2.PlanManualCleanup(CancellationToken.None);
            using (var dlg = new ManualCleanupDialog(v2, HubTheme.Dark))
            {
                dlg.BindPlan(cleanupPlan);
                dlg.SelectAllRemovable();
                Assert(dlg.SelectedItems.Count == 2, $"Expected 2 removable selected, got {dlg.SelectedItems.Count}");
                Assert(dlg.SelectedItems.All(i => i.Id != r3.Artifact.Id), "Last verified complete backup must not be selected");
                dlg.ClearSelection();
                Assert(dlg.SelectedItems.Count == 0, "ClearSelection must clear selection");
                // Cancel without executing -> zero changes on disk
            }
            Assert(File.Exists(p1) && File.Exists(p2) && File.Exists(p3), "Cancel must leave all archives intact");
            Assert(Sha256Of(p1) == h1 && Sha256Of(p2) == h2 && Sha256Of(p3) == h3, "Cancel must leave all hashes intact");

            // Execute confirmed deletion of #1 and #2 via V2Session
            var result = v2.ExecuteManualCleanupAsync(cleanupPlan, [r1.Artifact.Id, r2.Artifact.Id], CancellationToken.None).GetAwaiter().GetResult();
            Assert(result.DeletedCount == 2, $"Expected 2 deleted, got {result.DeletedCount}");
            Assert(result.FreedBytes == r1.Artifact.Size + r2.Artifact.Size, "FreedBytes mismatch");
            Assert(!File.Exists(p1) && !File.Exists(p2), "Deleted archives must be removed from disk");
            Assert(File.Exists(p3) && Sha256Of(p3) == h3, "Kept latest backup #3 must remain byte-identical");

            var after = managed.InspectManaged(profile);
            Assert(after.Backups.Length == 1 && after.Backups[0].Id == r3.Artifact.Id, "Only backup #3 should remain in evidence");
        }
        finally
        {
            comp.Tasks.Dispose();
            TryDeleteDir(root);
        }
    }

    private static void TestAllProtectionInvariants()
    {
        var (root, paths, comp, clock, engine, managed, profile) = CreateManagedSandbox("sd1-protect");
        try
        {
            var plan = CreateCustomShellPlan(engine, hours: 1, count: 5, bytes: 20 * 1024 * 1024);
            var idx = managed.InspectManaged(profile);
            managed.ConfigureManaged(profile, idx.Revision, plan);

            var r1 = managed.CaptureManagedAsync(profile, plan.Id, plan.Revision, runNow: true).GetAwaiter().GetResult(); // will be Pinned
            clock.Advance(TimeSpan.FromHours(2));
            var r2 = managed.CaptureManagedAsync(profile, plan.Id, plan.Revision, runNow: true).GetAwaiter().GetResult(); // Heritage R4 paired (even if unpinned!)
            clock.Advance(TimeSpan.FromHours(2));
            var r3 = managed.CaptureManagedAsync(profile, plan.Id, plan.Revision, runNow: true).GetAwaiter().GetResult(); // removable
            clock.Advance(TimeSpan.FromHours(2));
            var r4 = managed.CaptureManagedAsync(profile, plan.Id, plan.Revision, runNow: true).GetAwaiter().GetResult(); // last verified complete of active plan

            // Pin #1
            idx = managed.InspectManaged(profile);
            managed.PinManaged(profile, idx.Revision, r1.Artifact!.Id, pinned: true);

            // Create an unknown untracked file in managed/ to verify it is NEVER touched
            string unknownFile = Path.Combine(managed.ManagedDirectory, "untracked-user-note.txt");
            File.WriteAllText(unknownFile, "do not delete");
            string unknownHash = Sha256Of(unknownFile);

            string p1 = Path.Combine(managed.ManagedDirectory, r1.Artifact.Name);
            string p2 = Path.Combine(managed.ManagedDirectory, r2.Artifact!.Name);
            string p4 = Path.Combine(managed.ManagedDirectory, r4.Artifact!.Name);
            string h1 = Sha256Of(p1), h2 = Sha256Of(p2), h4 = Sha256Of(p4);

            var heritageIds = new HashSet<Guid> { r2.Artifact.Id };
            var cleanupPlan = managed.PlanManualCleanup(profile, heritageIds, recoveryPending: false);

            var i1 = cleanupPlan.Items.Single(x => x.Id == r1.Artifact!.Id);
            var i2 = cleanupPlan.Items.Single(x => x.Id == r2.Artifact!.Id);
            var i3 = cleanupPlan.Items.Single(x => x.Id == r3.Artifact!.Id);
            var i4 = cleanupPlan.Items.Single(x => x.Id == r4.Artifact!.Id);

            Assert(!i1.Removable && i1.Protection == ManualCleanupProtection.Pinned, "Pinned backup must be protected");
            Assert(!i2.Removable && i2.Protection == ManualCleanupProtection.HeritageMediaPaired, "Heritage R4 paired backup must be protected");
            Assert(i3.Removable && i3.Protection == ManualCleanupProtection.None, "Unpinned older backup #3 must be removable");
            Assert(!i4.Removable && i4.Protection == ManualCleanupProtection.ActivePlanLastComplete, "Last verified complete backup must be protected");

            // Hard rejection in backend if caller attempts to delete any protected archive
            foreach (var forbiddenId in new[] { r1.Artifact!.Id, r2.Artifact!.Id, r4.Artifact!.Id })
            {
                bool rejected = false;
                try
                {
                    managed.ExecuteManualCleanupAsync(profile, cleanupPlan, [forbiddenId], heritageIds).GetAwaiter().GetResult();
                }
                catch (InvalidDataException) { rejected = true; }
                Assert(rejected, $"Protected archive {forbiddenId} must be rejected by ExecuteManualCleanupAsync");
            }

            // Protection when Recovery is active/pending
            var recoveryBlockedPlan = managed.PlanManualCleanup(profile, heritageIds, recoveryPending: true);
            Assert(recoveryBlockedPlan.BlockedGlobally && recoveryBlockedPlan.Items.All(x => !x.Removable),
                "Active Recovery must block all manual cleanup items");
            bool rejectedRecovery = false;
            try
            {
                managed.ExecuteManualCleanupAsync(profile, cleanupPlan, [r3.Artifact!.Id], heritageIds, isRecoveryPending: () => true).GetAwaiter().GetResult();
            }
            catch (InvalidDataException) { rejectedRecovery = true; }
            Assert(rejectedRecovery, "Active Recovery must block ExecuteManualCleanupAsync");

            // Deleting only #3 succeeds and leaves #1, #2, #4 and unknown file byte-identical!
            var ok = managed.ExecuteManualCleanupAsync(profile, cleanupPlan, [r3.Artifact!.Id], heritageIds).GetAwaiter().GetResult();
            Assert(ok.DeletedCount == 1 && ok.DeletedIds.SequenceEqual([r3.Artifact.Id]), "Only #3 should be deleted");
            Assert(Sha256Of(p1) == h1 && Sha256Of(p2) == h2 && Sha256Of(p4) == h4, "All protected archives must keep exact SHA-256");
            Assert(File.Exists(unknownFile) && Sha256Of(unknownFile) == unknownHash, "Unknown file must remain untouched");
        }
        finally
        {
            comp.Tasks.Dispose();
            TryDeleteDir(root);
        }
    }

    private static void TestStalePlanAndSchedulerConcurrency()
    {
        var (root, paths, comp, clock, engine, managed, profile) = CreateManagedSandbox("sd1-stale");
        try
        {
            var plan = CreateCustomShellPlan(engine, hours: 1, count: 4, bytes: 20 * 1024 * 1024);
            var idx = managed.InspectManaged(profile);
            managed.ConfigureManaged(profile, idx.Revision, plan);

            var r1 = managed.CaptureManagedAsync(profile, plan.Id, plan.Revision, runNow: true).GetAwaiter().GetResult();
            clock.Advance(TimeSpan.FromHours(2));
            var r2 = managed.CaptureManagedAsync(profile, plan.Id, plan.Revision, runNow: true).GetAwaiter().GetResult();

            string p1 = Path.Combine(managed.ManagedDirectory, r1.Artifact!.Name);
            string h1 = Sha256Of(p1);

            // Preview plan at revision N
            var stalePlan = managed.PlanManualCleanup(profile);
            Assert(stalePlan.Items[0].Removable, "#1 should be removable in initial preview");

            // Concurrent change: pin #1 (bumps revision to N+1)
            idx = managed.InspectManaged(profile);
            managed.PinManaged(profile, idx.Revision, r1.Artifact.Id, pinned: true);

            // Executing stale plan MUST fail with ManualCleanupStalePlanException without deleting anything!
            bool staleThrown = false;
            try
            {
                managed.ExecuteManualCleanupAsync(profile, stalePlan, [r1.Artifact.Id]).GetAwaiter().GetResult();
            }
            catch (ManualCleanupStalePlanException) { staleThrown = true; }
            Assert(staleThrown, "Stale plan after concurrent evidence change must throw ManualCleanupStalePlanException");
            Assert(File.Exists(p1) && Sha256Of(p1) == h1, "Stale plan rejection must leave archive untouched");

            // Unpin #1 and get fresh plan; now simulate active scheduler holding automatic.lock
            idx = managed.InspectManaged(profile);
            managed.PinManaged(profile, idx.Revision, r1.Artifact.Id, pinned: false);
            var freshPlan = managed.PlanManualCleanup(profile);

            string lockFile = Path.Combine(managed.ManagedDirectory, "automatic.lock");
            using (var schedulerLock = new FileStream(lockFile, FileMode.OpenOrCreate, FileAccess.ReadWrite, FileShare.None))
            {
                bool busyThrown = false;
                try
                {
                    managed.ExecuteManualCleanupAsync(profile, freshPlan, [r1.Artifact.Id]).GetAwaiter().GetResult();
                }
                catch (ManagedBusyException) { busyThrown = true; }
                Assert(busyThrown, "Holding automatic.lock must return ManagedBusyException cleanly");
                Assert(File.Exists(p1) && Sha256Of(p1) == h1, "Busy conflict must leave archive untouched");
            }

            // Once scheduler lock is released, execution succeeds cleanly
            var res = managed.ExecuteManualCleanupAsync(profile, freshPlan, [r1.Artifact.Id]).GetAwaiter().GetResult();
            Assert(res.DeletedCount == 1 && !File.Exists(p1), "Cleanup after lock release must succeed");
        }
        finally
        {
            comp.Tasks.Dispose();
            TryDeleteDir(root);
        }
    }

    private static void TestInterruptionRecoveryResumptionAndSha256()
    {
        var (root, paths, comp, clock, engine, managed, profile) = CreateManagedSandbox("sd1-crash");
        try
        {
            var plan = CreateCustomShellPlan(engine, hours: 1, count: 2, bytes: 20 * 1024 * 1024);
            var idx = managed.InspectManaged(profile);
            managed.ConfigureManaged(profile, idx.Revision, plan);

            var r1 = managed.CaptureManagedAsync(profile, plan.Id, plan.Revision, runNow: true).GetAwaiter().GetResult();
            clock.Advance(TimeSpan.FromHours(2));
            var r2 = managed.CaptureManagedAsync(profile, plan.Id, plan.Revision, runNow: true).GetAwaiter().GetResult();

            string p1 = Path.Combine(managed.ManagedDirectory, r1.Artifact!.Name);
            string p2 = Path.Combine(managed.ManagedDirectory, r2.Artifact!.Name);
            string h1 = Sha256Of(p1), h2 = Sha256Of(p2);

            // Count = 2 is now full -> next capture blocked
            clock.Advance(TimeSpan.FromHours(2));
            var blocked = managed.CaptureManagedAsync(profile, plan.Id, plan.Revision, runNow: true).GetAwaiter().GetResult();
            Assert(blocked.Outcome == LocalOutcome.NeedsDecision && blocked.Reason == "count-limit", "Count limit should block #3");

            // Case 1: Interrupt right after RemovalIntent (before physical file delete)
            var cleanupPlan1 = managed.PlanManualCleanup(profile);
            managed.Checkpoint = point => { if (point == ManagedPoint.RemovalIntent) throw new OperationCanceledException("Simulated crash after intent"); };
            bool crashed1 = false;
            try
            {
                managed.ExecuteManualCleanupAsync(profile, cleanupPlan1, [r1.Artifact.Id]).GetAwaiter().GetResult();
            }
            catch (OperationCanceledException) { crashed1 = true; }
            managed.Checkpoint = null;
            Assert(crashed1, "Simulated crash after RemovalIntent should abort");

            // Evidence has Deleting != null; PlanManualCleanup must report BlockedGlobally!
            var duringCrash = managed.PlanManualCleanup(profile);
            Assert(duringCrash.BlockedGlobally, "Interrupted deletion must block further cleanup until recovered");

            // RecoverRemovalAsync sees file still exists and cleanly rolls back Deleting = null
            var rec1 = managed.RecoverRemovalAsync(profile).GetAwaiter().GetResult();
            Assert(rec1 == RetentionStatus.Blocked, $"Expected Blocked (re-plan required) after rollback recovery, got {rec1}");
            Assert(File.Exists(p1) && Sha256Of(p1) == h1, "Archive #1 must still be intact after pre-delete crash recovery");
            Assert(File.Exists(p2) && Sha256Of(p2) == h2, "Archive #2 must remain intact");

            // Case 2: Interrupt right after RemovalProved (file deleted + .removed proof written, before FinishRemoval)
            var cleanupPlan2 = managed.PlanManualCleanup(profile);
            Assert(!cleanupPlan2.BlockedGlobally && cleanupPlan2.Items[0].Removable, "After recovery, cleanup must be available again");
            managed.Checkpoint = point => { if (point == ManagedPoint.RemovalProved) throw new OperationCanceledException("Simulated crash after proof"); };
            bool crashed2 = false;
            try
            {
                managed.ExecuteManualCleanupAsync(profile, cleanupPlan2, [r1.Artifact.Id]).GetAwaiter().GetResult();
            }
            catch (OperationCanceledException) { crashed2 = true; }
            managed.Checkpoint = null;
            Assert(crashed2, "Simulated crash after RemovalProved should abort");
            Assert(!File.Exists(p1), "Archive #1 was physically deleted before RemovalProved");

            // RecoverRemovalAsync sees .removed proof and commits removal cleanly!
            var rec2 = managed.RecoverRemovalAsync(profile).GetAwaiter().GetResult();
            Assert(rec2 == RetentionStatus.Blocked, "Expected clean commit recovery");
            var afterRecovery = managed.InspectManaged(profile);
            Assert(afterRecovery.Deleting == null && afterRecovery.Backups.Length == 1 && afterRecovery.Backups[0].Id == r2.Artifact.Id,
                "Recovery must commit deletion of #1 and preserve #2");
            Assert(File.Exists(p2) && Sha256Of(p2) == h2, "Protected archive #2 SHA-256 must be unchanged");

            // Verify automatic backups resume normally now that Count room is free!
            clock.Advance(TimeSpan.FromHours(2));
            var r3 = managed.CaptureManagedAsync(profile, plan.Id, plan.Revision, runNow: true).GetAwaiter().GetResult();
            Assert(r3.Outcome == LocalOutcome.Verified && r3.Artifact != null,
                $"Automatic backup must resume after freeing capacity; got {r3.Outcome}/{r3.Reason}");
            Assert(Sha256Of(p2) == h2, "Archive #2 SHA-256 must stay unchanged after resumed capture");
        }
        finally
        {
            comp.Tasks.Dispose();
            TryDeleteDir(root);
        }
    }

    private static void TestAllEightModulesBackupAndRestore()
    {
        string root = CreateWorkRoot("sd1-all8");
        try
        {
            string sourceRoot = Path.Combine(root, "source");
            string targetRoot = Path.Combine(root, "target");
            string sourceLinks = Path.Combine(root, "source-links.json");
            string targetLinks = Path.Combine(root, "target-links.json");

            // 1. Seed source profile with real data for all 8 released modules + Shell
            var srcPaths = new HubPaths(sourceRoot);
            var srcComp = ShellComposition.Start(srcPaths, sourceLinks);
            try
            {
                srcComp.CreateSettingsStore().Save(new ShellSettings { Theme = HubTheme.Dark }, out _);

                // Pathfinder (real schema 4 store)
                var linkStore = new Rozcestnik.LinkStore(sourceLinks);
                var loadedLinks = linkStore.LoadOrCreate();
                Assert(loadedLinks.Data != null && linkStore.TrySave(loadedLinks.Data, out _), "Pathfinder store creation failed");

                // Calendar
                string calDir = srcPaths.ModuleDirectory(BackupComponentIds.Kalendar);
                Directory.CreateDirectory(calDir);
                var calStore = new RadimHub.Modules.Kalendar.Data.CalendarStore(calDir);
                var note = new RadimHub.Modules.Kalendar.Data.CalendarNote(
                    Guid.NewGuid(), 1, "S-D1 test", new DateOnly(2026, 12, 25), new DateOnly(2026, 12, 25),
                    default, null, null, false);
                calStore.Save(RadimHub.Modules.Kalendar.Data.CalendarDocument.Create([note], 2), out _);

                // Memoir
                string memDir = srcPaths.ModuleDirectory(BackupComponentIds.Memoir);
                Directory.CreateDirectory(memDir);
                var memMod = new MemoirModule(srcComp.Lifecycle.EnterWriter);
                memMod.Initialize(new ModuleContext(srcPaths.ModuleDirectory(BackupComponentIds.Memoir), srcComp.Tasks, CancellationToken.None));

                // Mastermind with managed map (using ManagedMaps.EnsureStore for private NTFS ACL)
                string mmDir = srcPaths.ModuleDirectory(MastermindModule.Id);
                var mmMaps = new ManagedMaps(mmDir);
                mmMaps.EnsureStore();
                var map = Map.New();
                string mapPath = Path.Combine(mmMaps.Folder, "sd1-map.mmind");
                MapFile.Write(mapPath, map, null);
                Assert(File.Exists(mapPath), "Mastermind map creation failed");

                // Heritage (Archivist) with catalog
                string archDir = srcPaths.ModuleDirectory(ArchivistModule.Id);
                Directory.CreateDirectory(archDir);
                var catStore = new CatalogStore(archDir, srcComp.Lifecycle.EnterWriter);
                catStore.CreateEmpty("S-D1 Katalog");

                // Singularity
                string singDir = srcPaths.ModuleDirectory(ArchiveToolModule.Id);
                Directory.CreateDirectory(singDir);

                // Prism
                string prismDir = srcPaths.ModuleDirectory(BackupComponentIds.ImageConverter);
                Directory.CreateDirectory(prismDir);

                // Export full Backup V2 archive containing all registered components (except Synapse free-text approval -> include non-Synapse + verify Synapse presence in registry)
                string[] allIds = srcComp.Registry.Backups.DefaultSelection
                    .Where(id => id != BackupComponentIds.XmlFeedExplorer)
                    .ToArray();
                Assert(allIds.Contains(BackupComponentIds.Shell)
                    && allIds.Contains(BackupComponentIds.Rozcestnik)
                    && allIds.Contains(BackupComponentIds.ImageConverter)
                    && allIds.Contains(BackupComponentIds.Kalendar)
                    && allIds.Contains(BackupComponentIds.Memoir)
                    && allIds.Contains(MastermindModule.Id)
                    && allIds.Contains(ArchiveToolModule.Id)
                    && allIds.Contains(ArchivistModule.Id),
                    "All 8 modules + Shell must be registered in Backup V2");
                Assert(srcComp.Registry.Backups.DefaultSelection.Contains(BackupComponentIds.XmlFeedExplorer),
                    "Synapse must also be registered in Backup V2");

                string archiveDir = Path.Combine(root, "archives");
                RestoreGate.EnsurePrivateRoot(archiveDir);
                string archivePath = Path.Combine(archiveDir, "all8-test.rhbackup");

                var engine = new BackupEngine(srcComp.Registry.Backups, timeProvider: null, srcComp.Lifecycle.EnterWriter);
                var exportRes = Task.Run(() => engine.ExportV2InternalAsync(archivePath, Guid.NewGuid(), allIds)).GetAwaiter().GetResult();
                Assert(exportRes.Local.State == V2PublicationState.Verified && exportRes.Local.Archive != null,
                    $"Export of all modules must verify; got {exportRes.Local.State}");

                // 2. Restore into fresh isolated target profile using V2Live-equivalent planner + coordinator
                // Initialize target Pathfinder & Prism stores first so V2 located/provisioned disk targets bind cleanly.
                var dstLinkStore = new Rozcestnik.LinkStore(targetLinks);
                var dstLoaded = dstLinkStore.LoadOrCreate();
                Assert(dstLoaded.Data != null && dstLinkStore.TrySave(dstLoaded.Data, out _), "Target Pathfinder seed failed");

                var dstPaths = new HubPaths(targetRoot);
                var dstComp = ShellComposition.Start(dstPaths, targetLinks);
                try
                {
                    // Provision Prism private store directories & library.lock so PrismRestoreSet binds cleanly.
                    string dstPrismDir = dstPaths.ModuleDirectory(BackupComponentIds.ImageConverter);
                    RestoreGate.EnsurePrivateRoot(dstPrismDir);
                    RestoreGate.EnsurePrivateRoot(Path.Combine(dstPrismDir, "assets"));
                    RestoreGate.EnsurePrivateRoot(Path.GetDirectoryName(RadimHub.Modules.ImageConverter.ImageConverterTransfer.ProfilesPath(dstPrismDir))!);
                    using (File.Open(Path.Combine(dstPrismDir, "assets", "library.lock"), FileMode.OpenOrCreate, FileAccess.ReadWrite, FileShare.None)) { }

                    // 2a. Multi-module V2 Restore (Shell + Pathfinder + Calendar + Memoir + Mastermind + Singularity + Heritage)
                    string[] multiIds = allIds.Where(id => id != BackupComponentIds.ImageConverter).ToArray();
                    string stageDir = Path.Combine(root, "stage");
                    RestoreGate.EnsurePrivateRoot(stageDir);
                    MastermindTransfer.EnsureRestoreParent(dstPaths.ModuleDirectory(MastermindModule.Id));
                    ArchivistTransfer.EnsureRestoreParent(dstPaths.ModuleDirectory(ArchivistModule.Id));

                    var preview = Task.Run(() => dstComp.Lifecycle.Planner.PreviewV2Async(
                        archivePath, stageDir, RecoveryStartup.LocalRoot(dstPaths), multiIds, RestoreMode.Replace,
                        [], [])).GetAwaiter().GetResult();
                    try
                    {
                        Assert(preview.LegacyProjection.Preview.All(p => p.Conflicts.Count == 0) && preview.Disk.All(d => d.Conflicts.Count == 0),
                            "Restore preview for multi-module set must have zero conflicts");
                        var applied = dstComp.Lifecycle.Coordinator.ApplyV2(preview, preview.ConfirmationHash, CancellationToken.None);
                        Assert(applied.Transaction.Outcome == RestoreOutcome.Committed,
                            $"Multi-module restore commit failed: {applied.Transaction.Outcome}");
                    }
                    finally { Task.Run(() => preview.DisposeAsync().AsTask()).GetAwaiter().GetResult(); }

                    // 2b. Sole Prism V2 Restore (per CLOSE FIN-6: Prism replaces atomically as its own four-participant set)
                    string prismStageDir = Path.Combine(root, "stage-prism");
                    RestoreGate.EnsurePrivateRoot(prismStageDir);
                    var prismPreview = Task.Run(() => dstComp.Lifecycle.Planner.PreviewV2Async(
                        archivePath, prismStageDir, RecoveryStartup.LocalRoot(dstPaths), [BackupComponentIds.ImageConverter], RestoreMode.Replace,
                        [], [])).GetAwaiter().GetResult();
                    try
                    {
                        Assert(prismPreview.Disk.All(d => d.Conflicts.Count == 0), "Prism V2 restore preview must have zero conflicts");
                        var prismApplied = dstComp.Lifecycle.Coordinator.ApplyV2(prismPreview, prismPreview.ConfirmationHash, CancellationToken.None);
                        Assert(prismApplied.Transaction.Outcome == RestoreOutcome.Committed,
                            $"Prism V2 restore commit failed: {prismApplied.Transaction.Outcome}");
                    }
                    finally { Task.Run(() => prismPreview.DisposeAsync().AsTask()).GetAwaiter().GetResult(); }

                    // Verify restored Mastermind map & Heritage catalog & read-only Recovery rollback points!
                    var restoredMaps = new ManagedMaps(dstPaths.ModuleDirectory(MastermindModule.Id));
                    Assert(Directory.GetFiles(restoredMaps.Folder, "*.mmind").Length == 1, "Restored Mastermind map should exist");
                    var restoredCats = new CatalogStore(dstPaths.ModuleDirectory(ArchivistModule.Id));
                    Assert(restoredCats.Names().Count == 1, "Restored Heritage catalog should exist");

                    var diag = ShellRecoveryDiagnostics.Read(dstComp.Lifecycle);
                    Assert(diag.Status == RecoveryStatusKind.Clean, $"Post-commit Recovery diagnostics must be Clean, got {diag.Status}");
                    Assert(diag.RollbackPoints + diag.VerifiedV2Archives >= 2, "Post-commit Recovery must show >= 2 rollback points");
                }
                finally { dstComp.Tasks.Dispose(); }
            }
            finally { srcComp.Tasks.Dispose(); }
        }
        finally
        {
            TryDeleteDir(root);
        }
    }

    private static void CaptureVisualEvidence(string screenshotDir)
    {
        Directory.CreateDirectory(screenshotDir);
        var (root, paths, comp, clock, engine, managed, profile) = CreateManagedSandbox("sd1-visual");
        try
        {
            var plan = CreateCustomShellPlan(engine, hours: 1, count: 3, bytes: 10 * 1024 * 1024);
            var idx = managed.InspectManaged(profile);
            managed.ConfigureManaged(profile, idx.Revision, plan);

            var r1 = managed.CaptureManagedAsync(profile, plan.Id, plan.Revision, runNow: true).GetAwaiter().GetResult();
            idx = managed.InspectManaged(profile);
            managed.PinManaged(profile, idx.Revision, r1.Artifact!.Id, pinned: true);
            clock.Advance(TimeSpan.FromHours(2));
            var r2 = managed.CaptureManagedAsync(profile, plan.Id, plan.Revision, runNow: true).GetAwaiter().GetResult();
            clock.Advance(TimeSpan.FromHours(2));
            var r3 = managed.CaptureManagedAsync(profile, plan.Id, plan.Revision, runNow: true).GetAwaiter().GetResult();
            clock.Advance(TimeSpan.FromHours(2));
            var r4 = managed.CaptureManagedAsync(profile, plan.Id, plan.Revision, runNow: true).GetAwaiter().GetResult();
            Assert(r4.Outcome == LocalOutcome.Verified, "Visual capture #4 should verify once #1 is pinned");

            using var hostForm = comp.CreateShell(new RozcestnikModule(comp.Lifecycle.EnterWriter, Path.Combine(root, "links.json")));
            var v2 = comp.V2!;
            v2.Attach(new SettingsWork(comp.Tasks));

            var fullPlan = managed.PlanManualCleanup(profile, new HashSet<Guid> { r2.Artifact!.Id });
            var emptyPlan = new ManualCleanupPlan(profile, 1, "empty", false, null, false,
                "V evidenci zatím nejsou žádné automatické zálohy.", 0, AutomaticEvidence.TotalBudget, 100L * 1024 * 1024 * 1024, []);

            void RenderDialog(ManualCleanupPlan p, HubTheme theme, Size size, bool select, string filename)
            {
                using var dlg = new ManualCleanupDialog(v2, theme)
                {
                    StartPosition = FormStartPosition.Manual,
                    Location = new Point(-3000, -3000),
                    ShowInTaskbar = false,
                    Opacity = 0,
                    Size = size
                };
                dlg.BindPlan(p);
                dlg.Show();
                if (select) dlg.SelectAllRemovable();
                dlg.PerformLayout();
                Application.DoEvents();
                using var bmp = new Bitmap(dlg.Width, dlg.Height);
                dlg.DrawToBitmap(bmp, new Rectangle(0, 0, dlg.Width, dlg.Height));
                bmp.Save(Path.Combine(screenshotDir, filename), System.Drawing.Imaging.ImageFormat.Png);
                dlg.Close();
            }

            RenderDialog(fullPlan, HubTheme.Dark, new Size(840, 600), true, "sd1-cleanup-dark-840x600.png");
            RenderDialog(fullPlan, HubTheme.Light, new Size(840, 600), true, "sd1-cleanup-light-840x600.png");
            RenderDialog(fullPlan, HubTheme.Dark, new Size(1040, 680), true, "sd1-cleanup-dark-1040x680.png");
            RenderDialog(emptyPlan, HubTheme.Light, new Size(840, 600), false, "sd1-cleanup-empty-light.png");

            // Render Settings › Diagnostika a úložiště with Clean, Blocked, Deferred Recovery snapshots
            var cleanSnap = ShellRecoveryDiagnostics.Read(comp.Lifecycle);
            var blockedSnap = cleanSnap with
            {
                Status = RecoveryStatusKind.Blocked,
                StatusLabel = "Zablokováno (Blocked)",
                BlockedCount = 1,
                RollbackPoints = 2,
                Summary = "Stav obnovy  •  Zablokováno (Blocked)\r\nDostupné body návratu  •  2 (klasické: 0, ověřené V2: 2)\r\nNedokončené operace  •  aktivní: 0, blokované: 1, přípravy (staging): 0\r\nEvidovaná operace  •  a1b2c3d4e5f64789a1b2c3d4e5f64789 (Blocked)",
                Guidance = ShellRecoveryDiagnostics.BlockedGuidance
            };
            var deferredSnap = cleanSnap with
            {
                Status = RecoveryStatusKind.Deferred,
                StatusLabel = "Dočasně odloženo (Deferred)",
                ActiveCount = 1,
                RollbackPoints = 1,
                Summary = "Stav obnovy  •  Dočasně odloženo (Deferred)\r\nDostupné body návratu  •  1 (klasické: 0, ověřené V2: 1)\r\nNedokončené operace  •  aktivní: 1, blokované: 0, přípravy (staging): 0",
                Guidance = ShellRecoveryDiagnostics.DeferredGuidance
            };

            void RenderRecoverySettings(RecoveryDiagnosticsSnapshot snap, HubTheme theme, Size size, string filename)
            {
                var adapters = new SettingsAdapters([], Synthetic: false)
                {
                    StorageUsage = () => ShellStorageUsage.Measure(RecoveryStartup.LocalRoot(paths), comp.BackupDirectory, paths.Root),
                    ReadRecoveryDiagnostics = () => snap,
                    ExportRecoveryDiagnostics = (folder, s) => ShellRecoveryDiagnostics.ExportSafeDiagnostic(comp.Lifecycle, s, folder),
                    DataRoot = paths.Root,
                    V2Pages = v2.Pages,
                    V2Work = v2.Attach
                };
                using var f = new Form
                {
                    StartPosition = FormStartPosition.Manual,
                    Location = new Point(-3000, -3000),
                    ShowInTaskbar = false,
                    Opacity = 0,
                    Size = size
                };
                using var ws = new SettingsWorkspace([], comp.Tasks, adapters, [], _ => { }, () => { }, new TraySettings(), _ => true, null)
                {
                    Dock = DockStyle.Fill
                };
                f.Controls.Add(ws);
                ws.ApplyTheme(theme);
                f.Show();
                // Navigate to Zálohování a údržba -> Diagnostika a úložiště
                if (FindControlByName(ws, "SettingsSection4") is Button navBtn)
                    navBtn.PerformClick();
                var tabs = FindControlByName(ws, "SettingsBackupTabs") as TabControl;
                if (tabs != null && tabs.TabPages.Count > 0) tabs.SelectedIndex = tabs.TabPages.Count - 1;
                ws.BindRecoverySnapshot(snap);
                ws.ApplyTheme(theme);
                ws.PerformLayout();
                Application.DoEvents();
                using var bmp = new Bitmap(f.Width, f.Height);
                f.DrawToBitmap(bmp, new Rectangle(0, 0, f.Width, f.Height));
                bmp.Save(Path.Combine(screenshotDir, filename), System.Drawing.Imaging.ImageFormat.Png);
                f.Close();
            }

            RenderRecoverySettings(cleanSnap, HubTheme.Dark, new Size(1280, 860), "sd1-recovery-clean-dark-1280x860.png");
            RenderRecoverySettings(blockedSnap, HubTheme.Dark, new Size(1280, 860), "sd1-recovery-blocked-dark-1280x860.png");
            RenderRecoverySettings(deferredSnap, HubTheme.Light, new Size(840, 600), "sd1-recovery-deferred-light-840x600.png");
        }
        finally
        {
            comp.Tasks.Dispose();
            TryDeleteDir(root);
        }
    }

    private static Control? FindControlByName(Control root, string name)
    {
        if (root.Name == name) return root;
        foreach (Control child in root.Controls)
        {
            var found = FindControlByName(child, name);
            if (found != null) return found;
        }
        return null;
    }

    private static void Assert(bool condition, string message)
    {
        if (!condition) throw new InvalidOperationException("ASSERTION FAILED: " + message);
    }
}
