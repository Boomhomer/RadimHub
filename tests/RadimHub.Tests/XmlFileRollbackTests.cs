using System.Security.Cryptography;
using RadimHub.Modules.XmlFeedExplorer;
using RadimHub.Restore;
using RadimHub.XmlFeeds;
using static XmlRestoreFixture;
using FeedCatalog = RadimHub.XmlFeeds.FeedCatalog;

internal static partial class XmlRestorePlanTests
{
    internal static void RegisterFileRollback(Action<string, Action> run)
    {
        run("SPB-07D.4.6.3 all original existence combinations restore in reverse order", FileRollbackMatrix);
        run("SPB-07D.4.6.3 changed or replaced workspace is preserved at the last check", FileRollbackForeignWorkspace);
        run("SPB-07D.4.6.3 catalog detachment refuses a collision, changed identity, sidecar or operational data", FileRollbackRefusals);
        run("SPB-07D.4.6.3 sharing and disk-full errors preserve retryable file rollback", FileRollbackRetry);
        run("SPB-07D.4.6.3 real process termination between catalog and workspace can be recovered", FileRollbackBetween);
        run("SPB-07D.4.6.3 repeated process termination across rollback boundaries can be recovered", FileRollbackCrashes);
        run("SPB-07D.4.6.3 interrupted detachment requires the preserved catalog before recovery can finish", FileRollbackMissingEvidence);
        run("SPB-07D.4.6.3 review resumes after Reverted with a valid detached catalog", () => FileRollbackRevertedEvidence("valid"));
        run("SPB-07D.4.6.3 review blocks after Reverted with a missing detached catalog", () => FileRollbackRevertedEvidence("missing"));
        run("SPB-07D.4.6.3 review blocks after Reverted with a damaged detached catalog", () => FileRollbackRevertedEvidence("damaged"));
        run("SPB-07D.4.6.3 review resumes without an artifact for a catalog that was never published", FileRollbackNeverPublished);
        run("SPB-07D.4.6.3 review blocks if observed publication disappears during recovery", FileRollbackDisappearedPublication);
    }

    private static void FileRollbackMatrix()
    {
        foreach (bool catalogExists in new[] { false, true })
        foreach (bool workspaceExists in new[] { false, true })
        {
            using var env = new Env();
            var backup = FileRollbackSeed(env, catalogExists, workspaceExists);
            byte[]? workspace = workspaceExists ? File.ReadAllBytes(WorkspaceFile(env.Target)) : null;
            string? catalog = catalogExists ? Dump(CatalogFile(env.Target)) : null;
            var planner = env.Restore;
            var coordinator = new RestoreCoordinator(new RestoreGate(env.Gate), planner);
            var plan = env.Preview(backup, RestoreMode.Replace, planner: planner);
            var order = new List<int>();
            string? appliedIdentity = null;
            coordinator.Checkpoint = (point, ordinal) =>
            {
                if (point == RestorePoint.AfterApplied && ordinal == 1)
                {
                    if (!catalogExists)
                    {
                        using var file = File.OpenRead(CatalogFile(env.Target));
                        appliedIdentity = WorkJournal.Identity(file);
                    }
                    throw new IOException("fixture post-publication failure");
                }
                if (point == RestorePoint.BeforeUndo) order.Add(ordinal);
            };
            var result = coordinator.Apply(plan, plan.ConfirmationHash);
            Assert(result.Outcome == RestoreOutcome.RolledBack && order.SequenceEqual([1, 0]),
                result.Failure?.ToString() ?? result.Outcome.ToString());
            CheckFileRollback(env, result.OperationId!.Value, catalog, workspace);
            if (!catalogExists)
            {
                using var file = File.OpenRead(DetachedCatalog(env, result.OperationId.Value));
                Assert(WorkJournal.Identity(file) == appliedIdentity);
                Assert(new FileInfo(file.Name).GetAccessControl().AreAccessRulesProtected);
            }
        }
    }

