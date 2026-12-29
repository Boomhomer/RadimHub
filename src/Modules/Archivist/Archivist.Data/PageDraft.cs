using System.Globalization;
using System.Text.Json.Nodes;

namespace RadimHub.Archivist;

/// <summary>How the scans of an accordion fold follow each other.</summary>
public enum PanelScans { Alternating, FrontsThenBacks, FrontsOnly }

/// <param name="Index">The position of the file in <see cref="PageArrangement.Files"/>.</param>
/// <param name="Panel">The panel of an accordion fold from zero, otherwise the position of the page.</param>
public sealed record PlannedPage(string File, int Index, string Role, string Side, int Panel);

/// <summary>
/// Heritage 1.7.0: files that become the pages of one document. They come in the natural order of their names, the user may
/// change it; nothing is read or written here.
/// </summary>
public sealed class PageArrangement
{
    private readonly List<string> _files;

    public PageArrangement(IEnumerable<string> files, string kind)
    {
        _files = [.. files.OrderBy(f => Path.GetFileName(f) ?? "", DocumentStructure.NaturalOrder)];
        SetKind(kind);
    }

    public IReadOnlyList<string> Files => _files;
    public string Kind { get; private set; } = "multipageDocument";
    public bool IsAccordion => Kind == "accordionFold";
    public PanelScans Scans { get; set; }
    /// <summary>The backs were scanned from the last panel to the first one.</summary>
    public bool ReverseBacks { get; set; }
    /// <summary>The first and the last file are the covers of a booklet or the boards of a book.</summary>
    public bool Covers { get; set; }
    public bool CanHaveCovers => Kind is "booklet" or "book" && _files.Count > 1;

    public void SetKind(string kind) { Kind = kind; Covers = kind is "booklet" or "book"; }

    /// <summary>The pages in the order in which they are read, an accordion fold panel by panel.</summary>
    public IReadOnlyList<PlannedPage> Plan()
    {
        int n = _files.Count;
        if (!IsAccordion)
        {
            bool covers = Covers && CanHaveCovers;
            string cover = Kind == "book" ? "board" : "cover";
            return [.. _files.Select((f, i) => covers && i == 0 ? new PlannedPage(f, i, cover, "front", i) : covers && i == n - 1 ? new(f, i, cover, "back", i) : new(f, i, "page", "", i))];
        }
        var plan = new List<PlannedPage>(n);
        int panels = Scans == PanelScans.FrontsOnly ? n : (n + 1) / 2;
        for (int p = 0; p < panels; p++)
        {
            var (front, back) = Scans switch
            {
                PanelScans.FrontsOnly => (p, -1),
                PanelScans.Alternating => (2 * p, 2 * p + 1),
                _ => (p, ReverseBacks ? 2 * panels - 1 - p : panels + p)
            };
            plan.Add(new(_files[front], front, "panel", "A", p));
            if (back >= 0 && back < n) plan.Add(new(_files[back], back, "panel", "B", p));
        }
        return plan;
    }

    /// <summary>Moves a file to the place of another one; those between them shift.</summary>
    public void Move(int from, int to)
    {
        if (from < 0 || from >= _files.Count) return;
        string file = _files[from];
        _files.RemoveAt(from);
        _files.Insert(Math.Clamp(to, 0, _files.Count), file);
    }

    /// <summary>What the names of the files have in common, as a first title of the document.</summary>
    public static string TitleOf(IReadOnlyList<string> files)
    {
        string[] names = [.. files.Select(f => Path.GetFileNameWithoutExtension(f) ?? "")];
        if (names.Length == 0) return "";
        string common = names[0];
        foreach (string name in names) { int same = 0; while (same < Math.Min(common.Length, name.Length) && char.ToUpperInvariant(common[same]) == char.ToUpperInvariant(name[same])) same++; common = common[..same]; }
        if (names.Length > 1) common = common.TrimEnd('0', '1', '2', '3', '4', '5', '6', '7', '8', '9').TrimEnd(' ', '_', '-', '.', '(', '#');
        return common.Trim().Length >= 3 ? common.Trim() : names[0].Trim();
    }

    public void Leave(int index) { if (index >= 0 && index < _files.Count) _files.RemoveAt(index); }
}

/// <summary>
/// Heritage 1.7.0: the pages of one record while it is edited. All changes stay here until <see cref="NativeCatalog.WritePages"/>
/// writes them together with the record; a new scan is only a path until then. A page keeps its ID whatever happens to its place.
/// </summary>
public sealed class PageDraft
{
    /// <summary>The fields of a record that the pages own.</summary>
    public static IReadOnlyList<string> Fields { get; } =
        ["components", "coverPageRef", "hasFrontImage", "hasBackImage", .. SideFields("imageFront"), .. SideFields("imageBack")];
    private static IEnumerable<string> SideFields(string side) => new[] { "", "Key", "ThumbKey", "RelativePath", "FileName", "OriginalName" }.Select(p => side + p);
    private static readonly string[] SideLabels = ["Obrazová strana", "Adresní strana", "Přední strana", "Zadní strana", "Líc", "Rub"];

    private readonly JsonObject _record;
    private readonly JsonObject _start;
    private readonly Dictionary<PageRef, string> _files = [];
    private DocumentOverview? _view;
    /// <summary>The document as each kind before it was changed only to another kind, so the way back loses no panels.</summary>
    private readonly Dictionary<string, JsonObject> _kinds = new(StringComparer.Ordinal);

