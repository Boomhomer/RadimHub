using System.Globalization;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.RegularExpressions;

namespace RadimHub.Archivist;

/// <summary>
/// What PostcardCollector 1.7.0 itself would keep of a file after loading and saving it. A model of its own normalization
/// (normalize.js, document-type-schema.js, collections/utils.js, core/utils.js at fd444d55), used only to tell the user in
/// advance what the old application would lose. The tests compare it with the real code.
/// </summary>
internal static partial class Legacy170
{
    /// <summary>Stands for an ID that 1.7.0 would generate. The export never needs one; a source can.</summary>
    internal const string Generated = "(generated)";

    internal static JsonObject Import(JsonNode source)
    {
        JsonObject? root = source as JsonObject;
        var records = new JsonArray();
        var ids = new HashSet<string>(StringComparer.Ordinal);
        foreach (var raw in source as JsonArray ?? root?["postcards"] as JsonArray ?? [])
        {
            var record = Record(raw as JsonObject ?? []);
            if (ids.Add(StrictJson.Text(record["id"])!)) records.Add(record);
        }
        var meta = root?["meta"] as JsonObject is { } given ? given.DeepClone().AsObject() : new JsonObject { ["postalStatusMigrated"] = true };
        var collections = Collections(root?["collections"] as JsonArray ?? [], meta, ids);
        var settings = root?["projectSettings"] as JsonObject is { } project ? project.DeepClone().AsObject() : [];
        settings["version"] = 1;
        return Numbers(new JsonObject
        {
            ["postcards"] = records, ["collections"] = collections, ["tagStyles"] = (root?["tagStyles"] as JsonObject)?.DeepClone() ?? new JsonObject(), ["meta"] = meta,
            ["projectSettings"] = settings, ["printSettings"] = Print(root?["printSettings"] as JsonObject ?? []), ["placeDictionary"] = Places(root?["placeDictionary"])
        })!.AsObject();
    }

    // JSON.parse stores every number as a double, also in fields the application never looks at.
    private static JsonNode? Numbers(JsonNode? node)
    {
        switch (node)
        {
            case JsonObject item: return new JsonObject(item.Select(p => KeyValuePair.Create(p.Key, Numbers(p.Value))));
            case JsonArray list: return new JsonArray([.. list.Select(Numbers)]);
            default: return StrictJson.Kind(node) == JsonValueKind.Number ? Value(Number(node)) : node?.DeepClone();
        }
    }

    private static JsonNode? Value(double? number) => number is { } value && double.IsFinite(value) ? JsonValue.Create(value) : null;

    /// <summary>Number(value); null stands for NaN. A missing member is undefined, which is NaN, while null is 0.</summary>
    private static double? Number(JsonNode? node, bool present = true)
    {
        switch (StrictJson.Kind(node))
        {
            case JsonValueKind.Null: return present ? 0 : null;
            case JsonValueKind.True: return 1;
            case JsonValueKind.False: return 0;
            case JsonValueKind.Number: return double.Parse(node!.ToJsonString(), NumberStyles.Float, CultureInfo.InvariantCulture);
            case JsonValueKind.String: return Parse(LegacyContract.Trim(StrictJson.Text(node)!));
            default: return null;
        }
    }

    private static double? Parse(string text) => text.Length == 0 ? 0 : DecimalNumber().IsMatch(text) ? double.Parse(text, NumberStyles.Float, CultureInfo.InvariantCulture) : null;
    [GeneratedRegex(@"^[+-]?(\d+\.?\d*|\.\d+)([eE][+-]?\d+)?$", RegexOptions.CultureInvariant)]
    private static partial Regex DecimalNumber();

