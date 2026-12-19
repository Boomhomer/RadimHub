using System.Globalization;
using System.Text.Json;
using System.Text.Json.Nodes;

namespace RadimHub.Archivist;

/// <summary>Status of one item in an R3 image filename unification plan.</summary>
public enum RenameItemStatus
{
    Ready,
    AlreadyCanonical,
    MissingFile,
    TargetExistsCollision,
    BatchCollision,
    SharedFileConflict,
    InvalidSourcePath,
    InvalidTargetName,
    UnstablePartId,
    EmbeddedOrNoPath
}

/// <summary>One planned item in the read-only R3 rename preview.</summary>
public sealed record ImageRenameItem(
    string RecordId,
    string Role,
    string SideLabel,
    string CurrentRelativePath,
    string CurrentFileName,
    string ProposedRelativePath,
    string ProposedFileName,
    string DirectoryRelative,
    RenameItemStatus Status,
    string Reason,
    bool IsCaseOnly);

/// <summary>Read-only R3 rename preview plan. Creating a plan never modifies files or the catalogue.</summary>
public sealed class ImageRenamePlan
{
    public IReadOnlyList<ImageRenameItem> Items { get; }
    public int ReadyCount { get; }
    public int AlreadyCanonicalCount { get; }
    public int CollisionCount { get; }
    public int MissingCount { get; }
    public int OtherConflictCount { get; }

    internal ImageRenamePlan(IReadOnlyList<ImageRenameItem> items)
    {
        Items = items;
        ReadyCount = items.Count(i => i.Status == RenameItemStatus.Ready);
        AlreadyCanonicalCount = items.Count(i => i.Status == RenameItemStatus.AlreadyCanonical);
        CollisionCount = items.Count(i => i.Status is RenameItemStatus.TargetExistsCollision or RenameItemStatus.BatchCollision);
        MissingCount = items.Count(i => i.Status == RenameItemStatus.MissingFile);
        OtherConflictCount = items.Count(i => i.Status is RenameItemStatus.SharedFileConflict or RenameItemStatus.InvalidSourcePath or RenameItemStatus.InvalidTargetName or RenameItemStatus.UnstablePartId or RenameItemStatus.EmbeddedOrNoPath);
    }

