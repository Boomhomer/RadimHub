using System.Globalization;
using System.Security.Cryptography;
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
    bool IsCaseOnly,
    string? ComponentId = null,
    string? PageId = null);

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

    /// <summary>Creates an execution sub-plan containing only the chosen validated items from this plan.</summary>
    public ImageRenamePlan Subset(IReadOnlyList<ImageRenameItem> items) => new(items);

    /// <summary>Builds a strictly read-only preview of R3 filename unification for the requested scope.</summary>
    /// <param name="scopeRecordIds">Null for the entire catalogue, or a set of record IDs for single/selected scope.</param>
    public static ImageRenamePlan Build(NativeCatalog catalog, string mediaFolder, IReadOnlySet<string>? scopeRecordIds = null)
    {
        using var root = MediaRoot.Open(mediaFolder);
        string fullRoot = root.FullPath;

        // Inspect ALL declared slots across the entire catalogue so shared-file conflicts are always detected
        // in O(N), regardless of user-selected scope (AR06A-RV-03).
        // Only genuine mainDocument legacyImageField mirrors (IsMainDocumentMirror) are excluded from independent counts.
        var allDeclared = MediaSlot.Declared(catalog).ToArray();
        var distinctUsesByPath = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
        foreach (var s in allDeclared)
        {
            if (s.IsMainDocumentMirror || s.Path.Length == 0 || RelativePath.Refusal(s.Path, out var segs) != null) continue;
            string norm = string.Join('/', segs);
            distinctUsesByPath[norm] = distinctUsesByPath.GetValueOrDefault(norm) + 1;
        }

        var scoped = scopeRecordIds == null
            ? allDeclared
            : [.. allDeclared.Where(s => scopeRecordIds.Contains(s.RecordId))];

        var preliminary = new List<ImageRenameItem>();
        foreach (var slot in scoped)
        {
            // Skip only genuine mainDocument front/back mirror pages (they are synced automatically with front/back).
            if (slot.IsMainDocumentMirror) continue;

            string sideLabel = StableImageNaming.DescribeRole(slot);
            string? compId = slot.PartId is JsonArray { Count: 2 } ids ? StrictJson.Text(ids[0]) : null;
            string? pageId = slot.PartId is JsonArray { Count: 2 } ids2 ? StrictJson.Text(ids2[1]) : null;

            if (slot.Path.Length == 0)
            {
                preliminary.Add(new(slot.RecordId, slot.Role, sideLabel, "", slot.FileName, "", "", "", RenameItemStatus.EmbeddedOrNoPath,
                    slot.Embedded ? "Obrázek je vložený přímo v katalogu, není to soubor na disku." : "Vazba nemá relativní cestu k souboru.", false, compId, pageId));
                continue;
            }

            if (RelativePath.Refusal(slot.Path, out var segs) is { } srcRefusal)
            {
                preliminary.Add(new(slot.RecordId, slot.Role, sideLabel, slot.Path, slot.FileName, "", "", "", RenameItemStatus.InvalidSourcePath,
                    $"Neplatná zdrojová cesta ({srcRefusal}).", false, compId, pageId));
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
                preliminary.Add(new(slot.RecordId, slot.Role, sideLabel, normSrcRel, curName, "", "", dirRel, status, msg, false, compId, pageId));
                continue;
            }

            string targetRel = dirRel.Length > 0 ? dirRel + "/" + targetName : targetName;
            if (RelativePath.Refusal(targetRel, out _) is { } targetPathRefusal)
            {
                preliminary.Add(new(slot.RecordId, slot.Role, sideLabel, normSrcRel, curName, targetRel, targetName, dirRel, RenameItemStatus.InvalidTargetName,
                    $"Cílová cesta porušuje pravidla Windows ({targetPathRefusal}).", false, compId, pageId));
                continue;
            }

            // Shared file conflict: any physical file referenced by 2+ independent slots anywhere in the catalogue.
            int distinctUses = distinctUsesByPath.GetValueOrDefault(normSrcRel);
            if (distinctUses > 1)
            {
                preliminary.Add(new(slot.RecordId, slot.Role, sideLabel, normSrcRel, curName, targetRel, targetName, dirRel, RenameItemStatus.SharedFileConflict,
                    $"Stejný soubor používá více nezávislých katalogových vazeb ({distinctUses}). Nejprve vyřešte sdílené vazby.", false, compId, pageId));
                continue;
            }

            // Verify source file physically exists via MediaRoot (no symlink/junction traversal).
            bool exists;
            try { using var s = root.OpenRead(normSrcRel); exists = true; }
            catch (PathRefusedException)
            {
                preliminary.Add(new(slot.RecordId, slot.Role, sideLabel, normSrcRel, curName, targetRel, targetName, dirRel, RenameItemStatus.InvalidSourcePath,
                    "Zdrojový soubor nebo nadřazená složka je symbolický odkaz / junction.", false, compId, pageId));
                continue;
            }
            catch (Exception ex) when (ex is FileNotFoundException or DirectoryNotFoundException) { exists = false; }
            catch (IOException) { exists = true; } // Locked or unreadable now, still present.

            if (!exists)
            {
                preliminary.Add(new(slot.RecordId, slot.Role, sideLabel, normSrcRel, curName, targetRel, targetName, dirRel, RenameItemStatus.MissingFile,
                    "Zdrojový soubor ve složce médií chybí.", false, compId, pageId));
                continue;
            }

            // Exact ordinal match -> already canonical.
            if (string.Equals(curName, targetName, StringComparison.Ordinal))
            {
                preliminary.Add(new(slot.RecordId, slot.Role, sideLabel, normSrcRel, curName, targetRel, targetName, dirRel, RenameItemStatus.AlreadyCanonical,
                    "Soubor už má stabilní název podle R3.", false, compId, pageId));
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
                        "Cílový soubor ve složce už existuje – originály se nepřepisují.", false, compId, pageId));
                    continue;
                }
            }

            preliminary.Add(new(slot.RecordId, slot.Role, sideLabel, normSrcRel, curName, targetRel, targetName, dirRel, RenameItemStatus.Ready,
                caseOnly ? "Změna velikosti písmen (např. přípony)." : "Připraveno k přejmenování.", caseOnly, compId, pageId));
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

