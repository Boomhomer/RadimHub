using System.Text.Json;
using Microsoft.Data.Sqlite;

namespace RadimHub.XmlFeeds;

internal sealed record CatalogAuthorRevision(MappingRevision Revision, Guid[]? RecordKeys);
internal sealed record CatalogAuthorProfile(Guid Id, Guid Feed, CatalogAuthorRevision[] Revisions);
internal sealed record CatalogConfigurationSnapshot(FeedGroup[] Groups, Feed[] Feeds, SemanticCategory[] Categories,
    SemanticSchema Schema, CatalogAuthorProfile[] MappingProfiles, PolicyEntry[] UpdatePolicies)
{
    /// <summary>Local history read in the same transaction as the configuration, when the restore plan asks for it.</summary>
    internal CatalogHistorySnapshot? History { get; init; }
    /// <summary>Schema of the catalog read (14 or 15). Not part of the content projection.</summary>
    internal long CatalogSchema { get; init; }
    /// <summary>Transactional marker of a v15 catalog, read in the same transaction. Not part of the content projection.</summary>
    internal CatalogMarker? Marker { get; init; }
    /// <summary>
    /// Local restore state of a v15 catalog (SPB-07D.4.4.1), read with the history. Never portable: not serialized with the
    /// configuration; <see cref="FeedCatalog.ContentHash"/> adds it to the revision only when it is not empty.
    /// </summary>
    internal CatalogLocalState? Local { get; init; }
}

/// <summary>Aggregated local history rows that refer to one catalog item.</summary>
internal enum CatalogHistoryCount
{
    FeedGenerations, Acquisitions, Structures, MonitorEvents, Attempts, LastSuccess,
    RevisionGenerations, RevisionObservations, RevisionComparisons, Validators
}

internal sealed record CatalogHistoryRow(CatalogHistoryCount Kind, Guid Item, long Count);

/// <summary>A generation in state Building, Ready or Active and the other generations whose bodies it shares.</summary>
internal sealed record CatalogCurrentGeneration(Guid Id, Guid Feed, string State, Guid? Revision, string Hash,
    Guid? Acquisition, Guid[] Bodies);

internal sealed record CatalogFeedSnapshot(Guid Feed, string Hash);

/// <summary>
/// Read-only view of the local history of catalog v14 for the restore plan: counts by key, current generations
/// and the snapshots of last successes. Counts are aggregated over keys; no indexed value is read.
/// </summary>
internal sealed record CatalogHistorySnapshot(CatalogHistoryRow[] Counts, CatalogCurrentGeneration[] Current,
    CatalogFeedSnapshot[] Snapshots)
{
    // The local-state rows themselves are hashed separately. These owners are read with their history for validation.
    internal (Guid Feed, Guid? Revision)[] ProtectedOwners { get; init; } = [];
}

public sealed partial class FeedCatalog
{
    // Keep this above the portable payload budget. It bounds DB input, including fields omitted
    // from the projection, before any of the definition strings are materialized.
    private const int BackupReadBytes = 64 * 1024 * 1024;
    private const int BackupReadRows = 100_000;

    internal static CatalogConfigurationSnapshot ReadBackupSnapshot(string path, bool immutable,
        Func<bool>? workspaceStillAbsent, CancellationToken token, bool history = false)
    {
        string source = immutable ? new Uri(path).AbsoluteUri + "?immutable=1" : path;
        var connection = new SqliteConnectionStringBuilder
        {
            DataSource = source, Mode = SqliteOpenMode.ReadOnly, Pooling = false, ForeignKeys = true
        };
        using var session = new Session(connection.ToString(), timeout: 2);
        session.Exec("PRAGMA query_only=ON");
        using var deadline = CancellationTokenSource.CreateLinkedTokenSource(token);
        deadline.CancelAfter(TimeSpan.FromSeconds(15));
        SQLitePCL.raw.sqlite3_progress_handler(session.Db.Handle, 1000, _ => deadline.IsCancellationRequested ? 1 : 0, null);
        try
        {
            var version = workspaceStillAbsent is null ? null : session.One("PRAGMA data_version");
            if (workspaceStillAbsent?.Invoke() == false) throw new IOException("XmlBackupSnapshotChanged");
            session.Begin(write: false);
            var schema = session.One("PRAGMA user_version");
            if (!Equals(session.One("PRAGMA application_id"), (long)ApplicationId) ||
                !Equals(schema, LegacySchema) && !Equals(schema, MarkerSchema))
                throw new InvalidDataException("XmlBackupCatalogVersion");
            CatalogMarker? marker = null;
            if (Equals(schema, MarkerSchema))
            {
                try { marker = ReadMarker(session); }
                catch (InvalidDataException error)
                {
                    throw new InvalidDataException(error.Message == "UnknownCatalog"
                        ? "XmlBackupCatalogVersion" : "XmlBackupCatalogIntegrity");
                }
            }
            CheckSnapshotTables(session, marker is not null, history);
            CheckBackupReadBudget(session);
            var snapshot = ReadBackupConfiguration(session, deadline.Token) with { CatalogSchema = (long)schema!, Marker = marker };
            if (history) snapshot = snapshot with { History = ReadRestoreHistory(session, deadline.Token), Local = ReadLocalState(session) };
            session.Commit();
            if (version is not null && (!Equals(version, session.One("PRAGMA data_version")) ||
                workspaceStillAbsent!.Invoke() == false))
                throw new IOException("XmlBackupSnapshotChanged");
            return snapshot;
        }
        catch (Exception error) when (error is SqliteException or OperationCanceledException)
        {
            token.ThrowIfCancellationRequested();
            if (deadline.IsCancellationRequested) throw new IOException("XmlBackupReadDeadline");
            // A malformed page met by a read outside the checked tables is the same refusal as a failed check.
            if (error is SqliteException { SqliteErrorCode: 11 or 26 }) throw new InvalidDataException("XmlBackupCatalogIntegrity", error);
            throw;
        }
        finally
        {
            session.Abort();
            SQLitePCL.raw.sqlite3_progress_handler(session.Db.Handle, 0, null, null);
        }
    }

