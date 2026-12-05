using System.Security.Cryptography;
using Microsoft.Data.Sqlite;
using RadimHub.Modules.XmlFeedExplorer;
using RadimHub.Restore;
using RadimHub.XmlFeeds;
using RadimHub.XmlProcessing;
using static XmlRestoreFixture;
using FeedCatalog = RadimHub.XmlFeeds.FeedCatalog;

internal static partial class XmlRestorePlanTests
{
    internal static void RegisterCatalogRollback(Action<string, Action> run)
    {
        run("SPB-07D.4.6.2 Merge restores exact catalog rows and history", () => RollbackRows(RestoreMode.Merge));
        run("SPB-07D.4.6.2 Replace restores exact catalog rows and history", () => RollbackRows(RestoreMode.Replace));
        run("SPB-07D.4.6.2 recovery refuses a foreign write inside the rollback window and a changed surviving validator", RollbackForeign);
        run("SPB-07D.4.6.2 a locked copy defers recovery and a corrupted copy blocks it", RollbackCopies);
        run("SPB-07D.4.6.2 real SQLITE_FULL during rollback leaves the publication intact and can be retried", RollbackSpace);
        run("SPB-07D.4.6.2 killing the process before or after rollback COMMIT can be recovered", RollbackCrash);
        run("SPB-07D.4.6.2 review refuses altered rows after rollback COMMIT despite the original revision", RestoredCatalogMismatch);
        run("SPB-07D.4.6.2 review aborts a rollback that would write history through a trigger", RollbackTrigger);
    }

    private static void RollbackRows(RestoreMode mode)
    {
        using var env = new Env();
        var (plan, restore) = RollbackPlan(env, mode, lastSequence: mode == RestoreMode.Replace);
        string database = CatalogFile(env.Target);
        using var heldCatalog = new FileStream(database, FileMode.Open, FileAccess.Read, FileShare.ReadWrite);
        string identity = WorkJournal.Identity(heldCatalog);
        string original = Dump(database);
        var marker = Snapshot(env.Target).Marker;
        Assert(marker is { Operation: not null });
        var gate = new RestoreGate(env.Gate);
        var coordinator = new RestoreCoordinator(gate, restore);
        string? applied = null;
        coordinator.Checkpoint = (point, ordinal) =>
        {
            if (point != RestorePoint.BeforeApply || ordinal != 1) return;
            applied = Dump(CatalogFile(env.Target));
            var live = Snapshot(env.Target);
            Assert(live.Marker != marker && live.History!.Current.Length == 0 &&
                live.Local!.Snapshots!.Any(snapshot => snapshot.Protection.Operation == live.Marker!.Operation));
            if (mode == RestoreMode.Replace) Assert(live.Marker?.Sequence == long.MaxValue);
            Assert(new FeedCatalog(env.Target).Validation(FileSource) is null &&
                new FeedCatalog(env.Target).Validation(FolderSource) is { Tag: "tag" });
            throw new IOException("fixture before workspace");
        };
        var result = coordinator.Apply(plan, plan.ConfirmationHash);
        Assert(result.Outcome == RestoreOutcome.RolledBack && result.Failure?.Message == "fixture before workspace",
            result.Failure?.ToString() ?? result.Outcome.ToString());
        Assert(applied is not null && applied != original && Snapshot(env.Target).Marker == marker);
        using (var published = new FileStream(database, FileMode.Open, FileAccess.Read, FileShare.ReadWrite))
            Assert(WorkJournal.Identity(published) == identity);
        var archive = Path.Combine(env.Gate, $"completed-{result.OperationId:N}");
        var journal = RestoreJournal.Read(archive);
        Assert(journal.State == JournalState.RolledBack && journal.Steps.All(step => step.State == StepState.Reverted));
        CheckRestoredCatalog(env, journal, original);
        var copy = RestoreJournal.CopyPath(archive, 0);
        Assert(Dump(copy) == original && Convert.ToHexString(SHA256.HashData(File.ReadAllBytes(copy))) == journal.Steps[0].CopyHash);
        Assert(coordinator.Recover().Outcome == RestoreOutcome.Clean);
    }

