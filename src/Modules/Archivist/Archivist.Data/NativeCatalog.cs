using System.Text.Json;
using System.Text.Json.Nodes;

namespace RadimHub.Archivist;

/// <summary>
/// The versioned catalogue document. "catalog" keeps the 1.7.0 sections with every unknown or unusual value; only IDs that
/// cannot identify a record are replaced, and each replacement is recorded with the original value and type. Links stay
/// exactly as they were: an ambiguous one is a recorded conflict, not a guess. Unknown members of the envelope survive.
/// </summary>
public sealed class NativeCatalog
{
    public const string Format = "radimnexus.archivist.catalog";
    public const int SchemaVersion = 1;
    /// <summary>The envelope wraps the source a few levels deeper than the source itself may be.</summary>
    internal const int MaxDepth = StrictJson.MaxDepth + 8;

    private NativeCatalog(JsonObject root) => Root = root;

    public JsonObject Root { get; }
    public JsonObject Source => Root["source"]!.AsObject();
    public JsonObject Catalog => Root["catalog"]!.AsObject();
    public JsonArray Identities => Root["identities"]!.AsArray();
    public JsonArray Conflicts => Root["conflicts"]!.AsArray();
    public JsonArray SetAside => Root["setAside"]!.AsArray();
    /// <summary>Result of the media reconciliation, if it was part of the import.</summary>
    public JsonObject? Media => Root["media"] as JsonObject;
    public JsonArray Records => Catalog["postcards"]!.AsArray();
    public JsonArray Collections => Catalog["collections"] as JsonArray ?? [];
    public IEnumerable<CatalogItem> Items => Records.Select(r => new CatalogItem(r!.AsObject()));

    private const string CreatedHere = "created";
    /// <summary>Started empty in this application, so there is no source and no report of an import.</summary>
    public bool IsCreated => StrictJson.Text(Source["contract"]) == CreatedHere;

    public static NativeCatalog CreateEmpty() => Create(new() { ["application"] = "RadimNexus", ["contract"] = CreatedHere, ["shape"] = "object" },
        new() { ["postcards"] = new JsonArray(), ["collections"] = new JsonArray() }, [], [], [], null);

    internal static NativeCatalog Create(JsonObject source, JsonObject catalog, JsonArray identities, JsonArray conflicts, JsonArray setAside, JsonObject? media)
    {
        var root = new JsonObject
        {
            ["format"] = Format, ["schemaVersion"] = SchemaVersion, ["source"] = source, ["catalog"] = catalog,
            ["identities"] = identities, ["conflicts"] = conflicts, ["setAside"] = setAside
        };
        if (media != null) root["media"] = media;
        return Validated(root);
    }

    public static NativeCatalog Load(ReadOnlyMemory<byte> bytes) =>
        Validated(StrictJson.Parse(bytes, MaxDepth) as JsonObject ?? throw new MigrationException("notNative", "Soubor není katalog Archivistu."));

    public byte[] ToBytes() => StrictJson.Write(Validated(Root).Root);

    private static NativeCatalog Validated(JsonObject root)
    {
        if (StrictJson.Text(root["format"]) != Format) throw new MigrationException("notNative", "Soubor není katalog Archivistu.");
        if (root["schemaVersion"] is not JsonValue version || version.GetValueKind() != JsonValueKind.Number || !int.TryParse(version.ToJsonString(), out int number) || number < 1)
            throw Invalid("schemaVersion");
        // A newer document is refused before anything else is read, so that an older module can never rewrite it.
        if (number > SchemaVersion) throw new MigrationException("newerSchema", $"Katalog má novější schéma {number}. Tato verze zná nejvýš {SchemaVersion}.");
        // Future migrations of older schemas belong here, one step per version, followed by the same validation.
        if (root["source"] is not JsonObject || root["catalog"] is not JsonObject catalog) throw Invalid("sections");
        foreach (string name in (string[])["identities", "conflicts", "setAside"])
            if (root[name] is not JsonArray list || list.Any(i => i is not JsonObject)) throw Invalid(name);
        if (root.ContainsKey("media") && root["media"] is not JsonObject) throw Invalid("media");
        RequireIds(catalog["postcards"] as JsonArray ?? throw Invalid("postcards"), "postcards");
        if (StrictJson.Kind(catalog["collections"]) != JsonValueKind.Null)
            RequireIds(catalog["collections"] as JsonArray ?? throw Invalid("collections"), "collections");
        return new(root);
    }

    private static void RequireIds(JsonArray list, string section)
    {
        var seen = new HashSet<string>(StringComparer.Ordinal);
        if (list.Any(i => i is not JsonObject item || StrictJson.Text(item["id"]) is not { } id || LegacyContract.Trim(id).Length == 0 || !seen.Add(id)))
            throw Invalid(section);
    }

    private static MigrationException Invalid(string part) => new("invalidNative", $"Katalog Archivistu má neplatnou část {part}.");

