using System.Collections.Immutable;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using RadimHub.Backup;
using RadimHub.Restore;
using RadimHub.XmlFeeds;

namespace RadimHub.Modules.XmlFeedExplorer;

/// <summary>
/// The local side of a restore plan, read from one consistent read-only snapshot (<see cref="XmlFeedExplorerBackup.CaptureForRestore"/>):
/// the portable payload, the history of the same catalog read and the revisions of both stores.
/// </summary>
internal sealed record XmlRestoreSnapshot(XmlBackupPayload Payload, IXmlHistoryDependencies History,
    RestoreRevision Catalog, RestoreRevision Workspace)
{
    internal CatalogLocalState LocalState { get; init; } = CatalogLocalState.Empty;
    internal (Guid Feed, Guid? Revision)[] ProtectedOwners { get; init; } = [];

    internal void Deconstruct(out XmlBackupPayload payload, out IXmlHistoryDependencies history)
    {
        payload = Payload;
        history = History;
    }
}

/// <summary>
/// Revisions of the two XML stores (D3.6). A revision names everything the plan reads, so a change of any of it after the
/// preview invalidates the confirmation, also for a store whose content the plan keeps.
/// <list type="bullet">
/// <item>The catalog revision hashes the whole configuration read from SQLite, with the local state the portable payload
/// omits: the full source configuration (secret reference, network trust, public HTTP and redirect approvals, approval
/// state), the local confirmation and evidence of every revision, and the history the plan judges (counts by item, the
/// current generations with their shared bodies, the snapshots of last successes). A local change of a permission,
/// a confirmation or a new generation changes the revision, though the portable payload stays the same. The schema
/// version is part of the stamp. Time stamps of files and the unstable SQLite <c>data_version</c> are not.</item>
/// <item>The workspace revision hashes the exact stored bytes.</item>
/// </list>
/// <para>Catalog stamps (SPB-07D.4.2): <c>xml-catalog-v14:{content}</c> for schema v14 and
/// <c>xml-catalog-v15:{sequence}:{operation|-}:{content}</c> for schema v15, where <c>{content}</c> is
/// <see cref="FeedCatalog.ContentHash"/> of the projection and the marker comes from the same transaction. A v14 catalog
/// therefore never shares a stamp with a v15 one, and on v15 every committed relevant write changes the stamp even when
/// the projection stays the same.</para>
/// </summary>
internal static class XmlRestoreRevisions
{
    internal static string Catalog(CatalogConfigurationSnapshot catalog) => catalog.CatalogSchema switch
    {
        FeedCatalog.LegacySchema => "xml-catalog-v14:" + FeedCatalog.ContentHash(catalog),
        FeedCatalog.MarkerSchema => Stamp(catalog.Marker ?? throw new InvalidDataException("XmlBackupCatalogIntegrity"),
            FeedCatalog.ContentHash(catalog)),
        _ => throw new InvalidDataException("XmlBackupCatalogVersion")
    };

    /// <summary>The stamp of a verified catalog copy (SPB-07D.4.3); equal to <see cref="Catalog(CatalogConfigurationSnapshot)"/> of the same state.</summary>
    internal static string Catalog(CatalogCopyIdentity copy) => copy.Schema switch
    {
        FeedCatalog.LegacySchema => "xml-catalog-v14:" + copy.Content,
        FeedCatalog.MarkerSchema => Stamp(copy.Marker ?? throw new InvalidDataException("XmlBackupCatalogIntegrity"), copy.Content),
        _ => throw new InvalidDataException("XmlBackupCatalogVersion")
    };

    /// <summary>
    /// Contract of <see cref="IRestoreTarget.ExpectedRevision"/> for the catalog (applied in D4.4). The application verifies
    /// <paramref name="original"/> and writes the whole target projection in one transaction identified by
    /// <paramref name="operation"/> (<see cref="FeedCatalog.Use{T}(Guid, Func{Session, T})"/>), so its commit advances the
    /// marker exactly once: the expected stamp has the next sequence, the operation and the content hash of the
    /// <paramref name="target"/> projection computed from the resulting data, never from the marker alone. Only a v15
    /// original has a marker; a v14 catalog must be migrated before an application.
    /// </summary>
    internal static string ExpectedCatalog(CatalogConfigurationSnapshot original, CatalogConfigurationSnapshot target, Guid operation)
    {
        if (original.CatalogSchema != FeedCatalog.MarkerSchema || original.Marker is not { } marker)
            throw new InvalidOperationException("XmlRestoreCatalogMarkerRequired");
        if (operation == Guid.Empty) throw new ArgumentException("XmlRestoreOperation", nameof(operation));
        if (marker.Sequence == long.MaxValue) throw new InvalidOperationException("CatalogMarkerExhausted");
        return Stamp(new(marker.Sequence + 1, operation), FeedCatalog.ContentHash(target));
    }

    private static string Stamp(CatalogMarker marker, string content) =>
        $"xml-catalog-v15:{marker.Sequence}:{marker.Operation?.ToString("N") ?? "-"}:{content}";

    internal static RestoreRevision Workspace(byte[]? bytes) =>
        bytes is null ? RestoreRevision.Missing : new(true, "xml-workspace:" + Convert.ToHexString(SHA256.HashData(bytes)));
}

/// <summary>
/// One complete read-only plan of the XML component (D3.6): the parts of every block and the component plan that binds them.
/// <see cref="Paths"/> is the remapping of typed source paths (D3.5), <see cref="Analysis"/> the shared identity analysis (D3.2),
/// <see cref="Catalog"/> the merge (D3.3) or replace (D3.4) and <see cref="Workspace"/> the workspace projection (D3.5); a
/// projection is null when the conflicts before it leave nothing to project. <see cref="Conflicts"/> are all conflicts in
/// their deterministic order; any one blocks confirmation.
/// </summary>
internal sealed record XmlRestoreComposition(XmlPathProjection Paths, XmlRestoreAnalysis Analysis, XmlCatalogProjection? Catalog,
    XmlWorkspaceProjection? Workspace, ImmutableArray<RestoreConflict> Conflicts, ComponentRestorePlan Plan)
{
    internal bool Blocked => !Conflicts.IsEmpty;
}

