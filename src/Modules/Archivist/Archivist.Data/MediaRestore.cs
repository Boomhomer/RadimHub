using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json.Nodes;
using Microsoft.Win32.SafeHandles;
using RadimHub.Storage;

namespace RadimHub.Archivist;

/// <summary>A new empty folder for one tree of the snapshot.</summary>
public sealed record RestoreTarget(string Root, string Label, string Folder, int Files, long Bytes);

/// <param name="Free">Null when nobody says how much space there is.</param>
public sealed record RestoreSpace(string Drive, long Needed, long? Free) { public bool IsShort => Free is { } free && free < Needed; }

/// <summary>What a restore would do, shown before anything is written. A confirmation belongs to exactly this plan.</summary>
public sealed class MediaRestorePlan
{
    internal MediaRestorePlan(string repositoryFolder, MediaSnapshot snapshot, IReadOnlyList<RestoreTarget> targets, IReadOnlyDictionary<string, (uint, ulong)> identities, IReadOnlyList<RestoreSpace> space, string? archive)
    {
        (RepositoryFolder, Snapshot, Targets, Identities, Space, ArchivePath) = (repositoryFolder, snapshot, targets, identities, space, archive);
        var text = new StringBuilder("media restore 1\n").Append(CultureInfo.InvariantCulture, $"{snapshot.RepositoryId}\t{snapshot.Id}\t{repositoryFolder}\t{archive}\n");
        foreach (var target in targets) text.Append(CultureInfo.InvariantCulture, $"{target.Root}\t{target.Folder}\t{identities[target.Root]}\n");
        Id = StrictJson.Sha256(Encoding.UTF8.GetBytes(text.ToString()));
    }

    public string Id { get; }
    public string RepositoryFolder { get; }
    public MediaSnapshot Snapshot { get; }
    public IReadOnlyList<RestoreTarget> Targets { get; }
    internal IReadOnlyDictionary<string, (uint, ulong)> Identities { get; }
    /// <summary>What each drive needs and has. Targets on one drive are added up.</summary>
    public IReadOnlyList<RestoreSpace> Space { get; }
    /// <summary>The free space of some target is not known, so the user has to confirm that it is enough.</summary>
    public bool SpaceUnknown => Space.Any(s => s.Free == null);
    /// <summary>The verified archive with the matching catalogues. Null for a restore of the media alone.</summary>
    public string? ArchivePath { get; }
    public bool Coordinated => ArchivePath != null;
}

/// <param name="InexactTimes">Files whose content is right, but the drive did not keep the original time exactly.</param>
/// <param name="Foreign">What else appeared in the targets meanwhile. It was neither restored nor touched.</param>
public sealed record MediaRestoreResult(MediaSnapshot Snapshot, IReadOnlyList<RestoreTarget> Targets, int Files, long Bytes, int InexactTimes, IReadOnlyList<string> Foreign, bool Coordinated);

public enum MediaRestoreStage
{
    /// <summary>Files are being written into working folders, nothing has its final place yet.</summary>
    Writing,
    /// <summary>All files are written and checked, a part of them may have its final place.</summary>
    Publishing,
    /// <summary>The media are restored and wait until the matching catalogues are restored and the folders are confirmed.</summary>
    Restored
}

/// <summary>A restore of this profile that did not end, or the first half of a coordinated one.</summary>
public sealed record PendingMediaRestore(string Operation, MediaRestoreStage Stage, string RepositoryFolder, string RepositoryId, string SnapshotId, DateTimeOffset SnapshotUtc, string? ArchivePath, IReadOnlyDictionary<string, string> Targets)
{
    public bool Coordinated => ArchivePath != null;

    internal static PendingMediaRestore? Read(JsonObject? note)
    {
        if (note?["targets"] is not JsonObject targets || StrictJson.Text(note["operation"]) is not { } operation || !CatalogSet.IsId(operation) || !Enum.TryParse(StrictJson.Text(note["stage"]), out MediaRestoreStage stage) || !Enum.IsDefined(stage)
            || StrictJson.Text(note["repository"]) is not { } folder || !Path.IsPathFullyQualified(folder) || StrictJson.Text(note["repositoryId"]) is not { } id || StrictJson.Text(note["snapshot"]) is not { } snapshot || !CatalogSet.IsId(snapshot)
            || MediaSnapshot.Time(StrictJson.Text(note["snapshotUtc"])) is not { } created) return null;
        var folders = targets.ToDictionary(t => t.Key, t => StrictJson.Text(t.Value) ?? "", StringComparer.Ordinal);
        return folders.Values.All(Path.IsPathFullyQualified) ? new(operation, stage, folder, id, snapshot, created, StrictJson.Text(note["archive"]), folders) : null;
    }

