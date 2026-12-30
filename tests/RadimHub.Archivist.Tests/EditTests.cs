using System.Text.Encodings.Web;
using System.Text.Json.Nodes;
using RadimHub.Archivist;

/// <summary>AR-05A-03 to 05: the draft of one record, new IDs, deletion and the settings of this computer.</summary>
internal static partial class Program
{
    private static (string, Action)[] EditTests =>
    [
        ("Draft: in all five types one changed field is the only difference after the save and a restart", DraftOneField),
        ("Draft: a value put back is no change; null, missing, empty and a number stay what they are", DraftRestores),
        ("Draft: changing the type there and back keeps hidden details, post and parts; an unknown type stays", DraftTypes),
        ("Draft: unknown and unusual values survive and cannot be overwritten by the form", DraftUnusual),
        ("Draft: yes, no and unknown; only edited values are checked, historical dates are free", DraftValues),
        ("Draft: tags are added without repetition, removed one by one or written as text; the others are not rewritten", DraftTags),
        ("New record: the defaults of 1.7.0, all types, the ID and the times are given by the save only", NewRecords),
        ("New record: the ID never repeats an active, quarantined, original, linked, pictured or deleted one", NewIds),
        ("Delete: confirmed links and covers go, the others keep their place; undecided links and evidence stay", DeleteLinks),
        ("Delete: a record with an assigned ID, conflicts about IDs, an unknown record, failures and a restart", DeleteConflicts),
        ("Settings: gallery, last catalogue and media folder per catalogue; damaged settings are the defaults", LocalNotes),
        ("Settings: a media folder is only looked at; missing, linked, network and relative ones are refused", MediaFolders)
    ];

    private static readonly DateTimeOffset Noon = new(2026, 12, 19, 12, 0, 0, TimeSpan.Zero);
    private const string NoonText = "2026-12-19T12:00:00.000Z";
    private static CatalogItem Item(NativeCatalog catalog, string id) => catalog.Items.Single(i => i.Id == id);
    private static RecordDraft DraftOf(string json) => RecordDraft.Edit(new(StrictJson.Parse(Utf8(json)).AsObject()));
    private static string Sorted(IEnumerable<string> parts) => string.Join(' ', parts.Order(StringComparer.Ordinal));
    private static string Changes(JsonNode before, JsonNode after) => Sorted(StrictJson.Differences(before, after).Select(d => $"{d.Kind}:{d.Pointer}"));
    private static string Plain(JsonNode? value) => value?.ToJsonString(new() { Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping }) ?? "null";
    private static JsonNode OnDisk(string name = "Katalog") => StrictJson.Parse(File.ReadAllBytes(StorePath("catalog.json", name)), NativeCatalog.MaxDepth);
    private static string EvidenceFiles(string name = "Katalog") => StrictJson.Sha256(File.ReadAllBytes(StorePath("source.json", name))) + StrictJson.Sha256(File.ReadAllBytes(StorePath("import-report.json", name)));

    private static void DraftOneField()
    {
        var open = StoreImport(fixture: "typical.json");
        string evidence = EvidenceFiles();
        foreach (var (id, path, text) in new[]
        {
            ("P000001", "title", "Nový název – 📷"), ("P000002", "documentDetails.messageText", "první\r\ndruhý"), ("P000003", "documentDetails.technique", "albuminový tisk"),
            ("P000004", "documentDetails.amountText", "1.300,-"), ("P000005", "documentDetails.sender", "C"), ("P000007", "notes", "x")
        })
        {
            var before = OnDisk();
            var draft = RecordDraft.Edit(Item(open.Catalog, id));
            draft.SetText(path, text);
            Check(draft.IsDirty && draft.Problems().Count == 0 && StrictJson.Identical(before, open.Catalog.Root), "the open record changed before the save");
            open = Store().Commit(open, c => c.Edit(draft, Noon));
            string pointer = $"/catalog/postcards/{open.Catalog.Items.ToList().FindIndex(i => i.Id == id)}/";
            Equal(Sorted(["Changed:" + pointer + path.Replace('.', '/'), "Changed:" + pointer + "updatedAt"]), Changes(before, OnDisk()), id);
            Equal(NoonText, Item(Store().Open("Katalog").Catalog, id).Text("updatedAt"), "time of the change");
        }
        Equal("první\ndruhý", (string?)Item(open.Catalog, "P000002").Details!["messageText"], "one kind of line breaks");
        Check(evidence == EvidenceFiles() && open.Origin == CatalogOrigin.Edited, "evidence");
        // 1.7.0 copies the city and the country into the place. Such copies follow the change, an independent value does not.
        var city = RecordDraft.Edit(Item(open.Catalog, "P000001"));
        city.SetText("city", "Nové"); city.SetText("country", "");
        open = Store().Commit(open, c => c.Edit(city, Noon));
        Equal("""{"label":"Náměstí","countryCode":null,"region":null,"city":"Nové","latitude":50.1234567,"longitude":14.7654321,"accuracy":null}""", Plain(Item(open.Catalog, "P000001").Raw["location"]), "place");
        var other = NativeCatalog.CreateEmpty();
        other.Records.Add(StrictJson.Parse(Utf8("""{"id":"a","city":"Brno","location":{"city":"Praha"}}""")));
        city = RecordDraft.Edit(other.Items.Single()); city.SetText("city", "Ostrava");
        other.Edit(city, Noon);
        Equal("Praha", (string?)other.Items.Single().Raw["location"]!["city"], "an independent value of the place");
    }

