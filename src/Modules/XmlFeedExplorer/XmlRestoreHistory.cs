using System.Collections.Immutable;
using RadimHub.Restore;
using RadimHub.XmlFeeds;
using RadimHub.XmlProcessing;

namespace RadimHub.Modules.XmlFeedExplorer;

/// <summary>
/// Local history and evidence of catalog items (D3.4), built from one consistent read-only read of catalog v14:
/// the configuration and the history come from the same transaction (<see cref="FeedCatalog.ReadBackupSnapshot"/>).
/// <list type="bullet">
/// <item>Feed: generations in any state (their foreign key has no cascade), acquisitions, structures and monitor
/// events, update attempts, and the last success with its snapshot.</item>
/// <item>Revision: generations built with it, structural observations and comparisons evaluated with it, and its
/// local confirmation with evidence.</item>
/// <item>Semantic field, local binding and category: the generations of every revision that binds them, whose
/// indexed values and omissions refer to them.</item>
/// <item>Source: the download validator and local permissions (secret reference, network trust, approvals). They are
/// local state of the source, not history.</item>
/// </list>
/// Groups, schema groups, profiles and policies hold no history of their own; a profile's history is that of its
/// revisions. The operational journal (<c>WorkFiles</c>) names only stages and snapshot hashes and depends on no
/// catalog item; the drain of running work before an application belongs to D5.
/// </summary>
internal sealed class XmlHistoryDependencies : IXmlHistoryDependencies
{
    private readonly Dictionary<XmlIdentity, ImmutableArray<XmlHistoryDependency>> _items;
    private readonly Dictionary<Guid, ImmutableArray<XmlCurrentGeneration>> _generations;
    private readonly Dictionary<Guid, string> _snapshots;

    internal XmlHistoryDependencies(IEnumerable<(XmlIdentity Item, XmlHistoryKind Kind, long Count)> counts,
        IEnumerable<(Guid Feed, XmlCurrentGeneration Generation)> generations, IEnumerable<(Guid Feed, string Hash)> snapshots)
    {
        _items = counts.Where(count => count.Count > 0).GroupBy(count => count.Item).ToDictionary(group => group.Key,
            group => group.GroupBy(count => count.Kind).OrderBy(kind => kind.Key)
                .Select(kind => new XmlHistoryDependency(kind.Key, kind.Sum(count => count.Count))).ToImmutableArray());
        _generations = generations.GroupBy(item => item.Feed).ToDictionary(group => group.Key,
            group => group.Select(item => item.Generation).OrderBy(generation => generation.Id).ToImmutableArray());
        _snapshots = snapshots.ToDictionary(item => item.Feed, item => item.Hash);
    }

    /// <summary>No history: a missing catalog, or a plan without a local catalog.</summary>
    internal static IXmlHistoryDependencies None { get; } = new XmlHistoryDependencies([], [], []);

    public ImmutableArray<XmlHistoryDependency> Of(XmlIdentity identity) => _items.GetValueOrDefault(identity, []);

    public ImmutableArray<XmlCurrentGeneration> CurrentGenerations(Guid feed) => _generations.GetValueOrDefault(feed, []);

    public string? Snapshot(Guid feed) => _snapshots.GetValueOrDefault(feed);

