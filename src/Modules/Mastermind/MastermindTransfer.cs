using System.IO.Compression;
using System.Text;
using System.Text.Json;
using RadimHub.Backup;
using RadimHub.Restore;

namespace RadimHub.Mastermind;

public static class MastermindTransfer
{
    private const string Target = "mastermind.maps";
    private const string LibraryId = "library";
    private const string IconsId = "icons";
    private const string TemplatesId = "templates";
    private sealed record Payload(string Storage);
    private static readonly Payload Format = new("maps");

    public static BackupAdapter Backup(string directory)
    {
        var store = new ManagedMaps(directory);
        return BackupAdapter.Create(MastermindModule.Id, 1, _ => ValueTask.FromResult(Format), payload =>
        {
            if (payload != Format) throw new InvalidDataException("Neznámé úložiště Mastermind.");
        }).WithFiles(token => ValueTask.FromResult(Capture(store, token)));
    }

    public static IRestoreTarget Restore(string directory) => new MapsTarget(new(directory));
    public static void EnsureRestoreParent(string directory) => new ManagedMaps(directory).EnsureParent();

    private static string[] Names(string folder) => Directory.EnumerateFileSystemEntries(folder)
        .Select(Path.GetFileName).Select(name => name!).Order(StringComparer.Ordinal).ToArray();

    private static void ValidateNames(IReadOnlyCollection<string> names)
    {
        int maps = 0;
        foreach (string n in names)
        {
            if (n is ManagedMaps.Catalogue or ManagedMaps.IconsArchive or ManagedMaps.TemplatesArchive) continue;
            if (ManagedMaps.ValidName(n)) { maps++; continue; }
            throw new InvalidDataException("Spravovaná složka Mastermind obsahuje nepodporované položky.");
        }
        if (maps > ManagedMaps.MapLimit || names.Count > ManagedMaps.CollectionFileLimit
            || names.Distinct(StringComparer.OrdinalIgnoreCase).Count() != names.Count)
            throw new InvalidDataException("Spravovaná složka Mastermind překračuje povolené limity nebo obsahuje duplicity.");
    }

    private static void ValidateReferences(Library library, IEnumerable<string> names)
    {
        var present = names.ToHashSet(StringComparer.OrdinalIgnoreCase);
        var missingMap = library.Maps.FirstOrDefault(e => ManagedMaps.ValidName(e.Path) && !present.Contains(e.Path));
        if (missingMap != null)
            throw new InvalidDataException($"Spravovaná mapa „{missingMap.Name}“ chybí. Vraťte soubor nebo odeberte položku z knihovny.");
        if ((library.Templates?.Length ?? 0) > 0 && !present.Contains(ManagedMaps.TemplatesArchive))
            throw new InvalidDataException("Archiv vlastních šablon Mastermind chybí.");
        if ((library.CustomIcons?.Length ?? 0) > 0 && !present.Contains(ManagedMaps.IconsArchive))
            throw new InvalidDataException("Archiv vlastních ikon Mastermind chybí.");
    }

    private static string FileId(string name)
    {
        if (name == ManagedMaps.Catalogue) return LibraryId;
        if (name == ManagedMaps.IconsArchive) return IconsId;
        if (name == ManagedMaps.TemplatesArchive) return TemplatesId;
        if (ManagedMaps.ValidName(name)) return "m-" + Path.GetFileNameWithoutExtension(name);
        throw new InvalidDataException("Neplatná položka úložiště Mastermind.");
    }

