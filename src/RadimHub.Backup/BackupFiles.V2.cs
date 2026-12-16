using System.ComponentModel;
using System.Runtime.Versioning;
using System.Security.Cryptography;
using System.Text.Json;
using RadimHub.Backup.V2;

namespace RadimHub.Backup;

internal enum V2PublicationState { NotRequested, NotPerformed, Verified, Conflict, Failed, Cancelled, Uncertain, Unused }
internal enum V2PublicationPoint { Created, BeforeFlush, Flushed, BeforeVerify, Verified, BeforeIntent, Intent,
    BeforeRename, Renamed, BeforeConfirmation, Confirmed, Closing, Discarded, Closed, Staged }
internal sealed record V2Receipt(int Version, Guid Operation, Guid BackupId, string FileName,
    LocalBackupIdentity Identity, long Length, string Sha256, bool Completed);
internal sealed record V2PublicationResult(Guid Operation, V2PublicationState State, V2Receipt? Receipt = null,
    VerifiedBackup? Archive = null);
internal sealed record V2BackupResult(V2PublicationResult Local, V2PublicationResult External);

internal static partial class BackupFiles
{
    private const int ReceiptByteLimit = 4096;

    [SupportedOSPlatform("windows")]
    internal static async Task<V2PublicationResult> PublishV2Async(string targetPath, Guid operation, BackupRegistry registry,
        Func<Stream, CancellationToken, Task> write, CancellationToken token, Action<V2PublicationPoint>? fault = null,
        string? expectedArchiveHash = null, bool removable = false)
    {
        ArgumentOutOfRangeException.ThrowIfEqual(operation, Guid.Empty);
        string target = Path.GetFullPath(targetPath);
        string name = Path.GetFileName(target);
        RequireArtifactName(name);
        string directory = Path.GetDirectoryName(target)!;
        V2Receipt? prepared = null;
        bool preserveEvidence = false;
        bool renameAttempted = false;
        try
        {
            using var lease = new PrivateBackupDirectory(directory, removable);
            preserveEvidence = true;
            using var ownership = LocalBackupFile.OpenExclusiveLease(IntentPath(lease.Path, operation, "lock"));
            string staging = IntentPath(lease.Path, operation, "archive");
            if (Exists(IntentPath(lease.Path, operation, "intent")))
            {
                preserveEvidence = true;
                return await ReconcileCoreAsync(lease.Path, operation, registry, token, name).ConfigureAwait(false);
            }
            if (Exists(IntentPath(lease.Path, operation, "complete")) || Exists(staging) || HasDecision(lease.Path, operation))
                return new(operation, V2PublicationState.Uncertain);
            preserveEvidence = false;
            token.ThrowIfCancellationRequested();
            long capacity = new DriveInfo(Path.GetPathRoot(staging)!).AvailableFreeSpace - 2 * Budgets.GiB;
            if (capacity <= 0)
                return new(operation, V2PublicationState.Failed);

            await using var file = LocalBackupFile.CreateOwned(staging);
            var identity = LocalBackupFile.Identify(file.SafeFileHandle, staging);
            try
            {
                fault?.Invoke(V2PublicationPoint.Created);
                // R13-B: durable proof of which staging object this operation created, before any byte of the archive.
                RecordStaged(lease.Path, operation, identity);
                fault?.Invoke(V2PublicationPoint.Staged);
                using (var bounded = new BoundedArchive(file, Math.Min(capacity, Budgets.Internal.ArchiveBytes)))
                    await write(bounded, token).ConfigureAwait(false);
                fault?.Invoke(V2PublicationPoint.BeforeFlush);
                file.Flush(flushToDisk: true);
                fault?.Invoke(V2PublicationPoint.Flushed);
                fault?.Invoke(V2PublicationPoint.BeforeVerify);
                file.Position = 0;
                var verified = await new V2Reader(registry).VerifyAsync(file, null, token).ConfigureAwait(false);
                string sha = await ArchiveHashAsync(file, token).ConfigureAwait(false);
                if (expectedArchiveHash is not null && expectedArchiveHash != sha)
                    throw new BackupReadException(BackupReadIssue.Integrity, "External copy differs from the verified local archive.");
                fault?.Invoke(V2PublicationPoint.Verified);
                prepared = new(1, operation, verified.BackupId, name, identity, file.Length, sha, false);
                token.ThrowIfCancellationRequested();
                fault?.Invoke(V2PublicationPoint.BeforeIntent);
                token.ThrowIfCancellationRequested();
                preserveEvidence = true;
                Record(lease.Path, prepared);
                RecordPhase(lease.Path, prepared, "ready");
                fault?.Invoke(V2PublicationPoint.Intent);

                fault?.Invoke(V2PublicationPoint.BeforeRename);
                token.ThrowIfCancellationRequested();
                if (LocalBackupFile.Identify(file.SafeFileHandle, staging) != identity)
                    throw new IOException("Staged archive identity changed.");
                ConsumeReady(lease.Path, prepared);
                renameAttempted = true;
                LocalBackupFile.RenameNew(file.SafeFileHandle, target);
                fault?.Invoke(V2PublicationPoint.Renamed);
                await ValidateReceiptArtifactAsync(file, target, prepared, token).ConfigureAwait(false);
                fault?.Invoke(V2PublicationPoint.BeforeConfirmation);
                var complete = prepared with { Completed = true };
                Record(lease.Path, complete);
                fault?.Invoke(V2PublicationPoint.Confirmed);
                return new(operation, V2PublicationState.Verified, complete, verified);
            }
            finally
            {
                if (!preserveEvidence)
                {
                    try { LocalBackupFile.DeleteOwned(file.SafeFileHandle, staging, identity); }
                    catch (Exception error) when (IsFileError(error)) { preserveEvidence = true; }
                }
            }
        }
        catch (OperationCanceledException) when (token.IsCancellationRequested)
        {
            return new(operation, preserveEvidence ? V2PublicationState.Uncertain : V2PublicationState.Cancelled,
                preserveEvidence ? prepared : null);
        }
        catch (IOException error) when (renameAttempted && error.InnerException is Win32Exception { NativeErrorCode: 80 or 183 })
        {
            return new(operation, V2PublicationState.Conflict, prepared);
        }
        catch (Exception error) when (IsFileError(error) || error is InvalidDataException or JsonException)
        {
            return new(operation, preserveEvidence ? V2PublicationState.Uncertain : V2PublicationState.Failed,
                preserveEvidence ? prepared : null);
        }
    }