    private static double? Finite(double? value) => value is { } number && double.IsFinite(number) ? number : null;
    private static double? Member(JsonObject item, string name) => Finite(Number(item[name], item.ContainsKey(name)));
    private static string Text(JsonObject item, string name) => StrictJson.Text(item[name]) ?? "";
    private static string Trimmed(JsonObject item, string name) => LegacyContract.Trim(Text(item, name));
    private static string Filled(JsonObject item, string name, string fallback) => Trimmed(item, name) is { Length: > 0 } text ? text : fallback;
    private static bool Flag(JsonNode? value) => StrictJson.Kind(value) == JsonValueKind.True || StrictJson.Text(value) is "true" or "1" || (StrictJson.Kind(value) == JsonValueKind.Number && Number(value) == 1);
    /// <summary>String(value) for what JSON can hold in a list of texts.</summary>
    private static string Spell(JsonNode? value) => StrictJson.Kind(value) switch
    {
        JsonValueKind.String => StrictJson.Text(value)!, JsonValueKind.Null => "null", JsonValueKind.True => "true", JsonValueKind.False => "false",
        JsonValueKind.Object => "[object Object]", JsonValueKind.Array => string.Join(',', value!.AsArray().Select(v => v == null ? "" : Spell(v))), _ => Value(Number(value))?.ToJsonString() ?? "Infinity"
    };

    private static JsonObject Record(JsonObject raw)
    {
        string type = LegacyContract.Types.Contains(Trimmed(raw, "documentType")) ? Trimmed(raw, "documentType") : "postcard";
        var details = raw["documentDetails"] is JsonObject given ? given.DeepClone().AsObject() : [];
        if (type == "invoice" && (!Truthy(details["issuerCompany"]) || LegacyContract.Trim(Spell(details["issuerCompany"])).Length == 0) &&
            details["issuer"] is { } issuer && LegacyContract.Trim(Spell(issuer)) is { Length: > 0 } company) details["issuerCompany"] = company;
        string id = Filled(raw, "id", Generated);
        var tags = raw["tags"] is JsonArray list ? list.Select(Spell) : Text(raw, "tags").Split(',');
        double? heading = raw["viewHeading"] is null || StrictJson.Text(raw["viewHeading"]) == "" ? null : Finite(Number(raw["viewHeading"]));
        if (heading is { } angle) { heading = angle % 360; if (heading < 0) heading += 360; }
        double? fov = Member(raw, "viewFov"), range = Member(raw, "viewRange");
        fov = fov is { } f ? Math.Min(120, Math.Max(30, f)) : heading == null ? null : 60;
        range = range is { } r ? Math.Min(5000, Math.Max(0, r)) : heading == null ? null : 800;
        var posted = raw["isPosted"];
        var result = new JsonObject
        {
            ["id"] = id, ["title"] = Text(raw, "title"), ["city"] = Text(raw, "city"), ["germanName"] = Text(raw, "germanName"), ["country"] = Text(raw, "country"), ["year"] = Text(raw, "year"),
            ["category"] = Text(raw, "category"), ["documentType"] = type, ["documentDetails"] = details, ["components"] = Components(type, raw["components"] as JsonArray ?? []),
            ["tags"] = new JsonArray([.. tags.Select(LegacyContract.Trim).Where(t => t.Length > 0).Select(t => (JsonNode)t)]), ["label"] = (raw["label"] as JsonObject)?.DeepClone()
        };
        bool unlinked = false;
        foreach (string side in (string[])["Front", "Back"])
        {
            string name = "image" + side, direct = Text(raw, name), key = Text(raw, name + "Key"), path = Trimmed(raw, name + "RelativePath"), thumb = Text(raw, name + "ThumbKey");
            // Embedded data move to the browser database under a key derived from the ID.
            if (direct.StartsWith("data:image", StringComparison.Ordinal)) { direct = ""; key = $"{id}_{side.ToLowerInvariant()}"; thumb = key + "-thumb"; }
            result[name] = direct; result[name + "Key"] = key; result[name + "FileName"] = Text(raw, name + "FileName");
            result[name + "OriginalName"] = Trimmed(raw, name + "OriginalName") is { Length: > 0 } original ? original : null;
            result[name + "RelativePath"] = path; result[name + "ThumbKey"] = thumb;
            unlinked |= LegacyContract.Trim(key).Length > 0 && path.Length == 0;
        }
        result["needsFileLink"] = unlinked;
        result["wishlist"] = Flag(raw["wishlist"]); result["wishlistNote"] = Text(raw, "wishlistNote"); result["wishlistSourceUrl"] = Text(raw, "wishlistSourceUrl");
        result["location"] = Location(raw["location"] as JsonObject ?? []);
        result["viewHeading"] = Value(heading); result["viewFov"] = Value(fov); result["viewRange"] = Value(range);
        result["hasStamp"] = Flag(raw["hasStamp"]); result["isFilled"] = Flag(raw["isFilled"]); result["isPostmarked"] = Flag(raw["isPostmarked"]); result["notes"] = Text(raw, "notes");
        result["isPosted"] = Flag(posted) ? true : StrictJson.Kind(posted) == JsonValueKind.False || StrictJson.Text(posted) is "false" or "0" || (StrictJson.Kind(posted) == JsonValueKind.Number && Number(posted) == 0) ? false : null;
        result["sentDate"] = Trimmed(raw, "sentDate") is { Length: > 0 } sent ? sent : null;
        result["createdAt"] = Text(raw, "createdAt"); result["updatedAt"] = Text(raw, "updatedAt");
        return result;
    }