    private static void RollbackForeign()
    {
        foreach (bool advanceMarker in new[] { true, false })
        {
            using var env = new Env();
            var (plan, restore) = RollbackPlan(env, RestoreMode.Merge);
            var journal = PauseCatalogRollback(env, plan, restore);
            string? foreign = null;
            void Modify()
            {
                if (advanceMarker) new FeedCatalog(env.Target).SaveGroup(new(Id(1588), "Foreign group"));
                else
                {
                    // Counts and the marker agree, but a surviving validator is not part of the application delta.
                    using var sql = Open(env.Target);
                    Sql(sql, "UPDATE Validators SET tag='foreign-tag' WHERE source=$p0", FolderSource.ToString());
                    Assert(CatalogTarget(env).ReadRevision() == journal.Steps[0].Target);
                }
                foreign = Dump(CatalogFile(env.Target));
            }
            if (!advanceMarker) Modify();
            var coordinator = new RestoreCoordinator(new RestoreGate(env.Gate), restore)
            {
                Checkpoint = (point, _) =>
                {
                    if (advanceMarker && point == RestorePoint.BeforeUndo) Modify();
                }
            };
            var outcome = coordinator.Recover();
            Assert(outcome.Outcome == RestoreOutcome.Blocked && foreign is not null && Dump(CatalogFile(env.Target)) == foreign,
                outcome.Failure?.ToString() ?? outcome.Outcome.ToString());
            Assert(advanceMarker ? outcome.Failure is RestoreEvidenceMismatchException
                : outcome.Failure is InvalidDataException { Message: "CatalogRollbackUnexpectedDelta" });
        }
    }

    private static void RollbackCopies()
    {
        using var env = new Env();
        var (plan, restore) = RollbackPlan(env, RestoreMode.Merge);
        string original = Dump(CatalogFile(env.Target));
        var journal = PauseCatalogRollback(env, plan, restore);
        var gate = new RestoreGate(env.Gate);
        var coordinator = new RestoreCoordinator(gate, restore);
        string copy = RestoreJournal.CopyPath(gate.Pending, 0);
        byte[] bytes = File.ReadAllBytes(copy);
        using (new FileStream(copy, FileMode.Open, FileAccess.Read, FileShare.None))
        {
            Assert(coordinator.Recover().Outcome == RestoreOutcome.Deferred);
            Assert(RestoreJournal.Read(gate.Pending).State == JournalState.RollingBack && RestoreJournal.ReadMarker(gate.Active) == journal.OperationId);
            Assert(CatalogTarget(env).ReadRevision() == journal.Steps[0].Target);
        }
        File.AppendAllText(copy, "foreign");
        var blocked = coordinator.Recover();
        Assert(blocked.Outcome == RestoreOutcome.Blocked && blocked.Failure is RestoreEvidenceMismatchException);
        Assert(RestoreJournal.Read(gate.Pending).State == JournalState.Blocked &&
            CatalogTarget(env).ReadRevision() == journal.Steps[0].Target && File.ReadAllBytes(copy).Length > bytes.Length);
        Assert(Dump(CatalogFile(env.Target)) != original);
    }