    // Tables the snapshot reads: the configuration, the history read with it, and the marker and local restore state of v15.
    private static readonly string[] SnapshotConfigurationTables =
    [
        "FeedGroups", "Feeds", "FeedGroupMembers", "FeedSources", "SemanticCategories", "SemanticSchemaGroups",
        "SemanticSchemaFields", "MappingProfiles", "MappingRevisions", "MappingRecordKeys", "UpdatePolicies"
    ];
    private static readonly string[] SnapshotHistoryTables =
    [
        "Validators", "FeedGenerations", "GenerationOrigins", "FeedAcquisitions", "StructureHistory", "StructureMonitorEvents",
        "UpdateAttempts", "ObservationRevisions", "StructureComparisons"
    ];
    private static readonly string[] SnapshotLocalTables =
        ["RestoreSuspensions", "GenerationProtections", "GenerationProtectedSnapshots"];

    /// <summary>
    /// Checks the tables this snapshot reads (SPB-07D.4.7). The configuration, the marker and the local restore state are
    /// read and hashed row by row: their b-trees with indexes and their foreign keys are checked. The history is only
    /// counted: its foreign keys are checked, so every counted row refers to an existing item. A check of the whole database
    /// reads the index of every generation and does not fit the read deadline on a large catalog; a structural check of the
    /// history alone took 20 s on a 2.4 GB catalog with a cold cache on a hard disk. Every open of the catalog, the
    /// migration and the protective copies still check the whole database, and every restore write checks all foreign keys
    /// before its COMMIT. SQLite also refuses any malformed page the counting reads.
    /// </summary>
    private static void CheckSnapshotTables(Session session, bool v15, bool history)
    {
        IEnumerable<string> exact = SnapshotConfigurationTables;
        if (v15) exact = exact.Append("CatalogMarker");
        if (history && v15) exact = exact.Concat(SnapshotLocalTables);
        foreach (string table in exact)
        {
            RequireSnapshotTable(session, table);
            if (!Equals(session.One($"PRAGMA quick_check(\"{table}\")"), "ok")) throw new InvalidDataException("XmlBackupCatalogIntegrity");
        }
        foreach (string table in history ? exact.Concat(SnapshotHistoryTables) : exact)
        {
            RequireSnapshotTable(session, table);
            if (session.One($"PRAGMA foreign_key_check(\"{table}\")") is not null) throw new InvalidDataException("XmlBackupCatalogIntegrity");
        }
    }

    private static void RequireSnapshotTable(Session session, string table)
    {
        if (!Equals(session.One("SELECT type FROM sqlite_schema WHERE name=$p0", table), "table"))
            throw new InvalidDataException("XmlBackupCatalogIntegrity");
    }

    /// <summary>Bytes of the configuration tables (SPB-07D.4.3 preflight); throws over the read budget.</summary>
    internal static long ConfigurationBytes(Session session) => CheckBackupReadBudget(session);

