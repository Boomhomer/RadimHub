using System.Text.Json.Nodes;
using RadimHub.Restore;
using RadimHub.Storage;

namespace RadimHub.Archivist;

/// <summary>A catalogue opened for work. The content can be edited; the identity of the file it came from cannot.</summary>
public sealed class OpenCatalog
{
    internal OpenCatalog(string name, string folder, CatalogFolder.Content content)
    {
        Name = name;
        Folder = folder;
        Catalog = content.Catalog;
        Origin = content.Origin;
        Evidence = EvidenceOf(Catalog);
        Hashes = content.Files.ToDictionary(f => f.Key, f => StrictJson.Sha256(f.Value), StringComparer.Ordinal);
        if (content.Files.TryGetValue(CatalogFolder.ReportName, out byte[]? report)) Report = StrictJson.Parse(report, NativeCatalog.MaxDepth).AsObject();
    }

    public string Name { get; }
    public string Folder { get; }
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

/// <summary>What the disk says about an opened catalogue. Busy means that the files cannot be read now, so nothing is known.</summary>
public enum OutsideState { Same, Changed, Busy }

/// <summary>
/// The working catalogues of the module: one folder per catalogue below the module's data folder. Looking creates nothing.
/// Creating and importing only ever make a new folder; <see cref="Commit"/> and <see cref="Save"/> are the only operations
/// that replace a file, and only the catalog.json that was opened. The source and the report of an import are never written
/// again.
/// </summary>
public sealed class CatalogStore
{
    public const string FolderName = "catalogs";
    private readonly LocalSettings _settings;
    private readonly Func<IDisposable>? _enterWriter;

    /// <param name="moduleDirectory">The data folder of the module.</param>
    /// <param name="enterWriter">The shared restore gate of the host. It refuses while data are being restored.</param>
    public CatalogStore(string moduleDirectory, Func<IDisposable>? enterWriter = null) : this(moduleDirectory, enterWriter, null) { }

    internal CatalogStore(string moduleDirectory, Func<IDisposable>? enterWriter, OutputHooks? hooks)
    {
        Root = Path.Combine(Path.GetFullPath(moduleDirectory), FolderName);
        _settings = new(Path.Combine(Path.GetFullPath(moduleDirectory), "workspace.json"), Enter);
        _enterWriter = enterWriter;
        Hooks = hooks;
    }

    public string Root { get; }
    /// <summary>Test seam.</summary>
    internal OutputHooks? Hooks { get; set; }

    /// <summary>Folders with a catalogue, whatever its state. Unfinished outputs and links are not offered.</summary>
    public IReadOnlyList<string> Names() => [.. Folders().Where(f => !IsUnfinished(f.Name) && File.Exists(Path.Combine(f.FullName, CatalogFolder.CatalogName))).Select(f => f.Name).Order(StringComparer.CurrentCultureIgnoreCase)];

    /// <summary>Unfinished outputs that an interrupted operation left here. They are never opened.</summary>
    public int Unfinished => Folders().Count(f => IsUnfinished(f.Name));

    private List<DirectoryInfo> Folders()
    {
        try { return [.. new DirectoryInfo(Root).EnumerateDirectories().Where(d => (d.Attributes & FileAttributes.ReparsePoint) == 0)]; }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException) { return []; }
    }

    private static bool IsUnfinished(string name) => name.Contains(".staging-", StringComparison.OrdinalIgnoreCase);

    /// <summary>Null when a new catalogue may have this name, otherwise a text for the user.</summary>
    public string? NameProblem(string name) =>
        name.Trim().Length == 0 ? "Zadejte název katalogu."
        : name.Length > 80 ? "Název může mít nejvýš 80 znaků."
        : !IsName(name) ? "Název nesmí začínat ani končit mezerou nebo tečkou a obsahovat znaky \\ / : * ? \" < > |."
        : Path.Exists(Path.Combine(Root, name)) ? "Katalog s tímto názvem už existuje." : null;

    private static bool IsName(string name) =>
        name == name.Trim() && RelativePath.Refusal(name, out var parts) == null && parts is [var only] && only == name && !IsUnfinished(name);

    public string SuggestName()
    {
        for (int i = 1; ; i++)
        {
            string name = i == 1 ? "Katalog" : $"Katalog {i}";
            if (NameProblem(name) == null) return name;
        }
    }

    /// <summary>The catalogue opened last time. Only a convenience: a missing or damaged note means no name, never a new catalogue.</summary>
    public string? Last => _settings.Last is { } name && IsName(name) ? name : null;

