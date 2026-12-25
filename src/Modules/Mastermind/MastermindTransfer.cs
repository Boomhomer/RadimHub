using System.Text;
using System.Text.Json;
using RadimHub.Backup;
using RadimHub.Restore;

namespace RadimHub.Mastermind;

public static class MastermindTransfer
{
    private const string Target = "mastermind.maps";
    private const string LibraryId = "library";
    private const string LibraryPackId = "library-pack";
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

    private static void ValidateLiveNames(IReadOnlyCollection<string> names)
    {
        int maps = 0;
        bool hasJson = false, hasPack = false;
        foreach (string n in names)
        {
            if (n == ManagedMaps.Catalogue) { hasJson = true; continue; }
            if (n == ManagedMaps.LibraryPack) { hasPack = true; continue; }
            if (ManagedMaps.ValidName(n)) { maps++; continue; }
            throw new InvalidDataException("Spravovaná složka Mastermind obsahuje nepodporované položky.");
        }
        if ((hasJson == hasPack) || maps > ManagedMaps.MapLimit || names.Count > ManagedMaps.CollectionFileLimit
            || names.Distinct(StringComparer.OrdinalIgnoreCase).Count() != names.Count)
            throw new InvalidDataException("Spravovaná složka Mastermind má nekonzistentní katalog nebo překračuje povolené limity.");
    }

    private static void ValidateRestoreNames(IReadOnlyCollection<string> names)
    {
        int maps = 0, legacyIcons = 0, legacyTemplates = 0;
        bool hasJson = false, hasPack = false;
        foreach (string n in names)
        {
            if (n == ManagedMaps.Catalogue) { hasJson = true; continue; }
            if (n == ManagedMaps.LibraryPack) { hasPack = true; continue; }
            if (ManagedMaps.ValidName(n)) { maps++; continue; }
            if (ManagedMaps.ValidLegacyIconFileName(n)) { legacyIcons++; continue; }
            if (ManagedMaps.ValidTemplateName(n)) { legacyTemplates++; continue; }
            throw new InvalidDataException("Záloha Mastermind obsahuje nepodporované položky.");
        }
        if (hasJson == hasPack)
            throw new InvalidDataException("Záloha Mastermind musí obsahovat právě jeden katalog knihovny.");
        if (hasPack && (legacyIcons > 0 || legacyTemplates > 0))
            throw new InvalidDataException("Záloha Mastermind nesmí míchat library.mmpack se staršími samostatnými soubory.");
        if (maps > ManagedMaps.MapLimit || legacyIcons > ManagedMaps.IconLimit || legacyTemplates > ManagedMaps.TemplateLimit
            || names.Distinct(StringComparer.OrdinalIgnoreCase).Count() != names.Count)
            throw new InvalidDataException("Záloha Mastermind překračuje povolené limity nebo obsahuje duplicity.");
    }

    private static void ValidateReferences(Library library, IEnumerable<string> names, bool fromPack)
    {
        var present = names.ToHashSet(StringComparer.OrdinalIgnoreCase);
        var missingMap = library.Maps.FirstOrDefault(e => ManagedMaps.ValidName(e.Path) && !present.Contains(e.Path));
        if (missingMap != null)
            throw new InvalidDataException($"Spravovaná mapa „{missingMap.Name}“ chybí. Vraťte soubor nebo odeberte položku z knihovny.");

        if (!fromPack)
        {
            // Legacy 0.6.0 backup format: verify every icon and template is present as a loose file
            foreach (var icon in library.CustomIcons ?? [])
            {
                if (!present.Contains(ManagedMaps.LegacyIconFileName32(icon.Sha256))
                    && !present.Contains(ManagedMaps.LegacyIconFileName64(icon.Sha256)))
                    throw new InvalidDataException($"V záloze chybí vlastní ikona „{icon.Name}“.");
            }
            foreach (var tpl in library.Templates ?? [])
            {
                if (!present.Contains(tpl.FileName))
                    throw new InvalidDataException($"V záloze chybí vlastní šablona „{tpl.Name}“.");
            }
        }
    }