    private PageDraft(JsonObject record, bool repaired) => (_record, _start, Repaired) = (record, record.DeepClone().AsObject(), repaired);

    /// <summary>What is stored did not fit the type, so the pages were put right here. A multi-page kind is written so with the next save, a letter only when its pages change.</summary>
    public bool Repaired { get; }
    public string Kind => StrictJson.Text(_record["documentType"]) ?? "";
    public bool IsAccordion => Kind == "accordionFold";
    /// <summary>Grows with every change.</summary>
    public int Revision { get; private set; }
    public bool IsDirty => _files.Count > 0 || !JsonNode.DeepEquals(_record, _start);
    public DocumentOverview View => _view ??= DocumentStructure.Read(new CatalogItem(_record));
    /// <summary>The new scans by their pages.</summary>
    public IReadOnlyDictionary<PageRef, string> Files => _files;
    public bool HasScan(DocumentPageView page) => page.HasScan || _files.ContainsKey(page.Ref);
    /// <summary>The picture stored inside the catalogue, or null.</summary>
    public string? Embedded(PageRef page) => Find(page) is { } found && StrictJson.Text(found.Page["image"]) is { } data && data.StartsWith("data:", StringComparison.OrdinalIgnoreCase) ? data : null;
    /// <summary>The fields as they were stored before the pages were put right.</summary>
    private JsonObject _stored = [];

    /// <summary>What a save writes. A letter and an invoice keep a front and a back; while nobody touched those two pages, they stay exactly as stored.</summary>
    internal JsonObject Written(Action<JsonObject> attach)
    {
        var record = _record.DeepClone().AsObject();
        attach(record);
        if (RecordSchema.MultiPageKinds.Contains(Kind)) { PageRecord.Mirror(record); return record; }
        JsonObject[] now = [.. Pages(Main()).OfType<JsonObject>().Take(2)], start = [.. PageRecord.MainPages(_start).Take(2)];
        bool same = now.Length == start.Length && StrictJson.Text(_stored["documentType"]) == Kind && JsonNode.DeepEquals(_record["coverPageRef"], _start["coverPageRef"])
            && now.Zip(start).All(p => JsonNode.DeepEquals(p.First, p.Second) && !_files.ContainsKey(RefOf(p.First)));
        if (!same) { PageRecord.Mirror(record); PageRecord.MirrorBack(record); return record; }
        foreach (string name in Fields.Where(f => f != "components"))
            if (_stored.TryGetPropertyValue(name, out var value)) record[name] = value?.DeepClone(); else record.Remove(name);
        // Everything that putting right added to an untouched page goes away again.
        foreach (var page in PageRecord.AllPages(record).ToArray())
        {
            var at = RefOf(page);
            if (Node(_stored, at) is { } old && Node(_start, at) is { } then && Node(_record, at) is { } mine && JsonNode.DeepEquals(then, mine) && !_files.ContainsKey(at)) page.ReplaceWith(old.DeepClone());
        }
        return record;

        static JsonObject? Node(JsonObject owner, PageRef at) => PageRecord.AllPages(owner).FirstOrDefault(p => p.Parent?.Parent is JsonObject part && StrictJson.Text(part["id"]) == at.ComponentId && StrictJson.Text(p["id"]) == at.PageId);
    }

    // ---- Beginning --------------------------------------------------------------------------------------------------------

    /// <summary>The multi-page kinds always show their pages; a letter and an invoice once they have more than a front and a back.</summary>
    public static bool Needed(string type, JsonObject record)
    {
        if (RecordSchema.MultiPageKinds.Contains(type)) return true;
        if (type is not ("letter" or "invoice") || record["components"] is not JsonArray parts) return false;
        var pages = parts.OfType<JsonObject>().Where(p => StrictJson.Text(p["componentType"]) == "mainDocument").SelectMany(p => (p["pages"] as JsonArray ?? []).OfType<JsonObject>()).ToArray();
        string front = Trimmed(record, "imageFrontRelativePath"), back = Trimmed(record, "imageBackRelativePath");
        return pages.Length > 2 || pages.Any(p => Trimmed(p, "relativePath") is { Length: > 0 } path && !Same(path, front) && !Same(path, back));
    }

