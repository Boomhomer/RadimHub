using Microsoft.Data.Sqlite;
using SQLitePCL;

namespace RadimHub.XmlFeeds;

public sealed partial class FeedCatalog
{
    // Parent tables precede their children. On deletion the reverse order prevents cascades.
    // The configuration writer may change only these tables, two states of FeedGenerations, and the marker.
    private static readonly RollbackTable[] RestoreTables =
    [
        new("FeedGroups", "id", "name"),
        new("SemanticCategories", "key", "definition builtin"),
        new("SemanticSchemaGroups", "id", "definition"),
        new("SemanticSchemaFields", "id", "grp key archived definition"),
        new("SemanticSchemaOptions", "id", "offered"),
        new("Feeds", "id", "name description enabled fallback minutes revision success snapshot attempt outcome"),
        new("FeedGroupMembers", "feed grp"),
        new("FeedSources", "id", "feed priority config"),
        new("Validators", "source", "hash endpoint tag modified"),
        new("MappingProfiles", "id", "feed"),
        new("MappingRevisions", "id", "profile number definition"),
        new("MappingRecordKeys", "revision", "fields"),
        new("UpdatePolicies", "feed", "policy"),
        new("RestoreSuspensions", "kind item operation"),
        new("GenerationProtections", "generation reason operation"),
        new("GenerationProtectedSnapshots", "generation reason operation hash")
    ];

    /// <summary>Returns the application delta in a single transaction. The caller holds the verified copy and store locks.</summary>
    internal static void RollbackRestore(string database, string verifiedCopy, Action<CatalogConfigurationSnapshot> requireExpected,
        Action<CatalogConfigurationSnapshot> requireOriginal, Action<Session>? beforeWrite = null,
        Action? beforeCommit = null, Action? afterCommit = null)
    {
        using var session = OpenRollbackPair(database, verifiedCopy, write: true);
        session.Begin();
        RequireRollbackPair(session);

        var current = ReadRestoreContent(session, CancellationToken.None);
        requireExpected(current);
        long sequence = (long)session.One("SELECT sequence FROM original.CatalogMarker WHERE id=1")!;
        string? operation = session.One("SELECT operation FROM original.CatalogMarker WHERE id=1") as string;
        if (current.Marker is not { Operation: Guid applied } || current.Marker.Sequence - 1 != sequence)
            throw new InvalidDataException("CatalogRollbackMarkerContext");
        beforeWrite?.Invoke(session);

        CheckRollbackDelta(session, applied);
        // A retained field can move from an applied-only schema group back to its original group.
        // Foreign keys stay enabled and are checked against the complete result before commit.
        session.Exec("PRAGMA defer_foreign_keys=ON");
        ChangeRows(session, """
            UPDATE main.FeedGenerations AS live SET state=(SELECT old.state FROM original.FeedGenerations old WHERE old.g=live.g)
            WHERE EXISTS (SELECT 1 FROM original.FeedGenerations old WHERE old.g=live.g AND old.state<>live.state)
            """);

        foreach (var table in RestoreTables.Reverse())
            table.DeleteAdded(session);

        // Release unique positions/keys only for rows whose position or key will change.
        ChangeRows(session, """
            UPDATE main.FeedSources AS live SET priority=-1-priority
            WHERE EXISTS (SELECT 1 FROM original.FeedSources old WHERE old.id=live.id AND old.priority<>live.priority)
            """);
        ChangeRows(session, """
            UPDATE main.SemanticSchemaFields AS live SET archived=1
            WHERE live.archived=0 AND EXISTS (SELECT 1 FROM original.SemanticSchemaFields old WHERE old.id=live.id
                AND (old.archived<>live.archived OR old.key COLLATE BINARY<>live.key))
            """);
        foreach (var table in RestoreTables)
            table.RestoreChanged(session);

        session.Complete(() =>
        {
            ForeignKeys(session);
            RequireRestoredRows(session);
            requireOriginal(ReadRestoreContent(session, CancellationToken.None));
            beforeCommit?.Invoke();
            return true;
        }, trial: false, rollbackMarker: (sequence, operation));
        afterCommit?.Invoke();
    }

