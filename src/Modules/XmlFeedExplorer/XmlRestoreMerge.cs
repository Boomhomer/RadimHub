using System.Collections.Immutable;
using RadimHub.Restore;
using RadimHub.XmlFeeds;
using RadimHub.XmlProcessing;

namespace RadimHub.Modules.XmlFeedExplorer;

/// <summary>
/// Merge of the portable XML catalog (SPB-07D.3.3). It only reads: the candidate is built from the local catalog
/// and the shared identity analysis, and no store is opened or written.
/// <list type="bullet">
/// <item>Local items stay with their own references. Nothing is removed and no local author revision changes.</item>
/// <item>New and copied items get the identity, key and revision number of the identity map. Only their references
/// are remapped or retargeted by the map; every other setting stays as authored, including <c>Overflow=null</c>,
/// explicit Stop and Omit, the order of transforms, units and keys.</item>
/// <item>Items taken over replace the local item in place under the same identity. Equal items and earlier copies
/// add nothing, so a repeated import with the same decisions changes nothing.</item>
/// <item>A feed taken over lists the incoming sources in their confirmed order and keeps the local sources it omits
/// after them in their relative order. Where that changes priority or fallback, every kept source needs
/// <see cref="RestoreChoice.KeepLocal"/> on its order conflict. No source is removed or moved to another feed.</item>
/// <item>What the portable model cannot know (addresses, secrets, approvals, local confirmations, activation) is never
/// assumed: it becomes an <see cref="XmlLocalRequirement"/> for the application (D4).</item>
/// <item>A candidate without conflicts passes domain validation and holds exactly the result graph of the analysis.</item>
/// </list>
/// </summary>
internal sealed class XmlRestoreMerge : IXmlCatalogMerge
{
    internal const int SourceLimit = 64;
    private const string Target = XmlIdentity.CatalogTarget;

    public XmlCatalogProjection Merge(XmlRestoreAnalysis analysis, XmlBackupCatalog? local, XmlBackupCatalog? incoming)
    {
        ArgumentNullException.ThrowIfNull(analysis);
        if (analysis.Mode != RestoreMode.Merge) throw new InvalidOperationException("XmlRestoreMergeMode");
        if (!analysis.ConflictsOf(Target).IsEmpty) throw new InvalidOperationException("XmlRestoreMergeBlocked");
        // The parts must be the ones the analysis was computed from.
        if ((incoming is null) != analysis.IsAbsent(Target) || !Matches(analysis.Local, local) || !Matches(analysis.Incoming, incoming))
            throw new InvalidOperationException("XmlRestoreMergeMismatch");
        // An absent part carries no content: the local catalog stays as it is, and a missing one stays missing.
        if (incoming is null) return new(local, Changes(analysis.Local, Graph(local), out _), [], [], []);
        return new Run(analysis, local, incoming).Project();
    }

    private static XmlRestoreGraph Graph(XmlBackupCatalog? catalog) => XmlRestoreGraph.Build(new(
        catalog is null ? new(XmlBackupState.absent) : new(XmlBackupState.present, catalog), new(XmlBackupState.absent)));

    private static IEnumerable<XmlIdentity> CatalogItems(XmlRestoreGraph graph) =>
        graph.Nodes.Values.Where(node => node.Identity.TargetId == Target && !node.BuiltIn).Select(node => node.Identity);

    private static bool Matches(XmlRestoreGraph graph, XmlBackupCatalog? catalog)
    {
        var built = Graph(catalog);
        return CatalogItems(graph).SequenceEqual(CatalogItems(built)) &&
            CatalogItems(built).All(identity => XmlRestoreNode.Same(graph, built, identity));
    }

