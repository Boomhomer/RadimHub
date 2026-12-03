using System.Text.Json;
using Microsoft.Data.Sqlite;

namespace RadimHub.XmlFeeds;

internal sealed record CatalogAuthorRevision(MappingRevision Revision, Guid[]? RecordKeys);
internal sealed record CatalogAuthorProfile(Guid Id, Guid Feed, CatalogAuthorRevision[] Revisions);
internal sealed record CatalogConfigurationSnapshot(FeedGroup[] Groups, Feed[] Feeds, SemanticCategory[] Categories,
    SemanticSchema Schema, CatalogAuthorProfile[] MappingProfiles, PolicyEntry[] UpdatePolicies);

public sealed partial class FeedCatalog
{
    // Keep this above the portable payload budget. It bounds DB input, including fields omitted
    // from the projection, before any of the definition strings are materialized.
    private const int BackupReadBytes = 64 * 1024 * 1024;
    private const int BackupReadRows = 100_000;

    internal static CatalogConfigurationSnapshot ReadBackupSnapshot(string path, bool immutable,
        Func<bool>? workspaceStillAbsent, CancellationToken token)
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
            using (var transaction = session.Db.BeginTransaction(deferred: true))
            {
                session.Tx = transaction;
                if (!Equals(session.One("PRAGMA application_id"), (long)ApplicationId) ||
                    !Equals(session.One("PRAGMA user_version"), 14L))
                    throw new InvalidDataException("XmlBackupCatalogVersion");
                if (!Equals(session.One("PRAGMA quick_check(1)"), "ok") || session.One("PRAGMA foreign_key_check") is not null)
                    throw new InvalidDataException("XmlBackupCatalogIntegrity");
                CheckBackupReadBudget(session);
                var snapshot = ReadBackupConfiguration(session, deadline.Token);
                transaction.Commit();
                session.Tx = null;
                if (version is not null && (!Equals(version, session.One("PRAGMA data_version")) ||
                    workspaceStillAbsent!.Invoke() == false))
                    throw new IOException("XmlBackupSnapshotChanged");
                return snapshot;
            }
        }
        catch (Exception error) when (error is SqliteException or OperationCanceledException)
        {
            token.ThrowIfCancellationRequested();
            if (deadline.IsCancellationRequested) throw new IOException("XmlBackupReadDeadline");
            throw;
        }
        finally
        {
            session.Tx = null;
            SQLitePCL.raw.sqlite3_progress_handler(session.Db.Handle, 0, null, null);
        }
    }

    private static void CheckBackupReadBudget(Session session)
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
