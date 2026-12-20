using System.Text;
using System.Text.Json.Nodes;
using RadimHub.Archivist;
using RadimHub.Controls;
using RadimHub.Modules.Archivist.UI;

/// <summary>AR-06C-REVIEW-FIX: the findings AR06C-RV-01 to RV-03 of the independent review.</summary>
internal static partial class ArchivistTests
{
    private const double IdSpacing = -0.2 * 25.4 / 96;

    private static IReadOnlyList<LabelRecord> LabelsOf(params JsonObject[] records) =>
        new LabelCatalog(NativeCatalog.Load(ImportPlan.Create(Encoding.UTF8.GetBytes(new JsonObject { ["postcards"] = new JsonArray([.. records]) }.ToJsonString())).CatalogBytes)).Records;
    private static JsonObject Labelled(string id, string city = "", string german = "", string year = "") => new() { ["id"] = id, ["city"] = city, ["germanName"] = german, ["year"] = year };
    private static string[] Inked(IEnumerable<string> letters) => [.. letters.Where(l => !string.IsNullOrWhiteSpace(l))];
    private static bool SamePixels(Bitmap one, Bitmap two)
    {
        if (one.Size != two.Size) return false;
        for (int y = 0; y < one.Height; y++) for (int x = 0; x < one.Width; x++) if (one.GetPixel(x, y) != two.GetPixel(x, y)) return false;
        return true;
    }

    // ---- AR06C-RV-01 --------------------------------------------------------------------------------------------------------

