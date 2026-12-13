using System.Runtime.Versioning;
using RadimHub.Storage;
using RadimHub.Backup;

namespace RadimHub.Restore;

public enum RestoreOutcome { Clean, Committed, RolledBack, Blocked, Deferred }

public sealed record RestoreResult(RestoreOutcome Outcome, Guid? OperationId = null, Exception? Failure = null)
{
    public bool RequiresRecovery => Outcome is RestoreOutcome.Blocked or RestoreOutcome.Deferred;
}

public sealed class RestoreEvidenceMismatchException(string message) : IOException(message);

public sealed class RestorePlanChangedException()
    : IOException("Cílová data se od náhledu změnila. Vytvořte nový náhled.");

internal enum RestorePoint { BeforeApply, AfterApply, AfterApplied, BeforeUndo, AfterUndo, BeforePrepared, BeforeJournalWrite, AfterTerminal, AfterArchive,
    BeforeRecoveryCoordination, BeforeRecoveryGate, BeforeClaim, BeforeClaimFlush, ClaimFlushed, ClaimPublished, AfterClaim,
    ProtectedOriginal, PublishedCandidate, WithdrawnCandidate, ReturnedOriginal, BeforeCommit, AfterRevalidation, AfterProtection }

/// <summary>Cooperative, recoverable coordination across independent stores.</summary>
[SupportedOSPlatform("windows")]
public sealed partial class RestoreCoordinator(RestoreGate gate, RestorePlanner planner)
{
    internal Action<RestorePoint, int>? Checkpoint { get; set; }
    /// <summary>Volume of a path and its free bytes; replaceable in tests.</summary>
    internal Func<string, RestoreVolume> Volumes { get; set; } = RestoreVolumes.Of;

    public RestoreResult Apply(RestorePlan plan, string confirmedHash, CancellationToken token = default)
    {
        if (plan.PreviewOnly)
            throw new InvalidOperationException("V2 preview cannot apply through the V1 restore coordinator.");
        RequireConfirmation(plan, confirmedHash, token);
        using var coordination = AcquireCoordination(plan.Steps, token);
        using var lease = EnterValidated(plan, confirmedHash, token);
        var journal = Prepare(plan, token);
        return Execute(plan, journal, token);
    }

    private RestoreResult Execute(RestorePlan plan, RestoreJournal journal, CancellationToken token)
    {
        try
        {
            if (journal.Claim != null) At(RestorePoint.AfterClaim, -1);
            token.ThrowIfCancellationRequested();
            RestoreJournal.WriteMarker(gate.Active, journal.OperationId);
            using (var copies = OpenCopies(gate.Pending, journal, token))
            {
                if (journal.Claim == null) copies.Dispose(); // Preserve the V1 copy lifetime.
                CheckOriginals(plan.Steps);
                for (int i = 0; i < journal.Steps.Length; i++)
                {
                    token.ThrowIfCancellationRequested();
                    var entry = journal.Steps[i];
                    SetStep(journal, i, StepState.ApplyIntent);
                    At(RestorePoint.BeforeApply, i);
                    token.ThrowIfCancellationRequested();
                    if (entry.Swap != null) Publish(journal, i, token);
                    else
                    {
                        var step = plan.Steps.Single(s => s.TargetId == entry.TargetId);
                        step.RequireCandidate();
                        step.Target.Apply(step.Preview.Candidate, entry.Original, entry.Target, journal.OperationId, token);
                    }
                    At(RestorePoint.AfterApply, i);
                    RequireRevision(Resolve(entry), entry.Target);
                    SetStep(journal, i, StepState.Applied);
                    At(RestorePoint.AfterApplied, i);
                }
                token.ThrowIfCancellationRequested();
                if (journal.Claim != null) At(RestorePoint.BeforeCommit, -1);
                foreach (var step in journal.Steps) RequireRevision(Resolve(step), step.Target);
                VerifySwaps(gate.Pending, journal, token);
                VerifyPrism(journal, token);
                if (journal.Claim != null) token.ThrowIfCancellationRequested();
            }
            journal = journal with { State = JournalState.Committed };
            Save(journal);
            At(RestorePoint.AfterTerminal, -1);
            return Archive(journal);
        }
        catch (Exception failure) when (failure is not OutOfMemoryException)
        {
            return journal.Claim == null ? RecoverLocked(failure) : RecoverOperation(journal, failure);
        }
    }

