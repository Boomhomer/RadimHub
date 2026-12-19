using System.Security.Cryptography;
using System.Text.Json.Nodes;
using RadimHub.Restore;
using RadimHub.Storage;

namespace RadimHub.Archivist;

/// <summary>A catalogue opened for work. The content can be edited; the identity of the file it came from cannot.</summary>
public sealed class OpenCatalog
{
    internal OpenCatalog(string name, string folder, CatalogFolder.Content content, (long, DateTime) stamp)
    {
        Name = name;
        Folder = folder;
        Catalog = content.Catalog;
        Origin = content.Origin;
        Revision = DocumentRevision.Of(content.Files[CatalogFolder.CatalogName]);
        Stamp = stamp;
        Evidence = EvidenceOf(Catalog);
        Attached = content.Files.Where(f => f.Key != CatalogFolder.CatalogName).ToDictionary(f => f.Key, f => StrictJson.Sha256(f.Value), StringComparer.Ordinal);
        if (content.Files.TryGetValue(CatalogFolder.ReportName, out byte[]? report)) Report = StrictJson.Parse(report, NativeCatalog.MaxDepth).AsObject();
    }

    public string Name { get; }
    public string Folder { get; }
    public NativeCatalog Catalog { get; }
    public CatalogOrigin Origin { get; internal set; }
    /// <summary>The report of the import, null for a catalogue started here. Private, it contains original values.</summary>
    public JsonObject? Report { get; }
    internal DocumentRevision Revision { get; set; }
    internal (long Length, DateTime Written) Stamp { get; set; }
    internal string Evidence { get; }
    internal IReadOnlyDictionary<string, string> Attached { get; }

    /// <summary>What the import proved. Ordinary work adds to the catalogue, it never rewrites this.</summary>
    internal static string EvidenceOf(NativeCatalog catalog) => StrictJson.Sha256(StrictJson.Write(new JsonArray(
        catalog.Source.DeepClone(), catalog.Identities.DeepClone(), catalog.SetAside.DeepClone(), catalog.Media?.DeepClone())));
}

/// <summary>
/// The working catalogues of the module: one folder per catalogue below the module's data folder. Looking creates nothing.
/// Creating and importing only ever make a new folder; <see cref="Save"/> is the only operation that replaces a file, and only
/// the catalog.json that it opened. The source and the report of an import are never written again.
/// </summary>
public sealed class CatalogStore
{
    public const string FolderName = "catalogs";
    private const long Reserve = 16L << 20;
    private readonly DocumentFile _workspace;
    private readonly Func<IDisposable>? _enterWriter;
    private readonly OutputHooks? _hooks;

    /// <param name="moduleDirectory">The data folder of the module.</param>
    /// <param name="enterWriter">The shared restore gate of the host. It refuses while data are being restored.</param>
    public CatalogStore(string moduleDirectory, Func<IDisposable>? enterWriter = null) : this(moduleDirectory, enterWriter, null) { }

    internal CatalogStore(string moduleDirectory, Func<IDisposable>? enterWriter, OutputHooks? hooks)
    {
        Root = Path.Combine(Path.GetFullPath(moduleDirectory), FolderName);
        _workspace = new(Path.Combine(Path.GetFullPath(moduleDirectory), "workspace.json"));
        _enterWriter = enterWriter;
        _hooks = hooks;
    }

    public string Root { get; }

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
    public string? Last
    {
        get
        {
            try { return _workspace.Read().Bytes is { } bytes && StrictJson.Parse(bytes) is JsonObject note && StrictJson.Text(note["catalog"]) is { } name && IsName(name) ? name : null; }
            catch (Exception error) when (error is IOException or UnauthorizedAccessException or MigrationException) { return null; }
        }
    }

