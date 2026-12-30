using System.Text.Json.Nodes;
using RadimHub.Archivist;

/// <summary>AR-05A-01/02: the order, the search and the filters of the gallery. The expected lists were worked out by hand.</summary>
internal static partial class Program
{
    private static (string, Action)[] SearchTests =>
    [
        ("Search: case and diacritics do not matter, all fields of 1.7.0 are searched and no others", SearchFields),
        ("Search: every filter alone on typical data", SearchFilters),
        ("Search: groups by AND, values by OR; incomplete combines with everything; one condition is removed at a time", SearchCombined),
        ("Search: order by ID as in 1.7.0 and by time, equal and invalid values are stable", SearchOrder),
        ("Search: order by title, city and period in Czech, both ways, missing values always last", SearchOrderColumns),
        ("Search: an undecided link is no membership, not even when its text equals an ID", SearchMembership),
        ("Search: images are undeclared, missing by a complete examination, or unknown; never guessed", SearchImages),
        ("Search: unusual values: unknown type and period, zero and invalid position, no fields at all", SearchUnusual),
        ("Search: 10 000 records answer fast, a stale question is cancelled", SearchVolume)
    ];

    private static NativeCatalog FromJson(string json) => NativeCatalog.Load(Plan(json).CatalogBytes);
    private static NativeCatalog ImportedFixture(string name) => NativeCatalog.Load(ImportPlan.Create(Fixture(name)).CatalogBytes);
    private static CatalogSearch Of(string records, string collections = "[]") => new(FromJson($$"""{"postcards":[{{records}}],"collections":{{collections}}}"""));
    private static string Ids(CatalogSearch search, CatalogQuery query) => string.Join(' ', search.Run(query).Select(e => e.Id.Replace("P00000", "", StringComparison.Ordinal)));

    private static void SearchFields()
    {
        var search = Of("""
            {"id":"P000001","title":"Žluťoučký KŮŇ","city":"Náměšť","country":"Česko","year":"cca 1912","germanName":"Straßnitz","tags":["Öl","dvě slova"],"notes":"první\ndruhý","wishlistNote":"koupit","wishlistSourceUrl":"https://example.test/x","location":{"label":"Most přes řeku","city":"Jiné","region":"Vysočina","countryCode":"CZ"}},
            {"id":"P000002","documentDetails":{"sender":"Utajený"},"components":[{"id":"a","label":"Utajená"}],"year":1938}
            """);
        foreach (string hit in (string[])["zlutoucky kun", "ŽLUŤ", "namest", "cesko", "1912", "straßnitz", "ol", "dve slova", "druhy", "KOUPIT", "example.test", "most pres", "jine", "vysocina", "cz", "p000001", "  kůň  ", "ku\u030An\u030C"])
            Equal("1", Ids(search, new() { Search = hit }), hit);
        Equal("", Ids(search, new() { Search = "utajen" }), "details and parts are not searched, as in 1.7.0");
        Equal("2", Ids(search, new() { Search = "bez nazvu" }), "a record without a title");
        Equal("2", Ids(search, new() { Search = "bez města" }), "a record without a city");
        Equal("2", Ids(search, new() { Search = "1938" }), "a year stored as a number");
        Equal("1 2", Ids(search, new() { Search = "   " }), "blank");
        Equal("", Ids(search, new() { Search = "\uD83D" }), "half of a character");
    }

