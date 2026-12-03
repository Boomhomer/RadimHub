using Microsoft.Data.Sqlite;

namespace RadimHub.XmlFeeds;

public sealed record RecentFeedUpdate(string FeedName, UpdateState State, DateTimeOffset Ended)
{
    public Guid FeedId { get; init; }
    public bool HasWarnings { get; init; }
}
public sealed record StructureOverview(long Feeds,long Unreviewed,long Critical);
public sealed record FeedOverview(int Registered, int Active, int Current, int Stale,
    IReadOnlyList<RecentFeedUpdate> Recent, StructureOverview? Structure=null);

public sealed partial class FeedCatalog
{
    /// <summary>Reads feed and update metadata in one snapshot, without opening index storage.</summary>
    public FeedOverview ReadOverview(CancellationToken cancellation = default) => Use(session =>
    {
        cancellation.ThrowIfCancellationRequested();
        SQLitePCL.raw.sqlite3_progress_handler(session.Db.Handle, 2048, _ => cancellation.IsCancellationRequested ? 1 : 0, null);
        try
        {
            int registered = 0, active = 0, current = 0, stale = 0;
            using (var command = session.Command("""
                SELECT g.hash, json_extract(f.success,'$.Hash'), f.revision,
                       json_extract(a.report,'$.Revision'), a.result
                FROM Feeds f
                LEFT JOIN FeedGenerations g ON g.feed=f.id AND g.state='Active'
                LEFT JOIN UpdateAttempts a ON a.id=(
                    SELECT id FROM UpdateAttempts WHERE feed=f.id ORDER BY started DESC LIMIT 1)
                """))
            using (var rows = command.ExecuteReader())
            {
                while (rows.Read())
                {
                    registered++;
                    string? activeHash = String(rows[0]);
                    if (activeHash is not null) active++;
                    UpdateState result = rows.IsDBNull(4) ? UpdateState.PendingIndex : Enum.Parse<UpdateState>(rows.GetString(4));
                    UpdateState state = EffectiveUpdateState(result, activeHash, String(rows[1]), rows.GetInt64(2),
                        rows.IsDBNull(3) ? null : rows.GetInt64(3));
                    if (state is UpdateState.Current or UpdateState.Unchanged) current++;
                    if (state == UpdateState.Stale) stale++;
                }
            }

            // The index on (feed, started) finds the latest finished attempt for each feed,
            // even if newer attempts are queued or running. Only the newest eight are returned.
            using var recent = session.Command("""
                SELECT f.name, a.result, a.ended, f.id,
                    a.result IN ('Current','Unchanged') AND json_extract(a.report,'$.Overflow[0]') IS NOT NULL
                FROM Feeds f
                JOIN UpdateAttempts a ON a.id=(
                    SELECT id FROM UpdateAttempts WHERE feed=f.id AND ended IS NOT NULL ORDER BY started DESC LIMIT 1)
                ORDER BY julianday(a.ended) DESC, a.id LIMIT 8
                """);
            using var reader = recent.ExecuteReader();
            var updates = new List<RecentFeedUpdate>();
            while (reader.Read())
                updates.Add(new(reader.GetString(0), Enum.Parse<UpdateState>(reader.GetString(1)), reader.GetDateTimeOffset(2))
                    { FeedId = reader.GetGuid(3), HasWarnings = reader.GetBoolean(4) });
            reader.Close();
            using var monitor=session.Command("""
                SELECT count(DISTINCT feed),count(*),count(*) FILTER(WHERE importance=3)
                FROM StructureMonitorEvents WHERE reviewed IS NULL
                """);
            using var counts=monitor.ExecuteReader();
            counts.Read();
            return new FeedOverview(registered, active, current, stale, updates.AsReadOnly(),
                new(counts.GetInt64(0),counts.GetInt64(1),counts.GetInt64(2)));
        }
        catch (SqliteException) when (cancellation.IsCancellationRequested)
        { throw new OperationCanceledException(cancellation); }
        finally { SQLitePCL.raw.sqlite3_progress_handler(session.Db.Handle, 0, null, null); }
    }, false);
}
