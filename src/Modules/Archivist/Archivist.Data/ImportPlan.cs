using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;

namespace RadimHub.Archivist;

/// <summary>
/// The whole result of an import, computed in memory. Creating it writes nothing. The same source always gives the same
/// bytes and the same <see cref="Id"/>, which the caller repeats to confirm that this very result may be written. The number
/// covers all three files: the source, the catalogue with the media evidence and the report. The plan keeps only its own
/// copies, so nothing that the caller does with the inputs or with the returned objects changes what will be written.
/// </summary>
public sealed class ImportPlan
{
    private ImportPlan(byte[] source, string sourceSha, NativeCatalog catalog, IEnumerable<SectionCount> sections, IEnumerable<Finding> findings)
    {
        SourceBytes = source;
        SourceSha256 = sourceSha;
        CatalogBytes = catalog.ToBytes();
        CatalogSha256 = StrictJson.Sha256(CatalogBytes);
        Sections = Array.AsReadOnly(sections.ToArray());
        Findings = Array.AsReadOnly(findings.ToArray());
        _summary = Describe(catalog);
        var report = Report(catalog);
        Id = Number(SourceSha256, CatalogSha256, report);
        report.Insert(0, "planId", Id);
        _summary.Insert(0, "planId", Id);
        ReportBytes = StrictJson.Write(report);
    }

    private readonly JsonObject _summary;

    public string Id { get; }
    public string SourceSha256 { get; }
    public string CatalogSha256 { get; }
    /// <summary>A new copy each time, read from the planned bytes. Changing it does not change the plan; keep it in a variable.</summary>
    public NativeCatalog Catalog => NativeCatalog.Load(CatalogBytes);
    public IReadOnlyList<SectionCount> Sections { get; }
    public IReadOnlyList<Finding> Findings { get; }
    internal byte[] SourceBytes { get; }
    internal byte[] CatalogBytes { get; }
    internal byte[] ReportBytes { get; }

    /// <param name="media">Optional reconciliation made for this very source, see <see cref="Concordance"/>.</param>
    /// <param name="token">Checked between the phases; nothing is written in any of them.</param>
    public static ImportPlan Create(byte[] source, JsonObject? media = null, CancellationToken token = default, IProgress<double>? progress = null)
    {
        void Step(double done) { token.ThrowIfCancellationRequested(); progress?.Report(done); }
        Step(.05);
        source = [.. source];
        string sha = StrictJson.Sha256(source);
        media = media?.DeepClone().AsObject();
        if (media != null && StrictJson.Text(media["sourceSha256"]) != sha) throw new MigrationException("foreignMedia", "Porovnání obrázků patří k jinému exportu.");
        var root = StrictJson.Parse(source);
        Step(.2);
        var build = new Builder(root);
        Step(.45);
        var origin = new JsonObject { ["application"] = LegacyContract.Application, ["contract"] = "1.7.0", ["shape"] = build.Shape, ["sha256"] = sha, ["bytes"] = source.Length };
        var catalog = NativeCatalog.Create(origin, build.Catalog, build.Identities, build.Conflicts, build.SetAside, media);
        if (media != null && !Concordance.Describes(media, catalog)) throw new MigrationException("invalidMedia", "Porovnání obrázků je poškozené nebo neodpovídá katalogu.");
        var plan = new ImportPlan(source, sha, catalog, build.Sections, build.Findings);
        Step(.7);
        // The proof runs over the bytes that would be written, not over the objects that produced them.
        if (plan.Sections.Any(s => !s.Balanced) || !StrictJson.Identical(NativeCatalog.Load(plan.CatalogBytes).ReconstructSource(), StrictJson.Parse(source)))
            throw new MigrationException("notLossless", "Převod by nezachoval celý zdroj. Nic nebylo zapsáno.");
        Step(1);
        return plan;
    }

    /// <summary>Counts and codes only. Safe to share: no value, ID, name or path.</summary>
    public JsonObject Summary() => _summary.DeepClone().AsObject();

    /// <summary>The complete local report as it will be written. Private: it contains positions, IDs and original values.</summary>
    public JsonObject Details() => StrictJson.Parse(ReportBytes, NativeCatalog.MaxDepth).AsObject();

