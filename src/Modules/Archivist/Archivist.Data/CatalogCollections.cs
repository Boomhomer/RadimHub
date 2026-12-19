using System.Globalization;
using System.Text.Json;
using System.Text.Json.Nodes;

namespace RadimHub.Archivist;

/// <param name="Members">Records that the collection surely contains.</param>
/// <param name="Undecided">Links under an open conflict. Nobody knows yet which record they mean.</param>
/// <param name="Cover">The record of the cover, or null.</param>
/// <param name="CoverUndecided">The cover is under an open conflict; its original value stays there.</param>
/// <param name="Fixed">The list of links has an unusual shape, so the membership cannot be changed here.</param>
public sealed record CollectionInfo(string Id, string Code, string Name, string Description, IReadOnlyList<string> Members, int Undecided, string? Cover, bool CoverUndecided, bool Fixed);

/// <param name="Changed">Records that the operation adds or removes.</param>
/// <param name="Unchanged">Records that already are, or already are not, members.</param>
/// <param name="Blocked">Records whose link could not be told from an undecided one of the same value.</param>
/// <param name="LosesCover">The removal takes away the cover.</param>
public sealed record MembershipImpact(IReadOnlyList<string> Changed, int Unchanged, int Blocked, bool LosesCover);

/// <summary>
/// Collections. Every change keeps the ID, the code, the order and the undecided links. A link under an open conflict is
/// neither a membership nor free to be rewritten; only a decision of the user about it closes the conflict.
/// </summary>
public sealed partial class NativeCatalog
{
    private const string CodeCounter = "nextCollectionCodeNumber";

    private JsonObject Collection(string id) => Collections.OfType<JsonObject>().FirstOrDefault(c => StrictJson.Text(c["id"]) == id)
        ?? throw new MigrationException("recordMissing", "Kolekce už v katalogu není. Nic nebylo uloženo.");

    private HashSet<string> RecordIds() => [.. Records.Select(r => StrictJson.Text(r!["id"])!)];

    /// <summary>In the order of the file.</summary>
    public IReadOnlyList<CollectionInfo> DescribeCollections()
    {
        var records = RecordIds();
        return [.. Collections.OfType<JsonObject>().Select(c =>
        {
            string id = StrictJson.Text(c["id"])!;
            bool open = OpenLinks(id, "coverPostcardId").Any();
            return new CollectionInfo(id, new CatalogItem(c).Text("code"), new CatalogItem(c).Text("name"), new CatalogItem(c).Text("description"),
                [.. ConfirmedMembers(c).Where(records.Contains).Distinct(StringComparer.Ordinal)], OpenLinks(id, "postcardIds").Count(),
                !open && StrictJson.Text(c["coverPostcardId"]) is { } cover && records.Contains(cover) ? cover : null, open, c["postcardIds"] is not (null or JsonArray));
        })];
    }

    /// <summary>A new empty collection with the next code of the series. An empty name becomes a general one, as in 1.7.0.</summary>
    public string AddCollection(string name, string description, DateTimeOffset now)
    {
        if (Catalog["collections"] is null) Catalog["collections"] = new JsonArray();
        string id = "col_" + Guid.NewGuid().ToString("D"), code = NextCode();
        long time = now.ToUnixTimeMilliseconds();
        Collections.Add((JsonNode)new JsonObject
        {
            ["id"] = id, ["code"] = code, ["name"] = name.Trim() is { Length: > 0 } given ? given : "Nová kolekce", ["description"] = description.Trim(),
            ["createdAt"] = time, ["updatedAt"] = time, ["coverPostcardId"] = null, ["postcardIds"] = new JsonArray()
        });
        return id;
    }

