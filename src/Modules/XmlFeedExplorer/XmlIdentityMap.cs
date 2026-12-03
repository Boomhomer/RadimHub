using System.Collections.Immutable;
using System.Globalization;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using RadimHub.Restore;

namespace RadimHub.Modules.XmlFeedExplorer;

/// <summary>What the plan does with one incoming item.</summary>
internal enum XmlDisposition
{
    /// <summary>The local item has the same identity, parent, content and references.</summary>
    Same,
    /// <summary>As <see cref="Same"/>, but the projection omits local state, which the projection must check.</summary>
    SameProjection,
    /// <summary>The identity does not exist locally.</summary>
    New,
    /// <summary>The incoming content replaces the local item under the same identity.</summary>
    UseIncoming,
    /// <summary>The incoming item is added under a new identity chosen by the user.</summary>
    Copy,
    /// <summary>The local item stays; references from incoming items point to it.</summary>
    KeepLocal,
    /// <summary>The incoming item is not imported and nothing takes its place; references to it must be resolved.</summary>
    Excluded,
    /// <summary>A blocking conflict has no valid decision yet.</summary>
    Unresolved
}

/// <summary>
/// The decision for one incoming identity. <see cref="Name"/> is a confirmed new name or key,
/// <see cref="Number"/> a revision number assigned by the plan.
/// </summary>
internal sealed record XmlIdentityMapEntry(XmlIdentity Incoming, XmlIdentity Result, XmlDisposition Disposition,
    string? Name = null, int? Number = null)
{
    /// <summary>The incoming content becomes part of the result.</summary>
    internal bool Imported => Disposition is XmlDisposition.Same or XmlDisposition.SameProjection or XmlDisposition.New or
        XmlDisposition.UseIncoming or XmlDisposition.Copy;
}

/// <summary>A required reference of an incoming item redirected by the user to another result item of the same kind.</summary>
internal sealed record XmlRetarget(XmlIdentity From, XmlIdentity Original, XmlIdentity Target);

/// <summary>
/// Immutable map from incoming identities to result identities, shared by the merge (D3.3),
/// replace (D3.4) and workspace (D3.5) projections. Only references held by incoming items are
/// remapped; local items keep their own references. The same input and decisions always give the
/// same map and the same canonical bytes.
/// </summary>
internal sealed class XmlIdentityMap
{
    private readonly Dictionary<XmlIdentity, XmlIdentityMapEntry> _entries;
    private readonly Dictionary<(XmlIdentity From, XmlIdentity Original), XmlIdentity> _retargets;

    internal XmlIdentityMap(IEnumerable<XmlIdentityMapEntry> entries, IEnumerable<XmlRetarget> retargets)
    {
        Entries = [.. entries.OrderBy(entry => entry.Incoming, XmlRestoreGraph.Order)];
        Retargets = [.. retargets.OrderBy(item => item.From, XmlRestoreGraph.Order).ThenBy(item => item.Original, XmlRestoreGraph.Order)];
        _entries = Entries.ToDictionary(entry => entry.Incoming);
        _retargets = Retargets.ToDictionary(item => (item.From, item.Original), item => item.Target);
    }

    internal ImmutableArray<XmlIdentityMapEntry> Entries { get; }
    internal ImmutableArray<XmlRetarget> Retargets { get; }

    internal XmlIdentityMapEntry? Find(XmlIdentity incoming) => _entries.GetValueOrDefault(incoming);

    /// <summary>The result identity of a reference held by an incoming item.</summary>
    internal XmlIdentity Resolve(XmlIdentity reference) => Resolve(_entries, reference);

    /// <summary>The target of one reference of an incoming item, after a confirmed retarget.</summary>
    internal XmlIdentity Resolve(XmlIdentity from, XmlIdentity reference) =>
        _retargets.TryGetValue((from, reference), out var target) ? target : Resolve(reference);

    /// <summary>
    /// Decided identities map to their result. Owner-scoped identities follow a copied owner;
    /// references to items outside the incoming graph stay unchanged.
    /// </summary>
    internal static XmlIdentity Resolve(IReadOnlyDictionary<XmlIdentity, XmlIdentityMapEntry> entries, XmlIdentity reference)
    {
        if (entries.TryGetValue(reference, out var entry)) return entry.Result;
        if (reference.Owner is not Guid owner || OwnerKind(reference.Kind) is not { } kind ||
            !entries.TryGetValue(new(kind, owner), out var parent) || parent.Result.Id == owner) return reference;
        return reference.Kind == XmlItemKind.Policy ? XmlIdentity.Policy(parent.Result.Id) : reference with { Owner = parent.Result.Id };
    }

