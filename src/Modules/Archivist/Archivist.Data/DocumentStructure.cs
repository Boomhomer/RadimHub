using System.Globalization;
using System.Text.Json.Nodes;

namespace RadimHub.Archivist;

/// <summary>HER-14-01: stable identity of a page inside a record, independent of array position or pageOrder.</summary>
public readonly record struct PageRef(string ComponentId, string PageId)
{
    public bool IsValid => !string.IsNullOrWhiteSpace(ComponentId) && !string.IsNullOrWhiteSpace(PageId);
    public override string ToString() => $"{ComponentId}/{PageId}";
}

/// <summary>Physical presence of a page or accordion panel in the collector's specimen.</summary>
public enum PageExistence { Present, Missing, Unknown }

/// <summary>Physical condition of a page or accordion panel.</summary>
public enum PageCondition { Unspecified, Intact, Damaged }

/// <summary>Read-only projection of one logical page inside a document component.</summary>
public sealed record DocumentPageView(
    PageRef Ref,
    string ComponentType,
    string ComponentLabel,
    string Label,
    int Order,
    string Role,
    string Side,
    string? PanelId,
    PageExistence Existence,
    PageCondition Condition,
    string Note,
    string RelativePath,
    string FileName,
    string? EmbeddedFormat,
    bool IsCover,
    int ComponentIndex,
    int PageIndex)
{
    public bool HasScan => RelativePath.Length > 0 || EmbeddedFormat != null;
    public bool IsMainDocument => ComponentType == "mainDocument";
    public string LegacySlotRole => $"components/{ComponentIndex}/pages/{PageIndex}";
}

/// <summary>One physical panel of an accordion fold (leporelo), grouping its side A and optional side B.</summary>
public sealed record DocumentPanelView(
    string PanelId,
    int Order,
    DocumentPageView? SideA,
    DocumentPageView? SideB)
{
    public bool HasAnyScan => (SideA?.HasScan ?? false) || (SideB?.HasScan ?? false);
    public bool IsPhysicallyMissing => (SideA?.Existence == PageExistence.Missing) && (SideB == null || SideB.Existence == PageExistence.Missing);
}

/// <summary>Authoritative read-only structural summary of a catalog record (single- or multi-page).</summary>
public sealed record DocumentOverview(
    string RecordId,
    string DocumentType,
    IReadOnlyList<DocumentPageView> Pages,
    IReadOnlyList<DocumentPageView> MainPages,
    IReadOnlyList<DocumentPageView> AttachmentPages,
    IReadOnlyList<DocumentPanelView> Panels,
    DocumentPageView? CoverPage,
    int PhysicalUnitCount,
    int ScannedCount,
    int? ExpectedCount,
    string AccordionBackOrder)
{
    public bool IsAccordion => DocumentType == "accordionFold";
    public bool IsSpreadCapable => DocumentType is "booklet" or "book";
    public bool IsMultiPage => RecordSchema.IsMultiPageType(DocumentType) || Pages.Count > 2;

    /// <summary>Concise gallery badge for multi-page types (e.g. "6 panelů", "12 stran"); empty for postcards/photos.</summary>
    public string SummaryBadge
    {
        get
        {
            if (DocumentType is "postcard" or "photograph" or "correspondenceCard") return "";
            if (IsAccordion)
            {
                int n = PhysicalUnitCount;
                if (n <= 0) return "";
                return n == 1 ? "1 panel" : n is >= 2 and <= 4 ? $"{n} panely" : $"{n} panelů";
            }
            if (RecordSchema.IsMultiPageType(DocumentType))
            {
                int n = PhysicalUnitCount;
                if (n <= 0) return "";
                return n == 1 ? "1 strana" : n is >= 2 and <= 4 ? $"{n} strany" : $"{n} stran";
            }
            return "";
        }
    }
}

/// <summary>
/// HER-14-01: authoritative domain service for reading and structuring multi-page documents, booklets, books,
/// and accordion folds (leporela). Uses stable (componentId, pageId) addressing rather than positional indices.
/// </summary>
public static class DocumentStructure
{
    public static PageExistence ParseExistence(string? value) => value switch
    {
        "missing" => PageExistence.Missing,
        "unknown" => PageExistence.Unknown,
        _ => PageExistence.Present
    };

    public static string FormatExistence(PageExistence value) => value switch
    {
        PageExistence.Missing => "missing",
        PageExistence.Unknown => "unknown",
        _ => "present"
    };