    private void Remember(string name)
    {
        if (Last == name) return;
        try { using (Enter()) _workspace.Write(_workspace.Read().Revision, StrictJson.Write(new JsonObject { ["catalog"] = name })); }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException or MigrationException) { }
    }

    /// <summary>Opens a catalogue after a complete validation. A refusal changes nothing and creates nothing.</summary>
    public OpenCatalog Open(string name)
    {
        if (!IsName(name)) throw new MigrationException("badName", "Neplatný název katalogu.");
        string folder = Path.Combine(Root, name);
        try { LocalStoragePath.Require(Path.Combine(folder, CatalogFolder.CatalogName)); }
        catch (IOException error) { throw Redirected(error); }
        var stamp = StampOf(folder);
        try
        {
            var open = new OpenCatalog(name, folder, CatalogFolder.Read(folder, _hooks), stamp);
            Remember(name);
            return open;
        }
        catch (Exception error) when (error is FileNotFoundException or DirectoryNotFoundException) { throw new MigrationException("catalogMissing", "Katalog na disku není. Nic nebylo vytvořeno.", error); }
        catch (PathRefusedException error) { throw Redirected(error); }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException) { throw new MigrationException("catalogBusy", "Katalog nelze přečíst, nejspíš ho používá jiný program. Zavřete ho a zkuste to znovu.", error); }
    }

    public OpenCatalog CreateEmpty(string name, CancellationToken token = default)
    {
        using (Enter()) CatalogFolder.Publish([(CatalogFolder.CatalogName, NativeCatalog.CreateEmpty().ToBytes())], NewTarget(name), _hooks, token, null);
        return Open(name);
    }

    /// <summary>Writes the confirmed plan as a new catalogue and opens it from the disk.</summary>
    public OpenCatalog Import(string sourcePath, ImportPlan plan, string confirmedPlanId, string name, CancellationToken token = default, IProgress<double>? progress = null)
    {
        var hooks = new OutputHooks(_hooks?.FreeSpace, (step, path) =>
        {
            _hooks?.Step?.Invoke(step, path);
            progress?.Report(step switch { "verify" => .4, "commit" => .6, "published" => .7, _ => .2 });
        });
        using (Enter()) CatalogFolder.Apply(sourcePath, plan, confirmedPlanId, NewTarget(name), hooks, token);
        // The target exists from here on, a later cancellation has nothing left to prevent.
        return Open(name);
    }

    /// <summary>Copies the catalogue that the user sees. When the files changed since it was opened, nothing is written.</summary>
    public void Export(OpenCatalog open, string target, CancellationToken token = default)
    {
        var files = CatalogFolder.Read(open.Folder, _hooks).Files;
        if (DocumentRevision.Of(files[CatalogFolder.CatalogName]) != open.Revision || files.Count != open.Attached.Count + 1
            || !open.Attached.All(a => files.TryGetValue(a.Key, out byte[]? bytes) && StrictJson.Sha256(bytes) == a.Value)) throw ChangedOutside();
        CatalogFolder.Publish([.. files.Select(f => (f.Key, f.Value))], target, _hooks, token, null);
    }

    /// <summary>True when the file on the disk is no longer the one that was opened or saved here.</summary>
    public bool HasChangedOutside(OpenCatalog open)
    {
        try
        {
            var stamp = StampOf(open.Folder);
            if (stamp == open.Stamp) return false;
            if (new DocumentFile(Path.Combine(open.Folder, CatalogFolder.CatalogName)).Read().Revision != open.Revision) return true;
            open.Stamp = stamp;
            return false;
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException) { return true; }
    }

    /// <summary>
    /// Replaces catalog.json by the current content in one step. The new bytes are complete on the disk before the replacement;
    /// the original stays untouched when the file changed outside, the evidence of the import differs, the space is short, the
    /// save is cancelled or anything fails. A failure leaves the opened catalogue usable for another attempt.
    /// </summary>
    public void Save(OpenCatalog open, CancellationToken token = default)
    {
        byte[] bytes = open.Catalog.ToBytes();
        if (OpenCatalog.EvidenceOf(open.Catalog) != open.Evidence) throw new MigrationException("evidenceChanged", "Údaje o původu katalogu se nesmí měnit. Nic nebylo uloženo.");
        using var lease = Enter();
        string path = Path.Combine(open.Folder, CatalogFolder.CatalogName), drive = Path.GetPathRoot(path)!;
        if ((_hooks?.FreeSpace?.Invoke(drive) ?? new DriveInfo(drive).AvailableFreeSpace) < bytes.Length + Reserve)
            throw new MigrationException("noSpace", "Na disku není dost místa. Původní katalog zůstal beze změny.");
        var file = new DocumentFile(path);
        DocumentRevision saved;
        try
        {
            // Held for the whole save, so the folder cannot be exchanged for another one.
            using var folder = MediaRoot.Open(open.Folder);
            saved = file.Write(open.Revision, bytes, () =>
            {
                _hooks?.Step?.Invoke("save", path);
                token.ThrowIfCancellationRequested();
                folder.OpenRead(CatalogFolder.CatalogName).Dispose();
                foreach (var (name, sha) in open.Attached)
                {
                    using var attached = folder.OpenRead(name);
                    if (Convert.ToHexStringLower(SHA256.HashData(attached)) != sha) throw ChangedOutside();
                }
            });
        }
        catch (DocumentChangedException error) when (error.Deleted) { throw Missing(error); }
        catch (DocumentChangedException) { throw ChangedOutside(); }
        catch (Exception error) when (error is FileNotFoundException or DirectoryNotFoundException) { throw Missing(error); }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException) { throw new MigrationException("saveFailed", "Katalog se nepodařilo uložit. Původní soubor zůstal beze změny.", error); }
        open.Revision = saved;
        open.Stamp = StampOf(open.Folder);
        if (open.Origin != CatalogOrigin.Created) open.Origin = StrictJson.Text(open.Report?["catalogSha256"]) == StrictJson.Sha256(bytes) ? CatalogOrigin.AsImported : CatalogOrigin.Edited;
        try { if (file.Read().Revision == saved) return; }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException) { }
        throw new MigrationException("verifyFailed", "Katalog byl uložen, ale zpětná kontrola souboru selhala. Otevřete ho znovu.") { Published = true };
    }

    private static MigrationException ChangedOutside() => new("changedOutside", "Soubory katalogu se od otevření změnily mimo Archivist. Nic nebylo zapsáno, otevřete katalog znovu.");
    private static MigrationException Redirected(Exception error) => new("pathRefused", "Složka katalogu je odkaz nebo není na místním disku, proto se neotevře.", error);
    private static MigrationException Missing(Exception error) => new("catalogMissing", "Soubory katalogu z disku zmizely. Nic nebylo uloženo.", error);

    private string NewTarget(string name)
    {
        if (NameProblem(name) is { } problem) throw new MigrationException("badName", problem);
        Directory.CreateDirectory(Root);
        return Path.Combine(Root, name);
    }

    private IDisposable? Enter()
    {
        try { return _enterWriter?.Invoke(); }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException or InvalidOperationException)
        { throw new MigrationException("writeBlocked", "Zápis je teď zablokovaný obnovou dat. Nic nebylo zapsáno.", error); }
    }

    private static (long, DateTime) StampOf(string folder)
    {
        var info = new FileInfo(Path.Combine(folder, CatalogFolder.CatalogName));
        return info.Exists ? (info.Length, info.LastWriteTimeUtc) : default;
    }
}
