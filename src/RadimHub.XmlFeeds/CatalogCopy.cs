using System.Security.Cryptography;
using System.Text.Json;
using Microsoft.Data.Sqlite;

namespace RadimHub.XmlFeeds;

/// <summary>Logical identity of a catalog state: the parts of the restore revision and the page count.</summary>
internal sealed record CatalogCopyIdentity(long Schema, CatalogMarker? Marker, string Content, long Pages);

/// <summary>A verified copy: its identity and the SHA-256 and size of the whole file.</summary>
internal sealed record CatalogCopyResult(string Path, CatalogCopyIdentity Identity, long Bytes, string Sha256);

/// <summary>State of a live catalog for a capacity preflight, read without writing.</summary>
internal sealed record CatalogState(long Schema, CatalogMarker? Marker, long DatabaseBytes, long ConfigurationBytes);

internal enum CatalogCopyStage { Claimed, Copied, Written }

/// <summary>Migration copies in a recovery directory (SPB-07D.4.3). Classification never removes anything.</summary>
internal enum CatalogCopyState { Ready, Incomplete, Damaged, Unclassified }

internal sealed record CatalogCopyEntry(string Name, CatalogCopyState State);

/// <summary>Sidecar of a ready migration copy, written after the copy was verified and flushed.</summary>
internal sealed record CatalogCopyManifest(int Format, string Purpose, string File, long Bytes, string Sha256, long Schema,
    long? Sequence, Guid? Operation, string Content, long Pages, DateTimeOffset Created);

/// <summary>
/// Protective copy of a catalog, shared by the v14 to v15 migration (SPB-07D.4.2) and the recovery copy of a restore
/// (SPB-07D.4.3). <see cref="Write"/> copies the committed state, including the WAL, with SQLite <c>BackupDatabase</c> into a
/// new self-contained rollback-journal file and flushes it. <see cref="Inspect"/> verifies a copy read-only and returns its
/// identity, its size and the SHA-256 of the whole file; the hash is taken before and after the verification, so a copy
/// changed during it is refused. A copy contains local, non-portable data (permissions, confirmations, history) and belongs
/// to a private local recovery store, never to a portable backup.
/// </summary>
internal static class CatalogCopy
{
    private const int ManifestFormat = 1;
    private const string ManifestSuffix = ".manifest.json";
    private static readonly JsonSerializerOptions ManifestJson = new() { WriteIndented = true };

    internal static long AvailableBytes(string directory) =>
        new DriveInfo(Path.GetPathRoot(directory)!).AvailableFreeSpace;

    /// <summary>Bytes the copy needs: the database and a reserve for the journal and the file system. Overflow throws.</summary>
    internal static long Required(long databaseBytes) => checked(databaseBytes + Math.Max(databaseBytes / 10, 16L << 20));

    /// <summary>Identity of the state the given transaction sees.</summary>
    internal static CatalogCopyIdentity Identify(Session s)
    {
        if (s.Tx is null) throw new InvalidOperationException("CatalogTransactionMissing");
        long schema = (long)s.One("PRAGMA user_version")!;
        if (schema is not (FeedCatalog.LegacySchema or FeedCatalog.MarkerSchema)) throw new InvalidDataException("UnknownCatalog");
        var marker = schema == FeedCatalog.MarkerSchema ? FeedCatalog.ReadMarker(s) : null;
        string content = FeedCatalog.ContentHash(FeedCatalog.ReadContent(s, CancellationToken.None));
        return new(schema, marker, content, (long)s.One("PRAGMA page_count")!);
    }

