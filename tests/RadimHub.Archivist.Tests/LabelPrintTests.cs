using System.Text.Json.Nodes;
using RadimHub.Archivist;

internal static partial class Program
{
    private static readonly (string Name, Action Run)[] LabelPrintTests =
    [
        ("AR-06C: settings of 1.7.0 are read with its defaults; unusable stored values are named", PrintSettingsRead),
        ("AR-06C: saving settings writes only what changed, keeps unknown members and survives a restart", PrintSettingsWritten),
        ("AR-06C: a sheet outside of A4 and a label without room for its text are refused with a reason", PrintSettingsRefused),
        ("AR-06C: mm and device points, also for printers with different resolution", PrintUnitsConvert),
        ("AR-06C: grid, gaps, offsets, paging and cut marks agree with 1.7.0", SheetGeometry),
        ("AR-06C: content of a label agrees with the baseline of 1.7.0, long texts and diacritics included", LabelContentTests),
        ("AR-06C: filters by place, tag, state and ID range with every combination, reversed and empty ranges", LabelFilters),
        ("AR-06C: the printed state changes in one commit, only for the asked records, and keeps everything else", PrintedState),
        ("AR-06C: a failed or refused change of the state leaves the catalogue as it was", PrintedStateRefused),
        ("AR-06C: 3 000 records are chosen quickly", LabelChoiceSpeed),
        ("AR-06C: an original is decoded for a print in its resolution and orientation, opaque and without a change of the file", PrintDecoding),
        ("AR06C-RV-03: names for a label are shortened by whole characters, NFC and NFD alike, and the catalogue keeps its text", PrintLettersTests),
    ];

    private static void PrintLettersTests()
    {
        static LabelRecord Of(string city) => new LabelCatalog(NativeCatalog.Load(ImportPlan.Create(System.Text.Encoding.UTF8.GetBytes(new JsonObject { ["postcards"] = new JsonArray(new JsonObject { ["id"] = "P000001", ["city"] = city }) }.ToJsonString())).CatalogBytes)).Records[0];
        foreach (string name in (string[])["Příliš žluťoučký kůň úpěl ďábelské ódy", "Ústí nad Labem", new string('ž', 30), new string('ž', 31), "Großschönau an der Lausitzer Straße", string.Concat(Enumerable.Repeat("𝒜", 40)), string.Concat(Enumerable.Repeat("q\u0323\u0301", 40))])
        {
            string composed = name.Normalize(System.Text.NormalizationForm.FormC), split = name.Normalize(System.Text.NormalizationForm.FormD), place = Of(composed).Place;
            Equal(place, Of(split).Place, "both forms of " + name);
            string[] whole = PrintLetters.Of(composed), kept = PrintLetters.Of(place);
            if (whole.Length <= 30) { Equal(composed, place, "a short name is whole"); continue; }
            Check(kept.Length <= 30 && kept[^1] == "…" && kept.SkipLast(1).SequenceEqual(whole.Take(kept.Length - 1)), $"whole characters only: {place}");
        }
        var open = StoreImport(fixture: "typical.json");
        string before = open.Catalog.Catalog.ToJsonString();
        Check(new LabelCatalog(open.Catalog).Records.All(r => r.Place.Length + r.German.Length >= 0), "read");
        Equal(before, open.Catalog.Catalog.ToJsonString(), "the catalogue is only read");
    }

    private static void Near(double expected, double actual, string message) => Check(Math.Abs(expected - actual) < 1e-6, $"{message}: expected {expected}, got {actual}");
    private static LabelSettings SettingsOf(string json) => LabelSettings.Read(JsonNode.Parse(json));
    private static string Labels(IEnumerable<LabelRecord> records) => string.Join(' ', records.Select(r => r.Id));

