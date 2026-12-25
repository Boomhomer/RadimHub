using System.Security.Cryptography;
using System.Text;
using Microsoft.Win32.SafeHandles;
using RadimHub.Storage;

namespace RadimHub.Archivist;

/// <param name="Folder">On this computer.</param>
public sealed record MediaPlanRoot(string Id, string Folder, string? Parent, int Files, long Bytes, bool Available);

/// <summary>What a backup would do, shown to the user before anything is written. A confirmation belongs to exactly this plan.</summary>
public sealed class MediaPlan
{
    internal MediaPlan(MediaRepository repository, string archivePath, ArchivedCatalogs? archive, MediaSources sources, bool full, long newBytes, int reusable, bool exact, bool needsCatalogBackup = false)
    {
        (RepositoryFolder, RepositoryId, ArchivePath, Sources, ReadEverything, NewBytes, Reusable, NewBytesExact, NeedsCatalogBackup) = (repository.Folder, repository.Id, archivePath, sources, full, newBytes, reusable, exact, needsCatalogBackup);
        CatalogBackup = archive == null ? null : new(archive.BackupId, archive.CreatedUtc, archive.Snapshot.Fingerprint, archivePath.Length > 0 ? Path.GetFileName(archivePath) : "", archivePath);
        FreeSpace = MediaPlace.Free(repository.Folder, repository.Hooks);
        string pairKey = archive == null ? "independent" : $"{archive.BackupId:N}\n{archive.Snapshot.Fingerprint}";
        Id = StrictJson.Sha256(Encoding.UTF8.GetBytes($"{RepositoryId}\n{RepositoryFolder}\n{pairKey}\n{full}\n{sources.Signature}"));
        Catalogs = [.. sources.Catalogs.Select(c => new MediaCatalogEntry(c.Id, c.Name, sources.RootOf(c), c.Links.Count, c.WithoutPath))];
        var files = sources.Files.ToLookup(f => f.Root);
        Roots = [.. sources.Roots.Select(r => new MediaPlanRoot(r.Id, r.Folder, r.Parent, files[r.Id].Count(), files[r.Id].Sum(f => f.Facts.Length), r.Problem == null))];
    }

    public string Id { get; }
    public string RepositoryFolder { get; }
    public string RepositoryId { get; }
    public string ArchivePath { get; }
    /// <summary>Paired Backup V2 catalog archive for legacy v1 plans; null for independent gallery backups (HER-142-01).</summary>
    public CatalogBackupReference? CatalogBackup { get; }
    /// <summary>True when this plan creates an independent v2 gallery snapshot without any Backup V2 catalog archive.</summary>
    public bool IsIndependent => CatalogBackup == null;
    /// <summary>Legacy HER-13-02 flag (always false for independent gallery plans).</summary>
    public bool NeedsCatalogBackup { get; }
    internal MediaSources Sources { get; }
    public bool ReadEverything { get; }
    /// <summary>The objects can be held from their verification to the end, see <see cref="MediaRepository.HoldsObjects"/>.</summary>
    public bool HoldsObjects => MediaRepository.HoldsObjects(RepositoryFolder);
    public bool Complete => Sources.Exceptions.Count == 0;
    public int Files => Sources.Files.Count;
    public long Bytes => Roots.Sum(r => r.Bytes);
    /// <summary>Files that no record names. They are backed up as well.</summary>
    public int Unpaired => Sources.Files.Count(f => !f.Linked);
    public IReadOnlyList<MediaCatalogEntry> Catalogs { get; }
    public IReadOnlyList<MediaPlanRoot> Roots { get; }
    public IReadOnlyList<MediaException> Exceptions => Sources.Exceptions;
    public IReadOnlyList<string> Excluded => Sources.Excluded;
    /// <summary>At most so many bytes will be written. It is exact when the content of every file is known.</summary>
    public long NewBytes { get; }
    public bool NewBytesExact { get; }
    /// <summary>Files whose content is in the repository already.</summary>
    public int Reusable { get; }
    public long? FreeSpace { get; }
}