    // The counter survives deletions, so a code is not given twice. A lagging counter cannot move the series backwards,
    // and an unusual non-integer counter stays what it is.
    private string NextCode()
    {
        static string Code(long number) => "S" + number.ToString("D4", CultureInfo.InvariantCulture);
        static long? WholeLong(JsonNode? value) => StrictJson.Kind(value) == JsonValueKind.Number && long.TryParse(value!.ToJsonString(), NumberStyles.AllowLeadingSign, CultureInfo.InvariantCulture, out long number) ? number : null;
        static MigrationException Overflow() => new("codeLimit", "Číselná řada kódů kolekcí dosáhla svého stropu. Nic nebylo uloženo.");
        var used = Collections.OfType<JsonObject>().Select(c => StrictJson.Text(c["code"])).OfType<string>().ToHashSet(StringComparer.OrdinalIgnoreCase);
        long highest = used.Select(c => c.Length > 1 && c[0] is 'S' or 's' && long.TryParse(c.AsSpan(1), NumberStyles.None, CultureInfo.InvariantCulture, out long n) && n > 0 ? n : 0).DefaultIfEmpty().Max();
        if (highest == long.MaxValue) throw Overflow();
        var meta = Catalog["meta"];
        long? stored = WholeLong((meta as JsonObject)?[CodeCounter]);
        if (stored == long.MaxValue) throw Overflow();
        long next = Math.Max(stored is > 0 ? stored.Value : 0, highest + 1);
        while (used.Contains(Code(next)))
        {
            if (next == long.MaxValue) throw Overflow();
            next++;
        }
        if (next == long.MaxValue) throw Overflow();
        if (meta is null) Catalog["meta"] = meta = new JsonObject();
        if (meta is JsonObject notes && (StrictJson.Kind(notes[CodeCounter]) == JsonValueKind.Null || WholeLong(notes[CodeCounter]) is not null)) notes[CodeCounter] = next + 1;
        return Code(next);
    }

    public void EditCollection(string id, string name, string description, DateTimeOffset now)
    {
        var collection = Collection(id);
        bool changed = false;
        foreach (var (field, value) in new[] { ("name", name.Trim()), ("description", description.Trim()) })
            if (new CatalogItem(collection).Text(field).Trim() != value && StrictJson.Kind(collection[field]) is not (JsonValueKind.Object or JsonValueKind.Array)) { collection[field] = value; changed = true; }
        if (changed) Touch(collection, now);
    }

    // Milliseconds as everywhere in the collections of 1.7.0. A time written otherwise stays.
    private static void Touch(JsonObject collection, DateTimeOffset now)
    {
        if (StrictJson.Kind(collection["updatedAt"]) is JsonValueKind.Number or JsonValueKind.Null) collection["updatedAt"] = now.ToUnixTimeMilliseconds();
    }

    /// <param name="add">Adding, or removing.</param>
    public MembershipImpact PreviewMembers(string collection, IEnumerable<string> records, bool add)
    {
        var owner = Collection(collection);
        if (owner["postcardIds"] is not (null or JsonArray)) throw new MigrationException("unusualLinks", "Seznam záznamů této kolekce má neobvyklou podobu, proto se nemění.");
        var members = ConfirmedMembers(owner).ToHashSet(StringComparer.Ordinal);
        var exists = RecordIds();
        string[] asked = [.. records.Where(exists.Contains).Distinct(StringComparer.Ordinal)];
        // A conflict without its exact address covers every link of its value, a new one as well.
        var blocked = owner["postcardIds"] is JsonArray links ? OpenLinks(collection, "postcardIds").Where(c => Position(links, c) == null).Select(c => StrictJson.Text(c["value"])).OfType<string>().ToHashSet(StringComparer.Ordinal) : [];
        string[] different = [.. asked.Where(r => members.Contains(r) != add)], changed = [.. different.Where(r => !blocked.Contains(r))];
        return new(changed, asked.Length - different.Length, different.Length - changed.Length, !add && StrictJson.Text(owner["coverPostcardId"]) is { } cover && IsConfirmedCover(owner, cover) && changed.Contains(cover));
    }

