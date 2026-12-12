using RadimHub.Backup;

namespace RadimHub.Restore;

internal sealed record V2RestoreResult(RestoreResult Transaction, bool Incomplete,
    IReadOnlyList<OmittedPreviewTarget> Omitted, IReadOnlyList<V2PreviewWarning> Warnings);

public sealed partial class RestoreCoordinator
{
    internal Action<SwapPhase>? PhaseSaved { get; set; }
    internal bool? PreclaimCleanupComplete { get; private set; }
    // Read-only views for qualification isolation checks (R13-E).
    internal string RecoveryRoot => gate.Root;
    internal RestorePlanner Planner => planner;
    // Synchronous like the target coordination leases. No awaiting under a thread-affine store lock.
    internal V2RestoreResult ApplyV2(V2RestorePreview preview, string confirmation, CancellationToken token = default)
    {
        At(RestorePoint.BeforeClaim, -1);
        if (preview.Owner != planner || !StringComparer.OrdinalIgnoreCase.Equals(preview.RecoveryRoot, gate.Root))
            throw new RestorePlanChangedException();
        using var claim = preview.BeginClaim(confirmation, token);
        var plan = preview.LegacyProjection;
        var memory = plan.Steps.ToDictionary(s => s.TargetId, StringComparer.Ordinal);
        var disk = preview.Disk.ToDictionary(d => d.Target.TargetId, StringComparer.Ordinal);
        var ids = memory.Keys.Concat(disk.Keys).Order(StringComparer.Ordinal).ToArray();
        using var coordination = new Coordination();
        foreach (string id in ids)
        {
            token.ThrowIfCancellationRequested();
            if (memory.TryGetValue(id, out var item))
            {
                RequireTarget(item);
                item.RequireCandidate();
                if (item.Target.AcquireApplyCoordination(item.Preview.Candidate, item.Preview.Original) is { } held)
                    coordination.Leases.Push(held);
            }
            else
            {
                var step = disk[id];
                if (step.Target is not IDiskTransactionTarget target || planner.Resolve(id, step.StorageIdentity) != target ||
                    step.Dependencies.Count != 0)
                    throw new InvalidDataException("No qualified transactional disk target.");
                target.ValidateSelection(step, plan.Mode);
                if (target.AcquireCoordination(step.Original) is { } held) coordination.Leases.Push(held);
            }
        }
        using var lease = gate.EnterExclusive();
        gate.RequireNoEvidence();
        using var root = new PrivateBackupDirectory(gate.Root);
        using var stage = new PrivateBackupDirectory(preview.StagingRoot);
        using var sourceParent = new PrivateBackupDirectory(Path.GetDirectoryName(preview.SourcePath)!);
        using var source = BackupContentReader.OpenStableFile(preview.SourcePath);
        if (LocalBackupFile.Identify(source.SafeFileHandle, preview.SourcePath) != preview.Source.Identity ||
            source.Length != preview.Source.Length || DiskTransaction.Hash(source, token) != preview.Source.Sha256)
            throw new RestorePlanChangedException();
        foreach (var target in disk.Values.Select(s => (IDiskTransactionTarget)s.Target))
        {
            string parent = DiskTransaction.Parent(target);
            if (!Path.IsPathFullyQualified(target.LivePath) || target.LivePath != Path.GetFullPath(target.LivePath) ||
                Overlaps(parent, gate.Root) || Overlaps(parent, stage.Path) || Overlaps(parent, preview.SourcePath) ||
                disk.Values.Any(s => s.Target != target && Overlaps(((IDiskTransactionTarget)s.Target).LivePath, target.LivePath)) ||
                PreviewCapacity.LocalVolume(parent).Key != PreviewCapacity.LocalVolume(gate.Root).Key ||
                Volumes(parent).Key != Volumes(gate.Root).Key)
                throw new InvalidDataException("Unsafe disk target location.");
            coordination.Leases.Push(new PrivateBackupDirectory(parent));
        }
        if (Overlaps(gate.Root, stage.Path) || Overlaps(gate.Root, preview.SourcePath))
            throw new InvalidDataException("Overlapping recovery evidence.");
        var stores = plan.Steps.Select(step => MemoryPath(step.Target)).ToArray();
        foreach (var store in stores)
        {
            LocalStoragePath.Require(store);
            if (Overlaps(store, gate.Root) || Overlaps(store, stage.Path) || Overlaps(store, preview.SourcePath) ||
                stores.Count(other => Overlaps(store, other)) != 1 ||
                disk.Values.Any(s => Overlaps(store, ((IDiskTransactionTarget)s.Target).LivePath)))
                throw new InvalidDataException("Overlapping target or evidence.");
        }
        Validate();
        At(RestorePoint.AfterRevalidation, -1);
        CheckV2Space(preview, token);
        string staging = Path.Combine(gate.Root, $"staging-{preview.Operation:N}");
        if (RestoreGate.Exists(staging) || RestoreGate.Exists(ArchivePath(preview.Operation)))
            throw new IOException("Restore operation already exists.");
        PreclaimCleanupComplete = null;
        using var owned = new ClaimStaging(clean => PreclaimCleanupComplete = clean);
        owned.Directory(staging);
        var claimId = new V2Claim(preview.PlanId, preview.Source, DiskTransaction.DirectoryId(staging),
            DiskTransaction.DirectoryId(gate.Root), preview.Incomplete, preview.Omitted.SingleOrDefault()?.Id);
        var journal = new RestoreJournal(2, preview.Operation, confirmation, JournalState.Prepared,
            new JournalStep[ids.Length]) { Claim = claimId };
        using (var pinned = new PrivateBackupDirectory(staging))
        {
            for (int i = 0; i < ids.Length; i++)
            {
                token.ThrowIfCancellationRequested();
                string id = ids[i];
                journal.Steps[i] = memory.TryGetValue(id, out var step)
                    ? PrepareMemory(step, staging, i, preview.Operation, token, true, owned)
                    : DiskTransaction.Prepare((IDiskTransactionTarget)disk[id].Target, disk[id], staging, i, preview, token, owned);
            }
            using (OpenCopies(staging, journal, token)) { }
            At(RestorePoint.AfterProtection, -1);
            Validate();
            CheckV2Space(preview, token, prepared: true);
            At(RestorePoint.BeforeClaimFlush, -1);
            journal.Write(staging, owned);
            var saved = RestoreJournal.Read(staging);
            if (!new RecoveryEvidence(true, null, journal).Matches(new(true, null, saved)))
                throw new RestoreEvidenceMismatchException("Journal changed before publication.");
            At(RestorePoint.ClaimFlushed, -1);
            Validate();
            CheckV2Space(preview, token, prepared: true);
        }
        using (var handle = LocalBackupFile.OpenForRename(staging, true))
        {
            if (LocalBackupFile.Identify(handle, staging, true) != claimId.DirectoryId)
                throw new RestoreEvidenceMismatchException("Changed staging root.");
            claim.Check();
            token.ThrowIfCancellationRequested();
            owned.Publishing = true;
            LocalBackupFile.RenameNew(handle, gate.Pending);
        }
        RestoreResult result;
        try
        {
            At(RestorePoint.ClaimPublished, -1);
            claim.Published();
            VerifyClaim(gate.Pending, journal);
            if (!new RecoveryEvidence(true, null, journal).Matches(ReadEvidence()))
                throw new RestoreEvidenceMismatchException("Changed claim after publication.");
            result = Execute(plan, journal, token);
        }
        catch (Exception error) when (error is not OutOfMemoryException)
        {
            result = RecoverOperation(journal, error);
        }
        return new(result, preview.Incomplete, preview.Omitted, preview.Warnings);

        void Validate()
        {
            preview.RequireConfirmation(confirmation, claim);
            planner.RevalidateTargets(preview, token);
            planner.ValidateComponents(plan, token);
            token.ThrowIfCancellationRequested();
        }
    }