    private static void ReviewPendingFilter()
    {
        using var env = new Env();
        using var session = new Session(env, size: new(1280, 860));
        var view = session.View;
        var printer = new FakePrinter();
        view.PrintSteps = printer.Steps;
        session.Import(PrintExport(env, 100), "Tisk");
        var page = OpenPrintPage(session);
        // Only writes the text, the wait of the filter is still running when the next command comes.
        void Write(string name, string text) => Find<FluentTextBox>(page, name).Text = text;
        static string Ids(IPrintSource source) => string.Join(' ', ((LabelPrintSource)source).Records.Select(r => r.Id));

        Write("ArchivistLabelPlace", "lipa");
        Check(page.Found.Count == 100, "the filter waits");
        Press(page, "ArchivistLabelPrintButton"); session.Settle();
        Check(printer.Jobs is [var (sent, _)] && ((LabelPrintSource)sent).Records is { Count: 25 } job && job.All(r => r.Place == "Česká Lípa"), "the job has the written filter");
        Check(page.Found.Count == 25 && page.SummaryText.Contains("25 štítků", StringComparison.Ordinal) && Find<FluentButton>(page, "ArchivistLabelConfirm").Text == "Označit jako vytištěné (25)", "preview, count and confirmation agree " + page.SummaryText);

        // The list of the confirmation is the one that was sent, whatever is chosen meanwhile.
        Write("ArchivistLabelPlace", "bor"); Press(page, "ArchivistLabelAll");
        Check(page.Targets().Count == 25 && page.Source!.Records.All(r => r.Place == "Nový Bor"), "everything of the written filter: " + Ids(page.Source!));
        view.ShowOverride = _ => throw new InvalidOperationException("a question");
        Press(page, "ArchivistLabelConfirm"); session.Settle();
        var printed = view.Store.Open("Tisk").Catalog.Items.Where(i => StrictJson.Text(i.Raw["label"]?["printedAt"]) is { } at && !at.StartsWith("2025", StringComparison.Ordinal)).ToArray();
        Check(printed.Length == 25 && printed.All(i => i.Text("city") == "Česká Lípa"), $"exactly the sent records are marked, {printed.Length}");
        Check(page.Targets().Count == 25, "records that were checked after the print stay checked");
        string before = Snapshot(env.Module);

        // Inverting adds the records of the written filter to the explicit choice.
        Write("ArchivistLabelPlace", "cvikov"); Press(page, "ArchivistLabelInvert");
        Check(page.Targets().Count == 50 && page.Source!.Records.Select(r => r.Place).Distinct().Order(StringComparer.Ordinal).SequenceEqual(["Cvikov", "Nový Bor"]), "inverted " + page.Targets().Count);
        Press(page, "ArchivistLabelNone"); Press(page, "ArchivistLabelClearFilter");

        // A bound without a number and a range without records print nothing, never everything.
        int jobs = printer.Jobs.Count, asked = printer.Asked;
        foreach (var (from, to) in new[] { ("abc", ""), ("", "?"), ("500", "600") })
        {
            Write("ArchivistLabelFrom", from); Write("ArchivistLabelTo", to);
            Press(page, "ArchivistLabelPrintButton"); session.Settle();
            Check(printer.Jobs.Count == jobs && printer.Asked == asked && page.Found.Count == 0 && page.Source == null && !page.Canvas.ShowsPaper, $"nothing for '{from}' to '{to}'");
            Press(page, "ArchivistLabelClearFilter");
            Check(page.Found.Count == 100, "cleared");
            Write("ArchivistLabelFrom", from); Write("ArchivistLabelTo", to);
            Press(page, "ArchivistLabelAll");
            Check(page.Targets().Count == 0, "nothing is checked either");
            Press(page, "ArchivistLabelClearFilter");
        }

        // The state: a record that the written filter hides is no longer meant.
        var list = Find<ListBox>(page, "ArchivistLabelList");
        list.SelectedIndex = 0; Application.DoEvents();
        Write("ArchivistLabelPlace", "lipa");
        Press(page, "ArchivistLabelMark"); session.Settle();
        Check(before == Snapshot(env.Module) && page.Targets().Count == 0 && !Find<FluentButton>(page, "ArchivistLabelMark").Enabled, "the hidden record is not marked");
        Press(page, "ArchivistLabelClearFilter");
        list.SelectedIndex = 0; Application.DoEvents();
        Write("ArchivistLabelPlace", "cvikov");
        Press(page, "ArchivistLabelMark"); session.Settle();
        Check(page.Found.Single(r => r.Id == "P000001").Printed, "a record that still belongs to the filter is");
        Press(page, "ArchivistLabelClearFilter");

        // An explicit choice outlives every filter, also one that cannot be used.
        Type(page, "ArchivistLabelFrom", "50"); Type(page, "ArchivistLabelTo", "51"); Press(page, "ArchivistLabelAll");
        Write("ArchivistLabelFrom", "x");
        Press(page, "ArchivistLabelPrintButton"); session.Settle();
        Check(printer.Jobs.Count == jobs + 1 && Ids(printer.Jobs[^1].Source) == "P000050 P000051", "the checked records are printed");
        Press(page, "ArchivistLabelLeave");
        // A click on a row means the row that was there, not the one that takes its place.
        Press(page, "ArchivistLabelNone"); Press(page, "ArchivistLabelClearFilter");
        string seen = page.Found[2].RecordId;
        Write("ArchivistLabelPlace", "lipa"); page.Toggle(2);
        Check(page.Targets().SequenceEqual([seen]) && page.Found.Count == 25, "the row under the mouse");

        // Filters and checks that change while the printer works change neither the job nor its confirmation.
        Press(page, "ArchivistLabelNone"); Press(page, "ArchivistLabelClearFilter"); Type(page, "ArchivistLabelTo", "3");
        using (var reached = new ManualResetEventSlim())
        using (var go = new ManualResetEventSlim())
        {
            printer.Meanwhile = () => { reached.Set(); go.Wait(); };
            var running = view.PrintLabels();
            Pump(() => reached.IsSet);
            Write("ArchivistLabelTo", "60");
            Pump(() => page.Found.Count == 60); // left alone, the wait still ends in a new choice
            page.Toggle(40);
            go.Set(); session.Await(running);
            printer.Meanwhile = null;
        }
        Check(Ids(printer.Jobs[^1].Source) == "P000001 P000002 P000003" && Find<FluentButton>(page, "ArchivistLabelConfirm").Text.EndsWith("(3)", StringComparison.Ordinal), "the running job keeps its records");
        Press(page, "ArchivistLabelConfirm"); session.Settle();
        Check(page.Found.Where(r => r.Printed).Select(r => r.Id).Intersect(["P000002", "P000003", "P000041"]).SequenceEqual(["P000002", "P000003"]) && page.Targets().SequenceEqual(["P000041"]), "only they are confirmed and the later check stays");
        view.ShowOverride = null;
    }

    // ---- AR06C-RV-02 --------------------------------------------------------------------------------------------------------