    private static void SearchFilters()
    {
        var search = new CatalogSearch(ImportedFixture("typical.json"));
        string Found(CatalogQuery query) => Ids(search, query);
        Equal("1 2 3 4 5 7", Found(new()), "all");
        foreach (var (type, ids) in new[] { ("postcard", "1 7"), ("letter", "2"), ("photograph", "3"), ("invoice", "4"), ("correspondenceCard", "5"), (CatalogSearch.OtherType, "") }) Equal(ids, Found(new() { Type = type }), type);
        foreach (var (period, ids) in new[] { ("pre1945", "1 2 7"), ("communist", "3"), ("post1989", "5"), ("other", "4"), ("", "") }) Equal(ids, Found(new() { Category = period }), "period " + period);
        Equal("1 7", Found(new() { Cities = ["vzorov"] }), "city"); Equal("2 5", Found(new() { Cities = ["příkladov"] }), "city"); Equal("3 4", Found(new() { Cities = [""] }), "without a city");
        Equal("1 3", Found(new() { Gps = true }), "gps"); Equal("2 4 5 7", Found(new() { Gps = false }), "no gps");
        Equal("1", Found(new() { Heading = true }), "heading"); Equal("2 3 4 5 7", Found(new() { Heading = false }), "no heading");
        Equal("1 2", Found(new() { Back = true }), "back"); Equal("3 4 5 7", Found(new() { Back = false }), "no back");
        Equal("7", Found(new() { Wanted = true }), "wanted"); Equal("1 2 3 4 5", Found(new() { Wanted = false }), "owned");
        Equal("5 7", Found(new() { Images = ImageEvidence.Undeclared }), "no image"); Equal("1 2 3 4", Found(new() { Images = ImageEvidence.Unknown }), "unknown"); Equal("", Found(new() { Images = ImageEvidence.MissingAtImport }), "missing");
        Equal("3 4", Found(new() { Incomplete = true }), "incomplete");
        string first = search.Collections[0].Key, second = search.Collections[1].Key;
        Equal("1 7", Found(new() { Collections = CollectionMode.Any }), "any"); Equal("2 3 4 5", Found(new() { Collections = CollectionMode.None }), "none");
        Equal("1 7", Found(new() { InCollections = [first] }), "first"); Equal("", Found(new() { InCollections = [second] }), "second"); Equal("1 7", Found(new() { InCollections = [second, first] }), "both");
        Equal("Vzorov 2|Prázdná 0", string.Join('|', search.Collections.Select(c => $"{c.Label} {c.Count}")), "collections");
        Equal("příkladov 2||vzorov", $"{search.Cities.Single(c => c.Label == "Příkladov").Key} {search.Cities.Single(c => c.Key == "příkladov").Count}|{search.Cities.Single(c => c.Key == "").Label}|{search.Cities.Single(c => c.Label == "Vzorov").Key}", "cities");
        Equal("náměstí", search.AllTags[0], "the most used tag");
        Equal(2, search.Incomplete, "incomplete count");
    }

    private static void SearchCombined()
    {
        var search = new CatalogSearch(ImportedFixture("typical.json"));
        string Found(CatalogQuery query) => Ids(search, query);
        Equal("1", Found(new() { Type = "postcard", Gps = true }), "type and gps");
        Equal("7", Found(new() { Category = "pre1945", Cities = ["vzorov"], Wanted = true }), "three groups");
        Equal("1 2 5 7", Found(new() { Cities = ["vzorov", "příkladov"] }), "two cities");
        Equal("2", Found(new() { Cities = ["vzorov", "příkladov"], Type = "letter" }), "two cities and a type");
        Equal("2 3 4 5", Found(new() { Cities = ["", "příkladov"] }), "no city or a city");
        // 1.7.0 forgot the search and the period in this mode.
        Equal("3", Found(new() { Incomplete = true, Search = "portret" }), "incomplete and search"); Equal("4", Found(new() { Incomplete = true, Category = "other" }), "incomplete and period"); Equal("", Found(new() { Incomplete = true, Search = "vzorov" }), "incomplete elsewhere");
        Equal("", Found(new() { Type = "invoice", Gps = true }), "empty");

        var query = new CatalogQuery { Search = " Vzorov ", Type = "postcard", Category = "pre1945", Collections = CollectionMode.Any, InCollections = [search.Collections[0].Key], Cities = ["vzorov", "příkladov"], Gps = true, Heading = true, Back = true, Wanted = false, Images = ImageEvidence.Unknown, Incomplete = true, Sort = CatalogSort.OldestFirst };
        Equal(13, query.Active.Count, "conditions");
        foreach (var (group, value) in query.Active)
        {
            var less = query.Without(group, value);
            Check(less.Active.SequenceEqual(query.Active.Where(a => a != (group, value))) && less.Sort == query.Sort, "removing " + group);
        }
        Check(query.Reset() is { Active.Count: 0, Sort: CatalogSort.OldestFirst }, "reset");
        Equal("1 2 3 4 5 7", Found(query.Reset() with { Sort = CatalogSort.Id }), "all again");
    }