    internal static XmlItemKind? OwnerKind(XmlItemKind kind) => kind switch
    {
        XmlItemKind.LocalBinding => XmlItemKind.Profile,
        XmlItemKind.Policy => XmlItemKind.Feed,
        _ => null
    };

    /// <summary>Canonical UTF-8 JSON stored in <see cref="ComponentRestorePlan.IdentityMap"/> and bound to the confirmation.</summary>
    internal ImmutableArray<byte> Encode()
    {
        var document = new JsonObject
        {
            ["entries"] = new JsonArray([.. Entries.Select(entry =>
            {
                var item = new JsonObject
                {
                    ["disposition"] = entry.Disposition.ToString(),
                    ["incoming"] = Identity(entry.Incoming),
                    ["result"] = Identity(entry.Result)
                };
                if (entry.Name is { } name) item["name"] = name;
                if (entry.Number is int number) item["number"] = number;
                return (JsonNode)item;
            })]),
            ["retargets"] = new JsonArray([.. Retargets.Select(item => (JsonNode)new JsonObject
            {
                ["from"] = Identity(item.From), ["original"] = Identity(item.Original), ["target"] = Identity(item.Target)
            })]),
            ["version"] = 1
        };
        return [.. Encoding.UTF8.GetBytes(Sort(document)!.ToJsonString())];

        static JsonObject Identity(XmlIdentity identity)
        {
            var result = new JsonObject { ["id"] = identity.Id.ToString("D"), ["kind"] = identity.Kind.ToString() };
            if (identity.Key is { } key) result["key"] = key;
            if (identity.Owner is Guid owner) result["owner"] = owner.ToString("D");
            return result;
        }

        static JsonNode? Sort(JsonNode? node) => node switch
        {
            JsonObject obj => new JsonObject(obj.OrderBy(member => member.Key, StringComparer.Ordinal)
                .Select(member => KeyValuePair.Create(member.Key, Sort(member.Value)))),
            JsonArray array => new JsonArray([.. array.Select(Sort)]),
            _ => node?.DeepClone()
        };
    }
}

/// <summary>
/// Builds both graphs, decides every incoming identity from the user's resolutions and validates the
/// remapped result again: identities, parents, uniqueness by each constraint's own collation, required
/// references and predecessor chains. It creates no candidate; the projections (D3.3 to D3.5) own that.
/// </summary>
internal static class XmlRestoreAnalyzer
{
    internal const string RevisionNumber = "revision.number";

    internal static XmlRestoreAnalysis Analyze(XmlRestoreInput input)
    {
        XmlBackupValidation.Check(input.Local);
        XmlBackupValidation.Check(input.Incoming);
        var local = XmlRestoreGraph.Build(input.Local);
        var incoming = XmlRestoreGraph.Build(input.Incoming);
        var decisions = new Dictionary<ConflictKey, RestoreResolution>();
        foreach (var resolution in input.Resolutions)
            if (!decisions.TryAdd(resolution.Key, resolution)) throw new InvalidDataException("XmlRestoreDuplicateResolution");
        return new Analysis(local, incoming, input.Mode, decisions).Run();
    }