    /// <param name="value">Gives the present value of a field of the record.</param>
    /// <param name="front">A file chosen for the front that is not saved yet, or the wish to unlink the stored one.</param>
    /// <returns>Null when the parts have an unusual form, which is only kept.</returns>
    public static PageDraft? From(Func<string, JsonNode?> value, string id, string type, (string? File, bool Unlink) front = default, (string? File, bool Unlink) back = default)
    {
        var record = new JsonObject { ["id"] = id, ["documentType"] = type };
        foreach (string name in Fields) if (value(name) is { } node) record[name] = node.DeepClone();
        if (record["components"] is not (null or JsonArray)) return null;
        if (record["components"] is JsonArray parts && parts.Any(p => p is not JsonObject part || part["pages"] is not (null or JsonArray) || part["pages"] is JsonArray pages && pages.Any(x => x is not JsonObject))) return null;
        var stored = record.DeepClone().AsObject();
        if (record["components"] == null) record["components"] = new JsonArray();
        PutInOrder(record);
        // A file that is not saved yet stands in its side until the side becomes a page.
        const string Waiting = "\n";
        bool changed = false;
        foreach (var (side, file, unlink) in new[] { ("imageFront", front.File, front.Unlink), ("imageBack", back.File, back.Unlink) })
        {
            if (file == null && !unlink) continue;
            PageRecord.DropSide(record, side);
            if (file != null) (record[side + "FileName"], record[side + "RelativePath"]) = (Waiting + side, Waiting + side);
            changed = true;
        }
        bool repaired = PageRecord.Adopt(record) || changed;
        repaired |= new PageDraft(record, false).Fit();
        var files = new Dictionary<PageRef, string>();
        if (changed)
            foreach (var page in record["components"]!.AsArray().SelectMany(p => p!["pages"]!.AsArray()).OfType<JsonObject>())
                if (StrictJson.Text(page["relativePath"]) is { } path && path.StartsWith(Waiting, StringComparison.Ordinal))
                {
                    files[RefOf(page)] = path.EndsWith("imageFront", StringComparison.Ordinal) ? front.File! : back.File!;
                    PageRecord.ClearScan(page);
                }
        PageRecord.Mirror(record);
        var draft = new PageDraft(record, repaired) { _stored = stored };
        foreach (var (page, file) in files) draft._files[page] = file;
        return draft;
    }

    /// <summary>A document without pages.</summary>
    public static PageDraft New(string kind) => From(_ => null, "", kind)!;

    private static void PutInOrder(JsonObject record)
    {
        var parts = record["components"]!.AsArray();
        Unique(parts, "comp");
        foreach (var part in parts.OfType<JsonObject>())
        {
            if (part["pages"] is not JsonArray pages) { part["pages"] = new JsonArray(); continue; }
            var ordered = pages.Select((p, i) => (Page: p!.AsObject(), At: CatalogItem.Number(p["pageOrder"]) ?? i, i)).OrderBy(p => p.At).ThenBy(p => p.i).Select(p => p.Page).ToArray();
            if (!ordered.SequenceEqual(pages.Select(p => p!.AsObject()))) { pages.Clear(); foreach (var page in ordered) pages.Add((JsonNode)page); }
            Unique(pages, "page");
        }

        static void Unique(JsonArray list, string prefix)
        {
            var known = new HashSet<string>(StringComparer.Ordinal);
            foreach (var node in list.OfType<JsonObject>())
                if (StrictJson.Text(node["id"]) is not { } id || string.IsNullOrWhiteSpace(id) || !known.Add(id))
                    node["id"] = Free(prefix, n => known.Contains(n) || list.OfType<JsonObject>().Any(o => StrictJson.Text(o["id"]) == n));
        }
    }

    /// <summary>A record that kept the sides of a postcard inside gets pages of its kind; its empty sides were no pages.</summary>
    private bool Fit()
    {
        if (!RecordSchema.MultiPageKinds.Contains(Kind)) return false;
        var main = Main();
        var before = main.DeepClone();
        var pages = Pages(main);
        bool sides = pages.OfType<JsonObject>().Any(p => StrictJson.Text(p["id"]) is "image-front" or "image-back");
        bool other = IsAccordion ? pages.OfType<JsonObject>().Any(p => StrictJson.Text(p["pageRole"]) is null or "page") : pages.OfType<JsonObject>().Any(p => p["panelId"] != null);
        if (sides) foreach (var page in pages.OfType<JsonObject>().Where(Untouched).ToArray()) pages.Remove(page);
        if (!sides && !other) return false;
        var auto = Automatic();
        Shape(pages);
        main["label"] = KindName(Kind);
        Relabel(auto);
        Number(pages);
        return !JsonNode.DeepEquals(before, main);
    }

    // ---- Changes ------------------------------------------------------------------------------------------------------------

    /// <summary>Another kind of the same document: every page stays with its scan, note and state.</summary>
    public void SetKind(string kind)
    {
        if (kind == Kind) return;
        _kinds[Kind] = _record.DeepClone().AsObject();
        if (_kinds.Remove(kind, out var known))
        {
            _record.Clear();
            foreach (var (name, value) in known) _record[name] = value?.DeepClone();
            _view = null; Revision++;
            return;
        }
        var auto = Automatic();
        string before = KindName(Kind);
        _record["documentType"] = kind;
        Shape(Pages(Main()));
        if (StrictJson.Text(Main()["label"]) == before) Main()["label"] = KindName(kind);
        Relabel(auto);
        _view = null; Revision++;
    }

    /// <summary>Gives the pages the roles of the present kind.</summary>
    private void Shape(JsonArray pages)
    {
        var list = pages.OfType<JsonObject>().ToArray();
        if (!IsAccordion)
        {
            foreach (var page in list)
            {
                string role = StrictJson.Text(page["pageRole"]) ?? "";
                if (page["panelId"] != null || role is "panel" or "") { page["pageRole"] = "page"; page.Remove("side"); page.Remove("panelId"); }
                else if (role is "cover" or "board") page["pageRole"] = Kind == "book" ? "board" : "cover";
            }
            return;
        }
        JsonObject? front = list.FirstOrDefault(p => StrictJson.Text(p["id"]) == "image-front" && p["panelId"] == null), back = list.FirstOrDefault(p => StrictJson.Text(p["id"]) == "image-back" && p["panelId"] == null);
        foreach (var page in list.Where(p => string.IsNullOrWhiteSpace(StrictJson.Text(p["panelId"]))))
        {
            bool second = page == back && front != null;
            (page["pageRole"], page["side"]) = ("panel", second ? "B" : "A");
            page["panelId"] = second ? StrictJson.Text(front!["panelId"]) : FreePanel(pages);
        }
    }