    /// <summary>
    /// Migration copy: the state of <paramref name="source"/>, which holds the write lock, into a new file of
    /// <paramref name="directory"/>. The copy must have the identity of the source; then the manifest marks it ready.
    /// </summary>
    internal static CatalogCopyResult Create(Session source, string sourcePath, string directory, Func<string, long> freeSpace,
        Action<CatalogCopyStage, string>? hook = null, CancellationToken cancellation = default)
    {
        var identity = Identify(source);
        Paths.CheckLinks(directory);
        if (Paths.Network(directory)) throw new IOException("LocalFixedVolumeRequired");
        Directory.CreateDirectory(directory);
        string path = Path.Combine(directory, $"feed.v{identity.Schema}.{DateTime.UtcNow:yyyyMMddTHHmmssfffZ}.{Guid.NewGuid():N}.db");
        Write(sourcePath, path, freeSpace, hook);
        try
        {
            var result = InspectStandalone(path, wal: false, cancellation: cancellation);
            if (result.Identity != identity) throw new InvalidDataException("CatalogCopyInvalid");
            WriteManifest(result, "migration", null);
            return result;
        }
        catch
        {
            Discard(path);
            throw;
        }
    }

    /// <summary>
    /// Copies the committed state of the existing catalog <paramref name="sourcePath"/> into the new file
    /// <paramref name="path"/>, whose directory must exist. A live catalog is read through its WAL by a read-only connection;
    /// a cold one immutably while a shared handle excludes writers. The copy is flushed before it is reported. On any failure
    /// the copy is removed.
    /// </summary>
    internal static void Write(string sourcePath, string path, Func<string, long> freeSpace, Action<CatalogCopyStage, string>? hook = null)
    {
        string directory = Path.GetDirectoryName(Path.GetFullPath(path)) ?? throw new IOException("CatalogCopyDirectory");
        if (!Directory.Exists(directory)) throw new DirectoryNotFoundException("CatalogCopyDirectory");
        Paths.CheckLinks(path);
        if (Paths.Network(directory)) throw new IOException("LocalFixedVolumeRequired");
        using var source = OpenSource(sourcePath);
        long bytes = checked((long)Scalar(source.Connection, "PRAGMA page_count")! * (long)Scalar(source.Connection, "PRAGMA page_size")!);
        long required;
        try { required = Required(bytes); }
        catch (OverflowException) { throw new IOException("CatalogCopyCapacity"); }
        if (freeSpace(directory) < required) throw new IOException("CatalogCopyCapacity");
        using (new FileStream(path, FileMode.CreateNew, FileAccess.Write, FileShare.None)) { }
        try
        {
            hook?.Invoke(CatalogCopyStage.Claimed, path);
            using (var target = Open(path, SqliteOpenMode.ReadWrite, immutable: false))
            {
                Scalar(target, "PRAGMA synchronous=FULL");
                source.Connection.BackupDatabase(target);
                hook?.Invoke(CatalogCopyStage.Copied, path);
                // The source header carries WAL mode; the copy must not depend on a -wal file.
                if (!Equals(Scalar(target, "PRAGMA journal_mode=DELETE"), "delete")) throw new IOException("CatalogCopyJournal");
            }
            source.CheckCold();
            using (var file = new FileStream(path, FileMode.Open, FileAccess.ReadWrite, FileShare.Read)) file.Flush(flushToDisk: true);
            hook?.Invoke(CatalogCopyStage.Written, path);
        }
        catch
        {
            Discard(path);
            throw;
        }
    }

    /// <summary>
    /// Verifies a copy read-only: no sidecar, the catalog identity, rollback journal, full integrity check, foreign keys, the
    /// marker of v15 and the content projection; the SHA-256 and size of the file are taken before and after.
    /// Throws <see cref="InvalidDataException"/> CatalogCopyInvalid on any mismatch.
    /// </summary>
    internal static CatalogCopyResult Inspect(string path) => InspectStandalone(path, wal: false);

    /// <summary>Verifies a detached catalog ready for publication, including its persistent WAL-mode header.</summary>
    internal static CatalogCopyResult InspectPublication(string path) => InspectStandalone(path, wal: true);

    internal static CatalogCopyResult InspectForDetachment(string path) =>
        InspectStandalone(path, wal: true, requireNoOperationalData: true);