/// <summary>
/// The component restore planner of XML Feed Explorer (SPB-07D.3.6). It plans the catalog and the workspace together from one
/// consistent read-only snapshot and only reads: no store is created, migrated or written and no source is opened or contacted.
/// <list type="number">
/// <item><see cref="XmlFeedExplorerBackup.CaptureForRestore"/> reads the local payload, the history and both revisions.</item>
/// <item><see cref="XmlRestorePaths.Remap"/> remaps the typed paths of the incoming payload with the protected roots of
/// RadimHub, before the analysis, so items are compared after remapping.</item>
/// <item><see cref="XmlRestoreAnalyzer"/> decides every identity; <see cref="XmlRestoreMerge"/> or
/// <see cref="XmlRestoreReplace"/> builds the catalog with the same history; <see cref="XmlRestoreWorkspace"/> projects the
/// workspace over that result catalog.</item>
/// <item><see cref="XmlRestorePaths.Check"/> judges the paths of the real result catalog, then <see cref="XmlRestoreFinal"/>
/// validates catalog and workspace as one whole.</item>
/// <item><see cref="XmlRestorePlanDocument"/> encodes each target's candidate canonically with every safety condition, so the
/// confirmation binds them through the candidate hash, and the coordinator hands exactly them to the application (D4).</item>
/// </list>
/// </summary>
internal sealed class XmlRestorePlanner : IComponentRestorePlanner, IComponentRestoreValidator
{
    private readonly string _directory;
    private readonly Func<string, FileShare, FileStream?> _open;

    internal XmlRestorePlanner(string directory, IEnumerable<string> protectedRoots,
        Func<string, FileShare, FileStream?>? openExisting = null)
    {
        ArgumentNullException.ThrowIfNull(protectedRoots);
        _directory = Path.GetFullPath(directory);
        _open = openExisting ?? XmlFeedExplorerBackup.OpenExisting;
        // The module's own store is always protected, wherever it lies.
        ProtectedRoots = [.. protectedRoots.Append(_directory).Select(root => new WindowsAbsolutePath(Path.GetFullPath(root)))
            .DistinctBy(root => root.Value, StringComparer.OrdinalIgnoreCase).OrderBy(root => root.Value, StringComparer.OrdinalIgnoreCase)];
    }

    public string ComponentId => BackupComponentIds.XmlFeedExplorer;

    internal ImmutableArray<WindowsAbsolutePath> ProtectedRoots { get; }

    internal string CatalogPath => Path.Combine(_directory, "library", "feed.db");
    internal string WorkspacePath => Path.Combine(_directory, "workspace.json");
    internal string StagingPath => Path.Combine(_directory, "staging");
    internal string CatalogRestoreStagingPath => Path.Combine(StagingPath, "catalog-restore");
    internal string DetachedCatalogPath => Path.Combine(StagingPath, "catalog-detached");

    /// <summary>The local snapshot with both revisions, read by the export's read-only protocol.</summary>
    internal XmlRestoreSnapshot Read(CancellationToken token = default) => XmlFeedExplorerBackup.CaptureForRestore(_directory, token, _open);

    internal CatalogConfigurationSnapshot? ReadCatalog(CancellationToken token, bool history) =>
        XmlFeedExplorerBackup.ReadCatalog(CatalogPath, token, _open, history);

    void IComponentRestoreValidator.Validate(ComponentRestoreValidation confirmation, CancellationToken token)
    {
        var projections = confirmation.Projections;
        if (projections.Length != 2 || projections.Any(item => !item.Conflicts.IsEmpty) ||
            projections.SingleOrDefault(p => p.TargetId == XmlIdentity.CatalogTarget) is not { } catalog ||
            projections.SingleOrDefault(p => p.TargetId == XmlIdentity.WorkspaceTarget) is not { } workspace)
            throw new InvalidDataException("XmlRestorePlanInconsistent");
        var confirmedCatalog = XmlRestorePlanDocument.ReadCatalog(catalog.Candidate.AsMemory());
        var confirmedWorkspace = XmlRestorePlanDocument.ReadWorkspace(workspace.Candidate.AsMemory());
        var local = Read(token);
        if (local.Catalog != catalog.Original || local.Workspace != workspace.Original)
            throw new RestorePlanChangedException();
        XmlRestoreFinal.VerifyLive(local, confirmation.Mode, confirmedCatalog, confirmedWorkspace, workspace.Changes);
        XmlRestorePlanDocument.VerifyPaths(confirmedCatalog, confirmation);
        XmlRestorePathIdentity.Verify(local.Payload.Catalog.Data, confirmedCatalog.Projection, ProtectedRoots, token);
        var after = Read(token);
        if (after.Catalog != local.Catalog || after.Workspace != local.Workspace)
            throw new RestorePlanChangedException();
    }

    public ComponentRestorePlan Plan(BackupComponent input, RestoreMode mode, IReadOnlyList<RestoreResolution> resolutions,
        PathRemapper paths) => Compose(input, mode, resolutions, paths).Plan;

    internal XmlRestoreComposition Compose(BackupComponent input, RestoreMode mode, IReadOnlyList<RestoreResolution> resolutions,
        PathRemapper paths)
    {
        ArgumentNullException.ThrowIfNull(input);
        ArgumentNullException.ThrowIfNull(resolutions);
        ArgumentNullException.ThrowIfNull(paths);
        if (!input.Id.Equals(ComponentId, StringComparison.OrdinalIgnoreCase) || input.PayloadVersion != 1 ||
            input.Status != BackupComponentStatus.Supported || !Enum.IsDefined(mode))
            throw new InvalidDataException("XmlRestorePlanInput");
        var incoming = XmlBackupValidation.Parse(input.Payload);
        return XmlRestoreComposer.Compose(Read(), incoming, mode, [.. resolutions], paths, ProtectedRoots);
    }
}

/// <summary>Composes the blocks D3.2 to D3.5 into one plan; pure, so tests can drive it from synthetic snapshots.</summary>
internal static class XmlRestoreComposer
{
    private const string CatalogTarget = XmlIdentity.CatalogTarget;
    private const string WorkspaceTarget = XmlIdentity.WorkspaceTarget;

