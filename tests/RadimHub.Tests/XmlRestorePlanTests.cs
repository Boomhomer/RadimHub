using System.Collections.Immutable;
using System.Security.Cryptography;
using System.Text.Json;
using System.Text.Json.Nodes;
using Microsoft.Data.Sqlite;
using RadimHub.Backup;
using RadimHub.Core;
using RadimHub.Modules.XmlFeedExplorer;
using RadimHub.Restore;
using RadimHub.Shell;
using RadimHub.XmlFeeds;
using RadimHub.XmlProcessing;
using static XmlRestoreFixture;
using FeedCatalog = RadimHub.XmlFeeds.FeedCatalog;

/// <summary>
/// SPB-07D.3.6: the component plan of XML Feed Explorer from a portable backup envelope to a confirmed component plan, over
/// real v14 catalogs and workspace 1/2 files in isolated folders. Planning only reads; nothing is applied.
/// </summary>
internal static partial class XmlRestorePlanTests
{
    private const string ComponentId = BackupComponentIds.XmlFeedExplorer;
    private const string RecordPath = "/Element:0:4:root/Element:0:4:item";
    private static readonly Guid FeedGroupId = Id(601), SchemaGroupId = Id(602), FieldId = Id(603), FeedId = Id(604),
        FileSource = Id(605), FolderSource = Id(606), LocalFieldId = Id(607);

    internal static void Register(Action<string, Action> run)
    {
        run("SPB-07D.3.6 merge and replace plan into missing stores without creating them", MissingStores);
        run("SPB-07D.3.6 an equal v14 catalog with workspace 1 or 2 plans no change and planning is deterministic", ExistingStores);
        run("SPB-07D.3.6 copies remap the whole reference graph, decisions are bound and a repeated import adds nothing", Remapping);
        run("SPB-07D.3.6 typed paths keep protected roots, individual precedence, result collisions and local permissions", Paths);
        run("SPB-07D.3.6 history blocks removal and a changed configuration plans generation protection", History);
        run("SPB-07D.3.6 a change of either store or of relevant local state invalidates the confirmation", Stale);
        run("SPB-07D.3.6 every safety condition is part of the bound candidate", Binding);
        run("SPB-07D.3.6 final validation proves the invariants, names exceeded limits and orders conflicts", Final);
        run("SPB-07D.4.2 a v15 catalog keeps export and planning and its stamp names schema, marker and content", MarkerRevision);
        run("SPB-07D.4.2 a write of identical content invalidates the preview and the expected revision follows the contract", MarkerContract);
        RegisterRecoveryCopies(run);
    }

    private static void Assert(bool condition, string message = "XML restore plan assertion failed")
    {
        if (!condition) throw new InvalidOperationException(message);
    }

    private static string Failure(Action action)
    {
        try { action(); }
        catch (Exception error) when (error is InvalidOperationException or InvalidDataException or NotSupportedException) { return error.Message; }
        throw new InvalidOperationException("The operation was expected to fail.");
    }

    private static string Describe(IEnumerable<RestoreConflict> conflicts) =>
        string.Join("; ", conflicts.Select(c => $"{c.Key} {c.Description}"));

    private static JsonObject Document(ComponentRestorePlan plan, string target) =>
        XmlRestorePlanDocument.Read(plan.Targets.Single(projection => projection.TargetId == target).Candidate.AsSpan());

    private static ConflictKey CatalogKey(XmlItemKind kind, Guid id, RestoreConflictKind conflict, Guid? related = null) =>
        new(XmlIdentity.CatalogTarget, new XmlIdentity(kind, id).ConflictId, conflict, related);

    private static readonly ConflictKey WorkspaceIdentity = new(XmlIdentity.WorkspaceTarget, XmlIdentity.Workspace.ConflictId,
        RestoreConflictKind.Identity);

    /// <summary>An isolated RadimHub root with the local XML store, an exporting store and a backup file.</summary>
    private sealed class Env : IDisposable
    {
        // A child process of D4.3 reuses the root its parent prepared.
        internal Env(string? root = null)
        {
            if (root is null)
            {
                var parent = Path.GetFullPath("artifacts/spb-07d3/tests");
                Directory.CreateDirectory(parent);
                root = Path.Combine(parent, Guid.NewGuid().ToString("N"));
                Directory.CreateDirectory(root);
            }
            Root = root;
            (Planner, Targets) = XmlFeedExplorerRestore.Create(Target, ProtectedRoots);
        }

        internal string Root { get; }
        internal string Hub => Path.Combine(Root, "hub");
        internal string Target => Path.Combine(Hub, "Modules", "XmlFeedExplorer");
        internal string Source => Path.Combine(Root, "export", "xml");
        internal string Gate => Path.Combine(Root, "recovery");
        internal string[] ProtectedRoots => HubComponents.ProtectedRoots(new HubPaths(Hub), Path.Combine(Root, "rozcestnik", "links.json"));
        internal XmlRestorePlanner Planner { get; private set; }
        internal IRestoreTarget[] Targets { get; private set; }
        internal BackupEngine Engine { get; } = new(new([XmlFeedExplorerBackup.Create(Path.Combine(Path.GetTempPath(), "unused"))]));
        internal RestorePlanner Restore => new(Engine, Targets, [Planner]);

        internal byte[] Export(string? module = null)
        {
            module ??= Source;
            var fingerprint = XmlFeedExplorerBackup.Review(module).Fingerprint;
            string path = Path.Combine(Root, $"backup-{Guid.NewGuid():N}.json");
            new BackupEngine(new([XmlFeedExplorerBackup.Create(module, fingerprint)])).ExportManualAsync(path).GetAwaiter().GetResult();
            return File.ReadAllBytes(path);
        }

        internal BackupComponent Component(byte[] backup) => Engine.Validate(backup).Components.Single();

        internal XmlRestoreComposition Compose(byte[] backup, RestoreMode mode, IEnumerable<RestoreResolution>? decisions = null,
            IEnumerable<PathRule>? rules = null) =>
            Planner.Compose(Component(backup), mode, [.. decisions ?? []], new PathRemapper(rules ?? []));

        internal RestorePlan Preview(byte[] backup, RestoreMode mode, IEnumerable<RestoreResolution>? decisions = null,
            IEnumerable<PathRule>? rules = null, RestorePlanner? planner = null) =>
            (planner ?? Restore).Preview(backup, [ComponentId], mode, decisions, rules);

        // Every file of a module, byte for byte; SQLite may update the shared-memory index of a WAL reader.
        internal string[] Files(string module) => !Directory.Exists(module) ? [] :
        [
            .. Directory.GetFiles(module, "*", SearchOption.AllDirectories).Order(StringComparer.Ordinal)
                .Select(path => path.EndsWith("-shm", StringComparison.Ordinal) ? path
                    : path + ":" + Hash(path))
        ];

        // Shared like SQLite opens its files, so a live catalog with an open connection can be read.
        private static string Hash(string path)
        {
            using var file = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
            return Convert.ToHexString(SHA256.HashData(file));
        }