    private static void FileRollbackForeignWorkspace()
    {
        foreach (bool existed in new[] { false, true })
        foreach (bool identical in new[] { false, true })
        {
            using var env = new Env();
            var backup = FileRollbackSeed(env, catalog: false, workspace: existed);
            var planner = env.Restore;
            var journal = PauseFileRollback(env, backup, planner);
            string path = WorkspaceFile(env.Target);
            byte[] foreign = identical ? File.ReadAllBytes(path) : """{"schemaVersion":1,"section":"Library"}"""u8.ToArray();
            WorkspaceTarget(env).FileRollbackCheckpoint = point =>
            {
                if (point != XmlFileRollbackPoint.BeforeWorkspace) return;
                if (identical) File.Move(path, path + ".previous");
                File.WriteAllBytes(path, foreign);
            };
            var result = new RestoreCoordinator(new RestoreGate(env.Gate), planner).Recover();
            Assert(result.Outcome == RestoreOutcome.Blocked && result.Failure is RestoreEvidenceMismatchException);
            Assert(File.ReadAllBytes(WorkspaceFile(env.Target)).SequenceEqual(foreign) &&
                CatalogTarget(env).ReadRevision() == journal.Steps[0].Target);
            Assert(RestoreJournal.Read(Path.Combine(env.Gate, "pending")).State == JournalState.Blocked);
        }
    }

    private static void FileRollbackRefusals()
    {
        foreach (string reason in new[] { "existing collision", "collision", "identity", "sidecar", "history" })
        {
            using var env = new Env();
            var backup = FileRollbackSeed(env, catalog: false, workspace: false);
            var planner = env.Restore;
            var journal = PauseFileRollback(env, backup, planner);
            string live = CatalogFile(env.Target);
            string destination = DetachedCatalog(env, journal.OperationId);
            if (reason == "existing collision")
            {
                Directory.CreateDirectory(Path.GetDirectoryName(destination)!);
                File.WriteAllText(destination, "foreign destination");
            }
            if (reason == "history")
            {
                using (var sql = Open(env.Target))
                    Sql(sql, "INSERT INTO WorkFiles VALUES('foreign','identity',NULL,NULL)");
                Assert(CatalogTarget(env).ReadRevision() == journal.Steps[0].Target);
            }
            CatalogTarget(env).FileRollbackCheckpoint = point =>
            {
                if (point != XmlFileRollbackPoint.BeforeCatalogOpen) return;
                switch (reason)
                {
                    case "collision":
                        File.WriteAllText(destination, "foreign destination");
                        break;
                    case "identity":
                        File.Move(live, live + ".previous");
                        File.Copy(live + ".previous", live);
                        break;
                    case "sidecar":
                        File.WriteAllText(live + "-journal", "foreign sidecar");
                        break;
                }
            };
            byte[] bytes = File.ReadAllBytes(live);
            var result = new RestoreCoordinator(new RestoreGate(env.Gate), planner).Recover();
            Assert(result.Outcome == RestoreOutcome.Blocked && result.Failure is RestoreEvidenceMismatchException,
                reason + ": " + result.Failure);
            Assert(File.ReadAllBytes(live).SequenceEqual(bytes));
            Assert(WorkspaceTarget(env).ReadRevision() == (reason is "existing collision" or "history"
                ? journal.Steps[1].Target : journal.Steps[1].Original));
            Assert(reason.EndsWith("collision") ? File.ReadAllText(destination) == "foreign destination" : !File.Exists(destination));
            if (reason == "identity") Assert(File.Exists(live + ".previous"));
            if (reason == "sidecar") Assert(File.ReadAllText(live + "-journal") == "foreign sidecar");
            if (reason == "history") Assert(result.Failure?.Message == "XmlRestoreCatalogOperationalData");
            Assert(RestoreJournal.Read(Path.Combine(env.Gate, "pending")).OperationId == journal.OperationId);
        }
    }