    private static void DraftRestores()
    {
        const string json = """{"id":"a","title":"A\r\nB","year":1912,"notes":null,"city":"","isPosted":null,"hasStamp":"true","sentDate":"1912","location":{"latitude":50.10}}""";
        var catalog = NativeCatalog.CreateEmpty(); catalog.Records.Add(StrictJson.Parse(Utf8(json)));
        var draft = RecordDraft.Edit(catalog.Items.Single());
        foreach (string path in (string[])["title", "year", "notes", "city", "country", "sentDate", "documentDetails.sender", "location.label"])
        {
            string shown = draft.Text(path);
            draft.SetText(path, shown); Check(!draft.IsDirty, path + ": showing is a change");
            draft.SetText(path, "jiné"); Check(draft.IsDirty && draft.Text(path) == "jiné", path);
            draft.SetText(path, shown); Check(!draft.IsDirty, path + ": not restored");
        }
        Equal("1912", draft.Text("year"), "a number is shown as written");
        foreach (string path in (string[])["isPosted", "isFilled"]) { draft.SetFlag(path, true); Check(draft.IsDirty, path); draft.SetFlag(path, null); Check(!draft.IsDirty, path + ": null or missing again"); }
        Equal(json, Plain(catalog.Records[0]).Replace("\\u002B", "+", StringComparison.Ordinal), "the source of the draft changed");
        draft.SetFlag("hasStamp", false); draft.SetText("sentDate", "");
        catalog.Edit(draft, Noon);
        Equal("""{"id":"a","title":"A\r\nB","year":1912,"notes":null,"city":"","isPosted":null,"hasStamp":false,"sentDate":null,"location":{"latitude":50.10},"updatedAt":"2026-12-19T12:00:00.000Z"}""", Plain(catalog.Records[0]), "order, number and absent fields");
    }

    private static void DraftTypes()
    {
        var open = StoreImport(fixture: "typical.json");
        foreach (var item in open.Catalog.Items)
        {
            string stored = item.DocumentType;
            var draft = RecordDraft.Edit(item);
            foreach (string type in RecordSchema.Types.Append(stored)) draft.SetType(type);
            Check(!draft.IsDirty && draft.Type == stored, item.Id + ": there and back");
        }
        var before = OnDisk();
        var first = before["catalog"]!["postcards"]![1]!;
        foreach (string type in RecordSchema.Types)
        {
            var draft = RecordDraft.Edit(Item(open.Catalog, "P000002"));
            draft.SetType(type);
            open = Store().Commit(open, c => c.Edit(draft, Noon));
            var now = Item(open.Catalog, "P000002").Raw;
            Check((string?)now["documentType"] == type && StrictJson.Identical(now["documentDetails"], first["documentDetails"]) && StrictJson.Identical(now["components"], first["components"]), type + ": hidden data were lost");
        }
        var back = RecordDraft.Edit(Item(open.Catalog, "P000002")); back.SetType("letter");
        Store().Commit(open, c => c.Edit(back, Noon));
        Equal("Changed:/catalog/postcards/1/updatedAt", Changes(before, OnDisk()), "after five other types");
        // An unknown type has the common fields only, stays unknown and comes back when it is chosen again.
        var strange = RecordDraft.Edit(Item(ImportedFixture("edge-cases.json"), "P000011"));
        Check(strange.Type == "blueprint" && RecordSchema.For("blueprint").All(f => f.Group is "basic" or "wishlist"), "unknown type");
        strange.SetText("title", "x"); strange.SetType("letter"); strange.SetType("blueprint");
        Equal("title", string.Join(' ', strange.Changed), "the unknown type was replaced");
        // Heritage 1.2.0 added the ISO-2 country field to each classic document type. Heritage 1.6.0 added the German name and the description of the place where a place has a name.
        Equal("19 21 24 21 22", string.Join(' ', ((string[])["postcard", "correspondenceCard", "letter", "photograph", "invoice"]).Select(t => RecordSchema.For(t).Count)), "fields of the types");
    }