/// <param name="Resolved">True only when the files and the catalogue agree and the journal is gone.</param>
public sealed record RenameRecoveryResult(bool HadJournal, bool Resolved, OpenCatalog Catalog, int ReconciledCount, int ConflictCount, string Message)
{
    /// <summary>The files and the catalogue agree, only the journal could not be removed. The same recovery can be repeated.</summary>
    public bool OnlyJournalLeft { get; init; }
}

/// <summary>Optional test seams to simulate interruption/IOException at every step of R3 rename execution.</summary>
internal sealed record RenameTestHooks(
    Action<string, int>? OnStep = null);

/// <summary>
/// Executes R3 physical renames in-place inside the media folder using a write-ahead crash-recovery journal
/// (<c>rename-journal.json</c>) and atomic <see cref="CatalogStore.Commit"/>.
/// The whole operation, from the journal to the last step of the commit or of the rollback, runs under one
/// <see cref="StoreLease"/>; so does a recovery. A backup therefore never sees a state between (AR07A-RV-01).
/// Every planned rename (including source SHA-256 and case-only temporary path) is persisted to disk BEFORE
/// touching any file, and recovery verifies catalogue identity, media folder identity, slot identity,
/// current binding, and file SHA-256 without ever overwriting an existing file.
/// </summary>
public static class ImageRenameEngine
{
    public const string JournalFileName = "rename-journal.json";

    private sealed class JournalEntry
    {
        public required ImageRenameItem Item;
        public required string SourceSha256;
        public string? TempRelativePath;
        public string State = "planned"; // planned | movingToTemp | movedToTemp | movingToTarget | renamed | rollingBack | rolledBack | failed | skipped
        public bool TouchedDisk;
    }

    public static bool HasPendingJournal(OpenCatalog open) => Path.Exists(open.Place.Beside(JournalFileName));

    /// <summary>
    /// Executes all <see cref="RenameItemStatus.Ready"/> items in <paramref name="plan"/>.
    /// </summary>
    public static ImageRenameResult Execute(
        CatalogStore store,
        OpenCatalog open,
        string mediaFolder,
        ImageRenamePlan plan,
        IProgress<double>? progress = null,
        CancellationToken token = default,
        Action? beforeCommitHook = null) =>
        ExecuteCore(store, open, mediaFolder, plan, progress, token, beforeCommitHook, null);