    internal JsonObject Write() => new()
    {
        ["operation"] = Operation, ["stage"] = Stage.ToString(), ["repository"] = RepositoryFolder, ["repositoryId"] = RepositoryId, ["snapshot"] = SnapshotId, ["snapshotUtc"] = MediaSnapshot.Time(SnapshotUtc.UtcDateTime),
        ["archive"] = ArchivePath, ["targets"] = new JsonObject(Targets.Select(t => KeyValuePair.Create(t.Key, (JsonNode?)t.Value)))
    };
}

/// <param name="Published">Targets where a part of the files already has its final place. They stay, with a text that says so.</param>
/// <param name="Left">What is not from the restore and lies in a working folder. It stays.</param>
public sealed record RestoreCleanup(IReadOnlyList<string> Published, IReadOnlyList<string> Left);

/// <summary>
/// AR-07B, B-06: restores one whole snapshot into new empty folders. Nothing is ever overwritten and no folder in use is
/// touched. Every file is written into a working folder inside its target, its content is compared with the SHA-256 of the
/// manifest both as it was read and as it was written, and only when all files of all targets are ready they are moved to
/// their places. More folders cannot be changed in one step; therefore the stage is noted on this computer and an
/// interrupted restore can be finished or cleaned up. The working folder disappears last, so a target that has one is not done.
/// </summary>
public static class MediaRestore
{
    internal const string WorkPrefix = ".radimnexus-obnova-", ContentName = "content", ManifestName = "snapshot.json";
    public const string UnfinishedName = "OBNOVA NENÍ ÚPLNÁ.txt";
    private const long Reserve = 32L << 20, Cluster = 4096;

    /// <summary>Null when no restore waits for anything.</summary>
    public static PendingMediaRestore? Pending(CatalogStore store) => PendingMediaRestore.Read(store.Local.MediaRestore);

    /// <param name="targets">A folder for each of <see cref="MediaSnapshot.Trees"/> by its ID.</param>
    /// <param name="archivePath">An archive of Backup V2 for a coordinated restore, null for the media alone.</param>
    public static MediaRestorePlan Prepare(CatalogStore store, string repositoryFolder, string snapshotId, IReadOnlyDictionary<string, string> targets, string? archivePath, CancellationToken token = default) =>
        Prepare(store, repositoryFolder, snapshotId, targets, archivePath, null, token);

    internal static MediaRestorePlan Prepare(CatalogStore store, string repositoryFolder, string snapshotId, IReadOnlyDictionary<string, string> targets, string? archivePath, MediaHooks? hooks, CancellationToken token = default)
    {
        if (Pending(store) != null) throw new MigrationException("restorePending", "Předchozí obnova médií ještě není uzavřená. Nejdřív ji v Nastavení dokončete, ukliďte nebo připojte.");
        using var repository = MediaRepository.Open(repositoryFolder, hooks);
        var snapshot = repository.Snapshot(snapshotId);
        if (archivePath != null) RequireCoordinated(store, snapshot, archivePath = Path.GetFullPath(archivePath), token);
        var there = repository.Inventory(token);
        foreach (var (sha, length) in snapshot.Objects())
            if (!there.TryGetValue(sha, out long stored) || stored != length)
            {
                var error = MediaRepository.DamagedObjectFound(sha, there.ContainsKey(sha) ? "length" : "missing");
                MediaBackup.NoteDamage(store, repository.Id, error);
                throw error;
            }

        var files = snapshot.Files.ToLookup(f => snapshot.Place(f.Root).Tree);
        var chosen = new List<RestoreTarget>();
        var identities = new Dictionary<string, (uint Volume, ulong File)>(StringComparer.Ordinal);
        var trees = snapshot.Trees.ToArray();
        if (targets.Count != trees.Length || trees.Any(t => !targets.ContainsKey(t.Id))) throw new MigrationException("targetMissing", "Pro každou zálohovanou složku vyberte novou prázdnou složku.");
        var apart = new List<(string Name, string Folder)> { ("úložiště záloh médií", repository.Folder), ("data programu RadimNexus", MediaPlace.Profile(store.ModuleDirectory)) };
        apart.AddRange(store.Local.MediaFolders.Select(f => ("složka médií, kterou teď používá katalog", f)));
        foreach (var tree in trees)
        {
            token.ThrowIfCancellationRequested();
            string folder = Target(tree, targets[tree.Id]);
            if (Directory.EnumerateFileSystemEntries(folder).Any()) throw new MigrationException("targetNotEmpty", $"Složka pro „{tree.Label}“ není prázdná. Obnova nikdy nic nepřepisuje, vyberte novou prázdnou složku.");
            foreach (var (name, other) in apart) if (MediaPlace.Overlap(folder, other)) throw new MigrationException("overlap", $"Složka pro „{tree.Label}“ se překrývá s jiným místem: {name}. Vyberte jinou.");
            apart.Add(($"cíl pro „{tree.Label}“", folder));
            identities[tree.Id] = FileHandle.FolderIdentity(folder);
            chosen.Add(new(tree.Id, tree.Label, folder, files[tree.Id].Count(), files[tree.Id].Sum(f => f.Length)));
        }
        var space = chosen.GroupBy(t => identities[t.Root].Volume).Select(g => new RestoreSpace(Path.GetPathRoot(g.First().Folder)!, Reserve + g.Sum(t => files[t.Root].Sum(f => (f.Length + Cluster - 1) / Cluster * Cluster + Cluster)), MediaPlace.Free(g.First().Folder, repository.Hooks))).ToArray();
        if (space.FirstOrDefault(s => s.IsShort) is { } little) throw new MigrationException("noSpace", $"Na disku {little.Drive} není dost místa: obnova potřebuje {Size(little.Needed)}, volných je {Size(little.Free!.Value)}. Nic se nezapsalo.");
        return new(repository.Folder, snapshot, chosen, identities, space, archivePath);
    }

