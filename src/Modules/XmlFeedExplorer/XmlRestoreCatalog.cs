using System.Collections.Immutable;
using RadimHub.Restore;
using RadimHub.XmlFeeds;
using RadimHub.XmlProcessing;

namespace RadimHub.Modules.XmlFeedExplorer;

/// <summary>
/// Shared candidate construction of the catalog projections, merge (D3.3) and replace (D3.4). It only reads: the
/// candidate is built from the local catalog, the incoming catalog and the shared identity analysis.
/// <list type="bullet">
/// <item>New, copied and taken-over items get the identity, key and revision number of the identity map. Only their
/// references are remapped or retargeted by the map; every other setting stays as authored, including
/// <c>Overflow=null</c>, explicit Stop and Omit, the order of transforms, units and keys.</item>
/// <item>Local items in the result keep their own references and stay the same objects.</item>
/// <item>Domain rules that span several items become conflicts; a candidate without conflicts passes the domain
/// validation of the portable model and holds exactly the result graph of the analysis.</item>
/// <item>Removed local items are listed with their local data, and removing history is a conflict.</item>
/// <item>What the portable model cannot know is never assumed: it becomes an <see cref="XmlLocalRequirement"/> or an
/// <see cref="XmlGenerationProtection"/> for the application (D4).</item>
/// </list>
/// </summary>
internal abstract class XmlCatalogRun
{
    internal const int SourceLimit = 64;
    internal const int FieldLimit = 2048;
    internal const int SchemaGroupLimit = 256;
    protected const string Target = XmlIdentity.CatalogTarget;

    private readonly string _code;
    // The incoming reference behind each remapped reference of an imported item, to name conflicts as the
    // analysis does.
    private readonly Dictionary<(XmlIdentity Item, XmlIdentity Result), XmlIdentity> _originals = [];
    private readonly Dictionary<ConflictKey, RestoreConflict> _conflicts = [];

    protected XmlCatalogRun(string code, XmlRestoreAnalysis analysis, XmlBackupCatalog? local, XmlBackupCatalog incoming,
        IXmlHistoryDependencies history)
    {
        _code = code;
        Analysis = analysis;
        Local = local;
        Incoming = incoming;
        History = history;
        string inconsistent = code + "Inconsistent";
        Categories = new(inconsistent);
        SchemaGroups = new(inconsistent);
        Fields = new(inconsistent);
        Groups = new(inconsistent);
        Feeds = new(inconsistent);
        Sources = new(inconsistent);
        Profiles = new(inconsistent);
        Revisions = new(inconsistent);
        Policies = new(inconsistent);
    }

    protected XmlRestoreAnalysis Analysis { get; }
    protected XmlBackupCatalog? Local { get; }
    protected XmlBackupCatalog Incoming { get; }
    protected IXmlHistoryDependencies History { get; }

    protected Store<SemanticCategory> Categories { get; }
    protected Store<SemanticGroup> SchemaGroups { get; }
    protected Store<SemanticField> Fields { get; }
    protected Store<FeedGroup> Groups { get; }
    protected Store<XmlBackupFeed> Feeds { get; }
    protected Store<XmlBackupSource> Sources { get; }
    protected Store<Guid> Profiles { get; }
    protected Store<(Guid Profile, XmlBackupRevision Revision)> Revisions { get; }
    protected Store<PolicyEntry> Policies { get; }

    // Source order per feed: the local order, the result order and the local sources a merge keeps behind incoming ones.
    protected Dictionary<XmlIdentity, List<XmlIdentity>> LocalLists { get; } = [];
    protected Dictionary<XmlIdentity, List<XmlIdentity>> Lists { get; } = [];
    protected Dictionary<XmlIdentity, List<XmlIdentity>> Retained { get; } = [];

    // Results of new, copied and taken-over items.
    protected HashSet<XmlIdentity> Imported { get; } = [];

    protected string Failure(string reason) => _code + reason;

    /// <summary>Whether the projection may remove local items (a replace); a merge never does.</summary>
    protected abstract bool Removes { get; }

    /// <summary>Fills the stores: local items and the incoming items by the map, in the result order.</summary>
    protected abstract void Build();

    /// <summary>Lists the sources of an imported feed.</summary>
    protected abstract void List(XmlBackupFeed feed, XmlIdentityMapEntry entry, List<XmlIdentity> listed);