    private static void DraftUnusual()
    {
        var catalog = ImportedFixture("edge-cases.json");
        int edited = 0;
        foreach (var item in catalog.Items.ToArray())
        {
            var before = item.Raw.DeepClone().AsObject();
            var draft = RecordDraft.Edit(item);
            if (!draft.CanEdit("title")) continue;
            draft.SetText("title", "změna " + item.Id);
            catalog.Edit(draft, Noon);
            Equal("/title /updatedAt", Sorted(StrictJson.Differences(before, item.Raw).Select(d => d.Pointer)), item.Id);
            Check(item.Raw.Select(p => p.Key).Take(before.Count).SequenceEqual(before.Select(p => p.Key)), item.Id + ": the order of fields");
            edited++;
        }
        Check(edited >= 17, "too few records were tried");
        var odd = DraftOf("""{"id":"a","title":{"cs":"x"},"documentDetails":"text","location":[1],"notes":["a"]}""");
        foreach (string path in (string[])["title", "notes", "documentDetails.sender", "location.label"])
        {
            Check(!odd.CanEdit(path), path);
            Check(CaughtAny(() => odd.SetText(path, "přepis")) is InvalidOperationException && !odd.IsDirty, path + " was overwritten");
        }
        Equal("""{"cs":"x"}""", odd.Text("title"), "shown as it is"); Check(odd.CanEdit("city") && odd.CanEdit("documentType"), "the others");
    }

    private static void DraftValues()
    {
        var draft = RecordDraft.New();
        foreach (bool? value in (bool?[])[true, false, null]) { draft.SetFlag("isPosted", value); Equal(value, draft.Flag("isPosted"), "posted"); }
        foreach (string date in (string[])["1912", "léto 1912", "1912-07-04", "?.7.1912"]) { draft.SetText("sentDate", date); draft.SetText("documentDetails.sentDate", date); Equal(0, draft.Problems().Count, date); }
        foreach (string pages in (string[])["0", "-1", "tři", "1,5", "99999999999"]) { draft.SetText("documentDetails.pageCount", pages); Equal("documentDetails.pageCount", draft.Problems().Single().Path, pages); }
        draft.SetText("documentDetails.pageCount", "12"); Equal(0, draft.Problems().Count, "pages");
        foreach (string broken in (string[])["\uD83D", "a\uDE00b", "\uDE00\uD83D"]) { draft.SetText("title", broken); Equal("title", draft.Problems().Single().Path, "half of a character"); }
        draft.SetText("title", new string('x', 100_001)); Equal(1, draft.Problems().Count, "too long");
        draft.SetText("title", "📷 ok"); Equal(0, draft.Problems().Count, "a whole pair");
        // An old invalid value that nobody touched does not stop the save of another field.
        var old = DraftOf("""{"id":"a","documentDetails":{"pageCount":"mnoho"}}""");
        old.SetText("title", "x"); Equal(0, old.Problems().Count, "an old value");
    }

