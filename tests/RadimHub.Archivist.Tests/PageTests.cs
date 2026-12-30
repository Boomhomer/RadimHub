using System.Text.Json.Nodes;
using RadimHub.Archivist;

/// <summary>Heritage 1.7.0: pages of one document as a draft, the order of many scans and what a type with sides turns into.</summary>
internal static partial class Program
{
    private static (string, Action)[] PageTests =>
    [
        ("HER-170 pages: a record made from a picture keeps it as the first page when other scans come", PagesKeepFront),
        ("HER-170 pages: scans of an accordion fold alternate, come front by front, or have no backs at all", PagesPlanned),
        ("HER-170 pages: add, move, swap, replace, unlink, remove and reset; the IDs stay, own labels stay", PagesChanged),
        ("HER-170 pages: a booklet and a book get covers, new pages come before the back cover", PagesCovers),
        ("HER-170 pages: a letter turns into a booklet and back; more than two pages have no way back", PagesTypes),
        ("HER-170 pages: a letter keeps its front and back; an attachment changes nothing of its pages", PagesOfLetter),
        ("HER-170 pages: opening an older document changes nothing, an unusual one is refused", PagesUntouched)
    ];

    private static NativeCatalog PageCatalog(out string id, string type = "postcard", string? front = "lic.jpg", string? back = null)
    {
        var catalog = NativeCatalog.CreateEmpty();
        var draft = RecordDraft.New();
        draft.SetText("title", "Zkouška");
        draft.SetType(type);
        id = catalog.Add(draft, Noon);
        if (front != null) catalog.SetSlotImage(id, "front", front, front, front, Noon);
        if (back != null) catalog.SetSlotImage(id, "back", back, back, back, Noon);
        return catalog;
    }

    private static JsonObject RawOf(NativeCatalog catalog, string id) => catalog.Items.Single(i => i.Id == id).Raw;
    private static PageDraft PagesOf(NativeCatalog catalog, string id, string? type = null) { var raw = RawOf(catalog, id); return PageDraft.From(n => raw[n], id, type ?? StrictJson.Text(raw["documentType"])!)!; }
    private static MediaFileAttachment.AttachedFile Copied(string file, string name) => new(name, name, Path.GetFileName(file), true);
    private static void WriteType(NativeCatalog catalog, string id, string type, PageDraft pages)
    {
        var draft = RecordDraft.Edit(catalog.Items.Single(i => i.Id == id));
        draft.SetType(type);
        catalog.Edit(draft, Noon);
        catalog.WritePages(id, pages, Copied, Noon);
    }
    private static string Told(PageDraft pages) => string.Join('|', pages.View.Pages.Select(p => $"{p.Label}={(pages.Files.TryGetValue(p.Ref, out var file) ? "+" + file : p.RelativePath)}"));
    private static string[] Scans(int count) => [.. Enumerable.Range(1, count).Select(i => $"s{i}.jpg").Reverse()];
    private static IReadOnlyList<PlannedPage> Fold(int count, PanelScans scans, bool reverse = false) => new PageArrangement(Scans(count), "accordionFold") { Scans = scans, ReverseBacks = reverse }.Plan();

    private static void PagesOfLetter()
    {
        var catalog = PageCatalog(out string id, "letter", "lic.jpg", "rub.jpg");
        var pages = PagesOf(catalog, id);
        pages.AddEmpty();
        catalog.WritePages(id, pages, Copied, Noon);
        var raw = RawOf(catalog, id);
        Equal("rub.jpg", StrictJson.Text(raw["imageBackRelativePath"]), "the back stays with a third page");
        Equal("lic.jpg", StrictJson.Text(raw["imageFrontRelativePath"]), "the front stays with a third page");

        // As 1.6.0 stored it: the pages know nothing about the two sides.
        foreach (var page in raw["components"]![0]!["pages"]!.AsArray().OfType<System.Text.Json.Nodes.JsonObject>())
            foreach (string name in new[] { "relativePath", "fileName", "originalName", "imageKey", "imageThumbKey", "legacyImageField" }) page.Remove(name);
        string before = raw["components"]![0]!.ToJsonString(), sides = Sides();
        pages = PagesOf(catalog, id);
        pages.AddAttachment("attachment");
        catalog.WritePages(id, pages, Copied, Noon);
        raw = RawOf(catalog, id);
        Equal(before, raw["components"]![0]!.ToJsonString(), "the pages are untouched");
        Equal(sides, Sides(), "the sides are untouched");
        Equal(2, raw["components"]!.AsArray().Count, "the attachment");

        pages = PagesOf(catalog, id);
        pages.Remove(pages.View.MainPages.First().Ref);
        catalog.WritePages(id, pages, Copied, Noon);
        raw = RawOf(catalog, id);
        Equal("rub.jpg", StrictJson.Text(raw["imageFrontRelativePath"]), "without the first page the second one is the front");
        Equal("", StrictJson.Text(raw["imageBackRelativePath"]) ?? "", "and the empty one no back");

        string Sides() { var now = RawOf(catalog, id); return string.Join('|', PageDraft.Fields.Where(f => f != "components").Select(f => f + "=" + now[f]?.ToJsonString())); }
    }

