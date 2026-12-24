using System.Globalization;
using System.Text.Json.Nodes;

namespace RadimHub.Archivist;

/// <summary>
/// HER-14-01: authoritative multi-page structural mutations on <see cref="NativeCatalog"/>.
/// Addresses every page by stable <see cref="PageRef"/> (<c>componentId</c>, <c>pageId</c>) rather than array index.
/// Reordering never changes page IDs, panel IDs, or file paths; removing a page never deletes physical files on disk.
/// </summary>
public sealed partial class NativeCatalog
{
    public static bool TryResolvePageById(JsonObject record, PageRef pageRef, out JsonObject component, out JsonArray pages, out JsonObject page, out int pageIndex)
    {
        component = null!; pages = null!; page = null!; pageIndex = -1;
        if (!pageRef.IsValid || record["components"] is not JsonArray comps) return false;
        foreach (var cNode in comps)
        {
            if (cNode is not JsonObject c || !string.Equals(StrictJson.Text(c["id"]), pageRef.ComponentId, StringComparison.Ordinal)) continue;
            if (c["pages"] is not JsonArray pArr) return false;
            for (int j = 0; j < pArr.Count; j++)
            {
                if (pArr[j] is JsonObject p && string.Equals(StrictJson.Text(p["id"]), pageRef.PageId, StringComparison.Ordinal))
                {
                    component = c; pages = pArr; page = p; pageIndex = j;
                    return true;
                }
            }
        }
        return false;
    }

    private static JsonObject EnsureMainComponent(JsonObject record)
    {
        if (record["components"] is not JsonArray comps)
        {
            comps = new JsonArray();
            record["components"] = comps;
        }
        foreach (var cNode in comps)
            if (cNode is JsonObject c && StrictJson.Text(c["componentType"]) == "mainDocument")
            {
                if (c["pages"] is not JsonArray) c["pages"] = new JsonArray();
                return c;
            }
        var main = new JsonObject
        {
            ["id"] = "main-document",
            ["componentType"] = "mainDocument",
            ["label"] = "Hlavní dokument",
            ["order"] = 0,
            ["pages"] = new JsonArray()
        };
        comps.Insert(0, main);
        return main;
    }

    /// <summary>Adds a new page to a component (defaults to main-document) with a guaranteed unique stable pageId.</summary>
    public PageRef AddDocumentPage(string recordId, string? componentId, string label, string role, string side, string? panelId, int? insertAt, DateTimeOffset now)
    {
        var record = Record(recordId);
        JsonObject comp = string.IsNullOrWhiteSpace(componentId)
            ? EnsureMainComponent(record)
            : (record["components"] as JsonArray)?.OfType<JsonObject>().FirstOrDefault(c => StrictJson.Text(c["id"]) == componentId)
              ?? throw new MigrationException("componentMissing", "Cílová součást už v záznamu není.");
        var pages = comp["pages"] as JsonArray ?? (JsonArray)(comp["pages"] = new JsonArray());
        string cid = StrictJson.Text(comp["id"]) ?? "main-document";
        string prefix = role switch { "cover" => "cover", "board" => "board", "panel" => "panel", "detail" => "detail", "overview" => "overview", _ => "page" };
        int n = 1;
        while (pages.OfType<JsonObject>().Any(p => StrictJson.Text(p["id"]) == $"{prefix}-{n}")) n++;
        string pid = $"{prefix}-{n}";

        int pos = insertAt is { } at ? Math.Clamp(at, 0, pages.Count) : pages.Count;
        var node = RecordSchema.ExtraPage(pid, string.IsNullOrWhiteSpace(label) ? $"Strana {pos + 1}" : label.Trim(), pos, role: role, side: side, panelId: panelId);
        pages.Insert(pos, node);
        RenumberPageOrders(pages);
        Touch(record, now);
        return new PageRef(cid, pid);
    }