    /// <summary>Adds the planned files behind the others, before a back cover. Pages that only waited for the first scan give way to them.</summary>
    public PageRef? Add(IReadOnlyList<PlannedPage> plan)
    {
        if (plan.Count == 0) return null;
        var pages = Pages(Main());
        var auto = Automatic();
        if (pages.Count > 0 && pages.OfType<JsonObject>().All(p => Untouched(p) && !_files.ContainsKey(RefOf(p)))) pages.Clear();
        bool covers = plan.Any(p => p.Role is "cover" or "board");
        int at = pages.Count;
        if (!covers && at > 0 && StrictJson.Text(pages[at - 1]!["pageRole"]) is "cover" or "board" && StrictJson.Text(pages[at - 1]!["side"]) == "back") at--;
        PageRef? first = null;
        var panels = new Dictionary<int, string>();
        foreach (var planned in plan)
        {
            string? panel = null;
            if (planned.Role == "panel" && !panels.TryGetValue(planned.Panel, out panel)) panels[planned.Panel] = panel = FreePanel(pages);
            var page = NewPage(pages, planned.Role, planned.Side, panel, at++);
            auto.Add(page);
            var pageRef = RefOf(page);
            _files[pageRef] = planned.File;
            first ??= pageRef;
        }
        Relabel(auto);
        Changed();
        return first;
    }

    /// <summary>One page or panel without a scan behind the given page, or at the end.</summary>
    public PageRef AddEmpty(PageRef? after = null)
    {
        var part = after is { } wanted && Find(wanted) is { } found ? found.Part : Main();
        var pages = Pages(part);
        var auto = Automatic();
        int at = pages.Count;
        if (after is { } r && Find(r) is { } there) at = Unit(there.Page, pages).Max(p => pages.IndexOf(p)) + 1;
        bool panel = IsAccordion && part == Main();
        var page = NewPage(pages, panel ? "panel" : "page", panel ? "A" : "", panel ? FreePanel(pages) : null, at);
        auto.Add(page);
        Relabel(auto);
        Changed();
        return RefOf(page);
    }

    /// <summary>The back of a panel that has only a front.</summary>
    public PageRef? AddBack(PageRef front)
    {
        if (Find(front) is not { } found || !IsAccordion || found.Part != Main() || Unit(found.Page, found.Pages).Length != 1) return null;
        var auto = Automatic();
        var page = NewPage(found.Pages, "panel", "B", StrictJson.Text(found.Page["panelId"]), found.Pages.IndexOf(found.Page) + 1);
        auto.Add(page);
        Relabel(auto);
        Changed();
        return RefOf(page);
    }

    /// <summary>An attachment of the document, such as an envelope or a scan of the whole.</summary>
    public PageRef AddAttachment(string component)
    {
        var parts = Parts;
        int same = parts.Count(p => StrictJson.Text(p!["componentType"]) == component) + 1;
        string id = Free(component, n => parts.Any(p => StrictJson.Text(p!["id"]) == n));
        int order = parts.Count == 0 ? 1 : (int)Math.Clamp(Math.Floor(parts.Max(p => CatalogItem.Number(p!["order"]) ?? 0)), 0, 1_000_000) + 1;
        var part = RecordSchema.ExtraComponent(component, id, RecordSchema.ComponentName(component) + (same > 1 ? " " + same.ToString(CultureInfo.InvariantCulture) : ""), order);
        parts.Add((JsonNode)part);
        Changed();
        return RefOf(Pages(part)[0]!.AsObject());
    }

    public void SetFile(PageRef page, string file)
    {
        if (Find(page) is not { } found) return;
        _files[page] = file;
        if (StrictJson.Text(found.Page["physicalState"]) == "missing") found.Page["physicalState"] = "present";
        Changed();
    }

    /// <summary>The page stays without its scan; the file on the disk is not touched.</summary>
    public void Unlink(PageRef page)
    {
        if (Find(page) is not { } found) return;
        _files.Remove(page);
        PageRecord.ClearScan(found.Page);
        Changed();
    }

    /// <summary>True when the scan of the page differs from the stored one, so it can be returned.</summary>
    public bool ScanChanged(PageRef page) => _files.ContainsKey(page) || Find(page) is { } now && Stored(page) is { } then && !PageRecord.SameScan(now.Page, then);

    /// <summary>The page has a stored scan to return to.</summary>
    public bool HadScan(PageRef page) => Stored(page) is { } then && PageRecord.HasScan(then);

    public void ReturnScan(PageRef page)
    {
        if (Find(page) is not { } found) return;
        _files.Remove(page);
        PageRecord.ClearScan(found.Page);
        if (Stored(page) is { } then) PageRecord.CopyScan(then, found.Page);
        Changed();
    }