    // Cancellation interrupts the read-only checks; the caller reports the resulting failure as cancelled.
    private static CatalogCopyResult InspectStandalone(string path, bool wal, bool requireNoOperationalData = false,
        CancellationToken cancellation = default)
    {
        try
        {
            if (new[] { "-journal", "-wal", "-shm" }.Any(suffix => File.Exists(path + suffix))) throw new InvalidDataException("CatalogCopySidecar");
            var (bytes, sha) = Fingerprint(path, wal);
            CatalogCopyIdentity identity;
            using (var copy = new Session(new SqliteConnectionStringBuilder
            {
                DataSource = new Uri(path).AbsoluteUri + "?immutable=1", Mode = SqliteOpenMode.ReadOnly, ForeignKeys = true, Pooling = false
            }.ToString()))
            using (copy.InterruptOn(cancellation))
            {
                copy.Begin(write: false);
                if (!Equals(copy.One("PRAGMA application_id"), (long)FeedCatalog.CatalogApplicationId) ||
                    !Equals(copy.One("PRAGMA journal_mode"), "delete") || copy.Strings("PRAGMA integrity_check") is not ["ok"] ||
                    copy.One("PRAGMA foreign_key_check") is not null)
                    throw new InvalidDataException("CatalogCopyInvalid");
                identity = Identify(copy);
                if (requireNoOperationalData) RequireFreshPublication(copy);
                copy.Commit();
            }
            if (Fingerprint(path, wal) != (bytes, sha)) throw new InvalidDataException("CatalogCopyChanged");
            return new(path, identity, bytes, sha);
        }
        catch (Exception error) when (error is SqliteException or InvalidDataException or JsonException or IOException or ArgumentException)
        {
            throw new InvalidDataException("CatalogCopyInvalid", error);
        }
    }

    private static void RequireFreshPublication(Session session)
    {
        var configuration = new HashSet<string>(StringComparer.Ordinal)
        {
            "CatalogMarker", "Feeds", "FeedGroups", "FeedGroupMembers", "FeedSources", "SemanticCategories",
            "SemanticSchemaGroups", "SemanticSchemaFields", "SemanticSchemaOptions", "MappingProfiles",
            "MappingRevisions", "MappingRecordKeys", "UpdatePolicies", "RestoreSuspensions"
        };
        var tables = session.Strings("""
            SELECT name FROM pragma_table_list WHERE schema='main' AND name NOT GLOB 'sqlite_*'
              AND (type IN ('table','virtual') OR (type='shadow' AND name NOT GLOB 'ValueFTS_*' AND name NOT GLOB 'ValueTrigram_*'))
            """);
        // The FTS virtual tables are checked directly. Their empty shadow tables contain engine metadata.
        foreach (string table in tables)
        {
            // Only confirmed configuration and suspensions can be populated by a first publication.
            if (!configuration.Contains(table) &&
                session.One("SELECT 1 FROM main.\"" + table.Replace("\"", "\"\"") + "\" LIMIT 1") is not null)
                throw new InvalidDataException("CatalogDetachmentOperationalData");
        }
        if (session.One("SELECT 1 FROM Feeds WHERE revision<>1 OR success IS NOT NULL OR snapshot IS NOT NULL " +
            "OR attempt IS NOT NULL OR outcome IS NOT NULL LIMIT 1") is not null)
            throw new InvalidDataException("CatalogDetachmentOperationalData");
    }

    /// <summary>Verifies a ready migration copy against its manifest: file name, size and SHA-256, then <see cref="Inspect"/>.</summary>
    internal static CatalogCopyResult VerifyManifest(string path)
    {
        var manifest = ReadManifest(path) ?? throw new InvalidDataException("CatalogCopyManifest");
        var (bytes, sha) = Fingerprint(path);
        if (manifest.File != Path.GetFileName(path) || manifest.Bytes != bytes || manifest.Sha256 != sha)
            throw new InvalidDataException("CatalogCopyChanged");
        var result = Inspect(path);
        if (result.Sha256 != manifest.Sha256 || result.Identity.Schema != manifest.Schema || result.Identity.Content != manifest.Content ||
            result.Identity.Pages != manifest.Pages || result.Identity.Marker?.Sequence != manifest.Sequence ||
            result.Identity.Marker?.Operation != manifest.Operation)
            throw new InvalidDataException("CatalogCopyChanged");
        return result;
    }

