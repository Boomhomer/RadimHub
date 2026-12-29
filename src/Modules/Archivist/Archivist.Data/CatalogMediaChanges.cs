using System.Globalization;
using System.Text.Json.Nodes;

namespace RadimHub.Archivist;

/// <summary>Specification for creating one new record from an image file.</summary>
public sealed record NewImageRecordSpec(string Title, string RelativePath, string FileName, string OriginalName, string? PreferredId = null, string? Type = null);

/// <summary>
/// Image binding mutations on <see cref="NativeCatalog"/>. Every mutation runs inside <see cref="CatalogStore.Commit"/>
/// and never deletes or modifies original image files on disk.
/// </summary>
public sealed partial class NativeCatalog
{
    /// <summary>Sets or replaces the image binding of one logical slot (front, back, or components/i/pages/j).</summary>
    public void SetSlotImage(string recordId, string role, string relativePath, string fileName, string originalName, DateTimeOffset now)
    {
        var record = Record(recordId);
        string normRel = relativePath.Replace('\\', '/').Trim();
        string stableKey = StableKeyFor(record, recordId, role);

        if (role is "front" or "back")
        {
            string side = role == "front" ? "Front" : "Back";
            string prefix = "image" + side;
            record[prefix + "RelativePath"] = normRel;
            record[prefix + "FileName"] = fileName;
            record[prefix + "OriginalName"] = originalName;
            if (stableKey.Length > 0) record[prefix + "Key"] = stableKey;
            record["has" + side + "Image"] = true;
            record.Remove(prefix); // Clear any legacy embedded data: URL when bound to a real file.
            SyncMainDocumentPage(record, role, normRel, fileName, originalName, stableKey);
        }
        else if (TryResolvePage(record, role, out var page))
        {
            page["relativePath"] = normRel;
            page["fileName"] = fileName;
            page["originalName"] = originalName;
            if (stableKey.Length > 0) page["imageKey"] = stableKey;
            page.Remove("image");
        }
        else
        {
            throw new MigrationException("slotMissing", "Cílová strana nebo součást už v záznamu není.");
        }

        Touch(record, now);
    }

    /// <summary>
    /// Removes the image binding from one logical slot in the catalogue.
    /// Does NOT delete or modify any physical file on disk.
    /// </summary>
    public void ClearSlotImage(string recordId, string role, DateTimeOffset now)
    {
        var record = Record(recordId);
        if (role is "front" or "back")
        {
            string side = role == "front" ? "Front" : "Back";
            string prefix = "image" + side;
            record.Remove(prefix);
            record.Remove(prefix + "Key");
            record.Remove(prefix + "ThumbKey");
            record.Remove(prefix + "RelativePath");
            record.Remove(prefix + "FileName");
            record.Remove(prefix + "OriginalName");
            record["has" + side + "Image"] = false;
            ClearMainDocumentPage(record, role);
        }
        else if (TryResolvePage(record, role, out var page))
        {
            page.Remove("image");
            page.Remove("imageKey");
            page.Remove("imageThumbKey");
            page.Remove("relativePath");
            page.Remove("fileName");
            page.Remove("originalName");
        }
        else
        {
            throw new MigrationException("slotMissing", "Cílová strana nebo součást už v záznamu není.");
        }

        Touch(record, now);
    }

    /// <summary>Updates only relativePath and fileName after an R3 physical rename, preserving originalName and all other fields.</summary>
    internal bool UpdateSlotPathAfterRename(string recordId, string role, string newRelativePath, string newFileName, DateTimeOffset now)
    {
        var record = Records.Select(r => r!.AsObject()).FirstOrDefault(r => StrictJson.Text(r["id"]) == recordId);
        if (record == null) return false;
        string normRel = newRelativePath.Replace('\\', '/').Trim();

        if (role is "front" or "back")
        {
            string prefix = role == "front" ? "imageFront" : "imageBack";
            record[prefix + "RelativePath"] = normRel;
            record[prefix + "FileName"] = newFileName;
            SyncMainDocumentPagePath(record, role, normRel, newFileName);
            Touch(record, now);
            return true;
        }
        if (TryResolvePage(record, role, out var page))
        {
            page["relativePath"] = normRel;
            page["fileName"] = newFileName;
            Touch(record, now);
            return true;
        }
        return false;
    }