    private RestoreResult RecoverOperation(RestoreJournal journal, Exception cause)
    {
        try
        {
            var evidence = ReadEvidence();
            if (evidence.Journal is not { } found || found.OperationId != journal.OperationId ||
                found.Claim != journal.Claim || found.PlanHash != journal.PlanHash || found.Steps.Length != journal.Steps.Length ||
                !found.Steps.Select(Reset).SequenceEqual(journal.Steps.Select(Reset)))
                throw new RestoreEvidenceMismatchException("Lost ownership of V2 restore.");
            return RecoverLocked(evidence, cause);
        }
        catch (Exception error) when (error is not OutOfMemoryException) { return RecoveryFailure(journal, error, cause); }

        static JournalStep Reset(JournalStep step) => step with
        {
            State = StepState.Waiting,
            Swap = step.Swap is null ? null : step.Swap with { Phase = SwapPhase.Ready }
        };
    }

    private static string MemoryPath(IRestoreTarget target) => target switch
    {
        DocumentRestoreTarget document => document.FilePath,
        IReadOnlyPreviewCapacity { LivePath: { } path } => path,
        IRestoreCapacity when Path.IsPathFullyQualified(target.StorageIdentity) => target.StorageIdentity,
        _ => throw new InvalidDataException("A verified store location is required.")
    };

    private static bool Overlaps(string a, string b) =>
        (a + Path.DirectorySeparatorChar).StartsWith(b + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase) ||
        (b + Path.DirectorySeparatorChar).StartsWith(a + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase);

