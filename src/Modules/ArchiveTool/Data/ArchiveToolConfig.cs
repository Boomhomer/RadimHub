using System.IO.Compression;
using System.Text.Json;
using System.Text.Json.Serialization;
using RadimHub.ArchiveProcessing;
using RadimHub.Backup;
using RadimHub.Profiles;
using RadimHub.Restore;
using RadimHub.Storage;

namespace RadimHub.Modules.ArchiveTool.Data;

public enum OutputLocationMode { NextToInput, CustomDirectory }

/// <summary>Portable compression profile. Never stores input file lists, passwords, code pages or history.</summary>
public sealed record CompressProfile(
    CompressionLevel Level = CompressionLevel.Optimal,
    bool SeparateArchives = false,
    bool KeepRoot = true,
    OutputLocationMode OutputMode = OutputLocationMode.NextToInput,
    string? CustomOutputDirectory = null,
    Conflict ConflictPolicy = Conflict.Reject)
{
    public static CompressProfile StandardZip => new(CompressionLevel.Optimal, false, true, OutputLocationMode.NextToInput, null, Conflict.Reject);
    public static CompressProfile FastZip => new(CompressionLevel.Fastest, false, true, OutputLocationMode.NextToInput, null, Conflict.Reject);

    public static void Validate(CompressProfile p)
    {
        if (p is null) throw new InvalidDataException("Profil komprese chybí.");
        if (!ZipSession.Levels.Contains(p.Level))
            throw new InvalidDataException($"Nepodporovaná úroveň komprese: {p.Level}.");
        if (!Enum.IsDefined(p.OutputMode))
            throw new InvalidDataException("Neznámý výstupní režim komprese.");
        if (!Enum.IsDefined(p.ConflictPolicy))
            throw new InvalidDataException("Neznámá politika kolizí.");
        if (p.CustomOutputDirectory is { Length: > 32000 })
            throw new InvalidDataException("Cesta výstupní složky je příliš dlouhá.");
    }

    public string Describe()
    {
        string lvl = Level switch
        {
            CompressionLevel.NoCompression => "Bez komprese",
            CompressionLevel.Fastest => "Rychlá",
            CompressionLevel.SmallestSize => "Vysoká",
            _ => "Normální"
        };
        string batch = SeparateArchives ? "Samostatné archivy" : "Jeden archiv";
        string root = KeepRoot ? "Zachovat kořen" : "Pouze obsah";
        string conf = ConflictPolicy switch { Conflict.Skip => "Přeskočit", Conflict.Number => "Očíslovat", _ => "Nepřepsat" };
        string dest = OutputMode == OutputLocationMode.CustomDirectory && !string.IsNullOrWhiteSpace(CustomOutputDirectory)
            ? $"Vlastní ({CustomOutputDirectory})"
            : "Vedle vstupu";
        return $"ZIP · {lvl} · {batch} · {root} · {dest} · Kolize: {conf}";
    }
}

/// <summary>Portable extraction profile. Always targets a new directory; never merges into an existing tree.</summary>
public sealed record ExtractProfile(
    OutputLocationMode OutputMode = OutputLocationMode.NextToInput,
    string? CustomOutputDirectory = null,
    Conflict ConflictPolicy = Conflict.Reject)
{
    public static ExtractProfile DefaultExtract => new(OutputLocationMode.NextToInput, null, Conflict.Reject);

    public static void Validate(ExtractProfile p)
    {
        if (p is null) throw new InvalidDataException("Profil extrakce chybí.");
        if (!Enum.IsDefined(p.OutputMode))
            throw new InvalidDataException("Neznámý výstupní režim extrakce.");
        if (!Enum.IsDefined(p.ConflictPolicy))
            throw new InvalidDataException("Neznámá politika kolizí.");
        if (p.CustomOutputDirectory is { Length: > 32000 })
            throw new InvalidDataException("Cesta cílové složky je příliš dlouhá.");
    }

    public string Describe()
    {
        string conf = ConflictPolicy switch { Conflict.Skip => "Přeskočit", Conflict.Number => "Očíslovat", _ => "Nepřepsat" };
        string dest = OutputMode == OutputLocationMode.CustomDirectory && !string.IsNullOrWhiteSpace(CustomOutputDirectory)
            ? $"Podsložka v ({CustomOutputDirectory})"
            : "Nová složka vedle archivu";
        return $"ZIP extrakce · {dest} · Kolize: {conf}";
    }
}

