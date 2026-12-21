using System.Globalization;
using System.Text.Json;
using System.Text.Json.Nodes;

namespace RadimHub.Archivist;

/// <param name="Index">The position in the stored list, which is how an entry is addressed.</param>
public sealed record PlaceEntry(int Index, string Id, string Czech, string German, IReadOnlyList<string> Aliases, string? CountryCode = null)
{
    internal string Signature => PlaceDictionary.Signature(Czech, German, CountryCode);
}

public enum PlaceWarningKind { MoreGerman, MoreCzech, SimilarGerman, SimilarCzech }

/// <param name="Id">The same text as in 1.7.0, so what was ignored there is ignored here.</param>
/// <param name="Shared">The name that the entries have in common.</param>
/// <param name="Kept">The first entry; its value is the one that stays.</param>
public sealed record PlaceWarning(string Id, PlaceWarningKind Kind, string Shared, PlaceEntry Kept, IReadOnlyList<PlaceEntry> Others)
{
    /// <summary>The differing values are the German ones.</summary>
    public bool ByGerman => Kind is PlaceWarningKind.MoreGerman or PlaceWarningKind.SimilarGerman;
    public string ValueOf(PlaceEntry entry) => ByGerman ? entry.German : entry.Czech;
}

/// <param name="Add">New entries.</param>
/// <param name="Extend">Existing entries that get new aliases.</param>
/// <param name="Skipped">Entries of the file without both names.</param>
/// <param name="Ignored">New ignored warnings.</param>
public sealed record PlaceImport(int Add, int Extend, int Skipped, int Ignored)
{
    internal IReadOnlyList<PlaceEntry> Entries { get; init; } = [];
    internal IReadOnlyList<string> Warnings { get; init; } = [];
    public bool IsEmpty => Add + Extend + Ignored == 0;
}

/// <param name="German">The German name that goes with the city, or null when the suggestion comes from the records only.</param>
/// <param name="CountryCode">Optional ISO 3166-1 alpha-2 country code from the place dictionary (RV-07B).</param>
public sealed record PlaceSuggestion(string City, string? German, string? CountryCode = null);

