using System.Text;
using System.Text.Json;
using RadimHub.Backup;
using RadimHub.Restore;

namespace RadimHub.Modules.Memoir.Data;

/// <summary>
/// The images of the notes as their own component of Backup V2 with one binary file (MEM-RC). They are apart from the notes,
/// so older backups stay restorable, the notes can be merged and configuration backups carry the texts. The backup reads a
/// consistent SQLite snapshot in a private folder, never the open database, and after the notes: a content without a note is
/// harmless. A restore replaces the folder of the database as a whole and belongs to a restore of the notes.
/// </summary>
public static class MemoirMediaTransfer
{
    public const string ComponentId = "MemoirMedia";
    private const string Target = "memoir.media", LogicalId = "media", SnapshotPrefix = "snapshot-";
    private sealed record Payload(string Storage);
    private static readonly Payload Format = new("sqlite");

    public static BackupAdapter Backup(string moduleDirectory) =>
        BackupAdapter.Create(ComponentId, 1, _ => ValueTask.FromResult(Format), payload =>
        {
            if (payload != Format) throw new InvalidDataException("Neznámé úložiště obrázků Memoiru.");
        }).WithFiles(token => ValueTask.FromResult(Capture(moduleDirectory, token)));

    public static IRestoreTarget Restore(string moduleDirectory) => new MediaTarget(new MemoirMediaStore(moduleDirectory).FilePath);

    /// <summary>Creates the private parent that the restore needs. The caller holds the writer gate of the host.</summary>
    public static void EnsureRestoreParent(string moduleDirectory)
    {
        Directory.CreateDirectory(moduleDirectory);
        RestoreGate.EnsurePrivateRoot(MemoirMediaStore.ParentOf(moduleDirectory));
    }