    private static void PrintSettingsRead()
    {
        Equal(LabelSettings.Default, LabelSettings.Read(null), "no settings");
        Equal(LabelSettings.Default, SettingsOf("{}"), "empty settings");
        Equal(0, LabelSettings.Replaced(null).Count + LabelSettings.Replaced(JsonNode.Parse("{}")).Count, "nothing is replaced");
        Check(LabelSettings.Default is { Width: 50, Height: 25, Columns: 4, Rows: 11, Padding: 3.5, CutMarks: true, DottedGuide: true } && LabelSettings.Default.Problems().Count == 0, "defaults of 1.7.0");

        var typical = ImportedFixture("typical.json");
        var read = new LabelCatalog(typical).Settings;
        Check(read is { Width: 48.5, Height: 25.4, Columns: 4, Rows: 11, GapX: 1, GapY: 0, OffsetX: 2.5, OffsetY: 0, Padding: 3, CutMarks: false, DottedGuide: true }, "typical " + read);
        Equal(new LabelFont(13, 700, 1.15), read.Id, "font of the ID"); Equal(new LabelFont(11, 600, 1.2), read.City, "font of the city"); Equal(new LabelFont(9, 400, 1.2), read.German, "font of the German name");

        // 1.7.0 takes a number written as a text, replaces nonsense by the default and rounds the grid.
        const string odd = """{"labels":{"labelWmm":"48.5","labelHmm":-3,"cols":3.6,"gapXmm":"abc","showCutMarks":"no"},"typography":{"id":{"weight":650},"city":7}}""";
        var settings = SettingsOf(odd);
        Check(settings is { Width: 48.5, Height: 25, Columns: 4, GapX: 0, CutMarks: true } && settings.Id.Weight == 700 && settings.City == LabelSettings.Default.City, "odd " + settings);
        Equal("typography.city labels.labelHmm labels.cols labels.gapXmm labels.showCutMarks typography.id.weight", string.Join(' ', LabelSettings.Replaced(JsonNode.Parse(odd))), "replaced values");
        Equal("printSettings", string.Join(' ', LabelSettings.Replaced(JsonValue.Create("x"))), "settings that are no object");
    }

    private static void PrintSettingsWritten()
    {
        var store = Store();
        var open = StoreImport(fixture: "typical.json");
        string before = open.Catalog.Catalog.ToJsonString();
        Check(StrictJson.Identical(JsonNode.Parse(before), Changed(open.Catalog, c => c.SetPrintSettings(new LabelCatalog(c).Settings))), "the same settings write nothing");

        // Unknown members and the rest of the section stay.
        open = store.Commit(open, c => { c.Catalog["printSettings"]!["future"] = "x"; c.Catalog["printSettings"]!["labels"]!["colour"] = 5; });
        var wanted = new LabelCatalog(open.Catalog).Settings with { Width = 45.25, GapX = 0.5, CutMarks = true, City = new(10.5, 400, 1.3) };
        var expected = open.Catalog.Catalog.DeepClone();
        var labels = expected["printSettings"]!["labels"]!; var city = expected["printSettings"]!["typography"]!["city"]!;
        (labels["labelWmm"], labels["gapXmm"], labels["showCutMarks"], city["sizePt"], city["weight"], city["lineHeight"]) = (45.25, 0.5, true, 10.5, 400, 1.3);
        open = store.Commit(open, c => c.SetPrintSettings(wanted));
        Check(StrictJson.Identical(expected, open.Catalog.Catalog), "only the changed fields are written");

        // After a restart of the module.
        var again = new LabelCatalog(Store().Open("Katalog").Catalog);
        Equal(wanted, again.Settings, "settings after a restart");

        // A catalogue without the section gets only what is not the default.
        var empty = NativeCatalog.CreateEmpty();
        empty.SetPrintSettings(LabelSettings.Default);
        Check(!empty.Catalog.ContainsKey("printSettings"), "defaults are not written");
        empty.SetPrintSettings(LabelSettings.Default with { Rows = 10 });
        Equal("""{"version":1,"labels":{"rows":10}}""", empty.Catalog["printSettings"]!.ToJsonString(), "new section");

        // A stored text with the same meaning stays a text; a replaced value is written when the user saves what is shown.
        var texts = FromJson("""{"postcards":[],"printSettings":{"labels":{"labelWmm":"48.5","cols":"x"}}}""");
        texts.SetPrintSettings(new LabelCatalog(texts).Settings);
        Equal("""{"labels":{"labelWmm":"48.5","cols":4}}""", texts.Catalog["printSettings"]!.ToJsonString(), "texts");

        foreach (string unusual in (string[])["""[1]""", """{"labels":"x"}""", """{"typography":[]}""", """{"typography":{"id":5}}"""])
        {
            var kept = FromJson("""{"postcards":[]}""");
            kept.Catalog["printSettings"] = JsonNode.Parse(unusual);
            Refused("unusualPrint", () => kept.SetPrintSettings(LabelSettings.Default with { Rows = 9 }));
            Check(StrictJson.Identical(JsonNode.Parse(unusual), kept.Catalog["printSettings"]), "an unusual section stays: " + unusual);
        }
    }

