using System.Diagnostics;
using Microsoft.Data.Sqlite;
using System.Text.Json;

namespace RadimHub.XmlFeeds;

internal sealed class Session : IDisposable
{
    internal readonly SqliteConnection Db;
    internal SqliteTransaction? Tx;
    // SPB-07E.2: a session of a live module catalog enters the shared writer gate for each writing transaction, before
    // the SQLite lock, and leaves it when the transaction ends. Restore, copy and backup sessions have no writer.
    private readonly Func<IDisposable>? writer;
    private IDisposable? lease;
    internal Session(string connection,Action? opened=null,int? timeout=null,Func<IDisposable>? writer=null)
    {
        this.writer = writer;
        Db = new(connection);
        if(timeout is int seconds) Db.DefaultTimeout=seconds;
        try
        {
            Db.Open();
            opened?.Invoke();
            Exec("PRAGMA synchronous=FULL; PRAGMA trusted_schema=OFF");
        }
        catch { Db.Dispose(); throw; }
    }
    internal SqliteCommand Command(string sql, params object?[] args)
    {
        var c = Db.CreateCommand();
        c.Transaction = Tx;
        c.CommandText = sql;
        for (int i = 0; i < args.Length; i++) c.Parameters.AddWithValue("$p" + i, args[i] ?? DBNull.Value);
        return c;
    }
    /// <summary>
    /// Lets <paramref name="cancellation"/> interrupt the statement this session runs (sqlite3_interrupt) until the returned
    /// registration is disposed, which must happen before the session closes. Only for read-only checks: an interrupted
    /// statement fails and the caller's transaction is then rolled back by its owner.
    /// </summary>
    internal CancellationTokenRegistration InterruptOn(CancellationToken cancellation) =>
        cancellation.Register(static connection => SQLitePCL.raw.sqlite3_interrupt(((SqliteConnection)connection!).Handle), Db);
    internal object? One(string sql, params object?[] args) { using var c = Command(sql,args); return c.ExecuteScalar(); }
    internal void Exec(string sql, params object?[] args) { using var c = Command(sql,args); c.ExecuteNonQuery(); }
    internal List<string> Strings(string sql, params object?[] args)
    {
        using var c = Command(sql,args);
        using var r = c.ExecuteReader();
        var list = new List<string>();
        while (r.Read()) list.Add(r.GetString(0));
        return list;
    }

    // Common commit (SPB-07D.4.2). Every transaction of the catalog starts with Begin and ends with Commit, so a
    // transaction that changes rows other than generation pins advances the transactional marker of schema v15
    // in the same transaction as its data. A rollback discards both.
    private long startChanges, pinChanges, startSchema;
    internal Guid? Operation;
    /// <summary>Schema of the catalog read at the start of the current transaction.</summary>
    internal long Schema => Tx != null ? startSchema : throw new InvalidOperationException("CatalogTransactionMissing");
    internal SqliteTransaction Begin(bool write = true, Guid? operation = null)
    {
        if (Tx != null) throw new InvalidOperationException("CatalogTransactionActive");
        if (write && writer != null) lease = writer() ?? throw new InvalidOperationException("CatalogWriterGate");
        try { Tx = Db.BeginTransaction(deferred: !write); }
        catch { Release(); throw; }
        try
        {
            Operation = operation;
            pinChanges = 0;
            startSchema = (long)One("PRAGMA user_version")!;
            startChanges = TotalChanges();
            if (operation != null && startSchema < FeedCatalog.MarkerSchema)
                throw new InvalidOperationException("CatalogMarkerUnavailable");
            return Tx;
        }
        catch { Abort(); throw; }
    }
    /// <summary>Runs a statement that only writes GenerationPins. Its changes do not advance the marker.</summary>
    internal int PinExec(string sql, params object?[] args)
    {
        using var c = Command(sql,args);
        long before = TotalChanges();
        int rows = c.ExecuteNonQuery();
        pinChanges += TotalChanges() - before;
        return rows;
    }
    internal void Commit() => Complete(static () => true, trial:false);