    private static bool Truthy(JsonNode? value) => StrictJson.Kind(value) switch
    {
        JsonValueKind.Null or JsonValueKind.False => false, JsonValueKind.String => StrictJson.Text(value)!.Length > 0, JsonValueKind.Number => Number(value) != 0, _ => true
    };

    private static JsonObject Location(JsonObject raw)
    {
        var result = new JsonObject();
        foreach (string name in (string[])["label", "countryCode", "region", "city", "accuracy"]) result[name] = raw[name]?.DeepClone();
        foreach (string name in (string[])["latitude", "longitude"])
            result[name] = raw[name] is null ? null : StrictJson.Text(raw[name]) is not { } text ? Value(Finite(Number(raw[name]))) :
                LegacyContract.Trim(text) is { Length: > 0 } trimmed ? Value(Finite(Parse(Comma().Replace(trimmed, ".", 1)))) : null;
        return result;
    }

    [GeneratedRegex(",")] private static partial Regex Comma();

    private static string ComponentType(JsonNode? value) => LegacyContract.Trim(StrictJson.Text(value) ?? "") is var type && LegacyContract.Components.Contains(type) ? type : "attachment";
    private static string ComponentLabel(string type) => type switch { "mainDocument" => "Hlavní dokument", "envelope" => "Obálka", "postalReceipt" => "Podací lístek", "insert" => "Vložený dokument", "detailScan" => "Doplňkový scan", _ => "Příloha" };
    private static (string Label, bool Numbered, string Front, string Back) Schema(string type) => type switch
    {
        "correspondenceCard" => ("Korespondenční lístek", false, "Přední strana", "Zadní strana"), "letter" => ("Dopis", true, "", ""),
        "photograph" => ("Fotografie", false, "Líc", "Rub"), "invoice" => ("Faktura", true, "", ""), _ => ("Pohlednice", false, "Obrazová strana", "Adresní strana")
    };

    private static string Slot(int index) => index switch { 0 => "imageFront", 1 => "imageBack", _ => "" };
    private static (string Id, string Label, string Slot) MainPage(string type, int index)
    {
        var schema = Schema(type);
        return schema.Numbered || index > 1 ? ($"page-{index + 1}", $"Strana {index + 1}", Slot(index)) : index == 0 ? ("image-front", schema.Front, "imageFront") : ("image-back", schema.Back, "imageBack");
    }

    private static (string Id, string Label, string Slot)[] DefaultPages(string component) => component switch
    {
        "envelope" => [("front", "Přední strana obálky", ""), ("back", "Zadní strana obálky", "")], "detailScan" => [("detail", "Detail scan", "")], _ => [("page-1", "Strana 1", "")]
    };

    private static JsonArray Components(string type, JsonArray raw)
    {
        var parts = raw.OfType<JsonObject>().ToArray();
        var main = parts.FirstOrDefault(p => ComponentType(p["componentType"]) == "mainDocument");
        var first = Part(main ?? [], "mainDocument", "main-document", Schema(type).Label, 0, i => i < 2 ? MainPage(type, i) : ($"page-{i + 1}", $"Strana {i + 1}", Slot(i)), 2);
        first["label"] = Schema(type).Label;
        first["order"] = 0;
        var pages = first["pages"]!.AsArray();
        for (int i = 0; i < pages.Count; i++)
        {
            pages[i]!["pageLabel"] = MainPage(type, i).Label;
            pages[i]!["imageSlot"] = MainPage(type, i).Slot;
            pages[i]!["pageOrder"] = i;
        }
        // The default values of an additional component never include an ID, so 1.7.0 numbers it by its order.
        var others = parts.Where(p => p != main).Select((p, i) =>
        {
            string kind = ComponentType(p["componentType"]);
            var defaults = DefaultPages(kind);
            return Part(p, kind, $"component-{i + 2}", ComponentLabel(kind), i + 1, j => j < defaults.Length ? defaults[j] : ($"page-{j + 1}", $"Strana {j + 1}", ""), defaults.Length);
        }).OrderBy(p => Number(p["order"]) ?? 0);
        return new JsonArray([first, .. others]);
    }

