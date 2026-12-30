using System.Globalization;
using System.Text.Json;
using System.Text.Json.Nodes;
using RadimHub.Restore;
using RadimHub.Storage;

namespace RadimHub.Archivist;

/// <summary>HER-18: the look of one record outside the list: the picture with a caption, or an index card with named fields.</summary>
public enum CardLook { Cards, Slips }

/// <param name="CardPercent">80 to 140.</param>
public sealed record GalleryPreferences(int CardPercent, CatalogSort Sort, bool AsList, CardLook Look = CardLook.Cards)
{
    public static readonly GalleryPreferences Default = new(100, CatalogSort.Id, false);
    public const int SmallestCard = 80, LargestCard = 140;

    internal static GalleryPreferences Read(JsonObject note)
    {
        var gallery = note["gallery"] as JsonObject;
        var sort = StrictJson.Text(gallery?["sort"]) is { } text && Enum.TryParse(text, out CatalogSort known) && Enum.IsDefined(known) ? known : CatalogSort.Id;
        int percent = StrictJson.Kind(gallery?["cardPercent"]) == JsonValueKind.Number && int.TryParse(gallery!["cardPercent"]!.ToJsonString(), NumberStyles.None, CultureInfo.InvariantCulture, out int size)
            ? Math.Clamp(size, SmallestCard, LargestCard) : 100;
        var look = StrictJson.Text(gallery?["look"]) is { } name && Enum.TryParse(name, out CardLook chosen) && Enum.IsDefined(chosen) ? chosen : CardLook.Cards;
        return new(percent, sort, StrictJson.Kind(gallery?["list"]) == JsonValueKind.True, look);
    }

    internal void Write(JsonObject note)
    {
        if (note["gallery"] is not JsonObject gallery) note["gallery"] = gallery = [];
        gallery["cardPercent"] = CardPercent; gallery["sort"] = Sort.ToString(); gallery["list"] = AsList; gallery["look"] = Look.ToString();
    }
}

/// <summary>R4. C is the default: RadimNexus backs up the catalogue, the originals are the user's own care. B adds the media.</summary>
public enum MediaBackupMode { CatalogOnly, CatalogAndMedia }

/// <param name="Folder">The folder for the backups of the media on this computer. It is remembered also while the mode is C.</param>
public sealed record MediaBackupSettings(MediaBackupMode Mode, string? Folder)
{
    public static readonly MediaBackupSettings Default = new(MediaBackupMode.CatalogOnly, null);
}

/// <param name="Damaged">The objects that were missing or damaged.</param>
public sealed record MediaCheckNote(DateTime AtUtc, bool Healthy, IReadOnlyList<string> Damaged);

public enum MediaFolderState { NotSet, Available, Missing, Refused, NoAccess }

/// <summary>
/// workspace.json: what belongs to this computer and not to any catalogue. The last catalogue, the folder with the originals
/// of each catalogue by its ID and the choice of the media backup (R4). It is never exported or backed up with a catalogue,
/// so a restore neither brings a path of another computer nor changes one that works here. Losing it loses no data: a missing
/// or damaged file means the defaults. Unknown members survive.
/// </summary>
internal sealed class LocalSettings(string path, Func<IDisposable?> enter)
{
    private readonly DocumentFile _file = new(path);
    private readonly Lock _gate = new();

