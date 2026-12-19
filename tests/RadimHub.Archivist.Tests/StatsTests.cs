using System.Text.Json.Nodes;
using RadimHub.Archivist;

internal static partial class Program
{
    private static (string, Action)[] StatsTests =>
    [
        ("AR-05C-02: empty catalog statistics are zero and safe", StatsEmpty),
        ("AR-05C-02: statistics calculations and 1:1 gallery parity across all drill-downs", StatsParity),
        ("AR-05C-02: unusual values, no double-counting, and read-only catalog invariant", StatsUnusualAndReadOnly),
        ("AR-05C-02: statistics update after add, edit, delete and bulk changes", StatsUpdates),
        ("AR-05C-02: new drill-down filter chips active/without/reset", StatsQueryChips),
    ];

    private static void StatsEmpty()
    {
        var catalog = NativeCatalog.CreateEmpty();
        var search = new CatalogSearch(catalog);
        var stats = new CatalogStats(catalog, search);

        Equal(0, stats.TotalRecords, "total");
        Equal(0, stats.TotalCities, "cities");
        Equal(0, stats.TotalCountries, "countries");
        Equal(0, stats.TotalTags, "tags");
        Equal(0, stats.TotalCategories, "categories");
        Equal(0, stats.TotalDocumentTypes, "types");
        Equal(0, stats.WishlistCount, "wishlist");
        Equal(0, stats.IncompleteCount, "incomplete");
        Equal(0, stats.PostedCount, "posted");
        Equal(0, stats.WithGps, "gps");
        Equal(0, stats.WithoutGps, "no gps");
        Equal(0, stats.DatedTotal, "dated");
        Equal(0, stats.TopCities.Count, "top cities");
        Equal(0, stats.TopCountries.Count, "top countries");
        Equal(0, stats.TopTags.Count, "top tags");
        Equal(0, stats.TopTagPairs.Count, "pairs");
        Equal(0, stats.LonelyTags.Count, "lonely");
        Check(stats.OldestRecord == null && stats.NewestRecord == null, "no extremes");
        Equal(0, CatalogStats.Percent(0, 0), "percent of zero");
    }

