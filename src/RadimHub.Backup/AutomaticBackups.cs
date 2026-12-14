using System.Text.Json;
using System.Text.Json.Serialization;
using RadimHub.Storage;

namespace RadimHub.Backup;

public sealed record BackupSchedule
{
    public bool Enabled { get; init; }
    public TimeSpan Cadence { get; init; } = TimeSpan.FromDays(1);
    public int Retention { get; init; } = 10;
    public string? ExternalDirectory { get; init; }
}

public enum ScheduledBackupStatus { Disabled, NotDue, Busy, Created }

public sealed record ScheduledBackupResult(ScheduledBackupStatus Status,
    BackupArtifact? Local = null, string? ExternalPath = null, Exception? ExternalError = null);

/// <summary>
/// One coordinator per trusted local directory. SPB-V2-CLEANUP: the V1 schedule (RunIfDueAsync, IsDue, LastSuccess, SetPinned)
/// is internal and has no production caller; the managed V2 evidence and its migration of the V1 manifest stay shared.
/// </summary>
public sealed partial class AutomaticBackups(BackupEngine engine, string localDirectory)
{
    private static readonly JsonSerializerOptions ManifestJson = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        UnmappedMemberHandling = JsonUnmappedMemberHandling.Disallow,
        RespectRequiredConstructorParameters = true,
        AllowDuplicateProperties = false
    };

    private const string UnreadableMark = "RadimHub.AutomaticBackups.UnreadableRecord";
    private readonly string _directory = Path.GetFullPath(localDirectory);

    /// <summary>
    /// The local record of the automatic backups (automatic-state.json) cannot be read: it is empty, damaged or written by a
    /// newer RadimHub. The error is an <see cref="InvalidDataException"/>. Nothing rewrites or removes the record
    /// automatically and the existing backups stay untouched; moving the record aside starts a new one (SPB-09).
    /// </summary>
    public static bool IsUnreadableRecord(Exception error) => error is InvalidDataException { Data: var data } && data[UnreadableMark] is true;

    private static InvalidDataException UnreadableRecord(Exception? cause = null)
    {
        var error = new InvalidDataException("Neplatná evidence automatických záloh.", cause);
        error.Data[UnreadableMark] = true;
        return error;
    }

    internal async Task<ScheduledBackupResult> RunIfDueAsync(BackupSchedule schedule, IReadOnlyCollection<string>? selection = null,
        CancellationToken cancellationToken = default)
    {
        if (!schedule.Enabled) return new(ScheduledBackupStatus.Disabled);
        if (schedule.Cadence <= TimeSpan.Zero || schedule.Retention < 1)
            throw new ArgumentOutOfRangeException(nameof(schedule));
        cancellationToken.ThrowIfCancellationRequested();
        using var lease = Acquire();
        if (lease is null) return new(ScheduledBackupStatus.Busy);
        var result = await RunLocalIfDueAsync(schedule, selection, cancellationToken).ConfigureAwait(false);
        if (result.Local is not { } artifact || schedule.ExternalDirectory is null) return result;
        try
        {
            return result with { ExternalPath = engine.PublishCopy(artifact, schedule.ExternalDirectory) };
        }
        catch (Exception error) when (BackupFiles.IsFileError(error) || error is InvalidDataException or ArgumentException or NotSupportedException)
        {
            return result with { ExternalError = error };
        }
    }

    private async Task<ScheduledBackupResult> RunLocalIfDueAsync(BackupSchedule schedule, IReadOnlyCollection<string>? selection,
        CancellationToken cancellationToken)
    {
        var (file, revision, state) = LoadManifest();
        var now = engine.Time.GetUtcNow();
        if (state.LastSuccessUtc is { } previous && now - previous < schedule.Cadence)
            return new(ScheduledBackupStatus.NotDue);

        using var backupLease = engine.EnterLocalBackup();
        var (bytes, document) = await engine.CaptureAsync(Guid.NewGuid(), now, BackupKind.Scheduled, selection, cancellationToken)
            .ConfigureAwait(false);
        string path = BackupPath(document.BackupId);
        var (artifact, identity) = BackupFiles.PublishNew(path, bytes, document, identify: true);
        var owned = new OwnedBackup(document.BackupId, bytes.Length, artifact.Sha256, identity!.Value, false);
        state = state with { LastSuccessUtc = engine.Time.GetUtcNow().ToUniversalTime(), Backups = [..state.Backups, owned] };
        revision = SaveManifest(file, revision, state);

        var retained = Retain(state.Backups, schedule.Retention);
        if (retained.Length != state.Backups.Length) SaveManifest(file, revision, state with { Backups = retained });

        return new(ScheduledBackupStatus.Created, artifact);
    }

    /// <summary>
    /// Read-only: whether <see cref="RunIfDueAsync"/> would capture now. Takes no lock and writes nothing, so a periodic
    /// check creates no task while nothing is due; <see cref="RunIfDueAsync"/> decides again under its lock.
    /// </summary>
    internal bool IsDue(BackupSchedule schedule)
    {
        if (!schedule.Enabled) return false;
        if (!File.Exists(Path.Combine(_directory, "automatic-state.json"))) return true;
        var (_, _, state) = LoadManifest();
        return state.LastSuccessUtc is not { } previous || engine.Time.GetUtcNow() - previous >= schedule.Cadence;
    }

    /// <summary>
    /// Read-only (RN-03.1 home overview): when the last automatic backup was created and verified, or null when none
    /// exists yet. Takes no lock and writes nothing, like <see cref="IsDue"/>; an unreadable record throws the same
    /// <see cref="InvalidDataException"/> (<see cref="IsUnreadableRecord"/>).
    /// </summary>
    internal DateTimeOffset? LastSuccess()
    {
        if (!File.Exists(Path.Combine(_directory, "automatic-state.json"))) return null;
        var (_, _, state) = LoadManifest();
        return state.LastSuccessUtc;
    }

    internal void SetPinned(Guid backupId, bool pinned)
    {
        using var lease = Acquire() ?? throw new IOException("Probíhá automatické zálohování.");
        var (file, revision, state) = LoadManifest();
        int index = Array.FindIndex(state.Backups, backup => backup.Id == backupId);
        if (index < 0) throw new KeyNotFoundException("Spravovaná záloha nebyla nalezena.");
        state.Backups[index] = state.Backups[index] with { Pinned = pinned };
        SaveManifest(file, revision, state);
    }

    private FileStream? Acquire()
    {
        if (!OperatingSystem.IsWindows()) throw new PlatformNotSupportedException("Spravované zálohy vyžadují Windows.");
        BackupFiles.PrepareLocalDirectory(_directory);
        string path = Path.Combine(_directory, "automatic.lock");
        RefuseReparsePoint(path);
        try { return new FileStream(path, FileMode.OpenOrCreate, FileAccess.ReadWrite, FileShare.None); }
        catch (IOException error) when ((error.HResult & 0xFFFF) is 32 or 33) { return null; }
    }

    private string BackupPath(Guid id) => Path.Combine(_directory, $"radimhub-auto-{id:N}.json");

    private (DocumentFile File, DocumentRevision Revision, Manifest State) LoadManifest()
    {
        var file = new DocumentFile(Path.Combine(_directory, "automatic-state.json"));
        RefuseReparsePoint(file.FilePath);
        RefuseReparsePoint(file.FilePath + ".write.lock");
        var snapshot = file.Read();
        if (snapshot.Bytes is not { } bytes) return (file, snapshot.Revision, new(1, null, []));
        return (file, snapshot.Revision, DecodeManifest(bytes));
    }

    private static Manifest DecodeManifest(byte[] bytes)
    {
        Manifest? state;
        try { state = JsonSerializer.Deserialize<Manifest>(bytes, ManifestJson); }
        catch (JsonException error) { throw UnreadableRecord(error); }
        if (state is not { Version: 1, Backups: not null } ||
            (state.LastSuccessUtc is { Offset: var offset } && offset != TimeSpan.Zero) ||
            state.Backups.Any(item => item is null || item.Id == Guid.Empty || !BackupFiles.IsDigest(item.Sha256) ||
                item.Size is < 1 or > BackupLimits.DocumentBytes) ||
            state.Backups.Select(item => item.Id).Distinct().Count() != state.Backups.Length)
            throw UnreadableRecord();
        return state;
    }

    private static DocumentRevision SaveManifest(DocumentFile file, DocumentRevision expected, Manifest state) =>
        file.Write(expected, JsonSerializer.SerializeToUtf8Bytes(state, ManifestJson));

    private OwnedBackup[] Retain(OwnedBackup[] backups, int retention)
    {
        int verified = 0;
        var removed = new HashSet<Guid>();
        foreach (var backup in backups.Reverse())
        {
            if (backup.Pinned) continue;
            string path = BackupPath(backup.Id);
            bool delete = verified >= retention;
            try
            {
                if (!LocalBackupFile.CheckAndMaybeDelete(path, backup.Identity, backup.Size, backup.Sha256, delete)) continue;
                if (delete) removed.Add(backup.Id);
                else verified++;
            }
            catch (Exception error) when (BackupFiles.IsFileError(error)) { }
        }
        return backups.Where(backup => !removed.Contains(backup.Id)).ToArray();
    }

    private static void RefuseReparsePoint(string path)
    {
        try
        {
            if (File.GetAttributes(path).HasFlag(FileAttributes.ReparsePoint))
                throw new IOException("Přesměrovaný soubor správy záloh.");
        }
        catch (FileNotFoundException) { }
    }

    private sealed record Manifest(int Version, DateTimeOffset? LastSuccessUtc, OwnedBackup[] Backups);
    private sealed record OwnedBackup(Guid Id, int Size, string Sha256, LocalBackupIdentity Identity, bool Pinned);
}
