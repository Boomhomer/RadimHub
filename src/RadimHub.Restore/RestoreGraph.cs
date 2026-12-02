namespace RadimHub.Restore;

public sealed record RestoreItem(Guid Id, string Name, string Value, WindowsAbsolutePath? Path, Guid[] References);
public sealed record GraphPreview(IReadOnlyList<RestoreItem> Candidate, IReadOnlyList<RestoreChange> Changes,
    IReadOnlyList<RestoreConflict> Conflicts);

/// <summary>Reusable rules for a collection with unique names, optional unique paths and references by stable ID.</summary>
public static class RestoreGraph
{
    public static GraphPreview Plan(string targetId, IEnumerable<RestoreItem> local, IEnumerable<RestoreItem> incoming,
        RestoreMode mode, IReadOnlyList<RestoreResolution> resolutions, PathRemapper paths)
    {
        var original = Index(local);
        var imported = Index(incoming.Select(item => item.Path is { } path ? item with { Path = paths.Remap(path) } : item));
        var decisions = resolutions.ToDictionary(resolution => resolution.Key);
        var result = mode == RestoreMode.Merge ? new Dictionary<Guid, RestoreItem>(original) : new();
        var conflicts = new List<RestoreConflict>();
        var ids = new Dictionary<Guid, Guid>();
        var applied = new HashSet<Guid>();

        foreach (var item in imported.Values)
        {
            var candidate = item;
            if (mode == RestoreMode.Merge && original.TryGetValue(item.Id, out var existing))
            {
                // Identical entries retain their local references during a merge.
                if (Same(existing, item)) continue;
                var key = new ConflictKey(targetId, item.Id, RestoreConflictKind.Identity);
                var resolution = decisions.GetValueOrDefault(key);
                if (resolution?.Choice == RestoreChoice.KeepLocal) continue;
                if (resolution is { Choice: RestoreChoice.CopyIncoming, Id: Guid copyId } &&
                    copyId != Guid.Empty && !result.ContainsKey(copyId) && !imported.ContainsKey(copyId))
                    candidate = candidate with { Id = copyId, Name = resolution.Name ?? candidate.Name };
                else if (resolution?.Choice != RestoreChoice.UseIncoming)
                {
                    conflicts.Add(new(key, "Stejné ID má odlišná data."));
                    continue;
                }
            }

            var collision = result.Values.FirstOrDefault(other => other.Id != candidate.Id && NameMatches(other.Name, candidate.Name));
            if (collision is not null)
            {
                var key = new ConflictKey(targetId, item.Id, RestoreConflictKind.Name, collision.Id);
                var resolution = decisions.GetValueOrDefault(key);
                if (mode == RestoreMode.Merge && resolution?.Choice == RestoreChoice.KeepLocal) continue;
                if (resolution is { Choice: RestoreChoice.RenameIncoming, Name: { } name } && ValidName(name) &&
                    result.Values.All(other => other.Id == candidate.Id || !NameMatches(other.Name, name)))
                    candidate = candidate with { Name = name };
                else
                {
                    conflicts.Add(new(key, "Název již používá jiná položka."));
                    continue;
                }
            }
            if (!ValidName(candidate.Name)) throw new InvalidDataException("Neplatný název obnovené položky.");
            result[candidate.Id] = candidate;
            applied.Add(candidate.Id);
            if (candidate.Id != item.Id) ids.Add(item.Id, candidate.Id);
        }

        foreach (var item in result.Values.ToArray())
        {
            var references = new List<Guid>(item.References.Length);
            foreach (Guid reference in item.References)
            {
                Guid next = applied.Contains(item.Id) ? ids.GetValueOrDefault(reference, reference) : reference;
                if (!result.ContainsKey(next))
                {
                    var key = new ConflictKey(targetId, item.Id, RestoreConflictKind.Reference, reference);
                    if (decisions.GetValueOrDefault(key) is { Choice: RestoreChoice.RetargetReference, Id: Guid target } &&
                        result.ContainsKey(target))
                        next = target;
                    else conflicts.Add(new(key, "Odkaz nemá ve výsledku platný cíl."));
                }
                if (!references.Contains(next)) references.Add(next);
            }
            result[item.Id] = item with { References = references.ToArray() };
        }

        var seenPaths = new Dictionary<string, Guid>(StringComparer.OrdinalIgnoreCase);
        // Preserved entries claim their paths first. IDs break ties within each group.
        var pathOrder = result.Values.OrderBy(item => applied.Contains(item.Id)).ThenBy(item => item.Id).ToArray();
        foreach (var item in pathOrder)
        {
            if (item.Path is { } path && !seenPaths.TryAdd(path.Value, item.Id))
            {
                var key = new ConflictKey(targetId, item.Id, RestoreConflictKind.Path, seenPaths[path.Value]);
                if (applied.Contains(item.Id) &&
                    decisions.GetValueOrDefault(key) is { Choice: RestoreChoice.RemapItemPath, Path: { } replacement } &&
                    result.Values.All(other => other.Id == item.Id ||
                        !string.Equals(other.Path?.Value, replacement.Value, StringComparison.OrdinalIgnoreCase)))
                {
                    result[item.Id] = item with { Path = replacement };
                    seenPaths.Add(replacement.Value, item.Id);
                }
                else conflicts.Add(new(key, "Dvě položky mají stejnou absolutní cestu."));
            }
        }

        var changes = original.Keys.Union(result.Keys).Select(id =>
        {
            var before = original.GetValueOrDefault(id);
            var after = result.GetValueOrDefault(id);
            var kind = before is null ? RestoreChangeKind.Added : after is null ? RestoreChangeKind.Removed :
                Same(before, after) ? RestoreChangeKind.Preserved : RestoreChangeKind.Changed;
            return new RestoreChange(id, kind, before?.Name, after?.Name);
        }).ToArray();
        return new(result.Values.ToArray(), changes, conflicts.ToArray());
    }

    private static Dictionary<Guid, RestoreItem> Index(IEnumerable<RestoreItem> entries)
    {
        var result = new Dictionary<Guid, RestoreItem>();
        foreach (var entry in entries)
            if (entry.Id == Guid.Empty || !ValidName(entry.Name) || entry.References is null || entry.Value is null ||
                entry.References.Contains(Guid.Empty) || entry.References.Distinct().Count() != entry.References.Length ||
                !result.TryAdd(entry.Id, entry))
                throw new InvalidDataException("Neplatná nebo duplicitní položka obnovy.");
        return result;
    }

    private static bool ValidName(string name) => !string.IsNullOrWhiteSpace(name);
    private static bool NameMatches(string a, string b) => a.Trim().Equals(b.Trim(), StringComparison.OrdinalIgnoreCase);
    private static bool Same(RestoreItem a, RestoreItem b) => a.Name == b.Name && a.Value == b.Value &&
        a.Path == b.Path && a.References.SequenceEqual(b.References);
}