        // The exporting module becomes the local store: an equal configuration on another computer.
        internal void Install()
        {
            SqliteConnection.ClearAllPools();
            foreach (string file in Directory.GetFiles(Source, "*", SearchOption.AllDirectories))
            {
                string target = Path.Combine(Target, Path.GetRelativePath(Source, file));
                Directory.CreateDirectory(Path.GetDirectoryName(target)!);
                File.Copy(file, target, overwrite: true);
            }
        }

        public void Dispose()
        {
            SqliteConnection.ClearAllPools();
            Directory.Delete(Root, recursive: true);
        }
    }

    private static string CatalogFile(string module) => Path.Combine(module, "library", "feed.db");

    private static SqliteConnection Open(string module)
    {
        var connection = new SqliteConnection(new SqliteConnectionStringBuilder
        { DataSource = CatalogFile(module), Pooling = false, ForeignKeys = true }.ToString());
        connection.Open();
        return connection;
    }

    private static void Sql(SqliteConnection connection, string sql, params object?[] values)
    {
        using var command = connection.CreateCommand();
        command.CommandText = sql;
        for (int index = 0; index < values.Length; index++) command.Parameters.AddWithValue($"$p{index}", values[index] ?? DBNull.Value);
        command.ExecuteNonQuery();
    }

    private sealed record Seeded(RadimHub.XmlFeeds.Feed Feed, MappingRevision Revision, SemanticField Field);

    // A real v14 catalog: a feed group, a semantic field, a feed with a file and a folder source, an author revision binding the
    // field and a local field, and a semantic policy of that revision. Then a workspace 2 referring to them.
    private static Seeded Seed(string module, string folder = @"C:\Synthetic", int workspaceSchema = 2, bool workspace = true)
    {
        var catalog = new FeedCatalog(module);
        catalog.SaveGroup(new(FeedGroupId, "Dodavatelé"));
        catalog.SaveSemanticGroup(new(SchemaGroupId, "Základ", 0));
        var field = catalog.SaveSemanticField(Field(FieldId, "nazev") with { Group = SchemaGroupId });
        var feed = new RadimHub.XmlFeeds.Feed(FeedId, "Syntetický feed",
        [
            new(FileSource, SourceKind.File, folder + @"\feed.xml"),
            new(FolderSource, SourceKind.Folder, folder + @"\inbox", Pattern: "*.xml")
        ], [FeedGroupId]);
        catalog.SaveFeed(feed);
        var revision = catalog.CreateDraft(feed.Id, new MappingPlan(RecordPath, new(),
            [new MappingField(field.Id, "Název", "name", "name", Policy: Multiplicity.First), new MappingField(LocalFieldId, "Lokální", "value")]));
        catalog.SaveUpdatePolicy(feed.Id, new(new(IndexMode.Semantic, RecordPath, RevisionId: revision.RevisionId)));
        if (workspace) SaveWorkspace(module, workspaceSchema, feed.Id, field.Id);
        SqliteConnection.ClearAllPools();
        return new(feed, revision, field);
    }

    private static void SaveWorkspace(string module, int schema, Guid feed, Guid field, string? label = "zastaralý název")
    {
        var search = new SearchPreferences(MatchMode.Exact, false, [feed], [], field, [], false, 50);
        object document = schema == 1
            ? new { schemaVersion = 1, section = "Overview", group = FeedGroupId.ToString(), search }
            : new
            {
                schemaVersion = 2, section = "Library", group = FeedGroupId.ToString(), search,
                layout = new WorkLayout(null, null, LibraryFeed: feed, WorkingFeed: new(feed, label!))
            };
        Directory.CreateDirectory(module);
        File.WriteAllBytes(Path.Combine(module, "workspace.json"), JsonSerializer.SerializeToUtf8Bytes(document));
    }

    private static void MissingStores()
    {
        using var env = new Env();
        Seed(env.Source);
        var backup = env.Export();
        foreach (var mode in new[] { RestoreMode.Merge, RestoreMode.Replace })
        {
            var plan = env.Preview(backup, mode);
            var composition = env.Compose(backup, mode);
            Assert(!Directory.Exists(env.Target) && !Directory.Exists(env.Hub), "Planning created a store.");
            Assert(plan.CanApply && composition.Conflicts.IsEmpty, Describe(composition.Conflicts));
            Assert(composition.Plan.Targets.All(target => target.Original == RestoreRevision.Missing));
            var catalog = Document(composition.Plan, XmlIdentity.CatalogTarget);
            var workspace = Document(composition.Plan, XmlIdentity.WorkspaceTarget);
            Assert(catalog["blocked"]!.GetValue<bool>() == false && catalog["mode"]!.GetValue<string>() == mode.ToString());
            // Both modes plan the new stores with every local condition; creating them is the application's step (D4).
            var candidate = composition.Catalog!.Candidate!;
            Assert(candidate.Feeds.Single().Id == FeedId && catalog["catalog"]!["state"]!.GetValue<string>() == "present");
            Assert(composition.Catalog.Changes.All(change => change.Kind == RestoreChangeKind.Added));
            var requirements = composition.Catalog.Requirements.Select(requirement => (requirement.Kind, requirement.Item.Kind)).ToHashSet();
            Assert(requirements.Contains((XmlLocalRequirementKind.SourceCompletion, XmlItemKind.Source)) &&
                requirements.Contains((XmlLocalRequirementKind.RevisionConfirmation, XmlItemKind.Revision)) &&
                requirements.Contains((XmlLocalRequirementKind.PolicyActivation, XmlItemKind.Policy)));
            Assert(catalog["requirements"]!.AsArray().Count == composition.Catalog.Requirements.Length);
            Assert(composition.Workspace!.Candidate is { Layout.LibraryFeed: var library } && library == FeedId &&
                workspace["workspace"]!["state"]!.GetValue<string>() == "present" &&
                composition.Workspace.Changes.All(change => change.Kind == RestoreChangeKind.Added));
            Assert(env.Preview(backup, mode).ConfirmationHash == plan.ConfirmationHash);
        }
        Assert(env.Preview(backup, RestoreMode.Merge).ConfirmationHash != env.Preview(backup, RestoreMode.Replace).ConfirmationHash);
    }