    private static void ValidateManagedFile(string name, Stream input)
    {
        if (name == ManagedMaps.IconsArchive)
        {
            using var zip = new ZipArchive(input, ZipArchiveMode.Read, leaveOpen: true);
            if (zip.Entries.Count > ManagedMaps.IconLimit)
                throw new InvalidDataException("Archiv vlastních ikon překračuje povolený počet položek.");
            foreach (var e in zip.Entries)
            {
                if (!e.FullName.EndsWith(".png", StringComparison.Ordinal) || e.FullName.Length != 68
                    || !AttachmentRules.IsValidSha256(e.FullName[..64])
                    || e.Length is <= 0 or > CustomIconRef.MaxBytes)
                    throw new InvalidDataException("Neplatná položka v archivu vlastních ikon.");
                using var es = e.Open();
                var bytes = new byte[e.Length];
                es.ReadExactly(bytes);
                var validated = IconLibrary.LoadAndValidatePng(bytes, "ikona");
                if (validated.Sha256 != e.FullName[..64])
                    throw new InvalidDataException("Obsah vlastní ikony neodpovídá jejímu SHA-256.");
            }
            return;
        }
        if (name == ManagedMaps.TemplatesArchive)
        {
            using var zip = new ZipArchive(input, ZipArchiveMode.Read, leaveOpen: true);
            if (zip.Entries.Count > ManagedMaps.TemplateLimit)
                throw new InvalidDataException("Archiv vlastních šablon překračuje povolený počet položek.");
            foreach (var e in zip.Entries)
            {
                if (!ManagedMaps.ValidTemplateName(e.FullName) || e.Length is <= 0 or > MapFile.Limit)
                    throw new InvalidDataException("Neplatná položka v archivu vlastních šablon.");
                using var es = e.Open();
                using var ms = new MemoryStream((int)e.Length);
                es.CopyTo(ms);
                ms.Position = 0;
                _ = MapFile.Read(ms);
            }
            return;
        }
        _ = MapFile.Read(input);
    }

    private static BinaryBackupSnapshot Capture(ManagedMaps store, CancellationToken token)
    {
        store.EnsureStore();
        using var root = new PrivateBackupDirectory(store.Folder);
        CollectionSnapshot.RequireMainStream(store.Folder);
        var names = Names(store.Folder);
        ValidateNames(names);
        var open = new ReadLease();
        try
        {
            var files = new List<BinaryBackupFile>(names.Length);
            foreach (string name in names)
            {
                token.ThrowIfCancellationRequested();
                string path = Path.Combine(store.Folder, name);
                LocalStoragePath.Require(path);
                CollectionSnapshot.RequireMainStream(path);
                var input = BackupContentReader.OpenStableFile(path);
                open.Files.Add(input);
                if (name == ManagedMaps.Catalogue)
                    ValidateReferences(Library.Read(input), names);
                else
                    ValidateManagedFile(name, input);
                input.Position = 0;
                var digest = DiskTransaction.Hash(input, token);
                files.Add(new(FileId(name), name, input.Length,
                    LocalBackupFile.Identify(input.SafeFileHandle, path), digest, Deflate: name == ManagedMaps.Catalogue));
            }
            if (!names.Contains(ManagedMaps.Catalogue)) throw new InvalidDataException("V záloze Mastermind chybí knihovna.");
            return BinaryBackupSnapshot.Create(store.Folder, JsonSerializer.SerializeToElement(new { storage = Format.Storage }),
                files, [], open, () => names.SequenceEqual(Names(store.Folder)));
        }
        catch { open.Dispose(); throw; }
    }

    private sealed class ReadLease : IDisposable
    {
        public List<FileStream> Files { get; } = [];
        public void Dispose()
        {
            foreach (var file in Files) file.Dispose();
            Files.Clear();
        }
    }

    private sealed class MapsTarget(ManagedMaps store) : ICollectionTransactionTarget
    {
        public string ComponentId => MastermindModule.Id;
        public string TargetId => Target;
        public string LivePath => store.Folder;
        public string StorageIdentity => Integrity.Hash(Encoding.UTF8.GetBytes(LivePath.ToUpperInvariant()));
        public IReadOnlyList<string> PreviewDependencies => [];

        public string MemberName(string logicalId)
        {
            if (logicalId == LibraryId) return ManagedMaps.Catalogue;
            if (logicalId == IconsId) return ManagedMaps.IconsArchive;
            if (logicalId == TemplatesId) return ManagedMaps.TemplatesArchive;
            if (logicalId.StartsWith("m-", StringComparison.Ordinal) && ManagedMaps.ValidName(logicalId[2..] + ".mmind"))
                return logicalId[2..] + ".mmind";
            throw new InvalidDataException("Neplatná položka zálohy Mastermind.");
        }

