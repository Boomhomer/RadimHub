using System.Text.Json;
using System.Text.Json.Serialization;
using RadimHub.Backup;
using RadimHub.Core;
using RadimHub.Restore;
using RadimHub.Storage;

namespace RadimHub.Integration;

public sealed record SchedulePreferences
{
    public bool Enabled { get; init; }
    public int IntervalDays { get; init; } = 1;
    public int Retention { get; init; } = 10;
    public string? ExternalDirectory { get; init; }
    public IReadOnlyList<string>? Components { get; init; }
}

public sealed class ScheduleSnapshot
{
    internal ScheduleSnapshot(DocumentRevision revision, SchedulePreferences preferences, bool confirmed)
    { Revision = revision; Preferences = preferences; ExternalConfirmed = confirmed; }
    internal DocumentRevision Revision { get; }
    public SchedulePreferences Preferences { get; }
    public bool ExternalConfirmed { get; }

    public (BackupSchedule Schedule, IReadOnlyList<string> Selection) Resolve(BackupRegistry registry)
    {
        var selection = registry.DefaultSelection.Where(id =>
            Preferences.Components is null || Preferences.Components.Contains(id, StringComparer.OrdinalIgnoreCase)).ToArray();
        return (new() { Enabled = Preferences.Enabled && selection.Length > 0,
            Cadence = TimeSpan.FromDays(Preferences.IntervalDays), Retention = Preferences.Retention,
            ExternalDirectory = ExternalConfirmed ? Preferences.ExternalDirectory : null }, Array.AsReadOnly(selection));
    }
}

/// <summary>Local policy only. Portable callers receive preferences without the local confirmation.</summary>
public sealed class BackupScheduleStore(HubPaths paths)
{
    private const int MaxBytes = 16 * 1024;
    private static readonly JsonSerializerOptions Json = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase, MaxDepth = 8,
        AllowDuplicateProperties = false, UnmappedMemberHandling = JsonUnmappedMemberHandling.Disallow,
        RespectRequiredConstructorParameters = true
    };
    private readonly DocumentFile _file = new(Path.Combine(paths.ShellDirectory, "backup-schedule.json"));

    public ScheduleSnapshot Load()
    {
        CheckLocalPaths();
        var info = new FileInfo(_file.FilePath);
        if (info.Exists && info.Length > MaxBytes) throw new InvalidDataException("Konfigurace záloh je příliš velká.");
        var snapshot = _file.Read();
        if (snapshot.Bytes is null) return new(snapshot.Revision, new(), false);
        if (snapshot.Bytes.Length > MaxBytes) throw new InvalidDataException("Konfigurace záloh je příliš velká.");
        try
        {
            var data = JsonSerializer.Deserialize<LocalPolicy>(snapshot.Bytes, Json);
            if (data is not { Version: 1, Preferences: not null } ||
                data.ExternalConfirmed && data.Preferences.ExternalDirectory is null)
                throw new InvalidDataException("Nepodporovaná konfigurace záloh.");
            return new(snapshot.Revision, Validate(data.Preferences), data.ExternalConfirmed);
        }
        catch (Exception error) when (error is JsonException or ArgumentException)
        {
            throw new InvalidDataException("Neplatná konfigurace záloh.", error);
        }
    }

    public ScheduleSnapshot SaveLocal(ScheduleSnapshot expected, SchedulePreferences preferences, bool confirmExternal = false) =>
        Save(expected, preferences, confirmExternal);

    public ScheduleSnapshot SaveRestored(ScheduleSnapshot expected, SchedulePreferences preferences) =>
        Save(expected, preferences, confirmed: false);

    private ScheduleSnapshot Save(ScheduleSnapshot expected, SchedulePreferences preferences, bool confirmed)
    {
        CheckLocalPaths();
        var valid = Validate(preferences);
        if (confirmed && valid.ExternalDirectory is null) throw new ArgumentException("Chybí potvrzovaná externí cesta.");
        byte[] bytes = JsonSerializer.SerializeToUtf8Bytes(new LocalPolicy(1, valid, confirmed), Json);
        if (bytes.Length > MaxBytes) throw new InvalidDataException("Konfigurace záloh je příliš velká.");
        return new(_file.Write(expected.Revision, bytes), valid, confirmed);
    }

    private void CheckLocalPaths()
    {
        string volume = Path.GetPathRoot(_file.FilePath)!;
        if (volume.StartsWith(@"\\", StringComparison.Ordinal) || new DriveInfo(volume).DriveType != DriveType.Fixed)
            throw new IOException("Konfigurace záloh vyžaduje místní pevný disk.");
        for (DirectoryInfo? directory = new(Path.GetDirectoryName(_file.FilePath)!); directory is not null; directory = directory.Parent)
            RefuseRedirected(directory.FullName);
        RefuseRedirected(_file.FilePath);
        RefuseRedirected(_file.FilePath + ".write.lock");
    }

    private static void RefuseRedirected(string path)
    {
        try
        {
            if ((File.GetAttributes(path) & (FileAttributes.ReparsePoint | FileAttributes.Offline)) != 0)
                throw new IOException("Konfigurace záloh má přesměrovanou nebo offline cestu.");
        }
        catch (FileNotFoundException) { }
        catch (DirectoryNotFoundException) { }
    }

    private static SchedulePreferences Validate(SchedulePreferences preferences)
    {
        ArgumentNullException.ThrowIfNull(preferences);
        if (preferences.IntervalDays is < 1 or > 365 || preferences.Retention is < 1 or > 100)
            throw new ArgumentException("Interval nebo retence záloh jsou mimo povolený rozsah.");
        var ids = preferences.Components?.ToArray();
        if (ids is not null && (ids.Length > BackupLimits.ComponentCount || ids.Any(id => !ComponentRegistry.ValidId(id)) ||
            ids.Distinct(StringComparer.OrdinalIgnoreCase).Count() != ids.Length))
            throw new ArgumentException("Výběr zálohovaných komponent je neplatný.");
        string? path = preferences.ExternalDirectory;
        if (path is not null)
        {
            if (path.Length > 1024) throw new ArgumentException("Externí cesta je příliš dlouhá.");
            path = new WindowsAbsolutePath(path).Value;
        }
        return preferences with { ExternalDirectory = path, Components = ids is null ? null : Array.AsReadOnly(ids) };
    }

    private sealed record LocalPolicy(int Version, SchedulePreferences Preferences, bool ExternalConfirmed);
}