    internal static XmlRestoreComposition Compose(XmlRestoreSnapshot local, XmlBackupPayload incoming, RestoreMode mode,
        ImmutableArray<RestoreResolution> resolutions, PathRemapper paths, IReadOnlyCollection<WindowsAbsolutePath> protectedRoots)
    {
        var localCatalog = local.Payload.Catalog.Data;
        var localWorkspace = local.Payload.Workspace.Data;
        // Typed paths are remapped before the analysis; an individual path takes precedence over the rules.
        var remapped = XmlRestorePaths.Remap(incoming, localCatalog, paths, protectedRoots, resolutions);
        var analysis = XmlRestoreAnalyzer.Analyze(new(local.Payload, remapped.Incoming, mode, resolutions));

        // A projection runs only where the decisions before it hold: the catalog needs an analysis without catalog
        // conflicts, the workspace a whole analysis and a catalog result without conflicts.
        XmlCatalogProjection? catalog = null;
        XmlWorkspaceProjection? workspace = null;
        if (analysis.ConflictsOf(CatalogTarget).IsEmpty)
            catalog = mode == RestoreMode.Merge
                ? new XmlRestoreMerge().Merge(analysis, localCatalog, remapped.Incoming.Catalog.Data, local.History)
                : new XmlRestoreReplace().Replace(analysis, localCatalog, remapped.Incoming.Catalog.Data, local.History);
        if (!analysis.Blocked && catalog is { Conflicts.IsEmpty: true })
            workspace = new XmlRestoreWorkspace().Project(analysis, localWorkspace, remapped.Incoming.Workspace.Data, catalog.Candidate);

        var conflicts = new List<RestoreConflict>();
        conflicts.AddRange(remapped.Conflicts);
        conflicts.AddRange(analysis.Conflicts);
        if (catalog is not null)
        {
            conflicts.AddRange(catalog.Conflicts);
            conflicts.AddRange(XmlRestorePaths.Check(catalog.Candidate, localCatalog, protectedRoots));
            conflicts.AddRange(XmlRestoreFinal.Limits(catalog.Candidate));
        }
        if (workspace is not null)
        {
            conflicts.AddRange(workspace.Conflicts);
            conflicts.AddRange(XmlRestoreFinal.Limits(workspace.Candidate));
        }
        // One conflict per key, the first description in block order; then one deterministic order for the preview.
        var ordered = conflicts.DistinctBy(conflict => conflict.Key).OrderBy(conflict => conflict.Key.TargetId, StringComparer.Ordinal)
            .ThenBy(conflict => conflict.Key.Kind).ThenBy(conflict => conflict.Key.ItemId).ThenBy(conflict => conflict.Key.RelatedId ?? Guid.Empty)
            .ToImmutableArray();

        if (ordered.IsEmpty)
            XmlRestoreFinal.Verify(local, analysis, catalog ?? throw Inconsistent(), workspace ?? throw Inconsistent());

        var catalogConflicts = ordered.Where(conflict => conflict.Key.TargetId == CatalogTarget).ToImmutableArray();
        var workspaceConflicts = ordered.Where(conflict => conflict.Key.TargetId == WorkspaceTarget).ToImmutableArray();
        if (catalogConflicts.Length + workspaceConflicts.Length != ordered.Length) throw Inconsistent();
        bool blocked = !ordered.IsEmpty;
        var plan = new ComponentRestorePlan(
        [
            new(CatalogTarget, local.Catalog, XmlRestorePlanDocument.Catalog(mode, blocked, catalog, remapped),
                catalog?.Changes ?? [], catalogConflicts, XmlRestorePreview.Catalog(analysis, catalog, remapped, localCatalog)),
            new(WorkspaceTarget, local.Workspace, XmlRestorePlanDocument.Workspace(mode, blocked, workspace, catalog?.Candidate),
                workspace?.Changes ?? [], workspaceConflicts, XmlRestorePreview.Workspace(analysis, workspace))
        ], analysis.Map.Encode());
        return new(remapped, analysis, catalog, workspace, ordered, plan);
    }

    private static InvalidOperationException Inconsistent() => new("XmlRestorePlanInconsistent");
}

/// <summary>
/// Final validation of the whole result (D3.6). <see cref="Limits"/> turns exceeded totals into conflicts the user can read;
/// <see cref="Verify"/> runs on a plan without conflicts and proves its invariants. A failed invariant is a defect: the plan
/// fails with <c>XmlRestorePlan…</c>, never with a silent fix or a confirmable plan.
/// </summary>
internal static class XmlRestoreFinal
{
    private const string Code = "XmlRestorePlan";

    /// <summary>
    /// Totals of the result that no single decision can fix. The catalog stays within the payload budget of a portable
    /// backup, so the result can be exported again; the workspace within the stored size of <c>workspace.json</c>
    /// (the portable form estimates it, D4 checks the stored form again).
    /// </summary>
    internal static IEnumerable<RestoreConflict> Limits(XmlBackupCatalog? catalog)
    {
        if (catalog is null) yield break;
        long bytes = JsonSerializer.SerializeToUtf8Bytes(catalog, XmlBackupContract.Json).LongLength;
        if (bytes <= BackupLimits.PayloadBytes) yield break;
        var key = new ConflictKey(XmlIdentity.CatalogTarget, XmlIdentityIds.Derive(XmlItemKind.Feed, null, "catalog-size"),
            RestoreConflictKind.Reference);
        yield return new(key, $"Výsledný katalog by měl {Mebibytes(bytes)} MiB a překročil by limit zálohy " +
            $"{BackupLimits.PayloadBytes / (1024 * 1024)} MiB. Zvolte sloučení menšího rozsahu nebo nahrazení.");
    }

    internal static IEnumerable<RestoreConflict> Limits(XmlBackupWorkspace? workspace)
    {
        if (workspace is null) yield break;
        long bytes = JsonSerializer.SerializeToUtf8Bytes(workspace, XmlBackupContract.Json).LongLength;
        if (bytes <= XmlFeedExplorerBackup.WorkspaceLimit) yield break;
        var key = new ConflictKey(XmlIdentity.WorkspaceTarget, XmlIdentityIds.Derive(XmlItemKind.Workspace, null, "workspace-size"),
            RestoreConflictKind.Reference);
        yield return new(key, $"Výsledné nastavení by mělo {bytes / 1024} KiB a překročilo by limit " +
            $"{XmlFeedExplorerBackup.WorkspaceLimit / 1024} KiB. Ponechte místní předvolby nebo zvolte nahrazení.");
    }

    private static string Mebibytes(long bytes) =>
        (bytes / (1024.0 * 1024.0)).ToString("0.0", System.Globalization.CultureInfo.InvariantCulture).Replace('.', ',');

    internal static void Verify(XmlRestoreSnapshot local, XmlRestoreAnalysis analysis, XmlCatalogProjection catalog,
        XmlWorkspaceProjection workspace)
    {
        // Nothing is unresolved in a confirmable plan.
        Require(!analysis.Blocked && analysis.Map.Entries.All(entry => entry.Disposition != XmlDisposition.Unresolved));
        VerifyResult(local, catalog, workspace);
        var resets = workspace.Resets.Select(reset => (reset.Item, reset.Target)).ToHashSet();
        Require(analysis.Map.Resets.All(edge => resets.Contains((edge.From, edge.To))));
    }