    private static long CheckBackupReadBudget(Session session)
    {
        var tables = new (string Table, string[] Columns)[]
        {
            ("FeedGroups", ["id", "name"]), ("Feeds", ["id", "name", "description"]),
            ("FeedGroupMembers", ["feed", "grp"]), ("FeedSources", ["id", "feed", "config"]),
            ("SemanticCategories", ["key", "definition"]), ("SemanticSchemaGroups", ["id", "definition"]),
            ("SemanticSchemaFields", ["id", "grp", "key", "definition"]), ("MappingProfiles", ["id", "feed"]),
            ("MappingRevisions", ["id", "profile", "definition"]), ("MappingRecordKeys", ["revision", "fields"]),
            ("UpdatePolicies", ["feed", "policy"])
        };
        long rows = 0, bytes = 0;
        foreach (var (table, columns) in tables)
        {
            Policy.Check(Equals(session.One("SELECT type FROM sqlite_schema WHERE name=$p0", table), "table"));
            rows += (long)session.One($"SELECT count(*) FROM {table}")!;
            var lengths = string.Join("+", columns.Select(column => $"coalesce(length(CAST({column} AS BLOB)),0)"));
            bytes += (long)session.One($"SELECT coalesce(sum({lengths}),0) FROM {table}")!;
            if (rows > BackupReadRows || bytes > BackupReadBytes) throw new InvalidDataException("XmlBackupCatalogBudget");
        }
        return bytes;
    }

    private static CatalogConfigurationSnapshot ReadBackupConfiguration(Session session, CancellationToken token)
    {
        var memberships = BackupRows(session, "SELECT feed,grp FROM FeedGroupMembers ORDER BY feed,grp",
            row => (Feed: row.GetGuid(0), Group: row.GetGuid(1)), token).ToLookup(x => x.Feed, x => x.Group);
        var sources = BackupRows(session, "SELECT feed,id,priority,config FROM FeedSources ORDER BY feed,priority",
            row =>
            {
                var source = DecodeBackup<Source>(row.GetString(3));
                Policy.Check(source.Id == row.GetGuid(1));
                return (Feed: row.GetGuid(0), Priority: row.GetInt32(2), Source: source);
            }, token).ToLookup(x => x.Feed);
        var feeds = BackupRows(session, "SELECT id,name,description,enabled,fallback,minutes FROM Feeds ORDER BY id", row =>
        {
            Guid id = row.GetGuid(0);
            var feedSources = sources[id].Select((item, index) =>
            {
                Policy.Check(item.Priority == index);
                return item.Source;
            }).ToArray();
            var feed = new Feed(id, row.GetString(1), feedSources, memberships[id].ToArray(),
                row.IsDBNull(2) ? null : row.GetString(2), row.GetBoolean(3), row.GetBoolean(4),
                row.IsDBNull(5) ? null : row.GetInt32(5));
            Policy.Validate(feed, offline: true);
            return feed;
        }, token);
        var categories = BackupRows(session, "SELECT key,definition FROM SemanticCategories WHERE builtin=0 ORDER BY key", row =>
        {
            var category = DecodeBackup<SemanticCategory>(row.GetString(1));
            Policy.Check(category.Key == row.GetString(0));
            return category;
        }, token);
        var groups = BackupRows(session, "SELECT id,definition FROM SemanticSchemaGroups ORDER BY id", row =>
        {
            var group = DecodeBackup<SemanticGroup>(row.GetString(1));
            Policy.Check(group.Id == row.GetGuid(0));
            return group;
        }, token);
        var fields = BackupRows(session, "SELECT id,grp,key,archived,definition FROM SemanticSchemaFields ORDER BY id", row =>
        {
            var field = DecodeBackup<SemanticField>(row.GetString(4));
            Policy.Check(field.Id == row.GetGuid(0) && field.Group == row.GetGuid(1) &&
                field.Key == row.GetString(2) && field.Archived == row.GetBoolean(3));
            return field;
        }, token);
        var revisions = BackupRows(session, """
            SELECT r.id,r.profile,r.number,p.feed,r.definition,k.fields
            FROM MappingRevisions r JOIN MappingProfiles p ON p.id=r.profile
            LEFT JOIN MappingRecordKeys k ON k.revision=r.id ORDER BY r.profile,r.number
            """, row =>
        {
            var revision = DecodeBackup<MappingRevision>(row.GetString(4));
            Policy.Check(revision.RevisionId == row.GetGuid(0) && revision.ProfileId == row.GetGuid(1) &&
                revision.Number == row.GetInt32(2) && revision.FeedId == row.GetGuid(3));
            return new CatalogAuthorRevision(revision, row.IsDBNull(5) ? null : DecodeBackup<Guid[]>(row.GetString(5)));
        }, token).ToLookup(x => x.Revision.ProfileId);
        var profiles = BackupRows(session, "SELECT id,feed FROM MappingProfiles ORDER BY id", row =>
            new CatalogAuthorProfile(row.GetGuid(0), row.GetGuid(1), revisions[row.GetGuid(0)].ToArray()), token);
        var policies = BackupRows(session, "SELECT feed,policy FROM UpdatePolicies ORDER BY feed", row =>
            new PolicyEntry(row.GetGuid(0), DecodeBackup<UpdatePolicy>(row.GetString(1))), token);
        return new(Groups(session), feeds, categories, new(1, groups, fields), profiles, policies);
    }