    [SupportedOSPlatform("windows")]
    internal static async Task<V2PublicationResult> ReconcileV2Async(string directory, Guid operation, BackupRegistry registry,
        CancellationToken token)
    {
        ArgumentOutOfRangeException.ThrowIfEqual(operation, Guid.Empty);
        try
        {
            token.ThrowIfCancellationRequested();
            using var lease = new PrivateBackupDirectory(directory);
            using var ownership = LocalBackupFile.OpenExclusiveLease(IntentPath(lease.Path, operation, "lock"));
            return await ReconcileCoreAsync(lease.Path, operation, registry, token).ConfigureAwait(false);
        }
        catch (OperationCanceledException) when (token.IsCancellationRequested)
        {
            return new(operation, V2PublicationState.Uncertain);
        }
        catch (Exception error) when (IsFileError(error) || error is InvalidDataException or JsonException)
        {
            return new(operation, V2PublicationState.Uncertain);
        }
    }

    [SupportedOSPlatform("windows")]
    internal static async Task<V2PublicationResult> CopyV2Async(string sourceDirectory, V2Receipt local, string externalPath,
        Guid externalOperation, BackupRegistry registry, CancellationToken token, Action<V2PublicationPoint>? fault = null,
        Action<long>? progress = null)
    {
        try
        {
            if (externalOperation == Guid.Empty || externalOperation == local.Operation || !SupportedDestination(externalPath) ||
                !local.Completed || !ValidReceipt(local, local.Operation, true))
                return new(externalOperation, V2PublicationState.Failed);
            using var lease = new PrivateBackupDirectory(sourceDirectory);
            if (ReadReceipt(lease.Path, local.Operation, true) != local ||
                ReadReceipt(lease.Path, local.Operation, false) != local with { Completed = false })
                return new(externalOperation, V2PublicationState.Failed);
            string sourcePath = Path.Combine(lease.Path, local.FileName);
            await using var source = OpenArtifact(sourcePath);
            await ValidateReceiptArtifactAsync(source, sourcePath, local, token).ConfigureAwait(false);
            source.Position = 0;
            return await PublishV2Async(externalPath, externalOperation, registry,
                (destination, ct) => CopyV2ContentAsync(source, destination, progress, ct),
                token, fault, local.Sha256).ConfigureAwait(false);
        }
        catch (OperationCanceledException) when (token.IsCancellationRequested)
        {
            return new(externalOperation, V2PublicationState.Cancelled);
        }
        catch (Exception error) when (IsFileError(error) || error is InvalidDataException or JsonException)
        {
            return new(externalOperation, V2PublicationState.Failed);
        }
    }

