using System.Runtime.Versioning;
using System.Text.Json;
using RadimHub.Backup.V2;

namespace RadimHub.Backup;

internal static partial class BackupFiles
{
    /// <summary>
    /// A plain path on a fixed local volume. SET-R03: with <paramref name="removable"/> (only the target of a manual backup
    /// and the source of a restore import) also a local removable medium formatted NTFS; FAT/exFAT and network never.
    /// </summary>
    internal static bool SupportedDestination(string path, Func<string, DriveType>? drive = null, bool directory = false,
        bool removable = false, Func<string, string>? format = null)
    {
        try
        {
            if (string.IsNullOrWhiteSpace(path) || path.StartsWith('\\') || path.StartsWith('/') ||
                path.Contains('\0') || path.AsSpan(2 > path.Length ? 0 : 2).Contains(':')) return false;
            string full = Path.GetFullPath(path);
            if (!directory && !IsArtifactName(Path.GetFileName(full))) return false;
            string root = Path.GetPathRoot(full)!;
            if (root.Length != 3 || !char.IsAsciiLetter(root[0]) || root[1] != ':') return false;
            DriveType type = drive?.Invoke(root) ?? new DriveInfo(root).DriveType;
            return type == DriveType.Fixed || (removable && type == DriveType.Removable &&
                string.Equals(format?.Invoke(root) ?? new DriveInfo(root).DriveFormat, "NTFS", StringComparison.OrdinalIgnoreCase));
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

    private static void VerifyPhase(string directory, V2Receipt intent, string phase, string? recordedPhase = null)
    {
        string path = IntentPath(directory, intent.Operation, phase);
        using var file = OpenArtifact(path);
        _ = LocalBackupFile.Identify(file.SafeFileHandle, path);
        var expected = PhaseBytes(directory, intent, recordedPhase ?? phase);
        if (file.Length != expected.Length) throw new InvalidDataException("Invalid publication phase.");
        byte[] bytes = new byte[expected.Length];
        file.ReadExactly(bytes);
        if (!bytes.SequenceEqual(expected)) throw new InvalidDataException("Publication proof mismatch.");
    }

    // The publishing file is the renamed ready proof. It binds the intent to this directory,
    // even while the payload itself is temporarily unavailable.
    internal static V2Receipt PublishingIntent(string directory, Guid operation)
    {
        var intent = ReadReceipt(directory, operation, false);
        VerifyPhase(directory, intent, "publishing", "ready");
        if (intent.FileName != ManagedArtifact.NameOf(operation) || HasDecision(directory, operation) ||
            Exists(IntentPath(directory, operation, "ready")) || Exists(IntentPath(directory, operation, "archive")) ||
            (Exists(IntentPath(directory, operation, "complete")) &&
                ReadReceipt(directory, operation, true) != intent with { Completed = true }))
            throw new InvalidDataException("Inconsistent managed publication evidence.");
        return intent;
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

    private static byte[] StagedBytes(string directory, Guid operation, LocalBackupIdentity identity) =>
        AutomaticEvidence.Encode(new { version = 1, root = AutomaticBackups.DirectoryIdentity(directory), phase = "staged",
            operation, identity });

    private static void RecordStaged(string directory, Guid operation, LocalBackupIdentity identity) =>
        WriteRecord(directory, operation, "staged", StagedBytes(directory, operation, identity));

    // The staged record names exactly one staging object. Any difference, including a foreign root, is no proof.
    private static bool IsStaged(string directory, Guid operation, LocalBackupIdentity identity)
    {
        string path = IntentPath(directory, operation, "staged");
        using var file = OpenArtifact(path);
        _ = LocalBackupFile.Identify(file.SafeFileHandle, path);
        var expected = StagedBytes(directory, operation, identity);
        if (file.Length != expected.Length) return false;
        byte[] bytes = new byte[expected.Length];
        file.ReadExactly(bytes);
        return bytes.SequenceEqual(expected);
    }

    // R13-B: decide an interrupted capture from its own durable evidence only. NotPerformed means: no intent, no
    // ready/publishing/complete/decision record, no object at the final name, and no staging object left except one that
    // matches this operation's staged record (removed here by identity). With an intent, only the original FIX-C closure
    // (ready, nothing published) may close it. Everything else stays Uncertain and is never deleted.
    [SupportedOSPlatform("windows")]
    internal static async Task<V2PublicationResult> RecoverUnpublishedAsync(string directory, Guid operation, string finalName,
        BackupRegistry registry, CancellationToken token)
    {
        ArgumentOutOfRangeException.ThrowIfEqual(operation, Guid.Empty);
        RequireArtifactName(finalName);
        var uncertain = new V2PublicationResult(operation, V2PublicationState.Uncertain);
        try
        {
            bool intent;
            using (var root = new PrivateBackupDirectory(directory))
            {
                directory = root.Path;
                using var ownership = LocalBackupFile.OpenExclusiveLease(IntentPath(directory, operation, "lock"));
                intent = Exists(IntentPath(directory, operation, "intent"));
                if (!intent)
                {
                    if (Exists(IntentPath(directory, operation, "ready")) || Exists(IntentPath(directory, operation, "publishing")) ||
                        Exists(IntentPath(directory, operation, "complete")) || HasDecision(directory, operation) ||
                        Exists(Path.Combine(directory, finalName)))
                        return uncertain;
                    string staging = IntentPath(directory, operation, "archive");
                    if (!Exists(staging)) return new(operation, V2PublicationState.NotPerformed);
                    if (!Exists(IntentPath(directory, operation, "staged"))) return uncertain;
                    using var handle = LocalBackupFile.OpenForRename(staging, false);
                    var identity = LocalBackupFile.Identify(handle, staging);
                    if (!IsStaged(directory, operation, identity)) return uncertain;
                    token.ThrowIfCancellationRequested();
                    LocalBackupFile.DeleteOwned(handle, staging, identity);
                    handle.Dispose();
                    return Exists(staging) ? uncertain : new(operation, V2PublicationState.NotPerformed);
                }
            }
            var observed = await ReconcileV2Async(directory, operation, registry, token).ConfigureAwait(false);
            if (observed.State is V2PublicationState.Verified or V2PublicationState.Unused)
                return observed.Receipt?.FileName == finalName ? observed : uncertain;
            token.ThrowIfCancellationRequested();
            var closed = await CloseUnusedAsync(directory, operation, registry, token).ConfigureAwait(false);
            return closed.State == V2PublicationState.Unused && closed.Receipt?.FileName == finalName ? closed : uncertain;
        }
        catch (OperationCanceledException) when (token.IsCancellationRequested) { return new(operation, V2PublicationState.Cancelled); }
        catch (Exception ex) when (IsFileError(ex) || ex is InvalidDataException or JsonException) { return uncertain; }
    }

    /// <summary>
    /// SET-R04: removes the bookkeeping of one finished manual publication (staged, publishing, intent, complete and the
    /// lock of this operation) from the folder of its archive. The operation id of a manual backup is not kept anywhere
    /// else, so nothing reconciles it later; the archive alone is what the user restores. Only exact proof of this
    /// completed operation removes anything: both receipts equal the result, the publishing phase is valid, no decision,
    /// ready or staging record exists and the archive at the receipt's name is the published object. Every file is
    /// removed through its own handle by identity, the completion record last. Any doubt or error keeps the rest as it is
    /// and returns false; automatic (managed) publications never come here.
    /// </summary>
    [SupportedOSPlatform("windows")]
    internal static bool ForgetCompletedManualV2(string directory, V2Receipt complete)
    {
        try
        {
            if (!ValidReceipt(complete, complete.Operation, true)) return false;
            var intent = complete with { Completed = false };
            Guid operation = complete.Operation;
            string lease;
            // Manual only: the folder may be on a removable NTFS medium (SET-R03), with the same private-folder checks.
            using (var root = new PrivateBackupDirectory(directory, removable: true))
            {
                directory = root.Path;
                lease = IntentPath(directory, operation, "lock");
                using var ownership = LocalBackupFile.OpenExclusiveLease(lease);
                if (ReadReceipt(directory, operation, true) != complete || ReadReceipt(directory, operation, false) != intent ||
                    HasDecision(directory, operation) || Exists(IntentPath(directory, operation, "ready")) ||
                    Exists(IntentPath(directory, operation, "archive")))
                    return false;
                VerifyPhase(directory, intent, "publishing", "ready");
                string archive = Path.Combine(directory, complete.FileName);
                using (var file = OpenArtifact(archive))
                    if (LocalBackupFile.Identify(file.SafeFileHandle, archive) != complete.Identity || file.Length != complete.Length)
                        return false;
                foreach (string role in new[] { "staged", "publishing", "intent", "complete" })
                    DeleteRecord(IntentPath(directory, operation, role));
            }
            DeleteRecord(lease);
            return true;
        }
        catch (Exception error) when (IsFileError(error) || error is InvalidDataException or JsonException) { return false; }

        static void DeleteRecord(string path)
        {
            if (!Exists(path)) return;
            using var handle = LocalBackupFile.OpenForRename(path, false);
            LocalBackupFile.DeleteOwned(handle, path, LocalBackupFile.Identify(handle, path));
        }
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