/// <summary>Owns both profile families of Singularity (compression &amp; extraction) over standard RadimHub.Profiles.</summary>
public sealed class ArchiveToolServices
{
    public const string ComponentId = "ArchiveTool";
    public static readonly ProfileFamily<CompressProfile> CompressFamily = new(ComponentId, "compress", 1, CompressProfile.Validate);
    public static readonly ProfileFamily<ExtractProfile> ExtractFamily = new(ComponentId, "extract", 1, ExtractProfile.Validate);

    private readonly string _dataDirectory;
    private readonly Func<IDisposable>? _enterWriter;
    private ProfileStore<CompressProfile>? _compressStore;
    private ProfileStore<ExtractProfile>? _extractStore;

    public ArchiveToolServices(string dataDirectory, Func<IDisposable>? enterWriter = null)
    {
        _dataDirectory = dataDirectory;
        _enterWriter = enterWriter;
        CompressLibrary = new ProfileLibrary<CompressProfile>(() => CompressStore, p => p.Describe(), () => CompressProfile.StandardZip);
        ExtractLibrary = new ProfileLibrary<ExtractProfile>(() => ExtractStore, p => p.Describe(), () => ExtractProfile.DefaultExtract);
    }

    public string DataDirectory => _dataDirectory;
    public IProfileLibrary CompressLibrary { get; }
    public IProfileLibrary ExtractLibrary { get; }

    public ProfileStore<CompressProfile> CompressStore
    {
        get
        {
            if (_compressStore is not null) return _compressStore;
            _compressStore = new ProfileStore<CompressProfile>(_dataDirectory, CompressFamily, _enterWriter, p => LocalStoragePath.Require(p, ".write.lock"));
            EnsureDefaultCompressProfiles(_compressStore);
            return _compressStore;
        }
    }

    public ProfileStore<ExtractProfile> ExtractStore
    {
        get
        {
            if (_extractStore is not null) return _extractStore;
            _extractStore = new ProfileStore<ExtractProfile>(_dataDirectory, ExtractFamily, _enterWriter, p => LocalStoragePath.Require(p, ".write.lock"));
            EnsureDefaultExtractProfiles(_extractStore);
            return _extractStore;
        }
    }

    public void Reload()
    {
        _compressStore?.Reload();
        _extractStore?.Reload();
    }

    private static void EnsureDefaultCompressProfiles(ProfileStore<CompressProfile> store)
    {
        if (store.Inspect().Profiles.Count > 0) return;
        var std = store.Create("Běžný ZIP", CompressProfile.StandardZip);
        store.Create("Rychlá komprese", CompressProfile.FastZip);
        store.SetDefault(std.Id);
    }

    private static void EnsureDefaultExtractProfiles(ProfileStore<ExtractProfile> store)
    {
        if (store.Inspect().Profiles.Count > 0) return;
        var def = store.Create("Výchozí rozbalení", ExtractProfile.DefaultExtract);
        store.SetDefault(def.Id);
    }

    /// <summary>Checks whether a path is a valid existing local fixed NTFS directory suitable for writing.</summary>
    public static bool IsValidNtfsDirectory(string? path, out string? reason)
    {
        reason = null;
        if (string.IsNullOrWhiteSpace(path)) { reason = "Cesta není zadána."; return false; }
        try
        {
            if (path.StartsWith(@"\\", StringComparison.Ordinal)) { reason = "Síťové cesty (UNC/SMB) nejsou pro zápis podporovány."; return false; }
            string full = Path.GetFullPath(path);
            string? root = Path.GetPathRoot(full);
            if (string.IsNullOrEmpty(root) || full.Length < 3 || full[1] != ':') { reason = "Neplatná lokální cesta."; return false; }
            var drive = new DriveInfo(root);
            if (!drive.IsReady) { reason = $"Svazek {root} není připraven."; return false; }
            if (drive.DriveType != DriveType.Fixed || !string.Equals(drive.DriveFormat, "NTFS", StringComparison.OrdinalIgnoreCase))
            {
                reason = $"Zápis vyžaduje lokální pevný disk NTFS (svazek {root} je {drive.DriveType}/{drive.DriveFormat}).";
                return false;
            }
            if (!Directory.Exists(full)) { reason = $"Cílová složka „{full}“ neexistuje."; return false; }
            if (File.GetAttributes(full).HasFlag(FileAttributes.ReparsePoint)) { reason = "Cílová složka nesmí být odkaz/junction."; return false; }
            return true;
        }
        catch (Exception ex) { reason = ex.Message; return false; }
    }
}

/// <summary>Portable Backup V2 payload (version 1) for Singularity configuration (profiles only; never archives, originals, temp or recovery journals).</summary>
public sealed record ArchiveToolPortable(
    int SchemaVersion,
    ProfileLibraryContent<CompressProfile> Compress,
    ProfileLibraryContent<ExtractProfile> Extract);