    /// <summary>Adds the records that are not members yet at the end, in the given order.</summary>
    public MembershipImpact AddMembers(string collection, IEnumerable<string> records, DateTimeOffset now)
    {
        var impact = PreviewMembers(collection, records, add: true);
        if (impact.Changed.Count == 0) return impact;
        var owner = Collection(collection);
        if (owner["postcardIds"] is not JsonArray links) owner["postcardIds"] = links = [];
        Readdress(collection, links, null, position => position, () => { foreach (string record in impact.Changed) links.Add((JsonNode)record); });
        Touch(owner, now);
        return impact;
    }

    /// <summary>Takes away the confirmed links of the records, and the cover with them. The records themselves do not change.</summary>
    public MembershipImpact RemoveMembers(string collection, IEnumerable<string> records, DateTimeOffset now)
    {
        var impact = PreviewMembers(collection, records, add: false);
        if (impact.Changed.Count == 0) return impact;
        var owner = Collection(collection);
        var gone = impact.Changed.ToHashSet(StringComparer.Ordinal);
        Unlink(owner, gone.Contains);
        if (impact.LosesCover) owner["coverPostcardId"] = null;
        Touch(owner, now);
        return impact;
    }

    /// <summary>Removes the confirmed links that match. False when there was none.</summary>
    private bool Unlink(JsonObject collection, Func<string, bool> match)
    {
        if (collection["postcardIds"] is not JsonArray links) return false;
        string owner = StrictJson.Text(collection["id"])!;
        var undecided = UndecidedPositions(owner, links);
        int[] gone = [.. Enumerable.Range(0, links.Count).Where(i => !undecided.Contains(i) && StrictJson.Text(links[i]) is { } id && match(id))];
        if (gone.Length == 0) return false;
        Readdress(owner, links, null, position => position - gone.Count(g => g < position), () => { foreach (int i in gone.Reverse()) links.RemoveAt(i); });
        return true;
    }

    /// <summary>Sets a confirmed member as the cover.</summary>
    /// <param name="decide">The user was told that the cover is under an open conflict and decides it by this choice.</param>
    public void SetCover(string collection, string record, DateTimeOffset now, bool decide = false)
    {
        var owner = Collection(collection);
        if (!ConfirmedMembers(owner).Contains(record) || !Records.Any(r => StrictJson.Text(r!["id"]) == record))
            throw new MigrationException("notAMember", "Titulní může být jen záznam, který je potvrzeným členem kolekce. Nic nebylo uloženo.");
        var open = OpenLinks(collection, "coverPostcardId").ToArray();
        if (open.Length > 0 && !decide) throw new MigrationException("undecidedCover", "Titulní záznam kolekce je nerozhodnutý z importu. Nic nebylo uloženo.");
        foreach (var conflict in open) { conflict["state"] = "resolved"; conflict["chosen"] = record; }
        owner["coverPostcardId"] = record;
        Touch(owner, now);
    }

    /// <summary>
    /// Deletes the collection only: its records and their images stay. Its undecided links lose their owner, so their conflicts
    /// are closed; the original values remain in them and in the stored source of the import.
    /// </summary>
    public void DeleteCollection(string id)
    {
        var collection = Collection(id);
        foreach (var conflict in OpenLinks(id, "postcardIds").Concat(OpenLinks(id, "coverPostcardId")).ToArray()) { conflict["state"] = "closed"; conflict["ownerRemoved"] = true; }
        foreach (var conflict in Conflicts.OfType<JsonObject>().Where(c => StrictJson.Text(c["state"]) == "open" && StrictJson.Text(c["section"]) == "collections" && (c["candidates"] as JsonArray ?? []).Any(v => StrictJson.Text(v) == id)).ToArray())
        {
            if (conflict["removedCandidates"] is not JsonArray removed) conflict["removedCandidates"] = removed = [];
            removed.Add((JsonNode)id);
            if ((conflict["candidates"] as JsonArray)!.Count(c => StrictJson.Text(c) is { } other && other != id && Collections.Any(r => StrictJson.Text(r!["id"]) == other)) < 2) conflict["state"] = "closed";
        }
        Collections.Remove(collection);
    }
}