    private static void ReviewWholeId()
    {
        static string[] Texts(LabelPrintSource source) => [.. source.Page(0).Marks.OfType<TextMark>().Select(t => t.Text)];
        static void Refused(LabelPrintSource source, params string[] parts)
        {
            Check(source.Refusal is { } text && parts.All(p => text.Contains(p, StringComparison.Ordinal)), $"refusal '{source.Refusal}'");
            bool thrown = false;
            try { source.Page(0); } catch (InvalidOperationException) { thrown = true; }
            Check(thrown, "a page with a cut ID cannot even be made");
        }
        var standard = LabelSettings.Default;

        var usual = new LabelPrintSource(new(standard), LabelsOf(Labelled("P000001", "Cvikov", "Zwickau", "1912"), Labelled("P999999")));
        Check(usual.Refusal == null && usual.Unfit.Count == 0 && Texts(usual).SequenceEqual(["P000001", "1912", "Cvikov", "Zwickau", "P999999"]), "standard IDs in the default settings");

        // Two IDs that differ only by their last digit would look the same with an ellipsis.
        var twins = LabelsOf(Labelled("SOKA-CL-POHLEDNICE-000001"), Labelled("SOKA-CL-POHLEDNICE-000002"), Labelled("P000003"));
        Refused(new(new(standard), twins), "na 2 štítky", "SOKA-CL-POHLEDNICE-000001", "SOKA-CL-POHLEDNICE-000002", "Zvětšete šířku štítku", "vnitřní okraj", "velikost písma ID", "42,6 mm");
        Check(new LabelPrintSource(new(standard), [.. twins.Where(r => r.Id == "P000003")]).Refusal == null, "only the chosen records matter");
        foreach (var repaired in new[] { standard with { Width = 100, Columns = 2 }, standard with { Id = standard.Id with { SizePt = 8 } } })
            Check(new LabelPrintSource(new(repaired), twins) is { Refusal: null } good && Texts(good).Order(StringComparer.Ordinal).SequenceEqual(["P000003", "SOKA-CL-POHLEDNICE-000001", "SOKA-CL-POHLEDNICE-000002"]), "both are whole after a change of the settings");

        // A long one, a narrow label, a big type, many of them; the examples keep the ends of long IDs.
        string endless = string.Concat(Enumerable.Repeat("0123456789", 12));
        Refused(new(new(standard), LabelsOf(Labelled("A" + endless + "1"), Labelled("A" + endless + "2"))), "na 2 štítky", "…678901234567891", "…678901234567892");
        Refused(new(new(standard with { Width = 20 }), LabelsOf(Labelled("P000001"))), "na 1 štítek: P000001.", "zbývá 12,6 mm");
        Refused(new(new(standard with { Id = new(34, 700, 1) }), LabelsOf([.. Enumerable.Range(1, 5).Select(i => Labelled($"P{i:D6}"))])), "na 5 štítků: P000001, P000002, P000003 a další.");
        Refused(new(new(standard with { Padding = 0, DottedGuide = false, Id = new(60, 700, .5) }), LabelsOf(Labelled("ŽÁ"))), "na výšku");
        Refused(LabelPrintSource.Test(new(standard with { Width = 12, Padding = 3 })), "10, 11, 12 a další");

        // Exactly at the edge, where the year gives way first.
        double size = standard.Id.SizePt * LabelSettings.MmPerPoint, need = PrintType.Shared.Width("P000001", size, 700, IdSpacing) - IdSpacing;
        foreach (var (padding, guide) in new[] { (3.5, true), (0.0, false) })
        {
            var exact = standard with { Padding = padding, DottedGuide = guide, CutMarks = false, Columns = 2, Height = 26, Rows = 2 };
            exact = exact with { Width = need + 2 * exact.Inset };
            var records = LabelsOf(Labelled("P000001", year: "1912"));
            var source = new LabelPrintSource(new(exact), records);
            Check(source.Refusal == null && Texts(source).SequenceEqual(["P000001"]) && source.Shortened() == 1, $"exact with the padding {padding}: {source.Refusal}");
            Check(new LabelPrintSource(new(exact with { Width = exact.Width - .01 }), records).Refusal != null, "a hundredth of a mm less is too little");

            // The preview and the print draw the same whole ID, and none of it lies in the next label.
            const int dpi = 300;
            double Px(double mm) => PrintUnits.Pixels(mm, dpi);
            static bool Dark(Color c) => c.GetBrightness() < .6f;
            using var print = AsPrinter(source.Page(0), dpi, 0, 0);
            using var preview = PrintCanvas.Draw(source.Page(0), print.Size, Px(1));
            var around = new Rectangle(0, 0, (int)Px(2 * exact.Width), (int)Px(padding + 6));
            Rectangle one = Ink(print, around, Dark), two = Ink(preview, around, Dark);
            Check(one.Width > Px(need - 1.5) && Math.Abs(one.X - two.X) <= 1 && Math.Abs(one.Right - two.Right) <= 1 && Math.Abs(one.Bottom - two.Bottom) <= 1, $"print {one}, preview {two}");
            Check(one.Right <= Px(exact.Width) + 1 && two.Right <= Px(exact.Width) + 1, "nothing in the next label");
        }

        // Whatever the settings are: an ID is whole and inside of its label, or the print is refused.
        int whole = 0, refused = 0;
        foreach (double width in new[] { 18.0, 30, 50, 70 })
            foreach (var font in new LabelFont[] { new(6, 400, 1.2), new(14, 700, 1.15), new(22, 600, .6), new(40, 700, 1) })
                foreach (double padding in new[] { 0.0, 3.5 })
                {
                    var settings = standard with { Width = width, Columns = 2, Rows = 3, Height = 24, Padding = padding, Id = font };
                    if (settings.Problems().Count > 0) continue;
                    foreach (string id in new[] { "P1", "P000001", "WWWWWWWW", "Žďár-ÁČ-0001", "jflQg/2026/17", "P-" + new string('8', 30) })
                    {
                        var source = new LabelPrintSource(new(settings), LabelsOf(Labelled(id, "Český Krumlov", "Krumau", "1905")));
                        if (source.Refusal != null) { refused++; continue; }
                        var mark = source.Page(0).Marks.OfType<TextMark>().First();
                        Check(mark.Text == id && mark.Bounds.X >= -1e-5 && mark.Bounds.Right <= width + 1e-5 && mark.Bounds.Y >= -1e-5 && mark.Bounds.Bottom <= 24 + 1e-5, $"{id} at {settings}: {mark.Bounds}");
                        whole++;
                    }
                }
        Check(whole > 50 && refused > 50, $"both happen: {whole} whole, {refused} refused");
    }