    private static void ExistingStores()
    {
        foreach (int schema in new[] { 1, 2 })
        {
            using var env = new Env();
            var seeded = Seed(env.Source);
            var backup = env.Export();
            env.Install();
            SaveWorkspace(env.Target, schema, seeded.Feed.Id, seeded.Field.Id);
            string[] before = env.Files(env.Target);
            foreach (var mode in new[] { RestoreMode.Merge, RestoreMode.Replace })
            {
                var decisions = schema == 1 ? new[] { new RestoreResolution(WorkspaceIdentity, RestoreChoice.UseIncoming) } : [];
                var composition = env.Compose(backup, mode, decisions);
                Assert(composition.Conflicts.IsEmpty, Describe(composition.Conflicts));
                var catalog = composition.Catalog!;
                Assert(catalog.Changes.All(change => change.Kind == RestoreChangeKind.Preserved) && catalog.Requirements.IsEmpty &&
                    catalog.Removals.IsEmpty && catalog.Protections.IsEmpty && catalog.SourceOrders.IsEmpty, "An equal catalog changed.");
                var revisions = composition.Plan.Targets.Select(target => target.Original).ToArray();
                Assert(revisions[0].Exists && revisions[0].Stamp.StartsWith("xml-catalog-v14:", StringComparison.Ordinal) &&
                    revisions[1].Exists && revisions[1].Stamp.StartsWith("xml-workspace:", StringComparison.Ordinal));
                Assert(revisions[0] == env.Targets[0].ReadRevision() && revisions[1] == env.Targets[1].ReadRevision());
                var workspace = composition.Workspace!;
                if (schema == 2) Assert(workspace.Changes.All(change => change.Kind == RestoreChangeKind.Preserved), "An equal workspace changed.");
                else Assert(workspace.Candidate!.SchemaVersion == 2 && workspace.Candidate.Layout!.LibraryFeed == FeedId);
                // The working feed is named from the result catalog, never from the stored label.
                var working = Document(composition.Plan, XmlIdentity.WorkspaceTarget)["workingFeed"];
                Assert(working!["name"]!.GetValue<string>() == "Syntetický feed" && working["id"]!.GetValue<string>() == FeedId.ToString("D"));

                var plan = env.Preview(backup, mode, decisions);
                Assert(plan.CanApply && env.Preview(backup, mode, decisions).ConfirmationHash == plan.ConfirmationHash);
                var again = env.Compose(backup, mode, decisions);
                Assert(again.Plan.Targets.Zip(composition.Plan.Targets).All(pair => pair.First.Candidate.SequenceEqual(pair.Second.Candidate)) &&
                    again.Plan.IdentityMap.SequenceEqual(composition.Plan.IdentityMap), "Planning is not deterministic.");
            }
            Assert(before.SequenceEqual(env.Files(env.Target)), "Planning changed the local store.");
        }
    }

    // Resolves every conflict the same way until the plan has none.
    private static (XmlRestoreComposition Composition, List<RestoreResolution> Decisions) Resolve(Env env, byte[] backup, RestoreMode mode,
        Func<RestoreConflict, RestoreResolution?> choose, IEnumerable<PathRule>? rules = null)
    {
        var decisions = new List<RestoreResolution>();
        for (int round = 0; round < 12; round++)
        {
            var composition = env.Compose(backup, mode, decisions, rules);
            if (composition.Conflicts.IsEmpty) return (composition, decisions);
            var next = composition.Conflicts.Select(choose).OfType<RestoreResolution>()
                .Where(choice => decisions.All(decision => decision.Key != choice.Key)).ToArray();
            Assert(next.Length > 0, Describe(composition.Conflicts));
            decisions.AddRange(next);
        }
        throw new InvalidOperationException("The conflicts did not converge.");
    }

    private static void Remapping()
    {
        using var env = new Env();
        var seeded = Seed(env.Source);
        var backup = env.Export();
        env.Install();
        // The local feed was renamed: the incoming feed is another configuration under the same IDs.
        var local = new FeedCatalog(env.Target);
        local.SaveFeed(seeded.Feed with { Name = "Místní varianta" });
        SqliteConnection.ClearAllPools();

        var first = env.Compose(backup, RestoreMode.Merge);
        Assert(first.Conflicts.Any(conflict => conflict.Key == CatalogKey(XmlItemKind.Feed, FeedId, RestoreConflictKind.Identity)),
            Describe(first.Conflicts));
        int next = 700;
        var copies = new Dictionary<Guid, Guid>();
        RestoreResolution? Copy(RestoreConflict conflict)
        {
            if (conflict.Key == WorkspaceIdentity) return new(conflict.Key, RestoreChoice.UseIncoming);
            if (conflict.Key.Kind != RestoreConflictKind.Identity) return null;
            if (!copies.TryGetValue(conflict.Key.ItemId, out var id)) copies[conflict.Key.ItemId] = id = Id(next++);
            return new(conflict.Key, RestoreChoice.CopyIncoming, Id: id);
        }
        var (composition, decisions) = Resolve(env, backup, RestoreMode.Merge, Copy);
        Guid copy = copies[new XmlIdentity(XmlItemKind.Feed, FeedId).ConflictId];
        var candidate = composition.Catalog!.Candidate!;
        var copied = candidate.Feeds.Single(feed => feed.Id == copy);
        // The whole graph follows the copy: sources, profile, revision, policy and the workspace preferences.
        Assert(candidate.Feeds.Single(feed => feed.Id == FeedId).Name == "Místní varianta" && copied.Name == "Syntetický feed");
        Assert(copied.Sources.All(source => source.Id != FileSource && source.Id != FolderSource) && copied.Groups.SequenceEqual([FeedGroupId]));
        var profile = candidate.MappingProfiles.Single(item => item.Feed == copy);
        var revision = profile.Revisions.Single();
        Assert(profile.Id != seeded.Revision.ProfileId && revision.Id != seeded.Revision.RevisionId);
        var policy = candidate.UpdatePolicies.Single(entry => entry.Feed == copy);
        Assert(policy.Policy.Definition.RevisionId == revision.Id);
        var workspace = composition.Workspace!.Candidate!;
        Assert(workspace.Layout!.LibraryFeed == copy && workspace.Layout.WorkingFeed == copy && workspace.Search!.Feeds.SequenceEqual([copy]));
        Assert(Document(composition.Plan, XmlIdentity.WorkspaceTarget)["workingFeed"]!["name"]!.GetValue<string>() == "Syntetický feed");
        Assert(composition.Catalog.Requirements.Contains(new(XmlLocalRequirementKind.RevisionConfirmation, new(XmlItemKind.Revision, revision.Id))) &&
            composition.Catalog.Requirements.Contains(new(XmlLocalRequirementKind.PolicyActivation, XmlIdentity.Policy(copy))));

        // The decisions are bound: another copy ID is another plan.
        var plan = env.Preview(backup, RestoreMode.Merge, decisions);
        Assert(plan.CanApply);
        var other = decisions.Select(decision => decision.Id == copy ? decision with { Id = Id(799) } : decision).ToArray();
        Assert(env.Preview(backup, RestoreMode.Merge, other).ConfirmationHash != plan.ConfirmationHash);
        Assert(env.Preview(backup, RestoreMode.Merge, [.. Enumerable.Reverse(decisions)]).ConfirmationHash == plan.ConfirmationHash);

        // A repeated import of the same backup with the same decisions over the planned result adds nothing.
        var result = new XmlRestoreSnapshot(new(new(XmlBackupState.present, candidate), new(XmlBackupState.present, workspace)),
            XmlHistoryDependencies.None, new(true, "result"), new(true, "result"));
        var repeated = XmlRestoreComposer.Compose(result, XmlBackupValidation.Parse(env.Component(backup).Payload), RestoreMode.Merge,
            [.. decisions], new PathRemapper([]), env.Planner.ProtectedRoots);
        Assert(repeated.Conflicts.IsEmpty, Describe(repeated.Conflicts));
        Assert(repeated.Catalog!.Changes.All(change => change.Kind == RestoreChangeKind.Preserved) && repeated.Catalog.Requirements.IsEmpty &&
            repeated.Workspace!.Changes.All(change => change.Kind == RestoreChangeKind.Preserved), "A repeated import changed the result.");
    }

