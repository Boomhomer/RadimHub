using System.Text.Json.Nodes;
using RadimHub.Restore;
using RadimHub.Storage;

namespace RadimHub.Archivist;

/// <summary>A catalogue opened for work. The content can be edited; the identity of the file it came from cannot.</summary>
public sealed class OpenCatalog
{
    internal OpenCatalog(CatalogIdentity entry, CatalogPlace place, CatalogFolder.Content content)
    {
        Entry = entry;
        Place = place;
        Catalog = content.Catalog;
        Origin = content.Origin;
        Evidence = EvidenceOf(Catalog);
        Hashes = content.Files.ToDictionary(f => f.Key, f => StrictJson.Sha256(f.Value), StringComparer.Ordinal);
        if (content.Files.TryGetValue(CatalogFolder.ReportName, out byte[]? report)) Report = StrictJson.Parse(report, NativeCatalog.MaxDepth).AsObject();
    }

    public string Name => Entry.Name;
    /// <summary>The permanent identity of the catalogue, the same after a backup and a restore.</summary>
    public string Id => Entry.Id;
    /// <summary>The folder that this catalogue shares with the others.</summary>
    public string Folder => Place.Folder;
    internal CatalogIdentity Entry { get; }
    internal CatalogPlace Place { get; }
    public NativeCatalog Catalog { get; }
    public CatalogOrigin Origin { get; internal set; }
    /// <summary>The report of the import, null for a catalogue started here. Private, it contains original values.</summary>
    public JsonObject? Report { get; }
    internal string Evidence { get; }
    /// <summary>The revision of the whole catalogue: SHA-256 of catalog.json and of the evidence, if there is any.</summary>
    internal Dictionary<string, string> Hashes { get; }
    /// <summary>SHA-256 of a catalogue whose save ended without a certain result, so that the next attempt recognises it.</summary>
    internal string? Attempted { get; set; }

    /// <summary>What the import proved. Ordinary work adds to the catalogue, it never rewrites this.</summary>
    internal static string EvidenceOf(NativeCatalog catalog) => StrictJson.Sha256(StrictJson.Write(new JsonArray(
        catalog.Source.DeepClone(), catalog.Identities.DeepClone(), catalog.SetAside.DeepClone(), catalog.Media?.DeepClone())));
}

/// <param name="ThumbnailBytes">Null when the folder cannot be read now.</param>
/// <param name="MapTileBytes">Null when the folder cannot be read now.</param>
/// <param name="Problem">Why the catalogues cannot be used, as a text for the user.</param>
public sealed record StoreSurvey(int Catalogs, long CatalogBytes, long? ThumbnailBytes, long? MapTileBytes, string? Problem);

/// <summary>What the disk says about an opened catalogue. Busy means that the files cannot be read now, so nothing is known.</summary>
public enum OutsideState { Same, Changed, Busy }

/// <summary>
/// The working catalogues of the module, all in one flat folder that a backup takes and a restore replaces as a whole, see
/// <see cref="CatalogSet"/>. Looking creates nothing. Creating and importing only ever add new files; <see cref="Commit"/>
/// and <see cref="Save"/> are the only operations that replace a file of a catalogue, and only the catalog.json that was
/// opened. The source and the report of an import are never written again.
/// </summary>
public sealed class CatalogStore
{
    private readonly CatalogSet _set;
    private readonly LocalSettings _settings;
    private readonly Dictionary<string, string> _ids = new(StringComparer.OrdinalIgnoreCase);
    private readonly Func<IDisposable>? _enterWriter;

    /// <param name="moduleDirectory">The data folder of the module.</param>
    /// <param name="enterWriter">The shared restore gate of the host. It refuses while data are being restored.</param>
    public CatalogStore(string moduleDirectory, Func<IDisposable>? enterWriter = null) : this(moduleDirectory, enterWriter, null) { }

    internal CatalogStore(string moduleDirectory, Func<IDisposable>? enterWriter, OutputHooks? hooks)
    {
        _set = new(moduleDirectory);
        _settings = new(Path.Combine(_set.Module, "workspace.json"), Enter);
        _enterWriter = enterWriter;
        Hooks = hooks;
    }

    /// <summary>The folder with the catalogues.</summary>
    public string Root => _set.Folder;
    /// <summary>The data folder of the module. Local settings and caches lie here, outside <see cref="Root"/>.</summary>
    public string ModuleDirectory => _set.Module;
    /// <summary>Test seam.</summary>
    internal OutputHooks? Hooks { get; set; }