    // History that depends on catalog items, read in the configuration's transaction. Every table that refers to a
    // feed, source or revision is counted by key: generations (FK without cascade), acquisitions, structures and
    // monitor events, update attempts, the last success, observations and comparisons of revisions and source
    // validators. WorkFiles name only a stage and a snapshot hash, so they depend on no catalog item.
    private static CatalogHistorySnapshot ReadRestoreHistory(Session session, CancellationToken token)
    {
        var counts = new List<CatalogHistoryRow>();
        void Count(CatalogHistoryCount kind, string query) => counts.AddRange(BackupRows(session, query,
            row => new CatalogHistoryRow(kind, row.GetGuid(0), row.GetInt64(1)), token));
        Count(CatalogHistoryCount.FeedGenerations, "SELECT feed,count(*) FROM FeedGenerations GROUP BY feed ORDER BY feed");
        Count(CatalogHistoryCount.Acquisitions, "SELECT feed,count(*) FROM FeedAcquisitions GROUP BY feed ORDER BY feed");
        Count(CatalogHistoryCount.Structures, "SELECT feed,count(*) FROM StructureHistory GROUP BY feed ORDER BY feed");
        Count(CatalogHistoryCount.MonitorEvents, "SELECT feed,count(*) FROM StructureMonitorEvents GROUP BY feed ORDER BY feed");
        Count(CatalogHistoryCount.Attempts, "SELECT feed,count(*) FROM UpdateAttempts GROUP BY feed ORDER BY feed");
        Count(CatalogHistoryCount.LastSuccess, "SELECT id,1 FROM Feeds WHERE success IS NOT NULL OR snapshot IS NOT NULL ORDER BY id");
        Count(CatalogHistoryCount.RevisionGenerations,
            "SELECT revision,count(*) FROM FeedGenerations WHERE revision IS NOT NULL GROUP BY revision ORDER BY revision");
        Count(CatalogHistoryCount.RevisionObservations, "SELECT revision,count(*) FROM ObservationRevisions GROUP BY revision ORDER BY revision");
        Count(CatalogHistoryCount.RevisionComparisons,
            "SELECT revision,count(*) FROM StructureComparisons WHERE revision IS NOT NULL GROUP BY revision ORDER BY revision");
        Count(CatalogHistoryCount.Validators, "SELECT source,count(*) FROM Validators GROUP BY source ORDER BY source");

        const string current = "state IN ('Building','Ready','Active')";
        var bodies = BackupRows(session, $"""
            SELECT o.g,f.id FROM GenerationOrigins o JOIN FeedGenerations f ON f.g=o.origin
            WHERE o.origin<>o.g AND o.g IN (SELECT g FROM FeedGenerations WHERE {current}) ORDER BY o.g,f.id
            """, row => (Generation: row.GetInt64(0), Body: row.GetGuid(1)), token).ToLookup(x => x.Generation, x => x.Body);
        var generations = BackupRows(session, $"""
            SELECT g,id,feed,state,revision,hash,acquisition FROM FeedGenerations WHERE {current} ORDER BY feed,id
            """, row => new CatalogCurrentGeneration(row.GetGuid(1), row.GetGuid(2), row.GetString(3),
                row.IsDBNull(4) ? null : row.GetGuid(4), row.GetString(5), row.IsDBNull(6) ? null : row.GetGuid(6),
                bodies[row.GetInt64(0)].ToArray()), token);
        var snapshots = BackupRows(session, "SELECT id,snapshot FROM Feeds WHERE snapshot IS NOT NULL ORDER BY id",
            row => new CatalogFeedSnapshot(row.GetGuid(0), row.GetString(1)), token);
        var protectedOwners = session.Schema == MarkerSchema ? BackupRows(session, $"""
            SELECT DISTINCT f.feed,f.revision FROM FeedGenerations f WHERE f.g IN ({ProtectedGenerationsSql})
            """, row => (row.GetGuid(0), row.IsDBNull(1) ? (Guid?)null : row.GetGuid(1)), token) : [];
        return new([.. counts], generations, snapshots) { ProtectedOwners = protectedOwners };
    }

    private static T DecodeBackup<T>(string text)
    {
        using var document = JsonDocument.Parse(text, new() { AllowDuplicateProperties = false, MaxDepth = 48 });
        return document.RootElement.Deserialize<T>(Policy.Json) ?? throw new InvalidDataException("XmlBackupCatalogIntegrity");
    }

    private static T[] BackupRows<T>(Session session, string query, Func<SqliteDataReader, T> convert, CancellationToken token)
    {
        using var command = session.Command(query);
        using var reader = command.ExecuteReader();
        var rows = new List<T>();
        while (reader.Read())
        {
            token.ThrowIfCancellationRequested();
            rows.Add(convert(reader));
        }
        return rows.ToArray();
    }
}