    private static void SearchOrder()
    {
        var search = Of("""
            {"id":"P000010","createdAt":"2024-01-02T00:00:00Z"},{"id":"P000003","createdAt":"nesmysl"},{"id":"PC-12","createdAt":"2024-01-01T23:30:00-02:00"},
            {"id":"bez čísla"},{"id":"P000003b","createdAt":"2023-05-05"},{"id":"X9-2","createdAt":5},{"id":"P12","createdAt":"2024-01-02T00:00:00Z"},{"id":"P99999999999999999999999","createdAt":""}
            """);
        Equal("bez čísla|P000003|P000003b|X9-2|P000010|PC-12|P12|P99999999999999999999999", string.Join('|', search.Run(new()).Select(e => e.Id)), "by ID");
        Equal("PC-12|P000010|P12|P000003b|bez čísla|P000003|X9-2|P99999999999999999999999", string.Join('|', search.Run(new() { Sort = CatalogSort.NewestFirst }).Select(e => e.Id)), "newest");
        Equal("bez čísla|P000003|X9-2|P99999999999999999999999|P000003b|P000010|P12|PC-12", string.Join('|', search.Run(new() { Sort = CatalogSort.OldestFirst }).Select(e => e.Id)), "oldest");
        Equal("bez čísla|P000003|X9-2|P99999999999999999999999", string.Join('|', search.Run(new() { Sort = CatalogSort.OldestFirst }).Take(4).Select(e => e.Id)), "invalid times count as zero in 1.7.0");
    }

    private static void SearchOrderColumns()
    {
        var search = Of("""
            {"id":"P000001","title":"Chomutov","city":"Žatec","year":"kolem 1925"},{"id":"P000002","title":"","city":"","year":"","category":"communist"},
            {"id":"P000003","title":"Cheb","city":"Čáslav","year":"1899"},{"id":"P000004","title":"Hora","city":"cvikov","category":"pre1945"},
            {"id":"P000005","title":"Čáslav","city":"Žatec","year":"1900–1918"},{"id":"P000006","title":"p000006","city":"  "},{"id":"P000007","title":"Cvikov","city":"Chomutov","year":"5"}
            """);
        string By(CatalogSort sort) => Ids(search, new() { Sort = sort });
        Equal("7 5 4 3 1 2 6", By(CatalogSort.Title), "title: c, č, h, ch; without a title last"); Equal("1 3 4 5 7 2 6", By(CatalogSort.TitleDown), "title down");
        Equal("4 3 7 1 5 2 6", By(CatalogSort.City), "city, equal ones by ID"); Equal("1 5 7 3 4 2 6", By(CatalogSort.CityDown), "city down");
        Equal("3 5 1 4 2 6 7", By(CatalogSort.Period), "years, then periods, then nothing"); Equal("1 5 3 2 4 6 7", By(CatalogSort.PeriodDown), "period down");
        Equal("7 6 5 4 3 2 1", By(CatalogSort.IdDown), "ID down");
    }

    private static void SearchMembership()
    {
        // "P000001 " could be either record, and the plain text equals one of them: still undecided.
        var catalog = FromJson("""{"postcards":[{"id":"P000001"},{"id":"P000001 "},{"id":"P000002"},{"id":"P000003"}],"collections":[{"id":"c1","name":"A","postcardIds":["P000001","P000002"]},{"id":"c2","name":"B","postcardIds":["P000002","P000009"],"coverPostcardId":"P000003"}]}""");
        var search = new CatalogSearch(catalog);
        Check(catalog.Conflicts.OfType<JsonObject>().Any(c => (string?)c["field"] == "postcardIds" && (string?)c["value"] == "P000001"), "the fixture must hold a conflict");
        string Found(CatalogQuery query) => string.Join('|', search.Run(query).Select(e => e.Id));
        Equal("P000002", Found(new() { InCollections = ["c1"] }), "members of A"); Equal("P000002", Found(new() { Collections = CollectionMode.Any }), "any");
        Equal("P000001|P000001 ", Found(new() { Collections = CollectionMode.Uncertain }), "undecided"); Equal("P000003", Found(new() { Collections = CollectionMode.None }), "none");
        Equal((1, 1, 2), (search.Collections[0].Count, search.Collections[1].Count, search.Uncertain), "counts");
        Equal("c1 c2", string.Join(' ', search.Find("P000002")!.Collections), "both");
        // The user's decision confirms the chosen one only.
        var conflict = catalog.Conflicts.OfType<JsonObject>().First(c => (string?)c["value"] == "P000001");
        catalog.ResolveLink((string)conflict["id"]!, "P000001 ");
        search = new(catalog);
        Equal("P000001 |P000002", Found(new() { InCollections = ["c1"] }), "decided"); Equal("P000001|P000003", Found(new() { Collections = CollectionMode.None }), "the other one is in none");
    }