    /// <summary>The catalogues of the list, whatever their state. Empty also when the list cannot be read, see <see cref="Problem"/>.</summary>
    public IReadOnlyList<string> Names()
    {
        try { return [.. _set.Read().Select(e => e.Name).Order(StringComparer.CurrentCultureIgnoreCase)]; }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException or MigrationException) { return []; }
    }

    /// <summary>Why the list of catalogues cannot be used, as a text for the user. Null when it can or when there is none yet.</summary>
    public string? Problem
    {
        get
        {
            try { _set.Read(); return null; }
            catch (MigrationException error) { return error.Message; }
            catch (PathRefusedException error) { return Redirected(error).Message; }
            catch (Exception error) when (error is IOException or UnauthorizedAccessException) { return "Seznam katalogů teď nelze přečíst. " + error.Message; }
        }
    }

    /// <summary>Unfinished files that an interrupted operation left here. They are never opened.</summary>
    public int Unfinished => _set.Unfinished();

    /// <summary>
    /// Why no catalogue can be added now, as a text for the user: the store is damaged or not available, or it is full. It is a
    /// question about the store, no name would change the answer, so it is asked before a name is looked for.
    /// </summary>
    /// <param name="files">How many files the new catalogue will have: one when it is started here, three when it is imported.</param>
    public string? CreationProblem(int files = 1)
    {
        if (Problem is { } problem) return problem;
        try { return _set.HasRoom(files) ? null : CatalogSet.Full; }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException) { return "Složku katalogů teď nelze přečíst. " + error.Message; }
    }

    /// <summary>Null when a new catalogue may have this name, otherwise a text for the user. Says nothing about the store, see <see cref="CreationProblem"/>.</summary>
    public string? NameProblem(string name) =>
        name.Trim().Length == 0 ? "Zadejte název katalogu."
        : name.Length > 80 ? "Název může mít nejvýš 80 znaků."
        : !IsName(name) ? "Název nesmí začínat ani končit mezerou nebo tečkou a obsahovat znaky \\ / : * ? \" < > |."
        : Names().Contains(name, StringComparer.OrdinalIgnoreCase) ? "Katalog s tímto názvem už existuje." : null;

    internal static bool IsName(string name) =>
        name.Length <= 80 && name == name.Trim() && RelativePath.Refusal(name, out var parts) == null && parts is [var only] && only == name && !name.Contains(".staging-", StringComparison.OrdinalIgnoreCase);

    /// <summary>The first free name. One of them is always free among one more than there are catalogues, so the search ends.</summary>
    public string SuggestName()
    {
        var taken = Names().ToHashSet(StringComparer.OrdinalIgnoreCase);
        return Enumerable.Range(1, taken.Count + 1).Select(i => i == 1 ? "Katalog" : $"Katalog {i}").First(n => !taken.Contains(n));
    }

    /// <summary>The catalogue opened last time. Only a convenience: a missing or damaged note means no name, never a new catalogue.</summary>
    public string? Last => _settings.Last is { } name && IsName(name) ? name : null;

    /// <summary>
    /// The look of the gallery. It belongs to no path of this computer, so it is backed up with the catalogues. Nothing depends
    /// on it: a choice that cannot be written is simply not remembered.
    /// </summary>
    public GalleryPreferences Gallery
    {
        get => GalleryPreferences.Read(_set.Preferences());
        set => RememberGallery(value);
    }

    /// <returns>False when another operation has the catalogues now, so that the choice can be written later.</returns>
    public bool RememberGallery(GalleryPreferences value)
    {
        try { using (Enter()) _set.ChangePreferences(value.Write); }
        catch (StoreBusyException) { return false; }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException or MigrationException) { }
        return true;
    }

    /// <summary>Caches that can be made again at any time. They are never backed up.</summary>
    public string ThumbnailFolder => ThumbnailCache.FolderOf(ModuleDirectory);
    public string MapTileFolder => OsmMapTileService.FolderOf(ModuleDirectory);

    /// <summary>What lies in the folders of the module on this computer. Only looks; touches the disk, so it does not belong on the UI thread.</summary>
    public StoreSurvey Survey(CancellationToken token = default) =>
        new(Names().Count, Bytes(Root, token) ?? 0, Bytes(ThumbnailFolder, token), Bytes(MapTileFolder, token), Problem);

    private static long? Bytes(string folder, CancellationToken token)
    {
        long sum = 0;
        try
        {
            if (!Path.Exists(folder)) return 0;
            foreach (var file in new DirectoryInfo(folder).EnumerateFiles("*", new EnumerationOptions { RecurseSubdirectories = true, AttributesToSkip = FileAttributes.ReparsePoint }))
            {
                token.ThrowIfCancellationRequested();
                try { sum += file.Length; } catch (FileNotFoundException) { } // a cache drops its old files at any time
            }
            return sum;
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException) { return null; }
    }

    /// <summary>HER-142-01: configured gallery backup repository folder on this computer, ignoring any removed legacy mode flag.</summary>
    public string? MediaBackupFolder => _settings.MediaBackupFolder;

    /// <summary>HER-142-01: remembers the gallery backup repository folder without touching any files or catalogues.</summary>
    public bool SetMediaBackupFolder(string? folder) => _settings.SetMediaBackupFolder(folder);

    /// <summary>Legacy R4 settings view kept for compatibility; UI uses <see cref="MediaBackupFolder"/> directly.</summary>
    public MediaBackupSettings MediaBackup => _settings.MediaBackup;

    /// <summary>Remembers the choice. It starts nothing and neither copies, moves nor removes anything, see <see cref="MediaBackup"/>.</summary>
    /// <returns>False when it could not be written; then the former choice is valid.</returns>
    public bool SetMediaBackup(MediaBackupSettings value) => _settings.SetMediaBackup(value);

    /// <summary>The folder with the originals as the user chose it for this catalogue. It may not exist now.</summary>
    public string? MediaFolder(string catalog) => IdOf(catalog) is { } id ? _settings.MediaFolder(id) : null;

    /// <summary>
    /// Remembers an existing local folder for a catalogue, or forgets it for null. Only the path is noted: nothing is copied,
    /// renamed, searched or written there, and the catalogue does not change. A folder that cannot be used is refused.
    /// </summary>
    public void SetMediaFolder(string catalog, string? folder)
    {
        if (folder != null)
        {
            folder = Path.TrimEndingDirectorySeparator(folder);
            if (CheckMediaFolder(folder) is not MediaFolderState.Available and var state)
                throw new MigrationException("mediaFolder", state switch
                {
                    MediaFolderState.Missing => "Složka neexistuje.",
                    MediaFolderState.Refused => "Tuhle složku nejde použít. Musí být přímo na pevném disku tohoto počítače, ne v síti, na přenosném disku ani za odkazem.",
                    _ => "Ke složce není přístup."
                });
        }
        if (IdOf(catalog) is not { } id || !_settings.SetMediaFolder(id, folder)) throw new MigrationException("settingsFailed", "Nastavení se nepodařilo uložit. Platí dosavadní složka.");
    }

    // A catalogue keeps its name and its ID for as long as it exists, so what was read once stays true.
    private string? IdOf(string name)
    {
        lock (_ids)
        {
            if (_ids.TryGetValue(name, out string? known)) return known;
            try { foreach (var entry in _set.Read()) _ids[entry.Name] = entry.Id; }
            catch (Exception error) when (error is IOException or UnauthorizedAccessException or MigrationException) { }
            return _ids.GetValueOrDefault(name);
        }
    }

    /// <summary>Touches the disk, so it does not belong on the UI thread.</summary>
    public static MediaFolderState CheckMediaFolder(string? folder) => LocalSettings.Check(folder);

    /// <summary>Opens a catalogue after a complete validation. A refusal changes nothing and creates nothing.</summary>
    public OpenCatalog Open(string name)
    {
        var open = Load(name);
        _settings.Remember(open.Name);
        return open;
    }

    /// <summary>The same without a note of it.</summary>
    internal OpenCatalog Load(string name)
    {
        if (!IsName(name)) throw new MigrationException("badName", "Neplatný název katalogu.");
        CatalogIdentity entry;
        CatalogPlace place;
        try
        {
            entry = _set.Read().FirstOrDefault(e => e.Name.Equals(name, StringComparison.OrdinalIgnoreCase)) ?? throw new MigrationException("catalogMissing", "Katalog na disku není. Nic nebylo vytvořeno.");
            place = _set.Place(entry.Id);
            LocalStoragePath.Require(place.At(CatalogFolder.CatalogName));
        }
        catch (PathRefusedException error) { throw Redirected(error); }
        catch (UnauthorizedAccessException error) { throw Busy(error); }
        catch (IOException error) when (!TransientFileSystem.IsTransient(error)) { throw Redirected(error); }
        catch (IOException error) { throw Busy(error); }
        try { return new OpenCatalog(entry, place, CatalogFolder.Read(place, Hooks)); }
        catch (Exception error) when (error is FileNotFoundException or DirectoryNotFoundException) { throw new MigrationException("catalogMissing", "Katalog na disku není. Nic nebylo vytvořeno.", error); }
        catch (PathRefusedException error) { throw Redirected(error); }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException) { throw Busy(error); }
    }

    public OpenCatalog CreateEmpty(string name, CancellationToken token = default)
    {
        using (Enter()) Add(name, [(CatalogFolder.CatalogName, NativeCatalog.CreateEmpty().ToBytes())], Hooks, token, null);
        return OpenWritten(name);
    }

    /// <summary>Writes the confirmed plan as a new catalogue and opens it from the disk.</summary>
    public OpenCatalog Import(string sourcePath, ImportPlan plan, string confirmedPlanId, string name, CancellationToken token = default, IProgress<double>? progress = null)
    {
        var hooks = new OutputHooks(Hooks?.FreeSpace, (step, path) =>
        {
            Hooks?.Step?.Invoke(step, path);
            progress?.Report(step switch { "verify" => .4, "commit" => .6, "published" => .7, _ => .2 });
        });
        using (Enter()) CatalogFolder.Apply(sourcePath, plan, confirmedPlanId, (files, lastCheck) => Add(name, files, hooks, token, lastCheck));
        // The target exists from here on, a later cancellation has nothing left to prevent.
        return OpenWritten(name);
    }

    private OpenCatalog OpenWritten(string name)
    {
        try { Hooks?.Step?.Invoke("open", name); return Open(name); }
        catch (Exception error) when (error is MigrationException or IOException or UnauthorizedAccessException)
        { throw new MigrationException("openFailed", "Katalog je zapsaný, ale teď ho nejde otevřít. Zkuste ho otevřít znovu přes Otevřít.", error) { Published = true }; }
    }

    /// <summary>Copies the catalogue that the user sees. When the files changed since it was opened, nothing is written.</summary>
    public void Export(OpenCatalog open, string target, CancellationToken token = default)
    {
        var files = CatalogFolder.Read(open.Place, Hooks).Files;
        if (!IsSame(open, files)) throw ChangedOutside();
        CatalogFolder.Publish([.. files.Select(f => (f.Key, f.Value))], target, Hooks, token, null);
    }

    private static bool IsSame(OpenCatalog open, IReadOnlyDictionary<string, byte[]> files) =>
        files.Count == open.Hashes.Count && open.Hashes.All(h => files.TryGetValue(h.Key, out byte[]? bytes) && StrictJson.Sha256(bytes) == h.Value);

    /// <summary>
    /// Compares the content of every file of the catalogue with the opened one. The sizes and times are not asked, they can stay
    /// the same after a change. The same bytes in another ordinary file are the same catalogue; a missing, added or redirected
    /// file is a change. Reads the whole files, so it does not belong on the UI thread.
    /// </summary>
    public OutsideState CheckOutside(OpenCatalog open, CancellationToken token = default)
    {
        try
        {
            LocalStoragePath.Require(open.Place.At(CatalogFolder.CatalogName));
            using var folder = FileHandle.Folder(open.Folder);
            foreach (string name in (string[])[CatalogFolder.CatalogName, CatalogFolder.SourceName, CatalogFolder.ReportName])
            {
                token.ThrowIfCancellationRequested();
                string path = open.Place.At(name);
                if (!open.Hashes.TryGetValue(name, out string? sha)) { if (Path.Exists(path)) return OutsideState.Changed; continue; }
                using var file = FileHandle.ReadReplaceable(path);
                if (FileHandle.Sha256(file) != sha) return OutsideState.Changed;
            }
            return OutsideState.Same;
        }
        catch (Exception error) when (TransientFileSystem.IsTransient(error)) { return OutsideState.Busy; }
        catch (IOException) { return OutsideState.Changed; }
    }

    /// <summary>
    /// Saves one change and returns the catalogue as it now is on the disk. The change is made on a private copy read from the
    /// disk, so until the new catalogue is returned the opened one stays what it was, whatever fails or is cancelled.
    /// </summary>
    /// <exception cref="MigrationException">
    /// Nothing was written, unless <see cref="MigrationException.Published"/> is set: then the change is on the disk and must
    /// not be made again. With "saveUncertain" nobody knows; another attempt is safe, it finds out what the first one did ("alreadySaved").
    /// </exception>
    public OpenCatalog Commit(OpenCatalog open, Action<NativeCatalog> change, CancellationToken token = default) => Commit(null, open, change, token);

    /// <param name="held">The lease of an operation that this save is a part of; null when the save is an operation of its own.</param>
    internal OpenCatalog Commit(StoreLease? held, OpenCatalog open, Action<NativeCatalog> change, CancellationToken token)
    {
        Dictionary<string, byte[]> files;
        try { files = CatalogFolder.ReadFiles(open.Place, Hooks); }
        catch (Exception error) when (error is not MigrationException && Refusal(error) is { } refusal) { throw refusal; }
        if (!IsSame(open, files))
            throw open.Attempted != null && StrictJson.Sha256(files[CatalogFolder.CatalogName]) == open.Attempted
                ? new MigrationException("alreadySaved", "Předchozí uložení se povedlo, změna už je na disku. Teď se nic dalšího nezapsalo, načtěte katalog znovu.") : ChangedOutside();
        token.ThrowIfCancellationRequested();
        // These very files were validated when they were opened. The result is validated below, completely and from its bytes.
        byte[] bytes = Changed(files[CatalogFolder.CatalogName], change);
        token.ThrowIfCancellationRequested();
        // Read as any other catalogue before it can replace one: what is returned here is what the next start will open.
        files[CatalogFolder.CatalogName] = bytes;
        var saved = new OpenCatalog(open.Entry, open.Place, CatalogFolder.Check(files));
        if (saved.Evidence != open.Evidence) throw EvidenceChanged();
        try { Replace(held, open, bytes, token); }
        catch (MigrationException error) when (error.Published || error.Code == "saveUncertain")
        {
            // All handles are closed now, so the disk can be asked by the ordinary way. What is there is the result.
            Hooks?.Step?.Invoke("ask", open.Folder);
            bool there = CheckOutside(saved) == OutsideState.Same;
            if (there && error.Code == "saveUncertain") return saved;
            if (there) throw;
            open.Attempted = saved.Hashes[CatalogFolder.CatalogName];
            throw new MigrationException("saveUncertain", GuardedReplace.Uncertain, error);
        }
        return saved;
    }

    // A method of its own, so that nothing holds the working copy while the result is being read back.
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.NoInlining)]
    private static byte[] Changed(byte[] known, Action<NativeCatalog> change)
    {
        var catalog = NativeCatalog.LoadKnown(known);
        change(catalog);
        return catalog.ToBytes(known.Length + (1 << 16));
    }

    /// <summary>
    /// Replaces catalog.json by the current content of the opened catalogue, with the same protection as <see cref="Commit"/>.
    /// A failure leaves the opened catalogue usable for another attempt.
    /// </summary>
    public void Save(OpenCatalog open, CancellationToken token = default)
    {
        byte[] bytes = open.Catalog.ToBytes();
        if (OpenCatalog.EvidenceOf(open.Catalog) != open.Evidence) throw EvidenceChanged();
        Replace(null, open, bytes, token);
        open.Hashes[CatalogFolder.CatalogName] = StrictJson.Sha256(bytes);
        if (open.Origin != CatalogOrigin.Created) open.Origin = StrictJson.Text(open.Report?["catalogSha256"]) == open.Hashes[CatalogFolder.CatalogName] ? CatalogOrigin.AsImported : CatalogOrigin.Edited;
    }

    /// <summary>
    /// Everything that may change the catalogues or the originals, for one operation of any number of steps: the writer gate of
    /// the host, which keeps a restore away, and the turn, which keeps away a backup and every other change. It is taken once;
    /// a step of the operation gets it as an argument and never enters by itself.
    /// </summary>
    internal StoreLease Lease(CancellationToken token)
    {
        var gate = Enter();
        try { return new(this, gate, StoreTurn.Enter(Root, token)); }
        catch (StoreBusyException error) { gate?.Dispose(); throw Occupied(error); }
        catch { gate?.Dispose(); throw; }
    }

    /// <summary>Nobody can change the catalogue any more, so what is compared now stays true until the lease ends.</summary>
    internal void RequireCurrent(StoreLease held, OpenCatalog open)
    {
        held.Require(this);
        switch (CheckOutside(open))
        {
            case OutsideState.Changed: throw ChangedOutside();
            case OutsideState.Busy: throw Busy(null);
        }
    }

    internal CatalogSet Set => _set;
    internal LocalSettings Local => _settings;

    /// <summary>
    /// The saved state of all catalogues, held against a change, a rename of images (R3) and a restore until the result is
    /// disposed. It is for short checks; nobody may copy originals or make an archive of Backup V2 under it.
    /// </summary>
    internal IDisposable Hold(out CatalogSnapshot snapshot, CancellationToken token)
    {
        var gate = Enter();
        try { return new Held(CatalogSnapshot.Hold(ModuleDirectory, out snapshot, token), gate); }
        catch (Exception error)
        {
            gate?.Dispose();
            if (error is InvalidDataException) throw new MigrationException("catalogsUnavailable", error.Message, error);
            if (error is IOException or UnauthorizedAccessException) throw Busy(error);
            throw;
        }
    }

    private sealed class Held(IDisposable snapshot, IDisposable? gate) : IDisposable
    {
        public void Dispose() { try { snapshot.Dispose(); } finally { gate?.Dispose(); } }
    }

    private void Replace(StoreLease? held, OpenCatalog open, byte[] bytes, CancellationToken token)
    {
        held?.Require(this);
        using var own = held == null ? Lease(token) : null;
        try { GuardedReplace.Run(open.Place, open.Hashes, bytes, Hooks, token); }
        catch (Exception error) when (error is not MigrationException && Refusal(error) is { } refusal)
        {
            refusal.Data[MigrationException.LeftoverKey] = MigrationException.Leftover(error);
            throw refusal;
        }
    }

    private static MigrationException? Refusal(Exception error) => error switch
    {
        FileNotFoundException or DirectoryNotFoundException => new("catalogMissing", "Soubory katalogu z disku zmizely. Nic nebylo uloženo.", error),
        PathRefusedException => new("pathRefused", "Složka nebo soubor katalogu je odkaz nebo není na místním disku. Nic nebylo uloženo.", error),
        IOException or UnauthorizedAccessException => new("saveFailed", "Katalog se nepodařilo uložit. Původní soubor zůstal beze změny.", error),
        _ => null
    };

    private static MigrationException EvidenceChanged() => new("evidenceChanged", "Údaje o původu katalogu se nesmí měnit. Nic nebylo uloženo.");
    internal static MigrationException ChangedOutside() => new("changedOutside", "Soubory katalogu se od otevření změnily mimo Heritage. Nic nebylo zapsáno, otevřete katalog znovu.");
    private static MigrationException Redirected(Exception error) => new("pathRefused", "Složka katalogu je odkaz nebo není na místním disku, proto se nepoužije.", error);

    private static MigrationException Occupied(Exception error) => new("storeBusy", StoreBusyException.Text + " Nic se nezměnilo, zkuste to za chvíli znovu.", error);

    private static MigrationException Busy(Exception? error) => new("catalogBusy", "Katalog nelze přečíst, nejspíš ho používá jiný program. Zavřete ho a zkuste to znovu.", error);

    private void Add(string name, IReadOnlyList<(string Name, byte[] Bytes)> files, OutputHooks? hooks, CancellationToken token, Action? lastCheck)
    {
        if (NameProblem(name) is { } problem) throw new MigrationException("badName", problem);
        try { _set.Add(name, files, hooks, token, lastCheck); }
        catch (PathRefusedException error) { throw Redirected(error); }
        catch (StoreBusyException error) { throw Occupied(error); }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException)
        {
            throw Path.Exists(Root) && !IsRedirected() ? new MigrationException("saveFailed", "Katalog se nepodařilo zapsat. Nic nevzniklo.", error) : Redirected(error);
        }
    }

    private bool IsRedirected()
    {
        try { LocalStoragePath.Require(Path.Combine(Root, CatalogSet.IndexName)); return false; }
        catch (IOException) { return true; }
    }

    private IDisposable? Enter()
    {
        try { return _enterWriter?.Invoke(); }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException or InvalidOperationException)
        { throw new MigrationException("writeBlocked", "Zápis je teď zablokovaný obnovou dat. Nic nebylo zapsáno.", error); }
    }
}

/// <summary>The proof that an operation owns the catalogues, see <see cref="CatalogStore.Lease"/>. Any thread may end it, once.</summary>
internal sealed class StoreLease(CatalogStore store, IDisposable? gate, IDisposable turn) : IDisposable
{
    private int _ended;

    internal void Require(CatalogStore owner)
    {
        ObjectDisposedException.ThrowIf(Volatile.Read(ref _ended) != 0, this);
        if (owner != store) throw new InvalidOperationException("Zámek patří jinému úložišti.");
    }

    public void Dispose()
    {
        if (Interlocked.Exchange(ref _ended, 1) != 0) return;
        try { turn.Dispose(); } finally { gate?.Dispose(); }
    }
}
