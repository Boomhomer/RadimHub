using System.Text;
using RadimHub.ImageDownloading;
using RadimHub.Modules.XmlFeedExplorer;
using RadimHub.Restore;
using RadimHub.XmlFeeds;
using static XmlRestoreFixture;
using FeedCatalog = RadimHub.XmlFeeds.FeedCatalog;

internal static partial class XmlRestorePlanTests
{
    internal static void RegisterWorkspaceApplication(Action<string, Action> run)
    {
        run("SPB-07D.4.5 Merge and Replace publish the confirmed workspace order and only retained local HTTP approval", WorkspacePreferences);
        run("SPB-07D.4.5 workspace references follow copied identities and confirmed neutral resets", WorkspaceReferences);
        run("SPB-07D.4.5 absent, empty and unchanged workspace preserve storage semantics and existing schemas", WorkspaceAbsence);
        run("SPB-07D.4.5 expected bytes are deterministic and the revision and real catalog are required", WorkspaceExpected);
        run("SPB-07D.4.5 workspace publication excludes cooperating writers and protects a concurrent edit or first creation", WorkspaceConcurrency);
        run("SPB-07D.4.5 failure before workspace publication rolls back the catalog and keeps both protective copies", WorkspaceFailure);
        run("SPB-07D.4.5 process termination before and after workspace publication leaves the revisions named by the journal", WorkspaceCrash);
    }

    private static void WorkspacePreferences()
    {
        foreach (var mode in Enum.GetValues<RestoreMode>())
        {
            using var env = new Env();
            var seeded = Seed(env.Source);
            env.Install();
            Upgrade(env);
            var renamed = seeded.Feed with { Name = "Renamed working feed" };
            new FeedCatalog(env.Source).SaveFeed(renamed);
            ProductImageProfile Image(int id, string name, int workers = 4) =>
                new(1, Id(id), name, new(Network: new(Workers: workers, AllowPublicHttp: true)));
            var retained = Image(1501, "Retained");
            var changed = Image(1502, "Changed");
            var removed = Image(1503, "Local only");
            var added = Image(1504, "Imported");
            var preset = new EnrichmentPreset(Id(1505), "Enrichment", new([FeedId]), [new(0, FieldId)], [new(FieldId)], [FeedId]);
            var export = new ExportProfile(1, Id(1506), "Export", "enrichment", ExportFormat.Xlsx,
                [new(FieldId.ToString("D"), "Field"), new("identity", "Identity")]);
            var rules = new QualityConfiguration(1, [new(Id(1507), "Length", QualityKind.MaxLength, [FieldId], Length: 100)]);
            var search = new SearchPreferences(MatchMode.Exact, false, [FeedId], [FeedGroupId], FieldId,
                [FieldId.ToString("D"), "name"], true, 55);
            var localLayout = new WorkLayout(null, null, LibraryFeed: FeedId, WorkingFeed: new(FeedId, seeded.Feed.Name),
                Analytics: new(null, null, null, ImageProfiles: [retained, changed, removed]));
            WriteWorkspace(env.Target, ExplorerSection.Overview, localLayout);
            WriteWorkspace(env.Source, ExplorerSection.Search, localLayout with
            {
                WorkingFeed = new(FeedId, "Untrusted saved label"),
                Tables = new() { ["search"] = [new("second", 50, true), new("first", 80, false)] },
                Analytics = new(null, null, rules.Write(), Enrichment: [preset], Exports: [export],
                    ImageProfiles: [Image(1502, changed.Name, 3), added, retained])
            }, search);

            var backup = env.Export();
            var (composition, decisions) = Resolve(env, backup, mode, conflict => new(conflict.Key, RestoreChoice.UseIncoming));
            var restore = env.Restore;
            var plan = env.Preview(backup, mode, decisions, planner: restore);
            var result = ApplyWorkspacePlan(env, restore, plan);
            var settings = new ExplorerSettings(env.Target);
            Assert(settings.Load() is (ExplorerSection.Search, "ungrouped", null));
            var layout = settings.Layout!;
            var analytics = layout.Analytics!;
            var ids = mode == RestoreMode.Merge ? new[] { retained.Id, changed.Id, removed.Id, added.Id } : [changed.Id, added.Id, retained.Id];
            Assert(analytics.ImageProfiles!.Select(profile => profile.Id).SequenceEqual(ids));
            var approvals = analytics.ImageProfiles!.ToDictionary(profile => profile.Id, profile => profile.Settings.Network!.AllowPublicHttp);
            Assert(approvals[retained.Id] && !approvals[changed.Id] && !approvals[added.Id] &&
                (mode == RestoreMode.Replace || approvals[removed.Id]));
            Assert(analytics.ImageProfiles!.Single(profile => profile.Id == changed.Id).Settings.Network!.Workers == 3);
            Assert(settings.Search!.Columns.SequenceEqual(search.Columns) && settings.Search.Feeds.SequenceEqual(search.Feeds) &&
                layout.Tables!["search"].Select(column => column.Key).SequenceEqual(["second", "first"]) &&
                layout.WorkingFeed == new WorkingFeed(FeedId, renamed.Name) && layout.LibraryFeed == FeedId);
            Assert(analytics.Enrichment!.Single().Id == preset.Id && analytics.Exports!.Single().Id == export.Id &&
                analytics.Exports![0].Fields.Select(field => field.Id).SequenceEqual(export.Fields.Select(field => field.Id)) &&
                QualityConfiguration.Read(analytics.Rules!).Rules.Single().Id == rules.Rules[0].Id);
            var saved = env.Planner.Read().Payload.Workspace.Data!;
            var projected = composition.Workspace!.Candidate!;
            Assert(XmlRestoreGraph.Canonical(saved) == XmlRestoreGraph.Canonical(projected with
            {
                ImageProfiles = projected.ImageProfiles!.Select(profile => profile with { RequiresPublicHttpApproval = approvals[profile.Id] }).ToArray()
            }));
            Assert(JournalWorkspace(env, result.OperationId).Target == WorkspaceTarget(env).ReadRevision());
        }
    }