    private static JsonNode Changed(NativeCatalog catalog, Action<NativeCatalog> change) { var copy = NativeCatalog.Load(catalog.ToBytes()); change(copy); return copy.Catalog; }
    private static OpenCatalog StorePrintCatalog()
    {
        string source = Save("in/state.json", Utf8(PrintCatalog().Catalog.ToJsonString()));
        var plan = ImportPlan.Create(CatalogFolder.ReadSource(source));
        return Store().Import(source, plan, plan.Id, "Katalog");
    }

    private static void PrintSettingsRefused()
    {
        var fine = LabelSettings.Default;
        string Fields(LabelSettings s) => string.Join(' ', s.Problems().Select(p => p.Field));
        Equal("", Fields(fine with { Width = 52.5 }), "exactly the width of A4");
        Equal("labels.labelWmm", Fields(fine with { Width = 52.6 }), "wider than A4");
        Equal("labels.labelWmm", Fields(fine with { OffsetX = 10.5 }), "pushed out of A4");
        Equal("labels.labelHmm", Fields(fine with { GapY = 2.3 }), "gaps out of A4");
        Equal("", Fields(fine with { GapY = 2.2 }), "exactly the height of A4");
        Equal("labels.labelWmm", Fields(fine with { Width = 0 }), "no width");
        Equal("labels.cols labels.rows", Fields(fine with { Columns = 0, Rows = -1 }), "no grid");
        Equal("labels.gapXmm labels.offsetYmm labels.paddingMm", Fields(fine with { GapX = -1, OffsetY = -.1, Padding = double.NaN }), "negative and not a number");
        Equal("labels.paddingMm labels.labelHmm", Fields(fine with { Padding = 24 }), "no room in the label");
        Equal("labels.labelHmm", Fields(fine with { Height = 12 }), "the ID does not fit");
        Equal("typography.id.sizePt typography.city.weight typography.de.lineHeight", Fields(fine with { Id = new(0, 700, 1), City = new(10, 500, 1), German = new(10, 400, 9) }), "fonts");
        Equal("labels.labelWmm", Fields(fine with { Columns = 100_000 }), "a grid of nonsense is refused before anything is laid out");
        Refused("labelSettings", () => _ = new LabelSheet(fine with { Width = 60 }));
        var catalog = NativeCatalog.CreateEmpty();
        Refused("labelSettings", () => catalog.SetPrintSettings(fine with { Width = 60 }));
        Check(!catalog.Catalog.ContainsKey("printSettings"), "a refused save writes nothing");
    }

    private static void PrintUnitsConvert()
    {
        Near(96, PrintUnits.Pixels(25.4, 96), "an inch at 96 dpi");
        Near(4960.629921, Math.Round(PrintUnits.Pixels(210, 600), 6), "A4 at 600 dpi");
        Near(7015.748031, Math.Round(PrintUnits.Pixels(297, 600), 6), "height of A4 at 600 dpi");
        foreach (double dpi in (double[])[96, 120, 144, 192, 203, 300, 600, 1200]) Near(100, PrintUnits.Millimeters(PrintUnits.Pixels(100, dpi), dpi), $"there and back at {dpi}");
        Near(4.2333333, Math.Round(PrintUnits.FromHundredths(16.6666665), 7), "a margin of a printer");
        Near(210.058, PrintUnits.FromHundredths(827), "the width of A4 as Windows tells it");
        Near(4.9388889, Math.Round(14 * LabelSettings.MmPerPoint, 7), "14 pt");
    }

