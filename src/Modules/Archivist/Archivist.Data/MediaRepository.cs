using System.Globalization;
using System.Security.Cryptography;
using System.Text.Json.Nodes;
using Microsoft.Win32.SafeHandles;
using RadimHub.Storage;

namespace RadimHub.Archivist;

public enum RepositoryState
{
    NotSet,
    /// <summary>A repository of a known version.</summary>
    Ready,
    /// <summary>An empty folder, a repository can be started in it.</summary>
    Empty,
    Missing,
    /// <summary>Something else is in the folder.</summary>
    Foreign,
    Newer,
    Damaged,
    /// <summary>A link, an alias or a kind of drive that is not used.</summary>
    Refused,
    NoAccess
}

/// <param name="Folder">The path as it will be used, for example without a letter of a network drive.</param>
public sealed record RepositoryLook(RepositoryState State, string? Folder, string? Id = null, DateTimeOffset? CreatedUtc = null);

/// <summary>A manifest in the repository. Snapshot is null when it cannot be used and Problem says why.</summary>
public sealed record SnapshotEntry(string Name, MediaSnapshot? Snapshot, string? Problem);

/// <param name="Kind">missing, length, content or unreadable.</param>
public sealed record DamagedObject(string Sha256, string Kind, IReadOnlyList<string> Snapshots)
{
    /// <summary>Where the object lies in the repository.</summary>
    public string Place => MediaRepository.PlaceOf(Sha256);
}

/// <summary>What a complete check of a repository found. Nothing was repaired or deleted.</summary>
/// <param name="Orphans">Objects that no valid manifest names, for example after an interrupted backup. They do no harm.</param>
/// <param name="Unknown">Things that do not belong to a repository.</param>
public sealed record RepositoryCheck(DateTimeOffset AtUtc, string RepositoryId, int Snapshots, int Objects, long Bytes, IReadOnlyList<SnapshotEntry> BadSnapshots,
    IReadOnlyList<DamagedObject> Damaged, IReadOnlyList<string> Orphans, IReadOnlyList<string> Unknown, int Unfinished)
{
    public bool Healthy => BadSnapshots.Count == 0 && Damaged.Count == 0;
}

/// <param name="Phase">What is being done, as a text for the user.</param>
public sealed record MediaProgress(string Phase, int Files, int AllFiles, long Bytes, long AllBytes, int Reused = 0)
{
    public double Share => AllBytes > 0 ? Math.Min(1, Bytes / (double)AllBytes) : AllFiles > 0 ? Math.Min(1, Files / (double)AllFiles) : 0;
}

/// <summary>
/// AR-07B: the versioned repository of originals in a folder chosen by the user, outside Backup V2. Contents lie under their
/// SHA-256 once and never change; a manifest of a snapshot is written last, so an interrupted backup leaves at most contents
/// that nobody names. Nothing here deletes a manifest or an object. Looking and reading need no lock, writing needs
/// <see cref="RepositoryLock"/>.
/// <code>
/// repository.json   objects/sha256/ab/ab…   snapshots/{id}.json   staging/{operation}/   repository.lock
/// </code>
/// </summary>
public sealed class MediaRepository : IDisposable
{
    public const string Format = "radimnexus.archivist.media-repository";
    public const int Version = 1;
    internal const string IndexName = "repository.json", LockName = "repository.lock", StagingName = "staging";
    private const string ObjectsName = "objects", HashName = "sha256", SnapshotsName = "snapshots";
    private static readonly string[] Skeleton = [ObjectsName, SnapshotsName, StagingName, LockName];

    private readonly List<SafeFileHandle> _held = [];
    private readonly (uint, ulong) _identity;
    internal MediaHooks Hooks { get; }

    private MediaRepository(string folder, MediaHooks? hooks)
    {
        Folder = folder;
        Hooks = hooks ?? MediaHooks.None;
        try
        {
            // Held without delete sharing: the folders can be neither renamed nor exchanged for links while they are used.
            foreach (string place in (string[])[folder, Objects, Hashes, SnapshotFolder]) _held.Add(FileHandle.Folder(place));
            _identity = FileHandle.Identity(_held[0]);
            var content = SealedJson.Read(ReadSmall(Path.Combine(folder, IndexName)), Format, Version, "Úložiště médií", "repositoryDamaged");
            if (content.Count != 4 || StrictJson.Text(content["id"]) is not { } id || !CatalogSet.IsId(id) || MediaSnapshot.Time(StrictJson.Text(content["createdUtc"])) is not { } created)
                throw new MigrationException("repositoryDamaged", "Úložiště médií je poškozené nebo není od RadimNexusu.");
            (Id, CreatedUtc) = (id, created);
            if (Directory.Exists(Staging)) _held.Add(FileHandle.Folder(Staging));
        }
        catch { Dispose(); throw; }
    }