    /// <summary>
    /// Read-only inventory of a migration recovery directory. Ready: manifest, size and SHA-256 match (with
    /// <paramref name="deep"/> also the database verification). Incomplete: a copy without manifest, left before it was ready.
    /// Damaged: a copy that differs from its manifest or cannot be verified. Unclassified: any other entry.
    /// </summary>
    internal static IReadOnlyList<CatalogCopyEntry> Inventory(string directory, bool deep = false)
    {
        if (!Directory.Exists(directory)) return [];
        var entries = new List<CatalogCopyEntry>();
        foreach (string entry in Directory.EnumerateFileSystemEntries(directory).Order(StringComparer.Ordinal))
        {
            string name = Path.GetFileName(entry);
            if (name.EndsWith(ManifestSuffix, StringComparison.Ordinal) && IsCopyName(name[..^ManifestSuffix.Length]) &&
                File.Exists(entry[..^ManifestSuffix.Length]))
                continue;
            if (!IsCopyName(name) || !File.Exists(entry) || File.GetAttributes(entry).HasFlag(FileAttributes.ReparsePoint))
            {
                entries.Add(new(name, CatalogCopyState.Unclassified));
                continue;
            }
            if (!File.Exists(entry + ManifestSuffix))
            {
                entries.Add(new(name, CatalogCopyState.Incomplete));
                continue;
            }
            try
            {
                var manifest = ReadManifest(entry) ?? throw new InvalidDataException("CatalogCopyManifest");
                if (deep) VerifyManifest(entry);
                else if (manifest.File != name || Fingerprint(entry) != (manifest.Bytes, manifest.Sha256))
                    throw new InvalidDataException("CatalogCopyChanged");
                entries.Add(new(name, CatalogCopyState.Ready));
            }
            catch (Exception error) when (error is IOException or InvalidDataException or JsonException or UnauthorizedAccessException)
            {
                entries.Add(new(name, CatalogCopyState.Damaged));
            }
        }
        return entries;
    }

    /// <summary>Cleanup rule: only ready copies fall under an approved retention, incomplete ones need review, the rest never.</summary>
    internal static string Cleanup(CatalogCopyState state) => state switch
    {
        CatalogCopyState.Ready => "Retention",
        CatalogCopyState.Incomplete => "Review",
        _ => "Never"
    };

    internal static void Discard(string path)
    {
        foreach (var file in new[] { path + ManifestSuffix, path, path + "-journal" })
        {
            try { File.Delete(file); }
            catch (Exception error) when (error is IOException or UnauthorizedAccessException) { }
        }
    }

    /// <summary>Reads a live catalog's identity and sizes for a preflight without writing; null when it does not exist.</summary>
    internal static CatalogState? ReadState(string databasePath)
    {
        if (!File.Exists(databasePath)) return null;
        using var source = OpenSource(databasePath);
        using var s = new Session(source.Connection.ConnectionString);
        s.Begin(write: false);
        long schema = (long)s.One("PRAGMA user_version")!;
        if (!Equals(s.One("PRAGMA application_id"), (long)FeedCatalog.CatalogApplicationId) ||
            schema is not (FeedCatalog.LegacySchema or FeedCatalog.MarkerSchema))
            throw new InvalidDataException("UnknownCatalog");
        var marker = schema == FeedCatalog.MarkerSchema ? FeedCatalog.ReadMarker(s) : null;
        long bytes = checked((long)s.One("PRAGMA page_count")! * (long)s.One("PRAGMA page_size")!);
        long configuration = FeedCatalog.ConfigurationBytes(s);
        s.Commit();
        source.CheckCold();
        return new(schema, marker, bytes, configuration);
    }

    private static bool IsCopyName(string name)
    {
        var parts = name.Split('.');
        return parts is [ "feed", var schema, _, var id, "db" ] && schema is "v14" or "v15" && Guid.TryParseExact(id, "N", out _);
    }