    private static void StatsParity()
    {
        var catalog = FromJson("""
        {
          "version": "1.7.0",
          "postcards": [
            { "id": "P1", "documentType": "postcard", "title": "Kostel", "city": "Brno", "germanName": "Brünn", "country": "Česko", "year": "1912", "category": "pre1945", "isPosted": true, "sentDate": "1913-05-01", "tags": ["Kostel", "Náměstí"], "location": { "latitude": 49.19, "longitude": 16.61, "label": "Zelný trh" } },
            { "id": "P2", "documentType": "postcard", "title": "Hrad", "city": "Brno", "germanName": "Brünn", "country": "Česko", "year": "1930", "category": "pre1945", "isPosted": false, "tags": ["Kostel", "Náměstí", "Hrad"] },
            { "id": "P3", "documentType": "photograph", "title": "Nádraží", "city": "Praha", "country": "Česko", "year": "1955", "category": "communist", "isPosted": true, "sentDate": "1956", "tags": ["Nádraží"], "wishlist": true, "location": { "label": "Hlavní nádraží" } },
            { "id": "P4", "documentType": "letter", "title": "Dopis bez města", "country": "Rakousko", "year": "cca 1920", "category": "", "tags": [] },
            { "id": "P5", "documentType": "invoice", "title": "Faktura", "city": "Olomouc", "country": "", "year": "1912", "category": "other", "tags": ["Kostel", "Faktura"], "location": { "latitude": 49.59, "longitude": 17.25 } }
          ],
          "tagStyles": {
            "Kostel": { "color": "#336699", "icon": "⛪" },
            "Nepoužitý": { "color": "#aa0000", "icon": "★" }
          }
        }
        """);

        var search = new CatalogSearch(catalog);
        var stats = new CatalogStats(catalog, search);

        Equal(5, stats.TotalRecords, "total");
        Equal(3, stats.TotalCities, "unique cities (Brno, Praha, Olomouc)");
        Equal(2, stats.TotalCountries, "unique countries (Česko, Rakousko)");
        Equal(5, stats.TotalTags, "unique tags");
        Equal(3, stats.TotalCategories, "non-empty categories");
        Equal(4, stats.TotalDocumentTypes, "document types");
        Equal(1, stats.WishlistCount, "wishlist");
        Equal(2, stats.IncompleteCount, "incomplete (P4 no city, P5 no country)");
        Equal(2, stats.PostedCount, "posted");
        Equal(1, stats.NotPostedCount, "not posted");
        Equal(2, stats.UnknownPostedCount, "unknown posted");
        Equal(2, stats.WithGps, "with gps");
        Equal(3, stats.WithoutGps, "without gps");
        Equal(2, stats.WithGermanName, "with germanName");
        Equal(3, stats.WithoutGermanName, "without germanName");
        Equal(1, stats.WithoutTags, "without tags");
        Equal(1, stats.WithoutCity, "without city");
        Equal(3, stats.WithoutLocationLabel, "without location label");
        Equal(1, stats.WithoutCategory, "without category");
        Equal(2, stats.UniqueLocations, "unique locations");
        Equal(2, stats.SingleRecordCitiesCount, "single-record cities (Praha, Olomouc)");
        Equal(2, stats.SingleRecordLocationsCount, "single-record locations");

        // History / years
        Equal(4, stats.DatedTotal, "dated (4-digit years only)");
        Equal(2, stats.PeriodBefore1918, "before 1918 (P1, P5 = 1912)");
        Equal(1, stats.Period1918To1945, "1918-1945 (P2 = 1930)");
        Equal(1, stats.PeriodAfter1945, "after 1945 (P3 = 1955)");
        Equal(1912, stats.OldestRecord!.Year, "oldest year");
        Equal(1955, stats.NewestRecord!.Year, "newest year");
        Equal(2, stats.SentYears.Count, "sent years (1913, 1956)");
        Equal("1913", stats.SentYears[0].Key, "first sent year asc");

        // Tags hub
        Equal(1, stats.StyledUsedTagsCount, "styled used tags (Kostel)");
        Equal(2, stats.DefinitionsWithIconCount, "definitions with icon");
        Equal(1, stats.TotalUnusedDefinitionsCount, "unused definitions");
        Equal("Nepoužitý", stats.UnusedDefinitions[0].Name, "unused def name");
        Equal(1, stats.TopTagPairs.Count, "tag pairs with 2+ (Kostel + Náměstí)");
        Equal(2, stats.TopTagPairs[0].Count, "pair count");

        // 1:1 Gallery Parity for EVERY clickable statistic
        void AssertMatch(int statCount, CatalogQuery query, string label) =>
            Equal(statCount, search.Run(query).Count, $"1:1 gallery parity for {label}");

        AssertMatch(stats.WishlistCount, new() { Wanted = true }, "wishlist");
        AssertMatch(stats.IncompleteCount, new() { Incomplete = true }, "incomplete");
        AssertMatch(stats.WithGps, new() { Gps = true }, "withGps");
        AssertMatch(stats.WithoutGps, new() { Gps = false }, "withoutGps");
        AssertMatch(stats.WithGermanName, new() { GermanName = true }, "withGermanName");
        AssertMatch(stats.WithoutGermanName, new() { GermanName = false }, "withoutGermanName");
        AssertMatch(stats.WithoutTags, new() { HasTags = false }, "withoutTags");
        AssertMatch(stats.WithoutCity, new() { Cities = [""] }, "withoutCity");
        AssertMatch(stats.WithoutLocationLabel, new() { LocationLabel = false }, "withoutLocationLabel");
        AssertMatch(stats.WithoutCategory, new() { Category = "" }, "withoutCategory");
        AssertMatch(stats.SingleRecordCitiesCount, new() { SingleCityOnly = true }, "singleCity");
        foreach (var c in stats.TopCities) AssertMatch(c.Count, new() { Cities = [c.Key] }, $"city:{c.Key}");
        foreach (var cat in stats.ByCategory) AssertMatch(cat.Count, new() { Category = cat.Key }, $"cat:{cat.Key}");
        foreach (var dt in stats.ByDocumentType) AssertMatch(dt.Count, new() { Type = dt.Key }, $"type:{dt.Key}");
        AssertMatch(stats.PeriodBefore1918, new() { YearMax = 1917 }, "before1918");
        AssertMatch(stats.Period1918To1945, new() { YearMin = 1918, YearMax = 1945 }, "1918-1945");
        AssertMatch(stats.PeriodAfter1945, new() { YearMin = 1946 }, "after1945");
        foreach (var yr in stats.TopYears)
        {
            int y = int.Parse(yr.Key);
            AssertMatch(yr.Count, new() { YearMin = y, YearMax = y }, $"year:{y}");
        }
        foreach (var t in stats.TopTags) AssertMatch(t.Count, new() { Tags = [t.Key] }, $"tag:{t.Key}");
        foreach (var t in stats.LonelyTags) AssertMatch(t.Count, new() { Tags = [t.Key] }, $"lonely:{t.Key}");
        foreach (var p in stats.TopTagPairs) AssertMatch(p.Count, new() { Tags = [p.FirstKey, p.SecondKey] }, $"pair:{p.FirstKey}+{p.SecondKey}");
    }

