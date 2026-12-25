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

/// <param name="InexactTimes">Files whose content is right, but which do not have the original time exactly: the drive did not keep it, or somebody changed it at the final place.</param>
/// <param name="Foreign">What else appeared in the targets meanwhile. It was neither restored nor touched.</param>
/// <param name="StateSaved">
/// False when all the files are restored, but this could not be noted on this computer. The restore then still waits as
/// <see cref="MediaRestoreStage.Publishing"/>; to finish it again only verifies the files and writes the note.
/// </param>
public sealed record MediaRestoreResult(MediaSnapshot Snapshot, IReadOnlyList<RestoreTarget> Targets, int Files, long Bytes, int InexactTimes, IReadOnlyList<string> Foreign, bool Coordinated, bool StateSaved);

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

    /// <summary>The volume and the file ID of each target as the user confirmed it. Null in an older note.</summary>
    internal IReadOnlyDictionary<string, (uint Volume, ulong File)>? Identities { get; init; }

    internal static PendingMediaRestore? Read(JsonObject? note)
    {
        if (note?["targets"] is not JsonObject targets || StrictJson.Text(note["operation"]) is not { } operation || !CatalogSet.IsId(operation) || !Enum.TryParse(StrictJson.Text(note["stage"]), out MediaRestoreStage stage) || !Enum.IsDefined(stage)
            || StrictJson.Text(note["repository"]) is not { } folder || !Path.IsPathFullyQualified(folder) || StrictJson.Text(note["repositoryId"]) is not { } id || StrictJson.Text(note["snapshot"]) is not { } snapshot || !CatalogSet.IsId(snapshot)
            || MediaSnapshot.Time(StrictJson.Text(note["snapshotUtc"])) is not { } created) return null;
        var folders = targets.ToDictionary(t => t.Key, t => StrictJson.Text(t.Value) ?? "", StringComparer.Ordinal);
        return folders.Values.All(Path.IsPathFullyQualified) ? new(operation, stage, folder, id, snapshot, created, StrictJson.Text(note["archive"]), folders) { Identities = IdentitiesOf(note["identities"]) } : null;
    }

    private static Dictionary<string, (uint, ulong)>? IdentitiesOf(JsonNode? node)
    {
        if (node is not JsonObject all) return null;
        var result = new Dictionary<string, (uint, ulong)>(StringComparer.Ordinal);
        foreach (var (root, value) in all)
            if (StrictJson.Text(value)?.Split(' ') is [var volume, var file] && uint.TryParse(volume, CultureInfo.InvariantCulture, out uint v) && ulong.TryParse(file, CultureInfo.InvariantCulture, out ulong f)) result[root] = (v, f);
        return result;
    }

    internal JsonObject Write() => new()
    {
        ["operation"] = Operation, ["stage"] = Stage.ToString(), ["repository"] = RepositoryFolder, ["repositoryId"] = RepositoryId, ["snapshot"] = SnapshotId, ["snapshotUtc"] = MediaSnapshot.Time(SnapshotUtc.UtcDateTime),
        ["archive"] = ArchivePath, ["targets"] = new JsonObject(Targets.Select(t => KeyValuePair.Create(t.Key, (JsonNode?)t.Value))),
        ["identities"] = Identities == null ? null : new JsonObject(Identities.Select(i => KeyValuePair.Create(i.Key, (JsonNode?)string.Create(CultureInfo.InvariantCulture, $"{i.Value.Volume} {i.Value.File}"))))
    };
}

/// <param name="Published">Targets where files already have their final place. They stay, with a text that says so unless the restore was whole.</param>
/// <param name="Left">What is not from the restore and lies in a working folder. It stays.</param>
/// <param name="Whole">All the files of the restore had their places already, only the note of it was missing.</param>
/// <param name="StateSaved">False when the folders are cleaned up, but the restore could not be forgotten. It still waits and the clean-up can be repeated.</param>
public sealed record RestoreCleanup(IReadOnlyList<string> Published, IReadOnlyList<string> Left, bool Whole, bool StateSaved);