    /// <summary>Builds a strictly read-only preview of R3 filename unification for the requested scope.</summary>
    /// <param name="scopeRecordIds">Null for the entire catalogue, or a set of record IDs for single/selected scope.</param>
    public static ImageRenamePlan Build(NativeCatalog catalog, string mediaFolder, IReadOnlySet<string>? scopeRecordIds = null)
    {
        using var root = MediaRoot.Open(mediaFolder);
        string fullRoot = root.FullPath;

        // Inspect ALL declared slots across the entire catalogue so shared-file conflicts are always detected,
        // even when the user previews only a single record or selection.
        var allDeclared = MediaSlot.Declared(catalog).ToArray();
        // Precompute distinct logical uses per normalized path in O(N) across the entire catalogue
        // (front/back mirrored in mainDocument page on the same record counts as one logical use).
        var distinctUsesByPath = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
        var byPathAndRecord = new Dictionary<string, Dictionary<string, (int NonPage, int Page)>>(StringComparer.OrdinalIgnoreCase);
        foreach (var s in allDeclared)
        {
            if (s.Path.Length == 0 || RelativePath.Refusal(s.Path, out var segs) != null) continue;
            string norm = string.Join('/', segs);
            if (!byPathAndRecord.TryGetValue(norm, out var recMap))
                byPathAndRecord[norm] = recMap = new Dictionary<string, (int, int)>(StringComparer.Ordinal);
            var cur = recMap.GetValueOrDefault(s.RecordId);
            recMap[s.RecordId] = s.IsPage ? (cur.NonPage, cur.Page + 1) : (cur.NonPage + 1, cur.Page);
        }
        foreach (var (norm, recMap) in byPathAndRecord)
        {
            int total = 0;
            foreach (var (nonPage, page) in recMap.Values)
                total += nonPage > 0 ? nonPage : page;
            distinctUsesByPath[norm] = total;
        }

        // Map mainDocument legacy front/back pages so we don't duplicate front/back slots when components mirror them.
        var scoped = scopeRecordIds == null
            ? allDeclared
            : [.. allDeclared.Where(s => scopeRecordIds.Contains(s.RecordId))];

        // Deduplicate component pages that merely mirror imageFront/imageBack on the same record+path.
        var frontBackPaths = scoped.Where(s => !s.IsPage && s.Path.Length > 0)
            .Select(s => (s.RecordId, Norm: s.Path.Replace('\\', '/').Trim().ToLowerInvariant()))
            .ToHashSet();

        var preliminary = new List<ImageRenameItem>();
        foreach (var slot in scoped)
        {
            if (slot.IsPage && slot.Path.Length > 0 && frontBackPaths.Contains((slot.RecordId, slot.Path.Replace('\\', '/').Trim().ToLowerInvariant())))
                continue;

            string sideLabel = StableImageNaming.DescribeRole(slot);

            if (slot.Path.Length == 0)
            {
                preliminary.Add(new(slot.RecordId, slot.Role, sideLabel, "", slot.FileName, "", "", "", RenameItemStatus.EmbeddedOrNoPath,
                    slot.Embedded ? "Obrázek je vložený přímo v katalogu, není to soubor na disku." : "Vazba nemá relativní cestu k souboru.", false));
                continue;
            }

            if (RelativePath.Refusal(slot.Path, out var segs) is { } srcRefusal)
            {
                preliminary.Add(new(slot.RecordId, slot.Role, sideLabel, slot.Path, slot.FileName, "", "", "", RenameItemStatus.InvalidSourcePath,
                    $"Neplatná zdrojová cesta ({srcRefusal}).", false));
                continue;
            }

            string normSrcRel = string.Join('/', segs);
            string dirRel = segs.Length > 1 ? string.Join('/', segs[..^1]) : "";
            string curName = segs[^1];

            if (!StableImageNaming.TryBuildTargetFileName(slot, curName, out string targetName, out string? nameError))
            {
                var status = nameError == "unstablePartId" ? RenameItemStatus.UnstablePartId : RenameItemStatus.InvalidTargetName;
                string msg = nameError == "unstablePartId"
                    ? "Součást nebo strana nemá stabilní textové ID."
                    : $"Nelze vytvořit platný cílový název ({nameError}).";
                preliminary.Add(new(slot.RecordId, slot.Role, sideLabel, normSrcRel, curName, "", "", dirRel, status, msg, false));
                continue;
            }

            string targetRel = dirRel.Length > 0 ? dirRel + "/" + targetName : targetName;
            if (RelativePath.Refusal(targetRel, out _) is { } targetPathRefusal)
            {
                preliminary.Add(new(slot.RecordId, slot.Role, sideLabel, normSrcRel, curName, targetRel, targetName, dirRel, RenameItemStatus.InvalidTargetName,
                    $"Cílová cesta porušuje pravidla Windows ({targetPathRefusal}).", false));
                continue;
            }

            // Check shared file conflict (same physical file referenced by multiple distinct slots).
            // Exclude the known mainDocument mirror pair (same record, front/back + its mirrored page).
            int distinctUses = distinctUsesByPath.GetValueOrDefault(normSrcRel);
            if (distinctUses > 1)
            {
                preliminary.Add(new(slot.RecordId, slot.Role, sideLabel, normSrcRel, curName, targetRel, targetName, dirRel, RenameItemStatus.SharedFileConflict,
                    $"Stejný soubor používá více katalogových vazeb ({distinctUses}). Nejprve vyřešte sdílené vazby.", false));
                continue;
            }

            // Verify source file physically exists via MediaRoot (no symlink/junction traversal).
            bool exists;
            try { using var s = root.OpenRead(normSrcRel); exists = true; }
            catch (PathRefusedException)
            {
                preliminary.Add(new(slot.RecordId, slot.Role, sideLabel, normSrcRel, curName, targetRel, targetName, dirRel, RenameItemStatus.InvalidSourcePath,
                    "Zdrojový soubor nebo nadřazená složka je symbolický odkaz / junction.", false));
                continue;
            }
            catch (Exception ex) when (ex is FileNotFoundException or DirectoryNotFoundException) { exists = false; }
            catch (IOException) { exists = true; } // Locked or unreadable now, still present.

            if (!exists)
            {
                preliminary.Add(new(slot.RecordId, slot.Role, sideLabel, normSrcRel, curName, targetRel, targetName, dirRel, RenameItemStatus.MissingFile,
                    "Zdrojový soubor ve složce médií chybí.", false));
                continue;
            }

            // Exact ordinal match -> already canonical!
            if (string.Equals(curName, targetName, StringComparison.Ordinal))
            {
                preliminary.Add(new(slot.RecordId, slot.Role, sideLabel, normSrcRel, curName, targetRel, targetName, dirRel, RenameItemStatus.AlreadyCanonical,
                    "Soubor už má stabilní název podle R3.", false));
                continue;
            }

            // Case-only difference (e.g. .JPG -> .jpg) on case-insensitive Windows filesystem.
            bool caseOnly = string.Equals(curName, targetName, StringComparison.OrdinalIgnoreCase);
            if (!caseOnly)
            {
                string fullTarget = Path.Combine([fullRoot, .. targetRel.Split('/')]);
                if (Path.Exists(fullTarget))
                {
                    preliminary.Add(new(slot.RecordId, slot.Role, sideLabel, normSrcRel, curName, targetRel, targetName, dirRel, RenameItemStatus.TargetExistsCollision,
                        "Cílový soubor ve složce už existuje – originály se nepřepisují.", false));
                    continue;
                }
            }

            preliminary.Add(new(slot.RecordId, slot.Role, sideLabel, normSrcRel, curName, targetRel, targetName, dirRel, RenameItemStatus.Ready,
                caseOnly ? "Změna velikosti písmen (např. přípony)." : "Připraveno k přejmenování.", caseOnly));
        }

        // Check batch-internal collisions (case-insensitive target path shared by 2+ Ready items).
        var targetCounts = preliminary.Where(i => i.Status == RenameItemStatus.Ready)
            .GroupBy(i => i.ProposedRelativePath, StringComparer.OrdinalIgnoreCase)
            .ToDictionary(g => g.Key, g => g.Count(), StringComparer.OrdinalIgnoreCase);

        var finalItems = preliminary.Select(item =>
            item.Status == RenameItemStatus.Ready && targetCounts.GetValueOrDefault(item.ProposedRelativePath) > 1
                ? item with { Status = RenameItemStatus.BatchCollision, Reason = "Kolize cílového názvu s jinou položkou v této dávce." }
                : item).ToArray();

        return new ImageRenamePlan(finalItems);
    }
}