/// <summary>Comparing and reading of places, the same as in 1.7.0.</summary>
public static class PlaceDictionary
{
    internal static string Key(string text) => CatalogSearch.Fold(text).Trim();
    /// <summary>One space between words, none around.</summary>
    internal static string Clean(string text) => string.Join(' ', text.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries));
    internal static string Signature(string czech, string german, string? countryCode = null)
    {
        string norm = CountryCatalog.NormalizeCode(countryCode) ?? "";
        return norm.Length > 0
            ? Clean(czech).ToLowerInvariant() + "::" + Clean(german).ToLowerInvariant() + "::" + norm
            : Clean(czech).ToLowerInvariant() + "::" + Clean(german).ToLowerInvariant();
    }

    /// <summary>Aliases without repetitions and without the two names.</summary>
    public static IReadOnlyList<string> Aliases(IEnumerable<string> texts, string czech, string german)
    {
        var seen = new HashSet<string>(StringComparer.Ordinal) { Key(czech), Key(german), "" };
        return [.. texts.Select(Clean).Where(t => seen.Add(Key(t)))];
    }

    internal static PlaceEntry? Read(JsonNode? node, int index) => node is JsonObject item && Clean(StrictJson.Text(item["cz"]) ?? "") is { Length: > 0 } cz && Clean(StrictJson.Text(item["de"]) ?? "") is { Length: > 0 } de
        ? new(index, StrictJson.Text(item["id"]) ?? "", cz, de, Aliases(Texts(item["aliases"]), cz, de), CountryCatalog.NormalizeCode(StrictJson.Text(item["countryCode"]))) : null;

    private static IEnumerable<string> Texts(JsonNode? aliases) => aliases is JsonArray list ? list.Select(StrictJson.Text).OfType<string>() : (StrictJson.Text(aliases) ?? "").Split(',');

    /// <summary>What to offer for a typed beginning: pairs of the dictionary first, then cities of the records by their use.</summary>
    public static IReadOnlyList<PlaceSuggestion> Suggest(string typed, IReadOnlyList<PlaceEntry> places, IReadOnlyList<Facet> cities, int limit = 6)
    {
        string text = Key(typed);
        if (text.Length == 0) return [];
        var paired = places.Select(p => Key(p.Czech)).ToHashSet(StringComparer.Ordinal);
        var all = places.Select(p => (Names: (string[])[Key(p.Czech), Key(p.German), .. p.Aliases.Select(Key)], Offer: new PlaceSuggestion(p.Czech, p.German, p.CountryCode)))
            .Concat(cities.Where(c => c.Key.Length > 0 && !paired.Contains(Key(c.Label))).Select(c => (Names: (string[])[Key(c.Label)], Offer: new PlaceSuggestion(c.Label, null, null)))).ToArray();
        return [.. all.Where(a => a.Names.Any(n => n.StartsWith(text, StringComparison.Ordinal))).Concat(all.Where(a => a.Names.Any(n => n.Contains(text, StringComparison.Ordinal)))).Select(a => a.Offer).Distinct().Take(limit)];
    }

    /// <summary>The warnings of 1.7.0: one name with several counterparts, and counterparts that differ by at most two letters.</summary>
    internal static IReadOnlyList<PlaceWarning> Check(IReadOnlyList<PlaceEntry> entries, IReadOnlySet<string> ignored)
    {
        var result = new List<PlaceWarning>();
        var czech = Repeated(e => Key(e.Czech));
        var german = Repeated(e => Key(e.German));
        foreach (var (key, items) in czech) Several(PlaceWarningKind.MoreGerman, "cz-multi-de:" + key, items[0].Czech, items, e => Key(e.German));
        foreach (var (key, items) in german) Several(PlaceWarningKind.MoreCzech, "de-multi-cz:" + key, items[0].German, items, e => Key(e.Czech));
        foreach (var (_, items) in czech) Similar(PlaceWarningKind.SimilarGerman, "de", items[0].Czech, items, e => Key(e.German));
        foreach (var (_, items) in german) Similar(PlaceWarningKind.SimilarCzech, "cz", items[0].German, items, e => Key(e.Czech));
        return [.. result.Where(w => !ignored.Contains(w.Id)).DistinctBy(w => w.Id, StringComparer.Ordinal)];

        (string Key, PlaceEntry[] Items)[] Repeated(Func<PlaceEntry, string> name) =>
            [.. entries.GroupBy(name, StringComparer.Ordinal).Select(g => (g.Key, Items: g.ToArray())).Where(g => g.Items.Length > 1)];

        void Several(PlaceWarningKind kind, string id, string shared, PlaceEntry[] items, Func<PlaceEntry, string> value)
        {
            var others = items.Where(i => value(i) != value(items[0])).ToArray();
            if (others.Length > 0) result.Add(new(id, kind, shared, items[0], others));
        }
        void Similar(PlaceWarningKind kind, string field, string shared, PlaceEntry[] items, Func<PlaceEntry, string> value)
        {
            for (int i = 0; i < items.Length; i++)
                for (int j = i + 1; j < items.Length; j++)
                    if (value(items[i]) is var a && value(items[j]) is var b && a != b && Distance(a, b) <= 2) result.Add(new($"typo:{field}:{a}:{b}:{shared}", kind, shared, items[i], [items[j]]));
        }
    }

    /// <summary>Levenshtein; more than two is all the same here.</summary>
    private static int Distance(string a, string b)
    {
        if (Math.Abs(a.Length - b.Length) > 2) return 3;
        int[] row = [.. Enumerable.Range(0, b.Length + 1)];
        for (int i = 1; i <= a.Length; i++)
        {
            int diagonal = row[0];
            row[0] = i;
            for (int j = 1; j <= b.Length; j++)
            {
                int above = row[j];
                row[j] = Math.Min(Math.Min(above, row[j - 1]) + 1, diagonal + (a[i - 1] == b[j - 1] ? 0 : 1));
                diagonal = above;
            }
        }
        return row[^1];
    }
}