    /// <summary>Checks the confirmed plan under the restore gate without preparing recovery copies or writing active stores.</summary>
    public void Validate(RestorePlan plan, string confirmedHash, CancellationToken token = default)
    {
        using var lease = EnterValidated(plan, confirmedHash, token);
    }

    private IDisposable EnterValidated(RestorePlan plan, string confirmedHash, CancellationToken token)
    {
        RequireConfirmation(plan, confirmedHash, token);
        var lease = gate.EnterExclusive();
        try
        {
            CheckOriginals(plan.Steps);
            planner.ValidateComponents(plan, token);
            return lease;
        }
        catch
        {
            lease.Dispose();
            throw;
        }
    }

    private static void RequireConfirmation(RestorePlan plan, string confirmedHash, CancellationToken token)
    {
        if (!plan.CanApply || !plan.ConfirmationHash.Equals(confirmedHash, StringComparison.Ordinal))
            throw new InvalidOperationException("Obnova vyžaduje potvrzený plán bez otevřených konfliktů.");
        token.ThrowIfCancellationRequested();
    }

    private Coordination AcquireCoordination(PlanStep[] steps, CancellationToken token)
    {
        var coordination = new Coordination();
        try
        {
            foreach (var step in steps)
            {
                token.ThrowIfCancellationRequested();
                RequireTarget(step);
                step.RequireCandidate();
                if (step.Target.AcquireApplyCoordination(step.Preview.Candidate, step.Preview.Original) is { } lease)
                    coordination.Leases.Push(lease);
            }
            return coordination;
        }
        catch
        {
            coordination.Dispose();
            throw;
        }
    }

    private sealed class Coordination : IDisposable
    {
        internal Stack<IDisposable> Leases { get; } = new();
        public void Dispose()
        {
            while (Leases.TryPop(out var lease)) lease.Dispose();
        }
    }

    public RestoreResult Recover()
    {
        RecoveryEvidence? observed = null;
        try
        {
            gate.ValidateRoot();
            observed = ReadEvidence();
            At(RestorePoint.BeforeRecoveryCoordination, -1);
            using var coordination = new Coordination();
            if (observed is { Pending: true, Journal: { State: JournalState.Prepared or JournalState.RollingBack } journal })
            {
                foreach (var step in journal.Steps)
                {
                    var target = Resolve(step);
                    if (ReadTarget(target, () => target.AcquireRecoveryCoordination(step.Original, step.Target)) is { } held)
                        coordination.Leases.Push(held);
                }
            }
            At(RestorePoint.BeforeRecoveryGate, -1);
            using var lease = gate.EnterExclusive(waitForSharing: true);
            var current = ReadEvidence();
            if (!observed.Matches(current))
                throw new RestoreEvidenceMismatchException("Evidence zotavení se změnila při získávání zámků.");
            return RecoverLocked(current);
        }
        catch (Exception error) when (error is not OutOfMemoryException)
        {
            return RecoveryFailure(observed?.Journal, error);
        }
    }

    private sealed record RecoveryEvidence(bool Pending, Guid? Marker, RestoreJournal? Journal)
    {
        internal bool Matches(RecoveryEvidence current) =>
            Pending == current.Pending && Marker == current.Marker &&
            (Journal is null ? current.Journal is null : current.Journal is { } journal &&
                Journal.Version == journal.Version && Journal.OperationId == journal.OperationId &&
                Journal.PlanHash == journal.PlanHash && Journal.State == journal.State && Journal.Claim == journal.Claim &&
                Journal.Steps.SequenceEqual(journal.Steps));
    }

    private RecoveryEvidence ReadEvidence()
    {
        bool pending = RestoreGate.Exists(gate.Pending);
        Guid? marker = RestoreGate.Exists(gate.Active) ? RestoreJournal.ReadMarker(gate.Active) : null;
        if (pending)
        {
            var journal = RestoreJournal.Read(gate.Pending);
            VerifyClaim(gate.Pending, journal);
            if (journal.Claim != null && marker == null && (journal.State != JournalState.Prepared ||
                journal.Steps.Any(s => s.State != StepState.Waiting)))
                throw new RestoreEvidenceMismatchException("Missing V2 restore marker.");
            if (marker is not null && marker != journal.OperationId)
                throw new RestoreEvidenceMismatchException("Žurnál nepatří aktivní obnově.");
            return new(true, marker, journal);
        }
        if (marker is not Guid archived) return new(false, null, null);
        var archive = RestoreJournal.Read(ArchivePath(archived));
        VerifyClaim(ArchivePath(archived), archive);
        if (archive.OperationId != archived || archive.State is not (JournalState.Committed or JournalState.RolledBack))
            throw new RestoreEvidenceMismatchException("Ukazatel obnovy postrádá ověřený dokončený žurnál.");
        return new(false, marker, archive);
    }