    public static PageCondition ParseCondition(string? value) => value switch
    {
        "intact" => PageCondition.Intact,
        "damaged" => PageCondition.Damaged,
        _ => PageCondition.Unspecified
    };

    public static string FormatCondition(PageCondition value) => value switch
    {
        PageCondition.Intact => "intact",
        PageCondition.Damaged => "damaged",
        _ => "unspecified"
    };

    public static PageRef? ReadCoverRef(JsonObject raw)
    {
        if (raw["coverPageRef"] is not JsonObject obj) return null;
        string? cid = StrictJson.Text(obj["componentId"]);
        string? pid = StrictJson.Text(obj["pageId"]);
        return !string.IsNullOrWhiteSpace(cid) && !string.IsNullOrWhiteSpace(pid) ? new PageRef(cid, pid) : null;
    }

    public static DocumentOverview Read(CatalogItem item)
    {
        string type = item.DocumentType;
        var coverRef = ReadCoverRef(item.Raw);
        var allPages = new List<DocumentPageView>();

        if (item.Raw["components"] is JsonArray components)
        {
            var orderedComps = new List<(int Index, int Order, JsonObject Obj)>();
            for (int i = 0; i < components.Count; i++)
            {
                if (components[i] is not JsonObject c) continue;
                int cOrder = (int)(CatalogItem.Number(c["order"]) ?? i);
                orderedComps.Add((i, cOrder, c));
            }
            orderedComps.Sort((a, b) => a.Order != b.Order ? a.Order.CompareTo(b.Order) : a.Index.CompareTo(b.Index));

            foreach (var (ci, _, comp) in orderedComps)
            {
                string cid = StrictJson.Text(comp["id"]) ?? $"comp-{ci}";
                string cType = StrictJson.Text(comp["componentType"]) ?? "attachment";
                string cLabel = StrictJson.Text(comp["label"]) ?? RecordSchema.ComponentName(cType);
                if (comp["pages"] is not JsonArray pages) continue;

                var orderedPages = new List<(int Index, int Order, JsonObject Obj)>();
                for (int j = 0; j < pages.Count; j++)
                {
                    if (pages[j] is not JsonObject p) continue;
                    int pOrder = (int)(CatalogItem.Number(p["pageOrder"]) ?? j);
                    orderedPages.Add((j, pOrder, p));
                }
                orderedPages.Sort((a, b) => a.Order != b.Order ? a.Order.CompareTo(b.Order) : a.Index.CompareTo(b.Index));

                foreach (var (pi, pOrder, page) in orderedPages)
                {
                    string pid = StrictJson.Text(page["id"]) ?? $"page-{pi + 1}";
                    var pref = new PageRef(cid, pid);
                    string pLabel = StrictJson.Text(page["pageLabel"]) ?? $"Strana {pi + 1}";
                    string role = StrictJson.Text(page["pageRole"]) ?? (cType == "overviewScan" ? "overview" : cType == "cover" ? "cover" : cType == "detailScan" ? "detail" : "page");
                    string side = StrictJson.Text(page["side"]) ?? "";
                    string? panelId = StrictJson.Text(page["panelId"]);
                    if (string.IsNullOrWhiteSpace(panelId)) panelId = null;
                    var existence = ParseExistence(StrictJson.Text(page["physicalState"]));
                    var condition = ParseCondition(StrictJson.Text(page["condition"]));
                    string note = StrictJson.Text(page["pageNote"]) ?? "";
                    string rel = LegacyContract.Trim(StrictJson.Text(page["relativePath"]) ?? "");
                    string fileName = StrictJson.Text(page["fileName"]) ?? "";
                    string direct = StrictJson.Text(page["image"]) ?? "";
                    string? embedded = direct.StartsWith("data:", StringComparison.OrdinalIgnoreCase) ? ImageFormat.OfDataUrl(direct) : null;
                    bool isCover = coverRef.HasValue && coverRef.Value == pref;

                    allPages.Add(new DocumentPageView(pref, cType, cLabel, pLabel, pOrder, role, side, panelId,
                        existence, condition, note, rel, fileName, embedded, isCover, ci, pi));
                }
            }
        }

        var mainPages = allPages.Where(p => p.IsMainDocument).ToList();
        var attachmentPages = allPages.Where(p => !p.IsMainDocument).ToList();

        // Build physical panels for accordionFold: group by PanelId (6 double-sided panels = 6 physical panels, never 12).
        var panels = new List<DocumentPanelView>();
        if (type == "accordionFold")
        {
            var byPanel = new Dictionary<string, (int Order, DocumentPageView? A, DocumentPageView? B)>(StringComparer.Ordinal);
            var panelOrder = new List<string>();
            foreach (var p in mainPages)
            {
                string key = p.PanelId ?? p.Ref.PageId;
                if (!byPanel.TryGetValue(key, out var cur))
                {
                    cur = (p.Order, null, null);
                    panelOrder.Add(key);
                }
                if (string.Equals(p.Side, "B", StringComparison.OrdinalIgnoreCase) || string.Equals(p.Side, "back", StringComparison.OrdinalIgnoreCase))
                    cur = (Math.Min(cur.Order, p.Order), cur.A, p);
                else if (cur.A == null)
                    cur = (Math.Min(cur.Order, p.Order), p, cur.B);
                else
                    cur = (Math.Min(cur.Order, p.Order), cur.A, p);
                byPanel[key] = cur;
            }
            int idx = 0;
            foreach (string key in panelOrder)
            {
                var (_, a, b) = byPanel[key];
                panels.Add(new DocumentPanelView(key, idx++, a, b));
            }
        }

        // Resolve cover page: explicit coverPageRef -> first cover role -> first main page with scan -> first main page -> first page.
        DocumentPageView? cover = coverRef.HasValue ? allPages.FirstOrDefault(p => p.Ref == coverRef.Value) : null;
        cover ??= mainPages.FirstOrDefault(p => p.Role == "cover" && p.HasScan)
            ?? mainPages.FirstOrDefault(p => p.HasScan)
            ?? allPages.FirstOrDefault(p => p.HasScan)
            ?? mainPages.FirstOrDefault()
            ?? allPages.FirstOrDefault();

        int physicalUnits = type == "accordionFold" ? panels.Count : mainPages.Count;
        int scanned = allPages.Count(p => p.HasScan);

        int? expected = null;
        if (item.Raw["documentDetails"] is JsonObject details)
        {
            string expKey = type == "accordionFold" ? "expectedPanelCount" : "expectedPageCount";
            if (CatalogItem.Number(details[expKey]) is { } num && num >= 1 && num <= 100_000)
                expected = (int)Math.Round(num);
        }

        string backOrder = item.Raw["documentDetails"] is JsonObject det && StrictJson.Text(det["accordionBackOrder"]) is { Length: > 0 } bo
            ? bo : "reverse";

        return new DocumentOverview(item.Id, type, allPages, mainPages, attachmentPages, panels, cover, physicalUnits, scanned, expected, backOrder);
    }

