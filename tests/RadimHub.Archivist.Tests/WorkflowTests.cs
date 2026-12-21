using System.Text.Json.Nodes;
using RadimHub.Archivist;

/// <summary>AR-05B: collections, the Wishlist, bulk changes, tags, places and parts of documents.</summary>
internal static partial class Program
{
    private static (string, Action)[] WorkflowTests =>
    [
        ("Collections: create, rename, members, cover and delete change exactly what they say and survive a restart", CollectionLife),
        ("Collections: the code of a new one follows the counter, never repeats and does without the sections", CollectionCodes),
        ("Collections: undecided links are no members, keep their address and are not rewritten by any change", CollectionConflicts),
        ("Collections: deleting keeps the records, closes its conflicts and a failure leaves everything", CollectionDelete),
        ("Wishlist: marking as acquired keeps the note and the source; adding twice changes nothing", WishlistState),
        ("Bulk: only empty fields, tags, type and titles; the preview says exactly what happens", BulkChanges),
        ("Bulk: one batch is whole or nothing: cancel, no space, an outside change, a missing record, an invalid value", BulkFailures),
        ("Bulk: unusual values are kept and counted; the place copies follow as with one record", BulkUnusual),
        ("Titles: a natural description of the place, the type and the period without the ID (RV-04B); old 1.7.0 titles are recognised", TitlesMade),
        ("Tags: overview, rename and merge by the exact text; similar names are never merged by themselves", TagRename),
        ("Tags: the look keeps unknown members, goes with the name and can be removed", TagStyles),
        ("Places: add, edit, delete; unusual entries stay and records do not change", PlaceLife),
        ("Places: the warnings of 1.7.0, unify, aliases and ignoring that survives a restart", PlaceChecks),
        ("Places: import adds and completes, twice adds nothing; the export can be read again", PlaceFiles),
        ("Places: suggestions offer pairs first, then cities of the records", PlaceSuggestions),
        ("Parts: an envelope, a receipt and a page are added without touching the stored ones", PartsAdded),
        ("Parts: what 1.7.0 does not allow is refused; an unusual list and a new record are left alone", PartsRefused),
        ("Review RV-01: collection codes stay monotonic with lagging counters, long codes, unusual floats and overflow", CollectionCodeReviewFixes),
        ("Review RV-02: tag rename preserves unmergeable unusual styles, unknown members and matches preview", TagStyleMergeReviewFixes),
        ("Review RV-03: bulk plan collects distinct validation problems across records without unbounded duplication", BulkProblemsReviewFixes)
    ];

    private static string Told(CollectionInfo c) => $"{c.Code}|{c.Name}|{c.Description}|{string.Join(',', c.Members)}|{c.Undecided}|{c.Cover}|{c.CoverUndecided}";
    private static string Told(NativeCatalog catalog, string id) => Told(catalog.DescribeCollections().Single(c => c.Id == id));
    private static string Told(MembershipImpact i) => $"{string.Join(',', i.Changed)}|{i.Unchanged}|{i.Blocked}|{i.LosesCover}";
    private const string FirstCollection = "col_00000000-0000-4000-8000-000000000001";

    private static void CollectionLife()
    {
        var open = StoreImport(fixture: "typical.json");
        string evidence = EvidenceFiles();
        var before = OnDisk();
        string id = "";
        open = Store().Commit(open, c => id = c.AddCollection("  Žluté město ", "Popis", Noon));
        Equal("S0004|Žluté město|Popis||0||False", Told(open.Catalog, id), "new collection");
        Equal("Added:/catalog/collections/2 Changed:/catalog/meta/nextCollectionCodeNumber", Changes(before, OnDisk()), "a new collection");
        Check(id.StartsWith("col_", StringComparison.Ordinal) && Guid.TryParse(id[4..], out _), "ID");

        before = OnDisk();
        open = Store().Commit(open, c => c.EditCollection(FirstCollection, "Vzorov a okolí", "Ruční pořadí", Noon));
        Equal("Changed:/catalog/collections/0/name Changed:/catalog/collections/0/updatedAt", Changes(before, OnDisk()), "a new name");
        before = OnDisk();
        open = Store().Commit(open, c => c.EditCollection(FirstCollection, " Vzorov a okolí ", "Ruční pořadí", Noon.AddDays(1)));
        Equal("", Changes(before, OnDisk()), "the same name is no change");

        // Order of the members is the one of the user; new ones come at the end in the given order.
        Equal("P000003,P000002|1|0|False", Told(open.Catalog.PreviewMembers(FirstCollection, ["P000003", "P000001", "P000002", "P000003", "P9"], true)), "preview of adding");
        open = Store().Commit(open, c => c.AddMembers(FirstCollection, ["P000003", "P000001", "P000002", "P000003", "P9"], Noon));
        Equal("S0001|Vzorov a okolí|Ruční pořadí|P000007,P000001,P000003,P000002|0|P000007|False", Told(Store().Open("Katalog").Catalog, FirstCollection), "added");
        before = OnDisk();
        open = Store().Commit(open, c => c.AddMembers(FirstCollection, ["P000003"], Noon.AddDays(1)));
        Equal("", Changes(before, OnDisk()), "adding twice");
        open = Store().Commit(open, c => c.SetCover(FirstCollection, "P000003", Noon));
        Refused("notAMember", () => Store().Commit(open, c => c.SetCover(FirstCollection, "P000004", Noon)));
        Equal("P000001|1|0|False", Told(open.Catalog.PreviewMembers(FirstCollection, ["P000001", "P000005"], false)), "preview of removing");
        Equal("P000003|0|0|True", Told(open.Catalog.PreviewMembers(FirstCollection, ["P000003"], false)), "the cover goes");
        open = Store().Commit(open, c => c.RemoveMembers(FirstCollection, ["P000003", "P000001"], Noon));
        Equal("S0001|Vzorov a okolí|Ruční pořadí|P000007,P000002|0||False", Told(Store().Open("Katalog").Catalog, FirstCollection), "removed");
        Equal(6, open.Catalog.Records.Count, "records stay");
        Check(evidence == EvidenceFiles(), "evidence");
    }