/// <param name="ReadFiles">How many originals were read; the content of the others was known from the index.</param>
/// <param name="VerifiedObjects">How many objects of the repository were read whole and have the content of their name. Those stored now are among them.</param>
/// <param name="ContentVerified">
/// The content of everything in the snapshot was verified in this operation, every original and every object that it needs,
/// and no object could change between its verification and the moment when the snapshot appeared. It says nothing about later.
/// It is another thing than <see cref="MediaSnapshot.Complete"/>, which says that no file of the extent is missing. A quick
/// backup looks only at the lengths of the objects that were there already.
/// </param>
/// <param name="ContentRead">Everything was read and was right, but when <paramref name="ContentVerified"/> is false, it could not be held until the end.</param>
public sealed record MediaBackupResult(MediaSnapshot Snapshot, int NewObjects, int ReusedFiles, int ReadFiles, long SourceBytesRead, long BytesWritten, int VerifiedObjects, bool ContentVerified, bool ContentRead);

/// <summary>
/// AR-07B, mode B of R4: one snapshot of the originals of all catalogues, paired with one archive of Backup V2 by its
/// BackupId and the fingerprint of the catalogues. The order is always the same:
/// <list type="number">
/// <item><see cref="Prepare"/>: the archive is verified, the catalogues are compared with it under a short hold, the folders are listed.</item>
/// <item><see cref="Run"/>: under the lock of the repository the new contents are copied; the catalogues and the screen are free.</item>
/// <item>Under the gate and the hold again: the same fingerprint, folders, files, times and obstacles, and no journal of R3.
/// Only then the manifest appears. Otherwise there is no snapshot, only contents that the next attempt uses.</item>
/// </list>
/// Order of the locks: the repository, the gate of the host, the turn of the catalogues, the files. An outside program can
/// change a file at any time; a change that was seen refuses the backup, but it is no atomic picture of the whole disk.
/// </summary>
public static class MediaBackup
{
    private const long Reserve = 32L << 20;

