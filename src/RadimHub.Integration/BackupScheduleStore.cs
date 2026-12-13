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
public sealed class BackupScheduleStore(HubPaths paths, Func<IDisposable>? enterWriter = null)
{
    // Managed policy lives in the same revision as its progress. Never rewrite the V1 preferences here.
    internal static ManagedPlan ManagedPolicy(BackupRegistry registry, Guid id, long revision, ManagedMode mode,
        string[] wholeAdapters, bool dependenciesConfirmed, bool enabled = false, bool allowIncomplete = false,
        (int Hours, int Count, long Bytes)? custom = null, LocalBackupIdentity? destination = null)
    {
        AutomaticEvidence.Require(dependenciesConfirmed && (mode == ManagedMode.Custom) == custom.HasValue);
        var adapters = registry.Select(wholeAdapters).OrderBy(a => a.Id, StringComparer.Ordinal).ToArray();
        var (hours, count, bytes) = mode switch
        {
            ManagedMode.Configuration => (24, 10, 1L << 30),
            ManagedMode.Complete => (336, 3, 30L << 30),
            _ => custom!.Value
        };
        var plan = new ManagedPlan(id, revision, mode, adapters.Select(a => a.Id).ToArray(), enabled,
            hours, count, bytes, allowIncomplete, destination, adapters.Select(a => a.PayloadVersion).ToArray());
        AutomaticEvidence.ValidatePlan(plan);
        return plan;
    }

    public const string FileName = "backup-schedule.json";
    private const int MaxBytes = 16 * 1024;
    private static readonly JsonSerializerOptions Json = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase, MaxDepth = 8,
        AllowDuplicateProperties = false, UnmappedMemberHandling = JsonUnmappedMemberHandling.Disallow,
        RespectRequiredConstructorParameters = true
    };
    private readonly DocumentFile _file = new(PathOf(paths));

    internal static string PathOf(HubPaths paths) => Path.Combine(paths.ShellDirectory, FileName);

    public ScheduleSnapshot Load()
    {
        CheckLocalPaths();
        var info = new FileInfo(_file.FilePath);
        if (info.Exists && info.Length > MaxBytes) throw new InvalidDataException("Konfigurace záloh je příliš velká.");
        var snapshot = _file.Read();
        if (snapshot.Bytes is null) return new(snapshot.Revision, new(), false);
        var (preferences, confirmed) = Decode(snapshot.Bytes);
        return new(snapshot.Revision, preferences, confirmed);
    }

    /// <summary>Strict reader of the local document format 1.</summary>
    internal static (SchedulePreferences Preferences, bool ExternalConfirmed) Decode(byte[] bytes)
    {
        if (bytes.Length > MaxBytes) throw new InvalidDataException("Konfigurace záloh je příliš velká.");
        try
        {
            var data = JsonSerializer.Deserialize<LocalPolicy>(bytes, Json);
            if (data is not { Version: 1, Preferences: not null } ||
                data.ExternalConfirmed && data.Preferences.ExternalDirectory is null)
                throw new InvalidDataException("Nepodporovaná konfigurace záloh.");
            return (Validate(data.Preferences), data.ExternalConfirmed);
        }
        catch (Exception error) when (error is JsonException or ArgumentException)
        {
            throw new InvalidDataException("Neplatná konfigurace záloh.", error);
        }
    }

    /// <summary>Bytes of the local document format 1, identical to a regular save.</summary>
    internal static byte[] Encode(SchedulePreferences preferences, bool confirmed)
    {
        var valid = Validate(preferences);
        if (confirmed && valid.ExternalDirectory is null) throw new ArgumentException("Chybí potvrzovaná externí cesta.");
        byte[] bytes = JsonSerializer.SerializeToUtf8Bytes(new LocalPolicy(1, valid, confirmed), Json);
        if (bytes.Length > MaxBytes) throw new InvalidDataException("Konfigurace záloh je příliš velká.");
        return bytes;
    }

    public ScheduleSnapshot SaveLocal(ScheduleSnapshot expected, SchedulePreferences preferences, bool confirmExternal = false) =>
        Save(expected, preferences, confirmExternal);

    public ScheduleSnapshot SaveRestored(ScheduleSnapshot expected, SchedulePreferences preferences) =>
        Save(expected, preferences, confirmed: false);

    private ScheduleSnapshot Save(ScheduleSnapshot expected, SchedulePreferences preferences, bool confirmed)
    {
        byte[] bytes = Encode(preferences, confirmed);
        // Shared gate first, then the document lock inside DocumentFile.Write.
        using var lease = enterWriter?.Invoke();
        CheckLocalPaths();
        return new(_file.Write(expected.Revision, bytes), Validate(preferences), confirmed);
    }

    private void CheckLocalPaths() => LocalStoragePath.Require(_file.FilePath, ".write.lock");

    internal static SchedulePreferences Validate(SchedulePreferences preferences)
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
