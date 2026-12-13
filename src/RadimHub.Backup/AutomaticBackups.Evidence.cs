using System.Runtime.Versioning;
using System.Security.Cryptography;
using RadimHub.Backup.V2;
using RadimHub.Storage;
using static RadimHub.Backup.AutomaticEvidence;

namespace RadimHub.Backup;

internal enum ManagedPoint
{
    BeforeCopy, CopyFlushed, CopyVerified, MigrationIntent, BeforeReplace, Replaced, Confirmed,
    Reserved, Published, Recording, Recorded, BeforeRemoval, RemovalIntent, Removed, RemovalProved, RemovalCommitted,
    Copying, Mirrored,
    // R13-B: publication steps of a managed capture, surfaced for process-termination tests.
    PublicationStep, StagingCreated, StagingRecorded, PublicationReady, PublicationRenamed, BeforeMirrorDecision, MirrorDecided, BeforeQualification, QualificationSaved
}

// R13-F: another live process holds automatic.lock. The loser changes nothing and reports Busy, not Uncertain.
internal sealed class ManagedBusyException() : IOException("Automatic backup profile is busy.");

public sealed partial class AutomaticBackups
{
    private sealed record FileProof(LocalBackupIdentity Identity, int Length, string Digest);
    private sealed record MigrationIntent(int Version, Guid Profile, Guid Operation, LocalBackupIdentity Root,
        FileProof? Source, FileProof? Copy, FileProof Candidate);
    private sealed record MigrationCommit(Guid Operation, string IntentHash);
    private sealed record EvidenceFile(byte[] Bytes, FileProof Proof);
    internal Action<ManagedPoint>? Checkpoint { get; set; }
    internal Func<string, long>? Available { get; set; }

    internal string ManagedDirectory => _directory;
    private string StatePath => Path.Combine(_directory, "automatic-state.json");
    private string Part(string role) => Path.Combine(_directory, ".managed-" + role);
    private string Intent => Part("migration.intent");
    private string Confirmation => Part("migration.commit");
    private string Original => Part("pre-migration.json");
    private string Initial => Part("migration.next");

    private static bool Exists(string path)
    {
        try
        {
            Require((File.GetAttributes(path) & (FileAttributes.ReparsePoint | FileAttributes.Offline)) == 0);
            return true;
        }
        catch (FileNotFoundException) { return false; }
    }

    internal static LocalBackupIdentity DirectoryIdentity(string path)
    {
        using var handle = LocalBackupFile.HoldDirectory(path);
        return LocalBackupFile.Identify(handle, path, true);
    }

    private void Capacity(string path, long demand)
    {
        long free = new DriveInfo(Path.GetPathRoot(path)!).AvailableFreeSpace;
        if (Available != null) free = Math.Min(free, Available(path));
        if (demand < 0 || free < 2 * Budgets.GiB || free - 2 * Budgets.GiB < demand)
            throw new IOException("Insufficient managed backup capacity.");
    }

    private static EvidenceFile ReadEvidence(string path, int maximum = MaximumBytes)
    {
        using var file = BackupContentReader.OpenStableFile(path);
        Require(file.Length > 0 && file.Length <= maximum);
        var bytes = new byte[checked((int)file.Length)];
        file.ReadExactly(bytes);
        return new(bytes, new(LocalBackupFile.Identify(file.SafeFileHandle, path), bytes.Length, Hash(bytes)));
    }

    private static FileProof WriteNew(string path, Func<LocalBackupIdentity, byte[]> build)
    {
        using var file = LocalBackupFile.CreateOwned(path);
        var id = LocalBackupFile.Identify(file.SafeFileHandle, path);
        var bytes = build(id);
        Require(bytes.Length is > 0 and <= MaximumBytes);
        file.Write(bytes);
        file.Flush(true);
        file.Position = 0;
        Require(file.Length == bytes.Length && SHA256.HashData(file).AsSpan().SequenceEqual(SHA256.HashData(bytes)));
        return new(id, bytes.Length, Hash(bytes));
    }

    private FileStream LockIndex()
    {
        var handle = Acquire() ?? throw new ManagedBusyException();
        try
        {
            _ = LocalBackupFile.Identify(handle.SafeFileHandle, Path.Combine(_directory, "automatic.lock"));
            return handle;
        }
        catch { handle.Dispose(); throw; }
    }

    private FileStream LockDocument()
    {
        string path = StatePath + ".write.lock";
        RefuseReparsePoint(path);
        var writer = new DocumentFile(StatePath).AcquireWriter();
        try { _ = LocalBackupFile.Identify(writer.SafeFileHandle, path); return writer; }
        catch { writer.Dispose(); throw; }
    }