    /// <summary>Places the local item behind an entry that does not import content (equal, earlier copy, kept).</summary>
    protected virtual void Keep(XmlIdentityMapEntry entry) { }

    /// <summary>Invariants on local items that no decision can change.</summary>
    protected abstract void GuardLocal();

    // Preconditions shared by both projections: the mode, an analysis without catalog conflicts and the parts the
    // analysis was computed from.
    internal static void Check(string code, RestoreMode mode, XmlRestoreAnalysis analysis, XmlBackupCatalog? local,
        XmlBackupCatalog? incoming, IXmlHistoryDependencies history)
    {
        ArgumentNullException.ThrowIfNull(analysis);
        ArgumentNullException.ThrowIfNull(history);
        if (analysis.Mode != mode) throw new InvalidOperationException(code + "Mode");
        if (!analysis.ConflictsOf(Target).IsEmpty) throw new InvalidOperationException(code + "Blocked");
        if ((incoming is null) != analysis.IsAbsent(Target) || !Matches(analysis.Local, local) || !Matches(analysis.Incoming, incoming))
            throw new InvalidOperationException(code + "Mismatch");
    }

    // An absent part carries no content: the local catalog stays as it is, and a missing one stays missing.
    internal static XmlCatalogProjection Unchanged(XmlRestoreAnalysis analysis, XmlBackupCatalog? local) =>
        new(local, Changes(analysis.Local, Graph(local), out _), [], [], [], [], []);

    internal static XmlRestoreGraph Graph(XmlBackupCatalog? catalog) => XmlRestoreGraph.Build(new(
        catalog is null ? new(XmlBackupState.absent) : new(XmlBackupState.present, catalog), new(XmlBackupState.absent)));

    private static IEnumerable<XmlIdentity> CatalogItems(XmlRestoreGraph graph) =>
        graph.Nodes.Values.Where(node => node.Identity.TargetId == Target && !node.BuiltIn).Select(node => node.Identity);

    private static bool Matches(XmlRestoreGraph graph, XmlBackupCatalog? catalog)
    {
        var built = Graph(catalog);
        return CatalogItems(graph).SequenceEqual(CatalogItems(built)) &&
            CatalogItems(built).All(identity => XmlRestoreNode.Same(graph, built, identity));
    }

    /// <summary>Change kind of every catalog item between two catalogs, as the projections compute it.</summary>
    internal static Dictionary<XmlIdentity, RestoreChangeKind> Kinds(XmlBackupCatalog? before, XmlBackupCatalog? after)
    {
        Changes(Graph(before), Graph(after), out var kinds);
        return kinds;
    }

    // Changes against the local catalog, one per item in planning order.
    private static ImmutableArray<RestoreChange> Changes(XmlRestoreGraph before, XmlRestoreGraph after,
        out Dictionary<XmlIdentity, RestoreChangeKind> kinds)
    {
        kinds = [];
        var changes = ImmutableArray.CreateBuilder<RestoreChange>();
        foreach (var identity in CatalogItems(before).Union(CatalogItems(after)).Order(XmlRestoreGraph.Order))
        {
            before.Nodes.TryGetValue(identity, out var original);
            after.Nodes.TryGetValue(identity, out var result);
            var kind = original is null ? RestoreChangeKind.Added
                : result is null ? RestoreChangeKind.Removed
                : XmlRestoreNode.Same(before, after, identity) ? RestoreChangeKind.Preserved : RestoreChangeKind.Changed;
            kinds[identity] = kind;
            changes.Add(new(identity.ConflictId, kind, original?.Name, result?.Name));
        }
        return changes.ToImmutable();
    }

    private static bool Invalid(Exception error) => error is InvalidDataException or ArgumentException or InvalidOperationException or
        XmlProcessingException or KeyNotFoundException or FormatException or OverflowException or NullReferenceException;

