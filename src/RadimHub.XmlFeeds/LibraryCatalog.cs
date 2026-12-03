using RadimHub.XmlProcessing;

namespace RadimHub.XmlFeeds;

public sealed record LibraryFeed(Guid Id, string Name, bool Enabled, bool Fallback, Guid[] Groups, Source[] Sources,
    UpdatePolicy Policy, UpdateState? State, DateTimeOffset? LastChecked, DateTimeOffset? LastSuccessfulUpdate,
    Acquisition? Snapshot, string? SnapshotState, Guid? ActiveGeneration, long? ActiveRecords, bool IndexReady,
    FeedStructureAlert? StructureAlert=null)
{
    public ValueOverflowDiagnostic? LatestOverflow {get;init;}
    public ValueOverflowDiagnostic? ActiveOverflow {get;init;}
}
public sealed record FeedLibrary(FeedGroup[] Groups, LibraryFeed[] Feeds);
public sealed record FeedAcquisitionEntry(Guid Id, string Hash, DateTimeOffset Acquired, long Bytes, string? Availability)
{
    public long Sequence { get; init; }
}
public sealed record FeedStorage(int Generations, int Snapshots, long SnapshotBytes, int Pinned, int UnknownSnapshots);
public sealed record NamedUpdateAttempt(string FeedName, UpdateAttempt Attempt);

public sealed partial class FeedCatalog
{
    public IReadOnlyDictionary<Guid, string> ReadFeedNames() => Use(s =>
    {
        using var command = s.Command("SELECT id, name FROM Feeds");
        using var rows = command.ExecuteReader();
        var names = new Dictionary<Guid, string>();
        while (rows.Read()) names.Add(rows.GetGuid(0), rows.GetString(1));
        return names;
    }, false);

    /// <summary>Projects library metadata in one read transaction. Index bodies and XML files are outside this query.</summary>
    public FeedLibrary ReadLibrary(CancellationToken cancellation = default,bool includeStructureAlerts=false) => Use(s =>
    {
        var groups = Groups(s);
        var sources = new Dictionary<Guid, List<Source>>();
        var memberships = new Dictionary<Guid, List<Guid>>();
        var alerts=includeStructureAlerts?StructureAlerts(s,cancellation):null;
        using (var command = s.Command("SELECT feed, config FROM FeedSources ORDER BY feed, priority"))
        using (var rows = command.ExecuteReader())
        {
            while (rows.Read())
            {
                cancellation.ThrowIfCancellationRequested();
                Guid id = rows.GetGuid(0);
                if (!sources.TryGetValue(id, out var list)) sources.Add(id, list = []);
                list.Add(Decode<Source>(rows.GetString(1)));
            }
        }
        using (var command = s.Command("SELECT feed, grp FROM FeedGroupMembers ORDER BY feed, grp"))
        using (var rows = command.ExecuteReader())
        {
            while (rows.Read())
            {
                cancellation.ThrowIfCancellationRequested();
                Guid id = rows.GetGuid(0);
                if (!memberships.TryGetValue(id, out var list)) memberships.Add(id, list = []);
                list.Add(rows.GetGuid(1));
            }
        }
        using var query = s.Command("""
            SELECT f.id, f.name, f.enabled, f.revision, f.success, p.policy, a.result,
                   json_extract(a.report,'$.Revision'), g.id, g.hash, g.records, g.activated, b.state,
                   (SELECT json_extract(c.report,'$.CheckedAt') FROM UpdateAttempts c
                    WHERE c.feed=f.id AND json_extract(c.report,'$.CheckedAt') IS NOT NULL
                    ORDER BY c.started DESC LIMIT 1),
                   EXISTS(SELECT 1 FROM MappingRevisions m JOIN MappingProfiles mp ON mp.id=m.profile
                          WHERE m.id=json_extract(p.policy,'$.Definition.RevisionId') AND mp.feed=f.id
                            AND json_extract(m.definition,'$.Confirmed') IS NOT NULL),
                   (SELECT c.ended FROM UpdateAttempts c WHERE c.feed=f.id AND c.result IN ('Current','Unchanged')
                        AND json_extract(c.report,'$.Operation') <> $p0 ORDER BY c.started DESC LIMIT 1),
                   f.fallback, json_extract(a.report,'$.Overflow[0]'), json_extract(o.details,'$[0]')
            FROM Feeds f
            LEFT JOIN UpdatePolicies p ON p.feed=f.id
            LEFT JOIN UpdateAttempts a ON a.id=(
                SELECT id FROM UpdateAttempts WHERE feed=f.id ORDER BY started DESC LIMIT 1)
            LEFT JOIN FeedGenerations g ON g.feed=f.id AND g.state='Active'
            LEFT JOIN GenerationValueOverflow o ON o.g=g.g
            LEFT JOIN SnapshotFiles b ON b.hash=f.snapshot
            """, (int)UpdateOperation.Check);
        using var reader = query.ExecuteReader();
        var feeds = new List<LibraryFeed>();
        while (reader.Read())
        {
            cancellation.ThrowIfCancellationRequested();
            Guid id = reader.GetGuid(0);
            var snapshot = reader.IsDBNull(4) ? null : Decode<Acquisition>(reader.GetString(4));
            var policy = reader.IsDBNull(5) ? new UpdatePolicy(new(IndexMode.Structural)) : Decode<UpdatePolicy>(reader.GetString(5));
            bool valid = policy.Definition.Mode switch
            {
                IndexMode.Semantic => reader.GetBoolean(14),
                IndexMode.Selective => policy.Definition.Paths is { Length: > 0 },
                _ => true
            };
            UpdateState? state = reader.IsDBNull(6) ? snapshot is null ? null : UpdateState.PendingIndex
                : EffectiveUpdateState(Enum.Parse<UpdateState>(reader.GetString(6)), String(reader[9]), snapshot?.Hash,
                    reader.GetInt64(3), reader.IsDBNull(7) ? null : reader.GetInt64(7));
            feeds.Add(new(id, reader.GetString(1), reader.GetBoolean(2), reader.GetBoolean(16),
                memberships.GetValueOrDefault(id)?.ToArray() ?? [], sources.GetValueOrDefault(id)?.ToArray() ?? [],
                policy, state, DateAt(13), DateAt(15) ?? DateAt(11), snapshot, String(reader[12]),
                reader.IsDBNull(8) ? null : reader.GetGuid(8), reader.IsDBNull(10) ? null : reader.GetInt64(10), valid,
                alerts?.GetValueOrDefault(id))
            {
                LatestOverflow=String(reader[17]) is string latest?Decode<ValueOverflowDiagnostic>(latest):null,
                ActiveOverflow=String(reader[18]) is string active?Decode<ValueOverflowDiagnostic>(active):null
            });
            DateTimeOffset? DateAt(int index) => reader.IsDBNull(index) ? null : reader.GetDateTimeOffset(index);
        }
        return new FeedLibrary(groups, feeds.ToArray());
    }, false);

