using System.Collections.Concurrent;
using System.Text.Json;
using System.Text.Json.Nodes;
using Microsoft.Win32.SafeHandles;
using RadimHub.Restore;
using RadimHub.Storage;

namespace RadimHub.Archivist;

/// <summary>
/// Where the files of one catalogue lie. An exported catalogue is a folder of its own with the plain names. In the working
/// store all catalogues share one flat folder and their files differ by the prefix; unfinished files, locks and the rename
/// journal stay beside that folder, so it never holds anything but whole files that belong to a backup.
/// </summary>
internal sealed record CatalogPlace(string Folder, string Prefix, string Work)
{
    internal static CatalogPlace Of(string folder) => new(folder, "", folder);
    internal string At(string file) => Path.Combine(Folder, Prefix + file);
    internal string Beside(string file) => Path.Combine(Work, Prefix + file);
}

/// <param name="Id">32 hexadecimal digits given at the creation. It never changes, not even by a backup and a restore.</param>
internal sealed record CatalogIdentity(string Id, string Name);

/// <summary>
/// AR-07A: the working catalogues as one flat private folder, the only shape that the restore of Backup V2 replaces as a
/// whole (see CollectionSnapshot). index.json names the catalogues and is written last, so it alone says which of them
/// exist; a file that it does not know is a rest of an interrupted creation. preferences.json is what may travel with the
/// catalogues to another computer. Paths of this computer belong to <see cref="LocalSettings"/> and never come here.
/// </summary>
internal sealed class CatalogSet(string moduleDirectory)
{
    internal const string ParentName = "managed", CollectionName = "catalogs", IndexName = "index.json", PreferencesName = "preferences.json";
    /// <summary>The restore of Backup V2 accepts no more files in one folder. It is a limit of the host, not of Archivist.</summary>
    internal const int MemberLimit = 64;
    internal const string Format = "radimnexus.archivist.catalogs";
    internal const int Version = 1;
    private const long Reserve = 64L << 20, IndexLimit = 1 << 20;
    private static readonly string[] CatalogFiles = [CatalogFolder.CatalogName, CatalogFolder.SourceName, CatalogFolder.ReportName];

    internal string Module { get; } = Path.GetFullPath(moduleDirectory);
    internal string Parent => Path.Combine(Module, ParentName);
    internal string Folder => Path.Combine(Parent, CollectionName);
    private string At(string name) => Path.Combine(Folder, name);

    internal CatalogPlace Place(string id) => new(Folder, $"c-{id}.", Parent);

    /// <summary>The catalogue and the kind of a file of the folder. Null for the index, the preferences and everything else.</summary>
    internal static (string Id, string File)? Member(string name) =>
        name.Length > 35 && name.StartsWith("c-", StringComparison.Ordinal) && name[34] == '.' && IsId(name[2..34]) && CatalogFiles.Contains(name[35..], StringComparer.Ordinal)
            ? (name[2..34], name[35..]) : null;

    internal static bool IsId(string? id) => id is { Length: 32 } && id.All(char.IsAsciiHexDigitLower);
    internal static bool IsMember(string name) => name is IndexName or PreferencesName || Member(name) != null;

    internal string[] Members()
    {
        try { return [.. Directory.EnumerateFileSystemEntries(Folder).Select(p => Path.GetFileName(p)!).Order(StringComparer.Ordinal)]; }
        catch (DirectoryNotFoundException) { return []; }
    }

    /// <summary>Unfinished files and files without a catalogue that an interrupted operation left. They are never opened.</summary>
    internal int Unfinished()
    {
        try
        {
            var known = Read().Select(e => e.Id).ToHashSet(StringComparer.Ordinal);
            int rests = Members().Count(n => Member(n) is { } member && !known.Contains(member.Id));
            return rests + (Directory.Exists(Parent) ? Directory.EnumerateFiles(Parent, "*.tmp").Count() : 0);
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException or MigrationException) { return 0; }
    }

