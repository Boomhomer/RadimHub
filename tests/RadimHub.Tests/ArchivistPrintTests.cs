using System.ComponentModel;
using System.Diagnostics;
using System.Drawing.Drawing2D;
using System.Drawing.Printing;
using System.Text;
using System.Text.Json.Nodes;
using RadimHub.Archivist;
using RadimHub.Contracts;
using RadimHub.Controls;
using RadimHub.Modules.Archivist.UI;

/// <summary>AR-06C: the label print (P-43, P-44), the printed state (P-45) and the print of a record (P-46). No test prints on paper.</summary>
internal static partial class ArchivistTests
{
    private const string PdfPrinter = "Microsoft Print to PDF";
    /// <summary>A usual office printer: about 4.2 mm on each side stay white.</summary>
    private static readonly RectMm OfficeArea = new(4.23, 4.23, 210 - 8.46, 297 - 8.46);

    private sealed class FakePrinter
    {
        public readonly List<(IPrintSource Source, IReadOnlyList<int> Pages)> Jobs = [];
        public int Asked;
        public RectMm Area = new(0, 0, 210, 297);
        public bool GiveUp;
        public Exception? Failure;
        public (int From, int To)? Range;
        public Action? Meanwhile;

        public PrintSteps Steps => new()
        {
            Ask = (_, source) =>
            {
                Asked++;
                if (GiveUp) return null;
                var settings = new PrinterSettings { PrinterName = "Testovací tiskárna", MinimumPage = 1, MaximumPage = source.PageCount };
                if (Range is { } range) (settings.PrintRange, settings.FromPage, settings.ToPage) = (PrintRange.SomePages, range.From, range.To);
                return settings;
            },
            Area = _ => Area,
            Send = (source, settings, token, _) =>
            {
                Meanwhile?.Invoke();
                if (Failure != null) throw Failure;
                var pages = PrintJob.Pages(settings, source.PageCount);
                foreach (int page in pages) { token.ThrowIfCancellationRequested(); source.Page(page); }
                lock (Jobs) Jobs.Add((source, pages));
                return new(true, pages);
            }
        };
    }

    private static string PrintExport(Env env, int records, bool images = false)
    {
        var list = new JsonArray();
        for (int i = 1; i <= records; i++)
        {
            string id = $"P{i:D6}";
            var record = new JsonObject
            {
                ["id"] = id, ["documentType"] = "postcard", ["title"] = $"Pohlednice {i}", ["city"] = (i % 4) switch { 0 => "Česká Lípa", 1 => "Cvikov", 2 => "Jablonné v Podještědí", _ => "Nový Bor" },
                ["germanName"] = (i % 4) switch { 0 => "Böhmisch Leipa", 1 => "Zwickau in Böhmen", 2 => "Deutsch Gabel", _ => "Haida" }, ["year"] = i % 5 == 0 ? "cca 1912" : $"{1895 + i % 40}", ["tags"] = new JsonArray(i % 3 == 0 ? "kostel" : "náměstí"), ["notes"] = "beze změny"
            };
            if (i % 10 == 0) record["label"] = new JsonObject { ["status"] = "printed", ["printedAt"] = "2025-11-20T18:45:30.125Z" };
            if (images && i <= 4) { record["imageFrontRelativePath"] = $"{id}_front.jpg"; if (i != 2) record["imageBackRelativePath"] = $"{id}_back.jpg"; }
            list.Add(record);
        }
        string file = Path.Combine(env.Root, $"print-{records}.json");
        File.WriteAllText(file, new JsonObject { ["postcards"] = list, ["printSettings"] = new JsonObject { ["version"] = 1, ["future"] = "zůstává", ["labels"] = new JsonObject { ["labelWmm"] = 48.5, ["labelHmm"] = 25.4, ["cols"] = 4, ["rows"] = 11, ["offsetXmm"] = 8 } } }.ToJsonString(), Encoding.UTF8);
        return file;
    }