    internal static ImageRenameResult ExecuteCore(
        CatalogStore store,
        OpenCatalog open,
        string mediaFolder,
        ImageRenamePlan plan,
        IProgress<double>? progress,
        CancellationToken token,
        Action? beforeCommitHook,
        RenameTestHooks? hooks)
    {
        if (HasPendingJournal(open))
            throw new MigrationException("pendingJournal", "Z předchozího přerušeného přejmenování zůstal nedokončený záznam. Nejprve proveďte zotavení.");

        using var root = MediaRoot.Open(mediaFolder);
        string fullRoot = root.FullPath;
        string journalPath = open.Place.Beside(JournalFileName);

        var outcomes = new List<ImageRenameOutcome>(plan.Items.Count);
        foreach (var item in plan.Items.Where(i => i.Status != RenameItemStatus.Ready))
            outcomes.Add(new(item, RenameExecutionStatus.Skipped, item.Reason));

        var ready = plan.Items.Where(i => i.Status == RenameItemStatus.Ready).ToArray();
        if (ready.Length == 0)
            return new(open, outcomes, CatalogCommitted: true, RolledBack: false, RecoveryPending: false, "Žádný soubor nevyžaduje přejmenování.");

        // 1. Pre-compute source SHA-256 and case-only temporary paths BEFORE writing the WAL journal or touching any file.
        var entries = new List<JournalEntry>(ready.Length);
        foreach (var item in ready)
        {
            if (token.IsCancellationRequested)
            {
                outcomes.Add(new(item, RenameExecutionStatus.Skipped, "Zrušeno uživatelem."));
                continue;
            }
            try
            {
                string sha = HashThroughRoot(root, item.CurrentRelativePath);
                string? tempRel = item.IsCaseOnly
                    ? (item.DirectoryRelative.Length > 0 ? item.DirectoryRelative + "/" : "") + $".ar06a-case-{Guid.NewGuid():N}.tmp"
                    : null;
                entries.Add(new JournalEntry { Item = item, SourceSha256 = sha, TempRelativePath = tempRel, State = "planned" });
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or PathRefusedException)
            {
                outcomes.Add(new(item, RenameExecutionStatus.Failed, $"Zdrojový soubor se nepodařilo ověřit: {ex.Message}"));
            }
        }

        if (entries.Count == 0)
            return new(open, outcomes, CatalogCommitted: true, RolledBack: false, RecoveryPending: false, "Žádný soubor nebyl přejmenován.");

        // The hashes above only read. From here nobody else has the catalogues: a backup that holds them is waited for, and
        // while this lease lasts neither a backup nor a restore nor a save can begin. The commit below gets the same lease.
        StoreLease lease;
        try { hooks?.OnStep?.Invoke("beforeLease", entries.Count); lease = store.Lease(token); }
        catch (OperationCanceledException)
        {
            outcomes.AddRange(entries.Select(e => new ImageRenameOutcome(e.Item, RenameExecutionStatus.Skipped, "Zrušeno uživatelem.")));
            return new(open, outcomes, CatalogCommitted: true, RolledBack: false, RecoveryPending: false, "Žádný soubor nebyl přejmenován.");
        }
        using var held = lease;
        // What was true before the wait may not be true now.
        if (HasPendingJournal(open))
            throw new MigrationException("pendingJournal", "Z předchozího přerušeného přejmenování zůstal nedokončený záznam. Nejprve proveďte zotavení.");
        store.RequireCurrent(held, open);
        hooks?.OnStep?.Invoke("beforePlanJournal", entries.Count);

        // 2. Write-Ahead Log: persist all planned operations BEFORE any filesystem mutation.
        // If journal write fails, abort immediately without modifying any file (AR06A-RV-01).
        WriteJournal(journalPath, open, fullRoot, entries);
        hooks?.OnStep?.Invoke("afterPlanJournal", 0);

        var physicallyRenamed = new List<JournalEntry>();
        bool anyUncertain = false;
        bool journalWriteFailed = false;

        for (int i = 0; i < entries.Count; i++)
        {
            var entry = entries[i];
            var item = entry.Item;
            if (journalWriteFailed)
            {
                entry.State = "skipped";
                outcomes.Add(new(item, RenameExecutionStatus.Skipped, "Zastaveno po selhání zápisu žurnálu."));
                continue;
            }
            if (token.IsCancellationRequested)
            {
                entry.State = "skipped";
                outcomes.Add(new(item, RenameExecutionStatus.Skipped, "Zrušeno uživatelem."));
                continue;
            }

            string srcFull = Path.Combine([fullRoot, .. item.CurrentRelativePath.Split('/')]);
            string dstFull = Path.Combine([fullRoot, .. item.ProposedRelativePath.Split('/')]);
            bool movedToTemp = false;
            bool movedToTarget = false;

            try
            {
                // Re-verify source handle right before moving (guards against concurrent swap/symlink).
                using (var check = root.OpenRead(item.CurrentRelativePath)) { }

                if (!item.IsCaseOnly && Path.Exists(dstFull))
                {
                    entry.State = "failed";
                    try { WriteJournal(journalPath, open, fullRoot, entries); } catch (IOException) { journalWriteFailed = true; }
                    outcomes.Add(new(item, RenameExecutionStatus.Failed, "Cílový soubor vznikl před provedením – přeskočeno bez přepsání."));
                    continue;
                }

                if (item.IsCaseOnly)
                {
                    string tmpFull = Path.Combine([fullRoot, .. entry.TempRelativePath!.Split('/')]);
                    entry.State = "movingToTemp";
                    try { WriteJournal(journalPath, open, fullRoot, entries); }
                    catch (IOException ex)
                    {
                        journalWriteFailed = true;
                        entry.State = "failed";
                        outcomes.Add(new(item, RenameExecutionStatus.Failed, $"Selhal zápis žurnálu před přesunem: {ex.Message}"));
                        continue;
                    }
                    hooks?.OnStep?.Invoke("beforeMoveToTemp", i);

                    File.Move(srcFull, tmpFull, overwrite: false);
                    entry.TouchedDisk = true;
                    movedToTemp = true;

                    entry.State = "movedToTemp";
                    try
                    {
                        hooks?.OnStep?.Invoke("beforeJournalAfterMoveToTemp", i);
                        WriteJournal(journalPath, open, fullRoot, entries);
                    }
                    catch (IOException ex)
                    {
                        journalWriteFailed = true;
                        anyUncertain = true;
                        outcomes.Add(new(item, RenameExecutionStatus.Failed, $"Selhal zápis žurnálu po dočasném přesunu ({ex.Message}). Záznam pro zotavení byl zachován."));
                        continue;
                    }
                    hooks?.OnStep?.Invoke("afterMoveToTemp", i);

                    hooks?.OnStep?.Invoke("beforeCaseSecondMove", i);
                    File.Move(tmpFull, dstFull, overwrite: false);
                    movedToTarget = true;
                }
                else
                {
                    entry.State = "movingToTarget";
                    try { WriteJournal(journalPath, open, fullRoot, entries); }
                    catch (IOException ex)
                    {
                        journalWriteFailed = true;
                        entry.State = "failed";
                        outcomes.Add(new(item, RenameExecutionStatus.Failed, $"Selhal zápis žurnálu před přesunem: {ex.Message}"));
                        continue;
                    }
                    hooks?.OnStep?.Invoke("beforeMoveToTarget", i);

                    File.Move(srcFull, dstFull, overwrite: false);
                    entry.TouchedDisk = true;
                    movedToTarget = true;
                }

                entry.State = "renamed";
                try
                {
                    hooks?.OnStep?.Invoke("beforeJournalAfterRename", i);
                    WriteJournal(journalPath, open, fullRoot, entries);
                }
                catch (IOException ex)
                {
                    // Physical rename succeeded, but journal update failed -> stop further operations and keep WAL for recovery!
                    journalWriteFailed = true;
                    anyUncertain = true;
                    physicallyRenamed.Add(entry);
                    outcomes.Add(new(item, RenameExecutionStatus.Renamed, $"Soubor byl přejmenován, ale zápis žurnálu selhal ({ex.Message}). Další operace byly zastaveny."));
                    continue;
                }
                hooks?.OnStep?.Invoke("afterRename", i);

                physicallyRenamed.Add(entry);
                outcomes.Add(new(item, RenameExecutionStatus.Renamed, "Přejmenováno."));
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or PathRefusedException)
            {
                if (movedToTemp && !movedToTarget)
                {
                    // Case-only step 2 failed after step 1 moved src -> tmp: attempt safe rollback tmp -> src without overwriting!
                    string tmpFull = Path.Combine([fullRoot, .. entry.TempRelativePath!.Split('/')]);
                    bool rolledBackTemp = false;
                    try
                    {
                        hooks?.OnStep?.Invoke("beforeCaseTempRollback", i);
                        if (Path.Exists(tmpFull) && !Path.Exists(srcFull))
                        {
                            File.Move(tmpFull, srcFull, overwrite: false);
                            rolledBackTemp = true;
                        }
                    }
                    catch (Exception) { rolledBackTemp = false; }

                    if (rolledBackTemp)
                    {
                        entry.TouchedDisk = false;
                        entry.State = "rolledBack";
                        try { WriteJournal(journalPath, open, fullRoot, entries); }
                        catch (IOException) { journalWriteFailed = true; anyUncertain = true; }
                        outcomes.Add(new(item, RenameExecutionStatus.RolledBack, $"Druhý krok case-only přejmenování selhal ({ex.Message}); soubor byl bezpečně vrácen na původní název."));
                    }
                    else
                    {
                        anyUncertain = true;
                        journalWriteFailed = true; // Stop further physical operations while file is stranded at tmpFull.
                        entry.State = "movedToTemp";
                        try { WriteJournal(journalPath, open, fullRoot, entries); } catch (IOException) { }
                        outcomes.Add(new(item, RenameExecutionStatus.Failed, $"Druhý krok case-only přejmenování selhal ({ex.Message}) a soubor zůstal v dočasné cestě. Žurnál pro zotavení byl zachován."));
                    }
                }
                else if (movedToTarget)
                {
                    anyUncertain = true;
                    journalWriteFailed = true;
                    physicallyRenamed.Add(entry);
                    outcomes.Add(new(item, RenameExecutionStatus.Failed, $"Po fyzickém přesunu nastala chyba ({ex.Message}). Žurnál pro zotavení byl zachován."));
                }
                else
                {
                    entry.State = "failed";
                    try { WriteJournal(journalPath, open, fullRoot, entries); }
                    catch (IOException) { journalWriteFailed = true; }
                    outcomes.Add(new(item, RenameExecutionStatus.Failed, $"Soubor se nepodařilo přejmenovat: {ex.Message}"));
                }
            }

            progress?.Report((double)(i + 1) / entries.Count);
        }

        if (physicallyRenamed.Count == 0)
        {
            bool hasUnresolved = anyUncertain || entries.Any(e => e.TouchedDisk);
            if (!hasUnresolved)
            {
                string? left = RemoveJournal(journalPath);
                return new(open, outcomes, CatalogCommitted: true, RolledBack: false, RecoveryPending: left != null, "Žádný soubor nebyl přejmenován." + left);
            }
            return new(open, outcomes, CatalogCommitted: false, RolledBack: false, RecoveryPending: true,
                "Operace přejmenování byla přerušena s nedokončenou fyzickou změnou. Žurnál pro zotavení byl zachován.");
        }

        // 3. Atomically commit all physically renamed paths to catalog.json.
        hooks?.OnStep?.Invoke("beforeCommit", physicallyRenamed.Count);
        OpenCatalog updated;
        try
        {
            beforeCommitHook?.Invoke();
            updated = store.Commit(held, open, cat =>
            {
                var now = DateTimeOffset.UtcNow;
                foreach (var entry in physicallyRenamed)
                    cat.UpdateSlotPathAfterRename(entry.Item.RecordId, entry.Item.Role, entry.Item.ProposedRelativePath, entry.Item.ProposedFileName, now);
            }, CancellationToken.None);
        }
        catch (MigrationException commitError) when (commitError.Published || commitError.Code == "saveUncertain")
        {
            // The catalogue already has, or may have, the new names. Moving the files back would separate them from it, so
            // both stay and the journal with them; the recovery compares the catalogue, the files and the hashes.
            return new(open, outcomes, CatalogCommitted: false, RolledBack: false, RecoveryPending: true,
                $"{commitError.Message} Soubory zůstaly pod novými názvy a záznam pro zotavení byl zachován.");
        }
        catch (Exception commitError)
        {
            // 4. Catalog commit failed -> safe rollback with journal updates (NEVER overwrite any file).
            bool allRolledBack = true;
            for (int i = physicallyRenamed.Count - 1; i >= 0; i--)
            {
                var entry = physicallyRenamed[i];
                var item = entry.Item;
                string srcFull = Path.Combine([fullRoot, .. item.CurrentRelativePath.Split('/')]);
                string dstFull = Path.Combine([fullRoot, .. item.ProposedRelativePath.Split('/')]);
                try
                {
                    if (!item.IsCaseOnly && Path.Exists(srcFull))
                    {
                        allRolledBack = false;
                        continue;
                    }
                    entry.State = "rollingBack";
                    WriteJournal(journalPath, open, fullRoot, entries);
                    hooks?.OnStep?.Invoke("beforeRollbackMove", i);

                    if (Path.Exists(dstFull))
                    {
                        if (item.IsCaseOnly)
                        {
                            string tmpFull = Path.Combine([fullRoot, .. entry.TempRelativePath!.Split('/')]);
                            File.Move(dstFull, tmpFull, overwrite: false);
                            File.Move(tmpFull, srcFull, overwrite: false);
                        }
                        else
                        {
                            File.Move(dstFull, srcFull, overwrite: false);
                        }
                    }

                    entry.TouchedDisk = false;
                    entry.State = "rolledBack";
                    WriteJournal(journalPath, open, fullRoot, entries);

                    int idx = outcomes.FindIndex(o => o.Item == item);
                    if (idx >= 0) outcomes[idx] = new(item, RenameExecutionStatus.RolledBack, "Vráceno na původní název po selhání uložení katalogu.");
                }
                catch (Exception)
                {
                    allRolledBack = false;
                }
            }

            bool hasUnresolved = anyUncertain || !allRolledBack || entries.Any(e => e.TouchedDisk);
            if (!hasUnresolved)
            {
                string? left = RemoveJournal(journalPath);
                return new(open, outcomes, CatalogCommitted: false, RolledBack: true, RecoveryPending: left != null,
                    $"Uložení katalogu selhalo ({commitError.Message}). Všechny přejmenované soubory byly bezpečně vráceny na původní názvy.{left}");
            }
            else
            {
                try { WriteJournal(journalPath, open, fullRoot, entries); } catch (IOException) { }
                int pendingCount = entries.Count(e => e.TouchedDisk || e.State is "renamed" or "movedToTemp" or "movingToTemp" or "movingToTarget" or "rollingBack");
                return new(open, outcomes, CatalogCommitted: false, RolledBack: false, RecoveryPending: true,
                    $"Uložení katalogu selhalo ({commitError.Message}) a nepodařilo se vrátit všechny soubory ({pendingCount}). Záznam pro zotavení byl zachován.");
            }
        }

        hooks?.OnStep?.Invoke("afterCommitBeforeJournalDelete", physicallyRenamed.Count);

        // Only delete journal when EVERY entry is confirmed consistent (no stranded/uncertain entries)!
        var committedSet = new HashSet<JournalEntry>(physicallyRenamed);
        foreach (var e in physicallyRenamed) e.TouchedDisk = false;
        var stillPending = entries.Where(e => !committedSet.Contains(e) && (e.TouchedDisk || e.State is "movedToTemp" or "movingToTemp" or "movingToTarget")).ToList();

        int renamed = outcomes.Count(o => o.Status == RenameExecutionStatus.Renamed);
        int skipped = outcomes.Count(o => o.Status == RenameExecutionStatus.Skipped);
        int failed = outcomes.Count(o => o.Status == RenameExecutionStatus.Failed);

        if (stillPending.Count > 0 || anyUncertain)
        {
            if (stillPending.Count > 0)
                try { WriteJournal(journalPath, updated, fullRoot, stillPending); } catch (IOException) { }
            return new(updated, outcomes, CatalogCommitted: true, RolledBack: false, RecoveryPending: true,
                $"Částečně dokončeno: přejmenováno {renamed}, přeskočeno {skipped}, selhalo {failed}. Zbývající nedokončené položky byly zachovány v žurnálu pro bezpečné zotavení.");
        }

        string? kept = RemoveJournal(journalPath);
        return new(updated, outcomes, CatalogCommitted: true, RolledBack: false, RecoveryPending: kept != null,
            $"Dokončeno: přejmenováno {renamed}, přeskočeno {skipped}, selhalo {failed}. Vazby v katalogu jsou konzistentní.{kept}");
    }