    internal XmlCatalogProjection Project()
    {
        Build();
        var candidate = Assemble();
        Guard();
        Validate(candidate);
        var after = Graph(candidate);
        var changes = Changes(Analysis.Local, after, out var kinds);
        if (!Removes && kinds.ContainsValue(RestoreChangeKind.Removed)) throw new InvalidOperationException(Failure("Removed"));
        var removals = Removals(kinds);
        var conflicts = _conflicts.Values.OrderBy(c => c.Key.Kind).ThenBy(c => c.Key.ItemId)
            .ThenBy(c => c.Key.RelatedId ?? Guid.Empty).ToImmutableArray();
        if (conflicts.IsEmpty) Verify(candidate, after);
        return new(candidate, changes, conflicts, Orders(), Requirements(Local, candidate, kinds), removals,
            XmlGenerationPlanner.Plan(Local, candidate, kinds, History));
    }

    // The entry of an incoming item whose content becomes part of the candidate: new, copied or taken over.
    // Equal items, earlier copies and kept items are local items in the result; excluded items add nothing.
    private XmlIdentityMapEntry? Take(XmlIdentity item)
    {
        var entry = Analysis.Map.Find(item) ?? throw new InvalidOperationException(Failure("Inconsistent"));
        if (entry.Disposition == XmlDisposition.Unresolved) throw new InvalidOperationException(Failure("Blocked"));
        if (entry.Disposition is XmlDisposition.New or XmlDisposition.Copy or XmlDisposition.UseIncoming)
        {
            Imported.Add(entry.Result);
            return entry;
        }
        if (entry.Disposition != XmlDisposition.Excluded) Keep(entry);
        return null;
    }

    // One reference of an imported item, remapped and retargeted by the map.
    private XmlIdentity Ref(XmlIdentity from, XmlIdentity item, XmlIdentity reference)
    {
        var result = Analysis.Map.Resolve(from, reference);
        _originals.TryAdd((item, result), reference);
        return result;
    }

    private XmlIdentity Original(XmlIdentity item, XmlIdentity result) => _originals.GetValueOrDefault((item, result)) ?? result;

    /// <summary>Takes the incoming items in incoming order: owners before what they own, policies last.</summary>
    protected void Import()
    {
        var schema = Incoming.SemanticSchema;
        foreach (var category in schema.Categories)
            if (Take(XmlIdentity.Category(category.Key)) is { } entry)
                Categories.Set(entry.Result, category with { Key = entry.Result.Key! });
        foreach (var group in schema.Groups)
            if (Take(new(XmlItemKind.SchemaGroup, group.Id)) is { } entry)
                SchemaGroups.Set(entry.Result, group with { Id = entry.Result.Id });
        foreach (var field in schema.Fields)
        {
            var from = new XmlIdentity(XmlItemKind.Field, field.Id);
            if (Take(from) is not { } entry) continue;
            var item = entry.Result;
            Fields.Set(item, field with
            {
                Id = item.Id,
                Key = entry.Name ?? field.Key,
                Group = Ref(from, item, new(XmlItemKind.SchemaGroup, field.Group)).Id,
                Category = Ref(from, item, XmlIdentity.Category(field.Category)).Key!,
                Previous = field.Previous is Guid previous ? Ref(from, item, new(XmlItemKind.Field, previous)).Id : null
            });
        }
        foreach (var group in Incoming.Groups)
            if (Take(new(XmlItemKind.Group, group.Id)) is { } entry)
                Groups.Set(entry.Result, group with { Id = entry.Result.Id });
        foreach (var feed in Incoming.Feeds) ImportFeed(feed);

        var owners = new Dictionary<Guid, (Guid Profile, XmlBackupRevision Revision)>();
        foreach (var profile in Incoming.MappingProfiles)
        {
            var from = new XmlIdentity(XmlItemKind.Profile, profile.Id);
            if (Take(from) is { } entry) Profiles.Set(entry.Result, Ref(from, entry.Result, new(XmlItemKind.Feed, profile.Feed)).Id);
            foreach (var revision in profile.Revisions)
            {
                owners[revision.Id] = (profile.Id, revision);
                ImportRevision(profile.Id, revision);
            }
        }
        foreach (var policy in Incoming.UpdatePolicies) ImportPolicy(policy, owners);
    }

