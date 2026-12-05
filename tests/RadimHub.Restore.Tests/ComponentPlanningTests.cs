using System.Text.Json;
using RadimHub.Backup;
using RadimHub.Restore;

internal static class ComponentPlanningTests
{
    private const string Component = "XmlFeedExplorer";
    private const string CatalogId = "xmlfeedexplorer.catalog";
    private const string WorkspaceId = "xmlfeedexplorer.workspace";
    private static readonly Guid LocalId = new("11111111-1111-1111-1111-111111111111");
    private static readonly Guid IncomingId = new("22222222-2222-2222-2222-222222222222");
    private static readonly Guid PresetId = new("33333333-3333-3333-3333-333333333333");
    private static readonly JsonSerializerOptions Json = new() { PropertyNamingPolicy = JsonNamingPolicy.CamelCase };

    internal static (string Name, Func<string, Task> Run)[] Cases =>
    [
        ("Component snapshot projects linked targets and binds all reviewed inputs", SharedPlan),
        ("Changing either component target invalidates confirmation, including an unchanged target", StaleComponent),
        ("Malformed or stale component projections are rejected", InvalidComponent),
        ("Component targets apply catalog before workspace and roll back in reverse", ComponentRollback),
        ("Preview sections reach the preview of their target in order and malformed sections are rejected", PreviewSections)
    ];

    private static async Task SharedPlan(string root)
    {
        var fixture = new Fixture(root);
        await fixture.Export();
        var catalogChoice = new RestoreResolution(new(CatalogId, IncomingId, RestoreConflictKind.Identity), RestoreChoice.KeepLocal);
        var workspaceChoice = new RestoreResolution(new(WorkspaceId, PresetId, RestoreConflictKind.Name), RestoreChoice.UseIncoming);
        var firstRule = new PathRule(new(@"C:\One"), new(@"D:\One"));
        var secondRule = new PathRule(new(@"C:\Two"), new(@"D:\Two"));
        string[] before = fixture.Files();
        var plan = fixture.Preview([Component, "Other"], [catalogChoice, workspaceChoice], [firstRule, secondRule]);
        Check(plan.CanApply && fixture.Calls == 1 && fixture.Other.Reads == 1);
        Check(fixture.Catalog.Reads == 0 && fixture.Workspace.Reads == 0);
        Check(plan.Preview.Select(target => target.TargetId).SequenceEqual(["other.data", CatalogId, WorkspaceId]));
        var catalog = Decode(plan.Steps[1].Preview.Candidate).Single();
        var workspace = Decode(plan.Steps[2].Preview.Candidate).Single();
        Check(catalog.Id == LocalId && workspace.References.SequenceEqual([catalog.Id]));
        var repeated = fixture.Preview(["Other", "xmlfeedexplorer"], [workspaceChoice, catalogChoice], [secondRule, firstRule]);
        Check(repeated.ConfirmationHash == plan.ConfirmationHash);
        Check(fixture.Preview([Component, "Other"], [catalogChoice], [firstRule, secondRule]).ConfirmationHash != plan.ConfirmationHash);
        Check(fixture.Preview([Component, "Other"], [catalogChoice, workspaceChoice], [firstRule]).ConfirmationHash != plan.ConfirmationHash);
        foreach (string targetId in new[] { CatalogId, WorkspaceId })
        {
            fixture.Project = result => result with
            {
                Targets = [.. result.Targets.Select(target => target.TargetId == targetId
                    ? target with { Candidate = [.. target.Candidate, (byte)' '] } : target)]
            };
            Check(fixture.Preview([Component, "Other"], [catalogChoice, workspaceChoice], [firstRule, secondRule])
                .ConfirmationHash != plan.ConfirmationHash);
        }
        fixture.Project = result => result with { IdentityMap = [1, 2, 3] };
        Check(fixture.Preview([Component, "Other"], [catalogChoice, workspaceChoice], [firstRule, secondRule])
            .ConfirmationHash != plan.ConfirmationHash);

        fixture.Project = result => result with { Targets = [.. result.Targets.Reverse()] };
        Check(fixture.Preview([Component, "Other"], [catalogChoice, workspaceChoice], [firstRule, secondRule])
            .ConfirmationHash == plan.ConfirmationHash);
        var standalone = new RestorePlanner(fixture.Backups, [fixture.Other]);
        int calls = fixture.Calls;
        Check(fixture.Preview(["Other"]).ConfirmationHash ==
            standalone.Preview(fixture.BackupBytes(), ["Other"], RestoreMode.Merge).ConfirmationHash);
        Check(fixture.Calls == calls);
        Check(before.SequenceEqual(fixture.Files()) && !Directory.EnumerateFileSystemEntries(fixture.Gate.Root).Any());
    }