    /// <summary>
    /// Safely reconciles a pending <c>rename-journal.json</c> left by an interrupted or failed rename operation (AR06A-RV-01 / RV-02).
    /// The journal is used only when all of it is valid, see <see cref="RenameJournal"/>; otherwise nothing at all changes (AR07A-RV-04).
    /// Verifies catalogue identity, media folder identity, slot identity, current catalogue binding, and source file SHA-256.
    /// Never overwrites any file or modified catalogue binding; retains the journal whenever any ambiguity or conflict remains.
    /// </summary>
    public static RenameRecoveryResult RecoverPendingJournal(CatalogStore store, OpenCatalog open, string mediaFolder, CancellationToken token = default) =>
        RecoverCore(store, open, mediaFolder, token, null);

    internal static RenameRecoveryResult RecoverCore(CatalogStore store, OpenCatalog open, string mediaFolder, CancellationToken token, RenameTestHooks? hooks)
    {
        if (!HasPendingJournal(open)) return NoJournal(open);
        using var held = store.Lease(token);
        if (!HasPendingJournal(open)) return NoJournal(open);
        store.RequireCurrent(held, open);
        hooks?.OnStep?.Invoke("recoverLocked", 0);
        return Reconcile(store, held, open, mediaFolder, change: true, hooks);
    }