    public IReadOnlyList<FeedAcquisitionEntry> AcquisitionHistory(Guid feed, int limit = 80) =>
        AcquisitionHistory(feed, long.MaxValue, limit);

    public IReadOnlyList<FeedAcquisitionEntry> AcquisitionHistory(Guid feed, long before, int limit)
    {
        if (limit is < 1 or > 256) throw new ArgumentOutOfRangeException(nameof(limit));
        return Use(s =>
        {
            using var command = s.Command("""
                SELECT a.id, a.hash, a.acquired, n.bytes, b.state, a.sequence
                FROM FeedAcquisitions a JOIN Snapshots n ON n.hash=a.hash
                LEFT JOIN SnapshotFiles b ON b.hash=a.hash
                WHERE a.feed=$p0 AND a.sequence<$p1 ORDER BY a.sequence DESC LIMIT $p2
                """, feed.ToString(), before, limit);
            using var rows = command.ExecuteReader();
            var entries = new List<FeedAcquisitionEntry>();
            while (rows.Read()) entries.Add(new(rows.GetGuid(0), rows.GetString(1), rows.GetDateTimeOffset(2),
                rows.GetInt64(3), String(rows[4])) { Sequence = rows.GetInt64(5) });
            return entries;
        }, false);
    }

    public FeedStorage ReadStorage(Guid feed) => Use(s =>
    {
        string id = feed.ToString();
        int generations = (int)(long)s.One("SELECT count(*) FROM FeedGenerations WHERE feed=$p0 AND state!='Deleted'", id)!;
        int pins = (int)(long)s.One("""
            SELECT count(*) FROM FeedGenerations g WHERE feed=$p0
            AND EXISTS(SELECT 1 FROM GenerationPins pin WHERE pin.g=g.g AND pin.expires>unixepoch())
            """, id)!;
        using var command = s.Command("""
            WITH hashes AS (SELECT DISTINCT hash FROM FeedAcquisitions WHERE feed=$p0
                            UNION SELECT snapshot FROM Feeds WHERE id=$p0 AND snapshot IS NOT NULL)
            SELECT count(*) FILTER (WHERE b.state='Available'),
                   coalesce(sum(n.bytes) FILTER (WHERE b.state='Available'),0),
                   count(*) FILTER (WHERE b.state IS NULL)
            FROM hashes h JOIN Snapshots n ON n.hash=h.hash LEFT JOIN SnapshotFiles b ON b.hash=h.hash
            """, id);
        using var rows = command.ExecuteReader();
        rows.Read();
        return new FeedStorage(generations, rows.GetInt32(0), rows.GetInt64(1), pins, rows.GetInt32(2));
    }, false);