    /// <summary>Removes the page, or the front with its back. An attachment without pages goes with its last one.</summary>
    public void Remove(PageRef page, bool wholePanel = true)
    {
        if (Find(page) is not { } found) return;
        var auto = Automatic();
        foreach (var gone in wholePanel ? Unit(found.Page, found.Pages) : [found.Page])
        {
            _files.Remove(RefOf(gone));
            if (DocumentStructure.ReadCoverRef(_record) == RefOf(gone)) _record.Remove("coverPageRef");
            auto.Remove(gone);
            found.Pages.Remove(gone);
        }
        // What is left of a panel is its front.
        if (!wholePanel) foreach (var rest in found.Pages.OfType<JsonObject>().Where(p => p["panelId"] != null && StrictJson.Text(p["panelId"]) == StrictJson.Text(found.Page["panelId"]))) rest["side"] = "A";
        if (found.Pages.Count == 0 && StrictJson.Text(found.Part["componentType"]) != "mainDocument") Parts.Remove(found.Part);
        else Number(found.Pages);
        Relabel(auto);
        Changed();
    }

    /// <summary>Moves a page to the place of another one in the same part; the sides of a panel stay together.</summary>
    public bool Move(PageRef from, PageRef to)
    {
        if (Find(from) is not { } a || Find(to) is not { } b || a.Part != b.Part) return false;
        var units = Units(a.Pages);
        int start = units.FindIndex(u => u.Contains(a.Page)), end = units.FindIndex(u => u.Contains(b.Page));
        if (start == end) return false;
        var auto = Automatic();
        var moved = units[start];
        units.RemoveAt(start);
        units.Insert(end, moved);
        a.Pages.Clear();
        foreach (var page in units.SelectMany(u => u)) a.Pages.Add((JsonNode)page);
        Number(a.Pages);
        Relabel(auto);
        Changed();
        return true;
    }

    /// <summary>The page or the panel before or after the given one in its part.</summary>
    public PageRef? Neighbour(PageRef page, int step)
    {
        if (Find(page) is not { } found) return null;
        var units = Units(found.Pages);
        int at = units.FindIndex(u => u.Contains(found.Page)) + step;
        return at >= 0 && at < units.Count ? RefOf(units[at][0]) : null;
    }

    /// <summary>The other side of the same panel, or null.</summary>
    public PageRef? OtherSide(PageRef page) => Find(page) is { } found && IsAccordion && Unit(found.Page, found.Pages) is { Length: 2 } unit ? RefOf(unit[0] == found.Page ? unit[1] : unit[0]) : null;

    public void SwapSides(PageRef page)
    {
        if (OtherSide(page) == null || Find(page) is not { } found) return;
        var auto = Automatic();
        var unit = Unit(found.Page, found.Pages);
        int at = found.Pages.IndexOf(unit[0]);
        foreach (var side in unit) found.Pages.Remove(side);
        (unit[1]["side"], unit[0]["side"]) = ("A", "B");
        found.Pages.Insert(at, unit[1]);
        found.Pages.Insert(at + 1, unit[0]);
        Number(found.Pages);
        Relabel(auto);
        Changed();
    }

    public void SetCover(PageRef page) { _record["coverPageRef"] = new JsonObject { ["componentId"] = page.ComponentId, ["pageId"] = page.PageId }; Changed(); }

    /// <summary>Null leaves a value as it is.</summary>
    public void Update(PageRef pageRef, string? label = null, string? role = null, PageExistence? existence = null, PageCondition? condition = null, string? note = null)
    {
        if (Find(pageRef) is not { } found) return;
        var page = found.Page;
        if (label != null) page["pageLabel"] = Whole(label);
        if (role != null) page["pageRole"] = role;
        if (existence is { } e && DocumentStructure.ParseExistence(StrictJson.Text(page["physicalState"])) != e) page["physicalState"] = DocumentStructure.FormatExistence(e);
        if (condition is { } c && DocumentStructure.ParseCondition(StrictJson.Text(page["condition"])) != c) page["condition"] = DocumentStructure.FormatCondition(c);
        if (note != null) { if (note.Trim().Length == 0) page.Remove("pageNote"); else page["pageNote"] = Whole(note); }
        Changed();

        // JSON cannot carry half of a surrogate pair.
        static string Whole(string text) => RecordDraft.IsWhole(text) ? text.Trim() : new string([.. text.Where(ch => !char.IsSurrogate(ch))]).Trim();
    }

    /// <summary>All pages as they were at the beginning.</summary>
    public void Reset()
    {
        _files.Clear();
        _record.Clear();
        foreach (var (name, value) in _start) _record[name] = value?.DeepClone();
        Changed();
    }

    // ---- The way back to a type with a front and a back --------------------------------------------------------------------

    /// <summary>The number of pages of the document itself, without attachments.</summary>
    public int MainPages => View.MainPages.Count;