    private static JournalStep PrepareMemory(PlanStep planStep, string staging, int i, Guid id, CancellationToken token, bool v2,
        ClaimStaging? owned = null)
    {
        var target = planStep.Target;
        var preview = planStep.Preview;
        RequireRevision(target, preview.Original);
        string? digest = null;
        LocalBackupIdentity? copyId = null;
        if (preview.Original.Exists)
        {
            string file = RestoreJournal.CopyPath(staging, i);
            target.CreateRecoveryCopy(file);
            if (!RestoreGate.Exists(file)) throw new IOException("Chybí vytvořená bezpečnostní kopie.");
            using (var stream = new FileStream(file, FileMode.Open, FileAccess.ReadWrite, FileShare.Read)) stream.Flush(true);
            var copy = new VerifiedRecoveryCopy(file);
            try
            {
                digest = copy.Hash();
                if (v2) copyId = copy.Identity;
                target.VerifyRecoveryCopy(copy.Path, preview.Original);
                owned?.Track(file, copy.Identity);
            }
            finally { copy.Close(); }
        }
        planStep.RequireCandidate();
        return new(planStep.TargetId, planStep.StorageIdentity, preview.Original,
            target.ExpectedRevision(preview.Candidate, preview.Original, id, token), digest) { CopyId = copyId };
    }

    private RestoreJournal Prepare(RestorePlan plan, CancellationToken token)
    {
        if (plan.Steps.Length > RestoreJournal.MaxTargets) throw new InvalidDataException("Příliš mnoho cílových úložišť.");
        CheckCapacity(plan, token);

        Guid id = Guid.NewGuid();
        string staging = Path.Combine(gate.Root, $"staging-{id:N}");
        Directory.CreateDirectory(staging);
        try
        {
            var steps = new JournalStep[plan.Steps.Length];
            for (int i = 0; i < steps.Length; i++)
            {
                token.ThrowIfCancellationRequested();
                var planStep = plan.Steps[i];
                steps[i] = PrepareMemory(planStep, staging, i, id, token, false);
            }
            CheckOriginals(plan.Steps);
            var journal = new RestoreJournal(1, id, plan.ConfirmationHash, JournalState.Prepared, steps);
            using (OpenCopies(staging, journal)) { }
            token.ThrowIfCancellationRequested();
            At(RestorePoint.BeforePrepared, -1);
            journal.Write(staging);
            RestoreJournal.Read(staging);
            TransientFileSystem.Run(() => Directory.Move(staging, gate.Pending));
            return journal;
        }
        catch
        {
            // The preparation of this process never became recovery evidence and no active data changed, so its own
            // copies are removed. A staging folder left by a terminated process stays for review (RecoveryArtifacts).
            try { if (RestoreGate.Exists(staging)) Directory.Delete(staging, recursive: true); }
            catch (Exception cleanup) when (cleanup is IOException or UnauthorizedAccessException) { }
            throw;
        }
    }

    /// <summary>
    /// Sums the demands per physical volume: the journal and every recovery copy (<see cref="IRestoreTarget.Preflight"/>) on the
    /// volume of the recovery root, and the data demands of <see cref="IRestoreCapacity"/> targets on their volumes. Any
    /// overflow or shortage stops the restore before the first copy.
    /// </summary>
    private void CheckCapacity(RestorePlan plan, CancellationToken token)
    {
        const long journalAllowance = 2L * 1024 * 1024;
        var volumes = new Dictionary<string, (long Bytes, long Free, bool Recovery)>(StringComparer.Ordinal);
        void Demand(string path, long bytes, bool recovery)
        {
            if (bytes < 0) throw new InvalidDataException("Neplatný odhad kapacity obnovy.");
            var volume = Volumes(path);
            volumes[volume.Key] = volumes.TryGetValue(volume.Key, out var sum)
                ? (checked(sum.Bytes + bytes), sum.Free, sum.Recovery || recovery)
                : (bytes, volume.Free, recovery);
        }
        try
        {
            Demand(gate.Root, journalAllowance, recovery: true);
            foreach (var step in plan.Steps)
            {
                token.ThrowIfCancellationRequested();
                Demand(gate.Root, step.Target.Preflight(step.Preview.Candidate), recovery: true);
                if (step.Target is IRestoreCapacity capacity)
                    foreach (var demand in capacity.DataDemands(step.Preview.Candidate)) Demand(demand.Path, demand.Bytes, recovery: false);
            }
        }
        catch (OverflowException)
        {
            throw new IOException("Kapacitní požadavek obnovy překročil číselný rozsah.");
        }
        foreach (var volume in volumes.Values)
            if (volume.Free < volume.Bytes)
                throw new IOException(volume.Recovery ? "Nedostatek místa pro bezpečnostní bod návratu."
                    : "Nedostatek místa na datovém svazku pro obnovu.");
    }