    private static void PagesKeepFront()
    {
        // The way of 1.6.0: a dropped picture, another type, then the first scan of a page.
        var catalog = PageCatalog(out string id);
        var draft = RecordDraft.Edit(catalog.Items.Single());
        draft.SetType("accordionFold");
        catalog.Edit(draft, Noon);
        var pages = PagesOf(catalog, id);
        Check(pages.Repaired && !pages.IsDirty, "put right without a change of the user");
        Equal("Panel 1=lic.jpg", Told(pages), "the picture is the first panel, the empty address side is none");
        pages.Add(Fold(2, PanelScans.FrontsOnly));
        Equal("Panel 1=lic.jpg|Panel 2=+s1.jpg|Panel 3=+s2.jpg", Told(pages), "added");
        catalog.WritePages(id, pages, Copied, Noon);
        var stored = DocumentStructure.Read(catalog.Items.Single());
        Equal(3, stored.Panels.Count, "panels");
        Check(stored.Panels.All(p => p.SideB == null), "no empty backs");
        Check(stored.Pages[0].RelativePath == "lic.jpg" && stored.CoverPage!.RelativePath == "lic.jpg" && StrictJson.Text(RawOf(catalog, id)["imageFrontRelativePath"]) == "lic.jpg", "the first picture stays");
        Equal(1, MediaSlot.Declared(catalog.Items.Single()).Count(s => s.Path == "lic.jpg" && !s.IsMainDocumentMirror), "declared once");
        Check(!PagesOf(catalog, id).Repaired, "nothing to put right any more");

        // The older single operations keep it as well.
        catalog = PageCatalog(out id, "book");
        var third = DocumentStructure.Read(catalog.Items.Single()).MainPages[2].Ref;
        catalog.SetPageImageById(id, third, "zadni.jpg", "zadni.jpg", "zadni.jpg", Noon);
        Check(DocumentStructure.Read(catalog.Items.Single()).Pages.Any(p => p.RelativePath == "lic.jpg"), "a single scan does not push the front out");
    }

    private static void PagesPlanned()
    {
        static string Plan(IReadOnlyList<PlannedPage> plan) => string.Join(' ', plan.Select(p => $"{p.Panel + 1}{p.Side}:{Path.GetFileNameWithoutExtension(p.File)[1..]}"));
        Equal("1A:1 1B:2 2A:3 2B:4 3A:5", Plan(Fold(5, PanelScans.Alternating)), "alternating, in the natural order");
        Equal("1A:1 1B:4 2A:2 2B:5 3A:3 3B:6", Plan(Fold(6, PanelScans.FrontsThenBacks)), "fronts, then backs");
        Equal("1A:1 1B:6 2A:2 2B:5 3A:3 3B:4", Plan(Fold(6, PanelScans.FrontsThenBacks, true)), "backs from the last panel");
        Equal("1A:1 2A:2 2B:5 3A:3 3B:4", Plan(Fold(5, PanelScans.FrontsThenBacks, true)), "one back less");
        Equal("1A:1 2A:2 3A:3", Plan(Fold(3, PanelScans.FrontsOnly)), "only fronts");
        var order = new PageArrangement(Scans(12), "accordionFold") { Scans = PanelScans.FrontsOnly };
        Equal("s10.jpg", order.Files[9], "10 behind 9");
        order.Move(9, 0); order.Leave(1);
        Equal("s10.jpg s2.jpg s3.jpg", string.Join(' ', order.Files.Take(3)), "moved and left out");
        Equal("krkonose", PageArrangement.TitleOf(["krkonose_01.jpg", "krkonose_02.jpg", "Krkonose_12.jpg"]), "a title");
        Equal("a1", PageArrangement.TitleOf(["a1.jpg", "b2.jpg"]), "nothing in common");
        var pages = PageDraft.New("accordionFold");
        pages.Add(Fold(12, PanelScans.Alternating));
        Equal(6, pages.View.Panels.Count, "twelve scans are six panels");
        Equal("Panel 6 – rub", pages.View.Pages[^1].Label, "label");
    }