    // One authority. Temporary candidates never become readable profiles by enumeration.
    private void Replace(string path, FileProof candidate, FileProof? expected)
    {
        using var writer = LockDocument();
        TransientFileSystem.Run(() => File.Move(path, StatePath, expected != null), () =>
        {
            Capacity(_directory, MaximumBytes);
            Require(ReadEvidence(path).Proof == candidate &&
                (expected == null ? !Exists(StatePath) : ReadEvidence(StatePath).Proof == expected));
        });
        Require(ReadEvidence(StatePath).Proof == candidate);
    }

    private MigrationIntent ReadIntent(Guid profile)
    {
        var intent = Decode<MigrationIntent>(ReadEvidence(Intent, 4096).Bytes);
        Require(intent.Version == 1 && intent.Profile == profile && profile != Guid.Empty && intent.Operation != Guid.Empty &&
            intent.Root == DirectoryIdentity(_directory) && intent.Candidate.Identity.FileIndex != 0 &&
            intent.Candidate.Length is > 0 and <= MaximumBytes && BackupFiles.IsDigest(intent.Candidate.Digest) &&
            (intent.Source == null) == (intent.Copy == null));
        if (intent.Copy is { } copy)
            Require(copy == ReadEvidence(Original).Proof && copy.Identity != intent.Source!.Identity &&
                copy.Length == intent.Source.Length && copy.Digest == intent.Source.Digest);
        return intent;
    }

    [SupportedOSPlatform("windows")]
    internal ManagedIndex MigrateManaged(Guid profile, bool initialize = false)
    {
        using var root = new PrivateBackupDirectory(_directory);
        using var lease = LockIndex();
        using var gate = engine.EnterLocalBackup();
        Require(profile != Guid.Empty);
        if (Exists(Confirmation)) return LoadIndex(profile);
        if (!Exists(Intent))
        {
            Require(!Exists(Initial) && !Exists(Original));
            var source = Exists(StatePath) ? ReadEvidence(StatePath) : null;
            if (source == null)
                Require(initialize && !Directory.EnumerateFileSystemEntries(_directory)
                    .Any(p => Path.GetFileName(p) != "automatic.lock"));
            var state = FromLegacy(profile, Guid.NewGuid(), source?.Bytes);
            Capacity(_directory, 3L * MaximumBytes);
            Checkpoint?.Invoke(ManagedPoint.BeforeCopy);
            FileProof? copy = null;
            if (source != null)
            {
                copy = WriteNew(Original, _ => source.Bytes);
                Checkpoint?.Invoke(ManagedPoint.CopyFlushed);
                Require(ReadEvidence(Original).Proof == copy && source.Proof.Digest == copy.Digest);
            }
            Checkpoint?.Invoke(ManagedPoint.CopyVerified);
            var candidate = WriteNew(Initial, id => Pack(state with { Self = id }));
            var intent = new MigrationIntent(1, profile, state.Migration, state.Root, source?.Proof, copy, candidate);
            WriteNew(Intent, _ => Encode(intent));
            Require(ReadIntent(profile) == intent);
            Checkpoint?.Invoke(ManagedPoint.MigrationIntent);
        }
        var pending = ReadIntent(profile);
        var current = Exists(StatePath) ? ReadEvidence(StatePath) : null;
        if (current?.Proof != pending.Candidate)
        {
            Require(current?.Proof == pending.Source && ReadEvidence(Initial).Proof == pending.Candidate);
            var expected = FromLegacy(profile, pending.Operation, current?.Bytes) with { Self = pending.Candidate.Identity };
            Require(Hash(Pack(expected)) == pending.Candidate.Digest);
            Checkpoint?.Invoke(ManagedPoint.BeforeReplace);
            Require(ReadIntent(profile) == pending);
            Replace(Initial, pending.Candidate, pending.Source);
            Checkpoint?.Invoke(ManagedPoint.Replaced);
        }
        Require(!Exists(Initial) && ReadEvidence(StatePath).Proof == pending.Candidate);
        var restored = FromLegacy(profile, pending.Operation, pending.Copy == null ? null : ReadEvidence(Original).Bytes);
        Require(Hash(Pack(restored with { Self = pending.Candidate.Identity })) == pending.Candidate.Digest);
        WriteNew(Confirmation, _ => Encode(new MigrationCommit(pending.Operation, Hash(Encode(pending)))));
        Checkpoint?.Invoke(ManagedPoint.Confirmed);
        return LoadIndex(profile);
    }

    private ManagedIndex FromLegacy(Guid profile, Guid operation, byte[]? bytes)
    {
        if (bytes != null) Bounds(bytes);
        var manifest = bytes == null ? new Manifest(1, null, []) : DecodeManifest(bytes);
        var backups = manifest.Backups.Select(item => new ManagedArtifact(item.Id, 1, item.Size, item.Sha256,
            item.Identity, item.Pinned, null, null, null, null, [], [], null)).ToArray();
        var state = new ManagedIndex(2, profile, DirectoryIdentity(_directory), default, operation, 1,
            manifest.LastSuccessUtc, backups, [], null, null);
        Require(backups.All(b => b.Identity.FileIndex != 0 && b.Identity.Volume == state.Root.Volume) &&
            backups.Select(b => b.Identity).Distinct().Count() == backups.Length);
        return state;
    }