    // Changes against the local catalog, one per item in planning order. A merge never removes an item.
    private static ImmutableArray<RestoreChange> Changes(XmlRestoreGraph before, XmlRestoreGraph after,
        out Dictionary<XmlIdentity, RestoreChangeKind> kinds)
    {
        kinds = [];
        var changes = ImmutableArray.CreateBuilder<RestoreChange>();
        foreach (var identity in CatalogItems(before).Union(CatalogItems(after)).Order(XmlRestoreGraph.Order))
        {
            before.Nodes.TryGetValue(identity, out var original);
            if (!after.Nodes.TryGetValue(identity, out var result)) throw new InvalidOperationException("XmlRestoreMergeRemoved");
            var kind = original is null ? RestoreChangeKind.Added
                : XmlRestoreNode.Same(before, after, identity) ? RestoreChangeKind.Preserved : RestoreChangeKind.Changed;
            kinds[identity] = kind;
            changes.Add(new(identity.ConflictId, kind, original?.Name, result.Name));
        }
        return changes.ToImmutable();
    }

    private static bool Invalid(Exception error) => error is InvalidDataException or ArgumentException or InvalidOperationException or
        XmlProcessingException or KeyNotFoundException or FormatException or OverflowException or NullReferenceException;

    private sealed class Run(XmlRestoreAnalysis analysis, XmlBackupCatalog? local, XmlBackupCatalog incoming)
    {
        private readonly Store<SemanticCategory> _categories = new();
        private readonly Store<SemanticGroup> _schemaGroups = new();
        private readonly Store<SemanticField> _fields = new();
        private readonly Store<FeedGroup> _groups = new();
        private readonly Store<XmlBackupFeed> _feeds = new();
        private readonly Store<XmlBackupSource> _sources = new();
        private readonly Store<Guid> _profiles = new();
        private readonly Store<(Guid Profile, XmlBackupRevision Revision)> _revisions = new();
        private readonly Store<PolicyEntry> _policies = new();
        // Source order per feed: the local order, the result order and the local sources kept behind incoming ones.
        private readonly Dictionary<XmlIdentity, List<XmlIdentity>> _localLists = [];
        private readonly Dictionary<XmlIdentity, List<XmlIdentity>> _lists = [];
        private readonly Dictionary<XmlIdentity, List<XmlIdentity>> _retained = [];
        private readonly HashSet<XmlIdentity> _imported = [];
        // The incoming reference behind each remapped reference of an imported item, to name conflicts as the
        // analysis does.
        private readonly Dictionary<(XmlIdentity Item, XmlIdentity Result), XmlIdentity> _originals = [];
        private readonly Dictionary<ConflictKey, RestoreConflict> _conflicts = [];

        internal XmlCatalogProjection Project()
        {
            Load();
            Import();
            var candidate = Assemble();
            Guard();
            Validate(candidate);
            var conflicts = _conflicts.Values.OrderBy(c => c.Key.Kind).ThenBy(c => c.Key.ItemId)
                .ThenBy(c => c.Key.RelatedId ?? Guid.Empty).ToImmutableArray();
            var after = Graph(candidate);
            var changes = Changes(analysis.Local, after, out var kinds);
            if (conflicts.IsEmpty) Verify(candidate, after);
            return new(candidate, changes, conflicts, Orders(), Requirements(candidate, kinds));
        }

        private void Load()
        {
            if (local is null) return;
            var schema = local.SemanticSchema;
            foreach (var category in schema.Categories) _categories.Set(XmlIdentity.Category(category.Key), category);
            foreach (var group in schema.Groups) _schemaGroups.Set(new(XmlItemKind.SchemaGroup, group.Id), group);
            foreach (var field in schema.Fields) _fields.Set(new(XmlItemKind.Field, field.Id), field);
            foreach (var group in local.Groups) _groups.Set(new(XmlItemKind.Group, group.Id), group);
            foreach (var feed in local.Feeds)
            {
                var identity = new XmlIdentity(XmlItemKind.Feed, feed.Id);
                _feeds.Set(identity, feed);
                _localLists[identity] = [.. feed.Sources.Select(source => new XmlIdentity(XmlItemKind.Source, source.Id))];
                _lists[identity] = [.. _localLists[identity]];
                foreach (var source in feed.Sources) _sources.Set(new(XmlItemKind.Source, source.Id), source);
            }
            foreach (var profile in local.MappingProfiles)
            {
                _profiles.Set(new(XmlItemKind.Profile, profile.Id), profile.Feed);
                foreach (var revision in profile.Revisions)
                    _revisions.Set(new(XmlItemKind.Revision, revision.Id), (profile.Id, revision));
            }
            foreach (var entry in local.UpdatePolicies) _policies.Set(XmlIdentity.Policy(entry.Feed), entry);
        }