    private static RenameRecoveryResult NoJournal(OpenCatalog open) =>
        new(HadJournal: false, Resolved: true, open, 0, 0, "Žádný nedokončený záznam přejmenování neexistuje.");

    /// <param name="change">False only finds out how the recovery would end; nothing is moved, saved or deleted.</param>
    internal static RenameRecoveryResult Reconcile(CatalogStore store, StoreLease held, OpenCatalog open, string mediaFolder, bool change, RenameTestHooks? hooks = null)
    {
        held.Require(store);
        string journalPath = open.Place.Beside(JournalFileName);
        // AR07A-RV-04: the whole journal is checked before anything else. A refusal here changes neither it nor anything else.
        RenameJournal journal;
        try { journal = RenameJournal.Read(File.ReadAllBytes(journalPath)); }
        catch (MigrationException error) { return new(true, false, open, 0, 1, error.Message); }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException)
        { return new(true, false, open, 0, 1, "Záznam o přejmenování teď nelze přečíst, nejspíš ho drží jiný program nebo k němu chybí oprávnění. Nic se nezměnilo."); }

        using var root = MediaRoot.Open(mediaFolder);
        string fullRoot = Path.TrimEndingDirectorySeparator(root.FullPath);

        // 1. Verify catalogue identity and media folder identity (AR06A-RV-02).
        if (journal.CatalogName != null && !string.Equals(journal.CatalogName, open.Name, StringComparison.OrdinalIgnoreCase))
            return new(true, false, open, 0, 1, $"Záznam zotavení patří jinému katalogu („{journal.CatalogName}“ místo „{open.Name}“). Žádné soubory ani vazby nebyly změněny.");