    private static void FileRollbackRetry()
    {
        using var env = new Env();
        var backup = FileRollbackSeed(env, catalog: false, workspace: true);
        byte[] workspace = File.ReadAllBytes(WorkspaceFile(env.Target));
        var planner = env.Restore;
        var journal = PauseFileRollback(env, backup, planner);
        var gate = new RestoreGate(env.Gate);
        var coordinator = new RestoreCoordinator(gate, planner);
        using (new FileStream(WorkspaceFile(env.Target) + ".write.lock", FileMode.Open, FileAccess.ReadWrite, FileShare.None))
            CheckDeferred();
        Assert(WorkspaceTarget(env).ReadRevision() == journal.Steps[1].Target);
        coordinator.Checkpoint = (point, _) =>
        {
            if (point == RestorePoint.BeforeJournalWrite)
                throw new IOException("fixture Windows disk full during journal write", unchecked((int)0x80070070));
        };
        CheckDeferred();
        coordinator.Checkpoint = null;
        Assert(WorkspaceTarget(env).ReadRevision() == journal.Steps[1].Target);
        WorkspaceTarget(env).FileRollbackCheckpoint = point =>
        {
            if (point == XmlFileRollbackPoint.BeforeWorkspace)
                throw new IOException("fixture Windows disk full", unchecked((int)0x80070070));
        };
        CheckDeferred();
        Assert(WorkspaceTarget(env).ReadRevision() == journal.Steps[1].Target &&
            !Directory.EnumerateFiles(env.Target, "workspace.json.*.tmp").Any());
        WorkspaceTarget(env).FileRollbackCheckpoint = null;
        // Allows read-only verification, but excludes opening the exclusive rename handle.
        using (new FileStream(CatalogFile(env.Target), FileMode.Open, FileAccess.Read, FileShare.Read))
            CheckDeferred();
        Assert(File.ReadAllBytes(WorkspaceFile(env.Target)).SequenceEqual(workspace));
        using (var sqlite = Open(env.Target))
        using (var reader = sqlite.BeginTransaction(deferred: true))
        {
            using var query = sqlite.CreateCommand();
            query.Transaction = reader;
            query.CommandText = "SELECT count(*) FROM Feeds";
            query.ExecuteScalar();
            CheckDeferred();
        }
        CatalogTarget(env).FileRollbackCheckpoint = point =>
        {
            if (point == XmlFileRollbackPoint.BeforeCatalogMove)
                throw new IOException("fixture Windows disk full during detachment", unchecked((int)0x80070070));
        };
        CheckDeferred();
        CatalogTarget(env).FileRollbackCheckpoint = null;
        var result = coordinator.Recover();
        Assert(result.Outcome == RestoreOutcome.RolledBack, result.Failure?.ToString() ?? result.Outcome.ToString());
        CheckFileRollback(env, journal.OperationId, null, workspace);

        void CheckDeferred()
        {
            var result = coordinator.Recover();
            Assert(result.Outcome == RestoreOutcome.Deferred && RestoreJournal.ReadMarker(gate.Active) == journal.OperationId &&
                RestoreJournal.Read(gate.Pending).State == JournalState.RollingBack,
                result.Failure?.ToString() ?? result.Outcome.ToString());
            Assert(Thrown(() => gate.EnterWriter()) is IOException);
            Assert(!File.Exists(DetachedCatalog(env, journal.OperationId)));
        }
    }

    private static void FileRollbackBetween()
    {
        using var env = new Env();
        File.WriteAllBytes(Path.Combine(env.Root, "file-rollback-input.json"), FileRollbackSeed(env, catalog: false, workspace: false));
        KillFileRollbackChild(env, "between");
        var gate = new RestoreGate(env.Gate);
        var journal = RestoreJournal.Read(gate.Pending);
        Assert(journal.Steps[0].State == StepState.Applied && !File.Exists(WorkspaceFile(env.Target)));
        var result = new RestoreCoordinator(gate, env.Restore).Recover();
        Assert(result.Outcome == RestoreOutcome.RolledBack, result.Failure?.ToString() ?? result.Outcome.ToString());
        CheckFileRollback(env, journal.OperationId, null, null);
    }

    private static void FileRollbackMissingEvidence()
    {
        using var env = new Env();
        var backup = FileRollbackSeed(env, catalog: false, workspace: false);
        var planner = env.Restore;
        var journal = PauseFileRollback(env, backup, planner);
        var gate = new RestoreGate(env.Gate);
        var coordinator = new RestoreCoordinator(gate, planner);
        CatalogTarget(env).FileRollbackCheckpoint = point =>
        {
            if (point == XmlFileRollbackPoint.AfterCatalogMove) throw new IOException("fixture stop after detach");
        };
        var interrupted = coordinator.Recover();
        Assert(interrupted.Outcome == RestoreOutcome.Blocked && interrupted.Failure?.Message == "fixture stop after detach",
            interrupted.Failure?.ToString() ?? interrupted.Outcome.ToString());
        string path = DetachedCatalog(env, journal.OperationId);
        File.Move(path, path + ".displaced");
        var result = coordinator.Recover();
        Assert(result.Outcome == RestoreOutcome.Blocked && result.Failure is RestoreEvidenceMismatchException);
        Assert(CatalogTarget(env).ReadRevision() == RestoreRevision.Missing &&
            PublicationRevision(path + ".displaced") == journal.Steps[0].Target &&
            RestoreJournal.Read(gate.Pending).State == JournalState.Blocked);
    }