    /// <summary>The fields of a record with one front and one back made of the first two pages, and their new scans.</summary>
    public (IReadOnlyDictionary<string, JsonNode?> Values, string? Front, string? Back) ToSides(string type)
    {
        var parts = Parts.DeepClone().AsArray();
        var sides = RecordSchema.DefaultComponents(type)[0]!.DeepClone().AsObject();
        var pages = Pages(Main()).OfType<JsonObject>().ToArray();
        var values = Fields.ToDictionary(f => f, _ => (JsonNode?)null, StringComparer.Ordinal);
        string?[] files = [null, null];
        for (int i = 0; i < Math.Min(2, pages.Length); i++)
        {
            string side = i == 0 ? "imageFront" : "imageBack";
            files[i] = _files.GetValueOrDefault(RefOf(pages[i]));
            foreach (string kept in (string[])["physicalState", "condition", "pageNote"])
                if (pages[i][kept] is { } value) sides["pages"]![i]![kept] = value.DeepClone();
            foreach (var (from, to) in PageRecord.ScanFields) if (pages[i][from] is { } value) values[side + to] = value.DeepClone();
            values[i == 0 ? "hasFrontImage" : "hasBackImage"] = JsonValue.Create(PageRecord.HasScan(pages[i]));
        }
        foreach (string side in (string[])["imageFront", "imageBack"]) foreach (string part in (string[])["", "Key", "FileName", "RelativePath", "ThumbKey"]) values[side + part] ??= JsonValue.Create("");
        values["hasFrontImage"] ??= JsonValue.Create(false);
        values["hasBackImage"] ??= JsonValue.Create(false);
        for (int i = parts.Count - 1; i >= 0; i--) if (StrictJson.Text(parts[i]!["componentType"]) == "mainDocument") parts.RemoveAt(i);
        parts.Insert(0, sides);
        values["components"] = parts;
        return (values, files[0], files[1]);
    }

    // ---- Inside ----------------------------------------------------------------------------------------------------------------

    private void Changed() { _view = null; Revision++; _kinds.Clear(); }
    private JsonArray Parts => _record["components"]!.AsArray();
    private JsonObject Main()
    {
        if (Parts.OfType<JsonObject>().FirstOrDefault(p => StrictJson.Text(p["componentType"]) == "mainDocument") is { } main) return main;
        main = new() { ["id"] = Free("main-document", n => Parts.Any(p => StrictJson.Text(p!["id"]) == n), plain: true), ["componentType"] = "mainDocument", ["label"] = KindName(Kind), ["order"] = 0, ["pages"] = new JsonArray() };
        Parts.Insert(0, (JsonNode)main);
        return main;
    }
    private static JsonArray Pages(JsonObject part) => part["pages"]!.AsArray();
    private static string Trimmed(JsonObject owner, string name) => LegacyContract.Trim(StrictJson.Text(owner[name]) ?? "");
    private static bool Same(string a, string b) => string.Equals(a, b, StringComparison.OrdinalIgnoreCase);
    private static string KindName(string kind) => StrictJson.Text(RecordSchema.DefaultComponents(kind)[0]!["label"])!;
    private static PageRef RefOf(JsonObject page) => new(StrictJson.Text(page.Parent!.Parent!["id"])!, StrictJson.Text(page["id"])!);

    private (JsonObject Part, JsonArray Pages, JsonObject Page)? Find(PageRef pageRef) =>
        NativeCatalog.TryResolvePageById(_record, pageRef, out var part, out var pages, out var page, out _) ? (part, pages, page) : null;
    private JsonObject? Stored(PageRef pageRef) => NativeCatalog.TryResolvePageById(_start, pageRef, out _, out _, out var page, out _) ? page : null;

    private static string Free(string prefix, Func<string, bool> taken, bool plain = false)
    {
        if (plain && !taken(prefix)) return prefix;
        int n = 1;
        while (taken($"{prefix}-{n}")) n++;
        return $"{prefix}-{n}";
    }

    // A panel of a removed page may come back with the undo, so its name stays taken.
    private string FreePanel(JsonArray pages) => Free("panel", n => pages.Concat(_start["components"]!.AsArray().SelectMany(p => p!["pages"] as JsonArray ?? []))
        .Any(p => StrictJson.Text(p!["panelId"]) == n || StrictJson.Text(p["id"]) == n + "-a"));

    private JsonObject NewPage(JsonArray pages, string role, string side, string? panel, int at)
    {
        string cid = StrictJson.Text(pages.Parent!["id"])!;
        bool Taken(string id) => pages.Any(p => StrictJson.Text(p!["id"]) == id) || Stored(new(cid, id)) != null;
        string wanted = panel != null ? $"{panel}-{(side == "B" ? "b" : "a")}" : role;
        string id = Free(wanted, Taken, plain: panel != null);
        var page = RecordSchema.ExtraPage(id, "", at, role: role, side: side, panelId: panel);
        pages.Insert(at, (JsonNode)page);
        Number(pages);
        return page;
    }

    private static void Number(JsonArray pages) { for (int i = 0; i < pages.Count; i++) pages[i]!["pageOrder"] = i; }

    /// <summary>A page that nobody has said anything about yet.</summary>
    private static bool Untouched(JsonObject page) => !PageRecord.HasScan(page) && string.IsNullOrWhiteSpace(StrictJson.Text(page["pageNote"]))
        && StrictJson.Text(page["physicalState"]) is null or "present" && StrictJson.Text(page["condition"]) is null or "unspecified";

    private JsonObject[] Unit(JsonObject page, JsonArray pages) => Units(pages).First(u => u.Contains(page));

    /// <summary>What moves together: a page, or the front and the back of a panel.</summary>
    private List<JsonObject[]> Units(JsonArray pages) => IsAccordion
        ? [.. pages.OfType<JsonObject>().GroupBy(p => StrictJson.Text(p["panelId"]) is { Length: > 0 } id ? id : "\0" + StrictJson.Text(p["id"])).Select(g => g.OrderBy(p => StrictJson.Text(p["side"]) == "B").ToArray())]
        : [.. pages.OfType<JsonObject>().Select(p => new[] { p })];

