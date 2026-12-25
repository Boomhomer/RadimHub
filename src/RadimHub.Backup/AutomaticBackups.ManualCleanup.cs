using System.Runtime.Versioning;
using RadimHub.Backup.V2;
using static RadimHub.Backup.AutomaticEvidence;

namespace RadimHub.Backup;

internal enum ManualCleanupProtection
{
    None,
    ActiveRecoveryOrPending,
    UnresolvedRemoval,
    HeritageMediaPaired,
    Pinned,
    HistoricalOrUnordered,
    UnsettledMirror,
    ActivePlanLastComplete
}

internal sealed record ManualCleanupItem(
    Guid Id,
    long? Sequence,
    Guid? PlanId,
    ManagedMode? PlanMode,
    DateTimeOffset? CapturedUtc,
    DateTimeOffset? PublishedUtc,
    long Size,
    bool Complete,
    bool VerifiedReceipt,
    bool Pinned,
    bool HeritagePaired,
    bool Removable,
    ManualCleanupProtection Protection,
    string ProtectionReason,
    string[] Components,
    string Sha256,
    LocalBackupIdentity Identity);

internal sealed record ManualCleanupPlan(
    Guid Profile,
    long Revision,
    string PlanSeal,
    bool BlockedGlobally,
    string? GlobalBlockReason,
    bool CapacityBlocked,
    string CapacitySummary,
    long TotalBytes,
    long TotalBudgetBytes,
    long FreeDiskBytes,
    ManualCleanupItem[] Items);

internal sealed record ManualCleanupResult(
    int DeletedCount,
    long FreedBytes,
    long NewRevision,
    Guid[] DeletedIds,
    bool ClearedBudgetHold);

/// <summary>Thrown when managed backup evidence or protection status changed after the cleanup preview was created.</summary>
internal sealed class ManualCleanupStalePlanException()
    : IOException("Přehled automatických záloh zastaral; evidence se mezitím změnila. Žádný soubor nebyl smazán.");

public sealed partial class AutomaticBackups
{
    /// <summary>
    /// PLAT-F08 / P-06 Variant B: read-only evaluation of all managed automatic backups in the profile, classifying
    /// which older unpinned archives can be safely freed by explicit user confirmation and why protected entries cannot.
    /// Never modifies files or evidence.
    /// </summary>
    [SupportedOSPlatform("windows")]
    internal ManualCleanupPlan PlanManualCleanup(
        Guid profile,
        IReadOnlySet<Guid>? heritageProtectedIds = null,
        bool recoveryPending = false)
    {
        using var root = new PrivateBackupDirectory(_directory);
        var state = LoadIndex(profile);
        long free = new DriveInfo(Path.GetPathRoot(_directory)!).AvailableFreeSpace;
        if (Available != null) free = Math.Min(free, Available(_directory));
        return BuildManualCleanupPlan(state, heritageProtectedIds, recoveryPending, free);
    }