    /// <summary>Exposes the final stamped state before publication, including to a trial that always rolls back.</summary>
    internal T Complete<T>(Func<T> verify, bool trial, (long Sequence, string? Operation)? rollbackMarker = null)
    {
        var tx = Tx ?? throw new InvalidOperationException("CatalogTransactionMissing");
        if (rollbackMarker is { } marker)
        {
            if (startSchema != FeedCatalog.MarkerSchema || Operation is not null || trial)
                throw new InvalidOperationException("CatalogRollbackMarkerContext");
            Exec("UPDATE CatalogMarker SET sequence=$p0,operation=$p1 WHERE id=1", marker.Sequence, marker.Operation);
        }
        else if (startSchema >= FeedCatalog.MarkerSchema && (Operation != null || TotalChanges() - startChanges - pinChanges > 0))
            FeedCatalog.AdvanceMarker(this, Operation);
        T result = verify();
        if (trial)
        {
            Abort();
            return result;
        }
        tx.Commit();
        tx.Dispose();
        Tx = null;
        Operation = null;
        Release();
        return result;
    }
    /// <summary>Rolls back the open transaction, if any.</summary>
    internal void Abort()
    {
        Tx?.Dispose();
        Tx = null;
        Operation = null;
        Release();
    }
    private void Release()
    {
        var held = lease;
        lease = null;
        held?.Dispose();
    }
    private long TotalChanges() => (long)One("SELECT total_changes()")!;
    public void Dispose()
    {
        try { Tx?.Dispose(); }
        finally
        {
            try { Db.Dispose(); }
            finally { Release(); }
        }
    }
}

internal sealed record Validator(string Hash, string Endpoint, string? Tag, DateTimeOffset? Modified);

public sealed record CatalogOpenTimings(TimeSpan Paths,TimeSpan Open,TimeSpan ConnectionSettings,TimeSpan Schema,
    TimeSpan QuickCheck,TimeSpan ForeignKeyCheck,TimeSpan CommitAndWal);

/// <summary>
/// A step of opening the catalog, reported when it starts (SPB-07D.5.3). The five steps of the v14 to v15 migration go
/// from <see cref="CheckingSource"/> to <see cref="VerifyingMigration"/>; before its commit the catalog is unchanged.
/// </summary>
internal enum CatalogOpenPhase { Verifying, Initializing, CheckingSource, Copying, VerifyingCopy, Migrating, VerifyingMigration, Recovering, Maintaining }

/// <summary>The current step of opening; <see cref="Total"/> counts the feeds of <see cref="CatalogOpenPhase.Maintaining"/>.</summary>
internal readonly record struct CatalogOpenProgress(CatalogOpenPhase Phase, int Done = 0, int Total = 0);

public sealed partial class FeedCatalog
{
    internal readonly string Root;
    private readonly string connection;
    // The writer gate of the live module (SPB-07E.2), the same one the migration enters; null keeps the catalog ungated.
    private readonly Func<IDisposable>? writer;
    private const int ApplicationId = 0x52484642;
    public CatalogOpenTimings OpenTimings {get;}
    /// <summary>The verified protective copy written by the v14 to v15 migration during this open, if any.</summary>
    internal string? ProtectiveCopy {get;}
    internal string DatabasePath {get;}
    public FeedCatalog(string dataDirectory) : this(dataDirectory,null) {}

