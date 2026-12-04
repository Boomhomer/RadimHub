using System.Security.Cryptography;
using System.Text.Json;
using Microsoft.Data.Sqlite;

namespace RadimHub.XmlFeeds;

/// <summary>
/// Transactional marker of catalog schema v15 (SPB-07D.4.2). <see cref="Sequence"/> grows by one with every committed
/// transaction that changes rows other than generation pins; <see cref="Operation"/> is the operation of the last such
/// transaction when it was an identified operation (a restore application), otherwise null.
/// </summary>
internal sealed record CatalogMarker(long Sequence, Guid? Operation);

internal enum CatalogUpgradeStep { Copied, Migrated, Committed }

/// <summary>
/// Opt-in migration of a v14 catalog to v15. <see cref="EnterWriter"/> enters the global writer gate; the migration
/// takes it after the module coordination locks the caller holds and before its SQLite write transaction.
/// <see cref="RecoveryDirectory"/> receives the verified protective copy.
/// </summary>
internal sealed class CatalogUpgrade(Func<IDisposable> enterWriter, string recoveryDirectory)
{
    internal Func<IDisposable> EnterWriter { get; } = enterWriter ?? throw new ArgumentNullException(nameof(enterWriter));
    internal string RecoveryDirectory { get; } = Path.IsPathFullyQualified(recoveryDirectory)
        ? Path.GetFullPath(recoveryDirectory) : throw new ArgumentException("Absolute recovery directory required");
    /// <summary>Free bytes of the volume of a directory; replaceable in tests.</summary>
    internal Func<string, long> FreeSpace { get; init; } = CatalogCopy.AvailableBytes;
    /// <summary>Test hook called at each step of the migration while the gate and the transaction are held.</summary>
    internal Action<CatalogUpgradeStep>? Step { get; init; }
    /// <summary>Test hook called with the path of the written copy before its verification.</summary>
    internal Action<string>? CopyWritten { get; init; }
}

public sealed partial class FeedCatalog
{
    internal const long LegacySchema = 14;
    internal const long MarkerSchema = 15;
    internal const string MarkerTable =
        "CREATE TABLE CatalogMarker(id INTEGER PRIMARY KEY CHECK(id=1),sequence INTEGER NOT NULL CHECK(sequence>=1)," +
        "operation TEXT CHECK(operation IS NULL OR length(operation)=32))";
    private static readonly JsonSerializerOptions ContentJson = new() { MaxDepth = 256 };

    private static void CreateMarker(Session s) =>
        s.Exec(MarkerTable + "; INSERT INTO CatalogMarker VALUES(1,1,NULL); PRAGMA user_version=15;");

    /// <summary>Reads and validates the marker of a v15 catalog in the current transaction.</summary>
    internal static CatalogMarker ReadMarker(Session s)
    {
        var sql = s.One("SELECT sql FROM sqlite_schema WHERE type='table' AND name='CatalogMarker'");
        if (sql is null) throw new InvalidDataException("UnknownCatalog");
        if (!Equals(sql, MarkerTable) || !Equals(s.One("SELECT count(*) FROM CatalogMarker"), 1L))
            throw new InvalidDataException("DamagedCatalog");
        using var command = s.Command("SELECT sequence,operation FROM CatalogMarker WHERE id=1");
        using var row = command.ExecuteReader();
        if (!row.Read() || row.GetFieldType(0) != typeof(long)) throw new InvalidDataException("DamagedCatalog");
        Guid? operation = null;
        if (!row.IsDBNull(1))
        {
            if (!Guid.TryParseExact(row.GetString(1), "N", out var parsed) || parsed == Guid.Empty)
                throw new InvalidDataException("DamagedCatalog");
            operation = parsed;
        }
        return new(row.GetInt64(0), operation);
    }