    /// <summary>The view over one catalog read: its configuration and the history read in the same transaction.</summary>
    internal static XmlHistoryDependencies From(CatalogConfigurationSnapshot catalog)
    {
        var history = catalog.History ?? throw new InvalidOperationException("XmlRestoreHistoryMissing");
        var counts = new List<(XmlIdentity, XmlHistoryKind, long)>();
        var revisionGenerations = new Dictionary<Guid, long>();
        foreach (var row in history.Counts)
        {
            var feed = new XmlIdentity(XmlItemKind.Feed, row.Item);
            var revision = new XmlIdentity(XmlItemKind.Revision, row.Item);
            (XmlIdentity Item, XmlHistoryKind Kind) target = row.Kind switch
            {
                CatalogHistoryCount.FeedGenerations => (feed, XmlHistoryKind.Generation),
                CatalogHistoryCount.Acquisitions => (feed, XmlHistoryKind.Acquisition),
                CatalogHistoryCount.Structures or CatalogHistoryCount.MonitorEvents => (feed, XmlHistoryKind.Observation),
                CatalogHistoryCount.Attempts => (feed, XmlHistoryKind.Operation),
                CatalogHistoryCount.LastSuccess => (feed, XmlHistoryKind.Snapshot),
                CatalogHistoryCount.RevisionGenerations => (revision, XmlHistoryKind.Generation),
                CatalogHistoryCount.RevisionObservations or CatalogHistoryCount.RevisionComparisons => (revision, XmlHistoryKind.Observation),
                CatalogHistoryCount.Validators => (new XmlIdentity(XmlItemKind.Source, row.Item), XmlHistoryKind.Validator),
                _ => throw new InvalidDataException("XmlRestoreHistoryKind")
            };
            counts.Add((target.Item, target.Kind, row.Count));
            if (row.Kind == CatalogHistoryCount.RevisionGenerations) revisionGenerations[row.Item] = row.Count;
        }

        foreach (var source in catalog.Feeds.SelectMany(feed => feed.Sources))
            if (source.SecretId is not null || source.TrustNetwork || source.PublicHttp ||
                source.RedirectOrigins is { Length: > 0 } || source.TrustedAddresses is { Length: > 0 })
                counts.Add((new XmlIdentity(XmlItemKind.Source, source.Id), XmlHistoryKind.Permission, 1));

        // Indexed values and omissions of a generation refer to the bindings of its revision and their categories.
        var fields = catalog.Schema.Fields.ToDictionary(field => field.Id);
        foreach (var profile in catalog.MappingProfiles)
            foreach (var row in profile.Revisions)
            {
                var revision = row.Revision;
                if (revision.Confirmed is not null)
                    counts.Add((new XmlIdentity(XmlItemKind.Revision, revision.RevisionId), XmlHistoryKind.Confirmation, 1));
                if (!revisionGenerations.TryGetValue(revision.RevisionId, out long generations)) continue;
                foreach (var binding in revision.Plan.Fields)
                {
                    var field = fields.GetValueOrDefault(binding.FieldId);
                    counts.Add((field is null ? XmlIdentity.LocalBinding(profile.Id, binding.FieldId) : new XmlIdentity(XmlItemKind.Field, binding.FieldId),
                        XmlHistoryKind.Generation, generations));
                    if ((binding.Category ?? field?.Category) is { } category)
                        counts.Add((XmlIdentity.Category(category), XmlHistoryKind.Generation, generations));
                }
            }

        var current = history.Current.Select(generation => (generation.Feed, new XmlCurrentGeneration(generation.Id, generation.State switch
        {
            "Building" => XmlGenerationState.Building,
            "Ready" => XmlGenerationState.Ready,
            "Active" => XmlGenerationState.Active,
            _ => throw new InvalidDataException("XmlRestoreHistoryState")
        }, generation.Revision, generation.Hash, generation.Acquisition, [.. generation.Bodies.Order()])));
        return new(counts, current, history.Snapshots.Select(snapshot => (snapshot.Feed, snapshot.Hash)));
    }
}

/// <summary>
/// Plans the invalidation of current generations (D3.4), shared by merge and replace. A current generation of a feed
/// that stays in the result no longer indexes its configuration when the projection changes the feed's sources, their
/// order or fallback, the mapping revision of the index or a semantic field the revision binds, the effective record
/// keys, or the index definition and budgets. Only changes made by the restore count; presentation (names, groups,
/// interval, enablement) does not. Each such generation gets one <see cref="XmlGenerationProtection"/> with the
/// generations holding its shared bodies and the snapshots it needs: its own and the feed's last success, whose
/// evidence the application withdraws. A removed feed has no protection: removing its history is blocked.
/// </summary>
internal static class XmlGenerationPlanner
{
    // The domain default of a feed without an explicit policy (FeedCatalog.ReadPolicy).
    private static readonly UpdatePolicy DefaultPolicy = new(new IndexDefinition(IndexMode.Structural));