    private static void CollectionCodes()
    {
        string Code(NativeCatalog c) { string id = c.AddCollection("", "", Noon); var made = c.DescribeCollections().Single(i => i.Id == id); Equal("Nová kolekce", made.Name, "general name"); return made.Code; }
        var empty = NativeCatalog.CreateEmpty();
        Equal("S0001 S0002", Code(empty) + " " + Code(empty), "a new catalogue");
        Equal(3L, (long)empty.Catalog["meta"]!["nextCollectionCodeNumber"]!, "counter");
        empty.DeleteCollection(empty.DescribeCollections()[1].Id);
        Equal("S0003", Code(empty), "a code of a deleted collection is not given again");
        // Without sections, with a counter behind the codes, an unusual one and codes of other shapes.
        Equal("S0001", Code(FromJson("""{"postcards":[]}""")), "no sections");
        Equal("S0008", Code(FromJson("""{"postcards":[],"collections":[{"id":"a","code":"S0007"}],"meta":{"nextCollectionCodeNumber":7}}""")), "a counter behind");
        Equal("S12346", Code(FromJson("""{"postcards":[],"collections":[{"id":"a","code":"S12345"},{"id":"b","code":"X1"},{"id":"c","code":5}]}""")), "a long code");
        var unusual = FromJson("""{"postcards":[],"collections":[{"id":"a","code":"s0003"}],"meta":{"nextCollectionCodeNumber":"čtyři","x":1}}""");
        Equal("S0004", Code(unusual), "an unusual counter");
        Equal("""{"nextCollectionCodeNumber":"čtyři","x":1}""", Plain(unusual.Catalog["meta"]), "the unusual counter stays");
    }

    private static void CollectionConflicts()
    {
        var catalog = FromJson("""{"postcards":[{"id":"A"},{"id":"B"},{"id":"B "},{"id":"C"}],"collections":[{"id":"c","name":"K","postcardIds":["A","B","C","A","B","X"],"coverPostcardId":"B","updatedAt":1}]}""");
        string State() => string.Join(' ', catalog.Conflicts.Select(c => $"{c!["field"]}:{c["value"]}:{c["occurrence"]}/{c["repetitions"]}:{c["state"]}"));
        string state = State();
        int undecided = catalog.DescribeCollections()[0].Undecided;
        Check(undecided >= 2 && catalog.DescribeCollections()[0] is { Cover: null, CoverUndecided: true } info && info.Members.SequenceEqual(["A", "C"]), "what is undecided");
        // An undecided link is not removed, and the surely meant record is added beside it.
        Equal("|1|0|False", Told(catalog.RemoveMembers("c", ["B"], Noon)), "an undecided record is no member");
        Equal("B|0|0|False", Told(catalog.AddMembers("c", ["B"], Noon)), "an explicit choice");
        Equal("""["A","B","C","A","B","X","B"]""", Plain(catalog.Collections[0]!["postcardIds"]), "added at the end");
        Check(catalog.DescribeCollections()[0] is { } more && more.Members.SequenceEqual(["A", "C", "B"]) && more.Undecided == undecided, "confirmed now, the others stay undecided");
        catalog.RemoveMembers("c", ["A"], Noon);
        Equal("""["B","C","B","X","B"]""", Plain(catalog.Collections[0]!["postcardIds"]), "both places of A");
        catalog.RemoveMembers("c", ["B"], Noon);
        Equal("""["B","C","B","X"]""", Plain(catalog.Collections[0]!["postcardIds"]), "the confirmed one only");
        Equal(state, State(), "addresses of the conflicts");
        // The cover under a conflict changes by an explicit decision only.
        Refused("undecidedCover", () => catalog.SetCover("c", "C", Noon));
        Equal(state, State(), "refused cover");
        catalog.SetCover("c", "C", Noon, decide: true);
        Check((string?)catalog.Collections[0]!["coverPostcardId"] == "C" && catalog.Conflicts.OfType<JsonObject>().Where(c => (string?)c["field"] == "coverPostcardId").All(c => (string?)c["state"] == "resolved" && (string?)c["chosen"] == "C" && (string?)c["value"] == "B"), "decided cover");
        // A conflict that lost its address covers every link of its value, so nothing of that value can be added.
        foreach (var conflict in catalog.Conflicts.OfType<JsonObject>().Where(c => (string?)c["field"] == "postcardIds" && (string?)c["value"] == "B")) conflict["repetitions"] = 9;
        Equal("|0|1|False", Told(catalog.AddMembers("c", ["B"], Noon)), "a lost address");
        Equal("""["B","C","B","X"]""", Plain(catalog.Collections[0]!["postcardIds"]), "nothing added");
        // An unusual list of links is shown, never changed.
        var odd = FromJson("""{"postcards":[{"id":"A"}],"collections":[{"id":"c","postcardIds":"A"},{"id":"d"}]}""");
        Check(odd.DescribeCollections()[0].Fixed && !odd.DescribeCollections()[1].Fixed, "unusual links");
        Refused("unusualLinks", () => odd.AddMembers("c", ["A"], Noon));
        odd.AddMembers("d", ["A"], Noon); odd.EditCollection("d", "N", "", Noon);
        Equal("""{"id":"d","postcardIds":["A"],"updatedAt":1797681600000,"name":"N"}""", Plain(odd.Collections[1]), "missing members appear only when needed");
    }

    private static void CollectionDelete()
    {
        var open = StoreImport();
        string evidence = EvidenceFiles();
        var before = OnDisk();
        var first = open.Catalog.DescribeCollections()[0];
        Check(first.Undecided + (first.CoverUndecided ? 1 : 0) > 0, "the fixture has undecided links");
        Refused("noSpace", () => Store(new(FreeSpace: _ => 1000)).Commit(open, c => c.DeleteCollection(first.Id)));
        Check(StrictJson.Identical(before, OnDisk()) && StrictJson.Identical(before, open.Catalog.Root), "a failed deletion");
        open = Store().Commit(open, c => c.DeleteCollection(first.Id));
        Check(StrictJson.Identical(before["catalog"]!["postcards"], OnDisk()["catalog"]!["postcards"]) && StrictJson.Identical(before["setAside"], OnDisk()["setAside"]) && evidence == EvidenceFiles(), "records and evidence");
        Check(open.Catalog.DescribeCollections().All(c => c.Id != first.Id) && open.Catalog.DescribeCollections().Count == before["catalog"]!["collections"]!.AsArray().Count - 1, "deleted");
        var closed = open.Catalog.Conflicts.OfType<JsonObject>().Where(c => (string?)c["owner"] == first.Id).ToArray();
        Check(closed.Length > 0 && closed.All(c => (string?)c["state"] != "open" && c.ContainsKey("value")), "its conflicts keep the original value and are closed");
        Refused("recordMissing", () => Store().Commit(open, c => c.DeleteCollection(first.Id)));
        Check(new CatalogSearch(Store().Open("Katalog").Catalog).Entries.All(e => !e.Collections.Contains(first.Id) && !e.UncertainCollections.Contains(first.Id)), "nothing refers to it");
    }