    internal static void VerifyRestoredCatalog(string database, string verifiedCopy, Action<CatalogConfigurationSnapshot> requireOriginal)
    {
        using var session = OpenRollbackPair(database, verifiedCopy, write: false);
        session.Begin(write: false);
        RequireRollbackPair(session);
        requireOriginal(ReadRestoreContent(session, CancellationToken.None));
        RequireRestoredRows(session);
        RequireEqualColumns(session, "FeedGenerations", GenerationMetadata);
        foreach (var (table, columns) in new (string, string)[]
        {
            ("FeedAcquisitions", "id feed sequence hash acquired"),
            ("UpdateAttempts", "id feed started ended result report"),
            ("StructureHistory", "id feed hash algorithm definition"),
            ("StructureComparisons", "previous current revision definition"),
            ("StructureObservations", "acquisition algorithm structure observed"),
            ("ObservationRevisions", "acquisition algorithm revision"),
            ("ObservationChanges", "acquisition algorithm context definition"),
            ("StructureMonitorEvents", "id feed acquisition predecessor sequence previous current algorithm observed reviewed " +
                "kind importance impact beforePath afterPath uncertain cardinality")
        })
            RequireEqualColumns(session, table, columns);
    }

    private static Session OpenRollbackPair(string database, string verifiedCopy, bool write)
    {
        string uri = new Uri(database).AbsoluteUri;
        var session = new Session(new SqliteConnectionStringBuilder
        {
            DataSource = uri + (write ? "?mode=rw" : "?mode=ro"),
            Mode = write ? SqliteOpenMode.ReadWrite : SqliteOpenMode.ReadOnly,
            ForeignKeys = true,
            Pooling = false
        }.ToString(), timeout: 2);
        try
        {
            session.Exec("ATTACH DATABASE $p0 AS original", new Uri(verifiedCopy).AbsoluteUri + "?mode=ro&immutable=1");
            if (raw.sqlite3_db_readonly(session.Db.Handle, "original") != 1)
                throw new InvalidDataException("CatalogRollbackCopyWritable");
            return session;
        }
        catch { session.Dispose(); throw; }
    }

    private static void RequireRollbackPair(Session session)
    {
        if (Inspect(session, inTransaction: true) != MarkerSchema || !Equals(session.One("PRAGMA main.journal_mode"), "wal") ||
            !Equals(session.One("PRAGMA original.user_version"), MarkerSchema) ||
            !Equals(session.One("PRAGMA original.application_id"), (long)ApplicationId))
            throw new InvalidDataException("CatalogRollbackRequiresV15");
    }

    private static void RequireRestoredRows(Session session)
    {
        foreach (var table in RestoreTables) table.RequireExactRows(session);
        RequireEqualColumns(session, "FeedGenerations", "g state");
        RequireEqualColumns(session, "CatalogMarker", "id sequence operation");
    }

    private const string GenerationMetadata = "g id feed acquisition hash revision mode algorithm budgets definition trigram " +
        "owner created completed activated diagnostic records paths vals updateAttempt";

