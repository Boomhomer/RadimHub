using System.Runtime.Versioning;
using System.Text.Json;

namespace RadimHub.Restore;

public enum RecoveryArtifactKind { ActiveEvidence, Completed, Staging, Unclassified }

public sealed record RecoveryArtifact(string Name, RecoveryArtifactKind Kind);

/// <summary>Read-only inventory. Classification does not authorize removal.</summary>
[SupportedOSPlatform("windows")]
public static class RecoveryArtifacts
{
    public static IReadOnlyList<RecoveryArtifact> Inspect(RestoreGate gate)
    {
        using var lease = gate.Acquire();
        bool pending = RestoreGate.Exists(gate.Pending) || RestoreGate.Exists(gate.Active);
        return Directory.EnumerateFileSystemEntries(gate.Root).Select(path =>
            new RecoveryArtifact(Path.GetFileName(path), Classify(path, pending))).ToArray();
    }

    private static RecoveryArtifactKind Classify(string path, bool pending)
    {
        string name = Path.GetFileName(path);
        if (name.Equals("pending", StringComparison.OrdinalIgnoreCase) || name.Equals("active", StringComparison.OrdinalIgnoreCase))
            return RecoveryArtifactKind.ActiveEvidence;
        try
        {
            if (pending || !RestoreGate.Exists(path) || !Directory.Exists(path)) return RecoveryArtifactKind.Unclassified;
            if (name.StartsWith("staging-", StringComparison.Ordinal) && TryId(name[8..], out _))
                return RecoveryArtifactKind.Staging;
            if (!name.StartsWith("completed-", StringComparison.Ordinal) || !TryId(name[10..], out Guid id))
                return RecoveryArtifactKind.Unclassified;
            var journal = RestoreJournal.Read(path);
            if (journal.OperationId != id || journal.State is not (JournalState.Committed or JournalState.RolledBack))
                return RecoveryArtifactKind.Unclassified;
            var expected = new HashSet<string>(StringComparer.Ordinal)
            {
                RestoreJournal.JournalPath(path), RestoreJournal.JournalPath(path) + ".write.lock"
            };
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

    private static bool TryId(string value, out Guid id) => Guid.TryParseExact(value, "N", out id) && id != Guid.Empty;
}
