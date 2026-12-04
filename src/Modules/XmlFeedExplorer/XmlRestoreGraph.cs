using System.Collections.Immutable;
using System.Text.Json;
using System.Text.Json.Nodes;
using RadimHub.XmlFeeds;
using RadimHub.XmlProcessing;

namespace RadimHub.Modules.XmlFeedExplorer;

/// <summary>Why one item refers to another.</summary>
internal enum XmlReferenceKind
{
    Membership, Category, Predecessor, Binding, RecordKey, PolicyRevision, PolicyField, Preference,
    /// <summary>An ordered child listed by its owner (the sources of a feed); the child must keep that owner.</summary>
    Contains
}

/// <summary>
/// A reference between two identities. <see cref="Required"/> marks references whose loss changes the
/// meaning of the item; optional workspace preferences may later fall back to a neutral value (D3.5).
/// </summary>
internal sealed record XmlRestoreEdge(XmlIdentity From, XmlIdentity To, XmlReferenceKind Kind, bool Required);

/// <summary>
/// How much the portable projection proves. <see cref="ProjectionOnly"/> items carry local state that
/// the projection omits (redacted source addresses and approvals, local mapping confirmation), so an
/// equal projection does not prove equal local configuration.
/// </summary>
internal enum XmlEvidence { Complete, ProjectionOnly }

/// <summary>
/// One item of the restore graph. <see cref="Content"/> is the canonical JSON of its portable
/// properties without child items and references: child items are separate nodes, references are edges,
/// and every reference held inside the content has an empty value there and its place in <see cref="Slots"/>.
/// Equal content and equal remapped slots therefore mean equal items, even when the incoming references
/// were remapped to copies. <see cref="Meaning"/> is the subset whose change would alter the meaning of
/// existing data (semantic fields, whose category and predecessor are compared as remapped edges); for
/// other kinds it equals the content.
/// </summary>
internal sealed record XmlRestoreNode(XmlIdentity Identity, XmlIdentity? Parent, string Name, string Content,
    string Meaning, XmlEvidence Evidence, ImmutableArray<XmlUniqueKey> Keys, bool BuiltIn = false)
{
    /// <summary>
    /// References held inside the content, in content order: the schema group, category and predecessor of a
    /// field, the field and category of each binding and the record keys of a revision, the revision, fields and
    /// key fields of a policy and the sources of a feed. Order is meaningful, so slots are compared as sequences.
    /// </summary>
    internal ImmutableArray<XmlIdentity> Slots { get; init; } = [];

    /// <summary>Whether two graphs hold the same item: parent, name, content, slots and outgoing references.</summary>
    internal static bool Same(XmlRestoreGraph first, XmlRestoreGraph second, XmlIdentity identity) =>
        first.Nodes.TryGetValue(identity, out var a) && second.Nodes.TryGetValue(identity, out var b) &&
        a.Parent == b.Parent && a.Name == b.Name && a.Content == b.Content && a.Meaning == b.Meaning &&
        a.Evidence == b.Evidence && a.Slots.SequenceEqual(b.Slots) && first.From(identity).ToHashSet().SetEquals(second.From(identity));
}

/// <summary>
/// The identity and reference graph of one XML payload. Local and incoming sides are built by the same
/// code from the same portable model. The graph is immutable, deterministic and makes no assumption
/// about the other side; dangling references are kept as edges and reported by the analysis.
/// </summary>
internal sealed class XmlRestoreGraph
{
    private XmlRestoreGraph(ImmutableSortedDictionary<XmlIdentity, XmlRestoreNode> nodes, ImmutableArray<XmlRestoreEdge> edges)
    {
        Nodes = nodes;
        Edges = edges;
        Outgoing = edges.GroupBy(edge => edge.From).ToImmutableDictionary(group => group.Key, group => group.ToImmutableArray());
    }