    /// <summary>Adds one physical panel (side A, and optionally side B sharing panelId) to an accordionFold record.</summary>
    public (PageRef SideA, PageRef? SideB) AddAccordionPanel(string recordId, bool doubleSided, int? insertAtPanel, DateTimeOffset now)
    {
        var record = Record(recordId);
        var main = EnsureMainComponent(record);
        var pages = main["pages"]!.AsArray();
        string cid = StrictJson.Text(main["id"]) ?? "main-document";
        int n = 1;
        while (pages.OfType<JsonObject>().Any(p =>
            string.Equals(StrictJson.Text(p["panelId"]), $"panel-{n}", StringComparison.Ordinal) ||
            string.Equals(StrictJson.Text(p["id"]), $"panel-{n}-a", StringComparison.Ordinal))) n++;
        string panelId = $"panel-{n}";

        int insertIndex = pages.Count;
        if (insertAtPanel is { } pIdx && pIdx >= 0)
        {
            var seen = new List<string>();
            for (int i = 0; i < pages.Count; i++)
            {
                string key = StrictJson.Text(pages[i]?["panelId"]) ?? StrictJson.Text(pages[i]?["id"]) ?? i.ToString(CultureInfo.InvariantCulture);
                if (!seen.Contains(key))
                {
                    if (seen.Count == pIdx) { insertIndex = i; break; }
                    seen.Add(key);
                }
            }
        }

        string idA = $"{panelId}-a";
        var pageA = RecordSchema.ExtraPage(idA, $"Panel {n} – A", insertIndex, role: "panel", side: "A", panelId: panelId);
        pages.Insert(insertIndex, pageA);
        PageRef? refB = null;
        if (doubleSided)
        {
            string idB = $"{panelId}-b";
            var pageB = RecordSchema.ExtraPage(idB, $"Panel {n} – B", insertIndex + 1, role: "panel", side: "B", panelId: panelId);
            pages.Insert(insertIndex + 1, pageB);
            refB = new PageRef(cid, idB);
        }
        RenumberPageOrders(pages);
        Touch(record, now);
        return (new PageRef(cid, idA), refB);
    }

    /// <summary>Reorders a page within its component WITHOUT changing its stable pageId, panelId, or file paths.</summary>
    public void MoveDocumentPage(string recordId, PageRef pageRef, int newIndex, DateTimeOffset now)
    {
        var record = Record(recordId);
        if (!TryResolvePageById(record, pageRef, out _, out var pages, out var page, out int oldIndex))
            throw new MigrationException("slotMissing", "Cílová strana už v záznamu není.");
        int target = Math.Clamp(newIndex, 0, pages.Count - 1);
        if (target == oldIndex) return;
        var cloned = page.DeepClone();
        pages.RemoveAt(oldIndex);
        pages.Insert(target, cloned);
        RenumberPageOrders(pages);
        Touch(record, now);
    }

    /// <summary>Moves all sides (A and B) of a physical accordion panel together without changing IDs or file paths.</summary>
    public void MoveAccordionPanel(string recordId, string panelId, int newPanelIndex, DateTimeOffset now)
    {
        var record = Record(recordId);
        var main = EnsureMainComponent(record);
        var pages = main["pages"]!.AsArray();
        var groups = new List<(string Key, List<JsonObject> Items)>();
        foreach (var p in pages.OfType<JsonObject>())
        {
            string key = StrictJson.Text(p["panelId"]) ?? StrictJson.Text(p["id"]) ?? "";
            var existing = groups.FirstOrDefault(g => g.Key == key);
            if (existing.Items == null) groups.Add((key, [p]));
            else existing.Items.Add(p);
        }
        int oldIdx = groups.FindIndex(g => g.Key == panelId);
        if (oldIdx < 0) return;
        int target = Math.Clamp(newPanelIndex, 0, groups.Count - 1);
        if (target == oldIdx) return;
        var moved = groups[oldIdx];
        groups.RemoveAt(oldIdx);
        groups.Insert(target, moved);

        var rebuilt = new JsonArray();
        foreach (var g in groups)
            foreach (var item in g.Items)
                rebuilt.Add(item.DeepClone());
        main["pages"] = rebuilt;
        RenumberPageOrders(rebuilt);
        Touch(record, now);
    }

    /// <summary>Updates label, role, physical existence, physical condition, and per-page note by stable PageRef.</summary>
    public void UpdateDocumentPage(string recordId, PageRef pageRef, string? label = null, string? role = null,
        PageExistence? existence = null, PageCondition? condition = null, string? note = null, DateTimeOffset now = default)
    {
        var record = Record(recordId);
        if (!TryResolvePageById(record, pageRef, out _, out _, out var page, out _))
            throw new MigrationException("slotMissing", "Cílová strana už v záznamu není.");
        if (label != null) page["pageLabel"] = label.Trim();
        if (role != null) page["pageRole"] = role;
        if (existence is { } ex) page["physicalState"] = DocumentStructure.FormatExistence(ex);
        if (condition is { } cond) page["condition"] = DocumentStructure.FormatCondition(cond);
        if (note != null)
        {
            if (note.Trim().Length == 0) page.Remove("pageNote");
            else page["pageNote"] = note.Trim();
        }
        Touch(record, now == default ? DateTimeOffset.UtcNow : now);
    }