    private static string Size(long bytes) => (bytes / 1048576.0).ToString("N0", CultureInfo.GetCultureInfo("cs-CZ")) + " MB";

    private static string Target(MediaRootEntry tree, string folder)
    {
        try { return MediaPlace.Target(folder); }
        catch (PathRefusedException error) { throw new MigrationException("targetRefused", $"Složku pro „{tree.Label}“ nejde použít. Musí být přímo na pevném disku tohoto počítače, ne v síti, na přenosném disku ani za odkazem.", error); }
        catch (FileNotFoundException error) { throw new MigrationException("targetMissing", $"Složka pro „{tree.Label}“ neexistuje.", error); }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException or ArgumentException or NotSupportedException) { throw new MigrationException("targetRefused", $"Ke složce pro „{tree.Label}“ není přístup.", error); }
    }

    /// <summary>The media belong to the archive only by its BackupId and fingerprint, they are complete, and no rename waits for its recovery.</summary>
    private static void RequireCoordinated(CatalogStore store, MediaSnapshot snapshot, string archivePath, CancellationToken token)
    {
        if (!snapshot.Complete) throw new MigrationException("incomplete", "Tahle záloha médií není úplná, proto z ní nejde obnovit katalogy a obrázky společně. Obrázky obnovte samostatně, nebo vyberte úplnou zálohu.");
        if (!snapshot.CatalogBackup.Matches(MediaBackup.ReadArchive(archivePath, token))) throw new MigrationException("notPaired", "Vybraná katalogová záloha k těmto obrázkům nepatří. Vyberte tu, se kterou záloha médií vznikla.");
        try { PendingRenames.RequireNone(store.Set); }
        catch (PendingRenameException error) { throw new MigrationException("pendingRename", error.Message, error); }
    }

    /// <param name="acceptUnknownSpace">The user confirmed that there is enough space where nobody can say it.</param>
    public static MediaRestoreResult Run(CatalogStore store, MediaRestorePlan plan, string confirmedPlanId, bool acceptUnknownSpace, IProgress<MediaProgress>? progress = null, CancellationToken token = default) =>
        Run(store, plan, confirmedPlanId, acceptUnknownSpace, null, progress, token);

    internal static MediaRestoreResult Run(CatalogStore store, MediaRestorePlan plan, string confirmedPlanId, bool acceptUnknownSpace, MediaHooks? hooks, IProgress<MediaProgress>? progress = null, CancellationToken token = default)
    {
        if (confirmedPlanId != plan.Id) throw new MigrationException("planMismatch", "Potvrzený náhled nesouhlasí. Připravte ho znovu.");
        if (plan.SpaceUnknown && !acceptUnknownSpace) throw new MigrationException("spaceUnknown", "U některé cílové složky nejde zjistit volné místo. Potvrďte, že ho je dost, nebo vyberte jinou.");
        // Everything once more as it is now: the snapshot, the archive, the targets and the space.
        var now = Prepare(store, plan.RepositoryFolder, plan.Snapshot.Id, plan.Targets.ToDictionary(t => t.Root, t => t.Folder), plan.ArchivePath, hooks, token);
        if (now.Id != plan.Id) throw new MigrationException("targetChanged", "Úložiště nebo některá cílová složka se od náhledu vyměnila. Nic se nezapsalo, připravte náhled znovu.");
        var pending = new PendingMediaRestore(Guid.NewGuid().ToString("N"), MediaRestoreStage.Writing, plan.RepositoryFolder, plan.Snapshot.RepositoryId, plan.Snapshot.Id, plan.Snapshot.CreatedUtc, plan.ArchivePath, plan.Targets.ToDictionary(t => t.Root, t => t.Folder, StringComparer.Ordinal));
        if (!store.Local.SetMediaRestore(pending.Write())) throw new MigrationException("settingsFailed", "Obnova nezačala, protože se její stav nepodařilo zapsat na tento počítač.");
        return Write(store, pending, plan.Identities, hooks, progress, token);
    }

    /// <summary>Goes on with a restore that was interrupted. What is already written is checked by its content and not written again.</summary>
    public static MediaRestoreResult Finish(CatalogStore store, IProgress<MediaProgress>? progress = null, CancellationToken token = default) => Finish(store, null, progress, token);

    internal static MediaRestoreResult Finish(CatalogStore store, MediaHooks? hooks, IProgress<MediaProgress>? progress = null, CancellationToken token = default) =>
        Pending(store) is { Stage: not MediaRestoreStage.Restored } pending ? Write(store, pending, null, hooks, progress, token) : throw new MigrationException("nothingToFinish", "Žádná obnova médií nečeká na dokončení.");

    private static MediaRestoreResult Write(CatalogStore store, PendingMediaRestore pending, IReadOnlyDictionary<string, (uint, ulong)>? identities, MediaHooks? hooks, IProgress<MediaProgress>? progress, CancellationToken token)
    {
        bool fresh = identities != null;
        try
        {
            using var repository = MediaRepository.Open(pending.RepositoryFolder, hooks);
            if (repository.Id != pending.RepositoryId) throw new MigrationException("repositoryChanged", "Ve složce je teď jiné úložiště médií. Připojte to původní.");
            using var writing = new Writing(store, repository, pending, identities, progress, token);
            try { return writing.Run(); }
            catch (MigrationException error) { MediaBackup.NoteDamage(store, repository.Id, error); throw; }
            finally { fresh &= !writing.Wrote; }
        }
        catch (Exception error) // no filter: it would be asked before the inner blocks have ended
        {
            // Nothing has its final place yet, so after a cancellation the targets are again what they were. Any other failure
            // keeps what was written, unless it came before the first file.
            if (fresh || error is OperationCanceledException && pending.Stage == MediaRestoreStage.Writing)
                try { CleanUp(store); } catch (MigrationException) { } // then it stays noted and the user can repeat it
            if (error is IOException or UnauthorizedAccessException) throw MediaPlace.Failure(error, "Obnova médií se přerušila");
            throw;
        }
    }

    private static string WorkFolder(string target, string operation) => Path.Combine(target, WorkPrefix + operation);
    private static string Top(string path) => path.IndexOf('/') is > 0 and var end ? path[..end] : path;
    private static string At(string folder, string path) => MediaSources.At(folder, path);

    private sealed class Writing(CatalogStore store, MediaRepository repository, PendingMediaRestore pending, IReadOnlyDictionary<string, (uint, ulong)>? identities, IProgress<MediaProgress>? progress, CancellationToken token) : IDisposable
    {
        private readonly MediaSnapshot _snapshot = repository.Snapshot(pending.SnapshotId);
        private readonly List<SafeFileHandle> _held = [];
        private readonly byte[] _buffer = new byte[1 << 20];
        private readonly bool _publishing = pending.Stage == MediaRestoreStage.Publishing;
        private int _done, _inexact;
        private long _bytes;
        internal bool Wrote { get; private set; }

        private sealed record Tree(string Root, string Label, string Folder, string Work, string Content, IReadOnlyList<(string Path, MediaFileEntry File)> Files, IReadOnlyList<string> Folders)
        {
            internal IReadOnlySet<string> Tops { get; } = Files.Select(f => Top(f.Path)).Concat(Folders.Select(Top)).ToHashSet(StringComparer.OrdinalIgnoreCase);
        }

        internal MediaRestoreResult Run()
        {
            if (pending.Coordinated) RequireCoordinated(store, _snapshot, pending.ArchivePath!, token);
            var trees = _snapshot.Trees.Select(tree =>
            {
                string folder = Target(tree, pending.Targets.GetValueOrDefault(tree.Id) ?? ""), work = WorkFolder(folder, pending.Operation);
                _held.Add(FileHandle.Folder(folder)); // can be neither renamed nor exchanged until the end
                if (identities != null && FileHandle.Identity(_held[^1]) != identities[tree.Id]) throw Changed($"složka pro „{tree.Label}“ je jiná");
                return new Tree(tree.Id, tree.Label, folder, work, Path.Combine(work, ContentName), [.. _snapshot.Files.Select(f => (Place: _snapshot.Place(f), File: f)).Where(f => f.Place.Tree == tree.Id).Select(f => (f.Place.Path, f.File))],
                    [.. _snapshot.Roots.Where(r => r.Parent != null).Select(r => _snapshot.Place(r.Id)).Where(p => p.Tree == tree.Id).Select(p => p.Folder)]);
            }).ToArray();

            foreach (var tree in trees) Stage(tree);
            foreach (var tree in trees) RequireFree(tree);
            repository.Hooks.At("staged", "");
            token.ThrowIfCancellationRequested(); // the last moment when a cancellation leaves the targets empty
            if (!store.Local.SetMediaRestore((pending with { Stage = MediaRestoreStage.Publishing }).Write())) throw new MigrationException("settingsFailed", "Stav obnovy se nepodařilo zapsat na tento počítač. Soubory jsou připravené, obnovu dokončete znovu.");
            Report("Přesouvám soubory na místo");
            var foreign = new List<string>();
            foreach (var tree in trees) Publish(tree);
            foreach (var tree in trees) foreign.AddRange(Foreign(tree));
            // From here on the files are restored, whatever happens to the note.
            store.Local.SetMediaRestore(pending.Coordinated ? (pending with { Stage = MediaRestoreStage.Restored }).Write() : null);
            return new(_snapshot, [.. trees.Select(t => new RestoreTarget(t.Root, t.Label, t.Folder, t.Files.Count, t.Files.Sum(f => f.File.Length)))], _snapshot.Files.Count, _snapshot.Bytes, _inexact, foreign, pending.Coordinated);
        }

        private void Report(string phase) => progress?.Report(new(phase, _done, _snapshot.Files.Count, _bytes, _snapshot.Bytes));

        private bool IsPublished(Tree tree, string path) => _publishing && !Path.Exists(At(tree.Content, Top(path))) && Path.Exists(At(tree.Folder, Top(path)));

        private void Stage(Tree tree)
        {
            if (!Directory.Exists(tree.Work))
            {
                if (_publishing && tree.Files.Count > 0 && tree.Tops.All(top => IsPublished(tree, top))) { foreach (var (path, file) in tree.Files) Check(tree, path, file, At(tree.Folder, path), final: true); return; }
                Directory.CreateDirectory(tree.Work);
                if (!_publishing && Directory.EnumerateFileSystemEntries(tree.Folder).Any(e => !e.Equals(tree.Work, StringComparison.OrdinalIgnoreCase)))
                    throw Changed($"složka pro „{tree.Label}“ už není prázdná");
            }
            using var work = FileHandle.Folder(tree.Work);
            File.WriteAllBytes(Path.Combine(tree.Work, ManifestName), _snapshot.ToBytes()); // so that a clean-up knows its own files without the repository
            Directory.CreateDirectory(tree.Content);
            var folders = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            foreach (string folder in tree.Folders) if (!IsPublished(tree, folder)) Directory.CreateDirectory(At(tree.Content, folder));
            foreach (var (path, file) in tree.Files)
            {
                token.ThrowIfCancellationRequested();
                if (IsPublished(tree, path)) { Check(tree, path, file, At(tree.Folder, path), final: true); continue; }
                string place = At(tree.Content, path);
                if (File.Exists(place) && Check(tree, path, file, place, final: false)) continue;
                if (folders.Add(Path.GetDirectoryName(place)!)) Directory.CreateDirectory(Path.GetDirectoryName(place)!);
                Write(path, file, place);
                _done++;
                Report("Obnovuji originály");
            }
        }

        /// <summary>A file that an interrupted attempt left. One of its own that is not whole is removed; at its final place it can only be refused.</summary>
        private bool Check(Tree tree, string path, MediaFileEntry file, string place, bool final)
        {
            long before = _bytes;
            try
            {
                using var stream = new FileStream(FileHandle.Owned(place), FileAccess.Read, 1);
                if (stream.Length == file.Length && Hash(stream, count => { _bytes += count; Report("Kontroluji obnovené soubory"); }) == file.Sha256)
                {
                    if (FileHandle.Facts(stream.SafeFileHandle).Modified != file.ModifiedUtc.ToFileTimeUtc()) _inexact++;
                    _done++;
                    _bytes = before + file.Length;
                    return true;
                }
                if (!final) FileHandle.MarkDeleted(stream.SafeFileHandle);
            }
            catch (FileNotFoundException) when (final) { }
            _bytes = before;
            return final ? throw Changed($"obnovený soubor „{path}“ ve složce „{tree.Label}“ chybí nebo má jiný obsah") : false;
        }

        private string Hash(Stream stream, Action<int>? read)
        {
            using var hash = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
            for (int count; (count = stream.Read(_buffer)) > 0; read?.Invoke(count)) { token.ThrowIfCancellationRequested(); hash.AppendData(_buffer, 0, count); }
            return Convert.ToHexStringLower(hash.GetHashAndReset());
        }

        private void Write(string path, MediaFileEntry file, string place)
        {
            repository.Hooks.At("restoreObject", path);
            FileStream source;
            try { source = repository.OpenObject(file.Sha256); }
            catch (Exception error) when (error is FileNotFoundException or DirectoryNotFoundException) { throw MediaRepository.DamagedObjectFound(file.Sha256, "missing"); }
            catch (PathRefusedException) { throw MediaRepository.DamagedObjectFound(file.Sha256, "unreadable"); }
            using (source)
            {
                if (source.Length != file.Length) throw MediaRepository.DamagedObjectFound(file.Sha256, "length");
                Wrote = true;
                using var output = new FileStream(FileHandle.Create(place), FileAccess.ReadWrite, 1);
                bool whole = false;
                try
                {
                    string read = Hash(source, count =>
                    {
                        repository.Hooks.At("restoreWrite", path);
                        output.Write(_buffer, 0, count);
                        _bytes += count;
                        Report("Obnovuji originály");
                    });
                    if (read != file.Sha256) throw MediaRepository.DamagedObjectFound(file.Sha256, "content");
                    output.Flush(true);
                    repository.Hooks.At("restoreWritten", path);
                    output.Position = 0;
                    if (output.Length != file.Length || Hash(output, null) != file.Sha256) throw new MigrationException("targetDamaged", $"Zapsaný soubor „{path}“ nesouhlasí se zálohou, cílový disk nezapisuje spolehlivě. Obnova se nedokončila.");
                    whole = true;
                }
                finally { if (!whole) FileHandle.MarkDeleted(output.SafeFileHandle); }
                // The content is right whatever becomes of the time, so it is counted apart.
                try { File.SetLastWriteTimeUtc(output.SafeFileHandle, file.ModifiedUtc); } catch (Exception error) when (error is IOException or UnauthorizedAccessException or ArgumentOutOfRangeException) { }
                if (FileHandle.Facts(output.SafeFileHandle).Modified != file.ModifiedUtc.ToFileTimeUtc()) _inexact++;
            }
        }

        /// <summary>Nothing may stand in the way. Asked for all the targets before the first file of any gets its place.</summary>
        private void RequireFree(Tree tree)
        {
            foreach (string top in tree.Tops)
                if (Path.Exists(At(tree.Content, top)) && Path.Exists(At(tree.Folder, top))) throw Changed($"ve složce pro „{tree.Label}“ se objevilo „{top}“, které by se muselo přepsat");
        }

        private void Publish(Tree tree)
        {
            if (!Directory.Exists(tree.Work)) return;
            foreach (string top in tree.Tops.Order(StringComparer.Ordinal))
            {
                string from = At(tree.Content, top), to = At(tree.Folder, top);
                if (!Path.Exists(from)) continue;
                repository.Hooks.At("publishEntry", to);
                try
                {
                    TransientFileSystem.Run(() =>
                    {
                        using var entry = Directory.Exists(from) ? FileHandle.Folder(from, owned: true) : FileHandle.Owned(from);
                        FileHandle.Rename(entry, to);
                    });
                }
                catch (IOException error) when ((error.HResult & 0xFFFF) is 80 or 183) { throw Changed($"ve složce pro „{tree.Label}“ se objevilo „{top}“, které by se muselo přepsat", error); }
            }
            repository.Hooks.At("entriesPublished", tree.Folder);
            RemoveWork(tree.Work, tree.Content, []);
        }

        /// <summary>What somebody else put into a target meanwhile.</summary>
        private static IEnumerable<string> Foreign(Tree tree)
        {
            var known = tree.Files.Select(f => At(tree.Folder, f.Path)).ToHashSet(StringComparer.OrdinalIgnoreCase);
            string[] files;
            try { files = Directory.GetFiles(tree.Folder, "*", new EnumerationOptions { RecurseSubdirectories = true, AttributesToSkip = FileAttributes.ReparsePoint, IgnoreInaccessible = true }); }
            catch (Exception error) when (error is IOException or UnauthorizedAccessException) { return []; }
            return files.Where(f => !known.Contains(f));
        }

        private static MigrationException Changed(string what, Exception? inner = null) => new("targetChanged", $"Obnova se zastavila: {what}. Nic se nepřepsalo a cizí soubory zůstaly na místě.", inner);

        public void Dispose() { foreach (var handle in _held) handle.Dispose(); }
    }

    /// <summary>
    /// Gives up an interrupted restore: removes the working folders with what was not published. Files that already have their
    /// place stay, as well as anything that is not from the restore.
    /// </summary>
    public static RestoreCleanup CleanUp(CatalogStore store)
    {
        if (Pending(store) is not { } pending || pending.Stage == MediaRestoreStage.Restored) throw new MigrationException("nothingToFinish", "Žádná obnova médií nečeká na úklid.");
        var published = new List<string>();
        var left = new List<string>();
        try
        {
            foreach (var (root, folder) in pending.Targets)
            {
                string work = WorkFolder(folder, pending.Operation), content = Path.Combine(work, ContentName);
                if (!Directory.Exists(Path.GetPathRoot(folder))) throw new MigrationException("unavailable", $"Disk se složkou „{folder}“ není připojený. Připojte ho a úklid zopakujte.");
                if (!Directory.Exists(folder)) continue; // the user removed the whole target
                if (pending.Stage == MediaRestoreStage.Publishing && Directory.EnumerateFileSystemEntries(folder).Any(e => !e.Equals(work, StringComparison.OrdinalIgnoreCase)))
                {
                    published.Add(folder);
                    string text = Path.Combine(folder, UnfinishedName);
                    if (!Path.Exists(text)) File.WriteAllText(text, $"Obnova médií ze zálohy {pending.SnapshotUtc.ToLocalTime().ToString("d. M. yyyy H:mm", CultureInfo.GetCultureInfo("cs-CZ"))} nebyla dokončena. V této složce je jen část souborů.\r\n", new UTF8Encoding(true));
                }
                if (!Directory.Exists(work)) continue;
                using (FileHandle.Folder(work)) // not a link to somewhere else
                {
                    IEnumerable<string> own = [];
                    try
                    {
                        var snapshot = MediaSnapshot.Read(File.ReadAllBytes(Path.Combine(work, ManifestName)));
                        if (snapshot.Id == pending.SnapshotId) own = snapshot.Files.Select(f => snapshot.Place(f)).Where(p => p.Tree == root).Select(p => At(content, p.Path));
                    }
                    catch (Exception error) when (error is FileNotFoundException or MigrationException) { } // it ended before the first file
                    foreach (string path in own) if (File.Exists(path)) { using var file = FileHandle.Owned(path); FileHandle.MarkDeleted(file); }
                }
                RemoveWork(work, content, left);
            }
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException) { throw MediaPlace.Failure(error, "Úklid nedokončené obnovy se nepodařil, zkuste ho zopakovat"); }
        store.Local.SetMediaRestore(null);
        return new(published, left);
    }

    /// <summary>Removes the manifest and every empty folder of a working folder. Whatever else is there stays together with the folder.</summary>
    private static void RemoveWork(string work, string content, List<string> left)
    {
        if (Directory.Exists(content))
            foreach (string folder in Directory.GetDirectories(content, "*", new EnumerationOptions { RecurseSubdirectories = true, AttributesToSkip = FileAttributes.ReparsePoint }).OrderByDescending(f => f.Length).Append(content))
                if (!Directory.EnumerateFileSystemEntries(folder).Any()) TransientFileSystem.Run(() => Directory.Delete(folder));
        string manifest = Path.Combine(work, ManifestName);
        bool empty = Directory.EnumerateFileSystemEntries(work).All(e => e.Equals(manifest, StringComparison.OrdinalIgnoreCase));
        if (!empty) { left.AddRange(Directory.GetFiles(work, "*", new EnumerationOptions { RecurseSubdirectories = true, AttributesToSkip = 0 }).Where(f => !f.Equals(manifest, StringComparison.OrdinalIgnoreCase))); }
        File.Delete(manifest);
        if (empty) TransientFileSystem.Run(() => Directory.Delete(work));
    }
}