    /// <summary>The catalogues in the order of their creation. Reading creates nothing: without the folder there are none.</summary>
    internal IReadOnlyList<CatalogIdentity> Read() => Entries(Index(out _));

    private JsonObject? Index(out string? sha)
    {
        sha = null;
        LocalStoragePath.Require(At(IndexName));
        byte[] bytes;
        try { bytes = ReadSmall(At(IndexName)); }
        catch (FileNotFoundException)
        {
            // Catalogues without their list are a damage. Starting over with an empty list would hide them.
            if (Members().Any(n => Member(n) != null)) throw Damaged("Seznam katalogů chybí.");
            return null;
        }
        sha = StrictJson.Sha256(bytes);
        return Parse(bytes);
    }

    internal static JsonObject Parse(byte[] bytes)
    {
        JsonObject root;
        try { root = StrictJson.Parse(bytes) as JsonObject ?? throw Damaged("Seznam katalogů je poškozený."); }
        catch (MigrationException error) when (error.Code != "storeDamaged") { throw Damaged("Seznam katalogů je poškozený.", error); }
        if (StrictJson.Text(root["format"]) != Format || StrictJson.Kind(root["version"]) != JsonValueKind.Number || !int.TryParse(root["version"]!.ToJsonString(), out int version) || version < 1)
            throw Damaged("Seznam katalogů je poškozený.");
        if (version > Version) throw new MigrationException("newerSchema", $"Seznam katalogů má novější verzi {version}. Tato verze zná nejvýš {Version}.");
        _ = Entries(root);
        return root;
    }