    /// <summary>Natural filename ordering (e.g. scan_2.jpg before scan_10.jpg) for bulk multi-page import.</summary>
    public static readonly IComparer<string> NaturalOrder = new NaturalStringComparer();

    private sealed class NaturalStringComparer : IComparer<string>
    {
        public int Compare(string? x, string? y)
        {
            if (ReferenceEquals(x, y)) return 0;
            if (x == null) return -1;
            if (y == null) return 1;
            int ix = 0, iy = 0;
            while (ix < x.Length && iy < y.Length)
            {
                if (char.IsAsciiDigit(x[ix]) && char.IsAsciiDigit(y[iy]))
                {
                    int sx = ix, sy = iy;
                    while (ix < x.Length && char.IsAsciiDigit(x[ix])) ix++;
                    while (iy < y.Length && char.IsAsciiDigit(y[iy])) iy++;
                    ReadOnlySpan<char> nx = x.AsSpan(sx, ix - sx).TrimStart('0');
                    ReadOnlySpan<char> ny = y.AsSpan(sy, iy - sy).TrimStart('0');
                    if (nx.Length != ny.Length) return nx.Length.CompareTo(ny.Length);
                    int cmp = nx.CompareTo(ny, StringComparison.Ordinal);
                    if (cmp != 0) return cmp;
                    if ((ix - sx) != (iy - sy)) return (ix - sx).CompareTo(iy - sy);
                }
                else
                {
                    int cmp = char.ToUpperInvariant(x[ix]).CompareTo(char.ToUpperInvariant(y[iy]));
                    if (cmp != 0) return cmp;
                    ix++; iy++;
                }
            }
            return (x.Length - ix).CompareTo(y.Length - iy);
        }
    }
}
