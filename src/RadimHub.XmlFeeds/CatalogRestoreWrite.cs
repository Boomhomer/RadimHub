using Microsoft.Data.Sqlite;

namespace RadimHub.XmlFeeds;

/// <summary>Storage operations for the confirmed catalog restore. The module supplies the fully validated projection.</summary>
public sealed partial class FeedCatalog
{
    internal static TResult WriteRestore<TApplied, TResult>(string? databasePath, Guid operation, bool trial, bool initialize,
        Func<Session, TApplied> apply, Func<Session, TApplied, TResult> verify, Action? committed = null)
    {
        if (operation == Guid.Empty) throw new ArgumentException("CatalogOperation", nameof(operation));
        var connectionString = new SqliteConnectionStringBuilder
        {
            DataSource = databasePath ?? ":memory:", Mode = databasePath is null ? SqliteOpenMode.Memory : SqliteOpenMode.ReadWrite,
            ForeignKeys = true, Pooling = false
        };
        using var session = new Session(connectionString.ToString(), timeout: 2);
        if (initialize)
        {
            session.Begin();
            if (Inspect(session, inTransaction: true) != 0) throw new InvalidDataException("CatalogRestoreStageNotEmpty");
            Initialize(session, 0);
            CreateMarker(session);
            session.Commit();
            if (databasePath is not null && !Equals(session.One("PRAGMA journal_mode=WAL"), "wal"))
                throw new IOException("WalUnavailable");
        }
        session.Begin(operation: operation);
        if (Inspect(session, inTransaction: true) != MarkerSchema ||
            (databasePath is not null && !Equals(session.One("PRAGMA journal_mode"), "wal")))
            throw new InvalidDataException("CatalogRestoreRequiresV15Wal");
        var applied = apply(session);
        var result = session.Complete(() =>
        {
            ForeignKeys(session);
            return verify(session, applied);
        }, trial);
        if (initialize && databasePath is not null && !Equals(session.One("PRAGMA wal_checkpoint(TRUNCATE)"), 0L))
            throw new IOException("CatalogRestoreStageCheckpoint");
        if (!trial) committed?.Invoke();
        return result;
    }

    internal static CatalogConfigurationSnapshot ReadRestoreContent(Session session, CancellationToken token) =>
        ReadContent(session, token) with { CatalogSchema = session.Schema, Marker = ReadMarker(session) };

    internal static void WriteRestoreConfiguration(Session session, CatalogConfigurationSnapshot before,
        CatalogConfigurationSnapshot target, IReadOnlySet<Guid> resetValidators, CancellationToken token)
    {
        RemoveDefinitions(session, before, target);
        foreach (var group in Changed(before.Groups, target.Groups, group => group.Id)) Group(session, group);
        foreach (var category in Changed(before.Categories, target.Categories, category => category.Key))
        {
            token.ThrowIfCancellationRequested();
            session.Exec("""
                INSERT INTO SemanticCategories VALUES($p0,$p1,0) ON CONFLICT(key) DO UPDATE SET definition=excluded.definition WHERE builtin=0
                """, category.Key, Pack(category));
        }
        foreach (var group in Changed(before.Schema.Groups, target.Schema.Groups, group => group.Id)) StoreGroup(session, group);
        var fields = Changed(before.Schema.Fields, target.Schema.Fields, field => field.Id).ToArray();
        // Free the partial unique keys before installing their confirmed owners.
        foreach (var field in fields)
            session.Exec("UPDATE SemanticSchemaFields SET archived=1 WHERE id=$p0", field.Id.ToString());
        foreach (var field in fields)
        {
            token.ThrowIfCancellationRequested();
            WriteFieldDefinition(session, field);
        }
        foreach (var id in Removed(before.Schema.Groups, target.Schema.Groups, group => group.Id))
            session.Exec("DELETE FROM SemanticSchemaGroups WHERE id=$p0", id.ToString());

        var feeds = before.Feeds.ToDictionary(feed => feed.Id);
        var policies = Changed(before.UpdatePolicies, target.UpdatePolicies, row => row.Feed).ToArray();
        var policyChanged = policies.Select(row => row.Feed)
            .Concat(Removed(before.UpdatePolicies, target.UpdatePolicies, row => row.Feed)).ToHashSet();
        foreach (var feed in target.Feeds)
        {
            token.ThrowIfCancellationRequested();
            var old = feeds.GetValueOrDefault(feed.Id);
            bool changed = old is null || Pack(old) != Pack(feed);
            if (changed || policyChanged.Contains(feed.Id)) WriteRestoreFeed(session, feed, old, changed);
        }
        foreach (var source in resetValidators)
            session.Exec("DELETE FROM Validators WHERE source=$p0", source.ToString());

        var known = before.MappingProfiles.SelectMany(profile => profile.Revisions).ToDictionary(row => row.Revision.RevisionId);
        var existingProfiles = before.MappingProfiles.Select(profile => profile.Id).ToHashSet();
        foreach (var profile in target.MappingProfiles)
        {
            token.ThrowIfCancellationRequested();
            if (!existingProfiles.Contains(profile.Id))
                session.Exec("INSERT INTO MappingProfiles VALUES($p0,$p1)", profile.Id.ToString(), profile.Feed.ToString());
            foreach (var author in profile.Revisions)
            {
                var revision = author.Revision;
                if (known.TryGetValue(revision.RevisionId, out var previous))
                {
                    if (Pack(previous) != Pack(author)) throw new InvalidDataException("CatalogRestoreRevisionChanged");
                    continue;
                }
                InsertRevision(session, revision);
                if (author.RecordKeys is { } keys)
                    session.Exec("INSERT INTO MappingRecordKeys VALUES($p0,$p1)", revision.RevisionId.ToString(), Pack(keys));
            }
        }
        foreach (var row in policies)
        {
            _ = ValidatePolicy(session, row.Feed, row.Policy);
            session.Exec("""
                INSERT INTO UpdatePolicies VALUES($p0,$p1) ON CONFLICT(feed) DO UPDATE SET policy=excluded.policy
                """, row.Feed.ToString(), Pack(row.Policy));
        }
        // The restored schema is an explicit choice, even when it contains no product fields.
        session.Exec("UPDATE SemanticSchemaOptions SET offered=1 WHERE id=1 AND offered=0");
    }

