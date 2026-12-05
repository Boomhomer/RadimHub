using System.Text.Json.Nodes;
using RadimHub.Modules.XmlFeedExplorer;
using RadimHub.Restore;
using RadimHub.XmlFeeds;
using static XmlRestoreFixture;
using FeedCatalog = RadimHub.XmlFeeds.FeedCatalog;

internal static partial class XmlRestorePlanTests
{
    internal static void RegisterCatalogPublication(Action<string, Action> run)
    {
        run("SPB-07D.4.4.4 absent keeps both the catalog and its staging absent", PublishAbsent);
        run("SPB-07D.4.4.4 Merge and Replace publish a complete standalone v15 with the journal revision", PublishNew);
        run("SPB-07D.4.4.4 trial is deterministic and malformed, mismatched and low-space inputs are refused", PublishPreflight);
        run("SPB-07D.4.4.4 failed publication leaves only the verified staged catalog for review", PublishFailure);
        run("SPB-07D.4.4.4 a catalog created after the final check is not overwritten", PublishCollision);
        run("SPB-07D.4.4.4 process termination before and after the atomic rename preserves the correct live state", PublishCrash);
    }

    private static void PublishAbsent()
    {
        using var env = new Env();
        var planner = env.Restore;
        var plan = env.Preview(env.Export(), RestoreMode.Replace, planner: planner);
        Assert(plan.CanApply && plan.Steps.All(step => step.Preview.Original == RestoreRevision.Missing));
        var result = new RestoreCoordinator(new RestoreGate(env.Gate), planner).Apply(plan, plan.ConfirmationHash);
        Assert(result.Outcome == RestoreOutcome.Committed, result.Failure?.ToString() ?? result.Outcome.ToString());
        Assert(JournalCatalog(env, result.OperationId).Target == RestoreRevision.Missing && !Directory.Exists(env.Hub));
    }

    private static void PublishNew()
    {
        foreach (var mode in Enum.GetValues<RestoreMode>())
        {
            using var env = new Env();
            var seeded = Seed(env.Source, workspace: false);
            var planner = env.Restore;
            var plan = env.Preview(env.Export(), mode, planner: planner);
            Assert(plan.CanApply && plan.Steps.All(step => step.Preview.Original == RestoreRevision.Missing));
            var result = new RestoreCoordinator(new RestoreGate(env.Gate), planner).Apply(plan, plan.ConfirmationHash);
            Assert(result.Outcome == RestoreOutcome.Committed, result.Failure?.ToString() ?? result.Outcome.ToString());
            var database = CatalogFile(env.Target);
            var step = JournalCatalog(env, result.OperationId);
            Assert(step.Original == RestoreRevision.Missing && step.CopyHash is null && step.Target.Exists &&
                PublicationRevision(database) == step.Target && CatalogTarget(env).ReadRevision() == step.Target);
            Assert(Snapshot(env.Target).Marker == new CatalogMarker(2, result.OperationId));
            Assert(XmlCatalogPublication.Inventory(env.Planner.CatalogRestoreStagingPath).Count == 0 && !File.Exists(WorkspaceFile(env.Target)));
            FeedCatalog.Verify(env.Target);
            var opened = new FeedCatalog(env.Target);
            Assert(opened.Load(FeedId).Definition.Sources.Select(source => source.Id).SequenceEqual(seeded.Feed.Sources.Select(source => source.Id)) &&
                opened.Load(FeedId).Definition.Sources.All(source => source.ApprovalRequired && source.SecretId is null) &&
                opened.LoadRevision(seeded.Revision.RevisionId) is { Confirmed: null } && opened.ActiveGeneration(FeedId) is null &&
                opened.ReadLocalState().Suspensions.Contains(new(RestoreSuspensionKind.PolicyActivation, FeedId, result.OperationId!.Value)));
            using var sql = Open(env.Target);
            using var command = sql.CreateCommand();
            command.CommandText = "SELECT count(*) FROM GenerationProtectedSnapshots";
            Assert(Equals(command.ExecuteScalar(), 0L));
        }
    }