    /// <summary>
    /// SPB-V2-ACTIVATE-RELEASE: publishes a verified copy of an existing archive into a private local directory, so a restore
    /// never reads a file that can change in place. The source must be a plain .rhbackup on a fixed local volume (UNC,
    /// removable, network and unknown drives are refused before anything is read). Its SHA-256 is measured first; the copy is
    /// verified as V2 and must match it. A V1 document or a damaged archive fails and leaves no artifact.
    /// </summary>
    [SupportedOSPlatform("windows")]
    internal static async Task<V2PublicationResult> ImportV2Async(string sourcePath, string targetPath, Guid operation,
        BackupRegistry registry, CancellationToken token, bool removableSource = false)
    {
        try
        {
            // SET-R03: the restore import may read from a removable NTFS medium; the private copy is always on the data volume.
            if (operation == Guid.Empty || !SupportedDestination(sourcePath, removable: removableSource))
                return new(operation, V2PublicationState.Failed);
            await using var source = OpenArtifact(Path.GetFullPath(sourcePath));
            if (source.Length <= 0 || source.Length > Budgets.Internal.ArchiveBytes) return new(operation, V2PublicationState.Failed);
            string sha = await ArchiveHashAsync(source, token).ConfigureAwait(false);
            source.Position = 0;
            return await PublishV2Async(targetPath, operation, registry,
                (destination, ct) => CopyV2ContentAsync(source, destination, null, ct), token, null, sha).ConfigureAwait(false);
        }
        catch (OperationCanceledException) when (token.IsCancellationRequested) { return new(operation, V2PublicationState.Cancelled); }
        catch (Exception error) when (IsFileError(error)) { return new(operation, V2PublicationState.Failed); }
    }

    private static async Task CopyV2ContentAsync(Stream source, Stream destination, Action<long>? progress, CancellationToken token)
    {
        byte[] buffer = new byte[V2Reader.BufferSize];
        int read;
        while ((read = await source.ReadAsync(buffer, token).ConfigureAwait(false)) != 0)
        {
            await destination.WriteAsync(buffer.AsMemory(0, read), token).ConfigureAwait(false);
            progress?.Invoke(read);
        }
    }

    private static async Task<V2PublicationResult> ReconcileCoreAsync(string directory, Guid operation, BackupRegistry registry,
        CancellationToken token, string? expectedName = null, bool recordCompletion = true)
    {
        var prepared = ReadReceipt(directory, operation, false);
        if (expectedName is not null && !string.Equals(expectedName, prepared.FileName, StringComparison.Ordinal))
            return new(operation, V2PublicationState.Conflict);
        string path = Path.Combine(directory, prepared.FileName);
        if (HasDecision(directory, operation))
            return new(operation, IsClosed(directory, prepared) ? V2PublicationState.Unused : V2PublicationState.Uncertain, prepared);
        try
        {
            var completed = prepared with { Completed = true };
            string completion = IntentPath(directory, operation, "complete");
            bool alreadyComplete = Exists(completion);
            if (alreadyComplete && ReadReceipt(directory, operation, true) != completed)
                return new(operation, V2PublicationState.Uncertain, prepared);
            // Reconciliation is observational: it never publishes an unacknowledged staging archive.
            await using var file = OpenArtifact(path);
            await ValidateReceiptArtifactAsync(file, path, prepared, token).ConfigureAwait(false);
            var archive = await new V2Reader(registry).VerifyAsync(file, null, token).ConfigureAwait(false);
            if (archive.BackupId != prepared.BackupId)
                return new(operation, V2PublicationState.Uncertain, prepared);
            if (!alreadyComplete && recordCompletion)
                Record(directory, completed);
            return new(operation, V2PublicationState.Verified, completed, archive);
        }
        catch (Exception error) when (IsFileError(error) || error is InvalidDataException or JsonException)
        {
            return new(operation, V2PublicationState.Uncertain, prepared);
        }
    }

    private static void Record(string directory, V2Receipt receipt)
    {
        string phase = receipt.Completed ? "complete" : "intent";
        WriteRecord(directory, receipt.Operation, phase, JsonSerializer.SerializeToUtf8Bytes(receipt, Manifest.Json));
    }