    private void ImportFeed(XmlBackupFeed feed)
    {
        // Sources are decided on their own: a source may be taken over under a feed that stays as it is.
        foreach (var source in feed.Sources)
            if (Take(new(XmlItemKind.Source, source.Id)) is { } sourceEntry)
                Sources.Set(sourceEntry.Result, source with { Id = sourceEntry.Result.Id });
        var from = new XmlIdentity(XmlItemKind.Feed, feed.Id);
        if (Take(from) is not { } entry) return;
        var item = entry.Result;
        var listed = feed.Sources.Select(source => Ref(from, item, new(XmlItemKind.Source, source.Id))).ToList();
        Feeds.Set(item, feed with { Id = item.Id, Groups = [.. feed.Groups.Select(group => Ref(from, item, new(XmlItemKind.Group, group)).Id)] });
        List(feed, entry, listed);
    }

    private void ImportRevision(Guid profile, XmlBackupRevision revision)
    {
        var from = new XmlIdentity(XmlItemKind.Revision, revision.Id);
        if (Take(from) is not { } entry) return;
        var item = entry.Result;
        var localIds = revision.LocalFieldIds.ToHashSet();
        XmlIdentity Binding(Guid field) => localIds.Contains(field)
            ? XmlIdentity.LocalBinding(profile, field) : new(XmlItemKind.Field, field);
        Guid Bound(Guid field) => Ref(from, item, Binding(field)).Id;
        // Only references change; every other binding setting stays as authored.
        var plan = revision.Plan with
        {
            Fields = [.. revision.Plan.Fields.Select(binding => binding with
            {
                FieldId = Bound(binding.FieldId),
                Category = binding.Category is { } category ? Ref(from, item, XmlIdentity.Category(category)).Key : null
            })]
        };
        var owner = Ref(from, item, new(XmlItemKind.Profile, profile));
        Revisions.Set(item, (owner.Id, revision with
        {
            Id = item.Id,
            Number = entry.Number ?? revision.Number,
            Plan = plan,
            RecordKeys = revision.RecordKeys is null ? null : [.. revision.RecordKeys.Select(Bound)],
            LocalFieldIds = [.. revision.LocalFieldIds.Select(Bound).Distinct()]
        }));
    }

    private void ImportPolicy(PolicyEntry policy, Dictionary<Guid, (Guid Profile, XmlBackupRevision Revision)> owners)
    {
        var from = XmlIdentity.Policy(policy.Feed);
        if (Take(from) is not { } entry) return;
        var item = entry.Result;
        var index = policy.Policy.Definition;
        var owned = index.RevisionId is Guid owning && owners.TryGetValue(owning, out var found) ? found : default;
        var localIds = owned.Revision?.LocalFieldIds.ToHashSet() ?? [];
        Guid Bound(Guid field) => Ref(from, item, localIds.Contains(field)
            ? XmlIdentity.LocalBinding(owned.Profile, field) : new(XmlItemKind.Field, field)).Id;
        // The requested configuration (triggers, automation, retention) stays as authored; activation is local.
        Policies.Set(item, new(item.Id, policy.Policy with
        {
            Definition = index with
            {
                RevisionId = index.RevisionId is Guid revision ? Ref(from, item, new(XmlItemKind.Revision, revision)).Id : null,
                Fields = index.Fields is null ? null : [.. index.Fields.Select(Bound)],
                KeyFields = index.KeyFields is null ? null : [.. index.KeyFields.Select(Bound)]
            }
        }));
    }

    // Items in store order. Revisions are ordered by number.
    private XmlBackupCatalog Assemble()
    {
        var revisions = Revisions.Values.GroupBy(value => value.Profile).ToDictionary(group => group.Key,
            group => group.Select(value => value.Revision).OrderBy(revision => revision.Number).ThenBy(revision => revision.Id).ToArray());
        return new(
            [.. Groups.Values],
            [.. Feeds.Items.Select(item => Listed(item.Value, [.. Lists[item.Key].Select(Sources.Get)]))],
            new([.. Categories.Values], [.. SchemaGroups.Values], [.. Fields.Values]),
            [.. Profiles.Items.Select(item => new XmlBackupProfile(item.Key.Id, item.Value, revisions.GetValueOrDefault(item.Key.Id, [])))],
            [.. Policies.Values]);
    }

    // A feed whose sources are the same objects stays the same object.
    private static XmlBackupFeed Listed(XmlBackupFeed feed, XmlBackupSource[] sources) =>
        feed.Sources.Length == sources.Length && feed.Sources.Zip(sources).All(pair => ReferenceEquals(pair.First, pair.Second))
            ? feed : feed with { Sources = sources };