    private static void RollbackSpace()
    {
        using var env = new Env();
        Seed(env.Source, workspace: false);
        env.Install();
        Upgrade(env);
        var catalog = new FeedCatalog(env.Target);
        catalog.Use(session =>
        {
            for (int i = 0; i < 500; i++)
                session.Exec("INSERT INTO FeedGroups VALUES($p0,$p1)", Id(2000 + i).ToString(), $"Obsolete {i} " + new string('A', 220));
            return true;
        });
        string original = Dump(CatalogFile(env.Target));
        var restore = env.Restore;
        var plan = env.Preview(env.Export(), RestoreMode.Replace, planner: restore);
        var journal = PauseCatalogRollback(env, plan, restore);
        using (var sql = Open(env.Target)) Sql(sql, "VACUUM");
        string applied = Dump(CatalogFile(env.Target));
        var coordinator = new RestoreCoordinator(new RestoreGate(env.Gate), restore);
        var target = CatalogTarget(env);
        target.BeforeRollbackWrite = session =>
        {
            var pages = (long)session.One("PRAGMA main.page_count")!;
            session.Exec($"PRAGMA main.max_page_count={pages}");
        };
        var result = coordinator.Recover();
        Assert(result.Outcome == RestoreOutcome.Deferred && result.Failure?.InnerException is SqliteException { SqliteErrorCode: 13 },
            result.Failure?.ToString() ?? result.Outcome.ToString());
        Assert(CatalogTarget(env).ReadRevision() == journal.Steps[0].Target && Dump(CatalogFile(env.Target)) == applied);
        target.BeforeRollbackWrite = null;
        result = coordinator.Recover();
        Assert(result.Outcome == RestoreOutcome.RolledBack, result.Failure?.ToString() ?? result.Outcome.ToString());
        CheckRestoredCatalog(env, journal, original);
    }

    private static void RollbackCrash()
    {
        foreach (var point in Enum.GetValues<XmlCatalogCommitPoint>())
        {
            using var env = new Env();
            var (plan, restore) = RollbackPlan(env, RestoreMode.Replace);
            string original = Dump(CatalogFile(env.Target));
            var journal = PauseCatalogRollback(env, plan, restore);
            string applied = Dump(CatalogFile(env.Target));
            KillCatalogProcess(env.Root, point.ToString(), "--xml-catalog-rollback-kill", "catalog-rollback-checkpoint");
            string pending = Path.Combine(env.Gate, "pending");
            Assert(RestoreJournal.Read(pending).Steps[0].State == StepState.RollbackIntent);
            Assert(Dump(CatalogFile(env.Target)) == (point == XmlCatalogCommitPoint.BeforeCommit ? applied : original));
            var coordinator = new RestoreCoordinator(new RestoreGate(env.Gate), restore);
            int calls = 0;
            CatalogTarget(env).RollbackCheckpoint = _ => calls++;
            var result = coordinator.Recover();
            Assert(result.Outcome == RestoreOutcome.RolledBack && calls == (point == XmlCatalogCommitPoint.BeforeCommit ? 2 : 0),
                result.Failure?.ToString() ?? result.Outcome.ToString());
            CheckRestoredCatalog(env, journal, original);
            Assert(coordinator.Recover().Outcome == RestoreOutcome.Clean);
        }
    }

    private static void RestoredCatalogMismatch()
    {
        foreach (string change in new[]
        {
            "UPDATE Validators SET tag='foreign-after-commit'",
            """UPDATE ObservationChanges SET definition='{"evidence":"foreign"}'"""
        })
        {
            using var env = new Env();
            var (plan, restore) = RollbackPlan(env, RestoreMode.Merge);
            var journal = PauseCatalogRollback(env, plan, restore);
            KillCatalogProcess(env.Root, XmlCatalogCommitPoint.AfterCommit.ToString(),
                "--xml-catalog-rollback-kill", "catalog-rollback-checkpoint");
            using (var sql = Open(env.Target)) Sql(sql, change);
            Assert(CatalogTarget(env).ReadRevision() == journal.Steps[0].Original);
            string foreign = Dump(CatalogFile(env.Target));
            var result = new RestoreCoordinator(new RestoreGate(env.Gate), restore).Recover();
            Assert(result.Outcome == RestoreOutcome.Blocked && result.Failure is RestoreEvidenceMismatchException,
                result.Failure?.ToString() ?? result.Outcome.ToString());
            Assert(Dump(CatalogFile(env.Target)) == foreign);
            CheckRollbackEvidence(env, journal, JournalState.Blocked);
        }
    }