    private static void Paths()
    {
        using var env = new Env();
        var seeded = Seed(env.Source);
        var backup = env.Export();
        var rule = new PathRule(new(@"C:\Synthetic"), new(@"D:\Data"));

        // Rules remap typed paths before the analysis; the change list is part of the candidate and the rules of the confirmation.
        var remapped = env.Compose(backup, RestoreMode.Replace, rules: [rule]);
        Assert(remapped.Conflicts.IsEmpty, Describe(remapped.Conflicts));
        var sources = remapped.Catalog!.Candidate!.Feeds.Single().Sources;
        Assert(sources.Select(source => source.Location).SequenceEqual([@"D:\Data\feed.xml", @"D:\Data\inbox"]));
        var paths = Document(remapped.Plan, XmlIdentity.CatalogTarget)["paths"]!.AsArray();
        Assert(paths.Count == 2 && paths.All(change => change!["individual"]!.GetValue<bool>() == false));
        var plain = env.Preview(backup, RestoreMode.Replace);
        var ruled = env.Preview(backup, RestoreMode.Replace, rules: [rule]);
        Assert(plain.ConfirmationHash != ruled.ConfirmationHash);

        // An individual path takes precedence over the rule and is checked again.
        var key = CatalogKey(XmlItemKind.Source, FileSource, RestoreConflictKind.Path);
        var individual = env.Compose(backup, RestoreMode.Replace, [new(key, RestoreChoice.RemapItemPath, Path: new(@"E:\Jinde\feed.xml"))], [rule]);
        Assert(individual.Catalog!.Candidate!.Feeds.Single().Sources[0].Location == @"E:\Jinde\feed.xml" &&
            individual.Paths.Changes.Single(change => change.Source.Id == FileSource).Individual);
        Assert(env.Preview(backup, RestoreMode.Replace, [new(key, RestoreChoice.RemapItemPath, Path: new(@"E:\Jinde\feed.xml"))], [rule])
            .ConfirmationHash != ruled.ConfirmationHash);

        // Every root of RadimHub is protected: the hub root with every module and the Rozcestník store outside it.
        Assert(env.ProtectedRoots.Contains(env.Hub) && env.ProtectedRoots.Contains(Path.Combine(env.Root, "rozcestnik")));
        foreach (string root in env.ProtectedRoots.Append(env.Target))
        {
            var inside = env.Compose(backup, RestoreMode.Replace, rules: [new(new(@"C:\Synthetic"), new(Path.Combine(root, "data")))]);
            Assert(inside.Conflicts.Select(conflict => conflict.Key).ToHashSet().SetEquals(
                [key, CatalogKey(XmlItemKind.Source, FolderSource, RestoreConflictKind.Path)]), Describe(inside.Conflicts));
            Assert(!env.Preview(backup, RestoreMode.Replace, rules: [new(new(@"C:\Synthetic"), new(Path.Combine(root, "data")))]).CanApply);
            var escaped = env.Compose(backup, RestoreMode.Replace,
                [new(key, RestoreChoice.RemapItemPath, Path: new(@"E:\Jinde\feed.xml")),
                 new(CatalogKey(XmlItemKind.Source, FolderSource, RestoreConflictKind.Path), RestoreChoice.RemapItemPath, Path: new(@"E:\Jinde\inbox"))],
                [new(new(@"C:\Synthetic"), new(Path.Combine(root, "data")))]);
            Assert(escaped.Conflicts.IsEmpty, Describe(escaped.Conflicts));
        }

        // A folder reads only the files directly in it that match its mask: its parent reaches a protected root only by a matching
        // name or a short-name mask; loopback shares of this computer are local paths.
        var roots = new[] { new WindowsAbsolutePath(@"C:\Users\u\AppData\Local\RadimHub") };
        XmlBackupSource Folder(string path, string pattern) =>
            new(Id(1), SourceKind.Folder, path, ArchiveKind.None, null, pattern, false, Authentication.None, false);
        string? Check(string path, string pattern = "*.xml") => XmlRestorePaths.Protection(new(path), Folder(path, pattern), roots);
        Assert(Check(@"C:\Users\u\AppData\Local", "*") is not null && Check(@"C:\Users\u\AppData\Local", "Radim*") is not null &&
            Check(@"C:\Users\u\AppData\Local", "RADIMH~1") is not null && Check(@"C:\Users\u\AppData\Local") is null &&
            Check(@"C:\Users\u\AppData", "*") is null && Check(@"C:\Users\u\AppData\Local\RadimHub\Modules") is not null);
        Assert(Check(@"\\localhost\C$\Users\u\AppData\Local\RadimHub\x") is not null &&
            Check(@"\\127.0.0.1\c$\Users\u\AppData\Local\RadimHub") is not null &&
            Check(@"\\" + Environment.MachineName + @"\C$\Users\u\AppData\Local\RadimHub\Modules") is not null &&
            Check(@"\\localhost\data\feeds") is not null && Check(@"\\localhost\C$\Feeds") is null && Check(@"\\server\share\RadimHub") is null);
        var file = new XmlBackupSource(Id(1), SourceKind.File, null, ArchiveKind.None, null, "*", false, Authentication.None, false);
        Assert(XmlRestorePaths.Protection(new(@"C:\Users\u\AppData\Local\feed.xml"), file, roots) is null);

        // Collisions are judged on the result catalog: a source that the result adds or changes may not read a file another
        // source of its feed reads, while the local configuration the result keeps is not judged again.
        var localSource = new XmlBackupSource(Id(2), SourceKind.File, @"D:\Data\feed.xml", ArchiveKind.None, null, "feed.xml", false,
            Authentication.None, false);
        var addedSource = localSource with { Id = Id(3) };
        var localFeed = new XmlBackupFeed(Id(4), "Feed", null, true, false, null, [], [localSource]);
        var localCatalog = new XmlBackupCatalog([], [localFeed], new([], [], []), [], []);
        var resultCatalog = localCatalog with { Feeds = [localFeed with { Sources = [localSource, addedSource] }] };
        Assert(XmlRestorePaths.Check(resultCatalog, localCatalog, roots).Single().Key ==
            new ConflictKey(XmlIdentity.CatalogTarget, Id(3), RestoreConflictKind.Path));
        Assert(XmlRestorePaths.Check(resultCatalog, resultCatalog, roots).IsEmpty);

        // Local permissions stay outside the candidate. An unchanged source keeps them locally; a remapped one is a changed source
        // that waits for local completion.
        env.Install();
        Trust(env.Target, seeded);
        var kept = env.Compose(backup, RestoreMode.Merge);
        Assert(kept.Conflicts.IsEmpty && !kept.Catalog!.Requirements.Any(requirement => requirement.Item.Id == FileSource), Describe(kept.Conflicts));
        var moved = Resolve(env, backup, RestoreMode.Merge, conflict => new(conflict.Key, RestoreChoice.UseIncoming), [rule]).Composition;
        Assert(moved.Catalog!.Requirements.Contains(new(XmlLocalRequirementKind.SourceCompletion, new(XmlItemKind.Source, FileSource))));
        string text = System.Text.Encoding.UTF8.GetString(moved.Plan.Targets[0].Candidate.AsSpan());
        Assert(!text.Contains("trustNetwork", StringComparison.OrdinalIgnoreCase) && !text.Contains("secretId", StringComparison.OrdinalIgnoreCase) &&
            text.Contains(@"D:\\Data\\feed.xml", StringComparison.Ordinal));
    }