    private static void ReviewWholeIdPage()
    {
        using var env = new Env();
        using var session = new Session(env, size: new(1280, 860));
        var view = session.View;
        var printer = new FakePrinter();
        view.PrintSteps = printer.Steps;
        string file = PrintExport(env, 30);
        var export = JsonNode.Parse(File.ReadAllText(file))!;
        foreach (string id in (string[])["SOKA-CL-POHLEDNICE-000901", "SOKA-CL-POHLEDNICE-000902"]) export["postcards"]!.AsArray().Add(new JsonObject { ["id"] = id, ["documentType"] = "postcard", ["city"] = "Kamenický Šenov" });
        File.WriteAllText(file, export.ToJsonString(), Encoding.UTF8);
        session.Import(file, "Dlouhá ID");
        var page = OpenPrintPage(session);
        string before = Snapshot(env.Module);
        var print = Find<FluentButton>(page, "ArchivistLabelPrintButton");

        void Blocked(string why)
        {
            Check(page.Source == null && !print.Enabled && !page.Canvas.ShowsPaper && page.Canvas.Message.Contains("na 2 štítky: SOKA-CL-POHLEDNICE-000901, SOKA-CL-POHLEDNICE-000902", StringComparison.Ordinal), $"{why}: {page.Canvas.Message}");
            Check(page.SummaryText.Contains("Celé ID se nevejde na 2 štítky, tisk čeká na úpravu", StringComparison.Ordinal) && page.ProblemText.Contains("Zvětšete šířku štítku", StringComparison.Ordinal), $"{why}: {page.SummaryText} / {page.ProblemText}");
            int asked = printer.Asked;
            session.Await(view.PrintLabels());
            Check(printer.Asked == asked && printer.Jobs.Count == 0, why + ": nothing was sent");
        }
        Blocked("two IDs without room");
        page.SetZoom(LabelPrintView.Zoom.Label); page.Turn(1); Find<ListBox>(page, "ArchivistLabelList").SelectedIndex = 3; page.SetZoom(LabelPrintView.Zoom.Page);
        Blocked("no way around through the preview");

        // Only the chosen labels matter, also when the choice changes right before the print.
        Find<FluentTextBox>(page, "ArchivistLabelTo").Text = "30";
        session.Await(view.PrintLabels());
        Check(printer.Jobs is [var (job, _)] && ((LabelPrintSource)job).Records.Count == 30, "the others can be printed");
        printer.Jobs.Clear(); Press(page, "ArchivistLabelLeave");
        Find<FluentTextBox>(page, "ArchivistLabelTo").Text = "";
        Press(page, "ArchivistLabelPrintButton"); session.Settle();
        Blocked("with the filter off again");

        // The settings are never changed for the user; a repair brings the print back at once.
        Find<FluentTabControl>(page, "ArchivistLabelTabs").SelectedIndex = 1; Application.DoEvents();
        Check(Find<FluentTextBox>(page, "ArchivistLabelIdSize").Text == "14" && Find<FluentTextBox>(page, "ArchivistLabelWidth").Text == "48,5" && !page.SettingsDirty && before == Snapshot(env.Module), "nothing was adjusted");
        Find<FluentTextBox>(page, "ArchivistLabelIdSize").Text = "13";
        Blocked("still too big");
        Check(Find<FluentButton>(page, "ArchivistLabelSave").Enabled, "settings that suit other records can be saved");
        Find<FluentTextBox>(page, "ArchivistLabelIdSize").Text = "8";
        Check(page.Source != null && print.Enabled && page.Canvas.ShowsPaper && page.ProblemText.StartsWith("Mřížka", StringComparison.Ordinal), "a smaller type repairs it " + page.ProblemText);
        Find<FluentTextBox>(page, "ArchivistLabelIdSize").Text = "14";
        Blocked("back again");
        Find<FluentTextBox>(page, "ArchivistLabelColumns").Text = "2"; Find<FluentTextBox>(page, "ArchivistLabelWidth").Text = "95";
        Check(page.Source != null && print.Enabled, "a wider label as well");
        session.Await(view.PrintLabels());
        Check(printer.Jobs.Count == 1 && Enumerable.Range(0, printer.Jobs[0].Source.PageCount).SelectMany(i => printer.Jobs[0].Source.Page(i).Marks).OfType<TextMark>().Count(t => t.Text is "SOKA-CL-POHLEDNICE-000901" or "SOKA-CL-POHLEDNICE-000902") == 2, "both whole IDs are printed");

        // The test page has numbers instead of IDs and follows the same rule.
        Find<FluentTextBox>(page, "ArchivistLabelWidth").Text = "12"; Find<FluentTextBox>(page, "ArchivistLabelPadding").Text = "3";
        session.Await(view.PrintTestPage());
        Check(printer.Jobs.Count == 1 && view.NoticeText!.StartsWith("Zkušební strana se nedá vytisknout. Celé ID se nevejde", StringComparison.Ordinal), "test page " + view.NoticeText);
        page.RevertSettings();
        Check(before == Snapshot(env.Module), "the catalogue is untouched");
    }

