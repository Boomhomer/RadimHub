using System.Text;
using System.Text.Json.Nodes;
using RadimHub.Archivist;

internal static partial class Program
{
    private static (string, Action)[] DocumentTests =>
    [
        ("All fixtures: the whole source is rebuilt from the native catalogue, value by value and in order", LosslessFixtures),
        ("Edge cases: 18 active and 2 quarantined records, the accounting is balanced", EdgeAccounting),
        ("AR-DAT-13/14/15: five document types, components, pages, Wishlist, collections, GPS, print and places survive", TypesAndSections),
        ("Exact IDs: spaces, case and Unicode form stay; trimming only reports a rival", ExactIdentities),
        ("Missing, blank, numeric, logical and repeated IDs: deterministic, traceable, independent of order and later edits", AssignedIdentities),
        ("Links: no candidate is ever chosen; ambiguous, unconfirmed, dangling and invalid links stay raw", Links),
        ("A link conflict is resolved only by an explicit choice among its candidates", ResolveLink),
        ("Numbers keep their exact text: 2^53, 2^53+1, long decimals, exponents and negative zero", Numbers),
        ("Invalid JSON: repeated names, encodings, unpaired surrogates, depth, comments, truncation; no content in messages", InvalidJson),
        ("Limits: a byte order mark is accepted, 64 levels are accepted, 65 refused", Limits),
        ("Non-objects, wrong sections and a dictionary as a list are kept with position, type and reason", Quarantine),
        ("Native format: newer, missing and damaged versions and IDs are refused; unknown envelope members survive", NativeVersions),
        ("Null, missing, empty list and unknown nested fields stay distinct after an edit and several saves", NativeRoundTrip)
    ];

    private static readonly string[] Fixtures = ["typical.json", "legacy-array.json", "edge-cases.json", "normalization.json"];

    private static void LosslessFixtures()
    {
        foreach (string name in Fixtures)
        {
            byte[] source = Fixture(name);
            var plan = ImportPlan.Create(source);
            var loaded = NativeCatalog.Load(plan.CatalogBytes);
            Check(StrictJson.Identical(StrictJson.Parse(source), loaded.ReconstructSource()), name + ": not identical");
            Check(loaded.ToBytes().AsSpan().SequenceEqual(plan.CatalogBytes), name + ": second save differs");
            Check(plan.Sections.All(s => s.Balanced), name + ": accounting");
        }
        var typical = ImportPlan.Create(Fixture("typical.json"));
        Equal(0, typical.Catalog.Identities.Count + typical.Catalog.Conflicts.Count + typical.Catalog.SetAside.Count, "typical interventions");
    }

    private static void EdgeAccounting()
    {
        var plan = ImportPlan.Create(Fixture("edge-cases.json"));
        var records = plan.Sections.Single(s => s.Section == "postcards");
        Equal((20, 18, 2, 0), (records.Input, records.Active, records.Quarantined, records.Rejected), "records");
        var collections = plan.Sections.Single(s => s.Section == "collections");
        Equal((2, 2, 0, 0, 2), (collections.Input, collections.Active, collections.Quarantined, collections.Rejected, collections.Conflicted), "collections");
        string[] titles = ["První se stejným ID", "Druhý se stejným ID", "Číselné ID", "Chybějící ID", "Kolize s generovaným ID"];
        Check(titles.All(t => plan.Catalog.Items.Count(i => i.Title == t) == 1), "a record that 1.7.0 drops is missing");
        Equal(18, plan.Catalog.Items.Select(i => i.Id).Distinct(StringComparer.Ordinal).Count(), "distinct IDs");
        // The quarantine keeps the JSON type: null and "text" are different things.
        var aside = plan.Catalog.SetAside;
        Equal("null@18 string@19", string.Join(' ', aside.Select(a => $"{a!["kind"]}@{a["index"]}")), "quarantine");
        Check(aside[0]!.AsObject().ContainsKey("value") && aside[0]!["value"] == null && (string)aside[1]!["value"]! == "text", "raw values");
        Check(plan.Findings.Any(f => f.Code == "unsafePath") && plan.Findings.Any(f => f.Code == "unsafeLink") && plan.Findings.Any(f => f.Code == "unknownSection"), "findings");
        // 1.7.0 would point this link to another record.
        Equal("P000002", (string)plan.Catalog.Collections[1]!["postcardIds"]![0]!, "link to P000002");
        Equal("Kolize s generovaným ID", plan.Catalog.Items.Single(i => i.Id == "P000002").Title, "P000002");
    }