    private static void DraftTags()
    {
        const string json = """{"id":"a","tags":["Ulice","ulice"," ulice ","a,b"]}""";
        var draft = DraftOf(json);
        Equal("Ulice|ulice| ulice |a,b", string.Join('|', draft.Tags), "as stored"); Check(!draft.TagsFitText, "a tag with a comma does not fit a text");
        draft.AddTags("ULICE"); Check(!draft.IsDirty, "already there in another case");
        draft.AddTags("  nový   štítek ; Most,most"); Equal("Ulice|ulice| ulice |a,b|nový štítek|Most", string.Join('|', draft.Tags), "added");
        draft.RemoveTag(5); draft.RemoveTag(4); Check(!draft.IsDirty, "removed again");
        draft.RemoveTag(1); Equal("Ulice| ulice |a,b", string.Join('|', draft.Tags), "one of the repetitions");
        var text = DraftOf("""{"id":"a","tags":["B","a","A"]}""");
        Check(text.TagsFitText, "fits");
        text.SetTagsText("B, a, A"); Check(!text.IsDirty, "the same text");
        text.SetTagsText("A, c, C, b"); Equal("A|c|b", string.Join('|', text.Tags), "new repetitions are not added");
        // Something that is no text stays in its place; an old text of tags becomes a list only when it is edited.
        var mixed = DraftOf("""{"id":"a","tags":["x",5,"y"]}""");
        Check(!mixed.TagsFitText, "a number would be lost in a text");
        mixed.RemoveTag(1); mixed.AddTags("z"); Equal("""["x",5,"z"]""", Plain(mixed.Value("tags")), "mixed");
        var old = DraftOf("""{"id":"a","tags":"náměstí, kostel"}""");
        Equal("náměstí|kostel", string.Join('|', old.Tags), "old text"); Check(!old.IsDirty && old.TagsStored == TagsShape.OldText && !old.TagsFitText, "old text");
        foreach (var edit in (Action[])[() => old.AddTags("most"), () => old.RemoveTag(0), () => old.SetTagsText("náměstí")]) Check(CaughtAny(edit) is InvalidOperationException && !old.IsDirty, "an old text changed without the decision");
        old.ConvertTags(); Equal("""["náměstí","kostel"]""", Plain(old.Value("tags")), "converted"); Check(old.IsDirty, "the conversion is a change"); old.AddTags("most"); Equal("""["náměstí","kostel","most"]""", Plain(old.Value("tags")), "list");
        // What is no list and no text cannot be edited, and an edit of another field leaves it as it is.
        foreach (string unusual in (string[])["5", "true", """{"a":["x"],"b":null}""", "\"a; b,, c \"", """["x",null,7,{"n":1.50}," x ","x"]"""])
        {
            var item = new CatalogItem(JsonNode.Parse($$"""{"id":"a","tags":{{unusual}},"notes":"" }""")!.AsObject());
            var edited = RecordDraft.Edit(item);
            if (edited.TagsStored != TagsShape.List) { Check(CaughtAny(() => edited.AddTags("z")) is InvalidOperationException, unusual); if (edited.TagsStored == TagsShape.Unusual) edited.ConvertTags(); }
            edited.SetText("notes", "x"); edited.Apply(item.Raw, DateTimeOffset.UnixEpoch);
            Equal(Plain(JsonNode.Parse(unusual)), Plain(item.Raw["tags"]), "kept");
        }
        var nothing = DraftOf("""{"id":"a","tags":""}"""); nothing.AddTags("x"); nothing.RemoveTag(0); Check(!nothing.IsDirty && nothing.TagsStored == TagsShape.List, "an empty text");
        var empty = DraftOf("""{"id":"a"}"""); empty.AddTags("x"); empty.RemoveTag(0); Check(!empty.IsDirty, "still without tags");
        string[] known = ["náměstí", "kostel", "Námořní"];
        Equal("náměstí|Námořní", string.Join('|', empty.SuggestTags("NAM", known)), "suggestions");
        empty.AddTags("Náměstí"); Equal("Námořní", string.Join('|', empty.SuggestTags("nam", known)), "without the own ones"); Equal(0, empty.SuggestTags(" ", known).Count, "nothing typed");
        Equal(10, empty.SuggestTags("s", Enumerable.Range(0, 30).Select(i => "s" + i)).Count, "ten at most");
    }

