using System.Text.Json.Serialization;

namespace RadimHub.XmlFeeds;

/// <summary>
/// Local requirement of a restore that the catalog keeps until a local operation releases it (SPB-07D.4.4.1). Mirrors the
/// requirement kinds of the restore plan; the item is a feed, a source or a mapping revision as noted.
/// </summary>
internal enum RestoreSuspensionKind
{
    /// <summary>Source: waits for local completion and approval; the whole feed stops, without fallback.</summary>
    SourceCompletion,
    /// <summary>Feed: earlier success, validators and evidence are kept as history but are not current evidence.</summary>
    FeedEvidence,
    /// <summary>Mapping revision: waits for its local confirmation.</summary>
    RevisionConfirmation,
    /// <summary>Mapping revision: its confirmation and evidence are kept but not used until a local check.</summary>
    EvidenceVerification,
    /// <summary>Feed: the update policy is not active locally.</summary>
    PolicyActivation
}

/// <summary>Why a generation is invalidated and protected; mirrors the invalidation reasons of the restore plan.</summary>
internal enum GenerationProtectionReason { Source, Mapping, RecordKeys, IndexDefinition }

internal sealed record RestoreSuspension(RestoreSuspensionKind Kind, Guid Item, Guid Operation);
internal sealed record GenerationProtection(Guid Generation, GenerationProtectionReason Reason, Guid Operation);
internal sealed record ProtectedSnapshot(GenerationProtection Protection, string Hash);

/// <summary>The local restore state of a v15 catalog in a fixed order. Empty for v14.</summary>
internal sealed record CatalogLocalState(RestoreSuspension[] Suspensions, GenerationProtection[] Protections)
{
    internal static readonly CatalogLocalState Empty = new([], []);
    internal bool IsEmpty => Suspensions.Length == 0 && Protections.Length == 0;
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public ProtectedSnapshot[]? Snapshots { get; init; }
}

public sealed partial class FeedCatalog
{
    private const int LocalStateRows = 100_000;

    /// <summary>
    /// Feeds that no automatic or derived work may touch: a suspension of the feed itself, of one of its sources or of a
    /// revision of its mapping profiles. Fail-closed: a suspended revision stops the whole feed. Valid only for v15.
    /// </summary>
    internal const string SuspendedFeedsSql = """
        SELECT item FROM RestoreSuspensions WHERE kind IN ('FeedEvidence','PolicyActivation')
        UNION SELECT f.feed FROM RestoreSuspensions r JOIN FeedSources f ON f.id=r.item WHERE r.kind='SourceCompletion'
        UNION SELECT p.feed FROM RestoreSuspensions r JOIN MappingRevisions m ON m.id=r.item JOIN MappingProfiles p ON p.id=m.profile
            WHERE r.kind IN ('RevisionConfirmation','EvidenceVerification')
        """;

    /// <summary>
    /// Generation keys (<c>g</c>) that maintenance must keep: every protected generation and every generation whose bodies a
    /// protected generation shares (its origins). Valid only for v15.
    /// </summary>
    internal const string ProtectedGenerationsSql = """
        SELECT f.g FROM FeedGenerations f WHERE f.id IN (SELECT generation FROM GenerationProtections)
        UNION SELECT o.origin FROM GenerationOrigins o JOIN FeedGenerations f ON f.g=o.g
            WHERE f.id IN (SELECT generation FROM GenerationProtections)
        """;

    private static bool HasRestoreState(Session s) => s.Schema == MarkerSchema;
    private static bool HasProtectedSnapshots(Session s) => HasRestoreState(s) &&
        s.One("SELECT 1 FROM sqlite_schema WHERE name='GenerationProtectedSnapshots' AND type='table'") is not null;

    /// <summary>A SQL condition that excludes protected generations by the column holding <c>g</c>; true on v14.</summary>
    internal static string NotProtected(Session s, string column) =>
        HasRestoreState(s) ? $"{column} NOT IN ({ProtectedGenerationsSql})" : "1";

    /// <summary>A SQL condition that excludes suspended feeds by the column holding the feed ID; true on v14.</summary>
    internal static string NotSuspended(Session s, string column) =>
        HasRestoreState(s) ? $"{column} NOT IN ({SuspendedFeedsSql})" : "1";