    /// <summary>
    /// PLAT-F08 / P-06 Variant B: executes explicit user-confirmed manual cleanup of selected older automatic backups
    /// using the existing Backup V2 write-ahead removal protocol (<c>Deleting</c> intent, identity/SHA-256 verification,
    /// <see cref="LocalBackupFile.DeleteOwned"/>, durable <c>.removed</c> proof, and <c>FinishRemoval</c>).
    /// Re-verifies evidence revision, protection invariants, and archive identity under <c>automatic.lock</c> and the
    /// Backup/Restore gate before deleting anything.
    /// </summary>
    [SupportedOSPlatform("windows")]
    internal async Task<ManualCleanupResult> ExecuteManualCleanupAsync(
        Guid profile,
        ManualCleanupPlan previewPlan,
        IReadOnlyCollection<Guid> selectedIds,
        IReadOnlySet<Guid>? heritageProtectedIds = null,
        Func<bool>? isRecoveryPending = null,
        CancellationToken token = default)
    {
        ArgumentNullException.ThrowIfNull(previewPlan);
        ArgumentNullException.ThrowIfNull(selectedIds);
        if (previewPlan.Profile != profile) throw new ManualCleanupStalePlanException();
        var wanted = selectedIds.Distinct().ToArray();
        if (wanted.Length == 0) throw new ArgumentException("Nebyla vybrána žádná záloha k uvolnění.", nameof(selectedIds));

        using var root = new PrivateBackupDirectory(_directory);
        using var lease = LockIndex();
        using var gate = engine.EnterLocalBackup() ?? throw new InvalidOperationException("Restore coordination required.");

        bool recoveryNow = isRecoveryPending?.Invoke() == true;
        if (recoveryNow) throw new InvalidDataException("Probíhá nebo čeká zotavení obnovy dat. Uvolnění záloh není povoleno.");

        var state = LoadIndex(profile);
        if (state.Revision != previewPlan.Revision || state.Capture != null || state.Deleting != null)
            throw new ManualCleanupStalePlanException();

        long free = new DriveInfo(Path.GetPathRoot(_directory)!).AvailableFreeSpace;
        if (Available != null) free = Math.Min(free, Available(_directory));
        var fresh = BuildManualCleanupPlan(state, heritageProtectedIds, recoveryPending: false, free);
        if (fresh.BlockedGlobally || !string.Equals(fresh.PlanSeal, previewPlan.PlanSeal, StringComparison.Ordinal))
            throw new ManualCleanupStalePlanException();

        var previewMap = previewPlan.Items.ToDictionary(i => i.Id);
        var freshMap = fresh.Items.ToDictionary(i => i.Id);
        foreach (var id in wanted)
        {
            if (!previewMap.TryGetValue(id, out var prevItem) || !freshMap.TryGetValue(id, out var freshItem))
                throw new ManualCleanupStalePlanException();
            if (!freshItem.Removable)
                throw new InvalidDataException($"Zálohu {id:N} nelze uvolnit: {freshItem.ProtectionReason}");
            if (prevItem.Size != freshItem.Size ||
                !string.Equals(prevItem.Sha256, freshItem.Sha256, StringComparison.OrdinalIgnoreCase) ||
                prevItem.Identity != freshItem.Identity)
                throw new ManualCleanupStalePlanException();
        }

        // Defense-in-depth post-deletion invariant: every active plan that currently has a verified complete backup
        // must still retain at least one verified complete backup after the requested deletion set.
        var wantedSet = wanted.ToHashSet();
        var held = ManagedRetention.Held(state);
        foreach (var progress in state.Plans.Where(p => p.Policy.Enabled))
        {
            var completeBefore = state.Backups.Where(b =>
                b.Plan == progress.Policy.Id && b.Format == 2 && b.Complete &&
                b.Receipt is { Completed: true } && !held.Contains(b.Id)).ToArray();
            if (completeBefore.Length > 0 && completeBefore.All(b => wantedSet.Contains(b.Id)))
                throw new InvalidDataException("Poslední ověřenou úplnou zálohu aktivního plánu nelze odstranit.");
        }

        // Order deletions oldest-first by reservation sequence.
        var orderedTargets = ManagedRetention.Ordered(state.Backups.Where(b => wantedSet.Contains(b.Id)))
            .Select(b => b.Id).ToArray();

        var deletedIds = new List<Guid>(orderedTargets.Length);
        long freedBytes = 0;

        foreach (var targetId in orderedTargets)
        {
            token.ThrowIfCancellationRequested();
            state = LoadIndex(profile);
            Require(state.Capture == null && state.Deleting == null);
            var target = state.Backups.Single(b => b.Id == targetId);
            Require(target.Format == 2 && !target.Pinned && target.Sequence != null && target.HistoricalRevision == null &&
                target.Receipt is { Completed: true } && (heritageProtectedIds == null || !heritageProtectedIds.Contains(target.Id)));

            string reason = RemovalReasonFor(state, target);
            string path = Path.Combine(_directory, target.Name);
            ManagedIndex pending;
            using (var handle = LocalBackupFile.OpenForRename(path, false))
            using (var file = new FileStream(handle, FileAccess.Read))
            {
                CheckReceipt(target);
                _ = await VerifyArtifact(file, path, target, token).ConfigureAwait(false);
                Capacity(_directory, 5L * MaximumBytes);
                var intent = new Removal(target.Id, Guid.NewGuid(), state.Revision, reason);
                Checkpoint?.Invoke(ManagedPoint.BeforeRemoval);
                token.ThrowIfCancellationRequested();
                pending = Save(state, state with { Deleting = intent });
                Checkpoint?.Invoke(ManagedPoint.RemovalIntent);
                using var check = new PrivateBackupDirectory(_directory);
                Require(Hash(Pack(LoadIndex(profile))) == Hash(Pack(pending)));
                CheckReceipt(target);
                Capacity(_directory, 3L * MaximumBytes);
                token.ThrowIfCancellationRequested();
                LocalBackupFile.DeleteOwned(handle, path, target.Identity);
            }
            Checkpoint?.Invoke(ManagedPoint.Removed);
            Require(!Exists(path));
            WriteNew(Part($"{pending.Deleting!.Operation:N}.removed"), _ => Encode(ProofOfRemoval(pending, target)));
            Checkpoint?.Invoke(ManagedPoint.RemovalProved);
            state = await FinishRemoval(pending, CancellationToken.None).ConfigureAwait(false);
            Checkpoint?.Invoke(ManagedPoint.RemovalCommitted);

            deletedIds.Add(target.Id);
            freedBytes = checked(freedBytes + target.Size);
        }

        // If freeing backups restored space above an active plan's BudgetHold ceiling, clear the hold so the next
        // automatic backup cycle can resume immediately without waiting for cooldown expiry.
        bool clearedHold = false;
        if (deletedIds.Count > 0)
        {
            state = LoadIndex(profile);
            var updatedPlans = new PlanProgress[state.Plans.Length];
            for (int i = 0; i < state.Plans.Length; i++)
            {
                var p = state.Plans[i];
                if (p.Hold is { } hold && CaptureLimit(state, p.Policy) > hold.Limit)
                {
                    updatedPlans[i] = p with { Hold = null };
                    clearedHold = true;
                }
                else
                {
                    updatedPlans[i] = p;
                }
            }
            if (clearedHold) state = Save(state, state with { Plans = updatedPlans });
        }

        return new(deletedIds.Count, freedBytes, state.Revision, [.. deletedIds], clearedHold);
    }

