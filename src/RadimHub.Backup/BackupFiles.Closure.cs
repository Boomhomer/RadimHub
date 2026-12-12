using System.Runtime.Versioning;
using System.Text.Json;
using RadimHub.Backup.V2;

namespace RadimHub.Backup;

internal static partial class BackupFiles
{
    internal static bool SupportedDestination(string path, Func<string, DriveType>? drive = null, bool directory = false)
    {
        try
        {
            if (string.IsNullOrWhiteSpace(path) || path.StartsWith('\\') || path.StartsWith('/') ||
                path.Contains('\0') || path.AsSpan(2 > path.Length ? 0 : 2).Contains(':')) return false;
            string full = Path.GetFullPath(path);
            if (!directory && !IsArtifactName(Path.GetFileName(full))) return false;
            string root = Path.GetPathRoot(full)!;
            return root.Length == 3 && char.IsAsciiLetter(root[0]) && root[1] == ':' &&
                (drive?.Invoke(root) ?? new DriveInfo(root).DriveType) == DriveType.Fixed;
        }
        catch (Exception ex) when (IsFileError(ex) || ex is ArgumentException or NotSupportedException) { return false; }
    }

    private static bool HasDecision(string directory, Guid id) =>
        Exists(IntentPath(directory, id, "closing")) || Exists(IntentPath(directory, id, "closed"));

    private static byte[] PhaseBytes(string directory, V2Receipt intent, string phase) =>
        AutomaticEvidence.Encode(new { version = 1, root = AutomaticBackups.DirectoryIdentity(directory), phase, intent });

    private static void RecordPhase(string directory, V2Receipt intent, string phase)
    {
        WriteRecord(directory, intent.Operation, phase, PhaseBytes(directory, intent, phase));
        VerifyPhase(directory, intent, phase);
    }

    private static void VerifyPhase(string directory, V2Receipt intent, string phase)
    {
        string path = IntentPath(directory, intent.Operation, phase);
        using var file = OpenArtifact(path);
        _ = LocalBackupFile.Identify(file.SafeFileHandle, path);
        var expected = PhaseBytes(directory, intent, phase);
        if (file.Length != expected.Length) throw new InvalidDataException("Invalid publication phase.");
        byte[] bytes = new byte[expected.Length];
        file.ReadExactly(bytes);
        if (!bytes.SequenceEqual(expected)) throw new InvalidDataException("Publication proof mismatch.");
    }

    // Consume this positive pre-rename proof before even attempting to publish the archive.
    private static void ConsumeReady(string directory, V2Receipt intent)
    {
        VerifyPhase(directory, intent, "ready");
        using var handle = LocalBackupFile.OpenForRename(IntentPath(directory, intent.Operation, "ready"), false);
        LocalBackupFile.RenameNew(handle, IntentPath(directory, intent.Operation, "publishing"));
    }

    private static bool CanClose(string directory, V2Receipt intent)
    {
        VerifyPhase(directory, intent, "ready");
        return !Exists(IntentPath(directory, intent.Operation, "publishing")) &&
            !Exists(IntentPath(directory, intent.Operation, "complete")) && !Exists(Path.Combine(directory, intent.FileName));
    }

    private static bool IsClosed(string directory, V2Receipt intent)
    {
        if (!CanClose(directory, intent) || Exists(IntentPath(directory, intent.Operation, "archive"))) return false;
        VerifyPhase(directory, intent, "closing");
        VerifyPhase(directory, intent, "closed");
        return true;
    }

    [SupportedOSPlatform("windows")]
    internal static async Task<V2PublicationResult> CloseUnusedAsync(string directory, Guid operation,
        BackupRegistry registry, CancellationToken token, Action<V2PublicationPoint>? fault = null)
    {
        try
        {
            using var root = new PrivateBackupDirectory(directory);
            directory = root.Path;
            using var ownership = LocalBackupFile.OpenExclusiveLease(IntentPath(directory, operation, "lock"));
            var intent = ReadReceipt(directory, operation, false);
            var uncertain = new V2PublicationResult(operation, V2PublicationState.Uncertain, intent);
            var unused = new V2PublicationResult(operation, V2PublicationState.Unused, intent);
            if (Exists(IntentPath(directory, operation, "closed"))) return IsClosed(directory, intent) ? unused : uncertain;
            if (!CanClose(directory, intent)) return uncertain;
            string path = IntentPath(directory, operation, "archive");
            bool decided = Exists(IntentPath(directory, operation, "closing"));
            if (decided) VerifyPhase(directory, intent, "closing");
            if (Exists(path))
            {
                using var handle = LocalBackupFile.OpenForRename(path, false);
                using var file = new FileStream(handle, FileAccess.Read);
                await ValidateReceiptArtifactAsync(file, path, intent, token).ConfigureAwait(false);
                var archive = await new V2Reader(registry).VerifyAsync(file, null, token).ConfigureAwait(false);
                if (archive.BackupId != intent.BackupId) return uncertain;
                if (!decided) RecordPhase(directory, intent, "closing");
                fault?.Invoke(V2PublicationPoint.Closing);
                token.ThrowIfCancellationRequested();
                VerifyPhase(directory, intent, "closing");
                if (!CanClose(directory, intent) || ReadReceipt(directory, operation, false) != intent) return uncertain;
                LocalBackupFile.DeleteOwned(handle, path, intent.Identity);
            }
            else if (!decided) return uncertain;
            fault?.Invoke(V2PublicationPoint.Discarded);
            if (Exists(path) || !CanClose(directory, intent)) return uncertain;
            RecordPhase(directory, intent, "closed");
            fault?.Invoke(V2PublicationPoint.Closed);
            return IsClosed(directory, intent) ? unused : uncertain;
        }
        catch (Exception ex) when (IsFileError(ex) || ex is InvalidDataException or JsonException ||
            ex is OperationCanceledException && token.IsCancellationRequested)
        {
            return new(operation, V2PublicationState.Uncertain);
        }
    }
}