        string normJournalMedia;
        try { normJournalMedia = Path.TrimEndingDirectorySeparator(Path.GetFullPath(journal.MediaFolder)); }
        catch (Exception error) when (error is ArgumentException or NotSupportedException or IOException)
        { return new(true, false, open, 0, 1, "Záznam zotavení neobsahuje ověřitelnou cestu ke složce médií. Zotavení bylo bezpečně odmítnuto."); }
        if (!string.Equals(normJournalMedia, fullRoot, StringComparison.OrdinalIgnoreCase))
            return new(true, false, open, 0, 1, "Aktuální složka médií neodpovídá složce zaznamenané v žurnálu přejmenování. Připojte původní složku médií.");

        var toCommit = new List<(string RecordId, string Role, string NewRel, string NewName)>();
        var unresolvedJson = new JsonArray();
        int conflicts = 0;

        foreach (var entry in journal.Entries)
        {
            if (entry.State is "skipped" or "rolledBack") continue;

            var e = entry.Source;
            string recordId = entry.RecordId, role = entry.Role, oldRel = entry.OldPath, newRel = entry.NewPath, newName = entry.NewName, expectedSha = entry.Sha256;
            string? tempRel = entry.TempPath, expectedCompId = entry.ComponentId, expectedPageId = entry.PageId;
            bool caseOnly = entry.CaseOnly;

            // 2. Verify record, slot, and component/page identity + current binding in catalogue (AR06A-RV-02).
            var recordItem = open.Catalog.Items.FirstOrDefault(i => i.Id == recordId);
            if (recordItem == null)
            {
                conflicts++; unresolvedJson.Add(e.DeepClone()); continue; // Record was deleted!
            }
            var currentSlot = MediaSlot.Declared(recordItem).FirstOrDefault(s => s.Role == role);
            if (currentSlot == null)
            {
                conflicts++; unresolvedJson.Add(e.DeepClone()); continue; // Slot missing!
            }
            if (role.StartsWith("components/", StringComparison.Ordinal))
            {
                string? curCompId = currentSlot.PartId is JsonArray { Count: 2 } p ? StrictJson.Text(p[0]) : null;
                string? curPageId = currentSlot.PartId is JsonArray { Count: 2 } p2 ? StrictJson.Text(p2[1]) : null;
                if (!string.Equals(curCompId, expectedCompId, StringComparison.Ordinal) || !string.Equals(curPageId, expectedPageId, StringComparison.Ordinal))
                {
                    conflicts++; unresolvedJson.Add(e.DeepClone()); continue; // Component/page identity changed!
                }
            }

            string curNormPath = currentSlot.Path.Replace('\\', '/').Trim();
            bool bindingAtOld = string.Equals(curNormPath, oldRel, StringComparison.Ordinal);
            bool bindingAtNew = string.Equals(curNormPath, newRel, StringComparison.Ordinal);
            if (!bindingAtOld && !bindingAtNew)
            {
                // Catalogue binding was modified to a different file -> NEVER overwrite!
                conflicts++; unresolvedJson.Add(e.DeepClone()); continue;
            }

            // 3. Verify physical files through MediaRoot + mandatory SHA-256 identity (AR06A-RV-02). An entry without a valid
            // SHA-256 never gets here: files are not reconciled by their names alone.
            string? tempHash = null;
            bool hasTemp = !string.IsNullOrEmpty(tempRel) && TryHashThroughRoot(root, tempRel, out tempHash);
            bool hasOld = TryHashThroughRoot(root, oldRel, out string? oldHash);
            bool hasNew = TryHashThroughRoot(root, newRel, out string? newHash);
            bool oldMatches = hasOld && string.Equals(oldHash, expectedSha, StringComparison.OrdinalIgnoreCase);
            bool newMatches = hasNew && string.Equals(newHash, expectedSha, StringComparison.OrdinalIgnoreCase);
            bool tempMatches = hasTemp && string.Equals(tempHash, expectedSha, StringComparison.OrdinalIgnoreCase);

            if (hasTemp)
            {
                // Interrupted mid case-only rename: file is sitting at tempRelativePath.
                if (tempMatches && !hasNew)
                {
                    string tmpFull = Path.Combine([fullRoot, .. tempRel!.Split('/')]);
                    string dstFull = Path.Combine([fullRoot, .. newRel.Split('/')]);
                    try
                    {
                        hooks?.OnStep?.Invoke("recoverMove", toCommit.Count);
                        if (change) File.Move(tmpFull, dstFull, overwrite: false);
                        if (bindingAtOld) toCommit.Add((recordId, role, newRel, newName));
                    }
                    catch (Exception) { conflicts++; unresolvedJson.Add(e.DeepClone()); }
                }
                else
                {
                    conflicts++; unresolvedJson.Add(e.DeepClone());
                }
                continue;
            }

            if (caseOnly)
            {
                // On Windows case-insensitive FS, oldRel and newRel resolve to the same file; inspect actual on-disk casing!
                if (!hasNew || !newMatches)
                {
                    conflicts++; unresolvedJson.Add(e.DeepClone()); continue;
                }
                string actualName = GetActualOnDiskFileName(fullRoot, newRel);
                bool onDiskNewCase = string.Equals(actualName, newName, StringComparison.Ordinal);
                bool onDiskOldCase = string.Equals(actualName, Path.GetFileName(oldRel.Replace('/', Path.DirectorySeparatorChar)), StringComparison.Ordinal);

                if (onDiskNewCase)
                {
                    if (bindingAtOld) toCommit.Add((recordId, role, newRel, newName));
                }
                else if (onDiskOldCase)
                {
                    if (bindingAtNew) { conflicts++; unresolvedJson.Add(e.DeepClone()); } // Catalog says new case but disk still has old case
                }
                else
                {
                    conflicts++; unresolvedJson.Add(e.DeepClone());
                }
                continue;
            }

            // Standard (non-case-only) rename recovery:
            if (hasNew && !hasOld)
            {
                if (!newMatches)
                {
                    // Target filename exists, but it is a DIFFERENT file (SHA-256 mismatch) -> conflict!
                    conflicts++; unresolvedJson.Add(e.DeepClone()); continue;
                }
                if (bindingAtOld) toCommit.Add((recordId, role, newRel, newName));
            }
            else if (hasOld && !hasNew)
            {
                if (!oldMatches || bindingAtNew)
                {
                    conflicts++; unresolvedJson.Add(e.DeepClone()); continue;
                }
                // File never moved (or already rolled back) and catalogue still points to oldRel -> already consistent.
            }
            else
            {
                // Both old and new exist, or neither exists -> ambiguous, never overwrite!
                conflicts++; unresolvedJson.Add(e.DeepClone());
            }
        }