/// <summary>R3 stable filename convention helpers (08A).</summary>
public static class StableImageNaming
{
    public static string DescribeRole(MediaSlot slot) => slot.Role switch
    {
        "front" => "Líc",
        "back" => "Rub",
        _ => slot.PartId is JsonArray { Count: 2 } pair
            ? $"{StrictJson.Text(pair[0]) ?? "?"} / {StrictJson.Text(pair[1]) ?? "?"}"
            : slot.Role
    };

    /// <summary>Builds the R3 stable filename for a new file created for a slot (e.g. P000010_front.jpg).</summary>
    public static string ForNewFile(string recordId, string role, string? componentId, string? pageId, string sourceFileName)
    {
        string ext = Path.GetExtension(sourceFileName).ToLowerInvariant();
        if (string.IsNullOrEmpty(ext)) ext = ".jpg";
        string stem = role switch
        {
            "front" => $"{recordId}_front",
            "back" => $"{recordId}_back",
            _ => !string.IsNullOrWhiteSpace(componentId) && !string.IsNullOrWhiteSpace(pageId)
                ? $"{recordId}_{componentId}_{pageId}"
                : throw new MigrationException("unstablePartId", "Součást nebo strana nemá stabilní ID.")
        };
        string name = stem + ext;
        string? refusal = RelativePath.Refusal(name, out var segs);
        if (refusal != null || segs.Length != 1)
            throw new MigrationException("invalidTargetName", $"Neplatný název souboru ({refusal ?? "invalidName"}).");
        return name;
    }

    public static bool TryBuildTargetFileName(MediaSlot slot, string currentFileName, out string targetFileName, out string? error)
    {
        targetFileName = ""; error = null;
        string ext = Path.GetExtension(currentFileName);
        if (string.IsNullOrEmpty(ext)) { error = "noExtension"; return false; }
        string extLower = ext.ToLowerInvariant();

        string stem;
        if (slot.Role == "front") stem = $"{slot.RecordId}_front";
        else if (slot.Role == "back") stem = $"{slot.RecordId}_back";
        else
        {
            if (slot.PartId is not JsonArray { Count: 2 } ids) { error = "unstablePartId"; return false; }
            string? compId = StrictJson.Text(ids[0]);
            string? pageId = StrictJson.Text(ids[1]);
            if (string.IsNullOrWhiteSpace(compId) || string.IsNullOrWhiteSpace(pageId)) { error = "unstablePartId"; return false; }
            stem = $"{slot.RecordId}_{compId}_{pageId}";
        }

        string candidate = stem + extLower;
        string? refusal = RelativePath.Refusal(candidate, out var segs);
        if (refusal != null || segs.Length != 1)
        {
            error = refusal ?? "invalidName";
            return false;
        }
        targetFileName = candidate;
        return true;
    }
}