    internal ImmutableSortedDictionary<XmlIdentity, XmlRestoreNode> Nodes { get; }
    internal ImmutableArray<XmlRestoreEdge> Edges { get; }
    internal ImmutableDictionary<XmlIdentity, ImmutableArray<XmlRestoreEdge>> Outgoing { get; }

    internal ImmutableArray<XmlRestoreEdge> From(XmlIdentity identity) =>
        Outgoing.TryGetValue(identity, out var edges) ? edges : [];

    /// <summary>Planning order: by kind, then conflict ID, then the full identity text.</summary>
    internal static IComparer<XmlIdentity> Order { get; } = Comparer<XmlIdentity>.Create((a, b) =>
    {
        int result = a.Kind.CompareTo(b.Kind);
        if (result == 0) result = a.ConflictId.CompareTo(b.ConflictId);
        return result != 0 ? result : string.CompareOrdinal(a.ToString(), b.ToString());
    });

    internal static XmlRestoreGraph Build(XmlBackupPayload payload)
    {
        var builder = new Builder();
        foreach (string key in FeedCatalog.BuiltInCategoryKeys)
            builder.Add(new(XmlIdentity.Category(key), null, key, "", "", XmlEvidence.Complete, [], BuiltIn: true));
        if (payload.Catalog.Data is { } catalog) builder.Catalog(catalog);
        if (payload.Workspace.Data is { } workspace) builder.Workspace(workspace, payload.Catalog.Data);
        return builder.Build();
    }

    internal static XmlRestoreGraph Create(IEnumerable<XmlRestoreNode> nodes, IEnumerable<XmlRestoreEdge> edges)
    {
        var builder = new Builder();
        foreach (var node in nodes) builder.Add(node);
        foreach (var edge in edges) builder.Edge(edge);
        return builder.Build();
    }

    /// <summary>
    /// Canonical JSON of a portable value: serialized by the strict backup contract, object members
    /// sorted ordinally, array order preserved.
    /// </summary>
    internal static string Canonical(object? value) => Sort(Serialize(value))?.ToJsonString() ?? "null";

    /// <summary>Canonical JSON object composed of named portable values.</summary>
    internal static string Members(params (string Name, object? Value)[] members) =>
        Sort(new JsonObject(members.Select(member => KeyValuePair.Create(member.Name, Serialize(member.Value)))))!.ToJsonString();

    private static JsonNode? Serialize(object? value) =>
        value is null ? null : JsonSerializer.SerializeToNode(value, value.GetType(), XmlBackupContract.Json);

    private static JsonNode? Sort(JsonNode? node) => node switch
        {
            JsonObject obj => new JsonObject(obj.OrderBy(member => member.Key, StringComparer.Ordinal)
                .Select(member => KeyValuePair.Create(member.Key, Sort(member.Value)))),
            JsonArray array => new JsonArray(array.Select(Sort).ToArray()),
            _ => node?.DeepClone()
        };

    private sealed class Builder
    {
        private readonly Dictionary<XmlIdentity, XmlRestoreNode> _nodes = [];
        private readonly HashSet<XmlRestoreEdge> _edges = [];
        private readonly Dictionary<(string Target, Guid Id), XmlIdentity> _conflictIds = [];

        internal void Add(XmlRestoreNode node)
        {
            if (!_nodes.TryAdd(node.Identity, node)) throw new InvalidDataException("XmlRestoreDuplicateIdentity");
            // Conflict keys use one GUID per target. Two identities with one GUID would make
            // decisions ambiguous, whether the GUID is stored or derived.
            if (!_conflictIds.TryAdd((node.Identity.TargetId, node.Identity.ConflictId), node.Identity))
                throw new InvalidDataException("XmlRestoreIdentityCollision");
        }

        internal void Edge(XmlRestoreEdge edge) => _edges.Add(edge);

        private void Edge(XmlIdentity from, XmlIdentity to, XmlReferenceKind kind, bool required = true) =>
            _edges.Add(new(from, to, kind, required));