    private static JsonObject Part(JsonObject raw, string type, string id, string label, int order, Func<int, (string Id, string Label, string Slot)> page, int count)
    {
        var result = raw.DeepClone().AsObject();
        result["id"] = Filled(raw, "id", id); result["componentType"] = type; result["label"] = Filled(raw, "label", label); result["order"] = Value(Member(raw, "order") ?? order);
        var pages = raw["pages"] as JsonArray ?? [];
        result["pages"] = new JsonArray([.. Enumerable.Range(0, Math.Max(pages.Count, count)).Select(i =>
        {
            var source = i < pages.Count ? pages[i] as JsonObject ?? [] : [];
            var item = source.DeepClone().AsObject();
            var (pageId, pageLabel, slot) = page(i);
            item["id"] = Filled(source, "id", pageId); item["pageLabel"] = Filled(source, "pageLabel", pageLabel); item["pageOrder"] = Value(Member(source, "pageOrder") ?? i); item["imageSlot"] = StrictJson.Text(source["imageSlot"]) ?? slot;
            return (JsonNode)item;
        })]);
        return result;
    }

    private static JsonArray Collections(JsonArray raw, JsonObject meta, HashSet<string> records)
    {
        static int? Code(string text) => CollectionCode().Match(text) is { Success: true } match ? int.Parse(match.Groups[1].Value, CultureInfo.InvariantCulture) : null;
        if (!(StrictJson.Kind(meta["nextCollectionCodeNumber"]) == JsonValueKind.Number && Number(meta["nextCollectionCodeNumber"]) is >= 1 and < double.PositiveInfinity))
            meta["nextCollectionCodeNumber"] = raw.Select(c => Code(LegacyContract.Trim(StrictJson.Text((c as JsonObject)?["code"]) ?? "").ToUpperInvariant()) ?? 0).DefaultIfEmpty().Max() + 1;
        var result = new JsonArray();
        var ids = new HashSet<string>(StringComparer.Ordinal);
        foreach (var item in raw.Select(c => c as JsonObject ?? []))
        {
            string id = Trimmed(item, "id"), code = Trimmed(item, "code").ToUpperInvariant();
            if (id.Length == 0 || !ids.Add(id)) id = Generated;
            if (Code(code) is null or 0)
            {
                double next = Number(meta["nextCollectionCodeNumber"])!.Value;
                code = "S" + Math.Max(1, Math.Round(next, MidpointRounding.AwayFromZero)).ToString("0000", CultureInfo.InvariantCulture);
                meta["nextCollectionCodeNumber"] = next + 1;
            }
            var created = StrictJson.Kind(item["createdAt"]) == JsonValueKind.Number ? item["createdAt"]!.DeepClone() : "(now)";
            var links = new List<string>();
            foreach (var link in item["postcardIds"] as JsonArray ?? [])
                if (link != null && LegacyContract.Trim(Spell(link)) is { Length: > 0 } text && records.Contains(text) && !links.Contains(text)) links.Add(text);
            string cover = Trimmed(item, "coverPostcardId");
            result.Add(new JsonObject
            {
                ["id"] = id, ["code"] = code, ["name"] = Filled(item, "name", "Nová sbírka"), ["description"] = Text(item, "description"), ["createdAt"] = created,
                ["updatedAt"] = StrictJson.Kind(item["updatedAt"]) == JsonValueKind.Number ? item["updatedAt"]!.DeepClone() : created.DeepClone(),
                ["coverPostcardId"] = links.Contains(cover) ? cover : null, ["postcardIds"] = new JsonArray([.. links.Select(l => (JsonNode)l)])
            });
        }
        return result;
    }

    [GeneratedRegex(@"^S(\d{4})$", RegexOptions.CultureInvariant | RegexOptions.ECMAScript)] private static partial Regex CollectionCode();

