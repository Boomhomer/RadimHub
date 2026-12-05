using System.Diagnostics;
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
    internal static void RegisterCatalogApplication(Action<string, Action> run)
    {
        run("SPB-07D.4.4.3 Merge commits the confirmed identities, local context and protections", ApplyMerge);
        run("SPB-07D.4.4.3 Replace removes only confirmed definitions and refuses history removal", ApplyReplace);
        run("SPB-07D.4.4.3 trial is deterministic and original, candidate and bound expected result are checked", TrialRevision);
        run("SPB-07D.4.4.3 coordination locks precede preparation of both stores", ApplyBoundaries);
        run("SPB-07D.4.4.3 a failure before COMMIT rolls back the catalog and its marker", FailedCommit);
        run("SPB-07D.4.4.3 a killed process before or after COMMIT leaves exactly the original or expected revision", ApplyCrash);
        run("SPB-07D.4.4 review policy activation suspends the owning feed by its stored ID", PolicySuspensionOwner);
        run("SPB-07D.4.4 review incomplete or altered v15 snapshot protection refuses to open", RequiredSnapshotProtection);
        run("SPB-07D.4.6.1 startup recovery defers an occupied XML coordination lock", RecoverCatalogCoordination);
    }

    private static void ApplyMerge()
    {
        using var env = new Env();
        var (_, seeded) = Local(env);
        SaveWorkspace(env.Target, 2, FeedId, FieldId, seeded.Feed.Name);
        var catalog = new FeedCatalog(env.Target);
        Guid generation = catalog.ActiveGeneration(FeedId)!.Value;
        var priorOperation = Guid.NewGuid();
        catalog.AddLocalState(priorOperation, [new(RestoreSuspensionKind.PolicyActivation, FeedId, priorOperation)],
            [new(generation, GenerationProtectionReason.Mapping, priorOperation)]);

        var trusted = seeded.Feed.Sources[1] with { TrustNetwork = true };
        var localSecret = new Source(Id(1201), SourceKind.Http, "https://local-private.invalid/feed", Auth: Authentication.Basic,
            SecretId: Id(1202), TrustNetwork: true);
        var before = catalog.Load(FeedId).Definition;
        catalog.SaveFeed(before with { Sources = [before.Sources[0], trusted, localSecret] });
        string previousGenerationHash = catalog.ReadGeneration(FeedId, generation)!.Identity.Hash;
        string retainedHash = AddLatestSnapshot(env, catalog, previousGenerationHash, trusted.Id);

        var imported = new FeedCatalog(env.Source);
        imported.SaveFeed(seeded.Feed with
        {
            Sources = [seeded.Feed.Sources[1], seeded.Feed.Sources[0] with { Location = @"C:\Imported\feed.xml" }, localSecret]
        });
        var newSource = new Source(Id(1203), SourceKind.Http, "https://source-private.invalid/other",
            Auth: Authentication.Bearer, SecretId: Id(1204));
        var plainHttp = new Source(Id(1207), SourceKind.Http, "http://source.example.com/feed", PublicHttp: true);
        imported.SaveGroup(new(Id(1208), "New group"));
        imported.AddCategory(new("new-kind", "New category", []));
        imported.SaveSemanticGroup(new(Id(1209), "New schema group", 2));
        imported.SaveSemanticField(Field(Id(1210), "new_field") with { Group = Id(1209), Category = "new-kind" });
        imported.SaveFeed(new(Id(1205), "New synthetic feed", [newSource, plainHttp], [Id(1208)]));
        var newPolicy = new UpdatePolicy(new(IndexMode.Structural), UpdateTrigger.Open, Automatic: true);
        imported.SaveUpdatePolicy(Id(1205), newPolicy);
        var importedRevision = imported.CreateDraft(Id(1205), new(RecordPath, new(), []));
        var backup = env.Export();
        var (composition, decisions) = Resolve(env, backup, RestoreMode.Merge, conflict =>
            new(conflict.Key, conflict.Key.ItemId == localSecret.Id ? RestoreChoice.KeepLocal : RestoreChoice.UseIncoming));
        Assert(composition.Catalog!.Protections.Single().Snapshots.Contains(retainedHash));
        var planner = env.Restore;
        var plan = env.Preview(backup, RestoreMode.Merge, decisions, planner: planner);
        var revisions = Revisions(env);
        var oldAuthor = catalog.LoadRevision(seeded.Revision.RevisionId);
        var oldValidator = catalog.Validation(trusted.Id);
        var oldAcquisitions = catalog.AcquisitionHistory(FeedId).ToArray();
        var result = new RestoreCoordinator(new RestoreGate(env.Gate), planner).Apply(plan, plan.ConfirmationHash);
        Assert(result.Outcome == RestoreOutcome.Committed && result.OperationId.HasValue, result.Failure?.ToString() ?? result.Outcome.ToString());
        var reopened = new FeedCatalog(env.Target);
        var state = reopened.Load(FeedId);
        Assert(state.Definition.Sources.Select(source => source.Id).SequenceEqual([FolderSource, FileSource, localSecret.Id]));
        Assert(FeedCatalog.Pack(state.Definition.Sources[0]) == FeedCatalog.Pack(trusted) && state.Definition.Sources[2] == localSecret);
        Assert(state.Definition.Sources[1] is { ApprovalRequired: true, TrustNetwork: false, Location: @"C:\Imported\feed.xml" });
        Assert(reopened.Validation(FileSource) is null && reopened.Validation(trusted.Id) == oldValidator);
        var added = reopened.Load(Id(1205)).Definition;
        Assert(added.Sources is
            [{ Location: "", SecretId: null, ApprovalRequired: true, Auth: Authentication.Bearer },
             { Location: "http://source.example.com/feed", PublicHttp: false, ApprovalRequired: true }] &&
            added.Groups.SequenceEqual([Id(1208)]) && FeedCatalog.Pack(reopened.GetUpdatePolicy(Id(1205))) == FeedCatalog.Pack(newPolicy));
        Assert(reopened.ReadSemanticSchema().Fields.Any(field => field.Id == Id(1210) && field.Category == "new-kind"));
        Assert(Failure(() => reopened.ApproveSource(Id(1205), newSource.Id, reopened.Load(Id(1205)).Revision)) == "SourceApprovalRequired");
        Assert(FeedCatalog.Pack(reopened.LoadRevision(oldAuthor.RevisionId)) == FeedCatalog.Pack(oldAuthor) &&
            reopened.LoadRevision(importedRevision.RevisionId).Confirmed is null);
        Assert(reopened.AcquisitionHistory(FeedId).SequenceEqual(oldAcquisitions) && reopened.Load(FeedId).LastSuccess?.Hash == retainedHash);
        Assert(reopened.ActiveGeneration(FeedId) is null && reopened.ReadGeneration(FeedId, generation)?.State == "Retired" &&
            reopened.UpdateStatus(FeedId).ActiveGeneration is null);
        var durable = reopened.ReadLocalState();
        Assert(durable.Protections.Contains(new(generation, GenerationProtectionReason.Mapping, priorOperation)) &&
            durable.Snapshots!.Any(row => row.Protection.Operation == result.OperationId && row.Hash == retainedHash) &&
            durable.Suspensions.Contains(new(RestoreSuspensionKind.PolicyActivation, FeedId, priorOperation)));
        Assert(reopened.IsFeedSuspended(FeedId) && reopened.IsFeedSuspended(Id(1205)) && Revisions(env)[1] == revisions[1]);
        Assert(Snapshot(env.Target).Marker?.Operation == result.OperationId);

        // A subsequent restore must keep every row from the first two operations even if no new invalidation is needed.
        var repeatPlanner = env.Restore;
        var repeatDecisions = Resolve(env, backup, RestoreMode.Merge, conflict => new(conflict.Key, RestoreChoice.KeepLocal)).Decisions;
        var repeated = env.Preview(backup, RestoreMode.Merge, repeatDecisions, planner: repeatPlanner);
        var next = new RestoreCoordinator(new RestoreGate(env.Gate), repeatPlanner).Apply(repeated, repeated.ConfirmationHash);
        Assert(next.Outcome == RestoreOutcome.Committed, next.Failure?.ToString() ?? next.Outcome.ToString());
        var latest = new FeedCatalog(env.Target).ReadLocalState();
        Assert(durable.Protections.All(latest.Protections.Contains) && durable.Suspensions.All(latest.Suspensions.Contains) &&
            durable.Snapshots!.All(latest.Snapshots!.Contains));
        CheckSnapshotRetention(env, reopened, generation, previousGenerationHash, retainedHash);
    }

    private static string AddLatestSnapshot(Env env, FeedCatalog catalog, string generationHash, Guid keptSource)
    {
        byte[] xml = "<later/>"u8.ToArray();
        string hash = Convert.ToHexString(SHA256.HashData(xml));
        string folder = Path.Combine(env.Target, "snapshots");
        Directory.CreateDirectory(folder);
        string path = Path.Combine(folder, hash + ".xml");
        File.WriteAllBytes(path, xml);
        using var handle = File.OpenRead(path);
        string identity = WorkJournal.Identity(handle);
        var acquisition = new Acquisition(FileSource, hash, xml.Length, 1, 1, DateTimeOffset.UnixEpoch, null, null, false, Id(1206));
        catalog.Use(session =>
        {
            session.Exec("INSERT INTO Snapshots VALUES($p0,$p1)", hash, xml.Length);
            session.Exec("INSERT INTO SnapshotFiles VALUES($p0,$p1,'Available')", hash, identity);
            session.Exec("INSERT INTO FeedAcquisitions VALUES($p0,$p1,2,$p2,$p3)", acquisition.AcquisitionId!.Value.ToString(),
                FeedId.ToString(), hash, acquisition.At.ToString("O"));
            session.Exec("UPDATE Feeds SET snapshot=$p0,success=$p1 WHERE id=$p2", hash, FeedCatalog.Pack(acquisition), FeedId.ToString());
            foreach (var source in new[] { FileSource, keptSource })
                session.Exec("INSERT INTO Validators VALUES($p0,$p1,$p2,$p3,NULL)", source.ToString(), generationHash,
                    "https://synthetic.invalid/endpoint", "tag");
            return true;
        });
        return hash;
    }

    private static void CheckSnapshotRetention(Env env, FeedCatalog catalog, Guid generation, string currentHash, string protectedHash)
    {
        // Simulate later local activation and a more recent success. The generation has its own different snapshot.
        foreach (var row in catalog.ReadLocalState().Suspensions) catalog.ReleaseSuspension(row);
        catalog.Use(session =>
        {
            session.Exec("UPDATE Feeds SET snapshot=$p0 WHERE id=$p1", currentHash, FeedId.ToString());
            return true;
        });
        var acquirer = new FeedAcquirer(catalog, new WorkerClient(Environment.ProcessPath!));
        var immediate = new RetentionPolicy(Generations: 1, Days: 0);
        string file = Path.Combine(env.Target, "snapshots", protectedHash + ".xml");
        var retained = catalog.MaintainAsync(FeedId, immediate, acquirer, CancellationToken.None).GetAwaiter().GetResult();
        Assert(retained.Snapshots == 0 && File.Exists(file));
        foreach (var row in catalog.ReadLocalState().Protections.Where(row => row.Generation == generation))
            catalog.ReleaseProtection(row);
        var released = catalog.MaintainAsync(FeedId, immediate, acquirer, CancellationToken.None).GetAwaiter().GetResult();
        Assert(released.Snapshots == 1 && !File.Exists(file) && catalog.ReadLocalState().Snapshots is null);
    }

    private static void ApplyReplace()
    {
        using var env = new Env();
        Seed(env.Source);
        var backup = env.Export();
        env.Install();
        _ = Upgrade(env);
        var catalog = new FeedCatalog(env.Target);
        var obsolete = new Feed(Id(1220), "Obsolete", [new(Id(1221), SourceKind.File, @"C:\Obsolete\feed.xml")], []);
        catalog.SaveFeed(obsolete);
        catalog.AddCategory(new("obsolete", "Obsolete", []));
        catalog.SaveSemanticGroup(new(Id(1222), "Obsolete schema group", 3));
        catalog.SaveSemanticField(Field(Id(1223), "obsolete") with { Group = Id(1222), Category = "obsolete" });
        var draft = catalog.CreateDraft(obsolete.Id, new(RecordPath, new(), []));
        catalog.SaveUpdatePolicy(obsolete.Id, new(new(IndexMode.Structural)));
        var operation = Guid.NewGuid();
        var pending = new RestoreSuspension(RestoreSuspensionKind.RevisionConfirmation, draft.RevisionId, operation);
        catalog.AddLocalState(operation, [pending], []);
        var planner = env.Restore;
        var coordinator = new RestoreCoordinator(new RestoreGate(env.Gate), planner);
        var blocked = env.Preview(backup, RestoreMode.Replace, planner: planner);
        Assert(Failure(() => coordinator.Apply(blocked, blocked.ConfirmationHash)) == "XmlRestorePlanInconsistent");
        Assert(FeedCatalog.Pack(catalog.LoadRevision(draft.RevisionId)) == FeedCatalog.Pack(draft));
        catalog.ReleaseSuspension(pending);
        var plan = env.Preview(backup, RestoreMode.Replace, planner: planner);
        var preview = XmlRestorePlanDocument.ReadCatalog(plan.Steps[0].Preview.Candidate).Projection;
        Assert(preview.Removals.Any(removal => removal.Item.Id == obsolete.Id) &&
            preview.Removals.Any(removal => removal.Item.Id == draft.RevisionId));
        var committed = coordinator.Apply(plan, plan.ConfirmationHash);
        Assert(committed.Outcome == RestoreOutcome.Committed && catalog.Select(all: true).SequenceEqual([FeedId]) &&
            catalog.Revisions(obsolete.Id).Count == 0, committed.Failure?.ToString() ?? committed.Outcome.ToString());
        Assert(catalog.Categories().All(category => category.Key != "obsolete") &&
            catalog.ReadSemanticSchema().Groups.All(group => group.Id != Id(1222)) &&
            catalog.ReadSemanticSchema().Fields.All(field => field.Id != Id(1223)));
    }

    private static void PolicySuspensionOwner()
    {
        using var env = new Env();
        Seed(env.Source);
        env.Install();
        _ = Upgrade(env);
        var source = new FeedCatalog(env.Source);
        source.SaveUpdatePolicy(FeedId, source.GetUpdatePolicy(FeedId) with { Triggers = UpdateTrigger.Open, Automatic = true });
        var policy = XmlIdentity.Policy(FeedId);
        var backup = env.Export();
        var (_, choices) = Resolve(env, backup, RestoreMode.Merge, conflict => new(conflict.Key, RestoreChoice.UseIncoming));
        var planner = env.Restore;
        var plan = env.Preview(backup, RestoreMode.Merge, choices, planner: planner);
        Assert(plan.CanApply && policy.ConflictId != FeedId && plan.Steps[0].Preview.Changes.Any(change =>
            change.ItemId == policy.ConflictId && change.Kind == RestoreChangeKind.Changed));
        Assert(XmlRestorePlanDocument.ReadCatalog(plan.Steps[0].Preview.Candidate).Projection.Requirements
            .SequenceEqual([new(XmlLocalRequirementKind.PolicyActivation, policy)]));
        var result = new RestoreCoordinator(new RestoreGate(env.Gate), planner).Apply(plan, plan.ConfirmationHash);
        Assert(result.Outcome == RestoreOutcome.Committed, result.Failure?.ToString() ?? result.Outcome.ToString());
        var reopened = new FeedCatalog(env.Target);
        Assert(reopened.IsFeedSuspended(FeedId) && !reopened.IsFeedSuspended(policy.ConflictId) &&
            reopened.ReadLocalState().Suspensions.SequenceEqual([new(RestoreSuspensionKind.PolicyActivation, FeedId, result.OperationId!.Value)]));
    }

    private static void RequiredSnapshotProtection()
    {
        using var env = new Env();
        _ = Local(env);
        var catalog = new FeedCatalog(env.Target);
        Guid generation = catalog.ActiveGeneration(FeedId)!.Value;
        Guid operation = Guid.NewGuid();
        string generationHash = catalog.AcquisitionHistory(FeedId).Single().Hash;
        string hash = AddLatestSnapshot(env, catalog, generationHash, FolderSource);
        catalog.Use(operation, session =>
        {
            var protection = new GenerationProtection(generation, GenerationProtectionReason.Mapping, operation);
            FeedCatalog.WriteLocalState(session, operation, [], [protection], [new(protection, hash)]);
            return true;
        });
        Assert(catalog.ReadLocalState().Snapshots!.Single().Hash == hash);
        using (var connection = Open(env.Target)) Sql(connection, "DROP TABLE GenerationProtectedSnapshots");
        VerifyRefusal();
        using (var connection = Open(env.Target)) Sql(connection,
            "CREATE TABLE GenerationProtectedSnapshots(generation TEXT,reason TEXT,operation TEXT,hash TEXT)");
        VerifyRefusal();

        void VerifyRefusal()
        {
            var before = env.Files(env.Target);
            Assert(Failure(() => _ = new FeedCatalog(env.Target)) == "DamagedCatalog" &&
                Failure(() => _ = CatalogCopy.ReadState(CatalogFile(env.Target))) == "DamagedCatalog" &&
                Failure(() => _ = CatalogTarget(env).ReadRevision()) == "XmlBackupCatalogIntegrity" &&
                Failure(() => _ = catalog.ReadLocalState()) == "DamagedCatalog");
            Assert(env.Files(env.Target).SequenceEqual(before));
            var acquirer = new FeedAcquirer(catalog, new WorkerClient(Environment.ProcessPath!));
            Assert(Failure(() => catalog.MaintainAsync(FeedId, new(Days: 0), acquirer, CancellationToken.None)
                .GetAwaiter().GetResult()) == "DamagedCatalog" && File.Exists(Path.Combine(env.Target, "snapshots", hash + ".xml")));
        }
    }

    private static void TrialRevision()
    {
        using var env = new Env();
        Seed(env.Source);
        env.Install();
        _ = Upgrade(env);
        new FeedCatalog(env.Source).SaveGroup(new(Id(1240), "Imported group"));
        var planner = env.Restore;
        var plan = env.Preview(env.Export(), RestoreMode.Merge, planner: planner);
        var step = plan.Steps[0];
        var target = CatalogTarget(env);
        var gate = new RestoreGate(env.Gate);
        using var coordination = target.AcquireCoordination(step.Preview.Original);
        using var writer = gate.EnterExclusive();
        var origin = step.Preview.Original;
        var operation = Guid.NewGuid();
        var before = Snapshot(env.Target);
        var first = target.ExpectedRevision(step.Preview.Candidate, origin, operation, CancellationToken.None);
        var second = target.ExpectedRevision(step.Preview.Candidate, origin, operation, CancellationToken.None);
        Assert(first == second && first != origin && target.ReadRevision() == origin && Snapshot(env.Target).Marker == before.Marker);
        Assert(target.ExpectedRevision(step.Preview.Candidate, origin, Guid.NewGuid(), CancellationToken.None) != first);
        var wrong = first with { Stamp = first.Stamp[..^1] + (first.Stamp[^1] == 'A' ? "B" : "A") };
        Assert(Failure(() => target.Apply(step.Preview.Candidate, origin, wrong, operation, CancellationToken.None)) ==
            "XmlRestoreExpectedRevisionMismatch");
        Assert(target.ReadRevision() == origin && Snapshot(env.Target).Marker == before.Marker);
        var other = JsonNodeFrom(step.Preview.Candidate);
        other["catalog"]!["data"]!["groups"]![0]!["name"] = "Different confirmed result";
        Assert(Failure(() => target.Apply(System.Text.Encoding.UTF8.GetBytes(other.ToJsonString()), origin, first, operation,
            CancellationToken.None)) == "XmlRestoreExpectedRevisionMismatch");
        Assert(target.ReadRevision() == origin);
        target.Apply(step.Preview.Candidate, origin, first, operation, CancellationToken.None);
        Assert(target.ReadRevision() == first && Snapshot(env.Target).Marker == new CatalogMarker(before.Marker!.Sequence + 1, operation));
        Assert(Thrown(() => target.Apply(step.Preview.Candidate, origin, first, operation, CancellationToken.None)) is RestorePlanChangedException);

        static System.Text.Json.Nodes.JsonObject JsonNodeFrom(byte[] bytes) =>
            System.Text.Json.Nodes.JsonNode.Parse(bytes)!.AsObject();
    }

    private static void ApplyBoundaries()
    {
        using var env = new Env();
        Seed(env.Source);
        env.Install();
        _ = Upgrade(env);
        SaveWorkspace(env.Source, 1, FeedId, FieldId);
        var planner = env.Restore;
        var plan = env.Preview(env.Export(), RestoreMode.Replace, planner: planner);
        var coordinator = new RestoreCoordinator(new RestoreGate(env.Gate), planner);
        var before = Revisions(env);
        using (CatalogTarget(env).AcquireCoordination(plan.Steps[0].Preview.Original))
            Assert(Thrown(() => coordinator.Apply(plan, plan.ConfirmationHash)) is IOException);
        Assert(Revisions(env).SequenceEqual(before) && Entries(env).All(name => !name.StartsWith("staging-", StringComparison.Ordinal)));
        var result = coordinator.Apply(plan, plan.ConfirmationHash);
        Assert(result.Outcome == RestoreOutcome.Committed && env.Planner.Read().Payload.Workspace.Data is { SchemaVersion: 1 },
            result.Failure?.ToString() ?? result.Outcome.ToString());
    }

    private static void FailedCommit()
    {
        using var env = new Env();
        Seed(env.Source);
        env.Install();
        _ = Upgrade(env);
        new FeedCatalog(env.Source).SaveGroup(new(Id(1260), "New"));
        var planner = env.Restore;
        var plan = env.Preview(env.Export(), RestoreMode.Merge, planner: planner);
        var original = Revisions(env);
        CatalogTarget(env).CommitCheckpoint = point =>
        {
            if (point == XmlCatalogCommitPoint.BeforeCommit) throw new IOException("fixture before catalog commit");
        };
        var outcome = new RestoreCoordinator(new RestoreGate(env.Gate), planner).Apply(plan, plan.ConfirmationHash);
        Assert(outcome.Outcome == RestoreOutcome.RolledBack && outcome.Failure is IOException { Message: "fixture before catalog commit" });
        Assert(Revisions(env).SequenceEqual(original));
    }

    private static void ApplyCrash()
    {
        foreach (var point in Enum.GetValues<XmlCatalogCommitPoint>())
        {
            using var env = new Env();
            Seed(env.Source);
            env.Install();
            _ = Upgrade(env);
            new FeedCatalog(env.Source).SaveGroup(new(Id(1270), "Crash fixture"));
            File.WriteAllBytes(Path.Combine(env.Root, "application-input.json"), env.Export());
            var original = Revisions(env);
            KillAtCommit(env.Root, point);
            var journal = RestoreJournal.Read(Path.Combine(env.Gate, "pending"));
            var step = journal.Steps.Single(step => step.TargetId == XmlIdentity.CatalogTarget);
            var actual = Revisions(env);
            Assert(actual[0] == (point == XmlCatalogCommitPoint.BeforeCommit ? step.Original : step.Target) &&
                step.Original == original[0] && actual[1] == original[1], $"Wrong durable state at {point}.");
        }
    }

    private static void KillAtCommit(string root, XmlCatalogCommitPoint point)
        => KillCatalogProcess(root, point.ToString(), "--xml-catalog-apply-kill", "catalog-commit-checkpoint");

    private static void RecoverCatalogCoordination()
    {
        using var env = new Env();
        Seed(env.Source);
        env.Install();
        Upgrade(env);
        new FeedCatalog(env.Source).SaveGroup(new(Id(1580), "Recovery lock fixture"));
        File.WriteAllBytes(Path.Combine(env.Root, "application-input.json"), env.Export());
        var original = Revisions(env);
        KillAtCommit(env.Root, XmlCatalogCommitPoint.BeforeCommit);
        var gate = new RestoreGate(env.Gate);
        var coordinator = new RestoreCoordinator(gate, env.Restore);
        var journal = RestoreJournal.Read(gate.Pending);
        string path = Path.Combine(env.Planner.StagingPath, "updates.lock");
        using (new FileStream(path, FileMode.OpenOrCreate, FileAccess.ReadWrite, FileShare.None))
        {
            var deferred = coordinator.Recover();
            Assert(deferred.Outcome == RestoreOutcome.Deferred && deferred.OperationId == journal.OperationId,
                deferred.Failure?.ToString() ?? deferred.Outcome.ToString());
            Assert(RestoreJournal.Read(gate.Pending).State == JournalState.Prepared &&
                RestoreJournal.ReadMarker(gate.Active) == journal.OperationId);
            Assert(Thrown(() => gate.EnterWriter()) is IOException);
        }
        var recovered = coordinator.Recover();
        Assert(recovered.Outcome == RestoreOutcome.RolledBack && Revisions(env).SequenceEqual(original),
            recovered.Failure?.ToString() ?? recovered.Outcome.ToString());
    }

    private static void KillCatalogProcess(string root, string point, string command, string signal)
    {
        var start = new ProcessStartInfo(Environment.ProcessPath!)
        { UseShellExecute = false, RedirectStandardOutput = true, RedirectStandardError = true, CreateNoWindow = true };
        if (string.Equals(Path.GetFileNameWithoutExtension(Environment.ProcessPath), "dotnet", StringComparison.OrdinalIgnoreCase))
            start.ArgumentList.Add(typeof(XmlRestorePlanTests).Assembly.Location);
        start.ArgumentList.Add(command);
        start.ArgumentList.Add(root);
        start.ArgumentList.Add(point);
        using var child = Process.Start(start)!;
        try
        {
            var errors = child.StandardError.ReadToEndAsync();
            var line = child.StandardOutput.ReadLineAsync();
            Assert(line.Wait(120_000) && line.Result == signal, "Child did not reach " + point + ": " +
                (child.HasExited ? errors.Result : line.IsCompleted ? line.Result : "timeout"));
            child.Kill();
            Assert(child.WaitForExit(30_000), "The child did not release its process handle.");
        }
        finally
        {
            if (!child.HasExited) { child.Kill(); child.WaitForExit(); }
        }
    }

    internal static void CatalogApplyChild(string root, string stage)
    {
        // The parent owns this directory and cleans it after inspecting the durable state.
        var env = new Env(root);
        var point = Enum.Parse<XmlCatalogCommitPoint>(stage);
        var planner = env.Restore;
        var plan = env.Preview(File.ReadAllBytes(Path.Combine(root, "application-input.json")), RestoreMode.Merge, planner: planner);
        CatalogTarget(env).CommitCheckpoint = reached =>
        {
            if (reached != point) return;
            Console.WriteLine("catalog-commit-checkpoint");
            Console.Out.Flush();
            Thread.Sleep(Timeout.Infinite);
        };
        var result = new RestoreCoordinator(new RestoreGate(env.Gate), planner).Apply(plan, plan.ConfirmationHash);
        throw new InvalidOperationException("The child did not stop at the catalog checkpoint.", result.Failure);
    }
}