    private static void CheckRollbackDelta(Session session, Guid applied)
    {
        // The application changes only the state of protected Ready/Active generations, and only adds local restore state.
        RequireEqualColumns(session, "FeedGenerations", GenerationMetadata);
        RequireNoRows(session, """
            SELECT 1 FROM main.FeedGenerations live JOIN original.FeedGenerations old USING(g)
            WHERE live.state<>old.state AND
                (live.state<>'Retired' OR old.state NOT IN ('Ready','Active') OR NOT EXISTS
                 (SELECT 1 FROM main.GenerationProtections p WHERE p.generation=live.id AND p.operation=$p0))
            """, applied.ToString("N"));
        foreach (var table in RestoreTables.Where(table => table.Name is "RestoreSuspensions" or "GenerationProtections" or "GenerationProtectedSnapshots"))
        {
            RequireNoRows(session, $"SELECT 1 FROM original.{table.Name} old WHERE NOT EXISTS " +
                $"(SELECT 1 FROM main.{table.Name} live WHERE {table.Match})");
            RequireNoRows(session, $"SELECT 1 FROM main.{table.Name} live WHERE live.operation<>$p0 AND NOT EXISTS " +
                $"(SELECT 1 FROM original.{table.Name} old WHERE {table.Match})", applied.ToString("N"));
        }

        // Validators can only have been deleted. A different surviving validator is foreign data even if its count agrees.
        RequireNoRows(session, """
            SELECT 1 FROM main.Validators live WHERE NOT EXISTS (
                SELECT 1 FROM original.Validators old WHERE old.source=live.source AND old.hash=live.hash AND
                old.endpoint=live.endpoint AND old.tag IS live.tag AND old.modified IS live.modified)
            """);
        RequireNoRows(session, """
            SELECT 1 FROM main.Feeds live LEFT JOIN original.Feeds old USING(id)
            WHERE live.success IS NOT old.success OR live.snapshot IS NOT old.snapshot OR
                live.attempt IS NOT old.attempt OR live.outcome IS NOT old.outcome OR
                (old.id IS NULL AND live.revision<>1) OR
                (old.id IS NOT NULL AND live.revision<>old.revision AND live.revision-1<>old.revision)
            """);
        RequireEqualColumns(session, "SemanticCategories", "key definition builtin", " WHERE builtin<>0");
        RequireNoRows(session, "SELECT 1 FROM main.FeedSources live JOIN original.FeedSources old USING(id) WHERE live.feed<>old.feed");
        RequireNoRows(session, "SELECT 1 FROM main.FeedSources WHERE priority<0 UNION ALL SELECT 1 FROM original.FeedSources WHERE priority<0");
        RequireNoRows(session, "SELECT 1 FROM main.MappingProfiles live JOIN original.MappingProfiles old USING(id) WHERE live.feed<>old.feed");
        RequireNoRows(session, """
            SELECT 1 FROM main.MappingRevisions live JOIN original.MappingRevisions old USING(id)
            WHERE live.profile<>old.profile OR live.number<>old.number OR live.definition<>old.definition
            """);
        RequireNoRows(session, """
            SELECT 1 FROM main.MappingRecordKeys live JOIN original.MappingRecordKeys old USING(revision)
            WHERE live.fields<>old.fields
            """);
    }

    private static void ChangeRows(Session session, string sql)
    {
        long before = (long)session.One("SELECT total_changes()")!;
        session.Exec(sql);
        // Any cascaded delete or trigger write outside the specified rows invalidates the rollback.
        if (!Equals(session.One("SELECT total_changes()-$p0=changes()", before), 1L))
            throw new InvalidDataException("CatalogRollbackUnexpectedSideEffect");
    }

    private static void RequireNoRows(Session session, string query, params object?[] parameters)
    {
        if (session.One(query + " LIMIT 1", parameters) is not null)
            throw new InvalidDataException("CatalogRollbackUnexpectedDelta");
    }

    private static void RequireEqualColumns(Session session, string table, string columns, string filter = "")
    {
        string select = string.Join(',', columns.Split(' ').Select(column => column + " COLLATE BINARY"));
        foreach (var (left, right) in new[] { ("main", "original"), ("original", "main") })
            RequireNoRows(session, $"SELECT {select} FROM {left}.{table}{filter} EXCEPT SELECT {select} FROM {right}.{table}{filter}");
    }

    private sealed class RollbackTable(string name, string keyColumns, string values = "")
    {
        internal string Name { get; } = name;
        internal string Match { get; } = string.Join(" AND ", keyColumns.Split(' ').Select(key => $"old.{key} IS live.{key}"));
        private readonly string _columns = values.Length == 0 ? keyColumns : $"{keyColumns} {values}";

        internal void DeleteAdded(Session session) =>
            ChangeRows(session, $"DELETE FROM main.{Name} AS live WHERE NOT EXISTS (SELECT 1 FROM original.{Name} old WHERE {Match})");

        internal void RestoreChanged(Session session)
        {
            string columns = _columns.Replace(' ', ',');
            ChangeRows(session, $"INSERT INTO main.{Name}({columns}) SELECT {columns} FROM original.{Name} old " +
                $"WHERE NOT EXISTS (SELECT 1 FROM main.{Name} live WHERE {Match})");
            if (values.Length == 0) return;
            string changed = string.Join(" OR ", values.Split(' ').Select(value => $"old.{value} COLLATE BINARY IS NOT live.{value}"));
            string changedRow = $"FROM original.{Name} old WHERE {Match} AND ({changed})";
            string setters = values.Replace(' ', ',');
            ChangeRows(session, $"UPDATE main.{Name} AS live SET ({setters})=(SELECT {setters} {changedRow}) WHERE EXISTS (SELECT 1 {changedRow})");
        }

        internal void RequireExactRows(Session session) => RequireEqualColumns(session, Name, _columns);
    }
}