    private static void NewRecords()
    {
        var open = Store().CreateEmpty("Katalog");
        string before = Snapshot(At("modul"));
        var cancelled = RecordDraft.New(); cancelled.SetText("title", "nic");
        Check(cancelled is { IsNew: true, Id: null, IsDirty: true } && before == Snapshot(At("modul")) && open.Catalog.NextId() == "P000001", "a draft wrote something");
        Check(!RecordDraft.New().IsDirty, "an empty draft is no change");
        var reference = StrictJson.Parse(Fixture("typical.json"))["postcards"]!.AsArray();
        string[] fields = [.. LegacyContract.Record.Keys.Except(["label", "hasFrontImage", "hasBackImage"]).Order(StringComparer.Ordinal)];
        foreach (string type in RecordSchema.Types)
        {
            var draft = RecordDraft.New();
            draft.SetType(type); draft.SetText("title", type); draft.SetText("city", "Brno"); draft.SetFlag("isPosted", false);
            string id = "";
            open = Store().Commit(open, c => id = c.Add(draft, Noon));
            var record = Item(Store().Open("Katalog").Catalog, id);
            Check(record.DocumentType == type && record.Text("createdAt") == NoonText && record.Text("updatedAt") == NoonText && (bool?)record.Raw["isPosted"] == false, type);
            Equal("Brno", (string?)record.Raw["location"]!["city"], "place");
            // Exactly the fields of 1.7.0 with the right kinds, and its own labels of the parts.
            Equal(Sorted(fields), Sorted(record.Raw.Select(p => p.Key)), "fields of " + type);
            foreach (var (name, value) in record.Raw) Check(LegacyContract.Matches(LegacyContract.Record[name], value), $"{name} = {Plain(value)}");
            static string Labels(JsonNode? part) => $"{part!["label"]}: " + string.Join(", ", part["pages"]!.AsArray().Take(2).Select(p => $"{p!["pageLabel"]}/{p["pageOrder"]}/{p["imageSlot"]}"));
            if (reference.FirstOrDefault(r => (string?)r!["documentType"] == type && r["components"] is JsonArray { Count: > 0 }) is { } known) Equal(Labels(known["components"]![0]), Labels(record.Raw["components"]![0]), "parts of " + type);
        }
        // Heritage 1.4.0 expanded RecordSchema.Types to 9 document types (5 classic + 4 multi-page types).
        Equal("P000001 P000002 P000003 P000004 P000005 P000006 P000007 P000008 P000009", string.Join(' ', open.Catalog.Items.Select(i => i.Id)), "IDs");
        Equal(RecordSchema.Types.Count, new CatalogSearch(open.Catalog).Entries.Count(e => e.Images == ImageEvidence.Undeclared), "no image is claimed");
        // A failed save uses no ID up: the next one is the same.
        var once = RecordDraft.New(); once.SetText("title", "x");
        Check(CaughtAny(() => Store(new(Step: (step, _) => { if (step == "save") throw new IOException("simulated"); })).Commit(open, c => c.Add(once, Noon))) is not null, "the failure was not reported");
        Equal(("P000010", RecordSchema.Types.Count), (Store().Open("Katalog").Catalog.NextId(), open.Catalog.Records.Count), "the ID was used up");
    }

    private static void NewIds()
    {
        static string Next(string json) => FromJson(json).NextId();
        Equal("P000001", NativeCatalog.CreateEmpty().NextId(), "first");
        Equal("P000002", Next("""{"postcards":[{"id":"P000001"},{"id":"P000012"}]}"""), "Heritage 1.2.1 fills lowest free gap");
        Equal("P000001", Next("""{"postcards":[{"id":"PC-12"},{"id":"X5"}]}"""), "another series"); Equal("P000001", Next("""{"postcards":[{"id":"P7"}]}"""), "lowest free before short number");
        Equal("P000003", Next("""{"postcards":[{"id":"P000001"},"P000002"]}"""), "a text in the quarantine is reserved");
        // Heritage 1.2.1 gap-reuse contract: reassigned duplicate original IDs in identities are reusable when no active record/link/file holds them.
        Equal("P000002", Next("""{"postcards":[{"id":"P000001"},{"id":"P000002"},{"id":"P000002"}]}"""), "reassigned duplicate original ID leaves reusable gap in 1.2.1");
        Equal("P000003", Next("""{"postcards":[{"id":"P000001"}],"collections":[{"id":"c","postcardIds":["P000002"]}]}"""), "a dangling link is reserved");
        Equal("P000003", Next("""{"postcards":[{"id":"P000001"}],"collections":[{"id":"c","coverPostcardId":"p000002 ","postcardIds":[]}]}"""), "a similar cover link is reserved");
        Equal("P000003", Next("""{"postcards":[{"id":"P000001","imageFrontKey":"P000002_front"}]}"""), "an image key of another record is reserved");
        Equal("P000001", Next("""{"postcards":[{"id":"P99999999999999"}]}"""), "a number out of the series");
        Equal("P000003", Next("""{"postcards":[{"id":"P000001"}],"collections":["P000002"]}"""), "a set aside collection is reserved");
        var catalog = FromJson("""{"postcards":[{"id":"P000001"},{"id":"P000002"}]}""");
        catalog.Delete("P000002", Noon);
        Equal("P000002 P000002", catalog.NextId() + " " + NativeCatalog.Load(catalog.ToBytes()).NextId(), "deleted gap is reused, also after a restart");
        // Two windows: the second one is refused and gets another number after it opened the catalogue again.
        var first = Store().CreateEmpty("Katalog"); var second = Store().Open("Katalog");
        Store().Commit(first, c => c.Add(RecordDraft.New(), Noon));
        Refused("changedOutside", () => Store().Commit(second, c => c.Add(RecordDraft.New(), Noon)));
        var both = Store().Commit(Store().Open("Katalog"), c => c.Add(RecordDraft.New(), Noon));
        Equal("P000001 P000002", string.Join(' ', both.Catalog.Items.Select(i => i.Id)), "both");
    }