    private static void FileRollbackRevertedEvidence(string evidence)
    {
        using var env = new Env();
        var planner = env.Restore;
        var gate = new RestoreGate(env.Gate);
        var journal = PauseFileRollback(env, FileRollbackSeed(env, catalog: false, workspace: false), planner);
        KillFileRollbackChild(env, "before-rollback-terminal");
        var interrupted = RestoreJournal.Read(gate.Pending);
        string path = DetachedCatalog(env, journal.OperationId);
        Assert(interrupted.State == JournalState.RollingBack && interrupted.Steps[0].State == StepState.Reverted &&
            CatalogTarget(env).ReadRevision() == RestoreRevision.Missing && PublicationRevision(path) == journal.Steps[0].Target);

        byte[] damagedBytes = "damaged catalog fixture"u8.ToArray();
        if (evidence == "missing") File.Move(path, path + ".displaced");
        if (evidence == "damaged") File.WriteAllBytes(path, damagedBytes);

        bool wroteTarget = false;
        var coordinator = new RestoreCoordinator(gate, planner)
        {
            Checkpoint = (point, _) => { if (point == RestorePoint.BeforeUndo) wroteTarget = true; }
        };
        var result = coordinator.Recover();
        Assert(!wroteTarget);
        if (evidence == "valid")
        {
            Assert(result.Outcome == RestoreOutcome.RolledBack, result.Failure?.ToString() ?? result.Outcome.ToString());
            CheckFileRollback(env, journal.OperationId, null, null);
            return;
        }
        Assert(result.Outcome == RestoreOutcome.Blocked && result.Failure is RestoreEvidenceMismatchException,
            result.Failure?.ToString() ?? result.Outcome.ToString());
        Assert(RestoreJournal.Read(gate.Pending).State == JournalState.Blocked &&
            RestoreJournal.ReadMarker(gate.Active) == journal.OperationId &&
            CatalogTarget(env).ReadRevision() == RestoreRevision.Missing &&
            (evidence == "missing" ? !File.Exists(path) && File.Exists(path + ".displaced") :
                File.ReadAllBytes(path).SequenceEqual(damagedBytes)));
        Assert(Thrown(() => gate.EnterWriter()) is IOException);
    }

    private static void FileRollbackNeverPublished()
    {
        using var env = new Env();
        File.WriteAllBytes(Path.Combine(env.Root, "file-rollback-input.json"), FileRollbackSeed(env, catalog: false, workspace: false));
        KillFileRollbackChild(env, "before-catalog-apply");
        var gate = new RestoreGate(env.Gate);
        var applying = RestoreJournal.Read(gate.Pending);
        Assert(applying.Steps[0].State == StepState.ApplyIntent && applying.Steps[0].CreatesTarget);

        KillFileRollbackChild(env, "before-rollback-terminal");
        var interrupted = RestoreJournal.Read(gate.Pending);
        string path = DetachedCatalog(env, interrupted.OperationId);
        Assert(interrupted.State == JournalState.RollingBack && interrupted.Steps[0].State == StepState.Unpublished &&
            CatalogTarget(env).ReadRevision() == RestoreRevision.Missing && !File.Exists(path));
        var coordinator = new RestoreCoordinator(gate, env.Restore);
        var result = coordinator.Recover();
        Assert(result.Outcome == RestoreOutcome.RolledBack && coordinator.Recover().Outcome == RestoreOutcome.Clean &&
            !File.Exists(path), result.Failure?.ToString() ?? result.Outcome.ToString());
        var archive = RestoreJournal.Read(Path.Combine(env.Gate, $"completed-{interrupted.OperationId:N}"));
        Assert(archive.State == JournalState.RolledBack && archive.Steps[0].State == StepState.Unpublished);
    }