    internal static bool IsSuspended(Session s, Guid feed) =>
        HasRestoreState(s) && s.One($"SELECT 1 WHERE $p0 IN ({SuspendedFeedsSql})", feed.ToString()) is not null;

    /// <summary>
    /// Whether the generation itself is invalidated: it is never activated, shown as the current index of the new
    /// configuration or reused. Its origins are only kept by maintenance (<see cref="ProtectedGenerationsSql"/>).
    /// </summary>
    internal static bool IsProtected(Session s, Guid generation) =>
        HasRestoreState(s) && s.One("SELECT 1 FROM GenerationProtections WHERE generation=$p0", generation.ToString()) is not null;

    /// <summary>Whether a suspension of this kind names the item directly.</summary>
    internal static bool HasSuspension(Session s, Guid item, RestoreSuspensionKind kind) =>
        HasRestoreState(s) && s.One("SELECT 1 FROM RestoreSuspensions WHERE kind=$p0 AND item=$p1 LIMIT 1",
            kind.ToString(), item.ToString()) is not null;

    /// <summary>Refuses work on a suspended feed in the caller's transaction (before a job runs and before its result is published).</summary>
    internal static void RequireActive(Session s, Guid feed)
    {
        if (IsSuspended(s, feed)) throw new InvalidOperationException("RestoreSuspended");
    }

    internal bool IsFeedSuspended(Guid feed) => Use(s => IsSuspended(s, feed), false);
    internal bool IsGenerationProtected(Guid generation) => Use(s => IsProtected(s, generation), false);
    internal CatalogLocalState ReadLocalState() => Use(ReadLocalState, false);

    /// <summary>Reads the local restore state in the caller's transaction, ordered for a deterministic revision.</summary>
    internal static CatalogLocalState ReadLocalState(Session s)
    {
        if (!HasRestoreState(s)) return CatalogLocalState.Empty;
        CheckLocalStateBudget(s);
        var suspensions = new List<RestoreSuspension>();
        using (var c = s.Command("SELECT kind,item,operation FROM RestoreSuspensions ORDER BY kind,item,operation"))
        using (var r = c.ExecuteReader())
            while (r.Read())
                suspensions.Add(new(Enum.Parse<RestoreSuspensionKind>(r.GetString(0)), Guid.ParseExact(r.GetString(1), "D"),
                    Guid.ParseExact(r.GetString(2), "N")));
        var protections = new List<GenerationProtection>();
        using (var c = s.Command("SELECT generation,reason,operation FROM GenerationProtections ORDER BY generation,reason,operation"))
        using (var r = c.ExecuteReader())
            while (r.Read())
                protections.Add(new(Guid.ParseExact(r.GetString(0), "D"), Enum.Parse<GenerationProtectionReason>(r.GetString(1)),
                    Guid.ParseExact(r.GetString(2), "N")));
        var snapshots = new List<ProtectedSnapshot>();
        if (HasProtectedSnapshots(s))
        {
            using var c = s.Command("SELECT generation,reason,operation,hash FROM GenerationProtectedSnapshots ORDER BY generation,reason,operation,hash");
            using var r = c.ExecuteReader();
            while (r.Read())
                snapshots.Add(new(new(Guid.ParseExact(r.GetString(0), "D"), Enum.Parse<GenerationProtectionReason>(r.GetString(1)),
                    Guid.ParseExact(r.GetString(2), "N")), r.GetString(3)));
        }
        return new([.. suspensions], [.. protections]) { Snapshots = snapshots.Count == 0 ? null : [.. snapshots] };
    }

    private static void CheckLocalStateBudget(Session s)
    {
        const string rows = "SELECT (SELECT count(*) FROM RestoreSuspensions)+(SELECT count(*) FROM GenerationProtections)";
        string snapshots = HasProtectedSnapshots(s) ? "+(SELECT count(*) FROM GenerationProtectedSnapshots)" : "";
        if ((long)s.One(rows + snapshots)! > LocalStateRows)
            throw new InvalidDataException("CatalogLocalStateBudget");
    }