    private static void PagesChanged()
    {
        var catalog = PageCatalog(out string id, "accordionFold", front: null);
        var pages = PagesOf(catalog, id);
        Equal(2, pages.View.Panels.Count, "the panels of a new record of 1.6.0");
        pages.Add(Fold(6, PanelScans.Alternating));
        Equal(3, pages.View.Panels.Count, "untouched panels give way");
        catalog.WritePages(id, pages, Copied, Noon);
        pages = PagesOf(catalog, id);
        var p = pages.View.Pages.Select(x => x.Ref).ToArray();
        var ids = p.Select(x => x.PageId).Order().ToArray();
        pages.Update(p[2], label: "Titul", existence: PageExistence.Present, condition: PageCondition.Damaged, note: "Natržený roh");
        Check(pages.Move(p[4], p[0]) && !pages.Move(p[0], p[1]), "a panel moves whole, its own sides do not");
        Equal("Panel 1 – líc|Panel 1 – rub|Panel 2 – líc|Panel 2 – rub|Titul|Panel 3 – rub", string.Join('|', pages.View.Pages.Select(x => x.Label)), "labels");
        Check(pages.View.Pages.Select(x => x.Ref.PageId).Order().SequenceEqual(ids) && pages.View.Pages[0].Ref == p[4], "the same IDs");
        pages.SwapSides(p[4]);
        Check(pages.View.Pages[0].Ref == p[5] && pages.View.Pages[0].Side == "A" && pages.OtherSide(p[5]) == p[4], "swapped");
        string scan = pages.View.Pages.Single(x => x.Ref == p[0]).RelativePath;
        pages.SetFile(p[0], "novy.jpg"); Check(pages.ScanChanged(p[0]), "a new scan");
        pages.ReturnScan(p[0]); Check(!pages.ScanChanged(p[0]) && pages.View.Pages.Single(x => x.Ref == p[0]).RelativePath == scan, "returned");
        pages.Unlink(p[0]); Check(pages.ScanChanged(p[0]) && !pages.View.Pages.Single(x => x.Ref == p[0]).HasScan, "unlinked");
        pages.Remove(p[1], wholePanel: false); Equal("Panel 2", pages.View.Pages.Single(x => x.Ref == p[0]).Label, "a panel without a back");
        Check(pages.AddBack(p[0]) is { } back && pages.OtherSide(p[0]) == back && pages.AddBack(p[0]) == null, "one back again");
        pages.Remove(p[2]); Equal(2, pages.View.Panels.Count, "a whole panel removed");
        var envelope = pages.AddAttachment("cover");
        Equal(2, pages.View.AttachmentPages.Count, "a cover has two sides");
        pages.Remove(envelope); pages.Remove(pages.View.AttachmentPages.Single().Ref);
        Equal(1, RawOf(catalog, id)["components"]!.AsArray().Count, "the catalogue waits for the save");
        pages.SetCover(p[4]);
        catalog.WritePages(id, pages, Copied, Noon);
        var stored = DocumentStructure.Read(catalog.Items.Single());
        Check(stored.CoverPage!.Ref == p[4] && StrictJson.Text(RawOf(catalog, id)["imageFrontRelativePath"]) == stored.CoverPage.RelativePath, "the title page is the front");
        pages = PagesOf(catalog, id);
        foreach (var page in pages.View.Pages.ToArray()) pages.Unlink(page.Ref);
        Check(pages.IsDirty, "changed"); pages.Reset(); Check(!pages.IsDirty, "reset");
        foreach (var page in pages.View.Pages.ToArray()) pages.Unlink(page.Ref);
        catalog.WritePages(id, pages, Copied, Noon);
        Check(!MediaSlot.Declared(catalog.Items.Single()).Any(), "no scan is left, not even in the front");
        Check(!PagesOf(catalog, id).View.Pages.Any(x => x.HasScan), "and none comes back");
    }