        // The entry of an incoming item whose content becomes part of the candidate: new, copied or taken over.
        // Equal items, earlier copies, kept and excluded items leave the local catalog as it is.
        private XmlIdentityMapEntry? Take(XmlIdentity item)
        {
            var entry = analysis.Map.Find(item) ?? throw new InvalidOperationException("XmlRestoreMergeInconsistent");
            if (entry.Disposition == XmlDisposition.Unresolved) throw new InvalidOperationException("XmlRestoreMergeBlocked");
            if (entry.Disposition is not (XmlDisposition.New or XmlDisposition.Copy or XmlDisposition.UseIncoming)) return null;
            _imported.Add(entry.Result);
            return entry;
        }

        // One reference of an imported item, remapped and retargeted by the map.
        private XmlIdentity Ref(XmlIdentity from, XmlIdentity item, XmlIdentity reference)
        {
            var result = analysis.Map.Resolve(from, reference);
            _originals.TryAdd((item, result), reference);
            return result;
        }

        private XmlIdentity Original(XmlIdentity item, XmlIdentity result) => _originals.GetValueOrDefault((item, result)) ?? result;

        private void Import()
        {
            var schema = incoming.SemanticSchema;
            foreach (var category in schema.Categories)
                if (Take(XmlIdentity.Category(category.Key)) is { } entry)
                    _categories.Set(entry.Result, category with { Key = entry.Result.Key! });
            foreach (var group in schema.Groups)
                if (Take(new(XmlItemKind.SchemaGroup, group.Id)) is { } entry)
                    _schemaGroups.Set(entry.Result, group with { Id = entry.Result.Id });
            foreach (var field in schema.Fields)
            {
                var from = new XmlIdentity(XmlItemKind.Field, field.Id);
                if (Take(from) is not { } entry) continue;
                var item = entry.Result;
                _fields.Set(item, field with
                {
                    Id = item.Id,
                    Key = entry.Name ?? field.Key,
                    Group = Ref(from, item, new(XmlItemKind.SchemaGroup, field.Group)).Id,
                    Category = Ref(from, item, XmlIdentity.Category(field.Category)).Key!,
                    Previous = field.Previous is Guid previous ? Ref(from, item, new(XmlItemKind.Field, previous)).Id : null
                });
            }
            foreach (var group in incoming.Groups)
                if (Take(new(XmlItemKind.Group, group.Id)) is { } entry)
                    _groups.Set(entry.Result, group with { Id = entry.Result.Id });
            foreach (var feed in incoming.Feeds) ImportFeed(feed);

            var owners = new Dictionary<Guid, (Guid Profile, XmlBackupRevision Revision)>();
            foreach (var profile in incoming.MappingProfiles)
            {
                var from = new XmlIdentity(XmlItemKind.Profile, profile.Id);
                if (Take(from) is { } entry) _profiles.Set(entry.Result, Ref(from, entry.Result, new(XmlItemKind.Feed, profile.Feed)).Id);
                foreach (var revision in profile.Revisions)
                {
                    owners[revision.Id] = (profile.Id, revision);
                    ImportRevision(profile.Id, revision);
                }
            }
            foreach (var policy in incoming.UpdatePolicies) ImportPolicy(policy, owners);
        }