/// <summary>
/// The dictionary of places: a help for writing. Its changes never rewrite records. Entries without both names are unusual;
/// they stay in the file and are only counted.
/// </summary>
public sealed partial class NativeCatalog
{
    private JsonObject? PlaceSection => Catalog["placeDictionary"] as JsonObject;
    // The oldest catalogues call the list "entries"; 1.7.0 still reads it, so it stays where it is.
    private JsonArray? PlaceItems => PlaceSection is { } section ? section["items"] as JsonArray ?? section["entries"] as JsonArray : null;

    /// <summary>In the order of the file.</summary>
    public IReadOnlyList<PlaceEntry> Places => [.. (PlaceItems ?? []).Select(PlaceDictionary.Read).OfType<PlaceEntry>()];
    public int UnusualPlaces => (PlaceItems?.Count ?? 0) - Places.Count;
    public IReadOnlyList<string> IgnoredPlaceWarnings => [.. (PlaceSection?["ignoredWarnings"] as JsonArray ?? []).Select(StrictJson.Text).OfType<string>()];
    public IReadOnlyList<PlaceWarning> PlaceWarnings() => PlaceDictionary.Check(Places, IgnoredPlaceWarnings.ToHashSet(StringComparer.Ordinal));

    private static MigrationException UnusualDictionary() => new("unusualPlaces", "Slovník míst má v katalogu neobvyklou podobu, proto se nemění.");

    private JsonArray EditablePlaces()
    {
        if (Catalog["placeDictionary"] is null) Catalog["placeDictionary"] = new JsonObject { ["version"] = 1, ["items"] = new JsonArray(), ["ignoredWarnings"] = new JsonArray() };
        if (PlaceItems is { } items) return items;
        if (PlaceSection is not { } section || section["items"] != null || section["entries"] != null) throw UnusualDictionary();
        section["items"] = items = [];
        return items;
    }

    /// <param name="except">The entry that is being edited.</param>
    public string? PlaceProblem(string czech, string german, PlaceEntry? except = null, string? countryCode = null)
    {
        if (PlaceDictionary.Clean(czech).Length == 0) return "Zadejte český název.";
        if (PlaceDictionary.Clean(german).Length == 0) return "Zadejte německý název.";
        if (!RecordDraft.IsWhole(czech) || !RecordDraft.IsWhole(german)) return "Název obsahuje neúplný znak. Napište ho znovu.";
        if (!string.IsNullOrWhiteSpace(countryCode) && CountryCatalog.NormalizeCode(countryCode) == null) return "Neplatný ISO-2 kód země.";
        string signature = PlaceDictionary.Signature(czech, german, countryCode);
        return signature != except?.Signature && Places.Any(p => p.Signature == signature) ? "Tato položka už ve slovníku je." : null;
    }

    public void AddPlace(string czech, string german, IEnumerable<string> aliases, DateTimeOffset now, string? countryCode = null)
    {
        if (PlaceProblem(czech, german, countryCode: countryCode) is { } problem) throw new MigrationException("place", problem);
        Append("", PlaceDictionary.Clean(czech), PlaceDictionary.Clean(german), aliases, now, CountryCatalog.NormalizeCode(countryCode));
    }