    private static void RemoveDefinitions(Session session, CatalogConfigurationSnapshot before, CatalogConfigurationSnapshot target)
    {
        foreach (var id in Removed(before.UpdatePolicies, target.UpdatePolicies, row => row.Feed))
            session.Exec("DELETE FROM UpdatePolicies WHERE feed=$p0", id.ToString());
        foreach (var id in Removed(before.MappingProfiles.SelectMany(profile => profile.Revisions),
            target.MappingProfiles.SelectMany(profile => profile.Revisions), row => row.Revision.RevisionId))
            session.Exec("DELETE FROM MappingRevisions WHERE id=$p0", id.ToString());
        foreach (var id in Removed(before.MappingProfiles, target.MappingProfiles, profile => profile.Id))
            session.Exec("DELETE FROM MappingProfiles WHERE id=$p0", id.ToString());
        foreach (var id in Removed(before.Feeds.SelectMany(feed => feed.Sources), target.Feeds.SelectMany(feed => feed.Sources), source => source.Id))
            session.Exec("DELETE FROM FeedSources WHERE id=$p0", id.ToString());
        foreach (var id in Removed(before.Feeds, target.Feeds, feed => feed.Id))
            session.Exec("DELETE FROM Feeds WHERE id=$p0", id.ToString());
        foreach (var id in Removed(before.Groups, target.Groups, group => group.Id))
            session.Exec("DELETE FROM FeedGroups WHERE id=$p0", id.ToString());
        foreach (var id in Removed(before.Schema.Fields, target.Schema.Fields, field => field.Id))
            session.Exec("DELETE FROM SemanticSchemaFields WHERE id=$p0", id.ToString());
        foreach (var key in Removed(before.Categories, target.Categories, category => category.Key))
            session.Exec("DELETE FROM SemanticCategories WHERE key=$p0 AND builtin=0", key);
    }

    private static void WriteRestoreFeed(Session session, Feed feed, Feed? before, bool changed)
    {
        string id = feed.Id.ToString();
        long revision = before is null ? 1 : checked((long)session.One("SELECT revision FROM Feeds WHERE id=$p0", id)! + 1);
        session.Exec("""
            INSERT INTO Feeds(id,name,description,enabled,fallback,minutes,revision) VALUES($p0,$p1,$p2,$p3,$p4,$p5,$p6)
            ON CONFLICT(id) DO UPDATE SET name=excluded.name,description=excluded.description,enabled=excluded.enabled,
                fallback=excluded.fallback,minutes=excluded.minutes,revision=excluded.revision
            """, id, feed.Name, feed.Description, feed.Enabled, feed.Fallback, feed.UpdateIntervalMinutes, revision);
        if (!changed) return;
        if (before is null || !before.Groups.SequenceEqual(feed.Groups))
        {
            session.Exec("DELETE FROM FeedGroupMembers WHERE feed=$p0", id);
            foreach (var group in feed.Groups) session.Exec("INSERT INTO FeedGroupMembers VALUES($p0,$p1)", id, group.ToString());
        }
        if (before is not null && Pack(before.Sources) == Pack(feed.Sources)) return;
        session.Exec("UPDATE FeedSources SET priority=-1-priority WHERE feed=$p0", id);
        for (int position = 0; position < feed.Sources.Length; position++)
        {
            var source = feed.Sources[position];
            session.Exec("""
                INSERT INTO FeedSources VALUES($p0,$p1,$p2,$p3) ON CONFLICT(id) DO UPDATE SET
                    priority=excluded.priority,config=excluded.config WHERE FeedSources.feed=excluded.feed
                """, source.Id.ToString(), id, position, Pack(source));
        }
    }

    internal static void RetireRestoreGenerations(Session session, IEnumerable<Guid> generations)
    {
        foreach (Guid generation in generations)
        {
            session.Exec("UPDATE FeedGenerations SET state='Retired' WHERE id=$p0 AND state IN ('Active','Ready')", generation.ToString());
            if (!Equals(session.One("SELECT changes()"), 1L)) throw new InvalidDataException("CatalogRestoreGenerationChanged");
        }
    }

    private static IEnumerable<T> Changed<T, TKey>(IEnumerable<T> old, IEnumerable<T> target, Func<T, TKey> key) where TKey : notnull
    {
        var known = old.ToDictionary(key);
        return target.Where(row => !known.TryGetValue(key(row), out var prior) || Pack(prior) != Pack(row));
    }

    private static IEnumerable<TKey> Removed<T, TKey>(IEnumerable<T> old, IEnumerable<T> target, Func<T, TKey> key) =>
        old.Select(key).Except(target.Select(key));
}