        private void ImportFeed(XmlBackupFeed feed)
        {
            // Sources are decided on their own: a source may be taken over under a feed that stays as it is.
            foreach (var source in feed.Sources)
                if (Take(new(XmlItemKind.Source, source.Id)) is { } sourceEntry)
                    _sources.Set(sourceEntry.Result, source with { Id = sourceEntry.Result.Id });
            var from = new XmlIdentity(XmlItemKind.Feed, feed.Id);
            if (Take(from) is not { } entry) return;
            var item = entry.Result;
            var listed = feed.Sources.Select(source => Ref(from, item, new(XmlItemKind.Source, source.Id))).ToList();
            _feeds.Set(item, feed with { Id = item.Id, Groups = [.. feed.Groups.Select(group => Ref(from, item, new(XmlItemKind.Group, group)).Id)] });
            if (entry.Disposition != XmlDisposition.UseIncoming || !_localLists.TryGetValue(item, out var before))
            {
                _lists[item] = listed;
                return;
            }

            // Local sources that the incoming feed omits stay after the incoming sources in their relative order.
            var retained = before.Where(source => !listed.Contains(source)).ToList();
            var after = listed.Concat(retained).ToList();
            _lists[item] = after;
            _retained[item] = retained;
            // A kept source becomes a fallback behind the incoming sources, or local sources change their relative
            // order: either changes which source is tried first or next, so each kept source needs a decision.
            // Without fallback and with the local order intact, kept sources are never tried and change nothing.
            bool reordered = !after.Where(before.Contains).SequenceEqual(before);
            if (retained.Count == 0 || !(feed.Fallback || reordered)) return;
            foreach (var source in retained)
            {
                var key = new ConflictKey(Target, item.ConflictId, RestoreConflictKind.Reference, source.ConflictId);
                if (analysis.Decision(key)?.Choice != RestoreChoice.KeepLocal)
                    _conflicts.TryAdd(key, new(key, feed.Fallback
                        ? "Místní zdroj zůstane za příchozími zdroji jako další záložní zdroj. Potvrďte jeho ponechání v uvedeném pořadí."
                        : "Místní zdroj zůstane za příchozími zdroji a mění se pořadí místních zdrojů. Potvrďte jeho ponechání v uvedeném pořadí."));
            }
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
            _revisions.Set(item, (owner.Id, revision with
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
            _policies.Set(item, new(item.Id, policy.Policy with
            {
                Definition = index with
                {
                    RevisionId = index.RevisionId is Guid revision ? Ref(from, item, new(XmlItemKind.Revision, revision)).Id : null,
                    Fields = index.Fields is null ? null : [.. index.Fields.Select(Bound)],
                    KeyFields = index.KeyFields is null ? null : [.. index.KeyFields.Select(Bound)]
                }
            }));
        }

        // Local items keep their place; imported items follow in incoming order. Revisions are ordered by number.
        private XmlBackupCatalog Assemble()
        {
            var revisions = _revisions.Values.GroupBy(value => value.Profile).ToDictionary(group => group.Key,
                group => group.Select(value => value.Revision).OrderBy(revision => revision.Number).ThenBy(revision => revision.Id).ToArray());
            return new(
                [.. _groups.Values],
                [.. _feeds.Items.Select(item => Listed(item.Value, [.. _lists[item.Key].Select(_sources.Get)]))],
                new([.. _categories.Values], [.. _schemaGroups.Values], [.. _fields.Values]),
                [.. _profiles.Items.Select(item => new XmlBackupProfile(item.Key.Id, item.Value, revisions.GetValueOrDefault(item.Key.Id, [])))],
                [.. _policies.Values]);
        }

        // A feed whose sources are the same objects stays the same object.
        private static XmlBackupFeed Listed(XmlBackupFeed feed, XmlBackupSource[] sources) =>
            feed.Sources.Length == sources.Length && feed.Sources.Zip(sources).All(pair => ReferenceEquals(pair.First, pair.Second))
                ? feed : feed with { Sources = sources };

        // Invariants of a merge that no decision can change: every local source stays listed by its own feed, every
        // source is listed exactly once, and every local author revision stays the same object in the same profile.
        private void Guard()
        {
            foreach (var (feed, before) in _localLists)
                if (!before.All(_lists[feed].Contains)) throw new InvalidOperationException("XmlRestoreMergeInconsistent");
            var listed = _lists.Values.SelectMany(list => list).ToList();
            if (listed.Count != listed.Distinct().Count() || !listed.ToHashSet().SetEquals(_sources.Keys))
                throw new InvalidOperationException("XmlRestoreMergeInconsistent");
            foreach (var profile in local?.MappingProfiles ?? [])
                foreach (var revision in profile.Revisions)
                {
                    var kept = _revisions.Get(new(XmlItemKind.Revision, revision.Id));
                    if (kept.Profile != profile.Id || !ReferenceEquals(kept.Revision, revision))
                        throw new InvalidOperationException("XmlRestoreMergeInconsistent");
                }
        }

        private void Conflict(ConflictKey key, string description) => _conflicts.TryAdd(key, new(key, description));

        private void Conflict(XmlIdentity item, XmlIdentity related, string description) =>
            Conflict(new ConflictKey(Target, item.ConflictId, RestoreConflictKind.Reference, related.ConflictId), description);

        // Domain rules that depend on several items of the result. A conflict names the imported item that breaks
        // the rule; where a taken-over item breaks a local item, it names the taken-over item.
        private void Validate(XmlBackupCatalog candidate)
        {
            foreach (var feed in candidate.Feeds.Where(feed => feed.Sources.Length > SourceLimit))
                Conflict(new ConflictKey(Target, feed.Id, RestoreConflictKind.Reference),
                    "Sloučený feed by měl víc zdrojů, než je povoleno.");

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
                        if (_imported.Contains(item)) Conflict(item, Original(item, bound), "Vazba revize neodpovídá definici pole ve výsledku.");
                        else Conflict(bound, item, "Převzatá definice pole neodpovídá vazbě místní revize.");
                    }
                }

            foreach (var field in candidate.SemanticSchema.Fields)
            {
                if (field.Previous is not Guid previous || !fields.TryGetValue(previous, out var prior) || prior.Archived) continue;
                var item = new XmlIdentity(XmlItemKind.Field, field.Id);
                var predecessor = new XmlIdentity(XmlItemKind.Field, previous);
                if (_imported.Contains(item)) Conflict(item, Original(item, predecessor), "Předchůdce pole není ve výsledku archivovaný.");
                else Conflict(predecessor, item, "Převzatý předchůdce místního pole není archivovaný.");
            }

            var revisions = candidate.MappingProfiles.SelectMany(profile => profile.Revisions.Select(revision => (profile.Feed, revision)))
                .ToDictionary(pair => pair.revision.Id, pair => (pair.Feed, pair.revision));
            foreach (var policy in candidate.UpdatePolicies)
            {
                var item = XmlIdentity.Policy(policy.Feed);
                if (!_imported.Contains(item) || policy.Policy.Definition.RevisionId is not Guid revision || !revisions.ContainsKey(revision)) continue;
                try { XmlBackupValidation.CheckPolicy(policy, revisions); }
                catch (Exception error) when (Invalid(error))
                {
                    Conflict(item, Original(item, new(XmlItemKind.Revision, revision)), "Politika není platná pro revizi ve výsledku.");
                }
            }
        }