    private static void WorkspaceReferences()
    {
        using var env = new Env();
        Guid group = Id(1520);
        new FeedCatalog(env.Source).SaveGroup(new(group, "Local group"));
        env.Install();
        Upgrade(env);
        new FeedCatalog(env.Source).SaveGroup(new(group, "Imported group"));
        var search = new SearchPreferences(MatchMode.Exact, false, [], [group], null, ["name"], false, 50);
        File.WriteAllBytes(WorkspaceFile(env.Source), ExplorerSettings.Encode(1, ExplorerSection.Search, group.ToString("D"), search, null));
        var backup = env.Export();
        var (composition, decisions) = Resolve(env, backup, RestoreMode.Merge,
            conflict => new(conflict.Key, RestoreChoice.CopyIncoming, Id: Id(1521)));
        Guid mapped = composition.Analysis.Map.Resolve(new(XmlItemKind.Group, group)).Id;
        Assert(mapped != group);
        var restore = env.Restore;
        ApplyWorkspacePlan(env, restore, env.Preview(backup, RestoreMode.Merge, decisions, planner: restore));
        var workspace = env.Planner.Read().Payload.Workspace.Data!;
        Assert(workspace.Group == mapped.ToString("D") && workspace.Search!.Groups.SequenceEqual([mapped]));

        File.Delete(WorkspaceFile(env.Source));
        new FeedCatalog(env.Source).RemoveGroup(group);
        var empty = env.Export();
        var replacement = env.Compose(empty, RestoreMode.Replace);
        Assert(replacement.Workspace!.Resets.Select(reset => reset.Neutral).ToHashSet()
            .SetEquals([XmlPreferenceNeutral.Null, XmlPreferenceNeutral.Remove]));
        restore = env.Restore;
        ApplyWorkspacePlan(env, restore, env.Preview(empty, RestoreMode.Replace, planner: restore));
        workspace = env.Planner.Read().Payload.Workspace.Data!;
        Assert(workspace.Group is null && workspace.Search is { All: false, Groups.Length: 0, Feeds.Length: 0 } &&
            workspace.Search.Columns.SequenceEqual(["name"]));
    }