    internal static IReadOnlyList<CatalogIdentity> Entries(JsonObject? root)
    {
        if (root == null) return [];
        var result = new List<CatalogIdentity>();
        var ids = new HashSet<string>(StringComparer.Ordinal);
        var names = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var item in root["catalogs"] as JsonArray ?? throw Damaged("Seznam katalogů je poškozený."))
        {
            if (item is not JsonObject entry || StrictJson.Text(entry["id"]) is not { } id || !IsId(id) || !ids.Add(id) ||
                StrictJson.Text(entry["name"]) is not { } name || !CatalogStore.IsName(name) || !names.Add(name)) throw Damaged("Seznam katalogů je poškozený.");
            result.Add(new(id, name));
        }
        return result;
    }

    private static MigrationException Damaged(string what, Exception? inner = null) =>
        new("storeDamaged", what + " Archivist do něj nic nezapíše. Obnovte katalogy ze zálohy RadimNexusu.", inner);

    private static byte[] ReadSmall(string path)
    {
        using var file = new FileStream(FileHandle.ReadReplaceable(path), FileAccess.Read, 1 << 12);
        if (file.Length > IndexLimit) throw Damaged("Seznam katalogů je poškozený.");
        byte[] bytes = new byte[file.Length];
        file.ReadExactly(bytes);
        return bytes;
    }

    /// <summary>Creates the private folders and an empty list. The caller holds the writer gate of the host.</summary>
    internal void Ensure()
    {
        LocalStoragePath.Require(At(IndexName));
        GuardedReplace.EnsureFolder(Module);
        try { RestoreGate.EnsurePrivateRoot(Parent); RestoreGate.EnsurePrivateRoot(Folder); }
        catch (RecoveryRootPermissionsException error)
        {
            throw new MigrationException("notPrivate", "Složka katalogů nemá soukromá oprávnění, obvykle po zkopírování dat z jiného místa. Nic nebylo zapsáno. Data mezi počítači přenášejte zálohou RadimNexusu.", error);
        }
        if (Index(out _) != null) return;
        using (Lock())
            if (Index(out _) == null) Publish(IndexName, StrictJson.Write(new JsonObject { ["format"] = Format, ["version"] = Version, ["catalogs"] = new JsonArray() }), null);
    }

    internal static readonly string Full = $"Další katalog se nevejde. Zálohovat a obnovit jde nejvýš {MemberLimit} souborů katalogů, importovaný katalog má tři a založený zde jeden.";

    /// <summary>One place is kept for the preferences, which may come later.</summary>
    internal bool HasRoom(int files) => Members().Count(n => n != PreferencesName) + 1 + files <= MemberLimit;

    /// <summary>Adds one catalogue: first its whole and verified files, then its name in the list. A failure leaves neither.</summary>
    internal CatalogIdentity Add(string name, IReadOnlyList<(string Name, byte[] Bytes)> files, OutputHooks? hooks, CancellationToken token, Action? lastCheck)
    {
        Ensure();
        using var turn = StoreTurn.Enter(Folder, token);
        using var held = Lock();
        var index = Index(out string? sha)!;
        if (Entries(index).Any(e => e.Name.Equals(name, StringComparison.OrdinalIgnoreCase))) throw new MigrationException("badName", "Katalog s tímto názvem už existuje.");
        if (!HasRoom(files.Count)) throw new MigrationException("tooMany", Full + " Nic nebylo zapsáno.");
        string drive = Path.GetPathRoot(Folder)!;
        if ((hooks?.FreeSpace?.Invoke(drive) ?? new DriveInfo(drive).AvailableFreeSpace) < files.Sum(f => (long)f.Bytes.Length) + Reserve)
            throw new MigrationException("noSpace", "V cíli není dost volného místa. Nic nebylo zapsáno.");
        var entry = new CatalogIdentity(Guid.NewGuid().ToString("N"), name);
        var place = Place(entry.Id);
        var written = new List<(string Path, (uint, ulong) Identity)>();
        try
        {
            foreach (var (file, bytes) in files)
            {
                token.ThrowIfCancellationRequested();
                NewFile.Write(place.At(file), bytes, null, place.Beside($"{file}.{Guid.NewGuid():N}.tmp"));
                written.Add((place.At(file), FileHandle.IdentityOf(place.At(file))));
            }
            hooks?.Step?.Invoke("verify", Folder);
            var there = CatalogFolder.Read(place).Files;
            if (there.Count != files.Count || files.Any(f => !there[f.Name].AsSpan().SequenceEqual(f.Bytes))) throw new MigrationException("stagingDamaged", "Připravený soubor se po zápisu změnil. Nic nebylo publikováno.");
            hooks?.Step?.Invoke("commit", Folder);
            token.ThrowIfCancellationRequested();
            lastCheck?.Invoke();
            index["catalogs"]!.AsArray().Add((JsonNode)new JsonObject { ["id"] = entry.Id, ["name"] = name });
            try { Publish(IndexName, StrictJson.Write(index), sha); }
            catch (Exception error) when (error is IOException or UnauthorizedAccessException)
            {
                // The list itself says whether the replacement took place.
                if (!Read().Contains(entry)) throw;
            }
        }
        catch
        {
            foreach (var (path, identity) in written)
                try { FileHandle.Remove(path, identity); } catch (Exception error) when (error is IOException or UnauthorizedAccessException) { }
            throw;
        }
        hooks?.Step?.Invoke("published", Folder);
        return entry;
    }

    /// <summary>The portable preferences. A missing or damaged file means the defaults and loses no catalogue.</summary>
    internal JsonObject Preferences()
    {
        try { return StrictJson.Parse(ReadSmall(At(PreferencesName))) as JsonObject ?? []; }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException or MigrationException) { return []; }
    }

    /// <remarks>Called from the screen, so it does not wait for a backup or a rename of images; see <see cref="StoreBusyException"/>.</remarks>
    internal void ChangePreferences(Action<JsonObject> change)
    {
        Ensure();
        using var turn = StoreTurn.Enter(Folder, wait: TimeSpan.Zero);
        using var held = Lock();
        string? sha = null;
        try { sha = StrictJson.Sha256(ReadSmall(At(PreferencesName))); } catch (FileNotFoundException) { }
        var note = Preferences();
        change(note);
        byte[] bytes = StrictJson.Write(note);
        if (StrictJson.Sha256(bytes) != sha) Publish(PreferencesName, bytes, sha);
    }

    private SafeFileHandle Lock()
    {
        SafeFileHandle? handle = null;
        TransientFileSystem.Run(() => handle = FileHandle.Lock(Path.Combine(Parent, "store.write.lock")));
        return handle!;
    }

    /// <summary>Writes a small file beside the folder and moves it in by one rename.</summary>
    /// <param name="expected">SHA-256 of the file to replace; null when there is none yet.</param>
    private void Publish(string name, byte[] bytes, string? expected)
    {
        string staging = Path.Combine(Parent, $"{name}.{Guid.NewGuid():N}.tmp");
        if (expected == null) { NewFile.Write(At(name), bytes, null, staging); return; }
        using var parent = FileHandle.Folder(Parent);
        using var folder = FileHandle.Folder(Folder);
        using var file = new FileStream(FileHandle.Create(staging), FileAccess.ReadWrite, 1 << 12);
        try
        {
            file.Write(bytes);
            file.Flush(true);
            TransientFileSystem.Run(() => FileHandle.Replace(file.SafeFileHandle, At(name)), () =>
            {
                FileHandle.RequireFolder(folder, Folder);
                if (StrictJson.Sha256(ReadSmall(At(name))) != expected) throw CatalogStore.ChangedOutside();
            });
        }
        catch { if (FileHandle.IsAt(file.SafeFileHandle, staging) == true) FileHandle.MarkDeleted(file.SafeFileHandle); throw; }
    }

    /// <summary>A rename of images that did not finish. Until it does, the catalogue may name files that are not there.</summary>
    internal bool HasJournal(string id) => Path.Exists(Place(id).Beside(ImageRenameEngine.JournalFileName));

    /// <summary>The journals of all catalogues, also of those that the list does not know or that cannot be read.</summary>
    internal string[] Journals()
    {
        try { return [.. Directory.EnumerateFileSystemEntries(Parent, "*." + ImageRenameEngine.JournalFileName).Order(StringComparer.Ordinal)]; }
        catch (DirectoryNotFoundException) { return []; }
    }
}