        if (!change) return new(true, conflicts == 0, open, toCommit.Count, conflicts, "");

        OpenCatalog resultCatalog = open;
        if (toCommit.Count > 0)
        {
            hooks?.OnStep?.Invoke("recoverCommit", toCommit.Count);
            resultCatalog = store.Commit(held, open, cat =>
            {
                var now = DateTimeOffset.UtcNow;
                foreach (var item in toCommit)
                    cat.UpdateSlotPathAfterRename(item.RecordId, item.Role, item.NewRel, item.NewName, now);
            }, CancellationToken.None);
        }

        if (conflicts == 0)
        {
            // The files and the catalogue agree now and stay so. While the journal is here, the recovery is not finished; done
            // again it finds everything in its place and only removes the journal.
            if (RemoveJournal(journalPath) is { } left)
                return new(true, false, resultCatalog, toCommit.Count, 0, $"Obrázky a katalog spolu souhlasí, zotavení ale není dokončené.{left}") { OnlyJournalLeft = true };
            return new(true, true, resultCatalog, toCommit.Count, 0, journal.Entries.Count == 0
                ? "Zotavení dokončeno: záznam ze starší verze neuvádí žádný přejmenovaný soubor. Případný chybějící obrázek ukáže Diagnostika a párování obrázků."
                : $"Zotavení dokončeno: sladěno {toCommit.Count} vazeb v katalogu.");
        }

