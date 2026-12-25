using System.Globalization;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;

namespace RadimHub.Archivist;

/// <summary>One folder with originals. A folder inside another one names it as its parent and is restored as its subfolder.</summary>
/// <param name="Id">Valid in this snapshot only.</param>
/// <param name="Label">The name of the folder. The path of the computer that made the backup is not written anywhere.</param>
/// <param name="Folder">The relative path below the parent, empty without one.</param>
public sealed record MediaRootEntry(string Id, string Label, string? Parent, string Folder);

/// <param name="Id">The permanent identity of the catalogue, see <see cref="OpenCatalog.Id"/>.</param>
/// <param name="Root">Null for a catalogue without a folder.</param>
/// <param name="Links">How many images of the records name a file.</param>
/// <param name="WithoutPath">How many images of the records name no file, so there is nothing to back up for them.</param>
public sealed record MediaCatalogEntry(string Id, string Name, string? Root, int Links, int WithoutPath);

public sealed record MediaFileEntry(string Root, string Path, long Length, string Sha256, DateTime ModifiedUtc);

/// <summary>Something that a backup does not have, with its exact reason, see <see cref="MediaReason"/>.</summary>
/// <param name="Path">A text for the user. It is never used as a path again, because some of the reasons are about its form.</param>
/// <param name="Link">The record and the side that names the file.</param>
/// <param name="Links">How many known links of the catalogues are affected.</param>
public sealed record MediaException(string Reason, string? Catalog, string? Root, string? Path, string? Link, int Links);

public static class MediaReason
{
    /// <summary>A catalogue names a file that is not there.</summary>
    public const string Missing = "missing";
    /// <summary>A catalogue names something outside its folder.</summary>
    public const string OutsideScope = "outsideScope";
    /// <summary>A catalogue names files and has no folder.</summary>
    public const string NoMediaFolder = "noMediaFolder";
    /// <summary>The whole folder; nobody knows what is in it.</summary>
    public const string RootMissing = "rootMissing", RootNoAccess = "rootNoAccess";
    /// <summary>A subfolder; nobody knows what is in it.</summary>
    public const string FolderNoAccess = "folderNoAccess", FolderLink = "folderLink";
    public const string FileNoAccess = "fileNoAccess", FileLink = "fileLink", NotLocal = "notLocal", BadName = "badName";

    internal static readonly string[] OfLink = [Missing, OutsideScope], OfRoot = [RootMissing, RootNoAccess], OfPath = [FolderNoAccess, FolderLink, FileNoAccess, FileLink, NotLocal, BadName];
}

/// <param name="HintName">Only for finding the archive again. It proves nothing and is never opened without the user.</param>
public sealed record CatalogBackupReference(Guid BackupId, DateTimeOffset CreatedUtc, string Fingerprint, string HintName, string HintPath)
{
    /// <summary>The only proof that an archive belongs to the snapshot: the identity of the backup and the state of the catalogues in it.</summary>
    public bool Matches(ArchivedCatalogs archive) => archive.BackupId == BackupId && archive.Snapshot.Fingerprint == Fingerprint;
}

/// <summary>
/// AR-07B / HER-142-01: one version of the originals of all catalogues. Version 1 is paired with one archive of Backup V2;
/// version 2 (HER-142-01) is an independent gallery snapshot with <see cref="CatalogBackup"/> set to null.
/// Written once and never changes. Reading is strict: whatever is not exactly a manifest of a known version with a matching
/// checksum, unambiguous paths and counts that agree is refused as a whole. The checksum finds damage; it is no signature.
/// </summary>
public sealed class MediaSnapshot
{
    public const string Format = "radimnexus.archivist.media-snapshot";
    public const int Version = 1, IndependentVersion = 2, MaxFiles = 200_000, MaxExceptions = 20_000;

    private readonly Dictionary<string, MediaRootEntry> _roots;

    internal MediaSnapshot(string id, string repositoryId, DateTimeOffset createdUtc, CatalogBackupReference? backup, IEnumerable<MediaCatalogEntry> catalogs,
        IEnumerable<MediaRootEntry> roots, IEnumerable<MediaFileEntry> files, IEnumerable<MediaException> exceptions)
    {
        (Id, RepositoryId, CreatedUtc, CatalogBackup) = (id, repositoryId, createdUtc.ToUniversalTime(), backup);
        (Catalogs, Roots, Files, Exceptions) = ([.. catalogs], [.. roots], [.. files], [.. exceptions]);
        if (Files.Count > MaxFiles) throw Damaged("má příliš mnoho souborů");
        if (Exceptions.Count > MaxExceptions) throw Damaged("má příliš mnoho výjimek");
        _roots = Check();
    }