    private static BulkPlan PlanOf(NativeCatalog catalog, BulkEdit edit, params string[] ids) => BulkPlan.Create(catalog.Items.Where(i => ids.Length == 0 || ids.Contains(i.Id)), edit);
    private static string Told(BulkPlan plan) => $"{plan.Selected}/{plan.Changed} {string.Join(' ', plan.Fields.Select(f => $"{f.Path}:{f.Records}:{f.Overwritten}"))} kept {plan.Kept}";

    private static void WishlistState()
    {
        var open = StoreImport(fixture: "typical.json");
        var before = OnDisk();
        var plan = PlanOf(open.Catalog, new() { Wanted = false });
        Equal("6/1 wishlist:1:0 kept 0", Told(plan), "acquired");
        open = Store().Commit(open, c => c.Apply(plan, Noon));
        Equal("Changed:/catalog/postcards/5/updatedAt Changed:/catalog/postcards/5/wishlist", Changes(before, OnDisk()), "the note and the source stay");
        var add = PlanOf(open.Catalog, new() { Wanted = true }, "P000001", "P000007");
        open = Store().Commit(open, c => c.Apply(add, Noon));
        Equal(2, new CatalogSearch(open.Catalog).Run(new() { Wanted = true }).Count, "wanted");
        Equal("2/0  kept 0", Told(PlanOf(open.Catalog, new() { Wanted = true }, "P000001", "P000007")), "adding twice");
        // Something else than yes and no is not called wanted. It is no change to say that it is not.
        var odd = FromJson("""{"postcards":[{"id":"a"},{"id":"b","wishlist":"true"},{"id":"c","wishlist":{"x":1}}]}""");
        Equal("3/0  kept 1", Told(PlanOf(odd, new() { Wanted = false })), "nothing is invented");
        Equal("3/2 wishlist:2:0 kept 1", Told(PlanOf(odd, new() { Wanted = true })), "an unusual value stays");
        // In the form of one record the same three fields.
        var draft = RecordDraft.Edit(Item(open.Catalog, "P000002"));
        draft.SetFlag("wishlist", true); draft.SetText("wishlistNote", "dražba"); draft.SetText("wishlistSourceUrl", "https://example.org/");
        before = OnDisk();
        Store().Commit(open, c => c.Edit(draft, Noon));
        Equal("Changed:/catalog/postcards/1/updatedAt Changed:/catalog/postcards/1/wishlist Changed:/catalog/postcards/1/wishlistNote Changed:/catalog/postcards/1/wishlistSourceUrl", Changes(before, OnDisk()), "in the form");
    }

    private static void BulkChanges()
    {
        var open = StoreImport(fixture: "typical.json");
        string evidence = EvidenceFiles();
        var edit = new BulkEdit { City = " Město ", Country = "Země", Year = "1912", Category = "other", OnlyEmpty = true, AddTags = ["kostel", "nový"], RemoveTags = ["náměstí"] };
        var plan = PlanOf(open.Catalog, edit, "P000001", "P000003", "P000004", "P000007");
        // The period is overwritten also with "only empty", as in 1.7.0, and the preview says so.
        Equal("4/4 category:3:3 tags:4:0 city:2:0 country:2:0 year:1:0 kept 0", Told(plan), "preview");
        Equal("P000001 category pre1945>other", plan.Samples.Select(s => $"{s.Id} {s.Path} {s.Before}>{s.After}").First(), "sample");
        var before = OnDisk();
        open = Store().Commit(open, c => c.Apply(plan, Noon));
        var changes = StrictJson.Differences(before, OnDisk());
        Equal(plan.Fields.Where(f => f.Path != "tags").Sum(f => f.Records) + plan.Changed, changes.Count(d => !d.Pointer.Contains("/tags", StringComparison.Ordinal) && !d.Pointer.Contains("/location/", StringComparison.Ordinal)), "exactly what was promised");
        Equal("""["kostel","Litografie","nový"]""", Plain(Item(open.Catalog, "P000001").Raw["tags"]), "tags keep their order and the existing one is not repeated");
        Equal("Vzorov 1912", Item(open.Catalog, "P000007").Text("city") + " " + Item(open.Catalog, "P000007").Text("year"), "only empty");
        Equal("Město other", Item(open.Catalog, "P000003").Text("city") + " " + Item(open.Catalog, "P000003").Text("category"), "filled");
        Check(evidence == EvidenceFiles(), "evidence");
        Equal("4/0  kept 0", Told(PlanOf(open.Catalog, edit, "P000001", "P000003", "P000004", "P000007")), "the second time");
        // Without "only empty" everything changes; the type keeps hidden details; titles come from the new values.
        plan = PlanOf(open.Catalog, new() { City = "Žďár", Type = "letter", Titles = true }, "P000001", "P000002");
        Equal("2/2 documentType:1:1 city:2:2 title:2:2 kept 0", Told(plan), "overwriting");
        open = Store().Commit(open, c => c.Apply(plan, Noon));
        Equal("Žďár – Náměstí (cca 1912)", Item(open.Catalog, "P000001").Title, "title of the new values (RV-04B: natural format)");
        Check(Item(open.Catalog, "P000001").Components.Count() == 1 && new BulkEdit { City = "  " }.IsEmpty && !edit.IsEmpty, "parts stay");
    }