    // Synthetic history of the seeded feed in the local store: an active generation built with the revision, its acquisition, an
    // attempt and the last success.
    private static Guid AddHistory(string module, Seeded seeded)
    {
        Guid active = Guid.NewGuid(), acquisition = Guid.NewGuid();
        string hash = Convert.ToHexString(SHA256.HashData([7, 7, 7])).ToLowerInvariant();
        using (var sql = Open(module))
        {
            string feed = seeded.Feed.Id.ToString();
            Sql(sql, "INSERT INTO Snapshots(hash,bytes) VALUES($p0,3)", hash);
            Sql(sql, "INSERT INTO FeedAcquisitions(id,feed,sequence,hash,acquired) VALUES($p0,$p1,1,$p2,'2026-12-01T08:00:00Z')",
                acquisition.ToString(), feed, hash);
            Sql(sql, """
                INSERT INTO FeedGenerations(g,id,feed,acquisition,hash,revision,mode,algorithm,budgets,definition,trigram,state,created)
                VALUES(1,$p0,$p1,$p2,$p3,$p4,'Semantic',1,'{}','{}',0,'Active','2026-12-01T08:00:00Z')
                """, active.ToString(), feed, acquisition.ToString(), hash, seeded.Revision.RevisionId.ToString());
            Sql(sql, "INSERT INTO GenerationOrigins(g,origin) VALUES(1,1)");
            Sql(sql, "UPDATE Feeds SET snapshot=$p0,success='{}' WHERE id=$p1", hash, feed);
            Sql(sql, "PRAGMA wal_checkpoint(TRUNCATE)");
        }
        SqliteConnection.ClearAllPools();
        return active;
    }

    // A local permission the portable payload omits: network trust of the file source.
    private static void Trust(string module, Seeded seeded)
    {
        new FeedCatalog(module).SaveFeed(seeded.Feed with { Sources = [seeded.Feed.Sources[0] with { TrustNetwork = true }, seeded.Feed.Sources[1]] });
        SqliteConnection.ClearAllPools();
    }

    private static void History()
    {
        using var env = new Env();
        var seeded = Seed(env.Source);
        env.Install();
        var active = AddHistory(env.Target, seeded);

        // A replace with a backup without the feed would remove it with its history: blocked, nothing confirmable.
        string empty = Path.Combine(env.Root, "empty", "xml");
        new FeedCatalog(empty).SaveGroup(new(FeedGroupId, "Dodavatelé"));
        SqliteConnection.ClearAllPools();
        var without = env.Export(empty);
        var blocked = env.Compose(without, RestoreMode.Replace);
        var removal = CatalogKey(XmlItemKind.Feed, FeedId, RestoreConflictKind.Reference);
        Assert(blocked.Conflicts.Any(conflict => conflict.Key == removal && conflict.Description.Contains("generace", StringComparison.Ordinal)),
            Describe(blocked.Conflicts));
        Assert(!env.Preview(without, RestoreMode.Replace).CanApply && Document(blocked.Plan, XmlIdentity.CatalogTarget)["blocked"]!.GetValue<bool>());
        var removals = Document(blocked.Plan, XmlIdentity.CatalogTarget)["removals"]!.AsArray();
        Assert(removals.Any(item => item!["item"]!["id"]!.GetValue<string>() == FeedId.ToString("D") && item["blocked"]!.GetValue<bool>()));

        // A merge keeps everything; taking over a reordered feed invalidates and protects its current generation.
        string reordered = Path.Combine(env.Root, "reordered", "xml");
        foreach (string file in Directory.GetFiles(env.Source, "*", SearchOption.AllDirectories))
        {
            string copy = Path.Combine(reordered, Path.GetRelativePath(env.Source, file));
            Directory.CreateDirectory(Path.GetDirectoryName(copy)!);
            File.Copy(file, copy);
        }
        new FeedCatalog(reordered).SaveFeed(seeded.Feed with { Sources = [.. Enumerable.Reverse(seeded.Feed.Sources)] });
        SqliteConnection.ClearAllPools();
        var backup = env.Export(reordered);
        Assert(env.Compose(without, RestoreMode.Merge).Conflicts.IsEmpty);
        var feedKey = CatalogKey(XmlItemKind.Feed, FeedId, RestoreConflictKind.Identity);
        var keep = env.Compose(backup, RestoreMode.Merge, [new(feedKey, RestoreChoice.KeepLocal)]);
        Assert(keep.Conflicts.IsEmpty && keep.Catalog!.Protections.IsEmpty, Describe(keep.Conflicts));
        var (taken, decisions) = Resolve(env, backup, RestoreMode.Merge, conflict => new(conflict.Key, RestoreChoice.UseIncoming));
        var protection = taken.Catalog!.Protections.Single();
        Assert(protection.Generation == active && protection.Reasons.SequenceEqual([XmlInvalidationReason.Source]) &&
            protection.Revision == seeded.Revision.RevisionId);
        Assert(taken.Catalog.Requirements.Contains(new(XmlLocalRequirementKind.FeedEvidence, new(XmlItemKind.Feed, FeedId))) &&
            taken.Catalog.SourceOrders.Single().After.SequenceEqual([FolderSource, FileSource]));
        var document = Document(taken.Plan, XmlIdentity.CatalogTarget);
        Assert(document["protections"]!.AsArray().Single()!["generation"]!.GetValue<string>() == active.ToString("D"));
        Assert(env.Preview(backup, RestoreMode.Merge, decisions).ConfirmationHash !=
            env.Preview(backup, RestoreMode.Merge, [new(feedKey, RestoreChoice.KeepLocal)]).ConfirmationHash);
    }