    private static XmlRestoreGraph VerifyResult(XmlRestoreSnapshot local, XmlCatalogProjection catalog, XmlWorkspaceProjection workspace)
    {
        var before = local.Payload.Catalog.Data;
        var result = catalog.Candidate;

        // The whole result, catalog and workspace together: the domain validation of the portable model (identities, unique
        // keys, effective record keys, index policies with their revision and Overflow on key fields, workspace references
        // against the result catalog) and the reference closure of its graph.
        var payload = new XmlBackupPayload(result is null ? new(XmlBackupState.absent) : new(XmlBackupState.present, result),
            workspace.Candidate is null ? new(XmlBackupState.absent) : new(XmlBackupState.present, workspace.Candidate));
        try { XmlBackupValidation.Check(payload); }
        catch (Exception error) when (error is InvalidDataException or ArgumentException or InvalidOperationException or
            KeyNotFoundException or FormatException or OverflowException or NullReferenceException or RadimHub.XmlProcessing.XmlProcessingException)
        {
            throw new InvalidDataException(Code + "InvalidCandidate");
        }
        var graph = XmlRestoreGraph.Build(payload);
        Require(graph.Edges.All(edge => graph.Nodes.ContainsKey(edge.From) && graph.Nodes.ContainsKey(edge.To)));

        // Author revisions never change under their ID: a local revision in the result is the same revision in the same profile.
        var authored = (before?.MappingProfiles ?? []).SelectMany(profile => profile.Revisions.Select(revision => (profile.Id, revision)))
            .ToDictionary(pair => pair.revision.Id, pair => (Profile: pair.Id, Canonical: XmlRestoreGraph.Canonical(pair.revision)));
        foreach (var profile in result?.MappingProfiles ?? [])
            foreach (var revision in profile.Revisions)
                Require(!authored.TryGetValue(revision.Id, out var original) ||
                    (original.Profile == profile.Id && original.Canonical == XmlRestoreGraph.Canonical(revision)));

        // History: every removed item is listed with its local data and none of them has history; the protection of
        // current generations is exactly what the shared planner derives from the final catalog.
        var kinds = XmlCatalogRun.Kinds(before, result);
        var removed = kinds.Where(pair => pair.Value == RestoreChangeKind.Removed).Select(pair => pair.Key).ToHashSet();
        Require(removed.SetEquals(catalog.Removals.Select(removal => removal.Item)) &&
            catalog.Removals.All(removal => !removal.Blocked && removal.Dependencies.SequenceEqual(local.History.Of(removal.Item))));
        Require(Same(XmlGenerationPlanner.Plan(before, result, kinds, local.History), catalog.Protections));

        // No silent activation: what the restore adds or changes waits for local completion, confirmation or activation.
        var requirements = catalog.Requirements.ToHashSet();
        bool Requires(XmlLocalRequirementKind kind, XmlIdentity item) => requirements.Contains(new(kind, item));
        foreach (var (item, kind) in kinds.Where(pair => pair.Value is RestoreChangeKind.Added or RestoreChangeKind.Changed))
            Require(item.Kind switch
            {
                XmlItemKind.Source => Requires(XmlLocalRequirementKind.SourceCompletion, item),
                XmlItemKind.Revision => kind != RestoreChangeKind.Added || Requires(XmlLocalRequirementKind.RevisionConfirmation, item),
                XmlItemKind.Policy => Requires(XmlLocalRequirementKind.PolicyActivation, item),
                XmlItemKind.Feed => kind != RestoreChangeKind.Added || Requires(XmlLocalRequirementKind.PolicyActivation, XmlIdentity.Policy(item.Id)),
                _ => true
            });
        foreach (var item in removed.Where(item => item.Kind == XmlItemKind.Policy && result!.Feeds.Any(feed => feed.Id == item.Owner)))
            Require(Requires(XmlLocalRequirementKind.PolicyActivation, item));
        // A feed whose acquisition waits for local completion or evidence, and a policy of a revision that waits for
        // confirmation, stay paused until the local activation.
        var unconfirmed = catalog.Requirements.Where(requirement => requirement.Kind is XmlLocalRequirementKind.RevisionConfirmation or
            XmlLocalRequirementKind.EvidenceVerification).Select(requirement => requirement.Item.Id).ToHashSet();
        foreach (var feed in result?.Feeds ?? [])
        {
            bool pending = Requires(XmlLocalRequirementKind.FeedEvidence, new(XmlItemKind.Feed, feed.Id)) ||
                feed.Sources.Any(source => Requires(XmlLocalRequirementKind.SourceCompletion, new(XmlItemKind.Source, source.Id))) ||
                result!.UpdatePolicies.Any(entry => entry.Feed == feed.Id && entry.Policy.Definition.RevisionId is Guid revision &&
                    unconfirmed.Contains(revision));
            Require(!pending || Requires(XmlLocalRequirementKind.PolicyActivation, XmlIdentity.Policy(feed.Id)));
        }

        // No silent reset: every optional reference without a target in the result is reset by one listed reset of a
        // changed item; the workspace may list more (a local search field made ambiguous by copies).
        var changes = workspace.Changes.ToDictionary(change => change.ItemId, change => change.Kind);
        Require(workspace.Resets.All(reset => changes.GetValueOrDefault(reset.Item.ConflictId, RestoreChangeKind.Preserved) != RestoreChangeKind.Preserved));

        // Public HTTP of an imported image profile is never approved by the restore.
        var approvals = workspace.PublicHttpApprovals.ToHashSet();
        foreach (var profile in workspace.Candidate?.ImageProfiles ?? [])
        {
            var item = new XmlIdentity(XmlItemKind.ImageProfile, profile.Id);
            Require(!profile.RequiresPublicHttpApproval ||
                changes.GetValueOrDefault(item.ConflictId, RestoreChangeKind.Preserved) == RestoreChangeKind.Preserved || approvals.Contains(item));
        }
        return graph;
    }

    internal static void VerifyLive(XmlRestoreSnapshot local, RestoreMode mode, XmlCatalogCandidate catalog, XmlWorkspaceCandidate workspace,
        ImmutableArray<RestoreChange> workspaceChanges)
    {
        var projection = catalog.Projection;
        var result = projection.Candidate;
        var before = local.Payload.Catalog.Data;
        var afterWorkspace = workspace.Projection with { Changes = workspaceChanges };
        Require(catalog.Mode == mode && workspace.Mode == mode &&
            (before is null || result is not null) && (local.Payload.Workspace.Data is null || afterWorkspace.Candidate is not null));
        var graph = VerifyResult(local, projection, afterWorkspace);
        VerifyCatalogConditions(local, catalog, graph);
        Require(XmlRestoreWorkspace.WorkingFeed(afterWorkspace.Candidate, result) == workspace.WorkingFeed);
        Require(afterWorkspace.PublicHttpApprovals.All(item => (afterWorkspace.Candidate?.ImageProfiles ?? [])
            .Any(profile => profile.Id == item.Id && profile.RequiresPublicHttpApproval)));
        Require(afterWorkspace.Resets.All(reset => graph.Nodes.ContainsKey(reset.Item)));
    }

    internal static void VerifyCatalogWrite(XmlRestoreSnapshot local, XmlCatalogCandidate catalog)
    {
        var emptyWorkspace = new XmlWorkspaceProjection(null, [], [], [], []);
        var graph = VerifyResult(local, catalog.Projection, emptyWorkspace);
        VerifyCatalogConditions(local, catalog, graph);
    }