    private static void WriteManifest(CatalogCopyResult copy, string purpose, Guid? operation)
    {
        var manifest = new CatalogCopyManifest(ManifestFormat, purpose, Path.GetFileName(copy.Path), copy.Bytes, copy.Sha256,
            copy.Identity.Schema, copy.Identity.Marker?.Sequence, copy.Identity.Marker?.Operation ?? operation, copy.Identity.Content,
            copy.Identity.Pages, DateTimeOffset.UtcNow);
        using var output = new FileStream(copy.Path + ManifestSuffix, FileMode.CreateNew, FileAccess.Write, FileShare.None, 4096,
            FileOptions.WriteThrough);
        output.Write(JsonSerializer.SerializeToUtf8Bytes(manifest, ManifestJson));
        output.Flush(flushToDisk: true);
    }

    private static CatalogCopyManifest? ReadManifest(string path)
    {
        string file = path + ManifestSuffix;
        if (!File.Exists(file) || new FileInfo(file).Length > 64 * 1024) return null;
        var manifest = JsonSerializer.Deserialize<CatalogCopyManifest>(File.ReadAllBytes(file));
        return manifest is { Format: ManifestFormat } ? manifest : throw new InvalidDataException("CatalogCopyManifest");
    }

    private static (long Bytes, string Sha256) Fingerprint(string path, bool requireWal = false)
    {
        using var stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read);
        if (requireWal)
        {
            stream.Position = 18; // SQLite file format write and read versions.
            if (stream.ReadByte() != 2 || stream.ReadByte() != 2) throw new InvalidDataException("CatalogRestoreStageNotWal");
            stream.Position = 0;
        }
        return (stream.Length, Convert.ToHexString(SHA256.HashData(stream)));
    }

    /// <summary>
    /// A read-only source connection. With a WAL or shared-memory sidecar the catalog is live and read through its WAL.
    /// Without them it is cold: it is opened immutably while a shared handle excludes writers, and <see cref="Source.CheckCold"/>
    /// proves no writer appeared. A rollback journal means an unfinished foreign write.
    /// </summary>
    private static Source OpenSource(string databasePath)
    {
        if (!File.Exists(databasePath)) throw new FileNotFoundException("CatalogMissing");
        foreach (string suffix in new[] { "", "-wal", "-shm", "-journal" }) Paths.CheckLinks(databasePath + suffix);
        if (File.Exists(databasePath + "-journal")) throw new IOException("CatalogBusy");
        bool cold = !File.Exists(databasePath + "-wal") && !File.Exists(databasePath + "-shm");
        FileStream? guard = null;
        try
        {
            if (cold) guard = new FileStream(databasePath, FileMode.Open, FileAccess.Read, FileShare.Read);
            var connection = Open(databasePath, SqliteOpenMode.ReadOnly, immutable: cold);
            var source = new Source(connection, guard, databasePath);
            guard = null;
            return source;
        }
        catch (IOException error) when (cold && error is not FileNotFoundException)
        {
            guard?.Dispose();
            throw new IOException("CatalogBusy", error);
        }
        catch
        {
            guard?.Dispose();
            throw;
        }
    }

    private sealed class Source(SqliteConnection connection, FileStream? guard, string path) : IDisposable
    {
        internal SqliteConnection Connection { get; } = connection;
        internal void CheckCold()
        {
            if (guard != null && (File.Exists(path + "-wal") || File.Exists(path + "-shm") || File.Exists(path + "-journal")))
                throw new IOException("CatalogBusy");
        }
        public void Dispose()
        {
            Connection.Dispose();
            guard?.Dispose();
        }
    }

    private static SqliteConnection Open(string path, SqliteOpenMode mode, bool immutable)
    {
        var connection = new SqliteConnection(new SqliteConnectionStringBuilder
        {
            DataSource = immutable ? new Uri(path).AbsoluteUri + "?immutable=1" : path, Mode = mode, Pooling = false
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
}