    private static void PagesCovers()
    {
        var book = PageDraft.New("book");
        book.Add(new PageArrangement(Scans(4), "book").Plan());
        Equal("Přední desky|Strana 1|Strana 2|Zadní desky", string.Join('|', book.View.Pages.Select(p => p.Label)), "a book");
        book.Add(new PageArrangement(Scans(2), "book") { Covers = false }.Plan());
        Equal("Přední desky=+s1.jpg|Strana 1=+s2.jpg|Strana 2=+s3.jpg|Strana 3=+s1.jpg|Strana 4=+s2.jpg|Zadní desky=+s4.jpg", Told(book), "before the back board");
        book.SetKind("booklet");
        Equal("Přední obálka", book.View.Pages[0].Label, "a booklet has covers");
        var last = book.View.Pages[^1].Ref;
        book.SetKind("accordionFold");
        Check(book.View.Panels.Count == 6 && book.View.Pages[^1].Ref == last && book.View.Pages[^1].Label == "Panel 6", "every page is a panel");
        book.SetKind("multipageDocument");
        Equal("Strana 6", book.View.Pages[^1].Label, "only pages");
    }

    private static void PagesTypes()
    {
        var catalog = PageCatalog(out string id, "letter", "strana1.jpg", "strana2.jpg");
        Check(!PageDraft.Needed("letter", RawOf(catalog, id)), "a letter of two sides");
        var pages = PagesOf(catalog, id, "booklet");
        Equal("Strana 1=strana1.jpg|Strana 2=strana2.jpg", Told(pages), "both sides are pages");
        var (values, front, back) = pages.ToSides("photograph");
        Check(front == null && back == null, "nothing new");
        var draft = RecordDraft.Edit(catalog.Items.Single());
        draft.SetType("photograph"); draft.SetSides(values);
        catalog.Edit(draft, Noon);
        Check(StrictJson.Text(RawOf(catalog, id)["imageFrontRelativePath"]) == "strana1.jpg" && StrictJson.Text(RawOf(catalog, id)["imageBackRelativePath"]) == "strana2.jpg", "a front and a back again");
        Equal("Fotografie", StrictJson.Text(RawOf(catalog, id)["components"]![0]!["label"])!, "of the new type");
        pages = PagesOf(catalog, id, "accordionFold");
        Equal(1, pages.View.Panels.Count, "the front and the back are one panel");
        pages.Add(Fold(2, PanelScans.Alternating));
        WriteType(catalog, id, "accordionFold", pages);
        Equal(4, PagesOf(catalog, id).MainPages, "four pages, so no way back");

        // Sides that wait for the save go along: a new front, an unlinked back.
        catalog = PageCatalog(out id, "postcard", "lic.jpg", "rub.jpg");
        var raw = RawOf(catalog, id);
        pages = PageDraft.From(n => raw[n], id, "accordionFold", front: ("novy.jpg", false), back: (null, true))!;
        Equal("Panel 1=+novy.jpg", Told(pages), "the new front, the back is gone");
        WriteType(catalog, id, "accordionFold", pages);
        Check(!RawOf(catalog, id).ToJsonString().Contains("rub.jpg") && !RawOf(catalog, id).ToJsonString().Contains("lic.jpg"), "no trace of the old links");
        catalog = PageCatalog(out id, "postcard", null);
        raw = RawOf(catalog, id);
        pages = PageDraft.From(n => raw[n], id, "book", front: ("a.jpg", false), back: ("b.jpg", false))!;
        Equal("Strana 1=+a.jpg|Strana 2=+b.jpg", Told(pages), "both are new");
        pages.SetKind("accordionFold"); pages.SetKind("letter");
        Check(pages.View.Pages.All(p => p.PanelId == null && p.Role == "page"), "a letter has no panels");

        catalog = PageCatalog(out id, "letter", "strana1.jpg", "strana2.jpg");
        pages = PagesOf(catalog, id);
        pages.AddEmpty();
        catalog.WritePages(id, pages, Copied, Noon);
        Check(PageDraft.Needed("letter", RawOf(catalog, id)), "a letter of three pages shows its pages");
    }

    private static void PagesUntouched()
    {
        var catalog = PageCatalog(out string id, "booklet", front: null);
        catalog.SetPageImageById(id, DocumentStructure.Read(catalog.Items.Single()).MainPages[1].Ref, "a.jpg", "a.jpg", "a.jpg", Noon);
        string before = RawOf(catalog, id).ToJsonString();
        var pages = PagesOf(catalog, id);
        Check(!pages.IsDirty && !pages.Repaired && RawOf(catalog, id).ToJsonString() == before, "only opened");
        var raw = RawOf(catalog, id).DeepClone().AsObject();
        raw["components"]!.AsArray().Add("text");
        Check(PageDraft.From(n => raw[n], id, "booklet") == null, "unusual parts are only kept");
    }
}