    private static void TypesAndSections()
    {
        var catalog = ImportPlan.Create(Fixture("typical.json")).Catalog;
        var items = catalog.Items.ToArray();
        Equal("correspondenceCard invoice letter photograph postcard", string.Join(' ', items.Select(i => i.DocumentType).Distinct().Order(StringComparer.Ordinal)), "types");
        var letter = items.Single(i => i.Id == "P000002");
        Equal("mainDocument:3 envelope:2", string.Join(' ', letter.Components.Select(c => $"{c["componentType"]}:{CatalogItem.Pages(c).Count()}")), "letter parts");
        Equal("skrytý údaj jiného typu", (string)letter.Details!["photographerOrStudio"]!, "hidden details of another type");
        Equal((50.1234567, 14.7654321), items[0].Position!.Value, "GPS");
        Equal(271d, items[0].ViewHeading!.Value, "heading");
        var wish = items.Single(i => i.IsWishlist);
        Equal("Nabídka na burze|https://example.org/nabidka?id=1&x=2", $"{wish.Text("wishlistNote")}|{wish.Text("wishlistSourceUrl")}", "Wishlist");
        Equal("P000007,P000001", string.Join(',', catalog.Collections[0]!["postcardIds"]!.AsArray().Select(i => (string)i!)), "manual order");
        foreach (string section in (string[])["tagStyles", "meta", "projectSettings", "printSettings", "placeDictionary"])
            Check(StrictJson.Identical(StrictJson.Parse(Fixture("typical.json"))[section], catalog.Catalog[section]), section);
    }

    private static void ExactIdentities()
    {
        var plan = Plan("""{"postcards":[{"id":" P1 "},{"id":"P1"},{"id":"p1"},{"id":"\u017dena"},{"id":"Z\u030cena"},{"id":"42"},{"id":42}],"collections":[{"id":" c ","postcardIds":["P1","p1"]}]}""");
        var ids = plan.Catalog.Items.Select(i => i.Id).ToArray();
        Check(ids[..6].SequenceEqual([" P1 ", "P1", "p1", "\u017dena", "Z\u030cena", "42"], StringComparer.Ordinal), "IDs changed");
        Check(ids[6].StartsWith("MIG-", StringComparison.Ordinal), "a numeric ID is not a text ID");
        Equal(" c ", (string)plan.Catalog.Collections[0]!["id"]!, "collection ID");
        Equal(3, plan.Catalog.Conflicts.Count(c => (string)c!["kind"]! == "identitySimilar"), "similar IDs reported");
        // "P1" names one record exactly, but 1.7.0 treats " P1 " as the same one, so the link is not certain.
        Equal("linkAmbiguous", string.Join(',', plan.Catalog.Conflicts.Where(c => c!["field"] != null).Select(c => (string)c!["kind"]!)), "only the P1 link is open");
    }