    private static void SheetGeometry()
    {
        var baseline = Expected("ui-baseline.1.7.0.json")["labels"]!;
        var typical = new LabelCatalog(ImportedFixture("typical.json"));
        var sheet = new LabelSheet(typical.Settings);
        Near(baseline["settings"]!["gridWidthMm"]!.GetValue<double>(), typical.Settings.GridWidth, "width of the grid");
        Near(baseline["settings"]!["gridHeightMm"]!.GetValue<double>(), typical.Settings.GridHeight, "height of the grid");
        Equal(baseline["print"]!["pages"]!.GetValue<int>(), sheet.PageCount(typical.Records.Count), "pages");
        var first = sheet.Cell(0);
        Near(baseline["print"]!["firstLabelAtMm"]![0]!.GetValue<double>(), first.X, "first label"); Near(baseline["print"]!["firstLabelAtMm"]![1]!.GetValue<double>(), first.Y, "first label");
        Near(baseline["print"]!["labelMm"]![0]!.GetValue<double>(), first.Width, "label"); Near(baseline["print"]!["labelMm"]![1]!.GetValue<double>(), first.Height, "label");
        Equal(baseline["print"]!["cropLines"]!.GetValue<int>(), sheet.Marks.Count, "no marks");
        Near(52, sheet.Cell(1).X, "second column"); Near(25.4, sheet.Cell(4).Y, "second row"); Near(2.5, sheet.Cell(4).X, "back to the first column");
        Equal(44, sheet.PerPage, "labels on a page");

        // Paging.
        foreach (var (labels, pages) in new[] { (0, 0), (1, 1), (44, 1), (45, 2), (88, 2), (89, 3), (3000, 69) }) Equal(pages, sheet.PageCount(labels), $"{labels} labels");
        var last = sheet.Cell(43);
        Check(last.Right <= 210 && last.Bottom <= 297, "the last label is on the paper");
        var offset = new LabelSheet(LabelSettings.Default with { Width = 40, Height = 20, Columns = 3, Rows = 2, GapX = 2, GapY = 3, OffsetX = 7, OffsetY = 9 });
        Equal(new RectMm(7 + 2 * 42, 9 + 23, 40, 20), offset.Cell(5), "offset and gaps");
        bool refused = false; try { offset.Cell(6); } catch (ArgumentOutOfRangeException) { refused = true; }
        Check(refused, "no label beyond the page");

        // Marks without gaps: at every crossing of 5 and 12 edges four lines, those beyond the paper are left out.
        var marks = new LabelSheet(LabelSettings.Default).Marks;
        Check(marks.All(m => m.X >= 0 && m.Y >= 0 && m.Right <= 210 && m.Bottom <= 297), "marks on the paper");
        bool Has(double x, double y, double width, double height) => marks.Any(m => Math.Abs(m.X - x) + Math.Abs(m.Y - y) + Math.Abs(m.Width - width) + Math.Abs(m.Height - height) < 1e-6);
        Check(Has(50, 25 + 1.5, .2, 3) && Has(50, 25 - 4.5, .2, 3) && Has(50 + 1.5, 25, 3, .2) && Has(50 - 4.5, 25, 3, .2), "four lines at a crossing");
        Equal(5 * 12 * 4 - 5 - 12, marks.Count, "marks above the first row and left of the first column do not exist");
        // With gaps the marks follow both edges of every label.
        var gaps = new LabelSheet(LabelSettings.Default with { Columns = 2, Rows = 1, GapX = 5, OffsetX = 10, OffsetY = 10 }).Marks;
        Equal("10 60 65 115", string.Join(' ', gaps.Where(m => m.Width < 1).Select(m => m.X).Distinct().Order()), "cuts with gaps");
    }

    private static void LabelContentTests()
    {
        var typical = new LabelCatalog(ImportedFixture("typical.json"));
        var baseline = Expected("ui-baseline.1.7.0.json")["labels"]!["print"]!["labels"]!.AsArray();
        Equal(string.Join('|', baseline.Select(l => string.Join('/', l!.AsArray().Select(t => t!.GetValue<string>())))),
            string.Join('|', typical.Records.Select(r => string.Join('/', new[] { r.Id + r.Year, r.Place, r.German }.Where(t => t.Length > 0)))), "labels of the baseline");

        LabelRecord Of(string fields) => new LabelCatalog(FromJson($$"""{"postcards":[{"id":" P7 ",{{fields}}}]}""")).Records[0];
        Equal("P7", Of("\"title\":\"x\"").Id, "the ID without spaces");
        Check(Of("\"city\":\"\",\"germanName\":\"Zwickau\"") is { Place: "Zwickau", German: "" }, "only a German name");
        Equal("Cvikov", Of("\"location\":{\"city\":\"Cvikov\",\"label\":\"Náměstí\"}").Place, "the city of the location");
        Equal("Náměstí", Of("\"location\":{\"city\":\" \",\"label\":\"Náměstí\"}").Place, "the description of the location");
        foreach (var (year, shown) in new[] { ("1912", "1912"), ("1912?", "1912"), (" 1912-13", "1912"), ("cca 1912", ""), ("0", ""), ("", ""), ("1. 5. 1920", "1"), ("99999999999999999999", "") })
            Equal(shown, Of($"\"year\":\"{year}\"").Year, $"year '{year}'");
        Equal("1931", Of("\"year\":1931").Year, "a number");
        Equal(new string('ž', 30), Of($"\"city\":\"{new string('ž', 30)}\"").Place, "30 letters");
        Equal(new string('ž', 29) + "…", Of($"\"city\":\"{new string('ž', 31)}\"").Place, "31 letters");
        Equal("Příliš žluťoučký kůň", Of("\"city\":\" Příliš\\n žluťoučký\\tkůň \"").Place, "line breaks do not reach the label");
        Check(!Of($"\"city\":\"{new string('a', 28)}😀bcd\"").Place.Any(char.IsSurrogate), "no half of a character");
    }