        internal XmlRestoreGraph Build()
        {
            foreach (var edge in _edges)
                if (!_nodes.ContainsKey(edge.From)) throw new InvalidDataException("XmlRestoreEdgeWithoutOwner");
            var nodes = _nodes.ToImmutableSortedDictionary(Order);
            var edges = _edges.OrderBy(edge => edge.From, Order).ThenBy(edge => edge.To, Order)
                .ThenBy(edge => edge.Kind).ThenBy(edge => edge.Required).ToImmutableArray();
            return new(nodes, edges);
        }

        private static XmlRestoreNode Node(XmlIdentity identity, XmlIdentity? parent, string name, string content,
            XmlEvidence evidence = XmlEvidence.Complete, string? meaning = null, IEnumerable<XmlIdentity>? slots = null,
            params XmlUniqueKey[] keys) =>
            new(identity, parent, name, content, meaning ?? content, evidence, [.. keys]) { Slots = [.. slots ?? []] };

        internal void Catalog(XmlBackupCatalog catalog)
        {
            var schema = catalog.SemanticSchema;
            foreach (var category in schema.Categories)
                Add(Node(XmlIdentity.Category(category.Key), null, category.Name,
                    Members(("name", category.Name), ("aliases", category.Aliases))));
            foreach (var group in schema.Groups)
                Add(Node(new(XmlItemKind.SchemaGroup, group.Id), null, group.Name, Members(("name", group.Name), ("order", group.Order))));
            foreach (var field in schema.Fields)
            {
                var identity = new XmlIdentity(XmlItemKind.Field, field.Id);
                // Presentation (name, description, aliases, order, requirement, archival) may change under
                // one ID; the key, category, type, unit, multiplicity and lineage define its meaning. Category
                // and lineage are references, compared after remapping.
                string meaning = Members(("key", field.Key), ("type", field.Type), ("unit", field.Unit),
                    ("multiple", field.Multiple), ("physicalTarget", field.PhysicalTarget));
                XmlUniqueKey[] keys = field.Archived ? [] : [new("field.key", field.Key, XmlCollation.AsciiNoCase, Member: "key")];
                XmlIdentity[] slots = field.Previous is Guid prior
                    ? [new(XmlItemKind.SchemaGroup, field.Group), XmlIdentity.Category(field.Category), new(XmlItemKind.Field, prior)]
                    : [new(XmlItemKind.SchemaGroup, field.Group), XmlIdentity.Category(field.Category)];
                Add(Node(identity, new(XmlItemKind.SchemaGroup, field.Group), field.Name,
                    Canonical(field with { Id = Guid.Empty, Group = Guid.Empty, Category = "", Previous = field.Previous is null ? null : Guid.Empty }),
                    meaning: meaning, slots: slots, keys: keys));
                Edge(identity, XmlIdentity.Category(field.Category), XmlReferenceKind.Category);
                if (field.Previous is Guid previous) Edge(identity, new(XmlItemKind.Field, previous), XmlReferenceKind.Predecessor);
            }

            foreach (var group in catalog.Groups)
                Add(Node(new(XmlItemKind.Group, group.Id), null, group.Name, Members(("name", group.Name))));
            foreach (var feed in catalog.Feeds)
            {
                var identity = new XmlIdentity(XmlItemKind.Feed, feed.Id);
                // Source order is meaningful and belongs to the feed; group membership is a reference.
                Add(Node(identity, null, feed.Name, Members(("name", feed.Name), ("description", feed.Description),
                    ("enabled", feed.Enabled), ("fallback", feed.Fallback), ("updateIntervalMinutes", feed.UpdateIntervalMinutes)),
                    slots: feed.Sources.Select(source => new XmlIdentity(XmlItemKind.Source, source.Id))));
                foreach (Guid group in feed.Groups) Edge(identity, new(XmlItemKind.Group, group), XmlReferenceKind.Membership);
                foreach (var source in feed.Sources)
                {
                    var evidence = source.Location is null || source.Auth != Authentication.None || source.PrivateQuery
                        ? XmlEvidence.ProjectionOnly : XmlEvidence.Complete;
                    Add(Node(new(XmlItemKind.Source, source.Id), identity, source.Kind.ToString(), Canonical(source with { Id = Guid.Empty }), evidence));
                    Edge(identity, new(XmlItemKind.Source, source.Id), XmlReferenceKind.Contains);
                }
            }

            var profiles = new Dictionary<Guid, Guid>();
            var revisionOwner = new Dictionary<Guid, (Guid Profile, XmlBackupRevision Revision)>();
            foreach (var profile in catalog.MappingProfiles)
            {
                var identity = new XmlIdentity(XmlItemKind.Profile, profile.Id);
                profiles.Add(profile.Id, profile.Feed);
                Add(Node(identity, new(XmlItemKind.Feed, profile.Feed), profile.Id.ToString("D"), "{}"));
                foreach (Guid local in profile.Revisions.SelectMany(revision => revision.LocalFieldIds).Distinct())
                    Add(Node(XmlIdentity.LocalBinding(profile.Id, local), identity, local.ToString("D"), "{}"));
                foreach (var revision in profile.Revisions)
                {
                    var revisionId = new XmlIdentity(XmlItemKind.Revision, revision.Id);
                    revisionOwner.Add(revision.Id, (profile.Id, revision));
                    var local = revision.LocalFieldIds.ToHashSet();
                    XmlIdentity Binding(Guid field) => local.Contains(field)
                        ? XmlIdentity.LocalBinding(profile.Id, field) : new(XmlItemKind.Field, field);
                    // Bindings keep every setting (Overflow, transforms, units) in the content; the bound field, its
                    // category and the record keys are slots. Local field IDs follow from the slot kinds.
                    var slots = new List<XmlIdentity>();
                    foreach (var binding in revision.Plan.Fields)
                    {
                        slots.Add(Binding(binding.FieldId));
                        if (binding.Category is { } category) slots.Add(XmlIdentity.Category(category));
                    }
                    slots.AddRange((revision.RecordKeys ?? []).Select(Binding));
                    var neutral = revision with
                    {
                        Id = Guid.Empty, LocalFieldIds = [],
                        RecordKeys = revision.RecordKeys?.Select(_ => Guid.Empty).ToArray(),
                        Plan = revision.Plan with
                        {
                            Fields = [.. revision.Plan.Fields.Select(binding => binding with
                                { FieldId = Guid.Empty, Category = binding.Category is null ? null : "" })]
                        }
                    };
                    // The local mapping confirmation is not portable, so equal revisions prove only the projection.
                    Add(Node(revisionId, identity, $"r{revision.Number}", Canonical(neutral), XmlEvidence.ProjectionOnly, slots: slots,
                        keys: new XmlUniqueKey("revision.number", revision.Number.ToString(
                            System.Globalization.CultureInfo.InvariantCulture), XmlCollation.Ordinal, PerParent: true, Member: "number")));
                    foreach (var binding in revision.Plan.Fields)
                    {
                        Edge(revisionId, Binding(binding.FieldId), XmlReferenceKind.Binding);
                        if (binding.Category is { } category) Edge(revisionId, XmlIdentity.Category(category), XmlReferenceKind.Category);
                    }
                    foreach (Guid key in revision.RecordKeys ?? []) Edge(revisionId, Binding(key), XmlReferenceKind.RecordKey);
                }
            }

            foreach (var entry in catalog.UpdatePolicies)
            {
                var identity = XmlIdentity.Policy(entry.Feed);
                var index = entry.Policy.Definition;
                var owned = index.RevisionId is Guid owning && revisionOwner.TryGetValue(owning, out var found) ? found : default;
                var local = owned.Revision?.LocalFieldIds.ToHashSet() ?? [];
                XmlIdentity Binding(Guid field) => local.Contains(field)
                    ? XmlIdentity.LocalBinding(owned.Profile, field) : new(XmlItemKind.Field, field);
                var slots = new List<XmlIdentity>();
                if (index.RevisionId is Guid revision) slots.Add(new(XmlItemKind.Revision, revision));
                slots.AddRange((index.Fields ?? []).Select(Binding));
                slots.AddRange((index.KeyFields ?? []).Select(Binding));
                var neutral = entry.Policy with
                {
                    Definition = index with
                    {
                        RevisionId = index.RevisionId is null ? null : Guid.Empty,
                        Fields = index.Fields?.Select(_ => Guid.Empty).ToArray(),
                        KeyFields = index.KeyFields?.Select(_ => Guid.Empty).ToArray()
                    }
                };
                Add(Node(identity, new(XmlItemKind.Feed, entry.Feed), entry.Feed.ToString("D"), Canonical(neutral), slots: slots));
                if (index.RevisionId is not Guid revisionId) continue;
                Edge(identity, new(XmlItemKind.Revision, revisionId), XmlReferenceKind.PolicyRevision);
                if (owned.Revision is null) continue;
                foreach (Guid field in (index.Fields ?? []).Concat(index.KeyFields ?? []))
                    Edge(identity, Binding(field), XmlReferenceKind.PolicyField);
            }
        }