    // ---- AR06C-RV-03 --------------------------------------------------------------------------------------------------------

    private static void ReviewLetters()
    {
        var type = PrintType.Shared;
        const NormalizationForm c = NormalizationForm.FormC, d = NormalizationForm.FormD;
        string[] texts =
        [
            "Příliš žluťoučký kůň úpěl ďábelské ódy", "Jablonné v Podještědí", "Böhmisch Aicha an der Großen Straße", "Donaudampfschifffahrtsgesellschaftskapitänsmütze", "ŽŠČŘĎŤŇŽŠČŘĎŤŇŽŠČŘĎŤŇ",
            "a\u0323\u0308\u0301b\u0323\u0308\u0301c\u0323\u0308\u0301 x\u0302\u030C\u0323", "𝒜𝒞𝒟𝒢𐐷𐐷𐐷𐐷 𝔅𝔇", "👩‍👩‍👧‍👦👍🏽🇨🇿🇩🇪 Nový Bor 🏰", "  dvě   mezery  ", "jedna"
        ];
        int broken = 0;
        foreach (string text in texts)
        {
            string split = text.Normalize(d);
            string[] letters = PrintLetters.Of(text);
            Check(string.Concat(letters) == text.Normalize(c) && letters.SequenceEqual(PrintLetters.Of(split)), "the same letters from both forms of " + text);
            double all = type.Width(text.Trim(), 4, 600);
            Check(Math.Abs(all - type.Width(split.Trim(), 4, 600)) < 1e-9, "the same width");
            // Exactly at the edge of the line.
            Check(type.Wrap(split, all, 4, 600, 1, out bool cut) is [var line] && !cut && line == text.Normalize(c).Trim(), "exact width " + text);
            Check(type.Wrap(text, all - .001, 4, 600, 1, out cut) is [var shorter] && cut && shorter.EndsWith('…') && type.Width(shorter, 4, 600) <= all, "a bit less " + text);

            for (double width = .5; width < all + 1; width += .37)
                foreach (double spacing in new[] { 0.0, IdSpacing })
                {
                    var free = type.Wrap(text, width, 4, 600, 1000, out cut, spacing);
                    Check(!cut && free.SequenceEqual(type.Wrap(split, width, 4, 600, 1000, out _, spacing)), $"both forms break alike: {text} at {width}");
                    // Nothing is lost, repeated or divided: the letters of the lines are the letters of the text.
                    Check(Inked(free.SelectMany(PrintLetters.Of)).SequenceEqual(Inked(letters)), $"{text} at {width}: {string.Join('|', free)}");
                    foreach (string one in free) Check(one.Length > 0 && one == one.Trim() && (type.Width(one, 4, 600, spacing) <= width + 1e-5 || PrintLetters.Of(one).Length == 1), $"line '{one}' at {width}");
                    if (free.Count > 1) broken++;
                    foreach (int lines in (int[])[1, 2])
                    {
                        var some = type.Wrap(text, width, 4, 600, lines, out cut, spacing);
                        Check(some.Count <= lines && cut == free.Count > lines && some.SequenceEqual(type.Wrap(split, width, 4, 600, lines, out _, spacing)), $"{lines} lines of {text} at {width}");
                        if (!cut) { Check(some.SequenceEqual(free), "no ellipsis without a reason"); continue; }
                        Check(some[^1].EndsWith('…') && some.Take(lines - 1).SequenceEqual(free.Take(lines - 1)), "an ellipsis only at the end");
                        string[] kept = Inked(some.SelectMany(PrintLetters.Of).SkipLast(1));
                        Check(kept.SequenceEqual(Inked(letters).Take(kept.Length)), $"whole letters before the ellipsis: {some[^1]}");
                    }
                }
        }
        Check(broken > 500, "enough breaks were tried " + broken);
        Check(type.Wrap("   ", 10, 4, 600, 2, out _).Count == 0 && type.Wrap("", 10, 4, 600, 2, out _).Count == 0, "nothing to write");
        Check(type.Wrap("x\uD83D y", 100, 4, 600, 1, out _) is ["x\uFFFD y"], "half of a character is drawn as the replacement");

        // The same names in both forms make the same labels, in the preview and in the print; the catalogue keeps its own form.
        const string city = "Příliš žluťoučký kůň úpěl ďábelské ódy", german = "Böhmisch Aicha an der Großen Straße";
        var settings = LabelSettings.Default with { Width = 40, Columns = 3, Rows = 3, Height = 32, OffsetX = 3, OffsetY = 3 };
        LabelPrintSource one1 = new(new(settings), LabelsOf(Labelled("Ž000001", city, german, "1912"))), two2 = new(new(settings), LabelsOf(Labelled("Ž000001".Normalize(d), city.Normalize(d), german.Normalize(d), "1912")));
        Check(one1.Page(0).Marks.OfType<TextMark>().Count() >= 5 && one1.Shortened() == two2.Shortened(), "places in two lines");
        using (var print = AsPrinter(one1.Page(0), 150, 0, 0)) using (var other = AsPrinter(two2.Page(0), 150, 0, 0)) Check(SamePixels(print, other), "the same print");
        using (var preview = PrintCanvas.Draw(one1.Page(0), new(840, 1188), 4)) using (var other = PrintCanvas.Draw(two2.Page(0), new(840, 1188), 4)) Check(SamePixels(preview, other), "the same preview");
        Check(two2.Records[0].RecordId == "Ž000001".Normalize(d), "the stored ID keeps its form");
        string story = string.Join(' ', Enumerable.Repeat(city + " " + german, 4));
        PrintPage Described(string text) => new RecordPrintSource("x", [text], [new("Líc", null)]).Page(0);
        Check(Described(story).Marks.SequenceEqual(Described(story.Normalize(d)).Marks), "the description of a record too");
    }
}