/// <summary>Outcome of one item in an executed R3 rename batch.</summary>
public enum RenameExecutionStatus { Renamed, Skipped, Failed, RolledBack }

public sealed record ImageRenameOutcome(ImageRenameItem Item, RenameExecutionStatus Status, string Message);

public sealed record ImageRenameResult(
    OpenCatalog Catalog,
    IReadOnlyList<ImageRenameOutcome> Outcomes,
    bool CatalogCommitted,
    bool RolledBack,
    bool RecoveryPending,
    string SummaryMessage)
{
    public int RenamedCount => Outcomes.Count(o => o.Status == RenameExecutionStatus.Renamed);
    public int SkippedCount => Outcomes.Count(o => o.Status == RenameExecutionStatus.Skipped);
    public int FailedCount => Outcomes.Count(o => o.Status == RenameExecutionStatus.Failed);
}

public sealed record RenameRecoveryResult(bool HadJournal, bool Resolved, OpenCatalog Catalog, int ReconciledCount, int ConflictCount, string Message);

/// <summary>
/// Executes R3 physical renames in-place inside the media folder with a minimal per-catalogue crash-recovery journal
/// (<c>rename-journal.json</c>) and atomic <see cref="CatalogStore.Commit"/>. Never overwrites an existing file,
/// even during rollback or recovery.
/// </summary>
public static class ImageRenameEngine
{
    public const string JournalFileName = "rename-journal.json";

    public static bool HasPendingJournal(OpenCatalog open) => File.Exists(Path.Combine(open.Folder, JournalFileName));