    private JsonObject Describe(NativeCatalog catalog)
    {
        var media = MediaSlot.Declared(catalog).ToArray();
        return new()
        {
            ["sourceBytes"] = SourceBytes.Length, ["lossless"] = true,
            ["sections"] = new JsonArray([.. Sections.Select(s => (JsonNode)new JsonObject
                { ["section"] = s.Section, ["input"] = s.Input, ["active"] = s.Active, ["quarantined"] = s.Quarantined, ["rejected"] = s.Rejected, ["conflicted"] = s.Conflicted })]),
            ["types"] = Counts(catalog.Items.Select(i => i.IsKnownType ? i.DocumentType : "(other)")),
            ["identitiesAssigned"] = Counts(catalog.Identities.Select(i => StrictJson.Text(i!["reason"])!)),
            ["openConflicts"] = Counts(catalog.Conflicts.Select(c => StrictJson.Text(c!["kind"])!)),
            ["findings"] = new JsonObject(Findings.GroupBy(f => f.Severity).OrderBy(g => g.Key).Select(g => KeyValuePair.Create(g.Key.ToString().ToLowerInvariant(), (JsonNode?)Counts(g.Select(f => f.Code))))),
            // Declarations only. Whether a file or a blob exists is decided by the media inventories, never by this document.
            ["declaredMedia"] = new JsonObject
            {
                ["verified"] = false, ["evidenceAttached"] = catalog.Media != null, ["slots"] = media.Length, ["withRelativePath"] = media.Count(m => m.Path.Length > 0), ["withBrowserKeyOnly"] = media.Count(m => m.Path.Length == 0 && m.Key.Length > 0),
                ["componentPages"] = media.Count(m => m.IsPage), ["embedded"] = media.Count(m => m.Embedded), ["nameOnly"] = media.Count(m => m.Path.Length == 0 && m.Key.Length == 0 && !m.Embedded)
            }
        };
    }

    private JsonObject Report(NativeCatalog catalog)
    {
        var result = _summary.DeepClone().AsObject();
        result["sourceSha256"] = SourceSha256;
        result["catalogSha256"] = CatalogSha256;
        result["findingList"] = new JsonArray([.. Findings.Select(f => (JsonNode)new JsonObject { ["severity"] = f.Severity.ToString().ToLowerInvariant(), ["code"] = f.Code, ["source"] = f.Pointer })]);
        result["identities"] = catalog.Identities.DeepClone();
        result["conflicts"] = catalog.Conflicts.DeepClone();
        result["setAside"] = catalog.SetAside.DeepClone();
        return result;
    }

    private static string Number(string sourceSha, string catalogSha, JsonObject reportWithoutNumber) =>
        StrictJson.Sha256(Encoding.ASCII.GetBytes(sourceSha + catalogSha + StrictJson.Sha256(StrictJson.Write(reportWithoutNumber))))[..16];

    /// <summary>The digest of the catalogue as imported. Null when the report is damaged or belongs to another source.</summary>
    internal static string? ReportedCatalog(byte[] report, string sourceSha)
    {
        try
        {
            if (StrictJson.Parse(report, NativeCatalog.MaxDepth) is not JsonObject root || StrictJson.Text(root["planId"]) is not { } id || StrictJson.Text(root["catalogSha256"]) is not { } catalog ||
                !StrictJson.Write(root).AsSpan().SequenceEqual(report)) return null;
            root.Remove("planId");
            return StrictJson.Text(root["sourceSha256"]) == sourceSha && Number(sourceSha, catalog, root) == id ? catalog : null;
        }
        catch (MigrationException) { return null; }
    }

    internal static JsonObject Counts(IEnumerable<string> values) =>
        new(values.GroupBy(v => v, StringComparer.Ordinal).OrderBy(g => g.Key, StringComparer.Ordinal).Select(g => KeyValuePair.Create(g.Key, (JsonNode?)g.Count())));

    private sealed class Builder
    {
        private readonly HashSet<string> _taken = new(StringComparer.Ordinal);
        private readonly HashSet<string> _conflictedRecords = new(StringComparer.Ordinal), _conflictedCollections = new(StringComparer.Ordinal);

        internal string Shape { get; }
        internal JsonObject Catalog { get; }
        internal JsonArray Identities { get; } = [];
        internal JsonArray Conflicts { get; } = [];
        internal JsonArray SetAside { get; } = [];
        internal List<SectionCount> Sections { get; } = [];
        internal List<Finding> Findings { get; } = [];