    /// <summary>
    /// Rebuilds the imported document from the active records, the recorded identities and the quarantine. Valid for a catalogue
    /// as imported: it proves that the import lost nothing. After the user edits the catalogue, source.json is the original.
    /// </summary>
    public JsonNode ReconstructSource()
    {
        var root = Catalog.DeepClone().AsObject();
        var byId = ((string[])["postcards", "collections"]).SelectMany(s => (root[s] as JsonArray ?? []).Select(i => i!.AsObject()).Select(i => (Key: (s, StrictJson.Text(i["id"])!), Item: i)))
            .ToDictionary(p => p.Key, p => p.Item);
        foreach (var identity in Identities.Select(i => i!.AsObject()))
        {
            var item = byId[(identity["section"]!.GetValue<string>(), identity["id"]!.GetValue<string>())];
            if (identity.TryGetPropertyValue("originalId", out var original)) item["id"] = original?.DeepClone(); else item.Remove("id");
        }
        // Lists first, each in ascending position; then whole sections at their place among the root members.
        foreach (var entry in SetAside.Select(e => e!.AsObject()).OrderBy(e => e["section"]!.GetValue<string>() == "").ThenBy(e => e["index"]!.GetValue<int>()))
        {
            int index = entry["index"]!.GetValue<int>();
            switch (entry["section"]!.GetValue<string>())
            {
                case "": root.Insert(index, entry["name"]!.GetValue<string>(), entry["value"]?.DeepClone()); break;
                case "placeDictionary": root["placeDictionary"]!["items"]!.AsArray().Insert(index, entry["value"]?.DeepClone()); break;
                case var section: root[section]!.AsArray().Insert(index, entry["value"]?.DeepClone()); break;
            }
        }
        if (StrictJson.Text(Source["shape"]) != "array") return root;
        var bare = root["postcards"]!;
        root.Remove("postcards");
        return bare;
    }

    /// <summary>
    /// Applies the user's decision about one link. The original value stays in the conflict entry. A conflict addresses its link
    /// as the n-th of the links with the same original value and remembers how many there were. When that count differs, the
    /// address is no longer certain and the decision is refused; the collection must be analysed again.
    /// </summary>
    public void ResolveLink(string conflictId, string recordId)
    {
        var conflict = Conflicts.Select(c => c!.AsObject()).FirstOrDefault(c => StrictJson.Text(c["id"]) == conflictId && StrictJson.Text(c["state"]) == "open" && c.ContainsKey("field"))
            ?? throw new MigrationException("unknownConflict", "Otevřený konflikt vazby s tímto ID neexistuje.");
        if (conflict["candidates"] is not JsonArray candidates || !candidates.Any(c => StrictJson.Text(c) == recordId) || !Records.Any(r => StrictJson.Text(r!["id"]) == recordId))
            throw new MigrationException("notACandidate", "Zvolený záznam není mezi kandidáty konfliktu.");
        var owner = Collections.Select(c => c!.AsObject()).FirstOrDefault(c => StrictJson.Text(c["id"]) == StrictJson.Text(conflict["owner"])) ?? throw Changed();
        if (StrictJson.Text(conflict["field"]) == "coverPostcardId")
        {
            if (!owner.TryGetPropertyValue("coverPostcardId", out var cover) || !StrictJson.Identical(cover, conflict["value"])) throw Changed();
            owner["coverPostcardId"] = recordId;
        }
        else
        {
            if (owner["postcardIds"] is not JsonArray links || Position(links, conflict) is not { } at) throw Changed();
            // The change can remove or add a repetition for the other open conflicts of this list, so all of them get their
            // address again from the position that they had before. One that was already lost stays lost.
            var others = Conflicts.Select(c => c!.AsObject()).Where(c => c != conflict && StrictJson.Text(c["state"]) == "open" && StrictJson.Text(c["field"]) == "postcardIds" &&
                StrictJson.Text(c["owner"]) == StrictJson.Text(conflict["owner"])).Select(c => (Conflict: c, At: Position(links, c))).ToArray();
            links[at] = recordId;
            foreach (var (other, position) in others)
            {
                other["occurrence"] = position is { } p ? links.Take(p).Count(l => StrictJson.Identical(l, other["value"])) : 0;
                other["repetitions"] = position == null ? 0 : links.Count(l => StrictJson.Identical(l, other["value"]));
            }
        }
        conflict["state"] = "resolved";
        conflict["chosen"] = recordId;

        static MigrationException Changed() => new("linkChanged", "Vazba se od rozboru změnila. Nic nebylo upraveno, sbírku je potřeba rozebrat znovu.");
        static int? Position(JsonArray links, JsonObject conflict)
        {
            var same = Enumerable.Range(0, links.Count).Where(i => StrictJson.Identical(links[i], conflict["value"])).ToArray();
            return Whole(conflict["repetitions"]) == same.Length && Whole(conflict["occurrence"]) is { } n && n >= 0 && n < same.Length ? same[n] : null;
        }
        static int? Whole(JsonNode? value) => StrictJson.Kind(value) == JsonValueKind.Number && int.TryParse(value!.ToJsonString(), out int number) ? number : null;
    }
}