        // Retain journal with only the unresolved conflicts so user can resolve them without losing evidence.
        var keptDoc = new JsonObject
        {
            ["version"] = RenameJournal.Current,
            ["updatedAt"] = DateTimeOffset.UtcNow.ToString("O", CultureInfo.InvariantCulture),
            ["catalogName"] = open.Name,
            ["mediaFolder"] = normJournalMedia,
            ["entries"] = unresolvedJson
        };
        try { WriteJsonAtomicFlush(journalPath, keptDoc); }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException)
        {
            // The whole journal is still there. What is settled already is found in its place by the next recovery.
            return new(true, false, resultCatalog, toCommit.Count, conflicts, $"Částečné zotavení: sladěno {toCommit.Count}, nevyřešených konfliktů: {conflicts}. Záznam se nepodařilo zkrátit, zůstal celý a zotavení jde zopakovat.");
        }
        return new(true, false, resultCatalog, toCommit.Count, conflicts,
            $"Částečné zotavení: sladěno {toCommit.Count}, nevyřešených konfliktů: {conflicts} (chybějící/neshodný SHA-256 nebo změněný stav souboru/vazby). Žurnál byl zachován pro bezpečné dořešení.");
    }

    private static string HashThroughRoot(MediaRoot root, string relativePath)
    {
        using var stream = root.OpenRead(relativePath);
        return Convert.ToHexStringLower(SHA256.HashData(stream));
    }

    private static bool TryHashThroughRoot(MediaRoot root, string relativePath, out string? sha256)
    {
        sha256 = null;
        try
        {
            using var stream = root.OpenRead(relativePath);
            sha256 = Convert.ToHexStringLower(SHA256.HashData(stream));
            return true;
        }
        catch (Exception ex) when (ex is FileNotFoundException or DirectoryNotFoundException or IOException or UnauthorizedAccessException or PathRefusedException)
        {
            return false;
        }
    }

    private static string GetActualOnDiskFileName(string fullRoot, string relativePath)
    {
        string full = Path.Combine([fullRoot, .. relativePath.Split('/')]);
        string? dir = Path.GetDirectoryName(full);
        string name = Path.GetFileName(full);
        if (dir == null || !Directory.Exists(dir)) return name;
        foreach (string entry in Directory.EnumerateFiles(dir, name))
            return Path.GetFileName(entry);
        return name;
    }

    private static void WriteJournal(string journalPath, OpenCatalog open, string fullMediaRoot, List<JournalEntry> entries)
    {
        var arr = new JsonArray();
        foreach (var e in entries)
        {
            var obj = new JsonObject
            {
                ["recordId"] = e.Item.RecordId,
                ["role"] = e.Item.Role,
                ["oldRelativePath"] = e.Item.CurrentRelativePath,
                ["newRelativePath"] = e.Item.ProposedRelativePath,
                ["newFileName"] = e.Item.ProposedFileName,
                ["sourceSha256"] = e.SourceSha256,
                ["isCaseOnly"] = e.Item.IsCaseOnly,
                ["state"] = e.State
            };
            if (!string.IsNullOrEmpty(e.TempRelativePath)) obj["tempRelativePath"] = e.TempRelativePath;
            if (!string.IsNullOrEmpty(e.Item.ComponentId)) obj["componentId"] = e.Item.ComponentId;
            if (!string.IsNullOrEmpty(e.Item.PageId)) obj["pageId"] = e.Item.PageId;
            arr.Add((JsonNode)obj);
        }
        var root = new JsonObject
        {
            ["version"] = RenameJournal.Current,
            ["updatedAt"] = DateTimeOffset.UtcNow.ToString("O", CultureInfo.InvariantCulture),
            ["catalogName"] = open.Name,
            ["mediaFolder"] = fullMediaRoot,
            ["entries"] = arr
        };
        WriteJsonAtomicFlush(journalPath, root);
    }

    private static void WriteJsonAtomicFlush(string path, JsonObject doc)
    {
        byte[] bytes = StrictJson.Write(doc);
        string tmp = path + "." + Guid.NewGuid().ToString("N") + ".tmp";
        using (var fs = new FileStream(tmp, FileMode.CreateNew, FileAccess.Write, FileShare.None))
        {
            fs.Write(bytes);
            fs.Flush(flushToDisk: true);
        }
        File.Move(tmp, path, overwrite: true);
    }

    /// <returns>Null when the journal is gone, otherwise a sentence for the user that follows another one.</returns>
    private static string? RemoveJournal(string path)
    {
        try { File.Delete(path); return null; }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException)
        {
            return $" Záznam o přejmenování se nepodařilo smazat, nejspíš ho drží jiný program nebo je jen pro čtení. Dokud tu je, katalogy nejde zálohovat ani obnovit. Uvolněte soubor {Path.GetFileName(path)} a na stránce Nastavení zvolte Vyřešit.";
        }
    }
}