        // A candidate without conflicts must pass the domain validation of the portable model and hold exactly the
        // result graph of the analysis. Local bindings follow from revisions; the local sources kept under a feed
        // taken over are listed on top of the analysed result. Failing either is a defect, never a silent fix. A
        // total limit of the schema (fields, groups) exceeded by the merge ends with the validation code too.
        private void Verify(XmlBackupCatalog candidate, XmlRestoreGraph after)
        {
            try { XmlBackupValidation.Check(new(new(XmlBackupState.present, candidate), new(XmlBackupState.absent))); }
            catch (Exception error) when (Invalid(error)) { throw new InvalidDataException("XmlRestoreMergeInvalidCandidate"); }

            var result = analysis.Result;
            bool Compared(XmlIdentity identity) => identity.TargetId == Target && identity.Kind != XmlItemKind.LocalBinding;
            static bool Owned(XmlRestoreEdge edge) => edge.Kind != XmlReferenceKind.Contains;
            var expected = result.Nodes.Keys.Where(Compared).ToArray();
            if (!expected.SequenceEqual(after.Nodes.Keys.Where(Compared)) ||
                !after.Nodes.Keys.Where(identity => identity.Kind == XmlItemKind.LocalBinding).All(result.Nodes.ContainsKey) ||
                expected.Any(identity => !result.From(identity).Where(Owned).ToHashSet().SetEquals(after.From(identity).Where(Owned)) ||
                    !result.From(identity).Where(edge => !Owned(edge)).All(after.From(identity).Contains)))
                throw new InvalidOperationException("XmlRestoreMergeInconsistent");
        }