    public string Id { get; }
    public string RepositoryId { get; }
    public DateTimeOffset CreatedUtc { get; }
    /// <summary>Paired Backup V2 catalog archive for legacy v1 R4 snapshots; null for independent v2 gallery snapshots (HER-142-01).</summary>
    public CatalogBackupReference? CatalogBackup { get; }
    /// <summary>True for independent gallery snapshots (version 2) that carry no paired Backup V2 archive.</summary>
    public bool IsIndependent => CatalogBackup == null;
    public int ManifestVersion => IsIndependent ? IndependentVersion : Version;
    public IReadOnlyList<MediaCatalogEntry> Catalogs { get; }
    public IReadOnlyList<MediaRootEntry> Roots { get; }
    public IReadOnlyList<MediaFileEntry> Files { get; }
    public IReadOnlyList<MediaException> Exceptions { get; }
    /// <summary>Everything that was approved and everything that the catalogues name is here. Only this can be restored together with the catalogues.</summary>
    public bool Complete => Exceptions.Count == 0;
    public long Bytes => Files.Sum(f => f.Length);

    /// <summary>The roots that are restored into a folder of their own.</summary>
    public IEnumerable<MediaRootEntry> Trees => Roots.Where(r => r.Parent == null);
    /// <summary>Each content once, with its length.</summary>
    public IReadOnlyDictionary<string, long> Objects()
    {
        var result = new Dictionary<string, long>(StringComparer.Ordinal);
        foreach (var file in Files) result[file.Sha256] = file.Length;
        return result;
    }

    /// <summary>The tree of a root and the place of the root in it.</summary>
    internal (string Tree, string Folder) Place(string root)
    {
        var entry = _roots[root];
        string folder = entry.Folder;
        while (entry.Parent != null) { entry = _roots[entry.Parent]; folder = Join(entry.Folder, folder); }
        return (entry.Id, folder);
    }

    /// <summary>The path of a file in its tree.</summary>
    internal (string Tree, string Path) Place(MediaFileEntry file) { var (tree, folder) = Place(file.Root); return (tree, Join(folder, file.Path)); }

    internal static string Join(string folder, string path) => folder.Length == 0 ? path : path.Length == 0 ? folder : folder + "/" + path;

    // ---- Rules, the same for a new manifest and for one that was read -------------------------------------------------------