        public void ValidateMembers(IReadOnlyCollection<string> members) => ValidateNames(members);
        public RestoreRevision ReadRevision() => CollectionSnapshot.Read(this, LivePath).Revision;

        private string[] RequireSelection(IReadOnlyList<DiskRestoreCandidate> candidates, RestoreMode mode)
        {
            if (mode != RestoreMode.Replace)
                throw new InvalidDataException("Mastermind lze obnovit v režimu Nahradit.");
            var names = candidates.Select(c => MemberName(c.Seal.LogicalId)).ToArray();
            ValidateNames(names);
            if (!names.Contains(ManagedMaps.Catalogue))
                throw new InvalidDataException("V záloze Mastermind chybí knihovna.");
            return names;
        }

        public void ValidateSelection(DiskPreviewStep step, RestoreMode mode) => RequireSelection(step.Candidates, mode);

        public async Task<DiskTargetProjection> PlanDiskAsync(BackupComponent input, RestoreMode mode,
            IReadOnlyList<RestoreResolution> resolutions, PathRemapper paths,
            IReadOnlyList<DiskRestoreCandidate> candidates, string recoveryRoot, CancellationToken token)
        {
            var names = RequireSelection(candidates, mode);
            if (resolutions.Count != 0) throw new InvalidDataException("Mastermind nepodporuje volby sloučení.");
            for (int i = 0; i < candidates.Count; i++)
            {
                string fileName = names[i];
                bool catalogue = fileName == ManagedMaps.Catalogue;
                await candidates[i].ReadAsync((file, ct) =>
                {
                    ct.ThrowIfCancellationRequested();
                    if (catalogue) ValidateReferences(Library.Read(file), names);
                    else ValidateManagedFile(fileName, file);
                    return Task.FromResult(true);
                }, token).ConfigureAwait(false);
            }
            var original = CollectionSnapshot.Read(this, LivePath, token);
            var entries = original.Members.Select(m => m.Name).ToHashSet(StringComparer.OrdinalIgnoreCase);
            var incoming = names.ToHashSet(StringComparer.OrdinalIgnoreCase);
            var changes = names.Select(n => entries.Contains(n)
                ? new RestoreChange(Guid.Empty, RestoreChangeKind.Changed, n, n)
                : new RestoreChange(Guid.Empty, RestoreChangeKind.Added, null, n))
                .Concat(original.Members.Where(m => !incoming.Contains(m.Name))
                    .Select(m => new RestoreChange(Guid.Empty, RestoreChangeKind.Removed, m.Name, null))).ToArray();
            return new(original.Revision, changes, [],
                [new(recoveryRoot, candidates.Sum(c => c.Seal.Length), PreviewSpaceKind.Candidate)]);
        }

        private static InvalidOperationException DiskOnly() => new("Mastermind vyžaduje diskovou obnovu Backup V2.");
        public TargetPreview Plan(BackupComponent input, RestoreMode mode, IReadOnlyList<RestoreResolution> resolutions,
            PathRemapper paths) => throw DiskOnly();
        public RestoreRevision ExpectedRevision(ReadOnlyMemory<byte> candidate, Guid operationId) => throw DiskOnly();
        public long Preflight(ReadOnlyMemory<byte> candidate) => throw DiskOnly();
        public void CreateRecoveryCopy(string path) => throw DiskOnly();
        public void VerifyRecoveryCopy(string path, RestoreRevision original) => throw DiskOnly();
        public void Apply(ReadOnlyMemory<byte> candidate, RestoreRevision original, Guid operationId) => throw DiskOnly();
        public void RestoreOriginal(VerifiedRecoveryCopy? copy, RestoreRevision expected, RestoreRevision original) => throw DiskOnly();
    }
}
