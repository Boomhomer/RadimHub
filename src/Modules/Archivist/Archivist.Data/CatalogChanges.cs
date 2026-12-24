using System.Globalization;
using System.Text.Json;
using System.Text.Json.Nodes;

namespace RadimHub.Archivist;

/// <param name="Collections">Names of the collections that lose a confirmed member.</param>
/// <param name="Covers">Names of the collections that lose their cover.</param>
/// <param name="Undecided">Open conflicts that name the record as a possible answer. Their links stay as they are.</param>
public sealed record DeletionImpact(IReadOnlyList<string> Collections, IReadOnlyList<string> Covers, int Undecided);

/// <summary>
/// Changes of whole records. They are made on a copy inside <see cref="CatalogStore.Commit"/>, so a failure leaves nothing
/// half done. The evidence of the import is not touched by any of them.
/// </summary>
public sealed partial class NativeCatalog
{
    /// <summary>Records that were deleted here. The member is optional: an older catalogue does not have it.</summary>
    private JsonArray? Removed => Root["removed"] as JsonArray;

    /// <summary>Adds the draft as a new record and returns its new ID.</summary>
    public string Add(RecordDraft draft, DateTimeOffset now, string? mediaFolder = null)
    {
        if (!draft.IsNew) throw new ArgumentException("The draft belongs to an existing record.", nameof(draft));
        return AddWithId(draft, NextId(mediaFolder), now);
    }

    internal string AddWithId(RecordDraft draft, string id, DateTimeOffset now)
    {
        Records.Add((JsonNode)draft.Build(id, now));
        return id;
    }

    public void Edit(RecordDraft draft, DateTimeOffset now) => draft.Apply(Record(draft.Id!), now);

    private JsonObject Record(string id) => Records.Select(r => r!.AsObject()).FirstOrDefault(r => StrictJson.Text(r["id"]) == id)
        ?? throw new MigrationException("recordMissing", "Záznam už v katalogu není. Nic nebylo uloženo.");

    /// <summary>
    /// Lowest unused P-series ID (reusing gaps from deleted records) that does not collide with any active record,
    /// collection link, open conflict, quarantine entry, or existing Pxxxxxx_* file in <paramref name="mediaFolder"/>.
    /// </summary>
    public string NextId(string? mediaFolder = null) => NextFreeIds(1, mediaFolder)[0];

    /// <summary>Returns <paramref name="count"/> lowest free P-series IDs in ascending order, reusing safe gaps.</summary>
    public IReadOnlyList<string> NextFreeIds(int count, string? mediaFolder = null)
    {
        if (count <= 0) return [];
        var reserved = CollectReservedIds(mediaFolder);
        var result = new List<string>(count);
        long candidate = 1;
        while (result.Count < count)
        {
            string id = "P" + candidate.ToString("D6", CultureInfo.InvariantCulture);
            candidate++;
            if (reserved.Add(id)) result.Add(id);
        }
        return result;
    }