    private static void WorkspaceAbsence()
    {
        using var env = new Env();
        var restore = env.Restore;
        var absent = env.Preview(env.Export(), RestoreMode.Merge, planner: restore);
        var result = ApplyWorkspacePlan(env, restore, absent);
        Assert(JournalWorkspace(env, result.OperationId).Target == RestoreRevision.Missing && !Directory.Exists(env.Target));

        Directory.CreateDirectory(env.Source);
        byte[] oldSchema = Encoding.UTF8.GetBytes("{ \"schemaVersion\": 1, \"section\": \"Overview\" }\r\n");
        File.WriteAllBytes(WorkspaceFile(env.Source), oldSchema);
        var backup = env.Export();
        restore = env.Restore;
        ApplyWorkspacePlan(env, restore, env.Preview(backup, RestoreMode.Replace, planner: restore));
        Assert(env.Planner.Read().Payload.Workspace.Data is { SchemaVersion: 1, Layout: null, Search: null });
        File.WriteAllBytes(WorkspaceFile(env.Target), oldSchema);
        File.SetLastWriteTimeUtc(WorkspaceFile(env.Target), DateTime.UnixEpoch);
        restore = env.Restore;
        result = ApplyWorkspacePlan(env, restore, env.Preview(backup, RestoreMode.Merge, planner: restore));
        var unchanged = JournalWorkspace(env, result.OperationId);
        Assert(unchanged.Original == unchanged.Target &&
            File.ReadAllBytes(WorkspaceFile(env.Target)).SequenceEqual(oldSchema) &&
            File.GetLastWriteTimeUtc(WorkspaceFile(env.Target)) == DateTime.UnixEpoch);

        WriteWorkspace(env.Source, ExplorerSection.Overview, new(null, null, Analytics: new(null, null, null, Exports: [])));
        restore = env.Restore;
        ApplyWorkspacePlan(env, restore, env.Preview(env.Export(), RestoreMode.Replace, planner: restore));
        Assert(env.Planner.Read().Payload.Workspace.Data is { SchemaVersion: 2, ExportProfiles.Length: 0, ImageProfiles: null, EnrichmentPresets: null });
    }

    private static void WorkspaceExpected()
    {
        using var env = new Env();
        Seed(env.Source);
        var plan = env.Preview(env.Export(), RestoreMode.Merge);
        var step = plan.Steps[1].Preview;
        var target = WorkspaceTarget(env);
        var operation = Guid.NewGuid();
        var expected = target.ExpectedRevision(step.Candidate, step.Original, operation, default);
        Assert(expected.Exists && expected == target.ExpectedRevision(step.Candidate, step.Original, Guid.NewGuid(), default) &&
            !Directory.Exists(env.Target));
        var wrong = expected with { Stamp = expected.Stamp + "-wrong" };
        Assert(Failure(() => target.Apply(step.Candidate, step.Original, wrong, operation, default)) == "XmlRestoreExpectedRevisionMismatch");
        // The catalog named in the backup is absent from the live store.
        Assert(Thrown(() => target.Apply(step.Candidate, step.Original, expected, operation, default)) is InvalidDataException);
        Assert(!File.Exists(WorkspaceFile(env.Target)) && !Directory.EnumerateFiles(env.Target, "*.tmp").Any());
        env.Install();
        File.Delete(WorkspaceFile(env.Target));
        target.Apply(step.Candidate, step.Original, expected, operation, default);
        Assert(target.ReadRevision() == expected && new ExplorerSettings(env.Target).Load().Warning is null);
    }