        internal void Workspace(XmlBackupWorkspace workspace, XmlBackupCatalog? catalog)
        {
            var settings = XmlIdentity.Workspace;
            Add(Node(settings, null, "workspace", Canonical(workspace with { EnrichmentPresets = null, ExportProfiles = null, ImageProfiles = null })));
            var references = new WorkspaceReferences(this, settings, Required: false);
            references.Settings(workspace, catalog);

            foreach (var preset in workspace.EnrichmentPresets ?? [])
            {
                var identity = new XmlIdentity(XmlItemKind.EnrichmentPreset, preset.Id);
                Add(Node(identity, null, preset.Name, Canonical(preset with { Id = Guid.Empty }),
                    keys: new XmlUniqueKey("enrichment.name", preset.Name, XmlCollation.OrdinalIgnoreCase, Member: "name")));
                new WorkspaceReferences(this, identity, Required: true).Preset(preset);
            }
            foreach (var profile in workspace.ExportProfiles ?? [])
            {
                var identity = new XmlIdentity(XmlItemKind.ExportProfile, profile.Id);
                // Export names are unique per source and format.
                Add(Node(identity, null, profile.Name, Canonical(profile with { Id = Guid.Empty }),
                    keys: new XmlUniqueKey($"export.name/{profile.Source}/{profile.Format}", profile.Name, XmlCollation.OrdinalIgnoreCase, Member: "name")));
                foreach (var column in profile.Fields)
                    if (Guid.TryParseExact(column.Id, "D", out Guid field))
                        Edge(identity, new(XmlItemKind.Field, field), XmlReferenceKind.Preference);
            }
            foreach (var image in workspace.ImageProfiles ?? [])
                Add(Node(new(XmlItemKind.ImageProfile, image.Id), null, image.Name, Canonical(image with { Id = Guid.Empty }),
                    keys: new XmlUniqueKey("image.name", image.Name, XmlCollation.OrdinalIgnoreCase, Member: "name")));
        }