    private static NativeCatalog PrintCatalog() => FromJson("""
        {"postcards":[
          {"id":"P000010","city":"Česká Lípa","germanName":"Böhmisch Leipa","tags":["Kostel","Léto  2020"],"label":{"status":"printed","printedAt":"2025-11-20T18:45:30.125Z","note":"x"}},
          {"id":"P000002","city":"Cvikov","germanName":"Zwickau","tags":["kostel"]},
          {"id":"P000001","city":"Cvikov","label":{"status":"waiting"}},
          {"id":"PC-3","location":{"label":"Lípa u cesty"},"tags":["Léto 2020"]},
          {"id":"bez čísla","city":"Cvikov"},
          {"id":"P000004","city":"Praha","label":"printed","title":"Cvikov"}
        ],"printSettings":{"version":1}}
        """);

    private static void LabelFilters()
    {
        var all = new LabelCatalog(PrintCatalog());
        string By(LabelFilter filter) => Labels(all.Choose(filter));
        Equal("bez čísla P000001 P000002 PC-3 P000004 P000010", By(new()), "everything in the order of the numbers");
        Equal("bez čísla P000001 P000002", By(new(Place: "CVIKOV")), "a title is no place");
        Equal("PC-3 P000010", By(new(Place: "lipa")), "diacritics and case do not matter");
        Equal("P000010", By(new(Place: " leipa ")), "the German name");
        Equal("P000002 P000010", By(new(Tag: "KOSTEL")), "a tag in any case");
        Equal("PC-3 P000010", By(new(Tag: "léto 2020")), "a tag with other spaces");
        Equal("", By(new(Tag: "Kos")), "a part of a tag is not the tag");
        Equal("P000010", By(new(Status: PrintedFilter.Printed)), "printed");
        Equal("bez čísla P000001 P000002 PC-3 P000004", By(new(Status: PrintedFilter.Unprinted)), "an unusual or another state is not printed");
        Equal("P000002 PC-3 P000004", By(new(From: "P000002", To: "4")), "a range with any writing of the ID");
        Equal("P000002 PC-3 P000004", By(new(From: "4", To: "2")), "reversed");
        Equal("P000004 P000010", By(new(From: "4")), "only from"); Equal("P000001 P000002", By(new(To: "2")), "only to; an ID without a number is not in a range");
        Equal("", By(new(From: "100")), "beyond the end"); Equal("", By(new(From: "abc")), "a bound without a number chooses nothing");
        Check(new LabelFilter(From: "9", To: "2").Range() is { From: 2, To: 9, Swapped: true, FromInvalid: false } && new LabelFilter(To: "x").Range() is { ToInvalid: true, FromInvalid: false, Swapped: false }, "what the user is told");
        Equal("P000002", By(new("cvikov", "kostel", PrintedFilter.Unprinted, "10", "2")), "everything together");
        Equal("", By(new("cvikov", "kostel", PrintedFilter.Printed, "1", "10")), "nothing holds together");
        Equal("Böhmisch Leipa|Cvikov|Česká Lípa|Lípa u cesty|Praha|Zwickau", string.Join('|', all.Places), "places"); Equal("Kostel|Léto 2020", string.Join('|', all.Tags), "tags");
    }