    private Dictionary<string, MediaRootEntry> Check()
    {
        if (!CatalogSet.IsId(Id) || !CatalogSet.IsId(RepositoryId)) throw Damaged("má neplatnou identitu");
        if (CatalogBackup != null && (CatalogBackup.BackupId == Guid.Empty || !IsHash(CatalogBackup.Fingerprint))) throw Damaged("nemá platné párování s katalogovou zálohou");
        var roots = new Dictionary<string, MediaRootEntry>(StringComparer.Ordinal);
        // A parent comes before its children, so there is no circle.
        foreach (var root in Roots)
            if (root.Id.Length is 0 or > 16 || !root.Id.All(char.IsAsciiLetterOrDigit) || (root.Parent == null ? root.Folder.Length != 0 : !roots.ContainsKey(root.Parent) || !IsPath(root.Folder)) || !roots.TryAdd(root.Id, root))
                throw Damaged("má nejednoznačné složky");
        var catalogs = new HashSet<string>(StringComparer.Ordinal);
        foreach (var catalog in Catalogs)
            if (!CatalogSet.IsId(catalog.Id) || !catalogs.Add(catalog.Id) || catalog.Root != null && !roots.ContainsKey(catalog.Root) || catalog.Links < 0 || catalog.WithoutPath < 0)
                throw Damaged("má neplatné katalogy");
        if (Roots.Any(r => Catalogs.All(c => c.Root != r.Id))) throw Damaged("má složku bez katalogu");
        foreach (var e in Exceptions)
            if (e.Links < 0 || !(MediaReason.OfRoot.Contains(e.Reason) ? Known(e.Root) && e is { Catalog: null, Path: null, Link: null }
                : MediaReason.OfPath.Contains(e.Reason) ? Known(e.Root) && e is { Catalog: null, Path.Length: > 0, Link: null }
                : MediaReason.OfLink.Contains(e.Reason) ? e.Catalog != null && catalogs.Contains(e.Catalog) && e.Link is { Length: > 0 } && (e.Reason != MediaReason.Missing || Known(e.Root) && e.Path is { Length: > 0 })
                : e.Reason == MediaReason.NoMediaFolder && e.Catalog != null && catalogs.Contains(e.Catalog) && e is { Root: null, Path: null, Link: null })) throw Damaged("má neplatné výjimky");
        if (!Complete && Files.Count == 0) throw Damaged("neobsahuje žádný soubor");

        var names = new MediaNames();
        var places = Roots.Select(r => (r.Id, Place: Place(r.Id, roots))).ToArray();
        foreach (var (id, place) in places)
            if (place.Folder.Length > 0 && names.Add(place.Tree, place.Folder, folder: true) is { }) throw Damaged("má nejednoznačné cesty");
        var lengths = new Dictionary<string, long>(StringComparer.Ordinal);
        foreach (var file in Files)
        {
            if (!roots.ContainsKey(file.Root) || !IsPath(file.Path) || file.Length < 0 || !IsHash(file.Sha256) || file.ModifiedUtc.Kind != DateTimeKind.Utc) throw Damaged("má neplatný soubor");
            if (lengths.TryGetValue(file.Sha256, out long length) ? length != file.Length : !lengths.TryAdd(file.Sha256, file.Length)) throw Damaged("má u stejného obsahu dvě délky");
            var (tree, folder) = places.First(p => p.Id == file.Root).Place;
            string path = Join(folder, file.Path);
            // A file belongs to the deepest root; under an outer one its owner would not be clear.
            if (places.Any(p => p.Id != file.Root && p.Place.Tree == tree && p.Place.Folder.Length > folder.Length && path.StartsWith(p.Place.Folder + "/", StringComparison.OrdinalIgnoreCase))) throw Damaged("má soubor u nesprávné složky");
            if (names.Add(tree, path, folder: false) is { }) throw Damaged("má nejednoznačné cesty");
        }
        return roots;

        bool Known(string? root) => root != null && roots.ContainsKey(root);
        static (string Tree, string Folder) Place(string id, Dictionary<string, MediaRootEntry> roots)
        {
            var entry = roots[id];
            string folder = entry.Folder;
            while (entry.Parent != null) { entry = roots[entry.Parent]; folder = Join(entry.Folder, folder); }
            return (entry.Id, folder);
        }
    }

    internal static bool IsHash(string? text) => text is { Length: 64 } && text.All(char.IsAsciiHexDigitLower);
    /// <summary>Exactly the form that is written: accepted by <see cref="RelativePath"/> and with nothing to simplify.</summary>
    internal static bool IsPath(string text) => RelativePath.Refusal(text, out var parts) == null && string.Join('/', parts) == text;
    private static MigrationException Damaged(string what) => new("snapshotDamaged", $"Záznam zálohy médií {what}. Nepoužije se.");

    // ---- Document -----------------------------------------------------------------------------------------------------------

    private const string TimeFormat = "yyyy-MM-dd'T'HH:mm:ss.fffffff'Z'";
    internal static string Time(DateTime utc) => utc.ToString(TimeFormat, CultureInfo.InvariantCulture);
    internal static DateTime? Time(string? text) => DateTime.TryParseExact(text, TimeFormat, CultureInfo.InvariantCulture, DateTimeStyles.AssumeUniversal | DateTimeStyles.AdjustToUniversal, out var value) ? value : null;