    /// <summary>Creates one new postcard record per valid image spec, assigning lowest free P-series IDs.</summary>
    public IReadOnlyList<string> AddRecordsFromImages(IReadOnlyList<NewImageRecordSpec> specs, DateTimeOffset now, string? mediaFolder = null)
    {
        var created = new List<string>(specs.Count);
        foreach (var spec in specs)
        {
            var draft = RecordDraft.New();
            if (!string.IsNullOrWhiteSpace(spec.Title)) draft.SetText("title", spec.Title.Trim());
            if (spec.Type != null) draft.SetType(spec.Type);
            string id = !string.IsNullOrWhiteSpace(spec.PreferredId) && !CollectReservedIds(null).Contains(spec.PreferredId)
                ? AddWithId(draft, spec.PreferredId, now)
                : Add(draft, now, mediaFolder);
            SetSlotImage(id, "front", spec.RelativePath, spec.FileName, spec.OriginalName, now);
            created.Add(id);
        }
        return created;
    }

    private static bool TryResolvePage(JsonObject record, string role, out JsonObject page)
    {
        page = null!;
        // Role format: components/{i}/pages/{j}
        var parts = role.Split('/');
        if (parts.Length != 4 || parts[0] != "components" || parts[2] != "pages") return false;
        if (!int.TryParse(parts[1], NumberStyles.None, CultureInfo.InvariantCulture, out int ci) ||
            !int.TryParse(parts[3], NumberStyles.None, CultureInfo.InvariantCulture, out int pi)) return false;
        if (record["components"] is not JsonArray comps || ci < 0 || ci >= comps.Count) return false;
        if (comps[ci] is not JsonObject comp || comp["pages"] is not JsonArray pages || pi < 0 || pi >= pages.Count) return false;
        if (pages[pi] is not JsonObject p) return false;
        page = p;
        return true;
    }

    private static string StableKeyFor(JsonObject record, string recordId, string role)
    {
        if (role == "front") return recordId + "_front";
        if (role == "back") return recordId + "_back";
        var parts = role.Split('/');
        if (parts.Length == 4 && parts[0] == "components" && parts[2] == "pages" &&
            int.TryParse(parts[1], NumberStyles.None, CultureInfo.InvariantCulture, out int ci) &&
            int.TryParse(parts[3], NumberStyles.None, CultureInfo.InvariantCulture, out int pi) &&
            record["components"] is JsonArray comps && ci >= 0 && ci < comps.Count &&
            comps[ci] is JsonObject comp && comp["pages"] is JsonArray pages && pi >= 0 && pi < pages.Count &&
            pages[pi] is JsonObject page)
        {
            string? cid = StrictJson.Text(comp["id"]);
            string? pid = StrictJson.Text(page["id"]);
            if (!string.IsNullOrWhiteSpace(cid) && !string.IsNullOrWhiteSpace(pid))
                return $"{recordId}_{cid}_{pid}";
        }
        return "";
    }

    private static void SyncMainDocumentPage(JsonObject record, string role, string relPath, string fileName, string originalName, string stableKey)
    {
        string legacyField = role == "front" ? "imageFront" : "imageBack";
        if (record["components"] is not JsonArray comps) return;
        foreach (var comp in comps.OfType<JsonObject>())
        {
            if (StrictJson.Text(comp["componentType"]) != "mainDocument") continue;
            if (comp["pages"] is not JsonArray pages) continue;
            foreach (var page in pages.OfType<JsonObject>())
            {
                if (StrictJson.Text(page["legacyImageField"]) != legacyField) continue;
                page["relativePath"] = relPath;
                page["fileName"] = fileName;
                page["originalName"] = originalName;
                if (stableKey.Length > 0) page["imageKey"] = stableKey;
                page.Remove("image");
            }
        }
    }

    private static void SyncMainDocumentPagePath(JsonObject record, string role, string relPath, string fileName)
    {
        string legacyField = role == "front" ? "imageFront" : "imageBack";
        if (record["components"] is not JsonArray comps) return;
        foreach (var comp in comps.OfType<JsonObject>())
        {
            if (StrictJson.Text(comp["componentType"]) != "mainDocument") continue;
            if (comp["pages"] is not JsonArray pages) continue;
            foreach (var page in pages.OfType<JsonObject>())
            {
                if (StrictJson.Text(page["legacyImageField"]) != legacyField) continue;
                page["relativePath"] = relPath;
                page["fileName"] = fileName;
            }
        }
    }