    /// <summary>The settings of the label print as 1.7.0 understands them: every field present and usable.</summary>
    internal static JsonObject Print(JsonObject raw)
    {
        JsonObject labels = raw["labels"] as JsonObject ?? [], fonts = raw["typography"] as JsonObject ?? [];
        static JsonNode? Limited(JsonObject from, string name, double fallback, bool zero, bool whole = false)
        {
            double value = Member(from, name) ?? fallback;
            if (whole) value = Math.Floor(value + 0.5);
            return JsonValue.Create(value > 0 || (zero && value == 0) ? value : fallback);
        }
        JsonObject Font(string name, double size, double weight, double line)
        {
            var from = fonts[name] as JsonObject ?? [];
            double given = Math.Floor((Member(from, "weight") ?? weight) + 0.5);
            return new() { ["sizePt"] = Limited(from, "sizePt", size, false), ["weight"] = given is 400 or 600 or 700 ? given : weight, ["lineHeight"] = Limited(from, "lineHeight", line, false) };
        }
        JsonNode Mark(string name) => StrictJson.Kind(labels[name]) is JsonValueKind.True or JsonValueKind.False ? labels[name]!.DeepClone() : true;
        return new()
        {
            ["version"] = 1,
            ["labels"] = new JsonObject
            {
                ["labelWmm"] = Limited(labels, "labelWmm", 50, false), ["labelHmm"] = Limited(labels, "labelHmm", 25, false), ["cols"] = Limited(labels, "cols", 4, false, true), ["rows"] = Limited(labels, "rows", 11, false, true),
                ["gapXmm"] = Limited(labels, "gapXmm", 0, true), ["gapYmm"] = Limited(labels, "gapYmm", 0, true), ["offsetXmm"] = Limited(labels, "offsetXmm", 0, true), ["offsetYmm"] = Limited(labels, "offsetYmm", 0, true),
                ["paddingMm"] = Limited(labels, "paddingMm", 3.5, true), ["showCutMarks"] = Mark("showCutMarks"), ["showDottedGuide"] = Mark("showDottedGuide")
            },
            ["typography"] = new JsonObject { ["id"] = Font("id", 14, 700, 1.15), ["city"] = Font("city", 11, 600, 1.2), ["de"] = Font("de", 10, 400, 1.2) }
        };
    }

    private static JsonObject Places(JsonNode? raw)
    {
        var source = raw as JsonObject ?? [];
        var items = new JsonArray();
        foreach (var entry in (source["items"] as JsonArray ?? source["entries"] as JsonArray ?? raw as JsonArray ?? []).OfType<JsonObject>())
        {
            string cz = Place(entry["cz"]), de = Place(entry["de"]);
            if (cz.Length == 0 || de.Length == 0) continue;
            var seen = new HashSet<string>(StringComparer.Ordinal) { "" };
            var aliases = (entry["aliases"] as JsonArray)?.Select(Place) ?? Text(entry, "aliases").Split(',').Select(a => Place(a));
            items.Add(new JsonObject
            {
                ["id"] = Trimmed(entry, "id").Length > 0 ? Text(entry, "id") : Generated, ["cz"] = cz, ["de"] = de,
                ["aliases"] = new JsonArray([.. aliases.Where(a => seen.Add(Token(a)) && Token(a) != Token(cz) && Token(a) != Token(de)).Select(a => (JsonNode)a)])
            });
        }
        var ignored = (source["ignoredWarnings"] as JsonArray ?? []).Select(w => LegacyContract.Trim(StrictJson.Text(w) ?? "")).Where(w => w.Length > 0).Distinct(StringComparer.Ordinal);
        return new() { ["version"] = 1, ["items"] = items, ["ignoredWarnings"] = new JsonArray([.. ignored.Select(w => (JsonNode)w)]) };
    }

    private static string Place(JsonNode? value) => LegacyContract.Trim(Spaces().Replace(StrictJson.Text(value) ?? "", " "));
    private static string Token(string text) => LegacyContract.Trim(string.Concat(text.ToLowerInvariant().Normalize(NormalizationForm.FormD).Where(c => c is < '\u0300' or > '\u036F')));
    [GeneratedRegex(@"[\s\uFEFF]+")] private static partial Regex Spaces();
}
