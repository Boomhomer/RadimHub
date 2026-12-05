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
    internal const int CatalogApplicationId = ApplicationId;
    internal const long LegacySchema = 14;
    internal const long MarkerSchema = 15;
    internal const string MarkerTable =
        "CREATE TABLE CatalogMarker(id INTEGER PRIMARY KEY CHECK(id=1),sequence INTEGER NOT NULL CHECK(sequence>=1)," +
        "operation TEXT CHECK(operation IS NULL OR length(operation)=32))";
    /// <summary>
    /// Persistent local restore state of v15 (SPB-07D.4.4.1): one row per suspension and operation. The item is a feed
    /// (FeedEvidence, PolicyActivation), a source (SourceCompletion) or a mapping revision (RevisionConfirmation,
    /// EvidenceVerification).
    /// </summary>
    internal const string SuspensionTable =
        "CREATE TABLE RestoreSuspensions(kind TEXT NOT NULL CHECK(kind IN ('SourceCompletion','FeedEvidence'," +
        "'RevisionConfirmation','EvidenceVerification','PolicyActivation')),item TEXT NOT NULL CHECK(length(item)=36)," +
        "operation TEXT NOT NULL CHECK(length(operation)=32),PRIMARY KEY(kind,item,operation)) WITHOUT ROWID";
    /// <summary>
    /// Protection of an invalidated generation, one row per reason and operation. The foreign key without cascade keeps the
    /// generation row; the guards of maintenance keep its records, shared bodies and snapshots.
    /// </summary>
    internal const string ProtectionTable =
        "CREATE TABLE GenerationProtections(generation TEXT NOT NULL REFERENCES FeedGenerations(id)," +
        "reason TEXT NOT NULL CHECK(reason IN ('Source','Mapping','RecordKeys','IndexDefinition'))," +
        "operation TEXT NOT NULL CHECK(length(operation)=32),PRIMARY KEY(generation,reason,operation)) WITHOUT ROWID";
    private const string ProtectedSnapshotTable =
        "CREATE TABLE GenerationProtectedSnapshots(generation TEXT NOT NULL,reason TEXT NOT NULL,operation TEXT NOT NULL," +
        "hash TEXT NOT NULL REFERENCES Snapshots(hash),PRIMARY KEY(generation,reason,operation,hash)," +
        "FOREIGN KEY(generation,reason,operation) REFERENCES GenerationProtections(generation,reason,operation) ON DELETE CASCADE) WITHOUT ROWID";
    private static readonly (string Name, string Sql)[] MarkerSchemaTables =
        [("CatalogMarker", MarkerTable), ("RestoreSuspensions", SuspensionTable), ("GenerationProtections", ProtectionTable),
         ("GenerationProtectedSnapshots", ProtectedSnapshotTable)];
    private static readonly JsonSerializerOptions ContentJson = new() { MaxDepth = 256 };

    /// <summary>Creates the v15 structures: the marker and the empty restore state, in the caller's transaction.</summary>
    private static void CreateMarker(Session s) =>
        s.Exec(string.Join(';', MarkerSchemaTables.Select(table => table.Sql)) +
            "; INSERT INTO CatalogMarker VALUES(1,1,NULL); PRAGMA user_version=15;");

    private static void RequireSchemaTable(Session s, string name, string definition)
    {
        if (!Equals(s.One("SELECT sql FROM sqlite_schema WHERE type='table' AND name=$p0", name), definition))
            throw new InvalidDataException("DamagedCatalog");
    }

    /// <summary>Reads and validates the marker of a v15 catalog in the current transaction.</summary>
    internal static CatalogMarker ReadMarker(Session s)
    {
        var sql = s.One("SELECT sql FROM sqlite_schema WHERE type='table' AND name='CatalogMarker'");
        if (sql is null) throw new InvalidDataException("UnknownCatalog");
        // An incomplete or altered v15 (a missing or different restore state table, an extra index or trigger) is refused.
        foreach (var (name, definition) in MarkerSchemaTables)
            RequireSchemaTable(s, name, definition);
        if (s.One("SELECT 1 FROM sqlite_schema WHERE tbl_name IN ('CatalogMarker','RestoreSuspensions','GenerationProtections','GenerationProtectedSnapshots') " +
                "AND type IN ('index','trigger') AND sql IS NOT NULL") is not null ||
            !Equals(s.One("SELECT count(*) FROM CatalogMarker"), 1L))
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
        // SQLite would turn an integer overflow into a REAL; the guarded update refuses the last value instead.
        using var command = s.Command("UPDATE CatalogMarker SET sequence=sequence+1,operation=$p0 WHERE id=1 AND sequence<$p1",
            operation?.ToString("N"), long.MaxValue);
        if (command.ExecuteNonQuery() == 1) return;
        throw new InvalidDataException(Equals(s.One("SELECT sequence FROM CatalogMarker WHERE id=1"), long.MaxValue)
            ? "CatalogMarkerExhausted" : "DamagedCatalog");
    }

    /// <summary>
    /// Migrates v14 to v15 under the writer gate: in one write transaction it verifies the source, writes and verifies a
    /// protective copy of the committed v14 state, creates the marker, verifies what the migration created and commits. Any
    /// failure or cancellation before the commit rolls the catalog back to the untouched v14 and removes the copy.
    /// Cancellation interrupts the read-only checks of the source and of the copy and is honoured between the steps; the
    /// copy itself runs to its end. Returns the path of the kept copy.
    /// </summary>
    private string? Upgrade(Session s, CatalogUpgrade upgrade, Action<CatalogOpenPhase>? phase, CancellationToken cancellation)
    {
        phase?.Invoke(CatalogOpenPhase.CheckingSource);
        using var writer = upgrade.EnterWriter() ?? throw new InvalidOperationException("CatalogWriterGate");
        s.Begin();
        CatalogCopyResult? copy = null;
        bool committing = false;
        try
        {
            long version = Inspect(s, inTransaction: true);
            if (version == MarkerSchema)
            {
                // Migrated meanwhile by another open: only verified.
                using (s.InterruptOn(cancellation))
                {
                    Check(s);
                    ForeignKeys(s);
                }
                cancellation.ThrowIfCancellationRequested();
                s.Commit();
                return null;
            }
            if (version != LegacySchema) throw new InvalidDataException("UnknownCatalog");
            // The copy reads the committed state through a second connection while this transaction holds the write
            // lock; only WAL lets that reader proceed and guarantees nobody commits in between.
            if (!Equals(s.One("PRAGMA journal_mode"), "wal")) throw new IOException("WalUnavailable");
            using (s.InterruptOn(cancellation))
            {
                // The full check of the source in this transaction; nothing can commit until this transaction ends.
                Check(s);
                ForeignKeys(s);
                cancellation.ThrowIfCancellationRequested();
                phase?.Invoke(CatalogOpenPhase.Copying);
                copy = CatalogCopy.Create(s, DatabasePath, upgrade.RecoveryDirectory, upgrade.FreeSpace, (stage, path) =>
                {
                    if (stage != CatalogCopyStage.Written) return;
                    upgrade.CopyWritten?.Invoke(path);
                    cancellation.ThrowIfCancellationRequested();
                    phase?.Invoke(CatalogOpenPhase.VerifyingCopy);
                }, cancellation);
            }
            cancellation.ThrowIfCancellationRequested();
            phase?.Invoke(CatalogOpenPhase.Migrating);
            upgrade.Step?.Invoke(CatalogUpgradeStep.Copied);
            cancellation.ThrowIfCancellationRequested();
            CreateMarker(s);
            upgrade.Step?.Invoke(CatalogUpgradeStep.Migrated);
            phase?.Invoke(CatalogOpenPhase.VerifyingMigration);
            using (s.InterruptOn(cancellation)) VerifyMigration(s);
            // The last point where cancelling leaves v14.
            cancellation.ThrowIfCancellationRequested();
            committing = true;
            s.Commit();
        }
        catch (Exception error)
        {
            s.Abort();
            // A failed COMMIT may still have reached the disk, so the copy is kept unless the commit was never attempted.
            if (copy != null && !committing) CatalogCopy.Discard(copy.Path);
            // An interrupted check proves nothing about the catalog or the copy: it is reported as cancelled.
            if (error is not OperationCanceledException && !committing && cancellation.IsCancellationRequested)
                throw new OperationCanceledException("CatalogOpenCancelled", error, cancellation);
            throw;
        }
        upgrade.Step?.Invoke(CatalogUpgradeStep.Committed);
        return copy!.Path;
    }

    /// <summary>
    /// Final check of the migration (SPB-07D.4.7 N2), in its transaction before the commit. The whole source passed
    /// quick_check and foreign_key_check in this transaction, which holds the write lock, and the protective copy of that
    /// state passed integrity_check. The migration changed only the schema table, the four new tables and the header, so
    /// the check covers exactly those: the structure of the schema table and of each new table, their foreign keys, their
    /// exact definitions without indexes or triggers, the single marker row and the schema version.
    /// </summary>
    internal static void VerifyMigration(Session s)
    {
        if (!Equals(s.One("PRAGMA quick_check(sqlite_schema)"), "ok")) throw new InvalidDataException("DamagedCatalog");
        foreach (var (name, _) in MarkerSchemaTables)
        {
            if (!Equals(s.One($"PRAGMA quick_check({name})"), "ok") || s.One($"PRAGMA foreign_key_check({name})") != null)
                throw new InvalidDataException("DamagedCatalog");
        }
        if (!Equals(s.One("PRAGMA user_version"), MarkerSchema) || ReadMarker(s) is not { Sequence: 1, Operation: null } ||
            s.One("SELECT 1 FROM RestoreSuspensions UNION ALL SELECT 1 FROM GenerationProtections UNION ALL " +
                "SELECT 1 FROM GenerationProtectedSnapshots LIMIT 1") is not null)
            throw new InvalidDataException("DamagedCatalog");
    }

    /// <summary>
    /// The content projection the restore revision hashes: the whole configuration and the local history read in one
    /// transaction. The same bytes for v14 and v15; the schema and the marker are not part of it.
    /// </summary>
    internal static CatalogConfigurationSnapshot ReadContent(Session s, CancellationToken token)
    {
        CheckBackupReadBudget(s);
        return ReadBackupConfiguration(s, token) with { History = ReadRestoreHistory(s, token), Local = ReadLocalState(s) };
    }

    /// <summary>
    /// Hash of the content projection. The local restore state (SPB-07D.4.4.1) is part of it only when it is not empty, so a
    /// v15 without suspensions and protections hashes exactly like the equivalent v14.
    /// </summary>
    internal static string ContentHash(CatalogConfigurationSnapshot snapshot) => Convert.ToHexString(SHA256.HashData(
        snapshot.Local is { IsEmpty: false } local
            ? JsonSerializer.SerializeToUtf8Bytes(new { Configuration = snapshot, snapshot.History, Local = local }, ContentJson)
            : JsonSerializer.SerializeToUtf8Bytes(new { Configuration = snapshot, snapshot.History }, ContentJson)));

    /// <summary>
    /// Recovery copy of a restore (SPB-07D.4.3): the committed state of the existing catalog file, WAL included, into the new
    /// file <paramref name="copyPath"/>. It never creates or writes the catalog; the caller verifies the copy against the
    /// original revision (<see cref="CatalogCopy.Inspect"/>).
    /// </summary>
    internal static void CreateRecoveryCopy(string databasePath, string copyPath, Func<string, long>? freeSpace = null,
        Action<CatalogCopyStage, string>? hook = null) =>
        CatalogCopy.Write(databasePath, copyPath, freeSpace ?? CatalogCopy.AvailableBytes, hook);
}