    private static void ClearMainDocumentPage(JsonObject record, string role)
    {
        string legacyField = role == "front" ? "imageFront" : "imageBack";
        if (record["components"] is not JsonArray comps) return;
        foreach (var comp in comps.OfType<JsonObject>())
        {
            if (StrictJson.Text(comp["componentType"]) != "mainDocument") continue;
            if (comp["pages"] is not JsonArray pages) continue;
            foreach (var page in pages.OfType<JsonObject>())
            {
                if (StrictJson.Text(page["legacyImageField"]) != legacyField) continue;
                page.Remove("image");
                page.Remove("imageKey");
                page.Remove("imageThumbKey");
                page.Remove("relativePath");
                page.Remove("fileName");
                page.Remove("originalName");
            }
        }
    }
}

/// <summary>
/// Resolves a user-picked image file against the attached media folder according to R3 (08B):
/// - If the file already lies inside the media folder: preserve its original name and location.
/// - If the file is outside the media folder: copy it into the media folder using the R3 stable filename,
///   never overwriting an existing file.
/// </summary>
public static class MediaFileAttachment
{
    public sealed record AttachedFile(string RelativePath, string FileName, string OriginalName, bool CopiedIntoMediaFolder);

    public static AttachedFile ResolveOrCopy(string mediaFolder, string sourceFilePath, string stableTargetFileName)
    {
        if (string.IsNullOrWhiteSpace(mediaFolder))
            throw new MigrationException("noMediaFolder", "Nejprve nastavte složku médií katalogu.");
        if (string.IsNullOrWhiteSpace(sourceFilePath) || !File.Exists(sourceFilePath))
            throw new MigrationException("fileMissing", "Vybraný soubor neexistuje.");

        string fullSource = Path.GetFullPath(sourceFilePath);
        string originalName = Path.GetFileName(fullSource);

        // Validate format by magic header bytes (never trust extension alone).
        using (var probe = new FileStream(fullSource, FileMode.Open, FileAccess.Read, FileShare.Read))
        {
            if (probe.Length <= 0)
                throw new MigrationException("emptyImage", "Vybraný soubor je prázdný.");
            if (probe.Length > ArchivistImageService.MaxFileBytes)
                throw new MigrationException("imageTooLarge", $"Soubor přesahuje limit {ArchivistImageService.MaxFileBytes / (1024 * 1024)} MB.");
            Span<byte> head = stackalloc byte[ImageFormat.HeaderBytes];
            int read = probe.Read(head);
            if (ImageFormat.Of(head[..read]) == ImageFormat.Unknown)
                throw new MigrationException("unsupportedImage", "Vybraný soubor není podporovaný obrazový formát.");
        }

        using var root = MediaRoot.Open(mediaFolder);
        string fullRoot = root.FullPath;
        string rootPrefix = fullRoot.EndsWith(Path.DirectorySeparatorChar) ? fullRoot : fullRoot + Path.DirectorySeparatorChar;

        // Case 1: Existing file already inside the attached media folder -> keep original name and location (08B).
        if (fullSource.StartsWith(rootPrefix, StringComparison.OrdinalIgnoreCase))
        {
            string rel = Path.GetRelativePath(fullRoot, fullSource).Replace('\\', '/');
            if (RelativePath.Refusal(rel, out _) is { } refusal)
                throw new PathRefusedException(refusal);
            using var verified = root.OpenRead(rel); // Verifies no symlinks/junctions on any segment.
            return new AttachedFile(rel, originalName, originalName, CopiedIntoMediaFolder: false);
        }

        // Case 2: External file -> copy into media folder using R3 stable name, NEVER overwriting existing file.
        if (RelativePath.Refusal(stableTargetFileName, out var segs) is { } targetRefusal || segs.Length != 1)
            throw new MigrationException("invalidTargetName", "Nelze vytvořit platný cílový název souboru.");

        string destPath = Path.Combine(fullRoot, stableTargetFileName);
        if (Path.Exists(destPath))
            throw new MigrationException("targetExists", $"Soubor „{stableTargetFileName}“ už ve složce médií existuje. Originály se automaticky nepřepisují.");

        string tempPath = Path.Combine(fullRoot, $".archivist-copy-{Guid.NewGuid():N}.tmp");
        try
        {
            File.Copy(fullSource, tempPath, overwrite: false);
            File.Move(tempPath, destPath, overwrite: false);
        }
        catch
        {
            try { if (File.Exists(tempPath)) File.Delete(tempPath); } catch (IOException) { }
            throw;
        }

        return new AttachedFile(stableTargetFileName, stableTargetFileName, originalName, CopiedIntoMediaFolder: true);
    }
}