    private static string ImpactText(DeletionImpact impact) => $"{string.Join(',', impact.Collections)}|{string.Join(',', impact.Covers)}|{impact.Undecided}";

    private static void DeleteLinks()
    {
        var open = StoreImport(fixture: "typical.json");
        string evidence = EvidenceFiles();
        var before = OnDisk();
        Equal("Vzorov|Vzorov|0", ImpactText(open.Catalog.Impact("P000007")), "impact"); Equal("Vzorov||0", ImpactText(open.Catalog.Impact("P000001")), "impact without a cover"); Equal("||0", ImpactText(open.Catalog.Impact("P000002")), "no impact");
        // Failures first: nothing changes, neither on the disk nor in the open catalogue.
        Refused("noSpace", () => Store(new(FreeSpace: _ => 1000)).Commit(open, c => c.Delete("P000007", Noon)));
        using (var cancel = new CancellationTokenSource()) Cancelled(() => Store(new(Step: (step, _) => { if (step == "save") cancel.Cancel(); })).Commit(open, c => c.Delete("P000007", Noon), cancel.Token));
        Check(StrictJson.Identical(before, OnDisk()) && StrictJson.Identical(before, open.Catalog.Root), "a failed deletion");
        open = Store().Commit(open, c => c.Delete("P000007", Noon));
        // What is expected is built by hand and compared as a whole.
        var expected = before.DeepClone();
        expected["catalog"]!["postcards"]!.AsArray().RemoveAt(5);
        var collection = expected["catalog"]!["collections"]![0]!;
        collection["postcardIds"] = new JsonArray("P000001"); collection["coverPostcardId"] = null; collection["updatedAt"] = Noon.ToUnixTimeMilliseconds();
        expected["removed"] = StrictJson.Parse(Utf8("""[{"id":"P000007","removedAt":"2026-12-19T12:00:00.000Z","collections":["col_00000000-0000-4000-8000-000000000001"],"covers":["col_00000000-0000-4000-8000-000000000001"],"conflicts":[]}]"""));
        Equal("", Changes(expected, OnDisk()), "differences");
        Check(evidence == EvidenceFiles() && Store().Open("Katalog").Origin == CatalogOrigin.Edited && CatalogFolder.Verify(open.Place).Origin == CatalogOrigin.Edited, "evidence");
        Refused("recordMissing", () => Store().Commit(open, c => c.Delete("P000007", Noon)));

        // Links of another record and the addresses of open conflicts in the same list.
        var catalog = FromJson("""{"postcards":[{"id":"A"},{"id":"B"},{"id":"B "},{"id":"C"}],"collections":[{"id":"c","postcardIds":["A","B","C","A","B","X"],"coverPostcardId":"B","updatedAt":"text"}]}""");
        string State() => string.Join(' ', catalog.Conflicts.Select(c => $"{c!["field"]}:{c["value"]}:{c["occurrence"]}/{c["repetitions"]}"));
        string state = State();
        catalog.Delete("A", Noon);
        Equal("""["B","C","B","X"]""", Plain(catalog.Collections[0]!["postcardIds"]), "A in both places"); Equal("text", (string?)catalog.Collections[0]!["updatedAt"], "an unusual time stays"); Equal(state, State(), "addresses");
        catalog.Delete("B", Noon);
        Equal("""["B","C","B","X"] "B" """.Trim(), Plain(catalog.Collections[0]!["postcardIds"]) + " " + Plain(catalog.Collections[0]!["coverPostcardId"]), "undecided links and the cover stay");
        var link = catalog.Conflicts.OfType<JsonObject>().First(c => (string?)c["field"] == "postcardIds" && (string?)c["value"] == "B" && (int?)c["occurrence"] == 1);
        Equal("""["B"]""", Plain(link["removedCandidates"]), "the conflict knows");
        Check(CaughtAny(() => catalog.ResolveLink((string)link["id"]!, "B")) is not null, "a deleted record was chosen");
        catalog.ResolveLink((string)link["id"]!, "B ");
        Equal("""["B","C","B ","X"]""", Plain(catalog.Collections[0]!["postcardIds"]), "the other candidate can still be chosen");
    }