/// <summary>Backup V2 adapter and restore targets for Singularity configuration (profiles only).</summary>
public static class ArchiveToolTransfer
{
    public const string CompressTargetId = "archivetool.compress";
    public const string ExtractTargetId = "archivetool.extract";
    public const int PayloadVersion = 1;
    public const int SchemaVersion = 1;

    private static readonly JsonSerializerOptions JsonOpts = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        UnmappedMemberHandling = JsonUnmappedMemberHandling.Disallow,
        RespectRequiredConstructorParameters = true,
        WriteIndented = true
    };

    public static string CompressPath(string directory) => ProfileStore<CompressProfile>.PathOf(directory, ArchiveToolServices.CompressFamily);
    public static string ExtractPath(string directory) => ProfileStore<ExtractProfile>.PathOf(directory, ArchiveToolServices.ExtractFamily);

    public static BackupAdapter Backup(string directory) =>
        BackupAdapter.Create<ArchiveToolPortable>(
            ArchiveToolServices.ComponentId,
            PayloadVersion,
            _ => ValueTask.FromResult(Capture(directory)),
            ValidatePortable);

    public static IReadOnlyList<IRestoreTarget> Restore(string directory) =>
    [
        new ArchiveToolCompressRestoreTarget(directory),
        new ArchiveToolExtractRestoreTarget(directory)
    ];

    public static ArchiveToolPortable Capture(string directory)
    {
        var compress = ReadLibrary(directory, ArchiveToolServices.CompressFamily, CompressPath(directory));
        var extract = ReadLibrary(directory, ArchiveToolServices.ExtractFamily, ExtractPath(directory));
        return new(SchemaVersion, compress, extract);
    }

    private static ProfileLibraryContent<T> ReadLibrary<T>(string directory, ProfileFamily<T> family, string file)
        where T : notnull
    {
        if (!File.Exists(file)) return new([], null, null);
        LocalStoragePath.Require(file, ".write.lock");
        byte[]? bytes = new DocumentFile(file).Read().Bytes;
        return bytes is null ? new([], null, null) : ProfileStore<T>.DecodeLibrary(family, bytes);
    }

    public static void ValidatePortable(ArchiveToolPortable portable)
    {
        if (portable is null) throw new InvalidDataException("Záloha Singularity neobsahuje data.");
        if (portable.SchemaVersion != SchemaVersion) throw new InvalidDataException("Nepodporovaná verze schématu Singularity.");
        if (portable.Compress?.Profiles is null || portable.Extract?.Profiles is null)
            throw new InvalidDataException("Záloha Singularity neobsahuje platné rodiny profilů.");
        foreach (var p in portable.Compress.Profiles) CompressProfile.Validate(p.Value);
        foreach (var p in portable.Extract.Profiles) ExtractProfile.Validate(p.Value);
    }

    public static ArchiveToolPortable Decode(int version, JsonElement payload)
    {
        if (version != PayloadVersion) throw new InvalidDataException("Nepodporovaná verze zálohy Singularity.");
        var portable = payload.Deserialize<ArchiveToolPortable>(JsonOpts)
            ?? throw new InvalidDataException("Záloha Singularity je prázdná.");
        ValidatePortable(portable);
        return portable;
    }

    /// <summary>Sanitizes machine-specific paths on restore: never silently activates an invalid or non-NTFS directory.</summary>
    public static ArchiveToolPortable SanitizeForMachine(ArchiveToolPortable incoming)
    {
        var compProfiles = incoming.Compress.Profiles.Select(p =>
        {
            if (p.Value.OutputMode == OutputLocationMode.CustomDirectory
                && !ArchiveToolServices.IsValidNtfsDirectory(p.Value.CustomOutputDirectory, out _))
            {
                return p with { Value = p.Value with { OutputMode = OutputLocationMode.NextToInput, CustomOutputDirectory = null } };
            }
            return p;
        }).ToArray();

        var extProfiles = incoming.Extract.Profiles.Select(p =>
        {
            if (p.Value.OutputMode == OutputLocationMode.CustomDirectory
                && !ArchiveToolServices.IsValidNtfsDirectory(p.Value.CustomOutputDirectory, out _))
            {
                return p with { Value = p.Value with { OutputMode = OutputLocationMode.NextToInput, CustomOutputDirectory = null } };
            }
            return p;
        }).ToArray();

        return incoming with
        {
            Compress = incoming.Compress with { Profiles = compProfiles },
            Extract = incoming.Extract with { Profiles = extProfiles }
        };
    }
}