    private static void VerifyCatalogConditions(XmlRestoreSnapshot local, XmlCatalogCandidate catalog, XmlRestoreGraph graph)
    {
        var projection = catalog.Projection;
        var result = projection.Candidate;
        var before = local.Payload.Catalog.Data;
        var previous = XmlRestoreGraph.Build(new(local.Payload.Catalog, new(XmlBackupState.absent)));
        Require(graph.Nodes.Values.Where(node => node.Identity.Kind is XmlItemKind.Source or XmlItemKind.Profile)
            .All(node => !previous.Nodes.TryGetValue(node.Identity, out var original) || node.Parent == original.Parent));
        foreach (var node in graph.Nodes.Values.Where(node => node.Identity.Kind == XmlItemKind.Field))
            if (previous.Nodes.TryGetValue(node.Identity, out var original))
                Require(original.Meaning == node.Meaning &&
                    previous.From(node.Identity).SequenceEqual(graph.From(node.Identity)));
        Require(catalog.Mode != RestoreMode.Merge || projection.Removals.IsEmpty);
        Require(projection.Requirements.SequenceEqual(XmlCatalogRun.Requirements(before, result, XmlCatalogRun.Kinds(before, result))));
        Require(projection.Protections.All(protection => protection.State != XmlGenerationState.Building));

        foreach (var row in local.LocalState.Suspensions)
        {
            var kind = row.Kind switch
            {
                RestoreSuspensionKind.SourceCompletion => XmlItemKind.Source,
                RestoreSuspensionKind.RevisionConfirmation or RestoreSuspensionKind.EvidenceVerification => XmlItemKind.Revision,
                _ => XmlItemKind.Feed
            };
            Require(graph.Nodes.ContainsKey(new(kind, row.Item)));
        }
        foreach (var (feed, revision) in local.ProtectedOwners)
            Require(graph.Nodes.ContainsKey(new(XmlItemKind.Feed, feed)) &&
                (revision is null || graph.Nodes.ContainsKey(new(XmlItemKind.Revision, revision.Value))));

        var orders = projection.SourceOrders.ToDictionary(order => order.Feed.Id);
        var originalSources = (before?.Feeds ?? []).ToDictionary(feed => feed.Id, feed => feed.Sources.Select(source => source.Id).ToArray());
        foreach (var feed in result?.Feeds ?? [])
        {
            Guid[] prior = originalSources.GetValueOrDefault(feed.Id) ?? [];
            var after = feed.Sources.Select(source => source.Id).ToArray();
            if (!orders.Remove(feed.Id, out var order))
                Require(prior.SequenceEqual(after));
            else
                Require(order.Before.SequenceEqual(prior) && order.After.SequenceEqual(after) &&
                    (catalog.Mode == RestoreMode.Merge || order.Retained.IsEmpty) &&
                    order.Retained.SequenceEqual(prior.Where(order.Retained.Contains)) &&
                    (!prior.SequenceEqual(after) || !order.Retained.IsEmpty));
        }
        Require(orders.Count == 0);
    }

    private static bool Same(ImmutableArray<XmlGenerationProtection> expected, ImmutableArray<XmlGenerationProtection> actual) =>
        XmlRestorePlanDocument.Protections(expected).ToJsonString() == XmlRestorePlanDocument.Protections(actual).ToJsonString();

    private static void Require(bool condition)
    {
        if (!condition) throw new InvalidOperationException(Code + "Inconsistent");
    }
}

/// <summary>
/// Canonical candidate of each XML target (D3.6): canonical UTF-8 JSON with sorted object members, kept array order and the
/// difference between a missing part, null and an empty collection. The candidate is what the plan confirms and what the
/// coordinator hands to the application (D4), so every safety-relevant part of the plan lives in it and is bound by the
/// candidate hash of the confirmation, never only in the preview.
/// <list type="bullet">
/// <item>Catalog: the resulting portable catalog (<c>present</c> or <c>absent</c>: no catalog exists and none is created),
/// <c>sourceOrders</c>, <c>requirements</c>, <c>removals</c> with their local data, <c>protections</c> of current
/// generations and the remapped <c>paths</c>.</item>
/// <item>Workspace: the resulting portable workspace, the working feed named from the result catalog, every
/// <c>reset</c> and the <c>publicHttpApprovals</c>.</item>
/// </list>
/// Local permissions, secret references, confirmations and evidence are not part of the portable model and therefore never
/// part of a candidate; the application keeps them only for unchanged items. A plan with conflicts is <c>blocked</c> and
/// its candidate only a preview.
/// </summary>
internal static partial class XmlRestorePlanDocument
{
    internal const string Format = "radimhub.xmlfeedexplorer.restore-plan";

    internal static ImmutableArray<byte> Catalog(RestoreMode mode, bool blocked, XmlCatalogProjection? projection, XmlPathProjection paths)
    {
        var document = Header("catalog", mode, blocked, projection is not null);
        if (projection is not null)
        {
            document["catalog"] = Part(projection.Candidate);
            document["sourceOrders"] = Array(projection.SourceOrders, order => new JsonObject
            {
                ["after"] = Ids(order.After), ["before"] = Ids(order.Before), ["feed"] = Identity(order.Feed), ["retained"] = Ids(order.Retained)
            });
            document["requirements"] = Array(projection.Requirements, requirement => new JsonObject
            {
                ["item"] = Identity(requirement.Item), ["kind"] = requirement.Kind.ToString()
            });
            document["removals"] = Array(projection.Removals, removal => new JsonObject
            {
                ["blocked"] = removal.Blocked,
                ["dependencies"] = Array(removal.Dependencies, dependency => new JsonObject
                {
                    ["count"] = dependency.Count, ["kind"] = dependency.Kind.ToString()
                }),
                ["item"] = Identity(removal.Item)
            });
            document["protections"] = Protections(projection.Protections);
        }
        document["paths"] = Array(paths.Changes, change => new JsonObject
        {
            ["after"] = change.After, ["before"] = change.Before, ["individual"] = change.Individual, ["source"] = Identity(change.Source)
        });
        return Encode(document);
    }

    internal static ImmutableArray<byte> Workspace(RestoreMode mode, bool blocked, XmlWorkspaceProjection? projection, XmlBackupCatalog? catalog)
    {
        var document = Header("workspace", mode, blocked, projection is not null);
        if (projection is not null)
        {
            document["workspace"] = Part(projection.Candidate);
            document["workingFeed"] = XmlRestoreWorkspace.WorkingFeed(projection.Candidate, catalog) is { } feed
                ? new JsonObject { ["id"] = feed.Id.ToString("D"), ["name"] = feed.Name } : null;
            document["resets"] = Array(projection.Resets, reset => new JsonObject
            {
                ["item"] = Identity(reset.Item), ["neutral"] = reset.Neutral.ToString(), ["preference"] = reset.Preference,
                ["target"] = Identity(reset.Target)
            });
            document["publicHttpApprovals"] = Array(projection.PublicHttpApprovals, Identity);
        }
        return Encode(document);
    }