    internal byte[] ToBytes() => SealedJson.Write(new JsonObject
    {
        ["format"] = Format, ["version"] = ManifestVersion, ["repositoryId"] = RepositoryId, ["snapshotId"] = Id, ["createdUtc"] = Time(CreatedUtc.UtcDateTime),
        ["catalogBackup"] = CatalogBackup == null ? null : new JsonObject
        {
            ["backupId"] = CatalogBackup.BackupId.ToString("D"), ["createdUtc"] = Time(CatalogBackup.CreatedUtc.UtcDateTime), ["contract"] = CatalogSnapshot.Contract, ["fingerprint"] = CatalogBackup.Fingerprint,
            ["hint"] = new JsonObject { ["name"] = CatalogBackup.HintName, ["path"] = CatalogBackup.HintPath }
        },
        ["complete"] = Complete,
        ["catalogs"] = new JsonArray([.. Catalogs.Select(c => (JsonNode)new JsonObject { ["id"] = c.Id, ["name"] = c.Name, ["root"] = c.Root, ["links"] = c.Links, ["withoutPath"] = c.WithoutPath })]),
        ["roots"] = new JsonArray([.. Roots.Select(r => (JsonNode)new JsonObject { ["id"] = r.Id, ["label"] = r.Label, ["parent"] = r.Parent, ["folder"] = r.Folder })]),
        ["files"] = new JsonArray([.. Files.Select(f => (JsonNode)new JsonObject { ["root"] = f.Root, ["path"] = f.Path, ["length"] = f.Length, ["sha256"] = f.Sha256, ["modifiedUtc"] = Time(f.ModifiedUtc) })]),
        ["exceptions"] = new JsonArray([.. Exceptions.Select(e => (JsonNode)new JsonObject { ["reason"] = e.Reason, ["catalog"] = e.Catalog, ["root"] = e.Root, ["path"] = e.Path, ["link"] = e.Link, ["links"] = e.Links })]),
        ["totals"] = new JsonObject { ["files"] = Files.Count, ["bytes"] = Bytes, ["objects"] = Objects().Count }
    });

    internal static MediaSnapshot Read(byte[] bytes)
    {
        var root = SealedJson.Read(bytes, Format, Version, IndependentVersion, "Záznam zálohy médií", "snapshotDamaged", out int foundVersion);
        try
        {
            Names(root, "format", "version", "repositoryId", "snapshotId", "createdUtc", "catalogBackup", "complete", "catalogs", "roots", "files", "exceptions", "totals");
            CatalogBackupReference? backupRef = null;
            if (root["catalogBackup"] == null)
            {
                if (foundVersion < IndependentVersion) throw Damaged("nemá platné párování s katalogovou zálohou");
            }
            else
            {
                if (foundVersion >= IndependentVersion) throw Damaged("má neplatné párování s katalogovou zálohou");
                var backup = Object(root["catalogBackup"], "backupId", "createdUtc", "contract", "fingerprint", "hint");
                var hint = Object(backup["hint"], "name", "path");
                if (Text(backup["contract"]) != CatalogSnapshot.Contract || !Guid.TryParseExact(Text(backup["backupId"]), "D", out var backupId)) throw Damaged("nemá platné párování s katalogovou zálohou");
                backupRef = new(backupId, When(backup["createdUtc"]), Text(backup["fingerprint"]), Text(hint["name"]), Text(hint["path"]));
            }
            var snapshot = new MediaSnapshot(Text(root["snapshotId"]), Text(root["repositoryId"]), When(root["createdUtc"]),
                backupRef,
                List(root["catalogs"], "id", "name", "root", "links", "withoutPath").Select(c => new MediaCatalogEntry(Text(c["id"]), Text(c["name"]), Maybe(c["root"]), Count(c["links"]), Count(c["withoutPath"]))),
                List(root["roots"], "id", "label", "parent", "folder").Select(r => new MediaRootEntry(Text(r["id"]), Text(r["label"]), Maybe(r["parent"]), Text(r["folder"]))),
                List(root["files"], "root", "path", "length", "sha256", "modifiedUtc").Select(f => new MediaFileEntry(Text(f["root"]), Text(f["path"]), Number(f["length"]), Text(f["sha256"]), When(f["modifiedUtc"]))),
                List(root["exceptions"], "reason", "catalog", "root", "path", "link", "links").Select(e => new MediaException(Text(e["reason"]), Maybe(e["catalog"]), Maybe(e["root"]), Maybe(e["path"]), Maybe(e["link"]), Count(e["links"]))));
            var totals = Object(root["totals"], "files", "bytes", "objects");
            if (Number(totals["files"]) != snapshot.Files.Count || Number(totals["bytes"]) != snapshot.Bytes || Number(totals["objects"]) != snapshot.Objects().Count) throw Damaged("má nesouhlasné součty");
            if (root["complete"]!.GetValueKind() is not (JsonValueKind.True or JsonValueKind.False) || root["complete"]!.GetValue<bool>() != snapshot.Complete) throw Damaged("má příznak úplnosti, který nesouhlasí s výjimkami");
            return snapshot;
        }
        catch (Exception error) when (error is InvalidOperationException or NullReferenceException or FormatException or OverflowException) { throw Damaged("není platný"); }

        static string Text(JsonNode? node) => StrictJson.Text(node) ?? throw Damaged("není platný");
        static string? Maybe(JsonNode? node) => node == null ? null : Text(node);
        static long Number(JsonNode? node) => StrictJson.Kind(node) == JsonValueKind.Number && long.TryParse(node!.ToJsonString(), NumberStyles.None, CultureInfo.InvariantCulture, out long value) ? value : throw Damaged("není platný");
        static int Count(JsonNode? node) => checked((int)Number(node));
        static DateTime When(JsonNode? node) => Time(Text(node)) ?? throw Damaged("má neplatný čas");
        static JsonObject Object(JsonNode? node, params string[] names) { var result = node as JsonObject ?? throw Damaged("není platný"); Names(result, names); return result; }
        static IEnumerable<JsonObject> List(JsonNode? node, params string[] names) => (node as JsonArray ?? throw Damaged("není platný")).Select(n => Object(n, names));
        static void Names(JsonObject node, params string[] names) { if (node.Count != names.Length || names.Any(n => !node.ContainsKey(n))) throw Damaged("má neznámá nebo chybějící pole"); }
    }
}