    private static void AssignedIdentities()
    {
        const string a = """{"id":"P1","title":"A"}""", b = """{"id":"P1","title":"B"}""", missing = """{"title":"C"}""", blank = """{"id":"  ","title":"D"}""",
            number = """{"id":7.0,"title":"E"}""", logical = """{"id":true,"title":"F"}""", nothing = """{"id":null,"title":"G"}""";
        static Dictionary<string, string> Ids(ImportPlan plan) => plan.Catalog.Items.ToDictionary(i => i.Title, i => i.Id);
        var first = Plan($$"""{"postcards":[{{string.Join(',', a, b, missing, blank, number, logical, nothing)}}]}""");
        var reordered = Plan($$"""{"meta":{}, "postcards":[{{string.Join(',', nothing, number, b, missing, logical, a, blank)}}]}""");
        Check(Ids(first).OrderBy(p => p.Key).SequenceEqual(Ids(reordered).OrderBy(p => p.Key)), "an assigned ID depends on the order");
        Equal(7, Ids(first).Values.Distinct().Count(), "unique");
        Check(Ids(first).Values.All(id => id.Length == 22 && id.StartsWith("MIG-", StringComparison.Ordinal) && id.EndsWith("-R", StringComparison.Ordinal)), "shape");
        // Both rivals get a new ID; neither silently inherits the old one.
        Equal("duplicate duplicate missing blank notText notText notText", string.Join(' ', first.Catalog.Identities.Select(i => (string)i!["reason"]!)), "reasons");
        Equal("7.0", first.Catalog.Identities[4]!["originalId"]!.ToJsonString(), "original value and type");
        Check(!first.Catalog.Identities[2]!.AsObject().ContainsKey("originalId") && first.Catalog.Identities[6]!.AsObject().ContainsKey("originalId"), "missing differs from null");
        Equal(1, first.Catalog.Conflicts.Count(c => (string)c!["kind"]! == "identityDuplicate" && c["candidates"]!.AsArray().Count == 2), "duplicate group");

        // Equal records are numbered, an ID that already exists is avoided, and a later edit changes no identity.
        var twins = Plan("""{"postcards":[{"title":"x"},{"title":"x"}]}""");
        Equal(2, twins.Catalog.Items.Select(i => i.Id).Distinct().Count(), "twins");
        string taken = twins.Catalog.Items.First().Id;
        var avoided = Plan($$"""{"postcards":[{"title":"x"},{"id":"{{taken}}","title":"y"}]}""");
        Equal(taken, avoided.Catalog.Items.Last().Id, "existing ID kept");
        Check(avoided.Catalog.Items.First().Id != taken, "existing ID reused");
        var item = avoided.Catalog.Items.First();
        string before = item.Id;
        item.Set("title", "jiný název"); item.Set("imageFrontFileName", "jiny.jpg");
        Equal(before, NativeCatalog.Load(avoided.Catalog.ToBytes()).Items.First().Id, "ID after an edit");
    }

    private const string LinkSource = """
        {"postcards":[{"id":"A","title":"1"},{"id":"A","title":"2"},{"id":"B","wishlist":true,"wishlistNote":"n"},{"id":5,"title":"5"},{"id":" C "}],
         "collections":[{"id":"k","name":"K","coverPostcardId":"A","postcardIds":["B","A","X","A",5,"C",null,{"id":"B"}," B "]},{"id":"k","postcardIds":["B"]},{"name":"bez ID"}]}
        """;

    private static void Links()
    {
        var plan = Plan(LinkSource);
        var source = StrictJson.Parse(Utf8(LinkSource));
        Check(StrictJson.Identical(source["collections"]![0]!["postcardIds"], plan.Catalog.Collections[0]!["postcardIds"]), "raw links changed");
        Equal("A", (string)plan.Catalog.Collections[0]!["coverPostcardId"]!, "raw cover");
        Check(plan.Catalog.Items.All(i => i.Id != "A"), "a duplicate kept the disputed ID, so the link would point to it");
        Equal("linkAmbiguous:2 linkDangling:0 linkAmbiguous:2 linkUnconfirmed:1 linkUnconfirmed:1 linkInvalid:0 linkInvalid:0 linkUnconfirmed:1 linkAmbiguous:2",
            string.Join(' ', plan.Catalog.Conflicts.Where(c => c!["field"] != null).Select(c => $"{c!["kind"]}:{c["candidates"]!.AsArray().Count}")), "link conflicts");
        Check(plan.Catalog.Conflicts.All(c => (string)c!["state"]! == "open" && !c.AsObject().ContainsKey("chosen")), "a choice was made");
        Check(plan.Findings.Any(f => f is { Code: "linkRepeated", Severity: Severity.Warning }), "repetition");
        // The second collection k and the one without an ID are separate; the Wishlist is untouched.
        Equal(3, plan.Catalog.Collections.Select(c => (string)c!["id"]!).Distinct().Count(), "collections");
        Check(StrictJson.Identical(source["postcards"]![2], plan.Catalog.Records[2]), "Wishlist record changed");
    }