    internal static JsonArray Protections(ImmutableArray<XmlGenerationProtection> protections) => Array(protections, protection => new JsonObject
    {
        ["acquisition"] = protection.Acquisition?.ToString("D"),
        ["bodies"] = Ids(protection.Bodies),
        ["feed"] = Identity(protection.Feed),
        ["generation"] = protection.Generation.ToString("D"),
        ["reasons"] = new JsonArray([.. protection.Reasons.Select(reason => (JsonNode)JsonValue.Create(reason.ToString()))]),
        ["revision"] = protection.Revision?.ToString("D"),
        ["snapshots"] = new JsonArray([.. protection.Snapshots.Select(snapshot => (JsonNode)JsonValue.Create(snapshot))]),
        ["state"] = protection.State.ToString()
    });

    /// <summary>Reads a diagnostic preview, which may be blocked and have no projection.</summary>
    internal static JsonObject Read(ReadOnlySpan<byte> candidate)
    {
        var node = JsonNode.Parse(candidate, documentOptions: new()
            { MaxDepth = BackupLimits.JsonDepth, AllowDuplicateProperties = false }) as JsonObject;
        if (node is null || node["format"]?.GetValue<string>() != Format || node["version"]?.GetValue<int>() != 1)
            throw new InvalidDataException(XmlRestorePlanDocument.Format);
        return node;
    }

    private static JsonObject Header(string target, RestoreMode mode, bool blocked, bool projected) => new()
    {
        ["blocked"] = blocked, ["format"] = Format, ["mode"] = mode.ToString(), ["projected"] = projected, ["target"] = target,
        ["version"] = 1
    };

    private static JsonObject Part<T>(T? value) where T : class => value is null
        ? new JsonObject { ["state"] = nameof(XmlBackupState.absent) }
        : new JsonObject { ["data"] = XmlRestoreGraph.Node(value), ["state"] = nameof(XmlBackupState.present) };

    private static JsonObject Identity(XmlIdentity identity) => XmlIdentityMap.Identity(identity);

    private static JsonArray Ids(IEnumerable<Guid> ids) => new([.. ids.Select(id => (JsonNode)JsonValue.Create(id.ToString("D")))]);

    private static JsonArray Array<T>(IEnumerable<T> items, Func<T, JsonNode> encode) => new([.. items.Select(encode)]);

    private static ImmutableArray<byte> Encode(JsonObject document) =>
        [.. Encoding.UTF8.GetBytes(XmlRestoreGraph.Sorted(document)!.ToJsonString())];
}

/// <summary>
/// One of the two locally registered XML stores for the restore coordinator. Planning belongs to the component planner and
/// <see cref="ReadRevision"/> reads the same consistent snapshot. SPB-07D.4.3 adds the preparation the coordinator runs under
/// the restore gate before any write: <see cref="Preflight"/> and <see cref="DataDemands"/> for the capacity of the recovery
/// and data volumes, <see cref="CreateRecoveryCopy"/> and <see cref="VerifyRecoveryCopy"/>. None of them creates or changes
/// the catalog or the workspace. Catalog application can publish a new file from module staging or update an existing v15
/// catalog. Workspace application publishes the confirmed settings through DocumentFile. Recovery of published data follows in D4.6.
/// </summary>
internal sealed class XmlRestoreTarget : IRestoreTarget, IRestoreCapacity
{
    /// <summary>Reserve on the data volume of the catalog for SQLite (WAL index, checkpoint) beyond the estimate.</summary>
    internal const long CatalogDataReserve = 16L << 20;
    /// <summary>Initial size of a catalog the application would create, with its schema.</summary>
    internal const long NewCatalogBytes = 1L << 20;
    internal const long WorkspaceDataReserve = 1L << 20;

    private readonly XmlRestorePlanner _planner;

    internal XmlRestoreTarget(XmlRestorePlanner planner, string targetId)
    {
        _planner = planner;
        TargetId = targetId;
        StorageIdentity = targetId == XmlIdentity.CatalogTarget ? planner.CatalogPath : planner.WorkspacePath;
    }

    public string ComponentId => BackupComponentIds.XmlFeedExplorer;
    public string TargetId { get; }
    public string StorageIdentity { get; }
    private bool IsCatalog => TargetId == XmlIdentity.CatalogTarget;

    /// <summary>Test hooks: a stage of the copy and the free space seen by the copy itself.</summary>
    internal Action<CatalogCopyStage, string>? CopyStage { get; set; }
    internal Func<string, long>? CopyFreeSpace { get; set; }
    internal Action<XmlCatalogCommitPoint>? CommitCheckpoint { get; set; }
    internal Action<XmlCatalogCommitPoint>? RollbackCheckpoint { get; set; }
    internal Action<XmlFileRollbackPoint>? FileRollbackCheckpoint { get; set; }
    internal Action<Session>? BeforeRollbackWrite { get; set; }
    internal Action<XmlCatalogPublishPoint>? PublishCheckpoint { get; set; }
    internal Action<XmlWorkspacePublishPoint>? WorkspaceCheckpoint { get; set; }

    public TargetPreview Plan(BackupComponent input, RestoreMode mode, IReadOnlyList<RestoreResolution> resolutions, PathRemapper paths) =>
        throw new InvalidOperationException("XmlRestoreComponentPlan");

    public RestoreRevision ReadRevision()
    {
        RequireLocation();
        if (!IsCatalog) return XmlRestoreRevisions.Workspace(ReadWorkspace());
        var catalog = _planner.ReadCatalog(default, history: true);
        return catalog is null ? RestoreRevision.Missing : new(true, XmlRestoreRevisions.Catalog(catalog));
    }

    public RestoreRevision ExpectedRevision(ReadOnlyMemory<byte> candidate, Guid operationId)
    {
        if (IsCatalog) throw Pending();
        RequireLocation();
        var bytes = ReadWorkspace();
        return XmlWorkspaceApplication.Run(_planner, bytes, candidate, XmlRestoreRevisions.Workspace(bytes), null, default, null);
    }

    public RestoreRevision ExpectedRevision(ReadOnlyMemory<byte> candidate, RestoreRevision original, Guid operationId, CancellationToken token)
    {
        RequireLocation();
        return IsCatalog ? ApplyCatalog(candidate, original, null, operationId, token) :
            XmlWorkspaceApplication.Run(_planner, ReadWorkspace(), candidate, original, null, token, null);
    }

