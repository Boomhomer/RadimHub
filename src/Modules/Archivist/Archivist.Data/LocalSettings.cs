using System.Globalization;
using System.Text.Json;
using System.Text.Json.Nodes;
using RadimHub.Restore;
using RadimHub.Storage;

namespace RadimHub.Archivist;

/// <param name="CardPercent">80 to 140.</param>
public sealed record GalleryPreferences(int CardPercent, CatalogSort Sort, bool AsList)
{
    public static readonly GalleryPreferences Default = new(100, CatalogSort.Id, false);
    public const int SmallestCard = 80, LargestCard = 140;

    internal static GalleryPreferences Read(JsonObject note)
    {
        var gallery = note["gallery"] as JsonObject;
        var sort = StrictJson.Text(gallery?["sort"]) is { } text && Enum.TryParse(text, out CatalogSort known) && Enum.IsDefined(known) ? known : CatalogSort.Id;
        int percent = StrictJson.Kind(gallery?["cardPercent"]) == JsonValueKind.Number && int.TryParse(gallery!["cardPercent"]!.ToJsonString(), NumberStyles.None, CultureInfo.InvariantCulture, out int size)
            ? Math.Clamp(size, SmallestCard, LargestCard) : 100;
        return new(percent, sort, StrictJson.Kind(gallery?["list"]) == JsonValueKind.True);
    }

    internal void Write(JsonObject note)
    {
        if (note["gallery"] is not JsonObject gallery) note["gallery"] = gallery = [];
        gallery["cardPercent"] = CardPercent; gallery["sort"] = Sort.ToString(); gallery["list"] = AsList;
    }
}

/// <summary>R4. C is the default: RadimNexus backs up the catalogue, the originals are the user's own care. B adds the media.</summary>
public enum MediaBackupMode { CatalogOnly, CatalogAndMedia }

/// <param name="Folder">The folder for the backups of the media on this computer. It is remembered also while the mode is C.</param>
public sealed record MediaBackupSettings(MediaBackupMode Mode, string? Folder)
{
    public static readonly MediaBackupSettings Default = new(MediaBackupMode.CatalogOnly, null);
}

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
        try { return _file.Read().Bytes is { } bytes && StrictJson.Parse(bytes) is JsonObject note ? note : []; }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException or MigrationException) { return []; }
    }

    /// <summary>False when the note could not be written; nothing else depends on it.</summary>
    private bool Write(Action<JsonObject> change)
    {
        lock (_gate)
            try
            {
                using (enter())
                {
                    GuardedReplace.EnsureFolder(Path.GetDirectoryName(_file.FilePath)!);
                    LocalStoragePath.Require(_file.FilePath, GuardedReplace.LockSuffix);
                    var note = Read();
                    byte[] before = StrictJson.Write(note);
                    change(note);
                    byte[] after = StrictJson.Write(note);
                    if (!before.AsSpan().SequenceEqual(after) || !File.Exists(_file.FilePath)) _file.Write(_file.Read().Revision, after);
                }
                return true;
            }
            catch (Exception error) when (error is IOException or UnauthorizedAccessException or MigrationException) { return false; }
    }

    internal string? Last => StrictJson.Text(Read()["catalog"]);
    internal bool Remember(string name) => Last == name || Write(note => note["catalog"] = name);

    /// <summary>Anything that is not exactly a known choice means the default, so damage can never switch the media backup on.</summary>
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