    private static void ResolveLink()
    {
        var catalog = Plan(LinkSource).Catalog;
        var links = catalog.Conflicts.Select(c => c!.AsObject()).Where(c => (string?)c["kind"] == "linkAmbiguous" && (string)c["field"]! == "postcardIds").ToArray();
        string one = (string)links[0]["candidates"]![0]!, two = (string)links[0]["candidates"]![1]!;
        Refused("notACandidate", () => catalog.ResolveLink((string)links[0]["id"]!, "B"));
        Refused("unknownConflict", () => catalog.ResolveLink("K9999", one));
        catalog.ResolveLink((string)links[0]["id"]!, two);
        catalog.ResolveLink((string)links[1]["id"]!, one);
        var ids = catalog.Collections[0]!["postcardIds"]!.AsArray();
        Equal((two, one), ((string)ids[1]!, (string)ids[3]!), "both repetitions resolved separately");
        Refused("unknownConflict", () => catalog.ResolveLink((string)links[0]["id"]!, one));
        var again = NativeCatalog.Load(catalog.ToBytes());
        Equal("resolved A", $"{again.Conflicts.First(c => (string)c!["id"]! == (string)links[0]["id"]!)!["state"]} {links[0]["value"]}", "history");
    }

    private static void Numbers()
    {
        string[] values = ["9007199254740992", "9007199254740993", "123456789012345678901234567890", "0.1000000000000000055511151231257827", "1.0", "1E+2", "1e-7", "-0", "1e400", "-12.50"];
        string source = $$"""{"postcards":[{"id":"P1","unknown":[{{string.Join(',', values)}}]}]}""";
        var plan = Plan(source);
        var kept = NativeCatalog.Load(NativeCatalog.Load(plan.CatalogBytes).ToBytes()).Records[0]!["unknown"]!.AsArray();
        Check(kept.Select(n => n!.ToJsonString()).SequenceEqual(values), "spelling changed: " + kept.ToJsonString());
        Check(StrictJson.Number("9007199254740992") != StrictJson.Number("9007199254740993"), "2^53 and 2^53+1 look equal");
        Check(StrictJson.Number("0.1") != StrictJson.Number("0.10000000000000001"), "close decimals look equal");
        foreach (var (a, b) in new[] { ("1.0", "1"), ("100", "1e2"), ("0.5", "5E-1"), ("-0.0", "0"), ("1200", "12.00e2") }) Equal(StrictJson.Number(a), StrictJson.Number(b), a + " = " + b);
        Equal(1, StrictJson.Differences(StrictJson.Parse("[9007199254740992]"u8.ToArray()), StrictJson.Parse("[9007199254740993]"u8.ToArray())).Count, "difference reported");
        // A title written as a number is shown, not converted.
        var year = new CatalogItem(StrictJson.Parse("""{"id":"a","year":1912.50}"""u8.ToArray()).AsObject());
        Equal("1912.50", year.Text("year"), "year");
    }