    // The labels made by the application follow the place of the page; what the user has written stays.
    private Dictionary<JsonObject, string> Labels()
    {
        var labels = new Dictionary<JsonObject, string>();
        int number = 0, panel = 0;
        foreach (var unit in Units(Pages(Main())))
        {
            if (IsAccordion) panel++;
            foreach (var page in unit)
            {
                string role = StrictJson.Text(page["pageRole"]) ?? "page";
                bool back = StrictJson.Text(page["side"]) is "back" or "B";
                labels[page] = IsAccordion ? unit.Length > 1 ? $"Panel {panel} – {(back ? "rub" : "líc")}" : $"Panel {panel}"
                    : role == "cover" ? back ? "Zadní obálka" : "Přední obálka" : role == "board" ? back ? "Zadní desky" : "Přední desky" : $"Strana {++number}";
            }
        }
        return labels;
    }

    private HashSet<JsonObject> Automatic()
    {
        var auto = new HashSet<JsonObject>();
        foreach (var (page, made) in Labels())
        {
            string label = StrictJson.Text(page["pageLabel"]) ?? "", old = made.Replace("líc", "A", StringComparison.Ordinal).Replace("rub", "B", StringComparison.Ordinal);
            if (label.Length == 0 || label == made || label == old || SideLabels.Contains(label) || IsAccordion && label == $"{made} – {(StrictJson.Text(page["side"]) == "B" ? "B" : "A")}") auto.Add(page);
        }
        return auto;
    }

    private void Relabel(HashSet<JsonObject> auto) { foreach (var (page, label) in Labels()) if (auto.Contains(page) || string.IsNullOrEmpty(StrictJson.Text(page["pageLabel"]))) page["pageLabel"] = label; }
}

/// <summary>The scans of a record with pages. The front of the record only mirrors its title page, for the gallery and older versions.</summary>
internal static class PageRecord
{
    /// <summary>The fields of a page and the ends of their names in a side of the record.</summary>
    internal static readonly (string Page, string Side)[] ScanFields =
        [("image", ""), ("imageKey", "Key"), ("imageThumbKey", "ThumbKey"), ("relativePath", "RelativePath"), ("fileName", "FileName"), ("originalName", "OriginalName")];

    private static string Text(JsonObject owner, string name) => LegacyContract.Trim(StrictJson.Text(owner[name]) ?? "");
    internal static bool HasScan(JsonObject page) => Text(page, "relativePath").Length > 0 || Text(page, "image").StartsWith("data:", StringComparison.OrdinalIgnoreCase);
    internal static void ClearScan(JsonObject page) { foreach (var (name, _) in ScanFields) page.Remove(name); page.Remove("legacyImageField"); }
    internal static bool SameScan(JsonObject a, JsonObject b) => Text(a, "relativePath") == Text(b, "relativePath") && Text(a, "image") == Text(b, "image");
    internal static void CopyScan(JsonObject from, JsonObject to) { foreach (var (name, _) in ScanFields) if (from[name] is { } value) to[name] = value.DeepClone(); }

    internal static JsonObject[] MainPages(JsonObject record) => [.. (record["components"] as JsonArray ?? []).OfType<JsonObject>()
        .Where(p => StrictJson.Text(p["componentType"]) == "mainDocument").SelectMany(p => (p["pages"] as JsonArray ?? []).OfType<JsonObject>())];
    internal static IEnumerable<JsonObject> AllPages(JsonObject record) => (record["components"] as JsonArray ?? []).OfType<JsonObject>().SelectMany(p => (p["pages"] as JsonArray ?? []).OfType<JsonObject>());

    /// <summary>
    /// A scan bound only to the front or the back of the record gets a page. Without it the first scan of another page would take
    /// the place of the front and the record would lose the picture it was made from.
    /// </summary>
    /// <returns>True when a scan had no page before.</returns>
    internal static bool Adopt(JsonObject record)
    {
        if (record["components"] is not (null or JsonArray)) return false;
        bool adopted = false;
        foreach (string side in (string[])["imageFront", "imageBack"])
        {
            string path = Text(record, side + "RelativePath");
            bool embedded = Text(record, side).StartsWith("data:", StringComparison.OrdinalIgnoreCase);
            bool known = path.Length > 0 ? AllPages(record).Any(p => string.Equals(Text(p, "relativePath"), path, StringComparison.OrdinalIgnoreCase)) : AllPages(record).Any(p => Text(p, "image") == Text(record, side));
            if ((path.Length > 0 || embedded) && !known)
            {
                bool front = side == "imageFront";
                var pages = MainPages(record);
                var page = pages.FirstOrDefault(p => StrictJson.Text(p["imageSlot"]) == side && !HasScan(p))
                    ?? (front ? pages.Take(1).FirstOrDefault(p => !HasScan(p)) : pages.LastOrDefault(p => StrictJson.Text(p["side"]) is "back" or "B" && !HasScan(p)) ?? pages.Skip(1).FirstOrDefault(p => !HasScan(p)));
                if (page == null)
                {
                    if (record["components"] is not JsonArray parts) record["components"] = parts = [];
                    var main = parts.OfType<JsonObject>().FirstOrDefault(p => StrictJson.Text(p["componentType"]) == "mainDocument");
                    if (main == null) parts.Insert(0, (JsonNode)(main = new JsonObject { ["id"] = "main-document", ["componentType"] = "mainDocument", ["label"] = "Hlavní dokument", ["order"] = 0 }));
                    if (main["pages"] is not JsonArray list) main["pages"] = list = [];
                    string id = front ? "image-front" : "image-back";
                    for (int n = 2; list.Any(p => StrictJson.Text(p!["id"]) == id); n++) id = $"{(front ? "image-front" : "image-back")}-{n}";
                    int at = front ? 0 : Math.Min(1, list.Count);
                    list.Insert(at, (JsonNode)(page = RecordSchema.ExtraPage(id, front ? "Líc" : "Rub", at)));
                    for (int i = 0; i < list.Count; i++) list[i]!["pageOrder"] = i;
                }
                foreach (var (name, end) in ScanFields) if (record[side + end] is { } value && StrictJson.Text(value) is not "") page[name] = value.DeepClone();
                adopted = true;
            }
        }
        // From now on the back is a page like any other.
        ClearSide(record, "imageBack", "hasBackImage");
        return adopted;
    }