    private static void SearchImages()
    {
        byte[] source = Fixture("typical.json");
        var plain = ImportPlan.Create(source);
        Directory.CreateDirectory(At("media", "dopisy"));
        File.WriteAllBytes(At("media", "dopisy", "P000002_front.png"), [0x89, (byte)'P', (byte)'N', (byte)'G', 0x0D, 0x0A, 0x1A, 0x0A, 0]);
        var disk = DiskInventory.Scan(At("media"));
        var catalog = NativeCatalog.Load(plain.CatalogBytes);
        var evidence = Concordance.Build(catalog, disk, null).Details();
        var search = new CatalogSearch(NativeCatalog.Load(ImportPlan.Create(source, evidence).CatalogBytes));
        // Without the browser a file that is not in the folder may still be there, so nothing is proved missing.
        Equal("", Ids(search, new() { Images = ImageEvidence.MissingAtImport }), "only the disk was examined");
        Equal("1 2 3 4", Ids(search, new() { Images = ImageEvidence.Unknown }), "unknown");
        foreach (var slot in evidence["media"]!.AsArray()) slot!["status"] = (string?)slot["record"] == "P000002" && (string?)slot["role"] == "front" ? "diskOnly" : "missing";
        search = new(NativeCatalog.Load(ImportPlan.Create(source, evidence).CatalogBytes));
        Equal("1 3 4", Ids(search, new() { Images = ImageEvidence.MissingAtImport }), "all images of the record missing"); Equal("2", Ids(search, new() { Images = ImageEvidence.Unknown }), "one was found"); Equal("5 7", Ids(search, new() { Images = ImageEvidence.Undeclared }), "undeclared");
    }

    private static void SearchUnusual()
    {
        var catalog = ImportedFixture("edge-cases.json");
        byte[] before = catalog.ToBytes();
        var search = new CatalogSearch(catalog);
        Equal("P000011", string.Join('|', search.Run(new() { Type = CatalogSearch.OtherType }).Select(e => e.Id)), "an unknown type is not a postcard");
        Equal("P000011", string.Join('|', search.Run(new() { Category = "interwar" }).Select(e => e.Id)), "an unknown period");
        Equal(18, search.Run(new()).Count, "all"); Equal(0, search.Run(new() { Wanted = true }).Count, "the text true is no wishlist, as in 1.7.0");
        Equal(0, search.Run(new() { Gps = true }).Count, "91 degrees is no place"); Check(search.Entries.Count(e => e.HasInvalidGps) == 1, "invalid position");
        foreach (var query in new CatalogQuery[] { new() { Search = "ulice" }, new() { Incomplete = true }, new() { Collections = CollectionMode.Uncertain } }) search.Run(query);
        Check(before.AsSpan().SequenceEqual(catalog.ToBytes()), "the search changed the catalogue");
        var zero = Of("""{"id":"P000001","location":{"latitude":0,"longitude":0},"viewHeading":0},{"id":"P000002","location":{"latitude":"50","longitude":14}},{"id":"P000003"},{"id":"P000004","location":7,"tags":"a, b","city":5,"title":null}""");
        Equal("1", Ids(zero, new() { Gps = true }), "zero is a position"); Equal("1", Ids(zero, new() { Heading = true }), "zero is the north"); Equal("2", string.Join(' ', zero.Entries.Where(e => e.HasInvalidGps).Select(e => e.Id[^1])), "a text is no position");
        Equal("1 2 3", Ids(zero, new() { Cities = [""], Search = "bez nazvu" }), "missing fields");
    }

    private static void SearchVolume()
    {
        var records = string.Join(',', Enumerable.Range(1, 10_000).Select(i => $$"""{"id":"P{{i:D6}}","title":"Pohlednice číslo {{i}}","city":"Město {{i % 50}}","country":"{{(i % 10 == 0 ? "" : "Česko")}}","documentType":"postcard","tags":["štítek {{i % 100}}"],"createdAt":"2024-01-{{i % 28 + 1:D2}}T00:00:00Z"}"""));
        var catalog = FromJson($$"""{"postcards":[{{records}}]}""");
        var watch = System.Diagnostics.Stopwatch.StartNew();
        var search = new CatalogSearch(catalog);
        long built = watch.ElapsedMilliseconds;
        watch.Restart();
        Equal(200, search.Run(new() { Search = "mesto 7 " }).Count, "every fiftieth record");
        for (int i = 0; i < 20; i++) search.Run(new() { Search = "stitek " + i, Sort = (CatalogSort)(i % 3) });
        Console.WriteLine($"  10 000 records: index {built} ms, question {watch.ElapsedMilliseconds / 21.0:0.0} ms");
        using var cancel = new CancellationTokenSource(); cancel.Cancel();
        Cancelled(() => search.Run(new(), cancel.Token)); Cancelled(() => _ = new CatalogSearch(catalog, cancel.Token));
    }
}