        private sealed record WorkspaceReferences(Builder Graph, XmlIdentity Owner, bool Required)
        {
            private void To(XmlIdentity target) => Graph.Edge(Owner, target, XmlReferenceKind.Preference, Required);
            private void Feed(Guid? id) { if (id is Guid value) To(new(XmlItemKind.Feed, value)); }
            private void Fields(IEnumerable<Guid>? ids) { foreach (Guid id in ids ?? []) To(new(XmlItemKind.Field, id)); }

            private void Scope(FeedScope? scope)
            {
                if (scope is null) return;
                foreach (Guid feed in scope.Feeds ?? []) To(new(XmlItemKind.Feed, feed));
                foreach (Guid group in scope.Groups ?? []) To(new(XmlItemKind.Group, group));
            }

            private void Price(ComparisonPriceContext? price)
            {
                if (price is not null) Fields(new[] { price.Currency, price.TaxBasis, price.QuantityBasis }.OfType<Guid>());
            }

            private void HistoryValues(HistoryValueOptions? options)
            {
                if (options is null) return;
                Fields(options.Fields);
                Price(options.Price);
            }

            private void Quality(QualityPreferences? preferences)
            {
                if (preferences is null) return;
                Scope(preferences.Scope);
                Fields(preferences.Identity);
                Price(preferences.Price);
            }