    private static void WriteRecord(string directory, Guid operation, string phase, byte[] bytes)
    {
        string destination = IntentPath(directory, operation, phase);
        string staging = IntentPath(directory, Guid.NewGuid(), "receipt");
        using var file = LocalBackupFile.CreateOwned(staging);
        LocalBackupIdentity id = LocalBackupFile.Identify(file.SafeFileHandle, staging);
        try
        {
            if (bytes.Length > ReceiptByteLimit)
                throw new IOException("V2 receipt exceeds its byte budget.");
            file.Write(bytes);
            file.Flush(flushToDisk: true);
            LocalBackupFile.RenameNew(file.SafeFileHandle, destination);
            if (LocalBackupFile.Identify(file.SafeFileHandle, destination) != id)
                throw new IOException("Receipt identity changed.");
        }
        catch
        {
            try { LocalBackupFile.DeleteOwned(file.SafeFileHandle, staging, id); }
            catch (Exception error) when (IsFileError(error)) { }
            throw;
        }
    }

    internal static V2Receipt ReadReceipt(string directory, Guid operation, bool complete)
    {
        string path = IntentPath(directory, operation, complete ? "complete" : "intent");
        using var file = OpenArtifact(path);
        _ = LocalBackupFile.Identify(file.SafeFileHandle, path);
        if (file.Length is < 1 or > ReceiptByteLimit)
            throw new InvalidDataException("Invalid V2 receipt length.");
        byte[] bytes = new byte[(int)file.Length];
        file.ReadExactly(bytes);
        V2Receipt? receipt;
        try { receipt = JsonSerializer.Deserialize<V2Receipt>(bytes, Manifest.Json); }
        catch (JsonException)
        {
            throw new InvalidDataException("Invalid V2 publication receipt.");
        }
        if (!ValidReceipt(receipt, operation, complete))
            throw new InvalidDataException("Invalid V2 publication receipt.");
        return receipt!;
    }

    private static bool ValidReceipt(V2Receipt? receipt, Guid operation, bool complete) =>
        receipt is { Version: 1, BackupId: var backup } && backup != Guid.Empty && operation != Guid.Empty
        && receipt.Operation == operation && receipt.Completed == complete && receipt.Identity.FileIndex != 0
        && receipt.Length is > 0 && receipt.Length <= Budgets.Internal.ArchiveBytes
        && receipt.Sha256 is { Length: 64 } && receipt.Sha256.All(char.IsAsciiHexDigitLower) && IsArtifactName(receipt.FileName);

    private static Task<string> ArchiveHashAsync(FileStream file, CancellationToken token)
    {
        file.Position = 0;
        return HashAsync(file, token);

        static async Task<string> HashAsync(FileStream source, CancellationToken cancellationToken) =>
            Convert.ToHexStringLower(await SHA256.HashDataAsync(source, cancellationToken).ConfigureAwait(false));
    }

    private static async Task ValidateReceiptArtifactAsync(FileStream file, string path, V2Receipt receipt, CancellationToken token)
    {
        if (LocalBackupFile.Identify(file.SafeFileHandle, path) != receipt.Identity || file.Length != receipt.Length ||
            await ArchiveHashAsync(file, token).ConfigureAwait(false) != receipt.Sha256)
            throw new InvalidDataException("V2 artifact differs from its verified receipt.");
    }

    private static FileStream OpenArtifact(string path) => new(path, FileMode.Open, FileAccess.Read, FileShare.Read, 1, FileOptions.Asynchronous);

    private static bool Exists(string path)
    {
        try { _ = File.GetAttributes(path); return true; }
        catch (Exception error) when (error is FileNotFoundException or DirectoryNotFoundException) { return false; }
    }

    private static string IntentPath(string directory, Guid operation, string role) =>
        Path.Combine(directory, $".radimhub-v2-{operation:N}.{role}");

    private static void RequireArtifactName(string name)
    {
        if (!IsArtifactName(name))
            throw new ArgumentException("Expected a simple .rhbackup filename.", nameof(name));
    }

    private static bool IsArtifactName(string? name) => name is { Length: > 9 and <= 128 }
        && name.EndsWith(".rhbackup", StringComparison.OrdinalIgnoreCase) && BinaryBackupSnapshot.IsPlainName(name);
}