    /// <summary>
    /// Writes restore state rows in the caller's transaction of the identified <paramref name="operation"/> (the restore
    /// application of D4.4.3 uses it inside its own transaction). Every item must exist; a protected generation must be
    /// current or historical (Ready, Active or Retired). A row that already exists is refused.
    /// </summary>
    internal static void WriteLocalState(Session s, Guid operation, IEnumerable<RestoreSuspension> suspensions,
        IEnumerable<GenerationProtection> protections, IReadOnlyList<ProtectedSnapshot>? snapshots = null)
    {
        if (!HasRestoreState(s) || s.Operation != operation || operation == Guid.Empty)
            throw new InvalidOperationException("CatalogMarkerUnavailable");
        foreach (var suspension in suspensions)
        {
            if (suspension.Operation != operation || !Enum.IsDefined(suspension.Kind)) throw new ArgumentException("RestoreState");
            string exists = suspension.Kind switch
            {
                RestoreSuspensionKind.SourceCompletion => "SELECT 1 FROM FeedSources WHERE id=$p0",
                RestoreSuspensionKind.FeedEvidence or RestoreSuspensionKind.PolicyActivation => "SELECT 1 FROM Feeds WHERE id=$p0",
                _ => "SELECT 1 FROM MappingRevisions WHERE id=$p0"
            };
            if (s.One(exists, suspension.Item.ToString()) is null) throw new InvalidOperationException("RestoreStateItem");
            s.Exec("INSERT INTO RestoreSuspensions VALUES($p0,$p1,$p2)", suspension.Kind.ToString(), suspension.Item.ToString(),
                operation.ToString("N"));
        }
        foreach (var protection in protections)
        {
            if (protection.Operation != operation || !Enum.IsDefined(protection.Reason)) throw new ArgumentException("RestoreState");
            if (s.One("SELECT 1 FROM FeedGenerations WHERE id=$p0 AND state IN ('Ready','Active','Retired')",
                    protection.Generation.ToString()) is null)
                throw new InvalidOperationException("RestoreStateItem");
            s.Exec("INSERT INTO GenerationProtections VALUES($p0,$p1,$p2)", protection.Generation.ToString(),
                protection.Reason.ToString(), operation.ToString("N"));
        }
        if (snapshots is { Count: > 0 })
        {
            if (!HasProtectedSnapshots(s)) s.Exec(ProtectedSnapshotTable);
            foreach (var snapshot in snapshots)
            {
                var protection = snapshot.Protection;
                if (protection.Operation != operation) throw new ArgumentException("RestoreState");
                s.Exec("INSERT INTO GenerationProtectedSnapshots VALUES($p0,$p1,$p2,$p3)", protection.Generation.ToString(),
                    protection.Reason.ToString(), operation.ToString("N"), snapshot.Hash);
            }
        }
        CheckLocalStateBudget(s);
    }

    /// <summary>Writes restore state as its own identified operation. Internal API (tests now, the restore later).</summary>
    internal void AddLocalState(Guid operation, IEnumerable<RestoreSuspension> suspensions, IEnumerable<GenerationProtection> protections) =>
        Use(operation, s =>
        {
            WriteLocalState(s, operation, suspensions, protections);
            return true;
        });

    /// <summary>
    /// Explicit local release of exactly one suspension row (approved internal API; the user operation follows in D5 or
    /// SPB-07E). Other operations and kinds on the same item stay. Nothing releases state automatically.
    /// </summary>
    internal void ReleaseSuspension(RestoreSuspension suspension) => Use(s =>
    {
        if (!HasRestoreState(s)) throw new InvalidOperationException("CatalogMarkerUnavailable");
        s.Exec("DELETE FROM RestoreSuspensions WHERE kind=$p0 AND item=$p1 AND operation=$p2", suspension.Kind.ToString(),
            suspension.Item.ToString(), suspension.Operation.ToString("N"));
        if (!Equals(s.One("SELECT changes()"), 1L)) throw new InvalidOperationException("RestoreStateMissing");
        return true;
    });

    /// <summary>Explicit local release of one protection reason of one operation; the other reasons keep the generation protected.</summary>
    internal void ReleaseProtection(GenerationProtection protection) => Use(s =>
    {
        if (!HasRestoreState(s)) throw new InvalidOperationException("CatalogMarkerUnavailable");
        s.Exec("DELETE FROM GenerationProtections WHERE generation=$p0 AND reason=$p1 AND operation=$p2",
            protection.Generation.ToString(), protection.Reason.ToString(), protection.Operation.ToString("N"));
        if (!Equals(s.One("SELECT changes()"), 1L)) throw new InvalidOperationException("RestoreStateMissing");
        return true;
    });
}