/// <param name="Before">The folder that this computer uses for the catalogue now.</param>
/// <param name="After">The restored folder, null for a catalogue without media.</param>
public sealed record ConnectionRow(string Catalog, string Name, string? Before, string? After, int Links);

/// <param name="Kind">missing or content.</param>
public sealed record ConnectionProblem(string Folder, string Path, string Kind);

/// <summary>
/// The second half of a coordinated restore. The catalogues were restored by Backup V2 as always; now it is proved that they
/// are those of the snapshot and that the restored files are whole, and after a confirmation their new folders are noted.
/// </summary>
public sealed class MediaConnection
{
    private MediaConnection(string operation, string fingerprint, IReadOnlyList<ConnectionRow> rows, IReadOnlyList<ConnectionProblem> problems, int files) => (Operation, Fingerprint, Rows, Problems, Files) = (operation, fingerprint, rows, problems, files);

    private string Operation { get; }
    private string Fingerprint { get; }
    public IReadOnlyList<ConnectionRow> Rows { get; }
    /// <summary>Damaged, missing and unlinked files. With any of them nothing can be connected.</summary>
    public IReadOnlyList<ConnectionProblem> Problems { get; }
    public int Files { get; }

    private static PendingMediaRestore Waiting(CatalogStore store) =>
        MediaRestore.Pending(store) is { Stage: MediaRestoreStage.Restored, Coordinated: true } pending ? pending : throw new MigrationException("nothingToConnect", "Žádná obnovená média nečekají na připojení.");