    /// <summary>Verifies an archive of Backup V2 and reads the identity of its catalogues.</summary>
    public static ArchivedCatalogs ReadArchive(string path, CancellationToken token = default)
    {
        try
        {
            return ArchivedCatalogs.ReadAsync(path, token).GetAwaiter().GetResult()
                ?? throw new MigrationException("archiveWithoutArchivist", "Vybraná záloha neobsahuje katalogy Heritage. Vyberte jinou nebo vytvořte novou.");
        }
        catch (InvalidDataException error) { throw new MigrationException("archiveInvalid", "Vybraná katalogová záloha není platná: " + error.Message, error); }
        catch (Exception error) when (error is FileNotFoundException or DirectoryNotFoundException) { throw new MigrationException("archiveMissing", "Katalogová záloha na zadaném místě není.", error); }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException) { throw new MigrationException("archiveUnavailable", "Katalogovou zálohu nelze přečíst. Musí ležet na místním disku NTFS a nesmí ji používat jiný program.", error); }
    }

    /// <summary>HER-13-02: reads the current fingerprint of all catalogues under a short hold without writing anything.</summary>
    public static string CurrentFingerprint(CatalogStore store, CancellationToken token = default)
    {
        using (store.Hold(out var now, token)) return now.Fingerprint;
    }

    /// <summary>
    /// HER-142-01: prepares an independent gallery backup plan (version 2 manifest, no Backup V2 catalog archive required).
    /// Backs up only original media files of all catalogues, excluding generated thumbnails and caches.
    /// </summary>
    public static MediaPlan PrepareIndependent(CatalogStore store, string repositoryFolder, bool readEverything = false, IProgress<MediaProgress>? progress = null, CancellationToken token = default) =>
        PrepareIndependent(store, repositoryFolder, readEverything, null, progress, token);

    internal static MediaPlan PrepareIndependent(CatalogStore store, string repositoryFolder, bool readEverything, MediaHooks? hooks, IProgress<MediaProgress>? progress = null, CancellationToken token = default)
    {
        using var repository = MediaRepository.Open(repositoryFolder, hooks);
        IReadOnlyList<SourceCatalog> scope;
        using (store.Hold(out _, token))
            scope = MediaSources.Scope(store, token);
        var apart = ApartIndependent(store, repository.Folder);
        if (MediaPlace.Overlap(repository.Folder, apart[1].Folder)) throw new MigrationException("overlap", "Úložiště médií se překrývá s daty programu. Zvolte pro něj jinou složku.");
        var sources = new MediaSources(scope, apart, token, count => progress?.Report(new("Procházím složky médií", count, 0, 0, 0)));
        token.ThrowIfCancellationRequested();

        var index = new MediaIndex(store.ModuleDirectory, repository.Hooks);
        var there = repository.Inventory(token);
        var counted = new HashSet<string>(StringComparer.Ordinal);
        long bytes = 0;
        int reusable = 0;
        bool exact = true;
        foreach (var file in sources.Files)
            if (!readEverything && index.Find(Folder(sources, file), file.Path, file.Facts) is { } sha)
            {
                if (there.ContainsKey(sha)) reusable++; else if (counted.Add(sha)) bytes += file.Facts.Length;
            }
            else { exact = false; bytes += file.Facts.Length; }
        return new(repository, "", archive: null, sources, readEverything, bytes, reusable, exact);
    }

    /// <summary>
    /// HER-13-02 legacy helper: prepares a media extent preview when no matching Shell catalog archive exists yet.
    /// </summary>
    public static MediaPlan PreparePending(CatalogStore store, string repositoryFolder, bool readEverything = false, IProgress<MediaProgress>? progress = null, CancellationToken token = default)
    {
        using var repository = MediaRepository.Open(repositoryFolder);
        IReadOnlyList<SourceCatalog> scope;
        CatalogSnapshot now;
        using (store.Hold(out now, token))
            scope = MediaSources.Scope(store, token);
        ApartFolder[] apart = [new("úložiště záloh médií", repository.Folder, true), new("data programu RadimNexus", MediaPlace.Profile(store.ModuleDirectory), true)];
        if (MediaPlace.Overlap(repository.Folder, apart[1].Folder)) throw new MigrationException("overlap", "Úložiště médií se překrývá s daty programu. Zvolte pro něj jinou složku.");
        var sources = new MediaSources(scope, apart, token, count => progress?.Report(new("Procházím složky médií", count, 0, 0, 0)));
        token.ThrowIfCancellationRequested();

        var index = new MediaIndex(store.ModuleDirectory, repository.Hooks);
        var there = repository.Inventory(token);
        var counted = new HashSet<string>(StringComparer.Ordinal);
        long bytes = 0;
        int reusable = 0;
        bool exact = true;
        foreach (var file in sources.Files)
            if (!readEverything && index.Find(Folder(sources, file), file.Path, file.Facts) is { } sha)
            {
                if (there.ContainsKey(sha)) reusable++; else if (counted.Add(sha)) bytes += file.Facts.Length;
            }
            else { exact = false; bytes += file.Facts.Length; }
        var placeholder = new ArchivedCatalogs(Guid.Empty, DateTimeOffset.UtcNow, "", now);
        return new(repository, "", placeholder, sources, readEverything, bytes, reusable, exact, needsCatalogBackup: true);
    }

    public static MediaPlan Prepare(CatalogStore store, string repositoryFolder, string archivePath, bool readEverything = false, IProgress<MediaProgress>? progress = null, CancellationToken token = default) =>
        Prepare(store, repositoryFolder, archivePath, readEverything, null, progress, token);

    internal static MediaPlan Prepare(CatalogStore store, string repositoryFolder, string archivePath, bool readEverything, MediaHooks? hooks, IProgress<MediaProgress>? progress = null, CancellationToken token = default)
    {
        archivePath = Path.GetFullPath(archivePath);
        progress?.Report(new("Ověřuji katalogovou zálohu", 0, 0, 0, 0));
        var archive = ReadArchive(archivePath, token);
        using var repository = MediaRepository.Open(repositoryFolder, hooks);
        IReadOnlyList<SourceCatalog> scope;
        using (store.Hold(out var now, token))
        {
            if (now.Fingerprint != archive.Snapshot.Fingerprint) throw new MigrationException("notPaired", "Katalogy se od vybrané zálohy liší. Vytvořte novou katalogovou zálohu, jinak by obrázky nepatřily ke správnému stavu katalogu.");
            scope = MediaSources.Scope(store, token);
        }
        var apart = Apart(store, repository.Folder, archivePath);
        if (MediaPlace.Overlap(repository.Folder, apart[1].Folder)) throw new MigrationException("overlap", "Úložiště médií se překrývá s daty programu. Zvolte pro něj jinou složku.");
        if (MediaPlace.Holds(repository.Folder, apart[2].Folder)) throw new MigrationException("overlap", "Katalogová záloha leží uvnitř úložiště médií. Uložte ji jinam.");
        var sources = new MediaSources(scope, apart, token, count => progress?.Report(new("Procházím složky médií", count, 0, 0, 0)));
        token.ThrowIfCancellationRequested();

        var index = new MediaIndex(store.ModuleDirectory, repository.Hooks);
        var there = repository.Inventory(token);
        var counted = new HashSet<string>(StringComparer.Ordinal);
        long bytes = 0;
        int reusable = 0;
        bool exact = true;
        foreach (var file in sources.Files)
            if (!readEverything && index.Find(Folder(sources, file), file.Path, file.Facts) is { } sha)
            {
                if (there.ContainsKey(sha)) reusable++; else if (counted.Add(sha)) bytes += file.Facts.Length;
            }
            else { exact = false; bytes += file.Facts.Length; }
        return new(repository, archivePath, archive, sources, readEverything, bytes, reusable, exact);
    }

    private static ApartFolder[] ApartIndependent(CatalogStore store, string repository) =>
        [new("úložiště záloh médií", repository, true), new("data programu RadimNexus", MediaPlace.Profile(store.ModuleDirectory), true)];

    private static ApartFolder[] Apart(CatalogStore store, string repository, string archive) =>
        [new("úložiště záloh médií", repository, true), new("data programu RadimNexus", MediaPlace.Profile(store.ModuleDirectory), true), new("složka s katalogovou zálohou", Path.GetDirectoryName(archive)!, false)];

    private static string Folder(MediaSources sources, SourceFile file) => sources.Roots.First(r => r.Id == file.Root).Folder;

    /// <param name="confirmedPlanId">The plan that the user saw.</param>
    /// <param name="acceptIncomplete">The user confirmed the obstacles that the plan names. No others are accepted by it.</param>
    public static MediaBackupResult Run(CatalogStore store, MediaPlan plan, string confirmedPlanId, bool acceptIncomplete, IProgress<MediaProgress>? progress = null, CancellationToken token = default) =>
        Run(store, plan, confirmedPlanId, acceptIncomplete, null, progress, token);

    internal static MediaBackupResult Run(CatalogStore store, MediaPlan plan, string confirmedPlanId, bool acceptIncomplete, MediaHooks? hooks, IProgress<MediaProgress>? progress = null, CancellationToken token = default)
    {
        if (plan.NeedsCatalogBackup) throw new MigrationException("notPaired", "Nejprve je potřeba vytvořit katalogovou zálohu v RadimNexusu.");
        if (confirmedPlanId != plan.Id) throw new MigrationException("planMismatch", "Potvrzený náhled nesouhlasí. Připravte ho znovu.");
        if (!plan.Complete && !acceptIncomplete) throw new MigrationException("incomplete", "Záloha by nebyla úplná. Odstraňte překážky z náhledu, nebo neúplnou zálohu výslovně potvrďte.");
        if (!plan.Complete && plan.Files == 0) throw new MigrationException("nothingToBackUp", "Není dostupný žádný originál, takže není co zálohovat.");
        using var repository = MediaRepository.Open(plan.RepositoryFolder, hooks);
        if (repository.Id != plan.RepositoryId) throw new MigrationException("repositoryChanged", "Ve složce je teď jiné úložiště médií než v náhledu. Připravte náhled znovu.");
        string operation = Guid.NewGuid().ToString("N");
        // The lock comes before the note: its owner takes every other noted operation of this profile for an interrupted one.
        var held = RepositoryLock.Enter(repository, operation);
        try
        {
            // Nothing of this operation may lie in the repository without a note on the disk: only by it a later backup knows its own files.
            if (!store.Local.NoteMediaOperation(repository.Id, operation))
                throw new MigrationException("settingsFailed", "Záloha médií nezačala: na tento počítač se nepodařilo zapsat záznam o jejím zahájení. Zkontrolujte místo na disku a přístup ke složce s daty programu. V úložišti ani v dřívějších zálohách se nic nezměnilo.");
            foreach (string interrupted in store.Local.MediaOperations(repository.Id)) if (held.RemoveUnfinished(interrupted)) store.Local.ForgetMediaOperation(interrupted);
            using var copying = new Copying(store, repository, held, plan, progress, token);
            return copying.Run();
        }
        catch (MigrationException error) when (error.Data[MediaRepository.ObjectKey] != null) { throw Noted(store, repository.Id, error); }
        finally
        {
            held.Dispose();
            if (repository.IsCleared(operation)) store.Local.ForgetMediaOperation(operation); // after a lost connection it stays noted
        }
    }

    /// <summary>A defect that was met must not be forgotten: the state of the repository stays bad until a complete check finds it healthy.</summary>
    /// <returns>What to tell the user. When the note could not be written, it says so.</returns>
    internal static MigrationException Noted(CatalogStore store, string repository, MigrationException error)
    {
        if (error.Data[MediaRepository.ObjectKey] is not string sha) return error;
        var known = store.Local.MediaCheck(repository);
        if (store.Local.SetMediaCheck(repository, new(DateTime.UtcNow, false, [.. (known?.Damaged ?? []).Append(sha).Distinct(StringComparer.Ordinal)]))) return error;
        return new(error.Code, error.Message + " Tenhle nález se nepodařilo uložit na tento počítač, proto potom spusťte Ověřit úložiště.", error);
    }

    /// <summary>A complete check whose result is remembered for this profile. See <see cref="MediaRepository.Verify"/>.</summary>
    public static RepositoryCheck Verify(CatalogStore store, string repositoryFolder, IProgress<MediaProgress>? progress = null, CancellationToken token = default)
    {
        using var repository = MediaRepository.Open(repositoryFolder);
        var check = repository.Verify(progress, token);
        store.Local.SetMediaCheck(repository.Id, new(check.AtUtc.UtcDateTime, check.Healthy, [.. check.Damaged.Select(d => d.Sha256)]));
        return check;
    }

    private sealed class Copying(CatalogStore store, MediaRepository repository, RepositoryLock held, MediaPlan plan, IProgress<MediaProgress>? progress, CancellationToken token) : IDisposable
    {
        private readonly byte[] _buffer = new byte[1 << 20];
        private readonly Dictionary<string, MediaRoot> _roots = new(StringComparer.Ordinal);
        private readonly Dictionary<string, SafeFileHandle> _prefixes = new(StringComparer.Ordinal);
        private readonly MediaIndex _index = new(store.ModuleDirectory, repository.Hooks);
        private readonly HashSet<string> _suspicious = new(StringComparer.Ordinal);
        private readonly HashSet<long> _lengths = [];
        private readonly Dictionary<string, FileFacts> _verified = new(StringComparer.Ordinal); // objects whose content was read in this operation, as they were then
        private readonly Dictionary<string, FileStream> _objects = new(StringComparer.Ordinal); // those of them that have been open since then, see Keep
        private bool _holding = plan.ReadEverything && MediaRepository.HoldsObjects(repository.Folder);
        private Dictionary<string, long> _there = [];
        private int _done, _new, _reused, _read;
        private long _bytes, _sourceRead, _written;

        internal MediaBackupResult Run()
        {
            try
            {
                _there = repository.Inventory(token);
                foreach (long length in _there.Values) _lengths.Add(length);
                if (store.Local.MediaCheck(repository.Id) is { } check) _suspicious.UnionWith(check.Damaged);
                foreach (var root in plan.Sources.Roots.Where(r => r.Problem == null))
                    try { _roots[root.Id] = MediaRoot.Open(root.Folder); }
                    catch (Exception error) when (error is IOException or UnauthorizedAccessException) { throw Changed("složka médií už není dostupná", error); }
                var files = new List<MediaFileEntry>(plan.Files);
                foreach (var file in plan.Sources.Files)
                {
                    token.ThrowIfCancellationRequested();
                    string sha = Take(file);
                    files.Add(new(file.Root, file.Path, file.Facts.Length, sha, DateTime.FromFileTimeUtc(file.Facts.Modified)));
                    _done++;
                    Report(Phase);
                }
                return new(Finish(files), _new, _reused, _read, _sourceRead, _written, _verified.Count, plan.ReadEverything && _holding, plan.ReadEverything);
            }
            finally
            {
                var kept = plan.Sources.Files.ToLookup(f => f.Root, f => f.Path);
                foreach (var root in plan.Sources.Roots.Where(r => r.Problem == null)) _index.Keep(root.Folder, kept[root.Id].ToHashSet(StringComparer.Ordinal));
                _index.Save(); // what was read is true also when the backup did not end
            }
        }

        private string Phase => plan.ReadEverything ? "Zálohuji a ověřuji obsah" : "Zálohuji originály";
        private void Report(string phase) => progress?.Report(new(phase, _done, plan.Files, _bytes, plan.Bytes, _reused));

        /// <summary>Makes sure that the content of one original is in the repository and returns its digest.</summary>
        private string Take(SourceFile file)
        {
            string folder = Folder(plan.Sources, file);
            long before = _bytes;
            if (!plan.ReadEverything && _index.Find(folder, file.Path, file.Facts) is { } known && IsThere(known, file.Facts.Length))
            {
                _reused++;
                _bytes += file.Facts.Length;
                return known;
            }
            _read++;
            var readAt = repository.Hooks.UtcNow;
            // A length that no object has can only be a new content, so it is copied by the first reading. Otherwise it is read
            // first and copied only when it is really new; a renamed file is never written again.
            string? sha = _lengths.Contains(file.Facts.Length) ? Read(file, null) : null;
            if (sha != null && IsThere(sha, file.Facts.Length)) _reused++;
            else
            {
                _bytes = before;
                sha = Store(file);
            }
            _bytes = before + file.Facts.Length;
            _index.Remember(folder, file.Path, file.Facts, sha, readAt);
            return sha;
        }

        /// <summary>
        /// The quick check: an ordinary file of the right length at the right place. One that was found damaged before is read
        /// whole, and the complete reading does so with each object once.
        /// </summary>
        private bool IsThere(string sha, long length)
        {
            if (!_there.TryGetValue(sha, out long stored))
                return FileHandle.Look(repository.ObjectPath(sha)) switch
                {
                    Standing.Missing => false,
                    Standing.Unknown => throw MediaPlace.Failure(new IOException(), "Úložiště médií není dostupné"),
                    _ => throw MediaRepository.DamagedObjectFound(sha, "unreadable") // a link or a folder in its place
                };
            if (stored != length) throw MediaRepository.DamagedObjectFound(sha, "length");
            if (_suspicious.Contains(sha) || plan.ReadEverything) VerifyObject(sha, length);
            return true;
        }

        /// <summary>Reads an object whole unless it was read in this operation already. A damaged one ends the backup and stays as it is.</summary>
        private void VerifyObject(string sha, long length)
        {
            if (_verified.ContainsKey(sha)) return;
            repository.Hooks.At("verifyObject", sha);
            string? damage;
            FileStream? file;
            try { damage = repository.Damage(sha, length, _buffer, token, out file); }
            catch (IOException error) { throw MediaPlace.Failure(error, "Ověření uložených objektů se přerušilo"); }
            if (damage != null) throw MediaRepository.DamagedObjectFound(sha, damage);
            Keep(sha, file!);
        }

        /// <summary>
        /// A complete backup does not close an object that it has verified before the snapshot exists. Nobody else can write,
        /// delete or exchange it until then, so what the snapshot names is what was verified. Where the holding proves nothing,
        /// or when there would be too many open files, only the facts are kept and the result does not call itself verified.
        /// </summary>
        private void Keep(string sha, FileStream file)
        {
            try { _verified[sha] = FileHandle.Facts(file.SafeFileHandle); }
            catch { file.Dispose(); throw; }
            if (_objects.Count >= repository.Hooks.MostHeld) _holding = false;
            if (_holding) _objects[sha] = file; else file.Dispose();
        }

        /// <summary>One that is held open is asked through its handle: it still stands at its place and nothing about it has changed.</summary>
        private bool IsHeld(string sha, long length)
        {
            if (!_objects.TryGetValue(sha, out var file)) return false;
            try
            {
                FileHandle.RequireFile(file.SafeFileHandle, repository.ObjectPath(sha));
                if (FileHandle.Facts(file.SafeFileHandle) is var now && now == _verified[sha]) return true;
                if (MediaRepository.Damage(file, sha, length, _buffer, token) is { } damage) throw MediaRepository.DamagedObjectFound(sha, damage);
                _verified[sha] = now;
                return true;
            }
            catch (PathRefusedException) { throw MediaRepository.DamagedObjectFound(sha, "unreadable"); }
            catch (IOException error) { throw MediaPlace.Failure(error, "Ověření uložených objektů se přerušilo"); }
        }

        /// <summary>What was verified at the beginning of a long backup has to be the same at its end. One that is not held and changed is read again.</summary>
        private void VerifyAgain(IEnumerable<(string Sha, long Length)> objects)
        {
            foreach (var (sha, length) in objects)
            {
                token.ThrowIfCancellationRequested();
                if (IsHeld(sha, length)) continue;
                FileFacts? now;
                try { now = repository.ObjectFacts(sha); } catch (IOException error) { throw MediaPlace.Failure(error, "Ověření uložených objektů se přerušilo"); }
                if (_verified.TryGetValue(sha, out var then) && now == then) continue;
                _verified.Remove(sha);
                VerifyObject(sha, length);
            }
        }

        /// <summary>Reads an original while nobody can write it. One that is not exactly that of the plan, before or after, ends the backup.</summary>
        private string Read(SourceFile file, Action<int>? write)
        {
            try
            {
                using var input = _roots[file.Root].OpenRead(file.Path);
                if (FileHandle.Facts(input.SafeFileHandle) != file.Facts) throw Changed($"změnil se soubor „{file.Path}“");
                using var hash = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
                long length = 0;
                for (int count; (count = input.Read(_buffer)) > 0; length += count)
                {
                    token.ThrowIfCancellationRequested();
                    hash.AppendData(_buffer, 0, count);
                    write?.Invoke(count);
                    _sourceRead += count;
                    _bytes += count;
                    Report(write == null ? "Čtu originály" : Phase);
                }
                repository.Hooks.At("read", file.Path);
                if (length != file.Facts.Length || FileHandle.Facts(input.SafeFileHandle) != file.Facts) throw Changed($"změnil se soubor „{file.Path}“");
                return Convert.ToHexStringLower(hash.GetHashAndReset());
            }
            // The failures of the writing come as another exception, so this is the original.
            catch (Exception error) when (error is IOException or UnauthorizedAccessException) { throw Changed($"soubor „{file.Path}“ nejde přečíst", error); }
        }

        private sealed class WriteFailure(Exception inner) : Exception("", inner);

        /// <summary>Copies an original into a file of its own, reads it back and gives it its final name. An existing object is never replaced.</summary>
        private string Store(SourceFile file)
        {
            if (MediaPlace.Free(repository.Folder, repository.Hooks) is { } free && free < file.Facts.Length + Reserve)
                throw new MigrationException("noSpace", "V úložišti médií není dost volného místa. Záloha nevznikla, předchozí zálohy zůstaly beze změny.");
            string staging = "";
            FileStream? output = null;
            bool published = false;
            try
            {
                staging = held.Temporary();
                output = new(FileHandle.Create(staging), FileAccess.ReadWrite, 1);
                repository.Hooks.At("object", staging);
                string sha = Read(file, count =>
                {
                    try { repository.Hooks.At("write", staging); output.Write(_buffer, 0, count); _written += count; }
                    catch (Exception error) when (error is IOException or UnauthorizedAccessException) { throw new WriteFailure(error); }
                });
                repository.Hooks.At("written", staging);
                output.Flush(true);
                output.Position = 0;
                using (var hash = IncrementalHash.CreateHash(HashAlgorithmName.SHA256))
                {
                    long length = 0;
                    for (int count; (count = output.Read(_buffer)) > 0; length += count) { token.ThrowIfCancellationRequested(); hash.AppendData(_buffer, 0, count); }
                    if (length != file.Facts.Length || Convert.ToHexStringLower(hash.GetHashAndReset()) != sha) throw new MigrationException("stagingDamaged", "Zapsaný objekt nesouhlasí s originálem, úložiště nezapisuje spolehlivě. Záloha nevznikla.");
                }
                if (IsThere(sha, file.Facts.Length)) { _reused++; return sha; }
                Prefix(sha);
                repository.Hooks.At("publishObject", sha);
                held.Require(repository);
                TransientFileSystem.Run(() => FileHandle.Rename(output.SafeFileHandle, repository.ObjectPath(sha)));
                published = true;
                repository.Hooks.At("objectPublished", sha);
                _there[sha] = file.Facts.Length;
                _lengths.Add(file.Facts.Length);
                _new++;
                if (plan.ReadEverything) // it was read back above, through the handle that nobody else has had
                {
                    var stored = output;
                    output = null;
                    Keep(sha, stored);
                }
                return sha;
            }
            catch (WriteFailure error) { throw MediaPlace.Failure(error.InnerException!, "Do úložiště médií se nepodařilo zapsat, záloha nevznikla"); }
            catch (Exception error) when (error is IOException or UnauthorizedAccessException) { throw MediaPlace.Failure(error, "Do úložiště médií se nepodařilo zapsat, záloha nevznikla"); }
            finally
            {
                if (output != null)
                {
                    if (!published) try { if (FileHandle.IsAt(output.SafeFileHandle, staging) != false) FileHandle.MarkDeleted(output.SafeFileHandle); } catch (Exception error) when (error is IOException or ObjectDisposedException) { }
                    try { output.Dispose(); } catch (IOException) { }
                }
            }
        }

        private void Prefix(string sha)
        {
            if (_prefixes.ContainsKey(sha[..2])) return;
            string folder = Path.GetDirectoryName(repository.ObjectPath(sha))!;
            Directory.CreateDirectory(folder);
            _prefixes[sha[..2]] = FileHandle.Folder(folder); // and kept, so it cannot be exchanged for a link
        }

        /// <summary>Everything once more as it is now, and the manifest in the same hold.</summary>
        private MediaSnapshot Finish(List<MediaFileEntry> files)
        {
            Report("Kontroluji, že se nic nezměnilo");
            repository.Hooks.At("finish", "");
            if (plan.CatalogBackup is { } paired && !paired.Matches(ReadArchive(plan.ArchivePath, token)))
                throw new MigrationException("notPaired", "Soubor katalogové zálohy se během zálohování vyměnil. Záloha médií nevznikla, připravte náhled znovu.");
            var there = repository.Inventory(token);
            foreach (var file in files) if (!there.TryGetValue(file.Sha256, out long length) || length != file.Length) throw MediaRepository.DamagedObjectFound(file.Sha256, there.ContainsKey(file.Sha256) ? "length" : "missing");
            if (plan.ReadEverything) VerifyAgain(files.Select(f => (f.Sha256, f.Length)).DistinctBy(f => f.Sha256));
            var snapshot = new MediaSnapshot(Guid.NewGuid().ToString("N"), repository.Id, DateTimeOffset.UtcNow, plan.CatalogBackup, plan.Catalogs,
                plan.Sources.Roots.Select(r => new MediaRootEntry(r.Id, Label(r.Folder), r.Parent, r.Below)), files, plan.Exceptions);
            using (store.Hold(out var now, token))
            {
                if (plan.CatalogBackup is { } pairedAgain && now.Fingerprint != pairedAgain.Fingerprint)
                    throw new MigrationException("catalogsChanged", "Katalogy se během zálohy změnily, proto záloha médií nevznikla. Zkopírované obrázky zůstaly v úložišti a příště se nekopírují. Vytvořte novou katalogovou zálohu a spusťte zálohu médií znovu.");
                var apart = plan.IsIndependent ? ApartIndependent(store, repository.Folder) : Apart(store, repository.Folder, plan.ArchivePath);
                var sources = new MediaSources([.. plan.Sources.Catalogs.Select(c => c with { Folder = store.Local.MediaFolder(c.Id) })], apart, token);
                if (sources.Signature != plan.Sources.Signature) throw Changed(plan.Sources.Difference(sources));
                repository.Hooks.At("manifest", "");
                token.ThrowIfCancellationRequested(); // the last moment when a cancellation can still prevent the snapshot
                return repository.Add(held, snapshot);
            }
        }

        private static string Label(string folder) => Path.GetFileName(folder) is { Length: > 0 } name ? name : "Disk " + folder[..1];
        private static MigrationException Changed(string what, Exception? inner = null) => new("sourceChanged", $"Zdroje se během zálohy změnily: {what}. Záloha médií nevznikla, připravte nový náhled. Co se už zkopírovalo, se příště nekopíruje.", inner);

        public void Dispose()
        {
            foreach (var file in _objects.Values) try { file.Dispose(); } catch (IOException) { }
            foreach (var root in _roots.Values) root.Dispose();
            foreach (var prefix in _prefixes.Values) prefix.Dispose();
        }
    }
}