    /// <summary>The folder for unfinished files is empty between the operations, so a copy of the repository often comes without it. Only a writer needs it.</summary>
    internal void EnsureStaging()
    {
        if (Directory.Exists(Staging)) return;
        Directory.CreateDirectory(Staging);
        _held.Add(FileHandle.Folder(Staging));
    }

    public string Folder { get; }
    /// <summary>The identity of the repository, whatever its path is now and whoever uses it.</summary>
    public string Id { get; } = "";
    public DateTimeOffset CreatedUtc { get; }
    private string Objects => Path.Combine(Folder, ObjectsName);
    private string Hashes => Path.Combine(Folder, ObjectsName, HashName);
    private string SnapshotFolder => Path.Combine(Folder, SnapshotsName);
    internal string Staging => Path.Combine(Folder, StagingName);

    /// <summary>The unfinished files of an operation are really gone. False also when the repository does not answer.</summary>
    internal bool IsCleared(string operation) => MediaPlace.IsGone(Path.Combine(Staging, operation), Folder, _identity, Hooks);

    internal static string PlaceOf(string sha) => $"{ObjectsName}/{HashName}/{sha[..2]}/{sha}";
    internal string ObjectPath(string sha) => Path.Combine(Hashes, sha[..2], sha);

    public void Dispose()
    {
        foreach (var handle in _held) handle.Dispose();
        _held.Clear();
    }

    // ---- Choice of the folder -----------------------------------------------------------------------------------------------

    /// <summary>What the folder is now. Writes nothing. It may take long on a network, so it does not belong on the UI thread.</summary>
    public static RepositoryLook Look(string? folder)
    {
        if (string.IsNullOrEmpty(folder)) return new(RepositoryState.NotSet, null);
        try
        {
            string full = MediaPlace.Repository(folder);
            using (FileHandle.Folder(full)) { }
            if (!Path.Exists(Path.Combine(full, IndexName))) return new(IsEmpty(full) ? RepositoryState.Empty : RepositoryState.Foreign, full);
            try { using var repository = new MediaRepository(full, null); return new(RepositoryState.Ready, full, repository.Id, repository.CreatedUtc); }
            catch (MigrationException error) { return new(error.Code == "newerFormat" ? RepositoryState.Newer : IsOurs(full) ? RepositoryState.Damaged : RepositoryState.Foreign, full); }
            catch (FileNotFoundException) { return new(IsOurs(full) ? RepositoryState.Damaged : RepositoryState.Foreign, full); }
        }
        catch (PathRefusedException) { return new(RepositoryState.Refused, folder); }
        catch (Exception error) when (error is FileNotFoundException or DirectoryNotFoundException or DriveNotFoundException) { return new(RepositoryState.Missing, folder); }
        catch (UnauthorizedAccessException) { return new(RepositoryState.NoAccess, folder); }
        catch (Exception error) when (error is IOException or ArgumentException or NotSupportedException) { return new(RepositoryState.Missing, folder); }
    }

    // An initialisation that was interrupted leaves only its own empty folders.
    private static bool IsEmpty(string folder) => Directory.EnumerateFileSystemEntries(folder).All(e =>
        Skeleton.Contains(Path.GetFileName(e), StringComparer.Ordinal) && (File.GetAttributes(e) & FileAttributes.ReparsePoint) == 0 && (!Directory.Exists(e) ? new FileInfo(e).Length == 0 : !Directory.EnumerateFiles(e, "*", SearchOption.AllDirectories).Any()));

