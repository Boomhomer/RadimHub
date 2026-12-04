using System.Runtime.Versioning;
using RadimHub.Storage;

namespace RadimHub.Restore;

public enum RestoreOutcome { Clean, Committed, RolledBack, Blocked }

public sealed record RestoreResult(RestoreOutcome Outcome, Guid? OperationId = null, Exception? Failure = null);

public sealed class RestorePlanChangedException()
    : IOException("Cílová data se od náhledu změnila. Vytvořte nový náhled.");

internal enum RestorePoint { BeforeApply, AfterApply, AfterApplied, BeforeUndo, AfterUndo, BeforePrepared, BeforeJournalWrite, AfterTerminal, AfterArchive }

/// <summary>Cooperative, recoverable coordination across independent stores.</summary>
[SupportedOSPlatform("windows")]
public sealed class RestoreCoordinator(RestoreGate gate, RestorePlanner planner)
{
    internal Action<RestorePoint, int>? Checkpoint { get; set; }
    /// <summary>Volume of a path and its free bytes; replaceable in tests.</summary>
    internal Func<string, RestoreVolume> Volumes { get; set; } = RestoreVolumes.Of;

    public RestoreResult Apply(RestorePlan plan, string confirmedHash, CancellationToken token = default)
    {
        RequireConfirmation(plan, confirmedHash, token);
        using var coordination = AcquireCoordination(plan.Steps, token);
        using var lease = EnterValidated(plan, confirmedHash, token);
        var journal = Prepare(plan, token);
        try
        {
            token.ThrowIfCancellationRequested();
            RestoreJournal.WriteMarker(gate.Active, journal.OperationId);
            VerifyCopies(gate.Pending, journal);
            CheckOriginals(plan.Steps);
            for (int i = 0; i < plan.Steps.Length; i++)
            {
                token.ThrowIfCancellationRequested();
                var step = plan.Steps[i];
                SetStep(journal, i, StepState.ApplyIntent);
                At(RestorePoint.BeforeApply, i);
                token.ThrowIfCancellationRequested();
                step.RequireCandidate();
                step.Target.Apply(step.Preview.Candidate, journal.Steps[i].Original, journal.Steps[i].Target, journal.OperationId, token);
                At(RestorePoint.AfterApply, i);
                RequireRevision(step.Target, journal.Steps[i].Target);
                SetStep(journal, i, StepState.Applied);
                At(RestorePoint.AfterApplied, i);
            }
            token.ThrowIfCancellationRequested();
            foreach (var step in journal.Steps) RequireRevision(Resolve(step), step.Target);
            journal = journal with { State = JournalState.Committed };
            Save(journal);
            At(RestorePoint.AfterTerminal, -1);
            return Archive(journal);
        }
        catch (Exception failure) when (failure is not OutOfMemoryException)
        {
            return RecoverLocked(failure);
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
        var lease = gate.EnterWriter();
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
                if (step.Target.AcquireCoordination(step.Preview.Original) is { } lease) coordination.Leases.Push(lease);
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
        using var lease = gate.Acquire(waitForSharing: true);
        return RecoverLocked();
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
                var target = planStep.Target;
                var preview = planStep.Preview;
                RequireRevision(target, preview.Original);
                string? digest = null;
                if (preview.Original.Exists)
                {
                    string file = RestoreJournal.CopyPath(staging, i);
                    target.CreateRecoveryCopy(file);
                    if (!RestoreGate.Exists(file)) throw new IOException("Chybí vytvořená bezpečnostní kopie.");
                    using (var stream = new FileStream(file, FileMode.Open, FileAccess.ReadWrite, FileShare.Read)) stream.Flush(true);
                    target.VerifyRecoveryCopy(file, preview.Original);
                    digest = Integrity.HashFile(file);
                }
                planStep.RequireCandidate();
                steps[i] = new(planStep.TargetId, planStep.StorageIdentity, preview.Original,
                    target.ExpectedRevision(preview.Candidate, preview.Original, id, token), digest);
            }
            CheckOriginals(plan.Steps);
            var journal = new RestoreJournal(1, id, plan.ConfirmationHash, JournalState.Prepared, steps);
            VerifyCopies(staging, journal);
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
        RestoreJournal? journal = null;
        try
        {
            bool pending = RestoreGate.Exists(gate.Pending);
            Guid? marker = RestoreGate.Exists(gate.Active) ? RestoreJournal.ReadMarker(gate.Active) : null;
            if (!pending)
            {
                if (marker is not Guid archived) return new(RestoreOutcome.Clean, Failure: cause);
                journal = RestoreJournal.Read(ArchivePath(archived));
                if (journal.OperationId != archived || journal.State is not (JournalState.Committed or JournalState.RolledBack))
                    throw new InvalidDataException("Ukazatel obnovy postrádá ověřený dokončený žurnál.");
                File.Delete(gate.Active);
                return Terminal(journal, cause);
            }

            journal = RestoreJournal.Read(gate.Pending);
            if (marker is not null && marker != journal.OperationId)
            {
                journal = null;
                throw new InvalidDataException("Žurnál nepatří aktivní obnově.");
            }
            if (journal.State is JournalState.Committed or JournalState.RolledBack) return Archive(journal, cause);
            if (journal.State == JournalState.Blocked)
                return new(RestoreOutcome.Blocked, journal.OperationId, cause ?? new IOException("Žurnál eviduje ručně řešitelný blokovaný stav."));

            VerifyCopies(gate.Pending, journal);
            // Detect unknown revisions across the whole operation before undoing any step.
            foreach (var step in journal.Steps) RequiresUndo(step, Resolve(step));
            journal = journal with { State = JournalState.RollingBack };
            Save(journal);
            for (int i = journal.Steps.Length - 1; i >= 0; i--)
            {
                var step = journal.Steps[i];
                var target = Resolve(step);
                if (RequiresUndo(step, target))
                {
                    string? copy = VerifyCopy(gate.Pending, step, i);
                    SetStep(journal, i, StepState.RollbackIntent);
                    At(RestorePoint.BeforeUndo, i);
                    target.RestoreOriginal(copy, step.Target, step.Original);
                    At(RestorePoint.AfterUndo, i);
                    RequireRevision(target, step.Original);
                }
                if (step.State != StepState.Reverted) SetStep(journal, i, StepState.Reverted);
            }
            foreach (var step in journal.Steps) RequireRevision(Resolve(step), step.Original);
            journal = journal with { State = JournalState.RolledBack };
            Save(journal);
            At(RestorePoint.AfterTerminal, -1);
            return Archive(journal, cause);
        }
        catch (Exception error) when (error is not OutOfMemoryException)
        {
            if (journal is not null && journal.State is not (JournalState.Committed or JournalState.RolledBack or JournalState.Blocked))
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
            return new(RestoreOutcome.Blocked, journal?.OperationId, cause is null ? error : new AggregateException(cause, error));
        }
    }