    /// <summary>
    /// Opens the catalog. A catalog at a supported current schema (v14, or v15 with a valid marker) is only verified in a
    /// deferred transaction and nothing is written. A new or older catalog is initialized in a writing transaction. Without
    /// <paramref name="upgrade"/> the catalog stays at v14 (SPB-07D.4.2: v15 is not activated in a release); with it a v14
    /// catalog migrates to v15 under the writer gate after a verified protective copy, and a new catalog starts at v15.
    /// With <paramref name="verifyOnly"/> a catalog that needs any initialization is refused instead of written.
    /// <paramref name="phase"/> learns each step as it starts. <paramref name="cancellation"/> interrupts the read-only
    /// checks and is honoured between steps; once the migration commits, the open is no longer cancelled by it, and a
    /// cancelled open leaves the catalog as it was.
    /// </summary>
    internal FeedCatalog(string dataDirectory,CatalogUpgrade? upgrade,bool verifyOnly=false,Action<CatalogOpenPhase>? phase=null,
        CancellationToken cancellation=default)
    {
        cancellation.ThrowIfCancellationRequested();
        writer=upgrade?.EnterWriter;
        var watch=Stopwatch.StartNew();
        TimeSpan Lap() {var value=watch.Elapsed;watch.Restart();return value;}
        if (!Path.IsPathFullyQualified(dataDirectory)) throw new ArgumentException("Absolute data root required");
        Root = Path.GetFullPath(dataDirectory);
        if (Paths.Network(Root) || new DriveInfo(Path.GetPathRoot(Root)!).DriveType != DriveType.Fixed)
            throw new IOException("LocalFixedVolumeRequired");
        var path = Path.Combine(Paths.DirectoryUnder(Root,"library"),"feed.db");
        foreach (var suffix in new[] { "", "-wal", "-shm" }) Paths.CheckLinks(path + suffix);
        DatabasePath = path;
        connection = new SqliteConnectionStringBuilder { DataSource = path, ForeignKeys = true, Pooling = false }.ToString();
        var paths=Lap();
        TimeSpan open=default;
        using var s = new Session(connection,()=>open=Lap());
        var settings=Lap();
        TimeSpan schema=default,quick=default,foreignKeys=default;
        bool initialized=false;
        long version=Inspect(s);
        if (version<LegacySchema)
        {
            // Writing initialization of a new or older catalog (unchanged up to v14): gate, then the SQLite transaction.
            if (verifyOnly) throw new InvalidDataException("CatalogMigrationRequired");
            phase?.Invoke(CatalogOpenPhase.Initializing);
            using (upgrade?.EnterWriter())
            {
                s.Begin();
                try
                {
                    version=Inspect(s,inTransaction:true);
                    if (version<LegacySchema)
                    {
                        bool created=version==0;
                        Initialize(s,version);
                        if (created && upgrade!=null) CreateMarker(s);
                    }
                    schema=Lap();
                    Check(s);
                    quick=Lap();
                    ForeignKeys(s);
                    foreignKeys=Lap();
                    s.Commit();
                }
                catch
                {
                    // Roll back before the gate is released.
                    s.Abort();
                    throw;
                }
            }
            initialized=true;
            version=Inspect(s);
        }
        if (upgrade!=null && version==LegacySchema)
        {
            if (verifyOnly) throw new InvalidDataException("CatalogMigrationRequired");
            ProtectiveCopy=Upgrade(s,upgrade,phase,cancellation);
            schema=Lap();
        }
        else if (!initialized)
        {
            // Verification-only open: a deferred transaction never takes the write lock and writes nothing. Cancelling
            // interrupts the checks, which only read.
            phase?.Invoke(CatalogOpenPhase.Verifying);
            s.Begin(write:false);
            try
            {
                Inspect(s,inTransaction:true);
                schema=Lap();
                using (s.InterruptOn(cancellation))
                {
                    Check(s);
                    quick=Lap();
                    ForeignKeys(s);
                    foreignKeys=Lap();
                }
                cancellation.ThrowIfCancellationRequested();
                s.Commit();
            }
            catch (Exception error) when (error is not OperationCanceledException && cancellation.IsCancellationRequested)
            {
                // An interrupted check proves nothing about the catalog: it is reported as cancelled, never as damaged.
                s.Abort();
                throw new OperationCanceledException("CatalogOpenCancelled",error,cancellation);
            }
            catch
            {
                s.Abort();
                throw;
            }
        }
        if (!Equals(s.One("PRAGMA journal_mode"),"wal"))
        {
            if (verifyOnly) throw new InvalidDataException("CatalogMigrationRequired");
            if (!Equals(s.One("PRAGMA journal_mode=WAL"),"wal")) throw new IOException("WalUnavailable");
        }
        OpenTimings=new(paths,open,settings,schema,quick,foreignKeys,Lap());
    }

    /// <summary>Verifies an existing catalog at a supported current schema without any write.</summary>
    internal static void Verify(string dataDirectory) => _ = new FeedCatalog(dataDirectory,null,verifyOnly:true);

    private static void Check(Session s)
    {
        if (!Equals(s.One("PRAGMA quick_check"),"ok")) throw new InvalidDataException("DamagedCatalog");
    }
    private static void ForeignKeys(Session s)
    {
        if (s.One("PRAGMA foreign_key_check") != null) throw new InvalidDataException("DamagedCatalog");
    }

