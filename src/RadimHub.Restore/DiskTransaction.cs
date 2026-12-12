using System.Runtime.Versioning;
using System.Security.Cryptography;
using System.Text.Json;
using Microsoft.Win32.SafeHandles;
using RadimHub.Backup;

namespace RadimHub.Restore;

// Only registered domains can choose a destination. An archive name is never a path.
internal interface IDiskTransactionTarget : IDiskPreviewTarget
{
    string LivePath { get; }
    void ValidateSelection(DiskPreviewStep step, RestoreMode mode);
}

[SupportedOSPlatform("windows")]
internal static class DiskTransaction
{
    internal static readonly AsyncLocal<Action<string, long>?> OnPass = new();
    internal static LocalBackupIdentity DirectoryId(string path)
    {
        using var handle = LocalBackupFile.HoldDirectory(path);
        return LocalBackupFile.Identify(handle, path, true);
    }

    internal static string Hash(Stream input, CancellationToken token, Stream? output = null, string? path = null)
    {
        OnPass.Value?.Invoke(path ?? ((FileStream)input).Name, input.Length);
        using var hash = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
        byte[] buffer = new byte[128 * 1024];
        while (true)
        {
            token.ThrowIfCancellationRequested();
            int count = input.Read(buffer);
            if (count == 0) break;
            hash.AppendData(buffer, 0, count);
            output?.Write(buffer, 0, count);
        }
        return Convert.ToHexStringLower(hash.GetHashAndReset());
    }

    internal static string Parent(IDiskTransactionTarget target) => Path.GetDirectoryName(target.LivePath)!;
    internal static string New(string root, int index) => Path.Combine(root, $"candidate-{index:D3}");
    internal static string Old(string root, int index) => Path.Combine(root, $"protected-{index:D3}");

    internal static RestoreRevision Revision(string path, CancellationToken token = default)
    {
        if (!RestoreGate.Exists(path)) return RestoreRevision.Missing;
        using var file = BackupContentReader.OpenStableFile(path);
        return Fingerprint(LocalBackupFile.Identify(file.SafeFileHandle, path), file.Length, Hash(file, token));
    }

    private static RestoreRevision Fingerprint(LocalBackupIdentity identity, long bytes, string digest) =>
        new(true, Integrity.Hash(JsonSerializer.SerializeToUtf8Bytes(new { identity, bytes, digest })));

    internal static LocalBackupIdentity Copy(DiskRestoreCandidate file, string path, CancellationToken token, ClaimStaging owned)
    {
        using var input = BackupContentReader.OpenStableFile(file.OwnedPath);
        var seal = file.Seal;
        if (LocalBackupFile.Identify(input.SafeFileHandle, file.OwnedPath) != seal.Identity || input.Length != seal.Length)
            throw new RestorePlanChangedException();
        using var output = owned.Create(path);
        if (Hash(input, token, output) != seal.Sha256 || output.Length != seal.Length)
            throw new RestorePlanChangedException();
        output.Flush(true);
        output.Position = 0;
        if (Hash(output, token, path: path) != seal.Sha256) throw new InvalidDataException("Candidate write verification failed.");
        return LocalBackupFile.Identify(output.SafeFileHandle, path);
    }

    internal static JournalStep Prepare(IDiskTransactionTarget target, DiskPreviewStep step, string root, int index,
        V2RestorePreview preview, CancellationToken token, ClaimStaging owned)
    {
        target.ValidateSelection(step, preview.LegacyProjection.Mode);
        var seals = step.Candidates.Select(c => c.Seal).ToArray();
        if (seals.Any(s => s.Operation != preview.Operation || s.Plan != preview.PlanId ||
            !s.Component.Equals(target.ComponentId, StringComparison.OrdinalIgnoreCase) ||
            s.Target != target.TargetId || s.SourceSha256 != preview.Source.Sha256))
            throw new RestorePlanChangedException();
        string path = New(root, index);
        var parent = DirectoryId(Parent(target));
        if (step.Parent != parent) throw new RestorePlanChangedException();
        if (target is ICollectionTransactionTarget collection)
        {
            var snapshot = CollectionSnapshot.Materialize(collection, step, preview.LegacyProjection.Mode, path, token, owned);
            return new(target.TargetId, target.StorageIdentity, step.Original, snapshot.Revision, null)
            {
                Swap = new(parent, true, snapshot.Bytes, Integrity.Hash(JsonSerializer.SerializeToUtf8Bytes(seals)), SwapPhase.Ready)
            };
        }
        if (seals.Length != 1) throw new InvalidDataException("Expected one file.");
        var created = Copy(step.Candidates.Single(), path, token, owned);
        var expected = Fingerprint(created, seals[0].Length, seals[0].Sha256);
        return new(target.TargetId, target.StorageIdentity, step.Original, expected, null)
        {
            Swap = new(parent, false, seals.Sum(s => s.Length), Integrity.Hash(JsonSerializer.SerializeToUtf8Bytes(seals)), SwapPhase.Ready)
        };
    }