    /// <summary>Called only by <see cref="Session.Commit"/>, in the transaction of the data it marks.</summary>
    internal static void AdvanceMarker(Session s, Guid? operation)
    {
        using var command = s.Command("UPDATE CatalogMarker SET sequence=sequence+1,operation=$p0 WHERE id=1",
            operation?.ToString("N"));
        if (command.ExecuteNonQuery() != 1) throw new InvalidDataException("DamagedCatalog");
    }

    /// <summary>
    /// Migrates v14 to v15 under the writer gate: in one write transaction it verifies the source, writes and verifies a
    /// protective copy of the committed v14 state, creates the marker and commits. Any failure before the commit rolls
    /// the catalog back to the untouched v14 and removes the copy. Returns the path of the kept copy.
    /// </summary>
    private string? Upgrade(Session s, CatalogUpgrade upgrade)
    {
        using var writer = upgrade.EnterWriter() ?? throw new InvalidOperationException("CatalogWriterGate");
        s.Begin();
        CatalogCopyResult? copy = null;
        bool committing = false;
        try
        {
            long version = Inspect(s, inTransaction: true);
            if (version == MarkerSchema)
            {
                Check(s);
                ForeignKeys(s);
                s.Commit();
                return null;
            }
            if (version != LegacySchema) throw new InvalidDataException("UnknownCatalog");
            // The copy reads the committed state through a second connection while this transaction holds the write
            // lock; only WAL lets that reader proceed and guarantees nobody commits in between.
            if (!Equals(s.One("PRAGMA journal_mode"), "wal")) throw new IOException("WalUnavailable");
            Check(s);
            ForeignKeys(s);
            copy = CatalogCopy.Create(s, DatabasePath, upgrade.RecoveryDirectory, LegacySchema, upgrade.FreeSpace,
                upgrade.CopyWritten);
            upgrade.Step?.Invoke(CatalogUpgradeStep.Copied);
            CreateMarker(s);
            upgrade.Step?.Invoke(CatalogUpgradeStep.Migrated);
            Check(s);
            ForeignKeys(s);
            if (ReadMarker(s) is not { Sequence: 1, Operation: null }) throw new InvalidDataException("DamagedCatalog");
            committing = true;
            s.Commit();
        }
        catch
        {
            s.Abort();
            // A failed COMMIT may still have reached the disk, so the copy is kept unless the commit was never attempted.
            if (copy != null && !committing) CatalogCopy.Discard(copy.Path);
            throw;
        }
        upgrade.Step?.Invoke(CatalogUpgradeStep.Committed);
        return copy!.Path;
    }

    /// <summary>
    /// The content projection the restore revision hashes: the whole configuration and the local history read in one
    /// transaction. The same bytes for v14 and v15; the schema and the marker are not part of it.
    /// </summary>
    internal static CatalogConfigurationSnapshot ReadContent(Session s, CancellationToken token)
    {
        CheckBackupReadBudget(s);
        return ReadBackupConfiguration(s, token) with { History = ReadRestoreHistory(s, token) };
    }

    internal static string ContentHash(CatalogConfigurationSnapshot snapshot) => Convert.ToHexString(SHA256.HashData(
        JsonSerializer.SerializeToUtf8Bytes(new { Configuration = snapshot, snapshot.History }, ContentJson)));
}

internal sealed record CatalogCopyResult(string Path, long Pages, long Schema, string ContentHash);

/// <summary>
/// Protective copy of a catalog (SPB-07D.4.2, reused by the recovery copy of D4.3). The copy is a self-contained
/// rollback-journal database of the committed state seen by the given write transaction. It is written to a new file and
/// verified (integrity, foreign keys, identity, page count, content projection) before it is reported.
/// </summary>
internal static class CatalogCopy
{
    internal static long AvailableBytes(string directory) =>
        new DriveInfo(System.IO.Path.GetPathRoot(directory)!).AvailableFreeSpace;

    /// <summary>Bytes the copy needs: the database and a reserve for the journal and the file system.</summary>
    internal static long Required(long databaseBytes) => databaseBytes + Math.Max(databaseBytes / 10, 16L << 20);