    // Every source in the result is listed by exactly one feed, once.
    private void Guard()
    {
        var listed = Lists.Values.SelectMany(list => list).ToList();
        if (listed.Count != listed.Distinct().Count() || !listed.ToHashSet().SetEquals(Sources.Keys))
            throw new InvalidOperationException(Failure("Inconsistent"));
        GuardLocal();
    }

    protected void Conflict(ConflictKey key, string description) => _conflicts.TryAdd(key, new(key, description));

    private void Limit(XmlItemKind kind, int count, int limit, string label)
    {
        if (count <= limit) return;
        var key = new ConflictKey(Target, XmlIdentityIds.Derive(kind, null, "schema"), RestoreConflictKind.Reference);
        Conflict(key, $"Výsledné sémantické schéma by mělo {count} {label}, limit je {limit}. Zvolte sloučení menšího rozsahu nebo ponechte místní položky.");
    }

    private void Conflict(XmlIdentity item, XmlIdentity related, string description) =>
        Conflict(new ConflictKey(Target, item.ConflictId, RestoreConflictKind.Reference, related.ConflictId), description);

    // Domain rules that depend on several items of the result. A conflict names the imported item that breaks
    // the rule; where a taken-over item breaks a local item, it names the taken-over item.
    private void Validate(XmlBackupCatalog candidate)
    {
        foreach (var feed in candidate.Feeds.Where(feed => feed.Sources.Length > SourceLimit))
            Conflict(new ConflictKey(Target, feed.Id, RestoreConflictKind.Reference),
                "Výsledný feed by měl víc zdrojů, než je povoleno.");
        // Totals of the schema have no item to decide on; the conflict has no choice and names the limit.
        Limit(XmlItemKind.Field, candidate.SemanticSchema.Fields.Length, FieldLimit, "sémantických polí");
        Limit(XmlItemKind.SchemaGroup, candidate.SemanticSchema.Groups.Length, SchemaGroupLimit, "skupin sémantického schématu");

        var fields = candidate.SemanticSchema.Fields.ToDictionary(field => field.Id);
        foreach (var profile in candidate.MappingProfiles)
            foreach (var revision in profile.Revisions)
            {
                var item = new XmlIdentity(XmlItemKind.Revision, revision.Id);
                var localIds = revision.LocalFieldIds.ToHashSet();
                foreach (var binding in revision.Plan.Fields.Where(binding => !localIds.Contains(binding.FieldId)))
                {
                    if (!fields.TryGetValue(binding.FieldId, out var field) ||
                        (field.Accepts(binding) && (binding.Parameters is null || field.Key == "parameters"))) continue;
                    var bound = new XmlIdentity(XmlItemKind.Field, field.Id);
                    if (Imported.Contains(item)) Conflict(item, Original(item, bound), "Vazba revize neodpovídá definici pole ve výsledku.");
                    else Conflict(bound, item, "Převzatá definice pole neodpovídá vazbě místní revize.");
                }
            }

        foreach (var field in candidate.SemanticSchema.Fields)
        {
            if (field.Previous is not Guid previous || !fields.TryGetValue(previous, out var prior) || prior.Archived) continue;
            var item = new XmlIdentity(XmlItemKind.Field, field.Id);
            var predecessor = new XmlIdentity(XmlItemKind.Field, previous);
            if (Imported.Contains(item)) Conflict(item, Original(item, predecessor), "Předchůdce pole není ve výsledku archivovaný.");
            else Conflict(predecessor, item, "Převzatý předchůdce místního pole není archivovaný.");
        }

        var revisions = candidate.MappingProfiles.SelectMany(profile => profile.Revisions.Select(revision => (profile.Feed, revision)))
            .ToDictionary(pair => pair.revision.Id, pair => (pair.Feed, pair.revision));
        foreach (var policy in candidate.UpdatePolicies)
        {
            var item = XmlIdentity.Policy(policy.Feed);
            if (!Imported.Contains(item) || policy.Policy.Definition.RevisionId is not Guid revision || !revisions.ContainsKey(revision)) continue;
            try { XmlBackupValidation.CheckPolicy(policy, revisions); }
            catch (Exception error) when (Invalid(error))
            {
                Conflict(item, Original(item, new(XmlItemKind.Revision, revision)), "Politika není platná pro revizi ve výsledku.");
            }
        }
    }