    private static void PrintedState()
    {
        var store = Store();
        var open = StorePrintCatalog();
        var at = new DateTimeOffset(2026, 12, 20, 10, 11, 12, 345, TimeSpan.Zero);
        string[] ids = ["P000010", "P000002", "P000001", "P000004"];
        Equal(new PrintedImpact(4, 1, 1, 0), open.Catalog.PreviewPrinted(ids, true), "marking"); Equal(3, open.Catalog.PreviewPrinted(ids, true).Changed(true), "changed by marking");
        Equal(new PrintedImpact(4, 2, 1, 0), open.Catalog.PreviewPrinted(ids, false), "unmarking"); Equal(1, open.Catalog.PreviewPrinted(ids, false).Changed(false), "changed by unmarking");

        var expected = open.Catalog.Catalog.DeepClone();
        JsonObject Record(JsonNode root, string id) => root["postcards"]!.AsArray().Select(r => r!.AsObject()).Single(r => StrictJson.Text(r["id"]) == id);
        Record(expected, "P000010")["label"]!["printedAt"] = "2026-12-20T10:11:12.345Z";
        Record(expected, "P000002")["label"] = new JsonObject { ["status"] = "printed", ["printedAt"] = "2026-12-20T10:11:12.345Z" };
        Record(expected, "P000001")["label"] = new JsonObject { ["status"] = "printed", ["printedAt"] = "2026-12-20T10:11:12.345Z" };
        int commits = 0;
        open = store.Commit(open, c => { commits++; c.SetPrinted(ids, true, at); });
        Check(StrictJson.Identical(expected, open.Catalog.Catalog), "only the state of the asked records changes; an unusual one stays");
        Equal(1, commits, "one commit");
        open = Store().Open("Katalog");
        Check(StrictJson.Identical(expected, open.Catalog.Catalog), "after a restart");
        Check(new LabelCatalog(open.Catalog).Records.Single(r => r.Id == "P000002") is { Printed: true, PrintedAt: { } when } && when == at, "the page shows the state");

        // Back: the mark goes, an unknown member of the state stays, an empty state is removed.
        Equal("""{"note":"x"}""", Record(store.Commit(open, c => c.SetPrinted(ids, false, at)).Catalog.Catalog, "P000010")["label"]!.ToJsonString(), "an unknown member stays");
        open = Store().Open("Katalog");
        Check(!Record(open.Catalog.Catalog, "P000002").ContainsKey("label") && !Record(open.Catalog.Catalog, "P000001").ContainsKey("label"), "the state is gone");
        Equal("\"printed\"", Record(open.Catalog.Catalog, "P000004")["label"]!.ToJsonString(), "the unusual one is kept");
        Equal("""{"status":"waiting"}""", Changed(PrintCatalog(), c => c.SetPrinted(["P000001"], false, at))["postcards"]![2]!["label"]!.ToJsonString(), "another state is not the mark");
    }

    private static void PrintedStateRefused()
    {
        var store = Store();
        var open = StorePrintCatalog();
        byte[] before = CatalogBytes();
        Equal(1, open.Catalog.PreviewPrinted(["P000002", "gone"], true).Missing, "a missing record is counted");
        Refused("recordMissing", () => store.Commit(open, c => c.SetPrinted(["P000002", "gone"], true, DateTimeOffset.UtcNow)));
        Check(before.AsSpan().SequenceEqual(CatalogBytes()) && open.Catalog.PreviewPrinted(["P000002"], true).Already == 0, "nothing of a refused change is written");
        // Somebody else saved meanwhile: the change is refused as a whole.
        var mine = Store().Open("Katalog");
        store.Commit(open, c => c.SetPrinted(["P000001"], true, DateTimeOffset.UtcNow));
        byte[] theirs = CatalogBytes();
        Refused("changedOutside", () => Store().Commit(mine, c => c.SetPrinted(["P000002"], true, DateTimeOffset.UtcNow)));
        Check(theirs.AsSpan().SequenceEqual(CatalogBytes()), "the other change stays");
    }

    private static void LabelChoiceSpeed()
    {
        var records = new JsonArray([.. Enumerable.Range(1, 3000).Select(i => (JsonNode)new JsonObject { ["id"] = $"P{i:D6}", ["city"] = $"Příbor {i % 97}", ["germanName"] = $"Freiberg {i % 97}", ["tags"] = new JsonArray($"t{i % 50}", "společný"), ["year"] = "1912" })]);
        var catalog = FromJson(new JsonObject { ["postcards"] = records }.ToJsonString());
        var watch = System.Diagnostics.Stopwatch.StartNew();
        var labels = new LabelCatalog(catalog);
        long built = watch.ElapsedMilliseconds; watch.Restart();
        Equal(1, labels.Choose(new("pribor 5", "t5", PrintedFilter.Unprinted, "3000", "1")).Count(r => r.Id == "P000005"), "a combined choice");
        long chosen = watch.ElapsedMilliseconds;
        Console.WriteLine($"  3 000 records: prepared in {built} ms, chosen in {chosen} ms");
        Check(built < 2000 && chosen < 300, "too slow");
    }