internal sealed class ArchiveToolCompressRestoreTarget(string directory)
    : DocumentRestoreTarget(ArchiveToolServices.ComponentId, ArchiveToolTransfer.CompressTargetId, ArchiveToolTransfer.CompressPath(directory))
{
    public override TargetPreview Plan(BackupComponent input, RestoreMode mode, IReadOnlyList<RestoreResolution> resolutions, PathRemapper paths)
    {
        var (revision, bytes) = ReadCurrent();
        ProfileLibraryContent<CompressProfile> local;
        try { local = bytes is null ? new([], null, null) : ProfileStore<CompressProfile>.DecodeLibrary(ArchiveToolServices.CompressFamily, bytes); }
        catch (InvalidDataException error) { throw new InvalidDataException("Místní profily komprese Singularity nelze bezpečně přečíst.", error); }

        var incoming = ArchiveToolTransfer.SanitizeForMachine(ArchiveToolTransfer.Decode(input.PayloadVersion, input.Payload)).Compress;
        var candidate = mode == RestoreMode.Replace ? incoming : MergeLibraries(local, incoming);
        byte[] encoded = ProfileStore<CompressProfile>.EncodeLibrary(ArchiveToolServices.CompressFamily, candidate);
        var changes = new RestoreChange[]
        {
            new(Guid.Empty, RestoreChangeKind.Changed, $"Profily komprese: {local.Profiles.Count}", $"Profily komprese: {candidate.Profiles.Count}")
        };
        return new(revision, encoded, changes, []);
    }

    protected override void ValidateCandidate(ReadOnlySpan<byte> candidate) =>
        ProfileStore<CompressProfile>.DecodeLibrary(ArchiveToolServices.CompressFamily, candidate.ToArray());

    private static ProfileLibraryContent<T> MergeLibraries<T>(ProfileLibraryContent<T> local, ProfileLibraryContent<T> incoming) where T : notnull
    {
        var list = local.Profiles.ToList();
        foreach (var p in incoming.Profiles)
            if (list.All(x => x.Id != p.Id && !x.Name.Equals(p.Name, StringComparison.OrdinalIgnoreCase)))
                list.Add(p);
        return new(list, local.DefaultId ?? incoming.DefaultId, local.LastActiveId ?? incoming.LastActiveId);
    }
}

internal sealed class ArchiveToolExtractRestoreTarget(string directory)
    : DocumentRestoreTarget(ArchiveToolServices.ComponentId, ArchiveToolTransfer.ExtractTargetId, ArchiveToolTransfer.ExtractPath(directory))
{
    public override TargetPreview Plan(BackupComponent input, RestoreMode mode, IReadOnlyList<RestoreResolution> resolutions, PathRemapper paths)
    {
        var (revision, bytes) = ReadCurrent();
        ProfileLibraryContent<ExtractProfile> local;
        try { local = bytes is null ? new([], null, null) : ProfileStore<ExtractProfile>.DecodeLibrary(ArchiveToolServices.ExtractFamily, bytes); }
        catch (InvalidDataException error) { throw new InvalidDataException("Místní profily extrakce Singularity nelze bezpečně přečíst.", error); }

        var incoming = ArchiveToolTransfer.SanitizeForMachine(ArchiveToolTransfer.Decode(input.PayloadVersion, input.Payload)).Extract;
        var candidate = mode == RestoreMode.Replace ? incoming : MergeLibraries(local, incoming);
        byte[] encoded = ProfileStore<ExtractProfile>.EncodeLibrary(ArchiveToolServices.ExtractFamily, candidate);
        var changes = new RestoreChange[]
        {
            new(Guid.Empty, RestoreChangeKind.Changed, $"Profily extrakce: {local.Profiles.Count}", $"Profily extrakce: {candidate.Profiles.Count}")
        };
        return new(revision, encoded, changes, []);
    }

    protected override void ValidateCandidate(ReadOnlySpan<byte> candidate) =>
        ProfileStore<ExtractProfile>.DecodeLibrary(ArchiveToolServices.ExtractFamily, candidate.ToArray());

    private static ProfileLibraryContent<T> MergeLibraries<T>(ProfileLibraryContent<T> local, ProfileLibraryContent<T> incoming) where T : notnull
    {
        var list = local.Profiles.ToList();
        foreach (var p in incoming.Profiles)
            if (list.All(x => x.Id != p.Id && !x.Name.Equals(p.Name, StringComparison.OrdinalIgnoreCase)))
                list.Add(p);
        return new(list, local.DefaultId ?? incoming.DefaultId, local.LastActiveId ?? incoming.LastActiveId);
    }
}