    private HashSet<string> CollectReservedIds(string? mediaFolder)
    {
        var reserved = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        void Reserve(JsonNode? value)
        {
            if (StrictJson.Kind(value) is not (JsonValueKind.String or JsonValueKind.Number)) return;
            string text = LegacyContract.Trim(StrictJson.Text(value) ?? value!.ToJsonString());
            if (text.Length > 0) reserved.Add(text);
        }
        void ReservePrefix(string text)
        {
            if (text.Length < 2 || text[0] is not ('P' or 'p')) return;
            int digits = text.AsSpan(1).IndexOfAnyExceptInRange('0', '9');
            if (digits < 0) digits = text.Length - 1;
            else if (text[digits + 1] != '_') return;
            if (digits is >= 1 and <= 9)
                reserved.Add("P" + long.Parse(text.AsSpan(1, digits), NumberStyles.None, CultureInfo.InvariantCulture).ToString("D6", CultureInfo.InvariantCulture));
        }
        void Links(JsonNode? collection)
        {
            if (collection is not JsonObject owner) return;
            foreach (var link in owner["postcardIds"] as JsonArray ?? []) Reserve(link);
            Reserve(owner["coverPostcardId"]);
        }

        foreach (var item in Items)
        {
            Reserve(item.Raw["id"]);
            foreach (var slot in MediaSlot.Declared(item)) { ReservePrefix(slot.Key); ReservePrefix(slot.ThumbKey); }
        }
        foreach (var collection in Collections) Links(collection);
        foreach (var conflict in Conflicts.OfType<JsonObject>())
        {
            if (StrictJson.Text(conflict["state"]) != "open") continue;
            Reserve(conflict["value"]);
            foreach (var candidate in conflict["candidates"] as JsonArray ?? []) Reserve(candidate);
        }
        foreach (var entry in SetAside.OfType<JsonObject>())
            foreach (var value in entry["value"] is JsonArray list ? list : [entry["value"]?.DeepClone()])
            {
                Links(value);
                Reserve(value is JsonObject item ? item["id"] : value);
            }
        foreach (var key in Media?["orphanBrowserKeys"] as JsonArray ?? []) ReservePrefix(StrictJson.Text(key) ?? "");

        // Protect against colliding with existing Pxxxxxx_* files on disk when media folder is attached.
        if (!string.IsNullOrWhiteSpace(mediaFolder) && Directory.Exists(mediaFolder))
        {
            try
            {
                var opts = new EnumerationOptions { RecurseSubdirectories = true, IgnoreInaccessible = true, AttributesToSkip = FileAttributes.ReparsePoint };
                foreach (string file in Directory.EnumerateFiles(mediaFolder, "P*_*", opts))
                    ReservePrefix(Path.GetFileName(file));
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { }
        }
        return reserved;
    }

    // ---- Collections --------------------------------------------------------------------------------------------------

    /// <summary>IDs of records that the collection surely contains: links under no open conflict that are exactly an ID.</summary>
    internal IEnumerable<string> ConfirmedMembers(JsonObject collection)
    {
        if (collection["postcardIds"] is not JsonArray links) return [];
        var undecided = UndecidedPositions(StrictJson.Text(collection["id"])!, links);
        return Enumerable.Range(0, links.Count).Where(i => !undecided.Contains(i)).Select(i => StrictJson.Text(links[i])).OfType<string>();
    }

    internal IEnumerable<string> UncertainMembers(string collection) => OpenLinks(collection, "postcardIds").SelectMany(c => (c["candidates"] as JsonArray ?? []).Select(StrictJson.Text).OfType<string>()).Distinct(StringComparer.Ordinal);

    private IEnumerable<JsonObject> OpenLinks(string collection, string field) => Conflicts.OfType<JsonObject>().Where(c => StrictJson.Text(c["state"]) == "open" && StrictJson.Text(c["field"]) == field && StrictJson.Text(c["owner"]) == collection);

    // A conflict that has lost its exact address covers every link of the same value.
    private HashSet<int> UndecidedPositions(string collection, JsonArray links)
    {
        var result = new HashSet<int>();
        foreach (var conflict in OpenLinks(collection, "postcardIds"))
            if (Position(links, conflict) is { } at) result.Add(at);
            else result.UnionWith(Enumerable.Range(0, links.Count).Where(i => StrictJson.Identical(links[i], conflict["value"])));
        return result;
    }

    private bool IsConfirmedCover(JsonObject collection, string id) => StrictJson.Text(collection["coverPostcardId"]) == id && !OpenLinks(StrictJson.Text(collection["id"])!, "coverPostcardId").Any();

    private IEnumerable<JsonObject> ConflictsNaming(string id) => Conflicts.OfType<JsonObject>().Where(c => StrictJson.Text(c["state"]) == "open" &&
        (c.ContainsKey("field") || StrictJson.Text(c["section"]) == "postcards") && (c["candidates"] as JsonArray ?? []).Any(v => StrictJson.Text(v) == id));

    /// <summary>What a deletion would change, for the question before it.</summary>
    public DeletionImpact Impact(string id)
    {
        var collections = Collections.OfType<JsonObject>().ToArray();
        static string Name(JsonObject c) => StrictJson.Text(c["name"]) is { Length: > 0 } name ? name : StrictJson.Text(c["id"])!;
        return new([.. collections.Where(c => ConfirmedMembers(c).Contains(id)).Select(Name)], [.. collections.Where(c => IsConfirmedCover(c, id)).Select(Name)], ConflictsNaming(id).Count());
    }

    /// <summary>
    /// Deletes one record together with its confirmed links and covers. An undecided link is nobody's yet, so it stays, and its
    /// conflict notes that one of the possible records is gone. A conflict about similar IDs ends when fewer than two of its
    /// records are left. No file is deleted. What happened is noted in "removed" with IDs only, never with the content.
    /// </summary>
    public void Delete(string id, DateTimeOffset now)
    {
        var record = Record(id);
        var members = new JsonArray(); var covers = new JsonArray(); var touched = new JsonArray();
        foreach (var collection in Collections.OfType<JsonObject>())
        {
            string owner = StrictJson.Text(collection["id"])!;
            bool changed = false;
            if (IsConfirmedCover(collection, id)) { collection["coverPostcardId"] = null; covers.Add((JsonNode)owner); changed = true; }
            if (Unlink(collection, link => link == id)) { members.Add((JsonNode)owner); changed = true; }
            if (changed) Touch(collection, now);
        }
        foreach (var conflict in ConflictsNaming(id).ToArray())
        {
            if (conflict["removedCandidates"] is not JsonArray removed) conflict["removedCandidates"] = removed = [];
            removed.Add((JsonNode)id);
            if (!conflict.ContainsKey("field") && (conflict["candidates"] as JsonArray)!.Count(c => StrictJson.Text(c) is { } other && other != id && Records.Any(r => StrictJson.Text(r!["id"]) == other)) < 2) conflict["state"] = "closed";
            touched.Add(conflict["id"]?.DeepClone());
        }
        Records.Remove(record);
        if (Removed == null) Root["removed"] = new JsonArray();
        Removed!.Add((JsonNode)new JsonObject { ["id"] = id, ["removedAt"] = RecordDraft.Time(now), ["collections"] = members, ["covers"] = covers, ["conflicts"] = touched });
    }

    private static int? Position(JsonArray links, JsonObject conflict)
    {
        var same = Enumerable.Range(0, links.Count).Where(i => StrictJson.Identical(links[i], conflict["value"])).ToArray();
        return Whole(conflict["repetitions"]) == same.Length && Whole(conflict["occurrence"]) is { } n && n >= 0 && n < same.Length ? same[n] : null;
    }

    private static int? Whole(JsonNode? value) => StrictJson.Kind(value) == JsonValueKind.Number && int.TryParse(value!.ToJsonString(), out int number) ? number : null;

    /// <summary>
    /// Changes a list of links and gives the open conflicts of that list their address again from the position that they had
    /// before, because the change can remove, add or move a repetition. One that was already lost stays lost.
    /// </summary>
    private void Readdress(string owner, JsonArray links, JsonObject? decided, Func<int, int> moved, Action change)
    {
        var others = OpenLinks(owner, "postcardIds").Where(c => c != decided).Select(c => (Conflict: c, At: Position(links, c))).ToArray();
        change();
        foreach (var (other, position) in others)
        {
            other["occurrence"] = position is { } p ? links.Take(moved(p)).Count(l => StrictJson.Identical(l, other["value"])) : 0;
            other["repetitions"] = position == null ? 0 : links.Count(l => StrictJson.Identical(l, other["value"]));
        }
    }
}