    /// <summary>
    /// Reads the identity of the catalog: 0 for an empty database, otherwise its schema. Refuses a foreign database, an
    /// unknown schema and a v15 catalog without a valid marker. Without <paramref name="inTransaction"/> it runs in its
    /// own deferred transaction.
    /// </summary>
    private static long Inspect(Session s,bool inTransaction=false)
    {
        if (!inTransaction) s.Begin(write:false);
        long version = (long)s.One("PRAGMA user_version")!;
        long app = (long)s.One("PRAGMA application_id")!;
        if (version == 0 && app == 0 && (long)s.One("SELECT count(*) FROM sqlite_master")! == 0) version=0;
        else if (version is <1 or >MarkerSchema || app != ApplicationId) throw new InvalidDataException("UnknownCatalog");
        else if (version==MarkerSchema) ReadMarker(s);
        if (!inTransaction) s.Commit();
        return version;
    }

    private static void Initialize(Session s,long version)
    {
        if (version == 0)
        {
            s.Exec("""
                CREATE TABLE Snapshots(hash TEXT PRIMARY KEY,bytes INTEGER NOT NULL);
                CREATE TABLE Feeds(id TEXT PRIMARY KEY,name TEXT NOT NULL,description TEXT,enabled INTEGER NOT NULL,
                  fallback INTEGER NOT NULL,minutes INTEGER,revision INTEGER NOT NULL,success TEXT,
                  snapshot TEXT REFERENCES Snapshots(hash),attempt TEXT,outcome TEXT);
                CREATE TABLE FeedGroups(id TEXT PRIMARY KEY,name TEXT NOT NULL);
                CREATE TABLE FeedGroupMembers(feed TEXT REFERENCES Feeds ON DELETE CASCADE,
                  grp TEXT REFERENCES FeedGroups ON DELETE CASCADE,PRIMARY KEY(feed,grp));
                CREATE TABLE FeedSources(id TEXT PRIMARY KEY, feed TEXT NOT NULL REFERENCES Feeds ON DELETE CASCADE,
                  priority INTEGER NOT NULL, config TEXT NOT NULL, UNIQUE(feed,priority));
                CREATE TABLE Validators(source TEXT PRIMARY KEY REFERENCES FeedSources ON DELETE CASCADE,
                  hash TEXT NOT NULL REFERENCES Snapshots(hash), endpoint TEXT NOT NULL, tag TEXT, modified TEXT);
                PRAGMA application_id=0x52484642;
                PRAGMA user_version=1;
                """);
            version = 1;
        }
        if (version == 1)
        {
            // v1 never recorded whether sensitive settings came from a local decision or an import.
            s.Exec("CREATE TABLE WorkFiles(stage TEXT PRIMARY KEY, identity TEXT NOT NULL, hash TEXT, issue TEXT)");
            foreach (var source in s.Strings("SELECT config FROM FeedSources").Select(Decode<Source>).Where(NeedsApproval))
            {
                string key = source.Id.ToString();
                s.Exec("UPDATE FeedSources SET config=$p1 WHERE id=$p0",key,Pack(source with { ApprovalRequired=true }));
                s.Exec("DELETE FROM Validators WHERE source=$p0",key);
                s.Exec("UPDATE Feeds SET revision=revision+1 WHERE id=(SELECT feed FROM FeedSources WHERE id=$p0)",key);
            }
            s.Exec("PRAGMA user_version=2");
            version=2;
        }
        if (version==2) { MigrateMapping(s); version=3; }
        if (version==3) { MigrateObservations(s); version=4; }
        if (version==4) {MigrateIndex(s);version=5;}
        if (version==5) { MigrateUpdates(s); version=6; }
        if (version==6) { MigrateSemanticSchema(s); version=7; }
        if (version==7) {s.Exec("ALTER TABLE IndexedValues ADD COLUMN unit TEXT; PRAGMA user_version=8");version=8;}
        if (version==8) {MigrateStructureMonitor(s);version=9;}
        if (version==9) {MigrateStructureImpact(s);version=10;}
        if (version==10)
        {
            s.Exec("""
                ALTER TABLE IndexBodies ADD COLUMN parameters TEXT;
                ALTER TABLE IndexedValues ADD COLUMN parameter INTEGER NOT NULL DEFAULT 0;
                PRAGMA user_version=11;
                """);
            version=11;
        }
        if (version==11)
        {
            if (s.One("SELECT 1 FROM SemanticSchemaGroups LIMIT 1") != null)
                AddWarrantyField(s);
            s.Exec("PRAGMA user_version=12");
            version=12;
        }
        if (version==12) { MigrateValueLengths(s); version=13; }
        if (version==13) MigrateIndexOverflow(s);
    }