    private static bool IsOurs(string folder)
    {
        try { return StrictJson.Text((StrictJson.Parse(ReadSmall(Path.Combine(folder, IndexName))) as JsonObject)?["format"]) == Format || Directory.Exists(Path.Combine(folder, ObjectsName, HashName)) && Directory.Exists(Path.Combine(folder, SnapshotsName)); }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException or MigrationException) { return false; }
    }

    /// <summary>A repository or what is left of one inside a folder with originals would back up backups.</summary>
    internal static bool LooksLikeOne(string folder) => File.Exists(Path.Combine(folder, IndexName)) && Directory.Exists(Path.Combine(folder, ObjectsName, HashName)) && Directory.Exists(Path.Combine(folder, SnapshotsName));

    /// <summary>Starts a repository in an empty folder that the user confirmed. Anything else in the folder refuses it.</summary>
    public static MediaRepository Create(string folder) => Create(folder, null);

    internal static MediaRepository Create(string folder, MediaHooks? hooks)
    {
        string? full = null;
        try
        {
            full = MediaPlace.Repository(folder);
            using var held = FileHandle.Folder(full);
            if (!IsEmpty(full)) throw new MigrationException("notEmpty", "Složka není prázdná. Nic se v ní nezměnilo, zvolte jinou prázdnou složku.");
            using var owner = FileHandle.OwnerLock(Path.Combine(full, LockName)); // two computers could start it at once
            if (Path.Exists(Path.Combine(full, IndexName)) || !IsEmpty(full)) throw new MigrationException("notEmpty", "Složka není prázdná. Nic se v ní nezměnilo, zvolte jinou prázdnou složku.");
            foreach (string place in (string[])[Path.Combine(full, ObjectsName), Path.Combine(full, ObjectsName, HashName), Path.Combine(full, SnapshotsName), Path.Combine(full, StagingName)]) Directory.CreateDirectory(place);
            hooks?.At("initialise", full);
            byte[] bytes = SealedJson.Write(new JsonObject { ["format"] = Format, ["version"] = Version, ["id"] = Guid.NewGuid().ToString("N"), ["createdUtc"] = MediaSnapshot.Time(DateTime.UtcNow) });
            Publish(Path.Combine(full, StagingName, $"{Guid.NewGuid():N}.tmp"), Path.Combine(full, IndexName), bytes, hooks ?? MediaHooks.None);
            return new(full, hooks);
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException) { throw MediaPlace.Failure(error, "Úložiště médií se nepodařilo založit"); }
    }

    public static MediaRepository Open(string folder) => Open(folder, null);

    internal static MediaRepository Open(string folder, MediaHooks? hooks)
    {
        try { return new(MediaPlace.Repository(folder), hooks); }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException) { throw MediaPlace.Failure(error, "Úložiště médií není dostupné"); }
    }

    // ---- Snapshots ----------------------------------------------------------------------------------------------------------

    /// <summary>Every manifest, the newest first. One that cannot be used is in the list as well, with the reason.</summary>
    public IReadOnlyList<SnapshotEntry> Snapshots(CancellationToken token = default)
    {
        string[] files;
        try { files = [.. Directory.EnumerateFileSystemEntries(SnapshotFolder).Select(p => Path.GetFileName(p)!)]; }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException) { throw MediaPlace.Failure(error, "Seznam záloh médií nelze přečíst"); }
        var result = new List<SnapshotEntry>();
        foreach (string name in files)
        {
            token.ThrowIfCancellationRequested();
            if (!name.EndsWith(".json", StringComparison.Ordinal) || !CatalogSet.IsId(name[..^5])) continue; // reported by the check as unknown
            try { result.Add(new(name, Snapshot(name[..^5]), null)); }
            catch (MigrationException error) { result.Add(new(name, null, error.Message)); }
        }
        return [.. result.OrderByDescending(e => e.Snapshot?.CreatedUtc ?? DateTimeOffset.MinValue).ThenBy(e => e.Name, StringComparer.Ordinal)];
    }

    /// <summary>Reads and checks one manifest. It must belong to this repository and carry the identity of its name.</summary>
    public MediaSnapshot Snapshot(string id)
    {
        if (!CatalogSet.IsId(id)) throw new MigrationException("snapshotDamaged", "Neplatná identita zálohy médií.");
        MediaSnapshot snapshot;
        try { snapshot = MediaSnapshot.Read(ReadAll(Path.Combine(SnapshotFolder, id + ".json"), StrictJson.MaxBytes)); }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException) { throw MediaPlace.Failure(error, "Záznam zálohy médií nelze přečíst"); }
        return snapshot.Id == id && snapshot.RepositoryId == Id ? snapshot : throw new MigrationException("snapshotDamaged", "Záznam zálohy médií patří jinému úložišti nebo jiné záloze.");
    }

    /// <summary>The last step of a backup. From the rename on the snapshot exists, so a later trouble must not be told as a failure of the backup.</summary>
    internal MediaSnapshot Add(RepositoryLock held, MediaSnapshot snapshot)
    {
        held.Require(this);
        byte[] bytes = snapshot.ToBytes();
        _ = MediaSnapshot.Read(bytes); // what is written is what the strict reading accepts
        string target = Path.Combine(SnapshotFolder, snapshot.Id + ".json");
        try { Publish(held.Temporary(), target, bytes, Hooks, () => held.Require(this)); }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException) { throw MediaPlace.Failure(error, "Záznam zálohy médií se nepodařilo zapsat, záloha nevznikla"); }
        return snapshot;
    }

    /// <summary>A small file written beside, checked and moved to its name in one step. Nothing is replaced.</summary>
    private static void Publish(string staging, string target, byte[] bytes, MediaHooks hooks, Action? lastCheck = null)
    {
        using var file = new FileStream(FileHandle.Create(staging), FileAccess.ReadWrite, 1 << 16);
        try
        {
            file.Write(bytes);
            file.Flush(true);
            file.Position = 0;
            if (file.Length != bytes.Length || Convert.ToHexStringLower(SHA256.HashData(file)) != StrictJson.Sha256(bytes)) throw new IOException("Zapsaný soubor nesouhlasí.");
            hooks.At("publish", target);
            lastCheck?.Invoke();
            try { TransientFileSystem.Run(() => { FileHandle.Rename(file.SafeFileHandle, target); hooks.At("published", target); }); }
            catch (Exception error) when (error is IOException or UnauthorizedAccessException)
            {
                // A network can lose the answer to a rename that took place. The file itself knows its name.
                bool? there;
                try { there = FileHandle.IsAt(file.SafeFileHandle, target); } catch (IOException) { there = null; }
                if (there == true) return;
                if (there == null) throw new MigrationException("publishUncertain", "Není jisté, zda se záznam zálohy médií zapsal. Otevřete seznam záloh znovu a zkontrolujte ho.", error);
                throw;
            }
        }
        catch (Exception error) when (error is not MigrationException { Code: "publishUncertain" })
        {
            try { if (FileHandle.IsAt(file.SafeFileHandle, staging) == true) FileHandle.MarkDeleted(file.SafeFileHandle); } catch (IOException) { }
            throw;
        }
    }

    // ---- Objects ------------------------------------------------------------------------------------------------------------

    /// <summary>The ordinary files that stand at the place of an object, with their lengths. It says nothing about their content.</summary>
    /// <param name="unknown">Collects what is not at the place of any object.</param>
    internal Dictionary<string, long> Inventory(CancellationToken token, List<string>? unknown = null)
    {
        var result = new Dictionary<string, long>(StringComparer.Ordinal);
        try
        {
            foreach (var prefix in new DirectoryInfo(Hashes).EnumerateFileSystemInfos("*", Everything))
            {
                token.ThrowIfCancellationRequested();
                if (prefix is not DirectoryInfo folder || (prefix.Attributes & FileAttributes.ReparsePoint) != 0 || prefix.Name is not [var a, var b] || !char.IsAsciiHexDigitLower(a) || !char.IsAsciiHexDigitLower(b))
                { unknown?.Add($"{ObjectsName}/{HashName}/{prefix.Name}"); continue; }
                foreach (var entry in folder.EnumerateFileSystemInfos("*", Everything))
                    if (entry is FileInfo file && (entry.Attributes & (FileAttributes.ReparsePoint | FileAttributes.Offline)) == 0 && MediaSnapshot.IsHash(entry.Name) && entry.Name.StartsWith(prefix.Name, StringComparison.Ordinal)) result[entry.Name] = file.Length;
                    else unknown?.Add($"{ObjectsName}/{HashName}/{prefix.Name}/{entry.Name}");
            }
            return result;
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException) { throw MediaPlace.Failure(error, "Obsah úložiště médií nelze přečíst"); }
    }
    private static readonly EnumerationOptions Everything = new() { AttributesToSkip = 0, IgnoreInaccessible = false };

    /// <summary>
    /// Whether an object that is held open here stays what it is. On a drive of this computer the system refuses every other
    /// program the writing, the deleting and the renaming. In a network folder only the server knows who else reaches the file,
    /// and after a lost connection it lets the handle go.
    /// </summary>
    internal static bool HoldsObjects(string folder) => !folder.StartsWith(@"\\", StringComparison.Ordinal);

    internal FileStream OpenObject(string sha) => new(FileHandle.Read(ObjectPath(sha)), FileAccess.Read, 1);

    /// <summary>Reads a whole object. Null when the content is the one of its name, otherwise the kind of the damage.</summary>
    internal string? Damage(string sha, long length, byte[] buffer, CancellationToken token, Action<int>? read = null)
    {
        string? damage = Damage(sha, length, buffer, token, out var file, read);
        file?.Dispose();
        return damage;
    }

    /// <param name="whole">The object when it is right, still open since it was read; the caller closes it.</param>
    internal string? Damage(string sha, long length, byte[] buffer, CancellationToken token, out FileStream? whole, Action<int>? read = null)
    {
        whole = null;
        try
        {
            var file = OpenObject(sha);
            try
            {
                if (Damage(file, sha, length, buffer, token, read) is { } damage) return damage;
                whole = file;
                return null;
            }
            finally { if (whole == null) file.Dispose(); }
        }
        catch (Exception error) when (error is FileNotFoundException or DirectoryNotFoundException) { return "missing"; }
        catch (PathRefusedException) { return "unreadable"; }
        catch (UnauthorizedAccessException) { return "unreadable"; }
        catch (IOException error) when ((error.HResult & 0xFFFF) is 23 or 1117) { return "unreadable"; } // a defect of the medium, not of the connection
    }

    internal static string? Damage(FileStream file, string sha, long length, byte[] buffer, CancellationToken token, Action<int>? read = null)
    {
        if (file.Length != length) return "length";
        file.Position = 0;
        using var hash = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
        for (int count; (count = file.Read(buffer)) > 0; read?.Invoke(count)) { token.ThrowIfCancellationRequested(); hash.AppendData(buffer, 0, count); }
        return Convert.ToHexStringLower(hash.GetHashAndReset()) == sha ? null : "content";
    }

    /// <summary>What stands at the place of an object now, without reading its content. Null when it is no ordinary file.</summary>
    internal FileFacts? ObjectFacts(string sha)
    {
        try { using var handle = FileHandle.ReadReplaceable(ObjectPath(sha)); return FileHandle.Facts(handle); }
        catch (Exception error) when (error is FileNotFoundException or PathRefusedException or UnauthorizedAccessException) { return null; }
    }

    internal const string ObjectKey = "archivist.object";

    internal static MigrationException DamagedObjectFound(string sha, string kind)
    {
        var error = new MigrationException("objectDamaged",
        $"Objekt v úložišti {(kind switch { "missing" => "chybí", "length" => "má jinou délku", "content" => "má jiný obsah", _ => "nejde přečíst" })}: {PlaceOf(sha)}. Operace skončila, nic se nepřepsalo. " +
        "Vraťte na jeho místo neporušenou kopii z jiné zálohy úložiště. Když ji nemáte, přesuňte poškozený soubor mimo úložiště a spusťte zálohu médií: pokud originál ještě existuje, uloží se znovu.");
        error.Data[ObjectKey] = sha;
        return error;
    }

    /// <summary>
    /// Reads every manifest and every object that it names, each object once. Backups of this repository wait meanwhile. It
    /// repairs and deletes nothing.
    /// </summary>
    public RepositoryCheck Verify(IProgress<MediaProgress>? progress = null, CancellationToken token = default)
    {
        using var held = RepositoryLock.Enter(this, Guid.NewGuid().ToString("N"));
        var entries = Snapshots(token);
        var users = new Dictionary<string, (long Length, List<string> Snapshots)>(StringComparer.Ordinal);
        var conflicts = new HashSet<string>(StringComparer.Ordinal);
        foreach (var snapshot in entries.Select(e => e.Snapshot).OfType<MediaSnapshot>())
            foreach (var (sha, length) in snapshot.Objects())
            {
                if (!users.TryGetValue(sha, out var user)) users[sha] = user = (length, []);
                else if (user.Length != length) conflicts.Add(sha);
                user.Snapshots.Add(snapshot.Id);
            }
        var unknown = new List<string>();
        var there = Inventory(token, unknown);
        long all = users.Values.Sum(u => u.Length), done = 0;
        int files = 0;
        byte[] buffer = new byte[1 << 20];
        var damaged = new List<DamagedObject>();
        foreach (var (sha, (length, snapshots)) in users.OrderBy(u => u.Key, StringComparer.Ordinal))
        {
            token.ThrowIfCancellationRequested();
            Hooks.At("verify", sha);
            string? damage;
            try { damage = conflicts.Contains(sha) ? "length" : Damage(sha, length, buffer, token, count => progress?.Report(new("Ověřuji obsah úložiště", files, users.Count, done += count, all))); }
            catch (Exception error) when (error is IOException) { throw MediaPlace.Failure(error, "Ověření úložiště se přerušilo"); }
            if (damage != null) damaged.Add(new(sha, damage, snapshots));
            progress?.Report(new("Ověřuji obsah úložiště", ++files, users.Count, done, all));
        }
        held.Require(this);
        int unfinished;
        try
        {
            foreach (string entry in Directory.EnumerateFileSystemEntries(Folder).Select(p => Path.GetFileName(p)!)) if (entry != IndexName && !Skeleton.Contains(entry, StringComparer.Ordinal)) unknown.Add(entry);
            foreach (string entry in Directory.EnumerateFileSystemEntries(SnapshotFolder).Select(p => Path.GetFileName(p)!)) if (!entry.EndsWith(".json", StringComparison.Ordinal) || !CatalogSet.IsId(entry[..^5])) unknown.Add($"{SnapshotsName}/{entry}");
            unfinished = Directory.EnumerateFileSystemEntries(Staging).Count(p => Path.GetFileName(p) != held.Operation);
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException) { throw MediaPlace.Failure(error, "Ověření úložiště se přerušilo"); }
        return new(DateTimeOffset.UtcNow, Id, entries.Count(e => e.Snapshot != null), users.Count, all, [.. entries.Where(e => e.Snapshot == null)], damaged,
            [.. there.Keys.Where(sha => !users.ContainsKey(sha)).Order(StringComparer.Ordinal)], [.. unknown.Order(StringComparer.Ordinal)], unfinished);
    }

    private static byte[] ReadSmall(string path) => ReadAll(path, 1 << 16);
    private static byte[] ReadAll(string path, long limit)
    {
        using var file = new FileStream(FileHandle.Read(path), FileAccess.Read, 1 << 16);
        if (file.Length > limit) throw new MigrationException("tooLarge", "Soubor překračuje limit velikosti.");
        byte[] bytes = new byte[file.Length];
        file.ReadExactly(bytes);
        return bytes;
    }
}