    private static void DeleteConflicts()
    {
        var open = StoreImport();
        string evidence = EvidenceFiles();
        // Both records of one pair of equal IDs: the kept one and the one that got another ID.
        var twin = open.Catalog.Conflicts.OfType<JsonObject>().First(c => c["field"] == null && (string?)c["section"] == "postcards" && c["candidates"]!.AsArray().Count == 2);
        string gone = (string)twin["candidates"]![1]!, twinId = (string)twin["id"]!;
        int undecided = open.Catalog.Impact(gone).Undecided;
        Check(undecided > 0, "the fixture must hold a conflict");
        string identities = Plain(open.Catalog.Identities), aside = Plain(open.Catalog.SetAside);
        open = Store().Commit(open, c => c.Delete(gone, Noon));
        open = Store().Open("Katalog");
        Check(identities == Plain(open.Catalog.Identities) && aside == Plain(open.Catalog.SetAside) && evidence == EvidenceFiles(), "the origin of the ID");
        twin = open.Catalog.Conflicts.OfType<JsonObject>().Single(c => (string?)c["id"] == twinId);
        Equal(("closed", $"[\"{gone}\"]"), ((string?)twin["state"], Plain(twin["removedCandidates"])), "one of two is left");
        Equal(undecided, open.Catalog.Root["removed"]![0]!["conflicts"]!.AsArray().Count, "noted conflicts");
        // Everything, one by one: still a valid catalogue, and nothing is forgotten.
        int total = open.Catalog.Records.Count + 1, collections = open.Catalog.Collections.Count;
        foreach (string id in open.Catalog.Items.Select(i => i.Id).ToArray()) open = Store().Commit(open, c => c.Delete(id, Noon));
        open = Store().Open("Katalog");
        Equal((0, total, collections), (open.Catalog.Records.Count, open.Catalog.Root["removed"]!.AsArray().Count, open.Catalog.Collections.Count), "all deleted"); Check(evidence == EvidenceFiles(), "evidence");
        foreach (string damaged in (string[])["5", "[5]", """[{"id":null}]"""])
        {
            var copy = open.Catalog.Root.DeepClone(); copy["removed"] = StrictJson.Parse(Utf8(damaged));
            Refused("invalidNative", () => NativeCatalog.Load(StrictJson.Write(copy)));
        }
    }