    internal Session OpenIndexSession(int? timeout=null) => new(Live,timeout:timeout,writer:writer);

    private volatile bool retired;

    /// <summary>
    /// Retires this instance after its owner has stopped every user of it (SPB-07D.5). Every later session, read or write,
    /// is refused with <c>CatalogRetired</c>, so a late call of an old module instance cannot reach a restored catalog.
    /// Sessions that are already open are not affected; the owner retires only after they have ended.
    /// </summary>
    internal void Retire() => retired = true;

    internal bool IsRetired => retired;

    private string Live => retired ? throw new InvalidOperationException("CatalogRetired") : connection;

    internal T Use<T>(Func<Session,T> action, bool write = true)
    {
        using var s = new Session(Live,writer:writer);
        s.Begin(write);
        T result = action(s);
        s.Commit();
        return result;
    }

    /// <summary>
    /// A writing transaction of one identified operation. On schema v15 its commit advances the marker and records the
    /// operation even when no row changed; an older schema refuses it.
    /// </summary>
    internal T Use<T>(Guid operation, Func<Session,T> action)
    {
        if (operation==Guid.Empty) throw new ArgumentException("CatalogOperation",nameof(operation));
        using var s = new Session(Live,writer:writer);
        s.Begin(true,operation);
        T result = action(s);
        s.Commit();
        return result;
    }
    private static string? String(object? value) => value is string text ? text : null;
    private static T Decode<T>(string json) => JsonSerializer.Deserialize<T>(json,Policy.Json) ?? throw new InvalidDataException("CatalogJson");
    internal static string Pack<T>(T value) => JsonSerializer.Serialize(value,Policy.Json);
    private static void Group(Session s, FeedGroup group)
    {
        Policy.Check(group.Id != Guid.Empty && !string.IsNullOrWhiteSpace(group.Name) && group.Name.Length <= 256);
        s.Exec("INSERT INTO FeedGroups VALUES($p0,$p1) ON CONFLICT(id) DO UPDATE SET name=excluded.name",group.Id.ToString(),group.Name);
    }
    public void SaveGroup(FeedGroup group) => Use(s => { Group(s,group); return true; });
    public void RemoveGroup(Guid id) => Use(s => { s.Exec("DELETE FROM FeedGroups WHERE id=$p0",id.ToString()); return true; });
    public void RemoveFeed(Guid id) => Use(s =>
    {
        RemoveRegistration(s,id.ToString());
        return true;
    });
    private static void RemoveRegistration(Session s, string id)
    {
        // The local restore state of the feed, its sources and its mapping revisions keeps the registration (SPB-07D.4.4.1).
        RequireActive(s,Guid.Parse(id));
        if(s.One($"SELECT 1 FROM FeedGenerations f WHERE feed=$p0 AND NOT ({NotProtected(s,"f.g")}) LIMIT 1",id) is not null)
            throw new InvalidOperationException("GenerationProtected");
        s.Exec("DELETE FROM FeedGenerations WHERE feed=$p0 AND state='Deleted'",id);
        s.Exec("DELETE FROM Feeds WHERE id=$p0",id);
    }
    private static bool NeedsApproval(Source src) => src.TrustNetwork || src.PublicHttp ||
        src.RedirectOrigins is { Length: > 0 } || (src.Kind != SourceKind.Http && src.Location.Length != 0 &&
        (Paths.LexicalPath(src.Location).StartsWith(@"\\") || src.Location.Contains('~')));
    private void Save(Session s, Feed f, bool importing = false, Guid? approved = null)
    {
        Policy.Validate(f, offline:true);
        string id = f.Id.ToString();
        var previous = s.Strings("SELECT config FROM FeedSources WHERE feed=$p0",id)
            .Select(Decode<Source>).ToDictionary(source=>source.Id);
        Source Prepare(Source src)
        {
            if (!importing)
            {
                if (src.ApprovalRequired || (approved!=src.Id && previous.TryGetValue(src.Id,out var old) && old.ApprovalRequired))
                    return src with { ApprovalRequired=true };
                return Paths.PinNetworkLocation(src);
            }
            // Import is lexical only. In particular do not resolve DNS, mapped drives or UNC.
            if (previous.TryGetValue(src.Id,out var local) && !local.ApprovalRequired &&
                Pack(local with { SecretId=null }) == Pack(src with { ApprovalRequired=false }))
                return local;
            return src with { ApprovalRequired = true };
        }
        f = f with { Sources = f.Sources.Select(Prepare).ToArray() };
        if (!importing) Policy.Validate(f);
        foreach (var source in f.Sources.Where(src => src.Kind != SourceKind.Http && src.Location.Length != 0))
        {
            string path = Path.TrimEndingDirectorySeparator(importing || source.ApprovalRequired ?
                Paths.LexicalPath(source.Location) : Path.GetFullPath(source.Location));
            foreach (string owned in new[] { "library", "secrets", "snapshots", "staging" })
            {
                string directory = Path.Combine(Root,owned);
                Policy.Check(!path.Equals(directory,StringComparison.OrdinalIgnoreCase) &&
                    !path.StartsWith(directory+Path.DirectorySeparatorChar,StringComparison.OrdinalIgnoreCase));
            }
        }
        s.Exec("""
            INSERT INTO Feeds(id,name,description,enabled,fallback,minutes,revision) VALUES($p0,$p1,$p2,$p3,$p4,$p5,random())
            ON CONFLICT(id) DO UPDATE SET name=excluded.name,description=excluded.description,enabled=excluded.enabled,
            fallback=excluded.fallback,minutes=excluded.minutes,revision=revision+1
            """,id,f.Name,f.Description,f.Enabled,f.Fallback,f.UpdateIntervalMinutes);
        // Temporarily move old priorities outside the final range to permit swaps.
        s.Exec("UPDATE FeedSources SET priority=-1-priority WHERE feed=$p0",id);
        foreach (var removed in previous.Keys.Except(f.Sources.Select(src=>src.Id)))
        {
            // A source waiting for its local completion after a restore stays until the suspension is released.
            if (HasSuspension(s,removed,RestoreSuspensionKind.SourceCompletion)) throw new InvalidOperationException("RestoreSuspended");
            s.Exec("DELETE FROM FeedSources WHERE id=$p0",removed.ToString());
        }
        s.Exec("DELETE FROM FeedGroupMembers WHERE feed=$p0",id);
        foreach (var group in f.Groups) s.Exec("INSERT INTO FeedGroupMembers VALUES($p0,$p1)",id,group.ToString());
        for (int i = 0; i < f.Sources.Length; i++)
        {
            var source = f.Sources[i];
            string key = source.Id.ToString(), config = Pack(source);
            if (previous.TryGetValue(source.Id,out var old))
            {
                if (Pack(old)!=config) s.Exec("DELETE FROM Validators WHERE source=$p0",key);
                s.Exec("UPDATE FeedSources SET priority=$p1,config=$p2 WHERE id=$p0",key,i,config);
            }
            else s.Exec("INSERT INTO FeedSources VALUES($p0,$p1,$p2,$p3)",key,id,i,config);
        }
    }
    public void SaveFeed(Feed feed) => Use(s => { Save(s,feed); return true; });
    public void ApproveSource(Guid feed, Guid source, long reviewedRevision) => Use(s =>
    {
        var state = Read(s,feed);
        if (state.Revision!=reviewedRevision) throw new InvalidOperationException("DefinitionChanged");
        if (!state.Definition.Sources.Any(src=>src.Id==source && src.ApprovalRequired))
            throw new InvalidOperationException("NoPendingApproval");
        if (state.Definition.Sources.Single(src => src.Id == source).Location.Length == 0)
            throw new InvalidOperationException("SourceApprovalRequired");
        Save(s,state.Definition with { Sources=state.Definition.Sources.Select(src=>src.Id==source ?
            src with { ApprovalRequired=false } : src).ToArray() },approved:source);
        return true;
    });
    private static FeedState Read(Session s, Guid id)
    {
        string key = id.ToString();
        var sources = s.Strings("SELECT config FROM FeedSources WHERE feed=$p0 ORDER BY priority",key).Select(Decode<Source>).ToArray();
        var groups = s.Strings("SELECT grp FROM FeedGroupMembers WHERE feed=$p0 ORDER BY grp",key).Select(Guid.Parse).ToArray();
        using var c = s.Command("SELECT name,description,enabled,fallback,minutes,revision,success,outcome,attempt FROM Feeds WHERE id=$p0",key);
        using var r = c.ExecuteReader();
        if (!r.Read()) throw new KeyNotFoundException("FeedMissing");
        var f = new Feed(id,r.GetString(0),sources,groups,String(r[1]),r.GetBoolean(2),r.GetBoolean(3),r.IsDBNull(4)?null:r.GetInt32(4));
        return new(f,r.GetInt64(5),r.IsDBNull(6)?null:Decode<Acquisition>(r.GetString(6)),String(r[7]),
            r.IsDBNull(8)?null:DateTimeOffset.Parse(r.GetString(8)));
    }
    public FeedState Load(Guid id) => Use(s => Read(s,id),false);
    public IReadOnlyList<Guid> Select(IEnumerable<Guid>? feeds = null, IEnumerable<Guid>? groups = null, bool all = false)
        => Use(s =>
        {
            var ids = new SortedSet<Guid>();
            if (all) ids.UnionWith(s.Strings("SELECT id FROM Feeds").Select(Guid.Parse));
            foreach (var id in feeds ?? []) { _ = Read(s,id); ids.Add(id); }
            foreach (var group in groups ?? [])
            {
                if (s.One("SELECT id FROM FeedGroups WHERE id=$p0",group.ToString()) == null) throw new KeyNotFoundException("GroupMissing");
                ids.UnionWith(s.Strings("SELECT feed FROM FeedGroupMembers WHERE grp=$p0",group.ToString()).Select(Guid.Parse));
            }
            return ids.ToArray();
        },false);