    private static void Stale()
    {
        using var env = new Env();
        var seeded = Seed(env.Source);
        var backup = env.Export();
        env.Install();
        var planner = env.Restore;
        var gate = new RestoreGate(env.Gate);
        var coordinator = new RestoreCoordinator(gate, planner);
        string? previous = null;

        // Each change after the preview invalidates the confirmation, also when it touches the store whose content the plan keeps.
        void Expect(string change, Action mutate)
        {
            // A confirmable plan: local differences are kept by decision, so only the stale check can stop it.
            var decisions = Resolve(env, backup, RestoreMode.Merge, conflict => new(conflict.Key, RestoreChoice.KeepLocal)).Decisions;
            var plan = env.Preview(backup, RestoreMode.Merge, decisions, planner: planner);
            Assert(plan.CanApply && plan.ConfirmationHash != previous, change);
            previous = plan.ConfirmationHash;
            mutate();
            SqliteConnection.ClearAllPools();
            try
            {
                coordinator.Apply(plan, plan.ConfirmationHash);
                throw new InvalidOperationException("A stale plan was applied: " + change);
            }
            catch (RestorePlanChangedException) { }
            Assert(!Directory.Exists(Path.Combine(env.Gate, "pending")) && !File.Exists(Path.Combine(env.Gate, "active")) &&
                env.Preview(backup, RestoreMode.Merge, decisions, planner: planner).ConfirmationHash != plan.ConfirmationHash, change);
        }

        Expect("workspace content", () => SaveWorkspace(env.Target, 2, seeded.Feed.Id, seeded.Field.Id, "jiný název"));
        // Local state the portable payload omits: the network trust of a source, a local confirmation and new history.
        Expect("source permission", () =>
        {
            var before = XmlFeedExplorerBackup.Capture(env.Target, default, XmlFeedExplorerBackup.OpenExisting);
            Trust(env.Target, seeded);
            var after = XmlFeedExplorerBackup.Capture(env.Target, default, XmlFeedExplorerBackup.OpenExisting);
            Assert(XmlRestoreGraph.Canonical(before) == XmlRestoreGraph.Canonical(after), "The permission is portable.");
        });
        Expect("feed name", () => new FeedCatalog(env.Target).SaveFeed(seeded.Feed with { Name = "Přejmenovaný" }));
        Expect("revision confirmation", () =>
        {
            using var sql = Open(env.Target);
            Sql(sql, "UPDATE MappingRevisions SET definition=$p0 WHERE id=$p1",
                JsonSerializer.Serialize(seeded.Revision with { Confirmed = DateTimeOffset.UnixEpoch }), seeded.Revision.RevisionId.ToString());
        });
        Expect("history", () => AddHistory(env.Target, seeded));
        Expect("workspace removed", () => File.Delete(Path.Combine(env.Target, "workspace.json")));
        Expect("workspace created", () => SaveWorkspace(env.Target, 1, seeded.Feed.Id, seeded.Field.Id));
        // The application itself is D4: the preflight refuses a foreign candidate (D4.3) and the application stays pending.
        Assert(Failure(() => env.Targets[0].Preflight(ReadOnlyMemory<byte>.Empty)) == XmlRestorePlanDocument.Format &&
            Failure(() => env.Targets[1].Apply(ReadOnlyMemory<byte>.Empty, RestoreRevision.Missing, Guid.Empty)) == "XmlRestoreApplicationPending");
    }

    private static void Binding()
    {
        // Each safety condition is part of the target's candidate; the confirmation binds the candidate hash (D3.1).
        var paths = new XmlPathProjection(new(new(XmlBackupState.absent), new(XmlBackupState.absent)),
            [new(new(XmlItemKind.Source, Id(5)), @"C:\A\feed.xml", @"D:\A\feed.xml", false)], []);
        var feed = new XmlIdentity(XmlItemKind.Feed, Id(4));
        var catalog = new XmlCatalogProjection(null, [], [],
            [new(feed, [Id(5), Id(6)], [Id(6), Id(5)], [])],
            [new(XmlLocalRequirementKind.PolicyActivation, XmlIdentity.Policy(Id(4)))],
            [new(new(XmlItemKind.Group, Id(7)), [new(XmlHistoryKind.Validator, 1)])],
            [new(feed, Id(8), XmlGenerationState.Active, [XmlInvalidationReason.Source], null, null, [], ["hash"])]);
        byte[] Bytes(XmlCatalogProjection projection, XmlPathProjection? changes = null) =>
            [.. XmlRestorePlanDocument.Catalog(RestoreMode.Merge, false, projection, changes ?? paths)];
        var baseline = Bytes(catalog);
        Assert(baseline.SequenceEqual(Bytes(catalog with { })), "The candidate is not stable.");
        foreach (var variant in new[]
        {
            catalog with { SourceOrders = [] }, catalog with { Requirements = [] }, catalog with { Removals = [] },
            catalog with { Protections = [] }, catalog with { Requirements = [new(XmlLocalRequirementKind.FeedEvidence, feed)] }
        })
            Assert(!Bytes(variant).SequenceEqual(baseline), "A catalog condition is not bound.");
        Assert(!Bytes(catalog, paths with { Changes = [] }).SequenceEqual(baseline) &&
            !Bytes(catalog, paths with { Changes = [paths.Changes[0] with { Individual = true }] }).SequenceEqual(baseline));
        Assert(!XmlRestorePlanDocument.Catalog(RestoreMode.Replace, false, catalog, paths).SequenceEqual(baseline) &&
            !XmlRestorePlanDocument.Catalog(RestoreMode.Merge, true, catalog, paths).SequenceEqual(baseline));

        var workspace = new XmlWorkspaceProjection(null, [], [],
            [new(XmlIdentity.Workspace, "layout.libraryFeed", feed, XmlPreferenceNeutral.Null)],
            [new(XmlItemKind.ImageProfile, Id(9))]);
        byte[] Workspace(XmlWorkspaceProjection projection) =>
            [.. XmlRestorePlanDocument.Workspace(RestoreMode.Merge, false, projection, null)];
        var workspaceBaseline = Workspace(workspace);
        foreach (var variant in new[]
        {
            workspace with { Resets = [] }, workspace with { PublicHttpApprovals = [] },
            workspace with { Resets = [workspace.Resets[0] with { Neutral = XmlPreferenceNeutral.Remove }] }
        })
            Assert(!Workspace(variant).SequenceEqual(workspaceBaseline), "A workspace condition is not bound.");
        var read = XmlRestorePlanDocument.Read(XmlRestorePlanDocument.Workspace(RestoreMode.Merge, false, workspace, null).AsSpan());
        Assert(read["resets"]!.AsArray().Count == 1 && read["publicHttpApprovals"]!.AsArray().Count == 1);
        Assert(Failure(() => XmlRestorePlanDocument.Read("{}"u8)) == XmlRestorePlanDocument.Format);
    }

    private static XmlRestoreSnapshot Snapshot(XmlRestoreFixture fixture, IXmlHistoryDependencies? history = null) =>
        new(fixture.Payload(), history ?? XmlHistoryDependencies.None, new(true, "catalog"), fixture.Workspace is null
            ? RestoreRevision.Missing : new(true, "workspace"));

    private static XmlRestoreComposition Compose(XmlRestoreFixture local, XmlRestoreFixture incoming, RestoreMode mode,
        IXmlHistoryDependencies? history = null, params RestoreResolution[] decisions) =>
        XmlRestoreComposer.Compose(Snapshot(local, history), incoming.Payload(), mode, [.. decisions], new PathRemapper([]),
            [new WindowsAbsolutePath(@"C:\RadimHub")]);