    public IReadOnlyList<NamedUpdateAttempt> RecentUpdates(int limit = 60)
    {
        if (limit is < 1 or > 256) throw new ArgumentOutOfRangeException(nameof(limit));
        return Use(s =>
        {
            using var command = s.Command("""
                SELECT f.name, a.report FROM UpdateAttempts a JOIN Feeds f ON f.id=a.feed
                WHERE a.ended IS NOT NULL ORDER BY a.ended DESC, a.id LIMIT $p0
                """, limit);
            using var rows = command.ExecuteReader();
            var entries = new List<NamedUpdateAttempt>();
            while (rows.Read()) entries.Add(new(rows.GetString(0), Decode<UpdateAttempt>(rows.GetString(1))));
            return entries;
        }, false);
    }

    /// <summary>Saves a reviewed editor draft and policy in the same transaction.</summary>
    public void ConfigureFeed(Feed feed, UpdatePolicy policy, long? expectedRevision,
        IReadOnlyDictionary<Guid, SourceSecret>? secrets = null)
    {
        SecretVault? vault = null;
        var created = new List<Guid>();
        try
        {
            Use(s =>
            {
                long? current = s.One("SELECT revision FROM Feeds WHERE id=$p0", feed.Id.ToString()) as long?;
                if (current != expectedRevision) throw new InvalidOperationException("DefinitionChanged");
                if (policy.Definition.Mode == IndexMode.Semantic &&
                    (policy.Definition.RevisionId is not Guid id || Revision(s, id).Confirmed is null))
                    throw new InvalidOperationException("ConfirmedMappingRequired");
                var previous = current is null ? new Dictionary<Guid, Source>() : Read(s, feed.Id).Definition.Sources.ToDictionary(source => source.Id);
                Source PrepareSource(Source source)
                {
                    if (secrets?.TryGetValue(source.Id, out var secret) == true)
                    {
                        vault ??= new SecretVault(this);
                        Guid key = vault.Store(secret);
                        created.Add(key);
                        source = source with { SecretId = key };
                    }
                    // This entry point receives a reviewed local editor draft. Import goes through Save(importing: true).
                    bool sensitive = NeedsApproval(source) || source.TrustedAddresses is { Length: > 0 } ||
                        (source.Kind == SourceKind.Http && Uri.TryCreate(source.Location, UriKind.Absolute, out var address) &&
                            (address.IsLoopback || System.Net.IPAddress.TryParse(address.IdnHost, out var ip) && !HttpSource.IsPublic(ip)));
                    bool changed = !previous.TryGetValue(source.Id, out var old) ||
                        Pack(old with { ApprovalRequired = false }) != Pack(source with { ApprovalRequired = false });
                    return source with { ApprovalRequired = source.ApprovalRequired || (sensitive && changed) };
                }
                Save(s, feed with { Sources = feed.Sources.Select(PrepareSource).ToArray() });
                StorePolicy(s, feed.Id, policy);
                return true;
            });
        }
        catch
        {
            foreach (Guid id in created)
            {
                try
                {
                    if (!Use(s => s.One("SELECT 1 FROM FeedSources WHERE lower(json_extract(config,'$.SecretId'))=$p0 LIMIT 1",
                        id.ToString()) is not null, false)) vault!.RemoveUnreferenced(id);
                }
                catch (Exception error) when (error is IOException or UnauthorizedAccessException or Microsoft.Data.Sqlite.SqliteException)
                { System.Diagnostics.Debug.WriteLine("Could not clean up an unreferenced encrypted envelope."); }
            }
            throw;
        }
    }

    internal void RemoveRegistration(Guid feed, long reviewedRevision) => Use(s =>
    {
        string id = feed.ToString();
        if (!Equals(s.One("SELECT revision FROM Feeds WHERE id=$p0", id), reviewedRevision))
            throw new InvalidOperationException("DefinitionChanged");
        if (s.One("SELECT 1 FROM FeedGenerations WHERE feed=$p0 AND state!='Deleted' LIMIT 1", id) is not null)
            throw new InvalidOperationException("RegistrationHasGenerations");
        RemoveRegistration(s, id);
        return true;
    });
}