        internal Builder(JsonNode root)
        {
            Shape = root is JsonArray ? "array" : "object";
            Catalog = root switch
            {
                JsonArray bare => new() { ["postcards"] = bare },
                JsonObject o when o["postcards"] is JsonArray => o,
                JsonObject o when StrictJson.Text(o["format"]) == NativeCatalog.Format => throw new MigrationException("alreadyNative", "Soubor už je katalog Archivistu, ne export 1.7.0."),
                _ => throw new MigrationException("notACatalogue", "Soubor nemá seznam záznamů postcards.")
            };
            int rootInput = Catalog.Count, rootAside = 0;
            foreach (var (name, i) in Catalog.Select((p, i) => (p.Key, i)).ToArray())
            {
                string pointer = StrictJson.Child("", name);
                if (!LegacyContract.Root.TryGetValue(name, out string? kinds)) Note(Severity.Info, "unknownSection", pointer);
                // 1.7.0 also reads a dictionary that is a plain list; it stays where it is.
                else if (!LegacyContract.Matches(kinds, Catalog[name]) && !(name == "placeDictionary" && Catalog[name] is JsonArray))
                {
                    Aside("", name, i, pointer, "wrongSectionType", Catalog[name]);
                    rootAside++;
                }
            }
            foreach (var entry in SetAside) Catalog.Remove(entry!["name"]!.GetValue<string>());
            if (Shape == "object") Sections.Add(new("(root)", rootInput, rootInput - rootAside, rootAside, 0, 0));

            var records = Catalog["postcards"]!.AsArray();
            var collections = Catalog["collections"] as JsonArray;
            int recordAside = Split("postcards", records), collectionAside = collections == null ? 0 : Split("collections", collections);
            var places = (Catalog["placeDictionary"] as JsonObject)?["items"] as JsonArray;
            int placeAside = places == null ? 0 : Split("placeDictionary", places);

            // IDs and links of the source must never be reused for an assigned ID.
            foreach (var item in records.Concat(collections ?? [])) if (StrictJson.Text(item!["id"]) is { } id) { _taken.Add(id); _taken.Add(LegacyContract.Trim(id)); }
            foreach (var link in (collections ?? []).SelectMany(c => (c!["postcardIds"] as JsonArray ?? []).Append(c["coverPostcardId"]))) if (StrictJson.Text(link) is { } text) _taken.Add(text);

            foreach (var (record, i) in Positions("postcards", records)) DescribeRecord(record, $"/postcards/{i}");
            var index = new OriginalIndex();
            Identify("postcards", records, _conflictedRecords, index);
            if (collections != null)
            {
                foreach (var (collection, i) in Positions("collections", collections)) DescribeCollection(collection, $"/collections/{i}");
                Identify("collections", collections, _conflictedCollections, null);
                foreach (var (collection, i) in Positions("collections", collections)) Link(collection, $"/collections/{i}", i, index);
            }
            if (places != null) foreach (var (place, i) in Positions("placeDictionary", places)) Fields(place, LegacyContract.Place, $"/placeDictionary/items/{i}", "unknownPlaceField");
            Sections.Add(new("postcards", records.Count + recordAside, records.Count, recordAside, 0, _conflictedRecords.Count));
            if (collections != null) Sections.Add(new("collections", collections.Count + collectionAside, collections.Count, collectionAside, 0, _conflictedCollections.Count));
            if (places != null) Sections.Add(new("placeDictionary", places.Count + placeAside, places.Count, placeAside, 0, 0));
        }

        private void Note(Severity severity, string code, string pointer) => Findings.Add(new(severity, code, pointer));

        private void Aside(string section, string? name, int index, string pointer, string reason, JsonNode? value)
        {
            var entry = new JsonObject { ["section"] = section, ["index"] = index, ["source"] = pointer, ["kind"] = StrictJson.Kind(value).ToString().ToLowerInvariant(), ["reason"] = reason };
            if (name != null) entry["name"] = name;
            entry["value"] = value?.DeepClone();
            SetAside.Add(entry);
            Note(Severity.Conflict, reason, pointer);
        }

        private int Split(string section, JsonArray list)
        {
            string parent = section == "placeDictionary" ? "/placeDictionary/items" : "/" + section;
            var positions = Enumerable.Range(0, list.Count).Where(i => list[i] is not JsonObject).ToArray();
            foreach (int i in positions) Aside(section, null, i, $"{parent}/{i}", "notAnObject", list[i]);
            foreach (int i in positions.Reverse()) list.RemoveAt(i);
            return positions.Length;
        }

        /// <summary>Active items with their position in the source.</summary>
        private IEnumerable<(JsonObject Item, int Index)> Positions(string section, JsonArray list)
        {
            var removed = SetAside.Where(e => e!["section"]!.GetValue<string>() == section).Select(e => e!["index"]!.GetValue<int>()).ToHashSet();
            int index = 0;
            foreach (var item in list.ToArray())
            {
                while (removed.Contains(index)) index++;
                yield return (item!.AsObject(), index++);
            }
        }