    /// <summary>
    /// Executes all <see cref="RenameItemStatus.Ready"/> items in <paramref name="plan"/>.
    /// </summary>
    /// <param name="beforeCommitHook">Internal test seam invoked after physical renames and before catalog commit (e.g. to simulate failure/crash).</param>
    public static ImageRenameResult Execute(
        CatalogStore store,
        OpenCatalog open,
        string mediaFolder,
        ImageRenamePlan plan,
        IProgress<double>? progress = null,
        CancellationToken token = default,
        Action? beforeCommitHook = null)
    {
        if (HasPendingJournal(open))
            throw new MigrationException("pendingJournal", "Z předchozího přerušeného přejmenování zůstal nedokončený záznam. Nejprve proveďte zotavení.");

        using var root = MediaRoot.Open(mediaFolder);
        string fullRoot = root.FullPath;
        string journalPath = Path.Combine(open.Folder, JournalFileName);

        var outcomes = new List<ImageRenameOutcome>(plan.Items.Count);
        var physicallyRenamed = new List<ImageRenameItem>();

        foreach (var item in plan.Items.Where(i => i.Status != RenameItemStatus.Ready))
            outcomes.Add(new(item, RenameExecutionStatus.Skipped, item.Reason));

        var ready = plan.Items.Where(i => i.Status == RenameItemStatus.Ready).ToArray();
        if (ready.Length == 0)
            return new(open, outcomes, CatalogCommitted: true, RolledBack: false, RecoveryPending: false, "Žádný soubor nevyžaduje přejmenování.");

        // Write initial journal before touching any file on disk.
        WriteJournal(journalPath, mediaFolder, physicallyRenamed);

        for (int i = 0; i < ready.Length; i++)
        {
            if (token.IsCancellationRequested)
            {
                for (int k = i; k < ready.Length; k++)
                    outcomes.Add(new(ready[k], RenameExecutionStatus.Skipped, "Zrušeno uživatelem."));
                break;
            }

            var item = ready[i];
            try
            {
                // Re-verify source via MediaRoot right before physical rename (guards against concurrent changes / symlinks).
                using (var check = root.OpenRead(item.CurrentRelativePath)) { }

                string srcFull = Path.Combine([fullRoot, .. item.CurrentRelativePath.Split('/')]);
                string dstFull = Path.Combine([fullRoot, .. item.ProposedRelativePath.Split('/')]);

                if (!item.IsCaseOnly && Path.Exists(dstFull))
                {
                    outcomes.Add(new(item, RenameExecutionStatus.Failed, "Cílový soubor vznikl před provedením – přeskočeno bez přepsání."));
                    continue;
                }

                RenamePhysical(srcFull, dstFull, item.IsCaseOnly);
                physicallyRenamed.Add(item);
                WriteJournal(journalPath, mediaFolder, physicallyRenamed);
                outcomes.Add(new(item, RenameExecutionStatus.Renamed, "Přejmenováno."));
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or PathRefusedException)
            {
                outcomes.Add(new(item, RenameExecutionStatus.Failed, $"Soubor se nepodařilo přejmenovat: {ex.Message}"));
            }

            progress?.Report((double)(i + 1) / ready.Length);
        }

        if (physicallyRenamed.Count == 0)
        {
            TryDeleteFile(journalPath);
            return new(open, outcomes, CatalogCommitted: true, RolledBack: false, RecoveryPending: false, "Žádný soubor nebyl přejmenován.");
        }

        // Atomically commit all physically renamed paths to catalog.json.
        try
        {
            beforeCommitHook?.Invoke();
            var updated = store.Commit(open, cat =>
            {
                var now = DateTimeOffset.UtcNow;
                foreach (var item in physicallyRenamed)
                    cat.UpdateSlotPathAfterRename(item.RecordId, item.Role, item.ProposedRelativePath, item.ProposedFileName, now);
            }, CancellationToken.None);

            TryDeleteFile(journalPath);
            int renamed = outcomes.Count(o => o.Status == RenameExecutionStatus.Renamed);
            int skipped = outcomes.Count(o => o.Status == RenameExecutionStatus.Skipped);
            int failed = outcomes.Count(o => o.Status == RenameExecutionStatus.Failed);
            return new(updated, outcomes, CatalogCommitted: true, RolledBack: false, RecoveryPending: false,
                $"Dokončeno: přejmenováno {renamed}, přeskočeno {skipped}, selhalo {failed}. Vazby v katalogu jsou konzistentní.");
        }
        catch (Exception commitError)
        {
            // Catalog commit failed after physical renames -> attempt safe rollback (NEVER overwrite any file).
            bool allRolledBack = true;
            var remaining = new List<ImageRenameItem>();
            for (int i = physicallyRenamed.Count - 1; i >= 0; i--)
            {
                var item = physicallyRenamed[i];
                string srcFull = Path.Combine([fullRoot, .. item.CurrentRelativePath.Split('/')]);
                string dstFull = Path.Combine([fullRoot, .. item.ProposedRelativePath.Split('/')]);
                try
                {
                    if (!item.IsCaseOnly && Path.Exists(srcFull))
                    {
                        allRolledBack = false;
                        remaining.Add(item);
                        continue;
                    }
                    if (Path.Exists(dstFull))
                        RenamePhysical(dstFull, srcFull, item.IsCaseOnly);

                    int idx = outcomes.FindIndex(o => o.Item == item);
                    if (idx >= 0) outcomes[idx] = new(item, RenameExecutionStatus.RolledBack, "Vráceno na původní název po selhání uložení katalogu.");
                }
                catch (Exception)
                {
                    allRolledBack = false;
                    remaining.Add(item);
                }
            }

            if (allRolledBack)
            {
                TryDeleteFile(journalPath);
                return new(open, outcomes, CatalogCommitted: false, RolledBack: true, RecoveryPending: false,
                    $"Uložení katalogu selhalo ({commitError.Message}). Všechny přejmenované soubory byly bezpečně vráceny na původní názvy.");
            }
            else
            {
                remaining.Reverse();
                WriteJournal(journalPath, mediaFolder, remaining);
                return new(open, outcomes, CatalogCommitted: false, RolledBack: false, RecoveryPending: true,
                    $"Uložení katalogu selhalo ({commitError.Message}) a nepodařilo se vrátit všechny soubory ({remaining.Count}). Záznam pro zotavení byl zachován.");
            }
        }
    }

