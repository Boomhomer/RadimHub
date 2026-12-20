using System.Text;
using System.Text.Json;
using RadimHub.Backup;
using RadimHub.Restore;

namespace RadimHub.Archivist;

/// <summary>
/// AR-07A: Archivist as one component of Backup V2 with one restore target, the whole folder of <see cref="CatalogSet"/>.
/// The backup holds the list, the portable preferences and for each catalogue its catalog.json and the evidence of its
/// import, byte for byte. Originals, caches, locks, unfinished files and everything of <see cref="LocalSettings"/> lie
/// outside that folder, so they cannot get in. Nothing here changes the format, the limits or the contracts of Backup V2.
/// </summary>
public static class ArchivistTransfer
{
    public const string ComponentId = "Archivist";
    internal const int PayloadVersion = 1;
    private const string Target = "archivist.catalogs", IndexId = "index", PreferencesId = "preferences";
    private static readonly (string File, string Suffix)[] Kinds = [(CatalogFolder.CatalogName, "-catalog"), (CatalogFolder.SourceName, "-source"), (CatalogFolder.ReportName, "-report")];
    private sealed record Payload(string Storage);
    private static readonly Payload Format = new("catalogs");

    /// <summary>How long a backup waits for a running rename of images before it calls it an unfinished one.</summary>
    internal static TimeSpan JournalWait { get; set; } = TimeSpan.FromSeconds(5);

    public static BackupAdapter Backup(string moduleDirectory)
    {
        var set = new CatalogSet(moduleDirectory);
        return BackupAdapter.Create(ComponentId, PayloadVersion, _ => ValueTask.FromResult(Format), payload =>
        {
            if (payload != Format) throw new InvalidDataException("Neznámé úložiště Archivistu.");
        }).WithFiles(token => ValueTask.FromResult(Capture(set, token)));
    }

    public static IRestoreTarget Restore(string moduleDirectory) => new CatalogsTarget(new(moduleDirectory));

    /// <summary>Creates the private parent that the restore needs. The caller holds the writer gate of the host.</summary>
    public static void EnsureRestoreParent(string moduleDirectory)
    {
        var set = new CatalogSet(moduleDirectory);
        GuardedReplace.EnsureFolder(set.Module);
        RestoreGate.EnsurePrivateRoot(set.Parent);
    }