        private void Identify(string section, JsonArray list, HashSet<string> conflicted, OriginalIndex? index)
        {
            var repeated = list.Select(i => StrictJson.Text(i!["id"])).OfType<string>().GroupBy(id => id, StringComparer.Ordinal).Where(g => g.Count() > 1).Select(g => g.Key).ToHashSet(StringComparer.Ordinal);
            var occurrences = new Dictionary<string, int>(StringComparer.Ordinal);
            var similar = new Dictionary<string, List<(string Id, string? Original)>>(StringComparer.Ordinal);
            foreach (var (item, position) in Positions(section, list))
            {
                bool present = item.TryGetPropertyValue("id", out var original);
                string? text = StrictJson.Text(original);
                string? reason = !present ? "missing" : text == null ? "notText" : LegacyContract.Trim(text).Length == 0 ? "blank" : repeated.Contains(text) ? "duplicate" : null;
                string id = text ?? "";
                if (reason != null)
                {
                    // The ID comes from the content of the whole source record, so neither the position nor a later edit of any
                    // field changes it. Records that are equal in everything are numbered; swapping those makes no difference.
                    string print = StrictJson.Fingerprint(item, 0);
                    int occurrence = occurrences[print] = occurrences.GetValueOrDefault(print) + 1;
                    for (; ; occurrence += 1000)
                    {
                        id = $"MIG-{StrictJson.Fingerprint(item, occurrence)[..16].ToUpperInvariant()}-{(section == "postcards" ? 'R' : 'C')}";
                        if (_taken.Add(id)) break;
                    }
                    var entry = new JsonObject { ["id"] = id, ["section"] = section, ["reason"] = reason, ["sourceIndex"] = position };
                    if (present) { entry["originalId"] = original?.DeepClone(); item["id"] = id; }
                    else item.Insert(0, "id", id);
                    Identities.Add(entry);
                    Note(Severity.Conflict, "identity." + reason, $"/{section}/{position}");
                    conflicted.Add(id);
                }
                index?.Add(present ? original : null, present, id);
                if (present && OriginalIndex.Normalized(original) is { } near)
                    (similar.TryGetValue(near, out var group) ? group : similar[near] = []).Add((id, text));
            }
            foreach (var group in similar.Values.Where(g => g.Count > 1))
            {
                Conflicts.Add(new JsonObject
                {
                    ["id"] = NextConflict(), ["kind"] = group.All(g => g.Original == group[0].Original) ? "identityDuplicate" : "identitySimilar", ["section"] = section,
                    ["candidates"] = new JsonArray([.. group.Select(g => (JsonNode)g.Id)]), ["state"] = "open"
                });
                conflicted.UnionWith(group.Select(g => g.Id));
            }
        }

        private string NextConflict() => $"K{Conflicts.Count + 1:D4}";

        private void Link(JsonObject collection, string pointer, int position, OriginalIndex index)
        {
            var repetitions = new List<(JsonNode? Value, int Count)>();
            var links = collection["postcardIds"] as JsonArray ?? [];
            for (int i = 0; i < links.Count; i++)
            {
                int at = repetitions.FindIndex(r => StrictJson.Identical(r.Value, links[i]));
                int occurrence = at < 0 ? 0 : repetitions[at].Count;
                if (at < 0) repetitions.Add((links[i], 1)); else { repetitions[at] = (links[i], occurrence + 1); Note(Severity.Warning, "linkRepeated", $"{pointer}/postcardIds/{i}"); }
                Check("postcardIds", links[i], occurrence, $"{pointer}/postcardIds/{i}");
            }
            var cover = collection["coverPostcardId"];
            if (StrictJson.Kind(cover) == JsonValueKind.Null || StrictJson.Text(cover) == "") return;
            Check("coverPostcardId", cover, 0, $"{pointer}/coverPostcardId");
            if (!links.Any(l => StrictJson.Identical(l, cover))) Note(Severity.Warning, "coverNotMember", $"{pointer}/coverPostcardId");

            void Check(string field, JsonNode? value, int occurrence, string source)
            {
                var candidates = index.Candidates(value);
                // Only a text that names exactly one record, with no other record that 1.7.0 would treat as the same, is certain.
                if (candidates is [var only] && StrictJson.Text(value) == only) return;
                string kind = value is JsonObject or JsonArray || StrictJson.Kind(value) is JsonValueKind.Null or JsonValueKind.True or JsonValueKind.False ? "linkInvalid"
                    : candidates.Count switch { 0 => "linkDangling", 1 => "linkUnconfirmed", _ => "linkAmbiguous" };
                string owner = StrictJson.Text(collection["id"])!;
                Conflicts.Add(new JsonObject
                {
                    ["id"] = NextConflict(), ["kind"] = kind, ["section"] = "collections", ["owner"] = owner, ["field"] = field, ["occurrence"] = occurrence, ["repetitions"] = field == "postcardIds" ? links.Count(l => StrictJson.Identical(l, value)) : 1, ["source"] = source,
                    ["value"] = value?.DeepClone(), ["candidates"] = new JsonArray([.. candidates.Select(c => (JsonNode)c)]), ["state"] = "open"
                });
                Note(Severity.Conflict, kind, source);
                _conflictedCollections.Add(owner);
                _conflictedRecords.UnionWith(candidates);
            }
        }