    private void Append(string id, string czech, string german, IEnumerable<string> aliases, DateTimeOffset now, string? countryCode = null)
    {
        var items = EditablePlaces();
        var used = items.OfType<JsonObject>().Select(i => StrictJson.Text(i["id"])).OfType<string>().ToHashSet(StringComparer.Ordinal);
        while (string.IsNullOrWhiteSpace(id) || used.Contains(id)) id = string.Create(CultureInfo.InvariantCulture, $"place_{now.ToUnixTimeMilliseconds()}_{Guid.NewGuid().ToString("N")[..6]}");
        var obj = new JsonObject { ["id"] = id, ["cz"] = czech, ["de"] = german, ["aliases"] = TextList(PlaceDictionary.Aliases(aliases, czech, german)) };
        if (CountryCatalog.NormalizeCode(countryCode) is { } cc) obj["countryCode"] = cc;
        items.Add((JsonNode)obj);
    }

    // RV-07B: the optional country travels with the exported dictionary; 1.7.0 and 1.1.0 read only the names and ignore it.
    private static JsonObject WithCountry(JsonObject item, string? code) { if (code != null) item["countryCode"] = code; return item; }

    private static JsonArray TextList(IEnumerable<string> texts) => new([.. texts.Select(t => (JsonNode)t)]);

    private JsonObject Place(PlaceEntry entry) => PlaceItems is { } items && entry.Index < items.Count && PlaceDictionary.Read(items[entry.Index], entry.Index) is { } now && now.Id == entry.Id && now.Signature == entry.Signature
        ? items[entry.Index]!.AsObject() : throw new MigrationException("recordMissing", "Položka slovníku se mezitím změnila. Nic nebylo uloženo.");

    /// <param name="countryCode">Required on purpose: a caller that does not know the country passes <c>entry.CountryCode</c>, so that it is never removed by accident.</param>
    public void EditPlace(PlaceEntry entry, string czech, string german, IEnumerable<string> aliases, string? countryCode)
    {
        if (PlaceProblem(czech, german, entry, countryCode) is { } problem) throw new MigrationException("place", problem);
        var item = Place(entry);
        (czech, german) = (PlaceDictionary.Clean(czech), PlaceDictionary.Clean(german));
        if (czech != entry.Czech) item["cz"] = czech;
        if (german != entry.German) item["de"] = german;
        SetAliases(item, entry, PlaceDictionary.Aliases(aliases, czech, german));
        string? norm = CountryCatalog.NormalizeCode(countryCode);
        if (norm != entry.CountryCode)
        {
            if (norm != null) item["countryCode"] = norm;
            else item.Remove("countryCode");
        }
    }

    // Members that are no text were never shown, so they stay behind the new ones.
    private static void SetAliases(JsonObject item, PlaceEntry entry, IReadOnlyList<string> aliases)
    {
        if (aliases.SequenceEqual(entry.Aliases)) return;
        var list = TextList(aliases);
        foreach (var other in item["aliases"] as JsonArray ?? []) if (StrictJson.Text(other) == null) list.Add(other?.DeepClone());
        item["aliases"] = list;
    }

    public void DeletePlace(PlaceEntry entry) { Place(entry); PlaceItems!.RemoveAt(entry.Index); }

    /// <summary>
    /// The decision of the user about one warning. Both ways keep the first entry: unifying gives its value to the others,
    /// the other way makes aliases of their values. Entries that become the same are joined with all their aliases.
    /// </summary>
    public void SettlePlaceWarning(PlaceWarning warning, bool asAliases)
    {
        var kept = Place(warning.Kept);
        var items = warning.Others.Select(o => (Entry: o, Item: Place(o))).ToArray();
        var aliases = warning.Kept.Aliases.ToList();
        var gone = new List<int>();
        foreach (var (other, item) in items)
        {
            if (asAliases) aliases.Add(warning.ValueOf(other));
            else
            {
                item[warning.ByGerman ? "de" : "cz"] = warning.ValueOf(warning.Kept);
                if (PlaceDictionary.Read(item, other.Index)!.Signature != warning.Kept.Signature) continue;
            }
            aliases.AddRange(other.Aliases);
            gone.Add(other.Index);
        }
        SetAliases(kept, warning.Kept, PlaceDictionary.Aliases(aliases, warning.Kept.Czech, warning.Kept.German));
        foreach (int index in gone.OrderDescending()) PlaceItems!.RemoveAt(index);
    }