    private static void Final()
    {
        // An exceeded total of the result is a conflict the user can read, without a choice that hides it.
        // Each side is valid on its own; only the merged schema exceeds the limit.
        var local = Base();
        var large = Base();
        for (int index = 0; index < XmlCatalogRun.FieldLimit / 2; index++)
        {
            local.Fields.Add(Field(Id(10_000 + index), $"mistni_{index}"));
            large.Fields.Add(Field(Id(20_000 + index), $"prichozi_{index}"));
        }
        var limited = Compose(local, large, RestoreMode.Merge);
        var limit = limited.Conflicts.Single();
        Assert(limit.Key.TargetId == XmlIdentity.CatalogTarget && limit.Description.Contains("2049", StringComparison.Ordinal) &&
            limit.Description.Contains("2048", StringComparison.Ordinal), Describe(limited.Conflicts));
        Assert(Document(limited.Plan, XmlIdentity.CatalogTarget)["blocked"]!.GetValue<bool>());
        var bulky = new XmlBackupWorkspace(2, ExplorerSection.Overview, null, null,
            new(Enumerable.Range(0, 20_000).ToDictionary(index => $"panel-{index:00000}", _ => new SplitLayout(50, false, false)),
                null, 25, null, null, null, null, null, 0, false, null), null, null, null);
        Assert(XmlRestoreFinal.Limits(bulky).Single().Description.Contains("512 KiB", StringComparison.Ordinal));

        // A clean plan passes; every invariant fails loudly when its condition is missing.
        local = Base();
        local.Workspace = NewWorkspace();
        var incoming = Base();
        incoming.Feeds[0] = incoming.Feeds[0] with { Sources = [incoming.Feeds[0].Sources[0], NewFeed(Id(90), Id(91)).Sources[0]
            with { Location = @"C:\Synthetic\second.xml" }] };
        incoming.Fields.Add(Field(Id(92), "cena"));
        incoming.Workspace = NewWorkspace(null, "Obrázky") with
        {
            ImageProfiles = [new(1, Id(900), "Obrázky", new(), true)]
        };
        var history = new XmlHistoryDependencies([],
            [(XmlRestoreFixture.Feed, new XmlCurrentGeneration(Id(95), XmlGenerationState.Active, Revision, new string('a', 64), null, []))], []);
        var feedKey = Key(Identity(XmlItemKind.Feed, XmlRestoreFixture.Feed), RestoreConflictKind.Identity);
        var clean = Compose(local, incoming, RestoreMode.Merge, history, new RestoreResolution(feedKey, RestoreChoice.UseIncoming));
        Assert(clean.Conflicts.IsEmpty, Describe(clean.Conflicts));
        var snapshot = Snapshot(local, history);
        var catalog = clean.Catalog!;
        var workspace = clean.Workspace!;
        Assert(!catalog.Protections.IsEmpty && !catalog.Requirements.IsEmpty && !workspace.PublicHttpApprovals.IsEmpty);
        XmlRestoreFinal.Verify(snapshot, clean.Analysis, catalog, workspace);
        string Broken(XmlCatalogProjection? brokenCatalog = null, XmlWorkspaceProjection? brokenWorkspace = null) =>
            Failure(() => XmlRestoreFinal.Verify(snapshot, clean.Analysis, brokenCatalog ?? catalog, brokenWorkspace ?? workspace));
        foreach (var requirement in catalog.Requirements.Where(requirement => requirement.Kind is XmlLocalRequirementKind.SourceCompletion or
            XmlLocalRequirementKind.PolicyActivation))
            Assert(Broken(catalog with { Requirements = catalog.Requirements.Remove(requirement) }) == "XmlRestorePlanInconsistent",
                "A silent activation passed: " + requirement);
        Assert(Broken(catalog with { Protections = [] }) == "XmlRestorePlanInconsistent");
        Assert(Broken(brokenWorkspace: workspace with { PublicHttpApprovals = [] }) == "XmlRestorePlanInconsistent");
        var revision = catalog.Candidate!.MappingProfiles[0].Revisions[0];
        var changedRevision = catalog.Candidate with
        {
            MappingProfiles = [catalog.Candidate.MappingProfiles[0] with { Revisions = [revision with { Created = revision.Created.AddDays(1) }] }]
        };
        Assert(Broken(catalog with { Candidate = changedRevision }) == "XmlRestorePlanInconsistent", "A changed author revision passed.");
        var invalid = catalog.Candidate with { UpdatePolicies = [catalog.Candidate.UpdatePolicies[0] with { Feed = Id(99) }] };
        Assert(Broken(catalog with { Candidate = invalid }) == "XmlRestorePlanInvalidCandidate");

        // A replace without the other items: every removal is listed and none is silent.
        var smaller = Base();
        var withExtra = Base();
        withExtra.Groups.Add(new(Id(96), "Navíc"));
        var removing = Compose(withExtra, smaller, RestoreMode.Replace);
        Assert(removing.Conflicts.IsEmpty && removing.Catalog!.Removals.Single().Item.Id == Id(96), Describe(removing.Conflicts));
        Assert(Failure(() => XmlRestoreFinal.Verify(Snapshot(withExtra), removing.Analysis, removing.Catalog! with { Removals = [] }, removing.Workspace!))
            == "XmlRestorePlanInconsistent");

        // No silent reset: a workspace reference to a removed group is reset and listed.
        var referencing = Base();
        referencing.Groups.Add(new(Id(97), "Zrušená"));
        referencing.Workspace = NewWorkspace(Id(97).ToString());
        var target = Base();
        target.Workspace = null;
        var reset = Compose(referencing, target, RestoreMode.Replace);
        Assert(reset.Conflicts.IsEmpty && reset.Workspace!.Resets.Single().Target.Id == Id(97), Describe(reset.Conflicts));
        Assert(Failure(() => XmlRestoreFinal.Verify(Snapshot(referencing), reset.Analysis, reset.Catalog!, reset.Workspace! with { Resets = [] }))
            == "XmlRestorePlanInconsistent");

        // Path collisions are judged on the real result: a new incoming source reads the file of a local source the merge keeps.
        // Nothing was remapped, so only the result check sees it.
        var colliding = Base();
        colliding.Feeds[0] = colliding.Feeds[0] with { Sources = [NewFeed(Id(80), Id(81)).Sources[0]] };
        var merged = Compose(Base(), colliding, RestoreMode.Merge, null, new RestoreResolution(feedKey, RestoreChoice.UseIncoming));
        var path = new ConflictKey(XmlIdentity.CatalogTarget, Id(81), RestoreConflictKind.Path);
        Assert(merged.Paths.Conflicts.IsEmpty && merged.Conflicts.Select(conflict => conflict.Key).SequenceEqual([path]), Describe(merged.Conflicts));
        var moved = Compose(Base(), colliding, RestoreMode.Merge, null, new RestoreResolution(feedKey, RestoreChoice.UseIncoming),
            new RestoreResolution(path, RestoreChoice.RemapItemPath, Path: new(@"C:\Synthetic\other.xml")));
        Assert(moved.Conflicts.IsEmpty, Describe(moved.Conflicts));

        // Conflicts have one deterministic order, whatever the order of the decisions.
        var conflicting = Base();
        conflicting.Feeds[0] = conflicting.Feeds[0] with { Name = "Jiný" };
        conflicting.Fields[0] = conflicting.Fields[0] with { Name = "Jiné pole" };
        conflicting.Workspace = NewWorkspace(null, "Profil");
        var withWorkspace = Base();
        withWorkspace.Workspace = NewWorkspace(null, "Profil 2");
        var first = Compose(withWorkspace, conflicting, RestoreMode.Merge);
        Assert(first.Conflicts.Length >= 2 && first.Conflicts.SequenceEqual(first.Conflicts
            .OrderBy(conflict => conflict.Key.TargetId, StringComparer.Ordinal).ThenBy(conflict => conflict.Key.Kind)
            .ThenBy(conflict => conflict.Key.ItemId).ThenBy(conflict => conflict.Key.RelatedId ?? Guid.Empty)), Describe(first.Conflicts));
        var choices = first.Conflicts.Select(conflict => new RestoreResolution(conflict.Key, RestoreChoice.KeepLocal)).ToArray();
        var forward = Compose(withWorkspace, conflicting, RestoreMode.Merge, null, choices);
        var backward = Compose(withWorkspace, conflicting, RestoreMode.Merge, null, [.. Enumerable.Reverse(choices)]);
        Assert(forward.Conflicts.SequenceEqual(backward.Conflicts) && forward.Plan.IdentityMap.SequenceEqual(backward.Plan.IdentityMap) &&
            forward.Plan.Targets.Zip(backward.Plan.Targets).All(pair => pair.First.Candidate.SequenceEqual(pair.Second.Candidate)));
    }
    private static string Upgrade(Env env)
    {
        var gate = new RestoreGate(env.Gate);
        var catalog = new FeedCatalog(env.Target, new CatalogUpgrade(gate.EnterWriter, Path.Combine(env.Root, "catalog-recovery")));
        SqliteConnection.ClearAllPools();
        return catalog.ProtectiveCopy ?? throw new InvalidOperationException("The migration kept no protective copy.");
    }