    private void CheckV2Space(V2RestorePreview preview, CancellationToken token, bool prepared = false)
    {
        var demands = new List<PreviewSpaceDemand> { new(gate.Root, 2L << 20, PreviewSpaceKind.Working) };
        foreach (var step in preview.LegacyProjection.Steps)
        {
            token.ThrowIfCancellationRequested();
            var bytes = step.Preview.Candidate;
            demands.Add(new(gate.Root, step.Target.Preflight(bytes), PreviewSpaceKind.Protection, prepared));
            if (step.Target is IRestoreCapacity capacity)
            {
                var data = capacity.DataDemands(bytes);
                if (data.Count == 0 && (step.Preview.Original.Exists ||
                    step.Target.ExpectedRevision(bytes, step.Preview.Original, preview.Operation, token).Exists))
                    throw new InvalidDataException("Unknown target capacity.");
                demands.AddRange(data.Select(d => new PreviewSpaceDemand(d.Path, d.Bytes, PreviewSpaceKind.Publication)));
            }
            else if (step.Target is IReadOnlyPreviewCapacity estimate)
                demands.AddRange(estimate.EstimatePreviewSpace(bytes, step.Preview.Original, gate.Root)
                    .Where(d => d.Kind != PreviewSpaceKind.Protection));
            else throw new InvalidDataException("Unknown target capacity.");
        }
        long remaining = DiskRestoreWorkspace.MaxStagingBytes;
        foreach (var step in preview.Disk)
        {
            long bytes = step.Target is ICollectionTransactionTarget collection
                ? CollectionSnapshot.Size(collection, step, preview.LegacyProjection.Mode, token)
                : step.Candidates.Sum(c => c.Seal.Length);
            if (bytes > remaining) throw new InvalidDataException("Materialized restore budget exceeded.");
            remaining -= bytes;
            demands.Add(new(gate.Root, bytes, PreviewSpaceKind.Candidate, prepared));
        }
        CheckLocalSpace(demands);
    }

    private void CheckRollbackSpace(RestoreJournal journal)
    {
        var demands = new List<PreviewSpaceDemand> { new(gate.Root, 2L << 20, PreviewSpaceKind.Working) };
        for (int i = 0; i < journal.Steps.Length; i++)
        {
            var step = journal.Steps[i];
            if (step.Swap != null) continue;
            long bytes = step.CopyId == null ? 0 : new FileInfo(RestoreJournal.CopyPath(gate.Pending, i)).Length;
            demands.Add(new(MemoryPath(Resolve(step)), checked(bytes * 2 + (16L << 20)), PreviewSpaceKind.Working));
        }
        CheckLocalSpace(demands);
    }

    private void CheckLocalSpace(List<PreviewSpaceDemand> demands)
    {
        PreviewCapacity.Check(demands, PreviewCapacity.LocalVolume, DiskRestoreWorkspace.ReserveBytes);
        PreviewCapacity.Check(demands, Volumes, DiskRestoreWorkspace.ReserveBytes);
    }

    private void VerifyClaim(string directory, RestoreJournal journal)
    {
        if (journal.Claim is not { } claim) return;
        using var pin = new PrivateBackupDirectory(directory);
        VerifyDirectory(gate.Root, directory, claim);
        foreach (var step in journal.Steps)
            if ((Resolve(step) is IDiskTransactionTarget) != (step.Swap != null))
                throw new RestoreEvidenceMismatchException("Wrong restore participant type.");
    }

    internal static void VerifyDirectory(string root, string directory, V2Claim claim)
    {
        if (DiskTransaction.DirectoryId(root) != claim.RootId || DiskTransaction.DirectoryId(directory) != claim.DirectoryId)
            throw new RestoreEvidenceMismatchException("Unrecognized recovery directory.");
    }

    private Coordination PinTargets(RestoreJournal journal)
    {
        var pins = new Coordination();
        try
        {
            if (journal.Claim != null)
            {
                pins.Leases.Push(new PrivateBackupDirectory(gate.Root));
                foreach (var step in journal.Steps.Where(s => s.Swap != null))
                    pins.Leases.Push(new PrivateBackupDirectory(DiskTransaction.Parent((IDiskTransactionTarget)Resolve(step))));
            }
            return pins;
        }
        catch { pins.Dispose(); throw; }
    }

    private void VerifySwaps(string root, RestoreJournal journal, CancellationToken token = default)
    {
        for (int i = 0; i < journal.Steps.Length; i++)
            if (journal.Steps[i].Swap != null)
                DiskTransaction.Inspect((IDiskTransactionTarget)Resolve(journal.Steps[i]), journal.Steps[i], root, i, token);
    }