    private static void PublishPreflight()
    {
        using var env = new Env();
        Seed(env.Source, workspace: false);
        var planner = env.Restore;
        var plan = env.Preview(env.Export(), RestoreMode.Merge, planner: planner);
        var step = plan.Steps[0];
        var target = CatalogTarget(env);
        var missing = RestoreRevision.Missing;
        var operation = Guid.NewGuid();
        var gate = new RestoreGate(env.Gate);
        using (gate.EnterExclusive())
        {
            var expected = target.ExpectedRevision(step.Preview.Candidate, missing, operation, CancellationToken.None);
            Assert(expected.Exists && expected == target.ExpectedRevision(step.Preview.Candidate, missing, operation, CancellationToken.None) &&
                expected != target.ExpectedRevision(step.Preview.Candidate, missing, Guid.NewGuid(), CancellationToken.None));
            var changed = JsonNode.Parse(step.Preview.Candidate)!.AsObject();
            changed["unknown"] = true;
            var invalid = System.Text.Encoding.UTF8.GetBytes(changed.ToJsonString());
            Assert(Thrown(() => target.ExpectedRevision(invalid, missing, operation, CancellationToken.None)) is InvalidDataException &&
                Thrown(() => target.Apply(invalid, missing, expected, operation, CancellationToken.None)) is InvalidDataException);
            Assert(!Directory.Exists(env.Hub));
            var wrong = expected with { Stamp = expected.Stamp + "-wrong" };
            Assert(Failure(() => target.Apply(step.Preview.Candidate, missing, wrong, operation, CancellationToken.None)) ==
                "XmlRestoreExpectedRevisionMismatch" && target.ReadRevision() == missing);
            Assert(XmlCatalogPublication.Inventory(env.Planner.CatalogRestoreStagingPath).Single().Operation == operation);
        }
        string[] unchanged = env.Files(env.Target);
        var coordinator = new RestoreCoordinator(gate, planner)
        {
            Volumes = path => path == env.Gate ? new("recovery", 64L << 20) : new("data", 0)
        };
        Assert(Thrown(() => coordinator.Apply(plan, plan.ConfirmationHash)) is IOException { Message: "Nedostatek místa na datovém svazku pro obnovu." });
        Assert(env.Files(env.Target).SequenceEqual(unchanged) && target.ReadRevision() == missing && !Entries(env).Contains("pending"));
    }

    private static void PublishFailure()
    {
        using var env = new Env();
        Seed(env.Source, workspace: false);
        var planner = env.Restore;
        var plan = env.Preview(env.Export(), RestoreMode.Merge, planner: planner);
        CatalogTarget(env).PublishCheckpoint = point =>
        {
            if (point == XmlCatalogPublishPoint.BeforePublish) throw new IOException("fixture publication failure");
        };
        var result = new RestoreCoordinator(new RestoreGate(env.Gate), planner).Apply(plan, plan.ConfirmationHash);
        Assert(result.Outcome == RestoreOutcome.RolledBack && result.Failure is IOException { Message: "fixture publication failure" },
            result.Failure?.ToString() ?? result.Outcome.ToString());
        Assert(CatalogTarget(env).ReadRevision() == RestoreRevision.Missing);
        var staged = StagedCatalog(env, result.OperationId);
        Assert(PublicationRevision(staged) == JournalCatalog(env, result.OperationId).Target);
        File.WriteAllText(Path.Combine(env.Planner.CatalogRestoreStagingPath, "foreign.txt"), "unknown");
        Assert(XmlCatalogPublication.Inventory(env.Planner.CatalogRestoreStagingPath).Any(entry => entry is { Name: "foreign.txt", Operation: null }));
    }