    private static string RemovalReasonFor(ManagedIndex state, ManagedArtifact target)
    {
        if (state.Backups.Sum(b => b.Size) > TotalBudget) return "total";
        if (target.Plan is Guid planId && state.Plans.FirstOrDefault(p => p.Policy.Id == planId) is { } progress)
        {
            int unpinned = state.Backups.Count(b => b.Plan == planId && !b.Pinned);
            if (unpinned >= progress.Policy.Count) return "count";
        }
        return "bytes";
    }

    private static ManualCleanupPlan BuildManualCleanupPlan(
        ManagedIndex state,
        IReadOnlySet<Guid>? heritageProtectedIds,
        bool recoveryPending,
        long freeDiskBytes)
    {
        Validate(state);
        var held = ManagedRetention.Held(state);
        bool undecidedRemoval = state.Open.Any(u => u.Kind == UnresolvedOperation.Removal && !u.Acknowledged);
        bool blockedGlobally = recoveryPending || state.Capture != null || state.Deleting != null || undecidedRemoval;
        string? globalBlockReason = recoveryPending
            ? "Čeká nebo probíhá zotavení obnovy dat (Recovery). Dokončete jej před uvolňováním záloh."
            : state.Capture != null || state.Deleting != null
                ? "Předchozí operace automatické zálohy nebo odstraňování byla přerušena. Nejprve ji zotavte v Pokročilých možnostech."
                : undecidedRemoval
                    ? "V evidenci je nedořešené odstranění zálohy. Nejprve rozhodněte v Pokročilých možnostech."
                    : null;

        var plansById = state.Plans.ToDictionary(p => p.Policy.Id);

        // Identify the protected last verified complete backup for every active (enabled) plan.
        var protectedLastByPlan = new Dictionary<Guid, Guid>();
        foreach (var progress in state.Plans.Where(p => p.Policy.Enabled))
        {
            var policy = progress.Policy;
            var keep = ManagedRetention.Keep(state, policy, held);
            if (keep == null)
            {
                keep = state.Backups
                    .Where(b => b.Plan == policy.Id && b.Format == 2 && b.Complete && b.Receipt is { Completed: true } && !held.Contains(b.Id))
                    .OrderByDescending(b => b.Sequence ?? long.MinValue)
                    .ThenByDescending(b => b.PublishedUtc ?? DateTimeOffset.MinValue)
                    .FirstOrDefault();
            }
            if (keep != null) protectedLastByPlan[policy.Id] = keep.Id;
        }

        var ordered = ManagedRetention.Ordered(state.Backups).ToArray();
        var items = new List<ManualCleanupItem>(ordered.Length);
        foreach (var item in ordered)
        {
            bool heritagePaired = heritageProtectedIds != null && heritageProtectedIds.Contains(item.Id);
            bool verifiedReceipt = item.Format == 2 && item.Receipt is { Completed: true };
            PlanProgress? progress = item.Plan is Guid pid && plansById.TryGetValue(pid, out var found) ? found : null;
            bool isLastOfActivePlan = item.Plan is Guid activePlanId &&
                protectedLastByPlan.TryGetValue(activePlanId, out var keepId) && keepId == item.Id;

            ManualCleanupProtection protection;
            string reason;
            if (blockedGlobally)
            {
                protection = ManualCleanupProtection.ActiveRecoveryOrPending;
                reason = "Blokováno probíhající nebo nedokončenou operací.";
            }
            else if (held.Contains(item.Id))
            {
                protection = ManualCleanupProtection.UnresolvedRemoval;
                reason = "Čeká na vyřešení přerušeného odstranění.";
            }
            else if (heritagePaired)
            {
                protection = ManualCleanupProtection.HeritageMediaPaired;
                reason = "Chráněno – spárováno s mediální zálohou Heritage R4.";
            }
            else if (item.Pinned)
            {
                protection = ManualCleanupProtection.Pinned;
                reason = "Připnutá záloha – chráněna před odstraněním.";
            }
            else if (item.Format != 2 || item.Sequence == null || item.HistoricalRevision != null || !verifiedReceipt)
            {
                protection = ManualCleanupProtection.HistoricalOrUnordered;
                reason = "Historická nebo nečíslovaná záloha – chráněna.";
            }
            else if (item.External is { State: not MirrorState.Verified, Settled: false })
            {
                protection = ManualCleanupProtection.UnsettledMirror;
                reason = "Čeká na dokončení nebo rozhodnutí externí kopie.";
            }
            else if (isLastOfActivePlan)
            {
                protection = ManualCleanupProtection.ActivePlanLastComplete;
                reason = "Poslední ověřená úplná záloha aktivního plánu.";
            }
            else
            {
                protection = ManualCleanupProtection.None;
                reason = "Lze bezpečně uvolnit";
            }

            items.Add(new ManualCleanupItem(
                Id: item.Id,
                Sequence: item.Sequence,
                PlanId: item.Plan,
                PlanMode: progress?.Policy.Mode,
                CapturedUtc: item.CapturedUtc,
                PublishedUtc: item.PublishedUtc,
                Size: item.Size,
                Complete: item.Complete,
                VerifiedReceipt: verifiedReceipt,
                Pinned: item.Pinned,
                HeritagePaired: heritagePaired,
                Removable: protection == ManualCleanupProtection.None,
                Protection: protection,
                ProtectionReason: reason,
                Components: item.Payloads.Select(p => p.Id).ToArray(),
                Sha256: item.Sha256,
                Identity: item.Identity));
        }

        long totalBytes = state.Backups.Sum(b => b.Size);
        bool capacityBlocked = false;
        var summaryParts = new List<string>();
        foreach (var progress in state.Plans.Where(p => p.Policy.Enabled))
        {
            var policy = progress.Policy;
            int unpinned = state.Backups.Count(b => b.Plan == policy.Id && !b.Pinned);
            long planBytes = state.Backups.Where(b => b.Plan == policy.Id).Sum(b => b.Size);
            long room = CaptureLimit(state, policy);
            bool atCount = unpinned >= policy.Count;
            bool atBudget = room <= 0 || progress.Hold != null;
            if (atCount || atBudget) capacityBlocked = true;

            string limitState = atCount && atBudget
                ? $"dosažen limit počtu ({unpinned}/{policy.Count}) i prostoru"
                : atCount
                    ? $"dosažen limit počtu ({unpinned}/{policy.Count})"
                    : atBudget
                        ? "dosažen limit prostoru"
                        : $"počet {unpinned}/{policy.Count}";
            summaryParts.Add($"Plán: {limitState}, obsazeno {FormatMiB(planBytes)} z {FormatMiB(policy.Bytes)}");
        }
        if (totalBytes >= TotalBudget)
        {
            capacityBlocked = true;
            summaryParts.Add($"Celkový limit profilu vyčerpán ({FormatMiB(totalBytes)} z {FormatMiB(TotalBudget)}).");
        }
        if (summaryParts.Count == 0)
            summaryParts.Add($"Celkem v evidenci {state.Backups.Length} záloh ({FormatMiB(totalBytes)}).");

        string seal = ComputeCleanupSeal(state, heritageProtectedIds, recoveryPending);
        return new ManualCleanupPlan(
            Profile: state.Profile,
            Revision: state.Revision,
            PlanSeal: seal,
            BlockedGlobally: blockedGlobally,
            GlobalBlockReason: globalBlockReason,
            CapacityBlocked: capacityBlocked,
            CapacitySummary: string.Join("  •  ", summaryParts),
            TotalBytes: totalBytes,
            TotalBudgetBytes: TotalBudget,
            FreeDiskBytes: freeDiskBytes,
            Items: [.. items]);
    }

    private static string ComputeCleanupSeal(
        ManagedIndex state,
        IReadOnlySet<Guid>? heritageProtectedIds,
        bool recoveryPending)
    {
        var protectedSorted = heritageProtectedIds is null
            ? Array.Empty<Guid>()
            : heritageProtectedIds.Order().ToArray();
        return Hash(Encode(new
        {
            state.Profile,
            state.Revision,
            state.Self,
            RecoveryPending = recoveryPending,
            Heritage = protectedSorted,
            Items = state.Backups.Select(b => new { b.Id, b.Pinned, b.Size, b.Sha256, b.Identity, b.Sequence, b.Plan })
                .OrderBy(x => x.Id).ToArray()
        }));
    }

    private static string FormatMiB(long bytes) =>
        bytes >= Budgets.GiB
            ? $"{bytes / (double)Budgets.GiB:0.##} GiB"
            : bytes >= 1024 * 1024
                ? $"{bytes / (double)(1024 * 1024):0.#} MiB"
                : $"{bytes / 1024.0:0.#} KiB";
}