    private RestoreResult RecoverLocked(Exception? cause = null)
    {
        try { return RecoverLocked(ReadEvidence(), cause); }
        catch (Exception error) when (error is not OutOfMemoryException)
        {
            return RecoveryFailure(null, error, cause);
        }
    }

    private RestoreResult RecoverLocked(RecoveryEvidence evidence, Exception? cause = null)
    {
        var journal = evidence.Journal;
        try
        {
            if (journal is null) return new(RestoreOutcome.Clean, Failure: cause);
            if (!evidence.Pending || journal.State is JournalState.Committed or JournalState.RolledBack)
            {
                if (journal.Claim != null)
                {
                    using var terminalPins = PinTargets(journal);
                    VerifyPrism(journal, default);
                    using var verified = OpenCopies(evidence.Pending ? gate.Pending : ArchivePath(journal.OperationId), journal);
                    foreach (var step in journal.Steps)
                        RequireRevision(Resolve(step), journal.State == JournalState.Committed ? step.Target : step.Original);
                }
                if (evidence.Pending) return Archive(journal, cause);
                File.Delete(gate.Active);
                return Terminal(journal, cause);
            }
            if (journal.State == JournalState.Blocked)
                return new(RestoreOutcome.Blocked, journal.OperationId, cause ?? new IOException("Žurnál eviduje ručně řešitelný blokovaný stav."));

            if (evidence.Marker is null) RestoreJournal.WriteMarker(gate.Active, journal.OperationId);
            using var pins = PinTargets(journal);
            if (journal.Claim != null) CheckRollbackSpace(journal);
            using (var copies = OpenCopies(gate.Pending, journal))
            {
                // Verify all targets and hold all verified copies before the first rollback write.
                var undoRequired = new bool[journal.Steps.Length];
                for (int i = 0; i < journal.Steps.Length; i++)
                {
                    var step = journal.Steps[i];
                    var target = Resolve(step);
                    if (step.Swap != null) continue;
                    undoRequired[i] = RequiresUndo(step, target);
                    if (undoRequired[i])
                        ReadTarget(target, () =>
                        {
                            target.VerifyRollbackTarget(step.Target, step.Original, journal.OperationId);
                            return true;
                        });
                    else VerifyRestoredOriginal(target, copies[i], step, journal.OperationId);
                }
                journal = journal with { State = JournalState.RollingBack };
                Save(journal);
                for (int i = journal.Steps.Length - 1; i >= 0; i--)
                {
                    var step = journal.Steps[i];
                    var target = Resolve(step);
                    if (step.Swap != null)
                    {
                        UndoSwap(journal, i);
                        continue;
                    }
                    var completed = StepState.Reverted;
                    if (RequiresUndo(step, target))
                    {
                        SetStep(journal, i, StepState.RollbackIntent);
                        At(RestorePoint.BeforeUndo, i);
                        ReadTarget(target, () =>
                        {
                            target.RestoreOriginal(copies[i], step.Target, step.Original);
                            return true;
                        });
                        At(RestorePoint.AfterUndo, i);
                        RequireOriginal(step);
                    }
                    else if (undoRequired[i])
                    {
                        if (step.CreatesTarget && step.State == StepState.ApplyIntent)
                            throw new RestoreEvidenceMismatchException($"Publikované úložiště {step.TargetId} zmizelo před návratem.");
                        VerifyRestoredOriginal(target, copies[i], step, journal.OperationId);
                    }
                    else if (step.CreatesTarget && step.State is StepState.Waiting or StepState.ApplyIntent or StepState.Unpublished)
                        completed = StepState.Unpublished;
                    if (step.State != completed) SetStep(journal, i, completed);
                }
                foreach (var step in journal.Steps)
                {
                    RequireOriginal(step);
                    if (step.Swap == null && step.CreatesTarget && step.State == StepState.Reverted)
                        VerifyRestoredOriginal(Resolve(step), null, step, journal.OperationId);
                }
            }
            VerifyPrism(journal, default);
            journal = journal with { State = JournalState.RolledBack };
            Save(journal);
            At(RestorePoint.AfterTerminal, -1);
            return Archive(journal, cause);
        }
        catch (Exception error) when (error is not OutOfMemoryException)
        {
            if (error is RestoreEvidenceMismatchException && journal is { State: JournalState.Prepared or JournalState.RollingBack })
            {
                try
                {
                    // Persist the last proven step phases. Evidence still blocks writers if the journal cannot be written.
                    var persisted = RestoreJournal.Read(gate.Pending);
                    if (persisted.OperationId == journal.OperationId && persisted.State is JournalState.Prepared or JournalState.RollingBack)
                        (persisted with { State = JournalState.Blocked }).Write(gate.Pending);
                }
                catch (Exception blocked) when (blocked is not OutOfMemoryException) { }
            }
            return RecoveryFailure(journal, error, cause);
        }
    }