    private static async Task StaleComponent(string root)
    {
        foreach (bool changeWorkspace in new[] { false, true })
        {
            var fixture = new Fixture(Directory.CreateDirectory(Path.Combine(root, changeWorkspace ? "workspace" : "catalog")).FullName);
            await fixture.Export();
            fixture.KeepWorkspace = true;
            var plan = fixture.Preview();
            Check(plan.Steps[1].Preview.Candidate.AsSpan().SequenceEqual(File.ReadAllBytes(fixture.Workspace.FilePath)));
            fixture.ChangeStore(changeWorkspace);
            string[] changed = fixture.Files();
            Throws<RestorePlanChangedException>(() => fixture.Coordinator.Apply(plan, plan.ConfirmationHash));
            Check(!Directory.Exists(fixture.Gate.Pending) && !File.Exists(fixture.Gate.Active) && changed.SequenceEqual(fixture.Files()));

            var updated = fixture.Preview();
            int targetIndex = changeWorkspace ? 1 : 0;
            Check(plan.Steps[targetIndex].Preview.Original != updated.Steps[targetIndex].Preview.Original);
            Check(plan.ConfirmationHash != updated.ConfirmationHash);
        }
    }

    private static async Task InvalidComponent(string root)
    {
        var fixture = new Fixture(root);
        await fixture.Export();
        string[] before = fixture.Files();
        Func<ComponentRestorePlan, ComponentRestorePlan>[] invalid =
        [
            plan => plan with { Targets = default },
            plan => plan with { Targets = [plan.Targets[0]] },
            plan => plan with { Targets = [plan.Targets[0], plan.Targets[0]] },
            plan => plan with { Targets = [plan.Targets[0], plan.Targets[1] with { TargetId = fixture.Other.TargetId }] },
            plan => plan with { Targets = [plan.Targets[0] with { Candidate = default }, plan.Targets[1]] },
            plan => plan with { Targets = [plan.Targets[0] with { Original = new(true, new string('a', 257)) }, plan.Targets[1]] },
            plan => plan with
            {
                Targets = [plan.Targets[0] with
                {
                    Conflicts = [new(new(plan.Targets[1].TargetId, PresetId, RestoreConflictKind.Name), "Wrong target")]
                }, plan.Targets[1]]
            }
        ];
        foreach (var transform in invalid)
        {
            fixture.Project = transform;
            Throws<InvalidDataException>(() => fixture.Preview());
        }
        fixture.Project = plan => plan with { Targets = [plan.Targets[0] with { Original = RestoreRevision.Missing }, plan.Targets[1]] };
        Throws<RestorePlanChangedException>(() => fixture.Preview());
        Check(before.SequenceEqual(fixture.Files()) && !Directory.EnumerateFileSystemEntries(fixture.Gate.Root).Any());

        fixture.Project = plan =>
        {
            fixture.ChangeStore(workspace: true);
            return plan;
        };
        Throws<RestorePlanChangedException>(() => fixture.Preview());
    }

    private static async Task ComponentRollback(string root)
    {
        var fixture = new Fixture(root);
        await fixture.Export();
        var plan = fixture.Preview();
        var catalogOriginal = fixture.Catalog.ReadRevision();
        var workspaceOriginal = fixture.Workspace.ReadRevision();
        var order = new List<(RestorePoint Point, string Target)>();
        fixture.Coordinator.Checkpoint = (point, index) =>
        {
            if (point is RestorePoint.BeforeApply or RestorePoint.BeforeUndo)
                order.Add((point, plan.Preview[index].TargetId));
            if (point == RestorePoint.AfterApply && plan.Preview[index].TargetId == WorkspaceId)
                throw new IOException("Synthetic failure after workspace publication.");
        };
        Check(fixture.Coordinator.Apply(plan, plan.ConfirmationHash).Outcome == RestoreOutcome.RolledBack);
        Check(order.SequenceEqual([(RestorePoint.BeforeApply, CatalogId), (RestorePoint.BeforeApply, WorkspaceId),
            (RestorePoint.BeforeUndo, WorkspaceId), (RestorePoint.BeforeUndo, CatalogId)]));
        Check(fixture.Catalog.ReadRevision() == catalogOriginal && fixture.Workspace.ReadRevision() == workspaceOriginal);
    }

    private static async Task PreviewSections(string root)
    {
        var fixture = new Fixture(root);
        await fixture.Export();
        var plain = fixture.Preview();
        Check(plain.Preview.All(target => target.Sections is null));
        RestorePreviewSection first = new("Podmínky", ["první", "druhá"]), second = new("Odstranění", ["položka"]);
        fixture.Project = plan => plan with
        {
            Targets = [.. plan.Targets.Select(target => target.TargetId == CatalogId ? target with { Sections = [first, second] }
                : target with { Sections = [] })]
        };
        var described = fixture.Preview();
        var catalog = described.Preview.Single(target => target.TargetId == CatalogId);
        Check(catalog.Sections is { Count: 2 } sections && sections[0] == first && sections[1] == second &&
            sections[0].Lines.SequenceEqual(["první", "druhá"]));
        Check(described.Preview.Single(target => target.TargetId == WorkspaceId).Sections is null);
        // Sections describe the candidate the confirmation binds; they add nothing of their own to it.
        Check(described.ConfirmationHash == plain.ConfirmationHash);

        RestorePreviewSection[][] invalid =
        [
            [null!], [new("", ["řádek"])], [new(" ", ["řádek"])], [new("Titulek", null!)], [new("Titulek", ["řádek", ""])],
            [new("Titulek", [" "])]
        ];
        foreach (var malformed in invalid)
        {
            fixture.Project = plan => plan with
            {
                Targets = [.. plan.Targets.Select(target => target.TargetId == WorkspaceId ? target with { Sections = [.. malformed] } : target)]
            };
            Throws<InvalidDataException>(() => fixture.Preview());
        }
    }