    /// <summary>Reads every restored file. Writes nothing.</summary>
    public static MediaConnection Check(CatalogStore store, IProgress<MediaProgress>? progress = null, CancellationToken token = default)
    {
        var pending = Waiting(store);
        MediaSnapshot snapshot;
        using (var repository = MediaRepository.Open(pending.RepositoryFolder))
        {
            if (repository.Id != pending.RepositoryId) throw new MigrationException("repositoryChanged", "Ve složce je teď jiné úložiště médií. Připojte to původní.");
            snapshot = repository.Snapshot(pending.SnapshotId);
        }
        IReadOnlyList<SourceCatalog> scope;
        using (store.Hold(out var now, token))
        {
            RequireSame(now, snapshot);
            scope = MediaSources.Scope(store, token);
        }
        var present = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var problems = new List<ConnectionProblem>();
        byte[] buffer = new byte[1 << 20];
        int done = 0;
        long bytes = 0;
        var folders = snapshot.Trees.ToDictionary(t => t.Id, t => pending.Targets[t.Id], StringComparer.Ordinal);
        var roots = new Dictionary<string, MediaRoot>(StringComparer.Ordinal);
        try
        {
            foreach (var (tree, folder) in folders)
                try { roots[tree] = MediaRoot.Open(folder); }
                catch (Exception error) when (error is IOException or UnauthorizedAccessException) { throw new MigrationException("unavailable", $"Složka s obnovenými médii „{folder}“ není dostupná.", error); }
            foreach (var file in snapshot.Files)
            {
                token.ThrowIfCancellationRequested();
                var (tree, path) = snapshot.Place(file);
                try
                {
                    using var stream = roots[tree].OpenRead(path);
                    using var hash = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
                    for (int count; (count = stream.Read(buffer)) > 0; progress?.Report(new("Kontroluji obnovené soubory", done, snapshot.Files.Count, bytes += count, snapshot.Bytes))) { token.ThrowIfCancellationRequested(); hash.AppendData(buffer, 0, count); }
                    if (Convert.ToHexStringLower(hash.GetHashAndReset()) != file.Sha256) problems.Add(new(folders[tree], path, "content")); else present.Add(MediaSources.At(folders[tree], path));
                }
                catch (Exception error) when (error is IOException or UnauthorizedAccessException) { problems.Add(new(folders[tree], path, "missing")); }
                done++;
            }
        }
        finally { foreach (var root in roots.Values) root.Dispose(); }

        var rows = new List<ConnectionRow>();
        foreach (var catalog in scope)
        {
            string? root = snapshot.Catalogs.Single(c => c.Id == catalog.Id).Root, after = null;
            if (root != null)
            {
                var (tree, folder) = snapshot.Place(root);
                after = folder.Length == 0 ? folders[tree] : MediaSources.At(folders[tree], folder);
                foreach (var link in catalog.Links)
                    if (link.Path == null || !present.Contains(MediaSources.At(after, link.Path)) && problems.All(p => !MediaSources.At(p.Folder, p.Path).Equals(MediaSources.At(after, link.Path), StringComparison.OrdinalIgnoreCase))) problems.Add(new(after, link.Path ?? link.Link, "missing"));
            }
            rows.Add(new(catalog.Id, catalog.Name, catalog.Folder, after, catalog.Links.Count));
        }
        return new(pending.Operation, snapshot.CatalogBackup.Fingerprint, rows, problems, snapshot.Files.Count);
    }