    private static void BulkFailures()
    {
        var open = StoreImport(fixture: "typical.json");
        var before = OnDisk();
        var plan = PlanOf(open.Catalog, new() { Country = "X", AddTags = ["y"] });
        Refused("noSpace", () => Store(new(FreeSpace: _ => 1000)).Commit(open, c => c.Apply(plan, Noon)));
        using (var cancel = new CancellationTokenSource()) Cancelled(() => Store(new(Step: (step, _) => { if (step == "save") cancel.Cancel(); })).Commit(open, c => c.Apply(plan, Noon), cancel.Token));
        using (var cancel = new CancellationTokenSource()) { cancel.Cancel(); Cancelled(() => BulkPlan.Create(open.Catalog.Items, new() { Country = "X" }, cancel.Token)); }
        Check(StrictJson.Identical(before, OnDisk()) && StrictJson.Identical(before, open.Catalog.Root), "after the failures, also in memory");
        // Half of a character is found before the question, not by the save.
        Check(PlanOf(open.Catalog, new() { City = "a\uD83D" }) is { Problems: [{ Path: "city" }] } && PlanOf(open.Catalog, new() { AddTags = ["\uDE00"] }).Problems.Count == 1, "an invalid value");
        Check(CaughtAny(() => Store().Commit(open, c => c.Apply(PlanOf(open.Catalog, new() { City = "a\uD83D" }), Noon))) is not null && StrictJson.Identical(before, OnDisk()), "and the save would refuse it too");
        // A record of the batch is gone: nothing of the batch is written.
        Refused("recordMissing", () => Store().Commit(open, c => { c.Delete("P000004", Noon); c.Apply(plan, Noon); }));
        Check(StrictJson.Identical(before, OnDisk()), "a missing record");
        // Another program changed the file between the preview and the save.
        var outside = OnDisk(); outside["catalog"]!["postcards"]![0]!["title"] = "jinak";
        File.WriteAllBytes(StorePath("catalog.json"), StrictJson.Write(outside));
        Refused("changedOutside", () => Store().Commit(open, c => c.Apply(plan, Noon)));
        Check(StrictJson.Identical(outside, OnDisk()), "the outside change stays");
    }

    private static void BulkUnusual()
    {
        var catalog = FromJson("""
            {"postcards":[{"id":"a","tags":"x, y","city":{"cz":"Brno"},"location":{"city":"Praha","label":null}},{"id":"b","tags":[5,"x"],"city":"Brno","year":1912,"location":{"city":"Brno"}},{"id":"c","location":"text"}]}
            """);
        var plan = PlanOf(catalog, new() { City = "Ostrava", Label = "Dům", AddTags = ["z"], Year = "1912" });
        Equal("3/3 kept 2", $"{plan.Selected}/{plan.Changed} kept {plan.Kept}", "unusual parts");
        catalog.Apply(plan, Noon);
        Equal($$$"""[{"id":"a","tags":"x, y","city":{"cz":"Brno"},"location":{"city":"Praha","label":"Dům"},"year":"1912","updatedAt":"{{{NoonText}}}"},{"id":"b","tags":[5,"x","z"],"city":"Ostrava","year":1912,"location":{"city":"Ostrava","label":"Dům"},"updatedAt":"{{{NoonText}}}"},{"id":"c","location":"text","city":"Ostrava","year":"1912","tags":["z"],"updatedAt":"{{{NoonText}}}"}]""", Plain(catalog.Records), "result");
    }

    private static void TitlesMade()
    {
        string Title(string json) => BulkPlan.TitleOf(DraftOf(json));
        Equal("Česká Lípa (před 1945)", Title("""{"id":"P000012","documentType":"postcard","city":" Česká  Lípa ","country":"Česká republika","category":"pre1945"}"""), "a postcard has no type, spaces are cleaned, the period is spoken");
        Equal("Korespondenční lístek", Title("""{"id":"P1","documentType":"correspondenceCard"}"""), "empty parts are left out");
        Equal("Ústí-nad-Labem – Dopis", Title("""{"id":"P1","documentType":"letter","city":"Ústí-nad-Labem","country":"???"}"""), "the text is kept as written");
        Equal("|Fotografie|Faktura", Title("""{"id":"P1","documentType":"blueprint"}""") + "|" + Title("""{"id":"P1","documentType":"photograph"}""") + "|" + Title("""{"id":"P1","documentType":"invoice"}"""), "types; nothing to say gives no title");
        Check(BulkPlan.IsLegacyGeneratedTitle("P000012", "P000012_Ceska_Lipa_Ceska_republika_pre1945") && !BulkPlan.IsLegacyGeneratedTitle("P000012", "Česká Lípa (před 1945)"), "an old generated title is recognised");
    }

    private static string Told(TagImpact i) => $"{i.Records}/{i.Both}/{i.Existing}/{i.Kept}";

    private static void TagRename()
    {
        var open = StoreImport();
        Equal(" ulice :1 Ulice:1 a,b:1 ulice:1", string.Join(' ', open.Catalog.DescribeTags().OrderBy(t => t.Name, StringComparer.Ordinal).Select(t => $"{t.Name}:{t.Records}")), "every text is one tag");
        Equal("1/1/1/0", Told(open.Catalog.PreviewRename("Ulice", "ulice")), "preview");
        var before = OnDisk();
        open = Store().Commit(open, c => c.RenameTag("Ulice", "ulice", Noon));
        string at = $"/catalog/postcards/{open.Catalog.Items.ToList().FindIndex(i => i.Id == "P000018")}";
        Equal("""["ulice"," ulice ","a,b"]""", Plain(open.Catalog.Items.Single(i => i.Id == "P000018").Raw["tags"]), "only the exact name; the similar one stays");
        Check(StrictJson.Differences(before, OnDisk()).All(d => d.Pointer.StartsWith(at + "/tags", StringComparison.Ordinal) || d.Pointer == at + "/updatedAt" || d.Pointer.StartsWith("/catalog/tagStyles/", StringComparison.Ordinal)), "nothing else");
        Equal("""{"ulice":{"color":"red","customProp":1}}""", Plain(OnDisk()["catalog"]!["tagStyles"]), "the look went along");
        // An old text with commas and unusual members stay; the look stays for them as well.
        var catalog = FromJson("""{"postcards":[{"id":"a","tags":["x",5,"y","x"]},{"id":"b","tags":"x, z"},{"id":"c","tags":["z"],"updatedAt":"1"}],"tagStyles":{"x":{"color":"#111"}}}""");
        Equal("1/0/0/1", Told(catalog.PreviewRename("x", "w")), "an old text is kept");
        catalog.RenameTag("x", "w", Noon);
        Equal($$$"""[{"id":"a","tags":["w",5,"y"],"updatedAt":"{{{NoonText}}}"},{"id":"b","tags":"x, z"},{"id":"c","tags":["z"],"updatedAt":"1"}] {"x":{"color":"#111"},"w":{"color":"#111"}}""", Plain(catalog.Records) + " " + Plain(catalog.Catalog["tagStyles"]), "result");
        Check(NativeCatalog.TagNameProblem("a,b") != null && NativeCatalog.TagNameProblem(" ") != null && NativeCatalog.TagNameProblem("\uD83D") != null && NativeCatalog.TagNameProblem(" Nové město ") == null, "names");
        Refused("tagName", () => catalog.RenameTag("z", "a;b", Noon));
    }