    private static void FileRollbackDisappearedPublication()
    {
        using var env = new Env();
        var gate = new RestoreGate(env.Gate);
        var planner = env.Restore;
        var plan = env.Preview(FileRollbackSeed(env, catalog: false, workspace: false), RestoreMode.Replace, planner: planner);
        string path = CatalogFile(env.Target);
        bool applied = false;
        var coordinator = new RestoreCoordinator(gate, planner)
        {
            Checkpoint = (point, ordinal) =>
            {
                if (point == RestorePoint.AfterApply && ordinal == 0)
                {
                    applied = true;
                    throw new IOException("fixture stop after first publication");
                }
                if (point == RestorePoint.BeforeJournalWrite && ordinal == -1 && applied && File.Exists(path))
                    File.Move(path, path + ".displaced");
            }
        };
        var result = coordinator.Apply(plan, plan.ConfirmationHash);
        Assert(result.Outcome == RestoreOutcome.Blocked && result.Failure is AggregateException error &&
            error.InnerExceptions.Any(failure => failure is RestoreEvidenceMismatchException),
            result.Failure?.ToString() ?? result.Outcome.ToString());
        var journal = RestoreJournal.Read(gate.Pending);
        Assert(journal.State == JournalState.Blocked && journal.Steps[0].State == StepState.ApplyIntent &&
            PublicationRevision(path + ".displaced") == journal.Steps[0].Target &&
            !File.Exists(DetachedCatalog(env, journal.OperationId)));
    }

    private static void FileRollbackCrashes()
    {
        foreach (bool existing in new[] { false, true })
        {
            using var env = new Env();
            var backup = FileRollbackSeed(env, existing, existing);
            string? catalog = existing ? Dump(CatalogFile(env.Target)) : null;
            byte[]? workspace = existing ? File.ReadAllBytes(WorkspaceFile(env.Target)) : null;
            var journal = PauseFileRollback(env, backup, env.Restore);
            KillFileRollbackChild(env, XmlFileRollbackPoint.BeforeWorkspace.ToString());
            string[] abandoned = Directory.GetFiles(env.Target, "workspace.json.*.tmp");
            Assert(abandoned.Length == (existing ? 1 : 0));
            Assert(WorkspaceTarget(env).ReadRevision() == journal.Steps[1].Target);
            KillFileRollbackChild(env, XmlFileRollbackPoint.AfterWorkspace.ToString());
            Assert(WorkspaceTarget(env).ReadRevision() == journal.Steps[1].Original);
            if (existing)
                KillFileRollbackChild(env, "catalog-commit");
            else
            {
                KillFileRollbackChild(env, XmlFileRollbackPoint.BeforeCatalogMove.ToString());
                Assert(CatalogTarget(env).ReadRevision() == journal.Steps[0].Target && !File.Exists(DetachedCatalog(env, journal.OperationId)));
                KillFileRollbackChild(env, XmlFileRollbackPoint.AfterCatalogMove.ToString());
                Assert(CatalogTarget(env).ReadRevision() == RestoreRevision.Missing && File.Exists(DetachedCatalog(env, journal.OperationId)));
            }
            Assert(CatalogTarget(env).ReadRevision() == journal.Steps[0].Original);
            var coordinator = new RestoreCoordinator(new RestoreGate(env.Gate), env.Restore);
            var result = coordinator.Recover();
            Assert(result.Outcome == RestoreOutcome.RolledBack, result.Failure?.ToString() ?? result.Outcome.ToString());
            CheckFileRollback(env, journal.OperationId, catalog, workspace);
            Assert(abandoned.All(path => File.ReadAllBytes(path).SequenceEqual(workspace!)));
            Assert(coordinator.Recover().Outcome == RestoreOutcome.Clean);
        }
    }

    private static void KillFileRollbackChild(Env env, string stage) =>
        KillCatalogProcess(env.Root, stage, "--xml-file-rollback-kill", "file-rollback-checkpoint");