    private static RestoreResult RecoveryFailure(RestoreJournal? journal, Exception error, Exception? cause = null) =>
        new(IsRecoveryTransient(error) ? RestoreOutcome.Deferred : RestoreOutcome.Blocked,
            journal?.OperationId, cause is null ? error : new AggregateException(cause, error));

    internal static bool IsRecoveryTransient(Exception error) => error is TransientRecoveryException || Sharing(error) ||
        error is IOException && error.HResult is unchecked((int)0x80070020) or unchecked((int)0x80070021) or
            unchecked((int)0x80070027) or unchecked((int)0x80070070) or unchecked((int)0x800704C8);

    private sealed class TransientRecoveryException(Exception cause) : IOException("Úložiště obnovy je dočasně nedostupné.", cause);

    private static T ReadTarget<T>(IRestoreTarget target, Func<T> operation)
    {
        try { return operation(); }
        catch (Exception error) when (target.IsTransientRecoveryError(error))
        {
            throw new TransientRecoveryException(error);
        }
    }

    private RestoreResult Archive(RestoreJournal journal, Exception? cause = null)
    {
        if (journal.Claim is { } claim)
        {
            string archive = ArchivePath(journal.OperationId);
            RetryMove(() =>
            {
                VerifyClaim(gate.Pending, journal);
                using var handle = LocalBackupFile.OpenForRename(gate.Pending, true);
                if (LocalBackupFile.Identify(handle, gate.Pending, true) != claim.DirectoryId)
                    throw new RestoreEvidenceMismatchException("Changed terminal directory.");
                LocalBackupFile.RenameNew(handle, archive);
            }, () =>
            {
                if (!new RecoveryEvidence(true, journal.OperationId, journal).Matches(ReadEvidence()))
                    throw new RestoreEvidenceMismatchException("Changed terminal evidence.");
                using var copies = OpenCopies(gate.Pending, journal);
            });
            VerifyClaim(archive, journal);
        }
        else TransientFileSystem.Run(() => Directory.Move(gate.Pending, ArchivePath(journal.OperationId)));
        At(RestorePoint.AfterArchive, -1);
        if (RestoreGate.Exists(gate.Active)) File.Delete(gate.Active);
        return Terminal(journal, cause);
    }

    private static RestoreResult Terminal(RestoreJournal journal, Exception? cause) =>
        new(journal.State == JournalState.Committed ? RestoreOutcome.Committed : RestoreOutcome.RolledBack, journal.OperationId, cause);

    private string ArchivePath(Guid id) => Path.Combine(gate.Root, $"completed-{id:N}");

    private void CheckOriginals(PlanStep[] steps)
    {
        foreach (var step in steps)
        {
            RequireTarget(step);
            RequireRevision(step.Target, step.Preview.Original);
        }
    }

    private void RequireTarget(PlanStep step)
    {
        var target = planner.Resolve(step.TargetId, step.StorageIdentity);
        if (!ReferenceEquals(target, step.Target) || target.ComponentId != step.ComponentId || target.TargetId != step.TargetId)
            throw new InvalidOperationException("Plán byl vytvořen pro jiný registr obnovy.");
    }