    public IDisposable? AcquireCoordination(RestoreRevision original)
    {
        if (!IsCatalog || !original.Exists) return null;
        RequireLocation();
        if (!File.Exists(_planner.CatalogPath)) throw new RestorePlanChangedException();
        return AcquireCatalogCoordination();
    }

    public IDisposable? AcquireApplyCoordination(ReadOnlyMemory<byte> candidate, RestoreRevision original)
    {
        if (!IsCatalog || original.Exists) return AcquireCoordination(original);
        if (XmlRestorePlanDocument.ReadCatalog(candidate).Projection.Candidate is null) return null;
        RequireLocation();
        return AcquireCatalogCoordination();
    }

    public IDisposable? AcquireRecoveryCoordination(RestoreRevision original, RestoreRevision expected)
    {
        if (!IsCatalog || !original.Exists && !expected.Exists) return null;
        RequireLocation();
        return AcquireCatalogCoordination();
    }

    public bool IsTransientRecoveryError(Exception error)
    {
        // InspectStandalone wraps SQLite failures and physical copy validation errors alike.
        if (error is InvalidDataException { Message: "CatalogCopyInvalid", InnerException: { } inner })
            error = inner;
        if (error is IOException { InnerException: System.ComponentModel.Win32Exception win32 })
            return win32.NativeErrorCode is 32 or 33 or 39 or 112 or 1224;
        if (error is IOException && (error.HResult & 0xFFFF) is 32 or 33 or 39 or 112 or 1224)
            return true;
        return error is Microsoft.Data.Sqlite.SqliteException sqlite &&
            (sqlite.SqliteErrorCode is 5 or 6 or 13 || sqlite.SqliteExtendedErrorCode == 1546);
    }

    private IDisposable AcquireCatalogCoordination()
    {
        var locks = new CatalogCoordination();
        try
        {
            foreach (string name in new[] { "updates.lock", "acquisition.lock", "index-writer.lock" })
            {
                string path = Path.Combine(_planner.StagingPath, name);
                LocalStoragePath.Require(path);
                Directory.CreateDirectory(_planner.StagingPath);
                locks.Acquire(path);
            }
            return locks;
        }
        catch
        {
            locks.Dispose();
            throw;
        }
    }

    private sealed class CatalogCoordination : IDisposable
    {
        private readonly Stack<FileStream> _locks = new();

        internal void Acquire(string path)
        {
            try { _locks.Push(new(path, FileMode.Open, FileAccess.ReadWrite, FileShare.None)); }
            catch (FileNotFoundException)
            {
                // A cold catalog can lack lock files. Own the exact new file and let Windows release it on close.
                _locks.Push(new(path, FileMode.CreateNew, FileAccess.ReadWrite, FileShare.None, 4096, FileOptions.DeleteOnClose));
            }
        }

        public void Dispose()
        {
            while (_locks.TryPop(out var held)) held.Dispose();
        }
    }

    /// <summary>
    /// Checks the candidate, the location and the writability of the live store and returns the bytes of its recovery copy.
    /// An existing catalog must be v15 with a marker that can still advance: the application binds its result to the marker.
    /// </summary>
    public long Preflight(ReadOnlyMemory<byte> candidate)
    {
        if (IsCatalog)
        {
            var confirmed = XmlRestorePlanDocument.ReadCatalog(candidate);
            RequireLocation();
            var state = CatalogCopy.ReadState(_planner.CatalogPath);
            if (state is null)
            {
                if (confirmed.Projection.Candidate is not null)
                {
                    LocalStoragePath.Require(_planner.CatalogRestoreStagingPath);
                    Probe(Path.GetDirectoryName(_planner.CatalogPath)!, null);
                }
                return 0;
            }
            if (state.Schema == FeedCatalog.LegacySchema)
                throw new XmlRestoreCatalogMigrationRequiredException();
            if (state.Schema != FeedCatalog.MarkerSchema || state.Marker is null)
                throw new InvalidOperationException("XmlRestoreCatalogMarkerRequired");
            if (state.Marker.Sequence == long.MaxValue) throw new InvalidOperationException("CatalogMarkerExhausted");
            Probe(Path.GetDirectoryName(_planner.CatalogPath)!, _planner.CatalogPath);
            return CatalogCopy.Required(state.DatabaseBytes);
        }
        _ = XmlRestorePlanDocument.ReadWorkspace(candidate);
        RequireLocation();
        var workspace = ReadWorkspace();
        Probe(Path.GetDirectoryName(_planner.WorkspacePath)!, workspace is null ? null : _planner.WorkspacePath);
        return workspace?.LongLength ?? 0;
    }

    /// <summary>
    /// Demands on the data volume. Catalog: the WAL of the application holds every page of the old and the new configuration
    /// once, doubled for B-tree and index pages, temporary files up to the candidate size, a new catalog's initial size and a
    /// reserve. Workspace: the temporary file and the replaced document next to the current one, and a reserve.
    /// </summary>
    public IReadOnlyList<CapacityDemand> DataDemands(ReadOnlyMemory<byte> candidate)
    {
        long length = candidate.Length;
        if (IsCatalog)
        {
            var state = CatalogCopy.ReadState(_planner.CatalogPath);
            if (state is null && XmlRestorePlanDocument.ReadCatalog(candidate).Projection.Candidate is null) return [];
            long configuration = state?.ConfigurationBytes ?? 0;
            return [new(_planner.CatalogPath, checked(2 * (configuration + length) + length + (state is null ? NewCatalogBytes : 0) +
                CatalogDataReserve))];
        }
        long existing = ReadWorkspace()?.LongLength ?? 0;
        return [new(_planner.WorkspacePath, checked(existing + 2 * length + WorkspaceDataReserve))];
    }

    /// <summary>
    /// Writes the recovery copy of the existing store into the new file <paramref name="path"/>: the committed catalog state
    /// with its WAL through SQLite <c>BackupDatabase</c>, or the exact workspace bytes. A missing store is never created.
    /// </summary>
    public void CreateRecoveryCopy(string path)
    {
        RequireLocation();
        if (IsCatalog)
        {
            FeedCatalog.CreateRecoveryCopy(_planner.CatalogPath, path, CopyFreeSpace, CopyStage);
            return;
        }
        var bytes = ReadWorkspace() ?? throw new IOException("XmlRestoreWorkspaceMissing");
        CopyStage?.Invoke(CatalogCopyStage.Claimed, path);
        RecoveryCopyFile.Write(path, bytes);
        CopyStage?.Invoke(CatalogCopyStage.Written, path);
    }