    private static string FileId(string name)
    {
        if (name == ManagedMaps.Catalogue) return LibraryId;
        if (name == ManagedMaps.LibraryPack) return LibraryPackId;
        if (ManagedMaps.ValidName(name)) return "m-" + Path.GetFileNameWithoutExtension(name);
        throw new InvalidDataException("Neplatná položka úložiště Mastermind.");
    }

    private static CustomIconRef ValidateLegacyIconStream(string name, Stream input)
    {
        if (input.Length is <= 0 or > CustomIconRef.MaxBytes)
            throw new InvalidDataException("Neplatná velikost vlastní ikony v záloze.");
        byte[] bytes = new byte[input.Length];
        input.ReadExactly(bytes);
        var validated = IconLibrary.LoadAndValidatePng(bytes, "ikona");
        string expectedHex = name.Substring(2, name.Length - 6);
        if (!validated.Sha256.StartsWith(expectedHex, StringComparison.Ordinal))
            throw new InvalidDataException("Obsah vlastní ikony v záloze neodpovídá jejímu SHA-256.");
        return validated;
    }

    private static void ValidateLegacyBackupConsistency(
        Library library,
        Dictionary<string, CustomIconRef> verifiedIcons,
        HashSet<string> verifiedTemplates)
    {
        var consumedIcons = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var entry in library.CustomIcons ?? [])
        {
            string name32 = ManagedMaps.LegacyIconFileName32(entry.Sha256);
            string name64 = ManagedMaps.LegacyIconFileName64(entry.Sha256);
            bool has32 = verifiedIcons.TryGetValue(name32, out var icon32);
            bool has64 = verifiedIcons.TryGetValue(name64, out var icon64);
            if (has32 && has64)
                throw new InvalidDataException($"Záloha obsahuje nejednoznačnou duplicitní ikonu pro „{entry.Name}“.");
            if (!has32 && !has64)
                throw new InvalidDataException($"V záloze chybí vlastní ikona „{entry.Name}“.");
            var actual = has32 ? icon32! : icon64!;
            string matchedName = has32 ? name32 : name64;
            if (!string.Equals(actual.Sha256, entry.Sha256, StringComparison.Ordinal))
                throw new InvalidDataException($"Vlastní ikona „{entry.Name}“ v záloze má neshodné úplné SHA-256.");
            if (actual.Width != entry.Width || actual.Height != entry.Height)
                throw new InvalidDataException($"Vlastní ikona „{entry.Name}“ v záloze má neshodné rozměry ({actual.Width}×{actual.Height} vs. {entry.Width}×{entry.Height}).");
            consumedIcons.Add(matchedName);
        }
        if (consumedIcons.Count != verifiedIcons.Count)
            throw new InvalidDataException("Záloha obsahuje osiřelé nebo neevidované soubory vlastních ikon.");