    private static void PrintDecoding()
    {
        string media = At("media");
        Directory.CreateDirectory(media);
        void Write(string name, int width, int height, Action<ImageMagick.MagickImage>? change = null)
        {
            using var image = new ImageMagick.MagickImage(ImageMagick.MagickColors.Khaki, (uint)width, (uint)height);
            image.Draw(new ImageMagick.Drawing.Drawables().FillColor(ImageMagick.MagickColors.Navy).Rectangle(0, 0, width / 4.0, height / 4.0));
            image.Format = name.EndsWith("png", StringComparison.Ordinal) ? ImageMagick.MagickFormat.Png32 : ImageMagick.MagickFormat.Jpeg;
            image.Quality = 95;
            change?.Invoke(image);
            image.Write(Path.Combine(media, name));
        }
        Write("velky.jpg", 5000, 3400);
        Write("maly.jpg", 900, 600);
        WriteSyntheticImage(Path.Combine(media, "otoceny.jpg"), ImageMagick.MagickFormat.Jpeg, 900, 600, exifOrientation: 6);
        Write("pruhledny.png", 200, 100, i => i.Transparent(ImageMagick.MagickColors.Khaki));
        byte[] whole = File.ReadAllBytes(Path.Combine(media, "maly.jpg"));
        File.WriteAllBytes(Path.Combine(media, "useknuty.jpg"), whole[..(whole.Length / 2)]);
        File.WriteAllText(Path.Combine(media, "text.jpg"), "to není obrázek");
        string before = Snapshot(media);
        using var service = new ArchivistImageService();
        DecodedImage Decode(string path, string? data = null) => service.DecodeForPrintAsync(media, path, data, 3496).GetAwaiter().GetResult();

        var large = Decode("velky.jpg");
        Check(large is { Succeeded: true, SourceWidth: 5000, SourceHeight: 3400, DisplayWidth: 3496 }, "large " + large);
        var small = Decode("maly.jpg");
        Check(small is { Succeeded: true, SourceWidth: 900, DisplayWidth: 900, DisplayHeight: 600 }, "a small original is not enlarged");
        Check(small.Bytes![0] == 'B' && small.Bytes[1] == 'M' && small.Bytes.Length >= 900 * 600 * 3, "without another compression");
        Check(Decode("otoceny.jpg") is { SourceWidth: 600, SourceHeight: 900, DisplayWidth: 600, DisplayHeight: 900 }, "the orientation of EXIF");
        using (var pixels = new ImageMagick.MagickImage(Decode("pruhledny.png").Bytes!))
        using (var values = pixels.GetPixels())
            Check(!pixels.HasAlpha && values.GetPixel(190, 90).ToColor()!.ToHexString().StartsWith("#FFFFFF", StringComparison.OrdinalIgnoreCase), "a transparent place is paper");
        foreach (var (path, status) in new[] { ("useknuty.jpg", ImageLoadStatus.UnsupportedOrCorrupt), ("text.jpg", ImageLoadStatus.UnsupportedOrCorrupt), ("neni.jpg", ImageLoadStatus.Missing), ("../ven.jpg", ImageLoadStatus.InvalidPath), ("", ImageLoadStatus.NoImage) })
            Check(Decode(path) is { Succeeded: false, Bytes: null } bad && bad.Status == status && bad.ErrorMessage is { Length: > 5 }, $"a concrete problem of '{path}'");
        Equal(ImageLoadStatus.NoMediaFolder, service.DecodeForPrintAsync(null, "maly.jpg", null, 3496).GetAwaiter().GetResult().Status, "no folder of media");
        Check(Decode("", "data:image/jpeg;base64," + Convert.ToBase64String(whole)) is { Succeeded: true, SourceWidth: 900 }, "an embedded picture");
        Equal(before, Snapshot(media), "the originals are untouched");
        // The files are free again.
        File.Move(Path.Combine(media, "maly.jpg"), Path.Combine(media, "jiny.jpg"));
    }
}