    private static FeedGroup[] Groups(Session s)
    {
        using var command = s.Command("SELECT id, name FROM FeedGroups ORDER BY id");
        using var rows = command.ExecuteReader();
        var groups = new List<FeedGroup>();
        while (rows.Read()) groups.Add(new(rows.GetGuid(0), rows.GetString(1)));
        return groups.ToArray();
    }
    public FeedGroup[] LoadGroups() => Use(Groups,false);
    public string Export(bool includeHistory=false) => Use(s =>
    {
        int limit=includeHistory?32_000_000:4_000_000;
        double stored=(double)s.One("""
            SELECT (SELECT total(length(definition)) FROM MappingRevisions) +
                   (SELECT total(length(definition)) FROM SemanticCategories WHERE builtin=0) +
                   (SELECT total(length(config)) FROM FeedSources)
            """)!;
        if(includeHistory) stored+=(double)s.One("""
            SELECT (SELECT total(length(definition)) FROM StructureHistory) +
                   (SELECT total(length(definition)) FROM StructureComparisons) +
                   (SELECT count(*)*400.0 FROM StructureObservations) +
                   (SELECT count(*)*40.0 FROM ObservationRevisions)
            """)!;
        if(stored>2L*limit) throw new InvalidDataException("ConfigurationBudget");
        var entries=s.Strings("SELECT feed FROM UpdatePolicies ORDER BY feed").Select(Guid.Parse).Select(id=>new PolicyEntry(id,ReadPolicy(s,id))).ToArray();
        var exported=Pack(new Configuration(entries.Length==0?3:4,Groups(s),s.Strings("SELECT id FROM Feeds ORDER BY id")
            .Select(id => Read(s,Guid.Parse(id)).Definition).Select(f => f with
            { Sources = f.Sources.Select(src => src with { SecretId = null }).ToArray() }).ToArray(),Backup(s,includeHistory),entries.Length==0?null:entries));
        if(exported.Length>limit) throw new InvalidDataException("ConfigurationBudget");
        return exported;
    },false);
    public void Import(string json,bool includeHistory=false)
    {
        Policy.Check(json.Length <= (includeHistory?32_000_000:4_000_000));
        var cfg = Decode<Configuration>(json);
        Policy.Check((cfg.Version is 2 or 3 or 4 || (cfg.Version==1 && cfg.Mapping==null)) &&
            (cfg.Version>=3 || cfg.Mapping?.Observations==null) && (cfg.Version==4 || cfg.Policies==null) && cfg.Feeds.Select(f=>f.Id).Distinct().Count()==cfg.Feeds.Length &&
            cfg.Groups.Select(g=>g.Id).Distinct().Count()==cfg.Groups.Length);
        Use(s =>
        {
            foreach (var g in cfg.Groups) Group(s,g);
            foreach (var f in cfg.Feeds)
            {
                Policy.Check(f.Sources.All(src => src.SecretId == null));
                Save(s,f,importing:true);
            }
            if (cfg.Mapping!=null) Restore(s,cfg.Mapping,includeHistory);
            if(cfg.Policies is {} policies)
            {
                Policy.Check(policies.Length<=cfg.Feeds.Length && policies.Select(p=>p.Feed).Distinct().Count()==policies.Length);
                foreach(var entry in policies)
                {
                    Policy.Check(cfg.Feeds.Any(f=>f.Id==entry.Feed));
                    StorePolicy(s,entry.Feed,entry.Policy);
                }
            }
            return true;
        });
    }

