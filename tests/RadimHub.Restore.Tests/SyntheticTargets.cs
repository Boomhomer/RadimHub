using System.Text.Json;
using Microsoft.Data.Sqlite;
using RadimHub.Backup;
using RadimHub.Restore;
using RadimHub.Storage;

internal sealed record Payload(RestoreItem[] Items);

internal abstract class SyntheticTarget(string component, string id, string path) : IRestoreTarget
{
    protected static readonly JsonSerializerOptions PayloadJson = new() { PropertyNamingPolicy = JsonNamingPolicy.CamelCase };
    public string ComponentId => component;
    public string TargetId => id;
    public string FilePath { get; } = Path.GetFullPath(path);
    public string StorageIdentity => Integrity.Hash(System.Text.Encoding.UTF8.GetBytes(FilePath.ToUpperInvariant()));

    public int Reads { get; private set; }
    public Func<IDisposable?>? CoordinateRecovery { get; set; }
    public IDisposable? AcquireRecoveryCoordination(RestoreRevision original, RestoreRevision expected) => CoordinateRecovery?.Invoke();
    public virtual bool IsTransientRecoveryError(Exception error) => false;
    protected abstract (RestoreRevision Revision, RestoreItem[] Items) Snapshot();

    public TargetPreview Plan(BackupComponent input, RestoreMode mode, IReadOnlyList<RestoreResolution> resolutions, PathRemapper paths)
    {
        Reads++;
        var (revision, current) = Snapshot();
        var incoming = input.Payload.Deserialize<Payload>(PayloadJson)?.Items ?? throw new InvalidDataException("Missing items.");
        var graph = RestoreGraph.Plan(TargetId, current, incoming, mode, resolutions, paths);
        return new(revision, Encode(graph.Candidate), graph.Changes, graph.Conflicts);
    }

    public RestoreItem[] ReadItems() => Snapshot().Items;
    public RestoreRevision ReadRevision() => Snapshot().Revision;
    internal (RestoreRevision Revision, RestoreItem[] Items) ReadSnapshot() => Snapshot();
    public abstract RestoreRevision ExpectedRevision(ReadOnlyMemory<byte> candidate, Guid operationId);
    public abstract long Preflight(ReadOnlyMemory<byte> candidate);
    public abstract void CreateRecoveryCopy(string path);
    public abstract void VerifyRecoveryCopy(string path, RestoreRevision original);
    public abstract void Apply(ReadOnlyMemory<byte> candidate, RestoreRevision original, Guid operationId);
    public abstract void RestoreOriginal(VerifiedRecoveryCopy? copy, RestoreRevision expected, RestoreRevision original);

    protected static byte[] Encode(IReadOnlyList<RestoreItem> items) => JsonSerializer.SerializeToUtf8Bytes(items, PayloadJson);
    protected static RestoreItem[] Decode(byte[]? bytes) => bytes is null ? [] :
        JsonSerializer.Deserialize<RestoreItem[]>(bytes, PayloadJson) ?? throw new InvalidDataException("Missing target document.");

    protected void ProbePath(long required)
    {
        long available = new DriveInfo(Path.GetPathRoot(FilePath)!).AvailableFreeSpace;
        if (available < required) throw new IOException("Target volume is full.");
        string probe = Path.Combine(Path.GetDirectoryName(FilePath)!, $".probe-{Guid.NewGuid():N}");
        using var output = new FileStream(probe, FileMode.CreateNew, FileAccess.ReadWrite, FileShare.None, 4096, FileOptions.DeleteOnClose);
    }
}

internal sealed class FileTarget(string component, string id, string path) : SyntheticTarget(component, id, path), IRestoreCapacity
{
    private readonly DocumentFile _file = new(path);
    /// <summary>Data-volume demands reported through <see cref="IRestoreCapacity"/>; none by default.</summary>
    public IReadOnlyList<CapacityDemand>? Demands { get; set; }