    private RestoreResult Archive(RestoreJournal journal, Exception? cause = null)
    {
        TransientFileSystem.Run(() => Directory.Move(gate.Pending, ArchivePath(journal.OperationId)));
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

    private void VerifyCopies(string directory, RestoreJournal journal)
    {
        for (int i = 0; i < journal.Steps.Length; i++) VerifyCopy(directory, journal.Steps[i], i);
    }

    private string? VerifyCopy(string directory, JournalStep step, int ordinal)
    {
        var target = Resolve(step);
        if (!step.Original.Exists) return null;
        string file = RestoreJournal.CopyPath(directory, ordinal);
        if (!RestoreGate.Exists(file) || Integrity.HashFile(file) != step.CopyHash)
            throw new IOException("Bezpečnostní kopie chybí nebo neprošla kontrolou integrity.");
        target.VerifyRecoveryCopy(file, step.Original);
        return file;
    }

    private static bool RequiresUndo(JournalStep step, IRestoreTarget target)
    {
        var live = target.ReadRevision();
        if (live == step.Original) return false;
        if (live == step.Target && step.State is StepState.ApplyIntent or StepState.Applied or StepState.RollbackIntent) return true;
        throw new IOException($"Nelze bezpečně určit stav úložiště {step.TargetId}.");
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
        journal.Write(gate.Pending);
    }

    private void At(RestorePoint point, int ordinal) => Checkpoint?.Invoke(point, ordinal);
}