    /// <summary>Why the images cannot be backed up now, as a text for the user; null when they can.</summary>
    public static string? Refusal(string moduleDirectory)
    {
        try { Capture(moduleDirectory, default).Dispose(); return null; }
        catch (InvalidDataException error) { return "Obrázky Memoiru nelze zálohovat: " + error.Message; }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException) { return "Obrázky Memoiru teď nelze přečíst."; }
    }

    private static BinaryBackupSnapshot Capture(string moduleDirectory, CancellationToken token)
    {
        token.ThrowIfCancellationRequested();
        EnsureRestoreParent(moduleDirectory);
        string parent = MemoirMediaStore.ParentOf(moduleDirectory);
        RemoveAbandoned(parent);
        var lease = new SnapshotLease(Path.Combine(parent, SnapshotPrefix + Guid.NewGuid().ToString("N")));
        try
        {
            RestoreGate.EnsurePrivateRoot(lease.Folder);
            string path = Path.Combine(lease.Folder, MemoirMediaStore.FileName);
            new MemoirMediaStore(moduleDirectory).CopyTo(path);
            token.ThrowIfCancellationRequested();
            FileStream input = lease.Input = BackupContentReader.OpenStableFile(path);
            CollectionSnapshot.RequireMainStream(path);
            var file = new BinaryBackupFile(LogicalId, MemoirMediaStore.FileName, input.Length, LocalBackupFile.Identify(input.SafeFileHandle, path),
                DiskTransaction.Hash(input, token), Deflate: false); // the contents are compressed already
            return BinaryBackupSnapshot.Create(lease.Folder, JsonSerializer.SerializeToElement(new { storage = Format.Storage }), [file], [],
                lease, () => lease.Input is not null);
        }
        catch { lease.Dispose(); throw; }
    }

    /// <summary>A crash during a backup leaves its snapshot behind; a day later no backup can still be reading it.</summary>
    private static void RemoveAbandoned(string parent)
    {
        foreach (DirectoryInfo folder in new DirectoryInfo(parent).EnumerateDirectories(SnapshotPrefix + "*"))
            if (folder.LastWriteTimeUtc < DateTime.UtcNow.AddDays(-1) && !folder.Attributes.HasFlag(FileAttributes.ReparsePoint)) Remove(folder.FullName);
    }

    private static void Remove(string folder)
    {
        // Only the files a snapshot can hold, so nothing else is ever deleted with it.
        try
        {
            foreach (string suffix in new[] { "", "-journal" }) File.Delete(Path.Combine(folder, MemoirMediaStore.FileName + suffix));
            Directory.Delete(folder);
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException) { }
    }

    private sealed class SnapshotLease(string folder) : IDisposable
    {
        public string Folder => folder;
        public FileStream? Input { get; set; }

        public void Dispose()
        {
            Input?.Dispose();
            Input = null;
            if (Directory.Exists(folder)) Remove(folder);
        }
    }

    /// <summary>Replace only, all or nothing, through the journal and the recovery copy of the host.</summary>
    private sealed class MediaTarget(string database) : ICollectionTransactionTarget
    {
        private const string Journal = MemoirMediaStore.FileName + "-journal";
        public string ComponentId => MemoirMediaTransfer.ComponentId;
        public string TargetId => Target;
        public string LivePath { get; } = Path.GetDirectoryName(database)!;
        public string StorageIdentity => Integrity.Hash(Encoding.UTF8.GetBytes(LivePath.ToUpperInvariant()));
        public IReadOnlyList<string> PreviewDependencies => [];
        public string MemberName(string logicalId) => logicalId == LogicalId ? MemoirMediaStore.FileName : throw Unsupported();
        public RestoreRevision ReadRevision() => CollectionSnapshot.Read(this, LivePath).Revision;

        /// <summary>A journal of a write interrupted by a crash belongs to the replaced data, so it must not stop their repair.</summary>
        public void ValidateMembers(IReadOnlyCollection<string> members)
        {
            if (members.Any(name => name is not (MemoirMediaStore.FileName or Journal))) throw Unsupported();
        }

        public void ValidateSelection(DiskPreviewStep step, RestoreMode mode) => RequireSelection(step.Candidates, mode);

        private static void RequireSelection(IReadOnlyList<DiskRestoreCandidate> candidates, RestoreMode mode)
        {
            if (mode != RestoreMode.Replace) throw new InvalidDataException("Obrázky Memoiru lze obnovit v režimu Nahradit.");
            if (candidates.Count != 1 || candidates[0].Seal.LogicalId != LogicalId) throw Unsupported();
        }

        public async Task<DiskTargetProjection> PlanDiskAsync(BackupComponent input, RestoreMode mode,
            IReadOnlyList<RestoreResolution> resolutions, PathRemapper paths,
            IReadOnlyList<DiskRestoreCandidate> candidates, string recoveryRoot, CancellationToken token)
        {
            RequireSelection(candidates, mode);
            if (resolutions.Count != 0) throw new InvalidDataException("Obrázky Memoiru nepodporují volby sloučení.");
            // The staged file is private and held against changes while it is read, so SQLite checks it where it is.
            var incoming = await candidates[0].ReadAsync((file, _) => Task.Run(() =>
                MemoirMediaStore.Contents(file is FileStream { Name: { } path } ? path : throw Unsupported()), token), token).ConfigureAwait(false);
            CollectionSnapshot original = CollectionSnapshot.Read(this, LivePath, token);
            return new(original.Revision, Changes(Local(), incoming), [],
                [new(recoveryRoot, candidates[0].Seal.Length, PreviewSpaceKind.Candidate)]);
        }

        // The local data only name the changes, so a damaged database does not stop its own repair.
        private IReadOnlyList<(string Sha256, string Type, long Bytes)> Local()
        {
            if (!File.Exists(database)) return [];
            try { return MemoirMediaStore.Contents(database); }
            catch (Exception error) when (error is IOException or InvalidDataException) { return []; }
        }

        private static RestoreChange[] Changes(IReadOnlyList<(string Sha256, string Type, long Bytes)> local, IReadOnlyList<(string Sha256, string Type, long Bytes)> incoming)
        {
            static Guid Key(string sha) => new(Convert.FromHexString(sha.AsSpan(0, 32)));
            static string Describe((string Sha256, string Type, long Bytes) item) => $"Obsah {item.Type.ToUpperInvariant()} · {Math.Max(1, item.Bytes / 1024):N0} kB";
            HashSet<string> before = [.. local.Select(item => item.Sha256)], after = [.. incoming.Select(item => item.Sha256)];
            return
            [
                .. incoming.Select(item => before.Contains(item.Sha256) ? new RestoreChange(Key(item.Sha256), RestoreChangeKind.Preserved, Describe(item), Describe(item))
                    : new RestoreChange(Key(item.Sha256), RestoreChangeKind.Added, null, Describe(item))),
                .. local.Where(item => !after.Contains(item.Sha256)).Select(item => new RestoreChange(Key(item.Sha256), RestoreChangeKind.Removed, Describe(item), null))
            ];
        }

        private static InvalidDataException Unsupported() => new("Záloha obrázků Memoiru nemá podporovaný obsah.");
        private static InvalidOperationException DiskOnly() => new("Obrázky Memoiru vyžadují diskovou obnovu Backup V2.");
        public TargetPreview Plan(BackupComponent input, RestoreMode mode, IReadOnlyList<RestoreResolution> resolutions, PathRemapper paths) => throw DiskOnly();
        public RestoreRevision ExpectedRevision(ReadOnlyMemory<byte> candidate, Guid operationId) => throw DiskOnly();
        public long Preflight(ReadOnlyMemory<byte> candidate) => throw DiskOnly();
        public void CreateRecoveryCopy(string path) => throw DiskOnly();
        public void VerifyRecoveryCopy(string path, RestoreRevision original) => throw DiskOnly();
        public void Apply(ReadOnlyMemory<byte> candidate, RestoreRevision original, Guid operationId) => throw DiskOnly();
        public void RestoreOriginal(VerifiedRecoveryCopy? copy, RestoreRevision expected, RestoreRevision original) => throw DiskOnly();
    }
}