    private void Phase(RestoreJournal journal, int i, SwapPhase phase)
    {
        var step = journal.Steps[i];
        journal.Steps[i] = step with { Swap = step.Swap! with { Phase = phase } };
        Save(journal, i);
        PhaseSaved?.Invoke(phase);
    }

    private static bool Sharing(Exception error)
    {
        while (error is IOException and not (RestoreEvidenceMismatchException or RecoveryRootPermissionsException))
        {
            if (error.HResult is unchecked((int)0x80070020) or unchecked((int)0x80070021)) return true;
            if (error is FileNotFoundException or DirectoryNotFoundException || error.InnerException == null) return false;
            error = error.InnerException;
        }
        return error is System.ComponentModel.Win32Exception { NativeErrorCode: 32 or 33 };
    }

    private static void RetryMove(Action move, Action validate)
    {
        for (int attempt = 0; ; attempt++)
        {
            try
            {
                if (attempt != 0) validate();
                move();
                return;
            }
            catch (Exception ex) when (attempt < 4 && Sharing(ex)) { Thread.Sleep(10 << attempt); }
        }
    }

    private void MoveStep(RestoreJournal journal, int i, IDiskTransactionTarget target, string from, string to,
        RestoreRevision revision, CancellationToken token) =>
        RetryMove(() => DiskTransaction.Move(target, from, to, revision, token), () =>
        {
            token.ThrowIfCancellationRequested();
            if (!new RecoveryEvidence(true, journal.OperationId, journal).Matches(ReadEvidence()))
                throw new RestoreEvidenceMismatchException("Changed swap intent.");
            DiskTransaction.Inspect(target, journal.Steps[i], gate.Pending, i, token);
        });

    private void Publish(RestoreJournal journal, int i, CancellationToken token)
    {
        var step = journal.Steps[i];
        var target = (IDiskTransactionTarget)Resolve(step);
        string root = gate.Pending;
        DiskTransaction.Inspect(target, step, root, i, token);
        Phase(journal, i, SwapPhase.ProtectIntent);
        if (step.Original.Exists)
            MoveStep(journal, i, target, target.LivePath, DiskTransaction.Old(root, i), step.Original, token);
        At(RestorePoint.ProtectedOriginal, i);
        var physical = DiskTransaction.Inspect(target, journal.Steps[i], root, i, token);
        if (step.Original.Exists && physical != SwapPhase.Protected)
            throw new RestoreEvidenceMismatchException("Original not protected.");
        Phase(journal, i, SwapPhase.Protected);
        token.ThrowIfCancellationRequested();
        Phase(journal, i, SwapPhase.PublishIntent);
        MoveStep(journal, i, target, DiskTransaction.New(root, i), target.LivePath, step.Target, token);
        At(RestorePoint.PublishedCandidate, i);
        if (DiskTransaction.Inspect(target, journal.Steps[i], root, i, token) != SwapPhase.Published)
            throw new RestoreEvidenceMismatchException("Disk publication not verified.");
        Phase(journal, i, SwapPhase.Published);
    }

    private void UndoSwap(RestoreJournal journal, int i)
    {
        var step = journal.Steps[i];
        var target = (IDiskTransactionTarget)Resolve(step);
        string root = gate.Pending;
        var state = DiskTransaction.Inspect(target, step, root, i);
        if (step.State is StepState.Reverted or StepState.Unpublished) return;
        if (step.State == StepState.Waiting)
        {
            SetStep(journal, i, step.CreatesTarget ? StepState.Unpublished : StepState.Reverted);
            return;
        }
        SetStep(journal, i, StepState.RollbackIntent);
        At(RestorePoint.BeforeUndo, i);
        if (state == SwapPhase.Published)
        {
            Phase(journal, i, SwapPhase.WithdrawIntent);
            MoveStep(journal, i, target, target.LivePath, DiskTransaction.New(root, i), step.Target, default);
            At(RestorePoint.WithdrawnCandidate, i);
            state = DiskTransaction.Inspect(target, journal.Steps[i], root, i);
            if (state == SwapPhase.Published) throw new RestoreEvidenceMismatchException("Candidate not withdrawn.");
            Phase(journal, i, SwapPhase.Withdrawn);
        }
        if (state == SwapPhase.Protected)
        {
            Phase(journal, i, SwapPhase.ReturnIntent);
            MoveStep(journal, i, target, DiskTransaction.Old(root, i), target.LivePath, step.Original, default);
            At(RestorePoint.ReturnedOriginal, i);
        }
        if (DiskTransaction.Inspect(target, journal.Steps[i], root, i) != SwapPhase.Ready)
            throw new RestoreEvidenceMismatchException("Original not verified.");
        Phase(journal, i, SwapPhase.Returned);
        At(RestorePoint.AfterUndo, i);
        SetStep(journal, i, StepState.Reverted);
    }
}