    /// <summary>Takes the scan of a side away from the record and from the pages that show it.</summary>
    internal static void DropSide(JsonObject record, string side)
    {
        string path = Text(record, side + "RelativePath"), embedded = Text(record, side);
        foreach (var page in MainPages(record))
            if (HasScan(page) && (path.Length > 0 && string.Equals(Text(page, "relativePath"), path, StringComparison.OrdinalIgnoreCase) || embedded.Length > 0 && Text(page, "image") == embedded)) ClearScan(page);
        ClearSide(record, side, side == "imageFront" ? "hasFrontImage" : "hasBackImage");
    }

    private static void ClearSide(JsonObject record, string side, string flag)
    {
        foreach (var (_, end) in ScanFields) record.Remove(side + end);
        if (record.ContainsKey(flag)) record[flag] = false;
    }

    /// <summary>The front of the record shows the title page; without any scan it is empty.</summary>
    internal static void Mirror(JsonObject record)
    {
        foreach (var page in AllPages(record)) page.Remove("legacyImageField");
        var cover = DocumentStructure.Read(new CatalogItem(record)).CoverPage;
        if (cover is not { HasScan: true } || !NativeCatalog.TryResolvePageById(record, cover.Ref, out _, out _, out var shown, out _)) { ClearSide(record, "imageFront", "hasFrontImage"); return; }
        foreach (var (name, end) in ScanFields)
            if (shown[name] is { } value) record["imageFront" + end] = value.DeepClone(); else record.Remove("imageFront" + end);
        if (cover.FileName.Length == 0 && cover.RelativePath.Length > 0) record["imageFrontFileName"] = Path.GetFileName(cover.RelativePath);
        record["hasFrontImage"] = true;
        if (cover.IsMainDocument) shown["legacyImageField"] = "imageFront";
    }

    /// <summary>The back of a letter shows its second page.</summary>
    internal static void MirrorBack(JsonObject record)
    {
        if (MainPages(record).Skip(1).FirstOrDefault() is not { } back || !HasScan(back) || back["legacyImageField"] != null) return;
        foreach (var (name, end) in ScanFields)
            if (back[name] is { } value) record["imageBack" + end] = value.DeepClone(); else record.Remove("imageBack" + end);
        record["hasBackImage"] = true;
        back["legacyImageField"] = "imageBack";
    }
}

public sealed partial class NativeCatalog
{
    /// <summary>One new record with exactly the planned pages.</summary>
    public string AddDocument(string id, string title, string type, IReadOnlyList<PlannedPage> plan, Func<string, string, MediaFileAttachment.AttachedFile> attach, DateTimeOffset now)
    {
        var draft = RecordDraft.New();
        draft.SetText("title", title);
        draft.SetType(type);
        AddWithId(draft, id, now);
        var pages = PageDraft.New(type);
        pages.Add(plan);
        WritePages(id, pages, attach, now);
        return id;
    }

    /// <summary>Writes the pages of a draft into the record, the new scans under stable names. Everything else in the record stays.</summary>
    /// <param name="attach">Gives the stored file for a chosen one and the name it should get.</param>
    public void WritePages(string recordId, PageDraft draft, Func<string, string, MediaFileAttachment.AttachedFile> attach, DateTimeOffset now)
    {
        var record = Record(recordId);
        var pages = draft.Written(made =>
        {
            foreach (var (pageRef, file) in draft.Files)
            {
                if (!TryResolvePageById(made, pageRef, out _, out _, out var page, out _)) continue;
                string key = $"{recordId}_{pageRef.ComponentId}_{pageRef.PageId}", type = Path.GetExtension(file).ToLowerInvariant();
                var attached = attach(file, key + (type.Length > 0 ? type : ".jpg"));
                PageRecord.ClearScan(page);
                (page["relativePath"], page["fileName"], page["originalName"], page["imageKey"]) = (attached.RelativePath.Replace('\\', '/').Trim(), attached.FileName, attached.OriginalName, key);
            }
        });
        foreach (string name in PageDraft.Fields)
            if (pages.TryGetPropertyValue(name, out var value)) record[name] = value?.DeepClone(); else if (record[name] != null) record.Remove(name); // a stored null stays
        Touch(record, now);
    }
}