    /// <summary>
    /// Verifies a copy read-only against the whole original revision: for the catalog the database checks of
    /// <see cref="CatalogCopy.Inspect"/> and the stamp with schema, marker and content; for the workspace the exact bytes.
    /// </summary>
    public void VerifyRecoveryCopy(string path, RestoreRevision original)
    {
        if (!original.Exists) throw new InvalidDataException("XmlRecoveryCopyWithoutOriginal");
        string stamp;
        if (IsCatalog) stamp = XmlRestoreRevisions.Catalog(CatalogCopy.Inspect(path).Identity);
        else
        {
            using var file = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read);
            stamp = XmlRestoreRevisions.Workspace(XmlFeedExplorerBackup.ReadBytes(file)).Stamp;
        }
        if (stamp != original.Stamp) throw new InvalidDataException("XmlRecoveryCopyRevision");
    }

    public void Apply(ReadOnlyMemory<byte> candidate, RestoreRevision original, Guid operationId) => throw Pending();

    public void Apply(ReadOnlyMemory<byte> candidate, RestoreRevision original, RestoreRevision expected, Guid operationId, CancellationToken token)
    {
        ArgumentNullException.ThrowIfNull(expected);
        RequireLocation();
        if (IsCatalog)
            _ = ApplyCatalog(candidate, original, expected, operationId, token);
        else
            _ = XmlWorkspaceApplication.Run(_planner, ReadWorkspace(), candidate, original, expected, token, WorkspaceCheckpoint);
    }

    private RestoreRevision ApplyCatalog(ReadOnlyMemory<byte> candidate, RestoreRevision original, RestoreRevision? expected,
        Guid operationId, CancellationToken token) => original.Exists
        ? XmlCatalogApplication.Run(_planner.CatalogPath, candidate, original, operationId, expected, token, CommitCheckpoint)
        : XmlCatalogPublication.Run(_planner.CatalogPath, _planner.CatalogRestoreStagingPath, candidate, operationId, expected, token,
            PublishCheckpoint);

    public void RestoreOriginal(VerifiedRecoveryCopy? copy, RestoreRevision expected, RestoreRevision original)
    {
        RequireLocation();
        if (!IsCatalog)
        {
            XmlWorkspaceApplication.Rollback(_planner.WorkspacePath, copy, expected, original, FileRollbackCheckpoint);
            return;
        }
        if (!original.Exists)
        {
            XmlCatalogPublication.Detach(_planner.CatalogPath, _planner.DetachedCatalogPath, expected, FileRollbackCheckpoint);
            return;
        }
        if (copy is null) throw new InvalidDataException("XmlRestoreCatalogCopyRequired");
        FeedCatalog.RollbackRestore(_planner.CatalogPath, copy.Path,
            live => RequireRollbackRevision(live, expected), restored => RequireRollbackRevision(restored, original), BeforeRollbackWrite,
            () => RollbackCheckpoint?.Invoke(XmlCatalogCommitPoint.BeforeCommit),
            () => RollbackCheckpoint?.Invoke(XmlCatalogCommitPoint.AfterCommit));
    }

    public void VerifyRestoredOriginal(VerifiedRecoveryCopy copy, RestoreRevision original)
    {
        if (!IsCatalog) return;
        RequireLocation();
        try
        {
            FeedCatalog.VerifyRestoredCatalog(_planner.CatalogPath, copy.Path, live => RequireRollbackRevision(live, original));
        }
        catch (InvalidDataException error) when (error.Message == "CatalogRollbackUnexpectedDelta")
        {
            throw new RestoreEvidenceMismatchException("Řádky obnoveného katalogu neodpovídají ochranné kopii.");
        }
    }

    public void VerifyRollbackTarget(RestoreRevision expected, RestoreRevision original, Guid operationId)
    {
        if (IsCatalog && !original.Exists)
            XmlCatalogPublication.VerifyDetachment(_planner.CatalogPath, _planner.DetachedCatalogPath, operationId, expected);
    }

    public void VerifyRestoredAbsence(RestoreRevision expected, Guid operationId)
    {
        if (IsCatalog) XmlCatalogPublication.VerifyDetached(_planner.DetachedCatalogPath, operationId, expected);
    }

    private static void RequireRollbackRevision(CatalogConfigurationSnapshot catalog, RestoreRevision revision)
    {
        if (new RestoreRevision(true, XmlRestoreRevisions.Catalog(catalog)) != revision)
            throw new RestoreEvidenceMismatchException("Revize katalogu při návratu neodpovídá žurnálu.");
    }

    private void RequireLocation()
    {
        if (IsCatalog) LocalStoragePath.Require(_planner.CatalogPath, "-wal", "-shm", "-journal");
        else LocalStoragePath.Require(_planner.WorkspacePath, ".write.lock");
    }

    private byte[]? ReadWorkspace()
    {
        using var file = XmlFeedExplorerBackup.OpenExisting(_planner.WorkspacePath, FileShare.Read);
        return file is null ? null : XmlFeedExplorerBackup.ReadBytes(file);
    }

    /// <summary>Writability without changing data: a transient probe in an existing folder and a write handle on the file.</summary>
    private static void Probe(string directory, string? file)
    {
        if (Directory.Exists(directory))
        {
            string probe = Path.Combine(directory, $".restore-probe-{Guid.NewGuid():N}");
            using (new FileStream(probe, FileMode.CreateNew, FileAccess.ReadWrite, FileShare.None, 4096, FileOptions.DeleteOnClose)) { }
        }
        if (file is not null)
            using (new FileStream(file, FileMode.Open, FileAccess.ReadWrite, FileShare.ReadWrite)) { }
    }

    private static NotSupportedException Pending() => new("XmlRestoreApplicationPending");
}

/// <summary>
/// The planning participants of XML Feed Explorer: the component planner and its two targets, catalog before workspace.
/// Registered by the Shell's component composition (SPB-07D.5.4); production activation belongs to SPB-07E.
/// </summary>
public static class XmlFeedExplorerRestore
{
    /// <summary>
    /// The planner and the two targets over the module store <paramref name="directory"/>. <paramref name="protectedRoots"/>
    /// are the local stores of RadimHub that a restored source path may not read.
    /// </summary>
    public static (IComponentRestorePlanner Planner, IReadOnlyList<IRestoreTarget> Targets) Component(string directory,
        IEnumerable<string> protectedRoots)
    {
        var (planner, targets) = Create(directory, protectedRoots);
        return (planner, targets);
    }

    internal static (XmlRestorePlanner Planner, IRestoreTarget[] Targets) Create(string directory, IEnumerable<string> protectedRoots,
        Func<string, FileShare, FileStream?>? openExisting = null)
    {
        var planner = new XmlRestorePlanner(directory, protectedRoots, openExisting);
        return (planner, [new XmlRestoreTarget(planner, XmlIdentity.CatalogTarget), new XmlRestoreTarget(planner, XmlIdentity.WorkspaceTarget)]);
    }
}