    public void IgnorePlaceWarning(string id)
    {
        EditablePlaces();
        var section = PlaceSection!;
        if (section["ignoredWarnings"] is not (null or JsonArray)) throw UnusualDictionary();
        if (section["ignoredWarnings"] is not JsonArray list) section["ignoredWarnings"] = list = [];
        if (!IgnoredPlaceWarnings.Contains(id)) list.Add((JsonNode)id);
    }

    /// <summary>Reads a dictionary exported by 1.7.0 or here, also the older lists, and says what it would change. Writes nothing.</summary>
    public PlaceImport PreviewPlaces(ReadOnlyMemory<byte> file)
    {
        var root = StrictJson.Parse(file);
        var section = root as JsonObject;
        var list = root as JsonArray ?? section?["items"] as JsonArray ?? section?["entries"] as JsonArray ?? throw new MigrationException("notPlaces", "Soubor není slovník míst.");
        var entries = list.Select(PlaceDictionary.Read).OfType<PlaceEntry>().ToArray();
        var own = Places.GroupBy(p => p.Signature, StringComparer.Ordinal).ToDictionary(g => g.Key, g => g.First(), StringComparer.Ordinal);
        var ignored = (section?["ignoredWarnings"] as JsonArray ?? []).Select(StrictJson.Text).OfType<string>().Where(t => t.Trim().Length > 0).Distinct(StringComparer.Ordinal).Except(IgnoredPlaceWarnings, StringComparer.Ordinal).ToArray();
        var read = entries.GroupBy(e => e.Signature, StringComparer.Ordinal).Select(g => g.First() with { Aliases = PlaceDictionary.Aliases(g.SelectMany(e => e.Aliases), g.First().Czech, g.First().German) }).ToArray();
        PlaceEntry[] add = [.. read.Where(e => !own.ContainsKey(e.Signature))];
        PlaceEntry[] extend = [.. read.Where(e => own.TryGetValue(e.Signature, out var known) && PlaceDictionary.Aliases(known.Aliases.Concat(e.Aliases), known.Czech, known.German).Count > known.Aliases.Count)];
        return new(add.Length, extend.Length, list.Count - entries.Length, ignored.Length) { Entries = [.. add, .. extend], Warnings = ignored };
    }

    public void ImportPlaces(PlaceImport import, DateTimeOffset now)
    {
        if (import.IsEmpty) return;
        EditablePlaces();
        var own = Places.GroupBy(p => p.Signature, StringComparer.Ordinal).ToDictionary(g => g.Key, g => g.First(), StringComparer.Ordinal);
        foreach (var entry in import.Entries)
            if (own.TryGetValue(entry.Signature, out var known)) SetAliases(Place(known), known, PlaceDictionary.Aliases(known.Aliases.Concat(entry.Aliases), known.Czech, known.German));
            else Append(entry.Id, entry.Czech, entry.German, entry.Aliases, now, entry.CountryCode);
        foreach (string id in import.Warnings) IgnorePlaceWarning(id);
    }

    /// <summary>The file that 1.7.0 can import. Entries without both names are left out, as it would leave them out too.</summary>
    public byte[] ExportPlaces() => StrictJson.Write(new JsonObject
    {
        ["version"] = 1,
        ["items"] = new JsonArray([.. Places.Select(p => (JsonNode)WithCountry(new JsonObject { ["id"] = p.Id, ["cz"] = p.Czech, ["de"] = p.German, ["aliases"] = TextList(p.Aliases) }, p.CountryCode))]),
        ["ignoredWarnings"] = TextList(IgnoredPlaceWarnings)
    });
}