    internal static CatalogCopyResult Create(Session source, string sourcePath, string directory, long schema,
        Func<string, long> freeSpace, Action<string>? written = null)
    {
        if (source.Tx is null) throw new InvalidOperationException("CatalogTransactionMissing");
        if (!Equals(source.One("PRAGMA user_version"), schema)) throw new InvalidDataException("UnknownCatalog");
        long pages = (long)source.One("PRAGMA page_count")!;
        long bytes = pages * (long)source.One("PRAGMA page_size")!;
        string hash = FeedCatalog.ContentHash(FeedCatalog.ReadContent(source, CancellationToken.None));
        Paths.CheckLinks(directory);
        if (Paths.Network(directory)) throw new IOException("LocalFixedVolumeRequired");
        Directory.CreateDirectory(directory);
        if (freeSpace(directory) < Required(bytes)) throw new IOException("CatalogCopyCapacity");
        string path = System.IO.Path.Combine(directory,
            $"feed.v{schema}.{DateTime.UtcNow:yyyyMMddTHHmmssfffZ}.{Guid.NewGuid():N}.db");
        Paths.CheckLinks(path);
        using (new FileStream(path, FileMode.CreateNew, FileAccess.Write, FileShare.None)) { }
        try
        {
            using (var reader = Open(sourcePath, SqliteOpenMode.ReadOnly))
            using (var target = Open(path, SqliteOpenMode.ReadWrite))
            {
                Exec(target, "PRAGMA synchronous=FULL");
                reader.BackupDatabase(target);
                // The source header carries WAL mode; the copy must not depend on a -wal file.
                if (!Equals(Scalar(target, "PRAGMA journal_mode=DELETE"), "delete")) throw new IOException("CatalogCopyJournal");
            }
            written?.Invoke(path);
            Verify(path, schema, pages, hash);
            return new(path, pages, schema, hash);
        }
        catch
        {
            Discard(path);
            throw;
        }
    }

    /// <summary>Verifies a copy read-only; throws <see cref="InvalidDataException"/> CatalogCopyInvalid on any mismatch.</summary>
    internal static void Verify(string path, long schema, long pages, string hash)
    {
        bool valid;
        try
        {
            using var copy = new Session(new SqliteConnectionStringBuilder
            {
                DataSource = path, Mode = SqliteOpenMode.ReadOnly, ForeignKeys = true, Pooling = false
            }.ToString());
            copy.Begin(write: false);
            valid = Equals(copy.One("PRAGMA application_id"), 0x52484642L) && Equals(copy.One("PRAGMA user_version"), schema) &&
                Equals(copy.One("PRAGMA journal_mode"), "delete") && Equals(copy.One("PRAGMA page_count"), pages) &&
                copy.Strings("PRAGMA integrity_check") is ["ok"] && copy.One("PRAGMA foreign_key_check") is null &&
                FeedCatalog.ContentHash(FeedCatalog.ReadContent(copy, CancellationToken.None)) == hash;
            copy.Commit();
        }
        catch (Exception error) when (error is SqliteException or InvalidDataException or JsonException)
        {
            throw new InvalidDataException("CatalogCopyInvalid", error);
        }
        if (!valid) throw new InvalidDataException("CatalogCopyInvalid");
    }

    internal static void Discard(string path)
    {
        foreach (var file in new[] { path, path + "-journal" })
        {
            try { File.Delete(file); }
            catch (Exception error) when (error is IOException or UnauthorizedAccessException) { }
        }
    }

    private static SqliteConnection Open(string path, SqliteOpenMode mode)
    {
        var connection = new SqliteConnection(new SqliteConnectionStringBuilder
        {
            DataSource = path, Mode = mode, Pooling = false
        }.ToString());
        connection.Open();
        return connection;
    }

    private static object? Scalar(SqliteConnection connection, string sql)
    {
        using var command = connection.CreateCommand();
        command.CommandText = sql;
        return command.ExecuteScalar();
    }

    private static void Exec(SqliteConnection connection, string sql) => Scalar(connection, sql);
}