    // Every removed local item is listed with its local data. Removing history (generations, acquisitions,
    // observations, attempts, the last success or a local confirmation) would orphan or delete it: the removal
    // is a conflict without a choice that allows it, and the dependencies are never removed to let it pass.
    private ImmutableArray<XmlRemoval> Removals(Dictionary<XmlIdentity, RestoreChangeKind> kinds)
    {
        var removals = ImmutableArray.CreateBuilder<XmlRemoval>();
        foreach (var item in kinds.Where(pair => pair.Value == RestoreChangeKind.Removed).Select(pair => pair.Key).Order(XmlRestoreGraph.Order))
        {
            var removal = new XmlRemoval(item, History.Of(item));
            removals.Add(removal);
            if (!removal.Blocked) continue;
            string counts = string.Join(", ", removal.Dependencies.Where(dependency => dependency.Blocking)
                .Select(dependency => $"{Label(dependency.Kind)}: {dependency.Count}"));
            Conflict(new ConflictKey(Target, item.ConflictId, RestoreConflictKind.Reference),
                $"Položka má místní historii ({counts}). Nahrazení ji neodstraní ani nesmaže její historii. Použijte sloučení.");
        }
        return removals.ToImmutable();

        static string Label(XmlHistoryKind kind) => kind switch
        {
            XmlHistoryKind.Generation => "generace",
            XmlHistoryKind.Acquisition => "akvizice",
            XmlHistoryKind.Snapshot => "snapshot a poslední úspěch",
            XmlHistoryKind.Observation => "strukturální pozorování",
            XmlHistoryKind.Operation => "provozní záznamy",
            XmlHistoryKind.Confirmation => "místní potvrzení",
            _ => kind.ToString()
        };
    }

    // A candidate without conflicts must pass the domain validation of the portable model and hold exactly the
    // result graph of the analysis. Local bindings follow from revisions; the local sources a merge keeps under a
    // feed taken over are listed on top of the analysed result. Failing either is a defect, never a silent fix. A
    // total limit of the schema (fields, groups) exceeded by the result ends with the validation code too.
    private void Verify(XmlBackupCatalog candidate, XmlRestoreGraph after)
    {
        try { XmlBackupValidation.Check(new(new(XmlBackupState.present, candidate), new(XmlBackupState.absent))); }
        catch (Exception error) when (Invalid(error)) { throw new InvalidDataException(Failure("InvalidCandidate")); }

        var result = Analysis.Result;
        bool Compared(XmlIdentity identity) => identity.TargetId == Target && identity.Kind != XmlItemKind.LocalBinding;
        static bool Owned(XmlRestoreEdge edge) => edge.Kind != XmlReferenceKind.Contains;
        var expected = result.Nodes.Keys.Where(Compared).ToArray();
        if (!expected.SequenceEqual(after.Nodes.Keys.Where(Compared)) ||
            !after.Nodes.Keys.Where(identity => identity.Kind == XmlItemKind.LocalBinding).All(result.Nodes.ContainsKey) ||
            expected.Any(identity => !result.From(identity).Where(Owned).ToHashSet().SetEquals(after.From(identity).Where(Owned)) ||
                !result.From(identity).Where(edge => !Owned(edge)).All(after.From(identity).Contains)))
            throw new InvalidOperationException(Failure("Inconsistent"));
    }

    // Every feed whose order changes or that keeps local sources the incoming feed omits, even in the same order.
    private ImmutableArray<XmlSourceOrder> Orders() =>
    [
        .. Feeds.Keys.Where(feed => !Lists[feed].SequenceEqual(LocalLists.GetValueOrDefault(feed) ?? []) ||
                Retained.GetValueOrDefault(feed) is { Count: > 0 })
            .Select(feed => new XmlSourceOrder(feed,
                [.. (LocalLists.GetValueOrDefault(feed) ?? []).Select(source => source.Id)],
                [.. Lists[feed].Select(source => source.Id)],
                [.. (Retained.GetValueOrDefault(feed) ?? []).Select(source => source.Id)]))
    ];