    private static void TagStyles()
    {
        var catalog = FromJson("""{"postcards":[{"id":"a","tags":["x"]}],"tagStyles":{"x":{"color":"red","customProp":1,"icon":"⛪★x"},"y":{"color":"#123456","textColor":null,"icon":""},"z":"#fff"}}""");
        Equal("x:1:True:False:⛪★: y:0:True:False::#123456 z:0:True:True::", string.Join(' ', catalog.DescribeTags().Select(t => $"{t.Name}:{t.Records}:{t.HasStyle}:{t.Unusual}:{t.Style.Icon}:{t.Style.Color}")), "overview with unused ones");
        catalog.SetTagStyle("x", catalog.DescribeTags()[0].Style with { Text = "#FFF" });
        Equal("""{"color":"red","customProp":1,"icon":"⛪★x","textColor":"#FFF","borderColor":null,"textShadowColor":null}""", Plain(catalog.Catalog["tagStyles"]!["x"]), "an unusual colour stays until another one is chosen");
        catalog.RenameTag("x", "y", Noon);
        Equal("""{"y":{"color":"#123456","textColor":"#FFF","icon":"⛪★x","customProp":1,"borderColor":null,"textShadowColor":null},"z":"#fff"}""", Plain(catalog.Catalog["tagStyles"]), "the own look wins, gaps are filled");
        Refused("unusualStyles", () => catalog.SetTagStyle("z", TagStyle.None));
        catalog.SetTagStyle("y", null);
        Equal("""{"z":"#fff"}""", Plain(catalog.Catalog["tagStyles"]), "removed look");
        var bare = FromJson("""{"postcards":[]}""");
        bare.SetTagStyle("n", null); Check(bare.Catalog["tagStyles"] == null, "nothing to remove");
        bare.SetTagStyle("n", new("#abc", null, null, null, "⛪")); Equal("""{"n":{"color":"#abc","textColor":null,"borderColor":null,"textShadowColor":null,"icon":"⛪"}}""", Plain(bare.Catalog["tagStyles"]), "as 1.7.0 writes it");
        Check(TagStyle.ColorOf(" #AbC ") == "#AbC" && TagStyle.ColorOf("#12345") == null && TagStyle.ColorOf("red") == null, "colours");
    }

    private static string Told(IEnumerable<PlaceEntry> places) => string.Join(' ', places.Select(p => $"{p.Czech}={p.German}({string.Join(',', p.Aliases)})"));

    private static void PlaceLife()
    {
        var open = StoreImport();
        Check(open.Catalog.UnusualPlaces == 1 && Told(open.Catalog.Places) == "Příkladov=Beispielstadt(Beispiel)", "an entry without the German name is only counted: " + Told(open.Catalog.Places));
        var before = OnDisk();
        open = Store().Commit(open, c => c.AddPlace("  Česká   Lípa ", "Böhmisch Leipa", ["Lipa", "lípa", "CESKA LIPA", ""], Noon));
        Equal("Added:/catalog/placeDictionary/items/2", Changes(before, OnDisk()), "added");
        Check(open.Catalog.Places[1] is { Czech: "Česká Lípa", Aliases: ["Lipa"] } made && made.Id.StartsWith($"place_{Noon.ToUnixTimeMilliseconds()}_", StringComparison.Ordinal), "the entry");
        before = OnDisk();
        open = Store().Commit(open, c => c.EditPlace(c.Places[0], "Příkladov", "Beispielstadt", ["Beispiel", "Bsp"], c.Places[0].CountryCode));
        Equal("""Changed:/catalog/placeDictionary/items/1/aliases""", Sorted(Changes(before, OnDisk()).Split(' ').Select(c => c.Split("/aliases")[0] + "/aliases").Distinct()).Replace("Added", "Changed", StringComparison.Ordinal).Split(' ')[0], "only the aliases");
        Equal("doplněk", (string?)OnDisk()["catalog"]!["placeDictionary"]!["items"]![1]!["note"], "an unknown member");
        Refused("place", () => Store().Commit(open, c => c.AddPlace("česká lípa", "böhmisch leipa", [], Noon)));
        Refused("place", () => Store().Commit(open, c => c.AddPlace("x", " ", [], Noon)));
        var stale = open.Catalog.Places[0] with { German = "Jinde" };
        Refused("recordMissing", () => Store().Commit(open, c => c.DeletePlace(stale)));
        before = OnDisk();
        open = Store().Commit(open, c => c.DeletePlace(c.Places[0]));
        Check(StrictJson.Identical(before["catalog"]!["postcards"], OnDisk()["catalog"]!["postcards"]) && open.Catalog.Places.Count == 1 && open.Catalog.UnusualPlaces == 1 && (int?)OnDisk()["catalog"]!["placeDictionary"]!["future"] == 1, "records and unusual parts stay");
        // The oldest name of the list, no list at all, and a section that nobody understands.
        var old = FromJson("""{"postcards":[],"placeDictionary":{"entries":[{"cz":"A","de":"B","aliases":"c, d"}]}}""");
        old.AddPlace("E", "F", [], Noon);
        Check(old.Catalog["placeDictionary"]!["entries"]!.AsArray().Count == 2 && Told(old.Places) == "A=B(c,d) E=F()", "entries");
        var none = FromJson("""{"postcards":[]}"""); none.AddPlace("E", "F", [], Noon);
        Equal("ignoredWarnings items version", Sorted(none.Catalog["placeDictionary"]!.AsObject().Select(p => p.Key)), "a new section");
        var odd = NativeCatalog.CreateEmpty(); odd.Catalog["placeDictionary"] = new JsonObject { ["items"] = "text" };
        Refused("unusualPlaces", () => odd.AddPlace("E", "F", [], Noon));
    }