    private ManagedIndex LoadIndex(Guid profile)
    {
        var proof = ReadIntent(profile);
        var commit = Decode<MigrationCommit>(ReadEvidence(Confirmation, 4096).Bytes);
        Require(commit == new MigrationCommit(proof.Operation, Hash(Encode(proof))));
        var file = ReadEvidence(StatePath);
        var state = Unpack(file.Bytes);
        Require(state.Profile == profile && state.Root == proof.Root && state.Migration == proof.Operation &&
            state.Self == file.Proof.Identity && (state.Revision != 1 || file.Proof == proof.Candidate));
        return state;
    }

    private ManagedIndex Save(ManagedIndex previous, ManagedIndex next)
    {
        Require(previous.Profile == next.Profile && previous.Root == next.Root && previous.Migration == next.Migration &&
            previous.Revision == next.Revision);
        var current = LoadIndex(previous.Profile);
        Require(current.Revision == previous.Revision && current.Self == previous.Self);
        var old = new FileProof(current.Self, Pack(current).Length, Hash(Pack(current)));
        Capacity(_directory, 2L * MaximumBytes);
        string temporary = Part($"{Guid.NewGuid():N}.next");
        var proof = WriteNew(temporary, id => Pack(next with { Revision = checked(previous.Revision + 1), Self = id }));
        Replace(temporary, proof, old);
        return LoadIndex(previous.Profile);
    }

    [SupportedOSPlatform("windows")]
    internal ManagedIndex InspectManaged(Guid profile)
    {
        using var root = new PrivateBackupDirectory(_directory);
        return LoadIndex(profile);
    }

    [SupportedOSPlatform("windows")]
    internal ManagedIndex PinManaged(Guid profile, long revision, Guid id, bool pinned)
    {
        using var root = new PrivateBackupDirectory(_directory);
        using var lease = LockIndex();
        using var gate = engine.EnterLocalBackup();
        var state = LoadIndex(profile);
        Require(state.Revision == revision && state.Deleting == null && state.Capture == null);
        var item = state.Backups.Single(b => b.Id == id);
        return item.Pinned == pinned ? state : Save(state, Change(state, item with { Pinned = pinned }));
    }

    private static ManagedIndex Change(ManagedIndex state, ManagedArtifact item) =>
        state with { Backups = state.Backups.Select(b => b.Id == item.Id ? item : b).ToArray() };

    [SupportedOSPlatform("windows")]
    internal async Task<FileStream> OpenManagedAsync(Guid profile, Guid id, CancellationToken token = default)
    {
        using var root = new PrivateBackupDirectory(_directory);
        using var lease = LockIndex();
        var state = LoadIndex(profile);
        Require(state.Deleting?.Id != id);
        return await VerifiedLease(state.Backups.Single(b => b.Id == id), token).ConfigureAwait(false);
    }

    private async Task<FileStream> VerifiedLease(ManagedArtifact item, CancellationToken token)
    {
        string path = Path.Combine(_directory, item.Name);
        var file = BackupContentReader.OpenStableFile(path);
        try
        {
            await VerifyArtifact(file, path, item, token).ConfigureAwait(false);
            file.Position = 0;
            return file;
        }
        catch { file.Dispose(); throw; }
    }

    private async Task<VerifiedBackup> VerifyArtifact(FileStream file, string path, ManagedArtifact item, CancellationToken token)
    {
        Require(file.Length == item.Size && LocalBackupFile.Identify(file.SafeFileHandle, path) == item.Identity &&
            Convert.ToHexString(await SHA256.HashDataAsync(file, token).ConfigureAwait(false)).Equals(item.Sha256, StringComparison.OrdinalIgnoreCase));
        file.Position = 0;
        var archive = await new BackupContentReader(engine.Registry).ReadStableAsync(file, null, token).ConfigureAwait(false);
        Require(archive.BackupId == item.Id && archive.FormatVersion == item.Format);
        Require(archive.Kind == BackupKind.Scheduled && (item.CapturedUtc == null || item.CapturedUtc == archive.CreatedUtc));
        if (item.Format == 2) Require(Proofs(archive).SequenceEqual(item.Payloads) && archive.Warnings.SequenceEqual(item.Warnings));
        return archive;
    }

    private static PayloadProof[] Proofs(VerifiedBackup archive) =>
        archive.Components.Select(p => new PayloadProof(p.Id, p.PayloadVersion, p.Status)).ToArray();
}