    private static void LocalNotes()
    {
        var store = Store();
        Equal(GalleryPreferences.Default, store.Gallery, "defaults"); Equal(null, store.MediaFolder("A"), "no folder"); Check(!Directory.Exists(At("modul")), "reading wrote something");
        string photos = At("foto", "žluťoučký kůň 📷"), others = At("jine"); Directory.CreateDirectory(photos); Directory.CreateDirectory(others);
        store.CreateEmpty("B"); store.CreateEmpty("A");
        store.Gallery = new(120, CatalogSort.CityDown, true, CardLook.Slips);
        store.SetMediaFolder("A", photos); store.SetMediaFolder("B", others);
        var again = Store();
        Equal(new GalleryPreferences(120, CatalogSort.CityDown, true, CardLook.Slips), again.Gallery, "gallery"); Equal("A", again.Last, "last");
        Equal($"{photos}|{others}|", $"{again.MediaFolder("A")}|{again.MediaFolder("B")}|{again.MediaFolder("C")}", "folders");
        again.SetMediaFolder("B", null); Equal(null, Store().MediaFolder("B"), "forgotten"); Equal(photos, Store().MediaFolder("A"), "the other one");
        Equal("catalog.json", Files("A"), "the catalogue knows nothing about it"); Check(!File.ReadAllText(StorePath("catalog.json", "A")).Contains("foto", StringComparison.Ordinal), "the path is in the catalogue");
        // The note of this computer knows the catalogue by its identity; the look of the gallery travels with the catalogues.
        string path = At("modul", "workspace.json"), look = Managed("catalogs", "preferences.json");
        Check(File.ReadAllText(path).Contains(store.Open("A").Id, StringComparison.Ordinal) && !File.ReadAllText(path).Contains("gallery", StringComparison.Ordinal) && !Directory.GetFiles(Managed("catalogs")).Any(f => File.ReadAllText(f).Contains("foto", StringComparison.Ordinal)), "local and portable settings are apart");
        Refused("settingsFailed", () => store.SetMediaFolder("C", others));
        File.WriteAllText(path, """{"catalog":"A","budoucnost":{"a":1},"mediaFolders":5}""");
        File.WriteAllText(look, """{"budoucnost":{"a":1},"gallery":{"cardPercent":9999,"sort":"Nesmysl","list":"ano","look":"7"}}""");
        Equal(new GalleryPreferences(140, CatalogSort.Id, false), Store().Gallery, "values out of range"); Equal(null, Store().MediaFolder("A"), "wrong shape");
        Store().Gallery = GalleryPreferences.Default;
        store.SetMediaFolder("A", photos);
        Check(File.ReadAllText(path).Contains("budoucnost", StringComparison.Ordinal) && File.ReadAllText(look).Contains("budoucnost", StringComparison.Ordinal) && Store().Last == "A", "unknown settings survive");
        File.WriteAllText(path, "{"); File.WriteAllText(look, "{"); Equal(GalleryPreferences.Default, Store().Gallery, "damaged"); Store().Open("A"); Equal("A", Store().Last, "written again");
        // While a restore blocks the profile, the look is only not remembered; a chosen folder is refused aloud.
        Store(gate: () => throw new IOException("restore")).Gallery = new(80, CatalogSort.Id, false); Equal(100, Store().Gallery.CardPercent, "blocked");
        Refused("settingsFailed", () => Store(gate: () => throw new IOException("restore")).SetMediaFolder("A", others));
    }

    private static void MediaFolders()
    {
        Save("foto/1912/a.jpg", Utf8("a")); Save("mimo/b.jpg", Utf8("b"));
        Junction(At("foto", "odkaz"), At("mimo")); Junction(At("odkaz"), At("foto"));
        string before = Snapshot(At("foto"));
        var store = Store();
        store.CreateEmpty("A");
        store.SetMediaFolder("A", At("foto"));
        Equal(MediaFolderState.Available, CatalogStore.CheckMediaFolder(store.MediaFolder("A")), "available");
        foreach (var (path, state) in new[]
        {
            (At("neni"), MediaFolderState.Missing), (At("odkaz"), MediaFolderState.Refused), (At("foto", "odkaz"), MediaFolderState.Refused), (At("odkaz", "1912"), MediaFolderState.Refused), (@"\\server.invalid\sdilena", MediaFolderState.Refused),
            ("foto", MediaFolderState.Refused), ("C:foto", MediaFolderState.Refused), (@"\\?\" + At("foto"), MediaFolderState.Refused), ("", MediaFolderState.NotSet)
        })
        {
            var watch = System.Diagnostics.Stopwatch.StartNew();
            Equal(state, CatalogStore.CheckMediaFolder(path), path);
            Check(watch.ElapsedMilliseconds < 2000, path + " was waited for");
            if (path.Length > 0) Refused("mediaFolder", () => store.SetMediaFolder("A", path));
        }
        Check(CatalogStore.CheckMediaFolder(At("foto", "1912", "a.jpg")) is not MediaFolderState.Available, "a file is no folder");
        Equal(At("foto"), Store().MediaFolder("A"), "a refusal changed the setting");
        // The folder disappears for a while: the setting stays and works again later.
        Directory.Move(At("foto"), At("odpojeno")); Equal(MediaFolderState.Missing, CatalogStore.CheckMediaFolder(Store().MediaFolder("A")), "disconnected");
        Directory.Move(At("odpojeno"), At("foto")); Equal(MediaFolderState.Available, CatalogStore.CheckMediaFolder(Store().MediaFolder("A")), "connected again");
        Equal(before, Snapshot(At("foto")), "the folder was written to");
        char free = Enumerable.Range('D', 23).Select(c => (char)c).FirstOrDefault(c => new DriveInfo(c.ToString()).DriveType == DriveType.NoRootDirectory);
        if (free != default) Equal(MediaFolderState.Missing, CatalogStore.CheckMediaFolder($@"{free}:\foto"), "a drive that is not connected");
    }
}