/// <summary>
/// AR-07B, B-06: restores one whole snapshot into new empty folders. Nothing is ever overwritten and no folder in use is
/// touched. Every file is written into a working folder inside its target, its content is compared with the SHA-256 of the
/// manifest both as it was read and as it was written, and only when all files of all targets are ready they are moved to
/// their places, each through the handle that has held it since it was verified. More folders cannot be changed in one step; therefore the stage is noted on this computer and an
/// interrupted restore can be finished or cleaned up. The working folder disappears last, so a target that has one is not done.
/// </summary>
public static class MediaRestore
{
    internal const string WorkPrefix = ".radimnexus-obnova-", ContentName = "content", ManifestName = "snapshot.json", PartialName = "nedokonceny.tmp";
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
                throw MediaBackup.Noted(store, repository.Id, error);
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
        if (snapshot.CatalogBackup is not { } paired) throw new MigrationException("notPaired", "Tahle záloha médií je samostatná záloha galerie bez vazby na katalogovou zálohu. Obnovte obrázky samostatně.");
        if (!snapshot.Complete) throw new MigrationException("incomplete", "Tahle záloha médií není úplná, proto z ní nejde obnovit katalogy a obrázky společně. Obrázky obnovte samostatně, nebo vyberte úplnou zálohu.");
        if (!paired.Matches(MediaBackup.ReadArchive(archivePath, token))) throw new MigrationException("notPaired", "Vybraná katalogová záloha k těmto obrázkům nepatří. Vyberte tu, se kterou záloha médií vznikla.");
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
        var pending = new PendingMediaRestore(Guid.NewGuid().ToString("N"), MediaRestoreStage.Writing, plan.RepositoryFolder, plan.Snapshot.RepositoryId, plan.Snapshot.Id, plan.Snapshot.CreatedUtc, plan.ArchivePath, plan.Targets.ToDictionary(t => t.Root, t => t.Folder, StringComparer.Ordinal)) { Identities = plan.Identities };
        if (!store.Local.SetMediaRestore(pending.Write())) throw new MigrationException("settingsFailed", "Obnova nezačala, protože se její stav nepodařilo zapsat na tento počítač.");
        return Write(store, pending, fresh: true, hooks, progress, token);
    }

    /// <summary>Goes on with a restore that was interrupted. What is already written is checked by its content and not written again.</summary>
    public static MediaRestoreResult Finish(CatalogStore store, IProgress<MediaProgress>? progress = null, CancellationToken token = default) => Finish(store, null, progress, token);

    internal static MediaRestoreResult Finish(CatalogStore store, MediaHooks? hooks, IProgress<MediaProgress>? progress = null, CancellationToken token = default) =>
        Pending(store) is { Stage: not MediaRestoreStage.Restored } pending ? Write(store, pending, fresh: false, hooks, progress, token) : throw new MigrationException("nothingToFinish", "Žádná obnova médií nečeká na dokončení.");

    private static MediaRestoreResult Write(CatalogStore store, PendingMediaRestore pending, bool fresh, MediaHooks? hooks, IProgress<MediaProgress>? progress, CancellationToken token)
    {
        try
        {
            using var repository = MediaRepository.Open(pending.RepositoryFolder, hooks);
            if (repository.Id != pending.RepositoryId) throw new MigrationException("repositoryChanged", "Ve složce je teď jiné úložiště médií. Připojte to původní.");
            using var writing = new Writing(store, repository, pending, progress, token);
            try { return writing.Run(); }
            catch (MigrationException error) when (error.Data[MediaRepository.ObjectKey] != null) { throw MediaBackup.Noted(store, repository.Id, error); }
            catch (OperationCanceledException) { if (pending.Stage == MediaRestoreStage.Writing) writing.Discard(); throw; }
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

    /// <summary>Not knowing ends the operation: nothing may be decided by it.</summary>
    private static Standing Look(string path) => FileHandle.LookStrictly(path);

    private static string Hash(Stream stream, byte[] buffer, CancellationToken token, Action<int>? read)
    {
        using var hash = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
        for (int count; (count = stream.Read(buffer)) > 0; read?.Invoke(count)) { token.ThrowIfCancellationRequested(); hash.AppendData(buffer, 0, count); }
        return Convert.ToHexStringLower(hash.GetHashAndReset());
    }

    /// <summary>
    /// One run. A file that was verified stays open until it has its final place, without sharing for writers, and it is moved
    /// through that very handle. So what is published is what was verified: its content cannot change meanwhile, the file cannot
    /// be exchanged and neither can the folders above it. Files go to their places one by one; whatever else somebody put into
    /// the working folder is not carried along.
    /// </summary>
    private sealed class Writing(CatalogStore store, MediaRepository repository, PendingMediaRestore pending, IProgress<MediaProgress>? progress, CancellationToken token) : IDisposable
    {
        private readonly MediaSnapshot _snapshot = repository.Snapshot(pending.SnapshotId);
        private readonly List<IDisposable> _held = [];
        private readonly Dictionary<string, SafeFileHandle> _folders = new(StringComparer.OrdinalIgnoreCase); // at their final places
        private readonly byte[] _buffer = new byte[1 << 20];
        private readonly bool _publishing = pending.Stage == MediaRestoreStage.Publishing;
        private int _done, _inexact, _asideCount;
        private long _bytes;
        internal bool Wrote { get; private set; }

        private sealed record Tree(string Root, string Label, string Folder, string Work, string Content, IReadOnlyList<(string Path, MediaFileEntry File)> Files, IReadOnlyList<string> Folders)
        {
            internal IReadOnlySet<string> Tops { get; } = Files.Select(f => Top(f.Path)).Concat(Folders.Select(Top)).ToHashSet(StringComparer.OrdinalIgnoreCase);
            /// <summary>Verified and open since then.</summary>
            internal List<(string Path, FileStream File)> Staged { get; } = [];
            internal SafeFileHandle? Working { get; set; }
        }
        private Tree[] _trees = [];

        internal MediaRestoreResult Run()
        {
            if (pending.Coordinated) RequireCoordinated(store, _snapshot, pending.ArchivePath!, token);
            _trees = [.. _snapshot.Trees.Select(tree =>
            {
                string folder = Target(tree, pending.Targets.GetValueOrDefault(tree.Id) ?? ""), work = WorkFolder(folder, pending.Operation);
                var held = FileHandle.Folder(folder); // can be neither renamed nor exchanged until the end
                _held.Add(held);
                if (pending.Identities != null && FileHandle.Identity(held) != pending.Identities.GetValueOrDefault(tree.Id)) throw Changed($"složka pro „{tree.Label}“ je jiná");
                return new Tree(tree.Id, tree.Label, folder, work, Path.Combine(work, ContentName), [.. _snapshot.Files.Select(f => (Place: _snapshot.Place(f), File: f)).Where(f => f.Place.Tree == tree.Id).Select(f => (f.Place.Path, f.File))],
                    [.. _snapshot.Roots.Where(r => r.Parent != null).Select(r => _snapshot.Place(r.Id)).Where(p => p.Tree == tree.Id).Select(p => p.Folder)]);
            })];

            foreach (var tree in _trees) Stage(tree);
            foreach (var tree in _trees) RequireFree(tree);
            repository.Hooks.At("staged", "");
            token.ThrowIfCancellationRequested(); // the last moment when a cancellation leaves the targets empty
            if (!store.Local.SetMediaRestore((pending with { Stage = MediaRestoreStage.Publishing }).Write())) throw new MigrationException("settingsFailed", "Stav obnovy se nepodařilo zapsat na tento počítač. Soubory jsou připravené, obnovu dokončete znovu.");
            Report("Přesouvám soubory na místo");
            var foreign = new List<string>();
            foreach (var tree in _trees) Publish(tree);
            foreach (var tree in _trees) foreign.AddRange(Foreign(tree));
            // From here on the files are restored, whatever happens to the note: without it the restore still waits, and the result says so.
            bool saved = store.Local.SetMediaRestore(pending.Coordinated ? (pending with { Stage = MediaRestoreStage.Restored }).Write() : null);
            return new(_snapshot, [.. _trees.Select(t => new RestoreTarget(t.Root, t.Label, t.Folder, t.Files.Count, t.Files.Sum(f => f.File.Length)))], _snapshot.Files.Count, _snapshot.Bytes, _inexact, foreign, pending.Coordinated, saved);
        }

        private void Report(string phase) => progress?.Report(new(phase, _done, _snapshot.Files.Count, _bytes, _snapshot.Bytes));

        private void Stage(Tree tree)
        {
            if (!_publishing) Work(tree);
            foreach (var (path, file) in tree.Files)
            {
                token.ThrowIfCancellationRequested();
                string place = At(tree.Content, path), final = At(tree.Folder, path);
                if (Look(place) != Standing.Missing) { if (TakeUp(tree, path, file, place)) continue; }
                else if (_publishing && Look(final) != Standing.Missing) { RequirePublished(tree, path, file, final); continue; }
                Write(tree, path, file, place);
                _done++;
                Report("Obnovuji originály");
            }
        }

        /// <summary>The working folder of this operation in a target. It is made when something has to be written.</summary>
        private void Work(Tree tree)
        {
            if (tree.Working != null) return;
            if (Look(tree.Work) == Standing.Missing)
            {
                Directory.CreateDirectory(tree.Work);
                if (!_publishing && Directory.EnumerateFileSystemEntries(tree.Folder).Any(e => !e.Equals(tree.Work, StringComparison.OrdinalIgnoreCase))) throw Changed($"složka pro „{tree.Label}“ už není prázdná");
            }
            tree.Working = FileHandle.Folder(tree.Work);
            _held.Add(tree.Working);
            // The unfinished file of an attempt that was killed. Only this operation writes under its name.
            string partial = Path.Combine(tree.Work, PartialName), manifest = Path.Combine(tree.Work, ManifestName);
            if (Look(partial) != Standing.Missing) { using var left = FileHandle.Owned(partial); FileHandle.MarkDeleted(left); }
            if (Look(manifest) != Standing.Missing && !IsManifest(manifest, _snapshot.Id)) SetAside(tree, ManifestName, FileHandle.Owned(manifest));
            if (Look(manifest) == Standing.Missing) // so that a clean-up knows its own files without the repository
            {
                using var output = new FileStream(FileHandle.Create(partial), FileAccess.ReadWrite, 1);
                output.Write(_snapshot.ToBytes());
                output.Flush(true);
                FileHandle.Rename(output.SafeFileHandle, manifest);
            }
            Directory.CreateDirectory(tree.Content);
        }

        /// <summary>
        /// A file that an interrupted attempt left ready. When it is whole, it is not written again; only its time is put right.
        /// The attempt gave it this name after it was verified, so one with another content was changed by somebody else: it is
        /// put aside, never overwritten or deleted.
        /// </summary>
        private bool TakeUp(Tree tree, string path, MediaFileEntry file, string place)
        {
            long before = _bytes;
            var stream = new FileStream(FileHandle.Owned(place, times: true), FileAccess.Read, 1);
            try
            {
                if (stream.Length == file.Length && Hash(stream, _buffer, token, count => { _bytes += count; Report("Kontroluji obnovené soubory"); }) == file.Sha256)
                {
                    if (!repository.Hooks.KeepTime(stream.SafeFileHandle, file.ModifiedUtc)) _inexact++;
                    tree.Staged.Add((path, stream));
                    _bytes = before + file.Length;
                    _done++;
                    return true;
                }
                _bytes = before;
                Work(tree);
                SetAside(tree, path, stream.SafeFileHandle);
            }
            catch { stream.Dispose(); throw; }
            stream.Dispose();
            return false;
        }

        private void SetAside(Tree tree, string path, SafeFileHandle handle)
        {
            string name;
            do name = Path.Combine(tree.Work, string.Create(CultureInfo.InvariantCulture, $"odlozeno-{++_asideCount:000000}-") + Path.GetFileName(At(tree.Content, path))); while (Look(name) != Standing.Missing);
            FileHandle.Rename(handle, name);
        }

        /// <summary>A file that an interrupted attempt moved to its place already. It is only looked at: when it is another one, the restore stops.</summary>
        private void RequirePublished(Tree tree, string path, MediaFileEntry file, string place)
        {
            long before = _bytes;
            var stream = new FileStream(FileHandle.Owned(place), FileAccess.Read, 1);
            _held.Add(stream);
            if (stream.Length != file.Length || Hash(stream, _buffer, token, count => { _bytes += count; Report("Kontroluji obnovené soubory"); }) != file.Sha256) throw Changed($"obnovený soubor „{path}“ ve složce „{tree.Label}“ má jiný obsah");
            if (FileHandle.Facts(stream.SafeFileHandle).Modified != file.ModifiedUtc.ToFileTimeUtc()) _inexact++;
            _bytes = before + file.Length;
            _done++;
        }

        private void Write(Tree tree, string path, MediaFileEntry file, string place)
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
                Work(tree);
                var output = new FileStream(FileHandle.Create(Path.Combine(tree.Work, PartialName)), FileAccess.ReadWrite, 1);
                bool ready = false;
                try
                {
                    string read = Hash(source, _buffer, token, count =>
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
                    if (output.Length != file.Length || Hash(output, _buffer, token, null) != file.Sha256) throw new MigrationException("targetDamaged", $"Zapsaný soubor „{path}“ nesouhlasí se zálohou, cílový disk nezapisuje spolehlivě. Obnova se nedokončila.");
                    repository.Hooks.At("restoreVerified", path);
                    bool exact = repository.Hooks.KeepTime(output.SafeFileHandle, file.ModifiedUtc);
                    Directory.CreateDirectory(Path.GetDirectoryName(place)!);
                    TransientFileSystem.Run(() => FileHandle.Rename(output.SafeFileHandle, place)); // the name says: whole, verified, with its time
                    ready = true;
                    if (!exact) _inexact++;
                    tree.Staged.Add((path, output));
                }
                finally { if (!ready) { FileHandle.MarkDeleted(output.SafeFileHandle); output.Dispose(); } }
            }
        }

        /// <summary>Nothing may stand in the way. Asked for all the targets before the first file of any gets its place.</summary>
        private void RequireFree(Tree tree)
        {
            if (!_publishing) { foreach (string top in tree.Tops) Free(top); return; }
            foreach (var (path, _) in tree.Staged) Free(path);
            foreach (string folder in tree.Staged.Select(s => s.Path).SelectMany(Above).Concat(tree.Folders).Distinct(StringComparer.OrdinalIgnoreCase))
                if (Look(At(tree.Folder, folder)) is not (Standing.Missing or Standing.Folder)) throw InTheWay(tree, folder);

            void Free(string path) { if (Look(At(tree.Folder, path)) != Standing.Missing) throw InTheWay(tree, path); }
        }

        private static MigrationException InTheWay(Tree tree, string path, Exception? inner = null) => Changed($"ve složce pro „{tree.Label}“ se objevilo „{path}“, které by se muselo přepsat", inner);

        /// <summary>The folders above a path, the outermost first.</summary>
        private static IEnumerable<string> Above(string path) { for (int end = path.IndexOf('/'); end > 0; end = path.IndexOf('/', end + 1)) yield return path[..end]; }

        /// <summary>A folder at its final place with those above it. They are held, so no link can take their place.</summary>
        private void Folder(Tree tree, string folder)
        {
            foreach (string one in Above(folder).Append(folder))
            {
                string place = At(tree.Folder, one);
                if (_folders.TryGetValue(place, out var known)) { FileHandle.RequireFolder(known, place); continue; }
                var standing = Look(place);
                if (standing == Standing.Missing) Directory.CreateDirectory(place);
                else if (standing != Standing.Folder || !_publishing && !one.Contains('/')) throw InTheWay(tree, one);
                _folders[place] = FileHandle.Folder(place);
            }
        }

        private void Publish(Tree tree)
        {
            foreach (var (path, file) in tree.Staged.OrderBy(s => s.Path, StringComparer.Ordinal))
            {
                string to = At(tree.Folder, path);
                repository.Hooks.At("publishEntry", to);
                if (path.LastIndexOf('/') is > 0 and var end) Folder(tree, path[..end]);
                try { TransientFileSystem.Run(() => FileHandle.Rename(file.SafeFileHandle, to)); }
                catch (IOException error) when ((error.HResult & 0xFFFF) is 80 or 183) { throw InTheWay(tree, path, error); }
                if (FileHandle.IsAt(file.SafeFileHandle, to) != true) throw Changed($"soubor „{path}“ ve složce „{tree.Label}“ není na svém místě");
            }
            foreach (string folder in tree.Folders) Folder(tree, folder); // one without any file
            repository.Hooks.At("entriesPublished", tree.Folder);
            tree.Working?.Dispose();
            if (Look(tree.Work) != Standing.Missing) RemoveWork(tree.Work, tree.Content, _snapshot.Id, []); // what is left there is listed as foreign
            if (_publishing && tree.Files.All(f => !f.Path.Equals(UnfinishedName, StringComparison.OrdinalIgnoreCase))) Unmark(tree.Folder);
        }

        /// <summary>A clean-up whose end could not be noted has left its text here, and it is not true any more. One that differs is not ours.</summary>
        private void Unmark(string folder)
        {
            string text = Path.Combine(folder, UnfinishedName);
            if (Look(text) == Standing.Missing) return;
            try
            {
                using var file = new FileStream(FileHandle.Owned(text), FileAccess.Read, 1);
                byte[] ours = UnfinishedText(pending), there = new byte[ours.Length];
                if (file.Length != ours.Length) return;
                file.ReadExactly(there);
                if (there.AsSpan().SequenceEqual(ours)) FileHandle.MarkDeleted(file.SafeFileHandle);
            }
            catch (Exception error) when (error is IOException or UnauthorizedAccessException) { } // it stays and is listed as foreign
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

        /// <summary>After a cancellation: removes the prepared files through the handles that have held them since they were verified.</summary>
        internal void Discard() { foreach (var (_, file) in _trees.SelectMany(t => t.Staged)) FileHandle.MarkDeleted(file.SafeFileHandle); }

        public void Dispose()
        {
            foreach (var (_, file) in _trees.SelectMany(t => t.Staged)) file.Dispose();
            foreach (var folder in _folders.Values) folder.Dispose();
            foreach (var one in _held) one.Dispose();
        }
    }

    /// <summary>
    /// Gives up an interrupted restore: removes the working folders with what was not published. Files that already have their
    /// place stay, as well as anything that is not from the restore. A prepared file is removed only when its content is the one
    /// of the snapshot. While a drive does not answer, or another one is under its letter, nothing is forgotten.
    /// </summary>
    public static RestoreCleanup CleanUp(CatalogStore store, IProgress<MediaProgress>? progress = null, CancellationToken token = default)
    {
        if (Pending(store) is not { } pending || pending.Stage == MediaRestoreStage.Restored) throw new MigrationException("nothingToFinish", "Žádná obnova médií nečeká na úklid.");
        var published = new List<string>();
        var left = new List<string>();
        byte[] buffer = new byte[1 << 20];
        int done = 0;
        bool whole = IsWhole(pending);
        try
        {
            foreach (var (root, folder) in pending.Targets)
            {
                string drive = Path.GetPathRoot(folder)!, work = WorkFolder(folder, pending.Operation), content = Path.Combine(work, ContentName);
                (uint Volume, ulong) present;
                try { present = FileHandle.FolderIdentity(drive); }
                catch (Exception error) when (error is IOException or UnauthorizedAccessException) { throw new MigrationException("unavailable", $"Disk se složkou „{folder}“ není připojený. Připojte ho a úklid zopakujte.", error); }
                (uint Volume, ulong File) was = default;
                bool known = pending.Identities?.TryGetValue(root, out was) == true;
                if (known && was.Volume != present.Volume) throw new MigrationException("unavailable", $"Pod písmenem {drive} je teď jiný disk, než na který se obnovovalo do složky „{folder}“. Připojte ten původní a úklid zopakujte.");
                if (Look(folder) == Standing.Missing) continue; // the user removed the whole target
                using (FileHandle.Folder(folder))
                {
                    bool working = Look(work) != Standing.Missing;
                    if (!working && known && FileHandle.FolderIdentity(folder) != was) continue; // another folder under the same name
                    if (pending.Stage == MediaRestoreStage.Publishing && Directory.EnumerateFileSystemEntries(folder).Any(e => !e.Equals(work, StringComparison.OrdinalIgnoreCase)))
                    {
                        published.Add(folder);
                        string text = Path.Combine(folder, UnfinishedName);
                        if (!whole && Look(text) == Standing.Missing) File.WriteAllBytes(text, UnfinishedText(pending));
                    }
                    if (!working) continue;
                    using (FileHandle.Folder(work)) // not a link to somewhere else
                    {
                        string partial = Path.Combine(work, PartialName), manifest = Path.Combine(work, ManifestName);
                        if (Look(partial) == Standing.File) { using var file = FileHandle.Owned(partial); FileHandle.MarkDeleted(file); }
                        if (IsManifest(manifest, pending.SnapshotId))
                        {
                            var snapshot = MediaSnapshot.Read(File.ReadAllBytes(manifest));
                            foreach (var file in snapshot.Files)
                            {
                                token.ThrowIfCancellationRequested();
                                var (tree, path) = snapshot.Place(file);
                                if (tree != root || Look(At(content, path)) != Standing.File) continue;
                                using var stream = new FileStream(FileHandle.Owned(At(content, path)), FileAccess.Read, 1);
                                if (stream.Length == file.Length && Hash(stream, buffer, token, null) == file.Sha256) FileHandle.MarkDeleted(stream.SafeFileHandle);
                                progress?.Report(new("Uklízím nedokončenou obnovu", ++done, snapshot.Files.Count, 0, 0));
                            }
                        }
                    }
                    RemoveWork(work, content, pending.SnapshotId, left);
                }
            }
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException) { throw MediaPlace.Failure(error, "Úklid nedokončené obnovy se nepodařil, zkuste ho zopakovat"); }
        return new(published, left, whole, store.Local.SetMediaRestore(null));
    }

    private static byte[] UnfinishedText(PendingMediaRestore pending) => [.. Encoding.UTF8.Preamble,
        .. Encoding.UTF8.GetBytes($"Obnova médií ze zálohy {pending.SnapshotUtc.ToLocalTime().ToString("d. M. yyyy H:mm", CultureInfo.GetCultureInfo("cs-CZ"))} nebyla dokončena. V této složce je jen část souborů.\r\n")];

    /// <summary>
    /// Everything was published and only the note of it is missing. The manifest in a working folder names the files; without
    /// it the folder was at its end already, because the manifest goes last. Any doubt means no, and so does the text of an
    /// earlier clean-up.
    /// </summary>
    private static bool IsWhole(PendingMediaRestore pending)
    {
        if (pending.Stage != MediaRestoreStage.Publishing) return false;
        try
        {
            foreach (var (root, folder) in pending.Targets)
            {
                using var target = FileHandle.Folder(folder);
                if (pending.Identities != null && FileHandle.Identity(target) != pending.Identities.GetValueOrDefault(root) || Look(Path.Combine(folder, UnfinishedName)) != Standing.Missing) return false;
                string work = WorkFolder(folder, pending.Operation), manifest = Path.Combine(work, ManifestName);
                if (Look(work) == Standing.Missing || Look(manifest) == Standing.Missing)
                {
                    if (Directory.EnumerateFileSystemEntries(folder).All(e => e.Equals(work, StringComparison.OrdinalIgnoreCase))) return false;
                    continue;
                }
                using var working = FileHandle.Folder(work);
                var snapshot = MediaSnapshot.Read(File.ReadAllBytes(manifest));
                if (snapshot.Id != pending.SnapshotId || snapshot.Files.Select(snapshot.Place).Any(f => f.Tree == root && Look(At(folder, f.Path)) != Standing.File)) return false;
            }
            return true;
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException or MigrationException) { return false; }
    }

    private static bool IsManifest(string path, string snapshot)
    {
        if (Look(path) != Standing.File) return false;
        try { return MediaSnapshot.Read(File.ReadAllBytes(path)).Id == snapshot; } catch (MigrationException) { return false; }
    }

    /// <summary>Removes the manifest and every empty folder of a working folder. Whatever else is there stays together with the folder.</summary>
    private static void RemoveWork(string work, string content, string snapshot, List<string> left)
    {
        if (Look(content) == Standing.Folder)
            foreach (string folder in Directory.GetDirectories(content, "*", new EnumerationOptions { RecurseSubdirectories = true, AttributesToSkip = FileAttributes.ReparsePoint }).OrderByDescending(f => f.Length).Append(content))
                if (!Directory.EnumerateFileSystemEntries(folder).Any()) TransientFileSystem.Run(() => Directory.Delete(folder));
        string manifest = Path.Combine(work, ManifestName);
        if (IsManifest(manifest, snapshot)) File.Delete(manifest);
        if (!Directory.EnumerateFileSystemEntries(work).Any()) { TransientFileSystem.Run(() => Directory.Delete(work)); return; }
        left.AddRange(Directory.GetFiles(work, "*", new EnumerationOptions { RecurseSubdirectories = true, AttributesToSkip = 0 }));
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
        return new(pending.Operation, snapshot.CatalogBackup!.Fingerprint, rows, problems, snapshot.Files.Count);
    }

    /// <summary>
    /// HER-142-01 (req #6): read-only verification before connecting independently restored media folders to current catalogues.
    /// Verifies SHA-256 of every restored file and checks every link of every matching catalogue; any mismatch, missing file,
    /// or catalogue not represented in the snapshot is reported as a problem so links and working folders are never silently overwritten.
    /// </summary>
    public static MediaConnection CheckStandalone(CatalogStore store, MediaSnapshot snapshot, IReadOnlyDictionary<string, string> targetFolders, IProgress<MediaProgress>? progress = null, CancellationToken token = default)
    {
        IReadOnlyList<SourceCatalog> scope;
        string fingerprint;
        using (store.Hold(out var now, token))
        {
            fingerprint = now.Fingerprint;
            scope = MediaSources.Scope(store, token);
        }

        var present = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var problems = new List<ConnectionProblem>();
        byte[] buffer = new byte[1 << 20];
        int done = 0;
        long bytes = 0;
        var folders = snapshot.Trees.ToDictionary(t => t.Id, t => targetFolders.TryGetValue(t.Id, out string? f) ? f : "", StringComparer.Ordinal);
        var roots = new Dictionary<string, MediaRoot>(StringComparer.Ordinal);
        try
        {
            foreach (var (tree, folder) in folders)
            {
                if (string.IsNullOrWhiteSpace(folder)) throw new MigrationException("targetMissing", "Chybí cílová složka pro obnovená média.");
                try { roots[tree] = MediaRoot.Open(folder); }
                catch (Exception error) when (error is IOException or UnauthorizedAccessException) { throw new MigrationException("unavailable", $"Složka s obnovenými médii „{folder}“ není dostupná.", error); }
            }
            foreach (var file in snapshot.Files)
            {
                token.ThrowIfCancellationRequested();
                var (tree, path) = snapshot.Place(file);
                try
                {
                    using var stream = roots[tree].OpenRead(path);
                    using var hash = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
                    for (int count; (count = stream.Read(buffer)) > 0; progress?.Report(new("Kontroluji obnovené soubory", done, snapshot.Files.Count, bytes += count, snapshot.Bytes))) { token.ThrowIfCancellationRequested(); hash.AppendData(buffer, 0, count); }
                    if (Convert.ToHexStringLower(hash.GetHashAndReset()) != file.Sha256) problems.Add(new(folders[tree], path, "content"));
                    else present.Add(MediaSources.At(folders[tree], path));
                }
                catch (Exception error) when (error is IOException or UnauthorizedAccessException) { problems.Add(new(folders[tree], path, "missing")); }
                done++;
            }
        }
        finally { foreach (var root in roots.Values) root.Dispose(); }

        var snapshotCatalogs = snapshot.Catalogs.ToDictionary(c => c.Id, StringComparer.Ordinal);
        var rows = new List<ConnectionRow>();
        foreach (var catalog in scope)
        {
            if (!snapshotCatalogs.TryGetValue(catalog.Id, out var snapCat))
            {
                if (catalog.Links.Count > 0)
                    problems.Add(new(catalog.Folder ?? "", $"Katalog „{catalog.Name}“ v této záloze galerie chybí.", "catalogMismatch"));
                rows.Add(new(catalog.Id, catalog.Name, catalog.Folder, null, catalog.Links.Count));
                continue;
            }
            string? after = null;
            if (snapCat.Root != null)
            {
                var (tree, folder) = snapshot.Place(snapCat.Root);
                after = folder.Length == 0 ? folders[tree] : MediaSources.At(folders[tree], folder);
                foreach (var link in catalog.Links)
                {
                    if (link.Path == null || (!present.Contains(MediaSources.At(after, link.Path)) &&
                        problems.All(p => !MediaSources.At(p.Folder, p.Path).Equals(MediaSources.At(after, link.Path), StringComparison.OrdinalIgnoreCase))))
                        problems.Add(new(after, link.Path ?? link.Link, "missing"));
                }
            }
            else if (catalog.Links.Count > 0)
            {
                problems.Add(new("", $"Katalog „{catalog.Name}“ má obrazové vazby, ale v záloze galerie nemá složku médií.", "catalogMismatch"));
            }
            rows.Add(new(catalog.Id, catalog.Name, catalog.Folder, after, catalog.Links.Count));
        }
        return new("standalone:" + snapshot.Id, fingerprint, rows, problems, snapshot.Files.Count);
    }

    /// <summary>
    /// HER-142-01 (req #6): connects independently restored folders to catalogues ONLY when <see cref="CheckStandalone"/>
    /// found zero problems and the catalogues did not change meanwhile. Never modifies catalogue files or links.
    /// </summary>
    public static void ConnectStandalone(CatalogStore store, MediaConnection confirmed, CancellationToken token = default)
    {
        if (!confirmed.Operation.StartsWith("standalone:", StringComparison.Ordinal))
            throw new MigrationException("planMismatch", "Potvrzený náhled nesouhlasí. Připravte kontrolu znovu.");
        if (confirmed.Problems.Count > 0)
            throw new MigrationException("connectionDamaged", "Obnovené soubory nesouhlasí s vazbami katalogů, proto se nepřipojily. Původní nastavení i katalogy zůstaly beze změny.");
        using (store.Hold(out var now, token))
            if (now.Fingerprint != confirmed.Fingerprint)
                throw new MigrationException("notPaired", "Katalogy se od kontroly změnily. Připojení zkontrolujte znovu.");
        var targets = confirmed.Rows.Where(r => r.After != null).ToDictionary(r => r.Catalog, r => r.After!, StringComparer.Ordinal);
        if (targets.Count == 0) return;
        foreach (var (catalogId, folder) in targets)
            if (!store.Local.SetMediaFolder(catalogId, folder))
                throw new MigrationException("settingsFailed", "Nastavení složek médií se nepodařilo uložit.");
    }

    private static void RequireSame(CatalogSnapshot now, MediaSnapshot snapshot)
    {
        if (snapshot.CatalogBackup == null || now.Fingerprint != snapshot.CatalogBackup.Fingerprint)
            throw new MigrationException("notPaired", "Katalogy v tomto profilu nejsou ty ze spárované zálohy. Nejdřív je obnovte v Nastavení RadimNexusu, potom se vraťte sem. Pokud jste je po obnově už upravili, nastavte složky médií u katalogů ručně.");
    }

    /// <summary>
    /// The user confirmed the folders. Only their paths are noted, together with the end of the restore in one write; neither
    /// the catalogues nor the files change. So the folders are never connected while the restore still says that it waits.
    /// </summary>
    public static void Connect(CatalogStore store, MediaConnection confirmed, CancellationToken token = default)
    {
        var pending = Waiting(store);
        if (pending.Operation != confirmed.Operation) throw new MigrationException("planMismatch", "Potvrzený náhled nesouhlasí. Připravte ho znovu.");
        if (confirmed.Problems.Count > 0) throw new MigrationException("connectionDamaged", "Obnovené soubory nejsou celé, proto se nepřipojily. Obnovte média znovu do jiné prázdné složky.");
        using (store.Hold(out var now, token))
            if (now.Fingerprint != confirmed.Fingerprint) throw new MigrationException("notPaired", "Katalogy se od kontroly změnily. Připojení zkontrolujte znovu.");
        if (!store.Local.ConnectMedia(confirmed.Rows.Where(r => r.After != null).ToDictionary(r => r.Catalog, r => r.After!, StringComparer.Ordinal)))
            throw new MigrationException("settingsFailed", "Nastavení se nepodařilo uložit. Platí dosavadní složky, obnovené obrázky dál čekají na připojení a můžete ho zopakovat.");
    }

    /// <summary>The restored files stay where they are and no catalogue uses them.</summary>
    public static void Dismiss(CatalogStore store)
    {
        _ = Waiting(store);
        if (!store.Local.SetMediaRestore(null)) throw new MigrationException("settingsFailed", "Volbu se nepodařilo uložit. Obnovené obrázky zůstaly na disku a dál čekají na připojení.");
    }
}