    // Intent writes bracket each non-overwriting rename. Recovery accepts only an adjacent physical state.
    internal static RestoreRevision Authoritative(IDiskTransactionTarget target, CancellationToken token) =>
        target is ICollectionTransactionTarget collection ? CollectionSnapshot.Read(collection, target.LivePath, token).Revision
            : Revision(target.LivePath, token);

    internal static SwapPhase Inspect(IDiskTransactionTarget target, JournalStep step, string root, int index,
        CancellationToken token = default)
    {
        var proof = step.Swap!;
        if (proof.Collection != (target is ICollectionTransactionTarget) || DirectoryId(Parent(target)) != proof.Parent)
            throw new RestoreEvidenceMismatchException("Unregistered disk layout or changed parent.");
        RestoreRevision Read(string path) => target is ICollectionTransactionTarget domain
            ? CollectionSnapshot.Read(domain, path, token).Revision : Revision(path, token);
        var live = Read(target.LivePath);
        var next = Read(New(root, index));
        var old = Read(Old(root, index));
        bool ready = live == step.Original && next == step.Target && !old.Exists;
        bool protectedOnly = !live.Exists && next == step.Target && old == step.Original;
        bool published = live == step.Target && !next.Exists && old == step.Original;
        bool allowed = proof.Phase switch
        {
            SwapPhase.Ready or SwapPhase.Returned => ready,
            SwapPhase.ProtectIntent or SwapPhase.ReturnIntent => ready || protectedOnly,
            SwapPhase.Protected or SwapPhase.Withdrawn => protectedOnly,
            SwapPhase.PublishIntent or SwapPhase.WithdrawIntent => protectedOnly || published,
            SwapPhase.Published => published,
            _ => false
        };
        if (!allowed) throw new RestoreEvidenceMismatchException("Disk evidence does not match the durable intent.");
        return published ? SwapPhase.Published : ready ? SwapPhase.Ready : SwapPhase.Protected;
    }

    internal static void Move(IDiskTransactionTarget target, string from, string to, RestoreRevision expected, CancellationToken token)
    {
        if (target is ICollectionTransactionTarget domain)
        {
            using var directory = LocalBackupFile.OpenForRename(from, true);
            var identity = LocalBackupFile.Identify(directory, from, true);
            var snapshot = CollectionSnapshot.Read(domain, from, token, directory);
            if (snapshot.Revision != expected)
                throw new RestoreEvidenceMismatchException("Directory changed before rename.");
            token.ThrowIfCancellationRequested();
            try { LocalBackupFile.RenameNew(directory, to); }
            catch (IOException error) when (error.InnerException is System.ComponentModel.Win32Exception { NativeErrorCode: 5 })
            {
                // NTFS can mask a member sharing violation as access denied on its directory.
                // A no-follow, non-mutating open must independently prove the sharing conflict.
                foreach (var member in snapshot.Members)
                {
                    string path = Path.Combine(from, member.Name);
                    using var probe = LocalBackupFile.OpenForRename(path, false);
                    if (LocalBackupFile.Identify(probe, path) != member.Identity)
                        throw new RestoreEvidenceMismatchException("Changed collection member.");
                }
                throw;
            }
            if (LocalBackupFile.Identify(directory, to, true) != identity)
                throw new RestoreEvidenceMismatchException("Unexpected directory rename result.");
            return;
        }
        using var handle = LocalBackupFile.OpenForRename(from, false);
        var id = LocalBackupFile.Identify(handle, from);
        using var stream = new FileStream(handle, FileAccess.Read);
        if (Fingerprint(id, stream.Length, Hash(stream, token, path: from)) != expected)
            throw new RestoreEvidenceMismatchException("Object changed before rename.");
        token.ThrowIfCancellationRequested();
        LocalBackupFile.RenameNew(handle, to);
        if (LocalBackupFile.Identify(handle, to) != id) throw new RestoreEvidenceMismatchException("Unexpected rename result.");
    }
}