    private static void RollbackTrigger()
    {
        using var env = new Env();
        var (plan, restore) = RollbackPlan(env, RestoreMode.Merge);
        var journal = PauseCatalogRollback(env, plan, restore);
        using (var sql = Open(env.Target))
            Sql(sql, """
                CREATE TRIGGER fixture_history_side_effect AFTER UPDATE OF state ON FeedGenerations
                BEGIN
                    UPDATE ObservationChanges SET definition='{"evidence":"side effect"}';
                END
                """);
        string applied = Dump(CatalogFile(env.Target));
        int commits = 0;
        CatalogTarget(env).RollbackCheckpoint = _ => commits++;
        var result = new RestoreCoordinator(new RestoreGate(env.Gate), restore).Recover();
        Assert(result.Outcome == RestoreOutcome.Blocked &&
            result.Failure is InvalidDataException { Message: "CatalogRollbackUnexpectedSideEffect" },
            result.Failure?.ToString() ?? result.Outcome.ToString());
        Assert(commits == 0 && CatalogTarget(env).ReadRevision() == journal.Steps[0].Target);
        Assert(Dump(CatalogFile(env.Target)) == applied);
        CheckRollbackEvidence(env, journal, JournalState.RollingBack);
    }

    private static void CheckRollbackEvidence(Env env, RestoreJournal original, JournalState state)
    {
        string pending = Path.Combine(env.Gate, "pending");
        var journal = RestoreJournal.Read(pending);
        Assert(journal.State == state && journal.OperationId == original.OperationId &&
            journal.PlanHash == original.PlanHash && journal.Steps.SequenceEqual(original.Steps));
        Assert(RestoreJournal.ReadMarker(Path.Combine(env.Gate, "active")) == journal.OperationId);
        for (int i = 0; i < journal.Steps.Length; i++)
        {
            string copy = RestoreJournal.CopyPath(pending, i);
            Assert(journal.Steps[i].CopyHash is not null &&
                Convert.ToHexString(SHA256.HashData(File.ReadAllBytes(copy))) == journal.Steps[i].CopyHash);
        }
    }

    internal static void CatalogRollbackChild(string root, string stage)
    {
        var env = new Env(root);
        var expected = Enum.Parse<XmlCatalogCommitPoint>(stage);
        CatalogTarget(env).RollbackCheckpoint = point =>
        {
            if (point != expected) return;
            Console.WriteLine("catalog-rollback-checkpoint");
            Console.Out.Flush();
            Thread.Sleep(Timeout.Infinite);
        };
        var result = new RestoreCoordinator(new RestoreGate(env.Gate), env.Restore).Recover();
        throw new InvalidOperationException("The child did not stop at rollback COMMIT.", result.Failure);
    }