    public IReadOnlyList<CapacityDemand> DataDemands(ReadOnlyMemory<byte> candidate) => Demands ?? [];
    public Action<string>? CopyOverride { get; set; }
    public Action? ApplyFailure { get; set; }
    public long? RequiredSpace { get; set; }

    protected override (RestoreRevision, RestoreItem[]) Snapshot()
    {
        var snapshot = _file.Read();
        return (Revision(snapshot.Bytes), Decode(snapshot.Bytes));
    }

    public void Seed(params RestoreItem[] items) => _file.Write(_file.Read().Revision, Encode(items));

    public override RestoreRevision ExpectedRevision(ReadOnlyMemory<byte> candidate, Guid operationId) =>
        new(true, Integrity.Hash(candidate.Span));

    public override long Preflight(ReadOnlyMemory<byte> candidate)
    {
        ProbePath(candidate.Length);
        var snapshot = _file.Read();
        if (snapshot.Bytes is not null)
            using (new FileStream(FilePath, FileMode.Open, FileAccess.ReadWrite, FileShare.Read)) { }
        return RequiredSpace ?? (snapshot.Bytes?.LongLength ?? 0L) + candidate.Length;
    }

    public override void CreateRecoveryCopy(string path)
    {
        if (CopyOverride is not null) { CopyOverride(path); return; }
        using var input = File.OpenRead(FilePath);
        using var output = new FileStream(path, FileMode.CreateNew, FileAccess.Write, FileShare.None);
        input.CopyTo(output);
    }

    public override void VerifyRecoveryCopy(string path, RestoreRevision original) =>
        Require(Revision(File.ReadAllBytes(path)), original);

    public override void Apply(ReadOnlyMemory<byte> candidate, RestoreRevision original, Guid operationId)
    {
        ApplyFailure?.Invoke();
        var snapshot = _file.Read();
        Require(Revision(snapshot.Bytes), original);
        _file.Write(snapshot.Revision, candidate.Span);
    }

    public override void RestoreOriginal(VerifiedRecoveryCopy? copy, RestoreRevision expected, RestoreRevision original)
    {
        var snapshot = _file.Read();
        Require(Revision(snapshot.Bytes), expected);
        if (copy is null) File.Delete(FilePath); // All synthetic writers hold the same gate.
        else _file.Write(snapshot.Revision, copy.ReadAllBytes());
    }

    private static RestoreRevision Revision(byte[]? bytes) => bytes is null ? RestoreRevision.Missing : new(true, Integrity.Hash(bytes));
    private static void Require(RestoreRevision actual, RestoreRevision expected)
    {
        if (actual != expected) throw new IOException("Synthetic file revision changed.");
    }
}

internal sealed class SqliteTarget(string component, string id, string path) : SyntheticTarget(component, id, path)
{
    public bool UseWal { get; init; } = true;
    public Action? BeforeCommit { get; set; }
    public Action? AfterCommit { get; set; }
    public Action? BeforeRead { get; set; }

    public override bool IsTransientRecoveryError(Exception error) =>
        error is SqliteException { SqliteExtendedErrorCode: 1546 };

    public void Seed(params RestoreItem[] items)
    {
        using var db = Open(FilePath, SqliteOpenMode.ReadWriteCreate);
        using var command = db.CreateCommand();
        command.CommandText = (UseWal ? "PRAGMA journal_mode=WAL; " : "") +
            "CREATE TABLE state(id INTEGER PRIMARY KEY CHECK(id=1), payload BLOB NOT NULL, operation TEXT NOT NULL); INSERT INTO state VALUES(1, $value, 'original');";
        command.Parameters.AddWithValue("$value", Encode(items));
        command.ExecuteNonQuery();
    }

    protected override (RestoreRevision, RestoreItem[]) Snapshot()
    {
        BeforeRead?.Invoke();
        using var db = Open(FilePath, SqliteOpenMode.ReadOnly);
        var (bytes, operation) = Read(db);
        return (Revision(bytes, operation), Decode(bytes));
    }

