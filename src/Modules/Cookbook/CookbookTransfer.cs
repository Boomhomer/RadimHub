using System.Buffers.Binary;
using System.Text;
using System.Text.Json;
using RadimHub.Backup;
using RadimHub.Modules.Cookbook.Data;
using RadimHub.Restore;

namespace RadimHub.Modules.Cookbook;

/// <summary>
/// The whole cookbook, photos included, as one component of Backup V2 with one binary file. The backup reads a consistent
/// SQLite snapshot in a private folder that lives as long as the capture, never the open database. A restore replaces the
/// folder of the database as a whole.
/// </summary>
public static class CookbookTransfer
{
    private const string Target = "cookbook.library", LogicalId = "cookbook", SnapshotPrefix = "snapshot-";
    private sealed record Payload(string Storage);
    private static readonly Payload Format = new("sqlite");

    public static BackupAdapter Backup(string moduleDirectory) =>
        BackupAdapter.Create(CookbookModule.Id, 1, _ => ValueTask.FromResult(Format), payload =>
        {
            if (payload != Format) throw new InvalidDataException("Neznámé úložiště Cookbooku.");
        }).WithFiles(token => ValueTask.FromResult(Capture(moduleDirectory, token)));

    public static IRestoreTarget Restore(string moduleDirectory) => new LibraryTarget(new CookbookStore(moduleDirectory).FilePath);

    /// <summary>Creates the private parent that the restore needs. The caller holds the writer gate of the host.</summary>
    public static void EnsureRestoreParent(string moduleDirectory)
    {
        Directory.CreateDirectory(moduleDirectory);
        RestoreGate.EnsurePrivateRoot(CookbookStore.ParentOf(moduleDirectory));
    }