    // Local state stays only with local items the projection leaves unchanged. Everything new, copied or changed
    // waits for local completion, confirmation or activation, and so does the policy of every affected feed,
    // including a feed whose explicit policy is removed and falls back to the domain default.
    internal static ImmutableArray<XmlLocalRequirement> Requirements(XmlBackupCatalog? local, XmlBackupCatalog? candidate,
        Dictionary<XmlIdentity, RestoreChangeKind> kinds)
    {
        if (candidate is null) return [];
        var requirements = new HashSet<XmlLocalRequirement>();
        bool Changed(XmlIdentity identity) => kinds.GetValueOrDefault(identity, RestoreChangeKind.Preserved) is
            RestoreChangeKind.Added or RestoreChangeKind.Changed;
        bool Touched(XmlIdentity identity) => kinds.GetValueOrDefault(identity, RestoreChangeKind.Preserved) != RestoreChangeKind.Preserved;
        var localFeeds = local?.Feeds.ToDictionary(feed => feed.Id) ?? [];
        var pending = new HashSet<Guid>();
        foreach (var feed in candidate.Feeds)
        {
            var identity = new XmlIdentity(XmlItemKind.Feed, feed.Id);
            bool affected = !localFeeds.TryGetValue(feed.Id, out var before);
            foreach (var source in feed.Sources.Select(source => new XmlIdentity(XmlItemKind.Source, source.Id)).Where(Changed))
            {
                requirements.Add(new(XmlLocalRequirementKind.SourceCompletion, source));
                affected = true;
            }
            if (before is not null && (affected || Acquisition(before) != Acquisition(feed)))
            {
                requirements.Add(new(XmlLocalRequirementKind.FeedEvidence, identity));
                affected = true;
            }
            if (affected) pending.Add(feed.Id);
        }

        var unconfirmed = new HashSet<Guid>();
        foreach (var profile in candidate.MappingProfiles)
            foreach (var revision in profile.Revisions)
            {
                var identity = new XmlIdentity(XmlItemKind.Revision, revision.Id);
                var localIds = revision.LocalFieldIds.ToHashSet();
                if (kinds[identity] == RestoreChangeKind.Added)
                    requirements.Add(new(XmlLocalRequirementKind.RevisionConfirmation, identity));
                else if (pending.Contains(profile.Feed) || revision.Plan.Fields.Any(binding =>
                    !localIds.Contains(binding.FieldId) && Changed(new(XmlItemKind.Field, binding.FieldId))))
                    requirements.Add(new(XmlLocalRequirementKind.EvidenceVerification, identity));
                else continue;
                unconfirmed.Add(revision.Id);
            }

        var policies = candidate.UpdatePolicies.ToDictionary(policy => policy.Feed);
        foreach (var feed in candidate.Feeds)
        {
            var identity = XmlIdentity.Policy(feed.Id);
            if (pending.Contains(feed.Id) || Touched(identity) || (policies.TryGetValue(feed.Id, out var policy) &&
                policy.Policy.Definition.RevisionId is Guid revision && unconfirmed.Contains(revision)))
                requirements.Add(new(XmlLocalRequirementKind.PolicyActivation, identity));
        }
        return [.. requirements.OrderBy(requirement => requirement.Item, XmlRestoreGraph.Order).ThenBy(requirement => requirement.Kind)];

        static string Acquisition(XmlBackupFeed feed) => string.Join('|', feed.Enabled, feed.Fallback, feed.UpdateIntervalMinutes,
            string.Join(',', feed.Sources.Select(source => source.Id.ToString("D"))));
    }

    /// <summary>Items in a stable order: the first placement keeps its position, a replacement keeps it.</summary>
    protected sealed class Store<T>(string failure)
    {
        private readonly List<XmlIdentity> _order = [];
        private readonly Dictionary<XmlIdentity, T> _items = [];

        internal void Set(XmlIdentity identity, T value)
        {
            if (_items.TryAdd(identity, value)) _order.Add(identity);
            else _items[identity] = value;
        }

        internal T Get(XmlIdentity identity) =>
            _items.TryGetValue(identity, out var value) ? value : throw new InvalidOperationException(failure);

        internal IEnumerable<XmlIdentity> Keys => _order;
        internal IEnumerable<T> Values => _order.Select(identity => _items[identity]);
        internal IEnumerable<KeyValuePair<XmlIdentity, T>> Items => _order.Select(identity => KeyValuePair.Create(identity, _items[identity]));
    }
}