/// <summary>Another operation of this process has the catalogues and did not finish in time. Nothing was changed.</summary>
internal sealed class StoreBusyException() : IOException(Text)
{
    internal const string Text = "Katalogy právě používá jiná operace RadimNexusu, například záloha nebo přejmenování obrázků.";
}

/// <summary>
/// The one turn for everything that has to see or change the catalogues and the originals as a whole: a snapshot with its
/// backup, a save, a rename of images and its recovery. Whoever comes meanwhile waits, or is refused before its first
/// change. The turn is not reentrant and has no hidden owner: an operation of more steps holds a <see cref="StoreLease"/>
/// and hands it over. Programs outside are kept apart by the files themselves.
/// <para>Order of the locks, always the same: the writer gate of the host, this turn, the locks of the files. A snapshot only
/// reads and takes no gate. A restore never takes the turn, it owns the gate exclusively; so nobody waits for the gate with
/// the turn in hand.</para>
/// </summary>
internal static class StoreTurn
{
    private static readonly ConcurrentDictionary<string, SemaphoreSlim> Turns = new(StringComparer.OrdinalIgnoreCase);
    internal static TimeSpan Wait { get; set; } = TimeSpan.FromSeconds(30);
    /// <summary>Test seam: the turn is taken, the caller is about to wait for it.</summary>
    internal static Action? Waiting { get; set; }

    internal static IDisposable Enter(string folder, CancellationToken token = default, TimeSpan? wait = null)
    {
        var turn = Turns.GetOrAdd(folder, _ => new(1, 1));
        if (!turn.Wait(0, token))
        {
            Waiting?.Invoke();
            if (!turn.Wait(wait ?? Wait, token)) throw new StoreBusyException();
        }
        return new Lease(turn);
    }

    private sealed class Lease(SemaphoreSlim turn) : IDisposable
    {
        private SemaphoreSlim? _turn = turn;
        public void Dispose() => Interlocked.Exchange(ref _turn, null)?.Release();
    }
}
