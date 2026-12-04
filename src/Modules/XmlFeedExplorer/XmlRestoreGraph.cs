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
    /// key fields of a policy, the sources of a feed and every reference of a workspace item (D3.5). Order is
    /// meaningful, so slots are compared as sequences.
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

    /// <summary>Canonical JSON node of a portable value: object members sorted, array order kept.</summary>
    internal static JsonNode? Node(object? value) => Sort(Serialize(value));

    /// <summary>The same canonical form for a node composed by the caller.</summary>
    internal static JsonNode? Sorted(JsonNode? node) => Sort(node);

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

        // Workspace items hold their references as slots in content order and a neutral value in the content
        // (SPB-07D.3.5), so they are compared after remapping like catalog items. Settings references are optional
        // preferences except the fields of quality rules; every reference of a preset or export profile is required.
        internal void Workspace(XmlBackupWorkspace workspace, XmlBackupCatalog? catalog)
        {
            var settings = XmlIdentity.Workspace;
            var slots = new List<XmlIdentity>();
            var neutral = XmlWorkspaceSlots.Settings(workspace with { EnrichmentPresets = null, ExportProfiles = null, ImageProfiles = null },
                Collect(settings, slots, slot => slot.Path == XmlWorkspaceSlots.SearchField
                    ? XmlWorkspaceSlots.SearchTarget(workspace.Search!, slot.Id, catalog) : new(slot.Kind, slot.Id)));
            // The schema version is the storage format, which the projection derives from the parts the result holds.
            Add(Node(settings, null, "workspace", Canonical(neutral with { SchemaVersion = 0 }), slots: slots));

            foreach (var preset in workspace.EnrichmentPresets ?? [])
            {
                var identity = new XmlIdentity(XmlItemKind.EnrichmentPreset, preset.Id);
                var presetSlots = new List<XmlIdentity>();
                var content = XmlWorkspaceSlots.Enrichment(preset, Collect(identity, presetSlots, slot => new(slot.Kind, slot.Id)));
                Add(Node(identity, null, preset.Name, Canonical(content with { Id = Guid.Empty }), slots: presetSlots,
                    keys: new XmlUniqueKey("enrichment.name", preset.Name, XmlCollation.OrdinalIgnoreCase, Member: "name")));
            }
            foreach (var profile in workspace.ExportProfiles ?? [])
            {
                var identity = new XmlIdentity(XmlItemKind.ExportProfile, profile.Id);
                var profileSlots = new List<XmlIdentity>();
                var content = XmlWorkspaceSlots.Export(profile, Collect(identity, profileSlots, slot => new(slot.Kind, slot.Id)));
                // Export names are unique per source and format.
                Add(Node(identity, null, profile.Name, Canonical(content with { Id = Guid.Empty }), slots: profileSlots,
                    keys: new XmlUniqueKey($"export.name/{profile.Source}/{profile.Format}", profile.Name, XmlCollation.OrdinalIgnoreCase, Member: "name")));
            }
            foreach (var image in workspace.ImageProfiles ?? [])
                Add(Node(new(XmlItemKind.ImageProfile, image.Id), null, image.Name, Canonical(image with { Id = Guid.Empty }),
                    keys: new XmlUniqueKey("image.name", image.Name, XmlCollation.OrdinalIgnoreCase, Member: "name")));
        }

        // Records each reference as a slot and an edge of its owner and leaves an empty GUID in the content.
        private XmlWorkspaceSlots.Rewrite Collect(XmlIdentity owner, List<XmlIdentity> slots, Func<XmlPreferenceSlot, XmlIdentity> target) =>
            slot =>
            {
                var identity = target(slot);
                slots.Add(identity);
                Edge(owner, identity, XmlReferenceKind.Preference, slot.Required);
                return Guid.Empty;
            };
    }
}