        private void Fields(JsonObject item, Dictionary<string, string> known, string pointer, string unknown)
        {
            foreach (var (name, value) in item)
                if (!known.TryGetValue(name, out string? kinds)) Note(Severity.Info, unknown, StrictJson.Child(pointer, name));
                else if (name != "id" && !LegacyContract.Matches(kinds, value)) Note(Severity.Warning, "unexpectedType", StrictJson.Child(pointer, name));
        }

        private void DescribeCollection(JsonObject collection, string pointer) => Fields(collection, LegacyContract.Collection, pointer, "unknownCollectionField");

        private void DescribeRecord(JsonObject record, string pointer)
        {
            Fields(record, LegacyContract.Record, pointer, "unknownRecordField");
            var item = new CatalogItem(record);
            if (!item.IsKnownType) Note(Severity.Warning, record.ContainsKey("documentType") ? "unknownDocumentType" : "missingDocumentType", pointer + "/documentType");
            if (record["location"] is JsonObject location)
            {
                Fields(location, LegacyContract.Location, pointer + "/location", "unknownLocationField");
                if (item.Position is { } place && (Math.Abs(place.Latitude) > 90 || Math.Abs(place.Longitude) > 180)) Note(Severity.Warning, "positionOutOfRange", pointer + "/location");
            }
            foreach (string side in (string[])["Front", "Back"])
                if (StrictJson.Text(record[$"image{side}RelativePath"]) is { Length: > 0 } path && RelativePath.Refusal(path, out _) != null) Note(Severity.Warning, "unsafePath", $"{pointer}/image{side}RelativePath");
            if (StrictJson.Text(record["wishlistSourceUrl"]) is { Length: > 0 } url && !(Uri.TryCreate(url, UriKind.Absolute, out var uri) && uri.Scheme is "http" or "https"))
                Note(Severity.Warning, "unsafeLink", pointer + "/wishlistSourceUrl");
            if (record["components"] is JsonArray components) Parts(components, pointer + "/components", component: true);
        }

        private void Parts(JsonArray list, string pointer, bool component)
        {
            string name = component ? "component" : "page";
            var ids = new HashSet<string>(StringComparer.Ordinal);
            for (int i = 0; i < list.Count; i++)
            {
                string at = $"{pointer}/{i}";
                if (list[i] is not JsonObject part) { Note(Severity.Warning, name + "NotAnObject", at); continue; }
                Fields(part, component ? LegacyContract.Component : LegacyContract.Page, at, component ? "unknownComponentField" : "unknownPageField");
                if (StrictJson.Text(part["id"]) is not { } id || !ids.Add(LegacyContract.Trim(id))) Note(Severity.Warning, name + "IdNotUnique", at);
                if (!component) continue;
                if (!LegacyContract.Components.Contains(StrictJson.Text(part["componentType"]))) Note(Severity.Warning, "unknownComponentType", at);
                if (part["pages"] is JsonArray pages) Parts(pages, at + "/pages", component: false);
            }
        }
    }

    /// <summary>Records by the ID they had in the source. Normalization only finds rivals, it never decides.</summary>
    private sealed class OriginalIndex
    {
        private readonly Dictionary<string, List<string>> _records = new(StringComparer.Ordinal);

        internal void Add(JsonNode? original, bool present, string id)
        {
            if (present && Normalized(original) is { } key) (_records.TryGetValue(key, out var list) ? list : _records[key] = []).Add(id);
        }

        internal IReadOnlyList<string> Candidates(JsonNode? link) => Normalized(link) is { } key && _records.TryGetValue(key, out var list) ? list : [];

        // 1.7.0 compares String(id).trim(). NFC additionally pairs the two encodings of the same accented letter.
        internal static string? Normalized(JsonNode? id) => StrictJson.Kind(id) switch
        {
            JsonValueKind.String when LegacyContract.Trim(StrictJson.Text(id)!) is { Length: > 0 } text => text.Normalize(NormalizationForm.FormC),
            JsonValueKind.Number => id!.ToJsonString(),
            _ => null
        };
    }
}