    /// <summary>Removes a page entry from the catalog (NEVER deletes physical files on disk) and updates cover fallback if needed.</summary>
    public void RemoveDocumentPage(string recordId, PageRef pageRef, DateTimeOffset now)
    {
        var record = Record(recordId);
        if (!TryResolvePageById(record, pageRef, out _, out var pages, out _, out int idx))
            throw new MigrationException("slotMissing", "Cílová strana už v záznamu není.");
        pages.RemoveAt(idx);
        RenumberPageOrders(pages);
        if (DocumentStructure.ReadCoverRef(record) == pageRef)
            record.Remove("coverPageRef");
        SyncCoverPreview(record);
        Touch(record, now);
    }

    /// <summary>Binds an image file to a page by stable PageRef and syncs cover preview if applicable.</summary>
    public void SetPageImageById(string recordId, PageRef pageRef, string relativePath, string fileName, string originalName, DateTimeOffset now)
    {
        var record = Record(recordId);
        if (!TryResolvePageById(record, pageRef, out _, out _, out var page, out _))
            throw new MigrationException("slotMissing", "Cílová strana už v záznamu není.");
        string normRel = relativePath.Replace('\\', '/').Trim();
        string stableKey = $"{recordId}_{pageRef.ComponentId}_{pageRef.PageId}";
        page["relativePath"] = normRel;
        page["fileName"] = fileName;
        page["originalName"] = originalName;
        page["imageKey"] = stableKey;
        page.Remove("image");
        if (StrictJson.Text(page["physicalState"]) == "missing")
            page["physicalState"] = "present";
        SyncCoverPreview(record);
        Touch(record, now);
    }

    /// <summary>Unlinks the image from a page by stable PageRef without deleting the page entry or the physical file on disk.</summary>
    public void ClearPageImageById(string recordId, PageRef pageRef, DateTimeOffset now)
    {
        var record = Record(recordId);
        if (!TryResolvePageById(record, pageRef, out _, out _, out var page, out _))
            throw new MigrationException("slotMissing", "Cílová strana už v záznamu není.");
        page.Remove("image");
        page.Remove("imageKey");
        page.Remove("imageThumbKey");
        page.Remove("relativePath");
        page.Remove("fileName");
        page.Remove("originalName");
        SyncCoverPreview(record);
        Touch(record, now);
    }

    /// <summary>Sets or clears the explicit cover page by stable PageRef and keeps imageFrontRelativePath synced for gallery/1.3.0 compat.</summary>
    public void SetCoverPage(string recordId, PageRef? pageRef, DateTimeOffset now)
    {
        var record = Record(recordId);
        if (pageRef is { } target)
        {
            if (!TryResolvePageById(record, target, out _, out _, out _, out _))
                throw new MigrationException("slotMissing", "Vybraná titulní strana už v záznamu není.");
            record["coverPageRef"] = new JsonObject { ["componentId"] = target.ComponentId, ["pageId"] = target.PageId };
        }
        else
        {
            record.Remove("coverPageRef");
        }
        SyncCoverPreview(record);
        Touch(record, now);
    }

    private static void SyncCoverPreview(JsonObject record)
    {
        string type = StrictJson.Text(record["documentType"]) ?? "";
        if (!RecordSchema.IsMultiPageType(type)) return;
        var overview = DocumentStructure.Read(new CatalogItem(record));
        var cover = overview.CoverPage;
        if (cover is { RelativePath.Length: > 0 })
        {
            record["imageFrontRelativePath"] = cover.RelativePath;
            record["imageFrontFileName"] = cover.FileName.Length > 0 ? cover.FileName : Path.GetFileName(cover.RelativePath);
            record["hasFrontImage"] = true;
            // Mark that cover page as mirrored if it is the mainDocument cover so R3 doesn't flag a false shared-file conflict
            if (TryResolvePageById(record, cover.Ref, out _, out _, out var pageObj, out _))
            {
                // Clear previous cover mirror flags on other pages first
                if (record["components"] is JsonArray comps)
                    foreach (var c in comps.OfType<JsonObject>())
                        if (c["pages"] is JsonArray ps)
                            foreach (var p in ps.OfType<JsonObject>())
                                if (StrictJson.Text(p["legacyImageField"]) == "imageFront")
                                    p.Remove("legacyImageField");
                if (cover.IsMainDocument)
                    pageObj["legacyImageField"] = "imageFront";
            }
        }
    }

    private static void RenumberPageOrders(JsonArray pages)
    {
        for (int i = 0; i < pages.Count; i++)
            if (pages[i] is JsonObject p)
                p["pageOrder"] = i;
    }
}
