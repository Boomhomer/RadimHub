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
        ("AR-05C-RV-01: exact tag pairs across 63/64/65+ tags, mixed records, duplicates, order independence and TOP 5", StatsTagPairsExact),
        ("AR-05C-RV-01: dense high-tag bitset branch-and-bound matches exact gallery counts and honors cancellation", StatsTagPairsDenseBitset),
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

    private static void StatsTagPairsExact()
    {
        // Build records with 63, 64, 65, and 80 unique tags, plus normal 2-tag records sharing tags beyond index 64.
        static string JsonTags(IEnumerable<string> tags) => "[" + string.Join(',', tags.Select(t => $"\"{t}\"")) + "]";

        var t63 = Enumerable.Range(1, 63).Select(i => $"T{i:D3}").ToList();
        var t64 = Enumerable.Range(1, 64).Select(i => $"T{i:D3}").ToList();
        var t65 = Enumerable.Range(1, 65).Select(i => $"T{i:D3}").ToList();
        // Record with 80 unique tags + duplicate normalized variants of late tags ("  z_late1 ", "Z_LATE1", "z_late2")
        var t80a = Enumerable.Range(1, 78).Select(i => $"U{i:D3}").Concat(["z_late1", "  Z_LATE1 ", "z_late2", "Z_Late2"]).ToList();
        var t80b = Enumerable.Range(1, 78).Select(i => $"V{i:D3}").Concat(["z_late1", "z_late2"]).ToList();
        // Reversed order version of t80a/t80b for order-independence test
        var t80aRev = Enumerable.Reverse(t80a).ToList();
        var t80bRev = Enumerable.Reverse(t80b).ToList();

        // Late pair (z_late1 + z_late2) appears in 2 large (80-tag) records AND 3 normal records = 5 total (should be #1!)
        // Mixed pair (T064 + T065) appears in t65 + 2 normal records = 3 total
        // Pair (T001 + T063) appears in t63, t64, t65 = 3 total
        // Pair (T001 + T002) appears in t63, t64, t65, plus 1 normal = 4 total (should be #2!)
        string BuildJson(List<string> r4, List<string> r5) => $$"""
        {
          "version": "1.7.0",
          "postcards": [
            { "id": "R01", "tags": {{JsonTags(t63)}} },
            { "id": "R02", "tags": {{JsonTags(t64)}} },
            { "id": "R03", "tags": {{JsonTags(t65)}} },
            { "id": "R04", "tags": {{JsonTags(r4)}} },
            { "id": "R05", "tags": {{JsonTags(r5)}} },
            { "id": "R06", "tags": ["z_late1", "z_late2"] },
            { "id": "R07", "tags": ["Z_LATE1", "z_late2", "z_late1"] },
            { "id": "R08", "tags": ["z_late2", "z_late1"] },
            { "id": "R09", "tags": ["T001", "T002"] },
            { "id": "R10", "tags": ["T064", "T065"] },
            { "id": "R11", "tags": ["T064", "T065"] },
            { "id": "R12", "tags": ["Alpha", "Beta"] },
            { "id": "R13", "tags": ["Alpha", "Beta"] },
            { "id": "R14", "tags": ["Alpha", "Beta"] },
            { "id": "R15", "tags": ["Alpha", "Beta"] }
          ]
        }
        """;

        var cat1 = FromJson(BuildJson(t80a, t80b));
        var search1 = new CatalogSearch(cat1);
        var stats1 = new CatalogStats(cat1, search1);

        Check(!stats1.TagPairsUnavailable, "exact computation must not mark unavailable");
        Equal(5, stats1.TopTagPairs.Count, "TOP 5 pairs returned");

        // #1 must be z_late1 + z_late2 with exact count 5 (2 from 80-tag records + 3 from normal records, no double-count from duplicates)
        Equal("z_late1", stats1.TopTagPairs[0].FirstKey, "top1 first");
        Equal("z_late2", stats1.TopTagPairs[0].SecondKey, "top1 second");
        Equal(5, stats1.TopTagPairs[0].Count, "top1 count (beyond old 64-tag limit + mixed records)");

        // #2 and #3: Alpha+Beta (4) and T001+T002 (4), ordered by Czech label ("Alpha" < "T001")
        Equal("alpha", stats1.TopTagPairs[1].FirstKey, "top2 alpha");
        Equal("beta", stats1.TopTagPairs[1].SecondKey, "top2 beta");
        Equal(4, stats1.TopTagPairs[1].Count, "top2 count");
        Equal("t001", stats1.TopTagPairs[2].FirstKey, "top3 t001");
        Equal("t002", stats1.TopTagPairs[2].SecondKey, "top3 t002");
        Equal(4, stats1.TopTagPairs[2].Count, "top3 count");

        // Exact 1:1 gallery parity for every displayed pair
        foreach (var p in stats1.TopTagPairs)
            Equal(p.Count, search1.Run(new() { Tags = [p.FirstKey, p.SecondKey] }).Count, $"1:1 gallery parity for {p.FirstKey}+{p.SecondKey}");

        // Order independence: reversed tag arrays yield identical TOP 5
        var cat2 = FromJson(BuildJson(t80aRev, t80bRev));
        var stats2 = new CatalogStats(cat2, new CatalogSearch(cat2));
        Equal(stats1.TopTagPairs.Count, stats2.TopTagPairs.Count, "order independence count");
        for (int i = 0; i < stats1.TopTagPairs.Count; i++)
            Equal(stats1.TopTagPairs[i], stats2.TopTagPairs[i], $"order independence item {i}");
    }

    private static void StatsTagPairsDenseBitset()
    {
        // 450 records * 100 frequent tags/record => directOps = 450 * 4950 = 2,227,500 (> DirectPairThreshold 2,000,000),
        // exercising Strategy B (ulong[] bitset + frequency-sorted branch-and-bound).
        // Add 2 extra tags ("lateA", "lateB") at positions 99 and 100 on all 450 records + 5 normal records = 455 total.
        var sb = new System.Text.StringBuilder("{\"version\":\"1.7.0\",\"postcards\":[");
        var common98 = Enumerable.Range(1, 98).Select(i => $"F{i:D3}").ToArray();
        for (int r = 0; r < 450; r++)
        {
            if (r > 0) sb.Append(',');
            sb.Append($"{{\"id\":\"D{r + 1:D4}\",\"tags\":[");
            for (int t = 0; t < 98; t++)
            {
                if (t > 0) sb.Append(',');
                // Slightly stagger frequency so F001..F098 have < 450
                string tag = (r < 440 || t < 50) ? common98[t] : $"Alt{t:D3}";
                sb.Append('"').Append(tag).Append('"');
            }
            sb.Append(",\"lateA\",\"lateB\"]}");
        }
        for (int r = 0; r < 5; r++)
            sb.Append($",{{\"id\":\"N{r + 1:D4}\",\"tags\":[\"lateA\",\"lateB\"]}}");
        sb.Append("]}");

        var catalog = FromJson(sb.ToString());
        var search = new CatalogSearch(catalog);
        var stats = new CatalogStats(catalog, search);

        Check(!stats.TagPairsUnavailable, "dense bitset must succeed within budget");
        Equal(5, stats.TopTagPairs.Count, "dense bitset TOP 5");
        Equal("latea", stats.TopTagPairs[0].FirstKey, "dense top1 latea");
        Equal("lateb", stats.TopTagPairs[0].SecondKey, "dense top1 lateb");
        Equal(455, stats.TopTagPairs[0].Count, "dense top1 exact count 455");

        foreach (var p in stats.TopTagPairs)
            Equal(p.Count, search.Run(new() { Tags = [p.FirstKey, p.SecondKey] }).Count, $"dense 1:1 gallery parity for {p.FirstKey}+{p.SecondKey}");

        // Verify CancellationToken is respected
        using var cts = new CancellationTokenSource();
        cts.Cancel();
        bool cancelled = false;
        try { _ = new CatalogStats(catalog, search, token: cts.Token); }
        catch (OperationCanceledException) { cancelled = true; }
        Check(cancelled, "CatalogStats must respect CancellationToken");
    }
}