    /// <summary>
    /// Safely reconciles a pending <c>rename-journal.json</c> left by an interrupted or failed rename operation.
    /// Never overwrites any file on disk.
    /// </summary>
    public static RenameRecoveryResult RecoverPendingJournal(CatalogStore store, OpenCatalog open, string mediaFolder)
    {
        string journalPath = Path.Combine(open.Folder, JournalFileName);
        if (!File.Exists(journalPath))
            return new(HadJournal: false, Resolved: true, open, 0, 0, "Žádný nedokončený záznam přejmenování neexistuje.");

        JsonObject doc;
        try { doc = StrictJson.Parse(File.ReadAllBytes(journalPath)).AsObject(); }
        catch (Exception) { return new(true, false, open, 0, 1, "Záznam zotavení přejmenování je poškozený."); }

        using var root = MediaRoot.Open(mediaFolder);
        string fullRoot = root.FullPath;
        var entries = (doc["renamed"] as JsonArray ?? []).OfType<JsonObject>().ToArray();

        var toCommit = new List<(string RecordId, string Role, string NewRel, string NewName)>();
        int conflicts = 0;

        foreach (var e in entries)
        {
            string recordId = StrictJson.Text(e["recordId"]) ?? "";
            string role = StrictJson.Text(e["role"]) ?? "";
            string oldRel = StrictJson.Text(e["oldRelativePath"]) ?? "";
            string newRel = StrictJson.Text(e["newRelativePath"]) ?? "";
            string newName = StrictJson.Text(e["newFileName"]) ?? "";
            bool caseOnly = string.Equals(oldRel, newRel, StringComparison.OrdinalIgnoreCase);

            if (RelativePath.Refusal(oldRel, out _) != null || RelativePath.Refusal(newRel, out _) != null) { conflicts++; continue; }
            string oldFull = Path.Combine([fullRoot, .. oldRel.Split('/')]);
            string newFull = Path.Combine([fullRoot, .. newRel.Split('/')]);

            if (caseOnly)
            {
                if (Path.Exists(newFull)) toCommit.Add((recordId, role, newRel, newName));
                else conflicts++;
            }
            else
            {
                bool hasOld = Path.Exists(oldFull), hasNew = Path.Exists(newFull);
                if (hasNew && !hasOld) toCommit.Add((recordId, role, newRel, newName));
                else if (hasOld && !hasNew) { /* Already at old name, catalog still points to old name. */ }
                else conflicts++;
            }
        }

        OpenCatalog resultCatalog = open;
        if (toCommit.Count > 0)
        {
            resultCatalog = store.Commit(open, cat =>
            {
                var now = DateTimeOffset.UtcNow;
                foreach (var item in toCommit)
                    cat.UpdateSlotPathAfterRename(item.RecordId, item.Role, item.NewRel, item.NewName, now);
            }, CancellationToken.None);
        }

        if (conflicts == 0)
        {
            TryDeleteFile(journalPath);
            return new(true, true, resultCatalog, toCommit.Count, 0, $"Zotavení dokončeno: sladěno {toCommit.Count} vazeb v katalogu.");
        }
        return new(true, false, resultCatalog, toCommit.Count, conflicts, $"Částečné zotavení: sladěno {toCommit.Count}, nevyřešených konfliktů: {conflicts}.");
    }

    private static void RenamePhysical(string srcFull, string dstFull, bool isCaseOnly)
    {
        if (!isCaseOnly)
        {
            File.Move(srcFull, dstFull, overwrite: false);
            return;
        }
        // Safe 2-step case-only rename on Windows case-insensitive filesystem (never overwrites).
        string dir = Path.GetDirectoryName(srcFull)!;
        string temp = Path.Combine(dir, $".ar06a-case-{Guid.NewGuid():N}.tmp");
        File.Move(srcFull, temp, overwrite: false);
        try { File.Move(temp, dstFull, overwrite: false); }
        catch
        {
            try { if (File.Exists(temp) && !File.Exists(srcFull)) File.Move(temp, srcFull, overwrite: false); } catch (IOException) { }
            throw;
        }
    }

    private static void WriteJournal(string journalPath, string mediaFolder, List<ImageRenameItem> renamed)
    {
        var arr = new JsonArray();
        foreach (var item in renamed)
        {
            arr.Add((JsonNode)new JsonObject
            {
                ["recordId"] = item.RecordId,
                ["role"] = item.Role,
                ["oldRelativePath"] = item.CurrentRelativePath,
                ["newRelativePath"] = item.ProposedRelativePath,
                ["newFileName"] = item.ProposedFileName
            });
        }
        var root = new JsonObject
        {
            ["version"] = 1,
            ["updatedAt"] = DateTimeOffset.UtcNow.ToString("O", CultureInfo.InvariantCulture),
            ["mediaFolder"] = mediaFolder,
            ["renamed"] = arr
        };
        string tmp = journalPath + ".tmp";
        File.WriteAllBytes(tmp, StrictJson.Write(root));
        File.Move(tmp, journalPath, overwrite: true);
    }

    private static void TryDeleteFile(string path)
    {
        try { if (File.Exists(path)) File.Delete(path); } catch (IOException) { } catch (UnauthorizedAccessException) { }
    }
}