    private sealed class Analysis(XmlRestoreGraph local, XmlRestoreGraph incoming, RestoreMode mode,
        Dictionary<ConflictKey, RestoreResolution> decisions)
    {
        private readonly Dictionary<XmlIdentity, XmlIdentityMapEntry> _entries = [];
        private readonly Dictionary<ConflictKey, RestoreConflict> _conflicts = [];
        private readonly List<XmlRetarget> _retargets = [];
        private readonly HashSet<(string Target, Guid Id)> _usedIds =
            [.. local.Nodes.Keys.Concat(incoming.Nodes.Keys).Select(identity => (identity.TargetId, identity.ConflictId))];
        private readonly Dictionary<(string Target, Guid Id), XmlIdentity> _localIds =
            local.Nodes.Keys.ToDictionary(identity => (identity.TargetId, identity.ConflictId));
        // The result: all local items (merge) or kept local items (replace), plus imported incoming items.
        private readonly Dictionary<XmlIdentity, XmlRestoreNode> _result = [];
        private readonly Dictionary<XmlIdentity, XmlIdentity> _importedFrom = [];

        internal XmlRestoreAnalysis Run()
        {
            DecideIdentities();
            BuildResult();
            CheckNames();
            var result = CheckReferences(out var optional);
            CheckPredecessors(result);
            var conflicts = _conflicts.Values
                .OrderBy(c => c.Key.TargetId, StringComparer.Ordinal).ThenBy(c => c.Key.Kind)
                .ThenBy(c => c.Key.ItemId).ThenBy(c => c.Key.RelatedId ?? Guid.Empty).ToImmutableArray();
            return new(mode, local, incoming, new XmlIdentityMap(_entries.Values, _retargets), result, conflicts, optional);
        }

        private XmlIdentity Resolve(XmlIdentity reference) => XmlIdentityMap.Resolve(_entries, reference);

        private void Entry(XmlIdentityMapEntry entry) => _entries[entry.Incoming] = entry;

        private void Conflict(XmlIdentity item, RestoreConflictKind kind, XmlIdentity? related, string description)
        {
            var key = new ConflictKey(item.TargetId, item.ConflictId, kind, related?.ConflictId);
            _conflicts.TryAdd(key, new(key, description));
        }

        private RestoreResolution? Decision(XmlIdentity item, RestoreConflictKind kind, XmlIdentity? related) =>
            decisions.GetValueOrDefault(new ConflictKey(item.TargetId, item.ConflictId, kind, related?.ConflictId));

        // Incoming items are decided in planning order, so owners are decided before the items they own.
        private void DecideIdentities()
        {
            foreach (var node in incoming.Nodes.Values)
            {
                if (node.BuiltIn)
                {
                    Entry(new(node.Identity, node.Identity, XmlDisposition.Same));
                    continue;
                }
                var target = Resolve(node.Identity);
                XmlIdentity? parent = node.Parent is { } p ? Resolve(p) : null;
                if (!local.Nodes.TryGetValue(target, out var existing))
                {
                    // One GUID per target: an unrelated local item with the same conflict ID blocks the import.
                    if (_localIds.TryGetValue((target.TargetId, target.ConflictId), out var other))
                        Decide(node, target, null, other, allowIncoming: false, "Stejné ID používá jiný druh položky.");
                    else
                        Entry(new(node.Identity, target, XmlDisposition.New));
                    continue;
                }

                // Moving an owned item to another owner is never implicit. A field's schema group is
                // presentation, compared as content.
                if (target.Kind != XmlItemKind.Field && existing.Parent != parent)
                {
                    Decide(node, target, null, existing.Parent ?? existing.Identity, allowIncoming: false,
                        "Položka se stejným ID patří jinému nadřazenému objektu.");
                    continue;
                }
                var localEdges = local.From(existing.Identity).Select(edge => (edge.To, edge.Kind, edge.Required)).ToHashSet();
                bool same = existing.Content == node.Content &&
                    localEdges.SetEquals(incoming.From(node.Identity).Select(edge => (Resolve(edge.To), edge.Kind, edge.Required)));
                if (same)
                {
                    bool projection = existing.Evidence == XmlEvidence.ProjectionOnly || node.Evidence == XmlEvidence.ProjectionOnly;
                    Entry(new(node.Identity, target, projection ? XmlDisposition.SameProjection : XmlDisposition.Same));
                    continue;
                }

                // Author revisions are immutable and a semantic field keeps its meaning under one ID.
                bool canTakeOver = target.Kind switch
                {
                    XmlItemKind.Revision or XmlItemKind.Profile or XmlItemKind.LocalBinding => false,
                    XmlItemKind.Field => existing.Meaning == node.Meaning,
                    _ => true
                };
                if (mode == RestoreMode.Replace && canTakeOver && Decision(target, RestoreConflictKind.Identity, null) is null)
                {
                    Entry(new(node.Identity, target, XmlDisposition.UseIncoming));
                    continue;
                }
                Decide(node, target, existing, null, canTakeOver, canTakeOver
                    ? "Stejné ID má odlišná data."
                    : "Stejné ID má odlišný význam nebo neměnný obsah. Lze ponechat místní, nebo vytvořit kopii.");
            }
        }

        // KeepLocal keeps the local item in place of an equal identity; where the local item is a different
        // object (other parent or kind), it only leaves the incoming item out.
        private void Decide(XmlRestoreNode node, XmlIdentity target, XmlRestoreNode? existing, XmlIdentity? related,
            bool allowIncoming, string description)
        {
            var decision = Decision(target, RestoreConflictKind.Identity, related);
            switch (decision?.Choice)
            {
                case RestoreChoice.KeepLocal when existing is not null:
                    Entry(new(node.Identity, existing.Identity, XmlDisposition.KeepLocal));
                    return;
                case RestoreChoice.KeepLocal:
                    Entry(new(node.Identity, node.Identity, XmlDisposition.Excluded));
                    return;
                case RestoreChoice.UseIncoming when allowIncoming:
                    Entry(new(node.Identity, target, XmlDisposition.UseIncoming));
                    return;
                case RestoreChoice.CopyIncoming when Copy(target, decision) is { } copy:
                    Entry(new(node.Identity, copy, XmlDisposition.Copy));
                    return;
                default:
                    Entry(new(node.Identity, target, XmlDisposition.Unresolved));
                    Conflict(target, RestoreConflictKind.Identity, related, description);
                    return;
            }
        }

        // A copy needs a new identity chosen by the user and unused on both sides. Categories are copied
        // under a new text key; owner-scoped items follow their owner and cannot be copied alone.
        private XmlIdentity? Copy(XmlIdentity target, RestoreResolution decision)
        {
            if (XmlIdentityMap.OwnerKind(target.Kind) is not null) return null;
            XmlIdentity copy;
            if (target.Kind == XmlItemKind.Category)
            {
                if (decision.Name is not { } key || !MachineKey(key)) return null;
                copy = XmlIdentity.Category(key);
            }
            else
            {
                if (decision.Id is not Guid id || id == Guid.Empty || XmlIdentityIds.IsDerived(id)) return null;
                copy = target with { Id = id };
            }
            return _usedIds.Add((copy.TargetId, copy.ConflictId)) ? copy : null;
        }

        private static bool MachineKey(string value) => value.Length is > 0 and <= 64 &&
            value.All(ch => char.IsAsciiLetterOrDigit(ch) || ch is '_' or '-');

        private void BuildResult()
        {
            foreach (var node in local.Nodes.Values.Where(node => mode == RestoreMode.Merge || node.BuiltIn))
                _result[node.Identity] = node;
            foreach (var entry in _entries.Values.OrderBy(entry => entry.Incoming, XmlRestoreGraph.Order))
            {
                var node = incoming.Nodes[entry.Incoming];
                if (entry.Disposition == XmlDisposition.KeepLocal)
                    _result[entry.Result] = local.Nodes[entry.Result];
                else if (entry.Imported && !node.BuiltIn && !(mode == RestoreMode.Merge &&
                    entry.Disposition is XmlDisposition.Same or XmlDisposition.SameProjection))
                {
                    _result[entry.Result] = node with { Identity = entry.Result, Parent = node.Parent is { } parent ? Resolve(parent) : null };
                    _importedFrom[entry.Result] = entry.Incoming;
                }
            }
        }

        private bool Imported(XmlIdentity result) => _importedFrom.ContainsKey(result);

        private XmlIdentityMapEntry EntryOf(XmlIdentity result) => _entries[_importedFrom[result]];

        // Uniqueness is checked on the remapped result, scoped by the current parent and compared by the
        // collation of each constraint. The user's decisions are applied first, then every collision that
        // remains blocks, including collisions created by a new name.
        private void CheckNames()
        {
            var renumber = new List<XmlIdentity>();
            foreach (var group in Groups())
            {
                foreach (var (node, key) in group.Where(item => Imported(item.Node.Identity)))
                {
                    if (!Imported(node.Identity)) continue;
                    var other = group.First(item => item.Node.Identity != node.Identity).Node.Identity;
                    var decision = Decision(node.Identity, RestoreConflictKind.Name, other);
                    var entry = EntryOf(node.Identity);
                    if (decision?.Choice == RestoreChoice.KeepLocal)
                        Exclude(entry);
                    else if (key.Constraint == RevisionNumber)
                    {
                        // A copied revision always gets the next free number; another only after a decision.
                        if ((decision?.Choice == RestoreChoice.RenameIncoming || entry.Disposition == XmlDisposition.Copy) &&
                            !renumber.Contains(node.Identity))
                            renumber.Add(node.Identity);
                    }
                    else if (decision is { Choice: RestoreChoice.RenameIncoming, Name: { } name } && ValidName(key.Constraint, name))
                        Entry(entry with { Name = name });
                }
            }

            foreach (var scope in renumber.GroupBy(identity => _result[identity].Parent))
            {
                int next = _result.Values.Where(node => node.Identity.Kind == XmlItemKind.Revision && node.Parent == scope.Key &&
                    !renumber.Contains(node.Identity)).Select(Number).DefaultIfEmpty(0).Max();
                foreach (var identity in scope.OrderBy(identity => Number(_result[identity])).ThenBy(identity => identity, XmlRestoreGraph.Order))
                    Entry(EntryOf(identity) with { Number = ++next });
            }

            foreach (var group in Groups())
                foreach (var (node, key) in group.Where(item => Imported(item.Node.Identity)))
                    Conflict(node.Identity, RestoreConflictKind.Name, group.First(item => item.Node.Identity != node.Identity).Node.Identity,
                        key.Constraint == RevisionNumber ? "Číslo revize už v profilu používá jiná revize."
                        : EntryOf(node.Identity).Name is null ? "Název nebo klíč už používá jiná položka."
                        : "Nový název nebo klíč už používá jiná položka.");

            foreach (var identity in _importedFrom.Keys.ToArray())
            {
                var entry = EntryOf(identity);
                if (entry.Name is null && entry.Number is null) continue;
                var node = _result[identity];
                _result[identity] = node with
                {
                    Name = entry.Number is int number ? $"r{number}" : entry.Name!,
                    Keys = [.. node.Keys.Select(key => Current(node, key))]
                };
            }
        }

        private static int Number(XmlRestoreNode node) =>
            int.Parse(node.Keys.Single(key => key.Constraint == RevisionNumber).Value, CultureInfo.InvariantCulture);

        private List<(XmlRestoreNode Node, XmlUniqueKey Key)[]> Groups() =>
            [.. _result.Values.OrderBy(node => node.Identity, XmlRestoreGraph.Order)
                .SelectMany(node => node.Keys.Select(key => (Node: node, Key: Current(node, key))))
                .GroupBy(item => (item.Key.Scope(item.Node.Parent), item.Key.Normalized))
                .Where(group => group.Count() > 1)
                .Select(group => group.ToArray())];

        private XmlUniqueKey Current(XmlRestoreNode node, XmlUniqueKey key)
        {
            if (!Imported(node.Identity)) return key;
            var entry = EntryOf(node.Identity);
            return key.Constraint == RevisionNumber
                ? entry.Number is int number ? key with { Value = number.ToString(CultureInfo.InvariantCulture) } : key
                : entry.Name is { } name ? key with { Value = name } : key;
        }

        private static bool ValidName(string constraint, string name) => constraint == "field.key"
            ? MachineKey(name)
            : !string.IsNullOrWhiteSpace(name) && name.Length <= 100;

        // Keeping the local side of a name collision drops the incoming item. Under a local identity this
        // restores the local version; otherwise nothing takes its place.
        private void Exclude(XmlIdentityMapEntry entry)
        {
            _importedFrom.Remove(entry.Result);
            if (local.Nodes.TryGetValue(entry.Result, out var existing))
            {
                Entry(entry with { Disposition = XmlDisposition.KeepLocal, Name = null, Number = null });
                _result[entry.Result] = existing;
            }
            else
            {
                Entry(entry with { Result = entry.Incoming, Disposition = XmlDisposition.Excluded, Name = null, Number = null });
                _result.Remove(entry.Result);
            }
        }

        // Required references of imported items, and in a replace also of kept local items, must resolve in the
        // result. Optional workspace preferences that do not resolve are passed to the workspace projection.
        private XmlRestoreGraph CheckReferences(out ImmutableArray<XmlRestoreEdge> optional)
        {
            var edges = new List<XmlRestoreEdge>();
            var dangling = new List<XmlRestoreEdge>();
            var blocked = _entries.Values.Where(entry => entry.Disposition == XmlDisposition.Unresolved).Select(entry => entry.Incoming).ToHashSet();
            var excluded = _entries.Values.Where(entry => entry.Disposition == XmlDisposition.Excluded).Select(entry => entry.Incoming).ToHashSet();
            foreach (var node in _result.Values.OrderBy(node => node.Identity, XmlRestoreGraph.Order).ToArray())
            {
                if (!Imported(node.Identity))
                {
                    // Local items keep their own references; a replace may remove what they need.
                    foreach (var edge in local.From(node.Identity))
                    {
                        edges.Add(edge);
                        if (mode == RestoreMode.Replace && !Resolves(edge, edge.To, node.Identity))
                            Missing(node.Identity, edge, edge.To);
                    }
                    if (mode == RestoreMode.Replace && node.Parent is { } localParent && !_result.ContainsKey(localParent))
                        Conflict(node.Identity, RestoreConflictKind.Reference, localParent, "Nadřazená položka ve výsledku chybí.");
                    continue;
                }

                var from = _importedFrom[node.Identity];
                if (incoming.Nodes[from].Parent is { } parent && !blocked.Contains(parent) &&
                    (excluded.Contains(parent) || !_result.ContainsKey(node.Parent!)))
                    Conflict(node.Identity, RestoreConflictKind.Reference, parent, "Nadřazená položka ve výsledku chybí.");
                foreach (var edge in incoming.From(from))
                {
                    var to = Resolve(edge.To);
                    // References to items with an open identity conflict are reported by that conflict.
                    if (blocked.Contains(edge.To) || (!excluded.Contains(edge.To) && Resolves(edge, to, node.Identity)))
                    {
                        edges.Add(edge with { From = node.Identity, To = to });
                        continue;
                    }
                    if (edge.Required && edge.Kind is not (XmlReferenceKind.Contains or XmlReferenceKind.Predecessor) &&
                        Decision(node.Identity, RestoreConflictKind.Reference, edge.To) is { Choice: RestoreChoice.RetargetReference, Id: Guid id } &&
                        Retarget(edge.To, to, id) is { } target)
                    {
                        _retargets.Add(new(from, edge.To, target));
                        to = target;
                    }
                    else Missing(node.Identity, edge with { To = to }, edge.To);
                    edges.Add(edge with { From = node.Identity, To = to });
                }
            }
            optional = [.. dangling.Distinct()];
            return XmlRestoreGraph.Create(_result.Values, edges.Distinct());

            void Missing(XmlIdentity item, XmlRestoreEdge edge, XmlIdentity original)
            {
                if (edge.Required) Conflict(item, RestoreConflictKind.Reference, original, "Odkaz nemá ve výsledku platný cíl.");
                else dangling.Add(edge with { From = item });
            }
        }

        // A listed child must keep its owner; other references only need an existing target.
        private bool Resolves(XmlRestoreEdge edge, XmlIdentity to, XmlIdentity from) =>
            _result.TryGetValue(to, out var target) && (edge.Kind != XmlReferenceKind.Contains || target.Parent == from);

        // A retarget needs a result item of the same kind. A local binding stays within the owner of the
        // original reference and a semantic field needs the same meaning apart from its key and lineage.
        private XmlIdentity? Retarget(XmlIdentity original, XmlIdentity mapped, Guid id)
        {
            var target = _result.Keys.FirstOrDefault(identity => identity.Kind == mapped.Kind && identity.ConflictId == id);
            if (target is null || (target.Kind == XmlItemKind.LocalBinding && target.Owner != mapped.Owner)) return null;
            if (target.Kind != XmlItemKind.Field) return target;
            return incoming.Nodes.TryGetValue(original, out var source) && Compatible(source.Meaning, _result[target].Meaning) ? target : null;

            static bool Compatible(string a, string b)
            {
                using var first = JsonDocument.Parse(a);
                using var second = JsonDocument.Parse(b);
                return new[] { "category", "type", "unit", "multiple", "physicalTarget" }.All(name => Value(first, name) == Value(second, name));
            }
            static string Value(JsonDocument document, string name) =>
                document.RootElement.TryGetProperty(name, out var value) ? value.GetRawText() : "";
        }

        // Predecessor chains must stay acyclic after combining local and incoming fields.
        private void CheckPredecessors(XmlRestoreGraph result)
        {
            var previous = result.Edges.Where(edge => edge.Kind == XmlReferenceKind.Predecessor)
                .GroupBy(edge => edge.From).ToDictionary(group => group.Key, group => group.First().To);
            foreach (var field in previous.Keys.Where(Imported).OrderBy(field => field, XmlRestoreGraph.Order))
            {
                var seen = new HashSet<XmlIdentity> { field };
                for (var current = field; previous.TryGetValue(current, out var next); current = next)
                    if (!seen.Add(next))
                    {
                        Conflict(field, RestoreConflictKind.Reference, next, "Řetězec předchůdců pole tvoří cyklus.");
                        break;
                    }
            }
        }
    }
}