    private static void WorkspaceConcurrency()
    {
        foreach (bool exists in new[] { true, false })
        {
            using var env = new Env();
            WriteWorkspace(env.Source, ExplorerSection.Analysis, new(null, null));
            if (exists) WriteWorkspace(env.Target, ExplorerSection.Overview, null);
            var staleEditor = new ExplorerSettings(env.Target);
            Assert(staleEditor.Load().Warning is null);
            var step = env.Preview(env.Export(), RestoreMode.Replace).Steps[1].Preview;
            var target = WorkspaceTarget(env);
            Guid operation = Guid.NewGuid();
            var expected = target.ExpectedRevision(step.Candidate, step.Original, operation, default);
            byte[] foreign = ExplorerSettings.Encode(1, ExplorerSection.Library, null, null, null);
            target.WorkspaceCheckpoint = point =>
            {
                Assert(point == XmlWorkspacePublishPoint.BeforePublish);
                Assert(staleEditor.Save(ExplorerSection.Mapping, null) is not null);
                File.WriteAllBytes(WorkspaceFile(env.Target), foreign);
            };
            Assert(Thrown(() => target.Apply(step.Candidate, step.Original, expected, operation, default)) is RestorePlanChangedException);
            Assert(staleEditor.Save(ExplorerSection.Mapping, null) is not null &&
                File.ReadAllBytes(WorkspaceFile(env.Target)).SequenceEqual(foreign) && !Directory.EnumerateFiles(env.Target, "*.tmp").Any());
            target.WorkspaceCheckpoint = null;
            Assert(Thrown(() => target.Apply(step.Candidate, step.Original, expected, operation, default)) is RestorePlanChangedException);
        }
    }

    private static void WorkspaceFailure()
    {
        using var env = new Env();
        byte[] backup = SeedWorkspaceChange(env);
        var restore = env.Restore;
        var plan = env.Preview(backup, RestoreMode.Replace, planner: restore);
        WorkspaceTarget(env).WorkspaceCheckpoint = point =>
        {
            if (point == XmlWorkspacePublishPoint.BeforePublish) throw new IOException("fixture before workspace publication");
        };
        var result = new RestoreCoordinator(new RestoreGate(env.Gate), restore).Apply(plan, plan.ConfirmationHash);
        Assert(result.Outcome == RestoreOutcome.RolledBack && result.Failure?.Message == "fixture before workspace publication",
            result.Failure?.ToString() ?? result.Outcome.ToString());
        var archive = Path.Combine(env.Gate, $"completed-{result.OperationId:N}");
        var journal = RestoreJournal.Read(archive);
        Assert(journal.State == JournalState.RolledBack && CatalogTarget(env).ReadRevision() == journal.Steps[0].Original);
        for (int i = 0; i < journal.Steps.Length; i++)
            env.Targets[i].VerifyRecoveryCopy(RestoreJournal.CopyPath(archive, i), journal.Steps[i].Original);
        Assert(WorkspaceTarget(env).ReadRevision() == journal.Steps[1].Original &&
            !Directory.EnumerateFiles(env.Target, "*.tmp").Any());
    }

    private static void WorkspaceCrash()
    {
        foreach (var point in Enum.GetValues<XmlWorkspacePublishPoint>())
        {
            using var env = new Env();
            File.WriteAllBytes(Path.Combine(env.Root, "workspace-input.json"), SeedWorkspaceChange(env));
            KillCatalogProcess(env.Root, point.ToString(), "--xml-workspace-publish-kill", "workspace-publication-checkpoint");
            var journal = CheckWorkspaceEvidence(env, JournalState.Prepared);
            var step = journal.Steps[1];
            var staged = Directory.EnumerateFiles(env.Target, "workspace.json.*.tmp").ToArray();
            if (point == XmlWorkspacePublishPoint.BeforePublish)
                Assert(WorkspaceTarget(env).ReadRevision() == step.Original &&
                    XmlRestoreRevisions.Workspace(File.ReadAllBytes(staged.Single())) == step.Target);
            else
                Assert(WorkspaceTarget(env).ReadRevision() == step.Target && staged.Length == 0 &&
                    new ExplorerSettings(env.Target).Load().Section == ExplorerSection.Search);
        }
    }