    private static NativeCatalog WithPlaces(params string[] pairs)
    {
        var catalog = NativeCatalog.CreateEmpty();
        catalog.Catalog["placeDictionary"] = new JsonObject { ["version"] = 1, ["items"] = new JsonArray([.. pairs.Select((p, i) => (JsonNode)new JsonObject { ["id"] = "p" + i, ["cz"] = p.Split('=')[0], ["de"] = p.Split('=')[1].Split('+')[0], ["aliases"] = new JsonArray([.. p.Split('+').Skip(1).Select(a => (JsonNode)a)]) })]), ["ignoredWarnings"] = new JsonArray() };
        return catalog;
    }

    private static void PlaceChecks()
    {
        string[] pairs = ["Děčín=Tetschen+Tečín", "Decin=Bodenbach+Boden", "Děčín=Tetchen", "Liberec=Reichenberg", "Libereček=Reichenberg", "Úplně=Jinde"];
        var catalog = WithPlaces(pairs);
        var warnings = catalog.PlaceWarnings();
        Equal("cz-multi-de:decin|de-multi-cz:reichenberg|typo:de:tetschen:tetchen:Děčín|typo:cz:liberec:liberecek:Reichenberg", string.Join('|', warnings.Select(w => w.Id)), "the IDs of 1.7.0");
        Check(warnings[0] is { Kind: PlaceWarningKind.MoreGerman, Shared: "Děčín", Kept.German: "Tetschen", Others.Count: 2 } && warnings[1].ValueOf(warnings[1].Kept) == "Liberec", "what they say");
        catalog.SettlePlaceWarning(warnings[0], asAliases: true);
        Equal("Děčín=Tetschen(Tečín,Bodenbach,Boden,Tetchen) Liberec=Reichenberg() Libereček=Reichenberg() Úplně=Jinde()", Told(catalog.Places), "aliases; aliases of the removed entries are not lost");
        catalog.SettlePlaceWarning(catalog.PlaceWarnings()[0], asAliases: false);
        Equal("Děčín=Tetschen(Tečín,Bodenbach,Boden,Tetchen) Liberec=Reichenberg() Úplně=Jinde()", Told(catalog.Places), "unified and joined");
        Equal(0, catalog.PlaceWarnings().Count, "no warning left");
        // Another spelling of the common name is not silently joined.
        catalog = WithPlaces(pairs); catalog.SettlePlaceWarning(catalog.PlaceWarnings()[0], asAliases: false);
        Equal("Děčín=Tetschen(Tečín) Decin=Tetschen(Boden) Liberec=Reichenberg() Libereček=Reichenberg() Úplně=Jinde()", Told(catalog.Places), "unify");

        var open = Store().CreateEmpty("Katalog");
        open = Store().Commit(open, c => { c.AddPlace("Aš", "Asch", [], Noon); c.AddPlace("Aš", "Ascha", [], Noon); });
        foreach (var warning in open.Catalog.PlaceWarnings()) open = Store().Commit(open, c => c.IgnorePlaceWarning(warning.Id));
        Check(Store().Open("Katalog").Catalog is { } again && again.PlaceWarnings().Count == 0 && again.IgnoredPlaceWarnings.Count == 2, "ignoring survives a restart");
        Refused("recordMissing", () => Store().Commit(open, c => c.SettlePlaceWarning(warnings[0], false)));
    }

    private static string Told(PlaceImport i) => $"{i.Add}+{i.Extend}-{i.Skipped}!{i.Ignored}";

    private static void PlaceFiles()
    {
        var catalog = WithPlaces("Děčín=Tetschen+Tečín");
        byte[] file = Utf8("""{"items":[{"id":"p0","cz":"Liberec","de":"Reichenberg"},{"cz":" děčín","de":"TETSCHEN","aliases":["Bodenbach","tecin"]},{"cz":"jen česky"},5,{"cz":"Liberec","de":"reichenberg","aliases":["Libr"]}],"ignoredWarnings":["w",7]}""");
        var import = catalog.PreviewPlaces(file);
        Equal("1+1-2!1", Told(import), "preview"); Equal("Děčín=Tetschen(Tečín)", Told(catalog.Places), "a preview changes nothing");
        catalog.ImportPlaces(import, Noon);
        Equal("Děčín=Tetschen(Tečín,Bodenbach) Liberec=Reichenberg(Libr)", Told(catalog.Places), "imported");
        Check(catalog.Places[1].Id != "p0" && catalog.IgnoredPlaceWarnings.SequenceEqual(["w"]), "an ID is not given twice");
        Equal("0+0-2!0", Told(catalog.PreviewPlaces(file)), "the second time nothing");
        // The export is a dictionary of 1.7.0 and returns the same content; the bare and the older list are read too.
        var copy = NativeCatalog.CreateEmpty(); copy.ImportPlaces(copy.PreviewPlaces(catalog.ExportPlaces()), Noon);
        Check(StrictJson.Identical(catalog.Catalog["placeDictionary"], copy.Catalog["placeDictionary"]), "round trip");
        Equal("1+0-0!0 1+0-0!0", Told(copy.PreviewPlaces(Utf8("""[{"cz":"A","de":"B"}]"""))) + " " + Told(copy.PreviewPlaces(Utf8("""{"entries":[{"cz":"A","de":"B"}]}"""))), "older files");
        Refused("notPlaces", () => copy.PreviewPlaces(Utf8("""{"postcards":[]}""")));
        Check(CaughtAny(() => copy.PreviewPlaces(Utf8("nic"))) is MigrationException, "no JSON");
        var open = StoreImport(); var before = OnDisk();
        Store().Commit(open, c => c.ImportPlaces(c.PreviewPlaces(file), Noon));
        Check(StrictJson.Differences(before, OnDisk()).All(d => d.Pointer.StartsWith("/catalog/placeDictionary/", StringComparison.Ordinal)), "nothing but the dictionary");
    }