    private static void StatsUnusualAndReadOnly()
    {
        var catalog = FromJson("""
        {
          "version": "1.7.0",
          "postcards": [
            { "id": "U1", "documentType": "customWeird", "title": "Divný", "city": "  Brno  ", "country": "CZ", "year": "1920s", "isPosted": "yes", "sentDate": "neznámo", "tags": ["Kostel", "kostel", " KOSTEL ", ""] },
            { "id": "U2", "title": "Bez typu", "city": "brno", "country": "cz", "year": 1910, "isPosted": null, "tags": "not-an-array" }
          ],
          "tagStyles": {
            "BadStyle": "not-an-object"
          }
        }
        """);

        string before = catalog.Catalog.ToJsonString();
        var search = new CatalogSearch(catalog);
        var stats = new CatalogStats(catalog, search);
        string after = catalog.Catalog.ToJsonString();

        Equal(before, after, "stats must never mutate catalog");
        Equal(1, stats.TotalCities, "Brno and brno normalized to 1 city");
        Equal(1, stats.TotalCountries, "CZ and cz normalized to 1 country");
        Equal(1, stats.TotalDocumentTypes, "both unknown/missing map to OtherType");
        Equal(CatalogSearch.OtherType, stats.ByDocumentType[0].Key, "other type key");
        Equal(2, stats.ByDocumentType[0].Count, "other type count");
        Equal(0, stats.PostedCount, "string 'yes' is not boolean true");
        Equal(2, stats.UnknownPostedCount, "both non-boolean isPosted are unknown");
        Equal(1, stats.TopTags.First(t => t.Key == "kostel").Count, "case-variant duplicate tags on same record must not double-count");
        Equal(1, stats.TotalUnusedDefinitionsCount, "unusual unused style counted");
        Check(stats.UnusedDefinitions[0].Unusual, "unusual style flagged");
        Equal(stats.ByDocumentType[0].Count, search.Run(new() { Type = CatalogSearch.OtherType }).Count, "other type gallery parity");
    }

    private static void StatsUpdates()
    {
        var catalog = NativeCatalog.CreateEmpty();
        var d1 = RecordDraft.New();
        d1.SetText("title", "První");
        d1.SetText("city", "Plzeň");
        d1.SetText("country", "Česko");
        d1.SetText("year", "1925");
        d1.AddTags("Pivovar");
        string id1 = catalog.Add(d1, DateTimeOffset.UtcNow);

        var stats1 = new CatalogStats(catalog, new CatalogSearch(catalog));
        Equal(1, stats1.TotalRecords, "after add");
        Equal(1, stats1.TotalCities, "cities after add");
        Equal(1, stats1.Period1918To1945, "period after add");

        // Edit
        var edit = RecordDraft.Edit(catalog.Items.First());
        edit.SetText("year", "1960");
        catalog.Edit(edit, DateTimeOffset.UtcNow);
        var stats2 = new CatalogStats(catalog, new CatalogSearch(catalog));
        Equal(0, stats2.Period1918To1945, "old period gone after edit");
        Equal(1, stats2.PeriodAfter1945, "new period after edit");

        // Bulk edit (wishlist)
        var plan = BulkPlan.Create([.. catalog.Items], new() { Wanted = true });
        catalog.Apply(plan, DateTimeOffset.UtcNow);
        var stats3 = new CatalogStats(catalog, new CatalogSearch(catalog));
        Equal(1, stats3.WishlistCount, "wishlist after bulk");

        // Delete
        catalog.Delete(id1, DateTimeOffset.UtcNow);
        var stats4 = new CatalogStats(catalog, new CatalogSearch(catalog));
        Equal(0, stats4.TotalRecords, "empty after delete");
    }

    private static void StatsQueryChips()
    {
        var q = new CatalogQuery
        {
            GermanName = true,
            LocationLabel = false,
            HasTags = false,
            Tags = ["kostel", "hrad"],
            YearMin = 1918,
            YearMax = 1945,
            SingleCityOnly = true
        };

        Equal(7, q.Active.Count, "all 7 conditions visible in Active");
        Check(q.Without("germanName", "yes").GermanName == null, "remove germanName");
        Check(q.Without("locationLabel", "no").LocationLabel == null, "remove locationLabel");
        Check(q.Without("hasTags", "no").HasTags == null, "remove hasTags");
        Equal(1, q.Without("tag", "kostel").Tags.Count, "remove one tag");
        Check(q.Without("year", "1918..1945") is { YearMin: null, YearMax: null }, "remove year range");
        Check(!q.Without("singleCity", "yes").SingleCityOnly, "remove singleCity");
        Equal(0, q.Reset().Active.Count, "reset clears all");
    }
}
