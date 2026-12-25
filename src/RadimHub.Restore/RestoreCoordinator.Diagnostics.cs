using System.Text.Json;
using System.Text.Json.Serialization;
using RadimHub.Backup;

namespace RadimHub.Restore;

internal enum RecoveryAdvice { None, RetryAfterUnlock, ExpertReview }
internal enum ProofStatus { NotRequired, Verified, Unavailable, Mismatch }
internal sealed record RecoveryStepReport(int Index, StepState Recorded, SwapPhase? Intent, SwapPhase? Observed,
    ProofStatus Protection, string? VerifiedStamp, ProofStatus Physical);
internal sealed record RecoveryReport(Guid? Operation, JournalState? State, RecoveryAdvice Advice, string Reason,
    RecoveryStepReport[] Steps);

public sealed partial class RestoreCoordinator
{
    // Do not call Recover, acquire editor locks or write the marker from this diagnostic path.
    internal RecoveryReport Diagnose()
    {
        try
        {
            using var lease = gate.EnterExclusive();
            var evidence = ReadEvidence();
            if (evidence.Journal is not { } journal) return new(null, null, RecoveryAdvice.None, "Clean", []);
            if (!evidence.Pending) return new(journal.OperationId, journal.State, RecoveryAdvice.ExpertReview, "ArchivedMarker", []);
            var reports = new List<RecoveryStepReport>();
            bool inconsistent = journal.State == JournalState.Blocked, locked = false;
            for (int i = 0; i < journal.Steps.Length; i++)
            {
                var step = journal.Steps[i];
                var copy = step.Original.Exists ? ProofStatus.Unavailable : ProofStatus.NotRequired;
                var physical = ProofStatus.Unavailable;
                SwapPhase? observed = null;
                try
                {
                    if (step.Swap is { } swap)
                    {
                        var disk = (IDiskTransactionTarget)Resolve(step);
                        if (step.Original.Exists && RestoreGate.Exists(DiskTransaction.Old(gate.Pending, i)))
                        {
                            var path = DiskTransaction.Old(gate.Pending, i);
                            var found = swap.Collection ? CollectionSnapshot.Read(null, path).Revision : DiskTransaction.Revision(path);
                            copy = found == step.Original ? ProofStatus.Verified : ProofStatus.Mismatch;
                        }
                        observed = DiskTransaction.Inspect(disk, step, gate.Pending, i);
                        if (observed == SwapPhase.Ready && step.Original.Exists) copy = ProofStatus.NotRequired;
                    }
                    else
                    {
                        if (step.Original.Exists)
                        {
                            var file = new VerifiedRecoveryCopy(RestoreJournal.CopyPath(gate.Pending, i));
                            try
                            {
                                copy = (step.CopyId == null || file.Identity == step.CopyId) && file.Hash() == step.CopyHash
                                    ? ProofStatus.Verified : ProofStatus.Mismatch;
                            }
                            finally { file.Close(); }
                        }
                        var revision = Resolve(step).ReadRevision();
                        if (revision != step.Original && revision != step.Target)
                            throw new RestoreEvidenceMismatchException("Unrecognized revision.");
                    }
                    physical = ProofStatus.Verified;
                }
                catch (Exception ex) when (DiagnosticFailure(ex))
                {
                    if (Sharing(ex)) locked = true;
                    else { physical = ProofStatus.Mismatch; inconsistent = true; }
                }
                inconsistent |= copy == ProofStatus.Mismatch;
                reports.Add(new(i, step.State, step.Swap?.Phase, observed, copy,
                    copy == ProofStatus.Verified ? step.CopyHash ?? step.Original.Stamp : null, physical));
            }
            if (!evidence.Matches(ReadEvidence())) throw new RestoreEvidenceMismatchException("Changed evidence.");
            return new(journal.OperationId, journal.State, inconsistent ? RecoveryAdvice.ExpertReview : RecoveryAdvice.RetryAfterUnlock,
                inconsistent ? "EvidenceConflict" : locked ? "SharingViolation" : "VerifiedRecoveryRequired", [.. reports]);
        }
        catch (Exception ex) when (DiagnosticFailure(ex))
        {
            return new(null, null, Sharing(ex) ? RecoveryAdvice.RetryAfterUnlock : RecoveryAdvice.ExpertReview,
                Sharing(ex) ? "SharingViolation" : "UnverifiedJournalOrMarker", []);
        }
    }

    private static bool DiagnosticFailure(Exception ex) => ex is IOException or InvalidDataException or UnauthorizedAccessException
        or JsonException or InvalidOperationException or ArgumentException;

    // Export only verified fingerprints and status codes. Never copy untrusted names, paths or payloads.
    internal string ExportDiagnostic(string privateDirectory)
    {
        var report = Diagnose();
        if (report.Operation == null || report.Steps.Length == 0) throw new InvalidDataException("No verified journal.");
        using var root = new PrivateBackupDirectory(privateDirectory);
        foreach (var target in planner.RegisteredTargets)
        {
            string? targetPath = target switch
            {
                IDiskTransactionTarget disk => disk.LivePath,
                DocumentRestoreTarget document => document.FilePath,
                IReadOnlyPreviewCapacity { LivePath: { } livePath } => livePath,
                _ when Path.IsPathFullyQualified(target.StorageIdentity) => target.StorageIdentity,
                _ => null
            };
            if (targetPath is not null && Overlaps(root.Path, targetPath))
                throw new InvalidDataException("A restore target is not a diagnostic destination.");
        }
        if (Overlaps(root.Path, gate.Root)) throw new InvalidDataException("Recovery root is not an export destination.");
        string path = Path.Combine(root.Path, $"diagnostic-{Guid.NewGuid():N}.json");
        var bytes = JsonSerializer.SerializeToUtf8Bytes(report, new JsonSerializerOptions
            { Converters = { new JsonStringEnumConverter() } });
        using var output = LocalBackupFile.CreateOwned(path);
        output.Write(bytes);
        output.Flush(true);
        output.Position = 0;
        if (DiskTransaction.Hash(output, default, path: path) != Integrity.Hash(bytes).ToLowerInvariant())
            throw new IOException("Diagnostic write verification failed.");
        return path;
    }
}