        var consumedTemplates = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var tpl in library.Templates ?? [])
        {
            if (!verifiedTemplates.Contains(tpl.FileName))
                throw new InvalidDataException($"V záloze chybí vlastní šablona „{tpl.Name}“.");
            consumedTemplates.Add(tpl.FileName);
        }
        if (consumedTemplates.Count != verifiedTemplates.Count)
            throw new InvalidDataException("Záloha obsahuje osiřelé nebo neevidované soubory vlastních šablon.");
    }

    private static void ValidateBackupMemberStream(string name, Stream input, IReadOnlyCollection<string> allNames)
    {
        if (name == ManagedMaps.Catalogue)
        {
            ValidateReferences(Library.Read(input), allNames, fromPack: false);
            return;
        }
        if (name == ManagedMaps.LibraryPack)
        {
            var lib = ManagedMaps.ValidateLibraryPackStream(input, out _);
            ValidateReferences(lib, allNames, fromPack: true);
            return;
        }
        if (ManagedMaps.ValidLegacyIconFileName(name))
        {
            _ = ValidateLegacyIconStream(name, input);
            return;
        }
        _ = MapFile.Read(input);
    }

    private static BinaryBackupSnapshot Capture(ManagedMaps store, CancellationToken token)
    {
        store.EnsureStore();
        store.MigrateLegacyStorageIfNeeded();
        using var root = new PrivateBackupDirectory(store.Folder);
        CollectionSnapshot.RequireMainStream(store.Folder);
        var names = Names(store.Folder);
        ValidateLiveNames(names);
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
                ValidateBackupMemberStream(name, input, names);
                input.Position = 0;
                var digest = DiskTransaction.Hash(input, token);
                files.Add(new(FileId(name), name, input.Length,
                    LocalBackupFile.Identify(input.SafeFileHandle, path), digest, Deflate: name == ManagedMaps.Catalogue));
            }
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
            if (logicalId == LibraryPackId) return ManagedMaps.LibraryPack;
            if (logicalId.StartsWith("m-", StringComparison.Ordinal) && ManagedMaps.ValidName(logicalId[2..] + ".mmind"))
                return logicalId[2..] + ".mmind";
            if (logicalId.StartsWith("i-", StringComparison.Ordinal) && ManagedMaps.ValidLegacyIconFileName(logicalId + ".png"))
                return logicalId + ".png";
            if (logicalId.StartsWith("t-", StringComparison.Ordinal) && ManagedMaps.ValidTemplateName(logicalId + ".mmtemplate"))
                return logicalId + ".mmtemplate";
            throw new InvalidDataException("Neplatná položka zálohy Mastermind.");
        }

        public void ValidateMembers(IReadOnlyCollection<string> members) => ValidateRestoreNames(members);
        public RestoreRevision ReadRevision() => CollectionSnapshot.Read(this, LivePath).Revision;

        private string[] RequireSelection(IReadOnlyList<DiskRestoreCandidate> candidates, RestoreMode mode)
        {
            if (mode != RestoreMode.Replace)
                throw new InvalidDataException("Mastermind lze obnovit v režimu Nahradit.");
            var names = candidates.Select(c => MemberName(c.Seal.LogicalId)).ToArray();
            ValidateRestoreNames(names);
            return names;
        }

        public void ValidateSelection(DiskPreviewStep step, RestoreMode mode) => RequireSelection(step.Candidates, mode);

        public async Task<DiskTargetProjection> PlanDiskAsync(BackupComponent input, RestoreMode mode,
            IReadOnlyList<RestoreResolution> resolutions, PathRemapper paths,
            IReadOnlyList<DiskRestoreCandidate> candidates, string recoveryRoot, CancellationToken token)
        {
            var names = RequireSelection(candidates, mode);
            if (resolutions.Count != 0) throw new InvalidDataException("Mastermind nepodporuje volby sloučení.");
            Library? legacyLibrary = null;
            var verifiedLegacyIcons = new Dictionary<string, CustomIconRef>(StringComparer.OrdinalIgnoreCase);
            var verifiedLegacyTemplates = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

            for (int i = 0; i < candidates.Count; i++)
            {
                string fileName = names[i];
                await candidates[i].ReadAsync((file, ct) =>
                {
                    ct.ThrowIfCancellationRequested();
                    if (fileName == ManagedMaps.Catalogue)
                    {
                        legacyLibrary = Library.Read(file);
                        ValidateReferences(legacyLibrary, names, fromPack: false);
                    }
                    else if (ManagedMaps.ValidLegacyIconFileName(fileName))
                    {
                        verifiedLegacyIcons[fileName] = ValidateLegacyIconStream(fileName, file);
                    }
                    else if (ManagedMaps.ValidTemplateName(fileName))
                    {
                        _ = MapFile.Read(file);
                        verifiedLegacyTemplates.Add(fileName);
                    }
                    else
                    {
                        ValidateBackupMemberStream(fileName, file, names);
                    }
                    return Task.FromResult(true);
                }, token).ConfigureAwait(false);
            }
            if (legacyLibrary != null)
                ValidateLegacyBackupConsistency(legacyLibrary, verifiedLegacyIcons, verifiedLegacyTemplates);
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