/// <summary>
/// The one writer of a repository, also among more profiles and computers. What excludes the others is the open handle of
/// the file, kept by the system or by the server of the network folder, not that the file exists. It ends with its process
/// or its connection, so a file that was left behind locks nothing, and a running one is never taken over, however old it is.
/// The content only tells the others who is working. The owner has a folder of its own for unfinished files.
/// </summary>
internal sealed class RepositoryLock : IDisposable
{
    private readonly MediaRepository _repository;
    private readonly FileStream _file;
    private readonly (uint, ulong) _identity;
    private SafeFileHandle? _staging;
    private readonly string _folder;
    private int _next;

    internal string Operation { get; }

    private RepositoryLock(MediaRepository repository, FileStream file, string operation)
    {
        (_repository, _file, Operation) = (repository, file, operation);
        _folder = Path.Combine(repository.Staging, operation);
        _identity = FileHandle.Identity(file.SafeFileHandle);
        byte[] note = StrictJson.Write(new JsonObject { ["operation"] = operation, ["computer"] = Environment.MachineName, ["startedUtc"] = MediaSnapshot.Time(DateTime.UtcNow) });
        file.SetLength(0);
        file.Write(note);
        file.Flush(true);
    }

    internal static RepositoryLock Enter(MediaRepository repository, string operation)
    {
        string path = Path.Combine(repository.Folder, MediaRepository.LockName);
        FileStream? file = null;
        try { file = new(FileHandle.OwnerLock(path), FileAccess.ReadWrite, 1); repository.EnsureStaging(); return new(repository, file, operation); }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException)
        {
            file?.Dispose();
            if ((error.HResult & 0xFFFF) is not (32 or 33) || error is UnauthorizedAccessException) throw MediaPlace.Failure(error, "Úložiště médií nelze zamknout pro zápis");
            throw new MigrationException("repositoryBusy", $"Úložiště médií právě používá jiná operace{Owner(path)}. Nic se nezměnilo, zkuste to po jejím dokončení.", error);
        }
    }

    private static string Owner(string path)
    {
        try
        {
            using var file = new FileStream(FileHandle.ReadShared(path), FileAccess.Read, 1);
            byte[] bytes = new byte[Math.Min(file.Length, 4096)];
            file.ReadExactly(bytes);
            if (StrictJson.Parse(bytes) is not JsonObject note || StrictJson.Text(note["computer"]) is not { Length: > 0 } computer) return "";
            return $" (počítač {computer}" + (MediaSnapshot.Time(StrictJson.Text(note["startedUtc"])) is { } since ? $", od {since.ToLocalTime().ToString("d. M. yyyy H:mm", CultureInfo.GetCultureInfo("cs-CZ"))}" : "") + ")";
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException or MigrationException) { return ""; }
    }

    /// <summary>The lock still holds. After a lost connection the handle is dead, so a backup cannot go on as if nothing had happened.</summary>
    internal void Require(MediaRepository owner)
    {
        if (owner != _repository) throw new InvalidOperationException("Zámek patří jinému úložišti.");
        try
        {
            byte[] bytes = new byte[_file.Length];
            _file.Position = 0;
            _file.ReadExactly(bytes);
            if (StrictJson.Text((StrictJson.Parse(bytes) as JsonObject)?["operation"]) == Operation && FileHandle.IdentityOf(Path.Combine(owner.Folder, MediaRepository.LockName)) == _identity) return;
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException or MigrationException or ObjectDisposedException)
        { throw new MigrationException("lockLost", "Spojení s úložištěm médií se přerušilo. Záloha nevznikla, spusťte ji znovu.", error); }
        throw new MigrationException("lockLost", "Zámek úložiště médií převzal někdo jiný. Záloha nevznikla, spusťte ji znovu.");
    }

    /// <summary>A new name for an unfinished file of this operation.</summary>
    internal string Temporary()
    {
        if (_staging == null)
        {
            Directory.CreateDirectory(_folder);
            _staging = FileHandle.Folder(_folder, owned: true);
        }
        return Path.Combine(_folder, string.Create(CultureInfo.InvariantCulture, $"{++_next:000000}.tmp"));
    }

    /// <summary>Removes what an earlier operation left. The caller proves by its own note that the operation was its own; those of others stay.</summary>
    /// <returns>Nothing of it is left. Otherwise the note has to stay for the next attempt.</returns>
    internal bool RemoveUnfinished(string operation)
    {
        if (!CatalogSet.IsId(operation) || operation == Operation) return false;
        string folder = Path.Combine(_repository.Staging, operation);
        try
        {
            using var held = FileHandle.Folder(folder, owned: true);
            foreach (string file in Directory.EnumerateFiles(folder, "*.tmp")) { using var one = FileHandle.Owned(file); FileHandle.MarkDeleted(one); }
            if (!Directory.EnumerateFileSystemEntries(folder).Any()) FileHandle.MarkDeleted(held);
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException) { } // it harms nothing and the check of the repository counts it
        return _repository.IsCleared(operation);
    }

    public void Dispose()
    {
        try
        {
            if (_staging != null) _repository.Hooks.At("removeStaging", _folder);
            if (_staging != null && !Directory.EnumerateFileSystemEntries(_folder).Any()) FileHandle.MarkDeleted(_staging);
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException) { }
        _staging?.Dispose();
        try { _file.SetLength(0); } catch (Exception error) when (error is IOException or UnauthorizedAccessException or ObjectDisposedException) { }
        try { _file.Dispose(); } catch (IOException) { }
    }
}