    private static void InvalidJson()
    {
        (string Code, byte[] Bytes)[] cases =
        [
            ("duplicateName", Utf8("""{"postcards":[],"postcards":[]}""")), ("duplicateName", Utf8("""{"postcards":[{"id":"a","x":{"tajne":1,"\u0074ajne":2}}]}""")),
            ("encoding", [.. Encoding.Unicode.Preamble, .. Encoding.Unicode.GetBytes("""{"postcards":[]}""")]), ("encoding", Encoding.BigEndianUnicode.GetBytes("\uFEFF{}")),
            ("encoding", [.. "{\"postcards\":[\""u8, 0xC5, .. "\"]}"u8]), ("encoding", [.. "[{\"title\":\""u8, 0xED, 0xA0, 0x80, .. "\"}]"u8]),
            ("unpairedSurrogate", Utf8("""{"postcards":[{"title":"tajne \ud83d"}]}""")), ("unpairedSurrogate", Utf8("""{"postcards":[],"\udc00":1}""")),
            ("syntax", Utf8("""{"postcards":[{"title":"tajne" x}]}""")), ("syntax", Utf8("""{"postcards":[],}""")), ("syntax", Utf8("""{"postcards":[] /* tajne */}""")), ("syntax", Utf8("""{"postcards":[NaN]}""")),
            ("syntax", Utf8("""{"postcards":[{"id":"P0""")), ("syntax", []), ("syntax", Utf8("{} {}")), ("syntax", Utf8("""{"postcards":[01]}""")),
            ("notACatalogue", Utf8("null")), ("notACatalogue", Utf8("5")), ("notACatalogue", Utf8("{}")), ("notACatalogue", Utf8("""{"postcards":{"tajne":1}}""")), ("alreadyNative", Utf8($$"""{"format":"{{NativeCatalog.Format}}"}"""))
        ];
        foreach (var (code, bytes) in cases)
        {
            try { ImportPlan.Create(bytes); }
            catch (MigrationException error)
            {
                Equal(code, error.Code, Encoding.UTF8.GetString(bytes));
                Check(!error.ToString().Contains("tajne", StringComparison.Ordinal), "content leaked: " + error.Message);
                continue;
            }
            throw new InvalidOperationException("accepted: " + Encoding.UTF8.GetString(bytes));
        }
        Check(Catch(() => Plan("{\"postcards\":[\n{\"a\":1,\"a\":2}]}")).Message.Contains("řádek 2", StringComparison.Ordinal), "position");
        static MigrationException Catch(Action action) { try { action(); } catch (MigrationException error) { return error; } throw new InvalidOperationException("accepted"); }
    }

    private static void Limits()
    {
        var plan = ImportPlan.Create([0xEF, 0xBB, 0xBF, .. Fixture("typical.json")]);
        Equal(6, plan.Catalog.Records.Count, "BOM");
        static string Deep(int levels) => $$"""{"postcards":[{"id":"a","x":{{new string('[', levels)}}{{new string(']', levels)}}}]}""";
        _ = NativeCatalog.Load(Plan(Deep(StrictJson.MaxDepth - 3)).CatalogBytes); // three levels lie around the lists
        Refused("tooDeep", () => Plan(Deep(StrictJson.MaxDepth - 2)));
    }

    private static void Quarantine()
    {
        const string source = """
            {"future":1,"collections":{"not":"a list"},"postcards":[null,{"id":"a","components":[null,{"id":"c","pages":[null,5,{"id":"p"}]},"x"]},[1,[2]],"t",false,{"id":"b","components":"none","location":[],"tags":7}],
             "tagStyles":["x"],"meta":null,"placeDictionary":{"items":[3,{"id":"p","cz":"A"},null],"note":1}}
            """;
        var plan = Plan(source);
        Equal("/collections:object:wrongSectionType /tagStyles:array:wrongSectionType /postcards/0:null:notAnObject /postcards/2:array:notAnObject /postcards/3:string:notAnObject /postcards/4:false:notAnObject /placeDictionary/items/0:number:notAnObject /placeDictionary/items/2:null:notAnObject",
            string.Join(' ', plan.Catalog.SetAside.Select(a => $"{a!["source"]}:{a["kind"]}:{a["reason"]}")), "quarantine");
        Equal("[1,[2]]", plan.Catalog.SetAside[3]!["value"]!.ToJsonString(), "raw value");
        Equal("(root) 6=4+2 postcards 6=2+4 placeDictionary 3=1+2", string.Join(' ', plan.Sections.Select(s => $"{s.Section} {s.Input}={s.Active}+{s.Quarantined}")), "accounting");
        // Odd shapes inside a record stay where they are and are only reported.
        Equal("none", (string)plan.Catalog.Records[1]!["components"]!, "components as text");
        foreach (string code in (string[])["componentNotAnObject", "pageNotAnObject", "unexpectedType", "missingDocumentType"]) Check(plan.Findings.Any(f => f.Code == code), code);
        Check(StrictJson.Identical(StrictJson.Parse(Utf8(source)), NativeCatalog.Load(plan.CatalogBytes).ReconstructSource()), "not rebuilt");
        var list = Plan("""{"postcards":[],"placeDictionary":[{"cz":"A","de":"B"}]}""");
        Equal(0, list.Catalog.SetAside.Count, "a dictionary as a list is valid in 1.7.0");
    }