            internal void Settings(XmlBackupWorkspace value, XmlBackupCatalog? catalog)
            {
                if (value.Group is { } group && Guid.TryParseExact(group, "D", out Guid groupId)) To(new(XmlItemKind.Group, groupId));
                if (value.Search is { } search)
                {
                    Scope(new(search.Feeds, search.Groups, search.All));
                    if (search.Field is Guid field) To(SearchField(search, field, catalog));
                    foreach (string column in search.Columns)
                        if (Guid.TryParseExact(column, "D", out Guid columnField)) To(new(XmlItemKind.Field, columnField));
                }
                if (value.Layout is not { } layout) return;
                Feed(layout.LibraryFeed);
                Feed(layout.WorkingFeed);
                if (layout.Analysis is { } comparison)
                {
                    Scope(comparison.Scope);
                    Feed(comparison.Reference);
                    Fields(comparison.Identity);
                    Fields(comparison.Fields);
                    Price(comparison.Price);
                }
                if (layout.Analytics is not { } analytics) return;
                Scope(analytics.Structure?.Scope);
                Quality(analytics.Quality);
                Quality(analytics.Duplicates);
                foreach (var history in new[] { analytics.Assortment, analytics.ValuePair })
                {
                    if (history is null) continue;
                    Feed(history.Feed);
                    Fields(history.Identity.Fields);
                    HistoryValues(history.Values);
                }
                if (analytics.Timeline is { } timeline)
                {
                    foreach (Guid feed in timeline.Feeds) To(new(XmlItemKind.Feed, feed));
                    Fields(timeline.Identity.Fields);
                    HistoryValues(timeline.Values);
                }
                foreach (var rule in analytics.Rules?.Rules ?? [])
                {
                    Fields(rule.Fields);
                    Price(rule.Price);
                    Price(rule.OtherPrice);
                }
            }

            internal void Preset(EnrichmentPreset preset)
            {
                Scope(preset.Scope);
                Feed(preset.Reference);
                Price(preset.Price);
                foreach (Guid feed in preset.Priority) To(new(XmlItemKind.Feed, feed));
                foreach (var field in preset.Fields)
                {
                    Fields([field.Field]);
                    foreach (Guid feed in field.Priority ?? []) To(new(XmlItemKind.Feed, feed));
                }
                foreach (var key in preset.Keys) Fields([key.Field]);
            }

            // Search stores no profile. A field outside the semantic schema is the local binding of the one
            // profile that owns it in the saved scope, as resolved by export validation (SPB-07D.2.1).
            private static XmlIdentity SearchField(SearchPreferences search, Guid field, XmlBackupCatalog? catalog)
            {
                if (catalog is null || catalog.SemanticSchema.Fields.Any(item => item.Id == field)) return new(XmlItemKind.Field, field);
                var feeds = search.All ? catalog.Feeds.Select(feed => feed.Id).ToHashSet() : search.Feeds.ToHashSet();
                var groups = search.Groups.ToHashSet();
                feeds.UnionWith(catalog.Feeds.Where(feed => feed.Groups.Any(groups.Contains)).Select(feed => feed.Id));
                var owners = catalog.MappingProfiles
                    .Where(profile => feeds.Contains(profile.Feed) && profile.Revisions.Any(revision => revision.LocalFieldIds.Contains(field)))
                    .Select(profile => profile.Id).Distinct().ToArray();
                return owners.Length == 1 ? XmlIdentity.LocalBinding(owners[0], field) : new(XmlItemKind.Field, field);
            }
        }
    }
}