/// <summary>
/// The paths of the trees of one snapshot as any target would see them. Two names that differ only by the case of letters or
/// by the composition of Unicode may be one file elsewhere, so they are refused; no name is ever changed.
/// </summary>
internal sealed class MediaNames
{
    private readonly Dictionary<string, (string Path, bool Folder)> _known = new(StringComparer.Ordinal);

    /// <returns>The path that stands in the way, null when there is none.</returns>
    internal string? Add(string tree, string path, bool folder)
    {
        for (int end = path.IndexOf('/'); end > 0; end = path.IndexOf('/', end + 1))
            if (Put(tree, path[..end], true) is { } above) return above;
        return Put(tree, path, folder);
    }

    private string? Put(string tree, string path, bool folder)
    {
        string key = tree + ":" + path.Normalize(NormalizationForm.FormC).ToUpperInvariant();
        if (_known.TryAdd(key, (path, folder))) return null;
        var known = _known[key];
        return known.Folder && folder && known.Path == path ? null : known.Path;
    }
}

/// <summary>A small document with a checksum of everything else in it. It finds damage and unfinished writing, it is no signature.</summary>
internal static class SealedJson
{
    private const string Checksum = "checksum";

    internal static byte[] Write(JsonObject content)
    {
        content[Checksum] = StrictJson.Sha256(StrictJson.Write(content));
        return StrictJson.Write(content);
    }

    /// <summary>The content without the checksum. The bytes must be exactly those that this application writes.</summary>
    internal static JsonObject Read(byte[] bytes, string format, int version, string what, string code) =>
        Read(bytes, format, version, version, what, code, out _);

    /// <summary>Reads a sealed JSON document accepting inclusive version range [<paramref name="minVersion"/>, <paramref name="maxVersion"/>].</summary>
    internal static JsonObject Read(byte[] bytes, string format, int minVersion, int maxVersion, string what, string code, out int foundVersion)
    {
        JsonObject root;
        try { root = StrictJson.Parse(bytes) as JsonObject ?? throw Damaged(); }
        catch (MigrationException error) when (error.Code != code) { throw Damaged(error); }
        if (StrictJson.Text(root["format"]) != format) throw Damaged();
        // Asked before the checksum: a newer version may compute it in another way.
        if (StrictJson.Kind(root["version"]) != JsonValueKind.Number || !int.TryParse(root["version"]!.ToJsonString(), NumberStyles.None, CultureInfo.InvariantCulture, out int found)) throw Damaged();
        if (found < minVersion || found > maxVersion)
        {
            string supported = minVersion == maxVersion ? minVersion.ToString(CultureInfo.InvariantCulture) : $"{minVersion}–{maxVersion}";
            throw new MigrationException("newerFormat", $"{what} má nepodporovanou verzi {found}. Tato verze zná jen {supported}.");
        }
        if (!StrictJson.Write(root).AsSpan().SequenceEqual(bytes) || StrictJson.Text(root[Checksum]) is not { } sum) throw Damaged();
        root.Remove(Checksum);
        if (StrictJson.Sha256(StrictJson.Write(root)) != sum) throw Damaged();
        foundVersion = found;
        return root;

        MigrationException Damaged(Exception? inner = null) => new(code, $"{what} je poškozený nebo není od RadimNexusu.", inner);
    }
}