    private static void NativeVersions()
    {
        JsonObject Native() => StrictJson.Parse(ImportPlan.Create(Fixture("typical.json")).CatalogBytes).AsObject();
        void Variant(string code, Action<JsonObject> change) { var root = Native(); change(root); Refused(code, () => NativeCatalog.Load(StrictJson.Write(root))); }
        Variant("newerSchema", r => r["schemaVersion"] = 2);
        // The version decides first: an unknown future structure is not judged.
        Variant("newerSchema", r => { r["schemaVersion"] = 9; r.Remove("catalog"); });
        Variant("invalidNative", r => r["schemaVersion"] = 0);
        Variant("invalidNative", r => r["schemaVersion"] = "1");
        Variant("invalidNative", r => r["schemaVersion"] = 1.5);
        Variant("invalidNative", r => r.Remove("schemaVersion"));
        Variant("notNative", r => r["format"] = "jiny");
        Variant("invalidNative", r => r.Remove("conflicts"));
        Variant("invalidNative", r => r["setAside"]!.AsArray().Add("x"));
        Variant("invalidNative", r => r["catalog"]!["postcards"]![1]!["id"] = "P000001");
        Variant("invalidNative", r => r["catalog"]!["postcards"]![1]!["id"] = 5);
        Variant("invalidNative", r => r["catalog"]!["postcards"]!.AsArray().Add(null));
        Refused("notNative", () => NativeCatalog.Load(Fixture("typical.json")));
        var extended = Native();
        extended["addedLater"] = new JsonObject { ["x"] = 1 };
        Equal("{\"x\":1}", NativeCatalog.Load(NativeCatalog.Load(StrictJson.Write(extended)).ToBytes()).Root["addedLater"]!.ToJsonString(), "unknown member");
        // An invalid state is refused on save as well.
        var broken = NativeCatalog.Load(StrictJson.Write(Native()));
        broken.Records[0]!["id"] = "";
        Refused("invalidNative", () => broken.ToBytes());
    }

    private static void NativeRoundTrip()
    {
        const string source = """
            {"postcards":[{"z":1,"id":"P1","a":null,"empty":[],"emptyObject":{},"location":{"latitude":null,"unknown":{"deep":[{"x":null}]}},"components":[{"id":"c","unknown":1,"pages":[{"id":"p","unknown":["ž",""]}]}],"tags":[]}],"collections":[]}
            """;
        var catalog = Plan(source).Catalog;
        for (int i = 0; i < 3; i++)
        {
            catalog.Items.First().Set("title", "úprava " + i);
            catalog = NativeCatalog.Load(catalog.ToBytes());
        }
        var differences = StrictJson.Differences(StrictJson.Parse(Utf8(source)), catalog.Catalog);
        Equal("Added /postcards/0/title", string.Join(';', differences.Select(d => $"{d.Kind} {d.Pointer}")), "only the edit differs");
        Check(catalog.Records[0]!.AsObject().Select(p => p.Key).SequenceEqual(["z", "id", "a", "empty", "emptyObject", "location", "components", "tags", "title"]), "order of fields");
        Check(!catalog.Catalog.ContainsKey("meta") && catalog.Catalog["collections"] is JsonArray { Count: 0 }, "a default was filled in");
    }
}