    private static CatalogConfigurationSnapshot Snapshot(string module) =>
        FeedCatalog.ReadBackupSnapshot(CatalogFile(module), immutable: false, null, CancellationToken.None, history: true);

    private static void MarkerRevision()
    {
        using var env = new Env();
        Seed(env.Source);
        var backup = env.Export();
        env.Install();
        string legacy = env.Targets[0].ReadRevision().Stamp;
        var payload = XmlRestoreGraph.Canonical(XmlFeedExplorerBackup.Capture(env.Target, default, XmlFeedExplorerBackup.OpenExisting));
        var composed = env.Compose(backup, RestoreMode.Merge);
        string copy = Upgrade(env);

        // The same content: v14 and v15 share the content hash and differ in the schema and the marker.
        Assert(legacy.StartsWith("xml-catalog-v14:", StringComparison.Ordinal), legacy);
        string stamp = env.Targets[0].ReadRevision().Stamp;
        Assert(stamp == "xml-catalog-v15:1:-:" + legacy["xml-catalog-v14:".Length..] && stamp.Length <= 256, stamp);
        var snapshot = Snapshot(env.Target);
        Assert(snapshot.CatalogSchema == 15 && snapshot.Marker == new CatalogMarker(1, null));
        var original = FeedCatalog.ReadBackupSnapshot(copy, immutable: false, null, CancellationToken.None, history: true);
        Assert(original.CatalogSchema == 14 && original.Marker is null && XmlRestoreRevisions.Catalog(original) == legacy, "The copy is not the v14 original.");

        // Export and planning read v15 with the same result as v14.
        Assert(XmlRestoreGraph.Canonical(XmlFeedExplorerBackup.Capture(env.Target, default, XmlFeedExplorerBackup.OpenExisting)) == payload,
            "The export of v15 differs.");
        var exported = env.Export(env.Target);
        Assert(env.Component(exported).Payload.GetRawText() == env.Component(env.Export(env.Source)).Payload.GetRawText(),
            "The portable payload of v15 differs.");
        var plan = env.Compose(backup, RestoreMode.Merge);
        Assert(plan.Conflicts.IsEmpty && plan.Catalog!.Changes.SequenceEqual(composed.Catalog!.Changes) &&
            plan.Plan.Targets[0].Candidate.SequenceEqual(composed.Plan.Targets[0].Candidate) &&
            plan.Plan.Targets[0].Original.Stamp == stamp && composed.Plan.Targets[0].Original.Stamp == legacy, "Planning differs on v15.");
        Assert(env.Preview(backup, RestoreMode.Merge).CanApply);
    }

    private static void MarkerContract()
    {
        using var env = new Env();
        Seed(env.Source);
        var backup = env.Export();
        env.Install();
        Assert(Failure(() => XmlRestoreRevisions.ExpectedCatalog(Snapshot(env.Target), Snapshot(env.Target), Guid.NewGuid()))
            == "XmlRestoreCatalogMarkerRequired");
        Upgrade(env);
        var planner = env.Restore;
        var coordinator = new RestoreCoordinator(new RestoreGate(env.Gate), planner);

        // A write of identical logical content advances the marker: the content hash stays, the stamp and the preview do not.
        var decisions = Resolve(env, backup, RestoreMode.Merge, conflict => new(conflict.Key, RestoreChoice.KeepLocal)).Decisions;
        var plan = env.Preview(backup, RestoreMode.Merge, decisions, planner: planner);
        Assert(plan.CanApply);
        string before = env.Targets[0].ReadRevision().Stamp;
        var catalog = new FeedCatalog(env.Target);
        catalog.SaveGroup(catalog.LoadGroups().Single());
        SqliteConnection.ClearAllPools();
        string after = env.Targets[0].ReadRevision().Stamp;
        Assert(before.StartsWith("xml-catalog-v15:1:-:", StringComparison.Ordinal) && after.StartsWith("xml-catalog-v15:2:-:", StringComparison.Ordinal) &&
            before[^64..] == after[^64..], before + " " + after);
        try
        {
            coordinator.Apply(plan, plan.ConfirmationHash);
            throw new InvalidOperationException("A stale plan was applied after a write of identical content.");
        }
        catch (RestorePlanChangedException) { }
        Assert(env.Preview(backup, RestoreMode.Merge, decisions, planner: planner).ConfirmationHash != plan.ConfirmationHash);

        // ExpectedRevision: next sequence, the operation and the content hash of the resulting data.
        var original = Snapshot(env.Target);
        var operation = Guid.NewGuid();
        catalog.Use(operation, s =>
        {
            s.Exec("UPDATE FeedGroups SET name=$p1 WHERE id=$p0", FeedGroupId.ToString(), "Obnovení");
            return true;
        });
        SqliteConnection.ClearAllPools();
        var result = Snapshot(env.Target);
        string expected = XmlRestoreRevisions.ExpectedCatalog(original, result, operation);
        Assert(expected == $"xml-catalog-v15:3:{operation:N}:{FeedCatalog.ContentHash(result)}" &&
            env.Targets[0].ReadRevision() == new RestoreRevision(true, expected), expected);
        Assert(XmlRestoreRevisions.ExpectedCatalog(original, original, operation) != expected &&
            XmlRestoreRevisions.ExpectedCatalog(original, result, Guid.NewGuid()) != expected, "The stamp ignores content or operation.");

        // An ordinary write afterwards clears the operation; an identified operation that changes no row still advances.
        catalog.SaveGroup(catalog.LoadGroups().Single());
        Assert(Snapshot(env.Target).Marker == new CatalogMarker(4, null));
        var empty = Guid.NewGuid();
        catalog.Use(empty, _ => true);
        Assert(Snapshot(env.Target).Marker == new CatalogMarker(5, empty));
        SqliteConnection.ClearAllPools();
    }
}