    internal Validator? Validation(Guid source) => Use(s =>
    {
        using var c = s.Command("SELECT hash,endpoint,tag,modified FROM Validators WHERE source=$p0",source.ToString());
        using var r = c.ExecuteReader();
        return !r.Read()?null:new Validator(r.GetString(0),r.GetString(1),String(r[2]),r.IsDBNull(3)?null:DateTimeOffset.Parse(r.GetString(3)));
    },false);

    internal void Attempt(FeedState state, string outcome) => Use(s =>
    {
        if(outcome=="Running") RequireActive(s,state.Definition.Id);
        s.Exec("UPDATE Feeds SET attempt=$p2,outcome=$p3 WHERE id=$p0 AND revision=$p1",state.Definition.Id.ToString(),
            state.Revision,DateTimeOffset.UtcNow.ToString("O"),outcome);
        return true;
    });
    internal Acquisition Success(FeedState state, Acquisition a, Validator? validator, string? publishedStage = null,string? identity=null) => Use(s =>
    {
        string id = state.Definition.Id.ToString();
        // A suspension created while the acquisition ran refuses its publication (SPB-07D.4.4.1).
        RequireActive(s,state.Definition.Id);
        a=a with {AcquisitionId=Guid.NewGuid()};
        s.Exec("INSERT INTO Snapshots VALUES($p0,$p1) ON CONFLICT(hash) DO NOTHING",a.Hash,a.Bytes);
        s.Exec("UPDATE Feeds SET snapshot=$p2,success=$p3,attempt=$p4,outcome='Success' WHERE id=$p0 AND revision=$p1",
            id,state.Revision,a.Hash,Pack(a),a.At.ToString("O"));
        if ((long)s.One("SELECT changes()")! != 1) throw new InvalidOperationException("DefinitionChanged");
        s.Exec("""
            INSERT INTO FeedAcquisitions(id,feed,sequence,hash,acquired)
            SELECT $p0,$p1,coalesce(max(sequence),0)+1,$p2,$p3 FROM FeedAcquisitions WHERE feed=$p1
            """,a.AcquisitionId.ToString(),id,a.Hash,a.At.ToString("O"));
        if (validator != null) s.Exec("INSERT OR REPLACE INTO Validators VALUES($p0,$p1,$p2,$p3,$p4)",a.SourceId.ToString(),
            a.Hash,validator.Endpoint,validator.Tag,validator.Modified?.ToString("O"));
        if (publishedStage != null)
        {
            s.Exec("""
                INSERT OR REPLACE INTO SnapshotFiles(hash,identity,state)
                SELECT hash,identity,'Available' FROM WorkFiles WHERE stage=$p0 AND hash=$p1 AND identity=$p2
                """,publishedStage,a.Hash,identity);
            s.Exec("DELETE FROM WorkFiles WHERE stage=$p0 AND hash=$p1",publishedStage,a.Hash);
        }
        return a;
    });
    internal void RecoverAttempts() => Use(s => { s.Exec("UPDATE Feeds SET outcome='Interrupted' WHERE outcome='Running'"); return true; });
}