    private static void PlaceSuggestions()
    {
        var catalog = WithPlaces("Vzorov=Musterstadt+Starý Vzor", "Nový Vzorov=Neu Musterstadt");
        foreach (string city in (string[])["Vzorov", "Vzorkovice", "Vzorkovice", "Mustr", "Vzor"]) catalog.Records.Add((JsonNode)new JsonObject { ["id"] = "r" + catalog.Records.Count, ["city"] = city });
        var cities = new CatalogSearch(catalog).Cities;
        string Offer(string typed) => string.Join(' ', PlaceDictionary.Suggest(typed, catalog.Places, cities).Select(s => $"{s.City.Replace(' ', '_')}={s.German?.Replace(' ', '_')}"));
        Equal("Vzorov=Musterstadt Vzorkovice= Vzor= Nový_Vzorov=Neu_Musterstadt", Offer("vzor"), "beginnings, then the inside; the pair instead of the bare city");
        Equal("Vzorov=Musterstadt Mustr= Nový_Vzorov=Neu_Musterstadt", Offer("MUST"), "the German name");
        Equal("Vzorov=Musterstadt", Offer("stary"), "an alias"); Equal("", Offer("  "), "nothing typed"); Equal("", Offer("xyz"), "nothing found");
    }

    private static void PartsAdded()
    {
        var open = StoreImport(fixture: "typical.json");
        var before = OnDisk();
        var draft = RecordDraft.Edit(Item(open.Catalog, "P000002"));
        Check(draft.CanAddComponents && draft.CanAddPage && draft.Components.Count == 2, "a letter");
        draft.AddPage(); draft.AddComponent("envelope"); draft.AddComponent("postalReceipt");
        Equal("components", string.Join(' ', draft.Changed), "one change");
        Store().Commit(open, c => c.Edit(draft, Noon));
        var stored = OnDisk()["catalog"]!["postcards"]![1]!["components"]!.AsArray();
        var old = before["catalog"]!["postcards"]![1]!["components"]!.AsArray();
        int pages = old[0]!["pages"]!.AsArray().Count;
        Check(StrictJson.Differences(before, OnDisk()).All(d => d.Kind == DifferenceKind.Added && d.Pointer.StartsWith("/catalog/postcards/1/components/", StringComparison.Ordinal) || d.Pointer == "/catalog/postcards/1/updatedAt"), "the stored ones did not change");
        Equal($$"""{"id":"page-{{pages + 1}}","pageLabel":"Strana {{pages + 1}}","pageOrder":{{pages}},"imageSlot":""}""", Plain(stored[0]!["pages"]![pages]), "the page");
        Equal("""{"id":"envelope-2","componentType":"envelope","label":"Obálka 2","order":2,"pages":[{"id":"front","pageLabel":"Přední strana obálky","pageOrder":0,"imageSlot":""},{"id":"back","pageLabel":"Zadní strana obálky","pageOrder":1,"imageSlot":""}]}""", Plain(stored[2]), "the second envelope");
        Equal("postalReceipt-1 Podací lístek 3", $"{stored[3]!["id"]} {stored[3]!["label"]} {stored[3]!["order"]}", "the receipt");
        draft = RecordDraft.Edit(Item(open.Catalog, "P000002")); draft.AddPage(); draft.UndoComponents();
        Check(!draft.IsDirty, "taken back");
        // Taken IDs, unusual orders and a record of the first versions.
        draft = DraftOf("""{"id":"a","documentType":"postcard","components":[{"id":"insert-2","componentType":"insert","order":"x","z":1},{"id":"e","componentType":"envelope","order":7.5}]}""");
        draft.AddComponent("insert");
        Equal("insert-3 Vložený dokument 2 8", $"{draft.Components[2]["id"]} {draft.Components[2]["label"]} {draft.Components[2]["order"]}", "a free ID behind the others");
        draft = DraftOf("""{"id":"a","documentType":"photograph"}"""); draft.AddComponent("detailScan");
        Equal("Fotografie Doplňkový scan", string.Join(' ', draft.Components.Select(c => (string?)c["label"])), "the parts of the type come first");
    }

    private static void PartsRefused()
    {
        var postcard = DraftOf("""{"id":"a","documentType":"postcard","components":[]}""");
        Check(postcard.CanAddComponents && !postcard.CanAddPage, "a postcard has no more pages");
        Check(CaughtAny(postcard.AddPage) is InvalidOperationException && CaughtAny(() => postcard.AddComponent("postalReceipt")) is InvalidOperationException && !postcard.IsDirty, "refused");
        foreach (string json in (string[])["""{"id":"a","documentType":"letter","components":"text"}""", """{"id":"a","documentType":"letter","components":[5]}""", """{"id":"a","documentType":"blueprint","components":[]}"""])
            Check(DraftOf(json) is { CanAddComponents: false, CanAddPage: false }, json);
        Check(DraftOf("""{"id":"a","documentType":"letter","components":[{"id":"e","componentType":"envelope"}]}""") is { CanAddComponents: true, CanAddPage: false }, "no main document");
        Check(!RecordDraft.New().CanAddComponents, "a new record");
    }