    private static (RestorePlan Plan, RestorePlanner Restore) RollbackPlan(Env env, RestoreMode mode, bool lastSequence = false)
    {
        var (_, seeded) = Local(env);
        var local = new FeedCatalog(env.Target);
        var incoming = new FeedCatalog(env.Source);
        Guid generation = local.ActiveGeneration(FeedId)!.Value;
        string hash = local.AcquisitionHistory(FeedId).Single().Hash;
        AddLatestSnapshot(env, local, hash, FolderSource);
        var obsolete = new Feed(Id(1570), "Obsolete", [new(Id(1571), SourceKind.File, @"C:\Obsolete\feed.xml")], []);
        local.SaveFeed(obsolete);
        local.SaveUpdatePolicy(obsolete.Id, new(new(IndexMode.Structural)));
        local.CreateDraft(obsolete.Id, new(RecordPath, new(), []));
        local.AddCategory(new("obsolete", "Obsolete", []));
        local.SaveSemanticGroup(new(Id(1572), "Old group", 3));
        local.SaveSemanticField(Field(Id(1573), "obsolete") with { Group = Id(1572), Category = "obsolete" });
        local.Use(session =>
        {
            session.Exec("INSERT INTO StructureHistory VALUES($p0,$p1,$p2,1,'{}')", Id(1575).ToString(), FeedId.ToString(), hash);
            session.Exec("""
                INSERT INTO StructureObservations(acquisition,algorithm,structure,observed)
                SELECT id,1,$p0,'2026-12-01T08:00:00Z' FROM FeedAcquisitions WHERE feed=$p1 AND sequence=1
                """, Id(1575).ToString(), FeedId.ToString());
            session.Exec("""
                INSERT INTO ObservationRevisions(acquisition,algorithm,revision)
                SELECT id,1,$p0 FROM FeedAcquisitions WHERE feed=$p1 AND sequence=1
                """, seeded.Revision.RevisionId.ToString(), FeedId.ToString());
            session.Exec("""
                INSERT INTO ObservationChanges(acquisition,algorithm,context,definition)
                SELECT id,1,'fixture','{"evidence":"original"}' FROM FeedAcquisitions WHERE feed=$p0 AND sequence=1
                """, FeedId.ToString());
            session.Exec("INSERT INTO GenerationPins VALUES('fixture',1,1234567)");
            session.Exec("""
                INSERT INTO UpdateAttempts VALUES($p0,$p1,'2026-12-01T08:00:00Z','2026-12-01T08:01:00Z','Completed','{"report":"original"}')
                """, Id(1577).ToString(), FeedId.ToString());
            return true;
        });
        var earlier = Guid.NewGuid();
        local.AddLocalState(earlier, [new(RestoreSuspensionKind.PolicyActivation, FeedId, earlier)],
            [new(generation, GenerationProtectionReason.Mapping, earlier)]);
        if (lastSequence)
        {
            using var sql = Open(env.Target);
            Sql(sql, "UPDATE CatalogMarker SET sequence=$p0 WHERE id=1", long.MaxValue - 1);
        }

        incoming.SaveFeed(seeded.Feed with
        {
            Name = "Updated feed",
            Sources = [seeded.Feed.Sources[1], seeded.Feed.Sources[0] with { Location = @"C:\Changed\feed.xml" }]
        });
        incoming.SaveGroup(new(Id(1574), "Incoming"));
        incoming.SaveSemanticGroup(new(Id(1576), "New schema group", 4));
        incoming.SaveSemanticField(seeded.Field with { Group = Id(1576) });
        var backup = env.Export();
        var (_, decisions) = Resolve(env, backup, mode, conflict => new(conflict.Key, RestoreChoice.UseIncoming));
        var restore = env.Restore;
        return (env.Preview(backup, mode, decisions, planner: restore), restore);
    }

    private static RestoreJournal PauseCatalogRollback(Env env, RestorePlan plan, RestorePlanner restore)
    {
        var gate = new RestoreGate(env.Gate);
        var coordinator = new RestoreCoordinator(gate, restore)
        {
            Checkpoint = (point, ordinal) =>
            {
                if (point == RestorePoint.BeforeApply && ordinal == 1 || point == RestorePoint.BeforeUndo)
                    throw new IOException("fixture pause before catalog rollback");
            }
        };
        var result = coordinator.Apply(plan, plan.ConfirmationHash);
        var journal = RestoreJournal.Read(gate.Pending);
        Assert(result.Outcome == RestoreOutcome.Blocked && journal.State == JournalState.RollingBack &&
            CatalogTarget(env).ReadRevision() == journal.Steps[0].Target, result.Failure?.ToString() ?? result.Outcome.ToString());
        return journal;
    }

    private static void CheckRestoredCatalog(Env env, RestoreJournal journal, string original)
    {
        Assert(CatalogTarget(env).ReadRevision() == journal.Steps[0].Original);
        Assert(Dump(CatalogFile(env.Target)) == original, "One or more catalog rows differ from the original.");
        using var sql = Open(env.Target);
        using var check = sql.CreateCommand();
        check.CommandText = "PRAGMA foreign_key_check";
        Assert(check.ExecuteScalar() is null);
    }
}