    private static void RequireSame(CatalogSnapshot now, MediaSnapshot snapshot)
    {
        if (now.Fingerprint != snapshot.CatalogBackup.Fingerprint)
            throw new MigrationException("notPaired", "Katalogy v tomto profilu nejsou ty ze spárované zálohy. Nejdřív je obnovte v Nastavení RadimNexusu, potom se vraťte sem. Pokud jste je po obnově už upravili, nastavte složky médií u katalogů ručně.");
    }

    /// <summary>The user confirmed the folders. Only their paths are noted; neither the catalogues nor the files change.</summary>
    public static void Connect(CatalogStore store, MediaConnection confirmed, CancellationToken token = default)
    {
        var pending = Waiting(store);
        if (pending.Operation != confirmed.Operation) throw new MigrationException("planMismatch", "Potvrzený náhled nesouhlasí. Připravte ho znovu.");
        if (confirmed.Problems.Count > 0) throw new MigrationException("connectionDamaged", "Obnovené soubory nejsou celé, proto se nepřipojily. Obnovte média znovu do jiné prázdné složky.");
        using (store.Hold(out var now, token))
            if (now.Fingerprint != confirmed.Fingerprint) throw new MigrationException("notPaired", "Katalogy se od kontroly změnily. Připojení zkontrolujte znovu.");
        if (!store.Local.SetMediaFolders(confirmed.Rows.Where(r => r.After != null).ToDictionary(r => r.Catalog, r => r.After!, StringComparer.Ordinal)))
            throw new MigrationException("settingsFailed", "Nastavení se nepodařilo uložit. Platí dosavadní složky.");
        store.Local.SetMediaRestore(null);
    }

    /// <summary>The restored files stay where they are and no catalogue uses them.</summary>
    public static void Dismiss(CatalogStore store) { _ = Waiting(store); store.Local.SetMediaRestore(null); }
}