    private RecoveryCopies OpenCopies(string directory, RestoreJournal journal, CancellationToken token = default)
    {
        var copies = new RecoveryCopies(journal.Steps.Length);
        try
        {
            if (journal.Claim != null) copies.Pin = new PrivateBackupDirectory(directory);
            VerifyClaim(directory, journal);
            VerifySwaps(directory, journal, token);
            for (int i = 0; i < journal.Steps.Length; i++)
            {
                var step = journal.Steps[i];
                var target = Resolve(step);
                if (step.Swap != null || !step.Original.Exists) continue;
                string path = RestoreJournal.CopyPath(directory, i);
                if (!RestoreGate.Exists(path))
                    throw new RestoreEvidenceMismatchException("Chybí bezpečnostní kopie uvedená v žurnálu.");
                var copy = copies[i] = new VerifiedRecoveryCopy(path);
                if (step.CopyId is { } id && copy.Identity != id || copy.Hash() != step.CopyHash)
                    throw new RestoreEvidenceMismatchException("Otisk bezpečnostní kopie neodpovídá žurnálu.");
                ReadTarget(target, () =>
                {
                    target.VerifyRecoveryCopy(copy.Path, step.Original);
                    return true;
                });
            }
            return copies;
        }
        catch
        {
            copies.Dispose();
            throw;
        }
    }

    private sealed class RecoveryCopies(int count) : IDisposable
    {
        internal IDisposable? Pin;
        private readonly VerifiedRecoveryCopy?[] _copies = new VerifiedRecoveryCopy?[count];
        internal VerifiedRecoveryCopy? this[int index] { get => _copies[index]; set => _copies[index] = value; }
        public void Dispose()
        {
            foreach (var copy in _copies) copy?.Close();
            Array.Clear(_copies);
            Pin?.Dispose();
            Pin = null;
        }
    }

    private static bool RequiresUndo(JournalStep step, IRestoreTarget target)
    {
        var live = ReadTarget(target, target.ReadRevision);
        if (live == step.Original) return false;
        if (live == step.Target && step.State is StepState.ApplyIntent or StepState.Applied or StepState.RollbackIntent) return true;
        throw new RestoreEvidenceMismatchException($"Živá revize nebo fáze úložiště {step.TargetId} neodpovídá žurnálu.");
    }

    private static void VerifyRestoredOriginal(IRestoreTarget target, VerifiedRecoveryCopy? copy, JournalStep step, Guid operationId)
    {
        ReadTarget(target, () =>
        {
            if (copy is not null) target.VerifyRestoredOriginal(copy, step.Original);
            else if (step.CreatesTarget && step.State is StepState.Applied or StepState.RollbackIntent or StepState.Reverted)
                target.VerifyRestoredAbsence(step.Target, operationId);
            return true;
        });
    }

    private void RequireOriginal(JournalStep step)
    {
        var target = Resolve(step);
        if (ReadTarget(target, target.ReadRevision) != step.Original)
            throw new RestoreEvidenceMismatchException($"Úložiště {step.TargetId} nemá původní revizi.");
    }

    private void VerifyPrism(RestoreJournal journal, CancellationToken token)
    {
        if (journal.Claim == null || Resolve(journal.Steps[0]) is not PrismProjection.Part first) return;
        if (journal.Steps.Length != 4 || journal.Steps.Any(s => Resolve(s) is not PrismProjection.Part p || p.Group != first.Group))
            throw new InvalidDataException("Incomplete Prism group.");
        _ = first.Group.Inspect(token);
        CheckRollbackSpace(journal);
    }

    private IRestoreTarget Resolve(JournalStep step) => planner.Resolve(step.TargetId, step.StorageIdentity);

    private static void RequireRevision(IRestoreTarget target, RestoreRevision revision)
    {
        if (target.ReadRevision() != revision) throw new RestorePlanChangedException();
    }

    private void SetStep(RestoreJournal journal, int index, StepState state)
    {
        journal.Steps[index] = journal.Steps[index] with { State = state };
        Save(journal, index);
    }

    private void Save(RestoreJournal journal, int ordinal = -1)
    {
        At(RestorePoint.BeforeJournalWrite, ordinal);
        if (journal.Claim != null)
        {
            VerifyClaim(gate.Pending, journal);
            if (RestoreJournal.ReadMarker(gate.Active) != journal.OperationId)
                throw new RestoreEvidenceMismatchException("Changed active restore marker.");
        }
        journal.Write(gate.Pending);
    }

    private void At(RestorePoint point, int ordinal) => Checkpoint?.Invoke(point, ordinal);
}