    private static void CollectionCodeReviewFixes()
    {
        string Code(NativeCatalog c) { string id = c.AddCollection("", "", Noon); return c.DescribeCollections().Single(i => i.Id == id).Code; }

        // Lagging counter behind existing highest code must not reuse a lower deleted code (S0002)
        var lagging = FromJson("""{"postcards":[],"collections":[{"id":"a","code":"S0005"}],"meta":{"nextCollectionCodeNumber":2}}""");
        Equal("S0006", Code(lagging), "lagging counter must advance above highest existing code");
        Equal(7L, (long)lagging.Catalog["meta"]!["nextCollectionCodeNumber"]!, "updated counter after lagging");

        // Long numeric code (> 10 chars total) must be recognized in highest
        var longCode = FromJson("""{"postcards":[],"collections":[{"id":"a","code":"S1000000000"}]}""");
        Equal("S1000000001", Code(longCode), "code longer than 10 chars");

        // Non-integer float counter is preserved as unusual metadata while code stays monotonic
        var floatCounter = FromJson("""{"postcards":[],"collections":[{"id":"a","code":"S0005"}],"meta":{"nextCollectionCodeNumber":1.5}}""");
        Equal("S0006", Code(floatCounter), "monotonic code with float counter");
        Equal("1.5", floatCounter.Catalog["meta"]!["nextCollectionCodeNumber"]!.ToJsonString(), "unusual float counter preserved");

        // Boundary overflow refused cleanly without mutating collections
        var atLimitCounter = FromJson("""{"postcards":[],"collections":[{"id":"a","code":"S0001"}],"meta":{"nextCollectionCodeNumber":9223372036854775807}}""");
        Refused("codeLimit", () => atLimitCounter.AddCollection("X", "", Noon));
        Equal(1, atLimitCounter.Collections.Count, "counter overflow must not add collection");

        var atLimitCode = FromJson("""{"postcards":[],"collections":[{"id":"a","code":"S9223372036854775807"}]}""");
        Refused("codeLimit", () => atLimitCode.AddCollection("X", "", Noon));
        Equal(1, atLimitCode.Collections.Count, "highest code overflow must not add collection");
    }

    private static void TagStyleMergeReviewFixes()
    {
        // Case 1: Unusual source style + standard target style -> target keeps precedence, unusual source preserved, preview matches
        var c1 = FromJson("""{"postcards":[{"id":"1","tags":["Old"]},{"id":"2","tags":["New"]}],"tagStyles":{"Old":"#ff0000","New":{"color":"#00ff00","extra":1}}}""");
        var p1 = c1.PreviewRename("Old", "New");
        Check(p1.StyleKept && p1.Records == 1 && p1.Existing == 1, "preview must report StyleKept for unusual source");
        var r1 = c1.RenameTag("Old", "New", Noon);
        Equal(p1, r1, "actual rename impact must match preview");
        Equal("\"#ff0000\"", c1.Catalog["tagStyles"]!["Old"]!.ToJsonString(), "unusual source style must not be silently dropped");
        Equal("""{"color":"#00ff00","extra":1}""", Plain(c1.Catalog["tagStyles"]!["New"]), "target style must remain intact");

        // Case 2: Standard source style with unknown member + unusual target style -> both preserved, preview matches
        var c2 = FromJson("""{"postcards":[{"id":"1","tags":["Old"]},{"id":"2","tags":["New"]}],"tagStyles":{"Old":{"color":"#112233","custom":42},"New":[1,2]}}""");
        var p2 = c2.PreviewRename("Old", "New");
        Check(p2.StyleKept, "preview must report StyleKept for unusual target");
        Equal(p2, c2.RenameTag("Old", "New", Noon), "rename impact must match preview");
        Equal("""{"color":"#112233","custom":42}""", Plain(c2.Catalog["tagStyles"]!["Old"]), "source object style must not be dropped when target is unusual");
        Equal("[1,2]", Plain(c2.Catalog["tagStyles"]!["New"]), "unusual target style must stay intact");

        // Case 3: Unusual source style + no target style -> moved cleanly without loss
        var c3 = FromJson("""{"postcards":[{"id":"1","tags":["Old"]}],"tagStyles":{"Old":"#ff0000"}}""");
        var p3 = c3.PreviewRename("Old", "Fresh");
        Check(!p3.StyleKept, "unusual style moved to empty target is not StyleKept");
        c3.RenameTag("Old", "Fresh", Noon);
        Check(c3.Catalog["tagStyles"]!["Old"] == null && c3.Catalog["tagStyles"]!["Fresh"]!.ToJsonString() == "\"#ff0000\"", "unusual style moved to Fresh");

        // Case 4: Both standard objects -> target wins on conflicts, missing fields & unknown members copied from source, source removed
        var c4 = FromJson("""{"postcards":[{"id":"1","tags":["Old"]},{"id":"2","tags":["New"]}],"tagStyles":{"Old":{"color":"#111111","borderColor":"#222222","icon":"★","fromExtra":"kept"},"New":{"color":"#00ff00","icon":"","toExtra":"stays"}}}""");
        var p4 = c4.PreviewRename("Old", "New");
        Check(!p4.StyleKept, "standard merge is not StyleKept");
        c4.RenameTag("Old", "New", Noon);
        Check(c4.Catalog["tagStyles"]!["Old"] == null, "merged source style removed");
        var target = c4.Catalog["tagStyles"]!["New"]!.AsObject();
        Equal("#00ff00", (string?)target["color"], "target color wins");
        Equal("#222222", (string?)target["borderColor"], "missing borderColor copied from source");
        Equal("★", (string?)target["icon"], "empty target icon completed from source");
        Equal("kept", (string?)target["fromExtra"], "unknown source member preserved");
        Equal("stays", (string?)target["toExtra"], "unknown target member preserved");
    }

    private static void BulkProblemsReviewFixes()
    {
        // Two records hit different invalid fields under OnlyEmpty -> both distinct problems reported
        var cat = FromJson("""{"postcards":[{"id":"1","city":"Praha","year":""},{"id":"2","city":"","year":"1920"}]}""");
        string bad = "\uD800"; // lone high surrogate
        var plan = BulkPlan.Create(cat.Items, new BulkEdit { City = bad, Year = bad, OnlyEmpty = true });
        Equal(2, plan.Problems.Count, "distinct problems across records must both be reported");
        Check(plan.Problems.Any(p => p.Path == "year") && plan.Problems.Any(p => p.Path == "city"), "both year and city problems present");
        Refused("bulkValue", () => cat.Apply(plan, Noon));

        // 50 records with identical problem -> deduplicated to 1 problem (bounded)
        var manyJson = "{\"postcards\":[" + string.Join(',', Enumerable.Range(1, 50).Select(i => $"{{\"id\":\"P{i}\"}}")) + "]}";
        var many = FromJson(manyJson);
        var dupPlan = BulkPlan.Create(many.Items, new BulkEdit { City = bad });
        Equal(1, dupPlan.Problems.Count, "identical problems across 50 records must be deduplicated");
        Refused("bulkValue", () => many.Apply(dupPlan, Noon));
    }
}