    private JsonObject Read()
    {
        try { return Parse(_file.Read().Bytes); }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException) { return []; }
    }

    private static JsonObject Parse(byte[]? bytes)
    {
        try { return bytes != null && StrictJson.Parse(bytes) is JsonObject note ? note : []; }
        catch (MigrationException) { return []; }
    }

    /// <summary>
    /// True when the change is on the disk, flushed. False when it could not be written; the file is then what it was. One that
    /// only cannot be read at the moment is never replaced: its notes are the only trace of what was interrupted.
    /// </summary>
    private bool Write(Action<JsonObject> change)
    {
        lock (_gate)
            try
            {
                using (enter())
                {
                    GuardedReplace.EnsureFolder(Path.GetDirectoryName(_file.FilePath)!);
                    LocalStoragePath.Require(_file.FilePath, GuardedReplace.LockSuffix);
                    var current = _file.Read();
                    var note = Parse(current.Bytes);
                    byte[] before = StrictJson.Write(note);
                    change(note);
                    byte[] after = StrictJson.Write(note);
                    if (!before.AsSpan().SequenceEqual(after) || !current.Revision.Exists) _file.Write(current.Revision, after);
                }
                return true;
            }
            catch (Exception error) when (error is IOException or UnauthorizedAccessException or MigrationException) { return false; }
    }

    internal string? Last => StrictJson.Text(Read()["catalog"]);
    internal bool Remember(string name) => Last == name || Write(note => note["catalog"] = name);

    /// <summary>
    /// HER-142-01 (req #8): reads the configured media backup folder while safely ignoring any legacy "mode" value
    /// ("catalogOnly", "catalogAndMedia", or unknown) without crashing or losing other settings.
    /// </summary>
    internal string? MediaBackupFolder => StrictJson.Text((Read()["mediaBackup"] as JsonObject)?["folder"]) is { } path && Path.IsPathFullyQualified(path) ? path : null;

    /// <summary>Legacy-compatible view: when a valid folder is configured, reports it regardless of removed mode flags.</summary>
    internal MediaBackupSettings MediaBackup
    {
        get
        {
            var backup = Read()["mediaBackup"] as JsonObject;
            string? folder = StrictJson.Text(backup?["folder"]) is { } path && Path.IsPathFullyQualified(path) ? path : null;
            return new(StrictJson.Text(backup?["mode"]) == ModeB && folder != null ? MediaBackupMode.CatalogAndMedia : MediaBackupMode.CatalogOnly, folder);
        }
    }

    private const string ModeB = "catalogAndMedia", ModeC = "catalogOnly";

    internal bool SetMediaBackupFolder(string? folder)
    {
        if (folder != null && !Path.IsPathFullyQualified(folder))
            throw new ArgumentException("Záloha médií vyžaduje úplnou cestu ke složce.", nameof(folder));
        return Write(note =>
        {
            if (note["mediaBackup"] is not JsonObject backup) note["mediaBackup"] = backup = [];
            backup.Remove("mode"); // HER-142-01: clean up removed legacy mode flag without touching other keys
            if (folder == null) backup.Remove("folder"); else backup["folder"] = folder;
        });
    }

    internal bool SetMediaBackup(MediaBackupSettings value)
    {
        if (!Enum.IsDefined(value.Mode) || value.Folder != null && !Path.IsPathFullyQualified(value.Folder) || value.Mode == MediaBackupMode.CatalogAndMedia && value.Folder == null)
            throw new ArgumentException("Záloha médií vyžaduje úplnou cestu ke složce.", nameof(value));
        return Write(note =>
        {
            if (note["mediaBackup"] is not JsonObject backup) note["mediaBackup"] = backup = [];
            backup["mode"] = value.Mode == MediaBackupMode.CatalogAndMedia ? ModeB : ModeC;
            if (value.Folder == null) backup.Remove("folder"); else backup["folder"] = value.Folder;
        });
    }

    // ---- AR-07B: notes of the media backup and restore ------------------------------------------------------------------

    private JsonObject? Backup => Read()["mediaBackup"] as JsonObject;
    private static JsonObject BackupOf(JsonObject note) { if (note["mediaBackup"] is not JsonObject backup) note["mediaBackup"] = backup = []; return backup; }

    /// <summary>
    /// The operations of this profile that write into a repository, or that were interrupted there. Only these may be cleaned
    /// up. One is forgotten when its unfinished files are proved to be gone, so a repository that went away keeps its note also
    /// while another one is used. A note that could not be forgotten does no harm: the next backup finds nothing of it and
    /// forgets it. The other way round it would be a trace that is missing, so nothing is written without a note.
    /// </summary>
    internal IReadOnlyList<string> MediaOperations(string repository) => Backup?["operations"] is JsonObject all ? [.. all.Where(o => StrictJson.Text(o.Value) == repository && CatalogSet.IsId(o.Key)).Select(o => o.Key)] : [];
    internal bool NoteMediaOperation(string repository, string operation) => Write(note =>
    {
        if (BackupOf(note)["operations"] is not JsonObject all) BackupOf(note)["operations"] = all = [];
        all[operation] = repository;
    });
    internal bool ForgetMediaOperation(string operation) => Write(note =>
    {
        if (BackupOf(note)["operations"] is not JsonObject all) return;
        all.Remove(operation);
        if (all.Count == 0) BackupOf(note).Remove("operations");
    });

    /// <summary>The last complete check of a repository by this profile. A found defect must stay visible until another check is better.</summary>
    internal MediaCheckNote? MediaCheck(string repository) => Backup?["check"] is JsonObject check && StrictJson.Text(check["repository"]) == repository && MediaSnapshot.Time(StrictJson.Text(check["atUtc"])) is { } at && check["damaged"] is JsonArray damaged
        ? new(at, StrictJson.Kind(check["healthy"]) == JsonValueKind.True, [.. damaged.Select(StrictJson.Text).OfType<string>().Where(MediaSnapshot.IsHash)]) : null;
    internal bool SetMediaCheck(string repository, MediaCheckNote value) => Write(note => BackupOf(note)["check"] = new JsonObject
    {
        ["repository"] = repository, ["atUtc"] = MediaSnapshot.Time(value.AtUtc), ["healthy"] = value.Healthy, ["damaged"] = new JsonArray([.. value.Damaged.Take(1000).Select(d => (JsonNode)d)])
    });

    /// <summary>Where the user found a moved archive of Backup V2. Only a help for looking; the archive is verified each time.</summary>
    internal string? MediaArchive(Guid backup) => StrictJson.Text((Backup?["archives"] as JsonObject)?[backup.ToString("N")]);
    internal bool SetMediaArchive(Guid backup, string path) => MediaArchive(backup) == path || Write(note =>
    {
        if (BackupOf(note)["archives"] is not JsonObject archives) BackupOf(note)["archives"] = archives = [];
        archives[backup.ToString("N")] = path;
    });

    internal JsonObject? MediaRestore => (Read()["mediaRestore"] as JsonObject)?.DeepClone() as JsonObject;
    internal bool SetMediaRestore(JsonObject? value) => Write(note => { if (value == null) note.Remove("mediaRestore"); else note["mediaRestore"] = value.DeepClone(); });

    /// <summary>All the folders and the end of the restore that brought them, in one step: either both are noted, or nothing is.</summary>
    internal bool ConnectMedia(IReadOnlyDictionary<string, string> values) => Write(note =>
    {
        if (note["mediaFolders"] is not JsonObject folders) note["mediaFolders"] = folders = [];
        foreach (var (catalog, folder) in values) folders[catalog] = folder;
        note.Remove("mediaRestore");
    });

    /// <summary>Every noted folder with originals, also of a catalogue that cannot be read now.</summary>
    internal IReadOnlyList<string> MediaFolders => Read()["mediaFolders"] is JsonObject folders ? [.. folders.Select(f => StrictJson.Text(f.Value)).OfType<string>().Where(Path.IsPathFullyQualified).Distinct(StringComparer.OrdinalIgnoreCase)] : [];
    internal string? MediaFolder(string catalog) => StrictJson.Text((Read()["mediaFolders"] as JsonObject)?[catalog]);

    internal bool SetMediaFolder(string catalog, string? folder) => Write(note =>
    {
        if (note["mediaFolders"] is not JsonObject folders) note["mediaFolders"] = folders = [];
        if (folder == null) folders.Remove(catalog); else folders[catalog] = folder;
    });

    /// <summary>Opens the folder for a moment without following a link. Nothing in it is listed, read or written.</summary>
    internal static MediaFolderState Check(string? folder)
    {
        if (string.IsNullOrEmpty(folder)) return MediaFolderState.NotSet;
        if (!Path.IsPathFullyQualified(folder)) return MediaFolderState.Refused;
        // A drive that is not connected now is a missing folder, not a forbidden one. A network drive is refused before it is asked for anything.
        if (folder.Length > 2 && char.IsAsciiLetter(folder[0]) && folder[1] == ':' && new DriveInfo(folder[..1]).DriveType == DriveType.NoRootDirectory) return MediaFolderState.Missing;
        try { MediaRoot.Open(folder).Dispose(); return MediaFolderState.Available; }
        catch (PathRefusedException) { return MediaFolderState.Refused; }
        catch (FileNotFoundException) { return MediaFolderState.Missing; }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException or ArgumentException or NotSupportedException) { return MediaFolderState.NoAccess; }
    }
}