    internal static void WorkspacePublishChild(string root, string stage)
    {
        var env = new Env(root);
        var point = Enum.Parse<XmlWorkspacePublishPoint>(stage);
        var restore = env.Restore;
        var plan = env.Preview(File.ReadAllBytes(Path.Combine(root, "workspace-input.json")), RestoreMode.Replace, planner: restore);
        WorkspaceTarget(env).WorkspaceCheckpoint = reached =>
        {
            if (reached != point) return;
            Console.WriteLine("workspace-publication-checkpoint");
            Console.Out.Flush();
            Thread.Sleep(Timeout.Infinite);
        };
        var result = new RestoreCoordinator(new RestoreGate(env.Gate), restore).Apply(plan, plan.ConfirmationHash);
        throw new InvalidOperationException("The child did not stop at workspace publication.", result.Failure);
    }

    private static byte[] SeedWorkspaceChange(Env env)
    {
        Seed(env.Source, workspaceSchema: 1);
        env.Install();
        Upgrade(env);
        new FeedCatalog(env.Source).SaveGroup(new(Id(1540), "New group"));
        WriteWorkspace(env.Source, ExplorerSection.Search, new(null, null));
        return env.Export();
    }

    private static RestoreJournal CheckWorkspaceEvidence(Env env, JournalState state)
    {
        var directory = Path.Combine(env.Gate, "pending");
        var journal = RestoreJournal.Read(directory);
        Assert(journal.State == state && RestoreJournal.ReadMarker(Path.Combine(env.Gate, "active")) == journal.OperationId);
        StepState[] phases = [StepState.Applied, StepState.ApplyIntent];
        Assert(journal.Steps.Select(step => step.State).SequenceEqual(phases) &&
            CatalogTarget(env).ReadRevision() == journal.Steps[0].Target,
            $"Unexpected live catalog or journal phases: {string.Join(", ", journal.Steps.Select(step => step.State))}");
        for (int i = 0; i < journal.Steps.Length; i++)
        {
            string copy = RestoreJournal.CopyPath(directory, i);
            Assert(journal.Steps[i].CopyHash is not null && File.Exists(copy));
            env.Targets[i].VerifyRecoveryCopy(copy, journal.Steps[i].Original);
        }
        return journal;
    }

    private static RestoreResult ApplyWorkspacePlan(Env env, RestorePlanner restore, RestorePlan plan)
    {
        Assert(plan.CanApply && plan.Steps.Select(step => step.TargetId).SequenceEqual([XmlIdentity.CatalogTarget, XmlIdentity.WorkspaceTarget]));
        var result = new RestoreCoordinator(new RestoreGate(env.Gate), restore).Apply(plan, plan.ConfirmationHash);
        Assert(result.Outcome == RestoreOutcome.Committed, result.Failure?.ToString() ?? result.Outcome.ToString());
        return result;
    }

    private static JournalStep JournalWorkspace(Env env, Guid? completed) => RestoreJournal.Read(Path.Combine(env.Gate,
        completed is Guid id ? $"completed-{id:N}" : "pending")).Steps.Single(step => step.TargetId == XmlIdentity.WorkspaceTarget);

    private static void WriteWorkspace(string module, ExplorerSection section, WorkLayout? layout, SearchPreferences? search = null)
    {
        Directory.CreateDirectory(module);
        File.WriteAllBytes(WorkspaceFile(module), ExplorerSettings.Encode(2, section, "ungrouped", search, layout));
    }
}