    /// <summary>Why the catalogues cannot be backed up now, as a text for the user; null when they can. Reads every catalogue.</summary>
    public static string? Refusal(string moduleDirectory, CancellationToken token = default)
    {
        try { Capture(new(moduleDirectory), token).Dispose(); return null; }
        catch (InvalidDataException error) { return error.Message; }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException) { return "Katalogy Archivistu teď nelze přečíst, nejspíš je používá jiný program."; }
    }

    internal static string LogicalId(string member) => member switch
    {
        CatalogSet.IndexName => IndexId,
        CatalogSet.PreferencesName => PreferencesId,
        _ => CatalogSet.Member(member) is { } m ? "c-" + m.Id + Kinds.First(k => k.File == m.File).Suffix : throw Unsupported()
    };

    internal static string MemberName(string logicalId)
    {
        if (logicalId == IndexId) return CatalogSet.IndexName;
        if (logicalId == PreferencesId) return CatalogSet.PreferencesName;
        foreach (var (file, suffix) in Kinds)
            if (logicalId.Length == 34 + suffix.Length && logicalId.StartsWith("c-", StringComparison.Ordinal) && logicalId.EndsWith(suffix, StringComparison.Ordinal) && CatalogSet.IsId(logicalId[2..34]))
                return logicalId[..34] + "." + file;
        throw new InvalidDataException("Neplatná položka zálohy Archivistu.");
    }

    private static InvalidDataException Unsupported() => new("Složka katalogů Archivistu obsahuje nepodporované položky.");

    private static void ValidateNames(IReadOnlyCollection<string> names)
    {
        if (names.Count > CatalogSet.MemberLimit || names.Any(n => !CatalogSet.IsMember(n))) throw Unsupported();
    }

    /// <summary>Takes every catalogue of the list as it is saved in one moment. What is wrong stops the backup and says which catalogue it is; nothing is left out silently.</summary>
    internal static BinaryBackupSnapshot Capture(CatalogSet set, CancellationToken token)
    {
        try
        {
            set.Ensure();
            for (long until = Environment.TickCount64 + (long)JournalWait.TotalMilliseconds; ;)
            {
                if (TryCapture(set, token, out string? renaming) is { } snapshot) return snapshot;
                if (Environment.TickCount64 >= until)
                    throw new InvalidDataException($"Katalog Archivistu „{renaming}“ má nedokončené přejmenování obrázků. Otevřete ho, zvolte Sjednotit názvy obrázků a nechte přejmenování dokončit.");
                token.WaitHandle.WaitOne(100);
                token.ThrowIfCancellationRequested();
            }
        }
        catch (MigrationException error) { throw new InvalidDataException("Archivist: " + error.Message, error); }
    }

    private static BinaryBackupSnapshot? TryCapture(CatalogSet set, CancellationToken token, out string? renaming)
    {
        renaming = null;
        var held = new ReadLease(StoreTurn.Enter(set.Folder, token));
        try
        {
            using var root = new PrivateBackupDirectory(set.Folder);
            CollectionSnapshot.RequireMainStream(set.Folder);
            var files = new List<BinaryBackupFile>();
            var entries = CatalogSet.Entries(CatalogSet.Parse(Take(CatalogSet.IndexName)));
            if (Path.Exists(Path.Combine(set.Folder, CatalogSet.PreferencesName))) Take(CatalogSet.PreferencesName);
            foreach (var entry in entries)
            {
                var contents = new Dictionary<string, byte[]>(StringComparer.Ordinal);
                string prefix = set.Place(entry.Id).Prefix;
                foreach (var (file, _) in Kinds)
                    if (file == CatalogFolder.CatalogName || Path.Exists(Path.Combine(set.Folder, prefix + file)))
                        try { contents[file] = Take(prefix + file); }
                        catch (FileNotFoundException error) { throw new InvalidDataException($"Katalog Archivistu „{entry.Name}“ na disku chybí.", error); }
                // The same complete check as the opening of the catalogue.
                try { CatalogFolder.Check(contents); }
                catch (MigrationException error) { throw new InvalidDataException($"Katalog Archivistu „{entry.Name}“ nelze zálohovat: {error.Message}", error); }
            }
            // All files are held against writing now. A journal that exists in this moment belongs to a rename whose result
            // is not in the catalogue; one that begins later waits with its catalogue for the end of the backup.
            if (entries.FirstOrDefault(e => set.HasJournal(e.Id)) is { } busy) { renaming = busy.Name; held.Dispose(); return null; }
            return BinaryBackupSnapshot.Create(set.Folder, JsonSerializer.SerializeToElement(new { storage = Format.Storage }), files, [], held, () => held.Holds);

            byte[] Take(string name)
            {
                token.ThrowIfCancellationRequested();
                string path = Path.Combine(set.Folder, name);
                LocalStoragePath.Require(path);
                var input = BackupContentReader.OpenStableFile(path);
                held.Files.Add(input);
                CollectionSnapshot.RequireMainStream(path);
                if (input.Length > StrictJson.MaxBytes) throw new InvalidDataException("Soubor katalogu Archivistu překračuje limit velikosti.");
                byte[] bytes = new byte[input.Length];
                input.ReadExactly(bytes);
                files.Add(new(LogicalId(name), name, bytes.Length, LocalBackupFile.Identify(input.SafeFileHandle, path), StrictJson.Sha256(bytes), Deflate: true));
                return bytes;
            }
        }
        catch { held.Dispose(); throw; }
    }

    private sealed class ReadLease(IDisposable turn) : IDisposable
    {
        public List<FileStream> Files { get; } = [];
        public bool Holds { get; private set; } = true;
        public void Dispose()
        {
            Holds = false;
            foreach (var file in Files) file.Dispose();
            Files.Clear();
            turn.Dispose();
        }
    }

    /// <summary>The collection as a whole: Replace only, all or nothing, through the journal and the recovery copy of the host.</summary>
    private sealed class CatalogsTarget(CatalogSet set) : ICollectionTransactionTarget
    {
        public string ComponentId => ArchivistTransfer.ComponentId;
        public string TargetId => Target;
        public string LivePath => set.Folder;
        public string StorageIdentity => Integrity.Hash(Encoding.UTF8.GetBytes(LivePath.ToUpperInvariant()));
        public IReadOnlyList<string> PreviewDependencies => [];
        public string MemberName(string logicalId) => ArchivistTransfer.MemberName(logicalId);
        public void ValidateMembers(IReadOnlyCollection<string> members) => ValidateNames(members);
        public RestoreRevision ReadRevision() => CollectionSnapshot.Read(this, LivePath).Revision;

        private static string[] RequireSelection(IReadOnlyList<DiskRestoreCandidate> candidates, RestoreMode mode)
        {
            if (mode != RestoreMode.Replace) throw new InvalidDataException("Archivist lze obnovit v režimu Nahradit.");
            var names = candidates.Select(c => ArchivistTransfer.MemberName(c.Seal.LogicalId)).ToArray();
            ValidateNames(names);
            if (!names.Contains(CatalogSet.IndexName)) throw new InvalidDataException("V záloze Archivistu chybí seznam katalogů.");
            return names;
        }

        public void ValidateSelection(DiskPreviewStep step, RestoreMode mode) => RequireSelection(step.Candidates, mode);

        public async Task<DiskTargetProjection> PlanDiskAsync(BackupComponent input, RestoreMode mode,
            IReadOnlyList<RestoreResolution> resolutions, PathRemapper paths,
            IReadOnlyList<DiskRestoreCandidate> candidates, string recoveryRoot, CancellationToken token)
        {
            var names = RequireSelection(candidates, mode);
            if (resolutions.Count != 0) throw new InvalidDataException("Archivist nepodporuje volby sloučení.");
            var incoming = new Dictionary<string, DiskRestoreCandidate>(StringComparer.Ordinal);
            for (int i = 0; i < names.Length; i++) incoming.Add(names[i], candidates[i]);
            IReadOnlyList<CatalogIdentity> entries;
            try
            {
                entries = CatalogSet.Entries(CatalogSet.Parse(await Read(CatalogSet.IndexName).ConfigureAwait(false)));
                if (names.Any(n => CatalogSet.Member(n) is { } m && entries.All(e => e.Id != m.Id))) throw new InvalidDataException("Záloha Archivistu obsahuje soubor bez katalogu.");
                foreach (var entry in entries)
                {
                    var contents = new Dictionary<string, byte[]>(StringComparer.Ordinal);
                    foreach (var (file, _) in Kinds)
                        if (incoming.ContainsKey(set.Place(entry.Id).Prefix + file)) contents[file] = await Read(set.Place(entry.Id).Prefix + file).ConfigureAwait(false);
                    if (!contents.ContainsKey(CatalogFolder.CatalogName)) throw new InvalidDataException($"V záloze chybí katalog Archivistu „{entry.Name}“.");
                    CatalogFolder.Check(contents);
                }
            }
            catch (MigrationException error) { throw new InvalidDataException("Záloha Archivistu: " + error.Message, error); }

            var original = CollectionSnapshot.Read(this, LivePath, token);
            return new(original.Revision, Changes(original, entries, incoming), [], [new(recoveryRoot, candidates.Sum(c => c.Seal.Length), PreviewSpaceKind.Candidate)]);

            Task<byte[]> Read(string name) => incoming[name].ReadAsync(async (file, ct) =>
            {
                if (file.Length > StrictJson.MaxBytes) throw new InvalidDataException("Soubor katalogu Archivistu překračuje limit velikosti.");
                byte[] bytes = new byte[file.Length];
                await file.ReadExactlyAsync(bytes, ct).ConfigureAwait(false);
                return bytes;
            }, token);
        }

        // The user reads whole catalogues, not files. The local list only gives the names, so a damaged one does not stop its own repair.
        private RestoreChange[] Changes(CollectionSnapshot original, IReadOnlyList<CatalogIdentity> entries, Dictionary<string, DiskRestoreCandidate> incoming)
        {
            IReadOnlyList<CatalogIdentity> local;
            try { local = set.Read(); } catch (Exception error) when (error is IOException or UnauthorizedAccessException or MigrationException) { local = []; }
            string Before(string id) => local.FirstOrDefault(e => e.Id == id)?.Name ?? id;
            var mine = original.Members.Where(m => CatalogSet.Member(m.Name) != null).GroupBy(m => CatalogSet.Member(m.Name)!.Value.Id).ToDictionary(g => g.Key, g => g.ToArray(), StringComparer.Ordinal);
            var result = new List<RestoreChange>();
            foreach (var entry in entries)
            {
                var theirs = incoming.Where(i => CatalogSet.Member(i.Key) is { } m && m.Id == entry.Id).ToArray();
                bool known = mine.TryGetValue(entry.Id, out var have);
                bool same = known && have!.Length == theirs.Length && theirs.All(t => have.Any(h => h.Name == t.Key && h.Digest == t.Value.Seal.Sha256)) && Before(entry.Id) == entry.Name;
                result.Add(new(Guid.ParseExact(entry.Id, "N"), !known ? RestoreChangeKind.Added : same ? RestoreChangeKind.Preserved : RestoreChangeKind.Changed, known ? Before(entry.Id) : null, entry.Name));
            }
            result.AddRange(mine.Keys.Where(id => entries.All(e => e.Id != id)).Select(id => new RestoreChange(Guid.ParseExact(id, "N"), RestoreChangeKind.Removed, Before(id), null)));
            return [.. result];
        }

        private static InvalidOperationException DiskOnly() => new("Archivist vyžaduje diskovou obnovu Backup V2.");
        public TargetPreview Plan(BackupComponent input, RestoreMode mode, IReadOnlyList<RestoreResolution> resolutions, PathRemapper paths) => throw DiskOnly();
        public RestoreRevision ExpectedRevision(ReadOnlyMemory<byte> candidate, Guid operationId) => throw DiskOnly();
        public long Preflight(ReadOnlyMemory<byte> candidate) => throw DiskOnly();
        public void CreateRecoveryCopy(string path) => throw DiskOnly();
        public void VerifyRecoveryCopy(string path, RestoreRevision original) => throw DiskOnly();
        public void Apply(ReadOnlyMemory<byte> candidate, RestoreRevision original, Guid operationId) => throw DiskOnly();
        public void RestoreOriginal(VerifiedRecoveryCopy? copy, RestoreRevision expected, RestoreRevision original) => throw DiskOnly();
    }
}