    private sealed class Fixture : IComponentRestorePlanner
    {
        private readonly object _snapshotLock = new();
        private readonly string _root;
        private readonly string _backupPath;

        public Fixture(string root)
        {
            _root = root;
            _backupPath = Path.Combine(root, "backup.json");
            Gate = new(Path.Combine(root, "recovery"));
            Catalog = new(Component, CatalogId, Path.Combine(root, "catalog.db")) { UseWal = false };
            Workspace = new(Component, WorkspaceId, Path.Combine(root, "workspace.json"));
            Other = new("Other", "other.data", Path.Combine(root, "other.json"));
            Catalog.Seed(Item(LocalId, "local feed"));
            Workspace.Seed(Item(PresetId, "local preset", LocalId));
            Backups = new(new([
                BackupAdapter.Create<Payload>(Component, 1, _ => ValueTask.FromResult(
                    new Payload([Item(IncomingId, "incoming feed"), Item(PresetId, "incoming preset", IncomingId)]))),
                BackupAdapter.Create<Payload>("Other", 1, _ => ValueTask.FromResult(new Payload([Item(PresetId, "other")])))
            ]));
            Planner = new(Backups, [Workspace, Other, Catalog], [this]);
            Coordinator = new(Gate, Planner);
        }

        public string ComponentId => Component;
        public SqliteTarget Catalog { get; }
        public FileTarget Workspace { get; }
        public FileTarget Other { get; }
        public BackupEngine Backups { get; }
        public RestorePlanner Planner { get; }
        public RestoreCoordinator Coordinator { get; }
        public RestoreGate Gate { get; }
        public int Calls { get; private set; }
        public bool KeepWorkspace { get; set; }
        public Func<ComponentRestorePlan, ComponentRestorePlan> Project { get; set; } = plan => plan;

        public async Task Export() => await Backups.ExportManualAsync(_backupPath);
        public byte[] BackupBytes() => File.ReadAllBytes(_backupPath);
        public string[] Files() => Directory.EnumerateFiles(_root)
            .Order(StringComparer.Ordinal).Select(file => Path.GetFileName(file) + Integrity.HashFile(file)).ToArray();

        public RestorePlan Preview(string[]? components = null, RestoreResolution[]? choices = null, PathRule[]? rules = null) =>
            Planner.Preview(BackupBytes(), components ?? [Component], RestoreMode.Merge, choices, rules);

        public void ChangeStore(bool workspace)
        {
            lock (_snapshotLock)
            {
                if (workspace) Workspace.Seed(Item(PresetId, "edited preset", LocalId));
                else Catalog.Apply(Encode(Catalog.ReadItems()), Catalog.ReadRevision(), Guid.NewGuid());
            }
        }

        public ComponentRestorePlan Plan(BackupComponent input, RestoreMode mode, IReadOnlyList<RestoreResolution> resolutions,
            PathRemapper paths)
        {
            Calls++;
            (RestoreRevision Revision, RestoreItem[] Items) catalog, workspace;
            lock (_snapshotLock)
            {
                catalog = Catalog.ReadSnapshot();
                workspace = Workspace.ReadSnapshot();
            }
            var incoming = input.Payload.Deserialize<Payload>(Json)!.Items;
            var feed = incoming.Single(item => item.Id == IncomingId) with { Id = catalog.Items.Single().Id };
            var preset = incoming.Single(item => item.Id == PresetId) with { References = [feed.Id] };
            return Project(new(
            [
                new(WorkspaceId, workspace.Revision, [.. Encode(KeepWorkspace ? workspace.Items : [preset])], [], []),
                new(CatalogId, catalog.Revision, [.. Encode([feed])], [], [])
            ], [.. feed.Id.ToByteArray()]));
        }
    }

    private static RestoreItem Item(Guid id, string name, params Guid[] references) =>
        new(id, name, "synthetic", null, references);

    private static byte[] Encode(RestoreItem[] items) => JsonSerializer.SerializeToUtf8Bytes(items, Json);
    private static RestoreItem[] Decode(byte[] candidate) => JsonSerializer.Deserialize<RestoreItem[]>(candidate, Json)!;

    private static void Check(bool success, [System.Runtime.CompilerServices.CallerArgumentExpression(nameof(success))] string? expression = null)
    {
        if (!success) throw new InvalidOperationException("Assertion failed: " + expression);
    }

    private static void Throws<T>(Action action) where T : Exception
    {
        try { action(); }
        catch (T) { return; }
        throw new InvalidOperationException($"Expected {typeof(T).Name}.");
    }
}