    internal static void FileRollbackChild(string root, string stage)
    {
        var env = new Env(root);
        var planner = env.Restore;
        var coordinator = new RestoreCoordinator(new RestoreGate(env.Gate), planner);
        void Ready()
        {
            Console.WriteLine("file-rollback-checkpoint");
            Console.Out.Flush();
            Thread.Sleep(Timeout.Infinite);
        }
        RestoreResult result;
        if (stage is "between" or "before-catalog-apply")
        {
            int applyOrdinal = stage == "between" ? 1 : 0;
            coordinator.Checkpoint = (point, ordinal) => { if (point == RestorePoint.BeforeApply && ordinal == applyOrdinal) Ready(); };
            var plan = env.Preview(File.ReadAllBytes(Path.Combine(root, "file-rollback-input.json")), RestoreMode.Replace, planner: planner);
            result = coordinator.Apply(plan, plan.ConfirmationHash);
        }
        else
        {
            void At(XmlFileRollbackPoint point) { if (point.ToString() == stage) Ready(); }
            WorkspaceTarget(env).FileRollbackCheckpoint = At;
            CatalogTarget(env).FileRollbackCheckpoint = At;
            if (stage == "catalog-commit")
                CatalogTarget(env).RollbackCheckpoint = point => { if (point == XmlCatalogCommitPoint.AfterCommit) Ready(); };
            if (stage == "before-rollback-terminal")
            {
                int wholeJournalWrites = 0;
                coordinator.Checkpoint = (point, ordinal) =>
                {
                    if (point == RestorePoint.BeforeJournalWrite && ordinal == -1 && ++wholeJournalWrites == 2) Ready();
                };
            }
            result = coordinator.Recover();
        }
        throw new InvalidOperationException("The child did not reach the checkpoint.", result.Failure);
    }

    private static byte[] FileRollbackSeed(Env env, bool catalog, bool workspace)
    {
        Seed(env.Source, workspace: false);
        if (catalog) { env.Install(); Upgrade(env); }
        if (workspace)
        {
            Directory.CreateDirectory(env.Target);
            File.WriteAllBytes(WorkspaceFile(env.Target), """{ "schemaVersion": 1, "section": "Overview" }"""u8.ToArray());
        }
        new FeedCatalog(env.Source).SaveGroup(new(Id(1640), "Incoming"));
        WriteWorkspace(env.Source, ExplorerSection.Search, new(null, null));
        return env.Export();
    }

    private static RestoreJournal PauseFileRollback(Env env, byte[] backup, RestorePlanner planner)
    {
        var gate = new RestoreGate(env.Gate);
        var coordinator = new RestoreCoordinator(gate, planner)
        {
            Checkpoint = (point, ordinal) =>
            {
                if (point == RestorePoint.BeforeUndo || point == RestorePoint.AfterApplied && ordinal == 1)
                    throw new IOException("fixture pause");
            }
        };
        var plan = env.Preview(backup, RestoreMode.Replace, planner: planner);
        var result = coordinator.Apply(plan, plan.ConfirmationHash);
        Assert(result.Outcome == RestoreOutcome.Blocked && result.Failure is AggregateException,
            result.Failure?.ToString() ?? result.Outcome.ToString());
        var journal = RestoreJournal.Read(gate.Pending);
        Assert(journal.Steps[1].State == StepState.RollbackIntent);
        return journal;
    }

    private static string DetachedCatalog(Env env, Guid operation) =>
        XmlCatalogPublication.DetachedPath(env.Planner.DetachedCatalogPath, operation);

    private static void CheckFileRollback(Env env, Guid operation, string? catalog, byte[]? workspace)
    {
        string archive = Path.Combine(env.Gate, $"completed-{operation:N}");
        var journal = RestoreJournal.Read(archive);
        Assert(journal.State == JournalState.RolledBack && Revisions(env).SequenceEqual(journal.Steps.Select(step => step.Original)));
        Assert(catalog is null ? !File.Exists(CatalogFile(env.Target)) : Dump(CatalogFile(env.Target)) == catalog);
        Assert(workspace is null ? !File.Exists(WorkspaceFile(env.Target)) : File.ReadAllBytes(WorkspaceFile(env.Target)).SequenceEqual(workspace));
        if (catalog is null) Assert(PublicationRevision(DetachedCatalog(env, operation)) == journal.Steps[0].Target);
        for (int i = 0; i < journal.Steps.Length; i++)
        {
            string copy = RestoreJournal.CopyPath(archive, i);
            if (journal.Steps[i].CopyHash is { } hash)
                Assert(Convert.ToHexString(SHA256.HashData(File.ReadAllBytes(copy))) == hash);
        }
    }
}