    /// <summary>Local to this computer, see <see cref="LocalSettings"/>.</summary>
    public GalleryPreferences Gallery { get => _settings.Gallery; set => _settings.SetGallery(value); }

    /// <summary>The folder with the originals as the user chose it for this catalogue. It may not exist now.</summary>
    public string? MediaFolder(string catalog) => _settings.MediaFolder(catalog);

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
        if (!_settings.SetMediaFolder(catalog, folder)) throw new MigrationException("settingsFailed", "Nastavení se nepodařilo uložit. Platí dosavadní složka.");
    }

    /// <summary>Touches the disk, so it does not belong on the UI thread.</summary>
    public static MediaFolderState CheckMediaFolder(string? folder) => LocalSettings.Check(folder);

    /// <summary>Opens a catalogue after a complete validation. A refusal changes nothing and creates nothing.</summary>
    public OpenCatalog Open(string name)
    {
        if (!IsName(name)) throw new MigrationException("badName", "Neplatný název katalogu.");
        string folder = Path.Combine(Root, name);
        try { LocalStoragePath.Require(Path.Combine(folder, CatalogFolder.CatalogName)); }
        catch (IOException error) { throw Redirected(error); }
        try
        {
            var open = new OpenCatalog(name, folder, CatalogFolder.Read(folder, Hooks));
            _settings.Remember(name);
            return open;
        }
        catch (Exception error) when (error is FileNotFoundException or DirectoryNotFoundException) { throw new MigrationException("catalogMissing", "Katalog na disku není. Nic nebylo vytvořeno.", error); }
        catch (PathRefusedException error) { throw Redirected(error); }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException) { throw new MigrationException("catalogBusy", "Katalog nelze přečíst, nejspíš ho používá jiný program. Zavřete ho a zkuste to znovu.", error); }
    }

    public OpenCatalog CreateEmpty(string name, CancellationToken token = default)
    {
        using (Enter()) CatalogFolder.Publish([(CatalogFolder.CatalogName, NativeCatalog.CreateEmpty().ToBytes())], NewTarget(name), Hooks, token, null);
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
        using (Enter()) CatalogFolder.Apply(sourcePath, plan, confirmedPlanId, NewTarget(name), hooks, token);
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
        var files = CatalogFolder.Read(open.Folder, Hooks).Files;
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
            LocalStoragePath.Require(Path.Combine(open.Folder, CatalogFolder.CatalogName));
            using var folder = FileHandle.Folder(open.Folder);
            foreach (string name in (string[])[CatalogFolder.CatalogName, CatalogFolder.SourceName, CatalogFolder.ReportName])
            {
                token.ThrowIfCancellationRequested();
                string path = Path.Combine(open.Folder, name);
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
    public OpenCatalog Commit(OpenCatalog open, Action<NativeCatalog> change, CancellationToken token = default)
    {
        Dictionary<string, byte[]> files;
        try { files = CatalogFolder.ReadFiles(open.Folder, Hooks); }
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
        var saved = new OpenCatalog(open.Name, open.Folder, CatalogFolder.Check(files));
        if (saved.Evidence != open.Evidence) throw EvidenceChanged();
        try { Replace(open, bytes, token); }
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
        Replace(open, bytes, token);
        open.Hashes[CatalogFolder.CatalogName] = StrictJson.Sha256(bytes);
        if (open.Origin != CatalogOrigin.Created) open.Origin = StrictJson.Text(open.Report?["catalogSha256"]) == open.Hashes[CatalogFolder.CatalogName] ? CatalogOrigin.AsImported : CatalogOrigin.Edited;
    }

    private void Replace(OpenCatalog open, byte[] bytes, CancellationToken token)
    {
        using var lease = Enter();
        try { GuardedReplace.Run(open.Folder, open.Hashes, bytes, Hooks, token); }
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
    internal static MigrationException ChangedOutside() => new("changedOutside", "Soubory katalogu se od otevření změnily mimo Archivist. Nic nebylo zapsáno, otevřete katalog znovu.");
    private static MigrationException Redirected(Exception error) => new("pathRefused", "Složka katalogu je odkaz nebo není na místním disku, proto se nepoužije.", error);

    private string NewTarget(string name)
    {
        if (NameProblem(name) is { } problem) throw new MigrationException("badName", problem);
        try { GuardedReplace.EnsureFolder(Root); }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException) { throw Redirected(error); }
        return Path.Combine(Root, name);
    }

    private IDisposable? Enter()
    {
        try { return _enterWriter?.Invoke(); }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException or InvalidOperationException)
        { throw new MigrationException("writeBlocked", "Zápis je teď zablokovaný obnovou dat. Nic nebylo zapsáno.", error); }
    }
}