    public override RestoreRevision ExpectedRevision(ReadOnlyMemory<byte> candidate, Guid operationId) =>
        Revision(candidate.Span, operationId.ToString("N"));

    public override long Preflight(ReadOnlyMemory<byte> candidate)
    {
        long bytes = new FileInfo(FilePath).Length + (File.Exists(FilePath + "-wal") ? new FileInfo(FilePath + "-wal").Length : 0L);
        ProbePath(checked(2 * bytes + candidate.Length));
        using var db = Open(FilePath, SqliteOpenMode.ReadWrite);
        using var transaction = db.BeginTransaction(deferred: false);
        transaction.Rollback();
        return checked(2 * bytes + candidate.Length);
    }

    public override void CreateRecoveryCopy(string path)
    {
        using (new FileStream(path, FileMode.CreateNew, FileAccess.Write, FileShare.None)) { }
        using var from = Open(FilePath, SqliteOpenMode.ReadOnly);
        using var to = Open(path, SqliteOpenMode.ReadWrite);
        from.BackupDatabase(to);
    }

    public override void VerifyRecoveryCopy(string path, RestoreRevision original)
    {
        using var db = Open(path, SqliteOpenMode.ReadOnly);
        using var check = db.CreateCommand();
        check.CommandText = "PRAGMA integrity_check";
        if (!Equals(check.ExecuteScalar(), "ok")) throw new InvalidDataException("SQLite recovery copy failed integrity_check.");
        var (bytes, operation) = Read(db);
        Require(Revision(bytes, operation), original);
    }

    public override void Apply(ReadOnlyMemory<byte> candidate, RestoreRevision original, Guid operationId)
    {
        using var db = Open(FilePath, SqliteOpenMode.ReadWrite);
        using var transaction = db.BeginTransaction(deferred: false);
        var (bytes, operation) = Read(db, transaction);
        Require(Revision(bytes, operation), original);
        using var command = db.CreateCommand();
        command.Transaction = transaction;
        command.CommandText = "UPDATE state SET payload=$value, operation=$operation WHERE id=1";
        command.Parameters.AddWithValue("$value", candidate.ToArray());
        command.Parameters.AddWithValue("$operation", operationId.ToString("N"));
        if (command.ExecuteNonQuery() != 1) throw new IOException("Missing synthetic SQLite state.");
        BeforeCommit?.Invoke();
        transaction.Commit();
        AfterCommit?.Invoke();
    }

    public override void RestoreOriginal(VerifiedRecoveryCopy? copy, RestoreRevision expected, RestoreRevision original)
    {
        if (copy is null) throw new IOException("SQLite snapshot is missing.");
        Require(ReadRevision(), expected);
        using var from = Open(new Uri(copy.Path).AbsoluteUri + "?immutable=1", SqliteOpenMode.ReadOnly);
        using var to = Open(FilePath, SqliteOpenMode.ReadWrite);
        from.BackupDatabase(to);
    }

    private static RestoreRevision Revision(ReadOnlySpan<byte> bytes, string operation) =>
        new(true, operation + ":" + Integrity.Hash(bytes));

    private static (byte[], string) Read(SqliteConnection db, SqliteTransaction? transaction = null)
    {
        using var command = db.CreateCommand();
        command.Transaction = transaction;
        command.CommandText = "SELECT payload, operation FROM state WHERE id=1";
        using var reader = command.ExecuteReader();
        if (!reader.Read()) throw new IOException("Missing SQLite state.");
        return (reader.GetFieldValue<byte[]>(0), reader.GetString(1));
    }

    private static SqliteConnection Open(string path, SqliteOpenMode mode)
    {
        var db = new SqliteConnection(new SqliteConnectionStringBuilder { DataSource = path, Mode = mode, Pooling = false }.ToString());
        try { db.Open(); return db; }
        catch { db.Dispose(); throw; }
    }

    private static void Require(RestoreRevision actual, RestoreRevision expected)
    {
        if (actual != expected) throw new IOException("Synthetic SQLite revision changed.");
    }
}