    private static void Scan(string path, int width, int height, Color paper)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        using var image = new Bitmap(width, height);
        using (var g = Graphics.FromImage(image))
        {
            g.Clear(paper);
            g.SmoothingMode = SmoothingMode.AntiAlias;
            using var pen = new Pen(Color.FromArgb(70, 60, 50), width / 200f);
            g.DrawRectangle(pen, width * .04f, height * .05f, width * .92f, height * .9f);
            using var sky = new SolidBrush(Color.FromArgb(120, 150, 175));
            g.FillRectangle(sky, width * .07f, height * .09f, width * .86f, height * .35f);
            using var house = new SolidBrush(Color.FromArgb(150, 90, 70));
            for (int i = 0; i < 6; i++) g.FillRectangle(house, width * (.1f + i * .14f), height * (.4f - i % 3 * .06f), width * .11f, height * (.4f + i % 3 * .06f));
        }
        image.Save(path, System.Drawing.Imaging.ImageFormat.Jpeg);
    }

    private static LabelPrintView OpenPrintPage(Session session) => OpenPrintPage(session.View);
    private static LabelPrintView OpenPrintPage(ArchivistWorkspace view)
    {
        Find<ModuleNavigationItem>(view, "ArchivistNavPrint").PerformClick();
        Pump(() => view.Shown == ArchivistWorkspace.Place.Labels && view.PrintPage.Visible);
        return view.PrintPage;
    }
    private static void Type(LabelPrintView page, string name, string text) { Find<FluentTextBox>(page, name).Text = text; page.Refilter(); }
    private static void Pick(LabelPrintView page, string name, string text) { var box = Find<FluentComboBox>(page, name); box.SelectedIndex = box.Items.Cast<object>().ToList().FindIndex(i => i.ToString() == text); Check(box.Text == text, $"no choice {text}"); Application.DoEvents(); }

    // ---- Geometry of the drawing --------------------------------------------------------------------------------------

    private static Rectangle Ink(Bitmap image, Rectangle within, Func<Color, bool> ink)
    {
        int left = int.MaxValue, top = int.MaxValue, right = -1, bottom = -1;
        for (int y = within.Top; y < within.Bottom; y++)
            for (int x = within.Left; x < within.Right; x++)
                if (ink(image.GetPixel(x, y))) { left = Math.Min(left, x); right = Math.Max(right, x); top = Math.Min(top, y); bottom = Math.Max(bottom, y); }
        return right < 0 ? Rectangle.Empty : Rectangle.FromLTRB(left, top, right + 1, bottom + 1);
    }

    /// <summary>Draws a page as the print does: a surface in mm that begins at the first point the printer reaches.</summary>
    private static Bitmap AsPrinter(PrintPage page, int dpi, double marginX, double marginY)
    {
        var paper = new Bitmap((int)Math.Round(PrintUnits.Pixels(210 - marginX, dpi)), (int)Math.Round(PrintUnits.Pixels(297 - marginY, dpi)), System.Drawing.Imaging.PixelFormat.Format32bppPArgb);
        paper.SetResolution(dpi, dpi);
        using var g = Graphics.FromImage(paper);
        g.Clear(Color.White);
        g.PageUnit = GraphicsUnit.Millimeter;
        PrintPainter.Draw(g, page, 1, marginX, marginY);
        return paper;
    }

    private static void PrintGeometry()
    {
        const int dpi = 200;
        double Px(double mm) => PrintUnits.Pixels(mm, dpi);
        static bool Dark(Color c) => c.GetBrightness() < .6f;

        // The line of the test page measures 100 mm wherever the surface of the printer begins.
        var test = LabelPrintSource.Test(new(LabelSettings.Default));
        Check(test.PageCount == 1 && test.Records.Count == 44, "one full page");
        foreach (var (x, y) in new[] { (0.0, 0.0), (4.23, 4.23), (3.175, 12.7) })
        {
            using var paper = AsPrinter(test.Page(0), dpi, x, y);
            var line = Ink(paper, Rectangle.FromLTRB((int)Px(7 - x), (int)Px(286 - y), (int)Px(109 - x), (int)Px(289 - y)), Dark);
            Check(Math.Abs(PrintUnits.Millimeters(line.Width, dpi) - 100) < .2, $"the line has {PrintUnits.Millimeters(line.Width, dpi):0.00} mm with margins {x}/{y}");
            Check(Math.Abs(PrintUnits.Millimeters(line.Left, dpi) + x - 8) < .2, "and begins 8 mm from the edge of the paper");
        }

        // The preview and the print are the same picture, only the unreachable edge is missing.
        var records = new LabelCatalog(NativeCatalog.Load(ImportPlan.Create(Encoding.UTF8.GetBytes("""
            {"postcards":[{"id":"P000001","city":"Příliš žluťoučký kůň úpěl ďábelské ódy","germanName":"Böhmisch Aicha an der Straße","year":"1912"},{"id":"P000002","city":"Cvikov"},{"id":"P000003","germanName":"Zwickau"}]}
            """)).CatalogBytes)).Records;
        var source = new LabelPrintSource(new(LabelSettings.Default with { OffsetX = 5, OffsetY = 11, GapX = 1.5, GapY = .5, Width = 48 }), records);
        using (var print = AsPrinter(source.Page(0), dpi, 4, 6))
        using (var preview = PrintCanvas.Draw(source.Page(0), new((int)Math.Round(Px(210)), (int)Math.Round(Px(297))), Px(1)))
        {
            int dx = (int)Math.Round(Px(4)), dy = (int)Math.Round(Px(6));
            foreach (int i in (int[])[0, 1, 2])
            {
                var cell = source.Sheet.Cell(i);
                var there = new Rectangle((int)Px(cell.X + 1), (int)Px(cell.Y + 1), (int)Px(cell.Width - 2), (int)Px(cell.Height - 2));
                Rectangle inPreview = Ink(preview, there, Dark), inPrint = Ink(print, there with { X = there.X - dx, Y = there.Y - dy }, Dark);
                inPrint.Offset(dx, dy);
                Check(inPreview.Width > Px(8) && Math.Abs(inPreview.X - inPrint.X) <= 2 && Math.Abs(inPreview.Y - inPrint.Y) <= 2 && Math.Abs(inPreview.Right - inPrint.Right) <= 2 && Math.Abs(inPreview.Bottom - inPrint.Bottom) <= 2, $"label {i}: preview {inPreview}, print {inPrint}");
                // The text stays inside of the padding.
                Check(inPreview.Left >= Px(cell.X + 3.5) && inPreview.Right <= Px(cell.Right - 3.4) && inPreview.Bottom <= Px(cell.Bottom - 3.4), $"label {i} runs out: {inPreview}");
            }
            Check(Ink(preview, new((int)Px(source.Sheet.Cell(3).X + 5), (int)Px(16), (int)Px(38), (int)Px(15)), Dark).IsEmpty, "an unused label is empty");
        }
        Check(source.Shortened() == 1, "the long place is shortened and counted: " + source.Shortened());
        var texts = source.Page(0).Marks.OfType<TextMark>().Select(t => t.Text).ToArray();
        Check(texts.Take(2).SequenceEqual(["P000001", "1912"]) && texts.Count(t => t.EndsWith('…')) is 1 or 2 && texts.Contains("Zwickau"), string.Join('|', texts));
        // A bigger label of the same width gives the place two lines instead.
        Check(new LabelPrintSource(new(source.Sheet.Settings with { Height = 35, Rows = 3 }), records).Page(0).Marks.OfType<TextMark>().Count() > texts.Length, "a place in two lines");

        // What a printer does not reach.
        Check(PrintJob.Unreachable(test, [0], new(0, 0, 210, 297)) == (0, false), "a printer without margins loses nothing");
        Check(PrintJob.Unreachable(test, [0], new(3.4, 3.4, 203.2, 290.2)) == (0, true), "only the help for cutting is lost: the text begins behind the margin");
        Check(PrintJob.Unreachable(test, [0], OfficeArea) == (1, true), "the default padding of 3.5 mm ends before the margin of 4.23 mm, so a part of the first letter is lost");
        Check(PrintJob.Unreachable(LabelPrintSource.Test(new(LabelSettings.Default with { OffsetX = 1 })), [0], OfficeArea) == (0, true), "a shift of 1 mm helps; the top is right as it is");
        // The reported ink is the drawn one.
        foreach (var mark in test.Page(0).Marks.OfType<TextMark>().Take(3))
        {
            using var drawn = AsPrinter(new([mark]), dpi, 0, 0);
            var ink = Ink(drawn, new(0, 0, (int)Px(210), (int)Px(30)), c => c.GetBrightness() < .9f);
            Check(Math.Abs(ink.Left - Px(mark.Bounds.X)) <= 2 && Math.Abs(ink.Top - Px(mark.Bounds.Y)) <= 2 && Math.Abs(ink.Right - Px(mark.Bounds.Right)) <= 2 && Math.Abs(ink.Bottom - Px(mark.Bounds.Bottom)) <= 2, $"{mark.Text}: {ink} {mark.Bounds}");
        }
        var range = new PrinterSettings { PrintRange = PrintRange.SomePages, FromPage = 3, ToPage = 2 };
        Check(PrintJob.Pages(range, 5).SequenceEqual([1, 2]) && PrintJob.Pages(new(), 2).SequenceEqual([0, 1]), "chosen pages, also reversed");

        // The frames of a record: 148 × 105 mm, the picture inside in its proportions.
        using var wide = new Bitmap(1500, 1000);
        var page = new RecordPrintSource("P000001", ["ID: P000001", "Název", "Místo", "Rok: 1912"], [new("Líc", wide), new("Rub", null)]).Page(0);
        var frames = page.Marks.OfType<FrameMark>().Select(f => f.Bounds).ToArray();
        Check(frames.Length == 2 && frames.All(f => Math.Abs(f.X - 31) < 1e-9 && f.Width == 148 && f.Height == 105 && f.Bottom <= 287) && Math.Abs(frames[1].Y - frames[0].Bottom - 6) < 1e-9, "frames " + string.Join(' ', frames));
        var picture = page.Marks.OfType<PictureMark>().Single().Bounds;
        Check(Math.Abs(picture.Width / picture.Height - 1.5) < 1e-9 && picture.Width <= 147.6 + 1e-9 && picture.Height <= 104.6 + 1e-9 && Math.Max(picture.Width / 147.6, picture.Height / 104.6) > .9999, "picture " + picture);
        var tall = RecordPrintSource.Fit(700, 1100, new(0, 0, 148, 105));
        Check(Math.Abs(tall.Height - 104.6) < 1e-9 && Math.Abs(tall.X + tall.Width / 2 - 74) < 1e-9, "a tall picture is in the middle");
        Check(page.Marks.OfType<TextMark>().Any(t => t.Text == "Obrázek není k dispozici."), "the side without a picture says so");
        var crowded = new RecordPrintSource("x", [.. Enumerable.Repeat(new string('m', 300), 4)], [new("Líc", null), new("Rub", null)]).Page(0);
        Check(crowded.Marks.OfType<FrameMark>().All(f => f.Bounds.Bottom <= 297), "long texts do not push the pictures out");
    }

    // ---- The page ---------------------------------------------------------------------------------------------------------

    private static void PrintPageWork()
    {
        using var env = new Env();
        using var session = new Session(env, size: new(1280, 860));
        var view = session.View;
        var printer = new FakePrinter();
        view.PrintSteps = printer.Steps;
        session.Import(PrintExport(env, 100), "Tisk");
        var page = OpenPrintPage(session);

        // Everything is found: 100 labels on 3 pages.
        Check(page.SummaryText.Contains("100 záznamů, 100 štítků, 3 strany A4", StringComparison.Ordinal), page.SummaryText);
        Check(page.Canvas.ShowsPaper && Find<Label>(page, "ArchivistLabelPosition").Text == "Strana 1 z 3", "the first page");
        Check(!Find<FluentButton>(page, "ArchivistLabelPrevious").Enabled, "nothing before the first page");
        Press(page, "ArchivistLabelNext"); Press(page, "ArchivistLabelNext");
        Check(page.Page == 2 && !Find<FluentButton>(page, "ArchivistLabelNext").Enabled && page.Source!.OnPage(2).Count() == 12, "the last page");

        // Filters together, a reversed range, a bound without a number, nothing found.
        Type(page, "ArchivistLabelPlace", "lipa");
        Check(page.Found.Count == 25 && page.Page == 0 && page.SummaryText.Contains("1 strana", StringComparison.Ordinal), $"place {page.Found.Count}");
        Pick(page, "ArchivistLabelStatus", "Vytištěné");
        Check(page.Found.Count == 5, $"place and state {page.Found.Count}");
        Pick(page, "ArchivistLabelTag", "kostel");
        Check(string.Join(' ', page.Found.Select(r => r.Id)) == "P000060", "place, state and tag");
        Press(page, "ArchivistLabelClearFilter");
        Type(page, "ArchivistLabelFrom", "20"); Type(page, "ArchivistLabelTo", "P000011");
        Check(page.Found.Count == 10 && page.HintText.Contains("11 až 20", StringComparison.Ordinal), page.HintText);
        Type(page, "ArchivistLabelTo", "abc");
        Check(page.Found.Count == 0 && page.Source == null && Find<FluentTextBox>(page, "ArchivistLabelTo").InvalidInput && page.HintText.Contains("chybí číslo", StringComparison.Ordinal), "a bound without a number");
        Check(!page.Canvas.ShowsPaper && page.Canvas.Message.StartsWith("Žádné štítky k tisku", StringComparison.Ordinal) && !Find<FluentButton>(page, "ArchivistLabelPrintButton").Enabled, "an empty choice cannot be printed");
        Press(page, "ArchivistLabelClearFilter");
        Check(page.Found.Count == 100 && page.HintText.Length == 0, "filters are off");

        // Checked records are printed also when a filter hides them, in the order of their numbers.
        Type(page, "ArchivistLabelFrom", "50"); Type(page, "ArchivistLabelTo", "51");
        Press(page, "ArchivistLabelAll");
        Type(page, "ArchivistLabelFrom", "7"); Type(page, "ArchivistLabelTo", "8");
        page.Toggle(0);
        Check(page.Source!.Records.Select(r => r.Id).SequenceEqual(["P000007", "P000050", "P000051"]), "checked records");
        Check(Find<Label>(page, "ArchivistLabelCounts").Text == "Odpovídá 2 záznamy, zaškrtnuto 3 (z toho skryto filtrem 2).", Find<Label>(page, "ArchivistLabelCounts").Text);
        Press(page, "ArchivistLabelInvert");
        Check(page.Source.Records.Select(r => r.Id).SequenceEqual(["P000008", "P000050", "P000051"]), "inverted");
        page.SetZoom(LabelPrintView.Zoom.Label);
        Check(Find<Label>(page, "ArchivistLabelPosition").Text == "Štítek 1 z 3" && page.Canvas.AccessibleName!.Contains("P000008", StringComparison.Ordinal), "one label");
        Press(page, "ArchivistLabelNext");
        Check(page.Canvas.AccessibleName!.Contains("P000050", StringComparison.Ordinal), page.Canvas.AccessibleName);
        page.SetZoom(LabelPrintView.Zoom.Actual);
        Check(Math.Abs(page.Canvas.AutoScrollMinSize.Width - 28 * session.Shell.DeviceDpi / 96.0 - PrintUnits.Pixels(210, session.Shell.DeviceDpi)) < 3, "the real size");
        page.SetZoom(LabelPrintView.Zoom.Page);
        Press(page, "ArchivistLabelNone"); Press(page, "ArchivistLabelClearFilter");
        Check(page.Source!.Records.Count == 100, "without checked records the filter counts");

        // The list: space checks, a chosen record shows its page.
        var list = Find<ListBox>(page, "ArchivistLabelList");
        list.SelectedIndex = 60; Application.DoEvents();
        Check(page.Page == 1, "the page of the chosen record");
        Check(list.Items[9]!.ToString() == "P000010, Jablonné v Podještědí, vytištěno", "accessible row " + list.Items[9]);

        // Settings: the preview follows at once, a bad value is named and nothing can be printed.
        var tabs = Find<FluentTabControl>(page, "ArchivistLabelTabs");
        tabs.SelectedIndex = 1; Application.DoEvents();
        Check(Find<FluentTextBox>(page, "ArchivistLabelWidth").Text == "48,5" && !page.SettingsDirty, "stored settings");
        string disk = Snapshot(env.Module);
        Find<FluentTextBox>(page, "ArchivistLabelRows").Text = "5";
        Check(page.SettingsDirty && page.Source!.PageCount == 5 && page.SummaryText.Contains("5 stran", StringComparison.Ordinal), page.SummaryText);
        foreach (var (name, value, reason) in new[] { ("ArchivistLabelWidth", "60", "nevejdou na šířku A4"), ("ArchivistLabelHeight", "abc", "zadejte číslo"), ("ArchivistLabelColumns", "2,5", "zadejte celé číslo"), ("ArchivistLabelPadding", "15", "nenechává"), ("ArchivistLabelGapX", "-1", "záporná") })
        {
            var box = Find<FluentTextBox>(page, name);
            string before = box.Text;
            if (name == "ArchivistLabelPadding") Find<FluentTextBox>(page, "ArchivistLabelWidth").Text = "34,9";
            box.Text = value;
            Check(box.InvalidInput && page.ProblemText.Contains(name == "ArchivistLabelPadding" ? "Vnitřní okraj" : reason, StringComparison.Ordinal), $"{name}: {page.ProblemText}");
            Check(page.Source == null && !page.Canvas.ShowsPaper && !Find<FluentButton>(page, "ArchivistLabelPrintButton").Enabled && !Find<FluentButton>(page, "ArchivistLabelTest").Enabled && !Find<FluentButton>(page, "ArchivistLabelSave").Enabled, name + " blocks the print and the save");
            box.Text = before;
            Find<FluentTextBox>(page, "ArchivistLabelWidth").Text = "48,5";
            Check(page.Source != null, name + " is good again");
        }
        Press(page, "ArchivistLabelRevert");
        Check(!page.SettingsDirty && page.Source!.PageCount == 3, "reverted");
        Check(disk == Snapshot(env.Module), "a draft writes nothing");

        // Saved by the user, kept in the catalogue with everything else.
        Find<FluentTextBox>(page, "ArchivistLabelRows").Text = "10"; Find<FluentTextBox>(page, "ArchivistLabelHeight").Text = "26.5"; Find<FluentToggle>(page, "ArchivistLabelCutMarks").Checked = false;
        Press(page, "ArchivistLabelSave"); session.Settle();
        Check(!page.SettingsDirty && view.StateText.Contains("nastavení tisku uloženo", StringComparison.Ordinal), view.StateText);
        var stored = view.Store.Open("Tisk").Catalog.Catalog["printSettings"]!;
        Check(StrictJson.Text(stored["future"]) == "zůstává" && stored["labels"]!["rows"]!.ToJsonString() == "10" && stored["labels"]!["labelHmm"]!.ToJsonString() == "26.5" && stored["labels"]!["labelWmm"]!.ToJsonString() == "48.5" && stored["labels"]!["showCutMarks"]!.ToJsonString() == "false", stored.ToJsonString());
        Check(printer.Asked == 0, "no printer was needed");
    }

    private static void PrintDrafts()
    {
        using var env = new Env();
        string other;
        using (var session = new Session(env, size: new(1280, 860)))
        {
            var view = session.View;
            session.Import(PrintExport(env, 12), "První");
            other = env.Copy("typical.json");
            session.Import(other, "Druhý");
            session.Await(view.Open("První"));

            // A draft of a record is decided before the page opens.
            view.StartEdit();
            Find<TextBox>(view.Editor, "ArchivistEdit.title").Text = "Rozepsaný název";
            var stay = Answers(session, On<UnsavedDialog>(d => d.DialogResult = DialogResult.Cancel));
            session.Await(view.NavigateGuarded(ArchivistWorkspace.Place.Labels)); stay();
            Check(view.Shown == ArchivistWorkspace.Place.Catalog && view.Editing, "the draft stays");
            var drop = Answers(session, On<UnsavedDialog>(d => d.DialogResult = DialogResult.No));
            session.Await(view.NavigateGuarded(ArchivistWorkspace.Place.Labels)); drop();
            var page = view.PrintPage;

            // Unsaved settings wait for the user on another page and through another save.
            Find<FluentTextBox>(page, "ArchivistLabelRows").Text = "7";
            view.Navigate(ArchivistWorkspace.Place.Tags); view.Navigate(ArchivistWorkspace.Place.Catalog); view.Navigate(ArchivistWorkspace.Place.Labels);
            Check(page.SettingsDirty && Find<FluentTextBox>(page, "ArchivistLabelRows").Text == "7", "the draft of the settings waits");
            session.Await(view.SetPrinted(["P000003"], true));
            Check(page.SettingsDirty && Find<FluentTextBox>(page, "ArchivistLabelRows").Text == "7" && page.Found.Single(r => r.Id == "P000003").Printed, "and survives another change of the catalogue");
            Check(!view.TryFreeze(), "a restore of the application would lose the draft");

            // Another catalogue would lose it, so the user decides.
            stay = Answers(session, On<UnsavedDialog>(d => d.DialogResult = DialogResult.Cancel));
            session.Await(view.Open("Druhý"));
            Check(stay().Contains("Nastavení tisku štítků", StringComparison.Ordinal) && view.Catalog!.Name == "První" && page.SettingsDirty, "the catalogue stays");
            var save = Answers(session, On<UnsavedDialog>(d => d.DialogResult = DialogResult.Yes));
            session.Await(view.Open("Druhý")); save();
            Check(view.Catalog!.Name == "Druhý" && view.Store.Open("První").Catalog.Catalog["printSettings"]!["labels"]!["rows"]!.ToJsonString() == "7", "saved, then opened");
            OpenPrintPage(session);
            Check(!page.SettingsDirty && Find<FluentTextBox>(page, "ArchivistLabelRows").Text == "11" && page.Found.Count == 6 && page.SummaryText.Contains("6 záznamů", StringComparison.Ordinal), "the other catalogue has its own settings");

            // Settings with an error cannot be saved; the close waits and shows them.
            Find<FluentTextBox>(page, "ArchivistLabelWidth").Text = "xx";
            view.Navigate(ArchivistWorkspace.Place.Catalog);
            save = Answers(session, On<UnsavedDialog>(d => d.DialogResult = DialogResult.Yes));
            var closing = view.PrepareCloseAsync();
            Pump(() => closing.IsCompleted); save();
            Check(closing.Result != null && view.Shown == ArchivistWorkspace.Place.Labels && Find<FluentTabControl>(page, "ArchivistLabelTabs").SelectedIndex == 1, "the error is shown");
            drop = Answers(session, On<UnsavedDialog>(d => d.DialogResult = DialogResult.No));
            closing = view.PrepareCloseAsync();
            Pump(() => closing.IsCompleted); drop();
            Check(closing.Result == null && !page.SettingsDirty, "thrown away");
            session.Await(view.Open("První"));
        }
        using (var session = new Session(env, size: new(1280, 860)))
        {
            Pump(() => session.View.Catalog?.Name == "První");
            var page = OpenPrintPage(session);
            Check(Find<FluentTextBox>(page, "ArchivistLabelRows").Text == "7" && page.Source!.PageCount == 1 && page.Found.Single(r => r.Id == "P000003").Printed, "everything is there after a restart");
        }
    }

    private static void PrintAndState()
    {
        using var env = new Env();
        using var session = new Session(env, size: new(1280, 860));
        var view = session.View;
        var printer = new FakePrinter();
        view.PrintSteps = printer.Steps;
        session.Import(PrintExport(env, 100), "Tisk");
        var page = OpenPrintPage(session);
        string before = Snapshot(env.Module);
        int Marked() => view.Store.Open("Tisk").Catalog.Items.Count(i => StrictJson.Text(i.Raw["label"]?["status"]) == "printed");

        // Given up in the dialog of the printer, then an unavailable printer, then a canceled job.
        printer.GiveUp = true;
        session.Await(view.PrintLabels());
        Check(view.NoticeText == "Tisk byl zrušen, nic se neodeslalo." && !page.AsksForConfirmation, "given up: " + view.NoticeText);
        printer.GiveUp = false; printer.Failure = new InvalidOperationException("Tiskárna „Testovací tiskárna“ není dostupná.");
        session.Await(view.PrintLabels());
        Check(view.NoticeText == "Tiskárna „Testovací tiskárna“ není dostupná." && !page.AsksForConfirmation && !view.Busy, "unavailable: " + view.NoticeText);
        view.PrintSteps = printer.Steps with { Send = (_, _, _, _) => new(false, []) };
        session.Await(view.PrintLabels());
        Check(view.NoticeText == "Tisk byl zrušen. Stav štítků se nezměnil." && !page.AsksForConfirmation, "canceled by the driver: " + view.NoticeText);
        view.PrintSteps = printer.Steps with { Ask = (_, _) => throw new InvalidOperationException("Ve Windows není nainstalovaná žádná tiskárna.") };
        session.Await(view.PrintLabels());
        Check(view.NoticeText == "Ve Windows není nainstalovaná žádná tiskárna.", "no printer: " + view.NoticeText);
        Check(printer.Jobs.Count == 0 && before == Snapshot(env.Module), "nothing was sent and nothing changed");

        // The user stops a running job.
        using (var reached = new ManualResetEventSlim())
        using (var go = new ManualResetEventSlim())
        {
            printer.Failure = null;
            printer.Meanwhile = () => { reached.Set(); go.Wait(); };
            view.PrintSteps = printer.Steps;
            var job = view.PrintLabels();
            Pump(() => reached.IsSet);
            Check(view.Busy && !Find<FluentButton>(page, "ArchivistLabelPrintButton").Enabled, "busy");
            Pump(() => Find<FluentButton>(view, "ArchivistStop").Visible);
            Press(view, "ArchivistStop"); go.Set();
            session.Await(job);
            Check(printer.Jobs.Count == 0 && !page.AsksForConfirmation && view.NoticeText!.StartsWith("Operace byla zrušena", StringComparison.Ordinal), "stopped: " + view.NoticeText);
            printer.Meanwhile = null;
        }

        // A printer with wide margins: the user knows before anything is sent.
        printer.Area = new(12.7, 12.7, 184, 271);
        var no = Answers(session, No);
        session.Await(view.PrintLabels());
        string told = no();
        Check(told.Contains("3 strany mají text nebo obrázek mimo oblast", StringComparison.Ordinal) && told.Contains("vlevo 12,7 mm", StringComparison.Ordinal) && printer.Jobs.Count == 0, told);
        printer.Area = OfficeArea;

        // Sent: the state waits for the word of the user.
        printer.Range = (3, 2);
        session.Await(view.PrintLabels());
        Check(printer.Jobs is [var (_, pages)] && pages.SequenceEqual([1, 2]), "the chosen pages");
        Check(page.AsksForConfirmation && Find<Label>(page, "ArchivistLabelSentText").Text.Contains("56 štítků, 2 strany", StringComparison.Ordinal) && Find<FluentButton>(page, "ArchivistLabelConfirm").Text == "Označit jako vytištěné (56)", Find<Label>(page, "ArchivistLabelSentText").Text);
        Check(before == Snapshot(env.Module) && Marked() == 10, "a sent job is no printed paper");
        Press(page, "ArchivistLabelLeave");
        Check(!page.AsksForConfirmation && before == Snapshot(env.Module), "left as it is");

        var original = view.Catalog!.Catalog.Catalog.DeepClone();
        session.Await(view.PrintLabels());
        view.ShowOverride = _ => throw new InvalidOperationException("a second question");
        Press(page, "ArchivistLabelConfirm"); session.Settle();
        Check(!page.AsksForConfirmation && Marked() == 4 + 56, $"marked {Marked()}");
        var now = view.Store.Open("Tisk").Catalog.Catalog.DeepClone();
        foreach (var root in (JsonNode[])[original, now]) foreach (var record in root["postcards"]!.AsArray()) record!.AsObject().Remove("label");
        Check(StrictJson.Identical(original, now), "nothing but the state changed");

        // One record by itself is not asked about, several are, with the exact numbers.
        printer.Range = null;
        var list = Find<ListBox>(page, "ArchivistLabelList");
        list.SelectedIndex = 0; Application.DoEvents();
        Check(Find<FluentButton>(page, "ArchivistLabelMark").Text == "Označit vytištěné P000001", "the button names the record");
        Press(page, "ArchivistLabelMark"); session.Settle();
        Check(Marked() == 61 && page.Found[0].Printed && list.SelectedIndex == 0, "one is marked");
        Press(page, "ArchivistLabelUnmark"); session.Settle();
        Check(Marked() == 60 && !page.Found[0].Printed, "and unmarked");
        Check(!view.Store.Open("Tisk").Catalog.Items.First().Raw.ContainsKey("label"), "without a trace");

        Type(page, "ArchivistLabelFrom", "1"); Type(page, "ArchivistLabelTo", "45");
        Press(page, "ArchivistLabelAll");
        before = Snapshot(env.Module);
        no = Answers(session, No);
        Press(page, "ArchivistLabelMark"); session.Settle();
        told = no();
        Check(told.Contains("Vybráno: 45 záznamů", StringComparison.Ordinal) && told.Contains("Jako vytištěné se označí 45 záznamů.", StringComparison.Ordinal) && told.Contains("Z toho 5 záznamů už označení má", StringComparison.Ordinal) && before == Snapshot(env.Module), told);
        var yes = Answers(session, Yes);
        Press(page, "ArchivistLabelUnmark"); session.Settle();
        told = yes();
        Check(told.Contains("Označení ztratí 5 záznamů.", StringComparison.Ordinal) && told.Contains("40 záznamů označení nemá", StringComparison.Ordinal) && Marked() == 55, told + Marked());
        Check(page.Targets().Count <= 1 && Find<Label>(page, "ArchivistLabelCounts").Text == "Odpovídá 45 záznamů.", "nothing stays checked");

        // Somebody else changed the catalogue: the change is refused as a whole.
        view.Store.Commit(view.Store.Open("Tisk"), c => c.SetPrinted(["P000002"], true, DateTimeOffset.UtcNow));
        before = Snapshot(env.Module);
        list.SelectedIndex = 4; Application.DoEvents();
        Press(page, "ArchivistLabelMark"); session.Settle();
        Check(view.NoticeText != null && before == Snapshot(env.Module), "an outside change: " + view.NoticeText);

        // The test page asks for nothing afterwards.
        view.ShowOverride = null;
        session.Await(view.PrintTestPage());
        Check(printer.Jobs[^1].Source is LabelPrintSource { Records.Count: 44 } && view.NoticeText!.Contains("100 mm", StringComparison.Ordinal) && !page.AsksForConfirmation, "test page " + view.NoticeText);
    }

    private static void PrintRecordWork()
    {
        using var env = new Env();
        using var session = new Session(env, size: new(1280, 860));
        var view = session.View;
        var printer = new FakePrinter { Area = OfficeArea };
        view.PrintSteps = printer.Steps;
        session.Import(PrintExport(env, 6, images: true), "Obrázky");
        string media = Path.Combine(env.Root, "media");
        Scan(Path.Combine(media, "P000001_front.jpg"), 3400, 2300, Color.Bisque); Scan(Path.Combine(media, "P000001_back.jpg"), 900, 1400, Color.Beige);
        Scan(Path.Combine(media, "P000002_front.jpg"), 1200, 800, Color.Linen);
        File.WriteAllBytes(Path.Combine(media, "P000003_front.jpg"), File.ReadAllBytes(Path.Combine(media, "P000001_front.jpg"))[..60_000]);
        Scan(Path.Combine(media, "P000003_back.jpg"), 1000, 700, Color.Ivory);
        view.Store.SetMediaFolder("Obrázky", media);
        string catalogs = Held(env), originals = Snapshot(media), catalog = Snapshot(catalogs);

        Func<string> Open(string id, Action<RecordPrintDialog> drive)
        {
            view.Pick(id); Application.DoEvents();
            var done = Answers(session, On<RecordPrintDialog>(d => { Pump(() => d.Loading.IsCompleted); drive(d); Pump(() => !view.Busy); }));
            Press(view, "ArchivistPrintRecord");
            session.Settle();
            return done;
        }

        // The front and the back with their resolution in the print, sent from the originals and not from the gallery.
        Open("P000001", d =>
        {
            Check(d.FrontText == "Líc: originál 3 400 × 2 300 bodů, v tisku 147,6 × 99,8 mm, 585 DPI".Replace(" 400", "\u00A0400", StringComparison.Ordinal).Replace(" 300", "\u00A0300", StringComparison.Ordinal), d.FrontText);
            Check(d.BackText.Contains("67,2 × 104,6 mm", StringComparison.Ordinal), d.BackText);
            Check(d.Canvas.ShowsPaper && d.Source!.Page(0).Marks.OfType<PictureMark>().Select(p => p.Picture.Width).SequenceEqual([3400, 900]), "original points");
            Press(d, "ArchivistRecordPrint");
            Pump(() => !view.Busy && d.StateText.StartsWith("Odesláno", StringComparison.Ordinal));
            Check(d.StateText == "Odesláno do fronty tiskárny „Testovací tiskárna“.", d.StateText);
            Check(printer.Jobs is [(RecordPrintSource, [0])], "one page");

            printer.GiveUp = true; Press(d, "ArchivistRecordPrint"); Pump(() => d.StateText.Contains("zrušen", StringComparison.Ordinal)); printer.GiveUp = false;
            printer.Failure = new InvalidOperationException("Tiskárna tisk odmítla."); Press(d, "ArchivistRecordPrint");
            Pump(() => d.StateText == "Tiskárna tisk odmítla." && Find<FluentButton>(d, "ArchivistRecordPrint").Enabled); printer.Failure = null;
            Check(printer.Jobs.Count == 1, "a refused print is no print");
        })();
        var texts = ((RecordPrintSource)printer.Jobs[0].Source);
        Check(RecordPrintDialog.LinesOf(view.Catalog!.Catalog.Items.First()).SequenceEqual(["ID: P000001", "Pohlednice 1", "Rok: 1896"]), "description");
        Check(RecordPrintDialog.LinesOf(new(JsonNode.Parse("""{"id":"P1","title":" ","year":"cca 1912","location":{"city":"Cvikov","countryCode":"CZ"}}""")!.AsObject())).SequenceEqual(["ID: P1", "Cvikov, CZ", "Rok: cca 1912"]), "a place from its parts");

        // Without a back: said before the print, the frame stays with a note as in 1.7.0.
        Open("P000002", d =>
        {
            Check(d.BackText == "Rub: záznam ho nemá uložený" && Find<FluentButton>(d, "ArchivistRecordPrint").Enabled, d.BackText);
            Check(d.Source!.Page(0).Marks.OfType<PictureMark>().Count() == 1 && d.Source.Page(0).Marks.OfType<FrameMark>().Count() == 2, "one picture in two frames");
        })();
        // A damaged front is a concrete problem before the print.
        Open("P000003", d => Check(d.FrontText.StartsWith("Líc: Soubor obrázku je poškozený nebo neúplný.", StringComparison.Ordinal) && d.BackText.Contains("DPI", StringComparison.Ordinal) && Find<FluentButton>(d, "ArchivistRecordPrint").Enabled, d.FrontText))();
        // Both files are missing: nothing to print.
        Open("P000004", d =>
        {
            Check(d.FrontText.StartsWith("Líc: Soubor obrázku nebyl nalezen.", StringComparison.Ordinal) && d.BackText.StartsWith("Rub: Soubor obrázku nebyl nalezen.", StringComparison.Ordinal), d.FrontText + d.BackText);
            Check(!d.Canvas.ShowsPaper && !Find<FluentButton>(d, "ArchivistRecordPrint").Enabled, "the print is off");
        })();
        view.Pick("P000005"); Application.DoEvents();
        Check(!Find<FluentButton>(view, "ArchivistPrintRecord").Visible, "a record without pictures has no print of them");

        // Closed while it is loading, and while it is printing.
        view.Pick("P000001"); Application.DoEvents();
        var closed = Answers(session, On<RecordPrintDialog>(d => d.Close()));
        Press(view, "ArchivistPrintRecord"); closed();
        using (var reached = new ManualResetEventSlim())
        using (var go = new ManualResetEventSlim())
        {
            printer.Meanwhile = () => { reached.Set(); go.Wait(); };
            Open("P000001", d => { Press(d, "ArchivistRecordPrint"); Pump(() => reached.IsSet); d.Close(); Check(!d.IsDisposed, "it waits for the print"); go.Set(); Pump(() => d.IsDisposed || !d.Visible); })();
            printer.Meanwhile = null;
        }
        Check(originals == Snapshot(media), "SHA-256 of the originals");
        foreach (string file in Directory.GetFiles(media)) using (File.Open(file, FileMode.Open, FileAccess.ReadWrite, FileShare.None)) { } // nothing keeps them open
        Check(catalog == Snapshot(catalogs), "a print of a record changes nothing in the catalogue");
        _ = texts;
    }

    /// <summary>The whole way through the printing of Windows into a file. It proves the job and its size, not the paper.</summary>
    private sealed class Immediately(Action<double> report) : IProgress<double> { public void Report(double value) => report(value); }

    private static void PrintIntoFile()
    {
        if (!PrinterSettings.InstalledPrinters.Cast<string>().Contains(PdfPrinter)) { Console.WriteLine($"  [NOT RUN] {PdfPrinter} is not installed"); return; }
        using var env = new Env();
        string folder = _screenshots ?? env.Root;
        Directory.CreateDirectory(folder);
        PrinterSettings Into(string name)
        {
            string path = Path.Combine(folder, name);
            File.Delete(path);
            return new() { PrinterName = PdfPrinter, PrintToFile = true, PrintFileName = path };
        }
        static void Arrived(PrinterSettings printer)
        {
            // The queue writes the file after the job was accepted.
            var watch = Stopwatch.StartNew();
            bool whole = false;
            while (!whole && watch.Elapsed < TimeSpan.FromSeconds(30))
            {
                try { whole = File.Exists(printer.PrintFileName) && Encoding.Latin1.GetString(File.ReadAllBytes(printer.PrintFileName)).TrimEnd().EndsWith("%%EOF", StringComparison.Ordinal); } catch (IOException) { }
                if (!whole) Thread.Sleep(50);
            }
            Check(whole, "no file " + Path.GetFileName(printer.PrintFileName));
        }

        var page = Into("ar06c-zkusebni-strana.pdf");
        var area = PrintJob.PrintableArea(page);
        Check(area is { X: >= 0, Y: >= 0, Width: > 150 and < 211, Height: > 200 and < 298 }, "the reach of the printer " + area);
        Check(PrintJob.Send(LabelPrintSource.Test(new(LabelSettings.Default)), page, CancellationToken.None) is { Sent: true, Pages: [0] }, "the test page");
        Arrived(page);

        var labels = new LabelCatalog(NativeCatalog.Load(ImportPlan.Create(File.ReadAllBytes(PrintExport(env, 100))).CatalogBytes));
        var some = Into("ar06c-stitky.pdf");
        (some.PrintRange, some.FromPage, some.ToPage) = (PrintRange.SomePages, 2, 3);
        Check(PrintJob.Send(new LabelPrintSource(new(labels.Settings), labels.Records), some, CancellationToken.None) is { Sent: true, Pages: [1, 2] }, "two pages of three");
        Arrived(some);

        using var front = new Bitmap(1800, 1200);
        using (var g = Graphics.FromImage(front)) { g.Clear(Color.Bisque); g.FillRectangle(Brushes.SteelBlue, 100, 100, 1600, 1000); }
        var record = Into("ar06c-zaznam.pdf");
        Check(PrintJob.Send(new RecordPrintSource("P000001", ["ID: P000001", "Příliš žluťoučký kůň"], [new("Líc", front), new("Rub", null)]), record, CancellationToken.None).Sent, "a record");
        Arrived(record);

        // AR06C-RV-04: a cancellation after the last page comes too late. The paper will be there, so the job is not called canceled.
        using (var late = new CancellationTokenSource())
        {
            var sent = Into("ar06c-pozdni-zruseni.pdf");
            Check(PrintJob.Send(LabelPrintSource.Test(new(LabelSettings.Default)), sent, late.Token, new Immediately(_ => late.Cancel())) is { Sent: true, Pages: [0] } && late.IsCancellationRequested, "a late cancellation");
            Arrived(sent);
        }

        // A canceled job ends without a page and without a confirmation.
        using var stop = new CancellationTokenSource(); stop.Cancel();
        bool canceled = false;
        try { PrintJob.Send(LabelPrintSource.Test(new(LabelSettings.Default)), Into("ar06c-zruseno.pdf"), stop.Token); } catch (OperationCanceledException) { canceled = true; }
        Check(canceled, "canceled");
        Thread.Sleep(300);
        File.Delete(Path.Combine(folder, "ar06c-zruseno.pdf"));
        // A printer that does not exist.
        string refusal = "";
        try { PrintJob.PrintableArea(new() { PrinterName = "Neexistující" }); } catch (InvalidOperationException error) { refusal = error.Message; }
        Check(refusal == "Tiskárna „Neexistující“ není dostupná.", refusal);
        refusal = "";
        try { PrintJob.Send(LabelPrintSource.Test(new(LabelSettings.Default)), new() { PrinterName = "Neexistující" }, CancellationToken.None); } catch (InvalidOperationException error) { refusal = error.Message; }
        Check(refusal == "Tiskárna „Neexistující“ není dostupná.", refusal);
    }

    private static void PrintPerformance()
    {
        using var env = new Env();
        using var session = new Session(env, size: new(1280, 860));
        session.Import(PrintExport(env, 3000), "Tisk3k");
        var watch = Stopwatch.StartNew();
        var page = OpenPrintPage(session);
        page.Canvas.Refresh();
        long open = watch.ElapsedMilliseconds;
        Check(page.Source!.PageCount == 69 && page.SummaryText.Contains("69 stran", StringComparison.Ordinal), page.SummaryText);
        GC.Collect(); GC.WaitForPendingFinalizers(); GC.Collect();
        long memory = GC.GetTotalMemory(true);
        int drawn = page.Canvas.Drawn;
        watch.Restart();
        for (int i = 0; i < 68; i++) { page.Turn(1); page.Canvas.Refresh(); }
        long turning = watch.ElapsedMilliseconds;
        GC.Collect(); GC.WaitForPendingFinalizers(); GC.Collect();
        long grown = (GC.GetTotalMemory(true) - memory) / 1024;
        Check(page.Page == 68 && page.Canvas.Drawn - drawn == 68, "every page is drawn when it is turned to, and only then");
        watch.Restart();
        Type(page, "ArchivistLabelPlace", "bor"); page.Canvas.Refresh();
        long filter = watch.ElapsedMilliseconds;
        watch.Restart();
        Find<FluentTextBox>(page, "ArchivistLabelHeight").Text = "20"; page.Canvas.Refresh();
        long setting = watch.ElapsedMilliseconds;
        Console.WriteLine($"  [PERF AR-06C] 3 000 records: open {open} ms, a page {turning / 68.0:F1} ms, filter {filter} ms, changed size {setting} ms, memory after 69 pages +{grown} KiB");
        Check(open < 2000 && turning / 68 < 250 && filter < 700 && setting < 700 && grown < 8192, "too slow or too much memory");
        page.RevertSettings();
    }

    private static void PrintLayoutAndScreenshots()
    {
        using var env = new Env();
        using var session = new Session(env, size: new(1280, 860));
        var view = session.View;
        var printer = new FakePrinter { Area = OfficeArea };
        view.PrintSteps = printer.Steps;
        session.Import(PrintExport(env, 130, images: true), "Pohlednice Českolipska");
        string media = Path.Combine(env.Root, "media");
        Scan(Path.Combine(media, "P000001_front.jpg"), 1700, 1150, Color.Bisque); Scan(Path.Combine(media, "P000001_back.jpg"), 1700, 1150, Color.Beige);
        Scan(Path.Combine(media, "P000002_front.jpg"), 1100, 1600, Color.Linen);
        view.Store.SetMediaFolder("Pohlednice Českolipska", media);
        var page = OpenPrintPage(session);
        page.Toggle(1); page.Toggle(3);
        Find<ListBox>(page, "ArchivistLabelList").SelectedIndex = 3;
        session.Await(view.PrintLabels());
        Press(page, "ArchivistLabelNone");

        void Snap(string name, Form target) => Capture(target, Path.GetFileNameWithoutExtension(name));
        // Everything that can be pressed or read has to lie inside of its parents.
        void Inside(Control root, string where)
        {
            foreach (var control in All(root).Where(c => c.Visible && c is FluentButton or FluentTextBox or FluentComboBox or FluentToggle or Label { Text.Length: > 0 }))
            {
                bool scrolls = false;
                for (var up = control.Parent; up != null && up != root.Parent; up = up.Parent) scrolls |= up is ScrollableControl { AutoScroll: true };
                var bounds = root.RectangleToClient(control.RectangleToScreen(control.ClientRectangle));
                Check(bounds.Left >= 0 && bounds.Right <= root.ClientSize.Width + 1 && (scrolls || bounds.Top >= 0 && bounds.Bottom <= root.ClientSize.Height + 1), $"{where}: {control.Name} {control.Text} {bounds} of {root.ClientSize}");
                if (control is FluentButton button) Check(TextRenderer.MeasureText(button.Text, button.Font).Width <= button.Width + 2, $"{where}: the text of {button.Name} '{button.Text}' is cut");
            }
        }

        var tabs = Find<FluentTabControl>(page, "ArchivistLabelTabs");
        foreach (bool dark in new[] { true, false })
        {
            string theme = dark ? "dark" : "light";
            session.Shell.SetTheme(dark ? HubTheme.Dark : HubTheme.Light);
            foreach (var size in new[] { new Size(1280, 860), new Size(840, 600) })
            {
                session.Shell.Size = size; Application.DoEvents();
                bool narrow = size.Width < 1000;
                Check(page.IsNarrow == narrow && tabs.TabCount == (narrow ? 3 : 2), $"{size}: {tabs.TabCount} tabs");
                for (int tab = 0; tab < tabs.TabCount; tab++)
                {
                    tabs.SelectedIndex = tab; Application.DoEvents();
                    if (tab == 1) foreach (var caption in All(page).OfType<Label>().Where(l => l.Visible && l.Text is "Řádkování" or "Velikost (b.)")) Check(caption.Height < 2 * caption.Font.Height, caption.Text + " wraps");
                    string name = tab switch { 0 => "vyber", 1 => "nastaveni", _ => "nahled" };
                    Inside(page, $"{theme} {size} {name}");
                    if (tab != 1 || narrow) Check(tab == 1 || !narrow || Find<ListBox>(page, "ArchivistLabelList").Height > 60 || tab == 2, "the list has room");
                    Snap($"ar06c-{name}-{theme}-{size.Width}x{size.Height}.png", session.Shell);
                }
                Check(page.Canvas.Parent != null && (!narrow || page.Canvas.Height > 150), $"the preview has room {page.Canvas.Size}");
                // The paper is white and the ink black in both themes.
                if (tabs.SelectedIndex == tabs.TabCount - 1 || !narrow)
                {
                    using var image = new Bitmap(page.Canvas.Width, page.Canvas.Height);
                    page.Canvas.DrawToBitmap(image, page.Canvas.ClientRectangle);
                    int white = 0, black = 0;
                    for (int y = 0; y < image.Height; y++) for (int x = 0; x < image.Width; x++) { var c = image.GetPixel(x, y); if (c.ToArgb() == Color.White.ToArgb()) white++; else if (c.GetBrightness() < .35f && x > image.Width / 2 - image.Height / 4 && x < image.Width / 2 + image.Height / 4) black++; }
                    Check(white > image.Height * image.Height * .2 && (narrow || black > 100), $"white paper {white}, black ink {black} on {image.Size}");
                }
            }
            // An ID without room: the reason stands by the preview and by the settings.
            Find<FluentTextBox>(page, "ArchivistLabelIdSize").Text = "36";
            foreach (var size in new[] { new Size(840, 600), new Size(1280, 860) })
            {
                session.Shell.Size = size; Application.DoEvents();
                foreach (int tab in size.Width < 1000 ? (int[])[1, 2] : [1])
                {
                    tabs.SelectedIndex = tab; Application.DoEvents();
                    Check(page.Source == null && page.Canvas.Message.Contains("na 130 štítků", StringComparison.Ordinal), page.Canvas.Message);
                    Inside(page, $"{theme} {size} ID");
                    Snap($"ar06c-id-{(tab == 2 ? "nahled" : "nastaveni")}-{theme}-{size.Width}x{size.Height}.png", session.Shell);
                }
            }
            page.RevertSettings();
            session.Shell.Size = new(1280, 860);
            tabs.SelectedIndex = 1;
            Find<FluentTextBox>(page, "ArchivistLabelWidth").Text = "61"; Application.DoEvents();
            Inside(page, theme + " error");
            Snap($"ar06c-chyba-{theme}-1280x860.png", session.Shell);
            page.RevertSettings();
            tabs.SelectedIndex = 0;
            page.SetZoom(LabelPrintView.Zoom.Label); Application.DoEvents();
            Snap($"ar06c-stitek-{theme}-1280x860.png", session.Shell);
            page.SetZoom(LabelPrintView.Zoom.Actual); Application.DoEvents();
            Snap($"ar06c-100procent-{theme}-1280x860.png", session.Shell);
            page.SetZoom(LabelPrintView.Zoom.Page);

            foreach (var (id, size) in new[] { ("P000001", Size.Empty), ("P000002", new Size(560, 560)) })
            {
                view.Navigate(ArchivistWorkspace.Place.Catalog);
                view.Pick(id); Application.DoEvents();
                if (id == "P000001") { Inside(view, theme + " detail"); Snap($"ar06c-detail-{theme}-1280x860.png", session.Shell); }
                var seen = Answers(session, On<RecordPrintDialog>(d =>
                {
                    Pump(() => d.Loading.IsCompleted);
                    if (!size.IsEmpty) d.Size = size;
                    Application.DoEvents();
                    Inside(d, $"{theme} record {id}");
                    Snap($"ar06c-zaznam-{id}-{theme}.png", d);
                }));
                view.PrintRecord(id); seen();
            }
            OpenPrintPage(session);
        }
        if (_screenshots != null)
        {
            // The sheet to be measured by the user, in the resolution of a printer.
            using var paper = AsPrinter(LabelPrintSource.Test(new(LabelSettings.Default)).Page(0), 300, 0, 0);
            paper.Save(Path.Combine(_screenshots, "ar06c-zkusebni-strana-300dpi.png"), System.Drawing.Imaging.ImageFormat.Png);
        }
    }
}