        // Every feed whose order changes or that keeps local sources the incoming feed omits, even in the same order.
        private ImmutableArray<XmlSourceOrder> Orders() =>
        [
            .. _feeds.Keys.Where(feed => !_lists[feed].SequenceEqual(_localLists.GetValueOrDefault(feed) ?? []) ||
                    _retained.GetValueOrDefault(feed) is { Count: > 0 })
                .Select(feed => new XmlSourceOrder(feed,
                    [.. (_localLists.GetValueOrDefault(feed) ?? []).Select(source => source.Id)],
                    [.. _lists[feed].Select(source => source.Id)],
                    [.. (_retained.GetValueOrDefault(feed) ?? []).Select(source => source.Id)]))
        ];

        // Local state stays only with local items the merge leaves unchanged. Everything new, copied or changed
        // waits for local completion, confirmation or activation, and so does the policy of every affected feed.
        private ImmutableArray<XmlLocalRequirement> Requirements(XmlBackupCatalog candidate, Dictionary<XmlIdentity, RestoreChangeKind> kinds)
        {
            var requirements = new HashSet<XmlLocalRequirement>();
            bool Changed(XmlIdentity identity) => kinds.GetValueOrDefault(identity, RestoreChangeKind.Preserved) is
                RestoreChangeKind.Added or RestoreChangeKind.Changed;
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
                if (pending.Contains(feed.Id) || Changed(identity) || (policies.TryGetValue(feed.Id, out var policy) &&
                    policy.Policy.Definition.RevisionId is Guid revision && unconfirmed.Contains(revision)))
                    requirements.Add(new(XmlLocalRequirementKind.PolicyActivation, identity));
            }
            return [.. requirements.OrderBy(requirement => requirement.Item, XmlRestoreGraph.Order).ThenBy(requirement => requirement.Kind)];

            static string Acquisition(XmlBackupFeed feed) => string.Join('|', feed.Enabled, feed.Fallback, feed.UpdateIntervalMinutes,
                string.Join(',', feed.Sources.Select(source => source.Id.ToString("D"))));
        }
    }

    // Items in a stable order: local items keep their place, a replaced item keeps it, new items are appended.
    private sealed class Store<T>
    {
        private readonly List<XmlIdentity> _order = [];
        private readonly Dictionary<XmlIdentity, T> _items = [];

        internal void Set(XmlIdentity identity, T value)
        {
            if (_items.TryAdd(identity, value)) _order.Add(identity);
            else _items[identity] = value;
        }

        internal T Get(XmlIdentity identity) =>
            _items.TryGetValue(identity, out var value) ? value : throw new InvalidOperationException("XmlRestoreMergeInconsistent");

        internal IEnumerable<XmlIdentity> Keys => _order;
        internal IEnumerable<T> Values => _order.Select(identity => _items[identity]);
        internal IEnumerable<KeyValuePair<XmlIdentity, T>> Items => _order.Select(identity => KeyValuePair.Create(identity, _items[identity]));
    }
}