    /// <summary>Why the cookbook cannot be backed up now, as a text for the user; null when it can.</summary>
    public static string? Refusal(string moduleDirectory)
    {
        try { Capture(moduleDirectory, default).Dispose(); return null; }
        catch (InvalidDataException error) { return "Kuchařku nelze zálohovat: " + error.Message; }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException) { return "Kuchařku Cookbooku teď nelze přečíst."; }
    }

    private static BinaryBackupSnapshot Capture(string moduleDirectory, CancellationToken token)
    {
        token.ThrowIfCancellationRequested();
        EnsureRestoreParent(moduleDirectory);
        string parent = CookbookStore.ParentOf(moduleDirectory);
        RemoveAbandoned(parent);
        var lease = new SnapshotLease(Path.Combine(parent, SnapshotPrefix + Guid.NewGuid().ToString("N")));
        try
        {
            RestoreGate.EnsurePrivateRoot(lease.Folder);
            string path = Path.Combine(lease.Folder, CookbookStore.FileName);
            new CookbookStore(moduleDirectory).CopyTo(path);
            token.ThrowIfCancellationRequested();
            FileStream input = lease.Input = BackupContentReader.OpenStableFile(path);
            CollectionSnapshot.RequireMainStream(path);
            var file = new BinaryBackupFile(LogicalId, CookbookStore.FileName, input.Length, LocalBackupFile.Identify(input.SafeFileHandle, path),
                DiskTransaction.Hash(input, token), Deflate: false); // almost only JPEG data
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
            foreach (string suffix in new[] { "", "-journal" }) File.Delete(Path.Combine(folder, CookbookStore.FileName + suffix));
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
    private sealed class LibraryTarget(string database) : ICollectionTransactionTarget
    {
        private const string Journal = CookbookStore.FileName + "-journal";
        public string ComponentId => CookbookModule.Id;
        public string TargetId => Target;
        public string LivePath { get; } = Path.GetDirectoryName(database)!;
        public string StorageIdentity => Integrity.Hash(Encoding.UTF8.GetBytes(LivePath.ToUpperInvariant()));
        public IReadOnlyList<string> PreviewDependencies => [];
        public string MemberName(string logicalId) => logicalId == LogicalId ? CookbookStore.FileName : throw Unsupported();
        public RestoreRevision ReadRevision() => CollectionSnapshot.Read(this, LivePath).Revision;

        /// <summary>A journal of a write interrupted by a crash belongs to the replaced data, so it must not stop their repair.</summary>
        public void ValidateMembers(IReadOnlyCollection<string> members)
        {
            if (members.Any(name => name is not (CookbookStore.FileName or Journal))) throw Unsupported();
        }

        public void ValidateSelection(DiskPreviewStep step, RestoreMode mode) => RequireSelection(step.Candidates, mode);

        private static void RequireSelection(IReadOnlyList<DiskRestoreCandidate> candidates, RestoreMode mode)
        {
            if (mode != RestoreMode.Replace) throw new InvalidDataException("Cookbook lze obnovit v režimu Nahradit.");
            if (candidates.Count != 1 || candidates[0].Seal.LogicalId != LogicalId) throw Unsupported();
        }

        public async Task<DiskTargetProjection> PlanDiskAsync(BackupComponent input, RestoreMode mode,
            IReadOnlyList<RestoreResolution> resolutions, PathRemapper paths,
            IReadOnlyList<DiskRestoreCandidate> candidates, string recoveryRoot, CancellationToken token)
        {
            RequireSelection(candidates, mode);
            if (resolutions.Count != 0) throw new InvalidDataException("Cookbook nepodporuje volby sloučení.");
            // The staged file is private and held against changes while it is read, so SQLite checks it where it is.
            List<Item> incoming = await candidates[0].ReadAsync((file, _) => Task.Run(() =>
                Items(CookbookStore.OpenCopy(file is FileStream { Name: { } path } ? path : throw Unsupported())), token), token).ConfigureAwait(false);
            CollectionSnapshot original = CollectionSnapshot.Read(this, LivePath, token);
            return new(original.Revision, Changes(Local(), incoming), [],
                [new(recoveryRoot, candidates[0].Seal.Length, PreviewSpaceKind.Candidate)]);
        }

        // The local data only name the changes, so a damaged cookbook does not stop its own repair.
        private List<Item> Local()
        {
            if (!File.Exists(database)) return [];
            try { return Items(CookbookStore.OpenCopy(database)); }
            catch (Exception error) when (error is IOException or InvalidDataException) { return []; }
        }

        private static List<Item> Items(CookbookStore store) =>
        [
            .. store.Recipes().Select(recipe => new Item(1, recipe.Id, recipe.Title, recipe.Modified.ToString("O"))),
            .. store.Foods().Select(food => new Item(2, food.Id, food.Name, JsonSerializer.Serialize(food))),
            .. store.Collections().Select(collection => new Item(3, collection.Id, collection.Name, JsonSerializer.Serialize(collection)))
        ];

        private static RestoreChange[] Changes(List<Item> local, List<Item> incoming)
        {
            var before = local.ToDictionary(item => item.Key);
            var after = incoming.Select(item => item.Key).ToHashSet();
            return
            [
                .. incoming.Select(item => !before.TryGetValue(item.Key, out Item? old) ? new RestoreChange(item.Key, RestoreChangeKind.Added, null, item.Name)
                    : new RestoreChange(item.Key, old.Content == item.Content ? RestoreChangeKind.Preserved : RestoreChangeKind.Changed, old.Name, item.Name)),
                .. local.Where(item => !after.Contains(item.Key)).Select(item => new RestoreChange(item.Key, RestoreChangeKind.Removed, item.Name, null))
            ];
        }

        private sealed record Item(byte Kind, long Id, string Name, string Content)
        {
            public Guid Key { get; } = KeyOf(Kind, Id);

            private static Guid KeyOf(byte kind, long id)
            {
                Span<byte> bytes = stackalloc byte[16];
                bytes.Clear();
                bytes[0] = kind;
                BinaryPrimitives.WriteInt64BigEndian(bytes[8..], id);
                return new Guid(bytes);
            }
        }

        private static InvalidDataException Unsupported() => new("Záloha Cookbooku nemá podporovaný obsah.");
        private static InvalidOperationException DiskOnly() => new("Cookbook vyžaduje diskovou obnovu Backup V2.");
        public TargetPreview Plan(BackupComponent input, RestoreMode mode, IReadOnlyList<RestoreResolution> resolutions, PathRemapper paths) => throw DiskOnly();
        public RestoreRevision ExpectedRevision(ReadOnlyMemory<byte> candidate, Guid operationId) => throw DiskOnly();
        public long Preflight(ReadOnlyMemory<byte> candidate) => throw DiskOnly();
        public void CreateRecoveryCopy(string path) => throw DiskOnly();
        public void VerifyRecoveryCopy(string path, RestoreRevision original) => throw DiskOnly();
        public void Apply(ReadOnlyMemory<byte> candidate, RestoreRevision original, Guid operationId) => throw DiskOnly();
        public void RestoreOriginal(VerifiedRecoveryCopy? copy, RestoreRevision expected, RestoreRevision original) => throw DiskOnly();
    }
}
