using System.Runtime.Versioning;
using System.Text.Json;
using RadimHub.Backup;

namespace RadimHub.Restore;

/// <summary>
/// Kinds of recovery artifacts (SPB-07D.4.3). <see cref="ActiveEvidence"/>: <c>pending</c> or <c>active</c> of an unfinished
/// operation. <see cref="Completed"/>: an archived committed or rolled back operation whose copies match its journal.
/// <see cref="Staging"/>: a preparation left by a terminated process; it never became evidence and active data did not
/// change. <see cref="Unclassified"/>: anything damaged, unverifiable or foreign. <see cref="Blocked"/>: <c>pending</c>
/// whose journal records a blocked state that needs manual resolution.
/// </summary>
public enum RecoveryArtifactKind { ActiveEvidence, Completed, Staging, Unclassified, Blocked, VerifiedV2Archive }

/// <summary>
/// What cleanup may do with an artifact. Nothing removes artifacts automatically (SPB-07D.4.3): <see cref="Retention"/>
/// marks what an approved retention limit may remove, <see cref="Review"/> what only an explicit user decision may remove.
/// </summary>
public enum RecoveryCleanup { Never, Review, Retention }

public sealed record RecoveryArtifact(string Name, RecoveryArtifactKind Kind);

/// <summary>Read-only inventory. Classification does not authorize removal.</summary>
[SupportedOSPlatform("windows")]
public static class RecoveryArtifacts
{
    /// <summary>Cleanup rule of a kind. Active, blocked and unverifiable artifacts are never removed by cleanup.</summary>
    public static RecoveryCleanup Cleanup(RecoveryArtifactKind kind) => kind switch
    {
        RecoveryArtifactKind.Completed => RecoveryCleanup.Retention,
        RecoveryArtifactKind.Staging => RecoveryCleanup.Review,
        _ => RecoveryCleanup.Never
    };

    public static IReadOnlyList<RecoveryArtifact> Inspect(RestoreGate gate)
    {
        using var lease = gate.EnterExclusive();
        bool pending = RestoreGate.Exists(gate.Pending) || RestoreGate.Exists(gate.Active);
        return Directory.EnumerateFileSystemEntries(gate.Root).Select(path =>
            new RecoveryArtifact(Path.GetFileName(path), Classify(path, pending))).ToArray();
    }

    private static RecoveryArtifactKind Classify(string path, bool pending)
    {
        string name = Path.GetFileName(path);
        if (name.Equals("pending", StringComparison.OrdinalIgnoreCase))
            return IsBlocked(path) ? RecoveryArtifactKind.Blocked : RecoveryArtifactKind.ActiveEvidence;
        if (name.Equals("active", StringComparison.OrdinalIgnoreCase))
            return RecoveryArtifactKind.ActiveEvidence;
        try
        {
            if (pending || !RestoreGate.Exists(path) || !Directory.Exists(path)) return RecoveryArtifactKind.Unclassified;
            if (name.StartsWith("staging-", StringComparison.Ordinal) && TryId(name[8..], out _))
                return RecoveryArtifactKind.Staging;
            if (!name.StartsWith("completed-", StringComparison.Ordinal) || !TryId(name[10..], out Guid id))
                return RecoveryArtifactKind.Unclassified;
            using var anchor = LocalBackupFile.HoldDirectory(path);
            using var stable = BackupContentReader.OpenStableFile(RestoreJournal.JournalPath(path));
            var journal = RestoreJournal.Read(path);
            if (journal.OperationId != id || journal.State is not (JournalState.Committed or JournalState.RolledBack))
                return RecoveryArtifactKind.Unclassified;
            var expected = new HashSet<string>(StringComparer.Ordinal)
            {
                RestoreJournal.JournalPath(path), RestoreJournal.JournalPath(path) + ".write.lock"
            };
            if (journal.Claim is { } claim)
            {
                using var pin = new PrivateBackupDirectory(path);
                RestoreCoordinator.VerifyDirectory(Path.GetDirectoryName(path)!, path, claim);
                using var writer = BackupContentReader.OpenStableFile(RestoreJournal.JournalPath(path) + ".write.lock");
                for (int i = 0; i < journal.Steps.Length; i++)
                {
                    var step = journal.Steps[i];
                    if (step.Swap is { } swap)
                    {
                        bool committed = journal.State == JournalState.Committed;
                        var revision = committed ? step.Original : step.Target;
                        if (!revision.Exists) continue;
                        string retained = committed ? DiskTransaction.Old(path, i) : DiskTransaction.New(path, i);
                        expected.Add(retained);
                        var found = swap.Collection ? CollectionSnapshot.Read(null, retained).Revision : DiskTransaction.Revision(retained);
                        if (found != revision) return RecoveryArtifactKind.Unclassified;
                    }
                    else if (step.Original.Exists)
                    {
                        string original = RestoreJournal.CopyPath(path, i);
                        expected.Add(original);
                        var copy = new VerifiedRecoveryCopy(original);
                        try
                        {
                            if (copy.Identity != step.CopyId || copy.Hash() != step.CopyHash) return RecoveryArtifactKind.Unclassified;
                        }
                        finally { copy.Close(); }
                    }
                }
                return expected.SetEquals(Directory.EnumerateFileSystemEntries(path).Take(expected.Count + 1))
                    ? RecoveryArtifactKind.VerifiedV2Archive : RecoveryArtifactKind.Unclassified;
            }
            for (int i = 0; i < journal.Steps.Length; i++)
            {
                var step = journal.Steps[i];
                if (!step.Original.Exists) continue;
                string copy = RestoreJournal.CopyPath(path, i);
                expected.Add(copy);
                if (!RestoreGate.Exists(copy) || Integrity.HashFile(copy) != step.CopyHash) return RecoveryArtifactKind.Unclassified;
            }
            if (Directory.EnumerateFileSystemEntries(path).Any(entry =>
                !expected.Contains(entry) || !RestoreGate.Exists(entry) || !File.Exists(entry)))
                return RecoveryArtifactKind.Unclassified;
            return RecoveryArtifactKind.Completed;
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException or InvalidDataException or JsonException)
        {
            return RecoveryArtifactKind.Unclassified;
        }
    }

    private static bool IsBlocked(string path)
    {
        try { return RestoreGate.Exists(path) && Directory.Exists(path) && RestoreJournal.Read(path).State == JournalState.Blocked; }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException or InvalidDataException or JsonException)
        {
            return false;
        }
    }

    private static bool TryId(string value, out Guid id) => Guid.TryParseExact(value, "N", out id) && id != Guid.Empty;
}