    private static void PublishCollision()
    {
        using var env = new Env();
        Seed(env.Source, workspace: false);
        var planner = env.Restore;
        var plan = env.Preview(env.Export(), RestoreMode.Merge, planner: planner);
        byte[]? foreign = null;
        var foreignId = Id(1310);
        CatalogTarget(env).PublishCheckpoint = point =>
        {
            if (point != XmlCatalogPublishPoint.BeforePublish) return;
            new FeedCatalog(env.Target).SaveGroup(new(foreignId, "Concurrent catalog"));
            foreign = File.ReadAllBytes(CatalogFile(env.Target));
        };
        var result = new RestoreCoordinator(new RestoreGate(env.Gate), planner).Apply(plan, plan.ConfirmationHash);
        Assert(result.Outcome == RestoreOutcome.Blocked && foreign is not null &&
            foreign.AsSpan().SequenceEqual(File.ReadAllBytes(CatalogFile(env.Target))), result.Failure?.ToString() ?? result.Outcome.ToString());
        Assert(new FeedCatalog(env.Target).LoadGroups().Single().Id == foreignId &&
            PublicationRevision(StagedCatalog(env, result.OperationId)) == JournalCatalog(env, null).Target);
    }

    private static void PublishCrash()
    {
        foreach (var point in Enum.GetValues<XmlCatalogPublishPoint>())
        {
            using var env = new Env();
            Seed(env.Source, workspace: false);
            File.WriteAllBytes(Path.Combine(env.Root, "publication-input.json"), env.Export());
            KillCatalogProcess(env.Root, point.ToString(), "--xml-catalog-publish-kill", "catalog-publication-checkpoint");
            var journal = RestoreJournal.Read(Path.Combine(env.Gate, "pending"));
            var step = journal.Steps.Single(row => row.TargetId == XmlIdentity.CatalogTarget);
            var live = CatalogTarget(env).ReadRevision();
            Assert(step.Original == RestoreRevision.Missing && step.State == StepState.ApplyIntent && !File.Exists(WorkspaceFile(env.Target)));
            if (point == XmlCatalogPublishPoint.BeforePublish)
                Assert(live == RestoreRevision.Missing && PublicationRevision(StagedCatalog(env, journal.OperationId)) == step.Target);
            else
                Assert(live == step.Target && PublicationRevision(CatalogFile(env.Target)) == step.Target &&
                    XmlCatalogPublication.Inventory(env.Planner.CatalogRestoreStagingPath).Count == 0);
        }
    }

    internal static void CatalogPublishChild(string root, string stage)
    {
        var env = new Env(root);
        var point = Enum.Parse<XmlCatalogPublishPoint>(stage);
        var planner = env.Restore;
        var plan = env.Preview(File.ReadAllBytes(Path.Combine(root, "publication-input.json")), RestoreMode.Merge, planner: planner);
        CatalogTarget(env).PublishCheckpoint = reached =>
        {
            if (reached != point) return;
            Console.WriteLine("catalog-publication-checkpoint");
            Console.Out.Flush();
            Thread.Sleep(Timeout.Infinite);
        };
        var result = new RestoreCoordinator(new RestoreGate(env.Gate), planner).Apply(plan, plan.ConfirmationHash);
        throw new InvalidOperationException("The child did not stop at publication.", result.Failure);
    }

    private static RestoreRevision PublicationRevision(string path) => new(true, XmlRestoreRevisions.Catalog(CatalogCopy.InspectPublication(path).Identity));

    private static JournalStep JournalCatalog(Env env, Guid? completed) => RestoreJournal.Read(Path.Combine(env.Gate,
        completed is Guid id ? $"completed-{id:N}" : "pending")).Steps.Single(step => step.TargetId == XmlIdentity.CatalogTarget);

    private static string StagedCatalog(Env env, Guid? operation)
    {
        string staging = env.Planner.CatalogRestoreStagingPath;
        var entry = XmlCatalogPublication.Inventory(staging).Single();
        Assert(entry.Operation is not null && entry.Operation == operation);
        return Path.Combine(staging, entry.Name);
    }
}