    internal static ImmutableArray<XmlGenerationProtection> Plan(XmlBackupCatalog? before, XmlBackupCatalog? after,
        IReadOnlyDictionary<XmlIdentity, RestoreChangeKind> kinds, IXmlHistoryDependencies history)
    {
        if (before is null || after is null) return [];
        var previous = before.Feeds.ToDictionary(feed => feed.Id);
        var protections = new List<XmlGenerationProtection>();
        foreach (var feed in after.Feeds.OrderBy(feed => feed.Id))
        {
            if (!previous.TryGetValue(feed.Id, out var old)) continue;
            var generations = history.CurrentGenerations(feed.Id);
            if (generations.IsEmpty) continue;
            var (oldPolicy, oldRevision) = Index(before, feed.Id);
            var (newPolicy, newRevision) = Index(after, feed.Id);
            var reasons = new SortedSet<XmlInvalidationReason>();
            if (old.Fallback != feed.Fallback || XmlRestoreGraph.Canonical(old.Sources) != XmlRestoreGraph.Canonical(feed.Sources))
                reasons.Add(XmlInvalidationReason.Source);
            if (oldPolicy.Definition.RevisionId != newPolicy.Definition.RevisionId || BindsChanged(newRevision, kinds))
                reasons.Add(XmlInvalidationReason.Mapping);
            if (Keys(oldPolicy, oldRevision) != Keys(newPolicy, newRevision)) reasons.Add(XmlInvalidationReason.RecordKeys);
            if (Definition(oldPolicy) != Definition(newPolicy)) reasons.Add(XmlInvalidationReason.IndexDefinition);
            string? success = history.Snapshot(feed.Id);
            foreach (var generation in generations)
            {
                var own = new SortedSet<XmlInvalidationReason>(reasons);
                // The generation may have been built with another revision than the policy names.
                if (generation.Revision is Guid built && built != newPolicy.Definition.RevisionId && BindsChanged(Revision(after, built), kinds))
                    own.Add(XmlInvalidationReason.Mapping);
                if (own.Count == 0) continue;
                protections.Add(new(new(XmlItemKind.Feed, feed.Id), generation.Id, generation.State, [.. own], generation.Revision,
                    generation.Acquisition, [.. generation.Bodies.Order()],
                    [.. new[] { generation.Snapshot, success }.OfType<string>().Distinct().Order(StringComparer.Ordinal)]));
            }
        }
        return [.. protections];
    }

    private static (UpdatePolicy Policy, XmlBackupRevision? Revision) Index(XmlBackupCatalog catalog, Guid feed)
    {
        var policy = catalog.UpdatePolicies.FirstOrDefault(entry => entry.Feed == feed)?.Policy ?? DefaultPolicy;
        return (policy, policy.Definition.RevisionId is Guid id ? Revision(catalog, id) : null);
    }

    private static XmlBackupRevision? Revision(XmlBackupCatalog catalog, Guid id) =>
        catalog.MappingProfiles.SelectMany(profile => profile.Revisions).FirstOrDefault(revision => revision.Id == id);

    // A semantic field bound by the revision changed its definition (presentation or requirement; its meaning
    // cannot change under one ID).
    private static bool BindsChanged(XmlBackupRevision? revision, IReadOnlyDictionary<XmlIdentity, RestoreChangeKind> kinds) =>
        revision is not null && revision.Plan.Fields.Any(binding => !revision.LocalFieldIds.Contains(binding.FieldId) &&
            kinds.GetValueOrDefault(new(XmlItemKind.Field, binding.FieldId), RestoreChangeKind.Preserved) != RestoreChangeKind.Preserved);

    private static string Keys(UpdatePolicy policy, XmlBackupRevision? revision) =>
        XmlRestoreGraph.Members(("keyFields", policy.Definition.KeyFields), ("recordKeys", revision?.RecordKeys));

    private static string Definition(UpdatePolicy policy) => XmlRestoreGraph.Members(
        ("definition", policy.Definition with { RevisionId = null, KeyFields = null }), ("budgets", policy.Budgets ?? new IndexBudgets()));
}
